// Battle kit (0.7.0), step 1: armor and helmet work only in Draft.
// Settlers keep their armor and helmet in the equipment slots, but while NOT drafted:
//  - the armor/helmet effectors do not run (ImpairedMovement speed penalty, WearingMorbidItem, SunMaxProtectItem ...);
//  - the armor/helmet are not drawn (clothes and hair are shown).
// On Draft (R) the effectors start and the armor/helmet are drawn; on undraft it switches back.
// Vanilla hooks: EquipmentInstance.StartEquipEffects / EndEquipEffects, DraftController.OnStartDraft / OnEndDraft,
// HumanoidBodyPreview.EquipItem / DropItem (visual only). Only player settlers (village workers). Weapons unchanged
// (the game already hides them out of draft).
// Step 2: cap + helmet together in the one Head slot. A head garment (cap, hood) and a head armor (helmet) no longer
// push each other out (InventoryInstance.Equip). Auto-equip sees the Head slot as free while only one of the two kinds
// is worn and the outfit allows the other kind (EquipmentUtils.CalculateSlotsToFill / CalculateWantedResources).
// Look: out of draft the cap is drawn, in draft the helmet. Warmth counts both (the game sums all worn items).
using System;
using System.Linq;
using HarmonyLib;
using NSEipix.Base;
using NSMedieval;
using NSMedieval.Controllers;
using NSMedieval.State;
using NSMedieval.StatsSystem;
using NSMedieval.Types;
using NSMedieval.View;

namespace GmTweaks
{
    internal static class BattleKit
    {
        internal static bool IsKit(EquipmentInstance e) { return e != null && e.Blueprint != null && e.Blueprint.ItemType == ItemType.Armor; }

        internal static HumanoidInstance WorkerOf(StatsInstance stats)
        {
            var ws = GlobalSaveController.CurrentVillageData?.Workers;
            if (ws == null || stats == null) return null;
            for (int i = 0; i < ws.Count; i++) if (ws[i] != null && ws[i].Stats == stats) return ws[i];
            return null;
        }

        internal static bool IsWorker(HumanoidInstance h)
        {
            var ws = GlobalSaveController.CurrentVillageData?.Workers;
            return h != null && ws != null && ws.Contains(h);
        }

        // exactly one head item worn (cap or helmet): the other kind is missing
        internal static ItemType? MissingHeadKind(HumanoidInstance h)
        {
            if (h.IsCaptive()) return null;
            var helmet = HeadOf(h, ItemType.Armor);
            var cap = HeadOf(h, ItemType.Garment);
            if (helmet != null && cap == null) return ItemType.Garment;
            if (cap != null && helmet == null) return ItemType.Armor;
            return null;
        }

        internal static bool Drafted(HumanoidInstance h) { return h?.IDraftableBehaviour != null && h.IDraftableBehaviour.IsDrafting; }

        internal static EquipmentInstance HeadOf(HumanoidInstance h, ItemType type)
        {
            foreach (var e in h.Inventory.GetEquipments())
                if (e?.Blueprint != null && (e.Blueprint.EquipmentSlots & EquipmentSlotType.Head) != 0 && e.Blueprint.ItemType == type) return e;
            return null;
        }

        static readonly System.Reflection.MethodInfo IconPreview = AccessTools.Method(typeof(NSMedieval.UI.HumanoidIconManager), "GetBodyPreview");

        // draw armor/helmet/cap to match draft state: on the figure and on the portrait (the portrait has its own body clone)
        internal static void ApplyLook(HumanoidInstance h)
        {
            if (h == null || h.HasDisposed || h.Inventory == null) return;
            var view = h.GetAgentView<HumanoidView>();
            if (view?.BodyPreview != null) ApplyLook(h, view.BodyPreview);
            try
            {
                if (MonoSingleton<NSMedieval.UI.HumanoidIconManager>.IsInstantiated())
                {
                    var ibp = IconPreview.Invoke(MonoSingleton<NSMedieval.UI.HumanoidIconManager>.Instance, new object[] { h }) as HumanoidBodyPreview;
                    if (ibp != null) ApplyLook(h, ibp);
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning("BattleKit portrait: " + e.Message); }
            try { view?.RegenerateIcon(); } catch { }
        }

        static readonly AccessTools.FieldRef<HumanoidBodyPreview, UnityEngine.Transform> HeadSocketRef = AccessTools.FieldRefAccess<HumanoidBodyPreview, UnityEngine.Transform>("headSocket");

        internal static void ApplyLook(HumanoidInstance h, HumanoidBodyPreview bp)
        {
            bool on = Drafted(h);
            foreach (var e in h.Inventory.GetEquipments().ToList())
                if (IsKit(e) && (e.Blueprint.EquipmentSlots & EquipmentSlotType.BodyArmor) != 0)
                { if (on) bp.EquipItem(e.Blueprint); else bp.DropItem(e.Blueprint); }
            var helmet = HeadOf(h, ItemType.Armor);
            var cap = HeadOf(h, ItemType.Garment);
            var any = helmet ?? cap;
            if (any != null)
            {
                // DropItem uses Object.Destroy, which only happens at frame end; the portrait is shot in the same frame,
                // so hide the old head objects right now
                var sock = HeadSocketRef(bp);
                if (sock != null) for (int i = 0; i < sock.childCount; i++) sock.GetChild(i).gameObject.SetActive(false);
                bp.DropItem(any.Blueprint);            // clears the whole head socket
            }
            var show = on ? (helmet ?? cap) : cap;
            if (show != null) bp.EquipItem(show.Blueprint);
        }

        internal static void SetEffects(HumanoidInstance h, bool start)
        {
            if (h == null || h.HasDisposed || h.Inventory == null || h.Stats == null) return;
            foreach (var e in h.Inventory.GetEquipments().ToList())
            {
                if (!IsKit(e)) continue;
                if (start) e.StartEquipEffects(h.Stats); else e.EndEquipEffects(h.Stats);
            }
        }
    }

