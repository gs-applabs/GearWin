using System;
using System.IO;
using Opsis.UI.Wpf;
using Xunit;

namespace OptimizerWpf.Tests;

public sealed class SharedWpfIdentityTests
{
    [Fact]
    public void TestHostLoadsExactSharedWpfFromItsOutput()
    {
        var assembly = typeof(ThemeScope).Assembly;
        Assert.Equal("Opsis.UI.Wpf", assembly.GetName().Name);
        Assert.Equal(new Version(0, 6, 1, 0), assembly.GetName().Version);
        Assert.Equal("12A60D9DD46D019BD58B94A79ABC26E16524AD84F10E5371D4FA015CDA51DB70", Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(assembly.Location))));
        Assert.Equal(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "Opsis.UI.Wpf.dll")), Path.GetFullPath(assembly.Location), StringComparer.OrdinalIgnoreCase);
    }
}
