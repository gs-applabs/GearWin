using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using OptimizerWpf.Services;
using OptimizerWpf.Views;

namespace OptimizerWpf.Views
{
    public partial class HomeView : UserControl
    {
        private void NestedScroll_PreviewMouseWheel(object sender, System.Windows.Input.MouseWheelEventArgs e) => NestedScrollHelper.Forward(sender, e);

        // ΝΕΟ - roadmap "Ομαλή μετάβαση τιμής στις ProgressBar" - οι μπάρες CPU/RAM/GPU/Δίσκου άλλαζαν
        // τιμή ακαριαία κάθε 1s ("τίναγμα") - σύντομο DoubleAnimation αντί για απευθείας SetValue.
        private static void SetMetricText(TextBlock block, string value)
        {
            if (!string.Equals(block.Text, value, StringComparison.Ordinal)) block.Text = value;
        }

        private void ClearHardwareTrends()
        {
            TrendCpu.Clear();
            TrendGpu.Clear();
            TrendRam.Clear();
            TrendDisk.Clear();
            ThermalCpu.Clear(); ThermalGpu.Clear(); ThermalRam.Clear(); ThermalDisk.Clear();
        }

        internal static bool HasBarMotion(ProgressBar bar) => VisualMotion.HasTransition(bar);

        internal static void StopBarMotion(ProgressBar bar) =>
            VisualMotion.StopTransition(bar, RangeBase.ValueProperty);

        internal static void AnimateBar(ProgressBar bar, double newValue)
        {
            var property = RangeBase.ValueProperty;
            var target = (double)bar.GetAnimationBaseValue(property);
            bool allowed = bar.IsLoaded && bar.IsVisible && bar.IsEnabled && VisualMotion.IsAllowed;
            if (!allowed) StopBarMotion(bar);
            if (Math.Abs(target - newValue) < 0.01) return;

            VisualMotion.Transition(bar, property, bar.Value, newValue, 180, allowed);
        }

        // Matches the WinForms app's periodic-refresh pattern (a Timer ticking on the UI thread,
        // reading already-computed values) - PerformanceCounter.NextValue() and
        // GlobalMemoryStatusEx are both fast, synchronous, safe to call directly on the Dispatcher
        // tick without a background thread.
        private readonly DispatcherTimer _refreshTimer;
        // ΔΙΟΡΘΩΣΗ (ρητό αίτημα χρήστη: "η ανανέωση των δίσκων να γίνεται όταν αλλάζει το ποσοστό,
        // δεν χρειάζεται live gauge, ελάφρυνση εφαρμογής") - ο χώρος δίσκου ΔΕΝ αλλάζει αισθητά μέσα
        // σε 1 δευτερόλεπτο σαν το CPU, οπότε δεν χρειάζεται να ξαναδιαβάζεται κάθε tick του γρήγορου
        // timer. Ξεχωριστός, πολύ πιο αραιός timer (20s) μόνο για τον δίσκο - CPU/RAM/GPU παραμένουν
        // στο γρήγορο 1s timer (αυτά ΕΙΝΑΙ πραγματικά live).
        private readonly DispatcherTimer _diskRefreshTimer;
        private IDisposable? _gpuSubscription;
        private IDisposable? _sensorSubscription;
        private bool _gpuReading;
        private readonly List<string> _drives = new();
        private int _driveIndex;
        private bool _diskTopologyDirty = true;
        private bool _diskTopologyReading;
        private bool _diskCapacityReading;
        private System.Windows.Interop.HwndSource? _diskMessageSource;

        // ΝΕΟ (χρήστης ζήτησε: "graph δίπλα στο δίκτυο, όπως στη Διαχείριση Εργασιών") - κυλιόμενο
        // ιστορικό throughput (bytes/sec), ίδιο μέγεθος παραθύρου με τα sparklines της Διαχείρισης
        // Εργασιών (~αρκετά δευτερόλεπτα ιστορικού, όχι ώρες).
        private readonly Queue<double> _netSamples = new();
        private const int NetSampleCap = 40;
        private long? _lastNetBytes;
        private long _lastNetTime;
        private long _networkGeneration;
        private bool _networkSampleReading;

        // Native workers outlive their callers, but must never own a retired view.
        private static readonly HomeNativeReadSlot<int, (long Bytes, long At)> NetworkSamples = new(static _ =>
            (NetworkService.GetTotalNetworkBytes(), Environment.TickCount64));
        private static readonly HomeNativeReadSlot<long, List<string>> DiskTopology = new(static _ => ReadAvailableDrives());
        private static readonly HomeNativeReadSlot<(long Topology, string Drive), (long Total, long Free)?> DiskCapacity =
            new(static key => ReadDiskCapacity(key.Drive));

        // Responsive layout reuses the same card instances, bindings and sensor subscriptions.
        internal static int HardwareColumnsFor(double width) =>
            !double.IsFinite(width) || width < 420 ? 1 : width < 840 ? 2 : 4;

        private static readonly string[] HardwareCardKeys = { "cpu", "gpu", "ram", "disk" };

        internal static IReadOnlyList<string> NormalizeWideCards(IEnumerable<string>? saved)
        {
            var known = (saved ?? Array.Empty<string>()).Take(32).ToHashSet(StringComparer.Ordinal);
            return HardwareCardKeys.Where(known.Contains).ToArray();
        }

        internal static IReadOnlyList<string> NormalizeHardwareOrder(IEnumerable<string>? saved) =>
            (saved ?? Array.Empty<string>()).Take(32).Where(key => HardwareCardKeys.Contains(key, StringComparer.Ordinal))
                .Concat(HardwareCardKeys).Distinct(StringComparer.Ordinal).ToArray();

        internal static IReadOnlyList<string> NormalizeHardwareHidden(IEnumerable<string>? saved) =>
            (saved ?? Array.Empty<string>()).Take(32).Where(key => HardwareCardKeys.Contains(key, StringComparer.Ordinal))
                .Distinct(StringComparer.Ordinal).Take(HardwareCardKeys.Length - 1).ToArray();

        internal static IReadOnlyList<(string Key, int Row, int Column, int Span)> PlanHardwareCards(
            int columns, IEnumerable<string>? wide, IEnumerable<string>? order = null, IEnumerable<string>? hidden = null)
        {
            columns = Math.Clamp(columns, 1, 4);
            var expanded = NormalizeWideCards(wide);
            var excluded = NormalizeHardwareHidden(hidden);
            var visible = NormalizeHardwareOrder(order).Where(key => !excluded.Contains(key)).ToArray();
            var positions = new List<(string Key, int Row, int Column, int Span)>();
            int row = 0, column = 0;
            foreach (var key in visible)
            {
                int span = columns > 1 && expanded.Contains(key) ? 2 : 1;
                if (column + span > columns) { row++; column = 0; }
                positions.Add((key, row, column, span));
                column += span;
                if (column == columns) { row++; column = 0; }
            }
            return positions;
        }

        private sealed record HardwareLayout(IReadOnlyList<string> Wide, IReadOnlyList<string> Order,
            IReadOnlyList<string> Hidden);

        private static HardwareLayout SavedHardwareLayout()
        {
            var settings = AppSettingsService.Current;
            var theme = ThemeManager.CurrentPair.DisplayName;
            List<string>? Get(Dictionary<string, List<string>>? map) =>
                map != null && map.TryGetValue(theme, out var saved) ? saved : null;
            return new(NormalizeWideCards(Get(settings.HardwareWideCards)),
                NormalizeHardwareOrder(Get(settings.HardwareCardOrder)), NormalizeHardwareHidden(Get(settings.HardwareHiddenCards)));
        }

        internal static void ReflowHardwareCards(Grid grid, double width, IEnumerable<string>? wide = null,
            IEnumerable<string>? order = null, IEnumerable<string>? hidden = null)
        {
            if (!double.IsFinite(width) || width <= 0 || grid.Children.Count != 4 ||
                grid.ColumnDefinitions.Count != 7 || grid.RowDefinitions.Count != 7) return;
            var excluded = NormalizeHardwareHidden(hidden);
            int columns = Math.Min(HardwareColumnsFor(width), HardwareCardKeys.Length - excluded.Count);
            var positions = PlanHardwareCards(columns, wide, order, excluded);
            int rows = positions.Max(p => p.Row) + 1;
            var star = new GridLength(1, GridUnitType.Star);
            var zero = new GridLength(0);
            var gap = new GridLength(12);
            for (int i = 0; i < 7; i++)
            {
                var column = i >= columns * 2 - 1 ? zero : i % 2 == 0 ? star : gap;
                var row = i >= rows * 2 - 1 ? zero : i % 2 == 0 ? GridLength.Auto : gap;
                if (grid.ColumnDefinitions[i].Width != column) grid.ColumnDefinitions[i].Width = column;
                if (grid.RowDefinitions[i].Height != row) grid.RowDefinitions[i].Height = row;
            }
            // Keep the original UI instances and hardware bindings intact.
            int[] visualOrder = { 0, 3, 1, 2 };
            for (int i = 0; i < visualOrder.Length; i++)
            {
                var card = grid.Children[visualOrder[i]];
                var key = HardwareCardKeys[i];
                var placement = positions.FirstOrDefault(p => p.Key == key);
                card.Visibility = placement.Key == null ? Visibility.Collapsed : Visibility.Visible;
                // Tab order follows the user-visible order, not the XAML declaration order.
                if (placement.Key == null) continue;
                KeyboardNavigation.SetTabIndex(card, placement.Row * 4 + placement.Column);
                int column = placement.Column * 2, row = placement.Row * 2;
                int span = placement.Span * 2 - 1;
                if (Grid.GetColumnSpan(card) != span) Grid.SetColumnSpan(card, span);
                if (Grid.GetColumn(card) != column) Grid.SetColumn(card, column);
                if (Grid.GetRow(card) != row) Grid.SetRow(card, row);
            }
        }

        private void HardwareCards_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (sender is Grid grid && e.WidthChanged)
            {
                var layout = SavedHardwareLayout();
                ReflowHardwareCards(grid, e.NewSize.Width, layout.Wide, layout.Order, layout.Hidden);
            }
        }

        internal void RefreshHardwareLayout()
        {
            var layout = SavedHardwareLayout();
            ReflowHardwareCards(HardwareCardsGrid, HardwareCardsGrid.ActualWidth, layout.Wide, layout.Order, layout.Hidden);
        }

        private enum HardwareLayoutAction { Wide, Standard, Earlier, Later, Hide, Restore, Reset }

