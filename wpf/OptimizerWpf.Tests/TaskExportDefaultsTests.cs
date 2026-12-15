using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

// The shape Windows returns from "schtasks /Query /XML": elements holding their default are left out.
public class TaskExportDefaultsTests
{
    private const string Sid = "S-1-5-21-1-2-3-1001";

    private static string Delayed() => TaskSchedulerService.BuildLogonTaskXml(@"C:\Apps\example.exe", "--test", 90, Sid,
        "GearWin - delayed startup: Example", elevated: false);

    private static string Weekly() => TaskSchedulerService.BuildWeeklyTaskXml(@"C:\GearWin\GearWin.exe",
        "--auto-maintenance", "S-1-5-18", "Maintenance");

    private static string AsExported(string xml)
    {
        foreach (var element in new[]
        {
            "<Enabled>true</Enabled>", "<RunLevel>LeastPrivilege</RunLevel>",
            "<RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>", "<WakeToRun>false</WakeToRun>"
        }) xml = xml.Replace(element, "");
        return xml;
    }

    [Fact]
    public void ExportedTasksWithOmittedDefaultsMatchWhatWasRequested()
    {
        Assert.True(TaskSchedulerService.DelayedRegistrationMatches(Delayed(), AsExported(Delayed())));
        Assert.True(TaskSchedulerService.RegistrationMatches(Weekly(), AsExported(Weekly())));
    }

    // An omitted element means its default, so it is refused when GearWin asked for something else.
    [Theory]
    [InlineData("<ExecutionTimeLimit>PT0S</ExecutionTimeLimit>")]
    [InlineData("<DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>")]
    [InlineData("<StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>")]
    [InlineData("<StartWhenAvailable>true</StartWhenAvailable>")]
    public void OmittedNonDefaultSettingsAreRefused(string element)
    {
        Assert.False(TaskSchedulerService.DelayedRegistrationMatches(Delayed(), AsExported(Delayed()).Replace(element, "")));
        Assert.False(TaskSchedulerService.RegistrationMatches(Weekly(), AsExported(Weekly()).Replace(element, "")));
    }

    [Fact]
    public void ElevationAndDisabledOrRepeatedElementsAreStillRefused()
    {
        var delayed = AsExported(Delayed());
        foreach (var changed in new[]
        {
            delayed.Replace("</Principal>", "<RunLevel>HighestAvailable</RunLevel></Principal>"),
            delayed.Replace("</LogonTrigger>", "<Enabled>false</Enabled></LogonTrigger>"),
            delayed.Replace("</Settings>", "<Enabled>false</Enabled></Settings>"),
            delayed.Replace("</Settings>", "<WakeToRun>false</WakeToRun><WakeToRun>false</WakeToRun></Settings>")
        }) Assert.False(TaskSchedulerService.DelayedRegistrationMatches(Delayed(), changed));
        Assert.False(TaskSchedulerService.RegistrationMatches(Weekly(),
            AsExported(Weekly()).Replace("<RunLevel>HighestAvailable</RunLevel>", "")));
    }
}
