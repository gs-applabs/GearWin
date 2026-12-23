using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using OptimizerWpf.Services;

namespace OptimizerWpf.Views
{
    public partial class PowerToolsCards : UserControl
    {
        private void NestedScroll_PreviewMouseWheel(object sender, System.Windows.Input.MouseWheelEventArgs e) => NestedScrollHelper.Forward(sender, e);
        private readonly ObservableCollection<StartupRow> _startup = new();
        private readonly ObservableCollection<ServiceRowVm> _services = new();

        // ΝΕΟ - roadmap "Lazy πρώτη φόρτωση καρτελών" - το DriveInfo.GetDrives() (I/O σε κάθε
        // μονάδα δίσκου) γινόταν σύγχρονα μέσα στον constructor, πριν καν εμφανιστεί το πρώτο frame
        // της καρτέλας - μετακινήθηκε στο ήδη καθιερωμένο Task.Run+async μοτίβο της υπόλοιπης
        // καρτέλας, ώστε η εναλλαγή καρτέλας να μη μπλοκάρει στιγμιαία το UI thread.
        private async System.Threading.Tasks.Task LoadBenchmarkDrivesAsync()
        {
            var names = await System.Threading.Tasks.Task.Run(() =>
                DriveInfo.GetDrives().Where(d => d.IsReady && d.DriveType == DriveType.Fixed).Select(d => d.Name.TrimEnd('\\')).ToList());
            foreach (var name in names) CmbBenchmarkDrive.Items.Add(name);
            if (CmbBenchmarkDrive.Items.Count > 0) CmbBenchmarkDrive.SelectedIndex = 0;
        }

        private bool _startupWorking;

        private void SetStartupWorking(bool working)
        {
            _startupWorking = working;
            BtnRefreshStartup.IsEnabled = BtnStartupDelay.IsEnabled = ListStartup.IsEnabled = !working;
        }

        private async System.Threading.Tasks.Task ReadStartupRowsAsync()
        {
            _startup.Clear();
            TxtStartupInventory.Text = LanguageService.T("Sys_LoadingEllipsis");
            try
            {
                var items = await SystemService.LoadStartupItemsAsync();
                var delays = await System.Threading.Tasks.Task.Run(() => SystemService.GetStartupDelayEstimates(items));
                foreach (var item in items)
                {
                    var row = new StartupRow(item);
                    row.DelayText = !item.IsDisabled && delays.TryGetValue(item.Name, out var delay) && delay.HasValue
                        ? $"+{delay.Value.TotalSeconds:0.#}s · {LanguageService.T("StartupEvidence_Timing")}"
                        : LanguageService.T("StartupEvidence_Unknown");
                    _startup.Add(row);
                }
                TxtStartupInventory.Text = $"{LanguageService.T("StartupEvidence_Run")}: {items.Count(i => !i.IsDisabled):N0} · " +
                    $"{LanguageService.T("StartupEvidence_Parked")}: {items.Count(i => i.IsDisabled):N0}";
            }
            catch (Exception ex)
            {
                _startup.Clear();
                TxtStartupInventory.Text = UserError.Text(ex);
                System.Diagnostics.Trace.TraceWarning("Startup inventory: " + ex.GetType().Name);
            }
        }

        private async System.Threading.Tasks.Task LoadStartupAsync()
        {
            if (_startupWorking) return;
            SetStartupWorking(true);
            try { await ReadStartupRowsAsync(); }
            finally { SetStartupWorking(false); }
        }

        public sealed record PageUsageDisplay(string Path, string Usage, string Detail, double Percent, bool HasPercent);

        private bool _pageFileReading;
        private async System.Threading.Tasks.Task ShowPageFileStatusAsync()
        {
            if (_pageFileReading || !IsLoaded || !TxtPageFileStatus.IsVisible) return;
            _pageFileReading = true;
            BtnRefreshPageFile.IsEnabled = false;
            TxtPageFileStatus.Text = TxtPageUsageStatus.Text = LanguageService.T("Sys_LoadingEllipsis");
            ListPageUsage.ItemsSource = null;
            try
            {
                var (report, usage) = await GearWinCore.RunAsync(CoreWork.Diagnostics,
                    () => System.Threading.Tasks.Task.Run(() => (PageFileStatus.Read(), PageFileStatus.ReadUsage())));
                if (!IsLoaded || !TxtPageFileStatus.IsVisible) return;
                var key = report.Mode switch
                {
                    PageFileMode.Automatic => "Page_Automatic",
                    PageFileMode.SystemSized => "Page_SystemSized",
                    PageFileMode.Custom => "Page_Custom",
                    PageFileMode.None => "Page_None",
                    _ => "Opt_Unknown"
                };
                TxtPageFileStatus.Text = string.Join(Environment.NewLine, report.Entries.Prepend(LanguageService.T(key)));
                TxtPageUsageStatus.Text = usage == null ? LanguageService.T("Opt_Unknown") : $"{LanguageService.T("Page_UsageTitle")}: {usage.Count:N0}";
                if (usage != null)
                    ListPageUsage.ItemsSource = usage.Select(row => new PageUsageDisplay(row.Path,
                        $"{LanguageService.T("Page_UsageCurrent")}: {row.Current:N0} MB · {LanguageService.T("Page_UsageAllocated")}: {row.Allocated:N0} MB" +
                        (row.Percent is double p ? $" ({p:N1}%)" : ""),
                        $"{LanguageService.T("Page_UsagePeak")}: {row.Peak:N0} MB" +
                        (row.Temporary ? $" · {LanguageService.T("Page_UsageTemporary")}" : ""),
                        row.Percent ?? 0, row.Percent.HasValue)).ToArray();
            }
            catch (Exception ex)
            {
                if (IsLoaded)
                {
                    TxtPageFileStatus.Text = UserError.Text(ex);
                    TxtPageUsageStatus.Text = LanguageService.T("Opt_Unknown");
                }
            }
            finally
            {
                _pageFileReading = false;
                BtnRefreshPageFile.IsEnabled = true;
            }
        }

        private async void BtnRefreshPageFile_Click(object sender, RoutedEventArgs e) => await ShowPageFileStatusAsync();

        private void BtnPageFileSettings_Click(object sender, RoutedEventArgs e)
        {
            try { using var dialog = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(OptimizerWpf.Services.SystemExecutables.System32("SystemPropertiesPerformance.exe")) { UseShellExecute = true }); }
            catch (System.ComponentModel.Win32Exception ex) { ThemedMessageBox.Show(UserError.Text(ex), LanguageService.T("Sys_ErrorTitle"), MessageBoxButton.OK, MessageBoxImage.Warning); }
        }

