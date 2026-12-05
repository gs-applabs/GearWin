# GearWin offline clone (expert, raw disk-to-disk)

The Windows GUI can export this kit as a ZIP. The executable script is intended
to run from separately booted Linux Live media, not from the running Windows OS.
Required: Python 3.10+, lsblk, root privileges, boot=live or boot=casper.

Recommended for normal SSD upgrades: the official [Clonezilla Live guide](https://clonezilla.org/show-live-doc-content.php?topic=clonezilla-live/doc/03_Disk_to_disk_clone).
Clonezilla normally copies used filesystem data; this optional raw tool writes the
**entire source capacity** (including unused sectors) to the destination SSD.

Run from the Linux Live terminal:

    python3 gearwin_clone.py list
    python3 gearwin_clone.py plan --source /dev/nvme0n1 --target /dev/sdb
    sudo python3 gearwin_clone.py execute --source /dev/nvme0n1 --target /dev/sdb

Confirm source and target by model, serial and capacity before copying.
Unplug all unnecessary disks. The script prevents cloning from a mounted disk,
requires an offline Live boot and demands TWO independent typed confirmations.
**The entire destination disk is irreversibly destroyed.** Have independent backups
and BitLocker recovery keys. Both source and destination must be whole physical
disks, with target capacity equal or larger. This does not shrink partitions.

After SHA-256 verification completes, power off and disconnect the original
source disk before testing a boot from the clone. GPT partitions copied to a
larger disk may need a separate partition-table backup header relocation and
partition resize; no automatic expansion is implemented. Firmware, BitLocker,
Storage Spaces, defective sectors, hardware changes, and UEFI boot can complicate
real-world cloning.

Unit tests exercise virtual disk image files only. **Real hardware/UEFI boot
restoration has not been verified.** Do not use this on your only copy of data.
Windows image recovery should be performed in Windows Recovery Environment;
Microsoft documents wbadmin start sysrecovery as a Recovery Console command:
https://learn.microsoft.com/windows-server/administration/windows-commands/wbadmin-start-sysrecovery

Additional execution safeguards: require serial or WWN and kernel major/minor, recheck after both typed confirmations, claim both whole block devices exclusively, reject active kernel holders, verify actual device capacity/read-only state and keep descriptors open for the entire copy and SHA-256 readback. Missing identifiers or busy devices fail closed. These safeguards cannot prove all hardware aliases, hotplug races or offline conditions; do not bypass them. Verification covers the source-sized byte range, not any extra sectors on a larger target. A failed/interrupted copy may leave an unbootable target. No automatic retry or rollback is attempted.

Raw clone now also compares logical sector sizes from lsblk and native BLKSSZGET on the held descriptors. Unknown or different geometry is refused. Larger target trailing sectors remain unchanged; this is not a secure erase.

## Whole disk layout record (read-only)

`disk_layout.py` never writes to a disk. It records the GPT layout of a whole disk (EFI, Windows,
recovery partitions, identifiers, filesystems, BitLocker), says whether another disk can receive that
layout without shrinking anything, and compares a restored disk with the record:

    sudo python3 disk_layout.py capture --disk /dev/nvme0n1 --manifest /mnt/backup/layout.json
    python3 disk_layout.py check --manifest /mnt/backup/layout.json
    sudo python3 disk_layout.py plan --manifest /mnt/backup/layout.json --disk /dev/sdb
    sudo python3 disk_layout.py verify --manifest /mnt/backup/layout.json --disk /dev/sdb

The record is not a backup of data. It does not create partitions, resize them, copy EFI or recovery
contents, repair boot entries or unlock BitLocker. A matching layout does not prove the disk boots.

## Optional Partclone partition image (experimental)

Install the distro's Partclone tools separately; no GPL program binaries are bundled. The exported kit contains `partclone_adapter.py`. Use a separately booted Live environment; root-owned non-writable-to-others directory ancestry on a separate mounted ext2/3/4 or XFS partition; reserve at least source capacity plus 64 MiB. All source disk partitions must be offline, with identifiable physical parents and known geometry. The adapter creates a partition image, not a bootable disk layout. An experimental offline partition restore is also available for newly generated images containing explicit source geometry. It holds an exclusive read-only source descriptor and pinned output directory, passes file-descriptor paths to Partclone, checks its image, computes SHA-256, publishes without overwrite, and fsyncs image/manifest. If a Partclone build rejects descriptor paths/claims, stop; never bypass. A failed publication may leave an image without a manifest: treat it as incomplete. The manifest is integrity metadata, not an authenticated signature. Verify from a trusted path, without root if possible. No unsupported filesystem fallback.

    python3 partclone_adapter.py plan --device /dev/sda1 --output /mnt/backup/partition.pcl
    sudo python3 partclone_adapter.py backup --device /dev/sda1 --output /mnt/backup/partition.pcl
    python3 partclone_adapter.py verify --output /mnt/backup/partition.pcl

The optional feature is experimental until tested on disposable loop devices and physical-partition acceptance environments. A SHA-256-only result explicitly does not certify Partclone internal format. GPT/EFI/boot/WinRE restore separately. Partclone CLI references: https://partclone.org/usage/partclone.php and https://partclone.org/usage/partclone.chkimg.php .


### Experimental offline partition restore

**Destructive: the selected destination partition's data will be overwritten.** The image and its JSON manifest must be on a separate mounted supported physical backup volume with trusted root-owned directory ancestry and ordinary root-owned single-link files. Both target and all sibling partitions on its disk must be offline. Use a disposable target until tested. Only a partition of exactly the recorded capacity and logical sector size is supported. Legacy manifests without geometry can still be verified, but are refused for restore. No partition-table changes, resizing, EFI/boot entry repair, encryption conversion, or rollback.

    python3 partclone_adapter.py restore-plan --device /dev/sdX1 --output /mnt/backup/partition.pcl
    sudo python3 partclone_adapter.py restore --device /dev/sdX1 --output /mnt/backup/partition.pcl

Replace /dev/sdX1 only after independently identifying the disposable target by serial, WWN, capacity and partition number. The preview does not write or verify image integrity. Execution requires root, Live boot, two typed confirmations, matching geometry, trusted local Partclone/checker, verified image size/hash, exclusive target descriptor, holder checks and revalidated physical topology. Do not retry with unrestricted paths if the engine refuses descriptor access. Completion means the Partclone command finished and the filesystem signature matched; full used-block readback and boot are NOT verified. An interrupted or failed restore may leave the target unusable. Do not use as the only recovery copy.
