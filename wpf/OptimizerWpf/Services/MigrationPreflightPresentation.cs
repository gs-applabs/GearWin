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

    internal sealed record CountBar(string Label, int Count, int Total)
    {
        public double Percent => Total == 0 ? 0 : 100d * Count / Total;
        public string Value => $"{Count:N0} / {Total:N0}";
        public string Accessible => Label + ": " + Value;
    }
    internal sealed record EvidenceGroup(string Title, IReadOnlyList<CountBar> Bars);

    // Independent partitions of the complete plan, not just the first 200
    // displayed detail rows. Unknowns remain distinct from negative evidence.
    internal static IReadOnlyList<EvidenceGroup> Summarize(IReadOnlyList<ApplicationPlan> plan, Func<string, string> t)
    {
        if (plan.Count == 0) return Array.Empty<EvidenceGroup>();
        EvidenceGroup Group(string title, params (string Key, Func<ApplicationPlan, bool> Match)[] rows) =>
            new(t(title), rows.Select(r => new CountBar(t(r.Key), plan.Count(r.Match), plan.Count)).ToArray());
        return new[]
        {
            Group("Mig_VisualPlan", ("Mig_StatusPreview", a => a.Status == PlanStatus.CommandPreview),
                ("Mig_StatusManual", a => a.Status == PlanStatus.Manual),
                ("Mig_StatusUnresolved", a => a.Status == PlanStatus.Unresolved)),
            Group("Mig_VisualDestination", ("Mig_IdentityFound", a => a.DestinationMatch?.Status == DestinationMatchStatus.ExplicitIdentityFound),
                ("Mig_MultipleEntries", a => a.DestinationMatch?.Status == DestinationMatchStatus.MultipleMatches),
                ("Mig_NotConfirmed", a => a.DestinationMatch?.Status == DestinationMatchStatus.NotConfirmed),
                ("Mig_VisualNotChecked", a => a.DestinationMatch == null)),
            Group("Mig_VisualVerification", ("Migration_InstalledLocal", a => a.Verification?.Status == VerificationStatus.InstalledOnDestination),
                ("Migration_LocalUnconfirmed", a => a.Verification?.Status == VerificationStatus.NotConfirmed),
                ("Migration_LocalUnsupported", a => a.Verification?.Status == VerificationStatus.Unsupported),
                ("Mig_VisualMetadata", a => a.Verification?.Status == VerificationStatus.FoundInLocalMetadata),
                ("Mig_VisualNotChecked", a => a.Verification == null))
        };
    }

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
