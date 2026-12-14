using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using System.Threading;
using System.Security.Cryptography;

namespace OptimizerWpf.Services
{
    public record ViveFeature(string Title, string[] Ids, string Tooltip)
    {
        internal string? TitleKey { get; init; }
    }
    public enum ViveFeatureState { Enabled, Disabled, NotFound, Unknown, Default, Mixed }

    // Configured states, not proof that the Windows component is executing.
    internal sealed record ViveConfigurationObservation(ViveFeatureState Runtime, ViveFeatureState Boot,
        ViveFeatureState RuntimeUser, ViveFeatureState BootUser)
    {
        internal static readonly ViveConfigurationObservation Unknown = new(
            ViveFeatureState.Unknown, ViveFeatureState.Unknown, ViveFeatureState.Unknown, ViveFeatureState.Unknown);
        internal bool StoreMismatch =>
            (Runtime is ViveFeatureState.Enabled or ViveFeatureState.Disabled) &&
            (Boot is ViveFeatureState.Enabled or ViveFeatureState.Disabled) && Runtime != Boot;
    }

    // Port του Optimizer.ps1's ViVeTool integration (~17378-17709) - "Κρυφές/Πειραματικές
    // Λειτουργίες Windows". Κατεβάζει αυτόματα το vivetool.exe από το επίσημο GitHub repo
    // (thebookisclosed/ViVe) αν δεν υπάρχει ήδη τοπικά.
    public static class ViveToolService
    {
        // Ίδια curated λίστα με το ps1 original (10 feature groups, ~17655-17664). Property αντί για
        // readonly field ώστε να ξαναχτίζεται (με τρέχουσα γλώσσα) κάθε φορά που ανοίγει το
        // ViveToolWindow (ρητό αίτημα χρήστη: "μετάφρασε τα όλα" - συμπεριλαμβανομένου αυτού).
        public static IReadOnlyList<ViveFeature> CuratedFeatures => new[]
        {
            new ViveFeature(LanguageService.T("Vive_F1Title"), ViveFeatureDependencies.IdsFor(1), LanguageService.T("Vive_F1Tip")) { TitleKey = "Vive_F1Title" },
            new ViveFeature(LanguageService.T("Vive_F2Title"), ViveFeatureDependencies.IdsFor(2), LanguageService.T("Vive_F2Tip")) { TitleKey = "Vive_F2Title" },
            new ViveFeature(LanguageService.T("Vive_F3Title"), ViveFeatureDependencies.IdsFor(3), LanguageService.T("Vive_F3Tip")) { TitleKey = "Vive_F3Title" },
            new ViveFeature(LanguageService.T("Vive_F4Title"), ViveFeatureDependencies.IdsFor(4), LanguageService.T("Vive_F4Tip")) { TitleKey = "Vive_F4Title" },
            new ViveFeature(LanguageService.T("Vive_F5Title"), ViveFeatureDependencies.IdsFor(5), LanguageService.T("Vive_F5Tip")) { TitleKey = "Vive_F5Title" },
            new ViveFeature(LanguageService.T("Vive_F6Title"), ViveFeatureDependencies.IdsFor(6), LanguageService.T("Vive_F6Tip")) { TitleKey = "Vive_F6Title" },
            new ViveFeature(LanguageService.T("Vive_F7Title"), ViveFeatureDependencies.IdsFor(7), LanguageService.T("Vive_F7Tip")) { TitleKey = "Vive_F7Title" },
            new ViveFeature(LanguageService.T("Vive_F8Title"), ViveFeatureDependencies.IdsFor(8), LanguageService.T("Vive_F8Tip")) { TitleKey = "Vive_F8Title" },
            new ViveFeature(LanguageService.T("Vive_F9Title"), ViveFeatureDependencies.IdsFor(9), LanguageService.T("Vive_F9Tip")) { TitleKey = "Vive_F9Title" },
            new ViveFeature(LanguageService.T("Vive_F10Title"), ViveFeatureDependencies.IdsFor(10), LanguageService.T("Vive_F10Tip")) { TitleKey = "Vive_F10Title" },
            // REQ-570-10: δεν υπάρχει επίσημο feed για ViVeTool IDs (κανένα δεν υπάρχει, δημόσια
            // τεκμηρίωση/κοινότητα είναι η μόνη πηγή παντού) - "sync" σημαίνει περιοδική ενημέρωση
            // αυτής της curated λίστας από αξιόπιστη δημόσια πηγή (pureinfotech.com/vivetool-codes,
            // ενημερώθηκε 2026-09-29), ΟΧΙ αυτόματο live feed. Επιλέχθηκαν GA-track (όχι μόνο
            // Insider-only) χαρακτηριστικά, μεγαλύτερης εφαρμοσιμότητας.
            new ViveFeature(LanguageService.T("Vive_F11Title"), ViveFeatureDependencies.IdsFor(11), LanguageService.T("Vive_F11Tip")) { TitleKey = "Vive_F11Title" },
            new ViveFeature(LanguageService.T("Vive_F12Title"), ViveFeatureDependencies.IdsFor(12), LanguageService.T("Vive_F12Tip")) { TitleKey = "Vive_F12Title" },
            new ViveFeature(LanguageService.T("Vive_F13Title"), ViveFeatureDependencies.IdsFor(13), LanguageService.T("Vive_F13Tip")) { TitleKey = "Vive_F13Title" },
            new ViveFeature(LanguageService.T("Vive_F14Title"), ViveFeatureDependencies.IdsFor(14), LanguageService.T("Vive_F14Tip")) { TitleKey = "Vive_F14Title" },
            new ViveFeature(LanguageService.T("Vive_F15Title"), ViveFeatureDependencies.IdsFor(15), LanguageService.T("Vive_F15Tip")) { TitleKey = "Vive_F15Title" },
        };

