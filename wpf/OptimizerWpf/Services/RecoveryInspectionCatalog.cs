using System.Runtime.CompilerServices;

namespace OptimizerWpf.Services;

internal static class RecoveryInspectionCatalog
{
    [ModuleInitializer]
    internal static void Register()
    {
        foreach (var pair in LanguageService.AllTranslations)
        {
            bool el = pair.Key == "el";
            pair.Value["Recovery_InspectKit"] = el ? "Έλεγχος πακέτου ανάκτησης" : "Inspect recovery kit";
            pair.Value["Recovery_KitMatchesInstalled"] = el ? "Το ZIP συμφωνεί με τα τοπικά αρχεία. Δεν αποτελεί πιστοποίηση προέλευσης." : "ZIP matches local installed files. This is not publisher authentication.";
            pair.Value["Recovery_KitDiffersInstalled"] = el ? "Το ZIP διαφέρει από τα τοπικά αρχεία ή λείπουν αρχεία αναφοράς. Μην το εκτελέσετε." : "ZIP differs from local files or baseline unavailable. Do not execute it.";
            pair.Value["Recovery_KitEntryMatch"] = el ? "Ίδιο αρχείο" : "Matches";
            pair.Value["Recovery_KitEntryDifferent"] = el ? "Διαφορετικό ή άγνωστο" : "Different or unknown";
        }
    }
}
