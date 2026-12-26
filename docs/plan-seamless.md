# Plan: one seamless world

**Status:** written 2026-12-25, from reading the code of 0.10.2. The user decided everything in it the same day. Step 1 is being built.

**The goal:** no copies and no cuts. Every building is one place that everybody in it shares. Going in or out never swaps anything you can notice, and nobody ever blinks out of sight.

This finishes [plan-shared-world.md](plan-shared-world.md), which made each break-in one shared house on the server.

## What's seamless already

- **Break-ins.** Up to four burglars, the owner, the residents, the dog, and the police are in one house, and the server runs it. It carries on after the burglars leave.
- **City Hall and the jail.** They stand in the street, and you walk in as you are. So the outdoor player can already handle being indoors.
- **Walking in and out of a house.** There's no black screen. The new house is built out of sight while you're at the door.
- **Seeing people.** Anybody in a shop or a house is drawn where they really are, from outside and in.

## The seams that are left

| Seam | What happens now | Step |
|---|---|---|
| A shop being robbed | Shoppers are put out on the doorstep, and it's shut until it's over | 1 |
| Two people in one shop | They see each other, but each has their own doors, lights, and clerk | 1 |
| Your own shop | Nobody can rob it while you're in there | 1 |
| A crewmate's house | Visitors are put out on the porch when somebody breaks in | 1 |
| Storage | Your unit is a room 40 m under the yard, and you disappear when you go in | 2 |
| You | One player outdoors and another indoors, swapped at the door | 3 |
| The street | All of it moves and turns, so that the house you're in is at the center of the world | 3 |
| The end of a job | Fade to black, a results screen, and then you're standing somewhere else | 4 |
| The builder and tapes | The street is thrown away and built again afterward, behind a loading screen | 5 |

## What stays separate, on purpose

- **The first-night job, test runs, and tapes.** A stranger wandering into a lesson or a recording makes no sense.
- **The builder.** You're drawing a plan, and it isn't real until it's proved. Everybody else sees you standing in your house, as they do now.
- **What's inside somebody else's house.** Your game isn't sent it until you go in. If it were, anybody could read every trap from the sidewalk. The swap stays, but you shouldn't be able to notice it.

## Rules for every step

- **Server and game go out together.** Old versions are refused already, so there's never a mix.
- **Each step can be released on its own.** Step 3 has its own branch until it's been played.
- **Old tapes still play.** Anything new in a house gets its number after everything that's there now, the way the extra burglars did.
- **Measure before and after.** Frame times walking into the biggest house, a shop, and home, in the real build. No step makes the slowest frame worse.
- **`TogetherTests` grows with every step.** It's the one that says nobody vanishes.

---

## Step 1: Shops are one place

**The idea:** the rules already have what this needs. In an open shop, `BreakIn.IsOnlyShopping` is somebody who hasn't done anything wrong, and the clerk leaves them alone. So a shopper stops being a separate visit with a private copy, and becomes one more person in the shop the server is running.

**On the server**
1. The first person into a shop starts it running, and everybody after them joins it. It stops when it's empty and quiet, the same as a break-in.
2. Everybody comes in as a customer. Their first crime makes them a burglar, and that's when their tape, their tools, and the 911 clock start counting. Someone who only shops leaves no tape, no news, and no bounty.
3. **Room for more people.** There are four places now, for burglars. Customers get 12 of their own, so a busy shop never keeps a burglar out, or the other way around. The four-burglar limit stays.
4. `ShutNow` goes away. A shop is shut only when its hours say so. Police tape never kept shoppers out, and still doesn't.
5. Doors, lights, and what's off the shelves come from the shop itself, so everybody sees the same.

**When it's robbed with customers inside**
- Nobody's put out. They see it happen, and can walk out.
- The clerk stops serving. The counter says so, and nobody loses money for a sale that didn't finish.
- The police ignore anybody who hasn't done anything.
- A customer who picks something up and leaves has stolen it, like anybody else.

**Your own shop, and crewmates' houses**
- Being in your own shop no longer protects it. You're in it with them, the way an owner is at home.
- Crewmates who are visiting stay when somebody breaks in. They can't take anything, and `GuestsWait` still keeps them from robbing it.

