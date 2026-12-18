using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using OptimizerWpf.Services;

namespace GearWin.ModHost;

internal sealed class ModCenterWindow : Window
{
    private readonly bool _el = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "el";
    private readonly ComboBox _actions = new();
    private readonly ComboBox _appearance = new() { MinWidth = 160 };
    private readonly StackPanel _fields = new();
    private readonly OptimizerWpf.Views.HeaderGlyphIcon _operationGlyph = new()
    {
        Width = 24, Height = 24, Margin = new Thickness(0, 0, 10, 0),
        RenderTransformOrigin = new Point(0.5, 0.5)
    };
    private readonly List<TextBox> _inputs = new();
    private readonly Button _run = new();
    private readonly Button _cancel = new();
    private readonly ProgressBar _progress = new() { Height = 14, Minimum = 0, Maximum = 100 };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly ListBox _history = new() { MinHeight = 100, MaxHeight = 200 };
    private readonly ModDownloadQueue _queue = new();
    private readonly ListBox _queueList = new() { MinHeight = 60, MaxHeight = 150 };
    private readonly TextBlock _queueSummary = new() { TextWrapping = TextWrapping.Wrap };
    private readonly Button _enqueue = new();
    private readonly Button _runQueue = new();
    private readonly Button _clearQueue = new();
    private readonly Button _saveCheckpoint = new();
    private readonly Button _loadCheckpoint = new();
    private CancellationTokenSource? _work;
    private static readonly string[] Commands = ["verify", "download", "install", "disable", "restore", "switch", "recover", "stage"];
    private string T(string en, string el) => _el ? el : en;

