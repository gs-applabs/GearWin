# Windows disk backup, recovery and cloning

## Back up Windows

1. Connect a backup volume on a separate physical disk. In GearWin, open the recovery card, select the volume and confirm the backup.
2. GearWin uses Windows Backup to capture the volumes Windows identifies as critical for system recovery. Keep a separate backup of files on other volumes you need to preserve.
3. With the backup volume still selected, view backup versions and confirm that Windows lists the newly created image on that volume. Record its date and source computer. Safely eject the backup disk when finished.

## Recover onto a replacement disk

Use Windows Recovery Environment and its system image recovery workflow. Boot from Windows installation or recovery media if the computer cannot reach recovery mode. Connect the image disk and the intended replacement disk, and disconnect other disks that are not needed for recovery. Select the recorded image and check the destination before confirming. Recovery may overwrite the destination. Keep the original disk disconnected for the first boot. Verify that Windows starts, expected partitions are present, and sample files open.

[Microsoft system recovery documentation](https://learn.microsoft.com/windows-server/administration/windows-commands/wbadmin-start-sysrecovery)

## Clone directly onto a second disk

Use the offline disk-to-disk workflow in Clonezilla Live. Keep a separate backup and have any BitLocker recovery keys available before starting. Power down Windows before booting the cloning media. Identify source and destination by model, capacity and serial number where available. Use a destination at least as large as the source. Every existing partition on the destination is subject to replacement. After cloning, shut down, disconnect the source, and boot from the destination alone. Check the Windows and recovery partitions and open sample files.

[Clonezilla Live disk-to-disk walkthrough](https://clonezilla.org/show-live-doc-content.php?topic=clonezilla-live/doc/03_Disk_to_disk_clone)

## Validation on Windows

Use a disposable UEFI Windows VM with a source disk, a distinct image disk and a blank replacement disk. Include a second volume on the source disk to check that GearWin rejects it as an image target. Confirm the selected image disk appears in the backup catalog and that invalid or disconnected targets surface an error. Restore the image to a blank replacement disk using recovery media and boot it with the source detached. Repeat with a fresh replacement disk for the direct clone. Record the Windows build, firmware mode, disk identities, result of each boot and sample file checks. Repeat on spare physical hardware for controller, firmware and driver coverage.

For SSD activity, collect Windows Process Monitor file-write events for GearWin and its child processes during 30 minutes of idle, an update scan and a backup. Record writes and bytes by path, with the image volume identified separately. Logical file writes and physical SSD host writes are different measurements. Use the SSD's host-write counter before and after each scenario when testing physical hardware.


## Offline cloning kit — expert option

The Windows app can export `gearwin_clone.py` and `README.md` as an offline kit.
The script supports a complete raw disk-to-disk copy when started in Linux Live:
checks disk identities, mounted partitions and capacities, requires two interactive
erase confirmations, then verifies the full copied source byte range with SHA-256.
The tool **never clones the active Windows system in place**. It writes *all source
sectors*, including unused SSD space, so ordinary SSD migrations should use the
official Clonezilla filesystem-aware procedure instead. Physical UEFI clone boot
remains an unverified acceptance criterion. Reagentc /info offers a read-only WinRE
status in GearWin; Microsoft full-system recovery is run from Windows Recovery.

## Final acceptance matrix — disposable machines only

This is the test plan, not completed certification. Pin the exact candidate SHA, installer SHA-256, recovery-kit hash, Windows/Linux build, VM provider and firmware configuration before testing. Use synthetic data, never a user's production disks. Keep the original source disconnected at the first restored boot; never confuse a successful backup command with a successful recovery.

| Case | Fixture and acceptance evidence |
|---|---|
| R01 | UEFI/GPT Windows 11 with EFI, MSR, OS, WinRE and separate data volume; record disk identifiers and partition layout before backup. Verify catalog entry and independently read a sample file manifest. |
| R02 | Reject image target on the same physical disk, ambiguous identifiers, disconnected volume and insufficient space. Record unchanged source and destination; no unexpected writes. |
| R03 | Restore the image to a new blank disk in WinRE; source disconnected. Capture firmware boot, login, partition layout, WinRE status and SHA-256 of synthetic files. |
| R04 | Offline raw clone to equal/larger disposable disk; reject smaller target and mounted disk. Compare copied bytes and boot destination independently. Test Partclone separately on supported filesystems. |
| R05 | BitLocker-enabled disposable fixture with recovery key stored outside the guest; document expected unlock/recovery behavior and verify access. Never expose the key in artifacts. Do not promise encryption preservation without evidence. |
| R06 | Fault injection: disconnect target, interrupt staging/verification, corrupt image or manifest; demonstrate explicit failure or unconfirmed status, no source modification, no automatic destructive retry. |
| R07 | Repeat representative scenarios on independent free VM provider (if registered and available), and spare physical UEFI device for actual controller/firmware coverage. Record unavailable infrastructure as BLOCKED, never as PASS. |

Evidence per case: candidate SHA, fixture identifiers (redacted), before/after hashes and layout, commands/results, boot and login evidence, elapsed time, logical write counters and explicit PASS/FAIL/BLOCKED/NOT RUN. Retain reports with the final certification artifact. No paid resources without user approval. Existing GitHub Windows hosted and Linux loop tests cannot prove bare-metal boot or physical controller behavior. This plan satisfies documentation scope I06; actual execution remains T03/T06/T07 and missing implementation I04.
