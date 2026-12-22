# While You Were Out

An always-online, persistent-world game about home security and burglary, in 3D.

Build a house. Fill it with your stuff. Rig it with traps and security systems. Other players are
doing the same, and they want your stuff. When they break in, your security system catches the
whole thing for you to watch.

Heavily inspired by Jason Rohrer's [The Castle Doctrine](https://en.wikipedia.org/wiki/The_Castle_Doctrine) (2014).

**Version 0.8.9.** It's free, it's for Windows, and it isn't finished. It updates itself.

## The game

- **Build.** Up to five stories of walls, wiring, pits, pianos, gas, snares, and a dog. Paint it, paper it, and pick the floors. Then prove it can be
  beaten, by robbing it yourself.
- **Case.** Walk the neighborhood with a camera or a drone. Every window, lock, and alarm panel you photograph buys you more time before
  the police come.
- **Rob.** Park your van outside, walk up to a door, and open it. Everything's physical, so you carry the TV out yourself. If the alarm goes,
  officers get out of the car and come in after you.
- **Get away with it.** Haul it to your storage unit and sell it over the phone. If you go broke, there's always data entry.
- **Get robbed.** Come home to a tape of whoever did it. Pin them to a cork board, take back what glows, and rob them right back if they forgot
  their ski mask.
- **Leave your mark.** A can of spray paint does one piece, on almost any wall. It costs the owner every day until they scrub it off, and it makes
  the news. A patrol that sees you at it will chase you. *(Built, and out in the next version.)*
- **Bring friends.** Crews of up to four ride in one van, rob one house together, and split the money evenly. There's a wheel for talking, a map,
  and a compass.
- **Live there.** Real neighbors, shops you can walk into or own, weather, patrols, five radio stations, and lawns that sway. Rabbits, raccoons, and
  a dozen other animals live around the street. You can pet any dog that isn't a police dog. Watch where you step in the long grass.

It's one shared world. A house stays how the last burglar left it, and whoever's inside is really in there with you. A few of the burglars
are ours, so there's a tape to come home to even when nobody else is on. There are no guns, and nothing ever hurts an animal.

Don't trust the man from the gas company, unless you're the man from the gas company.

To play it from here, open the project in Unity and pick **While You Were Out > Play** from the menu.

## What's here

| Path | What it is |
| --- | --- |
| `Game/` | Unity project (6000.7.0f1, Universal Render Pipeline) |
| `Server/` | The server: accounts, houses and the street, and how to run it |
| `Rules/` | Builds the game's rules for the server, so both always agree |
| `test.ps1`, `Tests/` | Checks the rules, the houses, and players against a real server of its own, in about four minutes. Every release runs it first |
| `Bots/` | Test players that crew up, follow you, and rob houses with you |
| `release.ps1` | Builds the game and hands it to players as an update |
| `CHANGELOG.md` | What's new in each version |
| `docs/roadmap.md` | The plan from here to 1.0 |
| `docs/plan-crews.md` | How crews work, and every decision behind them |
| `docs/design.md` | The premise, and the design decisions still open |
| `docs/castle-doctrine-reference.md` | How the original works, from its public-domain source |
| `docs/modeling-spec.md` | Sizes and rules for 3D models |
| `docs/sound-credits.md` | Where each sound came from |
| `docs/next-for-art-and-sound.md` | What art and sound to make next |

Open `Game/` in Unity 6000.7.0f1. Install [Git LFS](https://git-lfs.com) before cloning, since the art is stored with it.

The recorded sounds aren't here: most are made from the [Sonniss GDC bundle](https://sonniss.com/gdc-bundle-license/),
whose license allows them in the game but not in a public repository. Without them the game plays simple stand-ins.
