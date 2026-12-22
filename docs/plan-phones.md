# Phone calls

**Status:** designed with the user on 2026-12-22, and the rules and lines below are approved. The server side is built and tested. In the game there's now the book, dialing, ringing, answering, the lines, inviting, and 911 (`Play/PhoneBook.cs`, `Play/PhoneBells.cs`), and seeing yourself from behind with the phone to your ear (`Play/PhoneView.cs`), with a stand-in arm, handset, and cord until the art comes. Dogs bark at the bell, and a burglar can cut the line, with a stand-in box. Clerks and residents walk over to answer. Still to do: the cord's picture, once the art comes. The art and sound are asked for in [art 26](briefs/art-26-2026-12-22.md) and [sound 23](briefs/sound-23-2026-12-22.md).

**The goal:** pick up any phone, call any address that has one, and if a real person answers, crew up with them right there. Messing with homeowners is the bonus, not the point.

## What it should do

1. **Call any address with a phone** (wanted). Their phone rings in their house, out loud.
2. **Recruit from the call** (wanted, and the main reason for it). If they pick up, you can ask them into your crew.
3. **Mess with homeowners** (wanted, second to recruiting). What that means exactly is open.
4. **Call to see if anybody's home** (the user liked it). No answer could mean an empty house, so calling first is part of casing it.
5. **Answering machines** (the user liked it). Nobody picks up, so you leave a message, maybe a coded one.
6. **Payphones** (the user liked it). Call from the booth on the street, and not only from home.

## What's already there

- **Phones in houses:** everybody starts with a wall phone, and there are five rotary desk phones to buy (`Catalog.IsPhone`). They can be stolen, so a house can really have no phone. NPC houses have one on the wall now too.
- **The wall phone** opens a call to the fence, who the prompt calls "the man" (`Homebody`, `FenceCall`).
- **The phone booth** is by the storage lot (`Neighborhood.Payphone`), and calls the bank or work (`StreetPlayer`). There's a third phone inside the storage unit.
- **Sounds:** picking up, dialing, ringing at the other end, and hanging up are recorded. There's no bell for a phone ringing in the room.
- **Invites:** a crew invite already reaches people at home, building, at their tapes, or on a job, lasts 60 seconds, and is answered with [Y] or [N] (`Server/Crews.cs`, `CrewHud`). A call could end in that same invite.
- **Things to say without a mic:** the wheel's lines, on [T] (`TalkWheel`, `Server/WheelTalk.cs`).
- **The cell phone** is only something to steal.

## What to watch out for

- **Nothing on a call can be abused.** Voice chat is dropped for now, so a call can't be real talking. Typed messages would be the first free text between strangers in the game, and would need a filter, blocking, and reports. Picking from set lines, like the wheel, needs none of that.
- **Ringing somebody over and over** is the obvious way to be a jerk. It needs a limit on the server and a way to make it stop.
- **Who's home is a secret today.** An owner isn't told about a break-in, on purpose, and strangers aren't named on the street. A call that says who's there, or whether they're online, changes both.
- **It has to ring for whoever's really in the house.** A burglar inside should hear it, and it could give them away or cover their noise. The server has to run it, because the house is shared.
- **On-screen text stays short.** An address, a couple of buttons, and that's it.

## The rules (decided 2026-12-22)

**The phone book**
- Every phone has one, and the booth's is chained up. It comes with the phone, so it can't be sold, stolen, or lost.
- Using any phone opens it, and every call starts from it. That includes the bank, work, and the man, whose number is scribbled in the back.
- Houses are listed by address and number, with no names. Shops, the bank, and work go by name. Payphones have listings of their own.
- NPC houses are in it like any other.
- A phone that's been stolen or sold is still listed. Calling it gets "out of service."

**Ringing**
- One number rings one place. Calling a house never reaches somebody who's out, and only the payphone you called rings.
- A house has one number. Every phone in it rings, and the first one picked up gets the call.
- It rings out loud for whoever's really there, for about 20 seconds. Then it rings out. An empty house and an ignored call sound the same.
- Anybody in the house can answer, a burglar included. Anybody at all can answer a payphone.
- Nobody's told who's calling.
- Residents who are home and clerks in an open shop walk over and answer. Dogs bark at it.
  - A clerk looks up after a second and a half and walks back to the register, where the phone is. The server picks up when they get there, so it takes as long as the walk.
  - They stay there for the whole call, looking straight ahead unless they hear something, and they can still see you. If they catch on, they drop it and call the police.
  - It's the same clerk for somebody shopping, robbing the place, or looking in from the street (`ClerkOnCall` and `ClerkPhone` in `Rules/Clerk.cs`).
  A dog stays where it is and barks at every ring. That wakes it for a minute, and it can't hear burglars over it, but it can still see them. Petting it quiets it for a few seconds.
  One that already knows about somebody doesn't care about the phone. A sleeping resident doesn't mind the barking, but the phone still wakes them.
  Anybody near enough to hear the phone hears the dog too, even one they can't see. They're never told where in the house it is.
- If nobody picked up, the same caller has to wait about a minute before ringing that number again. The server keeps count.
- Calling from home is free. A payphone takes a quarter once somebody picks up, and it's real money. If nobody does, you get it back.

**On the call**
- It's in third person, with the phone held to your ear. You can walk as far as the cord goes. It ends when either of you hangs up.
  A phone in a house reaches 3 m, and a payphone 1.2 m. The number keys say the lines, the wheel shows more of them, and everybody else sees the phone in your hand.
