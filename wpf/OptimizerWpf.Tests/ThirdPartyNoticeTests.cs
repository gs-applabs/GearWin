using System.IO;
using System.Text.Json;

namespace OptimizerWpf.Tests;

public class ThirdPartyNoticeTests
{
    private static string RepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "THIRD-PARTY-NOTICES.md"))) dir = dir.Parent;
        return dir?.FullName ?? throw new DirectoryNotFoundException("notices not found");
    }

    // F07: a package that ships without a recorded licence is a release blocker.
    [Fact]
    public void EveryRestoredDesktopPackageIsInTheNotices()
    {
        var root = RepositoryRoot();
        var notices = File.ReadAllText(Path.Combine(root, "THIRD-PARTY-NOTICES.md"));
        using var assets = JsonDocument.Parse(File.ReadAllText(
            Path.Combine(root, "wpf", "OptimizerWpf", "obj", "project.assets.json")));
        var missing = new List<string>();
        foreach (var library in assets.RootElement.GetProperty("libraries").EnumerateObject())
        {
            if (library.Value.GetProperty("type").GetString() != "package") continue;
            var parts = library.Name.Split('/');
            // Runtime packs and platform companions are covered by one sentence in the notices.
            if (parts[0].StartsWith("runtime.", StringComparison.OrdinalIgnoreCase) ||
                parts[0].StartsWith("Microsoft.NET", StringComparison.OrdinalIgnoreCase) ||
                parts[0].StartsWith("Microsoft.WindowsDesktop", StringComparison.OrdinalIgnoreCase)) continue;
            var name = parts[0] == "SQLite" ? "SQLite (native library)" : parts[0];
            if (!notices.Contains($"| {name} | {parts[1]} |", StringComparison.OrdinalIgnoreCase)) missing.Add(library.Name);
        }
        Assert.True(missing.Count == 0, "Missing notices: " + string.Join(", ", missing));
    }

    [Fact]
    public void InstallerShipsTheLicenceAndNotices()
    {
        var script = File.ReadAllText(Path.Combine(RepositoryRoot(), "installer", "OptimizerWpf.iss"));
        Assert.Contains(@"..\THIRD-PARTY-NOTICES.md", script);
    }
}
