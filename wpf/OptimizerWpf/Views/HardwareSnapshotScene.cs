using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using OptimizerWpf.Services;

namespace OptimizerWpf.Views;

// The 3D scene is an optional schematic of observed inventory categories, not
// a physical motherboard map or a thermal/health score. The accessible text
// remains present even when WPF cannot use hardware acceleration.
internal sealed class HardwareSnapshotScene : StackPanel
{
    private readonly DeviceSummary _snapshot;
    private readonly IReadOnlyList<GpuLiveReading>? _gpuReadings;

    internal HardwareSnapshotScene(DeviceSummary snapshot, IReadOnlyList<GpuLiveReading>? gpuReadings = null)
    {
        _snapshot = snapshot;
        _gpuReadings = gpuReadings;
        IsVisibleChanged += (_, _) => Refresh();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        ThemeManager.Changed += Refresh;
        LanguageService.Changed += Refresh;
        Refresh();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        ThemeManager.Changed -= Refresh;
        LanguageService.Changed -= Refresh;
        Children.Clear();
    }

    private void Refresh()
    {
        if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(new Action(Refresh)); return; }
        Children.Clear();
        if (!IsLoaded || !IsVisible) return;
        var items = HardwareSceneModel.Project(_snapshot, LanguageService.T("Sys_NotAvailable"), _gpuReadings);
        // No animation, sampling, or software 3D on a low-tier desktop/VM.
        if (CanRender3D(RenderCapability.Tier >> 16, SystemParameters.HighContrast))
        {
            try { Children.Add(BuildViewport(items)); }
            catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or NotSupportedException)
            {
                System.Diagnostics.Trace.TraceWarning("Hardware scene fallback: " + ex.GetType().Name);
            }
        }
        foreach (var item in items)
        {
            var line = new TextBlock
            {
                Text = LanguageService.T(item.TitleKey) + ": " + item.Detail,
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 3)
            };
            line.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            Children.Add(line);
        }
    }

    internal static bool CanRender3D(int renderTier, bool highContrast) => renderTier >= 2 && !highContrast;

    private Viewport3D BuildViewport(IReadOnlyList<HardwareSceneItem> items)
    {
        var accent = (TryFindResource("AccentBrush") as SolidColorBrush)?.Color ?? Colors.SteelBlue;
        var neutral = (TryFindResource("CardBorderBrush") as SolidColorBrush)?.Color ?? Colors.Gray;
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
            group.Children.Add(Box(x, 0, -0.75, 1.5, 0.55, 1.5, accent));
            group.Children.Add(Box(x + 0.16, 0.55, -0.58, 1.18, 0.18, 1.16, neutral));
        }
        group.Freeze();
        var viewport = new Viewport3D
        {
            Height = 190,
            ClipToBounds = true,
            IsHitTestVisible = false,
            Focusable = false,
            Camera = new OrthographicCamera(new Point3D(0, 6, 9), new Vector3D(0, -6, -9), new Vector3D(0, 1, 0), 9.5)
        };
        viewport.Children.Add(new ModelVisual3D { Content = group });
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
