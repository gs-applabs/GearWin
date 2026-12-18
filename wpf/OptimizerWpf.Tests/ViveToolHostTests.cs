using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

// Το ViVeTool τρέχει elevated και κατεβαίνει από URL που επιστρέφει το GitHub API: ο έλεγχος host πρέπει να είναι ακριβής
// (το παλιό EndsWith("github.com") δεχόταν και το "evilgithub.com").
public class ViveToolHostTests
{
    [Theory]
    [InlineData("v0.3.4", "ViVeTool-v0.3.4-IntelAmd.zip", "IntelAmd", true)]
    [InlineData("v0.3.5", "ViVeTool-v0.3.5-IntelAmd.zip", "IntelAmd", false)]
    [InlineData("v0.3.4", "ViVeTool-v0.3.4-SnapdragonArm64.zip", "IntelAmd", false)]
    [InlineData("v0.3.4", "ViVeTool-v0.3.4-SnapdragonArm64.zip", "SnapdragonArm64", true)]
    [InlineData("v0.3.4", "ViVeTool-v0.3.4-IntelAmd-extra.zip", "IntelAmd", false)]
    public void DownloadProtocolIsPinnedToKnownVersionAndArchitecture(string tag, string name, string architecture, bool expected)
    {
        var url = $"https://github.com/thebookisclosed/ViVe/releases/download/{tag}/{name}";
        Assert.Equal(expected, ViveToolService.MatchesPinnedToolAsset(tag, name, url, architecture));
        Assert.False(ViveToolService.MatchesPinnedToolAsset(tag, name, "https://github.com/another/ViVe/releases/download/" + tag + "/" + name, architecture));
    }

    [Fact]
    public void InstalledToolManifestRequiresPinnedProtocolArchiveAndArchitecture()
    {
        const string archive = "cc27f073f3fe5dd2c3d947faf558fd4b2f8e34454f812689b0d65ee8a52e4147";
        var files = new Dictionary<string, string> { ["vivetool.exe"] = new string('a', 64) };
        var manifest = new ViveToolService.ToolManifest("v0.3.4", "IntelAmd", archive, files);
        Assert.True(ViveToolService.ValidToolManifest(manifest, "IntelAmd"));
        Assert.False(ViveToolService.ValidToolManifest(manifest, "SnapdragonArm64"));
        Assert.False(ViveToolService.ValidToolManifest(manifest with { Tag = "v0.3.5" }, "IntelAmd"));
        Assert.False(ViveToolService.ValidToolManifest(manifest with { ArchiveSha256 = new string('b', 64) }, "IntelAmd"));
        files["ViVeTool.exe"] = new string('c', 64);
        Assert.False(ViveToolService.ValidToolManifest(manifest, "IntelAmd"));
    }

    [Theory]
    [InlineData("01234", false)]
    [InlineData("000062762248", false)]
    [InlineData("62762248", true)]
    [InlineData("4294967296", false)]
    [InlineData("1234", true)]
    public void FeatureIdsMustUseCanonicalDecimalSyntax(string id, bool expected) =>
        Assert.Equal(expected, ViveToolService.ValidId(id));

    [Fact]
    public void MutationOutcomesRetainDistinctCatalogResultsWithoutReady()
    {
        foreach (var outcome in System.Enum.GetValues<ViveMutationOutcome>())
        {
            var parts = ViveToolService.MutationStatusParts(outcome);
            Assert.All(parts.Where(p => p.IsKey), p => Assert.NotEqual("Ready", p.Value));
            var state = new StatusService.State();
            using (var scope = state.BeginScope("mutation")) scope.EndParts(parts);
            Assert.Equal(StatusService.RenderParts(parts), state.Capture().Completion);
        }
        Assert.Contains(ViveToolService.MutationStatusParts(ViveMutationOutcome.RecoveryRequired), p => p.Value == "Health_RestoreFailed");
        Assert.Contains(ViveToolService.MutationStatusParts(ViveMutationOutcome.RolledBack), p => p.Value == "Health_RestoreDone");
    }

    [Fact]
    public void CustomIdsCannotBypassCuratedGroupDependencies()
    {
        Assert.False(ViveToolService.HasCompleteCuratedGroups(new[] { "57048231" }, true));
        Assert.False(ViveToolService.HasCompleteCuratedGroups(new[] { "57048231" }, false));
        Assert.True(ViveToolService.HasCompleteCuratedGroups(new[] { "57048231", "47205210", "56328729", "48433719" }, true));
        Assert.False(ViveToolService.HasCompleteCuratedGroups(new[] { "57048231", "47205210", "56328729", "48433719" }, false));
        Assert.True(ViveToolService.HasCompleteCuratedGroups(new[] { "55994763", "59162732" }, false));
        Assert.True(ViveToolService.HasCompleteCuratedGroups(new[] { "1234" }, true));
    }

