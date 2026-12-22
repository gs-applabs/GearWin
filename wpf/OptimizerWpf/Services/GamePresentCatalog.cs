using System.Runtime.CompilerServices;
namespace OptimizerWpf.Services;
internal static class GamePresentCatalog
{
    [ModuleInitializer]
    internal static void Register()
    {
        Add("el", "Διαστήματα κλήσεων Present (ms)", "Παρατηρούμενες κλήσεις DXGI Present_Start μίας αλυσίδας. Όχι εμφανιζόμενα καρέ, καθυστέρηση ή πιστοποιημένα FPS. Πιθανές απώλειες ETW.", "{0} διαστήματα");
        Add("en", "Present call intervals (ms)", "Observed DXGI Present_Start calls for one swap chain. Not displayed frames, latency or verified FPS. ETW loss is possible.", "{0} intervals");
        Add("de", "Present-Aufrufintervalle (ms)", "Beobachtete DXGI-Present_Start-Aufrufe einer Swapchain. Keine angezeigten Frames, Latenz oder bestätigten FPS. ETW-Verluste möglich.", "{0} Intervalle");
        Add("fr", "Intervalles des appels Present (ms)", "Appels DXGI Present_Start observés pour une seule chaîne. Ni images affichées, ni latence, ni FPS vérifiés. Pertes ETW possibles.", "{0} intervalles");
        Add("es", "Intervalos de llamadas Present (ms)", "Llamadas DXGI Present_Start observadas de una cadena. No son fotogramas mostrados, latencia ni FPS verificados. Posibles pérdidas ETW.", "{0} intervalos");
        Add("it", "Intervalli chiamate Present (ms)", "Chiamate DXGI Present_Start osservate per una swap chain. Non fotogrammi mostrati, latenza o FPS verificati. Possibili perdite ETW.", "{0} intervalli");
        Add("pt", "Intervalos de chamadas Present (ms)", "Chamadas DXGI Present_Start observadas de uma cadeia. Não são quadros exibidos, latência ou FPS verificados. Possíveis perdas ETW.", "{0} intervalos");
        Add("ru", "Интервалы вызовов Present (мс)", "Наблюдаемые вызовы DXGI Present_Start одной цепочки. Не показанные кадры, задержка или подтверждённый FPS. Возможны потери ETW.", "{0} интервалов");
        Add("tr", "Present çağrı aralıkları (ms)", "Tek takas zincirinde gözlenen DXGI Present_Start çağrıları. Gösterilen kare, gecikme veya doğrulanmış FPS değildir. ETW kaybı olabilir.", "{0} aralık");
        Add("zh", "Present 调用间隔 (ms)", "观察到单个交换链的 DXGI Present_Start 调用。不是显示帧、延迟或经验证的 FPS。ETW 可能丢失事件。", "{0} 个间隔");
        Add("ja", "Present 呼び出し間隔 (ms)", "単一スワップチェーンの DXGI Present_Start 呼び出しの観測。表示フレーム、遅延、検証済み FPS ではありません。ETW の欠落があり得ます。", "{0} 間隔");
        Add("ko", "Present 호출 간격 (ms)", "단일 스왑 체인의 DXGI Present_Start 호출 관측값입니다. 표시 프레임, 지연 또는 검증된 FPS가 아닙니다. ETW 손실 가능.", "{0}개 간격");
        Add("ar", "فواصل استدعاءات Present (ms)", "استدعاءات DXGI Present_Start المرصودة لسلسلة تبديل واحدة. ليست إطارات معروضة أو زمناً كامناً أو FPS مؤكداً. قد يفقد ETW أحداثاً.", "{0} فواصل");
        Add("hi", "Present कॉल अंतराल (ms)", "एक स्वैप चेन की देखी गई DXGI Present_Start कॉल। प्रदर्शित फ़्रेम, विलंब या सत्यापित FPS नहीं। ETW घटनाएँ खो सकती हैं।", "{0} अंतराल");
        static void Add(string language, string title, string scope, string intervals)
        {
            var catalog = LanguageService.AllTranslations[language];
            catalog.Add("GamePresent_Title", title);
            catalog.Add("GamePresent_Scope", scope);
            catalog.Add("GamePresent_Intervals", intervals);
        }
    }
}
