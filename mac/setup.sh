#!/bin/bash
# Sets a Mac up to work on the game. It comes inside the file mac/pack.ps1 makes, and docs/mac.md has the steps.
# Running it again is fine: it skips what's done, and never writes over anything.
set -euo pipefail
from="$(cd "$(dirname "$0")" && pwd)"
repo="${1:-$HOME/While You Were Out}"
say() { printf '\n\033[1m%s\033[0m\n' "$*"; }
stop() { printf '\n\033[31m%s\033[0m\n' "$*"; exit 1; }
# Puts a file or a folder somewhere, unless there's one there already.
place() { [ -e "$from/$1" ] || return 0; [ -e "$2" ] && { echo "  already there: $2"; return 0; }; mkdir -p "$(dirname "$2")"; cp -R "$from/$1" "$2"; echo "  $2"; }

[ "$(uname)" = Darwin ] || stop "This is for a Mac."
[ "$(sw_vers -productVersion | cut -d. -f1)" -ge 14 ] || stop "Unity's command line tool needs macOS 14 or newer."
command -v brew >/dev/null || { [ -x /opt/homebrew/bin/brew ] && eval "$(/opt/homebrew/bin/brew shellenv)"; } || stop "Install Homebrew first, from https://brew.sh, then run this again."

say "Tools"
for tool in git git-lfs gh; do brew list "$tool" >/dev/null 2>&1 || brew install "$tool"; done
git lfs install >/dev/null
# .NET 10 exactly, which is what the server's made for.
if ! "$HOME/.dotnet/dotnet" --list-sdks 2>/dev/null | grep -q '^10\.'; then
    curl -fsSL https://dot.net/v1/dotnet-install.sh | bash -s -- --channel 10.0
fi
grep -qs 'HOME/.dotnet' "$HOME/.zprofile" || echo 'export DOTNET_ROOT="$HOME/.dotnet" PATH="$HOME/.dotnet:$PATH"' >> "$HOME/.zprofile"
export DOTNET_ROOT="$HOME/.dotnet" PATH="$HOME/.dotnet:$PATH"
command -v unity >/dev/null || brew install --cask unity-cli

say "The project"
gh auth status >/dev/null 2>&1 || gh auth login
gh auth setup-git
[ -d "$repo/.git" ] || git clone https://github.com/doctorgonzo/While-You-Were-Out.git "$repo"
git -C "$repo" lfs pull

say "What git leaves out"
(cd "$from/repo" && find . -type f ! -name .DS_Store) | while read -r file; do place "repo/$file" "$repo/$file"; done | tail -3
place secrets "$HOME/WhileYouWereOut-secrets"
chmod -R go-rwx "$HOME/WhileYouWereOut-secrets"
if [ -d "$from/cloudflared" ]; then
    command -v cloudflared >/dev/null || brew install cloudflared
    place cloudflared "$HOME/.cloudflared"
    chmod -R go-rwx "$HOME/.cloudflared"
    # The tunnel's settings say where its key is, and that's a Windows path.
    for settings in "$HOME/.cloudflared/config.yml" "$HOME/.cloudflared/config.yaml"; do
        [ -f "$settings" ] && sed -i '' -E "s#^(credentials-file:[[:space:]]*).*[\\\\/]([^\\\\/\"']+)[\"']?[[:space:]]*\$#\\1$HOME/.cloudflared/\\2#" "$settings"
    done
fi

say "Claude"
place claude/CLAUDE.md "$HOME/.claude/CLAUDE.md"
# It keeps what it remembers under the folder it's started in, spelled with dashes.
place claude/memory "$HOME/.claude/projects/$(printf %s "$repo" | sed 's/[^A-Za-z0-9]/-/g')/memory"

say "Unity (about 5 GB, if it isn't here yet)"
version="$(sed -n 's/^m_EditorVersion: //p' "$repo/Game/ProjectSettings/ProjectVersion.txt" | tr -d '\r')"
if [ -d "/Applications/Unity/Hub/Editor/$version" ]; then unity install-modules --editor-version "$version" -m windows-mono || true
else unity install "$version" -m windows-mono; fi

say "Checking that the server builds"
dotnet build "$repo/Server" -c Release -v q

say "Done."
echo "Sign in to Unity with:  unity auth login"
echo "Open the game with:     unity open \"$repo/Game\""
echo "Delete $from and the file it came from. They hold secrets."
