using System;
using System.IO;
using System.Text;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public class ProfileImportPolicyTests
{
    [Theory]
    [InlineData("Office", true)]
    [InlineData("Γραφείο 1", true)]
    [InlineData("../other", false)]
    [InlineData("CON", false)]
    [InlineData("LPT1.txt", false)]
    [InlineData("AUX", false)]
    [InlineData("name.", false)]
    [InlineData(" name", false)]
    [InlineData("a:b", false)]
    public void NamesAreNotSilentlySanitized(string name, bool expected) =>
        Assert.Equal(expected, ProfileImportPolicy.ValidName(name));

    [Fact]
    public void LegacyAndNewSchemaRemainReadable()
    {
        FullProfileData Parse(string json) => ProfileImportPolicy.Parse(Encoding.UTF8.GetBytes(json));
        Assert.True(Parse("{\"Main:StorageSense\":true}").Tweaks["Main:StorageSense"]);
        Assert.False(Parse("{\"Tweaks\":{\"Main:StorageSense\":false},\"Language\":\"el\"}").Tweaks["Main:StorageSense"]);
    }

    [Theory]
    [InlineData("{\"Tweaks\":null}")]
    [InlineData("{\"Tweaks\":{\"A\":true,\"a\":false}}")]
    [InlineData("{\"Tweaks\":{},\"Language\":\"invalid\"}")]
    [InlineData("{\"Tweaks\":{},\"MenuMode\":\"invalid\"}")]
    [InlineData("[]")]
    public void InvalidProfilesAreRefused(string json) =>
        Assert.Throws<InvalidDataException>(() => ProfileImportPolicy.Parse(Encoding.UTF8.GetBytes(json)));

    [Fact]
    public void OversizeProfileRejectedBeforeParsing() =>
        Assert.Throws<InvalidDataException>(() => ProfileImportPolicy.Parse(new byte[ProfileImportPolicy.MaxBytes + 1]));

    [Fact]
    public void ProfileOperationGateRejectsOverlapAndOldLeaseCannotReleaseNewOwner()
    {
        var gate = new ProfileOperationGate();
        var first = gate.TryEnter();
        Assert.NotNull(first);
        Assert.Null(gate.TryEnter());
        first!.Dispose();
        using var second = gate.TryEnter();
        Assert.NotNull(second);
        first.Dispose();
        Assert.Null(gate.TryEnter());
    }

    [Fact]
    public void CaptureUsesFreshStatesAndCountsUnknownWithoutExecutingManualTweaks()
    {
        bool current = false;
        int manualReads = 0;
        var rows = new[]
        {
            ("Main:A", new SimpleTweak("A", "", () => throw new Exception(), () => throw new Exception(), () => current, "A")),
            ("Main:B", new SimpleTweak("B", "", () => { }, () => { }, () => false, "B")),
            ("Main:C", new SimpleTweak("C", "", () => { }, () => { }, () => throw new IOException(), "C")),
            ("Main:D", new SimpleTweak("D", "", () => { }, () => { }, null, "D")),
            ("Main:Hibernate", new SimpleTweak("Hibernate", "", () => { }, () => { }, () => { manualReads++; return true; }, "Hibernate"))
        };
        current = true;
        var snapshot = ProfileImportPolicy.CaptureTweaks(rows, default);
        Assert.True(snapshot.Tweaks["Main:A"]);
        Assert.False(snapshot.Tweaks["Main:B"]);
        Assert.Equal(2, snapshot.Tweaks.Count);
        Assert.Equal(2, snapshot.Unknown);
        Assert.Equal(0, manualReads);
    }

    [Fact]
    public void CaptureStopsAfterCancellationInsideDetector()
    {
        using var cts = new System.Threading.CancellationTokenSource();
        int laterReads = 0;
        var rows = new[]
        {
            ("A", new SimpleTweak("A", "", () => { }, () => { }, () => { cts.Cancel(); return true; }, "A")),
            ("B", new SimpleTweak("B", "", () => { }, () => { }, () => { laterReads++; return true; }, "B"))
        };
        Assert.Throws<OperationCanceledException>(() => ProfileImportPolicy.CaptureTweaks(rows, cts.Token));
        Assert.Equal(0, laterReads);
    }

    [Fact]
    public void HibernateIsManualOnlyEvenForNamedProfiles()
    {
        var tweak = new SimpleTweak("Hibernate", "", () => { }, () => { }, Id: "Hibernate");
        Assert.False(ProfileImportPolicy.CanReplay(tweak));
        Assert.True(ProfileImportPolicy.RequiresOffConfirmation(tweak, false));
        Assert.False(ProfileImportPolicy.RequiresOffConfirmation(tweak, true));
    }
}
