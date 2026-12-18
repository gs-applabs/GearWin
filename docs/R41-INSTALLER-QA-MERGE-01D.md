# R4.1 01D — GearWin installer QA reconciliation

The two active source branches share the 7.5 candidate. The historical Codex QA branch contributes two commits, both covering the same workflow. The newer workflow already verifies SHA256, exact version, source commit, byte length, run ID and release manifest before execution. Preserve the stronger mechanism; extend PR path coverage to installer inputs and current development targets. No old version constants restored. No manual dispatch or release.

The release master (09a8366) is not advanced to this candidate: its 13 changed paths relative to common ancestor need a separate version-aware disposition. Four overlapping password dialog/UI stall source files were reviewed and have newer equivalents; release metadata and other overlapping files remain. This is not a full GearWin merge or certification.
