# PASS27 — existing updater owner audit

Based on the canonical APP-UPDATE-STANDARD and observed development heads. Read-only targeted source/contract and branch/PR inspection, not exhaustive adoption, not a new updater, not native evidence. Published six-app metadata reused.

## Opsis

- Observed lane: `develop/3.6.0.3800` at [dd9f9b04](https://github.com/gs-applabs/Opsis/commit/dd9f9b04ee74128feceab56cb8e37d6d448ad16d)
- [Prior updater-related PR 76](https://github.com/gs-applabs/Opsis/pull/76): merged into 3750
- Located source/contract: `src/Services/UpdateCheckService.cs`, `src/Services/UpdateInstallerService.cs`
- Finding: Active 3800 has exact official-release checks, digest/sidecar, bounded verified staging and previous installer archive; no current native regression proof.

## OpsisNewsCrawler

- Observed lane: `integration/post-0301-pass61` at [0637e7bc](https://github.com/gs-applabs/OpsisNewsCrawler/commit/0637e7bc311dade8446d779e4eef931678e3e99a)
- [Prior updater-related PR 57](https://github.com/gs-applabs/OpsisNewsCrawler/pull/57): merged into main
- Located source/contract: `src/OpsisNewsCrawler.Core/UpdateChecker.cs`, `src/OpsisNewsCrawler.Windows/UpdateInstaller.cs`
- Finding: Active integration has checker, digest and verified launch. Check parity with merged main (contract document not found on active tree; checker/installer requirements differ).

## san-shmera

- Observed lane: `integration/2.0.0-r3-next15` at [7e533d7a](https://github.com/gs-applabs/san-shmera/commit/7e533d7a3b6736a0451b71b1c9dbe3df5caf756d)
- [Prior updater-related PR 38](https://github.com/gs-applabs/san-shmera/pull/38): open on main-target fix
- Located source/contract: `src/Chronikologio.Core/Updates.cs`, `src/Chronikologio.Wpf/UpdateWorkspace.cs`
- Finding: WPF owner exists, with verified download, cancellation and install consent. Heritage preview channel and legacy PR must be assessed separately; no merge or promotion.

## OpsisMediaSuite

- Observed lane: `integration/collage-advanced-a3` at [7c707582](https://github.com/gs-applabs/OpsisMediaSuite/commit/7c70758216ef2725105cf79acd50a29a317efb47)
- [Prior updater-related PR 53](https://github.com/gs-applabs/OpsisMediaSuite/pull/53): merged
- Located source/contract: `docs/UPDATE-CONTRACT.md`, `provider-update-source.js`
- Finding: Contract and provider source located; IPC/helper and full runtime adoption not independently audited.

## EnfiaPro

- Observed lane: `integration/opsis-wpf061-net11` at [5c3310ae](https://github.com/gs-applabs/EnfiaPro/commit/5c3310aea586c3341247d455f585e963bbcc7952)
- [Prior updater-related PR 2](https://github.com/gs-applabs/EnfiaPro/pull/2): merged
- Located source/contract: `Services/AppUpdate.cs`
- Finding: Existing owner contains official source, digest, bounded reads and verified installer handle. Legal refresh remains separate.

## Kombos

- Observed lane: `integration/opsis-wpf061-net11` at [6190eb6f](https://github.com/gs-applabs/Kombos/commit/6190eb6fab543fd78623f942f9d84e289f1bbae2)
- [Prior updater-related PR 6](https://github.com/gs-applabs/Kombos/pull/6): merged
- Located source/contract: `Services/UpdateInstaller.cs`
- Finding: Existing owner checks asset, tag, digest and source. Review legacy owner allowance against official-only policy; no change outside GearWin.

## HELLENIKA

- Observed lane: `integration/opsis-wpf061-net11` at [aec48809](https://github.com/gs-applabs/HELLENIKA/commit/aec48809de5bcfcc6dbb5a16476be4c5175455f3)
- [Prior updater-related PR 6](https://github.com/gs-applabs/HELLENIKA/pull/6): merged into main
- Located source/contract: No updater-named C# file in inspected tree
- Finding: Current inspected WPF integration tree has no updater-named C# source or UPDATE-CONTRACT.md; reconcile main PR with active line before certifying. No claim that all updater logic is absent.

## Pagkosmia-Logotechnia-App

- Observed lane: `integration/full-public-corpus` at [980742d0](https://github.com/gs-applabs/Pagkosmia-Logotechnia-App/commit/980742d0a2a22b3cdbb1e303ee23bb90ec8808fe)
- [Prior updater-related PR 4](https://github.com/gs-applabs/Pagkosmia-Logotechnia-App/pull/4): open
- Located source/contract: `PGK.Desktop.Wpf/ReleaseUpdateWindow.cs`, `docs/UPDATE-CONTRACT.md`
- Finding: Active reader has bounded verified update owner and stable parsing. No published installer established and private/offline channel remains separate.

Do not promote old branches or create duplicate owners. Native exact-candidate upgrade, rollback and data-retention gates remain separate.
