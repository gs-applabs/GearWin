using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace OptimizerWpf.Services;

// Git configuration can name programs that Git then starts (SSH command, filters, credential
// and remote helpers, includes). An elevated GearWin therefore ignores the per-user
// configuration and runs Git in a repository only when every repository setting is known to
// be plain data. A repository with anything else is left to the user's own, unelevated Git.
internal static class GitElevationPolicy
{
    private static readonly Regex PlainKey = new(
        @"\A(core\.(repositoryformatversion|filemode|bare|logallrefupdates|symlinks|ignorecase|autocrlf|eol|safecrlf|longpaths|quotepath|precomposeunicode|protecthfs|protectntfs|fscache|untrackedcache|compression|loosecompression|hidedotfiles|checkroundtripencoding|commitgraph|multipackindex|attributesfile|excludesfile|hookspath|fsmonitor)" +
        @"|remote\..+\.(url|pushurl|fetch|push|tagopt|prune|prunetags|mirror|promisor|partialclonefilter|gh-resolved|skipfetchall|followremotehead)|remote\.pushdefault" +
        @"|branch\..+\.(remote|merge|rebase|pushremote|description|(vscode|github|gk)-[a-z0-9-]+)|branch\.(autosetupmerge|autosetuprebase|sort)" +
        @"|user\.(name|email|signingkey)|pull\.(rebase|ff)|push\.(default|autosetupremote|followtags)|fetch\.(prune|prunetags|recursesubmodules|writecommitgraph|parallel)" +
        @"|merge\.(ff|conflictstyle)|init\.defaultbranch|gc\.(auto|autodetach)|maintenance\.(auto|strategy)|color\..+" +
        @"|submodule\..+\.(url|active|branch|path|ignore)|lfs\.repositoryformatversion|lfs\..+\.access)\z",
        RegexOptions.CultureInvariant);

    // Input: "git config --local --list -z" output. Returns the first setting that is not accepted.
    internal static string? FirstUnsafeSetting(string configList)
    {
        foreach (var entry in configList.Split('\0', StringSplitOptions.RemoveEmptyEntries))
        {
            int split = entry.IndexOf('\n');
            var key = (split < 0 ? entry : entry[..split]).Trim();
            if (key.Length == 0) continue;
            if (!PlainKey.IsMatch(key)) return key;
            if (key.StartsWith("remote.", StringComparison.Ordinal) &&
                (key.EndsWith(".url", StringComparison.Ordinal) || key.EndsWith(".pushurl", StringComparison.Ordinal)) &&
                !IsPlainRemote(split < 0 ? "" : entry[(split + 1)..])) return key;
        }
        return null;
    }

    // Network protocols Git implements itself, or a local drive path. "name::address" and unknown
    // schemes would start a git-remote-<name> program.
    internal static bool IsPlainRemote(string url)
    {
        if (url.Length == 0 || url[0] == '-' || url.Contains("::", StringComparison.Ordinal) || url.Any(char.IsControl)) return false;
        int scheme = url.IndexOf("://", StringComparison.Ordinal);
        if (scheme >= 0) return url[..scheme] is "https" or "http" or "ssh" or "git";
        if (Regex.IsMatch(url, @"\A([A-Za-z0-9._-]+@)?[A-Za-z0-9._-]{2,}:(?![\\])")) return true; // scp-like
        return Path.IsPathFullyQualified(url) && !url.StartsWith(@"\\", StringComparison.Ordinal) && !url.StartsWith("//", StringComparison.Ordinal);
    }

    // The SSH program that only administrators can replace; Windows' own first.
    internal static string? SelectSsh(string systemDirectory, string gitExecutable, Func<string, bool> isProtected)
    {
        var gitRoot = Path.GetDirectoryName(Path.GetDirectoryName(gitExecutable)) ?? "";
        return new[] { Path.Combine(systemDirectory, @"OpenSSH\ssh.exe"), Path.Combine(gitRoot, @"usr\bin\ssh.exe") }
            .FirstOrDefault(isProtected);
    }

    internal static void Restrict(ProcessStartInfo start, string gitExecutable, string? ssh)
    {
        var home = Path.GetDirectoryName(gitExecutable)!;
        foreach (var name in new[] { "SSH_ASKPASS", "SSH_ASKPASS_REQUIRE", "DISPLAY" }) start.Environment.Remove(name);
        // Ignore ~/.gitconfig and the XDG files (HOME covers Git versions without GIT_CONFIG_GLOBAL).
        start.Environment["GIT_CONFIG_GLOBAL"] = "NUL";
        start.Environment["HOME"] = home;
        start.Environment["XDG_CONFIG_HOME"] = home;
        // "-F none": the user's SSH configuration can name a program (ProxyCommand).
        start.Environment["GIT_SSH_COMMAND"] = ssh == null ? "false" : $"'{ssh.Replace('\\', '/')}' -F none";
    }
}
