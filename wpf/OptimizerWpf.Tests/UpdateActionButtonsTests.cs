using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using OptimizerWpf.Services;
using OptimizerWpf.Views;

namespace OptimizerWpf.Tests
{
    // 6.9.6 - Διαχειριστής ενημερώσεων: ΠΟΤΕ τα δύο κουμπιά μαζί. Πριν τη σάρωση / χωρίς αποτελέσματα μόνο «Σάρωση» (γρανάζι)· με λίστα αποτελεσμάτων μόνο «Ενημέρωση»·
    // κατά τη σάρωση μόνο το γρανάζι (σε πρόοδο)· κατά την ενημέρωση μόνο η «Ενημέρωση» (σε πρόοδο).
    public class UpdateActionButtonsTests
    {
        private static readonly string[] Languages = { "el", "en", "de", "fr", "es", "ko", "zh", "it", "ru", "ja", "pt", "tr", "ar", "hi" };

        [Theory]
        //   results scanning installing -> scanVisible scanEnabled updateVisible updateEnabled
        [InlineData(0, false, false, true, true, false, false)]    // αρχική / κενά αποτελέσματα / σφάλμα / ακύρωση: μόνο σάρωση
        [InlineData(0, true, false, true, false, false, false)]    // σάρωση χωρίς προηγούμενα αποτελέσματα
        [InlineData(5, true, false, true, false, false, false)]    // επανασάρωση με παλιά αποτελέσματα: μόνο το γρανάζι σε πρόοδο
        [InlineData(5, false, false, false, false, true, true)]    // αποτελέσματα: μόνο «Ενημέρωση»
        [InlineData(5, false, true, false, false, true, false)]    // ενημέρωση σε εξέλιξη: μόνο «Ενημέρωση», σε πρόοδο
        [InlineData(0, false, true, false, false, true, false)]    // ενημέρωση όπου οι γραμμές αδειάζουν πρώτα
        public void ExactlyOneActionButtonIsShownInEveryState(int results, bool scanning, bool installing, bool scanVisible, bool scanEnabled, bool updateVisible, bool updateEnabled)
        {
            var s = OptimizationView.DecideActionButtons(results, scanning, installing);
            Assert.Equal((scanVisible, scanEnabled, updateVisible, updateEnabled), (s.ScanVisible, s.ScanEnabled, s.UpdateVisible, s.UpdateEnabled));
            Assert.NotEqual(s.ScanVisible, s.UpdateVisible);
        }

        [Fact]
        public void PendingRecheckKeepsScanCommandEvenWhenOldOffersRemain()
        {
            var state = OptimizationView.DecideActionButtons(5, false, false, rescan: true);
            Assert.True(state.ScanVisible);
            Assert.True(state.ScanEnabled);
            Assert.False(state.UpdateVisible);
            Assert.False(state.UpdateEnabled);
        }

