using System.Runtime.CompilerServices;

namespace OptimizerWpf.Services;

// Localized scope labels, registered through the existing catalog mechanism.
internal static class VisualEvidenceCatalog
{
    [ModuleInitializer]
    internal static void Register()
    {
        Add("el", "Σχηματική απεικόνιση των εντοπισμένων εξαρτημάτων, όχι πραγματική τοπολογία.", "Οι αναλογίες αφορούν μόνο τα εμφανιζόμενα αποτελέσματα.", "Μεγάλο πλακίδιο", "Κανονικό πλακίδιο", "Διάταξη πλακιδίων", "Signature Glass", "Διακοσμητική γυάλινη επιφάνεια. Η εγγενής σύνθεση απαιτεί Windows 11 x64, κανονικό πλαίσιο, πλήρη αδιαφάνεια και κατάλληλη GPU· διαφορετικά χρησιμοποιείται το υλικό WPF.", "Μερική σάρωση — δεν επιβεβαιώθηκε πλήρης ανάγνωση: {0}.", "Τελευταίες 24 μετρήσεις συμβάντων DXGI Present ανά δευτερόλεπτο, όχι πιστοποιημένα FPS. Κενά = μη διαθέσιμη μέτρηση.", "Ταξινόμηση", "Όνομα", "Τελευταίο παιχνίδι", "Δηλωμένο μέγεθος", "Εκκρεμείς ενημερώσεις πρώτα", "Μόνο εκκρεμείς ενημερώσεις", "{0:N0} εγκαταστάσεις · {1:N0} ομάδες τίτλων · δηλωμένο μέγεθος {2} · {3:N0} άγνωστα μεγέθη · {4:N0} αναφερόμενες ενημερώσεις", "Το αίτημα παραδόθηκε στην εφαρμογή ή το κέλυφος· το αποτέλεσμα δεν έχει επιβεβαιωθεί.", "Τομέας", "Ιδιωτικό", "Δημόσιο", "Κάλυψη διαγνωστικών", "{0:N0}/{1:N0} έλεγχοι με διαθέσιμα στοιχεία · εύρος βαθμολογίας {2}");
        Add("en", "Schematic of detected components, not physical topology.", "Proportions refer only to the displayed results.", "Wide card", "Standard card", "Card layout", "Signature Glass", "Decorative glass surface. Native composition requires Windows 11 x64, a native frame, full opacity and suitable GPU; otherwise the WPF material is used.", "Partial scan — full inventory not confirmed: {0}.", "Last 24 DXGI Present event-rate samples per second, not verified FPS. Gaps = unavailable samples.", "Sort", "Name", "Last played", "Reported size", "Pending updates first", "Only pending updates", "{0:N0} installations · {1:N0} title groups · reported size {2} · {3:N0} unknown sizes · {4:N0} reported updates", "Request handed to the app or shell; the outcome is not confirmed.", "Domain", "Private", "Public", "Diagnostic coverage", "{0:N0}/{1:N0} checks with available evidence · score range {2}");
        Add("de", "Schematische Darstellung erkannter Komponenten, keine physische Topologie.", "Die Anteile beziehen sich nur auf die angezeigten Ergebnisse.", "Breite Karte", "Standardkarte", "Kartenlayout", "Signature Glass", "Dekorative Glasfläche. Native Komposition benötigt Windows 11 x64, einen nativen Rahmen, volle Deckkraft und eine geeignete GPU; sonst wird das WPF-Material verwendet.", "Teilsuche — vollständiger Bestand nicht bestätigt: {0}.", "Letzte 24 Messwerte der DXGI-Present-Ereignisse pro Sekunde, keine bestätigten FPS. Lücken = nicht verfügbar.", "Sortieren", "Name", "Zuletzt gespielt", "Gemeldete Größe", "Ausstehende Updates zuerst", "Nur ausstehende Updates", "{0:N0} Installationen · {1:N0} Titelgruppen · gemeldete Größe {2} · {3:N0} unbekannte Größen · {4:N0} gemeldete Updates", "Anfrage an App oder Shell übergeben; Ergebnis nicht bestätigt.", "Domäne", "Privat", "Öffentlich", "Diagnoseabdeckung", "{0:N0}/{1:N0} Prüfungen mit verfügbaren Nachweisen · Punktebereich {2}");
        Add("fr", "Schéma des composants détectés, et non topologie physique.", "Les proportions concernent uniquement les résultats affichés.", "Carte large", "Carte standard", "Disposition des cartes", "Signature Glass", "Surface vitrée décorative. La composition native nécessite Windows 11 x64, un cadre natif, une opacité totale et un GPU adapté ; sinon le matériau WPF est utilisé.", "Analyse partielle — inventaire complet non confirmé : {0}.", "24 dernières mesures d’événements DXGI Present par seconde, pas des FPS vérifiés. Lacunes = mesures indisponibles.", "Trier", "Nom", "Dernière partie", "Taille déclarée", "Mises à jour en attente d’abord", "Mises à jour en attente uniquement", "{0:N0} installations · {1:N0} groupes de titres · taille déclarée {2} · {3:N0} tailles inconnues · {4:N0} mises à jour signalées", "Demande transmise à l’application ou au shell ; résultat non confirmé.", "Domaine", "Privé", "Public", "Couverture des diagnostics", "{0:N0}/{1:N0} contrôles avec données disponibles · plage du score {2}");
        Add("es", "Esquema de los componentes detectados, no de la topología física.", "Las proporciones se refieren solo a los resultados mostrados.", "Tarjeta ancha", "Tarjeta estándar", "Diseño de tarjetas", "Signature Glass", "Superficie decorativa de cristal. La composición nativa requiere Windows 11 x64, marco nativo, opacidad completa y una GPU adecuada; en otro caso se usa el material WPF.", "Análisis parcial — inventario completo sin confirmar: {0}.", "Últimas 24 muestras de eventos DXGI Present por segundo, no FPS verificados. Huecos = datos no disponibles.", "Ordenar", "Nombre", "Última partida", "Tamaño declarado", "Actualizaciones pendientes primero", "Solo actualizaciones pendientes", "{0:N0} instalaciones · {1:N0} grupos de títulos · tamaño declarado {2} · {3:N0} tamaños desconocidos · {4:N0} actualizaciones notificadas", "Solicitud enviada a la aplicación o al shell; resultado sin confirmar.", "Dominio", "Privado", "Público", "Cobertura del diagnóstico", "{0:N0}/{1:N0} comprobaciones con datos disponibles · intervalo de puntuación {2}");
        Add("ko", "감지된 구성 요소의 개략도이며 실제 물리적 토폴로지가 아닙니다.", "비율은 표시된 결과만을 기준으로 합니다.", "넓은 카드", "기본 카드", "카드 레이아웃", "Signature Glass", "장식용 유리 표면입니다. 네이티브 합성에는 Windows 11 x64, 기본 창 프레임, 완전 불투명도 및 적합한 GPU가 필요하며, 그 외에는 WPF 재질을 사용합니다.", "부분 검색 — 전체 목록 미확인: {0}.", "최근 24개 DXGI Present 초당 이벤트 측정값입니다. 검증된 FPS가 아닙니다. 빈 구간은 측정값 없음입니다.", "정렬", "이름", "최근 플레이", "보고된 크기", "대기 업데이트 우선", "대기 업데이트만", "설치 {0:N0}개 · 제목 그룹 {1:N0}개 · 보고된 크기 {2} · 크기 미상 {3:N0}개 · 보고된 업데이트 {4:N0}개", "앱 또는 셸에 요청을 전달했습니다. 결과는 확인되지 않았습니다.", "도메인", "개인", "공용", "진단 범위", "{0:N0}/{1:N0}개 검사 데이터 확인 · 점수 범위 {2}");
        Add("zh", "检测到的组件示意图，并非实际物理拓扑。", "比例仅基于显示的结果。", "宽卡片", "标准卡片", "卡片布局", "Signature Glass", "装饰性玻璃表面。原生合成需要 Windows 11 x64、原生窗口框架、完全不透明度和合适的 GPU；否则使用 WPF 材质。", "部分扫描 — 未确认完整清单：{0}。", "最近 24 个 DXGI Present 每秒事件速率样本，并非已验证的 FPS。空缺表示无可用样本。", "排序", "名称", "上次游玩", "报告的大小", "待更新优先", "仅待更新", "{0:N0} 个安装项 · {1:N0} 个标题组 · 报告大小 {2} · {3:N0} 个未知大小 · {4:N0} 个报告的更新", "请求已交给应用或系统外壳；结果尚未确认。", "域", "专用", "公用", "诊断覆盖率", "{0:N0}/{1:N0} 项检查有可用证据 · 评分范围 {2}");
        Add("it", "Schema dei componenti rilevati, non della topologia fisica.", "Le proporzioni riguardano solo i risultati visualizzati.", "Scheda larga", "Scheda standard", "Layout schede", "Signature Glass", "Superficie decorativa in vetro. La composizione nativa richiede Windows 11 x64, cornice nativa, opacità completa e GPU idonea; altrimenti viene usato il materiale WPF.", "Scansione parziale — inventario completo non confermato: {0}.", "Ultimi 24 campioni di eventi DXGI Present al secondo, non FPS verificati. Interruzioni = dati non disponibili.", "Ordina", "Nome", "Ultima partita", "Dimensione dichiarata", "Aggiornamenti in sospeso prima", "Solo aggiornamenti in sospeso", "{0:N0} installazioni · {1:N0} gruppi di titoli · dimensione dichiarata {2} · {3:N0} dimensioni sconosciute · {4:N0} aggiornamenti segnalati", "Richiesta inoltrata all’app o alla shell; esito non confermato.", "Dominio", "Privato", "Pubblico", "Copertura diagnostica", "{0:N0}/{1:N0} controlli con dati disponibili · intervallo punteggio {2}");
        Add("ru", "Схема обнаруженных компонентов, а не физическая топология.", "Доли рассчитаны только по отображаемым результатам.", "Широкая карточка", "Обычная карточка", "Расположение карточек", "Signature Glass", "Декоративная стеклянная поверхность. Нативная композиция требует Windows 11 x64, стандартной рамки окна, полной непрозрачности и подходящего GPU; иначе используется материал WPF.", "Частичное сканирование — полный список не подтверждён: {0}.", "Последние 24 измерения событий DXGI Present в секунду, не подтверждённые FPS. Пропуски = нет данных.", "Сортировка", "Название", "Последний запуск", "Указанный размер", "Сначала ожидающие обновления", "Только ожидающие обновления", "{0:N0} установок · {1:N0} групп названий · указанный размер {2} · {3:N0} неизвестных размеров · {4:N0} заявленных обновлений", "Запрос передан приложению или оболочке; результат не подтверждён.", "Доменный", "Частный", "Общедоступный", "Охват диагностики", "{0:N0}/{1:N0} проверок с доступными данными · диапазон оценки {2}");
        Add("ja", "検出された部品の概略図であり、実際の物理構成ではありません。", "割合は表示中の結果のみを対象としています。", "幅広カード", "標準カード", "カード配置", "Signature Glass", "装飾用のガラス表面です。ネイティブ合成には Windows 11 x64、標準ウィンドウ枠、完全な不透明度、対応 GPU が必要です。それ以外は WPF マテリアルを使用します。", "部分スキャン — 完全な一覧を確認できませんでした: {0}。", "直近24回の DXGI Present イベント毎秒の測定値です。検証済み FPS ではありません。空白は測定値なしを示します。", "並べ替え", "名前", "最終プレイ", "報告サイズ", "保留中の更新を優先", "保留中の更新のみ", "インストール {0:N0} 件 · タイトルグループ {1:N0} 件 · 報告サイズ {2} · サイズ不明 {3:N0} 件 · 報告された更新 {4:N0} 件", "アプリまたはシェルに要求を渡しました。結果は確認されていません。", "ドメイン", "プライベート", "パブリック", "診断の網羅率", "{0:N0}/{1:N0} 件のチェックでデータを確認 · スコア範囲 {2}");
        Add("pt", "Esquema dos componentes detetados, não da topologia física.", "As proporções referem-se apenas aos resultados apresentados.", "Cartão largo", "Cartão normal", "Disposição dos cartões", "Signature Glass", "Superfície decorativa de vidro. A composição nativa requer Windows 11 x64, moldura nativa, opacidade total e GPU adequada; caso contrário utiliza-se o material WPF.", "Análise parcial — inventário completo não confirmado: {0}.", "Últimas 24 amostras de eventos DXGI Present por segundo, não FPS verificados. Lacunas = dados indisponíveis.", "Ordenar", "Nome", "Última sessão", "Tamanho declarado", "Atualizações pendentes primeiro", "Só atualizações pendentes", "{0:N0} instalações · {1:N0} grupos de títulos · tamanho declarado {2} · {3:N0} tamanhos desconhecidos · {4:N0} atualizações indicadas", "Pedido entregue à aplicação ou ao shell; resultado não confirmado.", "Domínio", "Privado", "Público", "Cobertura do diagnóstico", "{0:N0}/{1:N0} verificações com dados disponíveis · intervalo da pontuação {2}");
        Add("tr", "Algılanan bileşenlerin şemasıdır, fiziksel topoloji değildir.", "Oranlar yalnızca görüntülenen sonuçlara aittir.", "Geniş kart", "Standart kart", "Kart düzeni", "Signature Glass", "Dekoratif cam yüzey. Yerel birleştirme Windows 11 x64, yerel pencere çerçevesi, tam opaklık ve uygun GPU gerektirir; aksi halde WPF malzemesi kullanılır.", "Kısmi tarama — tam envanter doğrulanmadı: {0}.", "Saniye başına son 24 DXGI Present olay ölçümü; doğrulanmış FPS değildir. Boşluklar = ölçüm yok.", "Sırala", "Ad", "Son oynama", "Bildirilen boyut", "Bekleyen güncellemeler önce", "Yalnız bekleyen güncellemeler", "{0:N0} kurulum · {1:N0} başlık grubu · bildirilen boyut {2} · {3:N0} bilinmeyen boyut · {4:N0} bildirilen güncelleme", "İstek uygulamaya veya kabuğa iletildi; sonuç doğrulanmadı.", "Etki alanı", "Özel", "Genel", "Tanılama kapsamı", "{0:N0}/{1:N0} denetim için veri mevcut · puan aralığı {2}");
        Add("ar", "رسم تخطيطي للمكونات المكتشفة، وليس للتوزيع المادي الفعلي.", "تستند النسب إلى النتائج المعروضة فقط.", "بطاقة عريضة", "بطاقة قياسية", "تخطيط البطاقات", "Signature Glass", "سطح زجاجي زخرفي. يتطلب التركيب الأصلي Windows 11 x64 وإطار نافذة أصليًا وعتامة كاملة ووحدة رسومات مناسبة؛ وإلا تُستخدم مادة WPF.", "فحص جزئي — لم يتم تأكيد القائمة الكاملة: {0}.", "آخر 24 عينة لمعدل أحداث DXGI Present في الثانية، وليس FPS موثقًا. الفجوات = عينات غير متاحة.", "ترتيب", "الاسم", "آخر لعب", "الحجم المبلغ عنه", "التحديثات المعلقة أولاً", "التحديثات المعلقة فقط", "{0:N0} تثبيتات · {1:N0} مجموعات عناوين · الحجم المبلغ عنه {2} · {3:N0} أحجام مجهولة · {4:N0} تحديثات مبلغ عنها", "تم تمرير الطلب إلى التطبيق أو الصدفة؛ النتيجة غير مؤكدة.", "المجال", "خاص", "عام", "تغطية التشخيص", "{0:N0}/{1:N0} فحوص تتوفر لها بيانات · نطاق الدرجة {2}");
        Add("hi", "पहचाने गए घटकों का योजनात्मक चित्र, वास्तविक भौतिक संरचना नहीं।", "अनुपात केवल प्रदर्शित परिणामों पर आधारित हैं।", "चौड़ा कार्ड", "मानक कार्ड", "कार्ड लेआउट", "Signature Glass", "सजावटी काँच की सतह। नेटिव कंपोज़िशन के लिए Windows 11 x64, नेटिव विंडो फ़्रेम, पूर्ण अपारदर्शिता और उपयुक्त GPU आवश्यक हैं; अन्यथा WPF सामग्री इस्तेमाल होती है।", "आंशिक स्कैन — पूरी सूची की पुष्टि नहीं हुई: {0}।", "प्रति सेकंड DXGI Present इवेंट दर के पिछले 24 नमूने, सत्यापित FPS नहीं। खाली स्थान = नमूना उपलब्ध नहीं।", "क्रमबद्ध करें", "नाम", "अंतिम बार खेला", "बताया गया आकार", "लंबित अपडेट पहले", "केवल लंबित अपडेट", "{0:N0} इंस्टॉलेशन · {1:N0} शीर्षक समूह · बताया गया आकार {2} · {3:N0} अज्ञात आकार · {4:N0} रिपोर्ट किए गए अपडेट", "अनुरोध ऐप या शेल को भेजा गया; परिणाम की पुष्टि नहीं हुई।", "डोमेन", "निजी", "सार्वजनिक", "निदान कवरेज", "{0:N0}/{1:N0} जाँचों के लिए डेटा उपलब्ध · स्कोर सीमा {2}");
        LanguageService.AllTranslations["el"].Add("Visual_CardFullWidth", "Πλακίδιο πλήρους πλάτους");
        LanguageService.AllTranslations["en"].Add("Visual_CardFullWidth", "Full-width card");
        LanguageService.AllTranslations["de"].Add("Visual_CardFullWidth", "Karte in voller Breite");
        LanguageService.AllTranslations["fr"].Add("Visual_CardFullWidth", "Carte pleine largeur");
        LanguageService.AllTranslations["es"].Add("Visual_CardFullWidth", "Tarjeta de ancho completo");
        LanguageService.AllTranslations["ko"].Add("Visual_CardFullWidth", "전체 너비 카드");
        LanguageService.AllTranslations["zh"].Add("Visual_CardFullWidth", "全宽卡片");
        LanguageService.AllTranslations["it"].Add("Visual_CardFullWidth", "Scheda a larghezza intera");
        LanguageService.AllTranslations["ru"].Add("Visual_CardFullWidth", "Карточка на всю ширину");
        LanguageService.AllTranslations["ja"].Add("Visual_CardFullWidth", "全幅カード");
        LanguageService.AllTranslations["pt"].Add("Visual_CardFullWidth", "Cartão de largura total");
        LanguageService.AllTranslations["tr"].Add("Visual_CardFullWidth", "Tam genişlikte kart");
        LanguageService.AllTranslations["ar"].Add("Visual_CardFullWidth", "بطاقة بعرض كامل");
        LanguageService.AllTranslations["hi"].Add("Visual_CardFullWidth", "पूरी चौड़ाई वाला कार्ड");
        LanguageService.AllTranslations["el"].Add("Visual_ChartResize", "Ύψος γραφήματος (σύρε ή ↑/↓, Home για επαναφορά)");
        LanguageService.AllTranslations["el"].Add("Visual_ChartReset", "Επαναφορά ύψους γραφήματος");
        LanguageService.AllTranslations["en"].Add("Visual_ChartResize", "Chart height (drag or ↑/↓, Home to reset)");
        LanguageService.AllTranslations["en"].Add("Visual_ChartReset", "Reset chart height");
        LanguageService.AllTranslations["de"].Add("Visual_ChartResize", "Diagrammhöhe (ziehen oder ↑/↓, Pos1 zum Zurücksetzen)");
        LanguageService.AllTranslations["de"].Add("Visual_ChartReset", "Diagrammhöhe zurücksetzen");
        LanguageService.AllTranslations["fr"].Add("Visual_ChartResize", "Hauteur du graphique (glisser ou ↑/↓, Origine pour réinitialiser)");
        LanguageService.AllTranslations["fr"].Add("Visual_ChartReset", "Réinitialiser la hauteur");
        LanguageService.AllTranslations["es"].Add("Visual_ChartResize", "Altura del gráfico (arrastrar o ↑/↓, Inicio para restablecer)");
        LanguageService.AllTranslations["es"].Add("Visual_ChartReset", "Restablecer altura");
        LanguageService.AllTranslations["ko"].Add("Visual_ChartResize", "차트 높이 (드래그 또는 ↑/↓, Home으로 초기화)");
        LanguageService.AllTranslations["ko"].Add("Visual_ChartReset", "차트 높이 초기화");
        LanguageService.AllTranslations["zh"].Add("Visual_ChartResize", "图表高度（拖动或 ↑/↓，Home 重置）");
        LanguageService.AllTranslations["zh"].Add("Visual_ChartReset", "重置图表高度");
        LanguageService.AllTranslations["it"].Add("Visual_ChartResize", "Altezza grafico (trascina o ↑/↓, Home per ripristinare)");
        LanguageService.AllTranslations["it"].Add("Visual_ChartReset", "Ripristina altezza grafico");
        LanguageService.AllTranslations["ru"].Add("Visual_ChartResize", "Высота графика (перетащите или ↑/↓, Home для сброса)");
        LanguageService.AllTranslations["ru"].Add("Visual_ChartReset", "Сбросить высоту графика");
        LanguageService.AllTranslations["ja"].Add("Visual_ChartResize", "グラフの高さ（ドラッグまたは ↑/↓、Home でリセット）");
        LanguageService.AllTranslations["ja"].Add("Visual_ChartReset", "グラフの高さをリセット");
        LanguageService.AllTranslations["pt"].Add("Visual_ChartResize", "Altura do gráfico (arrastar ou ↑/↓, Home para repor)");
        LanguageService.AllTranslations["pt"].Add("Visual_ChartReset", "Repor altura do gráfico");
        LanguageService.AllTranslations["tr"].Add("Visual_ChartResize", "Grafik yüksekliği (sürükle veya ↑/↓, Home ile sıfırla)");
        LanguageService.AllTranslations["tr"].Add("Visual_ChartReset", "Grafik yüksekliğini sıfırla");
        LanguageService.AllTranslations["ar"].Add("Visual_ChartResize", "ارتفاع الرسم (سحب أو ↑/↓، Home لإعادة الضبط)");
        LanguageService.AllTranslations["ar"].Add("Visual_ChartReset", "إعادة ضبط ارتفاع الرسم");
        LanguageService.AllTranslations["hi"].Add("Visual_ChartResize", "चार्ट की ऊँचाई (खींचें या ↑/↓, Home से रीसेट)");
        LanguageService.AllTranslations["hi"].Add("Visual_ChartReset", "चार्ट की ऊँचाई रीसेट करें");
        LanguageService.AllTranslations["el"].Add("Visual_WidthResize", "Πλάτος πλακιδίου (σύρε ή ←/→, Home για επαναφορά)");
        LanguageService.AllTranslations["en"].Add("Visual_WidthResize", "Card width (drag or ←/→, Home to reset)");
        LanguageService.AllTranslations["de"].Add("Visual_WidthResize", "Kartenbreite (ziehen oder ←/→, Pos1 zum Zurücksetzen)");
        LanguageService.AllTranslations["fr"].Add("Visual_WidthResize", "Largeur de carte (glisser ou ←/→, Origine pour réinitialiser)");
        LanguageService.AllTranslations["es"].Add("Visual_WidthResize", "Ancho de tarjeta (arrastrar o ←/→, Inicio para restablecer)");
        LanguageService.AllTranslations["ko"].Add("Visual_WidthResize", "카드 너비 (드래그 또는 ←/→, Home으로 초기화)");
        LanguageService.AllTranslations["zh"].Add("Visual_WidthResize", "卡片宽度（拖动或 ←/→，Home 重置）");
        LanguageService.AllTranslations["it"].Add("Visual_WidthResize", "Larghezza scheda (trascina o ←/→, Home per ripristinare)");
        LanguageService.AllTranslations["ru"].Add("Visual_WidthResize", "Ширина карточки (перетащите или ←/→, Home для сброса)");
        LanguageService.AllTranslations["ja"].Add("Visual_WidthResize", "カード幅（ドラッグまたは ←/→、Home でリセット）");
        LanguageService.AllTranslations["pt"].Add("Visual_WidthResize", "Largura do cartão (arrastar ou ←/→, Home para repor)");
        LanguageService.AllTranslations["tr"].Add("Visual_WidthResize", "Kart genişliği (sürükle veya ←/→, Home ile sıfırla)");
        LanguageService.AllTranslations["ar"].Add("Visual_WidthResize", "عرض البطاقة (سحب أو ←/→، Home لإعادة الضبط)");
        LanguageService.AllTranslations["hi"].Add("Visual_WidthResize", "कार्ड की चौड़ाई (खींचें या ←/→, Home से रीसेट)");
        static void Add(string language, string hardware, string storage, string wide, string standard, string layout, string glass, string glassDescription, string partialScan, string presentHistory, string sort, string sortName, string sortPlayed, string sortSize, string sortUpdates, string onlyUpdates, string evidenceSummary, string gameHandoff, string domain, string privateProfile, string publicProfile, string coverage, string coverageSummary)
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
            catalog.Add("Visual_PresentHistory", presentHistory);
            catalog.Add("Visual_GameSort", sort);
            catalog.Add("Visual_GameSortName", sortName);
            catalog.Add("Visual_GameSortPlayed", sortPlayed);
            catalog.Add("Visual_GameSortSize", sortSize);
            catalog.Add("Visual_GameSortUpdates", sortUpdates);
            catalog.Add("Visual_GameOnlyUpdates", onlyUpdates);
            catalog.Add("Visual_GameEvidenceSummary", evidenceSummary);
            catalog.Add("Visual_GameHandoff", gameHandoff);
            catalog.Add("Visual_FirewallDomain", domain);
            catalog.Add("Visual_FirewallPrivate", privateProfile);
            catalog.Add("Visual_FirewallPublic", publicProfile);
            catalog.Add("Visual_DiagnosticCoverage", coverage);
            catalog.Add("Visual_DiagnosticCoverageSummary", coverageSummary);
        }
    }
}
