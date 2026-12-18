using System;
using System.IO;
using System.Text.Json;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public class ModUpdateCatalogTests
{
    private static ModDownloadPlan.Package P(string version, string id = "mod", string host = "mods.example.org",
        ModDownloadPlan.Requirement[]? requirements = null) =>
        new(id, version, $"https://{host}/mod.zip", new string('A', 64), 100,
            requirements ?? Array.Empty<ModDownloadPlan.Requirement>());

    private static byte[] Catalog(params ModDownloadPlan.Package[] packages) =>
        JsonSerializer.SerializeToUtf8Bytes(new ModUpdateCatalog.Catalog(1, packages));

    [Fact]
    public void FindsNewestOnlyForExactPackageIdentity()
    {
        var result = ModUpdateCatalog.FindNewest(Catalog(P("2.0.0"), P("3.0.0", "other"), P("1.2.0"), P("2.1.0")),
            "mod", "1.0.0", "mods.example.org");
        Assert.NotNull(result);
        Assert.Equal("2.1.0", result!.Package.Version);
        Assert.False(result.HasRequirements);
    }

    [Fact]
    public void DistinguishesNoNewerCandidateAndDependencies()
    {
        Assert.Null(ModUpdateCatalog.FindNewest(Catalog(P("1.0.0"), P("0.9.0")),
            "mod", "1.0.0", "mods.example.org"));
        var result = ModUpdateCatalog.FindNewest(Catalog(P("2.0.0", requirements:
            new[] { new ModDownloadPlan.Requirement("base", "1.0.0") })),
            "mod", "1.0.0", "mods.example.org");
        Assert.True(result!.HasRequirements);
    }

    [Fact]
    public void RejectsDuplicateAndEqualPrecedenceCandidates()
    {
        Assert.Throws<InvalidDataException>(() => ModUpdateCatalog.FindNewest(Catalog(P("2.0.0"), P("2.0.0")),
            "mod", "1.0.0", "mods.example.org"));
        Assert.Throws<InvalidDataException>(() => ModUpdateCatalog.FindNewest(Catalog(P("2.0.0+a"), P("2.0.0+b")),
            "mod", "1.0.0", "mods.example.org"));
    }

    [Fact]
    public void RejectsUnapprovedHostAndQueryBearingUrl()
    {
        Assert.Throws<InvalidDataException>(() => ModUpdateCatalog.FindNewest(Catalog(P("2.0.0", host: "other.example.org")),
            "mod", "1.0.0", "mods.example.org"));
        Assert.Throws<InvalidDataException>(() => ModUpdateCatalog.FindNewest(Catalog(P("2.0.0") with
            { Url = "https://mods.example.org/mod.zip?token=secret" }), "mod", "1.0.0", "mods.example.org"));
    }

    [Fact]
    public void RejectsInvalidVersionAndOversizedCatalog()
    {
        Assert.Throws<InvalidDataException>(() => ModUpdateCatalog.FindNewest(Catalog(P("2.0")),
            "mod", "1.0.0", "mods.example.org"));
        Assert.Throws<InvalidDataException>(() => ModUpdateCatalog.FindNewest(new byte[ModUpdateCatalog.MaxBytes + 1],
            "mod", "1.0.0", "mods.example.org"));
    }
}
