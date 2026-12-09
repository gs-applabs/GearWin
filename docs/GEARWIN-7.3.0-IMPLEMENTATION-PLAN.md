# GearWin 7.3.0 — Development implementation plan

**Date:** 2026-12-09
**Branch:** `dev/gearwin-7.3.0`
**Base:** `integration/gearwin-7.1.0.2-stability` at `bfd08ebfa45b3a5771345ea9305937957731359b`.
**Authority:** The existing `ROADMAP.md` governs canonical 7.1.0.2 work-package accounting; this document is the 7.3.0 delta, not a second completion scoreboard.

## Release gate before 7.3 rollout
The 7.1.0.2 exact candidate `61d7004a5f73a576c208c9faacab012f5dac8203` is **NOT approved for promotion** because the current certification Windows 2022 UI sweep fails (Greek status in English), installer E2E and endurance have not all passed, and physical Intro WebM playback is not confirmed. See [issue #20](https://github.com/gs-applabs/GearWin/issues/20). Published `v7.1.0` is not identical to the new certification candidate. Do not edit the existing published binary in-place or claim a release occurred.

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
