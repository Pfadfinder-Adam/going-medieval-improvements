// GM Tweaks: Backstory / Background / Pseudonym popup in character creation.
// - window about 2x bigger, the character picture is hidden, own card layout (one width, row height per row),
// - card: name + "Cost: N" on one line, then 2 columns skills | job preferences, smaller font (no story text), tooltips off,
// - the game's "more info" help panel is hidden while the list is open (it covered the window),
// - the scrollbar is a full-height strip on the right edge of the window, the list leaves room for it,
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
            public RectTransform Bar;
            public Vector2 BarAMin, BarAMax, BarPivot, BarPos, BarSize;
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
            return title == loc.GetText("menu_backstory") || title == loc.GetText("menu_background") || IsPseudonymList(title);
        }

        // Pseudonym list (same look as traits). Items have skills, job prefs and cost too
        // (HumanoidUtils.GetPseudonymTooltipLines, showCharacterPoints: true). First item = "None" (no lines).
        internal static bool IsPseudonymList(string title)
        {
            return !string.IsNullOrEmpty(title) && title == UiUtils.Localize.GetText("menu_pseudonym");
        }

        // The popup view can be destroyed (scene change) while our state is still saved:
        // then drop the stale state, so a new view is not left with its grid turned off.
        private static ListPopupView lastView;
        private static void ForgetIfOtherView(ListPopupView view)
        {
            if ((object)lastView != null && !ReferenceEquals(lastView, view))
            {
                if (lastView != null) Restore(lastView); // other view still alive: put it back
                saved = null; layoutOff = null; savedTexts.Clear(); savedCards.Clear(); offTooltips.Clear(); columnTitles.Clear();
            }
            lastView = view;
        }

        internal static void Apply(ListPopupView view, ListPopupData data)
        {
            ForgetIfOtherView(view);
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

                // the game's help panel ("Hide more info") sits over the big window: hide it while the list is open
                foreach (var info in UnityEngine.Object.FindObjectsOfType<NSEipix.View.UI.MoreInfoPanel>())
                    if (info != null && info.gameObject.activeSelf) { info.gameObject.SetActive(false); saved.Hidden.Add(info.gameObject); }

                // list fills the window below the title; scrollbar = strip on the right edge, full list height
                var bar = scroll != null && scroll.verticalScrollbar != null ? (RectTransform)scroll.verticalScrollbar.transform : null;
                if (bar != null && scrollRt != null && !bar.IsChildOf(scrollRt))
                {
                    saved.Bar = bar;
                    saved.BarAMin = bar.anchorMin; saved.BarAMax = bar.anchorMax; saved.BarPivot = bar.pivot;
                    saved.BarPos = bar.anchoredPosition; saved.BarSize = bar.sizeDelta;
                }
                // header (title + close button) as wide as the window
                var header = title != null ? title.transform.parent as RectTransform : null;
                if (header != null && header != panel && header.parent == panel)
                {
                    saved.Header = header;
                    saved.HeaderAMin = header.anchorMin; saved.HeaderAMax = header.anchorMax; saved.HeaderPivot = header.pivot;
                    saved.HeaderPos = header.anchoredPosition; saved.HeaderSize = header.sizeDelta;
                }
                PlaceParts(panel, title, scrollRt);
            }

            // own layout: grid off, one card width for all (as small as content allows),
            // row height = tallest card in that row
            var groupRt = (RectTransform)group.transform;
            LayoutRebuilder.ForceRebuildLayoutImmediate(scrollRt != null ? scrollRt : groupRt);
            float areaW = scroll != null && scroll.viewport != null ? scroll.viewport.rect.width : groupRt.rect.width;
            if (grid == null) return;
            var fitter = group.GetComponent<ContentSizeFitter>();
            if (layoutOff == null)
            {
                layoutOff = new LayoutOff { Grid = grid, Fitter = fitter, GridOn = grid.enabled, FitterOn = fitter != null && fitter.enabled, Group = groupRt, GroupSize = groupRt.sizeDelta };
            }
            grid.enabled = false;
            if (fitter != null) fitter.enabled = false;

            const float mx = 8f, my = 3f, gap = 12f;
            string otherId = OtherSlotId(data.Title);
            var active = buttons.Where(b => b != null && b.gameObject.activeSelf).ToList();
            var items = data.ListItems ?? new List<ListPopupItemData>();
            var cards = new List<KeyValuePair<ButtonLayoutItemView, TMP_Text>>();
            var parsed = new List<Card>();
            float half = 0f, headW = 0f;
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
                var brt = (RectTransform)b.transform;
                if (!savedCards.ContainsKey(brt))
                    savedCards[brt] = new SavedRect { AMin = brt.anchorMin, AMax = brt.anchorMax, Pivot = brt.pivot, Pos = brt.anchoredPosition, Size = brt.sizeDelta };
                var st = savedTexts[text];
                text.richText = true;
                text.enableAutoSizing = false;
                text.fontSize = st.Size * 0.85f; // smaller text = smaller cards
                text.enableWordWrapping = false;
                text.alignment = TextAlignmentOptions.TopLeft;
                text.margin = Vector4.zero; // measure without margins
                var textRt = (RectTransform)text.transform;
                textRt.anchorMin = Vector2.zero; textRt.anchorMax = Vector2.one; textRt.offsetMin = Vector2.zero; textRt.offsetMax = Vector2.zero;
                bool inOther = otherId != null && b.GetId == otherId;
                var c = Parse(item.LocalizedName ?? b.GetId, item.TooltipLines, inOther);
                foreach (var l in c.Skills) half = Math.Max(half, text.GetPreferredValues(l).x);
                foreach (var l in c.Prefs) half = Math.Max(half, text.GetPreferredValues(l).x);
                headW = Math.Max(headW, text.GetPreferredValues(c.Head + (c.Cost != null ? "<size=110%>Cost: <b>" + c.Cost + "</b></size>" : "")).x + gap);
                if (inOther) b.Button.interactable = false;
                var tip = b.TooltipNew;
                if (tip != null && tip.enabled) { tip.enabled = false; offTooltips.Add(tip); }
                cards.Add(new KeyValuePair<ButtonLayoutItemView, TMP_Text>(b, text));
                parsed.Add(c);
            }
            float inner = Math.Max(2f * half + gap, headW);
            float W = (float)Math.Ceiling(inner + 2f * mx + 2f);
            float sx = Math.Max(grid.spacing.x, 6f), sy = grid.spacing.y;
            // window fits the content: width = 2 cards + gap + small edge, at most 90% of the screen
            if (scroll != null && scroll.viewport != null && panel.lossyScale.x > 0f)
            {
                float want = 2f * W + sx + 8f;
                float extra = areaW - want;
                if (Math.Abs(extra) > 1f)
                {
                    var canvasRt2 = (RectTransform)panel.GetComponentInParent<Canvas>().rootCanvas.transform;
                    float maxPanelW = canvasRt2.rect.width * 0.9f * (canvasRt2.lossyScale.x / panel.lossyScale.x);
                    float extraPanel = extra * scroll.viewport.lossyScale.x / panel.lossyScale.x;
                    float newW = Math.Min(panel.rect.width - extraPanel, maxPanelW);
                    panel.sizeDelta = new Vector2(panel.sizeDelta.x + (newW - panel.rect.width), panel.sizeDelta.y);
                    CenterOnScreen(panel, canvasRt2);
                    PlaceParts(panel, title, scrollRt);
                    LayoutRebuilder.ForceRebuildLayoutImmediate(scrollRt != null ? scrollRt : groupRt);
                    areaW = scroll.viewport.rect.width;
                }
            }
            // two independent columns: left = traits that are BackStory in the vanilla game,
            // right = vanilla Background; each column stacks its own cards with their own heights
            float left = Math.Max(0f, (areaW - (2f * W + sx)) / 2f);
            float[] colY = { grid.padding.top, grid.padding.top };
            var font = cards.Count > 0 ? cards[0].Value : null;
            bool pseudo = IsPseudonymList(data.Title);
            if (font != null && !pseudo)
            {
                string[] titles = { UiUtils.Localize.GetText("menu_backstory"), UiUtils.Localize.GetText("menu_background") };
                for (int k = 0; k < 2; k++)
                {
                    var go = new GameObject("GmTweaksColumnTitle" + k, typeof(RectTransform));
                    go.transform.SetParent(groupRt, false);
                    var t = go.AddComponent<TextMeshProUGUI>();
                    t.font = font.font; t.fontSharedMaterial = font.fontSharedMaterial; t.color = font.color;
                    t.fontSize = font.fontSize * 1.15f; t.fontStyle = FontStyles.Bold; t.richText = false;
                    t.alignment = TextAlignmentOptions.Center; t.enableWordWrapping = false; t.raycastTarget = false;
                    t.text = titles[k];
                    float th = (float)Math.Ceiling(t.GetPreferredValues(titles[k]).y + 4f);
                    var rt = (RectTransform)go.transform;
                    rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f); rt.pivot = new Vector2(0f, 1f);
                    rt.sizeDelta = new Vector2(W, th);
                    rt.anchoredPosition = new Vector2(left + k * (W + sx), -colY[k]);
                    colY[k] += th + sy;
                    columnTitles.Add(go);
                }
            }
            var vanillaBackStory = pseudo ? null : VanillaIds("BackStory");
            int[] count = { 0, 0 }; int unknown = 0;
            // card heights first (pseudonyms need them to split the list into two columns)
            var hs = new float[cards.Count];
            float sumH = 0f;
            for (int i = 0; i < cards.Count; i++)
            {
                var text = cards[i].Value;
                // height without the zero-height "Cost" line (it made cards ~1 line too tall)
                hs[i] = (float)Math.Ceiling(text.GetPreferredValues(BuildText(parsed[i], false), inner, 0f).y + 2f * my + 6f);
                sumH += hs[i] + sy;
                text.margin = new Vector4(mx, my, mx, my);
                text.enableWordWrapping = true;
                text.text = BuildText(parsed[i], true);
            }
            // pseudonyms: no two origins -> list order kept top to bottom, left column first ("None" stays first),
            // switch to the right column at about half of the total height
            float accH = 0f; int pcol = 0;
            for (int i = 0; i < cards.Count; i++)
            {
                string id = cards[i].Key.GetId;
                int col;
                if (pseudo)
                {
                    if (pcol == 0 && accH > 0f && accH + (hs[i] + sy) / 2f > sumH / 2f) pcol = 1;
                    accH += hs[i] + sy;
                    col = pcol;
                }
                else
                {
                    col = vanillaBackStory.Contains(id) ? 0 : 1;
                    if (!vanillaBackStory.Contains(id) && !VanillaIds("Background").Contains(id)) unknown++;
                }
                float h = hs[i];
                var brt = (RectTransform)cards[i].Key.transform;
                brt.anchorMin = brt.anchorMax = new Vector2(0f, 1f);
                brt.pivot = new Vector2(0f, 1f);
                brt.sizeDelta = new Vector2(W, h);
                brt.anchoredPosition = new Vector2(left + col * (W + sx), -colY[col]);
                colY[col] += h + sy;
                count[col]++;
            }
            float total = Math.Max(colY[0], colY[1]) - sy + grid.padding.bottom;
            groupRt.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, total);
            if (!loggedLayout) { loggedLayout = true; Plugin.Log.LogInfo("[popup] layout areaW=" + areaW + " W=" + W + " half=" + half + " headW=" + headW + " left=" + left + " backstory=" + count[0] + " background=" + count[1] + " unknown(put right)=" + unknown + " total=" + total); }
            if (scroll != null) scroll.verticalNormalizedPosition = 1f;
        }

        private class Card { public string Head; public string Cost; public List<string> Skills = new List<string>(); public List<string> Prefs = new List<string>(); }
        private class SavedRect { public Vector2 AMin, AMax, Pivot, Pos, Size; }
        private class LayoutOff { public GridLayoutGroup Grid; public ContentSizeFitter Fitter; public bool GridOn, FitterOn; public RectTransform Group; public Vector2 GroupSize; }
        private static readonly Dictionary<RectTransform, SavedRect> savedCards = new Dictionary<RectTransform, SavedRect>();
        private static LayoutOff layoutOff;
        private static readonly List<GameObject> columnTitles = new List<GameObject>();
        private static readonly Dictionary<string, HashSet<string>> vanillaIds = new Dictionary<string, HashSet<string>>();

        // ids of the game's own Worker\<file>.json (StreamingAssets): tells where a trait comes from,
        // also when the GM Shared Traits mod has copied it into the other list
        private static HashSet<string> VanillaIds(string file)
        {
            HashSet<string> set;
            if (vanillaIds.TryGetValue(file, out set)) return set;
            set = new HashSet<string>();
            try
            {
                string path = System.IO.Path.Combine(System.IO.Path.Combine(Application.streamingAssetsPath, "Worker"), file + ".json");
                foreach (Match m in Regex.Matches(System.IO.File.ReadAllText(path), "\"id\"\\s*:\\s*\"([^\"]+)\""))
                    set.Add(m.Groups[1].Value);
                Plugin.Log.LogInfo("[popup] vanilla " + file + ".json ids=" + set.Count);
            }
            catch (Exception e) { Plugin.Log.LogWarning("[popup] cannot read vanilla " + file + ".json: " + e.Message); }
            vanillaIds[file] = set;
            return set;
        }
        private static bool loggedLayout;

        private static readonly Regex Number = new Regex(@"-?\d+");

        // Compact card: name left + "Cost: N" right on the first line,
        // then a 2-column table: skills left, job preferences right (same order as the game tooltip).
        private static Card Parse(string name, List<string> lines, bool inOther)
        {
            var c = new Card();
            var head = new StringBuilder();
            head.Append("<size=110%><b>").Append(name).Append("</b></size>");
            if (inOther) head.Append("  <color=#e0a040>(in other slot)</color>");
            c.Head = head.ToString();
            if (lines == null) return c;
            var clean = lines.Select(l => StyleTag.Replace(l ?? "", "").Trim()).ToList();
            // clean[1] = story text: not shown (cards only name + effects)
            string cost = null; string prefTitle = null;
            bool inPrefs = false;
            for (int i = 2; i < clean.Count; i++)
            {
                string l = clean[i];
                if (l.Length == 0) { inPrefs = true; continue; }          // "\n" line before job preferences
                if (i == clean.Count - 1) { cost = l; break; }            // last line = creation point cost
                if (inPrefs && prefTitle == null) { prefTitle = l; continue; }
                if (inPrefs) c.Prefs.Add(l.TrimEnd(',', ' ')); else c.Skills.Add(l);
            }
            if (cost != null)
            {
                var m = Number.Matches(Regex.Replace(cost, "<[^>]*>", ""));
                if (m.Count > 0) c.Cost = m[m.Count - 1].Value;
            }
            return c;
        }

        private static string BuildText(Card c, bool withCost)
        {
            var sb = new StringBuilder();
            if (c.Cost != null && withCost)
                // TMP trick: left part, zero line height, then right-aligned part on the same line
                sb.Append("<align=left>").Append(c.Head).Append("<line-height=0>\n<align=right><size=110%>Cost: <b>").Append(c.Cost).Append("</b></size><line-height=100%>\n<align=left>");
            else
                sb.Append(c.Head).Append("\n");
            int rows = Math.Max(c.Skills.Count, c.Prefs.Count);
            for (int r = 0; r < rows; r++)
            {
                if (r > 0) sb.Append("\n");
                if (r < c.Skills.Count) sb.Append(c.Skills[r]);
                if (r < c.Prefs.Count) sb.Append("<pos=50%>").Append(c.Prefs[r]);
            }
            return sb.ToString().TrimEnd('\n');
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
            foreach (var kv in savedCards)
            {
                var r = kv.Key; if (r == null) continue;
                r.anchorMin = kv.Value.AMin; r.anchorMax = kv.Value.AMax; r.pivot = kv.Value.Pivot; r.sizeDelta = kv.Value.Size; r.anchoredPosition = kv.Value.Pos;
            }
            savedCards.Clear();
            foreach (var go in columnTitles) if (go != null) { go.SetActive(false); UnityEngine.Object.Destroy(go); }
            columnTitles.Clear();
            if (layoutOff != null)
            {
                if (layoutOff.Group != null) layoutOff.Group.sizeDelta = layoutOff.GroupSize;
                if (layoutOff.Grid != null) layoutOff.Grid.enabled = layoutOff.GridOn;
                if (layoutOff.Fitter != null) layoutOff.Fitter.enabled = layoutOff.FitterOn;
                layoutOff = null;
            }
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
            if (saved.Bar != null)
            {
                var b = saved.Bar;
                b.anchorMin = saved.BarAMin; b.anchorMax = saved.BarAMax; b.pivot = saved.BarPivot;
                b.anchoredPosition = saved.BarPos; b.sizeDelta = saved.BarSize;
            }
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

        // header on top, full width; scrollbar strip on the right edge; list fills the rest
        private static void PlaceParts(RectTransform panel, TMP_Text title, RectTransform scrollRt)
        {
            Vector3[] pc = new Vector3[4]; panel.GetWorldCorners(pc);
            var header = saved.Header;
            if (header != null)
            {
                Vector3[] hc = new Vector3[4]; header.GetWorldCorners(hc);
                float hh = hc[1].y - hc[0].y;
                SetWorldRect(header, new Vector3(pc[0].x, pc[1].y - hh, 0), new Vector3(pc[2].x, pc[1].y, 0));
            }
            if (scrollRt == null) return;
            float pad = 12f * panel.lossyScale.x;
            float top = pc[1].y - pad;
            if (title != null)
            {
                Vector3[] tc = new Vector3[4]; ((RectTransform)title.transform).GetWorldCorners(tc);
                top = Math.Min(top, tc[0].y - pad * 0.5f);
            }
            float right = pc[2].x - pad;
            var bar = saved.Bar;
            if (bar != null)
            {
                float barW = Math.Max(16f * panel.lossyScale.x, bar.rect.width * bar.lossyScale.x);
                SetWorldRect(bar, new Vector3(right - barW, pc[0].y + pad, 0), new Vector3(right, top, 0));
                right -= barW + pad * 0.5f;
            }
            SetWorldRect(scrollRt, new Vector3(pc[0].x + pad, pc[0].y + pad, 0), new Vector3(right, top, 0));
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

    // appearance / perks lists use the same window: put it back to the game's look
    [HarmonyPatch(typeof(ListPopupView), "OnShowAppearanceEditList")]
    internal static class TraitPopupAppearancePatch
    {
        static void Postfix(ListPopupView __instance)
        {
            try { TraitPopup.Restore(__instance); } catch (Exception e) { Plugin.Log.LogError(e); }
        }
    }

    [HarmonyPatch(typeof(ListPopupView), "OnShowPerksPopupList")]
    internal static class TraitPopupPerksPatch
    {
        static void Postfix(ListPopupView __instance)
        {
            try { TraitPopup.Restore(__instance); } catch (Exception e) { Plugin.Log.LogError(e); }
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
