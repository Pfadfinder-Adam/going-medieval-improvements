// Pet haul button (0.7.0): the "Haul" checkbox from Overview > Animals > Domestic, also as a button in the
// selection panel footer of a selected pet (next to Slaughter / Release). Same flag: AnimalInstance.PetHaulEnabled.
// Shown only for pets whose animal can haul (Blueprint.CanHaulAsPet), the same rule as the Overview checkbox.
using System;
using System.Collections.Generic;
using HarmonyLib;
using NSMedieval.Controllers;
using NSMedieval.Model;
using NSMedieval.State;
using NSMedieval.Types;
using NSMedieval.UI;
using NSMedieval.View.Animals;

namespace GmTweaks
{
    internal static class PetHaul
    {
        internal const string IdOff = "gmt_pethaul_off"; // shown while hauling is OFF
        internal const string IdOn = "gmt_pethaul_on";   // shown while hauling is ON

        private static SelectionInputActionData off, on;
        internal static readonly AccessTools.FieldRef<AnimalView, AnimalInstance> AnimalRef = AccessTools.FieldRefAccess<AnimalView, AnimalInstance>("animalInstance");

        internal static SelectionInputActionData Off { get { return off ?? (off = Make(IdOff, "Forbid")); } }
        internal static SelectionInputActionData On { get { return on ?? (on = Make(IdOn, "UrgentHaul")); } }

        private static SelectionInputActionData Make(string id, string icon)
        {
            var d = (SelectionInputActionData)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(SelectionInputActionData));
            Traverse.Create(d).Field("id").SetValue(id);
            Traverse.Create(d).Field("iconPath").SetValue(icon);
            Traverse.Create(d).Field("locKeys").SetValue(new[] { new LocKeys("English", id, id + "_info", string.Empty) });
            return d;
        }

        // texts for our own keys (the game returns the key itself when a key is missing)
        internal static string Text(string key)
        {
            bool isOn = key.EndsWith(IdOn, StringComparison.Ordinal) || key.EndsWith(IdOn + "_info", StringComparison.Ordinal);
            if (key == IdOn || key == IdOff) return isOn ? "Haul: on" : "Haul: off";
            if (key.IndexOf("info", StringComparison.OrdinalIgnoreCase) >= 0)
                return isOn ? "This pet hauls items to stockpiles. Click to stop." : "This pet does not haul. Click to let it haul items to stockpiles.";
            return isOn ? "Hauling: on" : "Hauling: off";
        }
    }

    [HarmonyPatch(typeof(AnimalView), "GetInfoPanelActions")]
    internal static class Patch_PetHaulButton
    {
        static void Postfix(AnimalView __instance, List<InfoPanelAction> __result)
        {
            if (__result == null || !Plugin.PetHaulButton.Value) return;
            try
            {
                var a = PetHaul.AnimalRef(__instance);
                if (a == null || a.HasDisposed || a.AnimalType != AnimalType.Pet || a.Blueprint == null || !a.Blueprint.CanHaulAsPet) return;
                var actions = new[]
                {
                    new KeyValuePair<SelectionInputActionData, Action>(PetHaul.Off, () => { if (!a.HasDisposed) a.PetHaulEnabled = true; }),
                    new KeyValuePair<SelectionInputActionData, Action>(PetHaul.On, () => { if (!a.HasDisposed) a.PetHaulEnabled = false; })
                };
                __result.Add(new InfoPanelAction(actions, a.PetHaulEnabled ? 1 : 0, true));
            }
            catch (Exception e) { Plugin.Log.LogError("PetHaulButton: " + e); }
        }
    }

    [HarmonyPatch(typeof(LocalizationController), nameof(LocalizationController.GetText), new[] { typeof(string) })]
    internal static class Patch_PetHaulText
    {
        static void Postfix(string key, ref string __result)
        {
            if (key != null && ReferenceEquals(__result, key) && key.IndexOf("gmt_pethaul", StringComparison.Ordinal) >= 0)
                __result = PetHaul.Text(key);
        }
    }
}
