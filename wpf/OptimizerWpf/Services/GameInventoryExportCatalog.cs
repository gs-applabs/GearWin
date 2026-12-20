using System.Runtime.CompilerServices;

namespace OptimizerWpf.Services;

internal static class GameInventoryExportCatalog
{
    [ModuleInitializer]
    internal static void Register()
    {
        Add("el", "Εξαγωγή απογραφής παιχνιδιών", "Η τοπική απογραφή εξήχθη. Δεν πιστοποιεί κατοχή παιχνιδιών.");
        Add("en", "Export game inventory", "Local inventory exported. It does not certify game ownership.");
        Add("de", "Spieleinventar exportieren", "Lokales Inventar exportiert. Es bestätigt keinen Spielebesitz.");
        Add("fr", "Exporter l’inventaire des jeux", "Inventaire local exporté. Il ne prouve pas la possession des jeux.");
        Add("es", "Exportar inventario de juegos", "Inventario local exportado. No acredita la propiedad de los juegos.");
        Add("ko", "게임 목록 내보내기", "로컬 목록을 내보냈습니다. 게임 소유권을 증명하지 않습니다.");
        Add("zh", "导出游戏清单", "已导出本地清单。这不能证明游戏所有权。");
        Add("it", "Esporta inventario giochi", "Inventario locale esportato. Non certifica la proprietà dei giochi.");
        Add("ru", "Экспорт списка игр", "Локальный список экспортирован. Он не подтверждает владение играми.");
        Add("ja", "ゲーム一覧をエクスポート", "ローカル一覧を出力しました。ゲームの所有権を証明するものではありません。");
        Add("pt", "Exportar inventário de jogos", "Inventário local exportado. Não comprova a propriedade dos jogos.");
        Add("tr", "Oyun envanterini dışa aktar", "Yerel envanter dışa aktarıldı. Oyun sahipliğini kanıtlamaz.");
        Add("ar", "تصدير قائمة الألعاب", "تم تصدير القائمة المحلية. لا تثبت ملكية الألعاب.");
        Add("hi", "गेम सूची निर्यात करें", "स्थानीय सूची निर्यात हुई। यह गेम के स्वामित्व का प्रमाण नहीं है।");
        void Add(string language, string value0, string value1)
        {
            var catalog = LanguageService.AllTranslations[language];
            catalog.Add("Games_ExportInventory", value0);
            catalog.Add("Games_InventoryExported", value1);
        }
    }
}
