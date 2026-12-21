# GearWin R5 — all-branch source reconciliation (2026-12-21)

Baseline: `beff125fd210e48b05fbfe0b0153bca34f0028dd`, 70 branch names / 65 distinct heads. GitHub compare was performed per distinct head, with alias names mapped to their shared heads. 67 names (including candidate) already in the candidate ancestry; 3 divergent branch heads. This is a development merge, not a release or independent certification.

## Explicit resolutions
- `dabbd1b82116b2f7e9c76dda644deb2414b11082`: retain current installer: exact same-version/scope match, explicit /REPAIR admission, separate repair copy flags and 14 localized RepairTitle/RepairDetails pairs. Do not reinstate the less complete historical installer or its old version.
- `cd3b2ca6352e31b4bf292253d576bec022f38f63`: bulk GPU reads, per-hardware sensor refresh, finite widget position guard and dashboard theme load already present; corresponding GPU and preview test blobs match. Preserve current generation-aware telemetry and stronger installer. Restore separate 7.1.1 release history, retain 7.1.0.2/3 notes and 7.5 prerelease metadata. The published v7.1.1 release was confirmed through GitHub metadata (2026-12-20). Its historical evidence is not current candidate evidence.
- `4e04975b483049553464a312f942ae9a78e1a203`: adopt exact Media Suite ICO blob `fc93d91e2a35d9290019461106875e1c95c50215`, which also matches OpsisMediaSuite master icon.ico at readback. No other repository was modified.
- Retain the approved board PNG `e946e12fab1ecc57d1aa576e67ea9b103856d947` and regions JSON `9f6f2f510fa143ba9812cb7fd018c7b2c0af8c16`; no change to circular update controls.
- Preserve all historical refs. No release, tag, branch deletion or master ref update.

