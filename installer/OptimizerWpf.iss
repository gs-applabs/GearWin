; Πρόγραμμα εγκατάστασης (Inno Setup) για το GearWin - Complete PC Care.
; Ρητό αίτημα χρήστη: "φτιάξε μου πρόγραμμα εγκατάστασης με πρόβλεψη για συντόμευση στην επιφάνεια
; όπως στις επαγγελματικές εφαρμογές" - τυπικός οδηγός εγκατάστασης (wizard) με σελίδα "Πρόσθετες
; Εργασίες" όπου ο χρήστης επιλέγει αν θέλει συντόμευση στην Επιφάνεια Εργασίας (προεπιλογή: ναι,
; ίδιο μοτίβο με κάθε επαγγελματικό Windows installer - Chrome, VS Code, κ.λπ.), συν συντόμευση στο
; Μενού Έναρξης και καταχωρημένη απεγκατάσταση στο Πίνακα Ελέγχου/Ρυθμίσεις > Εφαρμογές.
;
; Η εφαρμογή απαιτεί ήδη Administrator σε κάθε εκκίνηση (app.manifest) - το ίδιο το installer τρέχει
; επίσης ως admin (PrivilegesRequired=admin) ώστε η εγκατάσταση σε Program Files και οι συντομεύσεις
; να λειτουργούν χωρίς επιπλέον προτροπές.
;
; Χτίσιμο: 1) dotnet publish -c Release -r win-x64 --self-contained true -o wpf\OptimizerWpf\publish\win-x64
;          2) ISCC.exe installer\OptimizerWpf.iss
; Το τελικό OptimizerWpf-Setup-3.1.0.exe καταλήγει στο installer\Output\.

; ΔΙΟΡΘΩΣΗ - ρητό αίτημα χρήστη: μετονομασία σε "GearWin" (υπότιτλος "Complete PC Care") - βλ.
; OptimizerWpf.csproj για την πλήρη αιτιολόγηση/έλεγχο εμπορικού σήματος.
#define MyAppName "GearWin - Complete PC Care"
#if Ver < EncodeVer(7,0,0)
  #error GearWin needs Inno Setup 7 or newer (an older compiler writes an older uninstaller that an upgrade keeps; see CHANGELOG 6.9.5)
#endif
#define MyAppVersion "7.5.0-dev.1"
#define MyAppPublisher "gs-applabs"
#define MyAppURL "https://github.com/gs-applabs/GearWin"
; ΝΕΟ - ρητό αίτημα χρήστη: "το όνομα του exe να προσαρμοστεί στο όνομα της εφαρμογής" - πρέπει να
; ταιριάζει ΑΚΡΙΒΩΣ με το <AssemblyName> στο OptimizerWpf.csproj (το πραγματικό όνομα του .exe που
; παράγει το dotnet publish μέσα στο MyPublishDir παρακάτω).
#define MyAppExeName "GearWin.exe"
#define MyPublishDir "..\wpf\OptimizerWpf\publish\win-x64"

