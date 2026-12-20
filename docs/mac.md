# Working on it from a Mac

Everything but playing the Windows build works on a Mac: the Unity editor, the server, and building and signing a release. It needs
macOS 14 or newer and about 25 GB free.

## Setting it up, once

1. On the PC, push everything. The Mac gets the project from GitHub.
2. On the PC, run `mac/pack.ps1`. It makes `wywo-mac.tgz` on the desktop, with what git leaves out: the sounds, the server's address, the
   sign-in secrets, the key that signs updates, and Claude's notes.
3. Carry that file to the Mac yourself, on a USB stick or your own network. **It holds secrets, so don't email it or put it in cloud storage.**
4. On the Mac, install [Homebrew](https://brew.sh), then double-click the file and run `bash setup.sh` in the folder that comes out of it.
   It asks you to sign in to GitHub, and to agree to Unity's terms.
5. Run `unity auth login`, so Unity finds your license. Then `unity open "$HOME/While You Were Out/Game"`.
6. Delete the folder and both copies of `wywo-mac.tgz`.

## Day to day

Pull before starting, and push when done, on whichever computer it is. Anything that isn't pushed isn't on the other one. When there
are new sounds, they have to be carried over too, because they can't go in a public repository.

With the server on the PC, the game in the Mac's editor plays on the live street, the same as anyone's. `mac/server.sh` runs a separate
server on the Mac, with an empty street, for trying changes. Put `http://localhost:5180` in the game as the server to use it.

Releases are made on the PC, since its server is what hands them out: pull there, then run `release.ps1`.

## Moving the live server to the Mac

Only if the PC is going away for good, or for a long while. There can only be one live server.

1. On the PC, stop the server and its `cloudflared`, and don't start them again. If that tunnel serves anything else, that stops as well.
2. Run `mac/pack.ps1 -WithServer`, and set the Mac up as above. If it's set up already, run `setup.sh` again. It leaves files that are
   already there alone, so if the Mac has a `Server/data` folder from trying things out, move that away first.
3. `mac/server.sh` starts the server and the tunnel, and keeps the Mac awake. `mac/release.sh` makes releases.

## What's different

- Saving a tape as a video uses a part of Windows, so that button doesn't work in the Mac's editor.
- The game doesn't update itself there.
- There's no Mac version for players. This is only for working on it.
