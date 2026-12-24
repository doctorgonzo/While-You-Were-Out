# Bad Santa and Krampus

Written 2026-12-23. Steps 1 to 3, Bad Santa and Krampus on tape and on the street, are written, tested, and compiled, and they've been looked over in pictures. Nobody's played any of it. His sounds are in too. Andy's made all the art: a mall Santa gone wrong, and a monster with his own skeleton and moves.

**The idea:** two more burglars of our own, only in December. Bad Santa is the joke. Krampus is the scare, and he's for people who've been robbing.

## What we've already got

Five burglars of our own rob houses while people are out, about once a day each (`docs/plan-burglars.md`). The server plays the whole break-in
through the same referee a player goes through, and it comes out as an ordinary tape. Each one has a house on the street with what he stole in it.

Both of these can be more of the same: another `Crook`, with his own habits, body, and time of year. So they can't cheat, traps work on them, and
insurance covers new players, all without new code.

**What that means:** you see them on the tape, not in your house. Our burglars only come while you're out, and walking in on one is a much
bigger job that none of the five can do yet.

## 1. Bad Santa

- **When:** all of December and New Year's Day, the same as the decorations. In that time, about one visit in four is his.
- **What he does:** in at the front door, slow and heavy. He raids the fridge and squats in front of the TV for a bit. Then he takes a present, if you've got one out, and
  maybe something small to go with it.
- **What he leaves:** the TV on. The fridge is open on the tape, but shut by the time you're home, like the houseguest's.
- **How he looks:** the `male_bad_santa` skin, belly, dirty coat, and a beard pulled down. The sack's on his back, with the candy cane crowbar in his hand.
- **What beats him:** anything. He never looks down.
- **Where he lives:** one of our houses, like the others. It keeps what he took after Christmas, so it can still be stolen back.

## 2. Krampus on tape

- **Who he comes for:** only people who've robbed somewhere since December began. Each different place robbed, ours included, adds a tenth, up to half of all visits.
- **How often:** once each December for each house, and never on a new player's first visit. If the house gets him, he's done for the year.
- **When:** only when it's night in town, which comes round every hour.
- **What he does:** smashes in, runs on all fours, stops to sniff, and takes up to **three** of your best things. That's one more than the others ever take.
  Never the vault. The last thing he does is find the camera and laugh at it, if you have one.
- **What he leaves:** coal where each thing was, and his card on the wall. They're scenery, so the house doesn't have to be proved again, and one click cleans them up: "Sweep up the coal", with the building tools.
- **What beats him:** traps he can't see. He walks around the ones that show, and none of our ready-made houses gets him. Kill him and nothing's lost, and you get his basket to keep, once. It can't be sold.
- **To try him:** start a test server with `--testBurglars true --testBurglar 7 --testHour 23`, and leave a house empty.

## 3. Krampus on the street

What makes him scary is seeing him before he's robbed you.

- Now and then on a December night he's at the far end of the street, under a light, looking at you. Get within 25 m and he drops to all fours and is gone behind a house. (It was going to be 40, but from there he's too small to see properly.)
- People inside a house don't scare him off, so he can stand there and watch you rob it.
- He's out about seven times a night in town, for a minute or two each, somewhere on the map. There's only ever one of him, and he leaves shops alone.
- You hear bells and chains first, from 65 m. They're made up by the game until there's a recording.
- He leaves hoofprints in the snow, there for five minutes after he's gone.
- It comes from the clock, the way utility crews do, so everybody sees the same thing. He can't touch you, or be hurt.

## Not this year

- **Down the chimney, and the fire that keeps him out.** His moves for both are made, but no house has a chimney yet. That's row 11 of `docs/plan-andys-extras.md`.
- **Being home when he comes.** It's the best version, and it needs a burglar who can hunt, hide, and be fought live. Worth doing for next December, and it'd work for all of them.

## Watch out for

- **He's 2.5 m tall and doors are 2.1.** The referee treats him as the same size as anybody. He has to hunch, or his horns go through the wall over every door.
- **He's 13,000 triangles.** One at a time, and none on slow settings from far away.
- **Coal can't be loot.** A house with different loot in it has to be proved again.
- **Old tapes have to play in July,** so their bodies stay in the game all year. Only the visits stop.
- **Things that count burglars:** hideouts take a lot each, the lessons they learn go by number, and the setting for trying one out stops at 5.
- **Sounds:** done 2026-12-23, with what Andy made. On tape he sniffs, stuffs his basket, laughs, swipes, and roars, and his hooves are heard. On the street there are bells, hoofbeats, and a growl right before he runs. `krampus_breath` and `chimney_scrape` aren't used yet.

## The order

| Step | What | Size |
| --- | --- | --- |
| 1 | Bad Santa | Done 2026-12-23, not played |
| 2 | Krampus on tape, with the coal, the card, and the basket | Done 2026-12-23, not played |
| 3 | Krampus on the street | Done 2026-12-23, not played |
| 4 | Sounds for him | Done 2026-12-23, not heard in the game by anybody |

**How we'll know it works:** the tests that send every burglar through every ready-made house send these two as well. Nobody gets stuck, and the referee
never has to put one back. New ones check the dates, who Krampus can come for, and that he only comes once.

**The catch:** none of it's seen by anybody until there's a release, and a release also carries the jail steps, the snow, and everything since, none of which has been played.

## What I picked, and nobody's decided

1. **He takes three things.** The rule since 2026-12-20 is one or two. Three makes him worth being scared of, and once a year makes it fair.
2. **The basket's a prize for killing him.** The rule is no prizes, so that nobody farms them. Once each, that can't be sold, can't be farmed.
3. **Only people who rob get him.** Somebody who only ever builds never sees him on a tape, but can still see him on the street.
