using System;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using OptimizerWpf.Services;

namespace OptimizerWpf
{
    // Applies a ThemeColors palette directly onto the app's resource brushes (MainBgBrush,
    // CardBgBrush, etc. - the same keys every XAML file already binds to via DynamicResource).
    public static class ThemeManager
    {
        public static bool IsDarkMode { get; private set; } = true;
        private static bool _preview;
        public static ThemePair CurrentPair { get; private set; } = ThemeCatalog.Windows11Fluent;
        public static ThemeColors CurrentTheme => CurrentPair.Get(IsDarkMode);
        public static bool AnimatedBackgrounds { get; private set; } = true;

        // Πυροδοτείται όποτε αλλάζει το θέμα, το Light/Dark, Ή η ρύθμιση κινούμενων φόντων -
        // το ThemedBackgroundControl κάθε παραθύρου (κύριου + δευτερευόντων) εγγράφεται εδώ μέσω
        // AttachBackground αντί να χρειάζεται κάθε παράθυρο τη δική του σκόρπια συνδρομή.
        public static event Action? Changed;
        private static readonly ConditionalWeakTable<Window, object> AttachedWindows = new();
        private static readonly ConditionalWeakTable<Views.ThemedBackgroundControl, object> AttachedBackgrounds = new();

        // Επανα-εφαρμόζει το τρέχον φόντο σε όλα τα εγγεγραμμένα ThemedBackgroundControl - καλείται
        // όταν αλλάζει κάτι που ΔΕΝ επηρεάζει το ίδιο το ThemeManager (π.χ. AnimationStyleOverride,
        // μια ρύθμιση του AppSettingsService), οπότε δεν υπάρχει άλλος λόγος να πυροδοτηθεί το Changed.
        public static void RefreshBackgrounds() => Changed?.Invoke();

        public static void SetAnimatedBackgrounds(bool value)
        {
            AnimatedBackgrounds = value;
            AppSettingsService.Current.AnimatedBackgrounds = value;
            AppSettingsService.Save();
            Changed?.Invoke();
        }

        // Βολικό σημείο σύνδεσης για ΚΑΘΕ ThemedBackgroundControl (κύριο + δευτερεύοντα παράθυρα) -
        // εφαρμόζει αμέσως το τρέχον θέμα/κατάσταση ΚΑΙ εγγράφεται για μελλοντικές αλλαγές, με αυτόματη
        // διαγραφή εγγραφής στο Unloaded του παραθύρου (αποφεύγει διαρροή μνήμης από στατικό event).
        // ΔΙΟΡΘΩΣΗ (χρήστης ζήτησε: "βγάλε από τα δευτερεύοντα παράθυρα το κινούμενο φόντο") - η
        // εφαρμογή τετράγωνων γωνιών (Windows Classic skin) χρειάζεται ΚΑΘΕ παράθυρο, ανεξάρτητα από
        // το αν έχει ΚΑΙ ThemedBackgroundControl - διαχωρίστηκε σε δικό του σημείο σύνδεσης ώστε τα
        // δευτερεύοντα παράθυρα (που έχασαν το animated background τους) να το καλούν απευθείας.
        private static void OnWindowThread(System.Windows.Threading.DispatcherObject target, Action action)
        {
            if (target.Dispatcher.HasShutdownStarted || target.Dispatcher.HasShutdownFinished) return;
            if (target.Dispatcher.CheckAccess()) action();
            else target.Dispatcher.BeginInvoke(action);
        }

