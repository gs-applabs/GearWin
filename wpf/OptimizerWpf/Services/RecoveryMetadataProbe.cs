using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace OptimizerWpf.Services;

// This timeout is for metadata clients only. Never route a backup, restore,
// repair or other mutating command through this class.
internal static class RecoveryMetadataProbe
{
    internal static ProcessStartInfo CatalogStart(string drive)
    {
        var info = Create("wbadmin.exe");
        info.ArgumentList.Add("get");
        info.ArgumentList.Add("versions");
        info.ArgumentList.Add("-backupTarget:" + BackupService.NormalizeDrive(drive));
        return info;
    }

    internal static ProcessStartInfo WinReStart()
    {
        var info = Create("reagentc.exe");
        info.ArgumentList.Add("/info");
        return info;
    }

    private static ProcessStartInfo Create(string executable) => new(Path.Combine(Environment.SystemDirectory, executable))
    {
        UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true
    };

    internal static Task<(bool Success, string Output)> CatalogAsync(string drive) =>
        ReadAsync(CatalogStart(drive), TimeSpan.FromSeconds(90), 32768);

    internal static Task<(bool Success, string Output)> WinReAsync(CancellationToken ct = default) =>
        ReadAsync(WinReStart(), TimeSpan.FromSeconds(25), 4000, ct);

    internal static ProcessStartInfo RestorePointsStart()
    {
        const string script = "$ErrorActionPreference='Stop'; $items = @(Get-ComputerRestorePoint | Sort-Object SequenceNumber -Descending | " +
            "Select-Object SequenceNumber, Description, @{N='CreationTime';E={if ($_.CreationTime -is [datetime]) {$_.CreationTime.ToString('o')} else {$_.ConvertToDateTime($_.CreationTime).ToString('o')}}}); " +
            "ConvertTo-Json -InputObject $items -Compress";
        var info = Create(@"WindowsPowerShell\v1.0\powershell.exe");
        info.Arguments = "-NonInteractive " + PowerShellArgs.Command(script);
        info.StandardOutputEncoding = System.Text.Encoding.UTF8;
        return info;
    }

    internal static Task<(bool Success, string Output)> RestorePointsAsync(CancellationToken ct) =>
        ReadAsync(RestorePointsStart(), TimeSpan.FromSeconds(45), 65536, ct, stdoutOnly: true);

    internal static ProcessStartInfo ActivationStart()
    {
        var info = Create("cscript.exe");
        info.ArgumentList.Add("//nologo");
        info.ArgumentList.Add(Path.Combine(Environment.SystemDirectory, "slmgr.vbs"));
        info.ArgumentList.Add("/xpr");
        return info;
    }

    internal static ProcessStartInfo CredentialListStart()
    {
        var info = Create("cmdkey.exe");
        info.ArgumentList.Add("/list");
        return info;
    }

    internal static Task<(bool Success, string Output)> CredentialListAsync() =>
        ReadAsync(CredentialListStart(), TimeSpan.FromSeconds(15), 256 * 1024, stdoutOnly: true);

    // Read-only manage-bde verbs only. The mount is a drive letter from DriveInfo.
    internal static ProcessStartInfo BitLockerStart(string verb, string mount)
    {
        if (verb is not ("-status" or "-protectors -get") || mount.Length != 2 || !char.IsAsciiLetter(mount[0]) || mount[1] != ':')
            throw new ArgumentException("Unsupported BitLocker query.");
        var info = Create("manage-bde.exe");
        foreach (var part in verb.Split(' ')) info.ArgumentList.Add(part);
        info.ArgumentList.Add(mount);
        return info;
    }

    internal static Task<(bool Success, string Output)> BitLockerAsync(string verb, string mount) =>
        ReadAsync(BitLockerStart(verb, mount), TimeSpan.FromSeconds(30), 64 * 1024, stdoutOnly: true);

    internal static ProcessStartInfo ActivePowerPlanStart()
    {
        var info = Create("powercfg.exe");
        info.ArgumentList.Add("/getactivescheme");
        return info;
    }

    internal static Task<(bool Success, string Output)> ActivationAsync() =>
        ReadAsync(ActivationStart(), TimeSpan.FromSeconds(15), 8192, stdoutOnly: true);

    internal static ProcessStartInfo TaskQueryStart(string taskName, bool xml)
    {
        var info = Create("schtasks.exe");
        info.ArgumentList.Add("/Query");
        info.ArgumentList.Add("/TN");
        info.ArgumentList.Add(taskName);
        if (xml) info.ArgumentList.Add("/XML");
        return info;
    }

    internal static Task<(bool Success, string Output)> TaskQueryAsync(string taskName, bool xml) =>
        ReadAsync(TaskQueryStart(taskName, xml), TimeSpan.FromSeconds(30), 256 * 1024,
            stdoutOnly: true, errorLimit: BoundedProcessOutput.ErrorChars, includeError: true);

