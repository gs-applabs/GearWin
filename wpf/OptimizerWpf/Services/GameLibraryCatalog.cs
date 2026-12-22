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
            string[] library = language switch
            {
                "el" => new[] { "Τοπικά εγκατεστημένα παιχνίδια από τους launchers σας. Δεν απαιτείται σύνδεση λογαριασμού.", "Δεν υπάρχουν παιχνίδια που να ταιριάζουν στα φίλτρα.", "Εκκαθάριση φίλτρων" },
                "en" => new[] { "Locally installed games from your launchers. No account sign-in required.", "No games match the filters.", "Clear filters" },
                "de" => new[] { "Lokal installierte Spiele aus Ihren Launchern. Keine Anmeldung erforderlich.", "Keine Spiele entsprechen den Filtern.", "Filter zurücksetzen" },
                "fr" => new[] { "Jeux installés localement depuis vos lanceurs. Aucune connexion requise.", "Aucun jeu ne correspond aux filtres.", "Effacer les filtres" },
                "es" => new[] { "Juegos instalados localmente desde tus lanzadores. No requiere iniciar sesión.", "Ningún juego coincide con los filtros.", "Borrar filtros" },
                "ko" => new[] { "런처에 로컬로 설치된 게임입니다. 계정 로그인이 필요하지 않습니다.", "필터와 일치하는 게임이 없습니다.", "필터 지우기" },
                "zh" => new[] { "来自启动器的本地已安装游戏。无需登录账户。", "没有符合筛选条件的游戏。", "清除筛选" },
                "it" => new[] { "Giochi installati localmente dai launcher. Nessun accesso richiesto.", "Nessun gioco corrisponde ai filtri.", "Azzera filtri" },
                "ru" => new[] { "Локально установленные игры из ваших лаунчеров. Вход не требуется.", "Нет игр, соответствующих фильтрам.", "Сбросить фильтры" },
                "ja" => new[] { "ランチャーからローカルにインストールされたゲーム。サインイン不要。", "フィルターに一致するゲームがありません。", "フィルターをクリア" },
                "pt" => new[] { "Jogos instalados localmente pelos seus launchers. Sem início de sessão.", "Nenhum jogo corresponde aos filtros.", "Limpar filtros" },
                "tr" => new[] { "Başlatıcılardaki yerel kurulu oyunlar. Hesap girişi gerekmez.", "Filtrelerle eşleşen oyun yok.", "Filtreleri temizle" },
                "ar" => new[] { "الألعاب المثبتة محليًا من المشغلات. لا يلزم تسجيل الدخول.", "لا توجد ألعاب تطابق عوامل التصفية.", "مسح عوامل التصفية" },
                "hi" => new[] { "लॉन्चर से स्थानीय रूप से इंस्टॉल गेम। साइन इन आवश्यक नहीं।", "फ़िल्टर से मेल खाने वाला कोई गेम नहीं।", "फ़िल्टर साफ़ करें" },
                _ => new[] { "Locally installed games from your launchers. No account sign-in required.", "No games match the filters.", "Clear filters" }
            };
            catalog.Add("Games_LocalLibraryHint", library[0]);
            catalog.Add("Games_NoFilterMatches", library[1]);
            catalog.Add("Games_ClearFilters", library[2]);
            string[] provider = language switch
            {
                "el" => new[] { "Εγγραφές τοπικής απογραφής ανά launcher", "Μερική απογραφή" },
                "en" => new[] { "Local inventory records by launcher", "Partial inventory" },
                "de" => new[] { "Lokale Inventareinträge je Launcher", "Teilbestand" },
                "fr" => new[] { "Entrées locales par lanceur", "Inventaire partiel" },
                "es" => new[] { "Registros locales por lanzador", "Inventario parcial" },
                "ko" => new[] { "런처별 로컬 인벤토리 기록", "부분 인벤토리" },
                "zh" => new[] { "各启动器的本地清单记录", "部分清单" },
                "it" => new[] { "Voci locali per launcher", "Inventario parziale" },
                "ru" => new[] { "Локальные записи по лаунчерам", "Частичная инвентаризация" },
                "ja" => new[] { "ランチャー別ローカル記録", "部分的な一覧" },
                "pt" => new[] { "Registos locais por launcher", "Inventário parcial" },
                "tr" => new[] { "Başlatıcıya göre yerel envanter kayıtları", "Kısmi envanter" },
                "ar" => new[] { "سجلات الجرد المحلي حسب المشغل", "جرد جزئي" },
                "hi" => new[] { "लॉन्चर के अनुसार स्थानीय रिकॉर्ड", "आंशिक इन्वेंट्री" },
                _ => new[] { "Local inventory records by launcher", "Partial inventory" }
            };
            catalog.Add("Games_ProviderInventory", provider[0]);
            catalog.Add("Games_ProviderPartial", provider[1]);
        }
    }
}
