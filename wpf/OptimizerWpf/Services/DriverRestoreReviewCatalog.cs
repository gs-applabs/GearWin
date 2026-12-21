using System.Runtime.CompilerServices;
namespace OptimizerWpf.Services;
internal static class DriverRestoreReviewCatalog
{
    [ModuleInitializer]
    internal static void Register()
    {
        Add("el", "Επαληθεύτηκε η ακεραιότητα του manifest, όχι η καταλληλότητα για κάθε συσκευή.", "Παλιό αντίγραφο χωρίς αρχικό manifest. Ελέγχθηκε μόνο το τρέχον περιεχόμενο, όχι η προέλευση.");
        Add("en", "Manifest integrity verified, not suitability for every device.", "Legacy backup without an original manifest. Only current contents were checked, not provenance.");
        Add("de", "Manifestintegrität geprüft, nicht die Eignung für jedes Gerät.", "Alte Sicherung ohne ursprüngliches Manifest. Nur der aktuelle Inhalt wurde geprüft, nicht die Herkunft.");
        Add("fr", "Intégrité du manifeste vérifiée, pas la compatibilité avec chaque périphérique.", "Ancienne sauvegarde sans manifeste original. Seul le contenu actuel a été vérifié, pas la provenance.");
        Add("es", "Integridad del manifiesto verificada, no la idoneidad para cada dispositivo.", "Copia antigua sin manifiesto original. Solo se comprobó el contenido actual, no su procedencia.");
        Add("it", "Integrità del manifesto verificata, non l’idoneità per ogni dispositivo.", "Backup precedente senza manifesto originale. Verificato solo il contenuto attuale, non la provenienza.");
        Add("pt", "Integridade do manifesto verificada, não a adequação a cada dispositivo.", "Cópia antiga sem manifesto original. Apenas o conteúdo atual foi verificado, não a origem.");
        Add("ru", "Целостность манифеста проверена, совместимость с каждым устройством — нет.", "Старая копия без исходного манифеста. Проверено только текущее содержимое, не происхождение.");
        Add("tr", "Manifest bütünlüğü doğrulandı, her aygıta uygunluk değil.", "Özgün manifesti olmayan eski yedek. Yalnızca mevcut içerik denetlendi, kaynak değil.");
        Add("zh", "已验证清单完整性，未验证对每个设备的适用性。", "旧备份没有原始清单。仅检查当前内容，未验证来源。");
        Add("ja", "マニフェストの整合性を確認済み。各デバイスへの適合性は未確認。", "元のマニフェストがない旧バックアップです。現在の内容のみ確認し、出所は未確認です。");
        Add("ko", "매니페스트 무결성 확인 완료. 각 장치의 적합성은 확인되지 않았습니다.", "원본 매니페스트가 없는 이전 백업입니다. 현재 내용만 확인했으며 출처는 확인하지 않았습니다.");
        Add("ar", "تم التحقق من سلامة البيان، وليس ملاءمة كل جهاز.", "نسخة قديمة بلا بيان أصلي. تم فحص المحتوى الحالي فقط، لا مصدره.");
        Add("hi", "मैनिफेस्ट की अखंडता सत्यापित है, हर डिवाइस के लिए उपयुक्तता नहीं।", "मूल मैनिफेस्ट के बिना पुराना बैकअप। केवल वर्तमान सामग्री जाँची गई है, स्रोत नहीं।");
        void Add(string language, string manifest, string legacy)
        {
            var catalog = LanguageService.AllTranslations[language];
            catalog.Add("Drv_ReviewManifest", manifest);
            catalog.Add("Drv_ReviewLegacy", legacy);
        }
    }
}
