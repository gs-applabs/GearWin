using System.Runtime.CompilerServices;
namespace OptimizerWpf.Services;
internal static class HealthMaintenancePlanCatalog
{
    [ModuleInitializer]
    internal static void Register()
    {
        Add("el", "Ο καθαρισμός αφαιρεί μόνο τα εγκεκριμένα προσωρινά δεδομένα. Δεν υπάρχει εγγυημένη αναίρεση· οι εφαρμογές μπορεί να αναδημιουργήσουν cache.", "Η επέμβαση στη RAM ελέγχει ξανά την πίεση μνήμης. Μπορεί να αυξηθούν προσωρινά τα page faults· δεν υπάρχει εγγυημένο κέρδος ή αναίρεση.", "Σειρά εγκεκριμένων ενεργειών. Αν ο καθαρισμός ή η επαλήθευση αποτύχει, οι επόμενες ενέργειες δεν ξεκινούν.", "Τελικός επανέλεγχος RAM, υγείας και θερμοκρασιών");
        Add("en", "Cleanup removes only the approved temporary data. Undo is not guaranteed; apps may recreate caches.", "Memory maintenance checks pressure again. Page faults may temporarily increase; a gain or undo is not guaranteed.", "Order of approved actions. If cleanup or verification fails, later actions do not start.", "Final RAM, health and temperature readback");
        Add("de", "Die Bereinigung entfernt nur genehmigte temporäre Daten. Rückgängig ist nicht garantiert; Apps können Caches neu erstellen.", "Die Speicherwartung prüft den Speicherdruck erneut. Seitenfehler können vorübergehend zunehmen; Gewinn oder Rückgängig sind nicht garantiert.", "Reihenfolge der genehmigten Aktionen. Bei fehlgeschlagener Bereinigung oder Prüfung starten spätere Aktionen nicht.", "Abschließende Prüfung von RAM, Zustand und Temperaturen");
        Add("fr", "Le nettoyage retire uniquement les données temporaires approuvées. L’annulation n’est pas garantie ; les applications peuvent recréer leurs caches.", "La maintenance mémoire revérifie la pression. Les défauts de page peuvent augmenter temporairement ; gain et annulation non garantis.", "Ordre des actions approuvées. Si le nettoyage ou la vérification échoue, les actions suivantes ne démarrent pas.", "Contrôle final de la RAM, de l’état et des températures");
        Add("es", "La limpieza elimina solo datos temporales aprobados. No se garantiza deshacer; las aplicaciones pueden recrear cachés.", "El mantenimiento de RAM vuelve a comprobar la presión. Los fallos de página pueden aumentar temporalmente; no se garantiza ganancia ni reversión.", "Orden de acciones aprobadas. Si falla la limpieza o verificación, las acciones posteriores no se inician.", "Comprobación final de RAM, estado y temperaturas");
        Add("it", "La pulizia rimuove solo i dati temporanei approvati. L’annullamento non è garantito; le app possono ricreare la cache.", "La manutenzione RAM ricontrolla la pressione. I page fault possono aumentare temporaneamente; nessun guadagno o annullamento garantito.", "Ordine delle azioni approvate. Se pulizia o verifica falliscono, le azioni successive non partono.", "Verifica finale di RAM, stato e temperature");
        Add("pt", "A limpeza remove apenas os dados temporários aprovados. Não há garantia de reversão; as aplicações podem recriar caches.", "A manutenção da RAM volta a verificar a pressão. As falhas de página podem aumentar temporariamente; não há garantia de ganho ou reversão.", "Ordem das ações aprovadas. Se a limpeza ou verificação falhar, as ações seguintes não começam.", "Verificação final da RAM, estado e temperaturas");
        Add("ru", "Очистка удаляет только одобренные временные данные. Отмена не гарантирована; приложения могут создать кэш заново.", "Обслуживание памяти повторно проверяет нагрузку. Число страничных ошибок может временно вырасти; прирост и отмена не гарантированы.", "Порядок одобренных действий. При сбое очистки или проверки последующие действия не запускаются.", "Итоговая проверка ОЗУ, состояния и температур");
        Add("tr", "Temizlik yalnızca onaylı geçici verileri kaldırır. Geri alma garanti değildir; uygulamalar önbellekleri yeniden oluşturabilir.", "Bellek bakımı baskıyı yeniden kontrol eder. Sayfa hataları geçici olarak artabilir; kazanç veya geri alma garanti değildir.", "Onaylı işlemlerin sırası. Temizlik veya doğrulama başarısız olursa sonraki işlemler başlamaz.", "Son RAM, sağlık ve sıcaklık kontrolü");
        Add("zh", "清理仅删除已批准的临时数据。无法保证撤销；应用可能重新生成缓存。", "内存维护会重新检查内存压力。缺页可能暂时增加；不保证收益或撤销。", "已批准操作的顺序。如果清理或验证失败，则不启动后续操作。", "最终复查内存、健康状况和温度");
        Add("ja", "クリーンアップは承認済みの一時データのみ削除します。元に戻せる保証はなく、アプリがキャッシュを再作成する場合があります。", "メモリ保守はメモリ圧迫を再確認します。ページフォールトが一時的に増える可能性があり、効果や取り消しは保証されません。", "承認済み操作の順序。クリーンアップまたは検証が失敗すると後続操作は開始されません。", "RAM、状態、温度の最終確認");
        Add("ko", "정리는 승인된 임시 데이터만 제거합니다. 되돌리기는 보장되지 않으며 앱이 캐시를 다시 만들 수 있습니다.", "메모리 유지 관리는 압박 상태를 다시 확인합니다. 페이지 폴트가 일시적으로 증가할 수 있으며 개선이나 되돌리기는 보장되지 않습니다.", "승인된 작업 순서입니다. 정리 또는 확인 실패 시 후속 작업이 시작되지 않습니다.", "RAM, 상태 및 온도 최종 확인");
        Add("ar", "يزيل التنظيف البيانات المؤقتة المعتمدة فقط. لا يُضمن التراجع؛ قد تعيد التطبيقات إنشاء ذاكرة التخزين المؤقت.", "تعيد صيانة الذاكرة فحص الضغط. قد تزداد أخطاء الصفحات مؤقتًا؛ لا يُضمن التحسن أو التراجع.", "ترتيب العمليات المعتمدة. إذا فشل التنظيف أو التحقق، فلن تبدأ العمليات التالية.", "التحقق النهائي من الذاكرة والحالة ودرجات الحرارة");
        Add("hi", "सफाई केवल स्वीकृत अस्थायी डेटा हटाती है। वापसी की गारंटी नहीं है; ऐप कैश फिर बना सकते हैं।", "मेमोरी रखरखाव दबाव दोबारा जाँचता है। पेज फॉल्ट अस्थायी रूप से बढ़ सकते हैं; लाभ या वापसी की गारंटी नहीं है।", "स्वीकृत कार्रवाइयों का क्रम। सफाई या सत्यापन विफल हो तो बाद की कार्रवाइयाँ शुरू नहीं होतीं।", "RAM, स्वास्थ्य और तापमान की अंतिम जाँच");
        void Add(string language, string cleanup, string memory, string sequence, string readback)
        {
            var catalog = LanguageService.AllTranslations[language];
            catalog.Add("Plan_CleanupRisk", cleanup);
            catalog.Add("Plan_MemoryRisk", memory);
            catalog.Add("Plan_Sequence", sequence);
            catalog.Add("Plan_FinalReadback", readback);
            string[] stage = language switch
            {
                "el" => new[] { "Στάδια εγκεκριμένης συντήρησης", "Η ενέργεια επέστρεψε αποτέλεσμα (όχι εγγύηση βελτίωσης)", "Το αποτέλεσμα δεν επιβεβαιώθηκε" },
                "en" => new[] { "Approved maintenance stages", "Operation returned a result (not proof of improvement)", "Outcome not confirmed" },
                "de" => new[] { "Genehmigte Wartungsschritte", "Vorgang lieferte ein Ergebnis (kein Verbesserungsnachweis)", "Ergebnis nicht bestätigt" },
                "fr" => new[] { "Étapes de maintenance approuvées", "Résultat renvoyé (pas de preuve d’amélioration)", "Résultat non confirmé" },
                "es" => new[] { "Etapas de mantenimiento aprobadas", "La operación devolvió un resultado (no prueba una mejora)", "Resultado no confirmado" },
                "it" => new[] { "Fasi di manutenzione approvate", "Operazione conclusa con risultato (non prova un miglioramento)", "Esito non confermato" },
                "pt" => new[] { "Etapas de manutenção aprovadas", "A operação devolveu um resultado (não prova melhoria)", "Resultado não confirmado" },
                "ru" => new[] { "Утверждённые этапы обслуживания", "Операция вернула результат (не доказательство улучшения)", "Результат не подтверждён" },
                "tr" => new[] { "Onaylı bakım aşamaları", "İşlem sonuç döndürdü (iyileşme kanıtı değil)", "Sonuç doğrulanmadı" },
                "zh" => new[] { "已批准的维护阶段", "操作返回结果（不代表性能改善）", "结果未确认" },
                "ja" => new[] { "承認済みのメンテナンス段階", "処理結果あり（改善の証明ではない）", "結果未確認" },
                "ko" => new[] { "승인된 유지 관리 단계", "작업이 결과를 반환함 (개선 증거 아님)", "결과 미확인" },
                "ar" => new[] { "مراحل الصيانة المعتمدة", "أعادت العملية نتيجة (ليست دليلاً على التحسن)", "النتيجة غير مؤكدة" },
                "hi" => new[] { "स्वीकृत रखरखाव चरण", "कार्रवाई का परिणाम मिला (सुधार का प्रमाण नहीं)", "परिणाम पुष्ट नहीं" },
                _ => new[] { "Approved maintenance stages", "Operation returned a result (not proof of improvement)", "Outcome not confirmed" }
            };
            catalog.Add("Plan_StageReceipt", stage[0]);
            catalog.Add("Plan_StageReturned", stage[1]);
            catalog.Add("Plan_StageUnconfirmed", stage[2]);
        }
    }
}
