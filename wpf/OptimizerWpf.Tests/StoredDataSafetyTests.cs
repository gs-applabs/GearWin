using System.IO;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public class StoredDataSafetyTests
{
    private static byte[] Encrypted(string version, byte[] key, string text)
    {
        var nonce = RandomNumberGenerator.GetBytes(12);
        var plain = Encoding.UTF8.GetBytes(text);
        var cipher = new byte[plain.Length];
        var tag = new byte[16];
        using var aes = new AesGcm(key, 16);
        aes.Encrypt(nonce, plain, cipher, tag);
        return Encoding.ASCII.GetBytes(version).Concat(nonce).Concat(cipher).Concat(tag).ToArray();
    }

    // F04: synthetic database and key only; no real browser profile is read.
    [Fact]
    public void BrowserCopyIsReleasedAndUnreadableEntriesAreCounted()
    {
        var path = Path.Combine(Path.GetTempPath(), "gearwin-logins-" + Guid.NewGuid().ToString("N") + ".db");
        var key = RandomNumberGenerator.GetBytes(32);
        try
        {
            using (var setup = new SqliteConnection($"Data Source={path};Pooling=False"))
            {
                setup.Open();
                using var create = setup.CreateCommand();
                create.CommandText = "CREATE TABLE logins(origin_url TEXT, username_value TEXT, password_value BLOB);" +
                    "INSERT INTO logins VALUES('https://a.example','user',$ok),('https://b.example','user',$bound),('https://c.example','',$ok);";
                create.Parameters.AddWithValue("$ok", Encrypted("v10", key, "synthetic"));
                create.Parameters.AddWithValue("$bound", Encrypted("v20", RandomNumberGenerator.GetBytes(32), "other"));
                create.ExecuteNonQuery();
            }
            var (rows, unreadable) = PasswordVaultService.ReadLogins("Fixture", path, key);
            Assert.Equal("synthetic", Assert.Single(rows).Password);
            Assert.Equal(1, unreadable);
            File.Delete(path);
            Assert.False(File.Exists(path));
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    // F05
    [Fact]
    public void ClipboardStoreIsEncryptedAndLegacyIsRecognised()
    {
        var stored = ClipboardManagerService.EncodeStore(new[] { "fixture-entry", "δεύτερο" });
        Assert.DoesNotContain("fixture-entry", Encoding.UTF8.GetString(stored));
        Assert.Equal(new[] { "fixture-entry", "δεύτερο" }, ClipboardManagerService.DecodeStore(stored, out var legacy));
        Assert.False(legacy);
        var plain = Encoding.UTF8.GetBytes("[\"old\",\"old\",\"\"]");
        Assert.Equal(new[] { "old" }, ClipboardManagerService.DecodeStore(plain, out legacy));
        Assert.True(legacy);
        Assert.Null(ClipboardManagerService.DecodeStore(new byte[] { 1, 2, 3 }, out legacy));
        Assert.False(legacy);
    }

    // E05
    [Fact]
    public void XboxCustomLibraryFolderIsReadStrictly()
    {
        static byte[] Marker(string path) => Encoding.ASCII.GetBytes("RGBX").Concat(BitConverter.GetBytes(1))
            .Concat(Encoding.Unicode.GetBytes(path + "\0")).ToArray();
        Assert.Equal("Games\\Xbox", GameLibraryService.ParseGamingRoot(Marker("Games\\Xbox")));
        Assert.Equal("Παιχνίδια", GameLibraryService.ParseGamingRoot(Marker("Παιχνίδια")));
        Assert.Null(GameLibraryService.ParseGamingRoot(Marker("..\\Windows")));
        Assert.Null(GameLibraryService.ParseGamingRoot(Marker("C:\\Windows")));
        Assert.Null(GameLibraryService.ParseGamingRoot(Marker("")));
        Assert.Null(GameLibraryService.ParseGamingRoot(Encoding.ASCII.GetBytes("XXXXXXXXXXXX")));
    }

    [Fact]
    public void SteamManifestKeepsGreekNames()
    {
        var game = GameLibraryService.ParseSteamManifest(
            "\"AppState\" { \"appid\" \"7\" \"name\" \"Ο Θησαυρός\" \"installdir\" \"treasure\" \"StateFlags\" \"4\" }", @"D:\Lib");
        Assert.Equal("Ο Θησαυρός", game!.Name);
    }

    // B10: the request must never be able to destroy a file without telling the user.
    [Fact]
    public void RecycleRequestWarnsBeforeAnyPermanentRemoval()
    {
        Assert.Equal(RecycleBinSender.AllowUndo, RecycleBinSender.Flags & RecycleBinSender.AllowUndo);
        Assert.Equal(RecycleBinSender.WantNukeWarning, RecycleBinSender.Flags & RecycleBinSender.WantNukeWarning);
        var file = Path.Combine(Path.GetTempPath(), "gearwin-recycle-" + Guid.NewGuid().ToString("N") + ".txt");
        File.WriteAllText(file, "fixture");
        try
        {
            Assert.True(RecycleBinSender.IsEligible(file));
            Assert.False(RecycleBinSender.IsEligible(file + ".missing"));
            Assert.False(RecycleBinSender.IsEligible(Path.GetDirectoryName(file)!));
            Assert.False(RecycleBinSender.IsEligible(Path.Combine(Path.GetTempPath(), "*.txt")));
            Assert.False(RecycleBinSender.IsEligible(@"\\server\share\file.txt"));
            Assert.False(RecycleBinSender.IsEligible("relative.txt"));
            Assert.False(RecycleBinSender.Send(file + ".missing"));
            Assert.True(File.Exists(file));
        }
        finally { File.Delete(file); }
    }
}
