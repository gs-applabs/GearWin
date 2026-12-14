#!/usr/bin/env python3
"""Copy a small bootable Linux disk with the GearWin copy engine and boot the copy in QEMU.

Only for a disposable GitHub Linux runner, as root. The source is a downloaded CirrOS test image;
source and target are loop devices over files in a temporary folder. No physical disk is opened.
"""
import hashlib
import os
from contextlib import ExitStack
from pathlib import Path
import re
import shutil
import stat
import subprocess
import sys
import tempfile
import time
import urllib.request

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "recovery"))
import disk_layout  # noqa: E402
import gearwin_clone as raw  # noqa: E402

BASE = "https://download.cirros-cloud.net/0.6.2/"
IMAGE = "cirros-0.6.2-x86_64-disk.img"


def run(*args, timeout=300):
    return subprocess.run(args, check=True, capture_output=True, text=True, timeout=timeout).stdout.strip()


def download(folder):
    sums = urllib.request.urlopen(BASE + "MD5SUMS", timeout=120).read().decode()
    expected = next(line.split()[0] for line in sums.splitlines() if line.split()[-1].lstrip("*") == IMAGE)
    path = folder / IMAGE
    with urllib.request.urlopen(BASE + IMAGE, timeout=300) as reply, path.open("xb") as out:
        shutil.copyfileobj(reply, out)
    data = path.read_bytes()
    if hashlib.md5(data).hexdigest() != expected:
        raise ValueError("Test image checksum differs from the published list.")
    print("test image", IMAGE, len(data), "bytes, sha256", hashlib.sha256(data).hexdigest())
    return path


def attach(stack, file, readonly=False):
    device = run("losetup", "--find", "--show", "--partscan", *(["--read-only"] if readonly else []), str(file))
    if not re.fullmatch(r"/dev/loop\d+", device) or not stat.S_ISBLK(os.stat(device).st_mode):
        raise RuntimeError("Unexpected loop device.")
    backing = run("losetup", "--noheadings", "--output", "BACK-FILE", device)
    if Path(backing).resolve() != file.resolve():
        raise RuntimeError("Loop backing file differs from fixture.")
    stack.callback(run, "losetup", "--detach", device)
    run("udevadm", "settle")
    return device


def boot(label, disk, firmware):
    log = disk.parent / f"serial-{label}.log"
    command = ["qemu-system-x86_64", "-m", "768", "-nographic", "-no-reboot", "-monitor", "none",
               "-serial", f"file:{log}", "-display", "none",
               "-drive", f"file={disk},format=raw,if=virtio,snapshot=on",
               "-netdev", "user,id=n0,restrict=on", "-device", "virtio-net-pci,netdev=n0"]
    accelerated = os.access("/dev/kvm", os.R_OK | os.W_OK)
    command += ["-accel", "kvm", "-cpu", "host"] if accelerated else ["-accel", "tcg"]
    command += firmware
    print(f"boot {label}: {'KVM' if accelerated else 'software emulation'}")
    started = time.monotonic()
    process = subprocess.Popen(command, stdin=subprocess.DEVNULL)
    try:
        while time.monotonic() - started < 600:
            text = log.read_text(errors="replace") if log.exists() else ""
            if re.search(r"login:", text):
                print(f"boot {label}: login prompt after {time.monotonic() - started:.0f} s")
                return
            if process.poll() is not None:
                break
            time.sleep(3)
        print((log.read_text(errors="replace") if log.exists() else "")[-4000:])
        raise AssertionError(f"boot {label}: no login prompt")
    finally:
        if process.poll() is None:
            process.kill()
            process.wait(timeout=30)
        artifacts = os.environ.get("BOOT_ARTIFACTS")
        if artifacts and log.exists():
            shutil.copy(log, Path(artifacts) / log.name)


def main():
    if os.geteuid() != 0 or os.environ.get("GITHUB_ACTIONS") != "true":
        raise SystemExit("Requires a disposable GitHub Linux runner and root.")
    with tempfile.TemporaryDirectory(prefix="gearwin-boot-") as temp:
        root = Path(temp)
        source = root / "source.raw"
        run("qemu-img", "convert", "-O", "raw", str(download(root)), str(source))
        size = source.stat().st_size
        target = root / "target.raw"
        with target.open("xb") as stream:
            stream.truncate(size + 64 * 1024 * 1024)

        with ExitStack() as stack:
            a = attach(stack, source, readonly=True)
            b = attach(stack, target)
            recorded = disk_layout.capture(a)
            print("source layout:", [(p["number"], p["role"], p["filesystem"]) for p in recorded["partitions"]])
            with ExitStack() as claims:
                reader = os.open(a, os.O_RDONLY | os.O_EXCL)
                claims.callback(os.close, reader)
                writer = os.open(b, os.O_RDWR | os.O_EXCL)
                claims.callback(os.close, writer)
                raw.sysfs_safety(os.fstat(reader))
                raw.sysfs_safety(os.fstat(writer))
                raw.validate_geometry(raw.get_geometry(reader), raw.get_geometry(writer), size)
                if not raw.copy_verified_handles(reader, writer, size):
                    raise AssertionError("Copy verification failed.")
            print("copied and verified", size, "bytes")
            subprocess.run(["blockdev", "--rereadpt", b], check=False, timeout=60)
            run("udevadm", "settle")
            differences = disk_layout.compare(recorded, disk_layout.capture(b))
            print("layout differences on the larger target:", differences)
            if differences:
                raise AssertionError("The copied layout differs from the source.")

        boot("bios", target, [])
        code = next((p for p in ("/usr/share/OVMF/OVMF_CODE_4M.fd", "/usr/share/OVMF/OVMF_CODE.fd") if os.path.isfile(p)), None)
        if not code:
            raise AssertionError("UEFI firmware is not installed on the runner.")
        variables = root / "vars.fd"
        shutil.copy(code.replace("CODE", "VARS"), variables)
        boot("uefi", target, ["-drive", f"if=pflash,format=raw,readonly=on,file={code}",
                              "-drive", f"if=pflash,format=raw,file={variables}"])
    print("RESULT: the copied disk boots with BIOS and UEFI firmware in QEMU")


if __name__ == "__main__":
    main()
