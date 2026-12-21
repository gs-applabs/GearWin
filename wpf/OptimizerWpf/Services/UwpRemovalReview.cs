using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace OptimizerWpf.Services;

// Conservative UI policy, not a claim that any installed app is useless.
// Exact package family (including publisher ID), never name substring.
internal static class UwpRemovalReview
{
    internal const int BatchLimit = 30;
    internal enum Kind { Suggested, Review, Protected }
    private const string MicrosoftPublisher = "_8wekyb3d8bbwe";
    private static readonly HashSet<string> Suggested = new(StringComparer.OrdinalIgnoreCase)
    {
        "Microsoft.BingNews" + MicrosoftPublisher, "Microsoft.BingWeather" + MicrosoftPublisher,
        "Microsoft.MicrosoftSolitaireCollection" + MicrosoftPublisher,
        "Microsoft.GetHelp" + MicrosoftPublisher, "Microsoft.Getstarted" + MicrosoftPublisher,
        "Microsoft.WindowsFeedbackHub" + MicrosoftPublisher,
        "Microsoft.YourPhone" + MicrosoftPublisher, "Microsoft.MicrosoftOfficeHub" + MicrosoftPublisher,
        "Microsoft.XboxGamingOverlay" + MicrosoftPublisher, "Microsoft.XboxApp" + MicrosoftPublisher,
        "Microsoft.GamingApp" + MicrosoftPublisher, "Microsoft.BingSearch" + MicrosoftPublisher,
        "Microsoft.ZuneMusic" + MicrosoftPublisher, "Microsoft.ZuneVideo" + MicrosoftPublisher,
        "Microsoft.Clipchamp_8wekyb3d8bbwe", "Clipchamp.Clipchamp_yxz26nhyzhsrt",
        "Microsoft.Copilot" + MicrosoftPublisher, "Microsoft.Microsoft3DViewer" + MicrosoftPublisher,
        "Microsoft.MixedReality.Portal" + MicrosoftPublisher
    };
    // Known identities with possible user data/workflow impact. Never included in
    // Select Suggested. Source: Microsoft Learn provisioned app inventory and
    // Power Automate desktop MSIX troubleshooting. Not an install availability list.
    private static readonly Dictionary<string, string> KnownReview = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Microsoft.MicrosoftStickyNotes" + MicrosoftPublisher] = "Bloatware_GroupDocuments",
        ["Microsoft.Office.OneNote" + MicrosoftPublisher] = "Bloatware_GroupDocuments",
        ["Microsoft.People" + MicrosoftPublisher] = "Bloatware_GroupCommunication",
        ["Microsoft.WindowsAlarms" + MicrosoftPublisher] = "Bloatware_GroupTools",
        ["Microsoft.WindowsMaps" + MicrosoftPublisher] = "Bloatware_GroupTools",
        ["Microsoft.WindowsSoundRecorder" + MicrosoftPublisher] = "Bloatware_GroupMultimedia",
        ["Microsoft.PowerAutomateDesktop" + MicrosoftPublisher] = "Bloatware_GroupTools"
    };
    internal static int KnownReviewCount => KnownReview.Count;
    private static readonly HashSet<string> ProtectedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Microsoft.WindowsStore", "Microsoft.StorePurchaseApp", "Microsoft.DesktopAppInstaller",
        "Microsoft.SecHealthUI", "Microsoft.Windows.SecHealthUI", "Microsoft.WindowsCalculator",
        "Microsoft.Windows.Photos", "Microsoft.WindowsNotepad", "Microsoft.Paint",
        "Microsoft.WindowsTerminal", "Microsoft.WindowsCamera", "Microsoft.ScreenSketch",
        "Microsoft.AAD.BrokerPlugin", "Microsoft.AccountsControl", "Microsoft.Windows.CloudExperienceHost",
        "Microsoft.Windows.StartMenuExperienceHost", "Microsoft.Windows.ShellExperienceHost",
        "Microsoft.Windows.Search", "Microsoft.Windows.Cortana", "Microsoft.Windows.OOBENetworkConnectionFlow",
        "Microsoft.Windows.OOBENetworkCaptivePortal", "Microsoft.WindowsAppRuntime.Singleton",
        "Microsoft.WindowsAppRuntime.Main", "Microsoft.GamingServices", "Microsoft.XboxIdentityProvider"
    };
    internal static string? Family(string? identity)
    {
        if (!BloatwareService.IsValidUwpPackageIdentity(identity)) return null;
        var parts = identity!.Split('_');
        return parts[0] + "_" + parts[4];
    }
    internal static bool IsProtectedIdentity(string identity)
    {
        if (Family(identity) == null) return true;
        var name = identity.Split('_')[0];
        return ProtectedNames.Contains(name) ||
            name.StartsWith("Microsoft.VCLibs.", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("Microsoft.NET.Native.", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("Microsoft.UI.Xaml.", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("Microsoft.WindowsAppRuntime.", StringComparison.OrdinalIgnoreCase);
    }
    internal static Kind Classify(string identity) => IsProtectedIdentity(identity) ? Kind.Protected :
        Suggested.Contains(Family(identity)!) ? Kind.Suggested : Kind.Review;
    // Existing exact-family review policy remains authoritative. Category is
    // descriptive only and does not expand eligibility or approve removal.
    internal static string CategoryKey(string identity)
    {
        if (IsProtectedIdentity(identity)) return "Bloatware_GroupSystemLibs";
        var family = Family(identity);
        if (family != null && KnownReview.TryGetValue(family, out var category)) return category;
        if (family == null || !Suggested.Contains(family)) return "Uwp_Review";
        return family.Split('_')[0].ToUpperInvariant() switch
        {
            "MICROSOFT.XBOXGAMINGOVERLAY" or "MICROSOFT.XBOXAPP" or "MICROSOFT.GAMINGAPP" or "MICROSOFT.MICROSOFTSOLITAIRECOLLECTION" => "TabGamesMedia",
            "MICROSOFT.ZUNEMUSIC" or "MICROSOFT.ZUNEVIDEO" or "MICROSOFT.CLIPCHAMP" or "CLIPCHAMP.CLIPCHAMP" or "MICROSOFT.MICROSOFT3DVIEWER" or "MICROSOFT.MIXEDREALITY.PORTAL" => "Bloatware_GroupMultimedia",
            "MICROSOFT.YOURPHONE" => "Bloatware_GroupCommunication",
            "MICROSOFT.MICROSOFTOFFICEHUB" => "Bloatware_GroupDocuments",
            _ => "Bloatware_GroupTools"
        };
    }

    internal static string ReasonKey(string identity)
    {
        if (IsProtectedIdentity(identity)) return "Blt_ReasonProtected";
        var family = Family(identity);
        if (family != null && KnownReview.ContainsKey(family)) return "Blt_ReasonDataWorkflow";
        if (family == null || !Suggested.Contains(family)) return "Blt_ReasonUnknown";
        return CategoryKey(identity) switch
        {
            "TabGamesMedia" => "Blt_ReasonGaming",
            "Bloatware_GroupMultimedia" => "Blt_ReasonMedia",
            "Bloatware_GroupCommunication" => "Blt_ReasonPhone",
            "Bloatware_GroupDocuments" => "Blt_ReasonOffice",
            _ => "Blt_ReasonOptional"
        };
    }

    // A documented Store search only, with a bounded query from the validated
    // installed package identity. Never interpret metadata as a URI or command.
    internal static string? StoreSearchUri(string identity)
    {
        var family = Family(identity);
        if (family == null || IsProtectedIdentity(identity)) return null;
        return "ms-windows-store://search/?query=" + Uri.EscapeDataString(family.Split('_')[0]);
    }

    internal static bool IsValidAppUserModelId(string value) =>
        value.Length <= 200 && Regex.IsMatch(value,
            @"\A[A-Za-z0-9][A-Za-z0-9.-]{0,49}_[A-Za-z0-9]{13}![A-Za-z0-9][A-Za-z0-9.-]{0,99}\z",
            RegexOptions.CultureInvariant);
    internal static string? AppFamily(string? appId) =>
        appId != null && IsValidAppUserModelId(appId) ? appId.Split('!')[0] : null;
    internal static string[] Plan(IEnumerable<string> selected, IEnumerable<string> current)
    {
        var allowed = current.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var result = selected.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (result.Length == 0 || result.Length > BatchLimit ||
            result.Any(id => !allowed.Contains(id) || IsProtectedIdentity(id))) return Array.Empty<string>();
        return result;
    }
}
