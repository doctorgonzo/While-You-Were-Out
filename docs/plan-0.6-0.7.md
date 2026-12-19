# The plan for the rest of 0.6 and all of 0.7

Written 2026-12-19, from where 0.6.0 left off. The [roadmap](roadmap.md) says what each version is for. This says what gets built,
in what order, and what has to be decided first.

Each numbered release is something to play. If one drags, its "goes first if we're short" line gets cut, and the rest ships.

| Release | Name | Waiting on |
| --- | --- | --- |
| 0.6.1 | Somebody's home | Out. Needs two people playing it |
| 0.6.2 | Reasons to stay in | Out. Needs an evening at home |
| 0.6.3 | Grudges | Out. Needs two people with a reason |
| 0.6.4 | Your own server | Decisions 2 and 3 |
| 0.7.0 | Plays on your machine | Nothing |
| 0.7.1 | Looks the part | The open art and sound briefs |
| 0.7.2 | The first ten minutes | 0.7.0 |
| 0.7.3 | The tape room | Decision 5 |
| 0.7.4 | The shop window | Decision 4, and good tapes |

## 0.6

### 0.6.1: Somebody's home

Released 2026-12-19:

- Walk around your own house, carry your things about, hang blinds and curtains, look out of the windows.
- Walk in on a burglar. Grab them, and they drop everything. They can shove you over and run, or hide from you in the dark.
- Three ready-made houses, for anyone who'd sooner not draw their own.
- Errors that say what's wrong, where it is, and what to do about it.
- Hanging things on walls goes by the wall you're pointing at, and the walls come up by themselves.

Left to do: the two of us play it, then tune how close, how dark and how long.

**Done when:** one of us catches the other, and both of us have a story about it.

### 0.6.2: Reasons to stay in

Released 2026-12-19. All of it is in, with stand-ins for the open doors and the sounds. Nothing here is a chore with a meter. Every item either hides something, tells you something, or fools somebody.

1. **Things that work.** Toilet, shower, sinks, stove, fridge and microwave, all with E. They run, light up and make noise, and other people
   in the house can hear it.
2. **Hiding places.** The fridge, microwave, stove and toilet tank each hold one small thing. A burglar has to open them to look, which
   takes time and makes noise. The microwave can be stolen, along with whatever's in it.
3. **Noise that covers noise.** A running shower or TV hides footsteps nearby. That works for both sides: the burglar can creep past
   while you're in the shower, and you can leave it running and wait in the hall.
4. **Looking lived in.** Lamps and the TV stay on when you go out, and it all shows from the street. A cased house can't be told from an
   occupied one by its lights alone.
5. **TV channels.** Two or three silly shows from the art briefs, the neighborhood news (robberies, with no names), and one channel with
   your own cameras, live. That's the channel to have on while you wait for somebody.
6. **The wall phone.** Call the fence, or work a shift, without leaving the house.
7. **A front door left open** can be seen from the street, by you and everybody else.

**Done when:** one of us stays home for a whole evening's play because it was more fun than going out.
**Goes first if we're short:** 6, then the news channel.
**Briefs needed:** sounds for six appliances, open and shut versions of four of them, and more TV shows.

### 0.6.3: Grudges

All of it is built, with stand-ins for the art and sounds. A tape shelf and playing tapes in the VCR were added on the way.

Tapes don't say who it was, and that stays. But a grudge needs somebody to hold it against. Decided (decision 1):

1. **The game knows it's the same burglar, and says only that.** Each person who robs you gets a blank card on a board at home, if a camera or you saw them. Every
   tape of them goes on their card.
2. **You give them a name.** "Crowbar Guy." It's yours, and nobody else sees it.
3. **The card fills up with what you've really seen:** what they carry, how they got in, when they come, what they took.
4. **Working out who it is** is up to you. Follow a van. Recognize a belt on the street. Rob the house you think is theirs, and find your own
   TV in the living room.
5. **Your stolen things stay yours to recognize.** Anything taken from you glows, and only you can see it, wherever you find it. Stealing it
   back pays a bonus.

Fences, gates and hedges were on the list for 0.6. They've been in since 0.5.

**Done when:** somebody robs a house for a reason other than money.
**Goes first if we're short:** 5.

### 0.6.4: Your own server

1. **One download.** A server program that makes its own database and shows the address to give your friends. No other setup.
2. **Sign-in that just works.** Our Discord and Google secrets can't ship with it (decision 2).
3. **Choosing a server in the game**, with the last one remembered.
4. **Signed updates.** Every version gets signed with a key that never leaves our machine, and the game refuses a version that isn't. After this,
   nobody running a server can hand players a different program.
   The server already knows who its operator is, from a file next to its database. It already gives them names and flying out on the street.
