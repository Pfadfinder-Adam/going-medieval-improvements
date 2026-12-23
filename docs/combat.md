# Combat

The findings were read in the version of 22 December 2026. Hold Ground and the rank are built but **not yet played**.

## 1. Hold Ground should mean standing still

**What the player sees.** A settler on Hold Ground still leaves his place to fight and walks back later. A line in a gate falls apart. The word "hold" makes a player expect that nobody moves.

**Cause.**

- `MaintainHoldGroundAiReaction` allows a melee settler to go up to 3 cells away from his post.
- A ranged settler's walk to his post is aborted on each combat tick (every 0.05 s).
- An aborted or failed walk back to the post silently changes the stance to normal draft. The reaction asks for the path again while the first request is still being computed. The first one is aborted, and that counts as failed. So Hold Ground can switch itself off.
- When the button is pressed during a chase, the end of the chase becomes the post.
- The closest enemy in sight is picked, also one behind a wall or on another level. A settler who may not step then waits for an enemy he cannot reach.

**What the plugin does** (`HoldGround.cs`, `[Combat] HoldGroundStandStill`):

- A melee settler hits only what he can reach from his own cell, and picks only such enemies.
- Paths that do not end on the post are refused.
- If something pushes him away, he walks back. After 5 failed tries he holds the cell where he is.
- A failed walk no longer changes the stance.
- A move or attack order still ends Hold Ground, as in the game.
- Enemies use their own subclass (`EnemyMaintainHoldGroundAiReaction`) and are not changed.

If you prefer to keep the 3 cells as a design choice, the lost stance and the aborted walk are still worth a look. They are separate from it.

## 2. Draw a rank

**What the player sees.** A group sent to a place forms a blob. The first settler gets the clicked cell and the others fill the cells around it (`DraftManager.GetFormationPoints`). An archer can end up in front of the swordsmen.

**What the plugin does** (`Formation.cs`, `[Combat] DrawRank`):

1. Select two or more drafted settlers.
2. Hold the right mouse button on the ground and pull a line.
3. They stand along the line: melee in the front rows, ranged behind. A longer line gives fewer rows.
4. A line from left to right faces away from the camera. A line from right to left faces the camera.
5. Marks on the ground show each place before the button is released: orange for melee, blue for ranged, with an arrow to the front.
6. Going back to the start cancels it. Shift with the right button moves the camera, as the right button does in the game.

**How.** Only the cells are chosen here. The order itself is the game's own move order (`DraftOrderGoToLocation`), so the fight behaviour does not change. If a cell cannot be used (tree, wall, water), the nearest free cell within 4 cells is taken. Settlers nearer to the front get the front row, then they are sorted from left to right, so that their ways cross little.

**Checked.** The layout maths was run on 14352 combinations of line and group. No two settlers shared a cell.

**Limit.** The settlers do not turn to the front when they arrive. A move order has no facing, only the enemy move order has one (`LookAtPoint`).

## 3. How it works today: notes for a formation feature

**Friendly fire**

- Hit or miss is rolled when the arrow leaves. Your own men between the archer and the target are never hit and do not block the shot.
- 30% of the misses look for another victim within 2.5 cells of the *target*. Settlers, animals and buildings count.
- With one settler next to the target and nobody else, about 15% of the misses hit him.
- Melee hits only its target. Shots of siege weapons do collide on the way.

**Facing**

- There is no bonus for an attack from behind.
- Blocking works only inside the cover angle of the shield or weapon, and it uses the real direction of the body. So a flank attack already matters a little.
- A walk turns the settler along the path and each attack turns him to the target. A facing set by the player would last only until the fight starts.

**Height.** One level or more above the target: hit x1.3, range x1.2, damage x1.3, critical chance x1.5.

**Unused.** `WorkerMeleeDraftAiPlanGoal` and `WorkerRangedDraftAiPlanGoal` are in no agent of `CombatAiAgents.json`. Drafted melee settlers really use perception (10 cells, line of sight) and then chase.
