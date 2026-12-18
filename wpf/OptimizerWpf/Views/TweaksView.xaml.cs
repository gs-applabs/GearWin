using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using Microsoft.Win32;
using OptimizerWpf.Services;

namespace OptimizerWpf.Views
{
    public partial class TweaksView : UserControl
    {
        private void NestedScroll_PreviewMouseWheel(object sender, System.Windows.Input.MouseWheelEventArgs e) => NestedScrollHelper.Forward(sender, e);

        private readonly ObservableCollection<CustomContextMenuItem> _customMenuItems = new();

        public TweaksView()
        {
            InitializeComponent();
            ListMainTweaks.ItemsSource = TweakRowVm.CreateDeferred(TweakService.AllMainTweaks(), "Main", startDetection: false);
            ListAiTweaks.ItemsSource = TweakRowVm.CreateDeferred(TweakService.AiCopilotTweaksSimple(), "Ai", startDetection: false);
            ListPerfTweaks.ItemsSource = TweakRowVm.CreateDeferred(TweakService.PerfTweaksSimple(), "Perf", startDetection: false);
            ListLighterWindows.ItemsSource = TweakRowVm.CreateDeferred(TweakService.LighterWindowsTweaksSimple(), "Lighter", startDetection: false);
            ListCustomMenu.ItemsSource = _customMenuItems;
            // Do not query shell registry/journal or named-profile storage while constructing a view.
            CardShellMenu.IsEnabled = false;
            ToggleTakeOwnership.IsChecked = null;
            TogglePSHere.IsChecked = null;
            CardShellMenu.IsVisibleChanged += (_, e) => { if (e.NewValue is true && IsLoaded) StartShellInventory(); };
            ListNamedProfiles.IsVisibleChanged += (_, e) => { if (e.NewValue is true && IsLoaded) StartNamedProfileInventory(); };
            Loaded += (_, _) =>
            {
                if (_detectionLifetime != null) return;
                _detectionLifetime = new System.Threading.CancellationTokenSource();
                StartVisibleDetection();
                StartShellInventory();
                StartNamedProfileInventory();
            };
            foreach (var list in new[] { ListMainTweaks, ListAiTweaks, ListPerfTweaks, ListLighterWindows })
                list.IsVisibleChanged += (_, _) => { if (IsLoaded) StartVisibleDetection(); };
            Unloaded += (_, _) =>
            {
                var lifetime = _detectionLifetime;
                _detectionLifetime = null;
                _shellInventoryLifetime = null;
                _profileInventoryLifetime = null;
                CardShellMenu.IsEnabled = false;
                _visibleDetectionRows = Array.Empty<TweakRowVm>();
                _visibleDetection?.Cancel();
                if (lifetime != null) { lifetime.Cancel(); lifetime.Dispose(); }
            };
        }

        private System.Threading.CancellationTokenSource? _detectionLifetime;
        private System.Threading.CancellationTokenSource? _shellInventoryLifetime;
        private System.Threading.CancellationTokenSource? _profileInventoryLifetime;

        private void StartShellInventory()
        {
            if (_detectionLifetime is not { IsCancellationRequested: false } lifetime ||
                !CardShellMenu.IsVisible || ReferenceEquals(_shellInventoryLifetime, lifetime)) return;
            _shellInventoryLifetime = lifetime;
            _ = ReadShellInventoryAsync(lifetime);
        }

        private async System.Threading.Tasks.Task ReadShellInventoryAsync(System.Threading.CancellationTokenSource lifetime)
        {
            var token = lifetime.Token;
            CardShellMenu.IsEnabled = false;
            try
            {
                var result = await GearWinCore.RunAsync(CoreWork.Diagnostics,
                    () => System.Threading.Tasks.Task.Run(() =>
                    {
                        token.ThrowIfCancellationRequested();
                        var own = TweakService.IsTakeOwnershipInstalled();
                        token.ThrowIfCancellationRequested();
                        var ps = TweakService.IsOpenPowerShellHereInstalled();
                        token.ThrowIfCancellationRequested();
                        return (Own: own, Ps: ps, Items: CustomContextMenuService.Load(),
                            Legacy: CustomContextMenuService.HasLegacyEntries);
                    }, token), ct: token);
                if (token.IsCancellationRequested || !IsLoaded || !ReferenceEquals(_detectionLifetime, lifetime)) return;
                if (!CardShellMenu.IsVisible) { _shellInventoryLifetime = null; return; }
                ToggleTakeOwnership.IsChecked = result.Own;
                TogglePSHere.IsChecked = result.Ps;
                _customMenuItems.Clear();
                foreach (var item in result.Items) _customMenuItems.Add(item);
                ListCustomMenu.ToolTip = result.Legacy
                    ? "Legacy custom menus are preserved, not automatically removed. Review existing entries manually." : null;
                CardShellMenu.IsEnabled = true;
            }
            catch (Exception ex)
            {
                if (ReferenceEquals(_detectionLifetime, lifetime))
                {
                    _shellInventoryLifetime = null;
                    System.Diagnostics.Trace.TraceWarning("Shell inventory: " + ex.GetType().Name);
                }
            }
        }

        private void StartNamedProfileInventory()
        {
            if (_detectionLifetime is not { IsCancellationRequested: false } lifetime ||
                !ListNamedProfiles.IsVisible || ReferenceEquals(_profileInventoryLifetime, lifetime)) return;
            _profileInventoryLifetime = lifetime;
            _ = ReadNamedProfileInventoryAsync(lifetime);
        }

