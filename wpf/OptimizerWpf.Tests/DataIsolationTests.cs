using System.IO;
using System.Text.RegularExpressions;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

// Found by a live run on a real PC: a test appended to the user's disk history because that
// service built its own data path. Every per-user data file must honour the single override.
public class DataIsolationTests
{
    [Fact]
    public void NoServiceBuildsItsOwnUserDataPath()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "OptimizerWpf", "Services"))) dir = dir.Parent;
        var root = Path.Combine(dir!.FullName, "OptimizerWpf");
        var offenders = Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories)
            .Where(file => !Path.GetRelativePath(root, file).StartsWith("obj") && !Path.GetRelativePath(root, file).StartsWith("bin"))
            .Where(file => Path.GetFileName(file) != "OncePerVersionStore.cs")
            .Where(file => Regex.IsMatch(File.ReadAllText(file),
                @"SpecialFolder\.LocalApplicationData\)\s*,\s*""OptimizerWpf"""))
            .Select(Path.GetFileName).ToArray();
        Assert.True(offenders.Length == 0, string.Join(", ", offenders));
    }

    [Fact]
    public void TestsNeverResolveTheRealDataFolder()
    {
        var real = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OptimizerWpf");
        Assert.NotEqual(real, OncePerVersionStore.AppDataDir(), StringComparer.OrdinalIgnoreCase);
        Assert.StartsWith(Path.GetTempPath(), OncePerVersionStore.AppDataDir(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async System.Threading.Tasks.Task RecommendedInventoryDoesNotRunWingetInsideTheTestHost()
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var rows = await OptimizerWpf.Services.RecommendedInventoryService.GetAsync(refresh: true);
        Assert.All(rows.Values, state => Assert.Null(state));
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(30));
    }
}
