using System;
using System.Collections.Generic;
using System.Linq;
using OptimizerWpf.Services;
using Xunit;

namespace OptimizerWpf.Tests;

public class ProviderOutputTests
{
    private static (List<WingetUpdate> Rows, bool Complete) Run(Func<Action, List<WingetUpdate>> parse)
    {
        bool complete = true;
        var rows = parse(() => complete = false);
        return (rows, complete);
    }

    private static string Lines(params string[] lines) => string.Join("\r\n", lines);

    [Fact]
    public void NodeManagersReportAnObjectAnArrayOrNothing()
    {
        var keyed = Run(i => ProviderOutput.Node("""{"typescript":{"current":"5.0.0","latest":"5.4.2"},"two":[{"current":"1.0.0","latest":"2.0.0"}]}""", "pnpm (global)", i));
        Assert.True(keyed.Complete);
        Assert.Equal(new[] { "typescript", "two" }, keyed.Rows.Select(r => r.Id).ToArray());
        Assert.Equal("5.4.2", keyed.Rows[0].AvailableVersion);

        var array = Run(i => ProviderOutput.Node("""[{"name":"a","current":"1","latest":"2"}]""", "pnpm (global)", i));
        Assert.True(array.Complete);
        Assert.Single(array.Rows);

        foreach (var empty in new[] { "", "{}", "[]\r\n" })
        {
            var none = Run(i => ProviderOutput.Node(empty, "npm (global)", i));
            Assert.True(none.Complete);
            Assert.Empty(none.Rows);
        }
        foreach (var broken in new[] { """{"error":{"code":"ENOTFOUND"}}""", "npm ERR! network", "42" })
        {
            var failed = Run(i => ProviderOutput.Node(broken, "npm (global)", i));
            Assert.False(failed.Complete);
            Assert.Empty(failed.Rows);
        }
    }

    [Theory]
    [InlineData("""{"ambiguous":[{"current":"1","latest":"2"},{"current":"3","latest":"4"}],"safe":{"current":"1","latest":"2"}}""")]
    [InlineData("""{"ambiguous":{"current":"1","latest":"2"},"ambiguous":{"current":"3","latest":"4"},"safe":{"current":"1","latest":"2"}}""")]
    [InlineData("""[{"name":"ambiguous","current":"1","latest":"2"},{"name":"AMBIGUOUS","current":"3","latest":"4"},{"name":"safe","current":"1","latest":"2"}]""")]
    [InlineData("""{"ambiguous":[],"safe":{"current":"1","latest":"2"}}""")]
    public void NodeAmbiguousInstallationsNeverSelectFirstLocation(string output)
    {
        foreach (var source in new[] { "npm (global)", "pnpm (global)" })
        {
            var result = Run(i => ProviderOutput.Node(output, source, i));
            Assert.False(result.Complete);
            Assert.Equal("safe", Assert.Single(result.Rows).Id);
        }
    }

    [Fact]
    public void ScoopSentencesAndHeadingsNeverBecomeUpdates()
    {
        var table = Run(i => ProviderOutput.Scoop(Lines("WARN  Scoop bucket(s) out of date. Run 'scoop update' to get the latest changes.", "",
            "Name    Installed Version Latest Version Missing Dependencies Info",
            "----    ----------------- -------------- -------------------- ----",
            "7zip    22.01             23.01", "broken  1.0               Manifest removed", ""), i));
        Assert.True(table.Complete);
        Assert.Equal("7zip", Assert.Single(table.Rows).Id);

        var current = Run(i => ProviderOutput.Scoop(Lines("WARN  Scoop bucket(s) out of date. Run 'scoop update' to get the latest changes.",
            "Latest versions for all apps are installed! For updated information use 'scoop update'."), i));
        Assert.True(current.Complete);
        Assert.Empty(current.Rows);

        var unknown = Run(i => ProviderOutput.Scoop("ERROR something unexpected", i));
        Assert.False(unknown.Complete);
        Assert.Empty(unknown.Rows);
    }

