using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace OptimizerWpf.Services;

// The existing PerformanceProfileService remains the only adaptive governor.
// This coordinator has no timer, polling thread, or persistent activity log.
// Leases are acquired at service boundaries, never recursively inside a lease.
internal enum CoreWork { CleanupScan, Cleanup, Memory, Repair, UpdateScan, Backup, Registry, HardwareScan, HealthScan, SoftwareChange, ProfileChange, NetworkChange, StartupChange, Diagnostics, Benchmark, FileProtection, TransferScan, TweakChange, SystemSnapshot, ProcessSnapshot }
internal enum CorePriority { Background, User }

internal sealed class OperationCoordinator
{
    private sealed class Request
    {
        internal readonly CoreWork Kind;
        internal readonly CorePriority Priority;
        internal readonly string Origin;
        internal readonly long EnqueuedAt = Environment.TickCount64;
        internal long AdmittedAt;
        internal readonly TaskCompletionSource<IDisposable> Completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal Request(CoreWork kind, CorePriority priority, string origin = "") { Kind = kind; Priority = priority; Origin = origin; }
    }

    private sealed class Lease : IDisposable
    {
        private OperationCoordinator? _owner;
        private readonly Request _request;
        internal Lease(OperationCoordinator owner, Request request) { _owner = owner; _request = request; }
        public void Dispose() => Interlocked.Exchange(ref _owner, null)?.Release(_request);
    }

    private readonly object _gate = new();
    private readonly List<Request> _active = new();
    private readonly List<Request> _pending = new();
    private readonly Func<int> _capacity;
    private const int MaxPending = 32;
    // Optional queued work must never occupy all admission slots reserved for user actions.
    internal const int MaxPendingBackground = 8;
    private bool _stopping;
    private long _softwareEpoch;
    internal long SoftwareEpoch => Interlocked.Read(ref _softwareEpoch);
    internal OperationCoordinator(Func<int> capacity) => _capacity = capacity;

    internal static bool IsHeavyMutation(CoreWork kind) => kind is CoreWork.Cleanup or CoreWork.Memory or CoreWork.Repair or CoreWork.Backup or CoreWork.Registry or CoreWork.SoftwareChange or CoreWork.ProfileChange or CoreWork.NetworkChange or CoreWork.StartupChange or CoreWork.Benchmark or CoreWork.FileProtection or CoreWork.TweakChange;

    // These domains only observe running processes or hardware metadata.
    // Generic Diagnostics can traverse files and is NOT a lightweight snapshot.
    internal static bool IsSnapshot(CoreWork kind) =>
        kind is CoreWork.HardwareScan or CoreWork.SystemSnapshot or CoreWork.ProcessSnapshot;

    internal static bool Conflicts(CoreWork a, CoreWork b)
    {
        if (a == b) return true;
        // Benchmark integrity requires quiet disk activity, including hardware inventory.
        if (a == CoreWork.Benchmark || b == CoreWork.Benchmark)
            return a != CoreWork.ProcessSnapshot && b != CoreWork.ProcessSnapshot;
        if (IsSnapshot(a) || IsSnapshot(b)) return false;
        // Keep unknown mutation scopes conservative until resource identities are known.
        return IsHeavyMutation(a) || IsHeavyMutation(b);
    }

    private bool HasCapacity(CoreWork kind, CorePriority priority)
    {
        int automatic = Math.Clamp(_capacity(), 1, 3);
        if (IsSnapshot(kind))
        {
            // Reserve a small independent read-only lane; a user must be able to
            // inspect progress and processes even during a lengthy mutation.
            int snapshots = _active.Count(r => IsSnapshot(r.Kind));
            return snapshots < (priority == CorePriority.User ? 2 : 1);
        }
        int regular = _active.Count(r => !IsSnapshot(r.Kind));
        // Explicit compatible user tools may coexist even in Low tier.
        // Adaptive budget throttles optional work; never revoke running leases.
        int limit = priority == CorePriority.User ? Math.Max(2, automatic) : automatic;
        return regular < limit;
    }

