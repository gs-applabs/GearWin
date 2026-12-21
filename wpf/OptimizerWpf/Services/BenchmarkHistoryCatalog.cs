using System.Runtime.CompilerServices;
namespace OptimizerWpf.Services;
internal static class BenchmarkHistoryCatalog
{
    [ModuleInitializer]
    internal static void Register()
    {
        Add("el", "Δεν υπάρχει συγκρίσιμη προηγούμενη μέτρηση της ίδιας μονάδας.", "Η μέτρηση αποθηκεύτηκε στο τοπικό ιστορικό.", "Το ιστορικό δεν ενημερώθηκε· τυχόν σύγκριση αφορά μόνο την τρέχουσα προβολή.");
        Add("en", "No comparable previous measurement of the same volume.", "Measurement saved to local history.", "History was not updated; any comparison is limited to this view.");
        Add("de", "Keine vergleichbare frühere Messung desselben Volumes.", "Messung im lokalen Verlauf gespeichert.", "Verlauf nicht aktualisiert; ein Vergleich gilt nur für diese Ansicht.");
        Add("fr", "Aucune mesure précédente comparable du même volume.", "Mesure enregistrée dans l’historique local.", "Historique non actualisé ; toute comparaison est limitée à cette vue.");
        Add("es", "No hay una medición anterior comparable del mismo volumen.", "Medición guardada en el historial local.", "No se actualizó el historial; la comparación se limita a esta vista.");
        Add("it", "Nessuna misura precedente comparabile dello stesso volume.", "Misura salvata nella cronologia locale.", "Cronologia non aggiornata; il confronto è limitato a questa vista.");
        Add("pt", "Não há medição anterior comparável do mesmo volume.", "Medição guardada no histórico local.", "Histórico não atualizado; a comparação limita-se a esta vista.");
        Add("ru", "Нет сопоставимого предыдущего измерения того же тома.", "Измерение сохранено в локальной истории.", "История не обновлена; сравнение ограничено текущим представлением.");
        Add("tr", "Aynı birime ait karşılaştırılabilir önceki ölçüm yok.", "Ölçüm yerel geçmişe kaydedildi.", "Geçmiş güncellenmedi; karşılaştırma yalnızca bu görünümle sınırlı.");
        Add("zh", "没有同一卷的可比上次测量。", "测量已保存到本地历史记录。", "历史记录未更新；比较仅限当前视图。");
        Add("ja", "同じボリュームの比較可能な前回測定がありません。", "測定をローカル履歴に保存しました。", "履歴は更新されませんでした。比較はこのビュー内に限られます。");
        Add("ko", "같은 볼륨의 비교 가능한 이전 측정값이 없습니다.", "측정값이 로컬 기록에 저장되었습니다.", "기록이 갱신되지 않았습니다. 비교는 이 보기에만 해당합니다.");
        Add("ar", "لا يوجد قياس سابق قابل للمقارنة لنفس وحدة التخزين.", "تم حفظ القياس في السجل المحلي.", "لم يُحدّث السجل؛ تقتصر أي مقارنة على هذا العرض.");
        Add("hi", "उसी वॉल्यूम का तुलनीय पिछला मापन नहीं है।", "मापन स्थानीय इतिहास में सहेजा गया।", "इतिहास अपडेट नहीं हुआ; तुलना केवल इस दृश्य तक सीमित है।");
        void Add(string language, string none, string saved, string unavailable)
        {
            var catalog = LanguageService.AllTranslations[language];
            catalog.Add("Benchmark_NoHistoryComparison", none);
            catalog.Add("Benchmark_HistorySaved", saved);
            catalog.Add("Benchmark_HistoryUnavailable", unavailable);
        }
    }
}
