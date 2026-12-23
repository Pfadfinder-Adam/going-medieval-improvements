# Performance

Three kinds of statements are used here:

- **Measured**: a number from a log of a real game.
- **Read**: found in the game's code, not measured.
- **Estimate**: a guess of the gain from the code and the profile. Please profile before you spend time on it.

## 1. The pause between tasks

**What the player sees.** A settler finishes one block and stands for a moment before the next one. The pause feels the same at x1 and at x4, so at high speed a large part of the working time is lost.

**Measured** (14 settlers, about 16 minutes, mostly x4 and x8):

| | Game | With the plugin |
|---|---|---|
| End of one goal to start of the next, median | 0.2 s real time at every speed (0.8 to 1.7 game seconds at x4 to x8) | 0.00 s |
| The same with 3 higher goals that fail to start | 0.33 s | failed goals add no time |
| The same with 7 failed goals | 0.61 s | failed goals add no time |
| Change of action inside a goal | 0.03 s, about 2 frames | about 0.02 s, 1 frame |

After a goal that fails while running, about 0.14 s is still left with the plugin.

In a chop-one-tree cycle at x8, 0.37 s of 0.84 s (44%) was overhead, not walking or chopping.

**Cause.** The cost is tied to frames and threads, not to game time, so it does not shrink when the game runs faster:

1. `Agent.OnGoalEnded` delays the next tick by 0.01 s after success and 0.5 s after any other end. `Agent` counts this delay with unscaled time.
2. Goal init steps go to worker threads. `ThreadingJobSystem` threads take one job and then wait at least 1 ms, and the result is applied in the next frame.
3. When a goal with a higher priority fails to init, the next one is tried a frame later. PlantCrops, Fishing, PrisonStashHauling and FillMedicineStorage failed most often.
4. `Goal.Tick` spends one frame on setup, one on the next action, and one for each action change, also for actions that take no time.

**What the plugin does** (`FastAi.cs`, config section `[FastAi]`):

- `SameFrameActions`: steps that take no time run in the same frame, with a cap of 16.
- `SameFrameGoals`: after a goal ends, the next one is picked and started in the same frame.
- `InlineInit`: goal init steps run on the main thread.
- `FailMemorySeconds`: a goal that just failed to start is skipped for 3 game seconds for that agent.
- `ScaleDelay`: no delay after success, 0.5 *game* seconds after a failure.

**A trap we fell into.** Goal priorities are updated a frame later (`GoalScheduler`). When the next goal was picked in the same frame, the old priorities were used, so a settler who had just finished praying started to pray again, for hours (2142 prayer starts instead of 37). The fix is to update priorities before a same-frame pick.

**Not checked.** The effect of `InlineInit` on frame time in a very large colony.

## 2. Path threads sleep after every path

**Read.** `PathProcessorManager` has 4 threads and one queue for all settlers, animals and enemies. Each thread takes one path and then waits at least 1 ms. On Windows such a wait can last up to about 15 ms, so a long queue drains slowly even when the threads have nothing else to do. `ThreadingJobSystem` has the same pattern.

**What the plugin does** (`FastPaths.cs`): a thread empties the queue before it sleeps, and there are 8 threads instead of 4. By eye, settlers start to walk sooner. The gain is not measured.

**Path corridor** (`PathHelpers.cs`): first a cheap route over the map regions, then A* only in the regions on that route and their neighbours. If that finds nothing, the normal full search runs. In one log 1555 paths used the corridor and none needed the fallback. The speed gain is not measured.

**Path cache** (`PathHelpers.cs`): not useful. Same start, same end and same rules came up in under 1% of the requests in longer play. It is off by default.

**Read.** Several goals (hunger, hauling, stockpiles, fire, doors and others, about a dozen files) call the immediate path search on the main thread. When many settlers look for work in the same frame, this can cost a visible hitch.

## 3. Freezes

**Measured** with `FreezeWatch.cs` and `FrameProfile.cs`. Every frame longer than 250 ms is logged with garbage collections, path work and the five slowest Update methods.

- 0.3 to 3 s freezes in the first 15 to 20 seconds after a save is loaded.
- About 6 s freeze at every autosave.
- In almost all of these frames all 168 Update methods together take only a few milliseconds. There was no garbage collection and no path work to blame. So the time is inside the engine, probably rendering or asset loading, or in work that does not run in an Update method.
- On exit there are a few NullReferenceExceptions in `TMP_SubMeshUI.OnDisable`.

