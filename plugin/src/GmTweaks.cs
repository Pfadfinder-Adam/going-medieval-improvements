// GM Tweaks - BepInEx 5 plugin for Going Medieval 1.2.24.
// 1) Speed x8: press the "Faster" key (3) again while at x4. Press 3 again to go back to x4.
// 2) Settler groups: Ctrl+digit = remember selected settlers, Shift+digit = select them
//    (Shift+digit twice fast = camera follows the group). Digit binds of the game are blocked while Ctrl/Shift is held.
// 0) Scenario editor: settler count up to MaxSettlers (default 50) instead of 10.
// 3) Left settler bar: drag a card up/down to change the order. Order is kept per village.
// Groups and order are kept in BepInEx/config/gm_tweaks_data.txt (the game save is not changed).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using Managers;
using NSMedieval.Manager;
using NSMedieval.State;
using NSMedieval.UI;
using NSMedieval.UI.Utils;
using NSMedieval.View;
using NSEipix.Base;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace GmTweaks
{
    [BepInPlugin("pfadfinder.gmtweaks", "GM Tweaks", "0.9.0")]
    public class Plugin : BaseUnityPlugin
    {
        internal static Plugin Instance;
        internal static ConfigEntry<float> FastestSpeed;
        internal static ConfigEntry<bool> EnableGroups;
        internal static ConfigEntry<int> MaxSettlers;
        internal static ConfigEntry<int> MaxMapSize;
        internal static ConfigEntry<bool> EnableDragOrder;
        internal static ConfigEntry<float> BarX;
        internal static ConfigEntry<float> BarY;
        internal static ConfigEntry<bool> TraceGoals;
        internal static ConfigEntry<bool> TraceActions;
        internal static ConfigEntry<bool> SameFrameActions, SameFrameGoals, InlineInit, ScaleDelay;
        internal static ConfigEntry<float> FailMemorySeconds;
        internal static ConfigEntry<int> MaxSteps;
        internal static ConfigEntry<string> Scope, MaterialFactors;
        internal static ConfigEntry<bool> ProfileUpdates, MaterialWarmthOn, BattleKitOn, CapUnderHelmet, FastPaths, SortMaterials, PathCache, PathCorridor;
        internal static ConfigEntry<float> PathCacheSeconds, PrayThreshold;
        internal static ConfigEntry<int> PathThreads, MinutesInHour, FreezeMs;
        internal static ConfigEntry<bool> PetHaulButton, PetHaulCheckboxOn, StabilityDigits, HoldGroundStandStill, DrawRank;
        internal static ConfigEntry<int> RoofMaxWidth, RoofMaxLength;
        internal static string DataFile;
        internal static BepInEx.Logging.ManualLogSource Log;

        // village folder -> group digit -> settler unique ids
        internal static readonly Dictionary<string, Dictionary<int, List<int>>> Groups = new Dictionary<string, Dictionary<int, List<int>>>();
        // village folder -> settler unique ids in bar order
        internal static readonly Dictionary<string, List<int>> Orders = new Dictionary<string, List<int>>();

        private static float lastSelectTime;
        private static int lastSelectDigit = -1;

        private void Awake()
        {
            Instance = this;
            Log = Logger;
            FastestSpeed = Config.Bind("Speed", "FastestSpeed", 8f, "Speed of the extra step after x4 (1..20, game limit 20).");
            MaxMapSize = Config.Bind("Map", "MaxMapSize", 317, "Largest map side the game reserves memory for at start (game: 266). Must be >= the biggest map size you use.");
            MaxSettlers = Config.Bind("Scenario", "MaxSettlers", 50, "Max settlers in the scenario editor (game: 10).");
            EnableGroups = Config.Bind("Groups", "Enable", true, "Ctrl+digit = save group, Shift+digit = select group.");
            BarX = Config.Bind("Groups", "BarX", 545f, "Group bar left edge, px at 1920x1080.");
            BarY = Config.Bind("Groups", "BarY", 36f, "Group bar top edge, px at 1920x1080.");
            EnableDragOrder = Config.Bind("SettlerBar", "EnableDragOrder", true, "Drag settler cards in the left bar to reorder.");
            TraceGoals = Config.Bind("Diag", "TraceGoals", true, "Write settler goal events to BepInEx/gm_goal_trace.csv (measure the pause between tasks).");
            TraceActions = Config.Bind("Diag", "TraceActions", true, "Also write every action start/end (more lines).");
            SameFrameActions = Config.Bind("FastAi", "SameFrameActions", true, "Settlers: run instant task steps in the same frame (no frame wait per step).");
            SameFrameGoals = Config.Bind("FastAi", "SameFrameGoals", true, "Settlers: pick and start the next task in the same frame the last one ended.");
            InlineInit = Config.Bind("FastAi", "InlineInit", true, "Settlers: run task search on the main thread instead of a worker thread (no wait for the result).");
            ScaleDelay = Config.Bind("FastAi", "ScaleDelay", true, "Settlers: no pause after a finished task; pause after a failed task = 0.5 game s (game: 0.5 real s).");
            FailMemorySeconds = Config.Bind("FastAi", "FailMemorySeconds", 3f, "Settlers: skip a task that just failed to start for this many game seconds (0 = off).");
            Scope = Config.Bind("FastAi", "Scope", "All", new ConfigDescription("Who gets the fast AI: Settlers, SettlersAnimals, or All (also enemies, raiders, traders, NPCs).", new AcceptableValueList<string>("Settlers", "SettlersAnimals", "All")));
            MaterialWarmthOn = Config.Bind("Warmth", "MaterialWarmth", true, "Clothing warmth depends on its material (needs game restart).");
            MaterialFactors = Config.Bind("Warmth", "MaterialFactors", MaterialWarmth.Default, "material=factor list. Cold protection x factor; summer cooling / factor. Needs game restart.");
            BattleKitOn = Config.Bind("BattleKit", "ArmorOnlyInDraft", true, "Settlers: armor and helmet stay in their slots, but their effects (speed penalty etc.) and look apply only while drafted.");
            SortMaterials = Config.Bind("Warmth", "SortMaterials", true, "Workshop allowed-materials list: best first (price multiplier, then warmth).");
            PathCache = Config.Bind("FastAi", "PathCache", false, "Reuse a recent path with the same start cell, end cell and walking rules, after checking every step.");
            PathCacheSeconds = Config.Bind("FastAi", "PathCacheSeconds", 30f, "How long (real seconds) a cached path may be reused.");
            PathCorridor = Config.Bind("FastAi", "PathCorridor", true, "Search cells only along the region route first; full search if that fails.");
            PrayThreshold = Config.Bind("Faith", "PrayThreshold", 50f, "Start a prayer only when faith is at or below this (game: any). 0 = game behaviour.");
            StabilityDigits = Config.Bind("Stability", "DigitsAtlas", true, "Stability view: own digit picture 0..6 when a mod raises max stability to 6 (game picture has 0..5, so 6 was drawn as a red 0).");
            ProfileUpdates = Config.Bind("Debug", "ProfileUpdates", false, "Time every Update of the game and log the 5 slowest in a frozen frame. Small cost. Off when not testing.");
            FreezeMs = Config.Bind("Debug", "FreezeMs", 250, "Log every frame longer than this (ms). 0 = off.");
            MinutesInHour = Config.Bind("Time", "MinutesInHour", 60, "Game minutes in one game hour (game: 52). 0 = keep game value. Restart needed.");
            PathThreads = Config.Bind("FastAi", "PathThreads", 8, "Path search threads (game: 4). Restart needed.");
            FastPaths = Config.Bind("FastAi", "FastPaths", true, "Path threads empty the whole path queue before they sleep (the game sleeps after every single path). Restart needed.");
            CapUnderHelmet = Config.Bind("BattleKit", "CapUnderHelmet", true, "Settlers can wear a cap/hood and a helmet at once (cap shown out of draft, helmet in draft; both warm).");
            MaxSteps = Config.Bind("FastAi", "MaxSteps", 16, "Max steps per settler per frame for the two same-frame options.");
            PetHaulCheckboxOn = Config.Bind("Animals", "PetHaulCheckbox", true, "Haul checkbox in the panel of a selected pet (copy of the Haul checkbox in Overview > Animals).");
            PetHaulButton = Config.Bind("Animals", "PetHaulButton", false, "Haul on/off button in the panel of a selected pet (same as the Haul checkbox in Overview > Animals).");
            RoofMaxWidth = Config.Bind("Roof", "MaxWidth", 20, "Widest roof, support to support (game: 12, max 60). 0 = game value.");
            RoofMaxLength = Config.Bind("Roof", "MaxLength", 41, "Longest roof in one drag (game: 21, max 100). 0 = game value.");
            HoldGroundStandStill = Config.Bind("Combat", "HoldGroundStandStill", true, "Settlers on Hold Ground stand still and hit only what they can reach (game: melee steps out up to 3 cells).");
            DrawRank = Config.Bind("Combat", "DrawRank", true, "Two or more drafted settlers selected: hold the right mouse button and pull a line, they stand along it (melee in front, ranged behind). Shift + right drag moves the camera as before.");
            DataFile = Path.Combine(Paths.ConfigPath, "gm_tweaks_data.txt");
            LoadData();
            var harmony = new Harmony("pfadfinder.gmtweaks"); harmony.PatchAll(typeof(Plugin).Assembly);
            if (ProfileUpdates.Value && FreezeMs.Value > 0) { try { FrameProfile.Install(harmony); } catch (Exception e) { Log.LogError("FrameProfile: " + e); } }
            if (FreezeMs.Value > 0) FreezeWatch.Start();
            // The BepInEx manager object can be destroyed by the game; keep our own hidden object for Update.
            var go = new GameObject("GmTweaksRunner");
            go.hideFlags = HideFlags.HideAndDontSave;
            DontDestroyOnLoad(go);
            go.AddComponent<Runner>();
            Log.LogInfo("GM Tweaks 0.9.0 loaded");
        }

        private void OnApplicationQuit() { GoalTrace.Close(); }

        internal static string Village()
        {
            try
            {
                var v = NSMedieval.GlobalSaveController.CurrentVillageData;
                return v == null ? null : v.FolderName;
            }
            catch { return null; }
        }

        internal static bool CtrlHeld() { return Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl); }
        internal static bool ShiftHeld() { return Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift); }

        internal static bool TypingInField()
        {
            var es = EventSystem.current;
            if (es == null || es.currentSelectedGameObject == null) return false;
            var go = es.currentSelectedGameObject;
            return go.GetComponent<InputField>() != null || go.GetComponent<TMPro.TMP_InputField>() != null;
        }

        internal static void Tick()
        {
            if (!EnableGroups.Value || TypingInField()) return;
            bool ctrl = CtrlHeld(), shift = ShiftHeld();
            if (!ctrl && !shift) return;
            for (int d = 0; d <= 9; d++)
            {
                if (!Input.GetKeyDown(KeyCode.Alpha0 + d)) continue;
                try
                {
                    Log.LogInfo((ctrl ? "Ctrl+" : "Shift+") + d);
                    if (ctrl) SaveGroup(d);
                    else SelectGroup(d);
                }
                catch (Exception e) { Log.LogError(e); }
            }
        }

        internal static IEnumerable<HumanoidView> SelectedSettlers()
        {
            if (!MonoSingleton<SelectableObjectManager>.IsInstantiated()) yield break;
            foreach (var o in MonoSingleton<SelectableObjectManager>.Instance.SelectedObjects.ToList())
            {
                var hv = o as HumanoidView;
                if (hv != null && hv.HumanoidInstance != null && MonoSingleton<WorkersViewManager>.Instance.Workers.Contains(hv.HumanoidInstance))
                    yield return hv;
            }
        }

        internal static void SaveGroup(int d)
        {
            string v = Village();
            if (v == null) return;
            var ids = SelectedSettlers().Select(h => h.HumanoidInstance.UniqueId).ToList();
            Dictionary<int, List<int>> g;
            if (!Groups.TryGetValue(v, out g)) Groups[v] = g = new Dictionary<int, List<int>>();
            if (ids.Count == 0) g.Remove(d); else g[d] = ids;
            GroupBar.Refresh();
            SaveData();
            Log.LogInfo("Group " + d + " = " + ids.Count + " settlers");
        }

        internal static void SelectGroup(int d)
        {
            string v = Village();
            Dictionary<int, List<int>> g;
            List<int> ids;
            if (v == null || !Groups.TryGetValue(v, out g) || !g.TryGetValue(d, out ids)) return;
            var mgr = MonoSingleton<SelectableObjectManager>.Instance;
            bool again = lastSelectDigit == d && Time.unscaledTime - lastSelectTime < 0.4f;
            lastSelectDigit = d; lastSelectTime = Time.unscaledTime;
            if (again) { mgr.FollowSelected(); return; }
            SelectWhere(h => ids.Contains(h.UniqueId));
        }

        internal static bool HasGroup(int d)
        {
            string v = Village();
            Dictionary<int, List<int>> g;
            return v != null && Groups.TryGetValue(v, out g) && g.ContainsKey(d);
        }

        internal static void SelectAll() { SelectWhere(h => true); }

        private static readonly MethodInfo SelectMethod = AccessTools.Method(typeof(SelectableObject), "Select");

        internal static void SelectWhere(Func<HumanoidInstance, bool> pick)
        {
            var mgr = MonoSingleton<SelectableObjectManager>.Instance;
            mgr.DeselectAll();
            foreach (var h in MonoSingleton<WorkersViewManager>.Instance.Workers.ToList())
            {
                if (h == null || h.HasDisposed || h.IsInIncognitoMode() || !pick(h)) continue;
                var view = h.GetAgentView<HumanoidView>();
                if (view != null) SelectMethod.Invoke(view, null); // same call as box selection
            }
        }

        // ---- data file: lines "O<TAB>village<TAB>id,id" and "G<TAB>village<TAB>digit<TAB>id,id"
        private static void LoadData()
        {
            try
            {
                if (!File.Exists(DataFile)) return;
                foreach (var line in File.ReadAllLines(DataFile))
                {
                    var p = line.Split('\t');
                    if (p.Length >= 3 && p[0] == "O") Orders[p[1]] = ParseIds(p[2]);
                    else if (p.Length >= 4 && p[0] == "G")
                    {
                        Dictionary<int, List<int>> g;
                        if (!Groups.TryGetValue(p[1], out g)) Groups[p[1]] = g = new Dictionary<int, List<int>>();
                        g[int.Parse(p[2])] = ParseIds(p[3]);
                    }
                }
            }
            catch (Exception e) { Log.LogError("data load: " + e); }
        }

        private static List<int> ParseIds(string s)
        {
            return s.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToList();
        }

        internal static void SaveData()
        {
            try
            {
                var lines = new List<string>();
                foreach (var o in Orders) lines.Add("O\t" + o.Key + "\t" + string.Join(",", o.Value.Select(i => i.ToString()).ToArray()));
                foreach (var v in Groups)
                    foreach (var g in v.Value)
                        lines.Add("G\t" + v.Key + "\t" + g.Key + "\t" + string.Join(",", g.Value.Select(i => i.ToString()).ToArray()));
                File.WriteAllLines(DataFile, lines.ToArray());
            }
            catch (Exception e) { Log.LogError("data save: " + e); }
        }
    }

    // ---------------- Scenario editor: settler count cap ----------------
    [HarmonyPatch(typeof(NSMedieval.UI.ScenarioEditor.ScenarioEditIntView), nameof(NSMedieval.UI.ScenarioEditor.ScenarioEditIntView.SetDefaults),
        new Type[] { typeof(string), typeof(NSEipix.Model.IntRange), typeof(int), typeof(string) })]
    internal static class SettlerCapPatch
    {
        static void Prefix(string label, ref NSEipix.Model.IntRange minMaxRange)
        {
            if (minMaxRange == null || minMaxRange.Max != 10) return;
            if (!MonoSingleton<NSMedieval.Controllers.LocalizationController>.IsInstantiated()) return;
            if (label != MonoSingleton<NSMedieval.Controllers.LocalizationController>.Instance.GetText("number_of_villagers")) return;
            minMaxRange = new NSEipix.Model.IntRange(minMaxRange.Min, Math.Max(10, Plugin.MaxSettlers.Value));
        }
    }

    // ---------------- Bigger maps: reserve memory before the game sizes its static arrays ----------------
    [HarmonyPatch(typeof(NSMedieval.ArrayStorageInitializers), "Init")]
    internal static class MapMemoryPatch
    {
        static void Prefix()
        {
            int n = Math.Max(266, Plugin.MaxMapSize.Value);
            NSMedieval.Tools.GridDataIndexTools.CheckSetMaxDataLength(n, 16, n);
            Plugin.Log.LogInfo("Map memory reserved for " + n + " x 16 x " + n);
        }
    }

    // ---------------- Speed ----------------
    [HarmonyPatch(typeof(GameSpeedManager), "Awake")]
    internal static class SpeedAwakePatch
    {
        static void Postfix(GameSpeedManager __instance)
        {
            var speeds = Traverse.Create(__instance).Field("speeds").GetValue<float[]>();
            if (speeds != null && speeds.Length > (int)GameSpeedIndex.Dev)
                speeds[(int)GameSpeedIndex.Dev] = Mathf.Clamp(Plugin.FastestSpeed.Value, 1f, 20f);
        }
    }

    [HarmonyPatch(typeof(GameSpeedManager), nameof(GameSpeedManager.SetSpeedFaster))]
    internal static class SpeedFasterPatch
    {
        static bool Prefix(GameSpeedManager __instance)
        {
            if (__instance.CurrentSpeedIndex != GameSpeedIndex.Faster) return true; // normal behaviour (also from x8 back to x4)
            if (__instance.IsFasterSpeedDisabled) return true;                      // raid: game rules
            AccessTools.Method(typeof(GameSpeedManager), "ProcessSpeedChange").Invoke(__instance, new object[] { GameSpeedIndex.Dev });
            return false;
        }
    }

    // At x8 keep x8 when everyone sleeps (sleep speed is 7, slower).
    [HarmonyPatch(typeof(GameSpeedManager), nameof(GameSpeedManager.EnableSleepSpeed))]
    internal static class SleepPatch
    {
        static bool Prefix(GameSpeedManager __instance)
        {
            return __instance.CurrentSpeedIndex != GameSpeedIndex.Dev;
        }
    }

    [HarmonyPatch(typeof(TopRightPanelView), "OnChangeTimeScale")]
    internal static class SpeedUiPatch
    {
        static void Postfix(TopRightPanelView __instance, int speedIndex)
        {
            if (speedIndex != (int)GameSpeedIndex.Dev) return;
            var buttons = Traverse.Create(__instance).Field("gameSpeedButtons").GetValue<Toggle[]>();
            if (buttons == null || buttons.Length < 4) return;
            buttons[3].interactable = false;
            buttons[3].GetComponent<Image>().color = new Color(1f, 0.6f, 0.1f);
        }
    }

    // ---------------- Block game digit binds while Ctrl/Shift held ----------------
    [HarmonyPatch(typeof(KeybindingManager), nameof(KeybindingManager.ExecuteKeybindingEvent))]
    internal static class DigitBlockPatch
    {
        static bool Prefix(KeyCode key)
        {
            if (!Plugin.EnableGroups.Value) return true;
            if (key < KeyCode.Alpha0 || key > KeyCode.Alpha9) return true;
            return !(Plugin.CtrlHeld() || Plugin.ShiftHeld());
        }
    }

    // ---------------- Settler bar order ----------------
    [HarmonyPatch(typeof(WorkersViewManager), "SortWorkers")]
    internal static class SortPatch
    {
        static bool Prefix(WorkersViewManager __instance)
        {
            if (!Plugin.EnableDragOrder.Value) return true;
            string v = Plugin.Village();
            List<int> order;
            if (v == null || !Plugin.Orders.TryGetValue(v, out order) || order.Count == 0) return true;
            var list = __instance.Workers;
            // Stable: game order first (mercenaries/incognito last, then name), then our order for known settlers.
            var baseList = list.ToList();
            baseList.Sort(HumanoidUtils.CompareWorkersSort);
            var sorted = baseList
                .Select((h, i) => new { h, i })
                .OrderBy(x => Group(x.h))
                .ThenBy(x => { int k = order.IndexOf(x.h.UniqueId); return k < 0 ? int.MaxValue : k; })
                .ThenBy(x => x.i)
                .Select(x => x.h).ToList();
            list.Clear();
            list.AddRange(sorted);
            return false;
        }

        static int Group(HumanoidInstance h)
        {
            if (h.IsInIncognitoMode()) return 2;
            if (h.ActiveBehaviourType == BehaviourType.Mercenary) return 1;
            return 0;
        }

        internal static void Resort()
        {
            var m = MonoSingleton<WorkersViewManager>.Instance;
            AccessTools.Method(typeof(WorkersViewManager), "SortWorkers").Invoke(m, null);
            AccessTools.Method(typeof(WorkersViewManager), "NotifyListUpdate").Invoke(m, null);
        }
    }

    [HarmonyPatch(typeof(WorkerEntryLayoutItemView), nameof(WorkerEntryLayoutItemView.SetHumanoidInstance))]
    internal static class EntryPatch
    {
        static void Postfix(WorkerEntryLayoutItemView __instance)
        {
            if (!Plugin.EnableDragOrder.Value) return;
            if (__instance.GetComponentInParent<WorkersPanelView>() == null) return; // only the left bar
            if (__instance.GetComponent<CardDrag>() == null) __instance.gameObject.AddComponent<CardDrag>();
            var cg = __instance.GetComponent<CanvasGroup>() ?? __instance.gameObject.AddComponent<CanvasGroup>();
            cg.alpha = (CardDrag.Dragged != null && __instance.HumanoidInstance == CardDrag.Dragged) ? 0.3f : 1f;
        }
    }

    internal class CardDrag : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        internal static HumanoidInstance Dragged;
        private static GameObject ghost;

        public void OnBeginDrag(PointerEventData e)
        {
            var entry = GetComponent<WorkerEntryLayoutItemView>();
            Dragged = entry != null ? entry.HumanoidInstance : null;
            if (Dragged == null) return;
            ghost = Ui.MakeGhost(this.transform as RectTransform, Dragged);
            MoveGhost(e);
            Ui.RefreshBar();
        }

        public void OnDrag(PointerEventData e)
        {
            if (Dragged == null) return;
            MoveGhost(e);
            try
            {
                var hit = e.pointerCurrentRaycast.gameObject;
                var target = hit != null ? hit.GetComponentInParent<WorkerEntryLayoutItemView>() : null;
                if (target == null || target.HumanoidInstance == null || target.HumanoidInstance == Dragged) return;
                if (target.GetComponentInParent<WorkersPanelView>() == null) return;
                var workers = MonoSingleton<WorkersViewManager>.Instance.Workers;
                int from = workers.IndexOf(Dragged), to = workers.IndexOf(target.HumanoidInstance);
                if (from < 0 || to < 0) return;
                workers.RemoveAt(from);
                workers.Insert(to, Dragged);           // others slide under the card
                Ui.RefreshBar();
            }
            catch (Exception ex) { Plugin.Log.LogError(ex); }
        }

        private void MoveGhost(PointerEventData e)
        {
            if (ghost == null) return;
            var rt = (RectTransform)ghost.transform;
            var canvas = ghost.GetComponentInParent<Canvas>();
            Vector3 world;
            if (RectTransformUtility.ScreenPointToWorldPointInRectangle((RectTransform)canvas.transform, e.position,
                    canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera, out world))
                rt.position = world;
        }

        public void OnEndDrag(PointerEventData e)
        {
            if (ghost != null) Destroy(ghost);
            ghost = null;
            if (Dragged == null) return;
            try
            {
                string v = Plugin.Village();
                if (v != null)
                {
                    Plugin.Orders[v] = MonoSingleton<WorkersViewManager>.Instance.Workers.Select(h => h.UniqueId).ToList();
                    Plugin.SaveData();
                }
            }
            catch (Exception ex) { Plugin.Log.LogError(ex); }
            finally { Dragged = null; Ui.RefreshBar(); }
        }
    }
}