    [HarmonyPatch(typeof(EquipmentInstance), nameof(EquipmentInstance.StartEquipEffects))]
    internal static class Patch_Kit_StartEffects
    {
        static bool Prefix(EquipmentInstance __instance, StatsInstance stats)
        {
            if (!Plugin.BattleKitOn.Value || !BattleKit.IsKit(__instance)) return true;
            var h = BattleKit.WorkerOf(stats);
            return h == null || BattleKit.Drafted(h); // settler not drafted: armor effects wait for Draft
        }
    }

    [HarmonyPatch(typeof(DraftController), nameof(DraftController.OnStartDraft))]
    internal static class Patch_Kit_Draft
    {
        static void Postfix(HumanoidInstance humanoid)
        {
            if (!Plugin.BattleKitOn.Value || !BattleKit.IsWorker(humanoid) || !BattleKit.Drafted(humanoid)) return;
            try { BattleKit.SetEffects(humanoid, true); BattleKit.ApplyLook(humanoid); }
            catch (Exception e) { Plugin.Log.LogError("BattleKit draft: " + e); }
        }
    }

    [HarmonyPatch(typeof(DraftController), nameof(DraftController.OnEndDraft))]
    internal static class Patch_Kit_Undraft
    {
        static void Postfix(HumanoidInstance humanoid)
        {
            if (!Plugin.BattleKitOn.Value || !BattleKit.IsWorker(humanoid) || BattleKit.Drafted(humanoid)) return;
            try { BattleKit.SetEffects(humanoid, false); BattleKit.ApplyLook(humanoid); }
            catch (Exception e) { Plugin.Log.LogError("BattleKit undraft: " + e); }
        }
    }

    // any equip (also at load) redraws: keeps armor hidden out of draft
    [HarmonyPatch(typeof(HumanoidView), nameof(HumanoidView.EquipItem))]
    internal static class Patch_Kit_ViewEquip
    {
        [ThreadStatic] private static bool busy;

        static void Postfix(HumanoidView __instance)
        {
            if (busy || !Plugin.BattleKitOn.Value) return;
            var h = __instance.HumanoidInstance;
            if (!BattleKit.IsWorker(h)) return;
            busy = true;
            try { BattleKit.ApplyLook(h); }
            catch (Exception e) { Plugin.Log.LogError("BattleKit look: " + e); }
            finally { busy = false; }
        }
    }

    // ---- step 2: two head items ----
    [HarmonyPatch(typeof(InventoryInstance), nameof(InventoryInstance.Equip))]
    internal static class Patch_Kit_TwoHeads
    {
        static readonly AccessTools.FieldRef<InventoryInstance, System.Collections.Generic.List<EquipmentInstance>> ListRef =
            AccessTools.FieldRefAccess<InventoryInstance, System.Collections.Generic.List<EquipmentInstance>>("equipments");
        static readonly AccessTools.FieldRef<InventoryInstance, EquipmentSlotType> OccRef =
            AccessTools.FieldRefAccess<InventoryInstance, EquipmentSlotType>("occupiedSlots");

        static void Prefix(InventoryInstance __instance, EquipmentInstance item, out EquipmentInstance __state)
        {
            __state = null;
            if (!Plugin.CapUnderHelmet.Value || item?.Blueprint == null || item.Blueprint.EquipmentSlots != EquipmentSlotType.Head) return;
            var t = item.Blueprint.ItemType;
            if (t != ItemType.Armor && t != ItemType.Garment) return;
            var list = ListRef(__instance);
            foreach (var e in list)
                if (e != item && e?.Blueprint != null && e.Blueprint.EquipmentSlots == EquipmentSlotType.Head
                    && (e.Blueprint.ItemType == ItemType.Armor || e.Blueprint.ItemType == ItemType.Garment) && e.Blueprint.ItemType != t)
                { __state = e; break; }
            if (__state != null) list.Remove(__state); // keep the other kind out of the game's "drop old head item" loop
        }

