using System.Runtime.CompilerServices;
namespace OptimizerWpf.Services;
internal static class DnsInspectionCatalog
{
    [ModuleInitializer]
    internal static void Register()
    {
        Add("el", "Πλήρη στοιχεία DNS: {0}/{1} προσαρμογείς", "Διαθέσιμη αρχική εικόνα. Απαιτείται νέος έλεγχος πριν από αλλαγή.", "Η αλλαγή DNS αποκλείεται όταν δεν είναι διαθέσιμα τα αρχικά στοιχεία.");
        Add("en", "Complete DNS evidence: {0}/{1} adapters", "Initial observation available. A fresh check is required before a change.", "DNS changes are blocked when original evidence is unavailable.");
        Add("de", "Vollständige DNS-Daten: {0}/{1} Adapter", "Erste Beobachtung verfügbar. Vor einer Änderung erneut prüfen.", "DNS-Änderungen sind ohne ursprüngliche Daten gesperrt.");
        Add("fr", "Données DNS complètes : {0}/{1} adaptateurs", "Observation initiale disponible. Nouvelle vérification avant modification.", "Les modifications DNS sont bloquées sans données initiales.");
        Add("es", "Datos DNS completos: {0}/{1} adaptadores", "Observación inicial disponible. Comprobar de nuevo antes de cambiar.", "Los cambios DNS se bloquean sin datos originales.");
        Add("it", "Dati DNS completi: {0}/{1} schede", "Osservazione iniziale disponibile. Verificare di nuovo prima della modifica.", "Modifiche DNS bloccate senza dati originali.");
        Add("pt", "Dados DNS completos: {0}/{1} adaptadores", "Observação inicial disponível. Verificar novamente antes de alterar.", "Alterações DNS bloqueadas sem dados originais.");
        Add("ru", "Полные данные DNS: {0}/{1} адаптеров", "Исходные данные доступны. Перед изменением нужна новая проверка.", "Изменения DNS блокируются без исходных данных.");
        Add("tr", "Tam DNS kanıtı: {0}/{1} bağdaştırıcı", "İlk gözlem mevcut. Değişiklik öncesinde yeniden kontrol gerekir.", "İlk kanıt yoksa DNS değişiklikleri engellenir.");
        Add("zh", "完整 DNS 证据：{0}/{1} 个适配器", "初始观测可用。更改前需要重新检查。", "原始证据不可用时阻止 DNS 更改。");
        Add("ja", "完全な DNS 情報: {0}/{1} アダプター", "初期観測あり。変更前に再確認が必要です。", "元の情報がない場合は DNS 変更を禁止します。");
        Add("ko", "완전한 DNS 정보: {0}/{1} 어댑터", "초기 관측 가능. 변경 전 재확인이 필요합니다.", "원래 정보가 없으면 DNS 변경이 차단됩니다.");
        Add("ar", "أدلة DNS كاملة: {0}/{1} محولات", "الملاحظة الأولية متاحة. يلزم فحص جديد قبل التغيير.", "تُحظر تغييرات DNS عند غياب الأدلة الأصلية.");
        Add("hi", "पूर्ण DNS प्रमाण: {0}/{1} एडेप्टर", "प्रारंभिक अवलोकन उपलब्ध। बदलाव से पहले फिर जाँच आवश्यक।", "मूल प्रमाण न होने पर DNS बदलाव रोके जाते हैं।");
        static void Add(string language, string coverage, string observed, string blocked)
        {
            var catalog = LanguageService.AllTranslations[language];
            catalog.Add("Dns_ReviewCoverage", coverage);
            catalog.Add("Dns_ReviewObserved", observed);
            catalog.Add("Dns_ReviewBlocked", blocked);
        }
    }
}