    internal bool HasHeavyWork { get { lock (_gate) return _active.Any(r => IsHeavyMutation(r.Kind)); } }
    internal int ActiveCount { get { lock (_gate) return _active.Count; } }
    internal int PendingCount { get { lock (_gate) return _pending.Count; } }

    internal string DiagnosticState()
    {
        if (!Monitor.TryEnter(_gate, TimeSpan.FromMilliseconds(100))) return "Coordinator gate busy.";
        try
        {
            long now = Environment.TickCount64;
            return "Active: [" + string.Join(", ", _active.Select(r => $"{r.Kind}/{r.Priority} {r.Origin} ({now - r.AdmittedAt}ms)")) +
                "]; Pending: [" + string.Join(", ", _pending.Select(r => $"{r.Kind}/{r.Priority} {r.Origin} ({now - r.EnqueuedAt}ms)")) +
                "]; Stopping: " + _stopping;
        }
        finally { Monitor.Exit(_gate); }
    }

    internal Task<IDisposable> AcquireAsync(CoreWork kind, CorePriority priority, CancellationToken ct = default, string origin = "")
    {
        if (ct.IsCancellationRequested) return Task.FromCanceled<IDisposable>(ct);
        var request = new Request(kind, priority, origin);
        lock (_gate)
        {
            if (_stopping) return Task.FromCanceled<IDisposable>(new CancellationToken(true));
            if (_pending.Count >= MaxPending)
                return Task.FromException<IDisposable>(new InvalidOperationException("Maintenance queue is full."));
            if (priority == CorePriority.Background && _pending.Count(p => p.Priority == CorePriority.Background) >= MaxPendingBackground)
                return Task.FromException<IDisposable>(new InvalidOperationException("Background maintenance queue is full."));
            _pending.Add(request);
            Dispatch();
        }
        // No cancellation registration or extra async continuation when there
        // is no cancellable token. The task itself represents admission, not
        // a thread-pool continuation scheduled after admission.
        return ct.CanBeCanceled ? AwaitCancellable(request, ct) : request.Completion.Task;
    }

    private async Task<IDisposable> AwaitCancellable(Request request, CancellationToken ct)
    {
        using var registration = ct.Register(() =>
        {
            lock (_gate)
            {
                if (_pending.Remove(request))
                {
                    request.Completion.TrySetCanceled(ct);
                    Dispatch();
                }
            }
        });
        var lease = await request.Completion.Task.ConfigureAwait(false);
        if (ct.IsCancellationRequested)
        {
            lease.Dispose();
            ct.ThrowIfCancellationRequested();
        }
        return lease;
    }

    // Optional periodic work must not accumulate queued requests or delay the user.
    internal IDisposable? TryAcquireBackground(CoreWork kind)
    {
        lock (_gate)
        {
            if (_stopping || !HasCapacity(kind, CorePriority.Background) ||
                _active.Any(a => Conflicts(a.Kind, kind)) ||
                _pending.Any(p => p.Priority == CorePriority.User || Conflicts(p.Kind, kind))) return null;
            var request = new Request(kind, CorePriority.Background);
            request.AdmittedAt = Environment.TickCount64;
            _active.Add(request);
            return new Lease(this, request);
        }
    }

    private void Release(Request request)
    {
        lock (_gate)
        {
            if (_active.Remove(request) && request.Kind == CoreWork.SoftwareChange)
                Interlocked.Increment(ref _softwareEpoch);
            Dispatch();
        }
    }

    internal void PolicyChanged() { lock (_gate) Dispatch(); }

    internal bool TryStopWhenSafe()
    {
        lock (_gate)
        {
            if (_active.Any(r => IsHeavyMutation(r.Kind))) return false;
            StopAccepting();
            return true;
        }
    }

