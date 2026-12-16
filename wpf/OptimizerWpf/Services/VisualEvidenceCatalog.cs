using System.Runtime.CompilerServices;

namespace OptimizerWpf.Services;

// Localized scope labels, registered through the existing catalog mechanism.
internal static class VisualEvidenceCatalog
{
    [ModuleInitializer]
    internal static void Register()
    {
        Add("el", "Σχηματική απεικόνιση των εντοπισμένων εξαρτημάτων, όχι πραγματική τοπολογία.", "Οι αναλογίες αφορούν μόνο τα εμφανιζόμενα αποτελέσματα.", "Μεγάλο πλακίδιο", "Κανονικό πλακίδιο", "Διάταξη πλακιδίων", "Signature Glass", "Διακοσμητική γυάλινη επιφάνεια. Η εγγενής σύνθεση απαιτεί Windows 11 x64, κανονικό πλαίσιο, πλήρη αδιαφάνεια και κατάλληλη GPU· διαφορετικά χρησιμοποιείται το υλικό WPF.", "Μερική σάρωση — δεν επιβεβαιώθηκε πλήρης ανάγνωση: {0}.");
        Add("en", "Schematic of detected components, not physical topology.", "Proportions refer only to the displayed results.", "Wide card", "Standard card", "Card layout", "Signature Glass", "Decorative glass surface. Native composition requires Windows 11 x64, a native frame, full opacity and suitable GPU; otherwise the WPF material is used.", "Partial scan — full inventory not confirmed: {0}.");
        Add("de", "Schematische Darstellung erkannter Komponenten, keine physische Topologie.", "Die Anteile beziehen sich nur auf die angezeigten Ergebnisse.", "Breite Karte", "Standardkarte", "Kartenlayout", "Signature Glass", "Dekorative Glasfläche. Native Komposition benötigt Windows 11 x64, einen nativen Rahmen, volle Deckkraft und eine geeignete GPU; sonst wird das WPF-Material verwendet.", "Teilsuche — vollständiger Bestand nicht bestätigt: {0}.");
        Add("fr", "Schéma des composants détectés, et non topologie physique.", "Les proportions concernent uniquement les résultats affichés.", "Carte large", "Carte standard", "Disposition des cartes", "Signature Glass", "Surface vitrée décorative. La composition native nécessite Windows 11 x64, un cadre natif, une opacité totale et un GPU adapté ; sinon le matériau WPF est utilisé.", "Analyse partielle — inventaire complet non confirmé : {0}.");
        Add("es", "Esquema de los componentes detectados, no de la topología física.", "Las proporciones se refieren solo a los resultados mostrados.", "Tarjeta ancha", "Tarjeta estándar", "Diseño de tarjetas", "Signature Glass", "Superficie decorativa de cristal. La composición nativa requiere Windows 11 x64, marco nativo, opacidad completa y una GPU adecuada; en otro caso se usa el material WPF.", "Análisis parcial — inventario completo sin confirmar: {0}.");
        Add("ko", "감지된 구성 요소의 개략도이며 실제 물리적 토폴로지가 아닙니다.", "비율은 표시된 결과만을 기준으로 합니다.", "넓은 카드", "기본 카드", "카드 레이아웃", "Signature Glass", "장식용 유리 표면입니다. 네이티브 합성에는 Windows 11 x64, 기본 창 프레임, 완전 불투명도 및 적합한 GPU가 필요하며, 그 외에는 WPF 재질을 사용합니다.", "부분 검색 — 전체 목록 미확인: {0}.");
        Add("zh", "检测到的组件示意图，并非实际物理拓扑。", "比例仅基于显示的结果。", "宽卡片", "标准卡片", "卡片布局", "Signature Glass", "装饰性玻璃表面。原生合成需要 Windows 11 x64、原生窗口框架、完全不透明度和合适的 GPU；否则使用 WPF 材质。", "部分扫描 — 未确认完整清单：{0}。");
        Add("it", "Schema dei componenti rilevati, non della topologia fisica.", "Le proporzioni riguardano solo i risultati visualizzati.", "Scheda larga", "Scheda standard", "Layout schede", "Signature Glass", "Superficie decorativa in vetro. La composizione nativa richiede Windows 11 x64, cornice nativa, opacità completa e GPU idonea; altrimenti viene usato il materiale WPF.", "Scansione parziale — inventario completo non confermato: {0}.");
        Add("ru", "Схема обнаруженных компонентов, а не физическая топология.", "Доли рассчитаны только по отображаемым результатам.", "Широкая карточка", "Обычная карточка", "Расположение карточек", "Signature Glass", "Декоративная стеклянная поверхность. Нативная композиция требует Windows 11 x64, стандартной рамки окна, полной непрозрачности и подходящего GPU; иначе используется материал WPF.", "Частичное сканирование — полный список не подтверждён: {0}.");
        Add("ja", "検出された部品の概略図であり、実際の物理構成ではありません。", "割合は表示中の結果のみを対象としています。", "幅広カード", "標準カード", "カード配置", "Signature Glass", "装飾用のガラス表面です。ネイティブ合成には Windows 11 x64、標準ウィンドウ枠、完全な不透明度、対応 GPU が必要です。それ以外は WPF マテリアルを使用します。", "部分スキャン — 完全な一覧を確認できませんでした: {0}。");
        Add("pt", "Esquema dos componentes detetados, não da topologia física.", "As proporções referem-se apenas aos resultados apresentados.", "Cartão largo", "Cartão normal", "Disposição dos cartões", "Signature Glass", "Superfície decorativa de vidro. A composição nativa requer Windows 11 x64, moldura nativa, opacidade total e GPU adequada; caso contrário utiliza-se o material WPF.", "Análise parcial — inventário completo não confirmado: {0}.");
        Add("tr", "Algılanan bileşenlerin şemasıdır, fiziksel topoloji değildir.", "Oranlar yalnızca görüntülenen sonuçlara aittir.", "Geniş kart", "Standart kart", "Kart düzeni", "Signature Glass", "Dekoratif cam yüzey. Yerel birleştirme Windows 11 x64, yerel pencere çerçevesi, tam opaklık ve uygun GPU gerektirir; aksi halde WPF malzemesi kullanılır.", "Kısmi tarama — tam envanter doğrulanmadı: {0}.");
        Add("ar", "رسم تخطيطي للمكونات المكتشفة، وليس للتوزيع المادي الفعلي.", "تستند النسب إلى النتائج المعروضة فقط.", "بطاقة عريضة", "بطاقة قياسية", "تخطيط البطاقات", "Signature Glass", "سطح زجاجي زخرفي. يتطلب التركيب الأصلي Windows 11 x64 وإطار نافذة أصليًا وعتامة كاملة ووحدة رسومات مناسبة؛ وإلا تُستخدم مادة WPF.", "فحص جزئي — لم يتم تأكيد القائمة الكاملة: {0}.");
        Add("hi", "पहचाने गए घटकों का योजनात्मक चित्र, वास्तविक भौतिक संरचना नहीं।", "अनुपात केवल प्रदर्शित परिणामों पर आधारित हैं।", "चौड़ा कार्ड", "मानक कार्ड", "कार्ड लेआउट", "Signature Glass", "सजावटी काँच की सतह। नेटिव कंपोज़िशन के लिए Windows 11 x64, नेटिव विंडो फ़्रेम, पूर्ण अपारदर्शिता और उपयुक्त GPU आवश्यक हैं; अन्यथा WPF सामग्री इस्तेमाल होती है।", "आंशिक स्कैन — पूरी सूची की पुष्टि नहीं हुई: {0}।");
        static void Add(string language, string hardware, string storage, string wide, string standard, string layout, string glass, string glassDescription, string partialScan)
        {
            var catalog = LanguageService.AllTranslations[language];
            catalog.Add("Visual_HardwareScope", hardware);
            catalog.Add("Visual_StorageScope", storage);
            catalog.Add("Visual_CardWide", wide);
            catalog.Add("Visual_CardStandard", standard);
            catalog.Add("Visual_CardLayout", layout);
            catalog.Add("Visual_SignatureGlass", glass);
            catalog.Add("Visual_SignatureGlassDesc", glassDescription);
            catalog.Add("Visual_GameScanPartial", partialScan);
        }
    }
}
