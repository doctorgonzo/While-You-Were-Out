Floor pictures: wood, tile, linoleum, carpet, concrete.

- Name: floor_<number>_<what it is>_<n>.png, for example floor_075_shag_carpet_1.png. The words after the number
  become its name in build mode ("Shag carpet").
- 128 x 128 pixels, seamless both ways, only palette.png colors. One picture covers one 1 m floor tile.
- Each needs a line in Resources/Prototype/floor_eras.txt: the name, its first and last year, and where it was laid
  (home, kitchen, bathroom, bank, arcade and so on, comma-separated, underscores for spaces). The game picks floors
  for rooms nobody picked for by that line, so a floor without one isn't used.
- Then run While You Were Out > Set Up Prototype.