        private void ChangeHardwareLayout(string key, HardwareLayoutAction action)
        {
            var settings = AppSettingsService.Current;
            var current = SavedHardwareLayout();
            var wide = current.Wide.ToList();
            var order = current.Order.ToList();
            var hidden = current.Hidden.ToList();
            var visible = order.Where(item => !hidden.Contains(item)).ToList();
            int index = visible.IndexOf(key);
            if (action is not (HardwareLayoutAction.Reset or HardwareLayoutAction.Restore) && index < 0) return;
            switch (action)
            {
                case HardwareLayoutAction.Wide:
                    if (!wide.Contains(key)) wide.Add(key);
                    break;
                case HardwareLayoutAction.Standard:
                    wide.Remove(key);
                    break;
                case HardwareLayoutAction.Earlier:
                case HardwareLayoutAction.Later:
                    int other = index + (action == HardwareLayoutAction.Earlier ? -1 : 1);
                    if (other < 0 || other >= visible.Count) return;
                    int first = order.IndexOf(key), second = order.IndexOf(visible[other]);
                    (order[first], order[second]) = (order[second], order[first]);
                    break;
                case HardwareLayoutAction.Hide:
                    if (visible.Count <= 1) return;
                    hidden.Add(key);
                    break;
                case HardwareLayoutAction.Restore:
                    hidden.Clear();
                    break;
                case HardwareLayoutAction.Reset:
                    wide.Clear(); hidden.Clear();
                    order = HardwareCardKeys.ToList();
                    break;
            }
            var previousWide = settings.HardwareWideCards;
            var previousOrder = settings.HardwareCardOrder;
            var previousHidden = settings.HardwareHiddenCards;
            var theme = ThemeManager.CurrentPair.DisplayName;
            Dictionary<string, List<string>> Update(Dictionary<string, List<string>>? previous,
                Func<IEnumerable<string>?, IReadOnlyList<string>> normalize, List<string> values, bool remove)
            {
                var next = new Dictionary<string, List<string>>(StringComparer.Ordinal);
                foreach (var pair in ThemeCatalog.AllIncludingSkins)
                    if (previous != null && previous.TryGetValue(pair.DisplayName, out var saved))
                        next[pair.DisplayName] = normalize(saved).ToList();
                if (remove) next.Remove(theme); else next[theme] = normalize(values).ToList();
                return next;
            }
            settings.HardwareWideCards = Update(previousWide, NormalizeWideCards, wide, wide.Count == 0);
            settings.HardwareCardOrder = Update(previousOrder, NormalizeHardwareOrder, order, order.SequenceEqual(HardwareCardKeys));
            settings.HardwareHiddenCards = Update(previousHidden, NormalizeHardwareHidden, hidden, hidden.Count == 0);
            if (!AppSettingsService.TrySave())
            {
                settings.HardwareWideCards = previousWide;
                settings.HardwareCardOrder = previousOrder;
                settings.HardwareHiddenCards = previousHidden;
                StatusService.ReportKey("Adv_Failed");
                return;
            }
            RefreshHardwareLayout();
            if (action == HardwareLayoutAction.Hide) BtnHardwareLayout.Focus();
        }

        private void AddHardwareMenuItems(ItemsControl parent, string key, HardwareLayout layout, bool includeReset)
        {
            var visible = layout.Order.Where(item => !layout.Hidden.Contains(item)).ToList();
            int index = visible.IndexOf(key);
            void Add(string label, HardwareLayoutAction action, bool enabled)
            {
                var item = new MenuItem { Header = LanguageService.T(label), IsEnabled = enabled };
                item.Click += (_, _) => ChangeHardwareLayout(key, action);
                parent.Items.Add(item);
            }
            Add("Visual_CardWide", HardwareLayoutAction.Wide, index >= 0 && !layout.Wide.Contains(key));
            Add("Visual_CardStandard", HardwareLayoutAction.Standard, index >= 0 && layout.Wide.Contains(key));
            Add("Home_QuickEarlier", HardwareLayoutAction.Earlier, index > 0);
            Add("Home_QuickLater", HardwareLayoutAction.Later, index >= 0 && index < visible.Count - 1);
            Add("Home_QuickHide", HardwareLayoutAction.Hide, index >= 0 && visible.Count > 1);
            if (includeReset)
            {
                parent.Items.Add(new Separator());
                Add("Home_QuickRestore", HardwareLayoutAction.Restore, layout.Hidden.Count > 0);
                Add("Home_QuickResetLayout", HardwareLayoutAction.Reset,
                    layout.Wide.Count > 0 || layout.Hidden.Count > 0 || !layout.Order.SequenceEqual(HardwareCardKeys));
            }
        }

        private static string HardwareCardTitle(string key) => LanguageService.T(key switch
        {
            "cpu" => "Sys_CpuTitle", "gpu" => "Sys_GpuTitle", "ram" => "Sys_RamTitle", _ => "Sys_DrivesTitle"
        });

        private void ConfigureHardwareCardMenus()
        {
            var cards = new[] { CardCpu, CardGpu, CardRam, CardDisk };
            for (int i = 0; i < cards.Length; i++)
            {
                var card = cards[i];
                var key = HardwareCardKeys[i];
                card.Focusable = true;
                var menu = new ContextMenu();
                menu.Opened += (_, _) =>
                {
                    menu.Items.Clear();
                    AddHardwareMenuItems(menu, key, SavedHardwareLayout(), includeReset: true);
                };
                card.ContextMenu = menu;
                System.Windows.Automation.AutomationProperties.SetName(card, key.ToUpperInvariant());
            }
        }

        private void HardwareLayout_Click(object sender, RoutedEventArgs e)
        {
            var layout = SavedHardwareLayout();
            var menu = new ContextMenu { PlacementTarget = BtnHardwareLayout, Placement = PlacementMode.Bottom };
            foreach (var key in layout.Order.Where(item => !layout.Hidden.Contains(item)))
            {
                var submenu = new MenuItem { Header = HardwareCardTitle(key) };
                AddHardwareMenuItems(submenu, key, layout, includeReset: false);
                menu.Items.Add(submenu);
            }
            menu.Items.Add(new Separator());
            var restore = new MenuItem { Header = LanguageService.T("Home_QuickRestore"), IsEnabled = layout.Hidden.Count > 0 };
            restore.Click += (_, _) => ChangeHardwareLayout("", HardwareLayoutAction.Restore);
            var reset = new MenuItem { Header = LanguageService.T("Home_QuickResetLayout"),
                IsEnabled = layout.Wide.Count > 0 || layout.Hidden.Count > 0 || !layout.Order.SequenceEqual(HardwareCardKeys) };
            reset.Click += (_, _) => ChangeHardwareLayout("", HardwareLayoutAction.Reset);
            menu.Items.Add(restore); menu.Items.Add(reset);
            BtnHardwareLayout.ContextMenu = menu;
            menu.IsOpen = true;
        }

