using System;
using System.Linq;
using System.Threading.Tasks;
using OptimizerWpf.Services;
using OptimizerWpf.Views;

namespace OptimizerWpf.Tests;

public sealed class Release7102StabilityTests
{
    [Fact]
    public async Task InstallerCannotLaunchWhileMutationIsActive()
    {
        var core = new OperationCoordinator(() => 2);
        using var active = await core.AcquireAsync(CoreWork.Backup, CorePriority.User);
        bool launched = false;
        Assert.False(core.TryLaunchAndStop(() => launched = true));
        Assert.False(launched);
    }

    [Fact]
    public async Task FailedInstallerLaunchDoesNotPoisonAdmission()
    {
        var core = new OperationCoordinator(() => 2);
        Assert.Throws<InvalidOperationException>(() => core.TryLaunchAndStop(() => throw new InvalidOperationException("fixture")));
        using var work = await core.AcquireAsync(CoreWork.Backup, CorePriority.User).WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal(1, core.ActiveCount);
    }

    [Fact]
    public async Task SuccessfulInstallerLaunchClosesAdmission()
    {
        var core = new OperationCoordinator(() => 2);
        Assert.True(core.TryLaunchAndStop(() => { }));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            using var work = await core.AcquireAsync(CoreWork.Backup, CorePriority.User);
        });
    }

    [Theory]
    [InlineData("Disabled (1)", ViveFeatureState.Disabled)]
    [InlineData("Enabled (2)", ViveFeatureState.Enabled)]
    [InlineData("Default (0)", ViveFeatureState.Default)]
    [InlineData("Enabled (1)", ViveFeatureState.Unknown)]
    [InlineData("Disabled (2)", ViveFeatureState.Unknown)]
    [InlineData("Enabled (3)", ViveFeatureState.Unknown)]
    public void ParseRealCliStateWithoutSubstringGuess(string value, ViveFeatureState expected)
    {
        var output = "[12345678]\nPriority : User (8)\nState : " + value;
        Assert.Equal(expected, ViveToolService.ParseQueryState(output, "12345678", true));
    }

    [Fact]
    public void KnownPrioritiesResolveEffectiveConfiguration()
    {
        const string output = "[12345678]\nPriority : User (8)\nState : Enabled (2)\n[12345678]\nPriority : ImageDefault (0)\nState : Disabled (1)";
        Assert.Equal(ViveFeatureState.Enabled, ViveToolService.ParseQueryState(output, "12345678"));
        Assert.Equal(ViveFeatureState.Enabled, ViveToolService.ParseQueryState(output, "12345678", true));
        Assert.Equal(ViveFeatureState.Unknown, ViveToolService.ParseQueryState(output, "87654321"));
    }

    [Theory]
    [InlineData("Service (4)", "Enabled (2)", "Disabled (1)", ViveFeatureState.Disabled)]
    [InlineData("Service (4)", "Enabled (2)", "Default (0)", ViveFeatureState.Enabled)]
    [InlineData("Security (9)", "Enabled (2)", "Disabled (1)", ViveFeatureState.Enabled)]
    [InlineData("User (8)", "Enabled (2)", "Disabled (1)", ViveFeatureState.Mixed)]
    [InlineData("Unknown (99)", "Enabled (2)", "Disabled (1)", ViveFeatureState.Unknown)]
    public void NamedHeadersAndExplicitPriorities(string priority, string first, string second, ViveFeatureState expected)
    {
        var output = "[12345678] (Example feature)\nPriority : " + priority + "\nState : " + first +
            "\n[12345678] (Example feature)\nPriority : User (8)\nState : " + second;
        Assert.Equal(expected, ViveToolService.ParseQueryState(output, "12345678"));
    }

    [Fact]
    public void CatalogCandidatesAreNotActiveCuratedIds()
    {
        var existing = ViveToolService.CuratedFeatures.SelectMany(f => f.Ids).ToHashSet();
        Assert.Equal(20, ViveCandidateCatalog.All.Count);
        foreach (var id in ViveCandidateCatalog.All.SelectMany(f => f.Ids))
        {
            Assert.DoesNotContain(id, existing);
            Assert.True(ViveCandidateCatalog.IsUncertified(id));
        }
    }

    [Theory]
    [InlineData(false, 3)]
    [InlineData(true, 5)]
    public async Task ResetRequiresBackupAndStopsOnFirstFailure(bool full, int steps)
    {
        int calls = 0;
        Task<NetworkService.ResetStepResult> Execute(NetworkService.ResetStep s)
        {
            calls++;
            return Task.FromResult(new NetworkService.ResetStepResult(s, calls == 1, calls == 1 ? 0 : 1, ""));
        }
        var blocked = await NetworkService.ExecuteResetPlanAsync(full, () => Task.FromResult(false), Execute);
        Assert.False(blocked.Success);
        Assert.Empty(blocked.Steps);
        Assert.Equal(0, calls);
        var partial = await NetworkService.ExecuteResetPlanAsync(full, () => Task.FromResult(true), Execute);
        Assert.False(partial.Success);
        Assert.Equal(steps, partial.Planned);
        Assert.Equal(2, partial.Steps.Count);
        Assert.Equal(2, calls);
    }

    [Fact]
    public void FixAllOnlyAuthorizesExistingSafeCategories()
    {
        var result = new HealthResult(65, new[] {
            new HealthIssue("storage", "Storage"), new HealthIssue("storage 2", "Storage"),
            new HealthIssue("restore", "RestorePoint"), new HealthIssue("security", "Defender"),
            new HealthIssue("restart", "Restart"), new HealthIssue("unknown", "Unknown")
        });
        Assert.Equal(new[] { "Storage", "RestorePoint" }, HealthFixReview.Eligible(result));
    }

    [Fact]
    public void StatusDetailsRetainEveryActiveIdentityAndBoundedExplicitResults()
    {
        var state = new StatusService.State();
        using var one = state.BeginScope("same");
        using var two = state.BeginScope("same");
        Assert.Equal(2, state.Details().Count);
        Assert.Equal(2, state.Details().Active.Length);
        for (int i = 0; i < 25; i++) { using var item = state.BeginScope("work"); item.End("done " + i); }
        var detail = state.Details();
        Assert.Equal(20, detail.Recent.Length);
        Assert.Equal("done 24", detail.Recent[0]);
        Assert.Equal(2, detail.Count);
    }

    [Fact]
    public void ConfigurationObservationSeparatesStoresAndUserOverrides()
    {
        const string runtime = "[1234]\nPriority : Service (4)\nState : Enabled (2)";
        const string boot = "[1234]\nPriority : User (8)\nState : Disabled (1)";
        var observed = ViveToolService.ParseConfigurationObservation("1234", runtime, boot);
        Assert.Equal(ViveFeatureState.Enabled, observed.Runtime);
        Assert.Equal(ViveFeatureState.Disabled, observed.Boot);
        Assert.Equal(ViveFeatureState.Unknown, observed.RuntimeUser);
        Assert.Equal(ViveFeatureState.Disabled, observed.BootUser);
        Assert.True(observed.StoreMismatch);
        var partial = ViveToolService.ParseConfigurationObservation("1234", runtime, null);
        Assert.Equal(ViveFeatureState.Unknown, partial.Boot);
        Assert.False(partial.StoreMismatch);
    }

    [Fact]
    public async System.Threading.Tasks.Task FeatureObservationsDeduplicateSharedIdsAndKeepMissingUnknown()
    {
        var calls = new System.Collections.Generic.List<string>();
        var observed = await ViveToolService.ObserveIdsAsync(
            new[] { "1234", "5678", "1234", "invalid" }, id =>
            {
                calls.Add(id);
                return System.Threading.Tasks.Task.FromResult(id == "1234" ? ViveFeatureState.Enabled : ViveFeatureState.Disabled);
            });
        Assert.Equal(new[] { "1234", "5678" }, calls);
        Assert.Equal(ViveFeatureState.Mixed, ViveToolService.GroupObservation(new[] { "1234", "5678" }, observed));
        Assert.Equal(ViveFeatureState.Enabled, ViveToolService.GroupObservation(new[] { "1234", "1234" }, observed));
        Assert.Equal(ViveFeatureState.Unknown, ViveToolService.GroupObservation(new[] { "1234", "9999" }, observed));
        Assert.Equal(ViveFeatureState.Unknown, observed["invalid"]);
    }

    [Fact]
    public async System.Threading.Tasks.Task CancelledFeatureReadDoesNotQueryAnotherId()
    {
        using var cts = new System.Threading.CancellationTokenSource();
        int calls = 0;
        await Assert.ThrowsAnyAsync<System.OperationCanceledException>(() =>
            ViveToolService.ObserveIdsAsync(new[] { "1234", "5678" }, _ =>
            {
                calls++;
                cts.Cancel();
                return System.Threading.Tasks.Task.FromResult(ViveFeatureState.Enabled);
            }, cts.Token));
        Assert.Equal(1, calls);
    }

    [Fact]
    public void ActiveLocalizedStatusUsesCurrentLabelWithoutReplacingLease()
    {
        var state = new StatusService.State();
        string label = "initial language";
        using var scope = state.BeginScope("", () => label);
        Assert.Equal("initial language", state.Snapshot().Message);
        label = "changed language";
        Assert.Equal("changed language", state.Snapshot().Message);
        Assert.Equal(new[] { "changed language" }, state.Details().Active);
        Assert.Equal(1, state.ActiveCount);
        scope.UpdateLocalized(() => label + " running");
        Assert.Equal("changed language running", state.Snapshot().Message);
        scope.Update("raw result");
        Assert.Equal("raw result", state.Snapshot().Message);
    }

    [Fact]
    public void PlaintextAutologonSetupCannotBeInvoked()
    {
        Assert.False(AdvancedToolsService.EnableAutologon("fixture", "never-written", null));
    }
}
