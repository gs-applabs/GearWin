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
    internal static IReadOnlyList<HardwareSceneItem> Project(DeviceSummary snapshot, string unavailable,
        IReadOnlyList<GpuLiveReading>? gpuReadings = null, Func<string, string>? translate = null)
    {
        translate ??= LanguageService.T;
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
        string DiskDetail(StorageDriveInfo drive)
        {
            var health = translate(drive.Health switch
            {
                "Healthy" => "Sys_DriveHealthy", "Warning" => "Sys_DriveWarning",
                _ => "Sys_DriveHealthUnknown"
            });
            var size = double.IsFinite(drive.FreeGb) && double.IsFinite(drive.TotalGb) &&
                drive.TotalGb > 0 && drive.FreeGb >= 0 && drive.FreeGb <= drive.TotalGb
                ? $"{drive.FreeGb:0.#} GB {translate("Sys_DrivesFreeOf")} {drive.TotalGb:0.#} GB"
                : unavailable;
            return $"{drive.Letter}: {health} · {size}";
        }
        string gpuDetail = Names(snapshot.Gpus.Select(g => g.Name));
        // Reuse the already-completed adapter read, only when it covers the
        // same inventory rows. A null measurement stays unavailable.
        if (gpuReadings != null && gpuReadings.Count == snapshot.Gpus.Count && gpuKnown)
        {
            var readings = snapshot.Gpus.Select((g, i) => (Gpu: g, Live: gpuReadings[i]))
                .Where(x => Known(x.Gpu.Name)).ToArray();
            gpuDetail = string.Join(Environment.NewLine, readings.Take(4).Select(x =>
                x.Gpu.Name + ": " + string.Format(translate("Gpu_Live"),
                    x.Live.Matched && x.Live.UsagePercent is int usage && usage >= 0 && usage <= 100 ? usage + "%" : unavailable,
                    x.Live.Matched && x.Live.DedicatedUsedBytes is long bytes && bytes >= 0 ? $"{bytes / 1073741824.0:0.0} GB" : unavailable,
                    x.Live.TemperatureCelsius is int temp ? temp + " °C" : unavailable,
                    x.Live.Volts is double volts && double.IsFinite(volts) && volts >= 0 ? $"{volts:0.000} V" : unavailable)));
            if (readings.Length > 4) gpuDetail += $" (+{readings.Length - 4})";
        }
        var diskDetail = drivesKnown ? Names(snapshot.Drives.Where(d => Known(d.Letter)).Select(DiskDetail)) : unavailable;
        return new[]
        {
            new HardwareSceneItem("Sys_CpuTitle", cpuKnown ? snapshot.Cpu.Name! : unavailable, cpuKnown),
            new HardwareSceneItem("Sys_RamTitle", ramKnown ? $"{snapshot.Ram.TotalGb:0.##} GB" : unavailable, ramKnown),
            new HardwareSceneItem("Sys_GpuTitle", gpuDetail, gpuKnown),
            new HardwareSceneItem("Sys_DrivesTitle", diskDetail, drivesKnown),
        };
    }
}
