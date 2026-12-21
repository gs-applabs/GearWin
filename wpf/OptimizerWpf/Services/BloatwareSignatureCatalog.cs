using System.Runtime.CompilerServices;
namespace OptimizerWpf.Services;
internal static class BloatwareSignatureCatalog
{
    [ModuleInitializer]
    internal static void Register()
    {
        string[] keys = { "Blt_View", "Blt_Basic", "Blt_Advanced", "Blt_FileDetails", "Blt_SelectApp", "Blt_CheckSignature", "Blt_SignatureScope", "Blt_SignatureValid", "Blt_SignatureUnsigned", "Blt_SignatureMismatch", "Blt_SignatureUntrusted" };
        Add("el", new[] { "Προβολή", "Βασική", "Σύνθετη", "Στοιχεία εκτελέσιμου", "Επιλέξτε εφαρμογή", "Έλεγχος υπογραφής", "Ο έλεγχος αφορά μόνο το εμφανιζόμενο αρχείο και δεν πιστοποιεί την ασφάλεια ολόκληρης της εφαρμογής.", "Έγκυρη υπογραφή αρχείου", "Χωρίς υπογραφή", "Ασυμφωνία κατακερματισμού", "Μη αξιόπιστη υπογραφή" });
        Add("en", new[] { "View", "Basic", "Advanced", "Executable details", "Select an app", "Check signature", "Only the displayed file is checked; this does not certify the whole application as safe.", "Valid file signature", "Unsigned file", "Hash mismatch", "Untrusted signature" });
        Add("de", new[] { "Ansicht", "Einfach", "Erweitert", "Dateidetails", "App auswählen", "Signatur prüfen", "Nur die angezeigte Datei wird geprüft; dies bestätigt nicht die Sicherheit der gesamten App.", "Gültige Dateisignatur", "Nicht signiert", "Hash stimmt nicht überein", "Nicht vertrauenswürdige Signatur" });
        Add("fr", new[] { "Affichage", "Simple", "Avancé", "Détails de l’exécutable", "Sélectionner une application", "Vérifier la signature", "Seul le fichier affiché est vérifié ; cela ne certifie pas la sécurité de toute l’application.", "Signature valide du fichier", "Fichier non signé", "Hachage différent", "Signature non approuvée" });
        Add("es", new[] { "Vista", "Básica", "Avanzada", "Detalles del ejecutable", "Seleccione una aplicación", "Comprobar firma", "Solo se comprueba el archivo mostrado; no se certifica la seguridad de toda la aplicación.", "Firma válida del archivo", "Archivo sin firma", "Hash no coincidente", "Firma no confiable" });
        Add("it", new[] { "Vista", "Base", "Avanzata", "Dettagli eseguibile", "Selezionare un’app", "Verifica firma", "Viene controllato solo il file mostrato; ciò non certifica la sicurezza dell’intera app.", "Firma del file valida", "File non firmato", "Hash non corrispondente", "Firma non attendibile" });
        Add("pt", new[] { "Vista", "Básica", "Avançada", "Detalhes do executável", "Selecione uma aplicação", "Verificar assinatura", "Só é verificado o ficheiro apresentado; isto não certifica a segurança de toda a aplicação.", "Assinatura válida do ficheiro", "Ficheiro sem assinatura", "Hash não correspondente", "Assinatura não fidedigna" });
        Add("ru", new[] { "Вид", "Основной", "Расширенный", "Сведения об исполняемом файле", "Выберите приложение", "Проверить подпись", "Проверяется только показанный файл; безопасность всего приложения не подтверждается.", "Действительная подпись файла", "Файл не подписан", "Несовпадение хеша", "Недоверенная подпись" });
        Add("tr", new[] { "Görünüm", "Temel", "Gelişmiş", "Yürütülebilir dosya ayrıntıları", "Uygulama seçin", "İmzayı denetle", "Yalnızca gösterilen dosya denetlenir; tüm uygulamanın güvenliği onaylanmaz.", "Geçerli dosya imzası", "İmzasız dosya", "Özet uyuşmazlığı", "Güvenilmeyen imza" });
        Add("zh", new[] { "视图", "基本", "高级", "可执行文件详情", "选择应用", "检查签名", "仅检查所显示的文件；这并不证明整个应用安全。", "文件签名有效", "文件未签名", "哈希不匹配", "签名不受信任" });
        Add("ja", new[] { "表示", "基本", "詳細", "実行ファイルの詳細", "アプリを選択", "署名を確認", "表示されたファイルのみを確認します。アプリ全体の安全性を保証しません。", "有効なファイル署名", "署名なし", "ハッシュ不一致", "信頼されていない署名" });
        Add("ko", new[] { "보기", "기본", "고급", "실행 파일 정보", "앱 선택", "서명 확인", "표시된 파일만 확인하며 앱 전체의 안전성을 인증하지 않습니다.", "유효한 파일 서명", "서명 없는 파일", "해시 불일치", "신뢰되지 않는 서명" });
        Add("ar", new[] { "العرض", "أساسي", "متقدم", "تفاصيل الملف التنفيذي", "اختر تطبيقًا", "تحقق من التوقيع", "يتم فحص الملف المعروض فقط؛ ولا يثبت ذلك أمان التطبيق بأكمله.", "توقيع الملف صالح", "ملف غير موقّع", "عدم تطابق التجزئة", "توقيع غير موثوق" });
        Add("hi", new[] { "दृश्य", "मूल", "उन्नत", "निष्पादन योग्य फ़ाइल का विवरण", "ऐप चुनें", "हस्ताक्षर जाँचें", "केवल दिखाई गई फ़ाइल की जाँच होती है; इससे पूरे ऐप की सुरक्षा प्रमाणित नहीं होती।", "फ़ाइल हस्ताक्षर मान्य", "अहस्ताक्षरित फ़ाइल", "हैश मेल नहीं खाता", "अविश्वसनीय हस्ताक्षर" });
        void Add(string language, string[] values)
        {
            var catalog = LanguageService.AllTranslations[language];
            for (int i = 0; i < keys.Length; i++) catalog.Add(keys[i], values[i]);
        }
    }
}
