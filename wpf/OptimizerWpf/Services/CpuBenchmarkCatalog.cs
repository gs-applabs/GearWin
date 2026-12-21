using System.Runtime.CompilerServices;
namespace OptimizerWpf.Services;
internal static class CpuBenchmarkCatalog
{
    [ModuleInitializer]
    internal static void Register()
    {
        Add("el", "Δοκιμή CPU — SHA-256", "Ένα νήμα, 512 MiB κατακερματισμού στη μνήμη. Απαιτείται διαθέσιμη θερμοκρασία CPU κάτω από 85 °C. Ενδεικτική σύγκριση, όχι γενική βαθμολογία ή FPS.", "Απαιτείται έγκυρη θερμοκρασία CPU. Η δοκιμή σταμάτησε.", "Η δοκιμή CPU σταμάτησε: {0} °C, όριο {1} °C.", "Η δοκιμή διακόπηκε λόγω χρόνου ή αλλαγής τοπολογίας.");
        Add("en", "CPU benchmark — SHA-256", "One worker, 512 MiB of in-memory hashing. CPU temperature below 85 °C must be available. Indicative comparison, not a general score or FPS.", "A valid CPU temperature is required. Benchmark stopped.", "CPU benchmark stopped: {0} °C, limit {1} °C.", "Benchmark interrupted by time limit or topology change.");
        Add("de", "CPU-Test — SHA-256", "Ein Worker, 512 MiB Hashing im Speicher. CPU-Temperatur unter 85 °C erforderlich. Indikativer Vergleich, keine Gesamtwertung oder FPS.", "Gültige CPU-Temperatur erforderlich. Test gestoppt.", "CPU-Test gestoppt: {0} °C, Grenzwert {1} °C.", "Test durch Zeitlimit oder Topologieänderung unterbrochen.");
        Add("fr", "Test CPU — SHA-256", "Un worker, 512 Mio de hachage en mémoire. Température CPU sous 85 °C requise. Comparaison indicative, pas de score global ni FPS.", "Une température CPU valide est requise. Test arrêté.", "Test CPU arrêté : {0} °C, limite {1} °C.", "Test interrompu par la durée limite ou un changement de topologie.");
        Add("es", "Prueba CPU — SHA-256", "Un hilo, 512 MiB de hash en memoria. Se requiere temperatura CPU inferior a 85 °C. Comparación indicativa, no puntuación general ni FPS.", "Se requiere temperatura CPU válida. Prueba detenida.", "Prueba CPU detenida: {0} °C, límite {1} °C.", "Prueba interrumpida por tiempo límite o cambio de topología.");
        Add("it", "Test CPU — SHA-256", "Un worker, 512 MiB di hashing in memoria. Temperatura CPU sotto 85 °C richiesta. Confronto indicativo, non punteggio generale o FPS.", "Temperatura CPU valida necessaria. Test interrotto.", "Test CPU interrotto: {0} °C, limite {1} °C.", "Test interrotto per limite temporale o cambio di topologia.");
        Add("pt", "Teste CPU — SHA-256", "Um worker, 512 MiB de hashing em memória. Requer temperatura CPU abaixo de 85 °C. Comparação indicativa, não pontuação geral nem FPS.", "É necessária temperatura CPU válida. Teste interrompido.", "Teste CPU interrompido: {0} °C, limite {1} °C.", "Teste interrompido por limite temporal ou mudança de topologia.");
        Add("ru", "Тест CPU — SHA-256", "Один поток, 512 МиБ хеширования в памяти. Нужна температура CPU ниже 85 °C. Ориентировочное сравнение, не общий рейтинг и не FPS.", "Нужна достоверная температура CPU. Тест остановлен.", "Тест CPU остановлен: {0} °C, предел {1} °C.", "Тест прерван по времени или изменению топологии.");
        Add("tr", "CPU testi — SHA-256", "Tek iş parçacığı, bellekte 512 MiB özetleme. CPU sıcaklığı 85 °C altında olmalı. Gösterge niteliğinde karşılaştırma, genel puan veya FPS değil.", "Geçerli CPU sıcaklığı gerekli. Test durdu.", "CPU testi durdu: {0} °C, sınır {1} °C.", "Süre sınırı veya topoloji değişikliği testi durdurdu.");
        Add("zh", "CPU 测试 — SHA-256", "单工作线程，内存中哈希 512 MiB。必须能读取低于 85 °C 的 CPU 温度。仅供比较，不是综合评分或 FPS。", "需要有效 CPU 温度。测试停止。", "CPU 测试停止：{0} °C，上限 {1} °C。", "因时间限制或拓扑变化中断测试。");
        Add("ja", "CPU テスト — SHA-256", "1 ワーカー、メモリ内 512 MiB のハッシュ処理。85 °C 未満の CPU 温度が必要。参考比較であり総合スコアや FPS ではありません。", "有効な CPU 温度が必要です。テスト停止。", "CPU テスト停止：{0} °C、上限 {1} °C。", "時間制限またはトポロジー変更でテスト中断。");
        Add("ko", "CPU 테스트 — SHA-256", "단일 작업자, 메모리 내 512 MiB 해싱. 85 °C 미만 CPU 온도 확인 필요. 참고 비교이며 종합 점수나 FPS가 아닙니다.", "유효한 CPU 온도가 필요합니다. 테스트 중지.", "CPU 테스트 중지: {0} °C, 한계 {1} °C.", "시간 제한 또는 토폴로지 변경으로 테스트 중단.");
        Add("ar", "اختبار المعالج — SHA-256", "عامل واحد، تجزئة 512 MiB في الذاكرة. يلزم قياس حرارة المعالج دون 85 °C. مقارنة استرشادية لا درجة عامة أو FPS.", "يلزم قياس صالح لحرارة المعالج. توقف الاختبار.", "توقف اختبار المعالج: {0} °C، الحد {1} °C.", "توقف الاختبار بسبب حد الوقت أو تغير البنية.");
        Add("hi", "CPU परीक्षण — SHA-256", "एक वर्कर, मेमोरी में 512 MiB हैशिंग। 85 °C से कम CPU तापमान उपलब्ध होना चाहिए। सांकेतिक तुलना, सामान्य स्कोर या FPS नहीं।", "वैध CPU तापमान आवश्यक है। परीक्षण रुका।", "CPU परीक्षण रुका: {0} °C, सीमा {1} °C।", "समय सीमा या टोपोलॉजी बदलाव से परीक्षण रुका।");
        void Add(string language, string title, string description, string required, string stop, string interrupted)
        {
            var catalog = LanguageService.AllTranslations[language];
            catalog.Add("CpuBench_Title", title);
            catalog.Add("CpuBench_Description", description);
            catalog.Add("CpuBench_SensorRequired", required);
            catalog.Add("CpuBench_ThermalStop", stop);
            catalog.Add("CpuBench_Interrupted", interrupted);
        }
    }
}
