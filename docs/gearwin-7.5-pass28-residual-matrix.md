# GearWin 7.5.0 — PASS 28 software closure and residual matrix

Source candidate [9660e79e](https://github.com/gs-applabs/GearWin/commit/9660e79eed7cebb6dae8435f759bc00b6d0fbf88). No compilation or Windows native test of this candidate. Offline Python artifact admission executed successfully.

## Outcomes

- **GW73-02-07:** Owned results added in Maintenance Center security diagnostics (background and incomplete), undo, restore point, startup delay and report export; PowerTools startup toggle result and exception; gaming profile save/apply, cache/shader cleanup, backup, per-game apply/partial and toggle. Updater final check stops late progress and invalidates failed offer. Existing owner scopes reused. Remaining semantic audit of other action/callback paths (including broader diagnostics/advanced tools, transfer/save recovery, settings and updates) is not exhaustive; native regression pending.
- **GW73-05-06:** Delayed startup now checkpoints actual HKCU raw value/type, command, user SID and delay before task creation; verifies exact least-privilege logon policy, task action and registry move; recovery restores original registration before deleting only an exact verified task, preserves uncertainty and legacy records. Integrated into explicit tracked bulk reset. Per-game gaming session undo now uses exact raw value and durable committed revision receipt; stale receipts rejected, partial operations keep journal, global gaming no longer exposes an unsafe inverse-boolean session undo. Existing hibernation/firewall/migration/ViVe explicit safety boundaries unchanged. Native ownership/replay, legacy/unknown state and separate scopes remain unresolved.
- **GW73-06-06:** Downloaded exact successful OPSIS.UI Unified artifact 16716909385, verified archive, package and DLL SHA256 plus byte-identical manifests/checksums. Exact DLL hash now local QA default, legacy QA opt-in; production fallback and publish guard retained. Offline verifier executed (positive, tampered rejection, no-overwrite rejection), script Git blob matches. Assembly identity from producer manifest; no native MSBuild or current consumer test. Independently approved production binary/pin still pending.
- **GW73-06-07:** Self-update reuses official fresh-release admission after verified download, before shutdown/locked installer launch; revoked/replaced offer or cancellation fails closed and clears failed offer. Tests authored for revoked/replaced/cancelled final admission. PASS27 eight-lane audit reused; cross-repository owner adoption differences and cross-app native upgrade/rollback remain open, no other repo edits.
- **GW73-06-08:** Exact actual shared WPF binary candidate bytes now verified, local QA pin and offline extraction path prepared, no production approval or publication. Native current core integration/identity/version pin acceptance remains open.
- **GW73-07-06:** No repeated installer build changes or stable version promotion. New verified WPF QA package remains excluded from production; stable authorized build/distribution and native tests pending.
- **GW73-04-06:** Per-build ViVe evidence prerequisite and explicit reviewed recovery boundary unchanged.

## Remaining source and integration versus evidence

### GW73-02-07

- Source: Targeted producer groups closed at source for changed callbacks; remaining advanced tools, transfer/save recovery, settings and other producer paths require semantic audit only where actual gaps exist. No claim of exhaustive coverage.
- Evidence: Exact candidate compilation and StatusLifecycle/StatusOwnership/native navigation tests.

### GW73-05-06

- Source: Startup-delay protected checkpoint/restore and exact per-game undo added. Legacy delay records require explicit review; uncertain scheduler state or external conflict retained. Other-user and unknown/legacy ownership, migration repair and explicit non-reversible hibernation/firewall/ViVe boundaries remain separately assessed; never guess originals. No guarantee that all prior unknown or irreversible settings can be reconstructed.
- Evidence: Native task XML normalization/least privilege, registry readback, crash/restart replay, per-game receipt checks, cross-feature recovery and explicit uninstall-reset success/failure matrix.

### GW73-06-06

- Source: Exact Unified WPF QA bytes and offline verifier complete for frozen candidate, actual resource integration from PASS27. No producer rebuild needed for this artifact; production approval and final pin transition remain.
- Evidence: Native assembly identity and exact new core build/resolved/copied hash/STA/resource churn; independent production approval.

### GW73-06-07

- Source: GearWin self-update final release admission added. PASS27 owner audit cross-branch adoption differences in other app repos remain; do not duplicate owner or silently merge unrelated branches.
- Evidence: Native cross-app fresh/upgrade/rollback, data retention, tamper, revoked release and channel tests.

### GW73-06-08

- Source: QA exact binary preparation complete; no production version pin or promotion without approval.
- Evidence: Native full integration, approved version identity, exact byte proof on new core, physical acceptance.

### GW73-07-06

- Source: Stable 7.5.0 version/build/distribution only at authorized freeze; no repeated local/hosted build work.
- Evidence: Frozen installer, manifest/checksum/source identity, fresh/upgrade/reinstall/uninstall/repair, recovery payload and release approval.

## Verified WPF artifact

[Producer artifact](https://github.com/gs-applabs/Opsis.UI-public/actions/runs/49213215909/artifacts/16716909385) at source 86e34e326175d818b8e9de756c2bc2a84fe741b6. Outer ZIP SHA256 96b0c25755cf5659c062092a1e33f2c341167ae5afde2db5ee0dfbbe550ddc96; inner package SHA256 0f8445a9d2038a1624bea73cf06ec4ed3649fb0537621efb5acb58d5de8fb271; actual DLL 43,520 bytes, SHA256 7dba792bc8721780ef1f405ce485a4e7798d7ae316d3dfbfe58b5049a9c086ab. Both manifest copies byte-identical; sidecars match. Offline verifier script Git blob 21c0ee8282730c9a0235ed1c1547fa5748323a4c matches executed source. Valid archive extraction, tampered archive rejection and existing destination rejection passed. Identity read from manifest; current Windows/.NET native validation not executed. [Integration guide](../docs/OPSIS-UI6-ADOPTION.md) is in source candidate; current local QA default uses exact Unified hash, legacy explicit opt-in, no production pin or publish approval. Earlier 1,971/1,971 tests apply only to prior exact consumer 7fa9681.

## Shared updater scope

PASS27 updater owner audit reused, no unrelated repository edits. GearWin final release admission now occurs before shutdown/launch as well as before download. Other app owner-lane reconciliation and native regressions remain separate.

## Accounting

43/56 = 76.79%; 43/98 = 43.88%. Four mixed, three external-blocked and six evidence-only criteria remain. 18 changed files read back; +640/-92, zero conflict markers, XML structure checked. No Windows/.NET runtime, MSBuild, new CI/branches/UX/UI/publication. No acceptance credit for earlier CI or new unexecuted C# fixtures.
