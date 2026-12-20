using System.Runtime.CompilerServices;

namespace OptimizerWpf.Services;

internal static class NativeDiagnosticCatalog
{
    [ModuleInitializer]
    internal static void Register()
    {
        Add("el", "Παρακολούθηση πόρων", "Παρακολούθηση επιδόσεων", "Προβολή συμβάντων", "Παρακολούθηση αξιοπιστίας");
        Add("en", "Resource Monitor", "Performance Monitor", "Event Viewer", "Reliability Monitor");
        Add("de", "Ressourcenmonitor", "Leistungsüberwachung", "Ereignisanzeige", "Zuverlässigkeitsüberwachung");
        Add("fr", "Moniteur de ressources", "Analyseur de performances", "Observateur d’événements", "Moniteur de fiabilité");
        Add("es", "Monitor de recursos", "Monitor de rendimiento", "Visor de eventos", "Monitor de confiabilidad");
        Add("ko", "리소스 모니터", "성능 모니터", "이벤트 뷰어", "안정성 모니터");
        Add("zh", "资源监视器", "性能监视器", "事件查看器", "可靠性监视器");
        Add("it", "Monitoraggio risorse", "Monitoraggio prestazioni", "Visualizzatore eventi", "Monitoraggio affidabilità");
        Add("ru", "Монитор ресурсов", "Системный монитор", "Просмотр событий", "Монитор стабильности");
        Add("ja", "リソース モニター", "パフォーマンス モニター", "イベント ビューアー", "信頼性モニター");
        Add("pt", "Monitor de recursos", "Monitor de desempenho", "Visualizador de eventos", "Monitor de fiabilidade");
        Add("tr", "Kaynak İzleyicisi", "Performans İzleyicisi", "Olay Görüntüleyicisi", "Güvenilirlik İzleyicisi");
        Add("ar", "مراقب الموارد", "مراقب الأداء", "عارض الأحداث", "مراقب الموثوقية");
        Add("hi", "संसाधन मॉनिटर", "प्रदर्शन मॉनिटर", "इवेंट व्यूअर", "विश्वसनीयता मॉनिटर");
        void Add(string language, string value0, string performance, string events, string reliability)
        {
            var catalog = LanguageService.AllTranslations[language];
            catalog.Add("Adv_ResourceMonitor", value0);
            catalog.Add("Adv_PerformanceMonitor", performance);
            catalog.Add("Adv_EventViewer", events);
            catalog.Add("Adv_ReliabilityMonitor", reliability);
        }
    }
}
