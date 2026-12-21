using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests
{
    // 6.9.10/6.9.11: ιστορικό Βοήθειας (φθίνουσα σειρά, χωρίς διπλές καρτέλες), μετονομασία λογαριασμού GitHub, έλεγχος GUID καταλόγου.
    public class Release6911Tests
    {
        private static string Root()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "CHANGELOG.md"))) dir = dir.Parent;
            Assert.NotNull(dir);
            return dir!.FullName;
        }

        private static string ProjectVersion()
        {
            var project = System.Xml.Linq.XDocument.Load(Path.Combine(Root(), "wpf", "OptimizerWpf", "OptimizerWpf.csproj"));
            var version = Assert.Single(project.Descendants("Version")).Value;
            Assert.True(ReleaseVersion.TryParse(version, out _), "Invalid project version metadata.");
            return version;
        }

        [Fact]
        public void HelpVersionHistoryIsNewestFirstWithoutDuplicates()
        {
            var xaml = File.ReadAllText(Path.Combine(Root(), "wpf", "OptimizerWpf", "Views", "HelpWindow.xaml"));
            var tab = xaml.Substring(xaml.IndexOf("{tr:Tr VerHist_Title}", StringComparison.Ordinal));
            var keys = Regex.Matches(tab, @"\{tr:Tr VerHist_v(\d+)Title\}").Select(m => m.Groups[1].Value).ToList();
            Assert.Equal(keys.Count, keys.Distinct().Count());
            Version V(string k) => new(int.Parse(k[..1]), int.Parse(k[1..2]), int.Parse(k[2..]));
            var versions = keys.Select(V).ToList();
            Assert.Equal(versions.OrderByDescending(v => v).ToList(), versions);
            var current = ProjectVersion();
            var parsed = ReleaseVersion.ParseOrNull(current)!;
            Assert.Equal(parsed, SelfUpdateService.CurrentReleaseVersion);
            Assert.Null(OptimizerWpf.Views.HelpWindow.CandidateHistoryLabel("7.1.0.2"));
            Assert.Null(OptimizerWpf.Views.HelpWindow.CandidateHistoryLabel("7.1.0.3"));
            Assert.Contains("## v7.1.0.2 ", File.ReadAllText(Path.Combine(Root(), "CHANGELOG.md")));
            if (parsed.IsPrerelease)
            {
                // Prereleases are displayed separately, not falsely recorded as published history.
                Assert.Contains("x:Name=\"CurrentCandidateVersion\"", tab);
                Assert.Equal(parsed.ToString(), OptimizerWpf.Views.HelpWindow.CandidateHistoryLabel(current));
                Assert.Equal(current, typeof(OptimizerWpf.Views.HelpWindow).Assembly
                    .GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
                    .Cast<System.Reflection.AssemblyInformationalVersionAttribute>().Single().InformationalVersion);
                var stable = Regex.Matches(File.ReadAllText(Path.Combine(Root(), "CHANGELOG.md")),
                    @"^## v(\d+\.\d+\.\d+)\s", RegexOptions.Multiline)
                    .Select(m => Version.Parse(m.Groups[1].Value)).Max();
                Assert.NotNull(stable);
                Assert.Equal(stable, versions[0]);
                Assert.True(parsed > ReleaseVersion.FromVersion(stable!));
            }
            else
            {
                // A published maintenance build belongs to its three-number history entry.
                Assert.Null(OptimizerWpf.Views.HelpWindow.CandidateHistoryLabel(current));
                Assert.Equal(string.Concat(current.Split('.').Take(3)), keys[0]);
                var changelog = File.ReadAllText(Path.Combine(Root(), "CHANGELOG.md"));
                Assert.Contains("## v" + current + " ", changelog);
                Assert.DoesNotContain("## Unreleased — " + current, changelog);
            }
            // η παλιά μπλε σύνοψη "6.9.0 (6.7 - 6.9)" δεν υπάρχει πια πάνω από τις εκδόσεις
            Assert.DoesNotContain("VerHist_690Title", xaml);
        }

        [Fact]
        public void Reconciled711HistoryPreservesOlderNotesAndAllLocales()
        {
            Assert.Equal(14, LanguageService.AllTranslations.Count);
            foreach (var catalog in LanguageService.AllTranslations.Values)
            {
                Assert.Contains("7.1.1", catalog["VerHist_v711Title"]);
                Assert.False(string.IsNullOrWhiteSpace(catalog["VerHist_v711Desc"]));
            }
            var xaml = File.ReadAllText(Path.Combine(Root(), "wpf", "OptimizerWpf", "Views", "HelpWindow.xaml"));
            Assert.True(xaml.IndexOf("VerHist_v711Title", StringComparison.Ordinal) <
                xaml.IndexOf("VerHist_v710Title", StringComparison.Ordinal));
            var changelog = File.ReadAllText(Path.Combine(Root(), "CHANGELOG.md"));
            Assert.Contains("## v7.1.1 ", changelog);
            Assert.NotNull(OptimizerWpf.Views.HelpWindow.CandidateHistoryLabel(ProjectVersion()));
        }

        [Fact]
        public void PatchNotesAreLocalizedAndLocatedInTheExisting710HistoryEntry()
        {
            Assert.Equal(LanguageService.AllTranslations.Keys.OrderBy(x => x), VersionHistory7102.Languages.OrderBy(x => x));
            foreach (var language in VersionHistory7102.Languages)
            {
                var notes = VersionHistory7102.ForLanguage(language);
                Assert.Contains("7.1.0.2", notes);
                Assert.Contains("7.1.0.3", notes.Split('\n')[0]);
                Assert.Contains("ViVeTool", notes);
                Assert.Contains("SHA256", notes);
                Assert.Equal(5, notes.Count(c => c == '•'));
            }
            var xaml = File.ReadAllText(Path.Combine(Root(), "wpf", "OptimizerWpf", "Views", "HelpWindow.xaml"));
            var old = xaml.IndexOf("VerHist_v710Desc", StringComparison.Ordinal);
            var patch = xaml.IndexOf("Version710PatchNotes", StringComparison.Ordinal);
            var next = xaml.IndexOf("VerHist_v700Title", StringComparison.Ordinal);
            Assert.True(old >= 0 && patch > old && next > patch);
        }

        [Theory]
        [InlineData("700")]
        [InlineData("6912")]
        public void RecoveredHistoryHasExactlyFourteenLanguageEntries(string version)
        {
            var source = File.ReadAllText(Path.Combine(Root(), "wpf", "OptimizerWpf", "Services", "LanguageService.cs"));
            foreach (var suffix in new[] { "Title", "Desc" })
            {
                var key = $"VerHist_v{version}{suffix}";
                Assert.Equal(14, Regex.Matches(source, Regex.Escape("[\"" + key + "\"]")).Count);
            }
        }

        [Theory]
        [InlineData("v7.1.0", "7.1.0-rc.1", true)]
        [InlineData("v7.1.0", "7.1.0", false)]
        [InlineData("v7.0.0", "7.1.0-rc.1", false)]
        [InlineData("v7.2.0-rc.1", "7.1.0", false)]
        public void PublishedUpdateComparisonPreservesPrereleaseIdentity(string tag, string current, bool expected) =>
            Assert.Equal(expected, SelfUpdateService.IsPublishedUpdateNewer(tag, ReleaseVersion.ParseOrNull(current)!));

        [Fact]
        public void FourPartFallbackAndDevelopmentVersionPreserveUpdateOrdering()
        {
            var maintenance = ReleaseVersion.FromVersion(new Version(7, 1, 0, 2));
            Assert.Equal("7.1.0.2", maintenance.ToString());
            Assert.True(maintenance > ReleaseVersion.ParseOrNull("7.1.0")!);
            var candidate = ReleaseVersion.ParseOrNull("7.3.0-dev.1")!;
            Assert.True(candidate > maintenance);
            Assert.True(SelfUpdateService.IsPublishedUpdateNewer("v7.3.0", candidate));
        }

        [Fact]
        public void DevelopmentInstallerFileVersionMatchesAssemblyAndVisibleVersion()
        {
            var project = System.Xml.Linq.XDocument.Load(Path.Combine(Root(), "wpf", "OptimizerWpf", "OptimizerWpf.csproj"));
            var fileVersion = Assert.Single(project.Descendants("FileVersion")).Value;
            var assemblyVersion = Assert.Single(project.Descendants("AssemblyVersion")).Value;
            Assert.Equal(fileVersion, assemblyVersion);
            var installer = File.ReadAllText(Path.Combine(Root(), "installer", "OptimizerWpf.iss"));
            Assert.Contains("VersionInfoVersion=" + fileVersion, installer);
            Assert.Equal("v" + ProjectVersion(), OptimizerWpf.App.DisplayVersion);
        }

        [Fact]
        public void LatestHistoryEntryMatchesTheProjectVersion()
        {
            var ver = ProjectVersion();
            var changelog = File.ReadAllText(Path.Combine(Root(), "CHANGELOG.md"));
            var installer = File.ReadAllText(Path.Combine(Root(), "installer", "OptimizerWpf.iss"));
            Assert.Contains($"#define MyAppVersion \"{ver}\"", installer);
            var heading = changelog.Split('\n').Select(line => line.Trim()).First(line => line.StartsWith("## ", StringComparison.Ordinal));
            var isPrerelease = ReleaseVersion.ParseOrNull(ver)!.IsPrerelease;
            Assert.True(heading.StartsWith($"## v{ver} ", StringComparison.Ordinal) ||
                (heading.StartsWith("## Unreleased ", StringComparison.Ordinal) &&
                 (!isPrerelease || heading.Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains(ver, StringComparer.Ordinal))),
                $"Latest changelog heading '{heading}' does not match project version '{ver}'.");
        }

        private static readonly HashSet<string> HistoricalAccountSnapshots = new(StringComparer.Ordinal)
        {
            "docs/history/r41-05a/4fa1673/CHANGELOG.md.txt",
            "docs/history/r41-05a/5e2af89/CHANGELOG.md.txt",
            "docs/history/r41-05a/80ca071/CHANGELOG.md.txt",
            "docs/history/r41-05a/995f6cc/CHANGELOG.md.txt",
            "docs/history/r41-05a/9b104ee/CHANGELOG.md.txt",
            "docs/history/r41-05a/be72300/PROJECT_STATE.md.txt",
            "docs/history/r41-05a/5e2af89/wpf/OptimizerWpf.Tests/Release6911Tests.cs.txt",
            "docs/history/r41-05a/9b104ee/wpf/OptimizerWpf.Tests/Release6911Tests.cs.txt",
        };

        [Fact]
        public void NoCurrentFilePointsAtTheOldGitHubAccountExceptLegacyCompatibility()
        {
            const string old = "giorstergiopoulos-design";
            var allowed = new[] { "CHANGELOG.md", "SuiteCatalogService.cs", "Release6911Tests.cs", "PROJECT_STATE.md" };
            var offenders = new List<string>();
            foreach (var f in Directory.EnumerateFiles(Root(), "*", SearchOption.AllDirectories))
            {
                var rel = f.Substring(Root().Length);
                if (rel.Contains(@"\.git\") || rel.Contains(@"\bin\") || rel.Contains(@"\obj\") || rel.Contains("/.git/")) continue;
                var ext = Path.GetExtension(f).ToLowerInvariant();
                if (ext is ".dll" or ".exe" or ".png" or ".ico" or ".pdb" or ".zip" or ".json" && !f.EndsWith("suite-apps.json")) continue;
                if (allowed.Contains(Path.GetFileName(f))) continue;
                // Exact retained historical text snapshots, not active source or release payload.
                var archivePath = Path.GetRelativePath(Root(), f).Replace('\\', '/');
                if (HistoricalAccountSnapshots.Contains(archivePath)) continue;
                string text;
                try { text = File.ReadAllText(f); } catch { continue; }
                if (text.Contains(old, StringComparison.OrdinalIgnoreCase)) offenders.Add(rel);
            }
            Assert.True(offenders.Count == 0, "old account name still referenced in: " + string.Join(", ", offenders));
        }

        [Fact]
        public void TrustedUrlChecksAcceptBothAccountNames()
        {
            Assert.Equal("gs-applabs", SuiteCatalogService.Owner);
            foreach (var o in new[] { "gs-applabs", "giorstergiopoulos-design" })
            {
                Assert.True(SelfUpdateService.IsTrustedDownloadUrl($"https://github.com/{o}/GearWin/releases/download/v6.9.11/GearWin-Setup-6.9.11.exe"));
                Assert.True(GitHubReleaseClient.IsRepoDownloadUrl($"https://github.com/{o}/Opsis/releases/download/v1.0.0/x.exe", "gs-applabs", "Opsis"));
                Assert.True(SuiteCatalogService.IsKnownOwner(o));
            }
            Assert.False(SelfUpdateService.IsTrustedDownloadUrl("https://github.com/evil/GearWin/releases/download/v6.9.11/GearWin-Setup-6.9.11.exe"));
            Assert.False(SuiteCatalogService.IsKnownOwner("evil"));
            Assert.False(GitHubReleaseClient.IsRepoDownloadUrl("https://github.com/evil/Opsis/releases/download/v1/x.exe", "gs-applabs", "Opsis"));
        }
    }
}