        // ΔΙΟΡΘΩΣΗ: το ViVeTool κατεβαίνει πλέον σε δικό του φάκελο χρήστη (%LocalAppData%\OptimizerWpf\tools\vivetool).
        // Πριν αντιγραφόταν στον φάκελο εγκατάστασης της ίδιας της εφαρμογής (Program Files — χωρίς δικαιώματα εγγραφής
        // σε μη-admin) ΜΑΖΙ με ΟΛΑ τα .dll του zip, που μπορούσαν να αντικαταστήσουν ομώνυμα assemblies του GearWin
        // (π.χ. System.*.dll) και να το σπάσουν.
        // ΑΣΦΑΛΕΙΑ (έλεγχος ευπαθειών): το vivetool.exe τρέχει ΜΕ ΥΨΗΛΑ ΔΙΚΑΙΩΜΑΤΑ. Ο φάκελος στο %LocalAppData% είναι
        // εγγράψιμος από κάθε μη-elevated διεργασία του χρήστη (θα μπορούσε να αντικαταστήσει το exe → privilege
        // escalation χωρίς UAC). Τώρα ζει στο %ProgramData%\GearWin με ACL μόνο-Administrators/SYSTEM εγγραφής
        // (οι Users έχουν μόνο ανάγνωση/εκτέλεση), και το zip ΔΕΝ περνά ποτέ από το %TEMP% (εξαγωγή από τη μνήμη).
        /// <summary>Ακριβής έλεγχος host: github.com / *.github.com / *.githubusercontent.com (ΟΧΙ απλό EndsWith - το "evilgithub.com" θα περνούσε).</summary>
        internal static bool IsGitHubHost(string host) =>
            host.Equals("github.com", StringComparison.OrdinalIgnoreCase) ||
            host.EndsWith(".github.com", StringComparison.OrdinalIgnoreCase) ||
            host.Equals("githubusercontent.com", StringComparison.OrdinalIgnoreCase) ||
            host.EndsWith(".githubusercontent.com", StringComparison.OrdinalIgnoreCase);

        internal const int MaxArchiveBytes = 5 * 1024 * 1024;
        private const long MaxExtractedBytes = 30 * 1024 * 1024;

        // SHA-256 of ViVeTool v0.3.4, as published independently by the winget and Scoop
        // manifests. That release has no digest on GitHub itself.
        internal const string PinnedToolTag = "v0.3.4";
        private static readonly string[] KnownArchives =
        {
            "cc27f073f3fe5dd2c3d947faf558fd4b2f8e34454f812689b0d65ee8a52e4147", // IntelAmd
            "30ad9a4912686355bfce60e1d7bef608735475b7e2160d67418eed8f5e3ba8c7", // SnapdragonArm64
        };

        // The tool runs elevated, so an archive nothing vouches for is refused.
        internal static bool IsVerifiedArchive(byte[] bytes, string? publishedDigest, IReadOnlyList<string>? known = null)
        {
            if (bytes.Length == 0 || bytes.Length > MaxArchiveBytes) return false;
            var actual = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes));
            if (publishedDigest != null && publishedDigest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
                return actual.Equals(publishedDigest["sha256:".Length..], StringComparison.OrdinalIgnoreCase);
            return (known ?? KnownArchives).Contains(actual, StringComparer.OrdinalIgnoreCase);
        }

        internal static bool MatchesPinnedToolAsset(string tag, string name, string? url, string architecture) =>
            tag == PinnedToolTag && architecture is "IntelAmd" or "SnapdragonArm64" &&
            string.Equals(name, $"ViVeTool-{PinnedToolTag}-{architecture}.zip", StringComparison.Ordinal) &&
            GitHubReleaseClient.IsExactAssetUrl(url, "thebookisclosed", "ViVe", tag, name);

        private static string RootDir => SecureStorage.RootDir;
        private static string ToolsParent => Path.Combine(RootDir, "tools");
        // Keep old installations untouched, but never execute an older
        // directory whose manifest does not prove the pinned protocol.
        private static string ToolsDir => Path.Combine(ToolsParent, "vivetool-pinned-034-" +
            (CurrentToolArchitecture() ?? "unsupported"));
        private static string? CurrentToolArchitecture() =>
            System.Runtime.InteropServices.RuntimeInformation.OSArchitecture switch
            {
                System.Runtime.InteropServices.Architecture.Arm64 => "SnapdragonArm64",
                System.Runtime.InteropServices.Architecture.X64 or System.Runtime.InteropServices.Architecture.X86 => "IntelAmd",
                _ => null
            };

