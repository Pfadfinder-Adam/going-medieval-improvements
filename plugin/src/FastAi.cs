// Fast AI (0.7.0): remove the frame/thread pause between tasks. Who: config [FastAi] Scope (default All: settlers, animals, enemies, NPCs).
// Measured with 0.6.0 trace: ~0.2 s REAL per task switch and ~0.03 s per action switch, at every game speed.
// G1 SameFrameActions: Goal.Tick runs setup / next-action / instant actions in the same frame (loop, cap MaxSteps).
// G2 SameFrameGoals:   Agent.Tick is re-run in the same frame while the agent only changes goal state
//                      (goal ended -> clear -> pick next -> init -> start), cap MaxSteps.
//    InlineInit:       goal init steps that the game sends to a worker thread run inline on the main thread
//                      (no wait for the next frame for the result).
// G3 FailMemory:       a goal whose init just failed is skipped for FailMemorySeconds game seconds for that settler.
// G4 ScaleDelay:       pause after a goal end (0.01 s / 0.5 s REAL) -> 0 after success, 0.5 GAME s after a failure.
// Every switch is in the config section [FastAi].
using System;
using System.Collections.Generic;
using HarmonyLib;
using NSMedieval.Goap;
using UnityEngine;

namespace GmTweaks
{
    internal static class FastAi
    {
        internal static readonly AccessTools.FieldRef<Agent, float> DelayRef = AccessTools.FieldRefAccess<Agent, float>("delayNextTick");
        internal static readonly AccessTools.FieldRef<Agent, Goal> CurrentGoalRef = AccessTools.FieldRefAccess<Agent, Goal>("currentGoal");
        internal static readonly AccessTools.FieldRef<Agent, AgentGoalInitializer> InitRef = AccessTools.FieldRefAccess<Agent, AgentGoalInitializer>("goalInitializer");
        internal static readonly AccessTools.FieldRef<Goal, bool> ShouldStartRef = AccessTools.FieldRefAccess<Goal, bool>("shouldStartNextAction");
        internal static readonly AccessTools.FieldRef<Goal, List<GoapAction>> ActionsRef = AccessTools.FieldRefAccess<Goal, List<GoapAction>>("actions");
        internal static readonly AccessTools.FieldRef<GoalScheduler, List<GoalPriorityData>> StartableRef = AccessTools.FieldRefAccess<GoalScheduler, List<GoalPriorityData>>("startableGoals");
        internal static readonly System.Reflection.MethodInfo GoalTick = AccessTools.Method(typeof(Goal), "Tick");
        internal static readonly System.Reflection.MethodInfo ExecStep = AccessTools.Method(typeof(ThreadSequenceExecutor), "ExecuteSequenceStep");
        internal static readonly System.Reflection.MethodInfo JobCompleted = AccessTools.Method(typeof(ThreadSequenceExecutor), "JobCompleted");
        internal static readonly System.Reflection.MethodInfo HasNext = AccessTools.Method(typeof(ThreadSequenceJob), "HasNextStep");
        internal static readonly System.Reflection.MethodInfo GetNext = AccessTools.Method(typeof(ThreadSequenceJob), "GetNextStep");
        internal static readonly System.Reflection.PropertyInfo GoalToStartProp = AccessTools.Property(typeof(AgentGoalInitializer), "GoalToStart");

        // goal instance (one per settler) -> game time until it may be tried again
        internal static readonly Dictionary<Goal, float> FailedUntil = new Dictionary<Goal, float>();

        private static readonly System.Reflection.MethodInfo UpdatePrio = AccessTools.Method(typeof(GoalScheduler), "UpdatePriorities");

        // The game updates goal priorities one frame (or more) later (UpdatePrioritiesDelayed). Picking the next goal in the
        // same frame would use old priorities: e.g. prayer ends at faith 99, but FaithGoal is still first -> pray again (bug 0.7.0 first build).
        // So bring priorities up to date right now before a same-frame pick.
        internal static void FreshPriorities(Agent a)
        {
            try { var gs = a.GoalScheduler; if (gs != null) UpdatePrio.Invoke(gs, null); }
            catch (Exception e) { Plugin.Log.LogWarning("FastAi priorities: " + e.Message); }
        }

