using System;
using System.IO;
using System.Linq;
using System.Text;
using OptimizerWpf.Services;
using Xunit;

namespace OptimizerWpf.Tests;

public class ExtraCleanupTests
{
    private static string Lines(params string[] lines) => string.Join("\r\n", lines);

    [Fact]
    public void OnlyTheRestrictedSubsetOfARuleFileIsAccepted()
    {
        var set = ExternalCleanupRules.Parse(Lines(
            "; comment", "[Good]", "LangSecRef=3021", @"FileKey1=%LocalAppData%\Vendor\App\Cache|*.tmp;*.log|RECURSE",
            @"RegKey1=HKCU\Software\Vendor",
            "[Whole profile]", @"FileKey1=%LocalAppData%\Vendor|*.*",
            "[Not disposable]", @"FileKey1=%AppData%\Vendor\Documents|*.*|RECURSE",
            "[Excluding]", @"FileKey1=%LocalAppData%\Vendor\App\Cache|*.tmp", @"ExcludeKey1=FILE|x",
            "[Warned]", "Warning=careful", @"FileKey1=%LocalAppData%\Vendor\App\Cache|*.tmp",
            "[Escaping]", @"FileKey1=%LocalAppData%\Vendor\..\Cache|*.tmp",
            "[Wildcard folder]", @"FileKey1=%LocalAppData%\Vendor*\Cache|*.tmp",
            "[Shared]", @"FileKey1=%ProgramData%\Vendor\Cache|*.tmp",
            "[Absolute]", @"FileKey1=C:\Vendor\Cache|*.tmp",
            "[Remove self]", @"FileKey1=%LocalAppData%\Vendor\App\Cache|*.*|REMOVESELF",
            "[Path pattern]", @"FileKey1=%LocalAppData%\Vendor\App\Cache|..\*.tmp",
            "[One bad key]", @"FileKey1=%LocalAppData%\Vendor\App\Cache|*.tmp", @"FileKey2=%WinDir%\System32\LogFiles|*.log"),
            name => name.Equals("ProgramData", StringComparison.OrdinalIgnoreCase) ? null : @"C:\Profiles\someone\Local");

        Assert.Equal(11, set.Rejected);
        Assert.Equal(new[] { "*.tmp", "*.log" }, set.Rules.Select(r => r.Rule.Pattern).ToArray());
        Assert.All(set.Rules, r =>
        {
            Assert.Equal("Good", r.Name);
            Assert.Equal(@"C:\Profiles\someone\Local\Vendor\App\Cache", r.Rule.Root);
            Assert.True(r.Rule.Recursive);
        });
        Assert.Null(ExternalCleanupRules.KnownBase("ProgramData"));
    }

