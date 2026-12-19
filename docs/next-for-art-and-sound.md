# Next for art and sound

A brief for the Claude helping with 3D models and sound on While You Were Out.

The game: you build a house in an early-'90s suburb, fill it with your stuff and rig it with traps.
Other players break in, in first person, and you watch the tapes afterward. The 43 models so far look
great and are in use. Sizes, pivots and export settings are in [modeling-spec.md](modeling-spec.md),
and everything in it still applies. Sizes below are width x depth x height in Unity units (1 = 1 meter).

Do the work in this order. Each numbered part can be delivered by itself.

## 1. Fix the vault handle

In `vault.fbx`, the wheel (`vault_wheel`) lies flat on its back below the vault, instead of standing
upright on the front of the door. The vault and its door are fine.

The wheel is a child of `vault_door`. These are its position and rotation relative to the door, as
Unity reads them (+Y up, +Z toward the viewer):

| | Now | Should be |
| --- | --- | --- |
| Position | (-0.42, -0.69, 0.26) | (-0.335, 0.48, 0.11) |
| Rotation | (90, 0, 0) | (0, 0, 0) |

That centers it on the front of the door, facing out, with its pivot at its own center so it can spin.

**Likely cause:** the wheel is the only part nested two deep (vault > door > wheel). Blender's
"Apply Transform" export option can misplace nested children. Things to try:

1. Apply the wheel's rotation and scale, clear its parent inverse, and parent it to the door again.
2. If it still comes out wrong, export with "Apply Transform" off, and apply rotations by hand first.

**Check the exported file, not the Blender scene.** Import the FBX into an empty scene and confirm:

- Nothing is below the floor. The lowest point of the whole model is at height 0.
- The wheel's center is about 0.69 above the floor and 0.51 in front of the vault's center.
- Turning the door on its hinge carries the wheel with it.

Check anything else that has a child inside a child the same way.

## 2. Traps

These are the heart of the game, and they are still gray boxes. Each should be readable at a glance by
a careful burglar, and easy to miss by a hurried one.

| File | Size | Notes |
| --- | --- | --- |
| `plate_pressure` | 0.7 x 0.7 x 0.02 | Pivot at the bottom center. The part that sinks is a separate object, `plate_pressure_top` |
| `floor_electric` | 1 x 1 x 0.2 | Fits where a floor tile goes: top at 0, body below. The metal strips are one separate object, `floor_electric_strips`, so the game can make them glow when they're live. Strips rise no more than 0.02 |
| `pit_side` | 1 x 0.1 x 2.8 | One wall of a pit, so that pits side by side can join up. Pivot at the top center of the face that shows; that face points +Z |
| `pit_bottom` | 1 x 1 x 0.2 | Top at 0, like a floor tile, with spikes standing up to 0.5 above it |
| `wire_straight`, `wire_corner` | 1 x 1 tile | A thin cable that runs along the floor through the center of the tile, at most 0.02 high. Burglars follow it to work out what a plate does |

## 3. Hands and burglar

**Hands.** `hands_fp` is one object, so one hand can't swing while the other stays still. Please split it:

- `hand_right`: closed around a handle 0.03 thick. Pivot at the center of the grip, with the handle
  running along +Y, so the crowbar (whose pivot is also at its grip) drops straight in.
- `hand_left`: relaxed, with the same kind of pivot.
- `hands_carry`: both hands held apart as if carrying a TV 0.6 wide. Pivot midway between the palms.

**Burglar.** The model is a T-pose with no skeleton, so it can't move yet. Please rig it:

- A skeleton that Unity's Humanoid setup accepts (hips, spine, head, arms, legs), still exported as a
  T-pose. Fingers don't need bones.
- An empty object called `tool` in the right palm, lined up like the grip on `hand_right`.
- Animations, at 30 fps and in place (no forward movement). Loop the ones marked *:
  `idle`*, `walk`*, `run`*, `crouch_idle`*, `crouch_walk`*, `carry_walk`* (both arms out front),
  `jump`, `swing` (overhead, 0.4 seconds), `climb` (over a window sill 0.9 high, 0.8 seconds),
  `shocked` (electrocuted, ends lying on the ground) and `fall` (falling into a pit).

If time is short, `idle`, `walk`, `run` and `swing` matter most. Burglars are mostly seen on grainy
security tapes from a ceiling corner, so big, clear poses beat subtle ones.

