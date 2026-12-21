using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.IO;
using System.ComponentModel;
using System.Windows.Threading;
using OptimizerWpf.Services;

namespace OptimizerWpf.Views;

// Conceptual regions, not detected physical slots. Internet connectivity is
// not a physical NIC diagnostic. No timers, polling, effects or render loop.
[Flags]
internal enum BoardScanRegion { None = 0, Network = 1, Storage = 2, Memory = 4, Cpu = 8, Gpu = 16 }

public sealed class BoardScanVisual : FrameworkElement
{
    private BoardScanRegion _active;
    private readonly DrawingVisual _drawing = new();
    private BitmapSource? _photo;
    // Only weakly reuse a frozen decode across rapid hide/show; no static strong
    // bitmap ownership. Hidden/Low/high-contrast instances still release _photo.
    private static WeakReference<BitmapSource>? _recentPhoto;
    private static readonly object PhotoGate = new();
    private static int _decodeCount;
    internal static int DecodeCount => System.Threading.Volatile.Read(ref _decodeCount);
    private bool _photoAttempted;
    private bool _subscribed;
    private readonly object _refreshGate = new();
    private DispatcherOperation? _pendingRefresh;
    private Window? _host;

    public BoardScanVisual()
    {
        AddVisualChild(_drawing);
        Loaded += (_, _) =>
        {
            DetachHost();
            _host = Window.GetWindow(this);
            if (_host != null) _host.StateChanged += OnHostStateChanged;
            SynchronizeLifetime();
        };
        Unloaded += (_, _) =>
        {
            StopDrawing();
            DetachHost();
        };
        IsVisibleChanged += (_, _) => SynchronizeLifetime();
        SizeChanged += (_, _) => RefreshDrawing();
    }

    protected override int VisualChildrenCount => 1;
    protected override Visual GetVisualChild(int index) => index == 0 ? _drawing :
        throw new ArgumentOutOfRangeException(nameof(index));

    internal bool HasDecodedPhoto => _photo != null;
    internal bool HasActiveSubscriptions => _subscribed;
    internal bool HasPendingRefresh
    {
        get { lock (_refreshGate) return _pendingRefresh?.Status == DispatcherOperationStatus.Pending; }
    }
    internal bool HasDrawing => _drawing.Drawing is { Children.Count: > 0 };

    private bool CanDraw => IsLoaded && IsVisible &&
        _host?.WindowState != WindowState.Minimized && !Dispatcher.HasShutdownStarted;

    private void OnHostStateChanged(object? sender, EventArgs e) => SynchronizeLifetime();

    private void DetachHost()
    {
        if (_host != null) _host.StateChanged -= OnHostStateChanged;
        _host = null;
    }

    private void SynchronizeLifetime()
    {
        if (!CanDraw)
        {
            StopDrawing();
            return;
        }
        if (!_subscribed)
        {
            lock (_refreshGate) _subscribed = true;
            PerformanceProfileService.Changed += OnPolicyChanged;
            SystemParameters.StaticPropertyChanged += OnSystemParameterChanged;
        }
        RefreshDrawing();
    }

    private void OnPolicyChanged() => QueueRefresh();

