# Polish pass plan (2026-12-21)

Built from a read of the code, not from playing. Every item names a file and line (paths under
`Game/Assets/WhileYouWereOut/Play/` unless they say otherwise) and says what "done" looks like. Line
numbers are as of commit `536a753`; they will drift.

Items are grouped into phases. Do the phases in order: each one makes the next cheaper. Inside a phase,
items are ranked by how much a player will notice.

Effort: **S** under an hour, **M** an afternoon, **L** a day or more.

---

## Phase 0: Blockers (before any polish)

Polish is pointless on top of these.

| # | Issue | Effort | Done when |
|---|---|---|---|
| 0.1 | **#9: Build mode shows an empty blue screen.** Nobody can build, so nobody can play. | M–L | Build mode shows the house and grid on a clean install and on Andy's machine. |
| 0.2 | **#8: Selling by phone in the storage unit fails.** The red text is the "only in your storage unit" refusal, shown while standing in the unit. Look at how the phone call decides the player is in the storage unit. | S–M | "Sell one" and "Sell all" work inside the unit, and the refusal only appears outside it. |
| 0.3 | **#7: Police on their way vanish when the game switches from the break-in back to the street.** Patrol state isn't handed from the break-in to the street. | M | Cars still on their way keep driving to the house after the cut. |
| 0.4 | **A half-written save locks the player out of their house.** `OnlineHouse.cs:172-177`: a file with only a number and no newline makes `lines[1]` throw `IndexOutOfRangeException`. The `catch` doesn't cover that, so the file stays and loading fails on every launch. | S | Check `lines.Length > 1` and catch `Exception` (not cancellation). Add a test with a truncated file. |
| 0.5 | **Saves are written in place.** `OnlineHouse.cs:197`, `Settings.cs:91`, `CrashReports.cs:111`. A crash during a write tears the file. With 0.4 it can lose offline edits silently (`.broken` only goes to `Debug.LogWarning`). | S | One `AtomicFile.Write(path, text)` helper (write `.tmp`, then `File.Move(tmp, path, true)`) used by all three. When a `.broken` or `.overtaken` file is made, the player sees "Some changes that weren't sent couldn't be recovered." |
| 0.6 | **#2: Kids slide instead of walking.** Still needs an in-editor look (the clip data and code already look right). | ? | Andy reports what the kid's Animator is doing at runtime. |

---

## Phase 1: The four moments that make or break a session

These are the beats every player hits every session. The robbery is the game. Make it hit.

### 1A. Getting hurt and dying (`RobberPlayer.cs`, `Prototype.cs`)

| # | Now | Change | Effort |
|---|---|---|---|
| 1.1 | Knocked down: only the camera tilting (`_roll` toward 70° at a linear 420°/s, `RobberPlayer.cs:216-229`). No shake, no flash, no pause. | Camera shake (0.12 m, 14 Hz, decays over 0.35 s); red flash (alpha 0.35, fades over 0.25 s); hit-stop of 0.06 s at `timeScale 0.05`; ease the roll with `Lerp(_roll, target, 1-exp(-12·dt))`. Put shake and flash in one small `Jolt` class so traps, bites and the crowbar can share them. | M |
| 1.2 | Death cuts to 92% black in 0.5 s (`Prototype.cs:1911`), and the title pops in at full opacity on frame 0 (`:1918`). Busted gets a 2.2 s freeze; trap deaths get nothing. | Hold 0.6 s first (let the fall and the zap sound land), then fade over 0.8 s. Title alpha `Clamp01((dark-0.4)/0.4)` sliding up 12 px; detail line 0.3 s later. | S |
| 1.3 | The home-defence death screen pops its text the same way (`Prototype.cs:1877-1879`). | Same staggered fade as 1.2. | S |
| 1.4 | End timings are set separately: `EndPause` 2.8 (`:12`), `FreezeFor` 2.2 (`:1468`), fade divisors 0.5/1.5 (`:1911`), music delay 2.2 (`:1445`), van drive-off 0.6 (`:1444`). | One `EndBeats` table: hit 0, title 0.8, sting 1.0, "continue" accepted 2.5. Do this **first** in 1A; 1.2, 1.3 and 1.6 then read from it. | S |