        internal sealed record ToolManifest(string Tag, string Architecture, string ArchiveSha256,
            Dictionary<string, string> Files);

        internal static bool ValidToolManifest(ToolManifest manifest, string architecture)
        {
            if (manifest.Tag != PinnedToolTag || manifest.Architecture != architecture ||
                architecture is not ("IntelAmd" or "SnapdragonArm64") ||
                !string.Equals(manifest.ArchiveSha256, KnownArchives[architecture == "IntelAmd" ? 0 : 1], StringComparison.OrdinalIgnoreCase) ||
                manifest.Files == null || manifest.Files.Count is 0 or > 64) return false;
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (name, hash) in manifest.Files)
                if (!SuiteInstallerService.IsPlainFileName(name) || name.Equals(ManifestName, StringComparison.OrdinalIgnoreCase) ||
                    !names.Add(name) || hash == null || hash.Length != 64 || !hash.All(Uri.IsHexDigit)) return false;
            return names.Contains("vivetool.exe");
        }
        private static void SecureDirectory(string dir) => SecureStorage.SecureDirectory(dir);
        private static string ExePath => Path.Combine(ToolsDir, "vivetool.exe");
        private const string ManifestName = "gearwin-verified-files.json";
        private static readonly SemaphoreSlim InstallGate = new(1, 1);

        private static string FileDigest(string path)
        {
            using var stream = File.OpenRead(path);
            if (stream.Length > MaxExtractedBytes) throw new IOException("Tool file exceeds limit.");
            return Convert.ToHexString(SHA256.HashData(stream));
        }

        private static bool IsVerifiedInstall(string directory)
        {
            try
            {
                SecureDirectory(directory);
                var manifest = Path.Combine(directory, ManifestName);
                if (!SecureStorage.IsProtectedFile(manifest) || new FileInfo(manifest).Length > 65536) return false;
                var architecture = CurrentToolArchitecture();
                if (architecture == null) return false;
                var verified = ProtectedOperationJournal.Read<ToolManifest>(manifest, m => ValidToolManifest(m, architecture));
                if (verified == null) return false;
                var hashes = new Dictionary<string, string>(verified.Files, StringComparer.OrdinalIgnoreCase);
                if (Directory.EnumerateDirectories(directory).Any()) return false;
                var files = Directory.GetFiles(directory);
                if (files.Length != hashes.Count + 1) return false;
                foreach (var file in files)
                {
                    var name = Path.GetFileName(file);
                    if (name == ManifestName) continue;
                    if (!hashes.TryGetValue(name, out var digest) || !SecureStorage.IsProtectedFile(file) ||
                        !FileDigest(file).Equals(digest, StringComparison.OrdinalIgnoreCase)) return false;
                }
                return SecureStorage.IsProtectedExecutable(Path.Combine(directory, "vivetool.exe"));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or System.Security.SecurityException)
            { return false; }
        }

        public static async Task<string?> EnsureAvailableAsync(IProgress<string>? progress = null)
        {
            await InstallGate.WaitAsync().ConfigureAwait(false);
            try { return await EnsureAvailableCoreAsync(progress).ConfigureAwait(false); }
            finally { InstallGate.Release(); }
        }

        private static async Task<string?> EnsureAvailableCoreAsync(IProgress<string>? progress)
        {
            if (CurrentToolArchitecture() == null) return null;
            if (Directory.Exists(ToolsDir))
                return IsVerifiedInstall(ToolsDir) ? ExePath : null;
            // Do not execute legacy or partially extracted copies. Install into a new protected directory.

            progress?.Report(LanguageService.T("Vive_Downloading"));
            try
            {
                // The transaction parser understands exactly the v0.3.4 protocol.
                // Do not install an arbitrary newer release or the other architecture.
                using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(60));
                var token = deadline.Token;
                using var http = SuiteCatalogService.CreateDownloadClient(null);
                http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
                using var metadata = await SuiteCatalogService.GetTrustedResponseAsync(http,
                    "https://api.github.com/repos/thebookisclosed/ViVe/releases/tags/" + PinnedToolTag, false, token);
                metadata.EnsureSuccessStatusCode();
                var json = await SuiteCatalogService.ReadBoundedTextAsync(metadata, 2 * 1024 * 1024, token);
                if (json == null) throw new InvalidDataException("ViVe release metadata exceeds limit.");
                var release = GitHubReleaseClient.Parse(json, "thebookisclosed", "ViVe");
                var requiredAsset = CurrentToolArchitecture();
                if (requiredAsset == null || release == null || release.Tag != PinnedToolTag) return null;
                var candidates = release.Assets.Where(asset => MatchesPinnedToolAsset(release.Tag, asset.Name, asset.Url, requiredAsset)).ToArray();
                if (candidates.Length != 1 || candidates[0].Size <= 0 || candidates[0].Size > MaxArchiveBytes)
                    throw new InvalidOperationException(LanguageService.T("Vive_NoAssetFound"));
                var selected = candidates[0];
                using var response = await SuiteCatalogService.GetTrustedResponseAsync(http, selected.Url, true, token);
                response.EnsureSuccessStatusCode();
                if (response.Content.Headers.ContentLength is long length && length != selected.Size)
                    throw new InvalidDataException("ViVe archive size mismatch.");
                await using var input = await response.Content.ReadAsStreamAsync(token);
                using var output = new MemoryStream((int)selected.Size);
                var buffer = new byte[32768];
                int read;
                while ((read = await input.ReadAsync(buffer.AsMemory(), token)) != 0)
                {
                    if (read > selected.Size - output.Length) throw new InvalidDataException("ViVe archive exceeds advertised size.");
                    output.Write(buffer, 0, read);
                }
                if (output.Length != selected.Size) throw new InvalidDataException("ViVe archive size mismatch.");
                var bytes = output.ToArray();
                var knownHash = KnownArchives[requiredAsset == "IntelAmd" ? 0 : 1];
                var actualHash = Convert.ToHexString(SHA256.HashData(bytes));
                if (!actualHash.Equals(knownHash, StringComparison.OrdinalIgnoreCase) ||
                    (selected.Sha256 != null && !actualHash.Equals(selected.Sha256, StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidOperationException(LanguageService.T("Vive_Unverified"));
                using var archive = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
                if (archive.Entries.Count > 64 || archive.Entries.Sum(en => en.Length) > MaxExtractedBytes)
                    throw new InvalidOperationException(LanguageService.T("Vive_Unverified"));
                var exeEntry = archive.Entries.FirstOrDefault(en => string.Equals(en.Name, "ViVeTool.exe", StringComparison.OrdinalIgnoreCase));
                if (exeEntry == null) throw new InvalidOperationException(LanguageService.T("Vive_ExeNotFound"));

                SecureDirectory(ToolsParent);
                var staging = SecureStorage.NewPrivateTempDir("vivetool");
                try
                {
                    var prefix = exeEntry.FullName[..^exeEntry.Name.Length];
                    var hashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var entry in archive.Entries)
                    {
                        if (entry.Name.Length == 0 || !entry.FullName.StartsWith(prefix, StringComparison.Ordinal)) continue;
                        if (entry.FullName.Length != prefix.Length + entry.Name.Length) continue;
                        var name = Path.GetFileName(entry.Name);
                        if (!string.Equals(name, entry.Name, StringComparison.Ordinal) ||
                            name.Equals(ManifestName, StringComparison.OrdinalIgnoreCase) ||
                            name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                            !hashes.TryAdd(name, ""))
                            throw new IOException("Invalid or duplicate tool file.");
                        var destination = Path.Combine(staging, name);
                        entry.ExtractToFile(destination, false);
                        hashes[name] = FileDigest(destination);
                    }
                    // Bind the protected local manifest to the independently
                    // pinned archive, not just self-generated extracted hashes.
                    var provenance = new ToolManifest(PinnedToolTag, requiredAsset, actualHash, hashes);
                    if (!ValidToolManifest(provenance, requiredAsset)) throw new IOException("Invalid tool provenance.");
                    var manifestPath = Path.Combine(staging, ManifestName);
                    using (var manifestStream = new FileStream(manifestPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        JsonSerializer.Serialize(manifestStream, provenance);
                        manifestStream.Flush(true);
                    }
                    ProtectedOperationJournal.SetTrustedOwner(manifestPath);
                    if (!IsVerifiedInstall(staging)) throw new IOException("Tool installation failed integrity checks.");
                    // Same protected volume: publish the complete directory in one rename.
                    try { Directory.Move(staging, ToolsDir); }
                    catch (IOException) when (Directory.Exists(ToolsDir))
                    { /* Another process may have published a complete installation. Verify below. */ }
                    if (!IsVerifiedInstall(ToolsDir)) throw new IOException("Published tool is not verified.");
                }
                finally
                {
                    if (Directory.Exists(staging))
                        try { Directory.Delete(staging, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                }

                progress?.Report(LanguageService.T("Vive_DownloadSuccess"));
                return ExePath;
            }
            catch (Exception ex)
            {
                progress?.Report($"{LanguageService.T("Vive_DownloadFailed")}{ex.Message}");
                return null;
            }
        }

        private static async Task<string?> RunCommandAsync(string arguments, bool mutation = false, CancellationToken token = default)
        {
            try
            {
                token.ThrowIfCancellationRequested();
                var exe = await EnsureAvailableAsync().ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                if (exe == null) return null;
                using var process = Process.Start(new ProcessStartInfo(exe, arguments)
                { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false,
                    CreateNoWindow = true, WorkingDirectory = ToolsDir });
                if (process == null) return null;
                return mutation
                    ? await BoundedProcessOutput.ReadToolMutationAsync(process, 256 * 1024).ConfigureAwait(false)
                    : await BoundedProcessOutput.ReadToolAsync(process, TimeSpan.FromSeconds(60), 256 * 1024).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException or InvalidOperationException or UnauthorizedAccessException)
            {
                Trace.TraceWarning("ViVeTool result not confirmed: " + ex.GetType().Name);
                return null;
            }
        }

        // CLI v0.3.x reports State : Disabled (1), Enabled (2), Default (0).
        // Resolve known configuration priorities; never guess from a substring,
        // first match, or an unknown priority. Configuration is not proof of feature execution.
        internal static ViveFeatureState ParseQueryState(string? output, string id, bool userOnly = false)
        {
            if (string.IsNullOrWhiteSpace(output)) return ViveFeatureState.Unknown;
            var states = new List<(int Priority, ViveFeatureState State)>();
            bool matchedId = false;
            int priority = -1;
            var known = new Dictionary<string, int>(StringComparer.Ordinal)
            {
                ["ImageDefault"] = 0, ["EKB"] = 1, ["Safeguard"] = 2,
                ["ImageDefaultEditionOverride"] = 3, ["Service"] = 4,
                ["Dynamic"] = 6, ["User"] = 8, ["Security"] = 9,
                ["UserPolicy"] = 10, ["Test"] = 12, ["ImageOverride"] = 15
            };
            foreach (var raw in output.Split('\n'))
            {
                var line = raw.Trim();
                var header = System.Text.RegularExpressions.Regex.Match(line, @"^\[(\d+)\](?:\s+\(.+\))?$");
                if (header.Success)
                {
                    matchedId = header.Groups[1].Value == id;
                    priority = -1;
                    continue;
                }
                if (!matchedId) continue;
                if (line.StartsWith("Priority", StringComparison.Ordinal))
                {
                    var p = System.Text.RegularExpressions.Regex.Match(line, @"^Priority\s*:\s*([A-Za-z]+)\s*\((\d+)\)$");
                    priority = p.Success && known.TryGetValue(p.Groups[1].Value, out var n) &&
                        p.Groups[2].Value == n.ToString(System.Globalization.CultureInfo.InvariantCulture) ? n : -1;
                    continue;
                }
                if (!line.StartsWith("State", StringComparison.Ordinal)) continue;
                var state = System.Text.RegularExpressions.Regex.Match(line, @"^State\s*:\s*(Default|Disabled|Enabled)\s*\(([012])\)$");
                states.Add((priority, state.Success ? (state.Groups[1].Value, state.Groups[2].Value) switch
                {
                    ("Default", "0") => ViveFeatureState.Default,
                    ("Disabled", "1") => ViveFeatureState.Disabled,
                    ("Enabled", "2") => ViveFeatureState.Enabled,
                    _ => ViveFeatureState.Unknown
                } : ViveFeatureState.Unknown));
            }
            if (states.Count == 0)
                return System.Text.RegularExpressions.Regex.IsMatch(output, @"(?im)^\s*No configuration for feature ID " + System.Text.RegularExpressions.Regex.Escape(id) + @" was found(?: in the (?:Runtime|Boot) store)?\.?\s*$")
                    ? ViveFeatureState.NotFound : ViveFeatureState.Unknown;
            if (states.Any(x => x.Priority < 0 || x.State == ViveFeatureState.Unknown))
                return ViveFeatureState.Unknown;
            // An ID-specific query may expose only the highest priority.
            // No User entry here is not proof of absence from the full user store.
            if (userOnly)
            {
                states = states.Where(x => x.Priority == 8).ToList();
                if (states.Count == 0) return ViveFeatureState.Unknown;
            }
            // Default is not an explicit enable/disable override. Resolve the highest
            // known explicit priority, preserving conflicts at the same priority.
            var explicitStates = states.Where(x => x.State != ViveFeatureState.Default).ToArray();
            if (explicitStates.Length == 0) return ViveFeatureState.Default;
            var highest = explicitStates.Max(x => x.Priority);
            return CombineStates(explicitStates.Where(x => x.Priority == highest).Select(x => x.State));
        }

        internal static ViveFeatureState CombineStates(IEnumerable<ViveFeatureState> values)
        {
            var states = values.Distinct().ToArray();
            if (states.Length == 0 || states.Contains(ViveFeatureState.Unknown)) return ViveFeatureState.Unknown;
            return states.Length == 1 ? states[0] : ViveFeatureState.Mixed;
        }

        internal static bool ValidId(string? id) => id != null &&
            System.Text.RegularExpressions.Regex.IsMatch(id, @"\A[1-9][0-9]{3,9}\z") && uint.TryParse(id, out var value) && value > 0;

        public static async Task<ViveFeatureState> QueryStateAsync(string id)
        {
            if (!ValidId(id)) return ViveFeatureState.Unknown;
            return ParseQueryState(await RunCommandAsync($"/query /store:runtime /id:{id}"), id);
        }

        internal static ViveConfigurationObservation ParseConfigurationObservation(string id, string? runtime, string? boot) =>
            new(ParseQueryState(runtime, id), ParseQueryState(boot, id),
                ParseQueryState(runtime, id, true), ParseQueryState(boot, id, true));

        internal static async Task<ViveConfigurationObservation> QueryConfigurationAsync(string id, CancellationToken token)
        {
            if (!ValidId(id)) return ViveConfigurationObservation.Unknown;
            token.ThrowIfCancellationRequested();
            var runtime = await RunCommandAsync($"/query /store:runtime /id:{id}", token: token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            var boot = await RunCommandAsync($"/query /store:boot /id:{id}", token: token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            return ParseConfigurationObservation(id, runtime, boot);
        }

        // One observation per distinct ID per refresh. Never persist these
        // results or reuse them as authorization for a mutation.
        private static async Task<IReadOnlyDictionary<string, T>> ObserveDistinctAsync<T>(
            IEnumerable<string> ids, Func<string, Task<T>> query, T unknown, CancellationToken cancellationToken,
            IProgress<(int Completed, int Total)>? progress = null)
        {
            var distinct = ids.Distinct(StringComparer.Ordinal).ToArray();
            var results = new Dictionary<string, T>(StringComparer.Ordinal);
            progress?.Report((0, distinct.Length));
            foreach (var id in distinct)
            {
                cancellationToken.ThrowIfCancellationRequested();
                results[id] = ValidId(id) ? await query(id).ConfigureAwait(false) : unknown;
                cancellationToken.ThrowIfCancellationRequested();
                progress?.Report((results.Count, distinct.Length));
            }
            cancellationToken.ThrowIfCancellationRequested();
            return results;
        }

        internal static Task<IReadOnlyDictionary<string, ViveFeatureState>> ObserveIdsAsync(
            IEnumerable<string> ids, Func<string, Task<ViveFeatureState>> query,
            CancellationToken cancellationToken = default, IProgress<(int Completed, int Total)>? progress = null) =>
            ObserveDistinctAsync(ids, query, ViveFeatureState.Unknown, cancellationToken, progress);

        // Bind a read-only observation batch to one exact Windows build + UBR + lab.
        // Never display a mixed or unidentified batch as configuration evidence.
        internal static async Task<IReadOnlyDictionary<string, ViveConfigurationObservation>> ObserveBuildBoundAsync(
            IEnumerable<string> ids, Func<string, Task<ViveConfigurationObservation>> query,
            Func<string?> fingerprint, CancellationToken token, IProgress<(int Completed, int Total)>? progress = null)
        {
            token.ThrowIfCancellationRequested();
            var values = ids.Distinct(StringComparer.Ordinal).ToArray();
            var admitted = fingerprint();
            bool lost = admitted == null;
            bool SameBuild()
            {
                if (!lost && !string.Equals(admitted, fingerprint(), StringComparison.Ordinal)) lost = true;
                return !lost;
            }
            var results = await ObserveDistinctAsync(values, async id =>
            {
                if (!SameBuild()) return ViveConfigurationObservation.Unknown;
                var observed = await query(id).ConfigureAwait(false);
                return SameBuild() ? observed : ViveConfigurationObservation.Unknown;
            }, ViveConfigurationObservation.Unknown, token, progress).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            return SameBuild() ? results : values.ToDictionary(id => id,
                _ => ViveConfigurationObservation.Unknown, StringComparer.Ordinal);
        }

        internal static Task<IReadOnlyDictionary<string, ViveConfigurationObservation>> ObserveConfigurationsAsync(
            IEnumerable<string> ids, CancellationToken token, IProgress<(int Completed, int Total)>? progress = null) =>
            ObserveConfigurationsForBuildAsync(ids, ReadBuildFingerprint(), token, progress);

        // Query each authoritative user store once per refresh, not once per ID.
        // If a store cannot be read, its user observations remain unknown.
        // A build change invalidates all observations, including earlier stores.
        internal static async Task<IReadOnlyDictionary<string, ViveConfigurationObservation>> ObserveWithUserStoresAsync(
            IEnumerable<string> ids, string? expected, Func<string?> fingerprint,
            Func<string, Task<IReadOnlyDictionary<string, ViveFeatureState>?>> queryStore,
            Func<string, Task<ViveConfigurationObservation>> queryId, CancellationToken token,
            IProgress<(int Completed, int Total)>? progress = null)
        {
            token.ThrowIfCancellationRequested();
            bool lost = expected == null;
            bool Current()
            {
                if (!lost && !string.Equals(expected, fingerprint(), StringComparison.Ordinal)) lost = true;
                return !lost;
            }
            IReadOnlyDictionary<string, ViveFeatureState>? runtime = null, boot = null;
            if (Current()) runtime = await queryStore("runtime").ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (Current()) boot = await queryStore("boot").ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            ViveFeatureState User(IReadOnlyDictionary<string, ViveFeatureState>? store, string id) =>
                store == null ? ViveFeatureState.Unknown : store.TryGetValue(id, out var state) ? state : ViveFeatureState.NotFound;
            return await ObserveBuildBoundAsync(ids, async id =>
                (await queryId(id).ConfigureAwait(false)) with { RuntimeUser = User(runtime, id), BootUser = User(boot, id) },
                () => Current() ? expected : null, token, progress).ConfigureAwait(false);
        }

        internal static Task<IReadOnlyDictionary<string, ViveConfigurationObservation>> ObserveConfigurationsForBuildAsync(
            IEnumerable<string> ids, string? expected, CancellationToken token,
            IProgress<(int Completed, int Total)>? progress = null) =>
            ObserveWithUserStoresAsync(ids,
                ViveCompatibilityEngine.IsKnownWindows11Build(expected, Environment.OSVersion.Version.Build) ? expected : null,
                ReadBuildFingerprint, store => ReadUserStoreAsync(store, token),
                id => QueryConfigurationAsync(id, token), token, progress);

        // Unknown is not evidence of a complete read. NotFound, Default and
        // Mixed are legitimate observations, not proof of actual activation.
        internal static string ObservationCompletionKey(IReadOnlyDictionary<string, ViveConfigurationObservation> observations) =>
            observations.Count > 0 && observations.Values.All(value =>
                value.Runtime != ViveFeatureState.Unknown && value.Boot != ViveFeatureState.Unknown &&
                value.RuntimeUser != ViveFeatureState.Unknown && value.BootUser != ViveFeatureState.Unknown)
                ? "Vive_StatusUpdated" : "Check_Incomplete";

        internal static ViveFeatureState GroupObservation(IEnumerable<string> ids,
            IReadOnlyDictionary<string, ViveFeatureState> observations) =>
            CombineStates(ids.Distinct(StringComparer.Ordinal).Select(id =>
                observations.TryGetValue(id, out var state) ? state : ViveFeatureState.Unknown));

        internal static async Task<ViveFeatureState> QueryGroupAsync(IEnumerable<string> ids)
        {
            var values = ids.ToArray();
            var observations = await ObserveIdsAsync(values, QueryStateAsync).ConfigureAwait(false);
            return GroupObservation(values, observations);
        }

        internal static bool CanChangeObservedConfiguration(ViveConfigurationObservation observation) =>
            ViveCompatibilityEngine.CanChange(observation);

        // Verified configuration readback is not proof of actual feature availability.
        internal static StatusService.Part[] MutationStatusParts(ViveMutationOutcome outcome) => outcome switch
        {
            ViveMutationOutcome.Applied => new[] { StatusService.Part.Key("Vive_StatusUpdated"), StatusService.Part.Key("Vive_RestartNeededSuffix") },
            ViveMutationOutcome.RolledBack => new[] { StatusService.Part.Key("Vive_ExecFailedShortMsg"), StatusService.Part.Literal(" · "), StatusService.Part.Key("Health_RestoreDone") },
            ViveMutationOutcome.RecoveryRequired => new[] { StatusService.Part.Key("Vive_ExecFailedShortMsg"), StatusService.Part.Literal(" · "), StatusService.Part.Key("Health_RestoreFailed") },
            _ => new[] { StatusService.Part.Key("Vive_ExecFailedShortMsg") }
        };

        public static async Task<string?> EnableAsync(IEnumerable<string> ids) =>
            await ChangeWithResultAsync(ids, true).ConfigureAwait(false) == ViveMutationOutcome.Applied ? "Verified" : null;

        public static async Task<string?> DisableAsync(IEnumerable<string> ids) =>
            await ChangeWithResultAsync(ids, false).ConfigureAwait(false) == ViveMutationOutcome.Applied ? "Verified" : null;

        // The build number alone does not distinguish cumulative updates.
        // Read the native registry view and reject unknown or inconsistent identity.
        internal static string? ReadBuildFingerprint()
        {
            try
            {
                using var hive = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine,
                    Environment.Is64BitOperatingSystem ? Microsoft.Win32.RegistryView.Registry64 : Microsoft.Win32.RegistryView.Registry32);
                using var key = hive.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", false);
                int build = Environment.OSVersion.Version.Build;
                if (key == null || key.GetValue("CurrentBuildNumber") is not string buildText ||
                    buildText != build.ToString(System.Globalization.CultureInfo.InvariantCulture) ||
                    key.GetValue("UBR") is not int ubr || ubr < 0 ||
                    key.GetValue("BuildLabEx") is not string lab) return null;
                string result = buildText + ":" + ubr.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" + lab;
                return ViveMutationTransaction.ValidFingerprint(result, build) ? result : null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException)
            {
                Trace.TraceWarning("Windows build identity unavailable: " + ex.GetType().Name);
                return null;
            }
        }

        internal static bool CanRecoverCurrentBuild(ViveMutationJournal journal) =>
            ViveMutationTransaction.MatchesBuild(journal, Environment.OSVersion.Version.Build, ReadBuildFingerprint());

        private static string JournalPath => ProtectedOperationJournal.PathFor("vivetool-user-transaction");

        internal static ViveMutationJournal? ReadPendingRecovery() =>
            ProtectedOperationJournal.Read<ViveMutationJournal>(JournalPath, j => j.IsValid());

        private static Task<IReadOnlyDictionary<string, ViveFeatureState>?> ReadUserStoreAsync(string store) =>
            ReadUserStoreAsync(store, CancellationToken.None);

        private static async Task<IReadOnlyDictionary<string, ViveFeatureState>?> ReadUserStoreAsync(string store, CancellationToken token) =>
            ViveMutationTransaction.ParseUserStore(await RunCommandAsync($"/query /store:{store} /priority:user", token: token).ConfigureAwait(false));

        private static async Task<bool> WriteUserOverrideAsync(string store, string id, ViveFeatureState state)
        {
            var verb = state switch
            {
                ViveFeatureState.Enabled => "/enable",
                ViveFeatureState.Disabled => "/disable",
                ViveFeatureState.NotFound => "/reset",
                _ => throw new InvalidOperationException("Unrestorable user override.")
            };
            // Refuse to race an externally started ViVeTool process at the
            // write boundary. The transaction retains recovery on uncertainty.
            if (!NoRunningViveTool()) return false;
            return await RunCommandAsync($"{verb} /id:{id} /priority:user /store:{store}", mutation: true).ConfigureAwait(false) != null;
        }

        // An external CLI may survive the parent application crash. Do not
        // race it during recovery, or claim that an unknown process is safe.
        private static bool NoRunningViveTool()
        {
            Process[] processes;
            try { processes = Process.GetProcessesByName("vivetool"); }
            catch { return false; }
            try { return processes.Length == 0; }
            finally { foreach (var process in processes) process.Dispose(); }
        }

        internal static Task<ViveMutationOutcome> RecoverPendingAsync(ViveMutationJournal reviewed) =>
            GearWinCore.RunAsync(CoreWork.TweakChange, async () =>
            {
                try
                {
                    // Re-read under the same cross-process mutation lease. Never
                    // execute an outdated preview or recover a different build.
                    var pending = ReadPendingRecovery();
                    if (pending == null || pending != reviewed || !CanRecoverCurrentBuild(pending) || !NoRunningViveTool()) return ViveMutationOutcome.RecoveryRequired;
                    return await ViveMutationTransaction.RecoverAsync(pending, Environment.OSVersion.Version.Build,
                        ReadUserStoreAsync, WriteUserOverrideAsync, () => File.Delete(JournalPath), ReadBuildFingerprint).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException or InvalidOperationException)
                {
                    Trace.TraceWarning("ViVeTool recovery unavailable: " + ex.GetType().Name);
                    return ViveMutationOutcome.RecoveryRequired;
                }
            });

        // Curated groups are documented units, not proof of OS compatibility.
        internal static bool HasCompleteCuratedGroups(IReadOnlyCollection<string> ids, bool enable) =>
            ViveFeatureDependencies.Allows(ids, enable);

        internal static Task<ViveMutationOutcome> ChangeWithResultAsync(IEnumerable<string> ids, bool enable)
        {
            // Bound input enumeration before de-duplication, including repeated IDs.
            var requested = ids.Take(65).ToArray();
            if (requested.Length is < 1 or > 64)
                return Task.FromResult(ViveMutationOutcome.Refused);
            var values = requested.Distinct(StringComparer.Ordinal).ToArray();
            if (values.Any(id => !ValidId(id) || ViveCandidateCatalog.IsUncertified(id)) ||
                !HasCompleteCuratedGroups(values, enable))
                return Task.FromResult(ViveMutationOutcome.Refused);
            return GearWinCore.RunAsync(CoreWork.TweakChange, async () =>
            {
                var path = ProtectedOperationJournal.PathFor("vivetool-user-transaction");
                try
                {
                    if (ProtectedOperationJournal.Read<ViveMutationJournal>(path, j => j.IsValid()) != null)
                        return ViveMutationOutcome.RecoveryRequired;
                    var admittedFingerprint = ReadBuildFingerprint();
                    if (!ViveCompatibilityEngine.IsKnownWindows11Build(admittedFingerprint, Environment.OSVersion.Version.Build) ||
                        !NoRunningViveTool()) return ViveMutationOutcome.Refused;
                    // ID-specific queries may expose only the highest priority.
                    // Capture complete user stores and use those authoritative values
                    // for both preflight and the subsequent transaction snapshot.
                    var reviewedStores = new Dictionary<string, IReadOnlyDictionary<string, ViveFeatureState>>(StringComparer.Ordinal);
                    foreach (var store in new[] { "runtime", "boot" })
                    {
                        if (ReadBuildFingerprint() != admittedFingerprint) return ViveMutationOutcome.Refused;
                        var snapshot = await ReadUserStoreAsync(store).ConfigureAwait(false);
                        if (snapshot == null || ReadBuildFingerprint() != admittedFingerprint) return ViveMutationOutcome.Refused;
                        reviewedStores.Add(store, snapshot);
                    }
                    ViveFeatureState User(string store, string id) =>
                        reviewedStores[store].TryGetValue(id, out var state) ? state : ViveFeatureState.NotFound;
                    if (!await ViveCompatibilityEngine.ReviewMutationAsync(values,
                        Environment.OSVersion.Version.Build, admittedFingerprint, ReadBuildFingerprint,
                        async id => (await QueryConfigurationAsync(id, CancellationToken.None).ConfigureAwait(false)) with
                        { RuntimeUser = User("runtime", id), BootUser = User("boot", id) }).ConfigureAwait(false))
                        return ViveMutationOutcome.Refused;
                    if (ReadBuildFingerprint() != admittedFingerprint || !NoRunningViveTool()) return ViveMutationOutcome.Refused;
                    return await ViveMutationTransaction.ExecuteAsync(values, enable, ReadUserStoreAsync, WriteUserOverrideAsync,
                        journal => ProtectedOperationJournal.Save(path, journal, j => j.IsValid()),
                        () => File.Delete(path),
                        journal => ProtectedOperationJournal.Save(path, journal, j => j.IsValid(), replace: true),
                        () => ReadBuildFingerprint() == admittedFingerprint ? admittedFingerprint : null,
                        reviewedStores).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException or InvalidOperationException)
                {
                    Trace.TraceWarning("ViVeTool transaction unavailable: " + ex.GetType().Name);
                    return ViveMutationOutcome.RecoveryRequired;
                }
            });
        }
    }
}
