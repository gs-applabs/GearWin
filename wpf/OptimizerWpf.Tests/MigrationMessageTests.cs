using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using OptimizerWpf.Services;
using Xunit;

namespace OptimizerWpf.Tests;

public class MigrationMessageTests
{
    private static string Core(string file)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "CHANGELOG.md"))) dir = dir.Parent;
        Assert.NotNull(dir);
        return File.ReadAllText(Path.Combine(dir!.FullName, "migration", "GearWin.Migration.Core", file));
    }

    private static string Marked(string key) => "<" + key + ">";

    [Fact]
    public void ComposedAndPrefixedReportsAreTranslatedSentenceBySentence()
    {
        var copy = "File contents copied and verified. Timestamps preserved except for 3 entries. " +
            "Permissions, ownership, alternate streams, application settings and boot state are not migrated. " +
            "2 files have alternate data streams that were not copied.";
        Assert.Equal("<Mig_Copied> <Mig_TimesExcept> <Mig_NotMigrated> <Mig_Streams>", MigrationMessage.Text(copy, "el", Marked));
        Assert.Equal("3 left", MigrationMessage.Text("Timestamps preserved except for 3 entries.", "el", _ => "{0} left"));
        Assert.Equal("<Mig_FailBundle> <Mig_FailPreflight> <Mig_NoSpace>",
            MigrationMessage.Text("Bundle incomplete: Folder preflight failed: Insufficient available destination space.", "el", Marked));
        Assert.Equal("<Mig_FailCopy> Access to the path is denied.",
            MigrationMessage.Text("Incomplete copy: Access to the path is denied.", "el", Marked));
        Assert.Equal(copy, MigrationMessage.Text(copy, "en", Marked));
        Assert.Equal("Something new", MigrationMessage.Text("Something new", "el", Marked));
    }

    // A reworded or new report in the migration core must be added to the catalog.
    [Fact]
    public void EveryReportOfTheMigrationCoreIsKnown()
    {
        var unknown = new List<string>();
        foreach (var file in new[] { "FileTransfer.cs", "ProfileBundle.cs", "ProfileIntegrity.cs", "EditorPreferences.cs", "ArchiveRecovery.cs" })
            foreach (var line in Core(file).Split('\n'))
            {
                if (line.Contains("throw ") || line.TrimStart().StartsWith("//") || line.Contains("new ProfileManifest")) continue;
                foreach (Match literal in Regex.Matches(line, "\"( ?[A-Z][^\"{]{6,}[.:] ?)\""))
                {
                    var text = literal.Groups[1].Value.Trim();
                    if (text.StartsWith("Selected folder contents only", StringComparison.Ordinal)) continue; // manifest data
                    if (!Regex.IsMatch(MigrationMessage.Text(text, "el", Marked), @"\A(<Mig_\w+> ?)+\z")) unknown.Add(file + ": " + text);
                }
            }
        Assert.True(unknown.Count == 0, string.Join(Environment.NewLine, unknown));
    }

    [Fact]
    public void TheEnglishCatalogEntriesKeepTheNumberPlaceholder()
    {
        foreach (var (key, english) in MigrationMessage.Sentences)
            foreach (var language in LanguageService.AllTranslations)
            {
                Assert.True(language.Value.TryGetValue(key, out var text) && !string.IsNullOrWhiteSpace(text), language.Key + " " + key);
                Assert.Equal(english.Contains("{0}"), text!.Contains("{0}"));
            }
    }
}