### 1B. Taking things

| # | Now | Change | Effort |
|---|---|---|---|
| 1.5 | Loot vanishes the frame you take it (`HouseView.cs:1707`, `SetActive(false)`). | Move it toward the hand over 0.15 s while scaling 1 → 0.6, then hide it. Show a "+$X" near the crosshair (rises 30 px, fades over 0.8 s). | M |
| 1.6 | The money counter snaps (`Prototype.cs:1967`). Escape shows "Got away / $X in the van" at full opacity (`:1914`), and `music_job` comes in at 2.2 s, after the screen has already gone black. | Ease the counter toward its value (rate 8/s) and scale it to 1.25× in white for 0.2 s when it goes up. On escape, count the total up over 1.0 s (at most 20 ticks) and bring `music_job` forward to 1.0 s, so the score's stings and the escape screen land together. | S |

### 1C. Prompts and the hold bar (`Prototype.cs` robbery HUD)

| # | Now | Change | Effort |
|---|---|---|---|
| 1.7 | Prompts pop on and off at the edge of the 2.5 m use range and flicker (`:1889-1891`, `:1949-1950`, the walker at `:1758`). | Each prompt slot gets its own alpha: fade in at 12/s, fade out at 6/s, wait 0.1 s before hiding, and keep the last text while it fades. | S |
| 1.8 | `ToolPrompt` (`:1957`) and `OtherPrompt` (`:1950`) both sit at y = 428 and overlap. | One stack (400 / 428 / 456 / 484) for all four, like the home screen already does. | S |
| 1.9 | The hold bar is a bare 160×5 fill (`:1951`). It snaps to 0 on release (`RobberPlayer.cs:504`). | Dark track behind it at alpha 0.5; white flash for 0.12 s plus a click on completion; drain at 4/s on release. | S |

### 1D. The van and the street (`StreetPlayer.cs`)

| # | Now | Change | Effort |
|---|---|---|---|
| 1.10 | Getting in cuts from first person to a chase camera 7 m back (`:600-612`, `:762`). Getting out is the same (`:772-780`). | Start the chase camera at the old eye position and ease to the chase position over 0.5 s; the reverse on getting out. (Fall back to a 0.25 s fade if the camera goes through geometry.) | M |
| 1.11 | The chase camera goes through houses and the storage door (`:764`). | SphereCast (radius 0.3) from the van, pull in to the hit, ease back out at 4 m/s. Distance goes from 7 to 8.5 m with speed, plus 6° of FOV at top speed. | M |
| 1.12 | The storage unit teleports you with a snapped view (`:657`, `:690`), and on the way out it moves you before the door rolls. | 0.2 s fade around both teleports; wait for `Roll` on the way out. | S |

---

## Phase 2: Words and readability

Mostly S items, and many can go into one commit each. The UI brief (`docs/briefs/ui-01-2026-12-21.md`)
covers the look: palette, bevels, Builder layout. This phase is about the **words**, and it holds no matter
what the brief changes.

### 2A. Messages

| # | Where | Change |
|---|---|---|
| 2.1 | `Prototype.cs:1691`: every `Notify` is red (`Gui.Bad`) in the middle of the screen, including "That's $X for your vault." (`:313`). | `Notify(string text, Tone tone = Tone.Bad)` with good (green), info (ink) and bad (red), drawn as a boxed toast near the top. Go through every `Notify(` call and give it the right tone. |
| 2.2 | `StartScreen.cs:129`, `Homebody.cs:256`, `Lookout.cs:112` print `e.Message` to the player. | Move `Prototype.Explain(e)` into `Online` and use it at all four places. |
| 2.3 | `Prototype.cs:675` (`${paid}`) and `:664` (`${visit.Bill}`) aren't formatted. | `:n0`. Then grep for `\$\{[^}:]*\}` to catch the rest. |
| 2.4 | `StartScreen.cs:464`: the warning that the server's owner can see every house is red at size 15, so it reads as an error. | Gold, as information. |
| 2.5 | `Builder.cs:1374`: "Some floor here isn't walled in…" floats in dim text at size 13. | Make it a warning in `_problems`: "Some floor isn't walled in. Put walls round it and it gets a roof." |

