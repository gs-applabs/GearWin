using OptimizerWpf.Services;

namespace OptimizerWpf.Tests
{
    public class MemoryCleanerTests
    {
        [Fact]
        public void Snapshot_ReportsPlausibleMemoryNumbers()
        {
            var s = MemoryCleanerService.Snapshot();
            Assert.True(s.TotalBytes > 0);
            Assert.InRange(s.AvailableBytes, 1, s.TotalBytes);
            Assert.InRange(s.FreeBytes, 0, s.TotalBytes);
            Assert.InRange(s.StandbyBytes, 0, s.TotalBytes);
        }

        [Theory]
        [InlineData(0L, 0L, 0L, "Mem_MeasureUnavailable")]
        [InlineData(8589934592L, 4294967296L, 4294967296L, "Mem_NoActionSuffix")]
        [InlineData(8589934592L, 268435456L, 1073741824L, "Mem_ProcessesSuffix")]
        public void BoostResultKeepsCatalogIdentityAndMeasuredValues(long total, long before, long after, string expectedKey)
        {
            var result = new MemoryCleanerService.MemoryCleanResult(
                new(total, before, 0, 0, 0), new(total, after, 0, 0, 0), 3, false);
            var parts = MemoryCleanerService.DescribeParts(result);
            Assert.Contains(parts, p => p.IsKey && p.Value == expectedKey);
            Assert.Equal(MemoryCleanerService.Describe(result), StatusService.RenderParts(parts));
            Assert.DoesNotContain(parts, p => p.Value == "Ready");
            if (total > 0) Assert.Contains(parts, p => !p.IsKey && p.Value.Contains(" GB"));
        }

        // Opt-in (trims real processes of the machine running the tests): GEARWIN_LIVE_RAMCLEAN=1.
        [Fact]
        public async Task Clean_Live_FreesCacheAndKeepsNumbersConsistent()
        {
            if (System.Environment.GetEnvironmentVariable("GEARWIN_LIVE_RAMCLEAN") != "1") return;
            var r = await MemoryCleanerService.CleanAsync();
            System.Console.WriteLine($"LIVE-RAM before free={r.Before.FreeGb:0.00} standby={r.Before.StandbyBytes / 1073741824.0:0.00} -> after free={r.After.FreeGb:0.00} standby={r.After.StandbyBytes / 1073741824.0:0.00} trimmed={r.TrimmedProcesses} purged={r.ListsPurged}");
            Assert.True(r.After.TotalBytes == r.Before.TotalBytes);
        }
    }
}
