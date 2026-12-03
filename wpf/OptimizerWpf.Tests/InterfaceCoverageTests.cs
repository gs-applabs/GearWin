using System.IO;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public class InterfaceCoverageTests
{
    private static string AppRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "OptimizerWpf", "Views"))) dir = dir.Parent;
        return Path.Combine(dir!.FullName, "OptimizerWpf");
    }

    private static IEnumerable<string> Xaml() => Directory.EnumerateFiles(AppRoot(), "*.xaml", SearchOption.AllDirectories)
        .Where(file =>
        {
            var relative = Path.GetRelativePath(AppRoot(), file).Replace('\\', '/');
            return !relative.StartsWith("bin/") && !relative.StartsWith("obj/");
        });

    // G07: theme, corners and right-to-left layout are applied through one attach call.
    [Fact]
    public void EveryWindowFollowsThemeAndReadingDirection()
    {
        // Main window and dashboard attach through their themed background; the splash is a fixed brand image.
        var throughBackground = new[] { "MainWindow.xaml", "DashboardPreviewWindow.xaml" };
        var fixedArtwork = new[] { "SplashWindow.xaml" };
        var missing = new List<string>();
        foreach (var file in Xaml())
        {
            var root = XDocument.Load(file).Root!;
            if (!root.Name.LocalName.EndsWith("Window", StringComparison.Ordinal)) continue;
            var name = Path.GetFileName(file);
            if (fixedArtwork.Contains(name)) continue;
            var code = File.ReadAllText(file + ".cs");
            bool attached = code.Contains("ThemeManager.AttachWindow(this)") ||
                throughBackground.Contains(name) &&
                (code.Contains("AttachBackground") || File.ReadAllText(file).Contains("ThemedBackgroundControl"));
            if (!attached) missing.Add(name);
        }
        Assert.True(missing.Count == 0, string.Join(", ", missing));
    }

    // G07: a control showing only a glyph needs a spoken or hover name.
    [Fact]
    public void GlyphOnlyButtonsAreNamed()
    {
        var unnamed = new List<string>();
        foreach (var file in Xaml())
            foreach (var element in XDocument.Load(file).Descendants())
            {
                if (element.Name.LocalName is not ("Button" or "ToggleButton")) continue;
                var content = (string?)element.Attribute("Content");
                if (content == null || content.StartsWith('{') || content.Any(char.IsLetter)) continue;
                bool named = element.Attributes().Any(a => a.Name.LocalName is "ToolTip" or "AutomationProperties.Name") ||
                    element.Elements().Any(e => e.Name.LocalName.EndsWith(".ToolTip", StringComparison.Ordinal)) ||
                    // Named controls receive their localized name from code.
                    element.Attributes().Any(a => a.Name.LocalName == "Name" &&
                        Regex.IsMatch(File.ReadAllText(file + ".cs"), $@"\b{a.Value}\b[^\n]*(?:ToolTip|SetName)|SetName\(\s*{a.Value}\b"));
                if (!named) unnamed.Add($"{Path.GetFileName(file)}: {content}");
            }
        Assert.True(unnamed.Count == 0, string.Join(Environment.NewLine, unnamed));
    }

    // G10: converting media lives in Opsis Media Suite; GearWin keeps the route to it.
    [Fact]
    public void MediaCardRoutesToTheSuiteThatContainsMediaSuite()
    {
        var media = XDocument.Load(Path.Combine(AppRoot(), "Views", "GamesMediaView.xaml"));
        Assert.Contains(media.Descendants(), e => (string?)e.Attribute("Click") == "BtnOpenFamily_Click" &&
            (string?)e.Attribute("Content") == "{tr:Tr Media_MovedOpen}");
        Assert.Contains(SuiteCatalogService.LoadEmbedded().Apps, app => app.Id == "mediasuite");
    }
}
