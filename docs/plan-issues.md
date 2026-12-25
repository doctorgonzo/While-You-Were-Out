# Plan of attack for the open issues

2026-12-25. All 77 open issues on GitHub, checked against the code after 0.9.2.

| Where they stand | How many | Issues |
| --- | --- | --- |
| Fixed and live. Somebody has to see it work, then it's closed | 41 | The list in [play-checklist.md](play-checklist.md) |
| Fixed since 0.9.2, not released | 4 | 54, 101, 102, 103 |
| Written, tested, compiled, and looked at in Unity 2026-12-25, not released | 11 | 99, 100, 105, 106, 107, 108, 109, 112, 115, 116, 117 |
| Written, tested, compiled, and looked at 2026-12-25, not released | 1 | 114 |
| Written, tested, compiled, and looked at in Unity 2026-12-25, not released | 3 | 110, 111, 113 |
| Small asks (done, not released) | 3 | 74, 76, 78 |
| Ideas for after 0.9 | 14 | 56, 57, 58, 60, 61, 62, 63, 65, 67, 68, 69, 82, 85, 104 |

## Step 1: the server going down (117)

First, because it hits everybody at once, and a player can lose what they did.

- **Start it on its own.** `release.ps1` starts the server from whatever program ran the release, so it can be closed along with that program. It should start the way the desktop shortcut does, with nothing over it.
- **Write down why it stopped.** Nothing the server says in its window is kept. It gets a log file, with a last line when it closes properly, so a missing last line means it was killed.
- **Tell the player.** Outside of break-ins, all they get is "Bad connection" in the corner. After about 10 seconds without an answer, the game stops and says the server's gone, and carries on by itself when it's back.
- **Check what was lost.** Find out what happens to things done in the storage unit in the meantime, with a test.

## Step 2: things in the wrong place

Small, and none of them depends on another.

| Issue | What's wrong | The fix |
| --- | --- | --- |
| 99 | The barricade goes 2.6 m out from the door, right where the mailbox is | Move it over to the far side of the walk when they'd touch |
| 100 | House number digits are always 0.15 m apart, however wide they are | Space them by their real width |
| 106 | There's a ball in the road, and none on the court | **Cause found.** Nothing the player looks through was tagged as the main camera, so `Camera.main` was always null, and everything that asks where you're looking from gave up. The ball never moved off the middle of the map. The same thing kept the trash cans, the skunk's cloud, and the glitter from ever being drawn, cones quiet, and getting dumped on from doing anything. One line in `Look.Bloom` |
| 108 | One piece of dropped curb alone in a 24 m opening | Take it out now. The proper one is in art brief 30 |
| 109 | The kid's bike floats | Set it down by its lowest point. Then it doesn't matter where the model's pivot is |
| 115 | Tools on the low shelf are laid out in a row that runs into the bench leg, at a height that isn't the shelf's | Measure the shelf, and stop the row before the leg |
| 116 | The tool belt is off the edge of the pegboard, and turned so it sticks out | Hang it flat on the board, clear of the saws |

## Step 3: things that don't react

| Issue | What's wrong | The fix |
| --- | --- | --- |
| 105 | Animals only notice you | They're scared off by moving cars too, early enough to get away |
| 107 | Snow goes on every part of a car that points up, windshield and tires included | None on glass or tires, ever. The roof and hood keep theirs |
| 112 | Barricades and road closed signs are only for show | They get knocked over like cones, and everybody sees it. That also covers most of 113 without new art |

## Step 4: small asks

- **74, restocking:** done since 0.8.23. Shops and houses nobody lives in both restock in 30 to 60 minutes, down from 2 to 4 hours. Close it once played.
- **76, work trucks:** written, tested, and compiled 2026-12-25. All six kinds were seen in the right place. They pull up along the front of the next house, as far as the first police car's spot allows. The bucket truck, the sewer truck, and the van at the phone booth stay by their work.
- **78, police dogs:** written, tested, and compiled 2026-12-25. The prompt, both lines, and being followed all worked in the game. You step up to it, the dog looks happy, and an officer out walking stops for it, then carries on. The hand goes on top of its head, on a short floating arm, seen on a police dog and on a Lab in its yard. Petting a terrier hasn't been seen. You can pet a calm one that's out with its officer, who stops and watches. One pat's fine. Keep at it, and they follow you. One that's let loose on you at a house still goes for a steak, chips, or a hot dog.

## Step 5: one compile, then one look

Everything above in one go: a picture for each thing in step 2, and a short run for each in step 3. Then the full tests, as part of the release.

## With Andy's new art and sounds

- **110 and 111, court lines and hoops:** the painted lines lie over the pavement, and the hoop's new footing is around its pole. The ball rolls under the board now and bounces off the pole.
- **113, broken barricades:** a bump tips a police barricade over, and hitting one at 6.5 m/s or more snaps it in half. A road closed sign only ever gets knocked flat. The standing ones don't flicker any more.
- **114, a smashed glass shop door:** done without new art, and then a model of one came too, so it's a choice between them. The door's own metal frame hangs open with bits of glass left in it, the rest is on the ground, and it sounds like glass.

- **108 and 109, again:** the way in to the storage lot has a dropped curb all the way across, and the kid's bike is a new model that lies flat by itself.
- **101, the gates:** each kind of gate has its own sound.
- **Shops** sound like what they are inside, and like nobody's there once they're shut. The basketball has its own sound in snow, and the spray can is one steady hiss.

## Closing the 41

They don't need code, only somebody to look. They're sorted by place in the play checklist, so one evening gets through most of them. 73 and 91 can't be checked yet, since those two shops aren't on the live street.