**Where:** `Server/Robberies.cs` (`Rob`, `JoinIn`, `LookInShop`, `WorkOut`), `Server/Guests.cs`, `Server/Shops.cs`, `Rules/BreakIn.cs`, `Rules/Clerk.cs`, `Rules/Referee.cs`, `Play/Prototype.cs` (`BeginShopping`, `RunShopping`, `BeginMinding`, `BeginVisiting`), `Play/Company.cs`.

**Tests**
- `TwoShoppersShareOneShop`: one opens a door and turns off a light, and the other's game hears both.
- `AShopStaysOpenWhileItsRobbed`: a shopper is inside, a burglar robs it, and the shopper's still in there. Another one can walk in.
- `OnlyShoppingLeavesNothingBehind`: in, buy, and out. No tape, no news, no bounty, and nothing off the belt.
- `AShoppersFirstCrimeMakesThemABurglar`: and the tape has them from then on.
- `ThePoliceLeaveCustomersAlone`: with a burglar in the same room.
- `ASaleDuringARobberyTakesNoMoney`.
- `CustomersDontTakeBurglarsPlaces`: 12 customers and 4 burglars fit, and the fifth burglar's told why not.
- `OldTapesStillPlay`: tapes made by 0.10.2 read the same.
- `EveryKindOfShopCanBeSharedAndRobbed`: all 19 kinds. This is where the "empty" register bug hid.
- `AVisitorIsStillThereWhenSomebodyBreaksIn`.

**Play it:** two people in Moonlight Diner, and one of them robs it.

---

## Step 2: Storage units are really there

**Decided:** everybody gets a unit of their own, and it's always the same one. Every square has one storage lot with 8 units, like the one there is now.

**The idea:** the room goes behind the door, at ground level, and the door is yours for good.
1. The new square gets a storage lot too, in the same spot by its first crossing. It's clear of roads and houses there.
2. The server gives each player a unit: a free one in their own square, or else in the nearest square that has one. It's written down, so it never changes when somebody else comes or goes. Deleting an account frees it.
3. Your number's over your door. The map and the compass point to your lot, not just the nearest one.
4. The door rolls up and you walk in. No teleport and no flash. People nearby see you, and see in while it's up.
5. Nobody else can go in or take anything. Storage stays the safe place.

**It grows upward.** A square has 24 homes, and 8 units isn't enough for a full one. There are always two squares, so the ground floors hold 16 players. The live server had 12 accounts on 2026-12-25.
- A lot starts with one floor. When every unit in town is taken, the lot in the next player's square gets a second floor of 8, and later a third. Three floors is 24, exactly one for every home.
- The upper floors have an outside stair and a walkway along the doors.
- A floor that's been added stays, even if people leave, so nobody's unit goes away.
- It's only ever added when somebody signs up, and not while anybody's standing at the lot.

**What it costs:** a little more for the server to send, since people nearby need to know what's on your shelves. It only sends the 40 best things, when the door goes up and when they change.

**What else thinks there's only one storage lot:** graffiti, parking, car chases, fences and walls on the server, the map, and the payphone there.

**Where:** `Rules/StorageLot.cs`, `Rules/Parking.cs`, `Rules/Graffiti.cs`, `Rules/CarChase.cs`, `Rules/Road.cs`, `Play/StorageYard.cs`, `Play/Neighborhood.cs`, `Play/CrewFinder.cs`, `Play/StreetPlayer.cs` (`GoInUnit`, `LookAround`, `InUnit`), `Server/Walkers.cs`, `Server/Walls.cs`, `Server/Money.cs` (`IsAtStorage`).

**Tests**
- `EverybodyHasTheirOwnUnit`: 16 players, 16 different doors.
- `YourUnitNeverChanges`: after a restart, after somebody else leaves, and after a new square's added.
- `ADeletedAccountsUnitIsFree`.
- `TheSeventeenthPlayerGetsASecondFloor`: and the 49th gets a third square's lot, since that's when there is one.
- `EveryDoorUpstairsCanBeWalkedTo`: by the stairs, carrying a TV.
- `EverySquareHasAStorageLot`: 8 doors, and clear of the road, houses, and where vans park.
- `NobodyVanishesInTheirUnit`: somebody outside sees them inside, where they are.
- `NobodyElseCanGoIn`: the server puts them back outside.
- `EverythingStoredIsStillThere`: for a copy of the real accounts, before and after.
- `PaintStaysOnTheOldLot`: graffiti that's on the storage lot now is still where it was.

---

## Step 3: One of you

