// GM Tweaks: Backstory / Background popup in character creation.
// - window about 2x bigger, the character picture is hidden, list in 2 columns,
// - under each name the tooltip text (story, skills, job preferences, cost), tooltips off,
// - a trait that is in the other slot cannot be picked (shared slots, see GM Shared Traits mod),
// - generator never puts the same trait in both slots.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using HarmonyLib;
using NSEipix.Base;
using NSMedieval.Controllers;
using NSMedieval.Model;
using NSMedieval.Repository;
using NSMedieval.State;
using NSMedieval.UI;
using NSMedieval.UI.ScenarioEditor;
using NSMedieval.UI.Utils;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GmTweaks
{
    internal static class TraitPopup
    {
        private class Saved
        {
            public Vector2 PanelSize, PanelPos;
            public RectTransform Scroll;
            public Vector2 ScrollAnchorMin, ScrollAnchorMax, ScrollPivot, ScrollPos, ScrollSize;
            public List<GameObject> Hidden = new List<GameObject>();
            public GridLayoutGroup.Constraint Constraint;
            public RectTransform Header;
            public Vector2 HeaderAMin, HeaderAMax, HeaderPivot, HeaderPos, HeaderSize;
            public int ConstraintCount;
        }

        private class SavedText
        {
            public TextAlignmentOptions Align;
            public bool Wrap, AutoSize, Rich;
            public float Size;
            public Vector4 Margin;
            public Vector2 AMin, AMax, OMin, OMax;
        }

        private static Saved saved;
        private static readonly Dictionary<TMP_Text, SavedText> savedTexts = new Dictionary<TMP_Text, SavedText>();
        private static readonly List<Behaviour> offTooltips = new List<Behaviour>();
        private static bool dumped;
        private static readonly Regex StyleTag = new Regex("</?style[^>]*>", RegexOptions.IgnoreCase);

        internal static bool IsTraitList(string title)
        {
            if (string.IsNullOrEmpty(title)) return false;
            var loc = UiUtils.Localize;
            return title == loc.GetText("menu_backstory") || title == loc.GetText("menu_background");
        }

        internal static void Apply(ListPopupView view, ListPopupData data)
        {
            var tr = Traverse.Create(view);
            var panelGo = tr.Field("panel").GetValue<GameObject>();
            var title = tr.Field("popupTitle").GetValue<TMP_Text>();
            var group = tr.Field("genericListGroup").GetValue<LayoutGroupView>();
            var buttons = tr.Field("genericListButtons").GetValue<List<ButtonLayoutItemView>>();
            if (panelGo == null || group == null || buttons == null) return;
            var panel = (RectTransform)panelGo.transform;
            var grid = group.GetComponent<GridLayoutGroup>();
            var scroll = group.GetComponentInParent<ScrollRect>();
            var scrollRt = scroll != null ? (RectTransform)scroll.transform : null;
            if (!dumped) { dumped = true; Dump(panel); }

            if (saved == null)
            {
                saved = new Saved { PanelSize = panel.sizeDelta, PanelPos = panel.anchoredPosition };
                if (grid != null) { saved.Constraint = grid.constraint; saved.ConstraintCount = grid.constraintCount; }
                if (scrollRt != null)
                {
                    saved.Scroll = scrollRt;
                    saved.ScrollAnchorMin = scrollRt.anchorMin; saved.ScrollAnchorMax = scrollRt.anchorMax;
                    saved.ScrollPivot = scrollRt.pivot; saved.ScrollPos = scrollRt.anchoredPosition; saved.ScrollSize = scrollRt.sizeDelta;
                }
                // hide the character picture (RawImage = render of the settler), not the list
                foreach (var raw in panel.GetComponentsInChildren<RawImage>(false))
                {
                    if (scrollRt != null && raw.transform.IsChildOf(scrollRt)) continue;
                    var go = raw.gameObject;
                    // hide the biggest ancestor below the panel that does not hold the list or the title
                    var t = raw.transform;
                    while (t.parent != null && t.parent != panel)
                    {
                        var p = t.parent;
                        if ((scrollRt != null && scrollRt.IsChildOf(p)) || (title != null && title.transform.IsChildOf(p))) break;
                        t = p;
                    }
                    if (!(scrollRt != null && scrollRt.IsChildOf(t)) && !(title != null && title.transform.IsChildOf(t))) go = t.gameObject;
                    if (go.activeSelf) { go.SetActive(false); saved.Hidden.Add(go); }
                }

                // window ~2x, but inside the screen
                var canvasRt = (RectTransform)panel.GetComponentInParent<Canvas>().rootCanvas.transform;
                float k = panel.lossyScale.x > 0 ? canvasRt.lossyScale.x / panel.lossyScale.x : 1f;
                float maxW = canvasRt.rect.width * 0.9f * k, maxHt = canvasRt.rect.height * 0.88f * k;
                var size = new Vector2(Math.Min(panel.rect.width * 2f, maxW), Math.Min(panel.rect.height * 2f, maxHt));
                panel.sizeDelta += size - panel.rect.size;
                CenterOnScreen(panel, canvasRt);

                // list fills the window below the title
                if (scrollRt != null)
                {
                    Vector3[] pc = new Vector3[4]; panel.GetWorldCorners(pc);
                    float pad = 12f * panel.lossyScale.x;
                    float top = pc[1].y - pad;
                    if (title != null)
                    {
                        Vector3[] tc = new Vector3[4]; ((RectTransform)title.transform).GetWorldCorners(tc);
                        top = Math.Min(top, tc[0].y - pad * 0.5f);
                    }
                    SetWorldRect(scrollRt, new Vector3(pc[0].x + pad, pc[0].y + pad, 0), new Vector3(pc[2].x - pad, top, 0));
                }
                // header (title + close button) as wide as the window
                var header = title != null ? title.transform.parent as RectTransform : null;
                if (header != null && header != panel && header.parent == panel)
                {
                    saved.Header = header;
                    saved.HeaderAMin = header.anchorMin; saved.HeaderAMax = header.anchorMax; saved.HeaderPivot = header.pivot;
                    saved.HeaderPos = header.anchoredPosition; saved.HeaderSize = header.sizeDelta;
                    Vector3[] pc = new Vector3[4]; panel.GetWorldCorners(pc);
                    Vector3[] hc = new Vector3[4]; header.GetWorldCorners(hc);
                    float hh = hc[1].y - hc[0].y;
                    SetWorldRect(header, new Vector3(pc[0].x, pc[1].y - hh, 0), new Vector3(pc[2].x, pc[1].y, 0));
                }
            }

            // 2 columns, cell width from the list area
            var groupRt = (RectTransform)group.transform;
            LayoutRebuilder.ForceRebuildLayoutImmediate(scrollRt != null ? scrollRt : groupRt);
            float areaW = scroll != null && scroll.viewport != null ? scroll.viewport.rect.width : groupRt.rect.width;
            if (grid == null) return;
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 2;
            float cellW = (areaW - grid.padding.left - grid.padding.right - grid.spacing.x - 4f) / 2f;

            string otherId = OtherSlotId(data.Title);
            float maxH = 0f;
            var active = buttons.Where(b => b != null && b.gameObject.activeSelf).ToList();
            var items = data.ListItems ?? new List<ListPopupItemData>();
            foreach (var b in active)
            {
                var item = items.FirstOrDefault(i => i.ID == b.GetId);
                var text = b.TextObject;
                if (text == null) continue;
                if (!savedTexts.ContainsKey(text))
                    {
                    var trt = (RectTransform)text.transform;
                    savedTexts[text] = new SavedText { Align = text.alignment, Wrap = text.enableWordWrapping, AutoSize = text.enableAutoSizing, Size = text.fontSize, Rich = text.richText, Margin = text.margin,
                        AMin = trt.anchorMin, AMax = trt.anchorMax, OMin = trt.offsetMin, OMax = trt.offsetMax };
                }
                var st = savedTexts[text];
                text.richText = true;
                text.enableAutoSizing = false;
                text.fontSize = st.Size;
                text.enableWordWrapping = true;
                text.alignment = TextAlignmentOptions.TopLeft;
                text.margin = new Vector4(10, 5, 10, 5);
                // text fills the whole card, card height = text height
                var textRt = (RectTransform)text.transform;
                textRt.anchorMin = Vector2.zero; textRt.anchorMax = Vector2.one; textRt.offsetMin = Vector2.zero; textRt.offsetMax = Vector2.zero;
                bool inOther = otherId != null && b.GetId == otherId;
                text.text = BuildText(item.LocalizedName ?? b.GetId, item.TooltipLines, inOther);
                if (inOther) b.Button.interactable = false;
                var tip = b.TooltipNew;
                if (tip != null && tip.enabled) { tip.enabled = false; offTooltips.Add(tip); }
                float h = text.GetPreferredValues(text.text, Math.Max(50f, cellW - 20f), 0f).y + 10f + 4f;
                maxH = Math.Max(maxH, h);
            }
            grid.cellSize = new Vector2(cellW, Math.Max(30f, maxH));
            LayoutRebuilder.ForceRebuildLayoutImmediate(groupRt);
            if (scroll != null) scroll.verticalNormalizedPosition = 1f;
        }

        // Compact card: name, story, then one line "skills · job preferences · cost".
        private static string BuildText(string name, List<string> lines, bool inOther)
        {
            var sb = new StringBuilder();
            sb.Append("<size=110%><b>").Append(name).Append("</b></size>");
            if (inOther) sb.Append("  <color=#e0a040>(in other slot)</color>");
            if (lines == null) return sb.ToString();
            var clean = lines.Select(l => StyleTag.Replace(l ?? "", "").Trim()).ToList();
            if (clean.Count > 1 && clean[1].Length > 0)
                sb.Append("\n<size=80%><i><color=#d8d0c0>").Append(clean[1]).Append("</color></i></size>");
            var skills = new List<string>(); var prefs = new List<string>(); string cost = null; string prefTitle = null;
            bool inPrefs = false;
            for (int i = 2; i < clean.Count; i++)
            {
                string l = clean[i];
                if (l.Length == 0) { inPrefs = true; continue; }          // "\n" line before job preferences
                if (i == clean.Count - 1) { cost = l; break; }            // last line = creation point cost
                if (inPrefs && prefTitle == null) { prefTitle = l; continue; }
                if (inPrefs) prefs.Add(l); else skills.Add(l);
            }
            var parts = new List<string>();
            if (skills.Count > 0) parts.Add(string.Join("  ", skills));
            if (prefs.Count > 0) parts.Add((prefTitle ?? "") + ": " + string.Join(", ", prefs));
            if (cost != null) parts.Add(cost);
            if (parts.Count > 0) sb.Append("\n<size=85%>").Append(string.Join("   <color=#808080>|</color>   ", parts)).Append("</size>");
            return sb.ToString();
        }

        private static string OtherSlotId(string title)
        {
            try
            {
                var h = MonoSingleton<CharacterEditController>.Instance.SelectedHumanoid;
                if (h == null) return null;
                if (title == UiUtils.Localize.GetText("menu_backstory")) return h.Info.BackgroundId;
                if (title == UiUtils.Localize.GetText("menu_background")) return h.Info.BackStoryId;
            }
            catch { }
            return null;
        }

        internal static void Restore(ListPopupView view)
        {
            foreach (var t in offTooltips) if (t != null) t.enabled = true;
            offTooltips.Clear();
            foreach (var kv in savedTexts)
            {
                var t = kv.Key; if (t == null) continue;
                t.alignment = kv.Value.Align; t.enableWordWrapping = kv.Value.Wrap; t.enableAutoSizing = kv.Value.AutoSize;
                t.fontSize = kv.Value.Size; t.richText = kv.Value.Rich; t.margin = kv.Value.Margin;
                var trt = (RectTransform)t.transform;
                trt.anchorMin = kv.Value.AMin; trt.anchorMax = kv.Value.AMax; trt.offsetMin = kv.Value.OMin; trt.offsetMax = kv.Value.OMax;
            }
            savedTexts.Clear();
            if (saved == null) return;
            var tr = Traverse.Create(view);
            var panelGo = tr.Field("panel").GetValue<GameObject>();
            var group = tr.Field("genericListGroup").GetValue<LayoutGroupView>();
            if (panelGo != null)
            {
                var panel = (RectTransform)panelGo.transform;
                panel.sizeDelta = saved.PanelSize; panel.anchoredPosition = saved.PanelPos;
            }
            if (saved.Scroll != null)
            {
                var s = saved.Scroll;
                s.anchorMin = saved.ScrollAnchorMin; s.anchorMax = saved.ScrollAnchorMax; s.pivot = saved.ScrollPivot;
                s.anchoredPosition = saved.ScrollPos; s.sizeDelta = saved.ScrollSize;
            }
            foreach (var go in saved.Hidden) if (go != null) go.SetActive(true);
            if (saved.Header != null)
            {
                var h = saved.Header;
                h.anchorMin = saved.HeaderAMin; h.anchorMax = saved.HeaderAMax; h.pivot = saved.HeaderPivot;
                h.anchoredPosition = saved.HeaderPos; h.sizeDelta = saved.HeaderSize;
            }
            var grid = group != null ? group.GetComponent<GridLayoutGroup>() : null;
            if (grid != null) { grid.constraint = saved.Constraint; grid.constraintCount = saved.ConstraintCount; }
            saved = null;
        }

        private static void CenterOnScreen(RectTransform panel, RectTransform canvasRt)
        {
            Vector3[] pc = new Vector3[4]; panel.GetWorldCorners(pc);
            Vector3[] cc = new Vector3[4]; canvasRt.GetWorldCorners(cc);
            Vector3 shift = (cc[0] + cc[2]) * 0.5f - (pc[0] + pc[2]) * 0.5f;
            shift.z = 0;
            panel.position += shift;
        }

        // Place rt so its world rect is [min, max] (z ignored).
        private static void SetWorldRect(RectTransform rt, Vector3 min, Vector3 max)
        {
            var parent = rt.parent as RectTransform;
            if (parent == null) return;
            Vector2 lmin = parent.InverseTransformPoint(min);
            Vector2 lmax = parent.InverseTransformPoint(max);
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = (lmin + lmax) * 0.5f - parent.rect.center;
            rt.sizeDelta = lmax - lmin;
        }

        private static void Dump(Transform t, int depth = 0)
        {
            if (depth > 4) return;
            var rt = t as RectTransform;
            var comps = string.Join(",", t.GetComponents<Component>().Select(c => c == null ? "null" : c.GetType().Name).Where(n => n != "RectTransform" && n != "CanvasRenderer"));
            Plugin.Log.LogInfo(string.Format("[popup] {0}{1} active={2} rect={3} [{4}]", new string(' ', depth * 2), t.name, t.gameObject.activeSelf, rt != null ? rt.rect.size.ToString() : "-", comps));
            if (t.GetComponent<GridLayoutGroup>() != null) return; // do not list items
            foreach (Transform c in t) Dump(c, depth + 1);
        }
    }

    [HarmonyPatch(typeof(ListPopupView), "OnShowPopupList")]
    internal static class TraitPopupShowPatch
    {
        static void Postfix(ListPopupView __instance, ListPopupData data)
        {
            try
            {
                if (TraitPopup.IsTraitList(data.Title)) TraitPopup.Apply(__instance, data);
                else TraitPopup.Restore(__instance);
            }
            catch (Exception e) { Plugin.Log.LogError(e); }
        }
    }

    [HarmonyPatch(typeof(CharacterEditPopupView), "Hide")]
    internal static class TraitPopupHidePatch
    {
        static void Postfix(CharacterEditPopupView __instance)
        {
            try { var lv = __instance as ListPopupView; if (lv != null) TraitPopup.Restore(lv); }
            catch (Exception e) { Plugin.Log.LogError(e); }
        }
    }

    // Shared slots: never the same trait in both slots (random rolls included).
    [HarmonyPatch(typeof(HumanoidUtils), "SetBackStory")]
    internal static class NoSameBackstoryPatch
    {
        static void Prefix(HumanoidInstance humanoid, ref BackStory backstory)
        {
            try
            {
                if (humanoid == null || backstory == null || backstory.GetID() != humanoid.Info.BackgroundId) return;
                string bad = backstory.GetID();
                var pool = NSEipix.Repository.Repository<BackStoryRepository, BackStory>.Instance.GetAllItems().Where(b => b != null && !b.HideInGame && b.GetID() != bad).ToList();
                if (pool.Count > 0) backstory = pool[UnityEngine.Random.Range(0, pool.Count)];
            }
            catch (Exception e) { Plugin.Log.LogError(e); }
        }
    }

    [HarmonyPatch(typeof(HumanoidUtils), "SetBackground")]
    internal static class NoSameBackgroundPatch
    {
        static void Prefix(HumanoidInstance humanoid, ref Background background)
        {
            try
            {
                if (humanoid == null || background == null || background.GetID() != humanoid.Info.BackStoryId) return;
                string bad = background.GetID();
                var pool = NSEipix.Repository.Repository<BackgroundRepository, Background>.Instance.GetAllItems().Where(b => b != null && !b.HideInGame && b.GetID() != bad).ToList();
                if (pool.Count > 0) background = pool[UnityEngine.Random.Range(0, pool.Count)];
            }
            catch (Exception e) { Plugin.Log.LogError(e); }
        }
    }
}
