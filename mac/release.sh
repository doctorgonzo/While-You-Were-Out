#!/bin/bash
# The Mac's release.ps1: builds the Windows game and the server's download, signs them, and puts them where the
# server hands them out. Only for a Mac that has the live server. Raise the version first.
set -euo pipefail
cd "$(dirname "$0")/../Game"
[ -f ../Server/data/game.db ] || { echo "The live server isn't on this Mac. Push, then release from the PC."; exit 1; }
[ -f Temp/UnityLockfile ] && pgrep -f 'Unity.app/Contents/MacOS/Unity' >/dev/null && { echo "Close the Unity editor first."; exit 1; }
export DOTNET_ROOT="$HOME/.dotnet" PATH="$HOME/.dotnet:$PATH"
version="$(sed -n 's/^m_EditorVersion: //p' ProjectSettings/ProjectVersion.txt | tr -d '\r')"
mkdir -p Logs; rm -f Logs/release.txt
"/Applications/Unity/Hub/Editor/$version/Unity.app/Contents/MacOS/Unity" -batchmode -quit -projectPath "$PWD" \
    -executeMethod WhileYouWereOut.Editor.Release.FromCommandLine -logFile Logs/release.log || true
cat Logs/release.txt 2>/dev/null || { echo "Unity didn't finish. Its log is Game/Logs/release.log"; exit 1; }
echo
grep -q '^ok ' Logs/release.txt || exit 1
echo "Now stop the server and start it again with mac/server.sh."
