# People with lives

The people on the street should live somewhere, have somewhere to be, and care about what you're doing. The point isn't only that it looks alive. If they keep to a
routine, **you can learn it and rob them while they're out.**

Four steps, each worth having without the ones after it:

1. **Lives.** Somebody lives in each of our houses, and goes out and comes home through the front door.
2. **Things to do.** What they do when they aren't at work.
3. **Reactions.** What kind of person they are, and what they do when they see a burglar.
4. **Memory.** They know your face the next time.

The questions at the end were all decided on 2026-12-25. Step 1 is written, compiled in Unity, and looked at once with a robbery going on. The two bugs that turned up then (a shut door, and the first night's clock) are fixed and tested outside Unity. The cars
and the walks down side streets that come after step 1 are written and tested outside Unity, and nobody's seen them yet. Step 2 is written and tested outside Unity too, but for watering, sweeping, and proper talking, which wait for art brief 31. So is step 3.

## What there is now

- **On the sidewalk** (`Rules/Townsfolk.cs`): every 45 seconds there's a chance that somebody with a random look sets out from one end of the street and walks to the
  other. The mail carrier stops at every house. Nobody else stops, and nobody lives anywhere.
- **At home** (`Rules/Resident.cs`): one person, who's in or out by a coin toss for each day and each night. They go between the couch, the stove, and so on, and they
  sleep from 11 to 7. Each has a temper that never changes: 60% call the police, 20% hide, and 20% fight.
- **Reacting** (`Rules/Bystanders.cs`, run by `Server/Traffic.cs`): people stare, run, get knocked down, get up, and yell. Everybody does it the same way.
- **Next door to a break-in** (`Rules/Neighbors.cs`): whoever's home on either side or across the street can hear it, look out, and call 911.
- **Coming home in the middle of a break-in** (`BreakIn.ComeHome`): this works, but only a test command ever uses it.

## Two things that decide how it's built

**A day in town is one real hour.** An hour in town is two and a half minutes.

| | Real time | Town time |
|---|---|---|
| Walking one block (four houses) | 77 seconds | half an hour |
| Walking one side of a whole square | 5 minutes | 2 hours |
| Out at work, 8:00 to 5:30 | 24 minutes | 9.5 hours |

So errands stay on their own block, or one over. Anybody going farther walks off the nearer end of the main road and out of sight, since the side roads only lead back into town. It also means you can watch somebody leave, and
be in their house before they're back, all in one sitting.

**Everybody has to see the same thing.** As now, where people should be comes from the clock, so every game works it out for itself and nothing's sent. Only what they do
about a player comes from the server, and only for people near one.

## Step 1: Lives

One person to a house to begin with, since a break-in only has room for one. They have a look, a temper, and a routine that all come from the lot, so they're always the same.

| Routine | Nobody's home |
|---|---|
| Works days | 8:00 to 5:30 |
| Works days, out late | 8:00 to midnight |
| Works nights | 8:00 at night to 8:00 in the morning |
| Home a lot | an hour or so, twice a day |
| Away | all day, for a few days, and then they're back |

Times are up to half an hour different from house to house, and up to ten minutes from day to day. That's close enough to learn, and never exact.

**What you'd see.** The front door opens, they come down the walk, turn along the sidewalk, and go. Later they come back the same way, and go in. Everybody who isn't
in is really somewhere: on the street, or out of sight. When somebody's away for days, their mail piles up: the mailbox won't shut, and there's a newspaper for each day.

**Coming home early on you.** If their time comes while you're in there, they walk in. You could've known. They come up the walk first, so somebody watching the street can
warn you.

**What to build**

- `Rules/Lives.cs`: who lives on a lot, and where they are at any moment of any day. `Residents.IsHome` asks it, so the street, the phone, the neighbors, and the break-in
  can't disagree.
- The mail for `HouseView`, from how many days they've been gone.
- The way from the front door to the sidewalk, around the mailbox, trees, fence, and their own traps. A house where there's no clear way keeps its person indoors.
- Doors on the street that open and shut for them.
- `Townsfolk` hands these out along with its own. The joggers, the mail, and a few people passing through stay, but about half as many as now.
- The server calls `ComeHome` when they get to the door of a house that's being robbed. Somebody inside when a break-in starts stays in it until it's over.
- When a player moves in on a lot, whoever lived there is gone the next time nobody can see them.

### And their cars (right after step 1)

- **Not every house has one.** It's the cars that were at the curb already, about one house in six. Everybody else goes on foot, off the end of town, and that's where buses
  would come in later. (Decided on 2026-12-25.)
- **They drive to work and back.** They walk out to the car, get in, and drive off the way it's facing. They come back in from the other end, so it's parked the same way around
  as before, and then they walk in. If somebody at home has a car, an empty curb means they're out. A car that's there might still belong to somebody out for a walk.
- **They're part of the traffic.** They stop for people, give way to sirens, get held up, and can be run into. Somebody who's held up is late home, and that counts in a
  break-in too.
- **If your van's in their spot** they stop in the road next to it, go in anyway, and pull over once it's gone.
- `Rules/OwnersCars.cs` has where each one is, from the clock. `Server/Traffic.cs` and `Play/Drivers.cs` both go by it.

### And walks down the side streets

People passing through only ever went straight along the main road. `Rules/Rambles.cs` has some who turn down side streets, by whichever roads and junctions there are, so new
streets get walked down as soon as they're on the map. There are more of them the more street there is. Tried on step 3 of docs/plan-map.md, that's about 10 people out at a time
in place of 3, and they get to every road there except the last stretch out through the woods.

In a town of 64 lots, with every house one of ours, about 6 of them are on foot at once, and 27 at the busiest moment of the day. They're spread over the whole town, and a game only draws who's in sight.

**Tests**

- Over 30 days, the share of houses with somebody in matches what we decide, by day and by night.
- Nobody's ever in two places, or jumps. Every step on the way is one they could walk.
- Everybody who's out got there by a door or an end of the main road, for every house design on every lot.
- The same person leaves within ten minutes of the same time every working day.
- Someone comes home to a break-in at the right moment, and once only.

## Step 2: Things to do

When they're up and not at work, they pick something. Each thing gets a score: how much this person likes it, the hour, the weather, and how long since they last did it. The
best one or two are drawn from at random, but always the same way for the same day, so every game agrees.

| At home | Out front | On the block |
|---|---|---|
| Couch, stove, and the rest, as now | Check the mail | Walk to a shop that's open, and back |
| Answer the phone, as now | Water the lawn | Stop and talk to a neighbor |
| | Sweep the walk | Go for a walk around the block |
| | Shovel, in the snow | |

- Nobody waters in the rain or the snow, and nobody goes to a shop that's shut.
- If the neighbor they meant to talk to isn't there, they find something else to do for as long.
- Whoever's out front has left the door unlocked behind them. That's a way in, if you're quick and they've got their back to you.

**What to build:** the scoring in `Rules/Errands.cs`, which fills the gaps in a routine from step 1. Checking the mail and talking can use what we've got. Watering,
sweeping, and shoveling need new animations and a hose, a broom, and a shovel to hold, so there's a brief for Andy. Anything he hasn't done yet just doesn't get picked.

**How it came out:**

- An errand is an outing like going to work, so the door, being held up, and walking in on a burglar all go the same way. It's all in `Rules/Errands.cs`.
- **Front doors in the game never lock. What stops you is the alarm,** so whoever's out front has left that off. Out shopping or on a walk, it's on.
- Shoveling didn't need anything new: the utility crew's digging and Andy's snow shovel fit together. Watering and sweeping are written, and get picked once
  `Errands.IsDrawn` says so.
- They go to the shop on their own block, on their own side of the road. They go in, look at the shelves, and come out again, and you can see them in there. They never go
  behind the counter.
- If a player's bought the shop or moved in next door, they go for a walk instead. If the neighbor's only late, they wait.
- "No two days in a row are the same" means they never start two days in a row with the same thing.
- Being held up used to add up for as long as somebody kept going out. Now it's forgotten once they're in and nobody can tell.
- A customer in a shop that's being robbed doesn't mind yet. That's step 3.

**Tests:** the same day comes out the same every time, no two days in a row are the same for one person, nothing's picked at the wrong hour or in the wrong weather, and two
people who talk are both there for all of it.

## Step 3: Reactions

Their temper at home becomes who they are outside too, so what you learn in one place helps you in the other.

| | What they do when they see a crime |
|---|---|
| **Calls** | Backs off, and goes for the nearest phone |
| **Hides** | Runs home and shuts the door. Never calls |
| **Fights** | Comes over and gets in your way, and shouts for everybody to look |

This is where a small decision tree fits. From the top, the first one that's true is what they do:

1. Knocked down, or about to be hit by a van: deal with that.
2. In danger: get away.
3. They've seen a crime: do what their kind does.
4. Something odd: slow down and watch.
5. Otherwise: get on with their day.

**A crime** is somebody breaking a window, climbing in through one, forcing a door, carrying a house's things out, or hitting somebody with a van.
**Odd** is standing around in somebody's yard, looking in the windows, or wearing a ski mask in broad daylight. On its own, that never gets a call, only a stare.

- They have to really see it: close enough, facing it, and nothing in the way. In the dark, that isn't far.
- It takes them three seconds to be sure, the same as a neighbor at a window.
- **There are no cell phones.** They have to get to one: their own, or a payphone. You can see them going, and you can stop them. Shove them, stand in the way, or get
  out of there first.
- Once they're through, it's the same call a neighbor makes, and the police take as long.
- Only one person calls about one break-in.
- Innocent people never get the police called on them.

**What to build:** the tree in `Bystanders`, which has most of the pieces. `Robberies` tells `Traffic` what can be seen from the street. People who leave their route need a way
around yards and fences, which `ShortWay` can do for the sidewalks but not for lawns.

**Tests:** one for each line of the tree, and that a higher one always wins. Nobody sees through a wall or behind them. Nobody calls about somebody who's only walking by, for
all the ways of walking by there are. Stopping them stops the call.

**How it came out** (2026-12-25, not looked at in the game yet):

- All of it's in `Rules/Witnesses.cs`, and `Nosy` there is the one number that turns it down. On a server, that's `rules:nosyPercent`, from 0 to 100.
- They run home the way they came, or on around if that's quicker, by their own timetable. So nobody has to find a way across a lawn but the ones who fight and the ones who
  use the payphone, and those go around houses and fences the same way the cops do.
- Somebody who's run home stays in until they'd have been back anyway. If you rob that house next, they're in it.
- Cutting the phone line at their house stops the call as well.
- You can shove somebody who's on their way to a phone, on it, or in your way, and nobody else. Swinging something at the ones who fight scares them off.
- Strangers who aren't from here have only the one payphone, by the self storage. Anywhere else, a stranger who'd call just stares.
- When somebody's run over, whoever saw it can call, and so can the one who was hit. It comes to nothing if the van's more than 150 meters away by then.
- Customers in a shop that's being held up run home.
- A ski mask doesn't get a stare of its own yet. On a job, being in the yard at all does, so it only matters for somebody who's walking around town in one.

## Step 4: Memory

Somebody who saw your face doing it knows you after that.

- **With a ski mask on, they've got nothing.** It's one more reason to buy one.
- They remember for one real day. The house you robbed remembers the longest: three.
- When they see you again, they stop and stare. If they call, being odd is enough for them this time.
- **Word gets around, a little.** They tell whoever they stop to talk to, which is where step 2 pays off. Whoever's told watches you, but never calls.
- They act on it, and nothing on the screen tells you. A curtain moves, or somebody crosses the street.

**What to build:** a small table on the server: which lot, which player, how sure, and until when. It's dropped when it runs out, and with the account. The privacy page
already says that what people do in the game is kept, but read it again before this goes out.

**How it came out:**

- The table's called `faces`: which lot, which account, whether they saw it themselves or were only told, and until when. `Rules/Memories.cs` has the rules, and
  `Server/Faces.cs` keeps it. Only people who live here remember. A stranger on the sidewalk is gone by tomorrow, and so is a clerk.
- They get a good look when they're sure what they're seeing, from within 14 meters, with your face showing. Anybody further off only saw a burglar. A ski mask on your belt is
  on your head, the same as everywhere else, so it hides you when you come back, too. Somebody in a van isn't recognized.
- Whoever lives in the house you robbed remembers for three days, if they saw you. If they never did, they don't know you.
- When you walk by again, they stop and stare. Whoever hid from you the first time runs the other way without a word. Nobody calls about you only going by.
- If you're in somebody's yard, whoever saw you last time treats it like a crime: a caller calls, a hider runs, and a fighter yells at you, or comes over if you're in
  the middle of a break-in. The same goes for a neighbor at the window during one, for just standing in that yard. With no break-in, that call only means the next cop to go by follows you, for five minutes. Nobody's arrested for it.
- Two of them who stop to talk each hear who the other saw. It isn't passed on again, and it runs out when it does for whoever saw it.
- `rules:memoryPercent` turns it down, from 100 to 0, which is off.
- The privacy page still covers it, so it didn't change: it's part of what you do in the game, and it goes with the account.

**Tests:** a mask leaves nothing behind, it runs out on time, deleting an account takes it along, being told never leads to a call, and one player's reputation never touches
another's.

## What it costs

- Working out a day is cheap, and it's done once a day for each house. Drawing people is what costs, so the crowd stays about as big as now. Measure it in Unity before and
  after step 1, on the slow laptop.
- Nothing more is sent for step 1 and step 2. Steps 3 and 4 only send something about people near a player, the way it works now.

## What could go wrong

- **Too predictable.** If every house is empty from 8 to 5:30, nobody ever robs one with somebody in it. The night workers, the ones who stay home, and coming back early are
  there for that. Watch how often it happens, and change the mix.
- **Too many calls.** If you can't break in anywhere without being seen, it's no fun. Steps 3 and 4 each get a number in one place that turns them down, or off.
- **A walk nobody can walk.** Player houses don't matter here, but ours have fences, dogs, and traps. The tests go over every design on every lot.
- **Two players at one house.** Checked: everybody in a house shares one break-in, so there's one person who comes home to all of them.

## In what order

Lives first, then released on its own, since the others need it and it changes the game the most. Things to do and reactions can come in either order. Memory's last. Each
one's tested on paper, then looked at in Unity once, with somebody robbing a house while it's going on.

## Decided on 2026-12-25

1. **How many are home at night? A bit over half.** It's one house in five by day and two in five at night now. By day still works. At night it doesn't, once they have real lives, because to
   keep it nearly half the houses would have to be away.

   | | Home by day | Home at night | Away |
   |---|---|---|---|
   | Same as now | 1 in 5 | 2 in 5 | 48% of houses |
   | **In between (this one)** | 1 in 5 | a bit over half | 29% |
   | Like a real street | 1 in 4 | 7 in 10 | 10% |

   Most of them are asleep from 11, so a quiet burglar still has a chance.
2. **Can you tell when somebody's away? Yes, their mail piles up.** That's the only sign. Lights and TV still aren't.
3. **Do they drive? Not at first, but right after step 1.** The cars at the curb never moved before, and making them somebody's is a job of its own. It'd be the best sign
   there is that somebody's home. Not everybody gets one, and there might be buses later.
4. **Can they be hurt? Like now.** They're knocked down, and never killed.
5. **How long do they remember? One real day**, and three for the house you robbed.
