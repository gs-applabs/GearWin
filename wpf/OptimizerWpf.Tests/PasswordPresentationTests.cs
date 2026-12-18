using System;
using System.Windows;
using OptimizerWpf.Services;
using OptimizerWpf.Views;

namespace OptimizerWpf.Tests;

public class PasswordPresentationTests
{
    [Theory]
    [InlineData("")]
    [InlineData(null)]
    public void MissingWifiValueIsNotAnOpenNetworkAssertion(string? value)
    {
        var row = new WifiPasswordRow("synthetic-profile", value);
        Assert.False(row.HasPassword);
        Assert.Equal(Visibility.Collapsed, row.HasPasswordVisibility);
        Assert.Equal(LanguageService.T("WifiPwd_OpenNetwork"), row.DisplayPassword);
        row.IsRevealed = true;
        Assert.False(row.IsRevealed);
    }

    [Fact]
    public void ExistingWifiValueCanBeDisplayedAndMaskedAgain()
    {
        var value = new string('x', 64);
        var row = new WifiPasswordRow("synthetic-profile", value);
        Assert.True(row.HasPassword);
        Assert.Equal(Visibility.Visible, row.HasPasswordVisibility);
        Assert.Equal(new string('•', 8), row.DisplayPassword);
        row.IsRevealed = true;
        Assert.Equal(value, row.DisplayPassword);
        row.IsRevealed = false;
        Assert.Equal(new string('•', 8), row.DisplayPassword);
    }

    [Fact]
    public void BrowserRowDisplaysCompleteSyntheticValueAndMasksIt()
    {
        var value = new string('z', 96);
        var row = new PasswordRow("fixture", "example.invalid", "synthetic", value);
        Assert.True(row.HasPassword);
        Assert.Equal(new string('•', 8), row.DisplayPassword);
        row.IsRevealed = true;
        Assert.Equal(value, row.DisplayPassword);
        row.IsRevealed = false;
        Assert.Equal(new string('•', 8), row.DisplayPassword);
    }

    [Fact]
    public void PasswordRejectionWaitDoesNotBlockDispatcherOrAllowDialogBypass()
    {
        var dir = new System.IO.DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !System.IO.Directory.Exists(System.IO.Path.Combine(dir.FullName, "OptimizerWpf", "Views"))) dir = dir.Parent;
        var root = System.IO.Path.Combine(dir!.FullName, "OptimizerWpf", "Views");
        var manager = System.IO.File.ReadAllText(System.IO.Path.Combine(root, "PasswordManagerWindow.xaml.cs"));
        var prompt = System.IO.File.ReadAllText(System.IO.Path.Combine(root, "PasswordPromptDialog.xaml.cs"));
        Assert.DoesNotContain("Thread.Sleep", manager);
        Assert.Contains("PasswordVaultLock.Verify(pw)", manager);
        Assert.Contains("Math.Min(_attempts, 6) * 400", manager);
        Assert.Contains("await System.Threading.Tasks.Task.Delay(delay)", prompt);
        Assert.Contains("if (_waiting) return;", prompt);
        Assert.Contains("if (!_waiting) DialogResult = false;", prompt);
        Assert.Contains("if (_waiting) e.Cancel = true;", prompt);
        Assert.Contains("content.IsEnabled = false;", prompt);
    }

    [Fact]
    public void EmptyBrowserValueCannotBeRevealed()
    {
        var row = new PasswordRow("fixture", "example.invalid", "synthetic", "");
        Assert.False(row.HasPassword);
        row.IsRevealed = true;
        Assert.False(row.IsRevealed);
        Assert.Equal("—", row.DisplayPassword);
    }
}
