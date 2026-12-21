// Path helpers (0.7.0, Adam 2026-12-21 "все 4 пункта"), only for point-to-point paths (P2PPath: GoToTarget and most walking).
// 1) Path cache (cfg [FastAi] PathCache): same start cell + same end cell + same traversal rules -> reuse a recent path,
//    after a check that every step is still a connection and still walkable. Entries live PathCacheSeconds (real).
// 2) Region corridor (cfg [FastAi] PathCorridor): the map is cut into regions. First find the region route (cheap A* on
//    regions), then let the cell A* open only cells in those regions and their neighbour regions. If that finds nothing
//    (door closed for this creature, etc.) the normal full search runs. Stats in the log every 60 s.
using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using NSMedieval.Utils.Pool.Janitors;
using NSMedieval.Village.Map;
using NSMedieval.Village.Map.Pathfinding;
using UnityEngine;
using NSMedieval;

namespace GmTweaks
{
    internal static class PathHelpers
    {
        // ---- stats ----
        internal static int cacheHit, cacheMiss, cacheBad, corrUsed, corrFallback, corrSkip;
        static float lastStat;
        internal static void Stats()
        {
            if (Time.realtimeSinceStartup - lastStat < 60f) return;
            lastStat = Time.realtimeSinceStartup;
            Plugin.Log.LogInfo("PathHelpers: cache hit " + cacheHit + " miss " + cacheMiss + " stale " + cacheBad
                + " | corridor used " + corrUsed + " fallback " + corrFallback + " skipped " + corrSkip);
        }

        // ---- cache ----
        struct Key : IEquatable<Key>
        {
            public int s, e; public object tp;
            public bool Equals(Key o) { return s == o.s && e == o.e && ReferenceEquals(tp, o.tp); }
            public override bool Equals(object o) { return o is Key k && Equals(k); }
            public override int GetHashCode() { return (s * 397) ^ e ^ (tp != null ? System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(tp) : 0); }
        }
        class Entry { public MapNode[] nodes; public float time; }
        static readonly Dictionary<Key, Entry> cache = new Dictionary<Key, Entry>();
        static readonly object cacheLock = new object();

        internal static MapNode[] Get(int s, int e, object tp)
        {
            lock (cacheLock)
            {
                Entry en;
                if (!cache.TryGetValue(new Key { s = s, e = e, tp = tp }, out en)) return null;
                if (NowReal() - en.time > Plugin.PathCacheSeconds.Value) { cache.Remove(new Key { s = s, e = e, tp = tp }); return null; }
                return en.nodes;
            }
        }

        internal static void Put(int s, int e, object tp, List<MapNode> path)
        {
            if (path == null || path.Count < 2) return;
            lock (cacheLock)
            {
                if (cache.Count > 4096) cache.Clear();
                cache[new Key { s = s, e = e, tp = tp }] = new Entry { nodes = path.ToArray(), time = NowReal() };
            }
        }

        internal static void Drop(int s, int e, object tp) { lock (cacheLock) cache.Remove(new Key { s = s, e = e, tp = tp }); }

        // realtimeSinceStartup is main-thread only in Unity; keep our own clock for path threads
        static readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
        internal static float NowReal() { return (float)clock.Elapsed.TotalSeconds; }

        // every step must still be a real connection and walkable under the same rules
        internal static bool StillValid(MapNode[] nodes, PathTraversalProvider tp)
        {
            for (int i = nodes.Length - 1; i > 0; i--) // stored target-first, so walk from start (end of array)
            {
                MapNode from = nodes[i], to = nodes[i - 1];
                if (from == null || to == null || !tp.CanTraverse(to, from)) return false;
                bool linked = false;
                using (PooledList<MapNode> c = from.GetConnections())
                    foreach (var n in c) if (n == to) { linked = true; break; }
                if (!linked) return false;
            }
            return true;
        }

        // ---- corridor ----
        [ThreadStatic] internal static HashSet<int> corridor;
        [ThreadStatic] static RegionPathProcessor regionProc;

        internal static bool BuildCorridor(MapNode a, MapNode b)
        {
            corridor = null;
            Region ra = a.Region, rb = b.Region;
            if (ra == null || rb == null || ra == rb) { corrSkip++; return false; }
            if (regionProc == null) regionProc = new RegionPathProcessor();
            PooledList<Region> route;
            if (!regionProc.TryFindPath(ra, rb, out route)) { corrSkip++; return false; }
            using (route)
            {
                if (route.Count < 3) { corrSkip++; return false; }
                var set = new HashSet<int>();
                foreach (var r in route)
                {
                    if (r == null) continue;
                    set.Add(r.UniqueId);
                    foreach (var n in r.Connections) if (n != null) set.Add(n.UniqueId);
                }
                corridor = set;
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(P2PPath), "CalculatePath")]
    internal static class Patch_PathHelpers_P2P
    {
        static readonly AccessTools.FieldRef<Path, List<MapNode>> NodePathRef = AccessTools.FieldRefAccess<Path, List<MapNode>>("nodePath");
        [ThreadStatic] static bool hadCorridor;

