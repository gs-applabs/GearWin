using System;
using System.Windows;
using System.Windows.Media.Animation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Collections.Generic;
using OptimizerWpf.Services;

namespace OptimizerWpf.Views
{
    public enum GlyphKind
    {
        Monitor, Disk, SignalBars, Battery, Tools, Wrench, Broom,
        Shield, Lock, Dial, Brain, Gamepad, Package, Phone,
        Gear, Home, Bolt, Heart, Globe, Check, Palette,
        Question, Clock, Document, Puzzle, Play,
        Cpu, Gpu, Memory, Refresh, Cancel, Scan, Download, Upload, Restore, Trash, Search, Info, Warning, Save, Folder, Plus, Terminal, Wifi, Key, None
    }

    // One retained Path; immutable geometry shared across tiles, menus and actions.
    public partial class HeaderGlyphIcon : UserControl
    {
        private static readonly IReadOnlyDictionary<GlyphKind, Geometry> Geometries =
            new Dictionary<GlyphKind, Geometry>
            {
                [GlyphKind.Monitor] = Make("F0 M2,2 H18 Q19,2 19,3 V14 Q19,15 18,15 H2 Q1,15 1,14 V3 Q1,2 2,2 Z M4,4 H16 V12 H4 Z", "F0 M8,15 H12 V17 H16 V19 H4 V17 H8 Z"),
                [GlyphKind.Disk] = Make("F0 M4,2 H16 Q18,2 18,4 V16 Q18,18 16,18 H4 Q2,18 2,16 V4 Q2,2 4,2 Z M10,4 A5,5 0 1 0 10,14 A5,5 0 1 0 10,4 Z M15,15 H16 V16 H15 Z", "F0 M10,7 A2,2 0 1 0 10,11 A2,2 0 1 0 10,7 Z M10,10 L15,13 L14,14 L9,11 Z"),
                [GlyphKind.SignalBars] = Make("F0 M2,13 H5 V18 H2 Z M6,10 H9 V18 H6 Z M10,6 H13 V18 H10 Z M14,2 H18 V18 H14 Z"),
                [GlyphKind.Battery] = Make("F0 M3,5 H16 Q17,5 17,6 V8 H19 V12 H17 V14 Q17,15 16,15 H3 Q1,15 1,13 V7 Q1,5 3,5 Z M10,6 L6,11 H10 L9,14 L14,9 H10 Z"),
                [GlyphKind.Tools] = Make("F0 M2,2 L5,2 L10,7 L8,9 L3,4 Z M11,10 L18,17 L16,19 L9,12 Z", "F0 M12,2 Q16,1 19,5 L15,5 L14,7 L15,9 L18,9 Q17,12 13,12 L5,19 L2,16 L10,8 Q9,4 12,2 Z"),
                [GlyphKind.Wrench] = Make("F0 M11,2 Q15,0 19,4 L14,5 L13,7 L15,9 L19,8 Q18,13 13,13 L6,19 Q5,20 3,18 L1,16 L9,8 Q8,4 11,2 Z M4,15 A1.3,1.3 0 1 0 4,17.6 A1.3,1.3 0 1 0 4,15 Z"),
                [GlyphKind.Broom] = Make("F0 M13,1 L15,2 L10,11 L8,10 Z M7,9 L12,12 L16,17 Q11,20 3,17 L6,13 Z M7,14 L5,17 L6,17 L9,14 Z M10,15 L9,18 L10,18 L12,15 Z"),
                [GlyphKind.Shield] = Make("F0 M10,1 L18,4 V9 Q18,15 10,19 Q2,15 2,9 V4 Z M5,9 L8.5,12.5 L15,6 L16.5,7.5 L8.5,15.5 L3.5,10.5 Z"),
                [GlyphKind.Lock] = Make("F0 M5,8 V6 A5,5 0 0 1 15,6 V8 H17 Q18,8 18,9 V17 Q18,18 17,18 H3 Q2,18 2,17 V9 Q2,8 3,8 Z M7,8 H13 V6 A3,3 0 0 0 7,6 Z M10,11 A1.5,1.5 0 0 0 9,13.6 V16 H11 V13.6 A1.5,1.5 0 0 0 10,11 Z"),
                [GlyphKind.Dial] = Make("F0 M2,16 A8,8 0 1 1 18,16 Z M4,14 H16 A6,6 0 0 0 4,14 Z", "F0 M10,13 L15,6 L12,14 A2,2 0 1 1 10,13 Z"),
                [GlyphKind.Brain] = Make("F0 M9,2 Q6,0 4,3 Q1,3 2,7 Q0,9 2,12 Q1,16 5,17 Q6,20 9,18 Z M11,2 Q14,0 16,3 Q19,3 18,7 Q20,9 18,12 Q19,16 15,17 Q14,20 11,18 Z M4,6 H7 V8 H4 Z M13,11 H16 V13 H13 Z"),
                [GlyphKind.Gamepad] = Make("F0 M5.4,4 H14.6 C17.4,4 18.5,6.6 19.1,10 L19.7,14.4 C20.1,17.1 18.1,18.3 16.3,17 L12.9,14 H7.1 L3.7,17 C1.9,18.3 -0.1,17.1 0.3,14.4 L0.9,10 C1.5,6.6 2.6,4 5.4,4 Z M5.1,6.3 H6.9 V8.5 H9.1 V10.3 H6.9 V12.5 H5.1 V10.3 H2.9 V8.5 H5.1 Z M14.5,6.2 A1.05,1.05 0 1 0 14.5,8.3 A1.05,1.05 0 1 0 14.5,6.2 Z M14.5,10.7 A1.05,1.05 0 1 0 14.5,12.8 A1.05,1.05 0 1 0 14.5,10.7 Z M12.25,8.45 A1.05,1.05 0 1 0 12.25,10.55 A1.05,1.05 0 1 0 12.25,8.45 Z M16.75,8.45 A1.05,1.05 0 1 0 16.75,10.55 A1.05,1.05 0 1 0 16.75,8.45 Z"),
                [GlyphKind.Package] = Make("F0 M10,1 L19,5 V15 L10,19 L1,15 V5 Z M10,3 L4,5.5 L10,8 L16,5.5 Z M9,10 L3,7 V14 L9,17 Z M11,10 V17 L17,14 V7 Z"),
                [GlyphKind.Phone] = Make("F0 M5,1 H15 Q17,1 17,3 V17 Q17,19 15,19 H5 Q3,19 3,17 V3 Q3,1 5,1 Z M5,4 H15 V15 H5 Z M9,17 A1,1 0 1 0 11,17 A1,1 0 1 0 9,17 Z"),
                [GlyphKind.Gear] = Make("F0 M8,1 H12 L13,4 L15,5 L18,4 L20,8 L17,10 L17,12 L19,14 L17,18 L14,17 L12,19 H8 L7,16 L5,15 L2,16 L0,12 L3,10 L3,8 L1,6 L3,2 L6,3 Z M10,6 A4,4 0 1 0 10,14 A4,4 0 1 0 10,6 Z"),
                [GlyphKind.Home] = Make("F0 M10,1 L19,9 H16 V19 H11 V13 H9 V19 H4 V9 H1 Z"),
                [GlyphKind.Bolt] = Make("F0 M11,1 L3,11 H9 L8,19 L17,8 H11 Z"),
                [GlyphKind.Heart] = Make("F0 M10,18 C5,14 1,10 1,6 C1,1 7,0 10,5 C13,0 19,1 19,6 C19,10 15,14 10,18 Z M3,9 H6 L8,6 L11,12 L13,9 H17 V10.5 H14 L11,15 L8,9 L7,10.5 H3 Z"),
                [GlyphKind.Globe] = Make("F0 M10,1 A9,9 0 1 0 10,19 A9,9 0 1 0 10,1 Z M9,3 Q5,5 5,9 H9 Z M11,3 V9 H15 Q15,5 11,3 Z M3,9 Q3,6 6,4 Q4,7 4,9 Z M16,9 Q16,7 14,4 Q17,6 17,9 Z M3,11 H4 Q4,14 6,16 Q3,14 3,11 Z M5,11 H9 V17 Q5,15 5,11 Z M11,11 H15 Q15,15 11,17 Z M16,11 H17 Q17,14 14,16 Q16,14 16,11 Z"),
                [GlyphKind.Check] = Make("F0 M10,1 A9,9 0 1 0 10,19 A9,9 0 1 0 10,1 Z M4,10 L6,8 L9,11 L14,6 L16,8 L9,15 Z"),
                [GlyphKind.Palette] = Make("F0 M10,1 C15,1 19,5 19,10 C19,13 17,14 14,13 C11,12 10,15 12,17 C8,21 1,16 1,10 A9,9 0 0 1 10,1 Z M5,5 A1.5,1.5 0 1 0 5,8 A1.5,1.5 0 1 0 5,5 Z M10,3 A1.5,1.5 0 1 0 10,6 A1.5,1.5 0 1 0 10,3 Z M15,5 A1.5,1.5 0 1 0 15,8 A1.5,1.5 0 1 0 15,5 Z M4,10 A1.5,1.5 0 1 0 4,13 A1.5,1.5 0 1 0 4,10 Z"),
                [GlyphKind.Question] = Make("F0 M10,1 A9,9 0 1 0 10,19 A9,9 0 1 0 10,1 Z M6,7 Q6,3 10,3 Q14,3 14,7 Q14,9 12,10 Q11,11 11,12 H9 Q9,9 11,8 Q12,7 11,6 Q10,5 9,6 L8,8 Z M9,14 H11 V16 H9 Z"),
                [GlyphKind.Clock] = Make("F0 M10,1 A9,9 0 1 0 10,19 A9,9 0 1 0 10,1 Z M9,4 H11 V9 L15,12 L14,14 L9,10 Z"),
                [GlyphKind.Document] = Make("F0 M4,1 H12 L17,6 V19 H3 V2 Z M12,3 V7 H16 Z M6,9 H14 V11 H6 Z M6,13 H14 V15 H6 Z M6,16 H11 V17 H6 Z"),
                [GlyphKind.Play] = Make("F0 M4,2 L18,10 L4,18 Z"),
                [GlyphKind.Puzzle] = Make("F0 M2,2 H8 Q7,0 10,0 Q13,0 12,2 H18 V7 Q20,6 20,10 Q20,13 18,12 V18 H12 Q13,16 10,16 Q7,16 8,18 H2 V12 Q0,13 0,10 Q0,7 2,8 Z"),
                [GlyphKind.Cpu] = Make("F0 M5,4 H15 V16 H5 Z M7,7 H13 V13 H7 Z M1,6 H4 V8 H1 Z M1,12 H4 V14 H1 Z M16,6 H19 V8 H16 Z M16,12 H19 V14 H16 Z M6,1 H8 V4 H6 Z M12,1 H14 V4 H12 Z M6,16 H8 V19 H6 Z M12,16 H14 V19 H12 Z"),
                [GlyphKind.Gpu] = Make("F0 M1,4 H19 V15 H3 V17 H1 Z M7,6 A3.5,3.5 0 1 0 7,13 A3.5,3.5 0 1 0 7,6 Z M15,6 A3.5,3.5 0 1 0 15,13 A3.5,3.5 0 1 0 15,6 Z M5,16 H16 V18 H5 Z"),
                [GlyphKind.Memory] = Make("F0 M1,5 H19 V15 H12 V13 H9 V15 H1 Z M3,7 H6 V11 H3 Z M7,7 H10 V11 H7 Z M11,7 H14 V11 H11 Z M15,7 H17 V11 H15 Z M2,16 H8 V18 H2 Z M13,16 H18 V18 H13 Z"),
                [GlyphKind.Refresh] = Make("M16,4 L18,2 V8 H12 L14.5,5.5 A6,6 0 1 0 16,12 L18,13 A8,8 0 1 1 16,4 Z"),
                [GlyphKind.Cancel] = Make("M4,2 L10,8 L16,2 L18,4 L12,10 L18,16 L16,18 L10,12 L4,18 L2,16 L8,10 L2,4 Z"),
                [GlyphKind.Scan] = Make("M3,1 H7 V3 H3 V7 H1 V3 Q1,1 3,1 Z M13,1 H17 Q19,1 19,3 V7 H17 V3 H13 Z M1,13 H3 V17 H7 V19 H3 Q1,19 1,17 Z M17,13 H19 V17 Q19,19 17,19 H13 V17 H17 Z M3,9 H17 V11 H3 Z"),
                [GlyphKind.Download] = Make("M8.2,1.5 Q8.2,1 9,1 H11 Q11.8,1 11.8,1.5 V9.1 L15.2,5.7 L17.3,7.8 L10.7,14.4 Q10,15.1 9.3,14.4 L2.7,7.8 L4.8,5.7 L8.2,9.1 Z M1.5,14 H4 V17.2 H16 V14 H18.5 V18.4 Q18.5,19.5 17.4,19.5 H2.6 Q1.5,19.5 1.5,18.4 Z"),
                [GlyphKind.Upload] = Make("M9,15 H11 V6 L15,10 L17,8 L10,1 L3,8 L5,10 L9,6 Z M2,15 H4 V18 H16 V15 H18 V20 H2 Z"),
                [GlyphKind.Restore] = Make("M2,2 V9 H9 L6.5,6.5 A6,6 0 1 1 5,14 L3,15 A8,8 0 1 0 5,5 Z M9,6 H11 V11 L14,13 L13,15 L9,12 Z"),
                [GlyphKind.Trash] = Make("F0 M6,1 H14 V3 H18 V5 H2 V3 H6 Z M4,6 H16 L15,19 H5 Z M7,8 H9 V16 H7 Z M11,8 H13 V16 H11 Z"),
                [GlyphKind.Search] = Make("F0 M8,1 A7,7 0 1 0 8,15 A7,7 0 1 0 8,1 Z M8,3 A5,5 0 1 1 8,13 A5,5 0 1 1 8,3 Z M13,12 L19,18 L17,20 L11,14 Z"),
                [GlyphKind.Info] = Make("F0 M10,1 A9,9 0 1 0 10,19 A9,9 0 1 0 10,1 Z M9,4 H11 V6 H9 Z M9,8 H11 V16 H9 Z"),
                [GlyphKind.Warning] = Make("F0 M10,1 L20,19 H0 Z M9,7 H11 V13 H9 Z M9,15 H11 V17 H9 Z"),
                [GlyphKind.Save] = Make("F0 M2,1 H15 L19,5 V19 H1 V2 Z M4,3 V8 H14 V3 Z M4,11 V17 H16 V11 Z"),
                [GlyphKind.Folder] = Make("F0 M1,4 H8 L10,6 H19 V18 H1 Z M3,8 H17 V10 H3 Z"),
                [GlyphKind.Plus] = Make("M9,2 H11 V9 H18 V11 H11 V18 H9 V11 H2 V9 H9 Z"),
                [GlyphKind.Terminal] = Make("F0 M1,2 H19 V18 H1 Z M3,4 V16 H17 V4 Z M5,6 L9,10 L5,14 L4,13 L7,10 L4,7 Z M10,12 H15 V14 H10 Z"),
                [GlyphKind.Wifi] = Make("M1,6 Q10,-1 19,6 L17,8 Q10,2 3,8 Z M4,10 Q10,5 16,10 L14,12 Q10,9 6,12 Z M7,14 Q10,11 13,14 L10,17 Z"),
                [GlyphKind.Key] = Make("F0 M7,1 A6,6 0 1 0 7,13 L10,12 L16,18 H19 V15 H17 V13 H15 V11 L12,8 A6,6 0 0 0 7,1 Z M6,4 A2,2 0 1 0 6,8 A2,2 0 1 0 6,4 Z"),
                [GlyphKind.None] = Geometry.Empty
            };
        private static Geometry Make(params string[] data)
        {
            Geometry result = Geometry.Parse(data[0]);
            for (int i = 1; i < data.Length; i++)
                result = new CombinedGeometry(GeometryCombineMode.Union, result, Geometry.Parse(data[i]));
            result.Freeze();
            return result;
        }
        internal static Geometry GeometryFor(GlyphKind kind) =>
            Geometries.TryGetValue(kind, out var geometry) ? geometry : Geometry.Empty;
        public static readonly DependencyProperty KindProperty = DependencyProperty.Register(
            nameof(Kind), typeof(GlyphKind), typeof(HeaderGlyphIcon),
            new PropertyMetadata(GlyphKind.Monitor, (d, e) => ((HeaderGlyphIcon)d).ApplyKind()));
        public GlyphKind Kind
        {
            get => (GlyphKind)GetValue(KindProperty);
            set => SetValue(KindProperty, value);
        }
        public HeaderGlyphIcon()
        {
            InitializeComponent();
            ApplyKind();
            Unloaded += (_, _) => StopPulse();
            IsVisibleChanged += (_, _) => { if (!IsVisible) StopPulse(); };
            IsEnabledChanged += (_, _) => { if (!IsEnabled) StopPulse(); };
        }
        private void ApplyKind()
        {
            if (GlyphPath != null) GlyphPath.Data = GeometryFor(Kind);
        }
        public static readonly DependencyProperty PulseActiveProperty =
            DependencyProperty.Register(nameof(PulseActive), typeof(bool), typeof(HeaderGlyphIcon),
                new PropertyMetadata(false, (d, e) => ((HeaderGlyphIcon)d).UpdatePulse((bool)e.NewValue)));

