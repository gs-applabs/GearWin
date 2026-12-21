# GearWin 7.5 — R4.1 Health Score policy (PASS 78A)

Source changes only; Windows/WPF build and new xUnit suite not yet executed.

Seven existing probe weights remain 20/10/25/5/10/15/15. Confirmed SMART warning or confirmed disabled real-time protection with no active other registration limits the weighted total to 49/100. This ceiling is a conservative UI policy, not a measured failure probability. Per-probe points remain unchanged; complete capped scores show their weighted sum and adjustment. Missing evidence still prevents numeric score and history recording; known critical evidence remains visible even when another check is missing. Startup count is advisory, no deduction from count alone; the check remains part of completeness. A third-party registration heuristic alone is unknown, not a Defender penalty or verified healthy AV. The existing verified WSC healthy path is retained. Daily history v3 is separate from the retained v2 history.

No new firewall probe, no changes to repair eligibility, no automatic changes to antivirus or startup settings. New policy tests are authored, not executed. Native client, WSC, SMART provider and all view renders require exact-head acceptance. No release promotion, no extended CI dispatch.
