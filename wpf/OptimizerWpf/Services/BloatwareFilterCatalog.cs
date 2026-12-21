using System.Runtime.CompilerServices;
namespace OptimizerWpf.Services;
internal static class BloatwareFilterCatalog
{
    [ModuleInitializer]
    internal static void Register()
    {
        string[] keys = { "Blt_Category", "Blt_HiddenSelected" };
        Add("el", new[] { "Κατηγορία", "Επιλεγμένες εκτός φίλτρου: {0}" });
        Add("en", new[] { "Category", "Selected outside filter: {0}" });
        Add("de", new[] { "Kategorie", "Außerhalb des Filters ausgewählt: {0}" });
        Add("fr", new[] { "Catégorie", "Sélection hors filtre : {0}" });
        Add("es", new[] { "Categoría", "Seleccionadas fuera del filtro: {0}" });
        Add("it", new[] { "Categoria", "Selezionate fuori dal filtro: {0}" });
        Add("pt", new[] { "Categoria", "Selecionadas fora do filtro: {0}" });
        Add("ru", new[] { "Категория", "Выбрано вне фильтра: {0}" });
        Add("tr", new[] { "Kategori", "Filtre dışında seçilen: {0}" });
        Add("zh", new[] { "类别", "筛选范围外已选：{0}" });
        Add("ja", new[] { "カテゴリ", "フィルター外の選択数：{0}" });
        Add("ko", new[] { "범주", "필터 밖 선택 항목: {0}" });
        Add("ar", new[] { "الفئة", "المحدد خارج التصفية: {0}" });
        Add("hi", new[] { "श्रेणी", "फ़िल्टर के बाहर चयनित: {0}" });
        void Add(string language, string[] values)
        {
            var catalog = LanguageService.AllTranslations[language];
            for (int i = 0; i < keys.Length; i++) catalog.Add(keys[i], values[i]);
        }
    }
}
