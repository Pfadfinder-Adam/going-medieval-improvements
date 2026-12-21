// Cap row (0.7.0): the equipment list (WorkerInventoryExtraPanel) has one row per slot, so with a cap AND a helmet
// on the head it showed only one. Now: the Head row shows the helmet, and an extra row right above it shows the cap
// (same look as the other rows: icon, name, tooltip, click = take off). The list just gets one row longer.
using System;
using HarmonyLib;
using NSMedieval.State;
using NSMedieval.Types;
using NSMedieval.UI;
using NSMedieval.UI.Utils;
using UnityEngine;

namespace GmTweaks
{
    [HarmonyPatch(typeof(WorkerInventoryExtraPanel), "CreateInventory")]
    internal static class Patch_CapRow
    {
        static readonly AccessTools.FieldRef<WorkerInventoryExtraPanel, EquipmentSlotLayoutItemView[]> RowsRef =
            AccessTools.FieldRefAccess<WorkerInventoryExtraPanel, EquipmentSlotLayoutItemView[]>("inventoryItems");
        static readonly System.Reflection.MethodInfo Setup = AccessTools.Method(typeof(WorkerInventoryExtraPanel), "SetupInteractions");
        const string ExtraName = "GmtCapRow";
        static bool dumped;

        static void Postfix(WorkerInventoryExtraPanel __instance)
        {
            if (!Plugin.CapUnderHelmet.Value) return;
            try
            {
                var h = Traverse.Create(__instance).Property("Humanoid").GetValue<HumanoidInstance>();
                var rows = RowsRef(__instance);
                if (h?.Inventory == null || rows == null || rows.Length == 0) return;

                // which row is the Head row (same counting as the game)
                int idx = 0, headRow = -1;
                foreach (var slot in h.Inventory.AvailableSlots)
                {
                    if (slot == EquipmentSlotType.None) continue;
                    if (slot == EquipmentSlotType.Head) { headRow = idx; break; }
                    idx++;
                }
                Transform parent = rows[0].transform.parent;
                Transform extraT = parent.Find(ExtraName);
                var helmet = BattleKit.HeadOf(h, ItemType.Armor);
                var cap = BattleKit.HeadOf(h, ItemType.Garment);
                if (headRow < 0 || headRow >= rows.Length || helmet == null || cap == null)
                {
                    if (extraT != null) extraT.gameObject.SetActive(false);
                    return;
                }
                var head = rows[headRow];
                Fill(__instance, h, head, helmet);

                EquipmentSlotLayoutItemView extra = extraT != null ? extraT.GetComponent<EquipmentSlotLayoutItemView>() : null;
                if (extra == null)
                {
                    var go = UnityEngine.Object.Instantiate(head.gameObject, parent, false);
                    go.name = ExtraName;
                    extra = go.GetComponent<EquipmentSlotLayoutItemView>();
                }
                extra.gameObject.SetActive(true);
                // right above the helmet; when the cap row is already above, the helmet's index counts it, so aim one lower
                int hi = head.transform.GetSiblingIndex(), ei = extra.transform.GetSiblingIndex();
                int target = ei < hi ? hi - 1 : hi;
                if (ei != target) extra.transform.SetSiblingIndex(target);
                Fill(__instance, h, extra, cap);
                UnityEngine.UI.LayoutRebuilder.MarkLayoutForRebuild(parent as RectTransform);

                if (!dumped)
                {
                    dumped = true;
                    var t = parent;
                    for (int i = 0; i < 4 && t != null; i++, t = t.parent)
                    {
                        var r = t as RectTransform;
                        Plugin.Log.LogInfo("CapRow UI parent " + i + ": " + t.name + (r != null ? " " + r.rect.width.ToString("F0") + "x" + r.rect.height.ToString("F0") : "")
                            + " layout=" + (t.GetComponent<UnityEngine.UI.LayoutGroup>() != null) + " fitter=" + (t.GetComponent<UnityEngine.UI.ContentSizeFitter>() != null));
                    }
                }
            }
            catch (Exception e) { Plugin.Log.LogError("CapRow: " + e); }
        }

        static void Fill(WorkerInventoryExtraPanel panel, HumanoidInstance h, EquipmentSlotLayoutItemView row, EquipmentInstance item)
        {
            row.SetImageData("head", "head");
            row.SetTextData(item.Id, ResourceUtils.GetLocalizedResourceName(item.Blueprint.Resource));
            Setup.Invoke(panel, new object[] { h, row, item });
            row.IconItemView.gameObject.SetActive(true);
            row.SetImageData(item.Blueprint.GetID());
            if (row.IconItemView.TooltipNew is EquipmentTooltipView tip) tip.SetupData(item, h);
        }
    }
}