### 2B. Key names (wrong for controllers and after rebinding)

| # | Where | Change |
|---|---|---|
| 2.6 | `Prototype.cs:1963`: "G  Put down…" is hard-coded. | `Keys.Name(Act.…)`. |
| 2.7 | `Builder.cs:420`: "R how long". `:1380` only replaces "R turn". | Write tips with tokens (`{Turn}`, `{Click}`) and fill them in at one place. |
| 2.8 | `Builder.cs:351-355, 387-390, 404, 1379`: "Click a grid line" and similar. | `{Click}` becomes the pad's South button name on a controller. |
| 2.9 | `TapeScreen.cs:501, 551`: "LB RB camera" is fixed and appears twice; on keyboard it says "Number keys camera". | Build "1–N  switch camera" (or the pad's buttons) from the bindings, once. |
| 2.10 | `Lookout.cs:158`: shows the Drone key next to "Sprinklers". | Label it "Turn on sprinklers", or add an `Act.Sprinklers` alias. |

### 2C. Plain words

| # | Where | Change |
|---|---|---|
| 2.11 | `Builder.cs:421-422`: wiring parts "Both" and "Not". | "Only if all" and "Opposite", with tips that say what they do. |
| 2.12 | `Homebody.cs:134`: "Call the man". | "Call the fence" (`FirstNight.cs:232` already makes him "me" on your phone). |
| 2.13 | `FirstNight.cs:171`: "Prove it" is used before it's explained. | "Now press Prove it. You'll walk through your own house: touch everything worth stealing and get out alive, and it goes live." |
| 2.14 | `FirstNight.cs:152-156`: points at groups by name ("It's under Valuables"). | Store the Catalog group key with each row, and pulse that tab in the Builder while the row is unchecked. |
| 2.15 | `Homebody.cs:67-68`: "There's no power" and "You need a TV…" show with a key name but do nothing. | Draw them dim without the key name, or say what to do ("No power. Find the breaker box."). |
| 2.16 | `Prototype.cs:1701`: "Quitting counts as dying" is dim until you click. | Red during a robbery; the button reads "Give up (counts as dying)". |
| 2.17 | `Prototype.cs:1763-1765`: the "Look around on foot…" help stays forever. | Hide it once the player has driven up to a house (keep that in Settings), and keep only the pause key. |
| 2.18 | `TapeScreen.cs:517, 532` (all caps) and `:506, 554` (sentence case). | One style for section labels, the Settings headers included. |
| 2.19 | `TapeScreen.cs:542`: the main button reads Cancel / Done / Rob it again in the same spot. | "Rob it again" as the main (pink) button; "Done" only when you came home; "Cancel save" moves next to the recording light. |

### 2D. Size and layout

| # | Where | Change |
|---|---|---|
| 2.20 | Sizes 12–13 become unreadable at Text size 0.85 (`Settings.cs:126`): `Prototype.cs:1745, 1782`, `TapeScreen.cs:538-539, 566-567`, `SettingsScreen.cs:248`, `Builder.cs:1374`. | `Gui.Text` never draws below 15 after scaling. Raise those calls to 15. |
| 2.21 | `Prototype.cs:1730`: the nearby-house line is one long ternary into a 600-wide box, and it clips. | `NearbyLine()` returns two lines: the name, then the details dimmed. |
| 2.22 | `Builder.cs:1367, 1374`: boxes at `x - 550` and `x - 250` hit the left panel on 4:3. | Size with `CalcSize`, and keep it right of the left panel. (Make sure the UI brief's problem box doesn't keep these numbers.) |

---

## Phase 3: Sound

Note: recorded audio isn't in git (`.gitignore` leaves out `Game/Assets/Sounds/` and `Sounds.asset`, under the
Sonniss licence). A fresh clone only has what `Sounds.cs`, `Tunes.cs` and the others synthesize.