        [Fact]
        public void ModernCircularCommandsRetainNativeShapeAndBoundedMotion()
        {
            var dir = new System.IO.DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !System.IO.Directory.Exists(System.IO.Path.Combine(dir.FullName, "OptimizerWpf", "Views"))) dir = dir.Parent;
            var root = System.IO.Path.Combine(dir!.FullName, "OptimizerWpf", "Views");
            foreach (var name in new[] { "DriverScanButton", "AppUpdateScanButton" })
            {
                var xml = System.Xml.Linq.XDocument.Load(System.IO.Path.Combine(root, name + ".xaml"));
                System.Xml.Linq.XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
                var button = xml.Descendants().Single(e => (string?)e.Attribute(x + "Name") == "CircularAction");
                Assert.Equal("Button", button.Name.LocalName);
                Assert.Equal("190", (string?)button.Attribute("Width"));
                Assert.Equal("190", (string?)button.Attribute("Height"));
                Assert.DoesNotContain(xml.Descendants(), e => (string?)e.Attribute(x + "Name") == "IconWell");
                var bezel = xml.Descendants().Single(e => (string?)e.Attribute(x + "Name") == "PrecisionBezel");
                Assert.Equal("False", (string?)bezel.Attribute("IsHitTestVisible"));
                Assert.Equal("182", (string?)bezel.Attribute("Width"));
                var ticks = xml.Descendants().Single(e => (string?)e.Attribute(x + "Name") == "EngravedRimTicks");
                Assert.Equal(48, ticks.Elements().Count(e => e.Name.LocalName == "Line"));
                var led = xml.Descendants().Single(e => (string?)e.Attribute(x + "Name") == "PerimeterLed");
                Assert.Equal("164", (string?)led.Attribute("Width"));
                Assert.Contains(xml.Descendants(), e => (string?)e.Attribute(x + "Name") == "StatusLed");
                var ring = xml.Descendants().Single(e => (string?)e.Attribute(x + "Name") == "ProgressArc");
                Assert.Equal("Grid", ring.Name.LocalName);
                Assert.Equal("190", (string?)ring.Attribute("Width"));
                Assert.Equal("0.5,0.5", (string?)ring.Attribute("RenderTransformOrigin"));
                var source = System.IO.File.ReadAllText(System.IO.Path.Combine(root, name + ".xaml.cs"));
                Assert.Contains("VisualMotion.IsAllowed", source);
                Assert.Contains("SystemParameters.StaticPropertyChanged -= OnSystemChanged", source);
                Assert.Contains("PerformanceProfileService.Changed -= OnMotionPolicyChanged", source);
                Assert.Contains("ArcRotate.BeginAnimation(RotateTransform.AngleProperty, null)", source);
                Assert.Contains("SystemColors.WindowTextBrush", source);
                Assert.Contains("if (_motionRunning) return;", source);
            }
        }

        [Theory]
        [InlineData("Gaming Hub", "Orbit")]
        [InlineData("Windows Classic", "Command")]
        [InlineData("Windows 11 Settings", "Fluent")]
        public void UpdateDeckFollowsSkinAndNarrowWidth(string name, string expectedName)
        {
            var expected = Enum.Parse<UpdateDeckDesign>(expectedName);
            Assert.Equal(expected, SkinCatalog.UpdateDeck(name));
            Assert.True(OptimizationView.UpdateDeckMetrics(expected, 400, false).Stacked);
            Assert.InRange(OptimizationView.UpdateDeckMetrics(expected, 900, false).Dial, 148, 218);
        }

        [Fact]
        public void OrbitReleasesListSpaceAfterResults()
        {
            Assert.True(OptimizationView.UpdateDeckMetrics(UpdateDeckDesign.Orbit, 900, true).Dial <
                        OptimizationView.UpdateDeckMetrics(UpdateDeckDesign.Orbit, 900, false).Dial);
            Assert.Equal(4, OptimizationView.UpdateDeckMetrics(UpdateDeckDesign.Fluent, 900, false).Columns);
        }

        // DriverScanButton / AppUpdateScanButton verbergen FrameworkElement.IsEnabled με τη δική τους ιδιότητα (new bool IsEnabled)
        private static bool Enabled(FrameworkElement e) => (bool)e.GetType().GetProperty("IsEnabled", BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)!.GetValue(e)!;

