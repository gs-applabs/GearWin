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
        AddLayout("el", "Συμπαγής διάταξη", "Επαναφορά διάταξης");
        AddLayout("en", "Compact layout", "Reset layout");
        AddLayout("de", "Kompaktes Layout", "Layout zurücksetzen");
        AddLayout("fr", "Disposition compacte", "Réinitialiser la disposition");
        AddLayout("es", "Diseño compacto", "Restablecer diseño");
        AddLayout("ko", "간결한 레이아웃", "레이아웃 초기화");
        AddLayout("zh", "紧凑布局", "重置布局");
        AddLayout("it", "Layout compatto", "Ripristina layout");
        AddLayout("ru", "Компактная раскладка", "Сбросить раскладку");
        AddLayout("ja", "コンパクト表示", "レイアウトをリセット");
        AddLayout("pt", "Layout compacto", "Repor layout");
        AddLayout("tr", "Kompakt düzen", "Düzeni sıfırla");
        AddLayout("ar", "تخطيط مضغوط", "إعادة ضبط التخطيط");
        AddLayout("hi", "कॉम्पैक्ट लेआउट", "लेआउट रीसेट करें");
        AddTimeline("el", "Μόνο προβλήματα", "Μερική κάλυψη αρχείων συμβάντων:");
        AddTimeline("en", "Problems only", "Incomplete event log coverage:");
        AddTimeline("de", "Nur Probleme", "Unvollständige Ereignisprotokolle:");
        AddTimeline("fr", "Problèmes uniquement", "Journaux d’événements incomplets :");
        AddTimeline("es", "Solo problemas", "Cobertura incompleta de eventos:");
        AddTimeline("ko", "문제만 표시", "이벤트 로그 범위 불완전:");
        AddTimeline("zh", "仅显示问题", "事件日志覆盖不完整：");
        AddTimeline("it", "Solo problemi", "Copertura registri eventi incompleta:");
        AddTimeline("ru", "Только проблемы", "Неполный охват журналов событий:");
        AddTimeline("ja", "問題のみ", "イベントログの取得範囲が不完全です：");
        AddTimeline("pt", "Apenas problemas", "Cobertura incompleta dos registos de eventos:");
        AddTimeline("tr", "Yalnızca sorunlar", "Olay günlüğü kapsamı eksik:");
        AddTimeline("ar", "المشكلات فقط", "تغطية سجل الأحداث غير مكتملة:");
        AddTimeline("hi", "केवल समस्याएँ", "इवेंट लॉग कवरेज अधूरा है:");
        void AddTimeline(string language, string problems, string incomplete)
        {
            var catalog = LanguageService.AllTranslations[language];
            catalog.Add("Timeline_ProblemsOnly", problems);
            catalog.Add("Timeline_Incomplete", incomplete);
        }
        void AddLayout(string language, string compact, string reset)
        {
            var catalog = LanguageService.AllTranslations[language];
            catalog.Add("Home_QuickCompact", compact);
            catalog.Add("Home_QuickResetLayout", reset);
        }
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
