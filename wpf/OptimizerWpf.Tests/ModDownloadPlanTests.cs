using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public class ModDownloadPlanTests
{
    private static readonly HashSet<string> Hosts = new(StringComparer.OrdinalIgnoreCase) { "mods.example.org" };
    private static ModDownloadPlan.Package P(string id, string version = "1.0", params ModDownloadPlan.Requirement[] deps) =>
        new(id, version, $"https://mods.example.org/{id}.zip", new string('A', 64), 100, deps);

    [Fact]
    public void DependenciesPrecedeRootAndInstalledExactVersionIsSkipped()
    {
        var core = P("core");
        var lib = P("lib", "1.0", new ModDownloadPlan.Requirement("core", "1.0"));
        var mod = P("mod", "1.0", new ModDownloadPlan.Requirement("lib", "1.0"));
        var plan = ModDownloadPlan.Resolve(new[] { mod }, new[] { core, lib },
            new[] { new ModDownloadPlan.Installed("core", "1.0") }, Hosts);
        Assert.Equal(new[] { "lib", "mod" }, plan.Queue.Select(x => x.Id).ToArray());
        Assert.Equal(200L, plan.Bytes);
    }

    [Fact]
    public void MissingCycleAndVersionMismatchFailClosed()
    {
        var a = P("a", "1.0", new ModDownloadPlan.Requirement("b", "1.0"));
        var b = P("b", "1.0", new ModDownloadPlan.Requirement("a", "1.0"));
        Assert.Throws<InvalidDataException>(() => ModDownloadPlan.Resolve(new[] { a },
            Array.Empty<ModDownloadPlan.Package>(), Array.Empty<ModDownloadPlan.Installed>(), Hosts));
        Assert.Throws<InvalidDataException>(() => ModDownloadPlan.Resolve(new[] { a }, new[] { b },
            Array.Empty<ModDownloadPlan.Installed>(), Hosts));
        Assert.Throws<InvalidDataException>(() => ModDownloadPlan.Resolve(new[] { a }, new[] { b },
            new[] { new ModDownloadPlan.Installed("b", "2.0") }, Hosts));
    }

    [Theory]
    [InlineData("http://mods.example.org/a.zip")]
    [InlineData("https://mods.example.org.evil.test/a.zip")]
    [InlineData("https://user@mods.example.org/a.zip")]
    [InlineData("https://mods.example.org:444/a.zip")]
    [InlineData("https://127.0.0.1/a.zip")]
    [InlineData("https://mods.example.org/a.zip#fragment")]
    public void RejectsUnapprovedUrl(string url) =>
        Assert.Throws<InvalidDataException>(() => ModDownloadPlan.ValidateUrl(url, Hosts));

    [Fact]
    public async Task VerifiedCopyRequiresExactBytesAndHash()
    {
        byte[] data = [1, 2, 3];
        string hash = Convert.ToHexString(SHA256.HashData(data));
        using var output = new MemoryStream();
        await ModPackageDownloader.CopyVerifiedAsync(new MemoryStream(data), output, 3, hash);
        Assert.Equal(data, output.ToArray());
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            ModPackageDownloader.CopyVerifiedAsync(new MemoryStream(data), new MemoryStream(), 2, hash));
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            ModPackageDownloader.CopyVerifiedAsync(new MemoryStream(data), new MemoryStream(), 4, hash));
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            ModPackageDownloader.CopyVerifiedAsync(new MemoryStream(data), new MemoryStream(), 3, new string('0', 64)));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            ModPackageDownloader.CopyVerifiedAsync(new MemoryStream(data), new MemoryStream(), 3, hash,
                ct: new CancellationToken(true)));
    }
}