    // Reserve admission before starting an installer. A failed launch restores
    // normal admission without cancelling any queued work.
    internal bool TryLaunchAndStop(Action launch)
    {
        ArgumentNullException.ThrowIfNull(launch);
        lock (_gate)
        {
            if (_stopping || _active.Any(r => IsHeavyMutation(r.Kind))) return false;
            _stopping = true;
            try { launch(); }
            catch
            {
                _stopping = false;
                Dispatch();
                throw;
            }
            StopAccepting();
            return true;
        }
    }

    internal void StopAccepting()
    {
        lock (_gate)
        {
            _stopping = true;
            foreach (var request in _pending) request.Completion.TrySetCanceled();
            _pending.Clear();
            // Never terminate an already running Windows repair or backup.
        }
    }

    // User work wins over queued background work; running work is never interrupted.
    // Do not jump ahead of a blocked user request with conflicting background work.
    private void Dispatch()
    {
        if (_stopping) return;
        while (true)
        {
            var next = _pending.FirstOrDefault(r => r.Priority == CorePriority.User &&
                HasCapacity(r.Kind, r.Priority) && !_active.Any(a => Conflicts(a.Kind, r.Kind)) &&
                !_pending.TakeWhile(p => !ReferenceEquals(p, r)).Any(p =>
                    p.Priority == CorePriority.User && Conflicts(p.Kind, r.Kind)));
            next ??= _pending.FirstOrDefault(r => r.Priority == CorePriority.Background &&
                HasCapacity(r.Kind, r.Priority) && !_active.Any(a => Conflicts(a.Kind, r.Kind)) &&
                !_pending.Any(p => p.Priority == CorePriority.User &&
                    (Conflicts(p.Kind, r.Kind) || IsSnapshot(p.Kind) == IsSnapshot(r.Kind))));
            if (next == null) return;
            _pending.Remove(next);
            next.AdmittedAt = Environment.TickCount64;
            _active.Add(next);
            next.Completion.TrySetResult(new Lease(this, next));
        }
    }
}

internal static class GearWinCore
{
    private static readonly OperationCoordinator Coordinator = new(() => PerformanceProfileService.Current.MaxParallelScans);

    static GearWinCore() => PerformanceProfileService.Changed += Coordinator.PolicyChanged;

    internal static long SoftwareEpoch => Coordinator.SoftwareEpoch;
    internal static string DiagnosticState() => Coordinator.DiagnosticState();
    internal static void Stop() => Coordinator.StopAccepting();
    private sealed class CombinedLease : IDisposable
    {
        private IDisposable? _local;
        private IDisposable? _process;
        internal CombinedLease(IDisposable local, IDisposable process) { _local = local; _process = process; }
        public void Dispose()
        {
            try { Interlocked.Exchange(ref _process, null)?.Dispose(); }
            finally { Interlocked.Exchange(ref _local, null)?.Dispose(); }
        }
    }

    // Synchronous optional callback only (auto Gaming Mode). Never await while holding it.
    internal static IDisposable? TryEnterBackground(CoreWork kind)
    {
        var local = Coordinator.TryAcquireBackground(kind);
        if (local == null || !OperationCoordinator.IsHeavyMutation(kind)) return local;
        try
        {
            var process = CoreProcessLease.TryAcquire(CoreProcessLease.Name);
            if (process != null) return new CombinedLease(local, process);
        }
        catch (Exception ex) { System.Diagnostics.Trace.TraceError(ex.Message); }
        local.Dispose();
        return null;
    }

