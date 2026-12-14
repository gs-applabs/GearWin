using System.Runtime.Versioning;
using Microsoft.Win32;

namespace GearWin.Migration;

// Local observations only. Do not serialize these raw records into migration
// documents or treat registry metadata as authorization to run a command.
public sealed record WindowsRegistration(RegistryHive Hive, RegistryView View, string KeyName,
    string Title, string? Version, string? Location, string? Publisher, string? Uninstall,
    string? DisplayIcon, bool SystemComponentPresent, bool HiddenSystemComponent,
    bool HasParentKey, bool WindowsInstaller);

public static class WindowsRegistrationInventory
{
    public static (RegistryHive Hive, RegistryView View)[] Locations(bool is64Bit,
        bool userFirst, bool includeAlternateUserViews = false)
    {
        RegistryView[] views = is64Bit ? [RegistryView.Registry64, RegistryView.Registry32] : [RegistryView.Default];
        var machine = views.Select(view => (RegistryHive.LocalMachine, view));
        var user = (includeAlternateUserViews ? views : new[] { RegistryView.Default })
            .Select(view => (RegistryHive.CurrentUser, view));
        return (userFirst ? user.Concat(machine) : machine.Concat(user)).ToArray();
    }

    [SupportedOSPlatform("windows")]
    public static IEnumerable<WindowsRegistration> Read(bool userFirst = false, bool strict = false,
        bool includeAlternateUserViews = false, Action? incomplete = null) =>
        ReadProjected((hive, view, name, key) =>
        {
            if (key.GetValue("DisplayName") is not string title || string.IsNullOrWhiteSpace(title)) return null;
            var system = key.GetValue("SystemComponent");
            return new WindowsRegistration(hive, view, name, title.Trim(),
                key.GetValue("DisplayVersion") as string, key.GetValue("InstallLocation") as string,
                key.GetValue("Publisher") as string, key.GetValue("UninstallString") as string,
                key.GetValue("DisplayIcon") as string, system != null, system is 1,
                key.GetValue("ParentKeyName") is string, key.GetValue("WindowsInstaller") is int flag && flag == 1);
        }, userFirst, strict, includeAlternateUserViews, incomplete);

    // Registry handles are scoped to one projection. Consumers needing different
    // projections can share traversal without changing their safety rules.
    [SupportedOSPlatform("windows")]
    public static IEnumerable<T> ReadProjected<T>(Func<RegistryHive, RegistryView, string, RegistryKey, T?> project,
        bool userFirst = false, bool strict = false, bool includeAlternateUserViews = false,
        Action? incomplete = null) where T : class
    {
        const string sub = @"Software\Microsoft\Windows\CurrentVersion\Uninstall";
        foreach (var (hive, view) in Locations(Environment.Is64BitOperatingSystem, userFirst, includeAlternateUserViews))
        {
            RegistryKey? baseKey = null, root = null;
            try
            {
                string[] names;
                try
                {
                    baseKey = RegistryKey.OpenBaseKey(hive, view);
                    root = baseKey.OpenSubKey(sub, writable: false);
                    if (root == null) continue;
                    names = root.GetSubKeyNames();
                }
                catch (Exception ex) when (!strict && IsAccessFailure(ex))
                { incomplete?.Invoke(); continue; }

                foreach (var name in names)
                {
                    T? entry = null;
                    try
                    {
                        using var key = root.OpenSubKey(name, writable: false);
                        if (key != null) entry = project(hive, view, name, key);
                        else incomplete?.Invoke();
                    }
                    catch (Exception ex) when (!strict && IsAccessFailure(ex)) { incomplete?.Invoke(); }
                    if (entry != null) yield return entry;
                }
            }
            finally { root?.Dispose(); baseKey?.Dispose(); }
        }
    }

    private static bool IsAccessFailure(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or System.Security.SecurityException;
}
