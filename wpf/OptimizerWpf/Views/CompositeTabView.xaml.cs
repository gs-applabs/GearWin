using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using OptimizerWpf.Services;

namespace OptimizerWpf.Views
{
    public partial class CompositeTabView : UserControl
    {
        private readonly string _tag;
        private readonly IReadOnlyList<TabSubPage> _pages;
        private int _current = -1;
        private System.Windows.Threading.DispatcherOperation? _accessibilityRefresh;

        public int CurrentPage => _current;
        internal long PageRevision { get; private set; }
        internal event Action? PageChanged;
        internal string TabTag => _tag;

        internal void SelectPage(int index)
        {
            index = Math.Clamp(index, 0, _pages.Count - 1);
            ShowPage(index);
            if (_current >= 0 && SubStrip.Children.Count > _current && SubStrip.Children[_current] is RadioButton chip)
                chip.IsChecked = true;
        }

        public CompositeTabView(string tag, int startPage = 0)
        {
            InitializeComponent();
            _tag = tag;
            _pages = TabLayout.SubPages(tag) ?? throw new ArgumentException("Not a composite tab: " + tag);

            if (_pages.Count > 1)
            {
                SubStrip.Visibility = Visibility.Visible;
                for (var i = 0; i < _pages.Count; i++)
                {
                    var index = i;
                    var chip = new RadioButton
                    {
                        Content = LanguageService.T(_pages[i].TitleKey),
                        GroupName = "SubPages_" + tag,
                        Style = (Style)FindResource("SubPageChipStyle"),
                        Tag = index,
                    };
                    var title = LanguageService.T(_pages[i].TitleKey);
                    // Keep the chip's accessible name and its navigation behavior.
                    System.Windows.Automation.AutomationProperties.SetName(chip, title);
                    var content = new Grid();
                    content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    content.Children.Add(new TextBlock { Text = title, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center });
                    var dot = new System.Windows.Shapes.Ellipse
                    {
                        Width = 8, Height = 8, Margin = new Thickness(6, 0, 0, 0),
                        VerticalAlignment = VerticalAlignment.Center,
                        Fill = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xE5, 0x39, 0x35)),
                    };
                    string key = tag + "#" + index;
                    dot.SetBinding(UIElement.VisibilityProperty, new System.Windows.Data.Binding("[" + key + "].Visibility")
                        { Source = HealthAttentionState.Instance });
                    dot.SetBinding(FrameworkElement.ToolTipProperty, new System.Windows.Data.Binding("[" + key + "].Message")
                        { Source = HealthAttentionState.Instance });
                    chip.SetBinding(FrameworkElement.ToolTipProperty, new System.Windows.Data.Binding("[" + key + "].Message")
                        { Source = HealthAttentionState.Instance });
                    chip.SetBinding(System.Windows.Automation.AutomationProperties.HelpTextProperty,
                        new System.Windows.Data.Binding("[" + key + "].Message") { Source = HealthAttentionState.Instance });
                    Grid.SetColumn(dot, 1);
                    content.Children.Add(dot);
                    chip.Content = content;
                    chip.Checked += (_, _) => SelectPage(index);
                    SubStrip.Children.Add(chip);
                }
            }

            SubStrip.SizeChanged += (_, e) => { if (e.WidthChanged) ConstrainChipWidths(); };
            Loaded += (_, _) => { ConstrainChipWidths(); ScheduleAccessibilityRefresh(); };
            Unloaded += (_, _) => { _accessibilityRefresh?.Abort(); _accessibilityRefresh = null; };
            ShowPage(Math.Clamp(startPage, 0, _pages.Count - 1));
            if (_current >= 0 && SubStrip.Children.Count > _current) ((RadioButton)SubStrip.Children[_current]).IsChecked = true;
        }

        private void ConstrainChipWidths()
        {
            if (SubStrip.ActualWidth <= 0) return;
            foreach (var chip in SubStrip.Children.OfType<RadioButton>())
            {
                var width = Math.Max(1, SubStrip.ActualWidth - chip.Margin.Left - chip.Margin.Right);
                if (Math.Abs(chip.MaxWidth - width) > 0.5) chip.MaxWidth = width;
            }
        }

        private void ShowPage(int index)
        {
            if (index == _current) return;
            // Build before clearing the current page. A failed view construction must
            // not leave an empty page or mark an unbuilt page as current.
            List<UserControl> views;
            try { views = BuildViews(_pages[index]); }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceError("GearWin page {0}#{1}: {2}", _tag, index, ex);
                // Keep the last working page; on initial failure show a diagnostic
                // instead of displaying unrelated controls or crashing navigation.
                if (_current < 0)
                {
                    PageHost.Children.Clear();
                    PageHost.Children.Add(new TextBlock { Text = "GearWin: " + _tag + "#" + index + " — UI layout error", TextWrapping = TextWrapping.Wrap });
                }
                return;
            }
            PageHost.Children.Clear();
            PageScroll.ScrollToTop();
            _current = index;
            PageRevision++;
            for (var i = 0; i < views.Count; i++)
            {
                views[i].Margin = new Thickness(0, i == 0 ? 0 : 16, 0, 0);   // ίδιο κενό 16 px και ανάμεσα στις προβολές μιας σελίδας
                PageHost.Children.Add(views[i]);
            }
            ScheduleAccessibilityRefresh();
            PageChanged?.Invoke();
        }

        private void ScheduleAccessibilityRefresh()
        {
            if (!IsLoaded || Dispatcher.HasShutdownStarted) return;
            if (_accessibilityRefresh?.Status == System.Windows.Threading.DispatcherOperationStatus.Pending) return;
            _accessibilityRefresh = Dispatcher.BeginInvoke(new Action(() =>
            {
                _accessibilityRefresh = null;
                if (IsLoaded) App.NameUnlabelledToggles(PageHost);
            }), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        }

        // Μία παρουσία ανά προβολή (με την ένωση των ενοτήτων που ζητούν τα τμήματα της σελίδας), με τη σειρά πρώτης εμφάνισης.
        private static List<UserControl> BuildViews(TabSubPage page)
        {
            var result = new List<UserControl>();
            foreach (var group in page.Parts.GroupBy(p => p.View))
            {
                // Opt-in diagnostic only, never on a production navigation path.
                var trace = System.Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true" &&
                    !string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("GEARWIN_NAV_PERF"));
                var watch = trace ? System.Diagnostics.Stopwatch.StartNew() : null;
                var view = TabLayout.CreateView(group.Key, deferNestedCards: true);
                var constructMs = watch?.Elapsed.TotalMilliseconds ?? 0;
                var keep = new HashSet<string>(group.SelectMany(p => p.Sections));
                if (!TabLayout.ApplySections(view, group.Key, keep))
                    throw new InvalidOperationException("Section layout mismatch: " + group.Key + " / " + page.TitleKey);
                if (view.Content is ScrollViewer sv)
                {
                    sv.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
                    sv.AddHandler(PreviewMouseWheelEvent, new MouseWheelEventHandler(NestedScrollHelper.Forward));
                }
                result.Add(view);
                if (watch != null)
                    System.Console.WriteLine(FormattableString.Invariant($"GEARWIN_PAGE_PART {page.TitleKey}/{group.Key}: construct={constructMs:F2}ms total={watch.Elapsed.TotalMilliseconds:F2}ms"));
            }
            return result;
        }
    }
}
