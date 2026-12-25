#!/bin/bash
# Sets up a rented Ubuntu machine to run the server, from nothing. Running it again changes nothing that's already right.
# It never touches the houses. What's secret goes in /etc/wywo and /etc/cloudflared by hand. See "On a rented machine" in README.md.
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)

# The only way in is SSH, with a key.
ufw allow OpenSSH >/dev/null; ufw default deny incoming >/dev/null; ufw --force enable >/dev/null
printf 'PermitRootLogin prohibit-password\nPasswordAuthentication no\nKbdInteractiveAuthentication no\nX11Forwarding no\n' > /etc/ssh/sshd_config.d/10-wywo.conf
sshd -t && systemctl reload ssh

# Paychecks change at midnight by this clock.
timedatectl set-timezone "${WYWO_ZONE:-America/Chicago}"
if [ ! -e /swapfile ]; then
    fallocate -l 1G /swapfile; chmod 600 /swapfile; mkswap /swapfile >/dev/null; swapon /swapfile
    echo '/swapfile none swap sw 0 0' >> /etc/fstab
    echo 'vm.swappiness=10' > /etc/sysctl.d/90-wywo.conf; sysctl -q -p /etc/sysctl.d/90-wywo.conf
fi
mkdir -p /etc/systemd/journald.conf.d
printf '[Journal]\nSystemMaxUse=300M\nMaxRetentionSec=1month\n' > /etc/systemd/journald.conf.d/wywo.conf
systemctl restart systemd-journald
# The server's own log, with players' internet addresses in it: only in memory, and gone in an hour or two. The privacy policy promises that.
printf '[Journal]\nStorage=volatile\nRuntimeMaxUse=64M\nMaxFileSec=15min\nMaxRetentionSec=1h\n' > /etc/systemd/journald@wywo.conf

if ! command -v cloudflared >/dev/null; then
    curl -fsSL https://pkg.cloudflare.com/cloudflare-main.gpg -o /usr/share/keyrings/cloudflare-main.gpg
    echo 'deb [signed-by=/usr/share/keyrings/cloudflare-main.gpg] https://pkg.cloudflare.com/cloudflared any main' > /etc/apt/sources.list.d/cloudflared.list
    apt-get update -qq; DEBIAN_FRONTEND=noninteractive apt-get install -y -qq cloudflared
fi

id wywo >/dev/null 2>&1 || useradd --system --home-dir /var/lib/wywo --shell /usr/sbin/nologin wywo
id cloudflared >/dev/null 2>&1 || useradd --system --home-dir /nonexistent --shell /usr/sbin/nologin cloudflared
install -d -m 755 /opt/wywo /opt/wywo/releases; install -d -m 700 /opt/wywo/incoming
install -d -o wywo -g wywo -m 750 /var/lib/wywo; install -d -o wywo -g wywo -m 700 /var/lib/wywo/data /var/lib/wywo/copies
install -d -o root -g wywo -m 750 /etc/wywo; install -d -o root -g cloudflared -m 750 /etc/cloudflared

install -m 755 "$here/wywo.sh" /usr/local/bin/wywo
install -m 644 "$here"/*.service "$here"/*.timer /etc/systemd/system/
systemctl daemon-reload
systemctl enable -q wywo.service wywo-tunnel.service
systemctl enable -q --now wywo-copy.timer
echo 'The machine is set up.'
