# The server

Holds accounts, houses and the street they're on, and decides what happens in every break-in.

## Running it

1. Make a file called `signin.json` in a folder called `WhileYouWereOut-secrets` in your user folder:

   ```json
   {
     "discord": { "clientId": "", "clientSecret": "" },
     "google": { "clientId": "", "clientSecret": "" }
   }
   ```

   It stays out of this repository because anyone holding those secrets can pretend to be the game.
2. In the Discord and Google developer pages, allow these return addresses:
   `http://localhost:5180/signin/discord` and `http://localhost:5180/signin/google`.
3. `Server/run.ps1` starts it, and `-Stop` and `-Restart` do what they say. Open <http://localhost:5180> to try signing in.

## Letting other people in

The server only answers on this PC. To give it an address on the internet:

1. Point a Cloudflare tunnel's hostname at `http://localhost:5180`. `run.ps1` starts the tunnel if it isn't running.
2. Make `server.json` beside `signin.json`, holding `{ "address": "https://your.address" }`.
3. Allow `https://your.address/signin/discord` and `https://your.address/signin/google` in the developer pages too.
4. Put the address in `Game/Assets/StreamingAssets/server.txt` before making a build. Git ignores that file.

Anyone who has the address and a Discord or Google account can join.

## The window

The server's window shows everything as it happens, in green on black, with the time to the millisecond. The
time is this PC's own, not UTC.

| Label | What it's about |
| --- | --- |
| `SYS` | Starting, stopping, and a line once a minute to show it's alive |
| `NET` | Every request: what was asked, the answer, how long it took, who asked and from where |
| `AUTH` | Sign-ins |
| `WALK` | People on the street, on foot or in their vans. A line each every five seconds |
| `HOUSE` | Moving in, saving a house, coming home and going out, blinds and sprinklers |
| `HEIST` | Break-ins: every report from the burglar's game, and what came of it |
| `TAPE` | Tapes made and watched |
| `PATCH` | A game fetching a newer version |
| `WARN`, `ERROR` | Trouble |

Dim lines are the ones that never stop. Bright ones are worth a look, amber ones were turned down, and red
ones are the server's own trouble.

- It shows who is breaking in where. The game never tells a house's owner that, so if you play on your own
  server, the window knows more than you're meant to.
- It never shows sign-in tokens, the secrets, or anything after the `?` in an address.
- Whatever a player sends is cleaned before it's shown, so a name or an address can't recolor the window.
- Nothing is written to disk. To keep a copy, send the output to a file: it's then plain text, unless
  `FORCE_COLOR=1` is set.
- `run.ps1 -Plain` starts it without the colors. Started any other way, the server also goes plain if
  `NO_COLOR` is set. `run.ps1` clears that, because programs that start it for you tend to set it. The
  window's first lines say which it is, and why.

## Updates

`release.ps1` at the top of the repository builds the game, puts it in `Server/data/updates`, and restarts the
server. Every player's game asks `/update` when it starts, and fetches the new version if there is one.
`/update/` and a version number, for example `/update/0.2.6`, is the whole game as a zip, so that address is
also a download link for someone new.

A game takes whatever its server hands it, checked only against the size and SHA-256 that the same server
gives. That's fine while the only server is ours and it's reached over HTTPS. Before other people run servers,
updates have to be signed, so a server can't hand players a different program.

## What it keeps

An account number from Discord or Google, a display name, and when the account was made. No email
addresses or passwords. For each account, it also keeps its lot, the house as it is now, and the last
version that was proved, which is the one neighbors see. Each break-in is kept too: who did it, the complete
recording, and the tapes cut from it, which are all the owner gets to see. Last, it keeps everyone's money, storage, tools and whether they own a drone, and which
things they've photographed at each house. The photos themselves stay on the player's own PC. The database is `Server/data/game.db`, which git ignores.

## Who runs it

`data/operators.txt`, next to the database, says which accounts are operators. It's read when the server starts, and git ignores it. There's one
account on each line, by how they sign in, and a house number if they should always have the same one:

```
discord:their-discord-id 420
```

It goes by the id and not the name, since anybody can change their name. Operators can't do anything extra yet.
