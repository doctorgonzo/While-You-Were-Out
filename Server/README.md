# The server

Holds accounts, houses and the street they're on, and decides what happens in every break-in.

There are two ways to run it. Anybody can run the download, which needs no setup. Running it from this repository is for working on
it, and for a server with Discord and Google sign-in.

## The download

**While You Were Out → Pack the Server** in Unity packs the server into one zip in `Game/Builds`: the program with its .NET runtime
inside it, `settings.json`, `admin.cmd`, `README.txt`, and Cloudflare's tunnel program. Releasing the game doesn't do it, and nothing
hands it out yet. To, put it in `data/updates` as `server.zip`, beside a `server.json` of `{"version":"X"}`: the server then hands it
out at `/download/server`, and `/server` says which version that is.

Unzipped and run, it makes its own database in a `data` folder beside it, answers on port 5180 to this PC and the network it's on, and
asks Cloudflare for an address that works from anywhere. That address is a new one every time. Its `README.txt` says the rest, and is
made from [ServerReadme.txt](../Game/Assets/WhileYouWereOut/Editor/ServerReadme.txt).

The program knows it's the download because `settings.json` is beside it. It then reads that file, and nothing from your user folder.

## From this repository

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
3. `Server/run.ps1` starts it, and `-Stop`, `-Restart` and `-Restore` do what they say. Open <http://localhost:5180> to try signing in. Stopping, restarting and restoring warn players first, with a countdown in huge letters in the game. `-Delay 30` changes the wait once, `-Now` skips it, and `-Cancel` calls off a countdown that's running. To put a message across every player's screen in huge letters, type it into the server's window and press Enter (the window's title shows what you've typed), or run `run.ps1 -Say "..."` (`-For 30` keeps it up 30 seconds instead of 10, and `-Say ""` takes it down).

Run this way, the server only answers on this PC. To give it an address on the internet:

1. Point a Cloudflare tunnel's hostname at `http://localhost:5180`. `run.ps1` starts the tunnel if it isn't running.
2. Make `server.json` beside `signin.json`, holding `{ "address": "https://your.address" }`. The other settings go in the same file.
3. Allow `https://your.address/signin/discord` and `https://your.address/signin/google` in the developer pages too.
4. Put the address in `Game/Assets/StreamingAssets/server.txt` before making a build. Git ignores that file. If it ever changes, see below.

## Moving it

To another computer, at the same address: stop the server, take `data` and the secrets folder along, and point the tunnel at the new one. Nobody
has to do anything, and nobody notices. That's the move to make if there's a choice.

To another address:

1. Get the new address going at the same server, with the old one still working.
2. In the Discord and Google developer pages, and on itch.io, allow the return addresses at the new one **as well as** the old. Then put the new one in
   `server.json` and restart. Accounts from Discord and Google don't go by the address, so they're the same people.
3. In `Game/Assets/StreamingAssets/server.txt`, put the new address, a space, and what the server was called **first**, before any move:
   `https://new.address old.address`. A game's key goes by that name, so whoever signs in with one keeps their house. A release stops if it's missing.
4. Release a new version. Games ask the old address for it, so that has to keep working until everybody's opened the game once. People who run a server of
   their own have the old address in `updatesFrom`, and need telling.
5. Keep the old name forever, even once nobody uses it. Games that haven't been opened since would hand their sign-in to whoever gets it next.

Servers that players added themselves have "It has a new address" on the game's first screen, which does the same thing for that one.

## Settings

In `settings.json` for the download, or `server.json` in the secrets folder otherwise. All of them can also be given when starting
it, as `--name "Elm Street"`. The server reads them once, when it starts.

