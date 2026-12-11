using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace OptimizerWpf.Services;

// One actual native operation per slot across all Home lifetimes. Cancellation
// detaches a caller, never frees admission early or cancels an uninterruptible read.
internal sealed class HomeNativeReadSlot<TKey, TResult> where TKey : notnull
{
    private readonly object _gate = new();
    private readonly Func<TKey, TResult> _read;
    private Task<TResult>? _active;
    private TKey _activeKey = default!;

    internal HomeNativeReadSlot(Func<TKey, TResult> read) => _read = read;

    internal async Task<TResult> ReadAsync(TKey key, CancellationToken token)
    {
        while (true)
        {
            token.ThrowIfCancellationRequested();
            Task<TResult> task;
            bool matches;
            lock (_gate)
            {
                token.ThrowIfCancellationRequested();
                if (_active is { IsCompleted: false } running)
                {
                    task = running;
                    matches = EqualityComparer<TKey>.Default.Equals(_activeKey, key);
                }
                else
                {
                    _activeKey = key;
                    task = _active = Task.Run(() => _read(key));
                    matches = true;
                    // A detached last consumer may never observe a native failure.
                    _ = task.ContinueWith(static failed => { _ = failed.Exception; },
                        CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted |
                        TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
                }
            }
            if (matches) return await task.WaitAsync(token).ConfigureAwait(false);
            // Different disk/topology: never publish the old result as the new key.
            // Wait without holding the gate; cancellation removes obsolete waiters.
            try { await task.WaitAsync(token).ConfigureAwait(false); }
            catch (Exception) when (!token.IsCancellationRequested) { }
        }
    }
}