        public static void AttachWindow(Window window)
        {
            window.Dispatcher.VerifyAccess();
            if (AttachedWindows.TryGetValue(window, out _)) return;
            AttachedWindows.Add(window, new object());
            bool closed = false;
            void ApplyCorners()
            {
                if (closed) return;
                Services.WindowCornerService.SetSquareCorners(window, IsWindowsClassicSkin);
                Services.WindowCornerService.SetDarkTitleBar(window, IsDarkMode);
            }
            window.SourceInitialized += (_, _) => ApplyCorners();
            if (new System.Windows.Interop.WindowInteropHelper(window).Handle != IntPtr.Zero) ApplyCorners();
            // Οι συνδρομητές είναι στατικοί: αν η αλλαγή θέματος/γλώσσας γίνει από ΑΛΛΟ thread (ή το παράθυρο ανήκει σε thread που έληξε),
            // η εφαρμογή γίνεται στο thread του παραθύρου αντί να πετάξει "different thread owns it".
            void OnChanged() => OnWindowThread(window, ApplyCorners);
            Changed += OnChanged;
            window.Closed += (_, _) => { closed = true; Changed -= OnChanged; };

            // ΝΕΟ - υποστήριξη RTL layout για τα Αραβικά (μόνο μετάφραση κειμένου δεν αρκεί για μια
            // αυθεντική εμπειρία - η ίδια η διάταξη πρέπει να "γυρίσει": σειρά κουμπιών, στοίχιση,
            // κατεύθυνση κύλισης). Το WPF's FlowDirection είναι κληρονομήσιμο σε όλο το visual tree,
            // οπότε αρκεί να οριστεί στη ρίζα (το ίδιο το Window) - ΟΛΑ τα παιδιά (StackPanel,
            // TextBlock, Button, κ.λπ.) το κληρονομούν αυτόματα χωρίς καμία αλλαγή σε XAML. Εφαρμόζεται
            // αμέσως ΚΑΙ ξανά σε κάθε αλλαγή γλώσσας (π.χ. αν ο χρήστης αλλάξει γλώσσα ενώ είναι ήδη
            // ανοιχτό ένα δευτερεύον παράθυρο).
            void ApplyFlowDirection() { if (!closed) window.FlowDirection = LanguageService.Current == "ar" ? FlowDirection.RightToLeft : FlowDirection.LeftToRight; }
            ApplyFlowDirection();
            void OnLanguageChanged() => OnWindowThread(window, ApplyFlowDirection);
            LanguageService.Changed += OnLanguageChanged;
            window.Closed += (_, _) => LanguageService.Changed -= OnLanguageChanged;
        }

        public static void AttachBackground(Views.ThemedBackgroundControl control)
        {
            control.Dispatcher.VerifyAccess();
            if (AttachedBackgrounds.TryGetValue(control, out _)) return;
            AttachedBackgrounds.Add(control, new object());

            Window? owner = null;
            bool attached = false;
            void UpdateAnimation()
            {
                if (attached && AnimatedBackgrounds && VisualMotion.IsAllowed && control.IsLoaded && control.IsVisible &&
                    owner is { IsActive: true, WindowState: not WindowState.Minimized })
                    control.Resume();
                else control.Pause();
            }
            void OnActivity(object? sender, EventArgs e) => UpdateAnimation();
            void OnVisibility(object sender, DependencyPropertyChangedEventArgs e) => UpdateAnimation();

            void Apply()
            {
                if (!attached || !control.IsLoaded) return;
                bool flat = CurrentSkin?.FlatBackground == true;
                control.Visibility = flat ? Visibility.Collapsed : Visibility.Visible;
                if (flat) { control.Pause(); return; }
                var overrideStyle = AppSettingsService.Current.AnimationStyleOverride;
                var style = overrideStyle == "Theme" ? ThemeBackgroundStyles.For(CurrentPair.DisplayName) : overrideStyle;
                control.ApplyTheme(style, IsDarkMode, AnimatedBackgrounds && VisualMotion.IsAllowed);
                UpdateAnimation();
            }
            void OnThemeChanged() => OnWindowThread(control, Apply);
            void OnSystemMotionChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
            {
                if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == nameof(SystemParameters.ClientAreaAnimation) ||
                    e.PropertyName == nameof(SystemParameters.HighContrast)) OnThemeChanged();
            }
            void Bind()
            {
                if (attached) return;
                attached = true;
                owner = Window.GetWindow(control);
                if (owner != null)
                {
                    AttachWindow(owner);
                    owner.Activated += OnActivity;
                    owner.Deactivated += OnActivity;
                    owner.StateChanged += OnActivity;
                    owner.IsVisibleChanged += OnVisibility;
                }
                control.IsVisibleChanged += OnVisibility;
                Changed += OnThemeChanged;
                PerformanceProfileService.Changed += OnThemeChanged;
                SystemParameters.StaticPropertyChanged += OnSystemMotionChanged;
                Apply();
            }
            void Unbind()
            {
                if (!attached) return;
                attached = false;
                Changed -= OnThemeChanged;
                PerformanceProfileService.Changed -= OnThemeChanged;
                SystemParameters.StaticPropertyChanged -= OnSystemMotionChanged;
                control.IsVisibleChanged -= OnVisibility;
                if (owner != null)
                {
                    owner.Activated -= OnActivity;
                    owner.Deactivated -= OnActivity;
                    owner.StateChanged -= OnActivity;
                    owner.IsVisibleChanged -= OnVisibility;
                    owner = null;
                }
                control.Pause();
            }
            control.Loaded += (_, _) => Bind();
            control.Unloaded += (_, _) => Unbind();
            if (control.IsLoaded) Bind();
        }

