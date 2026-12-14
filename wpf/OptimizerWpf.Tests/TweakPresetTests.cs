using System.Linq;
using OptimizerWpf.Services;
using Xunit;

namespace OptimizerWpf.Tests;

public class TweakPresetTests
{
    [Fact]
    public void EveryPresetMemberIsAnExistingReplayableSwitch()
    {
        var catalog = TweakService.AllMainTweaks().Concat(TweakService.AiCopilotTweaksSimple())
            .Concat(TweakService.PerfTweaksSimple()).Concat(TweakService.LighterWindowsTweaksSimple()).ToList();
        foreach (var preset in TweakPresets.All)
        {
            Assert.NotEqual(preset.NameKey, LanguageService.T(preset.NameKey));
            Assert.Equal(preset.Ids.Count, preset.Ids.Distinct().Count());
            foreach (var id in preset.Ids)
            {
                var tweak = Assert.Single(catalog, t => t.Id == id);
                Assert.True(ProfileImportPolicy.CanReplay(tweak), id);
                Assert.NotNull(tweak.DetectState);
            }
        }
    }

    [Fact]
    public void OnlySwitchesKnownToBeOffArePlanned()
    {
        var preset = new TweakPresets.Preset("x", new[] { "a", "b", "c" });
        var (pending, on, unknown) = TweakPresets.Plan(preset, new[] { "a", "b", "c", "d" }, row => row,
            row => row == "a" ? false : row == "b" ? true : (bool?)null);
        Assert.Equal(new[] { "a" }, pending.ToArray());
        Assert.Equal(new[] { "b" }, on.ToArray());
        Assert.Equal(new[] { "c" }, unknown.ToArray());
    }
}
