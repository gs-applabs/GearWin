# Changelog

All notable changes to GearWin (formerly "PC Performance & Maintenance Suite"), summarized here for
GitHub. The full changelog — with complete detail and text in all 14 supported languages — is always
available inside the app itself, via Help/Instructions → the "Version History" tab.

Format loosely follows [Keep a Changelog](https://keepachangelog.com/).

## Unreleased — 7.5.0-dev.1
- Disk benchmark report: with three or more saved runs of the same volume it also states their median and range.
- Clipboard history: a saved history that cannot be read is set aside instead of being overwritten; clearing the history removes it too.
- Hosts file: the new text is written completely before it replaces the old file.
- Diagnostics archive is named GearWin_Diagnostics_….
- Driver search: Microsoft Update Catalog dates are read as US dates, so results are no longer lost or misdated on other Windows regions such as Greek or German.
- Disk benchmark report: includes the saved measurement history of the same volume (up to 32), without volume identifiers.
- winget and DISM are started by their exact path, never searched for by name; an ordinary file left in place of the winget alias is not run.
- Password manager lock: it is reported as set or removed only after the setting is saved.
- Hosts file: a failed read is no longer treated as an empty file; telemetry unblocking no longer reports success without reading it, and the editor does not save over content it could not show.
- Error log: a second, different error within 30 seconds is now recorded; only the dialog and exact repeats are limited.
- Keep .NET 11 across the application, migration, existing CI and shared WPF candidate per owner instruction; retain reviewed 7.1.0.3 functionality. Native verification pending.
- Target version advanced from 7.3.0 to 7.5.0; development only, not a published or fully certified release.
- Skin-specific shortcuts support persisted hide/restore and ordering; disk drilldown supports keyboard Enter. Native acceptance remains pending.
- Security overview distinguishes unavailable antivirus observations from confirmed active or disabled protection.
- Development candidate, not a published release. Inherits reviewed 7.1.0.2 and 7.1.0.3 maintenance fixes.
- Password manager: responsive rejected-password delay without accepting input or closing the dialog to bypass the pause; preserves existing verification and retry policy.
- Retire Home timer handlers and explicit value-animation clocks when leaving the view.
- Distinct responsive Home quick-action panels for all five existing skins, using shared canonical navigation and current palette; PC Manager gains Security and Repair.
- Local skin presentation tokens vary card, button, tab and menu spacing and semantic vector glyphs across primary and secondary windows; existing shared Opsis resources remain pinned.
- Responsive PC Manager health hero, horizontal Classic/Settings action rows, wide Office Ribbon shortcut layout, and shared button alignment. Reconcile independently tested Full Health Check board-aura prototype and grouped thermal read into the responsiveness candidate; no physical slot mapping claim.
- Integrate focused-tested shared frozen semantic glyph geometry, opt-in button icons and board region loader; preserve skin-specific theme tokens and responsive layouts.
- Stage approved embedded motherboard photo, native board audit, wrapped action glyph templates and secondary-window improvements; fix glyph foreground precedence and weakly reuse frozen board decode.
- Retain localized Boost completion in both Home layouts, reuse frozen health colors and skip unchanged health rows; explicitly require zero surviving retired HomeView samples in focused performance acceptance.
- Redesign UWP management as a compact sortable app review list with local Windows titles/icons, exact identity protection, explicit selection and preview, and verified current-user removal.
- Responsive navigation and shortcut menus, synchronized status frame, per-ID ViVeTool boot/runtime/user observations.
- Optional schematic hardware visualization with existing telemetry and accessible text fallback.
- Shared accent action adapter, explicit intro outcome reporting, installer SHA256 provenance and version metadata.
- Reject invalid GPU counters and voltage readings; build the exact versioned installer and attach its source commit and SHA256 to the development artifact.
- Cancellable ViVeTool read refresh with actual distinct-ID progress; canonical ID validation and both-store checks before mutation. Shared skin radius and responsive refresh controls; isolated status renderer failures; disclose omitted GPU inventory. Automatic development installer E2E matrix.
- Read-only research ID observations, responsive hardware schematic with live high-contrast/render-tier fallback, and strict verified upgrade/uninstall acceptance.
- Catalog-backed status results survive language changes, bounded status messages, exact version ordering and hashing, and automatic development UI sweep.
- Live status translation across existing maintenance views and exact installed intro payload verification before and after in-app update.
- Preserve explicit status results while automatic health reads run; foreground work has presentation priority and background work remains visible in details.
- ViVeTool user-store transactions capture prior overrides, verify every write, roll back attempted changes on failure and retain protected recovery evidence when restoration cannot be verified.
- ViVeTool interrupted-transaction recovery uses durable pre-write attempt checkpoints, explicit confirmation, exact build and journal review, and verified restoration of admitted members only.
- Distinguish new zero-attempt journals from legacy records; retain consent checks for all mutation paths. Coalesce hardware scene refresh, release hidden visuals, add native lifecycle/accessible inventory sweep and restore navigation focus when a menu closes.
- Preserve the last meaningful status completion across transient scope admission, Ready callbacks and language rebuilds; only foreground work defers non-Home page translation.
- Strict candidate security workflow adds a disposable standard-user test of actual protected operation journal access and integrity.

## v7.1.1 — 2026-12-20 (published maintenance line; reconciled into 7.5 development)
- Historical release [v7.1.1](https://github.com/gs-applabs/GearWin/releases/tag/v7.1.1), not the version of this candidate.
- GPU usage uses a bulk counter read, including busy systems with many GPU engine instances; the current development implementation retains its generation-aware sampling and demand lifecycle.
- Sensor refresh is scoped to the requested hardware. Unset desktop widget positions no longer prevent saving settings; dashboard preview loads theme resources before construction.
- The maintenance release also included the weekly task registration and protected nightly update log fixes. Release evidence belongs to the maintenance tag, not to the 7.5 candidate.

## v7.1.0.3 — 2026-12-11 (maintenance branch changes)
- Reviewed source 33acdc4d: responsive password rejection wait and corrected maintenance history label; UI stall probe added. No claim of release certification from this development backport.

## v7.1.0.2 — 2026-12-10 (7.1.0 maintenance release)
- Installer intro: MP4 (H.264/AAC) instead of WebM; where the Windows media player is missing, the poster is now shown instead of the window closing at once; the program does not open while the intro runs and then starts with its splash screen.
- Setup: uninstall also removes the nightly-update scheduled task; an upgrade removes the old intro file; licence pages no longer break lines in odd places (14 languages).
- Setup: starting GearWin from the last page no longer fails with "requires elevation" (error 740).
- Intro: the Skip button has its approved look again.
- Intro: the owner's R6 video, ending with the current three-gear icon.
- Status bar: a finished operation no longer leaves "Ready" in the previous language after a language switch.
- Status surface: horizontal scrolling including the mouse wheel; expandable, selectable, wrapped active-task details, task count and bounded recent results. The toggle follows the active OpsisUI palette and skin. Core work labels render in the current language.
- Corrected startup card text overlap and tray window reentrant close; added a source-wide XAML grid-overlap regression and skin/menu/RTL layout coverage.
- Health: one generation-aware snapshot feeds attention markers in menus, tabs, sidebars and exact Restart, Storage, Startup, Restore Point and Defender destinations. Stale or incomplete scans do not report false health; shared consented Fix All preview and results across Home skins.
- Registry Cleaner and rollback history share the Health/Cleanup destination. Registry reads and backup manifests reject ambiguous or damaged data.
- ViVeTool: verify installation integrity, validate IDs, coordinate mutations, read boot/runtime overrides, resolve known priorities and named headers, disclose shared IDs, auto-refresh on open and after changes. Twenty new research entries are read-only and not certified for activation.
- Unified backup-first network reset with explicit per-step/partial outcomes, protected driver import staging and atomic backup verification; improved WSL inventory and mutation ownership, clipboard contention, memory-trim eligibility, process handle disposal, lifecycle cleanup and servicing output resilience.
- Auto sign-in: no new plaintext Winlogon password storage or collection in GearWin. Malformed release metadata is rejected, update checks are cancellable, stale offers are rejected, and installer launch is blocked during conflicting maintenance.
- Installer: the approved intro starts automatically without a checkbox after copying files, before relaunch; silent updates skip it. Added publish-time SHA256 verification and foreground playback handling. Full version 7.1.0.2 is used by application, installer and updater.
- In-app version history supplements the existing 7.1.0 entry in all 14 supported languages. Native video/audio, physical hardware and final candidate certification remain pending.

## v7.1.0 — Published release (refresh build 7.1.0.2)
- New installer branding: centred GearWin product artwork (light and dark), small header logos and GS App Labs mark.
- The GearWin introduction now plays automatically after an interactive installation (Skip or Esc closes it); silent and in-app updates never show it.
- New application icon, filled vector glyphs and transparent hardware icons.

## Unreleased — 7.1.0
- Optional GearWin introduction at the end of interactive setup: original Spectrum R5 master, local native player, skip and reduced-motion behavior; silent setup never plays it. Real WebM/audio playback remains pending.

## Unreleased — GearWin 7.1.0 integration candidate

- Migration tool (Linux): saves from a recovered Windows archive can be added to the Proton prefix of the same Steam game, one named game folder at a time, without replacing files.
- The network reset also records manual IPv4 addresses and gateways, and a button puts them back on adapters that became automatic.
- The version number is 7.1.0. Upgrading from a release candidate replaces every changed program file.
- Reports of folder transfer, profile bundles, editor preferences and archive recovery are shown in the selected language.
- Security: reports that administrator tools write (battery report, system report, diagnostics collection, SDI logs) now go to a folder only administrators can change, and the Dell scan no longer deletes a folder in your temporary files recursively.
- The offline recovery kit includes a read-only script that records the layout of a whole disk (EFI, Windows and recovery partitions, BitLocker), checks whether another disk can receive it without shrinking, and compares a restored disk with the record.
- Package updates: Scoop notices are no longer shown as updates, the current pnpm report format is read, the Windows Store placeholder for Python no longer makes the scan incomplete, and packages GearWin does not update itself show the command to run. A new button lists the update commands for a project folder you pick, without running them.
- Drivers: a failed installation shows why, a successful Catalog installation says whether the new version is already active, devices without a driver version are counted, and a new scan keeps the drivers you had ticked.
- Game saves: after recovering an archive into a new folder, GearWin can copy back the files that are missing from your save folders. Existing files are never replaced.
- Help and FAQ describe what can be undone and what cannot.
- DNS changes, DNS reset and the network reset now record the previous static DNS servers, and a button puts them back. Servers you changed yourself afterwards are kept.
- Importing or resetting the firewall policy saves a copy of the current policy first, in a folder only administrators can change, and a button restores it. Without that copy nothing is changed.
- Removing the classic Photo Viewer no longer deletes the file associations Windows itself lists; only the entry GearWin adds is touched. Automatic sign-in changes are read back and undone if incomplete.
- An elevated GearWin also asks about files that a batch wrapper or Scoop shim names and that can be modified without administrator rights.
- Optional cleanup from a rule file you choose (a restricted Winapp2.ini subset: cache, log, temporary and crash folders in your profile), with preview and confirmation. No rules are bundled or downloaded.
- Browser databases can be compacted without deleting any record. Xbox games show the title from their game configuration.
- Error messages shown on screen start with an explanation in the selected language, followed by the technical detail.
- Fixed the list of Store and packaged applications failing, and some successful system changes being reported as failed, because of progress messages from Windows PowerShell.
- My Device shows live values for each graphics card separately: usage, video memory in use, temperature and voltage. A value that cannot be attributed to a card with certainty is shown as unavailable.
- One button restores the power settings from before Office mode, Gaming mode or Ultimate Performance, including an interrupted activation. A plan you chose afterwards is kept.
- The application list can include provisioned and other-account packages (as administrator) and the program names found in a folder of portable applications. No account names or paths are exported.
- Disk readings are discarded when another device answers for the same drive letter or disk number, for example after unplugging or resume.
- Git repositories are updated as administrator only when none of their settings can start a program. Your personal Git and SSH settings are not read in that case; use your own Git for repositories that need them.
- Update manager: retry the updates that did not finish, and save a selection to tick it again later.
- Windows settings: ready-made groups (privacy, no AI features, Explorer and menus, gaming). Each switch can be undone on its own.
- Editor preferences can be merged into an existing settings file, with a backup and an undo. VS Code Insiders and Cursor are supported.
- Before checking or updating PowerShell Gallery modules as administrator, GearWin shows any package provider registered in your user profile and runs only if you agree.
- The PowerShell commands GearWin runs as administrator no longer load modules from folders in your user profile.
- Before running a package manager or SDI from a folder that other programs can modify, GearWin shows its full path and asks. Without a visible window it does not run it.
- Games, web pages, documents and other apps now open with your normal rights, not with GearWin's administrator rights.
- New virtual memory card: shows the current page file setting and opens the Windows dialog.
- If one value of a grouped setting fails, the values changed by that attempt return to their earlier state.
- A settings switch whose Windows state cannot be read now says "unknown" instead of looking off.
- After cancelling an update run, the summary names the interrupted update and those that never started.
- The migration tool files no longer contain folder paths of the machine that built them.
- File transfer keeps file and folder dates; driver backups are verified before restore and one failing driver no longer stops the others.
- Disk analysis shows space used on disk, counts hard-linked files once and reports folders it could not read.
- A duplicate renamed for review can be sent to the Recycle Bin; the ViVeTool download is used only when its hash is verified.
- Fixed the public Wi-Fi warning never appearing with a single public network, garbled ipconfig output on non-English Windows, and page text that stayed in the previous language.
- GPU memory of 4 GB or more is shown correctly; SFC/DISM output and progress are readable.
- Sending a file to the Recycle Bin warns before permanent removal; disruptive network and system actions ask for confirmation.
- Fixed the firewall rule list showing no rules on machines with many rules, and the Group Policy editor install that searched an invalid folder.
- Network reset, Windows Update reset, Group Policy install and Defender quick scan report their observed outcome.
- Reads started by a screen are cancelled when it is left; resume from sleep refreshes stale readings, and sign-out waits for an active repair or backup.
- Windows tools are started by full path. Xbox credential cleanup reports only confirmed removals, and a drive whose BitLocker query fails is shown as unknown.
- The status bar spinner no longer stays busy after a failed operation, and the update summary stays visible.
- Remaining Greek/English-only interface messages are now available in all 14 languages.
- Shared Opsis.UI WPF card contract and common immutable palette brush aliases preserve all existing themes and skins; selected-card inventory avoids unnecessary queries in unselected subpages. CI 46880056392 passed source regressions, not final visual acceptance.
- Current multimedia/help catalogue refers to Opsis Media Suite; registry and duplicate-review guidance now reflects conservative deletion and unknown-state policies in all 14 app languages. Historical released entries are preserved.

- Demand-driven feature lifecycle, bounded work coordination, registry/service/power recovery journals, driver signer checks, and recovery safeguards. See ROADMAP.md and the cumulative pass log for exact scope and limitations.
- .NET 11 candidate validated on Windows Server 2022/2025; Partclone and raw copy fixtures on disposable loops, six Linux userlands, and installer smoke/upgrade scenarios passed at 7960011c. No physical bare-metal restore or final 7.1.0 publication.
- Restored version history 7.0.0 and 6.9.12 in 14 languages. Current development metadata is 7.1.0-rc.1; Help displays the actual prerelease and a localized candidate summary separately from released history. No final 7.1.0 publication until acceptance.
- Appearance: 20 standalone themes and five skins, each with light/dark palettes; explicit startup selection and session-only preview are kept separate. The 14 installer language entries include Turkish; packaging validation remains pending.

## v7.0.0 — Windows system backup and migration
- Offline Linux Live expert raw disk cloner `tools/recovery/gearwin_clone.py`: whole-disk identity/space/mount/swap checks, two typed destructive confirmations, full SHA-256 clone verification. GUI exports the recovery kit ZIP and installer includes the script/manual. **Physical disk/boot restore unverified.**
- Read-only Windows RE status (`reagentc /info`) available in the backup card.
- Windows system image backup uses `-vssCopy` and queries the selected backup catalog on completion; successful catalog access is not proof of restored system boot.
- Linux runner safety tests and Windows installer smoke tests verify source and packaged recovery assets. Full SSD host-write and cloned-Windows boot tests still require disposable physical/UEFI VM hardware.


- System image backup validates the selected disk and displays the backup catalog for the selected volume.
- The recovery card links to Windows system image recovery and Clonezilla Live disk-to-disk guides.
- The source includes the Windows/Linux migration CLI for read-only application inventory and package planning.
- Folder preflight and installed app export now appear immediately below System Image Backup in System > Tools. The folder preflight uses a bounded read-only metadata scan; the JSON app list uses the shared migration core.
- Installer tests pass on GitHub Windows 2022/2025 VMs, but system image recovery, disk cloning/boot, SSD write benchmarks and real hardware remain unverified; Windows GUI does not directly perform raw disk-to-disk copying or file transfer; the offline expert kit is separate.

## v6.9.12 — Migration to .NET 11

- Updated desktop and migration framework/SDK, self-contained packaging and aligned dependencies. Physical Windows client acceptance is separate from hosted VM tests.

## v6.9.11 — GitHub account rename (giorstergiopoulos-design to gs-applabs)

- All update, catalog, README, installer, license, Company/Publisher/Copyright/RepositoryUrl and CI references now use **gs-applabs**. Trusted-URL checks (self-update download prefix, release page, suite catalog owner) accept BOTH names, so older versions and GitHub redirects keep working. Earlier CHANGELOG entries are left as written.
- New test that no current file still points at the old name outside the explicit legacy-compatibility constants.
- NOT VERIFIED on a real Windows PC / real GitHub: an update from a published older version after the account rename.

## v6.9.10 — ViVeTool hardening, Help history order

- **ViVeTool download**: exact GitHub host check (`IsGitHubHost`; the old `EndsWith("github.com")` also accepted `evilgithub.com`) and the SHA-256 digest published by the GitHub API is verified before the zip is opened (skipped only when the API gives no digest).
- **Driver catalog**: the update id must be a GUID (`Guid.TryParseExact(..., "D")`) before it is used in the request body.
- **Help → Version History**: the duplicate 6.9.0 summary card shown above 6.9.9 was removed; order is newest first (test added).
- Tests: WelcomeSuiteWindowTests "Cannot set Owner" in the full suite fixed by an explicit ShutdownMode in the test host (see PROJECT_STATE.md).
- NOT VERIFIED: live ViVeTool download and the Help window on a real Windows PC.

## v6.9.9 — Self-update review

- **Likely cause of "the update downloads but does not install"** (found by reading the path end to end): since 6.9.7 the setup runs `taskkill /F /T /IM GearWin.exe` before the mutex check; the in-app update starts the setup as a CHILD of GearWin.exe, so `/T` could kill the setup together with the program. Removed `/T` (test: the script must not use it). Not reproduced on a real machine before the fix; the new CI scenario below is the check.
- **`last-update.log`**: the in-app update now starts the setup with `/LOG` into the protected update folder (`%ProgramData%\GearWin\Update\last-update.log`, kept when the next download clears the folder), so a failed install can be diagnosed.
- **installer-e2e scenario `in-app`** (GitHub runner): installs the new setup, then the RUNNING program starts the staged setup through the real update code (`--e2e-self-update`, honoured only on a GitHub runner and only for a file inside the admin-only update folder); the check waits for a complete `last-update.log`, "Installation process succeeded", no abort, and that the program was started again (`/RELAUNCH=1`). The existing `from-latest` scenario installs a newer version over a running old one with /VERYSILENT, not through the in-app code.
- Path reviewed: asset name pattern and github.com/<owner>/<repo>/releases/download prefix only; SHA-256 from the GitHub digest is mandatory (without it only the release page opens); download into the admin-only folder; hash mismatch deletes the file; needs the program to be elevated (no extra UAC prompt then); AppId unchanged ({B7B4D3B0-...}) so the setup upgrades in place.
- NOT VERIFIED: a real update from the published 6.9.8 to a newer release on a real PC (UAC, SmartScreen); the fix is exercised only by the runner scenario.

## v6.9.8 — Update flow, SDIO sources, lighter scans

- **Rescan after an update**: when an update run ends, the gear shows "Rescan" (tooltip) and does the full scan if the user stays on the tab; leaving the tab restores the normal state. The Home update counters (apps / Windows / drivers) are refreshed after every installed item, not only after a scan.
- **One result pop-up** with the right counts per category ("Apps: 2 / 3", "Windows: 1 / 1", "Drivers: 0 / 1" plus the failed names, Store and restart notes). All confirmations come first, then everything runs, then one message (before: a separate pop-up per category, and Windows-only runs reported 0).
- **SDIO and Dell Command Update results are rows of the list** with a source label (SDIO / Dell Command Update), like the Windows Update, Update Catalog and AMD/NVIDIA rows. SDIO is a single row "Driver packs available (SDIO)" that opens the report; per-driver SDIO rows are NOT implemented (the report format could not be checked here: SDIO is not installed on this machine).
- Export / import list of apps: buttons and status text centered in the card.
- **Icons**: Edge and Teams used the generic microsoft.com favicon; they now use their own hosts (checked: the favicon service returns distinct icons). PowerToys has no distinct official site, so it keeps the generic Microsoft icon (open).
- **Cheap resource fixes (section 7)**: large-file scan streams and keeps only the top 50; duplicate scan compares the first 64 KB before hashing whole files; file enumeration is lazy; services list uses one WMI query; startup-delay estimate uses one process snapshot (disposed); disk benchmark writes the same 256 MiB in 4 MiB chunks from one buffer; fuzzy search uses two rows instead of a 2-D table.
- **Shortcuts check (section 0B.2)**: GearWin has one global shortcut, Win+Shift+V (clipboard history; Win+V is the Windows one). The registration result was ignored; now, if another program holds it, the status bar says so (14 languages). Local shortcuts Ctrl+1..9 (tabs) do not collide with Windows defaults.
- Tests: rescan state, one-summary counts, Edge/Teams icon sources, top-50 and partial-hash scans.
- NOT VERIFIED: the update run and the rescan state in the real window (unit-tested state logic and the existing 14-language GUI test only), SDIO rows with a real SDIO report, the real icons in the app (only favicon service responses were compared), CPU/RAM effect of the scan changes (no measurement).

## v6.9.7 — Repo and release hygiene

- **No traces in release files**: deterministic build (`Deterministic`, `ContinuousIntegrationBuild`, `DeterministicSourcePaths`, `PathMap`), no PDB in Release/publish output; tracked documents and tests no longer contain personal paths or user names. New tests scan the build output and all tracked text files for personal paths/names/e-mail.
- **Release information**: every GearWin executable/DLL carries Company, Product, Description, Copyright, Authors, repository URL and File/Assembly version (publisher "giorstergiopoulos-design"); the installer has the same publisher, URLs and version info. Test reads the version info.
- **Inno Setup 7 required**: the installer script stops with an error on older compilers; `tools/ci-install-inno.ps1` installs Inno Setup 7.1.1 from the official release (github.com/jrsoftware/issrc) after checking its pinned SHA-256 (same file as winget `JRSoftware.InnoSetup.7`).
- **No hidden PowerShell with `-ExecutionPolicy Bypass`** in the installer and the self-update: the installer's "start with Windows" task now runs `GearWin.exe --enable-tray-autostart` (headless, no UI) instead of `SetAutostart.ps1` (removed); the in-app update starts the downloaded installer directly (`/SILENT ... /RELAUNCH=1`, SHA-256 check unchanged) and the installer relaunches the program when it is done. (The app still uses PowerShell for Windows administration tasks, with `-EncodedCommand`.)
- **Licence**: `LICENSE` is the standard MIT text (recognised by GitHub as MIT), copyright holder giorstergiopoulos-design; `PackageLicenseExpression` MIT; README explains it; installer licence texts (13 languages) and the in-app licence text updated.
- **Removed `reference/`** (a full copy of the MIT-licensed upstream tool Windows Maintenance Tool, 44,000 lines). gitleaks had flagged `$clientSecret` in `reference/WMT-GUI.ps1`: it is the public GOG Galaxy client_id/client_secret pair that every third-party GOG client uses (Lutris, Heroic, comet embed the same client_id) - it belongs to GOG/upstream, NOT to this project, so there is nothing of ours to revoke. The file stays in git history (commit 1978e9e), so `.gitleaks.toml` allow-lists exactly that path. `reference/` is now in `.gitignore`.
- Git identity for new commits: giorstergiopoulos-design (noreply address).
- In-app version history and tests extended for 6.9.7 (14 languages).
- NOT VERIFIED: the security-scan workflow was not re-run on this version (needs a push and a published release), Defender false-positive check on the new installer, the update-then-relaunch path on a real machine.

## v6.9.6 — Update manager: one action button at a time

- **Fix:** after a scan both the gear "Scan" button and the "Update" (down arrow + dash) button were shown together. Now exactly one is visible: before any scan or with no results (also after an error or a cancel) only "Scan"; while scanning only the gear (in progress); once the result list is shown only "Update"; while updating only "Update" (in progress, disabled). One function (`DecideActionButtons`) decides, used by every state change.
- **In-app version history and help**: Help > Version history now lists 6.7.0, 6.7.1, 6.8.0 and 6.9.0 - 6.9.6 (there is no 6.7.2 in this changelog), and Help has two new cards (Update manager, Performance levels), all in 14 languages. New test: every CHANGELOG version from 6.7.0 must exist in the in-app history in every language, be shown in the help window and not be an English leftover (from 6.9.7 on, a new CHANGELOG entry needs its `VerHist_vXYZ` texts).
- Tests: the state table (6 cases) and the real window in all 14 languages (Arabic RTL included) through initial, scanning, results, updating, re-scan with old results, and empty results.

## v6.9.5 — Single-row tabs, silent uninstall no longer hangs

- **Main tabs stay on ONE row** (the two-row wrap of 6.9.3 is gone) and every tab keeps its label: when the strip is too narrow the padding, gaps and font shrink step by step (18/13 px down to 0/9 px); horizontal scrolling remains only as a last resort. Verified with the clipping probe in all 14 languages at the minimum window width (946 px).
- **Installer: silent uninstall hang fixed.** The uninstaller asked "restore Windows settings?" in a message box even with `/VERYSILENT`, so unattended uninstalls (and the installer-e2e CI) waited forever. Silent uninstall now never asks; it restores the tweaks only with `/RESETTWEAKS=1`. Interactive uninstall is unchanged (still asks).
- `tools/e2e-installer.ps1`: every setup/uninstall step has a 4-minute timeout (it no longer waits for helper processes), a hang is reported as a failure with the log kept as artifact; job timeout 15 min; the runner may be detected as Low or Balanced (hosted runners have 4 vCPU / 16 GB, the log showed Balanced).
- **Installer: silent upgrade while the program is running** (found by the installer-e2e): the setup aborted with exit code 1 on the "close the program" prompt; with `/VERYSILENT` it now closes the program itself first. The interactive setup keeps its dialog.
- Test: the installer script must check `UninstallSilent` before showing the message box.

## v6.9.4 — Performance levels, installer end-to-end CI, progress per category

- **Performance levels** (`PerformanceProfileService`): the app detects RAM, logical cores and battery/power saver (no WMI, no sensors at start-up) and picks Low / Balanced / High (Low: < 8 GB RAM, <= 2 cores, or on battery with power saver; High: >= 8 cores and >= 16 GB on AC). One table per tier: parallel scans (1 / 2 / 3 - on Low "Scan" runs apps/Windows and then drivers instead of both at once), animations and the tab fade (off on Low), Home refresh interval (4 s / 2 s / 1 s). Setting **Settings > Performance level: Automatic / Low / Balanced / High** shows what was detected and why; `GEARWIN_FORCE_TIER=Low|Balanced|High` overrides everything (CI/tests). **Automatic downgrade**: CPU above 85 % for 10 s lowers the level by one (at most two), 30 s below 50 % raises it again (hysteresis). Every feature stays available on every level. One line "Performance tier: ..." is written to `%LocalAppData%\OptimizerWpf\performance.log` at start-up.
- **Installer end-to-end CI** (`.github/workflows/installer-e2e.yml`, `tools/e2e-installer.ps1`, free standard windows-2022/2025 runners only): builds the setup, installs the newest published release, starts it and upgrades while it runs, checks Program Files / registry / shortcuts / one copy, starts the program (detected tier = Low on the 2-vCPU runner, then every forced tier), uninstalls and checks leftovers. Not run yet - it needs to be pushed to GitHub (builds before 6.9.4 have no performance log, those checks are reported as NOT VERIFIED).
- **Progress per category** while updating: the status bar shows "Apps 2/5: name" / "Windows 1/2: name" next to the existing "Drivers i/n".
- Vivetool: unchanged (still no verified online source of feature IDs).
- Tests: 349 (performance table, tier choice from simulated specs, forced > setting > detected, governor hysteresis, detection never throws). Not verified: the real downgrade under load, battery detection on a laptop, the new settings row visually.

## v6.9.3 — Update Manager layout, tab labels

- **Renamed "Update Manager"** (card title, section, sub-page, Help tab map; 14 languages).
- **Vendor drop-down fixed**: it listed only "All vendors"; it now lists the real vendors of all results (winget id prefix for apps, manufacturer for Windows Update drivers, the first part of the title for Update Catalog drivers) and filters apps and drivers.
- **Layout**: "Update selected" and "Check updates via Microsoft Store" sit on the same row as the All/Apps/Windows/Drivers filters; "Select all" is at the top of the results list (it also selects drivers); "Driver install history" and "Install SDI core" sit next to the vendor drop-down (the SDI button shows only while SDIO is missing); the **"Device driver updates" frame is gone** (the Dell/SDIO/OEM notes and the SDI download/integrate buttons moved under the filters).
- **Buttons**: the round **Scan** button with the gear now scans apps, Windows and drivers; once results exist the round **Update** button (down arrow + bar) appears next to it and installs the selected rows.
- **Tab descriptions no longer disappear**: when the tab strip was too narrow it hid every label except the active tab's; the strip now wraps to a second row instead (labels always visible). Flow is left-to-right except Arabic (right-to-left) - covered by a test in all 14 languages at the minimum window width; the same test checks that filters and action buttons share one row.
- Probe: 5994 button texts examined in all 14 languages, 0 clipped. Tests: 337.
- **Not done**: the hardware performance tiers of TASKS-MASTER 16-B for GearWin (number of parallel scans / animation levels) - not started.

## v6.9.2 — Dark/DPI verification, wording of the new texts

- **UiClippingProbe verified in dark mode and at 150 % / 200 %** (`GEARWIN_UIPROBE_DARK=1`, `GEARWIN_UIPROBE_SCALE=1.5|2`; the probe now toggles dark mode instead of looking a theme up by name, and simulates DPI by narrowing the window to 1/scale DIP, clamped by the window's minimum width of 946 px): 740 / 662 / 662 button texts examined on every tab and sub-page (en, el, de; el, de at the scaled sizes), **0 clipped texts, 0 cut tabs**. At 200 % the window cannot get narrower than its minimum, so the 150 % and 200 % runs examine the same minimum-width layout. Not covered: real per-monitor DPI rendering (font hinting), only layout widths.
- **Wording check of the new texts (6.6-6.9.1, 108 keys x 14 languages)**: automated checks for missing languages, placeholder mismatches, double/trailing spaces, unbalanced brackets/guillemets, spaces before punctuation, stray Latin words in Greek/Russian; fixed 3 Greek strings (git repos, Vivetool note, version history). A native-speaker review of the machine-quality translations is still recommended.
- README: dark-theme screenshot of the updater.

## v6.9.1 — Driver safety, driver filters, status bar, password manager

- **Before every driver install** (single, catalogue or "Update selected"): restore point + `pnputil /export-driver` copy of the current third-party drivers to `%ProgramData%\\GearWin\\DriverExports\\<timestamp>` (last 3 kept).
- **Driver filters** in the unified updater: preview/beta/insider/non-WHQL drivers are hidden unless "Show preview/beta/non-WHQL" is ticked; vendor drop-down (vendor known for Windows Update drivers). **Update selected now includes drivers** (Windows Update and catalogue rows; one confirmation, sequential, progress "Drivers i/n: name" in the status bar, result in the status bar and the driver history).
- **Status bar** no longer freezes (driver scan scope, awaited Windows Update driver installs, final result text, 3-hour expiry of unclosed entries); one list with a heading per category; password manager: export to .txt + password lock; Help version history (these four were committed after the 6.9.0 build was made).
- Tests: 335. **Not done** (decision needed / no budget): grammar/spelling pass of the 14 languages (native review needed), dark-theme screenshot of the updater (the probe's theme name did not resolve), 150/200 % DPI run, per-category progress for the apps/Windows part (only drivers have "i/n"); Vivetool unchanged (no verified source).

## v6.9.0 — Unified updater, git repos, SDI, System tab, one guide, accessibility, repo hygiene

- **Status bar no longer freezes** (user report): the driver scan called `SetBusy` for every device it checked but ended with only two `SetIdle`, so "Checking catalogue: ..." stayed in the status bar forever. It now uses one status *scope* (`StatusService.BeginScope`: one message that is updated and ended exactly once, with the result as final text, e.g. "3 driver updates found"); entries that were never closed expire after 3 hours; Windows Update driver installs are now awaited (they used to be fire-and-forget, so the card kept saying "Installing..." forever) and report success/failure in the card and the status bar.
- **Updater list**: one list with a divider/heading per category (Apps / Windows / Drivers, with counts) in addition to the filter chips; no separate frames or buttons per category.
- **Password manager**: **Export to .txt** (plain text, explicit warning, asks the lock password again when a lock is set) and **Lock with password** (salted PBKDF2-SHA256 hash in the settings; the password is asked every time the manager opens, before anything is read from the browsers; wrong attempts are delayed; "Remove lock" needs the password). The lock protects opening/exporting from someone at your screen; it does not encrypt the browsers' own stores.
- **Version history** in Help updated (6.7-6.9 entry in 14 languages).
- **One updater** (user request): Updates & Apps › Updates is a single page with ONE big round scan button that checks apps (+ git repos), Windows and drivers together and shows everything in ONE list with filter chips (All / Apps / Windows / Drivers, with counts) and a source badge per row; apps and Windows rows are updated with one "Update selected" (confirmation + restore point before Windows updates), driver rows keep their own action button (WU install, catalogue install with hash check, vendor download page). State survives tab switches (ScanState), scans are single-flight, Cancel kills the tools. The separate Drivers sub-page is gone; the driver card keeps its scan as a secondary action.
- **SDI: download and integrate** (user request): once SDIO is installed the driver card shows **Download SDI data** (script: `init`, `checkupdates`, `get indexes`, `get driverpacks updates` - never installs) and **Integrate drivers (SDI)...** (script: `select missing better`, `enableinstall on`, `install`; confirmation + restore point first; scripts are written to the admin-only `%ProgramData%\GearWin\Sdio` folder; logs in `%LocalAppData%\OptimizerWpf\sdio-logs`). The command set comes from SDI's published example script and was **NOT run against a real SDIO here** - verify on a test PC before relying on it.
- **Guides merged**: the old first-run tutorial (`OnboardingWindow`) is gone; the welcome guide is now the only guide (first start, Help, tray, classic menu) and has the language/theme step on its last page. 20 unused `Onb_*` keys removed in 14 languages.
- **Updater**: per-row **Ignore** + "Ignored (n)" button that lists and restores them (stored in settings); **Cancel** really stops a scan (external tools are killed, providers check the token), 8-minute overall limit, "Last scanned: HH:mm:ss"; scan-provider failures are logged to the crash log instead of swallowed; optional **Windows updates in the nightly task** (never restarts).
- **Tabs**: Health timeline moved to Health & Repair › Repair; fonts (10 more fonts from Fontsource, Bunny Fonts, GitHub, Braille Institute) moved to System › Tools; Help tab map rewritten for the real 7 tabs (14 languages).
- **UWP manager** redesigned: search box, automatic scan on open, card rows with version/architecture.
- **Accessibility**: tab buttons and every toggle switch now have UI Automation names (toggles are labelled by the text of their row); visible keyboard focus ring on pill/chip/flat buttons; a test walks every tab and sub-page and fails on unnamed buttons/toggles/tabs.
- **Robustness**: the desktop widget no longer starts overlapping network checks and no longer lets an exception escape its async-void refresh; `async void` and blocking `.Result/.Wait` were audited (all remaining `async void` are event handlers; no blocking waits on the UI thread; all `HttpClient` have timeouts).
- **Home**: the "empty area" above the CPU/GPU/RAM/disk cards in probe screenshots was the tile images not resolving in the test host (relative pack URI); they now use `/GearWin;component/Assets/...`. No layout change was needed in the real app.
- **Repo hygiene**: removed the old `2.8.2/` snapshot folder, the unreferenced `images/` (AI pictures, 7 MB) and `sdio.cfg`, the stray `*_wpftmp.csproj`; the old `screenshots/` were replaced by `docs/img/` (new screenshots, `icon.png`, `social-preview.png` 1280x640). README rewritten for 7 tabs with SHA-256 verification steps and privacy note in both languages. `reference/WMT-GUI.ps1` and `Optimizer.ps1` were kept (still cited by code comments/README).
- Tests: 335 (new: accessible names, git repos, ignore list, cancellation, UWP parsing, fonts, merged tabs).
- **Not done / needs a decision**: Vivetool "update feature list" (no verified online source of feature IDs; the curated list and the per-feature state check remain), full grammar/spelling pass of the 14 languages (only the strings added in 6.6-6.9 were written carefully; native review recommended, especially de/fr/es/it/pt/tr/ar/hi/ko/ja/zh/ru machine-quality text), progress per source in the updater (only overall status + cancel), per-DPI (150/200 %) clipping run, UWP window screenshot.

- **Git repositories in the app updater**: choose a folder ("Git repos folder…"); repos up to 3 levels deep are fetched and listed as `git` rows ("+N commits"); the update is `git pull --ff-only` only (never merge/rebase/force, no prompts, 40 s timeout per command, paths validated). Real fetch/pull round trip covered by a test.
- **SDI core**: when Snappy Driver Installer Origin is missing the driver card offers "Install SDI core (winget)" (fixed package id `GlennDelahoy.SnappyDriverInstallerOrigin`, confirmation first; SDIO is used scan-only as before).
- **Tab merge**: "Backup & Reports" (Advanced) is gone: Reports, Backups and Tools are on System › Tools; Devices (displays, audio, camera/microphone) and Codecs now sit under System › Information; Games & Media keeps only Games. Old tags (`Advanced#N`, `System#2`, `GamesMedia#1`) were remapped in the search index/Health Check/shortcuts; the first-run tutorial lost the two slides of removed tabs; welcome-guide text updated in 14 languages. 7 tabs.
- **Installer**: already machine-wide (Program Files, admin, 64-bit); GearWin never had a per-user install, so there is nothing to migrate or remove.
- Tests: 323.
- **Installer**: custom wizard images with the GearWin icon (Welcome/Finish 164x314 up to 328x628, header 55 up to 110 px, 100/125/150/200 % DPI, no text in the images; `installer/make_wizard_images.py`). Machine-wide install (Program Files, admin, 64-bit) was already the case and GearWin never had a per-user install, so there is nothing to migrate.
- **Drivers**: install history (last 100: time, driver, source, result) behind "Driver install history"; a restore point is now also created before Windows Update driver installs (the catalogue path already had it).
- **Vivetool**: the feature-ID list stays built in; the window now says so (no verified online source exists) and "Refresh all" checks which IDs exist on this Windows build.
- **Not done / needs a decision**: automatic `pnputil /export-driver` before each driver install (the existing driver backup card does it on demand), driver filters (preview/beta/non-WHQL, per vendor/class), "Update selected" for driver rows, per-category progress in the updater (overall status + cancel only), full grammar/spelling pass of the 14 languages (native review recommended), 150/200 % DPI clipping run, dark-theme screenshot of the updater (the probe theme name did not resolve), UWP window screenshot, real-SDIO run of the new buttons. The 6 GUI tests that need a realised desktop fail while the desktop is locked/busy (they passed in earlier runs of this release).

## v6.8.0 — Tabs merged, one scan button, uninstall, Windows features list

- **"Cleanup & Performance" merged into "Health & Repair"**: the tab now has Repair | Performance | Cleanup | Startup. The old `Optimization#N` tags (tray, Health Check, PC Manager quick cards, search index, Ctrl+3) redirect to `Health#N+1`. 8 tabs instead of 9; the welcome-guide text (14 languages) was updated to the new tab names.
- **Uniform card spacing**: after tab composition every page now gets the same 16 px between cards (the first card has none), also between views of one page (`TabLayout.NormalizeSpacing`).
- **One scan for updates**: "Scan everything (apps, Windows, drivers)" starts the app scan (which already lists Windows Update items) and the driver scan together; single-flight kept.
- **Uninstall from the update list** (winget, pip, npm/pnpm global, choco, scoop, gem, cargo, dotnet tool — also AI agents installed that way): per-row button with explicit confirmation, id whitelist as for upgrades; Windows Update and Store rows have no uninstall.
- **Windows optional features**: the list with each feature's state is now always shown (loaded automatically the first time, silent on failure).
- Tests: +9 (uninstall commands/unsafe ids, Health sub-pages, no Optimization nav item).
- **Remaining for 6.8.1** (not done): system updates inside the nightly task (kept out on purpose: restarts), SDI core download for the driver updater, git-repo update detection, Vivetool "update feature list" (needs a verified online source of feature IDs), UWP view redesign, fonts/devices/health-timeline/codecs/reports re-grouping, merging the two guides, accessibility names, async-void/blocking-wait audit, README screenshots, repo-hygiene pass, grammar pass of the 14 languages.

## v6.7.1 — Update popup like the Crawler's

- New-version notice is now a small popup (bottom right, never steals focus) with the same buttons and messages as Opsis News Crawler: **Install** (Settings > GearWin update, SHA-256 mandatory, explicit confirmation; release page when the release has no digest), **Later**, **Skip this version** (never announced again, nor any older one) and **What's new** (release page), plus the tray balloon. Check/ETag/once-per-version/full-screen deferral unchanged from 6.6.0. New strings in 14 languages, new test for the skip rule (306 tests).
- NOT done in 6.7.1 (carry over): system updates together with the updater, updater progress/cancel/filters/ignore list, "Cleanup & Performance" into "Health & Repair", card spacing, SDI core download, winget uninstall, git-repo updates, Vivetool list button, UWP view, Windows-features list, fonts/devices/timeline/codecs/reports regrouping, merging the two guides, keep-alive tab pages, accessibility names, README screenshots, async-void/blocking-wait audit, repo hygiene, grammar pass. Not verified live: the popup in the real app (only built and unit-tested).

## v6.7.0 — Media converter removed

- **Removed the video/audio converter** (user decision: conversion now lives in Opsis Media Player Pro for video/image and Waveframe for audio): the card, `MediaConverterService`/`MediaPreset`/`MediaQuality`, the ffmpeg detection, 28 unused translation keys in all 14 languages and their tests. In its place a "File conversion has moved" card on Games & Multimedia > Media opens "The Opsis family". The Media page keeps the Codecs card; `Help_MediaDesc` no longer mentions ffmpeg (14 languages). The font cards stay for now.
- New test: every app of the suite catalogue resolves to an embedded real icon (>= 64 px).
- Audit: all `new HttpClient` in the code already have a timeout (checked).
- Tests: 305. Installs to Program Files (admin installer) as before.
- **Remaining for 6.7.1** (not done in this release): system updates together with the updater and updater bug fixes (progress/cancel/filters/ignore list), merging "Cleanup & Performance" into "Health & Repair" and card spacing, SDI core download, winget uninstall, git-repo update detection, Vivetool list button, UWP view, Windows-features list, fonts/devices/health-timeline/codecs/reports re-grouping, merging usage and welcome guides, keep-alive tab pages, accessibility names, README screenshots, async-void/blocking-wait audit, repo-hygiene pass, grammar pass of 14 languages.

## v6.6.0 — Welcome guide, Opsis family, new-version notice

- **Welcome guide** (`WelcomeGuideWindow`): 5 short pages, shown once per new major.minor version (per-version "Don't show again", on by default) and from Help / tray / classic menu. Closing it shrinks the card into the window's gear icon (~400 ms; plain fade when Windows animations are off or the render tier is low). On a first install the older detailed tutorial still runs and the guide is skipped for that run.
- **The Opsis family** (`SuiteShowcaseWindow`): one card per app of the suite (animated icon, tagline, capabilities, "Installed vX / Not installed / Update available / You are here", Open / Install / Details). Offered once after the guide, reachable from Help, tray and classic menu. The catalogue (`suite/apps.json` in the Opsis repo) is embedded as a fallback and fetched at most once a day (5 s timeout, https and GitHub hosts only, 256 KB cap, owner pinned, unknown fields ignored). Install downloads only after a confirmation (file, size, source), saves to Downloads, verifies SHA-256 (GitHub `digest` or the `.sha256` asset) and deletes the file on mismatch; the installer is never run by GearWin. Installed state is read-only (known paths + Uninstall registry keys).
- **New-version balloon** (`ReleaseCheckService`): own check ~30 s after start, then every 24 h (before: queued behind the winget/driver/Windows Update scans and repeated on every start). One GET to the GitHub API with ETag, once per version, deferred while a full-screen app/game or presentation is active; click opens Settings (installer with SHA-256) or the release page.
- Reusable classes: `ReleaseVersion`, `OncePerVersionStore`, `SuiteCatalogService`, `InstalledAppDetector`, `GitHubReleaseClient`, `SuiteInstallerService`, `OverlayCardHost`.
- Install-path corrections found in the installer scripts: Opsis `%ProgramFiles%\Opsis - Desktop Customization`, GearWin `%ProgramFiles%\GearWin - Complete PC Care` (both admin installs), Kombos uninstall name is "Κόμβος", Waveframe (NSIS per-user) `%LocalAppData%\Programs\Waveframe`.
- Privacy: the update check and the catalogue fetch are plain GETs to api.github.com / raw.githubusercontent.com, no telemetry.
- Tests: new `SuiteAndReleaseTests` (version comparison, once-per-version store, catalogue validation incl. bad host/oversize/malformed, SHA-256 match/mismatch, installed detection with fakes, ETag/304, balloon rule) and `WelcomeSuiteWindowTests` (text fit of every guide page and the showcase in all 14 languages, closing effect). NOT verified live: a real download of another app's installer, a real newer GearWin release, the balloon as rendered by Windows.

## v6.5.5 — Gaming switches and startup in one place

- **HAGS** (hardware-accelerated GPU scheduling) had two switches for the same registry value with different "off" behaviour: Windows Tweaks > Performance (restores the previous value) and Games > Gaming settings (writes 1). It now lives only in **Games > Gaming settings**. The old tweak definition stays internally, so anything changed from the Tweaks tab earlier is still undone by "Restore all tweaks".
- **Startup:** the startup list (Cleanup & Performance > Startup) has a "Startup Delay" button that opens the Maintenance Center straight on its delayed-start tab, instead of a feature you could only find with Ctrl+J.
- Unchanged on purpose: the *Gaming Mode* bundle (Performance modes) still sets HAGS/Game DVR/network throttling as one action; the individual Game Bar and network-throttling switches stay in Windows Tweaks.
- Tests: 257 (new `GamingStartupGroupingTests`). Not verified live: toggling HAGS (needs administrator and a restart).

## v6.5.4 — Cards regrouped: Games | Media, and a Devices page in System

- **Games & Multimedia** is now two sub-pages: *Games* (library, per-game settings, gaming settings, shader cache, game-save backup) and *Media* (codecs, video/audio converter).
- **Displays, Audio devices and Camera & microphone usage** - cards that have nothing to do with games - moved to **System & Tools > Devices** (new sub-page between Information and Tools). Nothing was removed: every card, button and setting works as before.
- Global search (Ctrl+K) now points to the new pages, the in-app tab map and user guide describe them, and `TabLayoutTests.DeviceCardsMovedFromGamesToSystemDevices` guards the layout.
- Still open (needs a product decision, not changed): the gaming switches that exist in three places, the video/audio converter and the font cards, and the duplicated startup management.

## v6.5.3 — Updaters keep their state, wheel scrolls the list under the mouse, tab strip and text boxes fixed

- **Updaters (apps and drivers):** the scan/install state now lives in a shared `ScanState`, not in the view that is recreated on every tab change. Coming back to the tab shows the running scan (button locked, progress, status text) instead of an idle button, a second scan cannot start while one runs, and the result list is replaced atomically and de-duplicated (source + id) - no more doubled results after checking twice. The driver scan's cancel button works from any view instance.
- **Mouse wheel:** over an inner list (updates, drivers, processes…) the wheel scrolls that list; the page scrolls only when the list is at its end. Root cause: since 6.5.0 every hosted view has its own vertical-scroll-disabled `ScrollViewer` with the forwarding handler, which ran first (events tunnel from outside in) and always handed the wheel to the page. `NestedScrollHelper` now lets a deeper scroller that can still move take it, and forwards only to an ancestor that really scrolls.
- **Tab strip:** when the 9 tabs do not fit (narrow window, 150% scaling), only the selected tab keeps its name (others show the icon + tooltip), so no tab is cut at the right edge.
- **Wide side rail (PC Manager, Windows 11 Settings, Gaming Hub skins):** long labels wrap instead of being cut (Russian "Очистка и производительность", "Безопасность и конфиденциальность").
- **Text boxes / password boxes** are themed (they were unstyled light-grey Windows boxes in dark themes).
- **Status bar:** identical messages from parallel tasks appear once; the spinner no longer stays on if the hardware scan throws; concurrent hardware scans share one run.
- Tests: 252 (new: `ScanStateTests`, `NestedScrollTests` - the wheel test fails on the old helper - and `UiClippingProbeTests`, which opens the real window on every tab and sub-page and reports button text that is cut by its button or tabs cut by the strip; `GEARWIN_UIPROBE_*` environment variables select theme/skin, width, languages, screenshots).

## v6.5.2 — User guide rewritten, missing app logos, thread-safe language/theme switching

- **Help (user guide)** rebuilt around the new tab/sub-page structure (`HelpWindow.xaml`): cards are described on the tab where they live; new entries for RAM release, nightly updates, GearWin self-update, the Reports card, registry backup history and the Home security summary; the maintenance entry lists the real 10 buttons; obsolete per-old-tab section texts (`Help_OptTitle` etc.) removed from all 14 languages.
- **Recommended apps:** the 6 apps without a logo domain (Brave, OBS Studio, Telegram, Everything, ShareX, LibreOffice) now get their logo; all 29 verified with a contact sheet. `EveryRecommendedAppHasALogoSource` keeps it that way.
- **Robustness:** `ThemeManager`/`MainWindow` static event handlers (theme, language, status) now run on the window's own thread instead of throwing when raised from another thread. `LocalizationCoverageTests` checks that every `{tr:Tr ...}` key in the XAML exists in all 14 languages (found no gaps).
- Tests: 245, stable over repeated runs (test parallelisation stays disabled).

## v6.5.1 — Theme button label no longer cut off

- The header "Light Theme"/"Dark Theme" button had a fixed 120 px width; since the 6.4.0 padding fix its label was clipped in Greek ("☀ Φωτεινό Θέμα" needs 126 px) and Russian (122 px). It now sizes to its text (`MinWidth`), and `HeaderLayoutTests` checks all 14 languages in both modes (verified to fail on the old layout).

## v6.5.0 — New tab layout, GitHub self-update, RAM release

- **New 9-tab structure with sub-pages** (`TabLayout.cs`, `CompositeTabView`): Updates & Apps (Updates | Drivers | Apps), Cleanup & Performance (Performance | Cleanup | Startup), Health & Repair, Security & Privacy (Security | Network), Games & Multimedia, Windows Tweaks, Backups & Reports (Reports | Backups & Restore), System & Tools (Information | Tools). Tags are unchanged (shortcuts/tray/settings keep working); the tabs are composed from cards of the existing views, filtered by a per-view section table that `TabLayoutTests` keeps in sync with the XAML. Similar features now live together: all startup items/tasks/services/boot timeline on one page, all backups (restore points, registry, drivers) and reports in one tab. Search, Ctrl+1..9, tray balloons, PC Manager cards, Health Check actions and Onboarding follow the new structure; Help has a tab map.
- **GitHub self-update (Settings › GearWin update):** checks the latest GitHub release, downloads the installer only from the official repository, verifies its SHA-256 against the GitHub digest, installs silently and restarts the app. Optional startup/periodic check with a balloon (once per version). Never runs an unverified file (no digest or no admin rights -> opens the release page instead). `SelfUpdateService`, `SelfUpdateTests`.
- **RAM release (RAMMap equivalent):** `MemoryCleanerService` = empty background working sets + flush modified list + purge standby list through `NtSetSystemInformation` (needs admin; trim-only otherwise), skips the foreground app. Gaming Mode option "Free RAM when enabled" and a "Free RAM now" button, with a real before/after free-memory reading. The elevated purge path could not be exercised from the non-elevated test process (NOT VERIFIED live).
- **System Score buttons now do different things:** Refresh recalculates (guarded against double clicks, shows the update time); Boost = RAM only (no file deletion); Fix All = safe fixes through `QuickCleanService`/restore point with an honest summary (Defender/startup/restart only reported); Full Health Check = detailed staged scan. The "7 days since the last check" reminder is a line in the message list instead of a second "Full Health Check" button.
- **Header fixes:** horizontal modern menu adapts its spacing and keeps language/theme/window buttons on the right (they were pushed out of the window); icon-only buttons use `Padding="0"` (the 6.4.0 template fix had squeezed their icons); language flags redrawn (Korea, Japan) with borders; theme list shows swatches.
- Tests: 242 (default battery runs non-parallel to avoid the `Application` creation race); live UI Automation click-through passed (25 s).

## v6.4.0 — Button padding root cause, grouped modes/reports, new tools

- **Buttons (root cause):** the `FlatButtonStyle`/`AccentButtonStyle` template never applied `Padding`, so every padding value was dead and only explicit Width/Height/MinWidth gave spacing. The template now binds `Padding`; verified by rendering the tabs to images. (The universal `ButtonAutoFit` from 6.3.6 remains as protection against Grid compression.)
- **Update manager button:** while installing, the circular button shows a down arrow with a horizontal line beneath it.
- **Grouping:** Office/Gaming/Ultimate/auto-Gaming/scheduled-maintenance are one "Performance Modes" card; reports (summary TXT/PDF, diagnostics ZIP, battery, systeminfo, problem bundle) are one "Reports & Diagnostics" card; the Optimization tab has section headers (Updates / Drivers / Performance Modes). Removed the duplicate Advanced "System Report" and the 6-line "Deep Diagnostics Report".
- **Gaming Mode:** state persisted (toggles were never initialised, so a tab switch showed "off" while Windows stayed in the mode); restore point + change-journal entry (undoable from the Maintenance Center); switching with Office Mode really disables the other; auto Gaming Mode respects a manual one and no longer restarts Explorer; Game Mode registry value kept in sync with the Games tab; Optimization <-> Games cross-links.
- **New:** security summary card on Home (same `SecurityStatusService` as the Maintenance Center); global search indexes every card of every tab; optional automatic nightly winget app updates (03:30 scheduled task, runs `--auto-updates` headless; Windows Update/drivers/Store apps deliberately excluded); problem-report bundle (`ProblemReportService`, whitelist: crash.log, update-check.log, AppSettings.json + version info; nothing is sent automatically).
- Scheduled maintenance and nightly-update tasks (run with highest privileges) are only created when the executable's folder is not writable by normal users, like the start-with-Windows task.
- 221 tests.

## v6.3.9 — Windows updates in the update list, test isolation

- **Windows Update:** available Windows updates (including optional ones) are now listed in the Optimization tab's update list and installed from there through the Windows Update Agent, mirroring WMT 6.7 (`IsInstalled=0 and IsHidden=0`, `Online=true`; updates already installed since boot and awaiting a restart are counted separately, drivers stay in the driver scan). Verified with a real scan on a machine with 5 pending updates.
- **Root cause of "updates not detected":** the live UI-Automation test clicked every toggle and persisted the result into the user's real `AppSettings.json`, which turned `UpdateNotificationsEnabled` off and silently stopped the automatic check. Tests now use an isolated data folder (`GEARWIN_DATA_DIR`), run the test host without the normal app startup (`GEARWIN_TEST_HOST`), and skip buttons that open native file dialogs.
- **Fix:** tray/clipboard popups no longer throw when closed while losing focus ("...while a Window is closing").
- 219 tests.

## v6.3.8 — Faster tabs, updated libraries, crash log

- **Performance:** the Tweaks tab no longer reads every switch state (registry + `powercfg.exe` processes) synchronously on the UI thread - states are detected in the background; Home builds rows only for pinned tweaks and detects just those.
- **Security:** `Microsoft.Data.Sqlite` 8.0.10 -> 10.0.13 (removes the transitive `SQLitePCLRaw.lib.e_sqlite3` 2.1.6 high-severity advisory GHSA-2m69-gcr7-jv3q); `System.Management` updated; redundant `System.Diagnostics.PerformanceCounter` reference removed.
- **Stability:** unhandled/unobserved exceptions on background threads are written to `%LocalAppData%\OptimizerWpf\crash.log` (256 KB cap) instead of silently ending the process.
- **Start with Windows:** when the executable is in a folder normal users can modify, the message now says so (instead of "make sure the app runs as administrator").
- Tests: deferred-detection tests, live UI-Automation click-through updated for the settings export/import dialogs (216 tests).

## v6.3.7 — Security and memory audit

- **Security (the app runs elevated):** every PowerShell call now uses `-EncodedCommand` (no data inside quoted command lines, no scripts left in `%TEMP%` for an elevated process to run); files consumed by elevated tools (scheduled-task XML, driver packages, default-app XML, script fallbacks) live in `%ProgramData%\GearWin` with an administrators-only ACL; ViVeTool is installed there too and extracted from memory; package ids coming from npm/pip/gem/scoop/etc. are whitelist-validated before they reach `cmd.exe`; cleanup and game-save backup never traverse junctions; the elevated "Start with Windows" task is only registered when the executable's folder is not writable by normal users.
- **Gaming Mode** no longer disables VBS / Memory Integrity (HVCI), and no longer force-enables them when switched off.
- **Memory:** fixed a leak where every button stayed referenced by a static handler table after its view was recreated; the action history (500) and the update-check log (256 KB) are now bounded, and the action history is thread-safe.
- New regression tests for injection payloads, encoded-command round-trip, ACL checks and Gaming Mode (212 tests).
- Known remaining risk: tools found through the user's PATH (ffmpeg, python, npm...) run with the app's elevation.

## v6.3.6 — Games & Multimedia merged, per-game profiles, universal button fit, Store updates

(Also contains the 6.3.5 work: the Games + Multimedia tab merge, Boost button, new converter formats.)

- **Games & Multimedia** are now one tab (9 tabs total). Games: per-game GPU/FSO plus per-game profiles for the global gaming tweaks, launcher-cache cleanup (Steam/Epic), game-save backup (Saved Games + Documents\My Games), GPU-driver freshness hint. Multimedia: third-party codec detection (K-Lite etc.), batch conversion with drag-and-drop, WebM/MKV/OGG/AAC/WAV/FLAC presets with Low/Medium/High quality, live camera/microphone test shortcuts, HDR hint.
- **Home:** Boost button next to the full Health Check; "Cumulative Benefit" folded into the health-score messages.
- **Buttons:** a single `ButtonAutoFit` behavior measures every button's text and padding so a Grid can no longer squeeze it (fixes text touching the button edges, in every language).
- **Updates:** msstore apps are now updated through the Microsoft Store GUI (mechanism taken from WMT 6.7) with a confirmed result; winget failures show the real reason; the automatic check at startup is visible in the status bar and no longer blocked by the first-run wizard or a late-resolving winget path.
- **Drivers:** "Clean Old Drivers" keeps the in-use package first, then the highest version, then the newest date.
- **Popups:** tray/clipboard popups are placed correctly on high-DPI monitors.
- **Platform:** upgraded to .NET 10; installer gained an optional "Start with Windows" task; Maintenance Center sizes its window so all tabs fit on one line.
- Reference script `reference/WMT-GUI.ps1` synced to WMT 6.7.

## v6.2.5 — Unified skin sidebar, window sizing, Classic tabs

- Skins with a vertical bar (PC Manager, Windows 11 Settings, Gaming Hub) share the MotionDesk Studio collapse mechanism: 232/80 px animated width, ‹ › toggle, remembered state (`RailCollapsed`), icon-only with tooltips when collapsed, no clipping scrollbar. Gaming Hub starts collapsed.
- Window width is measured from the widest tab strip across all 14 languages and the strip is centred, so no language scrolls or clips; opacity slider now forces the style change (SWP_FRAMECHANGED), re-applies on first render and verifies the alpha; the settings window finds the main window even when opened from the tray.
- (previous note) Window width is measured from the real tab strip: it ends right after the System tab with the same 24 px gap Home has on the left (not overstretched); tab pills slightly tighter.
- Startup curtain sized from the window's content root, so it matches framed and borderless windows (and DPI-converted gear target).
- Windows Classic shows the tab strip again next to the classic menu; classic Settings menu no longer has a language submenu (Menu/Language opens the settings tab).

## v6.2.0 — Games & Multimedia tabs, new skins, Maintenance & Security Center, startup fixes

(Also contains the 6.1.0 work below. Help, quick tour and shortcuts were updated for the new tabs.)

- **Maintenance & Security Center** (Ctrl+J / Tools menu): security status panel (antivirus, firewall, UAC, Secure Boot, TPM, BitLocker, pending restart), session change list with one-click undo, restore point button, temperature / S.M.A.R.T. alert settings, startup program delay (scheduled task, reversible), one-click system report (.txt/.pdf), shared appearance with MotionDesk Studio.
- **Safety nets:** restore point is ensured before importing tweak profiles, "Optimize" with registry/tweaks, and app uninstall; "Optimize" now shows a preview (dry run) of what will run; every tweak toggle is recorded in the change list.
- **Cancel buttons:** SFC/DISM/chkdsk/WinSxS, driver scan, duplicate finder and disk analysis can be cancelled.
- 🛡 badge on tweaks that change the system (HKLM/services); Ctrl+K opens the global search.
- **New tabs:** *Games* (local library for Steam/Epic/GOG/Ubisoft/Xbox with launch/verify/uninstall, Steam pending-update flag, per-game GPU preference and fullscreen-optimizations toggle, gaming tweaks incl. Game Mode/HAGS/VRR, shader-cache cleanup) and *Multimedia* (displays and refresh rate, audio devices, who used the camera/microphone, HEVC/AV1/VP9/WebP/HEIF extensions, ffmpeg-based converter with cancel). Tab order is now Home, Optimization, Health, Network, Tweaks, Games, Multimedia, Bloatware, Advanced, System (Ctrl+1..9, Ctrl+0).
- **Skins:** PC Manager reworked (Mica palette, wide icon+label navigation, hero Home with health ring/Boost/Health check); new skins Windows 11 Settings (uses your Windows accent colour), Gaming Hub, Office Ribbon. Skin radio buttons kept.
- **Borderless option:** Appearance Settings > "Borderless window" (restart required) keeps the previous custom-frame window with its own minimize/maximize/close buttons; the Classic menu is clickable there too (`IsHitTestVisibleInChrome`).
- **Window & startup fixes:** normal Windows frame restored with real transparency via layered-window alpha (same technique as MotionDesk Studio); start-with-Windows now uses a Task Scheduler task (the Run key silently skips apps that require administrator); update check runs on every launch (waits for network); classic menu Settings now offers Settings/Appearance/Menu/Language submenu; Classic skin menu clicks fixed (they were swallowed by the old custom caption area); 7th shortcut (Maintenance Center) in side/horizontal menu.
- **Tab reorganisation:** System Restore Points and System Image Backup moved from System to Health; Startup Apps, System Services, Duplicate Finder, Folder Lock and Disk Benchmark moved from System to Advanced (hosted as `RecoveryCards` / `PowerToolsCards` user controls). System now only shows information, processes, storage and fonts.
- Ten themes got their own animated background; "Theme Settings" is now "Appearance Settings"; Home's per-category space analysis has its own drive selector.

## v5.3.0 — Renamed to GearWin

The app was renamed to "GearWin" with the subtitle "Complete PC Care" (after checking app-store
listings and trademark registries to avoid colliding with existing products - several earlier
candidates turned out to already be taken by real, similarly-purposed apps). The executable, window
titles, tray icon, installer, and license were all updated to match. The code's internal namespace
and the user data folder stay the same, so no existing settings are lost in this update.

## v5.2.0 — Tab Merges, FPS/Widget Fix, MIT+GPL3 License, and More

The software update card in Optimization now has a large circular, animated scan button (like the
driver one) instead of a plain button - the old update shortcuts were removed from Home. The disk
health trend moved to the end of the Health & Maintenance tab. Windows built-in components and
Windows optional features were unified into one card (Apps & Bloat tab), as was duplicate file
finding with the storage tools (System tab). Version History is now a tab inside the Help window -
its sidebar shortcut was replaced with Clipboard History. The Menu and Language tabs in Appearance
Settings were merged into one. Fixed a bug that permanently prevented FPS from showing in the
Desktop/Gaming Widget. The Microsoft PC Manager/Windows Classic skins were removed from the theme
dropdown - they're now selectable only from the Skins tab. The License now also includes the full
text of the GNU GPL v3.0.

## v3.7.0 — Vector Icons & Visual Fixes

Every emoji in the app (card titles, tabs, sidebar, onboarding guide) was replaced with new vector
icons that correctly follow every theme/mode — WPF's `TextBlock` doesn't reliably render color emoji
fonts in this environment, and two earlier font-based fix attempts weren't enough. Fixed the "Orbit"
animated background (now elliptical, angled, and strictly clipped to the tab strip instead of
spilling into content below it). Fixed a "C::" double-colon typo in the storage drives list. New
"System Information" header on the System tab.

## v3.6.0 — Lighter App, Lighter Windows & Visual Additions

New "Lighter Windows" card in Tweaks (disable Background Apps, SysMain/Superfetch, Indexing Options,
one-click Low Resource Profile). "My Device" now caches hardware facts that don't change within a
session. The animated background now also pauses when the window is fully hidden, not just minimized.
Smooth tab-switch fade, a red attention dot on the Health tab when the health score is low, and a
before/after free-space comparison after clearing browser cache.

## v3.5.1 — Visual Fixes: Title Gap, App Theme, Thermometers

More breathing room between the tab strip and the title bar. Fixed a real bug that made the "App
Theme" ComboBox render light-colored in every theme (dark and light alike) instead of its actual
theme color — confirmed via live pixel measurement. Temperature icons (🌡) replaced with vector icons,
correctly colored on every Windows build.

## v3.5.0 — Four Known Gaps Fixed

Tweaks toggles now reflect the real current registry state on load instead of always starting "off".
The pre-driver-install restore point (Microsoft Update Catalog source) is now automatic instead of a
separate prompt. Fixed a real bug in Windows Defender detection on "My Device" (wrong WMI class name).
The "Skins" tab now goes through the translation system.

## v3.4.x — Smart Update, Onboarding Guide, Crash Fixes

First-run onboarding tutorial (one slide per tab), safer uninstall flow, a smart-update mechanism for
the installer (skips reinstalling unchanged files), and fixes for a first-launch crash and an
update-detection bug in the installer.

## v3.3.0 — "My Device" & More Accurate Drive Detection

Full hardware/OS breakdown tab ("My Device": motherboard, CPU, RAM, GPU, drives, network, battery),
plus more accurate drive-type detection.

## v3.0.0 – v3.2.1 — The WPF Port

The application was fully rewritten from PowerShell/WinForms to native WPF/C# (.NET 8) — same feature
set, new foundation. Includes full 4-language translation, telemetry blocking, cloud-storage cleanup
helpers, a memory-freeing tool, and network status on the Home tab.

## Pre-3.0 — Optimizer.ps1 era

Versions 1.0 through 2.8.2 were the original PowerShell + WinForms tool (`Optimizer.ps1`, kept in this
repo for historical reference). That era covered: the initial feature set (1.0–1.3), a modernized menu
and first translations (1.4–1.5), visual themes and animated backgrounds (1.6), stabilization (1.7),
driver tools/health/security features (1.8–1.9), the Home tab and a large tool expansion (2.0), an
integrated menu and multi-source driver updates (2.1–2.6), and real window resizing with final polish
(2.7–2.8.2). Full detail for this era is in the in-app Version History and in `HANDOFF.md`.

## R5 — Notification submission history

Add backward-compatible bool submission API; preserve existing single tray and action callbacks, restore prior callback on submission failure, bound native strings, and record update counts/low disk cooldown only after successful submission.

<!-- R5-CONTINUITY {"id":"R5-GW-NOTIFICATION-SUBMISSION-MARKERS-20261227","baseline":"e665d404c2e959ee2c70c3d60e26b27c8af2210f","requirements":["CORE-04","CORE-05"],"existing":"GearWin already owns the tray icon and update/low disk histories; these markers were written before the tray had accepted the event.","delta":"Add backward-compatible bool submission API; preserve existing single tray and action callbacks, restore prior callback on submission failure, bound native strings, and record update counts/low disk cooldown only after successful submission.","paths":["wpf/OptimizerWpf/Services/TrayIconService.cs","wpf/OptimizerWpf/Services/UpdateNotificationService.cs","wpf/OptimizerWpf.Tests/TrayLifetimeTests.cs","CHANGELOG.md"],"preserve":["Existing update/driver/Windows/disk admission, consent, cooldown, startup behavior","Existing WPF certified pin and user settings","No second popup or icon"],"tests":"Four authored xUnit cases, not run.","limitations":"Shared custom/default channel integration still pending; Windows can suppress accepted submissions. No native build or binary promotion."} -->

## R5 — Exclusive release notification channel

Default to GearWin custom popup with four existing actions, offer Windows as explicit alternative in the existing update settings, persist version only after selected admission, retry unavailable presentation without automatic fallback. Candidate mode uses shared OPSIS.UI WPF router; production remains on existing dependency contract.

<!-- R5-CONTINUITY {"id":"R5-GW-RELEASE-EXCLUSIVE-CHANNEL-20261227","baseline":"149a0d4968cc2420e58cc1c01edabd84cd7c7a35","requirements":["CORE-04","CORE-05"],"existing":"GearWin release check presents both UpdateAnnounceWindow and native balloon, marks version before either submission. New tray acceptance API already committed by concurrent development. Shared WPF candidate c17bea339116c7651959282e7d33dc061433e5f3 exposes framework-neutral NotificationRouter.","delta":"Default to GearWin custom popup with four existing actions, offer Windows as explicit alternative in the existing update settings, persist version only after selected admission, retry unavailable presentation without automatic fallback. Candidate mode uses shared OPSIS.UI WPF router; production remains on existing dependency contract.","paths":["wpf/OptimizerWpf/Services/ReleaseCheckService.cs","wpf/OptimizerWpf/Views/UpdateAnnounceWindow.xaml.cs","wpf/OptimizerWpf/Services/AppSettingsService.cs","wpf/OptimizerWpf/Views/AppearanceSettingsWindow.xaml","wpf/OptimizerWpf/Views/AppearanceSettingsWindow.xaml.cs","wpf/OptimizerWpf.Tests/SuiteAndReleaseTests.cs","CHANGELOG.md"],"preserve":["Existing single NotifyIcon, quiet/fullscreen policy, translations via existing labels, stable version and skip history, installer consent and SHA-256 checks","No new timer, no additional popup or tray icon","Existing production pins and publication gates"],"tests":"Four authored xUnit cases for both channels, refusal/retry and skipped releases; not executed.","limitations":"Native WPF/Windows appearance, final candidate DLL and OS delivery remain unverified. Shared router is wired only in candidate mode until promotion."} -->
