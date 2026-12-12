using System.Collections.Generic;
using FPSBase.Mining;
using UnityEngine;

namespace FPSBase.World
{
    /// <summary>
    /// (Dec 8 2026, "the roads are poking through and dont adjust if i change the road. and it dosent delete the old road. it should
    /// be counted as a road but a differnt way. like maybe a blue boarder outlining the road?") The forest roads can be dug, and their
    /// dirt strips are drawn in 224 m blocks, each drawn again when the ground under its road changes: where the ground's been dug,
    /// filled or piled on, the strip is gone and a blue line along each edge, lying on the ground as it is now, shows where the road
    /// runs. It's still a road there (the map, the drivers' routes). Put the ground back as it was and the strip comes back.
    /// </summary>
    public class ForestRoadLive : MonoBehaviour
    {
        /// <summary>(tests) false: the strips drawn once with the map and the road's middle not diggable (the way before).</summary>
        public static bool On = System.Environment.GetEnvironmentVariable("OLD_FOREST_ROADS") != "1";
        public const float Block = 224f;
        /// <summary>How far the ground (on average across the road) has to be from how it was made for the road there to count as changed (m).</summary>
        public const float ChangedBy = 0.1f;
        /// <summary>(tests) blocks drawn again, and road points counted as changed now.</summary>
        public static int Rebuilds, ChangedPoints;

        static ForestRoadLive instance;
        static List<List<Vector3>> roads;
        static bool[][] changed, overWater;
        // (each stretch's blue edge lines: the ground's height at its left and right edge at 0, 1/4 .. 1 of the way to the next point,
        // as it was last read: a piece asleep isn't there to read)
        static float[][] edgeY;
        const int Sub = 4;
        static readonly float[] across = { -2.2f, -1.1f, 0f, 1.1f, 2.2f };
        class Piece { public GameObject go; public MeshFilter mf; public MeshRenderer mr; public bool due; public int blue, dirt, draped; public readonly List<Vector2Int> segs = new(); }
        static readonly Dictionary<Vector2Int, Piece> blocks = new();
        static readonly Dictionary<Vector2Int, List<Vector2Int>> byTile = new();
        static readonly Dictionary<DigSite, int> seen = new();
        static readonly List<(int n, DigSite s)> alive = new();
        static Material dirtM, gravelM, blueM;
        float tick;

        static Vector2Int BlockOf(Vector3 p) => new Vector2Int(Mathf.FloorToInt(p.x / Block), Mathf.FloorToInt(p.z / Block));

        /// <summary>The roads drawn (with the map, under `parent`).</summary>
        public static void Make(Transform parent, List<List<Vector3>> list, List<(int road, int a, int b)> bridges)
        {
            if (instance == null) { var g = new GameObject("Forest roads (live)"); DontDestroyOnLoad(g); instance = g.AddComponent<ForestRoadLive>(); }
            foreach (var b in blocks.Values) if (b.go != null) Destroy(b.go);
            blocks.Clear(); byTile.Clear(); seen.Clear();
            ChangedPoints = 0;
            if (dirtM == null)
            {
                dirtM = Lit("Forest road dirt", new Color(0.47f, 0.38f, 0.27f), 0.08f);
                gravelM = Lit("Forest road gravel", new Color(0.55f, 0.5f, 0.42f), 0.08f);
                _ = OutlineMaterial;
            }
            roads = list;
            // (a lot changing hands: the roads on it are drawn again, blue lines or not)
            PropertyMarket.Changed -= LotsChanged; PropertyMarket.Changed += LotsChanged;
            changed = new bool[list.Count][]; overWater = new bool[list.Count][]; edgeY = new float[list.Count][];
            var root = new GameObject("Forest roads");
            root.transform.SetParent(parent, false);
            for (int r = 0; r < list.Count; r++)
            {
                var rd = list[r];
                changed[r] = new bool[rd.Count]; overWater[r] = new bool[rd.Count]; edgeY[r] = new float[rd.Count * (Sub + 1) * 2]; for (int j = 0; j < edgeY[r].Length; j++) edgeY[r][j] = float.NaN;
                foreach (var (road, a, b) in bridges) if (road == r) for (int q = a + 1; q < b; q++) overWater[r][q] = true;
                for (int i = 0; i < rd.Count; i++)
                {
                    // (the country pieces this point's ground is read from)
                    Vector3 p = rd[i], q = rd[Mathf.Min(i + 1, rd.Count - 1)];
                    var k0 = CountryGround.KeyAt(Mathf.Min(p.x, q.x) - 3f, Mathf.Min(p.z, q.z) - 3f);
                    var k1 = CountryGround.KeyAt(Mathf.Max(p.x, q.x) + 3f, Mathf.Max(p.z, q.z) + 3f);
                    for (int kz = k0.y; kz <= k1.y; kz++)
                        for (int kx = k0.x; kx <= k1.x; kx++)
                        {
                            var k = new Vector2Int(kx, kz);
                            if (!byTile.TryGetValue(k, out var l)) byTile[k] = l = new List<Vector2Int>();
                            l.Add(new Vector2Int(r, i));
                        }
                    if (i + 1 >= rd.Count) continue;
                    var bk = BlockOf((p + q) * 0.5f);
                    if (!blocks.TryGetValue(bk, out var pc))
                    {
                        pc = new Piece { go = new GameObject($"Forest roads {bk.x},{bk.y}") };
                        pc.go.transform.SetParent(root.transform, false);
                        pc.mf = pc.go.AddComponent<MeshFilter>();
                        pc.mr = pc.go.AddComponent<MeshRenderer>();
                        blocks[bk] = pc;
                    }
                    pc.segs.Add(new Vector2Int(r, i));
                }
            }
            foreach (var b in blocks.Values) Build(b);
        }

