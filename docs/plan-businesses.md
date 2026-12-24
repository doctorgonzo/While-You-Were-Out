# Twenty businesses

**Status:** built. All 20 kinds of shop are on the street, since 0.7.25.

The art for 17 new businesses landed on 2026-12-20 (`models_all(15)`, clerks in `Cmodels_all(7)`). With Thrifty Basket, Starlite and
Buzzy's that's 20. **All four picks below were decided on 2026-12-20.** Every price, hour and value here is a placeholder.

## The picks

1. **Where they go: the same two shop lots on every block (lots 3 and 6 of 8), but each block gets a different pair.** No house lots are
   lost, and the streets stop looking alike.
2. **How deep: every one is hand-made**, like the grocery and the gas station: its own floor plan, cameras, safe, back room and a trap. They
   ship in waves of about five.
3. **Players can open any of the 20** on a lot of their own, not just the first three.
4. **The bank is a big score, and harder**: a vault behind a locked door with gold bars and money bags in it, more cameras, and the police
   get there sooner.

## How they're built

- A shop's clerk route, what's behind the counter and what's "the back" used to be typed in by hand. The new ones get them worked out from
  the building, the same way a shop a player builds does. So every hand-made shop also passes the same checks a player's shop has to
  (a counter with a register, room for customers, goods on the floor, a safe in the back, no traps out front). The tests check all of them.
- The ids are the clerk skin names (`pawn`, `liquor`, `bank`, and so on), so each shop finds its clerks with no table. The new shops have
  one man and one woman each; the grocery, gas station and Buzzy's keep their three of each.
- Outside: the sign over the door, an awning in the brand's color over the front, and each shop's extras (the pawn balls, the liquor
  neon, the barber pole, the street clock, an A-frame, a welcome mat). The pawn shop and the liquor store get bars on their windows.

## The twenty

| Id | Name | Price / a day | Hours | Its loot | Wave |
|---|---|---|---|---|---|
| grocery | Thrifty Basket | 6000 / 300 | 7 to 23 | till, deposit bag, cigarettes | built |
| gas | Starlite | 8000 / 400 | all night | till, lottery tickets, cigarettes | built |
| buzzys | Buzzy's Burgers | players only | 10 to 24 | till | built |
| bank | First Penny Savings | 20000 / 900 | 9 to 17 | gold bars, money bags, safe-deposit boxes | 1 |
| jeweler | Golden Hour Jewelers | 12000 / 500 | 10 to 19 | watches, rings, necklace boxes | 1 |
| pawn | Lucky Loan | 7000 / 350 | 9 to 21 | guitars, TVs, jewelry | 1 |
| liquor | Corner Spirits | 7000 / 350 | 10 to 24 | bottles, cigarettes, lottery tickets | 1 |
| pharmacy | Mercy Drug | 8000 / 400 | 8 to 22 | pill bottles | 1 |
| video | Rewind Video | 5000 / 250 | 10 to 24 | tapes, VCRs | 2 |
| records | Spin City Records | 4500 / 220 | 11 to 21 | records, stereo | 2 |
| arcade | Pixel Palace | 6000 / 300 | 12 to 24 | arcade machines, the token machine | 2 |
| toys | Toy Box | 5000 / 250 | 9 to 20 | giant teddy, game consoles | 2 |
| tvrepair | Mr. Fix-It TV & VCR | 4500 / 220 | 9 to 18 | TVs and VCRs in for repair | 2 |
| pizza | Tony's Pizza | 5500 / 280 | 11 to 24 | till | 3 |
| donut | Holey Moley Donuts | 4500 / 220 | 5 to 14 | till | 3 |
| diner | Moonlight Diner | 6000 / 300 | all night | till, jukebox | 3 |
| florist | Petal Pushers | 4000 / 200 | 8 to 18 | bouquets | 3 |
| laundry | Suds City | 4000 / 200 | 6 to 24 | the change machine | 3 |
| barber | Clip Joint | 3500 / 180 | 9 to 19 | till | 3 |
| hardware | Nuts & Bolts Hardware | 5500 / 280 | 7 to 19 | tools | 3 |

The license to open your own is the same for all of them for now: $3,000, as it is for a Buzzy's today.

## Which shops are where

The bank's shops go around in one fixed order, two to a block. The order is set once, for all 19 of them (Buzzy's is never the bank's),
so a block's pair doesn't change later. (It changed once, in 0.9: hardware and laundry traded places, before anybody owned either, so even the smallest street has a hardware store.) Until a shop's wave is built, its turn goes to a grocery or a gas station.

**Watch out:** that means a lot can change from a grocery to something new when a wave ships. A shop somebody bought keeps its own
building (the saved file says what it is), but before each wave goes out, check that nobody has bought a grocery or gas station on a lot
that's about to change.

## The bank

- The vault is its own room in the back, behind a locked door, with the round vault door as the wall. The gold bars and money bags are in
  there. The safe-deposit boxes line the wall.
- The police get there in 55 seconds, not the 85 every other shop gets.
- More cameras than any other shop: the lobby, the tellers, the back hall and the vault.

## Wave 1, built on 2026-12-20

The bank, the jeweler, the pawn shop, the liquor store and the pharmacy. Each one passes the same checks a player's shop does, has three
cameras (the bank has four), a safe in the back and a trap. On the street they come up on blocks 1, 2, 4 and 6 of the first eight; the rest of
the turns are still groceries and gas stations. The bank's money screen picks the kind of shop to open with arrows, one at a time, and the
builder only shows the fittings that kind of shop uses.

- **Art note:** each 1 m awning has its own dark side flaps, so a long run shows a fin every meter. Worth asking for a version without
  them, or with the flaps as their own piece.

## Later

- **Tapes from shop robberies play on the TV news station.** (Asked for on 2026-12-20, to do after the businesses.) Every shop has about
  three cameras for this.
