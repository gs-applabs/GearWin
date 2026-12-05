using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace OptimizerWpf.Services
{
    // 6.9.0 - ανίχνευση ενημερώσεων για εφαρμογές/εργαλεία που έχουν git repo (π.χ. AI agents ή εργαλεία που κλωνοποίησε ο χρήστης).
    // Ο χρήστης δηλώνει φακέλους (AppSettings.GitRepoRoots)· σαρώνονται repos σε βάθος ≤3. Ανά repo: `git fetch --quiet` και πλήθος commits που
    // λείπουν από το upstream. Η ενημέρωση είναι ΜΟΝΟ `git pull --ff-only` (ποτέ merge/rebase/force). Καμία κλήση shell: ορίσματα μέσω ArgumentList.
    public static class GitRepoUpdateService
    {
        public const string Source = "git";
        private static readonly TimeSpan CmdTimeout = TimeSpan.FromSeconds(40);

        public static IReadOnlyList<string> FindRepos(string root, int maxDepth = 3, int maxRepos = 60)
            => FindReposBounded(root, maxDepth, maxRepos, 4000, CancellationToken.None, null);

        internal static IReadOnlyList<string> FindReposBounded(string root, int maxDepth, int maxRepos,
            int maxDirectories, CancellationToken ct, Action? incomplete)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(maxDepth);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxRepos);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxDirectories);
            var found = new List<string>();
            int visited = 0;
            bool truncated = false;
            void Walk(string dir, int depth)
            {
                ct.ThrowIfCancellationRequested();
                if (found.Count >= maxRepos || visited >= maxDirectories) { truncated = true; return; }
                visited++;
                try
                {
                    if (Directory.Exists(Path.Combine(dir, ".git"))) { found.Add(dir); return; }   // repo: δεν κατεβαίνουμε μέσα του
                    if (depth >= maxDepth) return;
                    foreach (var sub in Directory.EnumerateDirectories(dir))
                    {
                        ct.ThrowIfCancellationRequested();
                        if (found.Count >= maxRepos || visited >= maxDirectories) { truncated = true; break; }
                        // Count excluded directories too, so very large shallow trees are bounded.
                        var name = Path.GetFileName(sub);
                        if (name.StartsWith('.') || name is "node_modules" or "bin" or "obj")
                        {
                            visited++;
                            continue;
                        }
                        if ((File.GetAttributes(sub) & FileAttributes.ReparsePoint) != 0) { visited++; continue; } // no junctions/symlinks
                        Walk(sub, depth + 1);
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { truncated = true; }
            }
            ct.ThrowIfCancellationRequested();
            if (MaintenancePaths.IsOrdinaryLocalPath(root, allowRemovable: true) && Directory.Exists(root)) Walk(root, 0);
            else truncated = true;
            if (truncated) incomplete?.Invoke();
            return found;
        }

        // `git rev-list --count HEAD..@{u}` -> αριθμός (ή null αν δεν είναι έγκυρη έξοδος).
        public static int? ParseBehindCount(string? output)
        {
            var t = output?.Trim();
            return int.TryParse(t, out var n) && n >= 0 ? n : null;
        }

        public static bool IsSafeRepoPath(string? path) =>
            !string.IsNullOrWhiteSpace(path) && path.Length < 260 && !path.Any(c => c == '"' || char.IsControl(c))
            && Path.IsPathFullyQualified(path) && MaintenancePaths.IsOrdinaryLocalPath(path, allowRemovable: true)
            && Directory.Exists(Path.Combine(path, ".git")) &&
            MaintenancePaths.IsOrdinaryLocalPath(Path.Combine(path, ".git"), allowRemovable: true);

        // Elevated GearWin must not resolve an executable from the current
        // directory or an arbitrary user-writable PATH entry. Settings that
        // could make Git start other programs are covered by GitElevationPolicy.
        internal static string? SelectGitExecutable(IEnumerable<string> candidates, Func<string, bool> trusted)
        {
            foreach (var candidate in candidates)
            {
                try
                {
                    if (!Path.IsPathFullyQualified(candidate) ||
                        !string.Equals(Path.GetFileName(candidate), "git.exe", StringComparison.OrdinalIgnoreCase)) continue;
                    var full = Path.GetFullPath(candidate);
                    if (trusted(full)) return full;
                }
                catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException) { }
            }
            return null;
        }

        private static string? ResolveGitExecutable(bool elevated)
        {
            var candidates = new List<string>();
            foreach (var folder in new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 })
            {
                var root = Environment.GetFolderPath(folder);
                if (!string.IsNullOrEmpty(root))
                {
                    candidates.Add(Path.Combine(root, "Git", "cmd", "git.exe"));
                    candidates.Add(Path.Combine(root, "Git", "bin", "git.exe"));
                }
            }
            foreach (var entry in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator).Take(256))
            {
                var dir = entry.Trim().Trim('"');
                if (Path.IsPathFullyQualified(dir)) candidates.Add(Path.Combine(dir, "git.exe"));
            }
            return SelectGitExecutable(candidates, path =>
                File.Exists(path) && MaintenancePaths.IsOrdinaryLocalPath(path) &&
                (!elevated || SecureStorage.IsProtectedExecutable(path)));
        }

        internal static ProcessStartInfo BuildGitStartInfo(string executable, string repo, params string[] args)
        {
            var psi = new ProcessStartInfo(executable)
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true,
                RedirectStandardError = true, WorkingDirectory = Path.GetDirectoryName(executable)!
            };
            // Ignore inherited repository redirection and command-line config
            // injection, and avoid hooks and fsmonitor subprocesses.
            foreach (var key in psi.Environment.Keys.Where(k => k.StartsWith("GIT_", StringComparison.OrdinalIgnoreCase)).ToArray())
                psi.Environment.Remove(key);
            foreach (var arg in new[] { "-c", "core.hooksPath=/dev/null", "-c", "core.fsmonitor=false",
                "-c", "protocol.ext.allow=never", "-C", repo })
                psi.ArgumentList.Add(arg);
            foreach (var arg in args) psi.ArgumentList.Add(arg);
            psi.Environment["GIT_TERMINAL_PROMPT"] = "0";
            psi.Environment["GCM_INTERACTIVE"] = "never";
            return psi;
        }

        private static async Task<(bool Started, int Exit, string Output)> GitAsync(string repo, bool elevated, CancellationToken ct, params string[] args)
        {
            ct.ThrowIfCancellationRequested();
            var executable = ResolveGitExecutable(elevated);
            if (executable == null) return (false, -1, "Trusted Git executable unavailable");
            var psi = BuildGitStartInfo(executable, repo, args);
            if (elevated) GitElevationPolicy.Restrict(psi, executable,
                GitElevationPolicy.SelectSsh(Environment.SystemDirectory, executable, SecureStorage.IsProtectedExecutable));
            Process? p;
            try { p = Process.Start(psi); } catch (System.ComponentModel.Win32Exception) { return (false, -1, ""); }
            if (p == null) return (false, -1, "");
            using (p)
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                cts.CancelAfter(CmdTimeout);
                var outTask = BoundedProcessOutput.ReadAsync(p.StandardOutput, BoundedProcessOutput.ErrorChars, cts.Token);
                var errTask = BoundedProcessOutput.ReadAsync(p.StandardError, BoundedProcessOutput.ErrorChars, cts.Token);
                var exitTask = p.WaitForExitAsync(cts.Token);
                try
                {
                    await Task.WhenAll(exitTask, outTask, errTask).WaitAsync(cts.Token).ConfigureAwait(false);
                    var o = await outTask.ConfigureAwait(false);
                    var e = await errTask.ConfigureAwait(false);
                    if (o.Exceeded || e.Exceeded) return (true, -3, "Git output exceeded the safe limit; result unconfirmed");
                    return (true, p.ExitCode, p.ExitCode == 0 ? o.Text : o.Text + e.Text);
                }
                catch (OperationCanceledException)
                {
                    try { if (!p.HasExited) p.Kill(true); } catch { }
                    ct.ThrowIfCancellationRequested();
                    return (true, -2, "Git timed out; result unconfirmed");
                }
                catch (IOException)
                {
                    try { if (!p.HasExited) p.Kill(true); } catch { }
                    return (true, -3, "Git output unavailable; result unconfirmed");
                }
            }
        }

        // Null when Git may run in this repository; otherwise why an elevated GearWin leaves it alone.
        private static async Task<string?> ElevatedRefusalAsync(string repo, bool elevated, CancellationToken ct)
        {
            if (!elevated) return null;
            var config = await GitAsync(repo, true, ct, "config", "--local", "--list", "-z");
            if (!config.Started) return "Trusted Git executable unavailable; update not started";
            if (config.Exit != 0) return "Repository settings unavailable; update not started";
            var setting = GitElevationPolicy.FirstUnsafeSetting(config.Output);
            return setting == null ? null : string.Format(LanguageService.T("Git_UnsafeSetting"), setting);
        }

        public static Task<List<WingetUpdate>> ScanAsync(IEnumerable<string> roots, CancellationToken ct = default, Action? incomplete = null)
            => ScanAsync(roots, AdminService.IsElevated, ct, incomplete);

        internal static async Task<List<WingetUpdate>> ScanAsync(IEnumerable<string> roots, bool elevated, CancellationToken ct, Action? incomplete)
        {
            ct.ThrowIfCancellationRequested();
            var list = new List<WingetUpdate>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var selectedRoots = roots.Take(11).ToArray();
            if (selectedRoots.Length > 10) incomplete?.Invoke();
            foreach (var root in selectedRoots.Take(10))
            {
                foreach (var repo in FindReposBounded(root, 3, 60, 4000, ct, incomplete))
                {
                    ct.ThrowIfCancellationRequested();
                    if (!IsSafeRepoPath(repo)) { incomplete?.Invoke(); continue; }
                    if (!seen.Add(Path.TrimEndingDirectorySeparator(Path.GetFullPath(repo)))) continue;
                    var refusal = await ElevatedRefusalAsync(repo, elevated, ct);
                    if (refusal != null)
                    {
                        StatusService.Report(Path.GetFileName(repo) + ": " + refusal);
                        incomplete?.Invoke(); continue;
                    }
                    var fetch = await GitAsync(repo, elevated, ct, "fetch", "--quiet", "--no-recurse-submodules");
                    if (!fetch.Started) { incomplete?.Invoke(); return list; }
                    if (fetch.Exit != 0) { incomplete?.Invoke(); continue; }
                    var behind = await GitAsync(repo, elevated, ct, "rev-list", "--count", "HEAD..@{u}");
                    var n = behind.Exit == 0 ? ParseBehindCount(behind.Output) : null;
                    if (!n.HasValue) { incomplete?.Invoke(); continue; }
                    if (n is > 0)
                    {
                        var head = await GitAsync(repo, elevated, ct, "rev-parse", "--short", "HEAD");
                        list.Add(new WingetUpdate(Path.GetFileName(repo), repo, head.Exit == 0 ? head.Output.Trim() : "?", $"+{n}", Source));
                    }
                }
            }
            return list;
        }

        internal static bool IsVerifiedRevision(string? head, string? upstream)
        {
            var h = head?.Trim();
            var u = upstream?.Trim();
            return h != null && (h.Length == 40 || h.Length == 64) &&
                h.All(Uri.IsHexDigit) && string.Equals(h, u, StringComparison.OrdinalIgnoreCase);
        }

        // Fast-forward only. A successful process exit does not prove that the
        // selected repository reached its upstream (e.g. a local-ahead branch).
        public static Task<(bool Ok, string? Reason)> PullAsync(string repo, CancellationToken ct = default)
            => PullAsync(repo, AdminService.IsElevated, ct);

        internal static async Task<(bool Ok, string? Reason)> PullAsync(string repo, bool elevated, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            if (!IsSafeRepoPath(repo)) return (false, "Unsafe repository path rejected");
            var refusal = await ElevatedRefusalAsync(repo, elevated, ct);
            if (refusal != null) return (false, refusal);

            // A submodule has its own settings, which were not checked.
            var status = await GitAsync(repo, elevated, ct, elevated
                ? new[] { "status", "--porcelain=v1", "--untracked-files=normal", "--ignore-submodules=all" }
                : new[] { "status", "--porcelain=v1", "--untracked-files=normal" });
            if (!status.Started) return (false, "Trusted Git executable unavailable; update not started");
            if (status.Exit != 0) return (false, "Repository status unavailable; update not started");
            if (!string.IsNullOrWhiteSpace(status.Output))
                return (false, "Repository has local changes; update not started");

            var ahead = await GitAsync(repo, elevated, ct, "rev-list", "--count", "@{u}..HEAD");
            if (ahead.Exit != 0 || ParseBehindCount(ahead.Output) is not 0)
                return (false, "Local commits or unknown upstream; update not started");

            ct.ThrowIfCancellationRequested();
            // Do not interrupt a checkout because its caller stopped waiting.
            // Override configured rebase/autostash and recursive submodule updates.
            var r = await GitAsync(repo, elevated, CancellationToken.None, "pull", "--ff-only", "--no-rebase",
                "--no-autostash", "--no-recurse-submodules");
            if (!r.Started) return (false, "Trusted Git executable unavailable; update not started");
            if (r.Exit != 0)
            {
                var line = r.Output.Split('\n').Select(s => s.Trim()).LastOrDefault(s => s.Length > 0);
                return (false, line ?? "Git update failed; result unconfirmed");
            }

            var head = await GitAsync(repo, elevated, CancellationToken.None, "rev-parse", "--verify", "HEAD");
            var upstream = await GitAsync(repo, elevated, CancellationToken.None, "rev-parse", "--verify", "@{u}");
            if (head.Exit != 0 || upstream.Exit != 0 || !IsVerifiedRevision(head.Output, upstream.Output))
                return (false, "Git update result unconfirmed: HEAD does not match verified upstream");
            return (true, null);
        }
    }
}
