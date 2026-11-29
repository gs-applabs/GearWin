# GearWin 7.1.0 — ULTRA MEGA PASSES ROADMAP

Ημερομηνία σχεδιασμού: 27 Νοεμβρίου 2026
Βάση: GearWin 7.0.0, `gs-applabs/GearWin`, `0d36ba06ffd5b1f90676d546d8abdfafe1062fbf`, branch `release/7.0.0-validation`.
CI baseline: https://github.com/gs-applabs/GearWin/actions/runs/45174330983 — έξι jobs επιτυχή κατά τον έλεγχο της επανεκτέλεσης. Η αρχική εκτέλεση είχε 391 desktop, 42 migration και 5 offline clone tests. Δεν πρόκειται για πλήρη λειτουργική πιστοποίηση Windows 11.
Στόχος έκδοσης: 7.1.0 (προτεινόμενος, χωρίς νέα λειτουργικότητα χρήστη).
Κατάσταση: roadmap, όχι εκτελεσμένες αλλαγές. Ο πλήρης έλεγχος του πηγαίου κώδικα και οι πραγματικές μετρήσεις εκκρεμούν.

## Απαράβατοι κανόνες

- Stability First, Safety First, Performance First, Zero Feature Bloat.
- Διατήρηση όλων των υφιστάμενων λειτουργιών που είναι ασφαλείς και τεκμηριωμένες. Αφαίρεση διπλότυπων υλοποιήσεων/καρτών, όχι απώλεια δυνατότητας. Επισφαλής λειτουργία που δεν πιστοποιείται περιορίζεται ρητά, δεν παρουσιάζεται ως λειτουργική.
- Κανένα καθολικό reset προσωπικών ρυθμίσεων, hotkeys, υπηρεσιών, εφαρμογών, OPSIS ή άλλου software μέσω συντήρησης.
- Κοινός πυρήνας, ιδιαίτερη εμφάνιση για κάθε skin. Διατήρηση Classic, Microsoft PC Manager, Windows Classic, Windows 11 Settings, Gaming Hub, Office Ribbon, 20 themes, Light/Dark, 14 γλωσσών και υφιστάμενων animation styles.
- Μία ολοκληρωμένη βάση ανάπτυξης. Κάθε pass ξεκινά από το επαληθευμένο commit του προηγούμενου. Όχι ασύνδετα patches, όχι αυθαίρετες αναβαθμίσεις framework, όχι αλλαγή σε master/release χωρίς έγκριση έκδοσης.
- Καμία καταστροφική δοκιμή σε προσωπικά δεδομένα ή πραγματικούς δίσκους. Μόνο αναλώσιμα VMs, test files/registry hives, test VHDs, snapshots. Ενέργειες υψηλού κινδύνου αποτυγχάνουν με ασφάλεια όταν δεν μπορεί να αποδειχθεί το αποτέλεσμα.
- Προτίμηση δωρεάν standard GitHub runners. Windows Server 2022/2025 δεν ισοδυναμούν με Windows 11 client. UEFI boot, BitLocker, SSD wear, GPU, UAC, πολλαπλές οθόνες και πραγματικά DPI χρειάζονται κατάλληλο περιβάλλον. Ανεκτέλεστο test = NOT RUN, όχι PASS.
- Τα tests για κάθε pass προηγούνται της μετάβασης στο επόμενο. Τα κριτήρια απόδοσης οριστικοποιούνται από το πραγματικό baseline. Δεν υποσχόμαστε επιτάχυνση χωρίς μέτρηση.

