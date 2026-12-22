using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using OptimizerWpf.Services;
using OptimizerWpf.Views;

namespace OptimizerWpf.Tests
{
    // 6.5.0 - η νέα δομή καρτελών (TabLayout) βασίζεται στη θέση κάθε κάρτας στη ρίζα της προβολής. Αυτά τα tests αποτυγχάνουν αν
    // κάποιος προσθέσει/αφαιρέσει κάρτα στο XAML χωρίς να ενημερώσει τον πίνακα ενοτήτων (αλλιώς θα εμφανιζόταν σε λάθος καρτέλα).
    public class TabLayoutTests
    {
        private static void RunSta(Action body)
        {
            Exception? error = null;
            var t = new Thread(() =>
            {
                try
                {
                    if (Application.Current == null) { var app = new OptimizerWpf.App(); app.InitializeComponent(); }
                    OptimizerWpf.ThemeManager.LoadPersisted();
                    body();
                }
                catch (Exception ex) { error = ex; }
            });
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
            t.Join();
            if (error != null) throw new Exception(error.Message, error);
        }

        [Fact]
        public void DefaultCardStyleDerivesFromRealSharedOpsisStyle()
        {
            RunSta(() =>
            {
                var app = Application.Current;
                var card = Assert.IsType<Style>(app.FindResource("CardStyle"));
                var shared = Assert.IsType<Style>(app.FindResource("OpsisCardStyle"));
                Assert.Same(shared, card.BasedOn);
                var actual = new Border { Style = card };
                var theme = ThemeManager.CurrentTheme;
                Assert.Equal(theme.CardBg, Assert.IsType<System.Windows.Media.SolidColorBrush>(actual.Background).Color);
                Assert.Equal(theme.CardBorder, Assert.IsType<System.Windows.Media.SolidColorBrush>(actual.BorderBrush).Color);
                Assert.Equal(new Thickness(SkinCatalog.Presentation(ThemeManager.CurrentSkin?.ThemeName).CardPadding), actual.Padding);
                Assert.Equal(new Thickness(1), actual.BorderThickness);
                Assert.Equal(new CornerRadius(ThemeManager.CurrentSkin?.CornerRadius ?? 8), actual.CornerRadius);
            });
        }

        [Fact]
        public void SectionTablesMatchTheXamlOfEveryView()
        {
            RunSta(() =>
            {
                var problems = new List<string>();
                foreach (var key in TabLayout.ViewsWithSections)
                {
                    var view = TabLayout.CreateView(key);
                    var panel = TabLayout.RootPanel(view);
                    if (panel == null) { problems.Add($"{key}: no root StackPanel"); continue; }
                    if (panel.Children.Count != TabLayout.RootChildCount(key))
                        problems.Add($"{key}: XAML has {panel.Children.Count} root children, TabLayout lists {TabLayout.RootChildCount(key)}");
                }
                Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
            });
        }

        [Fact]
        public void EveryPageReferencesExistingSectionsAndShowsContent()
        {
            RunSta(() =>
            {
                var problems = new List<string>();
                foreach (var tag in TabLayout.CompositeTags)
                {
                    var pages = TabLayout.SubPages(tag)!;
                    for (var p = 0; p < pages.Count; p++)
                    {
                        CompositeTabView view;
                        try { view = new CompositeTabView(tag, p); }
                        catch (Exception ex) { problems.Add($"{tag}#{p}: {ex.GetType().Name} {ex.Message}"); continue; }
                        var host = (StackPanel)view.FindName("PageHost");
                        var visibleCards = host.Children.OfType<UserControl>().Sum(v => TabLayout.RootPanel(v)?.Children.Count ?? 0);
                        if (visibleCards == 0) problems.Add($"{tag}#{p} ({pages[p].TitleKey}) shows no cards - a section name is probably misspelled");
                        if (LanguageService.T(pages[p].TitleKey) == pages[p].TitleKey) problems.Add($"{pages[p].TitleKey} has no translation");
                    }
                }
                Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
            });
        }