    [Fact]
    public async Task DuplicateMutationInputIsBoundedBeforeNativeAdmission()
    {
        int count = 0;
        IEnumerable<string> Repeated()
        {
            while (count < 1000)
            {
                count++;
                yield return "1234";
            }
        }
        Assert.Equal(ViveMutationOutcome.Refused, await ViveToolService.ChangeWithResultAsync(Repeated(), true));
        Assert.Equal(65, count);
    }

    [Fact]
    public void UnknownOrMixedStoreNeverAuthorizesMutation()
    {
        Assert.False(ViveToolService.CanChangeObservedConfiguration(ViveConfigurationObservation.Unknown));
        Assert.False(ViveToolService.CanChangeObservedConfiguration(new(ViveFeatureState.Enabled, ViveFeatureState.NotFound, ViveFeatureState.Unknown, ViveFeatureState.Unknown)));
        Assert.False(ViveToolService.CanChangeObservedConfiguration(new(ViveFeatureState.Mixed, ViveFeatureState.Enabled, ViveFeatureState.Unknown, ViveFeatureState.Unknown)));
        Assert.False(ViveToolService.CanChangeObservedConfiguration(new(ViveFeatureState.Default, ViveFeatureState.Enabled, ViveFeatureState.Unknown, ViveFeatureState.Unknown)));
        Assert.True(ViveToolService.CanChangeObservedConfiguration(new(ViveFeatureState.Default, ViveFeatureState.Enabled, ViveFeatureState.NotFound, ViveFeatureState.Disabled)));
    }

    private sealed class InlineProgress : System.IProgress<(int Completed, int Total)>
    {
        internal readonly System.Collections.Generic.List<(int, int)> Values = new();
        public void Report((int Completed, int Total) value) => Values.Add(value);
    }

    [Fact]
    public async System.Threading.Tasks.Task DistinctReadProgressCountsEachIdOnlyOnce()
    {
        var progress = new InlineProgress();
        var result = await ViveToolService.ObserveIdsAsync(new[] { "1234", "1234", "2345" },
            _ => System.Threading.Tasks.Task.FromResult(ViveFeatureState.Enabled), progress: progress);
        Assert.Equal(2, result.Count);
        Assert.Equal(new[] { (0, 2), (1, 2), (2, 2) }, progress.Values);
    }

    [Fact]
    public async System.Threading.Tasks.Task BuildBoundReadStopsQueriesAndInvalidatesEarlierObservations()
    {
        const string original = "26340:9750:lab";
        string? build = original;
        int queried = 0;
        var ids = new[] { "1234", "1235", "1236" };
        var known = new ViveConfigurationObservation(ViveFeatureState.Enabled, ViveFeatureState.Enabled,
            ViveFeatureState.Enabled, ViveFeatureState.Enabled);
        var stable = await ViveToolService.ObserveBuildBoundAsync(ids, _ =>
            System.Threading.Tasks.Task.FromResult(known), () => build, System.Threading.CancellationToken.None);
        Assert.All(stable.Values, value => Assert.Equal(known, value));
        var results = await ViveToolService.ObserveBuildBoundAsync(ids, id =>
        {
            queried++;
            if (id == "1235") build = "26340:9751:lab";
            return System.Threading.Tasks.Task.FromResult(known);
        }, () => build, System.Threading.CancellationToken.None);
        Assert.Equal(2, queried);
        Assert.Equal(3, results.Count);
        Assert.All(results.Values, value => Assert.Equal(ViveConfigurationObservation.Unknown, value));
        build = null;
        queried = 0;
        await ViveToolService.ObserveBuildBoundAsync(ids, _ =>
        {
            queried++;
            return System.Threading.Tasks.Task.FromResult(ViveConfigurationObservation.Unknown);
        }, () => build, System.Threading.CancellationToken.None);
        Assert.Equal(0, queried);
    }

    [Fact]
    public void UserOverrideAbsenceIsDistinctFromUnknownOrMalformedPriority()
    {
        const string configured = "[1234]\nPriority : ImageDefault (0)\nState : Enabled (2)\n";
        Assert.Equal(ViveFeatureState.Enabled, ViveToolService.ParseQueryState(configured, "1234"));
        Assert.Equal(ViveFeatureState.Unknown, ViveToolService.ParseQueryState(configured, "1234", true));
        Assert.Equal(ViveFeatureState.Unknown, ViveToolService.ParseQueryState(configured.Replace("ImageDefault (0)", "Future (99)"), "1234", true));
        Assert.Equal(ViveFeatureState.Unknown, ViveToolService.ParseQueryState(configured.Replace("Enabled (2)", "Enabled (1)"), "1234", true));
        Assert.Equal(ViveFeatureState.Unknown, ViveToolService.ParseQueryState("[1234]\n", "1234", true));
        Assert.Equal(ViveFeatureState.Disabled, ViveToolService.ParseQueryState(configured + "Priority : User (8)\nState : Disabled (1)\n", "1234", true));
    }