## UMP 01 — Full Source Audit & Baseline
- Πλήρης απογραφή tracked source: C#, XAML, scripts, dependencies, installers, services, tests, migration και recovery. Εντοπισμός πραγματικά ενεργού/legacy κώδικα.
- Κατάλογος κάθε UI entry point, command ID, hotkey, tray item, menu destination, service, timer, subprocess, registry path, write/delete operation, privilege requirement και test.
- Πίνακας λειτουργία → UI → υπηρεσία → αλλαγή συστήματος → τεκμηρίωση → test → πραγματικό αποτέλεσμα. Χαρτογράφηση κινδύνων, διπλοτύπων και εξαρτήσεων.
- Baseline 7.0.0 σε GitHub VM: clean install, upgrade, startup, smoke, διαγνωστικά read-only, CPU/RAM/I/O/handles, ορατό/ελαχιστοποιημένο/tray, σενάρια συντήρησης με fixtures. Συλλογή διαθέσιμων screenshots και logs.
- Επιβεβαίωση αναπαραγωγής hotkeys πριν/μετά scan και optimize, καταγραφή αλλαγών registry/Explorer, διάκριση Windows hotkeys από GearWin hotkeys.
- Gate: inventory, evidence matrix, baseline και καταγραφή μη διαθέσιμων tests. Καμία αλλαγή παραγωγικού κώδικα εκτός test infrastructure σε ξεχωριστό commit.

## UMP 02 — Windows Safety & Data Protection
- HealthCheckWindow: αφαίρεση RestoreAllTrackedTweaks από αυτόματη συντήρηση, προστασία shortcuts και προσωπικών ρυθμίσεων. Broken shortcuts: μόνο επαληθευμένα ευρήματα, όχι αυτόματη διαγραφή αμφίβολων links.
- Registry cleaner: πέντε υπάρχουσες κατηγορίες, fail closed, canonical paths, environment expansion, registry views, offline disks, permissions, MSI, exact revalidation, per-session backups, ακριβής αναίρεση χωρίς overwrite μεταγενέστερων άσχετων αλλαγών.
- PowerModeService/GamingTweaks/TweakService: snapshot πραγματικών τιμών, διατήρηση απουσίας τιμών/τύπων, έλεγχος συμβατότητας, rollback, αποφυγή ανεπιθύμητων Explorer restarts, όχι μεταβολή SmartScreen ή security policy λόγω προφίλ.
- Ενοποίηση υπαρχόντων TweakBackupService/ChangeJournalService/RestoreGuardService. Επαληθευμένη εγγραφή backup πριν την αλλαγή, abort/skip όταν αποτύχει η απαιτούμενη προστασία.
- QuickClean/HealthCleanup/scheduled cleanup: ίδιο ασφαλές traversal, reparse points, race checks, locked/current files, προστασία ενεργών installers και sessions. Recycle Bin μόνο ρητά.
- FolderLock, FileShredder, GameSaveBackup: επαλήθευση πληρότητας, μη καταστροφή αρχικού ή προηγούμενου backup σε αποτυχία, ασφαλείς διαδρομές και όρια μνήμης. Καμία υπόσχεση εγγυημένης διαγραφής σε SSD.
- Elevated processes, trusted binaries, inputs, update provenance, driver package signing, secrets/clipboard/storage, Defender/Firewall, bloatware: audit και διόρθωση επικίνδυνων paths. Περιορισμός δικαιωμάτων όπου πρακτικά ασφαλές.
- Gate: tests προστασίας και fault injection, καμία απρογραμμάτιστη αλλαγή εκτός allowlist, rollback και αντιγραφή πριν από καταστροφική ενέργεια, αποτυχία δεν αναφέρεται ως επιτυχία.

## UMP 03 — Core Stability & Resource Optimization
- Async lifecycle, cancellation και timeout ανά είδος εργασίας. Μη διακόπτονται βίαια κρίσιμες φάσεις servicing/backup/installation. Συντονισμός αμοιβαία ασύμβατων εργασιών.
- Ενοποίηση lifecycle υπηρεσιών, timers, telemetry sampling τοπικά, ETW sessions, WMI/cache, sensors και overlays. Διατήρηση governor Low/Balanced/High, adaptive cadence ανά ορατότητα/φορτίο, pause/resume όπου ασφαλές.
- Κατάργηση διπλών scans και redundant view construction, virtualization και αποδέσμευση event handlers, timers, handles, caches.
- Ατομική αποθήκευση, dirty-check, coalescing, bounded logs, ασφαλής αποθήκευση clipboard history χωρίς καθυστέρηση UI ή ανεπιθύμητη απώλεια.
- Stream μεγάλα downloads, archives, backups όπου επιτρέπεται από υπάρχον format. Καμία ασύμβατη αλλαγή format χωρίς migration tests.
- Ενιαία εκτέλεση εξωτερικών εντολών με validation, exit codes, stdout/stderr, timeout και ασφαλές cancellation.
- Gate: regression tests, μετρήσεις process tree και I/O έναντι baseline, όχι αύξηση επιβάρυνσης σε αντιπροσωπευτικά σενάρια χωρίς τεκμηριωμένο λόγο.

