# Andy's extras: what goes in, and in what order

Andy has made a lot that nobody asked for in a brief. On 2026-12-23 the answer to "which of it do you want?" was all of it.
His notes are in `art/CHANGES.md` and `sound/CHANGES.md` in the assets repo. This is the order.

| # | What | State |
| --- | --- | --- |
| 1 | Crews with something to work on (`props_utility`) | Done 2026-12-23, compiled and looked over in pictures, not played |
| 2 | Christmas decorations and lights on the houses we keep | Done 2026-12-23, the same |
| 3 | Snow: the ground, roofs, falling flakes, drifts, snowmen, frost | Done 2026-12-23: December and January, compiled, looked over in pictures, and measured, not played. Not in: footprints, and a recorded sound for walking in it |
| 4 | Christmas things to buy: trees, stockings, presents, lawn things | Done 2026-12-23: compiled, tested, and looked over in pictures, not played |
| 5 | Flags and posters to buy and hang (issues #64 and #66) | Done 2026-12-23: compiled, tested, and looked over in pictures, not played |
| 6 | The Snek Nation van skin | Done 2026-12-23: compiled, tested, and looked over in pictures, not played |
| 7 | Utility boxes left out on the street all the time | Done 2026-12-23: compiled, tested, and looked over in pictures, not played |
| 8 | Parked cars | Done 2026-12-23: compiled, tested, and looked over in pictures, not played. Scenery, not to drive |
| 9 | Bad Santa and Krampus | Planned in [plan-santa.md](plan-santa.md). Santa and Krampus, on tape and on the street, are done 2026-12-23, sounds included, not played |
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

## Christmas things to buy

- They have a tab of their own in build mode, and it's only there while it's Christmas. What's already up stays up.
  Anything in storage has to wait for next year.
- Presents, the nutcracker, and the milk and cookies are valuables, so they can be stolen. The rest is furniture.
- Trees switch on and off like a lamp, and go out with the power.
- Lights along the roof are a switch on the Outside tab, like the pitched roof. They're free, and only for looks.

## Flags and posters

- Each has a tab of its own in build mode. There are nine flags, each on a pole, by the door, or flat on a wall, and
  thirteen posters, counting the snek one that was in Decor.
- Every one is an item of its own. The id says how it's flown and what's on it, like `flag_yard_pirate`. A new picture needs
  a file in `art/flags` or `art/posters`, a line in `Catalog.cs` for each way, and a price.
- `Play/Prints.cs` puts the picture on the model. The ones on poles and by the door move in the wind.

## Utility boxes

- `Crews.BoxAt` says whose box stands at each gap between houses. Electric and telephone are on the north side, where the
  poles are, and cable, gas, water, and oil are on the south. Some gaps are left bare.
- A crew only goes where its own box is, and opens that one. The sewer has its manholes, and sanitation goes anywhere.
- They stand just inside people's front yards. If somebody has a fence or anything else in the way, the box isn't there,
  except while a crew's working on it. They're not drawn from more than 75 m off.

## Parked cars

- `ParkedCars` says where they are: between two lots, at gaps where no crew has a box. There are six on a street of 32 houses.
- The street gets sports cars and pickups. The luxury sedans and convertibles are only outside houses with money, so a nice
  car still means something. The best houses have a pearl convertible, or a pearl sedan while there's snow.
- A van that was left where a car is now gets moved to the nearest free spot.
- Police cars on patrol, and ones that stop, stay clear of them. In a chase, they only go round them when they're getting by a
  roadblock, so one could still clip a parked car, and so could a cop on foot.
