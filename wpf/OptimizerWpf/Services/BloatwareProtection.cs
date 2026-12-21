using System;
using System.Text.RegularExpressions;

namespace OptimizerWpf.Services;

// Conservative local review policy. A match blocks removal through GearWin,
// not Windows Settings. Unknown software is never recommended for deletion.
internal static class BloatwareProtection
{
    internal static bool IsRuntimeId(string? id) =>
        id != null && (id.StartsWith("Microsoft.DotNet.", StringComparison.OrdinalIgnoreCase) ||
        id.StartsWith("Microsoft.VCRedist.", StringComparison.OrdinalIgnoreCase) ||
        id.Equals("Microsoft.DirectX", StringComparison.OrdinalIgnoreCase) ||
        id.Equals("Microsoft.EdgeWebView2Runtime", StringComparison.OrdinalIgnoreCase));

    // Publisher strings are self-reported registry metadata, not signatures.
    // These matches only explain a manual review; never authorize removal.
    private static readonly System.Collections.Generic.HashSet<string> OemPublishers = new(StringComparer.OrdinalIgnoreCase)
    {
        "Dell Inc.", "Dell Technologies", "HP Inc.", "Hewlett-Packard",
        "Lenovo", "LENOVO", "Lenovo Group Limited", "ASUSTeK COMPUTER INC.",
        "Acer Incorporated", "Acer Inc.", "Micro-Star International Co., Ltd.",
        "GIGABYTE", "GIGA-BYTE TECHNOLOGY CO., LTD.", "Samsung Electronics Co., Ltd."
    };

    internal static string DesktopReasonKey(InstalledApp app) =>
        IsProtectedDesktop(app) ? "Blt_ReasonProtected" :
        OemPublishers.Contains(app.Publisher?.Trim() ?? "") ? "Blt_ReasonOem" : "Blt_ReasonUnknown";

    internal static bool IsProtectedDesktop(InstalledApp app)
    {
        var name = app.DisplayName.Trim();
        // These are conservative name-based blocks, not proof of package
        // identity or dependency ownership. Never use them to approve removal.
        return Regex.IsMatch(name,
            @"\A(?:Microsoft Visual C\+\+\s.*(?:Redistributable|Runtime)(?:\s.*)?|Microsoft (?:Windows )?Desktop Runtime(?:\s.*)?|Microsoft \.NET (?:Runtime|Host|Host FX Resolver|SDK|Framework|Windows Desktop Runtime)(?:\s.*)?|Microsoft Edge WebView2 Runtime(?:\s.*)?|Microsoft DirectX(?:\s.*)?|DirectX Runtime(?:\s.*)?|Microsoft Update Health Tools(?:\s.*)?)\z",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(50));
    }
}
