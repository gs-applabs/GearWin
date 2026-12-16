using System.Runtime.CompilerServices;

namespace OptimizerWpf.Services;

// Localized scope labels, registered through the existing catalog mechanism.
internal static class VisualEvidenceCatalog
{
    [ModuleInitializer]
    internal static void Register()
    {
        Add("el", "Σχηματική απεικόνιση των εντοπισμένων εξαρτημάτων, όχι πραγματική τοπολογία.", "Οι αναλογίες αφορούν μόνο τα εμφανιζόμενα αποτελέσματα.");
        Add("en", "Schematic of detected components, not physical topology.", "Proportions refer only to the displayed results.");
        Add("de", "Schematische Darstellung erkannter Komponenten, keine physische Topologie.", "Die Anteile beziehen sich nur auf die angezeigten Ergebnisse.");
        Add("fr", "Schéma des composants détectés, et non topologie physique.", "Les proportions concernent uniquement les résultats affichés.");
        Add("es", "Esquema de los componentes detectados, no de la topología física.", "Las proporciones se refieren solo a los resultados mostrados.");
        Add("ko", "감지된 구성 요소의 개략도이며 실제 물리적 토폴로지가 아닙니다.", "비율은 표시된 결과만을 기준으로 합니다.");
        Add("zh", "检测到的组件示意图，并非实际物理拓扑。", "比例仅基于显示的结果。");
        Add("it", "Schema dei componenti rilevati, non della topologia fisica.", "Le proporzioni riguardano solo i risultati visualizzati.");
        Add("ru", "Схема обнаруженных компонентов, а не физическая топология.", "Доли рассчитаны только по отображаемым результатам.");
        Add("ja", "検出された部品の概略図であり、実際の物理構成ではありません。", "割合は表示中の結果のみを対象としています。");
        Add("pt", "Esquema dos componentes detetados, não da topologia física.", "As proporções referem-se apenas aos resultados apresentados.");
        Add("tr", "Algılanan bileşenlerin şemasıdır, fiziksel topoloji değildir.", "Oranlar yalnızca görüntülenen sonuçlara aittir.");
        Add("ar", "رسم تخطيطي للمكونات المكتشفة، وليس للتوزيع المادي الفعلي.", "تستند النسب إلى النتائج المعروضة فقط.");
        Add("hi", "पहचाने गए घटकों का योजनात्मक चित्र, वास्तविक भौतिक संरचना नहीं।", "अनुपात केवल प्रदर्शित परिणामों पर आधारित हैं।");
        static void Add(string language, string hardware, string storage)
        {
            var catalog = LanguageService.AllTranslations[language];
            catalog.Add("Visual_HardwareScope", hardware);
            catalog.Add("Visual_StorageScope", storage);
        }
    }
}
