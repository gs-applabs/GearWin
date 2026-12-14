using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using OptimizerWpf.Services;
using Xunit;

namespace OptimizerWpf.Tests;

public class ElevatedOutputTests
{
    private static string Services()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "CHANGELOG.md"))) dir = dir.Parent;
        Assert.NotNull(dir);
        return Path.Combine(dir!.FullName, "wpf", "OptimizerWpf", "Services");
    }

    private static string Source(string name) => File.ReadAllText(Path.Combine(Services(), name));

    [Fact]
    public void ReportsOfElevatedToolsAreNotWrittenIntoTheUsersTemp()
    {
        foreach (var name in new[] { "HealthCleanupService.cs", "AdvancedToolsService.cs" })
            Assert.DoesNotContain("GetTempPath", Source(name));
        var drivers = Source("DriverService.cs");
        Assert.DoesNotContain("Join-Path $env:TEMP \"\"OptimizerSDIO", drivers);
    }

    // Windows PowerShell follows junctions in a recursive delete, so an elevated script must not
    // run one on a folder that a program without administrator rights can change.
    [Fact]
    public void NoElevatedScriptDeletesAUserFolderRecursively()
    {
        var recursive = Directory.GetFiles(Services(), "*.cs")
            .SelectMany(file => File.ReadAllLines(file))
            .Where(line => Regex.IsMatch(line, @"Remove-Item\b.*-Recurse", RegexOptions.IgnoreCase))
            .Select(line => line.Trim()).ToArray();
        // The only one left removes an empty SDIO report folder inside protected storage.
        Assert.Contains("$sdioOutDir", Assert.Single(recursive));
    }

    [Fact]
    public void OnlyTheNewestReportsAreKept()
    {
        var files = new[] { @"C:\R\System_20260101-000000_a.txt", @"C:\R\System_20261201-000000_b.txt", @"C:\R\System_20260601-000000_c.txt" };
        Assert.Equal(new[] { files[0] }, SecureStorage.ExpiredReports(files, 2));
        Assert.Empty(SecureStorage.ExpiredReports(files, 3));
        Assert.Throws<ArgumentException>(() => SecureStorage.NewReportPath(@"..\x", ".txt"));
    }
}
