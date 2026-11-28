# GearWin 7.1.0 FINAL development handoff

Frozen RC1: 41cff0db87606c2b8249517f6300caf07e0c6099. Development branch: release/7.1.0-final. Do not merge or publish until final acceptance. The RC1 acceptance matrix (docs/RC1-ACCEPTANCE.md), ROADMAP.md, START_HERE.md, PROJECT_STATE.md, CLAUDE.md and historical mega-pass documentation remain authoritative; this is a delta, not a replacement or a claim of completed scope.

## Implementation delta (authored, not certified)
- 9563414: installer matrix expanded to Windows Server 2022 and 2025 across fresh/from-latest/in-app; SHA-specific source artifacts.
- d3dc27c / d99d2ef / e5bd5d1: composite page failure handling and radio-button navigation regression coverage.
- 68d68bd: backup catalog failure and stale selection guards.
- 5a9d848 / 055d258: ambiguous migration destination matches and platform validation.
- 26bc026 / 62383f2: local Windows CLI installed WinGet verification and shared parser.
- ca6e188 / 9720c23 / 9fe679a / 989c825 / e35a49d: shared folder preflight, actual Windows file-content copy into unique output folder, SHA256 readback, consent/cancellation, CLI and System > Tools GUI integration. No overwrite, move or delete. A failed operation may leave a partial output folder; never treat it as a valid complete backup. This is not a filesystem snapshot or secure adversarial-tree copying primitive: check reparse-point races, hardlinks, concurrent tree mutations, nonlocal filesystem behavior, permissions, and source/destination physical identity before wider acceptance. Linux actual copy deferred until safe special-file handling; Windows ACLs, timestamps, alternate streams, application settings, and boot state not migrated. New messages are EL/EN fallback only, 14-language coverage open.
- No confirmed build/test/installer results for this delta. Do not mark requirements passed.

## Remaining scope (all IDs retained)
E01 cleanup and registry; E02 localization/help; E03 windows/hotkeys; E04 icons/licenses; E05 legacy integration/docs; M01 Store/WUA/drivers; M02 gaming; M03 hardware sensors; M04 selective core and resource governance; M05 security; M06 UI skins/themes/accessibility; H01 migration including data/settings/apps/games/drivers and Linux; H02 backup/clone/restore/boot; H03 exact SHA exhaustive functional/installer tests and independent VM; H04 endurance/CPU/RAM/I/O/SSD; F01 version sync, source/installer and Claude Code handoff. X01 media conversion remains excluded (Media Suite ownership). All RQ01–RQ24, DUP01–DUP09 and historical phases remain in the RC1 matrix, no removals.

## Next implementation priorities
1. Shared Windows packaged application inventory CLI/GUI and explicit scope; portable inventory; Linux safe regular-file copy and post-copy integrity; migration settings/games/drivers.
2. Finish Store update, unified health/cleanup, hardware and gaming functional gaps before final test marathon.
3. Review new transfer code for filesystem races, hardlinks, special objects, long paths, capacity on mounted targets, cancellation and partial-state reporting; add disposable-directory regression cases and no destructive test on real user data.
4. Verify all real controls, provider outcomes, rollback, restore and boot; final release only after same-SHA evidence, version higher than RC1, Inno Setup artifact and hashes. Do not infer success from authored tests or workflow configuration.


## GIGA PASS 09 — implementation delta
- 873febe / f789c03 / 6ffdf8a: shared current-user Windows Store/MSIX scanner and validation; WPF retains its core lease and restricted uninstall path, CLI inventory gains packaged records and explicit selected EXE names. Provider unavailable or incomplete is not proof of empty inventory. Other users, provisioning, optional packages, automated portable discovery remain open.
- 2f102ef / 91b454e / 241ebad: Linux x64 regular-file copy using statx and nonblocking no-follow descriptor validation, mount-aware capacity, .incomplete staging directory renamed on successful copy, CLI help. Linux other architectures, older libc/kernel and nonregular entries not supported; no adversarial directory race safety guarantee. Windows and Linux remain content-only copy, not full profile or boot migration. Preserve the prior H01/H02 acceptance requirements.
- No final certification or installer generated; test Windows, Linux x64, special files, cancellation, mount points, same-size edits, symlink/parent swaps, directory finalization, and current-user package inventory on exact final SHA. Do not equate implementation with test success.


## GIGA PASS 10 — health, cleanup, registry
- 67ef11a, ffc9a34: unified Health Check distinguishes review-only registry findings from cache candidates; invalidates scan state on failure, clears optimization selection after execution, permits retry, cancels cleanup/registry read-only work when closing, links storage finding to cleanup. No automatic registry deletion; dedicated review and backup required.
- 54de9ef, 899e5da, 28a9ece, 335ab47: cancellation through common cleanup estimates and registry scans while keeping existing mutation policy and parameterless callers.
- 89acebd: incomplete antivirus provider evidence remains unknown; WMI restore-point records disposed.
- 2147831: registry cache deletion readback and health snapshot invalidation even on partial failure.
- Action label and scan/result panel reset on retry. All new code remains unverified on Windows; EL/EN fallback localization open, native cancellation/partial scan and mutation readback tests required. E01/E02/M04/M05/H03 remain open, no final release. Other roadmap groups unchanged.


