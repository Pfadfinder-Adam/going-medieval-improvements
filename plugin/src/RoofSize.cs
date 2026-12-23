// Bigger roofs (0.7.1).
// The game has two unrelated limits: width (support to support) = maxLength 12 in RoofComponentsRepository.json,
// length (number of roof strips in one drag) = BuildingPlacementManager.maximumGridSize 20 -> 21 strips.
// Both are only used while the roof is dragged; a placed roof saves its own size, so saves load without the plugin too.
// Height: the game goes 1..4 with the width. Height 4 is about 2.6 units, a map level is 3, so wider roofs stay at 4
// (height 5 would stick into the level above).
// maximumGridSize is shared with floors, walls and the stability view, so it is changed only inside the roof tick.
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using NSEipix;
using NSMedieval;
using NSMedieval.BuildingComponents;
using UnityEngine;

namespace GmTweaks
{
    [HarmonyPatch(typeof(BuildingPlacementManager), "RoofPlacementTick")]
    internal static class Patch_RoofSize
    {
        static readonly AccessTools.FieldRef<RoofComponentBlueprint, int> MaxRef = AccessTools.FieldRefAccess<RoofComponentBlueprint, int>("maxLength");
        static readonly AccessTools.FieldRef<RoofComponentBlueprint, Dictionary<int, int>> HeightRef = AccessTools.FieldRefAccess<RoofComponentBlueprint, Dictionary<int, int>>("lengthHeight");
        static readonly AccessTools.FieldRef<BuildingPlacementManager, int> GridRef = AccessTools.FieldRefAccess<BuildingPlacementManager, int>("maximumGridSize");
        static readonly ConditionalWeakTable<RoofComponentBlueprint, object> GameMax = new ConditionalWeakTable<RoofComponentBlueprint, object>();
        static bool failed;

        static void Prefix(BuildingPlacementManager __instance, RoofComponentBlueprint ___roofComponentBlueprint, GameObject ___preview,
            Vec3Int ___raycastGridStart, Vec3Int ___raycastGridCurrent, out int __state)
        {
            __state = -1;
            if (failed) return;
            try
            {
                var bp = ___roofComponentBlueprint;
                if (ReferenceEquals(bp, null)) return;
                object box;
                if (!GameMax.TryGetValue(bp, out box)) { box = MaxRef(bp); GameMax.Add(bp, box); }
                int gameMax = (int)box;
                int width = Math.Max(gameMax, Math.Min(60, Plugin.RoofMaxWidth.Value));

                if (width > gameMax)
                {
                    MaxRef(bp) = gameMax;
                    int top = bp.GetHeight(gameMax); // also fills the game's width -> height table
                    var heights = HeightRef(bp);
                    for (int w = gameMax + 1; w <= width; w++)
                        if (!heights.ContainsKey(w)) heights.Add(w, top);
                }

                // Game bug near the west map edge (drag to -x -z): Abs(start.x - maxLength) puts the roof on a wrong cell
                // when start.x < maxLength. A roof cannot go past the edge anyway, so the width stops there.
                int angle = Mathf.RoundToInt(___preview.transform.eulerAngles.y);
                if (angle % 180 == 0 && ___raycastGridStart.x > ___raycastGridCurrent.x && ___raycastGridStart.z > ___raycastGridCurrent.z)
                    width = Math.Max(1, Math.Min(width, ___raycastGridStart.x));
                MaxRef(bp) = width;

                int grid = GridRef(__instance);
                __state = grid;
                GridRef(__instance) = Math.Max(grid, Math.Min(100, Plugin.RoofMaxLength.Value) - 1);
            }
            catch (Exception e) { failed = true; Plugin.Log.LogError("RoofSize off: " + e); }
        }

        static void Finalizer(BuildingPlacementManager __instance, int __state)
        {
            if (__state >= 0) GridRef(__instance) = __state;
        }
    }
}