        // ΔΙΟΡΘΩΣΗ (ρητό αίτημα χρήστη: "ολοκλήρωσε τη μεταφορά") - το θέμα επανερχόταν πάντα σε
        // Windows 11 Fluent/Dark σε κάθε εκκίνηση, καμία επιμονή δεν υπήρχε πριν. Καλείται από
        // App.xaml.cs στο startup, ΠΡΙΝ την πρώτη Apply().
        // ΝΕΟ (6.1.0) - κοινή εμφάνιση με το MotionDesk Studio (βλ. SharedAppearanceService).
        public static void PublishSharedAppearance()
        {
            if (_preview) return;
            SharedAppearanceService.Write(new SharedAppearance(SharedAppearanceService.AppName,
                CurrentPair.DisplayName, IsDarkMode, DateTime.UtcNow));
        }

        public static void LoadPersisted()
        {
            var settings = AppSettingsService.Current;
            // Αν είναι ενεργή η κοινή εμφάνιση και την έγραψε πιο πρόσφατα η άλλη εφαρμογή, την ακολουθούμε
            // (μόνο αν το θέμα υπάρχει στον κατάλογο του GearWin - διαφορετικά αγνοείται).
            if (settings.ShareAppearanceWithMotionDesk)
            {
                var shared = SharedAppearanceService.Read();
                if (SharedAppearanceService.ShouldFollow(shared, settings.ThemeName, settings.IsDarkMode)
                    && ThemeCatalog.AllIncludingSkins.Any(p => p.DisplayName == shared!.ThemeName))
                {
                    settings.ThemeName = shared!.ThemeName;
                    settings.IsDarkMode = shared.IsDarkMode;
                }
            }
            // ΔΙΟΡΘΩΣΗ - ThemeCatalog.All δεν περιλαμβάνει πια τα skins (Microsoft PC Manager/Windows
            // Classic, βλ. σχόλιο εκεί) - AllIncludingSkins εδώ ώστε ένα αποθηκευμένο skin ως
            // προεπιλογή εκκίνησης να συνεχίζει να αναγνωρίζεται σωστά.
            var pair = ThemeCatalog.AllIncludingSkins.FirstOrDefault(p => p.DisplayName == settings.ThemeName) ?? ThemeCatalog.Windows11Fluent;
            CurrentPair = pair;
            _preview = false;
            IsDarkMode = settings.IsDarkMode;
            AnimatedBackgrounds = settings.AnimatedBackgrounds;
            Apply();
        }

        // Selects a theme (keeps the current Light/Dark state, applying that variant of the newly
        // picked theme) - what the theme picker calls.
        public static void SelectTheme(ThemePair pair)
        {
            _preview = false;
            CurrentPair = pair;
            Apply();
            Persist();
        }

        // Ρητό αίτημα χρήστη (screenshot Ρυθμίσεων Εμφάνισης): "Ορισμός ως προεπιλεγμένο θέμα
        // εκκίνησης" - χωρίς αυτό το checkbox, η επιλογή θέματος εφαρμόζεται ζωντανά ΓΙΑ ΤΗΝ ΤΡΕΧΟΥΣΑ
        // συνεδρία μόνο, ΧΩΡΙΣ να γράφεται στις persisted ρυθμίσεις - στην επόμενη εκκίνηση θα
        // επανέλθει ό,τι ήταν πραγματικά αποθηκευμένο πριν.
        public static void PreviewTheme(ThemePair pair)
        {
            _preview = true;
            CurrentPair = pair;
            Apply();
            Changed?.Invoke();
        }

        // Every theme has both variants now (see ThemeCatalog) - toggling always re-applies the
        // SAME theme's other palette, matching Optimizer.ps1's Get-ThemeColors (branches on
        // isDarkMode first, theme name second - the theme selection itself never changes on toggle).
        public static void ToggleLightDark()
        {
            IsDarkMode = !IsDarkMode;
            Apply();
            Persist();
        }

        private static void Persist()
        {
            if (StoreThemeSelection(AppSettingsService.Current, CurrentPair, IsDarkMode, _preview))
            {
                if (AppSettingsService.Current.ShareAppearanceWithMotionDesk) PublishSharedAppearance();
                AppSettingsService.Save();
            }
            Changed?.Invoke();
        }

        internal static bool StoreThemeSelection(AppSettings settings, ThemePair pair, bool dark, bool preview)
        {
            if (preview) return false;
            settings.ThemeName = pair.DisplayName;
            settings.IsDarkMode = dark;
            if (!SkinCatalog.IsSkin(pair.DisplayName))
                settings.LastNonPcManagerTheme = pair.DisplayName;
            return true;
        }

        // Ρητό αίτημα χρήστη: "Windows Classic skin - τετράγωνα παράθυρα, όλα τα χαρακτηριστικά όπως τα
        // αυθεντικά Windows Classic". True όταν είναι επιλεγμένο το θέμα "Windows Classic" - το MainWindow
        // το χρησιμοποιεί για να κρύψει sidebar/hamburger/tab-strip και να αναγκάσει το κλασικό μενού
        // πάντα ορατό (ίδιο μοτίβο με το ήδη υπάρχον "Microsoft PC Manager" skin παραπάνω).
        public static bool IsWindowsClassicSkin => CurrentPair.DisplayName == "Windows Classic";

