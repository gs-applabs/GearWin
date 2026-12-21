using System.Runtime.CompilerServices;
namespace OptimizerWpf.Services;
internal static class IncidentBaselineCatalog
{
    [ModuleInitializer]
    internal static void Register()
    {
        LanguageService.AllTranslations["el"].Add("Timeline_ObservedBaseline", "Προγενέστερες παρατηρήσεις 1–5 λεπτών ({0}): εύρος {1}–{2}%, μ.ό. {3:N1}%, απόκλιση {4:+0.0;-0.0;0.0} ποσοστ. μονάδες. Όχι αιτία.");
        LanguageService.AllTranslations["en"].Add("Timeline_ObservedBaseline", "Earlier observations 1–5 min ({0}): range {1}–{2}%, mean {3:N1}%, difference {4:+0.0;-0.0;0.0} percentage points. Not a cause.");
        LanguageService.AllTranslations["de"].Add("Timeline_ObservedBaseline", "Frühere Beobachtungen 1–5 Min. ({0}): Bereich {1}–{2} %, Mittel {3:N1} %, Differenz {4:+0.0;-0.0;0.0} Prozentpunkte. Keine Ursache.");
        LanguageService.AllTranslations["fr"].Add("Timeline_ObservedBaseline", "Observations antérieures 1–5 min ({0}) : plage {1}–{2} %, moyenne {3:N1} %, écart {4:+0.0;-0.0;0.0} points. Pas une cause.");
        LanguageService.AllTranslations["es"].Add("Timeline_ObservedBaseline", "Observaciones anteriores 1–5 min ({0}): rango {1}–{2}%, media {3:N1}%, diferencia {4:+0.0;-0.0;0.0} puntos porcentuales. No es una causa.");
        LanguageService.AllTranslations["it"].Add("Timeline_ObservedBaseline", "Osservazioni precedenti 1–5 min ({0}): intervallo {1}–{2}%, media {3:N1}%, differenza {4:+0.0;-0.0;0.0} punti percentuali. Non è una causa.");
        LanguageService.AllTranslations["pt"].Add("Timeline_ObservedBaseline", "Observações anteriores 1–5 min ({0}): intervalo {1}–{2}%, média {3:N1}%, diferença {4:+0.0;-0.0;0.0} pontos percentuais. Não é uma causa.");
        LanguageService.AllTranslations["ru"].Add("Timeline_ObservedBaseline", "Предыдущие наблюдения 1–5 мин ({0}): диапазон {1}–{2}%, среднее {3:N1}%, разница {4:+0.0;-0.0;0.0} п.п. Не причина.");
        LanguageService.AllTranslations["tr"].Add("Timeline_ObservedBaseline", "1–5 dk önceki gözlemler ({0}): aralık %{1}–{2}, ortalama %{3:N1}, fark {4:+0.0;-0.0;0.0} yüzde puanı. Neden değildir.");
        LanguageService.AllTranslations["zh"].Add("Timeline_ObservedBaseline", "此前1–5分钟的观测（{0}）：范围{1}–{2}%，均值{3:N1}%，差异{4:+0.0;-0.0;0.0}个百分点。并非原因。");
        LanguageService.AllTranslations["ja"].Add("Timeline_ObservedBaseline", "1–5分前の観測（{0}）：範囲{1}–{2}%、平均{3:N1}%、差{4:+0.0;-0.0;0.0}ポイント。原因ではありません。");
        LanguageService.AllTranslations["ko"].Add("Timeline_ObservedBaseline", "1–5분 전 관측({0}): 범위 {1}–{2}%, 평균 {3:N1}%, 차이 {4:+0.0;-0.0;0.0}%p. 원인이 아닙니다.");
        LanguageService.AllTranslations["ar"].Add("Timeline_ObservedBaseline", "مشاهدات قبل 1–5 دقائق ({0}): النطاق {1}–{2}%، المتوسط {3:N1}%، الفرق {4:+0.0;-0.0;0.0} نقطة مئوية. ليست سببًا.");
        LanguageService.AllTranslations["hi"].Add("Timeline_ObservedBaseline", "1–5 मिनट पहले के अवलोकन ({0}): सीमा {1}–{2}%, औसत {3:N1}%, अंतर {4:+0.0;-0.0;0.0} प्रतिशत अंक। कारण नहीं।");
    }
}
