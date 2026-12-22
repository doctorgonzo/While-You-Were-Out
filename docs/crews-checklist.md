# Crews: the four-player checklist

Stage 8 of [plan-crews.md](plan-crews.md). Four real copies of the game, one server, and every crew rule tried by hand. Written 2026-12-22 for 0.8.8. Started 2026-12-22 with four built copies on one PC.

Mark each line **pass**, **fail** (say what happened), or **skip** (say why). The "should happen" column comes from the plan and the code. If the game does something else, write that down and don't fix the checklist to match.

## Before starting

- [ ] **A sign-in for each window.** Copies in the editor all read one sign-in file, and so do built copies, so four windows would be the same player. It needs a small change to `Servers.cs`: a player number for each window, with its own token and key.
- [ ] **Pick how to run four copies.** Open, and the user's to decide:
  - **Built copies.** Lighter, and they test the real game. Every fix needs a new build, and scripts can't look inside them.
  - **Multiplayer Play Mode,** as the plan says. Quicker to change things in. The package isn't installed, it needs a compile, and extra editors take a lot of memory. This PC has 15.4 GB, with 2.3 GB free while one editor was open on 2026-12-22.
- [ ] **A throwaway server** with its own database. Never the live one: this checklist makes bounties, voids jobs, and restarts the server.
- [ ] Four accounts with a house each: **Amy** (leads), **Ben**, **Cal**, and **Dee**. Amy, Ben, and Cal's vans are empty.
- [ ] A **fifth, pretend player** for a full crew (1.7) and for strangers.
- [ ] Sound on in one window only.

## 1. Forming a crew

| # | Do this | Should happen | Result |
|---|---|---|---|
| 1.1 | Amy walks up to Ben and presses [R] | Ben sees "Amy wants to crew up," with a bar that runs down over 60 seconds | **Pass** 2026-12-22, with Dee as Ben |
| 1.2 | Ben lets it run out | It goes away, and Amy can ask again | |
| 1.3 | Amy asks again, and Ben presses [N] | Nobody's in a crew | |
| 1.4 | Amy asks again, and Ben presses [Y] | Both are told they're in a crew, and Amy leads | **Pass** 2026-12-22, with Dee as Ben |
| 1.5 | Cal presses [O] and types Amy's code | Cal's in | |
| 1.6 | Dee posts a card on the board at storage. Amy invites her from it | Dee's in, and her card's gone | |
| 1.7 | The pretend player uses the code | "Your crew's full" or the like. Still four | |
| 1.8 | Dee leaves. Amy posts the crew. Dee asks to join from the board | Amy's asked, not Dee, and Amy decides | **Pass** 2026-12-22, with Cal and Ben asking |
| 1.9 | Invite Ben to a new crew while he's at home, building, and at his tapes | It reaches him in all three | |
| 1.10 | Invite somebody who's on a job | Their yes waits until the job's over, and they can take it back | |
| 1.11 | Try to join with loot in the van | Not until it's unloaded | |

## 2. Running a crew

| # | Do this | Should happen | Result |
|---|---|---|---|
| 2.1 | Amy renames the crew and picks a color | All four windows change | Color: **pass** 2026-12-22. Name: not tried yet |
| 2.2 | Amy tries a rude name | "That name won't work. Try another." | |
| 2.3 | Ben tries to rename it or kick somebody | He can't | |
| 2.4 | Amy kicks Dee | Dee's out, and everyone's told | |
| 2.5 | Amy tries to kick somebody during a job | "Not in the middle of a job." | |
| 2.6 | Amy leaves | Ben leads, since he joined next | |
| 2.7 | Everyone but one leaves | The crew breaks up | |
| 2.8 | Close Cal's window and wait 2 minutes on the street | Cal's out of the crew | |

## 3. Finding each other

| # | Do this | Should happen | Result |
|---|---|---|---|
| 3.1 | Spread out along the street | The compass points at all three others, with distances, and they're at the edge when they're behind you | |
| 3.2 | Stand behind a house within 30 m, then farther | Name tags show through walls up close, and only in plain sight past that | |
| 3.3 | Press [M] | All four, the van, and storage are in the right places | |
| 3.4 | Middle-click a house | The crew sees the marker for 60 seconds. The pretend stranger doesn't | |
| 3.5 | One player goes inside on a job | Their marker follows them inside the house | |

## 4. The crew van

| # | Do this | Should happen | Result |
|---|---|---|---|
| 4.1 | Ben, Cal, and Dee join Amy's crew | Their own vans go home. One van is left | |
| 4.2 | Everyone gets in with [E] | One rides up front, and two are in the back | |
| 4.3 | Amy drives around the whole block | Riders stay in their seats and see a smooth ride | |
| 4.4 | Ben tries to drive | He can't | |
| 4.5 | A rider gets out while it's parked, and again while it's moving | They land beside the van, not in it or under the road | |
| 4.6 | Close Amy's window while she's driving | It stops where it is, and after 10 seconds the next leader can drive it | |
| 4.7 | Look at the van from each window | Same place, same paint, and only one of it | |

## 5. Robbing together

Use a small house first, then the biggest one on the street.

| # | Do this | Should happen | Result |
|---|---|---|---|
| 5.1 | All four join the same job | One job, four bodies, and everyone sees everyone move | |
| 5.2 | All four go down one hallway and through one door | Nobody gets stuck for good | |
| 5.3 | Two open the same door or grab the same thing at once | One of them gets it, and every window agrees | |
| 5.4 | Join halfway through | Broken windows, open doors, and missing loot are already right | |
| 5.5 | Try to shove a crewmate | You can't | |
| 5.6 | One player gets caught in a snare | The others see them hanging. They see it upside down | |
| 5.7 | One is knocked down, and another holds to help them up | Up after about a second of holding, sooner than they'd get up alone (2.5 seconds after a paint can, 3.1 after a snare) | |
| 5.8 | Set off the alarm alone, then with four | The clock runs 15% faster for each extra burglar: about two-thirds of the usual time with four | |
| 5.9 | Somebody walks in after the alarm | The clock speeds up from there | |
| 5.10 | Two people film different things in a house, then rob it | Their photos add up, each thing once, up to 60 seconds | |
| 5.11 | Try to rob a crewmate's house, leave the crew, then try again | Off limits, then allowed | |
| 5.12 | Watch the frame rate with four inside | No freezes going in or out | |

