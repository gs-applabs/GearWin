# GearWin ModHost — experimental non-admin lifecycle host

This project is a development candidate. The existing candidate installer pipeline
now publishes it into `ModHost/` beneath the application directory, and the Games UI
requests a shell handoff to that fixed companion. No automatic execution or elevated
write is enabled. Build and installer/runtime acceptance remain pending. Run only
from a normal, non-elevated Windows session. With no arguments (or `--gui`) the companion opens a separate WPF Mod Center
with five operations, path pickers, progress, cancellation, session history and a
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
English labels; it does not yet use the shared OPSIS.UI skin/motion engine.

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
