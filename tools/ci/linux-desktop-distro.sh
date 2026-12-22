#!/bin/sh
# Native UI compatibility, ordinary disposable distro container; no host /dev mount.
set -eu
[ "$GITHUB_ACTIONS" = true ]
cd /w
. /etc/os-release
rid=linux-x64
case "$ID" in
  debian|ubuntu)
    apt-get update -qq
    DEBIAN_FRONTEND=noninteractive apt-get install -y -qq python3 python3-tk xvfb imagemagick curl ca-certificates bash libicu-dev libssl-dev libkrb5-3 libstdc++6 zlib1g fonts-dejavu-core ;;
  fedora)
    dnf install -y -q python3 python3-tkinter xorg-x11-server-Xvfb ImageMagick curl ca-certificates bash libicu openssl-libs krb5-libs libstdc++ zlib dejavu-sans-fonts ;;
  arch)
    pacman -Sy --noconfirm --needed python tk xorg-server-xvfb imagemagick curl ca-certificates bash icu openssl krb5 gcc-libs zlib ttf-dejavu ;;
  opensuse*)
    zypper --non-interactive --gpg-auto-import-keys refresh
    zypper --non-interactive install -y python3 python3-tk xorg-x11-server ImageMagick curl ca-certificates bash libicu-devel libopenssl-devel krb5 libstdc++6 zlib dejavu-fonts gawk findutils ;;
  alpine)
    apk add --no-cache python3 python3-tkinter xvfb imagemagick curl ca-certificates bash icu-libs libstdc++ libgcc krb5-libs zlib openssl font-dejavu
    rid=linux-musl-x64 ;;
  *) echo "Unsupported distro: $ID"; exit 2 ;;
esac
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 HOME=/tmp/home
mkdir -p "$HOME" /out/screenshots /tmp/gearwin-desktop/backend
curl -fsSL https://dot.net/v1/dotnet-install.sh -o /tmp/dotnet-install.sh
bash /tmp/dotnet-install.sh --channel 11.0 --install-dir /opt/dotnet
export PATH="/opt/dotnet:$PATH"
dotnet test migration/GearWin.Migration.Tests -c Release --logger "console;verbosity=normal"
dotnet publish migration/GearWin.Migration.Cli -c Release -r "$rid" --self-contained true -o /tmp/gearwin-desktop/backend
cp linux/desktop/gearwin.py linux/desktop/gearwin-linux /tmp/gearwin-desktop/
chmod +x /tmp/gearwin-desktop/gearwin-linux
export DISPLAY=:97
Xvfb "$DISPLAY" -screen 0 1280x900x24 -nolisten tcp -ac >/tmp/xvfb.log 2>&1 &
xpid=$!
trap 'kill "$xpid" 2>/dev/null || true' EXIT
for n in 1 2 3 4 5; do
    if python3 -c 'import tkinter as t; r=t.Tk(); r.destroy()' 2>/dev/null; then break; fi
    sleep 1
done
python3 linux/desktop/smoke.py --backend /tmp/gearwin-desktop/backend/GearWin.Migration.Cli --output /out/screenshots --capture "$(command -v import)"
test "$(find /out/screenshots -name '*.png' | wc -l)" = 28
tar -C /tmp -czf "/out/gearwin-$rid.tar.gz" gearwin-desktop
echo "Native desktop userland smoke PASS: $PRETTY_NAME; shared runner kernel, not separate kernel certification."