## UMP 04 — Unified System Maintenance
- Κοινός orchestrator για Health Check, Boost, Fix All, Quick Clean, RAM, browser cache, registry cleaner και scheduled maintenance, πάνω στις υπάρχουσες υπηρεσίες.
- Διαχωρισμός scan/plan/apply/verify, κοινή snapshot πραγματικών ευρημάτων. Μία εργασία ανά ασύμβατο resource, χωρίς επαναληπτικές σαρώσεις.
- Προεπιλεγμένες μόνο ασφαλείς, τεκμηριωμένες ενέργειες. Κάδος, registry, startup, shader/update cache και άλλες επισφαλείς κατηγορίες με κατάλληλη ξεχωριστή επιλογή. Προσωπικά αρχεία, cookies, passwords, game saves, hotkeys και tweaks προστατεύονται.
- RAM: pressure-aware, όχι μαζική εκκαθάριση standby ή modified lists εξ ορισμού. Μέτρηση available RAM, paging και απόκρισης, διατήρηση ενεργών εφαρμογών.
- Ακριβής καταμέτρηση actual deletions και bytes, χωρίς double counting, πραγματική πρόοδος, unknown/partial/failure states. Χωρίς τεχνητές καθυστερήσεις.
- Ενοποίηση με storage analysis, startup και επισκευή: read-only findings, εξειδικευμένες παρεμβάσεις μόνο συνειδητά. SFC/DISM/CHKDSK με ορθή σημασιολογία και επαλήθευση.
- Gate: scan δεν τροποποιεί Windows ή προσωπικά δεδομένα (εκτός ρητά αναμενόμενης διαγνωστικής καταγραφής), no false success, protected fixtures unchanged, functional tests όλων των entry points.

## UMP 05 — Global Feature Consolidation
- Κοινά δεδομένα και υπηρεσίες για ενημερώσεις Windows, Winget, Store, GitHub, drivers, SDIO: deduplication, source priority, version/architecture/device matching, no concurrent install conflicts.
- Application manager: install/uninstall/UWP/bloatware/inventory, κοινή ανίχνευση και επαλήθευση αποτελεσμάτων.
- Performance/profile manager: Office/Gaming/Ultimate, per-game/Auto Gaming, Windows tweaks, αποφυγή συγκρούσεων, rollback.
- Κοινή διαχείριση δικτύου/απορρήτου/ασφάλειας με σαφή όρια μεταξύ DNS, hosts, firewall, telemetry, browser credentials. Δεν αλλάζει η ασφάλεια από γενικό Boost.
- Κοινή παρουσίαση backup/restore/clone/transfer/game saves/driver backup. Ενιαία αναφορά περιορισμών, διατήρηση ξεχωριστών safeguards για κάθε κατηγορία.
- Storage analysis, large files, duplicates, cache cleanup στην κατάλληλη ενότητα. Ιστορικά/αναφορές με κοινή υποδομή, όχι κατάργηση σημαντικών δεδομένων.
- Επτά κύριες καρτέλες ως προτεινόμενη βάση. Μία canonical θέση κάθε εργαλείου, άλλες προσβάσεις ως shortcuts. Διατήρηση παλαιών IDs/routes/hotkeys με redirects.
- Gate: κάθε προϋπάρχουσα δυνατότητα αντιστοιχεί σε νέα θέση και test, κανένα orphan menu/search/tray item, κανένα duplicate engine.

