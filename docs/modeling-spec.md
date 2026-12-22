# Modeling spec

For anyone making models for While You Were Out. **Set** means decided. **Proposed** means a sensible
starting number that can still change, so test it on a few pieces before making the whole set.

## The basics

| | | |
| --- | --- | --- |
| Style | Low-poly, chunky, slightly exaggerated early-'90s suburbia | Set |
| Grid | 1 x 1 unit tiles | Set |
| Walls | Sit on the lines between tiles | Set |
| Pivots | Centered | Set |
| Floors | Several, stackable into towers | Set |
| Scale | 1 unit = 1 meter | Proposed |
| Height of one story | 3 units, floor to floor | Proposed |
| Wall thickness | 0.2 | Proposed |
| View | First person, eyes about 1.65 up | Set (eye height proposed) |
| Player | About 1.8 tall and 0.5 wide | Proposed |
| Jump | Up to 0.8 high, and one tile across. Make railings and barriers at least 1.1 tall | Proposed |

## Pivots

Centered means centered left to right and front to back. For height, the proposal is:

| Piece | Pivot height |
| --- | --- |
| Floor tile | On the top surface, where you walk |
| Walls, posts, furniture, props | At the bottom |
| Things that hang on a wall | Center of the back face |
| Things that hang from a ceiling | Center of the top |
| Things carried in the hand | At the grip |

**Moving parts are the exception to centered pivots.** Anything that swings or turns is its own
object, with its pivot where it turns: a door at its hinges, a vault wheel at its center, a camera
head at its mount. Put it under the main piece as a child.

## Building pieces (sizes proposed)

| Piece | Width x depth x height | Notes |
| --- | --- | --- |
| Floor tile | 1 x 1 x 0.2 | Top at 0, body hangs below. The underside is the ceiling of the room below |
| Wall | 1 x 0.2 x 3 | Both sides are visible |
| Corner post | 0.24 x 0.24 x 3 | Covers corners, joins and wall ends. Slightly thicker than a wall so the surfaces don't flicker |
| Wall cap | 1 x 0.24 x 0.05 | Covers the top of a wall with nothing above it |
| Doorway | 1 x 0.2 x 3 | Opening 0.7 wide, 2.1 tall |
| Door | 0.7 x 0.05 x 2.1 | Separate object, pivot at the hinges |
| Window wall | 1 x 0.2 x 3 | Glass is a separate object, so it can break |
| Straight stairs | 1 x 4 x 3 | 15 steps, each 0.2 high |
| Spiral stairs | 2 x 2 x 3 | For towers, where straight stairs don't fit |
| Roof tile | 1 x 1 | Flat to start with |

A one-tile hallway has 0.8 of clear space between its walls: tight, but a player fits.

Wall, floor and doorway pieces must meet with no gaps when repeated. Keep their edges exactly on
the sizes above, and put trim and bevels inside the edges.

## Loot

Loot is physical: burglars pick it up and carry it out. Sizes are proposed.

| Size | Examples | Largest size |
| --- | --- | --- |
| Small (pocket) | Jewelry, cash, watches | 0.2 in any direction |
| Medium (one hand) | VCR, stereo, game console | 0.5 in any direction |
| Big (two hands) | TV, large painting, safe | 0.6 wide, so it fits through a 0.7 doorway |

A big item can be longer than 0.6 in one direction if it can be carried sideways, like a painting.
Make each item its own object, separate from the shelf or table it sits on.

## Security gear

- **Front door camera:** every house has one, and it can't be smashed, so it needs no broken version.
  Make it look tougher than the others.
- **Indoor camera:** intact and smashed. The head is a separate object, with its pivot at the mount.
- **Alarm panel:** hangs on a wall and shows the log of what happened. Leave a flat screen area.
- **TV or monitor for watching tapes:** the screen is a separate flat object, so video can play on it.

## The outside

Players walk around outside each other's houses and look in through the windows, so the outside gets
seen as much as the inside.

- Walls and windows need a finished outside face, not just an inside one.
- **Curtains and blinds:** open and closed versions, sized to fit the window wall.
- **Casing gear:** a drone with a camera (rotors as separate objects), a handheld camera, binoculars.
- **Yard:** grass, path, fence, bushes, mailbox, trash cans, streetlight. The yard's size isn't
  decided, so make these as separate props.

## Characters

The game is first person, so a burglar sees only their own hands. Everyone else sees the whole body,
on tapes and through the windows while casing.

- **Hands and forearms:** a separate model, seen up close, so spend more detail here than on props.
- **Burglar:** one full body, standing in a T-pose or A-pose, ready to be rigged. Use the same
  gloves and sleeves as the hands.

