import copy
import importlib.util
from pathlib import Path
import sys
import unittest

path = Path(__file__).resolve().parents[1] / "disk_layout.py"
spec = importlib.util.spec_from_file_location("disk_layout", path)
layout = importlib.util.module_from_spec(spec)
sys.modules[spec.name] = layout
spec.loader.exec_module(layout)

ESP = "C12A7328-F81F-11D2-BA4B-00A0C93EC93B"
DATA = "EBD0A0A2-B9E5-4433-87C0-68B6B72699C7"
RECOVERY = "DE94BBA4-06D1-4D40-A16A-BFD50179D6AC"
SIZE = 1_000_000 * 512


def part(number, start, sectors, kind):
    return {"node": f"/dev/sda{number}", "start": start, "size": sectors, "type": kind,
            "uuid": f"0000000{number}-1111-2222-3333-444444444444"}


def inputs(filesystem="ntfs"):
    sfdisk = {"partitiontable": {
        "label": "gpt", "id": "AAAAAAAA-1111-2222-3333-444444444444", "device": "/dev/sda",
        "unit": "sectors", "sectorsize": 512,
        "partitions": [part(1, 2048, 204800, ESP), part(2, 206848, 600000, DATA), part(3, 806848, 100000, RECOVERY)]}}
    lsblk = {"blockdevices": [{"path": "/dev/sda", "type": "disk", "size": SIZE, "serial": "S1", "model": "Test",
                               "log-sec": 512, "children": [
                                   {"path": "/dev/sda1", "fstype": "vfat"},
                                   {"path": "/dev/sda2", "fstype": filesystem},
                                   {"path": "/dev/sda3", "fstype": "ntfs"}]}]}
    return sfdisk, lsblk


class DiskLayoutTests(unittest.TestCase):
    def setUp(self):
        self.manifest = layout.build_manifest(*inputs(), "/dev/sda")

    def test_roles_and_findings(self):
        self.assertEqual(["esp", "basic-data", "recovery"], [p["role"] for p in self.manifest["partitions"]])
        self.assertEqual([], layout.findings(self.manifest))
        encrypted = layout.build_manifest(*inputs("BitLocker"), "/dev/sda")
        self.assertTrue(any("BitLocker" in n for n in layout.findings(encrypted)))

    def test_only_gpt_of_the_selected_disk(self):
        sfdisk, lsblk = inputs()
        sfdisk["partitiontable"]["label"] = "dos"
        with self.assertRaises(ValueError):
            layout.build_manifest(sfdisk, lsblk, "/dev/sda")
        with self.assertRaises(ValueError):
            layout.build_manifest(*inputs(), "/dev/sdb")

    def test_untrusted_manifests_are_refused(self):
        def broken(change):
            value = copy.deepcopy(self.manifest)
            change(value)
            with self.assertRaises(ValueError):
                layout.validate(value)

        broken(lambda m: m.pop("disk"))
        broken(lambda m: m["partitions"][1].update(start=2048))
        broken(lambda m: m["partitions"][2].update(sectors=10_000_000))
        broken(lambda m: m["partitions"][1].update(uuid=m["partitions"][0]["uuid"]))
        broken(lambda m: m["partitions"][0].update(type="x; rm"))
        broken(lambda m: m["disk"].update(sector=513))
        broken(lambda m: m.update(partitions=[]))

    def test_plan_never_shrinks(self):
        same = layout.plan(self.manifest, SIZE, 512)
        self.assertEqual([], same["notes"])
        smaller = layout.plan(self.manifest, same["required_bytes"], 512)
        self.assertTrue(any("smaller" in n for n in smaller["notes"]))
        larger = layout.plan(self.manifest, SIZE * 2, 512)
        self.assertTrue(any("unallocated" in n for n in larger["notes"]))
        self.assertTrue(any("recovery partition is last" in n for n in larger["notes"]))
        for size, sector in ((same["required_bytes"] - 512, 512), (SIZE, 4096)):
            with self.assertRaises(ValueError):
                layout.plan(self.manifest, size, sector)

    def test_verification_lists_every_difference(self):
        self.assertEqual([], layout.compare(self.manifest, copy.deepcopy(self.manifest)))
        restored = copy.deepcopy(self.manifest)
        restored["partitions"][1]["filesystem"] = ""
        del restored["partitions"][2]
        differences = layout.compare(self.manifest, restored)
        self.assertEqual(["Partition 2: filesystem differs.", "Partition 3 is missing."], differences)

    def test_capture_requires_a_whole_disk_name(self):
        for name in ("/dev/sda1", "sda", "/dev/../etc/passwd", "/dev/nvme0n1p2"):
            with self.assertRaises(ValueError):
                layout.capture(name)


if __name__ == "__main__":
    unittest.main()
