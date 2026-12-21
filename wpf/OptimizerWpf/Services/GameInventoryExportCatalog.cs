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
        LanguageService.AllTranslations["el"].Add("Games_ExportOrganizationConsent", "Να συμπεριληφθούν οι προσωπικές κατηγορίες, σειρές και συλλογές σας στην αναφορά;");
        LanguageService.AllTranslations["en"].Add("Games_ExportOrganizationConsent", "Include your personal categories, series and collections in the report?");
        LanguageService.AllTranslations["de"].Add("Games_ExportOrganizationConsent", "Ihre persönlichen Kategorien, Reihen und Sammlungen in den Bericht aufnehmen?");
        LanguageService.AllTranslations["fr"].Add("Games_ExportOrganizationConsent", "Inclure vos catégories, séries et collections personnelles dans le rapport ?");
        LanguageService.AllTranslations["es"].Add("Games_ExportOrganizationConsent", "¿Incluir sus categorías, series y colecciones personales en el informe?");
        LanguageService.AllTranslations["it"].Add("Games_ExportOrganizationConsent", "Includere categorie, serie e raccolte personali nel rapporto?");
        LanguageService.AllTranslations["pt"].Add("Games_ExportOrganizationConsent", "Incluir as suas categorias, séries e coleções pessoais no relatório?");
        LanguageService.AllTranslations["ru"].Add("Games_ExportOrganizationConsent", "Включить ваши личные категории, серии и коллекции в отчёт?");
        LanguageService.AllTranslations["tr"].Add("Games_ExportOrganizationConsent", "Kişisel kategorileriniz, serileriniz ve koleksiyonlarınız rapora eklensin mi?");
        LanguageService.AllTranslations["zh"].Add("Games_ExportOrganizationConsent", "在报告中包含您的个人分类、系列和收藏吗？");
        LanguageService.AllTranslations["ja"].Add("Games_ExportOrganizationConsent", "個人のカテゴリ、シリーズ、コレクションをレポートに含めますか？");
        LanguageService.AllTranslations["ko"].Add("Games_ExportOrganizationConsent", "개인 카테고리, 시리즈 및 컬렉션을 보고서에 포함할까요?");
        LanguageService.AllTranslations["ar"].Add("Games_ExportOrganizationConsent", "هل تريد تضمين فئاتك وسلاسلك ومجموعاتك الشخصية في التقرير؟");
        LanguageService.AllTranslations["hi"].Add("Games_ExportOrganizationConsent", "क्या आपकी निजी श्रेणियाँ, शृंखलाएँ और संग्रह रिपोर्ट में शामिल किए जाएँ?");
        void Add(string language, string value0, string value1)
        {
            var catalog = LanguageService.AllTranslations[language];
            catalog.Add("Games_ExportInventory", value0);
            catalog.Add("Games_InventoryExported", value1);
        }
    }
}
