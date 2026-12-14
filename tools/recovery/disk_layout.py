#!/usr/bin/env python3
"""Record and check the layout of a whole GPT disk. Read-only: nothing here writes to a disk.

capture  records partitions, types, identifiers and filesystems of a disk into a manifest
check    reports what the manifest says about boot, recovery and BitLocker
plan     says whether a target disk can receive that layout without shrinking anything
verify   compares a disk with the manifest after it has been restored by other tools

A matching layout does not prove that Windows boots from the disk.
"""
import argparse
import json
import os
import re
import subprocess
import sys

SCHEMA = 1
GPT_TRAILER_SECTORS = 33  # backup partition entries and header at the end of a GPT disk
TYPES = {
    "C12A7328-F81F-11D2-BA4B-00A0C93EC93B": "esp",
    "E3C9E316-0B5C-4DB8-817D-F92DF00215AE": "msr",
    "DE94BBA4-06D1-4D40-A16A-BFD50179D6AC": "recovery",
    "EBD0A0A2-B9E5-4433-87C0-68B6B72699C7": "basic-data",
}
GUID = re.compile(r"\A[0-9A-F]{8}(-[0-9A-F]{4}){3}-[0-9A-F]{12}\Z")
DEVICE = re.compile(r"\A/dev/(sd[a-z]+|vd[a-z]+|nvme\d+n\d+|mmcblk\d+|loop\d+)\Z")
MAX_PARTITIONS = 128


def build_manifest(sfdisk, lsblk, disk):
    """Combine `sfdisk --json` and `lsblk -J -b` output for one disk."""
    table = sfdisk.get("partitiontable") or {}
    if table.get("label") != "gpt":
        raise ValueError("Only GPT disks are supported.")
    if table.get("device") != disk or table.get("unit") != "sectors":
        raise ValueError("Partition table does not describe the selected disk in sectors.")
    devices = [d for d in lsblk.get("blockdevices", []) if d.get("path") == disk and d.get("type") in ("disk", "loop")]
    if len(devices) != 1:
        raise ValueError("The selected whole disk is not listed exactly once.")
    device = devices[0]
    sector = int(table.get("sectorsize") or device.get("log-sec") or 0)
    if sector != int(device.get("log-sec") or 0):
        raise ValueError("Sector size differs between the partition table and the device.")
    children = {c.get("path"): c for c in device.get("children") or []}
    partitions = []
    for part in table.get("partitions", []):
        node = str(part.get("node") or "")
        number = re.search(r"(\d+)\Z", node)
        if not node.startswith(disk) or not number:
            raise ValueError("Unexpected partition node: " + node)
        kind = str(part.get("type") or "").upper()
        filesystem = str((children.get(node) or {}).get("fstype") or "")
        partitions.append({
            "number": int(number.group(1)),
            "start": int(part.get("start") or 0),
            "sectors": int(part.get("size") or 0),
            "type": kind,
            "uuid": str(part.get("uuid") or "").upper(),
            "name": str(part.get("name") or ""),
            "attributes": str(part.get("attrs") or ""),
            "filesystem": filesystem,
            "role": "bitlocker" if filesystem.lower() == "bitlocker" else TYPES.get(kind, "other"),
        })
    manifest = {
        "schema": SCHEMA,
        "disk": {
            "size": int(device.get("size") or 0),
            "sector": sector,
            "model": str(device.get("model") or "").strip(),
            "serial": str(device.get("serial") or "").strip(),
            "table_uuid": str(table.get("id") or "").upper(),
        },
        "partitions": sorted(partitions, key=lambda p: p["start"]),
    }
    validate(manifest)
    return manifest


