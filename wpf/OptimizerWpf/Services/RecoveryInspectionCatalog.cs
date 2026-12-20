using System.Runtime.CompilerServices;

namespace OptimizerWpf.Services;

internal static class RecoveryInspectionCatalog
{
    [ModuleInitializer]
    internal static void Register()
    {
        Add("el", "Έλεγχος πακέτου ανάκτησης", "Το ZIP συμφωνεί με τα τοπικά αρχεία. Δεν αποτελεί πιστοποίηση προέλευσης.", "Το ZIP διαφέρει από τα τοπικά αρχεία ή λείπουν αρχεία αναφοράς. Μην το εκτελέσετε.", "Ίδιο αρχείο", "Διαφορετικό ή άγνωστο");
        Add("en", "Inspect recovery kit", "ZIP matches local installed files. This is not publisher authentication.", "ZIP differs from local files or baseline unavailable. Do not execute it.", "Matches", "Different or unknown");
        Add("de", "Wiederherstellungspaket prüfen", "ZIP stimmt mit lokal installierten Dateien überein. Dies bestätigt nicht den Herausgeber.", "ZIP weicht von lokalen Dateien ab oder die Referenz fehlt. Nicht ausführen.", "Stimmt überein", "Abweichend oder unbekannt");
        Add("fr", "Inspecter le kit de récupération", "Le ZIP correspond aux fichiers installés localement. Cela n’authentifie pas l’éditeur.", "Le ZIP diffère des fichiers locaux ou la référence manque. Ne l’exécutez pas.", "Correspond", "Différent ou inconnu");
        Add("es", "Inspeccionar el kit de recuperación", "El ZIP coincide con los archivos locales instalados. No autentica al editor.", "El ZIP difiere de los archivos locales o falta la referencia. No lo ejecute.", "Coincide", "Distinto o desconocido");
        Add("ko", "복구 키트 검사", "ZIP이 로컬 설치 파일과 일치합니다. 게시자 인증은 아닙니다.", "ZIP이 로컬 파일과 다르거나 기준 파일이 없습니다. 실행하지 마세요.", "일치", "다르거나 알 수 없음");
        Add("zh", "检查恢复工具包", "ZIP 与本地安装文件一致。这不代表发布者身份验证。", "ZIP 与本地文件不一致或缺少基准文件。请勿执行。", "一致", "不同或未知");
        Add("it", "Ispeziona il kit di ripristino", "Lo ZIP corrisponde ai file installati localmente. Non autentica l’editore.", "Lo ZIP differisce dai file locali o manca il riferimento. Non eseguirlo.", "Corrisponde", "Diverso o sconosciuto");
        Add("ru", "Проверить комплект восстановления", "ZIP совпадает с локальными установленными файлами. Это не подтверждает издателя.", "ZIP отличается от локальных файлов или нет эталона. Не запускайте его.", "Совпадает", "Отличается или неизвестно");
        Add("ja", "回復キットを検査", "ZIP はローカルのインストール済みファイルと一致します。発行元の認証ではありません。", "ZIP がローカルファイルと異なるか、基準がありません。実行しないでください。", "一致", "相違または不明");
        Add("pt", "Inspecionar kit de recuperação", "O ZIP corresponde aos ficheiros instalados localmente. Não autentica o editor.", "O ZIP difere dos ficheiros locais ou falta a referência. Não o execute.", "Corresponde", "Diferente ou desconhecido");
        Add("tr", "Kurtarma kitini incele", "ZIP yerel kurulu dosyalarla eşleşiyor. Yayıncı kimliği doğrulanmış değildir.", "ZIP yerel dosyalardan farklı veya referans yok. Çalıştırmayın.", "Eşleşiyor", "Farklı veya bilinmiyor");
        Add("ar", "فحص حزمة الاسترداد", "يتطابق ZIP مع الملفات المثبتة محليًا. هذا لا يوثق هوية الناشر.", "يختلف ZIP عن الملفات المحلية أو لا يوجد مرجع. لا تشغّله.", "مطابق", "مختلف أو غير معروف");
        Add("hi", "रिकवरी किट जाँचें", "ZIP स्थानीय स्थापित फ़ाइलों से मेल खाता है। यह प्रकाशक का प्रमाणीकरण नहीं है।", "ZIP स्थानीय फ़ाइलों से अलग है या संदर्भ उपलब्ध नहीं है। इसे न चलाएँ।", "मेल खाता है", "अलग या अज्ञात");
        void Add(string language, string value0, string value1, string value2, string value3, string value4)
        {
            var catalog = LanguageService.AllTranslations[language];
            catalog.Add("Recovery_InspectKit", value0);
            catalog.Add("Recovery_KitMatchesInstalled", value1);
            catalog.Add("Recovery_KitDiffersInstalled", value2);
            catalog.Add("Recovery_KitEntryMatch", value3);
            catalog.Add("Recovery_KitEntryDifferent", value4);
        }
    }
}
