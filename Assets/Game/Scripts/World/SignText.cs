using System.Collections.Generic;
using UnityEngine;

namespace FPSBase.World
{
    /// <summary>
    /// Painted lettering for signs out in the world (Nov 28 2026, "make the red forsale signs have the price and acres etc on
    /// them"): lines of capitals drawn into a little picture in a plain blocky hand, for the face of a sign board.
    /// </summary>
    public static class SignText
    {
        // 5 x 7 letters, a row a string, top first
        static readonly Dictionary<char, string[]> font = new()
        {
            ['A'] = new[] { "01110", "10001", "10001", "11111", "10001", "10001", "10001" },
            ['B'] = new[] { "11110", "10001", "10001", "11110", "10001", "10001", "11110" },
            ['C'] = new[] { "01110", "10001", "10000", "10000", "10000", "10001", "01110" },
            ['D'] = new[] { "11110", "10001", "10001", "10001", "10001", "10001", "11110" },
            ['E'] = new[] { "11111", "10000", "10000", "11110", "10000", "10000", "11111" },
            ['F'] = new[] { "11111", "10000", "10000", "11110", "10000", "10000", "10000" },
            ['G'] = new[] { "01110", "10001", "10000", "10111", "10001", "10001", "01111" },
            ['H'] = new[] { "10001", "10001", "10001", "11111", "10001", "10001", "10001" },
            ['I'] = new[] { "01110", "00100", "00100", "00100", "00100", "00100", "01110" },
            ['J'] = new[] { "00111", "00010", "00010", "00010", "00010", "10010", "01100" },
            ['K'] = new[] { "10001", "10010", "10100", "11000", "10100", "10010", "10001" },
            ['L'] = new[] { "10000", "10000", "10000", "10000", "10000", "10000", "11111" },
            ['M'] = new[] { "10001", "11011", "10101", "10101", "10001", "10001", "10001" },
            ['N'] = new[] { "10001", "10001", "11001", "10101", "10011", "10001", "10001" },
            ['O'] = new[] { "01110", "10001", "10001", "10001", "10001", "10001", "01110" },
            ['P'] = new[] { "11110", "10001", "10001", "11110", "10000", "10000", "10000" },
            ['Q'] = new[] { "01110", "10001", "10001", "10001", "10101", "10010", "01101" },
            ['R'] = new[] { "11110", "10001", "10001", "11110", "10100", "10010", "10001" },
            ['S'] = new[] { "01111", "10000", "10000", "01110", "00001", "00001", "11110" },
            ['T'] = new[] { "11111", "00100", "00100", "00100", "00100", "00100", "00100" },
            ['U'] = new[] { "10001", "10001", "10001", "10001", "10001", "10001", "01110" },
            ['V'] = new[] { "10001", "10001", "10001", "10001", "10001", "01010", "00100" },
            ['W'] = new[] { "10001", "10001", "10001", "10101", "10101", "10101", "01010" },
            ['X'] = new[] { "10001", "10001", "01010", "00100", "01010", "10001", "10001" },
            ['Y'] = new[] { "10001", "10001", "01010", "00100", "00100", "00100", "00100" },
            ['Z'] = new[] { "11111", "00001", "00010", "00100", "01000", "10000", "11111" },
            ['0'] = new[] { "01110", "10001", "10011", "10101", "11001", "10001", "01110" },
            ['1'] = new[] { "00100", "01100", "00100", "00100", "00100", "00100", "01110" },
            ['2'] = new[] { "01110", "10001", "00001", "00010", "00100", "01000", "11111" },
            ['3'] = new[] { "11111", "00010", "00100", "00010", "00001", "10001", "01110" },
            ['4'] = new[] { "00010", "00110", "01010", "10010", "11111", "00010", "00010" },
            ['5'] = new[] { "11111", "10000", "11110", "00001", "00001", "10001", "01110" },
            ['6'] = new[] { "00110", "01000", "10000", "11110", "10001", "10001", "01110" },
            ['7'] = new[] { "11111", "00001", "00010", "00100", "01000", "01000", "01000" },
            ['8'] = new[] { "01110", "10001", "10001", "01110", "10001", "10001", "01110" },
            ['9'] = new[] { "01110", "10001", "10001", "01111", "00001", "00010", "01100" },
            ['$'] = new[] { "00100", "01111", "10100", "01110", "00101", "11110", "00100" },
            [','] = new[] { "00000", "00000", "00000", "00000", "00110", "00100", "01000" },
            ['.'] = new[] { "00000", "00000", "00000", "00000", "00000", "01100", "01100" },
            ['-'] = new[] { "00000", "00000", "00000", "11111", "00000", "00000", "00000" },
            ['/'] = new[] { "00001", "00010", "00010", "00100", "01000", "01000", "10000" },
            ['!'] = new[] { "00100", "00100", "00100", "00100", "00100", "00000", "00100" },
            [' '] = new[] { "00000", "00000", "00000", "00000", "00000", "00000", "00000" },
        };

