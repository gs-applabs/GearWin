namespace GearWin.Migration.Tests;

public sealed class LinuxPlatformReviewTests
{
    [Theory]
    [InlineData(PackageManager.Apt, "apt-get", "list", "--upgradable")]
    [InlineData(PackageManager.Pacman, "pacman", "-Qu", "--color")]
    [InlineData(PackageManager.Zypper, "zypper", "--no-refresh", "list-updates")]
    [InlineData(PackageManager.Apk, "apk", "--no-network", "version")]
    [InlineData(PackageManager.Dnf, "dnf5", "--cacheonly", "check-upgrade")]
    public void QueryUsesFixedLocalReadArguments(PackageManager manager, string command, string a, string b)
    {
        var query = PackageVerifier.LinuxUpdateQuery(new(manager, command));
        Assert.NotNull(query);
        Assert.StartsWith("/", query.Value.Executable, StringComparison.Ordinal); // Unix path on every host OS
        Assert.Contains(a, query.Value.Arguments);
        Assert.Contains(b, query.Value.Arguments);
        Assert.DoesNotContain("install", query.Value.Arguments);
        Assert.DoesNotContain("sudo", query.Value.Arguments);
        Assert.DoesNotContain("--refresh", query.Value.Arguments);
    }
    [Theory]
    [InlineData(PackageManager.Winget)]
    [InlineData(PackageManager.Snap)]
    [InlineData(PackageManager.Flatpak)]
    [InlineData(PackageManager.NixOs)]
    public void UnsupportedBackendNeverReceivesAnotherManagersCommand(PackageManager manager)
    {
        Assert.Null(PackageVerifier.LinuxUpdateQuery(new(manager, "/tmp/untrusted")));
    }
    [Fact]
    public void LocalOutputIsBoundedAndStrippedOfControlCharacters()
    {
        var output = PackageVerifier.UpdateLines("Listing...\npackage\u001b\u200e\n" + string.Join('\n', Enumerable.Repeat(new string('x',1100), 3000)));
        Assert.Equal(2048, output.Count);
        Assert.Equal("package", output[1]);
        Assert.Equal(1000, output[2].Length);
    }
    [Fact]
    public void UnknownNetworkCounterIsNotZero()
    {
        Assert.Null(LinuxNetworkInventory.Nonnegative(-1));
        Assert.Equal(0L, LinuxNetworkInventory.Nonnegative(0));
        Assert.Equal(42L, LinuxNetworkInventory.Nonnegative(42));
        if (!OperatingSystem.IsLinux()) return;
        var result = LinuxNetworkInventory.Read(CancellationToken.None);
        Assert.True(result.Interfaces.Count <= LinuxNetworkInventory.MaxInterfaces);
        Assert.All(result.Interfaces, item => Assert.True(item.ReceivedBytes is null or >= 0));
    }
}
