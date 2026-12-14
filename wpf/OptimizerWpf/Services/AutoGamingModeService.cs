using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace OptimizerWpf.Services;

// Opt-in, existing five-second timer. No generic high-performance plan or
// reboot-required changes are made on behalf of a per-game saved profile.
public static class AutoGamingModeService
{
    private static DispatcherTimer? _timer;
    internal static bool IsRunning => _timer != null;
    private static string? _candidate, _active;
    private static readonly AutoGamingManualHandoff Handoff = new();
    private static int _stableTicks, _misses;
    private static readonly AutoGamingRecoveryState Recovery = new();
    private static bool _reportedFailure;
    private static long _lastProfileProbe;
    private static long _lastFailureAt;
    private static long _generation;
    private static bool _tickInFlight;

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll")] private static extern int GetWindowThreadProcessId(IntPtr hWnd, out int processId);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);
    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO { public int Size; public RECT Monitor, Work; public uint Flags; }

    internal static bool CoversMonitor(int left, int top, int right, int bottom,
        int monitorLeft, int monitorTop, int monitorRight, int monitorBottom) =>
        monitorRight > monitorLeft && monitorBottom > monitorTop &&
        left == monitorLeft && top == monitorTop && right == monitorRight && bottom == monitorBottom;

    public static void Start()
    {
        if (_timer != null || !AppSettingsService.Current.AutoGamingModeEnabled) return;
        _generation++;
        _candidate = _active = null;
        _stableTicks = _misses = 0;
        Recovery.Start();
        Handoff.Start(AutoGameProfileJournal.ManualEpoch);
        _reportedFailure = false;
        _lastProfileProbe = _lastFailureAt = 0;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        _timer.Tick += OnTick;
        _timer.Start();
    }

    public static void Stop()
    {
        _generation++;
        if (_timer != null) { _timer.Stop(); _timer.Tick -= OnTick; _timer = null; }
        // An interrupted session remains recoverable even after disable/exit.
        // Never start a retry timer for a disabled feature.
        try { Recovery.Stop(AutoGameProfileJournal.Restore); _active = null; }
        catch (Exception ex) { Report(ex); }
        _candidate = null;
        _stableTicks = _misses = 0;
    }

    private static void Report(Exception ex)
    {
        if (_reportedFailure) return;
        _reportedFailure = true;
        Trace.TraceWarning("Automatic gaming: " + ex.Message);
        StatusService.ReportBackgroundParts(UserError.StatusParts(ex));
    }

    internal static int NextStableTicks(string? previous, string? current, int ticks) =>
        current == null ? 0 : string.Equals(previous, current, StringComparison.Ordinal) ? Math.Min(2, ticks + 1) : 1;

    internal static bool ShouldRestoreActive(bool manualProfile, int misses) => manualProfile || misses >= 2;

    internal static bool IsCurrentProbe(long capturedGeneration, long currentGeneration, bool enabled,
        long capturedEpoch, long currentEpoch) =>
        capturedGeneration == currentGeneration && enabled && capturedEpoch == currentEpoch;

    private static bool CanContinue(long generation, long epoch) =>
        IsCurrentProbe(generation, _generation, _timer != null && AppSettingsService.Current.AutoGamingModeEnabled,
            epoch, AutoGameProfileJournal.ManualEpoch);

