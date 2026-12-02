using System.Collections.Generic;
using FPSBase.Mining;
using UnityEngine;

namespace FPSBase.World
{
    /// <summary>
    /// (Dec 2026, "the road in town is missing the lines and it doesn't go all the way to the main gold area") Lines painted on the town's
    /// streets (a dashed yellow line down the middle; not through the crossings) and on the road over from the mine (white edge lines too,
    /// not across the highway), painted into the asphalt's own picture as the highway's are (thin strips of their own flicker far off).
    /// And the road goes on past the field's edge, across the field to the heavy yard and the corner of the claim: asphalt laid on the
    /// ground, the ground under it not diggable.
    /// </summary>
    public class RoadPaint : MonoBehaviour
    {
        public static RoadPaint Instance { get; private set; }
        /// <summary>Where the road to town ends (2 m past its last point, as it's built: Editor/CityBuilder) and the way it runs on from there.
        /// (Set before the route below, which is made from them.)</summary>
        static readonly Vector2 TownEnd = new Vector2(216.5f, 22f) + (new Vector2(216.5f, 22f) - new Vector2(366f, 10f)).normalized * 2f,
            TownOn = (new Vector2(216.5f, 22f) - new Vector2(366f, 10f)).normalized;
        /// <summary>The road on across the field, from the end of the road to town to the heavy yard by the claim.</summary>
        public static readonly Vector2[] FieldRoute = MakeRoute();
        // (Dec 2026, "fix this road where the town connects to the gold mine sight": the road to town stopped square, and the field
        // road left from under its end at 40 degrees: a corner of it stuck out one side, a notch of grass the other, a kink in the
        // lines.) It carries straight on from the road to town's end, as wide, a few metres, then comes over onto its line across
        // the field in one long S
        static Vector2[] MakeRoute()
        {
            var r = new List<Vector2> { TownEnd - TownOn * 2f, TownEnd, TownEnd + TownOn * 3f };
            Vector2 w0 = new Vector2(200f, 8f), w1 = new Vector2(96f, 7f);
            float xa = r[2].x, xb = 170f;
            float Line(float x) => Mathf.Lerp(w0.y, w1.y, (w0.x - x) / (w0.x - w1.x));
            for (float x = xa - 2f; x > xb + 1f; x -= 2f)
            {
                float lead = TownEnd.y + TownOn.y / TownOn.x * (x - TownEnd.x);
                r.Add(new Vector2(x, Mathf.Lerp(lead, Line(x), Mathf.SmoothStep(0f, 1f, (xa - x) / (xa - xb)))));
            }
            r.Add(new Vector2(xb, Line(xb)));
            r.Add(w1); r.Add(new Vector2(93f, 13f)); r.Add(new Vector2(92f, 22f));
            return r.ToArray();
        }
        public const float FieldHalf = 4.5f, Repeat = 12f;
        /// <summary>(tests) street pieces painted, the road to town's pieces, and whether the field road's down.</summary>
        public static int StreetPieces, TownRoadPieces, FieldBuilds;

