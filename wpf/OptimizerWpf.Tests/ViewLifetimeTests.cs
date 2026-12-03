using System.Threading;
using System.Windows;
using System.Windows.Controls;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public class ViewLifetimeTests
{
    [Fact]
    public void LeavingAViewCancelsItsReadsAndReturningGetsAFreshToken()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var view = new UserControl();
                var lifetime = new ViewLifetime(view);
                var first = lifetime.Token;
                Assert.False(first.IsCancellationRequested);
                view.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));
                Assert.True(first.IsCancellationRequested);
                Assert.True(lifetime.Token.IsCancellationRequested);
                view.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
                Assert.False(lifetime.Token.IsCancellationRequested);
                Assert.True(first.IsCancellationRequested);
            }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        Assert.Null(failure);
    }

    [Fact]
    public async Task CancelledReadsStartNothingAndReturnNothing()
    {
        var left = new CancellationToken(canceled: true);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => NetworkService.IsDohEnabledAsync(left));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => NetworkService.IsOnPublicNetworkAsync(left));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => HealthCleanupService.GetWinREStatusAsync(left));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => HealthTimelineService.ScanAsync(ct: left));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => WifiPasswordService.GetProfilesAsync(left));
    }
}
