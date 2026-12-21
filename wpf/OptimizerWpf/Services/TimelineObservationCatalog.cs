using System.Runtime.CompilerServices;
namespace OptimizerWpf.Services;
internal static class TimelineObservationCatalog
{
    [ModuleInitializer]
    internal static void Register()
    {
        string[] keys = { "Timeline_DayCounts", "Timeline_AllDays", "Timeline_Limited", "Timeline_ObservationScope" };
        Add("el", new[] { "Καταγεγραμμένα συμβάντα ανά ημέρα", "Όλες οι ημέρες", "Όριο ανάγνωσης. Τα πλήθη είναι μερικά.", "Τοπικά συμβάντα 30 ημερών. Εγκαταστάσεις έως 48 ώρες πριν δείχνουν χρονική σχέση, όχι αιτία. Δεν αποστέλλονται δεδομένα." });
        Add("en", new[] { "Recorded events by day", "All days", "Read limit reached. Counts are partial.", "Local events over 30 days. Installations up to 48 hours earlier show a temporal link, not a cause. No data is sent." });
        Add("de", new[] { "Erfasste Ereignisse pro Tag", "Alle Tage", "Leselimit erreicht. Anzahl unvollständig.", "Lokale Ereignisse der letzten 30 Tage. Installationen bis zu 48 Stunden zuvor zeigen einen zeitlichen Zusammenhang, keine Ursache. Keine Datenübertragung." });
        Add("fr", new[] { "Événements enregistrés par jour", "Tous les jours", "Limite de lecture atteinte. Comptages partiels.", "Événements locaux des 30 derniers jours. Les installations dans les 48 heures précédentes indiquent un lien temporel, pas une cause. Aucune donnée envoyée." });
        Add("es", new[] { "Eventos registrados por día", "Todos los días", "Límite de lectura alcanzado. Recuentos parciales.", "Eventos locales de los últimos 30 días. Las instalaciones hasta 48 horas antes indican una relación temporal, no una causa. No se envían datos." });
        Add("it", new[] { "Eventi registrati per giorno", "Tutti i giorni", "Limite di lettura raggiunto. Conteggi parziali.", "Eventi locali degli ultimi 30 giorni. Installazioni fino a 48 ore prima indicano un legame temporale, non una causa. Nessun dato inviato." });
        Add("pt", new[] { "Eventos registados por dia", "Todos os dias", "Limite de leitura atingido. Contagens parciais.", "Eventos locais dos últimos 30 dias. Instalações até 48 horas antes indicam uma relação temporal, não uma causa. Nenhum dado enviado." });
        Add("ru", new[] { "Записанные события по дням", "Все дни", "Достигнут предел чтения. Подсчёты неполные.", "Локальные события за последние 30 дней. Установки за предыдущие 48 часов показывают временную связь, а не причину. Данные не отправляются." });
        Add("tr", new[] { "Güne göre kaydedilen olaylar", "Tüm günler", "Okuma sınırına ulaşıldı. Sayılar kısmi.", "Son 30 günün yerel olayları. Önceki 48 saatteki kurulumlar zamansal ilişkiyi gösterir, nedeni değil. Veri gönderilmez." });
        Add("zh", new[] { "每日记录的事件", "所有日期", "已达读取上限。计数不完整。", "最近30天的本地事件。此前48小时内的安装只表示时间关联，而非原因。不发送数据。" });
        Add("ja", new[] { "日別の記録イベント", "すべての日", "読み取り上限に達しました。件数は一部です。", "過去30日間のローカルイベント。48時間以内に先行したインストールは時間的関連を示すだけで、原因ではありません。データ送信は行いません。" });
        Add("ko", new[] { "일별 기록된 이벤트", "모든 날짜", "읽기 한도에 도달했습니다. 집계는 일부입니다.", "최근 30일의 로컬 이벤트입니다. 이전 48시간 내 설치는 시간적 관련성을 나타낼 뿐 원인은 아닙니다. 데이터를 전송하지 않습니다." });
        Add("ar", new[] { "الأحداث المسجلة حسب اليوم", "كل الأيام", "تم بلوغ حد القراءة. الأعداد جزئية.", "الأحداث المحلية خلال آخر 30 يومًا. تشير عمليات التثبيت خلال 48 ساعة سابقة إلى ارتباط زمني وليس سببًا. لا تُرسل البيانات." });
        Add("hi", new[] { "दिन के अनुसार दर्ज इवेंट", "सभी दिन", "पढ़ने की सीमा पूरी हुई। गणना आंशिक है।", "पिछले 30 दिनों के स्थानीय इवेंट। पहले के 48 घंटों में इंस्टॉलेशन केवल समय संबंध दिखाता है, कारण नहीं। डेटा नहीं भेजा जाता।" });
        void Add(string language, string[] values)
        {
            var catalog = LanguageService.AllTranslations[language];
            for (int i = 0; i < keys.Length; i++) catalog.Add(keys[i], values[i]);
        }
    }
}