| # | Item | Effort |
|---|---|---|
| 3.1 | **43 recorded sounds have no stand-in**, so a fresh clone has silent ambience (day, night, house, storage, rain), dogs, phone, tapes, van brake, handcuffs, `ui_hover` and more. `Sounds.cs:257` still says `dog_*` sounds are "on their way", but brief 17 delivered them. Give each one at least a quiet stand-in, so missing files show up as wrong rather than silent. Decide whether CI should build `Sounds.asset` for testers. | M |
| 3.2 | Screens with no UI sounds: opening the pause menu (`Prototype.cs:1313`), `OutfitScreen.cs:82,88`, `PackingScreen.cs:74`, `ScreenWall.cs:97`, `Lookout.cs:81-84`, tape pickup in `Homebody.cs:48` (`tape_take` exists). These screens test hits with `Rect.Contains` and skip `Gui`'s click and hover. Draw them through `Gui` buttons and they get sound for free. | S |
| 3.3 | Footsteps: fixed `_strideLeft = 1.5` (`RobberPlayer.cs:811`, `StreetPlayer.cs:722`), always at the same pitch, because `PlayClipAtPoint` can't vary it. | Stride 1.2 walking, 1.7 sprinting, 0.9 crouching. A small pool of AudioSources with ±6% pitch and ±10% volume. Use the pool for every repeating sound (tools, doors). | M |
| 3.4 | Tool loops stop dead (`RobberPlayer.cs:200-202, 272`). Busted cuts the breathing (`:194`). | `Sounds.Fade(…, 0.15 s)` tails; lower ambience 6 dB during `FreezeFor`. | S |
| 3.5 | A crowbar swing that hits nothing is silent (`RobberPlayer.cs:742-756`). | A lower-pitched whoosh on a miss; on a hit, a 0.05 s hit-stop plus the hand jolting back 0.06 m (through `Jolt` from 1.1). | S |
| 3.6 | Sound brief 18 (22 tracks): the score, stings, stations and TV music. The game side is built (`536a753`), so only the recordings are missing. | partner |
| 3.7 | Out-of-date comment at `Sounds.cs:335` ("Nobody's recorded" arcade_game; brief 11 did). | S |

---

## Phase 4: Things in the world

| # | Item | Effort |
|---|---|---|
| 4.1 | Doors, trapdoors and the vault all turn at a linear 260°/s (`HouseView.cs:1933`). | Speed and easing per hinge: trapdoor about 900°/s with 6° overshoot; door with a critically damped spring of about 0.35 s; vault ease-in-out over 1.2 s. | M |
| 4.2 | A window breaking swaps the model and plays a sound (`HouseView.cs:1734-1745`, `RobberPlayer.cs:714/751`). | A burst of 20–30 shards (one pooled ParticleSystem); 0.04 m `Jolt` on contact. | S |
| 4.3 | The pressure plate snaps (`HouseView.cs:1767`). | Move it over 0.08 s plus a click. | S |
| 4.4 | Switching tools is an instant `SetActive` (`RobberPlayer.cs:577`). | Lower the hand 0.15 m over 0.1 s, swap, raise it over 0.12 s; flash the belt slot. | S |
| 4.5 | The flashlight toggles instantly (`RobberPlayer.cs:213`). | 0.06 s ramp with a one-frame flicker. | S |
| 4.6 | A landing only plays a sound (`RobberPlayer.cs:807`); the window climb is a linear lerp (`:795-803`). | Dip 0.08 m on landing, back up over 0.25 s. Smoothstep the climb, pitch the view down 15° at the top, and play `land` at the end. Head-bob as an **option**, off by default. | S |
| 4.7 | Shapes made in code that need models: garbage bag (`CrewsAtWork.cs:177`), mohawk (`RobberBody.cs:93,330`), pit spikes (`HouseView.cs:637`), window shards (`:1132-1151`). | Art brief for garbage bag, mohawk, spikes and shards. | partner |
| 4.8 | Unused box fallbacks for things that now have models: `StreetPlayer.cs:304`, `PoliceCar.cs:23`, `Drone.cs:28`, `DogBody.cs:50`, `RobberBody.cs:125, 363`, `StreetSign.cs:53-62`, `Homebody.cs:56`, `HouseView.cs:534, 1318`, `StorageYard.cs:75`. | Delete them, or turn each into a `Debug.LogError` plus a magenta box so a missing model can't hide. | S |
| 4.9 | Animation names fall back silently (`DogBody.cs:110`: `Find(name) ?? Find("idle")`; `RobberBody` asks for 24 pose names). This may be how #2 hides. | Log once for each missing clip name. Andy runs the game with a clean console and reports. | S |

