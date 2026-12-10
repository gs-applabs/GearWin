using System;
using System.Collections.Generic;
using System.Linq;
using OptimizerWpf.Services;

namespace OptimizerWpf.Views;

// A bounded, read-only projection of the existing device snapshot. No sensor
// discovery, timers, guessed health scores or fabricated physical topology.
internal sealed record HardwareSceneItem(string TitleKey, string Detail, bool Observed);
internal static class HardwareSceneModel
{
    internal static IReadOnlyList<HardwareSceneItem> Project(DeviceSummary snapshot, string unavailable)
    {
        static bool Known(string? value) => !string.IsNullOrWhiteSpace(value) && value != "?";
        string Names(IEnumerable<string> names)
        {
            var values = names.Where(Known).ToArray();
            if (values.Length == 0) return unavailable;
            return string.Join(" · ", values.Take(4)) + (values.Length > 4 ? $" (+{values.Length - 4})" : "");
        }
        var ramKnown = snapshot.Ram.InventoryComplete && double.IsFinite(snapshot.Ram.TotalGb) && snapshot.Ram.TotalGb > 0;
        var cpuKnown = Known(snapshot.Cpu.Name);
        var gpuKnown = snapshot.Gpus.Any(g => Known(g.Name));
        var drivesKnown = snapshot.Drives.Any(d => Known(d.Letter));
        return new[]
        {
            new HardwareSceneItem("Sys_CpuTitle", cpuKnown ? snapshot.Cpu.Name! : unavailable, cpuKnown),
            new HardwareSceneItem("Sys_RamTitle", ramKnown ? $"{snapshot.Ram.TotalGb:0.##} GB" : unavailable, ramKnown),
            new HardwareSceneItem("Sys_GpuTitle", Names(snapshot.Gpus.Select(g => g.Name)), gpuKnown),
            new HardwareSceneItem("Sys_DrivesTitle", Names(snapshot.Drives.Select(d => d.Letter)), drivesKnown),
        };
    }
}
