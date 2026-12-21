using System.Runtime.CompilerServices;
namespace OptimizerWpf.Services;

internal static class MaintenanceReviewCatalog
{
    [ModuleInitializer]
    internal static void Register()
    {
        Add("el", "Η απογραφή των επιλεγμένων κατηγοριών αυξήθηκε ή είναι ελλιπής. Δεν ξεκίνησε καθαρισμός. Κάντε νέα σάρωση και επιβεβαίωση.");
        Add("en", "The selected cleanup inventory grew or is incomplete. Cleanup did not start. Rescan and confirm again.");
        Add("de", "Der ausgewählte Bereinigungsumfang ist gewachsen oder unvollständig. Keine Bereinigung gestartet. Erneut scannen und bestätigen.");
        Add("fr", "L’inventaire sélectionné a augmenté ou est incomplet. Aucun nettoyage lancé. Relancez l’analyse et confirmez.");
        Add("es", "El inventario seleccionado aumentó o está incompleto. No se inició la limpieza. Vuelva a analizar y confirmar.");
        Add("it", "L’inventario selezionato è aumentato o è incompleto. Pulizia non avviata. Ripetere la scansione e confermare.");
        Add("pt", "O inventário selecionado aumentou ou está incompleto. A limpeza não começou. Analise e confirme novamente.");
        Add("ru", "Выбранный объём очистки вырос или данные неполны. Очистка не началась. Повторите проверку и подтверждение.");
        Add("tr", "Seçilen temizleme envanteri arttı veya eksik. Temizleme başlamadı. Yeniden tarayıp onaylayın.");
        Add("zh", "所选清理清单已增大或不完整。未开始清理。请重新扫描并确认。");
        Add("ja", "選択したクリーンアップ対象が増えたか、不完全です。クリーンアップは開始されていません。再スキャンして確認してください。");
        Add("ko", "선택한 정리 목록이 증가했거나 불완전합니다. 정리를 시작하지 않았습니다. 다시 검사하고 확인하세요.");
        Add("ar", "زادت قائمة التنظيف المحددة أو أصبحت غير مكتملة. لم يبدأ التنظيف. أعد الفحص والتأكيد.");
        Add("hi", "चुनी गई सफाई सूची बढ़ गई है या अधूरी है। सफाई शुरू नहीं हुई। फिर से स्कैन और पुष्टि करें।");
        void Add(string language, string value) =>
            LanguageService.AllTranslations[language].Add("Clean_ReviewChanged", value);
    }
}
