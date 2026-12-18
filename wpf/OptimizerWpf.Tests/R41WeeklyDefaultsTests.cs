using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

// Pure source-level regressions from the old maintenance release. No scheduled
// task registration, elevation, filesystem or host mutation in these tests.
public class R41WeeklyDefaultsTests
{
    private static string Weekly() => TaskSchedulerService.BuildWeeklyTaskXml(@"C:\GearWin\GearWin.exe",
        "--auto-maintenance", "S-1-5-18", "Maintenance");

    private static string Exported(string xml)
    {
        foreach (var element in new[] { "<Enabled>true</Enabled>", "<RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>", "<WakeToRun>false</WakeToRun>" })
            xml = xml.Replace(element, "");
        return xml;
    }

    [Fact]
    public void OmittedSchemaDefaultsRemainEquivalent() =>
        Assert.True(TaskSchedulerService.RegistrationMatches(Weekly(), Exported(Weekly())));

    [Theory]
    [InlineData("<ExecutionTimeLimit>PT0S</ExecutionTimeLimit>")]
    [InlineData("<DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>")]
    [InlineData("<StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>")]
    [InlineData("<StartWhenAvailable>true</StartWhenAvailable>")]
    [InlineData("<RunLevel>HighestAvailable</RunLevel>")]
    public void NonDefaultOmissionsAreNotEquivalent(string element)
    {
        var expected = Weekly();
        Assert.Contains(element, expected);
        Assert.False(TaskSchedulerService.RegistrationMatches(expected, Exported(expected).Replace(element, "")));
    }

    [Fact]
    public void LogRetentionKeepsNewestText()
    {
        Assert.Equal("abcd", AdvancedToolsService.BoundedLog("ab", "cd", 4));
        Assert.Equal("cdef", AdvancedToolsService.BoundedLog("abcd", "ef", 4));
    }
}
