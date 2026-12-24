using System;
using System.IO;
using System.Linq;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests
{
    public sealed class R5ResidualTests : IDisposable
    {
        private readonly string _root = Directory.CreateTempSubdirectory("gw-residual-").FullName;
        public void Dispose() => Directory.Delete(_root, true);

        private static BenchmarkReport.Measurement Run(int minute, double write, double read) =>
            new(new DateTimeOffset(2026, 12, 1, 10, minute, 0, TimeSpan.Zero), write, read, null);

        private static BenchmarkReport Report(params BenchmarkReport.Measurement[] history) =>
            new(history.Length == 0 ? Run(0, 1, 1) : history[^1], null, null, false) { History = history };

        [Fact]
        public void RepeatabilityNeedsThreeRunsAndReportsMedianAndRange()
        {
            Assert.Null(Report(Run(1, 100, 200), Run(2, 110, 210)).Repeatability);

            var odd = Report(Run(1, 100, 200), Run(2, 130, 200), Run(3, 110, 200)).Repeatability!;
            Assert.Equal(3, odd.Runs);
            Assert.Equal(110d, odd.WriteMedianMiBps);
            Assert.Equal(30d / 110 * 100, odd.WriteRangePercent, 6);
            Assert.Equal(0d, odd.ReadRangePercent);

            var even = Report(Run(1, 100, 1), Run(2, 120, 2), Run(3, 140, 3), Run(4, 200, 4)).Repeatability!;
            Assert.Equal(130d, even.WriteMedianMiBps);
            Assert.Equal(2.5d, even.ReadMedianMiBps);
        }

        [Fact]
        public void ReplacingWritesTheNewTextAndLeavesNoTemporaryFile()
        {
            var path = Path.Combine(_root, "hosts");
            NetworkService.WriteReplacing(path, "first\r\n");
            NetworkService.WriteReplacing(path, "# Αποκλεισμός\r\n");

            Assert.Equal("# Αποκλεισμός\r\n", File.ReadAllText(path));
            Assert.NotEqual(0xEF, File.ReadAllBytes(path)[0]);
            Assert.Equal(new[] { path }, Directory.GetFiles(_root));
        }

        [Fact]
        public void UnreadableClipboardStoreIsSetAsideNotOverwritten()
        {
            var store = Path.Combine(_root, "ClipboardHistory.json");
            var bytes = new byte[] { 1, 2, 3 };
            Assert.True(ClipboardManagerService.SetAside(store));
            Assert.Empty(Directory.GetFiles(_root));

            File.WriteAllBytes(store, bytes);
            using (new FileStream(store, FileMode.Open, FileAccess.Read, FileShare.None))
                Assert.False(ClipboardManagerService.SetAside(store));

            Assert.True(ClipboardManagerService.SetAside(store));
            Assert.False(File.Exists(store));
            Assert.Equal(bytes, File.ReadAllBytes(store + ClipboardManagerService.UnreadSuffix));
        }
    }
}
