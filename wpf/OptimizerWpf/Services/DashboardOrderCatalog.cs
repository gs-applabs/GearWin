using System.Runtime.CompilerServices;

namespace OptimizerWpf.Services;

internal static class DashboardOrderCatalog
{
    [ModuleInitializer]
    internal static void Register()
    {
        Add("el", "Μετακίνηση νωρίτερα", "Μετακίνηση αργότερα", "Απόκρυψη συντόμευσης", "Εμφάνιση όλων των συντομεύσεων");
        Add("en", "Move earlier", "Move later", "Hide shortcut", "Restore all shortcuts");
        Add("de", "Nach vorne verschieben", "Nach hinten verschieben", "Verknüpfung ausblenden", "Alle Verknüpfungen wiederherstellen");
        Add("fr", "Déplacer vers le début", "Déplacer vers la fin", "Masquer le raccourci", "Rétablir tous les raccourcis");
        Add("es", "Mover antes", "Mover después", "Ocultar acceso directo", "Restaurar todos los accesos directos");
        Add("ko", "앞으로 이동", "뒤로 이동", "바로가기 숨기기", "모든 바로가기 복원");
        Add("zh", "向前移动", "向后移动", "隐藏快捷方式", "恢复所有快捷方式");
        Add("it", "Sposta prima", "Sposta dopo", "Nascondi collegamento", "Ripristina tutti i collegamenti");
        Add("ru", "Переместить раньше", "Переместить позже", "Скрыть ярлык", "Восстановить все ярлыки");
        Add("ja", "前に移動", "後ろに移動", "ショートカットを非表示", "すべてのショートカットを復元");
        Add("pt", "Mover para antes", "Mover para depois", "Ocultar atalho", "Restaurar todos os atalhos");
        Add("tr", "Öne taşı", "Arkaya taşı", "Kısayolu gizle", "Tüm kısayolları geri yükle");
        Add("ar", "نقل إلى الأمام", "نقل إلى الخلف", "إخفاء الاختصار", "استعادة كل الاختصارات");
        Add("hi", "पहले ले जाएँ", "बाद में ले जाएँ", "शॉर्टकट छिपाएँ", "सभी शॉर्टकट बहाल करें");
        void Add(string language, string earlier, string later, string hide, string restore)
        {
            var catalog = LanguageService.AllTranslations[language];
            catalog.Add("Home_QuickEarlier", earlier);
            catalog.Add("Home_QuickLater", later);
            catalog.Add("Home_QuickHide", hide);
            catalog.Add("Home_QuickRestore", restore);
        }
    }
}
