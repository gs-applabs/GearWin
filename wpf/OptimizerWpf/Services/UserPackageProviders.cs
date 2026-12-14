using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security;
using Microsoft.Win32;

namespace OptimizerWpf.Services;

// The PowerShell Gallery commands make Windows' PackageManagement load every provider it finds,
// including assemblies in the user profile and paths listed under HKCU. Any program of the user
// can add one, so an elevated GearWin shows each of them first (see ElevatedToolGate).
internal static class UserPackageProviders
{
    private const string RegistryKeyPath = @"SOFTWARE\MICROSOFT\PACKAGEMANAGEMENT";

    internal static IReadOnlyList<string> Find(string localAppData, Func<IEnumerable<string>> registryEntries)
    {
        var found = registryEntries().Where(entry => !string.IsNullOrWhiteSpace(entry)).ToList();
        var folder = Path.Combine(localAppData, @"PackageManagement\ProviderAssemblies");
        if (Directory.Exists(folder))
            // A folder that cannot be read throws, so the caller does not run the command.
            found.AddRange(Directory.EnumerateFiles(folder, "*", new EnumerationOptions
                { RecurseSubdirectories = true, MaxRecursionDepth = 8, IgnoreInaccessible = false, AttributesToSkip = 0 })
                .Where(file => Path.GetExtension(file).ToLowerInvariant() is ".dll" or ".exe")
                .OrderBy(file => file, StringComparer.OrdinalIgnoreCase));
        return found;
    }

    internal static bool Allowed(ElevatedToolGate gate, Func<IReadOnlyList<string>> find, bool userAction)
    {
        try { return find().All(path => gate.Allows(path, userAction)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException) { return false; }
    }

    internal static bool AllowedNow(bool userAction) => !AdminService.IsElevated || Allowed(ElevatedToolGate.Current,
        () => Find(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), RegistryEntries), userAction);

    private static IEnumerable<string> RegistryEntries()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RegistryKeyPath);
        return key == null
            ? Array.Empty<string>()
            : key.GetValueNames().Select(name => key.GetValue(name)?.ToString() ?? "").ToArray();
    }
}
