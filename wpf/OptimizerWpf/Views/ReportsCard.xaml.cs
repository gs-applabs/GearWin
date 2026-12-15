using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using OptimizerWpf.Services;

namespace OptimizerWpf.Views
{
    public partial class ReportsCard : UserControl
    {
        public ReportsCard() => InitializeComponent();

        private void BtnTimeline_Click(object sender, RoutedEventArgs e) =>
            new HealthTimelineWindow { Owner = Window.GetWindow(this) }.ShowDialog();

        private void BtnActivity_Click(object sender, RoutedEventArgs e) =>
            new ActionLogWindow { Owner = Window.GetWindow(this) }.ShowDialog();

        private StatusService.Scope? _activity;

        private void SetBusy(bool busy, string? key = null)
        {
            foreach (var b in new[] { BtnSummaryTxt, BtnSummaryPdf, BtnDiagZip, BtnBattery, BtnSystemInfo, BtnProblem }) b.IsEnabled = !busy;
            BarReportsProgress.IsIndeterminate = busy;
            BarReportsProgress.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
            _activity?.Dispose();
            _activity = busy ? StatusService.BeginKeyScope(key!) : null;
        }

        private void Complete(string key, string suffix = "")
        {
            TxtReportsStatus.Text = LanguageService.T(key) + suffix;
            _activity?.EndKeySuffix(key, suffix);
        }

        private void Fail(Exception ex)
        {
            var detail = UserError.Text(ex);
            TxtReportsStatus.Text = detail;
            _activity?.EndParts(UserError.StatusParts(ex));
        }

        private void Fail(string key, Exception ex)
        {
            TxtReportsStatus.Text = LanguageService.T(key) + " " + UserError.Text(ex);
            var parts = new System.Collections.Generic.List<StatusService.Part> { StatusService.Part.Key(key), StatusService.Part.Literal(" ") };
            parts.AddRange(UserError.StatusParts(ex));
            _activity?.EndParts(parts);
        }

        private void Toast(string text)
        {
            try { (Window.GetWindow(this) as MainWindow)?.ShowToast(text); }
            catch (Exception ex) { Trace.TraceWarning("Report notification: " + ex.GetType().Name); }
        }

        // Opening Explorer is optional presentation, not part of the save.
        private static void RevealSavedFile(string path)
        {
            try
            {
                using var explorer = Process.Start(new ProcessStartInfo(SystemExecutables.Explorer, $"/select,\"{path}\"") { UseShellExecute = true });
            }
            catch (Exception ex) { Trace.TraceWarning("Report reveal: " + ex.GetType().Name); }
        }

        private async void BtnSummaryTxt_Click(object sender, RoutedEventArgs e) => await ExportSummaryAsync("txt");
        private async void BtnSummaryPdf_Click(object sender, RoutedEventArgs e) => await ExportSummaryAsync("pdf");

        // Ίδια λογική με το Κέντρο Συντήρησης (MaintenanceCenterWindow.ExportReportAsync) - ίδιο SystemReportService.
        private async Task ExportSummaryAsync(string ext)
        {
            SetBusy(true, "Center_ReportBuilding");
            TxtReportsStatus.Text = LanguageService.T("Center_ReportBuilding");
            try
            {
                var version = typeof(App).Assembly.GetName().Version?.ToString(3) ?? "";
                var content = await SystemReportService.GenerateAsync(version);
                var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                    $"GearWin_SystemReport_{DateTime.Now:yyyyMMdd_HHmmss}.{ext}");
                await Task.Run(() => SystemReportService.Save(path, content));
                Complete("Center_ReportSaved", path);
                RevealSavedFile(path);
            }
            catch (Exception ex) { Fail("Center_ReportFailed", ex); }
            finally { SetBusy(false); }
        }

        private async void BtnDiagZip_Click(object sender, RoutedEventArgs e)
        {
            SetBusy(true, "Health_GeneratingDiagnosticsZip");
            try
            {
                var path = await HealthCleanupService.GenerateDiagnosticsZipAsync();
                if (path != null)
                {
                    Complete("Health_DiagnosticsZipSavedPrefix", path);
                    Toast(LanguageService.T("Health_DiagnosticsZipToast"));
                }
                else Complete("Health_DiagnosticsZipFailed");
            }
            catch (Exception ex) { Fail("Health_DiagnosticsZipFailed", ex); }
            finally { SetBusy(false); }
        }

        private async void BtnBattery_Click(object sender, RoutedEventArgs e)
        {
            SetBusy(true, "Health_GeneratingBatteryReport");
            try
            {
                var ok = await HealthCleanupService.GenerateBatteryReportAsync();
                Complete(ok ? "Health_BatteryReportOpened" : "Health_BatteryReportFailed");
                if (ok) Toast(LanguageService.T("Health_BatteryReportOpened"));
            }
            catch (Exception ex) { Fail("Health_BatteryReportFailed", ex); }
            finally { SetBusy(false); }
        }

        private async void BtnProblem_Click(object sender, RoutedEventArgs e)
        {
            SetBusy(true, "Reports_ProblemBundle");
            try
            {
                var version = typeof(App).Assembly.GetName().Version?.ToString(3) ?? "";
                var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), $"GearWin_ProblemReport_{DateTime.Now:yyyyMMdd_HHmmss}.zip");
                await ProblemReportService.CreateAsync(path, version);
                Complete("Reports_ProblemBundleDone", path);
                RevealSavedFile(path);
            }
            catch (Exception ex) { Fail(ex); }
            finally { SetBusy(false); }
        }

        private async void BtnSystemInfo_Click(object sender, RoutedEventArgs e)
        {
            SetBusy(true, "Reports_SystemInfo");
            try
            {
                Complete(await AdvancedToolsService.CreateSystemReportAsync() ? "Sys_Completed" : "Adv_SystemReportFailed");
            }
            catch (Exception ex) { Fail(ex); }
            finally { SetBusy(false); }
        }
    }
}
