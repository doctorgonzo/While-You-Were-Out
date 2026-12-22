# Cops

**Status:** designed with the user, 2026-12-22. Steps 1 to 4, the quick fixes, the foot chase, the search, and watching and following, are built and tested, and nobody has played them yet. Nothing else is built. What's marked **decided** is the user's call. Everything else is a suggestion, and the numbers are guesses.

**The goal (decided):** you should be terrified of the cops. You should clench up when you see one on the street, even if you aren't doing anything wrong. They should turn up to a break-in much faster, and notice what's going on around them.

## Why they aren't scary now

Read out of the code on 2026-12-22, not measured in play.

1. **You can drive off in the middle of a chase.** Walking off the lot is blocked while they're chasing you, but driving off isn't (`BreakIn.TryDriveOff`). Touch the van with a cop an arm's length behind you, and you got away clean.
2. **They can't catch you.** You sprint at 6 m/s. They run at 5.8 at a break-in, and 5.5 on the street. Unless you're carrying something big (2.3), you can just keep running.
3. **They take ages.** 105 to 150 seconds on average for a house, 85 for a shop, and 55 for a bank. Casing adds up to 60 more.
4. **They tell you they're coming.** The siren starts 30 seconds out, every time. That isn't a threat, it's a timer to leave by.
5. **They're blind to clues.** They go from the middle of one room to the middle of the next and sweep a flashlight. Open doors, broken windows, missing things, and your van parked in front of their car mean nothing to them. A flashlight finds you at 10 m, even in broad daylight.
6. **They ignore you in the yard.** Until they've spotted you, anybody outside the house with empty hands is just somebody walking by, ski mask and all.
7. **They forget.** 35 seconds without seeing you, and they go back to the car. Nobody remembers you a minute later.
8. **On the street they're scenery.** They only react to graffiti, or to a break-in they can see. Nothing you wear, carry, or drive matters.
9. **There aren't many.** At most one patrol sets out every five minutes, for the whole town, and only 60% of the time.
10. **Getting caught is cheap.** $150, which is one day's pay, and your tools.

One thing is wrong the other way: a patrol that sees you at a break-in, and has no dog, ends the job in 0.3 seconds. There's no shout and no chase, so there's no time to be scared. It's just over.

## The idea

Being scared comes from three things: **they notice you, you can't be sure what they'll do, and getting caught hurts.** Speed alone would only make them annoying.

The rule that keeps it fair: **a cop always has a reason, and you can always see them getting interested.** Nobody gets busted out of nowhere.

## 1. On the street

**Decided:**

- **They never touch an innocent person.** They watch you and follow you, and that's all, until they see a crime. No stops, and no searches.
- **What's a crime on the street:** carrying big loot, or having a burglar tool in your hand. Graffiti and breaking in already are. A ski mask isn't, and neither is standing in somebody's yard.
- **There are more of them where the crime is.** Quiet streets have few. Streets that keep getting robbed fill up, so players make their own problem.
- **They're calm and cold.** They hardly raise their voices until they run. The politeness is what's scary.
- **Day and night are different.** By day they see further, but being out is normal. At night they see less, but anybody out walking looks suspicious. Every part of town gets the same cops.
- **With a bad record, a car sometimes parks across from your house** and watches. They never come in, and never take anything.

**Suggested:** a cop's interest in you goes up and down, and you read it off their body, not off a meter.

| Level | What you see |
|---|---|
| Passing | They walk on |
| Watching | The head turns and stays on you. A car slows down |
| Following | They leave their round. A flashlight on your back, or a car creeping along behind you. Maybe "Evening. Live around here?" as they go by |
| Chasing | They saw a crime |

- **Raises it:** a ski mask, being in a yard that isn't yours, hanging around or filming a house, crouching, running near them, being out late, being by a house that was just robbed, and a record.
- **Lowers it:** walking, distance, and getting out of sight.
- Being followed is the punishment. You can't pull a crowbar or start a job with one behind you, and shaking them off by running only makes it worse.
- After following somebody for a while and seeing nothing, they lose interest, and leave them alone for some time.

## 2. Who calls them, and how they come

**Decided:**

