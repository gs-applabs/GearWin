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
