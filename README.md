# Going Medieval improvements (GM Tweaks plugin and data mods)

## To the developers of Going Medieval

This is for you, Foxy Voxel. You can use this code and these files for anything. You can copy them, change them, put them into the game, sell them, or treat them as your own, for any legal or other purpose. You do not need to give credit or ask. Nothing is wanted in return. The only goal is a better game.

This permission is only for the developers and publishers of Going Medieval. Nobody else receives any rights. The exact text is in LICENSE.txt.

## How it was made

All code was written by Claude, an AI assistant. The author found the problems in the game, looked for the real cause, decided what should change, and tested it in the game.

All testing was done in one colony with 15 settlers on Going Medieval 1.2.24, by playing and by reading the game logs and the plugin's own logs. It is one player's testing, not a full QA pass.

## What is inside

`plugin/src` has the C# source of the BepInEx 5 plugin GM Tweaks (Harmony patches). `plugin/bin/GmTweaks.dll` is the built plugin. `plugin/build.sh` builds it with Roslyn csc against the game's Managed folder and BepInEx 5.4.23; set GM_MANAGED, BEPINEX_CORE and CSC to your paths.

`mods` has three data mods in the game's own mod format: GM Map Sizes (a 317 x 317 map), GM Pet Rest (hauling pets rest less) and GM Shared Traits (one shared pool for backstory and background).

`tools/trace_gaps.py` reads the plugin's task trace (gm_goal_trace.csv) and prints the pauses between tasks.

## The changes

Each change has its own switch in the plugin config (BepInEx/config/pfadfinder.gmtweaks.cfg), and each source file starts with a comment that explains what it changes and which game methods it hooks.

| Change | File | Tested in game |
|---|---|---|
| No pause between tasks for settlers, animals, enemies | FastAi.cs | yes |
| Path threads empty the queue before sleeping; 8 threads instead of 4 | FastPaths.cs | yes, by eye |
| Path corridor: A* only in the regions along the route, full search as fallback | PathHelpers.cs | runs; speed gain not measured |
| Path cache | PathHelpers.cs | tried, hit rate under 1%, off by default |
| Prayer only when faith is at or below 50 | PrayThreshold.cs | yes, by log |
| 60 minutes in a game hour | HourLength.cs | yes, by log |
| Armour and helmet work and show only in draft; cap worn under the helmet | BattleKit.cs | yes |
| Separate cap row in the equipment list | CapRow.cs | yes |
| Portrait drawn from what is worn | BattleKit.cs | yes |
| Clothing warmth depends on material | MaterialWarmth.cs | yes |
| Materials sorted by warmth in the material menu | MaterialSort.cs | not yet |
| Haul checkbox on the pet card | PetHaul.cs, PetHaulCheckbox.cs | checkbox placement yes |
| Speed x8, settler groups, All button, reorder settler cards, settler limit 50 in the scenario editor | GmTweaks.cs, Ui.cs | used in play |
| Backstory window: bigger, two columns, text under each entry | Traits.cs | yes |
| Memory reserve for maps larger than 266 | GmTweaks.cs | runs |
| Debug: task trace, freeze log, per-Update timing | GoalTrace.cs, FreezeWatch.cs, FrameProfile.cs | yes |
| 317 x 317 map | mods/GM Map Sizes | not yet |

## Notes on freezes

With FreezeWatch and FrameProfile on, every frame longer than 250 ms is logged together with the five slowest Update methods of that frame. Freezes of 0.3 to 3 seconds happen in the first 15 seconds after loading a save, and the autosave freezes the game for about 6 seconds. In these frames all 168 Update methods together take only a few milliseconds, so the time is spent inside the engine, probably rendering or asset loading. On exit there are a few NullReferenceExceptions in TMP_SubMeshUI.OnDisable.

## How to install

Install BepInEx 5.4.23 (x64) into the game folder, put GmTweaks.dll into BepInEx/plugins, and copy the folders from `mods` into Documents/Foxy Voxel/Going Medieval/Mods. Remove the DLL to go back to the normal game. GM Shared Traits is needed to load saves made with crossed traits.
