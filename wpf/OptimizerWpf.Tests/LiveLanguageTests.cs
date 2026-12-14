using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

// Found by a live snapshot: after changing language, text assigned from code stayed in the old one.
public class LiveLanguageTests
{
    [Fact]
    public void ChangingLanguageRebuildsTheVisiblePage()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            var original = LanguageService.Current;
            try
            {
                if (Application.Current == null) { var app = new OptimizerWpf.App(); app.InitializeComponent(); }
                System.Threading.SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
                LanguageService.SetLanguage("el");
                var window = new OptimizerWpf.MainWindow();
                var host = (ContentControl)window.FindName("ContentHost");
                var before = host.Content;
                Assert.NotNull(before);
                LanguageService.SetLanguage("de");
                var frame = new DispatcherFrame();
                Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => frame.Continue = false));
                Dispatcher.PushFrame(frame);
                Assert.NotSame(before, host.Content);
                Assert.Equal(before!.GetType(), host.Content.GetType());
                window.Close();
                // Let continuations started by the pages finish on this thread before it ends.
                var until = DateTime.UtcNow.AddSeconds(8);
                while (DateTime.UtcNow < until)
                {
                    var settle = new DispatcherFrame();
                    Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => settle.Continue = false));
                    Dispatcher.PushFrame(settle);
                    Thread.Sleep(20);
                }
            }
            catch (Exception ex) { failure = ex; }
            finally { LanguageService.SetLanguage(original); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(90)));
        Assert.True(failure == null, failure?.ToString());
    }
}
