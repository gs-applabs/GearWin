namespace OptimizerWpf.Services;

// Compatibility adapter for existing Migration views: all strings now use the
// same catalog and language selection as the rest of the application.
internal enum TransferText
{
    Copy, Bundle, Verify, Stage, GameSaves, OfflineKit, Verifying, Staging, SelectBundle, Destination, ConfirmStage, EditorImport, SelectEditorSettings, ConfirmEditorImport
}

internal static class TransferLocalization
{
    internal static string T(TransferText key) => LanguageService.T("TransferUi_" + key);
}