        /// <summary>A sign face `w` x `h` pixels: `back` with the lines on it in `ink`, each as big as fits (up to `scale`).</summary>
        public static Texture2D Make(int w, int h, Color back, Color ink, IList<(string text, int scale)> lines)
        {
            var px = new Color32[w * h];
            Color32 b = back, k = ink;
            for (int i = 0; i < px.Length; i++) px[i] = b;
            // a thin border
            Color32 edge = Color.Lerp(back, ink, 0.85f);
            for (int x = 0; x < w; x++) for (int t = 3; t < 6; t++) { px[t * w + x] = edge; px[(h - 1 - t) * w + x] = edge; }
            for (int y = 0; y < h; y++) for (int t = 3; t < 6; t++) { px[y * w + t] = edge; px[y * w + w - 1 - t] = edge; }
            // fit: the sizes asked, made smaller together till it's all in
            var sc = new int[lines.Count];
            for (int i = 0; i < lines.Count; i++) sc[i] = lines[i].scale;
            for (int tries = 0; tries < 8; tries++)
            {
                int tall = 0;
                for (int i = 0; i < lines.Count; i++)
                {
                    tall += 7 * sc[i] + (i > 0 ? 3 * Mathf.Max(sc[i], sc[i - 1]) / 2 : 0);
                    while (sc[i] > 1 && lines[i].text.Length * 6 * sc[i] > w - 20) sc[i]--;
                }
                if (tall <= h - 18) break;
                for (int i = 0; i < lines.Count; i++) sc[i] = Mathf.Max(1, sc[i] - 1);
            }
            int total = 0;
            for (int i = 0; i < lines.Count; i++) total += 7 * sc[i] + (i > 0 ? 3 * Mathf.Max(sc[i], sc[i - 1]) / 2 : 0);
            int top = h - (h - total) / 2; // (texture rows go up from the bottom)
            for (int i = 0; i < lines.Count; i++)
            {
                if (i > 0) top -= 3 * Mathf.Max(sc[i], sc[i - 1]) / 2;
                string s = lines[i].text.ToUpperInvariant();
                int s1 = sc[i], lw = s.Length * 6 * s1 - s1, x0 = (w - lw) / 2;
                for (int c = 0; c < s.Length; c++)
                {
                    if (!font.TryGetValue(s[c], out var g)) continue;
                    for (int gy = 0; gy < 7; gy++)
                        for (int gx = 0; gx < 5; gx++)
                        {
                            if (g[gy][gx] != '1') continue;
                            for (int yy = 0; yy < s1; yy++)
                                for (int xx = 0; xx < s1; xx++)
                                {
                                    int px0 = x0 + (c * 6 + gx) * s1 + xx, py0 = top - (gy + 1) * s1 + yy;
                                    if (px0 >= 0 && px0 < w && py0 >= 0 && py0 < h) px[py0 * w + px0] = k;
                                }
                        }
                }
                top -= 7 * s1;
            }
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, true) { name = "Sign", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
            tex.SetPixels32(px); tex.Apply(true, true);
            return tex;
        }

        /// <summary>A material for a sign face showing `tex`.</summary>
        public static Material Material(Texture2D tex)
        {
            var m = new Material(Shader.Find("HDRP/Lit")) { name = "Sign face" };
            m.SetTexture("_BaseColorMap", tex); m.SetColor("_BaseColor", Color.white); m.SetFloat("_Smoothness", 0.25f);
            try { UnityEngine.Rendering.HighDefinition.HDMaterial.ValidateMaterial(m); } catch { }
            return m;
        }
    }
}
