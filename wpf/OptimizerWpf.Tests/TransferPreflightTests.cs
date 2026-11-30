using System;
using System.IO;
using OptimizerWpf.Services;
namespace OptimizerWpf.Tests
{
    public sealed class TransferPreflightTests
    {
        [Fact]
        public void SeparateFoldersPassWithoutAnyDestinationWrites()
        {
            var root = Path.Combine(Path.GetTempPath(), "gearwin-test-" + Guid.NewGuid().ToString("N"));
            var src = Path.Combine(root, "src");
            var dst = Path.Combine(root, "dst");
            try
            {
                Directory.CreateDirectory(src);
                Directory.CreateDirectory(dst);
                File.WriteAllText(Path.Combine(src, "sample.txt"), "gear");
                var report = TransferPreflight.Inspect(src, dst);
                Assert.True(report.Ready, report.Message);
                Assert.Equal(1, report.FileCount);
                Assert.Equal(4, report.ByteCount);
                Assert.Empty(Directory.GetFileSystemEntries(dst));
                Assert.False(TransferPreflight.Inspect(src, src).Ready);
                Assert.False(TransferPreflight.Inspect(root, dst).Ready);
                Assert.False(TransferPreflight.Inspect(src, dst, 0).Ready);
            }
            finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        }

        [Fact]
        public void CanceledPreflightDoesNotPublishSuccessEvenForInvalidPaths()
        {
            using var cancel = new System.Threading.CancellationTokenSource();
            cancel.Cancel();
            Assert.Throws<System.OperationCanceledException>(() =>
                TransferPreflight.Inspect("", "", ct: cancel.Token));
        }

        [Fact]
        public void EntryLimitReportsPartialScanWithoutWritingDestination()
        {
            var root = Path.Combine(Path.GetTempPath(), "gearwin-limit-" + Guid.NewGuid().ToString("N"));
            var src = Path.Combine(root, "src");
            var dst = Path.Combine(root, "dst");
            try
            {
                Directory.CreateDirectory(src);
                Directory.CreateDirectory(dst);
                File.WriteAllText(Path.Combine(src, "one"), "1");
                File.WriteAllText(Path.Combine(src, "two"), "22");
                var report = TransferPreflight.Inspect(src, dst, 1);
                Assert.False(report.Ready);
                Assert.Equal(1, report.FileCount);
                Assert.Contains("limit", report.Message);
                Assert.Empty(Directory.GetFileSystemEntries(dst));
            }
            finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        }

        [Fact]
        public void DriveRootSourceOverlapsAnyFolderOnThatDrive()
        {
            // Regression: "C:\\" keeps its trailing separator, so the overlap check used to look for "C:\\\\" and miss it.
            var root = Path.GetPathRoot(Path.GetTempPath())!;
            var dst = Path.Combine(Path.GetTempPath(), "gearwin-root-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(dst);
                var forward = TransferPreflight.Inspect(root, dst);
                var backward = TransferPreflight.Inspect(dst, root);
                Assert.False(forward.Ready);
                Assert.False(backward.Ready);
                Assert.Contains("overlap", forward.Message);
                Assert.Contains("overlap", backward.Message);
            }
            finally { if (Directory.Exists(dst)) Directory.Delete(dst, true); }
        }
        [Fact]
        public void SharedCopyPreservesExistingDestinationAndSource()
        {
            var root = Path.Combine(Path.GetTempPath(), "gearwin-shared-copy-" + Guid.NewGuid().ToString("N"));
            var src = Path.Combine(root, "src");
            var dst = Path.Combine(root, "dst");
            try
            {
                Directory.CreateDirectory(Path.Combine(src, "nested"));
                Directory.CreateDirectory(dst);
                var content = new byte[300000];
                new Random(17).NextBytes(content);
                File.WriteAllBytes(Path.Combine(src, "nested", "sample.bin"), content);
                File.WriteAllText(Path.Combine(dst, "sample.bin"), "keep");
                var result = GearWin.Migration.FileTransfer.CopyToNewFolder(src, dst);
                Assert.True(result.Complete, result.Message);
                Assert.NotNull(result.OutputDirectory);
                Assert.Equal(content, File.ReadAllBytes(Path.Combine(result.OutputDirectory!, "nested", "sample.bin")));
                Assert.Equal(content, File.ReadAllBytes(Path.Combine(src, "nested", "sample.bin")));
                Assert.Equal("keep", File.ReadAllText(Path.Combine(dst, "sample.bin")));
            }
            finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        }

        [Fact]
        public void CanceledSharedCopyDoesNotWriteDestination()
        {
            var root = Path.Combine(Path.GetTempPath(), "gearwin-cancel-copy-" + Guid.NewGuid().ToString("N"));
            var src = Path.Combine(root, "src");
            var dst = Path.Combine(root, "dst");
            try
            {
                Directory.CreateDirectory(src);
                Directory.CreateDirectory(dst);
                File.WriteAllText(Path.Combine(src, "sample.txt"), "keep");
                using var cancellation = new System.Threading.CancellationTokenSource();
                cancellation.Cancel();
                Assert.Throws<System.OperationCanceledException>(() => GearWin.Migration.FileTransfer.CopyToNewFolder(src, dst, ct: cancellation.Token));
                Assert.Empty(Directory.GetFileSystemEntries(dst));
            }
            finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        }

    }
}
