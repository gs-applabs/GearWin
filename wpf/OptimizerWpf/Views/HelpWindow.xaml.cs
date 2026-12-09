using System.Windows;
using System.Reflection;
using OptimizerWpf.Services;

namespace OptimizerWpf.Views
{
    public partial class HelpWindow : Window
    {
        private void NestedScroll_PreviewMouseWheel(object sender, System.Windows.Input.MouseWheelEventArgs e) => NestedScrollHelper.Forward(sender, e);

        // initialTabIndex - ρητό αίτημα χρήστη: "στην Βοήθεια/Οδηγίες να ανοίγει το παράθυρο με δύο
        // tabs όπου το δεύτερο θα είναι η άδεια χρήσης" - το κλασικό μενού's "Άδεια Χρήσης" άνοιγμα
        // περνάει 1 εδώ ώστε να πηγαίνει κατευθείαν στο 2ο tab αντί να ανοίγει πάντα στα Οδηγίες
        // (ίδιο μοτίβο με το AppearanceSettingsWindow(initialTabIndex:)).
        public HelpWindow(int initialTabIndex = 0)
        {
            InitializeComponent();
            ThemeManager.AttachWindow(this);
            var candidate = CandidateHistoryLabel(typeof(HelpWindow).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion);
            if (candidate != null)
            {
                CurrentCandidateVersion.Text = candidate;
                CurrentCandidateDescription.Text = LanguageService.T("VerHist_CandidateDesc").Replace("7.1.0", candidate, System.StringComparison.Ordinal);
                CurrentCandidateVersion.Visibility = Visibility.Visible;
                CurrentCandidateDescription.Visibility = Visibility.Visible;
            }
            // Three existing tabs: instructions, license, version history.
            MainTabs.SelectedIndex = initialTabIndex >= 0 && initialTabIndex < MainTabs.Items.Count ? initialTabIndex : 0;
        }

        internal static string? CandidateHistoryLabel(string? version) =>
            ReleaseVersion.TryParse(version, out var parsed) && (parsed.IsPrerelease || parsed.ToString() == "7.1.0.2") ? parsed.ToString() : null;

        private void BtnClose_Click(object sender, RoutedEventArgs e) => Close();

        private void BtnWelcomeGuide_Click(object sender, RoutedEventArgs e) => StartupGuideCoordinator.ShowWelcomeFrom(this);
        private void BtnSuite_Click(object sender, RoutedEventArgs e) => StartupGuideCoordinator.ShowSuiteFrom(this);

    }
}
