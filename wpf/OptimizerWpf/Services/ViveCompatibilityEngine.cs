using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace OptimizerWpf.Services;

internal enum ViveConfigurationAdmission
{
    UnknownBuild, ResearchOnly, Unavailable, Uncertain, UnrestorableUserOverride, ConfigurationReadable
}

// Exact build configuration admission, not a feature functionality certificate.
// Neither a community reference nor the presence of a configuration proves activation.
internal static class ViveCompatibilityEngine
{
    internal static bool IsKnownWindows11Build(string? fingerprint, int nativeBuild) =>
        nativeBuild >= 22000 && ViveMutationTransaction.ValidFingerprint(fingerprint, nativeBuild);

    internal static string? BuildLabel(string? fingerprint, int nativeBuild) =>
        IsKnownWindows11Build(fingerprint, nativeBuild)
            ? string.Join(".", fingerprint!.Split(':').Take(2))
            : null;

    // Catalog references are documentary context only; exact match is not permission.
    internal static bool MatchesDocumentedBuild(string reference, string? fingerprint, int nativeBuild)
    {
        var label = BuildLabel(fingerprint, nativeBuild);
        return label != null && reference.Split(" / ", StringSplitOptions.None)
            .Any(part => string.Equals(part, label, StringComparison.Ordinal));
    }

    internal static ViveConfigurationAdmission Classify(string id, ViveConfigurationObservation value,
        string? fingerprint, int nativeBuild)
    {
        if (!IsKnownWindows11Build(fingerprint, nativeBuild)) return ViveConfigurationAdmission.UnknownBuild;
        if (!ViveToolService.ValidId(id)) return ViveConfigurationAdmission.Unavailable;
        if (ViveCandidateCatalog.IsUncertified(id)) return ViveConfigurationAdmission.ResearchOnly;
        if (value.Runtime == ViveFeatureState.NotFound || value.Boot == ViveFeatureState.NotFound)
            return ViveConfigurationAdmission.Unavailable;
        if (!ReadableEffective(value.Runtime) || !ReadableEffective(value.Boot))
            return ViveConfigurationAdmission.Uncertain;
        if (!RestorableUser(value.RuntimeUser) || !RestorableUser(value.BootUser))
            return ViveConfigurationAdmission.UnrestorableUserOverride;
        return ViveConfigurationAdmission.ConfigurationReadable;
    }

    internal static bool CanChange(ViveConfigurationObservation value) =>
        ReadableEffective(value.Runtime) && ReadableEffective(value.Boot) &&
        RestorableUser(value.RuntimeUser) && RestorableUser(value.BootUser);

    private static bool ReadableEffective(ViveFeatureState value) =>
        value is ViveFeatureState.Enabled or ViveFeatureState.Disabled or ViveFeatureState.Default;

    // A default/complex explicit user configuration cannot be faithfully restored
    // using the pinned tool's enable/disable/reset protocol.
    private static bool RestorableUser(ViveFeatureState value) =>
        value is ViveFeatureState.Enabled or ViveFeatureState.Disabled or ViveFeatureState.NotFound;

    internal static async Task<bool> ReviewMutationAsync(IEnumerable<string> ids, int nativeBuild,
        string? admittedFingerprint, Func<string?> readFingerprint,
        Func<string, Task<ViveConfigurationObservation>> query, CancellationToken token = default)
    {
        bool Current() => IsKnownWindows11Build(admittedFingerprint, nativeBuild) &&
            string.Equals(admittedFingerprint, readFingerprint(), StringComparison.Ordinal);
        token.ThrowIfCancellationRequested();
        var values = ids.Take(65).ToArray();
        if (values.Length is < 1 or > 64 || values.Distinct(StringComparer.Ordinal).Count() != values.Length ||
            values.Any(id => !ViveToolService.ValidId(id) || ViveCandidateCatalog.IsUncertified(id)) || !Current())
            return false;
        foreach (var id in values)
        {
            token.ThrowIfCancellationRequested();
            if (!Current()) return false;
            var observed = await query(id).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (!Current() || Classify(id, observed, admittedFingerprint, nativeBuild) !=
                ViveConfigurationAdmission.ConfigurationReadable) return false;
        }
        token.ThrowIfCancellationRequested();
        return Current();
    }
}
