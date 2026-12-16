using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace OptimizerWpf.Tests;

public class OpsisResourceAdoptionTests
{
    [Fact]
    public void OpsisResourceDictionaryIsPackagedInWpfAssembly()
    {
        var assembly = typeof(OptimizerWpf.App).Assembly;
        var resourceName = assembly.GetManifestResourceNames()
            .Single(name => name.EndsWith(".g.resources", StringComparison.OrdinalIgnoreCase));
        using var stream = assembly.GetManifestResourceStream(resourceName)!;
        using var reader = new System.Resources.ResourceReader(stream);
        var keys = reader.GetEnumerator();
        bool found = false;
        while (keys.MoveNext())
            if (string.Equals(keys.Key as string, "themes/opsisui6midnight.baml", StringComparison.OrdinalIgnoreCase))
                found = true;
        Assert.True(found);
    }
    [Fact]
    public void HistoricalVendored061PackageRetainsExactIdentityAndManifest()
    {
        DirectoryInfo? root = new DirectoryInfo(AppContext.BaseDirectory);
        const string relative = "wpf/OptimizerWpf/libs/Opsis.UI.Wpf.dll";
        while (root != null && !File.Exists(Path.Combine(root.FullName, relative))) root = root.Parent;
        Assert.NotNull(root);
        var dll = Path.Combine(root!.FullName, relative);
        var manifestPath = Path.ChangeExtension(dll, ".manifest.json");
        using var manifest = System.Text.Json.JsonDocument.Parse(File.ReadAllText(manifestPath));
        var m = manifest.RootElement;
        Assert.Equal(1, m.GetProperty("schema").GetInt32());
        Assert.Equal("0.6.1", m.GetProperty("version").GetString());
        Assert.Equal("net11.0-windows", m.GetProperty("targetFramework").GetString());
        Assert.Equal("Opsis.UI.Wpf", m.GetProperty("assemblyName").GetString());
        Assert.Equal("0.6.1.0", m.GetProperty("assemblyVersion").GetString());
        Assert.Equal("86e34e326175d818b8e9de756c2bc2a84fe741b6", m.GetProperty("source").GetString());
        Assert.Equal("49213215909", m.GetProperty("run").GetString());
        Assert.Equal("verified-candidate", m.GetProperty("status").GetString());
        const string hash = "7dba792bc8721780ef1f405ce485a4e7798d7ae316d3dfbfe58b5049a9c086ab";
        Assert.Equal(hash, m.GetProperty("sha256").GetString());
        Assert.Equal(43520L, new FileInfo(dll).Length);
        Assert.Equal(hash, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(dll))), ignoreCase: true);
        Assert.Equal(new Version(0, 6, 1, 0), System.Reflection.AssemblyName.GetAssemblyName(dll).Version);
    }

    [Fact]
    public void ResourceContractCoversExactProducerPaletteAndControls()
    {
        var local = OptimizerWpf.OpsisResourceContract.RequiredPalette(false).ToArray();
        var shared = OptimizerWpf.OpsisResourceContract.RequiredPalette(true).ToArray();
        var controls = OptimizerWpf.OpsisResourceContract.RequiredControls().ToArray();
        Assert.Equal(19, local.Length);
        Assert.Equal(22, shared.Length);
        Assert.Equal(37, controls.Length);
        Assert.Equal(59, shared.Concat(controls).Select(x => x.Key).Distinct().Count());
        Assert.All(controls, entry => Assert.NotNull(entry.StyleTarget));
        var radius = Assert.Single(local.Where(x => x.Key == "OpsisCardRadius"));
        Assert.True(OptimizerWpf.OpsisResourceContract.Matches(radius, new System.Windows.CornerRadius(10)));
        Assert.False(OptimizerWpf.OpsisResourceContract.Matches(radius, new System.Windows.Thickness(10)));
        Assert.False(OptimizerWpf.OpsisResourceContract.Matches(radius, null));
    }

    [Fact]
    public void RuntimeSharedIdentityRejectsWrongFrameworkAbiAndDigest()
    {
        const string hash = "4350021bfc9b5fe3e41ef9e6452cba73d336c06a2b641eb509a804b340ec6d9e";
        var abi = new Version(0, 6, 1, 0);
        const string framework = ".NETCoreApp,Version=v11.0";
        Assert.True(OptimizerWpf.OpsisSharedResources.MatchesSharedIdentity("Opsis.UI.Wpf", abi, framework, hash, hash.ToUpperInvariant()));
        Assert.False(OptimizerWpf.OpsisSharedResources.MatchesSharedIdentity("Opsis.UI.Wpf", abi, ".NETCoreApp,Version=v10.0", hash, hash));
        Assert.False(OptimizerWpf.OpsisSharedResources.MatchesSharedIdentity("Opsis.UI.Wpf", new Version(0, 7, 0, 0), framework, hash, hash));
        Assert.False(OptimizerWpf.OpsisSharedResources.MatchesSharedIdentity("Opsis.UI.Wpf", abi, framework, hash, new string('0', 64)));
        Assert.False(OptimizerWpf.OpsisSharedResources.MatchesSharedIdentity("Opsis.UI.Wpf", abi, framework, null, hash));
    }

    [Fact]
    public void LocalAndProductionPreparationUseOnlyActual070ProductPin()
    {
        DirectoryInfo? root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "wpf", "Directory.Build.targets"))) root = root.Parent;
        Assert.NotNull(root);
        var targets = File.ReadAllText(Path.Combine(root!.FullName, "wpf", "Directory.Build.targets"));
        Assert.Contains("4350021BFC9B5FE3E41EF9E6452CBA73D336C06A2B641EB509A804B340EC6D9E", targets);
        Assert.DoesNotContain("7DBA792BC8721780EF1F405CE485A4E7798D7AE316D3DFBFE58B5049A9C086AB", targets);
        Assert.Contains("OptimizerWpf/libs/0.7.0/Opsis.UI.Wpf.dll", targets);
        Assert.Contains("RejectUnpromotedOpsisWpfCandidatePublish", targets);
        Assert.Contains("RejectUnacceptedOpsisCompositionPublish", targets);
    }

    [Fact]
    public void ActualSharedCandidateUsesPinnedResourceAssembly()
    {
        if (!OptimizerWpf.OpsisSharedResources.UsesSharedCandidate) return;
        var appAssembly = typeof(OptimizerWpf.App).Assembly;
        var expected = appAssembly.GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute), false)
            .Cast<System.Reflection.AssemblyMetadataAttribute>().Single(x => x.Key == "OpsisWpfAdmittedHash").Value;
        Assert.False(string.IsNullOrWhiteSpace(expected));
        var assembly = System.Reflection.Assembly.Load("Opsis.UI.Wpf");
        OptimizerWpf.OpsisSharedResources.ValidateSharedAssembly(assembly, appAssembly);
        Assert.Equal(new Version(0, 6, 1, 0), assembly.GetName().Version);
        var framework = assembly.GetCustomAttributes(typeof(System.Runtime.Versioning.TargetFrameworkAttribute), false)
            .Cast<System.Runtime.Versioning.TargetFrameworkAttribute>().Single().FrameworkName;
        Assert.Equal(".NETCoreApp,Version=v11.0", framework);
        Assert.Equal(expected, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(assembly.Location))), ignoreCase: true);
        using var stream = assembly.GetManifestResourceStream(assembly.GetManifestResourceNames()
            .Single(name => name.EndsWith(".g.resources", StringComparison.OrdinalIgnoreCase)))!;
        using var reader = new System.Resources.ResourceReader(stream);
        var keys = reader.GetEnumerator();
        var names = new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);
        while (keys.MoveNext()) if (keys.Key is string key) names.Add(key);
        Assert.Contains("themes/opsis-ui6-midnight.baml", names);
        Assert.Contains("themes/controls.baml", names);
    }
}