    [Fact]
    public void RuleCleanupDeletesOnlyTheReviewedUnchangedFiles()
    {
        var root = Directory.CreateTempSubdirectory("gw-rules").FullName;
        try
        {
            var cache = Directory.CreateDirectory(Path.Combine(root, "App", "Cache")).FullName;
            var old = DateTime.UtcNow.AddDays(-10);
            string Make(string name)
            {
                var path = Path.Combine(cache, name);
                File.WriteAllText(path, "synthetic");
                File.SetLastWriteTimeUtc(path, old);
                return path;
            }
            var first = Make("a.tmp");
            var changed = Make("b.tmp");
            var other = Make("keep.txt");
            var rules = ExternalCleanupRules.Parse(Lines("[App]", @"FileKey1=%LocalAppData%\App\Cache|*.tmp",
                @"FileKey2=%LocalAppData%\App\Cache|a.*", @"FileKey3=%LocalAppData%\Missing\Cache|*.tmp"), _ => root).Rules;
            var preview = QuickCleanService.PreviewExternal(rules, DateTime.UtcNow);
            Assert.False(preview.Incomplete);
            Assert.Equal(new[] { first, changed }.OrderBy(p => p), preview.Files.Select(f => f.Path).OrderBy(p => p));

            File.AppendAllText(changed, "changed");
            File.SetLastWriteTimeUtc(changed, old);
            var late = Make("c.tmp");
            Assert.Throws<PartialCleanupException>(() => QuickCleanService.CleanExternalPreview(preview, DateTime.UtcNow));
            Assert.False(File.Exists(first));
            Assert.True(File.Exists(changed));
            Assert.True(File.Exists(late));
            Assert.True(File.Exists(other));
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void CompactingKeepsEveryRowAndLeavesABusyDatabaseAlone()
    {
        var root = Directory.CreateTempSubdirectory("gw-db").FullName;
        try
        {
            var profile = Directory.CreateDirectory(Path.Combine(root, "Google", "Chrome", "User Data", "Default")).FullName;
            var path = Path.Combine(profile, "History");
            With(path, db =>
            {
                Run(db, "CREATE TABLE t(id INTEGER PRIMARY KEY, body BLOB)");
                Run(db, "WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i+1 FROM n WHERE i<400) INSERT INTO t SELECT i, zeroblob(4000) FROM n");
                Run(db, "DELETE FROM t WHERE id > 20");
            });
            File.WriteAllText(Path.Combine(profile, "Favicons"), new string('x', 200));

            var listed = BrowserDatabaseService.Find(root, Path.Combine(root, "roaming"));
            Assert.Equal(2, listed.Count);
            var fake = listed.Single(d => d.Path.EndsWith("Favicons"));
            Assert.Equal(CompactState.Unsupported, BrowserDatabaseService.Compact(fake, _ => false).State);
            var found = listed.Single(d => d.Path == path);
            Assert.Equal(new CompactResult(CompactState.InUse, 0), BrowserDatabaseService.Compact(found, _ => true));
            With(path, db =>
            {
                Run(db, "BEGIN EXCLUSIVE");
                Assert.Equal(CompactState.InUse, BrowserDatabaseService.Compact(found, _ => false).State);
                Run(db, "ROLLBACK");
            });
            var result = BrowserDatabaseService.Compact(found, _ => false);
            Assert.Equal(CompactState.Compacted, result.State);
            Assert.True(result.BytesSaved > 1_000_000);
            With(path, db =>
            {
                Assert.Equal(0, BrowserDatabaseService.Execute(db, "SELECT count(*) FROM t", out var count));
                Assert.Equal("20", count);
            });
        }
        finally { Directory.Delete(root, true); }
    }

    private static void With(string path, Action<IntPtr> use)
    {
        Assert.Equal(0, BrowserDatabaseService.sqlite3_open_v2(BrowserDatabaseService.Utf8(path), out var db, 0x2 | 0x4, IntPtr.Zero));
        try { use(db); }
        finally { _ = BrowserDatabaseService.sqlite3_close_v2(db); }
    }

    private static void Run(IntPtr db, string sql) => Assert.Equal(0, BrowserDatabaseService.Execute(db, sql, out _));

    [Fact]
    public void XboxTitlesComeFromTheGameConfigWhenItNamesOne()
    {
        static string? Parse(string xml) => GameLibraryService.ParseMicrosoftGameConfig(new MemoryStream(Encoding.UTF8.GetBytes(xml)));
        Assert.Equal("Synthetic Quest", Parse("<Game configVersion=\"1\"><ShellVisuals DefaultDisplayName=\"Synthetic Quest\"/></Game>"));
        Assert.Null(Parse("<Game><ShellVisuals DefaultDisplayName=\"ms-resource:Title\"/></Game>"));
        Assert.Null(Parse("<!DOCTYPE Game [<!ENTITY a \"b\">]><Game><ShellVisuals DefaultDisplayName=\"&a;\"/></Game>"));
        Assert.Null(Parse("not xml"));
        Assert.Equal("Folder", GameLibraryService.XboxTitle(Path.Combine(Path.GetTempPath(), "gw-no-such-game", "Folder")));
    }
}
