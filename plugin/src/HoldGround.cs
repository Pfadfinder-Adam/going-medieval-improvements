// Hold Ground = stand still (0.8.0).
// In the game a melee settler on Hold Ground still steps out up to 3 cells from his post and walks back.
// Here he attacks only what he can reach from his post. The post is, as in the game, the end of the move order he is walking,
// or else his own cell. If something pushes him off the post, he walks back to it.
// Two more game faults are handled in the same tick:
//  - a ranged settler's walk to the post was aborted on every combat tick;
//  - a walk to the post that was aborted or failed switched the stance silently to normal draft.
// Only the settlers' reaction is changed: enemies use the subclass EnemyMaintainHoldGroundAiReaction.
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using NSEipix;
using NSEipix.Base;
using NSMedieval;
using NSMedieval.CombatAi;
using NSMedieval.Draft;
using NSMedieval.Goap;
using NSMedieval.Goap.Goals;
using NSMedieval.Manager;
using NSMedieval.State;
using NSMedieval.State.WorkerJobs;
using NSMedieval.Types;
using NSMedieval.Village.Map;
using NSMedieval.Village.Map.Pathfinding;

namespace GmTweaks
{
    internal static class HoldGround
    {
        // Kept near the game's 3, so the game's other uses of the value still work. The odd number marks a settler's stance in IsPathHoldGroundValid.
        internal const float Mark = 2.999f;
        const int MaxFails = 5;

        class Walk { public Vec3Int Post; public int Fails; }

        static readonly ConditionalWeakTable<CombatAiAgent, Walk> Walks = new ConditionalWeakTable<CombatAiAgent, Walk>();
        internal static readonly AccessTools.FieldRef<CombatAiReaction, CombatAiAgent> ReactionAgent = AccessTools.FieldRefAccess<CombatAiReaction, CombatAiAgent>("agent");
        internal static readonly AccessTools.FieldRef<CombatAiSensor, CombatAiAgent> SensorAgent = AccessTools.FieldRefAccess<CombatAiSensor, CombatAiAgent>("agent");
        internal static readonly Action<CombatAiAgent, CombatAiState, object> SetState =
            AccessTools.MethodDelegate<Action<CombatAiAgent, CombatAiState, object>>(AccessTools.Method(typeof(CombatAiAgent), "SetState", new[] { typeof(CombatAiState), typeof(object) }));
        internal static bool Failed;

        internal static bool On { get { return !Failed && Plugin.HoldGroundStandStill.Value; } }

        internal static bool IsSettlers(MaintainHoldGroundAiReaction r) { return r.GetType() == typeof(MaintainHoldGroundAiReaction); }

        internal static void Fail(Exception e) { Failed = true; Plugin.Log.LogError("HoldGround off: " + e); }

        internal static void Tick(CombatAiAgent ai)
        {
            var human = ai.AgentOwner as HumanoidInstance;
            if (human == null || human.HasDisposed || human.HasDied || human.PathDriver == null) return;

            var target = ai.GetState<IDamageTakingAgent>(CombatAiState.PreferedTarget);
            if (target != null && !target.HasDisposed)
            {
                bool melee = CombatUtils.GetAttackType(human) == AttackType.Melee;
                float maxHeight = melee ? CombatUtils.GetMaxHeightDiff(human, target) : -1f;
                if (!CombatUtils.IsInAttackRange(human, target, maxHeight))
                    MonoSingleton<CombatTargetManager>.Instance.RemovePreferredTarget(human);
                return;
            }

            if (human.HasActivePath || human.PathDriver.IsProcessing) return;
            Vec3Int post;
            if (!ai.TryGetState<Vec3Int>(CombatAiState.HoldGroundGridPosition, out post)) return;
            Vec3Int here = human.GetGridPosition();
            if (post == default(Vec3Int) || post.Distance(in here) <= 0.25f) return;
            GoToPost(ai, human, post);
        }

        // The game picks the closest enemy it sees, also one behind a wall or a level below. A settler who may not step
        // would wait for that one, so here only an enemy he can hit from his cell is picked.
        internal static void Pick(CombatAiAgent ai, HumanoidInstance human)
        {
            var current = ai.GetState<IDamageTakingAgent>(CombatAiState.PreferedTarget);
            if (current != null && !current.HasDisposed)
            {
                if (!CombatAttackerPositioningManager.IsInAttackPosition(human, current))
                    MonoSingleton<CombatTargetManager>.Instance.RemovePreferredTarget(human);
                return;
            }
            IDamageTakingAgent next;
            if (human.HasActivePath || (ai.TryGetState<IDamageTakingAgent>(CombatAiState.NextTarget, out next) && next != null)) return;
            HashSet<IDamageDealAgent> seen;
            if (!ai.TryGetState<HashSet<IDamageDealAgent>>(CombatAiState.PerceptionHostiles, out seen) || seen == null) return;
            IDamageTakingAgent best = null;
            float bestDistance = float.MaxValue;
            Vec3Int here = human.GetGridPosition();
            bool set;
            foreach (var enemy in seen)
            {
                var take = enemy as IDamageTakingAgent;
                if (take == null || enemy.HasDisposed || enemy.CombatAi == null) continue;
                if (enemy.CombatAi.TryGetState<bool>(CombatAiState.Fainted, out set) || !enemy.CombatAi.TryGetState<bool>(CombatAiState.IsAggressive, out set)) continue;
                Vec3Int there = take.GetGridPosition();
                float d = here.DistanceSquared(in there);
                if (d >= bestDistance || !CombatUtils.IsAttackPossible(human, take) || !CombatUtils.CanBeTargeted(take)
                    || !CombatAttackerPositioningManager.IsInAttackPosition(human, take)) continue;
                bestDistance = d;
                best = take;
            }
            if (best == null) return;
            SetState(ai, CombatAiState.NextTarget, best);
            SetState(ai, CombatAiState.IsDraftAutoTargetSet, true);
        }

