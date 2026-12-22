using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using Microsoft.Win32;
using OptimizerWpf.Services;
using Xunit;

namespace OptimizerWpf.Tests;

public class ProtectedMutationTests
{
    private const string Adapter = "{11111111-2222-3333-4444-555555555555}";
    private static readonly IPAddress[] Cloudflare = { IPAddress.Parse("1.1.1.1"), IPAddress.Parse("1.0.0.1") };
    private static readonly IPAddress[] Quad = { IPAddress.Parse("9.9.9.9") };
    private static readonly DnsServers Home = new("192.168.1.1", "");

    // A synthetic adapter: scripts are interpreted just enough to move its static servers.
    private sealed class FakeNetwork
    {
        public DnsServers Current = Home;
        public DnsJournal? Journal;
        public bool Fail;
        public readonly List<string> Scripts = new();

        public DnsHost Host => new(
            () => Task.FromResult<IReadOnlyList<string>?>(new[] { Adapter }),
            () => Task.FromResult<IReadOnlyList<string>?>(new[] { Adapter }),
            _ => Current,
            script =>
            {
                Scripts.Add(script);
                if (Fail) return Task.FromResult(false);
                if (script.Contains("-ResetServerAddresses")) Current = DnsServers.Automatic;
                var at = script.IndexOf("-ServerAddresses ", StringComparison.Ordinal);
                if (at >= 0)
                    Current = new(string.Join(",", script[(at + 17)..script.IndexOf(';', at)].Split(',').Select(a => a.Trim('\''))), Current.V6);
                return Task.FromResult(true);
            },
            () => Journal, value => Journal = value, () => Journal = null);
    }

    [Fact]
    public async Task DnsKeepsTheFirstOriginalAcrossChangesAndRestoresIt()
    {
        var net = new FakeNetwork();
        Assert.True(await DnsRestore.ApplyAsync(net.Host, Cloudflare));
        Assert.True(await DnsRestore.ApplyAsync(net.Host, Quad));
        Assert.True(await DnsRestore.ApplyAsync(net.Host, Array.Empty<IPAddress>()));
        Assert.Equal(DnsServers.Automatic, net.Current);
        Assert.Equal(Home, Assert.Single(net.Journal!.Adapters).Original);

        Assert.Equal(new DnsRestoreResult(1, 0, 0), await DnsRestore.RestoreAsync(net.Host));
        Assert.Equal(Home, net.Current);
        Assert.Null(net.Journal);
        Assert.All(net.Scripts, s => Assert.Contains("'" + Adapter + "'", s));
    }

    [Fact]
    public async Task DnsFailureStaysRestorableAndManualChangesAreKept()
    {
        var net = new FakeNetwork();
        Assert.True(await DnsRestore.ApplyAsync(net.Host, Cloudflare));
        net.Fail = true;
        Assert.False(await DnsRestore.ApplyAsync(net.Host, Quad));
        net.Fail = false;
        // The failed second change left the first one in place; that is still ours to undo.
        Assert.Equal(new DnsRestoreResult(1, 0, 0), await DnsRestore.RestoreAsync(net.Host));
        Assert.Equal(Home, net.Current);

        Assert.True(await DnsRestore.ApplyAsync(net.Host, Cloudflare));
        net.Current = new("8.8.8.8", "");
        int runs = net.Scripts.Count;
        Assert.Equal(new DnsRestoreResult(0, 1, 0), await DnsRestore.RestoreAsync(net.Host));
        Assert.Equal(runs, net.Scripts.Count);
        Assert.Equal(new DnsServers("8.8.8.8", ""), net.Current);
        Assert.Null(net.Journal);
    }

    [Fact]
    public async Task StrictBulkDnsRestoreRetainsConflictsWithoutWriting()
    {
        var net = new FakeNetwork();
        Assert.True(await DnsRestore.ApplyAsync(net.Host, Cloudflare));
        var prior = net.Journal;
        int runs = net.Scripts.Count;
        net.Current = new("8.8.8.8", "");
        Assert.Equal(new DnsRestoreResult(0, 1, 0), await DnsRestore.RestoreAsync(net.Host, retainConflicts: true));
        Assert.Equal(prior, net.Journal);
        Assert.Equal(runs, net.Scripts.Count);
        Assert.Equal(new DnsServers("8.8.8.8", ""), net.Current);
    }

