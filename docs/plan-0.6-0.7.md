# The plan for the rest of 0.6 and all of 0.7

**Status:** all of it's out. Kept for the reasons behind it. What comes next is in [the roadmap](roadmap.md).

Written 2026-12-19, from where 0.6.0 left off. The [roadmap](roadmap.md) says what each version is for. This says what gets built,
in what order, and what has to be decided first.

Each numbered release is something to play. If one drags, its "goes first if we're short" line gets cut, and the rest ships.

| Release | Name | Waiting on |
| --- | --- | --- |
| 0.6.1 | Somebody's home | Out. Needs two people playing it |
| 0.6.2 | Reasons to stay in | Out. Needs an evening at home |
| 0.6.3 | Grudges | Out. Needs two people with a reason |
| 0.6.4 | Your own server | Out. Needs a friend to run one |
| 0.7.0 | Plays on your machine | Out. Needs a real controller and an ordinary laptop |
| 0.7.1 | Looks the part | Somebody who isn't us enjoying ten minutes of casing |
| 0.7.2 | Open again in an hour | Out. A small one that wasn't planned |
| 0.7.3 | The first ten minutes | Three people who've never heard of it |
| 0.7.4 | Open for business | Out |
| 0.7.5 | Somebody at the counter | Out |
| 0.7.6 | The tape room | Out |
| 0.7.7 | Your name over the door | Out |
| 0.7.8 | Here to read the meter | Out |
| 0.7.9 | Just in case | Out |
| 0.7.10 | Four blocks | Out |
| 0.7.11 | Somebody came by | Out |
| 0.7.12 | [The usual suspects](plan-burglars.md) | Out |
| 0.7.13 | [Where he lives](plan-burglars.md) | Out |
| 0.7.14 | Pick a house: ten ready-made ones to start from | Out |
| 0.7.15 | The shop window | Good tapes |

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

Released 2026-12-19. All seven are in.

1. **One download.** One zip: the server, its settings file, a README, and Cloudflare's tunnel program. Unzip it and run it. It makes its own
   database and prints three addresses: for this PC, for your network, and one from Cloudflare for everybody else. Nothing to install, no
   account, no router settings. The Cloudflare address is a new one every time the server starts.
2. **Sign-in that just works** (decision 2). Our Discord and Google secrets can't ship with it, so the game signs in by itself. It makes one
   secret key the first time, and gives every server a different key made from it. A server only ever sees its own, so whoever runs one
   learns nothing that works anywhere else. You pick a name, and that's the whole sign-up. The key is one small file, and copying it to
   another computer moves you there. Lose it and the account's gone, since nobody else holds a copy.
3. **Choosing a server in the game.** At the bottom of the start screen. Type or paste an address. The last one is remembered, and so are
   the three before it. A server whose address changed keeps your account: "It has a new address".
4. **Signed updates.** Every version is signed with a key that never leaves our machine, and the game refuses a version that isn't. Other
   people's servers fetch our signed versions and pass them on, so their players stay up to date and nobody can hand them a different
   program.
5. **The operator's view.** The game itself, signed in as the operator. Whoever signs in first from the server's own PC is the operator.
   Names over heads, whose house is whose, and flying, as before. On a server set to allow watching: fly through the walls and see every
   break-in as it happens.
6. **The wall of screens.** Every camera on the street at once, one screen for each house, split when a house has more than one camera, with
   a red border where somebody's inside. Click one to make it big. Same setting as 5.
7. **House rules.** Starting cash, paycheck and police speed, in the settings file. The start screen shows them when they aren't the usual.

**What an operator sees** (decision 3). As little as a stranger would, unless they say otherwise where everyone can read it:

- The server's window shows no names, no addresses, and nothing about who's doing what. Only that it's running, and anything that went wrong.
- Watching (5 and 6) is off. Turning it on is one line in the settings file, and then every player gets a line in red on the start screen
  before they sign in: whoever runs this server can see into every house on it.
- This is the default, not a lock. The database is a file on the operator's own disk, and the code is public. Somebody who wants to look can.
  The README says so to operators, and the game's README says so to players.

Still open: whether watching should be something any operator can turn on, or ours alone.

**Done when:** a friend runs a server for their friends, and never has to ask us anything.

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

**Where it is, 2026-12-19:** all five are built. On a street of eight of the biggest houses the rules allow, at night, in the Unity editor on
the PC it's made on, at 1280 x 720, it went from 11 frames a second to 63 looking down the street. Draw calls went from 58,000 to 3,600.
Low detail gets 81. **No laptop has tried it, and no real controller:** both have only been stood in for. It went out on 2026-12-19,
along with a lot of 0.7.1: every art and sound brief up to then, people who move for what they're doing, and outfits to pick.

### 0.7.1: Looks the part

1. **Every open art and sound brief goes in**, oldest first. Stand-in boxes and beeps all go.
2. **Hands that do things:** grab, shove, pick a lock, saw, carry.
3. **A burglar who moves like a person:** caught, held, knocked flat, getting up.
4. **Light and weather:** warm windows at night. Rain now and then, which covers footsteps, is in.
5. **Music, barely:** the start screen, the end of a job, and whatever's on the radio. Nothing during a break-in, since you have to hear.

**Done when:** a screenshot doesn't need an excuse.
**Goes first if we're short:** weather, then music.

### 0.7.3: The first ten minutes

1. **Start by robbing somebody.** A house of ours at the end of the street, easy, with one trap you see coming and one you don't.
2. **Then you get a lot**, a ready-made house to start from, and five things to place, with a reason for each.
3. **Then you prove it, and go out.** One of ours robs it while you're gone.
4. **Then you watch the tape.** That's the moment the game makes sense, and it has to come inside ten minutes.
5. Nothing stops the game to explain. It's signs, phone calls from the fence, and notes on the fridge.

