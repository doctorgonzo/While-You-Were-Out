# Step 3 in detail: one of you, and a street that never moves

This is step 3 of [plan-seamless.md](plan-seamless.md), down to the functions. 3a is on the branch `still-street`, and 3b is on `one-body`, on top of it.

## What happens at a door today

You press E at a door, and this runs:

1. `StreetPlayer.GoIn` sets `Wants = Wish.Rob`. `StreetPlayer.Update` returns early from then on, so you can look around but not move.
2. `Prototype.BeginRobbing` asks the server (`OnlineHouse.Rob`), waits, then waits again for `Neighborhood.Swap` to build the house, 8 ms a frame.
3. `Prototype.BeginRobbery` destroys the `StreetPlayer`, and your van with it, since the van is its child.
4. `Neighborhood.Center(lot)` moves and turns **the whole street** so that the house's corner is at 0, 0, 0 and square to the world.
5. `BeginPlaying` makes a `RobberPlayer`: a new camera, a new body, new hands, a new flashlight, and new sound loops.
6. `CarryOn` copies across where you stood, which way you looked, and whether the light was on.

Your speed, whether you were crouched or in the air, the eye height, the phone call, and what you were holding aren't copied. Coming out does all of it again backwards, in three separate places: `EndRobbery`, `EndShopping`, and `EndLiving`.

`StreetPlayer.Walk` also has a rule for this: if you cross a doorway without going through steps 1 to 6, it teleports you back out. That rule is the wall between the two worlds, and it's the last thing to go.

---

## 3a. The street stays still

**The type,** in `Rules/HouseFrame.cs`, using `System.Numerics` so the tests can check it without Unity:

```csharp
public readonly struct HouseFrame
{
    public readonly Vector3 Corner; public readonly float Yaw;      // where the lot's corner is, and how it's turned
    public static HouseFrame Of(int lot);                           // from Road.Lot(lot)
    public Vector3 World(Vector3 house);   public Vector3 House(Vector3 world);          // InWorld and InHouse in Unity's own vectors
    public float WorldYaw(float house);    public float HouseYaw(float world);
    public Vector3 WorldWay(Vector3 way);  public Vector3 HouseWay(Vector3 way);  // directions: turned, not moved
}
```

`default(HouseFrame)` changes nothing. Tapes, the builder, test runs, and the photo darkroom keep using that, so none of them need work. `WorldWay` and `HouseWay` are for directions: throws, shoves, and look directions are directions, and putting one through `World` would be a quiet bug.

**The rule that keeps it sane:** everything in `Rules` and everything sent to the server is in the house's terms. Everything in Unity is in world terms. The change happens in one place on each side, never in the middle of a function.

| Where | What changes |
| --- | --- |
| `HouseView` | `HouseView.Frame`. Anything built under the view stays local. Anything that sets `.position` or casts a ray from a rules spot goes through `Frame.World`. `PeopleAreLocal` goes. |
| `RobberPlayer.Update` | The one call out: `_breakIn.MoveRobber(Frame.House(transform.position), Frame.HouseYaw(Yaw), Pitch, flags, dt)` |
| `RobberPlayer`, reading | `_breakIn.States[..].Position`, `Edge.Center`, and `Usable` spots through `Frame.World` |
| `RobberPlayer.Climb`, `Throw`, `ThrowSteak` | Both ends of the path, and the direction |
| `PutBack`, `CarryOn`, `Face` | World terms. The two callers in `BeginPlaying` (`_job.PutBack` and `BreakIn.PutBack`) convert first, since those come from the rules. |
| `Homebody`, `Company`, `Passersby`, `StreetLife.ShowBeat` | `- _street.Turn` and `InverseTransformPoint` go, because both sides are already the street's terms |
| `PoliceCar`, `HouseSounds`, `Blinds`, `Lookout`, the dog, `BodyCam` | One look at each `Sounds.Play(..., x.ToUnity())` |
| `Neighborhood` | `Center(lot)` becomes `Enter(lot)`, with null for outside: the same `FinishSwap`, `PutUp`, and `LetIn`, and no moving. `Turn` is always 0. `IsCentered` and `CenteredView` become `IsWithin` and `Within`. |

