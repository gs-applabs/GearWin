using System.IO;

namespace OptimizerWpf.Tests;

public class DashboardPreviewStartupTests
{
    // crash.log: "'AccentBrush' resource not found" - the preview opened before any theme was applied.
    [Fact]
    public void PreviewAppliesTheThemeBeforeBuildingItsWindow()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "OptimizerWpf", "App.xaml.cs"))) dir = dir.Parent;
        Assert.NotNull(dir);
        var source = File.ReadAllText(Path.Combine(dir!.FullName, "OptimizerWpf", "App.xaml.cs"));
        var branch = source[source.IndexOf("e.Args.Contains(\"--dashboard-preview\")", StringComparison.Ordinal)..];
        int theme = branch.IndexOf("ThemeManager.LoadPersisted()", StringComparison.Ordinal);
        int window = branch.IndexOf("new Views.DashboardPreviewWindow()", StringComparison.Ordinal);
        Assert.InRange(theme, 0, window);
    }
}
