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
        var dir = Path.Combine(Path.GetTempPath(), "gearwin-provider-consent-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var yes = Path.Combine(dir, "yes.dll");
            var no = Path.Combine(dir, "no.dll");
            File.WriteAllText(yes, "approved fixture");
            File.WriteAllText(no, "refused fixture");
            var gate = new ElevatedToolGate(() => true, _ => false, path => !path.EndsWith("no.dll", StringComparison.Ordinal));
            Assert.True(UserPackageProviders.Allowed(gate, () => new[] { yes }, false));
            Assert.False(UserPackageProviders.Allowed(gate, () => new[] { yes, no }, false));
            Assert.False(UserPackageProviders.Allowed(gate, () => new[] { Path.Combine(dir, "missing.dll") }, true));
            Assert.False(UserPackageProviders.Allowed(gate, () => throw new UnauthorizedAccessException(), true));
        }
        finally { Directory.Delete(dir, true); }
    }
}
