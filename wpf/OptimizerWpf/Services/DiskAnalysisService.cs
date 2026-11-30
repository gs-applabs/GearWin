using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace OptimizerWpf.Services
{
    // Roots (ρητό αίτημα χρήστη - δευτερεύον παράθυρο "περαιτέρω ανάλυσης"): ίδια πληροφορία με το
    // ps1's $categories[$k].Roots - τα root φακέλους της κατηγορίας, ώστε το drilldown παράθυρο να
    // μπορεί να σαρώσει ΤΟΥΣ ΙΔΙΟΥΣ φακέλους (π.χ. τα Steam/Epic/... roots για "Games") αντί να
    // μαντεύει. "Other" δεν έχει roots (δεν αντιστοιχεί σε συγκεκριμένο φάκελο) - ίδιο με το ps1.
    public record DiskCategory(string Name, double SizeGb, IReadOnlyList<string> Roots)
    {
        public IReadOnlyList<string> ExcludedRoots { get; init; } = Array.Empty<string>();
    }
    public record DiskAnalysisResult(double TotalUsedGb, IReadOnlyList<DiskCategory> Categories);
    public record DiskSubfolderSize(string Name, double SizeGb)
    {
        public string FullPath { get; init; } = "";
        public long Bytes { get; init; }
    }
    internal record DiskDrilldownSnapshot(IReadOnlyList<DiskSubfolderSize> Folders,
        IReadOnlyList<DiskSubfolderSize> Files, IReadOnlyList<DiskSubfolderSize> Types,
        long ObservedBytes, long FileCount, int FolderCount, int RetainedLimit);

    // C# port of the category-detection scan script embedded in Optimizer.ps1's
    // Start-DiskCategoryAnalysis (line ~18167) - same category roots (Steam/Epic/Origin/EA/GOG/
    // Ubisoft/Riot/Battle.net for Games, Program Files for Apps, the four known-folders for
    // Photos/Videos/Documents/Downloads, \Windows on the system drive), same "Other" = used space
    // minus everything categorized. Runs on a background thread (Task.Run from the caller) since
    // recursively summing file sizes across an entire drive can take a while, same reason the
    // WinForms version runs it as a whole separate headless process.
    public static class DiskAnalysisService
    {
        public static Task<DiskAnalysisResult> AnalyzeAsync(string driveLetter, System.Threading.CancellationToken ct = default) =>
            Task.Run(() => { _ct = ct; try { return Analyze(driveLetter); } finally { _ct = default; } }, ct);

        // Ακύρωση: το token ισχύει για το νήμα της ανάλυσης (ThreadStatic) ώστε οι βαθιές αναδρομικές
        // σαρώσεις να το ελέγχουν ανά αρχείο χωρίς να αλλάξουν όλες οι υπογραφές.
        [ThreadStatic] private static System.Threading.CancellationToken _ct;

        private static DiskAnalysisResult Analyze(string driveLetter)
        {
            var driveRoot = driveLetter.TrimEnd('\\') + "\\";
            var categories = new List<DiskCategory>();
            var usedRoots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            var gameRoots = new[]
            {
                Path.Combine(driveRoot, "Program Files (x86)", "Steam", "steamapps", "common"),
                Path.Combine(driveRoot, "Program Files", "Steam", "steamapps", "common"),
                Path.Combine(driveRoot, "SteamLibrary", "steamapps", "common"),
                Path.Combine(driveRoot, "XboxGames"),
                Path.Combine(driveRoot, "Program Files", "Epic Games"),
                Path.Combine(driveRoot, "Program Files (x86)", "Origin Games"),
                Path.Combine(driveRoot, "Program Files", "EA Games"),
                Path.Combine(driveRoot, "Program Files (x86)", "GOG Galaxy", "Games"),
                Path.Combine(driveRoot, "Program Files (x86)", "Ubisoft", "Ubisoft Game Launcher", "games"),
                Path.Combine(driveRoot, "Riot Games"),
                Path.Combine(driveRoot, "Program Files (x86)", "Battle.net"),
            }.Where(Directory.Exists).Distinct().ToList();

            void AddCategory(string name, IEnumerable<string> roots)
            {
                var canonical = CanonicalRoots(roots);
                var excluded = usedRoots.ToArray();
                var bytes = canonical.Sum(root => GetFolderSizeBytes(root, excluded));
                categories.Add(new DiskCategory(name, bytes / 1_073_741_824.0, canonical)
                    { ExcludedRoots = excluded });
                foreach (var root in canonical) usedRoots.Add(root);
            }

            AddCategory("Games", gameRoots);
            AddCategory("Apps", new[] { Path.Combine(driveRoot, "Program Files"),
                Path.Combine(driveRoot, "Program Files (x86)") }.Where(Directory.Exists));

            var picturesPath = UserFolderOnDrive(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), driveRoot);
            var videosPath = UserFolderOnDrive(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), driveRoot);
            var docsPath = UserFolderOnDrive(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), driveRoot);
            var dlPath = UserFolderOnDrive(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"), driveRoot);

            AddCategory("Photos", RootsOf(picturesPath));
            AddCategory("Videos", RootsOf(videosPath));
            AddCategory("Documents", RootsOf(docsPath));
            AddCategory("Downloads", RootsOf(dlPath));

            var isSystemDrive = string.Equals(driveRoot.TrimEnd('\\'), Path.GetPathRoot(Environment.SystemDirectory)?.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
            var winPath = isSystemDrive ? Path.Combine(driveRoot, "Windows") : null;
            AddCategory("Windows", RootsOf(winPath));

            var drive = new DriveInfo(driveRoot);
            var totalUsedBytes = drive.TotalSize - drive.TotalFreeSpace;
            var categorizedBytes = (long)(categories.Sum(c => c.SizeGb) * 1_073_741_824.0);
            var otherBytes = Math.Max(0, totalUsedBytes - categorizedBytes);
            categories.Add(new DiskCategory("Other", otherBytes / 1_073_741_824.0, Array.Empty<string>()));

            return new DiskAnalysisResult(Math.Round(totalUsedBytes / 1_073_741_824.0, 2), categories);
        }

        private static string? UserFolderOnDrive(string? folderPath, string driveRoot)
        {
            if (string.IsNullOrEmpty(folderPath) || !Directory.Exists(folderPath)) return null;
            var root = Path.GetPathRoot(folderPath);
            return string.Equals(root, driveRoot, StringComparison.OrdinalIgnoreCase) ? folderPath : null;
        }

        private static IReadOnlyList<string> RootsOf(string? path) =>
            path != null ? new[] { path } : Array.Empty<string>();

        // Port του Show-DiskCategoryDrilldown scan script (Optimizer.ps1 ~18397-18411): για κάθε root
        // φάκελο της κατηγορίας, αθροίζει το μέγεθος ΚΑΘΕ ΑΜΕΣΟΥ υποφακέλου (recursive άθροισμα
        // αρχείων μέσα του) - όχι το βαθύτερο δέντρο ξανά, μόνο ένα επίπεδο "πόσο χώρο πιάνει το
        // καθένα" - ταξινομημένο φθίνουσα, μέχρι 40 αποτελέσματα, ίδιο όριο με το ps1.
        public static Task<IReadOnlyList<DiskSubfolderSize>> DrilldownAsync(IReadOnlyList<string> roots, System.Threading.CancellationToken ct = default,
            IReadOnlyList<string>? excludedRoots = null) =>
            DrilldownFoldersAsync(roots, ct, excludedRoots);

        private static async Task<IReadOnlyList<DiskSubfolderSize>> DrilldownFoldersAsync(IReadOnlyList<string> roots,
            System.Threading.CancellationToken ct, IReadOnlyList<string>? excludedRoots) =>
            (await DetailedDrilldownAsync(roots, ct, excludedRoots).ConfigureAwait(false)).Folders;

        internal static Task<DiskDrilldownSnapshot> DetailedDrilldownAsync(IReadOnlyList<string> roots,
            System.Threading.CancellationToken ct, IReadOnlyList<string>? excludedRoots = null, int limit = 100) =>
            Task.Run(() => { _ct = ct; try { return Drilldown(roots, excludedRoots ?? Array.Empty<string>(), Math.Clamp(limit, 10, 100)); }
                finally { _ct = default; } }, ct);

        internal static IReadOnlyList<string> CanonicalRoots(IEnumerable<string> roots)
        {
            var result = new List<string>();
            foreach (var root in roots.Select(Path.GetFullPath).Select(Path.TrimEndingDirectorySeparator)
                .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(p => p.Length))
                if (!IsExcluded(root, result)) result.Add(root);
            return result;
        }

        private static bool IsExcluded(string path, IReadOnlyList<string> excluded) =>
            excluded.Any(root => string.Equals(Path.TrimEndingDirectorySeparator(path), root, StringComparison.OrdinalIgnoreCase)
                || MaintenancePaths.IsWithin(root, path));

        private static DiskDrilldownSnapshot Drilldown(IReadOnlyList<string> roots, IReadOnlyList<string> excluded, int limit)
        {
            var folders = new PriorityQueue<DiskSubfolderSize, long>();
            var files = new PriorityQueue<DiskSubfolderSize, long>();
            var types = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            long bytes = 0, fileCount = 0, overflow = 0;
            int folderCount = 0;
            const int typeLimit = 256;
            static DiskSubfolderSize Row(string name, string path, long size) =>
                new(name, size / 1073741824.0) { FullPath = path, Bytes = size };
            void Keep(PriorityQueue<DiskSubfolderSize, long> queue, DiskSubfolderSize row)
            {
                if (queue.Count < limit) queue.Enqueue(row, row.Bytes);
                else if (queue.TryPeek(out _, out long min) && row.Bytes > min) queue.EnqueueDequeue(row, row.Bytes);
            }
            void Observe(string file, long size)
            {
                bytes += size; fileCount++;
                if (size > 0) Keep(files, Row(Path.GetFileName(file), file, size));
                var extension = Path.GetExtension(file);
                if (extension.Length > 64) { overflow += size; return; }
                if (types.TryGetValue(extension, out var old)) types[extension] = old + size;
                else if (types.Count < typeLimit) types[extension] = size;
                else overflow += size;
            }
            foreach (var root in CanonicalRoots(roots))
            {
                _ct.ThrowIfCancellationRequested();
                if (IsExcluded(root, excluded) || !MaintenancePaths.IsOrdinaryLocalPath(root, allowRemovable: true)) continue;
                // Include files immediately within each root, not just folders.
                foreach (var file in EnumerateSafely(() => Directory.EnumerateFiles(root, "*", ScanOptions)))
                    if (TryReadFileSize(file, out long size)) Observe(file, size);
                foreach (var sub in SafeEnumerateDirectories(root))
                {
                    if (IsExcluded(sub, excluded)) continue;
                    var size = GetFolderSizeBytes(sub, excluded, Observe);
                    folderCount++;
                    if (size > 0) Keep(folders, Row(Path.GetFileName(sub), sub, size));
                }
            }
            var typeRows = types.Select(pair => Row(pair.Key, "", pair.Value)).ToList();
            if (overflow > 0) typeRows.Add(Row("*", "", overflow));
            static DiskSubfolderSize[] Sorted(PriorityQueue<DiskSubfolderSize, long> queue) =>
                queue.UnorderedItems.Select(x => x.Element).OrderByDescending(x => x.Bytes).ThenBy(x => x.FullPath, StringComparer.OrdinalIgnoreCase).ToArray();
            return new(Sorted(folders), Sorted(files), typeRows.OrderByDescending(x => x.Bytes).ToArray(), bytes, fileCount, folderCount, limit);
        }

        private static bool TryReadFileSize(string file, out long size)
        {
            size = 0;
            try
            {
                var info = new FileInfo(file);
                if ((info.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0) return false;
                size = info.Length;
                return size >= 0;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
        }

        internal static long GetFolderSizeBytes(string? path, IReadOnlyList<string>? excluded = null, Action<string, long>? observe = null)
        {
            if (string.IsNullOrEmpty(path) || !MaintenancePaths.IsOrdinaryLocalPath(path, allowRemovable: true)) return 0;
            long sum = 0;
            foreach (var file in SafeEnumerateFiles(path, excluded ?? Array.Empty<string>()))
            {
                _ct.ThrowIfCancellationRequested();
                if (TryReadFileSize(file, out long size)) { sum += size; observe?.Invoke(file, size); }
            }
            return sum;
        }

        // Get-ChildItem -Recurse -ErrorAction SilentlyContinue's equivalent - individual
        // access-denied subfolders (many exist under Program Files/Windows) must not abort the
        // whole scan, matching the PowerShell version's -ErrorAction SilentlyContinue.
        private static readonly EnumerationOptions ScanOptions = new()
        {
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint,
            RecurseSubdirectories = false
        };

        private static IEnumerable<string> SafeEnumerateFiles(string root, IReadOnlyList<string> excluded)
        {
            var stack = new Stack<string>();
            stack.Push(root);
            while (stack.Count > 0)
            {
                _ct.ThrowIfCancellationRequested();
                var dir = stack.Pop();
                if (!IsOrdinaryDirectory(dir) || IsExcluded(dir, excluded)) continue;
                foreach (var file in EnumerateSafely(() => Directory.EnumerateFiles(dir, "*", ScanOptions)))
                {
                    _ct.ThrowIfCancellationRequested();
                    yield return file;
                }
                foreach (var sub in SafeEnumerateDirectories(dir))
                {
                    _ct.ThrowIfCancellationRequested();
                    stack.Push(sub);
                }
            }
        }

        private static bool IsOrdinaryDirectory(string path)
        {
            try { return (File.GetAttributes(path) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) == FileAttributes.Directory; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
        }

        private static IEnumerable<string> EnumerateSafely(Func<IEnumerable<string>> source)
        {
            IEnumerator<string> iterator;
            try { iterator = source().GetEnumerator(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { yield break; }
            using (iterator)
            {
                while (true)
                {
                    _ct.ThrowIfCancellationRequested();
                    bool more;
                    try { more = iterator.MoveNext(); }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { yield break; }
                    if (!more) yield break;
                    yield return iterator.Current;
                }
            }
        }

        private static IEnumerable<string> SafeEnumerateDirectories(string root) =>
            IsOrdinaryDirectory(root)
                ? EnumerateSafely(() => Directory.EnumerateDirectories(root, "*", ScanOptions))
                : Array.Empty<string>();
    }
}