        public bool PulseActive
        {
            get => (bool)GetValue(PulseActiveProperty);
            set => SetValue(PulseActiveProperty, value);
        }

        internal static bool ShouldPulse(bool active, bool loaded, bool visible, bool enabled, bool motion, bool highContrast) =>
            active && loaded && visible && enabled && motion && !highContrast;

        private void UpdatePulse(bool active)
        {
            StopPulse();
            if (GlyphPath == null || !ShouldPulse(active, IsLoaded, IsVisible, IsEnabled, VisualMotion.IsAllowed, SystemParameters.HighContrast))
                return;
            var scale = new ScaleTransform(0.9, 0.9);
            GlyphPath.RenderTransformOrigin = new Point(0.5, 0.5);
            GlyphPath.RenderTransform = scale;
            // Finite feedback only; no recurring animation or timer.
            scale.ScaleX = scale.ScaleY = 1;
            var motion = new DoubleAnimation(0.9, 1, TimeSpan.FromMilliseconds(180))
            {
                FillBehavior = FillBehavior.Stop,
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
            };
            // FillBehavior.Stop restores the value but does not detach the clocks.
            // Do not let an older completion clear a newer feedback animation.
            motion.Completed += (_, _) =>
            {
                if (ReferenceEquals(GlyphPath?.RenderTransform, scale)) StopPulse();
            };
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, motion);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, motion);
        }

        private void StopPulse()
        {
            if (GlyphPath?.RenderTransform is ScaleTransform scale && !scale.IsFrozen)
            {
                scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                scale.ScaleX = scale.ScaleY = 1;
            }
        }

        public static readonly DependencyProperty ActionKindProperty =
            DependencyProperty.RegisterAttached("ActionKind", typeof(GlyphKind), typeof(HeaderGlyphIcon),
                new PropertyMetadata(GlyphKind.None, OnActionKindChanged));
        private static readonly DependencyPropertyKey HasActionGlyphPropertyKey =
            DependencyProperty.RegisterAttachedReadOnly("HasActionGlyph", typeof(bool),
                typeof(HeaderGlyphIcon), new PropertyMetadata(false));
        public static readonly DependencyProperty HasActionGlyphProperty = HasActionGlyphPropertyKey.DependencyProperty;
        public static void SetActionKind(DependencyObject obj, GlyphKind value) => obj.SetValue(ActionKindProperty, value);
        public static GlyphKind GetActionKind(DependencyObject obj) => (GlyphKind)obj.GetValue(ActionKindProperty);
        public static bool GetHasActionGlyph(DependencyObject obj) => (bool)obj.GetValue(HasActionGlyphProperty);
        private static void OnActionKindChanged(DependencyObject obj, DependencyPropertyChangedEventArgs e)
        {
            obj.SetValue(HasActionGlyphPropertyKey, (GlyphKind)e.NewValue != GlyphKind.None);
            if (obj is Button button && button.IsLoaded && ButtonAutoFit.GetEnabled(button))
                ButtonAutoFit.ApplyMinWidth(button);
        }
    }
}
