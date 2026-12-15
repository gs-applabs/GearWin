using System.Linq;
using OptimizerWpf;

namespace OptimizerWpf.Tests;

// Χρειάζεται WPF (System.Windows.Media.Color στο ThemeCatalog) - τρέχει μόνο σε Windows.
public class SkinCatalogTests
{
    [Fact]
    public void FirstRunUsesWindowsSettingsSkinButExistingPreferencesStayIntact()
    {
        var fresh = OptimizerWpf.Services.AppSettingsService.CreateFirstRunSettings("el");
        Assert.Equal(ThemeCatalog.Windows11Settings.DisplayName, fresh.ThemeName);
        Assert.Equal(SkinNav.WideRail, SkinCatalog.For(fresh.ThemeName)!.Nav);
        Assert.False(SkinCatalog.For(fresh.ThemeName)!.HeroHome);
        Assert.Equal("el", fresh.Language);
        var defaults = new OptimizerWpf.Services.AppSettings();
        Assert.Equal(defaults.AutoRestorePointBeforeRiskyActions, fresh.AutoRestorePointBeforeRiskyActions);
        Assert.Equal(defaults.AutoInstallDrivers, fresh.AutoInstallDrivers);
        Assert.Equal(defaults.ScheduledMaintenanceEnabled, fresh.ScheduledMaintenanceEnabled);
        Assert.Equal(defaults.ShareAppearanceWithMotionDesk, fresh.ShareAppearanceWithMotionDesk);
        Assert.Equal(defaults.LastNonPcManagerTheme, fresh.LastNonPcManagerTheme);
        Assert.Equal(defaults.IsDarkMode, fresh.IsDarkMode);
        var older = OptimizerWpf.Services.AppSettingsService.ParseSettings("{\"Language\":\"en\"}");
        Assert.Equal(ThemeCatalog.Windows11Fluent.DisplayName, older.ThemeName);
        foreach (var pair in ThemeCatalog.AllIncludingSkins)
        {
            foreach (bool dark in new[] { true, false })
            {
                var saved = new OptimizerWpf.Services.AppSettings { ThemeName = pair.DisplayName, IsDarkMode = dark, Language = "en" };
                var loaded = OptimizerWpf.Services.AppSettingsService.ParseSettings(System.Text.Json.JsonSerializer.Serialize(saved));
                Assert.Equal(saved.ThemeName, loaded.ThemeName);
                Assert.Equal(dark, loaded.IsDarkMode);
            }
        }
    }

    [Fact]
    public void CommandPaletteEmptyStateUsesOnlyCanonicalNavigationAndRejectsUnknownRoutes()
    {
        var items = NavItems.All;
        var invalid = items[0] with { Tag = "InvalidRoute#999" };
        var rows = MainWindow.CommandPaletteNavigation(items.Concat(items).Append(invalid));
        Assert.Equal(items.Count, rows.Count);
        Assert.Equal(items.Select(i => i.Tag), rows.Select(r => r.Leaf.Action.NavigateTag));
        Assert.All(rows, row =>
        {
            Assert.True(MainWindow.IsSearchDestination(row));
            Assert.Null(row.Leaf.Action.DestinationKey);
        });
        Assert.Empty(MainWindow.FindSearchResults(rows, ""));
    }

    [Fact]
    public void RecentCommandRoutesReuseBoundedHistoryAndCanonicalDeduplication()
    {
        var history = new NavigationHistory();
        history.Record("Health#2");
        history.Record("Network#1");
        history.Record("Health#2");
        history.Record("invalid");
        Assert.Equal(new[] { "Health#2", "Network#1" }, history.RecentRoutes());
        var rows = MainWindow.CommandPaletteNavigation(NavItems.All, history.RecentRoutes());
        Assert.Equal("Health#2", rows[0].Leaf.Action.NavigateTag);
        Assert.Equal("Network#1", rows[1].Leaf.Action.NavigateTag);
        Assert.All(rows, row => Assert.True(MainWindow.IsSearchDestination(row)));
        Assert.True(rows.Count <= 12);
        Assert.True(history.TryMove(-1, _ => true));
        Assert.Equal("Network#1", history.RecentRoutes()[0]);
    }

