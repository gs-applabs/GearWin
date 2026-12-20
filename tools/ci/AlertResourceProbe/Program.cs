using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using OptimizerWpf.Services;

// Disposable CI process only. Neither provider is disabled in the application.
// A short isolated observation cannot certify the five-hour acceptance budget.
internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true" ||
            args.Length != 3 || args[0] is not ("temperature" or "smart" or "baseline" or "isolated-smart"))
            return 2;
        var mode = args[0];
        var worker = typeof(DriveTypeService).Assembly.GetType("OptimizerWpf.Services.SmartHealthWorker")?
            .GetMethod("ObserveExitCode", BindingFlags.Static | BindingFlags.NonPublic);
        if (mode == "isolated-smart" && (worker == null || !File.Exists(args[2]))) return 4;
        var subscribe = typeof(SensorService).GetMethod("Subscribe", BindingFlags.Static | BindingFlags.NonPublic);
        if (mode == "temperature" && subscribe == null) return 3;
        using var output = new StreamWriter(args[1], append: false) { AutoFlush = true };
        using var process = Process.GetCurrentProcess();
        var clock = Stopwatch.StartNew();
        output.WriteLine("phase,iteration,elapsedMs,handles,privateBytes,threads,knownReadings");
        void Sample(string phase, int i, int known)
        {
            process.Refresh();
            output.WriteLine(FormattableString.Invariant(
                $"{phase},{i},{clock.ElapsedMilliseconds},{process.HandleCount},{process.PrivateMemorySize64},{process.Threads.Count},{known}"));
        }
        try
        {
            // Warm the sampling path without conflating it with the providers.
            Sample("warmup", -1, 0);
            Thread.Sleep(1500);
            Sample("baseline", -1, 0);
            // Exercise the real child startup with the inherited marker that
            // previously stranded GearWin.exe in the WPF test-host path.
            if (mode == "isolated-smart")
            {
                var old = Environment.GetEnvironmentVariable("GEARWIN_TEST_HOST");
                try
                {
                    Environment.SetEnvironmentVariable("GEARWIN_TEST_HOST", "1");
                    var drive = DriveInfo.GetDrives().First(d => d.DriveType == DriveType.Fixed && d.IsReady);
                    var code = worker!.Invoke(null, new object[] { args[2], drive.Name }) as int?;
                    if (code is not (20 or 21 or 22))
                        throw new InvalidOperationException("Inherited test-host marker blocked SMART worker.");
                    Console.WriteLine("DIAGNOSTIC inherited-test-host worker exited with valid health code.");
                }
                finally { Environment.SetEnvironmentVariable("GEARWIN_TEST_HOST", old); }
            }
            for (int i = 0; i < 18; i++)
            {
                int known = 0;
                Sample("before", i, 0);
                if (mode == "temperature")
                {
                    // Same outer demand and two temperature reads as AlertService.
                    // Reflection is confined to this unshipped, read-only CI diagnostic.
                    using (var demand = subscribe!.Invoke(null, null) as IDisposable)
                    {
                        if (demand == null) throw new InvalidOperationException("Sensor demand unavailable.");
                        if (SensorService.GetCpuTemperatureCelsius().HasValue) known++;
                        if (SensorService.GetGpuTemperatureCelsius().HasValue) known++;
                    }
                }
                else if (mode == "smart")
                {
                    foreach (var drive in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady))
                        if (DriveTypeService.GetSmartHealthy(drive.Name).HasValue) known++;
                }
                else if (mode == "isolated-smart")
                {
                    var drives = DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady).ToArray();
                    if (drives.Length == 0) throw new InvalidOperationException("No fixed drives for worker diagnostic.");
                    foreach (var drive in drives)
                    {
                        var code = worker!.Invoke(null, new object[] { args[2], drive.Name }) as int?;
                        if (code is not (20 or 21 or 22))
                            throw new InvalidOperationException("SMART worker did not return a valid observation.");
                        if (code != 22) known++;
                    }
                }
                Sample("immediate", i, known);
                // Allow the existing idle-release worker to run. This does not
                // prove all native providers completed deferred release.
                Thread.Sleep(1500);
                Sample("settled", i, known);
            }
            if (mode == "temperature") SensorService.Close();
            Sample("closed", 18, 0);
            // Diagnostic comparison only: never force collection in the endurance
            // measurement or in the production process to hide growth.
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            Sample("after-finalizers", 18, 0);
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("Provider diagnostic failed: " + ex.GetType().Name);
            return 1;
        }
        finally
        {
            if (mode == "temperature") SensorService.Close();
        }
    }
}
