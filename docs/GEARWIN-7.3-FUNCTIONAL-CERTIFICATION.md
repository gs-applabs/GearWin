# Functional certification — final scoped acceptance

2026-12-11

- PASS01 updater 48736766540 / 48737064588 success; six published metadata contracts verified.
- PASS02 installer 48738532532 success 8/8; actual fresh/upgrade/in-app on Windows 2022 and 2025, persisted fixture values retained. Candidate-only distribution artifact 16498217698; not final release.
- PASS03 48748721883 success; 2277 desktop /117 migration /1 icon, six rollback fixtures and recovery job.
- PASS04 48753434553 success; 2279 desktop /117 migration /1 icon, recovery fixtures; both opt-in synthetic real registry cases executed and passed. No process crash, all-feature or physical restore claim.
- Smart Update PASS04 live WUA 48753653420 success both runners; focused 48753653414 failed UpdateManagerLayoutTests (12 languages). Parallel PASS05 ed492534 already changed layout; 48755139642 in_progress/pending; 48755139663 in_progress/pending; 48753653403 in_progress/pending. No duplicate fix.
- Source-only integration cc33aaf9cb8eedd3410eafd2020ead44f18c2787, parents ed492534 and 9400e448; verified full Git tree comparison against both parents, zero unexplained differences. Workflow fixture opt-in available on manual focused run; no new run observed on staging ref. Not a certified combined build.
- 43/56 historical criteria, no new credit. Full cross-feature repair, cross-app updater matrix, final stable version/distribution, independent WPF and physical gates remain open. No dev, acceptance, production or other app ref modified.
