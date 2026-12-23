// Draw a rank with the right mouse button (0.9.0).
// Two or more drafted settlers selected: hold the right button on the ground and pull a line. They stand along the line,
// melee in the front rows, ranged behind; a longer line means fewer rows. A line pulled from
// left to right looks away from the camera, pulled the other way it looks at the camera. Arrows on the ground show it.
// Only the cells are chosen here. The order itself is the game's own move order, so the fight behaviour is not changed.
// A normal right click (move, attack, menu) is untouched: the game takes a press as a click only while the mouse stays within
// 0.05 of the screen (InputManager.IsFullClicked), and a rank starts only beyond that.
// In the game the same drag moves the camera. With Shift held at the press it still does.
using System;
using System.Collections.Generic;
using HarmonyLib;
using NSEipix;
using NSEipix.Base;
using NSMedieval;
using NSMedieval.BuildingComponents;
using NSMedieval.Components;
using NSMedieval.Controllers;
using NSMedieval.Draft;
using NSMedieval.Goap;
using NSMedieval.Manager;
using NSMedieval.Managers.Selection;
using NSMedieval.Sound;
using NSMedieval.State;
using NSMedieval.Tools;
using NSMedieval.View;
using NSMedieval.Village.Map;
using NSMedieval.Village.Map.Pathfinding;
using UnityEngine;

namespace GmTweaks
{
    // The plain geometry, without game objects.
    internal static class RankLayout
    {
        internal struct Slot { public int X, Z, Row, Column; public bool Melee; }