    [Theory]
    [InlineData("----    ----------------- --------------")]
    [InlineData("Name    Installed Version Latest Version\n----    ----------------- --------------")]
    [InlineData("----    ----------------- --------------\n7zip 22.01 23.01")]
    public void ScoopTruncatedOrHeaderlessReportIsNotConfirmed(string output)
    {
        var result = Run(i => ProviderOutput.Scoop(output, i));
        Assert.False(result.Complete);
        Assert.Empty(result.Rows);
    }

    [Theory]
    [InlineData("WARN 123 456")]
    [InlineData("ERROR 123 456")]
    [InlineData("WARNING: 123 456")]
    [InlineData("ERROR: 123 456")]
    public void ScoopDiagnosticsCannotBecomePackagesOrConfirmFullScan(string diagnostic)
    {
        var result = Run(i => ProviderOutput.Scoop(Lines(
            "Name    Installed Version Latest Version Missing Dependencies Info",
            "----    ----------------- -------------- -------------------- ----",
            "7zip 22.01 23.01", diagnostic), i));
        Assert.False(result.Complete);
        Assert.Equal("7zip", Assert.Single(result.Rows).Id);
    }

    [Fact]
    public void ScoopErrorIsNotErasedByLaterEmptyStatus()
    {
        var result = Run(i => ProviderOutput.Scoop(Lines(
            "ERROR: provider query failed", "Everything is ok"), i));
        Assert.False(result.Complete);
        Assert.Empty(result.Rows);
    }

    [Fact]
    public void ComposerEmptyInventoryIsConfirmedAndOtherTextIsNot()
    {
        Assert.True(Run(i => ProviderOutput.Composer("[]", i)).Complete);
        Assert.Single(Run(i => ProviderOutput.Composer("""{"installed":[{"name":"v/p","version":"1.0","latest":"2.0"}]}""", i)).Rows);
        Assert.False(Run(i => ProviderOutput.Composer("Composer could not find a composer.json file", i)).Complete);
    }

    [Fact]
    public void TheStorePlaceholderIsNotAnInstalledPython()
    {
        const string apps = @"C:\Profiles\someone\AppData\Local\Microsoft\WindowsApps";
        Assert.True(ProviderOutput.IsPythonPlaceholder(apps + @"\python.exe", apps, (_, _) => false));
        Assert.False(ProviderOutput.IsPythonPlaceholder(apps + @"\python.exe", apps, (_, _) => true));
        Assert.False(ProviderOutput.IsPythonPlaceholder(@"C:\Python\python.exe", apps, (_, _) => false));
        Assert.False(ProviderOutput.IsPythonPlaceholder(apps + @"\winget.exe", apps, (_, _) => false));
    }

    [Fact]
    public void UnprovenScopesGetACommandForTheUserAndProjectsAreOnlyRecognised()
    {
        Assert.Equal("cargo install ripgrep --force", ProviderOutput.ManualCommand("cargo", "ripgrep"));
        Assert.Equal("Update-Module -Name Pester -Scope CurrentUser", ProviderOutput.ManualCommand("psmodule", "Pester"));
        Assert.Null(ProviderOutput.ManualCommand("npm", "x\" & calc"));
        Assert.Null(ProviderOutput.ManualCommand("winget", "Vendor.App"));

        var files = new[] { "package.json", "pnpm-lock.yaml", "requirements.txt" };
        var scopes = ProjectScopeReview.Review(@"C:\Work\it's", files.Contains,
            pattern => pattern == "*.csproj" ? new[] { "App.csproj" } : Array.Empty<string>());
        Assert.Equal(new[] { "pnpm", "pip", ".NET" }, scopes.Select(s => s.Ecosystem).ToArray());
        var commands = ProjectScopeReview.Commands(@"C:\Work\it's", scopes);
        Assert.StartsWith(@"Set-Location -LiteralPath 'C:\Work\it''s'", commands);
        Assert.Contains("pnpm outdated", commands);
        Assert.Empty(ProjectScopeReview.Review(@"C:\Work", _ => false, _ => Array.Empty<string>()));
    }
}
