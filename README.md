# While You Were Out

An always-online, persistent-world game about home security and burglary, in 3D.

Build a house. Fill it with your stuff. Rig it with traps and security systems. Other players are
doing the same, and they want your stuff. When they break in, your security system catches the
whole thing for you to watch.

Heavily inspired by Jason Rohrer's [The Castle Doctrine](https://en.wikipedia.org/wiki/The_Castle_Doctrine) (2014).

**Version 0.7.14.2:** start by robbing somebody. Then you get a house of your own and some money to fix it up: wire its traps together, prove it can be beaten, then walk the neighborhood, past cops on patrol who'll bust you, or let the dog go, if they catch you at it, case the other houses, the grocery and the gas station with your camera or a drone, and rob them from your van before the police come. Sign in and your neighbors are real, and so is what they steal. A few of the burglars are ours, so there's a tape to come home to even when nobody else is on, and they live on the street, with your TV. Haul it to your storage unit, sell it over the phone, and pack tools for the next job. Go broke and there's always data entry. Walk around your own house, see who's casing it, shut the blinds, turn the sprinklers on them, or get a dog. Come home at the wrong moment and you'll walk in on a burglar: grab them before they shove you over and run, if you notice them at all. Don't trust the man from the gas company, unless you're the man from the gas company. Or stay in: hide your watch in the fridge, run the shower to cover your footsteps, and watch your own cameras on the TV. Pin whoever keeps robbing you to a cork board, keep their tapes on a shelf, save the best bits as videos, put up a burger place of your own and fill the back of it with traps, and go steal your own TV back: it glows. Or run a street of your own for your friends: one download, no accounts anywhere, and you see no more of them than they see of you. Play it on a keyboard or a controller, with any key wherever you like it, and pick what you wear, at home and on the job. There are mohawks. Open the project in Unity
and pick **While You Were Out > Play** from the menu.

## What's here

| Path | What it is |
| --- | --- |
| `Game/` | Unity project (6000.7.0f1, Universal Render Pipeline) |
| `Server/` | The server: accounts, houses and the street, and how to run it |
| `Rules/` | Builds the game's rules for the server, so both always agree |
| `test.ps1`, `Tests/` | Checks the rules, the houses, and players against a real server of its own, in about half a minute. Every release runs it first |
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
