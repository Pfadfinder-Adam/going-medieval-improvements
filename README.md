# Going Medieval improvements (GM Tweaks plugin and data mods)

## To the developers of Going Medieval

This repository is for you, Foxy Voxel. You can use this code and these files for anything. You can copy them, change them, put them into the game, sell them, or treat them as your own, for any legal or other purpose. You do not need to give credit or ask. Nothing is wanted in return. The only goal is a better game.

This permission is only for the developers and publishers of Going Medieval. Nobody else receives any rights. The exact text is in LICENSE.txt.

The repository may grow when something new is found. It is your game: if you would like the repository closed to the public, with full access for your team, just say so and it will be done.

## Where to start

| Read | For |
|---|---|
| [docs/performance.md](docs/performance.md) | optimization: the pause between tasks, path threads, freezes, and a list of small per-frame costs with their place in the code |
| [docs/combat.md](docs/combat.md) | Hold Ground, drawing a rank of soldiers, how friendly fire and facing work today |
| [docs/building.md](docs/building.md) | roof size limits, a roof bug at the west map edge, the stability number that shows a red 0 |
| [docs/settlers-and-ui.md](docs/settlers-and-ui.md) | prayer, game hour, armour in draft, clothing warmth, pets, backstory window, groups, map size |
| [docs/ideas.md](docs/ideas.md) | things that were thought through but not built |
| [docs/how-it-was-made.md](docs/how-it-was-made.md) | the method, how to build, install, check and remove it |

Every page has the same order: what the player sees, what causes it in the game (class and method names), what the plugin does, and what is not checked.

This repository holds only the author's own code, findings in plain words, and small data mods. It holds no source code of the game.

## What is inside

`plugin/src` has the C# source of the BepInEx 5 plugin GM Tweaks (Harmony patches). `plugin/bin/GmTweaks.dll` is the built plugin, version 0.9.0. `plugin/res` has one picture that the plugin embeds and the script that draws it.

`mods` has three data mods in the game's own mod format: GM Map Sizes (a 317 x 317 map), GM Pet Rest (hauling pets rest less) and GM Shared Traits (one shared pool for backstory and background).

`tools/trace_gaps.py` reads the plugin's task trace (gm_goal_trace.csv) and prints the pauses between tasks.

## The changes

Each change has its own switch in the plugin config (BepInEx/config/pfadfinder.gmtweaks.cfg), and each source file starts with a comment that explains what it changes and which game methods it hooks.

| Change | File | Tested in game |
|---|---|---|
| No pause between tasks for settlers, animals, enemies | FastAi.cs | yes, measured |
| Path threads empty the queue before sleeping; 8 threads instead of 4 | FastPaths.cs | yes, by eye |
| Path corridor: A* only in the regions along the route, full search as fallback | PathHelpers.cs | runs; speed gain not measured |
| Path cache | PathHelpers.cs | tried, hit rate under 1%, off by default |
| Hold Ground means standing still | HoldGround.cs | **not yet** |
| Draw a rank with the right mouse button | Formation.cs | **not yet** |
| Roofs up to 20 wide and 41 long | RoofSize.cs | **not yet** |
| Stability view can show a 6 | StabilityDigits.cs | picture is built (log); look not confirmed |
| Prayer only when faith is at or below 50 | PrayThreshold.cs | yes, by log |
| 60 minutes in a game hour | HourLength.cs | yes, by log |
| Armour and helmet work and show only in draft; cap worn under the helmet | BattleKit.cs | yes |
| Separate cap row in the equipment list | CapRow.cs | yes |
| Portrait drawn from what is worn | BattleKit.cs | yes |
| Clothing warmth depends on material | MaterialWarmth.cs | yes |
| Materials sorted by warmth in the material menu | MaterialSort.cs | not yet |
| Haul checkbox on the pet card | PetHaul.cs, PetHaulCheckbox.cs | checkbox placement yes |
| Speed x8, settler groups, All button, reorder settler cards, settler limit 50 in the scenario editor | GmTweaks.cs, Ui.cs | used in play |
| Backstory, background and pseudonym window: bigger, two columns, effects on each card | Traits.cs | first version yes, newest layout not confirmed |
| Memory reserve for maps larger than 266 | GmTweaks.cs | runs |
| Debug: task trace, freeze log, per-Update timing | GoalTrace.cs, FreezeWatch.cs, FrameProfile.cs | yes |
| 317 x 317 map | mods/GM Map Sizes | not yet |

"Not yet" means: the code was checked against the game's current assembly, it builds, and every patch finds its target, but nobody has played with it.

## How it was made

All code was written by Claude, an AI assistant. The author found the problems in the game, looked for the real cause, decided what should change, and tested it in the game. Testing was done in one colony with 15 settlers on Going Medieval 1.2.24, by playing and by reading the logs. It is one player's testing, not a full QA pass.

## How to install

Install BepInEx 5.4.23 (x64) into the game folder, put GmTweaks.dll into BepInEx/plugins, and copy the folders from `mods` into Documents/Foxy Voxel/Going Medieval/Mods. Remove the DLL to go back to the normal game. GM Shared Traits is needed to load saves made with crossed traits. Details are in [docs/how-it-was-made.md](docs/how-it-was-made.md).