        internal static int InitCount; // goal init starts, so a failed init counts as progress

        internal static bool IsSettler(Agent a)
        {
            // Scope: Settlers | SettlersAnimals | All (all = also enemies, raiders, traders, NPCs, prisoners)
            if (a == null) return false;
            if (a is BaseWorkerMercenaryGoapAgent) return true;
            string sc = Plugin.Scope.Value;
            if (sc == "All") return true;
            return sc == "SettlersAnimals" && a is AnimalGoapAgent;
        }

        internal static bool IdleState(Agent a)
        {
            // true if Agent.Tick would only change goal state (no time-based work) on its next call
            if (DelayRef(a) > 0f || a.IsGoalPreparing) return false;
            var init = InitRef(a);
            if (init != null && GoalToStartProp.GetValue(init) != null) return true;
            var g = CurrentGoalRef(a);
            return g == null || g.State != GoalState.Running;
        }
    }

    // ---------------- G1: actions in the same frame ----------------
    [HarmonyPatch(typeof(Goal), "Tick")]
    internal static class Patch_Goal_Tick
    {
        [ThreadStatic] private static bool busy;

        static void Postfix(Goal __instance)
        {
            if (busy || !Plugin.SameFrameActions.Value || !FastAi.IsSettler(__instance.Agent)) return;
            busy = true;
            try
            {
                for (int i = 0; i < Plugin.MaxSteps.Value; i++)
                {
                    if (__instance.State != GoalState.Running) break;
                    var acts = FastAi.ActionsRef(__instance);
                    bool more = acts.Count == 0 || FastAi.ShouldStartRef(__instance) || __instance.CurrentAction == null;
                    if (!more) break;
                    FastAi.GoalTick.Invoke(__instance, new object[] { 0f });
                }
            }
            catch (Exception e) { Plugin.Log.LogError("FastAi G1: " + e); Plugin.SameFrameActions.Value = false; }
            finally { busy = false; }
        }
    }

    // ---------------- G2: next goal in the same frame ----------------
    [HarmonyPatch(typeof(Agent), nameof(Agent.Tick))]
    internal static class Patch_Agent_Tick
    {
        [ThreadStatic] private static bool busy;

        static void Postfix(Agent __instance, float deltaTime)
        {
            if (busy || !Plugin.SameFrameGoals.Value || deltaTime <= 0.001f || !FastAi.IsSettler(__instance)) return;
            busy = true;
            try
            {
                for (int i = 0; i < Plugin.MaxSteps.Value; i++)
                {
                    if (__instance.HasDisposed || !FastAi.IdleState(__instance)) break;
                    var sig = Sig(__instance);
                    FastAi.FreshPriorities(__instance);
                    __instance.Tick(deltaTime);
                    if (__instance.HasDisposed || Sig(__instance) == sig) break; // nothing changed (e.g. no startable goal)
                }
            }
            catch (Exception e) { Plugin.Log.LogError("FastAi G2: " + e); Plugin.SameFrameGoals.Value = false; }
            finally { busy = false; }
        }

        static string Sig(Agent a)
        {
            var g = FastAi.CurrentGoalRef(a);
            var init = FastAi.InitRef(a);
            var gs = init == null ? null : FastAi.GoalToStartProp.GetValue(init);
            return (g == null ? "-" : g.GetHashCode() + ":" + g.State) + "|" + (gs == null ? "-" : gs.GetHashCode().ToString())
                + "|" + a.IsGoalPreparing + "|" + (init?.PreparingGoal?.GetHashCode() ?? 0) + "|" + FastAi.InitCount;
        }
    }

