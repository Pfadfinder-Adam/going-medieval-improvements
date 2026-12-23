// GM Tweaks UI parts: runner, group bar, scroll windows for long lists, drag ghost.
using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Managers;
using NSEipix.Base;
using NSEipix.View.UI;
using NSMedieval.State;
using NSMedieval.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace GmTweaks
{
    internal class Runner : MonoBehaviour
    {
        private void Update()
        {
            try { Plugin.Tick(); } catch (Exception e) { Plugin.Log.LogError(e); }
            Formation.Tick();
            try { GroupBar.Tick(); } catch (Exception e) { Plugin.Log.LogError(e); }
        }
    }

    internal static class Ui
    {
        private static Font font;
        internal static Font Font
        {
            get
            {
                if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                return font;
            }
        }

        internal static int UiLayer { get { return LayerMask.NameToLayer("UI"); } }

        internal static GameObject Make(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = UiLayer;
            if (parent != null) go.transform.SetParent(parent, false);
            return go;
        }

        internal static Text Label(Transform parent, string text, int size)
        {
            var go = Make("Text", parent);
            var t = go.AddComponent<Text>();
            t.font = Font; t.fontSize = size; t.text = text; t.alignment = TextAnchor.MiddleCenter;
            t.color = Color.white; t.raycastTarget = false;
            var rt = (RectTransform)go.transform;
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            return t;
        }

        internal static void RefreshBar()
        {
            AccessTools.Method(typeof(WorkersViewManager), "NotifyListUpdate").Invoke(MonoSingleton<WorkersViewManager>.Instance, null);
        }

        // Card that follows the mouse while dragging: settler icon + name, on the top canvas.
        internal static GameObject MakeGhost(RectTransform source, HumanoidInstance h)
        {
            var canvas = source.GetComponentInParent<Canvas>().rootCanvas;
            var go = Make("GmTweaksGhost", canvas.transform);
            var rt = (RectTransform)go.transform;
            Vector3[] c = new Vector3[4];
            source.GetWorldCorners(c);
            rt.sizeDelta = new Vector2(source.rect.width, source.rect.height);
            rt.localScale = source.lossyScale.x > 0 && canvas.transform.lossyScale.x > 0 ? Vector3.one * (source.lossyScale.x / canvas.transform.lossyScale.x) : Vector3.one;
            rt.pivot = new Vector2(0.2f, 0.5f);
            var bg = go.AddComponent<Image>();
            bg.color = new Color(0.12f, 0.12f, 0.15f, 0.85f);
            bg.raycastTarget = false;
            var cg = go.AddComponent<CanvasGroup>();
            cg.blocksRaycasts = false; cg.interactable = false; cg.alpha = 0.95f;
            var iconGo = Make("Icon", go.transform);
            var icon = iconGo.AddComponent<Image>();
            icon.raycastTarget = false;
            try { icon.sprite = MonoSingleton<HumanoidIconManager>.Instance.GetCachedIcon(h); } catch { }
            var irt = (RectTransform)iconGo.transform;
            irt.anchorMin = new Vector2(0, 0); irt.anchorMax = new Vector2(0, 1);
            irt.pivot = new Vector2(0, 0.5f);
            irt.sizeDelta = new Vector2(source.rect.height, 0); irt.anchoredPosition = Vector2.zero;
            var t = Label(go.transform, h.Info.FirstName, 18);
            t.alignment = TextAnchor.MiddleLeft;
            ((RectTransform)t.transform).offsetMin = new Vector2(source.rect.height + 6, 0);
            go.transform.SetAsLastSibling();
            return go;
        }
    }

    // ---------------- Group bar in the top panel: [All] [1]..[9]. Left click = select, right click = save selected. ----------------
    internal class GroupButton : MonoBehaviour, IPointerClickHandler
    {
        public int Digit; // -1 = all
        public void OnPointerClick(PointerEventData e)
        {
            try
            {
                if (Digit < 0) { Plugin.SelectAll(); return; }
                if (e.button == PointerEventData.InputButton.Right) Plugin.SaveGroup(Digit);
                else if (e.button == PointerEventData.InputButton.Left) Plugin.SelectGroup(Digit);
            }
            catch (Exception ex) { Plugin.Log.LogError(ex); }
        }
    }

    internal static class GroupBar
    {
        private static GameObject root;
        private static RectTransform barRt;
        private static readonly Text[] labels = new Text[10];
        private static readonly Text[] allTexts = new Text[10];
        private static float nextPlace;
        private static string lastPlaceLog;
        private static TopLeftPanelView topLeft;

        internal static void Tick()
        {
            bool show = Plugin.EnableGroups.Value && InGame();
            if (show && root == null) Build();
            if (root != null && root.activeSelf != show) { root.SetActive(show); if (show) { Refresh(); nextPlace = 0; } }
            if (show && root != null && Time.unscaledTime >= nextPlace) { nextPlace = Time.unscaledTime + 0.5f; Place(); }
        }

        private static bool InGame()
        {
            if (!MonoSingleton<NSMedieval.UI.UIController>.IsInstantiated()) return false;
            var ui = MonoSingleton<NSMedieval.UI.UIController>.Instance;
            if (!ui.GameStarted || ui.HideUI) return false;
            if (!MonoSingleton<WorkersViewManager>.IsInstantiated()) return false;
            try { if (MonoSingleton<NSMedieval.WorldMap.WorldMap>.Instance.IsWorldMapVisible) return false; } catch { }
            return Plugin.Village() != null;
        }

        // Screen rect (pixels, origin bottom-left) of a game UI element.
        private static bool ScreenRect(RectTransform rt, out Rect r)
        {
            r = default(Rect);
            if (rt == null || !rt.gameObject.activeInHierarchy) return false;
            var canvas = rt.GetComponentInParent<Canvas>();
            if (canvas == null) return false;
            canvas = canvas.rootCanvas;
            Camera cam = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            Vector3[] c = new Vector3[4];
            rt.GetWorldCorners(c);
            Vector2 lo = RectTransformUtility.WorldToScreenPoint(cam, c[0]);
            Vector2 hi = RectTransformUtility.WorldToScreenPoint(cam, c[2]);
            r = Rect.MinMaxRect(lo.x, lo.y, hi.x, hi.y);
            return r.width > 1 && r.height > 1;
        }

        private static bool Union(IEnumerable<Component> items, out Rect u)
        {
            u = default(Rect); bool any = false;
            foreach (var it in items)
            {
                Rect r;
                if (it == null || !ScreenRect(it.transform as RectTransform, out r)) continue;
                u = any ? Rect.MinMaxRect(Math.Min(u.xMin, r.xMin), Math.Min(u.yMin, r.yMin), Math.Max(u.xMax, r.xMax), Math.Max(u.yMax, r.yMax)) : r;
                any = true;
            }
            return any;
        }

        // Bar = between the icon row right edge and the menu row right edge, same height as the icon row.
        private static void Place()
        {
            if (topLeft == null) topLeft = UnityEngine.Object.FindObjectOfType<TopLeftPanelView>();
            if (topLeft == null) { Fallback(); return; }
            var tr = Traverse.Create(topLeft);
            Rect icons = default(Rect), menu = default(Rect);
            var iconButtons = tr.Field("viewControlsButtons").GetValue<SoundButton[]>();
            var menuButtons = tr.Field("topLeftButtons").GetValue<SoundButton[]>();
            bool okIcons = iconButtons != null && Union(iconButtons.Cast<Component>(), out icons);
            if (!okIcons) okIcons = ScreenRect(tr.Field("viewControlsRect").GetValue<RectTransform>(), out icons);
            var menuAll = new List<Component>();
            if (menuButtons != null) menuAll.AddRange(menuButtons);
            foreach (var f in new[] { "workerJobsButton", "workerScheduleButton", "workerResearchButton", "workerManageButton", "overviewButton", "factionsButton", "objectivesButton", "worldButton", "travelButton", "leaveMapButton" })
            {
                var b = tr.Field(f).GetValue<SoundButton>();
                if (b != null) menuAll.Add(b);
            }
            bool okMenu = Union(menuAll, out menu);
            if (!okIcons || !okMenu) { Fallback(); return; }
            float gap = Math.Max(2f, icons.height * 0.12f);
            float left = icons.xMax + gap;
            float right = menu.xMax;
            if (right - left < icons.height * 5) right = left + icons.height * 9; // menu row too short: do not squeeze
            SetRect(left, icons.yMin, right - left, icons.height, gap * 0.6f);
            string log = string.Format("Group bar at x {0:0}-{1:0}, y {2:0}-{3:0} (screen {4}x{5})", left, right, icons.yMin, icons.yMax, Screen.width, Screen.height);
            if (log != lastPlaceLog) { lastPlaceLog = log; Plugin.Log.LogInfo(log); }
        }

        private static void Fallback()
        {
            float k = Screen.height / 1080f;
            SetRect(Plugin.BarX.Value * k, Screen.height - (Plugin.BarY.Value + 30) * k, 340 * k, 30 * k, 3 * k);
        }

        private static void SetRect(float x, float y, float w, float h, float spacing)
        {
            barRt.anchoredPosition = new Vector2(x, y);
            barRt.sizeDelta = new Vector2(w, h);
            barRt.GetComponent<HorizontalLayoutGroup>().spacing = spacing;
            int size = Math.Max(10, (int)(h * 0.55f));
            foreach (var t in allTexts) if (t != null) t.fontSize = size;
        }

        private static void Build()
        {
            root = new GameObject("GmTweaksGroupBar", typeof(RectTransform));
            root.layer = Ui.UiLayer;
            UnityEngine.Object.DontDestroyOnLoad(root);
            var canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 50;
            var scaler = root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize; // we place in screen pixels
            scaler.scaleFactor = 1f;
            root.AddComponent<GraphicRaycaster>();

            var bar = Ui.Make("Bar", root.transform);
            barRt = (RectTransform)bar.transform;
            barRt.anchorMin = barRt.anchorMax = Vector2.zero;
            barRt.pivot = Vector2.zero;
            var lg = bar.AddComponent<HorizontalLayoutGroup>();
            lg.childForceExpandWidth = true; lg.childForceExpandHeight = true;
            lg.childControlWidth = true; lg.childControlHeight = true;

            allTexts[0] = AddButton(bar.transform, -1, "All", 1.6f);
            for (int d = 1; d <= 9; d++) { labels[d] = AddButton(bar.transform, d, d.ToString(), 1f); allTexts[d] = labels[d]; }
            Fallback();
            Refresh();
        }

        private static Text AddButton(Transform parent, int digit, string text, float weight)
        {
            var go = Ui.Make("G" + digit, parent);
            var img = go.AddComponent<Image>();
            img.color = new Color(0.1f, 0.1f, 0.13f, 0.85f);
            var le = go.AddComponent<LayoutElement>();
            le.flexibleWidth = weight; le.preferredWidth = 0; le.minWidth = 0;
            go.AddComponent<GroupButton>().Digit = digit;
            return Ui.Label(go.transform, text, 17);
        }

        internal static void Refresh()
        {
            if (root == null) return;
            for (int d = 1; d <= 9; d++)
                if (labels[d] != null) labels[d].color = Plugin.HasGroup(d) ? new Color(1f, 0.82f, 0.3f) : new Color(0.6f, 0.6f, 0.6f);
        }
    }

    // ---------------- Scroll window for long pooled lists (wheel over the list) ----------------
    internal class ListWindow : MonoBehaviour
    {
        public List<GameObject> Items = new List<GameObject>();
        public int Offset;
        public int Visible = int.MaxValue;
        public bool Vertical = true;

        public void Apply()
        {
            int max = Math.Max(0, Items.Count - Visible);
            Offset = Mathf.Clamp(Offset, 0, max);
            for (int i = 0; i < Items.Count; i++)
                if (Items[i] != null) Items[i].SetActive(i >= Offset && i < Offset + Visible);
        }

        public void EnsureVisible(int index)
        {
            if (index < Offset) Offset = index;
            else if (index >= Offset + Visible) Offset = index - Visible + 1;
        }

        private void Update()
        {
            if (Items.Count <= Visible) return;
            float wheel = Input.mouseScrollDelta.y;
            if (Mathf.Approximately(wheel, 0f)) return;
            var rt = transform as RectTransform;
            var canvas = GetComponentInParent<Canvas>();
            Camera cam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            if (!RectTransformUtility.RectangleContainsScreenPoint(rt, Input.mousePosition, cam)) return;
            Offset += wheel > 0 ? -1 : 1;
            Apply();
        }

        internal static ListWindow For(Component group)
        {
            return group.GetComponent<ListWindow>() ?? group.gameObject.AddComponent<ListWindow>();
        }
    }

    // Character creation: settler tabs list must not run under the Reroll/Back buttons.
    [HarmonyPatch(typeof(CharactersView), "UpdateTabs")]
    internal static class CharacterTabsPatch
    {
        static void Postfix(CharactersView __instance, int selectedIndex)
        {
            try
            {
                var tr = Traverse.Create(__instance);
                var group = tr.Field("workerTabGroup").GetValue<LayoutGroupView>();
                var tabs = tr.Field("workerTabs").GetValue<List<LayoutGroupItemView>>();
                var button = tr.Field("reRollAllButton").GetValue<Component>();
                if (group == null || tabs == null) return;
                var items = tabs.Where(t => t != null && t.gameObject.activeSelf).Select(t => t.gameObject).ToList();
                var w = ListWindow.For(group);
                w.Vertical = true;
                w.Items = items;
                w.Visible = int.MaxValue;
                w.Apply();
                if (items.Count < 2 || button == null) return;
                LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)group.transform);
                Vector3[] a = new Vector3[4], b = new Vector3[4], btn = new Vector3[4];
                ((RectTransform)items[0].transform).GetWorldCorners(a);
                ((RectTransform)items[1].transform).GetWorldCorners(b);
                ((RectTransform)button.transform).GetWorldCorners(btn);
                float step = a[1].y - b[1].y;          // top of item0 - top of item1
                float space = a[1].y - btn[1].y;       // from list top to button top
                if (step <= 0.01f) return;
                w.Visible = Math.Max(1, (int)Math.Floor(space / step));
                w.EnsureVisible(selectedIndex);
                w.Apply();
            }
            catch (Exception e) { Plugin.Log.LogError(e); }
        }
    }

    // Start summary: settler icons row must stay inside its frame.
    [HarmonyPatch(typeof(GameStartSummaryView), "SetVillage")]
    internal static class SummaryRowPatch
    {
        static void Postfix(GameStartSummaryView __instance)
        {
            try
            {
                var tr = Traverse.Create(__instance);
                var group = tr.Field("workersGroup").GetValue<LayoutGroupView>();
                var views = tr.Field("workerViews").GetValue<List<BasicLayoutItemView>>();
                if (group == null || views == null) return;
                var items = views.Where(t => t != null && t.gameObject.activeSelf).Select(t => t.gameObject).ToList();
                var w = ListWindow.For(group);
                w.Vertical = false;
                w.Items = items;
                w.Offset = 0;
                w.Visible = int.MaxValue;
                w.Apply();
                if (items.Count < 2) return;
                LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)group.transform);
                Vector3[] a = new Vector3[4], b = new Vector3[4];
                ((RectTransform)items[0].transform).GetWorldCorners(a);
                ((RectTransform)items[1].transform).GetWorldCorners(b);
                float step = b[0].x - a[0].x;
                if (step <= 0.01f) return;
                // right edge = nearest ancestor that is narrower than the row
                float right = float.MaxValue;
                Vector3[] p = new Vector3[4];
                var t2 = group.transform.parent;
                for (int i = 0; i < 4 && t2 != null; i++, t2 = t2.parent)
                {
                    var prt = t2 as RectTransform;
                    if (prt == null) continue;
                    prt.GetWorldCorners(p);
                    if (p[2].x > a[0].x + step) right = Math.Min(right, p[2].x);
                }
                if (right == float.MaxValue) return;
                w.Visible = Math.Max(1, (int)Math.Floor((right - a[0].x - step * 0.3f) / step));
                w.Apply();
            }
            catch (Exception e) { Plugin.Log.LogError(e); }
        }
    }
}