## 6. Getting out and getting paid

| # | Do this | Should happen | Result |
|---|---|---|---|
| 6.1 | Take loot worth a known amount, drive off, and unload at storage | It's all fenced and split evenly. Odd dollars go to the leader | |
| 6.2 | One player never leaves the van | They get a full share | |
| 6.3 | Somebody joins the crew after the job started | No share of that job | |
| 6.4 | Try to keep an item from a crew job | You can't | |
| 6.5 | Amy drives more than 60 m from a job with people inside | Everyone's warned. She has 20 seconds | |
| 6.6 | She comes back in time | The job carries on | |
| 6.7 | She doesn't | It's called off, and nobody gets anything, Amy included | |
| 6.8 | One player leaves on foot | They're standing by the crew van, with no second van | |

## 7. When it goes wrong

| # | Do this | Should happen | Result |
|---|---|---|---|
| 7.1 | Close a window mid-job, and reopen it within 60 seconds | They're back in, still carrying what they had | |
| 7.2 | Close it and leave it | After 60 seconds it's a bail, and what they had is on the floor for the crew | |
| 7.3 | One gets arrested | They pay as usual. The rest carry on | |
| 7.4 | Repeat 7.3 loudly: alarm, somebody hurt, and a chase over 30 seconds | More likely that everyone gets a bounty: 5% at the quietest, up to 60%. Server tests should cover the odds, so here just see it happen once | |
| 7.5 | One dies in a trap | Dark for about 20 seconds, then they're at the crew van. The usual bill, and their tools are scattered around where they died. What they carried is on the floor for the rest | |
| 7.6 | Restart the server with a crew on the street | The crew's still together | |
| 7.7 | Restart it during a job | The job never happened: the loot's back, and nobody gained or lost anything | |
| 7.8 | They walk back in, twice | Same house, same mess, no error. Everyone sees them in the right clothes | |
| 7.9 | All of them die | The house waits. The first one back walks into it as it was | |
| 7.10 | One gets arrested, then tries to go back in | "You got arrested. You're out of this one." The rest carry on | |
| 7.11 | The leader presses [O] inside the house and ends the job | Everyone's out by the van. What's in the van counts, and what's in hands goes back | |
| 7.12 | The leader tries to end it with the police there | "Not while the police are there." | |
| 7.13 | Somebody loads the van, then gets arrested with more on them | What's in the van stays the crew's. What was on them goes back | |
| 7.14 | Somebody with a jewelry box in their pocket presses [R] at the van, then the leader ends the job | It's in the van, and it counts | |

## 8. The owner's side

Dee plays the owner, and the other three rob her.

| # | Do this | Should happen | Result |
|---|---|---|---|
| 8.1 | Dee walks in on all three | She's told how many there are, and to get out | |
| 8.2 | She tries to grab one | She can't, with that many | |
| 8.3 | She runs back to the street | The police come much faster | |
| 8.4 | They rob her while she's already home | She's in the same house as them, where she was standing | |
| 8.5 | She watches the tape | One tape with all three on it, in the right clothes and hats, and no names or crew tags | |
| 8.6 | She reads the paper | The crew's name, and none of theirs unless somebody was caught | |

## 9. The wheel

| # | Do this | Should happen | Result |
|---|---|---|---|
| 9.1 | Hold [T] and flick all the way | A line, in a bubble, heard by the crew from anywhere | |
| 9.2 | Hold [T] and flick a little | An emote | |
| 9.3 | The pretend stranger stands within 25 m, then farther | They hear it, and then they don't | |
| 9.4 | Mash it | One a second | |
| 9.5 | Use it riding in the van, on a job, and while paused | Nothing gets stuck on screen | |

## 10. One whole night

Do this last, with nobody looking at the checklist. Form a crew at the board, drive to three houses, rob them all, lose one player on the way, unload, and split up. An hour, in real time.

- [ ] Everyone's money adds up
- [ ] No errors in any window or on the server
- [ ] Nobody had to restart
- [ ] What was confusing? (Write down every time somebody asked "what do I press?")
- [ ] Was it fun with four in a small house?

## Not covered here

- **The crew radio.** Dropped for now.
- **Final emotes, icons, and voices.** Stand-ins until art brief 23 and sound brief 20 arrive.
- **Real internet delay.** Four windows on one PC won't show it. The playtest with friends will.
- **A controller.** The wheel, the map, and pings have no buttons on one yet.

## What broke

| # | What happened | Which window | Fixed in |
|---|---|---|---|
| 1 | Dee died on a job with all four in it and tried to go back in. "The server's having trouble." A job has four places, and whoever leaves never gives theirs back, so the fifth time anybody comes in, it breaks. Going in after a crewmate also skips the rule that keeps you out of a house you died in | Dee | In the test build, not seen on screen yet |
| 2 | Somebody died on a live floor holding a TV. It stayed there and nobody could pick it up: the game still had it in their hands. Things also landed on traps and in furniture | Not known | In the test build, not seen on screen yet |
| 3 | Asked for: anybody who dies on a job, crewed or not, drops their tools on the floor. They stay until the owner takes them or somebody picks them up | Not known | In the test build, not seen on screen yet |
