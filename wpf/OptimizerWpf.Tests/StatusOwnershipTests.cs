using System.IO;
using System.Text.RegularExpressions;

namespace OptimizerWpf.Tests;

public class StatusOwnershipTests
{
    // G03: an unowned busy entry stays on screen for hours when its operation throws.
    // Application code owns a scope, or reports a notice.
    [Fact]
    public void ApplicationCodeUsesOwnedStatusScopesOnly()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "OptimizerWpf", "Services"))) dir = dir.Parent;
        var root = Path.Combine(dir!.FullName, "OptimizerWpf");
        var offenders = new List<string>();
        foreach (var file in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(root, file).Replace('\\', '/');
            if (relative.StartsWith("bin/") || relative.StartsWith("obj/") || relative == "Services/StatusService.cs") continue;
            if (File.ReadLines(file).Any(line => !line.TrimStart().StartsWith("//") &&
                    Regex.IsMatch(line, @"StatusService\.Set(Busy|Idle)\("))) offenders.Add(relative);
        }
        Assert.True(offenders.Count == 0, string.Join(", ", offenders));
    }

    [Fact]
    public void RetainedStatusDoesNotCaptureDeepUninstallViewOrRawProfileException()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "OptimizerWpf", "Views"))) dir = dir.Parent;
        var root = Path.Combine(dir!.FullName, "OptimizerWpf", "Views");
        var bloatware = File.ReadAllText(Path.Combine(root, "BloatwareView.xaml.cs"));
        Assert.DoesNotContain("busy.UpdateLocalized(() =>", bloatware);
        Assert.Contains("busy.EndKey(\"Bloatware_UninstallRestoreFailed\")", bloatware);
        var optimization = File.ReadAllText(Path.Combine(root, "OptimizationView.xaml.cs"));
        Assert.DoesNotContain("StatusService.Report(failure.Message)", optimization);
    }

    [Fact]
    public void DiskDrilldownOwnsLocalizedCompletionOnAllReadOutcomes()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "OptimizerWpf", "Views"))) dir = dir.Parent;
        var source = File.ReadAllText(Path.Combine(dir!.FullName, "OptimizerWpf", "Views", "DiskDrilldownWindow.xaml.cs"));
        Assert.Contains("using var activity = StatusService.BeginKeyScope(\"Drilldown_InProgress\")", source);
        Assert.Contains("activity.EndFormat(\"Disk_Skipped\"", source);
        Assert.Contains("activity.EndFormat(\"Drill_Summary\"", source);
        Assert.Contains("activity.EndKey(\"Err_Cancelled\")", source);
        Assert.Contains("activity.EndKey(\"Drill_Failed\")", source);
    }

    [Theory]
    [InlineData(true, true, true, "Bloatware_CompletedSuffix")]
    [InlineData(true, false, false, "Bloatware_RemovedSuffix")]
    [InlineData(true, null, true, "Bloatware_InstallStateUnconfirmed")]
    [InlineData(true, false, true, "Bloatware_InstallStateUnconfirmed")]
    [InlineData(false, true, true, "Bloatware_FailedSuffix")]
    public void RecommendedMutationOutcomeRequiresObservedState(bool command, bool? observed, bool expected, string key) =>
        Assert.Equal(key, OptimizerWpf.Views.BloatwareView.RecommendedOutcomeKey(command, observed, expected));

    [Fact]
    public void BuiltinActionsRejectUnlistedOrWildcardNames()
    {
        Assert.Equal("Microsoft.BingNews", OptimizerWpf.Services.BloatwareService.BuiltinPackageName("BingNews"));
        Assert.Null(OptimizerWpf.Services.BloatwareService.BuiltinPackageName("*"));
        Assert.Null(OptimizerWpf.Services.BloatwareService.BuiltinPackageName("Microsoft.WindowsStore"));
    }

    [Fact]
    public void RecoveryAndCleanupPublishOwnedResultsRatherThanBareNotices()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "OptimizerWpf", "Views"))) dir = dir.Parent;
        var root = Path.Combine(dir!.FullName, "OptimizerWpf", "Views");
        var system = File.ReadAllText(Path.Combine(root, "SystemView.xaml.cs"));
        Assert.Contains("busy.EndKey(\"Sys_DupCanceled\")", system);
        Assert.Contains("busy.EndParts(partial)", system);
        Assert.Contains("busy.EndParts(parts)", system);
        Assert.Contains("StatusService.ReportBackgroundParts(UserError.StatusParts(ex))", system);
        var optimization = File.ReadAllText(Path.Combine(root, "OptimizationView.xaml.cs"));
        Assert.Contains("StatusService.BeginKeyScope(\"Pwr_Restore\")", optimization);
        Assert.Contains("activity.EndFormat(\"Opt_UninstallDone\"", optimization);
        Assert.Contains("StatusService.Part.Format(\"Opt_UninstallFailed\"", optimization);
    }

    [Fact]
    public void NetworkAndMigrationPublishExplicitOwnedOutcomes()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "OptimizerWpf", "Views"))) dir = dir.Parent;
        var root = Path.Combine(dir!.FullName, "OptimizerWpf", "Views");
        var network = File.ReadAllText(Path.Combine(root, "NetworkView.xaml.cs"));
        Assert.Contains("RunFirewallOutcomeAsync", network);
        Assert.Contains("activity.EndKey(key)", network);
        var migration = File.ReadAllText(Path.Combine(root, "RecoveryCards.Migration.cs"));
        Assert.Contains("activity.EndFormat(\"Mig_PlanSummary\"", migration);
        Assert.Contains("confirmed == selected.Length", migration);
        Assert.Contains("activity.EndParts(resultParts)", migration);
    }

    [Fact]
    public void StartupSecurityAndGamingActionsPublishOwnedResults()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "OptimizerWpf", "Views"))) dir = dir.Parent;
        var root = Path.Combine(dir!.FullName, "OptimizerWpf", "Views");
        var center = File.ReadAllText(Path.Combine(root, "MaintenanceCenterWindow.xaml.cs"));
        Assert.Contains("activity.EndKey(key)", center);
        Assert.Contains("busy.EndParts(UserError.StatusParts(ex))", center);
        var startup = File.ReadAllText(Path.Combine(root, "PowerToolsCards.xaml.cs"));
        Assert.Contains("activity.EndParts(error ??", startup);
        var gaming = File.ReadAllText(Path.Combine(root, "GamesMediaView.xaml.cs"));
        Assert.Contains("activity.EndFormat(\"Game_ProfilePartial\"", gaming);
        Assert.Contains("activity.EndFormat(\"Games_SaveBackupDone\"", gaming);
    }

    [Fact]
    public void CoreOperationResultsDoNotReplaceFailuresWithReady()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "OptimizerWpf", "Views"))) dir = dir.Parent;
        foreach (var file in Directory.EnumerateFiles(Path.Combine(dir!.FullName, "OptimizerWpf", "Views"), "*.cs", SearchOption.AllDirectories))
        {
            var source = File.ReadAllText(file);
            Assert.True(!source.Contains(".EndKey(\"Ready\")"), Path.GetFileName(file));
            Assert.True(!source.Contains("StatusService.ReportKey(\"Ready\")"), Path.GetFileName(file));
        }
    }

    [Theory]
    [InlineData(true, true, true, false, true)]
    [InlineData(true, true, true, true, false)]
    [InlineData(false, true, true, false, false)]
    [InlineData(true, false, true, false, false)]
    [InlineData(true, true, false, false, false)]
    public void UpdateCompletionUsesTheActualScanNotCachedCounts(bool apps, bool drivers, bool windows, bool blocked, bool complete)
    {
        Assert.Equal(complete ? OptimizerWpf.Services.UpdateCheckOutcome.Completed : OptimizerWpf.Services.UpdateCheckOutcome.Incomplete,
            OptimizerWpf.Services.UpdateNotificationService.ClassifyOutcome(apps, drivers, windows, blocked));
    }

    [Fact]
    public void IndirectStatusProducersDoNotPublishRawExceptions()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "OptimizerWpf", "Services"))) dir = dir.Parent;
        foreach (var file in Directory.EnumerateFiles(Path.Combine(dir!.FullName, "OptimizerWpf", "Services"), "*.cs"))
        {
            if (Path.GetFileName(file) == "StatusService.cs") continue;
            Assert.DoesNotContain("StatusService.Report(ex.Message)", File.ReadAllText(file));
        }
    }

    [Fact]
    public void DirectCatalogResultsDoNotEnterLiteralStatusApis()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "OptimizerWpf", "Services"))) dir = dir.Parent;
        var root = Path.Combine(dir!.FullName, "OptimizerWpf");
        var offenders = new List<string>();
        var pattern = new Regex(@"\b(?:StatusService\.(?:Report|BeginScope)|\w+\.SetStatus)\s*\(\s*(?:\$""\{\s*)?LanguageService\.T\s*\(");
        foreach (var file in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(root, file).Replace('\\', '/');
            if (relative.StartsWith("bin/") || relative.StartsWith("obj/") || relative == "Services/StatusService.cs") continue;
            if (pattern.IsMatch(string.Join("\n", File.ReadLines(file).Where(l => !l.TrimStart().StartsWith("//"))))) offenders.Add(relative);
        }
        Assert.True(offenders.Count == 0, string.Join(", ", offenders));
    }
}
