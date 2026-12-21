using System.Runtime.CompilerServices;
namespace OptimizerWpf.Services;
internal static class IncidentArchiveCatalog
{
    [ModuleInitializer]
    internal static void Register()
    {
        string[] keys = { "Timeline_ArchiveRetention", "Timeline_ArchiveSave", "Timeline_ArchiveConsent", "Timeline_ArchiveStatus", "Timeline_ArchiveUnavailable", "Timeline_ArchiveReplay" };
        Add("el", new[] { "Διατήρηση (ημέρες)", "Αποθήκευση τοπικών παρατηρήσεων", "Να αποθηκευτούν τοπικά οι ήδη παρατηρηθείσες μετρήσεις, τα ονόματα και τα PID διεργασιών; Δεν ξεκινά συνεχής καταγραφή. Η αποθήκευση αφαιρεί ληγμένες εγγραφές.", "Τοπικές συνεδρίες: {0} · διατήρηση {1} ημερών, έως 8 συνεδρίες.", "Το αρχείο παρατηρήσεων δεν είναι διαθέσιμο. Δεν αντικαταστάθηκε.", "Από αποθηκευμένη συνεδρία" });
        Add("en", new[] { "Retention (days)", "Save local observations", "Save the already observed measurements, process names and PIDs locally? This does not start continuous recording. Saving prunes expired entries.", "Local sessions: {0} · {1}-day retention, up to 8 sessions.", "Observation archive unavailable. It was not replaced.", "From a saved session" });
        Add("de", new[] { "Aufbewahrung (Tage)", "Lokale Beobachtungen speichern", "Bereits erfasste Messwerte, Prozessnamen und PIDs lokal speichern? Keine kontinuierliche Aufzeichnung. Abgelaufene Einträge werden beim Speichern entfernt.", "Lokale Sitzungen: {0} · {1} Tage, bis zu 8 Sitzungen.", "Beobachtungsarchiv nicht verfügbar. Es wurde nicht ersetzt.", "Aus gespeicherter Sitzung" });
        Add("fr", new[] { "Conservation (jours)", "Enregistrer les observations locales", "Enregistrer localement les mesures déjà observées, noms et PID des processus ? Aucun enregistrement continu. Les entrées expirées sont purgées à l’enregistrement.", "Sessions locales : {0} · conservation {1} jours, 8 sessions maximum.", "Archive indisponible. Elle n’a pas été remplacée.", "Session enregistrée" });
        Add("es", new[] { "Retención (días)", "Guardar observaciones locales", "¿Guardar localmente las mediciones ya observadas, nombres de procesos y PID? No inicia registro continuo. Al guardar se eliminan entradas caducadas.", "Sesiones locales: {0} · retención {1} días, hasta 8 sesiones.", "Archivo no disponible. No se reemplazó.", "De una sesión guardada" });
        Add("it", new[] { "Conservazione (giorni)", "Salva osservazioni locali", "Salvare localmente misure già osservate, nomi e PID dei processi? Nessuna registrazione continua. Il salvataggio rimuove le voci scadute.", "Sessioni locali: {0} · conservazione {1} giorni, fino a 8 sessioni.", "Archivio non disponibile. Non è stato sostituito.", "Da sessione salvata" });
        Add("pt", new[] { "Retenção (dias)", "Guardar observações locais", "Guardar localmente medições já observadas, nomes e PID dos processos? Não inicia registo contínuo. Guardar elimina entradas expiradas.", "Sessões locais: {0} · retenção de {1} dias, até 8 sessões.", "Arquivo indisponível. Não foi substituído.", "De uma sessão guardada" });
        Add("ru", new[] { "Хранение (дни)", "Сохранить локальные наблюдения", "Сохранить локально уже полученные измерения, имена и PID процессов? Непрерывная запись не запускается. При сохранении удаляются просроченные записи.", "Локальные сеансы: {0} · хранение {1} дн., до 8 сеансов.", "Архив недоступен. Он не был заменён.", "Из сохранённого сеанса" });
        Add("tr", new[] { "Saklama (gün)", "Yerel gözlemleri kaydet", "Önceden gözlenen ölçümler, işlem adları ve PID değerleri yerel olarak kaydedilsin mi? Sürekli kayıt başlamaz. Kaydetme süresi dolan kayıtları temizler.", "Yerel oturumlar: {0} · {1} gün, en fazla 8 oturum.", "Gözlem arşivi kullanılamıyor. Değiştirilmedi.", "Kaydedilmiş oturumdan" });
        Add("zh", new[] { "保留（天）", "保存本地观测", "在本地保存已经观测到的测量值、进程名和 PID？不会启动持续记录。保存时清除过期记录。", "本地会话：{0} · 保留 {1} 天，最多8个会话。", "观测存档不可用，未替换。", "来自已保存会话" });
        Add("ja", new[] { "保持（日）", "ローカル観測を保存", "既に観測した測定値、プロセス名、PIDをローカル保存しますか？連続記録は開始しません。保存時に期限切れ記録を除きます。", "ローカルセッション：{0} · {1}日保持、最大8セッション。", "観測アーカイブを利用できません。置換していません。", "保存済みセッションから" });
        Add("ko", new[] { "보존 (일)", "로컬 관측 저장", "이미 관측된 측정값, 프로세스 이름과 PID를 로컬에 저장할까요? 연속 기록은 시작하지 않습니다. 저장 시 만료된 항목을 정리합니다.", "로컬 세션: {0} · {1}일 보존, 최대 8개 세션.", "관측 아카이브를 사용할 수 없습니다. 교체하지 않았습니다.", "저장된 세션에서" });
        Add("ar", new[] { "الاحتفاظ (أيام)", "حفظ المشاهدات محليًا", "هل تحفظ القياسات المرصودة سابقًا وأسماء العمليات ومعرّفات PID محليًا؟ لا يبدأ التسجيل المستمر. يزيل الحفظ السجلات المنتهية.", "الجلسات المحلية: {0} · الاحتفاظ {1} يومًا، حتى 8 جلسات.", "أرشيف المشاهدات غير متاح. لم يُستبدل.", "من جلسة محفوظة" });
        Add("hi", new[] { "अवधि (दिन)", "स्थानीय अवलोकन सहेजें", "पहले से देखे गए मापन, प्रक्रिया नाम और PID स्थानीय रूप से सहेजें? निरंतर रिकॉर्डिंग शुरू नहीं होगी। सहेजने पर समाप्त प्रविष्टियाँ हटती हैं।", "स्थानीय सत्र: {0} · {1} दिन, अधिकतम 8 सत्र।", "अवलोकन संग्रह उपलब्ध नहीं है। उसे बदला नहीं गया।", "सहेजे गए सत्र से" });
        void Add(string language, string[] values)
        {
            var catalog = LanguageService.AllTranslations[language];
            for (int i = 0; i < keys.Length; i++) catalog.Add(keys[i], values[i]);
        }
    }
}