        private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
        {
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                var c = VisualTreeHelper.GetChild(root, i);
                if (c is T t) yield return t;
                foreach (var x in Descendants<T>(c)) yield return x;
            }
        }

        [Fact]
        public void TheRealViewShowsOnlyOneActionButtonInEveryStateAndLanguage()
        {
            var problems = new List<string>();
            Exception? error = null;
            var th = new Thread(() =>
            {
                try
                {
                    if (Application.Current == null) { var app = new OptimizerWpf.App(); app.InitializeComponent(); }
                    OptimizerWpf.ThemeManager.LoadPersisted();
                    SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
                    var original = LanguageService.Current;
                    var f = BindingFlags.NonPublic | BindingFlags.Static;
                    var windows = (ObservableCollection<WingetUpdateRow>)typeof(OptimizationView).GetField("_windowsUpdates", f)!.GetValue(null)!;
                    var apps = (ObservableCollection<WingetUpdateRow>)typeof(OptimizationView).GetField("_updates", f)!.GetValue(null)!;
                    windows.Clear(); apps.Clear();
                    var w = new MainWindow { Width = 946, Height = 860, WindowStartupLocation = WindowStartupLocation.Manual, Left = -5000, Top = 0 };
                    w.Show();
                    void Pump() { w.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle); w.UpdateLayout(); }
                    var ctor = typeof(WingetUpdateRow).GetConstructors()[0];
                    WingetUpdateRow Row(string src) => (WingetUpdateRow)ctor.Invoke(new object[] { new WingetUpdate("App", "Vendor.App", "1.0", "2.0", src) });
                    foreach (var lang in Languages)
                    {
                        LanguageService.SetLanguage(lang);
                        w.SelectTab("Bloatware"); Pump();
                        // A pending language refresh may replace the page at dispatcher idle.
                        // Assert against the currently mounted controls, never an unloaded instance.
                        void Check(string state, bool scanVisible, bool updateVisible, bool? scanEnabled = null, bool? updateEnabled = null)
                        {
                            Pump();
                            var view = Descendants<OptimizationView>(w).FirstOrDefault(v => v.IsLoaded);
                            var gear = view?.FindName("BtnScanDrivers") as FrameworkElement;
                            var update = view?.FindName("BtnScanWinget") as FrameworkElement;
                            if (gear == null || update == null)
                            {
                                problems.Add($"{lang}/{state}: mounted buttons not found");
                                return;
                            }
                            var sv = gear.Visibility == Visibility.Visible; var uv = update.Visibility == Visibility.Visible;
                            var active = sv ? gear : update;
                            if (active.FindName("CircularAction") is not System.Windows.Controls.Button native ||
                                native.Width != 190 || native.Height != 190 || !native.Focusable ||
                                native.IsEnabled != Enabled(active) ||
                                string.IsNullOrWhiteSpace(System.Windows.Automation.AutomationProperties.GetName(native)))
                                problems.Add($"{lang}/{state}: circular native command/automation invalid.");
                            if (sv != scanVisible || uv != updateVisible) problems.Add($"{lang}/{state}: scan visible={sv} (want {scanVisible}), update visible={uv} (want {updateVisible})");
                            if (scanEnabled.HasValue && Enabled(gear) != scanEnabled.Value) problems.Add($"{lang}/{state}: scan enabled={Enabled(gear)} (want {scanEnabled})");
                            if (updateEnabled.HasValue && Enabled(update) != updateEnabled.Value) problems.Add($"{lang}/{state}: update enabled={Enabled(update)} (want {updateEnabled})");
                            var expected = lang == "ar" ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
                            if (w.FlowDirection != expected) problems.Add($"{lang}/{state}: flow direction {w.FlowDirection}");
                        }

                        Check("initial", true, false, true);
                        OptimizationView.AppScan.TryBegin(); Check("scanning", true, false, false);
                        windows.Add(Row("windowsupdate")); OptimizationView.AppScan.End(); Check("results", false, true, null, true);
                        OptimizationView.AppScan.TryBegin(installing: true); Check("updating", false, true, null, false);
                        OptimizationView.AppScan.End(); Check("after update, results remain", false, true, null, true);
                        OptimizationView.DriverScan.TryBegin(); Check("rescanning with old results", true, false, false);
                        OptimizationView.DriverScan.End();
                        OptimizationView.CombinedScan.TryBegin(); Check("between scan phases", true, false, false);
                        OptimizationView.CombinedScan.End();
                        windows.Clear(); Check("empty results / error / cancel", true, false, true);
                    }
                    windows.Clear(); apps.Clear();
                    OptimizationView.AppScan.Reset(); OptimizationView.DriverScan.Reset(); OptimizationView.CombinedScan.Reset();
                    LanguageService.SetLanguage(original);
                    w.Close();
                }
                catch (Exception ex) { error = ex; }
            });
            th.SetApartmentState(ApartmentState.STA); th.Start(); th.Join();
            if (error != null) throw new Exception(error.Message, error);
            Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems.Take(30)));
        }
    }
}
