# GearWin ModHost — experimental non-admin lifecycle host

This project is a development candidate. The existing candidate installer pipeline
now publishes it into `ModHost/` beneath the application directory, and the Games UI
requests a shell handoff to that fixed companion. No automatic execution or elevated
write is enabled. Build and installer/runtime acceptance remain pending. Run only
from a normal, non-elevated Windows session. With no arguments (or `--gui`) the companion opens a separate WPF Mod Center
with eight operations, path pickers, progress, cancellation, session history and a
bounded sequential download queue. `--console` retains the interactive console
menu. The main WPF application does not send paths or mutation commands to the
companion. The queue accepts at most 16 items and 2 GiB declared transfer size, and never
installs a download automatically. Explicit Save/Load checkpoint actions preserve
pending items and the last 100 history lines in a new local JSON file (512 KiB
limit). Import replaces the current queue only after confirmation and all download
sources/checksums must be reconfirmed before execution. Query-bearing URLs are not
saved; checkpoint files still contain local paths and package metadata and must be
treated as private, untrusted input. There is no automatic replay or partial-file
resume. The companion provides System/Light/Dark appearance options and Greek/
English labels. It reuses the already admitted GearWin OPSIS.UI 0.6.0 resource
dictionary for card styling and existing GearWin header glyphs. The selected
action glyph has a short scale transition respecting high contrast and system
client-area animation settings. It does not repin the separate shared binary,
import the full skin engine or claim native visual acceptance.

Download view includes a manual same-ID SemVer comparison. An isolated GUI
installation may store an optional user-declared package ID and SemVer in its
receipt; old receipts have no version claim and remain readable. Version metadata
is not authenticated publisher evidence, and equal version precedence does not
establish equal content. The graphical Switch registered version operation takes
an active receipt ID and an already disabled candidate receipt ID, independently
approved roots, and direct confirmation. Both must match the same game and declared
package identity, have distinct versions and directories, and be verified on disk.
Exactly two tagged versions are required. The old version is retained; the same
operation in reverse performs a rollback. A failed second move attempts restoration
only if both versions are verified disabled; process interruption can leave both
disabled. Before moving either version, the host now writes a bounded
`.gearwin-switch.pending` intent in the approved registry and flushes it to disk.
The record binds receipt IDs and serialized-receipt SHA-256 values. The GUI
Recover interrupted switch operation requires independent game/root approval and
the same receipt IDs; if both trees are verified disabled it restores the original,
if exactly one is already verified active it retains that state, otherwise it
refuses to mutate. Completed intents are renamed to separate closed records.
Normal cooperating install, staging, disable, restore and switch operations refuse a
pending intent. A corrupt journal or changed receipt requires manual investigation;
do not delete or edit the journal to bypass validation. No startup auto-replay,
power-loss atomicity, cross-registry lock, or game-specific dependency check.

The download form also checks a user-selected ordinary local JSON catalog
(schema 1, Packages array of Id, Version, Url, Sha256, Bytes, Requires descriptors).
Maximum 512 KiB and 128 packages, a separately entered approved HTTPS host,
strict SemVer and no query-bearing URLs. It identifies the newest matching
candidate, rejects ambiguous equal-precedence versions and flags dependencies;
only dependency-free candidates may fill the form after explicit review.
The GUI Stage update (disabled) operation takes an explicitly selected local ZIP, declared package ID and newer SemVer, and independently approved roots. It requires exactly one verified active registered original of the same identity and publishes the candidate directly to the disabled directory, without enabling it. Switch registered version then activates the candidate while retaining the original for rollback. Direct Restore refuses a competing active or unverifiable tagged version. No live provider API, authenticated catalog, unattended candidate staging, replacement of base files or unattended activation is provided. CLI retains
its original five commands.

## Commands

- `verify <provider> <game-id> <game-root> <active-root> <disabled-root> <registry> <receipt-id>`
- `download <approved-host> <url> <sha256> <bytes> <cache> <game-root> <id> <version>`
- `install <provider> <game-id> <game-root> <active-root> <disabled-root> <registry> <package-name> <local-zip>`
- `disable|restore <provider> <game-id> <game-root> <active-root> <disabled-root> <registry> <receipt-id>`

Use only an isolated-folder mod layout explicitly supported by the game. The
active and disabled roots must be existing, non-nested subdirectories of the
game. The disabled root must not be scanned by the game or its mod loader.
The registry must be a separate existing local folder. Close the game and its
loader before any mutation. The host cannot independently certify those
conditions. Do not use for overlay mods, base-game replacements, executable
installers, or packages whose provenance is unknown.

Install, disable and restore require explicit confirmation in the GUI or direct
terminal confirmation in CLI mode; redirected console approval is not accepted. The registry lock coordinates cooperating commands
using the same registry. No permanent deletion or existing file replacement is
offered. A failed operation may retain a receipt and/or staged files; inspect
the actual state before retrying. Do not automatically delete failed stages.

The source implements path checks and hashes but is not a handle-based race
guarantee, malware scanner, signed publisher verification, or authenticated
ownership proof. Do not wire mutation commands to elevated WPF or unattended IPC
until the remaining acceptance gates are met.

Exit codes: 0 matching/verified result; 2 usage; 3 elevated/unsupported process;
4 operation unavailable or mismatch; 5 cancelled or confirmation declined.

## Acceptance status

The existing GearWin focused development checks are the GitVM validation route (Windows 2022 and 2025). A historical run at `3acf5b1` (49492626600) logged 34 passing Mods/Games regression cases, 2,633 passing desktop tests, 5 failing desktop tests, 117 passing migration tests and 66 passing unified UI tests; both native UI matrix jobs succeeded. These results do not certify later changes. The Games language-catalog failure has been addressed in source with 62 registered messages across 14 languages; current result is pending. Other historical failures concern Home layout/health and DNS evidence. They are outside this Mods closure and are not suppressed. The independent ModHost interface itself remains Greek/English. Native non-admin lifecycle execution requires evidence beyond the elevated-runner rejection branch of the regression fixture.

The supported scope is isolated-folder ZIP mods, explicit sources/digests, local catalog updates, manual queue checkpointing, reversible removal, and explicit staging/switch/recovery. Live provider catalogs, download resume, automatic checkpoints, permanent removal, game-specific mod-loader integration and full native acceptance are not claimed. No further feature expansion is required to hand off this scoped candidate for testing.
