using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;

namespace OptimizerWpf.Services;

// Presentation of the existing HealthScoreService snapshot, not another scanner.
// A stable issue identity drives the tab, subpage and exact setting together.
public sealed record HealthAttentionHint(Visibility Visibility, string Message);

public sealed class HealthAttentionState : INotifyPropertyChanged
{
    public static HealthAttentionState Instance { get; } = new();
    private static readonly HealthAttentionHint Empty = new(Visibility.Collapsed, "");
    private IReadOnlyDictionary<string, HealthAttentionHint> _hints =
        new Dictionary<string, HealthAttentionHint>(StringComparer.Ordinal);

    private HealthResult? _lastResult;

    public event PropertyChangedEventHandler? PropertyChanged;
    public HealthAttentionHint this[string key] => _hints.TryGetValue(key, out var hint) ? hint : Empty;

    // Dynamic navigation templates carry a stable route in their data context.
    // WPF's binding engine handles detachment when the template is discarded.
    public static readonly DependencyProperty TargetProperty = DependencyProperty.RegisterAttached(
        "Target", typeof(string), typeof(HealthAttentionState), new PropertyMetadata(null, OnTargetChanged));

    public static string? GetTarget(DependencyObject element) => (string?)element.GetValue(TargetProperty);
    public static void SetTarget(DependencyObject element, string? value) => element.SetValue(TargetProperty, value);

    private static void OnTargetChanged(DependencyObject target, DependencyPropertyChangedEventArgs args)
    {
        if (target is not FrameworkElement element) return;
        var key = args.NewValue as string;
        if (string.IsNullOrEmpty(key))
        {
            System.Windows.Data.BindingOperations.ClearBinding(element, UIElement.VisibilityProperty);
            System.Windows.Data.BindingOperations.ClearBinding(element, FrameworkElement.ToolTipProperty);
            element.Visibility = Visibility.Collapsed;
            return;
        }
        element.SetBinding(UIElement.VisibilityProperty,
            new System.Windows.Data.Binding("[" + key + "].Visibility") { Source = Instance });
        element.SetBinding(FrameworkElement.ToolTipProperty,
            new System.Windows.Data.Binding("[" + key + "].Message") { Source = Instance });
    }

    internal static string? Leaf(HealthIssue issue) => issue.FixType switch
    {
        "Storage" => "Storage",
        "Startup" => "Startup",
        "Defender" or "DefenderOtherAV" => "Defender",
        "RestorePoint" => "RestorePoint",
        "Restart" => "Restart",
        "Unknown" => issue.SubjectKey switch
        {
            "HealthData_DiskSpace" => "Storage",
            "HealthData_StartupEntries" => "Startup",
            "HealthData_Antivirus" or "HealthData_OtherAntivirus" => "Defender",
            "HealthData_RestorePoints" => "RestorePoint",
            "HealthData_PendingReboot" => "Restart",
            _ => null
        },
        _ => null
    };

    internal static string? Route(string leaf) => leaf switch
    {
        "Storage" => "Health#2",
        "Startup" => "Health#3",
        "Defender" => "Network#0",
        "RestorePoint" => "System#1",
        "Restart" => "System#0",
        _ => null
    };

    internal static IReadOnlyDictionary<string, HealthAttentionHint> Build(HealthResult result, string? language = null)
    {
        language ??= LanguageService.Current;
        var messages = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        void Add(string key, string title)
        {
            if (!messages.TryGetValue(key, out var list)) messages[key] = list = new();
            if (!list.Contains(title, StringComparer.Ordinal)) list.Add(title);
        }
        foreach (var issue in result.Issues)
        {
            if (Leaf(issue) is not string leaf || Route(leaf) is not string route) continue;
            var title = issue.TitleFor(language);
            Add(leaf, title);
            Add(route, title);
            Add(route[..route.IndexOf('#')], title);
        }
        return messages.ToDictionary(pair => pair.Key,
            pair => new HealthAttentionHint(Visibility.Visible, string.Join(Environment.NewLine, pair.Value)),
            StringComparer.Ordinal);
    }

    // Only the main window dispatcher publishes. Binding indexers update all
    // currently mounted views; future pages read the same retained snapshot.
    internal void Apply(HealthResult result)
    {
        _lastResult = result;
        Relocalize(LanguageService.Current);
    }

    // Preserve the last observed findings while a new native scan is pending.
    internal void Relocalize(string language)
    {
        if (_lastResult == null) return;
        var next = Build(_lastResult, language);
        if (_hints.Count == next.Count && next.All(pair =>
            _hints.TryGetValue(pair.Key, out var old) && old == pair.Value)) return;
        _hints = next;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
    }
}
