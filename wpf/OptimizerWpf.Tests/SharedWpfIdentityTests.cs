using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using Xunit;

namespace OptimizerWpf.Tests;

public sealed class SharedWpfIdentityTests
{
    [Fact]
    public void TestHostLoadsExactSharedWpfFromItsOutput()
    {
        var admitted = typeof(SharedWpfIdentityTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .Where(a => a.Key == "OpsisWpfAdmittedHash").ToArray();
#if OPSIS_WPF_CANDIDATE
        var assembly = typeof(Opsis.UI.Wpf.ThemeScope).Assembly;
        Assert.True(OptimizerWpf.OpsisSharedResources.UsesSharedCandidate);
        Assert.Equal("Opsis.UI.Wpf", assembly.GetName().Name);
        Assert.Equal(new Version(0, 6, 1, 0), assembly.GetName().Version);
        var expected = Assert.Single(admitted).Value;
        Assert.NotNull(expected);
        var mode = Assert.Single(typeof(SharedWpfIdentityTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .Where(a => a.Key == "OpsisWpfIntegrationMode")).Value;
        Assert.Contains(mode, new[] { "local-qa", "producer-certification", "stable-production" });
        if (mode == "stable-production")
        {
            Assert.Equal("2361d9aa10c08faa7d6854e59b11920e846f85728e69803839940984b201fa51", expected, ignoreCase: true);
            Assert.Equal("0.7.0.0", System.Diagnostics.FileVersionInfo.GetVersionInfo(assembly.Location).FileVersion);
        }
        var hostMode = Assert.Single(typeof(OptimizerWpf.App).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .Where(a => a.Key == "OpsisWpfIntegrationMode")).Value;
        Assert.Equal(mode, hostMode);
        OptimizerWpf.OpsisSharedResources.ValidateSharedFile(Path.Combine(AppContext.BaseDirectory, "Opsis.UI.Wpf.dll"),
            typeof(OptimizerWpf.App).Assembly);
        Assert.Equal(expected, Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(assembly.Location))), ignoreCase: true);
        Assert.Equal(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "Opsis.UI.Wpf.dll")), Path.GetFullPath(assembly.Location), StringComparer.OrdinalIgnoreCase);
#else
        Assert.Empty(admitted);
        Assert.DoesNotContain(typeof(SharedWpfIdentityTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>(),
            a => a.Key == "OpsisWpfIntegrationMode");
        Assert.False(OptimizerWpf.OpsisSharedResources.UsesSharedCandidate);
#endif
    }

    [Fact]
    public void ActiveResourceContractUsesTheSelectedBuildMode()
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                // Initialize WPF's application resource infrastructure without creating
                // a second Application singleton or depending on parallel test order.
                System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(System.Windows.Application).TypeHandle);
                var resources = new OptimizerWpf.OpsisSharedResources();
                Assert.True(resources.Contains("OpsisCardStyle"));
#if OPSIS_WPF_CANDIDATE
                Assert.Equal(2, resources.MergedDictionaries.Count);
                Assert.True(resources.Contains("OpsisWpfButton"));
                Assert.All(resources.MergedDictionaries, d => Assert.Contains("/Opsis.UI.Wpf;component/", d.Source.OriginalString));
#else
                Assert.Single(resources.MergedDictionaries);
                Assert.Contains("/GearWin;component/", resources.MergedDictionaries[0].Source.OriginalString);
#endif
            }
            catch (Exception ex) { error = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        Assert.Null(error);
    }
}
