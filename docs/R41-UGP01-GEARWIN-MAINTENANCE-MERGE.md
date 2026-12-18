# R4.1 UGP01 GearWin 7.5 / maintenance ancestry
Parents 3702c8ea5fb383967f9af47237fcf95e584739f3, 09a8366c0b982d70726f47b249850c9f21d9ef74; common ancestor ef9885a00d5fb1dce8e4c6b2c1d1fc97ff4877ce.
Full tree comparison: 342 development-only changes retained, 1 identical, 12 overlaps, no master-only path.
Disposition:
- Current 7.5 candidate installer/project identities preserved, not rolled back to published 7.1.0.3.
- Current ComboBox retains proper PART_Popup, two-way binding, reduced-motion dynamic resource, focus ring, editable native template, DPI rounding, disabled state and scrolling; maintenance delta superseded.
- Password manager retains bounded attempts and async rejection, labeled controls, wrap layout, accessible error; consume Enter locally to prevent routed reentry while waiting. No global keyboard capture.
- Existing development UI stall source preserves CI-only opt-in and cleanup; retain it, not weaker historical probe. Stable maintenance version history regression generalized while preserving current prerelease checks. Existing 14-language history retains richer current installer description; no replacement with older text.
- README, CHANGELOG and active ROADMAP retain 7.5 development status and 7.1.0.3 historical entry. Exact historical master evidence copied below without transferring certification credit. No test execution, release, installer or asset generation.

## Historical source text at 09a8366c0b982d70726f47b249850c9f21d9ef74 (not current acceptance)
## 0. Released 7.1.0.3 — 2026-12-11
- Release [v7.1.0.3](https://github.com/gs-applabs/GearWin/releases/tag/v7.1.0.3) = master/tag 33acdc4, published on the owner's instruction (automatic release once all checks passed). Asset is the certification-built installer, SHA256 `f09ff8f76340619db5b0c51ea38639c1c0f9932106bc4ad79af9cd7dfc272a1b`, unsigned; download re-verified.
- Changes over 7.1.0.2: wrong password no longer freezes the password-manager dialog; Version History no longer calls the published build a candidate (closes the 7.1.0.2 known issue below).
- PASS on 33acdc4: certification [48704383681](https://github.com/gs-applabs/GearWin/actions/runs/48704383681) (UI sweep 364 pages x2 servers 0 failures, reinstall 13/13 x2, boot-clone, startup, 300-min endurance normal+tray), installer-e2e 48704388892, recovery-vm 48704393794, development checks 48704399568, linux-distros 48704404546, product snapshots 48704409495, UMP01 48704413763, endurance 48704417828, security-scan 48704421845. Local desktop tests 2053/2053.
- Input-delay probe (opt-in GEARWIN_UI_STALL, non-elevated, owner PC): worst 783 ms at startup, pages up to 265 ms, no scroll/resize delay >=100 ms. Elevated run and system-changing buttons NOT RUN.
- Observation: window-mode private memory sits at either ~115 or ~175 MiB on hosted runners, in both 7.1.0.2 and 7.1.0.3 (startup and endurance jobs), flat within each run. Cause not investigated.
- NOT VERIFIED: intro playback on a normal PC; client Windows acceptance of the released file; physical hardware; ARM; 8/24-hour endurance.