- **How they arrive depends on the call.** An alarm brings sirens. A 911 call, a cut wire, or a patrol comes in quiet. It can be learned.
- **Neighbors call too,** on any house, alarm or not. They can hear you, and they can see you: smashing things, or going out the front door in a mask or with a TV.
- **Neighbors don't see far.** Every house being a bit harder is fine. Mile-long cones of vision aren't.
- **60 to 80 seconds to a house,** once they've been called. Casing still buys time, about 20 seconds of it at most.
- **More cops for more burglars:** two for one burglar, and up to four for a full crew. They split up, so everybody has somebody to worry about.

**Suggested:**

- 45 seconds for a shop, and 30 for a bank. Sirens are heard for about the last 10 seconds, not 30.
- **The nearest real patrol goes.** With a car around the corner, it's there in 20 seconds. That makes the cop you saw on the way in matter.
- A neighbor's call is quiet, and slower than an alarm. You might see a light come on or a curtain move next door, and that's all the warning there is.
- Only the houses next door and straight across can see you, to about 15 m by day and less at night, and never through a fence or a wall. It takes them a few seconds to be sure.
- NPC houses can have somebody really home now, and awake or asleep (`Rules/Resident.cs`). Neighbors should go by that: an empty house next door sees nothing, and somebody asleep has to be woken up first. Residents already call 911, or run next door to have it called, and those calls come in quiet like any other.
- What a neighbor sees depends on the dark, the rain, and how long you're out there. Noise depends on how loud it was, how often, and the hour.

Things tied to the old times that have to be set again with them: the owner getting out and calling (50%), 15% for each extra burglar (a full crew would get about 40 to 55 seconds, and four cops), late police from snacks, and the server's own police speed setting.

## 3. At the house

**Decided:**

- **They're cautious around traps.** They spot them and set them off safely, which slows them down. The game isn't about leading cops into traps, so one never catches a cop.
- **The traps they set off rearm themselves as soon as they leave.** What a burglar tripped, cut, or broke stays that way until the owner fixes it, as now.
- **You can shove a cop** and knock them down for a couple of seconds. It's a serious crime: a bigger fine, a worse record, and more cops on the way.
- **One of a crew can draw them off,** so the rest get out with the loot. Making noise to distract them, and blocking doors to hold them up, aren't things to build for.

**Suggested:**

- **They read the scene.** An open door, a broken window, a light that's on, or a gap where the TV was tells them which way you went. A tidy burglar is harder to find.
- **They find the van.** One of them looks it over first, and stays near it.
- **They check where you'd hide:** behind doors, dark corners, and behind furniture, not just the middle of the room.
- **They work together.** One flushes you out, and the other waits at the way out.
- **They hear the house:** floorboards upstairs, and a dog barking at you.
- **They see further in the light,** and anybody in the yard of a house they were called to is a suspect.
- **They talk,** quietly. "Back door's open." "He's upstairs." It tells you what they know, which is scarier than silence and fairer too.
- The owner's log says which traps the police set off.
- A cop only leaves whoever they're after for somebody closer, louder, or carrying more, so drawing them off takes some nerve.

## 4. The chase

**Decided:**

- **On foot they're faster than you, and bad at corners.** They win any straight line. You get away by cutting corners, going through windows, shutting doors, and hiding in the dark. Dropping what you're carrying is a real choice.
- **The van isn't a safe spot.** Starting it takes a couple of seconds, and they can drag you out. If you make it, a police car chases you through the streets until you lose it.
- **You're caught in the van by being boxed in and dragged out.** You can still bail out and run for it, but everything in the van is lost.
- **Lose them and it's over.** Nobody watches for the van afterwards.

**Suggested:**

- A patrol that sees a break-in shouts, radios it in, and comes after you. That replaces the instant bust.
- About 6.6 m/s for them, next to your 6, with wide turns and a moment lost at every window and door.
- Losing them means breaking their line of sight and staying out of it while they search the area.
- The van does 10 m/s, and so should they, or a little more. You lose them at the bends, which the town has plenty of.
- No guns (decided earlier).

## 5. Afterwards

**Decided:**