**The order:** convert everything while the street still moves, when every frame is the identity and the game must behave exactly as before. Stop the street last. If something breaks then, it's a missed conversion.

**A net for the missed ones.** `x.ToUnity()` on a rules spot is what goes wrong, and the compiler can't see it. So there's a test that reads the source: `NobodySkipsTheFrame` lists every `.position = ....ToUnity()` and `Raycast(....ToUnity()` in the indoor files, and fails on any that isn't through a frame or on a short allowed list.

**What would break at an angle.** Nothing today: every lot faces one of four ways, even at the bends. If one ever doesn't: `Bounds` and `Collider.bounds` are square to the world, not the house. `Physics.CheckBox` and `BoxCast` need the house's rotation. Snapping to tiles with `Mathf.Floor(position.x)` needs `Frame.House` first.

---

## 3b. One body

**Written** (2026-12-25, branch `one-body`). It compiles, and nothing has run in Unity. What came out differently from below:

- `Part` is a component beside `You`, and the two parts are still called `StreetPlayer` and `RobberPlayer`. Each still has its own `Update`, so `You.Step` is a few smaller calls: `Turn`, `See`, `Footsteps`, and `Breathe`.
- `You.Motor` is always there. In a van it's sitting (`RobberMotor.Sit`), where there used to be none.
- Each part still makes its own `Hands`. `ForJob` and `ForStreet` line the rigged hands up with their targets differently, as they always have. **3c needs one pair, so one of the two has to win,** and that needs looking at in Unity.
- Outdoors now has the indoor view: kneeling is eased, landing dips it, and it ducks under things in mid-jump. The headlamp flickers on out there too.

**The plan:**

**`Play/You.cs`** is made once, in `Prototype`, when the street opens, and destroyed only with the street. It owns what's yours wherever you are:

```csharp
public sealed class You : MonoBehaviour
{
    public Camera Eyes { get; }           public RobberMotor Motor { get; }
    public Hands Hands { get; }           public Headlamp Light { get; }
    public float Yaw, Pitch;              public ISteering Controls;
    public Part Part { get; private set; }            // which one's in charge
    public PhoneBook Phone;               public string InArms;

    public static You Create(Vector3 at, float yaw, string skin);
    public void Become(Part part);                    // 3c
    public void Step(ref RobberInput input, float dt, in Stance stance);   // looking, walking, falling over, eye height
    public void Teleport(Vector3 at, float yaw);      // arrests, dying, and the server putting you back. Never doors.
    void Update();                                    // reads the input once, then Part.Run(input, dt)
}
```

**A part** is what you can do where you are:

```csharp
public abstract class Part
{
    protected You You { get; }
    public abstract void Enter(Part from);            // pick up from the last one. Makes nothing you can see.
    public abstract void Leave(Part to);              // stop loops and holds that don't carry over
    public abstract void Run(RobberInput input, float dt);
    public abstract void Describe(Passersby.Spot spot);      // where you are, for everybody else
    public virtual bool Back() => false;              // Esc
    public string Prompt, OtherPrompt, ToolPrompt, Looking, LookingDetail;
}
```

- **`OutPart`** is `StreetPlayer` without its body: doors, the van, the drone, the camera, graffiti, dogs, and storage.
- **`InPart`** is `RobberPlayer` without its body. It has the `BreakIn`, the `HouseFrame`, and everything in `Act`.
- `LockedUp`, `Sneak`, and `Escape` are pieces of `StreetPlayer` today. They stay in `OutPart`, because the jail is on the street.

**What moves out of the two players, and where it goes**

