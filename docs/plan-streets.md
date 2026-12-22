# More than one street

**Status:** built, and out in 0.7.16.

Item 6 of 0.7.15. **All five picks below were decided on 2026-12-20, as written.** The numbers are still placeholders.

## Where it stands

- There's one road. It comes in past the storage lot, goes around the square from 0.7.10 (four blocks: 24 houses and 8 shops), and once
  that's full it carries straight on north, forever.
- Every game builds every house on the server when it starts. The square takes 2.3 seconds in the editor. Before 0.7.10, 160 lots took
  12.8 seconds, so it's about 80 ms a house. At 500 accounts that's 40 seconds of loading, and `/street` sends the outside of every one of
  them every time.
- Everybody keeps their lot for good, whether they still play or not. A year in, most of the street would be people who left.
- Seeing other people is already handled: the server only tells you about the nearest 40, within 130 m.

What you decided on 2026-12-19: **8 houses to a street at most, then a new street opens. Streets meet at real corners you drive around,
and you can drive to and rob anywhere in the neighborhood.** One side of today's square is already a street like that (6 houses and 2
shops), so the square is four streets, and the plan is to add more squares.

## The plan

### 1. Only build what's near (nobody would notice)

- The game builds the square you're in and the ones next to it. Anything farther off is left out until you drive toward it.
- `/street` takes where you are and sends only the lots in range, plus a short list of every lot with its number, so the map and the
  phone still know the whole neighborhood.
- The wall of screens, for operators with `watch` on, fetches houses as it shows them.
- **Done when:** 500 fake houses load as fast as today's 32, and a frame still takes about 4 ms.

This comes first because it fixes the loading time whichever way the rest goes.

**The game half was built on 2026-12-20.** Every lot is still known, but only houses within 110 m are put up (nobody sees past 70 m), and
ones past 150 m are taken down. Your own house, the one being robbed and any being watched always stay up. A house down the street goes
up a step a frame, nearest first. In the editor:

- 500 lots open in 3.5 seconds with 31 houses up, where putting up all of them would have taken about 40.
- Driving the whole length of 500 lots, there was never a house missing within 60 m, and never more than 37 up at once.
- Putting a house up takes about 66 ms, mostly its floor tiles, which are each a piece of their own. Spread over frames, about one frame in
  80 still takes over 33 ms while new houses are going up, and the worst took 109 ms.
- Floors and ceilings on finished houses are now laid as whole pieces (`Slabs.cs`): one mesh for each material, one box for each rectangle.
  Walls stay a piece each, so a saw still cuts just one. All 48 of the ready-made houses draw the same triangles and stand the same at
  every point, compared both ways. A house goes up in 55 ms where it took 89, and driving all 500 lots, one frame in 245 goes over 33 ms.

Not built: `/street` still sends every house. It's gzipped, and at 500 players it's about 2.5 MB before that, so it can wait until there
are people to measure.

### 2. More squares

- When the square fills up, the road carries on into a second one, and then a third. That replaces the straight road north.
- **Each new square is chained to the last**, so it's still one road with bends, and it crosses itself the way the first one already
  does. `Rules/Road.cs` is still the only place that knows where the bends are. The server, the police, the patrols and everybody's
  positions still go by how far along the road something is, so none of that changes.
- Every square gets its two shops a side, its middle (grass, a court, something different in each), and its corners.
- **Done when:** a test walks every house in three squares to everything inside and back out, and drives from the first to the last.

**Built on 2026-12-20.** Each square is the first one again, 200 m north and 44 m east of the one before, so they make a staircase.
The road out of a square goes north through its crossing, past a strip of woods, and bends east into the next one's first street. A
square opens whole once every lot in the one before is taken, so the second comes with the 25th player. The edge of the world and the
woods follow the staircase. The middles take turns: a court in one, a picnic spot in a clearing in the next.

Every side of every square is its own street, with its own name from a list of forty in `Road.cs` (Larceny Lane, Tripwire Terrace, Five
Finger Drive, Fence Post Road, then Burglary Boulevard and on). After ten squares they come round again as "North", "East" and so on. Each
crossing and each corner has a sign with the two streets that meet there, each name on the blade that runs the same way as its street.

Tested: the road tests all run with one, two and three squares, and new ones check that no two streets share a name, that every house and
all the road are inside the edge of the world, and that the second square's houses are on its own four streets. All 280 tests pass.
Every house is now called by its number and street, like 181 Stakeout Street: walking past, on the photos in the phone, the rob prompt,
the bank's messages about a shop lot and the admin options. The tape room shows your own house's address under "While you were out".
That's only ever on the screen: a saved video has the camera and the clock on it and nothing else, as decided.

### 3. People who've left

- **After 30 days without signing in, a house is moved to the far end of the neighborhood, exactly as it was.** A house doesn't care
  which lot it's on, so nothing in it changes. Their lot opens up for somebody new, close to where people are.
- Until it's moved, it stays where it is and can be robbed like any other. Somebody who's quit is easy pickings, and that's half the fun.
- When they come back, they're in their house at the far end, with a phone message saying they moved.
- What's tied to the old lot goes: casing photos of it, and police tape on it.

### 4. Names

- **Every street gets a name, with a sign at each corner.** Larceny Lane stays the first. The names come from a list we write, in the
  same spirit: Burglary Boulevard, Fence Post Road, Five Finger Drive, Tripwire Terrace.
- A house's address becomes its number and its street, on the phone and on tapes. Tapes still never say whose house it is.

## What was decided

| # | Question | Options |
| --- | --- | --- |
| 1 (decided: chain) | What shape is the neighborhood? | **A chain of squares, one road that bends** (keeps everything that's built), or a real grid with crossroads and choices at every corner (everything that goes by "how far along the road" gets rewritten: the server, police, patrols, positions) |
| 2 (decided: first empty) | Where does somebody new move in? | **The first empty lot from the start**, so new people land near the others, or next to whoever plays most, or next to whoever invited them (needs friends, 0.8) |
| 3 (decided: moved) | What happens to people who've left? | **Moved to the far end after 30 days away**, or kept where they are for good, or cleared after a while and started fresh when they come back |
| 4 (decided: next one each way) | How far do you see? | **Your square and the next one each way**, or only your own square |
| 5 (decided: our list) | Street names? | **From a list we write**, or picked by the Yard of the Month winner, or nothing but numbers |

## In what order

1. Only build what's near. Invisible to players, and it has to come before a lot of people sign up anyway.
2. More squares, with the names and signs.
3. Moving out people who've left. It matters only once there are people who've left.

Each of these is one release.