    [Fact]
    public void SearchAliasesUseExistingGreekAndEnglishCatalogWithoutChangingLabels()
    {
        var row = MainWindow.CommandPaletteNavigation(NavItems.All,
            new[] { "Health#2" })[0];
        var catalog = OptimizerWpf.Services.LanguageService.AllTranslations;
        var en = catalog["en"]["Sub_Cleanup"];
        var el = catalog["el"]["Sub_Cleanup"];
        var enriched = row with { Keywords = MainWindow.SearchCatalogKeywords(row) };
        Assert.Contains(en, enriched.Keywords);
        Assert.Contains(el, enriched.Keywords);
        Assert.Equal(row.Label, enriched.Label);
        Assert.Single(MainWindow.FindSearchResults(new[] { enriched }, en));
        Assert.Single(MainWindow.FindSearchResults(new[] { enriched }, el));
    }

    [Theory]
    [InlineData("performance", "Health#1")]
    [InlineData("startup", "Health#3")]
    [InlineData("network", "Network#1")]
    [InlineData("updates", "Bloatware#0")]
    [InlineData("storage", "Health#2")]
    [InlineData("devices", "System#0")]
    public void DiagnosticEntryUsesOnlyExistingRoutes(string symptom, string expected)
    {
        var route = OptimizerWpf.Views.HealthView.DiagnosticRoute(symptom);
        Assert.Equal(expected, route);
        Assert.True(TabLayout.TryResolveNavigation(route, out _, out _));
        Assert.Null(OptimizerWpf.Views.HealthView.DiagnosticRoute("automatic-repair"));
    }

    [Fact]
    public void DashboardOrderIsPerSkinCanonicalAndPreservesNewDefaultActions()
    {
        foreach (var skin in SkinCatalog.All)
        {
            var defaults = SkinCatalog.QuickActions(skin.ThemeName);
            var saved = new[] { defaults[5].Route, defaults[5].Route, "Invalid#99", defaults[0].Route };
            var ordered = OptimizerWpf.Views.SkinQuickActions.OrderedActions(skin.ThemeName, saved);
            Assert.Equal(defaults[5], ordered[0]);
            Assert.Equal(defaults[0], ordered[1]);
            Assert.Equal(defaults.Count, ordered.Count);
            Assert.Equal(defaults.Select(x => x.Route).OrderBy(x => x), ordered.Select(x => x.Route).OrderBy(x => x));
            Assert.Equal(defaults, OptimizerWpf.Views.SkinQuickActions.OrderedActions(skin.ThemeName, null));
            var settings = new OptimizerWpf.Services.AppSettings();
            settings.SkinQuickActionOrder[skin.ThemeName] = saved.ToList();
            var restored = OptimizerWpf.Services.AppSettingsService.ParseSettings(System.Text.Json.JsonSerializer.Serialize(settings));
            Assert.Equal(saved, restored.SkinQuickActionOrder[skin.ThemeName]);
        }
    }

    [Fact]
    public void HiddenShortcutsAreBoundedCanonicalPersistedAndRestorable()
    {
        foreach (var skin in SkinCatalog.All)
        {
            var routes = SkinCatalog.QuickActions(skin.ThemeName).Select(x => x.Route).ToArray();
            var hidden = OptimizerWpf.Views.SkinQuickActions.NormalizeHidden(skin.ThemeName,
                new[] { "Invalid#99", routes[0] }.Concat(routes));
            Assert.Equal(routes.Length - 1, hidden.Count);
            Assert.Equal(routes.Take(routes.Length - 1), hidden);
            Assert.Empty(OptimizerWpf.Views.SkinQuickActions.NormalizeHidden(skin.ThemeName, null));
            var settings = new OptimizerWpf.Services.AppSettings();
            settings.SkinQuickActionHidden[skin.ThemeName] = hidden.ToList();
            var restored = OptimizerWpf.Services.AppSettingsService.ParseSettings(System.Text.Json.JsonSerializer.Serialize(settings));
            Assert.Equal(hidden, restored.SkinQuickActionHidden[skin.ThemeName]);
        }
        foreach (var language in OptimizerWpf.Services.LanguageService.AllTranslations.Values)
        {
            Assert.True(language.ContainsKey("Home_QuickHide"));
            Assert.True(language.ContainsKey("Home_QuickRestore"));
        }
    }

