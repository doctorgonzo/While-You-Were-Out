# Art brief: ski mask

**Status:** placeholder in the game since 0.8.0 (`Game/Assets/WhileYouWereOut/Resources/Tools/ski_mask.png`, hand-drawn at 192×192). Replace it with a real model.

## What it is
A $30 tool in the robber's shop. If you wear it on a job, the homeowner's tapes don't catch your face, so they can't mark you for getting even. Without it, your face is on the replay and the victim gets a red X on your door.

## What we need
1. **A model** (`ski_mask.fbx` in `Assets/Models/props_tools/`, next to `gas_mask.fbx`). It should match the existing props: low poly, flat colors, no textures beyond the swatch atlas.
   - A classic three-hole balaclava (two eyes and a mouth) or a single eye slit. Pick whichever reads better at 34px.
   - Dark knit (charcoal or navy), a ribbed neck hem, and an optional little pom on top.
   - It's shown on its own as a shop and belt icon, so it should stand up in the shape of a head (no head inside).
2. **On-body:** a version that fits over the robber's head so the masked skin and the mask line up. Today the mask is a skin recolor (`Skins.Unmask` swaps the face and hair swatches), so a real head piece can replace that.

## Where it shows
The shop tile, the packing screen, the toolbelt HUD, and the fence call. All of them use `ToolPictures`, which renders the model, so once the model lands the PNG override can be deleted.

## Hookup
- Add the model, then add a `Toolbelt.SkiMask` pose in `ToolPictures.Take` if the default angle looks off.
- Delete `Resources/Tools/ski_mask.png`. The drawn-picture fallback in `ToolPictures` can stay for the next tool that ships before its model.

## Second ask: the game's icon
Make the balaclava the app icon, based on the placeholder. We need a clean 1024×1024 master that holds up down to 16px. Give it an outline or a colored backdrop so the dark knit doesn't vanish on a dark taskbar. Deliver PNGs at 1024, 512, 256, 128, 64, 32, and 16, plus a Windows .ico and a Mac .icns.

## Look
Keep the placeholder's vibe: menacing but goofy. Think "guy who bought it at a gas station an hour ago", not special forces.
