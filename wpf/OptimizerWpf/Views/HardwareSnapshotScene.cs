using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Input;
using OptimizerWpf.Services;

namespace OptimizerWpf.Views;

// The 3D scene is an optional schematic of observed inventory categories, not
// a physical motherboard map or a thermal/health score. The accessible text
// remains present even when WPF cannot use hardware acceleration.
internal sealed class HardwareSnapshotScene : StackPanel
{
    private readonly DeviceSummary _snapshot;
    private IReadOnlyList<GpuLiveReading>? _gpuReadings;
    private System.Windows.Threading.DispatcherOperation? _queuedRefresh;
    private bool _subscribed;
    private int _selected = -1;
    private readonly Dictionary<Model3D, int> _hitRegions = new();
    private readonly List<RadioButton> _selectors = new();
    private IReadOnlyList<HardwareSceneItem> _items = Array.Empty<HardwareSceneItem>();
    internal int SelectedComponent => _selected;
    internal bool IsSnapshot(DeviceSummary snapshot) => ReferenceEquals(_snapshot, snapshot);
    internal void UpdateReadings(IReadOnlyList<GpuLiveReading>? readings)
    {
        _gpuReadings = readings;
        QueueRefresh();
    }

    internal HardwareSnapshotScene(DeviceSummary snapshot, IReadOnlyList<GpuLiveReading>? gpuReadings = null)
    {
        _snapshot = snapshot;
        _gpuReadings = gpuReadings;
        IsVisibleChanged += (_, _) => SynchronizeVisibility();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        SizeChanged += (_, _) => ResizeViewport();
    }

    private void OnLoaded(object sender, RoutedEventArgs e) => SynchronizeVisibility();

    internal bool HasActiveSubscriptions => _subscribed;
    internal bool HasPendingRefresh => _queuedRefresh?.Status == System.Windows.Threading.DispatcherOperationStatus.Pending;

    private void SynchronizeVisibility()
    {
        if (!IsLoaded || !IsVisible || Dispatcher.HasShutdownStarted)
        {
            DetachSubscriptions();
            ClearScene();
            return;
        }
        if (!_subscribed)
        {
            ThemeManager.Changed += QueueRefresh;
            LanguageService.Changed += QueueRefresh;
            RenderCapability.TierChanged += OnTierChanged;
            SystemParameters.StaticPropertyChanged += OnSystemParameterChanged;
            _subscribed = true;
        }
        Refresh();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        DetachSubscriptions();
        ClearScene();
    }

    private void DetachSubscriptions()
    {
        if (_subscribed)
        {
            ThemeManager.Changed -= QueueRefresh;
            LanguageService.Changed -= QueueRefresh;
            RenderCapability.TierChanged -= OnTierChanged;
            SystemParameters.StaticPropertyChanged -= OnSystemParameterChanged;
            _subscribed = false;
        }
    }

    private void ClearScene()
    {
        _queuedRefresh?.Abort();
        _queuedRefresh = null;
        Children.Clear();
        _hitRegions.Clear();
        _selectors.Clear();
        _items = Array.Empty<HardwareSceneItem>();
    }

    private void QueueRefresh()
    {
        if (!Dispatcher.CheckAccess())
        {
            if (!Dispatcher.HasShutdownStarted) Dispatcher.BeginInvoke(new Action(QueueRefresh));
            return;
        }
        if (!IsLoaded || !IsVisible || Dispatcher.HasShutdownStarted ||
            _queuedRefresh?.Status == System.Windows.Threading.DispatcherOperationStatus.Pending) return;
        _queuedRefresh = Dispatcher.BeginInvoke(new Action(() =>
        {
            _queuedRefresh = null;
            Refresh();
        }), System.Windows.Threading.DispatcherPriority.Background);
    }

    private void OnTierChanged(object? sender, EventArgs e) => QueueRefresh();

