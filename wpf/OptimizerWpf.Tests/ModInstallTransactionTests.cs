using System;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Threading;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public class ModInstallTransactionTests
{
    private static MemoryStream MakeZip(string name, byte[] payload)
    {
        var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            var entry = zip.CreateEntry(name);
            using var target = entry.Open();
            target.Write(payload);
        }
        stream.Position = 0;
        return stream;
    }

    [Fact]
    public void ReadsActualPayloadAndProducesSha256()
    {
        byte[] payload = [1, 2, 3, 4, 5];
        using var zip = MakeZip("assets/mod.dat", payload);
        var result = ModInstallTransaction.ReadPayloads(zip);
        var file = Assert.Single(result.Files);
        Assert.Equal("assets/mod.dat", file.RelativePath);
        Assert.Equal(5L, file.Bytes);
        Assert.Equal(5L, result.Bytes);
        Assert.Equal(Convert.ToHexString(SHA256.HashData(payload)), file.Sha256);
    }

    [Fact]
    public void CopiesOnlyValidatedPayloadAndProducesSameEvidence()
    {
        byte[] payload = [9, 8, 7];
        using var zip = MakeZip("mod/data.bin", payload);
        var expected = ModInstallTransaction.ReadPayloads(zip);
        zip.Position = 0;
        var output = new MemoryStream();
        var actual = ModInstallTransaction.ReadPayloads(zip, name =>
        {
            Assert.Equal("mod/data.bin", name);
            return output;
        });
        Assert.Equal(expected.Files[0], actual.Files[0]);
        Assert.Equal(payload, output.ToArray());
    }

    [Fact]
    public void UnsafeArchiveNeverOpensOutput()
    {
        using var zip = MakeZip("../escape.txt", [42]);
        Assert.Throws<InvalidDataException>(() => ModInstallTransaction.ReadPayloads(zip,
            _ => throw new InvalidOperationException("Output must not be opened.")));
    }

    [Fact]
    public void CancellationNeverOpensOutput()
    {
        using var zip = MakeZip("mod.dat", [42]);
        Assert.Throws<OperationCanceledException>(() => ModInstallTransaction.ReadPayloads(zip,
            _ => throw new InvalidOperationException("Output must not be opened."), new CancellationToken(true)));
    }
}
