# Breaking out of jail

**Status:** written 2026-12-25, and the five questions at the end were decided the same day. All four steps are written and tested outside Unity. None of it has been compiled in Unity, seen, or heard. What came out different from the plan is under "What step 1 turned out to be" and "What steps 2 to 4 turned out to be".

**The goal:** the jail should be a place you *want* to break out of. Which way you go should be a choice, and each way should go wrong in its own way.

Spots are in meters from the middle of the jail, east and then north, as in `Rules/JailPlan.cs`. Andy's drawing is `art/previews/jail_floor_plan.png` in his repo.

## What there is now

- **Out of your cell:** pick the lock for 10 seconds while no cop's looking, or a crewmate opens it from the hall in 6 seconds, which rings a bell.
- **Out of the building:** either side door, or through the lobby, where the desk always sees you.
- **Two cops.** One walks block A and looks in at the showers. The other has Main Street, the evidence room, and block B.
- **How often it works** (acted out in the tests): 56% to 100% alone, depending on the cell, and 21% to 58% with a friend.
- **An empty cell's noticed after 45 seconds.** Outside, you're free once nobody's after you.

Andy's five ways out are drawn and mostly standing in the building already, but they do nothing.

## The idea

Every escape is two halves, and you can mix them:

| Out of your cell | Out of the building |
|---|---|
| Pick the lock (now) | A side door or the lobby (now) |
| **Behind the poster** | **Out with the laundry** |
| A friend opens it (now) | **Walk out in a uniform** |
| **The all-cells lever** | **Up the sheets** |
| **The tunnel from solitary**, which is both halves in one | **Through the hole your crew made** |

That's the reason to build them as pieces and not as five separate rides. It also means each step below makes the ones before it better.

## What Andy's drawing doesn't mention

These came out of checking his lines against the real walls. Each has to be dealt with, or a route dead-ends.

1. **The poster doesn't get you out of the block.** The holes behind A2 and A5 come out in the showers, and A8 and A11 come out in the broom closet. Both are still inside block A, and the showers are where the cop looks in.
2. **The rope is on the far side of a fence.** It hangs at (-6, 32.4). The yard's inner fence is at 29.5, and Andy's line goes straight through it. The way around is the service lane, which is open to the strip between the fence and the wall.
3. **The yard isn't on the way to anything alone.** Its gate is shut. The laundry's back door already stands open to the back hall, and the back hall leads to the loading dock, so that's the way to the service lane.
4. **You'd nearly never be put in a cell with a poster.** Only 2, 5, 8, and 11 in each block have one, and somebody locked up alone always gets A1.
5. **Nobody's ever put in solitary,** which is where the tunnel starts.
6. **There's nothing to blow the wall with.** No tool, and no model of one. Vans can't ram it either: they stay on the road, and that's about 26 m behind the wall.
7. **The holes are 0.8 m high, and crouching is 1.1.** Crawling is new.

## Out of your cell

### Behind the poster

- Look at the poster and hold E to lift it. Behind it, hold E to dig with a spoon.
- **20 seconds of digging,** in as many goes as you like. Let go and the poster drops back over it.
- **A cop only catches you if they see you at it.** They stop and listen near a cell now and then, so scraping while one's right outside counts as being seen.
- Then you crawl along behind the cells: about 5 m from A5, and 17 m from A2. Look out through the grate before you push it off.
- **Why bother, when the lock takes 10 seconds?** Nobody can see that you're gone. Your gate's still shut, so the empty cell isn't noticed for 2 minutes, not 45 seconds.
- **The catch:** from A2 and A5 you come out in the showers. Get the timing wrong and you crawl out at a cop's feet.
- **You're put in a cell with a poster first,** if there's one free: the emptiest of A2, A5, A8, and A11, then the same in block B, then the rest.
- It's patched once you're gone.

### The lever

