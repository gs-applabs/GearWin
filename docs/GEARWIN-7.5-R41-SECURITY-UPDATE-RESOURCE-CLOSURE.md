# GearWin 7.5 — ROADMAP 4.1 PASS 80

## Source evidence

- `1e46037`: Security Center consumes the same bounded antivirus evidence as Health Score, with a generation-aware 15-second cache and no new timer. A reported third-party product does not establish protection if the probe is unavailable. Three xUnit scenarios added.
- `9bedf7b`: read-only Windows Update scanning releases locally acquired COM references in reverse order, including per-row collections/identities, category and history objects, search job after cleanup, and the callback lifetime guard. No blanket FinalReleaseComObject. Refuse an unverified online search; check cancellation before publishing evidence. One source-regression test added.
- Three existing updater UI and code-behind files verified byte-identical to pre-PASS80. Circular scan button, SDIO integration and combined update coordination are preserved.
- Source readback verified. Native Windows compilation, four new tests, COM lifecycle/endurance, provider policy behaviour, visual acceptance and real update installation are NOT_TESTED for this exact head. No asserted resource improvement, no new firewall score weight, no installer/release promotion and no extended CI dispatch. The existing active-servicing installation path is unchanged.

## Next acceptance

Build and execute the focused tests once after source closure; then collect actual WUA cancellation, restricted-policy, online/offline and native handle/memory evidence on Windows. Do not equate committed code or source assertions with physical certification.
