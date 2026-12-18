# Opsis.UI 6 integration (WPF)

The merged `Themes/OpsisUI6Midnight.xaml` has **only uniquely keyed** resources, such as `OpsisCardStyle`, `OpsisDataGridStyle`, `OpsisNoticeStyle`, and `OpsisPrimaryButtonStyle`. Existing `CardStyle`, `TextBrush`, `CardBgBrush`, ThemeManager and 21 themes are **not modified**.

To opt a new GearWin view in, use `Style="{StaticResource OpsisCardStyle}"` for a Border. The default GearWin UI stays as-is. Do not replace existing implicit styles, DataGrid templates or theme dictionaries until a screen-by-screen visual and keyboard test succeeds.

For themes other than Midnight, copy the matching `design/wpf/opsis-ui6-<theme>.xaml` from `gs-applabs/Opsis.UI` and select it only when the view opts into an Opsis.UI theme. All files must be synchronized from the single upstream exporter.


## FINAL GIGA PASS 16
The generated dictionary remains unchanged; OpsisThemeBridge applies active GearWin palette values at application resource scope, using existing ThemeManager and SkinCatalog. RecoveryCards uses the existing OpsisCardStyle for its three cards and a scoped primary button derived from the established GearWin template, retaining the existing button sizing and keyboard behavior. Classic skin radius remains zero; light/dark palette follows the active selection. No global replacement of GearWin implicit styles. The contrast helper chooses black or white for the accent background; actual hover, disabled, focus, contrast and DPI behavior still requires visual/keyboard tests. Upstream synchronization of additional OpsisUI6 resource sets remains open; this is a GearWin runtime adapter, not a claim of full upstream integration.

## GIGA PASS 35 — actual shared card contract
Verified upstream `gs-applabs/Opsis.UI` master tree `6837a11df6c01f9ef116fd9a02810cb9b9658cd6`. The real exporter is `tools/export-ui6-tokens.py` (blob `e6eaa742b3f4abb2e131d7ef1ada1be76bf88a57`), with `src/Opsis.UI/OpsisTheme.cs`, `src/Opsis.UI/OpsisThemes.cs` and generated `design/opsis-ui6-tokens.json` (blob `4155bc5dd8f5e0ae3bc4033fd5f445ea82067b7d`). Upstream metadata says design version 0.6.0; do not relabel it as 6.0.0.

All six upstream WPF dictionaries were compared: their style contracts are byte-identical after replacing only the color literals. Their Git blob identities are midnight: `2007d82ff5cff51463d613e39ae17ea6cd9ff538`, dark: `29e7e410724714e780b965685cc74c7ca2d44565`, light: `744f4c539283081e67c8b7a5dcabaefff4127d18`, forest: `66a07fd120866de3e803345bd9d95abd070ff5b6`, dawn: `594ce698fe9dbd8af82e77441eb16df131e11eea`, contrast: `e02a5343729b4ade0c21a7e15e369198995c4aad`. Since GearWin overrides all six palette tokens at application scope, keep a single upstream dictionary, copied byte-identically, instead of six duplicate BAML style sets. `Styles.xaml` now merges that dictionary and the application-wide existing `CardStyle` derives from `OpsisCardStyle`, inheriting background, border, thickness and padding. Preserve established local radius, hover effects and all other controls/skins. The prior opt-in-only statement above describes the historical state. Native visual/keyboard/RTL/DPI acceptance remains T05; broader control template adoption must preserve GearWin functionality.

## GIGA PASS 36 — shared palette identity
The six legacy GearWin palette brush keys are now aliases of the exact shared Opsis token brushes, including the native application button border. Every existing screen using those keys follows the shared resource identity without changing its local templates or palette colors. Immutable brushes replace duplicated mutable objects. The inherited CardStyle and fifty palette tests passed in CI 46878142919; new alias assertions await CI. Native visual/keyboard/RTL/DPI acceptance remains T05. No global replacement of controls.

PASS 36 alias and palette tests passed in CI 46880056392 (1622/1622 desktop). Shared token adoption is complete in source for the defined scope: actual upstream dictionary, global card inheritance and single immutable palette brush identity for legacy names across all screens. Local functional templates are deliberately preserved; native appearance/keyboard/RTL/DPI acceptance remains T05.

## GearWin 7.5.0 — CORE PASS16 candidate preparation
Reconciled the exact QA lane e6b9c3b9283a0dd3da6078336b8dff4cc40a0e00 without reverting the active 7.5 version. Shared resource aliases and opt-in QA reference checks are now on the existing development lane. For final acceptance only, supply the independently obtained frozen .NET 11 Opsis.UI.Wpf 0.6.1 binary and run `dotnet test wpf/OptimizerWpf.Tests -c Release -p:OpsisWpfCandidate=true -p:OpsisWpfDll=<absolute-path>`. The required SHA256 is `12a60d9dd46d019bd58b94a79abc26e16524ad84f10e5371d4fa015cda51db70`. Build verifies identity, input, resolved and copied hashes; candidate mode forbids publication. Default local dictionary remains active; no binary has been copied, no production adoption or independent private certification claimed. Final tests deferred.

