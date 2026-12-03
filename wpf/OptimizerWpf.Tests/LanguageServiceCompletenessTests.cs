using System.Linq;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

// ΝΕΟ - roadmap "Περισσότερα unit tests" - κάθε νέο UI string πρέπει να προστίθεται και στις 14
// γλώσσες ταυτόχρονα (βλ. CONTRIBUTING.md). Αυτό το test πιάνει αυτόματα την περίπτωση που ένα κλειδί
// ξεχάστηκε σε 1+ από τις μη-ελληνικές γλώσσες, αντί να το ανακαλύψει κάποιος χρήστης αργότερα ζωντανά.
// Only the two explicitly shared legal texts may use the common Greek dictionary entry.
// All other catalog keys require direct nonempty entries in each of the 14 languages.
// Όλες οι 14 γλώσσες είναι πλέον πλήρεις (el/en/de/fr/es/it/ru/zh/ja/pt/ko/tr/ar/hi).
public class LanguageServiceCompletenessTests
{
    [Fact]
    public void UsageReviewAndUninstallSafetyMessagesExistInEveryLanguage()
    {
        string[] keys = { "Bloatware_UsageReview", "Bloatware_UsageTitle", "Bloatware_UsageConsent", "Bloatware_UsageUnavailable", "Bloatware_UsageEmpty", "Bloatware_UsageResults", "Bloatware_UninstallSettings", "Bloatware_UninstallRestoreFailed", "Bloatware_UninstallSettingsOpened", "Bloatware_UninstallRestart", "Bloatware_UninstallUnverified", "Bloatware_UninstallFailed", "Bloatware_ResidualAdvisory", "Bloatware_UninstallVerified", "Bloatware_DeepUninstallBtn", "Help_Bloat_DeepUninstall", "Bloatware_UninstallConfirmPrefix", "Bloatware_UninstallConfirmSuffix" };
        foreach (var (language, dictionary) in LanguageService.AllTranslations)
            foreach (var key in keys)
                Assert.True(dictionary.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value), $"{language}: {key}");
    }

    [Fact]
    public void TransferStoreAndClipboardKeysExistInAllFourteenLanguages()
    {
        string[] keys = { "Transfer_Title", "Transfer_Help", "Transfer_SourceFolder", "Transfer_DestinationFolder", "Transfer_Check", "Transfer_ExportApps", "Transfer_ExportSelected", "Migration_PlanHelp", "Migration_ExportProfile", "Migration_CreatePlan", "Migration_CompareDestination", "Store_UpdateFailed", "Store_UpdateUnconfirmed", "Clip_CaptureBackground", "Clip_CaptureFailed", "Recovery_ExportingKit", "Migration_VerifyLocalWindows", "Migration_InstalledLocal", "Migration_LocalUnconfirmed", "Migration_LocalUnsupported" };
        Assert.Equal(14, LanguageService.AllTranslations.Count);
        foreach (var (language, dictionary) in LanguageService.AllTranslations)
            foreach (var key in keys)
                Assert.True(dictionary.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value), $"{language}: {key}");
    }

    [Fact]
    public void EveryCatalogKeyExistsInAllLanguagesExceptExplicitSharedLegalTexts()
    {
        var all = LanguageService.AllTranslations;
        Assert.Equal(14, all.Count);
        var sharedLegal = new HashSet<string> { "License_Gpl3Text", "License_MitText" };
        var keys = all.Values.SelectMany(dictionary => dictionary.Keys).ToHashSet();
        foreach (var key in keys)
        {
            if (sharedLegal.Contains(key))
            {
                Assert.True(all["el"].TryGetValue(key, out var text) && !string.IsNullOrWhiteSpace(text), key);
                continue;
            }
            foreach (var (language, dictionary) in all)
            {
                Assert.True(dictionary.TryGetValue(key, out var value), $"{language}: {key}");
                // These six empty sentence fragments are deliberate grammar choices.
                // The complementary prefix/suffix contains the translated message.
                var optionalFragment = (language, key) is
                    ("de", "Bloatware_InstallAllConfirmPrefix") or
                    ("zh", "Health_CacheClearedPrefix") or
                    ("ja" or "tr", "Bloatware_ActionFailedSuffix" or "Health_CacheClearedSuffix");
                Assert.True(optionalFragment || !string.IsNullOrWhiteSpace(value), $"{language}: {key}");
                if (optionalFragment)
                {
                    var counterpart = key.EndsWith("Prefix", System.StringComparison.Ordinal)
                        ? key.Replace("Prefix", "Suffix") : key.Replace("Suffix", "Prefix");
                    Assert.True(dictionary.TryGetValue(counterpart, out var other) && !string.IsNullOrWhiteSpace(other),
                        $"{language}: {counterpart}");
                }
            }
        }
    }

    [Fact]
    public void CurrentHelpUsesActiveMediaSuiteAndConservativeReviewPolicy()
    {
        foreach (var (language, dictionary) in LanguageService.AllTranslations)
        {
            foreach (var key in new[] { "Media_MovedDesc", "Help_MediaDesc" })
            {
                Assert.Contains("Opsis Media Suite", dictionary[key]);
                Assert.DoesNotContain("Waveframe", dictionary[key]);
                Assert.DoesNotContain("Media Player Pro", dictionary[key]);
            }
            Assert.Contains("MuiCache", dictionary["Help_Health_RegistryCleaner"]);
            Assert.Contains("SSD/NVMe", dictionary["Help_Sys_Storage"]);
            Assert.DoesNotContain("AI-style", dictionary["Help_Sys_Storage"]);
        }
    }

    [Fact]
    public void CandidateHistoryAndCurrentAppearanceCountExistInAllLanguages()
    {
        foreach (var (language, dictionary) in LanguageService.AllTranslations)
        {
            var history = dictionary["VerHist_CandidateDesc"];
            Assert.Contains("7.1.0", history);
            Assert.Contains("20", history);
            Assert.Contains("5", history);
            Assert.Contains("20", dictionary["Help_SecondaryDesc"]);
            Assert.Contains("5", dictionary["Help_SecondaryDesc"]);
            Assert.DoesNotContain("22", dictionary["Help_SecondaryDesc"]);
        }
    }

    [Fact]
    public void WelcomeGuideUsesTheCurrentUpdateRouteAndProtectedRegistryHelp()
    {
        foreach (var (language, dictionary) in LanguageService.AllTranslations)
        {
            var step = dictionary["Guide_P3Desc"].Split('\n')[1];
            Assert.Contains(dictionary["TabBloatware"] + " › " + dictionary["Sub_Updates"], step);
            Assert.DoesNotContain(".reg", dictionary["Help_Health_RegBackup"]);
        }
    }

    [Fact]
    public void RecommendationAndMaintenanceMessagesUseAllLanguages()
    {
        foreach (var (language, dictionary) in LanguageService.AllTranslations)
        {
            foreach (var key in new[] { "Bloatware_VerifyState", "Bloatware_SomeUnconfirmed",
                "Bloatware_InstallStateUnconfirmed", "Adv_FullMaintenanceConfirm" })
                Assert.True(dictionary.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value), $"{language}: {key}");
            Assert.Contains("DISM RestoreHealth", dictionary["Adv_FullMaintenanceConfirm"]);
            Assert.Contains("SFC", dictionary["Adv_FullMaintenanceConfirm"]);
            Assert.Contains("MuiCache", dictionary["Health_RegBackupHistoryDesc"]);
            Assert.DoesNotContain(".reg", dictionary["Health_RegBackupHistoryDesc"]);
        }
    }

    [Fact]
    public void StorageSafetyWarningsAndAccessibleListsUseAllLanguages()
    {
        foreach (var (language, dictionary) in LanguageService.AllTranslations)
        {
            foreach (var key in new[] { "Sys_ShredContentsChanged", "Sys_ShredRemovalUnconfirmed", "Sys_DiagnosticDeleteConfirm", "Sys_DuplicateRenameWarning", "Sys_DuplicateGroupList", "Sys_DiagnosticPreviewList" })
                Assert.True(dictionary.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value), $"{language}: {key}");
            var confirmation = string.Format(dictionary["Sys_DiagnosticDeleteConfirm"], 713, "fixture-size");
            Assert.Contains("713", confirmation);
            Assert.Contains("fixture-size", confirmation);
        }
    }

    [Fact]
    public void DiagnosticCleanupUsesCompleteLocalizedMessages()
    {
        foreach (var (language, dictionary) in LanguageService.AllTranslations)
        {
            foreach (var key in new[] { "Sys_DiagnosticCleanupTitle", "Sys_DiagnosticCleanupHelp", "Sys_DiagnosticPreviewAction", "Sys_DiagnosticDeleteAction", "Sys_DiagnosticScanning", "Sys_DiagnosticPreviewSummary", "Sys_DiagnosticIncomplete", "Sys_DiagnosticCleaning", "Sys_DiagnosticRemovedSummary" })
                Assert.True(dictionary.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value), $"{language}: {key}");
            var summary = string.Format(dictionary["Sys_DiagnosticPreviewSummary"], 713, "fixture-size");
            Assert.Contains("713", summary);
            Assert.Contains("fixture-size", summary);
            Assert.Contains("fixture-size", string.Format(dictionary["Sys_DiagnosticRemovedSummary"], "fixture-size"));
            Assert.Contains("30", dictionary["Sys_DiagnosticCleanupHelp"]);
        }
    }

    [Fact]
    public void DuplicateReviewLabelsAreLocalized()
    {
        foreach (var (language, dictionary) in LanguageService.AllTranslations)
            foreach (var key in new[] { "Sys_DupCopyPaths", "Sys_DupKeep", "Sys_DupRenameCopy", "Sys_DupReviewAction", "Sys_DupReadOnly", "Sys_DupCanceled", "Sys_DupDifferent", "Sys_DupVerifying" })
                Assert.True(dictionary.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value), $"{language}: {key}");
    }

    [Fact]
    public void DuplicateReviewSummariesPreserveSafetyAndFormatArguments()
    {
        foreach (var (language, dictionary) in LanguageService.AllTranslations)
        {
            foreach (var key in new[] { "Sys_DupReviewHelp", "Sys_DupProgress", "Sys_DupSummary", "Sys_DupPartial", "Sys_DupLimit", "Sys_DupCopied", "Sys_DupKeepPath", "Sys_DupRenamePath", "Sys_DupRenamed", "Sys_DupUnconfirmed", "Sys_DupRejected", "Sys_DupReviewCanceled" })
                Assert.True(dictionary.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value), $"{language}: {key}");
            Assert.Contains(".gearwin-review", dictionary["Sys_DupReviewHelp"]);
            Assert.Contains("200", dictionary["Sys_DupSummary"]);
            var culture = System.Globalization.CultureInfo.InvariantCulture;
            Assert.Contains("713", string.Format(culture, dictionary["Sys_DupProgress"], 713));
            var summary = string.Format(culture, dictionary["Sys_DupSummary"], 713, 829);
            Assert.Contains("713", summary);
            Assert.Contains("829", summary);
            foreach (var key in new[] { "Sys_DupKeepPath", "Sys_DupRenamePath", "Sys_DupRenamed", "Sys_DupUnconfirmed" })
                Assert.Contains("fixture-path", string.Format(culture, dictionary[key], "fixture-path"));
        }
    }

    [Fact]
    public void MyDeviceReliabilityAndRamLabelsUseAllFourteenLanguages()
    {
        Assert.Equal(14, LanguageService.AllTranslations.Count);
        foreach (var (language, dictionary) in LanguageService.AllTranslations)
        {
            foreach (var key in new[] { "Sys_RamRatedSpeed", "Sys_RamConfiguredSpeed", "Sys_RamSensorSnapshot", "Sys_ReliabilityCounters", "Sys_ReliabilityTemperature", "Sys_ReliabilityEnduranceUsed", "Sys_ReliabilityPowerOnHours", "Sys_ReliabilityAvailableSpare", "Sys_ReliabilityMediaErrors", "Sys_ReliabilityUnsafeShutdowns", "Sys_ReliabilityCriticalWarnings", "Sys_ReliabilityWindowsCounters", "Sys_ReliabilityWear", "Sys_ReliabilityUncorrectedErrors" })
                Assert.True(dictionary.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value), $"{language}: {key}");
            string Translate(string key) => dictionary[key];
            const string unknown = "fixture-unknown";
            var absent = OptimizerWpf.Views.SystemView.FormatReliability(null, Translate, unknown);
            Assert.Equal(Translate("Sys_ReliabilityCounters") + ": " + unknown, absent);
            var windows = new StorageTemperatureService.ReliabilityReading(42, null, null, 0, 7);
            var windowsText = OptimizerWpf.Views.SystemView.FormatReliability(windows, Translate, unknown);
            Assert.Contains(Translate("Sys_ReliabilityWindowsCounters"), windowsText);
            Assert.Contains("42 °C", windowsText);
            Assert.Contains(unknown, windowsText);
            Assert.Contains("0 / 7", windowsText);
            var nvme = windows with { IsNvmeLog = true, WearPercent = 255, CriticalWarning = 10, AvailableSpare = 98 };
            var nvmeText = OptimizerWpf.Views.SystemView.FormatReliability(nvme, Translate, unknown);
            Assert.Contains(Translate("Sys_ReliabilityEnduranceUsed"), nvmeText);
            Assert.Contains(Translate("Sys_ReliabilityAvailableSpare"), nvmeText);
            Assert.Contains("≥255%", nvmeText);
            Assert.Contains("98%", nvmeText);
            Assert.Contains("0x0A", nvmeText);
        }
    }

    [Fact]
    public void EveryTransferTextUsesTheMainCatalog()
    {
        var keys = System.Enum.GetValues<TransferText>();
        Assert.Equal(14, keys.Length);
        foreach (var (language, dictionary) in LanguageService.AllTranslations)
            foreach (var key in keys)
                Assert.True(dictionary.TryGetValue("TransferUi_" + key, out var value) && !string.IsNullOrWhiteSpace(value),
                    $"{language}: {key}");
        foreach (var key in keys)
            Assert.Equal(LanguageService.T("TransferUi_" + key), TransferLocalization.T(key));
    }
}
