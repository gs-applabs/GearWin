# GearWin 7.5 — Update Center R2: skin-aware design (PASS 82)

Implemented in `060ac00` and this follow-up. The existing native 190-DIP controls are hosted by an adaptive Viewbox. Orbit uses a 218 DIP dial before results and 166 DIP after results, Command 148 DIP, Fluent 172 DIP with stacked summary. Width <520 DIP stacks side-by-side layouts. Provider cards read the existing UpdatesHubService counts, not demo data; unknown and busy counts are shown as dashes. SDIO is an optional provider, not counted as installed drivers. Existing status/progress/cancel controls are moved inside the deck; scan/install handlers and provider engines retained. Orbit uses bounded activity ring, halo ripple and existing gear motion, with reduced-motion and high-contrast fallback; Fluent reads actual theme surface and text brushes. No fabricated progress or completion effect. Live theme and evidence subscriptions removed on unload.

## Mapping (25 theme pairs, 50 dark/light variants)

- Windows Vista: Orbit
- Office 2007 (Aurora): Command
- Windows XP Luna: Command
- Cyberpunk: Orbit
- Matrix: Orbit
- Nordic Night: Orbit
- Windows 7 Aero: Orbit
- Windows Classic: Command
- Windows 98 Retro: Command
- macOS Monterey: Fluent
- Solarized Dark: Command
- GitHub Dark: Command
- VS Code Dark+: Command
- Terminal DOS Green: Command
- Discord Blurple: Fluent
- Steam Deck Dark: Orbit
- RGB Gaming Rig: Orbit
- Circuit Board PCB: Orbit
- Synthwave Outrun: Orbit
- Windows 11 Fluent: Fluent
- Retro DOS Blue: Command
- Microsoft PC Manager: Fluent
- Windows 11 Settings: Fluent
- Gaming Hub: Orbit
- Office Ribbon: Command

## Bloatware read-only audit

The existing source has 29 RecommendedApp entries in seven groups (5/2/6/5/5/3/3), six explicit built-in component rows (including legacy WMP and Photo Viewer), Store-only current-user removable package inventory, separate installed desktop app inventory and optional Windows features. Recommended applications are installable software, not a removable-bloatware blacklist. Existing removal safeguards and user approval paths unchanged. No new blacklist or automated removal. No live package scan or catalog availability validation performed in this pass.

## Acceptance

Source changes only; new four regression cases authored, WPF compilation and native screenshot/DPI/animation performance not run. The web prototype remains a design reference, not pixel-identical certification. No release or long CI dispatch.
