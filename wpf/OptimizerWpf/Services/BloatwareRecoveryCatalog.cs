using System.Runtime.CompilerServices;
namespace OptimizerWpf.Services;
internal static class BloatwareRecoveryCatalog
{
    [ModuleInitializer]
    internal static void Register()
    {
        string[] keys = { "Blt_ReasonDataWorkflow", "Blt_ReasonOem", "Blt_StoreSearch", "Blt_StoreLibrary", "Blt_StoreRecoveryNotice" };
        Add("el", new[] { "Γνωστή εφαρμογή: μπορεί να περιέχει δεδομένα ή να υποστηρίζει εργασίες σας. Ελέγξτε και κρατήστε αντίγραφα πριν από αφαίρεση.", "Δηλωμένος εκδότης κατασκευαστή: ενδέχεται να υποστηρίζει υλικό, οδηγούς ή λειτουργίες συσκευής. Απαιτείται έλεγχος.", "Αναζήτηση στο Store", "Βιβλιοθήκη Store", "Άνοιγμα Microsoft Store; Ελέγξτε την ταυτότητα του προϊόντος. Η διαθεσιμότητα, η επανεγκατάσταση και η ανάκτηση δεδομένων δεν είναι εγγυημένες." });
        Add("en", new[] { "Known app: it may hold data or support your workflows. Review and back up before removal.", "Reported hardware-vendor publisher: may support hardware, drivers or device features. Review required.", "Search Store", "Store library", "Open Microsoft Store? Check the product identity. Availability, reinstallation and data recovery are not guaranteed." });
        Add("de", new[] { "Bekannte App: kann Daten enthalten oder Arbeitsabläufe unterstützen. Vor Entfernung prüfen und sichern.", "Gemeldeter Hardwarehersteller: kann Hardware, Treiber oder Gerätefunktionen unterstützen. Prüfung erforderlich.", "Store durchsuchen", "Store-Bibliothek", "Microsoft Store öffnen? Produktidentität prüfen. Verfügbarkeit, Neuinstallation und Datenwiederherstellung sind nicht garantiert." });
        Add("fr", new[] { "Application connue : peut contenir des données ou soutenir vos tâches. Vérifier et sauvegarder avant suppression.", "Éditeur matériel déclaré : peut prendre en charge le matériel, les pilotes ou les fonctions de l’appareil. Vérification requise.", "Rechercher dans le Store", "Bibliothèque du Store", "Ouvrir Microsoft Store ? Vérifiez l’identité du produit. Disponibilité, réinstallation et récupération des données non garanties." });
        Add("es", new[] { "Aplicación conocida: puede contener datos o facilitar tareas. Revisar y hacer copia antes de eliminar.", "Fabricante declarado: puede admitir hardware, controladores o funciones del dispositivo. Revisión necesaria.", "Buscar en Store", "Biblioteca de Store", "¿Abrir Microsoft Store? Compruebe la identidad del producto. No se garantizan disponibilidad, reinstalación ni recuperación de datos." });
        Add("it", new[] { "App nota: può contenere dati o supportare attività. Verificare e fare un backup prima di rimuoverla.", "Produttore hardware dichiarato: può supportare hardware, driver o funzioni del dispositivo. Verifica necessaria.", "Cerca nello Store", "Raccolta dello Store", "Aprire Microsoft Store? Verificare l’identità del prodotto. Disponibilità, reinstallazione e recupero dei dati non garantiti." });
        Add("pt", new[] { "Aplicação conhecida: pode conter dados ou apoiar tarefas. Rever e criar cópias antes de remover.", "Fabricante declarado: pode suportar hardware, controladores ou funções do dispositivo. Revisão necessária.", "Pesquisar na Store", "Biblioteca da Store", "Abrir Microsoft Store? Verifique a identidade do produto. Disponibilidade, reinstalação e recuperação de dados não garantidas." });
        Add("ru", new[] { "Известное приложение: может содержать данные или обеспечивать рабочие процессы. Проверьте и создайте копии перед удалением.", "Указанный изготовитель оборудования: может обеспечивать работу устройств и драйверов. Требуется проверка.", "Поиск в Store", "Библиотека Store", "Открыть Microsoft Store? Проверьте идентификатор продукта. Доступность, переустановка и восстановление данных не гарантированы." });
        Add("tr", new[] { "Bilinen uygulama: veri içerebilir veya iş akışlarını destekleyebilir. Kaldırmadan önce inceleyip yedekleyin.", "Bildirilen donanım üreticisi: donanım, sürücü veya cihaz özelliklerini destekleyebilir. İnceleme gerekli.", "Store’da ara", "Store kitaplığı", "Microsoft Store açılsın mı? Ürün kimliğini kontrol edin. Kullanılabilirlik, yeniden kurulum ve veri kurtarma garanti edilmez." });
        Add("zh", new[] { "已知应用：可能包含数据或支持工作流程。移除前请检查并备份。", "登记的硬件厂商：可能支持硬件、驱动或设备功能。需要检查。", "搜索 Store", "Store 库", "打开 Microsoft Store？请核对产品标识。不保证可用性、重新安装或数据恢复。" });
        Add("ja", new[] { "既知のアプリ：データを保持したり作業を支援したりする場合があります。削除前に確認しバックアップしてください。", "登録されたハードウェアメーカー：機器やドライバー、機能を支える場合があります。確認が必要です。", "Store で検索", "Store ライブラリ", "Microsoft Store を開きますか？製品の識別情報を確認してください。入手、再インストール、データ復旧は保証されません。" });
        Add("ko", new[] { "알려진 앱: 데이터나 작업 흐름을 지원할 수 있습니다. 제거 전에 검토하고 백업하세요.", "등록된 하드웨어 공급업체: 하드웨어, 드라이버 또는 장치 기능을 지원할 수 있습니다. 검토가 필요합니다.", "Store 검색", "Store 라이브러리", "Microsoft Store를 열까요? 제품 ID를 확인하세요. 제공 여부, 재설치 및 데이터 복구는 보장되지 않습니다." });
        Add("ar", new[] { "تطبيق معروف: قد يحتوي بيانات أو يدعم أعمالك. راجع وأنشئ نسخة احتياطية قبل الإزالة.", "الشركة المصنّعة المسجلة: قد تدعم الأجهزة أو برامج التشغيل أو وظائف الجهاز. يلزم التحقق.", "البحث في Store", "مكتبة Store", "فتح Microsoft Store؟ تحقق من هوية المنتج. لا ضمان للتوفر أو إعادة التثبيت أو استرداد البيانات." });
        Add("hi", new[] { "ज्ञात ऐप: डेटा रख सकता है या कार्यप्रवाह में सहायक हो सकता है। हटाने से पहले समीक्षा और बैकअप करें।", "दर्ज हार्डवेयर निर्माता: हार्डवेयर, ड्राइवर या डिवाइस सुविधाओं का समर्थन कर सकता है। समीक्षा आवश्यक है।", "Store में खोजें", "Store लाइब्रेरी", "Microsoft Store खोलें? उत्पाद पहचान जाँचें। उपलब्धता, पुनर्स्थापना और डेटा रिकवरी की गारंटी नहीं है।" });
        void Add(string language, string[] values)
        {
            var catalog = LanguageService.AllTranslations[language];
            for (int i = 0; i < keys.Length; i++) catalog.Add(keys[i], values[i]);
        }
    }
}
