using System.Runtime.CompilerServices;

namespace OptimizerWpf.Services;

internal static class NativeDiagnosticCatalog
{
    [ModuleInitializer]
    internal static void Register()
    {
        Add("el", "Παρακολούθηση πόρων");
        Add("en", "Resource Monitor");
        Add("de", "Ressourcenmonitor");
        Add("fr", "Moniteur de ressources");
        Add("es", "Monitor de recursos");
        Add("ko", "리소스 모니터");
        Add("zh", "资源监视器");
        Add("it", "Monitoraggio risorse");
        Add("ru", "Монитор ресурсов");
        Add("ja", "リソース モニター");
        Add("pt", "Monitor de recursos");
        Add("tr", "Kaynak İzleyicisi");
        Add("ar", "مراقب الموارد");
        Add("hi", "संसाधन मॉनिटर");
        void Add(string language, string value0)
        {
            var catalog = LanguageService.AllTranslations[language];
            catalog.Add("Adv_ResourceMonitor", value0);
        }
    }
}