        private async System.Threading.Tasks.Task ReadNamedProfileInventoryAsync(System.Threading.CancellationTokenSource lifetime)
        {
            var token = lifetime.Token;
            try
            {
                using var operation = ProfileOperations.TryEnter();
                if (operation == null) { _profileInventoryLifetime = null; return; }
                var names = await System.Threading.Tasks.Task.Run(NamedProfileService.ListProfiles, token);
                if (!token.IsCancellationRequested && IsLoaded && ReferenceEquals(_detectionLifetime, lifetime))
                {
                    if (ListNamedProfiles.IsVisible) ListNamedProfiles.ItemsSource = names;
                    else _profileInventoryLifetime = null;
                }
            }
            catch (Exception ex)
            {
                if (ReferenceEquals(_detectionLifetime, lifetime)) _profileInventoryLifetime = null;
                System.Diagnostics.Trace.TraceWarning("Named profile inventory: " + ex.GetType().Name);
            }
        }
        private System.Threading.CancellationTokenSource? _visibleDetection;
        private IReadOnlyList<TweakRowVm> _visibleDetectionRows = Array.Empty<TweakRowVm>();

        private void StartVisibleDetection()
        {
            if (_detectionLifetime is not { IsCancellationRequested: false } lifetime) return;
            var rows = new[] { ListMainTweaks, ListAiTweaks, ListPerfTweaks, ListLighterWindows }
                .Where(list => list.IsVisible)
                .SelectMany(list => list.ItemsSource is IEnumerable<TweakRowVm> items ? items : Enumerable.Empty<TweakRowVm>())
                .ToList();
            if (_visibleDetectionRows.SequenceEqual(rows)) return;
            _visibleDetectionRows = rows;
            _visibleDetection?.Cancel();
            if (rows.Count == 0) return;
            var batch = System.Threading.CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            _visibleDetection = batch;
            _ = RunVisibleDetectionAsync(rows, batch);
        }

        private async System.Threading.Tasks.Task RunVisibleDetectionAsync(IReadOnlyList<TweakRowVm> rows,
            System.Threading.CancellationTokenSource batch)
        {
            try { await TweakRowVm.DetectAllAsync(rows, batch.Token); }
            finally
            {
                if (ReferenceEquals(_visibleDetection, batch)) _visibleDetection = null;
                batch.Dispose();
            }
        }

        // ΝΕΟ - roadmap "Αναζήτηση μέσα στη λίστα" - φιλτράρει και τις 4 λίστες tweaks ταυτόχρονα μέσω
        // CollectionView.Filter πάνω στο ήδη υπάρχον ItemsSource (χωρίς αλλαγή του underlying δεδομένου).
        private void TxtTweaksSearch_TextChanged(object sender, TextChangedEventArgs e)
        {
            var term = TxtTweaksSearch.Text.Trim();
            foreach (var ic in new[] { ListMainTweaks, ListAiTweaks, ListPerfTweaks, ListLighterWindows })
            {
                var view = CollectionViewSource.GetDefaultView(ic.ItemsSource);
                if (view == null) continue;
                view.Filter = string.IsNullOrEmpty(term) ? null : o =>
                    o is TweakRowVm row &&
                    (row.Tweak.Label.Contains(term, System.StringComparison.CurrentCultureIgnoreCase) ||
                     row.Tweak.Description.Contains(term, System.StringComparison.CurrentCultureIgnoreCase));
            }
        }

