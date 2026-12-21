using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using OptimizerWpf.Services;

namespace OptimizerWpf.Views
{
    public partial class BloatwareView : UserControl
    {
        private void NestedScroll_PreviewMouseWheel(object sender, System.Windows.Input.MouseWheelEventArgs e) => NestedScrollHelper.Forward(sender, e);

        private void NavigateSection_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button { Tag: string key } || FindName(key) is not Expander section) return;
            section.IsExpanded = true;
            section.BringIntoView();
        }

        private void TxtRecommendedSearch_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_recommendedView == null) return;
            var term = TxtRecommendedSearch.Text?.Trim();
            _recommendedView.Filter = string.IsNullOrEmpty(term)
                ? null
                : o => o is RecommendedAppRow r && (r.App.Title.Contains(term, System.StringComparison.OrdinalIgnoreCase) || r.App.WingetId.Contains(term, System.StringComparison.OrdinalIgnoreCase));
        }

        private void TxtInstalledAppsSearch_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_installedAppsView == null) return;
            var term = TxtInstalledAppsSearch.Text?.Trim() ?? "";
            var filter = InstalledRiskFilter?.SelectedIndex ?? 0;
            _installedAppsView.Filter = o => o is DeepUninstallRow r &&
                (filter == 0 || (filter == 1 && !r.IsProtected) || (filter == 2 && r.IsProtected)) &&
                (term.Length == 0 || r.App.DisplayName.Contains(term, System.StringComparison.OrdinalIgnoreCase) ||
                 (r.App.Publisher?.Contains(term, System.StringComparison.OrdinalIgnoreCase) ?? false) ||
                 (r.App.DisplayVersion?.Contains(term, System.StringComparison.OrdinalIgnoreCase) ?? false));
        }
        private System.Threading.CancellationTokenSource? _signatureRead;

        private void InstalledPresentation_Changed(object sender, SelectionChangedEventArgs e)
        {
            ResetSignatureInspector();
        }

        private void InstalledSelection_Changed(object sender, SelectionChangedEventArgs e)
        {
            ResetSignatureInspector();
        }

        private void ResetSignatureInspector()
        {
            if (InstalledInspector == null || ListInstalledApps == null || InstalledPresentation == null) return;
            _signatureRead?.Cancel();
            InstalledInspector.Visibility = InstalledPresentation.SelectedIndex == 1 ? Visibility.Visible : Visibility.Collapsed;
            var row = ListInstalledApps.SelectedItem as DeepUninstallRow;
            TxtInspectedApp.Text = row?.App.DisplayName ?? LanguageService.T("Blt_SelectApp");
            TxtInspectedFile.Text = row?.App.UsageExecutable ?? "—";
            TxtSignatureResult.Text = LanguageService.T("Blt_SignatureUnchecked");
            BtnCheckSignature.IsEnabled = IsLoaded && InstalledPresentation.SelectedIndex == 1 &&
                row?.App.UsageExecutable != null && _signatureRead == null;
        }

        private async void BtnCheckSignature_Click(object sender, RoutedEventArgs e)
        {
            if (_signatureRead != null || InstalledPresentation.SelectedIndex != 1 ||
                ListInstalledApps.SelectedItem is not DeepUninstallRow row || row.App.UsageExecutable == null ||
                _inventoryLifetime is not { IsCancellationRequested: false } lifetime) return;
            using var read = System.Threading.CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            _signatureRead = read;
            BtnCheckSignature.IsEnabled = false;
            TxtSignatureResult.Text = LanguageService.T("Adv_Scanning");
            try
            {
                var evidence = await BloatwareSignatureProbe.ReadAsync(row.App.UsageExecutable, read.Token);
                if (!read.IsCancellationRequested && InventoryCurrent(lifetime) &&
                    ReferenceEquals(ListInstalledApps.SelectedItem, row) && InstalledPresentation.SelectedIndex == 1)
                    TxtSignatureResult.Text = LanguageService.T(BloatwareSignatureProbe.LabelKey(evidence));
            }
            catch (System.OperationCanceledException) when (read.IsCancellationRequested) { }
            catch (System.Exception ex)
            {
                System.Diagnostics.Trace.TraceWarning("Bloatware signature query: " + ex.GetType().Name);
                if (!read.IsCancellationRequested && InventoryCurrent(lifetime) && ReferenceEquals(ListInstalledApps.SelectedItem, row))
                    TxtSignatureResult.Text = LanguageService.T("Opt_Unknown");
            }
            finally
            {
                _signatureRead = null;
                if (IsLoaded)
                {
                    if (read.IsCancellationRequested) ResetSignatureInspector();
                    else BtnCheckSignature.IsEnabled = InstalledPresentation.SelectedIndex == 1 &&
                        (ListInstalledApps.SelectedItem as DeepUninstallRow)?.App.UsageExecutable != null;
                }
            }
        }

        private void InstalledSort_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (_installedAppsView != null) ApplyInstalledSort();
        }
        private void ApplyInstalledSort()
        {
            if (_installedAppsView == null) return;
            using (_installedAppsView.DeferRefresh())
            {
                _installedAppsView.SortDescriptions.Clear();
                if (InstalledSort?.SelectedIndex == 1)
                    _installedAppsView.SortDescriptions.Add(new SortDescription("VersionSort", ListSortDirection.Descending));
                else if (InstalledSort?.SelectedIndex == 2)
                    _installedAppsView.SortDescriptions.Add(new SortDescription("App.Publisher", ListSortDirection.Ascending));
                _installedAppsView.SortDescriptions.Add(new SortDescription("App.DisplayName", ListSortDirection.Ascending));
            }
        }

        private void InstalledRiskFilter_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (_installedAppsView != null) TxtInstalledAppsSearch_TextChanged(sender, null!);
        }

        // ΝΕΟ - ρητό αίτημα χρήστη: "να μην ξανασκαναρονται καθε φορα (προτεινομενες εφαρμογες
        // winget)" - το BloatwareView δημιουργείται εξ αρχής σε κάθε επίσκεψη της καρτέλας (βλ.
        // MainWindow.ShowTabContent), οπότε χωρίς αυτή τη στατική cache ο σειριακός έλεγχος winget ανά
        // εφαρμογή (CheckRecommendedInstalledAsync) επαναλαμβανόταν από την αρχή κάθε φορά. Η cache
        // ζει όσο τρέχει η εφαρμογή· ενημερώνεται ΚΑΙ από τα Install/Uninstall handlers παρακάτω ώστε
        // να μην ξεμείνει stale μέσα στην ίδια συνεδρία.
        private static bool _recommendedBusy;
        private static bool _builtinBusy;
        private static bool s_featureMutationBusy;
        private System.Threading.CancellationTokenSource? _inventoryLifetime;
        private System.Threading.CancellationTokenSource? _recommendedReadLifetime;
        private System.Threading.CancellationTokenSource? _featureReadLifetime;
        private static System.Threading.Tasks.Task<(IReadOnlyList<WindowsFeatureInfo>? Features, string? Error)>? s_featureRead;
        private static long? s_lastAutomaticFeatureRead;

        // A provider that is absent or repeatedly failing must not start a new
        // expensive scan on every navigation. The Refresh button bypasses this.
        internal static bool AutomaticFeatureReadDue(long now, long? previous) =>
            !previous.HasValue || !SharedTelemetryService.IsFresh(now, previous.Value, 120000);

        private static async System.Threading.Tasks.Task<(IReadOnlyList<WindowsFeatureInfo>? Features, string? Error)>
            RunAutomaticFeatureReadAsync(System.IDisposable lease)
        {
            using (lease)
                return await AdvancedToolsService.ScanAllFeaturesAsync().ConfigureAwait(false);
        }

        private bool InventoryCurrent(System.Threading.CancellationTokenSource lifetime) =>
            ReferenceEquals(_inventoryLifetime, lifetime) && IsLoaded && !lifetime.IsCancellationRequested;

        private readonly ObservableCollection<BuiltinAppRow> _builtin = new();
        private readonly ObservableCollection<RecommendedAppRow> _recommended = new();
        // ΔΙΟΡΘΩΣΗ (bug εντοπίστηκε - χρήστης ανέφερε: "τα αποτελέσματα των σαρώσεων χάνονται όταν
        // αλλάζω καρτέλα") - static αντί για instance, ίδιο μοτίβο με OptimizationView/SystemView/
        // AdvancedView - το Deep Uninstall scan (BtnRefreshInstalledApps_Click) ΔΕΝ τρέχει αυτόματα
        // στον constructor (σε αντίθεση με το _recommended παραπάνω), οπότε χωρίς αυτό η λίστα
        // εμφανιζόταν εντελώς άδεια σε κάθε επιστροφή στην καρτέλα, ζητώντας νέο χειροκίνητο κλικ.
        private static readonly ObservableCollection<DeepUninstallRow> _installedApps = new();
        private readonly ListCollectionView _recommendedView;
        private readonly ICollectionView _installedAppsView;

        // ===== Πρόσθετες Λειτουργίες Windows (ενοποιημένη λίστα - μετακινήθηκε εδώ από την καρτέλα
        // Προηγμένα Εργαλεία, ρητό αίτημα χρήστη - ίδια ουσιαστικά λειτουργία με τα "Ενσωματωμένα
        // Στοιχεία Windows" παραπάνω) - static για τον ίδιο λόγο όπως παραπάνω, το scan δεν τρέχει
        // αυτόματα στον constructor. =====
        private static List<AllFeatureRow> _allFeatures = new();
        private readonly ObservableCollection<AllFeatureRow> _displayedFeatures = new();

        public BloatwareView()
        {
            InitializeComponent();
            BloatwareNavigation.SizeChanged += (_, _) => BloatwareNavigation.Columns = BloatwareTileWidthConverter.Columns(BloatwareNavigation.ActualWidth);
            ListBuiltin.ItemsSource = _builtin;
            ListAllFeatures.ItemsSource = _displayedFeatures;
            LoadPopularFeatureChips();
            // 6.8.0: η λίστα των πρόσθετων λειτουργιών των Windows (με την κατάστασή τους) φαίνεται πάντα· φορτώνεται αυτόματα την πρώτη φορά.
            UpdateAllFeaturesDisplay();
            Loaded += async (_, _) =>
            {
                _inventoryLifetime ??= new System.Threading.CancellationTokenSource();
                if (ListAllFeatures.IsVisible && _allFeatures.Count == 0)
                    await RefreshAllFeaturesAsync(silent: true);
            };
            // Ρητό αίτημα χρήστη: "στις προτεινόμενες εφαρμογές υπήρχε ομαδοποίηση... να είναι
            // διακριτά τα είδη" - ομαδοποίηση κατά App.Group (ίδιες ομάδες με το ps1 original) μέσω
            // ListCollectionView, βλ. ItemsControl.GroupStyle στο XAML για τις επικεφαλίδες.
            // Populate before creating the grouped view; avoid a group update and
            // collection notification for each catalog item during construction.
            foreach (var app in BloatwareService.RecommendedApps) _recommended.Add(new RecommendedAppRow(app));
            _recommendedView = new ListCollectionView(_recommended);
            _recommendedView.GroupDescriptions.Add(new PropertyGroupDescription("App.Group"));
            ListRecommended.ItemsSource = _recommendedView;

            // Ρητό αίτημα χρήστη (πρόταση βελτίωσης που εγκρίθηκε: "κάνε τα όλα") - πεδία αναζήτησης
            // στις δύο μεγαλύτερες, πιο δύσκολο-να-σαρωθούν λίστες της καρτέλας.
            // Each recreated page owns its filter; do not retain the old view in a shared default filter.
            _installedAppsView = new ListCollectionView(_installedApps);
            ListInstalledApps.ItemsSource = _installedAppsView;
            ApplyInstalledSort();
            Loaded += (_, _) => ResetSignatureInspector();

            _builtin.Add(new BuiltinAppRow("Microsoft Copilot", "Copilot"));
            _builtin.Add(new BuiltinAppRow("Xbox Gaming Overlay", "XboxGamingOverlay"));
            _builtin.Add(new BuiltinAppRow(LanguageService.T("Bloatware_NewsWeather"), "BingNews"));
            _builtin.Add(new BuiltinAppRow("Windows Media Player (Legacy)", "WMP"));
            _builtin.Add(new BuiltinAppRow(LanguageService.T("Bloatware_PhotoViewerClassic"), "PhotoViewer"));
            _builtin.Add(new BuiltinAppRow("HEVC Video Extensions", "HEVCVideoExtensions"));

            Loaded += async (_, _) =>
            {
                if (ListRecommended.IsVisible) await CheckRecommendedInstalledAsync();
            };
            // Expanding a section after navigation uses the existing demand gate/cache.
            ListAllFeatures.IsVisibleChanged += async (_, e) =>
            {
                if (e.NewValue is true && IsLoaded && _allFeatures.Count == 0)
                    await RefreshAllFeaturesAsync(silent: true);
            };
            ListRecommended.IsVisibleChanged += async (_, e) =>
            {
                if (e.NewValue is true && IsLoaded)
                    await CheckRecommendedInstalledAsync();
            };
            Unloaded += (_, _) =>
            {
                var lifetime = _inventoryLifetime;
                _inventoryLifetime = null;
                lifetime?.Cancel();
                lifetime?.Dispose();
                _recommendedReadLifetime = _featureReadLifetime = null;
                foreach (var row in _recommended) row.Icon = null;
                ListAllFeatures.IsEnabled = true;
            };
        }

        // ΔΙΟΡΘΩΣΗ (χρήστης ανέφερε: "ενώ έχω εγκατεστημένο το Chrome, στις προτεινόμενες εμφανίζεται
        // πως δεν είναι") - το "winget list --id X --exact" ΔΕΝ βρίσκει πάντα εφαρμογές που ΕΙΝΑΙ
        // πράγματι εγκατεστημένες (π.χ. αν εγκαταστάθηκαν με άλλον τρόπο εκτός winget, ή λόγω γνωστού
        // quirk όπου το winget δεν αντιστοιχίζει πάντα σωστά ID↔εγκατεστημένο πακέτο όταν η ίδια η
        // εφαρμογή τρέχει elevated). Τώρα ελέγχεται ΚΑΙ το μητρώο Uninstall (ίδιος μηχανισμός με το
        // AppIconService - ανεξάρτητος από winget/elevation) ως δεύτερο, ανεξάρτητο σήμα - "εγκατεστημένη"
        // αν ΤΟ ΕΝΑ ΑΠΟ ΤΑ ΔΥΟ το επιβεβαιώνει, πιο ανθεκτικό από το να βασίζεται μόνο στο winget.
        private async System.Threading.Tasks.Task CheckRecommendedInstalledAsync(bool refresh = false)
        {
            if (_recommendedBusy || _inventoryLifetime is not { IsCancellationRequested: false } lifetime ||
                _recommendedReadLifetime != null || !ListRecommended.IsVisible) return;
            var ct = lifetime.Token;
            _recommendedReadLifetime = lifetime;
            try
            {
                TxtRecommendedStatus.Text = LanguageService.T("Bloatware_CheckingInstalled");
                // Stop requesting new decodes on navigation; the shared cache
                // retains ownership of a decode already in progress.
                foreach (var row in _recommended)
                {
                    if (!InventoryCurrent(lifetime)) return;
                    var icon = await LogoCacheService.GetLogoAsync(row.App.WingetId).WaitAsync(ct);
                    if (!InventoryCurrent(lifetime)) return;
                    row.Icon = icon;
                }
                var inventory = await RecommendedInventoryService.GetAsync(refresh, ct);
                if (!InventoryCurrent(lifetime)) return;
                foreach (var row in _recommended)
                    row.InstalledState = inventory.TryGetValue(row.App.WingetId, out var state) ? state : null;
                TxtRecommendedStatus.Text = _recommended.Any(row => row.InstalledState == null)
                    ? LanguageService.T("Bloatware_SomeUnconfirmed")
                    : LanguageService.T("Bloatware_ReadyDot");
            }
            catch (System.OperationCanceledException) when (ct.IsCancellationRequested) { }
            catch (System.Exception ex)
            {
                if (InventoryCurrent(lifetime)) TxtRecommendedStatus.Text = UserError.Text(ex);
            }
            finally
            {
                if (ReferenceEquals(_recommendedReadLifetime, lifetime)) _recommendedReadLifetime = null;
            }
        }

        private async void BtnRefreshRecommended_Click(object sender, RoutedEventArgs e)
            => await CheckRecommendedInstalledAsync(refresh: true);

        private static string BuiltinTitle(BuiltinAppRow row) => row.Name;

        private static StatusService.Part BuiltinName(BuiltinAppRow row) => row.Key switch
        {
            "BingNews" => StatusService.Part.Key("Bloatware_NewsWeather"),
            "PhotoViewer" => StatusService.Part.Key("Bloatware_PhotoViewerClassic"),
            _ => StatusService.Part.Literal(row.Name)
        };

        private static StatusService.Part[] AppResult(StatusService.Part name, string key) =>
            new[] { name, StatusService.Part.Key(key) };

        internal static string RecommendedOutcomeKey(bool commandOk, bool? observed, bool expected) =>
            !commandOk ? "Bloatware_FailedSuffix" :
            observed != expected ? "Bloatware_InstallStateUnconfirmed" :
            expected ? "Bloatware_CompletedSuffix" : "Bloatware_RemovedSuffix";

        private async void BtnBuiltinInstall_Click(object sender, RoutedEventArgs e)
            => await ChangeBuiltinAsync(sender, install: true);

        private async void BtnBuiltinRemove_Click(object sender, RoutedEventArgs e)
            => await ChangeBuiltinAsync(sender, install: false);

        private async System.Threading.Tasks.Task ChangeBuiltinAsync(object sender, bool install)
        {
            if (_builtinBusy || sender is not Button { Tag: BuiltinAppRow row } button) return;
            _builtinBusy = true;
            button.IsEnabled = false;
            var name = BuiltinName(row);
            var prefix = install ? "Bloatware_InstallingPrefix" : "Bloatware_RemovingPrefix";
            var start = new[] { StatusService.Part.Key(prefix), name, StatusService.Part.Literal("...") };
            TxtBuiltinStatus.Text = StatusService.RenderParts(start);
            using var activity = StatusService.BeginPartsScope(start);
            try
            {
                bool ok = install ? row.Key switch
                {
                    "Copilot" => await BloatwareService.InstallAppxAsync("Copilot", "9NXTC3B7QF27"),
                    "XboxGamingOverlay" => await BloatwareService.InstallAppxAsync("XboxGamingOverlay", "9NZKPSTSNW4P"),
                    "BingNews" => await BloatwareService.InstallAppxAsync("BingNews", "9WZDNCRFHVFW"),
                    "WMP" => await BloatwareService.InstallWindowsMediaPlayerAsync(),
                    "HEVCVideoExtensions" => await BloatwareService.InstallAppxAsync("HEVCVideoExtensions", "9N4WGH0Z6VHQ"),
                    "PhotoViewer" => BloatwareService.InstallPhotoViewer(),
                    _ => false,
                } : row.Key switch
                {
                    "WMP" => await BloatwareService.RemoveWindowsMediaPlayerAsync(),
                    "PhotoViewer" => BloatwareService.RemovePhotoViewer(),
                    _ => await BloatwareService.RemoveAppxAsync(row.Key),
                };
                var result = AppResult(name, ok
                    ? install ? "Bloatware_CompletedSuffix" : "Bloatware_RemovedSuffix"
                    : install ? "Bloatware_FailedManualSuffix" : "Bloatware_FailedSuffix");
                activity.EndParts(result);
                if (IsLoaded) TxtBuiltinStatus.Text = StatusService.RenderParts(result);
            }
            catch (Exception ex)
            {
                activity.EndParts(UserError.StatusParts(ex));
                if (IsLoaded) TxtBuiltinStatus.Text = UserError.Text(ex);
            }
            finally
            {
                RecommendedInventoryService.Invalidate();
                _builtinBusy = false;
                button.IsEnabled = true;
            }
        }

        private async void BtnRecommendedToggle_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button { Tag: RecommendedAppRow row } button || _recommendedBusy || _recommendedReadLifetime != null) return;
            _recommendedBusy = true;
            button.SetCurrentValue(UIElement.IsEnabledProperty, false);
            using var busy = StatusService.BeginScope(row.App.Title);
            try
            {
                if (row.InstalledState == null)
                {
                    row.InstalledState = await BloatwareService.ProbeInstalledAsync(row.App.WingetId);
                    var observation = row.InstalledState == null
                        ? new[] { StatusService.Part.Key("Bloatware_InstallStateUnconfirmed") }
                        : new[] { StatusService.Part.Key(row.InstalledState == true ? "Suite_InstalledNoVer" : "Suite_NotInstalled"),
                            StatusService.Part.Literal(": " + row.App.Title) };
                    busy.EndParts(observation);
                    if (IsLoaded) TxtRecommendedStatus.Text = StatusService.RenderParts(observation);
                    return;
                }
                if (row.IsInstalled && BloatwareProtection.IsRuntimeId(row.App.WingetId)) return;
                if (row.IsInstalled && ThemedMessageBox.Show(LanguageService.T("Bloatware_UninstallConfirmPrefix") + row.App.Title + LanguageService.T("Bloatware_UninstallConfirmSuffix"), LanguageService.T("Bloatware_ConfirmTitle"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
                bool expectedInstalled = !row.IsInstalled;
                var ok = row.IsInstalled
                    ? await BloatwareService.WingetUninstallAsync(row.App.WingetId)
                    : row.App.WingetId == "CodecGuide.K-LiteCodecPack.Mega"
                        ? await BloatwareService.InstallKLiteAsync()
                        : await BloatwareService.WingetInstallAsync(row.App.WingetId);
                RecommendedInventoryService.Invalidate();
                row.InstalledState = await BloatwareService.ProbeInstalledAsync(row.App.WingetId);
                string key = RecommendedOutcomeKey(ok, row.InstalledState, expectedInstalled);
                var outcome = key == "Bloatware_InstallStateUnconfirmed"
                    ? new[] { StatusService.Part.Literal(row.App.Title + ": "), StatusService.Part.Key(key) }
                    : AppResult(StatusService.Part.Literal(row.App.Title), key);
                busy.EndParts(outcome);
                if (IsLoaded) TxtRecommendedStatus.Text = StatusService.RenderParts(outcome);
                if (!ok && IsLoaded) ThemedMessageBox.Show($"{LanguageService.T("Bloatware_ActionFailedPrefix")}{row.App.Title}{LanguageService.T("Bloatware_ActionFailedSuffix")}", LanguageService.T("Bloatware_ErrorTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            catch (System.Exception ex) { busy.EndParts(UserError.StatusParts(ex)); if (IsLoaded) TxtRecommendedStatus.Text = UserError.Text(ex); }
            finally { RecommendedInventoryService.Invalidate(); button.SetCurrentValue(UIElement.IsEnabledProperty, row.CanToggle); _recommendedBusy = false; }
        }

        private async void BtnInstallGroup_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button { Tag: string groupName } button || _recommendedBusy || _recommendedReadLifetime != null) return;
            var toInstall = _recommended.Where(r => r.App.Group == groupName && r.InstalledState == false).ToList();
            if (toInstall.Count == 0) return;
            if (ThemedMessageBox.Show($"{LanguageService.T("Bloatware_InstallAllConfirmPrefix")}{toInstall.Count}{LanguageService.T("Bloatware_InstallAllConfirmSuffix")}",
                    LanguageService.T("Bloatware_ConfirmTitle"), MessageBoxButton.YesNo, MessageBoxImage.Information) != MessageBoxResult.Yes) return;
            _recommendedBusy = true;
            button.IsEnabled = false;
            using var busy = StatusService.BeginKeyScope("Bloatware_Install");
            var failed = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (var row in toInstall)
                {
                    var ok = row.App.WingetId == "CodecGuide.K-LiteCodecPack.Mega"
                        ? await BloatwareService.InstallKLiteAsync()
                        : await BloatwareService.WingetInstallAsync(row.App.WingetId);
                    row.InstalledState = null;
                    if (!ok) failed.Add(row.App.WingetId);
                }
                RecommendedInventoryService.Invalidate();
                var inventory = await RecommendedInventoryService.GetAsync(refresh: true);
                foreach (var row in _recommended)
                    row.InstalledState = inventory.TryGetValue(row.App.WingetId, out var state) ? state : null;
                // Exit code is not proof of installation. A fresh inventory
                // determines which successful commands actually changed state.
                var uncertain = toInstall.Count(row => row.InstalledState == null && !failed.Contains(row.App.WingetId));
                foreach (var row in toInstall.Where(row => row.InstalledState == false))
                    failed.Add(row.App.WingetId);
                int confirmed = toInstall.Count - failed.Count - uncertain;
                var outcome = new List<StatusService.Part>
                {
                    StatusService.Part.Literal(confirmed.ToString()), StatusService.Part.Key("Bloatware_CompletedSuffix"),
                    StatusService.Part.Literal(" " + failed.Count), StatusService.Part.Key("Bloatware_InstallAllFailedSuffix")
                };
                if (uncertain > 0)
                {
                    outcome.Add(StatusService.Part.Literal(" " + uncertain + ": "));
                    outcome.Add(StatusService.Part.Key("Bloatware_InstallStateUnconfirmed"));
                }
                busy.EndParts(outcome);
                if (IsLoaded) TxtRecommendedStatus.Text = StatusService.RenderParts(outcome);
                if (failed.Count > 0 && IsLoaded) ThemedMessageBox.Show($"{failed.Count}{LanguageService.T("Bloatware_InstallAllFailedSuffix")}", LanguageService.T("Bloatware_ErrorTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            catch (System.Exception ex) { busy.EndParts(UserError.StatusParts(ex)); if (IsLoaded) TxtRecommendedStatus.Text = UserError.Text(ex); }
            finally { RecommendedInventoryService.Invalidate(); button.IsEnabled = true; _recommendedBusy = false; }
        }

        private void BtnOpenUwpManager_Click(object sender, RoutedEventArgs e)
        {
            var window = new UwpAppManagerWindow { Owner = Window.GetWindow(this) };
            window.ShowDialog();
        }

        // ΝΕΟ - roadmap "Διασταύρωση με εκκίνηση" - σήμανση εγκατεστημένων εφαρμογών που είναι ΕΠΙΣΗΣ
        // ρυθμισμένες να τρέχουν στην εκκίνηση, με ασαφή αντιστοίχιση ονόματος (η ίδια εφαρμογή συχνά
        // εμφανίζεται με ελαφρώς διαφορετικό όνομα στο Uninstall registry έναντι στο Run key).
        private async void BtnRefreshInstalledApps_Click(object sender, RoutedEventArgs e)
        {
            if (_deepUninstallBusy) return;
            _deepUninstallBusy = true;
            if (sender is Button button) button.IsEnabled = false;
            using var busy = StatusService.BeginKeyScope("Bloatware_LoadingInstalled");
            try
            {
                var startupItems = await SystemService.LoadStartupItemsAsync();
                var apps = await BloatwareService.LoadInstalledAppsAsync();
                // Decode at most 128 real local icons, sequentially off the UI thread.
                // Frozen images are bounded by this snapshot; no independent registry scan.
                var lifetime = _inventoryLifetime;
                if (lifetime == null || !InventoryCurrent(lifetime)) return;
                var ct = lifetime.Token;
                var icons = await System.Threading.Tasks.Task.Run(() =>
                {
                    var found = new Dictionary<string, System.Windows.Media.ImageSource?>(System.StringComparer.OrdinalIgnoreCase);
                    foreach (var path in apps.Select(a => a.IconPath).OfType<string>().Distinct(System.StringComparer.OrdinalIgnoreCase).Take(128))
                    {
                        ct.ThrowIfCancellationRequested();
                        if (MaintenancePaths.IsOrdinaryLocalPath(path, allowRemovable: false))
                            found[path] = AppIconService.GetIconForFile(path);
                    }
                    return found;
                }, ct);
                if (!InventoryCurrent(lifetime)) return;
                _installedApps.Clear();
                foreach (var app in apps)
                {
                    var alsoAtStartup = app.DisplayName.Length >= 4 && startupItems.Any(s =>
                        s.Name.Length >= 4 &&
                        (app.DisplayName.Contains(s.Name, System.StringComparison.CurrentCultureIgnoreCase) ||
                         s.Name.Contains(app.DisplayName, System.StringComparison.CurrentCultureIgnoreCase)));
                    _installedApps.Add(new DeepUninstallRow(app, alsoAtStartup) { Icon = app.IconPath != null && icons.TryGetValue(app.IconPath, out var icon) ? icon : null });
                }
                busy.EndParts(new[] { StatusService.Part.Key("Uwp_FoundPrefix"), StatusService.Part.Literal(apps.Count.ToString()), StatusService.Part.Key("Uwp_FoundSuffix") });
            }
            catch (Exception ex) { busy.EndParts(UserError.StatusParts(ex)); }
            finally
            {
                if (sender is Button b) b.IsEnabled = true;
                _deepUninstallBusy = false;
            }
        }

        private static bool s_usageReviewBusy;

        private async void BtnUsageReview_Click(object sender, RoutedEventArgs e)
        {
            if (s_usageReviewBusy || _deepUninstallBusy) return;
            var title = LanguageService.T("Bloatware_UsageTitle");
            var notice = LanguageService.T("Bloatware_UsageConsent");
            if (ThemedMessageBox.Show(notice, title, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            s_usageReviewBusy = true;
            BtnUsageReview.IsEnabled = false;
            using var busy = StatusService.BeginKeyScope("Bloatware_UsageTitle");
            try
            {
                var apps = await BloatwareService.LoadInstalledAppsAsync();
                var result = await System.Threading.Tasks.Task.Run(() => AppUsageReview.Read(apps));
                busy.EndKey(result == null ? "Bloatware_UsageUnavailable" : result.Count == 0 ? "Bloatware_UsageEmpty" : "Bloatware_UsageResults");
                if (!IsLoaded) return;
                var text = result == null
                    ? LanguageService.T("Bloatware_UsageUnavailable")
                    : result.Count == 0
                        ? LanguageService.T("Bloatware_UsageEmpty")
                        : LanguageService.T("Bloatware_UsageResults") +
                          "\n\n" + string.Join("\n", result.Select(row => row.Name + " · " + row.LastObservedUtc.ToLocalTime().ToString("d")));
                ThemedMessageBox.Show(text, title, MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex) { busy.EndParts(UserError.StatusParts(ex)); if (IsLoaded) ThemedMessageBox.Show(LanguageService.T("Opt_Unknown"), title, MessageBoxButton.OK, MessageBoxImage.Warning); }
            finally { BtnUsageReview.IsEnabled = true; s_usageReviewBusy = false; }
        }

        private bool _deepUninstallBusy;

        private async void BtnDeepUninstall_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button { Tag: DeepUninstallRow row } button || _deepUninstallBusy || row.IsProtected) return;
            var question = $"{LanguageService.T("Bloatware_UninstallConfirmPrefix")}{row.App.DisplayName}{LanguageService.T("Bloatware_UninstallConfirmSuffix")}";
            question += "\n\n" + row.Reason + "\n" + LanguageService.T("Blt_RecoveryUnknown");
            if (row.App.MachineProductCode == null)
                question += "\n\n" + LanguageService.T("Bloatware_UninstallSettings");
            if (ThemedMessageBox.Show(question, LanguageService.T("Bloatware_ConfirmTitle"),
                    MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;

            _deepUninstallBusy = true;
            button.IsEnabled = false;
            using var busy = StatusService.BeginKeyScope("Sys_CreatingRestorePoint");
            try
            {
                if (row.App.MachineProductCode != null &&
                    await RestoreGuardService.EnsureRecentAsync() == RestoreGuardResult.Failed)
                {
                    busy.EndKey("Bloatware_UninstallRestoreFailed");
                    ThemedMessageBox.Show(LanguageService.T("Bloatware_UninstallRestoreFailed"), "GearWin", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                busy.UpdateParts(StatusService.Part.Key("Bloatware_Uninstall"), StatusService.Part.Literal(" " + row.App.DisplayName + "..."));
                var result = await SafeUninstallService.UninstallAsync(row.App);
                RecommendedInventoryService.Invalidate();
                if (result.State != SafeUninstallService.Outcome.Removed)
                {
                    string key = result.State switch
                    {
                        SafeUninstallService.Outcome.WindowsSettingsOpened => "Bloatware_UninstallSettingsOpened",
                        SafeUninstallService.Outcome.RestartRequired => "Bloatware_UninstallRestart",
                        SafeUninstallService.Outcome.NotVerified => "Bloatware_UninstallUnverified",
                        _ => "Bloatware_UninstallFailed"
                    };
                    string suffix = key == "Bloatware_UninstallFailed" && result.ExitCode is int code ? $" ({code})" : "";
                    string message = LanguageService.T(key) + suffix;
                    busy.EndKeySuffix(key, suffix);
                    ThemedMessageBox.Show(message, "GearWin", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }

                _installedApps.Remove(row);
                var residuals = await System.Threading.Tasks.Task.Run(() => BloatwareService.FindResidualFolders(row.App.DisplayName));
                if (residuals.Count > 0)
                {
                    var note = LanguageService.T("Bloatware_ResidualAdvisory");
                    ThemedMessageBox.Show(note + "\n\n" + string.Join("\n", residuals),
                        LanguageService.T("Bloatware_ResidualFilesTitle"), MessageBoxButton.OK, MessageBoxImage.Information);
                }
                busy.EndKey("Bloatware_UninstallVerified");
            }
            catch (Exception ex) { busy.EndParts(UserError.StatusParts(ex)); }
            finally { button.IsEnabled = true; _deepUninstallBusy = false; }
        }

        // ===== Πρόσθετες Λειτουργίες Windows (ενοποιημένη λίστα - βλ. σχόλιο στο XAML) =====

        private void LoadPopularFeatureChips()
        {
            // ΔΙΟΡΘΩΣΗ (χρήστης ζήτησε: "κάνε τα κουμπιά πιο φαρδιά και πλατιά στις πρόσθετες
            // λειτουργίες των windows") - μεγαλύτερο Padding/FontSize ώστε τα chips να είναι πιο
            // άνετα/ευανάγνωστα - το WrapPanel γύρω τους ήδη τυλίγει σε νέα γραμμή όποτε χρειάζεται,
            // οπότε δεν υπάρχει κίνδυνος περικοπής, απλά πιο άνετο μέγεθος ανά chip.
            foreach (var f in AdvancedToolsService.CuratedFeatures)
            {
                var btn = new Button
                {
                    Content = f.DisplayName,
                    Style = (Style)FindResource("AccentButtonStyle"),
                    FontSize = 15,
                    Padding = new Thickness(24, 13, 24, 13),
                    Margin = new Thickness(0, 0, 10, 10),
                    Tag = f.DisplayName,
                };
                btn.Click += (_, _) => { TxtAllFeaturesSearch.Text = (string)btn.Tag; };
                PanelPopularFeatures.Children.Add(btn);
            }
        }

        private async void BtnRefreshAllFeatures_Click(object sender, RoutedEventArgs e) => await RefreshAllFeaturesAsync(silent: false);

        private async System.Threading.Tasks.Task RefreshAllFeaturesAsync(bool silent)
        {
            if (_inventoryLifetime is not { IsCancellationRequested: false } lifetime ||
                s_featureMutationBusy || _featureReadLifetime != null || !ListAllFeatures.IsVisible) return;
            var ct = lifetime.Token;
            _featureReadLifetime = lifetime;
            ListAllFeatures.IsEnabled = false;
            using var busy = StatusService.BeginKeyScope("Adv_ScanningFeatures", background: silent);
            try
            {
                // All view instances use the same actual read, including a
                // request still running after its first view was unloaded.
                if (s_featureRead is not { IsCompleted: false })
                {
                    if (silent)
                    {
                        var now = System.Environment.TickCount64;
                        if (!AutomaticFeatureReadDue(now, s_lastAutomaticFeatureRead)) return;
                        var lease = GearWinCore.TryEnterBackground(CoreWork.Diagnostics);
                        if (lease == null) return; // optional work never waits behind user work
                        s_lastAutomaticFeatureRead = now;
                        s_featureRead = RunAutomaticFeatureReadAsync(lease);
                    }
                    else s_featureRead = GearWinCore.RunAsync(CoreWork.Diagnostics, AdvancedToolsService.ScanAllFeaturesAsync);
                }
                var (scanned, error) = await s_featureRead.WaitAsync(ct);
                if (!InventoryCurrent(lifetime)) { if (!silent) busy.EndKey("Err_Cancelled"); return; }
                if (scanned == null)
                {
                    if (!silent) busy.EndKey("Adv_FeatureScanFailed");
                    if (!silent)
                        ThemedMessageBox.Show(string.IsNullOrWhiteSpace(error) ? LanguageService.T("Adv_FeatureScanFailed")
                            : $"{LanguageService.T("Adv_FeatureScanFailed")}\n\n{error}",
                            LanguageService.T("Adv_ErrorTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                var curatedNames = AdvancedToolsService.CuratedFeatures.ToDictionary(item => item.FeatureName, item => item.DisplayName);
                _allFeatures = scanned.Select(item => new AllFeatureRow(item.FeatureName,
                        curatedNames.TryGetValue(item.FeatureName, out var friendly) ? friendly : item.FeatureName)
                        { IsEnabled = item.StateKnown ? item.Enabled : null, CanChange = item.StateKnown })
                    .OrderBy(item => item.DisplayName).ToList();
                UpdateAllFeaturesDisplay();
                if (!silent) busy.EndLabeledKey("Adv_ScanningFeatures", true, ": ",
                    scanned.All(item => item.StateKnown) ? "Sys_Completed" : "Sys_DiagnosticIncomplete");
            }
            catch (System.OperationCanceledException) when (ct.IsCancellationRequested) { if (!silent) busy.EndKey("Err_Cancelled"); }
            catch (System.Exception ex)
            {
                if (!silent) busy.EndParts(UserError.StatusParts(ex, "Adv_FeatureScanFailed"));
                if (InventoryCurrent(lifetime))
                {
                    if (!silent) ThemedMessageBox.Show(UserError.Text(ex), LanguageService.T("Adv_ErrorTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
            finally
            {
                if (ReferenceEquals(_featureReadLifetime, lifetime))
                {
                    _featureReadLifetime = null;
                    ListAllFeatures.IsEnabled = true;
                }
            }
        }

        private void TxtAllFeaturesSearch_TextChanged(object sender, TextChangedEventArgs e) => UpdateAllFeaturesDisplay();

        private void UpdateAllFeaturesDisplay()
        {
            _displayedFeatures.Clear();
            var term = TxtAllFeaturesSearch.Text?.Trim() ?? "";
            foreach (var f in _allFeatures.Where(f => term == "" || f.DisplayName.Contains(term, System.StringComparison.OrdinalIgnoreCase) || f.FeatureName.Contains(term, System.StringComparison.OrdinalIgnoreCase)).Take(100))
                _displayedFeatures.Add(f);
        }

        // ΔΙΟΡΘΩΣΗ (χρήστης ανέφερε: "όταν επιλέγω κάτι για προσθήκη δεν εμφανίζεται μπάρα προόδου" +
        // "επέλεξα εγκατάσταση του .NET Framework 3.5 και μετά το popup μήνυμα δεν βλέπω να γίνεται
        // εγκατάσταση") - 3 πραγματικά bugs εντοπίστηκαν εδώ:
        // 1) Καμία μπάρα προόδου δεν υπήρχε για αυτή τη λειτουργία (βλ. νέο ProgressOptionalFeature
        //    στο XAML) - μόνο το γενικό status-bar spinner, εύκολο να μην το προσέξει κανείς.
        // 2) Το αποτέλεσμα του SetFeatureEnabledAsync (bool επιτυχίας/αποτυχίας) ΑΓΝΟΟΥΝΤΑΝ εντελώς -
        //    αν το powershell command απέτυχε (π.χ. NetFx3 χρειάζεται πρόσβαση στο Windows Update και
        //    δεν την είχε), ο χρήστης ΔΕΝ έβλεπε ΚΑΝΕΝΑ μήνυμα σφάλματος και το toggle παρέμενε στη
        //    "επιτυχημένη" θέση παρόλο που η λειτουργία ΔΕΝ άλλαξε πραγματικά στο σύστημα.
        // 3) Το .NET Framework 3.5 ειδικά αποτυγχάνει συχνά χωρίς σύνδεση στο διαδίκτυο (χρειάζεται
        //    Windows Update ως πηγή) - τώρα το μήνυμα σφάλματος περιλαμβάνει μια στοχευμένη υπόδειξη
        //    ΜΟΝΟ για αυτή τη λειτουργία (Adv_FeatureNetFx3Hint).
        private async void ToggleAllFeature_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not ToggleButton { Tag: AllFeatureRow row }) return;
            if (row.IsEnabled is not bool targetState) return;
            if (s_featureMutationBusy || !row.CanChange) { row.IsEnabled = !targetState; return; }
            if (ThemedMessageBox.Show($"{(targetState ? LanguageService.T("Adv_FeatureEnable") : LanguageService.T("Adv_FeatureDisable"))}{LanguageService.T("Adv_FeatureConfirmMid")}{row.DisplayName}{LanguageService.T("Adv_FeatureConfirmSuffix")}",
                    LanguageService.T("Adv_ConfirmTitle"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            {
                row.IsEnabled = !targetState;
                return;
            }
            s_featureMutationBusy = true;
            row.CanChange = false;
            ListAllFeatures.IsEnabled = false;
            ProgressOptionalFeature.Visibility = Visibility.Visible;
            using var activity = StatusService.BeginPartsScope(StatusService.Part.Key(targetState ? "Adv_FeatureEnable" : "Adv_FeatureDisable"), StatusService.Part.Literal(" " + row.FeatureName));
            bool success = false;
            try
            {
                success = await AdvancedToolsService.SetFeatureEnabledAsync(row.FeatureName, targetState);
                activity.EndLabeledKey(row.FeatureName, false, ": ", success ? "Sys_Completed" : "Adv_FeatureToggleFailed");
            }
            catch (System.Exception ex) { activity.EndParts(UserError.StatusParts(ex)); }
            finally
            {
                ProgressOptionalFeature.Visibility = Visibility.Collapsed;
                // A failed command/readback does not establish the old state.
                // Keep this row unavailable until a new explicit inventory read.
                row.CanChange = success;
                s_featureMutationBusy = false;
                ListAllFeatures.IsEnabled = true;
            }
            if (!success)
            {
                row.IsEnabled = null; // a failed readback cannot establish either state
                if (!IsLoaded) return;
                var msg = LanguageService.T("Adv_FeatureToggleFailed") + " " + LanguageService.T("Sys_DiagnosticIncomplete");
                if (row.FeatureName == "NetFx3") msg += LanguageService.T("Adv_FeatureNetFx3Hint");
                ThemedMessageBox.Show(msg, LanguageService.T("Adv_ErrorTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
    }

    public class AllFeatureRow : INotifyPropertyChanged
    {
        public string FeatureName { get; }
        // Φιλικό όνομα για τις γνωστές λειτουργίες (πρώην ξεχωριστή "curated" λίστα, τώρα ενοποιημένη
        // εδώ) - αλλιώς το ίδιο το τεχνικό FeatureName (π.χ. "TelnetClient").
        public string DisplayName { get; }
        private bool? _isEnabled;
        public bool? IsEnabled { get => _isEnabled; set { _isEnabled = value; PropertyChanged?.Invoke(this, new(nameof(IsEnabled))); } }
        private bool _canChange = true;
        public bool CanChange { get => _canChange; set { _canChange = value; PropertyChanged?.Invoke(this, new(nameof(CanChange))); } }
        public AllFeatureRow(string featureName, string displayName) { FeatureName = featureName; DisplayName = displayName; }
        public event PropertyChangedEventHandler? PropertyChanged;
    }

    public record BuiltinAppRow(string Name, string Key);

    public class RecommendedAppRow : INotifyPropertyChanged
    {
        public RecommendedApp App { get; }
        private bool? _installedState;
        public bool? InstalledState
        {
            get => _installedState;
            set { _installedState = value; PropertyChanged?.Invoke(this, new(nameof(InstalledState))); PropertyChanged?.Invoke(this, new(nameof(IsInstalled))); PropertyChanged?.Invoke(this, new(nameof(ButtonLabel))); PropertyChanged?.Invoke(this, new(nameof(AccessibleActionName))); PropertyChanged?.Invoke(this, new(nameof(CanToggle))); PropertyChanged?.Invoke(this, new(nameof(StateLabel))); }
        }
        public bool IsInstalled { get => InstalledState == true; set => InstalledState = value; }
        public string StateLabel => LanguageService.T(InstalledState == null ? "Opt_Unknown" : IsInstalled ? "Suite_InstalledNoVer" : "Suite_NotInstalled");
        public bool CanToggle => !(IsInstalled && BloatwareProtection.IsRuntimeId(App.WingetId));
        public string ButtonLabel => !CanToggle ? LanguageService.T("Uwp_Protected") : InstalledState == null
            ? LanguageService.T("Bloatware_VerifyState")
            : IsInstalled ? LanguageService.T("Bloatware_Uninstall") : LanguageService.T("Bloatware_Install");
        public string AccessibleActionName => $"{ButtonLabel}: {App.Title}";
        public Visibility IconFallbackVisibility => _icon == null ? Visibility.Visible : Visibility.Collapsed;

        // Ρητό αίτημα χρήστη: "βάλε τα logos των εφαρμογών" - πραγματικό εικονίδιο ΜΟΝΟ αν η εφαρμογή
        // είναι ήδη εγκατεστημένη (βλ. AppIconService.FindInstalledIconPath) - καμία τοπική πηγή
        // λογότυπου υπάρχει για ΜΗ εγκατεστημένες εφαρμογές χωρίς λήψη από το διαδίκτυο.
        private System.Windows.Media.ImageSource? _icon;
        public System.Windows.Media.ImageSource? Icon
        {
            get => _icon;
            set { _icon = value; PropertyChanged?.Invoke(this, new(nameof(Icon))); PropertyChanged?.Invoke(this, new(nameof(IconFallbackVisibility))); }
        }

        public RecommendedAppRow(RecommendedApp app) => App = app;
        public event PropertyChangedEventHandler? PropertyChanged;
    }

    // Εικονίδιο ανά κατηγορία προτεινόμενων εφαρμογών (port του ps1's ξεχωριστό IconType ανά ομάδα,
    // ~14761-14792) - χρησιμοποιείται στο GroupStyle.HeaderTemplate του ListRecommended.
    public class GroupHeaderIconConverter : IValueConverter
    {
        // Κλειδί = ουδέτερο-ως-προς-γλώσσα RecommendedApp.Group (βλ. BloatwareService.RecommendedApps).
        private static readonly System.Collections.Generic.Dictionary<string, string> Groups = new()
        {
            ["Browsers"] = "Bloatware_GroupBrowsers",
            ["Compression"] = "Bloatware_GroupCompression",
            ["Multimedia"] = "Bloatware_GroupMultimedia",
            ["Communication"] = "Bloatware_GroupCommunication",
            ["Tools"] = "Bloatware_GroupTools",
            ["Documents"] = "Bloatware_GroupDocuments",
            ["SystemLibs"] = "Bloatware_GroupSystemLibs",
        };

        public object Convert(object? value, System.Type targetType, object parameter, CultureInfo culture)
        {
            var key = value as string ?? "";
            return Groups.TryGetValue(key, out var g) ? LanguageService.T(g) : key;
        }

        public object ConvertBack(object value, System.Type targetType, object parameter, CultureInfo culture) =>
            throw new System.NotSupportedException();
    }

    public sealed class BloatwareGroupGlyphConverter : IValueConverter
    {
        public object Convert(object value, System.Type targetType, object parameter, CultureInfo culture) => (value as string) switch
        {
            "Browsers" => GlyphKind.Globe, "Compression" => GlyphKind.Package,
            "Multimedia" => GlyphKind.Play, "Communication" => GlyphKind.Phone,
            "Tools" => GlyphKind.Tools, "Documents" => GlyphKind.Document,
            "SystemLibs" => GlyphKind.Shield, _ => GlyphKind.Package
        };
        public object ConvertBack(object value, System.Type targetType, object parameter, CultureInfo culture) => throw new System.NotSupportedException();
    }

    public sealed class BloatwareTileWidthConverter : IValueConverter
    {
        internal static int Columns(double width) => width >= 1080 ? 3 : width >= 720 ? 2 : 1;
        internal static double TileWidth(double width) => double.IsFinite(width) && width > 0
            ? System.Math.Max(180, (width - 18) / Columns(width) - 6) : 320;
        public object Convert(object value, System.Type targetType, object parameter, CultureInfo culture) =>
            TileWidth(value is double width ? width : 0);
        public object ConvertBack(object value, System.Type targetType, object parameter, CultureInfo culture) => throw new System.NotSupportedException();
    }

    public record DeepUninstallRow(InstalledApp App, bool AlsoRunsAtStartup = false)
    {
        public System.Windows.Media.ImageSource? Icon { get; init; }
        public Visibility IconFallbackVisibility => Icon == null ? Visibility.Visible : Visibility.Collapsed;
        public string VersionLabel => LanguageService.T("Opt_CurrentVersion") + (string.IsNullOrWhiteSpace(App.DisplayVersion) ? "—" : App.DisplayVersion);
        public System.Version VersionSort => System.Version.TryParse(App.DisplayVersion, out var version) ? version : new System.Version(0,0);
        public string PublisherLabel => string.IsNullOrWhiteSpace(App.Publisher) ? LanguageService.T("Opt_Unknown") : App.Publisher;
        public string Reason => LanguageService.T(BloatwareProtection.DesktopReasonKey(App));
        public bool IsProtected => BloatwareProtection.IsProtectedDesktop(App);
        public bool CanRemove => !IsProtected;
        public string ReviewLabel => LanguageService.T(IsProtected ? "Uwp_Protected" : "Uwp_Review");
    }
}
