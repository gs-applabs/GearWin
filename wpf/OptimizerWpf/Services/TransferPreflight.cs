using System.Threading;
using System.Threading.Tasks;
using GearWin.Migration;

namespace OptimizerWpf.Services
{
    // Compatibility adapter; all folder safety and copy rules live in the migration core.
    public sealed record TransferCheck(bool Ready, long FileCount, long ByteCount, int SkippedLinks, string Message);

    public static class TransferPreflight
    {
        internal static Task<TransferCheck> InspectAsync(string sourcePath, string targetPath, CancellationToken ct = default) =>
            GearWinCore.RunAsync(CoreWork.TransferScan, () => Task.Run(() => Inspect(sourcePath, targetPath, ct: ct), ct), ct: ct);

        public static TransferCheck Inspect(string sourcePath, string targetPath, int maxEntries = 100000, CancellationToken ct = default)
        {
            var result = FileTransfer.Inspect(sourcePath, targetPath, maxEntries, ct);
            return new(result.Ready, result.FileCount, result.ByteCount, result.SkippedLinks, result.Message);
        }

        internal static Task<TransferCopyResult> CopyAsync(string sourcePath, string targetPath, CancellationToken ct) =>
            GearWinCore.RunAsync(CoreWork.Backup, () => Task.Run(() => FileTransfer.CopyToNewFolder(sourcePath, targetPath, ct: ct), ct), ct: ct);
    }
}
