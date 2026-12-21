using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Microsoft.Win32;

namespace OptimizerWpf.Services
{
    public record HealthIssue(string Title, string FixType)
    {
        public string? SubjectKey { get; init; }
        internal string? TitleKey { get; init; }
        internal string? TitleArgument { get; init; }
        internal string? TitleSuffixKey { get; init; }

        internal static HealthIssue Localized(string fixType, string titleKey, string? argument = null,
            string? suffixKey = null, string? subjectKey = null)
        {
            var issue = new HealthIssue("", fixType)
            {
                TitleKey = titleKey, TitleArgument = argument, TitleSuffixKey = suffixKey, SubjectKey = subjectKey
            };
            return issue with { Title = issue.TitleFor(LanguageService.Current) };
        }

        internal IEnumerable<StatusService.Part> TitleStatusParts()
        {
            if (TitleKey == null)
            {
                yield return StatusService.Part.Literal(Title);
                yield break;
            }
            if (FixType == "Unknown" && SubjectKey != null)
            {
                yield return StatusService.Part.FormatKey(TitleKey, SubjectKey);
                yield break;
            }
            yield return StatusService.Part.Key(TitleKey);
            if (TitleSuffixKey != null)
            {
                yield return StatusService.Part.Literal(TitleArgument ?? "");
                yield return StatusService.Part.Key(TitleSuffixKey);
            }
        }

        internal string TitleFor(string language)
        {
            if (TitleKey == null) return Title;
            string Translate(string key)
            {
                var catalog = LanguageService.AllTranslations;
                return catalog.TryGetValue(language, out var dict) && dict.TryGetValue(key, out var value) ? value
                    : catalog["el"].TryGetValue(key, out var fallback) ? fallback : key;
            }
            var title = Translate(TitleKey);
            if (FixType == "Unknown" && SubjectKey != null)
                return string.Format(title, Translate(SubjectKey));
            if (TitleSuffixKey != null)
                return title + TitleArgument + Translate(TitleSuffixKey);
            return title;
        }
    }
    public record HealthComponent(string SubjectKey, int Maximum, int? Points);
    public record HealthResult(int Score, IReadOnlyList<HealthIssue> Issues)
    {
        public IReadOnlyList<HealthComponent> Components { get; init; } = Array.Empty<HealthComponent>();
        internal int SnapshotGeneration { get; init; } = -1;
        internal string? SnapshotLanguage { get; init; }
        public bool IsComplete => !Issues.Any(i => i.FixType == "Unknown") && Components.All(c => c.Points.HasValue);
        public string DisplayScore => IsComplete ? Score.ToString() : "—";
        // Evidence coverage is the weight of observed checks, not a probability of health.
        public int EvidenceWeight => Components.Where(c => c.Points.HasValue).Sum(c => c.Maximum);
        public int TotalEvidenceWeight => Components.Sum(c => c.Maximum);
        public double EvidenceCoveragePercent => TotalEvidenceWeight > 0 ? 100.0 * EvidenceWeight / TotalEvidenceWeight : 0;
        internal string CoverageDescription => TotalEvidenceWeight == 0 ? "" :
            string.Format(LanguageService.T("Health_WeightedCoverage"), EvidenceWeight, TotalEvidenceWeight, Components.Count(c => c.Points.HasValue), Components.Count);
        // A confirmed storage-device failure or disabled protection must not
        // be masked by unrelated healthy checks. This is a conservative product
        // scoring policy, not a probability of failure.
        public bool HasCriticalIssue => Issues.Any(HealthScoreService.IsCritical);
        public string EvidenceRange => Components.Count == 0 ? "—" :
            $"{HealthScoreService.ApplyCriticalLimit(Components.Sum(c => c.Points ?? 0), HasCriticalIssue)}–{HealthScoreService.ApplyCriticalLimit(Components.Sum(c => c.Points ?? c.Maximum), HasCriticalIssue)}/100";
        public string ScoreAdjustment => IsComplete && Components.Count != 0 && Components.Sum(c => c.Points ?? 0) > Score
            ? $"Σ {Components.Sum(c => c.Points ?? 0)} → {Score}/100" : "";
        public string ScoreExplanation => IsComplete ? ScoreAdjustment : EvidenceRange;
        // Missing checks cannot justify a numeric score. Keep the last complete result separate.
    }

