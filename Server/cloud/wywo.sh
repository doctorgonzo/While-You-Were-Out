#!/bin/bash
# The server's controls, on a rented machine. setup.sh puts it at /usr/local/bin/wywo, and cloud.ps1 at home is what usually runs it.
set -euo pipefail
umask 077
home=/var/lib/wywo; data=$home/data; copies=$home/copies; kept=$home/before-update
releases=/opt/wywo/releases; current=/opt/wywo/current; incoming=/opt/wywo/incoming; at=http://localhost:5180
as() { (cd "$home" && runuser -u wywo -- "$@"); }
ask() { curl -sf -m 5 -X POST -H 'X-WYWO-Admin: 1' -H 'Content-Type: application/json' -d "$2" "$at/admin/$1"; }
pid() { systemctl show -p MainPID --value wywo; }
offered() { curl -sf -m 5 "$at/update" | grep -oP '"version":"\K[^"]+' || true; }

# It has to answer, and still be the same one answering a few seconds later.
healthy() {
    local n first
    for n in $(seq 40); do
        if curl -sf -m 3 "$at/hello" >/dev/null; then
            first=$(pid); sleep 6
            [ "$(pid)" = "$first" ] && curl -sf -m 3 "$at/hello" >/dev/null && return 0
            return 1
        fi
        [ "$(systemctl show -p NRestarts --value wywo)" -lt 2 ] || return 1 # it keeps falling over
        sleep 1
    done
    return 1
}

# Warns players, waits for the countdown, and makes sure it stays off: closing by itself, it'd be started again.
down() {
    systemctl is-active -q wywo || { systemctl stop wywo; return 0; }
    local was n; was=$(pid)
    if [ "$1" -gt 0 ] && ask close "{\"seconds\":$1,\"restart\":$2}" >/dev/null; then
        echo "Players are warned. It stops in $1 seconds."
        for n in $(seq $(( ($1 + 15) * 4 ))); do kill -0 "$was" 2>/dev/null || break; sleep 0.25; done
    fi
    systemctl stop wywo
}

up() {
    systemctl reset-failed wywo 2>/dev/null || true # or the last one's falls would count against this one
    systemctl start wywo
    healthy || { echo "IT DIDN'T START. The last it said:"; journalctl --namespace=wywo -u wywo -n 15 --no-pager -o cat; return 1; }
    echo 'The server is up.'
}

point() { ln -s "$1" "$current.new"; mv -T "$current.new" "$current"; }

copy() {
    # What a restore set aside. The privacy policy says copies don't stay forever.
    find "$home" -maxdepth 1 -type d -name 'data-before-*' -mtime +30 -exec rm -rf -- {} +
    as python3 - "$data" "$copies" <<'P'
import datetime, os, sqlite3, sys, tarfile
data, copies = sys.argv[1:]
name = os.path.join(copies, "houses-" + datetime.datetime.now().strftime("%Y-%m-%d-%H%M%S"))
if not os.path.exists(data + "/game.db"): sys.exit("There's no database to copy.")
here, there = sqlite3.connect("file:" + data + "/game.db?mode=ro", uri=True), sqlite3.connect(name + ".db")
here.backup(there); here.close()
if there.execute("PRAGMA integrity_check").fetchone()[0] != "ok": sys.exit("The copy is damaged.")
there.execute("PRAGMA journal_mode = DELETE"); there.close()
with tarfile.open(name + ".part", "w:gz") as pack:
    pack.add(name + ".db", "game.db")
    for more in ("frames", "reports", "operators.txt"):
        if os.path.exists(os.path.join(data, more)): pack.add(os.path.join(data, more), more)
os.remove(name + ".db"); os.rename(name + ".part", name + ".tar.gz")
for old in sorted(f for f in os.listdir(copies) if f.startswith("houses-") and f.endswith(".tar.gz"))[:-48]: os.remove(os.path.join(copies, old))
print(name + ".tar.gz")
P
}

# Puts one of those copies back, or one sent from home. What was there is kept beside it.
putback() {
    local pack=$1 stamp aside new; stamp=$(date +%Y-%m-%d-%H%M%S); aside=$home/data-before-$stamp; new=$home/data-new-$stamp
    [ -f "$pack" ] || { echo "There's no $pack"; return 1; }
    install -d -o wywo -g wywo -m 700 "$new"
    tar xzf "$pack" -C "$new" --no-same-owner; chown -R wywo:wywo "$new"
    [ "$(as python3 -c 'import sqlite3,sys; print(sqlite3.connect(sys.argv[1]).execute("PRAGMA integrity_check").fetchone()[0])' "$new/game.db")" = ok ] || { echo 'That copy is damaged. Nothing was changed.'; return 1; }
    down "${2:-15}" true
    if [ -d "$data/updates" ]; then mv "$data/updates" "$new/updates"; fi
    if [ -d "$data/backups" ]; then cp -a "$data/backups" "$new/backups"; fi
    mv "$data" "$aside"; mv "$new" "$data"
    echo "What was there is in $aside"
    up
}

