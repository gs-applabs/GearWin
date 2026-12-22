# GearWin Migration

This prototype inventories installed desktop apps and produces a package installation preview for Windows and Linux. The .NET 11 core can be referenced from both the Windows app and a future Linux UI.

Run from the repository root with the .NET 11 SDK:

```sh
dotnet run --project migration/GearWin.Migration.Cli -- inspect > target.json
dotnet run --project migration/GearWin.Migration.Cli -- inventory > inventory.json
dotnet run --project migration/GearWin.Migration.Cli -- plan migration/example-manifest.json --target target.json --inventory inventory.json
```

Run `inspect` on the destination and `inventory` on the source. Copy the JSON files to the planning PC if needed. Omit `--target` to plan against the current machine, or omit `--inventory` to preview every application in the manifest. Inventory files contain the application names on the source PC. Keep both exports outside source control.

Run a local metadata check on the destination with:

```sh
dotnet run --project migration/GearWin.Migration.Cli -- plan migration/example-manifest.json --inventory inventory.json --verify
```

`--verify` uses local package indexes for APT, Pacman, DNF/DNF5, Zypper, APK and XBPS. It reports an exact match with its version and architecture, an unconfirmed result, or an unsupported verifier. Flatpak checks installed applications and the selected origin, reported separately as `installedOnDestination`. Local indexes can be stale. Flatpak remote availability requires a separate check. Verification uses the existing local package data without downloading packages or executing installation previews.

## Linux read-only health observation

```sh
dotnet run --project migration/GearWin.Migration.Cli -- health
dotnet run --project migration/GearWin.Migration.Cli -- health --html > gearwin-health.html
```

