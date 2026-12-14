using System.Collections.Generic;
using OptimizerWpf.Services;
using Xunit;

namespace OptimizerWpf.Tests;

public class PowerRestoreTests
{
    [Fact]
    public void PowerSnapshotRejectsAmbiguousAndInvalidOriginalValues()
    {
        const string valid = """{"Mode":"Gaming","OriginalPlan":"381b4222-f694-41f0-9685-ff5bb260df2e","Values":[{"Exists":false,"Value":0},{"Exists":true,"Value":1}],"Committed":false}""";
        Assert.True(PowerModeService.ValidSnapshotJson(valid));
        Assert.False(PowerModeService.ValidSnapshotJson(valid.Replace("\"Mode\":\"Gaming\"", "\"Mode\":\"Gaming\",\"Mode\":\"Office\"")));
        Assert.False(PowerModeService.ValidSnapshotJson(valid.Replace("\"Value\":0", "\"Value\":1")));
        Assert.False(PowerModeService.ValidSnapshotJson(valid.Replace("\"Committed\":false", "\"Unknown\":false")));
        Assert.False(PowerModeService.ValidSnapshotJson(valid.Replace("{\"Exists\":false,\"Value\":0}", "null")));
        Assert.False(PowerModeService.ValidSnapshotJson(valid.Replace("\"Exists\":false,", "")));
        Assert.False(PowerModeService.ValidSnapshotJson(valid.Replace(",\"Value\":0", "")));
        Assert.True(PowerModeService.ValidSnapshotJson(valid.Replace(",\"Committed\":false", "")));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 0)]
    [InlineData(2, 1)]
    [InlineData(3, 2)]
    public void OnlyDurablyAdmittedProfileMembersAreEligibleForRollback(int checkpoint, int expected)
    {
        Assert.Equal(expected, PowerModeService.AdmittedRegistryCount(checkpoint, 2));
        const string prefix = """{"Mode":"Gaming","OriginalPlan":"381b4222-f694-41f0-9685-ff5bb260df2e","Values":[{"Exists":false,"Value":0},{"Exists":true,"Value":1}],"Committed":false""";
        Assert.True(PowerModeService.ValidSnapshotJson(prefix + ",\"Attempted\":" + checkpoint + "}"));
        Assert.False(PowerModeService.ValidSnapshotJson(prefix + ",\"Attempted\":4}"));
        Assert.False(PowerModeService.ValidSnapshotJson(prefix + ",\"Attempted\":-1}"));
        Assert.Equal(checkpoint == 3, PowerModeService.ValidSnapshotJson(prefix.Replace("\"Committed\":false", "\"Committed\":true", System.StringComparison.Ordinal) + ",\"Attempted\":" + checkpoint + "}"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CheckpointRewindsOnlyAnUnwrittenConflictingStep(bool unchanged)
    {
        var prefixes = new List<int>();
        Assert.Equal(unchanged, PowerModeService.TryAdmitStep(2, prefixes.Add, () => unchanged));
        Assert.Equal(unchanged ? new[] { 2 } : new[] { 2, 1 }, prefixes);
    }

    [Fact]
    public void UncertainCheckpointRewindPropagatesWithoutAdmission()
    {
        var prefixes = new List<int>();
        Assert.Throws<System.IO.IOException>(() => PowerModeService.TryAdmitStep(2, prefix =>
        {
            prefixes.Add(prefix);
            if (prefix == 1) throw new System.IO.IOException("rewind readback failed");
        }, () => false));
        Assert.Equal(new[] { 2, 1 }, prefixes);
    }

    [Fact]
    public void ASavedProfileIsClassifiedFromItsCommitMarkerAndTheLiveValues()
    {
        Assert.Equal(PowerProfileState.Active, PowerRestore.Classify(true, true));
        Assert.Equal(PowerProfileState.Active, PowerRestore.Classify(null, true));
        Assert.Equal(PowerProfileState.Changed, PowerRestore.Classify(true, false));
        Assert.Equal(PowerProfileState.Interrupted, PowerRestore.Classify(false, true));
        Assert.False(new PowerStatus(null, PowerProfileState.None, false).CanRestore);
        Assert.True(new PowerStatus(null, PowerProfileState.None, true).CanRestore);
    }

    // The plan is a stack: each journal returns it to the plan it replaced.
    private static (PowerRestoreResult Result, List<string> Steps, string Plan) Run(string plan, PowerStatus before,
        string? profileFrom, string profilePlan, string? ultimateFrom)
    {
        var steps = new List<string>();
        var result = PowerRestore.Run(before, () => ultimateFrom != null && plan == "ultimate",
            () => { steps.Add("ultimate"); plan = ultimateFrom!; },
            mode => { steps.Add(mode); if (plan == profilePlan) plan = profileFrom!; });
        return (result, steps, plan);
    }

    [Fact]
    public void LayeredActivationsUnwindInEitherOrder()
    {
        var gaming = new PowerStatus("Gaming", PowerProfileState.Changed, true);
        var ultimateLast = Run("ultimate", gaming, "balanced", "high", "high");
        Assert.Equal(new[] { "ultimate", "Gaming" }, ultimateLast.Steps);
        Assert.Equal("balanced", ultimateLast.Plan);

        var profileLast = Run("high", new("Gaming", PowerProfileState.Active, false), "ultimate", "high", "balanced");
        Assert.Equal(new[] { "Gaming", "ultimate" }, profileLast.Steps);
        Assert.Equal("balanced", profileLast.Plan);
        Assert.Equal(new PowerRestoreResult(true, true, false), profileLast.Result);
    }

    [Fact]
    public void MemberFailureRetainsPowerSnapshotAndDoesNotAdvanceOuterLayer()
    {
        var steps = new List<string>();
        System.Action[] members = { () => steps.Add("a"), () =>
        {
            steps.Add("b");
            throw new System.IO.IOException("Injected restore failure");
        }};
        Assert.Throws<System.AggregateException>(() => PowerModeService.RestoreOwnedMembers(
            members, () => steps.Add("plan"), () => steps.Add("complete")));
        Assert.Equal(new[] { "b", "a" }, steps);
        steps.Clear();
        PowerModeService.RestoreOwnedMembers(new System.Action[] { () => steps.Add("a"), () => steps.Add("b") },
            () => steps.Add("plan"), () => steps.Add("complete"));
        Assert.Equal(new[] { "b", "a", "plan", "complete" }, steps);
    }

    [Fact]
    public void APlanChosenByTheUserIsKeptAndReported()
    {
        var changed = Run("mine", new("Office", PowerProfileState.Changed, false), "balanced", "high", null);
        Assert.Equal("mine", changed.Plan);
        Assert.Equal(new PowerRestoreResult(true, false, true), changed.Result);
        var nothing = Run("mine", new(null, PowerProfileState.None, false), null, "high", null);
        Assert.Empty(nothing.Steps);
    }
}