| Today | Goes to |
| --- | --- |
| `Setup` and `BuildView` (camera, bloom, listener) | `You.Create` |
| `_yaw`/`_pitch` and `Yaw`/`Pitch`, with `input.Turn` added in five places | `You.Step` |
| Eye height: outdoors it's `Lerp(1.6, 0.95)` straight away, and indoors it's eased, with `EyeRoom` and `_dip` | `You.Step`, the indoor way everywhere |
| `_fallen` and `_roll`, falling over in two different ways | `You.Step`, from `Stance.Down` and `Stance.Strung` |
| `_flashlight` and `_light`, with the flicker only indoors | `Headlamp.Toggle()`, `Headlamp.Run(dt)` |
| `Footsteps` in both, `Underfoot`, and `Stride` | `You.Step` |
| `_hands`, `FpRig`, `_tools`, `Hold`, `PoseHands`, and `AnimateHands` | `Hands.Hold(tool)`, `Hands.Pose(HandsDo what, float t)`, `Hands.Run(dt)` |
| `SprayHands`, `ArmsFull`, and the petting arm outdoors | The same `Hands`, so there's one pair |
| The clip planes: near 0.05 out and 0.04 in, and far 70 indoors | 0.04 always, and `Neighborhood.Look` sets how far |
| `_breath`, `_air`, and `Outdoors.Hear` | `You` |

`Stance` is the small struct a part hands to `Step`: `Held`, `Down`, `Strung`, `Burdened`, `NoSprint`, `Boost`, `LoadedBoost`, and `Climbing`.

**The van gets out first.** `StreetPlayer.BuildVan` makes it a child of the player. It moves to `Play/YourVan.cs`, owned by the street: `YourVan.Create(street, pose)`, `Park(pose)`, `Drive(input, dt)`, `Pose At`. That's what lets `_parked`, `_shopVan`, and the van half of `GoWalking` go, along with the van flickering at doors.

**How it's done without breaking everything.** `Prototype` mentions `Walker` 136 times, and most of it is `if (Walker)` meaning "you're outside". So `Prototype.Walker` and `Prototype.Player` stay as properties: `Walker => _you ? _you.Part as OutPart : null`. The order, with the game working after every one:

1. `YourVan` out of `StreetPlayer`.
2. `Headlamp` and `Hands` as classes that both players use, each still with its own.
3. `You` with the camera and the motor, still made anew at every door. Both players take a `You` and stop making their own.
4. Keep the one `You` across doors. That's 3c.

---

## 3c. Doors are only doors

**Written** (2026-12-25, branch `doors`). It compiles, and nothing has run in Unity. What came out differently from below:

- **A door swaps the part, and not the body.** `You.Become<T>()` takes the old part off and puts the new one on. There's one `You` for as long as there's a street, and you're only put somewhere if you aren't within 0.3 m of it already.
- **A part is made anew each time.** Whatever it hangs on you goes on `OnBody` or `OnHead`, or through `Bring`, and goes when it does. That's also why `if (!this)` still works after a wait in `StreetPlayer`.
- **Hands belong to the part,** so nobody had to pick between the two ways of lining them up. They still change at a door.
- **The three ways out are still three functions.** They keep their own books, and none of them rebuilds you.
- **The house is still swapped behind you.** The old one stays up until the outside one's ready.
- **The headlamp stays the way it was,** both ways. It used to go out when you left your own house.
- **A phone call at home or on a job ends if the job or visit does.** You can't walk in or out on one yet.
- **You still press a key to go in, and `InsideOf` isn't used yet.** Walking in needs 3d's door, which knows when the house is ready.

```csharp
// Prototype, and the only way in or out of anywhere
void GoThrough(Part to)
{
    _crossing++;               // whatever was waiting on the last place gives up
    _you.Become(to);
}

// You
public void Become(Part part)
{
    var from = Part;
    from?.Leave(part);
    Part = part;               // no Teleport, no Destroy, and nothing instantiated
    part.Enter(from);
}
```

**What carries over, because nothing touches it:** where you are, `RobberMotor._planar` and `_rise` (so you keep walking, or land the jump), being crouched, `Yaw` and `Pitch`, the eye height, the light, the phone, and what's in your arms.

**Which side you're on** is worked out from where your feet are, not from a key press:

```csharp
Side SideOf(Vector3 feet)      // Neighborhood
    => LotAt(feet) is { } lot && lot.View && lot.House.IsInside(lot.Frame.House(feet.ToRules())) ? Side.In(lot) : Side.Out;
```

It only flips once you're 0.3 m past the doorway, and back at 0.3 m the other way, so standing on the step doesn't flicker. This replaces the teleport in `StreetPlayer.Walk`. Until the server has said yes to a house, its doorway keeps an invisible blocker, the same way other people's storage units do in step 2.

