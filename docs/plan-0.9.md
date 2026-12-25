# 0.9: the polish plan

Written 2026-12-24, from six read-throughs of the code (0.8.25), the live server's records, the crash reports, the open GitHub issues, and some
pictures of the game from the day before. Nobody played the game for this. Anything about how it feels still needs playing.

**Nothing here is agreed yet.** The full findings, with file and line for each, are in `polish-0.9/`, one file per part of the game.

## What the live server says

| | |
|---|---|
| Real houses / with a serious set of traps | 6 / 2 |
| Recorded jobs, any kind of house | 91, half of them 33 seconds or less, longest under two minutes |
| Players who got away from another player's house | 31 of 34 (four break-ins left out that look like a test: all in one house, all dead within a second of each other) |
| Of those 31, got away with nothing | 15. In 9 of the 15, a trap or a sensor had gone off |
| Computer-run burglars caught | 0 of 9 |
| Tapes opened | 9 of 42 |
| Burglars nicknamed / evened up with | 0 / 0, of 27 cards |
| Players still insured | 7 of 9 accounts |

Small numbers from a handful of testers, so read them as hints. The pattern's still clear: build, get robbed, watch the tape, get even is the game, and
most of that loop isn't happening. Traps do chase people off, but the game calls it "Someone had a look around" and moves on.

## The steps, in order

S is under an hour, M an afternoon, L a day or more.

### 1. Getting robbed matters (built, not played)
- A light on the TV when there's a tape you haven't seen, and "Play the new tape" (M)
- Say so when the house won: "Your traps ran them off", not "Someone had a look around" (S)
- What each trap did, on the tape, and "Robbed 6 times, stopped 4" at home (M)
- "You saw their face. Their door's marked", and the red X on the map and compass until you're even (S to M)
- Older tapes from the TV, without needing a shelf (M, issue 83)
- A tape shelf shouldn't take "Play your tapes" off the TV (S)

### 2. The first hour (built, not played)
- Stop throwing away the game's messages during the intro (S)
- Teach the first sale: van, storage lot, phone (S, issue 53). The intro says "call me", but the phone's still boxed up in storage
- Say what "Prove it" is (S)
- Help for somebody who leaves the builder too early (S)
- A heading and clearer buttons on the sign-in screen, and a warning that "No account" lives on that PC (S)
- A way back to the main menu, and back online (M)

### 3. Houses that fight back
**Built 2026-12-24, not played.** Kits cost what the pieces do, and bring a breaker box if there is none.

- Warn about traps that aren't wired to anything (M)
- "Burglars still see the old house. Prove it." when there are changes that aren't live (M)
- "Rob it" becomes "Test it", and works before proving (S)
- The intro teaches a hidden trap with a wire, not a pit you can see (M)
- Ready-made traps, already wired, placed in one click (L)
- A reason for every click that does nothing (S)

### 4. Robbing makes sense
**Built 2026-12-24, not played.** Also says what killed you ("You stepped on a plate."), and there's no tape when somebody never got in, touched nothing, and no camera saw them.

- "Break in" at a window should break the window (S)
- "Locked. Needs picks or a sledgehammer", and fix the tip that says a crowbar does it (S)
- Show "Lose the police first", and fix the tip that says leaving the property is enough (S)
- Warn before you walk off the lot and end the job (M)
- "Police called" on screen, even if you never cased the house (S)
- Hint at what you missed (M)

### 5. Look, sound, and speed
- VSync on, and fewer frames when the game's in the background (S)
- Smooth edges on Medium and High (S)
- Fade between home, street, and jobs in place of hard cuts (S to M)
- Outdoor sound that carries on into a job (S)
- Load the chase and alarm sounds ahead of time (S to M; measure first)
- Low and Medium should turn down shadows properly (S, then measure)
- **Built 2026-12-24, not played:** everything above, and the porch lamps. Nothing's been seen, heard, or measured yet: compare framerates on Low, Medium, and High, and listen for a hitch when the alarm goes off
- Look again at night: pictures from 12-23 show porch lamps burnt out to white, and car and shop windows glowing green. Might be fixed since

### 6. Money worth having
Built 2026-12-24, not played.
- Shop counters say what each thing does, and scroll when there's more than nine
- Snacks go in your pocket, and onto your bench once it's full. The clerk's line says which
- Buying a shop, a license, a drone, or anything below asks "Sure?" first
- Pay, debt, shop money, and insurance say "a real day"
- The hardware store is on the fourth block. It traded places with the laundry, which now comes later. Nobody owned either
- To save up for, from the man on the phone, both for good: pearl paint for the van ($10,000, no premium needed), and a tool rack for the van ($25,000), which makes room for 9 on your belt instead of 6. The rack is in place of a bigger van, since the van already holds everything

### 7. Clearing the decks (built, not played)
- Done: the crash on certain tabs in the builder. It was the Paint tab, it was fixed in 0.8.27, and nobody's reported it since
- Done: the open bugs in the private list. Three are left on purpose, and so are the trivial ones and the speed-ups
- Done: new pictures for the store page, out of the trailer's footage
- Yours: the issues are sorted in `docs/play-checklist.md`. 36 of the 58 should be fixed. Play them, then close them

### Before strangers come in (the old 0.9)
The roadmap calls 0.9 the open beta. I'd make 0.9 the polish and do these right after it:
- [x] A way for players to report somebody, and to delete their own account. Written and tested on 2026-12-24, compiled and looked at in Unity the same day, not played by a person. Report is on the pause screen and on every card on the crew board, and reports come up in the admin window. Delete account is on the first screen. The admin window can delete one too, for somebody who can't sign in
- [ ] **Later:** the last 20 seconds with every report. The server keeps where everybody was in memory and saves the stretch around whoever reports, and it's played back in the game from their eyes. Not real video: that would cost everybody framerate, and it could be faked. Reports about a break-in only need a button that opens the tape. Dots on a map in the admin window would be the quick version. Clips go when their report does, and the privacy policy needs a line about them
- [x] Rude names are turned away when somebody signs in, the same as crews' names were
- [x] A [privacy policy](privacy.md), [terms](terms.md), and [age rating answers](paperwork.md). Written, and linked from the sign-in screen. Not on the itch page yet
- [x] A load test: twenty people on one street (`LoadTests`, only runs when it's asked for by name). Written on `main`, merged in 2026-12-24
- [ ] 0.8's own goal: 20 to 50 players, and two weeks with no lost house

## Needs a decision
1. **A light on the TV for a new tape?** The game says nothing on purpose today: "It's up to you to notice". My pick: add the light, and don't say what happened.
2. **Can you get even with the computer-run burglars?** They're hidden on purpose. My pick: yes, mark their hideout once you've seen a face.
3. **Do new ideas wait?** Carnival, gangs, bars, trading, chat, and so on. My pick: all of them wait until after 0.9. Ready-made traps and things to save up for are the two exceptions.
