using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;

namespace OptimizerWpf.Tests
{
    // 6.9.7: εκδόσεις χωρίς ίχνη προσωπικών δεδομένων/διαδρομών build και με πλήρεις πληροφορίες έκδοσης σε κάθε exe/dll του προγράμματος.
    public class ReleaseHygieneTests
    {
        // D:\a\_work\... inside GearWin.exe is the public build path of Microsoft's .NET apphost, not ours; only our own CI checkout path (D:\a\GearWin) is a trace.
        private static readonly string[] Forbidden = { @"C:\Users\", @"C:\w\", @"D:\a\GearWin", "gstrj", "LOGISTIRIO", "giorstergiopoulos@gmail", "/Users/" };

        private static string AppDir() => Path.GetDirectoryName(typeof(OptimizerWpf.MainWindow).Assembly.Location)!;

        private static string Root()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "CHANGELOG.md"))) dir = dir.Parent;
            return dir!.FullName;
        }

        private static IEnumerable<string> Hits(string file)
        {
            var b = File.ReadAllBytes(file);
            var latin = Encoding.Latin1.GetString(b);
            var utf16 = Encoding.Unicode.GetString(b);
            foreach (var p in Forbidden)
                if (latin.Contains(p, StringComparison.OrdinalIgnoreCase) || utf16.Contains(p, StringComparison.OrdinalIgnoreCase)) yield return $"{Path.GetFileName(file)}: contains '{p}'";
        }

        [Fact]
        public void ProgramAssembliesCarryFullVersionInfo()
        {
            foreach (var f in new[] { "GearWin.dll", "GearWin.exe" }.Select(n => Path.Combine(AppDir(), n)).Where(File.Exists))
            {
                var v = FileVersionInfo.GetVersionInfo(f);
                Assert.Equal("gs-applabs", v.CompanyName);
                Assert.Equal("GearWin - Complete PC Care", v.ProductName);
                Assert.Contains("gs-applabs", v.LegalCopyright);
                Assert.False(string.IsNullOrWhiteSpace(v.FileDescription));
                Assert.Matches(@"^\d+\.\d+\.\d+\.\d+$", v.FileVersion);
                var expected = typeof(OptimizerWpf.MainWindow).Assembly.GetName().Version!;
                Assert.Equal(expected, Version.Parse(v.FileVersion!));
                Assert.StartsWith(expected.ToString(3), v.ProductVersion);
            }
        }

        [Fact]
        public void BuildOutputHasNoPersonalDataOrLocalPaths()
        {
            var problems = new List<string>();
            foreach (var f in new[] { "GearWin.dll", "GearWin.exe", "GearWin.deps.json", "GearWin.runtimeconfig.json", "GearWin.Migration.Core.dll" }.Select(n => Path.Combine(AppDir(), n)).Where(File.Exists))
                problems.AddRange(Hits(f));
            // der publish-Ordner (falls vorhanden): exe/dll/json, keine PDB
            var publish = Path.Combine(Root(), "wpf", "OptimizerWpf", "publish", "win-x64");
            if (Directory.Exists(publish))
            {
                problems.AddRange(Directory.EnumerateFiles(publish, "GearWin*.*", SearchOption.TopDirectoryOnly).Where(f => !f.EndsWith(".pdb")).SelectMany(Hits));
                // Also scan the independently published companion and migration payloads.
                problems.AddRange(Directory.EnumerateFiles(publish, "GearWin*.dll", SearchOption.AllDirectories)
                    .Where(f => !string.Equals(Path.GetDirectoryName(f), publish, StringComparison.OrdinalIgnoreCase)).SelectMany(Hits));
                Assert.Empty(Directory.EnumerateFiles(publish, "*.pdb", SearchOption.AllDirectories));
            }
            Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems.Distinct().Take(20)));
        }

        [Fact]
        public void ShippedMigrationProjectsMapTheBuildFolderAway()
        {
            foreach (var name in new[] { "GearWin.Migration.Core", "GearWin.Migration.Cli" })
            {
                var project = File.ReadAllText(Path.Combine(Root(), "migration", name, name + ".csproj"));
                Assert.Contains("<PathMap>$(MSBuildProjectDirectory)=/src/" + name + "</PathMap>", project);
                Assert.Contains("<DebugType>none</DebugType>", project);
            }
        }

        [Fact]
        public void ShippedModHostMapsTheBuildFolderAway()
        {
            var project = System.Xml.Linq.XDocument.Load(Path.Combine(Root(), "wpf", "GearWin.ModHost", "GearWin.ModHost.csproj"));
            var release = Assert.Single(project.Root!.Elements("PropertyGroup").Where(g =>
                (string?)g.Attribute("Condition") == "'$(Configuration)' == 'Release'"));
            Assert.Equal("none", (string?)release.Element("DebugType"));
            Assert.Equal("false", (string?)release.Element("DebugSymbols"));
            Assert.Contains(project.Root.Elements("PropertyGroup"),
                g => (string?)g.Element("PathMap") == "$(MSBuildProjectDirectory)=/src/GearWin.ModHost");
            Assert.Contains(project.Root.Elements("PropertyGroup"), g => (string?)g.Element("Deterministic") == "true");
        }

        [Fact]
        public void TrackedTextFilesHaveNoPersonalPaths()
        {
            var root = Root();
            var psi = new ProcessStartInfo("git", "ls-files") { WorkingDirectory = root, RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
            using var p = Process.Start(psi)!;
            var files = p.StandardOutput.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries);
            p.WaitForExit();
            if (files.Length == 0) return;   // not a git checkout
            var text = new HashSet<string> { ".md", ".cs", ".xaml", ".csproj", ".iss", ".ps1", ".yml", ".json", ".txt", ".toml", ".bat" };
            var self = "ReleaseHygieneTests.cs";
            var problems = new List<string>();
            foreach (var rel in files.Select(f => f.Trim()).Where(f => text.Contains(Path.GetExtension(f).ToLowerInvariant()) && !f.EndsWith(self) && !f.StartsWith("release/") && f != ".github/workflows/security-scan.yml"))   // the scan workflow lists the forbidden patterns itself
            {
                var path = Path.Combine(root, rel);
                // Archived copy of this very scanner contains its own forbidden test literals.
                // Keep all other archived files in the personal-path scan.
                if (rel == "docs/history/r41-05a/5e2af89/wpf/OptimizerWpf.Tests/ReleaseHygieneTests.cs.txt") continue;
                if (!File.Exists(path)) continue;
                var s = File.ReadAllText(path);
                foreach (var pat in new[] { @"C:\w\", "gstrj", "LOGISTIRIO", "giorstergiopoulos@gmail" })
                    if (s.Contains(pat, StringComparison.OrdinalIgnoreCase)) problems.Add($"{rel}: '{pat}'");
                // C:\Users\<name>\ : only the neutral placeholders test / Public are allowed
                if (System.Text.RegularExpressions.Regex.IsMatch(s, @"C:\\Users\\(?!test\\|Public\\)\w", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) problems.Add($"{rel}: personal C:\\Users path");
            }
            Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems.Take(20)));
        }
    }
}