        /// <summary>The blue the outlines of roads on dug ground are drawn in (the forest roads' and the lot roads').</summary>
        public static Material OutlineMaterial
        {
            get
            {
                if (blueM == null) { blueM = Lit("Forest road outline", new Color(0.08f, 0.42f, 1f), 0.25f); blueM.SetColor("_EmissiveColor", new Color(0.05f, 0.25f, 0.8f) * 0.6f); }
                return blueM;
            }
        }

        static Material Lit(string name, Color c, float smooth)
        {
            var m = new Material(Shader.Find("HDRP/Lit")) { name = name };
            m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", 0f);
            return m;
        }

        static Vector3 Side(List<Vector3> rd, int i)
        {
            Vector3 d = rd[Mathf.Min(i + 1, rd.Count - 1)] - rd[Mathf.Max(i - 1, 0)]; d.y = 0f;
            return new Vector3(d.z, 0f, -d.x).normalized;
        }

        /// <summary>The ground's height at a point, from the country piece that's whole there (NaN if none is).</summary>
        static float Ground(float x, float z, bool orig)
        {
            var s = CountryGround.SiteAt(x, z);
            if (s == null || !s.Live) return float.NaN;
            var p = new Vector3(x, 0f, z);
            return orig ? s.OriginalY(p) : s.SurfaceY(p);
        }

        /// <summary>Is the road at this point changed (and where's the ground at its edges now)? True if anything about it is different.</summary>
        static bool Check(int r, int i)
        {
            var rd = roads[r];
            if (overWater[r][i]) return false;
            Vector3 p = rd[i], side = Side(rd, i);
            float sum = 0f; int n = 0;
            foreach (float a in across)
            {
                Vector3 q = p + side * a;
                float now = Ground(q.x, q.z, false), was = Ground(q.x, q.z, true);
                if (float.IsNaN(now) || float.IsNaN(was)) continue;
                sum += Mathf.Abs(now - was); n++;
            }
            if (n == 0) return false;
            bool c = sum / n > ChangedBy;
            bool any = c != changed[r][i];
            if (c != changed[r][i]) { changed[r][i] = c; ChangedPoints += c ? 1 : -1; }
            // (changed here or next to here: drawn again, the blue lines on the ground as it is now)
            return any || c || (i > 0 && changed[r][i - 1]) || (i + 1 < rd.Count && changed[r][i + 1]);
        }

        /// <summary>A country piece about to sleep (or after its ground's read from a save): the road on it checked first.</summary>
        public static void CheckSite(DigSite s)
        {
            if (!On || roads == null || s == null || !s.Live) return;
            var k = CountryGround.KeyAt(s.ownRect.center.x, s.ownRect.center.y);
            seen[s] = s.HeightEdits;
            if (!s.Worked || !byTile.TryGetValue(k, out var pts)) return;
            foreach (var v in pts) if (Check(v.x, v.y)) Due(v.x, v.y);
        }

        static void LotsChanged()
        {
            if (roads == null) return;
            foreach (var b in blocks.Values)
                foreach (var sg in b.segs)
                    if (changed[sg.x][sg.y] || changed[sg.x][sg.y + 1]) { b.due = true; break; }
        }