- **The fine scales** with what you stole and how often you've been caught.
- **You get a record.** Cops get suspicious of you faster, and from further off. It fades while you stay clean, and a bust sends it right back up.
- $150, plus a quarter of what the haul was worth, then half as much again for each bust on your record. New players' first bust stays at $150.
- The record fades over about three days that you play. Days away don't count, or going offline would be the way to lie low.

**Suggested:** you still lose your tools. Shoving a cop adds $150, and counts as an extra bust on your record.

## Watch out for

- **People who only want to go shopping.** Interest needs a reason, and has to wear off.
- **Pushing crime onto somebody else's street.** If robbing a street fills it with cops, a player could do it to protect a neighbor's house or ruin a rival's plans. Probably fine, and maybe good.
- **Cops clearing traps for free** (settled): the traps rearm when they leave, and calling 911 with no crime going on gets you the fine. While they're still in there, so are they.
- **New players.** The first night should show a cop, and not ruin them.
- **Other players using cops as a weapon.** Fun up to a point. 911 already has a fine for misuse.
- **Neighbors make every house harder,** the easy ones included. New players start on those, so the first calls should be hard to set off.
- **Fair on a bad connection.** The server decides who's caught, so the reach and the warning have to allow for lag.

## How it'd be built

Patrols are worked out from the clock, so everybody sees the same ones without being told. A cop who reacts to somebody has to be run by the server. Graffiti chases already do that (`StreetChases`): the officer steps out of their round, the server moves them, and the round waits. Watching, following, and responding patrols can all grow out of it.

A suggested order, each one playable by itself:

1. **Quick fixes:** no driving off mid-chase until there's a car chase (a couple of seconds to start it, and they can drag you out), cops who can catch you, and the new times. Small, and it changes the feel right away. How it's written:
   - **The van** takes 2 seconds to start while the police are at the house, and 0.6 otherwise, as before. The server holds you to it (`BreakIn.VanTakes`).
   - **Cops run at 6.6 m/s,** at a house and on the street. They need about 0.7 seconds to get going, and a sharp corner or a door costs them that again, which is 3 to 6 meters (`Stride`, in `Police.cs`).
   - **Times:** 60 to 80 seconds for a house, about 45 for a shop, and about 30 for a bank. Sirens for the last 10. Casing is worth 2 seconds for each thing on film, up to 20.
   - **911 (decided):** 60% of the usual, up from 40%, so 36 to 48 seconds.
2. **The foot chase and the bust:** a shout and a chase in place of the instant bust, one kind of chase for the street and the house, the scaled fine, and the record. How it's written:
   - **A patrol that sees a break-in** stands for 0.6 seconds, or 1.1 to get out of a car, then runs. They're a third cop next to the two who get called (`BreakIn.Beat`, in `Responders.cs`), so they search, cuff, and lose people the same way.
   - **They radio it in,** and keep looking until the car gets there. If everybody loses you, they walk back and carry on with their round.
   - **Only one patrol chases at a time.** One with a dog still sends the dog first.
   - **A cop who's running after you outdoors** can see you to 24 m, dark or not. It was 10 to 14, so they'd have lost you right away.
   - **The fine** (`Shop.BustFine`) counts what's on you, and what's in the van unless it's the crew's, which they keep. Your own things don't count.
   - **The record** counts for a third less each day you play. A new bust starts the three days over with the old ones still on it. After three clean days it's empty.
   - **The shout** is a line on the screen and a police radio, until there are voices.
