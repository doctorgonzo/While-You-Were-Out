#!/bin/bash
# The Mac's run.ps1. Starts the server, and its tunnel if it has an address on the internet.
# Ctrl+C stops both. NEVER RUN THIS WHILE THE PC'S SERVER IS RUNNING, if this Mac has the tunnel: players would be
# split between the two, and each would save its own version of the street.
set -euo pipefail
cd "$(dirname "$0")/.."
export DOTNET_ROOT="$HOME/.dotnet" PATH="$HOME/.dotnet:/opt/homebrew/bin:/usr/local/bin:$PATH"
unset NO_COLOR
if [ -f "$HOME/.cloudflared/config.yml" ] && [ -f Server/data/game.db ]; then
    cloudflared tunnel run >/dev/null 2>&1 &
    trap 'kill %1 2>/dev/null' EXIT
fi
# Asleep, it can't answer anybody.
caffeinate -is dotnet run --project Server -c Release