        /// <summary>(Dec 10 2026, "the dirt roads turn to the blue lined roads like my property on property i dont own, and on roads that are
        /// public") The blue lines are for a road on your own land; anywhere else (a public road, a lot that isn't yours) a dug road's dirt
        /// strip lies on the ground as it is now, and where it's been dug out or piled on deep, it's just gone.</summary>
        static bool MineAt(Vector3 p)
        {
            var mk = PropertyMarket.Instance;
            var l = mk != null ? mk.At(p) : null;
            return l != null && !l.crown && l.owner != 0 && l.owner == PropertyMarket.Me;
        }
        /// <summary>(tests) dug road pieces drawn lying on the ground (not yours: no blue lines).</summary>
        public static int DrapedNow { get { int n = 0; foreach (var b in blocks.Values) n += b.draped; return n; } }

        static void Due(int r, int i)
        {
            var rd = roads[r];
            for (int j = Mathf.Max(0, i - 1); j <= i && j + 1 < rd.Count; j++)
                if (blocks.TryGetValue(BlockOf((rd[j] + rd[j + 1]) * 0.5f), out var b)) b.due = true;
        }

        void LateUpdate()
        {
            if (!On || roads == null || !WorldGen.Generated) return;
            if ((tick -= Time.unscaledDeltaTime) <= 0f)
            {
                tick = 0.2f;
                CountryGround.AliveTiles(alive);
                foreach (var (_, s) in alive)
                {
                    if (s == null || !s.Live) continue;
                    if (seen.TryGetValue(s, out int e) && e == s.HeightEdits) continue;
                    CheckSite(s);
                }
                if (seen.Count > 400) { var gone = new List<DigSite>(); foreach (var s in seen.Keys) if (s == null) gone.Add(s); foreach (var s in gone) seen.Remove(s); }
            }
            // (one block drawn again a frame)
            foreach (var b in blocks.Values) if (b.due) { Build(b); break; }
        }