def validate(manifest):
    """Reject a manifest that cannot describe a usable GPT disk. Manifests are untrusted input."""
    try:
        if manifest["schema"] != SCHEMA:
            raise ValueError("Unsupported manifest version.")
        disk, partitions = manifest["disk"], manifest["partitions"]
        sector, size = disk["sector"], disk["size"]
        if sector not in (512, 4096) or type(size) is not int or size <= 0 or size % sector:
            raise ValueError("Invalid disk geometry.")
        if not GUID.match(disk["table_uuid"]):
            raise ValueError("Missing GPT disk identifier.")
        if not isinstance(partitions, list) or not 0 < len(partitions) <= MAX_PARTITIONS:
            raise ValueError("Invalid partition count.")
        last, numbers, uuids = 0, set(), set()
        for part in partitions:
            start, length = part["start"], part["sectors"]
            if type(start) is not int or type(length) is not int or start < 34 * 512 // sector or length <= 0:
                raise ValueError("Invalid partition position.")
            if start < last:
                raise ValueError("Partitions overlap or are not in order.")
            last = start + length
            if not GUID.match(part["type"]) or not GUID.match(part["uuid"]):
                raise ValueError("Invalid partition identifier.")
            if type(part["number"]) is not int or part["number"] in numbers or part["uuid"] in uuids:
                raise ValueError("Duplicate partition.")
            numbers.add(part["number"])
            uuids.add(part["uuid"])
            if not all(isinstance(part[k], str) for k in ("name", "attributes", "filesystem", "role")):
                raise ValueError("Invalid partition description.")
        if last + GPT_TRAILER_SECTORS * 512 // sector > size // sector:
            raise ValueError("Partitions do not leave room for the backup partition table.")
    except (KeyError, TypeError) as error:
        raise ValueError("Incomplete manifest.") from error
    return manifest


def findings(manifest):
    """What a restore of this disk would be missing or has to watch out for."""
    validate(manifest)
    roles = [p["role"] for p in manifest["partitions"]]
    notes = []
    if "esp" not in roles:
        notes.append("No EFI system partition: this disk alone will not start a UEFI system.")
    if "basic-data" not in roles and "bitlocker" not in roles:
        notes.append("No Windows data partition.")
    if "recovery" not in roles:
        notes.append("No Windows recovery partition: WinRE is not part of this disk.")
    if "bitlocker" in roles:
        notes.append("BitLocker partition present: keep the recovery key; only a raw copy preserves it, "
                     "and the key may be asked for on first start.")
    return notes


