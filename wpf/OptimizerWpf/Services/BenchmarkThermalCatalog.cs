using System.Runtime.CompilerServices;
namespace OptimizerWpf.Services;
internal static class BenchmarkThermalCatalog
{
    [ModuleInitializer]
    internal static void Register()
    {
        Add("el", "Η δοκιμή σταμάτησε: θερμοκρασία δίσκου {0} °C, όριο {1} °C.", "Θερμικές μετρήσεις {0}/{1} · μέγιστη παρατηρηθείσα: {2}. Τα κενά δεν πιστοποιούν ασφαλή θερμοκρασία.");
        Add("en", "Benchmark stopped: disk temperature {0} °C, limit {1} °C.", "Thermal readings {0}/{1} · highest observed: {2}. Missing readings do not establish safe temperature.");
        Add("de", "Test gestoppt: Datenträgertemperatur {0} °C, Grenzwert {1} °C.", "Temperaturmessungen {0}/{1} · höchster Messwert: {2}. Fehlende Werte belegen keine sichere Temperatur.");
        Add("fr", "Test arrêté : température du disque {0} °C, limite {1} °C.", "Mesures thermiques {0}/{1} · maximum observé : {2}. Les valeurs manquantes ne prouvent pas une température sûre.");
        Add("es", "Prueba detenida: temperatura del disco {0} °C, límite {1} °C.", "Lecturas térmicas {0}/{1} · máxima observada: {2}. Las lecturas ausentes no garantizan una temperatura segura.");
        Add("it", "Test interrotto: temperatura disco {0} °C, limite {1} °C.", "Letture termiche {0}/{1} · massimo osservato: {2}. Le letture mancanti non provano una temperatura sicura.");
        Add("pt", "Teste interrompido: temperatura do disco {0} °C, limite {1} °C.", "Leituras térmicas {0}/{1} · máxima observada: {2}. Leituras em falta não comprovam temperatura segura.");
        Add("ru", "Тест остановлен: температура диска {0} °C, предел {1} °C.", "Измерения температуры {0}/{1} · максимум: {2}. Отсутствие измерений не подтверждает безопасную температуру.");
        Add("tr", "Test durduruldu: disk sıcaklığı {0} °C, sınır {1} °C.", "Sıcaklık ölçümleri {0}/{1} · gözlenen en yüksek: {2}. Eksik ölçümler güvenli sıcaklığı kanıtlamaz.");
        Add("zh", "测试已停止：磁盘温度 {0} °C，限制 {1} °C。", "温度读数 {0}/{1} · 观测最高值：{2}。缺失读数不能证明温度安全。");
        Add("ja", "テスト停止：ディスク温度 {0} °C、上限 {1} °C。", "温度測定 {0}/{1} · 観測最高値：{2}。欠測は安全な温度を証明しません。");
        Add("ko", "테스트 중지: 디스크 온도 {0} °C, 한계 {1} °C.", "온도 측정 {0}/{1} · 관측 최고값: {2}. 누락된 측정은 안전한 온도를 입증하지 않습니다.");
        Add("ar", "توقف الاختبار: حرارة القرص {0} °C، الحد {1} °C.", "قراءات الحرارة {0}/{1} · أعلى قيمة مرصودة: {2}. القراءات المفقودة لا تثبت سلامة الحرارة.");
        Add("hi", "परीक्षण रुका: डिस्क तापमान {0} °C, सीमा {1} °C।", "तापमान मापन {0}/{1} · अधिकतम देखा गया: {2}। अनुपलब्ध मापन सुरक्षित तापमान सिद्ध नहीं करते।");
        void Add(string language, string stop, string coverage)
        {
            var catalog = LanguageService.AllTranslations[language];
            catalog.Add("Benchmark_ThermalStop", stop);
            catalog.Add("Benchmark_ThermalCoverage", coverage);
        }
    }
}
