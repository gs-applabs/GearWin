using System;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Threading;
using OptimizerWpf.Services;
using OptimizerWpf.Views;

namespace OptimizerWpf.Tests;

public class MainTabAutomationAuditTests
{
    [Fact]
    public void ActualMainTabControlsRouteToExpectedViewsInBothDirections()
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            MainWindow? window = null;
            try
            {
                if (Application.Current == null) { var app = new OptimizerWpf.App(); app.InitializeComponent(); }
                Application.Current!.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                ThemeManager.LoadPersisted();
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
                window = new MainWindow { Width = 1400, Height = 850 };
                window.Show();
                window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                var strip = Assert.IsType<StackPanel>(window.FindName("TabStrip"));
                var host = Assert.IsType<ContentControl>(window.FindName("ContentHost"));
                var controls = strip.Children.OfType<RadioButton>().ToArray();
                var expected = new[] { "Home", "Bloatware", "Health", "Network", "GamesMedia", "Tweaks", "System" };
                Assert.Equal(expected, controls.Select(x => x.Tag as string).ToArray());
                foreach (var control in controls.Concat(controls.Reverse()))
                {
                    var tag = Assert.IsType<string>(control.Tag);
                    var peer = new RadioButtonAutomationPeer(control);
                    var selection = Assert.IsAssignableFrom<ISelectionItemProvider>(peer.GetPattern(PatternInterface.SelectionItem));
                    selection.Select();
                    window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                    window.UpdateLayout();
                    Assert.True(control.IsChecked == true, tag);
                    Assert.Single(controls.Where(x => x.IsChecked == true));
                    Assert.NotNull(host.Content);
                    Assert.IsNotType<PlaceholderView>(host.Content);
                    if (TabLayout.IsComposite(tag))
                    {
                        var page = Assert.IsType<CompositeTabView>(host.Content);
                        Assert.Equal(tag, page.TabTag);
                        Assert.Equal(0, page.CurrentPage);
                        var cards = Assert.IsType<StackPanel>(page.FindName("PageHost"));
                        Assert.NotEmpty(cards.Children.OfType<UserControl>());
                    }
                    else if (tag == "Home") Assert.True(host.Content is HomeView or PcManagerHomeView);
                    else if (tag == "GamesMedia") Assert.IsType<GamesMediaView>(host.Content);
                    else if (tag == "Tweaks") Assert.IsType<TweaksView>(host.Content);
                    else throw new InvalidOperationException("Unhandled tab: " + tag);
                }
            }
            catch (Exception ex) { error = ex; }
            finally { window?.Close(); }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromMinutes(3)), "Navigation audit timed out");
        if (error != null) throw new Exception("Main tab automation failed", error);
    }
}
