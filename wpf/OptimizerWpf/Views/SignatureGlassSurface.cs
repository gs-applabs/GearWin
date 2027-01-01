using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using OptimizerWpf.Services;
#if OPSIS_COMPOSITION_CANDIDATE
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using Opsis.UI.Composition;
#endif

namespace OptimizerWpf.Views;

/// <summary>A reserved, decorative material surface. No HWND is shared with WPF
/// controls, no desktop image is captured, and no new rendering timer is used.</summary>
public sealed class SignatureGlassSurface : Grid
{
    private readonly Border _fallback = new() { IsHitTestVisible = false };
    private Window? _owner;
    private DispatcherOperation? _pending;
    private (Color Card, Color Accent, bool HighContrast)? _fallbackPalette;
#if OPSIS_COMPOSITION_CANDIDATE
    private SignatureGlassPaneHost? _native;
    private bool _rejected;
#endif

    public SignatureGlassSurface()
    {
        ClipToBounds = true;
        IsHitTestVisible = false;
        Focusable = false;
        Children.Add(_fallback);
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        IsVisibleChanged += (_, _) => RequestRefresh();
        SizeChanged += (_, _) => RequestRefresh();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        Detach();
        _owner = Window.GetWindow(this);
        if (_owner != null)
        {
            _owner.Activated += OwnerActivated;
            _owner.Deactivated += OwnerChanged;
            _owner.StateChanged += OwnerChanged;
        }
        ThemeManager.Changed += RequestRefresh;
        PerformanceProfileService.Changed += RequestRefresh;
        SystemParameters.StaticPropertyChanged += SystemChanged;
        RequestRefresh();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e) => Detach();

    private void Detach()
    {
        ThemeManager.Changed -= RequestRefresh;
        PerformanceProfileService.Changed -= RequestRefresh;
        SystemParameters.StaticPropertyChanged -= SystemChanged;
        if (_owner != null)
        {
            _owner.Activated -= OwnerActivated;
            _owner.Deactivated -= OwnerChanged;
            _owner.StateChanged -= OwnerChanged;
        }
        _owner = null;
        _pending?.Abort();
        _pending = null;
        ReleaseNative();
#if OPSIS_COMPOSITION_CANDIDATE
        _rejected = false;
#endif
    }

    private void OwnerActivated(object? sender, EventArgs e)
    {
#if OPSIS_COMPOSITION_CANDIDATE
        _rejected = false;
#endif
        RequestRefresh();
    }

    private void OwnerChanged(object? sender, EventArgs e) => RequestRefresh();
    private void SystemChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == nameof(SystemParameters.HighContrast))
            RequestRefresh();
    }

    internal static bool NativeAllowed(bool enabled, bool windows11, bool x64, bool layered,
        bool highContrast, bool active, bool lowTier) =>
        enabled && windows11 && x64 && !layered && !highContrast && active && !lowTier;

    internal void RequestRefresh()
    {
        if (Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished) return;
        if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(new Action(RequestRefresh)); return; }
        if (!IsLoaded || _pending?.Status == DispatcherOperationStatus.Pending) return;
        _pending = Dispatcher.BeginInvoke(new Action(() =>
        {
            _pending = null;
            if (IsLoaded) Refresh();
        }), DispatcherPriority.Loaded);
    }

    private void Refresh()
    {
        var enabled = AppSettingsService.Current.SignatureGlassEnabled;
        var visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
        if (Visibility != visibility) Visibility = visibility;
        if (!enabled)
        {
            ReleaseNative();
#if OPSIS_COMPOSITION_CANDIDATE
            _rejected = false;
#endif
            return;
        }

        // Ordinary WPF material remains available independently of native composition.
        // High contrast always uses the existing opaque card resource.
        var theme = ThemeManager.CurrentTheme;
        var fallbackPalette = (theme.CardBg, theme.Accent, SystemParameters.HighContrast);
        if (_fallbackPalette != fallbackPalette)
        {
            if (SystemParameters.HighContrast)
                _fallback.SetResourceReference(Border.BackgroundProperty, "CardBgBrush");
            else
            {
            var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
            brush.GradientStops.Add(new GradientStop(Mix(theme.CardBg, theme.Accent, .24), 0));
            brush.GradientStops.Add(new GradientStop(theme.CardBg, .48));
            brush.GradientStops.Add(new GradientStop(Mix(theme.CardBg, theme.Accent, .12), 1));
            brush.Freeze();
                _fallback.Background = brush;
            }
            _fallbackPalette = fallbackPalette;
        }

#if OPSIS_COMPOSITION_CANDIDATE
        bool active = IsVisible && _owner is { IsVisible: true, IsActive: true, WindowState: not WindowState.Minimized };
        bool layered = _owner == null || _owner.AllowsTransparency ||
            WindowOpacityService.ClampPercent(AppSettingsService.Current.WindowOpacityPercent) != 100 ||
            SignatureGlassPaneHost.IsLayered(_owner);
        if (!NativeAllowed(enabled, OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000),
            RuntimeInformation.ProcessArchitecture == Architecture.X64, layered, SystemParameters.HighContrast,
            active, PerformanceProfileService.Current.Tier == PerformanceTier.Low))
        {
            ReleaseNative();
            return;
        }
        if (_rejected) return;
        try
        {
            if (_native == null)
            {
                if (!SignatureGlassPackage.Verify()) { _rejected = true; return; }
                _native = SignatureGlassPaneHost.Create();
                _native.Loaded += NativeLoaded;
                _native.SizeChanged += NativeSizeChanged;
                _native.PositionChanged += RequestRefresh;
                Children.Add(_native);
            }
            var result = _native.TryRender(theme.Accent, theme.CardBg);
            if (result == NativeRenderResult.Failed)
            {
                _rejected = true;
                ReleaseNative();
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or Win32Exception or
            IOException or UnauthorizedAccessException or DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            System.Diagnostics.Trace.TraceWarning("Signature Glass: " + ex.GetType().Name);
            _rejected = true;
            ReleaseNative();
        }
#endif
    }

    private static Color Mix(Color a, Color b, double amount) => Color.FromRgb(
        (byte)Math.Round(a.R + (b.R - a.R) * amount),
        (byte)Math.Round(a.G + (b.G - a.G) * amount),
        (byte)Math.Round(a.B + (b.B - a.B) * amount));

