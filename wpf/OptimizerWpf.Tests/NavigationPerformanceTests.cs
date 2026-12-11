using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using OptimizerWpf.Services;
using OptimizerWpf.Views;

namespace OptimizerWpf.Tests;

public class NavigationPerformanceTests
{
    private sealed record Visit(int Round, string Route, double Milliseconds, double SelectionMs, double LayoutMs, double IdleMs);
    private sealed record Resources(int Round, long PrivateBytes, long WorkingSetBytes,
        int Handles, int Threads, double CpuMilliseconds, double ElapsedMilliseconds, long ManagedBytes);

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static (string Type, WeakReference View)? ObserveCurrentView(MainWindow window)
        => (window.FindName("ContentHost") as ContentControl)?.Content is UserControl view ? (view.GetType().Name, new WeakReference(view)) : null;

    [Fact]
    public void MeasureNavigationAndResources()
    {
        var output = Environment.GetEnvironmentVariable("GEARWIN_NAV_PERF");
        if (string.IsNullOrWhiteSpace(output)) return; // independent opt-in CI invocation
        Assert.Equal("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        var visits = new List<Visit>();
        var resources = new List<Resources>();
        var retired = new List<(string Route, string Type, WeakReference View)>();
        object? retention = null;
        Exception? error = null;
        var thread = new Thread(() =>
        {
            MainWindow? window = null;
            try
            {
                if (Application.Current == null) { var app = new App(); app.InitializeComponent(); }
                Application.Current!.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                ThemeManager.LoadPersisted();
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
                window = new MainWindow { Width = 1200, Height = 800 };
                window.Closing += (_, e) => e.Cancel = false;
                window.Show();
                window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                var routes = NavItems.All.SelectMany(n => Enumerable.Range(0,
                    TabLayout.IsComposite(n.Tag) ? TabLayout.SubPages(n.Tag)!.Count : 1)
                    .Select(i => n.Tag + "#" + i)).ToArray();
                if (routes.Length == 0) throw new InvalidOperationException("No routes");
                using var process = Process.GetCurrentProcess();
                var clock = Stopwatch.StartNew();
                // Round 0 warms the actual views. Subsequent rounds measure
                // route selection, layout and queued idle callbacks (not scan completion).
                string previousRoute = "Home#0";
                for (int round = 0; round < 4; round++)
                {
                    foreach (var route in routes)
                    {
                        // Observe displaced whole views without keeping them alive.
                        // Same-root composite page changes reuse their owner.
                        if (previousRoute.Split('#')[0] != route.Split('#')[0] &&
                            ObserveCurrentView(window) is { } weak)
                            retired.Add((previousRoute, weak.Type, weak.View));
                        var elapsed = Stopwatch.StartNew();
                        window.SelectTab(route);
                        double selected = elapsed.Elapsed.TotalMilliseconds;
                        window.UpdateLayout();
                        double laidOut = elapsed.Elapsed.TotalMilliseconds;
                        window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                        elapsed.Stop();
                        if (window.FindName("ContentHost") is not ContentControl { Content: not null and not PlaceholderView } host)
                            throw new InvalidOperationException("Missing route " + route);
                        if (host.Content is CompositeTabView page &&
                            page.TabTag + "#" + page.CurrentPage != route)
                            throw new InvalidOperationException("Wrong route " + route);
                        previousRoute = route;
                        visits.Add(new Visit(round, route, elapsed.Elapsed.TotalMilliseconds, selected,
                            laidOut - selected, elapsed.Elapsed.TotalMilliseconds - laidOut));
                    }
                    process.Refresh();
                    resources.Add(new Resources(round, process.PrivateMemorySize64, process.WorkingSet64,
                        process.HandleCount, process.Threads.Count, process.TotalProcessorTime.TotalMilliseconds,
                        clock.Elapsed.TotalMilliseconds, GC.GetTotalMemory(false)));
                }
                // Outside the timed rounds: diagnostic only. Outstanding native reads,
                // WPF infrastructure and caches may legitimately delay collection.
                window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
                process.Refresh();
                var immediate = SnapshotRetention();
                // Give cancellation continuations, layout and outstanding short reads a
                // bounded chance to settle, outside all timed navigation measurements.
                var frame = new DispatcherFrame();
                var settle = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(2) };
                settle.Tick += (_, _) => { settle.Stop(); frame.Continue = false; };
                settle.Start();
                try { Dispatcher.PushFrame(frame); }
                finally { settle.Stop(); }
                window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
                retention = new { immediate, settled = SnapshotRetention(), settleMilliseconds = 2000 };
                // Opt-in dump handshake, outside timed rounds. Do not retain retired views.
                var rootProbe = Environment.GetEnvironmentVariable("GEARWIN_GC_ROOT_PROBE");
                if (!string.IsNullOrEmpty(rootProbe))
                {
                    Directory.CreateDirectory(rootProbe);
                    var temporaryReady = Path.Combine(rootProbe, "ready.tmp");
                    File.WriteAllText(temporaryReady, Environment.ProcessId.ToString());
                    File.Move(temporaryReady, Path.Combine(rootProbe, "ready.txt"));
                    var deadline = Stopwatch.StartNew();
                    while (!File.Exists(Path.Combine(rootProbe, "release.txt")) && deadline.Elapsed < TimeSpan.FromMinutes(3))
                        Thread.Sleep(100);
                    if (!File.Exists(Path.Combine(rootProbe, "release.txt")))
                        throw new TimeoutException("GC root collection did not release the diagnostic host.");
                }

                object SnapshotRetention()
                {
                    process.Refresh();
                    return new
                    {
                        displacedViews = retired.Count,
                        stillAlive = retired.Count(x => x.View.IsAlive),
                        byRoute = retired.GroupBy(x => new { x.Route, x.Type }).Select(g => new
                            { route = g.Key.Route, viewType = g.Key.Type, displaced = g.Count(), stillAlive = g.Count(x => x.View.IsAlive) }).ToArray(),
                        managedBytesAfterGc = GC.GetTotalMemory(false),
                        privateBytesAfterGc = process.PrivateMemorySize64,
                        handlesAfterGc = process.HandleCount
                    };
                }
            }
            catch (Exception ex) { error = ex; }
            finally
            {
                try { window?.Close(); }
                catch (Exception ex) { error ??= ex; }
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error != null) throw new InvalidOperationException("Navigation measurement failed", error);
        var measured = visits.Where(v => v.Round > 0).Select(v => v.Milliseconds).OrderBy(v => v).ToArray();
        Assert.NotEmpty(measured);
        Assert.Equal(4, resources.Count);
        Assert.Equal(visits.Count(v => v.Round == 0) * 3, measured.Length);
        double Percentile(double p) => measured[Math.Clamp((int)Math.Ceiling(p * measured.Length) - 1, 0, measured.Length - 1)];
        var report = new
        {
            commit = Environment.GetEnvironmentVariable("GITHUB_SHA"),
            runId = Environment.GetEnvironmentVariable("GITHUB_RUN_ID"),
            measuredVisits = measured.Length, warmupVisits = visits.Count(v => v.Round == 0),
            medianMs = Percentile(0.5), p95Ms = Percentile(0.95), maxMs = measured[^1],
            processorCount = Environment.ProcessorCount,
            routes = visits.Where(v => v.Round > 0).GroupBy(v => v.Route).Select(g =>
            {
                var samples = g.Select(v => v.Milliseconds).OrderBy(v => v).ToArray();
                double Median(IEnumerable<double> values)
                {
                    var ordered = values.OrderBy(v => v).ToArray();
                    return ordered[ordered.Length / 2];
                }
                return new { route = g.Key, samples = samples.Length, medianMs = samples[samples.Length / 2], maxMs = samples[^1],
                    selectionMedianMs = Median(g.Select(v => v.SelectionMs)),
                    layoutMedianMs = Median(g.Select(v => v.LayoutMs)),
                    idleMedianMs = Median(g.Select(v => v.IdleMs)) };
            }).OrderByDescending(g => g.medianMs).ToArray(),
            resourceDeltaAfterWarmup = new
            {
                privateBytes = resources[^1].PrivateBytes - resources[0].PrivateBytes,
                handles = resources[^1].Handles - resources[0].Handles,
                threads = resources[^1].Threads - resources[0].Threads,
                managedBytes = resources[^1].ManagedBytes - resources[0].ManagedBytes,
                cpuMachinePercent = 100 * (resources[^1].CpuMilliseconds - resources[0].CpuMilliseconds) /
                    Math.Max(1, resources[^1].ElapsedMilliseconds - resources[0].ElapsedMilliseconds) / Environment.ProcessorCount
            },
            resources, visits, retention,
            note = "WPF test host; no forced GC during measured rounds. Separate post-round retention probe forces GC, not production behavior. Not installed-app idle or physical GPU measurement."
        };
        File.WriteAllText(output, System.Text.Json.JsonSerializer.Serialize(report,
            new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
    }
}
