using System.Runtime.CompilerServices;

namespace OptimizerWpf.Services;

internal static class GameOrganizationCatalog
{
    [ModuleInitializer]
    internal static void Register()
    {
        string[] keys = { "GameOrg_Title", "GameOrg_Category", "GameOrg_Series", "GameOrg_Collection", "GameOrg_Save", "GameOrg_Filter" };
        Add("el", new[] { "Οργάνωση παιχνιδιού (δική σας)", "Κατηγορία", "Σειρά", "Συλλογή", "Αποθήκευση οργάνωσης", "Φίλτρο κατηγορίας, σειράς ή συλλογής" });
        Add("en", new[] { "Game organization (user-defined)", "Category", "Series", "Collection", "Save organization", "Filter category, series or collection" });
        Add("de", new[] { "Spielorganisation (benutzerdefiniert)", "Kategorie", "Reihe", "Sammlung", "Organisation speichern", "Kategorie, Reihe oder Sammlung filtern" });
        Add("fr", new[] { "Organisation du jeu (personnelle)", "Catégorie", "Série", "Collection", "Enregistrer l’organisation", "Filtrer par catégorie, série ou collection" });
        Add("es", new[] { "Organización del juego (personal)", "Categoría", "Serie", "Colección", "Guardar organización", "Filtrar categoría, serie o colección" });
        Add("it", new[] { "Organizzazione del gioco (personale)", "Categoria", "Serie", "Collezione", "Salva organizzazione", "Filtra categoria, serie o collezione" });
        Add("pt", new[] { "Organização do jogo (pessoal)", "Categoria", "Série", "Coleção", "Guardar organização", "Filtrar categoria, série ou coleção" });
        Add("ru", new[] { "Организация игры (личная)", "Категория", "Серия", "Коллекция", "Сохранить организацию", "Фильтр категории, серии или коллекции" });
        Add("tr", new[] { "Oyun düzeni (kişisel)", "Kategori", "Seri", "Koleksiyon", "Düzeni kaydet", "Kategori, seri veya koleksiyon filtrele" });
        Add("zh", new[] { "游戏分类（自定义）", "类别", "系列", "收藏集", "保存分类", "按类别、系列或收藏集筛选" });
        Add("ja", new[] { "ゲーム整理（ユーザー定義）", "カテゴリ", "シリーズ", "コレクション", "整理情報を保存", "カテゴリ、シリーズ、コレクションで絞り込み" });
        Add("ko", new[] { "게임 정리 (사용자 지정)", "카테고리", "시리즈", "컬렉션", "정리 정보 저장", "카테고리, 시리즈 또는 컬렉션 필터" });
        Add("ar", new[] { "تنظيم اللعبة (مخصص)", "الفئة", "السلسلة", "المجموعة", "حفظ التنظيم", "تصفية الفئة أو السلسلة أو المجموعة" });
        Add("hi", new[] { "गेम संगठन (स्वयं निर्धारित)", "श्रेणी", "श्रृंखला", "संग्रह", "संगठन सहेजें", "श्रेणी, श्रृंखला या संग्रह फ़िल्टर करें" });
        void Add(string language, string[] values)
        {
            var catalog = LanguageService.AllTranslations[language];
            for (int i = 0; i < keys.Length; i++) catalog.Add(keys[i], values[i]);
        }
    }
}
