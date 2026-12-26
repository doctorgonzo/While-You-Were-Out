# The road to 1.0

Where the game is now: **0.10.2**, which is [the polish](plan-0.9.md). Everything in 0.2 to 0.7 is out, apart from the store page and its trailer, and so are three things that
weren't planned for 1.0: one shared world with no private copies of anything, crews of up to four, and shops you can own.

What's left of 0.8 is the part that isn't code: getting 20 to 50 people in, and two weeks without a lost house. [The four-player checklist](crews-checklist.md) for
crews is started and still has to be finished. Smaller things waiting their turn are [phone calls between houses](plan-phones.md) and better pictures for
[the store page](store-page.md).

**1.0 means:** strangers can buy it, build a house, get robbed while they're out, watch it happen, and
want revenge. It stays up, and nobody loses a house to a bug.

## How we work

- Every version is something you can play, and each one adds a thing the game can't live without.
- A version is done when we've played it and it does what its "done when" line says. Polish waits.
- If a version drags, cut from it. The "can wait" lines say what goes first.
- Speed over safety until real players have houses to lose. That changes at 0.8.

## The versions

### 0.2: Build a house

The other half of the game, offline first.

- A build mode: place and remove floors, walls, doors, windows, stairs, furniture, traps, cameras, loot.
- Several stories, up to five, on a 16 x 16 lot.
- Wiring: choose which plates set off which traps.
- Save and load. Everything in the prototype house becomes something you could have built.
- "Prove it": you get to your valuables and back out alive, or the house can't go live.

**Done when:** you build a house, your partner robs it on the same computer, and you watch the tape.
**From your partner:** the trap pieces. Done. What comes next is in [the newest briefs](next-for-art-and-sound.md).
**Can wait:** undo, copy and paste, blueprints.

### 0.3: Online

The riskiest part, so it comes early.

- A server that holds every house and account. You sign in with Discord or Google, and the game loads
  your house from it. No passwords for us to keep.
- The neighborhood: one street with everyone's house on it, a yard around each, and a shared clock with
  day and night. Walk around to look; drive up in your van to rob. The owner gets the tapes.
- Houses of ours on the lots nobody has taken, so there's always someone to rob.
- The people out walking can see each other.
- The server checks everything a burglar does, keeps the complete recording, and sends each player only
  what they're allowed to know.
- Robbed only while you're out, including the idle timeout.

**Done when:** the two of you rob each other from different homes, while the other isn't playing.
**Can wait:** watching live, anything that looks nice.

### 0.4: Money and stakes

What makes it hurt.

- Cash, a shop, prices, and selling what you steal.
- Dying costs you your tools, your loot and your van: a flat impound fee to get it back, and a hospital fee of
  10% of your cash. If you can't pay the impound fee, you owe it with interest. Quitting a job counts as dying. Bounties, and the lockout after you die in someone's house.
- Nice things at home raise your paycheck, and the longest streak without a robbery earns the Yard of the Month sign.
- A storage lot on the street, with a unit of your own. You bring stolen goods there in your van, walk around in it, and
  sell to a fence over the phone.
- A toolbelt, for switching between what you've brought. The headlamp isn't on it.
- Tools as things you buy and lose: crowbar, saw, brick, and whatever else 0.5 needs. They're kept at your storage unit,
  where you pick what to bring on each job. What you leave there is safe.
- A way back for someone who is broke, that a second account can't farm.
- Insurance against one bad night: how much a single burglar can take before the house gets a break.

**Done when:** a week of playing with friends has someone rich, someone broke, and everyone still playing.

### 0.5: Enough traps to be clever

- About a dozen traps and defenses, and a tool that answers each one, at a price.
- Switches, timers and simple logic, so traps can be combined. This is where the great houses come from.
- Power: wires can be cut, and cameras and traps can depend on them.
- Cameras settled: what they can see, and the ways around them.

**Done when:** two people build houses that work in completely different ways, and neither is the best.
**From your partner:** models and sounds for every trap and tool on the final list.

### 0.6: Casing the neighborhood

What the first game never had.

- Case a house from outside, with the owner home or not: windows, photos, the drone. **Built.**
- The owner sees who is out there, and can close the blinds or turn on the sprinklers. **Built.**
- Police response time: each street, or part of one, has an average. Casing a house first gets you more time. If you're
  still around when it runs out, you're busted. **Built.**
- Be in your own house, walk in on a burglar, and grab them. **Built.**
- Fences, gates and hedges. **Built.**
- Reasons to stay at home: appliances that work, hiding places, TV channels. **Built.**
- Hold a grudge against whoever robbed you. **Built.**
- Run your own server for your friends: one download, with sign-in that works without any setup. **Built.**
- Signed updates, so a server somebody else runs can't hand players a different program. **Built.**

**Done when:** someone spends ten minutes casing a house and enjoys it.
**From your partner:** yard, street, van, drone, curtains.
**More than one street:** built in 0.7.16. When every lot in the neighborhood is taken, the road carries on to another square just like it.

### 0.7: Looks and sounds like a game

- Real menus, settings, key rebinding, controller support, and a first ten minutes that teaches you.
- The animated burglar and hands in, real sounds in, music if we want it.
- The tape room made special, since it's the moment people will show their friends. Export a tape as a
  video.
- Runs well on an ordinary laptop. Big towers included.
- **Built, all but the store page:** menus, keys, controllers, the first night, music, and tapes saved as videos.
- The store page goes up, with a trailer made from real tapes. The earlier it's up, the more people
  are waiting at launch.

**Done when:** someone who has never heard of it plays for an hour without us explaining anything.