3. **The search:** clues, the van, hiding places, daylight, setting off traps, shoving, and more than two cops. How it's written (`CopSearch.cs`, and `Responders.cs` for moving about):
   - **Clues** are an open door, a broken window, a hole in a wall, something bigger than a watch gone, or something left on. One of them has to see it, from 9 m at most. Each makes the rooms next to it look 6 m nearer, up to three clues, so those get searched first.
   - **Hiding places:** after the middle of a room they look in one or two corners, or spots they can't see from there, picked by luck. Crouched in the dark at a random spot along a wall, you're caught about 65% of the time: always in the two-room rental, and about 1 time in 5 in the biggest house. That was measured with nobody moving and no dog.
   - **They leave** 35 seconds after they last saw anybody, once every room's been looked in, or after 75 seconds whatever happens.
   - **Sight:** 2 m if you're hidden, 10 in the dark, 16 in a lit room, and 24 outdoors by day. Anybody in the yard is a suspect. On the sidewalk with nothing in your hands, you're nobody.
   - **Noise:** footsteps, or the dog going off at somebody, are worth leaving a room for, at most every 6 seconds each.
   - **The van:** the second cop looks it over first. With three or more, the third stays by it.
   - **Traps:** 1.5 seconds to make one safe, or 0.5 in a chase. Nothing it's wired to goes off. It's in the owner's log, and it's ready again when they've gone.
   - **How many:** two for one burglar, three for two, and four for three or more. The second car's 2 seconds behind the first.
   - **Who they're after:** each cop has their own pick from the threat table, where they used to share one. A crew gets two on each at most. A cop only drops somebody for another they can see who's well above them on the table.
   - **The cuffs take 0.7 seconds** once there's a hand on you. That's the moment to shove.
   - **Shoving** puts one down for 2 seconds, at most every 6. It's $150 more, counts as two busts, and brings two more cops in 20 seconds, once, up to four.
   - **What they say** is a line on the screen if you're within 12 m, until there are voices.
   - **Not yet:** one flushing you out while another waits at the way out, beyond the one who covers the back door.
4. **Watching and following** on the street, and the new crimes. How it's written (`Suspicion.cs`, `StreetChases.cs`, and `Server/Walls.cs`):
   - **Reasons:** a yard that isn't yours (0.4), and 0.35 each for crouching, filming a house, hanging around one for 25 seconds, being out from 10 PM to 5 AM, and a house robbed in the last 10 minutes. Running near them is 0.2, or 0.45 once they're looking at you. Your own place, your crew's, and shops don't count.
   - **Levels:** 0.3 gets a look, and 0.7 gets you followed. So one reason is a look, and two are a tail. It takes about 2 seconds to be watched and 5 to be followed, and it wears off in about the time it takes to walk away.
   - **The record** adds up to 0.34 by itself, so a bad one gets you watched for nothing, but never followed. They also see up to half as far again, and make up their minds up to half as fast again.
   - **Watching:** the head turns, and they slow down, a car to half speed.
   - **Following:** 7 to 9 meters behind on foot, and 9 to 13 in a car. Running keeps it going. They give up after 40 seconds of nothing, 6 seconds out of sight, or 35 meters, and nobody follows that person again for 2 minutes. Only one follows somebody at a time.
   - **The server says no** to starting a job with one behind you. Walking into an open shop is fine.
   - **The car across from your house** comes with two busts or more on your record, while you're playing: 8 minutes at a time, in 40% of every 25. It's unmarked, everybody sees it, and it stays put unless it sees a crime, somebody else's included.
   - **Tools:** a saw, cutters, picks, sledgehammer, or torch in hand outdoors is a crime anywhere they can see you. Big loot already was.
   - **"Evening. Live around here?"** is a line on the screen, until there are voices.
   - **Not yet:** the crowbar only counts while it's swinging, since it's always in your hand on a job and can't be put away. A ski mask doesn't count, since nobody's shown wearing one until a job starts. Nobody's suspicious of a van, and once you're on a job, cops going by only care about crimes.
