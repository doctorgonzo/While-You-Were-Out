# Crews

**Status:** built, and out since 0.8.3, apart from voice chat, which is off the plan for now. [The four-player checklist](crews-checklist.md) is started and not finished. Designed 2026-12-21. The user made every call marked **decided**. Anything still marked **Open** needs their answer before it's built.

**The goal:** robbing with friends should be as easy as forming a party in an MMO. You invite someone, they say yes, and from then on you can always see where they are, you go into the same house together, and you split what you get. Everything else about the game stays the same: one shared world, one clock, the same houses, and the same police.

## What's already there

- **Shared houses (#34):** every house is one live place. Two burglars can already be in it at once (`BreakIn.Join`). The server referees it as one job with several robbers, and the house remembers what they broke. Today those two burglars are **rivals**: each one's haul is their own, and they can shove each other.
- **The street is shared:** `/street/here` already sends everyone's position, outfit, and van to everyone nearby (`Passersby`). Crewmates are just passersby who get special treatment.
- **The two-player test is still owed:** two real players in one house has never been tried (see the shared-world gaps). Crews sit on top of that, so it comes first.
- **No compass or map:** the HUD has the address line, police timer, and cash. There's no way to point at anything that isn't on screen.

## What a crew is

1. **Forming.** Someone starts a crew by inviting another player. The invitee gets a notice and accepts or declines. The inviter leads. **Decided:** two ways to find people:
   - **Walk up and invite:** face another player on the street and press a key.
   - **Looking-for-crew board:** a real corkboard on the street that you walk up to (decided, not a phone app). Post yourself, browse who's posted, and invite them. That's the MMO group finder, in the world. It's **at the storage lot** (decided), past the west end, where everyone already goes to unload.
2. **Size: up to 4** (decided). It's a full MMO party. Small houses will feel crowded with four, so the tight spots (hallways, doors) need a test with four bodies.
3. **Lasting: session only** (decided). A crew falls apart when its members log off, like a pickup group. **Later:** permanent crews (a standing gang that lasts between sessions) are wanted as a follow-up, not in the first version.
4. **Leaving.** Anyone can leave. If the leader leaves, the next member who joined takes over.

## Finding each other

**Decided: all four below.**

- **Compass strip** across the top of the screen, like a modern MMO or shooter: N/E/S/W ticks plus a colored marker for each crewmate, with their distance. Markers sit at the screen's edge when someone's behind you.
- **Name tags** over crewmates in the world, visible through walls within a short range, in their crew color.
- **Street map** on a key, [M]: the street from above, with every crewmate, their van, and the house a job's on.
- **Ping:** point at a house and press a key, [middle mouse], to drop a marker everyone in the crew sees ("this one").
- **Tapes stay honest** (decided): tapes only show faces, with no crew tags. The owner works out who was together from the footage.

## Robbing together

- **Going in:** the leader picks the house, and anyone in the crew who walks through the door joins the same job. Crewmates count as one side: they can't shove each other, and the dog and police treat them as one group (`Crowd` already counts them).
- **Splitting the take: even split** (decided). Everything the crew gets away with is pooled and split evenly when it's sold or unloaded, so nobody races for the TV.
- **The van: one crew van** (decided). The leader's van carries the crew. One person drives, the rest ride along, and all the loot goes in that van. Members' own vans stay parked at home while they're in a crew. **Only the leader drives** (decided), and the leader **picks the crew van's paint job**. Vans don't have paint yet (see the pearl paint note), so van paint has to be built first, or the crew van uses the leader's van as it is until then.
- **Getting caught: they might talk** (decided). The caught member pays the usual costs and loses what they carried. Then there's a chance the police trace the crew van, and everyone else in the crew gets a bounty too. **The chance depends on the heat** (decided): it rises when the alarm went off, someone got hurt, or there was a long chase. A quiet job almost never comes back on the crew.
- **Grudges and the tape:** each face on a tape is its own grudge. An owner who gets robbed by a crew can rob back any member they saw. Ski masks still work per person.
- **Bounty:** a crew's bounties stay per person.

## Difficulty

- **Police come faster** (decided): the police clock runs a bit faster for each extra burglar inside, since more people means more noise. **15% faster for each extra burglar** (decided), so a full crew of 4 gets about two-thirds of the usual time.
- **No robbing crewmates** (decided): crewmates' houses are off limits while you're in a crew together. Leave the crew and they're fair game, after an hour if you've been inside.
- **Going in each other's houses** (decided and built 2026-12-24, `Server/Guests.cs`, `Play/Company.cs`): anybody in the crew walks in the front door, even when the owner's out. Doors, lights, TVs, radios, and pets work. Nothing else does, and the traps leave them be. They're put out on the porch if they stop being crewmates, the owner logs off, or somebody breaks in. Anybody who's been in waits an hour after leaving the crew to rob it, unless they're going back for the tools they died with. One game runs the dog for everybody in there: the owner's if they're in, or whoever's been there longest. Later: staying to help fight a burglar. Not tried yet with two real players.

## Crew rules (decided 2026-12-21, round 2)

- **Invites** last 60 seconds, then expire. Joining a crew takes you off the LFC board. If the crew isn't full, the leader can post the crew itself ("2/4, need 2").
- **Disconnecting mid-job:** your character freezes for 60 seconds so you can reconnect. After that it counts as a bail, and what you carried drops on the floor for the crew.
- **Leader powers:** kick, but never during a job. Picking the house is a ping that people can ignore, not a lock. There's no van lock.
- **The van-sitter** gets an even share. To get a cut, you have to be in the crew when the job starts.
- **Color and name:** the leader picks one team color for the whole crew (name tags, compass markers, and the map), and names the crew, even though it only lasts a session (changed in round 4). The name is typed by players, so it goes through a filter.
- **Getting knocked down:** a crewmate can help you up with a hold (the same Offered.Hold the repair hammer uses). Solo, you wait out the full timer.
- **Rival crews in one house** are separate sides, like rival solo burglars today: shoving allowed, separate hauls, and every extra body still speeds up the cop clock.
- **The street map** shows only crewmates. Strangers stay passersby you have to actually see.
- **Voice: crew radio now, proximity later** (decided). See "Talking" below.

## Crew rules (decided 2026-12-21, round 3)

- **The leader can't run off with the van.** During a job, if the leader drives too far from the rest of the crew, everyone gets a big warning. If they don't come back, the job is killed and **nobody gets anything**, the leader included. The distance and the warning time get tuned in testing.
- **Crew loot can only be fenced.** Nobody keeps an item from a crew job. It all goes to the fence, and the cash is split evenly. This is for now, until a better idea comes along.
- **Discord invites.** Players already sign in with Discord, so you can invite a Discord friend to your crew from anywhere, not just by walking up or at the board.
- **The owner comes home to a crew** (2 or more burglars inside): a prompt says there's a crew in there and to get out. If the owner runs back to the street, the cop clock drops sharply. They can still ignore it and fight.

## Crew rules (decided 2026-12-21, round 4)

- **Van seats:** the leader drives, one rides in the passenger seat, and two sit in the back with the loot. Climb in with E at the doors.
- **The leader disconnects while driving:** the van pulls over, and the next member leads and can drive it. The old leader still gets the 60-second reconnect.
- **Joining with loot:** you can't join a crew or accept an invite while you're carrying loot or your van is loaded. Unload at storage first. Leaving mid-job drops what you carry.
- **No cap on burglars in a house.** The cop clock (15% faster for each extra burglar) sorts it out.
- **"They might talk" odds:** 5% after a quiet job. The alarm going off, someone getting hurt, and a long chase each add about 20%, capped at 60%.
- **Blame stays per person:** traps hit whoever trips them, and each face on a tape is its own grudge. The tape screen groups faces that were seen together.
- **Economy:** no special cut for crews. Ship it, and watch the numbers.
- **Solo stays worth it** because solo keeps 100% of the pay, gets the full cop clock, and is the only way to keep loot at home.
- **The board** (decided 2026-12-21): picking somebody alone invites them. Picking a posted crew asks its leader, who says yes or no. A card stays up until they crew up, the crew's full, they take it down, or they stop playing. The mic goes on the card in stage 7, with the radio.
- **Invites reach you anywhere** (decided 2026-12-21): out, at home, on a job, building, or at your tapes. A yes from somebody on a job or with a loaded van waits until both people are free.
- **The looking-for-crew card** shows your name and outfit, whether you have a mic, and your record (jobs done, times busted).
- **Finding out about crews:** after your third solo job, a short note points you to the board at the storage lot. Nothing added to the tutorial.
- **The newspaper** runs crew headlines with the crew's name ("The Night Owls hit Elm Street"). A bust names the member who was caught, and the rest stay "unknown accomplices."
- **Server restart:** crews are saved and come back. A job in progress is voided: the loot goes back in the house, and nobody gains or loses anything.
- **One big release:** everything in this plan ships together.
- **Testing:** four clients in the editor (Multiplayer Play Mode) through a written checklist, server tests for every edge case (invites, kicks, bails, disconnects, the leader leash, the split), and a playtest with friends on Discord before it goes public.
- **Casing is pooled across the crew:** every crewmate's photos of the house count together, each thing once, up to the usual 60 seconds. One can finish what another started, and the whole crew gets the bonus. Everyone whose photos counted has their casing of that house used up.
- **Metrics:** crews formed and their sizes, crew vs. solo pay per person per hour, bails and leash kills, and where invites come from (walk-up, board, or Discord).

## Crew rules (decided 2026-12-22, from the four-player test)

- **Dying doesn't end the job for whoever died.** They're back at the crew van after about 20 seconds, and can walk back in. Each time, they pay the usual bill, and their tools and what they were carrying drop where they died. The tools stay there until somebody takes them: them, another burglar, or the homeowner. A new player's are only for them.
- **Arrested is out.** They can't go back in on that job. The rest carry on, and they might talk, as before.
- **A crew's job ends two ways:** the burglary's finished, or the leader ends it from the crew screen.
- **When the leader ends it** (decided): what's in the van stays the crew's, and still only pays out once it's unloaded at storage. Anything in people's hands or pockets goes back in the house. The leader can't end it while the police are at the house, but can while they're on the way.
- **Driving off is still a call-off** (unchanged): past 60 m for 20 seconds, nobody gets anything.
- **How it's built** (`Server/CrewJobs.cs`): each crew has its own record on a break-in, so rival crews don't mix. What a dead crewmate had already loaded stays in the van. If they're all dead, the house waits 5 minutes for one of them to walk back in, unless the owner comes home first. The last one inside getting away finishes the job, unless somebody who died can still go back: then it waits the same 5 minutes for them (changed 2026-12-24). Anybody who isn't in the crew and died in there stays locked out, even going in after somebody, apart from their one trip back.
- **One trip back for your tools** (decided 2026-12-24): if what you dropped is still on the floor, dying there doesn't lock you out until you've been back in once, crewed or solo. However that trip goes, the usual lockout applies after it. If the server stops you partway, it doesn't count.
- **What somebody who's arrested had already loaded** (decided): the crew keeps it, same as when somebody dies. What's in their hands and pockets goes back.
- **Pocketed things** (decided): [R] at the van empties your pockets into it, crewed or not. In a crew, that counts as the crew's, the same as anything else in there.

## Talking

**Crew radio (first version).** Push-to-talk [V], heard by your crew from anywhere, with a little radio crackle. Strangers never hear it. Every player can mute any crewmate. That's the only moderation it needs, because crews are invite-only and anyone can leave. It needs a real-time voice service (Vivox, Photon Voice, or Dissonance). Check pricing and terms before picking one.

**Proximity voice (later, its own feature).** Positional voice that anyone nearby can hear. It ships only with:
- Strangers' voices off by default, until the player turns them on.
- A one-key permanent mute for any player.
- A report button that saves the last ~30 seconds of audio.
- An automatic mute for anyone reported by several different players.
- A legal check first (the UK Online Safety Act, the EU DSA, and the IARC rating questionnaire).

**The wheel: quick chat plus emotes** (decided). Hold [T] to open a radial wheel, then flick to pick. It's for players without a mic, and it works with strangers too, because nothing on it can be abused. There are two rings:

- **Quick chat** (a voiced line from your character plus a text bubble; crewmates also see it on the compass):
  1. "Cops!"
  2. "Over here."
  3. "Get out!"
  4. "Grab that."
  5. "Wait."
  6. "Go, go, go."
  7. "Shh."
  8. "Nice."
- **Emotes** (a short animation, seen by anyone nearby):
  1. Wave
  2. Thumbs up
  3. Point (where you're looking)
  4. Shrug
  5. Finger to lips (shh)
  6. Count-down fingers (3, 2, 1)
  7. Cheer
  8. Taunt (a slow clap)

Players pick their voice (a man's or a woman's, low or high) on the "You" tab of the outfit screen (decided 2026-12-22). It's free, and until they pick, it goes with their clothes at home. A [T] hint is on screen whenever the wheel can be used (decided 2026-12-22). On a controller it's D-pad up: a tap is the headlamp, and holding it opens the wheel (decided 2026-12-22). Until the recordings are in, every line is a click.

The quick-chat lines need a voice set per character voice. The emotes need animations on the robber rig. Both go in the next art/sound brief.

## Build order (started 2026-12-21)

Everything ships together as one release, but it's built in this order, and each stage is tested before the next.

1. **Done: the crew core on the server** (`Server/Crews.cs`, `Tests/CrewTests.cs`). Walk-up invites by street key, one out at a time, lasting 60 seconds. Saying yes starts the crew, with the inviter leading. Joining by a 6-letter code (the Discord invite, see below). Up to 4. Leave, kick (leader only, never mid-job), name, and color (0 to 7). The leader leaving hands it to whoever joined next, and a crew of one breaks up. Nobody joins while on a job or with a loaded van. Saved across restarts, and anyone who stops playing drops out after 2 minutes. `/street/here` now sends `crew` (every crewmate's position, near or not), `invite`, and `mate` plus a name on crewmates in `others`.
2. **The two-player test.** Two real clients, one house. Still owed, and everything after this leans on it.
3. **Robbing together.** Done so far: one side comes free (burglars never could shove each other; the owner already can't grab a crowd), the cop clock 15% faster per extra burglar (`BreakIn.Noise`, also when someone joins after the alarm), no robbing crewmates' houses, pooled casing, and the split: a crew job's haul, cash included, goes into a `crew_haul` table under the leader's van, and unloading the leader's van at storage fences it all and pays each job's take evenly to whoever was in the crew when that job started (the odd dollars to the leader). Because the split is the server's, a leader who drives off can't keep anyone's cut. Also done: a restart voids jobs (nothing gained or lost, the house as it was); the talk odds (`CrewRules.TalkOdds`: 5%, +20% each for the alarm, somebody hurt, and a chase over 30 seconds, capped at 60%; if they talk, every crewmate gets a bounty of 20% of what the caught one carried, at least $100); the owner running out on a crew calls the police at half the usual time, further cut by the crowd (`BreakIn.OtherRan`; the prompt itself is stage 4); helping up (`helping`/`help` lines, crewmates only, within 1.6 m, held 1 second; the helped one's game hears `up`; crewmates are told apart from rivals with `mate`); the disconnect freeze (a crewmate's job waits 60 seconds instead of 45, then `BreakIn.Bail` drops what they had for the crew); crew headlines (the `robberies.crew` column, never anybody's own name); and the metrics (`metrics` table, `GET /admin/metrics?days=7`). Left for stage 6: the leader leash, since it needs the crew riding in the leader's van.
4. **The crew on screen:** the crew panel, the invite notice and walk-up invite key, entering a code, the name and color pickers, the looking-for-crew board at storage, and the hint after a third solo job.
5. **Done: finding each other** (`CrewFinder.cs`, `Server/CrewPings.cs`). Name tags, the compass strip and edge markers, the [M] map, and pings. Checked with pretend crewmates, not yet with two real players.
6. **Done: the crew van** (`Server/CrewVan.cs`, `Tests/CrewVanTests.cs`). Two in the cab, two in the back, only the leader drives. It goes to the next leader with its haul, right where it is, after 10 seconds if the leader drops at the wheel. Joining sends your own van home. A leader more than 60 m from the job has 20 seconds to come back, or it's called off and nobody gets anything. A crewmate on foot joins from the lot ("Join the job"). Checked with pretend crewmates, not yet with two real players.
7. **Talking.** **Done: the wheel** (`Server/WheelTalk.cs`, `Tests/WheelTests.cs`, `TalkWheel.cs`). A full flick is a line, and a small one is an emote. Strangers hear it within 25 m and a crew from anywhere, one a second. The icons, animations, and voices are stand-ins until art brief 23 and sound brief 20 arrive. Still to decide: where players choose a voice, a controller button, and how players learn about [T]. **Next: the crew radio,** once a voice service is picked.
8. **Four clients in the editor** through a written checklist, then the friends playtest, then release.

**Discord invites are codes, for now.** Reading someone's Discord friends needs a Discord permission (`relationships.read`) that Discord only gives to apps it approves. So the Discord invite is the crew's 6-letter code: the leader pastes it to a friend in Discord, and the friend types it in the game. A clickable link that opens the game can come later.

## Technical steps (once the calls are made)

1. **The two-player test.** Two real clients, one house. Fix what breaks. Nothing below can be trusted until this works.
2. **Server: crews.** `Crews.cs` holds crews in memory, persisted if they're meant to survive logouts. It adds `POST /crew/invite`, `/crew/answer`, `/crew/leave`, and `/crew/kick`, and puts a `crew` field in `/street/here` so each client knows who's in theirs. Invites go out through the existing news or notice path.
3. **Rules: one side.** `BreakIn` gets a crew per robber. Shoving, grabbing, and `CopThreat` respect it. The split happens where the server pays out a job (`Robberies.cs` and `Money`).
4. **Client: HUD.** The compass strip, edge markers, and name tags are drawn from `/street/here` positions plus the live job's robbers when indoors. Then the street map and pings.
5. **Client: crew panel.** A phone screen showing your crew, with invite, leave, and kick. Accepting an invite is a notice with keys.
6. **Tests.** Server tests for invites, splits, and leaving mid-job. Rules tests for one side. A two-client run in the editor (Multiplayer Play Mode) before release.

## Risks

- **Two real players in one house** is untested, and crews can only make that harder.
- **Network:** `/street/here` runs every few seconds, which is fine for a compass on the street but too slow indoors. Indoors, markers should come from the live job's robber positions, which are already real time.
- **Griefing:** an invite spammer. Invites should be limited to one pending at a time per person.
