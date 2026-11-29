using System.Windows;
using System.Windows.Media;

namespace OptimizerWpf;

// Keep the upstream generated OpsisUI6 resource dictionary intact. Application
// level overrides supply the active GearWin palette to opt-in surfaces.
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

    // WCAG relative luminance, choose the better of black and white.
    internal static Color ContrastText(Color background)
    {
        static double Linear(byte c)
        {
            double v = c / 255.0;
            return v <= 0.04045 ? v / 12.92 : System.Math.Pow((v + 0.055) / 1.055, 2.4);
        }
        double l = 0.2126 * Linear(background.R) + 0.7152 * Linear(background.G) + 0.0722 * Linear(background.B);
        return (l + 0.05) / 0.05 >= 1.05 / (l + 0.05) ? Colors.Black : Colors.White;
    }
}
