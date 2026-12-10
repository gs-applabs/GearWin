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

        private StatusService.Scope? _activity;

        private void SetBusy(bool busy, string? key = null)
        {
            foreach (var b in new[] { BtnSummaryTxt, BtnSummaryPdf, BtnDiagZip, BtnBattery, BtnSystemInfo, BtnProblem }) b.IsEnabled = !busy;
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
            _activity?.End(detail);
        }

        private void Toast(string text) => (Window.GetWindow(this) as MainWindow)?.ShowToast(text);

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
                using var explorer = Process.Start(new ProcessStartInfo(OptimizerWpf.Services.SystemExecutables.Explorer, $"/select,\"{path}\"") { UseShellExecute = true });
                Complete("Center_ReportSaved", path);
            }
            catch (Exception ex) { Complete("Center_ReportFailed", UserError.Text(ex)); }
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
            catch (Exception ex) { Complete("Health_DiagnosticsZipFailed", " " + UserError.Text(ex)); }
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
            catch (Exception ex) { Complete("Health_BatteryReportFailed", " " + UserError.Text(ex)); }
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
                using var explorer = Process.Start(new ProcessStartInfo(OptimizerWpf.Services.SystemExecutables.Explorer, $"/select,\"{path}\"") { UseShellExecute = true });
                Complete("Reports_ProblemBundleDone", path);
            }
            catch (Exception ex) { Fail(ex); }
            finally { SetBusy(false); }
        }

        private async void BtnSystemInfo_Click(object sender, RoutedEventArgs e)
        {
            SetBusy(true, "Reports_SystemInfo");
            try
            {
                if (!await AdvancedToolsService.CreateSystemReportAsync())
                    Complete("Adv_SystemReportFailed");
            }
            catch (Exception ex) { Fail(ex); }
            finally { SetBusy(false); }
        }
    }
}
