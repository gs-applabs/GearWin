using System.IO;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

// F03: the vault must never lose the original, never overwrite, and refuse damaged input.
// Everything runs on synthetic files in a fresh temporary folder.
public sealed class FolderVaultTests : IDisposable
{
    private const string Password = "fixture-password-1";
    private readonly string _root = Path.Combine(Path.GetTempPath(), "gearwin-vault-" + Guid.NewGuid().ToString("N"));
    private readonly string _source;
    private string Vault => _source + FolderLockService.VaultExtension;

    public FolderVaultTests()
    {
        _source = Path.Combine(_root, "source");
        Directory.CreateDirectory(Path.Combine(_source, "nested", "empty"));
        File.WriteAllText(Path.Combine(_source, "a.txt"), "alpha");
        File.WriteAllBytes(Path.Combine(_source, "nested", "b.bin"), Enumerable.Range(0, 4096).Select(i => (byte)i).ToArray());
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    private void AssertSourceIntact()
    {
        Assert.Equal("alpha", File.ReadAllText(Path.Combine(_source, "a.txt")));
        Assert.Equal(4096, new FileInfo(Path.Combine(_source, "nested", "b.bin")).Length);
    }

    private void AssertNoStage() => Assert.Empty(Directory.GetFileSystemEntries(_root, "*.tmp"));

    private sealed class CaptureProgress : IProgress<string>
    {
        internal readonly List<string> Keys = new();
        public void Report(string key) => Keys.Add(key);
    }

    [Fact]
    public async Task ProgressUsesOnlyCatalogKeysWithoutPasswordOrPath()
    {
        var progress = new CaptureProgress();
        await FolderLockService.LockFolderAsync(_source, Password, progress);
        await FolderLockService.UnlockFolderAsync(Vault, Password, Path.Combine(_root, "restored"), progress);
        Assert.Equal(new[] { "FolderLock_Compressing", "FolderLock_Encrypting", "FolderLock_Decrypting", "FolderLock_Extracting" }, progress.Keys);
    }

    [Fact]
    public async Task RoundTripRestoresIdenticalContentAndKeepsTheOriginal()
    {
        await FolderLockService.LockFolderAsync(_source, Password);
        AssertSourceIntact();
        var restored = Path.Combine(_root, "restored");
        await FolderLockService.UnlockFolderAsync(Vault, Password, restored);
        Assert.Equal("alpha", File.ReadAllText(Path.Combine(restored, "a.txt")));
        Assert.Equal(File.ReadAllBytes(Path.Combine(_source, "nested", "b.bin")),
            File.ReadAllBytes(Path.Combine(restored, "nested", "b.bin")));
        Assert.True(Directory.Exists(Path.Combine(restored, "nested", "empty")));
        AssertNoStage();
    }

    [Fact]
    public async Task WrongPasswordRestoresNothingAndKeepsTheVault()
    {
        await FolderLockService.LockFolderAsync(_source, Password);
        var before = File.ReadAllBytes(Vault);
        var restored = Path.Combine(_root, "restored");
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => FolderLockService.UnlockFolderAsync(Vault, "other", restored));
        Assert.False(Directory.Exists(restored));
        Assert.Equal(before, File.ReadAllBytes(Vault));
        AssertNoStage();
    }

    [Theory]
    [InlineData(0)]    // magic
    [InlineData(10)]   // salt
    [InlineData(30)]   // nonce
    [InlineData(40)]   // tag
    [InlineData(-1)]   // last ciphertext byte
    public async Task AnyAlteredByteIsRefused(int offset)
    {
        await FolderLockService.LockFolderAsync(_source, Password);
        var bytes = File.ReadAllBytes(Vault);
        bytes[offset < 0 ? bytes.Length + offset : offset] ^= 0x01;
        File.WriteAllBytes(Vault, bytes);
        var restored = Path.Combine(_root, "restored");
        await Assert.ThrowsAnyAsync<Exception>(() => FolderLockService.UnlockFolderAsync(Vault, Password, restored));
        Assert.False(Directory.Exists(restored));
        AssertSourceIntact();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(20)]
    [InlineData(100)]
    public async Task TruncatedVaultIsRefused(int length)
    {
        await FolderLockService.LockFolderAsync(_source, Password);
        File.WriteAllBytes(Vault, File.ReadAllBytes(Vault).Take(length).ToArray());
        var restored = Path.Combine(_root, "restored");
        await Assert.ThrowsAnyAsync<Exception>(() => FolderLockService.UnlockFolderAsync(Vault, Password, restored));
        Assert.False(Directory.Exists(restored));
    }

    [Fact]
    public async Task ExistingVaultAndExistingDestinationAreNeverOverwritten()
    {
        File.WriteAllText(Vault, "keep");
        await Assert.ThrowsAsync<IOException>(() => FolderLockService.LockFolderAsync(_source, Password));
        Assert.Equal("keep", File.ReadAllText(Vault));
        File.Delete(Vault);
        await FolderLockService.LockFolderAsync(_source, Password);
        var occupied = Path.Combine(_root, "occupied");
        Directory.CreateDirectory(occupied);
        File.WriteAllText(Path.Combine(occupied, "mine.txt"), "mine");
        await Assert.ThrowsAsync<IOException>(() => FolderLockService.UnlockFolderAsync(Vault, Password, occupied));
        Assert.Equal("mine", File.ReadAllText(Path.Combine(occupied, "mine.txt")));
        Assert.Single(Directory.GetFileSystemEntries(occupied));
    }

    [Fact]
    public async Task ReadFailureDuringCreationLeavesNoVaultAndNoStage()
    {
        using (new FileStream(Path.Combine(_source, "a.txt"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            await Assert.ThrowsAsync<IOException>(() => FolderLockService.LockFolderAsync(_source, Password));
        Assert.False(File.Exists(Vault));
        AssertNoStage();
        AssertSourceIntact();
    }

    [Fact]
    public async Task OversizedInputIsRefusedBeforeAnyVaultExists()
    {
        using (var big = new FileStream(Path.Combine(_source, "big.bin"), FileMode.CreateNew))
            big.SetLength(FolderLockService.MaxPlainBytes + 1);
        await Assert.ThrowsAsync<IOException>(() => FolderLockService.LockFolderAsync(_source, Password));
        Assert.False(File.Exists(Vault));
        AssertNoStage();
    }
}
