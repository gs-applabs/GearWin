using System;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Diagnostics.Tracing.Session;

namespace OptimizerWpf.Services
{
    // Existing foreground widget ETW owner. Counts only observed ordinary
    // DXGI Present_Start calls and measures timestamp intervals for one
    // unambiguous swap chain. Not displayed frames, latency or verified FPS.
    public static class GameOverlayService
    {
        private const string DxgiProviderName = "Microsoft-Windows-DXGI";
        private const string SessionName = "OptimizerWpf-DxgiFps";

        private static TraceEventSession? _session;
        private static Thread? _thread;
        private static int _targetPid;
        private sealed class FrameWindow
        {
            internal readonly GamePresentWindow Observations = new();
            internal long Started = Environment.TickCount64;
        }
        private static FrameWindow? _frames;
        private static readonly object Lock = new();

        // One worker owns native transitions. Replace desired demand rather
        // than queueing a task per tick; never hold RequestGate during native I/O.
        private static readonly object RequestGate = new();
        private static int? _desiredPid;
        private static long _requestRevision;
        private static bool _workerActive;
        private static volatile bool _shutdown;

        internal static void RequestTarget(int? pid)
        {
            lock (RequestGate)
            {
                if (_shutdown) return;
                _desiredPid = pid;
                _requestRevision++;
                if (_workerActive) return;
                _workerActive = true;
                _ = System.Threading.Tasks.Task.Run(ApplyRequestedTarget);
            }
        }

        private static void ApplyRequestedTarget()
        {
            while (true)
            {
                int? pid;
                long revision;
                lock (RequestGate) { pid = _desiredPid; revision = _requestRevision; }
                try
                {
                    if (pid is int target) Start(target);
                    else Stop();
                }
                catch (Exception ex) { System.Diagnostics.Trace.TraceWarning("ETW transition: " + ex.GetType().Name); }
                lock (RequestGate)
                {
                    if (revision != _requestRevision) continue;
                    _workerActive = false;
                    return;
                }
            }
        }