    // Direct C# port of Get-SystemHealthScore from Optimizer.ps1 (line ~17852) - same checks, same
    // score deductions, same v2.8.2 fix (PendingFileRenameOperations removed from the reboot check -
    // see the comment on PendingReboot below for why).
    public static class HealthScoreService
    {
        private static readonly object SnapshotGate = new();
        private static HealthResult? _cached;
        private static long _cachedAt;
        private static string? _cachedLanguage;
        private static int _generation;
        private static int _cachedGeneration;
        internal static bool IsFresh(long now, long then) => now >= then && now - then < 15000;

        public static HealthResult Compute() => GetSnapshot(false);
        public static HealthResult ComputeFresh() => GetSnapshot(true);
        private static readonly object AsyncGate = new();
        private static System.Threading.Tasks.Task<HealthResult>? _sharedScan;

        internal static System.Threading.Tasks.Task<HealthResult> ComputeAsync(bool fresh = false, CorePriority priority = CorePriority.User)
        {
            // One automatic snapshot even if many views were opened during a repair.
            // Explicit refresh still retains its fresh semantics and is bounded by the core.
            if (fresh) return GearWinCore.RunAsync(CoreWork.HealthScan, () => System.Threading.Tasks.Task.Run(() => GetSnapshot(true)), priority);
            lock (AsyncGate)
            {
                if (_sharedScan is { IsCompleted: false }) return _sharedScan;
                return _sharedScan = GearWinCore.RunAsync(CoreWork.HealthScan, () => System.Threading.Tasks.Task.Run(() => GetSnapshot(false)), priority);
            }
        }
        internal static event Action<HealthResult>? SnapshotAvailable;
        internal static event Action? Invalidated;

        public static void Invalidate()
        {
            System.Threading.Interlocked.Increment(ref _generation);
            var handlers = Invalidated;
            if (handlers != null)
                foreach (Action handler in handlers.GetInvocationList())
                    try { handler(); } catch (Exception ex) { System.Diagnostics.Trace.TraceWarning("Health invalidation: " + ex.GetType().Name); }
        }

        internal static bool IsCurrent(HealthResult result) =>
            result.SnapshotGeneration == System.Threading.Volatile.Read(ref _generation) &&
            result.SnapshotLanguage == LanguageService.Current;

        private static void Publish(HealthResult result)
        {
            if (!IsCurrent(result)) return;
            var handlers = SnapshotAvailable;
            if (handlers == null) return;
            foreach (Action<HealthResult> handler in handlers.GetInvocationList())
                try { handler(result); } catch (Exception ex) { System.Diagnostics.Trace.TraceWarning("Health subscriber: " + ex.GetType().Name); }
        }

        private static HealthResult GetSnapshot(bool fresh)
        {
            // One set of WMI checks for simultaneous Home, hero and shell requests.
            lock (SnapshotGate)
            {
                var language = LanguageService.Current;
                var generation = System.Threading.Volatile.Read(ref _generation);
                if (!fresh && _cached != null && _cachedLanguage == language && _cachedGeneration == generation && IsFresh(Environment.TickCount64, _cachedAt))
                {
                    Publish(_cached);
                    return _cached;
                }
                var raw = ComputeCore();
                var result = raw with
                {
                    Issues = raw.Issues.Select(issue => issue with { Title = issue.TitleFor(language) }).ToArray(),
                    SnapshotGeneration = generation, SnapshotLanguage = language
                };
                _cached = result;
                _cachedAt = Environment.TickCount64;
                _cachedLanguage = language;
                _cachedGeneration = generation;
                Publish(result);
                return result;
            }
        }

        private static HealthResult ComputeCore()
        {
            var checks = new Func<(int Delta, HealthIssue? Issue)>[]
            {
                CheckSystemDriveSpace,
                CheckPendingReboot,
                CheckDefender,
                CheckStartupCount,
                CheckRestorePoints,
                CheckSecurityUpdates,
                CheckSmart,
            };

            // ΝΕΟ - βελτίωση απόδοσης: οι 5 έλεγχοι είναι πλήρως ανεξάρτητοι μεταξύ τους - κανένας δεν
            // διαβάζει το αποτέλεσμα κάποιου άλλου. Δύο από αυτούς (Defender, Restore Points) κάνουν
            // WMI ερωτήματα που μπορούν να πάρουν αισθητό χρόνο· τρέχοντάς τους παράλληλα αντί για
            // σειριακά, ο συνολικός χρόνος καθορίζεται από τον ΠΙΟ αργό έλεγχο αντί από το άθροισμα
            // όλων. AsOrdered() διατηρεί την ίδια σειρά ευρημάτων με πριν (σειριακά) για προβλέψιμη
            // εμφάνιση, χωρίς επιπλέον κόστος αφού είναι ήδη μόνο 5 στοιχεία.
            var results = checks.AsParallel().AsOrdered().WithDegreeOfParallelism(Math.Clamp(PerformanceProfileService.Current.MaxParallelScans, 1, 3)).Select((check, index) => RunProbe(check, index)).ToList();

            var components = BuildComponents(results);
            var issues = results.Where(r => r.Issue != null).Select(r => r.Issue!).ToList();
            var score = ApplyCriticalLimit(components.Sum(c => c.Points ?? 0), issues.Any(IsCritical));
            return new HealthResult(score, issues) { Components = components };
        }

