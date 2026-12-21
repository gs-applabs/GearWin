using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using OptimizerWpf.Services;

namespace OptimizerWpf.Views;

// Shared static vector badge. No additional animation clocks or timers.
internal static class UpdateDeckBadge
{
    internal static void Apply(Grid badge, Ellipse face, System.Windows.Shapes.Path glyph, Button action, UpdateDeckOutcome outcome)
    {
        string? key = UpdateDeckOutcomePolicy.LabelKey(outcome);
        badge.Visibility = key == null ? Visibility.Collapsed : Visibility.Visible;
        System.Windows.Automation.AutomationProperties.SetHelpText(action, key == null ? "" : LanguageService.T(key));
        if (key == null) return;
        var color = outcome switch
        {
            UpdateDeckOutcome.NoOffers => Color.FromRgb(25, 109, 80),
            UpdateDeckOutcome.Offers => Color.FromRgb(36, 91, 163),
            UpdateDeckOutcome.Error => Color.FromRgb(158, 47, 57),
            _ => Color.FromRgb(133, 87, 22)
        };
        bool hc = SystemParameters.HighContrast;
        face.Fill = hc ? SystemColors.WindowBrush : new SolidColorBrush(color);
        face.Stroke = hc ? SystemColors.WindowTextBrush : Brushes.White;
        glyph.Stroke = hc ? SystemColors.WindowTextBrush : Brushes.White;
        glyph.Data = Geometry.Parse(outcome switch
        {
            UpdateDeckOutcome.NoOffers => "M4,10 L8,14 16,5",
            UpdateDeckOutcome.Offers => "M10,3 L10,15 M5,10 L10,15 15,10",
            UpdateDeckOutcome.Cancelled => "M5,5 L15,15 M15,5 L5,15",
            _ => "M10,3 L10,12 M10,15 L10,16"
        });
    }
}
