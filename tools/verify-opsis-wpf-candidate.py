#!/usr/bin/env python3
"""Read-only admission of the frozen Unified 0.7.0 WPF QA artifact.

No network, no DLL execution, no installer or production promotion.
Optionally extract only the verified payload into a new directory.
"""
import argparse
import hashlib
import io
import json
from pathlib import Path
import zipfile

OUTER = "96b0c25755cf5659c062092a1e33f2c341167ae5afde2db5ee0dfbbe550ddc96"
INNER = "0f8445a9d2038a1624bea73cf06ec4ed3649fb0537621efb5acb58d5de8fb271"
DLL = "7dba792bc8721780ef1f405ce485a4e7798d7ae316d3dfbfe58b5049a9c086ab"
SOURCE = "86e34e326175d818b8e9de756c2bc2a84fe741b6"
RUN = "49213215909"
PACKAGE = "Opsis.UI.Wpf-0.6.1-net11.zip"
DLL_NAME = "Opsis.UI.Wpf.dll"
MAX = 1024 * 1024


def digest(data):
    return hashlib.sha256(data).hexdigest()


def require(condition, message):
    if not condition:
        raise ValueError(message)


def strict_object(pairs):
    obj = {}
    for key, value in pairs:
        require(key not in obj, "duplicate manifest field")
        obj[key] = value
    return obj


def exact_members(archive, names):
    entries = archive.infolist()
    require(len(entries) == len(names) and set(archive.namelist()) == set(names),
            "unexpected or duplicate archive members")
    require(all(0 <= entry.file_size <= MAX for entry in entries), "oversized member")


def verify(path):
    with path.open("rb") as stream:
        raw = stream.read(MAX + 1)
    require(len(raw) <= MAX, "oversized artifact")
    raw_hash = digest(raw)
    outer_manifest = None
    if raw_hash == INNER:
        # Exact immutable package in the public delivery tree; survives CI artifact expiry.
        package = raw
    else:
        require(raw_hash == OUTER, "artifact SHA-256 mismatch")
        with zipfile.ZipFile(io.BytesIO(raw)) as outer:
            exact_members(outer, [PACKAGE, PACKAGE + ".sha256", "candidate/manifest.json"])
            package = outer.read(PACKAGE)
            require(digest(package) == INNER, "inner package SHA-256 mismatch")
            require(outer.read(PACKAGE + ".sha256").decode("ascii").split() == [INNER, PACKAGE],
                    "package checksum mismatch")
            outer_manifest = outer.read("candidate/manifest.json")
    with zipfile.ZipFile(io.BytesIO(package)) as inner:
        exact_members(inner, ["LICENSE", "manifest.json", DLL_NAME, DLL_NAME + ".sha256",
                              "resource-audit.json", "smoke.txt"])
        manifest_bytes = inner.read("manifest.json")
        if outer_manifest is not None:
            require(manifest_bytes == outer_manifest, "manifest copies differ")
        manifest = json.loads(manifest_bytes.decode("utf-8-sig"), object_pairs_hook=strict_object)
        require(type(manifest) is dict and type(manifest.get("schema")) is int and manifest["schema"] == 1,
                "unsupported manifest schema")
        expected = {"version": "0.6.1", "targetFramework": "net11.0-windows",
                    "assemblyName": "Opsis.UI.Wpf", "assemblyVersion": "0.6.1.0",
                    "fileVersion": "0.6.1.0", "sha256": DLL, "source": SOURCE,
                    "run": RUN, "status": "verified-candidate"}
        require(all(manifest.get(key) == value for key, value in expected.items()),
                "candidate identity mismatch")
        data = inner.read(DLL_NAME)
        require(len(data) == 43520 and digest(data) == DLL, "DLL SHA-256 or size mismatch")
        require(inner.read(DLL_NAME + ".sha256").decode("ascii").split() == [DLL, DLL_NAME],
                "DLL checksum mismatch")
        payload = {name: inner.read(name) for name in
                   (DLL_NAME, DLL_NAME + ".sha256", "manifest.json", "LICENSE")}
    report = {"status": "verified-development-candidate-only", "productionApproved": False,
              "artifactId": 16716909385, "artifactSha256": OUTER if outer_manifest is not None else None,
              "inputSha256": raw_hash, "packageSha256": INNER,
              "dllSha256": DLL, "dllBytes": len(data), "source": SOURCE, "run": RUN,
              "assemblyIdentityFromManifest": expected["assemblyName"] + " " + expected["assemblyVersion"]}
    return report, payload


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("artifact", type=Path)
    parser.add_argument("--extract-to", type=Path, help="new directory only; QA use")
    args = parser.parse_args()
    report, payload = verify(args.artifact)
    if args.extract_to is not None:
        args.extract_to.mkdir(parents=False, exist_ok=False)
        for name, data in payload.items():
            with (args.extract_to / name).open("xb") as stream:
                stream.write(data)
        report["qaDll"] = str((args.extract_to / DLL_NAME).resolve())
    print(json.dumps(report, indent=2))


if __name__ == "__main__":
    main()
