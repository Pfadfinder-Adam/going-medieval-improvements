// Frame profile (0.7.0, Adam 2026-12-21): which part of the game makes a frame long.
// When cfg [Debug] ProfileUpdates is on, every non-generic Update/LateUpdate/FixedUpdate of the game's own MonoBehaviours
// (Assembly-CSharp) gets a timer. FreezeWatch writes the 5 slowest of a frozen frame into the log.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace GmTweaks
{
    internal static class FrameProfile
    {
        static readonly Dictionary<MethodBase, int> idx = new Dictionary<MethodBase, int>();
        static string[] names = new string[0];
        static double[] ms = new double[0];
        static int[] calls = new int[0];

        internal static void Install(Harmony h)
        {
            var asm = typeof(NSMedieval.Village.Map.Pathfinding.PathProcessorManager).Assembly;
            var list = new List<MethodInfo>();
            foreach (var t in SafeTypes(asm))
            {
                if (t == null || t.IsGenericTypeDefinition || t.ContainsGenericParameters || t.IsAbstract) continue;
                if (!typeof(MonoBehaviour).IsAssignableFrom(t)) continue;
                foreach (var n in new[] { "Update", "LateUpdate", "FixedUpdate" })
                {
                    var m = t.GetMethod(n, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null);
                    if (m == null || m.IsAbstract || m.IsGenericMethod || m.GetMethodBody() == null) continue;
                    list.Add(m);
                }
            }
            names = new string[list.Count]; ms = new double[list.Count]; calls = new int[list.Count];
            var pre = new HarmonyMethod(typeof(FrameProfile).GetMethod(nameof(Pre), BindingFlags.Static | BindingFlags.NonPublic)) { priority = Priority.First };
            var post = new HarmonyMethod(typeof(FrameProfile).GetMethod(nameof(Post), BindingFlags.Static | BindingFlags.NonPublic)) { priority = Priority.Last };
            int ok = 0;
            for (int i = 0; i < list.Count; i++)
            {
                names[i] = list[i].DeclaringType.Name + "." + list[i].Name;
                idx[list[i]] = i;
                try { h.Patch(list[i], pre, post); ok++; } catch (Exception e) { Plugin.Log.LogWarning("FrameProfile skip " + names[i] + ": " + e.Message); }
            }
            Plugin.Log.LogInfo("FrameProfile: timing " + ok + " update methods");
        }

        static IEnumerable<Type> SafeTypes(Assembly a)
        {
            try { return a.GetTypes(); } catch (ReflectionTypeLoadException e) { return e.Types.Where(x => x != null); }
        }

        static void Pre(out long __state) { __state = Stopwatch.GetTimestamp(); }

        static void Post(MethodBase __originalMethod, long __state)
        {
            int i;
            if (__originalMethod == null || !idx.TryGetValue(__originalMethod, out i)) return;
            ms[i] += (Stopwatch.GetTimestamp() - __state) * 1000.0 / Stopwatch.Frequency;
            calls[i]++;
        }

        internal static string Top(int n)
        {
            if (ms.Length == 0) return "";
            var order = Enumerable.Range(0, ms.Length).Where(i => ms[i] > 1).OrderByDescending(i => ms[i]).Take(n);
            return string.Join(", ", order.Select(i => names[i] + " " + ms[i].ToString("F0") + "ms x" + calls[i]).ToArray());
        }

        internal static void Reset()
        {
            if (ms.Length == 0) return;
            Array.Clear(ms, 0, ms.Length); Array.Clear(calls, 0, calls.Length);
        }
    }
}
