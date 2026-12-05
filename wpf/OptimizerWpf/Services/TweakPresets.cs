using System;
using System.Collections.Generic;
using System.Linq;

namespace OptimizerWpf.Services;

// Ready-made groups of existing switches. A preset only turns switches on, one by one through the
// same journaled path as a click, so each change can be undone on its own.
internal static class TweakPresets
{
    internal sealed record Preset(string NameKey, IReadOnlyList<string> Ids);

    internal static IReadOnlyList<Preset> All { get; } = new[]
    {
        new Preset("Preset_Privacy", new[] { "Telemetry", "IrisRecommendations", "RecallCU", "ClickToDo", "AiServiceLM", "CopilotBtn", "EdgeAI" }),
        new Preset("Preset_Ai", new[] { "CopilotBtn", "RecallCU", "ClickToDo", "AiServiceLM", "EdgeAI", "PaintAI", "NotepadAI" }),
        new Preset("Preset_Explorer", new[] { "ClassicMenu", "HideFileExt", "ClipboardHistory", "IrisRecommendations" }),
        new Preset("Preset_Gaming", new[] { "GameBar", "MouseAccel", "NetThrottle", "SysResponsiveness" })
    };

    internal static Preset? Find(string? nameKey) => All.FirstOrDefault(p => p.NameKey == nameKey);

    // State null means Windows' value could not be read; such a switch is never touched.
    internal static (List<T> Pending, List<T> AlreadyOn, List<T> Unknown) Plan<T>(Preset preset, IEnumerable<T> rows,
        Func<T, string?> id, Func<T, bool?> state)
    {
        var members = rows.Where(row => preset.Ids.Contains(id(row))).ToList();
        var states = members.Select(row => (Row: row, State: state(row))).ToList();
        return (states.Where(s => s.State == false).Select(s => s.Row).ToList(),
            states.Where(s => s.State == true).Select(s => s.Row).ToList(),
            states.Where(s => s.State == null).Select(s => s.Row).ToList());
    }
}
