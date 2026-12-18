# GearWin 7.5.0 — PASS29 parallel OPSIS.UI and ViVeTool

Source candidate 5fbdbcac6506f11de1afe2a03f7fa89c9eb70743. No new CI, no native compile, no publication.

## Actual changes
- ViVe: exact Windows fingerprint (build, UBR, lab) checked before, during and after read-only configuration batch; unidentified or changed identity invalidates all observations; later native queries suppressed. Stable/changed/unknown fixture authored, not run. Configuration observation does not demonstrate feature activation. Existing research IDs remain read-only.
- OPSIS.UI: public delivery commit 55271412f29883642949f5391263da029aaf33c5 includes exact WPF inner package. Independently fetched bytes and SHA-256 matched package (10652 bytes) and five manifest payloads (WPF DLL 43520, WinForms DLL 240640, Composition DLL 28160, native Composition DLL 127488, LICENSE 1067): 6/6 matches. Offline verifier accepts immutable inner package or original outer CI artifact, strict manifest/DLL checks retained. Revised Python path not executed; native MSBuild and tests not run.

## Still open
- GW73-04-06: actual Windows build-specific functional activation and rollback evidence, then curated compatibility data. No unsupported enablement.
- GW73-06-06 / 06-08: stable production approval, exact current consumer native integration and approved pin. Existing QA publication guard unchanged. Public delivery is development candidate, not release.
- Other four mixed and six evidence-only criteria remain as PASS28. 43/56 = 76.79%; 43/98 = 43.88%; no acceptance credit.
