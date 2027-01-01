using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace OptimizerWpf.Views
{
    public partial class SidebarNav : UserControl
    {
        private void NestedScroll_PreviewMouseWheel(object sender, System.Windows.Input.MouseWheelEventArgs e) => NestedScrollHelper.Forward(sender, e);

        public event Action<SidebarShortcut>? ShortcutClicked;

        public SidebarNav()
        {
            InitializeComponent();
            ListItems.ItemsSource = SidebarShortcuts.All;
        }

        // ΔΙΟΡΘΩΣΗ (χρήστης ανέφερε: "όταν αλλάζουμε γλώσσα κάποια elements... μένουν στην προηγούμενη
        // γλώσσα μέχρι το κλείσιμο και άνοιγμα ξανά") - σε αντίθεση με τις 8 καρτέλες περιεχομένου (που
        // ξαναδημιουργούνται εξ αρχής σε κάθε εναλλαγή, άρα διαβάζουν αυτόματα την τρέχουσα γλώσσα), το
        // SidebarNav είναι ΜΟΝΙΜΟ UserControl μέσα στο MainWindow.xaml (απλώς εμφανίζεται/κρύβεται) - το
        // ItemsSource οριζόταν ΜΙΑ φορά στον constructor και ποτέ ξανά. Καλείται από το MainWindow's
        // ApplyLanguage() (βλ. εκεί) σε κάθε αλλαγή γλώσσας.
        public void RefreshLanguage()
        {
            // Preserve a keyboard user's position by the stable destination, not translated text.
            var previous = IsKeyboardFocusWithin ? Keyboard.FocusedElement as Button : null;
            var key = (previous?.Tag as SidebarShortcut)?.DestinationKey;
            var shortcuts = SidebarShortcuts.All;
            ListItems.ItemsSource = shortcuts;
            if (key == null) return;

            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                // Do not steal focus after another refresh, navigation, or window deactivation.
                if (!ReferenceEquals(ListItems.ItemsSource, shortcuts) || !IsVisible ||
                    Window.GetWindow(this)?.IsActive != true) return;
                if (!ReferenceEquals(Keyboard.FocusedElement, previous) &&
                    Keyboard.FocusedElement is UIElement { IsVisible: true, IsEnabled: true }) return;
                foreach (var shortcut in shortcuts)
                {
                    if (shortcut.DestinationKey != key) continue;
                    if (ListItems.ItemContainerGenerator.ContainerFromItem(shortcut) is ContentPresenter presenter)
                    {
                        presenter.ApplyTemplate();
                        if (presenter.ContentTemplate?.FindName("ShortcutButton", presenter) is Button target &&
                            target.IsVisible && target.IsEnabled)
                        {
                            target.BringIntoView();
                            target.Focus();
                        }
                    }
                    break;
                }
            }));
        }

        private void Shortcut_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button { Tag: SidebarShortcut shortcut }) ShortcutClicked?.Invoke(shortcut);
        }
    }
}
