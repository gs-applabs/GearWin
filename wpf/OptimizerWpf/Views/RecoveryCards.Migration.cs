using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using GearWin.Migration;
using OptimizerWpf.Services;

namespace OptimizerWpf.Views
{
    public partial class RecoveryCards
    {
        private sealed record MigrationInstallChoice(ApplicationPlan Plan)
        {
            public string Label => Plan.Candidate!.PackageId + " [winget]";
        }
        private int _migrationInstallGeneration = -1;
        private System.Threading.CancellationTokenSource? _migrationInstallStop;

        private void TranslateMigrationPlanUi()
        {
            TxtMigrationPlanHelp.Text = LanguageService.T("Migration_PlanHelp");
            BtnExportTargetProfile.Content = LanguageService.T("Migration_ExportProfile");
            BtnCreateMigrationPlan.Content = LanguageService.T("Migration_CreatePlan");
            ChkCompareDestination.Content = LanguageService.T("Migration_CompareDestination");
            ChkVerifyLocalWindows.Content = LanguageService.T("Migration_VerifyLocalWindows");
            BtnInstallMigrationSelected.Content = LanguageService.T("Mig_InstallSelected");
            BtnStopMigrationInstall.Content = LanguageService.T("Mig_StopAfterCurrent");
            TxtMigrationInstallHelp.Text = LanguageService.T("Mig_InstallHelp");
        }

        private static string? SelectMigrationInput(string title)
        {
            var picker = new Microsoft.Win32.OpenFileDialog
            {
                Title = title, Filter = "JSON (*.json)|*.json", CheckFileExists = true, Multiselect = false
            };
            return picker.ShowDialog() == true ? picker.FileName : null;
        }

        private static string? SelectMigrationOutput(string name)
        {
            var picker = new Microsoft.Win32.SaveFileDialog
            {
                Filter = "JSON (*.json)|*.json", FileName = name, DefaultExt = ".json",
                AddExtension = true, OverwritePrompt = true
            };
            return picker.ShowDialog() == true ? picker.FileName : null;
        }

        private static Task WriteMigrationDocumentAsync<T>(string path, T document) =>
            GearWinCore.RunAsync(CoreWork.Backup, () => Task.Run(() =>
                AppSettingsService.WriteIfChanged(Path.GetFullPath(path), MigrationDocuments.SerializeFile(document), null)));

        private async void ExportTargetProfile_Click(object sender, RoutedEventArgs e)
        {
            if (!BtnExportTargetProfile.IsEnabled) return;
            var path = SelectMigrationOutput("gearwin-target-profile.json");
            if (path == null) return;
            BtnExportTargetProfile.IsEnabled = BtnCreateMigrationPlan.IsEnabled = false;
            BarMigrationActivity.IsIndeterminate = true;
            BarMigrationActivity.Visibility = Visibility.Visible;
            int generation = _viewGeneration;
            using var activity = StatusService.BeginKeyScope("Mig_ReadingProfile");
            try
            {
                TxtMigrationPlanStatus.Text = LanguageService.T("Mig_ReadingProfile");
                var profile = await GearWinCore.RunAsync(CoreWork.TransferScan, () => Task.Run(PackageDiscovery.InspectHost));
                await WriteMigrationDocumentAsync(path, new ProfileDocument(PackagePlanner.SchemaVersion, profile));
                activity.EndFormat("Mig_ProfileExported", path);
                if (IsLoaded && generation == _viewGeneration) TxtMigrationPlanStatus.Text = string.Format(LanguageService.T("Mig_ProfileExported"), path);
            }
            catch (Exception ex)
            {
                activity.EndParts(UserError.StatusParts(ex));
                if (IsLoaded && generation == _viewGeneration) TxtMigrationPlanStatus.Text = UserError.Text(ex);
            }
            finally { BtnExportTargetProfile.IsEnabled = BtnCreateMigrationPlan.IsEnabled = true; BarMigrationActivity.IsIndeterminate = false; BarMigrationActivity.Visibility = Visibility.Collapsed; }
        }

