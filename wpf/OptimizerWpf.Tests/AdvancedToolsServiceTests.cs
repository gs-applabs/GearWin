using System.Text.Json;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

// ΝΕΟ - χρήστης έστειλε ζωντανό screenshot σφάλματος: "The requested operation requires an element
// of type 'String', but the target element has type 'Number'." - PowerShell's ConvertTo-Json δεν
// σειριοποιεί πάντα το Get-WindowsOptionalFeature's State (Dism enum) ως string· για τουλάχιστον
// μία λειτουργία σε πραγματικό σύστημα βγήκε ως ακέραιος, και το τυφλό JsonElement.GetString()
// πετούσε εξαίρεση που ακύρωνε ΟΛΟΚΛΗΡΗ τη σάρωση (εμφανιζόταν ως λανθασμένο μήνυμα "τρέξε ως
// Διαχειριστής"). Αυτά τα tests επαληθεύουν ότι το IsFeatureStateEnabled χειρίζεται και τις δύο
// πιθανές μορφές JSON χωρίς exception - δεν μπορεί να αναπαραχθεί ζωντανά χωρίς πραγματικό elevated
// Windows session, οπότε ο έλεγχος γίνεται απευθείας πάνω σε κατασκευασμένα JsonElement.
public class AdvancedToolsServiceTests
{
    private static JsonElement ParseFeature(string json) => JsonDocument.Parse(json).RootElement;

    [Theory]
    [InlineData("Enabled", true)]
    [InlineData("Disabled", false)]
    [InlineData("DisabledWithPayloadRemoved", false)]
    [InlineData("EnablePending", null)]
    [InlineData("DisablePending", null)]
    [InlineData("Unknown", null)]
    public void LiveOptionalFeatureStateIsNeverGuessed(string state, bool? expected)
    {
        Assert.Equal(expected, AdvancedToolsService.ObservedFeatureState(ParseFeature("{\"State\":\"" + state + "\"}")));
        Assert.Null(AdvancedToolsService.ObservedFeatureState(ParseFeature("{\"State\":1}")));
    }

    [Theory]
    [InlineData(true, "Enabled")]
    [InlineData(false, "Disabled")]
    public void OptionalFeatureMutationRequiresExactReadback(bool enabled, string expected)
    {
        var script = AdvancedToolsService.VerifiedFeatureMutationCommand("NetFx3", enabled)!;
        Assert.Contains("Get-WindowsOptionalFeature -Online -FeatureName 'NetFx3'", script);
        Assert.Contains("$rows.Count -ne 1", script);
        Assert.Contains("$state -eq '" + expected + "'", script);
        Assert.Contains("-ErrorAction Stop | Out-Null", script);
        Assert.EndsWith("exit 1", script);
        Assert.Null(AdvancedToolsService.VerifiedFeatureMutationCommand("", enabled));
    }

    [Fact]
    public void MissingBootEventChannelIsUnknownForHomeNotFatal()
    {
        Assert.Null(AdvancedToolsService.ReadBootTrend(default,
            _ => throw new System.Diagnostics.Eventing.Reader.EventLogNotFoundException()));
        Assert.Null(AdvancedToolsService.ReadBootTrend(default,
            _ => throw new System.UnauthorizedAccessException()));
        Assert.Null(AdvancedToolsService.ReadBootTrend(default,
            _ => System.Array.Empty<AdvancedToolsService.BootTimeEntry>()));
    }

    [Fact]
    public void BootTrendUsesChronologicalSamplesAndDoesNotInventBaseline()
    {
        var day = new System.DateTime(2026, 12, 1);
        AdvancedToolsService.BootTimeEntry[] entries =
        {
            new(day.AddDays(1), 10), new(day, 20)
        };
        Assert.Equal(50d, AdvancedToolsService.BootTrendPercent(entries));
        Assert.Null(AdvancedToolsService.BootTrendPercent(new AdvancedToolsService.BootTimeEntry[] { new(day, 0), new(day.AddDays(1), 10) }));
        Assert.Null(AdvancedToolsService.BootTrendPercent(new AdvancedToolsService.BootTimeEntry[] { new(day, 20), new(day.AddDays(1), double.NaN) }));
    }

    [Theory]
    [InlineData("12345", 12.3)]
    [InlineData("0", 0)]
    public void BootDurationUsesInvariantMilliseconds(string ms, double seconds)
    {
        var when = new System.DateTime(2026, 12, 2);
        var xml = "<Event xmlns=\"http://schemas.microsoft.com/win/2004/08/events/event\"><EventData><Data Name=\"BootTime\">" + ms + "</Data></EventData></Event>";
        var parsed = AdvancedToolsService.ParseBootTime(xml, when);
        Assert.NotNull(parsed);
        Assert.Equal(when, parsed!.When);
        Assert.Equal(seconds, parsed.Seconds);
    }