        static void GoToPost(CombatAiAgent ai, HumanoidInstance human, Vec3Int post)
        {
            var walk = Walks.GetOrCreateValue(ai);
            if (walk.Post != post) { walk.Post = post; walk.Fails = 0; }
            if (walk.Fails >= MaxFails)
            {
                // The post cannot be reached (built over, door locked): hold the present cell instead of leaving the stance.
                walk.Fails = 0;
                SetState(ai, CombatAiState.HoldGroundGridPosition, human.GetGridPosition());
                return;
            }
            var cfg = new PathfinderDriverExecCfg();
            cfg.Path = P2PPath.Construct(human, post);
            cfg.StatusCb = delegate (bool ok) { if (ok) walk.Fails = 0; else walk.Fails++; };
            human.PathDriver.ExecutePath(cfg);
        }

        // Clicked during a chase: the game takes the end of the chase as the post. Hold means here.
        internal static void FixPost(CombatAiAgent ai, HumanoidInstance human)
        {
            var draft = human.IDraftableBehaviour;
            var driver = human.PathDriver;
            if (draft == null || !draft.IsDrafting || driver == null) return;
            var order = draft.LastDraftOrder as DraftOrderGoToLocation;
            if (driver.IsProcessing && order != null)
            {
                SetState(ai, CombatAiState.HoldGroundGridPosition, order.TargetGridPosition);
                return;
            }
            if (!human.HasActivePath) return;
            if (order != null && order.TargetGridPosition == driver.FinalDestination) return;
            driver.Abort();
            SetState(ai, CombatAiState.HoldGroundGridPosition, human.GetGridPosition());
        }
    }

    [HarmonyPatch(typeof(MaintainHoldGroundAiReaction), "MaxDistanceFromHoldVoxel", MethodType.Getter)]
    internal static class Patch_HoldGroundDistance
    {
        static void Postfix(ref float __result) { if (HoldGround.On) __result = HoldGround.Mark; }
    }

    [HarmonyPatch(typeof(MaintainHoldGroundAiReaction), "CombatTick")]
    internal static class Patch_HoldGroundTick
    {
        static bool Prefix(MaintainHoldGroundAiReaction __instance)
        {
            if (!HoldGround.On || !HoldGround.IsSettlers(__instance)) return true;
            try { HoldGround.Tick(HoldGround.ReactionAgent(__instance)); return false; }
            catch (Exception e) { HoldGround.Fail(e); return true; }
        }
    }

    [HarmonyPatch(typeof(AttackClosestHostileInPerceptionAiReaction), "Refresh")]
    internal static class Patch_HoldGroundPick
    {
        static bool Prefix(AttackClosestHostileInPerceptionAiReaction __instance)
        {
            if (!HoldGround.On) return true;
            try
            {
                var ai = HoldGround.ReactionAgent(__instance);
                var human = ai.AgentOwner as HumanoidInstance;
                if (human == null || human.HasDisposed || human.IDraftableBehaviour == null
                    || human.IDraftableBehaviour.CombatMode != UnitCombatModeType.DraftedHoldGround
                    || CombatUtils.GetAttackType(human) != AttackType.Melee) return true;
                HoldGround.Pick(ai, human);
                return false;
            }
            catch (Exception e) { HoldGround.Fail(e); return true; }
        }
    }

    // Every path that does not end on the post is refused at its start.
    [HarmonyPatch(typeof(MaintainHoldGroundAiReaction), "PathGoesOutsideOfRadius")]
    internal static class Patch_HoldGroundPathStart
    {
        static bool Prefix(MaintainHoldGroundAiReaction __instance, ref bool __result)
        {
            if (!HoldGround.On || !HoldGround.IsSettlers(__instance)) return true;
            try
            {
                var ai = HoldGround.ReactionAgent(__instance);
                var human = ai.AgentOwner as HumanoidInstance;
                if (human == null) return true;
                __result = human.HasActivePath && human.PathDriver.FinalDestination != ai.GetState<Vec3Int>(CombatAiState.HoldGroundGridPosition);
                return false;
            }
            catch (Exception e) { HoldGround.Fail(e); return true; }
        }
    }

    // The attack goal asks this before it walks to a target.
    [HarmonyPatch(typeof(AttackBaseGoal), "IsPathHoldGroundValid")]
    internal static class Patch_HoldGroundAttackPath
    {
        static bool Prefix(Path path, Vec3Int holdGroundOrigin, float maxDistanceFromOrigin, ref bool __result)
        {
            if (!HoldGround.On || maxDistanceFromOrigin != HoldGround.Mark) return true;
            __result = true;
            if (path == null || path.NodePath == null) return false;
            foreach (MapNode node in path.NodePath)
                if (node.Position != holdGroundOrigin) { __result = false; break; }
            return false;
        }
    }

    [HarmonyPatch(typeof(HoldGroundCombatSensor), "OnEnable")]
    internal static class Patch_HoldGroundPost
    {
        static void Postfix(HoldGroundCombatSensor __instance, HumanoidInstance ___human)
        {
            if (!HoldGround.On || ___human == null || ___human.HasDisposed || ___human.HasDied) return;
            try { HoldGround.FixPost(HoldGround.SensorAgent(__instance), ___human); }
            catch (Exception e) { HoldGround.Fail(e); }
        }
    }
}