| Setting | What it does | If it's left out |
| --- | --- | --- |
| `name` | What the street is called on the game's first screen | No name, and the game shows the address |
| `rules` | `startingCash`, `paycheck`, `policePercent`: how long the police take, as a percentage of the usual, from 25 to 400. `burglarHours`: about how many hours there are between visits from our own burglars, for each house, and 0 for never | 5000, 150, 100 and 24 |
| `watch` | `true` lets operators fly through houses and see every camera. Players are told before they sign in | Off |
| `console` | `"full"` has the window show everything, with names. See [The window](#the-window) | Anonymous |
| `keys` | `true` or `false`: whether the game's own key is a way to sign in | On, unless Discord or Google is set up |
| `tunnel` | `"off"` stops the download from starting Cloudflare's tunnel | On, in the download only |
| `closeDelay` | Seconds of warning players get, as a countdown in the game, before `run.ps1` stops or restarts the server. 0 to 600 | 15 |
| `listen` | Where it answers | Port 5180: everywhere for the download, this PC only otherwise |
| `address` | The server's address on the internet, which Discord and Google send people back to | `http://localhost:5180` |
| `downloads` | Another address with every version's zip on it, like `https://files.example.com`, to send players there for the big files. If one isn't there, it comes from the server | They come from the server |
| `backupTo` | Another folder, for a second copy of every backup. See [Backups](#backups) | One copy, beside the database |
| `reports` | `false` stops the server from sending crash reports, or from taking them. See [Crash reports](#crash-reports) | On |
| `lockPremium` | `true` keeps skins, vans and mohawks for people with premium: bought, or given by an operator. The rest get the plain clothes | Off |
| `itch` | `clientId`: an OAuth app on itch.io, with `https://your.address/premium/itch` as its redirect URI. `game`: the number of the itch page that sells premium (ours is a separate $1.99 page, so the game itself stays free). `page`: that page, for people who haven't bought it. With these set, people who bought the game unlock premium from the outfit screen | Not set up |
| `updatesFrom` | Another server's address, to fetch signed versions of the game from | Fetches nothing. The download comes with ours filled in |

Every game is told the name, the rules and whether `watch` is on, at `/hello`, before anybody signs in.

## Signing in

- **Discord and Google**, when their secrets are in `signin.json`. The secrets can't ship with the download, so other people's servers
  don't have these.
- **The game's own key.** Each game makes one secret and keeps it in `key.txt`. It gives every server a different key, made from that
  secret and the server's address as it was first typed in. The server keeps only a fingerprint of the key. So no server ever holds
  anything that works on another one, and there's no password to steal. A new player sends a name with the key, and that's the account.
  At most 30 new accounts a minute.

## The window

By default the window is anonymous. Whoever runs a server is a player on it too, and the window tells them no more than a player gets to
know. It shows `SYS`, `WARN` and `ERROR` lines: that it's running, how many people are about, and anything that went wrong. It has no
names, no addresses, and nothing about who's doing what.

With `"console": "full"` it shows everything as it happens, in green on black, with the time to the millisecond. The time is this PC's
own, not UTC.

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

- The full window shows who is breaking in where. The game never tells a house's owner that, which is why it isn't the default.
- Anonymous is a default and not a lock. The database is a file on the same PC, and this code is public.
- It never shows sign-in tokens, keys, the secrets, or anything after the `?` in an address.
- Whatever a player sends is cleaned before it's shown, so a name or an address can't recolor the window.
- Nothing is written to disk. To keep a copy, send the output to a file: it's then plain text, unless
  `FORCE_COLOR=1` is set.
- `run.ps1 -Plain` starts it without the colors. Started any other way, the server also goes plain if
  `NO_COLOR` is set. `run.ps1` clears that, because programs that start it for you tend to set it. The
  window's first lines say which it is, and why.

## Who gets in

All of this is in [Doors.cs](Doors.cs).

- **Not too fast.** A game sends about 25 requests a second at most. Anything past 60 a second from one player, or 240 from one address, is
  refused with a 429. Signing in, downloading the game and the requests that read every house have tighter limits. The window says
  once a minute how many were turned away. This PC itself is only held to the limit for one player. Addresses are kept in memory and never
  written down.
- **Not too many.** `mostPlayers` in the settings is how many can be on at once: 100, unless it's set. Operators always fit. Somebody who
  goes quiet keeps their place for a minute.
- **Not if they're banned.** Operators do that from the list of players in the game's admin options.

How it held up on 2026-12-20, on a Ryzen 7 4800HS, with fake players who all moved at once and a fifth of them robbing houses. The fake
players ran on the same PC, and nothing went through the tunnel:

| Players | Cores | Sending | Typical answer | Slowest 1% |
| --- | --- | --- | --- | --- |
| 100 | 1.1 | 8 Mbit/s | 2 ms | 10 ms |
| 400 | 2.6 | 28 Mbit/s | 14 ms | 29 ms |
| 800 | 4.8 | 52 Mbit/s | 14 ms | 50 ms |
| 1,500 | 7.0 | 51 Mbit/s | 90 ms | 1.5 s |

Each game is only told about the 40 nearest people, and answers go out zipped.

Those numbers are from before 0.8.0, when every house became one shared place, so they need measuring again before a lot of people turn up.
How many houses there are doesn't matter much anymore: since 0.7.16, a game only builds the ones nearby.

## Updates

`release.ps1` at the top of the repository runs the tests, builds the game, signs it, puts it in `Server/data/updates`, and restarts the server. The server's
download is packed separately, with *While You Were Out > Pack the Server* in Unity. Every player's game asks `/update` when it starts, and fetches the new version if there is
one. `/update/` and a version number, for example `/update/0.6.4`, is the whole game as a zip, so that address is also a download link for
someone new.

Every version is signed: its number, its SHA-256 and its size, with a key that is only on the machine that makes releases. From 0.6.4
on, the game installs nothing without that signature, whichever server hands it over. The public half of the key is in
[Signed.cs](../Game/Assets/WhileYouWereOut/Rules/Signed.cs).

- The private half is `update-key.xml` in the secrets folder. A release won't start without it. Keep a copy somewhere safe: if it's
  lost, no game from 0.6.4 on can ever be updated again, and if it leaks, anybody can sign one.
- A server with `updatesFrom` set asks that address every half hour, and fetches a newer version only if its signature is right. That's
  how other people's servers keep their players up to date.
- The server doesn't replace itself. When there's a newer one, its window says so.

## The log

What the server says about itself is kept in `data/logs`, one file for each time it starts, for 30 days. It never says who anybody is. The last
line is "closed properly". If that's missing, something stopped it, and the next one says so when it starts, with about when.

## Backups

The server copies its whole database into `data/backups`:

- once a day, as `daily-` and the date. It keeps 14 of them, and the first of each month for a year.
- before a server that isn't the one from last time changes anything, as `before-update-` and the time. It keeps 10.

**Nothing's kept over a year,** since the privacy policy says so. Once an hour the server throws out any copy older than that, `replaced-`
ones and the ones in `backupTo` included. It does the same for copies you've made yourself, if they're beside the database or in `backups` and are
called something like `before-0.7.0.db`. To keep one longer, move it somewhere else. Nothing goes until there are seven newer daily ones, in
case the PC has the wrong date.

Each copy is read back before it counts: SQLite checks it, and every house in it is opened. If a copy fails, the window says so in red, and
it tries again in an hour. `backupTo` keeps a second copy somewhere else, which is the only thing that helps if the drive dies.

To put one back, `Server/run.ps1 -Restore newest` stops the server, does it, and starts it again. Any name from the folder works in place of
`newest`, and `list` only shows them. `newest` skips a damaged one. The download does the same with `--restore newest`, once it's closed. What
was there before is kept as `replaced-` and the time, and nothing is changed while a server is running. A running server holds `game.db.lock`,
beside the database, which is how that's known. It also keeps a second server from starting on the same database. It stays there afterwards,
and there's no need to delete it.

## Crash reports

A game that breaks tells the server in its own `server.txt`, at `/report`, wherever it was playing. A server with `updatesFrom` set sends its
own trouble to that address. Nobody has to be signed in, since it might be signing in that's broken.

The server the game comes from, which is the one with no `updatesFrom`, keeps them in `data/reports`. There's one file for each kind of
trouble, with how many times it's happened, in which versions, when it was last seen, where in the code, and the last few lines of the log.
The window says so when there's a new kind.

- A report never says who sent it. [Scrub.cs](../Game/Assets/WhileYouWereOut/Rules/Scrub.cs) takes out names, folders, addresses, keys and
  account numbers, once in the game and again here.
- The address it came from is only used to stop somebody sending hundreds. It's held in memory for an hour, and never written down.
- Anybody can send one, so what's in them is only ever text to read.

## Bug reports

"Report a bug", on the pause screen and the first screen, sends what somebody wrote with pictures and a short video to `/report/bug`, on the same
server crash reports go to. [BugReports.cs](BugReports.cs) makes each one into a single page and keeps it in `data/bugs`. `cloud.ps1 -Bugs`, or the
hourly `-Copy`, brings them to `While You Were Out bug reports` in your user folder, or wherever `"bugs"` in `cloud.json` says, and then
takes them off the machine.

The admin window's Bugs tab shows the ones still waiting there as they come in, together with the ones in that folder, which
[bugs-at-home.ps1](bugs-at-home.ps1) reads out to it while the window's open.

- The name on one is whoever the server says was signed in. Everything else is only the sender's word.
- The pages can't run or load anything, whatever somebody writes in one.
- Six an hour from one address, 60 an hour from everybody, and 1 GB waiting at most.
- They're thrown out after a year, since the privacy policy says so.

## Cloudflare's tunnel program

The download includes `cloudflared.exe`, so nobody has to go and find it. It isn't in this repository. Before a release, put these in
`Server/tools/cloudflared`, which git ignores:

- `cloudflared.exe`: `cloudflared-windows-amd64.exe` from <https://github.com/cloudflare/cloudflared/releases>, renamed. Check that
  Windows shows it as signed by Cloudflare, Inc.
- `cloudflared-LICENSE.txt`: the `LICENSE` file from the same repository. It's Apache 2.0, which lets it be passed on as long as the
  license goes with it.

The server starts it with empty settings of its own, so a tunnel that's already set up on the same PC doesn't get in the way. Windows
ends it when the server ends, however that happens.

## What it keeps

For each account: how they sign in, a display name, and when the account was made. That's an account number from Discord or Google, or a
fingerprint of the game's key. No email addresses or passwords. For each account, it also keeps its lot, the house as it is now, and the
last version that was proved, which is the one neighbors see. Each break-in is kept too: who did it, the complete recording, and the tapes
cut from it, which are all the owner gets to see. If they bought premium on itch.io, it keeps their itch account number, so one purchase unlocks one account. It keeps the outfits each player has picked, and what the burglar wore each time. Last, it keeps everyone's money, storage, tools and whether they own a drone, every piece of graffiti and who
sprayed it, and which things they've photographed at each house. The photos themselves stay on the player's own PC. For one hung in a frame, the server keeps what was in it, and every game draws it from that (`Shots.cs`). The database is `data/game.db`, which git
ignores.

## Who runs it

`data/operators.txt`, next to the database, says which accounts are operators. It's read when the server starts, and git ignores it. There's
one account on each line, by how they sign in, and a house number if they should always have the same one:

```
discord:their-discord-id 420
```

It goes by the id and not the name, since anybody can change their name.

On a server with no operators yet, the first person to sign in with the game's key from the server's own PC becomes one, and is written
to that file. Somebody coming in through a tunnel or from another PC never is.

Operators get the admin options on the game's pause screen: names over people's heads, whose house is whose, flying, and the list of players, where they can ban somebody or
give them premium for nothing. With `watch` on
they can also fly through walls, see every break-in as it happens, and open the wall of screens, which is every camera on the street.

## The admin window

`admin.cmd` opens a window with every account there's ever been: who's on now, how they sign in, when they joined, and whether
they have premium, a house or a ban. From there you can give or take back premium, kick somebody (they're signed out and taken off
the street, and can sign straight back in), ban or unban them, rename them, or take back an itch purchase after a refund. Kicking and
banning take a second click. Nobody can kick or ban an operator.

It's a page the server keeps at `/admin`, opened in a window of its own. It only answers the PC the server runs on: never anything
through the tunnel or from another machine. The page sends a header of its own with everything it does, which a website open in the
same browser can't add without asking first, so a website can't press the buttons for you either. The server has to be running.

Its **Log** tab is what the server's own window shows, rain and all, for when there's no window to look at. It has the last hour, and goes back as far when it's opened. Scroll up to
read, and it waits for you. The box along the bottom only shows lines with what you type. Those lines are kept in memory and never written down, because they have
people's internet addresses in them. `"console": "full"` decides how much it shows, the same as for the window.

## On a rented machine

The server can live on a rented Ubuntu machine, and be run from this PC. `cloud.ps1` is this PC's half, and the `cloud` folder is the machine's.

1. Write `cloud.json` in `WhileYouWereOut-secrets`: `"host"` (like `root@1.2.3.4`), `"key"` (the SSH key's file), `"address"` (what players use),
   `"copies"` (a folder here for copies of the houses), and `"live": false`.
2. `cloud.ps1 -Setup` sets the machine up. It's safe to run again, and it's how changes to the `cloud` folder get there.
3. Put `signin.json` and `server.json` in `/etc/wywo`, and the tunnel's `config.yml` and key in `/etc/cloudflared`.
4. `cloud.ps1 -Deploy 0.9.5` builds the server, sends it with that version of the game, warns players, and restarts. If the new one won't run, the machine puts
   the last one back, with the houses the way they were.

**Downloads.** With an `r2.json` beside `cloud.json`, each version's zip goes to Cloudflare R2 before the server offers it, and the server's `downloads` setting sends players
there. If it isn't there, or isn't all there, they get it from the server. `cloud.ps1 -Upload 0.9.5` sends one by itself.

Once `"live"` is `true`, the desktop buttons, `admin.cmd`, and `release.ps1` are all about that machine, and the server won't start on this PC.

**Copies.** The machine makes one every hour and keeps two days of them. `cloud.ps1 -Copy` brings one home, and the task scheduler runs that every hour. To put one back,
send it to the machine with `scp`, and run `wywo putback FILE` there. What it replaces is kept beside it.