The functions, files, and order are in [plan-one-body.md](plan-one-body.md).

This is the big one. `StreetPlayer` and `RobberPlayer` are both about 1,700 lines, and each has its own eyes, body, hands, and prompts. It's done in four parts, and the game works after each one.

**3a. The street stays still.** Today the indoor code treats "where it is in the house" and "where it is in the world" as the same thing, which is why the whole street moves.
- Add one small type, `HouseFrame`, that turns a spot in a house into a spot in the world and back.
- Use it everywhere the two get mixed: mostly `HouseView` (about 70 places) and `RobberPlayer` (about 30), then the dog, the police car, and the sounds.
- `Neighborhood.Center` goes away.
- The server doesn't change. It keeps getting spots in the house's own terms.

**3a is written** (2026-12-25, branch `still-street`). It compiles, and `ASpotComesBackTheSame` and `TheServerHearsTheSameRobbery` pass. `TheStreetNeverMoves` is written, but nothing has run in Unity yet. No lot is at an angle: every house faces one of four ways, and the bends have none. At the farthest lot of the biggest town there can be, a spot comes back within half a millimeter. How long the slowest frame at a door takes still has to be measured in Unity on main, before this is merged, for step 3d.

**3b. One body.** Eyes, walking, hands, the flashlight, and being hurt move to one `You` that's made once when the street opens. What you can do outdoors and indoors become two parts that plug into it.

**3c. Doors are only doors.** Crossing one changes which part is in charge. Nothing is destroyed or made. What's in your hands, how you're moving, which way you're looking, and your phone call all carry over.

**3d. The house catches up without showing.** Asking the server starts when you reach for the handle, and the door opens when the house is ready. If it takes over half a second, the handle sticks a little, and you never stop being able to move.

**The risks**
- **Everything indoors is touched.** Doors, traps, climbing, carrying, and hiding all need checking again.
- **Far from the center,** positions are less exact, which can make hands and tools shake. The outdoor player lives with it already. It gets measured at the last lot on the street.
- **Houses at an angle.** Indoors, everything is lined up with the world today. After 3a, a house at a bend isn't. Anything that quietly counted on it will break there first.

**Tests**
- `ASpotComesBackTheSame`: into a house's terms and out again, for every lot in town, within a millimeter.
- `TheServerHearsTheSameRobbery`: a recorded robbery at a straight lot and at the most crooked one tells the server the same thing.
- `TheStreetNeverMoves`: in Unity. In and out of a house, a shop, and home, and the street hasn't moved.
- `YouAreTheSameYou`: in Unity. The same body and eyes before and after a door, with the light on, mid-step.
- `ARunningJumpClearsOneTile` and the other `PlayTests` that exist now, run at a crooked lot too.
- `GoingInNeverTakesTooLong`: the slowest frame at a door, against the number from before.

**Play it:** a whole evening of ordinary robbing on the branch before it's merged.

---

## Step 4: Jobs end where you're standing

Walking off the lot already works this way: no fade and no screen, only a line that says what you got. The rest should match.

