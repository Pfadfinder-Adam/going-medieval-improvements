// Hour length (0.7.0, Adam 2026-12-21): the game has 52 game minutes in an hour (Settings/DateTimeSettings.json).
// cfg [Time] MinutesInHour (default 60) is written into the loaded settings object.
// v2: the first version patched the generic DynamicSettingsData<..>.Deserialize and crashed Mono at start.
// Now: postfix on the NON-generic RepositoryManager.Initialize (all settings loaded) and RefreshRepositories (mods reload).
// One game minute = one second of game time, so at x1 a day becomes 24 min instead of 20.8. 0 = keep game value.
using System;
using HarmonyLib;
using NSEipix.Repository;
using NSMedieval;
using NSMedieval.Repository;

namespace GmTweaks
{
    internal static class HourLength
    {
        static readonly AccessTools.FieldRef<DateTimeSettings, ushort> MinRef = AccessTools.FieldRefAccess<DateTimeSettings, ushort>("minutesInHour");

        internal static void Apply(string where)
        {
            int want = Plugin.MinutesInHour.Value;
            if (want <= 0) return;
            try
            {
                var m = Repository<DateTimeSettingsData, DateTimeSettings>.Instance?.GetData<DateTimeSettings>();
                if (m == null) { Plugin.Log.LogWarning("HourLength: no settings at " + where); return; }
                ushort old = MinRef(m);
                ushort val = (ushort)Math.Max(1, Math.Min(240, want));
                if (old == val) return;
                MinRef(m) = val;
                Plugin.Log.LogInfo("HourLength (" + where + "): minutes in hour " + old + " -> " + val);
            }
            catch (Exception e) { Plugin.Log.LogError("HourLength: " + e); }
        }
    }

    [HarmonyPatch(typeof(RepositoryManager), nameof(RepositoryManager.Initialize))]
    internal static class Patch_HourLength_Init
    {
        static void Postfix() { HourLength.Apply("init"); }
    }

    [HarmonyPatch(typeof(RepositoryManager), nameof(RepositoryManager.RefreshRepositories))]
    internal static class Patch_HourLength_Refresh
    {
        static void Postfix() { HourLength.Apply("refresh"); }
    }
}
