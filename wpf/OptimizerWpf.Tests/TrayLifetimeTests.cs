using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public class TrayLifetimeTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(40)]
    [InlineData(63)]
    [InlineData(64)]
    [InlineData(512)]
    public void TooltipIsBoundedToLegacyNotifyIconLimit(int length)
    {
        string input = new('x', length);
        string output = TrayIconService.SafeTooltip(input);
        Assert.Equal(System.Math.Min(length, 63), output.Length);
        Assert.StartsWith(output, input);
    }

    [Fact]
    public void TooltipDoesNotSplitSurrogatePair()
    {
        string input = new string('x', 62) + "\U0001F600";
        Assert.Equal(new string('x', 62), TrayIconService.SafeTooltip(input));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void NotificationHistoryOnlyRecordsAcceptedSubmission(bool accepted)
    {
        int records = 0;
        Assert.Equal(accepted, UpdateNotificationService.RecordSubmittedNotification(() => accepted, () => records++));
        Assert.Equal(accepted ? 1 : 0, records);
    }

    [Fact]
    public void FailedSubmissionDoesNotConsumeNotificationMarker()
    {
        Assert.Throws<InvalidOperationException>(() => UpdateNotificationService.RecordSubmittedNotification(
            () => throw new InvalidOperationException(), () => throw new Exception("Unexpected marker write")));
    }

    [Fact]
    public void NativeBodyBoundDoesNotSplitSurrogates()
    {
        var input = new string('x', 253) + "\U0001F600" + "end";
        Assert.Equal(new string('x', 253) + "…", TrayIconService.BoundBalloonBody(input));
    }

}
