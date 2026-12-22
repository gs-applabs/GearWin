namespace GearWin.Migration.Tests;

public sealed class LinuxSmartEvidenceTests
{
    [Fact]
    public void NvmeImportedCountersKeepWearAboveOneHundredAndKnownZero()
    {
        var row = LinuxSmartEvidence.Parse("""
            {"json_format_version":[1,0],"smartctl":{"exit_status":0},
             "device":{"protocol":"NVMe","name":"/dev/private-device"},"serial_number":"PRIVATE_SERIAL",
             "smart_status":{"passed":true},"nvme_smart_health_information_log":
             {"critical_warning":0,"temperature":35,"percentage_used":121,"available_spare":100,"media_errors":0,"power_on_hours":123}}
            """);
        Assert.Equal("NVMe", row.Protocol);
        Assert.Equal(true, row.ReportedPassed);
        Assert.Equal(121L, row.PercentageUsed);
        Assert.Equal(0UL, row.MediaErrors);
        Assert.Equal(35L, row.TemperatureCelsius);
        Assert.Equal(123L, row.PowerOnHours);
        Assert.False(row.AcquisitionIncomplete);
        string json = System.Text.Json.JsonSerializer.Serialize(row);
        Assert.DoesNotContain("PRIVATE_SERIAL", json);
        Assert.DoesNotContain("/dev/", json);
    }

    [Fact]
    public void ExitBitsAndUnknownsAreIndependentOfReportedPass()
    {
        var row = LinuxSmartEvidence.Parse("""
            {"json_format_version":[1,0],"smartctl":{"exit_status":77},"device":{"protocol":"ATA"},
             "smart_status":{"passed":true},"temperature":{"current":999},
             "nvme_smart_health_information_log":{"media_errors":0,"percentage_used":0}}
            """);
        Assert.True(row.AcquisitionIncomplete);
        Assert.True(row.FailureOrThresholdReported);
        Assert.True(row.HistoricalWarningReported);
        Assert.Equal(true, row.ReportedPassed);
        Assert.Null(row.TemperatureCelsius);
        Assert.Null(row.PercentageUsed);
        Assert.Null(row.MediaErrors);
    }

    [Fact]
    public void InvalidFormatAndDuplicateKeysAreRejected()
    {
        Assert.Throws<ArgumentException>(() => LinuxSmartEvidence.Parse("{}"));
        Assert.Throws<ArgumentException>(() => LinuxSmartEvidence.Parse("""
            {"json_format_version":[2,0],"smartctl":{"exit_status":0}}
            """));
        Assert.Throws<ArgumentException>(() => LinuxSmartEvidence.Parse("""
            {"json_format_version":[1,0],"smartctl":{"exit_status":0,"exit_status":8}}
            """));
        Assert.Throws<ArgumentException>(() => LinuxSmartEvidence.Parse("""
            {"json_format_version":[1,0],"smartctl":{"exit_status":-1}}
            """));
    }

    [Fact]
    public async Task AsyncImportIsBoundedAndHonorsCancellation()
    {
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => LinuxSmartEvidence.ReadBoundedAsync(new StringReader("input"), new CancellationToken(true)));
        await Assert.ThrowsAsync<IOException>(() => LinuxSmartEvidence.ReadBoundedAsync(new StringReader(new string('x', LinuxSmartEvidence.MaxCharacters+1)), CancellationToken.None));
        Assert.Equal("{}", await LinuxSmartEvidence.ReadBoundedAsync(new StringReader("{}"), CancellationToken.None));
    }

    [Fact]
    public void ImportIsBoundedAndHtmlDoesNotTreatPartialReportAsHealthCertification()
    {
        Assert.Throws<IOException>(() => LinuxSmartEvidence.ReadBounded(new StringReader(new string('x', LinuxSmartEvidence.MaxCharacters+1))));
        var row = LinuxSmartEvidence.Parse("""
            {"json_format_version":[1,0],"smartctl":{"exit_status":2},"smart_status":{"passed":true}}
            """);
        var snapshot = new LinuxHealthSnapshot(1, DateTimeOffset.UtcNow, "fixture", null, 500,
            new(null,null,null,null), null,null, new(false,true,Array.Empty<LinuxThermalZone>()))
            { ImportedSmart = row };
        string html = LinuxHealthReport.Render(snapshot);
        Assert.Contains("Imported SMART report", html);
        Assert.Contains("Acquisition incomplete", html);
        Assert.Contains("Not a live device observation", html);
        Assert.Contains("Unavailable", html);
    }
}
