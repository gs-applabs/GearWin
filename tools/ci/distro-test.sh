#!/bin/sh
# Runs INSIDE a disposable, privileged distro container on a free GitHub-hosted VM (see .github/workflows/linux-distros.yml).
# Installs the tools, runs the python recovery tests (unit + REAL loop devices + Partclone round trip) and the migration CLI
# against this distro's real package manager. Never touches real disks: loop devices are created here by losetup.
set -eu
cd /w
. /etc/os-release
echo "=== $PRETTY_NAME ($ID) kernel $(uname -r) ==="
case "$ID" in
  debian|ubuntu)  apt-get update -qq && DEBIAN_FRONTEND=noninteractive apt-get install -y -qq python3 util-linux fdisk lvm2 e2fsprogs partclone curl ca-certificates tar gzip procps ;;
  fedora)         dnf install -y -q python3 util-linux lvm2 e2fsprogs partclone curl ca-certificates tar gzip procps-ng ;;
  arch)           pacman -Sy --noconfirm --needed python util-linux lvm2 e2fsprogs partclone curl ca-certificates tar gzip procps-ng ;;
  opensuse*)      zypper --non-interactive --gpg-auto-import-keys refresh && zypper --non-interactive install -y python3 util-linux lvm2 e2fsprogs partclone curl ca-certificates tar gzip procps ;;
  alpine)         apk add --no-cache python3 util-linux sfdisk blkid lvm2 e2fsprogs partclone curl ca-certificates tar gzip bash procps icu-libs libstdc++ libgcc krb5-libs ;;
  *) echo "unsupported distro $ID"; exit 2 ;;
esac
command -v lsblk >/dev/null || { [ "$ID" != "opensuse-tumbleweed" ] || zypper --non-interactive install -y util-linux-systemd; }
command -v lsblk >/dev/null || { echo "lsblk missing on $ID"; exit 3; }
[ "${GITHUB_ACTIONS:-}" = "true" ] || { echo "Disposable GitHub runner required"; exit 4; }
python3 --version; lsblk --version | head -1; command -v partclone.ext4 || { echo "partclone.ext4 missing"; exit 5; }

echo "=== python unit tests (no devices) ==="
python3 -m unittest discover -s tools/recovery/tests -v

echo "=== real loop-device tests + Partclone round trip ==="
python3 tools/recovery/ci_loop_device_test.py

echo "=== migration CLI on this distro's real package manager (.NET 11) ==="
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 HOME=/tmp/home
mkdir -p "$HOME"
curl -fsSL https://dot.net/v1/dotnet-install.sh -o /tmp/dotnet-install.sh
bash /tmp/dotnet-install.sh --channel 11.0 --install-dir /opt/dotnet >/dev/null
export PATH="/opt/dotnet:$PATH"
dotnet --version
dotnet run --project migration/GearWin.Migration.Cli -c Release -- inspect | tee /tmp/inspect.json
dotnet run --project migration/GearWin.Migration.Cli -c Release -- health > /tmp/health.json
python3 -c 'import json; d=json.load(open("/tmp/health.json")); assert d["schemaVersion"] == 1 and d["memory"]["totalBytes"] > 0 and d["uptimeSeconds"] >= 0 and d["loadAverage"] is not None'
dotnet run --project migration/GearWin.Migration.Cli -c Release -- health --html > /tmp/health.html
python3 -c 's=open("/tmp/health.html").read(); assert "<!doctype html>" in s and "Thermal zones" in s and "<script" not in s'
printf '%s\n' '{"json_format_version":[1,0],"smartctl":{"exit_status":2},"device":{"protocol":"NVMe","name":"/dev/ci-fixture"},"serial_number":"CI_PRIVATE_SERIAL","smart_status":{"passed":true},"nvme_smart_health_information_log":{"percentage_used":121,"media_errors":0}}' | dotnet run --project migration/GearWin.Migration.Cli -c Release -- health --smart-stdin --html > /tmp/health-smart-fixture.html
python3 -c 's=open("/tmp/health-smart-fixture.html").read(); assert "Acquisition incomplete" in s and "121%" in s and "Not a live device observation" in s and "CI_PRIVATE_SERIAL" not in s'
# Headless containers have no desktop apps: add one known .desktop entry and require the inventory to find exactly it.
mkdir -p /usr/share/applications
printf '%s
' '[Desktop Entry]' 'Type=Application' 'Name=GearWin CI Probe' 'X-AppVersion=1.2.3' > /usr/share/applications/gearwin-ci-probe.desktop
dotnet run --project migration/GearWin.Migration.Cli -c Release -- inventory > /tmp/inventory.json
python3 - <<'PY'
import json
d = json.load(open('/tmp/inventory.json'))
apps = d.get('applications') or d.get('Applications') or []
names = [a.get('name') or a.get('Name') for a in apps]
print('inventory applications:', names)
assert 'GearWin CI Probe' in names, 'inventory did not find the probe .desktop entry'
PY
echo "=== OK: $PRETTY_NAME ==="
