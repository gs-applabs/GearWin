using System.Runtime.CompilerServices;
namespace OptimizerWpf.Services;
internal static class MigrationRehearsalCatalog
{
    [ModuleInitializer]
    internal static void Register()
    {
        Add("el", "Έλεγχος ακεραιότητας και προορισμού χωρίς εγγραφή…", "Η προσομοίωση δεν επιτρέπει αντιγραφή. Δεν έγινε εγγραφή.", "Οι έλεγχοι προεπισκόπησης πέρασαν. Δεν έγινε εγγραφή· η δυνατότητα εγγραφής και η τελική ακεραιότητα δεν έχουν ακόμη επαληθευτεί.");
        Add("en", "Checking integrity and destination without writing…", "Rehearsal did not admit copying. Nothing was written.", "Preview checks passed. Nothing was written; write permission and final integrity are not yet verified.");
        Add("de", "Integrität und Ziel werden ohne Schreibzugriff geprüft…", "Die Probe erlaubt keine Kopie. Nichts wurde geschrieben.", "Vorprüfung bestanden. Nichts wurde geschrieben; Schreibberechtigung und endgültige Integrität sind noch ungeprüft.");
        Add("fr", "Vérification de l’intégrité et de la destination sans écriture…", "La répétition n’autorise pas la copie. Rien n’a été écrit.", "Contrôles préliminaires réussis. Rien n’a été écrit ; autorisation d’écriture et intégrité finale restent à vérifier.");
        Add("es", "Comprobando integridad y destino sin escribir…", "El ensayo no admite la copia. No se escribió nada.", "Comprobaciones previas superadas. No se escribió nada; el permiso de escritura y la integridad final aún no se han verificado.");
        Add("it", "Verifica di integrità e destinazione senza scrittura…", "La prova non consente la copia. Non è stato scritto nulla.", "Controlli preliminari superati. Nulla è stato scritto; permesso di scrittura e integrità finale non ancora verificati.");
        Add("pt", "A verificar integridade e destino sem escrever…", "O ensaio não permite a cópia. Nada foi escrito.", "Verificações preliminares concluídas. Nada foi escrito; permissão de escrita e integridade final ainda não verificadas.");
        Add("ru", "Проверка целостности и назначения без записи…", "Проверка не разрешила копирование. Запись не выполнялась.", "Предварительные проверки пройдены. Запись не выполнялась; разрешение на запись и итоговая целостность ещё не проверены.");
        Add("tr", "Yazmadan bütünlük ve hedef kontrol ediliyor…", "Prova kopyalamaya izin vermedi. Hiçbir şey yazılmadı.", "Ön kontroller geçti. Yazma yapılmadı; yazma izni ve son bütünlük henüz doğrulanmadı.");
        Add("zh", "正在检查完整性和目标，不写入数据…", "预演不允许复制。未写入任何内容。", "预检查通过。未写入；写入权限及最终完整性尚未验证。");
        Add("ja", "書き込まずに整合性と宛先を確認中…", "予行確認ではコピーできません。書き込みはありません。", "事前確認に合格しました。書き込みはなく、書き込み権限と最終整合性は未確認です。");
        Add("ko", "쓰기 없이 무결성과 대상 확인 중…", "예행 검사가 복사를 허용하지 않았습니다. 기록된 내용이 없습니다.", "사전 검사를 통과했습니다. 쓰기는 없었으며 쓰기 권한과 최종 무결성은 아직 확인되지 않았습니다.");
        Add("ar", "جارٍ فحص السلامة والوجهة دون كتابة…", "لم يسمح الاختبار بالنسخ. لم تتم كتابة شيء.", "نجحت الفحوص الأولية. لم تتم كتابة شيء؛ لم يُتحقق بعد من إذن الكتابة والسلامة النهائية.");
        Add("hi", "बिना लिखे अखंडता और गंतव्य की जाँच…", "पूर्वाभ्यास ने कॉपी की अनुमति नहीं दी। कुछ नहीं लिखा गया।", "पूर्व जाँच सफल। कुछ नहीं लिखा गया; लिखने की अनुमति और अंतिम अखंडता अभी सत्यापित नहीं हैं।");
        void Add(string language, string running, string blocked, string ready)
        {
            var catalog = LanguageService.AllTranslations[language];
            catalog.Add("Mig_Rehearsing", running);
            catalog.Add("Mig_RehearsalBlocked", blocked);
            catalog.Add("Mig_RehearsalReady", ready);
        }
    }
}
