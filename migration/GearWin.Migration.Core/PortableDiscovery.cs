namespace GearWin.Migration;

public sealed record PortableScan(IReadOnlyList<string> Names, bool Incomplete);

// A bounded search of one folder the user chose. It reads directory entries only: no file is
// opened or started, links are not followed, and only file names leave this method.
public static class PortableDiscovery
{
    public const int MaxNames = 100;
    private const int MaxDepth = 3;
    private const int MaxDirectories = 5000;
    private const int MaxEntries = 100_000;
    private static readonly string[] HelperPrefixes =
        ["unins", "setup", "install", "update", "vc_redist", "vcredist", "crashpad", "crashreport"];

    public static PortableScan Scan(string folder, CancellationToken ct = default)
    {
        if (!Path.IsPathFullyQualified(folder) || !Directory.Exists(folder))
            throw new ArgumentException("Choose an existing folder.");
        var names = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        var pending = new Queue<(DirectoryInfo Directory, int Depth)>();
        pending.Enqueue((new DirectoryInfo(folder), 0));
        int directories = 0, entries = 0;
        bool incomplete = false;
        while (pending.TryDequeue(out var item))
        {
            ct.ThrowIfCancellationRequested();
            if (++directories > MaxDirectories) { incomplete = true; break; }
            try
            {
                foreach (var entry in item.Directory.EnumerateFileSystemInfos("*",
                    new EnumerationOptions { IgnoreInaccessible = false, AttributesToSkip = 0 }))
                {
                    ct.ThrowIfCancellationRequested();
                    if (++entries > MaxEntries) return new([.. names], true);
                    if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint)) { incomplete = true; continue; }
                    if (entry is DirectoryInfo child)
                    {
                        if (item.Depth < MaxDepth) pending.Enqueue((child, item.Depth + 1));
                        else incomplete = true;
                    }
                    else if (IsApplicationName(entry.Name) && !names.Contains(entry.Name))
                    {
                        if (names.Count >= MaxNames) return new([.. names], true);
                        names.Add(entry.Name);
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                incomplete = true;
            }
        }
        return new([.. names], incomplete);
    }

    internal static bool IsApplicationName(string name) =>
        name.Length is > 4 and <= 255 && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
        !name.Any(char.IsControl) &&
        !HelperPrefixes.Any(prefix => name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
}
