using System.Collections.Generic;

namespace OptimizerWpf.Services;

// Scoped extension for new transfer controls. Uses the existing language selection;
// no second preference or language event. Consolidate into the main translation
// catalog once its large source file can be edited without truncation.
internal enum TransferText
{
    Copy, Bundle, Verify, Stage, GameSaves, OfflineKit, Verifying, Staging, SelectBundle, Destination, ConfirmStage
}

internal static class TransferLocalization
{
    private static readonly Dictionary<string, string[]> Values = new(System.StringComparer.OrdinalIgnoreCase)
    {
        ["el"] = new[] { "Αντιγραφή σε νέο φάκελο", "Πακέτο επιλεγμένων φακέλων", "Επαλήθευση πακέτου προφίλ", "Ανάκτηση πακέτου σε νέο φάκελο", "Ανάκτηση αποθηκεύσεων σε νέο φάκελο", "Πακέτο offline κλωνοποίησης / επαναφοράς (ειδικοί)", "Επαλήθευση πακέτου…", "Ανάκτηση και επαλήθευση πακέτου…", "Επιλέξτε ένα ολοκληρωμένο πακέτο προφίλ", "Επιλέξτε φάκελο προορισμού", "Το πακέτο θα επαληθευτεί και θα αντιγραφεί σε νέο φάκελο. Δεν θα αντικατασταθούν ενεργές ρυθμίσεις. Συνέχεια;" },
        ["en"] = new[] { "Copy to new folder", "Selected folder bundle", "Verify profile bundle", "Recover bundle to new folder", "Recover game saves to new folder", "Offline clone / restore kit (expert)", "Verifying bundle…", "Recovering and verifying bundle…", "Select a complete profile bundle", "Select destination folder", "The bundle will be verified and copied to a new folder. Live settings will not be overwritten. Continue?" },
        ["de"] = new[] { "In neuen Ordner kopieren", "Paket ausgewählter Ordner", "Profilpaket prüfen", "Paket in neuen Ordner wiederherstellen", "Spielstände in neuen Ordner wiederherstellen", "Offline-Klon-/Wiederherstellungspaket (Experten)", "Paket wird geprüft…", "Paket wird wiederhergestellt und geprüft…", "Vollständiges Profilpaket auswählen", "Zielordner auswählen", "Das Paket wird geprüft und in einen neuen Ordner kopiert. Aktive Einstellungen werden nicht überschrieben. Fortfahren?" },
        ["fr"] = new[] { "Copier dans un nouveau dossier", "Ensemble de dossiers sélectionnés", "Vérifier le profil", "Restaurer le profil dans un nouveau dossier", "Restaurer les sauvegardes de jeux dans un nouveau dossier", "Kit de clonage/restauration hors ligne (experts)", "Vérification du profil…", "Restauration et vérification du profil…", "Sélectionner un profil complet", "Sélectionner le dossier de destination", "Le profil sera vérifié et copié dans un nouveau dossier. Les paramètres actifs ne seront pas écrasés. Continuer ?" },
        ["es"] = new[] { "Copiar a una carpeta nueva", "Paquete de carpetas seleccionadas", "Verificar paquete de perfil", "Recuperar paquete en una carpeta nueva", "Recuperar partidas guardadas en una carpeta nueva", "Kit de clonación/restauración sin conexión (expertos)", "Verificando paquete…", "Recuperando y verificando paquete…", "Seleccionar un paquete de perfil completo", "Seleccionar carpeta de destino", "El paquete se verificará y copiará en una carpeta nueva. No se sobrescribirán los ajustes activos. ¿Continuar?" },
        ["it"] = new[] { "Copia in una nuova cartella", "Pacchetto delle cartelle selezionate", "Verifica pacchetto del profilo", "Ripristina il pacchetto in una nuova cartella", "Ripristina i salvataggi in una nuova cartella", "Kit di clonazione/ripristino offline (esperti)", "Verifica del pacchetto…", "Ripristino e verifica del pacchetto…", "Seleziona un pacchetto del profilo completo", "Seleziona la cartella di destinazione", "Il pacchetto verrà verificato e copiato in una nuova cartella. Le impostazioni attive non verranno sovrascritte. Continuare?" },
        ["ru"] = new[] { "Копировать в новую папку", "Пакет выбранных папок", "Проверить пакет профиля", "Восстановить пакет в новую папку", "Восстановить сохранения игр в новую папку", "Автономный комплект клонирования/восстановления (экспертный)", "Проверка пакета…", "Восстановление и проверка пакета…", "Выберите полный пакет профиля", "Выберите папку назначения", "Пакет будет проверен и скопирован в новую папку. Текущие настройки не будут перезаписаны. Продолжить?" },
        ["zh"] = new[] { "复制到新文件夹", "所选文件夹包", "验证配置文件包", "将包恢复到新文件夹", "将游戏存档恢复到新文件夹", "离线克隆/恢复工具包（高级）", "正在验证包…", "正在恢复并验证包…", "选择完整的配置文件包", "选择目标文件夹", "将验证此包并复制到新文件夹。不会覆盖当前设置。是否继续？" },
        ["ja"] = new[] { "新しいフォルダーにコピー", "選択したフォルダーのパッケージ", "プロファイルパッケージを検証", "パッケージを新しいフォルダーに復元", "ゲームのセーブデータを新しいフォルダーに復元", "オフラインクローン／復元キット（上級者向け）", "パッケージを検証中…", "パッケージを復元・検証中…", "完全なプロファイルパッケージを選択", "保存先フォルダーを選択", "パッケージを検証し、新しいフォルダーにコピーします。現在の設定は上書きされません。続行しますか？" },
        ["pt"] = new[] { "Copiar para nova pasta", "Pacote de pastas selecionadas", "Verificar pacote de perfil", "Recuperar pacote para nova pasta", "Recuperar jogos salvos para nova pasta", "Kit de clonagem/restauração offline (avançado)", "Verificando pacote…", "Recuperando e verificando pacote…", "Selecione um pacote de perfil completo", "Selecione a pasta de destino", "O pacote será verificado e copiado para uma nova pasta. As configurações ativas não serão substituídas. Continuar?" },
        ["ko"] = new[] { "새 폴더에 복사", "선택한 폴더 패키지", "프로필 패키지 확인", "패키지를 새 폴더에 복구", "게임 저장 데이터를 새 폴더에 복구", "오프라인 복제/복원 키트(고급)", "패키지 확인 중…", "패키지 복구 및 확인 중…", "완전한 프로필 패키지 선택", "대상 폴더 선택", "패키지를 확인한 후 새 폴더에 복사합니다. 현재 설정은 덮어쓰지 않습니다. 계속하시겠습니까?" },
        ["tr"] = new[] { "Yeni klasöre kopyala", "Seçili klasör paketi", "Profil paketini doğrula", "Paketi yeni klasöre kurtar", "Oyun kayıtlarını yeni klasöre kurtar", "Çevrimdışı klonlama/geri yükleme kiti (uzman)", "Paket doğrulanıyor…", "Paket kurtarılıyor ve doğrulanıyor…", "Tam bir profil paketi seçin", "Hedef klasörü seçin", "Paket doğrulanıp yeni bir klasöre kopyalanacak. Etkin ayarların üzerine yazılmayacak. Devam edilsin mi?" },
        ["ar"] = new[] { "نسخ إلى مجلد جديد", "حزمة المجلدات المحددة", "التحقق من حزمة ملف التعريف", "استعادة الحزمة إلى مجلد جديد", "استعادة ملفات حفظ الألعاب إلى مجلد جديد", "مجموعة الاستنساخ والاستعادة دون اتصال (للمتخصصين)", "جارٍ التحقق من الحزمة…", "جارٍ استعادة الحزمة والتحقق منها…", "اختر حزمة ملف تعريف مكتملة", "اختر مجلد الوجهة", "سيتم التحقق من الحزمة ونسخها إلى مجلد جديد. لن يتم استبدال الإعدادات النشطة. هل تريد المتابعة؟" },
        ["hi"] = new[] { "नए फ़ोल्डर में कॉपी करें", "चुने हुए फ़ोल्डरों का पैकेज", "प्रोफ़ाइल पैकेज सत्यापित करें", "पैकेज को नए फ़ोल्डर में पुनर्प्राप्त करें", "गेम सेव को नए फ़ोल्डर में पुनर्प्राप्त करें", "ऑफ़लाइन क्लोन/पुनर्स्थापना किट (विशेषज्ञ)", "पैकेज सत्यापित हो रहा है…", "पैकेज पुनर्प्राप्त और सत्यापित हो रहा है…", "पूरा प्रोफ़ाइल पैकेज चुनें", "गंतव्य फ़ोल्डर चुनें", "पैकेज सत्यापित करके नए फ़ोल्डर में कॉपी किया जाएगा। मौजूदा सक्रिय सेटिंग्स नहीं बदली जाएंगी। जारी रखें?" },
    };

    internal static string T(TransferText key) =>
        (Values.TryGetValue(LanguageService.Current, out var texts) ? texts : Values["en"])[(int)key];
}