In the control room at (0, -7.75), marked ALL CELLS. It's for whoever's *inside the building but not in a cell*, so mostly a crewmate. See "For the crew outside."

## Out of the building

### Out with the laundry

- From the block, go along Main Street and through the mess hall to the laundry. Every gate on the way already stands open.
- **Climb into a cart.** You can see out, and nobody can see you.
- **The truck leaves every 2 minutes,** by the clock, so everybody sees the same truck. Before it goes, a worker wheels out whichever cart is full, and it drives through the truck gate.
- It lets you out a street or two away.
- **If nobody saw you climb in, nobody's after you.** That's the whole point of it: no chase, even if they've noticed your cell's empty by then.
- **If a cop did see you,** they tip you out.
- **The catch:** it's the longest walk past the most open doors, and you wait on somebody else's timetable.

### Walk out in a uniform

- The lockers are in the staff room at (36, -21), at the far end of Main Street. Its door already stands open.
- **It takes 4 seconds to change.** Then walk back along Main Street and out through the lobby, right past the desk.
- **The rules once you're wearing it:** walk, and don't get within 3 m of a cop. Run, crouch, pick at anything, or get too close, and they work it out.
- **It comes off outside.** `Outfits.cs` keeps police uniforms out on purpose, so that no player's ever taken for a cop on the street. This has to stay true.
- **The catch:** getting there. It's the cop with the hall's own beat, and from block A it's 70 m.

### Up the sheets

- **Tie a rope first:** hold E at a bunk for 5 seconds, or at the pile in the laundry. The rope isn't on the wall until somebody brings one.
- Through the laundry to the back hall, and press the button by the loading dock at (32, 16). The big door is loud.
- Then along the strip behind the fence, and up. The wall's 6 m, so about 12 seconds of climbing with your back to everything.
- **At night, a searchlight sweeps the wall and the strip.** It goes by the clock, so it can be learned. Being in it for half a second is being seen. The towers and their lights are already built, and just don't move.
- **By day** nothing sweeps, but anybody can see you from farther off.
- **The catch:** you're slow, alone, and lit up. Once you're over, though, you're behind the jail, and the cops have to go all the way around.

### Under the wall

- **Solitary is where you go after getting caught three times.** Today the game just tells you you're being watched, and that's a dead end. This makes it a door.
- The tunnel's in the middle cell, under the floor. Somebody before you did most of it: 25 seconds with a spoon, then about 11 m of crawling, and you're outside the wall at (-33, 36).
- **No cop comes in.** One looks through the hatch every so often, with footsteps first.
- **The searchlight passes over the far end,** so look before you climb out.
- **The catch:** getting there means three catches, so the fine is two and a half times what it was. Fail this one and you owe all of it.

## For the crew outside

| What | Where | What it does |
|---|---|---|
| **Blow the wall** | (12, 33), from behind | A charge with a 10-second fuse. The loudest thing in the game: every cop in the jail comes, and more from town |
| **Cut the fence** | (12, 29.5) | Wire cutters, 6 seconds, and quiet. Opens the yard to the strip |
| **Pull the lever** | Control room, whose door stands open | Every cell in both blocks opens, one after another, and the siren starts |
| **Throw the breaker** | Boiler room, (41.5, 15.8) | Lights and searchlights out for 60 seconds. Cops see half as far |

- **The yard gate and the north gates of the blocks** can be picked from either side, 3 seconds with lock picks. Without that, the hole in the wall leads to an empty yard.
- **The full job:** cut the lights, blow the wall, cut the fence, pick two gates, get your friend, and leave the same way. Your van's on the road behind.
- **The quiet job:** in by a side door as now, pull the lever, and let the chaos cover you.
- **The hole stays for 10 minutes,** for everybody, and then it's boarded up.
- **What it costs you to be caught** is the same as today: a cell of your own.

## What changes for everybody

