using System.Runtime.CompilerServices;
namespace OptimizerWpf.Services;
internal static class CpuBenchmarkHistoryCatalog
{
    [ModuleInitializer]
    internal static void Register()
    {
        LanguageService.AllTranslations["el"].Add("CpuBench_ProfileComparison", "Σύγκριση τοπικού ιστορικού με ίδιο αναφερόμενο προφίλ CPU, λειτουργικού και runtime· όχι μοναδική ταυτότητα υλικού ή ίδια συνθήκη φόρτου.");
        LanguageService.AllTranslations["en"].Add("CpuBench_ProfileComparison", "Local history comparison with matching reported CPU, OS and runtime profile; not a unique hardware identity or identical load.");
        LanguageService.AllTranslations["de"].Add("CpuBench_ProfileComparison", "Lokaler Verlaufsvergleich bei gleichem gemeldeten CPU-, Betriebssystem- und Laufzeitprofil; keine eindeutige Hardwareidentität oder gleiche Last.");
        LanguageService.AllTranslations["fr"].Add("CpuBench_ProfileComparison", "Comparaison de l’historique local avec le même profil CPU, système et runtime déclaré ; ni identité matérielle unique ni charge identique.");
        LanguageService.AllTranslations["es"].Add("CpuBench_ProfileComparison", "Comparación del historial local con el mismo perfil declarado de CPU, sistema y runtime; no identidad única ni carga idéntica.");
        LanguageService.AllTranslations["it"].Add("CpuBench_ProfileComparison", "Confronto della cronologia locale con lo stesso profilo CPU, sistema e runtime dichiarato; non identità hardware univoca o carico identico.");
        LanguageService.AllTranslations["pt"].Add("CpuBench_ProfileComparison", "Comparação do histórico local com o mesmo perfil declarado de CPU, sistema e runtime; não é uma identidade única nem carga idêntica.");
        LanguageService.AllTranslations["ru"].Add("CpuBench_ProfileComparison", "Сравнение локальной истории при совпадении сообщённого профиля ЦП, ОС и среды выполнения; не уникальная идентичность устройства или одинаковая нагрузка.");
        LanguageService.AllTranslations["tr"].Add("CpuBench_ProfileComparison", "Bildirilen CPU, işletim sistemi ve çalışma zamanı profili eşleşen yerel geçmiş karşılaştırması; benzersiz donanım kimliği veya aynı yük değildir.");
        LanguageService.AllTranslations["zh"].Add("CpuBench_ProfileComparison", "本地历史比较使用报告的相同 CPU、操作系统及运行时配置；不代表唯一硬件身份或相同负载。");
        LanguageService.AllTranslations["ja"].Add("CpuBench_ProfileComparison", "報告された CPU、OS、ランタイムのプロファイルが一致するローカル履歴比較です。固有のハードウェア識別や同一負荷を保証しません。");
        LanguageService.AllTranslations["ko"].Add("CpuBench_ProfileComparison", "보고된 CPU, OS 및 런타임 프로필이 일치하는 로컬 기록 비교이며 고유 하드웨어 식별 또는 동일 부하를 의미하지 않습니다.");
        LanguageService.AllTranslations["ar"].Add("CpuBench_ProfileComparison", "مقارنة السجل المحلي مع تطابق ملف المعالج والنظام وبيئة التشغيل المُبلغ عنها؛ لا تعني هوية عتاد فريدة أو حملاً متطابقاً.");
        LanguageService.AllTranslations["hi"].Add("CpuBench_ProfileComparison", "समान रिपोर्ट किए गए CPU, OS और रनटाइम प्रोफ़ाइल का स्थानीय इतिहास तुलना; विशिष्ट हार्डवेयर पहचान या समान लोड नहीं।");
    }
}