    [Fact]
    public void EverySkinHasUniqueNameAndAMatchingThemePair()
    {
        Assert.Equal(SkinCatalog.All.Count, SkinCatalog.All.Select(s => s.ThemeName).Distinct().Count());
        foreach (var skin in SkinCatalog.All)
            Assert.Contains(ThemeCatalog.AllIncludingSkins, p => p.DisplayName == skin.ThemeName);
    }

    [Fact]
    public void EverySkinHasDistinctCanonicalQuickActionsWithLocalizedLabels()
    {
        var signatures = new System.Collections.Generic.HashSet<string>();
        foreach (var skin in SkinCatalog.All)
        {
            var actions = SkinCatalog.QuickActions(skin.ThemeName);
            Assert.Equal(6, actions.Count);
            Assert.Equal(actions.Count, actions.Select(a => a.Route).Distinct().Count());
            Assert.True(signatures.Add(string.Join("|", actions.Select(a => a.Route))));
            foreach (var action in actions)
            {
                Assert.True(TabLayout.TryResolveNavigation(action.Route, out var tag, out var page));
                Assert.Equal(action.Route, tag + "#" + page);
                foreach (var language in OptimizerWpf.Services.LanguageService.AllTranslations.Values)
                {
                    Assert.True(language.ContainsKey(action.TitleKey), action.TitleKey);
                    if (action.DetailKey != null) Assert.True(language.ContainsKey(action.DetailKey), action.DetailKey);
                }
            }
        }
        Assert.Empty(SkinCatalog.QuickActions(null));
        Assert.Empty(SkinCatalog.QuickActions("Matrix"));
    }

    [Theory]
    [InlineData(320, 1)]
    [InlineData(500, 2)]
    [InlineData(800, 3)]
    public void QuickActionGridAdaptsToAvailableWidth(double width, int expected)
        => Assert.Equal(expected, OptimizerWpf.Views.SkinQuickActions.ColumnsFor(width));

    [Theory]
    [InlineData(320, "Office Ribbon", 1)]
    [InlineData(800, "Windows Classic", 2)]
    [InlineData(800, "Windows 11 Settings", 2)]
    [InlineData(800, "Gaming Hub", 3)]
    [InlineData(1200, "Office Ribbon", 6)]
    public void SkinSpecificQuickActionColumns(double width, string theme, int expected)
        => Assert.Equal(expected, OptimizerWpf.Views.SkinQuickActions.ColumnsFor(width, theme));