- **The jail reacts.** When somebody's noticed missing, the siren goes, the loudspeaker says so, and the inmates cheer.
- **It sounds lived in:** announcements, a chant now and then, somebody rattling a cup, and "Psst. Hey. I've got a spoon" the first time you're near a poster.
- **Prisoners wear orange.** You can tell who's escaping, and so can the cops.
- **It says once what you can do.** A short line the first time you're in there. Nobody should have to read a changelog to find out they can leave.

## Steps

Each one can be played and released by itself.

1. **Poster and laundry.** One whole escape alone, from cell to street. It also brings in what everything else needs: Andy's newer character file, crawling, the sounds, the siren, and orange jumpsuits.
2. **Uniform and sheets.** Two more ways out of the building. Brings in changing clothes, climbing, and searchlights that move.
3. **Solitary and the tunnel.**
4. **The crew's tools:** the wall, the fence, the lever, the breaker, and the gates that can be picked.

### What step 1 turned out to be

- **How often it works, acted out:** 79% for somebody who picks the right moment every time (68% to 94%, depending on the cell), and 7% for somebody who just runs for it. That's easier than the 1 in 2 below, for a perfect player. It's worth playing before it's made harder.
- **The way through block A:** from the showers, get across to the broom closet, and go when the cop's looking in at the showers. In block B, slip out behind the one standing at the south gate.
- **The hole's there for everybody,** behind the poster, and it's patched once you're gone.
- **The truck** leaves every 2 minutes, goes once around the block (about 420 m), and lets you out on the west side of the jail. It drives by the clock, so it stops for nobody.
- **The driver** wheels out the cart somebody's been in longest. If he sees somebody who's out, he shouts, and a cop comes.
- **Not in yet:** the inmates' chant, the cup rattling, and "I've got a spoon" in words. There's a "psst," and a tip.

### What steps 2 to 4 turned out to be

The odds are from acting out hundreds of escapes. "Perfect timing" is somebody who always knows when nobody's looking, so people will do worse. The others have ordinary mistakes built in.

| Way | Measured | Aimed for |
| --- | --- | --- |
| Uniform, perfect timing | 86%, and about 1% for somebody who just goes | 1 in 2 |
| Sheets, perfect timing | 50% at night, 49% by day | 1 in 3 at night |
| Tunnel, mistakes included | 61% | 1 in 2 |
| A crew of three, mistakes included | 66% | 2 in 3 |

- **The uniform:** the way out is through the lobby at a walk. A cop within 3 m knows your face, and running, crouching, or working on something where one can see gives you away. The desk sees everything in the lobby. Somebody who walks out clean isn't chased, and is in their own clothes the moment they're outside.
- **The sheets:** the loading dock's door is heard all over the jail, so one cop always comes, and it's a race to the top. That's why night's no harder than day on that route. The searchlights matter more to somebody who gets into the yard quietly, through the gates that take picks. Being caught on the rope counts at any height.
- **Being missed:** the lever brings the bell, so whoever it lets out is hunted from the start. The uniform is for people who got out quietly.
- **Solitary:** the lever, and friends, can't open it. Being caught digging there fills the tunnel in and starts your time over, but the fine stays where it is. Somebody looks in every 13 seconds or so, and you hear them about a second and a half before.
- **The charge:** $500, on the phone only. Both of the jail's cops go to look. No more come from town for the hole itself, since a cop on the street gives up on anything more than 30 m off. The ones in town still chase anybody who gets outside.
- **The breaker:** 60 seconds, and then it can't be pulled again for 5 minutes.
- **Stand-ins and leftovers:** the charge is a few plain boxes until Andy makes one. His lever-pulling and cup-rattling animations, the hum of the searchlights, and the "I've got a spoon" line aren't used.

## How it'd be built