[Setup]
AppId={{B7B4D3B0-7B2A-4B0C-9D5A-2F6C9A1E4D2A}
AppName={#MyAppName}
; Ο installer περιμένει/ζητά κλείσιμο της εφαρμογής (single-instance mutex, βλ. App.xaml.cs) αντί να αντικαταστήσει αρχεία σε τρέχουσα διεργασία.
AppMutex=GearWin.SingleInstance
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}/issues
AppUpdatesURL={#MyAppURL}/releases
VersionInfoCompany={#MyAppPublisher}
VersionInfoDescription={#MyAppName} Setup
VersionInfoVersion=7.5.0.0
VersionInfoProductName={#MyAppName}
VersionInfoProductVersion=7.5.0.0
VersionInfoProductTextVersion={#MyAppVersion}
VersionInfoCopyright=Copyright (c) 2026 gs-applabs
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
UninstallDisplayIcon={app}\{#MyAppExeName}
DisableProgramGroupPage=yes
OutputDir=Output
OutputBaseFilename=GearWin-Setup-{#MyAppVersion}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern dynamic
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
SetupIconFile=..\wpf\OptimizerWpf\AppIcon.ico
; 6.9.0: εικόνες wizard με το εικονίδιο του GearWin (δεν έχουν κείμενο - ο installer είναι σε 14 γλώσσες)· βλ. make_wizard_images.mjs
WizardImageFile=wizard-product-light.png
WizardImageFileDynamicDark=wizard-product-dark.png
WizardSmallImageFile=wizard\small-100.png,wizard\small-125.png,wizard\small-150.png,wizard\small-200.png
WizardSmallImageFileDynamicDark=wizard\small-100.png,wizard\small-125.png,wizard\small-150.png,wizard\small-200.png
WizardSmallImageBackColor=none
WizardSmallImageBackColorDynamicDark=none
DisableWelcomePage=no

; Ρητό αίτημα χρήστη: "είναι δωρεάν εφαρμογή με άδεια ανοιχτού κώδικα, ουδεμία ευθύνη φέρει η
; εφαρμογή για οποιαδήποτε ζημιά" - υποχρεωτική σελίδα αποδοχής άδειας (MIT License + αποποίηση
; ευθύνης) στον οδηγό εγκατάστασης, ένα ξεχωριστό .txt ανά γλώσσα ώστε να εμφανίζεται στη γλώσσα
; που επέλεξε ο χρήστης - ίδιο κείμενο με το License_Body στο LanguageService.cs (Menu_Help >
; License_Title μέσα στην ίδια την εφαρμογή).
; ΝΕΟ - ρητό αίτημα χρήστη: "γράψε ένα κείμενο για την εφαρμογή, για τον σκοπό και τις λειτουργίες
; της, για να χρησιμοποιηθεί στο αρχείο εγκατάστασης" - InfoBeforeFile προσθέτει μια σελίδα
; "Πληροφορίες" στον οδηγό (πριν την επιλογή φακέλου), ένα .txt ανά γλώσσα ίδιο μοτίβο με το
; LicenseFile παραπάνω, ώστε να εμφανίζεται στη γλώσσα που επέλεξε ο χρήστης.
[Languages]
Name: "greek"; MessagesFile: "Greek.isl"; LicenseFile: "license_el.txt"; InfoBeforeFile: "app_description_el.txt"
Name: "english"; MessagesFile: "compiler:Default.isl"; LicenseFile: "license_en.txt"; InfoBeforeFile: "app_description_en.txt"
Name: "german"; MessagesFile: "compiler:Languages\German.isl"; LicenseFile: "license_de.txt"; InfoBeforeFile: "app_description_de.txt"
Name: "french"; MessagesFile: "compiler:Languages\French.isl"; LicenseFile: "license_fr.txt"; InfoBeforeFile: "app_description_fr.txt"
; ΝΕΟ - ρητό αίτημα χρήστη: "ολοκληρωσε" (μετά από ερώτηση αν θέλει να επεκταθεί το ΙΔΙΟ το installer
; wizard UI σε 14 γλώσσες, όχι μόνο το κείμενο). Το Arabic.isl έρχεται έτοιμο με το Inno Setup (μαζί
; με RightToLeft=yes). Δεν υπάρχει επίσημο Hindi.isl στη διανομή του Inno Setup - φτιάχτηκε custom
; μετάφραση όλων των μηνυμάτων του wizard σε installer\Hindi.isl (μετάφραση του stock Default.isl).
Name: "arabic"; MessagesFile: "compiler:Languages\Arabic.isl"; LicenseFile: "license_ar.txt"; InfoBeforeFile: "app_description_ar.txt"
Name: "hindi"; MessagesFile: "Hindi.isl"; LicenseFile: "license_hi.txt"; InfoBeforeFile: "app_description_hi.txt"
; ΝΕΟ - ρητό αίτημα χρήστη: "εβαλες και τις υπολοιπες γλωσσες στον installer;" - πλήρης αντιστοίχιση
; του installer wizard με τις 14 γλώσσες που ήδη υποστηρίζει η ίδια η εφαρμογή. Spanish/Italian/
; Russian/Japanese/Korean/Portuguese.isl έρχονται έτοιμα με το Inno Setup. Δεν υπάρχει επίσημο
; Chinese.isl στη διανομή - φτιάχτηκε custom μετάφραση σε installer\Chinese.isl (απλοποιημένα
; Κινέζικα, ίδιο μοτίβο με το Hindi.isl παραπάνω).
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"; LicenseFile: "license_es.txt"; InfoBeforeFile: "app_description_es.txt"
Name: "italian"; MessagesFile: "compiler:Languages\Italian.isl"; LicenseFile: "license_it.txt"; InfoBeforeFile: "app_description_it.txt"
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"; LicenseFile: "license_ru.txt"; InfoBeforeFile: "app_description_ru.txt"
Name: "chinese"; MessagesFile: "Chinese.isl"; LicenseFile: "license_zh.txt"; InfoBeforeFile: "app_description_zh.txt"
Name: "japanese"; MessagesFile: "compiler:Languages\Japanese.isl"; LicenseFile: "license_ja.txt"; InfoBeforeFile: "app_description_ja.txt"
Name: "portuguese"; MessagesFile: "compiler:Languages\Portuguese.isl"; LicenseFile: "license_pt.txt"; InfoBeforeFile: "app_description_pt.txt"
Name: "korean"; MessagesFile: "compiler:Languages\Korean.isl"; LicenseFile: "license_ko.txt"; InfoBeforeFile: "app_description_ko.txt"
Name: "turkish"; MessagesFile: "compiler:Languages\Turkish.isl"; LicenseFile: "license_tr.txt"; InfoBeforeFile: "app_description_tr.txt"

; Σελίδα "Πρόσθετες Εργασίες" του wizard - το checkbox της συντόμευσης στην Επιφάνεια Εργασίας
; είναι επιλεγμένο από προεπιλογή (ίδια σύμβαση με τα περισσότερα επαγγελματικά installers), ο
; χρήστης μπορεί να το αποεπιλέξει πριν την εγκατάσταση.
[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: checkedonce
; ΝΕΟ - ρητό αίτημα χρήστη: επιλογή "Εκκίνηση με τα Windows" ήδη στη σελίδα "Πρόσθετες Εργασίες" του
; installer (πέρα από το ήδη υπάρχον toggle στις Ρυθμίσεις της εφαρμογής) - αποεπιλεγμένο από προεπιλογή
; (δεν επιβάλλεται αυτόματη εκκίνηση χωρίς ρητή επιλογή του χρήστη, ίδια σύμβαση με το desktopicon
; checkbox). Βλ. SetAutostart.ps1 + [Run] παρακάτω για τον μηχανισμό.
Name: "startwithwindows"; Description: "{cm:StartWithWindows}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

; ΝΕΟ - ρητό αίτημα χρήστη: "όταν υπάρχει ήδη η εφαρμογή στον υπολογιστή, να υπάρχει επιλογή ενημέρωση
; όπου θα ενημερώνει μόνο τα αρχεία που άλλαξαν". ΧΩΡΙΣ το "ignoreversion" flag, το Inno Setup συγκρίνει
; ΕΓΓΕΝΩΣ το FileVersion κάθε αρχείου (από το OptimizerWpf.csproj's <Version>, βλ. σχόλιο εκεί) με το
; ήδη εγκατεστημένο και παραλείπει την αντιγραφή αν δεν είναι νεότερο - η ΣΥΝΤΡΙΠΤΙΚΗ πλειοψηφία των
; αρχείων ενός self-contained publish (το ίδιο το .NET runtime/WPF, ~450+ αρχεία) ΔΕΝ αλλάζει ποτέ
; μεταξύ εκδόσεων μας, άρα μια επανεγκατάσταση πάνω από υπάρχουσα έκδοση αντιγράφει ΜΟΝΟ τα λίγα
; πραγματικά αλλαγμένα αρχεία (OptimizerWpf.dll/.exe κ.λπ.) - ΠΟΛΥ πιο γρήγορη "ενημέρωση" χωρίς
; ξεχωριστό μηχανισμό/build pipeline. Ένα ξεχωριστό "μόνο τα αλλαγμένα αρχεία σε δικό τους πακέτο"
; installer (η ιδέα του χρήστη για αργότερα) θα ήταν μια ΔΕΥΤΕΡΗ, μικρότερη διανομή πάνω σε αυτό εδώ
; το ίδιο μηχανισμό - όχι απαραίτητο ακόμα, μπορεί να προστεθεί όποτε χρειαστεί.
[Files]
; replacesameversion: a file with an unchanged version number but other contents is replaced too.
Source: "{#MyPublishDir}\*"; DestDir: "{app}"; Flags: recursesubdirs createallsubdirs replacesameversion; Check: IsNormalInstall
Source: "{#MyPublishDir}\*"; DestDir: "{app}"; Flags: recursesubdirs createallsubdirs ignoreversion; Check: IsRepairInstall
Source: "..\LICENSE"; DestDir: "{app}"; DestName: "LICENSE.txt"; Flags: ignoreversion
Source: "..\THIRD-PARTY-NOTICES.md"; DestDir: "{app}"; Flags: ignoreversion
; dontcopy: εξάγεται ΜΟΝΟ προσωρινά (δεν μπαίνει στο {app}) - βλ. InitializeWizard/[Run] παρακάτω.

[InstallDelete]
; Replaced by intro.mp4 (plays without codec add-ons); an upgrade would otherwise keep the old file.
Type: files; Name: "{app}\Assets\intro\intro.webm"; Check: IsNormalInstall

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{group}\{cm:UninstallProgram,{#MyAppName}}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
; Mandatory post-copy intro; no checkbox, no dependency on optional startup registration.
Filename: "{app}\{#MyAppExeName}"; Parameters: "--installer-intro {language}"; Flags: skipifsilent waituntilterminated runascurrentuser; Check: IsNormalInstall
; ΝΕΟ - αν επιλέχθηκε το "startwithwindows" task, γράφει το LaunchWithWindowsToTray flag στο
; AppSettings.json ΠΡΙΝ την πρώτη εκκίνηση - η ίδια η εφαρμογή (SystemService.EnsureLaunchTaskAsync,
; τρέχει σε ΚΑΘΕ εκκίνηση) δημιουργεί τότε την πραγματική εργασία Task Scheduler μόνη της, ίδια
; δοκιμασμένη λογική με το χειροκίνητο toggle στις Ρυθμίσεις - καμία διπλή υλοποίηση εδώ.
Filename: "{app}\{#MyAppExeName}"; Parameters: "--enable-tray-autostart"; Tasks: startwithwindows; Flags: runhidden waituntilterminated; Check: IsNormalInstall
; 6.9.7: αυτόματη ενημέρωση από την εφαρμογή (/RELAUNCH=1): ξανανοίγει το πρόγραμμα όταν τελειώσει η εγκατάσταση
Filename: "{app}\{#MyAppExeName}"; Check: WantsRelaunch; Flags: nowait
; The program requires administrator rights. A postinstall entry starts as the non-elevated original user by default,
; which fails with error 740, so it uses the rights the setup already has.
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent runascurrentuser; Check: IsNormalInstall

[UninstallRun]
; Explicit tracked recovery runs in InitializeUninstall before removing any
; product files; its nonzero exit aborts the requested reset/uninstall.
; 6.1.0 - αφαίρεση των εργασιών Task Scheduler που δημιουργεί η εφαρμογή (εκκίνηση με τα Windows,
; εβδομαδιαία συντήρηση) - αλλιώς θα έμεναν να δείχνουν σε exe που δεν υπάρχει πια. Σφάλμα (η εργασία
; δεν υπάρχει) αγνοείται σιωπηλά.
Filename: "{sys}\schtasks.exe"; Parameters: "/Delete /TN ""GearWin\Autostart"" /F"; Flags: runhidden waituntilterminated; RunOnceId: "DelAutostartTask"
Filename: "{sys}\schtasks.exe"; Parameters: "/Delete /TN ""OptimizerWpf_WeeklyMaintenance"" /F"; Flags: runhidden waituntilterminated; RunOnceId: "DelMaintTask"
; The nightly update task stayed behind after an uninstall. Delayed-start tasks of the user's own programs are kept.
Filename: "{sys}\schtasks.exe"; Parameters: "/Delete /TN ""OptimizerWpf_NightlyUpdates"" /F"; Flags: runhidden waituntilterminated; RunOnceId: "DelUpdateTask"

; ΣΗΜΕΙΩΣΗ ("διόρθωση"): το Inno Setup δεν έχει ξεχωριστή λειτουργία "Repair" σαν το MSI - η καθιερωμένη
; πρακτική του (και αυτή που υποστηρίζεται ήδη εδώ χωρίς επιπλέον κώδικα) είναι η επανεκτέλεση του ΙΔΙΟΥ
; installer πάνω από υπάρχουσα εγκατάσταση: το σταθερό AppId (γραμμή 23) την αναγνωρίζει ως ήδη
; εγκατεστημένη στο ΙΔΙΟ DefaultDirName - βλ. [Files] παραπάνω για το πώς αντιγράφονται πλέον ΜΟΝΟ τα
; πραγματικά αλλαγμένα αρχεία (όχι όλα) σε αυτό το σενάριο.

[CustomMessages]
greek.RepairTitle=Επιδιόρθωση GearWin
greek.RepairDetails=Επαναφορά της ίδιας έκδοσης χωρίς αλλαγή δεδομένων ή ρυθμίσεων.
english.RepairTitle=Repair GearWin
english.RepairDetails=Restore the same version without changing data or settings.
german.RepairTitle=GearWin reparieren
german.RepairDetails=Dieselbe Version wiederherstellen, ohne Daten oder Einstellungen zu ändern.
french.RepairTitle=Réparer GearWin
french.RepairDetails=Restaurer la même version sans modifier les données ni les paramètres.
arabic.RepairTitle=إصلاح GearWin
arabic.RepairDetails=استعادة الإصدار نفسه دون تغيير البيانات أو الإعدادات.
hindi.RepairTitle=GearWin की मरम्मत करें
hindi.RepairDetails=डेटा या सेटिंग बदले बिना उसी संस्करण को पुनर्स्थापित करें।
spanish.RepairTitle=Reparar GearWin
spanish.RepairDetails=Restaurar la misma versión sin cambiar los datos ni la configuración.
italian.RepairTitle=Riparare GearWin
italian.RepairDetails=Ripristinare la stessa versione senza modificare dati o impostazioni.
russian.RepairTitle=Восстановление GearWin
russian.RepairDetails=Восстановить ту же версию без изменения данных и настроек.
chinese.RepairTitle=修复 GearWin
chinese.RepairDetails=恢复相同版本，不更改数据或设置。
japanese.RepairTitle=GearWin の修復
japanese.RepairDetails=データや設定を変更せず同じバージョンを復元します。
portuguese.RepairTitle=Reparar GearWin
portuguese.RepairDetails=Restaurar a mesma versão sem alterar dados ou definições.
korean.RepairTitle=GearWin 복구
korean.RepairDetails=데이터나 설정을 변경하지 않고 동일한 버전을 복구합니다.
turkish.RepairTitle=GearWin onarımı
turkish.RepairDetails=Verileri veya ayarları değiştirmeden aynı sürümü geri yükleyin.


greek.ResetPromptText=Το {#MyAppName} άλλαξε ορισμένες ρυθμίσεις των Windows (π.χ. απόρρητο, εκκίνηση, δίκτυο, απόδοση). Θέλετε να επαναφερθούν όλες αυτές οι αλλαγές στις προηγούμενες τιμές τους πριν ολοκληρωθεί η απεγκατάσταση;
english.ResetPromptText={#MyAppName} changed some Windows settings (e.g. privacy, startup, network, performance). Do you want to restore all of these changes to their previous values before uninstalling?
german.ResetPromptText={#MyAppName} hat einige Windows-Einstellungen geändert (z. B. Datenschutz, Autostart, Netzwerk, Leistung). Möchten Sie alle diese Änderungen vor der Deinstallation auf ihre vorherigen Werte zurücksetzen?
french.ResetPromptText={#MyAppName} a modifié certains paramètres Windows (confidentialité, démarrage, réseau, performance, etc.). Voulez-vous restaurer toutes ces modifications à leurs valeurs précédentes avant la désinstallation ?
arabic.ResetPromptText=قام {#MyAppName} بتغيير بعض إعدادات ويندوز (مثل الخصوصية، بدء التشغيل، الشبكة، الأداء). هل تريد استعادة كل هذه التغييرات إلى قيمها السابقة قبل إتمام إلغاء التثبيت؟
hindi.ResetPromptText={#MyAppName} ने कुछ Windows सेटिंग्स बदलीं (जैसे गोपनीयता, स्टार्टअप, नेटवर्क, प्रदर्शन)। क्या आप अनइंस्टॉल पूरा करने से पहले इन सभी परिवर्तनों को उनके पिछले मानों पर पुनर्स्थापित करना चाहते हैं?
spanish.ResetPromptText={#MyAppName} cambió algunas configuraciones de Windows (por ejemplo, privacidad, inicio, red, rendimiento). ¿Quieres restaurar todos estos cambios a sus valores anteriores antes de desinstalar?
italian.ResetPromptText={#MyAppName} ha modificato alcune impostazioni di Windows (ad es. privacy, avvio, rete, prestazioni). Vuoi ripristinare tutte queste modifiche ai loro valori precedenti prima di disinstallare?
russian.ResetPromptText={#MyAppName} изменил некоторые настройки Windows (например, конфиденциальность, автозагрузку, сеть, производительность). Хотите восстановить все эти изменения к прежним значениям перед удалением?
chinese.ResetPromptText={#MyAppName} 更改了一些 Windows 设置（例如隐私、启动、网络、性能）。您是否希望在完成卸载之前将所有这些更改恢复为之前的值？
japanese.ResetPromptText={#MyAppName} はいくつかの Windows 設定を変更しました（プライバシー、スタートアップ、ネットワーク、パフォーマンスなど）。アンインストールを完了する前に、これらすべての変更を以前の値に戻しますか？
portuguese.ResetPromptText=O {#MyAppName} alterou algumas definições do Windows (por exemplo, privacidade, arranque, rede, desempenho). Deseja restaurar todas estas alterações aos seus valores anteriores antes de concluir a desinstalação?
korean.ResetPromptText={#MyAppName}이(가) 일부 Windows 설정을 변경했습니다(예: 개인 정보 보호, 시작 프로그램, 네트워크, 성능). 제거를 완료하기 전에 이 모든 변경 사항을 이전 값으로 복원하시겠습니까?
turkish.ResetPromptText={#MyAppName} bazı Windows ayarlarını değiştirdi (ör. gizlilik, başlangıç, ağ, performans). Kaldırmadan önce bu değişikliklerin tümünü önceki değerlerine döndürmek ister misiniz?

; ΝΕΟ - ρητό αίτημα χρήστη: "να υπάρχει η επιλογή ενημέρωση" - όταν ο installer εντοπίζει ήδη
; εγκατεστημένη έκδοση (μέσω του registry uninstall key, βλ. [Code] παρακάτω), η σελίδα καλωσορίσματος
; το αναφέρει ρητά αντί να δείχνει το γενικό μήνυμα "νέας εγκατάστασης" - ο χρήστης βλέπει καθαρά ότι
; πρόκειται για ενημέρωση, όχι νέα εγκατάσταση από την αρχή.
greek.UpdateDetected=Εντοπίστηκε ήδη εγκατεστημένη έκδοση %1 του {#MyAppName}.%n%nΘα ενημερωθεί στην έκδοση {#MyAppVersion} - θα αντιγραφούν μόνο τα αρχεία που άλλαξαν, όχι ολόκληρη η εφαρμογή από την αρχή.
english.UpdateDetected=An existing installation of {#MyAppName} version %1 was detected.%n%nIt will be updated to version {#MyAppVersion} - only the files that changed will be copied, not the entire application from scratch.
german.UpdateDetected=Es wurde bereits eine installierte Version %1 von {#MyAppName} gefunden.%n%nSie wird auf Version {#MyAppVersion} aktualisiert - es werden nur die geänderten Dateien kopiert, nicht die gesamte Anwendung von Grund auf.
french.UpdateDetected=Une version %1 de {#MyAppName} déjà installée a été détectée.%n%nElle sera mise à jour vers la version {#MyAppVersion} - seuls les fichiers modifiés seront copiés, pas l'application entière depuis le début.
arabic.UpdateDetected=تم اكتشاف إصدار %1 مثبت بالفعل من {#MyAppName}.%n%nسيتم تحديثه إلى الإصدار {#MyAppVersion} - سيتم نسخ الملفات التي تغيرت فقط، وليس التطبيق بأكمله من البداية.
hindi.UpdateDetected={#MyAppName} के संस्करण %1 का एक मौजूदा इंस्टॉलेशन मिला।%n%nइसे संस्करण {#MyAppVersion} में अपडेट किया जाएगा - केवल वे फ़ाइलें कॉपी की जाएँगी जो बदली हैं, पूरा एप्लिकेशन शुरू से नहीं।
spanish.UpdateDetected=Se detectó una instalación existente de {#MyAppName} versión %1.%n%nSe actualizará a la versión {#MyAppVersion} - solo se copiarán los archivos que cambiaron, no toda la aplicación desde cero.
italian.UpdateDetected=È stata rilevata un'installazione esistente di {#MyAppName} versione %1.%n%nVerrà aggiornata alla versione {#MyAppVersion} - verranno copiati solo i file modificati, non l'intera applicazione da zero.
russian.UpdateDetected=Обнаружена существующая установка {#MyAppName} версии %1.%n%nОна будет обновлена до версии {#MyAppVersion} - будут скопированы только изменённые файлы, а не всё приложение заново.
chinese.UpdateDetected=检测到已安装的 {#MyAppName} 版本 %1。%n%n将更新到版本 {#MyAppVersion} - 只会复制发生更改的文件，而不是整个应用程序重新安装。
japanese.UpdateDetected={#MyAppName} バージョン %1 の既存のインストールが検出されました。%n%nバージョン {#MyAppVersion} に更新されます - 変更されたファイルのみがコピーされ、アプリケーション全体が最初からコピーされることはありません。
portuguese.UpdateDetected=Foi detetada uma instalação existente do {#MyAppName} versão %1.%n%nSerá atualizada para a versão {#MyAppVersion} - apenas os ficheiros alterados serão copiados, não a aplicação inteira desde o início.
korean.UpdateDetected={#MyAppName} 버전 %1의 기존 설치가 감지되었습니다.%n%n버전 {#MyAppVersion}(으)로 업데이트됩니다 - 변경된 파일만 복사되며, 전체 애플리케이션을 처음부터 복사하지 않습니다.
turkish.UpdateDetected={#MyAppName} %1 sürümünün mevcut kurulumu algılandı.%n%n{#MyAppVersion} sürümüne güncellenecek; yalnızca değişen dosyalar kopyalanacak, uygulamanın tamamı yeniden kopyalanmayacaktır.

; ΝΕΟ - ρητό αίτημα χρήστη: περιγραφή του "startwithwindows" task παραπάνω, σε όλες τις 13 γλώσσες
; του installer wizard (ίδιο σύνολο γλωσσών με το ResetPromptText/UpdateDetected παραπάνω).
greek.StartWithWindows=Εκκίνηση αυτόματα με τα Windows (ελαχιστοποιημένο στην περιοχή ειδοποιήσεων)
english.StartWithWindows=Start automatically with Windows (minimized to the tray)
german.StartWithWindows=Automatisch mit Windows starten (minimiert im Infobereich)
french.StartWithWindows=Démarrer automatiquement avec Windows (réduit dans la zone de notification)
arabic.StartWithWindows=البدء تلقائيًا مع ويندوز (مصغّرًا في شريط الإشعارات)
hindi.StartWithWindows=Windows के साथ स्वचालित रूप से प्रारंभ करें (ट्रे में छोटा किया हुआ)
spanish.StartWithWindows=Iniciar automáticamente con Windows (minimizado en la bandeja)
italian.StartWithWindows=Avvia automaticamente con Windows (ridotto a icona nella barra delle applicazioni)
russian.StartWithWindows=Запускать автоматически с Windows (свёрнуто в трей)
chinese.StartWithWindows=随 Windows 自动启动（最小化到系统托盘）
japanese.StartWithWindows=Windows 起動時に自動的に開始する（タスク トレイに最小化）
portuguese.StartWithWindows=Iniciar automaticamente com o Windows (minimizado no tabuleiro)
korean.StartWithWindows=Windows 시작 시 자동으로 실행 (트레이로 최소화)
turkish.StartWithWindows=Windows ile otomatik başlat (sistem tepsisine küçült)

[Code]
var
  ResetTweaksOnUninstall: Boolean;
  RepairMode: Boolean;
  RepairDir: String;

function IsNormalInstall: Boolean;
begin
  Result := not RepairMode;
end;

function IsRepairInstall: Boolean;
begin
  Result := RepairMode;
end;

function ReadRepairTarget(var Dir: String): Boolean;
var
  Version: String;
begin
  Dir := '';
  Result := RegQueryStringValue(HKLM64, 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{B7B4D3B0-7B2A-4B0C-9D5A-2F6C9A1E4D2A}_is1', 'DisplayVersion', Version) and
    (Version = '{#MyAppVersion}') and
    RegQueryStringValue(HKLM64, 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{B7B4D3B0-7B2A-4B0C-9D5A-2F6C9A1E4D2A}_is1', 'InstallLocation', Dir) and (Dir <> '');
  if Result then Dir := RemoveBackslashUnlessRoot(Dir);
end;

// ΝΕΟ - διαβάζει το DisplayVersion από το ΙΔΙΟ registry uninstall key που γράφει ο ίδιος ο Inno Setup
// σε κάθε εγκατάσταση (HKLM\...\Uninstall\{AppId}_is1) - αν υπάρχει, σημαίνει ήδη εγκατεστημένη
// προηγούμενη έκδοση σε αυτό το μηχάνημα.
// ΔΙΟΡΘΩΣΗ (χρήστης ανέφερε: "από την 3.4.1 στην 3.4.3 δεν εμφανίστηκε... η ενημέρωση") - δύο πιθανά
// σημεία αποτυχίας διορθώθηκαν μαζί, αφού δεν μπορεί να δοκιμαστεί ζωντανά η GUI του installer σε
// αυτό το περιβάλλον (απαιτεί elevation - Start-Process -Verb RunAs κρεμάει χωρίς χρήστη να πατήσει
// UAC, ήδη τεκμηριωμένο περιορισμός): (1) το "{#SetupSetting("AppId")}" ίσως να μην ξε-διέφευγε σωστά
// το "{{" -> "{" escaping του AppId={{GUID} (η ISPP προεπεξεργασία τρέχει ΠΡΙΝ ο compiler δει αυτό το
// escaping, οπότε το αποτέλεσμα θα μπορούσε να είχε ΔΙΠΛΟ "{{" αντί για το πραγματικό όνομα κλειδιού) -
// αντικαταστάθηκε με το ΙΔΙΟ GUID γραμμένο απευθείας, χωρίς καμία αμφισημία. (2) HKLM μόνο του μπορεί
// να μην είναι αρκετό - το ArchitecturesInstallIn64BitMode κάνει τον Inno να γράφει το uninstall key
// στην ΕΓΓΕΝΗ 64-bit προβολή του μητρώου, ελέγχονται τώρα ΚΑΙ τα δύο (HKLM64 πρώτα, HKLM32 fallback).
function GetInstalledVersion(): String;
var
  sVersion: String;
begin
  sVersion := '';
  if not RegQueryStringValue(HKLM64, 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{B7B4D3B0-7B2A-4B0C-9D5A-2F6C9A1E4D2A}_is1', 'DisplayVersion', sVersion) then
    RegQueryStringValue(HKLM32, 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{B7B4D3B0-7B2A-4B0C-9D5A-2F6C9A1E4D2A}_is1', 'DisplayVersion', sVersion);
  Result := sVersion;
end;

// 6.9.5: σιωπηλή αναβάθμιση ενώ η εφαρμογή τρέχει: το AppMutex εμφάνιζε «κλείστε την εφαρμογή» και το /VERYSILENT setup τερμάτιζε με exit code 1
// (βρέθηκε από το installer-e2e). Σε σιωπηλή εγκατάσταση κλείνουμε εμείς την εφαρμογή πριν τον έλεγχο του mutex· στη διαδραστική μένει ο διάλογος.
function InitializeSetup(): Boolean;
var
  ResultCode, I: Integer;
  ExplicitRepair, Match: Boolean;
begin
  ExplicitRepair := False;
  for I := 1 to ParamCount do
    if CompareText(ParamStr(I), '/REPAIR') = 0 then ExplicitRepair := True;
  Match := ReadRepairTarget(RepairDir);
  // Preserve the established silent in-app update/relaunch path.
  RepairMode := Match and (ExplicitRepair or (not WizardSilent and (ExpandConstant('{param:RELAUNCH|0}') <> '1')));
  Result := not ExplicitRepair or RepairMode;
  if not Result then
  begin
    Log('Repair refused: matching installed GearWin version and scope required.');
    SuppressibleMsgBox(CustomMessage('RepairTitle') + ': matching installed version required.', mbError, MB_OK, IDOK);
    Exit;
  end;
  // Repair never force-kills a running optimizer. AppMutex/normal close gate remains authoritative.
  if WizardSilent and not RepairMode then
  begin
    // /T would also kill the setup itself when the in-app update started it as a child of GearWin.exe (found in the 6.9.8 self-update review)
    Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM {#MyAppExeName}', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
    Sleep(1500);
  end;
end;

procedure InitializeWizard();
var
  sPrevVersion: String;
begin
  sPrevVersion := GetInstalledVersion();
  if RepairMode then
  begin
    WizardForm.Caption := CustomMessage('RepairTitle');
    WizardForm.WelcomeLabel1.Caption := CustomMessage('RepairTitle');
    WizardForm.WelcomeLabel2.Caption := CustomMessage('RepairDetails');
    WizardForm.DirEdit.Text := RepairDir;
  end
  else if sPrevVersion <> '' then
    WizardForm.WelcomeLabel2.Caption := FmtMessage(CustomMessage('UpdateDetected'), [sPrevVersion]);
  // ΝΕΟ - εξάγει το dontcopy ps1 σε {tmp} ΤΩΡΑ (όχι αργότερα) ώστε να υπάρχει ήδη εκεί όταν τρέξει
  // το αντίστοιχο [Run] βήμα στο τέλος της εγκατάστασης, ανεξάρτητα από το αν το task επιλεγεί.
end;

function ShouldSkipPage(PageID: Integer): Boolean;
begin
  Result := RepairMode and ((PageID = wpSelectDir) or (PageID = wpSelectTasks) or (PageID = wpSelectProgramGroup));
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  CurrentDir: String;
begin
  Result := '';
  if RepairMode then
  begin
    if not ReadRepairTarget(CurrentDir) then Result := CustomMessage('RepairTitle') + ': matching installed version required.'
    else if (CompareText(CurrentDir, RepairDir) <> 0) or
      (CompareText(RemoveBackslashUnlessRoot(WizardDirValue), RepairDir) <> 0) then
      Result := CustomMessage('RepairTitle') + ': matching installation location required.';
  end;
end;

function InitializeUninstall(): Boolean;
var
  ResetExitCode: Integer;
begin
  Result := True;
  // 6.9.5: ο σιωπηλός uninstall (/VERYSILENT, CI, διαχειριστές) ΔΕΝ ρωτά ποτέ (ο διάλογος έμενε ανοιχτός για πάντα στο installer-e2e).
  // Σιωπηλά: οι ρυθμίσεις επαναφέρονται μόνο με ρητή παράμετρο /RESETTWEAKS=1, αλλιώς μένουν ως έχουν.
  if UninstallSilent then
    ResetTweaksOnUninstall := (ExpandConstant('{param:RESETTWEAKS|0}') = '1')
  else
    ResetTweaksOnUninstall := (MsgBox(CustomMessage('ResetPromptText'), mbConfirmation, MB_YESNO) = IDYES);
  if ResetTweaksOnUninstall then
  begin
    ResetExitCode := -1;
    if not Exec(ExpandConstant('{app}\{#MyAppExeName}'), '--reset-tweaks', '', SW_HIDE, ewWaitUntilTerminated, ResetExitCode) then
    begin
      Log('Tracked recovery could not start; uninstall cancelled.');
      Result := False;
    end
    else if ResetExitCode <> 0 then
    begin
      Log('Tracked recovery incomplete; uninstall cancelled, recovery data preserved.');
      Result := False;
    end;
  end;
end;

function WantsRelaunch(): Boolean;
begin
  Result := not RepairMode and (ExpandConstant('{param:RELAUNCH|0}') = '1');
end;

function ShouldResetTweaks(): Boolean;
begin
  Result := ResetTweaksOnUninstall;
end;