        [Fact]
        public void CompositeNavigationCanWrapWithoutDroppingAnyRoute()
        {
            RunSta(() =>
            {
                foreach (var tag in TabLayout.CompositeTags)
                {
                    var pages = TabLayout.SubPages(tag)!;
                    var view = new CompositeTabView(tag);
                    var strip = Assert.IsType<WrapPanel>(view.FindName("SubStrip"));
                    if (pages.Count <= 1) continue;
                    Assert.Equal(pages.Count, strip.Children.Count);
                    foreach (var chip in strip.Children.OfType<RadioButton>())
                    {
                        var content = Assert.IsType<Grid>(chip.Content);
                        Assert.Equal(TextWrapping.Wrap, Assert.IsType<TextBlock>(content.Children[0]).TextWrapping);
                        Assert.False(string.IsNullOrWhiteSpace(System.Windows.Automation.AutomationProperties.GetName(chip)));
                    }
                    // Measure a compact row, retaining all actual route controls.
                    strip.Measure(new Size(260, double.PositiveInfinity));
                    Assert.True(strip.DesiredSize.Height > 0);
                    Assert.Equal(pages.Count, strip.Children.Count);
                }
            });
        }

        [Fact]
        public void EveryCompositePageCanBeSelectedThroughItsActualRadioButtons()
        {
            RunSta(() =>
            {
                foreach (var tag in TabLayout.CompositeTags)
                {
                    var pages = TabLayout.SubPages(tag)!;
                    var view = new CompositeTabView(tag);
                    var host = Assert.IsType<StackPanel>(view.FindName("PageHost"));
                    var strip = Assert.IsAssignableFrom<Panel>(view.FindName("SubStrip"));
                    for (int pass = 0; pass < 2; pass++)
                    for (int i = 0; i < pages.Count; i++)
                    {
                        if (pages.Count > 1)
                        {
                            var chip = Assert.IsType<RadioButton>(strip.Children[i]);
                            chip.IsChecked = true;
                            Assert.True(chip.IsChecked == true);
                            Assert.Single(strip.Children.OfType<RadioButton>().Where(x => x.IsChecked == true));
                        }
                        Assert.Equal(i, view.CurrentPage);
                        Assert.NotEmpty(host.Children.OfType<UserControl>());
                        Assert.Equal(pages[i].Parts.Select(p => p.View).Distinct().Count(),
                            host.Children.OfType<UserControl>().Count());
                    }
                }
            });
        }

        // 6.5.4: οι κάρτες συσκευών (οθόνες, ήχος, κάμερα/μικρόφωνο) ζουν στο Σύστημα › Συσκευές, όχι πια στα Παιχνίδια.
        [Fact]
        public void DeviceCardsMovedFromGamesToSystemDevices()
        {
            RunSta(() =>
            {
                Assert.Equal(new[] { "Sub_Info", "Sub_Tools" }, TabLayout.SubPages("System")!.Select(p => p.TitleKey).ToArray());
                Assert.Equal(new[] { "Sub_Games" }, TabLayout.SubPages("GamesMedia")!.Select(p => p.TitleKey).ToArray());
                var games = new CompositeTabView("GamesMedia", 0);
                var info = new CompositeTabView("System", 0);
                int Cards(CompositeTabView v) => ((StackPanel)v.FindName("PageHost")).Children.OfType<UserControl>().Sum(c => TabLayout.RootPanel(c)?.Children.Count ?? 0);
                Assert.Equal(6, Cards(games));     // βιβλιοθήκη, ανά παιχνίδι, gaming, shader, save backup, σημείωση ενημερώσεων
                // 6.9.0: Πληροφορίες συστήματος = (8 κάρτες συστήματος σε 4 ομάδες ενοτήτων "Info") + οθόνες, ήχος, κάμερα/μικρόφωνο + κωδικοποιητές, κάρτα «μεταφέρθηκε»
                var types = ((StackPanel)info.FindName("PageHost")).Children.OfType<UserControl>().Select(c => c.GetType().Name).ToArray();
                Assert.Contains("GamesMediaView", types);
                Assert.True(Cards(info) >= 3 + 2 + 1);
            });
        }

        [Theory]
        [InlineData(2)]
        [InlineData(4)]
        public void NestedSectionMismatchLeavesWholeViewIntact(int nestedCount)
        {
            RunSta(() =>
            {
                var root = new StackPanel();
                for (int i = 0; i < 7; i++) root.Children.Add(new Border());
                var inner = new StackPanel();
                for (int i = 0; i < nestedCount; i++) inner.Children.Add(new Border());
                var nested = new UserControl { Content = inner };
                root.Children.Add(nested);
                var view = new UserControl { Content = root };
                var before = root.Children.Cast<UIElement>().ToArray();
                var nestedBefore = inner.Children.Cast<UIElement>().ToArray();

                Assert.False(TabLayout.ApplySections(view, "Health", new HashSet<string> { "Backups" }));
                Assert.Equal(before, root.Children.Cast<UIElement>().ToArray());
                Assert.Equal(nestedBefore, inner.Children.Cast<UIElement>().ToArray());
            });
        }

