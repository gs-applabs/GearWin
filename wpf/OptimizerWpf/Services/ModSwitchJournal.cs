using System;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;

namespace OptimizerWpf.Services;

// Intent record is written before the first move. It is not proof of approval.
// Only the independently selected registry and receipt identities may be used.
internal static class ModSwitchJournal
{
    internal sealed record Intent(int Schema, Guid From, Guid To, string FromHash, string ToHash);
    internal const int MaxBytes = 4096;
    private static string Hash(ModLifecycleReceipt.Receipt receipt) =>
        Convert.ToHexString(SHA256.HashData(ModLifecycleReceipt.Serialize(receipt)));

    internal static Intent Create(Guid from, Guid to, ModLifecycleReceipt.Receipt current,
        ModLifecycleReceipt.Receipt candidate)
    {
        if (from == Guid.Empty || to == Guid.Empty || from == to || !ModVersionSwitch.IsPair(current, candidate))
            throw new InvalidDataException("Invalid switch intent.");
        return new(1, from, to, Hash(current), Hash(candidate));
    }

    internal static bool Matches(Intent intent, ModLifecycleReceipt.Receipt current,
        ModLifecycleReceipt.Receipt candidate) =>
        intent.Schema == 1 && intent.From != Guid.Empty && intent.To != Guid.Empty && intent.From != intent.To &&
        string.Equals(intent.FromHash, Hash(current), StringComparison.Ordinal) &&
        string.Equals(intent.ToHash, Hash(candidate), StringComparison.Ordinal) &&
        ModVersionSwitch.IsPair(current, candidate);

    internal static string PendingPath(string registry) => Path.Combine(registry, ".gearwin-switch.pending");

    // Caller holds the cooperative registry lock for every operation below.
    internal static void RequireClear(string registry)
    {
        if (MaintenancePaths.ClassifyLocalPath(PendingPath(registry)) != MaintenancePaths.PathStatus.Missing)
            throw new IOException("Resolve pending version switch before another mutation.");
    }

    internal static void Write(string registry, Intent intent)
    {
        if (!ModInstallTransaction.IsNonAdminWindowsUser() || !MaintenancePaths.IsOrdinaryLocalPath(registry))
            throw new UnauthorizedAccessException("Registry unavailable.");
        RequireClear(registry);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(intent);
        if (bytes.Length > MaxBytes) throw new InvalidDataException("Intent too large.");
        using var output = new FileStream(PendingPath(registry), FileMode.CreateNew, FileAccess.Write, FileShare.None);
        output.Write(bytes);
        output.Flush(flushToDisk: true);
    }

    internal static Intent Read(string registry)
    {
        var path = PendingPath(registry);
        if (!MaintenancePaths.IsOrdinaryLocalPath(registry) || !MaintenancePaths.IsOrdinaryLocalPath(path))
            throw new IOException("Pending switch unavailable.");
        using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (input.Length <= 0 || input.Length > MaxBytes) throw new InvalidDataException("Invalid intent size.");
        var bytes = new byte[checked((int)input.Length)];
        input.ReadExactly(bytes);
        return JsonSerializer.Deserialize<Intent>(bytes) ?? throw new InvalidDataException("Empty intent.");
    }

    internal static void Archive(string registry, Intent expected)
    {
        if (!ModInstallTransaction.IsNonAdminWindowsUser() || Read(registry) != expected)
            throw new IOException("Intent changed.");
        var target = Path.Combine(registry, ".gearwin-switch-" + Guid.NewGuid().ToString("N") + ".closed");
        if (MaintenancePaths.ClassifyLocalPath(target) != MaintenancePaths.PathStatus.Missing)
            throw new IOException("Archive target unavailable.");
        File.Move(PendingPath(registry), target, overwrite: false);
    }
}
