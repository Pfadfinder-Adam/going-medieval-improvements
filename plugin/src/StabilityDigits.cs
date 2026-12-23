// Stability view digits. The game draws stability numbers from one picture "stabilityNumbers"
// (512x128, 6 cells: 0..5). The geometry shader fv_stability_visualizer takes the cell u = s/N .. (s+1)/N with
// N = StabilityVisualizer.maxStabilityToDisplay (6). With a mod that sets max stability 6 (Ground Stability x1.5)
// ground has 6 -> u = 1.0..1.17 -> texture repeat -> red "0". Real stability is not changed, only the picture.
// Fix: on the first Update (outside rendering, a Blit there is safe), build a picture with one more cell: the game's 6 cells scaled x3 (copied at run time
// from the game's own texture, nothing of the game is shipped) + our own "6" cell (res\stability_six.png, embedded),
// then sprite = that picture and maxStabilityToDisplay = 7. Only when the stability repository max is 6 exactly.
using System;
using System.IO;
using HarmonyLib;
using NSEipix.Repository;
using NSMedieval.BuildingComponents;
using NSMedieval.Construction;
using UnityEngine;

namespace GmTweaks
{
    [HarmonyPatch(typeof(StabilityVisualizer), "Update")]
    internal static class Patch_StabilityDigits
    {
        private static StabilityVisualizer doneFor;
        private static Texture2D atlas;

        static void Prefix(StabilityVisualizer __instance)
        {
            if (ReferenceEquals(doneFor, __instance) || !Plugin.StabilityDigits.Value) return;
            try { Apply(__instance); }
            catch (Exception e) { doneFor = __instance; Plugin.Log.LogError("StabilityDigits: " + e); }
        }

        private static void Apply(StabilityVisualizer v)
        {
            var tr = Traverse.Create(v);
            int cells = tr.Field("maxStabilityToDisplay").GetValue<int>();
            var sprite = tr.Field("sprite").GetValue<Texture2D>();
            var st = Repository<StabilityRepository, Stability>.Instance?.GetByID("basic_stability");
            if (st == null) return;   // data not loaded yet: try again next frame
            doneFor = v;              // from here: once per visualizer (also when it fails)
            if (sprite == null) { Plugin.Log.LogWarning("StabilityDigits: no sprite"); return; }
            int need = st.MaxStability + 1; // digits 0..max
            if (need <= cells) return;      // game picture is enough
            if (need != 7 || cells != 6)
            {
                Plugin.Log.LogWarning("StabilityDigits: max stability " + st.MaxStability + " needs " + need + " digits, only 0..6 supported; picture not changed");
                return;
            }
            if (atlas == null) atlas = Build(sprite);
            if (atlas == null) return;
            tr.Field("sprite").SetValue(atlas);
            tr.Field("maxStabilityToDisplay").SetValue(7);
            Plugin.Log.LogInfo("StabilityDigits: digit picture 0..6 set (" + atlas.width + "x" + atlas.height + ")");
        }

        private const int Cell = 256, Height = 384; // = game cell 512/6 and height 128, x3

        private static Texture2D Build(Texture2D game)
        {
            byte[] png;
            using (var s = typeof(Patch_StabilityDigits).Assembly.GetManifestResourceStream("stability_six.png"))
            {
                if (s == null) { Plugin.Log.LogWarning("StabilityDigits: embedded stability_six.png missing"); return null; }
                var ms = new MemoryStream(); s.CopyTo(ms); png = ms.ToArray();
            }
            var six = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!six.LoadImage(png) || six.width != Cell || six.height != Height)
            {
                Plugin.Log.LogWarning("StabilityDigits: bad stability_six.png " + six.width + "x" + six.height);
                UnityEngine.Object.Destroy(six);
                return null;
            }
            // the game texture is not readable: draw it into a render texture and read that back
            int gw = Cell * 6;
            var rt = RenderTexture.GetTemporary(gw, Height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var prev = RenderTexture.active;
            var tex = new Texture2D(Cell * 7, Height, TextureFormat.RGBA32, true);
            try
            {
                Graphics.Blit(game, rt);
                RenderTexture.active = rt;
                tex.SetPixels32(new Color32[tex.width * tex.height]); // transparent
                tex.ReadPixels(new Rect(0, 0, gw, Height), 0, 0, false);
                tex.SetPixels32(gw, 0, Cell, Height, six.GetPixels32());
                tex.wrapMode = TextureWrapMode.Clamp; // no bleed from cell 0 at the right edge
                tex.filterMode = game.filterMode;
                tex.anisoLevel = game.anisoLevel;
                tex.name = "stabilityNumbers_gm7";
                tex.Apply(true, true);
            }
            finally
            {
                RenderTexture.active = prev;
                RenderTexture.ReleaseTemporary(rt);
                UnityEngine.Object.Destroy(six);
            }
            return tex;
        }
    }
}