        private async void ToggleTweak_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not ToggleButton { Tag: TweakRowVm row } button) return;
            button.IsEnabled = false;
            // Μια εξαίρεση (π.χ. μπλοκάρισμα registry από πολιτική/antivirus) άφηνε τον διακόπτη να δείχνει κατάσταση που
            // ΔΕΝ εφαρμόστηκε και έσκαγε στον global handler. Επαναφέρουμε τον διακόπτη και ενημερώνουμε τον χρήστη.
            try
            {
                if (row.Tweak.Id == "Hibernate" && !row.IsOn &&
                    ThemedMessageBox.Show(row.Tweak.Description, LanguageService.T("Tweaks_ConfirmTitle"),
                        MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                {
                    row.IsOn = true;
                    return;
                }
                var desired = row.IsOn;
                await StatusService.RunOwnedAsync("Core_TweakChange", async () =>
                {
                    await row.ApplyRequestedAsync(desired, allowHibernateOff: true);
                    return row.HasKnownState && row.IsOn == desired;
                });
            }
            catch (Exception ex)
            {
                // A grouped operation may have partially applied. Read the
                // actual state instead of claiming the opposite succeeded.
                try { row.IsOn = await System.Threading.Tasks.Task.Run(() => row.Tweak.DetectState?.Invoke()) ?? !row.IsOn; }
                catch { row.IsOn = !row.IsOn; }
                ThemedMessageBox.Show(LanguageService.T("Net_ChangeFailed") + "\n" + UserError.Text(ex), LanguageService.T("Net_ErrorTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally { button.IsEnabled = true; }
        }

        // ΝΕΟ - roadmap "Καρφιτσωμένες συντομεύσεις" - καρφίτσωμα/ξεκαρφίτσωμα ενός tweak για γρήγορη
        // πρόσβαση από την Αρχική (βλ. HomeView.xaml.cs's LoadPinnedTweaks).
        private void BtnPinTweak_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button { Tag: TweakRowVm row }) return;
            row.IsPinned = !row.IsPinned;
            var pins = AppSettingsService.Current.PinnedTweakKeys;
            if (row.IsPinned) { if (!pins.Contains(row.PinKey)) pins.Add(row.PinKey); }
            else { pins.Remove(row.PinKey); pins.Remove(row.LegacyPinKey); }
            AppSettingsService.Save();
        }

        private void BtnDeviceEncryption_Click(object sender, RoutedEventArgs e) => TweakService.OpenDeviceEncryptionSettings();

        // ΝΕΟ - roadmap "διαχείριση κλειδιών ανάκτησης BitLocker" - καθαρά ενημερωτικό (βλ.
        // BitLockerKeyService) - καμία αλλαγή στην ίδια την κρυπτογράφηση εδώ.
        private async void BtnBitLockerKeys_Click(object sender, RoutedEventArgs e)
        {
            BtnBitLockerKeys.IsEnabled = false;
            TxtBitLockerStatus.Visibility = Visibility.Visible;
            TxtBitLockerStatus.Text = LanguageService.T("BitLocker_Scanning");
            using var activity = StatusService.BeginKeyScope("BitLocker_Scanning");
            try
            {
                var drives = await BitLockerKeyService.GetDrivesAsync();
                ListBitLockerDrives.ItemsSource = drives;
                TxtBitLockerStatus.Text = drives.Count == 0
                    ? LanguageService.T("BitLocker_NoneFound")
                    : "";
                TxtBitLockerStatus.Visibility = drives.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
                activity.EndKey(drives.Count == 0 ? "BitLocker_NoneFound" : drives.Any(d => d.ProtectionStatus == "Unknown") ? "Sys_DiagnosticIncomplete" : "Sys_Completed");
            }
            catch (Exception)
            {
                activity.EndKey("Opt_ScanFailed");
                TxtBitLockerStatus.Text = LanguageService.T("Opt_ScanFailed");
                TxtBitLockerStatus.Visibility = Visibility.Visible;
            }
            finally
            {
                BtnBitLockerKeys.IsEnabled = true;
            }
        }

        private void BtnOpenIndexing_Click(object sender, RoutedEventArgs e) => TweakService.OpenIndexingOptions();

        private async void BtnLowResourceProfile_Click(object sender, RoutedEventArgs e)
        {
            if (ThemedMessageBox.Show(LanguageService.T("Tweaks_LowResourceConfirm"),
                    LanguageService.T("Tweaks_ConfirmTitle"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            if (sender is not Button button) return;
            button.IsEnabled = false;
            try
            {
                await StatusService.RunOwnedAsync("Core_TweakChange", async () =>
                {
                    await GearWinCore.RunAsync(CoreWork.TweakChange, () => System.Threading.Tasks.Task.Run(TweakService.ApplyLowResourceProfile));
                    return true;
                });
            }
            catch (Exception ex)
            {
                ThemedMessageBox.Show(UserError.Text(ex), LanguageService.T("Tweaks_ConfirmTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally
            {
                ListLighterWindows.ItemsSource = TweakRowVm.CreateDeferred(TweakService.LighterWindowsTweaksSimple(), "Lighter", startDetection: false);
                StartVisibleDetection();
                button.IsEnabled = true;
            }
        }

        private async void ToggleTakeOwnership_Click(object sender, RoutedEventArgs e) =>
            await ApplyShellToggleAsync(ToggleTakeOwnership, TweakService.InstallTakeOwnership,
                TweakService.RemoveTakeOwnership, TweakService.IsTakeOwnershipInstalled);

        private async void TogglePSHere_Click(object sender, RoutedEventArgs e) =>
            await ApplyShellToggleAsync(TogglePSHere, TweakService.InstallOpenPowerShellHere,
                TweakService.RemoveOpenPowerShellHere, TweakService.IsOpenPowerShellHereInstalled);

        private async System.Threading.Tasks.Task ApplyShellToggleAsync(ToggleButton button,
            Action install, Action remove, Func<bool> detect)
        {
            bool enabled = button.IsChecked == true;
            button.IsEnabled = false;
            try
            {
                await StatusService.RunOwnedAsync("Core_TweakChange", async () =>
                {
                    await GearWinCore.RunAsync(CoreWork.TweakChange, () => System.Threading.Tasks.Task.Run(enabled ? install : remove));
                    return true;
                });
            }
            catch (Exception ex)
            {
                ThemedMessageBox.Show(UserError.Text(ex), LanguageService.T("Net_ErrorTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally
            {
                try
                {
                    button.IsChecked = await GearWinCore.RunAsync(CoreWork.Diagnostics,
                        () => System.Threading.Tasks.Task.Run(detect));
                    button.IsEnabled = true;
                }
                catch (Exception ex)
                {
                    button.IsChecked = null;
                    System.Diagnostics.Trace.TraceWarning("Shell readback: " + ex.GetType().Name);
                    // Unknown is not OFF: keep this toggle disabled until a fresh view read.
                }
            }
        }

        private void BtnVisualAppearance_Click(object sender, RoutedEventArgs e) => ConfirmAndApplyVisual(1, 1);
        private void BtnVisualPerformance_Click(object sender, RoutedEventArgs e) => ConfirmAndApplyVisual(2, 0);
        private void BtnVisualBalanced_Click(object sender, RoutedEventArgs e) => ConfirmAndApplyVisual(0, 1);

        private async void ConfirmAndApplyVisual(int visualFx, int onOff)
        {
            if (ThemedMessageBox.Show(LanguageService.T("Tweaks_VisualEffectsConfirm"),
                    LanguageService.T("Tweaks_ConfirmTitle"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            try
            {
                await StatusService.RunOwnedAsync("Core_TweakChange", async () =>
                {
                    await GearWinCore.RunAsync(CoreWork.TweakChange, () => System.Threading.Tasks.Task.Run(() =>
                        TweakService.SetVisualEffectsPreset(visualFx, onOff)));
                    return true;
                });
                ThemedMessageBox.Show(LanguageService.T("Tweak_SavedRelogin"), LanguageService.T("Tweaks_ConfirmTitle"),
                    MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                ThemedMessageBox.Show(UserError.Text(ex), LanguageService.T("Net_ErrorTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private async void BtnAddCustomMenuItem_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new AddContextMenuDialog { Owner = Window.GetWindow(this) };
            if (dialog.ShowDialog() != true || sender is not Button button) return;
            button.IsEnabled = false;
            try
            {
                await StatusService.RunOwnedAsync("Core_TweakChange", async () =>
                {
                    await GearWinCore.RunAsync(CoreWork.TweakChange, () => System.Threading.Tasks.Task.Run(() =>
                        CustomContextMenuService.Add(dialog.MenuTextValue, dialog.CommandValue, dialog.ScopeValue)));
                    return true;
                });
            }
            catch (Exception ex)
            {
                ThemedMessageBox.Show(UserError.Text(ex), LanguageService.T("Net_ErrorTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally
            {
                _customMenuItems.Clear();
                foreach (var item in CustomContextMenuService.Load()) _customMenuItems.Add(item);
                button.IsEnabled = true;
            }
        }

        private async void BtnRemoveCustomMenuItem_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button { Tag: CustomContextMenuItem item } button) return;
            button.IsEnabled = false;
            try
            {
                await StatusService.RunOwnedAsync("Core_TweakChange", async () =>
                {
                    await GearWinCore.RunAsync(CoreWork.TweakChange, () => System.Threading.Tasks.Task.Run(() =>
                        CustomContextMenuService.Remove(item)));
                    return true;
                });
                _customMenuItems.Remove(item);
            }
            catch (Exception ex)
            {
                ThemedMessageBox.Show(UserError.Text(ex), LanguageService.T("Net_ErrorTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally { button.IsEnabled = true; }
        }

        // ΝΕΟ - roadmap "Προφίλ tweaks" - αποθήκευση/φόρτωση ενός συνόλου επιλογών ως αρχείο, χρήσιμο
        // για επανάληψη σε νέο υπολογιστή. Κλειδί ανά tweak είναι το ΙΔΙΟ PinKey που χρησιμοποιεί το
        // καρφίτσωμα (βλ. TweakRowVm) - ίδιος γνωστός περιορισμός: εξαρτάται από το τρέχον μεταφρασμένο
        // Label, ένα προφίλ εξαγόμενο σε μία γλώσσα δεν θα ταιριάξει tweaks αν εισαχθεί υπό άλλη γλώσσα.
        private IEnumerable<TweakRowVm> AllTweakRows() =>
            ((IEnumerable<TweakRowVm>)ListMainTweaks.ItemsSource)
            .Concat((IEnumerable<TweakRowVm>)ListAiTweaks.ItemsSource)
            .Concat((IEnumerable<TweakRowVm>)ListPerfTweaks.ItemsSource)
            .Concat((IEnumerable<TweakRowVm>)ListLighterWindows.ItemsSource);

        // ΝΕΟ - roadmap "Εξαγωγή/εισαγωγή ΠΛΗΡΟΥΣ προφίλ ρυθμίσεων": καλύπτει ΚΑΙ θέμα, γλώσσα,
        // πλευρικό μενού, και καρφιτσωμένες συντομεύσεις - εύκολη μεταφορά ΟΛΟΚΛΗΡΗΣ της εμπειρίας
        // χρήστη σε νέο PC, όχι μόνο τα tweaks. ΠΑΝΤΑ γράφει το ΝΕΟ format (με "Tweaks" ως
        // ξεχωριστή ιδιότητα)· η εισαγωγή αναγνωρίζει ΚΑΙ το ΠΑΛΙΟ επίπεδο format (απλό
        // Dictionary&lt;string,bool&gt;, όπως έγραφαν παλιότερες εκδόσεις) ελέγχοντας αν υπάρχει η
        // ιδιότητα "Tweaks" στη ρίζα του JSON - καμία απώλεια συμβατότητας με ήδη εξαγμένα αρχεία.
        // Το FullProfileData μετακινήθηκε στο Services/NamedProfileService.cs ώστε να το
        // ξαναχρησιμοποιεί ΚΑΙ το νέο, ονομασμένο-προφίλ μονοπάτι παρακάτω.
        private static readonly ProfileOperationGate ProfileOperations = new();

        private async System.Threading.Tasks.Task<FullProfileData?> BuildProfileAsync()
        {
            if (_detectionLifetime is not { IsCancellationRequested: false } lifetime) return null;
            var token = lifetime.Token;
            var models = AllTweakRows().Select(r => (r.PinKey, r.Tweak)).ToArray();
            var snapshot = await GearWinCore.RunAsync(CoreWork.Diagnostics,
                () => System.Threading.Tasks.Task.Run(() => ProfileImportPolicy.CaptureTweaks(models, token), token), ct: token);
            token.ThrowIfCancellationRequested();
            if (!IsLoaded || !ReferenceEquals(_detectionLifetime, lifetime)) return null;
            if (snapshot.Unknown > 0 && ThemedMessageBox.Show(string.Format(LanguageService.T("Tweak_UnreadableConfirm"), snapshot.Unknown),
                LanguageService.T("Tweaks_ConfirmTitle"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                return null;
            token.ThrowIfCancellationRequested();
            var settings = AppSettingsService.Current;
            return new FullProfileData
            {
                Tweaks = snapshot.Tweaks,
                ThemeName = settings.ThemeName,
                IsDarkMode = settings.IsDarkMode,
                Language = LanguageService.Current,
                SidebarEnabled = settings.SidebarEnabled,
                SidebarPosition = settings.SidebarPosition,
                MenuMode = settings.MenuMode,
                PinnedTweakKeys = settings.PinnedTweakKeys.ToList(),
            };
        }

        // Επιστρέφει πόσα tweaks πραγματικά άλλαξαν κατάσταση - καλείται ΚΑΙ από το αρχείο-βασισμένο
        // import ΚΑΙ από τη φόρτωση ονομασμένου προφίλ παρακάτω.
        private async System.Threading.Tasks.Task<int> ApplyProfileAsync(FullProfileData full, System.Threading.CancellationToken token)
        {
            var applied = 0;
            int skipped = 0, failed = 0;
            foreach (var row in AllTweakRows().ToList())
            {
                token.ThrowIfCancellationRequested();
                if (!(full.Tweaks.TryGetValue(row.PinKey, out var desired) || full.Tweaks.TryGetValue(row.LegacyPinKey, out desired))) continue;
                if (!ProfileImportPolicy.CanReplay(row.Tweak)) { skipped++; continue; }
                try { if (await row.ApplyRequestedAsync(desired)) applied++; }
                catch (Exception ex) { failed++; System.Diagnostics.Trace.TraceWarning("Profile tweak failed: " + ex.Message); }
            }

            token.ThrowIfCancellationRequested();
            ListMainTweaks.ItemsSource = TweakRowVm.CreateDeferred(TweakService.AllMainTweaks(), "Main", startDetection: false);
            ListAiTweaks.ItemsSource = TweakRowVm.CreateDeferred(TweakService.AiCopilotTweaksSimple(), "Ai", startDetection: false);
            ListPerfTweaks.ItemsSource = TweakRowVm.CreateDeferred(TweakService.PerfTweaksSimple(), "Perf", startDetection: false);
            ListLighterWindows.ItemsSource = TweakRowVm.CreateDeferred(TweakService.LighterWindowsTweaksSimple(), "Lighter", startDetection: false);

            StartVisibleDetection();
            var settings = AppSettingsService.Current;
            if (full.ThemeName != null)
            {
                // ThemeCatalog.All δεν περιλαμβάνει πια τα skins (Microsoft PC Manager/Windows Classic) -
                // AllIncludingSkins εδώ ώστε ένα προφίλ αποθηκευμένο με ενεργό skin να αποκαθίσταται σωστά.
                var pair = ThemeCatalog.AllIncludingSkins.FirstOrDefault(p => p.DisplayName == full.ThemeName) ?? ThemeCatalog.Windows11Fluent;
                ThemeManager.SelectTheme(pair);
            }
            if (full.IsDarkMode.HasValue && full.IsDarkMode.Value != ThemeManager.IsDarkMode) ThemeManager.ToggleLightDark();
            if (full.Language != null) LanguageService.SetLanguage(full.Language);
            if (full.SidebarEnabled.HasValue) settings.SidebarEnabled = full.SidebarEnabled.Value;
            if (full.SidebarPosition != null) settings.SidebarPosition = full.SidebarPosition;
            if (full.MenuMode != null) settings.MenuMode = full.MenuMode;
            if (full.PinnedTweakKeys != null) settings.PinnedTweakKeys = full.PinnedTweakKeys.ToList();
            AppSettingsService.Save();

            if (skipped + failed > 0)
                ThemedMessageBox.Show(string.Format(LanguageService.T("Tweak_ProfilePartiallyApplied"), skipped, failed),
                    LanguageService.T("Tweaks_ConfirmTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
            return applied;
        }

        private async void BtnExportTweakProfile_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button button) return;
            using var operation = ProfileOperations.TryEnter();
            if (operation == null) return;
            var dlg = new SaveFileDialog { Filter = "App Profile (*.json)|*.json", FileName = $"AppProfile_{DateTime.Now:yyyy-MM-dd}.json" };
            if (dlg.ShowDialog() != true) return;
            button.IsEnabled = false;
            try
            {
                var profile = await BuildProfileAsync();
                if (profile == null) return;
                File.WriteAllText(dlg.FileName, JsonSerializer.Serialize(profile, new JsonSerializerOptions { WriteIndented = true }));
                TxtTweakProfileStatus.Text = LanguageService.T("Tweaks_ProfileExportDone");
            }
            catch { if (IsLoaded) TxtTweakProfileStatus.Text = LanguageService.T("Tweaks_ProfileExportFailed"); }
            finally { button.IsEnabled = true; }
        }

        // Μαζική αλλαγή ρυθμίσεων => πρώτα εξασφαλίζουμε πρόσφατο σημείο επαναφοράς (RestoreGuardService).
        // Η αποτυχία ΔΕΝ μπλοκάρει την εισαγωγή - ο χρήστης απλώς ενημερώνεται στο status.
        private async System.Threading.Tasks.Task<bool> EnsureRestorePointAsync()
        {
            TxtTweakProfileStatus.Text = LanguageService.T("Sys_CreatingRestorePoint");
            var result = await RestoreGuardService.EnsureRecentAsync();
            TxtTweakProfileStatus.Text = result switch
            {
                RestoreGuardResult.Created => LanguageService.T("Sys_RestorePointCreated"),
                RestoreGuardResult.Failed => LanguageService.T("Tweak_RestorePointFailedProfile"),
                _ => "",
            };
            return result != RestoreGuardResult.Failed;
        }

        private async System.Threading.Tasks.Task ImportProfileWithRestoreAsync(FullProfileData full)
        {
            if (_detectionLifetime is not { IsCancellationRequested: false } lifetime) return;
            var token = lifetime.Token;
            try
            {
                if (!await EnsureRestorePointAsync()) return;
                token.ThrowIfCancellationRequested();
                var applied = await ApplyProfileAsync(full, token);
                if (IsLoaded) TxtTweakProfileStatus.Text = string.Format(LanguageService.T("Tweaks_ProfileImportDone"), applied);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                // Already committed native changes are not rolled back blindly.
                System.Diagnostics.Trace.TraceWarning("Profile import interrupted; completed changes may remain.");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceWarning("Profile import: " + ex.GetType().Name);
                if (IsLoaded) TxtTweakProfileStatus.Text = LanguageService.T("Tweaks_ProfileImportFailed");
            }
        }

        private async void BtnImportTweakProfile_Click(object sender, RoutedEventArgs e)
        {
            using var operation = ProfileOperations.TryEnter();
            if (operation == null) return;
            var dlg = new OpenFileDialog { Filter = "App Profile (*.json)|*.json" };
            if (dlg.ShowDialog() != true) return;
            if (ThemedMessageBox.Show(LanguageService.T("Tweaks_ProfileImportConfirm"), LanguageService.T("Tweaks_ConfirmTitle"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;

            FullProfileData? full;
            try
            {
                full = ProfileImportPolicy.Read(dlg.FileName);
            }
            catch { ThemedMessageBox.Show(LanguageService.T("Tweaks_ProfileImportFailed"), LanguageService.T("Adv_ErrorTitle"), MessageBoxButton.OK, MessageBoxImage.Warning); return; }
            if (full == null) return;

            await ImportProfileWithRestoreAsync(full);
        }

        // ΝΕΟ - roadmap "Ονομασμένα προφίλ πολλαπλών χρηστών/μηχανημάτων" - βλ. NamedProfileService.
        // Γρηγορότερος δρόμος από το αρχείο-βασισμένο export/import παραπάνω: αποθηκεύει/φορτώνει
        // από ΕΝΑ σταθερό φάκελο με απλή λίστα ονομάτων, χωρίς SaveFileDialog/OpenFileDialog κάθε
        // φορά. Ίδιο FullProfileData schema, πλήρως συμβατό και με τα δύο μονοπάτια.
        private void LoadNamedProfilesList()
        {
            var current = ListNamedProfiles.SelectedItem as string;
            ListNamedProfiles.ItemsSource = NamedProfileService.ListProfiles();
            if (current != null) ListNamedProfiles.SelectedItem = current;
        }

        private async void BtnSaveNamedProfile_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button button) return;
            using var operation = ProfileOperations.TryEnter();
            if (operation == null) return;
            var dlg = new TextInputDialog(LanguageService.T("Tweaks_NamedProfileSaveTitle"), LanguageService.T("Tweaks_NamedProfileSavePrompt")) { Owner = Window.GetWindow(this) };
            if (dlg.ShowDialog() != true) return;

            button.IsEnabled = false;
            try
            {
                var profile = await BuildProfileAsync();
                if (profile == null) return;
                if (NamedProfileService.Save(dlg.Value, profile))
                {
                    LoadNamedProfilesList();
                    ListNamedProfiles.SelectedItem = dlg.Value;
                    TxtTweakProfileStatus.Text = string.Format(LanguageService.T("Tweaks_NamedProfileSaved"), dlg.Value);
                }
                else TxtTweakProfileStatus.Text = LanguageService.T("Tweaks_ProfileExportFailed");
            }
            catch { if (IsLoaded) TxtTweakProfileStatus.Text = LanguageService.T("Tweaks_ProfileExportFailed"); }
            finally { button.IsEnabled = true; }
        }

        private async void BtnTweakPreset_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not System.Windows.Controls.Button { Tag: string key } || TweakPresets.Find(key) is not { } preset) return;
            using var operation = ProfileOperations.TryEnter();
            if (operation == null) return;
            var name = LanguageService.T(preset.NameKey);
            PanelTweakPresets.IsEnabled = false;
            try
            {
                var rows = new[] { ListMainTweaks, ListAiTweaks, ListPerfTweaks, ListLighterWindows }
                    .SelectMany(list => (IEnumerable<TweakRowVm>)list.ItemsSource).Where(row => preset.Ids.Contains(row.Tweak.Id)).ToList();
                var states = await GearWinCore.RunAsync(CoreWork.Diagnostics, () => System.Threading.Tasks.Task.Run(() =>
                    rows.ToDictionary(row => row, row => { try { return row.Tweak.DetectState?.Invoke(); } catch { return null; } })));
                var (pending, _, unknown) = TweakPresets.Plan(preset, rows, row => row.Tweak.Id, row => states[row]);
                if (pending.Count == 0)
                {
                    TxtTweakProfileStatus.Text = string.Format(LanguageService.T("Preset_Result"), LanguageService.T(preset.NameKey), 0, 0, unknown.Count);
                    StatusService.ReportFormatParts("Preset_Result", StatusService.Part.Key(preset.NameKey),
                        StatusService.Part.Literal("0"), StatusService.Part.Literal("0"), StatusService.Part.Literal(unknown.Count.ToString()));
                    return;
                }
                var list = string.Join("\n", pending.Select(row => "• " + row.Tweak.Label + (row.Tweak.RequiresAdmin ? " 🛡" : "")));
                if (ThemedMessageBox.Show(string.Format(LanguageService.T("Preset_Confirm"), name, list), LanguageService.T("Tweaks_ConfirmTitle"),
                        MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                int applied = 0, failed = 0;
                foreach (var row in pending)
                {
                    try { await row.ApplyRequestedAsync(true); applied++; }
                    catch (Exception ex) { System.Diagnostics.Trace.TraceWarning("Preset " + row.Tweak.Id + ": " + ex.Message); failed++; }
                }
                TxtTweakProfileStatus.Text = string.Format(LanguageService.T("Preset_Result"), LanguageService.T(preset.NameKey), applied, failed, unknown.Count);
                StatusService.ReportFormatParts("Preset_Result", StatusService.Part.Key(preset.NameKey),
                    StatusService.Part.Literal(applied.ToString()), StatusService.Part.Literal(failed.ToString()),
                    StatusService.Part.Literal(unknown.Count.ToString()));
            }
            catch (Exception ex) { TxtTweakProfileStatus.Text = name + ": " + UserError.Text(ex); }
            finally { PanelTweakPresets.IsEnabled = true; }
        }

        private async void BtnLoadNamedProfile_Click(object sender, RoutedEventArgs e)
        {
            using var operation = ProfileOperations.TryEnter();
            if (operation == null) return;
            if (ListNamedProfiles.SelectedItem is not string name) return;
            if (ThemedMessageBox.Show(LanguageService.T("Tweaks_ProfileImportConfirm"), LanguageService.T("Tweaks_ConfirmTitle"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;

            var full = NamedProfileService.Load(name);
            if (full == null) { TxtTweakProfileStatus.Text = LanguageService.T("Tweaks_ProfileImportFailed"); return; }

            await ImportProfileWithRestoreAsync(full);
        }

        private void BtnDeleteNamedProfile_Click(object sender, RoutedEventArgs e)
        {
            using var operation = ProfileOperations.TryEnter();
            if (operation == null) return;
            if (ListNamedProfiles.SelectedItem is not string name) return;
            if (ThemedMessageBox.Show(string.Format(LanguageService.T("Tweaks_NamedProfileDeleteConfirm"), name), LanguageService.T("Tweaks_ConfirmTitle"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;

            NamedProfileService.Delete(name);
            LoadNamedProfilesList();
        }
    }

    public class TweakRowVm : INotifyPropertyChanged
    {
        public SimpleTweak Tweak { get; }
        public string PinKey { get; }
        public string LegacyPinKey { get; }
        private bool _isOn;
        private bool _userSet;
        private bool _hasKnownState;
        public bool HasKnownState
        {
            get => _hasKnownState;
            private set { _hasKnownState = value; PropertyChanged?.Invoke(this, new(nameof(UnknownStateVisibility))); }
        }

        // A switch whose Windows setting could not be read must not pass for "off".
        public System.Windows.Visibility UnknownStateVisibility =>
            HasKnownState ? System.Windows.Visibility.Collapsed : System.Windows.Visibility.Visible;
        public bool IsOn { get => _isOn; set { _userSet = true; _isOn = value; PropertyChanged?.Invoke(this, new(nameof(IsOn))); } }

        // Εφαρμογή αποτελέσματος ανίχνευσης χωρίς να θεωρηθεί ενέργεια χρήστη.
        private void ApplyDetected(bool value)
        {
            if (_userSet) return;
            HasKnownState = true;
            if (_isOn == value) return; // ο χρήστης πρόλαβε να πατήσει τον διακόπτη - δεν τον αλλάζουμε
            _isOn = value;
            PropertyChanged?.Invoke(this, new(nameof(IsOn)));
        }

        // ΒΕΛΤΙΩΣΗ ΑΠΟΔΟΣΗΣ: το DetectState κάθε tweak (registry, και ΕΝΑ ΝΕΟ powercfg.exe process για τα ρυθμίσεις
        // ενέργειας) έτρεχε ΣΥΓΧΡΟΝΑ στον constructor, στο UI νήμα - το άνοιγμα της καρτέλας Επιπλέον Ρυθμίσεων (και της
        // Αρχικής, που έφτιαχνε ΟΛΑ τα rows μόνο για να βρει τα καρφιτσωμένα) πάγωνε το παράθυρο. Τώρα τα rows
        // δημιουργούνται αμέσως και οι πραγματικές καταστάσεις διαβάζονται στο παρασκήνιο (σειριακά - όχι καταιγισμός
        // processes) και εφαρμόζονται στο UI νήμα.
        public static List<TweakRowVm> CreateDeferred(IEnumerable<SimpleTweak> tweaks, string listKey, bool startDetection = true)
        {
            var rows = tweaks.Select(t => new TweakRowVm(t, listKey, detectNow: false)).ToList();
            if (startDetection) _ = DetectAllAsync(rows);
            return rows;
        }

        public static async System.Threading.Tasks.Task DetectAllAsync(IReadOnlyList<TweakRowVm> rows, System.Threading.CancellationToken token = default)
        {
            if (rows.Count == 0 || token.IsCancellationRequested) return;
            var models = rows.Select(r => r.Tweak).ToArray();
            List<bool?> states;
            try
            {
                states = await GearWinCore.RunAsync(CoreWork.Diagnostics,
                    () => System.Threading.Tasks.Task.Run(() =>
                    {
                        var result = new List<bool?>(models.Length);
                        foreach (var model in models)
                        {
                            token.ThrowIfCancellationRequested();
                            try { result.Add(model.DetectState?.Invoke()); } catch { result.Add(null); }
                        }
                        return result;
                    }, token), ct: token);
            }
            catch (Exception) { return; }
            if (token.IsCancellationRequested) return;
            for (var i = 0; i < rows.Count; i++)
                if (states[i] is bool b) rows[i].ApplyDetected(b);
        }

        // ΝΕΟ - roadmap "Καρφιτσωμένες συντομεύσεις" - βλ. AppSettingsService.PinnedTweakKeys.
        private bool _isPinned;
        public bool IsPinned
        {
            get => _isPinned;
            set { _isPinned = value; PropertyChanged?.Invoke(this, new(nameof(IsPinned))); PropertyChanged?.Invoke(this, new(nameof(PinGlyph))); }
        }
        public string PinGlyph => IsPinned ? "★" : "☆";

        // ΝΕΟ (6.1.0) - ένδειξη "απαιτεί διαχειριστή" (αλλαγή σε επίπεδο συστήματος) και καταγραφή στην
        // ενιαία λίστα αλλαγών (ChangeJournalService) με αντίθετη ενέργεια για αναίρεση.
        public System.Windows.Visibility AdminBadgeVisibility => Tweak.RequiresAdmin ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
        public string AdminBadgeTip => LanguageService.T("Tweak_RequiresAdminTip");

        internal async System.Threading.Tasks.Task<bool> ApplyRequestedAsync(bool desired, bool allowHibernateOff = false)
        {
            if (ProfileImportPolicy.RequiresOffConfirmation(Tweak, desired) && !allowHibernateOff)
                throw new InvalidOperationException("Disable hibernation only after explicit confirmation.");
            var changed = await GearWinCore.RunAsync(CoreWork.TweakChange, () => System.Threading.Tasks.Task.Run(() =>
            {
                var before = Tweak.DetectState?.Invoke();
                if (before == desired) return false;
                if (before == null) throw new InvalidOperationException("Current tweak state is unknown.");
                if (desired) Tweak.OnAction(); else Tweak.OffAction();
                if (Tweak.DetectState?.Invoke() != desired)
                    throw new InvalidOperationException("Tweak outcome could not be verified.");
                return true;
            }));
            IsOn = desired;
            HasKnownState = true;
            if (changed && ProfileImportPolicy.CanReplay(Tweak)) RecordChange(desired);
            return changed;
        }

        public void RecordChange(bool turnedOn)
        {
            // Journal retains the model and weak view reference, not the detached row/view.
            var tweak = Tweak;
            // Manual gaming's protected journal owns the exact original.
            // A boolean inverse is not a valid session undo receipt.
            if (ManualGamingJournal.IsManualTweak(tweak.Id))
            {
                ChangeJournalService.Record($"{tweak.Label}: {LanguageService.T(turnedOn ? "Journal_On" : "Journal_Off")}", (Action?)null);
                return;
            }
            var row = new WeakReference<TweakRowVm>(this);
            ChangeJournalService.Record(
                $"{tweak.Label}: {LanguageService.T(turnedOn ? "Journal_On" : "Journal_Off")}",
                (System.Func<System.Threading.Tasks.Task>)(async () =>
                {
                    await GearWinCore.RunAsync(CoreWork.TweakChange, () => System.Threading.Tasks.Task.Run(() =>
                    {
                        if (tweak.DetectState?.Invoke() != turnedOn)
                            throw new InvalidOperationException("Tweak was changed after this journal entry.");
                        if (turnedOn) tweak.OffAction(); else tweak.OnAction();
                        if (tweak.DetectState?.Invoke() != !turnedOn)
                            throw new InvalidOperationException("Undo outcome could not be verified.");
                    }));
                    if (row.TryGetTarget(out var target)) target.IsOn = !turnedOn;
                }));
        }

        public TweakRowVm(SimpleTweak tweak, string listKey, bool detectNow = true)
        {
            Tweak = tweak;
            // Σταθερό ID (αν υπάρχει) αντί για τη μεταφρασμένη ετικέτα, ώστε pins/προφίλ να μην εξαρτώνται από
            // τη γλώσσα. LegacyPinKey = παλιό κλειδί βασισμένο στο label, για συμβατότητα με υπάρχοντα δεδομένα.
            LegacyPinKey = $"{listKey}:{tweak.Label}";
            PinKey = tweak.Id != null ? $"{listKey}:{tweak.Id}" : LegacyPinKey;
            if (detectNow) { try { var state = tweak.DetectState?.Invoke(); HasKnownState = state.HasValue; _isOn = state ?? false; } catch { _isOn = false; } }
            var pins = AppSettingsService.Current.PinnedTweakKeys;
            _isPinned = pins.Contains(PinKey) || pins.Contains(LegacyPinKey);
            // Μετανάστευση παλιού pin στο σταθερό κλειδί
            if (PinKey != LegacyPinKey && pins.Remove(LegacyPinKey)) { if (!pins.Contains(PinKey)) pins.Add(PinKey); }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }
}
