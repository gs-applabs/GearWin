using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public class ViveMutationTransactionTests
{
    private const string Banner = "ViVeTool v0.3.4 - Windows feature configuration tool\n";
    private const string Simple = "[1234]\nPriority : User (8)\nState : Enabled (2)\nType : Override (0)\n";

    [Theory]
    [InlineData("26100:0:lab", true)]
    [InlineData("26100:100:lab", true)]
    [InlineData("26100:0100:lab", false)]
    [InlineData("26100:2147483648:lab", false)]
    [InlineData("26100:9999999999:lab", false)]
    [InlineData("26300:100:lab", false)]
    public void BuildFingerprintRequiresCanonicalNativeUbr(string fingerprint, bool expected) =>
        Assert.Equal(expected, ViveMutationTransaction.ValidFingerprint(fingerprint, 26100));

    [Fact]
    public void FullStoreParserRejectsErrorsAndComplexUserOverrides()
    {
        Assert.Empty(ViveMutationTransaction.ParseUserStore(Banner)!);
        Assert.Null(ViveMutationTransaction.ParseUserStore(Banner + "Failed to query feature configurations"));
        Assert.Null(ViveMutationTransaction.ParseUserStore(Banner + Simple + Simple));
        Assert.Null(ViveMutationTransaction.ParseUserStore(Banner + Simple.Replace("[1234]", "[01234]")));
        Assert.Null(ViveMutationTransaction.ParseUserStore(Banner + Simple.Replace("[1234]", "[0]")));
        Assert.Equal(ViveFeatureState.Enabled, ViveMutationTransaction.ParseUserStore(Banner + Simple.Replace("[1234]", "[1]"))!["1"]);
        Assert.Null(ViveMutationTransaction.ParseUserStore("ViVeTool v0.4.0 - Windows feature configuration tool\n"));
        Assert.Equal(ViveFeatureState.Enabled, ViveMutationTransaction.ParseUserStore(Banner + Simple)!["1234"]);
        Assert.Equal(ViveFeatureState.Unknown, ViveMutationTransaction.ParseUserStore(Banner + Simple + "Variant : 2\n")!["1234"]);
        Assert.Equal(ViveFeatureState.Unknown, ViveMutationTransaction.ParseUserStore(Banner + Simple.Replace("Override (0)", "Experiment (1)"))!["1234"]);
    }

    [Fact]
    public async Task TransactionCannotBypassGroupDependencyAdmission()
    {
        Assert.Equal(ViveMutationOutcome.Refused, await ViveMutationTransaction.ExecuteAsync(new[] { "57048231" }, true,
            _ => throw new InvalidOperationException("must not query"), (_, _, _) => throw new InvalidOperationException("must not write"),
            _ => throw new InvalidOperationException("must not save"), () => throw new InvalidOperationException("must not clear")));
        var group = ViveFeatureDependencies.IdsFor(2);
        group[0] = "1234";
        Assert.Equal("57048231", ViveFeatureDependencies.IdsFor(2)[0]);
    }

    [Fact]
    public async Task ReviewedUserStoreDriftRefusesBeforeAnyJournalOrMutation()
    {
        var before = new Dictionary<string, ViveFeatureState>();
        var reviewed = new Dictionary<string, IReadOnlyDictionary<string, ViveFeatureState>>
        { ["runtime"] = before, ["boot"] = before };
        var current = new Dictionary<string, ViveFeatureState> { ["1234"] = ViveFeatureState.Disabled };
        Assert.Equal(ViveMutationOutcome.Refused, await ViveMutationTransaction.ExecuteAsync(new[] { "1234" }, true,
            _ => Task.FromResult<IReadOnlyDictionary<string, ViveFeatureState>?>(current),
            (_, _, _) => throw new InvalidOperationException("must not write"),
            _ => throw new InvalidOperationException("must not save"), () => throw new InvalidOperationException("must not clear"),
            reviewedStores: reviewed));
    }

    [Fact]
    public async Task NoOpCannotClaimSuccessAfterConfigurationDrift()
    {
        var calls = 0;
        var enabled = new Dictionary<string, ViveFeatureState> { ["1234"] = ViveFeatureState.Enabled };
        var disabled = new Dictionary<string, ViveFeatureState> { ["1234"] = ViveFeatureState.Disabled };
        Assert.Equal(ViveMutationOutcome.Refused, await ViveMutationTransaction.ExecuteAsync(new[] { "1234" }, true,
            _ => Task.FromResult<IReadOnlyDictionary<string, ViveFeatureState>?>(++calls <= 2 ? enabled : disabled),
            (_, _, _) => throw new InvalidOperationException("must not write"),
            _ => throw new InvalidOperationException("must not save"), () => throw new InvalidOperationException("must not clear")));
    }

    [Fact]
    public async Task PartialFailureRestoresOnlyAttemptedStoresIncludingAbsentOverride()
    {
        var runtime = new Dictionary<string, ViveFeatureState> { ["1234"] = ViveFeatureState.Disabled };
        var boot = new Dictionary<string, ViveFeatureState>();
        var writes = new List<(string, string, ViveFeatureState)>();
        bool saved = false, cleared = false;
        var outcome = await ViveMutationTransaction.ExecuteAsync(new[] { "1234" }, true,
            store => Task.FromResult<IReadOnlyDictionary<string, ViveFeatureState>?>(store == "runtime" ? runtime : boot),
            (store, id, state) =>
            {
                Assert.True(saved);
                writes.Add((store, id, state));
                var map = store == "runtime" ? runtime : boot;
                if (state == ViveFeatureState.NotFound) map.Remove(id); else map[id] = state;
                return Task.FromResult(!(store == "boot" && state == ViveFeatureState.Enabled));
            }, j => { Assert.True(j.IsValid()); saved = true; }, () => cleared = true);
        Assert.Equal(ViveMutationOutcome.RolledBack, outcome);
        Assert.Equal(ViveFeatureState.Disabled, runtime["1234"]);
        Assert.Empty(boot);
        Assert.True(cleared);
        Assert.Equal(new[] { ("runtime", "1234", ViveFeatureState.Enabled), ("boot", "1234", ViveFeatureState.Enabled),
            ("boot", "1234", ViveFeatureState.NotFound), ("runtime", "1234", ViveFeatureState.Disabled) }, writes);
    }

    [Fact]
    public async Task UncertainJournalSavePreventsAllWrites()
    {
        var empty = new Dictionary<string, ViveFeatureState>();
        var outcome = await ViveMutationTransaction.ExecuteAsync(new[] { "1234" }, true,
            _ => Task.FromResult<IReadOnlyDictionary<string, ViveFeatureState>?>(empty),
            (_, _, _) => throw new InvalidOperationException("must not write"),
            _ => throw new System.IO.IOException("save readback failed"),
            () => throw new InvalidOperationException("must not clear"));
        Assert.Equal(ViveMutationOutcome.RecoveryRequired, outcome);
    }

    [Fact]
    public async Task UncertainJournalCleanupDoesNotClaimApplied()
    {
        var stores = new Dictionary<string, Dictionary<string, ViveFeatureState>>
        {
            ["runtime"] = new(), ["boot"] = new()
        };
        bool saved = false;
        var outcome = await ViveMutationTransaction.ExecuteAsync(new[] { "1234" }, true,
            store => Task.FromResult<IReadOnlyDictionary<string, ViveFeatureState>?>(stores[store]),
            (store, id, state) => { stores[store][id] = state; return Task.FromResult(true); },
            _ => saved = true, () => throw new System.IO.IOException("cannot clear journal"));
        Assert.True(saved);
        Assert.Equal(ViveFeatureState.Enabled, stores["runtime"]["1234"]);
        Assert.Equal(ViveFeatureState.Enabled, stores["boot"]["1234"]);
        Assert.Equal(ViveMutationOutcome.RecoveryRequired, outcome);
    }

    [Fact]
    public void JournalRejectsUncertifiedOrDuplicateTargets()
    {
        Assert.False(new ViveMutationJournal(26100, "runtime:1234:Enabled\nruntime:1234:Disabled", ViveFeatureState.Enabled).IsValid());
        Assert.False(new ViveMutationJournal(26100, "runtime:1234:Default", ViveFeatureState.Enabled).IsValid());
        Assert.False(new ViveMutationJournal(26100, "other:1234:Disabled", ViveFeatureState.Enabled).IsValid());
        Assert.True(new ViveMutationJournal(26100, "runtime:1234:NotFound\nboot:1234:Disabled", ViveFeatureState.Enabled).IsValid());
    }

    [Fact]
    public async Task RecoveryRestoresOnlyDurablyAdmittedPrefix()
    {
        var runtime = new Dictionary<string, ViveFeatureState> { ["1234"] = ViveFeatureState.Enabled };
        var boot = new Dictionary<string, ViveFeatureState> { ["1234"] = ViveFeatureState.Enabled };
        var journal = new ViveMutationJournal(26100, "runtime:1234:Disabled\nboot:1234:NotFound", ViveFeatureState.Enabled, 1);
        bool cleared = false;
        var outcome = await ViveMutationTransaction.RecoverAsync(journal, 26100,
            store => Task.FromResult<IReadOnlyDictionary<string, ViveFeatureState>?>(store == "runtime" ? runtime : boot),
            (store, id, state) => { Assert.Equal("runtime", store); runtime[id] = state; return Task.FromResult(true); },
            () => cleared = true);
        Assert.Equal(ViveMutationOutcome.RolledBack, outcome);
        Assert.Equal(ViveFeatureState.Disabled, runtime["1234"]);
        Assert.Equal(ViveFeatureState.Enabled, boot["1234"]);
        Assert.True(cleared);
    }

    [Theory]
    [InlineData(26000, 1)]
    [InlineData(26100, 0)]
    public async Task RecoveryRejectsDifferentBuildAndLegacyUncheckpointedRecord(int build, int attempted)
    {
        var journal = new ViveMutationJournal(26100, "runtime:1234:Disabled", ViveFeatureState.Enabled, attempted);
        Assert.Equal(ViveMutationOutcome.RecoveryRequired, await ViveMutationTransaction.RecoverAsync(journal, build,
            _ => throw new InvalidOperationException(), (_, _, _) => throw new InvalidOperationException(),
            () => throw new InvalidOperationException()));
    }

    [Theory]
    [InlineData("26100:200:lab")]
    [InlineData(null)]
    public async Task RecoveryRefusesChangedUbrOrUnavailableFingerprint(string? current)
    {
        var journal = new ViveMutationJournal(26100, "runtime:1234:Disabled", ViveFeatureState.Enabled, 1, 1, "26100:100:lab");
        Assert.True(journal.IsValid());
        Assert.Equal(ViveMutationOutcome.RecoveryRequired, await ViveMutationTransaction.RecoverAsync(journal, 26100,
            _ => throw new InvalidOperationException("must not query"), (_, _, _) => throw new InvalidOperationException("must not write"),
            () => throw new InvalidOperationException("must not clear"), () => current));
        Assert.False(ViveMutationTransaction.MatchesBuild(journal with { BuildFingerprint = null }, 26100, "26100:100:lab"));
    }

    [Fact]
    public async Task BuildChangeAfterCheckpointPreventsWriteAndRetainsJournal()
    {
        int build = Environment.OSVersion.Version.Build;
        string fingerprint = $"{build}:100:lab";
        int writes = 0; bool cleared = false; ViveMutationJournal? journal = null;
        var values = new Dictionary<string, ViveFeatureState>();
        var outcome = await ViveMutationTransaction.ExecuteAsync(new[] { "1234" }, true,
            _ => Task.FromResult<IReadOnlyDictionary<string, ViveFeatureState>?>(values),
            (_, _, _) => { writes++; return Task.FromResult(true); },
            j => journal = j, () => cleared = true, j => { journal = j; fingerprint = $"{build}:101:lab"; },
            () => fingerprint);
        Assert.Equal(ViveMutationOutcome.RecoveryRequired, outcome);
        Assert.NotNull(journal);
        Assert.Equal($"{build}:100:lab", journal!.BuildFingerprint);
        Assert.Equal(1, journal.Attempted);
        Assert.Equal(0, writes);
        Assert.False(cleared);
    }

    [Fact]
    public async Task ExternalValueAfterCheckpointIsNotOverwrittenOrRolledBack()
    {
        var runtime = new Dictionary<string, ViveFeatureState>();
        var boot = new Dictionary<string, ViveFeatureState>();
        ViveMutationJournal? durable = null;
        bool cleared = false, injected = false;
        int writes = 0;
        var result = await ViveMutationTransaction.ExecuteAsync(new[] { "1234" }, true,
            store => Task.FromResult<IReadOnlyDictionary<string, ViveFeatureState>?>(store == "runtime" ? runtime : boot),
            (_, _, _) => { writes++; return Task.FromResult(true); },
            journal => durable = journal, () => cleared = true,
            journal =>
            {
                durable = journal;
                if (journal.Attempted == 1 && !injected)
                {
                    injected = true;
                    runtime["1234"] = ViveFeatureState.Enabled;
                }
            });
        Assert.Equal(ViveMutationOutcome.Refused, result);
        Assert.Equal(0, writes);
        Assert.Equal(0, durable!.Attempted);
        Assert.Equal(ViveFeatureState.Enabled, runtime["1234"]);
        Assert.True(cleared);
    }

    [Fact]
    public async Task FailedCheckpointRewindRetainsRecoveryWithoutWriting()
    {
        var values = new Dictionary<string, ViveFeatureState>();
        int writes = 0;
        bool cleared = false;
        var result = await ViveMutationTransaction.ExecuteAsync(new[] { "1234" }, true,
            _ => Task.FromResult<IReadOnlyDictionary<string, ViveFeatureState>?>(values),
            (_, _, _) => { writes++; return Task.FromResult(true); },
            _ => { }, () => cleared = true,
            journal =>
            {
                if (journal.Attempted == 0) throw new System.IO.IOException("rewind uncertain");
                values["1234"] = ViveFeatureState.Enabled;
            });
        Assert.Equal(ViveMutationOutcome.RecoveryRequired, result);
        Assert.Equal(0, writes);
        Assert.False(cleared);
    }

    [Fact]
    public async Task BuildPinnedMutationRequiresDurableCheckpointBeforeAnyReadOrWrite()
    {
        int build = Environment.OSVersion.Version.Build;
        Assert.Equal(ViveMutationOutcome.Refused, await ViveMutationTransaction.ExecuteAsync(new[] { "1234" }, true,
            _ => throw new InvalidOperationException("must not query"), (_, _, _) => throw new InvalidOperationException("must not write"),
            _ => throw new InvalidOperationException("must not save"), () => throw new InvalidOperationException("must not clear"),
            readFingerprint: () => $"{build}:100:lab"));
    }

    [Fact]
    public async Task RecoveryPreflightRejectsUnexpectedMemberBeforeAnyWrite()
    {
        var journal = new ViveMutationJournal(26100, "runtime:1234:Disabled\nboot:1234:NotFound", ViveFeatureState.Enabled, 2);
        Assert.Equal(ViveMutationOutcome.RecoveryRequired, await ViveMutationTransaction.RecoverAsync(journal, 26100,
            store => Task.FromResult<IReadOnlyDictionary<string, ViveFeatureState>?>(new Dictionary<string, ViveFeatureState>
            { ["1234"] = store == "runtime" ? ViveFeatureState.Enabled : ViveFeatureState.Unknown }),
            (_, _, _) => throw new InvalidOperationException("must not write"), () => throw new InvalidOperationException("must not clear")));
    }

    [Fact]
    public async Task FailedCheckpointNeverStartsNextMutation()
    {
        var values = new Dictionary<string, ViveFeatureState>();
        int writes = 0;
        var result = await ViveMutationTransaction.ExecuteAsync(new[] { "1234" }, true,
            _ => Task.FromResult<IReadOnlyDictionary<string, ViveFeatureState>?>(values),
            (_, _, _) => { writes++; return Task.FromResult(true); },
            _ => { }, () => throw new InvalidOperationException("must retain uncertain checkpoint"), _ => throw new System.IO.IOException("checkpoint fixture"));
        Assert.Equal(ViveMutationOutcome.RecoveryRequired, result);
        Assert.Equal(0, writes);
    }

    [Fact]
    public async Task UncertainLaterCheckpointRetainsAdmittedPrefixForRecovery()
    {
        var runtime = new Dictionary<string, ViveFeatureState>();
        var boot = new Dictionary<string, ViveFeatureState>();
        var writes = new List<string>();
        ViveMutationJournal? durable = null;
        var outcome = await ViveMutationTransaction.ExecuteAsync(new[] { "1234" }, true,
            store => Task.FromResult<IReadOnlyDictionary<string, ViveFeatureState>?>(store == "runtime" ? runtime : boot),
            (store, id, state) =>
            {
                writes.Add(store);
                (store == "runtime" ? runtime : boot)[id] = state;
                return Task.FromResult(true);
            }, journal => durable = journal,
            () => throw new InvalidOperationException("must retain uncertain checkpoint"),
            journal =>
            {
                durable = journal;
                if (journal.Attempted == 2) throw new System.IO.IOException("checkpoint readback failed");
            });
        Assert.Equal(ViveMutationOutcome.RecoveryRequired, outcome);
        Assert.Equal(new[] { "runtime" }, writes);
        Assert.Equal(2, durable!.Attempted);
        Assert.Empty(boot);
        Assert.Equal(ViveFeatureState.Enabled, runtime["1234"]);
        bool cleared = false;
        var recovered = await ViveMutationTransaction.RecoverAsync(durable, durable.Build,
            store => Task.FromResult<IReadOnlyDictionary<string, ViveFeatureState>?>(store == "runtime" ? runtime : boot),
            (store, id, state) =>
            {
                var values = store == "runtime" ? runtime : boot;
                if (state == ViveFeatureState.NotFound) values.Remove(id); else values[id] = state;
                return Task.FromResult(true);
            }, () => cleared = true);
        Assert.Equal(ViveMutationOutcome.RolledBack, recovered);
        Assert.True(cleared);
        Assert.Empty(runtime);
        Assert.Empty(boot);
    }

    [Fact]
    public async Task NewJournalWithZeroAdmittedStepsClearsWithoutMutation()
    {
        var journal = new ViveMutationJournal(26100, "runtime:1234:Disabled", ViveFeatureState.Enabled, 0, 1);
        bool cleared = false;
        Assert.Equal(ViveMutationOutcome.RolledBack, await ViveMutationTransaction.RecoverAsync(journal, 26100,
            _ => throw new InvalidOperationException("must not query"),
            (_, _, _) => throw new InvalidOperationException("must not write"), () => cleared = true));
        Assert.True(cleared);
    }

    [Fact]
    public async Task RecoveryAlreadyRestoredClearsWithoutWriting()
    {
        var journal = new ViveMutationJournal(26100, "runtime:1234:NotFound", ViveFeatureState.Enabled, 1);
        bool cleared = false;
        var outcome = await ViveMutationTransaction.RecoverAsync(journal, 26100,
            _ => Task.FromResult<IReadOnlyDictionary<string, ViveFeatureState>?>(new Dictionary<string, ViveFeatureState>()),
            (_, _, _) => throw new InvalidOperationException("must not write"), () => cleared = true);
        Assert.Equal(ViveMutationOutcome.RolledBack, outcome);
        Assert.True(cleared);
    }

    [Fact]
    public async Task RecoveryFailedReadbackRetainsJournal()
    {
        var journal = new ViveMutationJournal(26100, "runtime:1234:Disabled", ViveFeatureState.Enabled, 1);
        bool cleared = false;
        int writes = 0;
        var outcome = await ViveMutationTransaction.RecoverAsync(journal, 26100,
            _ => Task.FromResult<IReadOnlyDictionary<string, ViveFeatureState>?>(new Dictionary<string, ViveFeatureState>
            { ["1234"] = ViveFeatureState.Enabled }),
            (_, _, _) => { writes++; return Task.FromResult(true); }, () => cleared = true);
        Assert.Equal(ViveMutationOutcome.RecoveryRequired, outcome);
        Assert.Equal(1, writes);
        Assert.False(cleared);
    }

    [Fact]
    public async Task UnknownSnapshotPreventsAnyWriteOrJournal()
    {
        var outcome = await ViveMutationTransaction.ExecuteAsync(new[] { "1234" }, true,
            _ => Task.FromResult<IReadOnlyDictionary<string, ViveFeatureState>?>(null),
            (_, _, _) => throw new InvalidOperationException("must not write"),
            _ => throw new InvalidOperationException("must not save"), () => throw new InvalidOperationException());
        Assert.Equal(ViveMutationOutcome.Refused, outcome);
    }

    [Fact]
    public async Task UnrestorableExternalValueRetainsJournal()
    {
        var runtime = new Dictionary<string, ViveFeatureState>();
        bool saved = false, cleared = false;
        var outcome = await ViveMutationTransaction.ExecuteAsync(new[] { "1234" }, true,
            _ => Task.FromResult<IReadOnlyDictionary<string, ViveFeatureState>?>(runtime),
            (_, id, _) => { runtime[id] = ViveFeatureState.Unknown; return Task.FromResult(false); },
            _ => saved = true, () => cleared = true);
        Assert.Equal(ViveMutationOutcome.RecoveryRequired, outcome);
        Assert.True(saved);
        Assert.False(cleared);
    }
}
