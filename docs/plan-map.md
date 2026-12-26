# The bigger map

**Status:** written 2026-12-25. Nothing here is built. The user approved the City Hall and jail streets ("map B") and asked for the new square, its links, and the town's side roads, and has seen it all on one map. What's marked **decided** is the user's call. Everything else is a suggestion.

![The whole map](plan-map.svg)

**The goal:** a world that feels like a town, with streets that curve, more than one way out of anywhere, and somewhere worth driving to.

**Decided:**

- The streets are the ones on the map above, curves, dead ends, and all.
- City Hall and the jail are far apart, each on a street of its own.
- The jail replaces the police station. The cells, paying or waiting, picking locks, the evidence room, and jailbreaks all move there, and the old corner goes back to trees.
- City Hall is open: the whole ground floor, furnished, and everybody in there sees each other. Things to do come later.
- The order is intersections and side roads, the new square, the City Hall and jail streets, and then the two buildings.

**What can't change:** no lot moves and no lot gets a new number. People live on them, and nothing gets wiped.

## The size of it

| | Now | After |
|---|---|---|
| Road, with the new square | about 560 m | about 4,500 m |
| Lots | 32 | 64 |
| Places the road meets itself | 1 | about 25 |

"Now" is one square. If players have already filled lots past number 31 on the live server, the second square is there already. **Check that before step 2.**

## Before any of it

1. The trailer session finishes in Unity and gives the game files back.
2. The van unloading is committed by itself, once the user says so, with only our lines from `Prototype.cs`.
3. Tag the code `before-map`, so there's one thing to go back to.
4. **Measure the framerate as it is now,** on the user's laptop, after checking that the graphics card isn't stuck at its low power limit. Ten seconds each at: the storage lot looking east, the middle of the park, the crossing looking north, the user's own living room, and driving once around the square. Write the numbers here. Every step gets measured against them.

---

## Step 1: Intersections and side roads

### What's in the way

The game thinks the street is one long line. Where something is means how far along that line it is, and how far left. Bends are all right turns with the same radius, and the only crossing is the one in the corner of each square. A side road has no place in that.

### What to build

**1. The road becomes a list of streets.** All in `Rules/Road.cs`, which stays the only place that knows.

- Each street is a chain of straights and arcs. An arc can turn either way, at any angle and any radius. Straights still only run north, south, east, or west, so curbs, lawns, and crossings can use the pieces we have.
- **The main line keeps its numbers.** Every spot in town has the same "how far along" as today. The way in from the west gets longer by counting further below zero.
- **Each side road gets a range of numbers to itself,** far away from the main line's: the first starts at -20,000, the next at -21,000, and so on. So a spot is still two numbers, and nothing that's saved or sent has to change shape. The first straight goes on to -100,000 today, and has to stop short of those.
- **A list of junctions** says which spot on one street is the same place as which spot on another.

**2. New questions the road can answer:**

| | What it says |
|---|---|
| `Road.Streets`, `Road.Junctions` | What there is, for drawing it and for finding a way |
| `Road.Step(along, way, meters)` | Where you'd be further on, stopping at a dead end |
| `Road.EndsAt(along)` | Whether that's a dead end, and how far off |
| `Road.NameAt(along)` | What the street's called, side roads included |

**3. Everybody who does sums with "how far along" gets fixed.** Taking one number from another is only a distance on the same street. These do it today:

| File | What it does with it |
|---|---|
| `ShortWay.cs` | Knows one crossing per square. It gets the list of junctions |
| `Dispatch.cs` 85 to 89 | How long a patrol takes to get to a job |
| `CarChase.cs` 204 to 216, 276, 426 | Guessing where a van went, blocking it, and driving off after |
| `StreetChases.cs` 339 | How far a cop on foot is |
| `Pursuits.cs` 84, 169 to 190 | Where the next police car comes from |
| `Parking.cs` 65 to 85 | The next free spot, which mustn't run off the end of a street |
| `Motoring.cs` 484 | Not stopping in an intersection |
| `Police.cs` 42, `Swerve.cs`, `Extra.cs` | Cars pulling up and going around things |

