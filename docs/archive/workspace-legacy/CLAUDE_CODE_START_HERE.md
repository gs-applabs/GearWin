# GearWin 7.0.0 — Παράδοση στον Claude Code

## Αρχεία της ίδιας αναθεώρησης

- **GearWin-7.0.0-Source.zip**: πλήρες tracked GitHub source, WPF/.NET 10, migration Windows/Linux, unit tests, installer Inno Setup, CI και όλα τα .md.
- **GearWin-7.0.0-Installer.zip**: εκτελέσιμο `GearWin-Setup.exe` (έκδοση 7.0.0) και αρχείο SHA-256.
- **GearWin-7.0.0-Markdown.zip**: και τα **11** Markdown του αποθετηρίου, με διατηρημένες τις διαδρομές τους.
- **PACKAGE_PROVENANCE.txt**, **SOURCE_SHA256SUMS.txt**: πληροφορίες commit και επαλήθευσης source ZIP.

**Repository:** https://github.com/gs-applabs/GearWin  
**Branch:** `release/7.0.0-validation`  
**Exact commit:** `63e6ed72ef85a7a82945a5dc05ef7742f9f5eb34`  
**Build:** https://github.com/gs-applabs/GearWin/actions/runs/45170272468  
**Installer executable SHA-256:** `eeb010ea22669c567b7ab824502aea89e62b2507288280de731ebe3546129643`

## Σειρά ανάγνωσης για Claude Code

1. Εξαγωγή του Source ZIP σε ξεχωριστό φάκελο.
2. Άνοιγμα αυτού του φακέλου στον Claude Code ως project root.
3. Ανάγνωση των `CLAUDE.md`, `docs/CLAUDE_CODE_HANDOFF_7.0.0.md`, `docs/SOURCE_PACKAGE_MANIFEST_7.0.0.md`.
4. Έπειτα ανάγνωση των `README.md`, `PROJECT_STATE.md`, `HANDOFF.md`, `ROADMAP.md`, `CHANGELOG.md`, `migration/README.md`, `docs/disk-backup-and-recovery.md`.
5. Έλεγχος του **τρέχοντος source** και όχι του `master` ή του PR #2 χωρίς σύγκριση διαφορών.
6. Εκτέλεση των `dotnet test wpf/OptimizerWpf.Tests -c Release` και `dotnet test migration/GearWin.Migration.Tests -c Release` σε Windows/.NET 10 πριν από αλλαγές.

## Περιορισμοί της 7.0.0

Το CI κατασκεύασε installer και ελέγχει εγκατάσταση/αναβάθμιση σε GitHub-hosted Windows 2022 και 2025. **Δεν υπάρχει ολοκληρωμένος εγγενής μηχανισμός κλωνοποίησης ολόκληρου δίσκου**· το σχετικό κουμπί παραπέμπει σε οδηγό Clonezilla. Η επαναφορά system image και η εκκίνηση από νέο δίσκο δεν έχουν δοκιμαστεί σε πραγματικό ή disposable boot VM. Το preflight μεταφοράς ελέγχει μεταδεδομένα/χώρο, δεν μεταφέρει αρχεία. Οι Windows/Linux λίστες εφαρμογών ενδέχεται να είναι ελλιπείς. Η υλική φθορά SSD δεν έχει μετρηθεί.

Αυτά είναι ανοικτά ζητήματα ελέγχου, όχι αποδεδειγμένα ολοκληρωμένες λειτουργίες. Δεν πρέπει ο Claude Code να θεωρήσει ένα πράσινο installer CI ισοδύναμο με πλήρες clone/restore validation.

## Ακεραιότητα αρχείων

Το `SHA256SUMS.txt` αφορά τα συνημμένα ZIP και έγγραφα. Μέσα στο Installer ZIP υπάρχει το `GearWin-Setup.exe.sha256`. Συμφωνία με το πραγματικό SHA-256 του εκτελέσιμου: **επαληθεύτηκε**.