using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using OptimizerWpf.Services;
using OptimizerWpf.Views;

namespace OptimizerWpf.Tests
{
    // Opt-in (GEARWIN_UI_STALL=<output folder>): shows the real main window, visits every page and measures how
    // long keyboard/mouse input would have to wait for the UI thread. Navigation, theme and language only; the
    // settings are the isolated copy made by TestIsolation.
    public class UiStallProbeTests
    {
        private static readonly string[] Tabs = { "Home", "Bloatware", "Health", "Network", "GamesMedia", "Tweaks", "System" };
        private const int StallMs = 100;

        [Fact]
        public void MeasureInputDelayOnEveryPage()
        {
            var output = Environment.GetEnvironmentVariable("GEARWIN_UI_STALL");
            if (string.IsNullOrWhiteSpace(output))
            {
                Console.WriteLine("SKIPPED (opt-in only - set GEARWIN_UI_STALL=<folder>).");
                return;
            }
            Assert.Equal("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
            Directory.CreateDirectory(output);

            var stalls = new ConcurrentQueue<(string Where, long Ms)>();
            var cpu = new ConcurrentQueue<string>();
            var errors = new ConcurrentQueue<string>();
            var where = "startup";
            Exception? error = null;

            var thread = new Thread(() =>
            {
                bool stop = false;
                Thread? watchdog = null;
                MainWindow? window = null;
                try
                {
                    if (Application.Current == null) { var app = new OptimizerWpf.App(); app.InitializeComponent(); }
                    Application.Current!.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                    ThemeManager.LoadPersisted();
                    var dispatcher = Dispatcher.CurrentDispatcher;
                    SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
                    dispatcher.UnhandledException += (_, e) =>
                    {
                        errors.Enqueue($"{where}: {e.Exception.GetType().Name}: {e.Exception.Message}");
                        e.Handled = true;
                    };

                    watchdog = new Thread(() =>
                    {
                        var watch = new Stopwatch();
                        while (!Volatile.Read(ref stop))
                        {
                            var label = Volatile.Read(ref where);
                            watch.Restart();
                            var operation = dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => { }));
                            if (operation.Wait(TimeSpan.FromSeconds(30)) == DispatcherOperationStatus.Pending) operation.Abort();
                            if (watch.ElapsedMilliseconds >= StallMs) stalls.Enqueue((label, watch.ElapsedMilliseconds));
                            Thread.Sleep(15);
                        }
                    }) { IsBackground = true };
                    watchdog.Start();

                    window = new MainWindow { Width = 1400, Height = 850 };
                    window.Closing += (_, e) => e.Cancel = false;
                    window.Show();
                    Pump(5000);

                    foreach (var round in new[] { "first", "again" })
                        foreach (var tag in Tabs)
                            for (int i = 0; i < (TabLayout.SubPages(tag)?.Count ?? 1); i++)
                            {
                                Volatile.Write(ref where, $"{tag}#{i}/{round}");
                                window.SelectTab(tag + "#" + i);
                                Pump(round == "first" ? 5000 : 1200);
                            }

                    foreach (var tag in new[] { "Home", "Network", "Health" })
                    {
                        Volatile.Write(ref where, $"idle/{tag}");
                        window.SelectTab(tag + "#0");
                        Pump(5000);
                        using var process = Process.GetCurrentProcess();
                        var before = process.TotalProcessorTime;
                        var clock = Stopwatch.StartNew();
                        Pump(30000);
                        process.Refresh();
                        var percent = (process.TotalProcessorTime - before).TotalMilliseconds / clock.Elapsed.TotalMilliseconds * 100 / Environment.ProcessorCount;
                        cpu.Enqueue($"idle CPU on {tag}: {percent:0.00}% of the machine");
                    }

                    // Scrolling and resizing are where stutter is felt most.
                    foreach (var tag in Tabs)
                        for (int i = 0; i < (TabLayout.SubPages(tag)?.Count ?? 1); i++)
                        {
                            Volatile.Write(ref where, $"{tag}#{i}/open-before-scroll");
                            window.SelectTab(tag + "#" + i);
                            Pump(700);
                            Volatile.Write(ref where, $"{tag}#{i}/scroll");
                            foreach (var viewer in ScrollViewers(window).Where(v => v.ScrollableHeight > 0).ToList())
                            {
                                for (double at = 0; at <= viewer.ScrollableHeight; at += 120) { viewer.ScrollToVerticalOffset(at); Pump(16); }
                                viewer.ScrollToTop();
                            }
                        }

                    window.SelectTab("Home#0");
                    Pump(1000);
                    Volatile.Write(ref where, "resize");
                    for (int step = 0; step < 40; step++) { window.Width = 1000 + step % 20 * 30; window.Height = 700 + step % 10 * 20; Pump(50); }
                    window.Width = 1400; window.Height = 850;
                    Volatile.Write(ref where, "theme-toggle");
                    ThemeManager.ToggleLightDark(); Pump(2000);
                    ThemeManager.ToggleLightDark(); Pump(2000);
                    Volatile.Write(ref where, "language-switch");
                    var language = LanguageService.Current;
                    LanguageService.SetLanguage(language == "en" ? "el" : "en"); Pump(3000);
                    LanguageService.SetLanguage(language); Pump(3000);
                    Volatile.Write(ref where, "close");
                    Volatile.Write(ref stop, true);
                }
                catch (Exception ex) { error = ex; }
                finally
                {
                    Volatile.Write(ref stop, true);
                    try { window?.Close(); }
                    catch (Exception ex) { error ??= ex; }
                    Dispatcher.CurrentDispatcher.InvokeShutdown();
                    watchdog?.Join(TimeSpan.FromSeconds(2));
                }
            }) { IsBackground = true };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            bool finished = thread.Join(TimeSpan.FromMinutes(15));

            var report = new StringBuilder().AppendLine($"input delays of {StallMs} ms or more: {stalls.Count}");
            foreach (var group in stalls.GroupBy(s => s.Where).OrderByDescending(g => g.Max(s => s.Ms)))
                report.AppendLine($"  {group.Key}: worst {group.Max(s => s.Ms)} ms, {group.Count()} time(s), total {group.Sum(s => s.Ms)} ms");
            foreach (var line in cpu) report.AppendLine(line);
            report.AppendLine($"unhandled errors: {errors.Count}");
            foreach (var line in errors) report.AppendLine("  " + line);
            File.WriteAllText(Path.Combine(output, "ui-stall-report.txt"), report.ToString(), Encoding.UTF8);
            Console.WriteLine(report.ToString());

            Assert.True(finished, "stall probe timed out");
            if (error != null) throw new Exception("stall probe failed", error);
            Assert.Empty(errors);
        }

        private static System.Collections.Generic.IEnumerable<System.Windows.Controls.ScrollViewer> ScrollViewers(DependencyObject root)
        {
            if (root is UIElement { IsVisible: false }) yield break;
            if (root is System.Windows.Controls.ScrollViewer viewer) yield return viewer;
            for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++)
                foreach (var child in ScrollViewers(System.Windows.Media.VisualTreeHelper.GetChild(root, i)))
                    yield return child;
        }

        private static void Pump(int milliseconds)
        {
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(milliseconds) };
            timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
            timer.Start();
            Dispatcher.PushFrame(frame);
        }
    }
}
