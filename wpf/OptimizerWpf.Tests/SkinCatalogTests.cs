using System.Linq;
using OptimizerWpf;

namespace OptimizerWpf.Tests;

// Χρειάζεται WPF (System.Windows.Media.Color στο ThemeCatalog) - τρέχει μόνο σε Windows.
public class SkinCatalogTests
{
    [Fact]
    public void EverySkinHasUniqueNameAndAMatchingThemePair()
    {
        Assert.Equal(SkinCatalog.All.Count, SkinCatalog.All.Select(s => s.ThemeName).Distinct().Count());
        foreach (var skin in SkinCatalog.All)
            Assert.Contains(ThemeCatalog.AllIncludingSkins, p => p.DisplayName == skin.ThemeName);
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
                ("AccentSurfaceTextBrush", System.Windows.Media.Colors.White, palette.Accent)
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
    public void WindowsAccent_FallsBackToDefaultBlue()
    {
        var c = ThemeCatalog.AccentFromDwm(null);
        Assert.Equal(((byte)0, (byte)120, (byte)212), (c.R, c.G, c.B));
    }
}