        internal const int CriticalScoreCeiling = 49;
        internal static bool IsCritical(HealthIssue issue) =>
            issue.FixType == "Defender" || (issue.FixType == "Review" && issue.TitleKey == "Home_DiskSmartWarning");
        internal static int ApplyCriticalLimit(int points, bool critical) =>
            Math.Clamp(points, 0, critical ? CriticalScoreCeiling : 100);

        // A failing individual probe must not discard the other independent evidence.
        internal static (int Delta, HealthIssue? Issue) RunProbe(Func<(int Delta, HealthIssue? Issue)> check, int index)
        {
            string[] subjects = { "HealthData_DiskSpace", "HealthData_PendingReboot", "HealthData_Antivirus",
                "HealthData_StartupEntries", "HealthData_RestorePoints", "WU_Security", "SMART" };
            try { return check(); }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceWarning("Health probe " + index + ": " + ex.GetType().Name);
                return Unknown(subjects[index]);
            }
        }

        // Explicit weights for the legacy five-probe and current seven-probe models. Missing evidence
        // never contributes points and still suppresses the aggregate display.
        internal static IReadOnlyList<HealthComponent> BuildComponents(IReadOnlyList<(int Delta, HealthIssue? Issue)> results)
        {
            string[] keys = results.Count == 5
                ? new[] { "HealthData_DiskSpace", "HealthData_PendingReboot", "HealthData_Antivirus", "HealthData_StartupEntries", "HealthData_RestorePoints" }
                : new[] { "HealthData_DiskSpace", "HealthData_PendingReboot", "HealthData_Antivirus", "HealthData_StartupEntries", "HealthData_RestorePoints", "WU_Security", "SMART" };
            int[] weights = results.Count == 5 ? new[] { 25, 20, 30, 10, 15 } : new[] { 20, 10, 25, 5, 10, 15, 15 };
            int[] previousMax = results.Count == 5 ? new[] { 25, 10, 20, 10, 10 } : new[] { 25, 10, 20, 10, 10, 15, 15 };
            if (results.Count != keys.Length) throw new ArgumentException("Unexpected health probe count.");
            return results.Select((r, i) => new HealthComponent(keys[i], weights[i],
                r.Issue?.FixType == "Unknown" ? null : (int?)Math.Clamp(weights[i] +
                    (int)Math.Round((double)r.Delta * weights[i] / previousMax[i]), 0, weights[i]))).ToArray();
        }

        private static (int Delta, HealthIssue? Issue) Unknown(string subjectKey)
            => (0, HealthIssue.Localized("Unknown", "HealthData_Insufficient", subjectKey: subjectKey));

        private static (int Delta, HealthIssue? Issue) CheckSecurityUpdates() =>
            EvaluateSecurityUpdates(WindowsUpdateService.ReadSecurityUpdateEvidence());

        internal static (int Delta, HealthIssue? Issue) EvaluateSecurityUpdates(int? count) =>
            count == null || count < 0 ? Unknown("WU_Security") :
            count == 0 ? (0, null) : (-15, HealthIssue.Localized("Review", "Home_UpdatesWindows"));

        private static (int Delta, HealthIssue? Issue) CheckSmart()
        {
            try
            {
                var drive = Path.GetPathRoot(Environment.SystemDirectory);
                return EvaluateSmart(drive == null ? null : HomeDiskMetadataService.ReadSystemSmartAsync(drive).GetAwaiter().GetResult());
            }
            catch { return Unknown("SMART"); }
        }

        internal static (int Delta, HealthIssue? Issue) EvaluateSmart(bool? healthy) =>
            healthy == null ? Unknown("SMART") :
            healthy == true ? (0, null) : (-15, HealthIssue.Localized("Review", "Home_DiskSmartWarning"));