**4. `WestEnd` means two things today:** how far along the road starts, and how far west the woods are. They're only the same number because that bit's straight. They become `WestEnd` (along) and `TownWest` (on the map). It's used in about a dozen files.

**5. The town's side roads:**

| Road | Way it goes | Length |
|---|---|---|
| Back street | East from the corner at (94, 0), south behind Tripwire Terrace with a wiggle, and back to the corner at (94, -121.5) | 199 m |
| Park alley | One lane, 5 m wide, no sidewalk. South from (-4, 0), east at z -78, and south to Five Finger Drive at x 63 | 171 m |
| Behind the gas station (Gas Can Court, there once there's a second square) | East from (-35, 36), ending in a turnaround at x 61 | 96 m |
| Southwest (Wrong Turn) | South from the corner at (-35, -121.5), then west to a turnaround | 51 m |

The gaps the alley goes through are 7.5 m between two yards. It takes the place of the two footpaths, and trees in its way go. The basketball court and the picnic things stay put.

**6. Drawing it** (`StreetGround.cs`):

- Arcs are drawn as curved sheets for the road, sidewalks, and curbs, a couple of centimeters above the grass, the way paths already are.
- Two kinds of intersection: a crossing and a T. The corners where a side road carries straight on are Ts.
- Turnarounds are a round sheet with a curb and a gap for the road.
- Stop signs, crosswalks, and street signs at every junction, and names that are never the same twice.
- The trees in town stay where they are. New ones get their own dice, so adding a street doesn't shuffle every tree there is.

**7. The police find their way.** (Added by the user on 2026-12-25.) A chasing car takes the shortest way over any junctions there are. A second car goes for a spot ahead of the van if it can get there first, and only blocks road the van's really coming down. When they've lost sight of it, the two of them try different turnings. Cops on foot already search their way around houses and fences (`WayRound.cs`), and everyday walkers stay on their timetable.

**8. Who uses the side roads.** Players, their vans, and any cop who's after somebody. Everyday traffic, foot patrols, walkers, and kids keep to the main line for now. Cars on the main line give way to a van coming out of a side road, the way they already do for one in the road.

### Tests

New, in `Tests/RoadTests.cs` unless it says otherwise:

- `EverySpotInTownKeepsItsNumbers`: write down along, left, and way for a few thousand spots from today's code, **before changing anything**, and check every one of them afterward to within a centimeter. This is the one that protects people's houses.
- `EveryLotStaysPut`: the corner and the turn of all 2,048 lots, the same way.
- `NoStreetHasAGap`: a quarter meter at a time along every street, for the middle and both sidewalks.
- `EveryBendMeetsTheNextPiece`: the end of each piece is the start of the next, facing the same way.
- `AJunctionIsOnePlace`: both sides of every junction are within a centimeter on the map.
- `NoStreetIsInAYard`: every street stays 5.5 m from every lot, and the alley 2.5 m.
- `NoTwoStreetsOverlapWhereThereIsNoJunction`.
- `NumbersNeverOverlap`: no two streets share a range, with room to spare past both ends.
- `EverywhereGoesThereAndBack`: the test that's there now, over the whole map, still less than 100 m from a road, or the server won't believe it.
- `EveryStreetHasItsOwnName`.
- `ShortWayTests` (new file): from every street to every other there's a way, it has no jumps, it's the same length both ways, it's never shorter than a straight line, and in and out of a dead end is the way back.
- `CarChaseTests`: a van that turns down a side road is followed down it. In a dead end it gets boxed in. Around the back street it can get away.
- `ParkingTests`: vans park on side roads, never past the end, and never across an intersection.
- `WhoComesTests`: the first car to a job in town takes as long as it does today, to within a second.

Run again: `RoadTests`, `CarChaseTests`, `StreetCopTests`, `WhoComesTests`, `ParkingTests`, `TrafficTests`, `PassingTests`, `SidestepTests`, `CrewTests`, `CrewVanTests`, `ProwlerTests`, `StreetThingsTests`, `BasketballTests`, and `TrashCanTests`.

### In the game

- Drive every side road both ways. No bumps where pieces meet, no invisible walls, and no flicker where road meets grass.
- Turn around in both turnarounds without backing up.
- Get chased down the alley, the back street, and a dead end.
- Walk all the way around the edge. Nobody gets out, and there's no gap in the trees.
- Measure the five spots.

**Done when** the tests pass, the drive feels right, and the framerate's within 5% of what it was.

---

## Step 2: The new square

The game already knows how to add a square. What's new is that it's always there, and that it's joined up better.

### What to build

- **There are always at least two squares.** `Patrols.SideOf` starts from two, for the server and the game alike. Both have to have it at once, and since every update makes old versions stop, they will.
- **The lots nobody has get houses of ours,** as they do today, with people home in some of them. Its shops are the jeweler, pizza place, laundry, record store, bank, donut shop, arcade, and barber.
- **Two links:** the back street carries on north from (140, -15) to the new square's corner at (138, 78.5), 96 m. Fence Post Road turns the corner at (-35, 200) as it does now, which is where the jail's road joins in step 3.
- **New players still go to the first free lot,** so the old square fills up first.
- **Check that 32 more houses don't cost anything from far away.** Only what's near gets its insides, but the outsides of all of them are there.

### Tests

- `ThereAreAlwaysTwoSquares` (`RoadTests`): with nobody moved in, one lot taken, and lot 63 taken. Lot 64 makes a third.
- `NobodyIsMovedByTheNewSquare` (`HouseTests`): a database with people in the first square, opened by the new server. Same lots, same houses, and same money.
- `ANewPlayerStillGetsTheFirstFreeLot` (`HouseTests`).
- `EveryHouseInTheNewSquareCanBeRobbed` (`ResidentTests` and `RulesTests`): each one has a door you can get to and something to take.
- `EveryShopInTheNewSquareOpens` (`CatAndShopTests`): on the right lot, with a clerk.
- `APatrolPassesEveryHouse`: the test that's there now, with every lot in both squares.
- `TheNewSquareIsJoinedOnBothSides` (`ShortWayTests`): take either link away, and there's still a way to town.
- `TheServerKeepsUp` (`LoadTests`): twice the lots, with the time for each request no more than 10% over today's.

Run again: `RoadTests`, `HouseTests`, `ResidentTests`, `PhoneTests` (the phone book has twice the pages), `GraffitiTests`, `TogetherTests`, `TrafficTests`, `ClippingTests`, `BasketballTests`, and `LoadTests`.

### In the game

- Drive from the old square to the new one on each side, and rob a house there.
- The phone book, the map in the crew finder, and street signs all have the new streets.
- Measure the five spots, and add a sixth: the middle of the new park.

**Done when** the tests pass, and the framerate's within 5% in the old square and no worse in the new one than in the old one.

---

## Step 3: The City Hall and jail streets

**Built, December 25, 2026.** What came out differently:

- **Everybody on foot comes from and goes to City Hall, not the jail.** The jail's over a kilometer along the main road. Until City Hall has a door they turn up in plain sight, so the door's in step 4, and steps 3 and 4 go out together.
- The jail is about 265 m from the new square's crossing by road, not 320 to 380, and about 390 m from the old one's.
- No power poles out there, only streetlights and hydrants.
- The streets: Red Tape Circle (around City Hall), Paper Trail, Long Arm Road, Slammer Circle (around the jail), County Line Road, Perp Walk, Bail Street, Filibuster Way, Kickback Way, Loophole Lane, Slush Fund Street, Plea Deal Drive, Hung Jury Court, Coffee Break Court, and Dead File Lane.
- `HelpComesFromTheRightWay` starts a chase on every new street, and a second car gets there, shuts the road ahead, or is most of the way there when the first one catches them.
- Not done yet: two games on different streets near each other, a drone as high as it goes, and anybody driving it for real.

### What to build

**The main line in from the west gets 1,493 m longer.** Coming from town it goes past City Hall, around it, across itself, along the south road, up the west road, around the jail, across itself again, and out into the woods.

| Side road | Where | Length |
|---|---|---|
| New square to the jail | (-35, 200) west to the jail's ring at (-238, 204) | 214 m |
| Jail to City Hall | Off that one at (-220, 204), south to the road north of City Hall | 126 m |
| City Hall to Fence Post Road | (-163, 95) east to (-35, 95) | 131 m |
| City Hall to the south road, with a stub | (-257, 40) west, then south | 178 m |
| Town to the south road | (-35, -121.5) west to (-158, -73) | 144 m |
| Four cul-de-sacs | Three off the west road, one off the south road | 336 m |

- **Where you can go gets a west half.** `Road.Areas` is a staircase of squares today, and its outline only knows how to draw that. It has to take any set of rectangles that touch, with no wall between them.
- **Grass, woods, and long grass** for about 400 by 430 m. Everything's cut into 24 m pieces, so what's behind you isn't drawn.
- **Power poles, lamps, hydrants, and a few parked cars,** or it's a road through nothing.
- **Both sites are mown lawn until step 4,** with a "coming soon" sign on each.
- **The crew finder's map** draws arcs, the new names, City Hall, and the jail.
- **The people who come in from the west** now have 1.5 km to go before they're in town. As many of them pass each house as today, only later. A patrol on foot would need 18 minutes, so **foot patrols start and end at the jail's front door** in place of the woods.
- **Police cars that are called** still come from just out of sight. A job in town mustn't get easier because the station moved.

### Tests

- Every test from step 1 goes over the new streets too, with nothing added but the streets themselves.
- `NobodyWalksThroughTheWall` (`RoadTests`): every rectangle can be walked to from every other, and the outline has no gap and nothing on the inside.
- `EverywhereIsNearEnoughToARoad`: the 100 m rule over the whole west half. **The middle of the big blocks is where this would break.**
- `ThereAreFourWaysWest` (`ShortWayTests`): with any one road shut, there's still a way from town to City Hall and to the jail.
- `TheJailIsAFairDrive`: from the middle of the new square's first crossing, 320 to 380 m. From the edge of town, under 500 m.
- `AsManyComePastAsBefore` (`TrafficTests` and `RoadTests`): a day of cars, patrols, and walkers past ten houses, counted before and after. Within 5%.
- `NobodyTurnsUpInPlainSight` (`WhoComesTests`): cars and patrols come from past the end of the road, or out of the jail.
- `HelpComesFromTheRightWay` (`CarChaseTests`): a chase on each new street always gets a second car, and it drives there.
- `TheServerKeepsUp` again, with a hundred people spread over the whole map.

Run again: everything in step 1's list, with `WheelTests`, `SantaTests`, `AdminPanelTests` (travel), and `LoadTests`.

### In the game

- Drive every street once, and get chased from town to the jail and back.
- Look for flicker, floating curbs, and trees in the road.
- Two games on different streets that run near each other: each sees the other where they are, with no jumping as they pass the halfway line.
- Measure the six spots, and four more: City Hall's front, the jail's front, the west road, and flying a drone as high as it goes.

**Done when** the tests pass, and nowhere on the new streets is slower than the slowest spot in town.

---

## Step 4: The jail and City Hall

Two buildings of 88 by 66 m from Andy, each with a plan that says where every wall, door, and lamp is. City Hall goes first: it's the simpler one, and it proves everything the jail needs.

### 4a. The models and the plans

- Bring in the building sets and their furniture from Andy's repo. **Leave `burglar.fbx` alone:** it's 43 MB, and its new moves are for climbing and crawling, which isn't this.
- A small script turns each `*_plan.json` into a file in `Rules`, so the server and the game have the same walls, and nobody types 150 of them by hand.
- A `Building` in `Rules` that either plan fits: what's solid, which doors are open, which room a spot's in, and whether there's anything between two spots. The walls go in a grid. Cops look around many times a second, and checking 75 walls each time won't do.
- The insides are drawn only when you're near, as they are today. Upstairs in the jail, the roofs, and the 38,000 triangles of yard fence go away when they can't be seen.

### 4b. City Hall

- It stands at (-190, 32), with its front on the main road and about 8 m of steps and lawn.
- All 17 rooms on the ground floor can be walked into, from the lobby to the mayor's office. The three vents, the secret door behind the mayor's bookcase, and the vault stay shut, for later.
- It's open day and night, and there are no cops inside. **Nobody can be arrested for being in there,** and somebody who's being chased can be followed in.
- Everybody in there is seen, heard, and can be waved at, like on the street.

**Built, compiled, and every room looked at in Unity (2026-12-25).** All 24 doors and the elevator work, and nothing is bumped into where the server says it's clear. Rooms take 11 to 14 ms a frame. Nobody has walked it with the real controls, and the sounds haven't been heard.

What's there:

- `art/plans/make_plan.py` makes `CityHallPlan.cs` from Andy's plan and the sizes of his models. `Building` knows what's solid, what's in sight, and which room a spot's in, and it finds the way from one spot to another around the furniture.
- `CityHallHouse` is the building in the game. The walls you bump into are where the rules say, and what's in the rooms only shows from 75 m.
- **The doors swing by themselves** for whoever comes near, so there's nothing to press and nothing to keep in step between games.
- **There's a working elevator.** Everybody who used to turn up from past the west end of the road comes out of City Hall now, and goes back in there. That goes for foot cops too, so one walks through the lobby now and then. They aren't on duty in there, and nobody's arrested for being in their way.
- Andy's two elevators are out of order, and don't make a sound yet.

### 4c. The jail

It stands at (-300, 206), with its front on the jail's street. Everything the station does moves in:

| Today | In the jail |
|---|---|
| 4 cells | 24 on the ground floor. Block A's 12 fill up first |
| Front desk and the way out | The lobby |
| The hall | Main Street, and the middle of block A |
| Side door | The west side door, at the end of Main Street |
| Lobby gate | The gate from the lobby to Main Street |
| Evidence room and its window | The evidence room, and one of its front windows |
| The cop in the hall | Walks Main Street, in through block A, over to the evidence room, and back |
| Your van, when you get out | At the curb out front |

- **More doors than fit.** Which gates are open is one number with a bit for each today, and 24 cells and the 9 gates need 33. Cells and gates get a number each.
- **People who are in a cell when the update lands** are in cells 1 to 4, and those are still cells. They wake up in the jail with the same time left.
- **Andy's five ways out** (behind the posters, the vents, the tunnel, the fence, and the weak wall) stay shut. They're drawn, they're great, and they're a plan of their own.
- **The mess hall, library, yard, and the rest** are there to walk through if you get that far.
- **The old station goes:** `StationHouse.cs` is rewritten, its corner gets its trees back, and every "Police" on the map moves.

**The details, from Andy's plan.** Spots are from the middle of the jail, east and then north.

| What | Where |
|---|---|
| Front door, and where you're let go | (0, -33), and (0, -31) inside it |
| Lobby gate, which only opens from Main Street | (0, -21) |
| Main Street | 88 m long, from the west side door at (-44, -18.5) to the east one. Its two inner gates, at -14 and 14, stand open |
| Block A | Its south gate at (-30, -16) stands open. A1 to A6 are along the west, and A7 to A12 along the east |
| Evidence room | Its door's at (30, -21), and its window's at (30, -33), on the front of the building |
| Everything else with a gate | Shut |

What has to change, beyond moving numbers:

1. **Cells face east and west now,** and today's all face south. `KeepIn`, `InCell`, `Seat`, and the bunk's camera work from each cell's own box, and `StationRaid` stops asking whether you're north of the bars.
2. **Cells and gates are told apart.** 24 cells fit in one number, and the gates go in another. `Building` has to be told which are open, for walking, for seeing, and for the cops' way through.
3. **"Still there" is measured from the walls.** Today it's 30 m from the middle of the station, and the jail reaches 44 m each way. Left alone, somebody escaping from block A would be put back in their cell for being too far off.
4. **The special case in `WayRound`** for getting around in the station goes. `Building.Way` does it.
5. **Cells fill up by themselves the way we want:** the emptiest first, and A1 before B1.

**How it is today,** from the tests, on 2026-12-25. Escapes alone, starting anywhere in the cop's round:

| Cell | By the lobby | By the side door | By the better one | Better one, right after the lock |
|---|---|---|---|---|
| 1 | 54% | 10% | 54% | 53% |
| 2 | 87% | 51% | 92% | 47% |
| 3 | 40% | 76% | 92% | 70% |
| 4 | 22% | 97% | 97% | 80% |

With a friend, how often the prisoner gets away:

| Cell | Straight in, together | Straight in, splitting up | Window first, together | Window first, splitting up |
|---|---|---|---|---|
| 1 | 0% | 0% | 40% | 43% |
| 2 | 1% | 1% | 50% | 51% |
| 3 | 15% | 16% | 23% | 32% |
| 4 | 35% | 32% | 25% | 30% |

The evidence room: 137 of 200 get out by the window, none of the slow ones do, and 46 of 200 get out by the side door without watching first.

**One cop isn't enough, which is a change to this plan.** A round takes 36 seconds today. From the far end of block A to the evidence room and back is 165 m, which is over two and a half minutes at the same walk, and for most of it nobody's near the cells. The lock takes 10 seconds. So there should be **two: one in block A, and one on Main Street** who looks in at the evidence room. The noise of the window brings the one on Main Street, and the bell brings both.

With 24 cells, "each as often as before" can't be cell by cell. The best cell should be within five in a hundred of today's best, the worst within five of today's worst, and the middle one in between.

**How hard it is to get out shouldn't change by accident.** There are tests that act out hundreds of escapes, raids, and jailbreaks today. Write down how many work now, by cell and by way out. Then move the walls, and set how fast the lock picks and how the cop walks until it's as hard as it was. The best cell and the worst cell should still be different.

**Built, compiled, and every room looked at in Unity, day and night (2026-12-25).** All the gates and doors open the right way, and it draws nearly twice as fast as the street does. Nobody has walked it with the real controls, the sounds haven't been heard, and two real players haven't tried it. What came out different from the plan above:

- **Two cops.** One walks block A and looks in at the showers at the far end for 3 seconds, which is the moment to wait for. The other has the hall, the evidence room's door, and block B. The noise of the window brings the second one, for 4 seconds and not 7, and then they go straight to block B.
- **Both side doors can be picked,** not only the west one. From the west door to the evidence room is 74 m, all of it down Main Street, and next to nobody made it.
- **The mess hall's gates stand open,** and so do the library, the infirmary, the control room, the kitchen, the laundry, the staff room, and the holding cell, which has no gate in the model. Booking, visiting, the yard, and both north gates stay shut.
- **The evidence lockers are along the west wall** of their room. In Andy's plan they're right under the window.
- **They only come if they hear it.** When somebody's out, or lets somebody out, the nearest cop within 30 m goes after them, and nobody who's still inside is ever lost. The street's own rule, giving up on anybody 30 m off, left cops in here standing where they were: they were sent, gave up, and were sent again.
- **How hard it is,** beside the old station: alone, 56% from the worst cell and 100% from the best (54% and 97%). With a friend, 21% to 58% (32% to 51%), and in A1 and A7 it's 93% for somebody who waits for the showers. By the window, 140 of 200 (137).

### Tests

For any building (`BuildingTests`, new):

- `TheWallsAreAndys`: the file in `Rules` has exactly what the plan has. If Andy changes one, this fails until it's made again.
- `EveryRoomCanBeWalkedInto`: from the front door, for everybody, through doors that are open. For the jail, with every gate open.
- `NobodyGetsThroughAWall`: thousands of tries at walking through each wall, at walking and at running speed.
- `NothingBlocksADoor`: no furniture in a doorway, and room for a person beside all of it.
- `LookingAroundIsQuick`: 100,000 looks in under a second.
- `ASpotInsideGoesThereAndBack`: as along and left, for every square meter of both, and never 100 m from the road. **Rooms at the back are nearest a different street than rooms at the front,** so this is the one to watch.

City Hall (`CityHallTests`, new):

- `EverybodyInThereSeesEachOther`: two players on a real server, in the same room, then in rooms at opposite ends.
- `NobodyIsArrestedForLookingAround`: ten minutes in every room, clean. Then wanted, with a cop coming in after them.
- `ItsShutDoorsStayShut`: the vents, the bookcase, and the vault.

The jail (these are there now, and get moved over):

- `StationTests`: the bust, the cell, paying, waiting, and the way out. Add: 24 cells, with 30 people at once sharing out evenly.
- `EvidenceTests`: getting in by the window and the side door, and the cop coming to look.
- `EscapeTests`: every cell can be got out of, none for free, and each works as often as before to within five in a hundred.
- `JailbreakTests`: the same with a friend.
- `SomebodyInACellStaysInIt`: a database from today's server with people in all four cells, opened by the new one.
- `EveryGateHasItsOwnNumber`: opening one opens one.
- `TheOldCornerIsEmpty`: nothing solid, nobody on rounds, and nowhere to break in.

Run again: `StationTests`, `EvidenceTests`, `EscapeTests`, and `JailbreakTests` in one go together, then `StreetCopTests`, `CopSearchTests`, `ProwlerTests`, `TogetherTests`, `CrewJobTests`, and `LoadTests`.

### In the game

- Walk every room in both, looking for furniture in walls, dark rooms, and doors that lie.
- Get arrested, ride in, wait it out once, pay once, pick the lock once, and get caught at it once.
- With a second game on the test server: a jailbreak, raiding the evidence room, and meeting up in the rotunda.
- Measure all ten spots, and the worst room in each building.

**Done when** the tests pass, two games on a test server have been in both buildings together, and the framerate's no worse in them than on the street outside.

---

## How it goes out

- **Two updates.** Steps 1 and 2 are good on their own, and go out first. Steps 3 and 4 go out together, so nobody drives a kilometer to look at a lawn.
- **Unity is compiled once at the end of each step,** each time only after the user says so. Until then it's the type check, which takes seconds, and the tests.
- **Tests run by class as each piece is written.** The whole suite runs once, when it's released.
- **Nothing's committed, pushed, or released** until the user says so. One commit for each step, so any one of them can be undone.
- **If it goes wrong live:** houses are backed up before every update, and no lot ever changes, so going back to `before-map` loses nobody's house. A house somebody bought in the new square would still be there, since the old game adds that square by itself for whoever lives on it.

## What could go wrong

| Risk | How likely | What to do about it |
|---|---|---|
| Framerate | Likely | Measured at every step. If a step's over, it's fixed before the next one starts |
| Something still thinks the road's one line | Likely | The table in step 1, and chases on every street in the tests |
| The jail's too easy or too hard to get out of | Likely | Write down how it is today first, and match it |
| A bigger map feels empty | Maybe | Two squares hold as many people as there are, and what's new is mostly on the way to somewhere. Andy's bar and bowling alley can go on the empty blocks |
| People jumping about where two streets are as near as each other | Maybe | Tested in step 1, and looked at with two games in step 3 |
| Two sessions editing the same files | Happening now | Nothing in the game's folder is touched until the other one's done |

## Decided at the end

The user answered these on 2026-12-25.

1. **The back street stays,** with no fence along it.
2. **No cops wait inside City Hall.** One who's chasing somebody still follows them in.
3. **No play night before either update.** So what takes two people, like a jailbreak, gets tried with two games on a test server, and what that can't show is written on the play checklist.
4. **The new streets' names:** Red Tape Circle (around City Hall), Slammer Circle (around the jail), Perp Walk (from the new square to the jail), Bail Street (from the jail to City Hall), Filibuster Way (City Hall to Fence Post Road), Back Door Drive (the back street), and Shortcut Alley (through the park). The other new streets still need names in the same spirit.
