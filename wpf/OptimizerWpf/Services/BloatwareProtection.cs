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

    internal static bool IsProtectedDesktop(InstalledApp app)
    {
        var name = app.DisplayName.Trim();
        // These are conservative name-based blocks, not proof of package
        // identity or dependency ownership. Never use them to approve removal.
        return Regex.IsMatch(name,
            @"\A(?:Microsoft Visual C\+\+\s.*(?:Redistributable|Runtime)|Microsoft (?:Windows )?Desktop Runtime(?:\s.*)?|Microsoft \.NET (?:Runtime|Host|Host FX Resolver|SDK|Framework|Windows Desktop Runtime)(?:\s.*)?|Microsoft Edge WebView2 Runtime(?:\s.*)?|Microsoft DirectX(?:\s.*)?|DirectX Runtime(?:\s.*)?|Microsoft Update Health Tools(?:\s.*)?)\z",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(50));
    }
}
