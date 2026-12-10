# GearWin 7.3 responsiveness audit — 2026-12-10

Frozen reference: 7751deb08bc5a55a8a99f415ea9203d5fddccd82. Product and acceptance branches are not moved. This isolated branch is a proposed responsiveness correction, not a released installer or a certified performance gain.

## Confirmed source findings and changes
- HomeView constructor synchronously enumerated DriveInfo.GetDrives and checked readiness, including removable drives, before first paint. The same enumeration occurred on visible resume and device changes. Defer to the existing visible polling cadence; native enumeration runs on a worker; no new timer. Apply only the current generation, with old capacity cleared on device changes.
- HomeView disk capacity (TotalSize, TotalFreeSpace) synchronously ran on Dispatcher timer and drive switching. Move actual native read off dispatcher, with single-flight admission until actual worker completion and stale result rejection on selection/topology/lifetime changes.
- HomeView graph enumerated all network interfaces and statistics on Dispatcher on each fast tick. Move sampling off dispatcher; timestamp the actual completed sample, use the existing bounded graph and reject obsolete samples on hidden/minimized/unloaded transitions. Internet availability/ping path also starts off dispatcher; no new requests or cadence. Never queue another worker while the same native read remains active.
- Keep existing GPU and sensor providers, existing CPU governor, all current timers, and protected mutation/recovery paths. Native I/O that cannot be interrupted remains bounded by one in-flight worker per read type, not a guaranteed native timeout.
- Add source regression for worker admission and stale readback, retaining existing rate, disk percentage and generation tests. Existing focused workflow runs on this isolated branch. These are source/test checks, not actual measured UI latency.

## Remaining investigation
- Settings saves serialize and flush an atomic file synchronously under PersistenceGate; actual user-interaction delay under slow storage must be measured before changing persistence semantics.
- Shared GPU service already shares one in-flight request and schedules disposal off dispatcher; physical GPU driver and hidden/idle budget measurements remain unverified.
- Need measured time-to-first-paint, navigation/input latency, CPU, private memory, handles, and responsiveness under slow/ejected USB and NIC churn on actual Windows. Frozen acceptance/endurance does not certify these new changes.
- No ROADMAP completion credit, no changes to frozen candidate, no publishing, and no restart of its active acceptance workflows.

## GIGA PERFORMANCE PASS 02
PASS01 exact f03bd4f0 focused 48535747551 SUCCESS: 2150 desktop, 117 migration, 1 icon, recovery fixtures; new HomeNativeReadsStayOffDispatcherAndKeepSingleFlight passed. No measured latency gain claimed.

Source audit extended to MainWindow navigation/status, CompositeTabView, ThemeManager/animated background, desktop widget, GameOverlay ETW, NetworkService, update notifications, clipboard, health scan, sensor and GPU providers, settings and automatic gaming lifecycle.
- NetworkService owns the existing cached single-flight connectivity request. Move native availability query and ping initiation to a worker within the service, not a per-view worker; avoid blocking the caller under ConnectivityGate. Home reuses this owner; widget and other callers benefit without additional polling.
- Startup update connectivity wait and final availability read are off Dispatcher with generation/cancellation recheck before starting the automatic scan.
- Static/default skin drawing never schedules render ticks. The existing ThemeManager controls visible active animation demand. No visual style removed; avoid redundant redraw on identical palette/style/animation state. All 25 animated switch cases remain explicitly classified and covered by tests.
- MainWindow constructor no longer builds classic menu and search index twice (ApplyLanguage is the existing owner). Deferred language page rebuild is coalesced, and accessibility scan uses the existing CompositeTabView owner for composite routes, with at most one shell callback for other routes; pending callbacks aborted on close.
- Added five parameter cases and two source regressions for static backgrounds, style coverage, connectivity and Dispatcher admission. Existing full focused workflow on isolated fix branch; exact new results pending.
- Further identified risk: GameOverlayService.Start/Stop performs native ETW session creation/disposal under its existing lock, invoked by visible widget UI timer. Needs serialized lifecycle work and testing across PID transitions, not a speculative concurrent rewrite. Health WMI/PowerShell reads already run through shared worker/coordinator; no blanket claim that all synchronous service calls are safe. Settings atomic durable writes remain synchronous, require measured latency and careful persistence redesign. GPU native measurements, long idle/memory/handle tests and complete whole-repo review remain open.
- No changes to frozen development/acceptance refs, no restart of existing CI, no new timer or service owner, no release or roadmap credit.
