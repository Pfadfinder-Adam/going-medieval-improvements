// Material warmth (0.7.0): clothing warmth depends on the material it is made of.
// Vanilla: warmth = item type x quality multiplier (all 1); material ignored (EquipmentRepository.cs ~137).
// Each garment exists per material (id "<quality>_<material>_<item>"), so we change the warmth of that variant once,
// when the game builds it (Equipment.SetupEquipmentWithQuality). All UI (tooltips, inventory) reads this value.
// Cold side (negative values): x factor (warmer material = more cold protection, more overheating).
// Heat side (positive max): / factor (light material like linen keeps you cooler in summer).
// Factors: config [Warmth] MaterialFactors. Values are an estimate by fur thickness, not real data.
using System;
using System.Collections.Generic;
using System.Globalization;
using HarmonyLib;
using NSEipix.Model;
using NSMedieval.Model;
using NSMedieval.Types;

namespace GmTweaks
{
    internal static class MaterialWarmth
    {
        internal const string Default =
            "leather_bear=1.5,leather_wolf=1.35,leather_fox=1.3,leather_boar=1.25,leather_cow=1.25,wool=1.2,leather_sheep=1.2," +
            "leather_goat=1.1,leather_donkey=1.1,leather_dog=1.1,leather=1.0,leather_human=1.0," +
            "leather_hare=0.85,leather_cat=0.85,leather_rat=0.85,leather_polecat=0.85,leather_water_vole=0.85,linen=0.7,hay=0.6";

        private static Dictionary<string, float> factors;

        internal static float Factor(string material)
        {
            if (factors == null)
            {
                factors = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
                foreach (var part in (Plugin.MaterialFactors.Value ?? "").Split(','))
                {
                    var kv = part.Split('=');
                    if (kv.Length == 2 && float.TryParse(kv[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float f) && f > 0f)
                        factors[kv[0].Trim()] = f;
                }
            }
            return material != null && factors.TryGetValue(material, out float v) ? v : 1f;
        }
    }

    [HarmonyPatch(typeof(Equipment), nameof(Equipment.SetupEquipmentWithQuality))]
    internal static class Patch_MaterialWarmth
    {
        static readonly AccessTools.FieldRef<Equipment, FloatRange> WarmthRef = AccessTools.FieldRefAccess<Equipment, FloatRange>("warmthModifier");

        static void Postfix(Equipment __instance, MaterialSettings materialSettings)
        {
            if (!Plugin.MaterialWarmthOn.Value || materialSettings == null || __instance.ItemType != ItemType.Garment) return;
            try
            {
                var w = WarmthRef(__instance);
                if (w == null) return;
                float f = MaterialWarmth.Factor(materialSettings.GetID());
                if (Math.Abs(f - 1f) < 0.001f) return;
                float min = w.Min < 0f ? w.Min * f : w.Min;
                float max = w.Max < 0f ? w.Max * f : w.Max / f;
                WarmthRef(__instance) = new FloatRange((float)Math.Round(min, 1), (float)Math.Round(max, 1)); // new object: the proto's range may be shared
            }
            catch (Exception e) { Plugin.Log.LogError("MaterialWarmth: " + e); }
        }
    }
}
