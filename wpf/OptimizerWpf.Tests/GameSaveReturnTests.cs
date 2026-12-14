using System;
using System.IO;
using OptimizerWpf.Services;
using Xunit;

namespace OptimizerWpf.Tests;

public class GameSaveReturnTests
{
    [Fact]
    public void OnlyMissingSavesAreCopiedBackAndNothingIsReplaced()
    {
        var work = Directory.CreateTempSubdirectory("gearwin-saves-").FullName;
        try
        {
            var live = Path.Combine(work, "live", "Saved Games");
            var extracted = Path.Combine(work, "extracted");
            var archived = Path.Combine(extracted, "Saved Games", "Game", "slots");
            Directory.CreateDirectory(archived);
            Directory.CreateDirectory(Path.Combine(live, "Game"));
            File.WriteAllText(Path.Combine(archived, "one.sav"), "archived one");
            File.WriteAllText(Path.Combine(extracted, "Saved Games", "Game", "same.sav"), "same");
            File.WriteAllText(Path.Combine(live, "Game", "same.sav"), "same");
            File.WriteAllText(Path.Combine(extracted, "Saved Games", "Game", "newer.sav"), "old progress");
            File.WriteAllText(Path.Combine(live, "Game", "newer.sav"), "new progress");
            Directory.CreateDirectory(Path.Combine(extracted, "Elsewhere"));
            File.WriteAllText(Path.Combine(extracted, "Elsewhere", "ignored.txt"), "x");

            var plan = GameSaveReturn.Plan(extracted, new[] { live });
            Assert.Single(plan.Missing);
            Assert.Equal(1, plan.Same);
            Assert.Equal(1, plan.Different);

            Assert.Equal((1, 0), GameSaveReturn.CopyMissing(plan));
            Assert.Equal("archived one", File.ReadAllText(Path.Combine(live, "Game", "slots", "one.sav")));
            Assert.Equal("new progress", File.ReadAllText(Path.Combine(live, "Game", "newer.sav")));
            Assert.False(Directory.Exists(Path.Combine(live, "Elsewhere")));

            // A file that appeared after the preview is reported, never overwritten.
            Assert.Equal((0, 1), GameSaveReturn.CopyMissing(plan));
        }
        finally { Directory.Delete(work, true); }
    }
}
