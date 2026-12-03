using System.Threading;
using System.Windows;

namespace OptimizerWpf.Services;

// Cancellation that follows one view or window: reads started for a screen the user
// has left are cancelled and publish nothing. A returning view gets a fresh token.
// Construct it before the view subscribes its own Loaded handlers.
internal sealed class ViewLifetime
{
    private CancellationTokenSource? _source = new();

    internal ViewLifetime(FrameworkElement view)
    {
        if (view is Window window)
        {
            window.Closed += (_, _) => Leave();
            return;
        }
        view.Loaded += (_, _) => _source ??= new CancellationTokenSource();
        view.Unloaded += (_, _) => Leave();
    }

    internal CancellationToken Token => _source?.Token ?? new CancellationToken(canceled: true);

    private void Leave()
    {
        var source = _source;
        _source = null;
        if (source == null) return;
        source.Cancel();
        source.Dispose();
    }
}
