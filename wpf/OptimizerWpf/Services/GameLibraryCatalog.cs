using System.Runtime.CompilerServices;

namespace OptimizerWpf.Services;

// The same catalog-registration pattern as UwpReviewCatalog; all labels
// enter LanguageService once, with no view-specific language branches.
internal static class GameLibraryCatalog
{
    [ModuleInitializer]
    internal static void Register()
    {
        string[] keys = { "Games_GridView", "Games_Cover", "Games_ResetCover" };
        Add("el", new[] { "Προβολή πλέγματος", "Εξώφυλλο", "Επαναφορά εξωφύλλου" });
        Add("en", new[] { "Grid view", "Cover", "Reset cover" });
        Add("de", new[] { "Rasteransicht", "Cover", "Cover zurücksetzen" });
        Add("fr", new[] { "Vue en grille", "Jaquette", "Réinitialiser la jaquette" });
        Add("es", new[] { "Vista de cuadrícula", "Portada", "Restablecer portada" });
        Add("ko", new[] { "그리드 보기", "표지", "표지 초기화" });
        Add("zh", new[] { "网格视图", "封面", "重置封面" });
        Add("it", new[] { "Vista a griglia", "Copertina", "Ripristina copertina" });
        Add("ru", new[] { "Вид сеткой", "Обложка", "Сбросить обложку" });
        Add("ja", new[] { "グリッド表示", "カバー", "カバーをリセット" });
        Add("pt", new[] { "Vista em grelha", "Capa", "Repor capa" });
        Add("tr", new[] { "Izgara görünümü", "Kapak", "Kapağı sıfırla" });
        Add("ar", new[] { "عرض شبكي", "الغلاف", "إعادة تعيين الغلاف" });
        Add("hi", new[] { "ग्रिड दृश्य", "कवर", "कवर रीसेट करें" });
        void Add(string language, string[] values)
        {
            var catalog = LanguageService.AllTranslations[language];
            for (int i = 0; i < keys.Length; i++) catalog.Add(keys[i], values[i]);
        }
    }
}
