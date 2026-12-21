# Plan: one shared world for robberies (issue 34)

Decided 2026-12-21: aftermath first, then rivals. Stock comes back slowly over hours. A hot scene can be walked into.

## Where it stands

- One burglar at a time on a lot (since 0.7.23).
- Broken windows and doors left open stay that way after a job (0.7.23).
- What's stolen from a player's house is gone for good.
- **Shops** put the stock back at once. The owner pays for it, and the next burglar finds full shelves.
- **Houses nobody owns** are new every time.
- **The alarm and the police** end with the job. The next burglar gets a quiet house.

## Phase 1: the aftermath

The next burglar finds what the last one left.

### 1. The server keeps a lot's state

A `Scene` for each lot, kept in the database, holds:

- What's gone, as loot ids with the time each was taken.
- When the alarm went off, and when the police get there, in real (UTC) time.
- What's broken or open. This is already kept; it moves into the scene.

### 2. A new job starts from the scene

- Loot that's gone isn't put in the house.
- If the alarm's still ringing, the job starts with `HearAlarm(at, police)`, with the times turned into job seconds. The police timer keeps counting down from where it was, and the burglar walks into it. The robber's screen says why: "The alarm's already going."
- Once the police have been and gone, the alarm's off again, and that part of the scene is cleared.

### 3. Things come back slowly

- **Shops:** a stolen item comes back about 2 to 4 real hours after it went, one at a time. The owner still pays what they pay now, but when each one comes back, not all at once. The shelf is visibly empty until then.
- **Houses nobody owns:** the same, so they slowly fill up again.
- **Player houses:** no change. What's gone is gone, until the owner buys more.
- The cash register and safes fill up along with the takings, as they do now.

### 4. The outside shows it

- The street view of a lot that's been hit shows police tape on the door while the alarm is going or the police are there. The model is already in, `police_tape_door`.
- Casing shows the empty spaces, since the house is built from the scene.

### 5. Tests

- Rob a shop, then start a second job: the stolen things aren't there.
- A job inside the alarm window starts with the alarm going and the same time to the police.
- After the restock time, the things are back.
- Player houses: nothing comes back by itself.

## Phase 2: rivals

Two burglars in one building at once, strangers, first come first served. Not started. What it needs:

- One `Referee` per lot instead of one per burglar. It runs several robbers and sends each one everybody's actions.
- `BreakIn` with more than one robber in it. Today it's built around `States[0]`, so this is the big job.
- Tapes that show every burglar.
- Grabbing first: the loot goes to whoever the server hears from first.
- Traps and alarms work on anybody in there.

Do phase 1, play it for a while, then plan phase 2 properly.

## Open questions

- Should the street show which lots were hit lately, so a burglar can go looking for an easy second one or keep away from them?
- How long before the police tape comes down?
