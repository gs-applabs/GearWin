using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests
{
    public class LocalizationCoverageTests
    {
        private static string ViewsDir()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "OptimizerWpf", "Views"))) dir = dir.Parent;
            return dir == null ? throw new DirectoryNotFoundException("Views folder not found") : Path.Combine(dir.FullName, "OptimizerWpf");
        }

        [Fact]
        public void EveryTranslationKeyUsedInXamlExistsInAllLanguages()
        {
            var keys = new SortedSet<string>();
            foreach (var file in Directory.EnumerateFiles(ViewsDir(), "*.xaml", SearchOption.AllDirectories).Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar)))
                foreach (Match m in Regex.Matches(File.ReadAllText(file), @"\{(?:tr|local):Tr\s+([A-Za-z0-9_]+)\}"))
                    keys.Add(m.Groups[1].Value);
            Assert.True(keys.Count > 200, "XAML scan found too few keys: " + keys.Count);

            var missing = new List<string>();
            var sharedLegal = new HashSet<string> { "License_Gpl3Text", "License_MitText" };
            foreach (var (code, dictionary) in LanguageService.AllTranslations)
                foreach (var key in keys)
                    if (!sharedLegal.Contains(key) &&
                        (!dictionary.TryGetValue(key, out var value) || string.IsNullOrWhiteSpace(value)))
                        missing.Add($"{code}:{key}");
            Assert.True(missing.Count == 0, "Missing translations: " + string.Join(", ", missing.Take(40)));
        }


        [Fact]
        public void HelpInstructionsFollowTheLiveSevenTabLayout()
        {
            var ns = System.Xml.Linq.XNamespace.Get("http://schemas.microsoft.com/winfx/2006/xaml/presentation");
            var help = System.Xml.Linq.XDocument.Load(Path.Combine(ViewsDir(), "Views", "HelpWindow.xaml"));
            var main = System.Xml.Linq.XDocument.Load(Path.Combine(ViewsDir(), "MainWindow.xaml"));
            var instructions = help.Descendants(ns + "TabItem").Single(e => (string?)e.Attribute("Header") == "{tr:Tr Help_InstructionsTab}");
            var headings = instructions.Descendants(ns + "Grid").SelectMany(e => e.Elements(ns + "TextBlock"))
                .Where(e => (string?)e.Attribute("Style") == "{StaticResource CardTitleStyle}")
                .Select(e => (string?)e.Attribute("Text")).ToArray();
            var tabTags = main.Descendants(ns + "RadioButton")
                .Where(e => (string?)e.Attribute("Style") == "{StaticResource TabPillStyle}")
                .Select(e => (string?)e.Attribute("Tag")).Where(tag => tag != null).ToArray();
            var expected = tabTags.Select(tag => "{tr:Tr Tab" + tag + "}").ToArray();
            Assert.Equal(7, expected.Length);
            Assert.Equal(expected, headings.Where(x => expected.Contains(x)).ToArray());
            Assert.DoesNotContain("{tr:Tr TabOptimization}", headings);
            Assert.DoesNotContain("{tr:Tr TabAdvanced}", headings);
            var chips = instructions.Descendants(ns + "TextBlock")
                .Where(e => (string?)e.Attribute("FontWeight") == "SemiBold")
                .Select(e => (string?)e.Attribute("Text")).ToArray();
            foreach (var tag in TabLayout.CompositeTags)
                foreach (var page in TabLayout.SubPages(tag)!.Where(_ => TabLayout.SubPages(tag)!.Count > 1))
                    Assert.Contains("{tr:Tr " + page.TitleKey + "}", chips);
            Assert.DoesNotContain("{tr:Tr Sub_Drivers}", chips);
        }

        [Fact]
        public void RecommendationRowsExposeProductAndActionToAutomation()
        {
            var ns = System.Xml.Linq.XNamespace.Get("http://schemas.microsoft.com/winfx/2006/xaml/presentation");
            var document = System.Xml.Linq.XDocument.Load(Path.Combine(ViewsDir(), "Views", "BloatwareView.xaml"));
            var button = document.Descendants(ns + "Button").Single(e => (string?)e.Attribute("Click") == "BtnRecommendedToggle_Click");
            Assert.Equal("{Binding AccessibleActionName}", (string?)button.Attribute("AutomationProperties.Name"));
            var toggle = document.Descendants(ns + "ToggleButton").Single(e => (string?)e.Attribute("Click") == "ToggleAllFeature_Click");
            Assert.Equal("{Binding DisplayName}", (string?)toggle.Attribute("AutomationProperties.Name"));
            var row = new OptimizerWpf.Views.RecommendedAppRow(new RecommendedApp("Browsers", "Fixture product", "Fixture.Product"));
            var changes = new List<string?>();
            row.PropertyChanged += (_, e) => changes.Add(e.PropertyName);
            Assert.Contains("Fixture product", row.AccessibleActionName);
            Assert.StartsWith(LanguageService.T("Bloatware_VerifyState"), row.AccessibleActionName);
            row.InstalledState = true;
            Assert.StartsWith(LanguageService.T("Bloatware_Uninstall"), row.AccessibleActionName);
            Assert.Contains(nameof(row.AccessibleActionName), changes);
            row.InstalledState = false;
            Assert.StartsWith(LanguageService.T("Bloatware_Install"), row.AccessibleActionName);
        }

        [Fact]
        public void EveryRecommendedAppHasALogoSource()
        {
            var without = BloatwareService.RecommendedApps.Where(a => !LogoCacheService.HasLogoSource(a.WingetId)).Select(a => a.WingetId).ToList();
            Assert.True(without.Count == 0, "Recommended apps without a logo domain: " + string.Join(", ", without));
        }
    }
}
