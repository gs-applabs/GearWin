using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests
{
    public class GitRepoUpdateTests
    {
        private static string Temp() => Path.Combine(Path.GetTempPath(), "gwgit_" + Guid.NewGuid().ToString("N"));

        [Theory]
        [InlineData("3\n", 3)]
        [InlineData("0", 0)]
        [InlineData("fatal: no upstream", null)]
        [InlineData("-1", null)]
        [InlineData("", null)]
        public void BehindCountParsing(string output, int? expected) => Assert.Equal(expected, GitRepoUpdateService.ParseBehindCount(output));

        [Fact]
        public void FindsReposWithinDepthAndSkipsInsideRepos()
        {
            var root = Temp();
            Directory.CreateDirectory(Path.Combine(root, "a", ".git"));
            Directory.CreateDirectory(Path.Combine(root, "a", "inner", ".git"));   // inside a repo: not listed
            Directory.CreateDirectory(Path.Combine(root, "x", "y", "b", ".git"));
            Directory.CreateDirectory(Path.Combine(root, "x", "y", "z", "w", "deep", ".git"));   // too deep
            Directory.CreateDirectory(Path.Combine(root, "node_modules", "c", ".git"));
            var found = GitRepoUpdateService.FindRepos(root).Select(p => Path.GetRelativePath(root, p)).OrderBy(p => p).ToArray();
            Assert.Equal(new[] { "a", Path.Combine("x", "y", "b") }, found);
        }

        [Fact]
        public void DirectoryBudgetReportsPartialDiscoveryEvenWhenNoReposExist()
        {
            var root = Temp();
            try
            {
                Directory.CreateDirectory(root);
                for (int i = 0; i < 12; i++) Directory.CreateDirectory(Path.Combine(root, ".skip" + i));
                int incomplete = 0;
                Assert.Empty(GitRepoUpdateService.FindReposBounded(root, 3, 60, 4,
                    System.Threading.CancellationToken.None, () => incomplete++));
                Assert.Equal(1, incomplete);
                incomplete = 0;
                Assert.Empty(GitRepoUpdateService.FindReposBounded(root, 3, 60, 40,
                    System.Threading.CancellationToken.None, () => incomplete++));
                Assert.Equal(0, incomplete);
            }
            finally { Directory.Delete(root, true); }
        }

        [Fact]
        public void DiscoveryHonorsCancellationAndMissingRoot()
        {
            var root = Temp();
            using var cancel = new System.Threading.CancellationTokenSource();
            cancel.Cancel();
            Assert.ThrowsAny<OperationCanceledException>(() =>
                GitRepoUpdateService.FindReposBounded(root, 3, 60, 4000, cancel.Token, null));
            int incomplete = 0;
            Assert.Empty(GitRepoUpdateService.FindReposBounded(root, 3, 60, 4000,
                System.Threading.CancellationToken.None, () => incomplete++));
            Assert.Equal(1, incomplete);
        }

        [Fact]
        public void UnsafePathsAreRejected()
        {
            var root = Temp();
            Directory.CreateDirectory(Path.Combine(root, ".git"));
            Assert.True(GitRepoUpdateService.IsSafeRepoPath(root));
            Assert.False(GitRepoUpdateService.IsSafeRepoPath(root + "\" & calc & \""));
            Assert.False(GitRepoUpdateService.IsSafeRepoPath(@"relative\path"));
            Assert.False(GitRepoUpdateService.IsSafeRepoPath(Path.GetTempPath()));   // no .git
            Assert.False(WingetService.IsSafePackageId(@"C:\nope", "git"));
        }

        private static int Git(string dir, params string[] args)
        {
            var psi = new ProcessStartInfo("git.exe") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = dir };
            foreach (var a in new[] { "-c", "user.email=t@t", "-c", "user.name=t", "-c", "commit.gpgsign=false" }.Concat(args)) psi.ArgumentList.Add(a);
            using var p = Process.Start(psi)!;
            var stdout = p.StandardOutput.ReadToEndAsync();
            var stderr = p.StandardError.ReadToEndAsync();
            try
            {
                if (!p.WaitForExit(30000)) throw new TimeoutException("Git fixture process timed out.");
                Task.WhenAll(stdout, stderr).WaitAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult();
                return p.ExitCode;
            }
            finally { if (!p.HasExited) p.Kill(entireProcessTree: true); }
        }

        [Fact]
        public async Task DetectsAndFastForwardsARealRepo()
        {
            try { Assert.Equal(0, Git(Path.GetTempPath(), "--version")); }
            catch (System.ComponentModel.Win32Exception) { return; }   // git is not installed on this machine: nothing to verify

            var root = Temp();
            var origin = Path.Combine(root, "origin"); var clones = Path.Combine(root, "clones");
            Directory.CreateDirectory(origin); Directory.CreateDirectory(clones);
            Assert.Equal(0, Git(origin, "init", "-q", "-b", "main"));
            File.WriteAllText(Path.Combine(origin, "a.txt"), "1");
            Git(origin, "add", "."); Assert.Equal(0, Git(origin, "commit", "-q", "-m", "one"));
            Assert.Equal(0, Git(clones, "clone", "-q", origin, "tool"));

            Assert.Empty(await GitRepoUpdateService.ScanAsync(new[] { clones }));   // up to date

            File.WriteAllText(Path.Combine(origin, "a.txt"), "2");
            Git(origin, "commit", "-q", "-am", "two");
            var updates = await GitRepoUpdateService.ScanAsync(new[] { clones });
            var u = Assert.Single(updates);
            Assert.Equal("git", u.Source);
            Assert.Equal("+1", u.AvailableVersion);

            var (ok, reason) = await WingetService.UpgradeDetailedAsync(u.Id, "git");
            Assert.True(ok, reason);
            Assert.Equal("2", File.ReadAllText(Path.Combine(clones, "tool", "a.txt")));
            Assert.Empty(await GitRepoUpdateService.ScanAsync(new[] { clones }));

            var clone = Path.Combine(clones, "tool");
            // Already up to date is a verified no-op, not an unconfirmed exit.
            Assert.True((await GitRepoUpdateService.PullAsync(clone)).Ok);
            File.WriteAllText(Path.Combine(clone, "local.txt"), "preserve");
            var dirty = await GitRepoUpdateService.PullAsync(clone);
            Assert.False(dirty.Ok);
            Assert.Equal(OptimizerWpf.Services.LanguageService.T("Git_LocalChanges"), dirty.Reason);
            Assert.Equal("preserve", File.ReadAllText(Path.Combine(clone, "local.txt")));
            File.Delete(Path.Combine(clone, "local.txt"));

            File.WriteAllText(Path.Combine(clone, "a.txt"), "local edit");
            Assert.False((await GitRepoUpdateService.PullAsync(clone)).Ok);
            Assert.Equal("local edit", File.ReadAllText(Path.Combine(clone, "a.txt")));
            Assert.Equal(0, Git(clone, "commit", "-q", "-am", "local commit"));
            var ahead = await GitRepoUpdateService.PullAsync(clone);
            Assert.False(ahead.Ok);
            Assert.Equal(OptimizerWpf.Services.LanguageService.T("Git_LocalCommits"), ahead.Reason);
            Assert.Equal("local edit", File.ReadAllText(Path.Combine(clone, "a.txt")));
        }

        [Fact]
        public void GitExecutableSelectionRejectsRelativeAndUntrustedCandidates()
        {
            var expected = @"C:\Program Files\Git\cmd\git.exe";
            var candidates = new[] { "git.exe", @"C:\Users\Public\git.exe", @"C:\Program Files\Git\cmd\other.exe", expected };
            Assert.Equal(expected, GitRepoUpdateService.SelectGitExecutable(candidates, p => p.StartsWith(@"C:\Program Files\", StringComparison.OrdinalIgnoreCase)));
            Assert.Null(GitRepoUpdateService.SelectGitExecutable(candidates, _ => false));
        }

        [Fact]
        public void GitProcessUsesExplicitExecutableAndDisablesHooksAndFsmonitor()
        {
            var executable = @"C:\Program Files\Git\cmd\git.exe";
            var repo = @"C:\Users\test\My Repo";
            var psi = GitRepoUpdateService.BuildGitStartInfo(executable, repo, "fetch", "--quiet");
            Assert.Equal(executable, psi.FileName);
            Assert.Equal(Path.GetDirectoryName(executable), psi.WorkingDirectory);
            Assert.False(psi.UseShellExecute);
            Assert.Equal(new[] { "-c", "core.hooksPath=/dev/null", "-c", "core.fsmonitor=false",
                "-c", "protocol.ext.allow=never", "-C", repo, "fetch", "--quiet" }, psi.ArgumentList.ToArray());
            Assert.Equal("0", psi.Environment["GIT_TERMINAL_PROMPT"]);
            Assert.Equal("never", psi.Environment["GCM_INTERACTIVE"]);
            Assert.DoesNotContain(psi.Environment.Keys, key => key.StartsWith("GIT_", StringComparison.OrdinalIgnoreCase)
                && key != "GIT_TERMINAL_PROMPT");
        }

        [Fact]
        public void RevisionVerificationRequiresExactFullObjectId()
        {
            var sha1 = new string('a', 40);
            var sha256 = new string('b', 64);
            Assert.True(GitRepoUpdateService.IsVerifiedRevision(sha1 + "\n", sha1));
            Assert.True(GitRepoUpdateService.IsVerifiedRevision(sha256, sha256));
            Assert.False(GitRepoUpdateService.IsVerifiedRevision("abc", "abc"));
            Assert.False(GitRepoUpdateService.IsVerifiedRevision(sha1, new string('b', 40)));
            Assert.False(GitRepoUpdateService.IsVerifiedRevision(new string('z', 40), new string('z', 40)));
            Assert.False(GitRepoUpdateService.IsVerifiedRevision(null, null));
        }

        [Fact]
        public async Task CancelledGitOperationsDoNotStartProcesses()
        {
            using var cts = new System.Threading.CancellationTokenSource();
            cts.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                GitRepoUpdateService.ScanAsync(Array.Empty<string>(), cts.Token));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                GitRepoUpdateService.PullAsync("invalid", cts.Token));
        }
    }
}
