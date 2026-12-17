# R4.1 SYNC 01 — GearWin two-lane merge

Exact common ancestor 2c392e85d7919bb64eef4055280e1f3832b04c65. First parent 8c6e3aa685657c6130fbbffc5f6e4794fecc5a82 (feature/gearwin-7.3-ux-quick-wins); second parent 5f19911e3795ef8b92ed799a20a50199616c3b47 (claude/gearwin-7.5-sync01). Both .NET 11 / 7.5.0-dev.1. Complete untruncated recursive trees compared. 19 second-parent changed paths: six identical, two nonoverlapping added documents, eleven overlaps. Source-level resolutions:

- UpdateSelection.cs: second-parent blob, first-parent exact prior version preserved by that implementation.
- AdvancedToolsService.cs: first parent, stronger allowed filename, bounded reads and bounded append, same protected-log ownership.
- DnsRestore.cs and ProtectedMutationTests.cs: first parent, stricter positive binding and IP-interface evidence with all-compartment checks and corresponding fixture/diagnostics.
- TaskSchedulerService.cs: same schema-default behavior; first-parent wording retained.
- WindowSmokeTests.cs and DesktopWidgetWindow.xaml.cs: same finite-position/write checks; first-parent wording retained.
- TweaksView.xaml.cs: first-parent outcome readback rather than unconditional success.
- AdvancedView, GamesMediaView, OptimizationView: all second-parent changed hunks already present; retain first-parent additional work.
- Identical: wpf/OptimizerWpf/Services/AutoUpdateService.cs, wpf/OptimizerWpf/Services/StatusService.cs, wpf/OptimizerWpf/Views/NetworkView.xaml.cs, wpf/OptimizerWpf.Tests/NativeStartupDelayRecoveryTests.cs, wpf/OptimizerWpf.Tests/StatusOwnedResultTests.cs, wpf/OptimizerWpf.Tests/TaskExportDefaultsTests.cs.
- Imported: docs/R41-PASS20-DRIVER-SELECTION-SYNC.md, docs/R41-PASS20-OFFER-ADMISSION.md.

No destructive overwrite, branch deletion, tests/builds/CI dispatch or release. Merge includes exact source histories for these two tips, not every historical branch. Final compile, integration and functional acceptance remain pending.