        private static volatile bool _isRunning;
        public static bool IsRunning { get => _isRunning; private set => _isRunning = value; }
        public static string? LastError { get; private set; }
        public static int? LastFps { get; private set; }
        private static GamePresentWindow.Observation? _lastPresent;

        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
        [DllImport("user32.dll")] private static extern int GetWindowThreadProcessId(IntPtr hWnd, out int processId);
        [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);
        [DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);
        private struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)]
        private struct MONITORINFO { public int cbSize; public RECT rcMonitor; public RECT rcWork; public uint dwFlags; }
        private const uint MONITOR_DEFAULTTONEAREST = 2;

        // ΔΙΟΡΘΩΣΗ (bug εντοπίστηκε - χρήστης ανέφερε: "εξακολουθεί να μην εμφανίζεται ο μετρητής των
        // FPS") - GetSystemMetrics(SM_CXSCREEN/SM_CYSCREEN) επιστρέφει ΠΑΝΤΑ την ανάλυση της ΚΥΡΙΑΣ
        // οθόνης, ΟΧΙ της οθόνης όπου βρίσκεται πραγματικά το παράθυρο. Σε setup πολλαπλών οθονών όπου
        // το παιχνίδι τρέχει fullscreen σε ΔΕΥΤΕΡΕΥΟΥΣΑ οθόνη με διαφορετική ανάλυση από την κύρια, η
        // σύγκριση απέτυχε ΠΑΝΤΑ (ψευδώς αρνητικό) - ο εντοπισμός fullscreen δεν πυροδοτούνταν ΠΟΤΕ σε
        // τέτοιο setup, όσο "σωστό" fullscreen κι αν ήταν το παιχνίδι. MonitorFromWindow+GetMonitorInfo
        // παίρνει τα όρια της ΣΥΓΚΕΚΡΙΜΕΝΗΣ οθόνης που περιέχει το παράθυρο - λειτουργεί σωστά σε
        // οποιαδήποτε οθόνη/ανάλυση.
        //
        // Ίδιο heuristic (exclusive/borderless fullscreen = παράθυρο == όρια οθόνης) με το
        // AutoGamingModeService - ΣΚΟΠΙΜΑ διπλότυπο μικρό P/Invoke block αντί για κοινόχρηστο service,
        // ώστε η αλλαγή εδώ να μη ρισκάρει το ήδη δουλεμένο/σταθερό AutoGamingModeService.
        public static (int Pid, string Name)? GetForegroundFullscreenProcess()
        {
            try
            {
                var hwnd = GetForegroundWindow();
                if (hwnd == IntPtr.Zero || !GetWindowRect(hwnd, out var r)) return null;
                var w = r.Right - r.Left; var h = r.Bottom - r.Top;

                var hMonitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
                var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
                if (!GetMonitorInfo(hMonitor, ref mi)) return null;
                var monW = mi.rcMonitor.Right - mi.rcMonitor.Left;
                var monH = mi.rcMonitor.Bottom - mi.rcMonitor.Top;
                if (w != monW || h != monH) return null;

                GetWindowThreadProcessId(hwnd, out var pid);
                using var proc = System.Diagnostics.Process.GetProcessById(pid);
                if (proc.ProcessName is "explorer" or "dwm" or "GearWin" or "dotnet") return null;
                return (pid, proc.ProcessName);
            }
            catch { return null; }
        }

        public static bool Start(int targetPid)
        {
            lock (Lock)
            {
                if (_shutdown) return false;
                if (IsRunning && _targetPid == targetPid) return true;
                if (IsRunning) StopInternal();

                _targetPid = targetPid;
                var frames = new FrameWindow();
                _frames = frames;
                LastFps = null;
                _lastPresent = null;

                try
                {
                    // Do not stop a session that could be owned by another process.
                    var session = new TraceEventSession(SessionName, TraceEventSessionOptions.Create | TraceEventSessionOptions.NoRestartOnCreate) { StopOnDispose = true };
                    _session = session;
                    session.EnableProvider(DxgiProviderName);
                    session.Source.Dynamic.All += data => OnEvent(data, targetPid, frames);

                    _session = session;
                    _thread = new Thread(() =>
                    {
                        string? error = null;
                        try { session.Source.Process(); } catch (Exception ex) { error = ex.Message; }
                        finally
                        {
                            ThreadPool.QueueUserWorkItem(_ =>
                            {
                                lock (Lock)
                                {
                                    if (!ReferenceEquals(_session, session)) return;
                                    LastError = error ?? "Trace session ended.";
                                    StopInternal();
                                }
                            });
                        }
                    })
                    {
                        IsBackground = true,
                        Name = "GameOverlayDxgiEtw",
                    };
                    IsRunning = true;
                    LastError = null;
                    _thread.Start();
                    return true;
                }
                catch (Exception ex)
                {
                    LastError = ex.Message;
                    StopInternal();
                    return false;
                }
            }
        }

        private static void OnEvent(Microsoft.Diagnostics.Tracing.TraceEvent data, int targetPid, FrameWindow frames)
        {
            if (data.ProcessID != targetPid || !string.Equals(data.ProviderName, DxgiProviderName, StringComparison.OrdinalIgnoreCase)) return;
            int id = (int)data.ID;
            if (id == 55) { frames.Observations.Invalidate(); return; } // separate MPO stream
            if (id != 42) return; // never count stop/other Present-named events
            try
            {
                if (data.Version != 0 ||
                    !GamePresentWindow.TryUnsigned(data.PayloadByName("Flags"), out ulong flags) || flags > uint.MaxValue ||
                    !GamePresentWindow.TryUnsigned(data.PayloadByName("pIDXGISwapChain"), out ulong chain))
                { frames.Observations.Invalidate(); return; }
                frames.Observations.Record(chain, (uint)flags, data.TimeStampRelativeMSec);
            }
            catch { frames.Observations.Invalidate(); }
        }

        // Compatibility API: this has always been an observed event rate,
        // never a verified displayed-frame count.
        public static int? SampleFps() => SampleFps(null);
        internal static int? SampleFps(int? expectedPid) => SamplePresent(expectedPid)?.Rate;

        internal static GamePresentWindow.Observation? SamplePresent(int? expectedPid)
        {
            // Never wait on EnableProvider/Dispose from a dispatcher tick.
            if (!Monitor.TryEnter(Lock)) return null;
            try
            {
                if (!IsRunning || _frames is not { } frames ||
                    (expectedPid.HasValue && expectedPid.Value != _targetPid)) return null;
                var now = Environment.TickCount64;
                var elapsed = now - frames.Started;
                if (elapsed < 500) return _lastPresent;
                if (!frames.Observations.TryTake(elapsed, out var observation)) return null;
                frames.Started = now;
                _lastPresent = observation;
                LastFps = observation?.Rate;
                return observation;
            }
            finally { Monitor.Exit(Lock); }
        }

        internal static int? Rate(long count, long elapsedMs)
        {
            if (count <= 0 || elapsedMs <= 0) return null;
            double rate = count * 1000.0 / elapsedMs;
            return rate <= int.MaxValue ? (int)Math.Round(rate) : null;
        }

        public static void Stop()
        {
            lock (Lock) { StopInternal(); }
        }

        // Final process exit is the sole synchronous teardown boundary. Prevent
        // queued start requests from resurrecting an ETW session after shutdown.
        internal static void Shutdown()
        {
            lock (RequestGate) { _shutdown = true; _desiredPid = null; _requestRevision++; }
            Stop();
        }

        private static void StopInternal()
        {
            try { _session?.Dispose(); } catch { }
            _session = null;
            _thread = null;
            _frames = null;
            IsRunning = false;
            LastFps = null;
            _lastPresent = null;
        }
    }
}
