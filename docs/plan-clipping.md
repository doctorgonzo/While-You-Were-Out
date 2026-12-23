# Clipping plan (2026-12-23)

What's left after a read of everything in the game that moves. Loot sinking into walls, bodies lying through them, and window climbs landing in furniture are already fixed, people jump clear of the van, people are solid on foot, cones fall over, and the drone goes around houses. All of it's waiting on a play test and a release.

Paths are under `Game/Assets/WhileYouWereOut/` unless they say otherwise. Effort: **S** under an hour, **M** an afternoon, **L** a day or more.

## What doesn't need work

Simulated in the 13 stand-in houses. Houses built by players may be tighter.

| Who | Time clipping |
|---|---|
| Residents, and dogs on their rounds | None in about 10 minutes of walking |
| Dogs running | 0.6 of 720 seconds |
| Cops indoors | About 7 of 8,400 seconds in a wall or furniture, and about 50 overlapping each other |

So the path finding stays as it is. The trouble is things with no collision at all.

## The work, in order

### 1. People are solid to you on foot (compiled, not played)

You slide around officers, residents, clerks, kids, street crews, dogs, and other players. Lean on somebody who's blocking the way for half a second (a quarter for residents, clerks, dogs, and other players), and you squeeze by, so nobody can pin you in a doorway. That covers crews in doorways and on stairs, too.

- Only your own game moves you, and never faster than you were going, so the server's speed limit doesn't come into it.
- Officers, kids, and street crews who walk into you make you step back. Residents, clerks, dogs, and players never do, or a player could shove you onto a trap. Nobody gets backed into a hole.
- Anybody on the floor, getting up, asleep, or strung up isn't solid, and nothing's in your way while you're grabbed.

The rule is `Rules/ElbowRoom.cs`, `Play/Crowd.cs` says who's around, and `RobberMotor` does the moving.

**Still to check in Play:** a chase through a doorway, getting caught, petting a dog, a crew in a tight hallway, and whether half a second is right.

### 2. The van and people on foot (compiled, not played)

People jump clear, as picked on 2026-12-23. Officers, kids, police dogs, and work crews leap aside from a moving van and walk around a parked one, then drift back to their route. It's only drawn, so games still agree about where everybody is. The rule is `Rules/Sidestep.cs`, and `Play/Traffic.cs` keeps the list of vans.

Other players get shoved aside by your van in their own game, so nobody can block the road by standing in it.

**Still to check in Play:** how the jump looks, whether a gasp every time gets old, and a real two-player drive-by.

### 3. Cones and signs around work crews (compiled, not played)

A moving van knocks them over with a clatter. They skid off to the side and stay down until the crew packs up and takes them away. They never stop the van. Each game knocks over its own, since it's only for looks. The trash cans behind a garbage truck stay put. The rule is `Rules/Toppled.cs`, and `Play/CrewsAtWork.cs` does the drawing.

There's no sound of a cone yet, so it uses `cans_swing`.

### 4. The drone flying itself home (compiled, not played)

Straight back if nothing's in between. Otherwise it goes up, across, and down, and higher if a roof's in the way. If it's under something, it comes out first. If there's a roof over you, it lands at the nearest open spot. After 15 seconds, or if it's boxed in, it fades out and you have it back. The rule is `Rules/FlyHome.cs`.

**Still to check in Play:** landing on you while you walk, landing when you're in the van, and coming back from behind a house.

## Look at these in Play first

I couldn't tell from the code whether these are real problems.

- **Doors swinging into you.** They turn without checking who's there. Stand in the way of each kind, both directions, and in a corner. If one shoves you through a wall, it should stop until you've moved.
- **Other players cutting corners.** They're drawn in a straight line between updates (`ShowBody` in `Play/Passersby.cs`). It needs two players, one on a slow connection, running around a house. If it shows, bend the line around the corner.
- **Hopping cops, seen from the street.** The hops are new, and they may look rough with so few updates a second.

## Testing

- Rules get tests in `Tests/ClippingTests.cs`, beside the ones for loot and windows.
- Being solid has its rule tested in `Tests/ElbowRoomTests.cs`, the van in `Tests/SidestepTests.cs`, and cones and the drone in `Tests/StreetThingsTests.cs`. How they look and feel is all in the Unity client, so they need a play test.
- Steps 1 and 2 change how a chase feels, so release them apart from anything else that changes the cops.
