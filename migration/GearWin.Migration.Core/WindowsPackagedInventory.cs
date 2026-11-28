using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace GearWin.Migration;

public sealed record WindowsPackagedApp(string Name, string PackageFullName, bool IsStore);
public sealed record WindowsPackagedScan(IReadOnlyList<WindowsPackagedApp> Apps, bool Incomplete);

public static class WindowsPackagedInventory
{
        public static string PackagedInventoryScript(bool removableStoreOnly) =>
            "$ErrorActionPreference = 'Stop'; Get-AppxPackage | Where-Object { -not $_.IsFramework -and -not $_.IsResourcePackage" +
            (removableStoreOnly ? " -and -not $_.NonRemovable -and $_.SignatureKind -eq 'Store'" : "") +
            " } | Select-Object Name, PackageFullName, @{Name='Signature';Expression={[string]$_.SignatureKind}} | Sort-Object Name | ConvertTo-Json -Compress";

        public static WindowsPackagedScan ParsePackagedInventory(string output, bool removableStoreOnly)
        {
            if (string.IsNullOrWhiteSpace(output)) return new(Array.Empty<WindowsPackagedApp>(), false);
            using var document = System.Text.Json.JsonDocument.Parse(output);
            var root = document.RootElement;
            var elements = root.ValueKind == System.Text.Json.JsonValueKind.Array ? root.EnumerateArray() : new[] { root }.AsEnumerable();
            var apps = new List<WindowsPackagedApp>();
            bool incomplete = false;
            static string? Field(System.Text.Json.JsonElement element, string key) =>
                element.TryGetProperty(key, out var value) && value.ValueKind == System.Text.Json.JsonValueKind.String ? value.GetString() : null;
            foreach (var element in elements)
            {
                if (element.ValueKind != System.Text.Json.JsonValueKind.Object)
                { incomplete = true; continue; }
                var name = Field(element, "Name");
                var fullName = Field(element, "PackageFullName");
                var signature = Field(element, "Signature");
                if (string.IsNullOrWhiteSpace(name) || !IsValidUwpPackageIdentity(fullName) ||
                    !string.Equals(name, fullName!.Split('_')[0], StringComparison.OrdinalIgnoreCase) ||
                    signature is not ("Store" or "System" or "Enterprise" or "Developer" or "None"))
                { incomplete = true; continue; }
                bool isStore = signature == "Store";
                if (removableStoreOnly && !isStore) { incomplete = true; continue; }
                apps.Add(new(name, fullName!, isStore));
            }
            return new(apps, incomplete);
        }

        public static bool IsValidUwpPackageIdentity(string? name) =>
            name != null && System.Text.RegularExpressions.Regex.IsMatch(name,
                @"\A[A-Za-z0-9][A-Za-z0-9.-]{0,49}_[0-9]{1,5}\.[0-9]{1,5}\.[0-9]{1,5}\.[0-9]{1,5}_(?:x86|x64|arm|arm64|neutral|x86a64)_[A-Za-z0-9.-]{0,30}_[A-Za-z0-9]{13}\z",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);


    public static async Task<WindowsPackagedScan> ScanAsync(bool removableStoreOnly = false, CancellationToken ct = default)
    {
        if (!OperatingSystem.IsWindows()) return new([], true);
        ct.ThrowIfCancellationRequested();
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"))
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
        };
        foreach (var arg in new[] { "-NoLogo", "-NoProfile", "-NonInteractive", "-EncodedCommand",
            Convert.ToBase64String(Encoding.Unicode.GetBytes("[Console]::OutputEncoding = [System.Text.Encoding]::UTF8; " + PackagedInventoryScript(removableStoreOnly))) })
            start.ArgumentList.Add(arg);
        using var process = new Process { StartInfo = start };
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(30));
        try
        {
            if (!process.Start()) throw new IOException("Package inventory process did not start.");
            process.StandardInput.Close();
            var output = ReadBoundedAsync(process.StandardOutput, 4 * 1024 * 1024, deadline.Token);
            var errors = ReadBoundedAsync(process.StandardError, 64 * 1024, deadline.Token);
            await Task.WhenAll(output, errors, process.WaitForExitAsync(deadline.Token));
            if (process.ExitCode != 0 || output.Result is null || errors.Result is null || !string.IsNullOrWhiteSpace(errors.Result))
                throw new IOException("Package inventory failed or exceeded its output limit.");
            return ParsePackagedInventory(output.Result, removableStoreOnly);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new TimeoutException("Package inventory exceeded its time limit.");
        }
        finally
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
        }
    }

    private static async Task<string?> ReadBoundedAsync(TextReader reader, int limit, CancellationToken ct)
    {
        var buffer = new char[4096];
        var output = new StringBuilder();
        bool exceeded = false;
        int n;
        while ((n = await reader.ReadAsync(buffer.AsMemory(), ct)) != 0)
        {
            if (n > limit - output.Length) exceeded = true;
            if (!exceeded) output.Append(buffer, 0, n);
        }
        return exceeded ? null : output.ToString();
    }
}