    [Fact]
    public async Task DnsFailedRestoreKeepsTheRecordAndStackResetRecordsStaticServers()
    {
        var net = new FakeNetwork();
        Assert.True(await DnsRestore.RememberAsync(net.Host));
        Assert.Empty(net.Scripts);
        net.Current = DnsServers.Automatic; // what "netsh int ip reset" does
        net.Fail = true;
        Assert.Equal(new DnsRestoreResult(0, 0, 1), await DnsRestore.RestoreAsync(net.Host));
        Assert.NotNull(net.Journal);
        net.Fail = false;
        Assert.Equal(new DnsRestoreResult(1, 0, 0), await DnsRestore.RestoreAsync(net.Host));
        Assert.Equal(Home, net.Current);

        net.Current = DnsServers.Automatic;
        Assert.True(await DnsRestore.RememberAsync(net.Host));
        Assert.Null(net.Journal);
    }

    [Fact]
    public void DnsJournalRejectsUnsafeContentAndRoundTrips()
    {
        var good = new DnsJournal(1, new() { new(Adapter, Home, DnsServers.Automatic, Home) });
        Assert.True(DnsRestore.Validate(good));
        Assert.False(DnsRestore.Validate(good with { Version = 2 }));
        Assert.False(DnsRestore.Validate(new DnsJournal(1, new() { new("x'; calc; '", Home, Home, Home) })));
        Assert.False(DnsRestore.Validate(new DnsJournal(1, new() { new(Adapter, new("1.1.1.1';calc", ""), Home, Home) })));
        Assert.Null(DnsServers.Parse("fe80::1", ""));
        Assert.Equal(new DnsServers("1.1.1.1,8.8.8.8", "2001:db8::1"), DnsServers.Parse("1.1.1.1 8.8.8.8", "2001:0db8::0001"));
        Assert.Null(DnsRestore.ParseAdapterIds("not-an-id"));
        var bytes = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(good);
        Assert.Equal(good, ProtectedOperationJournal.Parse<DnsJournal>(new MemoryStream(bytes), DnsRestore.Validate));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public async Task DnsDoesNotOverwriteConcurrentManualChange(int changedAtRead)
    {
        var net = new FakeNetwork();
        var reads = 0;
        var manual = new DnsServers("8.8.8.8", "");
        var host = net.Host with { Read = _ => ++reads >= changedAtRead ? manual : Home };
        Assert.False(await DnsRestore.ApplyAsync(host, Cloudflare));
        Assert.Empty(net.Scripts);
        if (changedAtRead == 2) Assert.Null(net.Journal);
        else Assert.Equal(Home, Assert.Single(net.Journal!.Adapters).Original);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public async Task DnsTopologyChangeNeverRunsMutation(int changedAtQuery)
    {
        const string other = "{AAAAAAAA-BBBB-CCCC-DDDD-EEEEEEEEEEEE}";
        var net = new FakeNetwork();
        int queries = 0;
        var host = net.Host with
        {
            ActiveAdapters = () => Task.FromResult<IReadOnlyList<string>?>(
                ++queries >= changedAtQuery ? new[] { Adapter, other } : new[] { Adapter })
        };
        Assert.False(await DnsRestore.ApplyAsync(host, Cloudflare));
        Assert.Empty(net.Scripts);
        if (changedAtQuery == 2) Assert.Null(net.Journal);
        else Assert.Equal(Home, Assert.Single(net.Journal!.Adapters).Original);
    }

    [Fact]
    public async Task DnsDuplicateOrUnavailableTopologyNeverRunsMutation()
    {
        var net = new FakeNetwork();
        var duplicate = net.Host with
        {
            ActiveAdapters = () => Task.FromResult<IReadOnlyList<string>?>(new[] { Adapter, Adapter })
        };
        Assert.False(await DnsRestore.ApplyAsync(duplicate, Cloudflare));
        Assert.False(await DnsRestore.RememberAsync(duplicate));
        int queries = 0;
        var unavailable = net.Host with
        {
            ActiveAdapters = () => Task.FromResult<IReadOnlyList<string>?>(++queries == 1 ? new[] { Adapter } : null)
        };
        Assert.False(await DnsRestore.ApplyAsync(unavailable, Cloudflare));
        Assert.Empty(net.Scripts);
        Assert.Null(net.Journal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DnsStackResetRejectsStaleBackup(bool topologyChanged)
    {
        var net = new FakeNetwork();
        int queries = 0, reads = 0;
        var host = net.Host with
        {
            ActiveAdapters = () => Task.FromResult<IReadOnlyList<string>?>(
                ++queries > 1 && topologyChanged ? Array.Empty<string>() : new[] { Adapter }),
            Read = _ => ++reads > 1 && !topologyChanged ? new DnsServers("8.8.8.8", "") : Home
        };
        Assert.False(await DnsRestore.RememberAsync(host));
        Assert.Empty(net.Scripts);
        Assert.Null(net.Journal);
    }

    [Fact]
    public async Task DnsUnreadableAdapterNeverRunsMutationOrWritesJournal()
    {
        var net = new FakeNetwork();
        var host = net.Host with { Read = _ => null };
        Assert.False(await DnsRestore.ApplyAsync(host, Cloudflare));
        Assert.False(await DnsRestore.RememberAsync(host));
        Assert.Empty(net.Scripts);
        Assert.Null(net.Journal);
    }

    [Fact]
    public void DnsAdapterSelectionRequiresPositiveNonIpEvidenceAndAbsentKeys()
    {
        var script = DnsRestore.ActiveDnsAdapterScript;
        Assert.Contains("Get-NetAdapterBinding", script);
        Assert.Contains("ms_tcpip'", script);
        Assert.Contains("ms_tcpip6'", script);
        Assert.Contains("$own.Count -gt 0 -and $ipBindings.Count -eq 0", script);
        Assert.Contains("$_.Enabled -ne $false", script);
        Assert.Contains("-and -not $k4 -and -not $k6", script);
        Assert.Contains("Get-NetAdapterBinding -Name '*' -AllBindings -IncludeHidden", script);
        Assert.Contains("Get-NetIPInterface -IncludeAllCompartments", script);
        Assert.Contains("$_.InterfaceIndex -eq $a.InterfaceIndex", script);
        Assert.Contains("-and $ipRows.Count -eq 0", script);
        Assert.Contains("$ErrorActionPreference='Stop'", script);
    }

    [Theory]
    [InlineData("ms_tcpip=True;ms_tcpip6=True", false, false, true)]
    [InlineData("ms_tcpip=False;ms_tcpip6=False", false, false, false)]
    [InlineData("vms_pp=True", false, false, false)]
    [InlineData("netvsc_vfpp=True", false, false, false)]
    [InlineData("netvsc_vfpp=True", false, true, true)]
    [InlineData("netvsc_vfpp=True", true, false, true)]
    [InlineData("netvsc_vfpp=True;ms_tcpip=True", false, false, true)]
    [InlineData("vms_pp=True", true, false, true)]
    [InlineData("vms_pp=True", false, true, true)]
    [InlineData("ms_tcpip=True", false, false, true)]
    [InlineData("ms_tcpip=False;ms_tcpip6=True", false, false, true)]
    [InlineData("", false, false, true)]
    public async Task OnlyPositivelyNonIpLinksLeaveTheDnsScope(string bindings, bool hasKeys, bool hasIpRow, bool listed)
    {
        const string id = "{11111111-2222-3333-4444-555555555555}";
        var rows = string.Join(",", bindings.Split(';', StringSplitOptions.RemoveEmptyEntries).Select(b => b.Split('='))
            .Select(b => $"[pscustomobject]@{{Name='test';ComponentID='{b[0]}';Enabled=${b[1].ToLowerInvariant()}}}"));
        var mocks = $"function Get-NetAdapter {{ [pscustomobject]@{{Name='test';Status='Up';InterfaceGuid='{id}';InterfaceIndex=12}} }}; " +
            $"function Get-NetAdapterBinding {{ param($Name, [switch]$AllBindings, [switch]$IncludeHidden) @({rows}) }}; " +
            $"function Get-NetIPInterface {{ param([switch]$IncludeAllCompartments) {(hasIpRow ? "[pscustomobject]@{InterfaceIndex=12}" : "@()")} }}; " +
            $"function Test-Path {{ param($LiteralPath) ${(hasKeys ? "true" : "false")} }}; ";
        var run = await RecoveryMetadataProbe.ReadPowerShellInventoryAsync(mocks + DnsRestore.ActiveDnsAdapterScript);
        Assert.True(run.Success, run.Output);
        Assert.Equal(listed ? new[] { id } : Array.Empty<string>(), DnsRestore.ParseAdapterIds(run.Output));
    }

    [Fact]
    public async Task WindowsListsActiveAdaptersAndEnforcesStaticDnsEvidence()
    {
        // Live read-only capability probe. A virtual runner is not required
        // to expose writable DNS configuration; unknown must block mutation.
        var live = DnsRestore.WindowsHost();
        var ids = await live.ActiveAdapters();
        Assert.NotNull(ids);
        var observed = ids!.ToDictionary(id => id, DnsRestore.ObserveRegistry, StringComparer.OrdinalIgnoreCase);
        var inspection = await DnsRestore.InspectAsync(() => Task.FromResult<IReadOnlyList<string>?>(ids),
            id => observed[id]);
        Assert.NotNull(inspection);
        Assert.Equal(ids.Count, inspection!.Rows.Count);
        Assert.Equal(observed.Count(pair => pair.Value.Servers != null), inspection.Readable);
        foreach (var row in inspection.Rows)
        {
            Assert.True(DnsRestore.IsAdapterId(row.Id));
            Assert.Equal(row.Evidence.Servers != null,
                row.Evidence.V4Value != null && row.Evidence.V6Value != null);
        }
        if (inspection.CanReviewChange) return; // observation available, not mutation certification
        // Use the exact live evidence, but replace EVERY mutating delegate.
        // Never change a real CI adapter or its actual journal.
        int writes = 0;
        var safe = new DnsHost(
            () => Task.FromResult<IReadOnlyList<string>?>(ids),
            () => Task.FromResult<IReadOnlyList<string>?>(ids),
            id => observed[id].Servers, _ => { writes++; return Task.FromResult(false); },
            () => null, _ => writes++, () => writes++);
        Assert.False(await DnsRestore.ApplyAsync(safe, Cloudflare));
        if (ids.Count > 0) Assert.False(await DnsRestore.RememberAsync(safe));
        Assert.Equal(0, writes);
        Console.WriteLine($"DNS mutation capability unavailable: {inspection.Readable}/{ids.Count} active adapter snapshots readable. No physical DNS change certified.");
    }

    [Fact]
    public async Task DnsInspectionRetainsKnownFamilyAndRejectsChangedTopology()
    {
        var row = new DnsRestore.RegistryObservation(null, "static", "missing-key", "1.1.1.1", null);
        Task<IReadOnlyList<string>?> Active() => Task.FromResult<IReadOnlyList<string>?>(new[] { Adapter });
        var result = await DnsRestore.InspectAsync(Active, _ => row);
        Assert.NotNull(result);
        Assert.False(result!.CanReviewChange);
        Assert.Equal(0, result.Readable);
        Assert.Equal("1.1.1.1", Assert.Single(result.Rows).Evidence.V4Value);
        int reads = 0;
        Assert.Null(await DnsRestore.InspectAsync(() => Task.FromResult<IReadOnlyList<string>?>(
            ++reads == 1 ? new[] { Adapter } : Array.Empty<string>()), _ => row));
        Assert.Null(await DnsRestore.InspectAsync(() => Task.FromResult<IReadOnlyList<string>?>(new[] { Adapter, Adapter }), _ => row));
    }

    [Fact]
    public async Task UnreadableDnsEvidenceNeverAllowsMutationOrJournal()
    {
        var net = new FakeNetwork();
        var host = net.Host with { Read = _ => null };
        Assert.False(await DnsRestore.ApplyAsync(host, Cloudflare));
        Assert.False(await DnsRestore.RememberAsync(host));
        Assert.Empty(net.Scripts);
        Assert.Null(net.Journal);
        Assert.Null(DnsRestore.ObserveRegistry("invalid-id").Servers);
    }

    [Fact]
    public async Task FirewallIsNotReplacedWithoutAVerifiedCopyAndOldCopiesAreBounded()
    {
        var folder = Directory.CreateTempSubdirectory("gw-fw").FullName;
        try
        {
            Task<bool> Export(string path) { File.WriteAllText(path, "policy"); return Task.FromResult(true); }
            var start = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            bool changed = false;
            Task<bool> Change() { changed = true; return Task.FromResult(true); }

            Assert.Equal(FirewallOutcome.BackupFailed, await FirewallBackup.ChangeAsync(folder, start, _ => Task.FromResult(true), _ => true, Change));
            Assert.Equal(FirewallOutcome.BackupFailed, await FirewallBackup.ChangeAsync(folder, start, Export, _ => false, Change));
            Assert.False(changed);
            File.Delete(Path.Combine(folder, FirewallBackup.NameFor(start)));
            Assert.Equal(FirewallOutcome.NoBackup, await FirewallBackup.RestoreAsync(folder, start, Export, _ => true, _ => Change()));

            for (int i = 1; i <= 7; i++)
                Assert.Equal(FirewallOutcome.Done, await FirewallBackup.ChangeAsync(folder, start.AddSeconds(i), Export, _ => true, Change));
            Assert.Equal(FirewallBackup.Keep, FirewallBackup.List(folder).Count);

            string? imported = null;
            Assert.Equal(FirewallOutcome.Done, await FirewallBackup.RestoreAsync(folder, start.AddSeconds(8), Export, _ => true,
                path => { imported = Path.GetFileName(path); return Task.FromResult(true); }));
            Assert.Equal(FirewallBackup.NameFor(start.AddSeconds(7)), imported);
            Assert.Equal(FirewallBackup.NameFor(start.AddSeconds(8)), Path.GetFileName(FirewallBackup.List(folder)[0]));
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public void PhotoViewerTouchesOnlyItsOwnAssociationAndSignInChangesRollBack()
    {
        var path = @"Software\GearWinTests\" + Guid.NewGuid().ToString("N");
        try
        {
            using (var seed = Registry.CurrentUser.CreateSubKey(path))
                seed.SetValue(".tif", "PhotoViewer.FileAssoc.Tiff");
            Assert.True(BloatwareService.SetPhotoViewerAssociation(Registry.CurrentUser, path, install: true));
            Assert.True(BloatwareService.SetPhotoViewerAssociation(Registry.CurrentUser, path, install: false));
            using var key = Registry.CurrentUser.OpenSubKey(path, writable: true)!;
            Assert.Equal(new[] { ".tif" }, key.GetValueNames());
            key.SetValue(".jpg", "Other.Viewer");
            Assert.False(BloatwareService.SetPhotoViewerAssociation(Registry.CurrentUser, path, install: true));
            Assert.False(BloatwareService.SetPhotoViewerAssociation(Registry.CurrentUser, path, install: false));
            Assert.Equal("Other.Viewer", key.GetValue(".jpg"));

            key.SetValue("AutoAdminLogon", "0");
            key.SetValue("DefaultUserName", "before");
            var changes = new (string, string?)[] { ("DefaultUserName", "after"), ("DefaultPassword", "synthetic"), ("AutoAdminLogon", "1") };
            Assert.Throws<IOException>(() => AdvancedToolsService.ApplyRegistryStrings(key, changes, (target, name, value) =>
            {
                if (name == "AutoAdminLogon") throw new IOException("synthetic");
                target.SetValue(name, value!);
            }));
            Assert.Equal("before", key.GetValue("DefaultUserName"));
            Assert.Null(key.GetValue("DefaultPassword"));
            Assert.True(AdvancedToolsService.ApplyRegistryStrings(key, changes));
            Assert.Equal("1", key.GetValue("AutoAdminLogon"));
        }
        finally { Registry.CurrentUser.DeleteSubKeyTree(path, throwOnMissingSubKey: false); }
    }
}
