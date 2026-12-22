using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace OptimizerWpf.Services;

// Static DNS servers of one adapter. An empty family means "assigned automatically".
internal sealed record DnsServers(string V4, string V6)
{
    internal static readonly DnsServers Automatic = new("", "");

    internal bool IsAutomatic => V4.Length == 0 && V6.Length == 0;

    internal static DnsServers? Parse(string? v4, string? v6)
    {
        var first = Normalize(v4, AddressFamily.InterNetwork);
        var second = Normalize(v6, AddressFamily.InterNetworkV6);
        return first == null || second == null ? null : new(first, second);
    }

    // Comma separated canonical addresses of one family; null when anything is unreadable.
    private static string? Normalize(string? raw, AddressFamily family)
    {
        var parts = (raw ?? "").Split(new[] { ',', ' ', ';' }, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length > 8) return null;
        var result = new List<string>();
        foreach (var part in parts)
        {
            if (!IPAddress.TryParse(part, out var address) || address.AddressFamily != family) return null;
            result.Add(address.ToString());
        }
        return string.Join(",", result);
    }
}

// Original is what the user had; Applied and Previous are the values GearWin itself may have left.
internal sealed record DnsAdapterRecord(string Id, DnsServers Original, DnsServers Applied, DnsServers Previous);

internal sealed record DnsJournal(int Version, List<DnsAdapterRecord> Adapters)
{
    public bool Equals(DnsJournal? other) => other != null && Version == other.Version && Adapters.SequenceEqual(other.Adapters);
    public override int GetHashCode() => HashCode.Combine(Version, Adapters.Count);
}

internal sealed record DnsRestoreResult(int Restored, int Changed, int Failed)
{
    internal bool Complete => Failed == 0;
}

internal sealed record DnsHost(Func<Task<IReadOnlyList<string>?>> ActiveAdapters,
    Func<Task<IReadOnlyList<string>?>> PresentAdapters, Func<string, DnsServers?> Read,
    Func<string, Task<bool>> Run, Func<DnsJournal?> Load, Action<DnsJournal> Save, Action Delete);

internal static class DnsRestore
{
    private const int MaxAdapters = 64;
    private static readonly SemaphoreSlim Gate = new(1, 1);

    internal static string JournalPath => ProtectedOperationJournal.PathFor("dns-restore");