## Branch inventory at comparison
| Branch | Exact head | Disposition |
|---|---|---|
| acceptance/gearwin-7.3.0 | `7751deb08bc5a55a8a99f415ea9203d5fddccd82` | already included |
| audit/7.1.0-endurance-retry-20261202 | `1d372c8ce9e87ce962c41337ad92d97b226d9cda` | already included |
| audit/7.1.0-inapp-retry-20261202 | `c4ffde332d0970c441a9627d190e26ef56bced67` | already included |
| audit/7.1.0-password-display-20261202 | `36d9913b602ae92d13f5f02fe5863c8723537d5f` | already included |
| audit/7.1.0-stability-20261202 | `dfad469c445c402a9d94022f2d7412369757382d` | already included |
| audit/7.1.0-ui-routing-20261202 | `3dab9680a702eb3945e57a2d314157bf8d799c0f` | already included |
| chatgpt/r41-current-source-closure | `beff125fd210e48b05fbfe0b0153bca34f0028dd` | already included |
| claude/full-audit | `5f29c176d7e087ed6869c37eb594a86c61814309` | already included |
| claude/gearwin-7.5-sync01 | `dabbd1b82116b2f7e9c76dda644deb2414b11082` | explicit reconciliation parent |
| claude/probe-weekly-7103 | `f070c69d3b20689b3245e485e5ed0cd81121866d` | already included |
| claude/security-hardening | `c0878f5ee5eb8617efb46d61b137bef3d778a322` | already included |
| claude/7.1.0.2-release | `7cf0813a55d08725d3c3c95e9a67f8dbbaf1ff9b` | already included |
| claude/7.1.0.4-release | `cd3b2ca6352e31b4bf292253d576bec022f38f63` | explicit reconciliation parent |
| codex/installer-integrity-qa | `6e2a10f8b09822a5b692ebd13ceadc775c0bed69` | already included |
| dev/gearwin-7.3.0 | `7751deb08bc5a55a8a99f415ea9203d5fddccd82` | already included |
| dev/giga-audit-baseline-20261202 | `f4b3396688618681667cdb4c8d9356b56ff40027` | already included |
| dev/giga-audit-native-20261202 | `dfad469c445c402a9d94022f2d7412369757382d` | already included |
| dev/giga-audit-reconcile-20261202 | `ff1a0899569baa4fac592cb44a351db0126748b5` | already included |
| dev/giga-core-discovery-20261201 | `71d96130c86996cb5bce4be14732db90215e4d5d` | already included |
| dev/giga-driver-lifecycle-20261202 | `890a0d9b7d2c9eb23c3532da67c191d91c601133` | already included |
| dev/giga-endurance-retry-20261202 | `2c571a025f7b374c45f2ae6e70a75a8138e82eeb` | already included |
| dev/giga-git-readback-20261201 | `dddc2c2319ed23ac5057f40140027873c272d21b` | already included |
| dev/giga-inapp-binding-fix-20261202 | `c4ffde332d0970c441a9627d190e26ef56bced67` | already included |
| dev/giga-inapp-fixture-20261202 | `b6f439a9535bd6aa69ef890e1f30e04aba4d585c` | already included |
| dev/giga-native-cleanup-20261201 | `0f80c3938eebd080ab5b0400ebf3432dd37374d1` | already included |
| dev/giga-password-display-20261202 | `36d9913b602ae92d13f5f02fe5863c8723537d5f` | already included |
| dev/giga-registry-backup-20261201 | `1948c40865fb69dc407f2517bb9305264bc0d9e7` | already included |
| dev/giga-registry-restore-ui-20261201 | `5dd9b00270e1c24b5a316c6393487460fd00c487` | already included |
| dev/giga-scheduled-maintenance-20261201 | `6968466e3af9f48a58fb8d34c1a024c9389e683a` | already included |
| dev/giga-ui-routing-20261202 | `3dab9680a702eb3945e57a2d314157bf8d799c0f` | already included |
| docs/gearwin-7.3-acceptance-evidence | `11956c81d04811f4268f0fe45fca44c2ef42385e` | already included |
| feat/migration-package-plan | `be723003c6b87c5b7067151d71c656a8392a5775` | already included |
| feature/gearwin-7.3-board-scan-aura | `efee075febebd2b708ea8e5e7dc4ed2e9a968618` | already included |
| feature/gearwin-7.3-home-tile-artwork | `ad166fe4fa2cbe1814fbcbf50d19d8694b0f74f8` | already included |
| feature/gearwin-7.3-recovery-safety | `9400e44821201439f45a720f00c40e527b45a350` | already included |
| feature/gearwin-7.3-release-engineering | `c36b1347622beefb1b79e8df38675e7dc0bf2979` | already included |
| feature/gearwin-7.3-roadmap-closure | `d294ed9a760fae1afc9dd0e85b4deaae59b6962f` | already included |
| feature/gearwin-7.3-universal-update | `cef557503601ed7ff93b34fc6454b24c219879eb` | already included |
| feature/gearwin-7.3-ux-quick-wins | `8c31d630a93a2858ba0942a8a8f49ed0433102ea` | already included |
| feature/r5-healthcheck-presentation | `9ede51336a6cd5e85ebe5a71d022f0125d79d270` | already included |
| fix/gearwin-7.3-responsiveness | `fb091dcfe25b1b276073cd6bcb954c0a59b38245` | already included |
| fix/gearwin-7102-maintenance-stability | `631c0c480800f5645e1c3f805de06cfb7569e099` | already included |
| fix/gearwin-7102-recovery-stability | `6d4212fafdc3ae7566c25091bd13e2313158a2c6` | already included |
| fix/gearwin-7102-stability-20261209 | `1ba7306181726da6be1f96dbd8d755d725988292` | already included |
| fix/gearwin-release-updater | `cb5d9b3763eccc61b27cb13e8926d36745943ebd` | already included |
| fix/media-suite-icon | `4e04975b483049553464a312f942ae9a78e1a203` | explicit reconciliation parent |
| fix/opsis-3600-gearwin-rc2-version-test | `5e2af8942905da88473b214fd2295c3a6de8889c` | already included |
| fix/opsis-3600-gearwin-ultra-compile | `c1f84ad9978be233da2a6e3a3229fadc88a63c76` | already included |
| fix/r3-wpf061-exact-candidate | `e6b9c3b9283a0dd3da6078336b8dff4cc40a0e00` | already included |
| fix/r5-installer-current-logo | `2ef24ef444c76895c909b761b85c37659a6acf86` | already included |
| fix/tray-popup-reentrant-close-20261209 | `85e6f7804967b0efe823c281c6f505541ad45aeb` | already included |
| installer-app-logo | `e090ef379d47872b86d00936827d9e759191c51d` | already included |
| installer-dark-mode | `c8dea013a14b0889f6fe04ae92f0382fd63b9fa5` | already included |
| integration/gearwin-7.1.0.2-stability | `ebb4d233bddd67922d4ad9b5f88a913f9a5781d5` | already included |
| integration/gearwin-7.3-functional-smartupdate | `cc33aaf9cb8eedd3410eafd2020ead44f18c2787` | already included |
| integration/gearwin-7.3-visual-performance | `4fa1673c478f3e81a7c6fcfd5f2941a1555efeac` | already included |
| integration/opsis-ui6-wpf-tokens | `348f1e68882468a762dbc19b130b35f09876ece8` | already included |
| integration/opsis-wpf061-net11 | `de3ad64c099738bd3a7656f219c59d7b7da2632c` | already included |
| master | `1a901e26393f7a5dfc3eeb0a5e4776fa1ac683c7` | already included |
| opsis-detect-exe-only | `bd63f7195a92b9363349fa957c233925925b5f6c` | already included |
| opsis-intro | `04db7a2990999d45ec6bae92fe2d9bb771f8aa53` | already included |
| qa/7102-intro-fc443017 | `6d2b47296caed150fc6c55b39aabc114c6f8d6cb` | already included |
| release/7.0.0-net11 | `57e48151b467d0c8b1f5e031299ee7c4ca5c77e2` | already included |
| release/7.0.0-validation | `80ca071092c2613a489b5160cd709d36b9d444b0` | already included |
| release/7.1.0-certification | `b1cf7f52c629475f9e3cf76aca64fda2a5978421` | already included |
| release/7.1.0-final | `392567db685d84002f87f7bdb947ba92056a3e87` | already included |
| release/7.1.0-rc1 | `41cff0db87606c2b8249517f6300caf07e0c6099` | already included |
| release/7.1.0-rc2 | `9b104ee8934afcb50951f76501771d4ae375ffcf` | already included |
| release/7.1.0-ultra | `e3588ac4e52cc2c9ad924cd55a3cec8bfeea8116` | already included |
| release/7.1.0.2-certification | `fc443017c79f1c38b182b328491dfd990555a908` | already included |

CI and native acceptance remain required for the resulting merge.
