using System.IO;
using System.Text.RegularExpressions;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public class StatusOwnedResultTests
{
    private static string Labelled(string key) => LanguageService.T("Core_TweakChange") + ": " + LanguageService.T(key);

    [Theory]
    [InlineData(true, "Sys_Completed")]
    [InlineData(false, "Adv_OpNotConfirmed")]
    public async Task ConfirmedAndUnconfirmedOutcomesStayVisible(bool confirmed, string key)
    {
        var state = new StatusService.State();

        Assert.Equal(confirmed, await state.RunOwnedAsync("Core_TweakChange", () => Task.FromResult(confirmed), "Adv_OpNotConfirmed"));

        Assert.Equal(0, state.Capture().Count);
        Assert.Equal(Labelled(key), state.Capture().Completion);
    }

    [Fact]
    public async Task FailureAndCancellationAreRecordedAndStillThrow()
    {
        var state = new StatusService.State();

        await Assert.ThrowsAsync<InvalidOperationException>(() => state.RunOwnedAsync("Core_TweakChange",
            () => throw new InvalidOperationException("private path"), "Adv_OpNotConfirmed"));
        Assert.Equal(Labelled("Adv_OpNotConfirmed"), state.Capture().Completion);

        await Assert.ThrowsAsync<OperationCanceledException>(() => state.RunOwnedAsync("Core_TweakChange",
            () => throw new OperationCanceledException(), "Adv_OpNotConfirmed"));
        Assert.Equal(LanguageService.T("Err_Cancelled"), state.Capture().Completion);
        Assert.Equal(0, state.Capture().Count);
    }

    // Each of these changes the system; the outcome must outlive the busy entry.
    [Theory]
    [InlineData("TweaksView", "ToggleTweak_Click")]
    [InlineData("TweaksView", "BtnLowResourceProfile_Click")]
    [InlineData("TweaksView", "ApplyShellToggleAsync")]
    [InlineData("TweaksView", "ConfirmAndApplyVisual")]
    [InlineData("TweaksView", "BtnAddCustomMenuItem_Click")]
    [InlineData("TweaksView", "BtnRemoveCustomMenuItem_Click")]
    [InlineData("AdvancedView", "RunWslActionAsync")]
    [InlineData("AdvancedView", "RunObservedMaintenanceAsync")]
    [InlineData("AdvancedView", "BtnCleanXbox_Click")]
    [InlineData("AdvancedView", "BtnRemoveGhostDevice_Click")]
    [InlineData("AdvancedView", "ToggleScheduledTask_Click")]
    [InlineData("NetworkView", "ToggleFirewallRule_Click")]
    [InlineData("OptimizationView", "ToggleNightlyUpdates_Click")]
    [InlineData("OptimizationView", "BtnInstallSdi_Click")]
    [InlineData("OptimizationView", "BtnDeleteStoreDriver_Click")]
    [InlineData("GamesMediaView", "BtnRecoverSaves_Click")]
    public void SystemChangingActionsPublishOwnedResults(string view, string method)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "OptimizerWpf", "Views"))) dir = dir.Parent;
        var source = File.ReadAllText(Path.Combine(dir!.FullName, "OptimizerWpf", "Views", view + ".xaml.cs"));
        var start = Regex.Match(source, @"^ +(private|internal|public)[^=\r\n]*\b" + method + @"\(", RegexOptions.Multiline);
        Assert.True(start.Success, method);
        var next = Regex.Match(source[(start.Index + start.Length)..], @"^        (private|internal|public) ", RegexOptions.Multiline);
        var body = next.Success ? source.Substring(start.Index, start.Length + next.Index) : source[start.Index..];
        Assert.Contains("StatusService.RunOwnedAsync(", body);
    }
}
