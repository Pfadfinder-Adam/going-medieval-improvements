// Goal trace (diagnostic, 0.6.0): writes one CSV line per settler AI event to BepInEx/gm_goal_trace.csv.
// Purpose: measure the pause between tasks. Columns:
// real_s (realtimeSinceStartup), game_s (Time.time, scaled), speed (timeScale), agent, event, goal, detail, x, y, z
// Events: END (goal ended, detail = condition/last action), INIT (init sequence started), INITFAIL (init failed),
// START (goal started), ACT (action started), ACTDONE (action completed, detail = status),
// NOGOAL (settler has no startable goal; once per idle streak), DELAY (DelayNextTick > 0.05 s, detail = value).
// Same agents as FastAi Scope; agent id prefix S settler, A animal, N other (enemy, NPC). Turn off: config [Diag] TraceGoals = false.
using System;
using System.Globalization;
using System.IO;
using System.Text;
using HarmonyLib;
using NSMedieval.Goap;
using UnityEngine;

namespace GmTweaks
{
    internal static class GoalTrace
    {
        private static StreamWriter writer;
        private static readonly StringBuilder sb = new StringBuilder(256);
        private static float lastFlush;

        internal static bool On => Plugin.TraceGoals != null && Plugin.TraceGoals.Value;

        internal static void Write(Agent agent, string ev, string goal, string detail)
        {
            if (!On || agent == null || !FastAi.IsSettler(agent)) return;
            try
            {
                if (writer == null)
                {
                    string path = Path.Combine(BepInEx.Paths.BepInExRootPath, "gm_goal_trace.csv");
                    writer = new StreamWriter(path, false, Encoding.UTF8);
                    writer.WriteLine("real_s;game_s;speed;agent;event;goal;detail;x;y;z");
                    Plugin.Log.LogInfo("Goal trace -> " + path);
                }
                Vector3 p = Vector3.zero;
                try { var t = agent.AgentOwner?.GetTransform(); if (t != null) p = t.position; } catch { }
                var ci = CultureInfo.InvariantCulture;
                sb.Length = 0;
                sb.Append(Time.realtimeSinceStartup.ToString("F3", ci)).Append(';')
                  .Append(Time.time.ToString("F3", ci)).Append(';')
                  .Append(Time.timeScale.ToString("F2", ci)).Append(';')
                  .Append(agent is BaseWorkerMercenaryGoapAgent ? "S" : agent is AnimalGoapAgent ? "A" : "N").Append(agent.AgentOwner != null ? agent.AgentOwner.UniqueId.ToString(ci) : "?").Append(';')
                  .Append(ev).Append(';').Append(goal ?? "").Append(';').Append(detail ?? "").Append(';')
                  .Append(p.x.ToString("F1", ci)).Append(';').Append(p.y.ToString("F1", ci)).Append(';').Append(p.z.ToString("F1", ci));
                writer.WriteLine(sb.ToString());
                if (Time.realtimeSinceStartup - lastFlush > 2f) { writer.Flush(); lastFlush = Time.realtimeSinceStartup; }
            }
            catch (Exception e) { Plugin.Log.LogError("Goal trace: " + e.Message); Plugin.TraceGoals.Value = false; }
        }

        internal static void Close()
        {
            try { writer?.Flush(); writer?.Dispose(); } catch { }
            writer = null;
        }
    }

    [HarmonyPatch(typeof(Agent), "OnGoalEnded")]
    internal static class Patch_Agent_OnGoalEnded
    {
        static void Prefix(Agent __instance, Goal goal, GoalCondition condition)
        {
            if (!GoalTrace.On) return;
            string act = null;
            try { act = goal?.CurrentAction?.Id; } catch { }
            GoalTrace.Write(__instance, "END", goal?.Id, condition + "/" + act);
        }
    }

    [HarmonyPatch(typeof(Agent), "StartGoalInitSequence")]
    internal static class Patch_Agent_StartGoalInitSequence
    {
        static void Prefix(Agent __instance, Goal goalToStart)
        {
            if (GoalTrace.On) GoalTrace.Write(__instance, "INIT", goalToStart?.Id, null);
        }
    }

    [HarmonyPatch(typeof(Agent), "GoalInitSequenceFailed")]
    internal static class Patch_Agent_GoalInitSequenceFailed
    {
        static void Prefix(Agent __instance, ThreadSequenceJobCompleteStatus status, Goal goal)
        {
            if (GoalTrace.On) GoalTrace.Write(__instance, "INITFAIL", goal?.Id, status.ToString());
        }
    }

    [HarmonyPatch(typeof(Agent), "StartNextGoal")]
    internal static class Patch_Agent_StartNextGoal
    {
        static void Postfix(Agent __instance)
        {
            if (GoalTrace.On) GoalTrace.Write(__instance, "START", __instance.GetCurrentGoal()?.Id, null);
        }
    }

    [HarmonyPatch(typeof(Agent), nameof(Agent.Tick))]
    internal static class Patch_Trace_Idle
    {
        internal static readonly System.Collections.Generic.HashSet<Agent> Idle = new System.Collections.Generic.HashSet<Agent>();

        static void Postfix(Agent __instance)
        {
            if (!GoalTrace.On || !FastAi.IsSettler(__instance)) return;
            bool idle = FastAi.CurrentGoalRef(__instance) == null && !__instance.IsGoalPreparing && FastAi.DelayRef(__instance) <= 0f
                        && FastAi.GoalToStartProp.GetValue(FastAi.InitRef(__instance)) == null;
            if (idle) { if (Idle.Add(__instance)) GoalTrace.Write(__instance, "NOGOAL", null, null); }
            else Idle.Remove(__instance);
        }
    }

    [HarmonyPatch(typeof(Agent), nameof(Agent.DelayNextTick))]
    internal static class Patch_Trace_Delay
    {
        static void Prefix(Agent __instance, float time)
        {
            if (GoalTrace.On && time > 0.05f) GoalTrace.Write(__instance, "DELAY", __instance.GetCurrentGoal()?.Id, time.ToString("F2", System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    [HarmonyPatch(typeof(GoapAction), "Init")]
    internal static class Patch_GoapAction_Init
    {
        static void Prefix(GoapAction __instance)
        {
            if (GoalTrace.On && Plugin.TraceActions.Value) GoalTrace.Write(__instance.Goal?.Agent, "ACT", __instance.Goal?.Id, __instance.Id);
        }
    }

    [HarmonyPatch(typeof(GoapAction), "Complete")]
    internal static class Patch_GoapAction_Complete
    {
        static void Prefix(GoapAction __instance, ActionCompletionStatus status)
        {
            if (GoalTrace.On && Plugin.TraceActions.Value) GoalTrace.Write(__instance.Goal?.Agent, "ACTDONE", __instance.Goal?.Id, __instance.Id + "/" + status);
        }
    }
}