        [Fact]
        public void WrongNestedControlTypeLeavesWholeViewIntact()
        {
            RunSta(() =>
            {
                var root = new StackPanel();
                for (int i = 0; i < 8; i++) root.Children.Add(new Border());
                var view = new UserControl { Content = root };
                var before = root.Children.Cast<UIElement>().ToArray();
                Assert.False(TabLayout.ApplySections(view, "Health", new HashSet<string> { "Backups" }));
                Assert.Equal(before, root.Children.Cast<UIElement>().ToArray());
            });
        }

        [Fact]
        public void ValidNestedSectionsKeepOnlyRequestedCards()
        {
            RunSta(() =>
            {
                var root = new StackPanel();
                for (int i = 0; i < 7; i++) root.Children.Add(new Border());
                var backup = root.Children[2];
                var inner = new StackPanel();
                for (int i = 0; i < 3; i++) inner.Children.Add(new Border());
                var nested = new UserControl { Content = inner };
                root.Children.Add(nested);
                var view = new UserControl { Content = root };

                Assert.True(TabLayout.ApplySections(view, "Health", new HashSet<string> { "Backups" }));
                Assert.Single(root.Children);
                Assert.Same(nested, root.Children[0]);
                Assert.Equal(3, inner.Children.Count);
            });
        }

        [Fact]
        public void EveryCardOfTheComposedViewsAppearsInExactlyOnePage()
        {
            // Μια κάρτα που δεν εμφανίζεται πουθενά (ή εμφανίζεται δύο φορές) σημαίνει λάθος στον πίνακα ενοτήτων.
            RunSta(() =>
            {
                var problems = new List<string>();
                var used = new Dictionary<string, List<string>>();
                foreach (var tag in TabLayout.CompositeTags)
                    foreach (var page in TabLayout.SubPages(tag)!)
                        foreach (var part in page.Parts)
                            foreach (var s in part.Sections)
                            {
                                var k = part.View + ":" + s;
                                if (!used.TryGetValue(k, out var list)) used[k] = list = new List<string>();
                                list.Add(tag + "/" + page.TitleKey);
                            }
                foreach (var (k, where) in used)
                    if (where.Count > 1) problems.Add($"{k} is used by several pages: {string.Join(", ", where)}");
                foreach (var view in TabLayout.ViewsWithSections)
                    foreach (var section in TabLayout.SectionsOf(view))
                        if (!used.ContainsKey(view + ":" + section)) problems.Add($"{view}:{section} cards are not shown on any page");
                Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
            });
        }

        [Fact]
        public void DuplicateFinderExistsExactlyOnceAndSearchResolvesItsActualHeader()
        {
            RunSta(() =>
            {
                var page = new CompositeTabView("Health", 2);
                var header = Assert.IsType<TextBlock>(MainWindow.FindSearchAnchor(page, "Advanced_DuplicateFinder", visibleOnly: false));
                Assert.Equal(LanguageService.T("Advanced_DuplicateFinder"), header.Text);
                var host = Assert.IsType<StackPanel>(page.FindName("PageHost"));
                Assert.DoesNotContain(host.Children.OfType<UserControl>(), view => view is AdvancedView);
                Assert.Null(MainWindow.FindSearchAnchor(new CompositeTabView("Health", 3), "Advanced_DuplicateFinder", visibleOnly: false));
            });
        }

        [Theory]
        [InlineData("System", 0, "Sys_RamTitle")]
        [InlineData("Health", 2, "System_Storage")]
        [InlineData("Bloatware", 0, "Optimization_Drivers")]
        [InlineData("Network", 1, "Network_QuickDns")]
        [InlineData("System", 1, "Backup_Title")]
        public void SearchResolvesRetainedTranslatedHeaderOnSelectedPage(string tag, int page, string key)
        {
            RunSta(() =>
            {
                Assert.NotNull(MainWindow.FindSearchAnchor(new CompositeTabView(tag, page), key, visibleOnly: false));
            });
        }

