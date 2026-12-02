# GEARWIN 7.1.0 — ΕΝΙΑΙΟ ΜΗΤΡΩΟ ΑΠΑΙΤΗΣΕΩΝ, ROADMAP ΚΑΙ HANDOFF

**Μοναδική ενεργή πηγή κατάστασης:** αυτό το ROADMAP.md στο release/7.1.0-final. Ημερομηνία βάσης 2026-11-30. Source baseline: `63796ab0498ca40763a798f08f33bf76b15d75c4`. Read CLAUDE.md for engineering instructions; user-facing manuals remain separate. Do not copy old status reports into new work. No publication/merge authorized. Version still prerelease; certification branch only for frozen candidate.

## 1. Μετρημένη απογραφή και νέα εκτίμηση
- 92 distinct engineering work packages, 27 implemented in source with supporting historical/focused evidence or direct implementation evidence, 64 partial/needs investigation, 1 absent/unresolved as separate work. Ten final acceptance gates, all open for the final SHA. This is a conservative planning estimate, not a counted percentage of all original buttons, test coverage or effort measured in hours.
- Score each implementation item 0 (missing/unverified/no implementation for this work package), 1 (partial: concrete owner/implementation but incomplete), 2 (implemented in source for the defined scope; may still need final acceptance). Equal work-package weights intentionally replace the previous subjective per-group percentages. Implementation 118/184 points = 64.1%. Release progress = 80% × implementation fraction + 20% × passed final gates fraction = 51.3%. User has not specified weights; this is a transparent engineering convention, revise only with explicit rationale. No rounding inflation, no double count of crosswalk items. New scope changes denominator, log why. A partial item becomes 2 only after checking owner, acceptance condition and targeted evidence; final test evidence is separate.
- Current prior baseline: 63796ab focused CI [46423967620](https://github.com/gs-applabs/GearWin/actions/runs/46423967620) PASS; 66ed524 [46422708711](https://github.com/gs-applabs/GearWin/actions/runs/46422708711), 7a0ec8f [46421769792](https://github.com/gs-applabs/GearWin/actions/runs/46421769792), c08c773 [46417823721](https://github.com/gs-applabs/GearWin/actions/runs/46417823721), bf9f996 [46417303893](https://github.com/gs-applabs/GearWin/actions/runs/46417303893), 15dabca [46416479223](https://github.com/gs-applabs/GearWin/actions/runs/46416479223). Older full installer [46409889284](https://github.com/gs-applabs/GearWin/actions/runs/46409889284) and audit [46409889290](https://github.com/gs-applabs/GearWin/actions/runs/46409889290) at 6b0e47a PASS; do not certify new SHA from old results. Earlier 6e53f19 1291 desktop and 98 migration passed; Linux distro and offline recovery earlier passed. Actual physical restore/boot and independent VM not verified.
- Historical source docs retrieved and indexed; current source tree inspected and specific owners/PRs reconciled by paths and prior implementation evidence, not a fresh semantic audit of all C#/XAML or live tests. Unknowns remain open. No unapproved cancellations.

## 2. Κανόνες και τελική σειρά
1. Resolve live FINAL HEAD, compare existing code/UI route/test before writing, avoid duplicate engines, preserve unique behaviors; investigate actual bugs first. Complete partial integrations, then missing features, easy to hard except critical security/correctness first. Group multiple independent fixes in coherent commits. No artificial progress by commit count.
2. Core only selected/requested features; compatible tools simultaneously, no eager unused timers/scans/helpers, bounded RAM/CPU/SSD/logs; no forced trim, no unsafe security bypass. Default no third-party UI for drivers; Store fallback only separately consented, never false success. Protect user files/settings/hotkeys and restore exact values; safe rollback, no destructive tests except disposable fixtures.
3. Development: focused compilation, regression/security checks, dependency checks when relevant, installer build only if installer changes. Full audit/VM/endurance/installer matrix once at end on immutable `release/7.1.0-certification`. Fix confirmed blockers and rerun affected tests; final candidate acceptance same SHA. Independent free VM if accessible; no paid infra. No claim for NOT RUN.
4. Priorities: (i) F01/F02/F06 and A08, regressions and missing PR gates J03; (ii) complete B/C/D/A partials incl. shared inventory/duplicate finder/driver and low-RAM; (iii) E/G UI, translation, suite intro and app compatibility; (iv) H/I migration/backup missing capabilities and recovery; (v) finish J/doc hygiene and freeze, T01–T10. Parallelize safe independent work. Every pass update only this document, item status + source evidence + remaining criterion, report overall and implementation percentages. All requirements, proposals, partials, new features, fixes, integrations, assets, docs, installers, CI/tests and blockers are in scope. Never equate buttons with behavior.
5. Version policy: .NET11 WPF x64, Inno Setup, MIT own code + third-party licenses, 14 locales, shared OpsisUI without flattening skins. Preserve prior source/branches, no paid signing, no release without gates and explicit authorization. Do not touch other projects unless task is cross-app integration.

## 3. Κανονικό μητρώο (status 0/1/2)

### A — Κοινό Core, σταθερότητα, πόροι (12/20 implementation points)
Historical: P1.01–06; RQ19; DUP09; UMP03/05/06.

| ID | Status | Requirement | Existing owner/evidence | Remaining / acceptance |
|---|---:|---|---|---|
| A01 | 2 | Ενιαίος πυρήνας εισδοχής και συμβατών εργασιών | GearWinCore, CoreProcessLease | Ενσωματωμένος, regression evidence; τελική συμβατότητα T01. |
| A02 | 1 | Ενεργοποίηση μόνο επιλεγμένων υπηρεσιών και υποκαρτελών | CoreFeatureLifecycle, ResourceDemand, MainWindow | Έλεγχος όλων των trigger/hidden views, stop/re-enable και imports. |
| A03 | 1 | Resource claims ανά πραγματικό δίσκο, registry, servicing, power | GearWinCore | Σήμερα κοινές συντηρητικές κατηγορίες· ακριβής ταυτότητα, reader/writer, lock order. |
| A04 | 1 | Fairness, user priority, bounded backpressure, πολλαπλά εργαλεία | GearWinCore, StatusService | Existing FIFO/conflict policy plus background queue cap (8 of 32 pending slots) protects explicit user admission; cancellation/replacement and priority fixtures added. Focused CI 46582416415 PASS; full contention and native status acceptance remain. |
| A05 | 2 | Shared telemetry, single-flight, native sensor lifetime | SharedTelemetryService, SensorService | Στοχευμένα tests bf9f996/c08c773. |
| A06 | 1 | Low-RAM caches, εικόνες, κανόνες καθαρισμού, αποδέσμευση | LogoCacheService, PerformanceProfileService | Completed icon retention capped by tier (4/24/all known), LRU and trim after decode, max two concurrent decodes. New tests pending; other caches and rules audit remains. |
| A07 | 1 | Atomic settings, backup/recovery, dirty checks, external edits | AppSettingsService | Missing-primary backup recovery and no-overwrite first creation verified by focused CI 46508462990. Concurrent existing-file edits and explicit repair UI evidence remain. |
| A08 | 1 | Ενιαίο bounded process start/exit/partial/timeout/unknown | BoundedProcessOutput, RecoveryMetadataProbe, WingetService | Audit όλων των subprocesses, cancellation/child cleanup. |
| A09 | 1 | Sleep/resume, shutdown, cross-process, idle logs και SSD writes | ResourceDemand, DailyHistoryStorage, StatusService | Όρια και lifecycle audit, 10k saves/attempts, no replay. |
| A10 | 1 | Κατάργηση περιττού κώδικα και ενεργών διπλοτύπων | DUP01–09, SystemService/DuplicateFileService | Σημασιολογική σύγκριση, όχι τυφλή διαγραφή. Shared duplicate scan. |

### B — Health, Storage, Cleanup (17/24 implementation points)
Historical: E01; RQ16; P2.02; WMT01/08/13/14; UMP04.

| ID | Status | Requirement | Existing owner/evidence | Remaining / acceptance |
|---|---:|---|---|---|
| B01 | 2 | Unified Health Check/Boost/Fix All/Tray Quick Clean | SystemMaintenanceService, QuickCleanService, HealthCheckWindow | 6b0e47a audit/installer PASS, διατήρηση επιλογής και review. |
| B02 | 2 | Ασφαλή temp/thumbnail/browser κοινά scan/plan/apply | MaintenancePaths, QuickCleanService, HealthCleanupService | Προηγούμενα tests· πραγματική partial/rollback T01. |
| B03 | 1 | Registry cleaner, κατηγορίες, backups, exact readback/review | HealthCleanupService, TweakBackupService | Registry backup now uses strict bounded protected-journal parsing, trusted owner/ACL validation and staged atomic publish/readback; restore verifies exact string type and never overwrites existing value. Missing path checks reuse MaintenancePaths and reject ambiguous components. Focused CI 46583042738 (276 tests) PASS. Restore UI now uses verified backup state (ready/already restored/conflict/legacy/invalid) rather than extension; stale refresh rows cleared, secure folder creation reused, exact conflict state and row fixtures added. Restore UI focused CI 46592039249 PASS. Native click-through and actual restore acceptance remain. |
| B04 | 1 | Broken shortcuts, startup impact, προστασία προσωπικών hotkeys/tweaks | StartupDelayService, SystemService, HealthScoreService | Native evidence, ακριβής κατάσταση, χωρίς reset. |
| B05 | 2 | Pressure-aware RAM boost χωρίς μαζικό standby purge | MemoryCleanerService | Regression suite· τελική πραγματική πίεση. |
| B06 | 2 | Health score, Defender/άγνωστο, RestorePoints bounded | HealthScoreService, RecoveryMetadataProbe | 6b0e47a audit PASS. |
| B07 | 1 | Προγραμματισμένος έλεγχος υγείας και maintenance | TaskSchedulerService, SystemMaintenanceService | Fresh primary explicit opt-in before scan and after core admission, complete health inventory required, confirmed storage issue only, headless exit codes for partial/error, protected bounded last-result log. Focused CI 46592413223 PASS. Scheduler real registration/readback/UI and native run remain; 7day policy retained. |
| B08 | 2 | Disk analyzer folders/files/types/treemap/filter/export/drilldown | DiskAnalysisService, DiskDrilldownWindow | 66ed524/63796ab focused PASS. |
| B09 | 1 | Ακριβή μεγέθη allocated/logical, incomplete scan και hardlinks | DiskAnalysisService, SystemService | Μην παρουσιάζεις logical ως φυσικό χώρο· διόρθωση overlap/exclusion races. |
| B10 | 1 | Μεγάλα/διπλότυπα αρχεία, κοινή μηχανή, ασφαλής ενέργεια | SystemService, DuplicateFileService | Grouped review, bounded scan, native identity and digest, reversible same-handle rename verified 476/476. Removed obsolete PowerTools duplicate card/handlers and moved its search title to sole Storage implementation. New layout CI pending; safe recycle/reclamation remains. |
| B11 | 1 | Ελεγχόμενες προαιρετικές CleanerML/Winapp-compatible rules, SQLite, Xbox/Steam | QuickCleanService, GameLibraryService | Opt-in WER CrashDumps reviewed cleanup verified 399/399 CI 46579310087. Restricted external rule compatibility, SQLite and Xbox remain. |
| B12 | 1 | SFC/DISM/CHKDSK, Sysnative/3010, ακριβής πρόοδος | SystemService, AdvancedToolsService | Επαλήθευση exit semantics/reboot, native tests. |

### C — Software, Store, Drivers, Apps (19/26 implementation points)
Historical: M01; E04; RQ05/13/15; P2.03; WMT06/07/12; DUP01/02/05/08.

| ID | Status | Requirement | Existing owner/evidence | Remaining / acceptance |
|---|---:|---|---|---|
| C01 | 2 | WinGet exact source, επιτυχία με readback, retries | WingetService, OptimizationView | 15dabca focused PASS· real client T02. |
| C02 | 2 | Microsoft Store native/WinGet, selected fallback και unknown | WingetService, StoreGuiUpdateService | 15dabca focused PASS· χωρίς bulk/διπλή μετάλλαξη. |
| C03 | 1 | Όλοι οι providers pip/npm/pnpm/Chocolatey/Scoop/gem/Cargo/.NET/PSGallery/Composer | WingetService | Πλήρης format/absence/provenance, επιλογή project και manual scopes. |
| C04 | 1 | Git repo update/cancellation και ασφαλές fast-forward | GitRepoUpdateService | Bounded output and scan cancellation integrated; update now rejects dirty/local-ahead/unknown branches, disables configured rebase/autostash and submodule recursion, and verifies full HEAD/upstream object IDs after pull. Discovery now bounds visited directories (including skipped/reparse entries), reports incomplete on limits/errors/missing roots, honors cancellation and reports excess roots. Focused CI 46581669226 and 46582416415 PASS; executable/config trust and hooks remain. |
| C05 | 2 | Ενιαίο Windows Update exact revision και outcomes | WindowsUpdateService, AutoUpdateService | Shared WUA, παλιές επιτυχείς δοκιμές· native T02. |
| C06 | 1 | Driver engine WUA/Catalog/AMD/NVIDIA/Intel/OEM/SDIO headless | DriverService, SdioService, CatalogPackage | Intel/HP/Lenovo/Dell πραγματική υποστήριξη, provider trust, όχι Snappy παράθυρο. |
| C07 | 2 | Driver Store conservative exact model identity, active/newest retention | DriverService, CatalogPackage | aac47c5 compiled and later audit green· native T02. |
| C08 | 1 | Driver refresh selection, unknown, per-device errors, signature/install/readback | DriverService, OptimizationView | WMT05/06/07, restore/export guards, signed catalog/CAB real test. |
| C09 | 1 | Update Manager progress/cancel/retry/reboot και update presets | OptimizationView, UpdatesHubService, UpdateNotificationService | Πραγματικά αποτελέσματα ανά source, not started/partial, native client. |
| C10 | 2 | Bloatware usage review με συναίνεση | AppUsageReview, BloatwareView | Υλοποιημένο opt-in· native UserAssist T02. |
| C11 | 2 | Shared installed inventory, WinGet/MSI/UWP uninstall, icons/exe | BloatwareService, InstalledAppDetector, RecommendedInventoryService, migration/ApplicationInventory | Shared registry projection for desktop and Migration CLI/UI, existing packaged scanner and explicit-source WinGet parser. 46569343798: desktop 281/281 and Migration 102/102 passed; only unrelated Linux fixture scheduling failed. Native acceptance remains T02/T05. |
| C12 | 1 | 29 recommended apps/31 icons, attribution | RecommendedInventoryService, Assets/RECOMMENDED-ICON-NOTICES.md | Πλήρης source/logo/rights και σωστή εμφάνιση. |
| C13 | 1 | Self-update GitHub, prerelease/stable, checksum, release notification | SelfUpdateService, ReleaseVersion, ReleaseCheckService | Native installer upgrade T04, συμβατότητα suite. |

### D — Hardware, sensors, device info (11/16 implementation points)
Historical: M03; RQ17; P2.01; WMT06/08.

| ID | Status | Requirement | Existing owner/evidence | Remaining / acceptance |
|---|---:|---|---|---|
| D01 | 1 | CPU package/die με HVCI, υποστηριζόμενη πρόσβαση | SensorService | Μην παρακάμπτεις security· φυσικά Intel/AMD/PawnIO, αιτία unavailable. |
| D02 | 2 | GPU multi-vendor/multi-adapter ADL/NVML, accurate sensor names | SensorService | ed502bd/bf9f996· focused cumulative PASS, actual ADL layout/hardware T03. |
| D03 | 1 | Per-GPU identity, VRAM 64-bit, usage/voltage correlation | GpuInfoService, MyDeviceService, SensorService | Win32_VideoController AdapterRAM 32-bit limitation, per-device matching, PDH. |
| D04 | 2 | RAM/DIMM inventory DDR/LPDDR, configured clock/bank/part | MyDeviceService, SystemView | c08c773 focused PASS. |
| D05 | 1 | Θερμοκρασία ανά DIMM και σαφής αντιστοίχιση SPD sensors | SensorService | Individual memory sensor snapshots, hardware IDs, focused CI 46506353922 PASS. Physical DIMM slot correlation and hardware acceptance remain. |
| D06 | 2 | SSD/NVMe native SMART/log, temperature, wear/hours/errors | StorageTemperatureService, DriveTypeService | 7a0ec8f focused PASS· hardware T03. |
| D07 | 1 | SATA/USB/NVMe physical identity, hotplug/reused disk IDs | DriveTypeService, HomeDiskMetadataService, SensorService | Generation guards υπάρχουν· same-handle/PNP identity, removable/resume. |
| D08 | 1 | My Device πλήρης απογραφή CPU/GPU/OS/network/battery/SMART | MyDeviceService, SystemView, SystemReportService | Partial/missing values, fresh device cache, full localization. |

### E — Gaming, power, tweaks, network (9/16 implementation points)
Historical: M02; RQ14; P2.04; WMT11/12; DUP07.

| ID | Status | Requirement | Existing owner/evidence | Remaining / acceptance |
|---|---:|---|---|---|
| E01 | 2 | Manual/Auto Gaming ownership, per-game profiles/journal | GameProfileService, AutoGameProfileJournal, GamingTweaksService | Υπάρχουν exact identity/rollback· native T02. |
| E02 | 1 | Office/Gaming/Ultimate και κοινή αποκατάσταση | PowerModeService, UltimatePlanJournal, PowerIndexJournal | Typed snapshots, crash/partial, manual override. |
| E03 | 1 | Tweak registry groups, startup/service/background app | TweakRegistryJournal, ServiceStartJournal, BackgroundAppJournal | Αποκατάσταση exact type/absence, rollback readback όλων. |
| E04 | 1 | Pagefile, battery/USB/PCIe power shortcuts | PowerModeService, PowerToolsCards | WMT11· reuse reversible journal, status and safe scope. |
| E05 | 1 | Game launcher discovery Steam UTF8, Xbox/Epic/GOG/Ubisoft | GameLibraryService, GameSaveBackupService | Κοινό parser/metadata, όχι ξεχωριστός provider manager. |
| E06 | 1 | Per-game GPU preference, DirectX settings, overlay FPS | GameProfileService, GameOverlayService, GamesMediaView | Native GPU/FPS, fullscreen/restore, lifecycle, DPI. |
| E07 | 1 | DNS/network/firewall/open ports, HIBP/privacy | NetworkService, SecurityStatusService, NetworkView | Πλήρης safe audit, current state, no security downgrade from Boost. |
| E08 | 1 | Εργαλεία συστήματος/ViVeTool/WSL/RGB/USB/benchmarks | AdvancedToolsService, ViveToolService, WslService, RgbConflictService | Actual controls and results, consent, native T02. |

### F — Ασφάλεια και προστασία δεδομένων (7/14 implementation points)
Historical: M05; P0.02–05; P2.06; UMP02.

| ID | Status | Requirement | Existing owner/evidence | Remaining / acceptance |
|---|---:|---|---|---|
| F01 | 1 | Elevated uninstall/commands/downloads/paths, ACL | SafeUninstallService, PowerShellArgs, AdminService | Audit all process boundaries, unsigned/ambiguous fail closed. |
| F02 | 1 | FileShredder/hardlinks/reparse/TOCTOU | FileShredderService, MaintenancePaths | Pre-admission identity snapshot, exclusive native handle, reparse and resolved-path validation, same-handle disposition, detailed shred outcomes. Focused CI 46574841670 PASS including hardlinks/read-only/protected paths and confirmed removal. Remaining adversarial ancestor/link races, mid-write fault injection; SSD no physical erase guarantee. |
| F03 | 1 | Folder vault encrypted copy/lock, integrity, restore | FolderLockService, SecureStorage | Fault injection and data preservation. |
| F04 | 1 | Password vault and WiFi, secret handling | PasswordVaultService, WifiPasswordService, PasswordVaultLock | Local only, Chromium support, audit modern storage and view close. |
| F05 | 1 | Clipboard/hotkey conflict, DPAPI, lifetime | ClipboardManagerService, SecureClipboardService | Native Win+Shift+V/PowerToys/OPSIS, registered state, encrypted migration. |
| F06 | 1 | Protected mutation journaling / restore guards and failure paths | ProtectedOperationJournal, RestoreGuardService, TweakBackupService | Common protected journal rejects duplicate nested fields and malformed JSON; focused tests pending. Full cross-tool coverage, exact readback and native rollback remain. |
| F07 | 1 | Dependency/provenance/security/third-party notices | security-scan.yml, development-checks.yml | Final candidate assets (not published-release-only), dependency and secrets gates. |

### G — UI/UX, skins, localization and suite (13/24 implementation points)
Historical: E02/E03/E05/M06; RQ02/08/10/18; P3.01–04; WMT02/05/09/10/14.

| ID | Status | Requirement | Existing owner/evidence | Remaining / acceptance |
|---|---:|---|---|---|
| G01 | 2 | Unified Quick Find keyboard, filters/group/state | MainWindow, CustomMenuSafetyTests | 6e53f19 full audit/installer PASS; exact card/native state expansion T02. |
| G02 | 1 | Direct exact card navigation, grouped presets, actual native settings status | MainWindow, TweakService, TweakRowVm | Stable binding-key anchors plus explicit live updater-filter aliases, settings modal scroll, named Transfer/Migration/OfflineKit/GameSaves controls, HeroHome availability/score anchor. Prior CI 380/381 (hidden drivers card); fixed and added 13 targeted fixtures. Live scroll and remaining exact anchor coverage/native skin acceptance pending. |
| G03 | 1 | Unified navigation/menu/tab/shortcut/tray/status scopes | TabLayout, MainWindow, StatusService | Ctrl+1–9, all skins, stale scopes, back navigation and simultaneous ops. |
| G04 | 1 | OpsisUI6 actual shared token adoption | Themes/OpsisUI6Midnight.xaml, ThemeManager | Upstream exporter/inputs missing; all screens adopt without loss of skin identity. |
| G05 | 1 | Normal + 5 skins; 25 palette entries/light-dark, 20 themes | SkinCatalog, ThemeManager | Verify exact catalog rather than double count; PC Manager, Classic, Win11, Gaming, Office. |
| G06 | 1 | Window geometry, opacity, resize, snap, native chrome, animations | WindowOpacityService, WindowCornerService, MainWindow | WMT10, opt-out and multi-monitor/DPI, no legacy WinForms port. |
| G07 | 1 | All controls spacing, icons, tooltips, accessibility, RTL | ButtonAutoFit, HeaderGlyphIcon, Views | Actual click-through in T05, not construction alone. |
| G08 | 1 | 14 languages, merge supplemental catalog, new EL/EN strings | LanguageService, TransferLocalization, HelpWindow | Full catalog audit, no untranslated labels; installer Turkish parity. |
| G09 | 1 | Help/History, FAQ, guide, snapshots, user documentation | HelpWindow, WelcomeGuideWindow, README, CHANGELOG | Historical requirements and all new UI, translated version history. |
| G10 | 1 | Font preview/codec diagnostics/media integration | FontSuggestionService, MultimediaServices, GamesMediaView | Do not reintroduce converter/downloader; native diagnostics and suite route. |
| G11 | 1 | Suite detection/install compatibility with Opsis | InstalledAppDetector, SuiteCatalogService | PR #4 exact Opsis.exe detection ported; PR #8 metadata test ported. Actual suite versions and native integration remain. |
| G12 | 1 | Optional per-app Spectrum intro at end of installer, skippable | PR #7 (b15d835) | Original PR #7 video/poster blobs imported unchanged, native WPF local player, SHA256 and protected-file checks, opt-in finish page, skip silent, Esc/deadline/reduced motion. New build/asset tests pending; physical WebM/audio and correct transition still unverified. |

### H — Migration and portability (12/18 implementation points)
Historical: H01; RQ06/12; P2.05; issue #1, PR #2.

| ID | Status | Requirement | Existing owner/evidence | Remaining / acceptance |
|---|---:|---|---|---|
| H01 | 2 | App inventory export, package identity/planner, Windows/Linux CLI+GUI | ApplicationInventory, PackagePlanner, RecoveryCards | Current-user packaged inventory, exact local verification, known 98 migration tests. |
| H02 | 1 | Selected app import, preview and install/retry results | PackageVerification, RecoveryCards, WingetService | Selected local WinGet implementation verified by focused CI 46571495099; actual install/retry, Store and Linux manual, localization remain. |
| H03 | 1 | Complete MSIX/Store/portable/other users inventory | WindowsPackagedInventory, ApplicationInventory | Current-user/selected EXE only; optional/provisioned/other accounts, auto portable safe discovery. |
| H04 | 2 | Folder preflight and content-only copy/sha256 staging | FileTransfer, TransferFileAccess, TransferPreflight | Windows/Linux x64, no overwrite/move, 98 migration tests on prior SHA. |
| H05 | 2 | Selected profile bundle verify/stage schema2, exact manifest | ProfileBundle, ProfileIntegrity | Source and receiving staged tree verification, no live overwrite. |
| H06 | 1 | App settings import, app mappings, merge/rollback | EditorPreferences, RecoveryCards | VS Code/VSCodium allowlisted preferences only, no credentials. Other explicit apps/OS equivalents. |
| H07 | 1 | Game-save/settings migration and launcher mapping | ArchiveRecovery, GameSaveBackupService, GameLibraryService | Safe archive stage exists; app-specific cross-OS paths/equivalence. |
| H08 | 1 | Driver export/restore manifest and native same-OS recovery | DriverService, RecoveryCards | No transplant Windows drivers to Linux; signature/device readback and partial failures. |
| H09 | 1 | Metadata preservation, ACL/ADS/timestamps, secure ancestor traversal | FileTransfer, LinuxTransferFile, TransferFileAccess | Content-only now; safe semantics and supported FS/architectures/distro limits. |

### I — Backup, cloning, bare-metal restore (8/12 implementation points)
Historical: H02; RQ03/04/07; P2.05.

| ID | Status | Requirement | Existing owner/evidence | Remaining / acceptance |
|---|---:|---|---|---|
| I01 | 2 | Windows system image backup, separate physical disk, catalog | BackupService, RecoveryMetadataProbe, RecoveryCards | Guarded wbadmin, before/after catalog; boot not proven. |
| I02 | 2 | Restore points exact creation/readback and shared inventory | RestoreGuardService, SystemService, HealthScoreService | 61fcee0/6b0e47a audit/installer PASS. |
| I03 | 1 | Offline raw clone and Partclone image/export/restore kit | tools/recovery, RecoveryKitExporter | Linux loop fixtures pass older SHA; experimental restore, safe target. |
| I04 | 0 | Whole disk GPT/EFI, resize policy, boot/WinRE and BitLocker | BackupService, tools/recovery | No proved restored boot; implement missing manifest/layout/restore validation, disposable only. |
| I05 | 1 | Verified driver/game/profile backup and catalog UX | RecoveryCards, DriverService, GameSaveBackupService | Complete workflow, actual restoration and error handling. |
| I06 | 2 | Full recovery docs and safe independent VM plan | docs/disk-backup-and-recovery.md, tools/recovery/README.md | Explicit disposable matrix R01–R07, UEFI/GPT/BitLocker, independent free VM, evidence and blocked states. Execution remains T03/T06/T07. |

### J — Historical reconciliation, source and build (10/14 implementation points)
Historical: E04/E05; RQ01/02/09/10/19/24; P0.01; P5.

| ID | Status | Requirement | Existing owner/evidence | Remaining / acceptance |
|---|---:|---|---|---|
| J01 | 2 | .NET 11 WPF source and CI | global.json, OptimizerWpf.csproj, workflows | Focused build PASS at 63796ab. |
| J02 | 2 | Inno Setup dark theme and numeric version fix | installer/OptimizerWpf.iss | 3313e70/6b0e47a installer PASS, final version still RC. |
| J03 | 1 | Resolve remaining master/ULTRA/RC2 diffs and open PRs without overwrite | PR #2/#4/#6/#7/#8/#9 | Compare each exact file to FINAL. PR #4/#8 changes selectively ported; PR #9 case adapted into existing WingetServiceTests (explicit overload). No wholesale merge; remaining #2/#6/#7 reconciliation. |
| J04 | 1 | Source hygiene, duplicate paths, assets and generators | tools/audit, installer/make_wizard_images.py | Prior zero duplicate blob; current tree inspect, original upstream OpsisUI exporter missing, preserve licenses. |
| J05 | 1 | Version metadata, help/history, splash and actual installer intro | ReleaseVersion, ReleaseHygieneTests, installer | PR8 RC2 test semantics; align 7.1.0 final and higher file version, no false release. |
| J06 | 2 | Focused development checks instead of repetitive full certification | development-checks.yml | a1fdbae plus 63796ab PASS; full workflows only freeze branch or dispatch. |
| J07 | 1 | Workspace retention and reproducibility | tools/backup-workspace.py, archive inventory | Text archived; original binaries not copied; no destructive unverified cleanup. |

## 4. Τελικές πύλες — όλες OPEN (0/10)
| ID | Requirement | Historical |
|---|---|---|
| T01 | Same frozen SHA: full desktop, migration, recovery tests + source audit; all explicit failures/skips reported | G0/G2; P0.01, P4.01 |
| T02 | Real client Windows 10/11 feature, Store/driver/WUA, hotkey, security and rollback (disposable) | G2; P2.01–07, RQ05/15 |
| T03 | Physical hardware GPU/DIMM/NVMe/USB/HVCI and restore boot UEFI/GPT/BitLocker | G2/G4; P4.03, H02 |
| T04 | Installer Windows 2022/2025 fresh/upgrade from published & RC, in-app/uninstall/reinstall, settings, silent/intro | G5; P4.01/P5.02 |
| T05 | UI click-through all actual controls, skin/palette/language/RTL/DPI/screenshots (not only constructor) | G3; P3.01–04 |
| T06 | Linux distro x64/native architecture + disposable loop/clone/restore, actual boot | G2/G4; RQ03/04 |
| T07 | Independent free VM; no paid services or unverified provider claim | P4.03/RQ11 |
| T08 | Endurance 30m, 1–2h, 8/24h where available; startup comparison 7.0.0, queue/navigation/save churn, parallel OPSIS, SSD logical I/O | G1/G4; P4.02/04, RQ23 |
| T09 | Final candidate Defender scan actually performed, secrets/trace/dependency audit, licenses, exact hashes | G0/G5; P0.05, P5.01/02 |
| T10 | Final version, exact source/installer/portable if required, SHA256, unified handoff and approved publication | G5; P5.01–04/RQ20 |

Performance baseline targets are engineering budgets, not measured success: 10 cold/warm starts per mode, median/p95 vs 7.0.0, target 20% median improvement without p95 worsening; idle tray CPU <0.1%, visible <0.5%, tray working set <100 MiB/private <50 MiB, compare identical VM/settings; report handles/threads/queues/I/O and no ongoing growth. Process transfer bytes ≠ NAND wear. Use existing workflow, no forced trimming. Full acceptance on same SHA. If unsupported equipment/provider blocks proof, label BLOCKED and keep RC.

## 5. Αποφάσεις που ΔΕΝ γίνονται νέες εκκρεμότητες
- X01 / REQ-580-03: user explicitly dropped Spotify/YouTube downloader; media converter removed in v6.7.0, Media Suite/Waveframe owns conversion and photo/media tools. Keep GearWin codec/hardware diagnostics and cross-app integration; no duplicate converter. REQ-590-07/635-06 only non-conversion scope via G10.
- Visible Snappy/SDI extra window or button explicitly rejected; headless driver provider remains C06. No second cleaner or update engine, no duplicate software center. Old WinForms layout and abandoned implementation mechanisms are not independent WPF features; preserve requested behavior and methods, not obsolete code.
- MAS activation and aggressive blanket Winapp2/BleachBit rules were already out of scope in historic HANDOFF; do not reintroduce. WMT13 conservative reviewed allowlists are distinct and remain B11; no unreviewed mass deletion. Provider Manager separate launcher UI historically out of scope, actual game library and backups remain E05/H07. No unsupported proprietary SDK installs, security bypass, paid code signing; signing conditional on free identity-preserving solution, not a release blocker imposed without user request. Other genuinely undecided items remain open/review, not canceled by inference.

## 6. Crosswalk — every historical numbered family retained without double count
| Legacy group | Canonical IDs |
|---|---|
| E01 | B01–B12, F06 |
| E02 | C10, G08–G09 |
| E03 | E01–E03, F04–F05, G03 |
| E04 | C12, J04, J07 |
| E05 | G03, G09–G11, J04–J05 |
| M01 | C01–C13 |
| M02 | E01–E08 |
| M03 | D01–D08 |
| M04 | A01–A10 |
| M05 | F01–F07, E08 |
| M06 | G01–G12 |
| H01 | H01–H09 |
| H02 | I01–I06 |
| H03/H04/F01 | T01–T10, J01–J07 |
| RQ01/02/03/04/05/06/07/08 | J01, G04, I03/I04, T06, C08, H04, I01, G03/G09 |
| RQ09/10/11/12/13/14/15/16 | J02, G09, T07, H01–H09, C10, E01/E06, C01–C09, B01–B12 |
| RQ17/18/19/20/21/22/23/24 | D01–D08, G01–G08, A01–A10, T10, conditional signing, X01, T08, J04 |
| DUP01/02/03/04/05/06/07/08/09 | C06/C08, C11, B02/B10, B07, C05, C10/A05 (intentional), E01, H01/C11, A01–A09 |
| WMT01/02/03/04/05/06/07 | B03, E05/A02, A06, A07, C08/I05, C08, C07 |
| WMT08/09/10/11/12/13/14 | B08/B09, G01/G02, G06, E04, C09/E03, B11, B12/G06 |
| P0.01–05 | J03/J06/T01, F01, F02/F06, A08, A07/F07 |
| P1.01–06 | A01–A09, T08 |
| P2.01–07 | D, B, C, E, H/I, F, E08/G10 |
| P3.01–04 | G01–G09/T05 |
| P4.01–04 | T01–T09 |
| P5.01–04 | J05/T09/T10 |
| UMP01–10 | J03/J04/T01, F/B, A, B, C/H/I/E, G03, G04–G08, T01–T07, T08, T09/T10 |
| REQ-570-01–05 | C02, C09, E02, B03/G07, B02 |
| REQ-570-06–10 | F04, C12, G07, G03, E08 |
| REQ-570-11–13 | G05, A02/C09, conditional signing |
| REQ-580-01–06 | T05, G10, X01, G09, G06, G08 |
| REQ-590-01–07 | G10, F04, A07, B06, C10, E01, G10/X01 |
| REQ-635-01–05 | G03/G10, E06, G07, G07, G10 |
| REQ-635-06–10 | X01, G03, G01, B01/G03, B05 |
| REQ-635-11–13 | C02/C09, B06/G07, G06/G07 |

All original REQ rows below are retained as a historical locator, NOT their old statuses as current. Exact wording and technical details preserved in pinned original ROADMAP; canonical IDs above determine action.

| Original ID | Historical status and original requirement excerpt |
|---|---|
| REQ-570-01 | - REQ-570-01 DONE (2026-09-29) — Root cause: the "msstore" upgrade source only *opens* the Store's Downloads & Updates page (`cmd /c start ms-windows-store://...`), which returns exit code 0 almost instantly — long before any real update could happen — and this was being counted as a genuine success. `OptimizationView. |
| REQ-570-02 | - REQ-570-02 DONE (2026-09-29) — Implemented together with REQ-570-12's new "launch to tray" toggle: `App.xaml.cs` now runs `UpdateNotificationService.RunCheckAsync()` immediately when started with `--tray`, instead of waiting for the periodic timer. Home tab already updates reactively via `UpdatesHubService.Changed`. |
| REQ-570-03 | - REQ-570-03 DONE (2026-09-29) — "Ultimate Performance" toggle moved from the generic Tweaks list into the Optimization tab, directly between Gaming Mode and Auto Gaming Mode; Scheduled Maintenance moved to the end. |
| REQ-570-04 | - REQ-570-04 DONE (2026-09-29) — Found and fixed: the Registry Cleaner card in HealthView.xaml was the one card in the whole app missing its standard `Margin="0,16,0,0"` (verified by auditing every `CardStyle` Border in Views/*.xaml — no other instances found). |
| REQ-570-05 | - REQ-570-05 DONE (2026-09-29) — Chrome/Edge/Brave/Opera/Vivaldi/Firefox were already supported; added the one clearly-missing variant, Opera GX (separate profile folder from regular Opera). |
| REQ-570-06 | - REQ-570-06 DONE (2026-09-29) — Unified browser password manager, Chromium-family only (Chrome/Edge/Brave/Vivaldi/Opera/Opera GX): DPAPI + AES-GCM decrypt of each browser's local "Login Data" SQLite file (Microsoft.Data.Sqlite), all local, no network transmission. New Views/PasswordManagerWindow.xaml(.cs) + Services/P |
| REQ-570-07 | - REQ-570-07 DONE (2026-09-29) — Added Brave, OBS Studio, Telegram Desktop, Everything, ShareX, LibreOffice to the Recommended list. |
| REQ-570-08 | - REQ-570-08 DONE (2026-09-29) — Root cause: `ThemedMessageBox`'s icon TextBlock had no explicit Foreground at all (inherited a dark default) — the "ℹ" (Information) glyph in particular renders as a squared-off "i", nearly invisible in dark mode. Now colored per icon type (red/orange/accent), visible in both themes. |
| REQ-570-09 | - REQ-570-09 DONE (2026-09-29) — `SidebarShortcuts.cs`'s Settings entry: `GlyphKind.Palette` → `GlyphKind.Gear` (shared by both the sidebar and the horizontal modern menu strip, same data source). |
| REQ-570-10 | - REQ-570-10 DONE (2026-09-29) — No official feed exists for ViVeTool IDs (confirmed - none does, anywhere, this is a third-party community tool); "sync" implemented as a periodic manual refresh of the curated list from a reputable public source (pureinfotech.com/vivetool-codes-enable-features-windows-11, checked 2026- |
| REQ-570-11 | - REQ-570-11 DONE (2026-09-29) — Skins tab content merged into the Theme Settings tab (radio buttons + description moved in as-is, same `Skin_Changed` handler); the separate Skins TabItem removed. |
| REQ-570-12 | - REQ-570-12 DONE (2026-09-29) — New first tab (reuses the "Settings" window-title string) with Desktop Widget, Update Notifications, Low Disk Notifications (all moved from Theme tab, unchanged logic), plus a new "Launch with Windows to Tray" toggle (`SystemService.SetLaunchWithWindowsToTray`, registry Run key + `--tra |
| REQ-570-13 | - REQ-570-13 NOT STARTED — Code signing is not a code change (needs a purchased certificate + signing step in the release pipeline) — flagged for user decision, not something to implement blindly. |
| REQ-580-01 | - REQ-580-01 PARTIAL (2026-09-30) — Extended beyond the initial PARTIAL: `OptimizerWpf.Tests/UIAutomationClickThroughTests.cs` now does genuine click-through using the real `System.Windows.Automation` client APIs (UIAutomationClient/UIAutomationTypes - part of the net8.0-windows desktop shared framework, no extra packa |
| REQ-580-02 | - REQ-580-02 DONE (2026-09-30) — Font management: new "Fonts" tab in Settings (added last, so existing `initialTabIndex` call sites for other tabs stay valid). Installed-fonts section lists every system font (`Fonts.SystemFontFamilies`) with a live preview of user-typed text in each font. Suggested-fonts section lists  |
| REQ-580-03 | - REQ-580-03 DROPPED (2026-09-29) — A Spotify/YouTube downloader was proposed by the user, explicitly including "incorporate all [GitHub downloaders/encoders]". Declined: there is no legitimate way to bulk-download Spotify audio (DRM-protected; every such tool works by circumventing DRM, illegal under DMCA §1201 and eq |
| REQ-580-04 | - REQ-580-04 DONE (2026-09-29) — Help window was stale in two ways: the browser password manager (new this session) was completely missing, and the "Secondary Features" summary still said "Appearance Settings" (renamed to "Settings" back in v5.7.0) with no mention of update/low-disk notifications, launch-to-tray, or th |
| REQ-580-05 | - REQ-580-05 DONE (2026-09-30) — Ported MotionDeskStudio's opacity mechanism (separate project, `<MotionDeskStudio repo>\src\UI\MainWindow.cs`'s `BuildOpacityRow`: a continuous 60-100% TrackBar with live preview as you drag, persisted via `AppSettings.WindowOpacity`). Replaced GearWin's previous 3-option radio-button m |
| REQ-580-06 | - REQ-580-06 DONE (2026-09-29) — Flags are already vector (no resolution issue) but 3 had a genuine fidelity gap vs. the real flag: Chinese flag had 1 dot instead of the 4 minor stars, Korean flag was missing all 4 trigrams (☰☵☲☷), Indian flag's Ashoka Chakra was a plain ring with no spokes. All 3 fixed in AppearanceSe |
| REQ-590-01 | - REQ-590-01 DONE (2026-09-30) — Moved the Fonts section (installed-font preview + suggested free fonts, REQ-580-02) from Settings to the System tab, per explicit user request: it's system inventory, not an app preference, matching System's existing inventory-style items (Startup, Processes, Services, Disk analysis). |
| REQ-590-02 | - REQ-590-02 DONE (2026-09-30) — Saved Wi-Fi password viewer, Network & Security tab, next to the existing browser password manager (same legitimacy: local-only, user's own machine). New `Services/WifiPasswordService.cs` uses the native WLAN API (`wlanapi.dll` P/Invoke, `WLAN_PROFILE_GET_PLAINTEXT_KEY`) rather than par |
| REQ-590-03 | - REQ-590-03 DONE (2026-09-30) — GearWin settings backup/restore (export/import `AppSettings.json`) in the Settings tab - useful before reinstalling Windows or moving to a new PC. `AppSettingsService.Export/Import` validates the file actually deserializes as `AppSettings` before ever overwriting the real settings file, |
| REQ-590-04 | - REQ-590-04 DONE (2026-10-02, compile + 3 unit tests; NOT click-tested on Windows) — System health timeline (Event Log crash/BSOD correlation with recent driver/app installs), System tab. |
| REQ-590-05 | - REQ-590-05 NOT STARTED — App-usage-based bloatware removal suggestions (track which installed apps are actually opened vs. dormant), Bloatware tab. |
| REQ-590-06 | - REQ-590-06 NOT STARTED — Per-game Tweaks profiles (extend Auto Gaming Mode to remember settings per game instead of one global profile), Optimization tab. |
| REQ-590-07 | - REQ-590-07 NOT STARTED — New Multimedia tab: media library dashboard, batch photo/video converter & resizer, duplicate/near-duplicate photo finder, EXIF viewer, codec/hardware-decode diagnostics, screen recorder shortcut, audio tag editor/renamer, wallpaper slideshow manager, plus a curated (not literally-everything) |
| REQ-635-01 | - REQ-635-01 DONE (2026-10-06) — Games and Multimedia tabs merged into one ("Games & Multimedia"), `Views/GamesMediaView.xaml(.cs)` replaces `GamesView`/`MultimediaView`. `NavItem.cs`, `OnboardingWindow.xaml.cs`, `MainWindow.xaml(.cs)`, and all 14 language blocks (`TabGamesMedia`/`Onb_GamesMediaDesc` keys) updated to m |
| REQ-635-02 | - REQ-635-02 DONE (2026-10-06) — Per-game settings card: exe-picker button, GPU-preference combo, and the "disable fullscreen optimizations" checkbox are now on one row (were 3 stacked rows). |
| REQ-635-03 | - REQ-635-03 DONE (2026-10-06) — Shield icon (`Views/HeaderGlyphIcon.xaml`'s `PartShield`) was the only "closed" icon shape with `Fill="Transparent"` (outline-only); given a `CardBgBrush` fill like the other closed icons (Tools/Lock/Gear), fixing poor legibility in dark mode. |
| REQ-635-04 | - REQ-635-04 DONE (2026-10-06) — Audited Multimedia's card structure against System tab's convention (`CardStyle`, header `Grid Margin="0,0,0,10"`, `HeaderGlyphIcon` 16x16 + `CardTitleStyle`); found and fixed two cards (Codecs, Converter) using `0,0,0,6` instead of the standard `0,0,0,10`. |
| REQ-635-05 | - REQ-635-05 DONE (2026-10-06) — Codec list now also detects third-party codec packs (K-Lite via Program Files folder check, plus a DirectShow `HKEY_CLASSES_ROOT\Filter` registry scan filtered to known third-party names), not just the 7 Microsoft Store Media Feature Pack extensions. Shown in a 3-column grid. |
| REQ-635-06 | - REQ-635-06 DONE (2026-10-06) — Converter (`Services/MultimediaServices.cs`'s `MediaConverterService`) gained WebM (VP9), MKV (H.264), OGG, AAC, WAV, FLAC presets (was 5 presets, now 11) plus a `MediaQuality` enum (Low/Medium/High) threaded through CRF/bitrate per preset, with a new `CmbQuality` combo in the UI. |
| REQ-635-07 | - REQ-635-07 DONE (2026-10-06) — Tab strip (`MainWindow.xaml`'s `TabStripScroll`) now scrolls horizontally on mouse wheel when it overflows (was drag-only via the thin scrollbar). |
| REQ-635-08 | - REQ-635-08 DONE (2026-10-06) — Searchbar modernized: wrapped in a rounded `Border` (matches `AppCornerRadius` used everywhere else instead of square TextBox chrome), added a magnifying-glass glyph and a clear (X) button shown only when there's text, plus a tooltip placeholder (`Main_SearchPlaceholder`, 14 languages). |
| REQ-635-09 | - REQ-635-09 DONE (2026-10-06) — "Cumulative Benefit" removed as its own Home card; the same text (bytes-freed total + boot-time trend) now appends to the health-score issue list (`HomeView.xaml.cs`'s `RenderHealthIssues`/`GetImpactSummaryLines`) instead. |
| REQ-635-10 | - REQ-635-10 DONE (2026-10-06) — Added a Boost button to `HomeView` next to "Full Health Check" (same function as `PcManagerHomeView`'s existing Boost: free background memory + clean only the `Recommended`-flagged quick-clean items) - previously only the PC-Manager skin had this button. |
| REQ-635-11 | - REQ-635-11 PARTIAL (2026-10-06) — Update-manager scan button now shows "Installing"/`Opt_InstallingCaps` instead of "Scan" during an install (`AppUpdateScanButton.SetScanning` gained a `captionKey` param). Root cause of the msstore-popup-on-failure found and fixed: `WingetService.ParseWingetTable`/`ScanAsync` were di |
| REQ-635-12 | - REQ-635-12 DONE (2026-10-06) — Three sub-items from one item: (a) ESET/Defender wording bug - `MyDeviceService` produced "Disabled (ESET Security)" when a third-party AV was active; now "Active via {0}" (`Sys_DefenderActiveViaFormat`, 14 languages) with `SecurityStatusService`'s severity level corrected from always-I |
| REQ-635-13 | - REQ-635-13 DONE (2026-10-06, estimated) — `MainWindow.xaml`'s `MinWidth`/fallback `Width` lowered (1016→946, 1376→1306) to match the 9-tab strip (was hardcoded for the old 10-tab layout) - `FitWidthToTabs()` already recomputes the exact width at startup from the live measured strip; the old `MinWidth` was acting as a |
| REQ-570-13 | - REQ-570-13 and REQ-580-01 are worded almost identically to items already given for the MotionDeskStudio project (separate app, separate repo) — track them independently per project, don't assume one fix covers both. |

## 7. Open issue/PR inventory, 2026-11-30
- [#1](https://github.com/gs-applabs/GearWin/issues/1): app move, export/preview/selected installation/retry, H01–H03; not closed.
- [#2](https://github.com/gs-applabs/GearWin/pull/2) head be72300: migration planner earlier prototype, H01–H09; compare exact source, do not overwrite newer shared implementation.
- [#4](https://github.com/gs-applabs/GearWin/pull/4) head bd63f71: Opsis.exe-only detection, G11; inspect existing InstalledAppDetector semantics and test before port. Native Opsis install not verified.
- [#6](https://github.com/gs-applabs/GearWin/pull/6): divergent ULTRA; J03, use selective reconciliation only.
- [#7](https://github.com/gs-applabs/GearWin/pull/7) head b15d835: optional post-install Spectrum intro, G12/J05; IntroWindow and intro assets not in FINAL tree. PR has video and WebView2 implementation; compare blob/LFS and rights, per-app Greek slogan/logo, correct transition, silent installs skip, no external blocking dependency. Keep asset generation method; verify actual playback.
- [#8](https://github.com/gs-applabs/GearWin/pull/8) head 5e2af89: RC2 assembly/file metadata check, J05/G11; not merge wholesale, version final must be higher than RC.
- [#9](https://github.com/gs-applabs/GearWin/pull/9) head c1f84ad: ambiguity in ULTRA PackageProviderBoundaryRegressionTests; file absent in FINAL. J03 compare exact regression scenario and existing WingetServiceTests; do not introduce duplicate tests.
- Closed #3 Opsis.UI6 opt-in and #5 installer dark mode are prior evidence, not automatic current certification. Preserve all history. No issue/PR state changed by this consolidation.

## 8. Historical source before consolidation (immutable original references)
All original docs remain retrievable at exact parent SHA. Read these only for a specific technical question, missing requirement or provenance; **do not use an old status as active plan**. Source code/real tests take precedence over historical claims. No force-push or history rewrite. All original instructions remain retrievable. Historical technical instructions sections 2/3/5 of HANDOFF retained in CLAUDE.md appendix, only for their applicable technology. Workspace archive text and index kept paired; original binary copies not verified. The archived paths are NOT alternative roadmaps.

- [ROADMAP.md](https://github.com/gs-applabs/GearWin/blob/63796ab0498ca40763a798f08f33bf76b15d75c4/ROADMAP.md)
- [HANDOFF.md](https://github.com/gs-applabs/GearWin/blob/63796ab0498ca40763a798f08f33bf76b15d75c4/HANDOFF.md)
- [PROJECT_STATE.md](https://github.com/gs-applabs/GearWin/blob/63796ab0498ca40763a798f08f33bf76b15d75c4/PROJECT_STATE.md)
- [docs/FINAL-DEVELOPMENT-HANDOFF.md](https://github.com/gs-applabs/GearWin/blob/63796ab0498ca40763a798f08f33bf76b15d75c4/docs/FINAL-DEVELOPMENT-HANDOFF.md)
- [docs/RC1-ACCEPTANCE.md](https://github.com/gs-applabs/GearWin/blob/63796ab0498ca40763a798f08f33bf76b15d75c4/docs/RC1-ACCEPTANCE.md)
- [docs/GEARWIN-7.1.0-ULTRA-MEGA-PASSES.md](https://github.com/gs-applabs/GearWin/blob/63796ab0498ca40763a798f08f33bf76b15d75c4/docs/GEARWIN-7.1.0-ULTRA-MEGA-PASSES.md)
- [docs/archive/SESSION-HANDOFF-54b0f92.md](https://github.com/gs-applabs/GearWin/blob/63796ab0498ca40763a798f08f33bf76b15d75c4/docs/archive/SESSION-HANDOFF-54b0f92.md)
- [docs/archive/workspace-legacy/GearWin-7.1.0-ULTRA-MEGA-PASSES-ROADMAP.md](https://github.com/gs-applabs/GearWin/blob/63796ab0498ca40763a798f08f33bf76b15d75c4/docs/archive/workspace-legacy/GearWin-7.1.0-ULTRA-MEGA-PASSES-ROADMAP.md)
- [docs/CLAUDE_CODE_HANDOFF_7.0.0.md](https://github.com/gs-applabs/GearWin/blob/63796ab0498ca40763a798f08f33bf76b15d75c4/docs/CLAUDE_CODE_HANDOFF_7.0.0.md)
- [START_HERE.md](https://github.com/gs-applabs/GearWin/blob/63796ab0498ca40763a798f08f33bf76b15d75c4/START_HERE.md)
- [CLAUDE.md](https://github.com/gs-applabs/GearWin/blob/63796ab0498ca40763a798f08f33bf76b15d75c4/CLAUDE.md)
- [docs/archive/WORKSPACE-RETENTION.md](https://github.com/gs-applabs/GearWin/blob/63796ab0498ca40763a798f08f33bf76b15d75c4/docs/archive/WORKSPACE-RETENTION.md)
- [CHANGELOG.md](https://github.com/gs-applabs/GearWin/blob/63796ab0498ca40763a798f08f33bf76b15d75c4/CHANGELOG.md)
- [All tracked files at baseline](https://github.com/gs-applabs/GearWin/tree/63796ab0498ca40763a798f08f33bf76b15d75c4); [ULTRA reference](https://github.com/gs-applabs/GearWin/tree/6d439f4cba1790dd1369512dd5ccc0c42768a1ae); frozen RC1 41cff0db87606c2b8249517f6300caf07e0c6099, RC2 separate.
- Retain technical manuals, CLAUDE instructions, changelog, notices, reproducibility scripts, assets and archive/index. Do not create parallel handoff files. Historical exact source ZIP [before consolidation](https://github.com/gs-applabs/GearWin/archive/63796ab0498ca40763a798f08f33bf76b15d75c4.zip).

## 9. Change log of this register (append only short evidence, not full old reports)
- 2026-11-30: consolidated old active statuses into this register, re-estimated all work packages, reviewed repository Markdown index and open issues/PRs, preserved pinned originals. New percentage replaces prior 63% group estimate; not directly comparable. Some historical paragraphs have not been independently validated against every source method or control; do not close unresolved scope. All final gates remain open. Next: J03/F/A/B targeted priorities.

- 2026-11-30 — P0 pass C04/A08/J03/G11/J05: bounded Git stdout/stderr using existing reader, cancellation and incomplete provider reporting, reject reparse root/.git, avoid duplicate repo scan; active pull is not interrupted by user cancellation (existing process timeout remains). Git repo configuration/hook/executable provenance under elevation and actual readback remain open; do not run untrusted repositories. Ported PR #4 Opsis.exe-only detection and #8 exact assembly version assertion; adapted PR #9 regression case to existing WingetServiceTests, no duplicate test file. Added focused test selection. Source change awaiting targeted CI; no score increase or final certification.

- 2026-11-30 — B10/A10/F02: focused CI [46455365530](https://github.com/gs-applabs/GearWin/actions/runs/46455365530) on 1cc5841 succeeded. Unified duplicate scanners in DuplicateFileService; SystemService uses shared groups and existing traversal, one Diagnostics lease, bounded serial SHA-256 hashing, cancellation and repeated-root dedup. Explicit legacy DeleteAsync now uses guarded recycle rather than permanent deletion and does not count missing paths. No automatic deletion; stale inventory, hardlink identity, reparse race, memory cap and cloud recycle semantics remain open. No score increase until focused verification and outstanding scope resolved. No full certification.

- 2026-11-30 — F02: shredder now snapshots original file identity/size/write time before queue admission, obtains exclusive write+DELETE access with OPEN_REPARSE_POINT, checks resolved path and single-link regular file, and marks the same handle for deletion after flushed overwrite (Windows FileDispositionInfo). No reopen/delete-by-path after overwrite. Protect suite paths/shortcuts and readonly/system/offline files. New real hardlink and protected-file fixtures. Prior duplicate CI 46502310507 was still running when inspected; no final certification or score change. Remaining: partial overwrite reporting and adversarial namespace/hardlink race validation; no claim of SSD physical erasure.

- 2026-11-30 — F02/J06: distinguish rejected, removed, possible content damage and unconfirmed deletion, invalidate stale UI rows, scoped status and EL/EN warnings. New real fixture for rejection/removal. Focused CI no longer cancels running checks; regression diff starts at most recent successful ancestor run, with all named regression groups as fallback. Prior duplicate run 46502310507 cancelled, shred run 46502892307 in progress at inspection. New implementation and workflow not yet verified; locale expansion, fault injection, adversarial path races and full external-process audit remain. No score change.

- 2026-11-30 — F01/F07/A08/G11/C13: focused CI [46502892307](https://github.com/gs-applabs/GearWin/actions/runs/46502892307) and [46503418501](https://github.com/gs-applabs/GearWin/actions/runs/46503418501) succeeded. Shared suite/catalog/release HTTP path checks redirect hops before connection, bounds streaming response and applies deadline to body as well as headers; checksum metadata constrained to selected repo, multiple digest tokens rejected; suite installer uses exclusive unique staging rather than truncating existing .part. Added regression fixtures. Current source awaiting focused CI; same-handle staging/ancestor race, self-update independent path audit and full external process trust remain open. No score change or full certification.

- 2026-11-30 — C13/F01/A08: SelfUpdateService shares GitHubReleaseClient metadata and SuiteInstallerService bounded streaming downloader. Validate release tag, asset filename/URL, digest and newer candidate; no blanket cleanup of other updates. Protected per-download directory, recheck hash with read lock before direct installer launch, argument list. Invalid metadata no longer means up-to-date. Regression fixtures added. Prior suite focused run 46504834536 was in progress at inspection. Actual in-app upgrade, stale staging retention, other executable provider trust and final installer gate remain open. No score change.

- 2026-11-30 — C13/D05/I06: CI 46504834536 PASS, 46505377132 FAIL CS7036 App.xaml.cs test-only launcher still used old signature. Fixed CI fixture path to require explicit expected SHA256 and same protected launch boundary; updated e2e script without running full installer matrix. Added individual memory sensor observations to existing My Device snapshot and export, with real provider IDs, ambiguous/invalid values rejected, no inferred DIMM slots. I06 completed documentation acceptance matrix R01–R07 (execution stays final gates): 114/184 = 62.0% implementation, 49.6% FINAL. D05 partial credit only after focused CI, then 115/184 = 62.5% and 50.0% FINAL. New CI pending; no invented PASS.

- 2026-11-30 — Ledger integrity check: corrected G01–G05 identifiers accidentally renamed to T01–T05 by historical cross-reference cleanup; 92 unique implementation IDs and 10 separate final gates. Recomputed group subtotals from rows. No scope or scoring changes. Source 746614f, focused CI [46506353922](https://github.com/gs-applabs/GearWin/actions/runs/46506353922) queued at inspection.

- 2026-11-30 — D05 verified by [46506353922](https://github.com/gs-applabs/GearWin/actions/runs/46506353922): 564 focused tests passed, including individual memory sensor identity and self-update mismatch rejection. Implementation 115/184 (62.5%), FINAL 50.0%, 26 implemented / 63 partial / 3 missing, 0/10 final gates. A07: missing primary now recovers valid backup in memory, blocks automatic writes when backup exists or primary disappeared after persistence; explicit import can restore, first creation refuses concurrent overwrite. Added two isolated file fixtures. A07 remains partial pending focused CI and repair/concurrency UI evidence. No final matrix.

- 2026-12-01 — A07 verified: [46508462990](https://github.com/gs-applabs/GearWin/actions/runs/46508462990) PASS. C11/A10/F01: shared uninstall registration projection (preserve consumer trust scopes); recommendation presence no longer depends on icon file; duplicate display-name rows cannot authorize MSI uninstall or ambiguous usage identity; reject stale recommendation observation after generation/software-epoch change. Added focused inventory and ambiguous-MSI tests. No new timer/global registry cache, no broadened packaged removal or migration trust. Pending focused CI, remaining migration identity and UI acceptance; roadmap remains 115/184 = 62.5%, FINAL 50.0%.

- 2026-12-01 — C11/A10/H01: [46568659477](https://github.com/gs-applabs/GearWin/actions/runs/46568659477) PASS, 281 tests including duplicate MSI name and icon-independent presence. Removed the second registry traversal from ApplicationDiscovery and moved traversal/projection into shared Migration.Core WindowsRegistrationInventory; desktop adapter and CLI/GUI use it. Preserve desktop machine/user precedence, migration both-view scope, distinct version/publisher identities, strict uninstall safety, incomplete warnings and export schema (no uninstall command or icon/install path exported). Existing packaged and local WinGet verification remain separate by trust scope. Added four migration fixtures and targeted CI routing; new integration tests pending. C11 remains partial until the new integration build passes; score 115/184 = 62.5%, FINAL 50.0%. No full certification.

- 2026-12-01 — C11/J06/A06/F06: [46569343798](https://github.com/gs-applabs/GearWin/actions/runs/46569343798) desktop 281/281 and Migration 102/102 PASS; whole workflow FAIL because Linux recovery tests imported fcntl on Windows. C11 implementation scope complete, native acceptance still open. Focused workflow now separates Linux-only fixtures into conditional ubuntu job, preserves successful-ancestor diff and migration regression scope; no full matrix. Icon cache bounded completed entries by tier (Low 4/Balanced 24/High catalog), LRU and completion-time trimming, max two concurrent decodes, no timer or disk writes. ProtectedOperationJournal now rejects duplicate fields recursively including objects in arrays and normalizes malformed JSON failures. New focused fixtures; new CI pending. Score 116/184 = 63.0% development, 50.4% FINAL, 27 complete/62 partial/3 absent, 0/10 final gates.

- 2026-12-01 — corrected generated workflow syntax after run 46570026285 failed before job creation. Rebuilt workflow from last valid version using literal replacements; exactly one Windows regression block and one conditional Linux fixture job. Application code unchanged. New focused run required; do not mark PASS.

- 2026-12-01 — [46570125907](https://github.com/gs-applabs/GearWin/actions/runs/46570125907) PASS: 430 desktop, 102 migration, 32 Linux recovery fixtures. A06/F06 changes verified by focused tests; overall scopes remain partial. H02 added local Windows plan-only multi-select WinGet package installation (max 20 selected, 200 visible), explicit IDs/confirmation, preflight installed readback, exact source and --no-upgrade, no automatic agreement acceptance, no imported command execution. Reuse shared SoftwareChange admission and existing CLI runner. Stop after current; stop batch on uncertain or reboot outcome, report per-item, require fresh plan before retry. Restore guard honored. Manual Store/Linux and older versions, actual native installer and timeout behavior remain pending, EL/EN only. Focused CI pending; score 116/184 = 63.0% development, 50.4% FINAL. No full matrix.

- 2026-12-01 — [46571495099](https://github.com/gs-applabs/GearWin/actions/runs/46571495099) PASS: 311 desktop, 32 Linux fixtures; H02 selected WinGet still partial pending native installation and expanded providers. G12: imported original GearWin Spectrum R5 video/poster blobs from PR #7 b15d835 (4,641,649 and 310,472 bytes); no re-encoding. Chose native local WPF playback rather than elevated WebView2; Windows codec availability varies, fallback is a short static poster, never report playback as verified. SHA256/ACL guard, 22s deadline, Escape/skip/reduced motion, optional unchecked installer entry with all 13 enabled locale labels, silent skip, no main-app startup. Added original master hash and installer policy tests. Actual video/logo/transition/audio and upgrade playback not watched; G12 partial only. Source implementation 117/184=63.6%, FINAL 50.9%, 27 complete/63 partial/2 absent, 0/10 final gates. New focused CI pending.

- 2026-12-01 — B10/B09/A06: restored real grouped duplicate review UI in System storage card, explicit local folder, cancellation tied to view, per-scan 50k observed-file limit and partial evidence, 200 displayed groups, no deletion preselection, copy group paths for manual review. Shared native file-link metadata check skips hardlinks/Offline/reparse handles, shared enumerator reports access failures when requested. Legacy flat scan fails rather than silently presenting partial result. New focused test for limit and selection. Existing directory enumeration still allocates per-directory arrays; physical allocation and safe automated group deletion remain open. No new auto-delete control or full certification. B11 unchanged; existing Steam/Epic cache rules not duplicated. Score remains 117/184 = 63.6%, FINAL 50.9%. Prior intro CI 46573735935 in progress at inspection.

- 2026-12-01 — B10/F02: focused run [46574280275](https://github.com/gs-applabs/GearWin/actions/runs/46574280275) FAIL CS0411 (method-group call after adding optional enumerator argument); corrected SelectMany lambda. Explicit keeper and candidate selectors, original SHA256 + native identity snapshots, reread both under locked handles, no content overwrite, native same-handle sibling rename without replacing existing destination, preserve original filename plus GUID and .gearwin-review suffix. Exclude review files from shared maintenance. Reject obsolete path-only mutation API. Two actual filesystem tests added for rename/undo, stale bytes and existing destination. No reclaimed space asserted: reversible review only, no automatic permanent deletion. Ancestor/alias races and user UI/physical recovery not certified. New CI pending; B10 remains partial. Intro 46573735935 PASS previously; physical playback open. Score remains 117/184, 50.9% FINAL.

- 2026-12-01 — Verified exact source e07d536bc701be7833018bc7716f5f8c392535fc via [46574841670](https://github.com/gs-applabs/GearWin/actions/runs/46574841670), Windows job 142394637463: completed SUCCESS, 476 passed, including DuplicateDetailedScanReportsLimitAndReviewNeverPreselectsDeletion, SharedDuplicateScanPreservesGroupsAndDeduplicatesOverlappingRoots, DuplicateReviewRejectsStaleContentAndExistingDestination, DuplicateReviewRenamesOnlyExplicitCopyAndPreservesBothContents, and all selected FileShredderServiceTests. Linux recovery job skipped by design (no relevant changes). No actual desktop click-through, automatic recycle action, final installer matrix or hardware certification. B10/F02 remain partial; score 117/184 = 63.6% implementation, 50.9% FINAL. Documentation-only evidence update.

- 2026-12-01 — B11 first implemented optional rule: default current-user WER LocalDumps location (Microsoft Learn https://learn.microsoft.com/en-us/windows/win32/wer/collecting-user-mode-dumps), only nonrecursive minidump header/30-day age; max 200 reviewed candidates, explicit preview/confirmation, no automatic or scheduled path, shared maintenance enumeration and same-handle deletion with native identity evidence, refuse incomplete or stale preview. Two real filesystem fixtures. No imported third-party rule/code or license assumptions; format research https://docs.bleachbit.org/cml/cleanerml/ and https://github.com/MoscaDotTo/Winapp2, external safe subset and SQLite/Xbox still open. B11 0→1 based on concrete source, CI pending. 118/184 =64.1% implementation, FINAL 51.3%, 27 complete/64 partial/1 absent, zero final gates. EL/EN UI, physical allocated space and native click-through remain.

- 2026-12-01 — B11 [46579310087](https://github.com/gs-applabs/GearWin/actions/runs/46579310087) SUCCESS 399/399, including both optional diagnostics filesystem fixtures. B10 found obsolete PowerToolsCards duplicate UI still calling rejected legacy DeleteAsync; removed card, static duplicate results, click handlers and obsolete section from TabLayout. Sole Storage card now carries Advanced_DuplicateFinder title. G02 Quick Find brings unique translated binding-key anchor into view after layout without executing controls, checks current host/page, fails to page-only for missing/ambiguous anchor. Six layout/anchor tests added and CI routing explicit. Still need skin/settings/transfer anchor coverage, native scroll verification and safe duplicate recycling. No score change, 118/184=64.1% development, 51.3% FINAL. New CI pending.

- 2026-12-01 — G02 [46579838615](https://github.com/gs-applabs/GearWin/actions/runs/46579838615): 380/381 passed; sole failure Optimization_Drivers anchor because legacy card is collapsed after updater unification. Fixed by routing directly to existing ChipDrivers/ChipWindows and selecting only those view filters (no scan/install). Named anchors for 10 Transfer controls + GameSaves, settings modal Loaded scroll to existing checkbox, HeroHome health score alias and omit unavailable regular-home cards. Added 13 targeted fixtures; previous duplicate removal fixture PASS. New CI pending, no score increase. 118/184=64.1%, FINAL 51.3%; full native UI click-through and remaining anchors open.

- 2026-12-01 — C04: Git updater now checks tracked/untracked local modifications and local-ahead/upstream status before pull, disables rebase/autostash and submodule recursion, and verifies full SHA-1/SHA-256 HEAD/upstream equality after pull. Existing real repository fixture extended for dirty, ahead and no-op paths; full object ID checks added. No progress increase until focused verification; executable/config/hook trust remains open. Development 118/184 (64.1%), FINAL 51.3%.

- 2026-12-01 — A04/C04 grouped implementation: reserve user queue capacity by capping pending background requests at 8 of 32; regression tests for user priority and cancellation capacity reuse. Git discovery now has 4,000 visited-directory budget per root, counts skipped directories, signals truncation and invalid roots, and propagates cancellation during enumeration. Added focused fixtures. No new dependency or parallel engine. Prior C04 exact SHA verification still awaiting actual CI evidence. Scores unchanged until acceptance: 118/184 (64.1%), FINAL 51.3%.

- 2026-12-01 — B03: consolidated MuiCache registry backup parsing with ProtectedOperationJournal; bounded JSON, reject duplicate/unknown/null fields, trusted file owner and ACL, staged atomic publish and exact type/value readback. Missing-path checks reuse MaintenancePaths with prevalidation of all components. Added parser and ambiguous-path fixtures. No wider registry deletion enabled. Focused Windows CI still unverified; 118/184 (64.1%), FINAL 51.3%.

- 2026-12-01 — B02/B09/F02: shared MaintenancePaths cleanup now opens an exclusive native read/delete handle, checks identity, age, allowed root, protected paths, exact resolved path and uses same-handle disposition; counts only confirmed missing paths. Reuses FileShredderService native primitives without applying shredder-wide Windows directory exclusions to established cleanup roots. Read-only and hardlinked files remain intact; new fixture covers ordinary removal plus protected files. Logical bytes remain distinct from physical allocated space; ancestor races and live Windows acceptance remain open. No score increase pending CI: 118/184 (64.1%), FINAL 51.3%.

- 2026-12-01 — CI evidence reconciled: Quick Find 46581151376 394 tests PASS (Linux job also passed); Git readback 46581669226 312 PASS; core/discovery 46582416415 316 PASS; registry backup 46583042738 276 PASS; shared cleanup 46583318697 261 PASS. Targeted coverage, not final certification; Linux job skipped on other four as configured. B03 UI now inspects protected record and actual HKCU state before enabling Restore, shows target and readiness/conflict/legacy/invalid, clears stale rows on refresh, opens only the protected backup directory, refreshes after attempt. New tests pending; native registry race and click-through not certified. No work package yet promoted: 118/184 (64.1%), FINAL 51.3%.

- 2026-12-01 — B07/A09: scheduled maintenance reads fresh primary opt-in (never backup/cache), rechecks after core admission, skips unknown health inventory, returns actual partial/failure exit code to Task Scheduler, records confirmed bytes and uses one protected per-user last-result log (legacy logs preserved). Added opt-in and decision fixtures. Actual scheduler registration/readback and native acceptance remain; score unchanged 118/184 (64.1%), FINAL 51.3%.

- 2026-12-02 — C06/C08/C09/A08: driver scan cancellation reaches WUA/vendor clients and WMI enumeration (provider calls remain bounded by WMI); vendor joins shared coordinator; UI resets stale counts/cache, marks known provider failures and preserves cancel/error status. Parsed response is not evidence of full OEM coverage. Driver-store deletion uses trusted system pnputil, no arbitrary timeout/kill for mutation, and requires fresh inventory absence. Removed obsolete runner. Eight targeted fixtures. Prior Registry Restore UI 46592039249 and scheduled maintenance 46592413223 PASS. Native acceptance remains; score 118/184 (64.1%), FINAL 51.3%.

## 2026-12-02 — Stability baseline and non-redundant testing policy

User-directed temporary feature freeze. Record the current full audit once; do not treat a focused green workflow as full certification. Prior driver lifecycle CI [46820959257](https://github.com/gs-applabs/GearWin/actions/runs/46820959257) passed 327/327. The existing development workflow now runs both unfiltered desktop and migration suites on explicit dispatch, workflow changes, missing verified ancestor or unmapped/shared high-impact inputs; it also runs recovery fixtures, source inventory, dependency audit and installer build for full mode. The normal route remains impacted regression groups plus shared safety/core checks, with evidence of SHA, ancestor, changed paths and filter. Use previous successful ancestor, not a failed intermediate commit. Never count the same test across multiple runs as distinct coverage. A failed baseline is not reusable; record its failures and retry the affected scope, widening only for cross-cutting risk. Preserve the ten final gates: installer lifecycle, endurance, platform matrix, native UI/hardware and final frozen SHA remain separate evidence, not automatically passed. No final release or score increase authorized by this audit. Next: collect unfiltered TRX and classify failures, audit uncovered work packages and run remaining non-overlapping native suites. Do not start new features during stabilization.

- 2026-12-02 — Stability baseline [46821724540](https://github.com/gs-applabs/GearWin/actions/runs/46821724540), frozen application SHA `f4b3396688618681667cdb4c8d9356b56ff40027`: full desktop 1413/1413, migration 102/102, Linux recovery fixtures 32/32, total 1547/1547. Dependency audit, source inventory and installer build (7.1.0-rc.1) succeeded. Evidence: [Windows TRX/scope](https://github.com/gs-applabs/GearWin/actions/runs/46821724540/artifacts/15574969542), [source inventory](https://github.com/gs-applabs/GearWin/actions/runs/46821724540/artifacts/15576085590). Compiler warnings WFO2000 (new allocations from getters; review ownership/intent), WFO0003 (DPI manifest/configuration), CA1416 (Windows registry test platform guard), plus runner action Node20 deprecation; no automatic removal/suppression. Audit phase only, not a final release gate.
- 2026-12-02 — Native audit branch [audit/7.1.0-stability-20261202](https://github.com/gs-applabs/GearWin/tree/dfad469c445c402a9d94022f2d7412369757382d): only five workflow files changed relative to tested application SHA; no source or installer input edits. Existing installer-e2e [46823563400](https://github.com/gs-applabs/GearWin/actions/runs/46823563400) validates baseline ancestor/diff before skipping the already completed full suites, builds one setup for all six scenarios plus reusable endurance and candidate SHA256/Defender checks; [46823563426](https://github.com/gs-applabs/GearWin/actions/runs/46823563426) UI gallery; [46823563341](https://github.com/gs-applabs/GearWin/actions/runs/46823563341) Linux disposable loop tests; [46823563480](https://github.com/gs-applabs/GearWin/actions/runs/46823563480) six distro userlands. All queued at recording. Windows recovery unit suite not repeated. These runs are intermediate evidence only; separate native client/hardware, click-through and final release gates remain. No release promotion, no new features; 118/184 (64.1%), FINAL 51.3%.

- 2026-12-02 — Native audit results: installer build and fresh/from-latest scenarios on Windows Server 2022/2025 (4/4) PASS, candidate exact hash and Defender scan PASS ([46823563400](https://github.com/gs-applabs/GearWin/actions/runs/46823563400)); two in-app scenarios still running. WPF capture [46823563426](https://github.com/gs-applabs/GearWin/actions/runs/46823563426) 1/1 rendering test and gallery validation PASS (not visual review or full control click-through); Linux disposable loop [46823563341](https://github.com/gs-applabs/GearWin/actions/runs/46823563341) Ubuntu 22.04/24.04 PASS; six distro userland jobs [46823563480](https://github.com/gs-applabs/GearWin/actions/runs/46823563480) 6/6 PASS, not boot certification. Endurance job 143264372792 failed before sampling because reuse-setup mode skipped creation of gearwin-audit output directory; no application performance conclusion. Isolated retry branch `audit/7.1.0-endurance-retry-20261202` SHA 1d372c8ce9e87ce962c41337ad92d97b226d9cda creates directory unconditionally, retrieves setup from original run and verifies SHA256. Corrected an intermediate workflow literal before execution; [retry 46824567653](https://github.com/gs-applabs/GearWin/actions/runs/46824567653) queued. No repeat of full desktop/migration tests, no application changes or final gate promotion. Scores unchanged. Pending: in-app outcomes, 30-minute endurance, visual gallery review, native client/hardware and actual controls, sleep/resume, remaining security/trace/license checks. Reuse existing evidence; never rerun successful native jobs solely because endurance failed.