## UMP 06 — Activity, Status Bar & Navigation
- Μετάβαση από FIFO SetBusy/SetIdle στο υπάρχον BeginScope με μοναδική ταυτότητα, thread safety και idempotent completion. Καμία απόκρυψη μακράς πραγματικής εργασίας μετά τις 3 ώρες.
- Ενιαίες καταστάσεις pending/running/succeeded/partial/failed/cancelled, πραγματική πρόοδος ή indeterminate όταν άγνωστη. Πληροφορίες χωρίς τεχνητό ποσοστό ή ETA.
- Ενοποίηση status bar, toast, ιστορικού και progress windows. Συμπαγής status bar, αναλυτική παρουσίαση των ενεργών εργασιών, ανανέωση με μικρό κόστος.
- Ενιαία πλοήγηση και keyboard dispatch για tabs/subpages, search, tray, shortcuts και skins. Έλεγχος Win+Shift+V conflict, focus, Ctrl+H και legacy Ctrl+1..9.
- Διατήρηση κατάστασης και ενεργών εργασιών κατά αλλαγή skin/γλώσσας/καρτέλας. Accessibility keyboard/screen reader, RTL, focus order.
- Gate: παράλληλες εργασίες ολοκληρώνονται εκτός σειράς χωρίς ψευδή ένδειξη idle, shortcuts οδηγούν στη σωστή θέση σε όλα τα skins, καμία απώλεια κατάστασης.

## UMP 07 — Full Skin & Theme Modernization
- Classic GearWin: καθαρή υπάρχουσα διάταξη, theme-dependent εμφάνιση, ομαλή κύλιση.
- Microsoft PC Manager: hero home, κύκλος πραγματικής προόδου, scan/results/finish, κάρτες καθαρισμού και RAM.
- Windows Classic: τετράγωνες γωνίες, κλασικά περιγράμματα, μόνιμα menus, ελάχιστα εφέ.
- Windows 11 Settings: Fluent rail, ενότητες και διακόπτες, καθαρά επίπεδα backgrounds.
- Gaming Hub: compact rail, dashboard και hardware metrics, περιορισμένα neon/effects.
- Office Ribbon: οργανωμένες ομάδες υπαρχουσών εντολών, ribbon αισθητική, λεπτά περιγράμματα.
- 20 χρωματικά themes: στοχευμένη επιμέλεια των υπαρχουσών παλετών, animation styles, light/dark. Σύνολο 50 βασικοί συνδυασμοί appearance/mode (20 themes + 5 ειδικά skins, επί 2). Classic είναι η κανονική διάταξη των themes, όχι επιπλέον theme.
- Ενοποίηση semantic styling και shared OpsisUI όπου δεν καταστρέφεται η ταυτότητα skin. Επιμέλεια header, cards, status bar, dialogs, tables, scrolling, popup, splash, installer. 14 γλώσσες, DPI 100–200%, διαφορετικές αναλύσεις.
- Gate: screenshot matrix, visual regressions, keyboard and DPI checks, χωρίς αλλαγή λειτουργικής συμπεριφοράς ανά skin. Πραγματικές μη υποστηριζόμενες δοκιμές σημειώνονται.

## UMP 08 — Functional & Regression Testing
- Εκτέλεση όλων των διαθέσιμων unit/integration/UI automation tests και προσθήκη regression tests για επιβεβαιωμένα bugs.
- Per-feature evidence: test data, expected, actual, pre/post state, exit codes, screenshots/logs, test run ID, outcome.
- Χρήση ασφαλών fixtures για registry, files, apps, startup, update, power modes, clipboard, network, storage και protection. Απομονωμένα VHDs για backup/clone. Αλλαγές πραγματικών Windows μόνο σε disposable VM.
- Installer E2E σε Windows Server 2022/2025: fresh, upgrade, in-app upgrade, uninstall, profile/setting preservation.
- Windows 11 client VM όπου διατίθεται δωρεάν: hotkeys, PowerToys/OPSIS, actual UI and settings, security policies, recovery. Δεν αντικαθίσταται από mocks ή server-only runs.
- Gate: μηδέν ανοιχτά κρίσιμα/υψηλά bugs ασφαλείας ή απώλειας δεδομένων, regression matrix χωρίς ανεξήγητες αποτυχίες, NOT RUN/BLOCKED χωριστά.

