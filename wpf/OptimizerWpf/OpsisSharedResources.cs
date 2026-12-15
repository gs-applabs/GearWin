using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Versioning;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Windows;

namespace OptimizerWpf;

// The existing GearWin palette bridge remains the sole active palette owner.
// Candidate builds load the actual shared WPF resource contract; normal builds
// keep the existing packaged fallback. No silent fallback after a QA failure.
public sealed class OpsisSharedResources : ResourceDictionary
{
    internal static bool UsesSharedCandidate
    {
        get
        {
#if OPSIS_WPF_CANDIDATE
            return true;
#else
            return false;
#endif
        }
    }

    public OpsisSharedResources()
    {
#if OPSIS_WPF_CANDIDATE
        var host = typeof(OpsisSharedResources).Assembly;
        // Check the file beside the host before resolving the provider type.
        // The separate non-inlined method avoids an eager direct type reference here.
        ValidateSharedFile(Path.Combine(AppContext.BaseDirectory, "Opsis.UI.Wpf.dll"), host);
        LoadAndValidateSharedAssembly(host);
        var palette = Load("/Opsis.UI.Wpf;component/Themes/opsis-ui6-midnight.xaml");
        var controls = Load("/Opsis.UI.Wpf;component/Themes/Controls.xaml");
        OpsisResourceContract.Validate(palette, OpsisResourceContract.RequiredPalette(true));
        OpsisResourceContract.Validate(controls, OpsisResourceContract.RequiredControls());
        MergedDictionaries.Add(palette);
        MergedDictionaries.Add(controls);
#else
        var palette = Load("/GearWin;component/Themes/OpsisUI6Midnight.xaml");
        OpsisResourceContract.Validate(palette, OpsisResourceContract.RequiredPalette(false));
        MergedDictionaries.Add(palette);
#endif
    }

    // The resolved build reference is not sufficient if a deployed file was
    // replaced afterwards. Verify the actual loaded assembly before using resources.
    internal static bool MatchesSharedIdentity(string? name, Version? version, string? framework,
        string? expectedHash, string? actualHash) =>
        name == "Opsis.UI.Wpf" && version == new Version(0, 6, 1, 0) &&
        framework == ".NETCoreApp,Version=v11.0" &&
        expectedHash is { Length: 64 } && expectedHash.All(Uri.IsHexDigit) &&
        string.Equals(expectedHash, actualHash, StringComparison.OrdinalIgnoreCase);

    private static string? ExpectedHash(Assembly host) =>
        host.GetCustomAttributes<AssemblyMetadataAttribute>()
            .SingleOrDefault(item => item.Key == "OpsisWpfAdmittedHash")?.Value;

    internal static void ValidateSharedFile(string path, Assembly host)
    {
        var expected = ExpectedHash(host);
        using var stream = File.OpenRead(path);
        var actual = Convert.ToHexString(SHA256.HashData(stream));
        if (expected is not { Length: 64 } || !expected.All(Uri.IsHexDigit) ||
            !string.Equals(expected, actual, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Shared WPF file does not match the admitted SHA256.");
    }

#if OPSIS_WPF_CANDIDATE
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void LoadAndValidateSharedAssembly(Assembly host) =>
        ValidateSharedAssembly(typeof(Opsis.UI.Wpf.ThemeScope).Assembly, host);
#endif

    internal static void ValidateSharedAssembly(Assembly shared, Assembly host)
    {
        var expected = ExpectedHash(host);
        var identity = shared.GetName();
        var framework = shared.GetCustomAttribute<TargetFrameworkAttribute>()?.FrameworkName;
        if (string.IsNullOrEmpty(shared.Location) ||
            !string.Equals(Path.GetFullPath(shared.Location),
                Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "Opsis.UI.Wpf.dll")), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Shared WPF assembly is not loaded from the verified application output.");
        using var stream = File.OpenRead(shared.Location);
        var actual = Convert.ToHexString(SHA256.HashData(stream));
        if (System.Diagnostics.FileVersionInfo.GetVersionInfo(shared.Location).FileVersion != "0.7.0.0")
            throw new InvalidOperationException("Shared WPF product file version must be 0.7.0.0.");
        if (!MatchesSharedIdentity(identity.Name, identity.Version, framework, expected, actual))
            throw new InvalidOperationException("Shared WPF identity or SHA256 does not match the admitted .NET 11 assembly.");
    }

    private static ResourceDictionary Load(string path) => new() { Source = new Uri(path, UriKind.Relative) };
}
