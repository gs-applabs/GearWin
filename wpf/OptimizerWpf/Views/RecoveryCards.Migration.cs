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
            BtnInstallMigrationSelected.Content = Translation("Εγκατάσταση επιλεγμένων (WinGet)", "Install selected (WinGet)");
            BtnStopMigrationInstall.Content = Translation("Διακοπή μετά την τρέχουσα εγκατάσταση", "Stop after current installation");
            TxtMigrationInstallHelp.Text = Translation("Επιλέξτε έως 20 ακριβή IDs από το τοπικό σχέδιο. Store και Linux παραμένουν χειροκίνητα. Δεν γίνεται αποδοχή νέων όρων αυτόματα.",
                "Select up to 20 exact IDs from the local plan. Store and Linux remain manual. New agreements are not accepted automatically.");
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
            try
            {
                TxtMigrationPlanStatus.Text = Translation("Ανάγνωση προφίλ…", "Reading computer profile…");
                var profile = await GearWinCore.RunAsync(CoreWork.TransferScan, () => Task.Run(PackageDiscovery.InspectHost));
                await WriteMigrationDocumentAsync(path, new ProfileDocument(PackagePlanner.SchemaVersion, profile));
                TxtMigrationPlanStatus.Text = Translation("Εξαγωγή προφίλ: ", "Profile exported: ") + path;
            }
            catch (Exception ex) { TxtMigrationPlanStatus.Text = ex.Message; }
            finally { BtnExportTargetProfile.IsEnabled = BtnCreateMigrationPlan.IsEnabled = true; }
        }

        private async void CreateMigrationPlan_Click(object sender, RoutedEventArgs e)
        {
            if (!BtnCreateMigrationPlan.IsEnabled) return;
            var manifest = SelectMigrationInput(Translation("Επιλέξτε κατάλογο αντιστοιχίσεων", "Select mapping manifest"));
            if (manifest == null) return;
            var inventory = SelectMigrationInput(Translation("Επιλέξτε απογραφή πηγής", "Select source inventory"));
            if (inventory == null) return;
            bool verifyLocal = ChkVerifyLocalWindows.IsChecked == true;
            // Live verification must use this PC, not an imported remote profile.
            string? target = verifyLocal ? null : SelectMigrationInput(Translation("Επιλέξτε προφίλ προορισμού", "Select destination profile"));
            if (!verifyLocal && target == null) return;
            string? destinationInventory = null;
            if (ChkCompareDestination.IsChecked == true)
            {
                destinationInventory = SelectMigrationInput(Translation("Επιλέξτε απογραφή προορισμού", "Select destination inventory"));
                if (destinationInventory == null) return;
            }
            var output = SelectMigrationOutput("gearwin-application-plan.json");
            if (output == null) return;

            BtnExportTargetProfile.IsEnabled = BtnCreateMigrationPlan.IsEnabled = false;
            ListMigrationPreview.ItemsSource = null;
            ListMigrationPreview.Visibility = Visibility.Collapsed;
            _migrationInstallGeneration = -1;
            ListMigrationInstall.ItemsSource = null;
            ListMigrationInstall.Visibility = Visibility.Collapsed;
            ListMigrationInstallResults.ItemsSource = null;
            BtnInstallMigrationSelected.IsEnabled = false;
            int planGeneration = _viewGeneration;
            try
            {
                var fullOutput = Path.GetFullPath(output);
                if (new[] { manifest, inventory, target, destinationInventory }.Any(input =>
                    input != null && string.Equals(Path.GetFullPath(input), fullOutput, StringComparison.OrdinalIgnoreCase)))
                    throw new IOException(Translation("Το σχέδιο δεν μπορεί να αντικαταστήσει αρχείο εισόδου.",
                        "The plan cannot replace an input document."));

                TxtMigrationPlanStatus.Text = Translation("Δημιουργία προεπισκόπησης…", "Creating preview…");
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
                TxtMigrationPlanStatus.Text = Translation(
                    $"Προεπισκοπήσεις: {previews}, χειροκίνητα: {manual}, χωρίς αντιστοίχιση: {unresolved}, προειδοποιήσεις απογραφής: {warnings}. ",
                    $"Previews: {previews}, manual: {manual}, unresolved: {unresolved}, inventory warnings: {warnings}. ") + fullOutput;
                // Keep the visual tree bounded; the saved JSON contains every entry.
                const int limit = 200;
                var lines = report.Applications.Take(limit).Select(a =>
                {
                    var status = a.Status switch
                    {
                        PlanStatus.CommandPreview => Translation("Προεπισκόπηση", "Preview"),
                        PlanStatus.Manual => Translation("Χειροκίνητα", "Manual"),
                        _ => Translation("Χωρίς αντιστοίχιση", "Unresolved")
                    };
                    var match = a.DestinationMatch?.Status switch
                    {
                        DestinationMatchStatus.ExplicitIdentityFound => Translation(" · Ταυτότητα στην απογραφή", " · Identity in inventory"),
                        DestinationMatchStatus.MultipleMatches => Translation(" · Πολλαπλές εγγραφές", " · Multiple entries"),
                        DestinationMatchStatus.NotConfirmed => Translation(" · Μη επιβεβαιωμένο", " · Not confirmed"),
                        _ => ""
                    };
                    var verification = a.Verification?.Status switch
                    {
                        VerificationStatus.InstalledOnDestination => " · " + LanguageService.T("Migration_InstalledLocal"),
                        VerificationStatus.NotConfirmed => " · " + LanguageService.T("Migration_LocalUnconfirmed"),
                        VerificationStatus.Unsupported => " · " + LanguageService.T("Migration_LocalUnsupported"),
                        _ => ""
                    };
                    return $"{status}: {a.Name} — {a.Candidate?.PackageId ?? "—"}{match}{verification}";
                }).ToList();
                if (report.Applications.Count > limit)
                    lines.Add(Translation("Οι υπόλοιπες εγγραφές βρίσκονται στο πλήρες JSON.", "Remaining entries are in the full JSON."));
                if (warnings > 0)
                    lines.Add(Translation("Διαβάστε τις προειδοποιήσεις στο πλήρες JSON.", "Read inventory warnings in the full JSON."));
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
                        TxtMigrationPlanStatus.Text += Translation(" · Εμφανίζονται έως 200 υποψήφια πακέτα.", " · Up to 200 candidate packages displayed.");
                }
            }
            catch (Exception ex) { TxtMigrationPlanStatus.Text = ex.Message; }
            finally { BtnExportTargetProfile.IsEnabled = BtnCreateMigrationPlan.IsEnabled = true; }
        }

        private void StopMigrationInstall_Click(object sender, RoutedEventArgs e) => _migrationInstallStop?.Cancel();

        private async void InstallMigrationSelected_Click(object sender, RoutedEventArgs e)
        {
            if (!IsLoaded || _viewLifetime == null || _migrationInstallStop != null ||
                _migrationInstallGeneration != _viewGeneration || !BtnInstallMigrationSelected.IsEnabled) return;
            var selected = ListMigrationInstall.SelectedItems.OfType<MigrationInstallChoice>().ToArray();
            if (selected.Length == 0 || selected.Length > 20)
            {
                TxtMigrationPlanStatus.Text = Translation("Επιλέξτε 1–20 πακέτα.", "Select 1–20 packages.");
                return;
            }
            var detail = string.Join("\n", selected.Select(row => row.Label));
            if (ThemedMessageBox.Show(Translation("Να εγκατασταθούν οι παρακάτω εφαρμογές από WinGet στον παρόντα υπολογιστή; Ελέγξτε τα IDs. Δεν επανεγκαθίστανται ήδη εγκατεστημένες εφαρμογές.\n\n",
                    "Install these applications from WinGet on this PC? Review the exact IDs. Already installed applications will not be upgraded.\n\n") + detail,
                    "GearWin — Migration", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            int generation = _viewGeneration;
            using var stop = System.Threading.CancellationTokenSource.CreateLinkedTokenSource(_viewLifetime.Token);
            _migrationInstallStop = stop;
            BtnExportTargetProfile.IsEnabled = BtnCreateMigrationPlan.IsEnabled = BtnInstallMigrationSelected.IsEnabled = false;
            ListMigrationInstall.IsEnabled = false;
            BtnStopMigrationInstall.IsEnabled = true;
            var results = new System.Collections.ObjectModel.ObservableCollection<string>();
            ListMigrationInstallResults.ItemsSource = results;
            ListMigrationInstallResults.Visibility = Visibility.Visible;
            int next = 0;
            try
            {
                if (await RestoreGuardService.EnsureRecentAsync() == RestoreGuardResult.Failed &&
                    ThemedMessageBox.Show(Translation("Δεν επιβεβαιώθηκε σημείο επαναφοράς. Συνέχεια;", "A restore point was not confirmed. Continue?"),
                        "GearWin — Migration", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
                for (; next < selected.Length;)
                {
                    if (stop.IsCancellationRequested || generation != _viewGeneration) break;
                    var item = selected[next];
                    TxtMigrationPlanStatus.Text = $"{next + 1}/{selected.Length}: {item.Label}";
                    var result = await WingetService.InstallMigrationPackageAsync(item.Plan, stop.Token);
                    var label = result.Outcome switch
                    {
                        WingetService.MigrationInstallOutcome.Installed => Translation("Επιβεβαιωμένη εγκατάσταση", "Installation confirmed"),
                        WingetService.MigrationInstallOutcome.AlreadyInstalled => Translation("Ήδη εγκατεστημένο", "Already installed"),
                        WingetService.MigrationInstallOutcome.RestartRequired => Translation("Απαιτείται επανεκκίνηση", "Restart required"),
                        WingetService.MigrationInstallOutcome.Rejected => Translation("Απορρίφθηκε", "Rejected"),
                        WingetService.MigrationInstallOutcome.NotStarted => Translation("Δεν ξεκίνησε", "Not started"),
                        _ => Translation("Μη επιβεβαιωμένο — απαιτείται έλεγχος", "Not confirmed — review required")
                    };
                    results.Add($"{item.Label}: {label}" + (result.ExitCode.HasValue ? $" (0x{unchecked((uint)result.ExitCode.Value):X8})" : ""));
                    next++;
                    // Uncertain mutation and restart stop the batch. No blind retries.
                    if (result.Outcome is not (WingetService.MigrationInstallOutcome.Installed or WingetService.MigrationInstallOutcome.AlreadyInstalled)) break;
                }
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
            catch (Exception ex) { results.Add(ex.Message); }
            finally
            {
                for (; next < selected.Length; next++)
                    results.Add($"{selected[next].Label}: " + Translation("Δεν εκτελέστηκε / μη επιβεβαιωμένο", "Not attempted / unconfirmed"));
                _migrationInstallStop = null;
                _migrationInstallGeneration = -1;
                ListMigrationInstall.ItemsSource = null;
                ListMigrationInstall.IsEnabled = true;
                ListMigrationInstall.Visibility = Visibility.Collapsed;
                BtnStopMigrationInstall.IsEnabled = BtnInstallMigrationSelected.IsEnabled = false;
                BtnExportTargetProfile.IsEnabled = BtnCreateMigrationPlan.IsEnabled = true;
                TxtMigrationPlanStatus.Text = Translation("Η παρτίδα ολοκληρώθηκε ή διακόπηκε. Για νέα προσπάθεια δημιουργήστε νέο τοπικό σχέδιο.",
                    "Batch ended or stopped. Create a fresh local plan before another attempt.");
            }
        }
    }
}