## UMP 09 — Performance & Endurance Certification
- Ίδια μηχανή/ρυθμίσεις, ίδια fixtures και επαναλήψεις για 7.0.0 vs 7.1.0. Process tree CPU, working set/private bytes, threads, handles, I/O bytes, writes, response latency, startup, scanning duration και GPU όπου μετρήσιμη.
- Idle visible, minimized, tray, animation, active update, maintenance, simultaneous work, sleep/resume, low memory/disk, network loss, cancellation και repeated open/close.
- Soak test 24h σε κατάλληλο διαθέσιμο περιβάλλον· σύντομα CI tests δεν αποτελούν 24h πιστοποίηση.
- SSD: ETW/ProcMon/λογικοί μετρητές εγγραφών διαδικασίας, χωριστά από σκόπιμα backup outputs. Φυσική φθορά/SMART/NVMe host writes μόνο σε κατάλληλο πραγματικό hardware.
- Προσωρινοί στόχοι: idle CPU <0,5% σε δηλωμένο reference VM (μέσος όρος, κανονικοποιημένος στο σύνολο CPU), μηδενικές περιττές εγγραφές settings, βελτίωση RAM/εκκίνησης έναντι baseline όπου εφικτό, χωρίς αύξηση p95 responsiveness. Αριθμητικά thresholds τεκμηριώνονται στην UMP01.
- PC Manager/CCleaner συγκριτικές δοκιμές ίδιας κατάστασης με ασφαλή fixtures: ορθότητα, προστασία δεδομένων, πραγματικά bytes, κόστος και UX. Όχι claim υπεροχής χωρίς αποτέλεσμα.
- Gate: δημοσιεύσιμες συγκριτικές μετρήσεις, no unexplained resource regressions, no leaks σε διαθέσιμη δοκιμή, σαφείς περιορισμοί.

## UMP 10 — Final Release Engineering
- Release candidate από ένα ακριβές commit, πλήρης τελική CI εκτέλεση, αλλαγές version μόνο μετά τα quality gates.
- Source ZIP, installer ZIP, SHA-256, provenance, ενιαίο roadmap/checklist και test report, changelog, Help, MIT, πραγματικά screenshots. Ενημέρωση περιγραφής ώστε να μην υπερβάλλει για cloning, recovery, RAM ή registry.
- Αποφυγή περιττών build artifacts, διατήρηση τελευταίου ελεγμένου πακέτου και απαιτούμενου rollback artifact. Όχι διαγραφή χρήσιμων sources ή ιστορικού.
- Release decision: PASS μόνο αν οι υποχρεωτικές δοκιμές έχουν ολοκληρωθεί. Αν δεν είναι διαθέσιμο κατάλληλο Windows 11/UEFI/hardware περιβάλλον, παράδοση ως RC με σαφείς περιορισμούς, όχι ως πλήρως πιστοποιημένο final.

## Δομή εργασίας κάθε Ultra Mega Pass

1. Επιβεβαίωση commit και απογραφή υποεργασιών. 2. Ολοκληρωμένη υλοποίηση πολλών συμβατών εργασιών στο ίδιο πέρασμα. 3. Στοχευμένα regression tests. 4. GitHub VM CI. 5. Αναφορά actual diff, tests PASS/FAIL/BLOCKED/NOT RUN, benchmarks, open risks και επόμενο σημείο συνέχισης. 6. Commit μόνο σε ενιαία development branch· δεν προχωράμε σε νέο pass εάν υπάρχουν unresolved release blockers του προηγούμενου. Επιτρέπεται ασφαλής παράλληλη εργασία ανεξάρτητων modules χωρίς συγχώνευση μη ελεγμένων αλλαγών. Δεν δηλώνεται ολοκληρωμένο pass από απλή τεκμηρίωση ή προτάσεις.