# A new version, already sent to $incoming with its checksums. If it won't run, everything goes back the way it was.
deploy() {
    local v=$1 delay=${2:-15} was new f old game=
    [[ $v =~ ^[0-9]+\.[0-9]+\.[0-9]+[a-z0-9-]*$ ]] || { echo "That isn't a version."; return 1; }
    exec 9>/run/wywo-deploy.lock; flock -n 9 || { echo 'Another one is going out right now.'; return 1; }
    (cd "$incoming" && sha256sum --quiet -c "$v.sums") || { echo 'It arrived damaged. Nothing was changed.'; return 1; }
    new=$releases/$v-$(date +%Y%m%d%H%M%S); was=$(readlink -f "$current" || true)
    mkdir -m 755 "$new"; tar xzf "$incoming/$v.server.tar.gz" -C "$new" --no-same-owner
    chmod -R u=rwX,go=rX "$new"; chmod 755 "$new/WhileYouWereOut.Server"

    # The game goes first, and nobody's told about it until the server that goes with it is starting.
    if [ -f "$incoming/$v.latest.json" ]; then
        game=yes; install -d -o wywo -g wywo -m 700 "$data/updates"
        for f in zip files; do
            if [ -f "$incoming/$v.$f" ]; then chown wywo:wywo "$incoming/$v.$f"; mv "$incoming/$v.$f" "$data/updates/$v.$f"; fi
        done
        [ -f "$data/updates/$v.zip" ] && [ -f "$data/updates/$v.files" ] || { echo "The game's files aren't all here. Nothing was changed."; return 1; }
    fi

    down "$delay" true
    mkdir -p "$kept"; rm -f "${kept:?}"/game.db* "${kept:?}/latest.json"; cp -a "$data"/game.db* "$kept/"
    if [ -f "$data/updates/latest.json" ]; then cp -a "$data/updates/latest.json" "$kept/"; fi
    point "$new"
    if [ -n "$game" ]; then install -o wywo -g wywo -m 600 "$incoming/$v.latest.json" "$data/updates/latest.json.new"; mv "$data/updates/latest.json.new" "$data/updates/latest.json"; fi
    if up && { [ -z "$game" ] || [ "$(offered)" = "$v" ]; }; then
        for f in sums server.tar.gz latest.json; do rm -f "${incoming:?}/${v:?}.$f"; done
        ls -1dt "$releases"/*/ | tail -n +4 | while read -r old; do [ "$(readlink -f "$old")" = "$(readlink -f "$current")" ] || rm -rf "${releases:?}/$(basename "${old:?}")"; done
        ls -1 "$data/updates" 2>/dev/null | grep '\.zip$' | sort -V | head -n -3 | while read -r old; do rm -f "${data:?}/updates/${old:?}" "${data:?}/updates/${old%.zip}.files"; done
        echo "Version $v is running."
        return 0
    fi
    echo "Version $v DIDN'T WORK. Putting the last one back."
    systemctl stop wywo
    if [ -n "$was" ]; then point "$was"; fi
    rm -f "${data:?}"/game.db*; cp -a "$kept"/game.db* "$data/"
    if [ -f "$kept/latest.json" ]; then cp -a "$kept/latest.json" "$data/updates/latest.json"; elif [ -n "$game" ]; then rm -f "${data:?}/updates/latest.json"; fi
    if [ -n "$game" ] && [ "$(grep -oP '"version":"\K[^"]+' "$data/updates/latest.json" 2>/dev/null)" != "$v" ]; then rm -f "${data:?}/updates/${v:?}.zip" "${data:?}/updates/${v:?}.files"; fi
    if up; then echo 'The last version is running again, with everything as it was.'; fi
    return 1
}

case ${1:-} in
    start) if systemctl is-active -q wywo; then echo 'The server is already running.'; else up; fi;;
    stop) down "${2:-15}" false; echo "The server is stopped, and stays off until it's started or the machine is.";;
    restart) down "${2:-15}" true; up;;
    cancel) if ask close/cancel '{}'; then echo 'Called off. The server keeps running.'; else echo 'There was no countdown to call off.'; fi;;
    say) ask say "$(python3 -c 'import base64,json,sys; print(json.dumps({"text": base64.b64decode(sys.argv[1]).decode(), "seconds": int(sys.argv[2])}))' "${2:-}" "${3:-10}")"; echo 'Said.';;
    status) echo "server $(systemctl is-active wywo || true), tunnel $(systemctl is-active wywo-tunnel || true), game $(offered)"; echo "newest copy: $(ls -1 "$copies" | tail -1)"; uptime -p; free -h | sed -n 2p; df -h / | tail -1;;
    log) journalctl --namespace=wywo -u wywo -n "${2:-60}" --no-pager -o cat;;
    follow) journalctl --namespace=wywo -u wywo -n 40 -f -o cat;;
    copy) copy;;
    copies) ls -1 "$copies";;
    putback) putback "${2:?which copy}" "${3:-15}";;
    deploy) deploy "${2:?which version}" "${3:-15}";;
    *) echo 'wywo start, stop, restart, cancel, status, log, follow, copy, copies, putback FILE, deploy VERSION'; exit 1;;
esac
