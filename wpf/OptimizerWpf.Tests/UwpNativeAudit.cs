using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using OptimizerWpf.Views;

namespace OptimizerWpf.Tests;

// Real current-user inventory, no uninstall, no restore-point creation.
internal static class UwpNativeAudit
{
    internal static string Run(Window owner, List<string> failures, Action<int> pump)
    {
        // Deterministic populated native regression runs even on Store-less Server images.
        var fixture = new UwpAppManagerWindow(autoScan: false) { Owner = owner, ShowInTaskbar = false };
        try
        {
            fixture.Show();
            fixture.PublishRows(new[] {
                new UwpAppManagerWindow.AppRow(new OptimizerWpf.Services.UwpAppInfo("Microsoft.BingNews", "Microsoft.BingNews_1.2.3.4_x64__8wekyb3d8bbwe"), null),
                new UwpAppManagerWindow.AppRow(new OptimizerWpf.Services.UwpAppInfo("Microsoft.WindowsStore", "Microsoft.WindowsStore_1.2.3.4_x64__8wekyb3d8bbwe"), null)
            });
            pump(30);
            var fixtureList = (ListBox)fixture.FindName("ListApps");
            var fixtureRows = fixtureList.Items.Cast<UwpAppManagerWindow.AppRow>().ToArray();
            if (fixtureRows.Length != 2 || fixtureRows.Any(r => r.Selected))
                failures.Add("UWP populated fixture publication failed");
            var core = fixtureRows.FirstOrDefault(r => !r.CanSelect);
            if (core == null) failures.Add("UWP fixture protected row missing");
            else { core.Selected = true; if (core.Selected) failures.Add("UWP fixture protected row selected"); }
            Console.WriteLine("UWP populated synthetic publication fixture; not real inventory evidence");
        }
        finally { fixture.Close(); owner.Activate(); }
        var host = new UwpAppManagerWindow { Owner = owner, ShowInTaskbar = false };
        try
        {
            host.Show();
            var scan = (Button)host.FindName("BtnScan");
            var list = (ListBox)host.FindName("ListApps");
            var review = (Button)host.FindName("BtnReview");
            var stop = (Button)host.FindName("BtnStop");
            var elapsed = Stopwatch.StartNew();
            while (!scan.IsEnabled && elapsed.Elapsed < TimeSpan.FromSeconds(90)) pump(100);
            if (!scan.IsEnabled) { failures.Add("UWP inventory timed out"); return "failed: timeout"; }
            var rows = list.Items.Cast<UwpAppManagerWindow.AppRow>().ToArray();
            if (rows.Length == 0)
            {
                // A Server image can legitimately have no eligible Store packages.
                // Distinguish a verified empty environment from populated inventory acceptance.
                var status = (TextBlock)host.FindName("TxtStatus");
                // An independent read-only native count distinguishes a genuinely
                // empty Store-less image from a UI/inventory projection failure.
                var probe = OptimizerWpf.Services.RecoveryMetadataProbe.ReadPowerShellInventoryAsync(
                    "$ErrorActionPreference='Stop'; $p=@(Get-AppxPackage); " +
                    "$eligible=@($p | Where-Object { -not $_.IsFramework -and -not $_.IsResourcePackage -and -not $_.NonRemovable -and $_.SignatureKind -eq 'Store' }); " +
                    "Write-Output ('total=' + $p.Count + '; eligible=' + $eligible.Count)");
                var watch = Stopwatch.StartNew();
                while (!probe.IsCompleted && watch.Elapsed < TimeSpan.FromSeconds(30)) pump(100);
                string evidence = probe.IsCompletedSuccessfully && probe.Result.Success ? probe.Result.Output.Trim() : "native count unavailable";
                var match = System.Text.RegularExpressions.Regex.Match(evidence, @"\Atotal=([0-9]+); eligible=([0-9]+)\z");
                var expectedStatus = OptimizerWpf.Services.LanguageService.T("Uwp_FoundPrefix") + "0" +
                    OptimizerWpf.Services.LanguageService.T("Uwp_FoundSuffix");
                bool verifiedEmpty = match.Success && int.TryParse(match.Groups[1].Value, out var total) && total >= 0 &&
                    match.Groups[2].Value == "0" && status.Text == expectedStatus && !review.IsEnabled && !stop.IsEnabled;
                if (verifiedEmpty && Environment.GetEnvironmentVariable("GEARWIN_UWP_ALLOW_VERIFIED_EMPTY") == "1")
                {
                    var limitation = "verified empty; populated real inventory NOT certified; " + evidence;
                    Console.WriteLine("UWP native coverage: " + limitation);
                    return limitation;
                }
                failures.Add("UWP inventory yielded no rows; real inventory not certified; native count=" + evidence + "; status=" + status.Text);
                return "failed: " + evidence;
            }
            if (review.IsEnabled || stop.IsEnabled || rows.Any(r => r.Selected))
                failures.Add("UWP unsafe initial selection or stop state");
            if (rows.Select(r => r.Identity).Distinct(StringComparer.OrdinalIgnoreCase).Count() != rows.Length)
                failures.Add("UWP duplicate package identity");
            foreach (var row in rows.Where(r => !r.CanSelect))
            {
                row.Selected = true;
                if (row.Selected) failures.Add("UWP protected row accepted selection");
            }
            var selectable = rows.FirstOrDefault(r => r.CanSelect);
            if (selectable != null)
            {
                selectable.Selected = true;
                if (!review.IsEnabled) failures.Add("UWP selected row did not enable review");
                var search = (TextBox)host.FindName("TxtSearch");
                search.Text = "__gearwin_no_match_8b3f4__";
                pump(20);
                if (list.Items.Count != 0 || !selectable.Selected || !review.IsEnabled)
                    failures.Add("UWP hidden selection not retained");
                ((Button)host.FindName("BtnClear")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (selectable.Selected || review.IsEnabled) failures.Add("UWP clear selection failed");
                search.Text = "";
            }
            Console.WriteLine($"UWP real inventory rows={rows.Length}, localIcons={rows.Count(r => r.Icon != null)}, selectable={rows.Count(r => r.CanSelect)}; no mutation");
            return $"populated real inventory: {rows.Length} rows; selection and protection checks executed";
        }
        finally { host.Close(); owner.Activate(); }
    }
}