#if OPSIS_COMPOSITION_CANDIDATE
    private void NativeLoaded(object sender, RoutedEventArgs e) => RequestRefresh();
    private void NativeSizeChanged(object sender, SizeChangedEventArgs e) => RequestRefresh();
#endif

    private void ReleaseNative()
    {
#if OPSIS_COMPOSITION_CANDIDATE
        if (_native == null) return;
        var native = _native;
        _native = null;
        native.Loaded -= NativeLoaded;
        native.SizeChanged -= NativeSizeChanged;
        native.PositionChanged -= RequestRefresh;
        // Dispose the pane/device before WPF removes its dedicated child HWND.
        try { native.Dispose(); }
        finally { Children.Remove(native); }
#endif
    }
}

#if OPSIS_COMPOSITION_CANDIDATE
internal static class SignatureGlassPackage
{
    private static readonly (string Name, string Sha256)[] Members =
    {
        ("Opsis.UI.dll", "C90451480F85ADCF54A49F7A827D437877AEAA877C407421F1A36BC8371CA2BD"),
        ("Opsis.UI.Composition.dll", "528E366C00FF84BF0FCCF9F0DDAD85170B17233421CE0ECFC01502497CBD8889"),
        ("Opsis.UI.Composition.Native.dll", "E3C4274BBDC48F5E1DBBBB5B1DAA16FD9A9269323DAFDB80BE95CC1173E90490")
    };

    internal static bool MatchesLoadedAssembly(System.Reflection.Assembly assembly, string name)
    {
        if (string.IsNullOrEmpty(assembly.Location)) return false;
        return string.Equals(Path.GetFullPath(assembly.Location),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, name)), StringComparison.OrdinalIgnoreCase) && Verify();
    }

    // Verify actual deployed bytes before crossing the non-inlined native-host factory.
    internal static bool Verify()
    {
        foreach (var member in Members)
        {
            var path = Path.Combine(AppContext.BaseDirectory, member.Name);
            if (!File.Exists(path) || new FileInfo(path).Length > 16 * 1024 * 1024) return false;
            using var stream = File.OpenRead(path);
            if (!string.Equals(Convert.ToHexString(SHA256.HashData(stream)), member.Sha256, StringComparison.OrdinalIgnoreCase) ||
                System.Diagnostics.FileVersionInfo.GetVersionInfo(path).FileVersion != "0.7.0.0") return false;
        }
        return true;
    }
}

internal enum NativeRenderResult { Pending, Ready, Failed }

internal sealed class SignatureGlassPaneHost : HwndHost
{
    private IntPtr _child;
    private CompositionGlassRenderer? _renderer;
    private CompositionGlassPane? _pane;
    private (Color Accent, Color Surface)? _backdropPalette;
    private bool _reservedTargetUnavailable;
    internal event Action? PositionChanged;

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static SignatureGlassPaneHost Create() => new();

    private SignatureGlassPaneHost()
    {
        Focusable = false;
        IsHitTestVisible = false;
    }

    internal static bool IsLayered(Window owner)
    {
        var handle = new WindowInteropHelper(owner).Handle;
        return handle == IntPtr.Zero || (GetWindowLong(handle, -20) & 0x00080000) != 0;
    }