        // a -> b is the drawn line in cells. Neighbours in a rank are one cell apart along the longer axis, so no two share a cell.
        internal static List<Slot> Make(int ax, int az, int bx, int bz, int melee, int ranged, out Vector2 front)
        {
            int count = melee + ranged;
            float dx = bx - ax, dz = bz - az;
            float longest = Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dz));
            float ux = 1f, uz = 0f;
            if (longest > 0f) { ux = dx / longest; uz = dz / longest; }
            front = new Vector2(-uz, ux);
            int columns = Mathf.Clamp((int)longest + 1, 1, Mathf.Max(1, count));
            var slots = new List<Slot>(count);
            for (int row = 0; slots.Count < count; row++)
            {
                int width = Mathf.Min(columns, count - slots.Count);
                int first = (columns - width) / 2; // a short last row stands in the middle
                for (int i = 0; i < width; i++)
                {
                    int c = first + i;
                    slots.Add(new Slot
                    {
                        X = ax + Mathf.FloorToInt(ux * c + uz * row + 0.5f),
                        Z = az + Mathf.FloorToInt(uz * c - ux * row + 0.5f),
                        Row = row, Column = c
                    });
                }
            }
            // Melee takes the front rows; in the row they share with the ranged ones they take the middle.
            float middle = (columns - 1) / 2f;
            var order = new List<int>();
            for (int i = 0; i < slots.Count; i++) order.Add(i);
            order.Sort(delegate (int p, int q)
            {
                int c = slots[p].Row.CompareTo(slots[q].Row);
                if (c == 0) c = Mathf.Abs(slots[p].Column - middle).CompareTo(Mathf.Abs(slots[q].Column - middle));
                return c != 0 ? c : p.CompareTo(q);
            });
            for (int i = 0; i < melee && i < order.Count; i++)
            {
                var s = slots[order[i]]; s.Melee = true; slots[order[i]] = s;
            }
            return slots;
        }
    }

    internal static class Formation
    {
        const float ClickLimit = 0.05f; // InputManager.IsFullClicked

        struct Place { public Vec3Int Cell; public RankLayout.Slot Slot; }

        static bool armed, dragging, failed;
        static Vector3 pressScreen, startPoint;
        static Vec3Int lastEnd;
        static readonly List<HumanoidInstance> melee = new List<HumanoidInstance>();
        static readonly List<HumanoidInstance> ranged = new List<HumanoidInstance>();
        static readonly List<Place> places = new List<Place>();
        static Vector2 front;
        static Func<RaycastHit, bool> filter;
        static readonly System.Reflection.MethodInfo InitMask = AccessTools.Method(typeof(DraftManager), "InitRayCastMask");

        internal static bool Dragging { get { return dragging; } }
        internal static bool Armed { get { return armed; } }

        internal static void Press(Vector3 screen)
        {
            Reset();
            if (failed || !Plugin.DrawRank.Value || Plugin.ShiftHeld()) return;
            try
            {
                if (MonoSingleton<SelectionManager>.Instance.Selecting || MonoSingleton<BuildingPlacementManager>.Instance.HasSelectedItem) return;
                Gather();
                if (melee.Count + ranged.Count < 2) return;
                if (!Ground(screen, out startPoint)) return;
                pressScreen = InputUtils.GetPosScaled(screen);
                armed = true;
            }
            catch (Exception e) { Fail(e); }
        }

        internal static void Tick()
        {
            if (!armed) return;
            try
            {
                Vector3 screen = Input.mousePosition;
                bool up = Input.GetMouseButtonUp(1);
                if (!up && !Input.GetMouseButton(1)) { Reset(); return; }
                bool far = Vector3.Distance(pressScreen, InputUtils.GetPosScaled(screen)) > ClickLimit;
                if (!dragging)
                {
                    if (!far) { if (up) Reset(); return; }
                    dragging = true;
                    lastEnd = new Vec3Int(-1, -1, -1);
                    MonoSingleton<CameraVisuals>.Instance.OnHideTranslateVisuals();
                }
                Vector3 end;
                if (Ground(screen, out end))
                {
                    Vec3Int cell = GridUtils.GetGridPosition(end, 0.01f);
                    if (cell != lastEnd) { lastEnd = cell; Lay(end); RankMarks.Show(far ? Points() : null, front); }
                }
                if (!far) { RankMarks.Hide(); lastEnd = new Vec3Int(-1, -1, -1); }
                if (!up) return;
                if (far && places.Count > 0) Send(); // back at the start = nothing ordered
                else if (far) MonoSingleton<DraftManager>.Instance.MoveToLocation(startPoint); // line inside one cell (camera close): the game's own move
                Reset();
            }
            catch (Exception e) { Fail(e); }
        }

        static void Fail(Exception e) { failed = true; Plugin.Log.LogError("DrawRank off: " + e); Reset(); }

        static void Reset()
        {
            armed = dragging = false;
            melee.Clear(); ranged.Clear(); places.Clear();
            RankMarks.Hide();
        }

        static bool Usable(HumanoidInstance h)
        {
            return h != null && !h.HasDisposed && !h.HasDied && !h.HasFainted && h.IDraftableBehaviour != null && h.IDraftableBehaviour.IsDrafting;
        }

        static void Gather()
        {
            foreach (SelectableObject o in MonoSingleton<SelectableObjectManager>.Instance.SelectedObjects)
            {
                var view = o as IDraftableView;
                if (view == null || view.HasDisposed || !view.IsDraftEnabled) continue;
                if (view.ManualAttackTargeting) { melee.Clear(); ranged.Clear(); return; } // the right button ends the aiming
                var h = view.HumanoidInstance;
                if (!Usable(h)) continue;
                if (CombatUtils.HasRangedWeapon(h)) ranged.Add(h); else melee.Add(h);
            }
        }

        // Same layers and building filter as the game's move click.
        static bool Ground(Vector3 screen, out Vector3 point)
        {
            var dm = MonoSingleton<DraftManager>.Instance;
            if (filter == null)
                filter = (Func<RaycastHit, bool>)Delegate.CreateDelegate(typeof(Func<RaycastHit, bool>), AccessTools.Method(typeof(DraftManager), "RaycastBuildingFilter"));
            if (dm.RaycastMask == -1) InitMask.Invoke(dm, null);
            return RaycastUtils.RaycastFromScreen(screen, out point, dm.RaycastMask, filter);
        }

        static void Lay(Vector3 end)
        {
            places.Clear();
            melee.RemoveAll(h => !Usable(h));
            ranged.RemoveAll(h => !Usable(h));
            if (melee.Count + ranged.Count == 0) return;
            var agent = melee.Count > 0 ? melee[0] : ranged[0];
            Vec3Int a = GridUtils.GetGridPosition(startPoint, 0.01f), b = GridUtils.GetGridPosition(end, 0.01f);
            if (a.x == b.x && a.z == b.z) return; // no line yet
            var slots = RankLayout.Make(a.x, a.z, b.x, b.z, melee.Count, ranged.Count, out front);
            float length = Mathf.Max(1f, new Vector2(b.x - a.x, b.z - a.z).magnitude);
            var direction = new Vector2(b.x - a.x, b.z - a.z) / length;
            var taken = new HashSet<Vec3Int>();
            foreach (var s in slots)
            {
                // Height along the line: a rank may go up a slope or stairs.
                float along = Mathf.Clamp01(((s.X - a.x) * direction.x + (s.Z - a.z) * direction.y) / length);
                int y = Mathf.RoundToInt(Mathf.Lerp(a.y, b.y, along));
                Vec3Int cell;
                if (Find(agent, s.X, y, s.Z, taken, out cell)) { taken.Add(cell); places.Add(new Place { Cell = cell, Slot = s }); }
            }
        }

        // The wanted cell, or the nearest free one within 4 cells (tree, wall, water, edge of the map).
        static bool Find(HumanoidInstance agent, int x, int y, int z, HashSet<Vec3Int> taken, out Vec3Int cell)
        {
            if (Stand(agent, x, y, z, taken, out cell)) return true;
            for (int r = 1; r <= 4; r++)
            {
                int best = int.MaxValue; Vec3Int found = default(Vec3Int), c;
                for (int dx = -r; dx <= r; dx++)
                    for (int dz = -r; dz <= r; dz++)
                    {
                        if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != r) continue;
                        int d = dx * dx + dz * dz;
                        if (d < best && Stand(agent, x + dx, y, z + dz, taken, out c)) { best = d; found = c; }
                    }
                if (best != int.MaxValue) { cell = found; return true; }
            }
            return false;
        }

        static readonly int[] Levels = { 0, 1, -1, 2, -2 };

        static bool Stand(HumanoidInstance agent, int x, int y, int z, HashSet<Vec3Int> taken, out Vec3Int cell)
        {
            cell = default(Vec3Int);
            if (x < 0 || z < 0 || x >= GridDataIndexTools.SizeX || z >= GridDataIndexTools.SizeZ) return false;
            foreach (int level in Levels)
            {
                if (y + level < 0 || y + level >= GridDataIndexTools.SizeY) continue;
                var p = new Vec3Int(x, y + level, z);
                MapNode node = agent.Map.GetNode(in p);
                if (node == null || !node.IsWalkable || taken.Contains(node.Position)) continue;
                if (!agent.PathTraversalProvider.CanStandOnNode(node) || !PathfinderUtil.IsPathPossible(agent, node)) continue;
                cell = node.Position;
                return true;
            }
            return false;
        }

        static List<KeyValuePair<Vector3, bool>> Points()
        {
            var list = new List<KeyValuePair<Vector3, bool>>();
            foreach (var p in places) list.Add(new KeyValuePair<Vector3, bool>(GridUtils.GetWorldPosition(p.Cell), p.Slot.Melee));
            return list;
        }

        static void Send()
        {
            melee.RemoveAll(h => !Usable(h));
            ranged.RemoveAll(h => !Usable(h));
            Send(melee, true);
            Send(ranged, false);
            MonoSingleton<AdditionalMenuManager>.Instance.HideAll();
            MonoSingleton<AudioManager>.Instance.PlaySound("UI_Worker_DraftSend");
        }

        // Who is nearer to the front gets the front row, then left to right along the row, so the paths cross little.
        static void Send(List<HumanoidInstance> people, bool isMelee)
        {
            var mine = places.FindAll(p => p.Slot.Melee == isMelee);
            var side = new Vector2(front.y, -front.x);
            var left = new List<HumanoidInstance>(people);
            left.Sort((p, q) => Project(q, front).CompareTo(Project(p, front)));
            int next = 0;
            while (next < mine.Count && left.Count > 0)
            {
                int row = mine[next].Slot.Row, n = 0;
                while (next + n < mine.Count && mine[next + n].Slot.Row == row) n++;
                var group = left.GetRange(0, Math.Min(n, left.Count));
                left.RemoveRange(0, group.Count);
                group.Sort((p, q) => Project(p, side).CompareTo(Project(q, side)));
                for (int i = 0; i < group.Count; i++)
                {
                    Vector3 world = GridUtils.GetWorldPosition(mine[next + i].Cell);
                    MonoSingleton<DraftController>.Instance.ExecuteDraftOrder(group[i], new DraftOrderGoToLocation(world));
                    group[i].ShowPathDestinationLine(world);
                }
                next += n;
            }
        }

        static float Project(HumanoidInstance h, Vector2 axis)
        {
            Vector3 p = h.GetPosition();
            return p.x * axis.x + p.z * axis.y;
        }
    }

    // Marks on the ground while the line is drawn: a ring with an arrow to the front. Orange = melee, blue = ranged.
    internal static class RankMarks
    {
        static readonly List<MeshRenderer> pool = new List<MeshRenderer>();
        static Mesh mesh;
        static Material meleeMat, rangedMat;

        internal static void Show(List<KeyValuePair<Vector3, bool>> points, Vector2 front)
        {
            int n = points == null ? 0 : points.Count;
            if (n > 0 && meleeMat == null) Prepare();
            var turn = Quaternion.LookRotation(Vector3.down, new Vector3(front.x, 0f, front.y));
            for (int i = 0; i < n; i++)
            {
                if (i >= pool.Count) pool.Add(Make());
                else if (pool[i] == null) pool[i] = Make();
                pool[i].transform.SetPositionAndRotation(points[i].Key + new Vector3(0f, 0.12f, 0f), turn);
                pool[i].sharedMaterial = points[i].Value ? meleeMat : rangedMat;
                pool[i].gameObject.SetActive(true);
            }
            for (int i = n; i < pool.Count; i++) if (pool[i] != null) pool[i].gameObject.SetActive(false);
        }

        internal static void Hide()
        {
            for (int i = 0; i < pool.Count; i++) if (pool[i] != null && pool[i].gameObject.activeSelf) pool[i].gameObject.SetActive(false);
        }

        static MeshRenderer Make()
        {
            var go = new GameObject("GmTweaksRankMark");
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return r;
        }

        static void Prepare()
        {
            mesh = new Mesh();
            mesh.vertices = new[] { new Vector3(-0.45f, -0.45f, 0f), new Vector3(-0.45f, 0.45f, 0f), new Vector3(0.45f, 0.45f, 0f), new Vector3(0.45f, -0.45f, 0f) };
            mesh.uv = new[] { new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f) };
            mesh.colors = new[] { Color.white, Color.white, Color.white, Color.white };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            mesh.RecalculateBounds();
            UnityEngine.Object.DontDestroyOnLoad(mesh);
            var tex = Picture();
            meleeMat = Paint(tex, new Color(1f, 0.6f, 0.15f, 0.95f));
            rangedMat = Paint(tex, new Color(0.35f, 0.75f, 1f, 0.95f));
        }

        static Material Paint(Texture2D tex, Color color)
        {
            var m = new Material(Shader.Find("Sprites/Default"));
            m.mainTexture = tex; m.color = color;
            UnityEngine.Object.DontDestroyOnLoad(m);
            return m;
        }

        static Texture2D Picture()
        {
            const int S = 64;
            var t = new Texture2D(S, S, TextureFormat.RGBA32, false);
            var px = new Color32[S * S];
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float u = (x + 0.5f) / S * 2f - 1f, v = (y + 0.5f) / S * 2f - 1f;
                    float d = Mathf.Sqrt(u * u + v * v);
                    float ring = Mathf.Clamp01((0.11f - Mathf.Abs(d - 0.85f)) * 16f);
                    float arrow = v > -0.35f && Mathf.Abs(u) < (0.55f - v) * 0.5f ? 1f : 0f;
                    float fill = d < 0.85f ? 0.22f : 0f;
                    px[y * S + x] = new Color32(255, 255, 255, (byte)(255f * Mathf.Max(ring, Mathf.Max(arrow, fill))));
                }
            t.SetPixels32(px); t.Apply(false, true);
            t.wrapMode = TextureWrapMode.Clamp;
            UnityEngine.Object.DontDestroyOnLoad(t);
            return t;
        }
    }

    // The game's own listener for drafted settlers does not get presses on the interface or while something is placed.
    [HarmonyPatch(typeof(InputListener), "MouseButtonDown")]
    internal static class Patch_RankPress
    {
        static void Postfix(InputListener __instance, int button, Vector3 position)
        {
            if (button == 1 && __instance is DraftInputListener) Formation.Press(position);
        }
    }

    // No camera move while a rank is drawn.
    [HarmonyPatch(typeof(RtsCameraInputListener), "UpdateCameraTick")]
    internal static class Patch_RankCamera
    {
        static void Prefix(ref bool ___mousePanning) { if (Formation.Armed) ___mousePanning = false; }
    }
}
