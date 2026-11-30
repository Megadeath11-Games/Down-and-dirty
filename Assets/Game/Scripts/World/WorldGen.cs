using System.Collections.Generic;
using System.IO;
using FPSBase.Mining;
using UnityEngine;
using UnityEngine.Rendering;

namespace FPSBase.World
{
    /// <summary>The settings a generated map is made from: the same seed and settings always make the same map.</summary>
    [System.Serializable]
    public struct MapSettings
    {
        public bool generated;          // false: the hand-made map
        public int seed;
        [Range(0f, 1f)] public float hills, cliffs, mountains;
        public int rivers;              // 0..4
        public int size;                // 1: 1.2 x 0.6 km (the maps before Update 83), 2: 1.8 x 1.8 km

        public static MapSettings Default => new MapSettings { generated = true, seed = 12345, hills = 0.5f, cliffs = 0.25f, mountains = 0.4f, rivers = 2, size = 2 };
        public bool Big => size >= 2;

        public void Write(BinaryWriter w) { w.Write(generated); w.Write(seed); w.Write(hills); w.Write(cliffs); w.Write(mountains); w.Write(rivers); w.Write(size); }
        /// <summary>(`hasSize` false: a save from before the bigger maps, which were all the small size)</summary>
        public static MapSettings Read(BinaryReader r, bool hasSize = true)
        {
            var s = new MapSettings { generated = r.ReadBoolean(), seed = r.ReadInt32(), hills = r.ReadSingle(), cliffs = r.ReadSingle(), mountains = r.ReadSingle(), rivers = r.ReadInt32() };
            s.size = hasSize ? Mathf.Clamp(r.ReadInt32(), 1, 2) : 1;
            return s;
        }
    }

    /// <summary>
    /// Procedural maps (Nov 27 2026): the two big landscape terrains are reshaped from a seed: hills, cliffs (terraced
    /// faces), mountain ranges toward the edges, rivers in carved channels with water. The starting area (the claim
    /// with its gold, the outpost's stores, the road east to town and the town itself) stays exactly as it is. Every
    /// generated map has a main highway north to south past the start area, with bridges over the rivers and a power
    /// line along it. Runs in the live scene when a new world starts, a saved one loads, or a friend joins one.
    /// </summary>
    public static partial class WorldGen
    {
        /// <summary>The settings of the map in play (generated = false for the hand-made one).</summary>
        public static MapSettings Current;
        public static bool Generated => Current.generated;
        /// <summary>Fired once a map has been generated (the property market lays out its lots).</summary>
        public static event System.Action OnGenerated;

        // the world the big terrains cover, a sample every 600/512 m: the two in the scene (x -300..900, z -300..300) on a
        // small map; on a big one (Nov 28 2026, "make the proc gen maps 4x bigger") seven more made round them, 3 x 3 in all,
        // x and z -900..900, the start area in the middle
        static float X0 = -300f, Z0 = -300f, W = 1200f, H = 600f;
        const float Span = 600f;
        const int Res = 513;
        static int ResX = 1025, ResZ = 513;
        const float Cell = Span / (Res - 1);
        static float farOut = 430f;
        /// <summary>The ground the generated map covers (x, z).</summary>
        public static Rect Bounds => new Rect(X0, Z0, W, H);
        /// <summary>On the highway (`pad` metres either side of its edges), within the map.</summary>
        public static bool OnHighway(float x, float z, float pad) => Generated && hwX != null && z >= Z0 && z <= Z0 + H && Mathf.Abs(x - HighwayX(z)) < HighwayHalf + pad;
        const float BaseY = -12f, SizeY = 200f; // the reshaped terrains reach from 12 m below the start area to 188 m above

        // what stays as it is (from the map builder)
        static readonly Rect Field = new Rect(-40f, -196f, 256f, 256f);
        static readonly Vector2 Outpost = new Vector2(60f, 88f);
        static readonly Vector2 RoadA = new Vector2(216.5f, 22f), RoadB = new Vector2(366f, 10f);
        static readonly Vector2 Town = new Vector2(470f, 10f);
        static readonly Rect TownField = new Rect(358f, -102f, 224f, 224f);

        public const float HighwayHalf = 6.5f;   // two lanes and shoulders
        const float CorridorHalf = 9f, CorridorBlend = 22f;

        // ---------------------------------------------------------------- what the map is like (for the lots)

        static float[,] height;        // world y, [z, x] over the whole map
        static float[,] riverD;        // distance to the nearest river's middle
        static float[] hwX, hwY;       // the highway's middle and road height every metre of z (index z - Z0)
        static int NZ => Mathf.RoundToInt(H) + 1;
        /// <summary>A river or a creek: its middle from the top end down (the bed's height), how wide and deep its water is, and
        /// how much flows down it (m3/s).</summary>
        public struct River { public List<Vector3> path; public float halfWidth, depth, flow; public bool creek; }
        public static int CreekCount { get { int n = 0; foreach (var r in Rivers) if (r.creek) n++; return n; } }
        static float[,] waterLevel, waterHalf; // the water's top at the nearest river or creek, and its half width
        public static readonly List<River> Rivers = new();
        public static readonly List<Vector2> BridgeSpans = new(); // z from..to

        /// <summary>The highway's middle (x) at this z.</summary>
        public static float HighwayX(float z) => hwX == null ? 0f : hwX[Mathf.Clamp(Mathf.RoundToInt(z - Z0), 0, hwX.Length - 1)];
        public static float HighwayY(float z) => hwY == null ? 0f : hwY[Mathf.Clamp(Mathf.RoundToInt(z - Z0), 0, hwY.Length - 1)];
        /// <summary>The ground height on the generated map (world y).</summary>
        public static float GroundY(float x, float z)
        {
            if (height == null) return 0f;
            float fx = Mathf.Clamp((x - X0) / Cell, 0f, ResX - 1.001f), fz = Mathf.Clamp((z - Z0) / Cell, 0f, ResZ - 1.001f);
            int ix = (int)fx, iz = (int)fz; float tx = fx - ix, tz = fz - iz;
            return Mathf.Lerp(Mathf.Lerp(height[iz, ix], height[iz, ix + 1], tx), Mathf.Lerp(height[iz + 1, ix], height[iz + 1, ix + 1], tx), tz);
        }
        /// <summary>How far to the edge of the nearest river's or creek's water (less than 0 in it; a big number with none near).</summary>
        public static float WaterEdge(float x, float z)
        {
            if (riverD == null || waterHalf == null) return 1e6f;
            int ix = Mathf.Clamp(Mathf.RoundToInt((x - X0) / Cell), 0, ResX - 1), iz = Mathf.Clamp(Mathf.RoundToInt((z - Z0) / Cell), 0, ResZ - 1);
            return riverD[iz, ix] - waterHalf[iz, ix];
        }
        /// <summary>The top of the water of the nearest river or creek as it runs untouched (very low with none near).</summary>
        public static float WaterLevel(float x, float z)
        {
            if (waterLevel == null) return -1e6f;
            float fx = Mathf.Clamp((x - X0) / Cell, 0f, ResX - 1.001f), fz = Mathf.Clamp((z - Z0) / Cell, 0f, ResZ - 1.001f);
            int ix = Mathf.RoundToInt(fx), iz = Mathf.RoundToInt(fz);
            return riverD[iz, ix] > 60f ? -1e6f : waterLevel[iz, ix];
        }
        /// <summary>How far to the nearest river's middle (a big number with no river near).</summary>
        public static float RiverDistance(float x, float z)
        {
            if (riverD == null) return 1e6f;
            int ix = Mathf.Clamp(Mathf.RoundToInt((x - X0) / Cell), 0, ResX - 1), iz = Mathf.Clamp(Mathf.RoundToInt((z - Z0) / Cell), 0, ResZ - 1);
            return riverD[iz, ix];
        }

