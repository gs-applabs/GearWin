using System.Globalization;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

// Both defects were found by a live run on a Greek Windows PC with one public network.
public class ConsoleDecodingTests
{
    [Fact]
    public void ConsoleToolOutputUsesTheOemCodePage()
    {
        var info = NetworkService.ConsoleStart("ipconfig /all");
        int oem = CultureInfo.CurrentCulture.TextInfo.OEMCodePage;
        Assert.Equal(oem, info.StandardOutputEncoding!.CodePage);
        Assert.Equal(oem, info.StandardErrorEncoding!.CodePage);
    }

    [Fact]
    public async Task MetadataQueriesReturnNonLatinTextIntact()
    {
        var query = await RecoveryMetadataProbe.ReadPowerShellQueryAsync(
            "\"$([char]0x0395)$([char]0x03BB)$([char]0x03BB)\"", TimeSpan.FromSeconds(30), 256);
        Assert.True(query.Success, query.Output);
        Assert.Equal("Ελλ", query.Output);
    }

    // Windows PowerShell gives a single CIM object no Count property.
    [Fact]
    public async Task CountOfASingleObjectIsNotLost()
    {
        var query = await RecoveryMetadataProbe.ReadPowerShellQueryAsync(
            "@(Get-CimInstance Win32_OperatingSystem | Where-Object { $true }).Count", TimeSpan.FromSeconds(60), 64);
        Assert.True(query.Success, query.Output);
        Assert.True(NetworkService.ParsePositiveCount(query.Output));
    }
}
