using System.Runtime.CompilerServices;
namespace OptimizerWpf.Services;
internal static class IncidentArchivePrivacyCatalog
{
    [ModuleInitializer]
    internal static void Register()
    {
        Add("el", "Εκκαθάριση αποθηκευμένου ιστορικού", "Να εκκαθαριστεί το τοπικό αποθηκευμένο αρχείο παρατηρήσεων; Οι παλαιότερες παρατηρήσεις δεν θα αποθηκευτούν ξανά από τη RAM. Οι εμφανίσεις της τρέχουσας συνεδρίας παραμένουν· δεν γίνεται ασφαλής φυσική διαγραφή ή διαγραφή εξωτερικών αναφορών.");
        Add("en", "Clear saved history", "Clear the local saved observation archive? Earlier observations will not be saved again from RAM. Current-session displays remain; this is not secure physical erasure or deletion of external reports.");
        Add("de", "Gespeicherten Verlauf leeren", "Lokales Beobachtungsarchiv leeren? Frühere Beobachtungen werden nicht erneut aus dem RAM gespeichert. Sitzungsanzeigen bleiben; keine sichere physische Löschung oder Löschung externer Berichte.");
        Add("fr", "Effacer l’historique enregistré", "Vider l’archive locale ? Les observations antérieures ne seront pas réenregistrées depuis la RAM. L’affichage de la session reste ; ni effacement physique sécurisé ni suppression des rapports externes.");
        Add("es", "Borrar historial guardado", "¿Vaciar el archivo local? Las observaciones anteriores no se guardarán de nuevo desde la RAM. La sesión actual sigue visible; no es borrado físico seguro ni elimina informes externos.");
        Add("it", "Svuota cronologia salvata", "Svuotare l’archivio locale? Le osservazioni precedenti non saranno salvate di nuovo dalla RAM. La sessione corrente resta visibile; non è cancellazione fisica sicura né elimina rapporti esterni.");
        Add("pt", "Limpar histórico guardado", "Limpar o arquivo local? Observações anteriores não serão guardadas novamente da RAM. A sessão atual permanece visível; não é eliminação física segura nem apaga relatórios externos.");
        Add("ru", "Очистить сохранённую историю", "Очистить локальный архив? Старые наблюдения не будут вновь сохранены из ОЗУ. Текущая сессия останется видимой; это не безопасное физическое стирание и не удаление внешних отчётов.");
        Add("tr", "Kayıtlı geçmişi temizle", "Yerel gözlem arşivi temizlensin mi? Önceki gözlemler RAM’den tekrar kaydedilmez. Geçerli oturum görünür kalır; güvenli fiziksel silme veya harici rapor silme değildir.");
        Add("zh", "清空已保存历史", "清空本地观测档案？较早的观测不会从内存再次保存。当前会话显示保留；这不是安全物理擦除，也不删除外部报告。");
        Add("ja", "保存済み履歴を消去", "ローカル観測アーカイブを空にしますか？以前の観測は RAM から再保存されません。現在のセッション表示は残ります。安全な物理消去や外部レポートの削除ではありません。");
        Add("ko", "저장된 기록 지우기", "로컬 관측 기록을 지울까요? 이전 관측은 RAM에서 다시 저장되지 않습니다. 현재 세션 표시는 남으며 안전한 물리 삭제나 외부 보고서 삭제가 아닙니다.");
        Add("ar", "مسح السجل المحفوظ", "مسح أرشيف المشاهدات المحلي؟ لن تُحفظ المشاهدات السابقة مجددًا من الذاكرة. يبقى عرض الجلسة الحالية؛ هذا ليس محوًا ماديًا آمنًا ولا حذفًا للتقارير الخارجية.");
        Add("hi", "सहेजा इतिहास साफ़ करें", "स्थानीय अवलोकन संग्रह साफ़ करें? पुराने अवलोकन RAM से फिर नहीं सहेजे जाएँगे। वर्तमान सत्र का प्रदर्शन रहेगा; यह सुरक्षित भौतिक मिटाना या बाहरी रिपोर्ट हटाना नहीं है।");
        void Add(string language, string clear, string consent)
        {
            var catalog = LanguageService.AllTranslations[language];
            catalog.Add("Timeline_ArchiveClear", clear);
            catalog.Add("Timeline_ArchiveClearConsent", consent);
        }
    }
}