        private async void CreateMigrationPlan_Click(object sender, RoutedEventArgs e)
        {
            if (!BtnCreateMigrationPlan.IsEnabled) return;
            var manifest = SelectMigrationInput(LanguageService.T("Mig_SelectManifest"));
            if (manifest == null) return;
            var inventory = SelectMigrationInput(LanguageService.T("Mig_SelectSource"));
            if (inventory == null) return;
            bool verifyLocal = ChkVerifyLocalWindows.IsChecked == true;
            // Live verification must use this PC, not an imported remote profile.
            string? target = verifyLocal ? null : SelectMigrationInput(LanguageService.T("Mig_SelectTargetProfile"));
            if (!verifyLocal && target == null) return;
            string? destinationInventory = null;
            if (ChkCompareDestination.IsChecked == true)
            {
                destinationInventory = SelectMigrationInput(LanguageService.T("Mig_SelectTargetInventory"));
                if (destinationInventory == null) return;
            }
            var output = SelectMigrationOutput("gearwin-application-plan.json");
            if (output == null) return;

            BtnExportTargetProfile.IsEnabled = BtnCreateMigrationPlan.IsEnabled = false;
            BarMigrationActivity.IsIndeterminate = true;
            BarMigrationActivity.Visibility = Visibility.Visible;
            RenderMigrationEvidence(Array.Empty<ApplicationPlan>());
            ListMigrationPreview.ItemsSource = null;
            ListMigrationPreview.Visibility = Visibility.Collapsed;
            _migrationInstallGeneration = -1;
            ListMigrationInstall.ItemsSource = null;
            ListMigrationInstall.Visibility = Visibility.Collapsed;
            ListMigrationInstallResults.ItemsSource = null;
            BtnInstallMigrationSelected.IsEnabled = false;
            int planGeneration = _viewGeneration;
            using var activity = StatusService.BeginKeyScope("Mig_CreatingPreview");
            try
            {
                var fullOutput = Path.GetFullPath(output);
                if (new[] { manifest, inventory, target, destinationInventory }.Any(input =>
                    input != null && string.Equals(Path.GetFullPath(input), fullOutput, StringComparison.OrdinalIgnoreCase)))
                    throw new IOException(LanguageService.T("Mig_PlanOverwritesInput"));

                TxtMigrationPlanStatus.Text = LanguageService.T("Mig_CreatingPreview");
                var report = await GearWinCore.RunAsync(CoreWork.TransferScan, () => Task.Run(() =>
                    MigrationDocuments.CreatePlan(target == null ? PackageDiscovery.InspectHost() : MigrationDocuments.ReadTarget(target),
                        MigrationDocuments.Read<PackageManifest>(manifest),
                        MigrationDocuments.Read<ApplicationInventory>(inventory),
                        destinationInventory == null ? null : MigrationDocuments.Read<ApplicationInventory>(destinationInventory))));
                if (verifyLocal && report.Applications.Any(a => a.Status == PlanStatus.CommandPreview && a.Candidate?.Manager == PackageManager.Winget))
                {
                    using var verify = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(75));
                    IReadOnlyList<InstalledWindowsPackage>? installed = null;
                    try { installed = await WingetService.ReadMigrationInstalledAsync(verify.Token); }
                    catch (OperationCanceledException) when (verify.IsCancellationRequested) { }
                    report = report with { Applications = PackageVerifier.VerifyWindowsInstalled(report.Applications, installed) };
                }
                await WriteMigrationDocumentAsync(fullOutput, report);
                var previews = report.Applications.Count(a => a.Status == PlanStatus.CommandPreview);
                var manual = report.Applications.Count(a => a.Status == PlanStatus.Manual);
                var unresolved = report.Applications.Count(a => a.Status == PlanStatus.Unresolved);
                var warnings = (report.InventoryWarnings?.Count ?? 0) + (report.DestinationInventoryWarnings?.Count ?? 0);
                activity.EndFormat("Mig_PlanSummary", previews.ToString(), manual.ToString(), unresolved.ToString(), warnings.ToString(), fullOutput);
                if (!IsLoaded || planGeneration != _viewGeneration) return;
                TxtMigrationPlanStatus.Text = string.Format(LanguageService.T("Mig_PlanSummary"), previews, manual, unresolved, warnings, fullOutput);
                RenderMigrationEvidence(report.Applications);
                // Keep the visual tree bounded; the saved JSON contains every entry.
                const int limit = 200;
                var lines = report.Applications.Take(limit).Select(a =>
                {
                    var status = a.Status switch
                    {
                        PlanStatus.CommandPreview => LanguageService.T("Mig_StatusPreview"),
                        PlanStatus.Manual => LanguageService.T("Mig_StatusManual"),
                        _ => LanguageService.T("Mig_StatusUnresolved")
                    };
                    var match = a.DestinationMatch?.Status switch
                    {
                        DestinationMatchStatus.ExplicitIdentityFound => LanguageService.T("Mig_IdentityFound"),
                        DestinationMatchStatus.MultipleMatches => LanguageService.T("Mig_MultipleEntries"),
                        DestinationMatchStatus.NotConfirmed => LanguageService.T("Mig_NotConfirmed"),
                        _ => ""
                    };
                    var verification = a.Verification?.Status switch
                    {
                        VerificationStatus.InstalledOnDestination => " · " + LanguageService.T("Migration_InstalledLocal"),
                        VerificationStatus.NotConfirmed => " · " + LanguageService.T("Migration_LocalUnconfirmed"),
                        VerificationStatus.Unsupported => " · " + LanguageService.T("Migration_LocalUnsupported"),
                        _ => ""
                    };
                    var preflight = MigrationPreflightPresentation.Format(a.Preflight, LanguageService.T);
                    return $"{status}: {a.Name} — {a.Candidate?.PackageId ?? "—"}{match}{verification}" +
                        (preflight.Length == 0 ? "" : Environment.NewLine + preflight);
                }).ToList();
                if (report.Applications.Count > limit)
                    lines.Add(LanguageService.T("Mig_RemainingInJson"));
                if (warnings > 0)
                    lines.Add(LanguageService.T("Mig_ReadWarnings"));
                ListMigrationPreview.ItemsSource = lines;
                ListMigrationPreview.Visibility = lines.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
                if (verifyLocal && IsLoaded && planGeneration == _viewGeneration &&
                    report.Target.OperatingSystem == "windows")
                {
                    var choices = report.Applications.Where(WingetService.IsMigrationInstallCandidate)
                        .Where(a => a.Verification?.Status != VerificationStatus.InstalledOnDestination)
                        .DistinctBy(a => a.Candidate!.PackageId, StringComparer.OrdinalIgnoreCase)
                        .Take(200).Select(a => new MigrationInstallChoice(a)).ToArray();
                    _migrationInstallGeneration = planGeneration;
                    ListMigrationInstall.ItemsSource = choices;
                    ListMigrationInstall.Visibility = choices.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
                    BtnInstallMigrationSelected.IsEnabled = choices.Length > 0;
                    if (choices.Length == 200)
                        TxtMigrationPlanStatus.Text += LanguageService.T("Mig_CandidateLimit");
                }
            }
            catch (Exception ex)
            {
                activity.EndParts(UserError.StatusParts(ex));
                if (IsLoaded && planGeneration == _viewGeneration) TxtMigrationPlanStatus.Text = UserError.Text(ex);
            }
            finally { BtnExportTargetProfile.IsEnabled = BtnCreateMigrationPlan.IsEnabled = true; BarMigrationActivity.IsIndeterminate = false; BarMigrationActivity.Visibility = Visibility.Collapsed; }
        }

