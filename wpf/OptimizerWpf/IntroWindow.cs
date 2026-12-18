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
    // Process exit codes, so setup tests can tell real playback from a fallback.
    internal const int Played = 0, PosterFallback = 3, Rejected = 4, Skipped = 5, Incomplete = 6;
    internal int Outcome { get; private set; } = Incomplete;
    private bool _mediaOpened;
    internal const string VideoSha256 = "982a11f4764321173e97d0e78ecb9ec6da309ceeb545d004786555e034f798f6";
    private readonly DispatcherTimer _deadline = new() { Interval = TimeSpan.FromSeconds(22) };
    private readonly DispatcherTimer _fallback = new() { Interval = TimeSpan.FromSeconds(3) };
    // Created only after the poster is on screen: without Windows Media Player (N editions, Server, Sandbox) a
    // MediaElement fails as soon as it exists, and the poster must still be shown.
    private MediaElement? _media;
    private readonly Grid _root;
    private readonly Button _sound;
    private readonly Slider _volume;
    private readonly StackPanel _audioControls;
    private double _level = 0.72;
    private readonly string? _language;
    private bool _muted;
    private readonly Image _poster = new() { Stretch = Stretch.Uniform };
    private readonly string _folder = Path.Combine(AppContext.BaseDirectory, "Assets", "intro");
    private bool _closed, _started, _posterOnly;
    private FileStream? _videoLock;

    // While the intro plays the program does not open: a normal start waits for this lock, then shows its splash.
    internal const string RunningMutexName = @"Local\GearWin.InstallerIntro";

    internal static bool WaitWhilePlaying(TimeSpan limit, string name = RunningMutexName)
    {
        if (!System.Threading.Mutex.TryOpenExisting(name, out var playing)) return true;
        using (playing)
        {
            try { if (!playing.WaitOne(limit)) return false; }
            catch (System.Threading.AbandonedMutexException) { } // the intro process ended: that is the normal case
            playing.ReleaseMutex();
            return true;
        }
    }

    internal static string SkipLabel(string? language) => language?.ToLowerInvariant() switch
    {
        "greek" => "Παράλειψη", "german" => "Überspringen", "french" => "Passer",
        "spanish" => "Omitir", "italian" => "Salta", "russian" => "Пропустить",
        "chinese" => "跳过", "japanese" => "スキップ", "portuguese" => "Ignorar",
        "korean" => "건너뛰기", "turkish" => "Atla", "arabic" => "تخطٍّ",
        "hindi" => "छोड़ें", _ => "Skip"
    };

    internal static string SoundLabel(string? language, bool muted) => language?.ToLowerInvariant() switch
    {
        "greek" => muted ? "Ενεργοποίηση ήχου" : "Σίγαση",
        "german" => muted ? "Ton einschalten" : "Stummschalten",
        "french" => muted ? "Activer le son" : "Couper le son",
        "spanish" => muted ? "Activar sonido" : "Silenciar",
        "italian" => muted ? "Attiva audio" : "Disattiva audio",
        "russian" => muted ? "Включить звук" : "Выключить звук",
        "chinese" => muted ? "取消静音" : "静音",
        "japanese" => muted ? "ミュート解除" : "ミュート",
        "portuguese" => muted ? "Ativar som" : "Silenciar",
        "korean" => muted ? "음소거 해제" : "음소거",
        "turkish" => muted ? "Sesi aç" : "Sesi kapat",
        "arabic" => muted ? "تشغيل الصوت" : "كتم الصوت",
        "hindi" => muted ? "ध्वनि चालू करें" : "ध्वनि बंद करें",
        _ => muted ? "Unmute" : "Mute"
    };

    internal static string VolumeLabel(string? language) => language?.ToLowerInvariant() switch
    {
        "greek" => "Ένταση ήχου", "german" => "Lautstärke", "french" => "Volume",
        "spanish" => "Volumen", "italian" => "Volume", "russian" => "Громкость",
        "chinese" => "音量", "japanese" => "音量", "portuguese" => "Volume",
        "korean" => "음량", "turkish" => "Ses düzeyi", "arabic" => "مستوى الصوت",
        "hindi" => "ध्वनि स्तर", _ => "Volume"
    };

    private void UpdateSound()
    {
        var label = SoundLabel(_language, _muted);
        _sound.Content = _muted ? "🔇" : "🔊";
        _sound.ToolTip = label;
        System.Windows.Automation.AutomationProperties.SetName(_sound, label);
        if (_media != null) { _media.Volume = _level; _media.IsMuted = _muted; }
    }

    // The approved look of the family intro (intro.css of the other apps), not the classic Windows button.
    private const string SkipTemplate = """
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                         xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="Button">
          <Grid>
            <Border x:Name="Focus" Margin="-3" CornerRadius="9" BorderThickness="2" BorderBrush="#79DDFF" Visibility="Collapsed"/>
            <Border x:Name="Face" CornerRadius="6" BorderThickness="1" BorderBrush="{TemplateBinding BorderBrush}"
                    Background="{TemplateBinding Background}" Padding="{TemplateBinding Padding}">
              <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/>
            </Border>
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="Face" Property="BorderBrush" Value="#79DDFF"/></Trigger>
            <Trigger Property="IsKeyboardFocused" Value="True"><Setter TargetName="Focus" Property="Visibility" Value="Visible"/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
        """;

    internal static Button SkipButton(string? language, double width, double height) => new()
    {
        Content = SkipLabel(language) + " ⏵",
        Template = (ControlTemplate)System.Windows.Markup.XamlReader.Parse(SkipTemplate),
        Background = new SolidColorBrush(Color.FromArgb(0xE8, 0x10, 0x1B, 0x30)),
        BorderBrush = new SolidColorBrush(Color.FromRgb(0x79, 0x96, 0xB6)),
        Foreground = new SolidColorBrush(Color.FromRgb(0xEE, 0xF6, 0xFF)),
        FontFamily = new FontFamily("Segoe UI"), FontSize = 14, FontWeight = FontWeights.Medium,
        Padding = new Thickness(14, 7, 14, 7), Cursor = Cursors.Hand, FocusVisualStyle = null,
        FlowDirection = string.Equals(language, "arabic", StringComparison.OrdinalIgnoreCase) ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
        HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
        Margin = new Thickness(0, height * 0.03, width * 0.02, 0)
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
        _root = root;
        var skip = SkipButton(language, root.Width, root.Height);
        skip.Click += (_, _) => Skip();
        System.Windows.Automation.AutomationProperties.SetName(skip, SkipLabel(language));
        root.Children.Add(skip);
        _language = language;
        _sound = SkipButton(language, root.Width, root.Height);
        _sound.HorizontalAlignment = HorizontalAlignment.Left;
        _sound.VerticalAlignment = VerticalAlignment.Center;
        _sound.Margin = new Thickness(0);
        _sound.Padding = new Thickness(6, 4, 6, 4);
        _sound.Width = 40;
        _sound.MinHeight = 36;
        var volumeLabel = VolumeLabel(language);
        _volume = new Slider
        {
            Minimum = 0, Maximum = 100, Value = _level * 100,
            SmallChange = 1, LargeChange = 10, Width = Math.Max(40, Math.Min(116, width * 0.16)),
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 4, 0),
            ToolTip = volumeLabel, IsMoveToPointEnabled = true
        };
        System.Windows.Automation.AutomationProperties.SetName(_volume, volumeLabel);
        _audioControls = new StackPanel
        {
            Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(width * 0.02, root.Height * 0.03, 0, 0),
            Background = SystemParameters.HighContrast ? SystemColors.ControlBrush : new SolidColorBrush(Color.FromArgb(0xE8, 0x10, 0x1B, 0x30)),
            FlowDirection = FlowDirection.LeftToRight, Visibility = Visibility.Collapsed
        };
        _audioControls.Children.Add(_sound);
        _audioControls.Children.Add(_volume);
        // Keep the skip action reachable even on narrow work areas.
        _audioControls.SizeChanged += (_, _) => PositionAudioControls();
        skip.SizeChanged += (_, _) => PositionAudioControls();
        void PositionAudioControls()
        {
            var top = root.Height * 0.03;
            if (_audioControls.ActualWidth + skip.ActualWidth + width * 0.04 > width)
                top += skip.ActualHeight + 4;
            if (Math.Abs(_audioControls.Margin.Top - top) > 0.1)
                _audioControls.Margin = new Thickness(width * 0.02, top, 0, 0);
        }
        _volume.ValueChanged += (_, _) =>
        {
            _level = Math.Clamp(_volume.Value / 100, 0, 1);
            _muted = _level == 0;
            UpdateSound();
        };
        _sound.Click += (_, _) =>
        {
            if (_level == 0) { _volume.Value = 72; }
            else { _muted = !_muted; UpdateSound(); }
        };
        UpdateSound();
        root.Children.Add(_audioControls);
        Content = root;
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; Skip(); } };
        _deadline.Tick += (_, _) => Finish();
        _fallback.Tick += (_, _) =>
        {
            _fallback.Stop();
            if (_posterOnly) Finish();
            else { System.Diagnostics.Trace.TraceWarning("Installer intro: decoder startup timeout."); ShowPosterOnly(); }
        };
        ContentRendered += async (_, _) => { Activate(); await StartAsync(); };
        Closed += (_, _) =>
        {
            _closed = true; _deadline.Stop(); _fallback.Stop();
            try { _media?.Close(); } catch { }
            _videoLock?.Dispose(); _videoLock = null;
        };
    }

    private void Skip()
    {
        if (_closed) return;
        if (!_posterOnly) Outcome = Skipped;
        Finish();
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
        if (_audioControls.IsKeyboardFocusWithin)
            Keyboard.ClearFocus();
        _audioControls.Visibility = Visibility.Collapsed;
        Outcome = _poster.Source != null ? PosterFallback : Rejected;
        _fallback.Stop();
        try { _media?.Close(); } catch { }
        if (_media != null) _media.Visibility = Visibility.Collapsed;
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
            var video = Path.Combine(_folder, "intro.mp4");
            var poster = Path.Combine(_folder, "poster-clean.png");
            // Do not decode content from writable install locations or links.
            if (!SecureStorage.IsDirectoryAdminOnlyWritable(AppContext.BaseDirectory) ||
                !SecureStorage.IsDirectoryAdminOnlyWritable(_folder) ||
                !SecureStorage.IsProtectedFile(video) || !SecureStorage.IsProtectedFile(poster))
            { System.Diagnostics.Trace.TraceWarning("Installer intro: media path or permissions rejected."); Outcome = Rejected; Finish(); return; }

            using (var stream = new FileStream(poster, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (stream.Length <= 0 || stream.Length > 2 * 1024 * 1024) { Outcome = Rejected; Finish(); return; }
                var image = new BitmapImage();
                image.BeginInit(); image.CacheOption = BitmapCacheOption.OnLoad;
                image.StreamSource = stream; image.DecodePixelWidth = 1280; image.EndInit(); image.Freeze();
                _poster.Source = image;
            }

            // Hold a read-only handle denying replacement during verification
            // and playback. The media source is always our fixed local path.
            var file = new FileStream(video, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (file.Length <= 0 || file.Length > 16 * 1024 * 1024) { file.Dispose(); Outcome = Rejected; Finish(); return; }
            _videoLock = file;
            string actual = await Task.Run(() => Convert.ToHexString(SHA256.HashData(file)));
            if (_closed) return;
            if (!string.Equals(actual, VideoSha256, StringComparison.OrdinalIgnoreCase)) { System.Diagnostics.Trace.TraceWarning("Installer intro: master hash mismatch."); ShowPosterOnly(); return; }
            if (!SystemParameters.ClientAreaAnimation) { ShowPosterOnly(); return; }
            _fallback.Interval = TimeSpan.FromSeconds(5);
            _fallback.Start(); // Bound decoder startup, not normal playback.
            var media = new MediaElement { LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Close,
                Stretch = Stretch.Uniform, Volume = _level, IsMuted = _muted, Opacity = 0 };
            _media = media;
            media.MediaOpened += (_, _) => { if (!_closed && !_posterOnly) { _mediaOpened = true; _fallback.Stop(); media.Opacity = 1; _audioControls.Visibility = Visibility.Visible; } };
            media.MediaEnded += (_, _) =>
            {
                if (_closed || _posterOnly) return;
                // Opening a decoder is not proof of complete playback.
                if (_mediaOpened) Outcome = Played;
                Finish();
            };
            media.MediaFailed += (_, e) => { System.Diagnostics.Trace.TraceWarning("Installer intro: media failure " + e.ErrorException?.GetType().Name); ShowPosterOnly(); };
            if (_posterOnly) return;
            _root.Children.Insert(1, media); // under the Skip button
            media.Source = new Uri(video, UriKind.Absolute);
            media.Play();
        }
        catch (Exception ex) { System.Diagnostics.Trace.TraceWarning("Installer intro: " + ex.GetType().Name); ShowPosterOnly(); }
    }
}
