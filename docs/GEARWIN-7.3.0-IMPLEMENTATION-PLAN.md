# GearWin 7.3.0 — Development implementation plan

**Date:** 2026-12-09
**Branch:** `dev/gearwin-7.3.0`
**Base:** `integration/gearwin-7.1.0.2-stability` at `bfd08ebfa45b3a5771345ea9305937957731359b`.
**Authority:** The existing `ROADMAP.md` governs canonical 7.1.0.2 work-package accounting; this document is the 7.3.0 delta, not a second completion scoreboard.

## Release gate before 7.3 rollout
The user authorized parallel 7.3 development on 2026-12-10, not promotion of the 7.1.0.2 candidate. PR #25 merged the exact maintenance tree at `fc443017c79f1c38b182b328491dfd990555a908` into this development branch (`b36088e6`). 8/9 principal maintenance workflows passed; full certification failed a Windows 2022 intermittent Ready translation, and independent interactive installer QA failed to complete the wizard (video/audio not verified). Independent UI sweep passed both runners. The maintenance certification branch and existing published release remain unchanged.

## 7.3.0 scope — in implementation order

| ID | Owner | Deliverable | Test gate |
| --- | --- | --- | --- |
| GW73-01 | UI/navigation | Unified adaptive side/top/classic navigation, no loss of 25 theme/skin pairs (50 modes), RTL and 14 languages; keyboard focus and per-layout persistence. | Screenshot matrix, keyboard/UI Automation, accessibility and contrasts, both palettes, RTL, compact window. |
| GW73-02 | StatusService/UI | One consistent translated, bounded status/result surface with cancellable progress, scope visibility and expanded diagnostics; no second event bus. | 800+ status layout cases and actual scoped concurrency; zero cross-language stale messages. |
| GW73-03 | Hardware health | Opt-in 3D hardware health scene that binds only to existing verified hardware telemetry, with 2D accessible fallback and no GPU consumption when hidden. | Hardware/VM fallback, idle CPU/GPU/memory, no invented sensor readings. |
| GW73-04 | ViVeTool | Curated, build-scoped feature catalog with provenance, observed state/readback, dependencies and rollback; candidate IDs remain read-only until native verification. | Build-matrix tests, no blind enablement or unsafe Win11 feature mutations. |
| GW73-05 | Reliability/security | Per-feature fault isolation, bounded operations, cancellation, rollback, protected update staging and diagnostics. | Security audit, installer/update repair/uninstall matrix, non-admin test. |
| GW73-06 | Common integrations | Reuse existing shared OpsisUI contract/updater where compatible without duplicate engines, while retaining GearWin settings and product identity. | Contract/version pin, native builds, full integration regression. |
| GW73-07 | Packaging and release | Coordinated version bump across assembly, app/window title, installer, changelog, update manifests, release metadata and help/version history. | Exact SHA CI/installer/VM acceptance, package hashes, actual release assets. |

## Guardrails
- Use .NET 11 WPF as in current GearWin; do not introduce a parallel navigation framework, telemetry engine, updater or status manager.
- Do not overwrite or force-push the master, certification or shared OPSIS integration branches.
- Do not work on archived repositories. Preserve release history and existing PR ownership.
- Native Windows evidence is mandatory for GPU sensors, WebM playback, DPI and restore behavior. Green source unit tests alone are insufficient.
- Track work package scores separately: current 7.1.0.2 canonical planning baseline 167/184 = 90.8% source; **0/10 counted current candidate final acceptance gates** = **72.6% final**. 7.3.0 has 0/7 delta packages completed at creation, not a certification claim.

## 2026-12-10 — 7.3 development pass 01

- GW73-02 partial: one synchronized status frame for message, count, active scopes, notices and recent results; normalize only the reserved Ready phrase from legacy delayed callbacks in any of the 14 catalog languages. Retain actual arbitrary messages and active operation ownership. Regression fixtures for atomic snapshots and delayed localized completion. Broader structured localization, cancellable progress and native acceptance remain open.
- GW73-04 partial: distinct feature IDs queried once per refresh, per-ID localized configuration observations in the existing UI, missing evidence remains unknown; closing the window stops scheduling additional reads without interrupting active mutations. Regression fixtures for shared IDs, missing observations and cancellation. Build-scoped provenance, exact feature activation, dependency validation, rollback and native matrix still open. No uncertified research IDs promoted.
- Existing focused development workflow runs full regression on this branch. No new runtime engine or separate status manager. CI pending at record time.
- Delta scoring convention: 0 missing, 1 partial, 2 complete, equal weight for 7 packages. GW73-02=1, GW73-04=1; others=0; 2/14 = 14.3% source delta, 0/7 packages fully completed. This is separate from the 7.1.0.2 baseline and not a release-certification score. Final gates not passed for 7.3.0. Version metadata remains inherited until coordinated GW73-07.
