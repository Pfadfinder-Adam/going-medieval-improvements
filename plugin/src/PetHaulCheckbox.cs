// Pet haul checkbox (0.7.0): copy of the "Haul" checkbox from Overview > Animals > Domestic, placed in the
// panel of a selected pet (SelectionMiddleAnimalView, last row of its stats list), with the label "Haul".
// Template: the game's own toggle (DomesticAnimalGroup.haulToggle or DomesticPanelView.haulAllToggle), found in memory.
// Same flag as the Overview checkbox: AnimalInstance.PetHaulEnabled. Shown only for pets that can haul.
using System;
using HarmonyLib;
using NSEipix.View.UI;
using NSMedieval.State;
using NSMedieval.Types;
using NSMedieval.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GmTweaks
{
    internal static class PetHaulCheckbox
    {
        private static readonly AccessTools.FieldRef<SelectionMiddleAnimalView, AnimalInstance> AnimalRef = AccessTools.FieldRefAccess<SelectionMiddleAnimalView, AnimalInstance>("animal");
        private static readonly AccessTools.FieldRef<SelectionMiddleView, LayoutGroupView> StatsRef = AccessTools.FieldRefAccess<SelectionMiddleView, LayoutGroupView>("statsGroup");
        private const string RowName = "GmtPetHaulRow";
        private static bool dumped;

        private static CustomToggle FindTemplate()
        {
            foreach (var g in Resources.FindObjectsOfTypeAll<DomesticAnimalGroup>())
            {
                var t = Traverse.Create(g).Field("haulToggle").GetValue<CustomToggle>();
                if (t != null) return t;
            }
            foreach (var p in Resources.FindObjectsOfTypeAll<DomesticPanelView>())
            {
                var t = Traverse.Create(p).Field("haulAllToggle").GetValue<CustomToggle>();
                if (t != null) return t;
            }
            return null;
        }

        internal static void Update(SelectionMiddleAnimalView view)
        {
            var animal = AnimalRef(view);
            var stats = StatsRef(view);
            if (stats == null) return;
            Transform row = stats.transform.Find(RowName);
            bool show = animal != null && !animal.HasDisposed && animal.AnimalType == AnimalType.Pet && animal.Blueprint != null && animal.Blueprint.CanHaulAsPet;
            if (!show) { if (row != null) row.gameObject.SetActive(false); return; }
            if (row == null) row = Build(view, stats.transform);
            if (row == null) return;
            row.gameObject.SetActive(true);
            row.SetAsLastSibling();
            var toggle = row.GetComponentInChildren<CustomToggle>(true);
            toggle.SetIsOnWithoutNotify(animal.PetHaulEnabled);
        }

        private static Transform Build(SelectionMiddleAnimalView view, Transform parent)
        {
            var template = FindTemplate();
            if (template == null) { Plugin.Log.LogWarning("PetHaulCheckbox: no template toggle found (open Overview > Animals once)."); return null; }

            var row = new GameObject(RowName, typeof(RectTransform));
            row.transform.SetParent(parent, false);
            var h = row.AddComponent<HorizontalLayoutGroup>();
            h.childAlignment = TextAnchor.MiddleLeft; h.spacing = 8f;
            h.childControlWidth = true; h.childControlHeight = true;
            h.childForceExpandWidth = false; h.childForceExpandHeight = false;
            var tRect = template.GetComponent<RectTransform>();
            float size = Mathf.Max(20f, Mathf.Min(tRect.rect.width, tRect.rect.height));
            var rowLe = row.AddComponent<LayoutElement>(); rowLe.minHeight = size; rowLe.preferredHeight = size;

            // label, styled like a text already in this panel
            var sample = parent.GetComponentInChildren<TMP_Text>(true) ?? view.GetComponentInChildren<TMP_Text>(true);
            var labelGo = new GameObject("Label", typeof(RectTransform));
            labelGo.transform.SetParent(row.transform, false);
            var label = labelGo.AddComponent<TextMeshProUGUI>();
            if (sample != null) { label.font = sample.font; label.fontSharedMaterial = sample.fontSharedMaterial; label.fontSize = sample.fontSize; label.color = sample.color; }
            label.enableWordWrapping = false; label.alignment = TextAlignmentOptions.MidlineLeft;
            label.text = "Haul";

            // checkbox: copy of the game's toggle, without its old listeners
            var go = UnityEngine.Object.Instantiate(template.gameObject, row.transform, false);
            go.name = "HaulToggle";
            go.SetActive(true);
            var toggle = go.GetComponent<CustomToggle>();
            toggle.onValueChanged = new Toggle.ToggleEvent();
            toggle.group = null;
            toggle.interactable = true;
            var le = go.GetComponent<LayoutElement>() ?? go.AddComponent<LayoutElement>();
            le.ignoreLayout = false; le.minWidth = le.preferredWidth = Mathf.Max(20f, tRect.rect.width); le.minHeight = le.preferredHeight = size;
            toggle.onValueChanged.AddListener(on =>
            {
                var a = AnimalRef(view);
                if (a != null && !a.HasDisposed) a.PetHaulEnabled = on;
            });

            if (!dumped) { dumped = true; Dump(view.transform, 0); }
            LayoutRebuilder.MarkLayoutForRebuild(parent as RectTransform);
            return row.transform;
        }

        // one-time layout dump to the BepInEx log, to tune the place of the row
        private static void Dump(Transform t, int depth)
        {
            if (depth > 5) return;
            var r = t as RectTransform;
            Plugin.Log.LogInfo("PetHaulCheckbox UI: " + new string(' ', depth * 2) + t.name + (t.gameObject.activeSelf ? "" : " (off)") + (r != null ? " " + r.rect.width.ToString("F0") + "x" + r.rect.height.ToString("F0") : ""));
            for (int i = 0; i < t.childCount; i++) Dump(t.GetChild(i), depth + 1);
        }
    }

    [HarmonyPatch(typeof(SelectionMiddleAnimalView), nameof(SelectionMiddleAnimalView.UpdateData))]
    internal static class Patch_PetHaulCheckbox
    {
        static void Postfix(SelectionMiddleAnimalView __instance)
        {
            if (!Plugin.PetHaulCheckboxOn.Value) return;
            try { PetHaulCheckbox.Update(__instance); }
            catch (Exception e) { Plugin.Log.LogError("PetHaulCheckbox: " + e); }
        }
    }
}