    private static async void OnTick(object? sender, EventArgs e)
    {
        if (!AppSettingsService.Current.AutoGamingModeEnabled) { Stop(); return; }
        if (_tickInFlight || _timer == null) return;
        if (_lastFailureAt != 0 && SharedTelemetryService.IsFresh(Environment.TickCount64, _lastFailureAt, 30000)) return;
        _tickInFlight = true;
        var generation = _generation;
        try
        {
            // Recover an interrupted automatic session before any new one.
            if (Recovery.RequiresRecovery)
            {
                using var lease = GearWinCore.TryEnterBackground(CoreWork.ProfileChange);
                if (lease == null) return;
                Recovery.Recover(AutoGameProfileJournal.Restore);
                _active = _candidate = null;
                _stableTicks = _misses = 0;
                _lastProfileProbe = 0;
            }
            var settings = AppSettingsService.Current;
            bool manual = settings.GamingModeActive || settings.OfficeModeActive;
            long manualEpoch = AutoGameProfileJournal.ManualEpoch;
            // Process.MainModule and executable identity may require native I/O.
            // Keep the tick admitted across the actual read, including disable/re-enable.
            var current = manual ? null : await Task.Run(ForegroundGame);
            if (!CanContinue(generation, manualEpoch)) return;
            settings = AppSettingsService.Current;
            if (manual != (settings.GamingModeActive || settings.OfficeModeActive)) return;
            string? identity = current?.Identity;
            if (Handoff.Observe(manualEpoch, _active ?? _candidate ?? identity))
            {
                _active = _candidate = null;
                _stableTicks = _misses = 0;
                _lastProfileProbe = 0;
            }
            if (Handoff.Suppress(identity)) return;
            if (_candidate != identity) _lastProfileProbe = 0;
            _stableTicks = NextStableTicks(_candidate, identity, _stableTicks);
            _candidate = identity;
            if (_active != null)
            {
                _misses = _active == identity ? 0 : Math.Min(2, _misses + 1);
                if (!ShouldRestoreActive(manual, _misses)) return;
                using var restoreLease = GearWinCore.TryEnterBackground(CoreWork.ProfileChange);
                if (restoreLease == null) return;
                AutoGameProfileJournal.Restore();
                _active = null;
                _reportedFailure = false;
                _misses = 0;
            }
            if (current == null || _stableTicks < 2) return;
            long now = Environment.TickCount64;
            if (_lastProfileProbe != 0 && SharedTelemetryService.IsFresh(now, _lastProfileProbe, 30000)) return;
            // Read protected profile before taking the thread-affine mutation lease.
            // Never await while holding a CoreProcessLease or the power lease.
            _lastProfileProbe = now;
            var path = current.Value.Path;
            var profile = await Task.Run(() => GameProfileService.Load(path));
            if (!CanContinue(generation, manualEpoch)) return;
            settings = AppSettingsService.Current;
            if (profile == null || settings.GamingModeActive || settings.OfficeModeActive) return;
            using var applyLease = GearWinCore.TryEnterBackground(CoreWork.ProfileChange);
            if (applyLease == null) { _lastProfileProbe = 0; return; }
            if (!CanContinue(generation, manualEpoch)) return;
            // A profile read can outlive a foreground change. Recheck PID, start time
            // and canonical executable before changing any global setting.
            var confirmed = ForegroundGame();
            if (confirmed == null || !string.Equals(confirmed.Value.Identity, identity, StringComparison.Ordinal) ||
                !settings.AutoGamingModeEnabled || settings.GamingModeActive || settings.OfficeModeActive)
            {
                _candidate = null;
                _stableTicks = 0;
                _lastProfileProbe = 0;
                return;
            }
            if (!AutoGameProfileJournal.Apply(confirmed.Value.Path, profile, manualEpoch)) return;
            _active = identity; // even a no-op remains stable until a different game
            _reportedFailure = false;
        }
        catch (Exception ex)
        {
            // Apply may have failed after writing a recovery journal. Reconcile
            // it before any further application, with the existing retry throttle.
            if (generation == _generation)
            {
                Recovery.RequireRecovery();
                _lastFailureAt = Environment.TickCount64;
                Report(ex);
            }
        }
        finally { _tickInFlight = false; }
    }

    private static (string Path, string Identity)? ForegroundGame()
    {
        try
        {
            var hwnd = GetForegroundWindow();
            if (hwnd == IntPtr.Zero || !GetWindowRect(hwnd, out var r)) return null;
            var monitor = MonitorFromWindow(hwnd, 0); // MONITOR_DEFAULTTONULL
            var info = new MONITORINFO { Size = Marshal.SizeOf<MONITORINFO>() };
            if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info) ||
                !CoversMonitor(r.Left, r.Top, r.Right, r.Bottom, info.Monitor.Left,
                    info.Monitor.Top, info.Monitor.Right, info.Monitor.Bottom)) return null;
            GetWindowThreadProcessId(hwnd, out int pid);
            using var process = Process.GetProcessById(pid);
            if (pid == Environment.ProcessId || process.ProcessName is "explorer" or "dwm" or "dotnet") return null;
            string? path = process.MainModule?.FileName;
            if (path == null) return null;
            // PID + start time prevents PID reuse; exact profile path prevents
            // another executable with a coincidentally similar file name.
            return (path, pid + ":" + process.StartTime.ToUniversalTime().Ticks + ":" + GameProfileService.Identity(path));
        }
        catch { return null; }
    }
}

// Dispatcher-owned state: failed recovery cannot mark the journal as reconciled.
// A started feature gets one stop-time recovery attempt even before its first tick.
internal sealed class AutoGamingRecoveryState
{
    internal bool RequiresRecovery { get; private set; } = true;
    internal bool StopRequired { get; private set; }

    internal void Start()
    {
        RequiresRecovery = true;
        StopRequired = true;
    }

    internal void RequireRecovery() => RequiresRecovery = true;

    internal void Recover(Action restore)
    {
        restore();
        RequiresRecovery = false;
    }

    internal void Stop(Action restore)
    {
        if (!StopRequired) return;
        restore();
        StopRequired = false;
        RequiresRecovery = true;
    }
}


// Pure dispatcher-owned handoff state. The explicit manual choice wins for
// the current foreground session; a different game may use its own profile.
internal sealed class AutoGamingManualHandoff
{
    private long _epoch;
    private string? _suppressed;
    internal void Start(long epoch) { _epoch = epoch; _suppressed = null; }
    internal bool Observe(long epoch, string? identity)
    {
        if (epoch == _epoch) return false;
        _epoch = epoch;
        _suppressed = identity;
        return true;
    }
    internal bool Suppress(string? identity)
    {
        if (_suppressed == null) return false;
        if (string.Equals(_suppressed, identity, StringComparison.Ordinal)) return true;
        _suppressed = null;
        return false;
    }
}
