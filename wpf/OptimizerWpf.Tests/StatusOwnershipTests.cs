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
    public void DirectCatalogResultsDoNotEnterLiteralStatusApis()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "OptimizerWpf", "Services"))) dir = dir.Parent;
        var root = Path.Combine(dir!.FullName, "OptimizerWpf");
        var offenders = new List<string>();
        var pattern = new Regex(@"\b(?:StatusService\.(?:Report|BeginScope)|(?:AppScan|DriverScan)\.SetStatus)\s*\(\s*(?:\$""\{\s*)?LanguageService\.T\s*\(");
        foreach (var file in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(root, file).Replace('\\', '/');
            if (relative.StartsWith("bin/") || relative.StartsWith("obj/") || relative == "Services/StatusService.cs") continue;
            if (pattern.IsMatch(string.Join("\n", File.ReadLines(file).Where(l => !l.TrimStart().StartsWith("//"))))) offenders.Add(relative);
        }
        Assert.True(offenders.Count == 0, string.Join(", ", offenders));
    }
}