    [Fact]
    public async Task AuthoritativeUserStoreOverridesIncompleteIdPriorityRead()
    {
        const string fingerprint = "26340:9750:lab";
        var stores = new List<string>();
        var idRead = new ViveConfigurationObservation(ViveFeatureState.Enabled, ViveFeatureState.Enabled,
            ViveFeatureState.Unknown, ViveFeatureState.Unknown);
        var values = await ViveToolService.ObserveWithUserStoresAsync(new[] { "1234", "1235" }, fingerprint,
            () => fingerprint, store =>
            {
                stores.Add(store);
                return Task.FromResult<IReadOnlyDictionary<string, ViveFeatureState>?>(store == "runtime"
                    ? new Dictionary<string, ViveFeatureState> { ["1234"] = ViveFeatureState.Disabled }
                    : new Dictionary<string, ViveFeatureState>());
            }, _ => Task.FromResult(idRead), System.Threading.CancellationToken.None);
        Assert.Equal(new[] { "runtime", "boot" }, stores);
        Assert.Equal(ViveFeatureState.Disabled, values["1234"].RuntimeUser);
        Assert.Equal(ViveFeatureState.NotFound, values["1234"].BootUser);
        Assert.Equal(ViveFeatureState.NotFound, values["1235"].RuntimeUser);
        Assert.Equal("Vive_StatusUpdated", ViveToolService.ObservationCompletionKey(values));
    }

    [Fact]
    public async Task BuildChangeDuringUserStoreReadDiscardsBatchWithoutFurtherQueries()
    {
        const string original = "26340:9750:lab";
        string current = original;
        int reads = 0;
        var values = await ViveToolService.ObserveWithUserStoresAsync(new[] { "1234" }, original,
            () => current, _ =>
            {
                reads++;
                current = "26340:9751:lab";
                return Task.FromResult<IReadOnlyDictionary<string, ViveFeatureState>?>(new Dictionary<string, ViveFeatureState>());
            }, _ => throw new InvalidOperationException("must not query ID"),
            System.Threading.CancellationToken.None);
        Assert.Equal(1, reads);
        Assert.Equal(ViveConfigurationObservation.Unknown, values["1234"]);
    }

    [Fact]
    public void ReadCompletionRequiresEveryStoreAndPriorityObservation()
    {
        var complete = new ViveConfigurationObservation(ViveFeatureState.Enabled, ViveFeatureState.Mixed,
            ViveFeatureState.Default, ViveFeatureState.NotFound);
        var rows = new Dictionary<string, ViveConfigurationObservation>();
        Assert.Equal("Check_Incomplete", ViveToolService.ObservationCompletionKey(rows));
        rows["1234"] = complete;
        Assert.Equal("Vive_StatusUpdated", ViveToolService.ObservationCompletionKey(rows));
        rows["1235"] = complete with { BootUser = ViveFeatureState.Unknown };
        Assert.Equal("Check_Incomplete", ViveToolService.ObservationCompletionKey(rows));
        rows["1235"] = ViveConfigurationObservation.Unknown;
        Assert.Equal("Check_Incomplete", ViveToolService.ObservationCompletionKey(rows));
    }

    [Fact]
    public async System.Threading.Tasks.Task ResearchIdsRemainReadOnlyEvenThroughCustomMutation()
    {
        foreach (var item in ViveCandidateCatalog.All)
        foreach (var id in item.Ids)
        {
            Assert.True(ViveCandidateCatalog.IsUncertified(id));
            Assert.Null(await ViveToolService.EnableAsync(new[] { id }));
            Assert.Null(await ViveToolService.DisableAsync(new[] { id }));
        }
    }

    [Fact]
    public async System.Threading.Tasks.Task CancelledReadDoesNotLaunchTheNextId()
    {
        using var cancel = new System.Threading.CancellationTokenSource();
        var progress = new InlineProgress();
        int calls = 0;
        await Assert.ThrowsAnyAsync<System.OperationCanceledException>(() =>
            ViveToolService.ObserveIdsAsync(new[] { "1234", "2345" }, _ =>
            {
                calls++;
                cancel.Cancel();
                return System.Threading.Tasks.Task.FromResult(ViveFeatureState.Enabled);
            }, cancel.Token, progress));
        Assert.Equal(1, calls);
        Assert.Equal(new[] { (0, 2) }, progress.Values);
    }

    [Theory]
    [InlineData("github.com")]
    [InlineData("GitHub.com")]
    [InlineData("api.github.com")]
    [InlineData("objects.githubusercontent.com")]
    [InlineData("release-assets.githubusercontent.com")]
    [InlineData("githubusercontent.com")]
    public void IsGitHubHost_AcceptsGitHubHosts(string host)
    {
        Assert.True(ViveToolService.IsGitHubHost(host));
    }

    [Theory]
    [InlineData("evilgithub.com")]
    [InlineData("notgithub.com")]
    [InlineData("github.com.evil.example")]
    [InlineData("evilgithubusercontent.com")]
    [InlineData("example.com")]
    [InlineData("")]
    public void IsGitHubHost_RejectsLookalikes(string host)
    {
        Assert.False(ViveToolService.IsGitHubHost(host));
    }
}
