# GearWin 7.5.0 — PASS 25 residual inventory

Frozen source candidate [8e585f24](https://github.com/gs-applabs/GearWin/commit/8e585f24ef289108b2364e8fba7e0bbea7d5f1fe). Scope: known outstanding work based on PASS 24 ledger and targeted source review in PASS 25. This is not a claim of exhaustive semantic coverage, compilation or native certification.

## Implemented packages

- **GW73-02-07:** Suite user operation now distinguishes metadata failure from confirmed absence, rechecks installed version after queue admission, retains owned cancellation/outcome, and does not download changed confirmed identity. Bulk headless reset exposes actual verified/unresolved counts and a nonzero exit instead of false success. Full indirect application producer semantic audit remains unestablished; no new native evidence.
- **GW73-05-06:** Bulk tracked reset distinguishes absent journals from corrupt/retained ones, attempts independent units, verifies absence after existing owned restore, and uses the cross-process maintenance lease at headless entry. Explicit requested reset must succeed before Inno proceeds with removal. Current supported registry/groups/background/SysMain/visual/shell reset scope is preserved. Remaining broader power, service, network and game/profile recovery scope needs explicit assessment; no guessed originals or full cross-feature native acceptance.
- **GW73-06-07:** Self-update manual and notification paths consume typed parsed release; suite/self-update revalidate exact consented release tag/name/URL/size/digest after queue admission. Suite rechecks installed version. Revocation/changed identity refuses download. Six prior published metadata contracts reused. Other-app producer adoption and native upgrade/rollback remain unverified; canonical organization standard unavailable at attempted path (404); no other repository modified.
- **GW73-07-06:** Fixed broken local build empty run ID; local wrapper shares hosted payload/recovery/migration/icon checks, refuses running GearWin rather than terminating it, requires clean committed source, creates distinct local-candidate ID/channel/output without CI alias, and rejects local identity in hosted validator. Explicit reset failure prevents uninstall. Offline fixtures authored, not executed. Stable authorized version/build/distribution remains pending.

## Remaining source and integration work vs acceptance evidence

### GW73-02-07

Source/integration:
- Verify indirect result producers and retained activity semantics in cleanup, diagnostics, hardware/process inventories, maintenance, gaming, network/security, startup, migration, backup/restore, software/driver/Windows update, shell and settings flows. Earlier direct pattern audit is not exhaustive semantic dataflow proof.
- For each remaining producer verify explicit completion, partial/failure, cancellation, stale callback/language switching and safe literal detail; only modify confirmed discrepancies.

Acceptance evidence:
- Exact candidate compilation and StatusLifecycle/StatusOwnership/native navigation tests.

### GW73-05-06

Source/integration:
- Bulk reset covers typed registry, registry groups, background apps, SysMain, visual effects and built-in shell journals. Assess recovery scope for PowerIndex per scheme, layered PowerMode/UltimatePlan, AutoGameProfile, other service-start journals, DNS/static address, ViVe and migration repair, preserving each existing owner/lease and external-conflict refusal.
- Explicit manual gaming and hibernation mutations are not demonstrated to have durable original-value coverage; determine supported rollback versus deliberately non-reversible scope. Legacy unowned settings, destructive cleanup/uninstall and actual disk restore must not be presented as automatically reversible.
- Review old/unknown journals, ownership conflicts and partial failures; never infer original values.

Acceptance evidence:
- Native crash/restart replay, cross-feature recovery and explicit uninstall-reset success/failure matrix; disposable VM/physical disk restore only where applicable.

### GW73-06-07

Source/integration:
- Review canonical organization update standard and current producer implementations for Opsis, Crawler, Chronikologio, GearWin, Kombos and Media Suite, plus other apps covered by original criterion; reconcile actual adoption gaps in their owning repositories, not duplicate updater implementations.
- Current GearWin consumer has exact admitted asset revalidation; source adoption in other apps and private/offline channels is not established.

Acceptance evidence:
- Actual cross-app fresh/upgrade/rollback, data retention, tamper, revoked release and channel tests on frozen candidates.

### GW73-07-06

Source/integration:
- Candidate local/hosted build and alias paths now share payload validation; check real output on Windows/Inno with PowerShell 7 and both local and hosted routes.
- Stable 7.5.0 versioning and final distribution must be prepared only at authorized freeze; do not generate fake stable assets or switch candidate-only publication flags.

Acceptance evidence:
- Build actual frozen installer, verify manifest/checksum/source identity, fresh/upgrade/reinstall/uninstall/repair and recovery payload, then owner release approval.

## External blockers (3)

- GW73-04-06: Unchanged: actual per-build ViVe evidence prerequisite.
- GW73-06-06: Unchanged: independently approved production WPF binary prerequisite.
- GW73-06-08: Unchanged: approved binary and native production integration prerequisite.

## Evidence-only gates (6)

- GW73-01-08: Physical multi-monitor and DPI acceptance
- GW73-03-07: Physical GPU sensor mapping and multi-adapter validation
- GW73-04-08: Native feature activation/rollback build matrix
- GW73-05-08: Physical recovery/restore acceptance
- GW73-07-08: Interactive playback/audio, UAC, SmartScreen and publication
- GW73-03-08: Measure hidden/idle CPU GPU memory budgets

## Local build

Use PowerShell 7: `pwsh -File installer/build-installer.ps1`. A clean committed working tree and safe closure of GearWin are required. Local outputs are isolated under installer/Output/local-<id>; their local-candidate manifest is explicitly non-publishable and cannot be accepted as CI provenance. -SkipTests skips ordinary regression only, not required payload checks. No executable built in this pass.

## Accounting

Original 43/56 = 76.79%; expanded 43/98 = 43.88%. Four mixed criteria still partial; no acceptance credit. 21 source/fixture files read back; +333/-122, zero conflict markers. No compiler, PowerShell, Inno or test execution. No new CI, branches or UX/UI expansion.
