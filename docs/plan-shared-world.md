# Plan: one shared world, no instancing (issue 34)

**Status:** built, and out in 0.8.0. Kept for the reasons behind it.

**The goal:** nothing is instanced. Every building is one live place in the one world. Whoever is in it, whether burglars, the owner coming home or police, is in it together and sees the same things. Nobody gets "their own" robbery.

## Decided (2026-12-21)

- **Rivals:** strangers in the same building, first come first served. They can't hurt each other directly.
- **Police bodycams:** every cop films while on a call or a chase, and it goes on the news.
- **Restocking:** shops and houses nobody owns get stolen things back within a real hour (it was 2 to 4 hours until 2026-12-23). Player houses don't: what's gone is gone.
- **A hot scene can be walked into:** the alarm keeps ringing and the police keep coming.
- **The street never shows which lots were hit lately.**
- **Police tape stays on the door** until somebody breaks it by opening the door.

## Where it stands

- **The server runs one `Referee` and `BreakIn` for each burglar's job.**
  - It starts when they go in and ends when they leave.
  - Only one burglar is allowed per lot.
  - An owner who walks in joins that job.
- **Between jobs, a lot keeps only some things:** broken windows and doors, and loot stolen from player houses.
- **Shops restock at once, and houses nobody owns reset.**
- **The alarm and the police stop when the job does.**
- **The street already runs on one shared clock:** walkers, kids, patrols, crews and other players. Only the insides of buildings are instanced.

## How it should work

### A live lot

The server keeps a **live lot** for each building that's active:

- Somebody's in it.
- Or the alarm is ringing, or the police are on the way or there.

It's one simulation, with:

- Every person in it, in their own robber slot.
- Its loot, doors, traps, dogs, cameras, the alarm and the police.
- One running clock.

**When it goes quiet,** it writes what it's like now to the database and stops running: what's gone, what's broken, any police tape, and when things come back.

**When somebody next comes,** it's built again from that. People never start a job. They walk into the lot as it is.

### Doing it in order

Each step ships on its own and leaves the game working.

1. **Lots keep their state.**
   - A lot's saved state: what's gone and when, damage, police tape, and the alarm and police times in UTC.
   - Each new job is built from it.
   - Stock comes back slowly. Police tape stays on the door until it's opened.
   - Still one burglar at a time, but nothing is fresh any more.

2. **The lot runs itself, not the job.**
   - The server's live lots replace the jobs.
   - The lot's simulation keeps running after the burglar leaves, so the alarm and police play out with nobody there.
   - The next burglar joins the live lot if it's still going.
   - The owner's walk-in becomes simply another person joining.

3. **Several people in one lot.**
   - `BreakIn` stops being built around one burglar at `States[0]`. Each person in it gets a robber slot of their own.
   - The referee takes everyone's actions on the one clock, and tells each player what everyone else did.
   - Taking loot: whoever the server hears from first gets it.
   - Traps, gas, smoke, dogs, the alarm and the police work on anybody in there.
   - Tapes record everyone in there.
   - This is the big step.

4. **No line between the street and indoors.**
   - Players on the street see who's in a building through its windows, and hear its alarm.
   - Going in is just walking through the door, not a cut to "robbery mode".
   - This finishes what #13 and #18 started.

### Police bodycams (decided 2026-12-21)

- Every cop wears one.
- It only films while they're on a call or chasing a burglar. Otherwise it's off.
- What it films goes on the neighborhood news, the same as a shop's cameras.
- It's one more camera on the tape, moving with the cop. It goes in with step 3, since that's when police follow whoever's top of their threat table.

## Risks

- **Step 3 touches nearly everything in Rules:** `States[0]`, `Held`, `IsDown`, the snack buffs and the tools are all one burglar each. Most of the work is turning those into something kept for each robber.
- **Bandwidth:** every robber in a lot has to see everyone else's movement live. Today a burglar's game only hears about its own job.
- **The referee replays a burglar's actions to check them.** With several burglars, the server's order of events has to be the one that counts, for everybody.
- **Tapes and the news** assume one burglar for each break-in.

## Several people in one lot (decided 2026-12-21)

- **Rivals can't hurt each other directly.** A swing doesn't land on another burglar. Their traps, alarms, gas and so on still get you.
- **Police** pick who to go after with a threat table, like a boss in an MMO. Ties are broken at random. What adds threat:
  - Being seen.
  - Noise.
  - Fighting back.
  - What you're carrying.
- **Dogs** do the same, with their own threat table.
- **An owner** who comes home to more than one burglar runs or hides, instead of fighting.
