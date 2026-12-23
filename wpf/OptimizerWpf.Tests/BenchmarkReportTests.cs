using System;
using System.IO;
using System.Text.Json;
using System.Threading;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public sealed class BenchmarkReportTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("gw-benchmark-report-").FullName;
    private string ReportPath => Path.Combine(_root, "report.json");
    private static BenchmarkResult Result(double write, double read, int minute, string? volume = "volume-a") =>
        new(write, read, null)
        {
            VolumeIdentity = volume,
            CapturedAtUtc = new DateTimeOffset(2026, 12, 21, 12, minute, 0, TimeSpan.Zero)
        };

    public void Dispose() => Directory.Delete(_root, true);

    [Fact]
    public void ReportContainsRealPairAndMethodologyWithoutVolumeIdentity()
    {
        var report = BenchmarkReport.Create(Result(125, 100, 2), Result(100, 200, 1), true)!;
        report.Save(ReportPath, default);
        var text = File.ReadAllText(ReportPath);
        using var doc = JsonDocument.Parse(text);
        var root = doc.RootElement;
        Assert.True(root.GetProperty("sameVolumeComparison").GetBoolean());
        Assert.Equal(256 * 1024 * 1024, root.GetProperty("workload").GetProperty("bytes").GetInt32());
        Assert.Equal(25d, root.GetProperty("comparison").GetProperty("WritePercent").GetDouble());
        Assert.Equal(-50d, root.GetProperty("comparison").GetProperty("ReadPercent").GetDouble());
        Assert.Equal(125d, root.GetProperty("current").GetProperty("WriteMiBps").GetDouble());
        Assert.DoesNotContain("volume-a", text);
    }

    [Fact]
    public void ReportCarriesTheSavedHistoryOfTheMeasuredVolumeOnly()
    {
        const string volume = @"\\?\Volume{11111111-1111-1111-1111-111111111111}";
        const string other = @"\\?\Volume{22222222-2222-2222-2222-222222222222}";
        var store = Path.Combine(_root, "history.json");
        BenchmarkHistoryService.RecordUnderLease(store, Result(100, 200, 1, volume));
        BenchmarkHistoryService.RecordUnderLease(store, Result(999, 999, 2, other));
        var receipt = BenchmarkHistoryService.RecordUnderLease(store, Result(125, 100, 3, volume));

        BenchmarkReport.Create(Result(125, 100, 3, volume), receipt.Previous, receipt.Saved, receipt.VolumeHistory)!
            .Save(ReportPath, default);

        var text = File.ReadAllText(ReportPath);
        using var doc = JsonDocument.Parse(text);
        var history = doc.RootElement.GetProperty("history");
        Assert.Equal(2, history.GetArrayLength());
        Assert.Equal(100d, history[0].GetProperty("WriteMiBps").GetDouble());
        Assert.Equal(125d, history[1].GetProperty("WriteMiBps").GetDouble());
        Assert.DoesNotContain("11111111", text);
        Assert.DoesNotContain(receipt.VolumeHistory[0].VolumeKey, text);
    }

    [Fact]
    public void MissingOrDifferentPriorNeverProducesComparison()
    {
        var current = Result(100, 100, 2);
        foreach (var previous in new[] { null, Result(100, 100, 1, "other"), Result(100, 100, 3) })
        {
            var report = BenchmarkReport.Create(current, previous, false)!;
            Assert.Null(report.Previous);
            Assert.Null(report.Comparison);
        }
    }

    [Fact]
    public void InvalidCurrentCannotBeExported()
    {
        Assert.Null(BenchmarkReport.Create(Result(0, 100, 1), null, false));
        Assert.Null(BenchmarkReport.Create(Result(100, 100, 1, null), null, false));
        Assert.Null(BenchmarkReport.Create(Result(100, 100, 1) with { Error = "failed" }, null, false));
    }

    [Fact]
    public void ExistingDestinationIsPreserved()
    {
        File.WriteAllText(ReportPath, "original");
        var report = BenchmarkReport.Create(Result(100, 100, 1), null, false)!;
        Assert.Throws<IOException>(() => report.Save(ReportPath, default));
        Assert.Equal("original", File.ReadAllText(ReportPath));
        Assert.Single(Directory.GetFiles(_root));
    }

    [Fact]
    public void CancelledExportCreatesNoReport()
    {
        var report = BenchmarkReport.Create(Result(100, 100, 1), null, false)!;
        Assert.Throws<OperationCanceledException>(() => report.Save(ReportPath, new CancellationToken(true)));
        Assert.Empty(Directory.GetFiles(_root));
    }
}