---

## Phase 5: Robustness and performance

| # | Item | Effort |
|---|---|---|
| 5.1 | `Online.cs:181` (and :78, 109, 155, 210): `EnsureSuccessStatusCode` turns 500 and 429 into "Can't reach the server". The sender retries every 4 s forever, and ignores `Retry-After` (`Server/Doors.cs:39`). | A `ServerError(status)` exception. 429 waits for `Retry-After`; 5xx backs off (4, 8, 16 … up to 60 s) with "The server is having trouble; your changes are safe here." Only socket errors and timeouts count as "can't reach". | M |
| 5.2 | `OnlineHouse.cs:250`: Flush can wait for the whole 10 s timeout, blocking `BuyShop` with nothing on screen. | 5 s limit and a "Saving…" indicator. | S |
| 5.3 | `Online.cs:176`: the token is read from disk on every request, and an `IOException` there isn't caught. `Online.cs:24`: `server.txt` is read on every access. | Keep both in memory: set at sign-in, cleared on 401. | S |
| 5.4 | Break-in events never unsubscribed: `Prototype.cs:1148-1149` and `:356-360` (`PutBack`, `Revealed`, `Ended`). | Keep the delegates in fields and `-=` them at teardown (`:540`). | S |
| 5.5 | Allocations every OnGUI: `Prototype.cs:1960, 1966` (pockets: LINQ plus `string.Join`), `:1917`; `RobberPlayer.cs:103` (`Belt` property builds a list each read, used every OnGUI); `MoneyScreen.cs:233`; `SettingsScreen.cs:180-232`. | Cache them and rebuild only when something changes. Check with the Profiler's GC Alloc column during a robbery: the goal is 0 B per frame from the HUD. | M |
| 5.6 | `TvScreen.cs:18, 124`: static materials and textures that are never destroyed. `_buzz` loops are stopped, not destroyed (`Prototype.cs:1151, 1580`). | Destroy them on replacement or at scene end; clear the statics with `RuntimeInitializeOnLoadMethod`. | S |
| 5.7 | The house is built in one frame (`HouseView`, `StorageYard.cs:265-309`). | Profile a big house first. If it takes over 100 ms, spread it over several frames behind a "Moving in…" card. | M |
| 5.8 | Server: no `UseExceptionHandler` (`Server/Program.cs`); `Server/Houses.cs:62` sends parser errors back to the client. | Generic `Results.Problem`, with the details logged to Terminal. | S |
| 5.9 | Linux-only test failures: the backup test (`FileShare.None` isn't enforced on Linux or macOS) is a real risk for a Mac-hosted server. | Lock with a lock file rather than relying on `FileShare`. | S |

---

## How to run it

- **One commit per item, or per table row group in Phase 2.** Small commits are easier to bisect when Andy
  finds a regression.
- **Build three shared pieces first; much of the rest uses them:**
  - `AtomicFile` (0.5)
  - `EndBeats` (1.4)
  - `Jolt` for shake, flash and hit-stop (1.1)

  A Fade/Tween helper for prompt alpha, door easing and the loot move (1.5, 1.7, 4.1) comes right after.
- **Playtest after Phase 1 before going on.** It's the one phase where numbers (shake size, hold times) need
  someone to feel them. Andy should rate each item 1–3 (too little / right / too much).
- **Not in this pass:** new features, the clerk shift and home idea, the Builder layout rework (that's the
  UI brief's job; Phase 2 leaves its words ready for it).

## Things I couldn't check from here

- Whether any recorded file is actually missing (the audio isn't in git).
- Animation clip names inside the FBX files.
- Real frame times and load times. 5.5 and 5.7 need a Profiler run on real hardware.