        static void Postfix(InventoryInstance __instance, EquipmentInstance __state)
        {
            if (__state == null) return;
            var list = ListRef(__instance);
            if (!list.Contains(__state)) list.Insert(0, __state);
            OccRef(__instance) |= EquipmentSlotType.Head;
        }
    }

    [HarmonyPatch(typeof(NSMedieval.UI.Utils.EquipmentUtils), nameof(NSMedieval.UI.Utils.EquipmentUtils.CalculateSlotsToFill))]
    internal static class Patch_Kit_HeadFree
    {
        static void Postfix(HumanoidInstance humanoid, NSMedieval.Utils.Pool.Janitors.PooledDictionary<NSMedieval.Model.Resource, NSMedieval.Resources.ManageGroupPreset> allowedResourcesDict, ref EquipmentSlotType __result)
        {
            if (!Plugin.CapUnderHelmet.Value || (__result & EquipmentSlotType.Head) != 0 || humanoid?.Inventory == null) return;
            var missing = BattleKit.MissingHeadKind(humanoid);
            if (missing == null) return;
            foreach (var r in allowedResourcesDict.Keys)
                if (r?.EquipmentBlueprint != null && r.EquipmentBlueprint.EquipmentSlots == EquipmentSlotType.Head && r.EquipmentBlueprint.ItemType == missing.Value)
                { __result |= EquipmentSlotType.Head; return; }
        }
    }

    [HarmonyPatch(typeof(NSMedieval.UI.Utils.EquipmentUtils), nameof(NSMedieval.UI.Utils.EquipmentUtils.CalculateWantedResources))]
    internal static class Patch_Kit_HeadWanted
    {
        // when Head is "free" only for the missing kind, do not let auto-equip swap the kind already worn
        static void Postfix(HumanoidInstance humanoid, NSMedieval.Utils.Pool.Janitors.PooledDictionary<NSMedieval.Model.Resource, NSMedieval.Resources.ManageGroupPreset> __result)
        {
            if (!Plugin.CapUnderHelmet.Value || __result.Keys == null || humanoid?.Inventory == null) return;
            var missing = BattleKit.MissingHeadKind(humanoid);
            if (missing == null) return;
            foreach (var r in __result.Keys.ToList())
                if (r?.EquipmentBlueprint != null && r.EquipmentBlueprint.EquipmentSlots == EquipmentSlotType.Head && r.EquipmentBlueprint.ItemType != missing.Value)
                    __result.Remove(r);
        }
    }

    // portrait clone is built from the item list: match it to what is shown
    [HarmonyPatch(typeof(NSMedieval.UI.HumanoidIconManager), "CreateViewClone")]
    internal static class Patch_Kit_PortraitClone
    {
        static void Postfix(HumanoidInstance humanoid)
        {
            if (!Plugin.BattleKitOn.Value || !BattleKit.IsWorker(humanoid)) return;
            try
            {
                var ibp = AccessTools.Method(typeof(NSMedieval.UI.HumanoidIconManager), "GetBodyPreview")
                    .Invoke(MonoSingleton<NSMedieval.UI.HumanoidIconManager>.Instance, new object[] { humanoid }) as HumanoidBodyPreview;
                if (ibp != null) BattleKit.ApplyLook(humanoid, ibp);
            }
            catch (Exception e) { Plugin.Log.LogWarning("BattleKit portrait clone: " + e.Message); }
        }
    }

    // portrait item updates (equip/drop) also go through the icon manager: redo the look after them
    [HarmonyPatch(typeof(NSMedieval.UI.HumanoidIconManager), nameof(NSMedieval.UI.HumanoidIconManager.OnItemEquipped))]
    internal static class Patch_Kit_PortraitEquip
    {
        static void Postfix(HumanoidInstance humanoid)
        {
            if (!Plugin.BattleKitOn.Value || !BattleKit.IsWorker(humanoid)) return;
            try
            {
                var ibp = AccessTools.Method(typeof(NSMedieval.UI.HumanoidIconManager), "GetBodyPreview")
                    .Invoke(MonoSingleton<NSMedieval.UI.HumanoidIconManager>.Instance, new object[] { humanoid }) as HumanoidBodyPreview;
                if (ibp != null) BattleKit.ApplyLook(humanoid, ibp);
            }
            catch (Exception e) { Plugin.Log.LogWarning("BattleKit portrait equip: " + e.Message); }
        }
    }

    // ShowEntity puts on every listed item again (the portrait calls it before each picture): redo the look after it
    [HarmonyPatch(typeof(HumanoidBodyPreview), nameof(HumanoidBodyPreview.ShowEntity))]
    internal static class Patch_Kit_ShowEntity
    {
        static void Postfix(HumanoidBodyPreview __instance)
        {
            if (!Plugin.BattleKitOn.Value) return;
            var wbp = __instance as WorkerBodyPreview;
            var h = wbp?.Instance;
            if (h == null || h.Inventory == null || !BattleKit.IsWorker(h)) return;
            try { BattleKit.ApplyLook(h, __instance); }
            catch (Exception e) { Plugin.Log.LogWarning("BattleKit ShowEntity: " + e.Message); }
        }
    }
}