    internal static bool Validate(DnsJournal journal) =>
        journal.Version == 1 && journal.Adapters != null && journal.Adapters.Count is > 0 and <= MaxAdapters &&
        journal.Adapters.Select(a => a?.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count() == journal.Adapters.Count &&
        journal.Adapters.All(a => a != null && IsAdapterId(a.Id) && Valid(a.Original) && Valid(a.Applied) && Valid(a.Previous));

    private static bool Valid(DnsServers? servers) =>
        servers != null && servers.V4 != null && servers.V6 != null && DnsServers.Parse(servers.V4, servers.V6) == servers;

    internal static bool IsAdapterId(string? id) =>
        id != null && Regex.IsMatch(id, @"\A\{[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12}\}\z");

    internal static IReadOnlyList<string>? ParseAdapterIds(string output)
    {
        var lines = (output ?? "").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(l => l.Trim()).Where(l => l.Length > 0).ToArray();
        return lines.Length <= MaxAdapters && lines.All(IsAdapterId)
            ? lines.Distinct(StringComparer.OrdinalIgnoreCase).ToArray() : null;
    }

    // A changed adapter set invalidates the consented all-active-adapters snapshot.
    private static bool ValidActiveIds(IReadOnlyList<string>? ids) =>
        ids != null && ids.Count <= MaxAdapters && ids.All(IsAdapterId) &&
        ids.Distinct(StringComparer.OrdinalIgnoreCase).Count() == ids.Count;

    private static async Task<bool> SameActiveAdaptersAsync(DnsHost host, IReadOnlyList<string> expected)
    {
        var current = await host.ActiveAdapters();
        return ValidActiveIds(current) && current!.Count == expected.Count &&
            new HashSet<string>(expected, StringComparer.OrdinalIgnoreCase).SetEquals(current);
    }

    private static string Select(IEnumerable<string> ids) =>
        "$ids=@(" + string.Join(",", ids.Select(id => IsAdapterId(id) ? "'" + id + "'" : throw new ArgumentException("Adapter id."))) +
        "); $a=@(Get-NetAdapter | Where-Object { $ids -contains $_.InterfaceGuid }); if ($a.Count -ne $ids.Count) { exit 1 }; ";

    private static string SetScript(IEnumerable<string> ids, DnsServers target, bool reset)
    {
        var script = Select(ids);
        if (reset) script += "$a | Set-DnsClientServerAddress -ResetServerAddresses; ";
        var addresses = (target.V4 + "," + target.V6).Split(',', StringSplitOptions.RemoveEmptyEntries);
        if (addresses.Length > 0)
            script += "$a | Set-DnsClientServerAddress -ServerAddresses " + string.Join(",", addresses.Select(a => "'" + a + "'")) + "; ";
        return script + "exit 0";
    }

    // Sets (or, with no addresses, resets) DNS on every active adapter. The previous static
    // servers are recorded before the change; success requires reading the new values back.
    internal static async Task<bool> ApplyAsync(DnsHost host, IReadOnlyList<IPAddress> servers)
    {
        await Gate.WaitAsync();
        try
        {
            var ids = await host.ActiveAdapters();
            if (ids == null || ids.Count == 0 || !ValidActiveIds(ids)) return false;
            var v4 = string.Join(",", servers.Where(a => a.AddressFamily == AddressFamily.InterNetwork).Select(a => a.ToString()));
            var v6 = string.Join(",", servers.Where(a => a.AddressFamily == AddressFamily.InterNetworkV6).Select(a => a.ToString()));
            var journal = host.Load();
            var records = journal?.Adapters.ToDictionary(a => a.Id, StringComparer.OrdinalIgnoreCase)
                ?? new Dictionary<string, DnsAdapterRecord>(StringComparer.OrdinalIgnoreCase);
            var targets = new Dictionary<string, DnsServers>(StringComparer.OrdinalIgnoreCase);
            foreach (var id in ids)
            {
                var current = host.Read(id);
                if (current == null) return false;
                var target = servers.Count == 0 ? DnsServers.Automatic
                    : new DnsServers(v4.Length == 0 ? current.V4 : v4, v6.Length == 0 ? current.V6 : v6);
                targets[id] = target;
                bool ours = records.TryGetValue(id, out var record) && (current == record!.Applied || current == record.Previous);
                records[id] = new(id, ours ? record!.Original : current, target, current);
            }
            var next = new DnsJournal(1, records.Values.OrderBy(a => a.Id, StringComparer.OrdinalIgnoreCase).ToList());
            if (!Validate(next)) return false;
            // A concurrent manual DNS change or a vanished adapter must not be overwritten.
            // Recheck the exact pre-mutation snapshot before journaling and before writing.
            if (!await SameActiveAdaptersAsync(host, ids) ||
                ids.Any(id => host.Read(id) != records[id].Previous)) return false;
            host.Save(next);
            if (!await SameActiveAdaptersAsync(host, ids) ||
                ids.Any(id => host.Read(id) != records[id].Previous)) return false;
            var script = SetScript(ids, new DnsServers(v4, v6), reset: servers.Count == 0);
            bool ran = await host.Run(script);
            return ran && ids.All(id => host.Read(id) == targets[id]);
        }
        finally { Gate.Release(); }
    }

    // Records static servers ahead of a TCP/IP stack reset, which clears them.
    internal static async Task<bool> RememberAsync(DnsHost host)
    {
        await Gate.WaitAsync();
        try
        {
            var ids = await host.ActiveAdapters();
            if (ids == null || !ValidActiveIds(ids)) return false;
            var records = host.Load()?.Adapters.ToDictionary(a => a.Id, StringComparer.OrdinalIgnoreCase)
                ?? new Dictionary<string, DnsAdapterRecord>(StringComparer.OrdinalIgnoreCase);
            bool added = false;
            var observed = new Dictionary<string, DnsServers>(StringComparer.OrdinalIgnoreCase);
            foreach (var id in ids)
            {
                var current = host.Read(id);
                if (current == null) return false;
                observed.Add(id, current);
                if (current.IsAutomatic) continue;
                bool ours = records.TryGetValue(id, out var record) && (current == record!.Applied || current == record.Previous);
                records[id] = new(id, ours ? record!.Original : current, DnsServers.Automatic, current);
                added = true;
            }
            // A stack reset can affect a newly active adapter or a manually
            // changed DNS value. Do not report a valid backup for a stale snapshot.
            if (!await SameActiveAdaptersAsync(host, ids) ||
                ids.Any(id => host.Read(id) != observed[id])) return false;
            if (!added) return true;
            var next = new DnsJournal(1, records.Values.OrderBy(a => a.Id, StringComparer.OrdinalIgnoreCase).ToList());
            if (!Validate(next)) return false;
            host.Save(next);
            return true;
        }
        finally { Gate.Release(); }
    }

    // Returns each recorded adapter to the servers it had. An adapter changed by someone else
    // since is left alone and forgotten; a missing or failing adapter stays recorded.
    internal static async Task<DnsRestoreResult?> RestoreAsync(DnsHost host, bool retainConflicts = false)
    {
        await Gate.WaitAsync();
        try
        {
            var journal = host.Load();
            if (journal == null) return new(0, 0, 0);
            var present = await host.PresentAdapters();
            if (present == null) return null;
            int restored = 0, changed = 0, failed = 0;
            var remaining = new List<DnsAdapterRecord>();
            foreach (var record in journal.Adapters)
            {
                var current = present.Contains(record.Id, StringComparer.OrdinalIgnoreCase) ? host.Read(record.Id) : null;
                if (current == null) { failed++; remaining.Add(record); continue; }
                if (current == record.Original) { restored++; continue; }
                if (current != record.Applied && current != record.Previous) { changed++; if (retainConflicts) remaining.Add(record); continue; }
                // Recheck the admitted observation immediately before a
                // strict bulk write. A disappearing/changed adapter is retained.
                if (retainConflicts && host.Read(record.Id) != current)
                {
                    failed++; remaining.Add(record); continue;
                }
                if (await host.Run(SetScript(new[] { record.Id }, record.Original, reset: true)) && host.Read(record.Id) == record.Original)
                    restored++;
                else
                {
                    failed++;
                    // Whatever the failed attempt left is still GearWin's doing.
                    remaining.Add(retainConflicts ? record : record with { Previous = host.Read(record.Id) ?? record.Previous });
                }
            }
            if (remaining.Count == 0) host.Delete();
            else host.Save(journal with { Adapters = remaining });
            return new(restored, changed, failed);
        }
        finally { Gate.Release(); }
    }

    internal sealed record RegistryObservation(DnsServers? Servers, string V4State, string V6State,
        string? V4Value = null, string? V6Value = null);

    internal sealed record InspectionRow(string Id, RegistryObservation Evidence);
    internal sealed record Inspection(IReadOnlyList<InspectionRow> Rows)
    {
        internal int Readable => Rows.Count(row => row.Evidence.Servers != null);
        internal bool CanReviewChange => Rows.Count > 0 && Readable == Rows.Count;
    }

    // Informational only: never an authorization token for a later mutation.
    internal static async Task<Inspection?> InspectAsync(Func<Task<IReadOnlyList<string>?>> active,
        Func<string, RegistryObservation> observe, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var ids = await active();
        ct.ThrowIfCancellationRequested();
        if (!ValidActiveIds(ids)) return null;
        var rows = new List<InspectionRow>();
        foreach (var id in ids!)
        {
            ct.ThrowIfCancellationRequested();
            rows.Add(new(id, observe(id)));
        }
        // Do not display a completed review of a topology that changed mid-read.
        var latest = await active();
        ct.ThrowIfCancellationRequested();
        if (!ValidActiveIds(latest) || !new HashSet<string>(ids, StringComparer.OrdinalIgnoreCase).SetEquals(latest!))
            return null;
        return new(rows.AsReadOnly());
    }

    internal static DnsServers? ReadFromRegistry(string id) => ObserveRegistry(id).Servers;

    // Diagnostic states carry no server values in logs. Missing and malformed
    // registry evidence must not be interpreted as automatic DNS.
    internal static RegistryObservation ObserveRegistry(string id)
    {
        if (!IsAdapterId(id)) return new(null, "invalid-id", "invalid-id");
        static (string? Value, string State) ReadFamily(string stack, string id, AddressFamily family)
        {
            try
            {
                using var key = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\{stack}\Parameters\Interfaces\{id}");
                if (key == null) return (null, "missing-key");
                var raw = key.GetValue("NameServer");
                if (raw == null) return ("", "automatic");
                if (raw is not string value) return (null, "unexpected-value-type");
                var normalized = family == AddressFamily.InterNetwork ? DnsServers.Parse(value, "") : DnsServers.Parse("", value);
                if (normalized == null) return (null, "invalid-address");
                var result = family == AddressFamily.InterNetwork ? normalized.V4 : normalized.V6;
                return (result, result.Length == 0 ? "automatic" : "static");
            }
            catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
            { return (null, "unreadable"); }
        }
        var v4 = ReadFamily("Tcpip", id, AddressFamily.InterNetwork);
        var v6 = ReadFamily("Tcpip6", id, AddressFamily.InterNetworkV6);
        return new(v4.Value == null || v6.Value == null ? null : new DnsServers(v4.Value, v6.Value), v4.State, v6.State, v4.Value, v6.Value);
    }

    private static async Task<IReadOnlyList<string>?> QueryAsync(string filter)
    {
        var query = await RecoveryMetadataProbe.ReadPowerShellInventoryAsync(
            "$ErrorActionPreference='Stop'; Get-NetAdapter " + filter + "| ForEach-Object { $_.InterfaceGuid }");
        return query.Success ? ParseAdapterIds(query.Output) : null;
    }

    // A non-IP link must have a positive binding inventory, no enabled IP
    // protocol binding, no IP interface in any compartment and no saved DNS keys.
    // Missing or ambiguous evidence remains in the fail-closed scope.
    internal const string ActiveDnsAdapterScript =
        "$ErrorActionPreference='Stop'; $adapters=@(Get-NetAdapter | Where-Object Status -eq 'Up'); " +
        "$bindings=@(Get-NetAdapterBinding -Name '*' -AllBindings -IncludeHidden); " +
        "$ip=@(Get-NetIPInterface -IncludeAllCompartments); " +
        "foreach ($a in $adapters) { " +
        "$own=@($bindings | Where-Object { $_.Name -eq $a.Name }); " +
        "$ipBindings=@($own | Where-Object { ($_.ComponentID -eq 'ms_tcpip' -or $_.ComponentID -eq 'ms_tcpip6') -and $_.Enabled -ne $false }); " +
        "$id=[string]$a.InterfaceGuid; $ipRows=@($ip | Where-Object { $_.InterfaceIndex -eq $a.InterfaceIndex }); " +
        @"$k4=Test-Path -LiteralPath ('HKLM:\SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\' + $id); " +
        @"$k6=Test-Path -LiteralPath ('HKLM:\SYSTEM\CurrentControlSet\Services\Tcpip6\Parameters\Interfaces\' + $id); " +
        "if ($own.Count -gt 0 -and $ipBindings.Count -eq 0 -and -not $k4 -and -not $k6 -and $ipRows.Count -eq 0) { continue }; " +
        "$id }";

    private static async Task<IReadOnlyList<string>?> QueryActiveAsync()
    {
        var query = await RecoveryMetadataProbe.ReadPowerShellInventoryAsync(ActiveDnsAdapterScript);
        return query.Success ? ParseAdapterIds(query.Output) : null;
    }

    internal static DnsHost WindowsHost() => new(
        QueryActiveAsync,
        () => QueryAsync(""),
        ReadFromRegistry,
        script => BoundedProcessOutput.SucceedsAsync(BoundedProcessOutput.HiddenPowerShell("$ErrorActionPreference='Stop'; " + script)),
        () => ProtectedOperationJournal.Read<DnsJournal>(JournalPath, Validate),
        journal => ProtectedOperationJournal.Save(JournalPath, journal, Validate, replace: File.Exists(JournalPath)),
        () => File.Delete(JournalPath));
}
