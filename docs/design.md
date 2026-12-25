# Design

## Decided

- Always-online, persistent world.
- Unity 6.7, in 3D.
- You build a house, fill it with your stuff, and set up traps and security systems.
- Other players do the same, and break into each other's houses to steal.
- You can watch break-ins through your security system.
- The Castle Doctrine is the main inspiration. The move to 3D is the main difference.
- Break-ins happen in real time, not in steps, and are played in first person.
- Houses are built on a grid of 1 x 1 unit tiles. Pieces have centered pivots.
- Walls sit on the lines between tiles, not inside tiles.
- Houses can have several floors. Towers are possible.
- Lots start at 16 x 16 tiles, with five stories at most. Both can grow later.
- Players can jump.
- Loot is physical. Your stuff sits around the house, and burglars have to carry it out.
- Dying on a job costs you what you were carrying, tools and loot both. Your van is impounded with whatever
  is in it, and the stolen goods go back to the owner. You pay a flat impound fee to get the van back,
  and a hospital fee of 10% of the cash you have. Your house survives.
- If you can't afford the impound fee, you owe it, and pay it back with interest.
- Quitting in the middle of a job is the same as dying.
- Cash is in your vault, where it can be stolen, or in the bank, where it can't. Moving it to the bank costs a fee.
- Everyone starts with an empty lot and the same cash.
- If you're broke, there's a small daily paycheck, and dull little jobs that pay: typing, making change, filing.
  Annoying and stupid, but easy, and they get your money back.
- Stolen goods go to your own storage unit, which is a real place on the street that you drive to. You sell them from
  there, over the phone. Other people can see you go in.
- Your tools live there too. Before a job, you pick what goes on your belt. What stays on the bench is safe, and
  what's on the belt goes to the homeowner if you die. The crowbar is free and always with you.
- Robbing your own second account doesn't pay. For a new player's first three days, their starting cash and everything they buy is insured: a
  burglar gets nothing for it, and the owner gets it back. What they've earned or stolen is fair game. Somebody who waits it out can still do it.
- Tapes show only what your cameras saw. Two things make sure you always learn something:
  - Every house has one free camera on the front door that can't be smashed.
  - The alarm panel keeps a plain log of what happened and when, such as "2:14 AM, pit triggered".
- The server always keeps a complete recording of every break-in, whatever the cameras saw. Players
  never see it. It is there to catch cheaters and settle disputes.
