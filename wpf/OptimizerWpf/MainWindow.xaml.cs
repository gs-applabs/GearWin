using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using OptimizerWpf.Services;
using OptimizerWpf.Views;

namespace OptimizerWpf;

/// <summary>
/// Interaction logic for MainWindow.xaml
/// </summary>
public partial class MainWindow : Window
{
    // 6.1.0 - προαιρετικό παράθυρο χωρίς πλαίσιο (Ρυθμίσεις Εμφάνισης). Το WindowStyle/AllowsTransparency πρέπει
    // να οριστούν ΠΡΙΝ το πρώτο Show() - γι' αυτό διαβάζεται η ρύθμιση εδώ και η αλλαγή ισχύει στην επόμενη εκκίνηση.
    private readonly bool _borderless = !AppSettingsService.Current.NativeWindowFrame; // true = δικό μας πλαίσιο (AllowsTransparency)

    private void ApplyBorderlessChrome()
    {
        AllowsTransparency = true;
        WindowStyle = WindowStyle.None;
        // 6.2.5 - λεπτό περίγραμμα ώστε το παράθυρο να φαίνεται "με border" (η διαφάνεια δουλεύει ζωντανά εδώ).
        BorderThickness = new Thickness(1);
        SetResourceReference(BorderBrushProperty, "CardBorderBrush");
        SourceInitialized += (_, _) => (PresentationSource.FromVisual(this) as System.Windows.Interop.HwndSource)?.AddHook(WorkAreaHook);
        System.Windows.Shell.WindowChrome.SetWindowChrome(this, new System.Windows.Shell.WindowChrome
        {
            CaptionHeight = 84, ResizeBorderThickness = new Thickness(6), GlassFrameThickness = new Thickness(0),
            CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false,
        });
        BorderlessButtons.Visibility = Visibility.Visible;
    }