    [Theory]
    [InlineData(599, true)]
    [InlineData(600, false)]
    [InlineData(900, false)]
    public void HeroLayoutAdaptsToNarrowContent(double width, bool expected)
        => Assert.Equal(expected, OptimizerWpf.Views.PcManagerHomeView.UseCompactHero(width));

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void LocalSkinTokensAreDistinctReadableAndResetForPlainThemes(bool dark)
    {
        var resources = new System.Windows.ResourceDictionary();
        var signatures = new System.Collections.Generic.HashSet<SkinPresentation>();
        foreach (var skin in SkinCatalog.All)
        {
            var pair = ThemeCatalog.AllIncludingSkins.Single(p => p.DisplayName == skin.ThemeName);
            var palette = pair.Get(dark);
            var profile = SkinCatalog.Presentation(skin.ThemeName);
            Assert.True(signatures.Add(profile));
            ThemeManager.ApplySkinPresentationResources(resources, palette, skin);
            Assert.Equal(new System.Windows.Thickness(profile.CardPadding), resources["GearWinCardPadding"]);
            Assert.Equal(profile.GlyphSize, resources["GearWinQuickGlyphSize"]);
            Assert.Equal(new System.Windows.Thickness(4, profile.MenuY, 4, profile.MenuY), resources["GearWinMenuItemMargin"]);
            Assert.Equal(new System.Windows.Thickness(profile.MenuX, profile.MenuY, profile.MenuX, profile.MenuY), resources["GearWinMenuPadding"]);
            var brush = Assert.IsType<System.Windows.Media.SolidColorBrush>(resources["GearWinHeaderGlyphBrush"]);
            Assert.True(brush.IsFrozen);
            Assert.True(OpsisThemeBridge.ContrastRatio(brush.Color, palette.CardBg) >= 4.5);
            Assert.All(SkinCatalog.QuickActions(skin.ThemeName), action =>
                Assert.True(System.Enum.IsDefined(SkinCatalog.ActionGlyph(action.Route, action.TitleKey))));
        }
        var normal = ThemeCatalog.Windows11Fluent.Get(dark);
        ThemeManager.ApplySkinPresentationResources(resources, normal, null);
        Assert.Equal(new System.Windows.Thickness(16), resources["GearWinCardPadding"]);
        Assert.Equal(new System.Windows.Thickness(14,8,14,8), resources["GearWinButtonPadding"]);
        Assert.Equal(new System.Windows.Thickness(4,6,4,6), resources["GearWinMenuItemMargin"]);
        Assert.Equal(normal.Accent, Assert.IsType<System.Windows.Media.SolidColorBrush>(resources["GearWinHeaderGlyphBrush"]).Color);
    }

    [Fact]
    public void SkinsAreNotListedAsPlainThemes()
    {
        foreach (var skin in SkinCatalog.All)
            Assert.DoesNotContain(ThemeCatalog.All, p => p.DisplayName == skin.ThemeName);
    }

    [Fact]
    public void NavigationLayoutsMatchTheDesign()
    {
        Assert.Equal(SkinNav.WideRail, SkinCatalog.For("Microsoft PC Manager")!.Nav);
        Assert.True(SkinCatalog.For("Microsoft PC Manager")!.HeroHome);
        Assert.Equal(SkinNav.Tabs, SkinCatalog.For("Windows Classic")!.Nav);
        Assert.True(SkinCatalog.For("Windows Classic")!.ShowMenuBar);
        Assert.Equal(SkinNav.CompactRail, SkinCatalog.For("Gaming Hub")!.Nav);
        Assert.True(SkinCatalog.For("Office Ribbon")!.ShowMenuBar);
        Assert.Equal(SkinNav.Tabs, SkinCatalog.For("Office Ribbon")!.Nav);
        Assert.Null(SkinCatalog.For("Matrix"));
    }

    [Theory]
    [InlineData(0x00D47800, 0x00, 0x78, 0xD4)] // DWM AccentColor είναι ABGR: R=0x00 G=0x78 B=0xD4 (Windows μπλε)
    [InlineData(0x000000FF, 0xFF, 0x00, 0x00)]
    public void WindowsAccent_IsDecodedFromDwmAbgr(int abgr, int r, int g, int b)
    {
        var c = ThemeCatalog.AccentFromDwm(abgr);
        Assert.Equal(((byte)r, (byte)g, (byte)b), (c.R, c.G, c.B));
    }