        static void Build(Piece b)
        {
            b.due = false;
            var v = new List<Vector3>(); var dirt = new List<int>(); var gravel = new List<int>(); var blue = new List<int>(); int draped = 0;
            void Quad(List<int> t, Vector3 a0, Vector3 a1, Vector3 b0, Vector3 b1)
            {
                int i = v.Count; v.Add(a0); v.Add(a1); v.Add(b0); v.Add(b1);
                // (a0 left, a1 right at the start; b0, b1 at the end: facing up)
                t.Add(i); t.Add(i + 3); t.Add(i + 1); t.Add(i); t.Add(i + 2); t.Add(i + 3);
            }
            foreach (var sg in b.segs)
            {
                int r = sg.x, i = sg.y;
                var rd = roads[r];
                if (overWater[r][i] || overWater[r][i + 1]) continue;
                Vector3 p = rd[i], q = rd[i + 1], sp = Side(rd, i), sq = Side(rd, i + 1);
                if (!changed[r][i] && !changed[r][i + 1])
                {
                    Vector3 up = Vector3.up * 0.07f, up2 = Vector3.up * 0.105f;
                    float h = WorldGen.ForestRoadHalf - 0.3f;
                    Quad(dirt, p + up - sp * h, p + up + sp * h, q + up - sq * h, q + up + sq * h);
                    foreach (float lat in new[] { -0.9f, 0.9f })
                        Quad(gravel, p + up2 + sp * (lat - 0.28f), p + up2 + sp * (lat + 0.28f), q + up2 + sq * (lat - 0.28f), q + up2 + sq * (lat + 0.28f));
                    continue;
                }
                if (!MineAt((p + q) * 0.5f))
                {
                    // not your land: the strip on the ground as it is (gone where it's dug out or piled on deep)
                    float h = WorldGen.ForestRoadHalf - 0.3f;
                    float[] lats = { -h, -h * 0.5f, 0f, h * 0.5f, h };
                    for (int k = 0; k < Sub; k++)
                    {
                        float t0 = k / (float)Sub, t1 = (k + 1) / (float)Sub;
                        Vector3 c0 = Vector3.Lerp(p, q, t0), c1 = Vector3.Lerp(p, q, t1);
                        Vector3 s0 = Vector3.Lerp(sp, sq, t0).normalized, s1 = Vector3.Lerp(sp, sq, t1).normalized;
                        float off = 0f; int nOff = 0;
                        Vector3 On(Vector3 c, Vector3 s, float lat, float up)
                        {
                            Vector3 at = c + s * lat;
                            float now = Ground(at.x, at.z, false), was = Ground(at.x, at.z, true);
                            if (float.IsNaN(now)) now = c.y;
                            if (!float.IsNaN(was)) { off += Mathf.Abs(now - was); nOff++; }
                            at.y = now + up; return at;
                        }
                        var row0 = new Vector3[lats.Length]; var row1 = new Vector3[lats.Length];
                        for (int j = 0; j < lats.Length; j++) { row0[j] = On(c0, s0, lats[j], 0.07f); row1[j] = On(c1, s1, lats[j], 0.07f); }
                        if (nOff > 0 && off / nOff > 0.5f) continue; // (dug out or piled on deep: no road on it)
                        for (int j = 0; j + 1 < lats.Length; j++) Quad(dirt, row0[j], row0[j + 1], row1[j], row1[j + 1]);
                        foreach (float lat in new[] { -0.9f, 0.9f })
                            Quad(gravel, On(c0, s0, lat - 0.28f, 0.105f), On(c0, s0, lat + 0.28f, 0.105f), On(c1, s1, lat - 0.28f, 0.105f), On(c1, s1, lat + 0.28f, 0.105f));
                        draped++;
                    }
                    continue;
                }
                // the blue lines along its edges, on the ground as it is
                var e = edgeY[r];
                for (int k = 0; k <= Sub; k++)
                {
                    float t = k / (float)Sub;
                    Vector3 c = Vector3.Lerp(p, q, t), sd = Vector3.Lerp(sp, sq, t).normalized;
                    for (int lr = 0; lr < 2; lr++)
                    {
                        Vector3 at = c + sd * (lr == 0 ? -WorldGen.ForestRoadHalf : WorldGen.ForestRoadHalf);
                        float y = Ground(at.x, at.z, false);
                        int ix = (i * (Sub + 1) + k) * 2 + lr;
                        if (!float.IsNaN(y)) e[ix] = y;
                    }
                }
                for (int k = 0; k < Sub; k++)
                {
                    float t0 = k / (float)Sub, t1 = (k + 1) / (float)Sub;
                    Vector3 c0 = Vector3.Lerp(p, q, t0), c1 = Vector3.Lerp(p, q, t1);
                    Vector3 s0 = Vector3.Lerp(sp, sq, t0).normalized, s1 = Vector3.Lerp(sp, sq, t1).normalized;
                    for (int lr = 0; lr < 2; lr++)
                    {
                        float off = lr == 0 ? -WorldGen.ForestRoadHalf : WorldGen.ForestRoadHalf;
                        float y0 = e[(i * (Sub + 1) + k) * 2 + lr], y1 = e[(i * (Sub + 1) + k + 1) * 2 + lr];
                        if (float.IsNaN(y0)) y0 = c0.y; if (float.IsNaN(y1)) y1 = c1.y;
                        Vector3 a = c0 + s0 * off, bb = c1 + s1 * off;
                        a.y = y0 + 0.06f; bb.y = y1 + 0.06f;
                        const float w = 0.14f;
                        Quad(blue, a - s0 * w, a + s0 * w, bb - s1 * w, bb + s1 * w);
                    }
                }
            }
            var mesh = b.mf.sharedMesh;
            if (mesh == null) { mesh = new Mesh { name = b.go.name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 }; b.mf.sharedMesh = mesh; }
            mesh.Clear();
            var mats = new List<Material>(); var subs = new List<List<int>>();
            if (dirt.Count > 0) { mats.Add(dirtM); subs.Add(dirt); mats.Add(gravelM); subs.Add(gravel); }
            if (blue.Count > 0) { mats.Add(blueM); subs.Add(blue); }
            mesh.SetVertices(v);
            mesh.subMeshCount = subs.Count;
            for (int s = 0; s < subs.Count; s++) mesh.SetTriangles(subs[s], s);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            b.mr.sharedMaterials = mats.ToArray();
            b.mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            b.mr.enabled = subs.Count > 0;
            b.blue = blue.Count / 6; b.dirt = dirt.Count / 6; b.draped = draped;
            Rebuilds++;
        }

        /// <summary>(tests) blue line pieces drawn now, and dirt strip pieces.</summary>
        public static int BlueNow { get { int n = 0; foreach (var b in blocks.Values) n += b.blue; return n; } }
        public static int DirtNow { get { int n = 0; foreach (var b in blocks.Values) n += b.dirt; return n; } }
        /// <summary>(tests) is the road's dirt strip drawn at this point (false where it's changed), and is there a blue line there.</summary>
        public static bool Changed(Vector3 at)
        {
            if (roads == null) return false;
            float best = 1e9f; bool c = false;
            for (int r = 0; r < roads.Count; r++)
                for (int i = 0; i < roads[r].Count; i++)
                {
                    float d = (new Vector2(roads[r][i].x - at.x, roads[r][i].z - at.z)).sqrMagnitude;
                    if (d < best) { best = d; c = changed[r][i]; }
                }
            return c;
        }
    }
}