        public HomeView()
        {
            InitializeComponent();
            ConfigureHardwareCardMenus();
            Loaded += (_, _) => RefreshHardwareLayout();
            CanvasNetworkGraph.SizeChanged += (_, _) => DrawNetworkGraph();
            // Native drive enumeration is deferred until the visible view starts polling.
            // ΝΕΟ - roadmap "Ταχύτερη εκκίνηση εφαρμογής" - το HomeView κατασκευάζεται συγχρονισμένα
            // ΜΕΣΑ στον constructor του MainWindow (η Αρχική είναι το μοναδικό tab που φορτώνεται
            // eager, όχι lazy, βλ. MainWindow.xaml.cs's TabHome.IsChecked=true), δηλαδή ΠΡΙΝ καν
            // εμφανιστεί το κύριο παράθυρο. Το PerformanceCounterCategory("GPU Engine").GetInstanceNames()
            // μέσα στο TryInitGpuCounters (βλ. GpuInfoService.CreateUsageCounters) είναι γνωστά αργό -
            // απαριθμεί ΟΛΑ τα GPU-engine perf-counter instances σε όλο το σύστημα. Μετακινήθηκαν σε
            // background thread ώστε να μην καθυστερούν το πρώτο paint του κύριου παραθύρου - τα πεδία
            // _cpuCounter/_gpuCounters είναι ήδη null-checked στο RefreshCpuRamGpu (παρακάτω), οπότε
            // απλά παραλείπεται το CPU%/GPU% για τα πρώτα ticks μέχρι να ολοκληρωθεί η αρχικοποίηση.


            _refreshTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(PerformanceProfileService.Current.HomeRefreshSeconds) };
            _diskRefreshTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };

            // Constructor-time Window.GetWindow is frequently null. Attach after Loaded.
            Window? parentWindow = null;
            void UpdatePolling()
            {
                if (_unloaded || !IsLoaded || !IsVisible || parentWindow == null ||
                    parentWindow.WindowState == WindowState.Minimized)
                {
                    _refreshTimer.Stop();
                    _diskRefreshTimer.Stop();
                    ResetNetworkGraph();
                    ReleaseBarAnimations();
                    ClearHardwareTrends();
                    DisposeCounters();
                    SetLiveSubscriptions(false);
                    return;
                }
                if (!_diskRefreshTimer.IsEnabled)
                {
                    MarkDiskTopologyChanged();
                    _diskRefreshTimer.Start();
                    _ = RefreshDiskTopologyIfNeededAsync();
                }
                if (!_initializedVisible)
                {
                    _initializedVisible = true;
                    InitializeVisibleView();
                }
                SetLiveSubscriptions(true);
                _gpuSubscription ??= SharedTelemetryService.SubscribeGpu();
                _sensorSubscription ??= SensorService.Subscribe();
                if (!VisualMotion.IsAllowed) ReleaseBarAnimations();
                _refreshTimer.Interval = TimeSpan.FromSeconds(PollSeconds(
                    PerformanceProfileService.Current.HomeRefreshSeconds, parentWindow.IsActive));
                if (!_refreshTimer.IsEnabled) _refreshTimer.Start();
                // The topology completion starts disk-specific sampling only after
                // the new drive list has been published.
            }
            int pollingRefreshQueued = 0;
            Action perfChanged = () =>
            {
                if (Dispatcher.HasShutdownStarted || System.Threading.Interlocked.Exchange(ref pollingRefreshQueued, 1) != 0) return;
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    System.Threading.Interlocked.Exchange(ref pollingRefreshQueued, 0);
                    UpdatePolling();
                }));
            };
            System.ComponentModel.PropertyChangedEventHandler systemMotionChanged = (_, e) =>
            {
                if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == nameof(SystemParameters.ClientAreaAnimation) ||
                    e.PropertyName == nameof(SystemParameters.HighContrast)) perfChanged();
            };
            EventHandler windowChanged = (_, _) => UpdatePolling();
            DependencyPropertyChangedEventHandler visibilityChanged = (_, _) => UpdatePolling();
            Loaded += (_, _) =>
            {
                if (_viewLifetime != null) return;
                _viewLifetime = new System.Threading.CancellationTokenSource();
                _unloaded = false;
                _refreshTimer.Tick += RefreshTick;
                _diskRefreshTimer.Tick += DiskRefreshTick;
                parentWindow = Window.GetWindow(this);
                if (parentWindow != null)
                {
                    _diskMessageSource = PresentationSource.FromVisual(parentWindow) as System.Windows.Interop.HwndSource;
                    _diskMessageSource?.AddHook(DiskDeviceHook);
                    parentWindow.Activated += windowChanged;
                    parentWindow.Deactivated += windowChanged;
                    parentWindow.StateChanged += windowChanged;
                    parentWindow.IsVisibleChanged += visibilityChanged;
                }
                IsVisibleChanged += visibilityChanged;
                PerformanceProfileService.Changed += perfChanged;
                SystemParameters.StaticPropertyChanged += systemMotionChanged;
                UpdatePolling();
            };
            Unloaded += (_, _) =>
            {
                _diskMessageSource?.RemoveHook(DiskDeviceHook);
                _diskMessageSource = null;
                PerformanceProfileService.Changed -= perfChanged;
                SystemParameters.StaticPropertyChanged -= systemMotionChanged;
                IsVisibleChanged -= visibilityChanged;
                if (parentWindow != null)
                {
                    parentWindow.Activated -= windowChanged;
                    parentWindow.Deactivated -= windowChanged;
                    parentWindow.StateChanged -= windowChanged;
                    parentWindow.IsVisibleChanged -= visibilityChanged;
                }
                parentWindow = null;
            };

            Unloaded += (_, _) =>
            {
                _unloaded = true;
                _initializedVisible = false;
                var lifetime = _viewLifetime;
                _viewLifetime = null;
                _analysisCts?.Cancel(); // read-only user scan must not retain an abandoned page
                if (lifetime != null) { lifetime.Cancel(); lifetime.Dispose(); }
                _refreshTimer.Stop();
                _diskRefreshTimer.Stop();
                _refreshTimer.Tick -= RefreshTick;
                _diskRefreshTimer.Tick -= DiskRefreshTick;
                ResetNetworkGraph();
                ReleaseBarAnimations();
                    ClearHardwareTrends();
                DisposeCounters();
                SetLiveSubscriptions(false);
                // SOS PASS14: retire the exact two immutable row presentations
                // whose brush/render callbacks retained displaced Home views.
                ListHealthIssues.ItemsSource = null;
                ListSecurity.ItemsSource = null;
            };
        }

        private void RefreshTick(object? sender, EventArgs e)
        {
            if (_unloaded || !IsVisible || !_refreshTimer.IsEnabled) return;
            RefreshCpuRamGpu();
            _ = RefreshNetworkGraphAsync();
        }

        private void DiskRefreshTick(object? sender, EventArgs e)
        {
            if (_unloaded || !IsVisible || !_diskRefreshTimer.IsEnabled) return;
            _ = RefreshDiskTopologyIfNeededAsync();
            _ = RefreshDiskAsync();
            _ = RefreshNetworkStatusAsync();
            _ = RefreshTemperaturesAsync();
            _ = RefreshSmartBadgeAsync();
            if (_diskIconNeedsRetry) _ = UpdateDiskIconAsync();
            if (!_healthBusy && (System.Threading.Volatile.Read(ref _healthRefreshPending) != 0 ||
                Environment.TickCount64 - _lastHealthAttempt >= 300000)) _ = RefreshHealthScoreAsync(background: true);
        }

        // FillBehavior.Stop is not clock removal. Release clocks at the existing
        // lifecycle boundary, preserving the base values.
        private void ReleaseBarAnimations()
        {
            foreach (var bar in new[] { BarCpu, BarRam, BarGpu, BarDisk })
                StopBarMotion(bar);
        }

        private void InitializeVisibleView()
        {
            RefreshCpuRamGpu();
            _ = RefreshNetworkStatusAsync();
            _ = RefreshHealthScoreAsync(background: true);
            CheckHealthCheckReminder();
            _ = LoadGpuNameAsync();
            LoadPinnedTweaks();
            _ = LoadSecuritySummaryAsync();
            // SetLiveSubscriptions(true) owns the initial activity, updates and issue refresh.
        }

        private bool _liveSubscribed;
        private HealthResult? _displayedHealth;
        private long _lastHealthAttempt;
        private int _healthRefreshPending;
        private void SetLiveSubscriptions(bool enabled)
        {
            if (_liveSubscribed == enabled) return;
            _liveSubscribed = enabled;
            if (enabled)
            {
                ActionLogService.Changed += RefreshRecentActivity;
                UpdatesHubService.Changed += RefreshUpdatesSummary;
                HealthScoreService.Invalidated += OnHealthInvalidated;
                if (_displayedHealth != null && !HealthScoreService.IsCurrent(_displayedHealth)) OnHealthInvalidated();
                ImpactTrackingService.Changed += RenderHealthIssues;
                RefreshRecentActivity();
                RefreshUpdatesSummary();
                RenderHealthIssues();
                _ = RefreshBootTrendAsync();
            }
            else
            {
                ActionLogService.Changed -= RefreshRecentActivity;
                UpdatesHubService.Changed -= RefreshUpdatesSummary;
                HealthScoreService.Invalidated -= OnHealthInvalidated;
                ImpactTrackingService.Changed -= RenderHealthIssues;
                _bootTrendPercent = null;
            }
        }

        private void OnHealthInvalidated()
        {
            System.Threading.Interlocked.Exchange(ref _healthRefreshPending, 1);
        }

        private void RefreshUpdatesSummary()
        {
            if (!Dispatcher.CheckAccess())
            {
                if (!Dispatcher.HasShutdownStarted) Dispatcher.BeginInvoke(new Action(RefreshUpdatesSummary));
                return;
            }
            if (_unloaded || !_liveSubscribed) return;
            TxtUpdatesAppsCount.Text = UpdatesHubService.AppUpdatesAvailable?.ToString() ?? "—";
            TxtUpdatesDriversCount.Text = UpdatesHubService.DriverUpdatesAvailable?.ToString() ?? "—";
            TxtUpdatesWindowsCount.Text = UpdatesHubService.WindowsUpdatesAvailable?.ToString() ?? "—";
            TxtUpdatesAppsCount.ToolTip = UpdateTimestamp(UpdatesHubService.AppLastSuccess);
            TxtUpdatesDriversCount.ToolTip = UpdateTimestamp(UpdatesHubService.DriverLastSuccess);
            TxtUpdatesWindowsCount.ToolTip = UpdateTimestamp(UpdatesHubService.WindowsLastSuccess);
            TxtUpdatesAppsTime.Text = UpdateTimestamp(UpdatesHubService.AppLastSuccess);
            TxtUpdatesDriversTime.Text = UpdateTimestamp(UpdatesHubService.DriverLastSuccess);
            TxtUpdatesWindowsTime.Text = UpdateTimestamp(UpdatesHubService.WindowsLastSuccess);
            TxtUpdatesAppsState.Text = ProviderState(UpdatesHubService.AppUpdatesAvailable);
            TxtUpdatesDriversState.Text = UpdatesHubService.DriverPolicyBlocked ? LanguageService.T("Opt_WuPolicyBlocked") : ProviderState(UpdatesHubService.DriverUpdatesAvailable);
            TxtUpdatesWindowsState.Text = ProviderState(UpdatesHubService.WindowsUpdatesAvailable);
            TxtUpdatesAppsCount.Opacity = UpdatesHubService.AppUpdatesAvailable.HasValue ? 1 : 0.65;
            TxtUpdatesDriversCount.Opacity = UpdatesHubService.DriverUpdatesAvailable.HasValue ? 1 : 0.65;
            TxtUpdatesWindowsCount.Opacity = UpdatesHubService.WindowsUpdatesAvailable.HasValue ? 1 : 0.65;
        }

        private static string ProviderState(int? count) => count == null ? LanguageService.T("Mig_ResultUnconfirmed") :
            count == 0 ? LanguageService.T("Opt_NoUpdatesFound") : "";

        private static string UpdateTimestamp(DateTime? value) => value.HasValue
            ? string.Format(LanguageService.T("Home_UpdatedAt"), value.Value.ToString("g")) : "—";

        private async void BtnScanUpdatesNow_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button button) return;
            button.IsEnabled = false;
            using var busy = StatusService.BeginKeyScope("UpdateNotify_AutoChecking");
            try { await UpdateNotificationService.RunCheckAsync(); }
            catch (Exception ex) { if (!_unloaded) StatusService.ReportParts(UserError.StatusParts(ex)); }
            finally { if (!_unloaded) button.IsEnabled = true; }
        }

        private void BtnOpenUpdatesTab_Click(object sender, RoutedEventArgs e) =>
            (Window.GetWindow(this) as MainWindow)?.SelectTab("Bloatware#0");

        // ΔΙΟΡΘΩΣΗ (GEARWIN.MD: "το συνολικό όφελος να μην είναι σε ξεχωριστό πλαίσιο, ενσωμάτωσέ το
        // στα μηνύματα της βαθμολογίας υγείας συστήματος") - πριν ήταν δική του κάρτα (TxtImpactFreed/
        // TxtImpactBootTrend, αφαιρέθηκαν από το XAML) - τώρα οι ίδιες ακριβώς γραμμές προστίθενται
        // στο ListHealthIssues (βλ. RenderHealthIssues/RefreshHealthScoreAsync).
        private IEnumerable<string> GetImpactSummaryLines()
        {
            var totalGb = ImpactTrackingService.TotalBytesFreedAllTime / 1024.0 / 1024 / 1024;
            yield return totalGb > 0.05
                ? string.Format(LanguageService.T("Home_ImpactFreedFormat"), totalGb.ToString("0.#"))
                : LanguageService.T("Home_ImpactFreedNone");

            if (_bootTrendPercent is double pct)
                yield return string.Format(
                    LanguageService.T(pct >= 0 ? "Home_ImpactBootTrendBetter" : "Home_ImpactBootTrendWorse"),
                    Math.Abs(pct).ToString("0"));
        }

        private double? _bootTrendPercent;
        private System.Threading.CancellationTokenSource? _bootTrendReadingLifetime;

        private async Task RefreshBootTrendAsync()
        {
            var lifetime = _viewLifetime;
            if (!_liveSubscribed || lifetime == null || lifetime.IsCancellationRequested ||
                ReferenceEquals(_bootTrendReadingLifetime, lifetime)) return;
            var token = lifetime.Token;
            _bootTrendReadingLifetime = lifetime;
            try
            {
                var trend = await GearWinCore.RunAsync(CoreWork.Diagnostics,
                    () => Task.Run(() => AdvancedToolsService.ReadBootTrend(token), token), ct: token).WaitAsync(token);
                if (token.IsCancellationRequested || !_liveSubscribed || _unloaded ||
                    !ReferenceEquals(lifetime, _viewLifetime)) return;
                _bootTrendPercent = trend;
                RenderHealthIssues();
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception ex)
            {
                if (ReferenceEquals(lifetime, _viewLifetime) && _liveSubscribed && !_unloaded)
                {
                    _bootTrendPercent = null;
                    RenderHealthIssues();
                }
                Trace.TraceWarning("Home boot trend: " + ex.GetType().Name);
            }
            finally
            {
                if (ReferenceEquals(_bootTrendReadingLifetime, lifetime)) _bootTrendReadingLifetime = null;
            }
        }

        // Κρατά το τελευταίο αποτέλεσμα του HealthScoreService.Compute() ώστε το RenderHealthIssues να
        // μπορεί να ξαναζωγραφίσει τη λίστα (π.χ. όταν αλλάζει το ImpactTrackingService) ΧΩΡΙΣ να
        // ξανατρέξει ολόκληρο το (ακριβό, πολλαπλά WMI queries) RefreshHealthScoreAsync.
        private IReadOnlyList<HealthIssue> _lastHealthIssues = Array.Empty<HealthIssue>();
        private static readonly Brush GoodScoreBrush = HealthIssueRow.FrozenBrushSnapshot(new SolidColorBrush(Color.FromRgb(90, 200, 120)));
        private static readonly Brush FairScoreBrush = HealthIssueRow.FrozenBrushSnapshot(new SolidColorBrush(Color.FromRgb(230, 170, 60)));
        private static readonly Brush LowScoreBrush = HealthIssueRow.FrozenBrushSnapshot(new SolidColorBrush(Color.FromRgb(220, 80, 80)));
        private Brush _lastScoreColor = Brushes.Gray;
        private bool _healthKnown;

        private void RenderHealthIssues()
        {
            if (_unloaded) return;
            var baseRows = _lastHealthIssues.Count == 0
                ? new[] { new HealthIssueRow(LanguageService.T(_healthKnown ? "Home_NoIssuesFound" : "Home_HealthIncomplete"), _lastScoreColor) }
                : _lastHealthIssues.Select(i => new HealthIssueRow(i.TitleFor(LanguageService.Current), _lastScoreColor));
            var rows = baseRows
                .Concat(GetImpactSummaryLines().Select(line => new HealthIssueRow(line, _lastScoreColor)))
                .ToList();
            if (_healthCheckReminderText != null)
                rows.Add(new HealthIssueRow(_healthCheckReminderText, FairScoreBrush));
            // Identical immutable rows need not rebuild the ItemsControl visual tree.
            if (ListHealthIssues.ItemsSource is IEnumerable<HealthIssueRow> existing && existing.SequenceEqual(rows)) return;
            ListHealthIssues.ItemsSource = rows;
        }

        // ΝΕΟ - roadmap "Καρφιτσωμένες συντομεύσεις" - συγκεντρώνει τα καρφιτσωμένα tweaks από όλες
        // τις 4 λίστες (βλ. TweakRowVm.PinKey/AppSettingsService.PinnedTweakKeys) για γρήγορο toggle
        // απευθείας από την Αρχική, χωρίς μετάβαση στις Επιπλέον Ρυθμίσεις.
        private void LoadPinnedTweaks()
        {
            var pins = AppSettingsService.Current.PinnedTweakKeys;
            if (!pins.Any())
            {
                ListPinnedTweaks.ItemsSource = Array.Empty<TweakRowVm>();
                TxtNoPinned.Visibility = Visibility.Visible;
                return;
            }
            // ΒΕΛΤΙΩΣΗ ΑΠΟΔΟΣΗΣ: τα rows χτίζονται χωρίς ανίχνευση (φθηνό - μόνο κλειδιά), φιλτράρονται στα καρφιτσωμένα,
            // και ΜΟΝΟ γι' αυτά διαβάζεται η πραγματική κατάσταση, στο παρασκήνιο (πριν: ανίχνευση ΟΛΩΝ των tweaks
            // σύγχρονα στο UI νήμα κάθε φορά που άνοιγε η Αρχική, συμπεριλαμβανομένων powercfg processes).
            var all = TweakService.AllMainTweaks().Select(t => new TweakRowVm(t, "Main", detectNow: false))
                .Concat(TweakService.AiCopilotTweaksSimple().Select(t => new TweakRowVm(t, "Ai", detectNow: false)))
                .Concat(TweakService.PerfTweaksSimple().Select(t => new TweakRowVm(t, "Perf", detectNow: false)))
                .Concat(TweakService.LighterWindowsTweaksSimple().Select(t => new TweakRowVm(t, "Lighter", detectNow: false)))
                .Where(r => pins.Contains(r.PinKey) || pins.Contains(r.LegacyPinKey))
                .ToList();
            _ = TweakRowVm.DetectAllAsync(all, ViewToken);

            ListPinnedTweaks.ItemsSource = all;
            TxtNoPinned.Visibility = all.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        // ΝΕΟ - σύνοψη ασφάλειας (βλ. σχόλιο στο XAML). Στο παρασκήνιο (WMI/registry/PowerShell), αγνοείται αν το view έχει ήδη φύγει.
        private async Task LoadSecuritySummaryAsync()
        {
            try
            {
                var token = ViewToken;
                var items = await SecurityStatusService.GetAsync().WaitAsync(token);
                if (token.IsCancellationRequested || _unloaded) return;
                var good = items.Count(i => i.Level == SecurityLevel.Good);
                var total = items.Count(i => i.Level != SecurityLevel.Info);
                TxtSecuritySummary.Text = string.Format(LanguageService.T("Home_SecuritySummary"), good, total);
                ListSecurity.ItemsSource = items.Select(i => new SecurityRowVm(i)).ToList();
            }
            catch { if (!_unloaded) TxtSecuritySummary.Text = "—"; }
        }

        private void BtnOpenSecurityCenter_Click(object sender, RoutedEventArgs e) =>
            new MaintenanceCenterWindow { Owner = Window.GetWindow(this) }.Show();

        private async void TogglePinnedTweak_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not ToggleButton { Tag: TweakRowVm row } button) return;
            button.IsEnabled = false;
            try
            {
                if (ProfileImportPolicy.RequiresOffConfirmation(row.Tweak, row.IsOn) &&
                    ThemedMessageBox.Show(row.Tweak.Description, LanguageService.T("Tweaks_ConfirmTitle"),
                        MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                {
                    row.IsOn = true;
                    return;
                }
                await row.ApplyRequestedAsync(row.IsOn, allowHibernateOff: true);
            }
            catch (Exception ex)
            {
                try { row.IsOn = await Task.Run(() => row.Tweak.DetectState?.Invoke()) ?? !row.IsOn; }
                catch { row.IsOn = !row.IsOn; }
                ThemedMessageBox.Show(LanguageService.T("Net_ChangeFailed") + "\n" + UserError.Text(ex),
                    LanguageService.T("Net_ErrorTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally { button.IsEnabled = true; }
        }

        // ΝΕΟ - ρητό αίτημα χρήστη: "Γρήγορος Καθαρισμός & Έλεγχος Υγείας πρέπει να συγχωνευθούν" - η
        // ξεχωριστή κάρτα "Γρήγορος Καθαρισμός" στην Αρχική αφαιρέθηκε (μαζί με BtnScanQuickClean/
        // LoadQuickCleanAsync/QuickCleanItemVm κ.λπ. - βλ. git history) επειδή σάρωνε ΑΚΡΙΒΩΣ το ίδιο
        // QuickCleanService.ScanAsync() που ήδη τρέχει μέσα στο στάδιο "Καθαρισμός Χώρου" του Πλήρους
        // Ελέγχου Υγείας (HealthCheckWindow.ScanSpaceAsync) - δύο ξεχωριστές κάρτες για την ίδια ουσιαστικά
        // σάρωση. Το "Πλήρης Έλεγχος Υγείας" παρακάτω είναι πλέον το ΕΝΑ σημείο εισόδου για καθαρισμό.
        private void BtnRunHealthCheck_Click(object sender, RoutedEventArgs e) =>
            new HealthCheckWindow { Owner = Window.GetWindow(this) }.ShowDialog();

        // Ενίσχυση (Boost): ΜΟΝΟ άμεση ελευθέρωση RAM (κλάδεμα διεργασιών παρασκηνίου + cache μνήμης, MemoryCleanerService)
        // με πραγματική μέτρηση πριν/μετά. ΔΕΝ διαγράφει αρχεία - ο καθαρισμός αρχείων ανήκει στον Πλήρη Έλεγχο Υγείας
        // (πριν, το Boost, η Διόρθωση Όλων και ο Πλήρης Έλεγχος καθάριζαν και τα τρία τα ίδια προσωρινά).
        private async void BtnBoost_Click(object sender, RoutedEventArgs e)
        {
            BtnBoost.IsEnabled = false;
            using var activity = StatusService.BeginKeyScope("PcmHome_Boosting");
            try
            {
                var result = await MemoryCleanerService.CleanAsync();
                var parts = MemoryCleanerService.DescribeParts(result);
                activity.EndParts(parts);
                if (!_unloaded) (Window.GetWindow(this) as MainWindow)?.ShowToast(StatusService.RenderParts(parts));
            }
            catch (Exception ex)
            {
                activity.EndParts(UserError.StatusParts(ex));
                if (!_unloaded) (Window.GetWindow(this) as MainWindow)?.ShowToast(UserError.Text(ex));
            }
            finally { BtnBoost.IsEnabled = true; }
        }

        private void RefreshRecentActivity()
        {
            var recent = ActionLogService.RecentEntries(3);
            ListRecentActivity.ItemsSource = recent;
            TxtNoRecentActivity.Visibility = recent.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void BtnOpenActionLog_Click(object sender, RoutedEventArgs e) =>
            new ActionLogWindow { Owner = Window.GetWindow(this) }.ShowDialog();

        private async Task LoadGpuNameAsync()
        {
            var token = ViewToken;
            try
            {
                var name = await GpuInfoService.GetNameAsync().WaitAsync(token);
                if (!token.IsCancellationRequested && !_unloaded) TxtGpuName.Text = name;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception ex) { System.Diagnostics.Trace.TraceError(ex.Message); }
        }

        internal static double PollSeconds(double configuredSeconds, bool active) =>
            active ? Math.Max(2, configuredSeconds) : Math.Max(8, configuredSeconds);

        private bool _unloaded = true;
        private bool _initializedVisible;
        private System.Threading.CancellationTokenSource? _viewLifetime;
        private System.Threading.CancellationToken ViewToken => _viewLifetime?.Token ?? new System.Threading.CancellationToken(true);

        private void DisposeCounters()
        {
            _gpuSubscription?.Dispose();
            _gpuSubscription = null;
            _sensorSubscription?.Dispose();
            _sensorSubscription = null;
        }

        private async Task RefreshSharedGpuAsync()
        {
            var subscription = _gpuSubscription;
            if (_gpuReading || subscription == null || _unloaded) return;
            _gpuReading = true;
            try
            {
                var value = await SharedTelemetryService.ReadGpuAsync().WaitAsync(ViewToken);
                if (_unloaded || !IsVisible || !ReferenceEquals(subscription, _gpuSubscription)) return;
                value = HardwareUsageHistory.Normalize(value);
                SetMetricText(TxtGpuPercent, value.HasValue ? $"{value}%" : "—");
                BarGpu.Visibility = value.HasValue ? Visibility.Visible : Visibility.Hidden;
                if (value.HasValue) AnimateBar(BarGpu, value.Value);
                TrendGpu.Push(value);
            }
            catch { }
            finally { _gpuReading = false; }
        }

        // ΝΕΟ v3.2.0 (χρήστης ζήτησε: "δείκτης κατάστασης δικτύου στην Αρχική") - βλ.
        // NetworkService.CheckInternetAsync για το πλήρες σκεπτικό (τοπική σύνδεση vs πραγματικό
        // Internet, ping με σύντομο timeout).
        private bool _networkRefreshInFlight;
        private async Task RefreshNetworkStatusAsync()
        {
            if (_unloaded || _networkRefreshInFlight || !IsVisible || !_diskRefreshTimer.IsEnabled) return;
            _networkRefreshInFlight = true;
            var generation = _networkGeneration;
            var token = ViewToken;
            try
            {
            var (connected, latencyMs) = await NetworkService.CheckInternetAsync().WaitAsync(token);
            if (!CanPublishSmartSample(generation, _networkGeneration,
                !_unloaded && IsVisible && _diskRefreshTimer.IsEnabled, false, token.IsCancellationRequested)) return;
            DotNetworkStatus.Fill = new SolidColorBrush(connected ? Color.FromRgb(76, 175, 80) : Color.FromRgb(220, 53, 69));
            TxtNetworkStatus.Text = connected
                ? $"{LanguageService.T("Home_NetworkConnected")}{latencyMs} ms"
                : LanguageService.T("Home_NetworkDisconnected");
            }
            catch { }
            finally { _networkRefreshInFlight = false; }
        }

        private void BtnOpenNetworkTab_Click(object sender, RoutedEventArgs e) => (System.Windows.Window.GetWindow(this) as OptimizerWpf.MainWindow)?.SelectTab("Network#1");

        // ΝΕΟ (χρήστης ζήτησε: "graph δίπλα στο δίκτυο, όπως στη Διαχείριση Εργασιών") - απλό,
        // αυτο-κλιμακούμενο sparkline: bytes/sec υπολογίζεται από τη διαφορά δύο διαδοχικών
        // στιγμιότυπων του NetworkService.GetTotalNetworkBytes (καθαρά τοπικοί μετρητές, καμία σχέση
        // με το ping του RefreshNetworkStatusAsync). Ζωγραφίζεται χειροκίνητα με Polyline/Polygon αντί
        // για βιβλιοθήκη γραφημάτων - πολύ απλό σχήμα, δεν αξίζει νέα εξάρτηση.
        internal static double? NetworkSampleRate(long previousBytes, long bytes, long elapsedMs, double maxGapMs)
        {
            if (previousBytes < 0 || bytes < previousBytes || elapsedMs <= 0 || elapsedMs > maxGapMs)
                return null;
            return (bytes - previousBytes) / (elapsedMs / 1000.0);
        }

        private void ResetNetworkGraph()
        {
            _networkGeneration++;
            _lastNetBytes = null;
            _lastNetTime = 0;
            _netSamples.Clear();
            ClearNetworkGraphPoints();
        }

        private void ClearNetworkGraphPoints()
        {
            if (NetworkGraphLine.Points.Count != 0) NetworkGraphLine.ClearValue(Polyline.PointsProperty);
            if (NetworkGraphFill.Points.Count != 0) NetworkGraphFill.ClearValue(Polygon.PointsProperty);
        }

        private async Task RefreshNetworkGraphAsync()
        {
            if (_networkSampleReading || _unloaded || !_refreshTimer.IsEnabled || !IsVisible) return;
            _networkSampleReading = true;
            var generation = _networkGeneration;
            var token = ViewToken;
            try
            {
                // The shared slot owns actual worker admission; unloading cancels only this wait.
                var sample = await NetworkSamples.ReadAsync(0, token);
                if (!CanPublishSmartSample(generation, _networkGeneration,
                    !_unloaded && _refreshTimer.IsEnabled && IsVisible, false, token.IsCancellationRequested)) return;
                PublishNetworkSample(sample.Bytes, sample.At);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception ex)
            {
                if (CanPublishSmartSample(generation, _networkGeneration,
                    !_unloaded && _refreshTimer.IsEnabled && IsVisible, false, token.IsCancellationRequested))
                    ResetNetworkGraph();
                System.Diagnostics.Trace.TraceWarning("Home network sample failed: " + ex.GetType().Name);
            }
            finally { _networkSampleReading = false; }
        }

        private void PublishNetworkSample(long bytes, long now)
        {
            if (_lastNetBytes.HasValue)
            {
                // Ignore discontinuities rather than average a hidden/suspended interval or a reset counter.
                var rate = NetworkSampleRate(_lastNetBytes.Value, bytes, now - _lastNetTime,
                    Math.Max(15000, _refreshTimer.Interval.TotalMilliseconds * 3));
                if (rate.HasValue)
                {
                    _netSamples.Enqueue(rate.Value);
                    while (_netSamples.Count > NetSampleCap) _netSamples.Dequeue();
                    DrawNetworkGraph();
                }
                else ResetNetworkGraph();
            }
            _lastNetBytes = bytes >= 0 ? bytes : null;
            _lastNetTime = now;
        }

        private void DrawNetworkGraph()
        {
            var w = CanvasNetworkGraph.ActualWidth;
            var h = CanvasNetworkGraph.ActualHeight;
            if (w <= 0 || h <= 2 || _netSamples.Count < 2)
            {
                ClearNetworkGraphPoints();
                return;
            }

            var samples = _netSamples.ToArray();
            // Ελάχιστη κλίμακα 64 KB/s - αποφεύγει το graph να "τρελαίνεται" σε μικροσκοπικά
            // αναπάντεχα ενεργά κτ. bytes όταν δεν τρέχει ουσιαστική κίνηση δικτύου.
            var max = Math.Max(samples.Max(), 64.0 * 1024);
            var stepX = w / (NetSampleCap - 1);
            var startX = w - (samples.Length - 1) * stepX;

            var linePoints = new PointCollection();
            var fillPoints = new PointCollection();
            fillPoints.Add(new Point(startX, h));
            for (var i = 0; i < samples.Length; i++)
            {
                var x = startX + i * stepX;
                var y = h - (samples[i] / max) * (h - 2) - 1;
                linePoints.Add(new Point(x, y));
                fillPoints.Add(new Point(x, y));
            }
            fillPoints.Add(new Point(startX + (samples.Length - 1) * stepX, h));

            // Keep the visual tree and brushes stable; only replace immutable geometry data.
            fillPoints.Freeze();
            linePoints.Freeze();
            NetworkGraphFill.Points = fillPoints;
            NetworkGraphLine.Points = linePoints;
        }

        // Δεν αλλάζει σε δευτερόλεπτα σαν το CPU - αρκεί μία φορά στην εκκίνηση, καμία ανάγκη για
        // επαναλαμβανόμενο timer (ίδιο σκεπτικό "ελάφρυνση εφαρμογής" με τον δίσκο παραπάνω).
        private bool _temperatureReading;
        private bool _diskTemperatureReading;
        private int _diskSelectionGeneration;

        private async Task RefreshTemperaturesAsync()
        {
            if (_unloaded || !IsVisible || !IsLoaded || !_diskRefreshTimer.IsEnabled) return;
            _ = RefreshDiskTemperatureAsync();
            if (_temperatureReading) return;
            _temperatureReading = true;
            var topology = HomeDiskMetadataService.TopologyGeneration;
            try
            {
                var sample = await SensorService.ReadHomeTemperaturesAsync().WaitAsync(ViewToken);
                if (_unloaded || !IsVisible || !_diskRefreshTimer.IsEnabled || topology != HomeDiskMetadataService.TopologyGeneration) return;
                SetTempText(TxtCpuTemp, sample.Cpu, "CPU", sample.Pawn, ThermalCpu);
                SetTempText(TxtGpuTemp, sample.Gpu, "GPU", sample.Pawn, ThermalGpu);
                SetTempText(TxtRamTemp, sample.Ram, "RAM", sample.Pawn, ThermalRam);
            }
            catch (Exception ex) { System.Diagnostics.Trace.TraceError(ex.Message); }
            finally { _temperatureReading = false; }
        }

        private async Task RefreshDiskTemperatureAsync()
        {
            var drive = CurrentDrive;
            if (_diskTemperatureReading || drive == null || _unloaded || _diskTopologyDirty || !IsVisible || !IsLoaded) return;
            _diskTemperatureReading = true;
            var generation = _diskSelectionGeneration;
            try
            {
                var temperature = await SensorService.ReadHomeDiskAsync(drive).WaitAsync(ViewToken);
                if (!_unloaded && IsVisible && _diskRefreshTimer.IsEnabled && generation == _diskSelectionGeneration)
                    SetTempText(TxtDiskTemp, temperature, "Disk", null, ThermalDisk);
            }
            catch (Exception ex) { System.Diagnostics.Trace.TraceError(ex.Message); }
            finally
            {
                _diskTemperatureReading = false;
                if (!_unloaded && IsVisible && generation != _diskSelectionGeneration)
                    _ = RefreshDiskTemperatureAsync();
            }
        }

        internal static void SetTempText(System.Windows.Controls.TextBlock target, int? temp, string device, string? pawn, HardwareSparkline? trend = null)
        {
            target.Text = temp.HasValue && SensorService.IsValidTemperature(temp.Value) ? $"{temp}°C" : "—";
            if (temp.HasValue && !SensorService.IsValidTemperature(temp.Value)) temp = null;
            trend?.Push(temp);
            if (temp.HasValue)
            {
                target.ToolTip = device == "Disk" ? "Windows Storage / SMART / WMI" : "Hardware sensor / vendor API";
                return;
            }
            target.ToolTip = device == "Disk"
                ? LanguageService.T("Home_NoDiskTemperature")
                : LanguageService.T("Home_NoSensorReading") + " " +
                    (pawn == null ? LanguageService.T("Home_PawnIoCheck") : string.Format(LanguageService.T("Home_PawnIoDetected"), pawn));
        }

        // ΔΙΟΡΘΩΣΗ (ρητό αίτημα χρήστη): αντί για ComboBox, τα δύο βελάκια στο πλακίδιο του δίσκου
        // κυκλώνουν μέσα σε αυτή τη λίστα - βλ. BtnDrivePrev_Click/BtnDriveNext_Click. Περιλαμβάνει
        // πλέον ΚΑΙ αφαιρούμενους δίσκους (USB), όχι μόνο Fixed, ώστε η ανίχνευση τύπου δίσκου να
        // έχει νόημα να δείξει "USB" όταν υπάρχει συνδεδεμένο flash drive.
        // Broadcast device changes only invalidate state. Native reads remain on the
        // existing visible Home refresh cadence; no extra timer or watcher thread.
        private IntPtr DiskDeviceHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (IsDiskTopologyMessage(msg, wParam.ToInt64())) MarkDiskTopologyChanged();
            return IntPtr.Zero;
        }

        internal static bool IsDiskTopologyMessage(int msg, long change) =>
            (msg == 0x0219 && change is 0x0007 or 0x8000 or 0x8004) || // WM_DEVICECHANGE
            (msg == 0x0218 && change is 0x0007 or 0x0012); // resume from suspend

        private void MarkDiskTopologyChanged()
        {
            ClearHardwareTrends();
            HomeDiskMetadataService.InvalidateTopology();
            _diskSelectionGeneration++;
            _diskIconIncompleteRetries = 0;
            _diskTopologyDirty = true;
            // Do not display capacity from an ejected drive while enumeration is pending.
            TxtDiskPercent.Text = TxtDiskDetail.Text = "—";
            AnimateBar(BarDisk, 0);
            BarDisk.Visibility = Visibility.Hidden;
            TxtCpuTemp.Text = TxtGpuTemp.Text = TxtRamTemp.Text = TxtDiskTemp.Text = "—";
            TxtCpuTemp.ToolTip = TxtGpuTemp.ToolTip = TxtRamTemp.ToolTip = TxtDiskTemp.ToolTip = null;
            TxtDiskSmart.Visibility = Visibility.Collapsed;
            _analysisCts?.Cancel();
        }

        private async Task RefreshDiskTopologyIfNeededAsync()
        {
            if (!_diskTopologyDirty || _diskTopologyReading || _unloaded || !IsVisible || !_diskRefreshTimer.IsEnabled) return;
            _diskTopologyReading = true;
            var generation = _diskSelectionGeneration;
            var token = ViewToken;
            try
            {
                var topology = HomeDiskMetadataService.TopologyGeneration;
                var available = await DiskTopology.ReadAsync(topology, token);
                if (topology != HomeDiskMetadataService.TopologyGeneration) return;
                if (!CanPublishSmartSample(generation, _diskSelectionGeneration,
                    !_unloaded && IsVisible && _diskRefreshTimer.IsEnabled, false, token.IsCancellationRequested)) return;
                ApplyDriveList(available);
                _diskTopologyDirty = false;
                ResetDiskPresentation();
                TxtDiskSmart.Visibility = Visibility.Collapsed;
                _diskIconNeedsRetry = CurrentDrive != null;
                _ = RefreshDiskAsync();
                _ = RefreshTemperaturesAsync();
                _ = RefreshSmartBadgeAsync();
                if (_diskIconNeedsRetry) _ = UpdateDiskIconAsync();
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception ex)
            {
                _diskTopologyDirty = true;
                System.Diagnostics.Trace.TraceWarning("Home disk topology failed: " + ex.GetType().Name);
            }
            finally
            {
                _diskTopologyReading = false;
                // A device change while enumerating invalidates this result.
                // Retry only once per newer generation, not on every queued tick.
                if (generation != _diskSelectionGeneration && _diskTopologyDirty &&
                    !_unloaded && IsVisible && _diskRefreshTimer.IsEnabled)
                    _ = RefreshDiskTopologyIfNeededAsync();
            }
        }

        private void ResetDiskPresentation()
        {
            TrendDisk.Clear();
            ThermalDisk.Clear();
            TxtDriveModel.Text = "";
            TxtDriveKind.Text = "?";
            TxtDiskTemp.Text = "—";
            TxtDiskTemp.ToolTip = null;
            TxtDiskPercent.Text = "—";
            TxtDiskDetail.Text = "—";
            AnimateBar(BarDisk, 0);
            BarDisk.Visibility = Visibility.Hidden;
            ImgDiskIcon.Source = new BitmapImage(new Uri("/GearWin;component/Assets/disk-icon.png", UriKind.Relative));
        }

        private static List<string> ReadAvailableDrives()
        {
            var available = new List<string>();
            try
            {
                foreach (var drive in DriveInfo.GetDrives())
                {
                    try
                    {
                        if (drive.DriveType is (DriveType.Fixed or DriveType.Removable) && drive.IsReady)
                            available.Add(drive.Name.TrimEnd('\\'));
                    }
                    catch { /* a device can disappear during enumeration */ }
                }
            }
            catch { /* unknown topology: do not retain stale drive entries */ }
            return available;
        }

        private void ApplyDriveList(List<string> available)
        {
            var previous = CurrentDrive;
            var previousAnalysis = AnalysisDrive;
            _drives.Clear();
            _drives.AddRange(available);
            _driveIndex = Math.Max(0, _drives.FindIndex(d => string.Equals(d, previous, StringComparison.OrdinalIgnoreCase)));
            TxtDriveLabel.Text = CurrentDrive ?? "—";

            CmbAnalysisDrive.ItemsSource = _drives.ToList();
            var sysRoot = (System.IO.Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\").TrimEnd('\\');
            var preferred = _drives.FirstOrDefault(d => string.Equals(d, previousAnalysis, StringComparison.OrdinalIgnoreCase))
                ?? _drives.FirstOrDefault(d => string.Equals(d, sysRoot, StringComparison.OrdinalIgnoreCase))
                ?? _drives.FirstOrDefault();
            CmbAnalysisDrive.SelectedItem = preferred;
        }

        private string? AnalysisDrive => CmbAnalysisDrive.SelectedItem as string;

        // Άλλος δίσκος = το προηγούμενο αποτέλεσμα δεν ισχύει πια: καθαρίζει τη μπάρα/το legend ώστε να μη δείχνει δεδομένα άλλου δίσκου.
        private void CmbAnalysisDrive_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            if (!IsLoaded && DiskBarGrid == null) return;
            DiskBarGrid.ColumnDefinitions.Clear();
            DiskBarGrid.Children.Clear();
            ListDiskLegend.ItemsSource = null;
            TxtDiskAnalysisStatus.Text = LanguageService.T("Home_DiskAnalysisPrompt");
        }

        private string? CurrentDrive => _drives.Count > 0 ? _drives[_driveIndex] : null;

        private async void BtnDrivePrev_Click(object sender, System.Windows.RoutedEventArgs e) => await SwitchDrive(-1);
        private async void BtnDriveNext_Click(object sender, System.Windows.RoutedEventArgs e) => await SwitchDrive(1);

        private async Task SwitchDrive(int delta)
        {
            await RefreshDiskTopologyIfNeededAsync();
            if (_diskTopologyDirty || _unloaded || !IsVisible || _drives.Count == 0) return;
            _driveIndex = (_driveIndex + delta + _drives.Count) % _drives.Count;
            _diskSelectionGeneration++;
            _diskIconIncompleteRetries = 0;
            ResetDiskPresentation();
            TxtDriveLabel.Text = _drives[_driveIndex];
            _ = RefreshDiskAsync();
            _ = RefreshDiskTemperatureAsync();
            await UpdateDiskIconAsync();
        }

        // Icon/color/label per physical drive type (HDD/SSD/USB) - the WMI lookup in
        // DriveTypeService can take a moment, so this runs off the UI thread and is only called
        // when the selected drive actually changes (at startup and on prev/next), not on every
        // 1-second RefreshMetrics tick.
        private bool _diskIconNeedsRetry;
        private bool _diskIconReading;
        private int _diskIconIncompleteRetries;

        private async Task UpdateDiskIconAsync()
        {
            var drive = CurrentDrive;
            if (drive == null || _unloaded || _diskTopologyDirty) return;
            if (_diskIconReading) { _diskIconNeedsRetry = true; return; }
            _diskIconReading = true;
            _diskIconNeedsRetry = false;
            var generation = _diskSelectionGeneration;
            var token = ViewToken;
            HomeDiskMetadataService.Snapshot? snapshot;
            try { snapshot = await HomeDiskMetadataService.ReadAsync(drive).WaitAsync(token); }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
            catch (Exception ex) { System.Diagnostics.Trace.TraceError(ex.Message); _diskIconNeedsRetry = true; return; }
            finally { _diskIconReading = false; }
            if (_unloaded || token.IsCancellationRequested) return;
            if (generation != _diskSelectionGeneration || snapshot == null)
            {
                _diskIconNeedsRetry = true;
                return;
            }
            // Reuse the existing 20-second disk refresh for a small, bounded retry budget.
            // Unsupported hardware must not cause perpetual metadata queries.
            if (HomeDiskMetadataService.ShouldRetryIncompleteMetadata(snapshot, _diskIconIncompleteRetries))
            {
                _diskIconIncompleteRetries++;
                _diskIconNeedsRetry = true;
            }
            var (model, kind, isGuess) = snapshot;
            // ΔΙΟΡΘΩΣΗ (χρήστης ανέφερε: "ζήτησα διαφορετικά εικονίδια για κάθε είδος δίσκου όταν
            // γίνεται η εναλλαγή") - το "Unknown" (ανίχνευση τύπου απέτυχε) χρησιμοποιούσε ΤΟ ΙΔΙΟ
            // glyph+χρώμα με το HDD - αν ένας δίσκος ανιχνευόταν Unknown, η εναλλαγή σε/από αυτόν
            // δεν έδειχνε ΚΑΜΙΑ οπτική αλλαγή, ενισχύοντας ακριβώς την εντύπωση "δεν αλλάζει τίποτα".
            // Τώρα ξεχωριστό, ουδέτερο γκρι glyph.
            var label = kind switch
            {
                PhysicalDriveKind.Nvme => "NVMe",
                PhysicalDriveKind.Ssd => "SSD",
                PhysicalDriveKind.Hdd => "HDD",
                PhysicalDriveKind.Usb => "USB",
                _ => "?",
            };

            TxtDriveKind.Text = isGuess ? $"{label} {LanguageService.T("Home_EstimateSuffix")}" : label;

            // ΝΕΟ - ρητό αίτημα χρήστη: "όπου ο δίσκος είναι SSD ή NVMe χρησιμοποίησε το αντίστοιχο
            // εικονίδιο" - HDD/USB/Unknown συνεχίζουν με το γενικό disk-icon.png.
            ImgDiskIcon.Source = new BitmapImage(new Uri(kind switch
            {
                PhysicalDriveKind.Nvme => "/GearWin;component/Assets/nvme-icon.png",
                PhysicalDriveKind.Ssd => "/GearWin;component/Assets/ssd-icon.png",
                _ => "/GearWin;component/Assets/disk-icon.png",
            }, UriKind.Relative));

            // Μάρκα/περιγραφή δίσκου + θερμοκρασία (ρητό αίτημα χρήστη) - μαζί με το είδος δίσκου
            // εδώ, όχι στο γρήγορο 1s tick, αφού ΚΑΝΕΝΑ από τα δύο δεν αλλάζει ζωντανά.
            TxtDriveModel.Text = model ?? "";

        }

        // Δεν αλλάζει σε δευτερόλεπτα σαν το ποσοστό χρήσης - αρκεί μία φορά στην εκκίνηση.
        // Live κάθε 1s - CPU/RAM/GPU αλλάζουν πραγματικά μέσα σε δευτερόλεπτα.
        private void RefreshCpuRamGpu()
        {
            var cpu = PerformanceProfileService.SampleCpu();
            if (double.IsFinite(cpu) && cpu >= 0 && cpu <= 100)
            {
                var value = (int)Math.Round(cpu);
                SetMetricText(TxtCpuPercent, $"{value}%");
                AnimateBar(BarCpu, value);
                BarCpu.Visibility = Visibility.Visible;
                TrendCpu.Push(value);
            }
            else { SetMetricText(TxtCpuPercent, "—"); BarCpu.Visibility = Visibility.Hidden; TrendCpu.Push(null); }

            if (NativeMethods.GlobalMemoryStatusEx(out var memStatus) && memStatus.dwMemoryLoad <= 100)
            {
                var totalGb = memStatus.ullTotalPhys / 1024.0 / 1024.0 / 1024.0;
                var usedGb = totalGb - (memStatus.ullAvailPhys / 1024.0 / 1024.0 / 1024.0);
                var pct = (int)memStatus.dwMemoryLoad; // already an integer 0-100 percentage
                SetMetricText(TxtRamPercent, $"{pct}%");
                AnimateBar(BarRam, pct);
                BarRam.Visibility = Visibility.Visible;
                TrendRam.Push(pct);
                SetMetricText(TxtRamDetail, $"{usedGb:0.0} / {totalGb:0.0} GB");
            }
            else { SetMetricText(TxtRamPercent, "—"); SetMetricText(TxtRamDetail, "—"); BarRam.Visibility = Visibility.Hidden; TrendRam.Push(null); }

            _ = RefreshSharedGpuAsync();
        }

        // ΔΙΟΡΘΩΣΗ (ρητό αίτημα χρήστη: "η ανανέωση των δίσκων να γίνεται όταν αλλάζει το ποσοστό,
        // δεν χρειάζεται live gauge") - αραιό timer (20s) + κλήση στην εκκίνηση/αλλαγή δίσκου, ΟΧΙ
        // πλέον σε κάθε 1s tick του γρήγορου timer.
        private static (long Total, long Free)? ReadDiskCapacity(string driveName)
        {
            try
            {
                var drive = new DriveInfo(driveName);
                return (drive.TotalSize, drive.TotalFreeSpace);
            }
            catch { return null; }
        }

        internal static Task<(long Total, long Free)?> ReadSharedDiskCapacityAsync(string drive, System.Threading.CancellationToken token)
            => DiskCapacity.ReadAsync((HomeDiskMetadataService.TopologyGeneration, drive), token);

        private async Task RefreshDiskAsync()
        {
            if (_diskCapacityReading || _diskTopologyDirty || _unloaded || !IsVisible ||
                !_diskRefreshTimer.IsEnabled || CurrentDrive is not string driveName) return;
            _diskCapacityReading = true;
            var generation = _diskSelectionGeneration;
            var token = ViewToken;
            try
            {
                var topology = HomeDiskMetadataService.TopologyGeneration;
                var capacity = await DiskCapacity.ReadAsync((topology, driveName), token);
                if (topology != HomeDiskMetadataService.TopologyGeneration) return;
                if (!CanPublishSmartSample(generation, _diskSelectionGeneration,
                    !_unloaded && IsVisible && _diskRefreshTimer.IsEnabled, _diskTopologyDirty, token.IsCancellationRequested)) return;
                if (capacity is { } sample && DiskUsedPercent(sample.Total, sample.Free) is int usedPct)
                {
                    var totalGb = sample.Total / 1073741824.0;
                    var freeGb = sample.Free / 1073741824.0;
                    TxtDiskPercent.Text = $"{usedPct}%";
                    AnimateBar(BarDisk, usedPct);
                    BarDisk.Visibility = Visibility.Visible;
                    TrendDisk.Push(usedPct);
                    TxtDiskDetail.Text = $"{freeGb:0.0} GB {LanguageService.T("Sys_DrivesFreeOf")} {totalGb:0.0} GB";
                    return;
                }
                // Never keep apparently current numbers from an unavailable drive.
                ResetDiskPresentation();
                _diskIconNeedsRetry = true;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceWarning("Home disk capacity failed: " + ex.GetType().Name);
            }
            finally
            {
                _diskCapacityReading = false;
                if (generation != _diskSelectionGeneration && !_diskTopologyDirty &&
                    !_unloaded && IsVisible && _diskRefreshTimer.IsEnabled)
                    _ = RefreshDiskAsync();
            }
        }

        internal static int? DiskUsedPercent(long total, long free) =>
            total <= 0 || free < 0 || free > total ? null :
                (int)Math.Round(100.0 * (1 - free / (double)total));

        internal static bool CanPublishSmartSample(long captured, long current, bool visible, bool dirty, bool canceled) =>
            captured == current && visible && !dirty && !canceled;

        private bool _smartReading;

        private async Task RefreshSmartBadgeAsync()
        {
            if (_smartReading || _unloaded || !IsVisible || !IsLoaded || _diskTopologyDirty) return;
            var token = ViewToken;
            var topology = HomeDiskMetadataService.TopologyGeneration;
            _smartReading = true;
            try
            {
                var sysDrive = System.IO.Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";
                // The service shares one in-flight request and caches it for 60 seconds.
                var healthy = await HomeDiskMetadataService.ReadSystemSmartAsync(sysDrive).WaitAsync(token);
                if (!CanPublishSmartSample(topology, HomeDiskMetadataService.TopologyGeneration,
                    IsVisible && IsLoaded && !_unloaded, _diskTopologyDirty, token.IsCancellationRequested)) return;
                if (healthy.HasValue)
                {
                    TxtDiskSmart.Text = healthy.Value
                        ? $"✓ {LanguageService.T("Home_DiskSmartGood")}"
                        : $"⚠ {LanguageService.T("Home_DiskSmartWarning")}";
                    TxtDiskSmart.Foreground = new SolidColorBrush(healthy.Value
                        ? Color.FromRgb(90, 200, 120) : Color.FromRgb(220, 80, 80));
                    TxtDiskSmart.Visibility = Visibility.Visible;
                }
                else TxtDiskSmart.Visibility = Visibility.Collapsed;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception ex)
            {
                if (CanPublishSmartSample(topology, HomeDiskMetadataService.TopologyGeneration,
                    IsVisible && IsLoaded && !_unloaded, _diskTopologyDirty, token.IsCancellationRequested))
                    TxtDiskSmart.Visibility = Visibility.Collapsed;
                System.Diagnostics.Trace.TraceWarning(ex.Message);
            }
            finally { _smartReading = false; }
        }

        private bool _healthBusy;

        private async void BtnRefreshHealth_Click(object sender, System.Windows.RoutedEventArgs e)
        {
            HealthScoreService.Invalidate();
            _ = RefreshBootTrendAsync();
            await RefreshHealthScoreAsync();
        }

        // Διορθώνει ΜΟΝΟ τα ευρήματα της βαθμολογίας και λέει ειλικρινά τι έγινε: χώρος δίσκου -> καθαρισμός των "προτεινόμενων"
        // προσωρινών (QuickCleanService, ίδιος μηχανισμός με τον Πλήρη Έλεγχο· όχι διαγραφή ολόκληρου του TEMP), έλλειψη
        // σημείου επαναφοράς -> δημιουργία σημείου. Ασφάλεια (Defender), εκκρεμής επανεκκίνηση και προγράμματα εκκίνησης
        // ΔΕΝ αλλάζουν αυτόματα - αναφέρονται ως "χρειάζονται δική σας ενέργεια".
        private async void BtnFixAllHealth_Click(object sender, System.Windows.RoutedEventArgs e)
        {
            if (_healthBusy || sender is not Button button) return;
            _healthBusy = true;
            button.IsEnabled = false;
            try { await HealthFixReview.RunAsync(() => IsLoaded && !_unloaded); }
            finally
            {
                _healthBusy = false;
                button.IsEnabled = true;
            }
            if (IsLoaded && !_unloaded) await RefreshHealthScoreAsync();
        }

        // Category -> bar color, matching a reasonable visually-distinct palette (Optimizer.ps1
        // draws its own bar+legend colors per category - not ported 1:1 here, just kept distinct).
        private static readonly Dictionary<string, Color> CategoryColors = new()
        {
            ["Games"] = Color.FromRgb(90, 140, 255),
            ["Apps"] = Color.FromRgb(170, 110, 255),
            ["Photos"] = Color.FromRgb(90, 200, 120),
            ["Videos"] = Color.FromRgb(255, 150, 60),
            ["Documents"] = Color.FromRgb(60, 190, 190),
            ["Downloads"] = Color.FromRgb(230, 200, 60),
            ["Windows"] = Color.FromRgb(220, 90, 90),
            ["Other"] = Color.FromRgb(140, 140, 140),
        };

        // Port του Get-DiskCategoryLabel (Optimizer.ps1 ~18105). Property (όχι readonly field) ώστε να
        // ξαναχτίζεται με την τρέχουσα γλώσσα σε κάθε κλήση του BtnAnalyzeDisk_Click.
        private static Dictionary<string, string> CategoryLabels => new()
        {
            ["Games"] = LanguageService.T("Home_CatGames"),
            ["Apps"] = LanguageService.T("Home_CatApps"),
            ["Photos"] = LanguageService.T("Home_CatPhotos"),
            ["Videos"] = LanguageService.T("Home_CatVideos"),
            ["Documents"] = LanguageService.T("Home_CatDocuments"),
            ["Downloads"] = LanguageService.T("Home_CatDownloads"),
            ["Windows"] = "Windows",
            ["Other"] = LanguageService.T("Home_CatOther"),
        };

        private System.Threading.CancellationTokenSource? _analysisCts;

        // Το ίδιο κουμπί λειτουργεί ως "Ακύρωση" όσο τρέχει η ανάλυση (δεν χρειάζεται δεύτερο κουμπί).
        private async void BtnAnalyzeDisk_Click(object sender, System.Windows.RoutedEventArgs e)
        {
            if (_analysisCts != null) { _analysisCts.Cancel(); return; }
            await RefreshDiskTopologyIfNeededAsync();
            if (_analysisCts != null || _diskTopologyDirty || _unloaded || !IsVisible || AnalysisDrive is not string driveName) return;
            var topology = HomeDiskMetadataService.TopologyGeneration;

            TxtDiskAnalysisStatus.Text = $"{LanguageService.T("Home_DiskAnalysisRunningPrefix")}{driveName}{LanguageService.T("Home_DiskAnalysisRunningSuffix")}";
            using var activity = StatusService.BeginPartsScope(StatusService.Part.Key("Home_DiskAnalysisBusyPrefix"), StatusService.Part.Literal(driveName), StatusService.Part.Literal("..."));
            DiskBarGrid.ColumnDefinitions.Clear();
            DiskBarGrid.Children.Clear();
            ListDiskLegend.ItemsSource = null;
            BtnAnalyzeDisk.Content = LanguageService.T("Cancel");
            CmbAnalysisDrive.IsEnabled = false;
            _analysisCts = new System.Threading.CancellationTokenSource();
            BarDiskAnalysisProgress.Visibility = Visibility.Visible;
            BarDiskAnalysisProgress.IsIndeterminate = true;

            DiskAnalysisResult result;
            try { result = await DiskAnalysisService.AnalyzeAsync(driveName, _analysisCts.Token); }
            catch (OperationCanceledException)
            {
                activity.EndKey("Err_Cancelled");
                if (!_unloaded) TxtDiskAnalysisStatus.Text = LanguageService.T("Home_DiskAnalysisPrompt");
                return;
            }
            catch (Exception ex)
            {
                activity.EndParts(UserError.StatusParts(ex));
                if (!_unloaded) TxtDiskAnalysisStatus.Text = UserError.Text(ex);
                return;
            }
            finally
            {
                _analysisCts.Dispose();
                _analysisCts = null;
                BarDiskAnalysisProgress.IsIndeterminate = false;
                BarDiskAnalysisProgress.Visibility = Visibility.Collapsed;
                BtnAnalyzeDisk.Content = LanguageService.T("Home_Analyze");
                CmbAnalysisDrive.IsEnabled = true;
            }

            if (topology != HomeDiskMetadataService.TopologyGeneration)
            {
                activity.EndKey("Sys_DiagnosticIncomplete");
                return;
            }
            var diskOutcome = new List<StatusService.Part> { StatusService.Part.Key("Home_DiskAnalysisTotalPrefix"), StatusService.Part.Literal($"{result.TotalUsedGb:0.0} GB") };
            if (result.SkippedFolders > 0)
            {
                diskOutcome.Add(StatusService.Part.Literal(" "));
                diskOutcome.Add(StatusService.Part.Format("Disk_Skipped", result.SkippedFolders.ToString()));
            }
            activity.EndParts(diskOutcome);
            if (_unloaded || AnalysisDrive != driveName) return;
            TxtDiskAnalysisStatus.Text = $"{LanguageService.T("Home_DiskAnalysisTotalPrefix")}{result.TotalUsedGb:0.0} GB ({driveName})" +
                "\n" + LanguageService.T("Disk_OnDisk") +
                (result.SkippedFolders > 0 ? " " + string.Format(LanguageService.T("Disk_Skipped"), result.SkippedFolders) : "");

            var cats = result.Categories.Where(c => c.SizeGb > 0).OrderByDescending(c => c.SizeGb).ToList();
            if (cats.Count == 0) return;

            var totalGb = DiskAnalysisService.PresentationTotal(result);
            if (totalGb > result.TotalUsedGb + 0.001)
                TxtDiskAnalysisStatus.Text += "\n" + LanguageService.T("Sec_Unknown");
            foreach (var cat in cats)
            {
                var color = CategoryColors.GetValueOrDefault(cat.Name, Color.FromRgb(150, 150, 150));
                DiskBarGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(cat.SizeGb, GridUnitType.Star) });
                var seg = new Border { Background = new SolidColorBrush(color) };
                Grid.SetColumn(seg, DiskBarGrid.ColumnDefinitions.Count - 1);
                DiskBarGrid.Children.Add(seg);
            }

            ListDiskLegend.ItemsSource = cats.Select(c =>
            {
                var pct = Math.Round(DiskAnalysisService.CategoryPercent(c.SizeGb, totalGb), 1);
                var label = CategoryLabels.GetValueOrDefault(c.Name, c.Name);
                if (c.Name == "Other") label += " / " + LanguageService.T("Sec_Unknown");
                return new DiskLegendRow(
                    label,
                    $"{label} - {c.SizeGb:0.0} GB ({pct}%)",
                    new SolidColorBrush(CategoryColors.GetValueOrDefault(c.Name, Color.FromRgb(150, 150, 150))),
                    c.Roots) { ExcludedRoots = c.ExcludedRoots };
            }).ToList();
        }

        // Port του Show-DiskCategoryDrilldown click routing (Optimizer.ps1 ~18341-18348) - μόνο
        // κατηγορίες με roots (όλες εκτός "Λοιπά") ανοίγουν το δευτερεύον παράθυρο.
        private void OpenStorageCleanup_Click(object sender, RoutedEventArgs e) =>
            (Window.GetWindow(this) as MainWindow)?.SelectTab("Health#2");

        private void DiskLegendItem_Click(object sender, System.Windows.RoutedEventArgs e)
        {
            if (sender is not System.Windows.Controls.Button { Tag: DiskLegendRow row } || row.Roots.Count == 0) return;
            var window = new DiskDrilldownWindow(row.CategoryLabel, row.Roots, row.ExcludedRoots) { Owner = System.Windows.Window.GetWindow(this) };
            window.Show();
        }

        // ΝΕΟ - roadmap "Προγραμματισμένος (background) Πλήρης Έλεγχος Υγείας" - απλή, τοπική εκδοχή
        // χωρίς Windows Task Scheduler: αν δεν έχει τρέξει ΠΟΤΕ Πλήρης Έλεγχος Υγείας, ή έχουν περάσει
        // 7+ μέρες από την τελευταία φορά (βλ. AppSettings.LastHealthCheckRunAt, γράφεται από
        // HealthCheckWindow όταν ολοκληρώνεται σάρωση), δείχνει ήπιο banner με απευθείας κουμπί - καμία
        // αυτόματη σάρωση/ενέργεια στο παρασκήνιο.
        // Η υπενθύμιση "έχουν περάσει Χ μέρες από τον Πλήρη Έλεγχο" εμφανίζεται ως ΜΙΑ ΓΡΑΜΜΗ μέσα στη λίστα μηνυμάτων της Βαθμολογίας
        // Υγείας (μαζί με τα υπόλοιπα ευρήματα) - όχι ως ξεχωριστό πλαίσιο με δεύτερο κουμπί "Πλήρης Έλεγχος Υγείας".
        private string? _healthCheckReminderText;

        private void CheckHealthCheckReminder()
        {
            var lastRun = AppSettingsService.Current.LastHealthCheckRunAt;
            var daysSince = lastRun.HasValue ? (DateTime.Now - lastRun.Value).TotalDays : (double?)null;
            _healthCheckReminderText = lastRun.HasValue && daysSince < 7
                ? null
                : lastRun.HasValue
                    ? string.Format(LanguageService.T("Home_HealthCheckReminderDays"), (int)daysSince!.Value)
                    : LanguageService.T("Home_HealthCheckReminderNever");
            RenderHealthIssues();
        }

        private async Task RefreshHealthScoreAsync(bool background = false)
        {
            if (_healthBusy) return;
            _healthBusy = true;
            _lastHealthAttempt = Environment.TickCount64;
            System.Threading.Interlocked.Exchange(ref _healthRefreshPending, 0);
            var token = ViewToken;
            try { await RefreshHealthScoreCoreAsync(token, background); }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception ex) { if (!_unloaded && !background) StatusService.ReportParts(UserError.StatusParts(ex)); else System.Diagnostics.Trace.TraceWarning("Automatic health read: " + ex.GetType().Name); }
            finally { _healthBusy = false; }
        }

        private async Task RefreshHealthScoreCoreAsync(System.Threading.CancellationToken token, bool background)
        {
            TxtHealthLabel.Text = LanguageService.T("Home_Calculating");
            using var busy = StatusService.BeginKeyScope("Home_CalculatingHealthScore", background);
            // HealthScoreService.Compute() does several WMI queries (Defender status, AV product,
            // restore points) which can take a noticeable moment - runs off the UI thread so the
            // window stays responsive while it's working (see the async-UI rule this project follows).
            var result = await HealthScoreService.ComputeAsync(priority: background ? CorePriority.Background : CorePriority.User).WaitAsync(token);
            if (token.IsCancellationRequested || _unloaded) return;
            if (!HealthScoreService.IsCurrent(result))
            {
                OnHealthInvalidated();
                _healthKnown = false;
                _lastHealthIssues = Array.Empty<HealthIssue>();
                _lastScoreColor = Brushes.Gray;
                TxtHealthScore.Text = "—";
                TxtHealthBreakdown.Text = "";
                TxtHealthCoverage.Text = "";
                HealthCoverageBar.Visibility = Visibility.Collapsed;
                TxtHealthLabel.Text = LanguageService.T("Home_HealthIncomplete");
                RenderHealthIssues();
                return;
            }
            _displayedHealth = result;
            TxtHealthBreakdown.Text = string.Join(Environment.NewLine, result.Components.Select(c =>
                LanguageService.T(c.SubjectKey) + ": " + (c.Points?.ToString() ?? "—") + "/" + c.Maximum));
            _healthKnown = result.IsComplete;
            if (result.IsComplete) HealthScoreHistoryService.RecordSample(result.Score);
            var sparkline = HealthScoreHistoryService.GetSparkline();
            TxtHealthSparkline.Text = sparkline;
            TxtHealthSparkline.Visibility = sparkline.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

            // SMART is independent of the full health score/history refresh.
            _ = RefreshSmartBadgeAsync();

            TxtHealthScore.Text = result.DisplayScore;
            var coverage = result.Components.Count(c => c.Points.HasValue);
            TxtHealthCoverage.Text = result.Components.Count == 0 ? "" : $"{coverage}/{result.Components.Count}" + (result.IsComplete ? "" : " · " + result.EvidenceRange);
            HealthCoverageBar.Value = result.Components.Count == 0 ? 0 : 100.0 * coverage / result.Components.Count;
            HealthCoverageBar.Visibility = result.Components.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            HealthCoverageBar.ToolTip = TxtHealthCoverage.Text;
            var scoreColor = !result.IsComplete ? Brushes.Gray : result.Score >= 80
                ? GoodScoreBrush
                : result.Score >= 50 ? FairScoreBrush : LowScoreBrush;

            TxtHealthScore.Foreground = scoreColor;
            TxtHealthLabel.Foreground = scoreColor;
            TxtHealthLabel.Text = !result.IsComplete ? LanguageService.T("Home_HealthIncomplete") : result.Score >= 80 ? LanguageService.T("Home_HealthGood") : result.Score >= 50 ? LanguageService.T("Home_HealthFair") : LanguageService.T("Home_HealthNeedsAttention");

            _lastHealthIssues = result.Issues;
            _lastScoreColor = scoreColor;
            RenderHealthIssues();
            TxtHealthUpdated.Text = string.Format(LanguageService.T("Home_UpdatedAt"), DateTime.Now.ToString("HH:mm:ss"));
        }
    }

    // Bindable row for the ItemsControl in HomeView.xaml (Title + the dot color, matching the
    // score-colored dot per issue that Optimizer.ps1 draws next to each issue label).
    public record HealthIssueRow(string Title, Brush DotColor)
    {
        // Snapshot, never a mutable Freezable shared with a realized visual.
        public Brush DotColor { get; init; } = FrozenBrushSnapshot(DotColor);

        internal static Brush FrozenBrushSnapshot(Brush brush)
        {
            if (brush.IsFrozen) return brush;
            var snapshot = brush.CloneCurrentValue();
            snapshot.Freeze();
            return snapshot;
        }
    }

    // Bindable row for the Disk Analysis legend (WrapPanel below the single segmented bar).
    public record DiskLegendRow(string CategoryLabel, string LegendText, Brush BarColor, IReadOnlyList<string> Roots)
    {
        public IReadOnlyList<string> ExcludedRoots { get; init; } = Array.Empty<string>();
    }

    // Presentation-only severity from the readings already shown on the card.
    // These are advisory display thresholds, not device-specific safety limits.
    // Bounded presentation history, fed by the existing metric refreshes only.
    // Unknown samples are gaps, never zeroes; no timer, sensor or persistence.
    internal sealed class HardwareUsageHistory
    {
        internal const int Capacity = 24;
        private readonly Queue<int?> _samples = new();
        internal int Count => _samples.Count;
        internal IEnumerable<int?> Samples => _samples;
        internal static int? Normalize(int? value) => value is >= 0 and <= 100 ? value : null;
        internal void Push(int? value, bool temperature = false)
        {
            if (_samples.Count == Capacity) _samples.Dequeue();
            _samples.Enqueue(temperature ? NormalizeTemperature(value) : Normalize(value));
        }
        internal static int? NormalizeTemperature(int? value) => value.HasValue && SensorService.IsValidTemperature(value.Value) ? value : null;
        internal void Clear() => _samples.Clear();
    }

    public sealed class HardwareSparkline : FrameworkElement
    {
        private readonly HardwareUsageHistory _history = new();
        internal int SampleCount => _history.Count;

        public static readonly DependencyProperty IsTemperatureProperty =
            DependencyProperty.Register(nameof(IsTemperature), typeof(bool), typeof(HardwareSparkline),
                new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender,
                    (d, _) => ((HardwareSparkline)d).Clear()));

        public bool IsTemperature
        {
            get => (bool)GetValue(IsTemperatureProperty);
            set => SetValue(IsTemperatureProperty, value);
        }

        public static readonly DependencyProperty LineBrushProperty =
            DependencyProperty.Register(nameof(LineBrush), typeof(Brush), typeof(HardwareSparkline),
                new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender));

        public Brush LineBrush
        {
            get => (Brush)GetValue(LineBrushProperty);
            set => SetValue(LineBrushProperty, value);
        }

        internal void Push(int? value)
        {
            if (!IsVisible) return;
            _history.Push(value, IsTemperature);
            InvalidateVisual();
        }

        internal void Clear()
        {
            if (_history.Count == 0) return;
            _history.Clear();
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            if (ActualWidth <= 4 || ActualHeight <= 4 || LineBrush == null) return;
            var pen = new Pen(LineBrush, 1.7);
            var baseline = new Pen(LineBrush, 0.6);
            dc.PushOpacity(0.18);
            dc.DrawLine(baseline, new Point(2, ActualHeight - 2), new Point(ActualWidth - 2, ActualHeight - 2));
            dc.Pop();
            Point? previous = null;
            int index = HardwareUsageHistory.Capacity - _history.Count;
            foreach (var sample in _history.Samples)
            {
                if (sample is int value)
                {
                    var point = new Point(2 + (ActualWidth - 4) * index / (HardwareUsageHistory.Capacity - 1),
                        2 + (ActualHeight - 4) * (1 - value / (IsTemperature ? 150.0 : 100.0)));
                    if (previous is Point last) dc.DrawLine(pen, last, point);
                    else dc.DrawEllipse(LineBrush, null, point, 1.5, 1.5);
                    previous = point;
                }
                else previous = null;
                index++;
            }
        }
    }

    public sealed class HardwareCardSeverityConverter : System.Windows.Data.IMultiValueConverter
    {
        private static int? Read(object? value, string suffix)
        {
            if (value is not string text || !text.EndsWith(suffix, StringComparison.Ordinal)) return null;
            return int.TryParse(text[..^suffix.Length], out var number) ? number : null;
        }

        internal static string Severity(string device, int? temperature, int? usage)
        {
            var (warm, hot) = device switch
            {
                "CPU" => (70, 85), "GPU" => (75, 85),
                "RAM" => (60, 75), "Disk" => (50, 60), _ => (int.MaxValue, int.MaxValue)
            };
            var validTemperature = temperature.HasValue && SensorService.IsValidTemperature(temperature.Value);
            var validUsage = usage is >= 0 and <= 100;
            var capacity = device is "RAM" or "Disk";
            if ((validTemperature && temperature >= hot) || (capacity && validUsage && usage >= 95)) return "Critical";
            if ((validTemperature && temperature >= warm) || (capacity && validUsage && usage >= 85)) return "Warning";
            return "Neutral";
        }

        public object Convert(object[] values, Type targetType, object parameter, System.Globalization.CultureInfo culture)
            => Severity(parameter as string ?? "", values.Length > 0 ? Read(values[0], "°C") : null,
                values.Length > 1 ? Read(values[1], "%") : null);

        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, System.Globalization.CultureInfo culture)
            => throw new NotSupportedException();
    }

    internal static class NativeMethods
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
        }

        [DllImport("kernel32.dll", EntryPoint = "GlobalMemoryStatusEx", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool NativeGlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

        public static bool GlobalMemoryStatusEx(out MEMORYSTATUSEX status)
        {
            status = new MEMORYSTATUSEX();
            status.dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>();
            return NativeGlobalMemoryStatusEx(ref status);
        }
    }

    public class SecurityRowVm
    {
        public SecurityRowVm(SecurityItem item)
        {
            Label = item.Label;
            Detail = item.Detail;
            var dot = new System.Windows.Media.SolidColorBrush(item.Level switch
            {
                SecurityLevel.Good => System.Windows.Media.Color.FromRgb(0x4C, 0xAF, 0x50),
                SecurityLevel.Warning => System.Windows.Media.Color.FromRgb(0xF5, 0x9E, 0x0B),
                _ => System.Windows.Media.Color.FromRgb(0x9E, 0x9E, 0x9E),
            });
            dot.Freeze();
            Dot = dot;
        }
        public string Label { get; }
        public string Detail { get; }
        public System.Windows.Media.Brush Dot { get; }
    }
}
