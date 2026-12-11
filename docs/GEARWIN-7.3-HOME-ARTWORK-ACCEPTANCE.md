# HOME hardware tile artwork — final scoped acceptance

2026-12-11

**PASS — artwork resource and palette raster gate.**

HOME hardware artwork acceptance 2026-12-11: exact test commit ad166fe4fa2cbe1814fbcbf50d19d8694b0f74f8, CI 48734199077 SUCCESS, Windows 2022 and 2025 each 4/4 tests, 6 embedded PNGs (87615 bytes), 50 palette backgrounds and 54 native raster sheets per runner. Reviewed all 50 96-DPI compositions in Windows 2025 artifact 16494924457; no obvious opaque rectangular background or clipping in these contact sheets. Assets identical to the already-integrated Performance PASS25 f14077a992fd9ff83886e64d0a31d1e8d9a38c1e. Combined focused/root/recovery 48733915893 SUCCESS; combined native/resource 48733915847 active at observation. Close artwork-specific source/resource/palette raster verification, not whole live HomeView, physical monitor/GPU, isolated RAM or final release gate. Historical 43/56 unchanged; no duplicate criterion credit.

- Source: https://github.com/gs-applabs/GearWin/commit/ad166fe4fa2cbe1814fbcbf50d19d8694b0f74f8
- Test: https://github.com/gs-applabs/GearWin/actions/runs/48734199077
- Integrated source: https://github.com/gs-applabs/GearWin/commit/f14077a992fd9ff83886e64d0a31d1e8d9a38c1e
- Combined native: https://github.com/gs-applabs/GearWin/actions/runs/48733915847
- Artifacts: Windows 2022 16495827308; Windows 2025 16494924457.

No product ref changes, CI reruns or release promotion. Test fixtures cover 96 DPI on all 50 palettes and 144/192 DPI samples for one Light/Dark pair.