    [Fact]
    public void CatalogContainsTwentyThemesAndFiveSkinsWithoutDuplicateNames()
    {
        Assert.Equal(20, ThemeCatalog.All.Count);
        Assert.Equal(5, SkinCatalog.All.Count);
        Assert.Equal(25, ThemeCatalog.AllIncludingSkins.Count);
        Assert.Equal(25, ThemeCatalog.AllIncludingSkins.Select(p => p.DisplayName).Distinct().Count());
        Assert.All(ThemeCatalog.AllIncludingSkins, p =>
        {
            Assert.NotEqual(p.Dark.MainBg, p.Light.MainBg);
            Assert.Same(p.Dark, p.Get(true));
            Assert.Same(p.Light, p.Get(false));
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void EveryStatusPaletteIsReadableWithoutChangingAlreadyValidColors(bool dark)
    {
        foreach (var pair in ThemeCatalog.AllIncludingSkins)
        {
            var palette = pair.Get(dark);
            var actual = OpsisThemeBridge.ReadableStatusText(palette);
            Assert.True(OpsisThemeBridge.ContrastRatio(actual, palette.CardBg) >= 4.5,
                pair.DisplayName + " status contrast");
            if (OpsisThemeBridge.ContrastRatio(palette.StatusText, palette.CardBg) >= 4.5)
                Assert.Equal(palette.StatusText, actual);
        }
    }

    [Fact]
    public void StatusContrastHandlesArbitraryWindowsAccent()
    {
        var palette = ThemeCatalog.Windows11Settings.Dark;
        for (int value = 0; value < 256; value += 5)
        {
            byte channel = (byte)value;
            var input = palette with
            {
                CardBg = System.Windows.Media.Color.FromRgb(channel, channel, channel),
                StatusText = System.Windows.Media.Color.FromRgb(channel, 120, 212)
            };
            Assert.True(OpsisThemeBridge.ContrastRatio(OpsisThemeBridge.ReadableStatusText(input), input.CardBg) >= 4.5);
        }
        Assert.Equal(21.0, OpsisThemeBridge.ContrastRatio(System.Windows.Media.Colors.Black, System.Windows.Media.Colors.White), 6);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SurfaceBrushesMatchActualControlBackgrounds(bool dark)
    {
        foreach (var pair in ThemeCatalog.AllIncludingSkins)
        {
            var palette = pair.Get(dark);
            var resources = new System.Windows.ResourceDictionary();
            ThemeManager.ApplySurfaceTextResources(resources, palette);
            foreach (var (key, preferred, background) in new[]
            {
                ("CardTitleTextBrush", palette.Text, palette.CardBg),
                ("ButtonSurfaceTextBrush", palette.Text, palette.BtnDefault),
                ("HoverSurfaceTextBrush", palette.Text, palette.BtnHover),
                ("SelectedSurfaceTextBrush", palette.Text, palette.TabSelect),
                ("AccentSurfaceTextBrush", System.Windows.Media.Colors.White, palette.Accent),
                ("WarningCardTextBrush", System.Windows.Media.Color.FromRgb(217, 119, 6), palette.CardBg),
                ("DangerCardTextBrush", System.Windows.Media.Color.FromRgb(229, 57, 53), palette.CardBg),
                ("DangerButtonTextBrush", System.Windows.Media.Color.FromRgb(229, 57, 53), palette.BtnDefault)
            })
            {
                var brush = Assert.IsType<System.Windows.Media.SolidColorBrush>(resources[key]);
                Assert.True(brush.IsFrozen);
                Assert.True(OpsisThemeBridge.ContrastRatio(brush.Color, background) >= 4.5,
                    pair.DisplayName + " " + key);
                if (OpsisThemeBridge.ContrastRatio(preferred, background) >= 4.5)
                    Assert.Equal(preferred, brush.Color);
            }
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SharedOpsisTokensFollowAllGearWinPalettesAndSkinRadii(bool dark)
    {
        foreach (var pair in ThemeCatalog.AllIncludingSkins)
        {
            var palette = pair.Get(dark);
            var resources = new System.Windows.ResourceDictionary();
            var skin = SkinCatalog.For(pair.DisplayName);
            OpsisThemeBridge.Apply(resources, palette, skin);
            Assert.Equal(palette.CardBg, Assert.IsType<System.Windows.Media.SolidColorBrush>(resources["OpsisSurfaceBrush"]).Color);
            Assert.Equal(palette.CardBorder, Assert.IsType<System.Windows.Media.SolidColorBrush>(resources["OpsisBorderBrush"]).Color);
            Assert.Equal(palette.Accent, Assert.IsType<System.Windows.Media.SolidColorBrush>(resources["OpsisAccentBrush"]).Color);
            Assert.Equal(new System.Windows.CornerRadius(skin?.CornerRadius ?? 10), resources["OpsisCardRadius"]);
            foreach (var (legacy, token) in new[]
            {
                ("MainBgBrush", "Background"), ("CardBgBrush", "Surface"),
                ("CardBorderBrush", "Border"), ("TextBrush", "Text"),
                ("SubTextBrush", "TextMuted"), ("AccentBrush", "Accent")
            })
            {
                Assert.Same(resources["Opsis" + token + "Brush"], resources[legacy]);
                Assert.True(Assert.IsType<System.Windows.Media.SolidColorBrush>(resources[legacy]).IsFrozen);
            }
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ThemeSelectionPersistsOnlyExplicitChoicesAcrossEveryPalette(bool dark)
    {
        foreach (var pair in ThemeCatalog.AllIncludingSkins)
        {
            var settings = new OptimizerWpf.Services.AppSettings
            {
                ThemeName = ThemeCatalog.Windows11Fluent.DisplayName, IsDarkMode = !dark,
                LastNonPcManagerTheme = ThemeCatalog.Matrix.DisplayName
            };
            Assert.False(ThemeManager.StoreThemeSelection(settings, pair, dark, true));
            Assert.Equal(ThemeCatalog.Windows11Fluent.DisplayName, settings.ThemeName);
            Assert.Equal(!dark, settings.IsDarkMode);
            Assert.Equal(ThemeCatalog.Matrix.DisplayName, settings.LastNonPcManagerTheme);
            Assert.True(ThemeManager.StoreThemeSelection(settings, pair, dark, false));
            Assert.Equal(pair.DisplayName, settings.ThemeName);
            Assert.Equal(dark, settings.IsDarkMode);
            Assert.Equal(SkinCatalog.IsSkin(pair.DisplayName) ? ThemeCatalog.Matrix.DisplayName : pair.DisplayName,
                settings.LastNonPcManagerTheme);
        }
    }

    [Fact]
    public void SharedDictionaryIsByteIdenticalToPinnedUpstreamAndRecoveryReusesAccentStyle()
    {
        var dir = new System.IO.DirectoryInfo(System.AppContext.BaseDirectory);
        while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir.FullName, "CHANGELOG.md"))) dir = dir.Parent;
        Assert.NotNull(dir);
        var root = System.IO.Path.Combine(dir!.FullName, "wpf", "OptimizerWpf");
        var bytes = System.IO.File.ReadAllBytes(System.IO.Path.Combine(root, "Themes", "OpsisUI6Midnight.xaml"));
        // Git blob identity, not a package-signature or security assertion.
        // Normalize checkout CRLF because Git stores the generated dictionary as LF.
        var lf = System.Text.Encoding.UTF8.GetBytes(System.Text.Encoding.UTF8.GetString(bytes).Replace("\r\n", "\n"));
        var prefix = System.Text.Encoding.ASCII.GetBytes("blob " + lf.Length + "\0");
        var blob = System.Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(prefix.Concat(lf).ToArray())).ToLowerInvariant();
        // Canonical OPSIS.UI 0.7.0 producer revision a8d5bedee2a9fd9cae7bb30525facb8d6ac95408.
        Assert.Equal("14c8d4e6e3cd6520f5504a1e616f37a734ade90f", blob);
        var recovery = System.IO.File.ReadAllText(System.IO.Path.Combine(root, "Views", "RecoveryCards.xaml"));
        Assert.DoesNotContain("RecoveryPrimaryButton", recovery);
        Assert.Contains("StaticResource AccentButtonStyle", recovery);
        var styles = System.IO.File.ReadAllText(System.IO.Path.Combine(root, "Themes", "Styles.xaml"));
        Assert.Contains("x:Key=\"AccentButtonStyle\" TargetType=\"Button\" BasedOn=\"{StaticResource FlatButtonStyle}\"", styles);
        Assert.Contains("DynamicResource OpsisAccentBrush", styles);
    }

    [Fact]
    public void CompactDashboardRoundTripsAndKeepsBoundedColumns()
    {
        var settings = new OptimizerWpf.Services.AppSettings();
        foreach (var skin in SkinCatalog.All) settings.SkinQuickActionCompact[skin.ThemeName] = true;
        var restored = OptimizerWpf.Services.AppSettingsService.ParseSettings(System.Text.Json.JsonSerializer.Serialize(settings));
        foreach (var skin in SkinCatalog.All)
        {
            Assert.True(restored.SkinQuickActionCompact[skin.ThemeName]);
            Assert.Equal(1, OptimizerWpf.Views.SkinQuickActions.ColumnsForDensity(300, skin.ThemeName, true));
            Assert.InRange(OptimizerWpf.Views.SkinQuickActions.ColumnsForDensity(1600, skin.ThemeName, true), 2, 6);
            Assert.Equal(OptimizerWpf.Views.SkinQuickActions.ColumnsFor(800, skin.ThemeName),
                OptimizerWpf.Views.SkinQuickActions.ColumnsForDensity(800, skin.ThemeName, false));
        }
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(false, true, false)]
    [InlineData(true, false, false)]
    [InlineData(true, true, true)]
    public void MotionRequiresBothSystemAndPerformancePermission(bool system, bool profile, bool expected)
        => Assert.Equal(expected, OptimizerWpf.Services.VisualMotion.Allows(system, profile));

    [Fact]
    public void TimelineFilterPreservesOnlyObservedMatchingEvents()
    {
        var now = System.DateTime.Now;
        var entries = new[] {
            new OptimizerWpf.Services.TimelineEntry(now, OptimizerWpf.Services.TimelineKind.AppCrash, "fixture-notepad.exe"),
            new OptimizerWpf.Services.TimelineEntry(now.AddHours(-1), OptimizerWpf.Services.TimelineKind.Install, "fixture-install"),
        };
        Assert.Equal(entries, OptimizerWpf.Views.HealthTimelineWindow.FilterEntries(entries, false, ""));
        Assert.Single(OptimizerWpf.Views.HealthTimelineWindow.FilterEntries(entries, true, ""));
        Assert.Equal(entries[0], Assert.Single(OptimizerWpf.Views.HealthTimelineWindow.FilterEntries(entries, false, "FIXTURE-NOTEPAD")));
        Assert.Empty(OptimizerWpf.Views.HealthTimelineWindow.FilterEntries(entries, true, "fixture-install"));
    }

    [Fact]
    public void VisualAdditionsHaveAllSupportedTranslations()
    {
        var translations = OptimizerWpf.Services.LanguageService.AllTranslations;
        foreach (var language in new[] { "el", "en", "de", "fr", "es", "ko", "zh", "it", "ru", "ja", "pt", "tr", "ar", "hi" })
            foreach (var key in new[] { "Home_QuickCompact", "Home_QuickResetLayout", "Timeline_ProblemsOnly", "Timeline_Incomplete" })
                Assert.False(string.IsNullOrWhiteSpace(translations[language][key]));
    }

    [Fact]
    public void WindowsAccent_FallsBackToDefaultBlue()
    {
        var c = ThemeCatalog.AccentFromDwm(null);
        Assert.Equal(((byte)0, (byte)120, (byte)212), (c.R, c.G, c.B));
    }
}
