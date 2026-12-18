using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace OptimizerWpf.Services;

// Manual IPv4 settings of one adapter: "address/prefix" and gateway lists, comma separated.
// No address means the adapter receives its settings automatically (DHCP).
internal sealed record StaticIpv4(string Addresses, string Gateways)
{
    internal static readonly StaticIpv4 Automatic = new("", "");

    internal bool IsAutomatic => Addresses.Length == 0;

    // Canonical form; null when anything is unreadable.
    internal static StaticIpv4? Create(IReadOnlyList<(string Address, int Prefix)> addresses, IEnumerable<string> gateways)
    {
        if (addresses.Count > 16) return null;
        var parsed = new List<string>();
        foreach (var (address, prefix) in addresses)
        {
            if (Ipv4(address) is not { } canonical || prefix is < 1 or > 32) return null;
            parsed.Add(canonical + "/" + prefix);
        }
        var routes = new List<string>();
        foreach (var gateway in gateways)
        {
            if (Ipv4(gateway) is not { } canonical) return null;
            if (canonical != "0.0.0.0") routes.Add(canonical);
        }
        if (routes.Count > 8) return null;
        if (parsed.Count == 0) return Automatic;
        return new(string.Join(",", parsed.Distinct().OrderBy(a => a, StringComparer.Ordinal)),
            string.Join(",", routes.Distinct().OrderBy(a => a, StringComparer.Ordinal)));
    }

    // Four dotted numbers only; shorthand forms that Windows would reinterpret are refused.
    private static string? Ipv4(string? text) =>
        IPAddress.TryParse(text, out var address) && address.AddressFamily == AddressFamily.InterNetwork && address.ToString() == text
            ? text : null;

    internal static int? PrefixOf(string? mask)
    {
        if (Ipv4(mask) == null) return null;
        var bytes = IPAddress.Parse(mask!).GetAddressBytes();
        uint value = (uint)(bytes[0] << 24 | bytes[1] << 16 | bytes[2] << 8 | bytes[3]);
        int prefix = System.Numerics.BitOperations.PopCount(value);
        return prefix > 0 && value == uint.MaxValue << (32 - prefix) ? prefix : null;
    }

    internal IEnumerable<(string Address, int Prefix)> AddressList() =>
        Addresses.Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(a => a.Split('/')).Select(p => (p[0], p.Length == 2 && int.TryParse(p[1], out var n) ? n : 0));

    internal IEnumerable<string> GatewayList() => Gateways.Split(',', StringSplitOptions.RemoveEmptyEntries);
}

internal sealed record StaticIpRecord(string Id, StaticIpv4 Original);

internal sealed record StaticIpJournal(int Version, List<StaticIpRecord> Adapters)
{
    public bool Equals(StaticIpJournal? other) => other != null && Version == other.Version && Adapters.SequenceEqual(other.Adapters);
    public override int GetHashCode() => HashCode.Combine(Version, Adapters.Count);
}

internal sealed record StaticIpHost(Func<Task<IReadOnlyList<string>?>> PresentAdapters, Func<string, StaticIpv4?> Read,
    Func<string, Task<bool>> Run, Func<StaticIpJournal?> Load, Action<StaticIpJournal> Save, Action Delete);

// A TCP/IP stack reset removes manual addresses. They are recorded before it and can be put back.
internal static class StaticAddressRestore
{
    private const int MaxAdapters = 64;
    private static readonly SemaphoreSlim Gate = new(1, 1);

    internal static string JournalPath => ProtectedOperationJournal.PathFor("static-ip-restore");