**The three ways out become one.** `EndRobbery`, `EndShopping`, and `EndLiving` each do bookkeeping and then rebuild you. The bookkeeping stays as `SettleRobbery(lot, job)`, `SettleShopping(lot)`, and `SettleHome()`. The rest is `GoThrough(_out)`.

**Nothing's swapped behind you either.** `SwapBehind` puts a fresh house up when you leave, for the outside-only version. With frames, the house you were in can stay: `lot.View.Vacate()` and carry on. It's rebuilt later by `KeepNear`, when it's out of sight.

**Waiting safely.** About 20 places say `if (!this || !walker || Walker != walker) return;` after an `await`, meaning "are they still standing there?". With one body that's always true, so every one of them becomes a real bug at this step. They change to:

```csharp
int at = _crossing;  ...await...  if (Moved(at)) return;     // bool Moved(int at) => !this || _crossing != at;
```

**Reading a recorded position.** `BreakIn` still wants somewhere to start: `InPart.Enter` sets `States[Me.Id]` from `Frame.House(You.Motor.position)`, which is the useful half of `CarryOn`.

---

## 3d. The house catches up without showing

**Written** (2026-12-25, branch `doors`), and tried in Unity the same night, with and without a test server. What's different from the plan below:

- `Doorway` is in `Rules`, so the tests can run it. It's told the answer instead of asking for it.
- **The server doesn't say `same`.** It sends the whole house anyway, so the game compares that with the one it built (`Rules/Foresight.cs`) and builds again if anything's different. All 96 lots tried came out the same as what the server would send.
- **Houses go up early from 7 m**, one at a time, 4 ms a frame. Never a player's house, and not one you've just been in.
- **Once a job's started, you can't back out of it at the door.** To the server, leaving a job is dying on it, and it gives nobody a way out before the first step. You can move about, but only within 2.5 m of where you asked. The same goes for walking in on a burglar at home, and for opening your own shop. Going home, visiting, and shopping can all be called off by walking away.
- **The server hears about the steps you took while it stuck** (`Rules/Footsteps.cs`). It only allows 0.6 m of slack, so without that you'd be yanked back to where you asked.
- The split between the server and the building is written to the log ("door: ..."), for jobs and shops. Against a test server on the same PC, a house that was guessed right took 2 to 7 ms to put up once the answer came. The rest of the wait is the server and the connection.
- **An already open door has no handle**, so walking 2.5 m off is what calls that off.
- **Checked in a sideways house in Unity on 2026-12-26,** next to the same house straight: moving things, hanging a picture, mirrors, cameras on the TV, the drone, and the police wagon.
- **A shop that shuts just as you let go of its door** lets you off. The game says you never went in, and the server only believes it if the shop had shut in the last 20 seconds.
- Not done: the front room first in other players' houses, and walking into your own house without a key press.
- The handle sounds are asked for (sound brief 29). Until they come, a rattle is a quiet thud, a refusal is the usual one, and the rest is silent.

**Where the wait comes from:** the server's answer (one round trip), then building the house (`HouseView.Steps`, 8 ms a frame). I haven't measured the split. That's the first job here: `GoingIn` times each half and logs it, on the slow laptop.

**`Play/Doorway.cs`** runs one door, from the hand going out to it being open:

```csharp
public sealed class Doorway
{
    public enum Is { Shut, Asking, Sticking, Open, Refused }
    public static Doorway Reach(Neighborhood.Lot lot, Func<Task<Answer>> ask);   // E at the door
    public void Run(float dt);      // turns the handle, rattles it once it's Sticking, then swings it open
    public Is Now { get; }          public string Why { get; }
}
```

- **0 to 0.35 s:** the handle turns. Most answers should be back by then, and nobody can tell there was a wait.
- **0.35 to 0.5 s:** your hand stays on it.
- **After 0.5 s:** `Sticking`. It rattles, and you put a shoulder into it. You can walk off, which calls it off (`Neighborhood.CallOff(lot)`, and `/street/{lot}/leave` if the job had started).
- **Refused:** it's locked, or taped, or somebody's home. The handle springs back, and the note says why.

`Wants` stops freezing you: `StreetPlayer.Update` no longer returns early on it.

**Making it faster, in order of how much I expect it to help**