        private void RenderMigrationEvidence(IReadOnlyList<ApplicationPlan> plan)
        {
            var groups = MigrationPreflightPresentation.Summarize(plan, LanguageService.T);
            MigrationEvidenceGroups.ItemsSource = groups;
            MigrationEvidencePanel.Visibility = groups.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void StopMigrationInstall_Click(object sender, RoutedEventArgs e) => _migrationInstallStop?.Cancel();

        private async void InstallMigrationSelected_Click(object sender, RoutedEventArgs e)
        {
            if (!IsLoaded || _viewLifetime == null || _migrationInstallStop != null ||
                _migrationInstallGeneration != _viewGeneration || !BtnInstallMigrationSelected.IsEnabled) return;
            var selected = ListMigrationInstall.SelectedItems.OfType<MigrationInstallChoice>().ToArray();
            if (selected.Length == 0 || selected.Length > 20)
            {
                TxtMigrationPlanStatus.Text = LanguageService.T("Mig_SelectPackages");
                return;
            }
            var detail = string.Join("\n", selected.Select(row => row.Label));
            if (ThemedMessageBox.Show(LanguageService.T("Mig_InstallConfirm") + "\n\n" + detail,
                    "GearWin — Migration", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            int generation = _viewGeneration;
            using var stop = System.Threading.CancellationTokenSource.CreateLinkedTokenSource(_viewLifetime.Token);
            _migrationInstallStop = stop;
            BarMigrationActivity.IsIndeterminate = false;
            BarMigrationActivity.Maximum = selected.Length;
            BarMigrationActivity.Value = 0;
            BarMigrationActivity.Visibility = Visibility.Visible;
            BtnExportTargetProfile.IsEnabled = BtnCreateMigrationPlan.IsEnabled = BtnInstallMigrationSelected.IsEnabled = false;
            ListMigrationInstall.IsEnabled = false;
            BtnStopMigrationInstall.IsEnabled = true;
            var results = new System.Collections.ObjectModel.ObservableCollection<string>();
            ListMigrationInstallResults.ItemsSource = results;
            ListMigrationInstallResults.Visibility = Visibility.Visible;
            int next = 0, confirmed = 0;
            string lastKey = "Mig_ResultNotStarted";
            using var activity = StatusService.BeginKeyScope("Mig_InstallSelected");
            try
            {
                var guard = await RestoreGuardService.EnsureRecentAsync();
                if (stop.IsCancellationRequested || generation != _viewGeneration) { lastKey = "Err_Cancelled"; return; }
                if (guard == RestoreGuardResult.Failed &&
                    ThemedMessageBox.Show(LanguageService.T("Mig_NoRestorePoint"),
                        "GearWin — Migration", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
                for (; next < selected.Length;)
                {
                    if (stop.IsCancellationRequested || generation != _viewGeneration) { lastKey = "Err_Cancelled"; break; }
                    var item = selected[next];
                    TxtMigrationPlanStatus.Text = $"{next + 1}/{selected.Length}: {item.Label}";
                    activity.UpdateParts(StatusService.Part.Key("Mig_InstallSelected"), StatusService.Part.Literal($" {next + 1}/{selected.Length}: {item.Label}"));
                    var result = await WingetService.InstallMigrationPackageAsync(item.Plan, stop.Token);
                    lastKey = result.Outcome switch
                    {
                        WingetService.MigrationInstallOutcome.Installed => "Mig_ResultInstalled",
                        WingetService.MigrationInstallOutcome.AlreadyInstalled => "Mig_ResultAlready",
                        WingetService.MigrationInstallOutcome.RestartRequired => "Mig_ResultRestart",
                        WingetService.MigrationInstallOutcome.Rejected => "Mig_ResultRejected",
                        WingetService.MigrationInstallOutcome.NotStarted => "Mig_ResultNotStarted",
                        _ => "Mig_ResultUnconfirmed"
                    };
                    if (result.Outcome is WingetService.MigrationInstallOutcome.Installed or WingetService.MigrationInstallOutcome.AlreadyInstalled) confirmed++;
                    if (IsLoaded && generation == _viewGeneration)
                        results.Add($"{item.Label}: {LanguageService.T(lastKey)}" + (result.ExitCode.HasValue ? $" (0x{unchecked((uint)result.ExitCode.Value):X8})" : ""));
                    next++;
                    BarMigrationActivity.Value = next;
                    // Uncertain mutation and restart stop the batch. No blind retries.
                    if (result.Outcome is not (WingetService.MigrationInstallOutcome.Installed or WingetService.MigrationInstallOutcome.AlreadyInstalled)) break;
                }
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { lastKey = "Err_Cancelled"; }
            catch (Exception ex)
            {
                lastKey = "Mig_ResultUnconfirmed";
                activity.EndParts(UserError.StatusParts(ex));
                if (IsLoaded && generation == _viewGeneration) results.Add(UserError.Text(ex));
            }
            finally
            {
                var resultParts = new[] { StatusService.Part.Key("Mig_BatchEnded"), StatusService.Part.Literal($" {confirmed}/{selected.Length} · "),
                    StatusService.Part.Key(confirmed == selected.Length ? "Adv_Completed" : lastKey) };
                activity.EndParts(resultParts);
                if (IsLoaded && generation == _viewGeneration)
                    for (; next < selected.Length; next++)
                        results.Add($"{selected[next].Label}: " + LanguageService.T("Mig_ResultNotAttempted"));
                BarMigrationActivity.Visibility = Visibility.Collapsed;
                _migrationInstallStop = null;
                _migrationInstallGeneration = -1;
                ListMigrationInstall.ItemsSource = null;
                ListMigrationInstall.IsEnabled = true;
                ListMigrationInstall.Visibility = Visibility.Collapsed;
                BtnStopMigrationInstall.IsEnabled = BtnInstallMigrationSelected.IsEnabled = false;
                BtnExportTargetProfile.IsEnabled = BtnCreateMigrationPlan.IsEnabled = true;
                if (IsLoaded && generation == _viewGeneration) TxtMigrationPlanStatus.Text = StatusService.RenderParts(resultParts);
            }
        }
    }
}
