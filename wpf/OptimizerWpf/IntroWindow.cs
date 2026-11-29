using System;
using System.Threading.Tasks;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
namespace OptimizerWpf;

/// Optional post-install introduction ("--installer-intro <language>"), the WPF port of the Opsis InstallerIntro.cs.
/// Skippable (button / Esc), closes by itself after 22 s at the latest, and any error (e.g. no WebView2) simply closes it.
/// Loads no user data or settings and has no network access.
public sealed class IntroWindow : Window
{
    const string Host = "opsis-intro.local";
    readonly DispatcherTimer _deadline = new() { Interval = TimeSpan.FromSeconds(22) };
    readonly WebView2 _view = new() { Visibility = Visibility.Hidden };
    readonly string _folder = Path.Combine(AppContext.BaseDirectory, "Assets", "intro");
    bool _closed;
    readonly string _language;
    string? _userData; // admin-only folder: this process is elevated, so the browser profile must not be user-writable
    static readonly string[] Languages = { "greek", "english", "german", "french", "spanish", "korean", "chinese", "italian", "russian", "japanese", "portuguese", "turkish", "arabic", "hindi" };

    public IntroWindow(string? language)
    {
        _language = Array.Find(Languages, l => string.Equals(l, language, StringComparison.OrdinalIgnoreCase)) ?? "english";
        Title = "GearWin · GS App Labs";
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        Background = new SolidColorBrush(Color.FromRgb(5, 8, 19));
        var area = SystemParameters.WorkArea;
        double width = Math.Max(320, Math.Min(1280, Math.Min(area.Width - 48, (area.Height - 80) * 16 / 9)));
        var root = new Grid { Width = width, Height = width * 9 / 16 };
        try
        {
            var poster = new BitmapImage();
            poster.BeginInit(); poster.CacheOption = BitmapCacheOption.OnLoad; poster.UriSource = new Uri(Path.Combine(_folder, "poster-clean.png")); poster.EndInit();
            root.Children.Add(new Image { Source = poster, Stretch = Stretch.Uniform });
        }
        catch { }
        root.Children.Add(_view);
        Content = root;
        _deadline.Tick += (_, _) => Finish();
        ContentRendered += async (_, _) => await StartAsync();
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; Finish(); } };
        Closed += (_, _) => { _closed = true; _deadline.Stop(); _view.Dispose(); try { if (_userData != null) Directory.Delete(_userData, true); } catch { } };
    }

    void Finish()
    {
        if (_closed) return;
        _closed = true;
        // εκτός του χειριστή συμβάντος του WebView2 (το Dispose μέσα του δεν επιτρέπεται)
        Dispatcher.BeginInvoke(Close);
    }

    async Task StartAsync()
    {
        _deadline.Start();
        try
        {
            if (!File.Exists(Path.Combine(_folder, "intro.webm"))) { Finish(); return; }
            var data = _userData = Services.SecureStorage.NewPrivateTempDir("IntroWebView2");
            var env = await CoreWebView2Environment.CreateAsync(null, data);
            if (_closed) return;
            await _view.EnsureCoreWebView2Async(env);
            if (_closed) return;
            var core = _view.CoreWebView2;
            var url = $"https://{Host}/index.html?lang={_language}";
            core.SetVirtualHostNameToFolderMapping(Host, _folder, CoreWebView2HostResourceAccessKind.DenyCors);
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.IsZoomControlEnabled = false;
            core.Settings.AreHostObjectsAllowed = false;
            core.NavigationStarting += (_, e) => e.Cancel = !string.Equals(e.Uri, url, StringComparison.Ordinal);
            core.FrameNavigationStarting += (_, e) => e.Cancel = true;
            core.NewWindowRequested += (_, e) => e.Handled = true;
            core.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
            core.DownloadStarting += (_, e) => { e.Cancel = true; e.Handled = true; };
            core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
            core.WebResourceRequested += (_, e) =>
            {
                if (!Uri.TryCreate(e.Request.Uri, UriKind.Absolute, out var u) || u.Scheme != "https" || u.Host != Host)
                    e.Response = core.Environment.CreateWebResourceResponse(null, 403, "Forbidden", "");
            };
            core.WebMessageReceived += (_, e) =>
            {
                if (e.Source != url) return;
                try { if (e.TryGetWebMessageAsString() is "ended" or "skip" or "error") Finish(); } catch { }
            };
            core.ProcessFailed += (_, _) => Finish();
            core.NavigationCompleted += (_, e) => { if (!e.IsSuccess) Finish(); };
            _view.Source = new Uri(url);
            _view.Visibility = Visibility.Visible;
            _view.Focus();
        }
        catch { Finish(); } // η απουσία του WebView2 δεν πρέπει ποτέ να εμποδίζει την εγκατάσταση
    }
}