PASS18: resolved reference and copied output must each match the independently pinned SHA256, not merely the mutable source file. Explicit reference-required mode also refuses publish. No production binary admission or new QA execution.

PASS19: explicit QA mode cannot be overridden into an ordinary build; production publish fails if a previously copied QA DLL is still present in build or publish output. Clean the QA output before production packaging. Independent production approval and native acceptance remain required.

## GearWin 7.5.0 — CORE PASS28 exact Unified candidate admission
Existing OPSIS.UI-public Unified 0.7.0 source `86e34e326175d818b8e9de756c2bc2a84fe741b6`, WPF run `49213215909`, artifact `16716909385`: outer SHA-256 `96b0c25755cf5659c062092a1e33f2c341167ae5afde2db5ee0dfbbe550ddc96`, inner SHA-256 `0f8445a9d2038a1624bea73cf06ec4ed3649fb0537621efb5acb58d5de8fb271`, DLL (43,520 bytes) SHA-256 `7dba792bc8721780ef1f405ce485a4e7798d7ae316d3dfbfe58b5049a9c086ab`. Downloaded archive bytes and both manifests/checksums agreed. Assembly identity from producer manifest is Opsis.UI.Wpf 0.6.1.0/net11.0-windows; native MSBuild identity and consumer tests remain pending on current core. This is not a production release.

Offline preparation (no publish): download existing [artifact](https://github.com/gs-applabs/Opsis.UI-public/actions/runs/49213215909/artifacts/16716909385), then run:

```text
python tools/verify-opsis-wpf-candidate.py <downloaded-artifact.zip> --extract-to <new-qa-directory>
dotnet test wpf/OptimizerWpf.Tests -c Release -p:OpsisWpfCandidate=true -p:OpsisWpfDll=<absolute-path-to-extracted-dll>
```

Explicit local QA defaults to the verified Unified candidate. Use `-p:OpsisWpfCandidateRevision=legacy` only for the former frozen QA reference. Producer certification mode remains distinct. All candidate modes refuse publish. Keep DLL outside the production source tree. No approved production pin or release authorization exists in this pass; after independent approval freeze the exact accepted DLL, repeat assembly/hash/resolved/copied checks and native consumer/installer tests on the final source, then separately authorize publication.

## CORE PASS29 — permanent public delivery admission
The exact inner package is also available in the existing public delivery tree at [55271412](https://github.com/gs-applabs/Opsis.UI-public/tree/55271412f29883642949f5391263da029aaf33c5/delivery/unified-0.7.0-exact). The offline verifier accepts either the exact pinned outer CI archive or the exact pinned inner package; both require the same package and DLL digests and manifest identity. An expired CI artifact is no longer a prerequisite for local QA. No production publication or approval is inferred. Native compilation and physical acceptance remain required.

## CLOSURE20 — current 7.5 development branch actual shared DLL
The exact immutable public WPF binary and manifest/license are now retained in the current GearWin 7.5 development source. Explicit `-p:OpsisWpfCandidate=true` selects the local pinned DLL by default; the existing shared resource loader, build and copied hash guards remain in force. Existing focused workflow runs isolated candidate theme tests on exact source, and the ordinary installer lane still rejects QA-mode publishing. No stable release or production-mode promotion; native acceptance pending. Public delivery 55271412f29883642949f5391263da029aaf33c5; WPF assembly ABI remains 0.6.1.0 within Unified 0.7.0.

## CORE PASS30 — exact vendored identity
The current GearWin DLL and manifest match the public delivery Git blobs byte-for-byte (DLL 98dffb9006d9075bab9b2983c9d951feae027ab4, manifest ca241acea72270b7e85ddcaf5ea490495dace4ad). Added source regression for manifest provenance, pinned SHA256, file size, assembly identity, and loaded framework in candidate mode. Native test execution and production promotion remain separate.

## Exclusive closure 03/06 — production-reference preparation
Use `dotnet build wpf/OptimizerWpf/OptimizerWpf.csproj -c Release -p:OpsisWpfProduction=true` or the corresponding test project with the same property. This is a build-only preparation mode: exact vendored Unified .NET 11 DLL and pinned SHA256, no legacy/external path or QA/certification combination. The mode is embedded in host and test metadata; the resource loader checks the exact application-local file before resolving the provider type and validates loaded location, identity, framework and digest again. The existing publication gate remains unconditional for every shared mode; independent acceptance must be recorded before a reviewed source change enables packaging. No runtime execution or publication is claimed.