## 4. Where a frame goes on a weak computer

**Measured** on a low-end laptop with integrated graphics, game 1.2.17, 1024 x 768, shadows off, 27 FPS (36.5 ms per frame):

| ms per frame | Part |
|---|---|
| 11.4 | culling and rendering on the main thread |
| 6.8 | all Update methods |
| 4.7 | waiting for the graphics chip |
| 3.6 | particle systems |
| 1.7 | UI canvases |
| 1.5 | animation |
| 1.1 | physics |

At 1600 x 900 the same save ran at 12.5 FPS and waited 46 ms per frame for the graphics chip. The number of pixels is what decides there. A separate render scale for the 3D world, with the UI at full resolution, would help such computers most. All canvases are already screen space overlay, so the UI would stay sharp.

## 5. Small costs per frame

No single big waste was found. These are small ones. Together they are estimated at 2 to 5 ms of the 36.5 ms above. They were read in 1.2.17, and the places in the list were looked up again in the version of 22 December 2026. None of them is in the plugin and none is measured on its own.

| Where | What happens | Possible change | Estimated gain per frame |
|---|---|---|---|
| `OcclusionCullingManager.Update` | the 30 Hz limit does nothing below 30 FPS, so it runs every frame, also with a still camera | run it when the camera or the layer changes, plus about twice per second | 0.5 to 1.1 ms |
| same class | any registered or removed object marks all 3 buffers dirty, so one new pile causes 3 full rewrites | write only the changed cells | not estimated |
| `OutlinePostProcess` | with the mouse on any object, the mask camera renders twice, although nothing is selected | skip the second camera render when the selection is empty (the final copy stays) | 0.15 to 0.6 ms |
| `UI_world_camera` | a second full deferred camera for a few order markers | forward rendering for this camera | 0.1 to 0.3 ms, and 0.2 to 0.5 ms on the graphics chip |
| `SSMS` haze blur | 3 to 5 full or partial screen passes, also at intensity 0 | switch the component off at 0 | 0.1 to 0.2 ms, and 0.4 to 0.9 ms on the graphics chip |
| `PrismSharpen` | one full-screen pass, also when sharpness is 0 | switch the component off at 0 | 0.15 to 0.4 ms on the graphics chip |
| `EnvironmentUpdate` | asks for a new 16-pixel sky reflection every 0.05 s, for a sky that changes over minutes | once every few seconds | 0.05 to 0.25 ms |
| `FireMeshLogic.OnLateTick` | uploads the tags of the whole map (about 4.5 MB on the large map) when any creature steps to a new cell, although only burning cells use them | upload only while something burns | 0.08 to 0.25 ms |
| `RtsCamera.ShouldCameraMoveToTargetLayer` | 10 to 26 raycasts per frame, also with a still camera | keep the last answer while the camera stays in the same cell | 0.05 to 0.2 ms |
| `SteamSdkManager.Update` | asks Steam every frame if it runs | about 4 times per second | 0.12 to 0.19 ms |
| `SelectionPanelManager` | refreshes the open panel 5 times per second, 2.5 to 15 ms each | 2 times per second, or only on change | fewer small hitches |
| `StatsUpdateManager` | all stat containers become due in the same frame, up to 12.6 ms | one container per frame | one hitch less |
| `WorldTimeManager`, hour change | all hourly work runs in one frame, 20 to 173 ms | spread it over several frames | one hitch less per game hour |
| `MonoSingleton.Instance` | takes a lock on every read, and it is read many times per frame | a plain static read after creation | not estimated |

Already good, so not worth time: `MapChunk.OnLateTick` (one flag test per chunk), hiding of upper levels (runs only on change), and the world pictures behind popups (the game stops drawing the world there).

## How to repeat the measurement

1. Set `[Diag] TraceGoals = true` and play a few minutes at x1 and at x4.
2. Run `python tools/trace_gaps.py "<game>/BepInEx/gm_goal_trace.csv" S`. The last letter keeps settlers only (S), animals (A) or others (N).
3. To compare with the normal game, set `SameFrameActions`, `SameFrameGoals`, `InlineInit` and `ScaleDelay` to false and `FailMemorySeconds` to 0, and repeat.
