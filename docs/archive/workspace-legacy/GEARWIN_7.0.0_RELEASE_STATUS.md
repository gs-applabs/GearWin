# GearWin 7.0.0 — ΚΑΤΑΣΤΑΣΗ ΠΑΡΑΔΟΣΗΣ / RELEASE STATUS

- Date / Ημερομηνία: 2026-11-23
- GitHub repository: https://github.com/gs-applabs/GearWin
- Branch: `release/7.0.0-validation`
- Commit: `0d36ba06ffd5b1f90676d546d8abdfafe1062fbf`
- GitHub Actions: https://github.com/gs-applabs/GearWin/actions/runs/45174330983
- Result: **6/6 successful GitHub Actions jobs** (Windows build/setup, Windows 2022 fresh/upgrade/in-app, Windows 2025 fresh, Linux clone tests).
- Public GitHub release: **NOT published as v7.0.0** at packaging time; latest official release previously `v6.9.11`.

## Τι παραδίδεται

1. `GearWin-7.0.0-FINAL-Source.zip`: complete source tree, .NET WPF, installer scripts, tests, migration core, Python offline clone engine.
2. `GearWin-7.0.0-FINAL-Installer.zip`: CI-tested Inno Setup installer (`GearWin-Setup.exe`) and its accompanying SHA-256.
3. `GearWin-7.0.0-FINAL-Markdown.zip`: **12 tracked Markdown documents** preserving relative repository paths.
4. `GearWin-7.0.0-Offline-Clone-Kit.zip`: raw whole-disk expert clone script and manual for **independently booted Linux Live**.
5. `CLAUDE_CODE_HANDOFF_7.0.0.md`: implementation and audit handoff for Claude Code.
6. `SHA256SUMS_7.0.0.txt`: SHA-256 checksums for the supplied packages and the standalone installer EXE.

## Τι έχει επιβεβαιωθεί

- Automated .NET WPF and Windows/Linux migration tests.
- Linux unit tests of disk selection/safety and byte-for-byte copying/verification using virtual disk IMAGE FILES; no physical-disk writing.
- Published Windows installer contains recovery kit files (checked in build output AND installed Program Files).
- Windows 2022 clean installation, previous-version upgrade, in-app upgrade; Windows 2025 clean installation.
- SHA-256 of the installer EXE and ZIP source/Markdown packages checked locally against their CI-generated hashes.

## ΣΗΜΑΝΤΙΚΟ: μη πιστοποιημένες λειτουργίες

- No full-system bare-metal restoration from Windows Recovery Environment onto a replacement disk has been executed or boot-tested.
- No raw physical SSD/Windows system disk cloning and successful UEFI boot of its replacement disk has been executed or confirmed.
- No BitLocker/RAID/Storage Spaces, different physical sector sizes, damaged disks, and SSD physical host-write measurements were validated.
- The **raw clone utility overwrites the destination** and writes every source sector, including unused SSD space. Clonezilla Live's filesystem-aware guided workflow is preferable for ordinary SSD migrations.
- A successful `wbadmin` command/catalog check is NOT evidence of restored-system boot. Microsoft's full-system recovery runs from WinRE/Recovery Console.

Consequently, this is a CI-tested **release candidate**, not a certified real-hardware backup-and-recovery product. Complete the documented disposable-VM / spare-hardware acceptance tests before distributing as a production-safe disk recovery utility.