namespace GearWin.Migration.Tests;

public sealed class LinuxSmartReaderTests
{
    private static string Json(string device = "/dev/sda", int status = 0) =>
        $$"""{"json_format_version":[1,0],"smartctl":{"exit_status":{{status}}},"device":{"name":"{{device}}","protocol":"ATA"},"smart_status":{"passed":true},"serial_number":"PRIVATE_SERIAL"}""";
    private static LinuxSmartReader.Identity Identity(string _) => new(8,0,42);
    private static string Tool() => "/usr/sbin/smartctl";

    [Theory]
    [InlineData("sda1")]
    [InlineData("/dev/sda")]
    [InlineData("../sda")]
    [InlineData("--scan")]
    [InlineData("dm-0")]
    [InlineData("loop0")]
    [InlineData("nvme0n1p2")]
    public async Task RejectsNonWholeDeviceNamesBeforeQuery(string name)
    {
        await Assert.ThrowsAsync<ArgumentException>(() => LinuxSmartReader.ObserveAsync(name,
            _ => throw new Exception("No identity read"), Tool, (_,_,_) => throw new Exception("No process"), CancellationToken.None));
    }

    [Fact]
    public void OnlyFixedExecutableAndReadArgumentsAreAllowed()
    {
        var start = LinuxSmartReader.StartInfo(Tool(), "nvme0n1");
        Assert.False(start.UseShellExecute);
        Assert.Equal(new[] { "-j", "-H", "-A", "/dev/nvme0n1" }, start.ArgumentList);
        Assert.Throws<ArgumentException>(() => LinuxSmartReader.StartInfo("/tmp/smartctl", "sda"));
    }

    [Fact]
    public void NativeTypeProbeRejectsRegularFilesCharacterDevicesAndSymlinks()
    {
        if (!LinuxTransferFile.Supported) return;
        var path = Path.Combine(Path.GetTempPath(), "gearwin-smart-type-" + Guid.NewGuid().ToString("N"));
        var link = path + ".link";
        try
        {
            File.WriteAllText(path, "fixture");
            File.CreateSymbolicLink(link, path);
            Assert.Null(LinuxTransferFile.BlockIdentity(path));
            Assert.Null(LinuxTransferFile.BlockIdentity(link));
            Assert.Null(LinuxTransferFile.BlockIdentity("/dev/null"));
            Assert.Null(LinuxTransferFile.BlockIdentity(path + ".missing"));
        }
        finally { File.Delete(link); File.Delete(path); }
    }

    [Fact]
    public void ReportKeepsFailedLiveReadSeparateFromImportedPass()
    {
        var imported = LinuxSmartEvidence.Parse(Json());
        var snapshot = new LinuxHealthSnapshot(1, DateTimeOffset.UtcNow, "fixture", null, 500,
            new(null,null,null,null), null,null, new(false,true,Array.Empty<LinuxThermalZone>()))
        {
            LiveSmart = new("sda","DeviceIdentityUnavailable",DateTimeOffset.UtcNow,null),
            ImportedSmart = imported
        };
        var html = LinuxHealthReport.Render(snapshot);
        int start = html.IndexOf("Selected device SMART observation", StringComparison.Ordinal);
        int end = html.IndexOf("Imported SMART report", StringComparison.Ordinal);
        Assert.True(start >= 0 && end > start);
        var live = html[start..end];
        Assert.Contains("Device identity unavailable",live);
        Assert.DoesNotContain("Pass reported",live);
        Assert.Contains("Pass reported",html[end..]);
        Assert.Contains("Not a live device observation",html[end..]);
        Assert.DoesNotContain("PRIVATE_SERIAL",html);
    }

    [Fact]
    public async Task MissingIdentityOrToolNeverStartsProcess()
    {
        Task<LinuxSmartReader.CommandResult> Forbidden(string a,string b,CancellationToken c) => throw new Exception("No process");
        var unknown = await LinuxSmartReader.ObserveAsync("sda", _=>null, Tool, Forbidden, CancellationToken.None);
        Assert.Equal("DeviceIdentityUnavailable", unknown.Status);
        Assert.Null(unknown.Evidence);
        var absent = await LinuxSmartReader.ObserveAsync("sda", Identity, ()=>null, Forbidden, CancellationToken.None);
        Assert.Equal("SmartctlUnavailable", absent.Status);
    }

    [Fact]
    public async Task FreshIdentityAndMatchingReportAreRequired()
    {
        Task<LinuxSmartReader.CommandResult> Good(string a,string b,CancellationToken c) =>
            Task.FromResult(new LinuxSmartReader.CommandResult(0, Json(), false));
        var good = await LinuxSmartReader.ObserveAsync("sda", Identity, Tool, Good, CancellationToken.None);
        Assert.Equal("ReportReturned", good.Status);
        Assert.Equal(true, good.Evidence!.ReportedPassed);
        int reads=0;
        var changed = await LinuxSmartReader.ObserveAsync("sda", _=>new(8,0,(ulong)++reads), Tool, Good, CancellationToken.None);
        Assert.Equal("DeviceIdentityChanged", changed.Status);
        Assert.Null(changed.Evidence);
        var wrong = await LinuxSmartReader.ObserveAsync("sda", Identity, Tool,
            (_,_,_)=>Task.FromResult(new LinuxSmartReader.CommandResult(0,Json("/dev/sdb"),false)),CancellationToken.None);
        Assert.Equal("ReadUnavailable", wrong.Status);
        Assert.Null(wrong.Evidence);
        var mismatch = await LinuxSmartReader.ObserveAsync("sda", Identity, Tool,
            (_,_,_)=>Task.FromResult(new LinuxSmartReader.CommandResult(8,Json(),false)),CancellationToken.None);
        Assert.Equal("ExitStatusMismatch", mismatch.Status);
    }

    [Fact]
    public async Task PartialTimeoutAndCancellationAreNotHealthCertification()
    {
        var partial = await LinuxSmartReader.ObserveAsync("sda", Identity, Tool,
            (_,_,_)=>Task.FromResult(new LinuxSmartReader.CommandResult(2,Json(status:2),false)),CancellationToken.None);
        Assert.Equal("AcquisitionIncomplete", partial.Status);
        Assert.True(partial.Evidence!.AcquisitionIncomplete);
        var timeout = await LinuxSmartReader.ObserveAsync("sda", Identity, Tool,
            (_,_,_)=>throw new TimeoutException(),CancellationToken.None);
        Assert.Equal("TimedOut", timeout.Status);
        Assert.Null(timeout.Evidence);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => LinuxSmartReader.ObserveAsync("sda", Identity, Tool,
            (_,_,_)=>throw new Exception("No process"),new CancellationToken(true)));
    }
}
