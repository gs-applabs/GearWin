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
    public void ActualSharedCandidateUsesPinnedResourceAssembly()
    {
        if (!OptimizerWpf.OpsisSharedResources.UsesSharedCandidate) return;
        var appAssembly = typeof(OptimizerWpf.App).Assembly;
        var expected = appAssembly.GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute), false)
            .Cast<System.Reflection.AssemblyMetadataAttribute>().Single(x => x.Key == "OpsisWpfAdmittedHash").Value;
        Assert.False(string.IsNullOrWhiteSpace(expected));
        var assembly = System.Reflection.Assembly.Load("Opsis.UI.Wpf");
        Assert.Equal(new Version(0, 6, 1, 0), assembly.GetName().Version);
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