        private static (int Delta, HealthIssue? Issue) CheckSystemDriveSpace()
        {
            try
            {
                var sysRoot = Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";
                var drive = new DriveInfo(sysRoot);
                if (!drive.IsReady || drive.TotalSize <= 0) return Unknown("HealthData_DiskSpace");

                var freePct = 100.0 * drive.TotalFreeSpace / drive.TotalSize;
                if (freePct < 10)
                    return (-25, HealthIssue.Localized("Storage", "HealthScore_DiskAlmostFull"));
                if (freePct < 20)
                    return (-10, HealthIssue.Localized("Storage", "HealthScore_DiskLowSpace"));
            }
            catch { return Unknown("HealthData_DiskSpace"); }
            return (0, null);
        }

        private static (int Delta, HealthIssue? Issue) CheckPendingReboot()
        {
            // v2.8.2 root-cause fix carried over from Optimizer.ps1: PendingFileRenameOperations was
            // live-verified to be a generic delayed-file-cleanup mechanism used by dozens of unrelated
            // installers (Office Click-to-Run, Xbox/GamingServices, etc.), NOT a reliable "Windows
            // Update reboot pending" signal - it produced a real false positive on the dev machine
            // used to test the original fix. Only the two servicing-stack-specific keys are checked.
            return SecurityStatusService.ReadPendingReboot() switch
            {
                true => (-10, HealthIssue.Localized("Restart", "HealthScore_RebootPending")),
                false => (0, null),
                _ => Unknown("HealthData_PendingReboot")
            };
        }

        // Fixed read-only query. An unavailable provider is not evidence that
        // protection is disabled. Share the existing bounded metadata runner.
        private const string AntivirusQuery = @"
[Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false)
$defender = @(Get-CimInstance -Namespace 'root\Microsoft\Windows\Defender' -ClassName MSFT_MpComputerStatus -ErrorAction Stop)
if ($defender.Count -ne 1 -or $defender[0].RealTimeProtectionEnabled -isnot [bool]) { throw 'Defender status unavailable' }
$other = $null
if (-not $defender[0].RealTimeProtectionEnabled) {
    try {
        $other = @(Get-CimInstance -Namespace 'root\SecurityCenter2' -ClassName AntiVirusProduct -ErrorAction Stop |
            Select-Object displayName, productState)
    } catch { $other = $null }
}
ConvertTo-Json -InputObject ([PSCustomObject]@{ RealTimeProtectionEnabled = $defender[0].RealTimeProtectionEnabled; Products = $other }) -Depth 4 -Compress
";

        [System.Runtime.InteropServices.DllImport("wscapi.dll", ExactSpelling = true)]
        private static extern int WscGetSecurityProviderHealth(uint providers, out int health);

        // S_FALSE means the WSC service is unavailable, not proof of poor protection.
        internal static bool IsConfirmedHealthyAntivirus(int hr, int health) => hr == 0 && health == 0;

        // Share the bounded native antivirus probe across Health Score and Security Center.
        // No new timer or provider worker. Invalidating health evidence also retires this cache.
        private static readonly object AntivirusGate = new();
        private static (int Delta, HealthIssue? Issue)? _antivirusEvidence;
        private static long _antivirusAt;
        private static int _antivirusGeneration = -1;

        private static (int Delta, HealthIssue? Issue) CheckDefender() => ReadAntivirusEvidence();

        internal static (int Delta, HealthIssue? Issue) ReadAntivirusEvidence()
        {
            lock (AntivirusGate)
            {
                var generation = System.Threading.Volatile.Read(ref _generation);
                if (_antivirusEvidence.HasValue && _antivirusGeneration == generation &&
                    IsFresh(Environment.TickCount64, _antivirusAt))
                    return _antivirusEvidence.Value;
                var evidence = ReadAntivirusCore();
                _antivirusEvidence = evidence;
                _antivirusGeneration = generation;
                _antivirusAt = Environment.TickCount64;
                return evidence;
            }
        }

        private static (int Delta, HealthIssue? Issue) ReadAntivirusCore()
        {
            try
            {
                try
                {
                    if (IsConfirmedHealthyAntivirus(WscGetSecurityProviderHealth(4, out var health), health)) return (0, null);
                }
                catch (DllNotFoundException) { }
                catch (EntryPointNotFoundException) { }
                var query = RecoveryMetadataProbe.ReadPowerShellQueryAsync(AntivirusQuery,
                    TimeSpan.FromSeconds(25), 32768).GetAwaiter().GetResult();
                return query.Success ? EvaluateAntivirusInventory(query.Output) :
                    Unknown("HealthData_Antivirus");
            }
            catch { return Unknown("HealthData_Antivirus"); }
        }

