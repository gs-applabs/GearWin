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
    public void DnsAdapterSelectionRequiresPositiveDisabledBindingsAndAbsentKeys()
    {
        var script = DnsRestore.ActiveDnsAdapterScript;
        Assert.Contains("Get-NetAdapterBinding", script);
        Assert.Contains("ms_tcpip'", script);
        Assert.Contains("ms_tcpip6'", script);
        Assert.Contains("$own.Count -gt 0 -and $ip.Count -eq 0 -and -not $k4 -and -not $k6", script);
        Assert.Contains("$ErrorActionPreference='Stop'", script);
    }

    // The adapter filter itself, run against synthetic links in place of the Windows cmdlets.
    [Theory]
    [InlineData("ms_tcpip=True;ms_tcpip6=True", false, true)]
    [InlineData("ms_tcpip=False;ms_tcpip6=False", false, false)]
    [InlineData("vms_pp=True", false, false)]                    // no TCP/IP binding at all
    [InlineData("vms_pp=True", true, true)]                      // saved DNS keys keep it in scope
    [InlineData("ms_tcpip=True", false, true)]
    [InlineData("ms_tcpip=False;ms_tcpip6=True", false, true)]
    [InlineData("", false, true)]                                // unknown bindings stay fail-closed
    public async Task OnlyPositivelyNonIpLinksLeaveTheDnsScope(string bindings, bool hasKeys, bool listed)
    {
        const string id = "{11111111-2222-3333-4444-555555555555}";
        var rows = string.Join(",", bindings.Split(';', StringSplitOptions.RemoveEmptyEntries).Select(b => b.Split('='))
            .Select(b => $"[pscustomobject]@{{Name='test';ComponentID='{b[0]}';Enabled=${b[1].ToLowerInvariant()}}}"));
        var mocks = $"function Get-NetAdapter {{ [pscustomobject]@{{Name='test';Status='Up';InterfaceGuid='{id}'}} }}; " +
            $"function Get-NetAdapterBinding {{ param($Name, [switch]$AllBindings) @({rows}) }}; " +
            $"function Test-Path {{ param($LiteralPath) ${(hasKeys ? "true" : "false")} }}; ";

        var run = await RecoveryMetadataProbe.ReadPowerShellInventoryAsync(mocks + DnsRestore.ActiveDnsAdapterScript);

        Assert.True(run.Success, run.Output);
        Assert.Equal(listed ? new[] { id } : Array.Empty<string>(), DnsRestore.ParseAdapterIds(run.Output));
    }

    [Fact]
    public async Task WindowsListsActiveAdaptersAndTheirStaticServers()
    {
        // Read only.
        var ids = await DnsRestore.WindowsHost().ActiveAdapters();
        Assert.NotNull(ids);
        var unreadable = ids!.Where(id => DnsRestore.ObserveRegistry(id).Servers == null).ToArray();
        if (unreadable.Length == 0) return;
        // Name the link and its bindings, so a runner-only failure says what it is.
        var details = new List<string>();
        foreach (var id in unreadable.Where(DnsRestore.IsAdapterId))
        {
            var observation = DnsRestore.ObserveRegistry(id);
            var link = await RecoveryMetadataProbe.ReadPowerShellInventoryAsync(
                "$ErrorActionPreference='Stop'; $a=Get-NetAdapter | Where-Object InterfaceGuid -eq '" + id + "'; " +
                "\"$($a.InterfaceDescription); virtual=$($a.Virtual); \" + " +
                "((Get-NetAdapterBinding -Name $a.Name -AllBindings | ForEach-Object { \"$($_.ComponentID)=$($_.Enabled)\" }) -join ',')");
            details.Add($"IPv4={observation.V4State}; IPv6={observation.V6State}; {link.Output.Trim()}");
        }
        Assert.Fail("Static DNS evidence unavailable, mutation remains blocked: " + string.Join(" | ", details));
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