### 0.8: Friends and their friends

The first 20 to 50 players. From here, people have houses to lose, so we slow down:

- Automated tests run before each release again, and every change to saved houses gets a rehearsal. Built: `test.ps1`, and every release runs the same thing.
- Backups, taken daily and actually restored once to prove it. Built for 0.7.9.
- Reports of crashes and errors reach us without anyone having to write in. Built for 0.7.9.
- Tuning from what players really do: which traps kill, what nobody buys, where people quit.

**Done when:** two weeks pass with no lost houses, and most people who start are still playing.

### 0.9: Open beta

Nothing new goes in. Everything gets fixed. The polish is out in 0.9.0, with reporting, deleting an account, and a load test. Strangers come in after that,
once 0.8 is done and the paperwork is.

- Open sign-up, and a deliberate load test first.
- The server moves off the PC at home first. [The plan](plan-cloud.md) is written, and nothing in it is started.
- Cheating, second accounts, rude names and rude houses: reporting, banning, and tools to look into it.
- The paperwork: privacy policy, terms, deleting an account, an age rating.
- Everything players have in the beta carries on into 1.0: houses, money, and belongings (decided 2026-12-24). Say so early, and don't clear the database to fix the economy.

**Done when:** a month of strangers hasn't found a way to break the economy.

### 1.0: Release

- Out on the store, with enough server room for launch day and a plan for when it isn't enough.
- A quick way to fix things live, and someone watching for the first week.

## What the server should be

**My pick: a small C# server with a database, and no Unity on it.** The break-in rules were written
without Unity on purpose, so the same code runs in the game and on the server. Houses are made of
grid pieces, so the server can check for itself whether a burglar walked through a wall.

| | Plain C# server | Unity running on the server |
| --- | --- | --- |
| Cost | Many break-ins on one cheap machine | Far more memory for each break-in |
| Movement | We write a simple wall check | Comes free, exactly as in the game |
| Risk | Our check and the game could disagree at the edges | Hosting cost, and slower to update |

## What you need to decide, and when

My pick comes first. None of these is settled until you say so.

**Settled:** people sign in with Discord or Google (0.3). Dying isn't permanent, but it costs you (0.4). A new player starts with an empty lot and cash, and the way back from broke is a daily paycheck and boring day jobs (0.4). Everyone on a server lives in a neighborhood
you can walk around, with no list of houses (0.3). People can run their own server for friends (later).
There are no guns. A house can be robbed while its owner's home, and nobody tells them (0.8.0). You can call 911, but only from your own home, and it costs you if there's no robbery (next version). Guard dogs are in (0.7.7). The traps and tools are in
[the list](traps-draft.md) (0.5). The police clock starts when the alarm trips, and cutting the power in time stops it. Getting busted
costs your belt, your loot and a fine. Photos taken from outside buy more time. Drones are a luxury: they cost a lot, and not everyone has one (0.6).

| Before | Question | Options |
| --- | --- | --- |
| 0.8 (decided) | How do we stop people farming their own second accounts? | New money is worth nothing to a burglar for an account's first three days. Built for 0.7.10. Linking accounts, or a daily limit for each victim, if it turns out that isn't enough |
| 0.6 (decided: the first) | How do you hold a grudge against somebody the tapes don't name? | **A card for each burglar, which you name yourself**, or tapes that show who it was after a few robberies, or nothing |
| 0.6 | How does sign-in work on other people's servers? | **A small sign-in service of ours that vouches for players**, or each host sets up their own Discord and Google apps |
| 0.7 (decided) | Is there an official server too, or only ones people run? | Both. Whoever downloads the game starts out on ours |
| 0.7 (decided) | What it costs. It's on itch.io, most likely | Free, or $1.99. Free is the whole game. Paying gets every skin there is for people and vans, and mohawks |
| 1.0 | What's on lots nobody has taken? Until then, houses of ours that can be robbed | Undecided: probably empty lots with For Sale signs |
| 0.8 | Go on sale early? | **No: beta free, sell at 1.0**, or Early Access from 0.8 |

The price doesn't stop second accounts, since anybody can play for free.

## What could sink it

- **Nobody to rob.** An online game with twelve players feels dead. Houses stay robbable when their
  owners are away, which helps a lot. A few houses of our own can fill the gaps early on.
- **One unbeatable house.** The original was full of clever ones, and that's good until everyone copies
  the same one. Tools with a price, and changing those prices, are how we answer it.
- **Losing everything, then quitting.** The original was cruel on purpose and lost people for it. 0.4
  exists to find out how much it should hurt.
- **Cheaters.** One person seeing through walls ruins it for everybody, so the server never sends what
  a player shouldn't know. That has to be right in 0.3, because it can't be added later.
- **Running costs.** Our server has to stay up as long as people have houses on it. People running their
  own takes some of that off us.
- **Other people's servers.** Whoever runs one can see every house and change anything on it. That's fine
  among friends, but nothing earned there can count anywhere else. Our Discord and Google secrets can't
  ship with the server either, which is why sign-in there needs its own answer.
- **A whole street at once.** Dozens of five-story houses in view is far more to draw than one.

## Not in 1.0

Bigger lots, shared houses, voice chat, seasons, consoles, phones, player-made traps. All good
ideas, and all wait.

## Version numbers

- The number is in Unity's Player Settings, and the pause screen shows it.
- Finishing a version above moves the middle number: 0.1 to 0.2.
- Smaller updates in between move the last one: 0.1.1, 0.1.2.
- What changed goes in [CHANGELOG.md](../CHANGELOG.md), newest first.