- You talk in set lines, said out loud. There's no typing.
- Either of you can press Invite, and the other gets the usual yes or no. It works for joining a crew that's already going.
- Somebody who's killed or arrested in the middle of a call drops the phone. The line stays open for a moment, so the other one hears what happens next, and then it goes dead.

**911 and the phone line**
- You can call 911 from your own home, for that house and nowhere else, and the police come faster than they do for the alarm. This changes an old rule: until now nobody could call the police themselves (`design.md` and `roadmap.md` both say so, and get fixed when this is built).
- Calling it when nobody's robbing the place gets you a hefty fine, and you can't call it again for a while.
- A burglar can cut the phone line from outside, and then nothing in that house can call out or ring. It doesn't touch the alarm.
  - It takes a pair of wire cutters and 5 seconds on your knees at the box. A cop who sees you at it with cutters knows what you're doing.
  - One time in three, the phone company reports it. The police take twice as long as usual, with no siren, and nobody's told they're coming until the last 10 seconds. If the alarm goes off, they come the usual way.
  - A call that's going on drops at once. Somebody in there who tries 911 finds it dead, and then runs next door.
  - It stays cut until the owner fixes it at the box, for $30. That's done from the street side, since stepping out of your door puts you there. The houses that aren't players' are fixed by the next job.
  - Every house has a box, whether or not it has a phone. Shops and the bank don't have one.
  - The game picks where the box goes from what can be seen outside: a side wall if there's room, then the back, then the front (`HouseLayout.PhoneBox`, `Rules/PhoneLine.cs`).

**Later:** answering machines, as something you buy.

## The lines (approved 2026-12-22)

**You, on any call.** Three voices, `a`, `b`, and `c`, the same ones as the wheel.

| | Line |
|---|---|
| Picking up | "Hello?" |
| | "Yeah?" |
| Business | "Wanna do a job?" |
| | "I'm in." |
| | "Not tonight." |
| | "I've got a van." |
| | "Nobody's home. I checked." |
| | "Not on this line." |
| Mischief | "Is your refrigerator running?" |
| | "I know what you did." |
| | "Gas company. Anybody home tonight?" |
| | (heavy breathing) |
| Either way | "Who is this?" |
| | "Wrong number." |
| | "Stop calling here." |
| | "Bye." |

**Residents.** "Hello?" / "Who is this?" / "It's the middle of the night!" / "Not interested." / "I'm calling the cops." and a slammed phone.

**Clerks.** "Thanks for calling, we're open." / "You gonna buy something?"

**911.** "911, what's your emergency?" / "Stay on the line. They're on their way."

**The phone company.** "We're sorry. The number you have dialed is not in service."

## How it's built

- **The quarter:** loose change is kept next to your cash, in cents. With no quarter, a payphone breaks a dollar and you keep the other three. Every price stays in whole dollars.
- **911:** the police take 60% of their usual time, and cutting the power doesn't stop them. It works without an alarm panel. It counts as real if there's a burglar in the house, or was one in the last three minutes. Otherwise it's $600, and they won't take your calls for 30 minutes.
- **NPC houses:** whether anybody's in goes by the house, the day, and the hour, so calling back doesn't change it. It's the same person who's in there if you rob it (`Rules/Resident.cs`), so somebody picking up is a real warning. They walk to the nearest phone, and stay by it for as long as somebody has them on the line. Anybody looking in from the street sees it too, and at night they get out of bed and put a headlamp on.
- `Rules/Phones.cs` has the numbers, the lines, and the times. `Server/Phones.cs` runs the calls. `Tests/PhoneTests.cs` checks them.

## Cutting the alarm

It isn't part of phones, and it's the last step of the rework of the police ([plan-cops.md](plan-cops.md)). The odds, the time, the price, and never telling the burglar were all decided by the user on 2026-12-22. How it's written (`Rules/AlarmWire.cs`):

- **The box** is white, on an outside wall, at least 4 m from the phone box if there's room. Every house with an alarm panel has one, and nothing else does, so it also gives away that there's an alarm. Shops don't have one.
- **Cutting it** takes 15 seconds on your knees with cutters, where the neighbors and patrols can see. The server times it.
- **What stops:** only the alarm. The traps, cameras, dogs, and lights keep working.
- **The gamble:** half the time the police come, quietly, in their usual 60 to 80 seconds. The burglar is never told, even if they cased the place.
- **Too late:** if the alarm's already going, cutting it in the first 10 seconds stops that call, the same as the breaker box. The coin flip still happens.
- **A monitored alarm** is $400 instead of $100, and calls the police every time. A red sticker and a lamp on the box show it, and so does a photo of it.
- **It stays cut** until the owner fixes it from the yard for $30, so the next burglar gets a dead alarm for free. The panel's log says "The alarm went dead." Houses that aren't a player's get fixed by themselves.
- **Not yet:** the box is made of plain shapes until there are models for it (`alarm_box`, `alarm_box_cut`, `alarm_box_monitored`, and `alarm_box_monitored_cut`). Houses that aren't a player's never have the monitored kind.

## What it needs

- **Art:** a phone box on the outside of a house, whole and cut, a phone book, open and closed, and one on a chain for the booth. A handset apart from its phone for each kind of phone, a cord, and animations for picking up, talking, pacing, and hanging up.
- **Sound:** a bell for a house phone, one for a payphone, a busy signal, "out of service," a coin, pages turning, and the lines.
- **Server:** the listings, calls, who's near a ringing phone, the wait between calls, and invites from a call.