        // 6.1.0 - το ενεργό skin (null = κανονικό θέμα) - βλ. SkinCatalog.
        public static SkinInfo? CurrentSkin => SkinCatalog.For(CurrentPair.DisplayName);

        // Surface-specific keys avoid changing global text over custom backgrounds.
        internal static void ApplySurfaceTextResources(ResourceDictionary res, ThemeColors theme)
        {
            void Set(string key, Color preferred, Color background)
            {
                var brush = new SolidColorBrush(OpsisThemeBridge.ReadableText(preferred, background));
                brush.Freeze();
                res[key] = brush;
            }
            Set("CardTitleTextBrush", theme.Text, theme.CardBg);
            Set("ButtonSurfaceTextBrush", theme.Text, theme.BtnDefault);
            Set("HoverSurfaceTextBrush", theme.Text, theme.BtnHover);
            Set("SelectedSurfaceTextBrush", theme.Text, theme.TabSelect);
            Set("AccentSurfaceTextBrush", Colors.White, theme.Accent);
            Set("WarningCardTextBrush", Color.FromRgb(217, 119, 6), theme.CardBg);
            Set("DangerCardTextBrush", Color.FromRgb(229, 57, 53), theme.CardBg);
            Set("DangerButtonTextBrush", Color.FromRgb(229, 57, 53), theme.BtnDefault);
        }

        internal static void ApplySkinPresentationResources(ResourceDictionary res, ThemeColors theme, SkinInfo? skin)
        {
            var profile = SkinCatalog.Presentation(skin?.ThemeName);
            res["GearWinCardPadding"] = new Thickness(profile.CardPadding);
            res["GearWinButtonPadding"] = new Thickness(profile.ButtonX, profile.ButtonY, profile.ButtonX, profile.ButtonY);
            res["GearWinTabPadding"] = new Thickness(profile.TabX, profile.TabY, profile.TabX, profile.TabY);
            res["GearWinChipPadding"] = new Thickness(profile.ChipX, profile.ChipY, profile.ChipX, profile.ChipY);
            res["GearWinMenuPadding"] = new Thickness(profile.MenuX, profile.MenuY, profile.MenuX, profile.MenuY);
            res["GearWinMenuItemMargin"] = new Thickness(4, profile.MenuY, 4, profile.MenuY);
            res["GearWinQuickGlyphSize"] = profile.GlyphSize;
            // Keep the existing accent for plain themes. For skins, use the
            // existing readable surface text algorithm on card backgrounds.
            var color = skin == null ? theme.Accent : OpsisThemeBridge.ReadableText(
                profile.NeutralGlyphs ? theme.Text : theme.Accent, theme.CardBg);
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            res["GearWinHeaderGlyphBrush"] = brush;
        }

        private static void Apply()
        {
            var theme = CurrentTheme;
            var res = Application.Current.Resources;
            res["TabBgBrush"] = new SolidColorBrush(theme.TabBg);
            res["TabSelectBrush"] = new SolidColorBrush(theme.TabSelect);
            // MainWindow's small status text is drawn over CardBgBrush.
            res["StatusTextBrush"] = new SolidColorBrush(OpsisThemeBridge.ReadableStatusText(theme));
            res["BtnDefaultBrush"] = new SolidColorBrush(theme.BtnDefault);
            res["BtnHoverBrush"] = new SolidColorBrush(theme.BtnHover);
            ApplySurfaceTextResources(res, theme);

            // "Τετράγωνα" - μηδενική ακτίνα γωνίας παντού (κάρτες/κουμπιά/καρτέλες) ΜΟΝΟ σε αυτό το
            // skin· ορατό, συμπαγές περίγραμμα στα κουμπιά αντί για το σκόπιμα αόρατο (0px) που έχουν
            // όλα τα άλλα, μοντέρνα θέματα - απλοποιημένη προσέγγιση του κλασικού ανάγλυφου (3D bevel)
            // στυλ των Windows, ΧΩΡΙΣ πλήρη αναδημιουργία ξεχωριστού ControlTemplate ανά στοιχείο.
            var skin = CurrentSkin;
            res["AppCornerRadius"] = new CornerRadius(skin?.CornerRadius ?? 8);
            res["AppButtonBorderThickness"] = new Thickness(skin?.ButtonBorder ?? 0);
            OpsisThemeBridge.Apply(res, theme, skin);
            ApplySkinPresentationResources(res, theme, skin);
            res["AppButtonBorderBrush"] = res["OpsisBorderBrush"];
        }
    }
}
