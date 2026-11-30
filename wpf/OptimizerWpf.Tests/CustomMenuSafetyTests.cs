using System;
using Microsoft.Win32;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public class CustomMenuSafetyTests
{
    private const string Id = "OptimizerCustom_0123456789abcdef0123456789abcdef";

    [Theory]
    [InlineData("Directory", "%1")]
    [InlineData("Files", "%1")]
    [InlineData("FolderBackground", "%V")]
    public void DirectExecutableUsesOneQuotedSelection(string scope, string token)
    {
        string path = @"C:\Program Files\Editor\Editor.exe";
        string command = CustomContextMenuService.BuildCommand(path, scope, false);
        Assert.Equal($"\"{path}\" \"{token}\"", command);
        Assert.Equal(command, CustomContextMenuService.BuildCommand(command, scope, false));
    }

    [Theory]
    [InlineData("notepad.exe")]
    [InlineData(@"C:\Windows\System32\cmd.exe")]
    [InlineData(@"C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe")]
    [InlineData(@"C:\Tools\run.bat")]
    [InlineData(@"C:\Tools\Editor.exe /unsafe")]
    [InlineData(@"C:\Tools\..\Editor.exe")]
    [InlineData(@"\\server\share\Editor.exe")]
    [InlineData("C:\\Tools\\Editor.exe\nbad")]
    public void UnsafeOrAmbiguousExecutableIsRefused(string input) =>
        Assert.Throws<ArgumentException>(() => CustomContextMenuService.BuildCommand(input, "Files", false));

    [Theory]
    [InlineData("OptimizerCustom_1234567890")]
    [InlineData("..\\Other")]
    [InlineData("Other")]
    public void UnownedOrMalformedIdCannotSelectRegistryPath(string id) =>
        Assert.Throws<ArgumentException>(() => CustomContextMenuService.RegPath("Files", id));

    [Fact]
    public void UnknownScopeIsNotMappedToDirectory()
    {
        Assert.Throws<ArgumentException>(() => CustomContextMenuService.RegPath("Other", Id));
        Assert.Throws<ArgumentException>(() => CustomContextMenuService.BuildCommand(@"C:\Tools\Editor.exe", "Other", false));
    }

    [Fact]
    public void OnlyUserLabelAndCommandAreJournaled()
    {
        var item = new CustomContextMenuItem(Id, "Open editor", "\"C:\\Tools\\Editor.exe\" \"%1\"", "Files");
        Assert.True(CustomContextMenuService.ValidItem(item));
        var values = CustomContextMenuService.Values(item);
        Assert.Equal(2, values.Length);
        Assert.All(values, v =>
        {
            Assert.Equal(RegistryHive.CurrentUser, v.Hive);
            Assert.Equal("", v.Name);
            Assert.Equal(RegistryValueKind.String, v.Kind);
            Assert.StartsWith(@"Software\Classes\*\shell\" + Id, v.Path);
        });
    }

    [Fact]
    public void QuickFindRanksExactCardAndExcludesExit()
    {
        SearchResultRow Row(string title, string group, string? tag, string? key = null) =>
            new("", title, group, new MenuLeaf("", title, new MenuAction(tag, key)));
        var exact = Row("System › Restore", "System", "System#1");
        var partial = Row("Restore history", "System", "System#1");
        var exit = Row("Restore", "System", null, "App_Exit");
        var results = MainWindow.FindSearchResults(new[] { partial, exit, exact }, "restore");
        Assert.Equal(exact, results[0]);
        Assert.DoesNotContain(exit, results);
        Assert.Empty(MainWindow.FindSearchResults(new[] { exact }, new string('a', 129)));
        Assert.Empty(MainWindow.FindSearchResults(new[] { exact }, " "));
    }

    [Fact]
    public void QuickFindMatchesGroupAndCorrectsBoundedTypo()
    {
        var row = new SearchResultRow("", "Network", "Settings",
            new MenuLeaf("", "Network", new MenuAction("Network", null)));
        Assert.Single(MainWindow.FindSearchResults(new[] { row }, "settings network"));
        Assert.Single(MainWindow.FindSearchResults(new[] { row }, "netwrok"));
        Assert.Empty(MainWindow.FindSearchResults(new[] { row }, "z"));
    }

    [Fact]
    public void QuickFindDistinguishesPreferenceFromMonitorAndUnknown()
    {
        var settings = new AppSettings { DesktopWidgetEnabled = true, UpdateNotificationsEnabled = false };
        Assert.Equal("Setting: On · Monitor: Stopped",
            MainWindow.FormatSearchState("Appr_DesktopWidget", settings, false, "en"));
        Assert.Equal("Setting: Off", MainWindow.FormatSearchState("Appr_UpdateNotifications", settings, null, "en"));
        Assert.Equal("", MainWindow.FormatSearchState("System_Storage", settings, true, "en"));
        settings.DesktopWidgetEnabled = false;
        Assert.Equal("Ρύθμιση: Ανενεργή · Μηχανισμός: Σε λειτουργία",
            MainWindow.FormatSearchState("Appr_DesktopWidget", settings, true, "el"));
    }

    [Theory]
    [InlineData("el")][InlineData("en")][InlineData("de")][InlineData("fr")][InlineData("es")]
    [InlineData("it")][InlineData("ru")][InlineData("zh")][InlineData("ja")][InlineData("pt")]
    [InlineData("ko")][InlineData("tr")][InlineData("ar")][InlineData("hi")]
    public void QuickFindStateLabelsDistinguishOnOffInEveryLanguage(string language)
    {
        var settings = new AppSettings { SidebarEnabled = true };
        var on = MainWindow.FormatSearchState("Appr_SidebarEnabled", settings, null, language);
        settings.SidebarEnabled = false;
        var off = MainWindow.FormatSearchState("Appr_SidebarEnabled", settings, null, language);
        Assert.NotEmpty(on);
        Assert.NotEmpty(off);
        Assert.NotEqual(on, off);
    }
}
