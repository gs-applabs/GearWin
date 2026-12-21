using System.Runtime.CompilerServices;
namespace OptimizerWpf.Services;
internal static class FrameCadenceCatalog
{
    [ModuleInitializer]
    internal static void Register()
    {
        Add("el", "Ομαλότητα απεικόνισης UI — WPF", "Παρατήρηση callbacks απεικόνισης για 5 δευτερόλεπτα, χωρίς νέο φορτίο ή animation. Κράτησε την προβολή ορατή. Δεν είναι FPS παιχνιδιού ή benchmark GPU.", "Ανεπαρκής ή διακοπείσα παρατήρηση· δεν παράγεται μέτρηση.", "{0} διαστήματα σε {1:N2} s · p50 {2:N2} ms · p95 {3:N2} ms · μέγιστο {4:N2} ms · WPF tier {5}, {6}.", "Μεταβολή p95 έναντι προηγούμενης παρατήρησης ίδιας προβολής: {0:+0.0;-0.0;0.0}%.");
        Add("en", "UI frame cadence — WPF", "Observe rendering callbacks for 5 seconds without a new workload or animation. Keep the view visible. Not game FPS or a GPU benchmark.", "Insufficient or interrupted observation; no measurement produced.", "{0} intervals over {1:N2} s · p50 {2:N2} ms · p95 {3:N2} ms · max {4:N2} ms · WPF tier {5}, {6}.", "p95 change from the previous observation in the same view: {0:+0.0;-0.0;0.0}%.");
        Add("de", "UI-Bildtakt — WPF", "Rendering-Callbacks 5 Sekunden ohne neue Last oder Animation beobachten. Ansicht sichtbar halten. Keine Spiel-FPS oder GPU-Leistung.", "Unzureichende oder unterbrochene Beobachtung; keine Messung.", "{0} Intervalle in {1:N2} s · p50 {2:N2} ms · p95 {3:N2} ms · max. {4:N2} ms · WPF-Stufe {5}, {6}.", "p95-Änderung zur vorherigen Beobachtung derselben Ansicht: {0:+0.0;-0.0;0.0}%.");
        Add("fr", "Cadence de l’interface — WPF", "Observer les rappels de rendu pendant 5 secondes sans charge ni animation supplémentaire. Garder la vue visible. Ni FPS de jeu ni test GPU.", "Observation insuffisante ou interrompue ; aucune mesure.", "{0} intervalles sur {1:N2} s · p50 {2:N2} ms · p95 {3:N2} ms · max {4:N2} ms · niveau WPF {5}, {6}.", "Variation p95 par rapport à la précédente observation de la même vue : {0:+0.0;-0.0;0.0}%.");
        Add("es", "Cadencia de interfaz — WPF", "Observar callbacks de renderizado durante 5 segundos sin nueva carga ni animación. Mantener la vista visible. No son FPS de juego ni prueba GPU.", "Observación insuficiente o interrumpida; no hay medición.", "{0} intervalos en {1:N2} s · p50 {2:N2} ms · p95 {3:N2} ms · máx. {4:N2} ms · nivel WPF {5}, {6}.", "Cambio p95 frente a la observación anterior de la misma vista: {0:+0.0;-0.0;0.0}%.");
        Add("it", "Cadenza interfaccia — WPF", "Osservare i callback di rendering per 5 secondi senza nuovo carico o animazione. Mantenere visibile la vista. Non sono FPS di gioco o benchmark GPU.", "Osservazione insufficiente o interrotta; nessuna misura.", "{0} intervalli in {1:N2} s · p50 {2:N2} ms · p95 {3:N2} ms · max {4:N2} ms · livello WPF {5}, {6}.", "Variazione p95 rispetto alla precedente osservazione della stessa vista: {0:+0.0;-0.0;0.0}%.");
        Add("pt", "Cadência da interface — WPF", "Observar callbacks de renderização durante 5 segundos sem carga ou animação nova. Manter a vista visível. Não é FPS de jogo nem teste GPU.", "Observação insuficiente ou interrompida; nenhuma medição.", "{0} intervalos em {1:N2} s · p50 {2:N2} ms · p95 {3:N2} ms · máx. {4:N2} ms · nível WPF {5}, {6}.", "Variação p95 face à observação anterior da mesma vista: {0:+0.0;-0.0;0.0}%.");
        Add("ru", "Плавность интерфейса — WPF", "Наблюдение вызовов отрисовки 5 секунд без новой нагрузки или анимации. Оставьте видимым окно. Это не FPS игры и не тест GPU.", "Наблюдение недостаточно или прервано; измерения нет.", "{0} интервалов за {1:N2} с · p50 {2:N2} мс · p95 {3:N2} мс · макс. {4:N2} мс · уровень WPF {5}, {6}.", "Изменение p95 относительно предыдущего наблюдения того же вида: {0:+0.0;-0.0;0.0}%.");
        Add("tr", "Arayüz kare ritmi — WPF", "Yeni yük veya animasyon olmadan 5 saniye render geri çağrılarını gözlemle. Görünümü açık tut. Oyun FPS değeri veya GPU testi değildir.", "Yetersiz veya kesilen gözlem; ölçüm üretilmedi.", "{0} aralık, {1:N2} sn · p50 {2:N2} ms · p95 {3:N2} ms · en çok {4:N2} ms · WPF seviye {5}, {6}.", "Aynı görünümdeki önceki gözleme göre p95 değişimi: {0:+0.0;-0.0;0.0}%.");
        Add("zh", "界面帧节奏 — WPF", "观察 5 秒渲染回调，不添加新负载或动画。保持视图可见。不是游戏 FPS 或 GPU 基准测试。", "观测不足或中断；未生成测量结果。", "{0} 个间隔，共 {1:N2} 秒 · p50 {2:N2} ms · p95 {3:N2} ms · 最大 {4:N2} ms · WPF 级别 {5}，{6}。", "相对于同一视图上次观测的 p95 变化：{0:+0.0;-0.0;0.0}%.");
        Add("ja", "UI フレーム間隔 — WPF", "新しい負荷やアニメーションを追加せず、5 秒間レンダリングコールバックを観測します。ビューを表示したままにしてください。ゲーム FPS や GPU ベンチマークではありません。", "観測不足または中断のため測定結果はありません。", "{0} 間隔、{1:N2} 秒間 · p50 {2:N2} ms · p95 {3:N2} ms · 最大 {4:N2} ms · WPF レベル {5}、{6}。", "同じビューの前回観測に対する p95 変化：{0:+0.0;-0.0;0.0}%。");
        Add("ko", "UI 프레임 간격 — WPF", "새 작업이나 애니메이션 없이 렌더링 콜백을 5초간 관측합니다. 뷰를 표시 상태로 유지하세요. 게임 FPS 또는 GPU 벤치마크가 아닙니다.", "관측이 부족하거나 중단되어 측정 결과가 없습니다.", "{0}개 간격, {1:N2}초 · p50 {2:N2} ms · p95 {3:N2} ms · 최대 {4:N2} ms · WPF 단계 {5}, {6}.", "같은 뷰의 이전 관측 대비 p95 변화: {0:+0.0;-0.0;0.0}%.");
        Add("ar", "إيقاع إطارات الواجهة — WPF", "راقب استدعاءات العرض لمدة 5 ثوان دون حمل أو حركة جديدة. أبقِ العرض مرئياً. ليس FPS للألعاب أو اختبار GPU.", "المراقبة غير كافية أو متوقفة؛ لا يوجد قياس.", "{0} فترات خلال {1:N2} ث · p50 {2:N2} ms · p95 {3:N2} ms · الحد الأقصى {4:N2} ms · مستوى WPF {5}، {6}.", "تغير p95 عن المراقبة السابقة للعرض نفسه: {0:+0.0;-0.0;0.0}%.");
        Add("hi", "UI फ़्रेम अंतराल — WPF", "नई लोड या एनिमेशन के बिना 5 सेकंड रेंडरिंग कॉलबैक देखें। व्यू दिखाई देता रहे। गेम FPS या GPU बेंचमार्क नहीं।", "अपर्याप्त या बाधित अवलोकन; कोई मापन नहीं।", "{0} अंतराल, {1:N2} सेकंड · p50 {2:N2} ms · p95 {3:N2} ms · अधिकतम {4:N2} ms · WPF स्तर {5}, {6}।", "उसी व्यू के पिछले अवलोकन के मुकाबले p95 बदलाव: {0:+0.0;-0.0;0.0}%।");
        void Add(string language, string title, string description, string incomplete, string result, string comparison)
        {
            var catalog = LanguageService.AllTranslations[language];
            catalog.Add("FrameProbe_Title", title);
            catalog.Add("FrameProbe_Description", description);
            catalog.Add("FrameProbe_Incomplete", incomplete);
            catalog.Add("FrameProbe_Result", result);
            catalog.Add("FrameProbe_Comparison", comparison);
        }
    }
}
