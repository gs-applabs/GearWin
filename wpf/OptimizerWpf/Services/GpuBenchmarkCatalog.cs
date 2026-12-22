using System.Runtime.CompilerServices;
namespace OptimizerWpf.Services;
internal static class GpuBenchmarkCatalog
{
    [ModuleInitializer]
    internal static void Register()
    {
        Add("el", "GPU — αντιγραφή και ανάγνωση D3D11", "32 MiB σε 8 επαληθευμένα buffer. Επιλέξτε τοπική κάρτα υλικού με μοναδική αντιστοίχιση αισθητήρα θερμοκρασίας. Περιλαμβάνει χρόνο οδηγού/CPU, όχι FPS ή ωμή ταχύτητα VRAM.", "Δεν επιβεβαιώθηκε επιλέξιμη κάρτα υλικού με μοναδική ταυτότητα. Δεν χρησιμοποιείται λογισμική εφεδρεία.", "Δεν επιβεβαιώθηκε η θερμοκρασία της συγκεκριμένης GPU. Η δοκιμή σταματά.", "Θερμική διακοπή GPU: {0}°C, όριο {1}°C.", "{0}: {1:N1} MiB/s · {2:N3} s · μέγιστη παρατηρούμενη θερμοκρασία {3}°C. Επαληθευμένη ανάγνωση.");
        Add("en", "GPU — D3D11 copy and readback", "32 MiB in 8 verified buffers. Select a local hardware adapter with an unambiguous temperature sensor. Includes driver/CPU time, not FPS or raw VRAM bandwidth.", "No eligible uniquely identified hardware adapter was confirmed. No software fallback.", "Temperature of this exact GPU was not confirmed. Test stopped.", "GPU thermal stop: {0}°C, limit {1}°C.", "{0}: {1:N1} MiB/s · {2:N3} s · highest observed temperature {3}°C. Verified readback.");
        Add("de", "GPU — D3D11-Kopie und Rücklesen", "32 MiB in 8 geprüften Puffern. Lokalen Hardwareadapter mit eindeutigem Temperatursensor wählen. Treiber-/CPU-Zeit, keine FPS oder rohe VRAM-Bandbreite.", "Kein eindeutig identifizierter geeigneter Hardwareadapter bestätigt. Kein Software-Ersatz.", "Temperatur dieser GPU nicht bestätigt. Test gestoppt.", "GPU-Temperaturstopp: {0}°C, Grenze {1}°C.", "{0}: {1:N1} MiB/s · {2:N3} s · höchste beobachtete Temperatur {3}°C. Rücklesen geprüft.");
        Add("fr", "GPU — copie et relecture D3D11", "32 Mio en 8 tampons vérifiés. Choisir un adaptateur matériel local avec capteur de température non ambigu. Temps pilote/CPU inclus, pas les FPS ni la bande passante VRAM brute.", "Aucun adaptateur matériel admissible et identifié sans ambiguïté confirmé. Aucun repli logiciel.", "Température de ce GPU non confirmée. Test arrêté.", "Arrêt thermique GPU : {0}°C, limite {1}°C.", "{0} : {1:N1} Mio/s · {2:N3} s · température maximale observée {3}°C. Relecture vérifiée.");
        Add("es", "GPU — copia y lectura D3D11", "32 MiB en 8 búferes verificados. Seleccionar un adaptador de hardware local con sensor térmico inequívoco. Incluye tiempo de controlador/CPU, no FPS ni ancho de banda bruto VRAM.", "No se confirmó un adaptador de hardware elegible e inequívoco. Sin alternativa de software.", "Temperatura de esta GPU no confirmada. Prueba detenida.", "Parada térmica GPU: {0}°C, límite {1}°C.", "{0}: {1:N1} MiB/s · {2:N3} s · máxima temperatura observada {3}°C. Lectura verificada.");
        Add("it", "GPU — copia e rilettura D3D11", "32 MiB in 8 buffer verificati. Selezionare un adattatore hardware locale con sensore termico univoco. Include tempi driver/CPU, non FPS o banda VRAM grezza.", "Nessun adattatore hardware idoneo e univoco confermato. Nessun ripiego software.", "Temperatura di questa GPU non confermata. Test interrotto.", "Arresto termico GPU: {0}°C, limite {1}°C.", "{0}: {1:N1} MiB/s · {2:N3} s · massima temperatura osservata {3}°C. Rilettura verificata.");
        Add("pt", "GPU — cópia e leitura D3D11", "32 MiB em 8 buffers verificados. Selecionar um adaptador físico local com sensor térmico inequívoco. Inclui tempo do controlador/CPU, não FPS nem largura de banda VRAM bruta.", "Nenhum adaptador físico elegível e inequívoco confirmado. Sem alternativa de software.", "Temperatura desta GPU não confirmada. Teste interrompido.", "Paragem térmica GPU: {0}°C, limite {1}°C.", "{0}: {1:N1} MiB/s · {2:N3} s · máxima temperatura observada {3}°C. Leitura verificada.");
        Add("ru", "GPU — копирование и чтение D3D11", "32 МиБ в 8 проверенных буферах. Выберите локальный аппаратный адаптер с однозначным датчиком температуры. Учитывается время драйвера/ЦП, не FPS и не сырая пропускная способность VRAM.", "Подходящий однозначно идентифицированный аппаратный адаптер не подтверждён. Программный режим не используется.", "Температура этой GPU не подтверждена. Тест остановлен.", "Тепловая остановка GPU: {0}°C, предел {1}°C.", "{0}: {1:N1} МиБ/с · {2:N3} с · максимальная наблюдаемая температура {3}°C. Чтение проверено.");
        Add("tr", "GPU — D3D11 kopyalama ve geri okuma", "8 doğrulanmış arabellekte 32 MiB. Kesin sıcaklık sensörü olan yerel donanım bağdaştırıcısını seçin. Sürücü/CPU süresi dahil; FPS veya ham VRAM bant genişliği değil.", "Benzersiz tanımlı uygun donanım bağdaştırıcısı doğrulanmadı. Yazılım yedeği yok.", "Bu GPU'nun sıcaklığı doğrulanmadı. Test durdu.", "GPU termal durdurma: {0}°C, sınır {1}°C.", "{0}: {1:N1} MiB/s · {2:N3} sn · gözlenen en yüksek sıcaklık {3}°C. Geri okuma doğrulandı.");
        Add("zh", "GPU — D3D11 复制和回读", "8 个已验证缓冲区，共 32 MiB。选择具有明确温度传感器的本地硬件适配器。包含驱动程序/CPU 时间，不是 FPS 或原始显存带宽。", "未确认唯一标识的合格硬件适配器。不使用软件回退。", "未确认此 GPU 的温度。测试停止。", "GPU 温度停止：{0}°C，限值 {1}°C。", "{0}：{1:N1} MiB/s · {2:N3} 秒 · 最高观测温度 {3}°C。回读已验证。");
        Add("ja", "GPU — D3D11 コピーと読み戻し", "8 個の検証済みバッファーで 32 MiB。明確な温度センサーを持つローカルハードウェアアダプターを選択してください。ドライバー/CPU 時間を含み、FPS や生の VRAM 帯域幅ではありません。", "一意に識別できる適格なハードウェアアダプターを確認できません。ソフトウェアへの代替はありません。", "この GPU の温度が確認できません。テスト停止。", "GPU 温度停止：{0}°C、上限 {1}°C。", "{0}: {1:N1} MiB/s · {2:N3} 秒 · 観測最高温度 {3}°C。読み戻し検証済み。");
        Add("ko", "GPU — D3D11 복사 및 읽기", "검증된 버퍼 8개로 32 MiB. 명확한 온도 센서가 있는 로컬 하드웨어 어댑터를 선택하세요. 드라이버/CPU 시간을 포함하며 FPS나 순수 VRAM 대역폭이 아닙니다.", "고유하게 식별되는 적격 하드웨어 어댑터가 확인되지 않았습니다. 소프트웨어 대체 없음.", "해당 GPU 온도를 확인하지 못했습니다. 테스트 중지.", "GPU 온도 중지: {0}°C, 한도 {1}°C.", "{0}: {1:N1} MiB/s · {2:N3}초 · 최고 관측 온도 {3}°C. 읽기 검증 완료.");
        Add("ar", "GPU — نسخ وقراءة D3D11", "32 MiB في 8 مخازن مؤقتة تم التحقق منها. اختر محول عتاد محليًا بمستشعر حرارة واضح. يشمل زمن برنامج التشغيل والمعالج، وليس FPS أو عرض نطاق VRAM الخام.", "لم يُؤكد محول عتاد مؤهل ذو هوية فريدة. لا بديل برمجي.", "لم تُؤكد حرارة وحدة GPU هذه. توقف الاختبار.", "توقف حراري GPU: {0}°C، الحد {1}°C.", "{0}: {1:N1} MiB/s · {2:N3} ثانية · أعلى حرارة مرصودة {3}°C. القراءة متحققة.");
        Add("hi", "GPU — D3D11 कॉपी और रीडबैक", "8 सत्यापित बफ़र में 32 MiB। स्पष्ट तापमान सेंसर वाला स्थानीय हार्डवेयर एडाप्टर चुनें। ड्राइवर/CPU समय शामिल है, FPS या कच्ची VRAM बैंडविड्थ नहीं।", "अद्वितीय पहचान वाला योग्य हार्डवेयर एडाप्टर पुष्ट नहीं हुआ। सॉफ़्टवेयर विकल्प नहीं।", "इस GPU का तापमान पुष्ट नहीं हुआ। परीक्षण रुका।", "GPU तापीय रोक: {0}°C, सीमा {1}°C।", "{0}: {1:N1} MiB/s · {2:N3} सेकंड · अधिकतम देखा गया तापमान {3}°C। रीडबैक सत्यापित।");
        void Add(string language, string title, string description, string adapter, string sensor, string stop, string result)
        {
            var catalog = LanguageService.AllTranslations[language];
            catalog.Add("GpuBench_Title", title);
            catalog.Add("GpuBench_Description", description);
            catalog.Add("GpuBench_AdapterRequired", adapter);
            catalog.Add("GpuBench_SensorRequired", sensor);
            catalog.Add("GpuBench_ThermalStop", stop);
            catalog.Add("GpuBench_Result", result);
            catalog.Add("GpuBench_Select", language switch
            {
                "el" => "Επιλογή GPU",
                "en" => "Select GPU",
                "de" => "GPU auswählen",
                "fr" => "Choisir le GPU",
                "es" => "Seleccionar GPU",
                "it" => "Seleziona GPU",
                "pt" => "Selecionar GPU",
                "ru" => "Выбрать GPU",
                "tr" => "GPU seç",
                "zh" => "选择 GPU",
                "ja" => "GPU を選択",
                "ko" => "GPU 선택",
                "ar" => "اختيار GPU",
                "hi" => "GPU चुनें",
                _ => "Select GPU"
            });
        }
    }
}
