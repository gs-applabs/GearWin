using System;
using System.Threading.Tasks;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

// Diagnostic timeout for test fixtures only; never revoke a real maintenance lease.
internal static class CoreWaitEvidence
{
    internal static async Task AwaitWithCoreEvidence(Task work)
    {
        try { await work.WaitAsync(TimeSpan.FromSeconds(45)); }
        catch (TimeoutException ex) { throw new TimeoutException(GearWinCore.DiagnosticState(), ex); }
    }

    internal static async Task<T> AwaitWithCoreEvidence<T>(Task<T> work)
    {
        try { return await work.WaitAsync(TimeSpan.FromSeconds(45)); }
        catch (TimeoutException ex) { throw new TimeoutException(GearWinCore.DiagnosticState(), ex); }
    }
}
