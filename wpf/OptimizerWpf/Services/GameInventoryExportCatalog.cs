using System.Runtime.CompilerServices;
namespace OptimizerWpf.Services;
internal static class GameInventoryExportCatalog
{
    [ModuleInitializer]
    internal static void Register()
    {
        foreach (var pair in LanguageService.AllTranslations)
        {
            bool el = pair.Key == "el";
            pair.Value["Games_ExportInventory"] = el ? "Εξαγωγή απογραφής παιχνιδιών" : "Export game inventory";
            pair.Value["Games_InventoryExported"] = el ? "Η τοπική απογραφή εξήχθη. Δεν πιστοποιεί κατοχή παιχνιδιών." : "Local inventory exported. It does not certify game ownership.";
        }
    }
}