## 4. The outside

| File | Size | Notes |
| --- | --- | --- |
| `van` | 1.8 x 4 x 2.15 | The getaway van. Front faces +Z. Separate objects: both back doors (pivot at the hinges) and four wheels (pivot at the axle) |
| `fence_panel`, `fence_post` | 1 wide, 1.25 high | Panels repeat with no gaps, pivot at the bottom center |
| `streetlight` | 4.5 high | The lamp is a separate object, `streetlight_lamp` |
| `porch_light`, `ceiling_light` | Under 0.3 | Porch light: pivot at the center of the back. Ceiling light: center of the top. Lamps separate, named the same way |
| `mailbox`, `trash_can`, `bush`, `tree` | Real-world sizes | Pivot at the bottom center |

## 5. Painting art

The canvases are blank. Make a few PNGs in the style of cheap early-'90s wall art: 1536 x 1024 for the
large painting and 1024 x 768 for the small one. Original art only. Put them in
`Game/Assets/Models/art/` and name them `art_large_01`, `art_small_01` and so on.

## Sounds

The game currently makes its sounds from raw noise and beeps. These replace them.

**Format**

- WAV, 44.1 kHz, 16-bit, **mono** (the game places sounds in 3D, and stereo files defeat that).
- Dry, with no reverb. Trim silence at the start, since even a little makes actions feel late.
- Peaks at about -3 dB, with loops that join without a click.
- For sounds heard often, make several versions: `step_wood_01`, `step_wood_02` and so on.
- The repository is public, so use only sounds made for this game or licensed for redistribution (CC0 is
  simplest). Note where each one came from in `Game/Assets/Sounds/credits.md`.
- Files go in `Game/Assets/Sounds/`.

**First, the ones the game already plays**

| File | Versions | Length | What it is |
| --- | --- | --- | --- |
| `step_wood` | 6 | 0.15 s | Soft footstep indoors |
| `land` | 3 | 0.3 s | Landing from a jump |
| `thud` | 3 | 0.4 s | Something heavy put down, or loaded in the van |
| `take` | 3 | 0.2 s | Grabbing an item |
| `door_open`, `door_close` | 2 each | 0.5 s | Hollow wooden front door |
| `swing` | 3 | 0.25 s | Crowbar through the air |
| `clank` | 4 | 0.3 s | Crowbar hitting a wall |
| `smash_glass` | 3 | 1 s | Window breaking |
| `smash_camera` | 2 | 0.6 s | Plastic and electronics breaking |
| `plate_click` | 1 | 0.1 s | Stepping on a pressure plate. The most important sound in the game: quiet, and unmistakable |
| `electric_hum` | 1, loop | 2 s | A live electric floor. Should make you nervous |
| `zap` | 2 | 1 s | Electrocution |

**Then, new ones**

| File | Versions | Length | What it is |
| --- | --- | --- | --- |
| `step_grass`, `step_path` | 4 each | 0.15 s | Footsteps outside |
| `pit_fall` | 2 | 1 s | Falling, and the landing |
| `vault_wheel` | 1, loop | 2 s | Wheel turning while the vault is being opened |
| `vault_open` | 1 | 1 s | Bolts, then the heavy door |
| `window_climb` | 2 | 0.8 s | Cloth and effort |
| `van_door`, `van_drive_off` | 1 each | 0.8 s, 4 s | The getaway |
| `panel_beep` | 1 | 0.15 s | The alarm panel logging something |
| `night_outside` | 1, loop | 30 s | Crickets and distant traffic |
| `house_inside` | 1, loop | 30 s | Fridge hum, a clock, the odd creak |
| `tape_start`, `tape_stop` | 1 each | 0.5 s | VCR buttons and clunk |
| `tape_hiss`, `tape_static` | 1 each, loop | 5 s | Under the security footage, and when a camera's signal is lost |

## Delivering

- Models go in `Game/Assets/Models/`, in the folders already there. Put the traps in `props_traps`, and
  the outside pieces in `props_outside`.
- Keep the material names `palette`, `palette_glass`, `screen` and `canvas`. Unity hooks them up on
  import. New colors go in empty cells of `palette.png`. Don't move or change the ones already there,
  because every model depends on them.
- Keep file names the same when updating a model, so the game picks up the new version.
- Include a short list of what's new or changed, and anything that isn't finished.
