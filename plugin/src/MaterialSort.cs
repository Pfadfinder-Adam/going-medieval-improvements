// Material sort (0.7.0): in a workshop's allowed-materials list the game shows materials in data-file order.
// Now each group is sorted best first: by our warmth factor (Adam 2026-12-21), then by price multiplier
// (MaterialSettings.wealthPointsMultiplier, 0 = x1), then by name. cfg [Warmth] SortMaterials.
using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using NSMedieval.Model;
using NSMedieval.UI;
using UnityEngine;

namespace GmTweaks
{
    [HarmonyPatch(typeof(ProductionAllowedResourcesByCategoryView), "SetupGroups")]
    internal static class Patch_MaterialSort
    {
        static readonly AccessTools.FieldRef<ProductionAllowedResourcesByCategoryView, Dictionary<Resource, ResourceToggleItemView>> TogglesRef =
            AccessTools.FieldRefAccess<ProductionAllowedResourcesByCategoryView, Dictionary<Resource, ResourceToggleItemView>>("resourceToggles");

        internal static float Price(Resource r)
        {
            var m = r?.MaterialSettings;
            if (m == null) return 1f;
            return m.WealthPointsMultiplier == 0f ? 1f : m.WealthPointsMultiplier;
        }

        static void Postfix(ProductionAllowedResourcesByCategoryView __instance)
        {
            if (!Plugin.SortMaterials.Value) return;
            try
            {
                var toggles = TogglesRef(__instance);
                if (toggles == null || toggles.Count < 2) return;
                foreach (var grp in toggles.Where(kv => kv.Value != null).GroupBy(kv => kv.Value.transform.parent))
                {
                    var items = grp.ToList();
                    if (items.Count < 2 || items.All(kv => kv.Key.MaterialSettings == null)) continue;
                    var slots = items.Select(kv => kv.Value.transform.GetSiblingIndex()).OrderBy(i => i).ToList();
                    var sorted = items
                        .OrderByDescending(kv => MaterialWarmth.Factor(kv.Key.MaterialSettings?.GetID() ?? ""))
                        .ThenByDescending(kv => Price(kv.Key))
                        .ThenBy(kv => kv.Key.GetID(), StringComparer.Ordinal)
                        .ToList();
                    for (int i = 0; i < sorted.Count; i++) sorted[i].Value.transform.SetSiblingIndex(slots[i]);
                }
            }
            catch (Exception e) { Plugin.Log.LogError("MaterialSort: " + e); }
        }
    }
}
