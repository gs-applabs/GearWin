namespace GearWin.Migration;

public sealed record LinuxUpdateEvidence(PackageManager Manager, string Status, string Detail,
    IReadOnlyList<string> LocalMetadataLines);
public sealed record LinuxPackageReviewDocument(int SchemaVersion, DateTimeOffset CapturedAtUtc,
    PackageProfile Profile, ApplicationInventory Inventory, IReadOnlyList<LinuxUpdateEvidence> Updates);

// This uses the existing package discovery and bounded local-query engine.
// No refresh, install, removal, shell, elevation or custom command.
public static partial class PackageVerifier
{
    internal static (string Executable, string[] Arguments, int[] AcceptedCodes)? LinuxUpdateQuery(PackageBackend backend)
    {
        switch (backend.Manager)
        {
            case PackageManager.Apt:
                return ("/usr/bin/apt", ["list", "--upgradable"], [0]);
            case PackageManager.Dnf:
                var executable = BuildDnfQuery("unused", backend.Executable).Executable;
                bool newer = executable.EndsWith("/dnf5", StringComparison.Ordinal);
                return (executable, ["--cacheonly", newer ? "--no-plugins" : "--noplugins", newer ? "check-upgrade" : "check-update"], [0,100]);
            case PackageManager.Pacman:
                return ("/usr/bin/pacman", ["-Qu", "--color", "never"], [0]);
            case PackageManager.Zypper:
                return ("/usr/bin/zypper", ["--non-interactive", "--no-refresh", "list-updates"], [0]);
            case PackageManager.Apk:
                return (FindApk(), ["--no-network", "version", "-l", "<"], [0]);
            default:
                return null;
        }
    }

    internal static IReadOnlyList<string> UpdateLines(string output)
    {
        return output.Split('\n')
            .Select(line => new string(line.Trim().Where(c => !char.IsControl(c) &&
                char.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.Format).Take(1000).ToArray()))
            .Where(line => line.Length != 0).Take(2048).ToArray();
    }

    public static async Task<LinuxSystemReviewDocument> ReviewLinuxSystemAsync(CancellationToken ct = default)
    {
        if (!OperatingSystem.IsLinux()) throw new ArgumentException("Linux system review is Linux only.");
        ct.ThrowIfCancellationRequested();
        var processes = LinuxSystemInventory.Processes(ct);
        var startup = LinuxSystemInventory.Startup(ct);
        var modules = LinuxSystemInventory.ParseModules(LinuxHealthDiagnostics.ReadKernelText("/proc/modules",512*1024));
        string? manager = LinuxSystemInventory.ActiveServiceManager();
        var query = LinuxSystemInventory.ServiceQuery(manager);
        LinuxServiceObservation services = new(manager,"No supported running service manager confirmed",[]);
        if (query is { } plan)
        {
            var result = await RunQueryAsync(new Query(plan.Executable,plan.Arguments),ct,timeoutSeconds:10);
            ct.ThrowIfCancellationRequested();
            services = result.Output is null ? new(manager,"Service listing unavailable",[]) :
                new(manager,"Native service-manager output (not a complete installed-unit inventory)",UpdateLines(result.Output));
        }
        return new(PackagePlanner.SchemaVersion,DateTimeOffset.UtcNow,processes,startup,modules,services);
    }

    public static async Task<LinuxPackageReviewDocument> ReviewLinuxAsync(CancellationToken ct = default)
    {
        if (!OperatingSystem.IsLinux()) throw new ArgumentException("Linux package review is Linux only.");
        ct.ThrowIfCancellationRequested();
        var profile = PackageDiscovery.InspectHost();
        var inventory = ApplicationDiscovery.InspectHost();
        const int maxApps = 2048;
        if (inventory.Applications.Count > maxApps)
            inventory = inventory with
            {
                Applications = inventory.Applications.Take(maxApps).ToArray(),
                Warnings = inventory.Warnings.Concat(new[] { "Desktop inventory display limited to 2048 entries." }).ToArray()
            };
        var evidence = new List<LinuxUpdateEvidence>();
        foreach (var backend in profile.Backends)
        {
            ct.ThrowIfCancellationRequested();
            var plan = LinuxUpdateQuery(backend);
            if (plan is null)
            {
                evidence.Add(new(backend.Manager, "ManualReview",
                    "Detected backend; local update query not implemented. Use its native update interface.", []));
                continue;
            }
            var (executable, args, accepted) = plan.Value;
            if (!File.Exists(executable))
            {
                evidence.Add(new(backend.Manager, "Unavailable", "Standard system executable unavailable.", []));
                continue;
            }
            var result = await RunQueryAsync(new Query(executable, args), ct, accepted, 12);
            ct.ThrowIfCancellationRequested();
            if (result.Output is null)
                evidence.Add(new(backend.Manager, "Unavailable", result.Error ?? "Local metadata unavailable.", []));
            else
                evidence.Add(new(backend.Manager, "LocalMetadataReturned",
                    "Package-manager output from local metadata only; cache age and completeness not established. No update count or up-to-date claim.", UpdateLines(result.Output)));
        }
        return new(PackagePlanner.SchemaVersion, DateTimeOffset.UtcNow, profile, inventory, evidence);
    }
}
