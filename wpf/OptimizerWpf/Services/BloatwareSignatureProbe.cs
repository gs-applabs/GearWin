using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace OptimizerWpf.Services;

// One explicitly selected executable, read-only. Registry DisplayIcon metadata
// is a candidate file, not proof of application identity or publisher.
internal static class BloatwareSignatureProbe
{
    internal enum Evidence { Unknown, Valid, Unsigned, HashMismatch, NotTrusted }

    internal static Evidence Parse(bool success, string? output) => !success ? Evidence.Unknown :
        output?.Trim() switch
        {
            "Valid" => Evidence.Valid,
            "NotSigned" => Evidence.Unsigned,
            "HashMismatch" => Evidence.HashMismatch,
            "NotTrusted" => Evidence.NotTrusted,
            _ => Evidence.Unknown
        };

    internal static string ScriptFor(string path)
    {
        // Encode path as data, never interpret registry text as PowerShell.
        string data = Convert.ToBase64String(Encoding.UTF8.GetBytes(path));
        return "$p=[Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('" + data +
            "')); $s=Get-AuthenticodeSignature -LiteralPath $p; " +
            "if ($s.Status -eq 'Valid' -and $null -eq $s.SignerCertificate) { exit 1 }; [string]$s.Status";
    }

    internal static Task<Evidence> ReadAsync(string? candidate, CancellationToken ct) =>
        GearWinCore.RunAsync(CoreWork.Diagnostics, () => ReadCoreAsync(candidate, ct), CorePriority.User, ct);

    private static async Task<Evidence> ReadCoreAsync(string? candidate, CancellationToken ct)
    {
        var path = AppUsageReview.Canonical(candidate);
        if (path == null) return Evidence.Unknown;
        try
        {
            ct.ThrowIfCancellationRequested();
            if (!MaintenancePaths.IsOrdinaryLocalPath(path)) return Evidence.Unknown;
            // Keep a read handle denying ordinary concurrent writes and deletion.
            // This is a point-in-time file observation, not an execution trust gate.
            using var guard = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            var before = File.GetLastWriteTimeUtc(path);
            var query = await RecoveryMetadataProbe.ReadPowerShellQueryAsync(ScriptFor(path), TimeSpan.FromSeconds(30), 1024, ct);
            ct.ThrowIfCancellationRequested();
            if (!MaintenancePaths.IsOrdinaryLocalPath(path) || File.GetLastWriteTimeUtc(path) != before)
                return Evidence.Unknown;
            return Parse(query.Success, query.Output);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException or NotSupportedException)
        { return Evidence.Unknown; }
    }

    internal static string LabelKey(Evidence evidence) => evidence switch
    {
        Evidence.Valid => "Blt_SignatureValid",
        Evidence.Unsigned => "Blt_SignatureUnsigned",
        Evidence.HashMismatch => "Blt_SignatureMismatch",
        Evidence.NotTrusted => "Blt_SignatureUntrusted",
        _ => "Opt_Unknown"
    };
}
