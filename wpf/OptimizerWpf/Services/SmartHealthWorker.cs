using System;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace OptimizerWpf.Services;

// WMI's managed/native wrappers can retain handles until finalization even when
// the query, collection and rows are disposed. Keep recurring SMART observations
// outside the long-lived UI process. The existing physical identity and provider
// checks remain the sole source of health information.
internal static class SmartHealthWorker
{
    internal const string Mode = "--read-smart-health";
    internal const int Healthy = 20, Unhealthy = 21, Unknown = 22;
    private const int Invalid = 23;
    private static readonly TimeSpan WorkerDeadline = TimeSpan.FromSeconds(25);

    internal static string? ParseDrive(string[] args) =>
        args.Length == 2 && args[0] == Mode ? HomeDiskMetadataService.NormalizeDrive(args[1]) : null;

    internal static bool? Decode(int? code) => code switch
    {
        Healthy => true,
        Unhealthy => false,
        _ => null
    };

    internal static int Run(string[] args)
    {
        var drive = ParseDrive(args);
        if (drive == null) return Invalid;
        // A read-only process can be terminated safely even if a native provider hangs
        // or the parent application exits. No settings, files or disk state are changed.
        using var watchdog = new Timer(_ => Environment.Exit(Invalid), null, WorkerDeadline, Timeout.InfiniteTimeSpan);
        return DriveTypeService.GetSmartHealthy(drive) switch
        {
            true => Healthy,
            false => Unhealthy,
            _ => Unknown
        };
    }

    internal static bool? Read(string drive)
    {
        // Unit/UI tests use a shared in-process WPF host, not a real hardware scan.
        // The separate CI probe explicitly exercises ObserveExitCode and real WMI.
        if (Environment.GetEnvironmentVariable("GEARWIN_TEST_HOST") == "1") return null;
        // Only launch the installed sibling apphost, never an executable supplied
        // by user input, an environment variable or a PATH search.
        var app = Path.Combine(AppContext.BaseDirectory, "GearWin.exe");
        return Decode(ObserveExitCode(app, drive));
    }

    // The explicit apphost parameter also allows CI to exercise the exact worker
    // using the original build directory. It is not exposed as a command-line input.
    internal static int? ObserveExitCode(string apphost, string drive)
    {
        var key = HomeDiskMetadataService.NormalizeDrive(drive);
        if (key == null || !Path.IsPathFullyQualified(apphost) || !File.Exists(apphost)) return null;
        try
        {
            var start = new ProcessStartInfo(apphost)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = Path.GetDirectoryName(apphost)!
            };
            start.ArgumentList.Add(Mode);
            start.ArgumentList.Add(key);
            using var worker = Process.Start(start);
            if (worker == null) return null;
            if (worker.WaitForExit(30000)) return worker.ExitCode;
            try
            {
                if (!worker.HasExited) worker.Kill();
                worker.WaitForExit(5000);
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
            {
                Trace.TraceWarning("SMART worker termination: " + ex.GetType().Name);
            }
            return null;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException or InvalidOperationException)
        {
            Trace.TraceWarning("SMART worker unavailable: " + ex.GetType().Name);
            return null;
        }
    }
}
