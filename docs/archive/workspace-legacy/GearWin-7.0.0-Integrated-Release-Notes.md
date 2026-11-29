# GearWin 7.0.0 — Direct integration without forks

Branch: `gs-applabs/GearWin`, `release/7.0.0-validation`  
Commit: `80ca071092c2613a489b5160cd709d36b9d444b0`  
CI run: https://github.com/gs-applabs/GearWin/actions/runs/45179016210

## Integrated changes

- Offline raw cloning: stricter block-device identities, kernel holders, LVM/RAID exclusions, logical sector and geometry validation, exclusive device access, SHA-256 verification.
- Optional used-block **partition image backup**, via installed Partclone commands. No Partclone source/binary is forked or included. Checks source, separate output storage, image format, duplicate paths; verifies image with `partclone.chkimg`, writes SHA-256 JSON manifest.
- Windows wbadmin: compare backup catalogs before/after; limit diagnostic output; metadata queries time out while ongoing image backups are not force-killed.
- WPF export kit includes raw cloner + Partclone adapter + README; installer E2E verifies installed assets.
- Python virtual-image and negative security tests, Windows WPF tests, migration tests, installer CI.

## Explicit limits

The Partclone adapter is for **individual partition images only**, not complete Windows disk restoration. It does not install Partclone automatically and does not perform destructive partition restore. The raw cloner is a separate Linux Live expert utility and writes the whole disk capacity, including unused blocks. Full Windows 11 UEFI boot after a clone/restore, BitLocker on real hardware, and SSD physical write counters remain untested. No code was forked or copied from GPL projects.

The source/Markdown/installer files in this package are from the same GitHub Actions commit. SHA256SUMS in this bundle allows verifying each archive.