    private void OnSystemParameterChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == nameof(SystemParameters.HighContrast))
            QueueRefresh();
    }

    private void QueueRefresh()
    {
        lock (_refreshGate)
        {
            if (!_subscribed || Dispatcher.HasShutdownStarted ||
                _pendingRefresh?.Status == DispatcherOperationStatus.Pending) return;
            _pendingRefresh = Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                lock (_refreshGate) _pendingRefresh = null;
                if (CanDraw) RefreshDrawing();
            }));
        }
    }

    private void StopDrawing()
    {
        lock (_refreshGate)
        {
            if (_subscribed)
            {
                _subscribed = false;
                PerformanceProfileService.Changed -= OnPolicyChanged;
                SystemParameters.StaticPropertyChanged -= OnSystemParameterChanged;
            }
            _pendingRefresh?.Abort();
            _pendingRefresh = null;
        }
        // RenderOpen replaces the retained WPF drawing as well as clearing our
        // own BitmapSource reference. A collapsed window must not keep the image
        // alive via its old render data.
        using (var context = _drawing.RenderOpen()) { }
        ReleasePhoto();
    }

    private void ReleasePhoto()
    {
        _photo = null;
        _photoAttempted = false;
    }
    // Only the trusted embedded assembly resource is decoded. Nothing is
    // fetched from disk paths supplied by the user or from the network.
    private BitmapSource? GetPhoto()
    {
        if (PerformanceProfileService.Current.Tier == PerformanceTier.Low)
        {
            ReleasePhoto();
            return null;
        }
        if (_photoAttempted) return _photo;
        _photoAttempted = true;
        lock (PhotoGate)
        {
            if (_recentPhoto != null && _recentPhoto.TryGetTarget(out var recent))
                return _photo = recent;
            try
            {
                using var stream = typeof(BoardScanVisual).Assembly.GetManifestResourceStream("GearWin.HealthCheck.Motherboard");
                if (stream == null) return null;
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.DecodePixelWidth = 960;
                bitmap.StreamSource = stream;
                bitmap.EndInit();
                if (bitmap.PixelWidth != 960 || bitmap.PixelHeight != 640) return null;
                bitmap.Freeze();
                _recentPhoto = new WeakReference<BitmapSource>(bitmap);
                System.Threading.Interlocked.Increment(ref _decodeCount);
                return _photo = bitmap;
            }
            catch (Exception ex) when (ex is IOException or NotSupportedException or ArgumentException or
                InvalidOperationException or FormatException or System.Runtime.InteropServices.COMException)
            {
                System.Diagnostics.Trace.TraceWarning("Board artwork fallback: " + ex.GetType().Name);
                return null;
            }
        }
    }
    internal static Rect PhotoRegionBounds(BoardScanRegion region) =>
        PhotoArt.GeometryFor(region).Bounds;

    // A detail crop is purely an illustration from the exact approved bitmap.
    // Multiple shared-sensor regions deliberately keep the full-board view only.
    internal static Rect PhotoFocusBounds(BoardScanRegion region)
    {
        var bounds = PhotoRegionBounds(region);
        if (bounds.IsEmpty) return Rect.Empty;
        bounds.Inflate(42, 42);
        bounds.Intersect(new Rect(0, 0, 1536, 1024));
        return bounds;
    }

    private void DrawPhotoRegions(DrawingContext dc)
    {
        if ((_active & BoardScanRegion.Network) != 0) dc.DrawDrawing(PhotoArt.NetworkAura);
        if ((_active & BoardScanRegion.Storage) != 0) dc.DrawDrawing(PhotoArt.StorageAura);
        if ((_active & BoardScanRegion.Memory) != 0) dc.DrawDrawing(PhotoArt.MemoryAura);
        if ((_active & BoardScanRegion.Cpu) != 0) dc.DrawDrawing(PhotoArt.CpuAura);
        if ((_active & BoardScanRegion.Gpu) != 0) dc.DrawDrawing(PhotoArt.GpuAura);
    }

    private void DrawPhotoDetail(DrawingContext dc, BitmapSource photo, Rect crop, Rect viewport)
    {
        double scale = Math.Min(viewport.Width / crop.Width, viewport.Height / crop.Height);
        if (!double.IsFinite(scale) || scale <= 0) return;
        var frame = new Rect(viewport.X + (viewport.Width - crop.Width * scale) / 2,
            viewport.Y + (viewport.Height - crop.Height * scale) / 2,
            crop.Width * scale, crop.Height * scale);
        dc.PushClip(new RectangleGeometry(frame));
        dc.PushTransform(new MatrixTransform(scale, 0, 0, scale,
            frame.X - crop.X * scale, frame.Y - crop.Y * scale));
        dc.DrawImage(photo, new Rect(0, 0, 1536, 1024));
        DrawPhotoRegions(dc);
        dc.Pop();
        dc.Pop();
        var accent = TryFindResource("AccentBrush") as Brush ?? SystemColors.HighlightBrush;
        dc.DrawRoundedRectangle(null, new Pen(accent, 1.5), frame, 4, 4);
    }
    internal static BoardScanRegion RegionForStage(string key) => key switch
    {
        "HealthCheck_StageNetwork" => BoardScanRegion.Network,
        "HealthCheck_StageSpace" => BoardScanRegion.Storage,
        _ => BoardScanRegion.None
    };
    // The existing shared snapshot reads all three groups; never pretend
    // that its internal individual native reads expose separate progress.
    internal const BoardScanRegion ThermalSnapshotRegions =
        BoardScanRegion.Cpu | BoardScanRegion.Gpu | BoardScanRegion.Memory;

    internal void SetActive(BoardScanRegion region)
    {
        if (_active == region) return;
        _active = region;
        RefreshDrawing();
    }

    private void RefreshDrawing()
    {
        if (!CanDraw) return;
        using var dc = _drawing.RenderOpen();
        if (SystemParameters.HighContrast)
        {
            ReleasePhoto();
            return;
        }
        if (ActualWidth <= 0 || ActualHeight <= 0) return;
        var photo = GetPhoto();
        if (photo != null)
        {
            const double width = 1536, height = 1024;
            // Stable overview and one bounded detail area; no timer, second image
            // decode, extra sensor read, animation loop or new renderer.
            bool roomForDetail = ActualWidth >= 340 && ActualHeight >= 360;
            double detailHeight = roomForDetail ? Math.Min(220, ActualHeight * 0.38) : 0;
            double overviewHeight = ActualHeight - detailHeight;
            var photoScale = Math.Min(ActualWidth / width, overviewHeight / height);
            if (!double.IsFinite(photoScale) || photoScale <= 0) return;
            dc.PushTransform(new MatrixTransform(photoScale, 0, 0, photoScale,
                (ActualWidth - width * photoScale) / 2, (overviewHeight - height * photoScale) / 2));
            dc.DrawImage(photo, new Rect(0, 0, width, height));
            DrawPhotoRegions(dc);
            dc.Pop();
            var crop = PhotoFocusBounds(_active);
            if (roomForDetail && !crop.IsEmpty)
                DrawPhotoDetail(dc, photo, crop, new Rect(8, overviewHeight + 4, ActualWidth - 16, detailHeight - 8));
            return;
        }
        var scale = Math.Min(ActualWidth / 520, ActualHeight / 310);
        if (!double.IsFinite(scale) || scale <= 0) return;
        dc.PushTransform(new MatrixTransform(scale, 0, 0, scale,
            (ActualWidth - 520 * scale) / 2, (ActualHeight - 310 * scale) / 2));
        dc.DrawDrawing(Art.Board);
        if ((_active & BoardScanRegion.Network) != 0) dc.DrawDrawing(Art.NetworkAura);
        if ((_active & BoardScanRegion.Storage) != 0) dc.DrawDrawing(Art.StorageAura);
        if ((_active & BoardScanRegion.Memory) != 0) dc.DrawDrawing(Art.MemoryAura);
        if ((_active & BoardScanRegion.Cpu) != 0) dc.DrawDrawing(Art.CpuAura);
        if ((_active & BoardScanRegion.Gpu) != 0) dc.DrawDrawing(Art.GpuAura);
        dc.Pop();
    }

    // Coordinates are measured against the approved 1536x1024 source artwork;
    // all masks use its exact aspect ratio and independent semantic regions.
    private static class PhotoArt
    {
        private static Geometry Make(string data)
        {
            var g = Geometry.Parse(data); g.Freeze(); return g;
        }
        private static readonly Geometry Network = Make("M 100,375 L 133,291 207,277 195,432 176,522 100,521 Z");
        private static readonly Geometry Cpu = Make("M 638,407 L 711,212 918,213 1006,238 978,323 947,451 899,480 730,462 639,449 Z");
        private static readonly Geometry Memory = Make("M 1086,445 L 1104,373 1141,247 1203,125 1236,123 1241,174 1185,308 1157,432 1144,507 1091,499 Z M 1166,445 L 1188,372 1220,266 1289,128 1310,129 1315,169 1261,307 1232,431 1217,509 1170,499 Z");
        private static readonly Geometry Gpu = Make("M 87,560 L 157,562 189,574 252,561 733,600 822,645 823,753 766,820 629,849 191,808 176,860 120,864 104,800 Z");
        private static readonly Geometry Storage = Make("M 817,537 L 1186,568 1174,645 1117,664 807,631 792,600 Z");
        internal static Geometry GeometryFor(BoardScanRegion region) => region switch
        {
            BoardScanRegion.Network => Network,
            BoardScanRegion.Cpu => Cpu,
            BoardScanRegion.Memory => Memory,
            BoardScanRegion.Gpu => Gpu,
            BoardScanRegion.Storage => Storage,
            _ => Geometry.Empty
        };
        internal static readonly DrawingGroup NetworkAura = Art.Aura(Network, 2.7);
        internal static readonly DrawingGroup CpuAura = Art.Aura(Cpu, 2.7);
        internal static readonly DrawingGroup MemoryAura = Art.Aura(Memory, 2.7);
        internal static readonly DrawingGroup GpuAura = Art.Aura(Gpu, 2.7);
        internal static readonly DrawingGroup StorageAura = Art.Aura(Storage, 2.7);
    }

    private static class Art
    {
        private static SolidColorBrush B(string value)
        {
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(value));
            b.Freeze(); return b;
        }
        private static Pen P(string value, double width)
        {
            var p = new Pen(B(value), width) { LineJoin = PenLineJoin.Round };
            p.Freeze(); return p;
        }
        private static Geometry G(string data)
        {
            var g = Geometry.Parse(data); g.Freeze(); return g;
        }
        private static readonly Geometry Network = G("M 71,58 L 130,47 130,139 71,151 Z");
        private static readonly Geometry Storage = G("M 309,170 L 432,147 432,174 309,197 Z");
        private static readonly Geometry Memory = G("M 336,47 L 392,37 392,136 336,146 Z");
        private static readonly Geometry Cpu = G("M 192,88 L 301,68 316,80 316,147 207,168 192,156 Z");
        private static readonly Geometry Gpu = G("M 96,190 L 295,154 310,169 310,228 111,263 96,249 Z");
        private static readonly Brush Metal = MakeMetal();
        private static readonly Brush Dark = B("#263440"), Edge = B("#111B23");
        private static readonly Pen Trim = P("#788D99",1.2), Trace = P("#85734B",0.8), Fine = P("#4C626F",1);
        internal static readonly DrawingGroup Board = MakeBoard();
        internal static readonly DrawingGroup NetworkAura = Aura(Network), StorageAura = Aura(Storage), MemoryAura = Aura(Memory),
            CpuAura = Aura(Cpu), GpuAura = Aura(Gpu);
        private static Brush MakeMetal()
        {
            var b = new LinearGradientBrush(Color.FromRgb(188,202,210), Color.FromRgb(49,65,77),65);
            b.Freeze(); return b;
        }
        private static void Draw(DrawingContext dc,string data,Brush? b,Pen? p=null)
            => dc.DrawGeometry(b,p,G(data));
        private static DrawingGroup MakeBoard()
        {
            var r = new DrawingGroup();
            using (var dc = r.Open())
            {
                Draw(dc,"M 43,80 L 441,9 487,37 487,244 88,300 43,272 Z",Edge,Trim);
                Draw(dc,"M 43,80 L 441,9 487,37 487,233 88,289 43,261 Z",B("#162C32"),Fine);
                for (int i=0;i<9;i++)
                {
                    var y=95+i*15;
                    dc.DrawLine(Trace,new Point(95,y+9),new Point(162,y-3));
                    dc.DrawLine(Trace,new Point(162,y-3),new Point(205,y-3));
                    dc.DrawLine(Trace,new Point(403,y-40),new Point(465,y-51));
                }
                dc.DrawGeometry(Metal,Trim,Network);
                for(int i=0;i<4;i++) dc.DrawRoundedRectangle(Edge,Fine,new Rect(78,62+i*20,33,13),2,2);
                Draw(dc,"M 148,65 L 300,38 313,54 160,82 Z",Metal,Trim);
                Draw(dc,"M 150,88 L 181,82 181,161 150,169 Z",Metal,Trim);
                Draw(dc,"M 192,88 L 301,68 316,80 316,147 207,168 192,156 Z",Edge,Trim);
                Draw(dc,"M 204,94 L 291,78 302,88 302,139 216,155 204,145 Z",Metal,Trim);
                for(int i=0;i<5;i++) dc.DrawEllipse(Metal,Fine,new Point(168+i*25,82-i*4),4,4);
                dc.DrawGeometry(Edge,Trim,Memory);
                for(int i=0;i<2;i++)
                {
                    var x=342+i*24;
                    Draw(dc,$"M {x},53 L {x+16},50 {x+16},132 {x},135 Z",Metal,Fine);
                    for(int j=0;j<4;j++) dc.DrawRectangle(Dark,null,new Rect(x+3,60+j*15,10,9));
                }
                Draw(dc,"M 96,190 L 295,154 310,169 310,228 111,263 96,249 Z",Edge,Trim);
                Draw(dc,"M 103,193 L 289,160 302,171 302,220 116,253 103,242 Z",Metal,Fine);
                foreach(var c in new[]{new Point(158,218),new Point(251,201)})
                {
                    dc.DrawEllipse(Edge,Trim,c,32,25);
                    for(int i=0;i<8;i++)
                    {
                        var angle=i*Math.PI/4;
                        dc.DrawLine(Fine,c,new Point(c.X+26*Math.Cos(angle),c.Y+20*Math.Sin(angle)));
                    }
                    dc.DrawEllipse(Metal,Fine,c,9,8);
                }
                dc.DrawGeometry(Metal,Trim,Storage);
                Draw(dc,"M 316,173 L 422,154 422,168 316,187 Z",Dark,Fine);
                Draw(dc,"M 335,208 L 434,190 455,205 455,229 355,248 335,234 Z",Metal,Trim);
                for(int i=0;i<6;i++) dc.DrawLine(Fine,new Point(344+i*16,209-i*3),new Point(357+i*16,234-i*3));
                Draw(dc,"M 449,55 L 468,52 468,123 449,127 Z",Edge,Trim);
                for(int i=0;i<6;i++) dc.DrawRectangle(Dark,Fine,new Rect(453,59+i*10,10,6));
                foreach(var p in new[]{new Point(56,88),new Point(450,27),new Point(475,225),new Point(96,275)})
                    dc.DrawEllipse(Edge,Trim,p,5,4);
            }
            r.Freeze(); return r;
        }
        internal static DrawingGroup Aura(Geometry g, double scale = 1)
        {
            var r=new DrawingGroup();
            using(var dc=r.Open())
            {
                dc.DrawGeometry(null,P("#1F008CFF",20 * scale),g);
                dc.DrawGeometry(null,P("#38009CFF",12 * scale),g);
                dc.DrawGeometry(B("#2000AFFF"),P("#8500AFFF",6 * scale),g);
                dc.DrawGeometry(null,P("#FF62D8FF",2 * scale),g);
            }
            r.Freeze(); return r;
        }
    }
}