        [Theory]
        [InlineData("Optimization_Drivers", "ChipDrivers", "drivers")]
        [InlineData("Opt_WindowsUpdatesCardTitle", "ChipWindows", "windows")]
        public void SearchSelectsUnifiedUpdaterFilterRatherThanHiddenLegacyCard(string key, string name, string filter)
        {
            RunSta(() =>
            {
                var page = new CompositeTabView("Bloatware", 0);
                var target = Assert.IsType<RadioButton>(MainWindow.FindSearchAnchor(page, key, visibleOnly: false));
                Assert.Equal(name, target.Name);
                Assert.Equal(filter, target.Tag);
                Assert.True(MainWindow.NavigateToSearchAnchor(page, key, visibleOnly: false));
                Assert.True(target.IsChecked == true);
            });
        }

        [Theory]
        [InlineData("Transfer_Title", "TxtTransferTitle")]
        [InlineData("Transfer_Check", "BtnTransferCheck")]
        [InlineData("Transfer_ExportApps", "BtnAppsExport")]
        [InlineData("Transfer_ExportSelected", "BtnAppsExportPortable")]
        [InlineData("TransferAction:Copy", "BtnTransferCopy")]
        [InlineData("TransferAction:Bundle", "BtnProfileBundle")]
        [InlineData("TransferAction:Verify", "BtnVerifyProfile")]
        [InlineData("TransferAction:Stage", "BtnStageProfile")]
        [InlineData("TransferAction:OfflineKit", "BtnOfflineRecoveryKit")]
        [InlineData("TransferAction:EditorImport", "BtnEditorImport")]
        public void MigrationSearchTargetsActualNamedControls(string key, string name)
        {
            RunSta(() =>
            {
                var page = new CompositeTabView("System", 1);
                var anchor = MainWindow.FindSearchAnchor(page, key, visibleOnly: false);
                Assert.NotNull(anchor);
                Assert.Equal(name, anchor!.Name);
            });
        }


        [Theory]
        [InlineData("Bloatware", 1, "Bloatware_UsageReview")]
        [InlineData("Network", 0, "Network_PasswordManagerTitle")]
        [InlineData("Network", 0, "Network_WifiPasswordsTitle")]
        [InlineData("Bloatware", 0, "Opt_SectionUpdates")]
        [InlineData("Health", 2, "Sys_DiagnosticCleanupTitle")]
        [InlineData("Health", 1, "CpuBench_Title")]
        [InlineData("Health", 1, "FrameProbe_Title")]
        [InlineData("Health", 1, "GpuBench_Title")]
        [InlineData("System", 1, "Migration_ExportProfile")]
        [InlineData("System", 1, "Migration_CreatePlan")]
        [InlineData("System", 1, "Migration_CompareDestination")]
        [InlineData("System", 1, "Migration_VerifyLocalWindows")]
        public void SearchIndexExposesNewlyCoveredExistingControls(string tag, int page, string key)
        {
            RunSta(() =>
            {
                var row = Assert.Single(MainWindow.BuildSearchIndex().Where(r => r.SettingKey == key));
                Assert.Equal(tag + "#" + page, row.Leaf.Action.NavigateTag);
                var view = new CompositeTabView(tag, page);
                var anchor = MainWindow.FindSearchAnchor(view, key, visibleOnly: false);
                Assert.NotNull(anchor);
                // Search only navigates: it must never toggle migration consent
                // or invoke the underlying action control.
                var before = (anchor as System.Windows.Controls.Primitives.ToggleButton)?.IsChecked;
                Assert.True(MainWindow.NavigateToSearchAnchor(view, key, visibleOnly: false));
                Assert.Equal(before, (anchor as System.Windows.Controls.Primitives.ToggleButton)?.IsChecked);
            });
        }