- **The server decides you're out.** Today being out and your gate being open are the same thing (`Prisoner.Opened`, `CellsOpen`), and a game that says it's outside a shut cell is put back in it. Being out needs a "how" next to it, so the gate can stay shut behind somebody who dug.
- **Digging, changing, and climbing are counted on the server,** the way the lock is now, so a hacked game can't skip them.
- **Crawling follows a line.** You go forward or back along a set path and look around freely. The holes are too tight for real walking, and this way nobody ends up stuck in a wall. Others see you crawl.
- **Anything everybody sees goes by the clock or the server:** the truck and the searchlights by the clock, and the hole, the fence, the lever, and the breaker by the server. People never vanish: whoever's in the truck is in the truck for everybody.
- **Cops need two new things:** the back hall and the yard are empty today, and nobody gets chased there. Searchlights cover the yard, and the hall's cop answers the dock door like they do the window.
- **The tunnel goes 1.2 m under a floor and a lawn that are solid,** so both need a hole cut where it starts and ends.
- **The old ways stay as they are,** and their tests have to keep passing.

## How hard it should be

Escaping alone is easier than was meant: `plan-station.md` aimed for 1 in 3, and today the best cell works every time for somebody who waits. These would replace that. For somebody who knows the way and doesn't hesitate:

| Way | How often |
|---|---|
| Lock, then a side door or the lobby | As now |
| Poster and laundry | 1 in 2 |
| Uniform | 1 in 2 |
| Sheets, at night | 1 in 3 |
| Tunnel | 1 in 2, for two and a half times the fine |
| The full crew job, with three or more | 2 in 3 |

They get acted out hundreds of times in the tests, as today's are, and tuned there.

## Tests to write

- Every way works from start to finish, with only the gates open that would be.
- A game that says it's behind the wall without having dug is put back in its cell.
- Your gate stays shut behind the poster, for everybody.
- Quitting, or a restart, in the vents, the cart, the truck, the tunnel, or halfway up the wall puts you back in a cell. Nobody's ever stuck.
- Your time running out while you're digging lets you go as usual.
- Somebody seen climbing into a cart is caught, and somebody who wasn't isn't.
- The uniform's gone the moment you're outside.
- The lever, the hole, and the breaker look the same to everybody, and go back to how they were.
- How often each way works, against the table above.
- Everything in `EscapeTests`, `JailbreakTests`, `EvidenceTests`, and `StationTests` still passes.

What tests can't show: how crawling feels, whether you can read what to do, and anything that takes two real people.

## What could go wrong

| What | How likely | What we'd do |
|---|---|---|
| Crawling feels bad or clips | Likely | Build it first, and look at it in Unity before anything's put on top of it |
| Nobody pays a fine again | Likely, if we aren't careful | The table above, measured |
| Too many ways, and nobody finds any | Possible | One short line, the inmate with the spoon, and posters in the cells people get first |
| The bigger character file slows things down | Possible | It's 42 MB against 20 today. Measure before and after |
| The way back in: the holes as a free path to the evidence room | Possible | Vents only open from inside |
| Griefing with the lever | Possible | It's a crime in front of a siren, and it can't be pulled again for 10 minutes |

## What we'd need from Andy

- **A charge** for the wall: something homemade, with a fuse. There's a plain stand-in until then.
- **The sign in the laundry** that a pipe runs through (issue 125).

He's already made everything else: the holes, the rope, the truck, the tunnel, the broken wall, the cut fence, jumpsuits, 14 animations, and about 70 sounds we haven't brought in.

## Left out

- **The upstairs cells** (issue 126). None of these need them. The stairs should get a locked gate at the bottom, so it's plain they're shut.
- **Visiting hours, keys to steal, and the cake with a file in it.** The models are there, and they're good ideas for later.

## Decided, 2026-12-25

The user took all five picks.

1. **Getting to the tunnel:** getting caught three times lands you in solitary.
2. **Blowing the wall:** a one-use charge from the fence, around $500.
3. **The lever lets out everybody,** strangers too.
4. **How hard it should be:** the table above.
5. **Orange jumpsuits** on everybody who's locked up. You get your own clothes back when you're out.
