#!/usr/bin/env python3
"""Create or extend one offline Git bundle; never delete project attachments.
Requires Git, Python 3 and authenticated access to the private repository.
Includes reachable Git history, not LFS objects, Actions artifacts or workspace files.
"""
import argparse
import os
from pathlib import Path
import subprocess
import tempfile

URL = "https://github.com/gs-applabs/GearWin.git"
RC1 = "41cff0db87606c2b8249517f6300caf07e0c6099"
FINAL_BASE = "cf31036b336b63d71b7c536cda2437bcbde226b7"


def run(*args, cwd=None, capture=False):
    return subprocess.run(["git", *map(str, args)], cwd=cwd, check=True,
                          text=True, stdout=subprocess.PIPE if capture else None).stdout


def backup(destination):
    destination = Path(destination).expanduser().absolute()
    if destination.is_symlink():
        raise ValueError("Bundle destination must not be a symbolic link.")
    destination = destination.resolve()
    if destination.suffix != ".bundle" or not destination.parent.is_dir():
        raise ValueError("Choose an existing parent directory and a .bundle filename.")
    if destination.is_symlink() or (destination.exists() and not destination.is_file()):
        raise ValueError("Invalid bundle destination.")
    # Same-volume temporary storage; old bundle remains until all checks pass.
    with tempfile.TemporaryDirectory(prefix=".gearwin-backup-", dir=destination.parent) as temp:
        repo = Path(temp) / "mirror.git"
        stage = Path(temp) / "verified.bundle"
        run("init", "--bare", repo)
        if destination.exists():
            run("bundle", "verify", destination, cwd=repo)
            run("fetch", "--no-tags", destination, "+refs/*:refs/*", cwd=repo)
        # Keep previous branch/tag tips even if upstream refs are moved later.
        refs = run("for-each-ref", "--format=%(objectname)", "refs/heads", "refs/tags",
                   cwd=repo, capture=True)
        for sha in set(refs.splitlines()):
            run("update-ref", "refs/gearwin-history/" + sha, sha, cwd=repo)
        run("fetch", "--no-tags", URL, "+refs/heads/*:refs/heads/*",
            "+refs/tags/*:refs/tags/*", cwd=repo)
        actual = run("rev-parse", "refs/heads/release/7.1.0-rc1", cwd=repo, capture=True).strip()
        if actual != RC1:
            raise RuntimeError("Frozen RC1 differs from the recorded SHA; old bundle preserved.")
        run("merge-base", "--is-ancestor", FINAL_BASE, "refs/heads/release/7.1.0-final", cwd=repo)
        run("fsck", "--full", cwd=repo)
        run("bundle", "create", stage, "--all", cwd=repo)
        # An empty separate repository proves the bundle does not require the working mirror.
        check = Path(temp) / "check.git"
        run("init", "--bare", check)
        run("bundle", "verify", stage, cwd=check)
        run("fetch", "--no-tags", stage, "+refs/*:refs/*", cwd=check)
        run("fsck", "--full", cwd=check)
        expected = run("for-each-ref", "--format=%(refname) %(objectname)", cwd=repo, capture=True)
        observed = run("for-each-ref", "--format=%(refname) %(objectname)", cwd=check, capture=True)
        if expected != observed:
            raise RuntimeError("Restored refs differ; old bundle preserved.")
        os.replace(stage, destination)
    print("Verified cumulative Git backup:", destination)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("destination", help="Path to the single cumulative .bundle file")
    backup(parser.parse_args().destination)