## GIGA PASS 11 — Store, hardware telemetry, gaming and lifecycle
- 6b04574: native installed Store inventory resolves title-only rows to unique exact product IDs; WinGet readback requires explicit msstore source; uncertain dispatched updates do not trigger duplicate fallback.
- 93f1b09: Store UI fallback requires separate consent from the user; ordinary direct-update path preserved. OptimizationView static collection subscriptions detach on Unloaded, and queued dispatch callbacks check IsLoaded; reattach idempotently and rebuild when loaded.
- 5bf58d5, 85ca566, 05ea8fc: hottest confirmed GPU across vendors, recognized voltage sensor names only, stale or nonfinite readings rejected; unavailable native vendor providers retried on demand with 60s cooldown, no new timers. Voltage remains one recognized GPU reading and is not guaranteed to correspond to the hottest GPU.
- c52d513: storage descriptor size/version and composite index ambiguity checks; selected volume mapping rechecked after direct and fallback reads.
- 345b726: automatic gaming profile revalidates exact foreground process identity just before apply; disabled timer stops and attempts journal recovery.
- Remaining: real consumer Microsoft Store native CLI/WinGet acceptance, explicit fallback paths, multi-GPU and physical hardware identity/temperature/voltage on actual devices, gaming profile rollback and ownership on real games, localization of new consent, memory/endurance and full same-SHA certification. CPU/RAM sensors may legitimately be unavailable with unsupported hardware/HVCI; no fabricated readings or security bypass. All prior open requirements and installer gates retained.


## GIGA PASS 12 — offline restore, backup, appearance lifecycle and clipboard
- 806c761 / 7c93f30: clipboard hook/hotkey/listener registration rolls back partial acquisition; ignores stale HWND messages; migrates valid legacy plaintext history to current-user DPAPI on opt-in activation (debounced existing persistence timer). No new permanent worker. Native hotkey conflict, registration failures and privacy migration must be tested on exact SHA.
- f586a82 / d2c2018 / ffb03b6: system-image destination must be ready NTFS on independently identified separate physical disk; unknown partition state, incomplete recovery metadata and stale recovery-view completions fail closed. Backup process continues if user navigates away. Actual first-catalog and WinRE boot restore still open. No assurance of a restorable Windows image.
- 7cf16e6: idempotent window theme and background attachment, native chrome reapply when handle already exists, owner events released on unload, animations pause in hidden/inactive/flat-skin views and resume only on demand. Full OpsisUI6 skins, theme, RTL, DPI and accessibility acceptance open.
- 9fb39ce / 477edbd: experimental Partclone restore-plan and restore CLI in existing offline kit. Newly created manifests record source capacity and logical sector; older manifests remain verification-only. Target must be an offline physical partition with equal capacity/sector; image volume must be separately mounted and root-controlled; require trusted tools, hash and checker, two confirmations, exclusive target claim, revalidated topology and readback filesystem signature. Restore overwrites target; no rollback, resize, whole-disk GPT/EFI repair or used-block/boot verification. Do not execute on real data until disposable loop and physical VM testing proves compatibility; a Partclone build may reject fd-path restore or require a different safe invocation, no bypass.
- e8b4d69: SHA256 validation of each ZIP entry against source bytes, rejects unsafe source/destination paths; original kit remains staged publication.
- f931c52 / 442e062: existing Recovery card now identifies offline clone/restore kit and its instructions. No new in-Windows destructive disk action. New UI messages EL/EN fallback; full 14-language translation open.
- No build, final acceptance, installer or destructive disk test performed in this pass. All E01–F01 and previous roadmap requirements remain open until evidence; final test marathon follows functionality implementation, not vice versa.


## GIGA PASS 13 — game saves recovery, selected profile bundle and drivers
- 88edbe6 / f873249 / 9972e51 / 682855d / e86fae5: shared ArchiveRecovery extracts ZIP into a new unique staging folder, validates entry path segments, file types, case aliases and duplicate paths, limits count and expanded bytes, checks available capacity and hashes recovered contents. GUI game save card and CLI recover-archive exposed, no automatic overwrite of live saves. Generic archive bytes are not authenticated; review contents before using them. Incomplete folders retained. Ancestor checks are defense in depth, not race-proof handle-based traversal.
- 189d225 / 14e59db / d30de68 / e5fe41f / a981a80: common path and space helpers; selected profile bundle copies up to 16 explicitly chosen folders, rejects duplicate/overlapping roots, checks aggregate space and file limits, stages each folder via existing FileTransfer, adds a manifest with labels/counts/bytes (no absolute source paths), publishes under new unique folder. CLI copy-profile and existing System Tools transfer card; explicit consent/cancellation. No automatic discovery of credentials, no registry or live settings import, no complete application/game migration. User-selected data can contain secrets; bundle is not encrypted.
- 6095599 / 13ba71f: manual driver export uses same pnputil route as pre-install exports, unique output staging, INF validation, no overwrite. Manual restore checks ordinary local tree and INF list, requires existing restore guard and current driver export before taking mutation lease; exact INF invocation; reports possible partial changes and tool completion vs per-device driver verification. No guarantee of full driver restoration, Windows still controls signature and ranking, no automatic cross-OS driver transplant. No forced timeout termination of a running driver install.
- Still required: all earlier acceptance IDs, full localization (new labels EL/EN), native app-settings mapping/import by explicitly supported application, game launcher-specific saves and cross-platform equivalents, verified driver package manifest/signatures and actual per-device restoration, hardlink/TOCTOU security, all same-SHA Windows/Linux tests, installer and independent restore/boot validation. No CI/build or final installer certified in this pass.
