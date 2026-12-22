using System.Globalization;
using System.Net;
using System.Text;

namespace GearWin.Migration;

// One offline presentation of a finite, read-only observation. No script,
// remote resources, score, inferred thresholds or additional host inspection.
public static class LinuxHealthReport
{
    private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;
    private static string E(string? text) => WebUtility.HtmlEncode(text ?? "Unavailable");
    private static string N(double? value, string unit = "") =>
        value is double d && double.IsFinite(d) ? d.ToString("0.##", Culture) + unit : "Unavailable";
    private static string Bytes(long? value) =>
        value is long bytes && bytes >= 0 ? N(bytes / 1073741824d, " GiB") : "Unavailable";
    private static double? Used(long? total, long? available) =>
        total is > 0 && available is >= 0 && available <= total ? 100d * (total.Value - available.Value) / total.Value : null;

    public static string Render(LinuxHealthSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var html = new StringBuilder("""
            <!doctype html>
            <html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
            <meta http-equiv="Content-Security-Policy" content="default-src 'none'; style-src 'unsafe-inline'; base-uri 'none'; form-action 'none'">
            <title>GearWin · Linux health observation</title>
            <style>
            :root{color-scheme:light dark;--bg:#edf2f8;--card:#fff;--text:#172c41;--muted:#41566d;--line:#cbd5e1;--accent:#1760b0}
            @media(prefers-color-scheme:dark){:root{--bg:#111926;--card:#1b2737;--text:#edf4fd;--muted:#b3c5d9;--line:#42536a;--accent:#82beff}}
            *{box-sizing:border-box}body{margin:0;background:var(--bg);color:var(--text);font:16px/1.5 system-ui,sans-serif}
            main{max-width:1120px;margin:auto;padding:28px 18px}h1{font-size:clamp(1.7rem,4vw,2.4rem);margin:.2em 0}
            h2{font-size:1.2rem;margin:0 0 .6em}p{margin:.5em 0}.eyebrow{letter-spacing:.13em;font-weight:700;color:var(--accent)}
            .grid{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,240px),1fr));gap:16px;margin:20px 0}
            section{background:var(--card);border:1px solid var(--line);border-radius:14px;padding:20px;overflow-wrap:anywhere}
            .value{font-size:2rem;font-weight:650;font-variant-numeric:tabular-nums}.muted{color:var(--muted)}
            meter{width:100%;height:18px;accent-color:var(--accent)}.io-rate{display:block;min-width:100px;margin-top:3px;height:12px}.io-value{font-variant-numeric:tabular-nums}dl{margin:.5em 0}dt{color:var(--muted)}dd{margin:0 0 .6em;font-weight:600}
            table{border-collapse:collapse;width:100%;text-align:left}th,td{padding:10px 6px;border-bottom:1px solid var(--line);vertical-align:top}
            .scroll{overflow-x:auto}footer{margin-top:20px;color:var(--muted)}@media print{main{padding:0}section{break-inside:avoid}}
            </style></head><body><main>
            <header><div class="eyebrow">GEARWIN / LINUX</div><h1>System health observation</h1>
            """);
        html.Append("<p class=\"muted\">Captured UTC: ").Append(E(snapshot.CapturedAtUtc.ToUniversalTime().ToString("u", Culture)))
            .Append("</p><p>").Append(E(snapshot.Scope)).Append("</p></header><div class=\"grid\">");
        void Card(string label, double? percent, string detail)
        {
            if (percent is double p && (!double.IsFinite(p) || p < 0 || p > 100)) percent = null;
            html.Append("<section><h2>").Append(E(label)).Append("</h2><p class=\"value\">").Append(E(N(percent, "%"))).Append("</p>");
            if (percent is double valid)
                html.Append("<meter min=\"0\" max=\"100\" value=\"").Append(valid.ToString("0.##", Culture))
                    .Append("\" aria-label=\"").Append(E(label)).Append("\"></meter>");
            html.Append("<p class=\"muted\">").Append(E(detail)).Append("</p></section>");
        }
        Card("CPU non-idle", snapshot.CpuNonIdlePercent, "Sample: " + N(snapshot.CpuSampleMilliseconds, " ms"));
        var m = snapshot.Memory;
        Card("Memory used", Used(m.TotalBytes, m.AvailableBytes),
            "Available: " + Bytes(m.AvailableBytes) + " / Total: " + Bytes(m.TotalBytes));
        Card("Swap used", Used(m.SwapTotalBytes, m.SwapFreeBytes),
            m.SwapTotalBytes == 0 ? "No swap capacity reported." :
            "Free: " + Bytes(m.SwapFreeBytes) + " / Total: " + Bytes(m.SwapTotalBytes));
        html.Append("<section><h2>Load and uptime</h2><dl>");
        void Pair(string label, string value) => html.Append("<dt>").Append(E(label)).Append("</dt><dd>").Append(E(value)).Append("</dd>");
        Pair("1 minute", N(snapshot.LoadAverage?.OneMinute));
        Pair("5 minutes", N(snapshot.LoadAverage?.FiveMinutes));
        Pair("15 minutes", N(snapshot.LoadAverage?.FifteenMinutes));
        Pair("Uptime", N(snapshot.UptimeSeconds is double seconds ? seconds / 3600d : null, " h"));
        html.Append("</dl></section></div><section><h2>Thermal zones</h2>");
        var thermal = snapshot.ThermalZones;
        html.Append("<p class=\"muted\">").Append(thermal.SourceReadable ?
            thermal.Incomplete ? "Partial kernel inventory." : "Kernel inventory read; not proof of complete hardware coverage." :
            "Thermal source unavailable.").Append("</p>");
        if (thermal.Zones.Count == 0) html.Append("<p>No thermal observations available.</p>");
        else
        {
            html.Append("<div class=\"scroll\"><table><thead><tr><th scope=\"col\">Zone</th><th scope=\"col\">Kernel label</th><th scope=\"col\">Temperature</th></tr></thead><tbody>");
            foreach (var zone in thermal.Zones.Take(LinuxHealthDiagnostics.MaxThermalZones))
                html.Append("<tr><td>").Append(E(zone.Zone)).Append("</td><td>").Append(E(zone.Type))
                    .Append("</td><td>").Append(E(N(zone.Celsius, " °C"))).Append("</td></tr>");
            html.Append("</tbody></table></div>");
        }
        html.Append("</section><section><h2>Hardware monitor channels</h2><p class=\"muted\">");
        var hwmon = snapshot.HardwareMonitor;
        html.Append(hwmon.SourceReadable ? hwmon.Incomplete ? "Partial hardware monitor inventory." :
            "Kernel channel inventory read; not proof of complete hardware coverage." : "Hardware monitor source unavailable.");
        html.Append(" Driver labels are not confirmed component identities. Unknown temperature units remain raw.</p>");
        if (hwmon.Channels.Count == 0) html.Append("<p>No hardware monitor observations available.</p>");
        else
        {
            html.Append("<div class=\"scroll\"><table><thead><tr><th scope=\"col\">Device / driver</th><th scope=\"col\">Channel</th><th scope=\"col\">Reading</th></tr></thead><tbody>");
            foreach (var channel in hwmon.Channels.Take(LinuxHardwareMonitor.MaxChannels))
            {
                string reading = channel.Unit != null ? N(channel.Value, " " + channel.Unit) :
                    channel.RawValue is long raw ? raw.ToString(Culture) + " (raw; unit unconfirmed)" : "Unavailable";
                html.Append("<tr><td>").Append(E(channel.Device + " / " + (channel.DriverLabel ?? "Unavailable")))
                    .Append("</td><td>").Append(E(channel.Channel + (channel.Label == null ? "" : " · " + channel.Label)))
                    .Append("</td><td>").Append(E(reading)).Append("</td></tr>");
            }
            html.Append("</tbody></table></div>");
        }
        html.Append("</section><section><h2>Kernel block devices</h2><p class=\"muted\">");
        var block = snapshot.BlockDevices;
        html.Append(block.SourceReadable ? block.Incomplete ? "Partial kernel block inventory." : "Kernel block inventory read." :
            "Kernel block inventory unavailable.");
        html.Append(" Not a physical disk count. Virtual and stacked devices can overlap; capacities are not summed. Not free space or SMART health.</p>");
        if (block.Devices.Count == 0) html.Append("<p>No block device observations available.</p>");
        else
        {
            static string FlagText(bool? value) => value.HasValue ? value.Value ? "Yes" : "No" : "Unavailable";
            html.Append("<div class=\"scroll\"><table><thead><tr><th scope=\"col\">Kernel device</th><th scope=\"col\">Capacity</th><th scope=\"col\">Read-only flag</th><th scope=\"col\">Removable flag</th><th scope=\"col\">Rotational flag</th></tr></thead><tbody>");
            foreach (var device in block.Devices.Take(LinuxBlockInventory.MaxDevices))
                html.Append("<tr><td>").Append(E(device.Name)).Append("</td><td>").Append(E(Bytes(device.CapacityBytes)))
                    .Append("</td><td>").Append(FlagText(device.ReadOnly)).Append("</td><td>").Append(FlagText(device.Removable))
                    .Append("</td><td>").Append(FlagText(device.Rotational)).Append("</td></tr>");
            html.Append("</tbody></table></div>");
        }
        html.Append("</section><section><h2>Observed block I/O</h2><p class=\"muted\">");
        var io = snapshot.DiskActivity;
        html.Append(io.SourceReadable ? io.Incomplete ? "Partial counter observation." : "Counter observation available." :
            "Counter observation unavailable.");
        html.Append(" Not a benchmark. Rates are per kernel device; stacked devices may overlap. No total is calculated.</p>");
        if (io.SampleMilliseconds is double ms) html.Append("<p>Sample: ").Append(E(N(ms, " ms"))).Append("</p>");
        if (io.Devices.Count == 0) html.Append("<p>No comparable device observations available.</p>");
        else
        {
            var rows = io.Devices.Take(LinuxBlockInventory.MaxDevices).ToArray();
            static bool ValidRate(double? v) => v is double n && double.IsFinite(n) && n >= 0;
            double maximum = rows.SelectMany(row => new[] { row.ReadBytesPerSecond, row.WriteBytesPerSecond })
                .Where(ValidRate).Select(v => v!.Value).DefaultIfEmpty(0d).Max();
            static string Rate(double v) => v == 0 ? "0 MiB/s" :
                v < 10485.76 ? v.ToString("0.##", Culture) + " B/s" : N(v / 1048576d, " MiB/s");
            if (maximum > 0) html.Append("<p class=\"muted\">Shared read/write scale: 0 to ")
                .Append(E(Rate(maximum))).Append(" (maximum observed, not device capability).</p>");
            else html.Append("<p class=\"muted\">No positive observed rate for a shared scale.</p>");
            void RateCell(double? value, string label)
            {
                html.Append("<td>");
                if (!ValidRate(value)) html.Append("Unavailable");
                else
                {
                    double v = value!.Value;
                    html.Append("<span class=\"io-value\">").Append(E(Rate(v))).Append("</span>");
                    if (maximum > 0)
                        html.Append("<meter class=\"io-rate\" min=\"0\" max=\"")
                            .Append(maximum.ToString("R", Culture)).Append("\" value=\"")
                            .Append(v.ToString("R", Culture)).Append("\" aria-label=\"")
                            .Append(E(label)).Append("\"></meter>");
                }
                html.Append("</td>");
            }
            html.Append("<div class=\"scroll\"><table><thead><tr><th scope=\"col\">Kernel device</th><th scope=\"col\">Read</th><th scope=\"col\">Write</th></tr></thead><tbody>");
            foreach (var device in rows)
            {
                html.Append("<tr><td>").Append(E(device.Device)).Append("</td>");
                RateCell(device.ReadBytesPerSecond, device.Device + " read rate");
                RateCell(device.WriteBytesPerSecond, device.Device + " write rate");
                html.Append("</tr>");
            }
            html.Append("</tbody></table></div>");
        }
        html.Append("</section><section><h2>Selected device SMART observation</h2><p class=\"muted\">Explicit local read only. Kernel identity checked before and after the command; not a guarantee of physical identity or future reliability.</p>");
        if (snapshot.LiveSmart is LinuxSmartReadResult live)
        {
            html.Append("<dl>");
            Pair("Selected device", live.Device);
            Pair("Observation UTC", live.ObservedAtUtc.ToUniversalTime().ToString("u", Culture));
            Pair("Read outcome", live.Status switch
            {
                "DeviceIdentityUnavailable" => "Device identity unavailable",
                "DeviceIdentityChanged" => "Device identity changed; report discarded",
                "SmartctlUnavailable" => "Smartctl not available in a standard system directory",
                "InvalidExitStatus" => "Invalid process exit status",
                "ExitStatusMismatch" => "Process and report exit statuses differ; report discarded",
                "TimedOut" => "Read deadline exceeded",
                "ReadUnavailable" => "Read unavailable or report not confirmed",
                "AcquisitionIncomplete" => "Acquisition incomplete",
                "ReportWithDiagnosticOutput" => "Report returned with additional diagnostic output",
                "ReportReturned" => "Report returned (not a health verdict)",
                _ => "Unconfirmed read outcome"
            });
            html.Append("</dl>");
            if (live.Evidence is LinuxSmartObservation liveEvidence) SmartDetails(liveEvidence);
        }
        else html.Append("<p>No explicit local SMART read requested.</p>");
        html.Append("</section><section><h2>Imported SMART report</h2><p class=\"muted\">Not a live device observation. Imported evidence is not authenticated, time-verified or matched to this host.</p>");
        if (snapshot.ImportedSmart is not LinuxSmartObservation smart)
            html.Append("<p>No SMART report imported.</p>");
        else SmartDetails(smart);
        void SmartDetails(LinuxSmartObservation smart)
        {
            html.Append("<p>").Append(smart.AcquisitionIncomplete ? "Acquisition incomplete (smartctl exit bits 0–2)." : "No acquisition failure indicated by exit bits 0–2.").Append("</p>");
            if (smart.FailureOrThresholdReported) html.Append("<p>Failure or threshold warning reported by smartctl.</p>");
            if (smart.HistoricalWarningReported) html.Append("<p>Additional historical warnings indicated by smartctl.</p>");
            html.Append("<dl>");
            Pair("Protocol", smart.Protocol ?? "Unavailable");
            Pair("Raw exit status", smart.ExitStatus.ToString(Culture));
            Pair("Reported SMART result", smart.ReportedPassed is bool passed ? passed ? "Pass reported" : "Failure reported" : "Unavailable");
            Pair("Temperature", N(smart.TemperatureCelsius, " °C"));
            Pair("Power-on hours", smart.PowerOnHours?.ToString(Culture) ?? "Unavailable");
            Pair("NVMe critical warning byte", smart.CriticalWarning?.ToString(Culture) ?? "Unavailable");
            Pair("NVMe endurance used (reported)", N(smart.PercentageUsed, "%"));
            Pair("NVMe available spare", N(smart.AvailableSparePercent, "%"));
            Pair("NVMe media errors", smart.MediaErrors?.ToString(Culture) ?? "Unavailable");
            html.Append("</dl><p>A reported pass does not guarantee future reliability.</p>");
        }
        html.Append("</section><footer>Read-only snapshot. No health score, hardware safety verdict, or continuous monitoring. Unknown readings are not zero.</footer></main></body></html>");
        return html.ToString();
    }
}