        static float SegDist(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a; float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(1e-4f, ab.sqrMagnitude));
            return Vector2.Distance(p, a + ab * t);
        }
        /// <summary>On the road across the field (`pad` metres past its edges).</summary>
        public static bool OnFieldRoad(float x, float z, float pad)
        {
            var p = new Vector2(x, z);
            if (x < 85f || x > 225f || z < -2f || z > 32f) return false;
            for (int i = 0; i + 1 < FieldRoute.Length; i++) if (SegDist(p, FieldRoute[i], FieldRoute[i + 1]) < FieldHalf + pad) return true;
            return false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Instance != null) return;
            var go = new GameObject("Road Paint");
            DontDestroyOnLoad(go);
            go.AddComponent<RoadPaint>();
        }

        void Awake() { Instance = this; }
        void OnDestroy() { if (Instance == this) Instance = null; }

        bool painted; int paintedScene = -1;
        GameObject field; float fieldCheck, fieldSig = float.NaN;
        readonly List<GameObject> made = new();

        void LateUpdate()
        {
            int scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle;
            if (scene != paintedScene) { painted = false; paintedScene = scene; foreach (var g in made) if (g != null) Destroy(g); made.Clear(); fieldSig = float.NaN; }
            if (!painted && FPSBase.City.Street.All.Count > 0) { painted = true; PaintStreets(); PaintTownRoad(); }
            // the field road, laid on the ground as it is (and again if the ground under it's changed: a save loaded)
            var site = DigSite.Instance;
            if (site == null || !site.GroundReady) return;
            if ((fieldCheck -= Time.unscaledDeltaTime) > 0f) return;
            fieldCheck = 2f;
            float sig = 0f;
            for (int i = 0; i + 1 < FieldRoute.Length; i++)
                for (int k = 0; k < 8; k++) { var q = Vector2.Lerp(FieldRoute[i], FieldRoute[i + 1], k / 8f); sig += site.NativeY(new Vector3(q.x, 0f, q.y)); }
            if (!float.IsNaN(fieldSig) && Mathf.Abs(sig - fieldSig) < 0.05f && field != null) return;
            fieldSig = sig;
            BuildField(site);
        }

        // ------------------------------------------------------------------ the paint

        static readonly Dictionary<string, Material> mats = new();
        /// <summary>The asphalt (`baseCol`) with its lines: a dashed yellow middle line; `edges`: white edge lines 0.4 m in. Across the
        /// picture is the road's width `width`; along, `Repeat` metres (a 3 m dash and a 9 m gap).</summary>
        static Material Paint(Color baseCol, float width, bool edges, float smooth)
        {
            string key = $"{baseCol}{width}{edges}";
            if (mats.TryGetValue(key, out var m) && m != null) return m;
            const int W = 256, H = 256;
            var t = new Texture2D(W, H, TextureFormat.RGBA32, true, false) { name = "Road paint", wrapModeU = TextureWrapMode.Clamp, wrapModeV = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 16 };
            var px = new Color32[W * H];
            var rnd = new System.Random(11);
            Color white = new Color(0.86f, 0.86f, 0.83f), yellow = new Color(0.86f, 0.66f, 0.12f);
            float half = width * 0.5f, pxW = width / W;
            for (int y = 0; y < H; y++)
            {
                float along = (y + 0.5f) / H * Repeat;
                for (int x = 0; x < W; x++)
                {
                    float across = (x + 0.5f) / W * width - half;
                    float n = (float)rnd.NextDouble() * 0.025f - 0.0125f;
                    Color c = baseCol + new Color(n, n, n);
                    if (edges)
                    {
                        float e = Mathf.Abs(Mathf.Abs(across) - (half - 0.4f));
                        c = Color.Lerp(c, white, Mathf.Clamp01((0.075f - e) / pxW + 0.5f));
                    }
                    float yk = along < 3f ? Mathf.Clamp01((0.06f - Mathf.Abs(across)) / pxW + 0.5f) : 0f;
                    // (the dash's ends soft too)
                    yk *= Mathf.Clamp01(Mathf.Min(along, 3f - along) / (Repeat / H) + 0.5f);
                    c = Color.Lerp(c, yellow, yk);
                    px[y * W + x] = c;
                }
            }
            t.SetPixels32(px);
            t.Apply(true, true);
            var sh = Shader.Find("HDRP/Lit");
            m = new Material(sh != null ? sh : Shader.Find("Standard")) { name = "Road paint" };
            m.SetColor("_BaseColor", Color.white);
            m.SetTexture("_BaseColorMap", t);
            m.SetFloat("_Smoothness", smooth);
            m.SetFloat("_Metallic", 0f);
            return mats[key] = m;
        }

        static Color ColourOf(Renderer r, out float smooth)
        {
            smooth = 0.15f;
            var m = r != null ? r.sharedMaterial : null;
            if (m == null) return new Color(0.19f, 0.19f, 0.2f);
            if (m.HasProperty("_Smoothness")) smooth = m.GetFloat("_Smoothness");
            return m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : m.color;
        }

        // a flat painted piece from `a` to `b` (its middle line), `half` wide each side, `y` high; the picture's along starting at `v0` m
        GameObject Piece(string name, Material mat, Vector3 a, Vector3 b, float half, float v0)
        {
            Vector3 d = b - a; d.y = 0f;
            Vector3 side = new Vector3(d.z, 0f, -d.x).normalized * half;
            float len = d.magnitude;
            var mesh = new Mesh { name = name };
            mesh.vertices = new[] { a - side, a + side, b - side, b + side };
            mesh.uv = new[] { new Vector2(0f, v0 / Repeat), new Vector2(1f, v0 / Repeat), new Vector2(0f, (v0 + len) / Repeat), new Vector2(1f, (v0 + len) / Repeat) };
            mesh.triangles = new[] { 0, 2, 1, 1, 2, 3 };
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            if (mesh.normals[0].y < 0f) mesh.triangles = new[] { 0, 1, 2, 1, 3, 2 };
            mesh.RecalculateNormals();
            var go = new GameObject(name);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            made.Add(go);
            return go;
        }

        void PaintStreets()
        {
            var streets = FPSBase.City.Street.All;
            foreach (var st in streets)
            {
                var r = st.Rect;
                bool ew = r.width >= r.height;
                float top = st.transform.position.y + Mathf.Abs(st.transform.lossyScale.y) * 0.5f + 0.012f;
                var col = ColourOf(st.GetComponent<Renderer>(), out float sm);
                float width = ew ? r.height : r.width;
                var mat = Paint(col, width, false, sm);
                // along it, leaving out where the others cross it
                float a0 = ew ? r.xMin : r.yMin, a1 = ew ? r.xMax : r.yMax;
                var cuts = new List<(float, float)>();
                foreach (var o in streets)
                {
                    if (o == st) continue;
                    var q = o.Rect;
                    if (!q.Overlaps(r)) continue;
                    cuts.Add(ew ? (q.xMin - 1f, q.xMax + 1f) : (q.yMin - 1f, q.yMax + 1f));
                }
                cuts.Sort((x, y) => x.Item1.CompareTo(y.Item1));
                float at = a0;
                foreach (var (c0, c1) in cuts)
                {
                    if (c0 > at + 1f) Lay(st, r, ew, at, Mathf.Min(c0, a1), top, mat, width);
                    at = Mathf.Max(at, c1);
                }
                if (a1 > at + 1f) Lay(st, r, ew, at, a1, top, mat, width);
            }
        }

        void Lay(FPSBase.City.Street st, Rect r, bool ew, float s0, float s1, float y, Material mat, float width)
        {
            Vector3 a = ew ? new Vector3(s0, y, r.center.y) : new Vector3(r.center.x, y, s0);
            Vector3 b = ew ? new Vector3(s1, y, r.center.y) : new Vector3(r.center.x, y, s1);
            var go = Piece(st.streetName + " paint", mat, a, b, width * 0.5f, s0);
            go.transform.SetParent(st.transform.parent, true);
            StreetPieces++;
        }

        void PaintTownRoad()
        {
            var road = GameObject.Find("Road to Town");
            if (road == null) return;
            var t = road.transform;
            var col = ColourOf(road.GetComponent<Renderer>(), out float sm);
            float width = Mathf.Abs(t.lossyScale.x);
            var mat = Paint(col, width, true, sm);
            float len = Mathf.Abs(t.lossyScale.z);
            Vector3 up = t.up * (Mathf.Abs(t.lossyScale.y) * 0.5f + 0.012f);
            Vector3 a = t.position - t.forward * (len * 0.5f) + up, b = t.position + t.forward * (len * 0.5f) + up;
            // not over the highway where it crosses
            float s = 0f, start = 0f; bool inGap = false;
            for (; s <= len; s += 1f)
            {
                Vector3 p = Vector3.Lerp(a, b, s / len);
                bool gap = WorldGen.OnHighway(p.x, p.z, 1f);
                if (gap && !inGap) { if (s - start > 1f) TownPiece(road, mat, a, b, len, start, s, width); inGap = true; }
                else if (!gap && inGap) { start = s; inGap = false; }
            }
            if (!inGap && len - start > 1f) TownPiece(road, mat, a, b, len, start, len, width);
        }

        void TownPiece(GameObject road, Material mat, Vector3 a, Vector3 b, float len, float s0, float s1, float width)
        {
            var go = Piece("Road to Town paint", mat, Vector3.Lerp(a, b, s0 / len), Vector3.Lerp(a, b, s1 / len), width * 0.5f, s0);
            go.transform.SetParent(road.transform.parent, true);
            TownRoadPieces++;
        }

        // ------------------------------------------------------------------ the road across the field

        void BuildField(DigSite site)
        {
            if (field != null) { made.Remove(field); Destroy(field); }
            var town = GameObject.Find("Road to Town");
            float sm = 0.15f;
            var col = town != null ? ColourOf(town.GetComponent<Renderer>(), out sm) : new Color(0.19f, 0.19f, 0.2f);
            var mat = Paint(col, FieldHalf * 2f, true, sm);
            // the middle line, every metre, the corners rounded off
            var line = new List<Vector2>();
            for (int i = 0; i + 1 < FieldRoute.Length; i++)
            {
                float l = Vector2.Distance(FieldRoute[i], FieldRoute[i + 1]);
                int n = Mathf.Max(1, Mathf.CeilToInt(l));
                for (int k = 0; k < n; k++) line.Add(Vector2.Lerp(FieldRoute[i], FieldRoute[i + 1], k / (float)n));
            }
            line.Add(FieldRoute[FieldRoute.Length - 1]);
            for (int it = 0; it < 6; it++) for (int i = 1; i + 1 < line.Count; i++) line[i] = (line[i - 1] + line[i] * 2f + line[i + 1]) * 0.25f;
            const int across = 9;
            // (where it meets the road to town it's as high as that road's painted top, and comes down onto the ground over a few
            // metres; the bit of it under that road's end stays under it)
            float townTop = town != null ? town.transform.position.y + Mathf.Abs(town.transform.lossyScale.y) * 0.5f : float.NaN;
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            float run = 0f;
            for (int i = 0; i < line.Count; i++)
            {
                Vector2 d = line[Mathf.Min(i + 1, line.Count - 1)] - line[Mathf.Max(i - 1, 0)];
                Vector2 side = new Vector2(d.y, -d.x).normalized;
                if (i > 0) run += Vector2.Distance(line[i], line[i - 1]);
                for (int j = 0; j < across; j++)
                {
                    float f = j / (float)(across - 1);
                    Vector2 q = line[i] + side * Mathf.Lerp(-FieldHalf, FieldHalf, f);
                    // (on the ground as it lies: the highest of it round about, so the dirt doesn't show through)
                    float y = float.MinValue;
                    for (int s = 0; s < 4; s++) { Vector2 o = new Vector2((s & 1) == 0 ? -0.35f : 0.35f, (s & 2) == 0 ? -0.35f : 0.35f); y = Mathf.Max(y, site.NativeY(new Vector3(q.x + o.x, 0f, q.y + o.y))); }
                    y += 0.035f;
                    if (!float.IsNaN(townTop))
                    {
                        float on = Vector2.Dot(q - TownEnd, TownOn);
                        if (on < -0.05f) y = Mathf.Min(y, townTop - 0.03f);
                        else if (on < 6f) y = Mathf.Max(y, Mathf.Lerp(townTop + 0.012f, y, Mathf.SmoothStep(0f, 1f, on / 6f)));
                    }
                    v.Add(new Vector3(q.x, y, q.y));
                    uv.Add(new Vector2(f, run / Repeat));
                }
                if (i == 0) continue;
                int b0 = (i - 1) * across, b1 = i * across;
                for (int j = 0; j + 1 < across; j++) { tri.Add(b0 + j); tri.Add(b1 + j); tri.Add(b0 + j + 1); tri.Add(b0 + j + 1); tri.Add(b1 + j); tri.Add(b1 + j + 1); }
            }
            var mesh = new Mesh { name = "Field road", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetTriangles(tri, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            // (facing up)
            if (mesh.normals.Length > 0 && mesh.normals[across / 2].y < 0f) { tri.Reverse(); mesh.SetTriangles(tri, 0); mesh.RecalculateNormals(); }
            field = new GameObject("Field road");
            field.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = field.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            made.Add(field);
            FieldBuilds++;
        }
    }
}