    protected override HandleRef BuildWindowCore(HandleRef hwndParent)
    {
        // Reserved child HWND, not the WPF top-level HWND: no text/controls share
        // its airspace. NOREDIRECTIONBITMAP is the producer's target contract.
        _child = CreateWindowEx(0x00200000 | 0x00000020, "STATIC", "",
            0x40000000 | 0x10000000 | 0x04000000, 0, 0, 1, 1,
            hwndParent.Handle, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        if (_child == IntPtr.Zero)
        {
            _reservedTargetUnavailable = true;
            // Return a valid ordinary child to WPF and let the owner retire it.
            _child = CreateWindowEx(0, "STATIC", "", 0x40000000 | 0x04000000,
                0, 0, 1, 1, hwndParent.Handle, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        }
        if (_child == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
        return new HandleRef(this, _child);
    }

    protected override void OnWindowPositionChanged(Rect rcBoundingBox)
    {
        base.OnWindowPositionChanged(rcBoundingBox);
        PositionChanged?.Invoke();
    }

    protected override void DestroyWindowCore(HandleRef hwnd)
    {
        try { Release(); }
        finally
        {
            if (hwnd.Handle != IntPtr.Zero) DestroyWindow(hwnd.Handle);
            _child = IntPtr.Zero;
        }
    }

    internal NativeRenderResult TryRender(Color accent, Color surface)
    {
        if (_reservedTargetUnavailable) return NativeRenderResult.Failed;
        if (_child == IntPtr.Zero) return NativeRenderResult.Pending;
        if (!GetClientRect(_child, out var rect)) return NativeRenderResult.Failed;
        if (rect.Right <= 1 || rect.Bottom <= 1) return NativeRenderResult.Pending;
        if (rect.Right > 4096 || rect.Bottom > 4096 || (long)rect.Right * rect.Bottom > 8388608)
            return NativeRenderResult.Failed;
        if (_renderer == null)
        {
            if (!SignatureGlassPackage.MatchesLoadedAssembly(typeof(CompositionGlassRenderer).Assembly, "Opsis.UI.Composition.dll") ||
                !SignatureGlassPackage.MatchesLoadedAssembly(System.Reflection.Assembly.Load("Opsis.UI"), "Opsis.UI.dll"))
                return NativeRenderResult.Failed;
            _renderer = new CompositionGlassRenderer(allowSoftware: false);
            if (!_renderer.IsReady || !_renderer.IsHardwareAccelerated) return NativeRenderResult.Failed;
            _pane = _renderer.Attach(_child);
            if (_pane == null) return NativeRenderResult.Failed;
        }
        if (_pane == null || !_pane.IsAttached) return NativeRenderResult.Failed;
        var tint = System.Drawing.Color.FromArgb(
            (int)(surface.R * .7 + accent.R * .3),
            (int)(surface.G * .7 + accent.G * .3),
            (int)(surface.B * .7 + accent.B * .3));
        // Supply only a small host-generated palette image, never desktop pixels.
        // Upload when the theme changes, not on resize or animation frames.
        if (_backdropPalette != (accent, surface))
        {
            using var backdrop = new System.Drawing.Bitmap(256, 64, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using (var graphics = System.Drawing.Graphics.FromImage(backdrop))
            using (var gradient = new System.Drawing.Drawing2D.LinearGradientBrush(
                new System.Drawing.Rectangle(0, 0, 256, 64),
                System.Drawing.Color.FromArgb(surface.R, surface.G, surface.B), tint, 25f))
            using (var glow = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(150, accent.R, accent.G, accent.B)))
            {
                graphics.FillRectangle(gradient, 0, 0, 256, 64);
                graphics.FillEllipse(glow, 28, -24, 112, 88);
                graphics.FillEllipse(glow, 176, 12, 72, 72);
            }
            if (!_pane.SetBackdrop(backdrop)) return NativeRenderResult.Failed;
            _backdropPalette = (accent, surface);
        }
        var style = new CompositionGlassStyle(tint, .96f, 4, .75f, .8f)
        {
            Blur = 12, Refraction = .20f, Dispersion = .15f, Microtexture = .2f, Depth = .35f
        };
        return _pane.Render(new System.Drawing.Size(rect.Right, rect.Bottom), style)
            ? NativeRenderResult.Ready : NativeRenderResult.Failed;
    }

    private void Release()
    {
        try { _pane?.Dispose(); }
        finally
        {
            _pane = null;
            _backdropPalette = null;
            _renderer?.Dispose();
            _renderer = null;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateWindowEx(int exStyle, string className, string title, int style,
        int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr parameter);
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyWindow(IntPtr hwnd);
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetClientRect(IntPtr hwnd, out NativeRect rect);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern int GetWindowLong(IntPtr hwnd, int index);
}
#endif