    internal static Task<(bool Success, string Output)> ActivePowerPlanAsync() =>
        ReadAsync(ActivePowerPlanStart(), TimeSpan.FromSeconds(10), 8192, stdoutOnly: true);

    // Fixed read-only PowerShell metadata queries only, never servicing or mutation.
    internal static Task<(bool Success, string Output)> ReadPowerShellQueryAsync(string script, TimeSpan deadline, int limit,
        CancellationToken ct = default)
    {
        var info = Create(@"WindowsPowerShell\v1.0\powershell.exe");
        info.Arguments = "-NonInteractive " + PowerShellArgs.Command(
            "[Console]::OutputEncoding = [System.Text.Encoding]::UTF8; $ErrorActionPreference='Stop'; $ProgressPreference='SilentlyContinue'; " + script);
        info.StandardOutputEncoding = System.Text.Encoding.UTF8;
        return ReadAsync(info, deadline, limit, ct, stdoutOnly: true);
    }

    // Fixed read-only inventory scripts from AdvancedToolsService, never mutations.
    internal static ProcessStartInfo PowerShellInventoryStart(string script)
    {
        var info = Create(@"WindowsPowerShell\v1.0\powershell.exe");
        info.Arguments = "-NonInteractive " + PowerShellArgs.Command(
            "[Console]::OutputEncoding = [System.Text.Encoding]::UTF8; $ProgressPreference='SilentlyContinue'; " + script);
        info.StandardOutputEncoding = System.Text.Encoding.UTF8;
        info.StandardErrorEncoding = System.Text.Encoding.UTF8;
        return info;
    }

    internal static Task<(bool Success, string Output)> ReadPowerShellInventoryAsync(string script) =>
        ReadAsync(PowerShellInventoryStart(script), TimeSpan.FromSeconds(90),
            BoundedProcessOutput.InventoryChars, stdoutOnly: true, errorLimit: BoundedProcessOutput.ErrorChars,
            includeError: true);

    // A literal marker in a real record is data, not evidence that a pipe exceeded its bound.
    internal static (bool Success, string Output) EvaluateOutput(int exitCode,
        (string Text, bool Exceeded) stdout, (string Text, bool Exceeded) stderr, bool stdoutOnly, bool includeError = false)
    {
        if (stdout.Exceeded || stderr.Exceeded)
            return (false, LanguageService.T("Rec_Truncated"));
        bool success = exitCode == 0 && string.IsNullOrWhiteSpace(stderr.Text);
        if (stdoutOnly)
        {
            if (success) return (true, stdout.Text.Trim());
            if (!includeError) return (false, LanguageService.T("Rec_InventoryFailed"));
            return (false, string.IsNullOrWhiteSpace(stderr.Text)
                ? $"Metadata inventory failed (exit code {exitCode})." : stderr.Text.Trim());
        }
        return (success, (stdout.Text + "\n" + stderr.Text).Trim());
    }

    private static Task<(bool Success, string Output)> ReadAsync(ProcessStartInfo start, TimeSpan deadline, int limit,
        CancellationToken ct = default, bool stdoutOnly = false, int? errorLimit = null, bool includeError = false) =>
        // Process.Start and pipe setup can block on executable/AV I/O. Use the
        // existing query owner, keeping its cancellation and bounded output.
        Task.Run(() => ReadCoreAsync(start, deadline, limit, ct, stdoutOnly, errorLimit, includeError));

    private static async Task<(bool Success, string Output)> ReadCoreAsync(ProcessStartInfo start, TimeSpan deadline, int limit,
        CancellationToken ct, bool stdoutOnly, int? errorLimit, bool includeError)
    {
        try
        {
            ct.ThrowIfCancellationRequested();
            using var process = Process.Start(start);
            if (process is null) return (false, LanguageService.T("Rec_NotStarted"));
            using var timer = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timer.CancelAfter(deadline);
            var stdout = BoundedProcessOutput.ReadAsync(process.StandardOutput, limit, timer.Token);
            var stderr = BoundedProcessOutput.ReadAsync(process.StandardError, errorLimit ?? limit, timer.Token);
            var streams = Task.WhenAll(stdout, stderr);
            try
            {
                await process.WaitForExitAsync(timer.Token).ConfigureAwait(false);
                var output = await streams.WaitAsync(timer.Token).ConfigureAwait(false);
                timer.Token.ThrowIfCancellationRequested();
                return EvaluateOutput(process.ExitCode, output[0], output[1], stdoutOnly, includeError);
            }
            catch (OperationCanceledException)
            {
                // Stop only the query client, never a backup/repair service or
                // process tree. A blocked service may still need manual review.
                try { if (!process.HasExited) process.Kill(); } catch { }
                ct.ThrowIfCancellationRequested();
                return (false, LanguageService.T("Rec_TimedOut"));
            }
            finally
            {
                // Observe a pipe failure even if the deadline already expired.
                _ = streams.ContinueWith(t => { _ = t.Exception; }, CancellationToken.None,
                    TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            }
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException or InvalidOperationException)
        {
            return (false, ex.Message);
        }
    }
}
