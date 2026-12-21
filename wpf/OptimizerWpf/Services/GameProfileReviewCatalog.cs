using System.Runtime.CompilerServices;
namespace OptimizerWpf.Services;
internal static class GameProfileReviewCatalog
{
    [ModuleInitializer]
    internal static void Register()
    {
        Add("el", "Εφαρμογή ρυθμίσεων μόνο για το επιλεγμένο εκτελέσιμο;", "Οι ακόλουθες ρυθμίσεις επηρεάζουν και άλλα παιχνίδια ή τα Windows. Η HAGS μπορεί να απαιτήσει επανεκκίνηση. Να εφαρμοστούν χωριστά;");
        Add("en", "Apply settings only to the selected executable?", "The following settings also affect other games or Windows. HAGS may require a restart. Apply them separately?");
        Add("de", "Einstellungen nur für die gewählte ausführbare Datei anwenden?", "Die folgenden Einstellungen betreffen auch andere Spiele oder Windows. HAGS kann einen Neustart erfordern. Separat anwenden?");
        Add("fr", "Appliquer les réglages uniquement à l’exécutable sélectionné ?", "Les réglages suivants affectent aussi les autres jeux ou Windows. HAGS peut nécessiter un redémarrage. Les appliquer séparément ?");
        Add("es", "¿Aplicar ajustes solo al ejecutable seleccionado?", "Los siguientes ajustes afectan también a otros juegos o a Windows. HAGS puede requerir reinicio. ¿Aplicarlos por separado?");
        Add("it", "Applicare le impostazioni solo all’eseguibile selezionato?", "Le impostazioni seguenti influiscono anche sugli altri giochi o su Windows. HAGS può richiedere un riavvio. Applicarle separatamente?");
        Add("pt", "Aplicar definições apenas ao executável selecionado?", "As definições seguintes também afetam outros jogos ou o Windows. HAGS pode exigir reinício. Aplicá-las separadamente?");
        Add("ru", "Применить настройки только к выбранному исполняемому файлу?", "Следующие настройки влияют и на другие игры или Windows. HAGS может потребовать перезагрузки. Применить отдельно?");
        Add("tr", "Ayarlar yalnızca seçilen yürütülebilir dosyaya uygulansın mı?", "Aşağıdaki ayarlar diğer oyunları veya Windows'u da etkiler. HAGS yeniden başlatma gerektirebilir. Ayrı olarak uygulansın mı?");
        Add("zh", "仅对选定的可执行文件应用设置？", "以下设置也会影响其他游戏或 Windows。HAGS 可能需要重启。是否单独应用？");
        Add("ja", "選択した実行ファイルにのみ設定を適用しますか？", "以下の設定は他のゲームや Windows にも影響します。HAGS は再起動が必要な場合があります。個別に適用しますか？");
        Add("ko", "선택한 실행 파일에만 설정을 적용할까요?", "다음 설정은 다른 게임 또는 Windows에도 영향을 줍니다. HAGS는 다시 시작이 필요할 수 있습니다. 별도로 적용할까요?");
        Add("ar", "تطبيق الإعدادات على الملف التنفيذي المحدد فقط؟", "تؤثر الإعدادات التالية أيضًا على ألعاب أخرى أو Windows. قد يتطلب HAGS إعادة تشغيل. هل تريد تطبيقها بشكل منفصل؟");
        Add("hi", "केवल चुनी गई निष्पादन फ़ाइल पर सेटिंग लागू करें?", "निम्न सेटिंग अन्य गेम या Windows पर भी असर डालती हैं। HAGS के लिए पुनरारंभ आवश्यक हो सकता है। अलग से लागू करें?");
        void Add(string language, string perGame, string global)
        {
            var catalog = LanguageService.AllTranslations[language];
            catalog.Add("Game_ProfilePerGameReview", perGame);
            catalog.Add("Game_ProfileGlobalReview", global);
        }
    }
}
