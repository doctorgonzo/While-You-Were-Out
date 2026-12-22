# Phone calls

**Status:** an idea, not scheduled, and nothing's built. Started 2026-12-22. **Wanted** means the user asked for it or said yes to it. **Suggested** means Claude's idea, not approved. **Open** needs the user's answer before anybody builds it.

**The goal:** pick up any phone, call any address that has one, and if a real person answers, crew up with them right there. Messing with homeowners is the bonus, not the point.

## What it should do

1. **Call any address with a phone** (wanted). Their phone rings in their house, out loud.
2. **Recruit from the call** (wanted, and the main reason for it). If they pick up, you can ask them into your crew.
3. **Mess with homeowners** (wanted, second to recruiting). What that means exactly is open.
4. **Call to see if anybody's home** (the user liked it). No answer could mean an empty house, so calling first is part of casing it.
5. **Answering machines** (the user liked it). Nobody picks up, so you leave a message, maybe a coded one.
6. **Payphones** (the user liked it). Call from the booth on the street, and not only from home.

## What's already there

- **Phones in houses:** everybody starts with a wall phone, and there are five rotary desk phones to buy (`Catalog.IsPhone`). They can be stolen, so a house can really have no phone. NPC houses have them too.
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

## Open questions

**Calling**
1. How do you pick who to call: a list of the street's addresses, a phone book, or typing a number?
2. Does the other person see who's calling: a name, an address, "Payphone," or nothing?
3. Can you call somebody who isn't at home, or does it only ring in the house?
4. Does calling cost anything, like a quarter at the booth?

**Recruiting**
5. When they pick up, what do the two of you do: go straight to the crew invite, or trade set lines first?
6. Can you call somebody who's already in a crew, and ask to join theirs?

**No answer**
7. Is there an answering machine in every house, or is it something you buy?
8. Are messages picked from set lines, or can people type? See above on abuse.
9. Do NPC residents pick up, and what do they say?

**Mischief**
10. What can you do to a homeowner: hang up on them, a prank line, or pretend to be the gas company before a job?
11. Does a ringing phone distract people: the owner, a shop clerk, or a dog?
12. Can a burglar inside pick up, or unplug the phone, or cut the line from outside?

**Stopping it**
13. Can people take the phone off the hook, block a caller, or both?

## Suggested first version

Not approved. It's the smallest thing that does the main job:

1. Any phone gets a list of the street's addresses that have one.
2. Calling rings the phone in that house for about 20 seconds, and anybody in there hears it.
3. If the owner's home, they can pick up. The caller can then send the crew invite that's already in the game.
4. If nobody picks up, it rings out. An offline owner and one who just doesn't answer sound the same, so it's a hint and not proof.
5. One call at a time, a wait between calls to the same house, and a way to take your phone off the hook.

Messages, pranks, NPCs, and cutting the line come after that.

It would need one new sound, a ringing bell, and a server route for calls. No new models.
