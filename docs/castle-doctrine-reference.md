# The Castle Doctrine: reference notes

How Jason Rohrer's 2014 game works. Unless marked otherwise, this comes from the game's
[source repository](https://github.com/jasonrohrer/CastleDoctrine): `server/settings.php`,
`server/server.php`, `server/protocol.txt`, `gameElements/`, and `documentation/changeLog.txt`.
Numbers are the defaults in that repository. The live server could have been set differently.

The repository's `no_copyright.txt` puts the work in the public domain. It also holds paintings by
other artists, so check before reusing any art.

## The loop

1. Start a life with $2,000, an empty house and a vault.
2. Build defences. Reach your own vault to prove the house can be beaten.
3. Leave the house. It goes on the public list, showing the vault's value, robbery attempts and deaths.
4. Buy tools, pick a house from the list, and rob it.
5. Come home, watch the tapes, repair, rebuild.
6. Die anywhere, including in your own house, and you start over.

## The house

- A 32 x 32 grid including the outer walls. One entrance, in the middle of the left edge.
- Exactly one vault.
- Each family member needs a clear path to the exit.
- After changes, the owner must reach the vault without tools. Dying there is a real death.
- After a vault robbery the house must be tested again once it is edited.
- Damage stays until the owner repairs it. Damaged pieces have to be bought again.
- Things sell back for half price.

## Building prices

The server multiplies its listed prices by 0.4, so these are the prices after that.

| Item | Price | Notes |
| --- | ---: | --- |
| Wooden wall | $2 | Saw or torch |
| Wired wooden wall | $6 | Carries power |
| Steel wall | $40 | Torch only |
| Concrete wall | $92 | Explosives only |
| Window | $6 | See through it; can be smashed |
| Door | $8 | Blocks the view |
| Powered door | $240 | Worked by the wiring |
| Pit | $240 | Deadly; a ladder crosses it |
| Powered trapdoor | $720 | A pit that opens and closes with power |
| Electric floor | $20 | Deadly while powered |
| Pit bull | $320 | Chases and kills once it sees you |
| Chihuahua | $40 | Moves in response to you |
| Cat | $8 | Moves in response to you |
| Shotgun | $320 | The wife picks it up if she crosses it |
| Panic button | $20 | Pressed by family as they run |
| Power source | $80 | |
| Wiring | $2 | Also vertical-only and horizontal-only |
| Wire bridge | $4 | Crosses wires without joining them |
| Pressure switches | $20 | Toggle (starts on or off), sticking, rotary |
| Voltage-triggered switches | $8 | Normal and inverted: enough to build logic |
| Indicator lights | $4 | |

Animals set off pressure switches too, so a moving animal can be part of a circuit.

## Burglary tools

| Tool | Price | Reach | Used for |
| --- | ---: | ---: | --- |
| Drugged meat | $100 | 4 | Puts dogs to sleep (stepping on a drugged pit bull still kills you) |
| Water | $100 | 1 | Shorts out power sources and live electric floors |
| Brick | $150 | 4 | Windows, lights, doors, small animals, switches from a distance |
| Club | $200 | 1 | Windows, lights, animals, family |
| Doorstop | $200 | 1 | Jams a powered door |
| Saw | $400 | 1 | Wooden walls |
| Wire cutters | $400 | 1 | Wires, and unpowered electric floors |
| Cutting torch | $800 | 1 | Steel and wooden walls, windows |
| Gun | $1,200 | 3 | Animals and family |
| Explosives | $1,200 | 1 | Concrete, and any weaker wall |
| Ladder | $1,800 | 1 | Pits and trapdoors |
| Crowbar | $2,400 | 1 | Powered doors, voltage switches, plus what a club does |

The balance notes set the cost of getting past something at about `80 * sqrt(cost)` for walls and
`40 * sqrt(cost)` for choke points, with adjustments. Piling up expensive pieces therefore pays off
less and less, and cheap clever houses stay worth building.

## Robbing

- One robber at a time, and only while the owner is out.
- Reaching the vault ends the robbery and takes all the money and tools in it.
- While the wife is alive she holds half the house's money. It is stolen only if she is robbed too.
- Family members run for the exit, and can kill the robber if armed.
- There is a time limit of 20 minutes.
- Leftover tools vanish when you leave or reach the vault. If you die, the owner gets them.

## Anti-cheat and tapes

The most important technical idea in the game:

- A robbery is stored as **the house map plus a list of moves**.
- There is no randomness, so replaying the moves always gives the same result.
- A tape is that replay. It takes very little storage.
- The server replays the moves in its own copy of the game to check that the result is honest.
- The map is sent to the robber's computer in lightly encrypted form. A modified client could still
  read it, which matters in a game built on hidden information.

**In 3D:** this works as it stands only if the rules stay step-based and exactly repeatable. Unity
physics doesn't promise identical results on every machine. Real time would mean a server that runs
the robbery itself, with tapes recorded as positions and events.

## Problems he hit, and fixes

Most of these are in the change log, and most will come up in any game of this kind.

| Problem | Fix |
| --- | --- |
| Dying just to get a fresh $2,000 and retry the same house | "Chills": you are kept out of houses you recently entered |
| Robbing your own second account for its starting money | After you rob someone and they die, their next houses are hidden from you for a day |
| Passing tools between accounts | Leftover tools vanish when you leave or reach the vault; the owner gets them only if you die there |
| Farming new players' untouched houses | A delay before new houses are listed |
| Robbing the same weak house repeatedly | An empty vault no longer ends a robbery; bounty rises once a day per house |
| Too few houses to rob at quiet times | Abandoned houses are stocked with cash and put back on the list |
| Network trouble killing people | Endless retries, and a grace period after server outages |
| Closing the game to escape death | A robbery or self-test that is abandoned counts as a death |
| Huge circuits overloading the server | A cap on circuit steps |

He also tried paying owners a regular salary, then dropped it in favour of bounties on robbers.

## Reception

From [Wikipedia](https://en.wikipedia.org/wiki/The_Castle_Doctrine) and
[Steam](https://store.steampowered.com/app/249570/The_Castle_Doctrine/): 58 on Metacritic, and mixed
Steam reviews. Critics praised the idea and its depth. The common complaints were trial and error,
harsh failure, and how little the game explains. Those are the first things to do better.
