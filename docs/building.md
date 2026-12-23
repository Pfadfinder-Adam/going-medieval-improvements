# Building

## 1. Roof size

**What the player sees.** A roof can be at most 12 wide and 21 long. A hall that is 13 wide cannot get one roof.

**Cause.** Two limits that have nothing to do with each other:

- Width (support to support): `maxLength` 12 in `RoofComponentsRepository.json`.
- Length (roof strips in one drag): `BuildingPlacementManager.maximumGridSize` is 20, which gives 21 strips. Floors, walls and the stability view use the same field.

Both are used only while the roof is dragged. A placed roof saves its own size.

**What the plugin does** (`RoofSize.cs`, `[Roof] MaxWidth` 20 and `MaxLength` 41). Both values are raised only inside `RoofPlacementTick` and put back after it, so floors and walls keep their limit. The height stays at 4 for roofs wider than 12, because height 5 would reach into the level above.

**Status.** Not yet played. By the code, saves with such roofs load without the plugin.

## 2. Roof bug at the west map edge

**Read, in the normal game.** When a roof is dragged toward smaller x and z, and the start is closer to the west edge than `maxLength`, the limit is computed as the absolute value of start minus `maxLength`. That value should be negative, so its absolute value is a cell on the wrong side, and the roof goes to a wrong place. The branch for one of the other drag directions uses the same formula without the absolute value, so the same here should fix it. The plugin limits the width there.

## 3. The stability view shows a red 0 for a 6

**What the player sees.** With a mod that raises the maximum stability from 4 to 6, solid ground shows a red 0. It looks as if nothing can be built there. The real stability is right.

**Cause.** The picture `stabilityNumbers` has 6 cells, for the digits 0 to 5. `StabilityVisualizer.maxStabilityToDisplay` is 6, and the shader uses it as the number of cells. A 6 reads past the end of the picture, the texture repeats, and the first cell appears again: the red 0.

**What the plugin does** (`StabilityDigits.cs`). At run time it builds a picture with 7 cells from the game's own picture and one more digit, and sets the number of cells to 7. A simple fix in the game would be to clamp the shown value to 5, or to add one more digit to the picture.

This cannot happen in the game without mods, because the maximum there is 4.
