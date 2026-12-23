namespace GearWin.Migration.Tests;

public sealed class LinuxSystemInventoryTests
{
    [Fact]
    public void ProcessStatusUsesResidentBytesAndDoesNotInventMissingMetrics()
    {
        var row = LinuxSystemInventory.ParseProcess(42,"Name:\tworker\nPid:\t42\nState:\tS (sleeping)\nVmRSS:\t8 kB\nThreads:\t3");
        Assert.NotNull(row);
        Assert.Equal(8192L,row.ResidentBytes);
        Assert.Equal(3,row.Threads);
        Assert.Null(LinuxSystemInventory.ParseProcess(43,"Pid: 42"));
        Assert.Null(LinuxSystemInventory.ParseProcess(42,"Pid: 42\nVmRSS: 8 MB")!.ResidentBytes);
        Assert.Equal(0L,LinuxSystemInventory.ParseProcess(42,"Pid: 42\nVmRSS: 0 kB")!.ResidentBytes);
    }
    [Fact]
    public void UserHiddenStartupEntryMasksSystemEntryWithoutExecutingIt()
    {
        var result = LinuxSystemInventory.CollectStartup(new (string,string,string?)[]
        {
            ("a.desktop","User","[Desktop Entry]\nHidden=true"),
            ("a.desktop","System","[Desktop Entry]\nType=Application\nName=System A\nExec=/bin/false"),
            ("b.desktop","System","[Desktop Entry]\nType=Application\nName=B\nOnlyShowIn=GNOME;"),
            ("c.desktop","User",null),
            ("c.desktop","System","[Desktop Entry]\nType=Application\nName=C")
        },CancellationToken.None);
        Assert.Equal(2,result.Rows.Count);
        Assert.True(result.Rows[0].Hidden);
        Assert.Equal("User",result.Rows[0].Scope);
        Assert.True(result.Rows[1].HasDesktopConditions);
        Assert.True(result.Incomplete);
    }
    [Fact]
    public void ModuleReviewPreservesKernelEvidenceOnly()
    {
        var result = LinuxSystemInventory.ParseModules("example 4096 0 - Live 0x1234\ninvalid! 2 0\n");
        var row = Assert.Single(result.Rows);
        Assert.Equal("example",row.Name);
        Assert.Equal(4096L,row.SizeBytes);
        Assert.Equal(0L,row.ReferenceCount);
        Assert.True(result.Incomplete);
        Assert.False(LinuxSystemInventory.ParseModules(null).SourceReadable);
    }
    [Theory]
    [InlineData("systemd")]
    [InlineData("openrc")]
    public void ServiceReviewUsesOnlyNativeReadCommands(string manager)
    {
        var query = LinuxSystemInventory.ServiceQuery(manager);
        Assert.NotNull(query);
        Assert.StartsWith("/", query.Value.Executable, StringComparison.Ordinal); // Unix path on every host OS
        Assert.DoesNotContain("start",query.Value.Arguments);
        Assert.DoesNotContain("stop",query.Value.Arguments);
        Assert.DoesNotContain("enable",query.Value.Arguments);
        Assert.Null(LinuxSystemInventory.ServiceQuery("windows"));
    }
    [Fact]
    public void ActualProcInventoryRemainsBounded()
    {
        if (!OperatingSystem.IsLinux()) return;
        var result = LinuxSystemInventory.Processes(CancellationToken.None);
        Assert.True(result.SourceReadable);
        Assert.InRange(result.Rows.Count,1,LinuxSystemInventory.MaxProcesses);
        Assert.All(result.Rows,row=>Assert.True(row.Pid>0));
    }
}
