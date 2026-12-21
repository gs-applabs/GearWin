using System;
using System.Collections.Generic;
using System.Linq;
using GearWin.Migration;

namespace OptimizerWpf.Services;

// Only describes the existing planner's catalog/profile evidence.
// It does not probe availability or change installation eligibility.
internal static class MigrationPreflightPresentation
{
    internal const int VisibleRejections = 3;

    internal static string Format(PackagePreflight? evidence, Func<string, string> translate)
    {
        if (evidence == null) return "";
        var lines = new List<string>
        {
            string.Format(translate("Mig_PreflightSummary"), evidence.CatalogMatchCount, evidence.CandidateCount)
        };
        var rejected = evidence.ObservedCandidates.Where(c => c.Issues.Count > 0).ToArray();
        foreach (var candidate in rejected.Take(VisibleRejections))
        {
            var reasons = candidate.Issues.Distinct().Select(i => Reason(i, translate));
            lines.Add($"{candidate.Manager} / {candidate.PackageId}: {string.Join("; ", reasons)}");
        }
        // Unshown candidates may match or fail. Do not count them as rejected.
        var remaining = Math.Max(0, evidence.OmittedCandidates) + Math.Max(0, rejected.Length - VisibleRejections);
        if (remaining > 0)
            lines.Add(string.Format(translate("Mig_PreflightMore"), remaining));
        return string.Join(Environment.NewLine, lines);
    }

    private static string Reason(PackagePreflightIssue issue, Func<string, string> t) => issue switch
    {
        PackagePreflightIssue.PlatformUnsupported => t("Mig_PreflightPlatform"),
        PackagePreflightIssue.BackendNotDetected => t("Mig_PreflightBackend"),
        PackagePreflightIssue.DistributionUnknown => string.Format(t("Mig_PreflightMissing"), t("Mig_PreflightDistribution")),
        PackagePreflightIssue.DistributionMismatch => string.Format(t("Mig_PreflightMismatch"), t("Mig_PreflightDistribution")),
        PackagePreflightIssue.VersionUnknown => string.Format(t("Mig_PreflightMissing"), t("Mig_PreflightVersion")),
        PackagePreflightIssue.VersionMismatch => string.Format(t("Mig_PreflightMismatch"), t("Mig_PreflightVersion")),
        PackagePreflightIssue.VariantUnknown => string.Format(t("Mig_PreflightMissing"), t("Mig_PreflightVariant")),
        PackagePreflightIssue.VariantMismatch => string.Format(t("Mig_PreflightMismatch"), t("Mig_PreflightVariant")),
        PackagePreflightIssue.ArchitectureUnknown => string.Format(t("Mig_PreflightMissing"), t("Mig_PreflightArchitecture")),
        PackagePreflightIssue.ArchitectureMismatch => string.Format(t("Mig_PreflightMismatch"), t("Mig_PreflightArchitecture")),
        _ => t("Mig_PreflightUnknown")
    };
}