        /// <summary>0 out in the country, 1 where the hand-made map must stay as it is (start area, stores, road to town, town).</summary>
        public static float Protected(float x, float z)
        {
            var p = new Vector2(x, z);
            float m = 0f;
            m = Mathf.Max(m, 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(8f, 70f, OutsideRect(p, Field))));
            m = Mathf.Max(m, 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(30f, 90f, Vector2.Distance(p, Outpost))));
            m = Mathf.Max(m, 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(120f, 180f, Vector2.Distance(p, new Vector2(40f, -40f)))));
            m = Mathf.Max(m, 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(10f, 45f, SegDist(p, RoadA, RoadB))));
            m = Mathf.Max(m, 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(128f, 198f, Vector2.Distance(p, Town))));
            m = Mathf.Max(m, 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(8f, 60f, OutsideRect(p, TownField))));
            return m;
        }

        static float OutsideRect(Vector2 p, Rect r)
        {
            float dx = Mathf.Max(r.xMin - p.x, 0f, p.x - r.xMax), dz = Mathf.Max(r.yMin - p.y, 0f, p.y - r.yMax);
            return Mathf.Sqrt(dx * dx + dz * dz);
        }
        static float SegDist(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a; float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return Vector2.Distance(p, a + ab * t);
        }

        // ---------------------------------------------------------------- the shape of the land

        static float ox1, oz1, ox2, oz2, ox3, oz3, ox4, oz4;

        static float Fbm(float x, float z, float ox, float oz, int oct)
        {
            float s = 0f, a = 1f, f = 1f, n = 0f;
            for (int i = 0; i < oct; i++) { s += a * Mathf.PerlinNoise(x * f + ox, z * f + oz); n += a; a *= 0.5f; f *= 2.03f; }
            return s / n;
        }

        /// <summary>The generated land (world y) before the highway and rivers.</summary>
        static float Land(MapSettings s, float x, float z)
        {
            float hills = (Fbm(x / 230f, z / 230f, ox1, oz1, 4) - 0.3f) * 1.6f;
            float h = Mathf.Max(0f, hills) * 30f * s.hills + Fbm(x / 60f, z / 60f, ox2, oz2, 2) * 2.5f * s.hills;
            // mountain ranges: ridged noise, highest toward the map's edges, in bands where a range runs
            float far = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(200f, farOut, Vector2.Distance(new Vector2(x, z), new Vector2(150f, -20f))));
            float band = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.35f, 0.65f, Fbm(x / 700f, z / 700f, ox3, oz3, 2)));
            float ridge = 0f, a = 1f, f = 1f / 260f, n = 0f;
            for (int i = 0; i < 4; i++)
            {
                float r = 1f - Mathf.Abs(Mathf.PerlinNoise(x * f + ox4 + i * 7.1f, z * f + oz4 - i * 3.3f) * 2f - 1f);
                ridge += r * r * a; n += a; a *= 0.5f; f *= 2.1f;
            }
            ridge /= n;
            h += ridge * ridge * 150f * s.mountains * far * (0.35f + 0.65f * band);
            // cliffs: in some places the land steps up in terraces with steep faces
            if (s.cliffs > 0.01f)
            {
                float where = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.42f, 0.58f, Fbm(x / 300f, z / 300f, oz2, ox1, 2)));
                const float step = 7f;
                float t = h / step, fl = Mathf.Floor(t), k = t - fl;
                float terr = (fl + Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.4f, 0.6f, k))) * step;
                h = Mathf.Lerp(h, terr, s.cliffs * where);
            }
            return h;
        }

        // ---------------------------------------------------------------- generate

        static Terrain main, east;
        static GameObject built;

        /// <summary>Make the map for these settings in the running scene (does nothing for the hand-made map).</summary>
        public static void Generate(MapSettings s)
        {
            if (!s.generated) return;
            if (Current.generated && Current.seed == s.seed && Current.hills == s.hills && Current.cliffs == s.cliffs &&
                Current.mountains == s.mountains && Current.rivers == s.rivers && Current.size == s.size && built != null) return; // (already this map)
            var t0 = Time.realtimeSinceStartup;
            FindTerrains();
            if (main == null || east == null) { Debug.LogWarning("[WorldGen] the landscape terrains weren't found"); return; }
            if (s.size < 1) s.size = 1;
            Current = s;
            if (s.Big) { X0 = -900f; Z0 = -900f; W = 1800f; H = 1800f; farOut = 760f; }
            else { X0 = -300f; Z0 = -300f; W = 1200f; H = 600f; farOut = 430f; }
            ResX = Mathf.RoundToInt(W / Span) * (Res - 1) + 1; ResZ = Mathf.RoundToInt(H / Span) * (Res - 1) + 1;
            var rng = new System.Random(s.seed);
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            ox1 = R(0f, 900f); oz1 = R(0f, 900f); ox2 = R(0f, 900f); oz2 = R(0f, 900f);
            ox3 = R(0f, 900f); oz3 = R(0f, 900f); ox4 = R(0f, 900f); oz4 = R(0f, 900f);

            // the ground as it was (the start area keeps it), and where the nature stood on it
            var orig = new float[ResZ, ResX];
            for (int z = 0; z < ResZ; z++)
                for (int x = 0; x < ResX; x++) orig[z, x] = OldY(X0 + x * Cell, Z0 + z * Cell);
            var nature = GameObject.Find("Nature");
            foreach (var g in natureAdded) if (g != null) { g.transform.SetParent(null); Object.Destroy(g); }
            natureAdded.Clear();
            var natureOld = new List<(Transform t, float y)>();
            if (nature != null)
                foreach (Transform c in nature.transform) natureOld.Add((c, OldY(c.position.x, c.position.z)));

            // the new land, blended into what stays
            height = new float[ResZ, ResX];
            var prot = new float[ResZ, ResX];
            for (int z = 0; z < ResZ; z++)
                for (int x = 0; x < ResX; x++)
                {
                    float wx = X0 + x * Cell, wz = Z0 + z * Cell;
                    float m = Protected(wx, wz);
                    prot[z, x] = m;
                    height[z, x] = m >= 0.999f ? orig[z, x] : Mathf.Lerp(Land(s, wx, wz), orig[z, x], m);
                }

            BuildHighwayLine(s, rng, orig);
            CarveHighway();
            PlanRivers(s, rng, prot);
            waterLevel = new float[ResZ, ResX]; waterHalf = new float[ResZ, ResX];
            CarveRivers(prot, Rivers, false);
            // (Nov 28 2026, "add small creeks coming down the mountains in the valleys or hills") creeks: from high up, down the
            // valleys the way water would run, into a river or out to a pond where the land hollows
            var creeks = PlanCreeks(s, rng, prot);
            CarveRivers(prot, creeks, true);
            Rivers.AddRange(creeks);
            FindBridges();
            // the lots (as they've always been laid out, on the ground as it is now), then the forest roads out to them, cut into it
            PropertyMarket.PlanLots();
            PlanForestRoads(PropertyMarket.PlannedLots, PropertyMarket.PlannedCrown);

            // into the terrains (on a big map the seven more round them made first, or kept from the last big map)
            var made = TilesFor(s);
            foreach (var t in new List<Terrain>(Tiles()))
                Apply(t, Mathf.RoundToInt((t.transform.position.x - X0) / Span) * (Res - 1), Mathf.RoundToInt((t.transform.position.z - Z0) / Span) * (Res - 1), made.Contains(t));
            foreach (var t in made) t.gameObject.SetActive(true); // (their low-poly drawing starts now, on the new ground)
            CountryGround.Clear(); // (the country dig ground was on the old land)
            foreach (var lp in Object.FindObjectsByType<LowPolyTerrain>(FindObjectsSortMode.None))
                if (!made.Contains(lp.GetComponent<Terrain>())) lp.Rebuild();
            // the nature: on the new ground, none in the rivers, on the road or on a cliff face. Stood on the ground as it's
            // drawn (Nov 28 2026, "there is floating trees"): the hills are drawn in facets over every second height, and on
            // a bump the heights in between stand above the facets, so a tree set on them floated
            if (nature != null)
            {
                foreach (var (t, y0) in natureOld)
                {
                    if (t == null) continue;
                    Vector3 p = t.position;
                    float ny = Protected(p.x, p.z) > 0.999f ? GroundY(p.x, p.z) : FootY(p.x, p.z);
                    bool keep = Mathf.Abs(p.x - HighwayX(p.z)) > CorridorHalf + 6f && WaterEdge(p.x, p.z) > 3f && Slope(p.x, p.z) < 0.9f && !OnForestRoad(p.x, p.z, 3f);
                    if (Protected(p.x, p.z) > 0.999f) keep = true;
                    if (!keep) { t.gameObject.SetActive(false); continue; }
                    t.position = new Vector3(p.x, p.y + (ny - y0), p.z);
                }
                if (s.Big) ScatterNature(s, nature.transform, natureOld);
                var nb = nature.GetComponent<NatureBatcher>();
                if (nb != null) nb.Rebuild();
            }

            BuildRoadAndPower(s);
            RiverWater.MapMade(); // (the rivers' and creeks' water: drawn, and run near you)
            FPSBase.Core.MapView.Instance?.Rebake();
            Debug.Log($"[WorldGen] map {s.seed}, {W:0} x {H:0} m (hills {s.hills:0.00}, cliffs {s.cliffs:0.00}, mountains {s.mountains:0.00}, {Rivers.Count} rivers) in {Time.realtimeSinceStartup - t0:0.0} s");
            OnGenerated?.Invoke();
        }

        static void FindTerrains()
        {
            main = east = null;
            foreach (var t in Terrain.activeTerrains)
            {
                if (t == null || t.GetComponent<DigSite>() != null || t.terrainData == null || t.terrainData.size.x < 500f) continue;
                if (extra.Contains(t)) continue;
                float px = t.transform.position.x, pz = t.transform.position.z;
                if (Mathf.Abs(pz + 300f) > 1f) continue;
                if (Mathf.Abs(px + 300f) < 1f) main = t;
                else if (Mathf.Abs(px - 300f) < 1f) east = t;
            }
        }

        static float OldY(float x, float z)
        {
            if (x < -300f || x > 900f || z < -300f || z > 300f) return 0f; // (beyond the scene's own two: nothing stays out there)
            var t = x >= 300f && east != null ? east : main;
            return t.SampleHeight(new Vector3(x, 0f, z)) + t.transform.position.y;
        }

        // ---------------------------------------------------------------- the big map's other seven tiles

        static readonly List<Terrain> extra = new();
        static readonly List<GameObject> natureAdded = new();
        /// <summary>The big map's tiles made round the scene's two (for the test).</summary>
        public static int ExtraTiles { get { int n = 0; foreach (var t in extra) if (t != null) n++; return n; } }
        public static int NatureAdded => natureAdded.Count;

        static IEnumerable<Terrain> Tiles()
        {
            yield return main; yield return east;
            foreach (var t in extra) if (t != null) yield return t;
        }

        /// <summary>Make the big map's other tiles (inactive, to be shaped first), or take them away for a small map: the new ones.</summary>
        static List<Terrain> TilesFor(MapSettings s)
        {
            var made = new List<Terrain>();
            extra.RemoveAll(t => t == null);
            if (!s.Big) { DropTiles(); return made; }
            if (extra.Count > 0) return made;
            var lpMain = main.GetComponent<LowPolyTerrain>();
            var tcMain = main.GetComponent<TerrainCollider>();
            for (int j = 0; j < 3; j++)
                for (int i = 0; i < 3; i++)
                {
                    float x = X0 + i * Span, z = Z0 + j * Span;
                    if (j == 1 && (i == 1 || i == 2)) continue; // (the scene's own two)
                    var go = new GameObject($"Terrain (generated {x:0}, {z:0})");
                    go.SetActive(false);
                    go.layer = main.gameObject.layer;
                    go.transform.position = new Vector3(x, BaseY, z);
                    var t = go.AddComponent<Terrain>();
                    var tc = go.AddComponent<TerrainCollider>();
                    t.terrainData = main.terrainData; tc.terrainData = main.terrainData; // (Apply gives it its own)
                    t.materialTemplate = main.materialTemplate;
                    t.heightmapPixelError = main.heightmapPixelError; t.basemapDistance = main.basemapDistance;
                    t.drawHeightmap = false; t.drawTreesAndFoliage = false;
                    if (tcMain != null) tc.sharedMaterial = tcMain.sharedMaterial;
                    FPSBase.Vehicles.ToolColliders.NewGround(tc);
                    if (lpMain != null)
                    {
                        var lp = go.AddComponent<LowPolyTerrain>();
                        lp.materials = lpMain.materials; lp.step = lpMain.step; lp.chunkCells = lpMain.chunkCells;
                        lp.tuftMesh = lpMain.tuftMesh; lp.tuftMaterial = lpMain.tuftMaterial; lp.grassDrawDistance = lpMain.grassDrawDistance;
                        lp.excludeRect = default; lp.grassArea = default; lp.noGrassRadius = 0f;
                    }
                    extra.Add(t); made.Add(t);
                }
            return made;
        }

        static void DropTiles()
        {
            foreach (var t in extra)
            {
                if (t == null) continue;
                var d = t.terrainData;
                Object.Destroy(t.gameObject);
                if (d != null && (main == null || d != main.terrainData)) Object.Destroy(d);
            }
            extra.Clear();
        }

        /// <summary>Trees, bushes and rocks on the big map's other tiles, as thick as round the start area, from the same kinds.</summary>
        static void ScatterNature(MapSettings s, Transform root, List<(Transform t, float y)> old)
        {
            var kinds = new List<(Transform t, float lift)>();
            foreach (var (t, _) in old)
            {
                if (t == null || !t.gameObject.activeSelf || t.GetComponent<MeshRenderer>() == null) continue;
                if (t.name != "Pine" && t.name != "Tree" && t.name != "Bush" && t.name != "Boulder") continue;
                if (Protected(t.position.x, t.position.z) > 0.01f) continue;
                kinds.Add((t, t.position.y - GroundY(t.position.x, t.position.z)));
            }
            if (kinds.Count == 0) return;
            // how thick they stand out in the country round the start area (the scene's two tiles, less what's kept clear)
            float density = kinds.Count / (1200f * 600f * 0.6f);
            var rng = new System.Random(s.seed * 7 + 3);
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            foreach (var tile in extra)
            {
                if (tile == null) continue;
                Vector3 o = tile.transform.position;
                int n = Mathf.RoundToInt(density * Span * Span);
                for (int k = 0; k < n; k++)
                {
                    float x = o.x + R(1f, Span - 1f), z = o.z + R(1f, Span - 1f);
                    var (tpl, lift) = kinds[rng.Next(kinds.Count)];
                    float yaw = R(0f, 360f), sc = R(0.85f, 1.2f);
                    if (OnHighway(x, z, CorridorHalf - HighwayHalf + 6f) || WaterEdge(x, z) < 3f || Slope(x, z) > 0.9f || OnForestRoad(x, z, 3f)) continue;
                    var g = Object.Instantiate(tpl.gameObject, root);
                    g.name = tpl.name;
                    g.transform.SetPositionAndRotation(new Vector3(x, FootY(x, z) + lift * sc, z), Quaternion.Euler(0f, yaw, 0f) * tpl.rotation);
                    g.transform.localScale = tpl.localScale * sc;
                    foreach (var mr in g.GetComponentsInChildren<MeshRenderer>(true)) mr.enabled = true; // (the batcher had hidden the one it was copied from)
                    natureAdded.Add(g);
                }
            }
        }

        /// <summary>The lowest the ground is drawn round a spot (a tree's or a rock's foot, so it never stands clear of it).</summary>
        public static float FootY(float x, float z)
        {
            float y = float.MaxValue;
            for (int k = 0; k < 5; k++)
            {
                float px = x + (k == 1 ? 0.7f : k == 2 ? -0.7f : 0f), pz = z + (k == 3 ? 0.7f : k == 4 ? -0.7f : 0f);
                float g = GroundY(px, pz);
                if (LowPolyTerrain.DrawnHeightAt(px, pz, out float d)) g = Mathf.Min(g, d);
                y = Mathf.Min(y, g);
            }
            return y;
        }

        public static float Slope(float x, float z)
        {
            float a = GroundY(x - 1.5f, z), b = GroundY(x + 1.5f, z), c = GroundY(x, z - 1.5f), d = GroundY(x, z + 1.5f);
            return new Vector2(b - a, d - c).magnitude / 3f;
        }

        static void Apply(Terrain t, int col0, int row0, bool fresh)
        {
            var data = Object.Instantiate(t.terrainData); // (never the saved asset)
            data.heightmapResolution = Res;
            data.size = new Vector3(Span, SizeY, Span);
            var hs = new float[Res, Res];
            for (int z = 0; z < Res; z++)
                for (int x = 0; x < Res; x++) hs[z, x] = Mathf.Clamp01((height[row0 + z, col0 + x] - BaseY) / SizeY);
            data.SetHeights(0, 0, hs);
            if (fresh)
            {
                // (copied from the start area's tile: none of its holes, cut under the dirt field there)
                int hr = data.holesResolution;
                var solid = new bool[hr, hr];
                for (int z = 0; z < hr; z++) for (int x = 0; x < hr; x++) solid[z, x] = true;
                data.SetHoles(0, 0, solid);
            }
            t.terrainData = data;
            var tc = t.GetComponent<TerrainCollider>();
            if (tc != null) tc.terrainData = data;
            var p = t.transform.position; t.transform.position = new Vector3(p.x, BaseY, p.z);
            t.Flush();
        }

        // ---------------------------------------------------------------- the highway

        static void BuildHighwayLine(MapSettings s, System.Random rng, float[,] orig)
        {
            int n = NZ, last = n - 1;
            hwX = new float[n]; hwY = new float[n];
            float x0 = 262f + (float)(rng.NextDouble() * 10.0 - 5.0);
            float amp = 10f + (float)rng.NextDouble() * 12f, per = 380f + (float)rng.NextDouble() * 320f, ph = (float)rng.NextDouble() * 6.28f;
            float amp2 = 3f + (float)rng.NextDouble() * 4f, per2 = 140f + (float)rng.NextDouble() * 80f;
            for (int i = 0; i <= last; i++)
            {
                float z = i + Z0;
                hwX[i] = Mathf.Clamp(x0 + amp * Mathf.Sin(z / per * 6.283f + ph) + amp2 * Mathf.Sin(z / per2 * 6.283f + ph * 2f), 236f, 284f);
            }
            // the road's height: the land along it, smoothed, no steeper than 7 %, level with the town road where they meet
            var raw = new float[n];
            for (int i = 0; i <= last; i++) raw[i] = GroundY(hwX[i], i + Z0);
            for (int pass = 0; pass < 3; pass++)
            {
                var sm = new float[n];
                for (int i = 0; i <= last; i++)
                {
                    float sum = 0f; int c = 0;
                    for (int k = -45; k <= 45; k += 3) { int j = Mathf.Clamp(i + k, 0, last); sum += raw[j]; c++; }
                    sm[i] = sum / c;
                }
                raw = sm;
            }
            // where it crosses the town road (z where the road's line passes the highway)
            float zj = RoadA.y;
            for (int i = 0; i <= last; i++)
            {
                float z = i + Z0;
                float t = Mathf.InverseLerp(RoadA.x, RoadB.x, hwX[i]);
                float rz = Mathf.Lerp(RoadA.y, RoadB.y, t);
                if (Mathf.Abs(rz - z) < 0.6f) { zj = z; break; }
            }
            var pinned = new bool[n];
            for (int i = 0; i <= last; i++)
            {
                float z = i + Z0, m = Protected(hwX[i], z);
                // (level with the town road where it crosses it; elsewhere near the start area it eases toward the old ground, graded)
                if (Mathf.Abs(z - zj) < 7f) { raw[i] = OrigAt(orig, hwX[i], zj); pinned[i] = true; }
                else raw[i] = Mathf.Lerp(raw[i], OrigAt(orig, hwX[i], z), m);
            }
            for (int it = 0; it < 8; it++)
            {
                for (int i = 1; i <= last; i++) if (!pinned[i]) raw[i] = Mathf.Clamp(raw[i], raw[i - 1] - 0.07f, raw[i - 1] + 0.07f);
                for (int i = last - 1; i >= 0; i--) if (!pinned[i]) raw[i] = Mathf.Clamp(raw[i], raw[i + 1] - 0.07f, raw[i + 1] + 0.07f);
            }
            hwY = raw;
        }

        static float OrigAt(float[,] orig, float x, float z)
        {
            int ix = Mathf.Clamp(Mathf.RoundToInt((x - X0) / Cell), 0, ResX - 1), iz = Mathf.Clamp(Mathf.RoundToInt((z - Z0) / Cell), 0, ResZ - 1);
            return orig[iz, ix];
        }

        static void CarveHighway()
        {
            for (int z = 0; z < ResZ; z++)
            {
                float wz = Z0 + z * Cell, hx = HighwayX(wz), hy = HighwayY(wz);
                // (Nov 28 2026, "grass also takes over the road in some spots on proc gen maps") the corridor measured square to the road, not
                // straight across the map: on a bend running at a slant the strip lowered under it was narrower than the road, and the hill
                // came up through the asphalt in teeth. The height is the road's at the nearest point along it
                float slope = (HighwayX(wz + 2f) - HighwayX(wz - 2f)) / 4f, stretch = Mathf.Sqrt(1f + slope * slope);
                float reach = (CorridorHalf + CorridorBlend) * stretch;
                int xa = Mathf.Max(0, Mathf.FloorToInt((hx - reach - X0) / Cell)), xb = Mathf.Min(ResX - 1, Mathf.CeilToInt((hx + reach - X0) / Cell));
                for (int x = xa; x <= xb; x++)
                {
                    float off = X0 + x * Cell - hx;
                    float d = Mathf.Abs(off) / stretch;
                    float along = wz + off * slope / (stretch * stretch);   // (the nearest point on the road's line)
                    float ry = HighwayY(along);
                    if (OutsideRect(new Vector2(X0 + x * Cell, wz), Field) < 2f) continue; // (never under the dig field's own ground)
                    float k = d <= CorridorHalf ? 1f : 1f - Mathf.SmoothStep(0f, 1f, (d - CorridorHalf) / CorridorBlend);
                    height[z, x] = Mathf.Lerp(height[z, x], ry - 0.05f, k);
                }
            }
        }

        // ---------------------------------------------------------------- rivers

        static void PlanRivers(MapSettings s, System.Random rng, float[,] prot)
        {
            Rivers.Clear();
            riverD = new float[ResZ, ResX];
            for (int z = 0; z < ResZ; z++) for (int x = 0; x < ResX; x++) riverD[z, x] = 1e6f;
            var nearRiver = new List<HashSet<long>>(); // (the squares near each river so far)
            int want = Mathf.Clamp(s.rivers, 0, 4) * (s.Big ? 2 : 1); // (a big map has twice the rivers asked for: about as many to the square km)
            for (int r = 0; r < want; r++)
            {
                List<Vector3> best = null; float bestCost = float.MaxValue; float bestHalf = 5f;
                for (int tries = 0; tries < 40; tries++)
                {
                    // from one edge of the map to another, meandering
                    Vector2 a = Edge(rng), b = Edge(rng);
                    if (Vector2.Distance(a, b) < 500f) continue;
                    float amp = 20f + (float)rng.NextDouble() * 45f, per = 160f + (float)rng.NextDouble() * 200f, ph = (float)rng.NextDouble() * 6.28f;
                    float half = 4f + (float)rng.NextDouble() * 4f;
                    var path = new List<Vector3>();
                    float len = Vector2.Distance(a, b); Vector2 dir = (b - a) / len, side = new Vector2(-dir.y, dir.x);
                    bool bad = false; float cost = 0f;
                    for (float u = 0f; u <= len; u += 3f)
                    {
                        float taper = Mathf.Sin(Mathf.Clamp01(u / len) * Mathf.PI);
                        Vector2 p = a + dir * u + side * (amp * taper * Mathf.Sin(u / per * 6.283f + ph));
                        if (p.x < X0 + 2f || p.x > X0 + W - 2f || p.y < Z0 + 2f || p.y > Z0 + H - 2f) { if (u > 0f && u < len - 6f) continue; }
                        if (Protected(p.x, p.y) > 0.05f) { bad = true; break; }
                        { long ck = ((long)Mathf.FloorToInt(p.x / 20f) << 32) ^ (uint)Mathf.FloorToInt(p.y / 20f); foreach (var o in nearRiver) if (o.Contains(ck)) cost += 50f; } // (within about 60 m of another)
                        path.Add(new Vector3(p.x, GroundY(p.x, p.y), p.y));
                    }
                    if (bad || path.Count < 50) continue;
                    // the bed falls all the way from the higher end; how deep that cuts is what it costs
                    if (path[0].y < path[path.Count - 1].y) path.Reverse();
                    float bed = path[0].y - 3f;
                    for (int i = 0; i < path.Count; i++)
                    {
                        bed = Mathf.Min(bed - 0.006f, path[i].y - 3f); // (always falling a little: the water has somewhere to run)
                        cost += Mathf.Max(0f, path[i].y - 3f - bed);
                        path[i] = new Vector3(path[i].x, bed, path[i].z);
                    }
                    cost /= path.Count;
                    if (cost < bestCost) { bestCost = cost; best = path; bestHalf = half; }
                }
                if (best != null && bestCost < 30f)
                {
                    Rivers.Add(new River { path = best, halfWidth = bestHalf, depth = RiverDepth, flow = RiverSpeed * RiverDepth * 2f * bestHalf });
                    var cells = new HashSet<long>();
                    foreach (var q in best)
                    {
                        int cx = Mathf.FloorToInt(q.x / 20f), cz = Mathf.FloorToInt(q.z / 20f);
                        for (int dz = -3; dz <= 3; dz++) for (int dx = -3; dx <= 3; dx++) cells.Add(((long)(cx + dx) << 32) ^ (uint)(cz + dz));
                    }
                    nearRiver.Add(cells);
                }
            }
        }

        static Vector2 Edge(System.Random rng)
        {
            float t = (float)rng.NextDouble();
            switch (rng.Next(4))
            {
                case 0: return new Vector2(X0, Z0 + t * H);
                case 1: return new Vector2(X0 + W, Z0 + t * H);
                case 2: return new Vector2(X0 + t * W, Z0);
                default: return new Vector2(X0 + t * W, Z0 + H);
            }
        }

        public const float RiverDepth = 1.6f, RiverSpeed = 0.8f, CreekSpeed = 1f;

        /// <summary>Cut the channels of these rivers (or creeks) into the land, and note where their water is.</summary>
        static void CarveRivers(float[,] prot, List<River> list, bool creek)
        {
            if (list.Count == 0) return;
            float far = creek ? 14f : 60f;
            var dN = new float[ResZ, ResX];
            var bedAt = new float[ResZ, ResX];
            var halfAt = new float[ResZ, ResX];
            var depthAt = new float[ResZ, ResX];
            for (int z = 0; z < ResZ; z++) for (int x = 0; x < ResX; x++) dN[z, x] = 1e6f;
            foreach (var rv in list)
                foreach (var p in rv.path)
                {
                    float reach = rv.halfWidth + (creek ? 14f : 30f);
                    int xa = Mathf.Max(0, Mathf.FloorToInt((p.x - reach - X0) / Cell)), xb = Mathf.Min(ResX - 1, Mathf.CeilToInt((p.x + reach - X0) / Cell));
                    int za = Mathf.Max(0, Mathf.FloorToInt((p.z - reach - Z0) / Cell)), zb = Mathf.Min(ResZ - 1, Mathf.CeilToInt((p.z + reach - Z0) / Cell));
                    for (int z = za; z <= zb; z++)
                        for (int x = xa; x <= xb; x++)
                        {
                            float dx = X0 + x * Cell - p.x, dz = Z0 + z * Cell - p.z, d = Mathf.Sqrt(dx * dx + dz * dz);
                            if (d >= dN[z, x]) continue;
                            dN[z, x] = d; bedAt[z, x] = p.y; halfAt[z, x] = rv.halfWidth; depthAt[z, x] = rv.depth;
                        }
                }
            for (int z = 0; z < ResZ; z++)
                for (int x = 0; x < ResX; x++)
                {
                    float d = dN[z, x];
                    if (d > far) continue;
                    if (d < riverD[z, x]) { riverD[z, x] = d; waterLevel[z, x] = bedAt[z, x] + depthAt[z, x]; waterHalf[z, x] = halfAt[z, x]; }
                    if (prot[z, x] > 0.5f) continue;
                    float h = height[z, x], bed = bedAt[z, x], half = halfAt[z, x];
                    // (the highway's embankment stays where it isn't on a bridge: the banks aren't cut away under the road)
                    float wz = Z0 + z * Cell;
                    if (d > half + 4f && Mathf.Abs(X0 + x * Cell - HighwayX(wz)) < CorridorHalf + 1f && wz >= Z0 && wz <= Z0 + H) continue;
                    float cut = Mathf.Max(0f, h - bed);
                    float bank = (creek ? 1.5f : 6f) + cut * 0.9f;
                    float target = d <= half ? bed : Mathf.Lerp(bed, h, Mathf.SmoothStep(0f, 1f, (d - half) / bank));
                    if (target < h) height[z, x] = target;
                }
        }

        /// <summary>Creeks: from high ground down the way water runs (the lowest way on, not turning back), into a river or another
        /// creek, or to where the land hollows; a little channel cut along them.</summary>
        static List<River> PlanCreeks(MapSettings s, System.Random rng, float[,] prot)
        {
            var list = new List<River>();
            int want = Mathf.RoundToInt((3f + 9f * s.mountains + 4f * s.hills) * (s.Big ? 1f : 0.35f));
            var taken = new HashSet<long>();
            long Sq(Vector2 p) => ((long)Mathf.FloorToInt(p.x / 10f) << 32) ^ (uint)Mathf.FloorToInt(p.y / 10f);
            for (int tries = 0; tries < want * 200 && list.Count < want; tries++)
            {
                var p = new Vector2(X0 + 20f + (float)rng.NextDouble() * (W - 40f), Z0 + 20f + (float)rng.NextDouble() * (H - 40f));
                float y0 = GroundY(p.x, p.y);
                if (y0 < 12f || Protected(p.x, p.y) > 0.01f || WaterEdge(p.x, p.y) < 35f || OnHighway(p.x, p.y, 40f)) continue;
                var pts = new List<Vector2> { p };
                Vector2 dir = Vector2.zero; float yPrev = y0; bool bad = false, joined = false, edge = false;
                for (int step = 0; step < 500; step++)
                {
                    Vector2 bd = Vector2.zero; float by = float.MaxValue;
                    for (int k = 0; k < 16; k++)
                    {
                        float a = k * Mathf.PI / 8f;
                        var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                        float turn = dir == Vector2.zero ? 0f : Vector2.Dot(d, dir);
                        if (dir != Vector2.zero && turn < 0.2f) continue; // (no doubling back)
                        var q = p + d * 4f;
                        float qy = GroundY(q.x, q.y) + (1f - turn) * 0.12f;
                        if (qy < by) { by = qy; bd = d; }
                    }
                    if (bd == Vector2.zero || by > yPrev + 0.25f) break; // (a hollow: it ends in a pond)
                    p += bd * 4f;
                    dir = dir == Vector2.zero ? bd : (dir * 0.55f + bd * 0.45f).normalized;
                    yPrev = Mathf.Min(yPrev, GroundY(p.x, p.y));
                    if (p.x < X0 + 4f || p.x > X0 + W - 4f || p.y < Z0 + 4f || p.y > Z0 + H - 4f) { edge = true; break; }
                    // (never down the highway's cutting or onto the road: water there would run along it)
                    if (Protected(p.x, p.y) > 0.05f || OnHighway(p.x, p.y, CorridorHalf - HighwayHalf + CorridorBlend + 4f)) { bad = true; break; }
                    pts.Add(p);
                    if (WaterEdge(p.x, p.y) < 0.5f || taken.Contains(Sq(p))) { joined = true; break; } // (into a river or another creek)
                }
                float fall = y0 - GroundY(pts[pts.Count - 1].x, pts[pts.Count - 1].y);
                // (only ones that get somewhere: into a river or creek, or off the map; one ending in a hollow would fill it and flood)
                if (bad || !(joined || edge) || pts.Count * 4f < 60f || fall < 6f) continue;
                // smoothed a little, then the bed: below the land, always falling
                var path = new List<Vector3>();
                float depth = 0.3f + (float)rng.NextDouble() * 0.15f, half = 0.9f + (float)rng.NextDouble() * 0.6f;
                float bed = float.MaxValue;
                for (int i = 0; i < pts.Count; i++)
                {
                    Vector2 m = pts[i];
                    if (i > 0 && i < pts.Count - 1) m = (pts[i - 1] + pts[i] * 2f + pts[i + 1]) * 0.25f;
                    float gy = GroundY(m.x, m.y);
                    bed = Mathf.Min(bed - 0.01f, gy - depth - 0.25f);
                    if (gy - bed > 5f) break; // (it would cut too deep: it stops here)
                    path.Add(new Vector3(m.x, bed, m.y));
                }
                if (path.Count < 15) continue;
                foreach (var q in path) taken.Add(Sq(new Vector2(q.x, q.z)));
                list.Add(new River { path = path, halfWidth = half, depth = depth, flow = CreekSpeed * depth * 2f * half, creek = true });
            }
            return list;
        }

        static void FindBridges()
        {
            BridgeSpans.Clear();
            // where the highway crosses a river or a creek: a bridge
            float spanStart = float.NaN;
            for (int i = 0; i < NZ; i++)
            {
                float z = i + Z0;
                bool over = RiverDistance(HighwayX(z), z) < HalfAtHighway(z) + 4f;
                if (over && float.IsNaN(spanStart)) spanStart = z;
                if (!over && !float.IsNaN(spanStart)) { BridgeSpans.Add(new Vector2(spanStart - 4f, z + 4f)); spanStart = float.NaN; }
            }
        }

        static float HalfAtHighway(float z)
        {
            float best = 1e6f, half = 5f;
            foreach (var rv in Rivers)
                foreach (var p in rv.path)
                {
                    float d = Vector2.Distance(new Vector2(p.x, p.z), new Vector2(HighwayX(z), z));
                    if (d < best) { best = d; half = rv.halfWidth; }
                }
            return half;
        }

        // ---------------------------------------------------------------- the road, the bridges, the power line and the water

        static Material Mat(string name, Color c, float smooth, float metal = 0f)
        {
            var m = new Material(Shader.Find("HDRP/Lit")) { name = name };
            m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", metal);
            return m;
        }

        /// <summary>The highway's paint repeats every 12 m: a 3 m yellow dash and a 9 m gap (10 ft and 30 ft).</summary>
        const float PaintRepeat = 12f;
        static Texture2D highwayPaint;

        /// <summary>The asphalt with its lines painted on: across, the road's whole width (white edge lines 0.5 m in, 15 cm wide); along, 12 m.</summary>
        static Texture2D HighwayPaint()
        {
            if (highwayPaint != null) return highwayPaint;
            const int W = 512, H = 256;
            var t = new Texture2D(W, H, TextureFormat.RGBA32, true, false) { name = "Highway paint", wrapModeU = TextureWrapMode.Clamp, wrapModeV = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 16 };
            var px = new Color32[W * H];
            var rnd = new System.Random(7);
            Color asphalt = new Color(0.16f, 0.16f, 0.17f), white = new Color(0.85f, 0.85f, 0.82f), yellow = new Color(0.85f, 0.65f, 0.1f);
            float full = HighwayHalf * 2f;
            for (int y = 0; y < H; y++)
            {
                float along = (y + 0.5f) / H * PaintRepeat;
                for (int x = 0; x < W; x++)
                {
                    float across = (x + 0.5f) / W * full - HighwayHalf; // (-6.5 .. 6.5 m)
                    float n = (float)rnd.NextDouble() * 0.03f - 0.015f;
                    Color c = asphalt + new Color(n, n, n);
                    // (a line's edge a pixel soft, so it doesn't step)
                    float edge = Mathf.Abs(Mathf.Abs(across) - (HighwayHalf - 0.5f));
                    float wk = Mathf.Clamp01((0.075f - edge) / (full / W) + 0.5f);
                    float yk = along < 3f ? Mathf.Clamp01((0.075f - Mathf.Abs(across)) / (full / W) + 0.5f) : 0f;
                    c = Color.Lerp(c, white, wk);
                    c = Color.Lerp(c, yellow, yk);
                    px[y * W + x] = c;
                }
            }
            t.SetPixels32(px);
            t.Apply(true, true);
            return highwayPaint = t;
        }

        static void BuildRoadAndPower(MapSettings s)
        {
            if (built != null) Object.Destroy(built);
            built = new GameObject("Generated Map");
            var asphalt = Mat("Highway asphalt", Color.white, 0.25f);
            asphalt.SetTexture("_BaseColorMap", HighwayPaint());
            var paintY = Mat("Highway yellow", new Color(0.85f, 0.65f, 0.1f), 0.3f);
            var paintW = Mat("Highway white", new Color(0.85f, 0.85f, 0.82f), 0.3f);
            var concrete = Mat("Bridge concrete", new Color(0.55f, 0.55f, 0.53f), 0.2f);
            var wood = Mat("Pole wood", new Color(0.32f, 0.24f, 0.16f), 0.15f);
            var wire = Mat("Power wire", new Color(0.08f, 0.08f, 0.08f), 0.4f, 0.6f);

            // the highway: asphalt, a dashed yellow middle line and white edge lines
            // (one strip the whole length, its corners shared from piece to piece: 2 m pieces each square to their own line
            // left thin wedge gaps on the outside of every bend, "theres also gaps in the road")
            var road = new MeshKit();
            var line = new List<Vector3>();
            for (int i = 0; i < NZ; i += 2) line.Add(P(i + Z0, 0f, 0.04f));
            if ((NZ - 1) % 2 != 0) line.Add(P(NZ - 1 + Z0, 0f, 0.04f));
            // (Nov 29 2026, "the road lines still flicker") the lines are painted into the asphalt's own picture, not strips of their own laid
            // on it: far off a 15 cm strip is thinner than a pixel, so it's drawn on some pixels and not the next (dotted) and which ones
            // changes as you move (the flicker). Painted in, the picture's smaller copies for far off blend the line into the asphalt smoothly
            road.Ribbon(asphalt, line, 0f, HighwayHalf, 0f, PaintRepeat);
            // bridges: a deck slab and girders under the road, railings, piers down to the river bed
            foreach (var span in BridgeSpans)
            {
                for (float z = span.x; z < span.y; z += 2f)
                {
                    float z2 = Mathf.Min(z + 2f, span.y);
                    road.Strip(concrete, P(z, 0f, -0.25f), P(z2, 0f, -0.25f), HighwayHalf + 0.6f, 0.55f);
                    foreach (int sd in new[] { -1, 1 })
                    {
                        road.Strip(concrete, P(z, sd * (HighwayHalf + 0.35f), 0.45f), P(z2, sd * (HighwayHalf + 0.35f), 0.45f), 0.18f, 0.9f);
                        road.Strip(concrete, P(z, sd * 2.5f, -0.9f), P(z2, sd * 2.5f, -0.9f), 0.35f, 0.9f);
                    }
                }
                float mid = (span.x + span.y) * 0.5f;
                foreach (int sd in new[] { -1, 1 })
                {
                    Vector3 top = P(mid, sd * 2.5f, -1.2f);
                    float bottom = GroundY(top.x, top.z) - 1f;
                    road.Box(concrete, new Vector3(top.x, (top.y + bottom) * 0.5f, top.z), new Vector3(1f, Mathf.Max(0.5f, top.y - bottom), 1.2f), Quaternion.identity);
                }
            }
            // the power line along the east side: wooden poles every 45 m, a cross arm, three sagging wires
            float px = HighwayHalf + 7f;
            var poles = new List<Vector3>();
            for (float z = Z0 + 4f; z <= Z0 + H - 4f; z += 45f)
            {
                Vector3 b = P(z, px, 0f);
                if (InBridge(z)) continue;
                b.y = GroundY(b.x, b.z);
                poles.Add(b);
                road.Cyl(wood, b + Vector3.up * 5.5f, Quaternion.identity, 0.16f, 0.12f, 11f, 8);
                road.Box(wood, b + Vector3.up * 10.4f, new Vector3(2.6f, 0.14f, 0.14f), Quaternion.identity);
                foreach (float ax in new[] { -1.1f, 0f, 1.1f })
                    road.Cyl(concrete, b + new Vector3(ax, 10.6f, 0f), Quaternion.identity, 0.05f, 0.04f, 0.22f, 6);
            }
            for (int i = 0; i + 1 < poles.Count; i++)
                foreach (float ax in new[] { -1.1f, 0f, 1.1f })
                {
                    Vector3 a = poles[i] + new Vector3(ax, 10.7f, 0f), b = poles[i + 1] + new Vector3(ax, 10.7f, 0f);
                    float sag = Vector3.Distance(a, b) * 0.025f;
                    Vector3 prev = a;
                    for (int k = 1; k <= 8; k++)
                    {
                        float t = k / 8f;
                        Vector3 q = Vector3.Lerp(a, b, t) + Vector3.down * (4f * sag * t * (1f - t));
                        road.Cyl(wire, (prev + q) * 0.5f, Quaternion.FromToRotation(Vector3.up, q - prev), 0.02f, 0.02f, Vector3.Distance(prev, q), 4);
                        prev = q;
                    }
                }
            PowerPoles.Clear(); PowerPoles.AddRange(poles);
            // (the rivers' and creeks' water is RiverWater's: drawn far off, run near you)
            road.Build(built.transform, "Highway, bridges and power line");
            var forest = new MeshKit(); DrawForestRoads(forest, built.transform); forest.Build(built.transform, "Forest roads");
        }

        /// <summary>Where the power line's poles stand (for running power to a lot later).</summary>
        public static readonly List<Vector3> PowerPoles = new();

        static bool InBridge(float z) { foreach (var s in BridgeSpans) if (z > s.x - 6f && z < s.y + 6f) return true; return false; }

        /// <summary>A point beside the highway: `lat` metres east of its middle, `up` above the road.</summary>
        static Vector3 P(float z, float lat, float up)
        {
            float x = HighwayX(z) + lat;
            return new Vector3(x, HighwayY(z) + up, z);
        }

        /// <summary>A few meshes built from strips, boxes and cylinders, one per material.</summary>
        class MeshKit
        {
            class Part { public readonly List<Vector3> v = new(); public readonly List<int> t = new(); public readonly List<Vector2> uv = new(); }
            readonly Dictionary<Material, Part> parts = new();
            Part Of(Material m) { if (!parts.TryGetValue(m, out var p)) parts[m] = p = new Part(); return p; }

            /// <summary>A flat strip from a to b, `half` wide each side (thick, or one-sided on top if thickness is 0).</summary>
            public void Strip(Material m, Vector3 a, Vector3 b, float half, float thick = 0f, bool flatY = false)
            {
                Vector3 d = b - a; d.y = 0f;
                if (d.sqrMagnitude < 1e-6f) return;
                Vector3 side = new Vector3(d.z, 0f, -d.x).normalized * half;
                if (thick <= 0f)
                {
                    var p = Of(m); int i = p.v.Count;
                    p.v.Add(a - side); p.v.Add(a + side); p.v.Add(b + side); p.v.Add(b - side);
                    p.t.AddRange(new[] { i, i + 2, i + 1, i, i + 3, i + 2 });
                    return;
                }
                Vector3 c = (a + b) * 0.5f;
                Box(m, c - Vector3.up * thick * 0.5f, new Vector3(half * 2f, thick, d.magnitude + 0.02f), Quaternion.LookRotation(d.normalized) * Quaternion.Euler(-Mathf.Atan2(b.y - a.y, d.magnitude) * Mathf.Rad2Deg, 0f, 0f));
            }

            /// <summary>A flat band along a line of points, `lat` off to the side of it and `half` wide each side, `up` above:
            /// each point's corners shared with the pieces either side (no gaps on a bend).</summary>
            /// <param name="repeat">Above 0: it's given a picture's coordinates, across 0..1 and along one picture every `repeat` metres.</param>
            public void Ribbon(Material m, List<Vector3> pts, float lat, float half, float up, float repeat = 0f)
            {
                if (pts.Count < 2) return;
                var p = Of(m); int i0 = p.v.Count;
                float run = 0f;
                for (int i = 0; i < pts.Count; i++)
                {
                    Vector3 d = pts[Mathf.Min(i + 1, pts.Count - 1)] - pts[Mathf.Max(i - 1, 0)]; d.y = 0f;
                    Vector3 side = new Vector3(d.z, 0f, -d.x).normalized;
                    Vector3 c = pts[i] + side * lat + Vector3.up * up;
                    if (i > 0) { Vector3 s = pts[i] - pts[i - 1]; s.y = 0f; run += s.magnitude; }
                    p.v.Add(c - side * half); p.v.Add(c + side * half);
                    if (repeat > 0f) { while (p.uv.Count < p.v.Count - 2) p.uv.Add(Vector2.zero); p.uv.Add(new Vector2(0f, run / repeat)); p.uv.Add(new Vector2(1f, run / repeat)); }
                }
                for (int i = 0; i + 1 < pts.Count; i++)
                {
                    int a = i0 + i * 2;
                    // (as Strip: a-, a+, b+ / a-, b+, b-)
                    p.t.AddRange(new[] { a, a + 3, a + 1, a, a + 2, a + 3 });
                }
            }

            public void Box(Material m, Vector3 c, Vector3 size, Quaternion r)
            {
                var p = Of(m);
                Vector3 h = size * 0.5f;
                Vector3 V(float x, float y, float z) => c + r * new Vector3(x * h.x, y * h.y, z * h.z);
                void Quad(Vector3 a, Vector3 b, Vector3 cc, Vector3 d)
                {
                    int i = p.v.Count; p.v.Add(a); p.v.Add(b); p.v.Add(cc); p.v.Add(d);
                    p.t.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
                }
                Quad(V(-1, 1, -1), V(-1, 1, 1), V(1, 1, 1), V(1, 1, -1));   // top
                Quad(V(-1, -1, -1), V(1, -1, -1), V(1, -1, 1), V(-1, -1, 1)); // bottom
                Quad(V(-1, -1, 1), V(1, -1, 1), V(1, 1, 1), V(-1, 1, 1));     // front
                Quad(V(1, -1, -1), V(-1, -1, -1), V(-1, 1, -1), V(1, 1, -1)); // back
                Quad(V(1, -1, 1), V(1, -1, -1), V(1, 1, -1), V(1, 1, 1));     // right
                Quad(V(-1, -1, -1), V(-1, -1, 1), V(-1, 1, 1), V(-1, 1, -1)); // left
            }

            public void Cyl(Material m, Vector3 c, Quaternion r, float r0, float r1, float h, int sides)
            {
                var p = Of(m);
                Vector3 ax = r * Vector3.up;
                int b = p.v.Count;
                for (int i = 0; i < sides; i++)
                {
                    float a = (i + 0.5f) * Mathf.PI * 2f / sides;
                    Vector3 d = r * new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    p.v.Add(c - ax * h * 0.5f + d * r0); p.v.Add(c + ax * h * 0.5f + d * r1);
                }
                for (int i = 0; i < sides; i++)
                {
                    int j = (i + 1) % sides;
                    p.t.AddRange(new[] { b + i * 2, b + i * 2 + 1, b + j * 2 + 1, b + i * 2, b + j * 2 + 1, b + j * 2 });
                }
            }

            public void Build(Transform parent, string name)
            {
                foreach (var kv in parts)
                {
                    var mesh = new Mesh { name = name + " " + kv.Key.name, indexFormat = IndexFormat.UInt32 };
                    mesh.SetVertices(kv.Value.v);
                    mesh.SetTriangles(kv.Value.t, 0);
                    if (kv.Value.uv.Count > 0) { while (kv.Value.uv.Count < kv.Value.v.Count) kv.Value.uv.Add(Vector2.zero); mesh.SetUVs(0, kv.Value.uv); }
                    mesh.RecalculateNormals(); mesh.RecalculateBounds();
                    var go = new GameObject(mesh.name);
                    go.transform.SetParent(parent, false);
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    go.AddComponent<MeshRenderer>().sharedMaterial = kv.Key;
                }
            }
        }

        /// <summary>The hand-made map again (the scene reloads for the main menu, so this is only for tests).</summary>
        public static void Forget()
        {
            RiverWater.Clear();
            waterLevel = waterHalf = null;
            foreach (var g in natureAdded) if (g != null) Object.Destroy(g);
            natureAdded.Clear();
            DropTiles();
            X0 = -300f; Z0 = -300f; W = 1200f; H = 600f; ResX = 1025; ResZ = 513; farOut = 430f;
            Current = default; height = null; riverD = null; hwX = hwY = null; Rivers.Clear(); BridgeSpans.Clear(); PowerPoles.Clear(); PowerLine.Clear(); built = null;
        }
    }
}
