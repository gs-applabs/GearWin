using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using OptimizerWpf.Services;

namespace OptimizerWpf.Views
{
    public partial class RecoveryCards : UserControl
    {
        private void NestedScroll_PreviewMouseWheel(object sender, System.Windows.Input.MouseWheelEventArgs e) => NestedScrollHelper.Forward(sender, e);
        private readonly ObservableCollection<RestorePointInfo> _restorePoints = new();
        private int _viewGeneration;
        private System.Threading.CancellationTokenSource? _viewLifetime;
        private bool _driveRead, _driveReadPending, _restoreRead, _restoreReadPending, _restoreMutation;


        private async System.Threading.Tasks.Task LoadBackupTargetDrivesAsync()
        {
            if (!IsLoaded || _viewLifetime == null) return;
            if (_driveRead) { _driveReadPending = true; return; }
            _driveRead = true;
            int generation = _viewGeneration;
            var ct = _viewLifetime.Token;
            var previous = ListBackupTargetDrives.SelectedItem as string;
            ListBackupTargetDrives.IsEnabled = false;
            try
            {
                var systemDrive = Path.GetPathRoot(System.Environment.SystemDirectory)?.TrimEnd('\\') ?? "C:";
                var names = await GearWinCore.RunAsync(CoreWork.HardwareScan, () => System.Threading.Tasks.Task.Run(() =>
                {
                    var found = new System.Collections.Generic.List<string>();
                    foreach (var drive in DriveInfo.GetDrives())
                    {
                        ct.ThrowIfCancellationRequested();
                        try
                        {
                            var name = drive.Name.TrimEnd('\\');
                            if (drive.IsReady && (drive.DriveType is DriveType.Fixed or DriveType.Removable) &&
                                !string.Equals(name, systemDrive, System.StringComparison.OrdinalIgnoreCase))
                                found.Add(name);
                        }
                        catch (IOException) { }
                        catch (System.UnauthorizedAccessException) { }
                    }
                    return found;
                }, ct), ct: ct);
                if (ct.IsCancellationRequested || !IsLoaded || generation != _viewGeneration) return;
                ListBackupTargetDrives.Items.Clear();
                foreach (var name in names) ListBackupTargetDrives.Items.Add(name);
                // Never silently switch the user's target after a refresh.
                if (previous != null && names.Contains(previous)) ListBackupTargetDrives.SelectedItem = previous;
            }
            catch (System.Exception ex)
            {
                if (IsLoaded && generation == _viewGeneration)
                {
                    ListBackupTargetDrives.Items.Clear();
                    TxtBackupStatus.Text = LanguageService.T("Backup_Failed") + " " + UserError.Text(ex);
                }
            }
            finally
            {
                _driveRead = false;
                ListBackupTargetDrives.IsEnabled = true;
                if (_driveReadPending)
                {
                    _driveReadPending = false;
                    if (IsLoaded) _ = LoadBackupTargetDrivesAsync();
                }
            }
        }

        private async void BtnRefreshBackupTargets_Click(object sender, RoutedEventArgs e)
        {
            if (!BackupControls.IsEnabled) return;
            await LoadBackupTargetDrivesAsync();
        }

