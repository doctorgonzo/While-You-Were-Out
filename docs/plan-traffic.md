# Traffic and people on the street (issue 22)

The street should feel alive, and push back when you drive like an idiot. Five parts, all agreed on 2026-12-24:

1. **Cars look where they're going.** They slow down, stop, honk, and go around whatever's in the road. If there's no way through, they turn around.
2. **Bumps.** Hit a car and you both get jolted. Ram a cop car and they come after you.
3. **Neighbors drive.** Day and night, and fewer of them late. They pull over for sirens and stop for people.
4. **People react.** They yell when it's close, run from crashes and chases, and stop to stare at an arrest or a robbery.
5. **Grown-ups on the sidewalk.** Joggers, the mail carrier, and people out for a walk.

## The rules

- Grown-ups can get knocked down. They get up angry, and a cop who sees it comes after you. Nobody dies.
- Kids always get clear.
- Nobody can block the police with a van. On a call they go around, and they always get there on time.
- No stealing neighbors' cars yet. That's issue 56.

## How it works

Everybody has a timetable that comes from the clock, so every game knows where they'd be (`Rules/Motorists.cs`, `Townsfolk.cs`, `CrewTrucks.cs`, `Patrols.cs`).
Near a player, the server works out how late each one is, and how far over to the side (`Rules/Motoring.cs`, `Bystanders.cs`, run by `Server/Traffic.cs`).
Games draw what they hear, and go by the timetable otherwise (`Play/Drivers.cs`). A player's own game says what their van hit, and the server checks it before it believes it.

## Known limits

- A car that's been stuck for over a minute stops minding other cars, so it can drive through one. With an open road that's a few times in two days. With a van left across
  the road for an hour, it's a lot more.
- `car_horn` and `car_crash` are made up by the game, and the yelling is borrowed, until sound brief 25 is done.
