using System;
using System.IO;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using OptimizerWpf.Services;

namespace OptimizerWpf;

// Automatic interactive installer-only window: no browser, network, main window, tray,
// user settings, or persistent player profile. Windows media support varies.
internal sealed class IntroWindow : Window
{
    internal const string VideoSha256 = "c667f04368a16f1a338ed26f630419df3e8c34d0b9a60b99adda0a5ccf361bf9";
    private readonly DispatcherTimer _deadline = new() { Interval = TimeSpan.FromSeconds(22) };
    private readonly DispatcherTimer _fallback = new() { Interval = TimeSpan.FromSeconds(3) };
    private readonly MediaElement _media = new() { LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Close,
        Stretch = Stretch.Uniform, Volume = 0.72, Opacity = 0, Visibility = Visibility.Visible };
    private readonly Image _poster = new() { Stretch = Stretch.Uniform };
    private readonly string _folder = Path.Combine(AppContext.BaseDirectory, "Assets", "intro");
    private bool _closed, _started, _posterOnly;
    private FileStream? _videoLock;

    internal static string SkipLabel(string? language) => language?.ToLowerInvariant() switch
    {
        "greek" => "Παράλειψη", "german" => "Überspringen", "french" => "Passer",
        "spanish" => "Omitir", "italian" => "Salta", "russian" => "Пропустить",
        "chinese" => "跳过", "japanese" => "スキップ", "portuguese" => "Ignorar",
        "korean" => "건너뛰기", "turkish" => "Atla", "arabic" => "تخطٍّ",
        "hindi" => "छोड़ें", _ => "Skip"
    };

    internal IntroWindow(string? language)
    {
        Title = "GearWin · GS App Labs";
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Topmost = true;
        ShowActivated = true;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        Background = new SolidColorBrush(Color.FromRgb(5, 8, 19));
        var area = SystemParameters.WorkArea;
        double width = Math.Max(240, Math.Min(1280, Math.Min(area.Width - 48, (area.Height - 80) * 16 / 9)));
        var root = new Grid { Width = width, Height = width * 9 / 16 };
        root.Children.Add(_poster);
        root.Children.Add(_media);
        var skip = new Button { Content = SkipLabel(language), Padding = new Thickness(12, 6, 12, 6),
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(10) };
        skip.Click += (_, _) => Finish();
        root.Children.Add(skip);
        Content = root;
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; Finish(); } };
        _deadline.Tick += (_, _) => Finish();
        _fallback.Tick += (_, _) =>
        {
            _fallback.Stop();
            if (_posterOnly) Finish();
            else { System.Diagnostics.Trace.TraceWarning("Installer intro: decoder startup timeout."); ShowPosterOnly(); }
        };
        _media.MediaOpened += (_, _) => { if (!_closed && !_posterOnly) { _fallback.Stop(); _media.Opacity = 1; _media.Visibility = Visibility.Visible; } };
        _media.MediaEnded += (_, _) => { if (!_posterOnly) Finish(); };
        _media.MediaFailed += (_, e) => { System.Diagnostics.Trace.TraceWarning("Installer intro: media failure " + e.ErrorException?.GetType().Name); ShowPosterOnly(); };
        ContentRendered += async (_, _) => { Activate(); await StartAsync(); };
        Closed += (_, _) =>
        {
            _closed = true; _deadline.Stop(); _fallback.Stop();
            try { _media.Close(); } catch { }
            _videoLock?.Dispose(); _videoLock = null;
        };
    }

    private void Finish()
    {
        if (_closed) return;
        _closed = true;
        Dispatcher.BeginInvoke(new Action(Close));
    }

    private void ShowPosterOnly()
    {
        if (_closed || _posterOnly) return;
        _posterOnly = true; // Guard against late decoder events and re-entrant MediaFailed.
        _fallback.Stop();
        try { _media.Close(); } catch { }
        _media.Visibility = Visibility.Collapsed;
        if (_poster.Source == null) { Finish(); return; }
        _fallback.Interval = TimeSpan.FromSeconds(3);
        _fallback.Start();
    }

    private async Task StartAsync()
    {
        if (_started || _closed) return;
        _started = true;
        _deadline.Start();
        try
        {
            var video = Path.Combine(_folder, "intro.webm");
            var poster = Path.Combine(_folder, "poster-clean.png");
            // Do not decode content from writable install locations or links.
            if (!SecureStorage.IsDirectoryAdminOnlyWritable(AppContext.BaseDirectory) ||
                !SecureStorage.IsDirectoryAdminOnlyWritable(_folder) ||
                !SecureStorage.IsProtectedFile(video) || !SecureStorage.IsProtectedFile(poster))
            { System.Diagnostics.Trace.TraceWarning("Installer intro: media path or permissions rejected."); Finish(); return; }

            using (var stream = new FileStream(poster, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (stream.Length > 2 * 1024 * 1024) { Finish(); return; }
                var image = new BitmapImage();
                image.BeginInit(); image.CacheOption = BitmapCacheOption.OnLoad;
                image.StreamSource = stream; image.DecodePixelWidth = 1280; image.EndInit(); image.Freeze();
                _poster.Source = image;
            }

            // Hold a read-only handle denying replacement during verification
            // and playback. The media source is always our fixed local path.
            var file = new FileStream(video, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (file.Length <= 0 || file.Length > 16 * 1024 * 1024) { file.Dispose(); Finish(); return; }
            _videoLock = file;
            string actual = await Task.Run(() => Convert.ToHexString(SHA256.HashData(file)));
            if (_closed) return;
            if (!string.Equals(actual, VideoSha256, StringComparison.OrdinalIgnoreCase)) { System.Diagnostics.Trace.TraceWarning("Installer intro: master hash mismatch."); ShowPosterOnly(); return; }
            if (!SystemParameters.ClientAreaAnimation) { ShowPosterOnly(); return; }
            _fallback.Interval = TimeSpan.FromSeconds(5);
            _fallback.Start(); // Bound decoder startup, not normal playback.
            _media.Source = new Uri(video, UriKind.Absolute);
            _media.Play();
        }
        catch (Exception ex) { System.Diagnostics.Trace.TraceWarning("Installer intro: " + ex.GetType().Name); ShowPosterOnly(); }
    }
}
