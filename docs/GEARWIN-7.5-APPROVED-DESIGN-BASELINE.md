# GearWin 7.5 — approved design baseline (R4.1 → R5.0)

This file is the canonical carry-forward contract for the two approved designs.
Do not replace an approved design with a simplified illustration or new interpretation.
Audit the current branch and this contract before further implementation. Preserve IDs
when moving unfinished requirements into R5.0. Change the contract only following
explicit user approval. Source implementation, screenshot acceptance and real
functional certification are separate states.

## UPD-01 — approved circular updater identity
Original ThreeGearIcon, 10/8/8 teeth, radius ratio 24:16:12, real open hubs.
Blue scan/rescan, green download/install. Native circular 190 DIP control;
never use a flower-like glyph or Unicode approximation. Orbit: technical radial
ticks, luminous arc, ripple, authentic rotating gears; install arrow motion.
Hover/press/focus, inactive, busy, results, success and error states.
Do not fabricate completion, percentages or per-provider progress.

## UPD-02 — approved whole-window design
All three proposals retained: Orbit Signature, Command Center, Windows 11 Fluent.
25 theme pairs / 50 light-dark variants; actual theme resources.
Orbit is prominent before scan and shrinks after results; compact Command keeps
space for list; Fluent clean stacked layout. Same canonical actions and provider
engines in each. Four provider cards (Windows, apps, drivers, optional SDIO),
real status, scan/cancel and update-selected actions, history, filters, unified
results. SDIO remains integrated; do not remove the circular button.
Reference: conversation-approved interactive prototype, PASS 82; source mapping
docs/GEARWIN-7.5-R41-UPDATE-DECK-SKINS.md; correction PASS 83.
The original interactive prototype is not a native screenshot.

## BLT-01 — approved Bloatware visual direction
Five expandable sections with direct navigation: built-in, Windows features,
recommended apps, Store/UWP, installed desktop programs.
Real local application icons where available; shared vector category icons;
seven distinct groups, 1/2/3-column cards, package ID and real tri-state install
status. Avoid duplicate controls, duplicated scans, placeholder brand logos.
UWP: optional/review/protected count cards with confirmed inventory only,
search, category, filters, real identity/version, explicit review before removal.
Use existing skin palette, high contrast, readable buttons and wrapping.
Reference: PASS 84 visual implementation, not a recovered exact historical image.

## BLT-02 — safe catalog and review
Separate install recommendations from optional removal suggestions. Exact package
family with publisher identifier; unknown OEM/adware remains manual review, never
a guessed blacklist. Protect runtimes, dependencies and critical Windows packages.
Explain purpose and consequences of removal; distinguish a Store search from
verified availability or restoration. No silent auto-selection/removal, no
unsupported reinstall guarantee; preserve existing revalidation and restore guards.

## Acceptance matrix
| ID | Source status at PASS 85 | Required acceptance |
|---|---|---|
| UPD-01 | Partial, native identity and ring present | Compare real screenshots and motion against approved prototype; verify success/error transitions |
| UPD-02 | Three layouts mapped, 50 variants | Real WPF layout and provider workflow, DPI, all skins; no invented progress |
| BLT-01 | Navigation, cards, categories and filters implemented | Actual WPF screenshots; narrow width, DPI, keyboard, contrast and all skins |
| BLT-02 | Existing 19 optional Store families, 29 install recommendations, runtime guard; explanations added in PASS85 | Validate catalog identities, local inventory, risk wording, reinstall availability and actual removal safeguards |

Do not mark 100% complete from source inspection. Preserve actual build/test evidence.
All four IDs remain in roadmap until their acceptance gates are met.

## BLT-03 — retrieved list presentation requirements (PASS 86)
Prior proposals recovered from December 13–14 project conversations: consistent vector icons, expandable cards, responsive views, search and navigation, Software Inventory showing program versions, publishers and signatures. The original exact Bloatware mockup was not recovered. Preserve BLT-01/02. Current source now exposes version and publisher metadata, explicit unchecked signature status (not a trust claim), bounded local icons, search by title/publisher/version and name/version/publisher sorting. No new inventory engine; duplicate-name rows retain unknown version/icon. Native signature verification, full Basic/Advanced presentation, real visual comparison and 50-variant acceptance remain open. No new automatic uninstall, native build or extended CI.

### BLT-03 continuation — PASS 87
Basic presentation retains application identity, version, publisher, review reason and removal safeguards. Advanced opens an inspector for the selected desktop record, with candidate executable path and an explicit, read-only Authenticode check using the existing bounded PowerShell query runner, 30-second query deadline, no per-app background scan. Result is scoped to the file, never used to approve removal, and cleared on selection/mode change; navigation cancellation is observed. Valid, unsigned, mismatch, untrusted and unknown evidence distinguished. Ordinary local path, conservative canonicalization and a read handle; not an adversarial filesystem identity guarantee. Added 11 labels in 14 languages (154 entries) and nine tests, not executed. Native WPF/Authenticode verification and pixel acceptance remain open. No installer promotion or long CI.

### BLT-02 continuation — PASS 88
19 optional suggested families retained; seven additional documented families are manual review only, including note/contact/recording/workflow applications. Registry OEM publisher matching is exact (case-insensitive), advisory only, no adware verdict or new removal permission. Desktop confirmation repeats reason and unknown recovery. Store search and library actions explicitly open the official Store through ShellLauncher; no direct reinstall, no promise of availability or data recovery, no policy or provisioning modification. Sources: https://learn.microsoft.com/en-us/windows/application-management/remove-provisioned-apps-during-update (historical identity list, not current availability); https://learn.microsoft.com/troubleshoot/power-platform/power-automate/desktop-flows/browser-automation/web-extensions-policies ; https://learn.microsoft.com/en-us/windows/apps/develop/launch/launch-store-app . Added 70 translations in 14 languages and 12 test cases; not executed. Exact Windows build, Store protocol and removal workflows remain unverified. No new adware blacklist; no extended CI or release.

### UPD-01/02 continuation — PASS 89A
Added a common vector outcome badge and separate deck status, with no modification to gear geometry, 190 DIP hit target or three layout mappings. Complete combined scan requires both app/Windows and driver evidence from the owned batch; no-offer badge additionally checks current zero counts and no result rows. Partial/cancel/error are distinct; a provider-reported installation result requires rescan (or restart), never claims all updates verified. Badge has static high-contrast fallback and automation help text, no additional animation clocks. 10 regression cases authored; no native WPF build, tests or visual acceptance executed. Existing provider execution, cancellation, SDIO and selection logic preserved.

### BLT-01/02 continuation — PASS 89B
Added a category filter to the existing UWP list, combined with search and status; hidden selected rows are explicitly counted and remain in the final review snapshot. Case-insensitive family matching now yields consistent category and reason; nonmatching publisher IDs remain unknown. Four additional classification cases authored and 28 localized labels. The 26-family catalog, protected-name policy and 29 recommendation entries are unchanged. No adware classification without reliable identity, no new mutation pathway. Native build, tests and screenshots still pending. Qualified the WPF badge Path type against implicit namespace collision.