    private void OnSystemParameterChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == nameof(SystemParameters.HighContrast)) QueueRefresh();
    }

    internal static double CalculateViewportHeight(double width) =>
        !double.IsFinite(width) || width <= 0 ? 190 : Math.Clamp(width * 0.32, 90, 190);

    private void ResizeViewport()
    {
        if (Children.Count > 0 && Children[0] is Viewport3D viewport)
            viewport.Height = CalculateViewportHeight(ActualWidth);
    }

    private void Refresh()
    {
        if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(new Action(Refresh)); return; }
        Children.Clear();
        _hitRegions.Clear();
        _selectors.Clear();
        if (!IsLoaded || !IsVisible) return;
        var items = _items = HardwareSceneModel.Project(_snapshot, LanguageService.T("Sys_NotAvailable"), _gpuReadings);
        if (_selected >= items.Count || (_selected >= 0 && !items[_selected].Observed)) _selected = -1;
        // No animation, sampling, or software 3D on a low-tier desktop/VM.
        if (CanRender3D(RenderCapability.Tier >> 16, SystemParameters.HighContrast))
        {
            try { Children.Add(BuildViewport(items)); }
            catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or NotSupportedException)
            {
                System.Diagnostics.Trace.TraceWarning("Hardware scene fallback: " + ex.GetType().Name);
            }
        }
        var scope = new TextBlock
        {
            Text = LanguageService.T("Visual_HardwareScope"), TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 4, 0, 8)
        };
        scope.SetResourceReference(TextBlock.ForegroundProperty, "CardTitleTextBrush");
        Children.Add(scope);
        for (int i = 0; i < items.Count; i++)
        {
            var item = items[i];
            int index = i;
            var line = new TextBlock
            {
                Text = LanguageService.T(item.TitleKey) + ": " + item.Detail,
                TextWrapping = TextWrapping.Wrap
            };
            var selector = new RadioButton
            {
                Content = line, Margin = new Thickness(0, 3, 0, 3),
                IsEnabled = item.Observed, IsChecked = i == _selected,
                HorizontalContentAlignment = HorizontalAlignment.Stretch
            };
            selector.SetResourceReference(Control.ForegroundProperty, "TextBrush");
            System.Windows.Automation.AutomationProperties.SetName(selector, line.Text);
            selector.Checked += (_, _) => SelectComponent(index);
            _selectors.Add(selector);
            Children.Add(selector);
        }
    }

    internal bool SelectComponent(int index)
    {
        if (!IsLoaded || !IsVisible || index < 0 || index >= _items.Count || !_items[index].Observed)
            return false;
        if (_selected == index) return true;
        _selected = index;
        for (int i = 0; i < _selectors.Count; i++)
            _selectors[i].IsChecked = i == index;
        if (Children.Count > 0 && Children[0] is Viewport3D viewport)
        {
            try
            {
                var replacement = BuildViewport(_items);
                Children.RemoveAt(0);
                Children.Insert(0, replacement);
            }
            catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or NotSupportedException)
            {
                Children.Remove(viewport);
                _hitRegions.Clear();
                System.Diagnostics.Trace.TraceWarning("Hardware selection fallback: " + ex.GetType().Name);
            }
        }
        return true;
    }

    private void OnViewportClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is not Viewport3D viewport) return;
        int selected = -1;
        double nearest = double.PositiveInfinity;
        VisualTreeHelper.HitTest(viewport, null, hit =>
        {
            if (hit is RayMeshGeometry3DHitTestResult ray && ray.ModelHit != null &&
                _hitRegions.TryGetValue(ray.ModelHit, out int index) && ray.DistanceToRayOrigin < nearest)
            {
                nearest = ray.DistanceToRayOrigin;
                selected = index;
            }
            return HitTestResultBehavior.Continue;
        }, new PointHitTestParameters(e.GetPosition(viewport)));
        if (SelectComponent(selected))
        {
            if (selected < _selectors.Count) _selectors[selected].Focus();
            e.Handled = true;
        }
    }

    internal static bool CanRender3D(int renderTier, bool highContrast) => renderTier >= 2 && !highContrast;

    private Viewport3D BuildViewport(IReadOnlyList<HardwareSceneItem> items)
    {
        var accent = (TryFindResource("AccentBrush") as SolidColorBrush)?.Color ?? Colors.SteelBlue;
        var neutral = (TryFindResource("CardBorderBrush") as SolidColorBrush)?.Color ?? Colors.Gray;
        _hitRegions.Clear();
        var group = new Model3DGroup();
        group.Children.Add(new AmbientLight(Color.FromRgb(125, 125, 125)));
        group.Children.Add(new DirectionalLight(Colors.White, new Vector3D(-1, -2, -3)));
        group.Children.Add(Box(-3.9, -0.18, -1.3, 7.8, 0.18, 2.6, neutral));
        // Left to right, the same four categories as the text legend. All
        // geometry dimensions are schematic, independent of capacity or load.
        for (int i = 0; i < items.Count; i++)
        {
            if (!items[i].Observed) continue;
            var x = -3.55 + i * 1.85;
            var componentAccent = _selected < 0 || _selected == i ? accent : neutral;
            int start = group.Children.Count;
            // Different schematic silhouettes identify the four categories;
            // geometry never represents measured size, count or performance.
            switch (i)
            {
                case 0: // CPU package and heat spreader
                    group.Children.Add(Box(x, 0, -0.75, 1.5, 0.18, 1.5, neutral));
                    group.Children.Add(Box(x + 0.16, 0.18, -0.59, 1.18, 0.30, 1.18, componentAccent));
                    group.Children.Add(Box(x + 0.31, 0.48, -0.44, 0.88, 0.08, 0.88, neutral));
                    break;
                case 1: // RAM symbol, one stylized module (not actual DIMM count)
                    group.Children.Add(Box(x, 0, -0.22, 1.5, 0.12, 0.44, neutral));
                    group.Children.Add(Box(x + 0.05, 0.12, -0.10, 1.4, 0.88, 0.2, componentAccent));
                    for (int chip = 0; chip < 3; chip++)
                        group.Children.Add(Box(x + 0.18 + chip * 0.41, 0.38, 0.10, 0.30, 0.38, 0.07, neutral));
                    break;
                case 2: // GPU symbol: PCB and two raised cooling blocks
                    group.Children.Add(Box(x, 0, -0.65, 1.5, 0.16, 1.3, neutral));
                    group.Children.Add(Box(x + 0.05, 0.16, -0.57, 1.40, 0.32, 1.14, componentAccent));
                    group.Children.Add(Box(x + 0.16, 0.48, -0.38, 0.53, 0.12, 0.76, neutral));
                    group.Children.Add(Box(x + 0.81, 0.48, -0.38, 0.53, 0.12, 0.76, neutral));
                    break;
                case 3: // Storage symbol
                    group.Children.Add(Box(x + 0.12, 0, -0.78, 1.26, 0.38, 1.56, componentAccent));
                    group.Children.Add(Box(x + 0.22, 0.38, -0.68, 1.06, 0.09, 1.36, neutral));
                    break;
            }
            for (int j = start; j < group.Children.Count; j++) _hitRegions[group.Children[j]] = i;
        }
        group.Freeze();
        var viewport = new Viewport3D
        {
            Height = CalculateViewportHeight(ActualWidth),
            ClipToBounds = true,
            IsHitTestVisible = true,
            Focusable = false,
            Camera = new OrthographicCamera(new Point3D(0, 6, 9), new Vector3D(0, -6, -9), new Vector3D(0, 1, 0), 9.5)
        };
        viewport.Children.Add(new ModelVisual3D { Content = group });
        viewport.MouseLeftButtonUp += OnViewportClick;
        return viewport;
    }

    private static GeometryModel3D Box(double x, double y, double z, double w, double h, double d, Color color)
    {
        var mesh = new MeshGeometry3D
        {
            Positions = new Point3DCollection
            {
                new(x,y,z), new(x+w,y,z), new(x+w,y+h,z), new(x,y+h,z),
                new(x,y,z+d), new(x+w,y,z+d), new(x+w,y+h,z+d), new(x,y+h,z+d)
            },
            TriangleIndices = new Int32Collection
            {
                0,2,1, 0,3,2, 4,5,6, 4,6,7,
                0,1,5, 0,5,4, 3,7,6, 3,6,2,
                0,4,7, 0,7,3, 1,2,6, 1,6,5
            }
        };
        var material = new DiffuseMaterial(new SolidColorBrush(color));
        return new GeometryModel3D(mesh, material) { BackMaterial = material };
    }
}
