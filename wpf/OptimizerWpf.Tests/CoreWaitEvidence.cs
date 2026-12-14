using System;
using System.Threading.Tasks;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

// Diagnostic timeout for test fixtures only; never revoke a real maintenance lease.
// 180 s: tests run in parallel in one process, and an optional background feature scan started by a view under
// test can legitimately hold the Diagnostics lane for over a minute on a slow shared CI runner.
internal static class CoreWaitEvidence
{
    internal static async Task AwaitWithCoreEvidence(Task work)
    {
        try { await work.WaitAsync(TimeSpan.FromSeconds(180)); }
        catch (TimeoutException ex) { throw new TimeoutException(GearWinCore.DiagnosticState(), ex); }
    }

    internal static async Task<T> AwaitWithCoreEvidence<T>(Task<T> work)
    {
        try { return await work.WaitAsync(TimeSpan.FromSeconds(180)); }
        catch (TimeoutException ex) { throw new TimeoutException(GearWinCore.DiagnosticState(), ex); }
    }
}