    internal static bool Validate(StaticIpJournal journal) =>
        journal.Version == 1 && journal.Adapters != null && journal.Adapters.Count is > 0 and <= MaxAdapters &&
        journal.Adapters.Select(a => a?.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count() == journal.Adapters.Count &&
        journal.Adapters.All(a => a != null && DnsRestore.IsAdapterId(a.Id) && Valid(a.Original));

    private static bool Valid(StaticIpv4? settings) =>
        settings?.Addresses != null && settings.Gateways != null && !settings.IsAutomatic &&
        StaticIpv4.Create(settings.AddressList().ToList(), settings.GatewayList()) == settings;

    internal static async Task<bool> RememberAsync(StaticIpHost host)
    {
        await Gate.WaitAsync();
        try
        {
            var ids = await host.PresentAdapters();
            if (ids == null || ids.Count > MaxAdapters || !ids.All(DnsRestore.IsAdapterId)) return false;
            var records = host.Load()?.Adapters.ToDictionary(a => a.Id, StringComparer.OrdinalIgnoreCase)
                ?? new Dictionary<string, StaticIpRecord>(StringComparer.OrdinalIgnoreCase);
            bool added = false;
            foreach (var id in ids)
            {
                var current = host.Read(id);
                if (current == null) return false;
                // An automatic adapter keeps any earlier record: a previous reset may have cleared it.
                if (current.IsAutomatic) continue;
                records[id] = new(id, current);
                added = true;
            }
            if (!added) return true;
            var next = new StaticIpJournal(1, records.Values.OrderBy(a => a.Id, StringComparer.OrdinalIgnoreCase).ToList());
            if (!Validate(next)) return false;
            host.Save(next);
            return true;
        }
        finally { Gate.Release(); }
    }

    internal static string RestoreScript(string id, StaticIpv4 target)
    {
        if (!DnsRestore.IsAdapterId(id) || !Valid(target)) throw new ArgumentException("Adapter settings.");
        var add = string.Concat(target.AddressList().Select(a =>
            $"New-NetIPAddress -InterfaceIndex $i -IPAddress '{a.Address}' -PrefixLength {a.Prefix} | Out-Null; "));
        add += string.Concat(target.GatewayList().Select(g =>
            $"New-NetRoute -InterfaceIndex $i -DestinationPrefix '0.0.0.0/0' -NextHop '{g}' | Out-Null; "));
        return $"$a=@(Get-NetAdapter | Where-Object {{ $_.InterfaceGuid -eq '{id}' }}); if ($a.Count -ne 1) {{ exit 1 }}; $i=$a[0].ifIndex; " +
            "try { Set-NetIPInterface -InterfaceIndex $i -AddressFamily IPv4 -Dhcp Disabled; " +
            "Get-NetIPAddress -InterfaceIndex $i -AddressFamily IPv4 -ErrorAction SilentlyContinue | Remove-NetIPAddress -Confirm:$false; " +
            "Get-NetRoute -InterfaceIndex $i -DestinationPrefix '0.0.0.0/0' -ErrorAction SilentlyContinue | Remove-NetRoute -Confirm:$false; " +
            add + "} catch { Set-NetIPInterface -InterfaceIndex $i -AddressFamily IPv4 -Dhcp Enabled; exit 1 }; exit 0";
    }

    // Only an adapter that is automatic again is changed. Different manual settings made since
    // are left alone and forgotten; a missing or failing adapter stays recorded.
    internal static async Task<DnsRestoreResult?> RestoreAsync(StaticIpHost host, bool retainConflicts = false)
    {
        await Gate.WaitAsync();
        try
        {
            var journal = host.Load();
            if (journal == null) return new(0, 0, 0);
            var present = await host.PresentAdapters();
            if (present == null) return null;
            int restored = 0, changed = 0, failed = 0;
            var remaining = new List<StaticIpRecord>();
            foreach (var record in journal.Adapters)
            {
                var current = present.Contains(record.Id, StringComparer.OrdinalIgnoreCase) ? host.Read(record.Id) : null;
                if (current == null) { failed++; remaining.Add(record); continue; }
                if (current == record.Original) { restored++; continue; }
                if (!current.IsAutomatic) { changed++; if (retainConflicts) remaining.Add(record); continue; }
                // Recheck the admitted observation immediately before a
                // strict bulk write. A disappearing/changed adapter is retained.
                if (retainConflicts && host.Read(record.Id) != current)
                {
                    failed++; remaining.Add(record); continue;
                }
                if (await host.Run(RestoreScript(record.Id, record.Original)) && host.Read(record.Id) == record.Original) restored++;
                else { failed++; remaining.Add(record); }
            }
            if (remaining.Count == 0) host.Delete();
            else host.Save(journal with { Adapters = remaining });
            return new(restored, changed, failed);
        }
        finally { Gate.Release(); }
    }

    internal static StaticIpv4? ReadFromRegistry(string id)
    {
        if (!DnsRestore.IsAdapterId(id)) return null;
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\{id}");
            if (key?.GetValue("EnableDHCP") is not int dhcp || dhcp is not (0 or 1)) return null;
            if (dhcp == 1) return StaticIpv4.Automatic;
            var addresses = key.GetValue("IPAddress") as string[] ?? Array.Empty<string>();
            var masks = key.GetValue("SubnetMask") as string[] ?? Array.Empty<string>();
            if (addresses.Length != masks.Length) return null;
            var list = new List<(string, int)>();
            for (int i = 0; i < addresses.Length; i++)
            {
                if (addresses[i] is "" or "0.0.0.0") continue;
                if (StaticIpv4.PrefixOf(masks[i]) is not { } prefix) return null;
                list.Add((addresses[i], prefix));
            }
            var gateways = (key.GetValue("DefaultGateway") as string[] ?? Array.Empty<string>()).Where(g => g.Length > 0);
            // DHCP disabled with missing/empty address metadata is unknown,
            // not an automatic adapter eligible for an overwrite.
            return list.Count == 0 ? null : StaticIpv4.Create(list, gateways);
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException) { return null; }
    }

    internal static StaticIpHost WindowsHost()
    {
        var dns = DnsRestore.WindowsHost();
        return new(dns.PresentAdapters, ReadFromRegistry, dns.Run,
            () => ProtectedOperationJournal.Read<StaticIpJournal>(JournalPath, Validate),
            journal => ProtectedOperationJournal.Save(JournalPath, journal, Validate, replace: File.Exists(JournalPath)),
            () => File.Delete(JournalPath));
    }
}