5. **Who comes, and how:** neighbors, quiet arrivals, real patrols answering, and more cops where the crime is. How it's written (`Neighbors.cs`, `Dispatch.cs`, `Patrols.cs`, and `Server/Trouble.cs`):
   - **Which neighbors:** next door on the same block, and straight across. Only houses that aren't a player's, a shop, or a hideout, and only with somebody home. Shops being robbed have no neighbors.
   - **Hearing:** breaking glass carries about 30 m through their walls, half that in heavy rain. Prying and creeping don't carry that far. Awake at night it takes two smashes, asleep it takes three, and by day it takes four. It wears off, about one smash a minute.
   - **Seeing:** 26 m from straight across, which is as far as the front door, and 18 m from next door. The 15 m suggested above stopped at the van. In the dark it's 8 m, so only a flashlight or the porch light gives you away. The van, fences, and walls hide you. They see nothing indoors or round the back.
   - **What they'd report:** anything a cop would come running for, and a ski mask within 3 m of the front door. It takes 3 seconds to be sure.
   - **When they look:** for 25 seconds after a noise, and for 6 seconds in a quarter of every 20 when nothing's happened.
   - **Calling:** 8 seconds to get through, and then the police take a quarter longer than for an alarm.
   - **The warning** is a light in their front window, with them standing in it. By day it's only them. Everybody on the street sees it.
   - **Quiet:** 911 from anybody, a clerk, a cop on the radio, and a cut line. If an alarm's going too, they come with sirens.
   - **The nearest patrol car** turns around 8 seconds after the call, and drives in at 11 m/s from wherever it was. It only goes if it beats the station. Only marked cars do it, and it doesn't go back to its round.
   - **Where the crime is:** a break-in counts if something was taken or the police were called, once per house every 10 minutes, for 6 hours. Two on a street sends more cars, four sends more, and seven is the most. Each drives in, sits at the curb for 1 to 2.5 minutes, and drives on. Cops on foot stop there more too. It's settled every 15 minutes, so everybody's game has the same cops.
   - **Measured:** over 12 hours, a quiet street gets a police car for 15 minutes, one with a little crime for 88, and the worst for 214. Other streets go up to 42, since the cars drive through them.
   - **Not yet:** a curtain that moves, and any sound from next door.
6. **The car chase.** The biggest piece by far, since nothing drove after anybody before, and it has to work for everybody else on the street too. How it's written (`CarChase.cs`, `ShortWay.cs`, `Getaway.cs`, `Server/Pursuits.cs`, and `Play/Pursuers.cs`):
   - **When it starts:** you drive off, and one of them is chasing you or within 18 m of the van. If they're all somewhere deep in the house and don't know you're there, it's a clean getaway. There's no fade and no score screen: you're at the wheel.
   - **Who comes:** the car that was parked out front, once somebody's run back to it (1 to 7 seconds). If the only cop there was on foot, or your crew's still inside, it's another car.
   - **How they drive:** 10.9 m/s to your 10, down to 5 in a bend, and 12.8 for a burst once they're within 9 m. They take the shortest way, over the spots where the road crosses itself.
   - **The second car** comes 10 seconds in: the nearest patrol car, or one from the station that turns up where nobody's looking. It comes from in front and stops across the road for up to 7 seconds. There's room to squeeze by at either end. Three or more people in the van get a third car.
   - **Losing them:** 3.5 seconds out of everybody's sight. They see 85 m along the road by day and 60 m at night, but not around a bend. They keep going the way you were headed, and guess. "Out of sight" is on the screen while it's working.
   - **Boxed in:** nearly stopped for a second with one of them within 8 m. A cop gets out, runs to your door, and pulls for 1.5 seconds. Drive off before that and they have to run back to their car.
   - **Bailing out:** they get everything in the van once they reach it, and come after you on foot. Lose them first, and it's still yours. Going indoors saves you, but not the van.
   - **What it costs:** everything in the van, the job's cash, your tools, and the usual fine for all of it. Everybody still in the van gets busted, and they share the haul for the fine. The job stops counting as one you got away with.
   - **Turning the game off** counts as being caught, after 10 seconds. You can't unload or start a job while they're after you.
   - **Measured,** with a made-up driver in the game's own van from 22 starts: driven well, it got away 13 times. Driven a bit slowly or wide, it never did. That driver never turns around or turns off at a crossing, which you can.
   - **Not yet:** nobody's played it. There's no chase offline or on the first night. The cars drive through parked vans if they have to turn around next to one. There's no skidding, and their engine is the van's. What the police take from the van doesn't go back to whoever it was stolen from.
7. **Cutting the alarm wire.** It's a gamble, and it gets their attention. How it's written is in [plan-phones.md](plan-phones.md#cutting-the-alarm).

**What we already have:** police cars, unmarked cars, a wagon, dogs, cuffs, barricades, flashlights, radio chatter, sirens, chase music, and animations for "freeze," the radio, and the flashlight. There are tactical officer skins that nothing uses.

**What we'd need:** cops' voices, calm ones, which matter most. A head that turns to follow you, dragging somebody out of a van, disarming a trap, tires and an engine for a chase, and a neighbor's light or curtain.

## Open questions

None right now. Anything new goes here for the user to decide.