        internal static (int Delta, HealthIssue? Issue) EvaluateAntivirusInventory(string json)
        {
            try
            {
                using var document = JsonDocument.Parse(json);
                var root = document.RootElement;
                if (root.ValueKind != JsonValueKind.Object ||
                    !root.TryGetProperty("RealTimeProtectionEnabled", out var enabled) ||
                    enabled.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                    return Unknown("HealthData_Antivirus");
                if (enabled.GetBoolean()) return (0, null);
                if (!root.TryGetProperty("Products", out var products) || products.ValueKind != JsonValueKind.Array)
                    return Unknown("HealthData_OtherAntivirus");

                string? active = null;
                foreach (var product in products.EnumerateArray())
                {
                    if (product.ValueKind != JsonValueKind.Object ||
                        !product.TryGetProperty("displayName", out var nameValue) || nameValue.ValueKind != JsonValueKind.String ||
                        !product.TryGetProperty("productState", out var stateValue) || !stateValue.TryGetInt32(out int state) ||
                        state < 0 || state > 0xFFFFFF)
                        return Unknown("HealthData_OtherAntivirus");
                    var name = nameValue.GetString();
                    if (string.IsNullOrWhiteSpace(name) || name.Length > 256 || name.Any(char.IsControl))
                        return Unknown("HealthData_OtherAntivirus");
                    if (name.Contains("Windows Defender", StringComparison.OrdinalIgnoreCase) ||
                        name.Contains("Microsoft Defender", StringComparison.OrdinalIgnoreCase)) continue;
                    // Retain the existing Security Center registration heuristic.
                    // This is a reported state, not independent proof of AV efficacy.
                    if (((state >> 8) & 0xFF) is 0x10 or 0x11) active ??= name;
                }

                // The WSC fast path already accepts verified healthy third-party AV.
                // A registration bit alone is not proof of effective protection;
                // do not deduct points merely because Defender is passive.
                if (active != null)
                    return Unknown("HealthData_OtherAntivirus");
                return (-20, HealthIssue.Localized("Defender", "HealthScore_DefenderOff"));
            }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException or ArgumentException)
            { return Unknown("HealthData_Antivirus"); }
        }

        private static (int Delta, HealthIssue? Issue) CheckStartupCount()
        {
            try
            {
                var startupCount = 0;
                foreach (var (hive, path) in new[]
                         {
                             (Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run"),
                             (Registry.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run"),
                         })
                {
                    using var key = hive.OpenSubKey(path);
                    if (key != null) startupCount += key.GetValueNames().Length;
                }

                if (startupCount > 15)
                {
                    // Count alone is a tuning suggestion, not a health failure.
                    return (0, HealthIssue.Localized("Startup", "HealthScore_TooManyStartupPrefix",
                        startupCount.ToString(System.Globalization.CultureInfo.InvariantCulture), "HealthScore_TooManyStartupSuffix"));
                }
            }
            catch { return Unknown("HealthData_StartupEntries"); }
            return (0, null);
        }

        private static (int Delta, HealthIssue? Issue) CheckRestorePoints()
        {
            try
            {
                // Reuse the same bounded, dispatcher-independent inventory used by
                // recovery tools. No duplicate WMI provider connection or empty-on-error.
                var points = SystemService.ListRestorePointsAsync().GetAwaiter().GetResult();
                return EvaluateRestoreInventory(points, DateTime.Now);
            }
            catch { return Unknown("HealthData_RestorePoints"); }
        }

        internal static (int Delta, HealthIssue? Issue) EvaluateRestoreInventory(
            IReadOnlyList<RestorePointInfo> points, DateTime now)
        {
            if (points.Any(p => p.CreationTime == default || p.CreationTime > now))
                return Unknown("HealthData_RestorePoints");
            if (points.Count == 0)
                return (-10, HealthIssue.Localized("RestorePoint", "HealthScore_NoRestorePointFound"));
            if ((now - points.Max(p => p.CreationTime)).TotalDays > 30)
                return (-5, HealthIssue.Localized("RestorePoint", "HealthScore_NoRecentRestorePoint"));
            return (0, null);
        }
    }
}