        private async void BtnRefreshStartup_Click(object sender, RoutedEventArgs e) => await LoadStartupAsync();

        private void BtnStartupDelay_Click(object sender, RoutedEventArgs e)
        {
            if (_startupWorking) return;
            var center = new MaintenanceCenterWindow { Owner = Window.GetWindow(this) };
            center.ShowStartupTab();
            center.ShowDialog();
        }

        private async void ToggleStartupItem_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not ToggleButton { Tag: StartupRow row } || _startupWorking) return;
            bool requested = row.IsEnabled;
            SetStartupWorking(true);
            using var activity = StatusService.BeginPartsScope(StatusService.Part.Key("Core_StartupChange"), StatusService.Part.Literal(": " + row.Item.Name));
            StatusService.Part[]? error = null;
            bool ok = false;
            try { ok = await SystemService.SetStartupItemEnabledAsync(row.Item, requested); }
            catch (Exception ex) { error = UserError.StatusParts(ex).ToArray(); System.Diagnostics.Trace.TraceWarning(ex.GetType().Name); }
            finally
            {
                try { await ReadStartupRowsAsync(); }
                finally { SetStartupWorking(false); }
            }
            bool verified = _startup.Any(r => r.Item.Location == row.Item.Location &&
                string.Equals(r.Item.Name, row.Item.Name, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(r.Item.Command, row.Item.Command, StringComparison.Ordinal) && r.IsEnabled == requested);
            if (ok && verified)
                activity.EndParts(new[] { StatusService.Part.Literal(row.Item.Name),
                    StatusService.Part.Key(requested ? "Sys_StartupEnabledSuffix" : "Sys_StartupDisabledSuffix") });
            else
            {
                activity.EndParts(error ?? new[] { StatusService.Part.Literal(row.Item.Name), StatusService.Part.Key("Sys_ChangeFailedSuffix") });
                if (IsLoaded)
                    ThemedMessageBox.Show($"{LanguageService.T("Sys_ChangeForPrefix")}{row.Item.Name}{LanguageService.T("Sys_ChangeFailedSuffix")}",
                        LanguageService.T("Sys_ErrorTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        // ΝΕΟ - roadmap "Κλείδωμα φακέλων με κωδικούς" (ρητό αίτημα χρήστη) - βλ. FolderLockService για
        // τον μηχανισμό (AES-256-GCM, δεν χρησιμοποιεί BitLocker λόγω περιορισμού Windows Home).
        private string? _lockFolderPath;
        private string? _unlockVaultPath;
        private bool _vaultWorking;

        private void SetVaultWorking(bool working)
        {
            _vaultWorking = working;
            BtnChooseLockFolder.IsEnabled = BtnChooseVault.IsEnabled =
                BtnLockFolder.IsEnabled = BtnUnlockFolder.IsEnabled =
                PwdLock.IsEnabled = PwdLockConfirm.IsEnabled = PwdUnlock.IsEnabled = !working;
            BarVaultWork.IsIndeterminate = working;
            BarVaultWork.Visibility = working ? Visibility.Visible : Visibility.Collapsed;
        }

        private void BtnChooseLockFolder_Click(object sender, RoutedEventArgs e)
        {
            if (_vaultWorking) return;
            var dialog = new Microsoft.Win32.OpenFolderDialog { Title = LanguageService.T("Advanced_ChooseFolder") };
            if (dialog.ShowDialog() != true) return;
            _lockFolderPath = dialog.FolderName;
            TxtLockFolderPath.Text = _lockFolderPath;
        }

        private async void BtnLockFolder_Click(object sender, RoutedEventArgs e)
        {
            if (_vaultWorking) return;
            var folder = _lockFolderPath;
            if (string.IsNullOrEmpty(folder))
            {
                ThemedMessageBox.Show(LanguageService.T("FolderLock_NoFolderSelected"), LanguageService.T("Sys_ErrorTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            var pwd = PwdLock.Password;
            if (string.IsNullOrEmpty(pwd) || pwd != PwdLockConfirm.Password)
            {
                ThemedMessageBox.Show(LanguageService.T("FolderLock_PasswordMismatch"), LanguageService.T("Sys_ErrorTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            var safetyNotice = LanguageService.T("Vault_CopyConfirm");
            if (ThemedMessageBox.Show(safetyNotice,
                    LanguageService.T("Sys_ConfirmTitle"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;

            SetVaultWorking(true);
            TxtFolderLockStatus.Text = LanguageService.T("FolderLock_Compressing");
            using var busy = StatusService.BeginKeyScope("FolderLock_Compressing");
            bool running = true;
            var progress = new Progress<string>(key =>
            {
                if (!running) return;
                TxtFolderLockStatus.Text = LanguageService.T(key);
                busy.UpdateKey(key);
            });
            try
            {
                await FolderLockService.LockFolderAsync(folder, pwd, progress);
                var vaultPath = folder + FolderLockService.VaultExtension;
                TxtFolderLockStatus.Text = string.Format(LanguageService.T("Vault_CopyCreated"), vaultPath);
                busy.EndFormat("Vault_CopyCreated", vaultPath);
                TxtLockFolderPath.Text = "";
                PwdLock.Password = "";
                PwdLockConfirm.Password = "";
                _lockFolderPath = null;
            }
            catch (Exception ex)
            {
                var detail = UserError.Text(ex);
                TxtFolderLockStatus.Text = LanguageService.T("FolderLock_Failed") + detail;
                busy.EndKeySuffix("FolderLock_Failed", detail);
            }
            finally
            {
                running = false;
                SetVaultWorking(false);
            }
        }

        private void BtnChooseVault_Click(object sender, RoutedEventArgs e)
        {
            if (_vaultWorking) return;
            var dialog = new Microsoft.Win32.OpenFileDialog { Title = LanguageService.T("FolderLock_ChooseVault"), Filter = $"Vault (*{FolderLockService.VaultExtension})|*{FolderLockService.VaultExtension}" };
            if (dialog.ShowDialog() != true) return;
            _unlockVaultPath = dialog.FileName;
            TxtUnlockVaultPath.Text = _unlockVaultPath;
        }

        private async void BtnUnlockFolder_Click(object sender, RoutedEventArgs e)
        {
            if (_vaultWorking) return;
            var vault = _unlockVaultPath;
            if (string.IsNullOrEmpty(vault))
            {
                ThemedMessageBox.Show(LanguageService.T("FolderLock_NoVaultSelected"), LanguageService.T("Sys_ErrorTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            var pwd = PwdUnlock.Password;
            if (string.IsNullOrEmpty(pwd)) return;

            if (!vault.EndsWith(FolderLockService.VaultExtension, System.StringComparison.OrdinalIgnoreCase)) return;
            var destination = vault[..^FolderLockService.VaultExtension.Length];
            if (Directory.Exists(destination) || File.Exists(destination)) destination += ".unlocked";
            SetVaultWorking(true);
            TxtFolderLockStatus.Text = LanguageService.T("FolderLock_Decrypting");
            using var busy = StatusService.BeginKeyScope("FolderLock_Decrypting");
            bool running = true;
            var progress = new Progress<string>(key =>
            {
                if (!running) return;
                TxtFolderLockStatus.Text = LanguageService.T(key);
                busy.UpdateKey(key);
            });
            try
            {
                await FolderLockService.UnlockFolderAsync(vault, pwd, destination, progress);
                TxtFolderLockStatus.Text = $"{LanguageService.T("FolderLock_UnlockedDonePrefix")}{destination}";
                busy.EndKeySuffix("FolderLock_UnlockedDonePrefix", destination);
                TxtUnlockVaultPath.Text = "";
                PwdUnlock.Password = "";
                _unlockVaultPath = null;
            }
            catch (UnauthorizedAccessException)
            {
                TxtFolderLockStatus.Text = LanguageService.T("FolderLock_WrongPassword");
                busy.EndKey("FolderLock_WrongPassword");
            }
            catch (Exception ex)
            {
                var detail = UserError.Text(ex);
                TxtFolderLockStatus.Text = LanguageService.T("FolderLock_Failed") + detail;
                busy.EndKeySuffix("FolderLock_Failed", detail);
            }
            finally
            {
                running = false;
                SetVaultWorking(false);
            }
        }

        private bool _serviceWorking;

        private void SetServiceWorking(bool working)
        {
            _serviceWorking = working;
            BtnRefreshServices.IsEnabled = ListServices.IsEnabled = !working;
        }

        private async System.Threading.Tasks.Task ReadServiceRowsAsync()
        {
            // Clear stale rows on a failed read, so no uncertain toggle remains available.
            _services.Clear();
            TxtServiceInventoryStatus.Text = LanguageService.T("Sys_LoadingEllipsis");
            try
            {
                var rows = await SystemService.LoadServicesAsync();
                foreach (var item in rows) _services.Add(new ServiceRowVm(item));
                TxtServiceInventoryStatus.Text = $"{LanguageService.T("System_Services")}: {rows.Count:N0}";
            }
            catch (Exception ex)
            {
                TxtServiceInventoryStatus.Text = UserError.Text(ex);
                System.Diagnostics.Trace.TraceWarning("Service inventory: " + ex.GetType().Name);
            }
        }

        private async System.Threading.Tasks.Task LoadServicesAsync()
        {
            if (_serviceWorking) return;
            SetServiceWorking(true);
            try { await ReadServiceRowsAsync(); }
            finally { SetServiceWorking(false); }
        }

        private async void BtnRefreshServices_Click(object sender, RoutedEventArgs e) => await LoadServicesAsync();

        private async void ToggleService_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not ToggleButton { Tag: ServiceRowVm row } || _serviceWorking ||
                !row.Service.CanChangeStartMode) return;
            bool requestedRestore = row.IsAutomatic;
            SetServiceWorking(true);
            using var busy = StatusService.BeginPartsScope(StatusService.Part.Key("Sys_UpdatingServicePrefix"), StatusService.Part.Literal(row.Service.DisplayName), StatusService.Part.Literal("..."));
            bool ok = false;
            try
            {
                ok = requestedRestore
                    ? await SystemService.RestoreServiceStartModeAsync(row.Service.ServiceName)
                    : await SystemService.SetServiceManualAsync(row.Service.ServiceName);
            }
            catch (Exception ex) { System.Diagnostics.Trace.TraceWarning("Service change: " + ex.GetType().Name); }
            finally
            {
                try { await ReadServiceRowsAsync(); }
                finally
                {
                    SetServiceWorking(false);
                    busy.EndKey(ok ? "Sys_Completed" : "Sys_ServiceChangeFailed");
                }
            }
            if (!ok && IsLoaded) ThemedMessageBox.Show(LanguageService.T("Sys_ServiceChangeFailed"), LanguageService.T("Sys_ErrorTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        private System.Threading.CancellationTokenSource? _benchmarkWork;
        private BenchmarkResult? _previousBenchmark;
        private BenchmarkReport? _benchmarkReport;
        private System.Threading.CancellationTokenSource? _benchmarkExport;

        private System.Threading.CancellationTokenSource? _cpuWork;
        private CpuBenchmarkService.Result? _cpuCurrent, _cpuPrevious;

        private bool _gpuActive;
        private GpuBufferBenchmark.Result? _gpuCurrent, _gpuPrevious;
        private readonly GpuBenchmarkSessionHistory _gpuHistory = new();
        private bool _frameActive;
        private FrameCadenceProbe.Result? _frameCurrent, _framePrevious;


        // Charts render only a completed observation. All bars share one linear
        // zero-based scale and retain their actual numbers; they are not scores.
        private static void ClearBenchmarkVisual(StackPanel panel)
        {
            panel.Children.Clear();
            panel.Visibility = Visibility.Collapsed;
        }

        private static void ShowBenchmarkMetrics(StackPanel panel, params (string Value, string Unit)[] metrics)
        {
            ClearBenchmarkVisual(panel);
            var row = new WrapPanel();
            foreach (var metric in metrics)
            {
                var cell = new StackPanel { MinWidth = 100, Margin = new Thickness(0, 0, 20, 8) };
                var value = new TextBlock { Text = metric.Value, FontSize = 22, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap };
                value.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
                var label = new TextBlock { Text = metric.Unit };
                label.SetResourceReference(FrameworkElement.StyleProperty, "SubTextStyle");
                cell.Children.Add(value);
                cell.Children.Add(label);
                row.Children.Add(cell);
            }
            panel.Children.Add(row);
            panel.Visibility = Visibility.Visible;
        }

        private static void AppendBenchmarkBars(StackPanel panel, string unit, params (string Label, double Value)[] samples)
        {
            var ratios = BenchmarkVisualScale.Normalize(samples.Select(s => s.Value).ToArray());
            if (ratios == null) return;
            var chart = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
            for (int i = 0; i < samples.Length; i++)
            {
                var label = new TextBlock { Text = $"{samples[i].Label}  ·  {samples[i].Value:N2} {unit}", TextWrapping = TextWrapping.Wrap };
                label.SetResourceReference(FrameworkElement.StyleProperty, "SubTextStyle");
                chart.Children.Add(label);
                var track = new Grid { Height = 8, Margin = new Thickness(0, 3, 0, 9), SnapsToDevicePixels = true };
                track.SetResourceReference(Panel.BackgroundProperty, "CardBorderBrush");
                track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(ratios[i], GridUnitType.Star) });
                track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - ratios[i], GridUnitType.Star) });
                var fill = new Border();
                fill.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
                track.Children.Add(fill);
                chart.Children.Add(track);
            }
            panel.Children.Add(chart);
            panel.Visibility = Visibility.Visible;
        }

        private static string BenchmarkTimestamp(DateTimeOffset utc) => utc.ToLocalTime().ToString("G");

        private void RefreshFrameActions()
        {
            bool idle = _cpuWork == null && _benchmarkWork == null && _benchmarkExport == null;
            BtnFrameProbe.IsEnabled = idle;
            BtnFrameCancel.IsEnabled = _frameActive;
            BtnFrameExport.IsEnabled = idle && _frameCurrent != null;
            BtnGpuBenchmark.IsEnabled = idle && CmbGpuAdapter.SelectedItem is DxgiAdapter;
            CmbGpuAdapter.IsEnabled = BtnGpuRefresh.IsEnabled = idle;
            BtnGpuCancel.IsEnabled = _gpuActive;
            BtnGpuExport.IsEnabled = idle && _gpuCurrent != null;
        }

        private void BtnFrameCancel_Click(object sender, RoutedEventArgs e)
        {
            if (_frameActive) _cpuWork?.Cancel();
        }

        private static FrameCadenceProbe.Context FrameContext(Window owner)
        {
            // Content height changes when this probe shows a new result.
            // Compare window size instead, not our own changing text layout.
            var dpi = VisualTreeHelper.GetDpi(owner);
            return new(RenderCapability.Tier >> 16, RenderOptions.ProcessRenderMode.ToString(),
                Math.Round(owner.ActualWidth, 1), Math.Round(owner.ActualHeight, 1),
                Math.Round(dpi.DpiScaleX, 3), Math.Round(dpi.DpiScaleY, 3));
        }

        private async void BtnFrameProbe_Click(object sender, RoutedEventArgs e)
        {
            if (_cpuWork != null || _benchmarkWork != null || _benchmarkExport != null || !IsLoaded || !IsVisible) return;
            if (ThemedMessageBox.Show(LanguageService.T("FrameProbe_Description") + "\n\n" + LanguageService.T("DryRun_Footer"),
                    LanguageService.T("FrameProbe_Title"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            if (_cpuWork != null || _benchmarkWork != null || _benchmarkExport != null || !IsLoaded || !IsVisible) return;
            using var work = new System.Threading.CancellationTokenSource();
            _cpuWork = work;
            _frameActive = true;
            var prior = _frameCurrent;
            _frameCurrent = _framePrevious = null;
            RefreshFrameActions();
            BtnCpuBenchmark.IsEnabled = BtnCpuExport.IsEnabled = BtnStartBenchmark.IsEnabled = BtnExportBenchmark.IsEnabled = false;
            ClearBenchmarkVisual(FrameBenchmarkVisual);
            TxtFrameProbe.Text = LanguageService.T("Core_Benchmark");
            using var activity = StatusService.BeginKeyScope("FrameProbe_Title");
            try
            {
                using var lease = await GearWinCore.EnterAsync(CoreWork.Benchmark, ct: work.Token);
                work.Token.ThrowIfCancellationRequested();
                var owner = Window.GetWindow(this);
                if (!IsLoaded || !IsVisible || owner == null || owner.WindowState == WindowState.Minimized)
                { activity.EndKey("Err_Cancelled"); return; }
                var context = FrameContext(owner);
                var observations = new FrameCadenceProbe.Sampler();
                var clock = System.Diagnostics.Stopwatch.StartNew();
                void Render(object? _, EventArgs args)
                {
                    if (work.IsCancellationRequested || clock.Elapsed.TotalMilliseconds > FrameCadenceProbe.WindowMs) return;
                    if (args is RenderingEventArgs rendering)
                        observations.Record(rendering.RenderingTime.Ticks, clock.Elapsed.TotalMilliseconds);
                }
                void ContextChanged(object? _, EventArgs __) => work.Cancel();
                SizeChangedEventHandler sizeChanged = (_, _) => work.Cancel();
                // Finite observation only. Do not start an animation, GPU stress
                // workload or any rendering callback at idle.
                owner.SizeChanged += sizeChanged;
                owner.StateChanged += ContextChanged;
                RenderCapability.TierChanged += ContextChanged;
                CompositionTarget.Rendering += Render;
                try { await System.Threading.Tasks.Task.Delay(FrameCadenceProbe.WindowMs, work.Token); }
                finally
                {
                    CompositionTarget.Rendering -= Render;
                    RenderCapability.TierChanged -= ContextChanged;
                    owner.StateChanged -= ContextChanged;
                    owner.SizeChanged -= sizeChanged;
                    clock.Stop();
                }
                work.Token.ThrowIfCancellationRequested();
                if (!IsLoaded || !IsVisible || context != FrameContext(owner) ||
                    observations.Finish(DateTimeOffset.UtcNow, context, clock.Elapsed.TotalMilliseconds) is not { } result)
                {
                    TxtFrameProbe.Text = LanguageService.T("FrameProbe_Incomplete");
                    activity.EndKey("FrameProbe_Incomplete");
                    return;
                }
                _frameCurrent = result;
                double? delta = FrameCadenceProbe.Compare(prior, result);
                _framePrevious = delta.HasValue ? prior : null;
                TxtFrameProbe.Text = string.Format(LanguageService.T("FrameProbe_Result"), result.Intervals,
                    result.ObservedMs / 1000, result.MedianMs, result.P95Ms, result.MaxMs, result.Context.RenderTier, result.Context.RenderMode);
                if (result.Valid)
                    AppendBenchmarkBars(FrameBenchmarkVisual, "ms", ("P50", result.MedianMs), ("P95", result.P95Ms), ("Max", result.MaxMs));
                if (delta.HasValue)
                    TxtFrameProbe.Text += "\n" + string.Format(LanguageService.T("FrameProbe_Comparison"), delta.Value);
                activity.EndKey("Sys_Completed");
            }
            catch (OperationCanceledException) when (work.IsCancellationRequested)
            { activity.EndKey("Err_Cancelled"); if (IsLoaded) TxtFrameProbe.Text = LanguageService.T("Err_Cancelled"); }
            catch (Exception ex) { activity.EndParts(UserError.StatusParts(ex)); if (IsLoaded) TxtFrameProbe.Text = UserError.Text(ex); }
            finally
            {
                _frameActive = false;
                _cpuWork = null;
                BtnCpuBenchmark.IsEnabled = BtnStartBenchmark.IsEnabled = true;
                BtnCpuExport.IsEnabled = _cpuCurrent != null;
                BtnExportBenchmark.IsEnabled = _benchmarkReport != null;
                RefreshFrameActions();
            }
        }

        private async void BtnFrameExport_Click(object sender, RoutedEventArgs e)
        {
            if (_cpuWork != null || _benchmarkWork != null || _benchmarkExport != null || _frameCurrent is not { } result) return;
            var previous = _framePrevious;
            using var work = new System.Threading.CancellationTokenSource();
            _cpuWork = work;
            _frameActive = true;
            RefreshFrameActions();
            BtnCpuBenchmark.IsEnabled = BtnCpuExport.IsEnabled = BtnStartBenchmark.IsEnabled = BtnExportBenchmark.IsEnabled = false;
            try
            {
                var picker = new Microsoft.Win32.SaveFileDialog
                {
                    Filter = "JSON (*.json)|*.json", DefaultExt = ".json",
                    FileName = "GearWin-ui-cadence-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".json"
                };
                if (picker.ShowDialog() != true || !IsLoaded || work.IsCancellationRequested) return;
                await System.Threading.Tasks.Task.Run(() => FrameCadenceProbe.Export(picker.FileName, result, previous, work.Token), work.Token);
                if (IsLoaded) ThemedMessageBox.Show(LanguageService.T("Adv_Completed"), LanguageService.T("Drill_Export"), MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (OperationCanceledException) when (work.IsCancellationRequested) { }
            catch (Exception ex) { if (IsLoaded) ThemedMessageBox.Show(UserError.Text(ex), LanguageService.T("Sys_ErrorTitle"), MessageBoxButton.OK, MessageBoxImage.Warning); }
            finally
            {
                _frameActive = false;
                _cpuWork = null;
                BtnCpuBenchmark.IsEnabled = BtnStartBenchmark.IsEnabled = true;
                BtnCpuExport.IsEnabled = _cpuCurrent != null;
                BtnExportBenchmark.IsEnabled = _benchmarkReport != null;
                RefreshFrameActions();
            }
        }

        private void BtnGpuCancel_Click(object sender, RoutedEventArgs e)
        {
            if (_gpuActive) _cpuWork?.Cancel();
        }

        private void SetGpuBusy(bool busy)
        {
            _gpuActive = busy;
            BtnCpuBenchmark.IsEnabled = BtnStartBenchmark.IsEnabled = !busy;
            BtnCpuExport.IsEnabled = !busy && _cpuCurrent != null;
            BtnExportBenchmark.IsEnabled = !busy && _benchmarkReport != null;
            RefreshFrameActions();
        }

        private async void BtnGpuRefresh_Click(object sender, RoutedEventArgs e)
        {
            if (_cpuWork != null || _benchmarkWork != null || _benchmarkExport != null || !IsLoaded || !IsVisible) return;
            using var work = new System.Threading.CancellationTokenSource();
            _cpuWork = work;
            SetGpuBusy(true);
            CmbGpuAdapter.ItemsSource = null;
            TxtGpuBenchmark.Text = LanguageService.T("Sys_LoadingEllipsis");
            try
            {
                var adapters = await GearWinCore.RunAsync(CoreWork.HardwareScan,
                    () => System.Threading.Tasks.Task.Run(GpuAdapterService.ReadBenchmarkAdapters, work.Token), ct: work.Token);
                work.Token.ThrowIfCancellationRequested();
                if (!IsLoaded || !IsVisible) return;
                _gpuHistory.Retain(adapters);
                CmbGpuAdapter.ItemsSource = adapters;
                CmbGpuAdapter.SelectedIndex = adapters.Count == 1 ? 0 : -1;
                TxtGpuBenchmark.Text = adapters.Count == 0 ? LanguageService.T("GpuBench_AdapterRequired")
                    : adapters.Count > 1 ? LanguageService.T("GpuBench_Select") : "";
            }
            catch (OperationCanceledException) when (work.IsCancellationRequested)
            { if (IsLoaded) TxtGpuBenchmark.Text = LanguageService.T("Err_Cancelled"); }
            catch (Exception ex) { if (IsLoaded) TxtGpuBenchmark.Text = UserError.Text(ex); }
            finally { _cpuWork = null; SetGpuBusy(false); }
        }

        private async void BtnGpuBenchmark_Click(object sender, RoutedEventArgs e)
        {
            if (_cpuWork != null || _benchmarkWork != null || _benchmarkExport != null || !IsLoaded || !IsVisible ||
                CmbGpuAdapter.SelectedItem is not DxgiAdapter selected) return;
            if (ThemedMessageBox.Show(selected.Description + "\n\n" + LanguageService.T("GpuBench_Description") + "\n\n" + LanguageService.T("DryRun_Footer"),
                    LanguageService.T("GpuBench_Title"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            if (_cpuWork != null || _benchmarkWork != null || _benchmarkExport != null || !IsLoaded || !IsVisible ||
                !Equals(CmbGpuAdapter.SelectedItem, selected)) return;
            using var work = new System.Threading.CancellationTokenSource();
            _cpuWork = work;
            _gpuCurrent = _gpuPrevious = null;
            SetGpuBusy(true);
            BarGpuBenchmark.Value = 0;
            ClearBenchmarkVisual(GpuBenchmarkVisual);
            TxtGpuBenchmark.Text = LanguageService.T("Core_Benchmark");
            using var activity = StatusService.BeginKeyScope("GpuBench_Title");
            try
            {
                var progress = new Progress<int>(n =>
                {
                    if (ReferenceEquals(_cpuWork, work) && !work.IsCancellationRequested && IsLoaded)
                        BarGpuBenchmark.Value = Math.Min(GpuBufferBenchmark.Blocks - 1, n);
                });
                var result = await GpuBufferBenchmark.RunAsync(selected, progress, work.Token);
                work.Token.ThrowIfCancellationRequested();
                if (!IsLoaded || !IsVisible) { activity.EndKey("Err_Cancelled"); return; }
                _gpuCurrent = result;
                var prior = _gpuHistory.Record(result);
                var delta = GpuBufferBenchmark.Compare(prior, result);
                _gpuPrevious = delta.HasValue ? prior : null;
                BarGpuBenchmark.Value = GpuBufferBenchmark.Blocks;
                TxtGpuBenchmark.Text = string.Format(LanguageService.T("GpuBench_Result"), result.Adapter.Description,
                    result.MiBps, result.Seconds, result.HighestC);
                if (result.Valid)
                {
                    ShowBenchmarkMetrics(GpuBenchmarkVisual, (result.MiBps.ToString("N1"), "MiB/s"),
                        (result.Seconds.ToString("N3"), "s"), (result.HighestC.ToString(), "max °C"));
                    if (delta.HasValue && prior != null)
                        AppendBenchmarkBars(GpuBenchmarkVisual, "MiB/s", (BenchmarkTimestamp(prior.CapturedAtUtc), prior.MiBps),
                            (BenchmarkTimestamp(result.CapturedAtUtc), result.MiBps));
                }
                if (delta.HasValue)
                    TxtGpuBenchmark.Text += "\n" + $"{prior!.CapturedAtUtc.ToLocalTime():g}: {prior.MiBps:N1} → {result.MiBps:N1} MiB/s ({delta.Value:+0.0;-0.0;0.0}%)";
                activity.EndKey("Sys_Completed");
            }
            catch (OperationCanceledException) when (work.IsCancellationRequested)
            { activity.EndKey("Err_Cancelled"); if (IsLoaded) TxtGpuBenchmark.Text = LanguageService.T("Err_Cancelled"); }
            catch (Exception ex) { activity.EndParts(UserError.StatusParts(ex)); if (IsLoaded) TxtGpuBenchmark.Text = UserError.Text(ex); }
            finally { _cpuWork = null; SetGpuBusy(false); }
        }

        private async void BtnGpuExport_Click(object sender, RoutedEventArgs e)
        {
            if (_cpuWork != null || _benchmarkWork != null || _benchmarkExport != null || _gpuCurrent is not { } current || !IsLoaded) return;
            var previous = _gpuPrevious;
            using var work = new System.Threading.CancellationTokenSource();
            _cpuWork = work;
            SetGpuBusy(true);
            try
            {
                var picker = new Microsoft.Win32.SaveFileDialog
                {
                    Filter = "JSON (*.json)|*.json", DefaultExt = ".json",
                    FileName = "GearWin-gpu-readback-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".json"
                };
                if (picker.ShowDialog() != true || !IsLoaded || work.IsCancellationRequested) return;
                await System.Threading.Tasks.Task.Run(() => GpuBufferBenchmark.Export(picker.FileName, current, previous, work.Token), work.Token);
                if (IsLoaded) ThemedMessageBox.Show(LanguageService.T("Adv_Completed"), LanguageService.T("Drill_Export"), MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (OperationCanceledException) when (work.IsCancellationRequested) { }
            catch (Exception ex) { if (IsLoaded) ThemedMessageBox.Show(UserError.Text(ex), LanguageService.T("Sys_ErrorTitle"), MessageBoxButton.OK, MessageBoxImage.Warning); }
            finally { _cpuWork = null; SetGpuBusy(false); }
        }

        private void BtnCpuCancel_Click(object sender, RoutedEventArgs e) => _cpuWork?.Cancel();

        private async void BtnCpuBenchmark_Click(object sender, RoutedEventArgs e)
        {
            if (_cpuWork != null || _benchmarkWork != null || _benchmarkExport != null) return;
            if (ThemedMessageBox.Show(LanguageService.T("CpuBench_Description") + "\n\n" + LanguageService.T("DryRun_Footer"),
                LanguageService.T("CpuBench_Title"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            if (!IsLoaded || _cpuWork != null || _benchmarkWork != null || _benchmarkExport != null) return;
            using var work = new System.Threading.CancellationTokenSource();
            _cpuWork = work;
            RefreshFrameActions();
            var prior = _cpuCurrent;
            _cpuCurrent = _cpuPrevious = null;
            BtnCpuBenchmark.IsEnabled = BtnCpuExport.IsEnabled = false;
            BtnCpuCancel.IsEnabled = true;
            BarCpuBenchmark.Value = 0;
            ClearBenchmarkVisual(CpuBenchmarkVisual);
            TxtCpuBenchmark.Text = LanguageService.T("Core_Benchmark");
            using var activity = StatusService.BeginKeyScope("CpuBench_Title");
            try
            {
                var progress = new Progress<int>(n =>
                {
                    if (ReferenceEquals(_cpuWork, work) && !work.IsCancellationRequested && IsLoaded)
                        BarCpuBenchmark.Value = Math.Min(127, n);
                });
                var result = await CpuBenchmarkService.RunAsync(progress, work.Token);
                work.Token.ThrowIfCancellationRequested();
                if (!IsLoaded) { activity.EndKey("Err_Cancelled"); return; }
                var history = await System.Threading.Tasks.Task.Run(() => CpuBenchmarkHistory.Record(result, work.Token), work.Token);
                work.Token.ThrowIfCancellationRequested();
                if (!IsLoaded) { activity.EndKey("Err_Cancelled"); return; }
                prior = history.Previous ?? prior;
                _cpuCurrent = result;
                var delta = CpuBenchmarkService.Compare(prior, result);
                _cpuPrevious = delta.HasValue ? prior : null;
                BarCpuBenchmark.Value = 128;
                TxtCpuBenchmark.Text = $"{result.MiBps:N1} MiB/s · {result.Seconds:N3} s\n" +
                    string.Format(LanguageService.T("Benchmark_ThermalCoverage"), result.ThermalChecks, result.ThermalChecks, result.HighestC + " °C");
                if (result.Valid)
                {
                    ShowBenchmarkMetrics(CpuBenchmarkVisual, (result.MiBps.ToString("N1"), "MiB/s"),
                        (result.Seconds.ToString("N3"), "s"), (result.HighestC.ToString(), "max °C"));
                    if (delta.HasValue && prior != null)
                        AppendBenchmarkBars(CpuBenchmarkVisual, "MiB/s", (BenchmarkTimestamp(prior.CapturedAtUtc), prior.MiBps),
                            (BenchmarkTimestamp(result.CapturedAtUtc), result.MiBps));
                }
                if (delta.HasValue)
                    TxtCpuBenchmark.Text += "\n" + $"{prior!.CapturedAtUtc.ToLocalTime():g}: {prior.MiBps:N1} → {result.MiBps:N1} MiB/s ({delta.Value:+0.0;-0.0;0.0}%)";
                TxtCpuBenchmark.Text += "\n" + LanguageService.T(history.Saved ? "Benchmark_HistorySaved" : "Benchmark_HistoryUnavailable");
                if (_cpuPrevious?.Archived == true)
                    TxtCpuBenchmark.Text += "\n" + LanguageService.T("CpuBench_ProfileComparison");
                activity.EndKey("Sys_Completed");
            }
            catch (OperationCanceledException) { activity.EndKey("Err_Cancelled"); TxtCpuBenchmark.Text = LanguageService.T("Err_Cancelled"); }
            catch (Exception ex) { activity.EndParts(UserError.StatusParts(ex)); TxtCpuBenchmark.Text = UserError.Text(ex); }
            finally
            {
                _cpuWork = null;
                BtnCpuBenchmark.IsEnabled = true;
                BtnCpuCancel.IsEnabled = false;
                BtnCpuExport.IsEnabled = _cpuCurrent != null;
                RefreshFrameActions();
            }
        }

        private async void BtnCpuExport_Click(object sender, RoutedEventArgs e)
        {
            if (_cpuWork != null || _benchmarkWork != null || _benchmarkExport != null || _cpuCurrent is not { } current) return;
            var previous = _cpuPrevious;
            using var work = new System.Threading.CancellationTokenSource();
            _cpuWork = work;
            RefreshFrameActions();
            BtnCpuBenchmark.IsEnabled = BtnCpuExport.IsEnabled = false;
            try
            {
                var picker = new Microsoft.Win32.SaveFileDialog
                {
                    Filter = "JSON (*.json)|*.json", DefaultExt = ".json",
                    FileName = "GearWin-cpu-benchmark-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".json"
                };
                if (picker.ShowDialog() != true || !IsLoaded || work.IsCancellationRequested) return;
                await System.Threading.Tasks.Task.Run(() => CpuBenchmarkService.Export(picker.FileName, current, previous, work.Token), work.Token);
                if (IsLoaded) ThemedMessageBox.Show(LanguageService.T("Adv_Completed"), LanguageService.T("Drill_Export"), MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (OperationCanceledException) when (work.IsCancellationRequested) { }
            catch (Exception ex) { if (IsLoaded) ThemedMessageBox.Show(UserError.Text(ex), LanguageService.T("Sys_ErrorTitle"), MessageBoxButton.OK, MessageBoxImage.Warning); }
            finally { _cpuWork = null; BtnCpuBenchmark.IsEnabled = true; BtnCpuExport.IsEnabled = _cpuCurrent != null; RefreshFrameActions(); }
        }

        private void BtnCancelBenchmark_Click(object sender, RoutedEventArgs e)
        {
            _benchmarkWork?.Cancel();
            BtnCancelBenchmark.IsEnabled = false;
        }

        private async void BtnStartBenchmark_Click(object sender, RoutedEventArgs e)
        {
            if (_cpuWork != null || _benchmarkWork != null || _benchmarkExport != null || CmbBenchmarkDrive.SelectedItem is not string drive) return;
            _benchmarkReport = null;
            BtnExportBenchmark.IsEnabled = false;
            using var work = new System.Threading.CancellationTokenSource();
            _benchmarkWork = work;
            RefreshFrameActions();
            BtnStartBenchmark.IsEnabled = CmbBenchmarkDrive.IsEnabled = false;
            BtnCancelBenchmark.IsEnabled = true;
            ClearBenchmarkVisual(DiskBenchmarkVisual);
            TxtBenchWrite.Text = "—"; TxtBenchRead.Text = "—";
            BarBenchmark.Value = 0;
            BarBenchmark.IsIndeterminate = true;
            TxtBenchmarkPhase.Text = LanguageService.T("System_Benchmark");
            TxtBenchmarkBytes.Text = "";
            using var busy = StatusService.BeginPartsScope(StatusService.Part.Key("Sys_BenchmarkRunningPrefix"), StatusService.Part.Literal(drive), StatusService.Part.Literal("..."));
            var progress = new Progress<BenchmarkProgress>(p =>
            {
                if (!ReferenceEquals(_benchmarkWork, work) || work.IsCancellationRequested || !IsLoaded) return;
                BarBenchmark.IsIndeterminate = p.Phase == BenchmarkPhase.Flush;
                BarBenchmark.Value = Math.Min(99.9, p.Percent);
                TxtBenchmarkPhase.Text = LanguageService.T(p.Phase == BenchmarkPhase.Read ? "System_Read" : "System_Write");
                TxtBenchmarkBytes.Text = $"{p.Bytes / 1048576d:N0} / {p.Total / 1048576d:N0} MiB";
            });
            try
            {
                var result = await SystemService.RunBenchmarkAsync(drive, progress, work.Token);
                work.Token.ThrowIfCancellationRequested();
                if (!IsLoaded || !Equals(CmbBenchmarkDrive.SelectedItem, drive))
                { busy.EndKey("Err_Cancelled"); return; }
                if (result.Error != null)
                {
                    TxtBenchmarkPhase.Text = LanguageService.T("Err_Disk");
                    busy.EndKey("Err_Disk");
                    if (IsLoaded) ThemedMessageBox.Show(result.Error, LanguageService.T("Sys_ErrorTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                var history = await System.Threading.Tasks.Task.Run(() =>
                    BenchmarkHistoryService.Record(result, work.Token), work.Token);
                var previous = history.Previous;
                if (!history.Saved && BenchmarkComparison.Compare(_previousBenchmark, result) != null)
                    previous = _previousBenchmark;
                work.Token.ThrowIfCancellationRequested();
                if (!IsLoaded || !Equals(CmbBenchmarkDrive.SelectedItem, drive))
                { busy.EndKey("Err_Cancelled"); return; }
                var delta = BenchmarkComparison.Compare(previous, result);
                _benchmarkReport = BenchmarkReport.Create(result, previous, history.Saved, history.VolumeHistory);
                TxtBenchWrite.Text = $"{result.WriteMbps} MiB/s";
                TxtBenchRead.Text = $"{result.ReadMbps} MiB/s";
                BarBenchmark.Value = 100;
                if (BenchmarkComparison.IsComparable(result)) _previousBenchmark = result;
                if (delta != null && previous != null && IsLoaded)
                {
                    var writeLabel = LanguageService.T("System_Write");
                    var readLabel = LanguageService.T("System_Read");
                    var earlier = BenchmarkTimestamp(previous.CapturedAtUtc);
                    var current = BenchmarkTimestamp(result.CapturedAtUtc);
                    AppendBenchmarkBars(DiskBenchmarkVisual, "MiB/s",
                        ($"{writeLabel} · {earlier}", previous.WriteMbps),
                        ($"{writeLabel} · {current}", result.WriteMbps),
                        ($"{readLabel} · {earlier}", previous.ReadMbps),
                        ($"{readLabel} · {current}", result.ReadMbps));
                }
                TxtBenchmarkPhase.Text = LanguageService.T("Sys_Completed") + "\n" +
                    (delta != null && previous != null
                        ? string.Format(LanguageService.T("Benchmark_PreviousComparison"),
                            previous.CapturedAtUtc.ToLocalTime().ToString("g"),
                            previous.WriteMbps, result.WriteMbps, delta.WritePercent,
                            previous.ReadMbps, result.ReadMbps, delta.ReadPercent)
                        : LanguageService.T("Benchmark_NoHistoryComparison")) + "\n" +
                    LanguageService.T(history.Saved ? "Benchmark_HistorySaved" : "Benchmark_HistoryUnavailable");
                if (result.Thermal is { } thermal)
                    TxtBenchmarkPhase.Text += "\n" + string.Format(LanguageService.T("Benchmark_ThermalCoverage"),
                        thermal.Known, thermal.Checks, thermal.HighestC is int highest ? highest + " °C" : "—");
                busy.EndLabeledKey("System_Benchmark", true, ": ", "Sys_Completed");
            }
            catch (OperationCanceledException)
            {
                TxtBenchmarkPhase.Text = LanguageService.T("Err_Cancelled");
                busy.EndKey("Err_Cancelled");
            }
            catch (Exception ex)
            {
                busy.EndParts(UserError.StatusParts(ex));
                TxtBenchmarkPhase.Text = UserError.Text(ex);
                if (IsLoaded) ThemedMessageBox.Show(UserError.Text(ex), LanguageService.T("Sys_ErrorTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally
            {
                _benchmarkWork = null;
                BarBenchmark.IsIndeterminate = false;
                BtnStartBenchmark.IsEnabled = CmbBenchmarkDrive.IsEnabled = true;
                BtnCancelBenchmark.IsEnabled = false;
                BtnExportBenchmark.IsEnabled = _benchmarkReport != null;
                RefreshFrameActions();
            }
        }

        private async void BtnExportBenchmark_Click(object sender, RoutedEventArgs e)
        {
            if (_cpuWork != null || _benchmarkReport is not { } report || _benchmarkWork != null || _benchmarkExport != null) return;
            using var export = new System.Threading.CancellationTokenSource();
            _benchmarkExport = export;
            RefreshFrameActions();
            BtnExportBenchmark.IsEnabled = BtnStartBenchmark.IsEnabled = CmbBenchmarkDrive.IsEnabled = false;
            try
            {
                var picker = new Microsoft.Win32.SaveFileDialog
                {
                    Filter = "JSON (*.json)|*.json", DefaultExt = ".json",
                    FileName = "GearWin-benchmark-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".json"
                };
                if (picker.ShowDialog() != true || !IsLoaded || export.IsCancellationRequested ||
                    !ReferenceEquals(_benchmarkReport, report)) return;
                using var activity = StatusService.BeginKeyScope("Drill_Export");
                try
                {
                    await System.Threading.Tasks.Task.Run(() => report.Save(picker.FileName, export.Token), export.Token);
                    activity.EndKey("Adv_Completed");
                    if (IsLoaded && ReferenceEquals(_benchmarkReport, report))
                        ThemedMessageBox.Show(LanguageService.T("Adv_Completed"), LanguageService.T("Drill_Export"),
                            MessageBoxButton.OK, MessageBoxImage.Information);
                }
                catch (OperationCanceledException) when (export.IsCancellationRequested) { activity.EndKey("Err_Cancelled"); }
                catch (Exception ex)
                {
                    activity.EndParts(UserError.StatusParts(ex));
                    if (IsLoaded) ThemedMessageBox.Show(UserError.Text(ex), LanguageService.T("Sys_ErrorTitle"),
                        MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
            finally
            {
                _benchmarkExport = null;
                BtnStartBenchmark.IsEnabled = CmbBenchmarkDrive.IsEnabled = true;
                BtnExportBenchmark.IsEnabled = _benchmarkReport != null;
                RefreshFrameActions();
            }
        }

        private void LoadWhenVisible(FrameworkElement element, Func<System.Threading.Tasks.Task> load)
        {
            bool loaded = false, running = false;
            async System.Threading.Tasks.Task TryLoad()
            {
                if (loaded || running || !IsLoaded || !element.IsVisible) return;
                running = true;
                try { await load(); loaded = element.IsVisible && IsLoaded; }
                catch (Exception ex) { System.Diagnostics.Trace.TraceWarning("Power tools load: " + ex.GetType().Name); }
                finally { running = false; }
            }
            Loaded += (_, _) => { _ = TryLoad(); };
            element.IsVisibleChanged += (_, e) => { if (e.NewValue is true) _ = TryLoad(); };
        }

        public PowerToolsCards()
        {
            InitializeComponent();
            Unloaded += (_, _) => { _benchmarkWork?.Cancel(); _benchmarkExport?.Cancel(); _cpuWork?.Cancel(); };
            IsVisibleChanged += (_, e) => { if (e.NewValue is false) _cpuWork?.Cancel(); };
            CmbBenchmarkDrive.SelectionChanged += (_, _) =>
            {
                _benchmarkReport = null;
                BtnExportBenchmark.IsEnabled = false;
                _benchmarkWork?.Cancel();
                _benchmarkExport?.Cancel();
                ClearBenchmarkVisual(DiskBenchmarkVisual);
                TxtBenchWrite.Text = TxtBenchRead.Text = "—";
                TxtBenchmarkPhase.Text = TxtBenchmarkBytes.Text = "";
                BarBenchmark.IsIndeterminate = false;
                BarBenchmark.Value = 0;
            };
            CmbGpuAdapter.SelectionChanged += (_, _) =>
            {
                if (_gpuCurrent?.Adapter != CmbGpuAdapter.SelectedItem as DxgiAdapter)
                {
                    _gpuCurrent = _gpuPrevious = null;
                    ClearBenchmarkVisual(GpuBenchmarkVisual);
                    BarGpuBenchmark.Value = 0;
                    TxtGpuBenchmark.Text = "";
                }
                RefreshFrameActions();
            };
            RefreshFrameActions();
            TxtVaultSafetyDescription.Text = LanguageService.T("Vault_SafetyDescription");
            BtnLockFolder.Content = LanguageService.T("Vault_EncryptCopy");
            ListStartup.ItemsSource = _startup;
            ListServices.ItemsSource = _services;
            // TabLayout collapses unselected nested cards before this view is
            // loaded. Do not query their native data merely to construct a page.
            LoadWhenVisible(CmbBenchmarkDrive, LoadBenchmarkDrivesAsync);
            LoadWhenVisible(ListStartup, LoadStartupAsync);
            LoadWhenVisible(ListServices, LoadServicesAsync);
            LoadWhenVisible(TxtPageFileStatus, ShowPageFileStatusAsync);
        }
    }
}
