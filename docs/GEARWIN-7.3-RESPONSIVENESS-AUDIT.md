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
