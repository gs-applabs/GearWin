#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/../.."
destination=build/linux-desktop
if [ "$#" -gt 0 ]; then destination="$1"; fi
out=$(realpath -m "$destination")
mkdir -p "$out"
stage=$(mktemp -d)
trap 'rm -rf -- "$stage"' EXIT
app="$stage/opt/gearwin-linux"
mkdir -p "$app/backend" "$stage/usr/share/applications" "$stage/DEBIAN"
dotnet publish migration/GearWin.Migration.Cli -c Release -r linux-x64 --self-contained true -o "$app/backend"
install -m 755 linux/desktop/gearwin-linux "$app/gearwin-linux"
install -m 644 linux/desktop/gearwin.py "$app/gearwin.py"
install -m 644 linux/desktop/gearwin-linux.desktop "$stage/usr/share/applications/gearwin-linux.desktop"
cat > "$stage/DEBIAN/control" <<'EOF'
Package: gearwin-linux
Version: 0.7.0~dev1
Section: utils
Priority: optional
Architecture: amd64
Maintainer: GS App Labs
Depends: python3, python3-tk, libc6, libgcc-s1, libstdc++6, zlib1g, libgssapi-krb5-2, libicu70 | libicu72 | libicu74 | libicu76 | libicu77 | libicu78, libssl3 | libssl3t64
Description: GearWin Linux read-only diagnostic desktop (development build)
 Native desktop frontend for the existing GearWin diagnostic core.
EOF
tar -C "$stage/opt" -czf "$out/gearwin-linux-x64.tar.gz" gearwin-linux
dpkg-deb --root-owner-group --build "$stage" "$out/gearwin-linux_0.7.0~dev1_amd64.deb"