        static bool Prefix(P2PPath __instance, ref bool __result)
        {
            hadCorridor = false;
            PathHelpers.corridor = null;
            try
            {
                var map = __instance.Map;
                if (map == null) return true;
                Vec3Int s0 = __instance.Start, e0 = __instance.End;
                MapNode a = map.GetNode(s0), b = map.GetNode(in e0);
                if (a == null || b == null) return true;
                var tp = __instance.TraversalProvider;
                if (Plugin.PathCache.Value)
                {
                    var hit = PathHelpers.Get(a.Index, b.Index, tp);
                    if (hit != null)
                    {
                        if (PathHelpers.StillValid(hit, tp))
                        {
                            var list = NodePathRef(__instance);
                            if (list == null) { list = NSMedieval.Utils.Pool.ListPool<MapNode>.Get(); NodePathRef(__instance) = list; }
                            list.Clear();
                            list.AddRange(hit);
                            PathHelpers.cacheHit++;
                            __result = true;
                            return false;
                        }
                        PathHelpers.cacheBad++;
                        PathHelpers.Drop(a.Index, b.Index, tp);
                    }
                    else PathHelpers.cacheMiss++;
                }
                if (Plugin.PathCorridor.Value && PathHelpers.BuildCorridor(a, b)) { hadCorridor = true; PathHelpers.corrUsed++; }
            }
            catch (Exception ex) { PathHelpers.corridor = null; Plugin.Log.LogWarning("PathHelpers prefix: " + ex.Message); }
            return true;
        }

        static void Postfix(P2PPath __instance, bool __result)
        {
            PathHelpers.corridor = null;
            if (!__result || !Plugin.PathCache.Value) return;
            try
            {
                var map = __instance.Map;
                Vec3Int s0 = __instance.Start, e0 = __instance.End;
                MapNode a = map?.GetNode(s0), b = map?.GetNode(in e0);
                if (a != null && b != null) PathHelpers.Put(a.Index, b.Index, __instance.TraversalProvider, NodePathRef(__instance));
            }
            catch { }
        }

        static Exception Finalizer(Exception __exception) { PathHelpers.corridor = null; return __exception; }
    }

    // cell A*: skip cells outside the corridor
    [HarmonyPatch(typeof(Path), "OpenNewNodes")]
    internal static class Patch_PathHelpers_Open
    {
        static bool Prefix(MapNode node, ref bool __result)
        {
            var c = PathHelpers.corridor;
            if (c == null) return true;
            var r = node.Region;
            if (r == null || c.Contains(r.UniqueId)) return true;
            __result = true; // keep scanning other neighbours
            return false;
        }
    }

    // corridor found nothing: run the normal full search once
    [HarmonyPatch(typeof(Path), "ExplorePath")]
    internal static class Patch_PathHelpers_Fallback
    {
        static readonly MethodInfo Explore = AccessTools.Method(typeof(Path), "ExplorePath");
        static readonly AccessTools.FieldRef<PathProcessor, HashSet<int>> ClosedRef = AccessTools.FieldRefAccess<PathProcessor, HashSet<int>>("closedNodes");
        static readonly MethodInfo OpenGet = AccessTools.PropertyGetter(typeof(PathProcessor), "OpenNodes");

        static void Postfix(Path __instance, MapNode startNode, PathProcessor executor, bool isConnectionSearch, ref PathSearchNode __result)
        {
            if (__result != null || PathHelpers.corridor == null) return;
            PathHelpers.corridor = null;
            PathHelpers.corrFallback++;
            try
            {
                var open = OpenGet.Invoke(executor, null);
                open.GetType().GetMethod("Clear").Invoke(open, null);
                ClosedRef(executor).Clear();
                __result = (PathSearchNode)Explore.Invoke(__instance, new object[] { startNode, executor, isConnectionSearch });
            }
            catch (Exception ex) { Plugin.Log.LogWarning("PathHelpers fallback: " + ex.Message); }
        }
    }

    // stats line once a minute (main thread)
    [HarmonyPatch(typeof(PathProcessorManager), "Update")]
    internal static class Patch_PathHelpers_Stats
    {
        static void Postfix() { if (Plugin.PathCache.Value || Plugin.PathCorridor.Value) PathHelpers.Stats(); }
    }
}
