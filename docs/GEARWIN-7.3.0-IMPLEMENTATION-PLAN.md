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

## 2026-12-10 — 7.3 development pass 02

- Exact previous source verification: development runs [48457485258](https://github.com/gs-applabs/GearWin/actions/runs/48457485258) and [48459362130](https://github.com/gs-applabs/GearWin/actions/runs/48459362130) SUCCESS. The latter (3aea9bc5) reports 2053/2053 desktop, 117/117 migration and 1/1 icon test. Explicit PASS for synchronized status frame, delayed Ready language normalization, deduplicated IDs, cancellation between readbacks. Native opt-in UI and physical hardware acceptance remain separate.
- GW73-01 partial: existing composite subpage strip wraps instead of overflowing, preserves all radio-button routes/automation names/health-attention markers, constrains chip widths to available space. Main tab strip keeps labels at least 11 DIP and scrolls the active tab into view after navigation. ViVeTool action buttons wrap on compact widths. No additional navigation engine or changed persisted settings. Added route/label/compact measure regression. Sidebar, classic/menu mode, RTL, DPI and all-theme native visual acceptance remain open.
- GW73-03 partial: optional native WPF 3D inventory schematic in System/Info, within the original card-routing slot. Uses existing DeviceSummary and matched GPU readback, storage health/capacity observations, no second provider, no polling or animation. Missing values are unavailable. Four fixed schematic category positions are not physical topology or inferred thermal scores. Tier below 2 and high contrast use readable text only; content is released when collapsed/unloaded, and visuals cleared when hidden. Added projection, unavailable/invalid measurement, GPU readback count, bounded inventory and fallback fixtures. Actual GPU rendering, accessibility, performance and native client acceptance remain open.
- Last product commit at record time: `9b3cffd534fd0821d6f7d11aa35935a05dfc81b0`; new full regression [48462892720](https://github.com/gs-applabs/GearWin/actions/runs/48462892720) pending at inspection. No promotion or final acceptance inferred from older CI.
- Score on the existing 0/1/2 delta scale: GW73-01=1, GW73-02=1, GW73-03=1, GW73-04=1, GW73-05/06/07=0. 4/14 = 28.6% source implementation; 0/7 fully completed packages. Prior verified source progress 2/14 = 14.3%; the two new partial items await current CI. Release/physical gates remain unverified. Separate from 7.1.0.2; its certification ref remains untouched. Next: verify current CI, improve shared theme/navigation behavior, scoped status diagnostics, exact ViVeTool source/store observations, and extend the same hardware scene without a parallel telemetry engine.

## 2026-12-10 — 7.3 development pass 03

- Prior exact candidate e4e7bc4f: [48462970079](https://github.com/gs-applabs/GearWin/actions/runs/48462970079) FAILED, 2059/2061 desktop tests passed, 117/117 migration. All seven HardwareSceneTests and the composite wrapping test passed. Actual failures: Russian main tab strip clipping, and unnamed expander HeaderSite. Restored the existing compact tab sizing fallback (9 DIP only when needed), reveal selected tab only when actual overflow exists; changed hardware expander to a localized string header and explicit automation name. No test waived. Re-certification pending.
- GW73-01 partial: horizontal shortcut strip has real horizontal scrolling, wheel forwarding, accessible names/tooltips, width recomputation after language changes and reduced-motion behavior. Sidebar uses shared skin corner radius and grows for long labels instead of fixed-height clipping. Existing shortcut model and routes remain authoritative.
- GW73-03 partial: differentiate CPU, memory, GPU and storage schematic geometry using native WPF; still not physical topology or inferred measurements; no extra provider.
- GW73-04 partial: two reads per distinct curated ID, boot and runtime, with separately parsed user priority evidence from the same output. Explicit mismatch shown only for opposing confirmed enabled/disabled states; missing user record remains unknown, not proof of Microsoft ownership. Technical store/state names kept invariant. Added parser regression. No new mutation path or promotion of candidate IDs.
- GW73-05 partial: stop scheduling further read commands after three-minute refresh budget or window close, retain existing per-command timeout, never interrupt mutation; invalidate ambiguous rows on failure/cancellation, localize cancellation. Broader reliability/security scope remains open.
- Product HEAD 1ebb62e32e51df262a2faae6fbf1b03bf97fba9c. Delta: five partial packages, 0 fully completed; 5/14 = 35.7% source implementation on the existing coarse scale, not a release score. Last all-green source delta remains 14.3% (pass 01). Pass 02's specific passing tests are evidence only for their tested scope. Final UI, native hardware, shared contracts and packaging pending. No changes to the frozen maintenance candidate.