def plan(manifest, target_size, target_sector):
    """Whether the recorded layout fits a target disk as it is. Nothing is shrunk or moved."""
    validate(manifest)
    disk = manifest["disk"]
    if target_sector != disk["sector"]:
        raise ValueError("The target uses a different sector size.")
    last = max(p["start"] + p["sectors"] for p in manifest["partitions"])
    required = (last + GPT_TRAILER_SECTORS * 512 // disk["sector"]) * disk["sector"]
    if target_size < required:
        raise ValueError(f"The target is too small: {required} bytes are needed and nothing is shrunk.")
    notes = findings(manifest)
    if target_size > disk["size"]:
        notes.append("The target is larger: move the backup partition table to its end afterwards. "
                     "Extra space stays unallocated; no partition is enlarged.")
        ordered = manifest["partitions"]
        if ordered[-1]["role"] == "recovery" and len(ordered) > 1:
            notes.append("The recovery partition is last: the Windows partition cannot be extended "
                         "into the extra space without moving it.")
    elif target_size < disk["size"]:
        notes.append("The target is smaller than the source disk but holds every partition: "
                     "the partition table has to be written for the new size.")
    return {"required_bytes": required, "notes": notes}


def compare(expected, actual):
    """Differences between the recorded layout and a restored disk. Empty means identical layout."""
    validate(expected)
    validate(actual)
    differences = []
    if expected["disk"]["sector"] != actual["disk"]["sector"]:
        differences.append("Sector size differs.")
    if expected["disk"]["table_uuid"] != actual["disk"]["table_uuid"]:
        differences.append("GPT disk identifier differs.")
    found = {p["number"]: p for p in actual["partitions"]}
    for part in expected["partitions"]:
        other = found.pop(part["number"], None)
        if other is None:
            differences.append(f"Partition {part['number']} is missing.")
            continue
        for key in ("start", "sectors", "type", "uuid", "attributes", "filesystem"):
            if part[key] != other[key]:
                differences.append(f"Partition {part['number']}: {key} differs.")
    differences.extend(f"Partition {number} is not in the manifest." for number in sorted(found))
    return differences


def _tool(name):
    for folder in ("/usr/sbin", "/usr/bin", "/sbin", "/bin"):
        path = os.path.join(folder, name)
        if os.path.isfile(path):
            return path
    raise ValueError(name + " is unavailable in system directories.")


def capture(disk):
    if not DEVICE.match(disk):
        raise ValueError("Name a whole disk such as /dev/sda or /dev/nvme0n1.")

    def read(*command):
        done = subprocess.run(command, check=True, capture_output=True, text=True, timeout=60)
        return json.loads(done.stdout)

    table = read(_tool("sfdisk"), "--json", disk)
    listing = read(_tool("lsblk"), "-J", "-b", "-o", "PATH,TYPE,SIZE,SERIAL,MODEL,LOG-SEC", disk)
    nodes = [str(p.get("node") or "") for p in (table.get("partitiontable") or {}).get("partitions", [])]
    if len(nodes) > MAX_PARTITIONS or not all(n.startswith(disk) and n[len(disk):].lstrip("p").isdigit() for n in nodes):
        raise ValueError("Unexpected partition nodes.")
    for device in listing.get("blockdevices", []):
        if device.get("path") == disk:
            device["children"] = [{"path": node, "fstype": probe(node)} for node in nodes]
    return build_manifest(table, listing, disk)


def probe(node):
    """Filesystem read from the partition itself. The device database that lsblk uses can be
    missing or stale, and a BitLocker partition must not be recorded as empty."""
    done = subprocess.run([_tool("blkid"), "-p", "-o", "value", "-s", "TYPE", node],
                          capture_output=True, text=True, timeout=60)
    if done.returncode == 2:  # nothing recognised
        return ""
    if done.returncode != 0:
        raise ValueError("Cannot read the partition: " + node)
    return done.stdout.strip()


def load(path):
    with open(path, "rb") as stream:
        data = stream.read(1024 * 1024 + 1)
    if len(data) > 1024 * 1024:
        raise ValueError("Manifest is too large.")
    return validate(json.loads(data))


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    commands = parser.add_subparsers(dest="command", required=True)
    for name in ("capture", "check", "plan", "verify"):
        sub = commands.add_parser(name)
        sub.add_argument("--manifest", required=True)
        if name in ("capture", "plan", "verify"):
            sub.add_argument("--disk", required=True)
    args = parser.parse_args(argv)
    try:
        if args.command == "capture":
            manifest = capture(args.disk)
            with open(args.manifest, "x", encoding="utf-8") as stream:  # never overwrite
                json.dump(manifest, stream, indent=2)
                stream.flush()
                os.fsync(stream.fileno())
            for note in findings(manifest):
                print("NOTE:", note)
            print("Layout recorded. This is not a backup of any data.")
        elif args.command == "check":
            for note in findings(load(args.manifest)) or ["EFI, Windows and recovery partitions are recorded."]:
                print(note)
        elif args.command == "plan":
            recorded = load(args.manifest)
            target = capture_size(args.disk)
            result = plan(recorded, *target)
            print("Required bytes:", result["required_bytes"])
            for note in result["notes"]:
                print("NOTE:", note)
        else:
            differences = compare(load(args.manifest), capture(args.disk))
            for difference in differences:
                print("DIFFERENT:", difference)
            if differences:
                return 1
            print("Layout matches the manifest. Data and booting are NOT verified.")
        return 0
    except (OSError, ValueError, subprocess.SubprocessError) as error:
        print("Refused:", error, file=sys.stderr)
        return 2


def capture_size(disk):
    """Size and sector size of a target disk, which may have no partition table yet."""
    if not DEVICE.match(disk):
        raise ValueError("Name a whole disk such as /dev/sda or /dev/nvme0n1.")
    done = subprocess.run([_tool("lsblk"), "-J", "-b", "-d", "-o", "PATH,TYPE,SIZE,LOG-SEC", disk],
                          check=True, capture_output=True, text=True, timeout=30)
    devices = json.loads(done.stdout).get("blockdevices", [])
    if len(devices) != 1 or devices[0].get("type") not in ("disk", "loop"):
        raise ValueError("The target is not a whole disk.")
    return int(devices[0]["size"]), int(devices[0]["log-sec"])


if __name__ == "__main__":
    sys.exit(main())
