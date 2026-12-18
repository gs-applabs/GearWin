using System;
using System.Linq;
using System.Windows.Controls;
using System.Windows;
using OptimizerWpf.Services;

namespace OptimizerWpf.Views
{
    public partial class ActionLogWindow : Window
    {
        public ActionLogWindow()
        {
            InitializeComponent();
            ThemeManager.AttachWindow(this);
            Refresh();
            ActionLogService.Changed += Refresh;
        }

        private void Refresh() => Dispatcher.Invoke(() =>
        {
            if (TxtLog == null || TxtFilter == null) return;
            var entries = ActionLogService.Entries;
            var filter = TxtFilter.Text.Trim();
            var matches = entries.Where(entry => filter.Length == 0 ||
                entry.Contains(filter, StringComparison.CurrentCultureIgnoreCase)).ToArray();
            TxtLog.Text = entries.Count == 0 ? LanguageService.T("ActionLog_NoEntries")
                : matches.Length == 0 ? LanguageService.T("Net_NoResults")
                : string.Join(Environment.NewLine, matches);
            if (filter.Length == 0) TxtLog.ScrollToEnd();
        });

        private void Filter_Changed(object sender, TextChangedEventArgs e) => Refresh();

        private void Window_Closed(object sender, EventArgs e) => ActionLogService.Changed -= Refresh;

        private void BtnClose_Click(object sender, RoutedEventArgs e) => Close();
    }
}
