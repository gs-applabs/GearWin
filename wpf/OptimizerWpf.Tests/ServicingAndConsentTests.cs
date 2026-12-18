using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public class ServicingAndConsentTests
{
    private sealed class Collector : IProgress<int>
    {
        public List<int> Values { get; } = new();
        public void Report(int value) => Values.Add(value);
    }

    [Theory]
    [InlineData("[===========               20.0%                          ]", 20)]
    [InlineData("Verification 45% complete.", 45)]
    [InlineData("Η επαλήθευση ολοκληρώθηκε κατά 7%.", 7)]
    [InlineData("12,5 %\r100%", 100)]
    public void LastPercentageIsRead(string text, int expected) => Assert.Equal(expected, ServicingOutput.LastPercent(text));

    [Theory]
    [InlineData("")]
    [InlineData("Version: 10.0.26300")]
    [InlineData("error 1234%")]
    [InlineData("250%")]
    public void TextWithoutAPercentageStaysUnknown(string text) => Assert.Null(ServicingOutput.LastPercent(text));

    [Fact]
    public async Task ProgressOnlyAdvancesAndSurvivesSplitReads()
    {
        var seen = new Collector();
        var reader = new ServicingOutput.ProgressReader(TextReader.Null, seen);
        foreach (var chunk in new[] { "Verification 1", "0% complete.\r", "Verification 10% complete.\r", "Verification 55% comp", "lete.\rVerification 100% complete." })
            reader.Observe(chunk);
        Assert.Equal(new[] { 10, 55, 100 }, seen.Values.Where(v => v >= 10).ToArray());
        var whole = new Collector();
        var text = await HealthCleanupService.ReadBoundedOutputAsync(new ServicingOutput.ProgressReader(new StringReader("33% done"), whole));
        Assert.Equal("33% done", text);
        Assert.Equal(new[] { 33 }, whole.Values);
    }

    private sealed class ThrowingProgress : IProgress<int>
    {
        public void Report(int value) => throw new InvalidOperationException("fixture");
    }

    [Fact]
    public async Task BrokenProgressObserverCannotInterruptNativeOutputDrain()
    {
        var source = "20% " + new string('x', 5000) + " 100% done";
        var reader = new ServicingOutput.ProgressReader(new StringReader(source), new ThrowingProgress());
        Assert.Equal(source, await HealthCleanupService.ReadBoundedOutputAsync(reader));
    }

    [Fact]
    public void UnreadableRegistryValueIsNotMissing()
    {
        Assert.Equal(RegistryBackupState.Conflict, HealthCleanupService.ClassifyMuiValue(
            "saved", null, Microsoft.Win32.RegistryValueKind.Unknown));
    }

    [Fact]
    public void SfcIsDecodedAsUtf16AndOtherToolsAsOem()
    {
        Assert.Equal(Encoding.Unicode.CodePage, ServicingOutput.EncodingFor("sfc.exe").CodePage);
        Assert.Equal(System.Globalization.CultureInfo.CurrentCulture.TextInfo.OEMCodePage, ServicingOutput.EncodingFor("Dism.exe").CodePage);
    }

    private static string Source(string relative)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "OptimizerWpf", "Views"))) dir = dir.Parent;
        return File.ReadAllText(Path.Combine(dir!.FullName, "OptimizerWpf", relative));
    }

    // E07/E08: disruptive actions ask first. The consent must precede the call.
    [Theory]
    [InlineData("Views/NetworkView.xaml.cs", "BtnFullReset_Click", "NetworkService.ResetAsync")]
    [InlineData("Views/AdvancedView.xaml.cs", "BtnNetworkReset_Click", "NetworkResetAsync")]
    [InlineData("Views/AdvancedView.xaml.cs", "BtnResetWuServices_Click", "ResetWindowsUpdateServicesAsync")]
    [InlineData("Views/AdvancedView.xaml.cs", "BtnInstallGpedit_Click", "InstallGroupPolicyEditorAsync")]
    [InlineData("Views/AdvancedView.xaml.cs", "BtnCleanXbox_Click", "CleanXboxCredentialsAsync")]
    [InlineData("Views/AdvancedView.xaml.cs", "BtnClearEventLogs_Click", "ClearEventLogs()")]
    [InlineData("Views/NetworkView.xaml.cs", "BtnResetFirewall_Click", "ResetFirewallAsync")]
    [InlineData("Views/NetworkView.xaml.cs", "BtnImportFirewallPolicy_Click", "ImportFirewallPolicyAsync")]
    public void DisruptiveActionAsksBeforeActing(string file, string handler, string call)
    {
        var source = Source(file);
        var start = Regex.Match(source, @"void " + handler + @"\(").Index;
        Assert.True(start > 0, handler);
        var acted = source.IndexOf(call, start, StringComparison.Ordinal);
        var asked = source.IndexOf("ThemedMessageBox.Show", start, StringComparison.Ordinal);
        Assert.True(asked > 0 && asked < acted, handler);
        Assert.Contains("return;", source[asked..acted]);
    }

    [Fact]
    public void HiddenFeatureChangesAskFirst()
    {
        var source = Source("Views/ViveToolWindow.xaml.cs");
        // Three independent mutation paths, each must obtain consent before
        // calling the actual service and must return on refusal.
        foreach (var (handler, action) in new[]
        {
            ("private async void FeatureToggle_Click(", "RunOwnedMutationAsync(row.Feature.Ids, enable, activity)"),
            ("private async System.Threading.Tasks.Task CustomToggleAsync(", "RunOwnedMutationAsync(new[] { id }, enable, activity)"),
            ("private async void BtnRecoverPending_Click(", "ViveToolService.RecoverPendingAsync(reviewed)")
        })
        {
            int start = source.IndexOf(handler, StringComparison.Ordinal);
            Assert.True(start >= 0, handler);
            int next = source.IndexOf("\n        private ", start + handler.Length, StringComparison.Ordinal);
            var body = next < 0 ? source[start..] : source[start..next];
            int ask = body.IndexOf("if (!ConfirmFeatureChange(", StringComparison.Ordinal);
            int act = body.IndexOf(action, StringComparison.Ordinal);
            Assert.True(ask >= 0 && act > ask, handler);
            Assert.Contains("return;", body[ask..act]);
        }
        Assert.Equal(3, Regex.Matches(source, @"if \(!ConfirmFeatureChange\(").Count);
        // Follow the shared helper all the way to the real mutation. No
        // alternative direct caller can bypass the two consent-checked handlers.
        const string helper = "private static async System.Threading.Tasks.Task<ViveMutationOutcome> RunOwnedMutationAsync(";
        int helperStart = source.IndexOf(helper, StringComparison.Ordinal);
        Assert.True(helperStart >= 0);
        int helperEnd = source.IndexOf("\n        private ", helperStart + helper.Length, StringComparison.Ordinal);
        Assert.True(helperEnd > helperStart);
        var helperBody = source[helperStart..helperEnd];
        Assert.Contains("await ViveToolService.ChangeWithResultAsync(ids, enable)", helperBody);
        Assert.Equal(1, Regex.Matches(source, @"ViveToolService\.ChangeWithResultAsync\(").Count);
        Assert.Equal(3, Regex.Matches(source, @"\bRunOwnedMutationAsync\(").Count);
        Assert.Equal(1, Regex.Matches(source, @"ViveToolService\.RecoverPendingAsync\(").Count);
    }

    // E07: one-click cleanup and boost never change firewall, antivirus or DNS settings.
    [Theory]
    [InlineData("Services/QuickCleanService.cs")]
    [InlineData("Services/SystemMaintenanceService.cs")]
    [InlineData("Services/MemoryCleanerService.cs")]
    public void BoostPathsNeverTouchSecuritySettings(string file)
    {
        var source = Source(file);
        foreach (var forbidden in new[] { "Set-MpPreference", "advfirewall", "NetFirewallRule", "NetworkService.", "DisableRealtime", "Windows Defender" })
            Assert.DoesNotContain(forbidden, source);
    }
}