    [Theory]
    [InlineData("-1")]
    [InlineData("NaN")]
    [InlineData("Infinity")]
    [InlineData("unavailable")]
    public void InvalidBootDurationIsNotPresentedAsZero(string ms)
    {
        Assert.Null(AdvancedToolsService.ParseBootTime("<Event><Data Name=\"BootTime\">" + ms + "</Data></Event>",
            System.DateTime.UtcNow));
    }

    [Fact]
    public void CancelledInventoriesNeverOpenNativeProviders()
    {
        using var cts = new System.Threading.CancellationTokenSource();
        cts.Cancel();
        Assert.Throws<System.OperationCanceledException>(() => AdvancedToolsService.GetRecentBootTimes(ct: cts.Token));
        Assert.Throws<System.OperationCanceledException>(() => UsbHistoryService.GetHistory(cts.Token));
    }

    [Fact]
    public void ConfirmedEmptyInventoriesRequireAnExplicitArray()
    {
        Assert.Empty(AdvancedToolsService.ParseGhostInventory("[]"));
        Assert.Empty(AdvancedToolsService.ParseScheduledInventory("[]"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("[")]
    [InlineData("[{}]")]
    public void InvalidInventoryCannotBeReportedAsEmpty(string json)
    {
        Assert.NotNull(Record.Exception(() => AdvancedToolsService.ParseGhostInventory(json)));
        Assert.NotNull(Record.Exception(() => AdvancedToolsService.ParseScheduledInventory(json)));
    }

    [Fact]
    public void InventoryParsersPreserveIdentityAndRecognizedNumericState()
    {
        var ghost = Assert.Single(AdvancedToolsService.ParseGhostInventory(
            """[{"InstanceId":"fixture","FriendlyName":"Example device","Class":null}]"""));
        Assert.Equal("fixture", ghost.InstanceId);
        var task = Assert.Single(AdvancedToolsService.ParseScheduledInventory(
            """[{"TaskName":"Fixture","TaskPath":"\\","State":3,"Author":null}]"""));
        Assert.Equal("Ready", task.State);
        Assert.Equal("Fixture", task.TaskName);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("99")]
    [InlineData("\"Unknown\"")]
    public void UnknownScheduledStateCannotBecomeAnEnabledToggle(string state)
    {
        var json = """[{"TaskName":"Fixture","TaskPath":"\\","State":""" + state + "}]";
        Assert.Throws<System.IO.InvalidDataException>(() => AdvancedToolsService.ParseScheduledInventory(json));
    }

    [Fact]
    public void IsFeatureStateEnabled_StringEnabled_ReturnsTrue()
    {
        var el = ParseFeature("""{"FeatureName":"Foo","State":"Enabled"}""");
        Assert.True(AdvancedToolsService.IsFeatureStateEnabled(el));
    }

    [Fact]
    public void IsFeatureStateEnabled_StringDisabled_ReturnsFalse()
    {
        var el = ParseFeature("""{"FeatureName":"Foo","State":"Disabled"}""");
        Assert.False(AdvancedToolsService.IsFeatureStateEnabled(el));
    }

    [Fact]
    public void IsFeatureStateEnabled_NumericOne_ReturnsTrue()
    {
        // Το πραγματικό, ζωντανά αναπαραγμένο σενάριο σφάλματος - State ως ακέραιος αντί για string.
        var el = ParseFeature("""{"FeatureName":"Foo","State":1}""");
        Assert.True(AdvancedToolsService.IsFeatureStateEnabled(el));
    }

    [Fact]
    public void IsFeatureStateEnabled_NumericOther_ReturnsFalseWithoutThrowing()
    {
        var el = ParseFeature("""{"FeatureName":"Foo","State":2}""");
        Assert.False(AdvancedToolsService.IsFeatureStateEnabled(el));
    }

    [Fact]
    public void IsFeatureStateEnabled_MissingState_ReturnsFalseWithoutThrowing()
    {
        var el = ParseFeature("""{"FeatureName":"Foo"}""");
        Assert.False(AdvancedToolsService.IsFeatureStateEnabled(el));
    }

    [Fact]
    public void IsFeatureStateEnabled_NullState_ReturnsFalseWithoutThrowing()
    {
        var el = ParseFeature("""{"FeatureName":"Foo","State":null}""");
        Assert.False(AdvancedToolsService.IsFeatureStateEnabled(el));
    }
}
