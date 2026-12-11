# HOME hardware tile artwork — 2026-12-11

Six independently generated/cropped indexed alpha PNGs (320×208); all use existing resource names. No layout, telemetry, drive selection, theme or dependency changes. Local alpha and size checks passed; native WPF decode and visual review on Windows still required. Existing IconDesignTests.SixHardwareIllustrationsUseIndexedAlphaPngWithoutBakedBackground applies unchanged. No roadmap criterion credit. Isolated asset-only branch, do not restart existing CI.

Base: 9c133909fdd8d55f72a99c81bdf1b96454ea25b8

| Asset | Bytes | Git blob |
|---|---:|---|
| cpu-icon.png | 14141 | 828c9d27d6f82cc38bea23f2a2d821df96f4ecb6 |
| gpu-icon.png | 17840 | ddf0948e7a22219c3cf87ae558cc1f36f9519535 |
| ram-icon.png | 16195 | 0a3eacea0fc6767715a93845d02834b3d991857c |
| disk-icon.png | 14035 | 954a034a8b0dd7959cec5639b0b18bdc78aee9fd |
| ssd-icon.png | 12640 | 8f1843658af275f0285dc53497b47900af23d7f5 |
| nvme-icon.png | 12764 | 8c127b36322a33aa32d06bc0a4e20f5621615574 |

Previous total: 401706 bytes. New total: 87615 bytes. Disk footprint only; no runtime RAM or GPU reduction inferred.

## HOME artwork acceptance follow-up
PASS25 f14077a992fd9ff83886e64d0a31d1e8d9a38c1e already incorporates the six exact verified Git blobs from 137d73bf; no second product integration needed. Combined PASS25 CI 48733915847/893 active. Prior PASS19 48712185146 passed both Windows native jobs with old artwork; PASS24 focused/root/recovery passed, native failed real UWP inventory (not a HOME asset regression). Additional isolated test workflow validates actual embedded resources, unique SHA256, alpha corners, visible and transparent area, 100000-byte aggregate budget and WPF off-screen rendering on all palette card colors at 96 DPI, with 144/192 sample sheets. Existing icon contract retained. This is supplementary asset raster evidence, not live layout, physical monitor/GPU certification or manual visual review. 43/56 historical criteria unchanged. No existing CI restarted; product refs untouched.
