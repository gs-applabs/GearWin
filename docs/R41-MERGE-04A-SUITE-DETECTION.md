# R4.1 MERGE 04A — GearWin suite detection

First parent 8c31d630a93a2858ba0942a8a8f49ed0433102ea; incoming opsis-detect-exe-only bd63f7195a92b9363349fa957c233925925b5f6c. Both changed files reviewed. Current InstalledAppDetector already requires Opsis.exe for OPSIS and Opsis Media Suite.exe for Media Suite, checks exact name for known paths and registry locations, and refuses stale registrations. LaunchablePath refuses DLL launch targets. Current SuiteAndReleaseTests retains OpsisIsDetectedByOpsisExeOnly and adds Media Suite and registry tests. Preserve current shared registration inventory; no source rollback. No release or master promotion.

Inventory: 67 refs, 1811 reachable commits at prior candidate; 35/67 refs contained, 32 outside, including aliases. This merge closes one outstanding ref; feature/gearwin-7.3-ux-quick-wins was an alias of the previous head and remains contained. Continue semantic review rather than blanket ancestry merges.
