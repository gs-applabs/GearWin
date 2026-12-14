using System;
using System.IO;
using System.Linq;
using OptimizerWpf.Services;
using Xunit;

namespace OptimizerWpf.Tests;

public class UserPackageProvidersTests
{
    [Fact]
    public void RegistryEntriesAndProfileAssembliesAreListed()
    {
        var local = Path.Combine(Path.GetTempPath(), "gearwin providers " + Guid.NewGuid().ToString("N"));
        var folder = Path.Combine(local, @"PackageManagement\ProviderAssemblies\nuget\1.0");
        Directory.CreateDirectory(folder);
        try
        {
            File.WriteAllText(Path.Combine(folder, "provider.DLL"), "");
            File.WriteAllText(Path.Combine(folder, "readme.txt"), "");
            var found = UserPackageProviders.Find(local, () => new[] { @"C:\Profiles\someone\other.dll", " " });
            Assert.Equal(new[] { @"C:\Profiles\someone\other.dll", Path.Combine(folder, "provider.DLL") }, found.ToArray());
            Assert.Empty(UserPackageProviders.Find(Path.Combine(local, "absent"), Array.Empty<string>));
        }
        finally { Directory.Delete(local, true); }
    }

    [Fact]
    public void ARefusedOrUnreadableProviderStopsTheCommand()
    {
        var gate = new ElevatedToolGate(() => true, _ => false, path => !path.EndsWith("no.dll", StringComparison.Ordinal));
        Assert.True(UserPackageProviders.Allowed(gate, () => new[] { @"C:\x\yes.dll" }, false));
        Assert.False(UserPackageProviders.Allowed(gate, () => new[] { @"C:\x\yes.dll", @"C:\x\no.dll" }, false));
        Assert.False(UserPackageProviders.Allowed(gate, () => throw new UnauthorizedAccessException(), true));
    }
}