- A house can be robbed whether or not its owner is home (0.8.0). Until then, being home protected it.
  - Nothing tells the owner there's somebody in there. They find out from what they see and hear.
  - If you come back during a break-in, you walk in on it. You can call 911 from a phone
    in your house, and there's a fine if nobody's robbing it ([the plan for phones](plan-phones.md)).
    [Question 7](#7-what-can-you-do-when-you-come-home-mid-robbery) has the details.
- An alarm panel calls the police when it trips, unless the burglar cuts the power in time, cuts its wire outside, or never sets it off. Cutting
  the wire is a gamble: half the time it brings the police quietly, and a monitored alarm always does ([the details](plan-phones.md)). When
  they arrive, two to four officers get out and search the house, more of them for a bigger crew. A cop going by who sees it radios it in and gives chase.
  Whoever they catch is busted: they lose their belt and the loot, and pay a fine that grows with the haul and their record ([the plan for cops](plan-cops.md)).
  After an alarm, everyone hears the sirens near the end, but only someone who cased the house sees a countdown.
- Casing a house buys time. Each new thing photographed from outside adds some, up to a limit.
- Out on the street you can see the other players and their vans, but nothing says who anyone is. The
  tapes don't say either.
- Other players can case your house, even while you are in it. They can walk around outside, look and
  take photos through the windows, and fly a drone. They can't come in. The owner can see them doing it.
- Drones are a luxury. They're very expensive, and not everyone has one.
- Before a house goes live, its owner has to get within reach of the vault and every valuable, then get
  back out alive, in a single run without tools.
- Floors can't hang in the air. Every floor has to connect to something held up by walls. There are no
  real structural physics.
- A pit on the ground floor kills. A pit upstairs drops you into the room below, alive.
- The look: low-poly 3D, chunky, slightly exaggerated early-'90s suburbia.
- Everyone on a server lives in one real neighborhood. You walk around it in first person, and the other
  players' houses are right there. You can walk up to any of them unless something like a fence is in the
  way. There is no list of houses to pick from.
- A robbery starts when you walk up to a door and open it, with your van parked within 5 m of the lot (0.8.10). Without the van there, you can only
  look around. A crewmate can walk in on a job that's already going.
- It's one shared world (0.8.0). Every building is one real place, and stays how the last person left it. [The plan](plan-shared-world.md)
- Up to four people can be a crew. They share a van and a house, and split the money evenly. [The rules](plan-crews.md)
- Graffiti: any wall outside, whoever's it is, and inside on a job. One can does one piece.
  - It stays on a player's place until they scrub it off by hand, for free. On places nobody lives, it lasts a day.
  - It cuts what the owner's paid for nice things, and cuts more the richer they are.
  - Neighbors who are home call the police about noise, or what they see out front. The police come quietly for a call, and with sirens for an alarm.
  - Streets that keep getting robbed get more police. [plan-cops.md](plan-cops.md)
  - Patrols watch and follow anybody who looks wrong to them, and never touch them for it. [plan-cops.md](plan-cops.md)
  - Driving off with the police there starts a car chase that everybody on the street sees. Get caught, and everything in the van is gone. [plan-cops.md](plan-cops.md)
  - A patrol that sees somebody spraying gives chase, and there's a fine. [The numbers](#10-what-does-graffiti-cost)
  - The news shows the piece and names the street. It never says whose house, or who did it.
- Nothing ever hurts an animal. Dogs, pets, and wildlife can be put to sleep, distracted, petted, or run from.
- Wild snakes warn people and then knock them down. Pet snakes never do.
- Pets are company, and don't change how a break-in goes.
- Yards are always mown short, so grass can't hide a trap or anything that's been dropped.
- The neighborhood has one clock for everyone, with day and night.
- Every house has a strip of yard around its 16 x 16 tiles, and fences go there.
- Lots nobody has taken have houses of ours on them, which can be cased and robbed. This is for now: 1.0
  may have empty lots with For Sale signs instead.
- Anybody can run a server for their friends. The game signs in to those with a key of its own, different for every server, so
  whoever runs one learns nothing that works anywhere else.
- Whoever runs a server is a player on it, and is told no more than a player. Watching other people's houses has to be turned on, and
  then every player is told before they sign in.

Exact sizes for models are in [modeling-spec.md](modeling-spec.md).

### What real time means for the build

- The original's replay trick (store the moves, run them again) won't work, because Unity physics
  doesn't promise identical results on every machine.
- The server has to run each break-in itself and decide what happened. The robber's computer sends
  input and shows the result.
- Tapes are recordings of positions and events, so they take more storage than the original's.
- The server makes a player's tape from the complete recording, and sends only the parts their cameras
  could see. Sending everything and hiding the rest would let a modified client see it all.
- Casing puts two players at one house at the same moment, so the server has to keep both up to date.
  Nobody can be hurt, so small delays don't matter much.
- Someone outside should be sent only the rooms they can see into. Otherwise a modified client could
  read the whole house from the sidewalk.
- The whole street is in view at once, so from the sidewalk the game gets only the outsides of houses,
  plus whatever rooms can be seen into.
- The server should send the robber only what they could know about. Anything else can be read by a
  modified client. So far that covers what's in a safe. The rest of the house, traps included, still goes
  to the robber's game in one piece when the robbery starts.
- The server doesn't run Unity. It checks every move against the house's own plan: walls, closed doors,
  windows, fences, floors, speed and jump height. Furniture doesn't stop anyone as far as it's concerned.

## Open

Nothing below is decided.

### 1. The details of dying
Built, with numbers that are guesses:

- Your tools are on the floor where you died, until the homeowner or a burglar takes them, or you come back for them. You get one trip back.
- Stealing from real people puts a bounty on you: 20% of what you took, up to $2,000, and once a day for each house. A caught crewmate
  who talks can put one on you too. Being stopped settles it, wherever that is: any arrest, or dying on any job. It comes out of your
  own money, and what you can't pay is forgotten. A player whose house or shop it happened in gets it, and otherwise the police do.
  Getting away never does, and neither does waiting.
- You are locked out of that house until the next day, so nobody can beat a trap by dying at it repeatedly.
- A house that loses half of what it's worth within a day is taped off by the police until its owner comes home, or for 24 hours.
- Tools cost enough that losing a full kit hurts.
- Dying while testing your own house costs nothing.

Every price and fee is in `Shop.cs`, and all of them are guesses until we've played with them.

Decided: nice things at home earn you a higher paycheck. Without that, a careful player would bank everything and own
nothing worth robbing. How it works: only valuables count, only in a proved house, and only where a
burglar can get to them. The pay grows for every day the house goes without being robbed. A long enough streak also
earns a bonus and a "Yard of the Month" sign out front, which tells the whole street you're loaded.

### 2. How does casing work?
Built, with numbers that are guesses:

- Photos are kept, so you can plan from them later, even in the middle of the job. They show the house as it was, and
  the owner may have moved things since.
- Each door, window, security camera, alarm panel, breaker box and motion sensor on film is worth 2 seconds, up to 20. One job uses it all up.
- The police take 60 to 80 seconds to get to a house, wherever it is. The rest of what they do is in [plan-cops.md](plan-cops.md).
- Drones cost $7,500, once, and are yours for good. They're loud, the battery lasts a minute, and they can't go inside.
  They're the way to see into upper floors.
- Curtains block the view. Windows are a trade: light and looks against being watched.
- An owner who's home is told when somebody's outside, and can look out of any window, or the peephole in the front door.
- They can shut the blinds on the whole house for as long as they're home. That hides what's inside, but doors and windows still count in a photo.
- They can run the sprinklers for 10 seconds, about once a minute. That ruins a burglar's camera for 20 seconds and brings down a low drone.

Not built, and not decided:

- A limit on how long one person can hang around a house.
- A porch light that the owner can turn on.

### 3. How does carrying loot work?
Built:

| Size | Examples | Carrying it |
| --- | --- | --- |
| Small | Jewelry, cash, watches | Goes in a pocket |
| Medium | VCR, stereo, game console | One hand, so no tool in that hand |
| Big | TV, large painting, safe | Both hands; slow, and no jumping |

There's a vault for cash, as the big score deep in the house. Loot counts as
stolen only once it's in the van. If the burglar dies, what they had on them stays.

### 4. Who lives there?
The original has a wife and two children who can be killed. It was its most argued-over feature. Here it's you, a dog if you want one, and
now a cat, a bird, or a snake. None of them can be hurt.

### 5. How do cameras work?
Can they be blinded or have their power cut, as well as smashed? Do they turn, see in the dark, or
record sound? What does the log leave out, so that cameras are still worth buying? How long are
tapes kept?

### 6. How far can you jump?
Proposed: a running jump clears one tile but never two, and a jump gets you about 0.8 units up. One
tile of pit or electric floor is then a test of nerve, and two tiles in a row is a real barrier that
needs a tool. Landing could make noise, so jumping has a cost.

### 7. What can you do when you come home mid-robbery?
You walk in on them. Since 0.8.0 one can also start while you're home. Nothing tells you
there's somebody in there. Calling the police yourself was considered, and the answer is no, at least for now.

Decided and built:

- An owner can grab a burglar, which makes them drop everything, pockets included. The burglar can shove the owner down and run.
  Being grabbed doesn't end the job.
- An owner's own traps work on them. They wake up on their front lawn with a small hospital bill, and the robbery goes on. They can walk back in.
- Both of them can hear the other. The server only says where somebody is to a player who could see or hear them.
- The burglar can hide. Crouched in the dark, the owner can't see them at all. Walking into them finds them, and once they've been seen they
  can't disappear again for the rest of that job.

Numbers to argue about after playing it:

| What | Now |
| --- | --- |
| Dark means this far from a working ceiling light, or a bare window by day | 3 m |
| An owner's headlamp finds people up to | 12 m, if they're in the beam |
| Outside at night, the porch light reaches | 4 m |
| Walking into somebody | 0.75 m |
| Grabbing, and shoving | 1.6 m, and 1.8 m |
| Held for at least | 1.2 s |
| Between one shove and the next | 6 s |
| On the floor after a shove | 2.5 s |
| Footsteps carry: creeping, walking, running | 2.5 m, 9 m, 14 m |

### 8. Why would you stay home?

Being in your house needs reasons beyond it being neat. Decided: the TV has different things on different channels, and the
toilet, shower, sinks, stove, fridge and microwave should all do something. There should always be something to do in there.
Built: carrying your own things around by hand. A moved thing is still proved if you could walk to its new spot from something
already proved, without crossing a trap or getting through a locked door. Furniture can block the way to other things, so it's
only moved in build mode, and that means proving the house again.

Built: blinds and curtains you buy, hang, and pull by hand. Tapes only play on a TV. Without one, there's the alarm panel's log.

Built: appliances that work. Each one hides something, tells you something, or fools somebody. These numbers are guesses, until two people have
played with them:

| What | Now |
| --- | --- |
| Hides one small thing | Fridge, oven, toilet tank, microwave |
| Time to search one, and how far off it's heard | 1.5 s, 8 m |
| How far off they cover footsteps | Shower 6 m, TV 5, toilet 4, taps and microwave 3, stove 1.5 |
| How much they cover, right beside one | 85% |
| Stays how you left it | Lamps, TV, stove, shower, taps, front door |

Something hidden in the furniture has to be touched when you prove the house, like anything else. Moving it by hand works like moving anything.

### 9. How do you hold a grudge?

Decided: a cork board with a card for each burglar, which you name yourself. A break-in only goes on a card if a camera or the owner
saw who it was. Stolen things glow for whoever they were stolen from, and stealing them back pays a bonus. Each break-in makes one tape, with
all the cameras on it. Tapes sit on a shelf, get labeled by hand, and get carried to the VCR. Only the date and time stamp is always there.

The game counts how many of somebody's things are stolen, and doesn't follow each one. If they have one in storage and one in the living room,
the one in storage is the stolen one. That's also the first one they sell.

| What (guesses) | Now |
| --- | --- |
| Bonus for stealing your own things back | 25% of the price, once a day for each house |
| Cork board, tape shelf | $20, $40 |
| How long a name can be | 24 letters |
| Tapes on the shelf | The newest 60 |

### 10. What does graffiti cost?

Built. Where it goes, how long it stays, and what it does to the owner are decided. The numbers are guesses:

| What | Now |
| --- | --- |
| A can, at the hardware store | $15 |
| Spraying one | 5 to 15 seconds, by size |
| Going over somebody's | 1.6 times as long |
| Most on one place, inside and out | 5 |
| Scrubbing one off | 4 seconds |
| Off the owner's nice-things pay, for each piece | 5%, 8%, 12%, or 16%, by how rich they are, and never more than 80% in all |
| Getting caught by a patrol | $150 |

Pieces on a shop somebody owns cost them too. Pieces inside, or by the owner, don't. A front door camera that sees who did it marks the
house, but there's no tape. Ski masks work the same as ever.
