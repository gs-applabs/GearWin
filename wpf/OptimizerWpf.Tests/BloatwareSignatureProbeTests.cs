using OptimizerWpf.Services;
namespace OptimizerWpf.Tests;
public class BloatwareSignatureProbeTests
{
    [Theory]
    [InlineData(true, "Valid", 1)]
    [InlineData(true, "NotSigned", 2)]
    [InlineData(true, "HashMismatch", 3)]
    [InlineData(true, "NotTrusted", 4)]
    [InlineData(false, "Valid", 0)]
    [InlineData(true, "UnknownError", 0)]
    [InlineData(true, "Valid\nNotSigned", 0)]
    [InlineData(true, null, 0)]
    public void ReadbackNeverInflatesUnconfirmedEvidence(bool success, string? output, int expected) =>
        Assert.Equal(expected, (int)BloatwareSignatureProbe.Parse(success, output));

    [Fact]
    public void ScriptTreatsPathAsEncodedData()
    {
        const string path = @"C:\Program Files\O'Brien\app.exe";
        string script = BloatwareSignatureProbe.ScriptFor(path);
        Assert.DoesNotContain(path, script);
        Assert.Contains(System.Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(path)), script);
        Assert.Contains("Get-AuthenticodeSignature -LiteralPath $p", script);
    }
}
