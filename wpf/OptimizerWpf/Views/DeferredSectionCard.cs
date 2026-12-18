using System;
using System.Windows;
using System.Windows.Controls;

namespace OptimizerWpf.Views;

// Lightweight marker for existing compiled XAML controls. Only fixed,
// application-owned card identities can be materialized; no dynamic XAML,
// persisted view cache or external factory.
public sealed class DeferredSectionCard : FrameworkElement
{
    public string CardKey { get; set; } = "";

    internal static bool IsKnown(string view, string key) =>
        (view, key) is ("Health", "Reports") or ("Health", "@Recovery") or ("Advanced", "@PowerTools");

    internal UserControl CreateCard()
    {
        UserControl card = CardKey switch
        {
            "Reports" => new ReportsCard(),
            "@Recovery" => new RecoveryCards(),
            "@PowerTools" => new PowerToolsCards(),
            _ => throw new InvalidOperationException("Unknown deferred section: " + CardKey)
        };
        card.Margin = Margin;
        return card;
    }
}