1. **Driving off.** You get in and drive. The job's over once you're away from the lot, and the haul is a line on the screen, with the music. The big results screen goes.
   - **The server's half is written** (2026-12-25), and switched off: `--driveAway true` turns it on. The game's half is written too, and does it the old way with a server that has it off. It hasn't been in Unity yet. `Rules/DriveAway.cs` has the rules, `Rules/RefereeVan.cs` says what the game sends and hears, and `Server/DrivingAway.cs` has the rest.
   - The van starts where it's parked, and it's over once all four corners are past the side of the lot, either way.
   - Getting out before that, the job's still on. The van stays where it was left.
   - The police can pull somebody out of it while it's slower than they run. A cop who gets within 5 m and looks knows whoever's in it, even if they'd have passed for somebody walking by.
   - In a crew, only the leader drives. The rest get in one of the other seats, and whoever's in it gets away with it. Anybody still in the house carries on.
   - Everybody on the street sees it go. Where it is comes from the job, and never from what the game says about the street.
   - The game's told `drives` when a job starts, so it knows which way to do it. "drive" is refused then, and "walk" still works.
   - In the game, `Play/VanOnJob.cs` decides which van is drawn (the house's while it's parked, the street's while somebody drives), `Play/Cab.cs` is the view and the sounds in one, and it's the same `Cab` before and after the job ends. `Rules/VanSteps.cs` is what the driver's game reports.
   - The dark screen goes for getaways and arrests online, for jobs that work this way. The first night, dying, and offline arrests keep theirs.
   - In Unity on a test server (2026-12-26), it kept rolling with 0, 90, and 250 ms of lag each way.
   - Before it's turned on: `Bots/Bot.cs` still leaves with "drive".
2. **Arrested.** The cuffs go on, the cop walks you to the car, and you ride to the jail in the back. You see it, and so does everybody else. **There's no skipping it, ever.**
   - Both halves are written (2026-12-25), and switched off: `--jailRide true` turns it on. Two real arrests on a test server went all the way to the cell in Unity (2026-12-26), one inside and one in the yard. It hasn't been played by two people.
   - With driving off on too, there's no dark screen in between. You stay where you were cuffed, looking around, until the server says which car. The house you're in keeps its insides until you're out of it.
   - From the car, a cop walks you to your cell, and back to the front door when you're let go: 3 meters a second, with no blink. Both halves are written (2026-12-26), and switched off: `--jailWalk true` turns it on. It's been seen in Unity on a test server. `Rules/JailWalk.cs` works the whole walk out before they set off, `Server/JailWalks.cs` has the server's half, and `Play/JailEscorts.cs` draws the cops.
   - Your time runs on the way in, but there's always at least 5 seconds left when you get there. Quitting on the way in puts you in the cell. Quitting on the way out, you're out.
   - The gates open for the two of you, and stay solid for everybody else.
   - An escapee who's caught further than 40 m from the jail gets the ride back too, over what they'd owe anyway. Whoever was chased down by a police car leaves in that one.
3. **Dying.** Your eyes close, and you wake up where you do now. This is the one fade that stays, because you're unconscious. Your body stays where it fell until you wake up, so nobody sees it vanish.
   - **The server's half is written** (2026-12-25), and switched off: `--bodiesStay true` turns it on. It's all in `Server/Bodies.cs`. The game's half is `Play/Bodies.cs`. It's been seen in Unity, but not with two real players.
   - Everybody near enough to see is told, and everybody in the same house. `bodies` in what `/street/here` answers has who it is, the lot and one more (`job`), where on the street, which way they faced, what they had on, and how many seconds ago it was (`so`).
   - They're awake once their game says they're anywhere but on a job. A crew's 20 second wait is spent lying there.
   - If they quit instead, it's cleared a minute after their game was last heard from.
   - Giving up isn't dying, so that leaves nobody lying there.
4. **One house to the next.** Go straight from one yard into the one next door. The first job ends and the second begins, with nothing in between.

**Where:** `Play/Prototype.cs` (`EndRobbery`, the end screen, `DrivesOn`), `Rules/BreakIn.cs` (`TryDriveOff`), `Server/Robberies.cs` (`WorkOut`), `Play/LockedUp.cs`, `Rules/CarChase.cs`.

**Check with the jail escape work first.** It's changing the jail at the same time.

**Tests**
- `DrivingOffEndsItPastTheLot`: not when the engine starts, and the haul's the same as before.
- `StoppingAtTheCurbIsntGettingAway`: get in, get out, and the job's still on.
- `ThePoliceCanStillCatchYouPullingAway`.
- `AnArrestIsSeenAllTheWayToTheJail`: somebody on the street has them the whole time.
- `ThereIsNoWayOutOfTheRide`: quitting and coming back puts you in the car or in the cell, never free.
- `EveryArrestGetsToTheJail`: from every lot in town, and never stuck in traffic. With no way to skip it, a stuck car would be a trap.
- `ABodyStaysUntilTheyWakeUp`.
- `NextDoorIsASecondJob`: two tapes, two owners told, and nothing stolen counted twice.
- `LosingTheConnectionInTheVan`: the same result as losing it today.

### Turning it on, and off again

There are four switches, all off until they're turned on: `driveAway`, `jailRide`, `jailWalk`, and `bodiesStay`. The live server has had all four on since 2026-12-26, with 0.11.0. Any mix of them works, so they can go on one at a time (`Tests/SwitchTests.cs`).

1. **Release first.** A 0.10.2 game can't drive away once `driveAway` is on, because the server won't take its old message. It can still leave on foot. After a release the server only lets in the new version, so nobody can be on the old one by the time a switch is on.
2. On the rented machine, add the ones you want to `/etc/wywo/server.json`, beside what's in there already:
   ```json
   "driveAway": true, "jailRide": true, "jailWalk": true, "bodiesStay": true
   ```
   It's edited by hand. No script here touches that file, so a release leaves it alone.
3. Restart it from home with `Server\cloud.ps1 -Restart`, which warns players first. They're only read as the server starts, so nothing changes until then.

To turn one off, set it to `false` and restart again. In a hurry, `Server\cloud.ps1 -Restart -Now` skips the warning.

What a restart does to somebody in the middle of it, whichever way the switch went:
- **In the police car, or being walked in:** they're in their cell.
- **Being walked out:** they're out, and they don't pay twice.
- **At the wheel on the way off the lot:** the job's called off, the same as with any restart. What they brought and what the owner had is all still there.
- **Lying dead:** they get up.

---

## Step 5: The street's always there

1. The street is built once, when you sign in, and stays until you quit.
2. The builder and the tapes open on top of it. It's hidden and stops doing work, but it isn't thrown away.
3. Coming back shows it again and catches up with what changed. Your house gets swapped the way a neighbor's is now.
4. **Signing in** keeps its loading screen. So does losing the server.

Written on 2026-12-26. Its five in-game tests have passed in Unity, all offline: 414 ms back outside from the builder, and 2840 MB after one trip against 2842 MB after ten more. Nobody's played it yet.
- Your own house is put up again every time, and only what changed on the rest. If you've moved, or the street's got longer, it's built from scratch.
- Whatever the server needs asking takes as long as it takes, so it's black till then. It only says what it's waiting for after a second.
- The first night's street is only for the lesson, so it's still thrown away.

**What it costs:** memory, since the street and the builder are both loaded. It gets measured on the laptop first. If it's too much, only the houses near yours stay.

**Where:** `Play/Prototype.cs` (`GoOutside`, `OpenStreet`, `ClearAway`, `OpenBuilder`, `ProveOnline`, `PlayTape`), `Play/Neighborhood.cs`.

**Tests**
- `TheSameStreetAfterTheBuilder`: in Unity. Out of the builder and out of a tape, and it's the same street.
- `NothingRunsWhileItsHidden`: no sounds, no cars moving, and nothing drawn.
- `WhatChangedWhileYouWereBuilding`: a neighbor's new house and a smashed window are there when you come back.
- `BackOutsideInUnderASecond`: from the builder to walking.
- `TenTripsDontGrow`: in and out ten times, and memory's back where it was.

---

## The order

**1, 2, 3, 4, 5.** Shops and storage come first because they don't depend on the big rework, and they're the two places people really vanish or get thrown out. Leaving a job and the loading screens come after it, or they'd be built twice.

A release after step 1, one after step 2, and then one for each of the rest.

## Decided (2026-12-25)

1. **Customers can't get hurt in a robbery.** Traps and burglars can't touch somebody who's only shopping.
2. **Being in your own shop doesn't protect it.**
3. **A storage unit for each player,** and one lot of 8 units in every square.
4. **The results screen goes.** The haul is a line, with the music. The first night keeps its screen, since it's a lesson.
5. **An arrest is a real ride to the jail, and it can never be skipped.**
6. **Storage lots grow upward,** to three floors of 8, when they're needed.

## Nothing vanishes: vans and quitting (decided 2026-12-26)

**A van only moves by itself when no player can see where it is or where it's going.** If somebody's always watching, it just stays, and nothing depends on it having moved.
- A van that's in a job's spot stays there, and the burglar parks beside it.
- Whoever's driving when they join a crew keeps driving. A parked van goes home once nobody's looking.
- When a crew changes leaders, the two vans change owners where they stand, so the loot stays in the crew's. Each keeps the paint it had until nobody can see it. The new leader is always near the van they're driving, so that can be a while.

**Somebody who quits in front of people stands there for a minute,** in case they come back. Then they get in their van from whichever side's clear and drive off, or walk if it's over 30 m away, can't drive off, or belongs to a crew, until nobody can see them. If nobody can see them to begin with, they're gone after 5 seconds.
- You can walk right through them, and park where they are. They're no witness, and they don't hold a place on the server.
- Whoever the police are after stays, gets arrested, and is seen taken away. Quitting in the back of the police car leaves them in it.
- Still true: somebody inside a building stays until nobody's within 40 m, and a dead player's body goes a minute after they quit.
