// Freeze watch (0.7.0, Adam 2026-12-21): finds the cause of freezes after loading a save.
// Every frame longer than cfg [Debug] FreezeMs (default 250) writes one log line: game time, frame length,
// GC collections in that frame, managed memory, path results dispatched this frame and time spent dispatching them,
// and the path queue length. Plus one summary line every 60 s of real time.
using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using HarmonyLib;
using NSMedieval.Village.Map.Pathfinding;
using UnityEngine;

namespace GmTweaks
{
    internal class FreezeWatch : MonoBehaviour
    {
        internal static double PathMs; internal static int PathDone; // filled by the patch below, reset every frame
        int gc0; float lastSummary; int frames, slow; float worst;

        internal static void Start()
        {
            var go = new GameObject("GmtFreezeWatch");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.hideFlags = HideFlags.HideAndDontSave;
            go.AddComponent<FreezeWatch>();
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            int g = GC.CollectionCount(0);
            frames++;
            if (dt * 1000f >= Plugin.FreezeMs.Value)
            {
                slow++; if (dt > worst) worst = dt;
                Plugin.Log.LogInfo(string.Format("FREEZE real {0:F1}s frame {1:F0} ms | gc +{2} mem {3} MB | paths dispatched {4} in {5:F0} ms | queue {6} | speed {7}",
                    Time.realtimeSinceStartup, dt * 1000f, g - gc0, GC.GetTotalMemory(false) / 1048576, PathDone, PathMs, Patch_FreezeWatch_Paths.QueueLen(), Time.timeScale));
                string top = FrameProfile.Top(5); if (top.Length > 0) Plugin.Log.LogInfo("  slowest: " + top);
            }
            gc0 = g; PathMs = 0; PathDone = 0; FrameProfile.Reset();
            if (Time.realtimeSinceStartup - lastSummary > 60f)
            {
                if (frames > 0) Plugin.Log.LogInfo("FreezeWatch: " + frames + " frames, " + slow + " slow, worst " + (worst * 1000f).ToString("F0") + " ms, gc total " + g + ", mem " + GC.GetTotalMemory(false) / 1048576 + " MB");
                lastSummary = Time.realtimeSinceStartup; frames = 0; slow = 0; worst = 0;
            }
        }
    }

    [HarmonyPatch(typeof(PathProcessorManager), "Update")]
    internal static class Patch_FreezeWatch_Paths
    {
        static readonly AccessTools.FieldRef<PathProcessorManager, ConcurrentQueue<PathProcessingTask>> Done = AccessTools.FieldRefAccess<PathProcessorManager, ConcurrentQueue<PathProcessingTask>>("completedTasks");
        static readonly AccessTools.FieldRef<PathProcessorManager, ConcurrentQueue<PathProcessingTask>> Todo = AccessTools.FieldRefAccess<PathProcessorManager, ConcurrentQueue<PathProcessingTask>>("processQueue");
        static PathProcessorManager last;
        internal static int QueueLen() { try { return last == null ? -1 : Todo(last).Count; } catch { return -1; } }

        [HarmonyPriority(Priority.First)]
        static void Prefix(PathProcessorManager __instance, out long __state)
        {
            last = __instance;
            try { FreezeWatch.PathDone += Done(__instance).Count; } catch { }
            __state = Stopwatch.GetTimestamp();
        }

        [HarmonyPriority(Priority.Last)]
        static void Postfix(long __state)
        {
            FreezeWatch.PathMs += (Stopwatch.GetTimestamp() - __state) * 1000.0 / Stopwatch.Frequency;
        }
    }
}
