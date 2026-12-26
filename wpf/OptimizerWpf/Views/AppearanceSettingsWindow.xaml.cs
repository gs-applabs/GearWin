using System;
using System.Windows;
using System.Windows.Controls;
using OptimizerWpf.Services;

namespace OptimizerWpf.Views
{
    public partial class AppearanceSettingsWindow : Window
    {
        private void NestedScroll_PreviewMouseWheel(object sender, System.Windows.Input.MouseWheelEventArgs e) => NestedScrollHelper.Forward(sender, e);

        // Τα event handlers είναι δεσμευμένα στο XAML, άρα ενεργοποιούνται ήδη κατά την αρχικοποίηση των
        // controls στον constructor - το _loading τα αδρανοποιεί ώστε το άνοιγμα του παραθύρου να μην
        // γράφει ρυθμίσεις/εκκινεί υπηρεσίες/αλλάζει γλώσσα.
        private bool _loading = true;
        private System.Windows.Threading.DispatcherTimer? _opacitySaveTimer;

        public AppearanceSettingsWindow(int initialTabIndex = 0)
        {
            InitializeComponent();
            ThemeManager.AttachWindow(this);
            ThemeManager.AttachBackground(Preview);
            ComboTheme.ItemsSource = ThemeCatalog.All;
            ComboTheme.SelectedItem = ThemeManager.CurrentPair;
            ChkAnimatedBg.IsChecked = ThemeManager.AnimatedBackgrounds;
            ChkBorderless.IsChecked = AppSettingsService.Current.NativeWindowFrame;
            ChkSignatureGlass.IsChecked = AppSettingsService.Current.SignatureGlassEnabled;
            ChkDesktopWidget.IsChecked = AppSettingsService.Current.DesktopWidgetEnabled;

            ChkUpdateNotifications.IsChecked = AppSettingsService.Current.UpdateNotificationsEnabled;
            foreach (var hours in new[] { 1, 2, 4, 6, 12, 24 })
            {
                var item = new ComboBoxItem { Content = string.Format(LanguageService.T("Appr_UpdateIntervalHoursFormat"), hours), Tag = hours };
                ComboUpdateInterval.Items.Add(item);
                if (hours == AppSettingsService.Current.UpdateCheckIntervalHours) ComboUpdateInterval.SelectedItem = item;
            }
            if (ComboUpdateInterval.SelectedItem == null && ComboUpdateInterval.Items.Count > 3) ComboUpdateInterval.SelectedIndex = 3;
            RefreshUpdateCheckStatus();

            LoadPerformanceUi();
            ChkSelfUpdateCheck.IsChecked = AppSettingsService.Current.SelfUpdateCheckEnabled;
            ComboSelfUpdateNotification.SelectedIndex = AppSettingsService.Current.SelfUpdateUseWindowsNotification ? 1 : 0;
            TxtSelfUpdateStatus.Text = string.Format(LanguageService.T("SelfUpdate_Current"), SelfUpdateService.Current);

            ChkLowDiskNotifications.IsChecked = AppSettingsService.Current.LowDiskNotificationsEnabled;
            foreach (var pct in new[] { 5, 10, 15, 20 })
            {
                var item = new ComboBoxItem { Content = string.Format(LanguageService.T("Appr_LowDiskThresholdFormat"), pct), Tag = pct };
                ComboLowDiskThreshold.Items.Add(item);
                if (pct == AppSettingsService.Current.LowDiskThresholdPercent) ComboLowDiskThreshold.SelectedItem = item;
            }
            if (ComboLowDiskThreshold.SelectedItem == null && ComboLowDiskThreshold.Items.Count > 1) ComboLowDiskThreshold.SelectedIndex = 1;

            // ΝΕΟ - ROADMAP.md REQ-570-02/12 - βλ. SystemService.SetLaunchWithWindowsToTray.
            ChkLaunchToTray.IsChecked = AppSettingsService.Current.LaunchWithWindowsToTray;

            var settings = AppSettingsService.Current;
            ChkSidebarEnabled.IsChecked = settings.SidebarEnabled;
            if (settings.SidebarPosition == "Left") RadioLeft.IsChecked = true;
            else RadioRight.IsChecked = true;
            if (settings.MenuMode == "Sidebar") RadioMenuSidebar.IsChecked = true;
            else RadioMenuHoriz.IsChecked = true;

            var currentThemeName = ThemeManager.CurrentPair.DisplayName;
            foreach (var (radio, theme) in SkinRadios()) radio.IsChecked = currentThemeName == theme.DisplayName;
            RadioSkinClassic.IsChecked = !SkinCatalog.IsSkin(currentThemeName);

            // ΔΙΟΡΘΩΣΗ (εξονυχιστικός έλεγχος εντόπισε): ήταν IsChecked="True" hardcoded στο XAML,
            // ΠΟΤΕ δεν αντανακλούσε το πραγματικό αποθηκευμένο DefaultTheme - τώρα αντικατοπτρίζει αν
            // το τρέχον θέμα ΕΙΝΑΙ πράγματι το persisted προεπιλεγμένο (ίδια λογική με το ps1 original,
            // $chkDefaultTheme.Checked = ($global:appSettings.DefaultTheme -eq $global:currentThemeName)).
            ChkSetDefaultTheme.IsChecked = settings.ThemeName == currentThemeName;

            (settings.AnimationStyleOverride switch
            {
                "Gears" => RadioAnimGears,
                "Orbit" => RadioAnimOrbit,
                "Particles" => RadioAnimParticles,
                "Waves" => RadioAnimWaves,
                "GridPulse" => RadioAnimGridPulse,
                _ => RadioAnimTheme,
            }).IsChecked = true;

            SliderOpacity.Value = Math.Clamp(settings.WindowOpacityPercent, 60, 100);
            TxtOpacityValue.Text = $"{(int)SliderOpacity.Value}%";
            SliderOpacity.ValueChanged += SliderOpacity_ValueChanged;

            MainTabs.SelectedIndex = initialTabIndex;

            // ΔΙΟΡΘΩΣΗ: η επιλογή γινόταν με σκληρό index μόνο για el/en/de/fr - για οποιαδήποτε από τις
            // άλλες 10 γλώσσες (es, it, ru, zh, ja, pt, ko, tr, ar, hi) επιλεγόταν η Ελληνική και το
            // SelectionChanged ΕΠΑΝΕΦΕΡΕ σιωπηλά τη γλώσσα της εφαρμογής στα Ελληνικά στο άνοιγμα.
            foreach (var item in ComboLanguage.Items)
                if (item is ComboBoxItem { Tag: string code } && code == LanguageService.Current) { ComboLanguage.SelectedItem = item; break; }
            ApplyTranslations();
            LanguageService.Changed += ApplyTranslations;
            Closed += (_, _) =>
            {
                _selfUpdateClosed = true;
                _selfUpdateCancellation?.Cancel();
                LanguageService.Changed -= ApplyTranslations;
                if (_opacitySaveTimer != null) { _opacitySaveTimer.Stop(); _opacitySaveTimer = null; AppSettingsService.Save(); }
            };
            _loading = false;
        }