This finite, unprivileged command samples `/proc/stat` twice, reads memory and swap from
`/proc/meminfo`, load averages and uptime. It returns JSON with explicit nulls for
missing or invalid observations. CPU non-idle excludes idle and iowait but includes
steal; guest counters are not added again. Memory usage is based on MemAvailable,
not MemFree. Procfs can expose host rather than cgroup/container limits. The
command also observes up to 64 sysfs thermal zones, preserving kernel labels
and unavailable values; zero zones or unreadable data do not establish safe
temperatures. It does not infer a CPU/GPU identity, hardware health, or safe
thermal thresholds. No disk-health, GUI, package mutation or full Linux desktop
support is claimed. No persistent data or configuration is changed by the observation. The optional HTML output is a self-contained, script-free local report with light/dark styling, CPU/memory/swap meters and a thermal table. The shell redirection writes only the requested report. This is not a native Linux desktop application.
See the [kernel procfs documentation](https://docs.kernel.org/filesystems/proc.html)
and [thermal sysfs documentation](https://docs.kernel.org/driver-api/thermal/sysfs-api.html).

The report also reads up to 128 hwmon temperature/fan channels across at most 32 kernel devices. Fan values use RPM; temperature conversion is restricted to documented coretemp, k10temp and amdgpu drivers. Other temperature channels keep raw values with unconfirmed units because some drivers expose voltage instead. Labels are driver evidence, not verified component identities. No controls or alarm thresholds are changed. See [hwmon sysfs interface](https://docs.kernel.org/hwmon/sysfs-interface.html), [coretemp](https://docs.kernel.org/hwmon/coretemp.html), [k10temp](https://docs.kernel.org/hwmon/k10temp.html), and [amdgpu thermal controls](https://docs.kernel.org/gpu/amdgpu/thermal.html).

The Linux report also includes up to 128 top-level kernel block devices from `/sys/block`, with capacity from 512-byte sectors and read-only, removable and rotational flags when available. Virtual, stacked and loop devices are not physical disk identities. No capacity sum, filesystem free-space measurement, SMART verdict, device access or mount operation is performed. Unknown flags remain unknown. See the [kernel block ABI](https://docs.kernel.org/admin-guide/abi-stable.html).

The same finite sample includes per-device read/write traffic from `/proc/diskstats` when comparable counters are available. Rates use 512-byte sector deltas and elapsed sample time. Counter resets, changed names/major-minor identity and missing data remain unknown. No workload is generated, no rates are summed and no benchmark or SMART diagnosis is claimed. See the [Linux kernel I/O statistics documentation](https://docs.kernel.org/admin-guide/iostats.html).

### Optional SMART report import

If you already have a smartctl JSON report generated for an explicitly selected device, import it without running smartctl from GearWin:

```sh
dotnet run --project migration/GearWin.Migration.Cli -- health --smart-stdin --html < smart-report.json > gearwin-health.html
```

The 1 Mi-character input is parsed as smartctl JSON format 1. Acquisition errors, reported pass/failure and historical warnings remain separate. NVMe wear can exceed 100%; it is not a remaining-life estimate. The imported report is not authenticated, date-verified or matched to the local block inventory. Serial numbers, WWNs, device paths and free-text fields are not retained. No automatic smartctl invocation, device access, privilege escalation or self-test is performed. See the [smartctl manual](https://github.com/smartmontools/smartmontools/blob/main/src/smartctl.8.in).

### Explicit local SMART observation

Use `health --smart-device sda --html` (replace `sda` with an observed whole device name, not a path). The optional smartmontools executable must already be installed in a standard system directory and accessible with the caller’s existing permissions. Only `-j -H -A` are issued, without a shell, automatic elevation, self-tests or configuration changes. This operation may wake a sleeping disk. Linux x64 statx, matching block-device major/minor and sysfs disk sequence before/after, and matching smartctl report name/exit status are required; older kernels, partitions, virtual devices and inaccessible or ambiguous results fail closed. The selected-device observation is separate from imported evidence and does not establish physical identity or future reliability. No automatic installation of smartmontools is attempted.

## Deferred standalone Linux system-care application (development archive)

**Owner product boundary — 2026-12-22:** Owner decision (2026-12-22): GearWin is a Windows-only product. Its only Linux-facing product function is Windows-to-Linux migration of user files into a new operating system. Preserve existing migration safety, file transfer and applicable recovery obligations. Native Linux system care is a separate future application, name/repository not yet assigned, with its own native features and release gates. Preserve all existing Linux desktop/core code and evidence as deferred handoff material; no deletion, new Linux implementation, packaging promotion, or feature research now. Finish and certify GearWin 7.5 Windows first. Research upstream native Linux solutions and licenses only after that milestone. Linux system-care acceptance is not a Windows 7.5 product gate; cross-platform migration acceptance remains applicable. This is a scope separation, not a certification or authorization to release.

The following native Linux desktop instructions are retained as development evidence only, not GearWin 7.5 release scope.

Native Tk/ttk widgets use the existing .NET 11 diagnostics CLI as sole provider. Overview, Storage, Sensors and explicit SMART tabs, light/dark mode and JSON export. No browser, polling service or automatic privileged action. Build on a Debian/Ubuntu x64 system with .NET 11 SDK, python3-tk and dpkg-deb:

```sh
bash linux/desktop/build-package.sh
sudo apt install ./build/linux-desktop/gearwin-linux_0.7.0~dev1_amd64.deb
/opt/gearwin-linux/gearwin-linux
```

A relocatable tar.gz is also generated; it requires Python 3/Tk and the platform libraries of the self-contained Linux x64 .NET runtime. Optional SMART requires separately installed smartmontools. Remove with `sudo apt remove gearwin-linux`. GitHub native GUI tests run under Xvfb on Ubuntu 22.04 and 24.04 with actual local kernel observations, installed frontend and 16 screenshots per environment. Six additional distro-userland lanes (Debian 12/13, Fedora 42, Arch, openSUSE, Alpine) build native glibc or musl portable packages and run the same actual GUI smoke without privileged containers or host device mounts. Container lanes share the Ubuntu runner kernel; certification requires successful runs and visual review. Not full Windows feature parity, physical SMART or release certification.

## Linux native feature replacement contract (R5-33)

Windows-only controls are not to be presented on Linux. Preserve the Windows implementation; map user intent to real native capabilities and omit unsupported actions.

| Windows workflow | Linux equivalent | Current scope |
|---|---|---|
| WinGet / Windows Update / Store | Distro-native package manager, Flatpak, Snap | Actual local update metadata for APT, DNF/DNF5, Pacman, Zypper, APK; detected other backends explicitly manual. No refresh/install. |
| Registry / UWP inventory | XDG desktop entries including Flatpak/Snap exports | Existing discovery connected to native Packages tab. Not all installed CLI packages. |
| SDIO / Windows drivers | Kernel modules, distro driver packages, fwupd | Loaded kernel module inventory now; firmware/driver update availability pending, no SDIO on Linux. |
| Registry cleaner / disk cleanup | XDG and package cache review | Pending guarded scope, preview and explicit cleanup. Never edit registry on Linux. |
| Windows Services / startup / Task Manager | systemd or OpenRC, XDG autostart, Linux processes | Native process snapshot, XDG startup metadata with user override/Hidden handling, systemd/OpenRC read-only service listing. No mutation; unsupported running manager explicit. |
| Event Viewer | system journal and distro-specific logs | Pending native log review and bounded retention. |
| DNS/network tweaks | Linux network interfaces, NetworkManager/systemd-resolved or distro equivalent | Actual interface link/counter observation now; configuration and rollback pending. No address/MAC collection. |
| DirectX and Windows gaming | Steam/Proton, Vulkan/Mesa, native game library | Existing Proton migration core; native library and telemetry UI pending. |
| Storage/SMART/recovery | Linux filesystems and native block devices | Existing Linux diagnostics and recovery core; graphical recovery integration pending. |
| Windows settings tweaks | Desktop/session-specific supported controls | Pending capability review; no automatic registry or Windows API calls. |

Run `linux-packages` for JSON package review. Local cache evidence may be stale or missing; raw output is not a verified list of available updates or an all-clear. No privilege elevation or package mutation. Network rows report cumulative observed byte counts, not rates. The native desktop now includes Packages, Network and System tabs. Run `linux-system` for JSON review of processes, XDG startup entries, loaded modules and the detected native service manager. A startup entry is not proof of actual launch; loaded modules are not proof of physical device health or driver update availability. Process rows are bounded observations, not a total count. Full equivalence, package mutation, native localization and actual device validation remain separately gated.

## Windows graphical planning

In System & Tools → Tools below System Image Backup, export the installed-app inventory and the computer profile as JSON. Choose Create application plan, select the mapping manifest, source inventory and destination profile, then save the report. These use the same strict document contract and planner as the CLI. The report preserves unresolved/manual entries and inventory warnings; a bounded on-screen preview shows the first 200 entries and the complete report is saved as JSON. No command is executed. Windows GUI inventory supplements uninstall registrations with the shared current-user non-framework, non-resource packaged-app scan (Store and non-Store family identity and version). This broader read-only scan is separate from removable Store app eligibility for the UWP manager. Other users, provisioning, optional package types and automatic portable discovery remain incomplete. The CLI registry inventory alone does not include this supplement. For Linux, export the profile/inventory with the CLI. The Windows planning card also offers an explicit local installed-package check: it uses the current PC profile rather than importing a remote target, queries WinGet inventory once without accepting new source agreements, and matches exact IDs and explicit sources. It reports installed/not confirmed/unsupported separately, without checking remote package availability, compatibility or running installation commands. Windows CLI live WinGet verification remains unsupported; Linux metadata verification remains a destination CLI operation.

### Destination inventory comparison and selected executables

Select "Compare with destination inventory" in the Windows planning card or pass `--destination-inventory destination.json` to the CLI. This compares explicit catalog identities against an imported destination inventory of the same OS, preserving multiple matches and uncertainty. It does not prove installation, exact package availability or compatibility; `--verify` remains a separate local package metadata check.

"Export with selected EXEs" adds up to 100 user-selected executable names as advisory entries. Full paths and file contents are not exported or executed. These entries always require manual review, even if a catalog identity matches; no automatic portable discovery or authenticity claim is made.

## Scope

- `inspect` reads local OS and executable metadata. Windows can detect WinGet. Linux can detect APT, DNF/DNF5, Pacman, Zypper, APK, XBPS, Portage, Eopkg, Urpmi, Slackpkg, Flatpak, Snap, rpm-ostree and transactional-update. PackageKit is a fallback when `pkcon` is present and there is no selected native manager. NixOS and Guix use manual configuration plans. Unknown variants use detected capabilities. Each preview still needs repository and installation validation on the destination.
- `inventory` reads Windows uninstall registrations or Linux desktop entries, including known Flatpak, Snap, Nix and Guix export directories. It captures app identities and available version and publisher metadata. Store/MSIX apps without uninstall registrations, command-line packages without desktop entries, and standalone apps without registrations require other discovery methods.
- `plan` accepts schema version 1. `sources` contains explicit source identities by `kind` (`linuxDesktop`, `windowsRegistry`, `windowsStorePackage` or `windowsPackagedApp`), app `id` or `name`, and optional `publisher`. An unrecognized or ambiguous source stays in the report as `unresolved`. The first candidate supported by a detected backend and matching the destination is used. A candidate may specify a `target` with exact `distributionId`, `version`, `variantId` or `architecture` requirements.
- A `commandPreview` is a proposed action for review. APT identifiers with trailing action suffixes are reported for manual review. JSON exports are limited to 16 MiB and desktop entries to 64 KiB. File, disk, settings, game and driver migration belong to later stages.

Run the focused tests with:

```sh
dotnet test migration/GearWin.Migration.Tests
```

## File transfer: what travels and what does not

- File contents are copied into a new folder and verified by SHA-256. Nothing is moved or overwritten.
- Creation and last-write times of files and folders are preserved on Windows (write times only on Linux).
  FAT-family destinations store write times in two-second steps. Entries whose time could not be set are counted.
- Permissions and ownership are not copied: account identifiers do not carry to another installation.
- Alternate data streams are not copied; the result states how many files have them.
- Linked files and folders (reparse points, symbolic links) are refused, and source and destination
  ancestors are re-checked during the copy. Encrypted and offline files require a manual transfer.
- Supported: Windows, and Linux x64 with `statx`. Application settings and boot state are not migrated.
