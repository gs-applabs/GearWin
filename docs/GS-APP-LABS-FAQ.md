# GearWin — FAQ / Συχνές ερωτήσεις

**Focus / Αντικείμενο:** PC maintenance and recovery / Συντήρηση και ανάκτηση

## Where do I download it? / Πού το κατεβάζω;

[Latest stable published release](https://github.com/gs-applabs/GearWin/releases/latest). Select the official installer and matching SHA-256 file if provided. Read the requirements, limitations and upgrade notes. A hash is an integrity check, not a signature or proof of safety. Do not bypass OS warnings.

## How do I get started? / Πώς ξεκινάω;

Open **System & Tools → Tools** (Σύστημα & Εργαλεία → Εργαλεία). Directly below System Image Backup are the folder-transfer preflight and application-list export. Preflight checks selected folders; it does not copy files. Export is an inventory for planning, not automatic installation on another operating system. See [backup and recovery](disk-backup-and-recovery.md) and [migration CLI](../migration/README.md). Offline clone kit requires a separately booted Linux Live environment; an installer test is not a full restore or boot test.

## Where are the tools in the current layout? / Πού βρίσκονται τα εργαλεία;

Updates and drivers: **Updates & Apps → Update Manager**. Repair, performance, cleanup and startup: **Health & Repair**. Duplicate-file review: **Health & Repair → Cleanup**. Device information and codec checks: **System & Tools → Information**. Fonts, reports, backup and migration: **System & Tools → Tools**. The duplicate-file review is not an automatic deletion or a confirmed space-saving operation.

Ενημερώσεις και οδηγοί: **Ενημερώσεις & Εφαρμογές → Διαχειριστής ενημερώσεων**. Επισκευή, απόδοση, καθαρισμός και εκκίνηση: **Υγεία & Επισκευή**. Έλεγχος διπλοτύπων: **Υγεία & Επισκευή → Καθαρισμός**. Συσκευές και κωδικοποιητές: **Σύστημα & Εργαλεία → Πληροφορίες**. Γραμματοσειρές, αναφορές, αντίγραφα και μεταφορά: **Σύστημα & Εργαλεία → Εργαλεία**. Ο έλεγχος διπλοτύπων δεν είναι αυτόματη διαγραφή ούτε επιβεβαιωμένη απελευθέρωση χώρου.

## Does migration automatically install or overwrite everything? / Η μεταφορά εγκαθιστά ή αντικαθιστά τα πάντα;

No. Inventory and planning are separate from installation. Select the destination profile and inspect the proposed package mappings; unresolved items require review. Local Windows verification is separate from the plan. Profile staging creates a new folder instead of replacing active settings. Do not treat a successful plan as a successful installation.

Όχι. Η απογραφή και ο σχεδιασμός διαφέρουν από την εγκατάσταση. Ελέγξτε το προφίλ προορισμού και τις αντιστοιχίσεις πακέτων· οι ανεπίλυτες εγγραφές χρειάζονται έλεγχο. Η τοπική επαλήθευση Windows είναι ξεχωριστή. Η ανάκτηση πακέτου προφίλ δημιουργεί νέο φάκελο και δεν αντικαθιστά ενεργές ρυθμίσεις.

## Where is registry backup and restore? / Πού βρίσκονται τα αντίγραφα μητρώου;

Use the Registry Cleaner backup history. Protected records are checked against the current registry state; restoration must not overwrite an existing value. A conflict or invalid record is not a successful restore.

Στο ιστορικό αντιγράφων του Καθαριστή Μητρώου. Οι προστατευμένες εγγραφές ελέγχονται έναντι της τρέχουσας κατάστασης και η επαναφορά δεν αντικαθιστά υπάρχουσα τιμή. Σύγκρουση ή άκυρη εγγραφή δεν σημαίνει επιτυχή επαναφορά.

## Are scheduled actions automatic? / Οι προγραμματισμένες εργασίες γίνονται αυτόματα;

Optional scheduled maintenance and updates can run after explicit opt-in. Review the corresponding settings and actual results; a notification or a launched updater is not proof of success.

Η προαιρετική προγραμματισμένη συντήρηση και οι ενημερώσεις μπορούν να εκτελεστούν μετά από ενεργοποίηση. Ελέγξτε τις αντίστοιχες ρυθμίσεις και τα πραγματικά αποτελέσματα.

## Can I undo a change? / Μπορώ να αναιρέσω μια αλλαγή;

Many changes record the earlier state: Windows settings switches, power modes, DNS servers (not static IP addresses), firewall policy before an import or reset, editor settings and driver exports. Recovery of game saves extracts the archive into a new folder and offers to copy back only the files that are missing; existing saves are never replaced. Not every action can be undone, so read the confirmation first.

Πολλές αλλαγές καταγράφουν την προηγούμενη κατάσταση: διακόπτες ρυθμίσεων Windows, λειτουργίες ενέργειας, διακομιστές DNS (όχι στατικές διευθύνσεις IP), πολιτική τείχους προστασίας πριν από εισαγωγή ή επαναφορά, ρυθμίσεις επεξεργαστή κώδικα και αντίγραφα οδηγών. Η ανάκτηση αποθηκεύσεων παιχνιδιών εξάγει σε νέο φάκελο και προτείνει αντιγραφή μόνο των αρχείων που λείπουν· οι υπάρχουσες αποθηκεύσεις δεν αντικαθίστανται. Δεν αναιρούνται όλες οι ενέργειες, γι' αυτό διαβάστε πρώτα την επιβεβαίωση.

## Why does GearWin not update some packages? / Γιατί το GearWin δεν ενημερώνει ορισμένα πακέτα;

GearWin runs as administrator. For npm, pnpm, Cargo, .NET global tools, some PowerShell modules and project dependencies it cannot prove the source or scope, so it shows the command for you to run in a normal terminal.

Το GearWin τρέχει ως διαχειριστής. Για πακέτα npm, pnpm, Cargo, καθολικά εργαλεία .NET, ορισμένα PowerShell modules και εξαρτήσεις έργων δεν μπορεί να αποδείξει πηγή ή εμβέλεια, οπότε δείχνει την εντολή για να την τρέξετε σε κανονικό τερματικό.

## What are the limitations? / Ποιοι είναι οι περιορισμοί;

Before system repair, backup or cloning, read the operation-specific warnings and verify your recovery path. / Πριν από επισκευή, backup ή κλωνοποίηση διάβασε τις προειδοποιήσεις και έλεγξε τη δυνατότητα ανάκτησης.

## Where do I find screenshots? / Πού βρίσκω εικόνες;

[Actual Windows CI screenshot gallery](product-snapshots/README.md). Some views use demonstration data. Visual tests are not full functional acceptance tests.

## Can I report a bug or suggest a feature? / Μπορώ να αναφέρω σφάλμα ή να προτείνω δυνατότητα;

[Open an issue](https://github.com/gs-applabs/GearWin/issues/new/choose). Include your app and Windows versions and steps to reproduce. Redact personal data, credentials and confidential files.

## What is planned? / Τι σχεδιάζεται;

Physical hardware recovery and migration acceptance testing; clearer guidance for risky operations.

This is a non-binding direction, not a promised release date. / Ενδεικτική κατεύθυνση, χωρίς δεσμευτική ημερομηνία.

## Which multimedia application is in the current suite? / Ποια εφαρμογή πολυμέσων υπάρχει στη σημερινή σουίτα;

GearWin checks codec registration and opens Windows diagnostics/settings. It does not convert files. The current suite catalogue includes Opsis Media Suite; legacy entries in historical changelogs are not current recommendations. Unknown codec registration is not proof of absence.

Το GearWin ελέγχει την καταχώριση κωδικοποιητών και ανοίγει διαγνωστικά/ρυθμίσεις Windows. Δεν μετατρέπει αρχεία. Ο σημερινός κατάλογος περιλαμβάνει το Opsis Media Suite· οι παλαιές εγγραφές του ιστορικού δεν είναι σημερινές προτάσεις. Άγνωστη καταχώριση δεν σημαίνει απουσία.