5. **The operator's view.** The game itself, signed in as the operator: fly around the street and through the houses, and watch everyone live.
6. **The wall of screens.** Every camera in the neighborhood at once, one screen for each house, split when a house has more than one
   camera. For operators only.
7. **House rules.** Starting cash, police speed and paycheck, in one settings file.

Whoever runs a server can see everything on it, with or without 5 and 6. Players should be told that when they join.

**Done when:** a friend runs a server for their friends, and never has to ask us anything.
**Goes first if we're short:** 7, then 6.

### Before 0.6 is finished

Somebody who isn't us spends ten minutes casing a house, and enjoys it. If they don't, that gets fixed before 0.7 starts.

## 0.7: Looks and sounds like a game

### 0.7.0: Plays on your machine

Goes first, because every screen after it gets built on top of it.

1. **Menus:** start, pause and settings in one style, with icons and few words.
2. **Settings:** volume in four parts, mouse speed, field of view, window or full screen, picture quality, text size.
3. **Changing the keys**, for everything, with a warning when two clash.
4. **Controller support**, build mode included. Build mode is the hard half.
5. **Speed.** Measure a full street of five-story houses on an ordinary laptop, then fix what's slow. Houses far away get drawn as one
   simple piece, and only the nearest lights cast shadows. Unity already complains about too many shadows at once.

**Done when:** a five-year-old laptop holds 60 frames a second on a full street, and the whole game can be played from the couch.

### 0.7.1: Looks the part

1. **Every open art and sound brief goes in**, oldest first. Stand-in boxes and beeps all go.
2. **Hands that do things:** grab, shove, pick a lock, saw, carry.
3. **A burglar who moves like a person:** caught, held, knocked flat, getting up.
4. **Light and weather:** warm windows at night, rain now and then. Rain covers footsteps.
5. **Music, barely:** the start screen, the end of a job, and whatever's on the radio. Nothing during a break-in, since you have to hear.

**Done when:** a screenshot doesn't need an excuse.
**Goes first if we're short:** weather, then music.

### 0.7.2: The first ten minutes

1. **Start by robbing somebody.** A house of ours at the end of the street, easy, with one trap you see coming and one you don't.
2. **Then you get a lot**, a ready-made house to start from, and five things to place, with a reason for each.
3. **Then you prove it, and go out.** One of ours robs it while you're gone.
4. **Then you watch the tape.** That's the moment the game makes sense, and it has to come inside ten minutes.
5. Nothing stops the game to explain. It's signs, phone calls from the fence, and notes on the fridge.

**Done when:** three people who've never heard of it get through without asking anything.

### 0.7.3: The tape room

1. **A place for it.** The TV, a shelf of tapes with labels you write yourself, and the ones you like kept for good.
2. **Better playback:** jump to the good part, slow motion, switching cameras on a key.
3. **Save a tape as a video**, with the tracking lines and the clock on it, ready to post. Build this first, since it's the risky one: what
   makes the test clips now only works inside Unity's editor, so a shipped game needs something else.
4. **A best-of reel**, cut by the game: the trap going off, the face at the camera, the shove.

**Done when:** somebody sends us a tape we didn't ask for.
**Goes first if we're short:** 4.

### 0.7.4: The shop window

1. **The store page:** name, short pitch, six screenshots, and a capsule picture.
2. **A trailer** of about a minute, made from real tapes.
3. **A build that a stranger can download and run**, with no warnings from Windows. That needs a certificate, which costs money.

**Done when:** the page is up, and strangers are putting it on their wishlists.

### Before 0.7 is finished

Someone who has never heard of it plays for an hour, and we don't explain anything.

## What has to be decided

My pick is in bold. None of it is settled until you say so.

| # | Before | Question | Options |
| --- | --- | --- | --- |
| 1 (decided: the first) | 0.6.3 | How do you hold a grudge against somebody you can't identify? | **A card for each burglar, which you name yourself**, or tapes that show who it was after a few robberies, or nothing |
| 2 | 0.6.4 | How does sign-in work on other people's servers? | **A small sign-in service of ours that vouches for players**, or each host sets up their own Discord and Google apps, or only a name and an invite code |
| 3 | 0.6.4 | How much does an operator get to see? | **Everything, and players are told when they join**, or only the street |
| 4 | 0.7.4 | Price, and where to sell it | **Paid once, on Steam**, or free |
| 5 | 0.7.3 | Can a posted tape give away somebody's house? | **Yes, it's a tape of your own house and your own problem**, or wait a day before it can be saved |
| 6 | 0.7.4 | Is there an official server too? | **Both ours and other people's**, or only people's own |
