using System.Runtime.CompilerServices;
namespace OptimizerWpf.Services;
internal static class BenchmarkComparisonCatalog
{
    [ModuleInitializer]
    internal static void Register()
    {
        Add("el", "Προηγούμενη μέτρηση ίδιας μονάδας ({0}): εγγραφή {1:N1} → {2:N1} MiB/s ({3:+0.0;-0.0;0.0}%), ανάγνωση {4:N1} → {5:N1} MiB/s ({6:+0.0;-0.0;0.0}%). Ενδεικτική σύγκριση· cache και φόρτος επηρεάζουν το αποτέλεσμα.", "Δεν υπάρχει συγκρίσιμη προηγούμενη μέτρηση της ίδιας μονάδας σε αυτή την προβολή.");
        Add("en", "Previous measurement of the same volume ({0}): write {1:N1} → {2:N1} MiB/s ({3:+0.0;-0.0;0.0}%), read {4:N1} → {5:N1} MiB/s ({6:+0.0;-0.0;0.0}%). Indicative comparison; cache and load affect results.", "No comparable previous measurement of the same volume in this view.");
        Add("de", "Vorherige Messung desselben Volumes ({0}): Schreiben {1:N1} → {2:N1} MiB/s ({3:+0.0;-0.0;0.0}%), Lesen {4:N1} → {5:N1} MiB/s ({6:+0.0;-0.0;0.0}%). Richtwert; Cache und Last beeinflussen das Ergebnis.", "Keine vergleichbare frühere Messung desselben Volumes in dieser Ansicht.");
        Add("fr", "Mesure précédente du même volume ({0}) : écriture {1:N1} → {2:N1} MiB/s ({3:+0.0;-0.0;0.0}%), lecture {4:N1} → {5:N1} MiB/s ({6:+0.0;-0.0;0.0}%). Comparaison indicative ; cache et charge influencent les résultats.", "Aucune mesure précédente comparable du même volume dans cette vue.");
        Add("es", "Medición anterior del mismo volumen ({0}): escritura {1:N1} → {2:N1} MiB/s ({3:+0.0;-0.0;0.0}%), lectura {4:N1} → {5:N1} MiB/s ({6:+0.0;-0.0;0.0}%). Comparación orientativa; caché y carga afectan el resultado.", "No hay una medición anterior comparable del mismo volumen en esta vista.");
        Add("it", "Misura precedente dello stesso volume ({0}): scrittura {1:N1} → {2:N1} MiB/s ({3:+0.0;-0.0;0.0}%), lettura {4:N1} → {5:N1} MiB/s ({6:+0.0;-0.0;0.0}%). Confronto indicativo; cache e carico influiscono.", "Nessuna misura precedente comparabile dello stesso volume in questa vista.");
        Add("pt", "Medição anterior do mesmo volume ({0}): escrita {1:N1} → {2:N1} MiB/s ({3:+0.0;-0.0;0.0}%), leitura {4:N1} → {5:N1} MiB/s ({6:+0.0;-0.0;0.0}%). Comparação indicativa; cache e carga afetam o resultado.", "Não há medição anterior comparável do mesmo volume nesta vista.");
        Add("ru", "Предыдущее измерение того же тома ({0}): запись {1:N1} → {2:N1} MiB/s ({3:+0.0;-0.0;0.0}%), чтение {4:N1} → {5:N1} MiB/s ({6:+0.0;-0.0;0.0}%). Сравнение ориентировочное; кэш и нагрузка влияют на результат.", "В этом представлении нет сопоставимого предыдущего измерения того же тома.");
        Add("tr", "Aynı birimin önceki ölçümü ({0}): yazma {1:N1} → {2:N1} MiB/s ({3:+0.0;-0.0;0.0}%), okuma {4:N1} → {5:N1} MiB/s ({6:+0.0;-0.0;0.0}%). Yaklaşık karşılaştırma; önbellek ve yük sonucu etkiler.", "Bu görünümde aynı birime ait karşılaştırılabilir önceki ölçüm yok.");
        Add("zh", "同一卷的上次测量（{0}）：写入 {1:N1} → {2:N1} MiB/s ({3:+0.0;-0.0;0.0}%)，读取 {4:N1} → {5:N1} MiB/s ({6:+0.0;-0.0;0.0}%)。仅供参考；缓存和负载会影响结果。", "此视图中没有同一卷的可比上次测量。");
        Add("ja", "同じボリュームの前回測定（{0}）：書き込み {1:N1} → {2:N1} MiB/s ({3:+0.0;-0.0;0.0}%)、読み取り {4:N1} → {5:N1} MiB/s ({6:+0.0;-0.0;0.0}%)。参考比較。キャッシュと負荷が結果に影響します。", "このビューには同じボリュームの比較可能な前回測定がありません。");
        Add("ko", "같은 볼륨의 이전 측정({0}): 쓰기 {1:N1} → {2:N1} MiB/s ({3:+0.0;-0.0;0.0}%), 읽기 {4:N1} → {5:N1} MiB/s ({6:+0.0;-0.0;0.0}%). 참고 비교이며 캐시와 부하가 결과에 영향을 줍니다.", "이 보기에는 같은 볼륨의 비교 가능한 이전 측정값이 없습니다.");
        Add("ar", "القياس السابق لنفس وحدة التخزين ({0}): الكتابة {1:N1} → {2:N1} MiB/s ({3:+0.0;-0.0;0.0}%)، القراءة {4:N1} → {5:N1} MiB/s ({6:+0.0;-0.0;0.0}%). مقارنة تقريبية؛ تؤثر الذاكرة المؤقتة والحمل في النتائج.", "لا يوجد قياس سابق قابل للمقارنة لنفس وحدة التخزين في هذا العرض.");
        Add("hi", "उसी वॉल्यूम का पिछला मापन ({0}): लेखन {1:N1} → {2:N1} MiB/s ({3:+0.0;-0.0;0.0}%), पठन {4:N1} → {5:N1} MiB/s ({6:+0.0;-0.0;0.0}%)। सांकेतिक तुलना; कैश और लोड परिणाम बदलते हैं।", "इस दृश्य में उसी वॉल्यूम का तुलनीय पिछला मापन नहीं है।");
        void Add(string language, string comparison, string unavailable)
        {
            var catalog = LanguageService.AllTranslations[language];
            catalog.Add("Benchmark_PreviousComparison", comparison);
            catalog.Add("Benchmark_NoComparison", unavailable);
        }
    }
}
