using System.Globalization;
using System.Security.Cryptography;

namespace GearWin.Migration;

public sealed record ProtonPrefix(uint AppId, string Name, bool HasSavedGames, bool HasMyGames);

public sealed record ProtonSavePlan(bool Ready, string Target, int Missing, int Same, int Different, int Copied, int Failed, string Problem);

// Carries one game's saves from a recovered Windows archive into the Proton prefix of the same
// game. Only the two Windows save folders GearWin backs up are mapped; the user names the game
// folder and the Steam application. Missing files are added; nothing is replaced or deleted.
public static class ProtonSaves
{
    private const int MaxFiles = 100000;

    private static readonly (string Archive, string Prefix)[] Roots =
    {
        ("Saved Games", "Saved Games"),
        ("My Games", "Documents/My Games"),
    };

    private static string UserFolder(string steamapps, uint appId) =>
        Path.Combine(steamapps, "compatdata", appId.ToString(CultureInfo.InvariantCulture), "pfx", "drive_c", "users", "steamuser");

    // steamapps: the "steamapps" folder of one Steam library.
    public static IReadOnlyList<ProtonPrefix> List(string steamapps)
    {
        var compat = Path.Combine(Full(steamapps), "compatdata");
        var result = new List<ProtonPrefix>();
        if (!Directory.Exists(compat)) return result;
        foreach (var folder in Directory.EnumerateDirectories(compat).Take(5000))
        {
            if (!uint.TryParse(Path.GetFileName(folder), NumberStyles.None, CultureInfo.InvariantCulture, out var id) || id == 0) continue;
            var user = UserFolder(Full(steamapps), id);
            if (!Directory.Exists(user)) continue;
            result.Add(new(id, GameName(Full(steamapps), id),
                Directory.Exists(Path.Combine(user, "Saved Games")),
                Directory.Exists(Path.Combine(user, "Documents", "My Games"))));
        }
        return result.OrderBy(p => p.AppId).ToList();
    }

    private static string GameName(string steamapps, uint appId)
    {
        var manifest = Path.Combine(steamapps, "appmanifest_" + appId.ToString(CultureInfo.InvariantCulture) + ".acf");
        try
        {
            var info = new FileInfo(manifest);
            if (!info.Exists || info.Length > 1024 * 1024) return "";
            foreach (var line in File.ReadLines(manifest))
            {
                var parts = line.Split('"');
                if (parts.Length >= 5 && parts[1] == "name")
                    return new string(parts[3].Where(c => !char.IsControl(c)).Take(200).ToArray());
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return "";
    }

    // recovered: the folder a game-save archive was extracted into. game: for example "My Games/Name".
    public static ProtonSavePlan Transfer(string recovered, string steamapps, uint appId, string game, bool copy)
    {
        try
        {
            var parts = (game ?? "").Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
            var root = Roots.FirstOrDefault(r => parts.Length > 1 && r.Archive == parts[0]);
            if (root.Archive == null || parts.Any(p => p is "." or ".." || p.Contains(':'))) return Refuse("Name a game folder below \"Saved Games\" or \"My Games\".");
            var user = UserFolder(Full(steamapps), appId);
            if (!Directory.Exists(user)) return Refuse("This Steam application has no Proton prefix yet. Start the game once, close it and try again.");
            var source = Path.Combine(new[] { Full(recovered) }.Concat(parts).ToArray());
            if (!Directory.Exists(source)) return Refuse("The recovered folder does not contain that game folder.");
            var relative = root.Prefix.Split('/').Concat(parts.Skip(1)).ToArray();
            var target = Path.Combine(new[] { user }.Concat(relative).ToArray());
            RefuseLinks(Full(recovered), source);
            RefuseLinks(user, target);

            var missing = new List<(string From, string To)>();
            int same = 0, different = 0, seen = 0;
            var pending = new Stack<string>();
            pending.Push(source);
            while (pending.TryPop(out var directory))
                foreach (var item in Directory.EnumerateFileSystemEntries(directory))
                {
                    var attributes = File.GetAttributes(item);
                    if (++seen > MaxFiles || (attributes & FileAttributes.ReparsePoint) != 0)
                        return Refuse("The recovered folder is too large or contains links.");
                    if ((attributes & FileAttributes.Directory) != 0) { pending.Push(item); continue; }
                    var to = Path.Combine(target, Path.GetRelativePath(source, item));
                    RefuseLinks(user, to);
                    if (Directory.Exists(to)) different++;
                    else if (!File.Exists(to)) missing.Add((item, to));
                    else if (SameBytes(item, to)) same++;
                    else different++;
                }

            int copied = 0, failed = 0;
            if (copy)
                foreach (var (from, to) in missing)
                {
                    try
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                        RefuseLinks(user, to);
                        File.Copy(from, to, overwrite: false);
                        copied++;
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { failed++; }
                }
            return new(failed == 0, target, missing.Count, same, different, copied, failed, "");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return Refuse(ex.Message); }
    }

    private static ProtonSavePlan Refuse(string problem) => new(false, "", 0, 0, 0, 0, 0, problem);

    private static string Full(string path)
    {
        if (!Path.IsPathFullyQualified(path)) throw new ArgumentException("Select absolute folder paths.");
        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
    }

    // No existing level from the root down to the path may be a link that leads elsewhere.
    private static void RefuseLinks(string root, string path)
    {
        for (var current = path; current != null && current.Length >= root.Length; current = Path.GetDirectoryName(current))
        {
            var info = new FileInfo(current);
            if (info.LinkTarget != null || (Directory.Exists(current) && new DirectoryInfo(current).LinkTarget != null))
                throw new IOException("A linked folder or file is in the way; nothing is copied through links.");
        }
    }

    private static bool SameBytes(string first, string second)
    {
        using var a = File.OpenRead(first);
        using var b = File.OpenRead(second);
        return a.Length == b.Length && SHA256.HashData(a).AsSpan().SequenceEqual(SHA256.HashData(b));
    }
}
