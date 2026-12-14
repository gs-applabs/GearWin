using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public class ViveCompatibilityEngineTests
{
    private const int Build = 26340;
    private const string Fingerprint = "26340:9750:lab";
    private static readonly ViveConfigurationObservation Readable = new(ViveFeatureState.Default,
        ViveFeatureState.Enabled, ViveFeatureState.NotFound, ViveFeatureState.Disabled);

    [Theory]
    [InlineData("26340:9750:lab", 26340, true)]
    [InlineData("26340:09750:lab", 26340, false)]
    [InlineData("26340:9750:lab", 26341, false)]
    [InlineData("19045:5000:lab", 19045, false)]
    [InlineData(null, 26340, false)]
    public void BuildIdentityIsExactAndWindows11Range(string? fingerprint, int build, bool expected) =>
        Assert.Equal(expected, ViveCompatibilityEngine.IsKnownWindows11Build(fingerprint, build));

    [Fact]
    public void DocumentaryReferenceCannotAuthorizeResearchMutation()
    {
        Assert.Equal("26340.9750", ViveCompatibilityEngine.BuildLabel(Fingerprint, Build));
        Assert.Null(ViveCompatibilityEngine.BuildLabel(null, Build));
        Assert.True(ViveCompatibilityEngine.MatchesDocumentedBuild("26340.9750", Fingerprint, Build));
        Assert.True(ViveCompatibilityEngine.MatchesDocumentedBuild("26340.9577 / 26340.9750", Fingerprint, Build));
        Assert.False(ViveCompatibilityEngine.MatchesDocumentedBuild("26340.9751", Fingerprint, Build));
        Assert.False(ViveCompatibilityEngine.MatchesDocumentedBuild("KB5124008", Fingerprint, Build));
        Assert.False(ViveCompatibilityEngine.MatchesDocumentedBuild("26340.9750 build varies", Fingerprint, Build));
        Assert.Equal(ViveConfigurationAdmission.ResearchOnly,
            ViveCompatibilityEngine.Classify("60761441", Readable, Fingerprint, Build));
    }

    [Fact]
    public void EffectiveConfigurationAndExactUserRestorabilityAreSeparate()
    {
        Assert.Equal(ViveConfigurationAdmission.ConfigurationReadable,
            ViveCompatibilityEngine.Classify("1234", Readable, Fingerprint, Build));
        Assert.Equal(ViveConfigurationAdmission.Unavailable,
            ViveCompatibilityEngine.Classify("1234", Readable with { Boot = ViveFeatureState.NotFound }, Fingerprint, Build));
        Assert.Equal(ViveConfigurationAdmission.Uncertain,
            ViveCompatibilityEngine.Classify("1234", Readable with { Runtime = ViveFeatureState.Mixed }, Fingerprint, Build));
        Assert.Equal(ViveConfigurationAdmission.UnrestorableUserOverride,
            ViveCompatibilityEngine.Classify("1234", Readable with { BootUser = ViveFeatureState.Default }, Fingerprint, Build));
        Assert.Equal(ViveConfigurationAdmission.UnrestorableUserOverride,
            ViveCompatibilityEngine.Classify("1234", Readable with { BootUser = ViveFeatureState.Unknown }, Fingerprint, Build));
        Assert.Equal(ViveConfigurationAdmission.UnknownBuild,
            ViveCompatibilityEngine.Classify("1234", Readable, null, Build));
    }

    [Fact]
    public async Task EntireMutationGroupIsReviewedBeforeAdmission()
    {
        int calls = 0;
        var ids = new[] { "1234", "1235" };
        Assert.True(await ViveCompatibilityEngine.ReviewMutationAsync(ids, Build, Fingerprint, () => Fingerprint,
            _ => { calls++; return Task.FromResult(Readable); }));
        Assert.Equal(2, calls);
        calls = 0;
        Assert.False(await ViveCompatibilityEngine.ReviewMutationAsync(ids, Build, Fingerprint, () => Fingerprint,
            _ => { calls++; return Task.FromResult(Readable with { BootUser = ViveFeatureState.Unknown }); }));
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task BuildChangeOrResearchRefusesFurtherQueries()
    {
        string fingerprint = Fingerprint;
        int calls = 0;
        Assert.False(await ViveCompatibilityEngine.ReviewMutationAsync(new[] { "1234", "1235" }, Build, Fingerprint,
            () => fingerprint, _ => { calls++; fingerprint = "26340:9751:lab"; return Task.FromResult(Readable); }));
        Assert.Equal(1, calls);
        Assert.False(await ViveCompatibilityEngine.ReviewMutationAsync(new[] { "60761441" }, Build, Fingerprint,
            () => Fingerprint, _ => throw new InvalidOperationException("research must not query on mutation path")));
        Assert.False(await ViveCompatibilityEngine.ReviewMutationAsync(new[] { "1234" }, Build, null,
            () => null, _ => throw new InvalidOperationException("unknown build must not query")));
    }
}
