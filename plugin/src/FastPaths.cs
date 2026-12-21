// Fast paths (0.7.0). The game finds paths on 4 threads that share one queue for ALL creatures (settlers, animals, enemies).
// Each thread takes ONE path, then sleeps (WaitHandle.WaitOne(1) = 1 ms or more, on Windows often ~15 ms) before the next.
// With many animals the queue backs up, and a settler who got a new task stands still until its path comes out.
// Fix (cfg [FastAi] FastPaths): each thread empties the queue before it sleeps. Same work, same order, no sleep between paths.
// Trace: event PATH in gm_goal_trace.csv, detail = real ms from path request to path ready (settler/animal by Scope).
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using HarmonyLib;
using NSMedieval.Goap;
using NSMedieval.Village.Map.Pathfinding;
using UnityEngine;

namespace GmTweaks
{
    [HarmonyPatch(typeof(PathProcessorManager), "ThreadLoop")]
    internal static class Patch_FastPaths_Loop
    {
        static readonly AccessTools.FieldRef<PathProcessorManager, ConcurrentQueue<PathProcessingTask>> QueueRef =
            AccessTools.FieldRefAccess<PathProcessorManager, ConcurrentQueue<PathProcessingTask>>("processQueue");
        static readonly AccessTools.FieldRef<PathProcessorManager, ConcurrentQueue<PathProcessingTask>> DoneRef =
            AccessTools.FieldRefAccess<PathProcessorManager, ConcurrentQueue<PathProcessingTask>>("completedTasks");
        static readonly System.Reflection.MethodInfo SetState = AccessTools.PropertySetter(typeof(PathProcessingTask), "State");
        static readonly System.Reflection.MethodInfo ResetProc = AccessTools.Method(typeof(PathProcessor), "Reset");

        static bool Prefix(PathProcessorManager __instance, PathProcessor processor)
        {
            if (!Plugin.FastPaths.Value) return true;
            var queue = QueueRef(__instance);
            var done = DoneRef(__instance);
            try
            {
                CancellationToken token = WorkerThreadVariables.CancellationToken;
                while (!token.IsCancellationRequested && !token.WaitHandle.WaitOne(1))
                {
                    PathProcessingTask t;
                    while (!token.IsCancellationRequested && queue.TryDequeue(out t)) // empty the queue, then sleep
                    {
                        if (t.IsAbort) { Set(t, PathProcessingTaskState.Aborted); done.Enqueue(t); continue; }
                        try
                        {
                            Set(t, PathProcessingTaskState.Processing);
                            t.OnInit?.Invoke(t);
                            processor.ProcessPath(t.Path);
                            switch (t.Path.State)
                            {
                                case PathState.Calculated: Set(t, PathProcessingTaskState.Completed); break;
                                case PathState.Abort: Set(t, PathProcessingTaskState.Aborted); break;
                                default: Set(t, PathProcessingTaskState.Failed); break;
                            }
                            done.Enqueue(t);
                        }
                        catch (Exception ex)
                        {
                            Set(t, PathProcessingTaskState.Error);
                            done.Enqueue(t);
                            try { ResetProc.Invoke(processor, null); } catch { }
                            Plugin.Log.LogError("FastPaths: path error " + ex);
                        }
                    }
                }
            }
            catch (ThreadAbortException) { }
            return false;
        }

        static void Set(PathProcessingTask t, PathProcessingTaskState s) { SetState.Invoke(t, new object[] { s }); }
    }

    // More path threads (cfg [FastAi] PathThreads, game = 4). Same code per thread, each with its own PathProcessor.
    [HarmonyPatch(typeof(PathProcessorManager), "InitProcessorThread")]
    internal static class Patch_FastPaths_Threads
    {
        static readonly AccessTools.FieldRef<PathProcessorManager, Thread[]> ThreadsRef =
            AccessTools.FieldRefAccess<PathProcessorManager, Thread[]>("processingThreads");
        static readonly AccessTools.FieldRef<PathProcessorManager, PathProcessor[]> ProcsRef =
            AccessTools.FieldRefAccess<PathProcessorManager, PathProcessor[]>("pathProcessorsByThread");
        static readonly System.Reflection.MethodInfo Loop = AccessTools.Method(typeof(PathProcessorManager), "ThreadLoop");

        static bool Prefix(PathProcessorManager __instance)
        {
            int n = Mathf.Clamp(Plugin.PathThreads.Value, 1, 16);
            if (n == 4) return true;
            var threads = new Thread[n];
            var procs = new PathProcessor[n];
            ThreadsRef(__instance) = threads;
            ProcsRef(__instance) = procs;
            for (int i = 0; i < n; i++)
            {
                var proc = new PathProcessor();
                procs[i] = proc;
                var th = new Thread(() => Loop.Invoke(__instance, new object[] { proc }));
                th.Name = "PathProcessor - GmTweaks [" + i + "]";
                th.IsBackground = true;
                threads[i] = th;
                th.Start();
            }
            Plugin.Log.LogInfo("FastPaths: " + n + " path threads");
            return false;
        }
    }

    // ---- trace: how long a path waited ----
    [HarmonyPatch(typeof(PathfinderAgentDriver), nameof(PathfinderAgentDriver.ExecutePath))]
    internal static class Patch_PathTrace_Start
    {
        internal static readonly Dictionary<PathfinderAgentDriver, float> Started = new Dictionary<PathfinderAgentDriver, float>();
        static void Prefix(PathfinderAgentDriver __instance, PathfinderDriverExecCfg execConfig)
        {
            if (!GoalTrace.On || execConfig.Path == null || execConfig.Path.State != PathState.Constructed) return;
            Started[__instance] = Time.realtimeSinceStartup;
        }
    }

    [HarmonyPatch(typeof(PathfinderAgentDriver), "OnPathProcessingCompleted")]
    internal static class Patch_PathTrace_Done
    {
        static void Prefix(PathfinderAgentDriver __instance, PathProcessingTask task)
        {
            if (!GoalTrace.On) return;
            float t0;
            if (!Patch_PathTrace_Start.Started.TryGetValue(__instance, out t0)) return;
            Patch_PathTrace_Start.Started.Remove(__instance);
            try
            {
                var c = __instance.Agent as NSMedieval.State.CreatureBase;
                var a = c?.GetGoapAgent();
                if (a == null) return;
                GoalTrace.Write(a, "PATH", a.CurrentGoalName, ((Time.realtimeSinceStartup - t0) * 1000f).ToString("F0", System.Globalization.CultureInfo.InvariantCulture) + "ms/" + task.State);
            }
            catch { }
        }
    }
}
