# While You Were Out

An always-online, persistent-world game about home security and burglary, in 3D.

Build a house. Fill it with your stuff. Rig it with traps and security systems. Other players are
doing the same, and they want your stuff. When they break in, your security system catches the
whole thing for you to watch.

Heavily inspired by Jason Rohrer's [The Castle Doctrine](https://en.wikipedia.org/wiki/The_Castle_Doctrine) (2014).

**Version 0.5.1:** start with an empty lot and $5,000. Build a house, wire its traps together, prove it can be beaten, then walk the neighborhood and rob the others from your van. Sign in and your neighbors are real, and so is what they steal. Haul it to your storage unit, sell it over the phone, and pack tools for the next job. Go broke and there's always data entry.

**Coming in 0.6, and already in this code:** case a house with your camera or a drone before you rob it, and get out before the police come. If you're home, you can see who's casing yours, shut the blinds, or turn the sprinklers on them. Open the project in Unity
and pick **While You Were Out > Play** from the menu.

## What's here

| Path | What it is |
| --- | --- |
| `Game/` | Unity project (6000.7.0f1, Universal Render Pipeline) |
| `Server/` | The server: accounts, houses and the street, and how to run it |
| `Rules/` | Builds the game's rules for the server, so both always agree |
| `release.ps1` | Builds the game and hands it to players as an update |
| `CHANGELOG.md` | What's new in each version |
| `docs/roadmap.md` | The plan from here to 1.0 |
| `docs/design.md` | The premise, and the design decisions still open |
| `docs/castle-doctrine-reference.md` | How the original works, from its public-domain source |
| `docs/modeling-spec.md` | Sizes and rules for 3D models |
| `docs/sound-credits.md` | Where each sound came from |
| `docs/next-for-art-and-sound.md` | What art and sound to make next |

Open `Game/` in Unity 6000.7.0f1. Install [Git LFS](https://git-lfs.com) before cloning, since the art is stored with it.

The recorded sounds aren't here: they're made from the [Sonniss GDC bundle](https://sonniss.com/gdc-bundle-license/),
whose license allows them in the game but not in a public repository. Without them the game plays simple stand-ins.
