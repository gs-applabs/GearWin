using System;
using System.IO;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests
{
    public class HostsAndErrorLogTests
    {
        [Fact]
        public void UnreadableHostsIsNeverRewrittenOrReportedAsUnblocked()
        {
            var path = Path.Combine(Path.GetTempPath(), "gearwin-hosts-" + Guid.NewGuid().ToString("N"));
            File.WriteAllText(path, "127.0.0.1 keep.example\r\n");
            try
            {
                using var exclusive = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
                int saves = 0;
                bool Save(string _) { saves++; return true; }
                Assert.Null(NetworkService.TryReadHosts(path));
                Assert.False(NetworkService.BlockTelemetry(path, Save));
                Assert.False(NetworkService.UnblockTelemetry(path, Save));
                Assert.Equal(0, saves);
            }
            finally { File.Delete(path); }
        }

        [Fact]
        public void ReadableHostsKeepsExistingEntriesThroughBlockAndUnblock()
        {
            var path = Path.Combine(Path.GetTempPath(), "gearwin-hosts-" + Guid.NewGuid().ToString("N"));
            File.WriteAllText(path, "127.0.0.1 keep.example\r\n");
            try
            {
                bool Save(string content) { File.WriteAllText(path, content); return true; }
                Assert.True(NetworkService.BlockTelemetry(path, Save));
                Assert.Contains("keep.example", File.ReadAllText(path));
                Assert.True(NetworkService.UnblockTelemetry(path, Save));
                Assert.Contains("keep.example", File.ReadAllText(path));
                Assert.DoesNotContain("adnxs.com", File.ReadAllText(path));
            }
            finally { File.Delete(path); }
        }

        [Fact]
        public void MissingHostsReadsAsEmpty() =>
            Assert.Equal("", NetworkService.TryReadHosts(Path.Combine(Path.GetTempPath(), "gearwin-none-" + Guid.NewGuid().ToString("N"))));

        [Fact]
        public void DifferentErrorsAreLoggedWhileRepeatsAreLimited()
        {
            var filter = new RepeatedErrorFilter();
            var start = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            Assert.True(filter.ShouldLog(new InvalidOperationException("first"), start));
            Assert.False(filter.ShouldLog(new InvalidOperationException("first"), start.AddSeconds(1)));
            Assert.True(filter.ShouldLog(new InvalidOperationException("second"), start.AddSeconds(2)));
            Assert.True(filter.ShouldLog(new InvalidOperationException("first"), start.AddSeconds(31)));
        }
    }
}
