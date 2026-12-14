using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using OptimizerWpf.Services;
using Xunit;

namespace OptimizerWpf.Tests;

// Synthetic adapters only; no network setting of this computer is read or changed.
public class StaticAddressRestoreTests
{
    private const string A = "{11111111-1111-1111-1111-111111111111}";
    private const string B = "{22222222-2222-2222-2222-222222222222}";

    private static readonly StaticIpv4 Manual = StaticIpv4.Create(new[] { ("192.168.10.20", 24) }, new[] { "192.168.10.1" })!;

    private sealed class Fake
    {
        public Dictionary<string, StaticIpv4> Adapters = new() { [A] = Manual, [B] = StaticIpv4.Automatic };
        public StaticIpJournal? Journal;
        public List<string> Scripts = new();
        public bool RunSucceeds = true;

        public StaticIpHost Host => new(
            () => Task.FromResult<IReadOnlyList<string>?>(Adapters.Keys.ToList()),
            id => Adapters.TryGetValue(id, out var value) ? value : null,
            script =>
            {
                Scripts.Add(script);
                if (RunSucceeds) Adapters[A] = Manual;
                return Task.FromResult(RunSucceeds);
            },
            () => Journal, journal => Journal = journal, () => Journal = null);
    }

    [Fact]
    public async Task ManualSettingsAreRecordedAndPutBackAfterAReset()
    {
        var fake = new Fake();
        Assert.True(await StaticAddressRestore.RememberAsync(fake.Host));
        Assert.Equal(A, Assert.Single(fake.Journal!.Adapters).Id);

        fake.Adapters[A] = StaticIpv4.Automatic;
        // A second reset before the restore must not lose the record.
        Assert.True(await StaticAddressRestore.RememberAsync(fake.Host));
        var result = await StaticAddressRestore.RestoreAsync(fake.Host);
        Assert.Equal(new DnsRestoreResult(1, 0, 0), result);
        Assert.Null(fake.Journal);
        var script = Assert.Single(fake.Scripts);
        Assert.Contains("-IPAddress '192.168.10.20' -PrefixLength 24", script);
        Assert.Contains("-NextHop '192.168.10.1'", script);
        Assert.Contains("-Dhcp Enabled", script);
    }

    [Fact]
    public async Task LaterManualSettingsAreKeptAndAFailureStaysRecorded()
    {
        var fake = new Fake();
        await StaticAddressRestore.RememberAsync(fake.Host);
        fake.Adapters[A] = StaticIpv4.Create(new[] { ("10.0.0.5", 8) }, Array.Empty<string>())!;
        Assert.Equal(new DnsRestoreResult(0, 1, 0), await StaticAddressRestore.RestoreAsync(fake.Host));
        Assert.Empty(fake.Scripts);
        Assert.Null(fake.Journal);

        fake.Adapters[A] = Manual;
        await StaticAddressRestore.RememberAsync(fake.Host);
        fake.Adapters[A] = StaticIpv4.Automatic;
        fake.RunSucceeds = false;
        Assert.Equal(new DnsRestoreResult(0, 0, 1), await StaticAddressRestore.RestoreAsync(fake.Host));
        Assert.NotNull(fake.Journal);
    }

    [Fact]
    public async Task StrictBulkRestoreRetainsExternallyChangedStaticAddress()
    {
        var fake = new Fake();
        Assert.True(await StaticAddressRestore.RememberAsync(fake.Host));
        var external = StaticIpv4.Create(new[] { ("10.0.0.5", 8) }, Array.Empty<string>())!;
        fake.Adapters[A] = external;
        Assert.Equal(new DnsRestoreResult(0, 1, 0), await StaticAddressRestore.RestoreAsync(fake.Host, retainConflicts: true));
        Assert.Equal(external, fake.Adapters[A]);
        Assert.Empty(fake.Scripts);
        Assert.NotNull(fake.Journal);
        fake.Adapters[A] = StaticIpv4.Automatic;
        Assert.Equal(new DnsRestoreResult(1, 0, 0), await StaticAddressRestore.RestoreAsync(fake.Host, retainConflicts: true));
        Assert.Null(fake.Journal);
    }

    [Fact]
    public async Task AnUnreadableAdapterBlocksTheRecord()
    {
        var fake = new Fake();
        var host = fake.Host with { Read = _ => null };
        Assert.False(await StaticAddressRestore.RememberAsync(host));
        Assert.Null(fake.Journal);
    }

    [Theory]
    [InlineData("255.255.255.0", 24)]
    [InlineData("255.255.255.255", 32)]
    [InlineData("255.0.255.0", null)]
    [InlineData("0.0.0.0", null)]
    [InlineData("255.255.255", null)]
    public void SubnetMasksBecomePrefixLengths(string mask, int? prefix) => Assert.Equal(prefix, StaticIpv4.PrefixOf(mask));

    [Fact]
    public void OnlyCanonicalAddressesReachTheScript()
    {
        Assert.Null(StaticIpv4.Create(new[] { ("1.2.3.4'; whoami", 24) }, Array.Empty<string>()));
        Assert.Null(StaticIpv4.Create(new[] { ("10.1", 24) }, Array.Empty<string>()));
        Assert.Throws<ArgumentException>(() => StaticAddressRestore.RestoreScript(A, new StaticIpv4("1.2.3.4/24", "x")));
        Assert.Throws<ArgumentException>(() => StaticAddressRestore.RestoreScript("{bad}", Manual));
        Assert.False(StaticAddressRestore.Validate(new StaticIpJournal(1, new() { new(A, StaticIpv4.Automatic) })));
    }
}
