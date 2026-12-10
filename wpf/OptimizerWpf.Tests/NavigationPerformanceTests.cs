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

    [Fact]
    public void MeasureNavigationAndResources()
    {
        var output = Environment.GetEnvironmentVariable("GEARWIN_NAV_PERF");
        if (string.IsNullOrWhiteSpace(output)) return; // independent opt-in CI invocation
        Assert.Equal("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        var visits = new List<Visit>();
        var resources = new List<Resources>();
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
                for (int round = 0; round < 4; round++)
                {
                    foreach (var route in routes)
                    {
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
                        visits.Add(new Visit(round, route, elapsed.Elapsed.TotalMilliseconds, selected,
                            laidOut - selected, elapsed.Elapsed.TotalMilliseconds - laidOut));
                    }
                    process.Refresh();
                    resources.Add(new Resources(round, process.PrivateMemorySize64, process.WorkingSet64,
                        process.HandleCount, process.Threads.Count, process.TotalProcessorTime.TotalMilliseconds,
                        clock.Elapsed.TotalMilliseconds, GC.GetTotalMemory(false)));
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
            resources, visits,
            note = "WPF test host, including test harness and active background reads; no forced GC; not installed-app idle or physical GPU measurement."
        };
        File.WriteAllText(output, System.Text.Json.JsonSerializer.Serialize(report,
            new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
    }
}
