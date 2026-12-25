# Moving the server to the cloud

**The server moved on 2026-12-25 at 1:06 PM,** and every table matched. It used to run on a PC at home, so the game went down whenever that PC did. This is the plan that moved it to a
rented machine that's always on, and what's left of it.
Written on 2026-12-24, with the hosts compared again on 2026-12-25. The practice machine became the real one.

**In short:** rent one small Linux machine for about $8 a month. Keep the same address, so players only notice a few minutes of downtime. Do it before
strangers come in for the beta.

## Decided already

- Houses, money, and belongings all come along.
- The address stays the same. [Moving it](../Server/README.md#moving-it) covers a new address, and this plan doesn't need one.

## What it costs

Prices are from each host's own pages on 2026-12-25, before tax, for a machine in the US with no contract.

| Machine | Memory | Downloads included | A month | With daily copies of the machine |
| --- | --- | --- | --- | --- |
| Amazon Lightsail | 1 GB | 2,000 GB, then $0.09 a GB | $7 | $7, and $0.05 a month for each GB of copies |
| **DigitalOcean, small (my pick)** | 1 GB | 1,000 GB, then $0.01 a GB | $6 | **$7.80** |
| DigitalOcean, bigger | 2 GB | 2,000 GB | $12 | $15.60 |
| OVHcloud VPS-1, **sold out in the US** | 4 GB | Unlimited | $5.35 | $6.75 |

- **DigitalOcean** is simple to use and has good guides.
- **OVHcloud** would be the pick on price, but every Linux machine it has in the US was sold out on 2026-12-25. The cheapest one left there runs Windows, at $19.60, or
  $21.80 with daily copies. Its [stock check](https://api.us.ovhcloud.com/v1/vps/order/rule/datacenter?ovhSubsidiary=US&planCode=vps-2027-model1) says when Linux is back.
- **Not in the running:** Hetzner was €17.99 for 2 GB in the US on 2026-12-24. Akamai (Linode) was $5 for 1 GB that day, but wouldn't show its price again.
  Vultr won't show its prices to a program. Other sites say $5 for 1 GB.
- **The Cloudflare tunnel** stays, and costs nothing more.
- **Copies of the database** go to Cloudflare R2, which is free up to 10 GB. The database is 1.4 MB and two weeks of copies are 13 MB.

**Tried with twenty people on 2026-12-25:** all of them walking around kept the machine 44% busy and the server at 146 MB, with nothing going wrong. That's without the tunnel.
That was the one-core machine. The same day it went up to DigitalOcean's 4 GB, two-core one: $24 a month, or $31.20 with daily copies. The disk grew to 80 GB with it, so it can't
go back to a smaller one; that would take a new machine.

**Why a small one is enough:** the server was using 131 MB of memory on 2026-12-25, and hardly any processor: about five minutes of it in eight hours. Those were quiet hours,
so step 2 tests it with twenty people.

**What could raise the bill is downloads.** New players get the whole game, 216 MB, from itch.io. We only send updates: 15 MB from the version before, and about 176 MB from an
old one. So itch has to have a new version before the trailer's posted, or everybody who downloads it needs that 176 MB right away.

**The game's download should move to R2 before the trailer's posted, whichever host it is.** It goes out through Cloudflare's tunnel now, and
[Cloudflare's terms](https://www.cloudflare.com/service-specific-terms-application-services/) let them limit anybody who sends a lot of big files that way without one of their
paid services. R2 is one of those services, doesn't charge for downloads, and is free at our size: about 45 versions of the game fit in its 10 GB, less what the copies take.

## How it'll work

- **The machine** runs Ubuntu 24.04. The server is built on the PC at home with .NET inside it, so the machine needs nothing installed to run it.
- **It looks after itself.** Linux starts the server when the machine starts, and again if it crashes.
- **The program and the houses are kept apart.** Each version gets its own folder, and `data` sits outside all of them. Going back a version means pointing at the
  folder before it. If the new version changed the database, its `before-update` backup goes back too.
- **Nothing is open to the internet** except a way in for us, by key and never by password. The tunnel reaches out from the machine, so the game needs no open door.
- **The admin window works the way it does now.** It only answers the machine the server is on. A private connection (SSH) makes this PC count as that machine, so
  `admin.cmd` can open it without the server changing. Tried on 2026-12-25, and it works. Anything passed on by a tunnel or a proxy gets nothing.
- **The key that signs updates never leaves home.** If somebody broke into the machine, they still couldn't send players a fake update. The Discord, Google, and
  itch.io secrets do have to be there. If it's ever broken into, replace those.

## The steps

Each one can stop where it is. Nothing touches the live server until step 5.

### 1. Prove it runs on Linux

- [x] Have GitHub run the server's tests on Linux. That's free for a public repository, and nothing gets installed at home.
- [x] Leave out the tests that need Windows: the bots, and the script that swaps a game for its new version. Those still run at home.
- [x] Fix whatever breaks. The Windows-only parts of the server already step aside, but nobody has ever run it there.

**Done when:** the tests pass on Linux.

### 2. A practice machine

- [x] **Yours:** make the account with the host, and pay for it.
- [x] Set up the machine: the way in, its firewall, automatic security updates, and the server starting by itself.
- [x] Give it a tunnel and a test address of its own, and a copy of a backup. Never the live database.
- [x] Add the test address to the Discord and Google pages, so signing in can be tried.
- [x] **Set its clock to the same time zone as the PC.** Paychecks and clean days change at midnight by the machine's own clock. Rented machines usually start on UTC,
      which would move payday to the evening.
- [x] Try the admin window over the private connection, and run the load test with twenty people.
- [x] Restart the machine, and see the server come back by itself.

**Done when:** both of you have played on the practice address, and twenty pretend people don't slow it down.

### 3. Backups that survive the machine

- [ ] Send every daily backup to R2 as well, and bring a copy home.
- [x] Copy the database every hour, too, and bring it home. (This PC has to be on for that part, until R2.) Backups are once a day now, so losing the machine could lose a day of building.
- [ ] Have old copies thrown out everywhere on the same schedule. The [privacy policy](privacy.md) promises nothing's kept over a year, and has to say where copies are.
- [x] Put one back on an empty machine, for practice.
- [ ] Get a message when a backup fails, or when the server stops answering.

**Done when:** we've lost a practice machine on purpose, and got every house back.

### 4. Releases and buttons

- [ ] `release.ps1` tests, builds, and signs at home as it does now. Then it uploads the game and the server, warns players, restarts, and checks the new version is
      being offered from outside. (Written, and `cloud.ps1 -Deploy` works. The whole thing hasn't been run yet.)
- [x] Put the game's zips on R2, and have `/update/` send players there. Old versions of the game manage with that too: 0.8.27 and 0.9.3 both updated themselves that way, and came
      out the same as 0.9.4.
- [ ] Put the newest version on itch.io before the trailer, and after every big release.
- [x] The game goes up before `latest.json` does, so nobody's told about a version that isn't there yet.
- [x] If the new server doesn't start, the old one goes back by itself.
- [x] Uploads go over the private connection. Cloudflare stops anything over 100 MB sent up through its free plan, and the game is 214 MB.
- [x] The desktop buttons for start, stop, restart, and admin do the same jobs on the cloud machine. The machine starts the server again whenever it closes, so "stop" has to
  warn players first, and then tell the machine to leave it off. The cloud's admin window needs an address of its own (5181) for as long as this PC has a server on 5180.
- [x] The bots still run on this PC, and reach the server over the private connection.

**Done when:** a pretend release to the practice machine goes out from one button, and so does a broken one that puts itself right.

### 5. The move

Pick a quiet hour, and tell players the day before.

1. Make the game's address change over quickly, and rehearse the whole thing once with a backup.
2. Warn players, and stop the server at home. **It stays stopped.** Two servers running at once means two versions of everybody's house.
3. Take a last backup. Copy over the database, the photo frames, the reports, the operators list, and the newest game download.
4. Check that the accounts, houses, and money are the same on both sides.
5. Start it there, and point the game's address at the new tunnel. **Make a new tunnel for it,** so the one at home still works
   if this has to go back. Never run one tunnel in both places: Cloudflare would split the players between them.
6. From outside, sign in, walk into your own house, rob somebody, and watch the tape.

**How it went:** the server was down for about a minute. Then, for about two more, Cloudflare sent half of everybody to the old tunnel, where nothing was running. If it's ever
done again, have the old PC pass those along to the new machine before the address changes.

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
| Which host? (decided) | DigitalOcean, 4 GB and two cores: $24 a month, or $31.20 with daily copies |
| Where should it be? | Wherever in the US is closest to most players |
| When? (decided) | Moved on 2026-12-25 |
| Do the bots come along? (decided) | Yes, from this PC |

## Where the prices came from

[OVHcloud](https://us.ovhcloud.com/vps/), its [order catalog](https://api.us.ovhcloud.com/v1/order/catalog/public/vps?ovhSubsidiary=US) (for prices without a contract),
[Amazon Lightsail](https://aws.amazon.com/lightsail/pricing/), [DigitalOcean](https://www.digitalocean.com/pricing/droplets) and
[its backups](https://docs.digitalocean.com/products/backups/details/pricing/), [Akamai](https://www.akamai.com/cloud/pricing/cpu),
[Hetzner](https://www.hetzner.com/cloud/regular-performance/), [Cloudflare R2](https://developers.cloudflare.com/r2/pricing/), and
[Cloudflare's upload limit](https://developers.cloudflare.com/cache/concepts/default-cache-behavior/).
