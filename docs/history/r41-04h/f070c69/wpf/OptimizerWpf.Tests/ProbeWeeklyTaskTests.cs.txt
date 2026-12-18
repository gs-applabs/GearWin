using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

// Probe of the released 7.1.0.3 code; disposable hosted runner only.
public class ProbeWeeklyTaskTests
{
    [Fact]
    public async Task ReleasedWeeklyMaintenanceTaskIsConfirmed()
    {
        if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true" ||
            Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT") != "github-hosted") return;

        string task = "GearWinFixture-Weekly-" + Guid.NewGuid().ToString("N");
        var xml = TaskSchedulerService.BuildWeeklyTaskXml(Environment.ExpandEnvironmentVariables(@"%SystemRoot%\System32\cmd.exe"),
            "/c exit 0", TaskSchedulerService.CurrentUserId(), "GearWin fixture");
        try
        {
            bool created = await TaskSchedulerService.CreateAsync(task, xml, replace: false);
            var (found, registered) = await RecoveryMetadataProbe.TaskQueryAsync(task, xml: true);
            Assert.True(created, $"PROBE found={found}\n{registered}");
        }
        finally
        {
            if (await TaskSchedulerService.ExistsAsync(task)) await TaskSchedulerService.DeleteAsync(task);
        }
    }
}