    // ---------------- G2b: goal init inline instead of worker thread ----------------
    [HarmonyPatch(typeof(ThreadSequenceExecutor), "ExecuteSequenceStep")]
    internal static class Patch_ExecuteSequenceStep
    {
        static bool Prefix(ThreadSequenceExecutor __instance, ThreadSequenceJob job, ThreadSequenceStep step)
        {
            if (!Plugin.InlineInit.Value || step.OnThread == null) return true;
            var gj = job as ThreadSequenceGoalJob;
            if (gj == null || gj.Goal == null || !FastAi.IsSettler(gj.Goal.Agent)) return true;
            try
            {
                if (step.OnStart != null && !step.OnStart()) { Done(__instance, ThreadSequenceJobCompleteStatus.Fail, job); return false; }
                bool ok;
                try { ok = step.OnThread(); }
                catch (Exception e) { Plugin.Log.LogWarning("FastAi inline init " + gj.Goal.Id + ": " + e.Message); ok = false; }
                if (!ok) Done(__instance, ThreadSequenceJobCompleteStatus.Fail, job);
                else if (step.OnFinish != null && !step.OnFinish()) Done(__instance, ThreadSequenceJobCompleteStatus.Fail, job);
                else if ((bool)FastAi.HasNext.Invoke(job, null)) FastAi.ExecStep.Invoke(__instance, new object[] { job, FastAi.GetNext.Invoke(job, null) });
                else Done(__instance, ThreadSequenceJobCompleteStatus.Success, job);
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("FastAi inline: " + e);
                Plugin.InlineInit.Value = false;
                Done(__instance, ThreadSequenceJobCompleteStatus.Fail, job);
            }
            return false;
        }

        static void Done(ThreadSequenceExecutor ex, ThreadSequenceJobCompleteStatus s, ThreadSequenceJob job)
        {
            FastAi.JobCompleted.Invoke(ex, new object[] { s, job });
        }
    }

    [HarmonyPatch(typeof(Agent), "StartGoalInitSequence")]
    internal static class Patch_InitCount
    {
        static void Prefix() { FastAi.InitCount++; }
    }

    // ---------------- G3: skip goals that just failed init ----------------
    [HarmonyPatch(typeof(Agent), "GoalInitSequenceFailed")]
    internal static class Patch_FailMemory_Record
    {
        static void Postfix(Agent __instance, ThreadSequenceJobCompleteStatus status, Goal goal)
        {
            if (goal == null || status != ThreadSequenceJobCompleteStatus.Fail || Plugin.FailMemorySeconds.Value <= 0f || !FastAi.IsSettler(__instance)) return;
            FastAi.FailedUntil[goal] = Time.time + Plugin.FailMemorySeconds.Value;
        }
    }

    [HarmonyPatch(typeof(GoalScheduler), nameof(GoalScheduler.GatherStartableGoals))]
    internal static class Patch_FailMemory_Filter
    {
        static void Postfix(GoalScheduler __instance)
        {
            if (FastAi.FailedUntil.Count == 0) return;
            var list = FastAi.StartableRef(__instance);
            if (list == null) return;
            float now = Time.time;
            for (int i = list.Count - 1; i >= 0; i--)
            {
                var g = list[i]?.Goal;
                if (g == null) continue;
                if (FastAi.FailedUntil.TryGetValue(g, out float until))
                {
                    if (until > now) list.RemoveAt(i);
                    else FastAi.FailedUntil.Remove(g);
                }
            }
            if (FastAi.FailedUntil.Count > 2000) FastAi.FailedUntil.Clear();
        }
    }

    // ---------------- G4: pause after goal end follows game speed ----------------
    [HarmonyPatch(typeof(Agent), "OnGoalEnded")]
    internal static class Patch_ScaleDelay
    {
        static void Postfix(Agent __instance, GoalCondition condition)
        {
            if (!Plugin.ScaleDelay.Value || !FastAi.IsSettler(__instance)) return;
            FastAi.FreshPriorities(__instance);
            float ts = Mathf.Max(1f, Time.timeScale);
            FastAi.DelayRef(__instance) = condition == GoalCondition.Succeeded ? 0f : 0.5f / ts;
        }
    }
}
