# The police station

**Status:** designed with the user, 2026-12-23. Step 1 (the building, the ride, the cell, and paying or waiting) is written and its server half is tested, and it compiles in Unity, but nobody's played it. Steps 2 to 4 aren't started. What's marked **decided** is the user's call. Everything else is a suggestion, and the numbers are guesses.

**The goal:** getting arrested takes you somewhere, instead of to a black screen. It should sting, give you something to do, and never be boring the third time.

## What a bust does now

Read out of the code on 2026-12-23.

- The screen goes dark, says you get a fine, and you're back outside your own house. Caught in a car chase, you're only dragged out and fined where you are.
- The fine is taken right away (`Money.Bust`). What you can't pay is a debt, up to $1,000.
- The tools on your belt are gone for good. What you stole goes back, except what a crew had already loaded.
- After a house job, your van comes back to you. After a car chase, the police have emptied it.
- The police wagon already pulls up once you're cuffed (`PoliceCar.SendWagon`), but it doesn't take anybody away.

## 1. The building

**Decided:**

- **It's in the northwest corner,** across the road north from the storage lot. That's about 24 by 22 m of trees now, so no house has to move.
- **It's a real building you can walk into,** and everybody sees the same one. People can see each other in the cells.

**Suggested:**

- **Rooms:** a front desk and a waiting bench, a hall with three or four cells, the evidence room at the back, and a back door. Outside, a sign, two parked police cars, and room for your van.
- **Anybody can walk in,** any hour. Only the front is for visitors. Past the desk is off limits.
- **One for the whole town,** in the first square, however many squares there are.
- **The inside is only drawn when you're near it,** the same way houses are, so it doesn't cost any framerate across town.

## 2. The ride and the cell

**Decided:**

- **Cuffs, then a few seconds in the back of the wagon, then a cell.** The ride can be skipped.
- **The server knows you're locked up.** Quitting doesn't get you out.
- **Graffiti stays just a fine.** Nobody's locked up for it.

**Suggested:**

- **Every other bust goes to the station:** cops at a job, a police dog, and being caught in or after a car chase.
- The ride is about 6 seconds, looking out of the back window.
- With more people than cells, they share. Nobody waits for a free one.
- You can look around, move, emote, and talk with the wheel in there. No phone, no map travel, no going home, and no starting a job.
- The desk cop looks up now and then, and has a few dry lines.

## 3. Getting out

**Decided:**

- **Pay the full fine and leave now, or sit for 2 minutes and pay half.**
- **A first bust is always quick.**
- **You walk out the front door.** Your van's in the lot if it wasn't seized. If you're in a crew, it stays with them.

**Suggested:**

- **The fine isn't taken until you choose.** You can change your mind and pay in full at any time while you're waiting.
- **The 2 minutes only count while you're playing.** Leave, and you're back in the cell with the same time left.
- **Being broke doesn't trap you.** Either way, what you can't pay is a debt, as it is now.
- **First bust:** $150 as now, and the door opens after 20 seconds without choosing anything.
- **The record doesn't change.** Paying, waiting, or escaping, the bust is on it.
- **If the server restarts,** whoever was locked up still is, with the time they had left.
- **Your crew carries on without you.** You're still out of that job, but you can meet them afterwards.

## 4. The evidence room

**Decided:**

- **Your tools go there instead of vanishing,** and you can steal them back.
- **After a day they're gone for good.**

**Suggested:**

- **A day is 24 real hours** from the bust. The notice says when it runs out.
- **Everybody has their own box,** and only sees and takes what's in it. Nobody can clean out somebody else's.
- **Only what was on your belt.** Stolen things still go back to their owners, and what was seized from a van stays seized.
- **Getting in:** a locked door behind the desk, a window at the back, and one or two cops who walk around. Quieter at night.
- **Being seen past the desk is a crime,** and they come after you like any others. Getting caught there is a bust, and the box stays where it is, with the clock still running.
- **It has to be doable with what you've got left,** which may be nothing. The back window can be broken, but it's loud. Picks make it quiet.

## 5. Escaping

**Decided:**

- **You can pick the lock when the cop looks away.**
- **Get caught at it, and the fine goes up.**
- **Make it out, and you skip the fine,** but they come after you.

**Suggested:**

- **No tools needed:** there's always something in the cell to pick it with, since they took yours.
- It takes about 10 seconds in all, and it keeps your progress. The desk cop looks up every 6 to 12 seconds, with a warning you can hear first.
- Caught at it: half as much again on the fine, and the 2 minutes start over. After three tries, you're watched, and that's it for this time.
- **You're out once you've lost them,** by the rules for any foot chase. Caught before that, you're back in the cell with the bigger fine.
- Going past the evidence room on the way out is allowed, and greedy.

## 6. Crew jailbreaks

**Decided:** friends can break you out, but it comes last.

**Suggested:** they get in the same ways as for the evidence room, and open the cell from outside in about 3 seconds. Everybody who's seen is wanted, and anybody caught gets a cell of their own. The rest needs designing once the first three steps have been played.

## Watch out for

- **Boredom.** Cuffs to free has to be under 15 seconds for somebody who just pays.
- **Escaping as the free way out.** If it works most of the time, nobody pays a fine again. Aim for about 1 in 3, and measure it.
- **Losing or doubling tools.** They leave the belt and go into the box in one step on the server, and the same coming back.
- **Getting stuck.** A server problem, an old version of the game, or an odd spot in the cell must never keep somebody in. The server lets them out once their time's up, whatever else happens.
- **New players.** The first night isn't online, so its bust stays the way it is.
- **Other things that move you.** Going home, joining a crew's van, and being put somewhere by the server all have to refuse while you're locked up.

## How it'd be built

The station isn't a lot, so nothing that robs houses works there by itself. It's part of the street, like the storage lot (`StorageLot.cs`, `StorageYard.cs`), and the server says who's in which cell. Its cops grow out of the street ones (`StreetChases`), which already watch, chase, and catch people.

Each step can be played and released by itself:

1. **The building, the ride, the cell, and paying or waiting.** The server remembers who's locked up, their fine, and the time left. The trees in that corner go. Cops, walkers, vans, and police routes all have to know the building's there. Tools are still lost, as now.
2. **The evidence room.** Boxes on the server, cops inside, and stealing your tools back.
3. **Escaping.**
4. **Crew jailbreaks.**

**Tests to write:** quitting and coming back, a server restart while somebody's inside, paying while broke, a full set of cells, a crew leader who's arrested while the crew's still inside, a car chase bust with riders, and tools never lost or doubled.

**What we already have:** police cars, a wagon, officers and sergeants, cuffs, radio chatter, a desk, a corkboard, a bed, a toilet, a sink, window bars, and storage shelves.

**What we'd need from Andy:** cell bars, a cell door that slides or swings, a bunk, an evidence shelf and box, a station sign, and a wall or two that look official. Later, animations for sitting on a bunk and picking a lock from inside. **For sound:** a cell door, a lock, the inside of a wagon, a quiet station room, and the desk cop's lines. Plain stand-ins will do until then.

## Open questions

None right now. Anything new goes here for the user to decide.
