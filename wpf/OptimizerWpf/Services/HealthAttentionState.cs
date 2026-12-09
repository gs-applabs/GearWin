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

    public event PropertyChangedEventHandler? PropertyChanged;
    public HealthAttentionHint this[string key] => _hints.TryGetValue(key, out var hint) ? hint : Empty;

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

    internal static IReadOnlyDictionary<string, HealthAttentionHint> Build(HealthResult result)
    {
        var messages = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        void Add(string key, string title)
        {
            if (!messages.TryGetValue(key, out var list)) messages[key] = list = new();
            if (!list.Contains(title, StringComparer.Ordinal)) list.Add(title);
        }
        foreach (var issue in result.Issues)
        {
            if (Leaf(issue) is not string leaf || Route(leaf) is not string route) continue;
            Add(leaf, issue.Title);
            Add(route, issue.Title);
            Add(route[..route.IndexOf('#')], issue.Title);
        }
        return messages.ToDictionary(pair => pair.Key,
            pair => new HealthAttentionHint(Visibility.Visible, string.Join(Environment.NewLine, pair.Value)),
            StringComparer.Ordinal);
    }

    // Only the main window dispatcher publishes. Binding indexers update all
    // currently mounted views; future pages read the same retained snapshot.
    internal void Apply(HealthResult result)
    {
        var next = Build(result);
        if (_hints.Count == next.Count && next.All(pair =>
            _hints.TryGetValue(pair.Key, out var old) && old == pair.Value)) return;
        _hints = next;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
    }
}
