using System.Runtime.CompilerServices;

namespace OptimizerWpf.Services;

internal static class DashboardOrderCatalog
{
    [ModuleInitializer]
    internal static void Register()
    {
        Add("el", "Μετακίνηση νωρίτερα", "Μετακίνηση αργότερα");
        Add("en", "Move earlier", "Move later");
        Add("de", "Nach vorne verschieben", "Nach hinten verschieben");
        Add("fr", "Déplacer vers le début", "Déplacer vers la fin");
        Add("es", "Mover antes", "Mover después");
        Add("ko", "앞으로 이동", "뒤로 이동");
        Add("zh", "向前移动", "向后移动");
        Add("it", "Sposta prima", "Sposta dopo");
        Add("ru", "Переместить раньше", "Переместить позже");
        Add("ja", "前に移動", "後ろに移動");
        Add("pt", "Mover para antes", "Mover para depois");
        Add("tr", "Öne taşı", "Arkaya taşı");
        Add("ar", "نقل إلى الأمام", "نقل إلى الخلف");
        Add("hi", "पहले ले जाएँ", "बाद में ले जाएँ");
        void Add(string language, string earlier, string later)
        {
            var catalog = LanguageService.AllTranslations[language];
            catalog.Add("Home_QuickEarlier", earlier);
            catalog.Add("Home_QuickLater", later);
        }
    }
}
