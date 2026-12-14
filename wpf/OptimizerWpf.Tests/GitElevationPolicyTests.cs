using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using OptimizerWpf.Services;
using Xunit;

namespace OptimizerWpf.Tests;

public class GitElevationPolicyTests
{
    private static string Config(params (string Key, string Value)[] entries) => string.Concat(entries.Select(e => e.Key + "\n" + e.Value + "\0"));

    [Fact]
    public void AnOrdinaryCloneIsAccepted() => Assert.Null(GitElevationPolicy.FirstUnsafeSetting(Config(
        ("core.repositoryformatversion", "0"), ("core.filemode", "false"), ("core.bare", "false"), ("core.ignorecase", "true"),
        ("remote.origin.url", "https://example.invalid/tool.git"), ("remote.origin.fetch", "+refs/heads/*:refs/remotes/origin/*"),
        ("branch.main.remote", "origin"), ("branch.main.merge", "refs/heads/main"), ("branch.release/1.0.vscode-merge-base", "origin/main"),
        ("user.name", "x"), ("submodule.lib.url", "https://example.invalid/lib.git"))));

    [Theory]
    [InlineData("core.sshcommand")]
    [InlineData("core.gitproxy")]
    [InlineData("core.askpass")]
    [InlineData("core.worktree")]
    [InlineData("credential.helper")]
    [InlineData("credential.https://example.invalid.helper")]
    [InlineData("filter.x.clean")]
    [InlineData("filter.x.process")]
    [InlineData("merge.x.driver")]
    [InlineData("diff.x.textconv")]
    [InlineData("include.path")]
    [InlineData("includeif.gitdir:c:/.path")]
    [InlineData("remote.origin.uploadpack")]
    [InlineData("remote.origin.vcs")]
    [InlineData("branch.main.mergeoptions")]
    [InlineData("lfs.customtransfer.x.path")]
    [InlineData("extensions.worktreeconfig")]
    [InlineData("gpg.program")]
    public void ASettingThatCanStartAProgramIsRefused(string key)
        => Assert.Equal(key, GitElevationPolicy.FirstUnsafeSetting(Config(("core.bare", "false"), (key, "x"))));

    [Theory]
    [InlineData("https://example.invalid/a.git", true)]
    [InlineData("ssh://git@example.invalid/a.git", true)]
    [InlineData("git@example.invalid:owner/a.git", true)]
    [InlineData("C:/tools/a.git", true)]
    [InlineData("ext::cmd /c x", false)]
    [InlineData("hg::https://example.invalid/a", false)]
    [InlineData("custom://example.invalid/a", false)]
    [InlineData("-oProxyCommand=x", false)]
    [InlineData(@"\\server\share\a.git", false)]
    [InlineData("../a", false)]
    [InlineData("", false)]
    public void OnlyRemotesGitHandlesItselfAreAccepted(string url, bool expected)
    {
        Assert.Equal(expected, GitElevationPolicy.IsPlainRemote(url));
        Assert.Equal(expected ? null : "remote.origin.url", GitElevationPolicy.FirstUnsafeSetting(Config(("remote.origin.url", url))));
    }

    [Fact]
    public void TheEnvironmentIgnoresUserGitAndSshSettings()
    {
        var git = @"C:\Program Files\Git\cmd\git.exe";
        var start = new ProcessStartInfo(git);
        start.Environment["SSH_ASKPASS"] = "x.exe";
        var ssh = GitElevationPolicy.SelectSsh(@"C:\Windows\system32", git, path => path.Contains(@"usr\bin", StringComparison.Ordinal));
        Assert.Equal(@"C:\Program Files\Git\usr\bin\ssh.exe", ssh);
        GitElevationPolicy.Restrict(start, git, ssh);
        Assert.Equal("NUL", start.Environment["GIT_CONFIG_GLOBAL"]);
        Assert.Equal(@"C:\Program Files\Git\cmd", start.Environment["HOME"]);
        Assert.Equal("'C:/Program Files/Git/usr/bin/ssh.exe' -F none", start.Environment["GIT_SSH_COMMAND"]);
        Assert.False(start.Environment.ContainsKey("SSH_ASKPASS"));
        GitElevationPolicy.Restrict(start, git, null);
        Assert.Equal("false", start.Environment["GIT_SSH_COMMAND"]);
    }

    // Real Git: the restricted mode still updates an ordinary clone and runs nothing a hostile one names.
    [Fact]
    public async Task RestrictedModeUpdatesAPlainCloneAndLeavesAHostileOneAlone()
    {
        var installed = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Git\cmd\git.exe");
        if (!File.Exists(installed)) return; // Git is not installed: nothing to verify
        var root = Path.Combine(Path.GetTempPath(), "gearwin-git-" + Guid.NewGuid().ToString("N"));
        var origin = Path.Combine(root, "origin"); var clones = Path.Combine(root, "clones");
        Directory.CreateDirectory(origin); Directory.CreateDirectory(clones);
        try
        {
            Git(origin, "init", "-q", "-b", "main");
            File.WriteAllText(Path.Combine(origin, "a.txt"), "1");
            Git(origin, "add", "."); Git(origin, "commit", "-q", "-m", "one");
            Git(clones, "clone", "-q", origin, "tool");
            File.WriteAllText(Path.Combine(origin, "a.txt"), "2");
            Git(origin, "commit", "-q", "-am", "two");
            var clone = Path.Combine(clones, "tool");

            var marker = Path.Combine(root, "ran.txt").Replace('\\', '/');
            Git(clone, "config", "filter.probe.clean", $"sh -c 'echo ran > \"{marker}\"; cat'");
            File.WriteAllText(Path.Combine(clone, ".git", "info", "attributes"), "* filter=probe\n");
            File.SetLastWriteTimeUtc(Path.Combine(clone, "a.txt"), DateTime.UtcNow.AddMinutes(1));
            var incomplete = false;
            Assert.Empty(await GitRepoUpdateService.ScanAsync(new[] { clones }, true, default, () => incomplete = true));
            Assert.True(incomplete);
            var refused = await GitRepoUpdateService.PullAsync(clone, true, default);
            Assert.False(refused.Ok);
            Assert.Contains("filter.probe.clean", refused.Reason!);
            Assert.False(File.Exists(marker));

            Git(clone, "config", "--unset", "filter.probe.clean");
            File.Delete(Path.Combine(clone, ".git", "info", "attributes"));
            var update = Assert.Single(await GitRepoUpdateService.ScanAsync(new[] { clones }, true, default, null));
            Assert.Equal("+1", update.AvailableVersion);
            var pulled = await GitRepoUpdateService.PullAsync(clone, true, default);
            Assert.True(pulled.Ok, pulled.Reason);
            Assert.Equal("2", File.ReadAllText(Path.Combine(clone, "a.txt")).Trim());
        }
        finally
        {
            foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)) File.SetAttributes(file, FileAttributes.Normal);
            Directory.Delete(root, true);
        }

        void Git(string directory, params string[] args)
        {
            var start = new ProcessStartInfo(installed) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true, WorkingDirectory = directory };
            foreach (var arg in new[] { "-c", "user.email=t@t", "-c", "user.name=t", "-c", "commit.gpgsign=false" }.Concat(args)) start.ArgumentList.Add(arg);
            using var process = Process.Start(start)!;
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            Assert.True(process.WaitForExit(30000));
            Assert.True(process.ExitCode == 0, error.GetAwaiter().GetResult() + output.GetAwaiter().GetResult());
        }
    }
}
