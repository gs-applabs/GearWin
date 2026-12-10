using System;
using System.IO;
using System.Diagnostics;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace OptimizerWpf.Services;

// Shared bounded pipe reader. Drain excess without keeping it in memory;
// consumers must not parse a partial result as a complete inventory.
internal static class BoundedProcessOutput
{
    internal const int InventoryChars = 4 * 1024 * 1024;
    internal const int ErrorChars = 64 * 1024;

    // Mutation callers retain their existing admission/confirmation ownership.
    // No query deadline, no process termination, no automatic retry.
    internal static ProcessStartInfo PowerShellMutationStart(string command)
    {
        return new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
            "-NonInteractive " + PowerShellArgs.Command(
                "$ErrorActionPreference='Stop'; $ProgressPreference='SilentlyContinue'; [Console]::OutputEncoding=[System.Text.Encoding]::UTF8; " + command))
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
        };
    }

    internal static ProcessStartInfo Hidden(string fileName, string arguments) =>
        new(fileName, arguments) { UseShellExecute = false, CreateNoWindow = true };

    internal static ProcessStartInfo HiddenPowerShell(string command) =>
        Hidden(SystemExecutables.PowerShell, PowerShellArgs.Command(command));

    // Every launch without pipes is observed to its exit. Null means it did not start.
    // No deadline and no termination: these clients may be changing the system.
    internal static Task<int?> RunForExitAsync(ProcessStartInfo start) =>
        Task.Run(() => RunForExitCoreAsync(start));

    private static async Task<int?> RunForExitCoreAsync(ProcessStartInfo start)
    {
        try
        {
            using var process = Process.Start(start);
            if (process == null) return null;
            await process.WaitForExitAsync().ConfigureAwait(false);
            return process.ExitCode;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Trace.TraceWarning("Process not confirmed: " + ex.GetType().Name);
            return null;
        }
    }

    internal static async Task<bool> SucceedsAsync(ProcessStartInfo start) =>
        await RunForExitAsync(start).ConfigureAwait(false) == 0;

    // Successful exit is command completion, not a proof of native readback.
    // Stdout truncation is harmless here: unlike inventory it is never parsed.
    internal static bool MutationExitAccepted(int exitCode, (string Text, bool Exceeded) stderr) =>
        exitCode == 0 && !stderr.Exceeded && string.IsNullOrWhiteSpace(stderr.Text);

    internal static Task<bool> RunPowerShellMutationAsync(string command) =>
        Task.Run(() => RunPowerShellMutationCoreAsync(command));

    private static async Task<bool> RunPowerShellMutationCoreAsync(string command)
    {
        try
        {
            using var process = Process.Start(PowerShellMutationStart(command));
            if (process == null) return false;
            var stdout = ReadAsync(process.StandardOutput, 4096, CancellationToken.None);
            var stderr = ReadAsync(process.StandardError, ErrorChars, CancellationToken.None);
            var streams = Task.WhenAll(stdout, stderr);
            // Do not release the caller's ownership early by cancelling an active
            // servicing client. Wait for actual exit and observe both drains.
            try
            {
                await process.WaitForExitAsync().ConfigureAwait(false);
                var output = await streams.ConfigureAwait(false);
                return MutationExitAccepted(process.ExitCode, output[1]);
            }
            finally
            {
                _ = streams.ContinueWith(task => { _ = task.Exception; }, CancellationToken.None,
                    TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            }
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException or InvalidOperationException)
        {
            Trace.TraceWarning("PowerShell mutation not confirmed: " + ex.GetType().Name);
            return false;
        }
    }

    // External tool with redirected pipes. Null means timed out or truncated: result unknown.
    internal static async Task<string?> ReadToolAsync(Process process, TimeSpan deadline, int limit)
    {
        using var timer = new CancellationTokenSource(deadline);
        var streams = Task.WhenAll(ReadAsync(process.StandardOutput, limit, timer.Token),
            ReadAsync(process.StandardError, ErrorChars, timer.Token));
        try
        {
            await process.WaitForExitAsync(timer.Token).ConfigureAwait(false);
            var output = await streams.WaitAsync(timer.Token).ConfigureAwait(false);
            return process.ExitCode != 0 || output[0].Exceeded || output[1].Exceeded ? null : output[0].Text;
        }
        catch (OperationCanceledException)
        {
            try { if (!process.HasExited) process.Kill(true); } catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { }
            return null;
        }
        finally
        {
            _ = streams.ContinueWith(task => { _ = task.Exception; }, CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        }
    }

    // Mutations retain the existing coordinator lease until the external client actually exits.
    // Never kill or automatically retry an active Windows settings change.
    internal static async Task<string?> ReadToolMutationAsync(Process process, int limit)
    {
        var streams = Task.WhenAll(ReadAsync(process.StandardOutput, limit, CancellationToken.None),
            ReadAsync(process.StandardError, ErrorChars, CancellationToken.None));
        try
        {
            await process.WaitForExitAsync().ConfigureAwait(false);
            var output = await streams.ConfigureAwait(false);
            return process.ExitCode != 0 || output[0].Exceeded || output[1].Exceeded ? null : output[0].Text;
        }
        finally
        {
            _ = streams.ContinueWith(task => { _ = task.Exception; }, CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        }
    }

    internal static async Task<(string Text, bool Exceeded)> ReadAsync(
        TextReader reader, int maxChars, CancellationToken token)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxChars);
        token.ThrowIfCancellationRequested();
        var buffer = new char[4096];
        var text = new StringBuilder(Math.Min(maxChars, buffer.Length));
        bool exceeded = false;
        int count;
        while ((count = await reader.ReadAsync(buffer.AsMemory(), token).ConfigureAwait(false)) != 0)
        {
            token.ThrowIfCancellationRequested();
            int take = Math.Min(count, maxChars - text.Length);
            if (take > 0) text.Append(buffer, 0, take);
            if (take < count) exceeded = true;
        }
        token.ThrowIfCancellationRequested();
        return (text.ToString(), exceeded);
    }
}
