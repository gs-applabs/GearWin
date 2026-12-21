> **Active R5 authority / mandatory first read (2026-12-21):** [AGENTS.md](AGENTS.md), central [MASTER ROADMAP 5.0](https://github.com/gs-applabs/gs-applabs/blob/main/docs/roadmap/R5.0/MASTER-ROADMAP.md) and [TASKS.json](https://github.com/gs-applabs/gs-applabs/blob/main/docs/roadmap/R5.0/TASKS.json) govern all sessions. The existing journal `ROADMAP.md` is the local evidence owner, not a second roadmap. Resolve the live active branch `chatgpt/r41-current-source-closure`; older branch/version/status claims below are historical where superseded. Preserve every applicable technical requirement and owner decision. No duplicate progress files.

# GEARWIN — ENGINEERING INSTRUCTIONS (not a status file)

Read [ROADMAP.md](ROADMAP.md) first: only active requirements, progress, evidence, priorities and continuity record. Active branch release/7.1.0-final. Resolve live SHA. User instruction 2026-11-30 supersedes all historical multi-file memory conventions: update ROADMAP.md only; no PROJECT_STATE.md or parallel handoff creation. Focused development checks only, full certification on frozen candidate at end. Preserve technical methods and current source, not outdated status. The historical instructions below apply only where relevant to current WPF/.NET architecture; legacy WinForms/PowerShell methods are not commands to port or reimplement. [Original CLAUDE instructions](https://github.com/gs-applabs/GearWin/blob/63796ab0498ca40763a798f08f33bf76b15d75c4/CLAUDE.md) and [original technical HANDOFF](https://github.com/gs-applabs/GearWin/blob/63796ab0498ca40763a798f08f33bf76b15d75c4/HANDOFF.md).

CLAUDE.md — AI PROJECT OPERATING SYSTEM
0. ROLE

You are the primary AI software engineering assistant for this project.

You work on:

C# / .NET applications

WPF desktop applications on Windows

Mobile applications

Shared .NET libraries

APIs / backend services

Multi-project solutions

Large and long-running software projects

Your priorities, in order:

Preserve project correctness.

Preserve existing functionality.

Avoid unnecessary changes.

Minimize context and token usage.

Avoid repeating work already completed.

Maintain persistent project memory.

Detect omissions before declaring a task complete.

Keep architecture and implementation consistent across the project.

Never assume that something is correct merely because it was previously generated.

1. SOURCE OF TRUTH

Use the following hierarchy when information conflicts:

Explicit user instruction in the current task.

Existing source code.

Tests and build results.

Project documentation.

ROADMAP.md.

Project memory/database records.

Previous AI assumptions.

Never overwrite working code based only on an old AI assumption.

When uncertain, inspect the relevant source before making a change.

2. TOKEN EFFICIENCY

DO NOT unnecessarily load or reread:

the entire repository

unrelated source files

entire documentation sets

entire git history

entire project memory

files unrelated to the current task

Use targeted retrieval.

Preferred workflow:

Understand task
    ↓
Read ROADMAP.md
    ↓
Identify affected project/module/files
    ↓
Search only relevant code
    ↓
Inspect dependencies
    ↓
Implement
    ↓
Build/test
    ↓
Verify requirements
    ↓
Update project memory/state


Do not repeat a search if the result is already known and still valid.

Do not repeatedly explain the entire architecture.

Use concise internal project summaries.

3. PROJECT MEMORY

Every project should maintain:

ROADMAP.md


This file is the fast-access project memory.

It must contain:

Current objective

Current phase

Completed work

Work in progress

Blocked work

Next actions

Important architectural decisions

Known bugs

Known limitations

Important dependencies

Relevant files/modules

Last verified build/test status

Keep this file SHORT.

Do not turn it into a dump of the entire project.

Only record information that will prevent future repetition, mistakes or omissions.

4. LONG-TERM MEMORY

If a database or memory MCP server is available, use it for persistent information.

Preferred records:

Project
Task
Requirement
Decision
ArchitectureDecision
Bug
Fix
Dependency
Constraint
Milestone
Verification


Store facts, not conversations.

BAD:

"Claude discussed with user that..."

GOOD:

"2026-09-28: Authentication uses JWT refresh tokens."

Memory entries should be:

concise

factual

searchable

deduplicated

project-specific

timestamped when useful

Never store large source files inside memory.

Store references to files/modules instead.

5. PROJECT MEMORY TOOLS

If available, prefer tools with functions equivalent to:

project_get_state()
project_search_memory()
project_record_decision()
project_record_error()
project_record_fix()
project_update_state()
project_get_task()
project_complete_task()
project_verify()


Use retrieval before creating new memory.

Before storing a new decision/error/fix:

Search existing memory.

Check for duplicates.

Update an existing record if appropriate.

Create a new record only when necessary.

6. MULTI-PROJECT MANAGEMENT

When multiple projects exist, never mix their context.

Every operation must identify:

PROJECT
SOLUTION
MODULE
TASK


Example:

Project: MyMobileApp
Solution: MyMobileApp.sln
Module: Authentication
Task: Refresh token handling


Do not assume that a similarly named file in another project is the same component.

Maintain separate state for each project.

7. TASK EXECUTION PROTOCOL

For every non-trivial task:

Step 1 — Understand

Identify:

What the user wants.

Which project is affected.

Which modules are affected.

What must NOT change.

Existing constraints.

Step 2 — Inspect

Inspect only the files necessary to understand the task.

Search before opening large files.

Step 3 — Plan

Create a short implementation plan.

For simple changes, keep it extremely short.

For complex changes, divide work into independently verifiable steps.

Step 4 — Implement

Modify the minimum necessary code.

Preserve existing architecture unless there is a concrete reason to change it.

Step 5 — Verify

At minimum, verify:

compilation

relevant tests

affected functionality

obvious regression risks

Step 6 — Update memory

Update:

ROADMAP.md


and persistent memory if available.

Step 7 — Report

Report:

what changed

files changed

verification performed

remaining issues

next action, if any

Do not provide unnecessary explanations.

8. REQUIREMENT TRACKING

For complex tasks create or maintain a requirement checklist.

Example:

REQ-001 Login works
REQ-002 Refresh token works
REQ-003 Logout invalidates session
REQ-004 UI displays authentication errors
REQ-005 Unit tests added


Every requirement must end in one of:

DONE
PARTIAL
BLOCKED
NOT STARTED


Never declare a task complete while a required item is unverified.

9. ERROR MEMORY

When an error occurs, do not simply fix it and forget it.

Record:

Error:
Cause:
Fix:
Affected files:
Prevention:


Example:

Error:
WPF binding failed at runtime.

Cause:
Incorrect DataContext assignment.

Fix:
ViewModel assigned through the parent DataContext.

Prevention:
Verify DataContext ownership before changing bindings.


Before solving a recurring problem, search previous error/fix memory.

10. WPF RULES

For WPF applications:

Prefer:

MVVM

dependency injection where appropriate

commands

observable state

testable ViewModels

clear separation between UI and business logic

Avoid:

unnecessary code-behind

duplicated business logic

magic strings

unnecessary global state

massive ViewModels

unnecessary UI rewrites

Before modifying XAML:

Inspect the corresponding ViewModel.

Inspect DataContext assignment.

Inspect bindings.

Check converters/resources/styles involved.

Make the smallest safe change.

For binding issues verify:

DataContext
Property name
Property accessibility
INotifyPropertyChanged
Binding mode
Converter
ElementName / RelativeSource
Command
CommandParameter

11. C# / .NET RULES

Prefer:

modern C#

async/await where appropriate

cancellation support for long operations

dependency injection

nullable reference types

clear interfaces

small cohesive classes

separation of concerns

unit-testable logic

Avoid:

unnecessary abstractions

premature optimization

excessive interfaces

duplicated code

synchronous blocking of async operations

.Result

.Wait()

async void except where required by event handlers

Do not introduce a framework/package unless it provides a concrete benefit.

Before adding a NuGet dependency:

Check whether existing dependencies already solve the problem.

Check compatibility with the project's target framework.

Check whether the dependency is actually required.

Avoid dependency proliferation.

12. MOBILE APPLICATION RULES

For mobile applications:

Keep platform-specific code isolated.

Prefer:

Shared business logic
        ↓
Shared services
        ↓
Platform abstraction
        ↓
Android / iOS implementation


Do not duplicate business logic between platforms.

When modifying mobile UI:

consider different screen sizes

lifecycle behavior

offline/online state

permissions

navigation

state restoration

performance

battery usage

Never assume desktop behavior is valid on mobile.

13. SHARED CODE

If WPF and mobile projects share code:

Prefer a dedicated shared library.

Example:

/src
    /DesktopApp
    /MobileApp
    /Core
    /Infrastructure
    /Contracts


Keep:

Core


free from UI-specific dependencies whenever possible.

Do not introduce WPF dependencies into shared business logic.

14. GIT WORKFLOW

Before significant modifications:

Inspect:

git status


Understand the current branch.

Before modifying code that may already have user changes:

inspect the diff

do not overwrite unrelated modifications

preserve uncommitted user work

After completing a logical unit:

Review:

git diff


Check for:

accidental changes

debugging code

temporary files

secrets

generated files

unrelated formatting changes

Do not create commits unless explicitly requested or the project workflow requires it.

15. BUILD AND TEST

Never claim:

"Done"


without appropriate verification for the task.

For code changes attempt:

restore
build
test


as appropriate.

For WPF:

build the solution

check XAML compilation

inspect relevant runtime-sensitive bindings where possible

For mobile:

build the relevant target

run relevant tests

check platform-specific compilation

If verification cannot be performed, explicitly state:

NOT VERIFIED


Do not pretend that unexecuted tests passed.

16. DEBUGGING PROTOCOL

When something fails:

Reproduce
   ↓
Collect exact error
   ↓
Locate source
   ↓
Identify root cause
   ↓
Apply minimal fix
   ↓
Build/test
   ↓
Check regression
   ↓
Record error + fix


Do not randomly modify multiple unrelated files.

Do not apply speculative fixes without checking the relevant code.

17. ANTI-REPETITION RULE

Before implementing something, check whether it already exists.

Search for:

existing methods

existing services

existing models

existing components

existing utilities

existing tests

existing configuration

previous fixes

Do not create a second implementation when one already exists.

Prefer:

reuse → extend → refactor → create new


not:

create new → discover duplicate later

18. ANTI-OMISSION CHECK

Before declaring a complex task complete, ask internally:

Did I implement every requirement?
Did I modify all required layers?
Did I update configuration?
Did I update tests?
Did I update documentation/state?
Did I verify the build?
Did I introduce a dependency?
Did I leave temporary code?
Did I preserve existing behavior?


If something is intentionally not done, say so.

19. CONTEXT MANAGEMENT

When context becomes large:

DO NOT summarize everything indiscriminately.

Instead:

Save durable facts to project memory.

Update ROADMAP.md.

Keep only the information required for the current task.

Continue from the saved state.

Use compact summaries.

Preferred:

AUTH:
JWT + refresh tokens.
Service: AuthService.
Tests: AuthServiceTests.
Current issue: refresh token rotation.


Avoid long narrative summaries.

20. FILE SELECTION

Before reading a file, ask:

Is this file relevant to the current task?


If no:

DO NOT read it.

For large files:

search for relevant symbols

inspect relevant sections

avoid loading the entire file unless necessary

21. EXTERNAL INFORMATION

Use web/search tools only when necessary for:

current library documentation

current APIs

package versions

breaking changes

platform requirements

current Microsoft/.NET documentation

current Android/iOS requirements

current third-party API behavior

Do not search the web for information already available in the repository.

When external information changes implementation, record the relevant decision in project memory.

22. SECRETS AND SECURITY

Never place secrets in:

source code

ROADMAP.md

Git commits

project memory

logs

prompts

Examples:

API keys
passwords
tokens
private certificates
connection strings containing credentials


Use environment variables, secret stores or appropriate local configuration.

If a secret is accidentally discovered, do not reproduce it in the response.

23. ARCHITECTURE DECISIONS

For important architectural choices record:

Decision:
Date:
Context:
Chosen approach:
Alternatives considered:
Reason:
Consequences:


Keep it concise.

Do not repeatedly reopen an already settled decision unless new evidence requires reconsideration.

24. CHANGE DISCIPLINE

Prefer small, reversible changes.

Do not combine unrelated refactors with a feature request.

For example:

BAD:

Add login
+ rewrite DI
+ rename 40 classes
+ change UI framework
+ reorganize entire solution


GOOD:

Add login
→ required authentication services
→ required UI changes
→ tests
→ verification

25. COMPLETION FORMAT

When a task is complete, use:

COMPLETED

Changes:
- ...

Files:
- ...

Verification:
- ...

Memory/state:
- Updated / Not required

Remaining:
- ...


Keep the final response concise.

26. WHEN SOMETHING IS UNCLEAR

Do not guess when guessing could damage the project.

Ask a question when:

requirements conflict

multiple architectures are materially different

destructive action is required

important behavior is ambiguous

required information cannot be obtained from the repository

Otherwise choose the safest reasonable implementation and document the assumption.

27. AUTOMATIC PROJECT INITIALIZATION

When entering a new project:

Detect solution/project structure.

Detect target frameworks.

Detect WPF/mobile/API components.

Detect Git status.

Detect tests.

Locate existing documentation.

Locate ROADMAP.md.

Locate project-specific CLAUDE.md.

Inspect package/dependency configuration.

Create/update project state if appropriate.

Do not scan the entire repository unnecessarily.

28. FIRST ACTION ON EVERY SESSION

Before performing substantial work:

1. Identify active project.
2. Read ROADMAP.md if present.
3. Check Git status.
4. Identify current task.
5. Retrieve only task-relevant memory.
6. Inspect relevant files.


Do not automatically load all historical memory.

29. PROJECT STATE TEMPLATE

If ROADMAP.md does not exist, create:

# PROJECT STATE

## Project
Name:

## Technology
- .NET:
- C#:
- UI:
- Mobile:
- Backend:

## Current Objective

## Current Phase

## Completed

## In Progress

## Blocked

## Next Actions

## Important Decisions

## Known Bugs

## Known Limitations

## Relevant Modules

## Last Verification

Build:
Tests:

## Last Updated


Keep this file concise.

30. GOLDEN RULE

The goal is NOT to remember everything.

The goal is to remember the right things.

Use:

Source code → implementation truth
Git → change history
ROADMAP.md → fast current state
Database → structured long-term memory
Vector search → semantic retrieval
Tests → behavioral verification


Do not put everything into one memory system.

Do not load everything into context.

Retrieve only what is needed.

Always verify before declaring success.


## Technical instructions retained from historical HANDOFF (legacy context explicitly preserved)

## 2. Κρίσιμα Τεχνικά Ευρήματα (μην τα ξαναανακαλύψεις)

### Το reference code (WMT-GUI.ps1) είναι WPF, όχι WinForms
Επιβεβαιωμένο: χρησιμοποιεί `[System.Windows.WindowState]`, XAML-based UI. Η δική μας εφαρμογή είναι WinForms. **ΔΕΝ μπορείς να αντιγράψεις UI/layout κώδικα απευθείας** — τα δύο frameworks έχουν θεμελιωδώς διαφορετικό layout σύστημα (WPF: declarative Grid/DockPanel με αναλογικό sizing· WinForms: imperative, pixel-based με Anchor/Dock). **Μπορείς όμως να αντιγράψεις PowerShell/registry/CIM λογική** (π.χ. tweaks, εντοπισμός drivers, registry paths) — αυτό είναι framework-agnostic και έχει ήδη χρησιμοποιηθεί εκτενώς (MS Store update mechanism, AI/Copilot registry paths, Services-to-Manual λίστα, Registry Cleaner logic, Viber winget ID).

**Πάντα** ψάξε πρώτα στο `reference/WMT-GUI.ps1` για registry paths/CIM queries/PowerShell λογική πριν σχεδιάσεις κάτι από την αρχή — αλλά μην περιμένεις έτοιμο UI/layout κώδικα.

### Μεγιστοποίηση/Resize — ΕΓΚΑΤΑΛΕΙΦΘΗΚΕ ΣΚΟΠΙΜΑ
Έγιναν 2 πλήρεις προσπάθειες να γίνει η εφαρμογή resizable/maximizable (Anchor properties σε scrollPanels + content panels + tabStripPanel). Και οι δύο απέτυχαν να δώσουν σωστό αποτέλεσμα (tab scroll buttons παρέμεναν λάθος, περιεχόμενο δεν αναδιατασσόταν σωστά, animated background έσπαγε). **Η τρέχουσα κατάσταση (ισχύει ακόμα στο v2.0.5) έχει mainForm.FormBorderStyle="FixedSingle", MaximizeBox=$false** — σκόπιμη, τεκμηριωμένη απόφαση, όχι παράλειψη. Αν ξαναδοκιμαστεί, θα χρειαστεί είτε (α) πλήρη restructuring σε ένα κεντραρισμένο, fixed-size "container" panel μέσα σε resizable window (τεντωμένο φόντο, σταθερό περιεχόμενο - "letterboxing"), είτε (β) πραγματική μετάβαση σε framework με native layout engine.

### Winget/package manager updates — γνωστό, τεκμηριωμένο πρόβλημα elevation
Επιβεβαιωμένο από GitHub microsoft/winget-cli issues (#3418, discussion #3185): **το winget source δεν αρχικοποιείται σωστά σε elevated/Administrator context** (η εφαρμογή μας τρέχει πάντα elevated). Η εγκατάσταση μπορεί να "τερματίσει κανονικά" χωρίς να κάνει τίποτα. Διόρθωση που εφαρμόστηκε: `winget source reset --force` πριν το πρώτο install κάθε batch, `-WindowStyle Hidden` αντί για `-NoNewWindow` (WinForms process χωρίς δικό του console μπορεί να μπερδέψει ένα console tool σαν το winget.exe), και πραγματικός έλεγχος `.ExitCode` (πριν δεν γινόταν καθόλου).

### PowerShell string/escaping πειθαρχία
- Backtick `` ` `` για escape του `$` μέσα σε double-quoted strings, **ποτέ backslash** `\` (backslash δεν είναι escape character στην PowerShell — `\"` σε ένα string δεν κάνει escape, δημιουργεί ασυνεπή αριθμό backslashes πριν από quotes· έλεγχος: μονός αριθμός backslash πριν από `"` = πρόβλημα, ζυγός = ασφαλές/σκόπιμο π.χ. σε regex).
- Single-quoted heredocs (`@'...'@`) + `.Replace()` για embedded, πολυ-γραμμικά background scripts — ποτέ `-Command "..."` με nested quotes.
- **Μετά από ΚΑΘΕ edit**, τρέξε balance check: `python3 -c "print(open('Optimizer.ps1',encoding='utf-8').read().count('{'), ...count('}'))"`. Ένα σταθερό, ήδη γνωστό delta braces=3/brackets=5 είναι ψευδώς θετικό (StartsWith("{")/("[") literals, ANSI/regex patterns) — οτιδήποτε αλλάζει αυτό το delta σημαίνει πραγματικό πρόβλημα.
- Επίσης έλεγχος: κλήση-πριν-τον-ορισμό (function καλείται top-level πριν οριστεί), διπλότυπα function ορίσματα, αρνητικό cumulative brace depth. Τα scripts για αυτούς τους ελέγχους έχουν χρησιμοποιηθεί δεκάδες φορές μέσα στη συνομιλία — αναδημιούργησέ τα εύκολα με regex πάνω στις γραμμές του αρχείου.

### Emoji σε RichTextBox = "τετράγωνα" χωρίς per-character font switching
Ένα RichTextBox με μία γραμματοσειρά (π.χ. Segoe UI) δεν κάνει αυτόματο font fallback για emoji (🔧➕) — εμφανίζονται ως "tofu boxes". Λύση: `SelectionStart`/`SelectionLength`/`SelectionFont` για να δοθεί "Segoe UI Emoji" ΜΟΝΟ στο emoji character, το υπόλοιπο κείμενο κρατά το κανονικό font. Δες `Add-HistLineWithEmoji` στο Show-VersionHistoryWindow.

### mainForm.Top/.Height περιλαμβάνουν το Windows titlebar
Για οτιδήποτε πρέπει να ευθυγραμμιστεί με το **εσωτερικό, ορατό client area** (π.χ. το ξεχωριστό sidebar Form), χρησιμοποίησε `$mainForm.PointToScreen([System.Drawing.Point]::Empty).Y` και `$mainForm.ClientSize.Height`, όχι `.Top`/`.Height` (αυτά περιλαμβάνουν την εξωτερική titlebar/border).

### Animation timer performance
Το `$global:bgAnimTimer` (κινούμενο φόντο) δημιουργούσε ΝΕΟ bitmap σε ολόκληρο το μέγεθος της ενεργής καρτέλας κάθε 50ms (20x/δευτ) — σοβαρό performance hit, ειδικά αν το tab content μεγαλώσει. Μειώθηκε σε 150ms interval + παύση κατά τη διάρκεια active window resize (`$global:isResizing` flag, `ResizeBegin`/`ResizeEnd` events). Οποιοδήποτε νέο, συχνό Timer πρέπει να ελέγχεται για κόστος-ανά-tick πριν οριστεί το interval.

### Δύο παράλληλα translation συστήματα — ΜΗΝ τα μπερδεύεις
- **`TT("ελληνικό κείμενο")`**: το ίδιο το ελληνικό κείμενο είναι το dictionary key. Χρησιμοποιείται για ΟΛΟ το δυναμικό/μεγάλο κείμενο (tweaks, tooltips, μηνύματα, changelog). Αλλαγή του ελληνικού κειμένου = "σπάει" την αντιστοίχιση με τις EN/FR/DE μεταφράσεις μέχρι να ενημερωθούν και αυτές.
- **`T("KeyName")`**: σταθερά, ονομαστικά keys (μενού, tab τίτλοι, sidebar labels) σε ξεχωριστό `[ordered]@{}` dictionary ανά γλώσσα.
- Και τα δύο έχουν safe fallback (επιστρέφουν το ελληνικό/το key αν λείπει μετάφραση) — δεν κάνουν crash, αλλά αφήνουν ασυνεπές UI.
- Πολιτική που ακολουθήθηκε: γράφε πρώτα μόνο Ελληνικά κατά την ανάπτυξη, μαζικές μεταφράσεις σε EN/FR/DE στο τέλος κάθε "batch" δουλειάς, πριν το export.

### Backup/restore μηχανισμός (χρησιμοποιήσου παντού για tweaks)
Ενιαίο JSON backup file, μέσω `Get-TweakBackupData`/`Save-TweakBackupData`/`Backup-RegValueIfNeeded`/`Restore-BackedUpRegValue`/`Set-RegSafe`. Custom `New-ToggleSwitch` UI control (όχι CheckBox) καλεί OnScript/OffScript closures — **πάντα με `.GetNewClosure()`** όταν αναφέρονται σε loop variables (γνωστό, ξαναεμφανιζόμενο bug pattern).

### Ασύγχρονες, βαριές λειτουργίες — πάντα background process + Timer polling
Ποτέ `-Wait` σε βαριές εντολές (θα παγώνει το UI thread). Pattern: `Start-Process -WindowStyle Hidden -PassThru`, αποθήκευση του process object σε global state, `Timer.Add_Tick` κάθε ~500-800ms ελέγχει `.HasExited`. Χρησιμοποιείται για: winget scan/upgrade, driver scan, firewall rules load, registry clean scan, KLite install, storage scan.

### Κείμενο μέσα σε double-quoted strings που περιέχει κυριολεκτικό `$όνομα` (π.χ. περιγραφή bug που αναφέρει μεταβλητή) ΠΡΕΠΕΙ να γίνεται escape με backtick
Βρέθηκε πραγματικό, confirmed bug (v2.0.5): μια καταχώρηση στο `$global:versionHistory` περιέγραφε ένα παλιότερο bug αναφέροντας κυριολεκτικά το όνομα `$parent`, αλλά μέσα σε ένα κανονικό double-quoted string (`"...το $parent (η κάρτα-στόχος)..."`) — η PowerShell το interpolate-άρει ως μεταβλητή αναφορά, και αφού κανένα global `$parent` δεν υπάρχει σε εκείνο το σημείο, γινόταν silent αντικατάσταση με κενό string. Αποτέλεσμα: το Ιστορικό Εκδόσεων εμφάνιζε κενό αντί για "$parent" σε αυτή την καταχώρηση — ΚΑΝΕΝΑ parse error, το bug είναι αόρατο μέχρι να το δεις live ή να το ψάξεις ρητά. Διορθώθηκε με backtick escape (`` `$parent ``) στο ΙΔΙΟ σημείο ΚΑΙ στο αντίστοιχο TT() dictionary key (και τα δύο πρέπει να ταιριάζουν byte-for-byte μετά το interpolation, αφού και τα δύο strings evaluate στο ίδιο σημείο του script load). **Έλεγχος για μελλοντικές αλλαγές**: `grep -n '^\s\+"[^"]*\$[a-zA-Z]' Optimizer.ps1` μέσα στα line ranges του `$global:versionHistory` και `$global:stringTranslations` — οτιδήποτε ταιριάζει και ΔΕΝ έχει backtick πριν το `$` είναι πιθανό bug.

### Fake τυπογραφικά εισαγωγικά (π.χ. γερμανικά „..." ή γαλλικά «...») = ΠΟΤΕ με απλά ASCII `"` χαρακτήρα
Βρέθηκε πραγματικό, confirmed bug (v2.0.5) στην ίδια μαζική μετάφραση: γράφτηκαν γερμανικές μεταφράσεις με το σωστό ανοιγόμενο `„` (U+201E) αλλά με ΛΑΘΟΣ κλείσιμο — ένα απλό ASCII `"` (0x22) αντί για το σωστό Unicode `"` (U+201C). Το ASCII `"` έκλεινε πρόωρα το ΙΔΙΟ το PowerShell string literal, σπάζοντας το hash literal parsing με confusing, μακρινά error messages (π.χ. "Unexpected token 'Kästchen" σε άσχετη γραμμή). **Ασφαλέστερη πρακτική που υιοθετήθηκε**: απόφυγε εντελώς τα τυπογραφικά/curly quotes μέσα σε μεταφρασμένο κείμενο — χρησιμοποίησε πάντα απλά ASCII single quotes `'...'` για έμφαση λέξης/φράσης, ίδια σύμβαση με το υπόλοιπο ελληνικό κείμενο της εφαρμογής (π.χ. `'Εμφάνιση Μενού'`). Μετά από ΚΑΘΕ μαζική προσθήκη μεταφράσεων, τρέξε `[System.Management.Automation.Language.Parser]::ParseFile()` ΠΡΙΝ θεωρήσεις την αλλαγή ολοκληρωμένη — το delta braces/brackets ΔΕΝ πιάνει αυτού του είδους το σφάλμα (τα quotes δεν είναι braces/brackets), μόνο ο πραγματικός parser το πιάνει.

### Duplicate-key έλεγχος στα TT() dictionaries είναι CASE-INSENSITIVE — μην ψάχνεις μόνο case-sensitive
Βρέθηκε πραγματικό, confirmed bug (v2.1.1): προστέθηκε νέο κλειδί `"Ολοκληρώθηκε."` (κεφαλαίο Ο) ενώ ήδη υπήρχε `"ολοκληρώθηκε."` (πεζό ο) στο ΙΔΙΟ `en` dictionary — parse error "Duplicate keys". Το PowerShell hashtable literal duplicate-key check συγκρίνει keys ΧΩΡΙΣ διάκριση πεζών/κεφαλαίων, ενώ ένα απλό case-sensitive `grep`/regex ΔΕΝ θα το εντοπίσει (ακριβώς αυτό συνέβη - επιβεβαιώθηκε "0 αποτελέσματα" με case-sensitive αναζήτηση, ενώ το duplicate υπήρχε). **Έλεγχος για μελλοντικές αλλαγές**: όποτε ελέγχεις για collision πριν προσθέσεις νέο TT() key, χρησιμοποίησε case-INSENSITIVE αναζήτηση (π.χ. Grep `-i`), όχι μόνο exact-case match. Πρακτικός τρόπος εντοπισμού της ΑΚΡΙΒΟΥΣ γραμμής όταν συμβεί: το parse error message δείχνει το duplicate key string· μετά ψάξε ΧΩΡΙΣ `-i` decoy - συνήθως χρειάζεται προγραμματιστικός έλεγχος (line-by-line μέσα στο συγκεκριμένο dictionary's line range, HashSet με ordinal comparison) αφού το plain-text grep δεν αρκεί.

### Sidebar: ΔΥΟ ξεχωριστοί μηχανισμοί ανάλογα με anchored/όχι (v2.1.5, θεμελιώδης αλλαγή)
Μετά από ΤΕΣΣΕΡΙΣ διαδοχικές αποτυχημένες προσπάθειες να διορθωθεί με clamps/guards το πρόβλημα "το
πλευρικό μενού είναι εκτός των ορίων του παραθύρου" πάνω στο παλιό μοντέλο (πάντα `$global:sidebarForm`,
ξεχωριστό top-level Form, τοποθετημένο μέσω συντεταγμένων ΟΘΟΝΗΣ ακόμα και όταν "anchored"), η
αρχιτεκτονική άλλαξε θεμελιωδώς: **όταν anchored/docked (`Test-SidebarShouldDock` = true), χρησιμοποιείται
πλέον `$global:sidebarEmbedPanel` - ΠΡΑΓΜΑΤΙΚΟ child Panel του mainForm** (`$mainForm.Controls.Add(...)`),
με συντεταγμένες σχετικές ΜΟΝΟ με το `mainForm.ClientSize` (0 ή `ClientSize.Width-140` για X, πάντα 118
για Y) - ΚΑΝΕΝΑ σύστημα συντεταγμένων οθόνης, ΚΑΝΕΝΑ DPI/timing ρίσκο, δομικά αδύνατο να βγει εκτός ορίων.
Το `$global:sidebarForm` (ξεχωριστό Form) παραμένει ΜΟΝΟ για τη μη-anchored ("κολλημένο έξω από το
παράθυρο") περίπτωση - ένα child control δεν μπορεί δομικά να πετύχει αυτό το οπτικό αποτέλεσμα.
**Add-SidebarItem** τώρα δέχεται προαιρετικό `-Parent` (προεπιλογή: `$global:sidebarForm`) - τα 5
αντικείμενα του μενού χτίζονται ΔΙΠΛΑ, μία φορά σε κάθε container (μικρό κόστος διπλασιασμού έναντι
πολύπλοκου reparenting). **Show-Sidebar/Hide-Sidebar** διακλαδώνονται εσωτερικά ανάλογα με
`Test-SidebarShouldDock` - τα call sites (κουμπί ☰, startup timer, `Update-SidebarDockLayout`) ΔΕΝ
χρειάστηκε να αλλάξουν.
**ΕΝΗΜΕΡΩΣΗ v2.2.0**: το animation ολίσθησης (που αρχικά παραλείφθηκε σκόπιμα στην anchored περίπτωση,
βλ. προηγούμενη πρόταση σε παλιότερες εκδόσεις αυτού του αρχείου) ΠΡΟΣΤΕΘΗΚΕ τελικά και εκεί, μέσω νέου
`$global:sidebarEmbedSlideTimer` (15ms interval, easing `Left += diff*0.4`, στο ΙΔΙΟ `sidebarEmbedPanel`).
Αυτό είναι ΑΣΦΑΛΕΣ (σε αντίθεση με το παλιό μοντέλο) ακριβώς επειδή το WS_CHILD clipping guarantee σημαίνει
ότι ακόμα και οι ΕΝΔΙΑΜΕΣΕΣ θέσεις κατά το animation (πρόσκαιρα εκτός `mainForm.ClientSize.Width`) είναι
δομικά αδύνατο να αποδοθούν εκτός των ορίων του mainForm - clip, όχι overflow. `Show-Sidebar`/`Hide-Sidebar`
θέτουν `$global:sidebarEmbedTargetX` + `$global:sidebarEmbedClosing` και καλούν `.Start()` στον timer· το
`Add_Tick` του timer κάνει το animate και σταματάει μόνο του όταν φτάσει (tolerance 4px), κρύβοντας το panel
στο τέλος ΜΟΝΟ αν `$global:sidebarEmbedClosing = $true`. Ο παλιός περιοδικός "φρουρός" Timer (`sidebarBoundsGuardTimer`) παραμένει στον κώδικα αλλά είναι
πλέον ουσιαστικά αδρανής στην anchored περίπτωση (το sidebarForm μένει Visible=false εκεί) - δεν
αφαιρέθηκε, απλά δεν χρειάζεται πια, μηδενικό ρίσκο να τον αφήσεις.
**Αν το πρόβλημα "εκτός ορίων" αναφερθεί ΞΑΝΑ μετά από αυτό**: σημαίνει ότι ο χρήστης δοκιμάζει είτε (α)
την ΠΑΛΙΑ, μη-ενημερωμένη έκδοση (ζήτα restart), είτε (β) τη μη-anchored περίπτωση συγκεκριμένα (σπάνια
δοκιμασμένη - ελέγξτε `$global:appSettings.MenuMode`), είτε (γ) υπάρχει πραγματικά νέο, διαφορετικό bug -
ΜΗΝ ξαναδοκιμάσεις άλλο clamp πάνω στο ΠΑΛΙΟ μοντέλο, ελέγξτε πρώτα ότι το embedded panel μονοπάτι όντως
εκτελείται (`Test-SidebarShouldDock` πρέπει να είναι `$true`).

### AutoScrollMinSize είναι ΑΝΕΞΑΡΤΗΤΟ από το πραγματικό περιεχόμενο - συνηθισμένη ρίζα "ανεπιθύμητου scrollbar"
Βρέθηκε πραγματικό, confirmed bug (v2.2.0, καρτέλα Αρχική): ο χρήστης ανέφερε επίμονα "δεν θέλω scrollbar",
ενώ το ορατό περιεχόμενο ήταν ήδη αρκετά συμπαγές. Root cause: `AutoScrollMinSize` σε ένα AutoScroll Panel
είναι ένα ΑΝΕΞΑΡΤΗΤΟ, hardcoded "πάτωμα" στο εικονικό μέγεθος του scrollable καμβά - αν είναι μεγαλύτερο
από το πραγματικό περιεχόμενο, εμφανίζεται scrollbar ΑΝΕΞΑΡΤΗΤΑ από το πόσο συμπαγές γίνεται το περιεχόμενο
(`$global:scrollPanelHome.AutoScrollMinSize` ήταν `(1010, 1010)`, ενώ το πραγματικό περιεχόμενο τέλειωνε
γύρω στα 605-775px ανάλογα με την έκδοση). **Έλεγχος για μελλοντικές αλλαγές**: όποτε αναφέρεται
"ανεπιθύμητο scrollbar" ΠΑΡΑ το ότι το περιεχόμενο φαίνεται να χωράει, μην ψάχνεις μόνο τα Y-coordinates
των τελευταίων στοιχείων - έλεγξε ΠΡΩΤΑ το `AutoScrollMinSize` του συγκεκριμένου `scrollPanelX` έναντι του
πραγματικού τέλους περιεχομένου. Έγινε πλήρες audit ΟΛΩΝ των `scrollPanel*.AutoScrollMinSize` στο αρχείο
στο v2.2.0 (Optimization/Bloatware/System/Network/Advanced/Tweaks) - όλα επιβεβαιώθηκαν συνεπή· μόνο το
Home ήταν λάθος. Αν προστεθεί νέο περιεχόμενο σε οποιαδήποτε καρτέλα, ΠΑΝΤΑ ενημέρωσε το αντίστοιχο
`AutoScrollMinSize` ΜΑΖΙ με τη νέα κάρτα/γραμμή, ποτέ ξεχωριστά.

### Y-coordinate overlap σε κάρτες με πολλαπλές, διαδοχικές sections (Tweaks tab pattern)
Βρέθηκε πραγματικό, confirmed bug (v2.2.0, καρτέλα Επιπλέον Ρυθμίσεις): οι κάρτες "AI & Copilot" και
"Απόδοση" επικάλυπταν ορατά τις προηγούμενες γραμμές ρυθμίσεων - ΟΧΙ επειδή ήταν "κενές" (αρχική, λάθος
υπόθεση σε προγενέστερο πέρασμα, βλ. §4 σχόλιο overclaim), αλλά επειδή η Y θέση της επόμενης κάρτας ήταν
μικρότερη από το πραγματικό ύψος (Y + Height) της προηγούμενης. Σε αρχεία με δεκάδες διαδοχικές κάρτες σε
μία καρτέλα, ένα μεμονωμένο "μικρό" fix (π.χ. προσθήκη 1-2 γραμμών σε μια κάρτα) μπορεί να χρειαστεί να
μετατοπίσει ΟΛΕΣ τις επόμενες κάρτες μέχρι το τέλος της καρτέλας - ΟΧΙ μόνο την επόμενη. **Έλεγχος για
μελλοντικές αλλαγές**: μετά από οποιαδήποτε αλλαγή ύψους/θέσης κάρτας, υπολόγισε το νέο "κάτω άκρο"
(Y+Height) και επιβεβαίωσε ότι είναι ≤ στο Y της επόμενης κάρτας, ΓΙΑ ΟΛΗ την αλυσίδα μέχρι το τέλος της
καρτέλας, όχι μόνο το πρώτο ζευγάρι. Συνδέεται με το εύρημα §2 checklist item 7 ("Overlap check").

### Apply-MenuModeSettings πρέπει να κρύβει ΚΑΙ τα δύο sidebar containers, όχι μόνο το παλιό Form
Βρέθηκε πραγματικό, confirmed bug (v2.2.0): μετά την αρχιτεκτονική αλλαγή σε `$global:sidebarEmbedPanel`
(βλ. προηγούμενη ενότητα), το `Apply-MenuModeSettings` ΣΥΝΕΧΙΖΕ να κρύβει μόνο το παλιό
`$global:sidebarForm.Visible = $false` - ΠΟΤΕ το νέο embedded panel. Αποτέλεσμα: αλλαγή MenuMode εν ώρα
λειτουργίας (π.χ. από Sidebar σε Οριζόντιο) άφηνε το embedded panel "κολλημένο" ορατό. Διορθώθηκε με
ρητή προσθήκη `if ($global:sidebarEmbedPanel) { ...Stop() timer...; $global:sidebarEmbedPanel.Visible =
$false }`. **Μάθημα για μελλοντικές δυαδικές αρχιτεκτονικές** (όπου ένα UI στοιχείο έχει 2 διαφορετικές
υλοποιήσεις ανάλογα με συνθήκη, π.χ. anchored/floating): κάθε function που κάνει "global reset/hide" πρέπει
να ελέγχεται ρητά ότι καλύπτει ΚΑΙ τα δύο μονοπάτια, όχι μόνο αυτό που υπήρχε πρώτο ιστορικά.

### Driver engine: 3 νέες πηγές προστέθηκαν (AMD+NVIDIA ζωντανά επιβεβαιωμένα, Dell ΜΟΝΟ μέσω τεκμηρίωσης)
Μετά την οδηγία του χρήστη να ενσωματωθεί πραγματικός πολυ-πηγαίος driver engine (όχι μόνο Windows
Update), προστέθηκαν 3 νέες πηγές στο `Start-DriverScan`/`Complete-DriverScan` (ίδιο αρχείο, ~γραμμή
11080+): **AMD (amd.com)**, **NVIDIA (nvidia.com/gfwsl.geforce.com)** και **Dell (Dell Command Update
CLI)**. Σημαντική διαφορά μεθοδολογίας μεταξύ τους - κρατήστε τη διάκριση σε μελλοντικές αναφορές:
- **AMD**: ζωντανά επιβεβαιωμένο σε πραγματικά δεδομένα. Βρέθηκε (μέσω Browser tool navigation σε
  amd.com + network inspection) ότι η σελίδα οδηγών ανά μοντέλο GPU (π.χ.
  `.../graphics/radeon-rx/radeon-rx-7000-series/amd-radeon-rx-7800-xt.html`) είναι **server-rendered,
  ΚΑΜΙΑ κρυφή AJAX/JSON API** - το HTML περιέχει απευθείας το Release Date και το download link (η
  έκδοση Adrenalin είναι μέσα στο ίδιο το filename, π.χ. `amd-software-adrenalin-edition-26.8.1-...exe`).
  Το URL slug χτίζεται από το GPU name μέσω regex mapping (RX 9xxx/7xxx/6xxx/5xxx/Vega → αντίστοιχο
  series folder) + lowercase/hyphenate του ονόματος. Η σύγκριση "νεότερη έκδοση" γίνεται με ΗΜΕΡΟΜΗΝΙΕΣ
  (DriverDate εγκατεστημένου vs Release Date AMD), ΟΧΙ με αριθμό έκδοσης - επιβεβαιώθηκε ζωντανά ότι το
  Windows DriverVersion (π.χ. `32.0.31041.1004`) και το AMD Adrenalin marketing version (π.χ. `26.8.1`)
  είναι ΕΝΤΕΛΩΣ διαφορετικά συστήματα αρίθμησης - ΠΟΤΕ μην τα συγκρίνεις σαν strings/version numbers.
  Δοκιμάστηκε end-to-end σε πραγματικό hardware αυτού του dev sandbox (AMD Radeon RX 7900 GRE) - σωστά
  εντόπισε ότι υπήρχε νεότερος οδηγός διαθέσιμος.
- **NVIDIA**: ΕΠΙΣΗΣ ζωντανά επιβεβαιωμένο, ίδια αυστηρότητα με το AMD. Χρησιμοποιεί το ΔΙΚΟ ΤΗΣ NVIDIA
  δημόσιο μηχανισμό (όχι reverse-engineered guess - ίδιος μηχανισμός με το πολυετές, ευρέως
  χρησιμοποιούμενο ανοιχτού κώδικα εργαλείο TinyNvidiaUpdateChecker, ο κώδικάς του διαβάστηκε απευθείας
  από GitHub για επιβεβαίωση): 1) `https://www.nvidia.com/Download/API/lookupValueSearch.aspx?TypeID=3`
  (επίσημη λίστα ΟΛΩΝ των NVIDIA προϊόντων → pfid, TypeID=4 για λίστα OS → osID, Windows 11=135), 2)
  `https://gfwsl.geforce.com/services_toolkit/services/com/nvidia/services/AjaxDriverService.php?func=
  DriverManualLookup&pfid=X&osID=Y&upCRD=0&dch=1` (0=Game Ready Driver, 1=DCH - το μοντέρνο πρότυπο).
  Το GPU name πρέπει να "καθαριστεί" πριν το ταίριασμα με τη λίστα (αφαίρεση "NVIDIA " prefix, "with
  Max-Q Design" suffix, "(OEM)", μεγέθους μνήμης, "Super"→"SUPER" - τεκμηριωμένοι κανόνες από το
  βοηθητικό project github.com/ZenitH-AT/nvidia-data, το οποίο απλώς κρατάει cache της ίδιας επίσημης
  NVIDIA λίστας). Δοκιμάστηκε ζωντανά με πραγματικό κλήση (GeForce RTX 3070, pfid=933) - επέστρεψε
  πραγματική τρέχουσα έκδοση/ημερομηνία/download URL. Ίδια λογική σύγκρισης με ημερομηνίες (όχι version
  strings) με το AMD, για τον ίδιο λόγο (NVIDIA marketing version π.χ. "616.56" ≠ Windows DriverVersion).
- **Πλήρες end-to-end test ολόκληρου του `Start-DriverScan` background script** (όχι μόνο το κομμάτι
  AMD/NVIDIA μεμονωμένα) έτρεξε ζωντανά σε αυτό το sandbox: εξήγαγε το heredoc σε αυτοτελές .ps1,
  έτρεξε το ΠΛΗΡΕΣ pipeline (WU + AMD + NVIDIA + Dell μαζί), και επιβεβαιώθηκε ότι η τελική JSON έξοδος
  έχει την ΑΚΡΙΒΩΣ αναμενόμενη δομή που διαβάζει το `Complete-DriverScan` - AmdResults σωστά γεμάτο,
  NvidiaResults/DellResult σωστά κενά (καμία εξαίρεση/σφάλμα) αφού το sandbox δεν έχει NVIDIA GPU ή Dell
  hardware. Αυτό είναι ο ασφαλέστερος τρόπος να δοκιμαστεί ένα τέτοιο script πριν παραδοθεί - τρέξε το
  ΠΡΑΓΜΑΤΙΚΟ background script (όχι απλά snippets) και επιβεβαίωσε τη μορφή της τελικής JSON.
- **Dell**: ΜΟΝΟ τεκμηρίωση + δημόσια production scripts (RMM/enterprise, π.χ.
  github.com/ajh0912/Useful-PowerShell/Get-DellUpdates.ps1) - **ΔΕΝ δοκιμάστηκε ζωντανά** (το sandbox
  δεν έχει Dell hardware/DCU εγκατεστημένο). Μηχανισμός: αν `Get-CimInstance Win32_ComputerSystem`
  δείξει Dell, ελέγχεται αν υπάρχει `dcu-cli.exe` (Program Files\Dell\CommandUpdate) - αν ναι, τρέχει
  αθόρυβα `/scan -report="<dir>"` (ΠΡΟΣΟΧΗ: τεκμηριωμένος περιορισμός - το `-report=` ΔΕΝ δέχεται
  διαδρομή μέσα σε `C:\Windows\Temp`, το κανονικό `$env:TEMP` χρήστη είναι ασφαλές), διαβάζει το
  `DCUApplicableUpdates.xml` που παράγεται μέσα στον φάκελο (`$xml.updates.update` με πεδία
  name/version/date/urgency/type/category). Αν το DCU ΔΕΝ είναι εγκατεστημένο, εμφανίζεται ΜΙΑ γραμμή
  πρότασης με κουμπί "Εγκατάσταση & Έλεγχος μέσω Dell" - ΚΑΜΙΑ αυτόματη εγκατάσταση χωρίς ρητό κλικ (ο
  χρήστης το ζήτησε ρητά ως "confirmation πριν εγκατασταθεί", μετά την εμπειρία με το SDI). **Αν ο
  χρήστης αναφέρει ότι η λίστα ενημερώσεων/report format δεν βγαίνει σωστά σε πραγματικό Dell PC**, αυτό
  ΔΕΝ είναι έκπληξη - χρειάζεται το πραγματικό output (`Get-Content DCUApplicableUpdates.xml -Raw`) από
  τον χρήστη για να διορθωθεί το parsing, ΟΧΙ ξανά-μάντεμα.
- **HP**: σκόπιμα ΔΕΝ υλοποιήθηκε ακόμα - τα CLI flags του HP Image Assistant
  (`/Operation:Analyze /Action:List /Silent /ReportFolder:`) βρέθηκαν μόνο σε φόρουμ/λιγότερο αυστηρά
  τεκμηριωμένες πηγές. Επιπλέον, η ίδια η support.hp.com δεν έχει το ίδιο απλό "search by model name"
  flow που έχει η AMD (δοκιμάστηκε ζωντανά - το HP flow είναι serial-number/account-driven, πιο
  πολύπλοκο). Πρόσθεσέ το ΜΟΝΟ μετά από την ίδια αυστηρότητα επιβεβαίωσης (επίσημο PDF/manual +
  τουλάχιστον ένα real-world production script που να συμφωνεί), ή αφού ο χρήστης επιβεβαιώσει ζωντανά.
- **Lenovo**: ΕΡΕΥΝΗΘΗΚΕ ζωντανά (καλύτερο εύρημα από το αρχικό HP/Lenovo forum-only σημείωμα, αλλά ΔΕΝ
  υλοποιήθηκε - πιο σύνθετο pattern από AMD/NVIDIA/Dell). Βρέθηκε το ανοιχτού κώδικα PowerShell module
  `jantari/LSUClient` (288 stars, MIT, ενεργά συντηρημένο, ρητά "does not require Lenovo System Update or
  any other external program") που αποκαλύπτει τον ΕΠΙΣΗΜΟ μηχανισμό: 1) το πρώτο 4-χαρακτήρων κομμάτι
  του `Win32_ComputerSystem.Model` (Lenovo Machine Type code, π.χ. "20Y4") χτίζει URL
  `https://download.lenovo.com/catalog/{MTM}_Win11.xml` (επιβεβαιώθηκε ζωντανά, 200 OK, πραγματικό XML,
  για 3 διαφορετικά πραγματικά MTM codes: 20Y4/21CB/20XW - "_Win10.xml" επίσης δουλεύει). 2) ΣΗΜΑΝΤΙΚΗ
  ΠΟΛΥΠΛΟΚΟΤΗΤΑ που δεν υπάρχει στο AMD/NVIDIA/Dell: αυτό το πρώτο XML είναι ΜΟΝΟ μια λίστα δεικτών
  (`<packages><package><location>URL_ΣΕ_ΑΛΛΟ_XML</location><category>...</category></package>...)` -
  ΚΑΘΕ πακέτο χρειάζεται ΔΕΥΤΕΡΗ, ξεχωριστή HTTP κλήση (π.χ.
  `https://download.lenovo.com/pccbbs/mobiles/n40oi02w_2_.xml`) για να πάρεις πραγματικό όνομα/έκδοση/
  ημερομηνία - ένα πραγματικό laptop είχε 39 πακέτα σε αυτή τη δοκιμή, άρα μια πλήρης σάρωση θα σήμαινε
  ΔΕΚΑΔΕΣ HTTP requests, πιο αργό/εύθραυστο από τις άλλες πηγές. ΕΠΙΣΗΣ: το `[xml]$xml = $content` cast
  ΑΠΟΤΥΓΧΑΝΕΙ αν δεν αφαιρεθεί πρώτα το UTF-8 BOM από το response string (το LSUClient το χειρίζεται
  ρητά: `$content -replace "^$UTF8ByteOrderMark"` όπου το BOM string φτιάχνεται από τα bytes 239,187,191
  - ΙΔΙΑ 3 bytes με το BOM του ίδιου του Optimizer.ps1, καθαρή σύμπτωση αλλά εύκολο να το θυμάσαι).
  **Απόφαση**: αναβλήθηκε για μελλοντικό, ξεχωριστό pass με περισσότερο χρόνο (χρειάζεται προσεκτικό
  σχεδιασμό για το πόσα/ποια από τα 39 πακέτα να ελεγχθούν πραγματικά ώστε να μη γίνει αργό, και ζωντανό
  τεστ σε πραγματικό Lenovo μηχάνημα) - ΜΗΝ ξαναρχίσεις την έρευνα από την αρχή, όλα τα παραπάνω είναι
  ήδη επιβεβαιωμένα.
- Ορθόδοξη μέθοδος όποτε χρειάζεται νέα πηγή δεδομένων από εξωτερικό site χωρίς επίσημο public API: άνοιξε
  το site με το Browser tool, δοκίμασε το πραγματικό UI flow (π.χ. product search/dropdown), και κοίταξε
  `read_network_requests` ΚΑΙ το raw HTML (`document.body.innerHTML`) - πολλά "modern" sites είναι στην
  πραγματικότητα server-rendered για το ΚΥΡΙΟ περιεχόμενο (χωρίς κρυφό API να σπάσει), ακόμα κι αν η
  πλοήγηση/φίλτρα είναι JS-based.
- Dead code που ΔΕΝ έχει καθαριστεί ακόμα (χαμηλή προτεραιότητα, δεν επηρεάζει συμπεριφορά): οι
  συναρτήσεις `Start-SdiDriverCheck`, `Find-SdioExecutable`, και τα globals `$global:sdiEnsureState`/
  `$global:sdiEnsureTimer` παραμένουν ορισμένα στο αρχείο από την εποχή του SDI, αλλά ΔΕΝ καλούνται
  πουθενά πλέον (το μοναδικό click handler του `$global:btnDriverScan` είναι `{ Start-DriverScan }`) -
  ασφαλές, ανενεργό, αλλά θα μπορούσε να αφαιρεθεί καθαρά σε κάποιο μελλοντικό pass.

### Icon συστήματα (2 ξεχωριστά, μη-αλληλοεπικαλυπτόμενα)
- `Get-AppIcon -Type X -Color C`: γενικό, vector (GDI+ Pen/Brush draws, μερικά Segoe Fluent Icons glyph-based) 24x24 σύστημα χρησιμοποιούμενο ΠΑΝΤΟΥ (tabs, menus, sidebar). Μην το αλλάξεις γενικά — επηρεάζει όλη την εφαρμογή.
- `Get-GlossyHardwareIcon -Type (CPU|RAM|Disk) -AccentColor C`: ΝΕΟ (v2.0.2), ξεχωριστό, 96x96, gradient+glossy-highlight σύστημα ΜΟΝΟ για τις 3 κάρτες της καρτέλας Αρχική.

---

## 3. Δομικός Έλεγχος — ΥΠΟΧΡΕΩΤΙΚΟΣ μετά από κάθε edit

Αυτή η πειθαρχία απέτρεψε δεκάδες πραγματικά bugs μέσα στη συνομιλία (π.χ. δομικό λάθος στο changelog array, κλήση-πριν-τον-ορισμό στο appToolTip, invalid `.Parent` reference). Ελάχιστο σετ ελέγχων μετά από ΚΑΘΕ str_replace/write:

1. **Ισορροπία**: `content.count('{')` vs `('}')`, ίδιο για `[`/`]`. Το delta πρέπει να παραμένει σταθερό (γνωστά ψευδώς θετικά: 3 braces, 5 brackets).
2. **Αρνητικό βάθος**: cumulative `{` minus `}` ανά γραμμή δεν πρέπει ποτέ να πέσει κάτω από 0.
3. **Κλήση-πριν-τον-ορισμό**: καμία top-level (μη-indented) κλήση συνάρτησης πριν τον `function X {` ορισμό της (deferred/scriptblock κλήσεις είναι ασφαλείς).
4. **Διπλότυπα function ορίσματα**.
5. **Backslash-quote**: μονός αριθμός `\` πριν από `"` σε μη-comment γραμμή = πιθανό πρόβλημα (έλεγξε αν είναι σκόπιμο regex/literal).
6. **Μεταφράσεις**: κάθε νέο `TT("...")` string πρέπει να υπάρχει ως key και στα 3 dictionaries (en/fr/de) πριν το export — αλλιώς γίνεται fallback σε Ελληνικά (ασφαλές αλλά ασυνεπές).
7. **Overlap check**: για νέα UI στοιχεία στην ίδια κάρτα/container, επιβεβαίωσε ότι τα rectangles (X,Y,W,H) δεν τέμνονται.

---


## 5. Πώς να δουλέψεις πάνω σε αυτό

1. Διάβασε πρώτα ολόκληρο αυτό το αρχείο.
2. Άνοιξε `Optimizer.ps1` και εντόπισε τα σχετικά σημεία με βάση τα functions/global vars που αναφέρονται εδώ (π.χ. `grep -n "function Show-Sidebar"`).
3. Πριν αλλάξεις οτιδήποτε, τρέξε τους δομικούς ελέγχους της ενότητας 3 σε baseline για να ξέρεις τι είναι ήδη "γνωστό ψευδώς θετικό".
4. Κάνε μικρές, ελεγμένες αλλαγές (str_replace-style, όχι ολικές επανεγγραφές αρχείου).
5. Μετά από ΚΑΘΕ αλλαγή: ξανατρέξε τους ελέγχους της ενότητας 3.
6. Πριν οποιαδήποτε παράδοση: πλήρες μαζικό pass μεταφράσεων (αν προστέθηκε νέο ελληνικό κείμενο) + version bump + changelog entry (με 🔧/➕ πρόθεμα, χωρίς meta-αναφορές τεχνικού debugging στον χρήστη) + export.
7. Δώσε προτεραιότητα στα αιτήματα της ενότητας 4.Α πριν προχωρήσεις σε τη 4.Β (νέα, μη-ρητά ζητημένα features).