    // 6.2.5 - με AllowsTransparency+WindowStyle.None η μεγιστοποίηση θα κάλυπτε και τη γραμμή εργασιών:
    // περιορίζουμε το μέγιστο μέγεθος στην περιοχή εργασίας της οθόνης όπου βρίσκεται το παράθυρο.
    private const int WM_GETMINMAXINFO = 0x0024;
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] private struct PT { public int x, y; }
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] private struct MMI { public PT ptReserved, ptMaxSize, ptMaxPosition, ptMinTrackSize, ptMaxTrackSize; }
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] private struct RC { public int left, top, right, bottom; }
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] private struct MONINFO { public int cbSize; public RC rcMonitor, rcWork; public int dwFlags; }
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, int flags);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONINFO mi);

    private IntPtr WorkAreaHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg != WM_GETMINMAXINFO) return IntPtr.Zero;
        try
        {
            var mon = MonitorFromWindow(hwnd, 2 /* MONITOR_DEFAULTTONEAREST */);
            var info = new MONINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<MONINFO>() };
            if (mon != IntPtr.Zero && GetMonitorInfo(mon, ref info))
            {
                var mmi = System.Runtime.InteropServices.Marshal.PtrToStructure<MMI>(lParam);
                mmi.ptMaxPosition.x = info.rcWork.left - info.rcMonitor.left;
                mmi.ptMaxPosition.y = info.rcWork.top - info.rcMonitor.top;
                mmi.ptMaxSize.x = info.rcWork.right - info.rcWork.left;
                mmi.ptMaxSize.y = info.rcWork.bottom - info.rcWork.top;
                System.Runtime.InteropServices.Marshal.StructureToPtr(mmi, lParam, true);
                handled = true;
            }
        }
        catch { /* best-effort */ }
        return IntPtr.Zero;
    }

    public MainWindow() : this(false) { }

    internal MainWindow(bool deferInitialPage)
    {
        InitializeComponent();
        HealthScoreService.SnapshotAvailable += OnHealthSnapshot;
        HealthScoreService.Invalidated += QueueHealthAttentionRefresh;
        LanguageService.Changed += QueueHealthAttentionRefresh;
        Closed += (_, _) =>
        {
            _attentionClosed = true;
            HealthScoreService.SnapshotAvailable -= OnHealthSnapshot;
            HealthScoreService.Invalidated -= QueueHealthAttentionRefresh;
            LanguageService.Changed -= QueueHealthAttentionRefresh;
        };
        if (_borderless) ApplyBorderlessChrome();
        Height = Math.Min(880, SystemParameters.WorkArea.Height * 0.95);
        // Set the initial selected tab AFTER InitializeComponent, not via IsChecked="True" in XAML -
        // XAML-set IsChecked fires the Checked event synchronously WHILE the rest of the window's
        // named elements (ContentHost, declared later in the document) are still being wired up by
        // the generated InitializeComponent, causing a NullReferenceException on ContentHost. Doing
        // it here guarantees the full object graph already exists when the event fires.
        if (!deferInitialPage) TabHome.IsChecked = true;
        else
        {
            // --tray starts the existing shell and background services, not the
            // Home page's full visual tree. A tray shortcut can select a route
            // first; the first visible activation otherwise selects Home.
            IsVisibleChanged += EnsureInitialPageOnShow;
        }
        // ΔΙΟΡΘΩΣΗ - ρητό αίτημα χρήστη: ο υπότιτλος "Complete PC Care" να εμφανίζεται στα απαραίτητα
        // πεδία - εδώ, δίπλα στην έκδοση, κάτω από το όνομα "GearWin".
        TxtAppVersion.Text = $"Complete PC Care  ·  {App.DisplayVersion}";
        RefreshThemeToggleLabel();

        // ApplyLanguage below constructs the localized menu and search index once.
        SyncThemePicker();

        StatusService.Changed += OnStatusChanged;
        Closed += (_, _) =>
        {
            StatusService.Changed -= OnStatusChanged;
            _navigationAccessibilityRefresh?.Abort();
            _navigationAccessibilityRefresh = null;
            _languagePageRefresh?.Abort();
            _languagePageRefresh = null;
        };
        StatusService.ReportKey("Ready");

        ThemeManager.AttachBackground(AppBackground);
        ThemeManager.Changed += ApplyPcManagerSkinLayout;
        Closed += (_, _) => ThemeManager.Changed -= ApplyPcManagerSkinLayout;
        ApplyMenuModeVisibility();

        // REQ-580-05: port του MotionDeskStudio's opacity slider - Math.Clamp(60,100) ίδιο κάτω
        // όριο, ώστε ένα κατεστραμμένο/παλιό persisted ποσοστό να μην κάνει ποτέ το παράθυρο
        // αδιάβαστο ή αόρατο.

        ApplyLanguage();
        LanguageService.Changed += ApplyLanguage;
        Closed += (_, _) => LanguageService.Changed -= ApplyLanguage;

        // ΔΙΟΡΘΩΣΗ (χρήστης ζήτησε μέτρηση: "δες αν βαραίνει η εφαρμογή πολύ") - επιβεβαιώθηκε
        // ζωντανά ότι το Pause/Resume του ThemedBackgroundControl (βλ. ThemeManager.AttachBackground)
        // ΔΕΝ αρκούσε από μόνο του - το CPU έμενε στο ~4% ακόμα και ελαχιστοποιημένο. Το γρανάζι του
        // τίτλου έχει ΔΙΚΟ ΤΟΥ, ανεξάρτητο DoubleAnimation με RepeatBehavior=Forever (βλ.
        // ThreeGearIcon.StartSpin) - ίδια λογική εδώ, ίδιος λόγος (δεν έχει νόημα να περιστρέφεται
        // κάτι που δεν είναι καν ορατό).
        void RefreshMotion()
        {
            if (CanAnimateChrome()) TitleGear.StartSpin(); else TitleGear.StopSpin();
            RefreshStatusMotion();
            RefreshHealthMotion();
        }
        Deactivated += (_, _) => RefreshMotion();
        Activated += (_, _) => RefreshMotion();
        StateChanged += (_, _) => RefreshMotion();
        IsVisibleChanged += (_, _) => RefreshMotion();
        Action profileChanged = () => Dispatcher.BeginInvoke(new Action(RefreshMotion));
        PerformanceProfileService.Changed += profileChanged;
        System.ComponentModel.PropertyChangedEventHandler systemMotionChanged = (_, e) =>
        {
            if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == nameof(SystemParameters.ClientAreaAnimation)) profileChanged();
        };
        SystemParameters.StaticPropertyChanged += systemMotionChanged;
        Closed += (_, _) =>
        {
            PerformanceProfileService.Changed -= profileChanged;
            SystemParameters.StaticPropertyChanged -= systemMotionChanged;
            _toastTimer?.Stop();
            TitleGear.StopSpin();
            _spinnerStoryboard.Stop(this);
            ((Storyboard)Resources["PulseAttentionDotStoryboard"]).Stop(this);
        };

        FitWidthToTabs();
        SizeChanged += (_, _) => AdaptTabStripToWidth();
        Loaded += (_, _) => { AdaptTabStripToWidth(); NameTabButtonsForAutomation(); };

        // Reuse the shared health snapshot, refresh after invalidation only while visible.
        Loaded += (_, _) => RequestHealthAttention();
        IsVisibleChanged += (_, _) => RequestHealthAttention();
        StateChanged += (_, _) => RequestHealthAttention();
    }

    private void EnsureInitialPageOnShow(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (!IsVisible) return;
        IsVisibleChanged -= EnsureInitialPageOnShow;
        if (ContentHost.Content == null) SelectTab("Home");
    }

    private static readonly (string Key, Func<MainWindow, TextBlock> Label)[] TabLabels =
    {
        ("TabHome", w => w.LblTabHome), ("TabHealth", w => w.LblTabHealth),
        ("TabNetwork", w => w.LblTabNetwork), ("TabTweaks", w => w.LblTabTweaks), ("TabGamesMedia", w => w.LblTabGamesMedia),
        ("TabBloatware", w => w.LblTabBloatware),
        ("TabSystem", w => w.LblTabSystem),
    };

    // 6.2.5 - το πλάτος του παραθύρου υπολογίζεται από τη ΜΕΓΑΛΥΤΕΡΗ λωρίδα καρτελών ανάμεσα σε ΟΛΕΣ τις γλώσσες
    // (14), ώστε σε καμία γλώσσα να μην κόβεται/κυλά η λωρίδα και το παράθυρο να μη "τεντώνει" περισσότερο από
    // όσο χρειάζεται. Η λωρίδα είναι κεντραρισμένη (HorizontalAlignment=Center): στη φαρδύτερη γλώσσα το κενό
    // δεξιά της τελευταίας καρτέλας (Σύστημα) = κενό αριστερά της Αρχικής (24px)· στις στενότερες μοιράζεται ίσα.
    private void FitWidthToTabs()
    {
        try
        {
            double widest = 0;
            foreach (var lang in LanguageService.AllTranslations.Keys)
            {
                var dict = LanguageService.AllTranslations[lang];
                foreach (var (key, label) in TabLabels)
                    label(this).Text = dict.TryGetValue(key, out var t) ? t : LanguageService.T(key);
                TabStrip.InvalidateMeasure();
                TabStrip.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                widest = Math.Max(widest, TabStrip.DesiredSize.Width);
            }
            foreach (var (key, label) in TabLabels) label(this).Text = LanguageService.T(key); // επιστροφή στην τρέχουσα γλώσσα

            var margins = TabStripScroll.Margin.Left + TabStripScroll.Margin.Right;
            var frame = _borderless ? 2 : 16; // πλαίσιο Windows (αριστερά+δεξιά) - ο Width του Window το περιλαμβάνει
            var needed = widest + margins + frame;
            var max = SystemParameters.WorkArea.Width * 0.98;
            Width = Math.Clamp(needed, MinWidth, Math.Max(MinWidth, max));
        }
        catch { /* αν αποτύχει η μέτρηση μένει το πλάτος του XAML */ }
    }

    // 6.5.3: όταν η λωρίδα καρτελών ΔΕΝ χωράει (στενό παράθυρο, οθόνη 1920px με κλιμάκωση 150%, μεγάλη γλώσσα), η τελευταία καρτέλα φαινόταν
    // κομμένη στο δεξί άκρο. Τώρα τα ονόματα των ΜΗ επιλεγμένων καρτελών κρύβονται (μένει το εικονίδιο, με tooltip) ώστε να φαίνονται ΟΛΕΣ οι
    // καρτέλες και το όνομα της τρέχουσας· όταν το παράθυρο ξαναμεγαλώσει, επιστρέφουν όλα τα ονόματα. Η οριζόντια κύλιση παραμένει ως δίχτυ ασφαλείας.
    private bool _adaptingTabs;

    private void AdaptTabStripToWidth()
    {
        if (_adaptingTabs) return;
        _adaptingTabs = true;
        try
        {
            if (TabStripScroll.Visibility != Visibility.Visible || TabStripScroll.ActualWidth <= 0) return;
            var tabs = new List<(RadioButton Tab, TextBlock Label)>();
            foreach (var (_, getLabel) in TabLabels)
            {
                var label = getLabel(this);
                if (label.Parent is StackPanel { Parent: RadioButton rb }) tabs.Add((rb, label));
            }
            if (tabs.Count == 0) return;
            foreach (var (_, label) in tabs) label.Visibility = Visibility.Visible;
            // ΠΛΗΡΗΣ διάταξη, όχι TabStrip.Measure(): το WPF δεν περνά την "βρώμικη" κατάσταση από ένα TextBlock στους γονείς του αμέσως, και το Measure
            // επέστρεφε τα παλιά (cached) μεγέθη των RadioButton - η λωρίδα φαινόταν "χωράει" ενώ οι καρτέλες ξεπερνούσαν το παράθυρο.
            // 6.9.4: οι περιγραφές των καρτελών φαίνονται ΠΑΝΤΑ και οι καρτέλες μένουν σε ΜΙΑ γραμμή: αν δεν χωράνε, μικραίνει σταδιακά το
            // padding/γράμμα (18/13 -> 4/10)· μόνο αν ούτε έτσι χωράνε μένει η οριζόντια κύλιση (με όλα τα κείμενα ορατά).
            foreach (var (tab, label) in tabs) { label.Visibility = Visibility.Visible; tab.ToolTip = null; }
            foreach (var (pad, size, gap) in new[] { (18.0, 13.0, 3.0), (12.0, 13.0, 3.0), (9.0, 12.0, 3.0), (6.0, 11.0, 2.0), (4.0, 11.0, 1.0), (4.0, 10.0, 1.0), (3.0, 10.0, 0.0), (2.0, 9.0, 0.0), (0.0, 9.0, 0.0) })
            {
                foreach (var (tab, label) in tabs) { tab.Padding = new Thickness(pad, 9, pad, 9); tab.Margin = new Thickness(0, 0, gap, 0); label.FontSize = size; }
                TabStripScroll.UpdateLayout();
                if (TabStrip.ActualWidth <= TabStripScroll.ViewportWidth + 1) break;
            }
        }
        catch { /* η προσαρμογή είναι διακοσμητική: αν αποτύχει μένει η οριζόντια κύλιση */ }
        finally { _adaptingTabs = false; }
    }

    // GEARWIN.MD: όταν η λωρίδα καρτελών δεν χωράει, η ρόδα του ποντικιού με hover να την κυλάει -
    // το ScrollViewer δέχεται wheel μόνο κατακόρυφα από προεπιλογή, εδώ είναι καθαρά οριζόντια λωρίδα
    // (VerticalScrollBarVisibility="Disabled"), οπότε προωθείται απευθείας σε οριζόντια κύλιση.
    private void RevealSelectedTab()
    {
        if (TabStripScroll.Visibility != Visibility.Visible) return;
        var tag = _currentTabTag;
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (_currentTabTag != tag || TabStripScroll.Visibility != Visibility.Visible) return;
            var selected = TabStrip.Children.OfType<RadioButton>().FirstOrDefault(tab => (string?)tab.Tag == tag);
            if (TabStripScroll.ScrollableWidth > 0) selected?.BringIntoView();
        }), DispatcherPriority.Loaded);
    }

    private void TabStripScroll_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (TabStripScroll.ScrollableWidth <= 0) return;
        TabStripScroll.ScrollToHorizontalOffset(TabStripScroll.HorizontalOffset - e.Delta);
        e.Handled = true;
    }

    private bool _attentionDirty = true;
    private bool _attentionScanning;
    private bool _attentionClosed;
    private int _attentionQueued;

    // Publication is asynchronous, ordered by the existing snapshot lock.
    // The health scanner never touches a WPF control.
    private void OnHealthSnapshot(HealthResult result)
    {
        if (Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished) return;
        try
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_attentionClosed || !HealthScoreService.IsCurrent(result)) return;
                HealthAttentionState.Instance.Apply(result);
                RefreshHealthMotion();
                AdaptTabStripToWidth();
            }), DispatcherPriority.DataBind);
        }
        catch (InvalidOperationException) { /* dispatcher is shutting down */ }
    }

    private void QueueHealthAttentionRefresh()
    {
        if (Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished) return;
        if (System.Threading.Interlocked.Exchange(ref _attentionQueued, 1) != 0) return;
        try
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                System.Threading.Interlocked.Exchange(ref _attentionQueued, 0);
                if (_attentionClosed) return;
                _attentionDirty = true;
                RequestHealthAttention();
            }), DispatcherPriority.Background);
        }
        catch (InvalidOperationException)
        {
            System.Threading.Interlocked.Exchange(ref _attentionQueued, 0);
        }
    }

    private void RequestHealthAttention()
    {
        if (_attentionClosed || _attentionScanning || !_attentionDirty ||
            !IsLoaded || !IsVisible || WindowState == WindowState.Minimized) return;
        _ = CheckHealthAttentionAsync();
    }

    private async System.Threading.Tasks.Task CheckHealthAttentionAsync()
    {
        _attentionScanning = true;
        _attentionDirty = false;
        try
        {
            var result = await HealthScoreService.ComputeAsync(priority: CorePriority.Background);
            if (!HealthScoreService.IsCurrent(result)) _attentionDirty = true;
        }
        catch (Exception ex) { System.Diagnostics.Trace.TraceWarning("Health attention unavailable: " + ex.GetType().Name); }
        finally
        {
            _attentionScanning = false;
            RequestHealthAttention();
        }
    }

    // ΝΕΟ - roadmap "Toast/snackbar για ολοκλήρωση εργασιών παρασκηνίου" - καλείται από όποια
    // καρτέλα/παράθυρο το χρειάζεται μέσω (Window.GetWindow(this) as MainWindow)?.ShowToast(...).
    // Fade-in + ελαφριά ανύψωση (16px -> 0), παραμένει ~3.5s, μετά fade-out.
    private DispatcherTimer? _toastTimer;

    // ΝΕΟ - βελτίωση: πριν, ένα δεύτερο toast κατά τη διάρκεια του πρώτου έσβηνε σιωπηλά το πρώτο
    // μήνυμα (απλή επανεκκίνηση του ίδιου timer με το νέο κείμενο) - αν έτρεχαν πολλαπλές background
    // εργασίες σχεδόν ταυτόχρονα (π.χ. Full Maintenance + driver scan), ο χρήστης έχανε την πρώτη
    // ειδοποίηση χωρίς να το καταλάβει. Τώρα μπαίνει σε ουρά και εμφανίζεται αμέσως μετά το τρέχον -
    // ΑΚΟΜΑ ένα toast τη φορά στην οθόνη (καμία αλλαγή στο οπτικό layout/μέγεθος), απλά καμία απώλεια
    // μηνύματος πια.
    private readonly Queue<string> _toastQueue = new();
    private bool _toastShowing;

    public void ShowToast(string message)
    {
        if (_toastShowing) { _toastQueue.Enqueue(message); return; }
        DisplayToast(message);
    }

    private void DisplayToast(string message)
    {
        _toastShowing = true;
        TxtToastMessage.Text = message;

        var fadeIn = new DoubleAnimation(1, TimeSpan.FromMilliseconds(200));
        ToastHost.BeginAnimation(OpacityProperty, fadeIn);
        var slideIn = new DoubleAnimation(0, TimeSpan.FromMilliseconds(200));
        ToastTranslate.BeginAnimation(TranslateTransform.YProperty, slideIn);

        _toastTimer?.Stop();
        _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.5) };
        _toastTimer.Tick += (_, _) =>
        {
            _toastTimer!.Stop();
            var fadeOut = new DoubleAnimation(0, TimeSpan.FromMilliseconds(250));
            fadeOut.Completed += (_, _) =>
            {
                _toastShowing = false;
                if (_toastQueue.Count > 0) DisplayToast(_toastQueue.Dequeue());
            };
            ToastHost.BeginAnimation(OpacityProperty, fadeOut);
        };
        _toastTimer.Start();
    }

    // Επεκτάθηκε πέρα από το αρχικό μονο-παράθυρο proof-of-concept (ρητό αίτημα χρήστη) - οι τίτλοι
    // καρτελών του κύριου παραθύρου μεταφράζονται τώρα ζωντανά, μαζί με το κλασικό μενού/search
    // index (ClassicMenuModel.Groups είναι πλέον property, όχι readonly field - ξαναχτίζεται εδώ σε
    // κάθε αλλαγή γλώσσας, ίδιο μοτίβο με τις άλλες λίστες tweaks/features που έγιναν properties σε
    // αυτό το πέρασμα - ρητό αίτημα χρήστη: "μετάφρασε τα όλα").
    private void ApplyLanguage()
    {
        // Στατικοί συνδρομητές: μπορεί να κληθεί από άλλο thread (π.χ. υπηρεσία παρασκηνίου/δοκιμή) - εκτελείται στο thread του παραθύρου.
        if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(ApplyLanguage); return; }
        HealthAttentionState.Instance.Relocalize(LanguageService.Current);
        LblTabHome.Text = LanguageService.T("TabHome");
        LblTabHealth.Text = LanguageService.T("TabHealth");
        LblTabNetwork.Text = LanguageService.T("TabNetwork");
        LblTabTweaks.Text = LanguageService.T("TabTweaks");
        LblTabGamesMedia.Text = LanguageService.T("TabGamesMedia");
        LblTabBloatware.Text = LanguageService.T("TabBloatware");
        LblTabSystem.Text = LanguageService.T("TabSystem");
        Dispatcher.BeginInvoke(new Action(AdaptTabStripToWidth), System.Windows.Threading.DispatcherPriority.Loaded);   // η νέα γλώσσα αλλάζει τα πλάτη των ονομάτων

        PopulateClassicMenu();
        _searchIndex = BuildSearchIndex();
        if (SearchPopup.IsOpen || TxtSearch.Text.Length > 0) RefreshSearchResults();
        ConfigureRail();
        NameTabButtonsForAutomation();

        // ΔΙΟΡΘΩΣΗ (χρήστης ανέφερε: "κάποια elements μένουν στην προηγούμενη γλώσσα μέχρι το
        // κλείσιμο και άνοιγμα ξανά") - το SidebarNav είναι μόνιμο UserControl (μόνο Visibility
        // toggle, ποτέ δεν ξαναδημιουργείται), βλ. σχόλιο στο RefreshLanguage() εκεί.
        Sidebar.RefreshLanguage();

        // Ίδιο bug class - η οριζόντια "μοντέρνα λωρίδα μενού" (MenuMode="HorizontalModern",
        // εναλλακτική του πλευρικού μενού) έδειχνε τα ίδια 6 shortcuts με το SidebarNav αλλά μέσω
        // {x:Static local:SidebarShortcuts.All} στο XAML - αξιολογείται ΜΙΑ φορά στο InitializeComponent
        // και ποτέ ξανά. Τώρα έχει x:Name ώστε να μπορεί να ξαναοριστεί εδώ, ίδιο μοτίβο με το
        // ListPcManagerRail ακριβώς από πάνω.
        ListHorizModernShortcuts.ItemsSource = SidebarShortcuts.All;
        if (HorizModernStrip.Visibility == Visibility.Visible)
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (HorizModernStrip.Visibility != Visibility.Visible) return;
                HorizModernStrip.BeginAnimation(WidthProperty, null);
                HorizModernStrip.Width = FitHorizModernStrip();
            }), DispatcherPriority.Loaded);
        RefreshPageForLanguage();

        // Re-render the current result without replacing it on a language switch.
        RefreshStatusSnapshot();

        RefreshThemeToggleLabel();
    }

    // Port του $isPCManagerSkin κλάδου του Update-SidebarDockLayout (Optimizer.ps1 ~7426-7451) - όταν
    // το θέμα "Microsoft PC Manager" είναι ενεργό, η οριζόντια λωρίδα καρτελών/hamburger/πλευρικό
    // μενού κρύβονται και αντικαθίστανται από την κάθετη μπάρα εικονιδίων (PcManagerRail).
    private bool _menuForcedBySkin;

    // 6.1.0 - γενίκευση για ΟΛΑ τα skins (βλ. SkinCatalog): διάταξη πλοήγησης (καρτέλες / στενή μπάρα /
    // πλατιά μπάρα / μόνο κλασικό μενού), ορατότητα γραμμής μενού, και εναλλαγή hero/κανονικής Αρχικής.
    private void ApplyPcManagerSkinLayout()
    {
        // Στατικοί συνδρομητές: μπορεί να κληθεί από άλλο thread (π.χ. υπηρεσία παρασκηνίου/δοκιμή) - εκτελείται στο thread του παραθύρου.
        if (Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished) return;
        if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(ApplyPcManagerSkinLayout); return; }
        var skin = ThemeManager.CurrentSkin;
        var nav = skin?.Nav ?? SkinNav.Tabs;
        var isRail = nav is SkinNav.CompactRail or SkinNav.WideRail;
        var isMenuOnly = nav == SkinNav.MenuOnly;

        TabStripScroll.Visibility = (isRail || isMenuOnly) ? Visibility.Collapsed : Visibility.Visible;
        PcManagerRail.Visibility = isRail ? Visibility.Visible : Visibility.Collapsed;
        ColRail.Width = isRail ? GridLength.Auto : new GridLength(0);
        BtnHamburger.Visibility = (!isRail && !isMenuOnly && !ThemeManager.IsWindowsClassicSkin && AppSettingsService.Current.SidebarEnabled) ? Visibility.Visible : Visibility.Collapsed;
        if (isRail) ConfigureRail();
        if (isRail || isMenuOnly || ThemeManager.IsWindowsClassicSkin)
        {
            _sidebarVisible = false;
            HideHorizModernStrip();
            ApplySidebarLayout();
        }

        // Skins με ΜΟΝΙΜΗ γραμμή μενού (Windows Classic, Office Ribbon): πάντα ορατή. Φεύγοντας από
        // τέτοιο skin επιστρέφει στην προεπιλογή (κρυμμένη, Ctrl+M) αντί να μένει "κολλημένη".
        if (skin?.ShowMenuBar == true)
        {
            ClassicMenu.Visibility = Visibility.Visible;
            _menuForcedBySkin = true;
        }
        else if (_menuForcedBySkin)
        {
            ClassicMenu.Visibility = Visibility.Collapsed;
            _menuForcedBySkin = false;
        }

        // Αν είμαστε στην Αρχική και το skin άλλαξε από/προς hero Αρχική, ξαναφτιάχνεται το περιεχόμενο.
        if (ContentHost.Content != null && _currentTabTag == "Home" && (ContentHost.Content is PcManagerHomeView) != (skin?.HeroHome == true))
            ShowTabContent("Home", LanguageService.T("TabHome"));
        // Refresh the existing Home presentation when switching between
        // non-hero skins, without rebuilding telemetry or starting another scan.
        if (ContentHost.Content is UserControl home)
            (home.FindName("SkinActions") as SkinQuickActions)?.Refresh();
        if (ContentHost.Content is HomeView dashboard) dashboard.RefreshHardwareLayout();
        SyncRailSelection();
    }

    private string _currentTabTag = "Home";

    private const double RailExpandedWidth = 232;
    private const double RailCollapsedWidth = 80;

    // Ίδια λογική με το MotionDesk Studio (ToggleSidebarCollapsed): αποθηκευμένη κατάσταση, αλλιώς προεπιλογή του skin.
    private bool RailCollapsed => AppSettingsService.Current.RailCollapsed ?? (ThemeManager.CurrentSkin?.Nav == SkinNav.CompactRail);

    private void ConfigureRail(bool animate = false)
    {
        var collapsed = RailCollapsed;
        ListPcManagerRail.ItemTemplate = (DataTemplate)Resources[collapsed ? "RailItemIcon" : "RailItemWide"];
        ListPcManagerRail.ItemsSource = null;
        ListPcManagerRail.ItemsSource = NavItems.All;

        RailSettingsLabel.Text = LanguageService.T("AppearanceSettingsTitle");
        RailSettingsLabel.Visibility = collapsed ? Visibility.Collapsed : Visibility.Visible;
        RailSettingsButton.HorizontalContentAlignment = collapsed ? HorizontalAlignment.Center : HorizontalAlignment.Left;
        RailSettingsButton.Padding = collapsed ? new Thickness(0, 9, 0, 9) : new Thickness(14, 9, 14, 9);
        ((StackPanel)RailSettingsButton.Content).Children[0].SetValue(FrameworkElement.MarginProperty, collapsed ? new Thickness(0) : new Thickness(0, 0, 12, 0));
        RailSettingsButton.ToolTip = collapsed ? RailSettingsLabel.Text : null;
        RailCollapseGlyph.Text = collapsed ? "\uE76C" : "\uE76B"; // › / ‹ (Segoe MDL2)

        var target = collapsed ? RailCollapsedWidth : RailExpandedWidth;
        PcManagerRail.BeginAnimation(WidthProperty, null);
        if (!animate || PcManagerRail.ActualWidth <= 0) { PcManagerRail.Width = target; return; }
        var anim = new DoubleAnimation(PcManagerRail.ActualWidth, target, new Duration(TimeSpan.FromMilliseconds(180)))
        { EasingFunction = new QuadraticEase() };
        anim.Completed += (_, _) => { PcManagerRail.BeginAnimation(WidthProperty, null); PcManagerRail.Width = target; };
        PcManagerRail.BeginAnimation(WidthProperty, anim);
    }

    private void RailCollapseToggle_Click(object sender, RoutedEventArgs e)
    {
        AppSettingsService.Current.RailCollapsed = !RailCollapsed;
        AppSettingsService.Save();
        ConfigureRail(animate: true);
    }

    private void RailSettings_Click(object sender, RoutedEventArgs e) =>
        new AppearanceSettingsWindow { Owner = this }.ShowDialog();

    private void PcManagerRailRadio_Click(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton { Tag: NavItem item }) SelectTab(item.Tag);
    }

    private void RailRadio_Loaded(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton { Tag: NavItem item } rb) rb.IsChecked = item.Tag == _currentTabTag;
    }

    // Συγχρονίζει την επιλεγμένη καρτέλα με την πλατιά μπάρα (αλλαγή καρτέλας από Ctrl+1..8/μενού/αναζήτηση).
    private void SyncRailSelection()
    {
        for (var i = 0; i < ListPcManagerRail.Items.Count; i++)
        {
            if (ListPcManagerRail.ItemContainerGenerator.ContainerFromIndex(i) is not DependencyObject container) continue;
            var rb = FindDescendant<RadioButton>(container);
            if (rb is { Tag: NavItem item }) rb.IsChecked = item.Tag == _currentTabTag;
        }
    }

    private static T? FindDescendant<T>(DependencyObject root) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match) return match;
            var deeper = FindDescendant<T>(child);
            if (deeper != null) return deeper;
        }
        return null;
    }

    private readonly Storyboard _spinnerStoryboard = BuildSpinnerStoryboard();
    // ΒΕΛΤΙΩΣΗ (πρόταση "αναζήτηση παντού"): εκτός από τις εγγραφές του κλασικού μενού, το ευρετήριο περιλαμβάνει πλέον ΚΑΘΕ κάρτα
    // κάθε καρτέλας (π.χ. "Βελτιστοποίηση › Gaming Mode") - η επιλογή ανοίγει την καρτέλα που τη φιλοξενεί.
    private static readonly (string Tag, string[] CardKeys)[] CardIndex =
    {
        ("Home", new[] { "Home_PerfMonitoring", "Home_HealthScore", "Home_Pinned", "Home_UpdatesTitle", "Home_SecurityTitle", "Home_DiskAnalysis", "Home_RecentActivity" }),
        ("Bloatware#0", new[] { "Opt_SectionUpdates", "Optimization_SoftwareUpdate", "Opt_WindowsUpdatesCardTitle", "Opt_NightlyUpdates", "Optimization_Drivers", "Optimization_DriverStore", "Advanced_GhostDevices" }),
        ("Bloatware#1", new[] { "Bloatware_Builtin", "Advanced_OptionalFeatures", "Bloatware_Recommended", "Bloatware_UwpManager", "Bloatware_DeepUninstall", "Bloatware_UsageReview" }),
        ("Health#0", new[] { "Timeline_Title" }),
        ("System#1", new[] { "Appr_FontsInstalledTitle", "Appr_FontsSuggestedTitle" }),
        ("Health#1", new[] { "Opt_ModesSection", "Optimization_GamingMode", "Optimization_OfficeMode", "Opt_UltimatePerformance", "Opt_AutoGamingMode", "Opt_ScheduledMaintenance", "System_Processes", "System_Benchmark", "Page_Title" }),
        ("Health#2", new[] { "Health_RegistryCleaner", "Health_ScanRegistry", "Health_RegBackupHistory", "Health_BrowserCache", "System_Storage", "Advanced_DuplicateFinder", "Sys_DiagnosticCleanupTitle" }),
        ("Health#3", new[] { "Advanced_ScheduledTasks", "Advanced_BootTimeline", "System_Startup", "System_Services" }),
        ("Health#0", new[] { "Health_Tools", "Health_WinRE", "Health_DiskTrend" }),
        ("Network#0", new[] { "Network_PrivacyTitle", "Network_PasswordManagerTitle", "Network_WifiPasswordsTitle", "Network_FirewallRules", "Network_OpenPorts", "Network_FirewallPolicy", "Advanced_Autologon", "FolderLock_Title" }),
        ("Network#1", new[] { "Network_TrafficPerApp", "Network_QuickDns", "Network_HostsEditor" }),
        ("Tweaks", new[] { "Tweaks_NamedProfilesTitle", "Tweaks_Main", "Tweaks_AiCopilot", "Tweaks_Performance", "Tweaks_LighterWindows", "Tweaks_Encryption", "Tweaks_VisualEffects", "Tweaks_RightClick" }),
        ("GamesMedia#0", new[] { "Games_LibraryTitle", "Games_PerGameTitle", "Games_TweaksTitle", "Games_ShaderTitle", "Games_SaveBackupTitle" }),
        ("System#0", new[] { "Media_CodecsTitle", "Media_MovedTitle" }),
        ("System#1", new[] { "Reports_Title" }),
        ("System#1", new[] { "System_RestorePoints", "Backup_Title", "Optimization_DriverBackup", "Transfer_Title", "Transfer_Check", "Transfer_ExportApps", "Transfer_ExportSelected", "Migration_ExportProfile", "Migration_CreatePlan", "Migration_CompareDestination", "Migration_VerifyLocalWindows" }),
        ("System#0", new[] { "Sys_MbTitle", "Sys_DrivesTitle", "Sys_OsTitle", "Sys_NetTitle", "Sys_CpuTitle", "Sys_BatteryTitle", "Sys_RamTitle", "Sys_GpuTitle" }),
        ("System#0", new[] { "Media_DisplaysTitle", "Media_AudioTitle", "Media_PrivacyTitle" }),
        ("System#1", new[] { "Advanced_Maintenance", "Advanced_Toolbox", "UsbHistory_Title", "Wsl_Title", "Rgb_Title" }),
    };

    internal static List<SearchResultRow> BuildSearchIndex()
    {
        var rows = ClassicMenuModel.Groups
            .SelectMany(g => g.Items.SelectMany(l => l.Children ?? new[] { l }).Select(leaf => new SearchResultRow(leaf.Icon, leaf.Label, g.Header, leaf)))
            .ToList();
        var tabs = NavItems.All.ToDictionary(n => n.Tag, n => n);
        foreach (var (tag, keys) in CardIndex)
        {
            if (!tabs.TryGetValue(tag.Split('#')[0], out var tab)) continue;
            foreach (var key in keys)
            {
                var text = LanguageService.T(key);
                if (string.IsNullOrWhiteSpace(text) || text == key) continue;
                var label = $"{tab.Label} › {text}";
                rows.Add(new SearchResultRow(tab.Icon, label, tab.Label, new MenuLeaf(tab.Icon, label, new MenuAction(tag, null))) { SettingKey = key });
            }
        }
        // Settings results navigate directly to their existing settings tab.
        foreach (var (key, tabIndex) in new (string Key, int TabIndex)[]
        {
            ("Appr_DesktopWidget", 0), ("Appr_UpdateNotifications", 0),
            ("Appr_SelfUpdateCheckBox", 0), ("Appr_LowDiskNotifications", 0),
            ("Appr_LaunchToTray", 0), ("Appr_AnimatedBg", 1),
            ("Appr_NativeFrame", 1), ("Appr_SidebarEnabled", 2),
            ("Perf_Title", 0), ("Appr_SelfUpdateTitle", 0), ("Appr_BackupTitle", 0),
            ("Appr_AppTheme", 1), ("Appr_AppSkin", 1), ("Appr_Opacity", 1), ("Appr_SetDefaultTheme", 1),
            ("Appr_MenuMode", 2), ("Appr_SidebarPosition", 2), ("Appr_AppLanguage", 2)
        })
        {
            var label = LanguageService.T(key);
            if (string.IsNullOrWhiteSpace(label) || label == key) continue;
            var group = LanguageService.T("Menu_Settings");
            rows.Add(new SearchResultRow("", label, group, new MenuLeaf("", label,
                new MenuAction(null, "AppearanceSettings:" + tabIndex))) { SettingKey = key });
        }
        // Include recently implemented actions in the same localized index;
        // selecting a result navigates to its existing card, never executes it.
        void AddTransferAction(string tag, TransferText key)
        {
            if (!tabs.TryGetValue(tag.Split('#')[0], out var tab)) return;
            var label = $"{tab.Label} › {TransferLocalization.T(key)}";
            rows.Add(new SearchResultRow(tab.Icon, label, tab.Label, new MenuLeaf(tab.Icon, label, new MenuAction(tag, null)))
                { SettingKey = "TransferAction:" + key });
        }
        foreach (var key in new[] { TransferText.Copy, TransferText.Bundle, TransferText.Verify, TransferText.Stage, TransferText.OfflineKit, TransferText.EditorImport })
            AddTransferAction("System#1", key);
        AddTransferAction("GamesMedia#0", TransferText.GameSaves);
        return rows.Where(IsSearchDestination).GroupBy(r => (r.Label, r.Leaf.Action.NavigateTag, r.Leaf.Action.DestinationKey))
            .Select(g => g.OrderByDescending(row => row.SettingKey != null).First())
            .Select(row => row with { Keywords = SearchCatalogKeywords(row) }).ToList();
    }

    private List<SearchResultRow> _searchIndex = new();
    private bool _commandPaletteActive;
    private WeakReference<IInputElement>? _searchReturnFocus;

    private static Storyboard BuildSpinnerStoryboard()
    {
        var anim = new DoubleAnimation(0, 360, new Duration(System.TimeSpan.FromSeconds(0.9)))
        {
            RepeatBehavior = RepeatBehavior.Forever
        };
        Storyboard.SetTargetName(anim, "SpinnerRotate");
        Storyboard.SetTargetProperty(anim, new PropertyPath(RotateTransform.AngleProperty));
        var sb = new Storyboard();
        sb.Children.Add(anim);
        return sb;
    }

    // Μοναδικός συνδρομητής του StatusService - κάθε προβολή/υπηρεσία απλώς καλεί
    // StatusService.SetBusy/SetIdle, χωρίς να ξέρει τίποτα για το status bar ή το spinner.
    // ΔΙΟΡΘΩΣΗ (χρήστης ανέφερε: "κάποια elements μένουν στην προηγούμενη γλώσσα μέχρι το κλείσιμο
    // και άνοιγμα ξανά") - το StatusService.Changed μεταδίδει ΗΔΗ-μεταφρασμένο κείμενο (business
    // event, όχι language event), οπότε το TxtStatus έμενε παγωμένο στην παλιά γλώσσα μέχρι το
    // επόμενο άσχετο SetBusy/SetIdle από κάποια καρτέλα. Το _statusIsIdle παρακολουθεί αν η γραμμή
    // κατάστασης είναι αυτή τη στιγμή σε ανάπαυση, ώστε το ApplyLanguage() να μπορεί να ξαναστείλει
    // ένα φρέσκο "Έτοιμο" στη νέα γλώσσα - καλύπτει την κοινή, μόνιμη κατάσταση ηρεμίας· ένα σπάνιο
    // "παγωμένο" αποτέλεσμα συγκεκριμένης ενέργειας (π.χ. "Ο λειτουργία Office ενεργοποιήθηκε") αυτο-
    // επουλώνεται μόλις γίνει η επόμενη πραγματική ενέργεια, ίδιο πνεύμα με άλλες μικρές μεταβατικές
    // περιπτώσεις σε αυτή την εφαρμογή.
    private bool _statusIsIdle = true;
    private bool _spinnerRunning;
    private bool _healthPulseRunning;

    private bool CanAnimateChrome() => IsVisible && IsActive && WindowState != WindowState.Minimized && VisualMotion.IsAllowed;

    private void RefreshStatusMotion()
    {
        bool animate = !_statusIsIdle && CanAnimateChrome();
        if (animate == _spinnerRunning) return;
        _spinnerRunning = animate;
        if (animate) _spinnerStoryboard.Begin(this, true);
        else _spinnerStoryboard.Stop(this);
    }

    private void RefreshHealthMotion()
    {
        bool animate = new[] { "Health", "Network", "System" }.Any(key =>
            HealthAttentionState.Instance[key].Visibility == Visibility.Visible) && CanAnimateChrome();
        if (animate == _healthPulseRunning) return;
        _healthPulseRunning = animate;
        var pulse = (Storyboard)Resources["PulseAttentionDotStoryboard"];
        if (animate) pulse.Begin(this, true); else pulse.Stop(this);
    }

    private int _statusRefreshQueued;

    private void OnStatusChanged(string message, bool busy)
    {
        // Coalesce bursts. Read current state on the dispatcher rather than replaying
        // stale messages that arrived from separate worker threads out of order.
        if (Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished) return;
        if (!Dispatcher.CheckAccess())
        {
            if (System.Threading.Interlocked.Exchange(ref _statusRefreshQueued, 1) == 0)
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    System.Threading.Interlocked.Exchange(ref _statusRefreshQueued, 0);
                    RefreshStatusSnapshot();
                }));
            return;
        }
        RefreshStatusSnapshot();
    }

    private void StatusDetails_Changed(object sender, RoutedEventArgs e)
    {
        if (TxtStatusDetails == null) return;
        TxtStatusDetails.Visibility = StatusDetailsToggle.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        RefreshStatusSnapshot();
    }

    private void StatusScroll_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (sender is not ScrollViewer scroll || scroll.ScrollableWidth <= 0) return;
        scroll.ScrollToHorizontalOffset(scroll.HorizontalOffset - e.Delta);
        e.Handled = true;
    }

    private void RefreshStatusSnapshot()
    {
        var details = StatusService.Capture();
        var message = details.Message;
        var busy = details.Busy;
        _statusIsIdle = !busy;
        if (details.ForegroundCount == 0 && _languageRefreshPending &&
            _languagePageRefresh?.Status != DispatcherOperationStatus.Pending &&
            !Dispatcher.HasShutdownStarted)
        {
            _languagePageRefresh = Dispatcher.BeginInvoke(new Action(() =>
            {
                _languagePageRefresh = null;
                RefreshPageForLanguage();
            }));
        }
        if (!busy && string.IsNullOrWhiteSpace(message)) message = LanguageService.T("Ready");
        TxtStatus.Text = $"{LanguageService.T("StatusPrefix")}{message}";
        StatusDetailsToggle.Content = (StatusDetailsToggle.IsChecked == true ? "▾ " : "▴ ") + details.Count;
        if (TxtStatusDetails.Visibility == Visibility.Visible)
        {
            var lines = details.Active.Select(m => "• " + m).ToList();
            if (!string.IsNullOrWhiteSpace(details.Notice)) lines.Add(details.Notice);
            if (lines.Count == 0) lines.Add(message);
            if (details.Recent.Length > 0) { lines.Add("────────"); lines.AddRange(details.Recent); }
            var detailText = string.Join(Environment.NewLine, lines);
            if (TxtStatusDetails.Text != detailText) TxtStatusDetails.Text = detailText;
        }
        ActivitySpinner.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        RefreshStatusMotion();
    }

    // Ctrl+1..6 (εναλλαγή καρτέλας) + Ctrl+M (εμφάνιση/απόκρυψη κλασικού μενού) - ρητό αίτημα
    // χρήστη. Το InputGestureText πάνω στα MenuItem του κλασικού μενού είναι μόνο ΚΕΙΜΕΝΟ (WPF δεν
    // το συνδέει αυτόματα με πραγματική συντόμευση εκτός αν υπάρχει ICommand+InputBinding) - αυτός
    // ο handler είναι η πραγματική υλοποίηση πίσω από αυτό το κείμενο.
    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers == ModifierKeys.Alt && e.SystemKey is Key.Left or Key.Right)
        {
            e.Handled = NavigateHistory(e.SystemKey == Key.Left ? -1 : 1);
            return;
        }
        if (Keyboard.Modifiers != ModifierKeys.Control) return;

        if (e.Key == Key.M)
        {
            // Στο "Windows Classic" skin η κλασική γραμμή μενού είναι ΠΑΝΤΑ ορατή (ρητό αίτημα χρήστη) -
            // το Ctrl+M δεν πρέπει να μπορεί να την κρύψει εκεί.
            if (ThemeManager.CurrentSkin?.ShowMenuBar != true)
                ClassicMenu.Visibility = ClassicMenu.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
            e.Handled = true;
            return;
        }

        // ΝΕΟ - roadmap "έλεγξε αν χρειάζονται νέες συντομεύσεις πληκτρολογίου" - Ctrl+F για εστίαση
        // στο πεδίο αναζήτησης είναι μία από τις πιο καθιερωμένες συμβάσεις πληκτρολογίου (browsers,
        // IDEs, κ.λπ.) και έλειπε εντελώς - πριν ο χρήστης έπρεπε πάντα να κάνει κλικ με το ποντίκι
        // στο πεδίο. SelectAll ώστε μια ήδη υπάρχουσα αναζήτηση να αντικαθίσταται αμέσως πληκτρολογώντας,
        // όχι να προστίθεται στο τέλος της.
        // ΝΕΟ (6.1.0) - Ctrl+K: παλέτα εντολών (ίδιο καθολικό πεδίο αναζήτησης - βρίσκει καρτέλες, εργαλεία
        // και ρυθμίσεις από το ενιαίο ευρετήριο μενού) - συνήθης σύμβαση σε εφαρμογές/IDEs.
        // Ctrl+J: Κέντρο Συντήρησης & Ασφάλειας.
        if (e.Key == Key.J)
        {
            OpenDestination("Center_Title");
            e.Handled = true;
            return;
        }

        if (e.Key == Key.F || e.Key == Key.K)
        {
            // Search is covered by the horizontal modern menu while expanded.
            if (HorizModernStrip.Visibility == Visibility.Visible) HideHorizModernStrip();
            if (Keyboard.FocusedElement is IInputElement focus && !ReferenceEquals(focus, TxtSearch) && !ListSearchResults.IsKeyboardFocusWithin)
                _searchReturnFocus = new WeakReference<IInputElement>(focus);
            TxtSearch.Focus();
            TxtSearch.SelectAll();
            // Ctrl+K opens useful navigation even before the user types.
            // Ctrl+F remains the existing text-search shortcut.
            _commandPaletteActive = e.Key == Key.K;
            RefreshSearchResults();
            e.Handled = true;
            return;
        }

        // ΝΕΟ - Ctrl+H ανοίγει απευθείας τον Πλήρη Έλεγχο Υγείας (ίδιο παράθυρο με το κουμπί στην
        // Αρχική/tray) - "H" για Health, χωρίς σύγκρουση με καμία άλλη ήδη καθιερωμένη συντόμευση.
        if (e.Key == Key.H)
        {
            new Views.HealthCheckWindow { Owner = this }.ShowDialog();
            e.Handled = true;
            return;
        }

        var tag = ShortcutDestination(e.Key);
        if (tag == null) return;
        SelectTab(tag);
        e.Handled = true;
    }

    // Route to the shared tab/subpage resolver in all navigation skins.
    internal static string? ShortcutDestination(Key key)
    {
        int value = (int)key;
        int digit = value >= (int)Key.D1 && value <= (int)Key.D9 ? value - (int)Key.D0 :
            value >= (int)Key.NumPad1 && value <= (int)Key.NumPad9 ? value - (int)Key.NumPad0 : 0;
        return NavItems.ShortcutDestination(digit);
    }

    // ΔΙΟΡΘΩΣΗ (χρήστης ανέφερε: "όταν κλείνω το παράθυρο κλείνει και το tray") - δεν υπήρχε ΚΑΝΕΝΑΣ
    // Closing handler εδώ, οπότε το X του παραθύρου έκλεινε το MainWindow κανονικά, και επειδή το
    // ShutdownMode είναι OnLastWindowClose (βλ. App.xaml.cs) αυτό πυροδοτούσε πλήρες Application
    // shutdown - μαζί του TrayIconService.Stop() (το tray icon εξαφανιζόταν) ΚΑΙ όλες οι άλλες
    // "πάντα ενεργές" υπηρεσίες παρασκηνίου (Clipboard hotkey, Desktop Widget, Auto Gaming Mode). Αυτό
    // αναιρούσε το νόημα του ήδη υπάρχοντος tray μενού ("Άνοιγμα κύριου παραθύρου"/"Έξοδος" - βλ.
    // TrayIconService._openMainItem/_exitItem) - αν το X έκλεινε ήδη τα πάντα, το "Έξοδος" θα ήταν
    // περιττό. Τώρα το X απλώς ΚΡΥΒΕΙ το παράθυρο (minimize-to-tray, ίδιο μοτίβο με το
    // RestoreMainWindow's .Show()) εκτός αν η έξοδος είναι πραγματικά σκόπιμη
    // (TrayIconService.IsExiting=true, οριζόμενο ΑΠΟΚΛΕΙΣΤΙΚΑ από το tray's "Έξοδος" πριν καλέσει
    // Application.Current.Shutdown() - διαφορετικά η εφαρμογή δεν θα μπορούσε ΠΟΤΕ να κλείσει πραγματικά,
    // αφού το Shutdown() κλείνει ΚΑΙ αυτό το ίδιο το MainWindow, πυροδοτώντας ξανά αυτό το Closing).
    private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
    {
        if (TrayIconService.IsExiting) return;
        e.Cancel = true;
        Hide();
    }

    // 6.1.0 - διαφάνεια με native layered window (όπως το MotionDesk Studio) - βλ. WindowOpacityService.
    // Εφαρμόζεται όταν δημιουργηθεί το HWND και ξανά από τις Ρυθμίσεις Εμφάνισης (slider).
    private void Window_SourceInitialized(object? sender, EventArgs e)
    {
        ApplyWindowOpacity();
        // Το WPF μπορεί να ξαναστήσει το παράθυρο στο πρώτο render/εμφάνιση - ξαναεφαρμόζουμε τη διαφάνεια τότε.
        ContentRendered += (_, _) => ApplyWindowOpacity();
        IsVisibleChanged += (_, _) => { if (IsVisible) ApplyWindowOpacity(); };
    }

    // Δικό μας πλαίσιο (default, AllowsTransparency): Window.Opacity - δουλεύει πάντα ζωντανά. Native πλαίσιο Windows: layered alpha (best effort).
    public void ApplyWindowOpacity()
    {
        var percent = WindowOpacityService.ClampPercent(AppSettingsService.Current.WindowOpacityPercent);
        if (_borderless) { Opacity = percent / 100.0; return; }
        if (!WindowOpacityService.Apply(this, percent) && percent < 100)
            System.Diagnostics.Debug.WriteLine("Window opacity: layered alpha was not confirmed by Windows");
    }

    private void BtnMinimizeWindow_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void BtnMaximizeRestoreWindow_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void BtnCloseWindow_Click(object sender, RoutedEventArgs e) => Close();

    // Γλυφ Μεγιστοποίηση/Επαναφορά στη λειτουργία χωρίς πλαίσιο.
    private void Window_StateChanged(object? sender, EventArgs e)
    {
        if (TxtMaximizeGlyph == null) return;
        TxtMaximizeGlyph.Text = WindowState == WindowState.Maximized ? "\uE923" : "\uE922";
    }

    private void TabButton_Checked(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton rb || rb.Tag is not string tag) return;
        ShowTabContent(tag, GetTabLabel(rb) ?? tag);
    }

    // Tab pill Content is now an icon+text StackPanel (ρητό αίτημα χρήστη: εικονίδια στις καρτέλες),
    // όχι πλέον απλό string - rb.Content.ToString() θα επέστρεφε το όνομα του StackPanel type αντί
    // για το πραγματικό ελληνικό label, οπότε τραβάμε το κείμενο από το δεύτερο TextBlock παιδί.
    // 6.9.1: προσβασιμότητα - στη συμπαγή λωρίδα οι καρτέλες δείχνουν μόνο εικονίδιο· οι screen readers/UI Automation χρειάζονται όνομα.
    internal void NameTabButtonsForAutomation()
    {
        foreach (var rb in TabStrip.Children.OfType<RadioButton>())
            if (GetTabLabel(rb) is { Length: > 0 } label) System.Windows.Automation.AutomationProperties.SetName(rb, label);
    }

    private static string? GetTabLabel(RadioButton rb) =>
        (rb.Content as StackPanel)?.Children.OfType<TextBlock>().LastOrDefault()?.Text;

    // Shared by the tab strip's RadioButtons AND the classic menu's "Προβολή" submenu (ρητό αίτημα
    // χρήστη) - keeps both navigation paths in sync instead of duplicating the switch logic.
    private int _pendingSubPage;
    private readonly NavigationHistory _navigationHistory = new();

    private string? CurrentNavigationRoute() => ContentHost.Content switch
    {
        CompositeTabView page when page.CurrentPage >= 0 => page.TabTag + "#" + page.CurrentPage,
        HomeView or PcManagerHomeView => "Home#0",
        TweaksView => "Tweaks#0",
        _ => null
    };

    private void RecordNavigation() => _navigationHistory.Record(CurrentNavigationRoute());

    private string? _pageLanguage;
    private bool _languageRefreshPending;
    private DispatcherOperation? _languagePageRefresh;
    private DispatcherOperation? _navigationAccessibilityRefresh;

    // Text that a page assigns from code is read when the page is built, so a language change
    // rebuilds the visible page. While an operation owns a status scope the rebuild waits.
    private void RefreshPageForLanguage()
    {
        var route = CurrentNavigationRoute();
        if (route == null || _pageLanguage == LanguageService.Current) { _languageRefreshPending = false; return; }
        // Home only reads, so it rebuilds at once; other pages may own an operation the user started.
        if (!route.StartsWith("Home#", System.StringComparison.Ordinal) && StatusService.ForegroundCount > 0) { _languageRefreshPending = true; return; }
        _languageRefreshPending = false;
        var parts = route.Split('#');
        if (ContentHost.Content is CompositeTabView previous) previous.PageChanged -= RecordNavigation;
        ContentHost.Content = null;
        _pendingSubPage = int.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture);
        ShowTabContent(parts[0], parts[0]);
    }

    private bool NavigateHistory(int direction) => _navigationHistory.TryMove(direction, route =>
    {
        SelectTab(route);
        return CurrentNavigationRoute() == route;
    });

    private void ShowTabContent(string tag, string label)
    {
        _currentTabTag = tag;
        if (ContentHost.Content == null || ContentHost.Content is not CompositeTabView shown || shown.TabTag != tag)
            _pageLanguage = LanguageService.Current;
        var subPage = _pendingSubPage;
        _pendingSubPage = 0;
        if (ContentHost.Content is CompositeTabView current && current.TabTag == tag)
        {
            current.SelectPage(subPage);
            RecordNavigation();
            SyncRailSelection();
            RevealSelectedTab();
            return;
        }
        // Only the Home/Optimization tabs are fully ported so far - every other tab shows a labeled
        // placeholder until it's ported in a later session (see the staged migration plan).
        // 6.5.0: οι καρτέλες που ανασυντέθηκαν (βλ. TabLayout.cs) χτίζονται από κάρτες υπαρχουσών προβολών, με υπο-σελίδες (chips).
        if (ContentHost.Content is CompositeTabView previous) previous.PageChanged -= RecordNavigation;
        ContentHost.Content = TabLayout.IsComposite(tag) ? new CompositeTabView(tag, subPage) : tag switch
        {
            "Home" => ThemeManager.CurrentSkin?.HeroHome == true ? new PcManagerHomeView() : new HomeView(),
            "GamesMedia" => new GamesMediaView(),
            "Tweaks" => new TweaksView(),
            _ => new PlaceholderView(label)
        };
        if (ContentHost.Content is CompositeTabView next) next.PageChanged += RecordNavigation;
        RecordNavigation();

        // ΝΕΟ (roadmap: "ομαλή μετάβαση καρτελών") - απαλό fade-in αντί για ακαριαία εναλλαγή
        // περιεχομένου· μικρή διάρκεια (180ms) ώστε να μην καθυστερεί αισθητά την πλοήγηση.
        ContentHost.BeginAnimation(OpacityProperty, null);
        if (Services.PerformanceProfileService.Current.TabFadeEnabled) {
        ContentHost.Opacity = 0;
        ContentHost.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1,
            new Duration(TimeSpan.FromMilliseconds(180))) { EasingFunction = new System.Windows.Media.Animation.QuadraticEase(), FillBehavior = FillBehavior.Stop });
        ContentHost.Opacity = 1;
        } else ContentHost.Opacity = 1;
        SyncRailSelection();
        AdaptTabStripToWidth();
        RevealSelectedTab();
        // CompositeTabView already names its current page on its own coalesced
        // idle callback; the shell covers only non-composite routes.
        if (ContentHost.Content is not CompositeTabView &&
            _navigationAccessibilityRefresh?.Status != DispatcherOperationStatus.Pending)
            _navigationAccessibilityRefresh = Dispatcher.BeginInvoke(new Action(() =>
            {
                _navigationAccessibilityRefresh = null;
                if (ContentHost.Content is not CompositeTabView) App.NameUnlabelledToggles(ContentHost);
            }), DispatcherPriority.ApplicationIdle);
    }

    // Γεμίζει ΟΛΟΚΛΗΡΟ το κλασικό μενού (4 ομάδες: Εργαλεία/Προβολή/Ρυθμίσεις/Βοήθεια) από το κοινό
    // ClassicMenuModel.Groups αντί για χειρόγραφα MenuItem στο XAML (βλ. ClassicMenuModel.cs) - το
    // ΙΔΙΟ μοντέλο τροφοδοτεί και το πλευρικό μενού (SidebarNav), ώστε τα δύο να μην αποκλίνουν ποτέ.
    private void PopulateClassicMenu()
    {
        // ΔΙΟΡΘΩΣΗ (χρήστης ανέφερε με screenshot: "διπλότυπα" στη γραμμή μενού) - η μέθοδος καλείται
        // ΚΑΙ απευθείας στον constructor ΚΑΙ μέσα από την ApplyLanguage() (η οποία επίσης καλείται
        // στον constructor, στην εκκίνηση) - χωρίς Clear() εδώ, κάθε ομάδα προστίθεται στο
        // ClassicMenu.Items ΔΥΟ φορές ήδη από την πρώτη εκκίνηση της εφαρμογής.
        ClassicMenu.Items.Clear();
        foreach (var group in ClassicMenuModel.Groups)
        {
            if (group.Flat)
            {
                var flatLeaf = group.Items[0];
                var flatItem = new MenuItem { Header = $"{group.Icon} {group.Header}" };
                flatItem.Click += (_, _) => HandleLeafClick(flatLeaf);
                ClassicMenu.Items.Add(flatItem);
                continue;
            }

            var groupItem = new MenuItem { Header = $"{group.Icon} {group.Header}" };
            foreach (var leaf in group.Items)
                groupItem.Items.Add(BuildMenuItem(leaf));
            ClassicMenu.Items.Add(groupItem);
        }
    }

    private MenuItem BuildMenuItem(MenuLeaf leaf)
    {
        var mi = new MenuItem
        {
            Header = BuildLeafHeader(leaf),
            Tag = leaf,
            InputGestureText = leaf.Shortcut ?? "",
        };
        if (leaf.Children != null)
            foreach (var child in leaf.Children) mi.Items.Add(BuildMenuItem(child));
        else
            mi.Click += (_, _) => HandleLeafClick(leaf);
        return mi;
    }

    private static object BuildLeafHeader(MenuLeaf leaf)
    {
        var nav = leaf.Action.NavigateTag?.Split('#')[0];
        var glyph = NavItems.All.FirstOrDefault(n => n.Tag == nav);
        if (glyph != null)
            return new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Children =
                {
                    new HeaderGlyphIcon { Kind = glyph.IconKind, Width = 16, Height = 16, Margin = new Thickness(0, 0, 6, 0), IsHitTestVisible = false },
                    new TextBlock { Text = leaf.Label },
                },
            };
        if (string.IsNullOrEmpty(leaf.Icon)) return leaf.Label;
        return new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Children =
            {
                new TextBlock { Text = leaf.Icon, Margin = new Thickness(0, 0, 6, 0) },
                new TextBlock { Text = leaf.Label },
            },
        };
    }

    // Κοινή δρομολόγηση για ΚΑΘΕ leaf είτε κλασικού μενού είτε πλευρικού μενού: είτε πλοήγηση σε
    // καρτέλα, είτε "δεν έχει μεταφερθεί ακόμα" μήνυμα - ίδια σημασιολογία με το πρώην
    // MenuViewTab_Click/MenuNotPorted_Click, τώρα ενοποιημένη σε ένα σημείο.
    private void HandleLeafClick(MenuLeaf leaf)
    {
        if (leaf.Action.NavigateTag != null) SelectTab(leaf.Action.NavigateTag);
        else if (leaf.Action.DestinationKey != null) OpenDestination(leaf.Action.DestinationKey);
    }

    // Κοινή δρομολόγηση: βρίσκει το αντίστοιχο RadioButton στη λωρίδα καρτελών και το τσεκάρει - το
    // TabButton_Checked αναλαμβάνει από εκεί (ShowTabContent), οπότε το κλασικό μενού/Ctrl+1..8 ΔΕΝ
    // χρειάζεται να ξέρουν τίποτα το ένα για το άλλο.
    // internal (όχι private) - v3.2.0: το HomeView's νέο κουμπί κατάστασης δικτύου το καλεί
    // απευθείας για να πηδήξει στην καρτέλα Δίκτυο & Ασφάλεια (βλ. HomeView.xaml.cs's
    // BtnOpenNetworkTab_Click) - ίδιο assembly, ασφαλές χωρίς να γίνει πλήρως public API.
    // tagSpec: "Tag" ή "Tag#N" (N = υπο-σελίδα της καρτέλας, βλ. TabLayout).
    internal void SelectTab(string tagSpec)
    {
        if (!TabLayout.TryResolveNavigation(tagSpec, out var tag, out var sub)) return;

        foreach (var child in TabStrip.Children)
        {
            if (child is not RadioButton rb || rb.Tag as string != tag) continue;
            _pendingSubPage = sub;
            if (rb.IsChecked == true) ShowTabContent(tag, GetTabLabel(rb) ?? tag); // ήδη επιλεγμένη καρτέλα: ανανέωση σε άλλη υπο-σελίδα
            else rb.IsChecked = true;
            return;
        }
    }

    // Το πλευρικό μενού (SidebarNav) είναι ΜΟΝΟ 6 συντομεύσεις προς δευτερεύοντα παράθυρα (βλ.
    // SidebarShortcuts.cs) - πλέον ΟΛΑ ανοίγουν το πραγματικό τους παράθυρο (ολοκλήρωση μεταφοράς).
    private void Sidebar_ShortcutClicked(SidebarShortcut shortcut) => OpenDestination(shortcut.DestinationKey);

    private bool _sidebarVisible;

    // Port του $btnHamburger.Add_Click (Optimizer.ps1 ~8147) - το "SidebarEnabled" είναι ο ΜΟΝΙΜΟΣ
    // (persisted) γενικός διακόπτης του χαρακτηριστικού (Ρυθμίσεις Εμφάνισης > Μενού) - το ίδιο το
    // κλικ στο ☰ αλλάζει ΜΟΝΟ την προσωρινή, κατά τη διάρκεια της συνεδρίας ορατότητα, ΔΕΝ γράφει
    // ξανά στη ρύθμιση (ίδια σημασιολογία με το ps1's Show/Hide-Sidebar - παροδικό, όχι ρύθμιση).
    // ΔΙΟΡΘΩΣΗ (χρήστης ανέφερε: "δεν βρίσκω πουθενά το πλευρικό και σύγχρονο μενού με το αντίστοιχο
    // κουμπί") - όσο το "Ενεργοποίηση πλευρικού μενού" είναι απενεργοποιημένο (Ρυθμίσεις Εμφάνισης >
    // Μενού), το ☰ έκανε ΑΠΟΛΥΤΑ ΤΙΠΟΤΑ (silent no-op, χωρίς ΚΑΝΕΝΑ οπτικό feedback) - από την οπτική
    // γωνία του χρήστη το χαρακτηριστικό απλά "εξαφανίζεται", χωρίς κανένα ίχνος για το πού να ψάξει.
    // Τώρα ανοίγει ΚΑΤΕΥΘΕΙΑΝ τις Ρυθμίσεις Εμφάνισης στην καρτέλα "Μενού" (initialTabIndex: 1) αντί
    // να μην κάνει τίποτα.
    private void BtnHamburger_Click(object sender, RoutedEventArgs e)
    {
        if (!AppSettingsService.Current.SidebarEnabled)
        {
            // ΔΙΟΡΘΩΣΗ (ROADMAP.md REQ-570-12) - το Μενού/Γλώσσα μετακινήθηκε από index 1 σε 2 μόλις
            // προστέθηκε η νέα καρτέλα "Ρυθμίσεις" ως πρώτη (index 0).
            new AppearanceSettingsWindow(initialTabIndex: 2) { Owner = this }.ShowDialog();
            return;
        }

        if (AppSettingsService.Current.MenuMode == "HorizontalModern")
        {
            if (HorizModernStrip.Visibility == Visibility.Visible) HideHorizModernStrip();
            else ShowHorizModernStrip();
            return;
        }

        _sidebarVisible = !_sidebarVisible;
        ApplySidebarLayout();
    }

    // Ρητό αίτημα χρήστη: "να ξετυλίγεται από το κινούμενο εικονίδιο" + "να καλύπτει και το search" -
    // ξεκινά με πλάτος 0 (δίπλα στο γρανάζι, ίδια θέση με τον τίτλο) και ανοίγει προς το φυσικό του
    // πλάτος· το TxtSearch/SearchPopup κρύβονται όσο είναι ανοιχτό ώστε να μην υπάρχει επικάλυψη.
    private void ShowHorizModernStrip()
    {
        TitleTextPanel.Visibility = Visibility.Collapsed;
        SearchBox.Visibility = Visibility.Collapsed;
        _commandPaletteActive = false;
        SearchPopup.IsOpen = false;
        HorizModernStrip.Visibility = Visibility.Visible;
        HorizModernScroll.ScrollToHorizontalOffset(0);
        UpdateLayout();

        var targetWidth = FitHorizModernStrip();
        if (!SystemParameters.ClientAreaAnimation || !Services.PerformanceProfileService.Current.TabFadeEnabled)
        {
            HorizModernStrip.Width = targetWidth;
            SizeChanged -= HorizStripWindowSizeChanged;
            SizeChanged += HorizStripWindowSizeChanged;
            return;
        }
        HorizModernStrip.Width = 0;
        var anim = new DoubleAnimation(0, targetWidth, new Duration(System.TimeSpan.FromMilliseconds(400))) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } };
        anim.Completed += (_, _) => { if (HorizModernStrip.Visibility == Visibility.Visible) { HorizModernStrip.BeginAnimation(WidthProperty, null); HorizModernStrip.Width = targetWidth; } };
        HorizModernStrip.BeginAnimation(WidthProperty, anim);
        SizeChanged -= HorizStripWindowSizeChanged;
        SizeChanged += HorizStripWindowSizeChanged;
    }

    // Όταν το παράθυρο αλλάζει μέγεθος με ανοιχτό το οριζόντιο μενού, ξαναχωρά τα κενά ώστε τα κουμπιά δεξιά να μένουν στη θέση τους.
    private void HorizStripWindowSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (HorizModernStrip.Visibility != Visibility.Visible) return;
        UpdateLayout();
        HorizModernStrip.BeginAnimation(WidthProperty, null);
        HorizModernStrip.Width = FitHorizModernStrip();
    }

    // Μικραίνει σταδιακά το εσωτερικό περιθώριο των στοιχείων και τα κενά ανάμεσά τους μέχρι να χωρέσουν στον διαθέσιμο χώρο
    // της στήλης (ανάμεσα στο λογότυπο και τα κουμπιά γλώσσας/θέματος/παραθύρου). Επιστρέφει το πλάτος της λωρίδας.
    private double FitHorizModernStrip()
    {
        var grid = (Grid)HorizModernStrip.Parent;
        var available = grid.ColumnDefinitions[1].ActualWidth - HorizModernStrip.Margin.Left - HorizModernStrip.Margin.Right;
        double width = 0;
        foreach (var (pad, sep) in new[] { (14.0, 3.0), (10.0, 2.0), (7.0, 2.0), (5.0, 1.0), (3.0, 1.0) })
        {
            Resources["HorizItemPadding"] = new Thickness(pad, 0, pad, 0);
            Resources["HorizSepMargin"] = new Thickness(sep, 0, sep, 0);
            HorizModernStripInner.InvalidateMeasure();
            HorizModernStripInner.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            width = HorizModernStripInner.DesiredSize.Width;
            if (width <= available) break;
        }
        return System.Math.Min(width, System.Math.Max(0, available));
    }

    private void HideHorizModernStrip()
    {
        SizeChanged -= HorizStripWindowSizeChanged;
        HorizModernStrip.BeginAnimation(WidthProperty, null);
        if (HorizModernStrip.IsKeyboardFocusWithin) FocusStableNavigation();
        HorizModernStrip.Visibility = Visibility.Collapsed;
        TitleTextPanel.Visibility = Visibility.Visible;
        SearchBox.Visibility = Visibility.Visible;
        TxtSearch.Visibility = Visibility.Visible;
    }

    private void HorizModernScroll_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (HorizModernScroll.ScrollableWidth <= 0) return;
        HorizModernScroll.ScrollToHorizontalOffset(HorizModernScroll.HorizontalOffset - e.Delta);
        e.Handled = true;
    }

    private void HorizModernItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: SidebarShortcut shortcut }) return;
        OpenDestination(shortcut.DestinationKey);
    }

    // Port του Apply-MenuModeSettings (Optimizer.ps1 ~6347) - επαναφέρει ΚΑΙ τα δύο εναλλακτικά UI
    // πλοήγησης (πλευρικό/οριζόντιο) σε καθαρή, κλειστή κατάσταση, μετά επανεφαρμόζει ό,τι ΘΑ έπρεπε
    // να είναι αυτόματα ορατό για τις τρέχουσες ρυθμίσεις (μόνιμα ενσωματωμένο πλευρικό μενού σε
    // MenuMode="Sidebar" όταν SidebarEnabled - ps1's startupSidebarShowTimer). Καλείται στο startup ΚΑΙ
    // από το AppearanceSettingsWindow όποτε αλλάζει MenuMode/SidebarEnabled/SidebarPosition, ώστε η
    // αλλαγή να φανεί άμεσα χωρίς επανεκκίνηση.
    public void ApplyMenuModeVisibility()
    {
        var focusedSurface = HorizModernStrip.IsKeyboardFocusWithin ? (FrameworkElement)HorizModernStrip
            : Sidebar.IsKeyboardFocusWithin ? Sidebar : null;
        var settings = AppSettingsService.Current;
        var skin = ThemeManager.CurrentSkin;
        bool sidebarWillRemain = settings.MenuMode == "Sidebar" && settings.SidebarEnabled &&
            (skin?.Nav ?? SkinNav.Tabs) == SkinNav.Tabs && !ThemeManager.IsWindowsClassicSkin;

        // WPF can retain logical keyboard focus on a collapsed descendant until
        // the next layout pass. Transfer focus before hiding its old surface.
        bool transfer = focusedSurface == HorizModernStrip || (focusedSurface == Sidebar && !sidebarWillRemain);
        if (transfer) FocusStableNavigation();

        HideHorizModernStrip();
        _sidebarVisible = settings.MenuMode == "Sidebar" && settings.SidebarEnabled;
        ApplySidebarLayout();
        ApplyPcManagerSkinLayout();

        if (transfer && IsLoaded)
        {
            UpdateLayout();
            if (focusedSurface!.IsKeyboardFocusWithin || Keyboard.FocusedElement is not UIElement { IsVisible: true })
                FocusStableNavigation();
        }
    }

    private void FocusStableNavigation()
    {
        var selected = TabStrip.Children.OfType<RadioButton>()
            .FirstOrDefault(rb => rb.IsChecked == true && rb.IsVisible && rb.IsEnabled);
        if (selected != null)
        {
            selected.BringIntoView();
            if (Keyboard.Focus(selected) == selected) return;
        }
        if (BtnHamburger.IsVisible && BtnHamburger.IsEnabled && Keyboard.Focus(BtnHamburger) == BtnHamburger) return;
        if (ClassicMenu.IsVisible && ClassicMenu.Items.OfType<MenuItem>().FirstOrDefault(i => i.IsEnabled && i.IsVisible) is MenuItem item)
            Keyboard.Focus(item);
    }

    // Υποστηρίζει ΚΑΙ τις δύο θέσεις (Δεξιά/Αριστερά, ρύθμιση "Μενού" του AppearanceSettingsWindow) -
    // εναλλάσσει ποια στήλη έχει το πλάτος του πλευρικού μενού και σε ποια στήλη βρίσκεται το καθένα
    // από τα δύο στοιχεία (Sidebar/ContentHostBorder), αντί να χρειάζεται ξεχωριστό Grid layout ανά θέση.
    private void ApplySidebarLayout()
    {
        var sidebarSize = _sidebarVisible ? GridLength.Auto : new GridLength(0);
        ColGap.Width = _sidebarVisible ? new GridLength(12) : new GridLength(0);

        if (AppSettingsService.Current.SidebarPosition == "Left")
        {
            ColA.Width = sidebarSize;
            ColC.Width = new GridLength(1, GridUnitType.Star);
            Grid.SetColumn(Sidebar, 1);
            Grid.SetColumn(ContentHostBorder, 3);
        }
        else
        {
            ColA.Width = new GridLength(1, GridUnitType.Star);
            ColC.Width = sidebarSize;
            Grid.SetColumn(Sidebar, 3);
            Grid.SetColumn(ContentHostBorder, 1);
        }
        if (!_sidebarVisible && Sidebar.IsKeyboardFocusWithin) FocusStableNavigation();
        Sidebar.Visibility = _sidebarVisible ? Visibility.Visible : Visibility.Collapsed;
    }

    // Ανοίγει το πραγματικό δευτερεύον παράθυρο για κάθε προορισμό μενού/πλευρικού μενού - πλέον ΟΛΑ
    // είναι υλοποιημένα (ολοκλήρωση μεταφοράς, ρητό αίτημα χρήστη). Οι ίδιες ετικέτες χρησιμοποιούνται
    // σκόπιμα διαφορετικές ανάμεσα σε κλασικό/πλευρικό μενού (βλ. SidebarShortcuts.cs), οπότε ελέγχονται
    // και οι δύο παραλλαγές εδώ.
    // ΔΙΟΡΘΩΣΗ (εξονυχιστικός έλεγχος εντόπισε μετά τη μετάφραση του μενού): το `key` εδώ ΠΡΕΠΕΙ να
    // είναι σταθερό LanguageService key name (π.χ. "Vive_Title"), ΟΧΙ μεταφρασμένο κείμενο - πριν
    // γινόταν match σε literal ελληνικό κείμενο, που θα έσπαγε τη δρομολόγηση σε κάθε άλλη γλώσσα
    // μετά τη μετάφραση των μενού (ClassicMenuModel.cs/SidebarShortcuts.cs).
    private void OpenDestination(string key) => OpenDestination(key, null);

    private void OpenDestination(string key, string? anchorKey)
    {
        // 6.1.0 - γλώσσα από το κλασικό μενού (Ρυθμίσεις > Γλώσσα).
        if (key == "App_Exit") { TrayIconService.ExitApplication(); return; }
        if (key.StartsWith("Lang:", StringComparison.Ordinal))
        {
            LanguageService.SetLanguage(key[5..]);
            return;
        }

        Window? window = key switch
        {
            // 6.1.0 - Ρυθμίσεις / Ρυθμίσεις Εμφάνισης / Ρυθμίσεις Μενού = tabs 0/1/2 του ίδιου παραθύρου.
            _ when key.StartsWith("AppearanceSettings:", StringComparison.Ordinal) && int.TryParse(key[19..], out var tabIndex)
                => new AppearanceSettingsWindow(tabIndex) { Owner = this },
            "Vive_Title" => new ViveToolWindow { Owner = this },
            "Uwp_Title" => new UwpAppManagerWindow { Owner = this },
            // ΝΕΟ - roadmap "έλεγξε αν χρειάζονται ανανεώσεις σε δευτερεύοντα παράθυρα/μενού" - ο
            // Πλήρης Έλεγχος Υγείας ήταν προσβάσιμος ΜΟΝΟ από κουμπί στην Αρχική (+ το tray, +το νέο
            // Ctrl+H) - πρόσθεσε εδώ ώστε να είναι προσβάσιμος ΚΑΙ από το κλασικό μενού/πλευρικό
            // μενού, ίδιο μοτίβο με τα υπόλοιπα δευτερεύοντα παράθυρα.
            "HealthCheck_Title" => new HealthCheckWindow { Owner = this },
            "Center_Title" => new MaintenanceCenterWindow { Owner = this },
            "AppearanceSettingsTitle" => new AppearanceSettingsWindow { Owner = this },
            // ΔΙΟΡΘΩΣΗ (ρητό αίτημα χρήστη: "ενσωμάτωσε το ιστορικό εκδόσεων στο ίδιο δευτερεύον
            // παράθυρο σε tab") - δεν υπάρχει πια ξεχωριστό VersionHistoryWindow, ανοίγει το ίδιο
            // HelpWindow κατευθείαν στο 3ο tab (index 2, βλ. HelpWindow.xaml), ίδιο μοτίβο με το
            // "License_Title" -> HelpWindow(initialTabIndex: 1) παρακάτω.
            "VerHist_Title" => new HelpWindow(initialTabIndex: 2) { Owner = this },
            "Help_Title" => new HelpWindow { Owner = this },
            "ActionLog_Title" => new ActionLogWindow { Owner = this },
            // ΔΙΟΡΘΩΣΗ (χρήστης ζήτησε: "στην Βοήθεια/Οδηγίες να ανοίγει το παράθυρο με δύο tabs όπου
            // το δεύτερο θα είναι η άδεια χρήσης") - δεν υπάρχει πια ξεχωριστό LicenseWindow, ανοίγει
            // το ίδιο HelpWindow κατευθείαν στο 2ο tab (index 1).
            "License_Title" => new HelpWindow(initialTabIndex: 1) { Owner = this },
            _ => null,
        };

        // ΔΙΟΡΘΩΣΗ (bug εντοπίστηκε - χρήστης ανέφερε: "ανοίγοντας το ιστορικό clipboard το παράθυρο
        // φαίνεται να κολλάει και βγάζει κάποιο μήνυμα λάθους") - το ClipboardHistoryWindow είναι
        // σχεδιασμένο ως ελαφρύ, αυτο-κλειόμενο popup (Window_Deactivated -> Close(), βλ. εκεί) για
        // την αρχική του χρήση μέσω tray icon/Win+Shift+V (TrayIconService: .Show(), ΧΩΡΙΣ Owner). Η
        // δρομολόγηση εδώ (πλευρικό μενού/κλασικό μενού) το άνοιγε με το ΓΕΝΙΚΟ .ShowDialog() παρακάτω -
        // ένα modal ShowDialog() πυροδοτεί Deactivated (άρα Close()) ΜΕΣΑ στο δικό του Window_Loaded,
        // ΠΡΙΝ ολοκληρωθεί η εσωτερική διαδικασία εμφάνισης του ShowDialog - ακριβώς το σφάλμα WPF
        // "Cannot set Visibility to Visible or call Show, ShowDialog, or WindowInteropHelper.
        // EnsureHandle while a Window is closing." Το ίδιο το παράθυρο ΔΕΝ έγινε ποτέ modal dialog -
        // το μη-αποκλειστικό .Show() (ίδιο με το tray icon) δουλεύει σωστά από ΚΑΘΕ σημείο εισόδου.
        if (key == "Guide_MenuItem") { Views.StartupGuideCoordinator.ShowWelcome(this); return; }
        if (key == "Suite_Title") { Views.StartupGuideCoordinator.ShowSuite(this); return; }
        if (key == "Clipboard_Title")
        {
            ClipboardHistoryWindow.ShowFor(this);
            return;
        }
        if (window != null)
        {
            if (anchorKey != null && window is AppearanceSettingsWindow)
            {
                window.Loaded += (_, _) => window.Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (window.IsVisible) FindSearchAnchor(window, anchorKey)?.BringIntoView();
                }), DispatcherPriority.Loaded);
            }
            window.ShowDialog();
        }
        else ThemedMessageBox.Show($"{LanguageService.T("Main_NotPortedPrefix")}{LanguageService.T(key)}{LanguageService.T("Main_NotPortedSuffix")}",
            LanguageService.T("Main_NotPortedTitle"), MessageBoxButton.OK, MessageBoxImage.Information);
    }

    // ΔΙΟΡΘΩΣΗ (ρητό αίτημα χρήστη: "το κουμπί γλώσσα δεν βγάζει ξεχωριστό dropdown") - βλ. σχόλιο
    // στο LanguagePopup στο XAML. Λίστα φτιάχνεται ΚΑΘΕ φορά που ανοίγει (όχι μια φορά στον
    // constructor) ώστε το "Name" της τρέχουσας γλώσσας να ενημερώνεται αν άλλαξε από αλλού
    // (π.χ. από το πλήρες dropdown στις Ρυθμίσεις Εμφάνισης) πριν ξανανοίξει αυτό το popup.
    private void BtnLanguage_Click(object sender, RoutedEventArgs e)
    {
        foreach (var item in ListLanguages.Items)
        {
            if (item is ListBoxItem lbi && lbi.Tag as string == LanguageService.Current)
            {
                ListLanguages.SelectedItem = lbi;
                break;
            }
        }
        LanguagePopup.IsOpen = !LanguagePopup.IsOpen;
    }

    private void ListLanguages_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ListLanguages.SelectedItem is not ListBoxItem { Tag: string code }) return;
        LanguageService.SetLanguage(code);
        LanguagePopup.IsOpen = false;
    }

    // Ζωντανή προεπισκόπηση - ταιριάζει ΚΑΘΕ λέξη του query ως substring στην ετικέτα (μερικό/κοινών
    // λέξεων ταίριασμα, ρητό αίτημα χρήστη), όχι μόνο ταίριασμα με την αρχή της ετικέτας.
    private void TxtSearch_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (ListSearchResults == null || SearchPopup == null || BtnClearSearch == null) return;
        RefreshSearchResults();
    }

    private void RefreshSearchResults()
    {
        var query = TxtSearch.Text.Trim();
        BtnClearSearch.Visibility = query.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        var settings = AppSettingsService.Current;
        var candidates = query.Length == 0 && _commandPaletteActive
            ? CommandPaletteNavigation(NavItems.All, _navigationHistory.RecentRoutes())
            : FindSearchResults(_searchIndex.Where(row =>
                IsSearchRowAvailable(row, ThemeManager.CurrentSkin?.HeroHome == true)), query);
        var results = candidates
            .Select(row => row with { StateText = FormatSearchState(row.SettingKey, settings,
                SearchMonitorState(row.SettingKey, settings), LanguageService.Current) }).ToList();
        ListSearchResults.SelectedIndex = -1;
        ListSearchResults.ItemsSource = results;
        SearchPopup.IsOpen = results.Count > 0 && SearchBox.Visibility == Visibility.Visible;
    }

    // Snapshot existing in-process preference and monitor ownership only. No
    // service starts, registry polling, OS writes or promise of native success.
    internal static bool? SearchPreference(string? key, AppSettings settings) => key switch
    {
        "Appr_DesktopWidget" => settings.DesktopWidgetEnabled,
        "Appr_UpdateNotifications" => settings.UpdateNotificationsEnabled,
        "Appr_SelfUpdateCheckBox" => settings.SelfUpdateCheckEnabled,
        "Appr_LowDiskNotifications" => settings.LowDiskNotificationsEnabled,
        "Appr_LaunchToTray" => settings.LaunchWithWindowsToTray,
        "Appr_AnimatedBg" => settings.AnimatedBackgrounds,
        "Appr_NativeFrame" => settings.NativeWindowFrame,
        "Appr_SidebarEnabled" => settings.SidebarEnabled,
        "Opt_AutoGamingMode" => settings.AutoGamingModeEnabled,
        "Opt_ScheduledMaintenance" => settings.ScheduledMaintenanceEnabled,
        "Opt_NightlyUpdates" => settings.NightlyUpdatesEnabled,
        _ => null
    };

    private static bool? SearchMonitorState(string? key, AppSettings settings) => key switch
    {
        "Appr_DesktopWidget" => DesktopWidgetService.IsRunning,
        "Appr_SelfUpdateCheckBox" => ReleaseCheckService.IsRunning,
        "Opt_AutoGamingMode" => AutoGamingModeService.IsRunning,
        // The timer is shared: a disabled preference is not proof that the
        // other feature's timer stopped, so report ownership only when enabled.
        "Appr_UpdateNotifications" when settings.UpdateNotificationsEnabled => UpdateNotificationService.IsRunning,
        "Appr_LowDiskNotifications" when settings.LowDiskNotificationsEnabled => UpdateNotificationService.IsRunning,
        _ => null
    };

    // Localized status captions for the existing 14-language search. Preference
    // is deliberately separate from monitor lifecycle and from OS-side state.
    private static readonly IReadOnlyDictionary<string, (string Preference, string On, string Off, string Monitor, string Running, string Stopped)> SearchStateLabels =
        new Dictionary<string, (string, string, string, string, string, string)>(StringComparer.OrdinalIgnoreCase)
        {
            ["el"] = ("Ρύθμιση", "Ενεργή", "Ανενεργή", "Μηχανισμός", "Σε λειτουργία", "Σταματημένος"),
            ["en"] = ("Setting", "On", "Off", "Monitor", "Running", "Stopped"),
            ["de"] = ("Einstellung", "Ein", "Aus", "Überwachung", "Aktiv", "Gestoppt"),
            ["fr"] = ("Paramètre", "Activé", "Désactivé", "Surveillance", "En cours", "Arrêtée"),
            ["es"] = ("Ajuste", "Activado", "Desactivado", "Monitor", "En ejecución", "Detenido"),
            ["it"] = ("Impostazione", "Attiva", "Disattiva", "Monitor", "In esecuzione", "Fermo"),
            ["ru"] = ("Настройка", "Вкл.", "Выкл.", "Мониторинг", "Работает", "Остановлен"),
            ["zh"] = ("设置", "开启", "关闭", "监控", "运行中", "已停止"),
            ["ja"] = ("設定", "オン", "オフ", "監視", "動作中", "停止中"),
            ["pt"] = ("Definição", "Ativada", "Desativada", "Monitor", "Em execução", "Parado"),
            ["ko"] = ("설정", "켜짐", "꺼짐", "모니터", "실행 중", "중지됨"),
            ["tr"] = ("Ayar", "Açık", "Kapalı", "İzleyici", "Çalışıyor", "Durduruldu"),
            ["ar"] = ("الإعداد", "مفعّل", "معطّل", "المراقبة", "قيد التشغيل", "متوقفة"),
            ["hi"] = ("सेटिंग", "चालू", "बंद", "निगरानी", "चल रही है", "रुकी हुई है"),
        };

    internal static string FormatSearchState(string? key, AppSettings settings, bool? monitor, string language)
    {
        if (SearchPreference(key, settings) is not bool enabled) return "";
        var text = SearchStateLabels.TryGetValue(language, out var labels) ? labels : SearchStateLabels["en"];
        var result = text.Preference + ": " + (enabled ? text.On : text.Off);
        if (monitor is bool running) result += " · " + text.Monitor + ": " + (running ? text.Running : text.Stopped);
        return result;
    }

    // Search opens destinations only, not exit or immediate mutations.
    internal static bool IsSearchDestination(SearchResultRow row) =>
        row.Leaf.Action.NavigateTag is string route
            ? TabLayout.TryResolveNavigation(route, out _, out _)
            : row.Leaf.Action.DestinationKey is string key && key != "App_Exit" &&
        !key.StartsWith("Lang:", StringComparison.Ordinal);

    // Empty Ctrl+K uses the same canonical navigation destinations as the
    // sidebar, never a separate action registry or a privileged command.
    internal static IReadOnlyList<SearchResultRow> CommandPaletteNavigation(IEnumerable<NavItem> items,
        IEnumerable<string>? recentRoutes = null)
    {
        var nav = items.Where(item => TabLayout.TryResolveNavigation(item.Tag, out _, out _))
            .GroupBy(item => item.Tag).ToDictionary(group => group.Key, group => group.First());
        var results = new List<SearchResultRow>();
        var seen = new HashSet<string>();
        void Add(NavItem item, string route, string label)
        {
            if (!TabLayout.TryResolveNavigation(route, out var tag, out var page) ||
                !seen.Add(tag + "#" + page)) return;
            var row = new SearchResultRow(item.Icon, label, item.Label,
                new MenuLeaf(item.Icon, label, new MenuAction(route, null)));
            if (IsSearchDestination(row)) results.Add(row);
        }
        // Reuse the bounded back/forward history, no second history store.
        foreach (var route in (recentRoutes ?? Array.Empty<string>()).Take(5))
        {
            if (!TabLayout.TryResolveNavigation(route, out var tag, out var page) ||
                !nav.TryGetValue(tag, out var item)) continue;
            var pages = TabLayout.SubPages(tag);
            var label = pages != null && page < pages.Count
                ? item.Label + " › " + LanguageService.T(pages[page].TitleKey) : item.Label;
            Add(item, tag + "#" + page, label);
        }
        foreach (var item in nav.Values) Add(item, item.Tag, item.Label);
        return results.Take(12).ToArray();
    }

    // Use existing catalog translations as aliases; do not build a parallel
    // bilingual index or display foreign labels in the current-language UI.
    internal static string SearchCatalogKeywords(SearchResultRow row)
    {
        var keys = new List<string>();
        if (row.SettingKey is { Length: > 0 } settingKey) keys.Add(settingKey);
        if (TabLayout.TryResolveNavigation(row.Leaf.Action.NavigateTag, out var tag, out var page))
        {
            keys.Add("Tab" + tag);
            var pages = TabLayout.SubPages(tag);
            if (pages != null && page < pages.Count) keys.Add(pages[page].TitleKey);
        }
        foreach (var language in new[] { "el", "en" })
        {
            if (!LanguageService.AllTranslations.TryGetValue(language, out var catalog)) continue;
            foreach (var key in keys.ToArray())
                if (catalog.TryGetValue(key, out var label) && !string.IsNullOrWhiteSpace(label))
                    keys.Add(label);
        }
        return string.Join(" ", keys.Distinct());
    }

    internal static IReadOnlyList<SearchResultRow> FindSearchResults(IEnumerable<SearchResultRow> index, string query)
    {
        query = query.Trim();
        if (query.Length == 0 || query.Length > 128) return Array.Empty<SearchResultRow>();
        var words = query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length > 12) return Array.Empty<SearchResultRow>();
        var candidates = index.Where(IsSearchDestination).ToArray();
        // Culture-aware matching permits unaccented Greek/French input; rank
        // exact card titles ahead of category-only or partial matches.
        var comparer = System.Globalization.CultureInfo.CurrentCulture.CompareInfo;
        const System.Globalization.CompareOptions options =
            System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace;
        bool Contains(string value, string term) => comparer.IndexOf(value, term, options) >= 0;
        string CardTitle(SearchResultRow row) => row.Label.Split('›').Last().Trim();
        int Rank(SearchResultRow row)
        {
            var title = CardTitle(row);
            if (comparer.Compare(title, query, options) == 0) return 0;
            if (comparer.IsPrefix(title, query, options)) return 1;
            if (words.All(w => Contains(title, w))) return 2;
            if (words.All(w => Contains(row.Label, w))) return 3;
            return 4;
        }
        var exact = candidates.Where(r => words.All(w => Contains(r.Label + " " + r.GroupHeader + " " + r.Keywords, w)))
            .OrderBy(Rank).ThenBy(r => r.Label.Length).Take(12).ToList();
        if (exact.Count > 0 || words.Any(w => w.Length < 3)) return exact;
        return candidates.Select(r => (Row: r, Score: FuzzyScore(words, r.Label)))
            .Where(x => x.Score < int.MaxValue).OrderBy(x => x.Score).ThenBy(x => x.Row.Label.Length)
            .Select(x => x.Row).Take(12).ToList();
    }

    // Κάθε λέξη του query πρέπει να ταιριάζει (κατά προσέγγιση) με ΤΟΥΛΑΧΙΣΤΟΝ μία λέξη της ετικέτας -
    // ίδια λογική AND με το ακριβές matching παραπάνω. Το κατώφλι απόστασης κλιμακώνεται με το μήκος
    // της λέξης (1 για κοντές, 2 για μεγαλύτερες) ώστε ένα τυπογραφικό λάθος να περάσει αλλά όχι μια
    // εντελώς άσχετη λέξη. Επιστρέφει int.MaxValue αν δεν ταιριάζει καμία λέξη του query.
    private static int FuzzyScore(string[] queryWords, string label)
    {
        var labelWords = label.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var total = 0;
        foreach (var qw in queryWords)
        {
            var threshold = qw.Length <= 4 ? 1 : 2;
            var best = int.MaxValue;
            foreach (var lw in labelWords)
            {
                var dist = Levenshtein(qw, lw);
                if (dist < best) best = dist;
            }
            if (best > threshold) return int.MaxValue;
            total += best;
        }
        return total;
    }

    private static int Levenshtein(string a, string b)
    {
        a = a.ToLowerInvariant();
        b = b.ToLowerInvariant();
        // 6.9.8: δύο γραμμές αντί για πίνακα O(m*n) (λιγότερη μνήμη/GC στο live search)
        var prev = new int[b.Length + 1];
        var cur = new int[b.Length + 1];
        for (var j = 0; j <= b.Length; j++) prev[j] = j;
        for (var i = 1; i <= a.Length; i++)
        {
            cur[0] = i;
            for (var j = 1; j <= b.Length; j++)
            {
                var cost = a[i - 1] == b[j - 1] ? 0 : 1;
                cur[j] = Math.Min(Math.Min(prev[j] + 1, cur[j - 1] + 1), prev[j - 1] + cost);
            }
            (prev, cur) = (cur, prev);
        }
        return prev[b.Length];
    }

    internal static bool IsSearchRowAvailable(SearchResultRow row, bool heroHome) =>
        !heroHome || row.Leaf.Action.NavigateTag != "Home" ||
        row.SettingKey == null || row.SettingKey is "Home_HealthScore" or "Home_PerfMonitoring";

    private void ActivateSearchResult(SearchResultRow? row)
    {
        if (row == null || !SearchPopup.IsOpen || !IsSearchDestination(row)) return;
        _searchReturnFocus = null;
        _commandPaletteActive = false;
        SearchPopup.IsOpen = false;
        TxtSearch.Text = "";
        if (row.SettingKey is { Length: > 0 } settingsKey &&
            row.Leaf.Action.DestinationKey is string destination &&
            destination.StartsWith("AppearanceSettings:", StringComparison.Ordinal))
        {
            OpenDestination(destination, settingsKey);
            return;
        }
        HandleLeafClick(row.Leaf);
        if (row.SettingKey is not { Length: > 0 } key ||
            !TabLayout.TryResolveNavigation(row.Leaf.Action.NavigateTag, out var tag, out var page) ||
            _currentTabTag != tag || ContentHost.Content is not FrameworkElement host) return;
        var composite = host as CompositeTabView;
        if (composite != null && composite.CurrentPage != page) return;
        // A page can be replaced even when the user leaves and returns to the
        // same tab/page before the dispatcher callback runs.
        long revision = composite?.PageRevision ?? 0;
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (!IsVisible || _currentTabTag != tag || !ReferenceEquals(ContentHost.Content, host) ||
                (composite != null && (composite.CurrentPage != page || composite.PageRevision != revision))) return;
            NavigateToSearchAnchor(host, key);
        }), DispatcherPriority.Loaded);
    }

    // Explicit aliases for merged updater filters and dynamically translated
    // controls. Do not locate by text or invoke an action button.
    internal static string? SearchControlName(string key) => key switch
    {
        "Optimization_Drivers" => "ChipDrivers",
        "Opt_WindowsUpdatesCardTitle" => "ChipWindows",
        "Transfer_Title" => "TxtTransferTitle",
        "Transfer_Check" => "BtnTransferCheck",
        "Transfer_ExportApps" => "BtnAppsExport",
        "Transfer_ExportSelected" => "BtnAppsExportPortable",
        "Migration_ExportProfile" => "BtnExportTargetProfile",
        "Migration_CreatePlan" => "BtnCreateMigrationPlan",
        "Migration_CompareDestination" => "ChkCompareDestination",
        "Migration_VerifyLocalWindows" => "ChkVerifyLocalWindows",
        "TransferAction:Copy" => "BtnTransferCopy",
        "TransferAction:Bundle" => "BtnProfileBundle",
        "TransferAction:Verify" => "BtnVerifyProfile",
        "TransferAction:Stage" => "BtnStageProfile",
        "TransferAction:OfflineKit" => "BtnOfflineRecoveryKit",
        "TransferAction:EditorImport" => "BtnEditorImport",
        "TransferAction:GameSaves" => "BtnRecoverSaves",
        _ => null
    };

    internal static bool NavigateToSearchAnchor(DependencyObject root, string key, bool visibleOnly = true)
    {
        var target = FindSearchAnchor(root, key, visibleOnly);
        if (target == null) return false;
        // Only these two allowlisted radio buttons are view filters. Their
        // Checked handler rebuilds the existing list; it does not scan/install.
        if (key is "Optimization_Drivers" or "Opt_WindowsUpdatesCardTitle" && target is RadioButton filter)
            filter.IsChecked = true;
        if (visibleOnly) target.BringIntoView();
        return true;
    }

    internal static FrameworkElement? FindSearchAnchor(DependencyObject root, string key, bool visibleOnly = true)
    {
        string? namedTarget = SearchControlName(key);
        if (root is PcManagerHomeView && key == "Home_HealthScore") namedTarget = "TxtScore";
        // TrExtension uses a stable LanguageService indexer binding. Search
        // the actual retained visual/logical tree, not localized label text.
        // On unmounted test views use the logical tree; live calls require
        // visibility and stay within the currently selected page.
        var found = new List<FrameworkElement>();
        var seen = new HashSet<DependencyObject>();
        void Visit(DependencyObject node)
        {
            if (!seen.Add(node)) return;
            if (node is FrameworkElement element)
            {
                if (element.Visibility != Visibility.Visible || visibleOnly && !element.IsVisible) return;
                DependencyProperty? property = element switch
                {
                    TextBlock => TextBlock.TextProperty,
                    HeaderedContentControl => HeaderedContentControl.HeaderProperty,
                    ContentControl => ContentControl.ContentProperty,
                    _ => null
                };
                if (namedTarget != null
                    ? element.Name == namedTarget
                    : property != null &&
                      System.Windows.Data.BindingOperations.GetBinding(element, property) is { } binding &&
                      ReferenceEquals(binding.Source, LanguageService.Instance) &&
                      binding.Path?.Path == "[" + key + "]")
                    found.Add(element);
            }
            if (node is Visual || node is System.Windows.Media.Media3D.Visual3D)
                for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++) Visit(VisualTreeHelper.GetChild(node, i));
            if (node is FrameworkElement || node is FrameworkContentElement)
                foreach (var child in LogicalTreeHelper.GetChildren(node).OfType<DependencyObject>()) Visit(child);
        }
        Visit(root);
        return found.Count == 1 ? found[0] : null;
    }

    private void Search_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (!SearchPopup.IsOpen && !_commandPaletteActive) return;
        if (e.Key == Key.Escape)
        {
            _commandPaletteActive = false;
            SearchPopup.IsOpen = false;
            var previous = _searchReturnFocus;
            _searchReturnFocus = null;
            if (previous == null || !previous.TryGetTarget(out var focus) ||
                focus is not UIElement { IsVisible: true, IsEnabled: true, Focusable: true } ||
                Keyboard.Focus(focus) != focus)
                TxtSearch.Focus();
            e.Handled = true;
        }
        else if (e.Key == Key.Down && ReferenceEquals(sender, TxtSearch) && SearchPopup.IsOpen)
        {
            if (ListSearchResults.Items.Count > 0)
            {
                ListSearchResults.SelectedIndex = 0;
                ListSearchResults.Focus();
                if (ListSearchResults.ItemContainerGenerator.ContainerFromIndex(0) is ListBoxItem item) item.Focus();
                e.Handled = true;
            }
        }
        else if (e.Key == Key.Enter && SearchPopup.IsOpen)
        {
            var row = ListSearchResults.SelectedItem as SearchResultRow ??
                ListSearchResults.Items.OfType<SearchResultRow>().FirstOrDefault();
            e.Handled = true;
            ActivateSearchResult(row);
        }
    }

    private void ListSearchResults_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source &&
            ItemsControl.ContainerFromElement(ListSearchResults, source) is ListBoxItem { DataContext: SearchResultRow row })
        {
            e.Handled = true;
            ActivateSearchResult(row);
        }
    }

    // ΔΙΟΡΘΩΣΗ (GEARWIN.MD: εκσυγχρονισμός searchbar) - κουμπί καθαρισμού (X), ορατό μόνο με κείμενο.
    private void BtnClearSearch_Click(object sender, RoutedEventArgs e)
    {
        TxtSearch.Text = "";
        TxtSearch.Focus();
    }

    private void BtnThemeToggle_Click(object sender, RoutedEventArgs e)
    {
        ThemeManager.ToggleLightDark();
        RefreshThemeToggleLabel();
    }

    // ΔΙΟΡΘΩΣΗ (βρέθηκε κατά τον έλεγχο για "elements μένουν στην προηγούμενη γλώσσα") - το κείμενο
    // αυτού του κουμπιού ήταν ΚΥΡΙΟΛΕΚΤΙΚΑ hardcoded αγγλικά ("Light Mode"/"Dark Mode"), ποτέ δεν
    // περνούσε καν από το LanguageService - όχι μόνο δεν ανανεωνόταν σε αλλαγή γλώσσας, ήταν πάντα
    // στα αγγλικά ανεξαρτήτως γλώσσας. Επαναχρησιμοποιεί τα ήδη υπάρχοντα Onb_SwitchToLight/
    // Onb_SwitchToDark κλειδιά (ίδιο νόημα, ίδιο ☀/☽ σύμβολο - του onboarding) αντί να προστεθούν
    // δύο νέα σχεδόν πανομοιότυπα κλειδιά σε 14 γλώσσες. Καλείται από τον constructor, από το
    // BtnThemeToggle_Click, ΚΑΙ από το ApplyLanguage() ώστε να μένει σωστό σε κάθε σενάριο.
    private void RefreshThemeToggleLabel() =>
        TxtThemeToggle.Text = ThemeManager.IsDarkMode ? LanguageService.T("Onb_SwitchToLight") : LanguageService.T("Onb_SwitchToDark");

    private bool _syncThemePicker;
    private void SyncThemePicker()
    {
        _syncThemePicker = true;
        try
        {
            ListThemes.ItemsSource = ThemeCatalog.All;
            ListThemes.SelectedItem = SkinCatalog.IsSkin(ThemeManager.CurrentPair.DisplayName) ? null : ThemeManager.CurrentPair;
        }
        finally { _syncThemePicker = false; }
    }

    private void BtnThemePicker_Click(object sender, RoutedEventArgs e)
    {
        if (!ThemePopup.IsOpen) SyncThemePicker();
        ThemePopup.IsOpen = !ThemePopup.IsOpen;
    }

    private void ListThemes_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncThemePicker || ListThemes.SelectedItem is not ThemePair pair) return;
        ThemeManager.SelectTheme(pair);
        ThemePopup.IsOpen = false;
    }
}

// Μία γραμμή αποτελέσματος αναζήτησης - "τυλίγει" ένα MenuLeaf (ίδιο μοντέλο με το κλασικό/πλευρικό
// μενού) μαζί με την ομάδα του, για εμφάνιση στο popup προεπισκόπησης.
public record SearchResultRow(string Icon, string Label, string GroupHeader, MenuLeaf Leaf)
{
    public string? SettingKey { get; init; }
    public string StateText { get; init; } = "";
    public string Keywords { get; init; } = "";
    public GlyphKind IconKind => NavItems.All.FirstOrDefault(n => n.Tag == Leaf.Action.NavigateTag?.Split('#')[0])?.IconKind
        ?? GlyphKind.Document;
}
