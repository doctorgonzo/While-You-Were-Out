# Andy's extras: what goes in, and in what order

Andy has made a lot that nobody asked for in a brief. On 2026-12-23 the answer to "which of it do you want?" was all of it.
His notes are in `art/CHANGES.md` and `sound/CHANGES.md` in the assets repo. This is the order.

| # | What | State |
| --- | --- | --- |
| 1 | Crews with something to work on (`props_utility`) | Done 2026-12-23, compiled and looked over in pictures, not played |
| 2 | Christmas decorations and lights on the houses we keep | Done 2026-12-23, the same |
| 3 | Snow: the ground, roofs, falling flakes, drifts, snowmen, frost | Next. Check the framerate |
| 4 | Christmas things to buy: trees, stockings, presents, lawn things | Server and shop work |
| 5 | Flags and posters to buy and hang (issues #64 and #66) | Server and shop work |
| 6 | The Snek Nation van skin | Small: one more on the list |
| 7 | Utility boxes left out on the street all the time | Small. A crew then opens the one that's there |
| 8 | Parked cars | Scenery, not to drive |
| 9 | Bad Santa and Krampus | Needs a plan. They rob people, so the server has to run them |
| 10 | Rare loot | Needs a plan |
| 11 | Chimneys and fireplaces | Needs a plan. A new way in changes every house there is |
| 12 | Garage and gym | Needs a plan |
| 13 | City hall | Needs a plan. Where does it go? |

Christmas is on the 25th, so 3 and 4 come before the small ones. Nothing is released until it's asked for.

## How Christmas works

- `Rules/Season.cs` goes by the real date in UTC: December 1 until the end of January 1.
- Only houses we keep get dressed up. Players decide about their own, with what's in the shop. (4)
- About 4 in 5 of them do something. What, and whether it's nice or naughty, comes from the lot and the year, so everybody
  sees the same thing, and nothing has to be sent.
- The lights hang from the edges of the roof that face the street. They're all in one piece for each kind of bulb, and every
  house shares the same two blinking materials, so a whole street costs very little.
