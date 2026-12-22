using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GearWin.Migration;

public sealed record LinuxSmartReadResult(string Device, string Status, DateTimeOffset ObservedAtUtc,
    LinuxSmartObservation? Evidence);

// Opt-in single disk read. No elevation, shell, PATH lookup, scanning, self-test,
// settings change or device-specific override. Availability and permissions vary.
public static class LinuxSmartReader
{
    private static readonly Regex NamePattern = new(@"\A(?:sd[a-z]{1,6}|nvme[0-9]{1,6}n[1-9][0-9]{0,5})\z", RegexOptions.CultureInvariant);
    private static readonly string[] Executables = ["/usr/sbin/smartctl", "/usr/bin/smartctl", "/sbin/smartctl"];
    internal sealed record Identity(uint Major, uint Minor, ulong DiskSequence);
    internal sealed record CommandResult(int ExitCode, string Json, bool DiagnosticOutput);
    internal static bool ValidName(string name) => name != null && NamePattern.IsMatch(name);

    public static async Task<LinuxSmartReadResult> ReadAsync(string name, CancellationToken ct = default)
    {
        if (!OperatingSystem.IsLinux()) throw new ArgumentException("Live SMART reading is Linux only.");
        if (!ValidName(name)) throw new ArgumentException("Select a whole sd or nvme namespace device by kernel name.");
        return await ObserveAsync(name, ObserveIdentity, () => Executables.FirstOrDefault(File.Exists), RunAsync, ct);
    }

    internal static Identity? ObserveIdentity(string name)
    {
        if (!ValidName(name) || !Directory.Exists("/sys/block/" + name)) return null;
        string root = "/sys/block/" + name;
        string[] fields = (LinuxHealthDiagnostics.ReadKernelText(root + "/dev", 64) ?? "").Trim().Split(':');
        if (fields.Length != 2 || !uint.TryParse(fields[0], NumberStyles.None, CultureInfo.InvariantCulture, out uint major) ||
            !uint.TryParse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture, out uint minor) ||
            !ulong.TryParse(LinuxHealthDiagnostics.ReadKernelText(root + "/diskseq", 64)?.Trim(), NumberStyles.None,
                CultureInfo.InvariantCulture, out ulong sequence) || sequence == 0) return null;
        return LinuxTransferFile.BlockIdentity("/dev/" + name) == (major, minor) ? new(major, minor, sequence) : null;
    }

    internal static ProcessStartInfo StartInfo(string executable, string name)
    {
        if (!Executables.Contains(executable, StringComparer.Ordinal) || !ValidName(name))
            throw new ArgumentException("Unsupported SMART executable or device.");
        var start = new ProcessStartInfo(executable)
        {
            WorkingDirectory = "/", UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true,
            CreateNoWindow = true
        };
        start.ArgumentList.Add("-j");
        start.ArgumentList.Add("-H");
        start.ArgumentList.Add("-A");
        start.ArgumentList.Add("/dev/" + name);
        start.Environment["LC_ALL"] = "C";
        return start;
    }

    internal static async Task<LinuxSmartReadResult> ObserveAsync(string name, Func<string, Identity?> identity,
        Func<string?> executable, Func<string, string, CancellationToken, Task<CommandResult>> run, CancellationToken ct)
    {
        if (!ValidName(name)) throw new ArgumentException("Unsupported device name.");
        LinuxSmartReadResult Result(string status, LinuxSmartObservation? evidence = null) =>
            new(name, status, DateTimeOffset.UtcNow, evidence);
        ct.ThrowIfCancellationRequested();
        var before = identity(name);
        if (before == null) return Result("DeviceIdentityUnavailable");
        string? tool = executable();
        if (tool == null || !Executables.Contains(tool, StringComparer.Ordinal)) return Result("SmartctlUnavailable");
        try
        {
            var output = await run(tool, name, ct);
            ct.ThrowIfCancellationRequested();
            if (identity(name) != before) return Result("DeviceIdentityChanged");
            if (output.ExitCode is < 0 or > 255) return Result("InvalidExitStatus");
            var parsed = LinuxSmartEvidence.ParseSelectedDevice(output.Json, "/dev/" + name);
            if (parsed.ExitStatus != output.ExitCode) return Result("ExitStatusMismatch");
            return Result(output.DiagnosticOutput ? "ReportWithDiagnosticOutput" :
                parsed.AcquisitionIncomplete ? "AcquisitionIncomplete" : "ReportReturned", parsed);
        }
        catch (TimeoutException) { return Result("TimedOut"); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or JsonException or ArgumentException)
        { return Result("ReadUnavailable"); }
    }

    private static async Task<CommandResult> RunAsync(string executable, string name, CancellationToken ct)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(15));
        using var process = Process.Start(StartInfo(executable, name)) ?? throw new IOException("Cannot start SMART reader.");
        try
        {
            var stdout = LinuxSmartEvidence.ReadBoundedAsync(process.StandardOutput, deadline.Token);
            var stderr = LinuxSmartEvidence.ReadBoundedAsync(process.StandardError, deadline.Token);
            await Task.WhenAll(stdout, stderr, process.WaitForExitAsync(deadline.Token)).WaitAsync(deadline.Token);
            return new(process.ExitCode, await stdout, !string.IsNullOrWhiteSpace(await stderr));
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        { throw new TimeoutException("SMART read deadline exceeded."); }
        finally
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { }
        }
    }
}