1. **Build before asking.** Shops and houses nobody owns come from `StandIns.For(lot)`, which every game already has. `Neighborhood.ReadyInside(lot)` builds the inside when you come within 6 m. The server's answer adds `same: true` if the house is the one your game made up, and then there's nothing to build.
2. **A player's house can't be built early.** The game isn't told what's inside until the robbery starts, or a cheater could read the traps from the sidewalk. That stays. For those, the front room is built first: `HouseView.Steps(job, from: door)` sorts rooms by how far they are from the door, and the door can open after the first one.
3. **More per frame while the handle turns.** `SwapFrame` is 8 ms. While a `Doorway` is `Asking`, nothing else is going on, so it can be 12.

**The server:** `POST /street/{lot}/rob` gets `same` in its answer. Nothing else changes, and starting a robbery still needs you to be at the door.

---

## Tests

**Without Unity**
- `ASpotComesBackTheSame`: `House(World(p))` for every lot in four squares, within a millimeter, and yaw within 0.01.
- `ADirectionIsntMoved`: `WorldWay` keeps the length, and `WorldWay(a - b) == World(a) - World(b)`.
- `TheServerHearsTheSameRobbery`: a recorded robbery replayed at lot 0 and at the most crooked lot. The lines sent match to the centimeter.
- `NobodySkipsTheFrame`: the source check from 3a.
- `NobodyWaitsOnAWalker`: the source has no `Walker != walker` left after 3c.
- `ADoorSaysWhatItsDoing`: `Doorway` through a quick answer, a slow one, a refusal, and walking off, with a made-up clock.
- `AHouseYouAlreadyKnowIsTheSame`: the server only says `same` when the layouts match, piece for piece, and never for a player's house.

**In Unity**
- `TheStreetNeverMoves`: in and out of a house, a shop, and home. `Street.transform` hasn't changed.
- `YouAreTheSameYou`: the same `Camera`, `RobberMotor`, and `Hands` objects before and after, and no `Destroy` in between.
- `YouKeepWalking`: hold forward through an open door. Your speed never drops by more than 10%, and the eyes never move more than a step's worth in one frame.
- `AJumpThroughADoorLands`: jump on the step and land inside.
- `TheCallGoesOn`: walk in on the phone, and you're still on it.
- `StandingInTheDoorwayPicksOneSide`: ten seconds on the threshold, and at most one change.
- `ARunningJumpClearsOneTile`, `AWholeRobberyWorks`, `ThePitKills`, and `ALiveFloorKills` run at a crooked lot too.
- `TheLastLotIsSteady`: the hands shake less than half a millimeter at the furthest lot.
- `GoingInNeverTakesTooLong`: the slowest frame at a door, against today's number, which has to be measured **before** 3a goes in.

## What could go wrong

| Risk | How bad | What I'd do |
| --- | --- | --- |
| A conversion gets missed, and a trap is a foot from where it looks | High. It's quiet, and only shows at crooked lots | The source check, and the recorded robbery at the most crooked lot |
| `Walker != walker` always passes with one body, so an old answer lands in a new place | High. It'd be rare and strange | `_crossing`, and the test that none are left |
| Hands shake far from the center | Low for now. At 400 m, a position is good to about 0.03 mm. It'd take a town 10 times bigger to see | The steady hands test |
| Jumping tuned to a tile feels different at an angle | Medium. `CharacterController` can catch on slanted seams | The jump test at a crooked lot, before 3b starts |
| Both parts want the same key for a frame at the threshold | Low | `You` reads the input once and gives it to one part |
| It collides with other work: `Prototype.cs` and `StreetPlayer.cs` are in everybody's way | Certain | 3b and 3c by one session at a time, with nobody else in those two files |

## Order, and where you can stop

1. Measure today's door: the slowest frame, and the split between the server and building.
2. 3a. **You can stop here,** and the only difference is that nothing moves under other people.
3. `YourVan`, `Headlamp`, and `Hands`.
4. `You`, still made anew at each door.
5. 3c. This is the one you'll feel. **You can stop here too.**
6. 3d.

Step 4 of the big plan (jobs ending where you're standing, and the ride to jail) needs 3c. Its server half doesn't, and is being built.