    private static string WorkLabel(CoreWork kind) => kind switch
    {
        CoreWork.CleanupScan => LanguageService.T("Core_CleanupScan"),
        CoreWork.Cleanup => LanguageService.T("Core_Cleanup"),
        CoreWork.Memory => LanguageService.T("Core_Memory"),
        CoreWork.Repair => LanguageService.T("Core_Repair"),
        CoreWork.UpdateScan => LanguageService.T("Core_UpdateScan"),
        CoreWork.Backup => LanguageService.T("Core_Backup"),
        CoreWork.Registry => LanguageService.T("Core_Registry"),
        CoreWork.HealthScan => LanguageService.T("Core_HealthScan"),
        CoreWork.SoftwareChange => LanguageService.T("Core_SoftwareChange"),
        CoreWork.ProfileChange => LanguageService.T("Core_ProfileChange"),
        CoreWork.NetworkChange => LanguageService.T("Core_NetworkChange"),
        CoreWork.StartupChange => LanguageService.T("Core_StartupChange"),
        CoreWork.Diagnostics => LanguageService.T("Core_Diagnostics"),
        CoreWork.SystemSnapshot => LanguageService.T("Core_SystemSnapshot"),
        CoreWork.ProcessSnapshot => LanguageService.T("Core_ProcessSnapshot"),
        CoreWork.Benchmark => LanguageService.T("Core_Benchmark"),
        CoreWork.FileProtection => LanguageService.T("Core_FileProtection"),
        CoreWork.TransferScan => LanguageService.T("Core_TransferScan"),
        CoreWork.TweakChange => LanguageService.T("Core_TweakChange"),
        _ => LanguageService.T("Core_HardwareCheck")
    };

    // Nested read leases can be started by view reconstruction; user actions
    // retain their explicit view scopes. Scheduling priority itself is unchanged.
    internal static bool IsBackgroundStatus(CoreWork kind, CorePriority priority) =>
        priority == CorePriority.Background || OperationCoordinator.IsSnapshot(kind) || kind == CoreWork.HealthScan;

    // Track pending and running work from admission to disposal, including exceptions.
    internal static async Task<IDisposable> EnterAsync(CoreWork kind, CorePriority priority = CorePriority.User, CancellationToken ct = default,
        [System.Runtime.CompilerServices.CallerMemberName] string origin = "")
    {
        var status = StatusService.BeginLocalizedScope(() => string.Format(LanguageService.T("Core_WaitingStatus"), WorkLabel(kind)), background: IsBackgroundStatus(kind, priority));
        IDisposable? local = null, process = null;
        try
        {
            local = await Coordinator.AcquireAsync(kind, priority, ct, origin).ConfigureAwait(false);
            if (OperationCoordinator.IsHeavyMutation(kind))
            {
                process = await CoreProcessLease.AcquireAsync(CoreProcessLease.Name, TimeSpan.FromSeconds(30), ct).ConfigureAwait(false);
            }
            ct.ThrowIfCancellationRequested();
            status.UpdateLocalized(() => string.Format(LanguageService.T("Core_RunningStatus"), WorkLabel(kind)));
            var work = process == null ? local : new CombinedLease(local, process);
            return new CombinedLease(status, work);
        }
        catch
        {
            try { process?.Dispose(); }
            finally { try { local?.Dispose(); } finally { status.Dispose(); } }
            throw;
        }
    }

    internal static bool TryStopWhenSafe() => Coordinator.TryStopWhenSafe();
    internal static bool TryLaunchAndStop(Action launch)
    {
        // Other GearWin instances (including tray-only processes) use this
        // existing per-user maintenance mutex. Never launch while it is owned.
        using var processLease = CoreProcessLease.TryAcquire(CoreProcessLease.Name);
        return processLease != null && Coordinator.TryLaunchAndStop(launch);
    }
    internal static bool HasHeavyWork => Coordinator.HasHeavyWork;

    internal static async Task RunAsync(CoreWork kind, Func<Task> work, CorePriority priority = CorePriority.User, CancellationToken ct = default,
        [System.Runtime.CompilerServices.CallerMemberName] string origin = "")
    {
        using var lease = await EnterAsync(kind, priority, ct, origin).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
        await work().ConfigureAwait(false);
    }

    internal static async Task<T> RunAsync<T>(CoreWork kind, Func<Task<T>> work, CorePriority priority = CorePriority.User, CancellationToken ct = default,
        [System.Runtime.CompilerServices.CallerMemberName] string origin = "")
    {
        using var lease = await EnterAsync(kind, priority, ct, origin).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
        return await work().ConfigureAwait(false);
    }
}
