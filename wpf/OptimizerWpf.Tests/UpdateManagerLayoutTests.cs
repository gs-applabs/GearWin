using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests
{
    // Responsive update strips, visible horizontal tab labels and RTL/LTR flow in all 14 languages at minimum window width.
    public class UpdateManagerLayoutTests
    {
        private static readonly string[] Languages = { "el", "en", "de", "fr", "es", "ko", "zh", "it", "ru", "ja", "pt", "tr", "ar", "hi" };

        private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
        {
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                var c = VisualTreeHelper.GetChild(root, i);
                if (c is T t) yield return t;
                foreach (var x in Descendants<T>(c)) yield return x;
            }
        }

        [Fact]
        public void TabLabelsStayVisibleAndFlowFollowsTheLanguageInEveryLanguage()
        {
            var problems = new List<string>();
            Exception? error = null;
            var th = new Thread(() =>
            {
                try
                {
                    if (Application.Current == null) { var app = new OptimizerWpf.App(); app.InitializeComponent(); }
                    OptimizerWpf.ThemeManager.LoadPersisted();
                    SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
                    var original = LanguageService.Current;
                    var originalTheme = ThemeManager.CurrentPair;
                    // The historical tab-strip assertions are for horizontal navigation.
                    // Fresh installations now intentionally use a rail instead.
                    ThemeManager.PreviewTheme(ThemeCatalog.Windows11Fluent);
                    var w = new MainWindow { Width = 946, Height = 800, WindowStartupLocation = WindowStartupLocation.Manual, Left = -5000, Top = 0 };
                    w.Show();
                    try
                    {
                    foreach (var lang in Languages)
                    {
                        LanguageService.SetLanguage(lang);
                        w.SelectTab("Bloatware");
                        w.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                        w.UpdateLayout();
                        var strip = (Panel)w.FindName("TabStrip");
                        foreach (var rb in strip.Children.OfType<RadioButton>())
                            foreach (var tb in Descendants<TextBlock>(rb).Where(t => !string.IsNullOrWhiteSpace(t.Text)))
                                if (tb.Visibility != Visibility.Visible) problems.Add($"{lang}: label '{tb.Text}' of tab '{rb.Tag}' is hidden");
                        var ys = strip.Children.OfType<RadioButton>().Select(r => Math.Round(r.TransformToAncestor(w).Transform(new Point(0, 0)).Y)).Distinct().Count();
                        if (ys != 1) problems.Add($"{lang}: the tabs are on {ys} rows (must be one)");
                        var expected = lang == "ar" ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
                        if (w.FlowDirection != expected) problems.Add($"{lang}: window flow direction is {w.FlowDirection}");
                        // Responsive update controls: the filter strip and action strip have
                        // separate rows; wrapping is allowed without clipping or overlap.
                        var filters = Descendants<WrapPanel>(w).FirstOrDefault(p => p.Name == "PanelUpdateFilters");
                        var upg = Descendants<Button>(w).FirstOrDefault(b => b.Name == "BtnUpgradeSelected");
                        var ms = Descendants<Button>(w).FirstOrDefault(b => b.Name == "BtnCheckMsStore");
                        if (filters == null || upg == null || ms == null || upg.Parent is not WrapPanel actions ||
                            !ReferenceEquals(ms.Parent, actions) || filters.Parent is not Grid host ||
                            !ReferenceEquals(actions.Parent, host))
                        { problems.Add($"{lang}: filter/action layout missing"); continue; }
                        Rect Bounds(FrameworkElement e) => e.TransformToAncestor(host).TransformBounds(
                            new Rect(0, 0, e.ActualWidth, e.ActualHeight));
                        bool Inside(Rect outer, Rect inner) => inner.Left >= outer.Left - 1 &&
                            inner.Top >= outer.Top - 1 && inner.Right <= outer.Right + 1 &&
                            inner.Bottom <= outer.Bottom + 1;
                        var filterBounds = Bounds(filters);
                        var actionBounds = Bounds(actions);
                        if (actionBounds.Top < filterBounds.Bottom - 1)
                            problems.Add($"{lang}: action strip overlaps filters");
                        var chips = filters.Children.OfType<RadioButton>().ToArray();
                        if (chips.Length != 4) problems.Add($"{lang}: expected all four filter chips");
                        foreach (var control in chips.Cast<FrameworkElement>().Concat(new FrameworkElement[] { upg, ms }))
                        {
                            var bounds = Bounds(control);
                            var panelBounds = control is RadioButton ? filterBounds : actionBounds;
                            if (!control.IsVisible || bounds.Width <= 0 || bounds.Height <= 0 || !Inside(panelBounds, bounds))
                                problems.Add($"{lang}: {control.Name} is hidden or outside its strip");
                        }
                        var overlap = Rect.Intersect(Bounds(upg), Bounds(ms));
                        if (!overlap.IsEmpty && overlap.Width > 1 && overlap.Height > 1)
                            problems.Add($"{lang}: update action buttons overlap");
                    }
                    // Verify the actual new-install default independently rather
                    // than transforming hidden horizontal visuals.
                    ThemeManager.PreviewTheme(ThemeCatalog.Windows11Settings);
                    w.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                    w.UpdateLayout();
                    if (((FrameworkElement)w.FindName("PcManagerRail")).Visibility != Visibility.Visible)
                        problems.Add("Windows 11 Settings: rail must be visible");
                    if (((FrameworkElement)w.FindName("TabStripScroll")).Visibility != Visibility.Collapsed)
                        problems.Add("Windows 11 Settings: horizontal strip must be collapsed");
                    }
                    finally
                    {
                        LanguageService.SetLanguage(original);
                        w.Close();
                        ThemeManager.PreviewTheme(originalTheme);
                    }
                }
                catch (Exception ex) { error = ex; }
            });
            th.SetApartmentState(ApartmentState.STA); th.Start(); th.Join();
            if (error != null) throw new Exception(error.Message, error);
            Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems.Take(30)));
        }
    }
}