        private async void BtnStartBackup_Click(object sender, RoutedEventArgs e)
        {
            if (!BackupControls.IsEnabled || _driveRead || ListBackupTargetDrives.SelectedItem is not string targetDrive) return;
            BackupControls.IsEnabled = false;
            BarImageBackupProgress.IsIndeterminate = true;
            BarImageBackupProgress.Visibility = Visibility.Visible;
            int generation = _viewGeneration;
            try
            {
                var target = await BackupService.PrepareTargetAsync(targetDrive);
                if (!IsLoaded || generation != _viewGeneration) return;
                var warning = LanguageService.T("Backup_VolumeWarning");
                if (ThemedMessageBox.Show(
                        $"{warning}\n\n{target.Drive} — {target.Label}\nDisk {target.DiskNumber}\n{target.VolumeGuid}",
                        LanguageService.T("Backup_StartButton"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                    return;
                if (!IsLoaded || generation != _viewGeneration) return;
                ListBackupVersions.ItemsSource = null;
                TxtBackupStatus.Text = LanguageService.T("Backup_Running");
                using var scope = StatusService.BeginKeyScope("Backup_Running");
                BackupService.BackupOutcome result;
                try { result = await BackupService.StartSystemImageBackupWithEvidenceAsync(target); }
                catch (System.Exception ex) { scope.EndParts(UserError.StatusParts(ex)); throw; }
                var output = result.Output;
                scope.EndKey(result.StatusKey);
                if (!IsLoaded || generation != _viewGeneration) return;
                TxtBackupStatus.Text = LanguageService.T(result.StatusKey);
                // Even success must show the catalog and its verification limitations.
                if (!string.IsNullOrWhiteSpace(output)) ListBackupVersions.ItemsSource = new[] { output };
            }
            catch (System.Exception ex)
            {
                if (IsLoaded && generation == _viewGeneration)
                {
                    TxtBackupStatus.Text = LanguageService.T("Backup_Failed");
                    ListBackupVersions.ItemsSource = new[] { UserError.Text(ex) };
                }
            }
            finally { BackupControls.IsEnabled = true;
                BarImageBackupProgress.IsIndeterminate = false;
                BarImageBackupProgress.Visibility = Visibility.Collapsed; }
        }

        private async void BtnViewBackupVersions_Click(object sender, RoutedEventArgs e)
        {
            if (!BackupControls.IsEnabled || _driveRead || ListBackupTargetDrives.SelectedItem is not string targetDrive) return;
            BackupControls.IsEnabled = false;
            BarImageBackupProgress.IsIndeterminate = true;
            BarImageBackupProgress.Visibility = Visibility.Visible;
            TxtBackupStatus.Text = "";
            int generation = _viewGeneration;
            using var activity = StatusService.BeginKeyScope("Backup_ViewVersionsButton");
            try
            {
                var (success, output) = await BackupService.GetBackupVersionsAsync(targetDrive);
                activity.EndKey(!success ? "Backup_Failed" : string.IsNullOrWhiteSpace(output) ? "Backup_NoVersionsFound" : "Recovery_BackupCatalogRead");
                if (!IsLoaded || generation != _viewGeneration) return;
                if (!success) TxtBackupStatus.Text = LanguageService.T("Backup_Failed");
                ListBackupVersions.ItemsSource = new[] { string.IsNullOrWhiteSpace(output)
                    ? LanguageService.T(success ? "Backup_NoVersionsFound" : "Backup_Failed") : output };
            }
            catch (System.Exception ex)
            {
                activity.EndParts(UserError.StatusParts(ex));
                if (IsLoaded && generation == _viewGeneration)
                {
                    TxtBackupStatus.Text = LanguageService.T("Backup_Failed");
                    ListBackupVersions.ItemsSource = new[] { UserError.Text(ex) };
                }
            }
            finally
            {
                BackupControls.IsEnabled = true;
                BarImageBackupProgress.IsIndeterminate = false;
                BarImageBackupProgress.Visibility = Visibility.Collapsed;
            }
        }

        private void BtnWindowsRecoveryGuide_Click(object sender, RoutedEventArgs e) =>
            OpenBackupGuide("https://learn.microsoft.com/windows-server/administration/windows-commands/wbadmin-start-sysrecovery");

        private void BtnDiskCloneGuide_Click(object sender, RoutedEventArgs e) =>
            OpenBackupGuide("https://clonezilla.org/show-live-doc-content.php?topic=clonezilla-live/doc/03_Disk_to_disk_clone");


        // Export a self-contained recovery kit. The destructive action never runs inside Windows.
        private async void BtnExportOfflineClone_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button button || !button.IsEnabled) return;
            string warning = LanguageService.T("Clone_OfflineWarning");
            if (ThemedMessageBox.Show(warning, "GearWin — Offline clone",
                    MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            var folder = Path.Combine(System.AppContext.BaseDirectory, "Recovery");
            var picker = new Microsoft.Win32.SaveFileDialog
            {
                FileName = "GearWin-Offline-Clone-Kit.zip",
                Filter = "ZIP (*.zip)|*.zip",
                DefaultExt = ".zip", AddExtension = true, OverwritePrompt = true
            };
            if (picker.ShowDialog() != true || !IsLoaded || _viewLifetime == null) return;
            int generation = _viewGeneration;
            var ct = _viewLifetime.Token;
            using var busy = StatusService.BeginKeyScope("Recovery_ExportingKit");
            try
            {
                button.IsEnabled = false;
                string destination = picker.FileName;
                await GearWinCore.RunAsync(CoreWork.Backup, () => System.Threading.Tasks.Task.Run(() =>
                    RecoveryKitExporter.Export(folder, destination, ct), ct), ct: ct);
                busy.EndFormat("Recovery_KitExported", destination);
                if (IsLoaded && generation == _viewGeneration)
                    TxtBackupStatus.Text = string.Format(LanguageService.T("Recovery_KitExported"), destination);
            }
            catch (System.OperationCanceledException) when (ct.IsCancellationRequested)
            {
                busy.EndKey("Err_Cancelled");
            }
            catch (System.Exception ex)
            {
                busy.EndParts(UserError.StatusParts(ex));
                if (IsLoaded && generation == _viewGeneration)
                    ThemedMessageBox.Show(UserError.Text(ex), "GearWin", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally { button.IsEnabled = true; }
        }

        private async void BtnInspectOfflineKit_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button button || !button.IsEnabled) return;
            var picker = new Microsoft.Win32.OpenFileDialog { Filter = "ZIP (*.zip)|*.zip", CheckFileExists = true };
            if (picker.ShowDialog() != true || !IsLoaded || _viewLifetime == null) return;
            var ct = _viewLifetime.Token;
            var generation = _viewGeneration;
            using var busy = StatusService.BeginKeyScope("Recovery_InspectKit");
            button.IsEnabled = false;
            try
            {
                var result = await System.Threading.Tasks.Task.Run(() =>
                    RecoveryKitExporter.Inspect(Path.Combine(System.AppContext.BaseDirectory, "Recovery"), picker.FileName, ct), ct);
                string key = result.AllMatchInstalled ? "Recovery_KitMatchesInstalled" : "Recovery_KitDiffersInstalled";
                busy.EndKey(key);
                if (IsLoaded && generation == _viewGeneration)
                    TxtBackupStatus.Text = LanguageService.T(key) + "\n" +
                        string.Join("\n", result.Entries.Select(row => row.Name + " · " + row.Bytes + " B · SHA256 " + row.Sha256 +
                            " · " + LanguageService.T(row.MatchesInstalled ? "Recovery_KitEntryMatch" : "Recovery_KitEntryDifferent")));
            }
            catch (System.OperationCanceledException) when (ct.IsCancellationRequested) { busy.EndKey("Err_Cancelled"); }
            catch (System.Exception ex)
            {
                busy.EndParts(UserError.StatusParts(ex));
                if (IsLoaded && generation == _viewGeneration)
                    ThemedMessageBox.Show(UserError.Text(ex), "GearWin", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally { button.IsEnabled = true; }
        }

        private async void BtnCheckWindowsRe_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button button) return;
            button.IsEnabled = false;
            TxtBackupStatus.Text = LanguageService.T("Recovery_WinReStatusTip");
            using var activity = StatusService.BeginKeyScope("Recovery_WinReStatus");
            try
            {
                var result = await RecoveryMetadataProbe.WinReAsync();
                activity.EndKey(result.Success ? "Recovery_WinReRead" : "Health_WinREStatusUnknown");
                string output = result.Success ? result.Output : LanguageService.T("Health_WinREStatusUnknown") + " " + result.Output;
                TxtBackupStatus.Text = output;
            }
            catch (System.Exception ex) when (ex is IOException or UnauthorizedAccessException
                                                  or System.ComponentModel.Win32Exception)
            {
                activity.EndParts(UserError.StatusParts(ex));
                TxtBackupStatus.Text = LanguageService.T("Health_WinREStatusUnknown") + " " + UserError.Text(ex);
            }
            finally { button.IsEnabled = true; }
        }

        private void OpenBackupGuide(string address)
        {
            if (!OptimizerWpf.Services.ShellLauncher.Open(address))
                ThemedMessageBox.Show(LanguageService.T("Shell_OpenFailed") + "\n" + address, LanguageService.T("Sys_ErrorTitle"),
                    MessageBoxButton.OK, MessageBoxImage.Error);
        }

        private async System.Threading.Tasks.Task LoadRestorePointsAsync(bool userInitiated = false)
        {
            if (!IsLoaded || _viewLifetime == null) return;
            if (_restoreMutation) { _restoreReadPending = true; return; }
            if (_restoreRead) { _restoreReadPending = true; return; }
            _restoreRead = true;
            BarRestoreProgress.IsIndeterminate = true;
            BarRestoreProgress.Visibility = Visibility.Visible;
            int generation = _viewGeneration;
            var ct = _viewLifetime.Token;
            TxtRestorePointsStatus.Text = LanguageService.T("Sys_LoadingEllipsis");
            _restorePoints.Clear();
            using var activity = userInitiated ? StatusService.BeginKeyScope("Sys_LoadingEllipsis") : null;
            try
            {
                var points = await GearWinCore.RunAsync(CoreWork.Diagnostics, () => SystemService.ListRestorePointsAsync(ct), ct: ct);
                if (ct.IsCancellationRequested) { activity?.EndKey("Err_Cancelled"); return; }
                activity?.EndParts(new[] { StatusService.Part.Literal(points.Count.ToString()), StatusService.Part.Key("Sys_RestorePointsSuffix") });
                if (!IsLoaded || generation != _viewGeneration) return;
                _restorePoints.Clear();
                foreach (var point in points) _restorePoints.Add(point);
                TxtRestorePointsStatus.Text = $"{_restorePoints.Count}{LanguageService.T("Sys_RestorePointsSuffix")}";
            }
            catch (System.Exception ex)
            {
                activity?.EndParts(UserError.StatusParts(ex, "Opt_ScanFailed"));
                if (IsLoaded && generation == _viewGeneration)
                    TxtRestorePointsStatus.Text = LanguageService.T("Opt_ScanFailed") + UserError.Text(ex);
            }
            finally
            {
                _restoreRead = false;
                BarRestoreProgress.IsIndeterminate = false;
                BarRestoreProgress.Visibility = Visibility.Collapsed;
                if (_restoreReadPending)
                {
                    _restoreReadPending = false;
                    if (IsLoaded) _ = LoadRestorePointsAsync();
                }
            }
        }

        private async void BtnRefreshRestorePoints_Click(object sender, RoutedEventArgs e) => await LoadRestorePointsAsync(userInitiated: true);

        private async void BtnCreateRestorePoint_Click(object sender, RoutedEventArgs e)
        {
            if (_restoreMutation || _restoreRead) return;
            _restoreMutation = true;
            BarRestoreProgress.IsIndeterminate = true;
            BarRestoreProgress.Visibility = Visibility.Visible;
            bool ok = false;
            using var busy = StatusService.BeginKeyScope("Sys_CreatingRestorePoint");
            try
            {
                ok = await GearWinCore.RunAsync(CoreWork.Repair, RestoreGuardService.CreateVerifiedPointAsync);
            }
            catch (System.Exception ex) { System.Diagnostics.Trace.TraceWarning("Restore point creation: " + ex.Message); }
            finally
            {
                _restoreMutation = false;
                BarRestoreProgress.IsIndeterminate = false;
                BarRestoreProgress.Visibility = Visibility.Collapsed;
                busy.EndKey(ok ? "Sys_RestorePointCreated" : "Sys_RestorePointFailed");
                TxtRestorePointsStatus.Text = LanguageService.T(ok ? "Sys_RestorePointCreated" : "Sys_RestorePointFailed");
            }
            if (ok || _restoreReadPending)
            {
                _restoreReadPending = false;
                await LoadRestorePointsAsync();
            }
        }

        private void BtnOpenProtectionSettings_Click(object sender, RoutedEventArgs e) =>
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(OptimizerWpf.Services.SystemExecutables.System32("SystemPropertiesProtection.exe")) { UseShellExecute = true });

        // Ρητά ΔΕΝ υλοποιείται delete-by-sequence - βλ. σχόλιο στο SystemService.RestoreToPointAsync.
        private async void BtnRestoreToPoint_Click(object sender, RoutedEventArgs e)
        {
            if (_restoreMutation || _restoreRead || sender is not Button { Tag: RestorePointInfo point }) return;
            if (ThemedMessageBox.Show($"{LanguageService.T("Sys_RestoreConfirmPrefix")}{point.Description}{LanguageService.T("Sys_RestoreConfirmSuffix")}",
                    LanguageService.T("Sys_RestoreWarningTitle"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            _restoreMutation = true;
            BarRestoreProgress.IsIndeterminate = true;
            BarRestoreProgress.Visibility = Visibility.Visible;
            bool ok = false;
            using var busy = StatusService.BeginKeyScope("Sys_RestoringSystem");
            try
            {
                ok = await GearWinCore.RunAsync(CoreWork.Repair, async () =>
                {
                    var current = await SystemService.ListRestorePointsAsync();
                    if (!current.Contains(point)) return false;
                    return await SystemService.RestoreToPointAsync(point.SequenceNumber);
                });
            }
            catch (System.Exception ex) { System.Diagnostics.Trace.TraceWarning("Restore point operation: " + ex.Message); }
            finally
            {
                _restoreMutation = false;
                BarRestoreProgress.IsIndeterminate = false;
                BarRestoreProgress.Visibility = Visibility.Collapsed;
                busy.EndKey(ok ? "Recovery_RestoreRequested" : "Sys_RestoreFailed");
                if (ok && IsLoaded) TxtRestorePointsStatus.Text = LanguageService.T("Recovery_RestoreRequested");
            }
            if (!ok)
            {
                TxtRestorePointsStatus.Text = LanguageService.T("Sys_RestoreFailed");
                if (IsLoaded)
                    ThemedMessageBox.Show(LanguageService.T("Sys_RestoreFailed"), LanguageService.T("Sys_ErrorTitle"), MessageBoxButton.OK, MessageBoxImage.Error);
            }
            if (_restoreReadPending)
            {
                _restoreReadPending = false;
                await LoadRestorePointsAsync();
            }
        }

        private System.Threading.CancellationTokenSource? _transferCheck;
        private bool _transferCopyActive;
        private bool _profileBundleActive;
        private bool _profileVerifyActive, _profileStageActive, _editorImportActive;

        private void OnTransferLanguageChanged()
        {
            if (Dispatcher.CheckAccess()) TranslateTransferUi();
            else if (!Dispatcher.HasShutdownStarted && !Dispatcher.HasShutdownFinished)
                Dispatcher.BeginInvoke(new System.Action(() => { if (IsLoaded) TranslateTransferUi(); }));
        }

        private void TranslateTransferUi()
        {
            BtnOfflineRecoveryKit.Content = TransferLocalization.T(TransferText.OfflineKit);
            BtnOfflineRecoveryKit.ToolTip = LanguageService.T("Clone_KitTooltip");
            TxtTransferTitle.Text = LanguageService.T("Transfer_Title");
            TxtTransferHelp.Text = LanguageService.T("Transfer_Help");
            BtnChooseFrom.Content = LanguageService.T("Transfer_SourceFolder");
            BtnChooseTo.Content = LanguageService.T("Transfer_DestinationFolder");
            bool profileRecovery = _profileVerifyActive || _profileStageActive || _editorImportActive;
            BtnTransferCheck.Content = LanguageService.T(_transferCheck != null && !_transferCopyActive && !_profileBundleActive && !profileRecovery ? "Cancel" : "Transfer_Check");
            BtnTransferCopy.Content = _transferCopyActive ? LanguageService.T("Cancel") : TransferLocalization.T(TransferText.Copy);
            BtnTransferCopy.IsEnabled = (_transferCheck == null || _transferCopyActive) && !_profileBundleActive && !profileRecovery;
            BtnProfileBundle.Content = _profileBundleActive ? LanguageService.T("Cancel") : TransferLocalization.T(TransferText.Bundle);
            BtnProfileBundle.IsEnabled = _transferCheck == null || _profileBundleActive;
            BtnTransferCheck.IsEnabled = !_transferCopyActive && !_profileBundleActive && !profileRecovery;
            BtnVerifyProfile.Content = _profileVerifyActive ? LanguageService.T("Cancel") : TransferLocalization.T(TransferText.Verify);
            BtnStageProfile.Content = _profileStageActive ? LanguageService.T("Cancel") : TransferLocalization.T(TransferText.Stage);
            BtnVerifyProfile.IsEnabled = _transferCheck == null || _profileVerifyActive;
            BtnStageProfile.IsEnabled = _transferCheck == null || _profileStageActive;
            ComboEditorImport.IsEnabled = _transferCheck == null;
            BtnEditorImport.Content = _editorImportActive ? LanguageService.T("Cancel") : TransferLocalization.T(TransferText.EditorImport);
            BtnEditorImport.IsEnabled = _transferCheck == null || _editorImportActive;
            BtnAppsExport.Content = LanguageService.T("Transfer_ExportApps");
            BtnAppsExportPortable.Content = LanguageService.T("Transfer_ExportSelected");
            BtnAppsExportFolder.Content = LanguageService.T("Apps_ExportFolder");
            TranslateMigrationPlanUi();
        }

        private static string? ChooseFolder()
        {
            using var picker = new System.Windows.Forms.FolderBrowserDialog { ShowNewFolderButton = false };
            return picker.ShowDialog() == System.Windows.Forms.DialogResult.OK ? picker.SelectedPath : null;
        }

        private void ChooseTransferFrom_Click(object sender, RoutedEventArgs e)
        {
            if (ChooseFolder() is string path) { TxtTransferFrom.Text = path; TxtTransferStatus.Text = ""; }
        }

        private void ChooseTransferTo_Click(object sender, RoutedEventArgs e)
        {
            if (ChooseFolder() is string path) { TxtTransferTo.Text = path; TxtTransferStatus.Text = ""; }
        }

        private async void CheckTransfer_Click(object sender, RoutedEventArgs e)
        {
            if (_transferCheck != null) { _transferCheck.Cancel(); return; }
            if (!IsLoaded || _viewLifetime == null || _transferCheck != null) return;
            int generation = _viewGeneration;
            using var cancel = System.Threading.CancellationTokenSource.CreateLinkedTokenSource(_viewLifetime.Token);
            _transferCheck = cancel;
            BarTransferActivity.IsIndeterminate = true;
            BarTransferActivity.Visibility = Visibility.Visible;
            BtnChooseFrom.IsEnabled = BtnChooseTo.IsEnabled = false;
            TranslateTransferUi();
            using var activity = StatusService.BeginKeyScope("Xfer_CheckingFolders");
            try
            {
                var from = TxtTransferFrom.Text;
                var to = TxtTransferTo.Text;
                TxtTransferStatus.Text = LanguageService.T("Xfer_CheckingFolders");
                var result = await TransferPreflight.InspectAsync(from, to, cancel.Token);
                cancel.Token.ThrowIfCancellationRequested();
                activity.EndParts(MigrationMessage.StatusParts(result.Message));
                if (!IsLoaded || generation != _viewGeneration) return;
                TxtTransferStatus.Text = string.Format(LanguageService.T(result.Ready ? "Xfer_PreflightPassed" : "Xfer_PreflightBlocked"),
                    result.FileCount, result.ByteCount, result.SkippedLinks, OptimizerWpf.Services.MigrationMessage.Text(result.Message));
            }
            catch (System.OperationCanceledException) when (cancel.IsCancellationRequested)
            { activity.EndKey("Xfer_PreflightCanceled");
                if (IsLoaded && generation == _viewGeneration) TxtTransferStatus.Text = LanguageService.T("Xfer_PreflightCanceled");
            }
            catch (System.Exception ex) { activity.EndParts(UserError.StatusParts(ex)); if (IsLoaded && generation == _viewGeneration) TxtTransferStatus.Text = UserError.Text(ex); }
            finally
            {
                _transferCheck = null;
                BarTransferActivity.IsIndeterminate = false;
                BarTransferActivity.Visibility = Visibility.Collapsed;
                BtnChooseFrom.IsEnabled = BtnChooseTo.IsEnabled = true;
                TranslateTransferUi();
            }
        }

        private async void CopyTransfer_Click(object sender, RoutedEventArgs e)
        {
            if (_transferCheck != null)
            {
                if (_transferCopyActive) _transferCheck.Cancel();
                return;
            }
            if (string.IsNullOrWhiteSpace(TxtTransferFrom.Text) || string.IsNullOrWhiteSpace(TxtTransferTo.Text))
            {
                TxtTransferStatus.Text = LanguageService.T("Xfer_SelectFolders");
                return;
            }
            if (ThemedMessageBox.Show(
                LanguageService.T("Xfer_CopyConfirm"),
                LanguageService.T("Xfer_Title"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            if (!IsLoaded || _viewLifetime == null || _transferCheck != null) return;
            int generation = _viewGeneration;
            using var cancel = System.Threading.CancellationTokenSource.CreateLinkedTokenSource(_viewLifetime.Token);
            _transferCheck = cancel;
            BarTransferActivity.IsIndeterminate = true;
            BarTransferActivity.Visibility = Visibility.Visible;
            _transferCopyActive = true;
            BtnChooseFrom.IsEnabled = BtnChooseTo.IsEnabled = false;
            TranslateTransferUi();
            using var activity = StatusService.BeginKeyScope("Xfer_Copying");
            try
            {
                TxtTransferStatus.Text = LanguageService.T("Xfer_Copying");
                var result = await TransferPreflight.CopyAsync(TxtTransferFrom.Text, TxtTransferTo.Text, cancel.Token);
                activity.EndParts(MigrationMessage.StatusParts(result.Message));
                if (!IsLoaded || generation != _viewGeneration) return;
                TxtTransferStatus.Text = string.Format(LanguageService.T(result.Complete ? "Xfer_Completed" : "Xfer_Incomplete"),
                    result.CopiedFiles, result.CopiedBytes, result.OutputDirectory, OptimizerWpf.Services.MigrationMessage.Text(result.Message));
            }
            catch (System.OperationCanceledException) when (cancel.IsCancellationRequested)
            { activity.EndKey("Xfer_Canceled");
                if (IsLoaded && generation == _viewGeneration) TxtTransferStatus.Text = LanguageService.T("Xfer_Canceled");
            }
            catch (System.Exception ex) { activity.EndParts(UserError.StatusParts(ex)); if (IsLoaded && generation == _viewGeneration) TxtTransferStatus.Text = UserError.Text(ex); }
            finally
            {
                _transferCheck = null;
                BarTransferActivity.IsIndeterminate = false;
                BarTransferActivity.Visibility = Visibility.Collapsed;
                _transferCopyActive = false;
                BtnChooseFrom.IsEnabled = BtnChooseTo.IsEnabled = true;
                TranslateTransferUi();
            }
        }

        private async void CopyProfileBundle_Click(object sender, RoutedEventArgs e)
        {
            if (_transferCheck != null)
            {
                if (_profileBundleActive) _transferCheck.Cancel();
                return;
            }
            var sources = new Microsoft.Win32.OpenFolderDialog
            {
                Multiselect = true,
                Title = LanguageService.T("Bundle_SelectSources")
            };
            if (sources.ShowDialog() != true) return;
            var target = new Microsoft.Win32.OpenFolderDialog
            { Title = LanguageService.T("Bundle_Destination") };
            if (target.ShowDialog() != true) return;
            if (ThemedMessageBox.Show(
                LanguageService.T("Bundle_Confirm"),
                "GearWin", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            if (!IsLoaded || _viewLifetime == null || _transferCheck != null) return;
            int generation = _viewGeneration;
            using var cancel = System.Threading.CancellationTokenSource.CreateLinkedTokenSource(_viewLifetime.Token);
            _transferCheck = cancel;
            BarTransferActivity.IsIndeterminate = true;
            BarTransferActivity.Visibility = Visibility.Visible;
            _profileBundleActive = true;
            BtnChooseFrom.IsEnabled = BtnChooseTo.IsEnabled = false;
            TranslateTransferUi();
            using var activity = StatusService.BeginKeyScope("Bundle_Creating");
            try
            {
                TxtTransferStatus.Text = LanguageService.T("Bundle_Creating");
                var result = await GearWinCore.RunAsync(CoreWork.Backup, () => System.Threading.Tasks.Task.Run(() =>
                    GearWin.Migration.ProfileBundle.CopySelectedFolders(sources.FolderNames, target.FolderName, cancel.Token), cancel.Token), ct: cancel.Token);
                activity.EndParts(MigrationMessage.StatusParts(result.Message));
                if (IsLoaded && generation == _viewGeneration) TxtTransferStatus.Text = (result.Complete ? "✓ " : "⚠ ") + OptimizerWpf.Services.MigrationMessage.Text(result.Message) + " " + result.OutputDirectory;
            }
            catch (System.OperationCanceledException) when (cancel.IsCancellationRequested)
            { activity.EndKey("Err_Cancelled"); if (IsLoaded && generation == _viewGeneration) TxtTransferStatus.Text = LanguageService.T("Cancel"); }
            catch (System.Exception ex) { activity.EndParts(UserError.StatusParts(ex)); if (IsLoaded && generation == _viewGeneration) TxtTransferStatus.Text = UserError.Text(ex); }
            finally
            {
                _transferCheck = null;
                BarTransferActivity.IsIndeterminate = false;
                BarTransferActivity.Visibility = Visibility.Collapsed;
                _profileBundleActive = false;
                BtnChooseFrom.IsEnabled = BtnChooseTo.IsEnabled = true;
                TranslateTransferUi();
            }
        }

        private async void VerifyProfile_Click(object sender, RoutedEventArgs e) => await RunProfileRecoveryAsync(false);
        private async void StageProfile_Click(object sender, RoutedEventArgs e) => await RunProfileRecoveryAsync(true);

        private async System.Threading.Tasks.Task RunProfileRecoveryAsync(bool stage)
        {
            if (_transferCheck != null)
            {
                if (stage ? _profileStageActive : _profileVerifyActive) _transferCheck.Cancel();
                return;
            }
            var input = new Microsoft.Win32.OpenFolderDialog
            { Title = TransferLocalization.T(TransferText.SelectBundle) };
            if (input.ShowDialog() != true) return;
            string source = input.FolderName;
            string? destination = null;
            if (stage)
            {
                var target = new Microsoft.Win32.OpenFolderDialog
                { Title = TransferLocalization.T(TransferText.Destination) };
                if (target.ShowDialog() != true) return;
                destination = target.FolderName;
            }
            if (!IsLoaded || _transferCheck != null) return;
            using var cancel = new System.Threading.CancellationTokenSource();
            _transferCheck = cancel;
            BarTransferActivity.IsIndeterminate = true;
            BarTransferActivity.Visibility = Visibility.Visible;
            _profileVerifyActive = !stage;
            _profileStageActive = stage;
            int generation = _viewGeneration;
            BtnChooseFrom.IsEnabled = BtnChooseTo.IsEnabled = false;
            TranslateTransferUi();
            using var activity = StatusService.BeginKeyScope(stage ? "TransferUi_Staging" : "TransferUi_Verifying");
            try
            {
                TxtTransferStatus.Text = TransferLocalization.T(stage ? TransferText.Staging : TransferText.Verifying);
                if (stage)
                {
                    TxtTransferStatus.Text = LanguageService.T("Mig_Rehearsing");
                    var rehearsal = await GearWinCore.RunAsync(CoreWork.TransferScan, () => System.Threading.Tasks.Task.Run(() =>
                        GearWin.Migration.ProfileBundle.Rehearse(source, destination!, cancel.Token), cancel.Token), ct: cancel.Token);
                    cancel.Token.ThrowIfCancellationRequested();
                    if (!IsLoaded || generation != _viewGeneration) { activity.EndKey("Err_Cancelled"); return; }
                    var evidence = MigrationMessage.Text(rehearsal.SourceIntegrity.Message);
                    if (rehearsal.DestinationCheck is { } check)
                        evidence += "\n" + MigrationMessage.Text(check.Message) + $"\n{check.FileCount:N0} / {check.ByteCount:N0} bytes";
                    if (!rehearsal.Ready)
                    {
                        activity.EndKey("Mig_RehearsalBlocked");
                        TxtTransferStatus.Text = LanguageService.T("Mig_RehearsalBlocked") + "\n" + evidence;
                        return;
                    }
                    if (ThemedMessageBox.Show(LanguageService.T("Mig_RehearsalReady") + "\n\n" + evidence + "\n\n" +
                        TransferLocalization.T(TransferText.ConfirmStage), "GearWin", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                    {
                        activity.EndKey("Err_Cancelled");
                        TxtTransferStatus.Text = LanguageService.T("Cancel");
                        return;
                    }
                    cancel.Token.ThrowIfCancellationRequested();
                    if (!IsLoaded || generation != _viewGeneration) { activity.EndKey("Err_Cancelled"); return; }
                    TxtTransferStatus.Text = TransferLocalization.T(TransferText.Staging);
                    var result = await GearWinCore.RunAsync(CoreWork.Backup, () => System.Threading.Tasks.Task.Run(() =>
                        GearWin.Migration.ProfileBundle.StageVerifiedBundle(source, destination!, cancel.Token), cancel.Token), ct: cancel.Token);
                    activity.EndParts(MigrationMessage.StatusParts(result.Message));
                    if (IsLoaded && generation == _viewGeneration)
                        TxtTransferStatus.Text = (result.Complete ? "✓ " : "⚠ ") + OptimizerWpf.Services.MigrationMessage.Text(result.Message) + " " + result.OutputDirectory;
                }
                else
                {
                    var result = await GearWinCore.RunAsync(CoreWork.TransferScan, () => System.Threading.Tasks.Task.Run(() =>
                        GearWin.Migration.ProfileIntegrity.Verify(source, cancel.Token), cancel.Token), ct: cancel.Token);
                    activity.EndParts(MigrationMessage.StatusParts(result.Message));
                    if (IsLoaded && generation == _viewGeneration)
                        TxtTransferStatus.Text = (result.Complete ? "✓ " : "⚠ ") + OptimizerWpf.Services.MigrationMessage.Text(result.Message) + $" ({result.Files:N0} / {result.Bytes:N0} bytes)";
                }
            }
            catch (System.OperationCanceledException) when (cancel.IsCancellationRequested)
            { activity.EndKey("Err_Cancelled"); if (IsLoaded && generation == _viewGeneration) TxtTransferStatus.Text = LanguageService.T("Cancel"); }
            catch (System.Exception ex)
            { activity.EndParts(UserError.StatusParts(ex)); if (IsLoaded && generation == _viewGeneration) TxtTransferStatus.Text = UserError.Text(ex); }
            finally
            {
                _transferCheck = null;
                BarTransferActivity.IsIndeterminate = false;
                BarTransferActivity.Visibility = Visibility.Collapsed;
                _profileVerifyActive = _profileStageActive = false;
                BtnChooseFrom.IsEnabled = BtnChooseTo.IsEnabled = true;
                TranslateTransferUi();
            }
        }

        private async void EditorImport_Click(object sender, RoutedEventArgs e)
        {
            if (_transferCheck != null)
            {
                if (_editorImportActive) _transferCheck.Cancel();
                return;
            }
            if (ComboEditorImport.SelectedItem is not ComboBoxItem { Tag: string editor }) return;
            var bundle = new Microsoft.Win32.OpenFolderDialog { Title = TransferLocalization.T(TransferText.SelectBundle) };
            if (bundle.ShowDialog() != true) return;
            var settings = new Microsoft.Win32.OpenFileDialog
            {
                InitialDirectory = bundle.FolderName, Filter = "settings.json|settings.json",
                CheckFileExists = true, Title = TransferLocalization.T(TransferText.SelectEditorSettings)
            };
            if (settings.ShowDialog() != true || !IsLoaded || _transferCheck != null) return;
            string relative = Path.GetRelativePath(bundle.FolderName, settings.FileName).Replace(Path.DirectorySeparatorChar, '/');
            using var cancel = new System.Threading.CancellationTokenSource();
            _transferCheck = cancel;
            BarTransferActivity.IsIndeterminate = true;
            BarTransferActivity.Visibility = Visibility.Visible;
            _editorImportActive = true;
            int generation = _viewGeneration;
            TranslateTransferUi();
            using var activity = StatusService.BeginKeyScope("TransferUi_EditorImport");
            try
            {
                var preview = await GearWinCore.RunAsync(CoreWork.TransferScan, () => System.Threading.Tasks.Task.Run(() =>
                    GearWin.Migration.EditorPreferences.Import(bundle.FolderName, relative, editor, ct: cancel.Token, mergeExisting: true), cancel.Token), ct: cancel.Token);
                if (!IsLoaded || generation != _viewGeneration || cancel.IsCancellationRequested)
                {
                    activity.EndKey("Err_Cancelled");
                    return;
                }
                TxtTransferStatus.Text = OptimizerWpf.Services.MigrationMessage.Text(preview.Message);
                if (!preview.Complete)
                {
                    activity.EndParts(MigrationMessage.StatusParts(preview.Message));
                    return;
                }
                var message = (preview.Merges ? LanguageService.T("Editor_MergeConfirm") : TransferLocalization.T(TransferText.ConfirmEditorImport))
                    + $"\n\n{preview.Imported} / {preview.Skipped} (import / skip)\n{preview.OutputPath}";
                if (ThemedMessageBox.Show(message, "GearWin", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                {
                    activity.EndKey("Err_Cancelled");
                    return;
                }
                cancel.Token.ThrowIfCancellationRequested();
                var result = await GearWinCore.RunAsync(CoreWork.Backup, () => System.Threading.Tasks.Task.Run(() =>
                    GearWin.Migration.EditorPreferences.Import(bundle.FolderName, relative, editor, previewOnly: false, ct: cancel.Token, expectedPreviewSha256: preview.PreviewSha256, mergeExisting: preview.Merges), cancel.Token), ct: cancel.Token);
                activity.EndParts(MigrationMessage.StatusParts(result.Message));
                if (IsLoaded && generation == _viewGeneration)
                    TxtTransferStatus.Text = (result.Complete ? "✓ " : "⚠ ") + OptimizerWpf.Services.MigrationMessage.Text(result.Message) + " " + result.OutputPath;
            }
            catch (System.OperationCanceledException) when (cancel.IsCancellationRequested)
            { activity.EndKey("Err_Cancelled"); if (IsLoaded && generation == _viewGeneration) TxtTransferStatus.Text = LanguageService.T("Cancel"); }
            catch (System.Exception ex)
            { activity.EndParts(UserError.StatusParts(ex)); if (IsLoaded && generation == _viewGeneration) TxtTransferStatus.Text = UserError.Text(ex); }
            finally
            {
                _editorImportActive = false;
                _transferCheck = null;
                BarTransferActivity.IsIndeterminate = false;
                BarTransferActivity.Visibility = Visibility.Collapsed;
                TranslateTransferUi();
            }
        }

        private async void EditorRestore_Click(object sender, RoutedEventArgs e)
        {
            if (_transferCheck != null || ComboEditorImport.SelectedItem is not ComboBoxItem { Tag: string editor }) return;
            if (ThemedMessageBox.Show(LanguageService.T("Editor_RestoreConfirm"), "GearWin", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            BtnEditorRestore.IsEnabled = false;
            using var activity = StatusService.BeginKeyScope("Editor_RestoreButton");
            try
            {
                var status = await GearWinCore.RunAsync(CoreWork.Backup, () => System.Threading.Tasks.Task.Run(() =>
                    GearWin.Migration.EditorPreferences.Restore(editor)));
                activity.EndKey("Editor_Restore" + status);
                if (IsLoaded) TxtTransferStatus.Text = LanguageService.T("Editor_Restore" + status);
            }
            catch (System.Exception ex) { activity.EndParts(UserError.StatusParts(ex)); if (IsLoaded) TxtTransferStatus.Text = UserError.Text(ex); }
            finally { BtnEditorRestore.IsEnabled = true; }
        }

        private async void ExportApps_Click(object sender, RoutedEventArgs e) => await ExportAppsAsync(false);

        private async void ExportAppsPortable_Click(object sender, RoutedEventArgs e) => await ExportAppsAsync(true);

        private async void ExportAppsFolder_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new Microsoft.Win32.OpenFolderDialog { Title = LanguageService.T("Apps_ExportFolder") };
            if (dialog.ShowDialog() == true) await ExportAppsAsync(false, dialog.FolderName);
        }

        private async System.Threading.Tasks.Task ExportAppsAsync(bool includeSelectedExecutables, string? portableFolder = null)
        {
            if (!BtnAppsExport.IsEnabled) return;
            if (ThemedMessageBox.Show(
                    LanguageService.T("Apps_ExportConfirm"),
                    LanguageService.T("Apps_ExportTitle"),
                    MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;

            string[] selectedNames = [];
            if (includeSelectedExecutables)
            {
                var files = new Microsoft.Win32.OpenFileDialog
                {
                    Title = LanguageService.T("Apps_SelectExecutables"),
                    Filter = "Executable (*.exe)|*.exe", CheckFileExists = true, Multiselect = true
                };
                if (files.ShowDialog() != true) return;
                if (files.FileNames.Length > 100)
                {
                    TxtAppsExportStatus.Text = LanguageService.T("Apps_MaxFiles");
                    return;
                }
                selectedNames = files.FileNames.Select(p => Path.GetFileName(p) ?? "").ToArray();
            }

            // Reading provisioned and other-account packages needs administrator rights.
            bool includeMachine = AdminService.IsElevated && ThemedMessageBox.Show(
                LanguageService.T("Apps_MachineConfirm"), LanguageService.T("Apps_ExportTitle"),
                MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;

            var picker = new Microsoft.Win32.SaveFileDialog
            {
                Filter = "JSON (*.json)|*.json",
                FileName = "gearwin-installed-apps.json",
                DefaultExt = ".json",
                AddExtension = true,
                OverwritePrompt = true,
            };
            if (picker.ShowDialog() != true) return;

            BtnAppsExport.IsEnabled = BtnAppsExportPortable.IsEnabled = BtnAppsExportFolder.IsEnabled = false;
            using var activity = StatusService.BeginKeyScope("Apps_Reading");
            try
            {
                TxtAppsExportStatus.Text = LanguageService.T("Apps_Reading");
                var inventory = await GearWinCore.RunAsync(CoreWork.TransferScan, () => System.Threading.Tasks.Task.Run(GearWin.Migration.ApplicationDiscovery.InspectHost));
                // The shared read-only packaged-app scanner acquires its own core lease.
                // Its broader migration result is never used for uninstall eligibility.
                try
                {
                    var packaged = await BloatwareService.ScanPackagedAppsForInventoryAsync();
                    inventory = GearWin.Migration.ApplicationDiscovery.AddPackagedApps(inventory,
                        packaged.Apps.Select(a => (a.Name, a.PackageFullName, a.IsStore)), packaged.Incomplete);
                }
                catch (System.Exception ex)
                {
                    System.Diagnostics.Trace.TraceWarning("Packaged app inventory: " + ex.Message);
                    inventory = inventory with { Warnings = inventory.Warnings.Concat(new[] { "Packaged app inventory failed or was unavailable." }).ToArray() };
                }
                if (includeMachine)
                {
                    try
                    {
                        var machine = await GearWinCore.RunAsync(CoreWork.TransferScan, () => GearWin.Migration.WindowsPackagedInventory.ScanMachineAsync());
                        inventory = GearWin.Migration.ApplicationDiscovery.AddMachinePackages(inventory, machine);
                    }
                    catch (System.Exception ex)
                    {
                        System.Diagnostics.Trace.TraceWarning("Machine package inventory: " + ex.Message);
                        inventory = inventory with { Warnings = inventory.Warnings.Concat(new[] { "Provisioned and other-account package inventory failed or was unavailable." }).ToArray() };
                    }
                }
                if (portableFolder != null)
                {
                    var found = await GearWinCore.RunAsync(CoreWork.TransferScan, () => System.Threading.Tasks.Task.Run(() =>
                        GearWin.Migration.PortableDiscovery.Scan(portableFolder)));
                    inventory = GearWin.Migration.ApplicationDiscovery.AddDiscoveredExecutables(inventory, found);
                }
                if (includeSelectedExecutables)
                    inventory = GearWin.Migration.ApplicationDiscovery.AddSelectedExecutables(inventory, selectedNames);
                string json = GearWin.Migration.MigrationDocuments.SerializeFile(inventory);
                await GearWinCore.RunAsync(CoreWork.Backup, () => System.Threading.Tasks.Task.Run(() =>
                    AppSettingsService.WriteIfChanged(Path.GetFullPath(picker.FileName), json, null)));
                activity.EndFormat("Apps_Exported", inventory.Applications.Count.ToString(), inventory.Warnings.Count.ToString(), picker.FileName);
                TxtAppsExportStatus.Text = string.Format(LanguageService.T("Apps_Exported"), inventory.Applications.Count, inventory.Warnings.Count, picker.FileName);
            }
            catch (System.Exception ex)
            {
                activity.EndParts(UserError.StatusParts(ex));
                TxtAppsExportStatus.Text = UserError.Text(ex);
            }
            finally { BtnAppsExport.IsEnabled = BtnAppsExportPortable.IsEnabled = BtnAppsExportFolder.IsEnabled = true; }
        }

        public RecoveryCards()
        {
            InitializeComponent();
            ListRestorePoints.ItemsSource = _restorePoints;
            TranslateTransferUi();
            Loaded += (_, _) =>
            {
                LanguageService.Changed -= OnTransferLanguageChanged;
                LanguageService.Changed += OnTransferLanguageChanged;
                TranslateTransferUi();
                ++_viewGeneration;
                _viewLifetime?.Cancel();
                _viewLifetime?.Dispose();
                _viewLifetime = new System.Threading.CancellationTokenSource();
                if (ListRestorePoints.IsVisible) _ = LoadRestorePointsAsync();
                if (ListBackupTargetDrives.IsVisible) _ = LoadBackupTargetDrivesAsync();
            };
            Unloaded += (_, _) =>
            {
                LanguageService.Changed -= OnTransferLanguageChanged;
                ++_viewGeneration;
                _viewLifetime?.Cancel();
                _viewLifetime?.Dispose();
                _viewLifetime = null;
                _driveReadPending = _restoreReadPending = false;
                _transferCheck?.Cancel();
            };
        }
    }
}
