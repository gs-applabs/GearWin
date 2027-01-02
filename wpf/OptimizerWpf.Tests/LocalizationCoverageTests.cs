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
        public void GameLibraryLabelsAreRegisteredForAllFourteenLanguages()
        {
            Assert.Equal(14, LanguageService.AllTranslations.Count);
            foreach (var catalog in LanguageService.AllTranslations.Values)
                foreach (var key in new[] { "Games_GridView", "Games_Cover", "Games_ResetCover" })
                    Assert.True(catalog.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value), key);
            Assert.Equal("Grid view", LanguageService.AllTranslations["en"]["Games_GridView"]);
            Assert.NotEqual(LanguageService.AllTranslations["el"]["Games_Cover"],
                LanguageService.AllTranslations["en"]["Games_Cover"]);
        }

        [Fact]
        public void VisualScopeDisclosuresExistInAllLocales()
        {
            Assert.Equal(14, LanguageService.AllTranslations.Count);
            foreach (var catalog in LanguageService.AllTranslations.Values)
            {
                Assert.False(string.IsNullOrWhiteSpace(catalog["Visual_HardwareScope"]));
                Assert.False(string.IsNullOrWhiteSpace(catalog["Visual_StorageScope"]));
                Assert.False(string.IsNullOrWhiteSpace(catalog["Visual_CardWide"]));
                Assert.False(string.IsNullOrWhiteSpace(catalog["Visual_CardFullWidth"]));
                Assert.False(string.IsNullOrWhiteSpace(catalog["Visual_ChartResize"]));
                Assert.False(string.IsNullOrWhiteSpace(catalog["Visual_WidthResize"]));
                Assert.False(string.IsNullOrWhiteSpace(catalog["Visual_ChartReset"]));
                Assert.False(string.IsNullOrWhiteSpace(catalog["Visual_CardStandard"]));
                Assert.False(string.IsNullOrWhiteSpace(catalog["Visual_CardLayout"]));
                Assert.False(string.IsNullOrWhiteSpace(catalog["Visual_SignatureGlass"]));
                Assert.False(string.IsNullOrWhiteSpace(catalog["Visual_SignatureGlassDesc"]));
                Assert.Contains("{0}", catalog["Visual_GameScanPartial"]);
                Assert.False(string.IsNullOrWhiteSpace(catalog["Visual_PresentHistory"]));
                foreach (var key in new[] { "Visual_GameSort", "Visual_GameSortName", "Visual_GameSortPlayed",
                    "Visual_GameSortSize", "Visual_GameSortUpdates", "Visual_GameOnlyUpdates", "Visual_GameHandoff" })
                    Assert.False(string.IsNullOrWhiteSpace(catalog[key]));
                foreach (var key in new[] { "Visual_FirewallDomain", "Visual_FirewallPrivate", "Visual_FirewallPublic", "Visual_DiagnosticCoverage" })
                    Assert.False(string.IsNullOrWhiteSpace(catalog[key]));
                Assert.Contains("12", string.Format(catalog["Visual_DiagnosticCoverageSummary"], 12, 14, "50–80"));
                var formatted = string.Format(catalog["Visual_GameEvidenceSummary"], 12, 9, "42 GB", 3, 5);
                Assert.Contains("42 GB", formatted);
            }
        }

        [Fact]
        public void GameContentCatalogHasAllSixtyTwoKeysAndMatchingFormatArguments()
        {
            var reference = LanguageService.AllTranslations["en"].Where(x => x.Key.StartsWith("GameExtra_", StringComparison.Ordinal)).ToArray();
            Assert.Equal(62, reference.Length);
            Assert.Equal(14, LanguageService.AllTranslations.Count);
            foreach (var (language, dictionary) in LanguageService.AllTranslations)
            {
                foreach (var (key, value) in reference)
                {
                    Assert.True(dictionary.TryGetValue(key, out var translated) && !string.IsNullOrWhiteSpace(translated), language + ":" + key);
                    string Slots(string s) => string.Join(",", Regex.Matches(s, @"\{(\d+)[^}]*\}")
                        .Select(m => m.Groups[1].Value).Distinct().OrderBy(x => x));
                    Assert.Equal(Slots(value), Slots(translated!));
                    // Formatting the representative slots catches malformed braces too.
                    _ = string.Format(translated!, 1, 2, 3, 4);
                }
            }
        }

        [Fact]
        public void CurrentInventoryRecoveryAndDiagnosticLabelsHaveAllTranslations()
        {
            var keys = new[] { "Games_ExportInventory", "Games_InventoryExported", "Recovery_InspectKit",
                "Recovery_KitMatchesInstalled", "Recovery_KitDiffersInstalled", "Recovery_KitEntryMatch",
                "Recovery_KitEntryDifferent", "Adv_ResourceMonitor", "Adv_PerformanceMonitor", "Adv_EventViewer", "Adv_ReliabilityMonitor", "Sys_InfoHeader" };
            Assert.Equal(14, LanguageService.AllTranslations.Count);
            foreach (var (language, dictionary) in LanguageService.AllTranslations)
                foreach (var key in keys)
                {
                    Assert.True(dictionary.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value), language + ":" + key);
                    if (language != "en") Assert.NotEqual(LanguageService.AllTranslations["en"][key], value);
                }
        }

        [Fact]
        public void DiskTrendAutomationLabelsAreLocalizedAndKeepUnits()
        {
            foreach (var (language, dictionary) in LanguageService.AllTranslations)
            {
                Assert.EndsWith(" · %", dictionary["Home_DiskTrendUsage"]);
                Assert.EndsWith(" · °C", dictionary["Home_DiskTrendTemperature"]);
            }
            Assert.StartsWith("Δίσκος", LanguageService.AllTranslations["el"]["Home_DiskTrendUsage"]);
        }

        [Fact]
        public void PageFileUsageLabelsExistInEveryLanguage()
        {
            var keys = new[] { "Page_UsageCurrent", "Page_UsageAllocated", "Page_UsagePeak", "Page_UsageTemporary", "Page_UsageTitle" };
            Assert.Equal(14, LanguageService.AllTranslations.Count);
            foreach (var (language, dictionary) in LanguageService.AllTranslations)
                foreach (var key in keys)
                    Assert.True(dictionary.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value), language + ":" + key);
        }

        [Fact]
        public void StartupAndProcessEvidenceLabelsExistInEveryLanguage()
        {
            var keys = new[] { "StartupEvidence_Scope", "StartupEvidence_Run", "StartupEvidence_Parked",
                "StartupEvidence_Timing", "StartupEvidence_Unknown", "ProcessEvidence_Session", "ProcessEvidence_Started",
                "ProcessEvidence_Private", "ProcessEvidence_Cpu", "ProcessEvidence_Scope" };
            Assert.Equal(14, LanguageService.AllTranslations.Count);
            foreach (var (language, dictionary) in LanguageService.AllTranslations)
                foreach (var key in keys)
                    Assert.True(dictionary.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value), language + ":" + key);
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

        // G08: user-visible text comes from the 14-language catalog. A new Greek literal, or a new
        // "Greek else English" branch, silently leaves the other twelve languages in English.
        // The pinned counts are the reviewed non-catalog literals: a self-contained 14-language
        // table, native language names, theme identity names, Store/shell input matching,
        // hosts-file markers, PowerShell script comments and the installer-language skip label.
        [Fact]
        public void CodeHasNoNewGreekLiteralsOrTwoLanguageBranches()
        {
            var reviewed = new Dictionary<string, int>
            {
                ["MainWindow.xaml.cs"] = 6, ["Services/StoreGuiUpdateService.cs"] = 5, ["ThemeCatalog.cs"] = 3,
                ["Services/DriverService.cs"] = 2, ["Services/NetworkService.cs"] = 2, ["ClassicMenuModel.cs"] = 1,
                // Installer-language controls: skip, mute, unmute and volume, all 14 languages.
                ["IntroWindow.cs"] = 4, ["Services/BloatwareService.cs"] = 1,
                // Reviewed 14-language catalog shard, registered in LanguageService once.
                ["Services/UwpReviewCatalog.cs"] = 14,
                // Existing complete, module-registered 14-language Bloatware shards (not UI literals).
                ["Services/BloatwareFilterCatalog.cs"] = 2,
                ["Services/BloatwareInventoryLabels.cs"] = 3,
                ["Services/BloatwareRecoveryCatalog.cs"] = 5,
                ["Services/BloatwareReviewReasonCatalog.cs"] = 8,
                ["Services/BloatwareSignatureCatalog.cs"] = 11,
                // Reviewed three Greek labels in the registered 14-language game-library shard.
                ["Services/GameLibraryCatalog.cs"] = 8,
                // Complete registered 14-language user organization controls.
                ["Services/GameOrganizationCatalog.cs"] = 6,
                ["Services/HealthEvidenceCatalog.cs"] = 1,
                // Reviewed scope disclosures and layout controls in all 14 registered locales.
                // Four additional registered keys: full-width card, chart resize/reset, width resize.
                // The catalog coverage test above checks these keys in every locale.
                ["Services/VisualEvidenceCatalog.cs"] = 25,
                // Complete registered 14-language Games detail/content shard, 17 + 45 reviewed labels.
                ["Services/GameContentCatalog.cs"] = 62,
                // Five translated page-file usage labels, registered for all supported languages.
                ["Services/PageFileEvidenceCatalog.cs"] = 5,
                // Ten reviewed startup/process evidence labels in the complete 14-language shard.
                ["Services/StartupEvidenceCatalog.cs"] = 10,
                // Reviewed eight Greek labels: four ordering, two layout and two timeline labels,
                // each registered in the same complete 14-language catalog.
                ["Services/DashboardOrderCatalog.cs"] = 8,
                ["Services/RecoveryResultCatalog.cs"] = 4,
                ["Services/GameInventoryExportCatalog.cs"] = 3,
                ["Services/RecoveryInspectionCatalog.cs"] = 5,
                ["Services/NativeDiagnosticCatalog.cs"] = 6,
                ["Services/TimelineObservationCatalog.cs"] = 8,
                ["Services/IncidentBaselineCatalog.cs"] = 1,
                ["Services/IncidentArchiveCatalog.cs"] = 6,
                ["Services/IncidentReportCatalog.cs"] = 1,
                ["Services/IncidentArchivePrivacyCatalog.cs"] = 2,
                ["Services/Release711HistoryCatalog.cs"] = 2,
                ["Services/MaintenanceReviewCatalog.cs"] = 1,
                ["Services/HealthMaintenancePlanCatalog.cs"] = 7,
                ["Services/UpdatePlanCatalog.cs"] = 5,
                ["Services/MigrationRehearsalCatalog.cs"] = 3,
                ["Services/MigrationPreflightCatalog.cs"] = 17,
                ["Services/DriverRestoreReviewCatalog.cs"] = 2,
                ["Services/GameProfileReviewCatalog.cs"] = 2,
                ["Services/BenchmarkComparisonCatalog.cs"] = 2,
                ["Services/BenchmarkHistoryCatalog.cs"] = 3,
                ["Services/BenchmarkThermalCatalog.cs"] = 2,
                ["Services/CpuBenchmarkCatalog.cs"] = 5,
                ["Services/CpuBenchmarkHistoryCatalog.cs"] = 1,
                ["Services/FrameCadenceCatalog.cs"] = 5,
                ["Services/GpuBenchmarkCatalog.cs"] = 7,
                ["Services/GamePresentCatalog.cs"] = 3,
                ["Services/DiskInventoryTrendCatalog.cs"] = 5,
                ["Services/DnsInspectionCatalog.cs"] = 3,
            };
            var root = ViewsDir();
            var problems = new List<string>();
            foreach (var file in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories))
            {
                var relative = Path.GetRelativePath(root, file).Replace('\\', '/');
                if (relative.StartsWith("bin/") || relative.StartsWith("obj/") || relative == "Services/LanguageService.cs") continue;
                var source = File.ReadAllText(file);
                if (Regex.IsMatch(source, @"LanguageService\.Current\s*[!=]=\s*""(el|en)"""))
                    problems.Add(relative + ": branches on a language code");
                var greek = StringLiterals(source).Count(text => Regex.IsMatch(text, @"[\u0391-\u03C9\u03AC-\u03CE]{2,}"));
                reviewed.TryGetValue(relative, out var allowed);
                if (greek > allowed) problems.Add($"{relative}: {greek} Greek literals, reviewed {allowed}");
            }
            Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
        }

        // Comments and character literals are consumed so that quotes inside them do not open a string.
        private static IEnumerable<string> StringLiterals(string source) =>
            Regex.Matches(source,
                    @"//[^\n]*|/\*[\s\S]*?\*/|'(?:\\[^']+|[^'\\])'|(?<raw>""""""[\s\S]*?"""""")|(?<verbatim>(?:\$@|@\$|@)""(?:""""|[^""])*"")|(?<plain>""(?:\\.|[^""\\\n])*"")")
                .Where(m => m.Groups["raw"].Success || m.Groups["verbatim"].Success || m.Groups["plain"].Success)
                .Select(m => m.Value);

        // Product names and the brand tagline stay as written. The offline-kit button is
        // translated from code when its card loads.
        [Fact]
        public void XamlHasNoNewUntranslatedPhrases()
        {
            var allowed = new HashSet<string>
            {
                "Snipping Tool", "Windows RE", "Clonezilla Live", "Visual Studio Code", "Complete PC Care",
                "Microsoft Sysinternals Autologon", // official product name, not a translatable action label
                "Snappy Driver Installer Origin · SDIO", // official provider name, not a translatable phrase
                "Offline clone / restore kit (expert)",
                "Exports ZIP with raw disk clone, partition image and experimental partition restore for separately booted Linux Live. Does not write a disk.",
                "PC Performance &amp; Maintenance Suite", "Cloudflare (1.1.1.1)", "Google (8.8.8.8)",
            };
            var found = new List<string>();
            foreach (var file in Directory.EnumerateFiles(ViewsDir(), "*.xaml", SearchOption.AllDirectories)
                         .Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar)))
                foreach (Match m in Regex.Matches(Regex.Replace(File.ReadAllText(file), @"<!--[\s\S]*?-->", ""),
                             @"\s(?:Text|Content|Header|ToolTip|Title|PlaceholderText|AutomationProperties\.Name)=""([A-Z][a-z]+(?: [^""{]+)+)"""))
                    if (!allowed.Contains(m.Groups[1].Value)) found.Add(Path.GetFileName(file) + ": " + m.Groups[1].Value);
            Assert.True(found.Count == 0, string.Join(Environment.NewLine, found));
        }

        [Fact]
        public void EveryCodeTranslationKeyExistsInTheCatalog()
        {
            var missing = new SortedSet<string>();
            foreach (var file in Directory.EnumerateFiles(ViewsDir(), "*.cs", SearchOption.AllDirectories)
                         .Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar)))
                foreach (Match m in Regex.Matches(File.ReadAllText(file), @"(?:LanguageService\.T|\bUnknown)\(""([A-Za-z0-9]+_[A-Za-z0-9_]+)""\)"))
                    if (!LanguageService.AllTranslations["el"].ContainsKey(m.Groups[1].Value)) missing.Add(m.Groups[1].Value);
            Assert.True(missing.Count == 0, "Unknown translation keys: " + string.Join(", ", missing));
        }

        [Fact]
        public void FormattedMessagesKeepTheirArgumentsInEveryLanguage()
        {
            var greek = LanguageService.AllTranslations["el"];
            foreach (var (language, dictionary) in LanguageService.AllTranslations)
                foreach (var (key, value) in dictionary)
                {
                    if (!Regex.IsMatch(key, "^(Core|HealthData|Mem|Clean|Check|Health|Home|Opt|Game|Vault|Tweak|Drill|Mig|Xfer|Apps|Dash|Placeholder)_")) continue;
                    if (!greek.TryGetValue(key, out var reference)) continue;
                    string Slots(string text) => string.Join(",", Regex.Matches(text, @"\{(\d+)[^}]*\}")
                        .Select(m => m.Groups[1].Value).Distinct().OrderBy(x => x));
                    Assert.True(Slots(reference) == Slots(value), $"{language}: {key}");
                }
        }

        [Fact]
        public void EveryRecommendedAppHasALogoSource()
        {
            var without = BloatwareService.RecommendedApps.Where(a => !LogoCacheService.HasLogoSource(a.WingetId)).Select(a => a.WingetId).ToList();
            Assert.True(without.Count == 0, "Recommended apps without a logo domain: " + string.Join(", ", without));
        }
    }
}
