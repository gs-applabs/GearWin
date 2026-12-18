using System.Runtime.CompilerServices;

namespace OptimizerWpf.Services;

internal static class RecoveryResultCatalog
{
    [ModuleInitializer]
    internal static void Register()
    {
        Add("el", "Το πακέτο ανάκτησης εξήχθη και επαληθεύτηκε: {0}. Δεν εκτελέστηκε ανάκτηση δίσκου.", "Το αίτημα επαναφοράς υποβλήθηκε. Η ολοκλήρωση μετά την επανεκκίνηση δεν έχει επαληθευτεί.", "Ο κατάλογος αντιγράφων ασφαλείας αναγνώστηκε.", "Η κατάσταση Windows RE αναγνώστηκε.");
        Add("en", "Recovery kit exported and verified: {0}. No disk restore was performed.", "System restore requested. Completion after restart has not been verified.", "Backup catalog read.", "Windows RE status read.");
        Add("de", "Wiederherstellungspaket exportiert und geprüft: {0}. Keine Datenträgerwiederherstellung durchgeführt.", "Systemwiederherstellung angefordert. Abschluss nach Neustart nicht geprüft.", "Sicherungskatalog gelesen.", "Windows-RE-Status gelesen.");
        Add("fr", "Kit de récupération exporté et vérifié : {0}. Aucun disque restauré.", "Restauration du système demandée. Fin après redémarrage non vérifiée.", "Catalogue des sauvegardes lu.", "État de Windows RE lu.");
        Add("es", "Kit de recuperación exportado y verificado: {0}. No se restauró ningún disco.", "Restauración del sistema solicitada. Finalización tras reiniciar sin verificar.", "Catálogo de copias de seguridad leído.", "Estado de Windows RE leído.");
        Add("ko", "복구 키트를 내보내고 검증했습니다: {0}. 디스크 복원은 수행하지 않았습니다.", "시스템 복원을 요청했습니다. 재시작 후 완료 여부는 확인되지 않았습니다.", "백업 카탈로그를 읽었습니다.", "Windows RE 상태를 읽었습니다.");
        Add("zh", "恢复工具包已导出并验证：{0}。未执行磁盘恢复。", "已请求系统还原。重启后是否完成尚未验证。", "已读取备份目录。", "已读取 Windows RE 状态。");
        Add("it", "Kit di ripristino esportato e verificato: {0}. Nessun ripristino del disco eseguito.", "Ripristino di sistema richiesto. Completamento dopo il riavvio non verificato.", "Catalogo dei backup letto.", "Stato di Windows RE letto.");
        Add("ru", "Комплект восстановления экспортирован и проверен: {0}. Восстановление диска не выполнялось.", "Запрошено восстановление системы. Завершение после перезапуска не проверено.", "Каталог резервных копий прочитан.", "Состояние Windows RE прочитано.");
        Add("ja", "回復キットをエクスポートして検証しました: {0}。ディスクの復元は実行していません。", "システムの復元を要求しました。再起動後の完了は未確認です。", "バックアップカタログを読み取りました。", "Windows RE の状態を読み取りました。");
        Add("pt", "Kit de recuperação exportado e verificado: {0}. Não foi executado qualquer restauro de disco.", "Restauro do sistema solicitado. Conclusão após reinício não verificada.", "Catálogo de cópias de segurança lido.", "Estado do Windows RE lido.");
        Add("tr", "Kurtarma kiti dışa aktarıldı ve doğrulandı: {0}. Disk geri yükleme yapılmadı.", "Sistem geri yükleme istendi. Yeniden başlatma sonrası tamamlanma doğrulanmadı.", "Yedekleme kataloğu okundu.", "Windows RE durumu okundu.");
        Add("ar", "تم تصدير حزمة الاسترداد والتحقق منها: {0}. لم تُنفّذ استعادة القرص.", "تم طلب استعادة النظام. لم يتم التحقق من اكتمالها بعد إعادة التشغيل.", "تمت قراءة كتالوج النسخ الاحتياطية.", "تمت قراءة حالة Windows RE.");
        Add("hi", "रिकवरी किट निर्यात और सत्यापित हुई: {0}। डिस्क पुनर्स्थापना नहीं की गई।", "सिस्टम पुनर्स्थापना का अनुरोध किया गया। पुनः आरंभ के बाद पूर्णता सत्यापित नहीं है।", "बैकअप सूची पढ़ी गई।", "Windows RE की स्थिति पढ़ी गई।");
        void Add(string language, string kit, string restore, string backup, string winre)
        {
            var catalog = LanguageService.AllTranslations[language];
            catalog.Add("Recovery_KitExported", kit);
            catalog.Add("Recovery_RestoreRequested", restore);
            catalog.Add("Recovery_BackupCatalogRead", backup);
            catalog.Add("Recovery_WinReRead", winre);
        }
    }
}