## Broken versions

Anything a burglar can wreck needs a second model with the same size and pivot: walls with a hole
to climb through, smashed windows, forced doors, smashed cameras. Keep the hole at least 0.7 wide
and 1.2 tall.

## Keeping it low-poly

These are guides, not hard limits. Building pieces matter most, because a tower uses hundreds.

| Piece | Triangles |
| --- | --- |
| Walls and floors | Under 100 |
| Small props and tools | Under 300 |
| Furniture, vault, large props | Under 1,000 |
| Characters and dogs | Under 2,500 |

Color everything from one shared palette image instead of giving each model its own textures. It
keeps the style consistent and lets big houses run fast.

## Materials

Unity matches materials by name when a model in `Game/Assets/Models/` is imported, and puts every model
on the same shared set. Use these names and nothing needs setting up by hand:

| Name | For |
| --- | --- |
| `palette` | Everything colored from the palette image |
| `palette_glass` | See-through glass |
| `screen` | Alarm panel, monitor and TV screens |
| `canvas` | Painting art |

To change the palette, replace `palette.png` in that folder. Screens and canvases stay separate objects.

## Exporting

- FBX, one file per piece. Include its moving parts; put the broken version in its own file.
- Apply rotation and scale first, so every object reads rotation 0 and scale 1.
- In Unity, up is +Y and the front of the model faces +Z.
- In Blender: model the front facing -Y, and export with "-Z Forward" and "Y Up".
- Lowercase names with underscores: `wall_wood`, `wall_wood_broken`, `door_plain`.
- Files go in `Game/Assets/Models/`. Collision shapes get added in Unity, so don't model them.

## Wallpaper and floors

Both are pictures, not models: 128 x 128 pixels, seamless both ways, one picture to a meter of wall or a 1 m floor tile,
and only colors from `palette.png`. The importer sets them to point filtering with no mipmaps.

- **Wallpaper:** `Game/Assets/Models/art/wallpaper/wallpaper_<number>_<pattern>_<n>.png`, with its era in
  `Resources/Prototype/wallpaper_eras.txt` (one line each: the file's name without `.png`, then the era, like `1970s-80s`).
- **Floors:** `Game/Assets/Models/art/floors/floor_<number>_<what it is>_<n>.png`, like `floor_075_shag_carpet_1.png`,
  with a line in `Resources/Prototype/floor_eras.txt`: the name, first and last year, and where it was laid (`home`,
  `kitchen`, `bathroom`, `bank`, `arcade` and so on). Rooms nobody picked a floor for get one by that line.

After adding either, run *While You Were Out > Set Up Prototype*.

## Graffiti

- **The piece:** `Game/Assets/Models/graffiti/graffiti_<number>_<name>.png`, see-through around the paint, 2048 pixels at most. Never in a folder
  called `art`, or it turns into a painting.
- **The order it goes on in:** `graffiti/reveal/<the same name>_reveal.png`, in grays. The darkest goes on first.
- **In the game:** each one needs a line in `Rules/Graffiti.cs` with its name, its size in units, and which of the ten cans it takes. New ones go
  at the end, since saved pieces are kept by their place in the list.
- **The can:** held like the saw, with its nozzle facing -X.

## Order to work in

**1. Test set.** Floor tile, wall, corner post, doorway with door. Stop there and put them together
in Unity: if the sizes are wrong, only four pieces need fixing.

**2. The rest of the building set.** Window wall, stairs, wall cap, roof, broken versions.

**3. Props, at any time.** These don't depend on the grid: the vault, the security gear, a TV, a
stereo, a jewelry box, paintings, furniture, a crowbar, a brick, a saw.

**4. Characters, after the test set.** The hands, then the burglar's body.

All of that is done. What's wanted now is always in [the newest brief](next-for-art-and-sound.md).

## Animals

- One FBX for each animal, with its own takes named `<animal>_rig|<take>`, material `character`, and coats in `Models/characters/skins` as
  `<animal>_<coat>.png`. The pivot's on the ground, and the front faces +Z.
- Every animal needs at least `idle`, `walk`, `run`, and `eat`. Say how far one time around `walk` and `run` goes, so its feet don't slide.
- No animal ever gets hurt, so there are no takes for that.

## Grass

- Patches are 1 x 1 m and drawn hundreds at a time, so each one is a single mesh with the `palette` material, under 900 triangles.
- `_patch` is for up close, `_a` and `_b` are thinner clumps for farther off, and `_patch_flat` is trodden down.