        [Theory]
        [InlineData("Perf_Title", 0)]
        [InlineData("Appr_SelfUpdateTitle", 0)]
        [InlineData("Appr_BackupTitle", 0)]
        [InlineData("Appr_AppTheme", 1)]
        [InlineData("Appr_AppSkin", 1)]
        [InlineData("Appr_Opacity", 1)]
        [InlineData("Appr_SetDefaultTheme", 1)]
        [InlineData("Appr_MenuMode", 2)]
        [InlineData("Appr_SidebarPosition", 2)]
        [InlineData("Appr_AppLanguage", 2)]
        public void SearchSettingsRoutesToExistingLocalizedTabAndAnchor(string key, int index)
        {
            var row = Assert.Single(MainWindow.BuildSearchIndex().Where(r => r.SettingKey == key));
            Assert.Equal("AppearanceSettings:" + index, row.Leaf.Action.DestinationKey);
            Assert.Null(row.Leaf.Action.NavigateTag);
            // Verify the exact translated control belongs to the intended tab
            // without opening settings, triggering native scans or writing preferences.
            var dir = new System.IO.DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir.FullName, "OptimizerWpf", "Views", "AppearanceSettingsWindow.xaml")))
                dir = dir.Parent;
            Assert.NotNull(dir);
            var xml = System.Xml.Linq.XDocument.Load(System.IO.Path.Combine(dir!.FullName, "OptimizerWpf", "Views", "AppearanceSettingsWindow.xaml"));
            var ns = System.Xml.Linq.XNamespace.Get("http://schemas.microsoft.com/winfx/2006/xaml/presentation");
            var tab = xml.Descendants(ns + "TabItem").ElementAt(index);
            var matches = tab.Descendants().Where(e => e.Attributes().Any(a =>
                (a.Name.LocalName == "Text" || a.Name.LocalName == "Content") && a.Value == "{tr:Tr " + key + "}"));
            Assert.Single(matches);
        }

        [Theory]
        [InlineData("Health_RegistryCleaner")]
        [InlineData("Health_ScanRegistry")]
        [InlineData("Health_RegBackupHistory")]
        public void RegistryCleanerIsOnlyInCleanupAndSearchFollowsIt(string key)
        {
            RunSta(() =>
            {
                var row = Assert.Single(MainWindow.BuildSearchIndex().Where(r => r.SettingKey == key));
                Assert.Equal("Health#2", row.Leaf.Action.NavigateTag);
                Assert.NotNull(MainWindow.FindSearchAnchor(new CompositeTabView("Health", 2), key, visibleOnly: false));
                Assert.Null(MainWindow.FindSearchAnchor(new CompositeTabView("Health", 0), key, visibleOnly: false));
            });
        }

        [Theory]
        [InlineData("Health", 2, "System_Storage")]
        [InlineData("Health", 3, "System_Startup")]
        [InlineData("Network", 0, "Network_Defender")]
        [InlineData("System", 1, "System_RestorePoints")]
        [InlineData("System", 0, "Sys_OsTitle")]
        public void AttentionDestinationsExistOnTheRealPage(string tag, int page, string key)
        {
            RunSta(() =>
            {
                Assert.NotNull(MainWindow.FindSearchAnchor(new CompositeTabView(tag, page), key, visibleOnly: false));
            });
        }

        [Fact]
        public void SearchHomeSecurityResolvesRegularHomeAndRepairUsesExplicitPage()
        {
            RunSta(() =>
            {
                var row = Assert.Single(MainWindow.BuildSearchIndex().Where(r => r.SettingKey == "Home_SecurityTitle"));
                Assert.True(MainWindow.IsSearchRowAvailable(row, false));
                Assert.False(MainWindow.IsSearchRowAvailable(row, true));
                Assert.NotNull(MainWindow.FindSearchAnchor(new HomeView(), "Home_SecurityTitle", visibleOnly: false));
                Assert.Equal("Health#0", Assert.Single(MainWindow.BuildSearchIndex().Where(r => r.SettingKey == "Health_Tools")).Leaf.Action.NavigateTag);
            });
        }


        [Theory]
        [InlineData("Home", "Home", 0)]
        [InlineData("Health#3", "Health", 3)]
        [InlineData("Optimization", "Health", 1)]
        [InlineData("Optimization#2", "Health", 3)]
        [InlineData("Advanced#1", "System", 1)]
        [InlineData("System#2", "System", 1)]
        [InlineData("Bloatware#2", "Bloatware", 1)]
        [InlineData("GamesMedia#1", "System", 0)]
        [InlineData("Tweaks#0", "Tweaks", 0)]
        public void NavigationPreservesCurrentAndLegacyDestinations(string spec, string tag, int page)
        {
            Assert.True(TabLayout.TryResolveNavigation(spec, out var actualTag, out var actualPage));
            Assert.Equal(tag, actualTag);
            Assert.Equal(page, actualPage);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("Unknown")]
        [InlineData("Home#1")]
        [InlineData("Health#-1")]
        [InlineData("Health#4")]
        [InlineData("Health#")]
        [InlineData("Health#0#1")]
        [InlineData("Health# 1")]
        [InlineData("Health#2147483648")]
        [InlineData("Optimization#3")]
        public void MalformedRoutesAreNotSilentlyRedirected(string? route)
        {
            Assert.False(TabLayout.TryResolveNavigation(route, out _, out _));
            if (route != null)
            {
                var row = new SearchResultRow("", "Invalid", "", new MenuLeaf("", "Invalid", new MenuAction(route, null)));
                Assert.False(MainWindow.IsSearchDestination(row));
            }
        }

        [Fact]
        public void NumericShortcutsAndMenuDestinationsResolveToExistingPages()
        {
            for (int digit = 1; digit <= 9; digit++)
            {
                var route = NavItems.ShortcutDestination(digit);
                Assert.True(TabLayout.TryResolveNavigation(route, out _, out _));
                Assert.Equal(route, MainWindow.ShortcutDestination((System.Windows.Input.Key)((int)System.Windows.Input.Key.D0 + digit)));
                Assert.Equal(route, MainWindow.ShortcutDestination((System.Windows.Input.Key)((int)System.Windows.Input.Key.NumPad0 + digit)));
            }
            foreach (var tab in NavItems.All)
                Assert.True(TabLayout.TryResolveNavigation(tab.Tag, out _, out _));
            foreach (var row in MainWindow.BuildSearchIndex().Where(row => row.Leaf.Action.NavigateTag != null))
                Assert.True(TabLayout.TryResolveNavigation(row.Leaf.Action.NavigateTag, out _, out _));
        }

        [Fact]
        public void PageRevisionChangesOnReturnButNotOnSamePageSelection()
        {
            RunSta(() =>
            {
                var view = new CompositeTabView("Health", 0);
                Assert.Equal(0, view.CurrentPage);
                var first = view.PageRevision;
                view.SelectPage(0);
                Assert.Equal(first, view.PageRevision);
                view.SelectPage(2);
                Assert.Equal(2, view.CurrentPage);
                Assert.True(view.PageRevision > first);
                view.SelectPage(0);
                Assert.Equal(0, view.CurrentPage);
                Assert.Equal(first + 2, view.PageRevision);
            });
        }


        [Fact]
        public void NavigationHistoryReplaysCanonicalRoutesWithoutAppendingAndTruncatesForwardBranch()
        {
            var history = new NavigationHistory();
            history.Record("Home");
            history.Record("Optimization#1");
            history.Record("Health#2");
            history.Record("System#1");
            Assert.Equal(3, history.Count);
            Assert.True(history.TryMove(-1, route => { history.Record(route); return route == "Health#2"; }));
            Assert.Equal("Health#2", history.Current);
            Assert.True(history.TryMove(1, route => route == "System#1"));
            Assert.True(history.TryMove(-1, _ => true));
            history.Record("Network#1");
            Assert.False(history.TryMove(1, _ => true));
            Assert.Equal("Network#1", history.Current);
            Assert.Equal(3, history.Count);
        }

        [Fact]
        public void FailedHistoryReplayLeavesCursorUnchanged()
        {
            var history = new NavigationHistory();
            history.Record("Home");
            history.Record("Health#1");
            Assert.False(history.TryMove(-1, _ => false));
            Assert.Equal("Health#1", history.Current);
            Assert.False(history.TryMove(0, _ => true));
            Assert.True(history.TryMove(-1, _ => true));
            Assert.Equal("Home#0", history.Current);
        }

        [Fact]
        public void NavigationHistoryIsBoundedAndIgnoresInvalidRoutes()
        {
            var history = new NavigationHistory();
            for (int i = 0; i < 80; i++) history.Record(i % 2 == 0 ? "Home" : "Health#1");
            history.Record("Health#999");
            Assert.Equal(32, history.Count);
            int back = 0;
            while (history.TryMove(-1, _ => true)) back++;
            Assert.Equal(31, back);
        }

        [Fact]
        public void CompositePageChangesPublishOnlyCommittedTransitions()
        {
            RunSta(() =>
            {
                var view = new CompositeTabView("Health", 0);
                var seen = new List<int>();
                view.PageChanged += () => seen.Add(view.CurrentPage);
                view.SelectPage(0);
                view.SelectPage(2);
                view.SelectPage(2);
                view.SelectPage(0);
                Assert.Equal(new[] { 2, 0 }, seen);
            });
        }

        [Fact]
        public void HomeImmutableHealthAndSecurityRowsUseOneTimeBindingsAndFrozenBrushes()
        {
            RunSta(() =>
            {
                var source = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Colors.Green);
                var health = new HealthIssueRow("fixture", source);
                Assert.True(health.DotColor.IsFrozen);
                Assert.False(source.IsFrozen);
                Assert.NotSame(source, health.DotColor);
                Assert.Equal(source.Color, Assert.IsType<System.Windows.Media.SolidColorBrush>(health.DotColor).Color);
                source.Color = System.Windows.Media.Colors.Red;
                Assert.Equal(System.Windows.Media.Colors.Green, Assert.IsType<System.Windows.Media.SolidColorBrush>(health.DotColor).Color);
                var security = new SecurityRowVm(new OptimizerWpf.Services.SecurityItem("fixture", "label",
                    OptimizerWpf.Services.SecurityLevel.Good, "detail"));
                Assert.True(security.Dot.IsFrozen);

                var home = new HomeView();
                foreach (var (name, keys) in new[]
                {
                    ("ListHealthIssues", new[] { "DotColor", "Title" }),
                    ("ListSecurity", new[] { "Dot", "Label", "Detail" })
                })
                {
                    var items = Assert.IsType<ItemsControl>(home.FindName(name));
                    var template = items.ItemTemplate.LoadContent();
                    // Security rows now use a decorative Border for spacing and contrast.
                    // Keep the exact immutable binding checks on the content grid.
                    var grid = name == "ListSecurity"
                        ? Assert.IsType<Grid>(Assert.IsType<Border>(template).Child)
                        : Assert.IsType<Grid>(template);
                    var bindings = grid.Children.Cast<UIElement>().Select(child => child switch
                    {
                        System.Windows.Shapes.Ellipse ellipse => System.Windows.Data.BindingOperations.GetBinding(ellipse, System.Windows.Shapes.Shape.FillProperty),
                        TextBlock text => System.Windows.Data.BindingOperations.GetBinding(text, TextBlock.TextProperty),
                        _ => null
                    }).Where(binding => binding != null).ToArray();
                    Assert.Equal(keys.Length, bindings.Length);
                    Assert.Equal(keys.OrderBy(x => x), bindings.Select(b => b!.Path.Path).OrderBy(x => x));
                    Assert.All(bindings, b => Assert.Equal(System.Windows.Data.BindingMode.OneTime, b!.Mode));
                }
            });
        }

        [Fact]
        public void HeroHomeHealthAndMonitoringResolveWithoutInventingMissingCards()
        {
            RunSta(() =>
            {
                var home = new PcManagerHomeView();
                Assert.Equal("TxtScore", MainWindow.FindSearchAnchor(home, "Home_HealthScore", visibleOnly: false)?.Name);
                var monitoring = Assert.IsType<TextBlock>(MainWindow.FindSearchAnchor(home, "Home_PerfMonitoring", visibleOnly: false));
                var binding = System.Windows.Data.BindingOperations.GetBinding(monitoring, TextBlock.TextProperty);
                Assert.Equal("[Home_PerfMonitoring]", binding?.Path.Path);
                var row = new SearchResultRow("", "Monitoring", "Home",
                    new MenuLeaf("", "Monitoring", new MenuAction("Home", null))) { SettingKey = "Home_PerfMonitoring" };
                Assert.True(MainWindow.IsSearchRowAvailable(row, false));
                Assert.True(MainWindow.IsSearchRowAvailable(row, true));
                Assert.True(MainWindow.IsSearchRowAvailable(row with { SettingKey = "Home_HealthScore" }, true));
                foreach (var absent in new[] { "Home_Pinned", "Home_UpdatesTitle", "Home_SecurityTitle", "Home_DiskAnalysis", "Home_RecentActivity" })
                {
                    Assert.Null(MainWindow.FindSearchAnchor(home, absent, visibleOnly: false));
                    Assert.False(MainWindow.IsSearchRowAvailable(row with { SettingKey = absent }, true));
                    Assert.True(MainWindow.IsSearchRowAvailable(row with { SettingKey = absent }, false));
                }
            });
        }

        [Fact]
        public void CompositeConstructionInstantiatesOnlyRequestedNestedCards()
        {
            RunSta(() =>
            {
                var repair = TabLayout.CreateView("Health", deferNestedCards: true);
                var root = TabLayout.RootPanel(repair)!;
                Assert.Equal(2, root.Children.OfType<DeferredSectionCard>().Count());
                Assert.Empty(root.Children.OfType<RecoveryCards>());
                Assert.Empty(root.Children.OfType<ReportsCard>());
                Assert.True(TabLayout.ApplySections(repair, "Health", new HashSet<string> { "Repair" }));
                Assert.Empty(root.Children.OfType<DeferredSectionCard>());
                Assert.Empty(root.Children.OfType<RecoveryCards>());
                Assert.Empty(root.Children.OfType<ReportsCard>());

                var tools = TabLayout.CreateView("Health", deferNestedCards: true);
                Assert.True(TabLayout.ApplySections(tools, "Health", new HashSet<string> { "Reports", "Backups" }));
                var toolRoot = TabLayout.RootPanel(tools)!;
                Assert.Single(toolRoot.Children.OfType<ReportsCard>());
                var recovery = Assert.Single(toolRoot.Children.OfType<RecoveryCards>());
                Assert.Equal(3, TabLayout.RootPanel(recovery)!.Children.Count);

                var advanced = TabLayout.CreateView("Advanced", deferNestedCards: true);
                Assert.Single(TabLayout.RootPanel(advanced)!.Children.OfType<DeferredSectionCard>());
                Assert.True(TabLayout.ApplySections(advanced, "Advanced", new HashSet<string> { "Benchmark" }));
                var power = Assert.Single(TabLayout.RootPanel(advanced)!.Children.OfType<PowerToolsCards>());
                var benchmarkCards = TabLayout.RootPanel(power)!.Children;
                Assert.Equal(5, benchmarkCards.Count);
                foreach (var key in new[] { "Page_Title", "System_Benchmark", "CpuBench_Title", "GpuBench_Title", "FrameProbe_Title" })
                    Assert.NotNull(MainWindow.FindSearchAnchor(power, key, visibleOnly: false));
                Assert.Null(MainWindow.FindSearchAnchor(power, "System_Startup", visibleOnly: false));
                Assert.Null(MainWindow.FindSearchAnchor(power, "FolderLock_Title", visibleOnly: false));
                Assert.Empty(TabLayout.RootPanel(advanced)!.Children.OfType<DeferredSectionCard>());
            });
        }

        [Fact]
        public void FullViewConstructionKeepsOriginalNestedControlsAndMalformedMarkerFailsClosed()
        {
            RunSta(() =>
            {
                var health = new HealthView();
                var root = TabLayout.RootPanel(health)!;
                Assert.Single(root.Children.OfType<RecoveryCards>());
                Assert.Single(root.Children.OfType<ReportsCard>());
                Assert.Empty(root.Children.OfType<DeferredSectionCard>());
                var advanced = new AdvancedView();
                Assert.Single(TabLayout.RootPanel(advanced)!.Children.OfType<PowerToolsCards>());

                var bad = TabLayout.CreateView("Health", deferNestedCards: true);
                var panel = TabLayout.RootPanel(bad)!;
                panel.Children.OfType<DeferredSectionCard>().First().CardKey = "unexpected";
                var original = panel.Children.Cast<UIElement>().ToArray();
                Assert.False(TabLayout.ApplySections(bad, "Health", new HashSet<string> { "Repair" }));
                Assert.Equal(original, panel.Children.Cast<UIElement>().ToArray());
            });
        }


        [Fact]
        public void TrayShellDefersHomeAndAllowsExplicitRouteBeforeShowing()
        {
            RunSta(() =>
            {
                var window = new MainWindow(deferInitialPage: true);
                // The normal close handler hides to tray. This test owns the
                // otherwise unshown window and must release its subscriptions.
                window.Closing += (_, e) => e.Cancel = false;
                try
                {
                    var host = Assert.IsType<ContentControl>(window.FindName("ContentHost"));
                    Assert.Null(host.Content);
                    window.SelectTab("System#1");
                    var page = Assert.IsType<CompositeTabView>(host.Content);
                    Assert.Equal("System", page.TabTag);
                    Assert.Equal(1, page.CurrentPage);
                }
                finally { window.Close(); }
            });
        }

        [Fact]
        public void LargeBoundedListsReuseVirtualizedContainers()
        {
            RunSta(() =>
            {
                var apps = new BloatwareView();
                var system = new SystemView();
                foreach (var list in new[] {
                    Assert.IsType<ListBox>(apps.FindName("ListAllFeatures")),
                    Assert.IsType<ListBox>(apps.FindName("ListInstalledApps")),
                    Assert.IsType<ListBox>(system.FindName("ListStorageResults")) })
                {
                    Assert.True(VirtualizingPanel.GetIsVirtualizing(list));
                    Assert.Equal(VirtualizationMode.Recycling, VirtualizingPanel.GetVirtualizationMode(list));
                    Assert.True(ScrollViewer.GetCanContentScroll(list));
                }
            });
        }

    }
}
