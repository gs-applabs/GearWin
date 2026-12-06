using System.Windows;
using System.Windows.Media;

namespace OptimizerWpf;

// Keep the upstream generated OpsisUI6 resource dictionary intact. Application
// level overrides supply the active GearWin palette to all shared and legacy surfaces.
internal static class OpsisThemeBridge
{
    internal static void Apply(ResourceDictionary resources, ThemeColors theme, SkinInfo? skin)
    {
        Set(resources, "Background", theme.MainBg);
        Set(resources, "Surface", theme.CardBg);
        Set(resources, "Border", theme.CardBorder);
        Set(resources, "Text", theme.Text);
        Set(resources, "TextMuted", theme.SubText);
        Set(resources, "Accent", theme.Accent);
        resources["OpsisCardRadius"] = new CornerRadius(skin?.CornerRadius ?? 10);
        resources["OpsisPrimaryTextBrush"] = Frozen(ContrastText(theme.Accent));
        resources["OpsisOnAccentBrush"] = resources["OpsisPrimaryTextBrush"];
        resources["OpsisFocusBrush"] = resources["OpsisTextBrush"];
        var muted = ReadableText(theme.SubText, theme.CardBg);
        if (ContrastRatio(muted, theme.MainBg) < 4.5)
            muted = ReadableText(muted, theme.MainBg);
        if (ContrastRatio(muted, theme.CardBg) < 4.5)
            muted = theme.Text;
        resources["OpsisReadableMutedBrush"] = Frozen(muted);
        // Existing GearWin XAML names are compatibility aliases, not separate
        // palettes. The shared immutable brush instance is the single source.
        foreach (var (legacy, token) in new[]
        {
            ("MainBgBrush", "Background"), ("CardBgBrush", "Surface"),
            ("CardBorderBrush", "Border"), ("TextBrush", "Text"),
            ("SubTextBrush", "TextMuted"), ("AccentBrush", "Accent")
        })
            resources[legacy] = resources["Opsis" + token + "Brush"];
    }

    private static void Set(ResourceDictionary resources, string token, Color value)
    {
        resources["Opsis" + token + "Color"] = value;
        resources["Opsis" + token + "Brush"] = Frozen(value);
    }

    private static SolidColorBrush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    // WCAG relative luminance for opaque theme tokens.
    private static double Luminance(Color color)
    {
        static double Linear(byte c)
        {
            double v = c / 255.0;
            return v <= 0.04045 ? v / 12.92 : System.Math.Pow((v + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Linear(color.R) + 0.7152 * Linear(color.G) + 0.0722 * Linear(color.B);
    }

    internal static double ContrastRatio(Color foreground, Color background)
    {
        double f = Luminance(foreground), b = Luminance(background);
        return (System.Math.Max(f, b) + 0.05) / (System.Math.Min(f, b) + 0.05);
    }

    internal static Color ContrastText(Color background) =>
        ContrastRatio(Colors.Black, background) >= ContrastRatio(Colors.White, background)
            ? Colors.Black : Colors.White;

    // Keep an already readable palette unchanged. Otherwise move the preferred
    // color towards the higher-contrast endpoint until the small-text target is met.
    // Called only during theme application, not per animation frame.
    internal static Color ReadableStatusText(ThemeColors theme) => ReadableText(theme.StatusText, theme.CardBg);

    internal static Color ReadableText(Color preferred, Color background)
    {
        const double minimum = 4.5;
        if (ContrastRatio(preferred, background) >= minimum) return preferred;
        var endpoint = ContrastText(background);
        for (int step = 1; step <= 100; step++)
        {
            byte Blend(byte a, byte b) => (byte)System.Math.Round(a + (b - a) * (step / 100.0));
            var candidate = Color.FromRgb(Blend(preferred.R, endpoint.R),
                Blend(preferred.G, endpoint.G), Blend(preferred.B, endpoint.B));
            if (ContrastRatio(candidate, background) >= minimum) return candidate;
        }
        return endpoint;
    }
}
