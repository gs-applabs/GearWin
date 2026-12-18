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

        [Theory]
        [InlineData(false, false)]
        [InlineData(false, true)]
        [InlineData(true, false)]
        [InlineData(true, true)]
        public void DestinationConflictsAreBlockedButExistingDirectoriesCanBeMerged(bool sourceDirectory, bool destinationDirectory)
        {
            var root = Path.Combine(Path.GetTempPath(), "gearwin-conflict-" + Guid.NewGuid().ToString("N"));
            var src = Path.Combine(root, "src");
            var dst = Path.Combine(root, "dst");
            try
            {
                Directory.CreateDirectory(src);
                Directory.CreateDirectory(dst);
                var from = Path.Combine(src, "item");
                var to = Path.Combine(dst, "item");
                if (sourceDirectory) Directory.CreateDirectory(from);
                else File.WriteAllText(from, "source");
                if (destinationDirectory) Directory.CreateDirectory(to);
                else File.WriteAllText(to, "destination");
                var result = TransferPreflight.Inspect(src, dst);
                Assert.Equal(sourceDirectory && destinationDirectory, result.Ready);
                if (!destinationDirectory) Assert.Equal("destination", File.ReadAllText(to));
                else Assert.Empty(Directory.GetFileSystemEntries(to));
            }
            finally { Directory.Delete(root, true); }
        }

        [Theory]
        [InlineData("CON.txt", false)]
        [InlineData("LPT1", false)]
        [InlineData("COM¹.log", false)]
        [InlineData("NUL", false)]
        [InlineData("a:b", false)]
        [InlineData("a.", false)]
        [InlineData("a ", false)]
        [InlineData("a/b", false)]
        [InlineData("..", false)]
        [InlineData("COM10.txt", true)]
        [InlineData("έγγραφο.txt", true)]
        [InlineData("notes.txt", true)]
        public void PortableNamesUseConservativeWindowsCompatiblePolicy(string name, bool expected)
            => Assert.Equal(expected, TransferPreflight.IsPortableName(name));

        [Theory]
        [InlineData(4294967295L, "FAT32", true)]
        [InlineData(4294967296L, "fat32", false)]
        [InlineData(4294967296L, "exFAT", true)]
        [InlineData(4294967296L, "NTFS", true)]
        [InlineData(-1L, "NTFS", false)]
        public void FileSizeRespectsFat32Boundary(long bytes, string format, bool expected)
            => Assert.Equal(expected, TransferPreflight.FitsDestinationFileSystem(bytes, format));

        [Fact]
        public void VerifiedCopyPreservesSourceAndRefusesOverwrite()
        {
            var root = Path.Combine(Path.GetTempPath(), "gearwin-copy-" + Guid.NewGuid().ToString("N"));
            var src = Path.Combine(root, "src");
            var dst = Path.Combine(root, "dst");
            try
            {
                Directory.CreateDirectory(Path.Combine(src, "nested"));
                Directory.CreateDirectory(Path.Combine(src, "empty"));
                Directory.CreateDirectory(dst);
                var payload = new byte[300000];
                new Random(123).NextBytes(payload);
                var original = Path.Combine(src, "nested", "sample.bin");
                File.WriteAllBytes(original, payload);
                File.WriteAllBytes(Path.Combine(src, "zero"), Array.Empty<byte>());
                var result = TransferPreflight.Copy(src, dst);
                Assert.True(result.Complete, result.Message);
                Assert.Equal(2, result.Files);
                Assert.Equal(payload.Length, result.Bytes);
                Assert.Equal(payload, File.ReadAllBytes(Path.Combine(dst, "nested", "sample.bin")));
                Assert.Equal(payload, File.ReadAllBytes(original));
                Assert.True(Directory.Exists(Path.Combine(dst, "empty")));
                Assert.Empty(File.ReadAllBytes(Path.Combine(dst, "zero")));
                Assert.Empty(Directory.GetFiles(dst, "*.partial", SearchOption.AllDirectories));
                File.WriteAllText(Path.Combine(dst, "zero"), "keep");
                Assert.False(TransferPreflight.Copy(src, dst).Complete);
                Assert.Equal("keep", File.ReadAllText(Path.Combine(dst, "zero")));
            }
            finally { Directory.Delete(root, true); }
        }

        [Fact]
        public void CanceledCopyDoesNotWriteDestination()
        {
            var root = Path.Combine(Path.GetTempPath(), "gearwin-cancel-copy-" + Guid.NewGuid().ToString("N"));
            var src = Path.Combine(root, "src");
            var dst = Path.Combine(root, "dst");
            try
            {
                Directory.CreateDirectory(src);
                Directory.CreateDirectory(dst);
                File.WriteAllText(Path.Combine(src, "sample"), "original");
                using var cancel = new System.Threading.CancellationTokenSource();
                cancel.Cancel();
                var result = TransferPreflight.Copy(src, dst, cancel.Token);
                Assert.False(result.Complete);
                Assert.Equal(0, result.Files);
                Assert.Empty(Directory.GetFileSystemEntries(dst));
            }
            finally { Directory.Delete(root, true); }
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
    }
}
