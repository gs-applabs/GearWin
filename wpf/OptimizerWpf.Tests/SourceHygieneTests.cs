using System.IO;
using System.Security.Cryptography;

namespace OptimizerWpf.Tests;

public class SourceHygieneTests
{
    // J04: the same asset shipped twice under two names is dead weight and drifts apart.
    [Fact]
    public void ShippedAssetsAreNotDuplicated()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "OptimizerWpf", "Assets"))) dir = dir.Parent;
        var duplicates = Directory.EnumerateFiles(Path.Combine(dir!.FullName, "OptimizerWpf", "Assets"), "*", SearchOption.AllDirectories)
            .GroupBy(file => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file))))
            .Where(group => group.Count() > 1)
            .Select(group => string.Join(" = ", group.Select(Path.GetFileName)))
            .ToArray();
        Assert.True(duplicates.Length == 0, string.Join(Environment.NewLine, duplicates));
    }
}
