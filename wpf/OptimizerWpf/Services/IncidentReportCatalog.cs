using System.Runtime.CompilerServices;
namespace OptimizerWpf.Services;
internal static class IncidentReportCatalog
{
    [ModuleInitializer]
    internal static void Register()
    {
        LanguageService.AllTranslations["el"].Add("Timeline_ExportScope", "Εξαγωγή των εμφανιζόμενων προβλημάτων και συγκριτικών μετρήσεων χωρίς περιγραφές συμβάντων, ονόματα διεργασιών ή PID. Τα άγνωστα στοιχεία παραμένουν άγνωστα. Συνέχεια;");
        LanguageService.AllTranslations["en"].Add("Timeline_ExportScope", "Export visible problems and comparative measurements without event descriptions, process names or PIDs. Unknown evidence stays unknown. Continue?");
        LanguageService.AllTranslations["de"].Add("Timeline_ExportScope", "Sichtbare Probleme und Vergleichsmessungen ohne Ereignisbeschreibungen, Prozessnamen oder PIDs exportieren. Unbekannte Daten bleiben unbekannt. Fortfahren?");
        LanguageService.AllTranslations["fr"].Add("Timeline_ExportScope", "Exporter les problèmes visibles et les mesures comparatives sans descriptions d’événements, noms de processus ni PID. Les données inconnues restent inconnues. Continuer ?");
        LanguageService.AllTranslations["es"].Add("Timeline_ExportScope", "Exportar problemas visibles y mediciones comparativas sin descripciones de eventos, nombres de procesos ni PID. Los datos desconocidos siguen siendo desconocidos. ¿Continuar?");
        LanguageService.AllTranslations["it"].Add("Timeline_ExportScope", "Esportare problemi visibili e misure comparative senza descrizioni degli eventi, nomi dei processi o PID. I dati sconosciuti restano tali. Continuare?");
        LanguageService.AllTranslations["pt"].Add("Timeline_ExportScope", "Exportar problemas visíveis e medições comparativas sem descrições de eventos, nomes de processos ou PID. Os dados desconhecidos continuam desconhecidos. Continuar?");
        LanguageService.AllTranslations["ru"].Add("Timeline_ExportScope", "Экспортировать видимые проблемы и сравнительные измерения без описаний событий, имён процессов и PID. Неизвестные данные остаются неизвестными. Продолжить?");
        LanguageService.AllTranslations["tr"].Add("Timeline_ExportScope", "Görünen sorunları ve karşılaştırmalı ölçümleri olay açıklamaları, işlem adları veya PID olmadan dışa aktar. Bilinmeyen veriler bilinmeyen olarak kalır. Devam edilsin mi?");
        LanguageService.AllTranslations["zh"].Add("Timeline_ExportScope", "导出可见问题及比较测量，不含事件描述、进程名称或 PID。未知数据仍标为未知。继续？");
        LanguageService.AllTranslations["ja"].Add("Timeline_ExportScope", "表示中の問題と比較測定を、イベント説明、プロセス名、PID なしで出力します。不明な情報は不明のままです。続けますか？");
        LanguageService.AllTranslations["ko"].Add("Timeline_ExportScope", "이벤트 설명, 프로세스 이름 또는 PID 없이 표시된 문제와 비교 측정을 내보냅니다. 알 수 없는 정보는 그대로 유지됩니다. 계속하시겠습니까?");
        LanguageService.AllTranslations["ar"].Add("Timeline_ExportScope", "تصدير المشكلات الظاهرة والقياسات المقارنة دون أوصاف الأحداث أو أسماء العمليات أو معرفاتها. تبقى البيانات المجهولة مجهولة. هل تريد المتابعة؟");
        LanguageService.AllTranslations["hi"].Add("Timeline_ExportScope", "घटना विवरण, प्रक्रिया नाम या PID के बिना दिखाई देने वाली समस्याएँ और तुलनात्मक माप निर्यात करें। अज्ञात जानकारी अज्ञात ही रहेगी। जारी रखें?");
    }
}
