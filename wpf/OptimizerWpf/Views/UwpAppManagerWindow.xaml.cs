using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using OptimizerWpf.Services;

namespace OptimizerWpf.Views
{
    public partial class UwpAppManagerWindow : Window
    {
        private ObservableCollection<AppRow> _apps = new();
        private ICollectionView? _view;
        private readonly CancellationTokenSource _lifetime = new();
        private bool _busy, _removing, _stop, _closed, _batchSelection, _inventoryConfirmed;
        private string _searchText = "";
        private bool _suggestedOnly;
        private int _reviewFilter;
        private string _categoryFilter = "";
        public UwpAppManagerWindow() : this(autoScan: true) { }

        internal UwpAppManagerWindow(bool autoScan)
        {
            InitializeComponent();
            ThemeManager.AttachWindow(this);
            _view = CollectionViewSource.GetDefaultView(_apps);
            _view.Filter = Filter;
            _view.SortDescriptions.Add(new SortDescription(nameof(AppRow.Title), ListSortDirection.Ascending));
            ListApps.ItemsSource = _view;
            if (autoScan) Loaded += (_, _) => BtnScan_Click(this, new RoutedEventArgs());
            Closing += (_, e) => { if (_removing) { e.Cancel = true; _stop = true; UpdateControls(); } };
            Closed += (_, _) => { _closed = true; _lifetime.Cancel(); _lifetime.Dispose(); ClearRows(); };
            UpdateControls();
        }
        private bool Filter(object value)
        {
            if (value is not AppRow row) return false;
            if (_suggestedOnly && row.Kind != UwpRemovalReview.Kind.Suggested) return false;
            if (_reviewFilter == 1 && row.Kind != UwpRemovalReview.Kind.Review || _reviewFilter == 2 && row.Kind != UwpRemovalReview.Kind.Protected) return false;
            if (_categoryFilter.Length != 0 && row.CategoryKey != _categoryFilter) return false;
            var text = _searchText;
            return text.Length == 0 || row.Title.Contains(text, StringComparison.OrdinalIgnoreCase) ||
                row.Identity.Contains(text, StringComparison.OrdinalIgnoreCase) || row.CategoryLabel.Contains(text, StringComparison.OrdinalIgnoreCase);
        }
        private void FilterChanged(object sender, RoutedEventArgs e)
        {
            if (_view == null) return;
            _searchText = TxtSearch.Text.Trim();
            _reviewFilter = ReviewFilter?.SelectedIndex ?? 0;
            _categoryFilter = (CategoryFilter?.SelectedItem as ComboBoxItem)?.Tag as string ?? "";
            if (_reviewFilter != 0 && OnlySuggested.IsChecked == true) OnlySuggested.IsChecked = false;
            _suggestedOnly = _reviewFilter == 0 && OnlySuggested.IsChecked == true;
            OnlySuggested.IsEnabled = !_busy && _reviewFilter == 0;
            _view.Refresh();
            UpdateControls();
        }
        private void RowChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (!_batchSelection && e.PropertyName == nameof(AppRow.Selected)) UpdateControls();
        }
        private void ClearRows()
        {
            _inventoryConfirmed = false;
            foreach (var row in _apps) row.PropertyChanged -= RowChanged;
            _apps.Clear();
        }
        // Build an unbound snapshot before attaching the new CollectionView.
        // Never mutate a bound collection inside DeferRefresh.
        internal void PublishRows(System.Collections.Generic.IEnumerable<AppRow> rows)
        {
            var next = new ObservableCollection<AppRow>(rows);
            var view = CollectionViewSource.GetDefaultView(next);
            var sorts = _view?.SortDescriptions.ToArray() ?? Array.Empty<SortDescription>();
            view.Filter = Filter;
            foreach (var sort in sorts) view.SortDescriptions.Add(sort);
            foreach (var row in _apps) row.PropertyChanged -= RowChanged;
            foreach (var row in next) row.PropertyChanged += RowChanged;
            _apps = next;
            _view = view;
            ListApps.ItemsSource = view;
            _inventoryConfirmed = true;
            UpdateControls();
        }
        private void SetSelection(System.Collections.Generic.IEnumerable<AppRow> rows, bool selected)
        {
            _batchSelection = true;
            try { foreach (var row in rows) row.Selected = selected; }
            finally { _batchSelection = false; UpdateControls(); }
        }
        private void Sort_Click(object sender, RoutedEventArgs e)
        {
            if (_busy || _view == null || sender is not Button { Tag: string key } ||
                key is not (nameof(AppRow.Title) or nameof(AppRow.VersionSort) or nameof(AppRow.ReviewLabel))) return;
            var current = _view.SortDescriptions.FirstOrDefault();
            var direction = current.PropertyName == key && current.Direction == ListSortDirection.Ascending
                ? ListSortDirection.Descending : ListSortDirection.Ascending;
            using (_view.DeferRefresh())
            {
                _view.SortDescriptions.Clear();
                _view.SortDescriptions.Add(new SortDescription(key, direction));
                if (key != nameof(AppRow.Title)) _view.SortDescriptions.Add(new SortDescription(nameof(AppRow.Title), ListSortDirection.Ascending));
            }
        }
        private void RecoverySelection_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (BtnStoreSearch != null)
                BtnStoreSearch.IsEnabled = !_busy && ListApps.SelectedItem is AppRow row &&
                    UwpRemovalReview.StoreSearchUri(row.Identity) != null;
        }

        private void StoreSearch_Click(object sender, RoutedEventArgs e)
        {
            if (_busy || ListApps.SelectedItem is not AppRow row) return;
            var target = UwpRemovalReview.StoreSearchUri(row.Identity);
            if (target == null) return;
            OpenRecoveryTarget(target);
        }

        private void StoreLibrary_Click(object sender, RoutedEventArgs e)
        {
            if (!_busy) OpenRecoveryTarget("ms-windows-store://mylibrary");
        }

        private void OpenRecoveryTarget(string target)
        {
            if (ThemedMessageBox.Show(LanguageService.T("Blt_StoreRecoveryNotice"),
                    LanguageService.T("Blt_StoreSearch"), MessageBoxButton.YesNo, MessageBoxImage.Information) != MessageBoxResult.Yes) return;
            if (!ShellLauncher.Open(target)) TxtStatus.Text = LanguageService.T("Opt_Unknown");
        }

        private void UpdateControls()
        {
            if (_closed) return;
            string Count(UwpRemovalReview.Kind kind) => _inventoryConfirmed
                ? _apps.Count(a => a.Kind == kind).ToString() : "—";
            TxtSuggestedCount.Text = Count(UwpRemovalReview.Kind.Suggested);
            TxtReviewCount.Text = Count(UwpRemovalReview.Kind.Review);
            TxtProtectedCount.Text = Count(UwpRemovalReview.Kind.Protected);
            int selected = _apps.Count(a => a.Selected);
            TxtSelected.Text = string.Format(LanguageService.T("Uwp_SelectedCount"), selected);
            var hiddenSelected = _apps.Count(a => a.Selected && !Filter(a));
            TxtHiddenSelected.Text = hiddenSelected == 0 ? "" : string.Format(LanguageService.T("Blt_HiddenSelected"), hiddenSelected);
            TxtHiddenSelected.Visibility = hiddenSelected > 0 ? Visibility.Visible : Visibility.Collapsed;
            BtnReview.IsEnabled = !_busy && selected > 0;
            BtnScan.IsEnabled = BtnSelect.IsEnabled = BtnClear.IsEnabled = ListApps.IsEnabled = !_busy;
            TxtSearch.IsEnabled = ReviewFilter.IsEnabled = CategoryFilter.IsEnabled = !_busy;
            OnlySuggested.IsEnabled = !_busy && _reviewFilter == 0;
            BtnStop.IsEnabled = _removing && !_stop;
            BtnClose.IsEnabled = !_removing;
            BtnStoreLibrary.IsEnabled = !_busy;
            RecoverySelection_Changed(this, null!);
        }
        private void SelectSuggested_Click(object sender, RoutedEventArgs e)
        {
            if (_busy || _view == null) return;
            SetSelection(_view.Cast<AppRow>().Where(a => a.Kind == UwpRemovalReview.Kind.Suggested), true);
        }
        private void ClearSelection_Click(object sender, RoutedEventArgs e)
        {
            if (_busy) return;
            SetSelection(_apps, false);
        }
        private async void BtnScan_Click(object sender, RoutedEventArgs e)
        {
            if (_busy || _closed) return;
            _busy = true;
            var token = _lifetime.Token;
            ClearRows();
            UpdateControls();
            TxtStatus.Text = LanguageService.T("Adv_Scanning");
            Progress.IsIndeterminate = true;
            Progress.Visibility = Visibility.Visible;
            using var busy = StatusService.BeginKeyScope("Adv_Scanning");
            try
            {
                var apps = await BloatwareService.ScanUwpAppsAsync(token);
                if (_closed || token.IsCancellationRequested) { busy.EndKey("Err_Cancelled"); return; }
                var metadata = await UwpDisplayMetadata.ReadAsync(apps, token);
                if (_closed || token.IsCancellationRequested) { busy.EndKey("Err_Cancelled"); return; }
                PublishRows(apps.Select(app => new AppRow(app, metadata.GetValueOrDefault(app.PackageFullName))));
                var parts = new[] { StatusService.Part.Key("Uwp_FoundPrefix"), StatusService.Part.Literal(_apps.Count.ToString()),
                    StatusService.Part.Key("Uwp_FoundSuffix") };
                busy.EndParts(parts); TxtStatus.Text = StatusService.RenderParts(parts);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { busy.EndKey("Err_Cancelled"); }
            catch (Exception ex) { busy.EndParts(UserError.StatusParts(ex)); if (!_closed) TxtStatus.Text = UserError.Text(ex); }
            finally { _busy = false; if (!_closed) { Progress.Visibility = Visibility.Collapsed; UpdateControls(); } }
        }
        private async void Review_Click(object sender, RoutedEventArgs e)
        {
            if (_busy || _closed) return;
            var ids = UwpRemovalReview.Plan(_apps.Where(a => a.Selected).Select(a => a.Identity), _apps.Select(a => a.Identity));
            if (ids.Length == 0) { TxtStatus.Text = LanguageService.T("Uwp_BatchLimit"); return; }
            var plan = ids.Select(id => _apps.First(a => a.Identity.Equals(id, StringComparison.OrdinalIgnoreCase))).ToArray();
            // The immutable reviewed snapshot includes filtered-out selections.
            var review = new Window
            {
                Owner = this, Title = LanguageService.T("DryRun_Title"), Width = 660, Height = 470,
                MinWidth = 440, MinHeight = 300, WindowStartupLocation = WindowStartupLocation.CenterOwner,
                ShowInTaskbar = false
            };
            ThemeManager.AttachWindow(review);
            review.SetResourceReference(BackgroundProperty, "MainBgBrush");
            var panel = new DockPanel { Margin = new Thickness(16), LastChildFill = true };
            var warning = new TextBlock { Text = LanguageService.T("Uwp_ReviewNotice"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,0,0,10) };
            warning.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            DockPanel.SetDock(warning, Dock.Top); panel.Children.Add(warning);
            var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0,10,0,0) };
            var cancel = new Button { Content = LanguageService.T("Cancel"), IsCancel = true, Margin = new Thickness(0,0,8,0) };
            cancel.SetResourceReference(StyleProperty, "FlatButtonStyle");
            var confirm = new Button { Content = LanguageService.T("Uwp_Uninstall") + " (" + plan.Length + ")" };
            confirm.SetResourceReference(StyleProperty, "AccentButtonStyle");
            confirm.Click += (_, _) => review.DialogResult = true;
            actions.Children.Add(cancel); actions.Children.Add(confirm);
            DockPanel.SetDock(actions, Dock.Bottom); panel.Children.Add(actions);
            var entries = new TextBlock { Text = string.Join("\n\n", plan.Select(a => a.Title + "\n" + a.CategoryLabel + " · " + a.ReviewLabel + "\n" + a.Reason + "\n" + a.Recovery + "\n" + a.Identity)),
                TextWrapping = TextWrapping.Wrap };
            entries.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            panel.Children.Add(new ScrollViewer { Content = entries, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            review.Content = panel;
            if (review.ShowDialog() != true) return;
            _busy = _removing = true; _stop = false; UpdateControls();
            Progress.IsIndeterminate = false; Progress.Maximum = plan.Length; Progress.Value = 0; Progress.Visibility = Visibility.Visible;
            using var busy = StatusService.BeginKeyScope("Sys_CreatingRestorePoint");
            int removed = 0, failed = 0, processed = 0;
            try
            {
                if (await RestoreGuardService.EnsureRecentAsync() == RestoreGuardResult.Failed)
                {
                    busy.EndKey("Uwp_RestorePointFailed"); TxtStatus.Text = LanguageService.T("Uwp_RestorePointFailed"); return;
                }
                foreach (var row in plan)
                {
                    if (_stop) break;
                    busy.UpdateParts(StatusService.Part.Key("Bloatware_RemovingPrefix"), StatusService.Part.Literal(row.Title));
                    TxtStatus.Text = LanguageService.T("Bloatware_RemovingPrefix") + row.Title;
                    bool ok;
                    try { ok = await BloatwareService.RemoveUwpAppAsync(row.Identity); }
                    catch (Exception) { ok = false; }
                    if (ok) { row.PropertyChanged -= RowChanged; _apps.Remove(row); removed++; RecommendedInventoryService.Invalidate(); UpdateControls(); }
                    else failed++;
                    Progress.Value = ++processed;
                }
                string[] args = { removed.ToString(), failed.ToString(), (plan.Length - processed).ToString() };
                busy.EndFormat("Uwp_Result", args); TxtStatus.Text = string.Format(LanguageService.T("Uwp_Result"), args.Cast<object>().ToArray());
            }
            catch (Exception ex) { busy.EndParts(UserError.StatusParts(ex)); TxtStatus.Text = UserError.Text(ex); }
            finally { _busy = _removing = false; Progress.Visibility = Visibility.Collapsed; UpdateControls(); }
        }
        private void Stop_Click(object sender, RoutedEventArgs e) { _stop = true; UpdateControls(); }
        private void BtnClose_Click(object sender, RoutedEventArgs e) => Close();

        public sealed class AppRow : INotifyPropertyChanged
        {
            private bool _selected;
            private readonly UwpAppInfo _app;
            internal AppRow(UwpAppInfo app, UwpDisplayMetadata.Display? metadata)
            {
                _app = app; Title = metadata?.Title ?? app.Name; Icon = metadata?.Icon;
                Kind = UwpRemovalReview.Classify(app.PackageFullName);
                VersionSort = Version.TryParse(app.Version, out var version) ? version : new Version(0, 0);
                Details = app.Details;
            }
            public string Title { get; }
            public ImageSource? Icon { get; }
            public Visibility FallbackVisibility => Icon == null ? Visibility.Visible : Visibility.Collapsed;
            public string Identity => _app.PackageFullName;
            public string PackageName => _app.Name;
            public string Details { get; }
            public Version VersionSort { get; }
            internal UwpRemovalReview.Kind Kind { get; }
            public bool CanSelect => Kind != UwpRemovalReview.Kind.Protected;
            public string CategoryKey => UwpRemovalReview.CategoryKey(Identity);
            public string CategoryLabel => LanguageService.T(CategoryKey);
            public string Reason => LanguageService.T(UwpRemovalReview.ReasonKey(Identity));
            public string Recovery => LanguageService.T("Blt_RecoveryUnknown");
            public string ReviewLabel => LanguageService.T(Kind switch { UwpRemovalReview.Kind.Suggested => "Uwp_Suggested", UwpRemovalReview.Kind.Protected => "Uwp_Protected", _ => "Uwp_Review" });
            public bool Selected { get => _selected; set { bool next = value && CanSelect; if (_selected == next) return; _selected = next; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Selected))); } }
            public event PropertyChangedEventHandler? PropertyChanged;
        }
    }
}