**Done when:** three people who've never heard of it get through without asking anything.

### 0.7.4: Open for business

Two shops on every block of eight lots, a grocery and a gas station, robbed the way houses are. Nobody moves in on their lots.

### 0.7.5: Somebody at the counter

Shops keep the hours on their signs, and while they're open there's a clerk to get past in place of an alarm. The bank sells them too, one to a customer. The takings pile up in there until the owner comes by, and the back is theirs to trap.

### 0.7.6: The tape room

1. **A place for it.** The TV, a shelf of tapes with labels you write yourself, and the ones you like kept for good.
2. **Better playback:** jump to the good part, slow motion, switching cameras on a key.
3. **Save a tape as a video**, with the tracking lines and the clock on it, ready to post. Nothing on it says
   whose house it is. Build this first, since it's the risky one: what
   makes the test clips now only works inside Unity's editor, so a shipped game needs something else.
4. **A best-of reel**, cut by the game: the trap going off, the face at the camera, the shove.

**Where it stands:** all four are built, and the reel came out with 0.7.7. You record by watching: press a key, switch cameras and slow it down as it plays, and
the game draws that again into an MP4 using what's already in Windows. The reel can come from one tape, or from every tape on the shelf.

**Done when:** somebody sends us a tape we didn't ask for.
**Goes first if we're short:** 4.

### 0.7.7: Your name over the door

Anybody can open a shop of their own on an empty lot, and build it from nothing: a grocery, a gas station or a Buzzy's. It counts toward
the eight houses a street needs before it grows. One bought and one opened is the most anybody can have.

Police patrol the street, and bust anyone they see at it. Kids play out on the sidewalk by day. Houses and shops can have a dog, and
some of the cops do too.

### 0.7.8: Here to read the meter

Get let into a house while the owner's home, in a uniform bought from the fence. They can't touch you until they see you steal something.

### 0.7.9: Just in case

Brought forward from 0.8: daily backups that have been restored for real, and crash reports that reach us by themselves.

### 0.7.10: Four blocks

Asked for on 2026-12-20, because a street with nobody on it has nobody to rob. It goes out before the store page.

1. **The street starts at four blocks:** 24 houses and 8 shops, whoever has moved in. It still gets longer once they're full.
2. **It goes around a square,** one block to a side, with some grass and a basketball court in the middle. `Rules/Road.cs` is the only place that knows
   where the bends are. Everything else, the server included, still goes by how far along the street something is.
3. **Seven more ready-made houses,** which makes twelve: a student rental with nothing in it, a shotgun house, a bachelor's, a grandmother's with a
   terrier, a music teacher's, a bunker, and a five-story McMansion. Each also comes the other way around, in other siding, so all 24 are different.
4. **Every one of them can be robbed:** a test walks each house to everything in it and back out.
5. **Speed:** the bigger street runs as well as the short one did.
6. **Also in this one:** new players are insured for three days, cameras need a breaker box, and the tests that run before a release.

**Built on 2026-12-20.** Everything in all 24 can be reached without setting anything off. In the editor, all of it takes 2.3 seconds to put up
where one block took 1.3. A frame takes about 4 ms, which is what one block took. That's by day, with nobody else around.

**To watch:** everything in our 24 houses comes to about $99,000, where the old block's came to about $13,000, and they open again an hour after
they're robbed. $38,000 of that is in the two McMansions. If money gets too easy, that's the first thing to turn down.

**Done when:** somebody alone on a new server has a week of houses to rob.

### 0.7.15: The shop window

1. **The store page:** name, short pitch, six screenshots, and a capsule picture.
2. **A trailer** of about a minute, made from real tapes.
3. **A build that a stranger can download and run**, with no warnings from Windows. That needs a certificate, which costs money.
4. **A server that's ready for strangers** (built): a speed limit, bans, and a cap on how many can be on at once. It held 800 fake players.
5. **Premium.** Everybody without it gets one outfit and one van, with no exceptions. Whoever runs the server can already give it away, and
   that's kept apart from buying it. Still to do: the one outfit and one van, and asking itch who's paid.
6. **More than one street.** Every account has a house on the one street, and every game builds all of it: 160 lots take 12.8 seconds in the
   editor. Before a lot of people sign up, they'll have to be split up. Decided on 2026-12-20: a chain of squares, built only near you. [plan-streets.md](plan-streets.md) has it.

**Done when:** the page is up, and strangers are putting it on their wishlists.

### Before 0.7 is finished

Someone who has never heard of it plays for an hour, and we don't explain anything.

## What has to be decided

My pick is in bold. None of it is settled until you say so.

| # | Before | Question | Options |
| --- | --- | --- | --- |
| 1 (decided: the first) | 0.6.3 | How do you hold a grudge against somebody you can't identify? | **A card for each burglar, which you name yourself**, or tapes that show who it was after a few robberies, or nothing |
| 2 (decided: none of these) | 0.6.4 | How does sign-in work on other people's servers? | The game holds its own key and gives each server a different one. No service of ours, no passwords, nothing for the host to set up |
| 3 (decided: the street) | 0.6.4 | How much does an operator get to see? | Only the street, and a window with no names in it. Watching has to be turned on, and players are told when it is |
| 4 (decided) | 0.7.15 | What it costs. It's on itch.io, most likely | Free, or $1.99. Free is the whole game. Paying gets every skin there is for people and vans, and mohawks |
| 5 (decided: no) | 0.7.6 | Can a posted tape give away somebody's house? | A saved tape never says whose house it is: no name, no address, no house number, and nothing else that points to the owner |
| 6 (decided: both) | 0.7.15 | Is there an official server too? | Both ours and other people's. Whoever downloads the game starts out on ours |
