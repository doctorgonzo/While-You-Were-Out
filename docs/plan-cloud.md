# Moving the server to the cloud

The server runs on a PC at home, so the game goes down whenever that PC does. This is the plan for moving it to a rented machine that's always on.
Written on 2026-12-24. Nothing here is built or tried yet.

**In short:** rent one small Linux machine for about $8 a month. Keep the same address, so players only notice a few minutes of downtime. Do it before
strangers come in for the beta.

## Decided already

- Houses, money, and belongings all come along.
- The address stays the same. [Moving it](../Server/README.md#moving-it) covers a new address, and this plan doesn't need one.

## What it costs

Prices are from each host's own page on 2026-12-24, before tax.

| Machine | Memory | Downloads included | A month | With daily copies of the machine |
| --- | --- | --- | --- | --- |
| **DigitalOcean, small (my pick)** | 1 GB | 1,000 GB | $6 | **$7.80** |
| DigitalOcean, bigger | 2 GB | 2,000 GB | $12 | $15.60 |
| Akamai (Linode), small | 1 GB | 1,000 GB | $5 | Costs extra, and their page doesn't say how much |
| Akamai (Linode), bigger | 2 GB | 2,000 GB | $12 | The same |
| Hetzner, in the US | 2 GB | 1,000 GB | €17.99 | Costs extra. It was also showing as unavailable |

- Akamai prices some places differently, so check the price for a US one before choosing it.
- Vultr wouldn't show its prices to a program, so it isn't compared.
- **The Cloudflare tunnel** stays, and costs nothing more.
- **Copies of the database** go to Cloudflare R2, which is free up to 10 GB. The database is 1.4 MB and two weeks of copies are 13 MB.

**Why the small one:** the server was using about 82 MB of memory when we looked, and hardly any processor. That was a quiet moment, so step 2 tests it with
twenty people. Going up a size later takes a few minutes of downtime.

**What could raise the bill is downloads.** The whole game is 214 MB, so 1,000 GB is roughly 5,000 new players a month. Updates only fetch the parts that changed.
If it ever gets close, the downloads can move to R2, which doesn't charge for them.

## How it'll work

- **The machine** runs Ubuntu 24.04. The server is built on the PC at home with .NET inside it, so the machine needs nothing installed to run it.
- **It looks after itself.** Linux starts the server when the machine starts, and again if it crashes.
- **The program and the houses are kept apart.** Each version gets its own folder, and `data` sits outside all of them. Going back a version means pointing at the
  folder before it. If the new version changed the database, its `before-update` backup goes back too.
- **Nothing is open to the internet** except a way in for us, by key and never by password. The tunnel reaches out from the machine, so the game needs no open door.
- **The admin window works the way it does now.** It only answers the machine the server is on. A private connection (SSH) makes this PC count as that machine, so
  `admin.cmd` can open it without the server changing. That comes from reading the code, so step 2 has to prove it.
- **The key that signs updates never leaves home.** If somebody broke into the machine, they still couldn't send players a fake update. The Discord, Google, and
  itch.io secrets do have to be there. If it's ever broken into, replace those.

## The steps

Each one can stop where it is. Nothing touches the live server until step 5.

### 1. Prove it runs on Linux

- [ ] Have GitHub run the server's tests on Linux. That's free for a public repository, and nothing gets installed at home.
- [ ] Leave out the tests that need Windows: the bots, and the script that swaps a game for its new version. Those still run at home.
- [ ] Fix whatever breaks. The Windows-only parts of the server already step aside, but nobody has ever run it there.

**Done when:** the tests pass on Linux.

### 2. A practice machine

- [ ] **Yours:** make the account with the host, and pay for it.
- [ ] Set up the machine: the way in, its firewall, automatic security updates, and the server starting by itself.
- [ ] Give it a tunnel and a test address of its own, and a copy of a backup. Never the live database.
- [ ] Add the test address to the Discord and Google pages, so signing in can be tried.
- [ ] **Set its clock to the same time zone as the PC.** Paychecks and clean days change at midnight by the machine's own clock. Rented machines usually start on UTC,
      which would move payday to the evening.
- [ ] Try the admin window over the private connection, and run the load test with twenty people.
- [ ] Restart the machine, and see the server come back by itself.

**Done when:** both of you have played on the practice address, and twenty pretend people don't slow it down.

### 3. Backups that survive the machine

- [ ] Send every daily backup to R2 as well, and bring a copy home.
- [ ] Copy the database every hour, too. Backups are once a day now, so losing the machine could lose a day of building.
- [ ] Have old copies thrown out everywhere on the same schedule. The [privacy policy](paperwork.md) promises nothing's kept over a year, and has to say where copies are.
- [ ] Put one back on an empty machine, for practice.
- [ ] Get a message when a backup fails, or when the server stops answering.

**Done when:** we've lost a practice machine on purpose, and got every house back.

### 4. Releases and buttons

- [ ] `release.ps1` tests, builds, and signs at home as it does now. Then it uploads the game and the server, warns players, restarts, and checks the new version is
      being offered from outside.
- [ ] The game goes up before `latest.json` does, so nobody's told about a version that isn't there yet.
- [ ] If the new server doesn't start, the old one goes back by itself.
- [ ] Uploads go over the private connection. Cloudflare stops anything over 100 MB sent up through its free plan, and the game is 214 MB.
- [ ] The desktop buttons for start, stop, restart, and admin do the same jobs on the cloud machine.
- [ ] Bring the bots along or leave them out. The program is Windows only, and expects the server to be on the same PC. It might work over the private connection.

**Done when:** a pretend release to the practice machine goes out from one button, and so does a broken one that puts itself right.

### 5. The move

Pick a quiet hour, and tell players the day before.

1. Make the game's address change over quickly, and rehearse the whole thing once with a backup.
2. Warn players, and stop the server at home. **It stays stopped.** Two servers running at once means two versions of everybody's house.
3. Take a last backup. Copy over the database, the photo frames, the reports, the operators list, and the newest game download.
4. Check that the accounts, houses, and money are the same on both sides.
5. Start it there, and point the game's address at the new tunnel. **Make a new tunnel for it.** The one at home also carries something that isn't the game, and that has
   to stay where it is.
6. From outside, sign in, walk into your own house, rob somebody, and watch the tape.

**Going back:** point the address at home again. If anybody has played on the new machine, bring its database home first, or they lose whatever they did.

**Done when:** it's run for two weeks without anybody at home touching it. Keep the server at home ready until then, but switched off.

### 6. Tidying up

- [ ] Change [the server's README](../Server/README.md), `design.md`, and the paperwork to say where the server is.
- [ ] Throw out the copies at home that aren't needed. Ask first.
- [ ] Say on the road to 1.0 that it's done.

## Watch out for

- **Accounts that use the game's own key.** The live server only takes those from the PC it runs on. After the move, they can only get in over the private connection.
- **One machine is still one machine.** If the host has a bad day, the game is down until it's back. That's fine for the beta. A second machine would cost twice as
  much and need the server rebuilt, because it keeps the street in memory.
- **Restarts still interrupt people.** Moving doesn't change that. Houses are safe, but a robbery in progress is lost.

## Needs a decision

| Question | Suggestion |
| --- | --- |
| Which host? | DigitalOcean, small, with daily copies: $7.80 a month |
| Where should it be? | Wherever in the US is closest to most players |
| When? | Steps 1 to 4 whenever there's room. Step 5 before strangers come in |
| Do the bots come along? | Leave them out of the move, and see if anybody misses them |

## Where the prices came from

[DigitalOcean](https://www.digitalocean.com/pricing/droplets), [Akamai](https://www.akamai.com/cloud/pricing/cpu),
[Hetzner](https://www.hetzner.com/cloud/regular-performance/), [Cloudflare R2](https://developers.cloudflare.com/r2/pricing/), and
[Cloudflare's upload limit](https://developers.cloudflare.com/cache/concepts/default-cache-behavior/).
