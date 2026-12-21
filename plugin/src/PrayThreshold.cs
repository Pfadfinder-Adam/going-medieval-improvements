// Prayer threshold (0.7.0, Adam 2026-12-21): in the game a settler may start praying at any faith (prayer ends at 99),
// so they go to the shrine ~10 times a day for 1-2 points. Like food (only when Hungry), a prayer now starts only
// when faith is at or below cfg [Faith] PrayThreshold (default 50). Forced orders and a prayer already running are not touched.
using HarmonyLib;
using NSMedieval.Goap.Goals;
using NSMedieval.State;
using NSMedieval.StatsSystem;

namespace GmTweaks
{
    [HarmonyPatch(typeof(FaithGoal), nameof(FaithGoal.CanStart))]
    internal static class Patch_PrayThreshold
    {
        static void Postfix(FaithGoal __instance, bool isForced, ref bool __result)
        {
            if (!__result || isForced) return;
            float limit = Plugin.PrayThreshold.Value;
            if (limit <= 0f || limit >= 99f) return;
            var h = __instance.AgentOwner as HumanoidInstance;
            var faith = h?.Stats?.GetStat(StatType.Faith);
            if (faith == null) return;
            if (h.GetGoapAgent()?.CurrentGoalName == "FaithGoal") return; // already praying
            if (faith.Current > limit) __result = false;
        }
    }
}
