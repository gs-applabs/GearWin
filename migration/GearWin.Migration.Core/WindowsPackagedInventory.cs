using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace GearWin.Migration;

public sealed record WindowsPackagedApp(string Name, string PackageFullName, bool IsStore);
public sealed record WindowsPackagedScan(IReadOnlyList<WindowsPackagedApp> Apps, bool Incomplete);
public sealed record MachinePackage(string Name, string Family, Version Version);
public sealed record MachinePackageScan(IReadOnlyList<MachinePackage> Packages, bool Incomplete);

public static class WindowsPackagedInventory
{
        public static string PackagedInventoryScript(bool removableStoreOnly) =>
            "$ErrorActionPreference = 'Stop'; $rows = @(Get-AppxPackage" + (removableStoreOnly ? "" : " -PackageTypeFilter Main,Optional") +
            " | Where-Object { -not $_.IsFramework -and -not $_.IsResourcePackage" +
            (removableStoreOnly ? " -and -not $_.NonRemovable -and $_.SignatureKind -eq 'Store'" : "") +
            " } | Select-Object Name, PackageFullName, @{Name='Signature';Expression={[string]$_.SignatureKind}} | Sort-Object Name); ConvertTo-Json -InputObject $rows -Compress -Depth 3";

        public static WindowsPackagedScan ParsePackagedInventory(string output, bool removableStoreOnly)
        {
            if (string.IsNullOrWhiteSpace(output)) return new(Array.Empty<WindowsPackagedApp>(), true);
            using var document = System.Text.Json.JsonDocument.Parse(output);
            var root = document.RootElement;
            var elements = root.ValueKind == System.Text.Json.JsonValueKind.Array ? root.EnumerateArray() : new[] { root }.AsEnumerable();
            var apps = new List<WindowsPackagedApp>();
            bool incomplete = false;
            var identities = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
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
                if (!identities.Add(fullName!)) { incomplete = true; continue; }
                apps.Add(new(name, fullName!, isStore));
            }
            return new(apps, incomplete);
        }

        public static bool IsValidUwpPackageIdentity(string? name) =>
            name != null && System.Text.RegularExpressions.Regex.IsMatch(name,
                @"\A[A-Za-z0-9][A-Za-z0-9.-]{0,49}_[0-9]{1,5}\.[0-9]{1,5}\.[0-9]{1,5}\.[0-9]{1,5}_(?:x86|x64|arm|arm64|neutral|x86a64)_[A-Za-z0-9.-]{0,30}_[A-Za-z0-9]{13}\z",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);


    // Needs administrator rights. Selects package names only: no user names or SIDs.
    public const string MachineInventoryScript =
        "$ErrorActionPreference = 'Stop'; $ProgressPreference = 'SilentlyContinue'; " +
        "$p = @(Get-AppxProvisionedPackage -Online | Select-Object @{Name='Name';Expression={$_.DisplayName}}, @{Name='FullName';Expression={$_.PackageName}}); " +
        "$a = @(Get-AppxPackage -AllUsers -PackageTypeFilter Main,Optional | Where-Object { -not $_.IsFramework -and -not $_.IsResourcePackage } | Select-Object Name, @{Name='FullName';Expression={$_.PackageFullName}}); " +
        "@{Packages = @($p + $a)} | ConvertTo-Json -Compress -Depth 3";

    public static MachinePackageScan ParseMachineInventory(string output)
    {
        using var document = JsonDocument.Parse(output);
        if (document.RootElement.ValueKind != JsonValueKind.Object ||
            !document.RootElement.TryGetProperty("Packages", out var list) || list.ValueKind != JsonValueKind.Array)
            throw new JsonException("Unexpected package inventory.");
        var packages = new Dictionary<string, MachinePackage>(StringComparer.OrdinalIgnoreCase);
        bool incomplete = false;
        static string? Field(JsonElement element, string key) =>
            element.ValueKind == JsonValueKind.Object && element.TryGetProperty(key, out var value) &&
            value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        foreach (var element in list.EnumerateArray())
        {
            var name = Field(element, "Name");
            var parts = Field(element, "FullName")?.Split('_');
            // Provisioned bundles carry "~" as their resource part.
            if (parts is not { Length: 5 } || string.IsNullOrWhiteSpace(name) ||
                !IsValidUwpPackageIdentity(string.Join('_', parts[0], parts[1], parts[2], parts[3] == "~" ? "" : parts[3], parts[4])) ||
                !string.Equals(parts[0], name, StringComparison.OrdinalIgnoreCase) ||
                !Version.TryParse(parts[1], out var version))
            { incomplete = true; continue; }
            var package = new MachinePackage(name, parts[0] + "_" + parts[4], version);
            if (!packages.TryGetValue(package.Family, out var known) || known.Version < version)
                packages[package.Family] = package;
        }
        return new(packages.Values.OrderBy(p => p.Family, StringComparer.OrdinalIgnoreCase).ToArray(), incomplete);
    }

    public static async Task<MachinePackageScan> ScanMachineAsync(CancellationToken ct = default)
    {
        if (!OperatingSystem.IsWindows()) return new([], true);
        return ParseMachineInventory(await RunAsync(MachineInventoryScript, TimeSpan.FromMinutes(2), ct));
    }

    public static async Task<WindowsPackagedScan> ScanAsync(bool removableStoreOnly = false, CancellationToken ct = default)
    {
        if (!OperatingSystem.IsWindows()) return new([], true);
        return ParsePackagedInventory(await RunAsync(PackagedInventoryScript(removableStoreOnly), TimeSpan.FromSeconds(30), ct), removableStoreOnly);
    }

    // Windows PowerShell writes module progress to the error stream of a redirected process,
    // which would be read as a failed query.
    internal static string ProcessScript(string script) =>
        "$ProgressPreference = 'SilentlyContinue'; [Console]::OutputEncoding = [System.Text.Encoding]::UTF8; " + script;

    private static async Task<string> RunAsync(string script, TimeSpan limit, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"))
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
        };
        foreach (var arg in new[] { "-NoLogo", "-NoProfile", "-NonInteractive", "-EncodedCommand",
            Convert.ToBase64String(Encoding.Unicode.GetBytes(ProcessScript(script))) })
            start.ArgumentList.Add(arg);
        using var process = new Process { StartInfo = start };
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(limit);
        try
        {
            if (!process.Start()) throw new IOException("Package inventory process did not start.");
            process.StandardInput.Close();
            var output = ReadBoundedAsync(process.StandardOutput, 4 * 1024 * 1024, deadline.Token);
            var errors = ReadBoundedAsync(process.StandardError, 64 * 1024, deadline.Token);
            await Task.WhenAll(output, errors, process.WaitForExitAsync(deadline.Token));
            if (process.ExitCode != 0 || output.Result is null || errors.Result is null || !string.IsNullOrWhiteSpace(errors.Result))
                throw new IOException("Package inventory failed or exceeded its output limit.");
            return output.Result;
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