## Ενιαίο ημερολόγιο προόδου — UMP 01 / κύκλος 1

Κατάσταση: **IN PROGRESS**. 0/10 passes πιστοποιημένα. Ο παραγωγικός κώδικας παραμένει 7.0.0.

- Κλάδος: `release/7.1.0-ultra` (https://github.com/gs-applabs/GearWin/tree/release/7.1.0-ultra), από το αρχικό commit `0d36ba06ffd5b1f90676d546d8abdfafe1062fbf`.
- Commit `b42ffe2ba6e63c060f17952de9b4559a27ec259f`: `tools/audit/source_inventory.py`. Απογραφή tracked files, hashes, γραμμών και δεικτών υποψήφιων σημείων κινδύνου. Η απογραφή είναι λεξικογραφική, όχι σημασιολογική απόδειξη ορθότητας. Δεν εξάγει περιεχόμενο πιθανών μυστικών.
- Commit `5ecb3db04b7e11285200842ba0d24a45da03f5c0`: `.github/workflows/ump01-audit.yml`. Push-triggered audit σε Ubuntu και Windows Server 2022, TRX reports, build/install, 30s warmup και 13 στιγμιότυπα ανά mode (normal/tray), με μετρητές Win32_Process και timestamps. Πρόκειται για δοκιμή μικρής διάρκειας και όχι απόδειξη steady-state, ορατότητας UI, πραγματικών SSD writes ή όλου του process tree (βραχύβιες διεργασίες μπορεί να μη δειγματοληφθούν). Η εκτέλεση του νέου workflow δεν έχει επιβεβαιωθεί: δεν ήταν διαθέσιμο run ID από τα εργαλεία GitHub. Κανένα αποτέλεσμα των νέων μετρήσεων δεν δηλώνεται ακόμη.
- Baseline 7.0.0: run https://github.com/gs-applabs/GearWin/actions/runs/45174330983, 6/6 jobs success στην επανεκτέλεση. Windows job `140454382900`, logs 27/11/2026: 391 desktop και 42 migration PASS, ακριβές αρχικό commit. Offline clone job success, 5 tests στην αρχική καταγραφή. Windows upgrade job `140456675816` καταγράφει πραγματική εγκατάσταση προηγούμενης έκδοσης και απεγκατάσταση.
- Κρίσιμο κενό test coverage: `wpf/OptimizerWpf.Tests/UIAutomationClickThroughTests.cs` είναι opt-in (`GEARWIN_UI_CLICKTHROUGH=1`), με early return όταν δεν ενεργοποιείται. Ακόμη και όταν ενεργοποιείται, το Factories() περιλαμβάνει οκτώ επιλεγμένα παράθυρα, όχι όλες τις καρτέλες. Παραλείπει UWP scan, file dialogs και άλλες ενέργειες. Τα 391 PASS δεν ισοδυναμούν με 391 πλήρεις πραγματικές λειτουργικές δοκιμές. Μελλοντική αξιολόγηση με ρητή καταγραφή SKIP/NOT RUN και ασφαλή allowlist ανά test, όχι τυφλό κλικ.

### Evidence matrix — εκκρεμή gates και σειρά διόρθωσης

| ID | Σημείο κώδικα / αντικείμενο | Διαπίστωση | Test / κατάσταση |
|---|---|---|---|
| SAFE-01 | HealthCheckWindow.xaml.cs:187–188,324–329 | Προεπιλεγμένη επαναφορά tweaks | Στατικά επιβεβαιωμένο· αναπαραγωγή hotkeys εκκρεμεί |
| SAFE-02 | HealthCleanupService.cs:28–137,165–207,448–466 | Ανεπαρκής ταξινόμηση path, backup naming ανά batch, ακριβής επανέλεγχος πριν διαγραφή | Fixtures με path spaces, unplugged volume, permission denied, μεταγενέστερη αλλαγή, registry view, rollback |
| SAFE-03 | QuickCleanService.cs:53–115,142–182 | Προεπιλογή κάδου, estimate αντί actual bytes, traversal | Αρχεία fixtures, nested reparse points, locked files, actual deletion accounting |
| SAFE-04 | AdvancedToolsService.cs:337–367 | Άλλος μηχανισμός TEMP cleanup | Απομονωμένη προγραμματισμένη συντήρηση, σύγκριση με κοινό engine |
| SAFE-05 | PowerModeService.cs:10–95 | Hardcoded/μερική επαναφορά, Explorer kill | Exact pre/post snapshot ανά mode, αλλαγές τρίτων, OPSIS coexistence |
| SAFE-06 | GameSaveBackupService.cs:71–93 | Προϋπάρχον ZIP διαγράφεται πριν τη νέα επιβεβαίωση | Fault injection, κλειδωμένα saves, προηγούμενο ZIP διατηρείται |
| SAFE-07 | FolderLockService.cs:39–111 | Ολόκληρο archive και verification buffers στη RAM, καταστροφή πρωτοτύπου | Μεγάλο fixture, cancellation, corrupted archive, manifest και ασφαλές restore |
| SAFE-08 | BackupService.cs:15–98 | Separate disk guard, όχι απόδειξη bare-metal restore | Disposable UEFI VHD, WinRE, BitLocker, storage topology· NOT RUN |
| NAV-01 | MainWindow.xaml.cs:535–610 | Ctrl+3/8 με subpage tags αναζητούν απευθείας tab radio buttons | Keyboard test σε 6 skins, legacy routing, focus pre/post |
| NAV-02 | ClipboardManagerService.cs:62 | Global hotkey Win+Shift+V conflict | Windows client test, registration failure δεν κλείνει άσχετο status |
| CORE-01 | StatusService.cs:37–112 | FIFO completion αντί ταυτότητας· 3h prune | Out-of-order completion, long task, overlapping legacy/scope |
| CORE-02 | ClipboardManagerService.cs:92–181 | Ολόκληρο encrypted history γράφεται κάθε capture | Copy burst, process IO, persistence integrity |
| CORE-03 | App.xaml.cs:199–311 και timer/ETW services | Πολλαπλές υπηρεσίες lifecycle | Idle/normal/tray, open/close, handles, ETW stop, NOT RUN |
| CORE-04 | DriverService.cs:267–323 | Ολόκληρο download σε RAM και sync WaitForExit | Signed fixture, size limits, timeout, UI responsiveness |
| QA-01 | UIAutomationClickThroughTests.cs | Opt-in και περιορισμένη κάλυψη | NOT RUN ως πλήρης UI πιστοποίηση |

### UMP 01 — gate checklist
- [x] Ακριβής βάση πηγαίου κώδικα και ξεχωριστός κλάδος.
- [x] Επαληθευμένα logs διαθέσιμων προηγούμενων CI tests.
- [x] Υποδομή απογραφής και νέου Windows baseline δεσμευμένη στο GitHub.
- [x] Καταγραφή επιβεβαιωμένων κρίσιμων ευρημάτων και κενών test coverage.
- [ ] Ανάκτηση artifacts του νέου workflow και έλεγχος πραγματικής κάλυψης tracked source.
- [ ] Σημασιολογική εξέταση πλήρους καταλόγου UI/service → action → test, με ταξινόμηση κινδύνου.
- [ ] Επιβεβαίωση μετρήσεων 7.0.0 και κατάστασης UI, πρόσθετα fixture tests και αναπαραγωγή συντομεύσεων.
- [ ] Διάκριση πραγματικού Windows 11 hardware/VM από Windows Server runners. UEFI, physical SSD, GPU και συγκρίσεις τρίτων παραμένουν NOT RUN.

Το επόμενο production pass (UMP 02) δεν θεωρείται ότι έχει αρχίσει. Τοπικό git clone δεν κατέστη δυνατό λόγω αποτυχίας DNS για github.com στο container. Χρησιμοποιήθηκε ο GitHub connector· ο κλάδος και τα commits επιβεβαιώθηκαν. Δεν υπάρχει ακόμη επιβεβαιωμένη ολοκλήρωση της νέας CI ροής ή νέο binary.