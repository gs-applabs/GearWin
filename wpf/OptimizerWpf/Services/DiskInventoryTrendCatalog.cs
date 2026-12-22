using System.Runtime.CompilerServices;
namespace OptimizerWpf.Services;
internal static class DiskInventoryTrendCatalog
{
    [ModuleInitializer]
    internal static void Register()
    {
        Add("el", "Μεταβολή παρατηρούμενου μεγέθους από {0}: {1}, αρχεία {2}.", "Η πρώτη συγκρίσιμη απογραφή αποθηκεύτηκε.", "Δεν ενημερώθηκε το ιστορικό: ελλιπής ή μη ταυτοποιημένη απογραφή, ή αδυναμία αποθήκευσης.", "Μεγαλύτερη παρατηρούμενη μεταβολή μεταξύ κοινών φακέλων της περιορισμένης λίστας: {0} · {1}. Δεν αποδεικνύει διαγραφή ή αιτία.");
        Add("en", "Observed size change since {0}: {1}, files {2}.", "First comparable inventory saved.", "History not updated: incomplete or unidentified inventory, or saving unavailable.", "Largest observed change among folders present in both bounded lists: {0} · {1}. Not proof of deletion or cause.");
        Add("de", "Beobachtete Größenänderung seit {0}: {1}, Dateien {2}.", "Erste vergleichbare Bestandsaufnahme gespeichert.", "Verlauf nicht aktualisiert: unvollständiger oder nicht identifizierter Bestand oder Speichern nicht möglich.", "Größte beobachtete Änderung bei Ordnern in beiden begrenzten Listen: {0} · {1}. Kein Nachweis einer Löschung oder Ursache.");
        Add("fr", "Variation de taille observée depuis {0} : {1}, fichiers {2}.", "Premier inventaire comparable enregistré.", "Historique non actualisé : inventaire incomplet ou non identifié, ou enregistrement indisponible.", "Plus grande variation observée parmi les dossiers communs aux deux listes limitées : {0} · {1}. Ne prouve ni suppression ni cause.");
        Add("es", "Cambio de tamaño observado desde {0}: {1}, archivos {2}.", "Primer inventario comparable guardado.", "Historial no actualizado: inventario incompleto o no identificado, o guardado no disponible.", "Mayor cambio observado entre carpetas presentes en ambas listas limitadas: {0} · {1}. No demuestra eliminación ni causa.");
        Add("it", "Variazione di dimensione osservata da {0}: {1}, file {2}.", "Primo inventario comparabile salvato.", "Cronologia non aggiornata: inventario incompleto o non identificato, oppure salvataggio non disponibile.", "Variazione maggiore osservata tra cartelle presenti in entrambe le liste limitate: {0} · {1}. Non prova eliminazione o causa.");
        Add("pt", "Alteração de tamanho observada desde {0}: {1}, ficheiros {2}.", "Primeiro inventário comparável guardado.", "Histórico não atualizado: inventário incompleto ou não identificado, ou gravação indisponível.", "Maior alteração observada entre pastas presentes nas duas listas limitadas: {0} · {1}. Não prova eliminação nem causa.");
        Add("ru", "Изменение наблюдаемого размера с {0}: {1}, файлов {2}.", "Первая сопоставимая инвентаризация сохранена.", "История не обновлена: неполная или неопознанная инвентаризация либо запись недоступна.", "Наибольшее наблюдаемое изменение среди папок в обоих ограниченных списках: {0} · {1}. Не доказывает удаление или причину.");
        Add("tr", "{0} tarihinden beri gözlenen boyut değişimi: {1}, dosyalar {2}.", "İlk karşılaştırılabilir envanter kaydedildi.", "Geçmiş güncellenmedi: eksik veya tanımlanmamış envanter ya da kayıt kullanılamıyor.", "Her iki sınırlı listede bulunan klasörlerde gözlenen en büyük değişim: {0} · {1}. Silme veya neden kanıtı değildir.");
        Add("zh", "自 {0} 起观测到的大小变化：{1}，文件 {2}。", "已保存首次可比清单。", "历史未更新：清单不完整或无法识别，或无法保存。", "两个有限列表中共同文件夹的最大观测变化：{0} · {1}。不能证明删除或原因。");
        Add("ja", "{0} 以降の観測サイズ変化：{1}、ファイル {2}。", "最初の比較可能なインベントリを保存しました。", "履歴未更新：インベントリが不完全、識別不能、または保存不可。", "両方の制限付きリストに含まれるフォルダーの最大観測変化：{0} · {1}。削除や原因の証明ではありません。");
        Add("ko", "{0} 이후 관측 크기 변화: {1}, 파일 {2}.", "첫 비교 가능한 인벤토리를 저장했습니다.", "기록 미갱신: 불완전하거나 식별되지 않은 인벤토리 또는 저장 불가.", "두 제한된 목록에 모두 있는 폴더의 최대 관측 변화: {0} · {1}. 삭제나 원인을 증명하지 않습니다.");
        Add("ar", "تغير الحجم المرصود منذ {0}: {1}، الملفات {2}.", "تم حفظ أول جرد قابل للمقارنة.", "لم يُحدّث السجل: جرد غير مكتمل أو غير محدد، أو تعذر الحفظ.", "أكبر تغير مرصود بين المجلدات المشتركة في القائمتين المحدودتين: {0} · {1}. لا يثبت الحذف أو السبب.");
        Add("hi", "{0} से देखे गए आकार में बदलाव: {1}, फ़ाइलें {2}।", "पहली तुलनीय सूची सहेजी गई।", "इतिहास अपडेट नहीं हुआ: अधूरी या अज्ञात सूची, या सहेजना उपलब्ध नहीं।", "दोनों सीमित सूचियों में मौजूद फ़ोल्डरों में सबसे बड़ा देखा गया बदलाव: {0} · {1}। यह हटाने या कारण का प्रमाण नहीं है।");
        void Add(string language, string delta, string first, string unavailable, string matched)
        {
            var catalog = LanguageService.AllTranslations[language];
            catalog.Add("Drill_TrendDelta", delta);
            catalog.Add("Drill_TrendFirst", first);
            catalog.Add("Drill_TrendUnavailable", unavailable);
            catalog.Add("Drill_TrendMatched", matched);
            catalog.Add("Drill_TrendHistory", language switch
            {
                "el" => "Ιστορικό συγκρίσιμων απογραφών",
                "en" => "Comparable inventory history",
                "de" => "Verlauf vergleichbarer Bestandsaufnahmen",
                "fr" => "Historique des inventaires comparables",
                "es" => "Historial de inventarios comparables",
                "it" => "Cronologia degli inventari comparabili",
                "pt" => "Histórico de inventários comparáveis",
                "ru" => "История сопоставимых инвентаризаций",
                "tr" => "Karşılaştırılabilir envanter geçmişi",
                "zh" => "可比清单历史",
                "ja" => "比較可能なインベントリ履歴",
                "ko" => "비교 가능한 인벤토리 기록",
                "ar" => "سجل عمليات الجرد القابلة للمقارنة",
                "hi" => "तुलनीय इन्वेंट्री का इतिहास",
                _ => "Comparable inventory history"
            });
        }
    }
}