    internal static int Run()
    {
        int exit = 4;
        var thread = new Thread(() =>
        {
            try
            {
                if (!ModInstallTransaction.IsNonAdminWindowsUser())
                {
                    MessageBox.Show("Open ModHost from a normal non-administrator Windows session.",
                        "GearWin ModHost", MessageBoxButton.OK, MessageBoxImage.Warning);
                    exit = 3;
                    return;
                }
                var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
                app.Run(new ModCenterWindow());
                exit = 0;
            }
            catch { exit = 4; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        return exit;
    }

    private ModCenterWindow()
    {
        Title = "GearWin — Mod Center";
        Width = 900; Height = 820; MinWidth = 540; MinHeight = 480;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = SystemColors.WindowBrush;
        Foreground = SystemColors.WindowTextBrush;
        FontSize = 14;
        Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/GearWin;component/Themes/OpsisUI6Midnight.xaml", UriKind.Absolute)
        });
        var root = new StackPanel { Margin = new Thickness(24) };
        Content = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var header = new DockPanel { LastChildFill = true };
        _operationGlyph.SetResourceReference(Control.ForegroundProperty, "OpsisAccentBrush");
        DockPanel.SetDock(_operationGlyph, Dock.Left);
        header.Children.Add(_operationGlyph);
        header.Children.Add(new TextBlock { Text = T("Mod Download & Lifecycle Center", "Κέντρο λήψεων και διαχείρισης mods"),
            FontSize = 24, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        root.Children.Add(header);
        root.Children.Add(new TextBlock { Text = T("Experimental · standard-user session · isolated mods only",
            "Πειραματικό · κανονικός χρήστης · μόνο απομονωμένα mods"),
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 5, 0, 16) });
        var appearanceRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
        appearanceRow.Children.Add(new TextBlock { Text = T("Appearance", "Εμφάνιση"),
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) });
        _appearance.ItemsSource = new[] { T("System", "Σύστημα"), T("Light", "Φωτεινό"), T("Dark", "Σκούρο") };
        System.Windows.Automation.AutomationProperties.SetName(_appearance, T("Appearance", "Εμφάνιση"));
        _appearance.SelectionChanged += (_, _) => ApplyAppearance();
        appearanceRow.Children.Add(_appearance);
        root.Children.Add(appearanceRow);
        _appearance.SelectedIndex = 0;
        _actions.ItemsSource = new[] { T("Verify receipt", "Επαλήθευση καταχώρισης"), T("Download ZIP", "Λήψη ZIP"),
            T("Install isolated ZIP", "Απομονωμένη εγκατάσταση ZIP"), T("Disable mod", "Απενεργοποίηση mod"),
            T("Restore mod", "Επαναφορά mod"), T("Switch registered version", "Εναλλαγή καταγεγραμμένης έκδοσης"), T("Recover interrupted switch", "Ανάκτηση διακοπείσας αλλαγής"), T("Stage update (disabled)", "Προετοιμασία ενημέρωσης (ανενεργή)") };
        _actions.MinHeight = 34;
        _actions.SelectionChanged += (_, _) => RenderFields();
        root.Children.Add(_actions);
        var formCard = new Border { Child = _fields, Margin = new Thickness(0, 12, 0, 0) };
        formCard.SetResourceReference(StyleProperty, "OpsisCardStyle");
        root.Children.Add(formCard);
        var buttons = new WrapPanel { Margin = new Thickness(0, 12, 0, 10) };
        _run.Content = T("Run selected operation", "Εκτέλεση επιλεγμένης ενέργειας");
        _cancel.Content = T("Cancel", "Ακύρωση");
        foreach (var button in new[] { _run, _cancel })
        {
            button.Padding = new Thickness(16, 8, 16, 8);
            button.Margin = new Thickness(0, 0, 8, 4);
            buttons.Children.Add(button);
        }
        _run.Click += async (_, _) => await RunSelected();
        _cancel.Click += (_, _) => _work?.Cancel();
        _cancel.IsEnabled = false;
        root.Children.Add(buttons);
        root.Children.Add(_progress);
        _status.Margin = new Thickness(0, 8, 0, 16);
        root.Children.Add(_status);
        root.Children.Add(new TextBlock { Text = T("Session history", "Ιστορικό συνεδρίας"), FontWeight = FontWeights.SemiBold });
        root.Children.Add(_history);
        root.Children.Add(new TextBlock { Text = T("Pending downloads", "Εκκρεμείς λήψεις"),
            FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 16, 0, 6) });
        root.Children.Add(_queueSummary);
        var queueCard = new Border { Child = _queueList, Margin = new Thickness(0, 6, 0, 0) };
        queueCard.SetResourceReference(StyleProperty, "OpsisCardStyle");
        root.Children.Add(queueCard);
        var queueButtons = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        _enqueue.Content = T("Add current download", "Προσθήκη τρέχουσας λήψης");
        _runQueue.Content = T("Run download queue", "Εκτέλεση ουράς λήψεων");
        _clearQueue.Content = T("Clear pending", "Εκκαθάριση εκκρεμών");
        foreach (var b in new[] { _enqueue, _runQueue, _clearQueue })
        {
            b.Padding = new Thickness(12, 6, 12, 6);
            b.Margin = new Thickness(0, 0, 8, 4);
            queueButtons.Children.Add(b);
        }
        _enqueue.Click += (_, _) => EnqueueDownload();
        _runQueue.Click += async (_, _) => await RunQueue();
        _clearQueue.Click += (_, _) => { if (_work == null) { _queue.Clear(); RefreshQueue(); } };
        root.Children.Add(queueButtons);
        var checkpointButtons = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        _saveCheckpoint.Content = T("Save checkpoint", "Αποθήκευση κατάστασης");
        _loadCheckpoint.Content = T("Load checkpoint", "Φόρτωση κατάστασης");
        foreach (var b in new[] { _saveCheckpoint, _loadCheckpoint })
        {
            b.Padding = new Thickness(12, 6, 12, 6);
            b.Margin = new Thickness(0, 0, 8, 4);
            checkpointButtons.Children.Add(b);
        }
        _saveCheckpoint.Click += (_, _) => SaveCheckpoint();
        _loadCheckpoint.Click += (_, _) => LoadCheckpoint();
        root.Children.Add(checkpointButtons);
        root.Children.Add(new TextBlock { Text = T("Checkpoints contain pending package details and local paths. Never import an untrusted file. Loading does not start downloads.",
            "Τα αρχεία κατάστασης περιέχουν στοιχεία πακέτων και τοπικές διαδρομές. Μην εισάγετε άγνωστα αρχεία. Η φόρτωση δεν ξεκινά λήψεις."),
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 5, 0, 0) });
        RefreshQueue();
        Closing += (_, e) =>
        {
            if (_work == null) return;
            _work.Cancel();
            e.Cancel = true;
            _status.Text = T("Cancellation requested. Close after the operation finishes.",
                "Ζητήθηκε ακύρωση. Κλείστε μετά την ολοκλήρωση της ενέργειας.");
        };
        _actions.SelectedIndex = 0;
    }

    // Independent companion palette, no dependency repin. System high contrast
    // always takes precedence over the optional local palette.
    private void ApplyAppearance()
    {
        bool system = _appearance.SelectedIndex <= 0 || SystemParameters.HighContrast;
        var dark = _appearance.SelectedIndex == 2;
        Brush surface = system ? SystemColors.WindowBrush :
            new SolidColorBrush(dark ? Color.FromRgb(19, 26, 39) : Color.FromRgb(247, 249, 252));
        Brush field = system ? SystemColors.WindowBrush :
            new SolidColorBrush(dark ? Color.FromRgb(35, 45, 62) : Colors.White);
        Brush text = system ? SystemColors.WindowTextBrush :
            new SolidColorBrush(dark ? Color.FromRgb(239, 244, 251) : Color.FromRgb(20, 32, 49));
        Brush edge = system ? SystemColors.ActiveBorderBrush :
            new SolidColorBrush(dark ? Color.FromRgb(115, 135, 160) : Color.FromRgb(103, 120, 142));
        var accent = system ? SystemColors.HighlightBrush :
            new SolidColorBrush(dark ? Color.FromRgb(112, 184, 255) : Color.FromRgb(22, 96, 188));
        Resources["OpsisBackgroundBrush"] = surface;
        Resources["OpsisSurfaceBrush"] = field;
        Resources["OpsisTextBrush"] = text;
        Resources["OpsisBorderBrush"] = edge;
        Resources["OpsisAccentBrush"] = accent;
        Resources["OpsisTextMutedBrush"] = text;
        Background = surface;
        Foreground = text;
        foreach (var type in new[] { typeof(TextBox), typeof(ListBox), typeof(Button), typeof(ComboBox) })
        {
            if (system) { Resources.Remove(type); continue; }
            var style = new Style(type);
            style.Setters.Add(new Setter(Control.BackgroundProperty, field));
            style.Setters.Add(new Setter(Control.ForegroundProperty, text));
            style.Setters.Add(new Setter(Control.BorderBrushProperty, edge));
            Resources[type] = style;
        }
        // Keep native popup/selection resources and focus behavior.
        _progress.Foreground = system ? SystemColors.HighlightBrush :
            new SolidColorBrush(dark ? Color.FromRgb(112, 184, 255) : Color.FromRgb(22, 96, 188));
    }

    private void RenderFields()
    {
        _fields.Children.Clear();
        _inputs.Clear();
        if (_actions.SelectedIndex < 0) return;
        string action = Commands[_actions.SelectedIndex];
        _operationGlyph.Kind = action switch
        {
            "download" => OptimizerWpf.Views.GlyphKind.Download,
            "install" or "stage" => OptimizerWpf.Views.GlyphKind.Package,
            "disable" => OptimizerWpf.Views.GlyphKind.Lock,
            "restore" => OptimizerWpf.Views.GlyphKind.Restore,
            "switch" => OptimizerWpf.Views.GlyphKind.Refresh,
            "recover" => OptimizerWpf.Views.GlyphKind.Restore,
            _ => OptimizerWpf.Views.GlyphKind.Shield
        };
        AnimateOperationGlyph();
        RefreshQueue();
        (string En, string El, string Kind)[] labels = action == "download"
            ? [("Approved HTTPS host", "Εγκεκριμένος HTTPS host", ""), ("HTTPS package URL", "HTTPS URL πακέτου", ""),
               ("Expected SHA-256", "Αναμενόμενο SHA-256", ""), ("Expected bytes", "Αναμενόμενα bytes", ""),
               ("Existing cache directory", "Υπάρχων φάκελος cache", "folder"), ("Game directory", "Φάκελος παιχνιδιού", "folder"),
               ("Package ID", "ID πακέτου", ""), ("Version", "Έκδοση", "")]
            : [("Provider (Steam/Epic/EA/GOG/Ubisoft/Xbox)", "Πάροχος (Steam/Epic/EA/GOG/Ubisoft/Xbox)", ""),
               ("Game ID", "ID παιχνιδιού", ""), ("Game directory", "Φάκελος παιχνιδιού", "folder"),
               ("Existing active mod directory", "Υπάρχων ενεργός φάκελος mods", "folder"),
               ("Existing disabled mod directory", "Υπάρχων ανενεργός φάκελος mods", "folder"),
               ("Separate existing registry directory", "Ξεχωριστός υπάρχων φάκελος μητρώου", "folder"),
               action is "install" or "stage" ? ("Package name", "Όνομα πακέτου", "") : action is "switch" or "recover" ? ("Original version receipt ID (32 hex)", "ID αρχικής έκδοσης (32 hex)", "") : ("Receipt ID (32 hex)", "ID καταχώρισης (32 hex)", "")];
        if (action is "switch" or "recover") labels = [.. labels, ("Candidate receipt ID (32 hex)", "ID υποψήφιας έκδοσης (32 hex)", "")];
        if (action is "install" or "stage") labels = [.. labels, ("Local ZIP", "Τοπικό ZIP", "zip"),
            (action == "stage" ? "Declared package ID" : "Declared package ID (optional)", action == "stage" ? "Δηλωμένο ID πακέτου" : "Δηλωμένο ID πακέτου (προαιρετικό)", ""),
            (action == "stage" ? "Declared SemVer" : "Declared SemVer (optional)", action == "stage" ? "Δηλωμένη έκδοση SemVer" : "Δηλωμένη έκδοση SemVer (προαιρετικό)", "")];
        foreach (var (en, el, kind) in labels)
        {
            var label = new TextBlock { Text = T(en, el), Margin = new Thickness(0, 8, 0, 3), TextWrapping = TextWrapping.Wrap };
            _fields.Children.Add(label);
            var box = new TextBox { MinHeight = 32, MaxLength = 2048, VerticalContentAlignment = VerticalAlignment.Center };
            System.Windows.Automation.AutomationProperties.SetName(box, label.Text);
            _inputs.Add(box);
            if (kind == "") { _fields.Children.Add(box); continue; }
            var line = new DockPanel();
            var browse = new Button { Content = T("Browse", "Επιλογή"), Padding = new Thickness(12, 4, 12, 4), Margin = new Thickness(8, 0, 0, 0) };
            DockPanel.SetDock(browse, Dock.Right);
            browse.Click += (_, _) =>
            {
                if (kind == "folder")
                {
                    var dialog = new Microsoft.Win32.OpenFolderDialog { Multiselect = false };
                    if (dialog.ShowDialog(this) == true) box.Text = dialog.FolderName;
                }
                else
                {
                    var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "ZIP (*.zip)|*.zip", CheckFileExists = true };
                    if (dialog.ShowDialog(this) == true) box.Text = dialog.FileName;
                }
            };
            line.Children.Add(browse); line.Children.Add(box); _fields.Children.Add(line);
        }
        if (action == "download") AddVersionComparison();
    }

    private void AnimateOperationGlyph()
    {
        var scale = new ScaleTransform(1, 1);
        _operationGlyph.RenderTransform = scale;
        if (SystemParameters.HighContrast || !SystemParameters.ClientAreaAnimation) return;
        var motion = new System.Windows.Media.Animation.DoubleAnimation(0.86, 1,
            TimeSpan.FromMilliseconds(180))
        {
            EasingFunction = new System.Windows.Media.Animation.QuadraticEase()
            { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut },
            FillBehavior = System.Windows.Media.Animation.FillBehavior.Stop
        };
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, motion);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, motion);
    }

    private void AddVersionComparison()
    {
        var panel = new StackPanel();
        var box = new Border { Child = panel, Margin = new Thickness(0, 12, 0, 0) };
        box.SetResourceReference(StyleProperty, "OpsisCardStyle");
        panel.Children.Add(new TextBlock { Text = T("Version comparison · manual evidence", "Σύγκριση εκδόσεων · χειροκίνητα στοιχεία"),
            FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(new TextBlock { Text = T("Compare the candidate above against an independently known installed package ID and SemVer version. This does not discover updates or change files.",
            "Συγκρίνετε το παραπάνω πακέτο με ανεξάρτητα γνωστό εγκατεστημένο ID και έκδοση SemVer. Δεν γίνεται αναζήτηση ενημερώσεων ή αλλαγή αρχείων."),
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 5, 0, 8) });
        var currentId = new TextBox { MaxLength = 80, MinHeight = 32 };
        var currentVersion = new TextBox { MaxLength = 80, MinHeight = 32 };
        foreach (var (label, input) in new[] {
            (T("Installed package ID", "Εγκατεστημένο ID πακέτου"), currentId),
            (T("Installed version", "Εγκατεστημένη έκδοση"), currentVersion) })
        {
            panel.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0, 5, 0, 3) });
            System.Windows.Automation.AutomationProperties.SetName(input, label);
            panel.Children.Add(input);
        }
        var result = new TextBlock { TextWrapping = TextWrapping.Wrap };
        var compare = new Button { Content = T("Compare versions", "Σύγκριση εκδόσεων"),
            Margin = new Thickness(0, 8, 0, 6), Padding = new Thickness(12, 6, 12, 6), HorizontalAlignment = HorizontalAlignment.Left };
        compare.Click += (_, _) =>
        {
            if (_inputs.Count != 8 || _actions.SelectedIndex != 1) return;
            result.Text = ModVersionPolicy.Assess(currentId.Text.Trim(), currentVersion.Text.Trim(),
                _inputs[6].Text.Trim(), _inputs[7].Text.Trim()) switch
            {
                ModVersionPolicy.Relation.UpdateAvailable => T("Candidate version is newer.", "Η υποψήφια έκδοση είναι νεότερη."),
                ModVersionPolicy.Relation.OlderCandidate => T("Candidate version is older.", "Η υποψήφια έκδοση είναι παλαιότερη."),
                ModVersionPolicy.Relation.Same => T("Equal version precedence; content may differ.", "Ίδια προτεραιότητα έκδοσης· το περιεχόμενο μπορεί να διαφέρει."),
                _ => T("Unknown: mismatched ID or unsupported version format.", "Άγνωστο: διαφορετικό ID ή μη υποστηριζόμενη μορφή έκδοσης.")
            };
        };
        foreach (var input in new[] { currentId, currentVersion, _inputs[6], _inputs[7] })
            input.TextChanged += (_, _) => result.Text = "";
        panel.Children.Add(compare);
        var discover = new Button { Content = T("Check local update catalog", "Έλεγχος τοπικού καταλόγου ενημερώσεων"),
            Margin = new Thickness(0, 4, 0, 6), Padding = new Thickness(12, 6, 12, 6), HorizontalAlignment = HorizontalAlignment.Left };
        discover.Click += (_, _) =>
        {
            if (_work != null || _inputs.Count != 8 || _actions.SelectedIndex != 1) return;
            try
            {
                var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "JSON (*.json)|*.json", CheckFileExists = true };
                if (dialog.ShowDialog(this) != true) return;
                var candidate = ModUpdateCatalog.ReadNewest(dialog.FileName, currentId.Text.Trim(),
                    currentVersion.Text.Trim(), _inputs[0].Text.Trim());
                if (candidate == null)
                {
                    result.Text = T("No newer version in this catalog (not a live provider check).",
                        "Δεν υπάρχει νεότερη έκδοση σε αυτόν τον κατάλογο (όχι ζωντανός έλεγχος παρόχου).");
                    return;
                }
                var p = candidate.Package;
                if (candidate.HasRequirements)
                {
                    result.Text = T("Newer candidate with dependencies; resolve requirements separately before downloading: ",
                        "Νεότερη έκδοση με εξαρτήσεις· επιλύστε τις πριν από τη λήψη: ") + p.Id + " " + p.Version;
                    return;
                }
                if (MessageBox.Show(this, T("Use this untrusted catalog entry to fill the download form? Review its source and digest independently. Nothing will download automatically.",
                    "Συμπλήρωση της φόρμας από μη επαληθευμένο κατάλογο; Ελέγξτε ανεξάρτητα πηγή και digest. Δεν ξεκινά αυτόματη λήψη.") +
                    $"\n\n{p.Id} · {p.Version}\n{p.Url}\n{p.Sha256}", Title, MessageBoxButton.YesNo,
                    MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                _inputs[1].Text = p.Url;
                _inputs[2].Text = p.Sha256;
                _inputs[3].Text = p.Bytes.ToString(CultureInfo.InvariantCulture);
                _inputs[6].Text = p.Id;
                _inputs[7].Text = p.Version;
                result.Text = T("Candidate loaded for review only.", "Η υποψήφια έκδοση φορτώθηκε μόνο για έλεγχο.");
            }
            catch (Exception ex) { result.Text = T("Catalog unavailable: ", "Μη διαθέσιμος κατάλογος: ") + ex.GetType().Name; }
        };
        panel.Children.Add(discover);
        panel.Children.Add(result);
        _fields.Children.Add(box);
    }

    private async Task RunSelected()
    {
        if (_work != null || _actions.SelectedIndex < 0) return;
        var action = Commands[_actions.SelectedIndex];
        var values = _inputs.Select(x => x.Text.Trim()).ToArray();
        int required = action == "install" ? 8 : values.Length;
        if (values.Take(required).Any(v => string.IsNullOrWhiteSpace(v) || v.Any(char.IsControl)))
        {
            _status.Text = T("Complete every field with a valid value.", "Συμπληρώστε όλα τα πεδία με έγκυρες τιμές.");
            return;
        }
        if ((action is "install" or "stage") && values.Length == 10 &&
            (!string.IsNullOrWhiteSpace(values[8]) || !string.IsNullOrWhiteSpace(values[9])) &&
            !ModVersionPolicy.IsValid(new(values[8], values[9])))
        {
            _status.Text = T("Enter both a valid package ID and SemVer, or leave both empty.",
                "Συμπληρώστε έγκυρο ID και SemVer ή αφήστε και τα δύο κενά.");
            return;
        }
        if (action is "install" or "stage" or "disable" or "restore" or "download" or "switch" or "recover")
        {
            string warning = action == "download"
                ? T("Download to the selected cache? Confirm the host and expected digest independently. This is not a malware check.",
                    "Λήψη στον επιλεγμένο φάκελο; Επιβεβαιώστε ανεξάρτητα host και SHA-256. Δεν αποτελεί έλεγχο κακόβουλου λογισμικού.")
                : T("Close the game and loader. Confirm this game supports isolated per-mod folders and never scans the disabled folder. Continue?",
                    "Κλείστε παιχνίδι και loader. Επιβεβαιώστε ότι υποστηρίζονται απομονωμένοι φάκελοι και ότι ο ανενεργός φάκελος δεν σαρώνεται. Συνέχεια;");
            if (action == "stage") warning += T("\n\nThe newer candidate is prepared in the disabled root only; the original stays active.", "\n\nΗ νεότερη έκδοση προετοιμάζεται μόνο στον ανενεργό φάκελο· η αρχική παραμένει ενεργή.");
            if (action == "switch")
                warning += T("\n\nSwitch two independently registered versions only. Both are retained. The candidate must already be disabled. A crash may require manual recovery.",
                    "\n\nΕναλλαγή δύο ήδη καταγεγραμμένων εκδόσεων. Διατηρούνται και οι δύο. Η υποψήφια πρέπει να είναι ανενεργή. Διακοπή της εφαρμογής μπορεί να απαιτήσει χειροκίνητη επαναφορά.") +
                    $"\n\n{values[6]} → {values[7]}";
            if (action == "recover")
                warning += T("\n\nRecover only the pending switch with these receipt IDs. If both versions are verified disabled, the original is restored. Ambiguous states are not changed.",
                    "\n\nΑνάκτηση μόνο της εκκρεμούς αλλαγής με αυτά τα IDs. Εάν και οι δύο εκδόσεις είναι επαληθευμένα ανενεργές, επανέρχεται η αρχική. Αμφίβολες καταστάσεις δεν αλλάζουν.") +
                    $"\n\n{values[6]} → {values[7]}";
            if (MessageBox.Show(this, warning, Title, MessageBoxButton.YesNo, MessageBoxImage.Warning,
                    MessageBoxResult.No) != MessageBoxResult.Yes) return;
        }
        using var cts = new CancellationTokenSource();
        _work = cts;
        _actions.IsEnabled = _fields.IsEnabled = _run.IsEnabled = false;
        _cancel.IsEnabled = true;
        RefreshQueue();
        _progress.Value = 0;
        _progress.IsIndeterminate = true;
        _status.Text = T("Working…", "Εκτέλεση…");
        var progress = new Progress<ModPackageDownloader.Transfer>(p =>
        {
            if (!ReferenceEquals(_work, cts)) return;
            _progress.IsIndeterminate = false;
            _progress.Value = p.Total > 0 ? Math.Clamp(100d * p.Received / p.Total, 0, 100) : 0;
            _status.Text = $"{p.Received:N0} / {p.Total:N0} bytes · {_progress.Value:N0}%";
            if (p.Received == p.Total)
            {
                _progress.IsIndeterminate = true;
                _status.Text = T("Transfer complete; verifying package…", "Ολοκληρώθηκε η μεταφορά· έλεγχος πακέτου…");
            }
        });
        try
        {
            var result = await Task.Run(() => ModCenterOperations.ExecuteAsync(new(action, values), progress, cts.Token), cts.Token);
            _progress.IsIndeterminate = false;
            _progress.Value = result.Matches ? 100 : 0;
            string state = result.State switch
            {
                "VersionSwitched" => T("Version switched", "Η έκδοση άλλαξε"),
                "PreviousVersionRestored" => T("Switch failed; previous version restored", "Αποτυχία αλλαγής· επαναφέρθηκε η προηγούμενη έκδοση"),
                "PreviousVersionRetained" => T("Previous version retained", "Διατηρήθηκε η προηγούμενη έκδοση"),
                "RecoveredOldActive" => T("Recovery complete; original active", "Ανάκτηση ολοκληρώθηκε· αρχική ενεργή"),
                "RecoveredNewActive" => T("Recovery complete; candidate active", "Ανάκτηση ολοκληρώθηκε· υποψήφια ενεργή"),
                "RecoveryRequired" => T("Recovery required; verify both receipts before another operation", "Απαιτείται ανάκτηση· ελέγξτε και τις δύο καταχωρίσεις πριν από νέα ενέργεια"),
                _ => result.State
            };
            _status.Text = $"{state} · {result.Reference} · " +
                (result.Matches ? T("Verified result", "Επαληθευμένο αποτέλεσμα") : T("Not verified", "Μη επαληθευμένο"));
        }
        catch (OperationCanceledException) { _status.Text = T("Cancelled; inspect any retained partials.", "Ακυρώθηκε· ελέγξτε τυχόν προσωρινά αρχεία."); }
        catch (Exception ex) { _status.Text = T("Operation unavailable: ", "Αδυναμία εκτέλεσης: ") + ex.GetType().Name; }
        finally
        {
            _progress.IsIndeterminate = false;
            _history.Items.Insert(0, $"{DateTime.Now:HH:mm:ss} · {action} · {_status.Text}");
            while (_history.Items.Count > 100) _history.Items.RemoveAt(_history.Items.Count - 1);
            _work = null;
            _actions.IsEnabled = _fields.IsEnabled = _run.IsEnabled = true;
            _cancel.IsEnabled = false;
            RefreshQueue();
        }
    }

    private void RefreshQueue()
    {
        _queueList.ItemsSource = _queue.Pending.Select(x =>
            $"{x.Package.Id} · {x.Package.Version} · {x.Host} · {x.Package.Bytes:N0} bytes").ToArray();
        _queueSummary.Text = $"{_queue.Pending.Count} / {ModDownloadQueue.MaxItems} · {_queue.Bytes:N0} bytes";
        _enqueue.IsEnabled = _work == null && _actions.SelectedIndex == 1;
        _runQueue.IsEnabled = _clearQueue.IsEnabled = _work == null && _queue.Pending.Count > 0;
        _saveCheckpoint.IsEnabled = _loadCheckpoint.IsEnabled = _work == null;
    }

    private void EnqueueDownload()
    {
        if (_work != null || _actions.SelectedIndex != 1) return;
        try
        {
            var item = ModCenterOperations.CreateDownloadItem(_inputs.Select(x => x.Text.Trim()).ToArray());
            if (MessageBox.Show(this, T("Confirm the source, expected SHA-256 and cache for this queued download.",
                "Επιβεβαιώστε την πηγή, το αναμενόμενο SHA-256 και τον φάκελο cache για αυτή τη λήψη.") +
                $"\n\n{item.Host}\n{item.Package.Sha256}\n{item.Cache}", Title,
                MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            _queue.Enqueue(item);
            RefreshQueue();
        }
        catch (Exception ex) { _status.Text = T("Queue entry rejected: ", "Απορρίφθηκε η καταχώριση: ") + ex.GetType().Name; }
    }

    private void SaveCheckpoint()
    {
        if (_work != null) return;
        try
        {
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Filter = "JSON (*.json)|*.json", DefaultExt = ".json",
                FileName = "GearWin-ModCenter-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".json",
                AddExtension = true
            };
            if (dialog.ShowDialog(this) != true) return;
            ModCenterSnapshot.SaveNew(dialog.FileName, new(1, _queue.Pending.ToArray(), _history.Items.Cast<string>().ToArray()));
            _status.Text = T("Checkpoint saved. No files replaced.", "Αποθηκεύτηκε η κατάσταση. Δεν αντικαταστάθηκαν αρχεία.");
        }
        catch (Exception ex) { _status.Text = T("Checkpoint not saved: ", "Δεν αποθηκεύτηκε η κατάσταση: ") + ex.GetType().Name; }
    }

    private void LoadCheckpoint()
    {
        if (_work != null) return;
        try
        {
            var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "JSON (*.json)|*.json", CheckFileExists = true };
            if (dialog.ShowDialog(this) != true) return;
            var snapshot = ModCenterSnapshot.Read(dialog.FileName);
            if (MessageBox.Show(this, T("Replace the current pending queue and displayed history? Imported entries are untrusted and must be reviewed before downloading. Nothing will run automatically.",
                "Αντικατάσταση της εκκρεμούς ουράς και του εμφανιζόμενου ιστορικού; Οι εισαγόμενες εγγραφές χρειάζονται έλεγχο πριν από τη λήψη. Δεν εκτελείται τίποτα αυτόματα."),
                Title, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            _queue.Clear();
            foreach (var item in snapshot.Pending) _queue.Enqueue(item);
            _history.Items.Clear();
            foreach (var line in snapshot.History) _history.Items.Add(line);
            RefreshQueue();
            _status.Text = T("Checkpoint loaded. Review every source and checksum before running.",
                "Φορτώθηκε η κατάσταση. Ελέγξτε κάθε πηγή και checksum πριν από την εκτέλεση.");
        }
        catch (Exception ex) { _status.Text = T("Checkpoint not loaded: ", "Δεν φορτώθηκε η κατάσταση: ") + ex.GetType().Name; }
    }

    private async Task RunQueue()
    {
        if (_work != null || _queue.Pending.Count == 0) return;
        if (MessageBox.Show(this, T("Run pending downloads sequentially? Stop on the first failure. No automatic installation.",
            "Εκτέλεση εκκρεμών λήψεων διαδοχικά; Διακοπή στην πρώτη αποτυχία. Χωρίς αυτόματη εγκατάσταση."),
            Title, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        // Reconfirm all descriptors, including imported checkpoints; no saved approval.
        foreach (var entry in _queue.Pending)
        {
            if (MessageBox.Show(this, T("Review the package source, SHA-256 and destination before downloading.",
                "Ελέγξτε την πηγή, το SHA-256 και τον προορισμό πριν από τη λήψη.") +
                $"\n\n{entry.Package.Id} · {entry.Package.Version}\n{entry.Package.Url}\n{entry.Package.Sha256}\n{entry.Cache}",
                Title, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        }
        using var cts = new CancellationTokenSource();
        _work = cts;
        _actions.IsEnabled = _fields.IsEnabled = _run.IsEnabled = false;
        _cancel.IsEnabled = true;
        RefreshQueue();
        var total = _queue.Bytes;
        long completed = 0;
        try
        {
            while (_queue.Pending.Count > 0)
            {
                cts.Token.ThrowIfCancellationRequested();
                var item = _queue.Pending[0];
                var before = completed;
                _progress.IsIndeterminate = true;
                _status.Text = item.Package.Id + " · " + T("Downloading…", "Λήψη…");
                var progress = new Progress<ModPackageDownloader.Transfer>(p =>
                {
                    if (!ReferenceEquals(_work, cts) || _queue.Pending.Count == 0 ||
                        !ReferenceEquals(_queue.Pending[0], item)) return;
                    _progress.IsIndeterminate = p.Received == p.Total;
                    _progress.Value = Math.Clamp(100d * (before + p.Received) / total, 0, 100);
                    _status.Text = $"{item.Package.Id} · {p.Received:N0}/{p.Total:N0} bytes · {_progress.Value:N0}%";
                    if (p.Received == p.Total)
                        _status.Text = item.Package.Id + " · " + T("Verifying package…", "Έλεγχος πακέτου…");
                });
                var result = await Task.Run(() => ModCenterOperations.DownloadAsync(item, progress, cts.Token), cts.Token);
                if (!result.Matches || !_queue.RemoveFirst(item)) throw new IOException("Queue result mismatch.");
                completed += item.Package.Bytes;
                _progress.IsIndeterminate = false;
                _progress.Value = 100d * completed / total;
                AddHistory($"download · {item.Package.Id} · {result.State} · {result.Reference}");
                RefreshQueue();
            }
            _status.Text = T("All queued packages verified in cache. Nothing installed.",
                "Όλα τα πακέτα επαληθεύτηκαν στο cache. Δεν εγκαταστάθηκε τίποτα.");
        }
        catch (OperationCanceledException) { _status.Text = T("Queue cancelled; pending items retained.", "Η ουρά ακυρώθηκε· διατηρούνται οι εκκρεμότητες."); }
        catch (Exception ex) { _status.Text = T("Queue stopped; pending items retained: ", "Η ουρά σταμάτησε· διατηρούνται οι εκκρεμότητες: ") + ex.GetType().Name; }
        finally
        {
            _progress.IsIndeterminate = false;
            AddHistory(_status.Text);
            _work = null;
            _actions.IsEnabled = _fields.IsEnabled = _run.IsEnabled = true;
            _cancel.IsEnabled = false;
            RefreshQueue();
        }
    }

    private void AddHistory(string text)
    {
        _history.Items.Insert(0, $"{DateTime.Now:HH:mm:ss} · {text}");
        while (_history.Items.Count > 100) _history.Items.RemoveAt(_history.Items.Count - 1);
    }
}
