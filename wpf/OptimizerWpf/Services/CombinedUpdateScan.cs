using System;
using System.Threading;
using System.Threading.Tasks;

namespace OptimizerWpf.Services;

// Preserve the profile's sequential/parallel policy, but await actual phases
// rather than polling async-void handlers. Cancellation cannot start a later phase.
internal static class CombinedUpdateScan
{
    internal static async Task RunAsync(bool parallel, Func<CancellationToken,Task> apps,
        Func<CancellationToken,Task> drivers, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (parallel)
        {
            var first = apps(token);
            if (token.IsCancellationRequested) { await first; token.ThrowIfCancellationRequested(); }
            await Task.WhenAll(first, drivers(token));
        }
        else
        {
            await apps(token);
            token.ThrowIfCancellationRequested();
            await drivers(token);
        }
    }
}
