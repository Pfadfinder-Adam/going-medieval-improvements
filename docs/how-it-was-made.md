# How it was made

## The method

1. **Start from something seen in play.** "They stand still after every block." "I said hold, and they walk."
2. **Look for the cause before changing anything.** Class and data names were looked up in the game's assembly and in the JSON files in StreamingAssets, on the author's own copy of the game.
3. **Measure when the cause is not clear.** The pause between tasks had six possible causes. A trace of every goal (`GoalTrace.cs`) showed the real one. The same trace after the change showed the result.
4. **Change as little as possible.** One Harmony patch at the place of the cause. Where possible the game's own orders and methods do the work.
5. **Every change has a switch.** If a patch throws an error in play, most parts log it, switch themselves off and let the game's own code run.
6. **Check the code first, then play.** The patch targets are checked against the current assembly. Then the author plays and reads the log.

Mistakes are written down too: the prayer loop in [performance.md](performance.md), the path cache that did not help, and the settings patch that crashed at the start.

## Build

You need Roslyn `csc`, the game's `Managed` folder and BepInEx 5.4.23.

```sh
export GM_MANAGED="<Going Medieval>/Going Medieval_Data/Managed"
export BEPINEX_CORE="<BepInEx 5.4.23>/BepInEx/core"
export CSC="csc"
sh plugin/build.sh
```

The result is `plugin/out/GmTweaks.dll`. The game's DLLs are not in this repository.

## Install

1. Unpack BepInEx 5.4.23 (x64) into the game folder.
2. Copy `plugin/bin/GmTweaks.dll` to `BepInEx/plugins`.
3. Optional: copy the folders from `mods` to `Documents/Foxy Voxel/Going Medieval/Mods` and switch them on in the game.
4. Start the game. `BepInEx/LogOutput.log` must have the line `GM Tweaks 0.9.0 loaded`.
5. The settings are in `BepInEx/config/pfadfinder.gmtweaks.cfg` after the first start.

No file of the game is changed.

## Remove

Delete `GmTweaks.dll` to go back to the normal game. To remove BepInEx too, delete the `BepInEx` folder, `winhttp.dll`, `doorstop_config.ini` and `.doorstop_version`.

Saves made on the 317 x 317 map need the plugin and the map mod. Saves with crossed traits need GM Shared Traits.

## Game versions

The first part was made and played on 1.2.24. After the Steam update of 22 December 2026 the plugin was built against the new files. Another update can move a patched method. Then the log shows an error with the name of the patch.