        // Ρητό αίτημα χρήστη: "εισάγαγε τις μεταφράσεις" - μηχανισμός i18n (βλ. LanguageService),
        // εμβέλεια συμφωνημένη με τον χρήστη: προς το παρόν μόνο βασικά στοιχεία ΑΥΤΟΥ του παραθύρου,
        // ζωντανή απόδειξη ότι ο μηχανισμός δουλεύει - όχι πλήρης μετάφραση όλης της εφαρμογής ακόμα.
        private void ApplyTranslations()
        {
            TxtLanguageNote.Text = LanguageService.T("LanguageNote");
        }

        private void ComboLanguage_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_loading) return;
            if (ComboLanguage.SelectedItem is ComboBoxItem { Tag: string code }) LanguageService.SetLanguage(code);
        }

        // Ρητό αίτημα χρήστη (screenshot): "Ορισμός ως προεπιλεγμένο θέμα εκκίνησης" - χωρίς το
        // checkbox, η επιλογή εφαρμόζεται ζωντανά για την τρέχουσα συνεδρία ΜΟΝΟ (ΔΕΝ γράφεται στις
        // persisted ρυθμίσεις - στην επόμενη εκκίνηση επανέρχεται το πραγματικά αποθηκευμένο θέμα).
        private void ComboTheme_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_loading) return;
            if (ComboTheme.SelectedItem is not ThemePair pair) return;
            if (ChkSetDefaultTheme.IsChecked == true) ThemeManager.SelectTheme(pair);
            else ThemeManager.PreviewTheme(pair);
            // ΔΙΟΡΘΩΣΗ (ρητό αίτημα χρήστη: "τα skins PC Manager & Windows Classic... να απαλειφθούν
            // από τα θέματα") - το ComboTheme.ItemsSource (ThemeCatalog.All) πλέον ΔΕΝ περιέχει καθόλου
            // αυτά τα δύο skins, άρα κάθε επιλογή εδώ είναι εξ ορισμού ένα κανονικό, μη-skin θέμα.
            _loading = true;
            try { RadioSkinClassic.IsChecked = true; }
            finally { _loading = false; }
            (Owner as MainWindow)?.ApplyMenuModeVisibility();
        }

        private void ChkAnimatedBg_Changed(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            ThemeManager.SetAnimatedBackgrounds(ChkAnimatedBg.IsChecked == true);
        }

        // 6.1.0 - παράθυρο χωρίς πλαίσιο: ισχύει στην επόμενη εκκίνηση (το στυλ παραθύρου δεν αλλάζει μετά το Show).
        private void ChkBorderless_Changed(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            AppSettingsService.Current.NativeWindowFrame = ChkBorderless.IsChecked == true;
            AppSettingsService.Save();
            ThemedMessageBox.Show(LanguageService.T("Appr_BorderlessRestart"), LanguageService.T("AppearanceSettingsTitle"), MessageBoxButton.OK, MessageBoxImage.Information);
        }

        // ΝΕΟ - βλ. σχόλιο στο XAML/UpdateNotificationService.cs.
        private SelfUpdateInfo? _selfUpdate;
        private bool _selfUpdateBusy;
        private bool _selfUpdateClosed;
        private System.Threading.CancellationTokenSource? _selfUpdateCancellation;
        private void BtnSelfUpdateCancel_Click(object sender, RoutedEventArgs e) => _selfUpdateCancellation?.Cancel();

        private bool _perfLoading;

        private void LoadPerformanceUi()
        {
            _perfLoading = true;
            ComboPerformance.Items.Clear();
            foreach (var (mode, key) in new[] { ("auto", "Perf_Auto"), ("low", "Perf_Low"), ("balanced", "Perf_Balanced"), ("high", "Perf_High") })
                ComboPerformance.Items.Add(new System.Windows.Controls.ComboBoxItem { Content = LanguageService.T(key), Tag = mode });
            var current = (AppSettingsService.Current.PerformanceMode ?? "auto").ToLowerInvariant();
            ComboPerformance.SelectedIndex = Math.Max(0, new[] { "auto", "low", "balanced", "high" }.ToList().IndexOf(current));
            _perfLoading = false;
            ShowPerformanceDetected();
        }

        private void ShowPerformanceDetected()
        {
            var d = PerformanceProfileService.Detected;
            var tierName = LanguageService.T("Perf_" + PerformanceProfileService.ConfiguredTier);
            var text = string.Format(LanguageService.T("Perf_Detected"), d.RamGb, d.LogicalCores, d.OnBattery ? LanguageService.T("Perf_OnBattery") : "", tierName);
            if (PerformanceProfileService.Downgraded) text += " " + LanguageService.T("Perf_Downgraded");
            TxtPerfDetected.Text = text;
        }

        private void ComboPerformance_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            if (_perfLoading || ComboPerformance.SelectedItem is not System.Windows.Controls.ComboBoxItem { Tag: string mode }) return;
            AppSettingsService.Current.PerformanceMode = mode;
            AppSettingsService.Save();
            PerformanceProfileService.Reevaluate();
            ShowPerformanceDetected();
        }

        private void ChkSelfUpdateCheck_Click(object sender, RoutedEventArgs e)
        {
            AppSettingsService.Current.SelfUpdateCheckEnabled = ChkSelfUpdateCheck.IsChecked == true;
            AppSettingsService.Save();
            CoreFeatureLifecycle.Apply();
        }

        private void ComboSelfUpdateNotification_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_loading || ComboSelfUpdateNotification.SelectedItem is not ComboBoxItem { Tag: string channel }) return;
            AppSettingsService.Current.SelfUpdateUseWindowsNotification = channel == "windows";
            AppSettingsService.Save();
        }

        private async void BtnSelfUpdateCheck_Click(object sender, RoutedEventArgs e)
        {
            if (_selfUpdateBusy || _selfUpdateClosed) return;
            _selfUpdateBusy = true;
            _selfUpdate = null;
            using var cancellation = new System.Threading.CancellationTokenSource();
            _selfUpdateCancellation = cancellation;
            BtnSelfUpdateCancel.Visibility = Visibility.Visible;
            BtnSelfUpdateCheck.IsEnabled = false;
            BtnSelfUpdateInstall.Visibility = Visibility.Collapsed;
            BtnSelfUpdateNotes.Visibility = Visibility.Collapsed;
            TxtSelfUpdateStatus.Text = LanguageService.T("SelfUpdate_Checking");
            using var activity = StatusService.BeginKeyScope("SelfUpdate_Checking");
            try
            {
                var (info, error) = await SelfUpdateService.CheckWithStatusAsync(cancellation.Token);
                cancellation.Token.ThrowIfCancellationRequested();
                _selfUpdate = info;
                if (error != null)
                {
                    TxtSelfUpdateStatus.Text = string.Format(LanguageService.T("SelfUpdate_Failed"), LanguageService.T(error));
                    activity.EndKey(error);
                }
                else if (info == null)
                {
                    TxtSelfUpdateStatus.Text = string.Format(LanguageService.T("SelfUpdate_UpToDate"), SelfUpdateService.Current);
                    activity.EndFormat("SelfUpdate_UpToDate", SelfUpdateService.Current.ToString());
                }
                else
                {
                    TxtSelfUpdateStatus.Text = string.Format(LanguageService.T("SelfUpdate_Available"), info.Version, SelfUpdateService.Current);
                    activity.EndFormat("SelfUpdate_Available", info.Version.ToString(), SelfUpdateService.Current.ToString());
                    BtnSelfUpdateInstall.Visibility = Visibility.Visible;
                    BtnSelfUpdateNotes.Visibility = Visibility.Visible;
                }
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
            {
                activity.EndKey("Err_Cancelled");
                if (!_selfUpdateClosed) TxtSelfUpdateStatus.Text = LanguageService.T("Err_Cancelled");
            }
            catch (Exception ex)
            {
                _selfUpdate = null;
                activity.EndParts(UserError.StatusParts(ex));
                if (!_selfUpdateClosed) TxtSelfUpdateStatus.Text = string.Format(LanguageService.T("SelfUpdate_Failed"), UserError.Text(ex));
            }
            finally
            {
                _selfUpdateCancellation = null;
                BtnSelfUpdateCancel.Visibility = Visibility.Collapsed;
                BtnSelfUpdateCheck.IsEnabled = true;
                _selfUpdateBusy = false;
            }
        }

        private void BtnSelfUpdateNotes_Click(object sender, RoutedEventArgs e)
        {
            if (_selfUpdate == null) return;
            OptimizerWpf.Services.ShellLauncher.Open(_selfUpdate.ReleaseUrl);
        }

        private async void BtnSelfUpdateInstall_Click(object sender, RoutedEventArgs e)
        {
            var info = _selfUpdate;
            if (info == null || _selfUpdateBusy || _selfUpdateClosed) return;
            // Χωρίς επαληθεύσιμο SHA-256 (ή χωρίς δικαιώματα διαχειριστή για τον προστατευμένο φάκελο) ΔΕΝ εκτελείται τίποτα αυτόματα.
            if (info.Sha256 == null || !AdminService.IsElevated)
            {
                TxtSelfUpdateStatus.Text = LanguageService.T("SelfUpdate_NoDigest");
                StatusService.ReportKey("SelfUpdate_NoDigest");
                BtnSelfUpdateNotes_Click(sender, e);
                return;
            }
            if (ThemedMessageBox.Show(string.Format(LanguageService.T("SelfUpdate_Confirm"), info.Version),
                    LanguageService.T("SelfUpdate_ConfirmTitle"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;

            if (_selfUpdateClosed || _selfUpdateBusy) return;
            _selfUpdateBusy = true;
            using var cancellation = new System.Threading.CancellationTokenSource();
            _selfUpdateCancellation = cancellation;
            BtnSelfUpdateCancel.Visibility = Visibility.Visible;
            BtnSelfUpdateInstall.IsEnabled = false;
            BtnSelfUpdateCheck.IsEnabled = false;
            BarSelfUpdate.Value = 0;
            BarSelfUpdate.Visibility = Visibility.Visible;
            using var activity = StatusService.BeginPartsScope(StatusService.Part.Format("SelfUpdate_Downloading", "0"));
            try
            {
                bool downloadPhase = true;
                var progress = new Progress<double>(p =>
                {
                    if (!downloadPhase || _selfUpdateClosed || cancellation.IsCancellationRequested || !ReferenceEquals(_selfUpdateCancellation, cancellation)) return;
                    BarSelfUpdate.Value = p;
                    TxtSelfUpdateStatus.Text = string.Format(LanguageService.T("SelfUpdate_Downloading"), (int)Math.Round(p * 100));
                    activity.UpdateParts(StatusService.Part.Format("SelfUpdate_Downloading", ((int)Math.Round(p * 100)).ToString()));
                });
                var path = await SelfUpdateService.DownloadAsync(info, progress, cancellation.Token);
                downloadPhase = false;
                cancellation.Token.ThrowIfCancellationRequested();
                // Stop late queued progress from replacing the final admission
                // phase; keep cancel available until the final check completes.
                activity.UpdateKey("SelfUpdate_Checking");
                TxtSelfUpdateStatus.Text = LanguageService.T("SelfUpdate_Checking");
                await SelfUpdateService.RevalidateBeforeLaunchAsync(info, cancellation.Token);
                cancellation.Token.ThrowIfCancellationRequested();
                if (_selfUpdateClosed || !ReferenceEquals(_selfUpdateCancellation, cancellation))
                {
                    activity.EndKey("Err_Cancelled");
                    return;
                }
                BtnSelfUpdateCancel.Visibility = Visibility.Collapsed;
                TxtSelfUpdateStatus.Text = LanguageService.T("SelfUpdate_Installing");
                if (!TrayIconService.TryExitForUpdate(() =>
                {
                    SelfUpdateService.LaunchInstallerAfterExit(path, info);
                    // Process launch is verified; installation success is not.
                    activity.EndKey("SelfUpdate_Installing");
                }))
                {
                    TxtSelfUpdateStatus.Text = LanguageService.T("Tray_ExitBusy");
                    activity.EndKey("Tray_ExitBusy");
                }
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
            {
                activity.EndKey("Err_Cancelled");
                if (!_selfUpdateClosed) TxtSelfUpdateStatus.Text = LanguageService.T("Err_Cancelled");
            }
            catch (System.IO.InvalidDataException)
            {
                TxtSelfUpdateStatus.Text = LanguageService.T("SelfUpdate_HashMismatch");
                activity.EndKey("SelfUpdate_HashMismatch");
            }
            catch (Exception ex)
            {
                // A failed final admission invalidates the displayed offer;
                // another install attempt requires a fresh release check.
                _selfUpdate = null;
                if (!_selfUpdateClosed)
                {
                    BtnSelfUpdateInstall.Visibility = Visibility.Collapsed;
                    TxtSelfUpdateStatus.Text = string.Format(LanguageService.T("SelfUpdate_Failed"), UserError.Text(ex));
                }
                activity.EndParts(UserError.StatusParts(ex));
            }
            finally
            {
                _selfUpdateCancellation = null;
                BtnSelfUpdateCancel.Visibility = Visibility.Collapsed;
                BarSelfUpdate.Visibility = Visibility.Collapsed;
                BtnSelfUpdateInstall.IsEnabled = true;
                BtnSelfUpdateCheck.IsEnabled = true;
                _selfUpdateBusy = false;
            }
        }

        private void ChkUpdateNotifications_Changed(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            AppSettingsService.Current.UpdateNotificationsEnabled = ChkUpdateNotifications.IsChecked == true;
            AppSettingsService.Save();
            CoreFeatureLifecycle.Apply();
        }

        private void ComboUpdateInterval_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_loading) return;
            if (ComboUpdateInterval.SelectedItem is not ComboBoxItem { Tag: int hours }) return;
            AppSettingsService.Current.UpdateCheckIntervalHours = hours;
            AppSettingsService.Save();
        }

        private async void BtnUpdateCheckNow_Click(object sender, RoutedEventArgs e)
        {
            TxtUpdateCheckStatus.Text = LanguageService.T("Appr_UpdateChecking");
            using var activity = StatusService.BeginKeyScope("Appr_UpdateChecking");
            try
            {
                var outcome = await UpdateNotificationService.RunCheckAsync();
                activity.EndKey(outcome switch
                {
                    UpdateCheckOutcome.Completed => "Sys_Completed",
                    UpdateCheckOutcome.Cancelled => "Err_Cancelled",
                    _ => "Sys_DiagnosticIncomplete"
                });
            }
            catch (Exception ex) { activity.EndParts(UserError.StatusParts(ex)); }
            RefreshUpdateCheckStatus();
        }

        private void RefreshUpdateCheckStatus()
        {
            var apps = UpdatesHubService.AppUpdatesAvailable;
            var drivers = UpdatesHubService.DriverUpdatesAvailable;
            TxtUpdateCheckStatus.Text = $"{LanguageService.T("Appr_UpdateStatusApps")}{(apps?.ToString() ?? "—")}{LanguageService.T("Appr_UpdateStatusDrivers")}{(drivers?.ToString() ?? "—")}";
        }

        // ΝΕΟ - roadmap ιδέα #4 - βλ. σχόλιο στο XAML.
        private void ChkLowDiskNotifications_Changed(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            AppSettingsService.Current.LowDiskNotificationsEnabled = ChkLowDiskNotifications.IsChecked == true;
            AppSettingsService.Save();
            CoreFeatureLifecycle.Apply();
        }

        private void ComboLowDiskThreshold_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_loading) return;
            if (ComboLowDiskThreshold.SelectedItem is not ComboBoxItem { Tag: int pct }) return;
            AppSettingsService.Current.LowDiskThresholdPercent = pct;
            AppSettingsService.Save();
        }

        // ΝΕΟ - ROADMAP.md REQ-570-02/12 (ρητό αίτημα χρήστη) - εγγράφει/αφαιρεί ΜΙΑ τιμή στο ίδιο
        // registry Run key που ήδη χρησιμοποιεί το SystemService για τα startup items ΤΡΙΤΩΝ
        // εφαρμογών (ξεχωριστό όνομα τιμής, καμία σύγκρουση) - βλ. App.xaml.cs's "--tray" χειρισμό.
        private async void ChkLaunchToTray_Changed(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            var enabled = ChkLaunchToTray.IsChecked == true;
            ChkLaunchToTray.IsEnabled = false;
            bool ok;
            try { ok = await SystemService.SetLaunchWithWindowsToTrayAsync(enabled); }
            catch (Exception ex) { ok = false; ThemedMessageBox.Show(UserError.Text(ex), LanguageService.T("AppearanceSettingsTitle"), MessageBoxButton.OK, MessageBoxImage.Warning); }
            ChkLaunchToTray.IsEnabled = true;
            if (!ok)
            {
                // Η εργασία δεν δημιουργήθηκε - ειλικρινής επαναφορά του checkbox αντί για ψεύτικο "ενεργό".
                _loading = true; ChkLaunchToTray.IsChecked = !enabled; _loading = false;
                // Ξεχωριστό, ειλικρινές μήνυμα όταν ο λόγος είναι η ΑΣΦΑΛΕΙΑ (exe σε φάκελο εγγράψιμο από απλούς χρήστες),
                // όχι το παραπλανητικό "βεβαιωθείτε ότι τρέχει ως διαχειριστής" (τρέχει ήδη ως διαχειριστής).
                var key = enabled && !SystemService.IsAutostartLocationSafe() ? "Autostart_UnsafeLocation" : "Autostart_Failed";
                ThemedMessageBox.Show(LanguageService.T(key), LanguageService.T("AppearanceSettingsTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            AppSettingsService.Current.LaunchWithWindowsToTray = enabled;
            AppSettingsService.Save();
        }

        // ΝΕΟ - roadmap "Widget επιφάνειας εργασίας" - ζωντανή ενεργοποίηση/απενεργοποίηση, ίδιο μοτίβο
        // με το ChkAnimatedBg_Changed παραπάνω.
        private void ChkDesktopWidget_Changed(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            var enabled = ChkDesktopWidget.IsChecked == true;
            AppSettingsService.Current.DesktopWidgetEnabled = enabled;
            AppSettingsService.Save();
            try { CoreFeatureLifecycle.Apply(); }
            catch (Exception ex) { ThemedMessageBox.Show(UserError.Text(ex), LanguageService.T("AppearanceSettingsTitle"), MessageBoxButton.OK, MessageBoxImage.Warning); }
        }

        private void AnimationStyle_Changed(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            var style = sender switch
            {
                var s when s == RadioAnimGears => "Gears",
                var s when s == RadioAnimOrbit => "Orbit",
                var s when s == RadioAnimParticles => "Particles",
                var s when s == RadioAnimWaves => "Waves",
                var s when s == RadioAnimGridPulse => "GridPulse",
                _ => "Theme",
            };
            var settings = AppSettingsService.Current;
            if (settings.AnimationStyleOverride == style) return;
            settings.AnimationStyleOverride = style;
            AppSettingsService.Save();
            ThemeManager.RefreshBackgrounds();
        }

        // REQ-580-05: port του MotionDeskStudio's opacity slider - ζωντανό preview καθώς σέρνεις
        // (εφαρμόζεται απευθείας στο MainWindow σε κάθε ValueChanged, όχι μόνο στο "Αποθήκευση").
        private void SignatureGlass_Changed(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            var settings = AppSettingsService.Current;
            var previous = settings.SignatureGlassEnabled;
            var requested = ChkSignatureGlass.IsChecked == true;
            if (previous == requested) return;
            settings.SignatureGlassEnabled = requested;
            if (!AppSettingsService.TrySave())
            {
                settings.SignatureGlassEnabled = previous;
                ChkSignatureGlass.IsChecked = previous;
                StatusService.ReportKey("Adv_Failed");
                return;
            }
            ThemeManager.RefreshBackgrounds();
        }

        private void SliderOpacity_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_loading) return;
            var percent = (int)Math.Round(SliderOpacity.Value);
            TxtOpacityValue.Text = $"{percent}%";
            var settings = AppSettingsService.Current;
            if (settings.WindowOpacityPercent == percent) return;
            settings.WindowOpacityPercent = percent;
            // Αποθήκευση με debounce (όχι εγγραφή στο δίσκο σε κάθε tick του slider)
            if (_opacitySaveTimer == null)
            {
                _opacitySaveTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
                _opacitySaveTimer.Tick += (_, _) => { _opacitySaveTimer?.Stop(); _opacitySaveTimer = null; AppSettingsService.Save(); };
            }
            _opacitySaveTimer.Stop(); _opacitySaveTimer.Start();
            (Application.Current.MainWindow as MainWindow ?? Owner as MainWindow)?.ApplyWindowOpacity();
        }

        private void ChkSidebarEnabled_Changed(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            AppSettingsService.Current.SidebarEnabled = ChkSidebarEnabled.IsChecked == true;
            AppSettingsService.Save();
            (Owner as MainWindow)?.ApplyMenuModeVisibility();
        }

        private void SidebarPosition_Changed(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            var settings = AppSettingsService.Current;
            var position = RadioLeft.IsChecked == true ? "Left" : "Right";
            if (settings.SidebarPosition == position) return;
            settings.SidebarPosition = position;
            AppSettingsService.Save();
            (Owner as MainWindow)?.ApplyMenuModeVisibility();
        }

        private void MenuMode_Changed(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            var settings = AppSettingsService.Current;
            var mode = RadioMenuSidebar.IsChecked == true ? "Sidebar" : "HorizontalModern";
            if (settings.MenuMode == mode) return;
            settings.MenuMode = mode;
            AppSettingsService.Save();
            (Owner as MainWindow)?.ApplyMenuModeVisibility();
        }

        // 6.1.0 - ΟΛΑ τα skins (βλ. SkinCatalog) εναλλάσσονται από εδώ· τα radio buttons παραμένουν (ρητό
        // αίτημα χρήστη). "Κανονικό" = επαναφορά του τελευταίου πραγματικού θέματος.
        private (RadioButton Radio, ThemePair Theme)[] SkinRadios() => new[]
        {
            (RadioSkinPcManager, ThemeCatalog.MicrosoftPcManager),
            (RadioSkinWindowsClassic, ThemeCatalog.WindowsClassic),
            (RadioSkinSettings11, ThemeCatalog.Windows11Settings),
            (RadioSkinGamingHub, ThemeCatalog.GamingHub),
            (RadioSkinOfficeRibbon, ThemeCatalog.OfficeRibbon),
        };

        private void Skin_Changed(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            var currentName = ThemeManager.CurrentPair.DisplayName;
            var chosen = SkinRadios().FirstOrDefault(r => r.Radio.IsChecked == true);
            _loading = true;
            try
            {
                if (chosen.Radio != null)
                {
                    if (currentName != chosen.Theme.DisplayName) ThemeManager.SelectTheme(chosen.Theme);
                    ComboTheme.SelectedItem = null;
                }
                else if (RadioSkinClassic.IsChecked == true && SkinCatalog.IsSkin(currentName))
                {
                    var name = AppSettingsService.Current.LastNonPcManagerTheme;
                    var pair = ThemeCatalog.All.FirstOrDefault(p => p.DisplayName == name) ?? ThemeCatalog.Windows11Fluent;
                    ThemeManager.SelectTheme(pair);
                    ComboTheme.SelectedItem = pair;
                }
                ChkSetDefaultTheme.IsChecked = AppSettingsService.Current.ThemeName == ThemeManager.CurrentPair.DisplayName;
            }
            finally { _loading = false; }
            (Owner as MainWindow)?.ApplyMenuModeVisibility();
        }

        private void BtnSaveTheme_Click(object sender, RoutedEventArgs e)
        {
            if (ChkSetDefaultTheme.IsChecked == true)
                ThemeManager.SelectTheme(ThemeManager.CurrentPair);
            else AppSettingsService.Save();
            ThemedMessageBox.Show(LanguageService.T("Appr_SettingsSaved"), LanguageService.T("AppearanceSettingsTitle"), MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e) => Close();

        private void BtnExportSettings_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                FileName = $"GearWin-Settings-{DateTime.Now:yyyy-MM-dd}.json",
                Filter = "JSON (*.json)|*.json"
            };
            if (dialog.ShowDialog(this) != true) return;

            var ok = AppSettingsService.Export(dialog.FileName);
            ThemedMessageBox.Show(
                LanguageService.T(ok ? "Appr_BackupExportOk" : "Appr_BackupExportFail"),
                LanguageService.T("AppearanceSettingsTitle"), MessageBoxButton.OK, ok ? MessageBoxImage.Information : MessageBoxImage.Error);
        }

        private void BtnImportSettings_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "JSON (*.json)|*.json" };
            if (dialog.ShowDialog(this) != true) return;

            var confirm = ThemedMessageBox.Show(LanguageService.T("Appr_BackupImportConfirm"), LanguageService.T("AppearanceSettingsTitle"), MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (confirm != MessageBoxResult.Yes) return;

            var ok = AppSettingsService.Import(dialog.FileName);
            if (ok) CoreFeatureLifecycle.Apply();
            ThemedMessageBox.Show(
                LanguageService.T(ok ? "Appr_BackupImportOk" : "Appr_BackupImportFail"),
                LanguageService.T("AppearanceSettingsTitle"), MessageBoxButton.OK, ok ? MessageBoxImage.Information : MessageBoxImage.Error);
            // ΔΙΟΡΘΩΣΗ: οι νέες ρυθμίσεις (θέμα, γλώσσα, opacity κ.λπ.) απαιτούν επανεκκίνηση για να
            // εφαρμοστούν πλήρως σε ΟΛΑ τα ήδη ανοιχτά παράθυρα - τίμια ενημέρωση αντί να προσποιούμαστε
            // ζωντανή εφαρμογή που δεν συμβαίνει στην πραγματικότητα.
            if (ok) ThemedMessageBox.Show(LanguageService.T("Appr_BackupRestartNeeded"), LanguageService.T("AppearanceSettingsTitle"), MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }
}
