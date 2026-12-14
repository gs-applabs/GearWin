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
    public void VendoredUnifiedPackageHasExactPublicIdentityAndManifest()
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
    public void ActualSharedCandidateUsesPinnedResourceAssembly()
    {
        if (!OptimizerWpf.OpsisSharedResources.UsesSharedCandidate) return;
        var appAssembly = typeof(OptimizerWpf.App).Assembly;
        var expected = appAssembly.GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute), false)
            .Cast<System.Reflection.AssemblyMetadataAttribute>().Single(x => x.Key == "OpsisWpfAdmittedHash").Value;
        Assert.False(string.IsNullOrWhiteSpace(expected));
        var assembly = System.Reflection.Assembly.Load("Opsis.UI.Wpf");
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
