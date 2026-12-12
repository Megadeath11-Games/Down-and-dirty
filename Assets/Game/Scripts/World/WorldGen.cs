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
        static float[,] runLevel; // the water's top there as it really runs (see RunTops)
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
        /// <summary>The top of the nearest river's or creek's water as it really runs: a little lower than WaterLevel just above a fall
        /// (it speeds up over the lip), a little higher where its bed is nearly level (very low with none near).</summary>
        public static float RunLevel(float x, float z)
        {
            if (waterLevel == null) return -1e6f;
            if (runLevel == null || !RunStart) return WaterLevel(x, z);
            int ix = Mathf.RoundToInt(Mathf.Clamp((x - X0) / Cell, 0f, ResX - 1.001f)), iz = Mathf.RoundToInt(Mathf.Clamp((z - Z0) / Cell, 0f, ResZ - 1.001f));
            return riverD[iz, ix] > 60f ? -1e6f : runLevel[iz, ix];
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

        /// <summary>Make the map for these settings in the running scene (does nothing for the hand-made map), all at once.</summary>
        public static void Generate(MapSettings s)
        {
            var e = GenerateSteps(s);
            while (e.MoveNext()) { }
        }

        /// <summary>The map being made a step at a time (see <see cref="GenerateSteps"/>): what reads the land as it's played waits.</summary>
        public static bool Busy { get; private set; }
        /// <summary>(log, tests) how long each step of the last map took, in seconds.</summary>
        public static string StepTimes = "";
        /// <summary>What the map's being made is doing now, for the loading screen.</summary>
        public static string Doing = "";

        /// <summary>
        /// (Dec 4 2026, "redo the loading screen a proper loading bar") The map made a step at a time: each `yield` gives how far
        /// along it is (0 to 1, by how long each step takes on a big map), so the loading screen draws a frame and moves its bar
        /// between them. A big map took 8 s in one frame, the screen standing still the whole time. Run it through to the end
        /// in one go with <see cref="Generate"/>.
        /// </summary>
        public static IEnumerator<float> GenerateSteps(MapSettings s)
        {
            if (!s.generated) yield break;
            if (Current.generated && Current.seed == s.seed && Current.hills == s.hills && Current.cliffs == s.cliffs &&
                Current.mountains == s.mountains && Current.rivers == s.rivers && Current.size == s.size && built != null) yield break; // (already this map)
            var t0 = Time.realtimeSinceStartup;
            FindTerrains();
            if (main == null || east == null) { Debug.LogWarning("[WorldGen] the landscape terrains weren't found"); yield break; }
            Busy = true; Doing = "Measuring the old ground";
            var times = new System.Text.StringBuilder();
            float tStep = Time.realtimeSinceStartup;
            void Took(string what) { float n = Time.realtimeSinceStartup; times.Append(what).Append(' ').Append((n - tStep).ToString("0.00")).Append(" s, "); tStep = n; }
            try
            {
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
                Took("old ground"); Doing = "Raising the hills"; yield return 0.01f;
                var nature = GameObject.Find("Nature");
                foreach (var g in natureAdded) if (g != null) { g.transform.SetParent(null); Object.Destroy(g); }
                natureAdded.Clear();
                var natureOld = new List<(Transform t, float y)>();
                if (nature != null)
                    foreach (Transform c in nature.transform) natureOld.Add((c, OldY(c.position.x, c.position.z)));

                // the new land, blended into what stays
                height = new float[ResZ, ResX];
                var prot = new float[ResZ, ResX];
                int rowsAFrame = Mathf.Max(1, ResZ / 48); // (the longest step, most of a big map's wait: a bit a frame, so the bar moves through it. Dec 8 2026: a 48th, 0.1 s a frame on a big map, was a 16th at 0.3 s)
                for (int z = 0; z < ResZ; z++)
                {
                    for (int x = 0; x < ResX; x++)
                    {
                        float wx = X0 + x * Cell, wz = Z0 + z * Cell;
                        float m = Protected(wx, wz);
                        prot[z, x] = m;
                        height[z, x] = m >= 0.999f ? orig[z, x] : Mathf.Lerp(Land(s, wx, wz), orig[z, x], m);
                    }
                    if ((z + 1) % rowsAFrame == 0 && z + 1 < ResZ) yield return 0.01f + 0.45f * (z + 1) / ResZ;
                }
                Took("land"); Doing = "Cutting the highway through"; yield return 0.46f;

                BuildHighwayLine(s, rng, orig);
                CarveHighway();
                Took("highway"); Doing = "Running the rivers and creeks"; yield return 0.48f;
                PlanRivers(s, rng, prot);
                waterLevel = new float[ResZ, ResX]; waterHalf = new float[ResZ, ResX]; runLevel = new float[ResZ, ResX]; runTopOf.Clear();
                CarveRivers(prot, Rivers, false);
                // (Nov 28 2026, "add small creeks coming down the mountains in the valleys or hills") creeks: from high up, down the
                // valleys the way water would run, into a river or out to a pond where the land hollows
                var creeks = PlanCreeks(s, rng, prot);
                CarveRivers(prot, creeks, true);
                Rivers.AddRange(creeks);
                FindBridges();
                Took("rivers"); Doing = "Laying out the lots"; yield return 0.54f;
                // the lots (as they've always been laid out, on the ground as it is now), then the forest roads out to them, cut into it
                PropertyMarket.PlanLots();
                Took("lots"); Doing = "Raising the mountains round the edge"; yield return 0.62f;
                // (Dec 2026, "you just fall through this bridge at the end of the map. also there is no sign with a coming soon. is that
                // because there is no mountian so no tunnel?") the map never ends in a bare edge: tall mountains all round it, the highway
                // going into a tunnel at each end (closed, "Coming Soon...")
                PlaceTunnels();
                RaiseEdgeRing(prot);
                Took("edge"); Doing = "Cutting the forest roads"; yield return 0.68f;
                PlanForestRoads(PropertyMarket.PlannedLots, PropertyMarket.PlannedCrown);
                GuardBanks(); // (last: no bank lower than the water beside it)
                Took("forest roads"); Doing = "Shaping the ground"; yield return 0.85f;

                // into the terrains (on a big map the seven more round them made first, or kept from the last big map)
                var made = TilesFor(s);
                var tiles = new List<Terrain>(Tiles());
                for (int ti = 0; ti < tiles.Count; ti++)
                {
                    var t = tiles[ti];
                    Apply(t, Mathf.RoundToInt((t.transform.position.x - X0) / Span) * (Res - 1), Mathf.RoundToInt((t.transform.position.z - Z0) / Span) * (Res - 1), made.Contains(t));
                    yield return 0.85f + 0.06f * (ti + 1) / tiles.Count;
                }
                Took("into the terrains"); Doing = "Drawing the land"; yield return 0.91f;
                foreach (var t in made) t.gameObject.SetActive(true); // (their low-poly drawing starts now, on the new ground)
                CountryGround.Clear(); // (the country dig ground was on the old land)
                foreach (var lp in Object.FindObjectsByType<LowPolyTerrain>(FindObjectsSortMode.None))
                    if (!made.Contains(lp.GetComponent<Terrain>())) lp.Rebuild();
                Took("drawn"); Doing = "Planting the trees"; yield return 0.95f;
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

                Took("nature"); Doing = "Stringing the power lines"; yield return 0.98f;
                BuildRoadAndPower(s);
                Took("roads and power"); Doing = "Filling the rivers"; yield return 0.995f;
                RiverWater.MapMade(); // (the rivers' and creeks' water: drawn, and run near you)
                FPSBase.Core.MapView.Instance?.Rebake();
                Took("water and map");
                Debug.Log($"[WorldGen] map {s.seed}, {W:0} x {H:0} m (hills {s.hills:0.00}, cliffs {s.cliffs:0.00}, mountains {s.mountains:0.00}, {Rivers.Count} rivers) in {Time.realtimeSinceStartup - t0:0.0} s ({times})");
            }
            finally { Busy = false; StepTimes = times.ToString(); }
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
            var runAt = new float[ResZ, ResX];
            for (int z = 0; z < ResZ; z++) for (int x = 0; x < ResX; x++) dN[z, x] = 1e6f;
            foreach (var rv in list)
            {
                var path0 = rv.path; var end = path0[path0.Count - 1];
                var run = RunTops(rv, WaterEdge(end.x, end.z) < 2f ? RunLevel(end.x, end.z) : -1e6f); // (a creek running into a river: backed up to the river's water; not one ending in a hollow near one)
                runTopOf[rv.path] = run;
                for (int j = 0; j < path0.Count; j++)
                {
                    var p = path0[j];
                    float reach = rv.halfWidth + (creek ? 14f : 30f);
                    int xa = Mathf.Max(0, Mathf.FloorToInt((p.x - reach - X0) / Cell)), xb = Mathf.Min(ResX - 1, Mathf.CeilToInt((p.x + reach - X0) / Cell));
                    int za = Mathf.Max(0, Mathf.FloorToInt((p.z - reach - Z0) / Cell)), zb = Mathf.Min(ResZ - 1, Mathf.CeilToInt((p.z + reach - Z0) / Cell));
                    for (int z = za; z <= zb; z++)
                        for (int x = xa; x <= xb; x++)
                        {
                            float dx = X0 + x * Cell - p.x, dz = Z0 + z * Cell - p.z, d = Mathf.Sqrt(dx * dx + dz * dz);
                            if (d >= dN[z, x]) continue;
                            dN[z, x] = d; bedAt[z, x] = p.y; halfAt[z, x] = rv.halfWidth; depthAt[z, x] = rv.depth; runAt[z, x] = run[j];
                        }
                }
            }
            for (int z = 0; z < ResZ; z++)
                for (int x = 0; x < ResX; x++)
                {
                    float d = dN[z, x];
                    if (d > far) continue;
                    if (d < riverD[z, x]) { riverD[z, x] = d; waterLevel[z, x] = bedAt[z, x] + depthAt[z, x]; waterHalf[z, x] = halfAt[z, x]; runLevel[z, x] = runAt[z, x]; }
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

        /// <summary>(tests) false: the banks left as the channels were cut (the way before Dec 10 2026).</summary>
        // (Dec 11 2026: still off, BANKGUARD=1 to try it. It took most of the flooding away, but where it raised a low bank it left the
        // ground at the water's edge at the waterline: a trailer backed in there sat too shallow for the boat to float off, and a dam's
        // water backed up less. Starting the running water at its real level (RunStart) is on)
        public static bool BankGuard = System.Environment.GetEnvironmentVariable("BANKGUARD") == "1";
        /// <summary>(tests) false: the running water round you starts at the drawn water's level, not as the river really runs.</summary>
        public static bool RunStart = System.Environment.GetEnvironmentVariable("RUNSTART") != "0"; // (on, as BankGuard)
        static readonly Dictionary<List<Vector3>, float[]> runTopOf = new();

        /// <summary>(Dec 10 2026, "spots where the banks are not high enough and it floods when you get close") A river's or creek's
        /// water's top all along it as the running water round you will settle to (the same friction it runs with: g Sf = Cf v² / h),
        /// worked up from its end. Its bed comes down in steps: long nearly level runs, then a fall. Drawn, the water's its own depth
        /// over the bed everywhere; running, it speeds up and runs shallow for a long way above each fall. The running water was started
        /// at the drawn level, and all that extra water above the fall poured down over it at once and stood a metre over the run
        /// below and out over its banks. Started at this level it's already as it runs.</summary>
        static float[] RunTops(River rv, float endTop)
        {
            const float g = 9.81f, cf = 0.05f;
            var path = rv.path; int n = path.Count;
            var top = new float[n];
            float q = rv.flow / Mathf.Max(0.5f, 2f * rv.halfWidth);
            float hc = Mathf.Pow(q * q / g, 1f / 3f);
            float E(float z, float hh) => z + hh + q * q / (2f * g * hh * hh);
            float Sf(float hh) => cf * q * q / (g * hh * hh * hh);
            float h = Mathf.Max(rv.depth, endTop - path[n - 1].y, hc);
            top[n - 1] = path[n - 1].y + h;
            for (int j = n - 2; j >= 0; j--)
            {
                float z0 = path[j].y, z1 = path[j + 1].y;
                float dx = Vector2.Distance(new Vector2(path[j].x, path[j].z), new Vector2(path[j + 1].x, path[j + 1].z));
                float rhs = E(z1, h) + 0.5f * dx * Sf(h);
                float F(float hh) => E(z0, hh) - 0.5f * dx * Sf(hh) - rhs;
                if (F(hc) >= 0f) h = hc; // (over a fall: it runs over the lip at its critical depth)
                else
                {
                    float lo = hc, hi = hc + 1f;
                    for (int k = 0; k < 40 && F(hi) < 0f; k++) hi += 2f;
                    for (int k = 0; k < 30; k++) { float m = 0.5f * (lo + hi); if (F(m) < 0f) lo = m; else hi = m; }
                    h = 0.5f * (lo + hi);
                }
                top[j] = z0 + h;
            }
            return top;
        }
        /// <summary>(tests) how many heights the banks were raised at on the last map, and by how much at most.</summary>
        public static int BankRaised; public static float BankRaisedMax; public static Vector2 BankRaisedAt;
        /// <summary>(tests: BANK_WHY="x,z") why the heights there were or weren't raised.</summary>
        public static string BankWhy = "";
        const float MaxBankRaise = 6f, BackRun = 3f; // (a bank's back: 3 m out for every metre down)

        /// <summary>(Dec 10 2026, "when loading in the rivers there are spots where the banks are not high enough and it floods when you get
        /// close") Every river's and creek's banks made higher than its water. The channels are cut into the land as it was, and where a
        /// river runs along a hillside, or out over a flat, the land beside it was lower than its water's top: far off the water's drawn
        /// in its channel and looks fine, but the running water round you poured out over the low bank and across the grass. And where a
        /// creek's bed is nearly level its water runs deeper than its own depth (slow water piles up) and topped its banks. So, last, after
        /// the lots and the roads: from a little past the water's edge out a few metres the ground's at least the water's top as it'll run
        /// there and a hand more (a bank), falling back to the land beyond. Never in any water's channel (where creeks and rivers meet),
        /// on the highway or a forest road (a ford's a ford), or on the start area and town.</summary>
        static void GuardBanks()
        {
            BankRaised = 0; BankRaisedMax = 0f;
            if (!BankGuard || Rivers.Count == 0) return;
            var floor = new float[ResZ, ResX];
            var wet = new bool[ResZ, ResX];
            for (int z = 0; z < ResZ; z++) for (int x = 0; x < ResX; x++) floor[z, x] = -1e6f;
            var nd = new float[ResZ, ResX]; var ntop = new float[ResZ, ResX]; var stamp = new int[ResZ, ResX];
            var cells = new List<int>();
            // each one's water as it'll run: its own depth, or deeper where its bed's nearly level (the running water's friction:
            // g h S = Cf v², so h = (q / (width sqrt(g S / Cf)))^(2/3)); and never under the water it runs into (backed up from there)
            var tops = new List<float[]>();
            for (int r = 0; r < Rivers.Count; r++)
            {
                var rv = Rivers[r]; var path = rv.path; int n = path.Count;
                var top = new float[n];
                float q = rv.flow / Mathf.Max(0.5f, 2f * rv.halfWidth);
                for (int j = 0; j < n; j++)
                {
                    int a = Mathf.Max(0, j - 3), b = Mathf.Min(n - 1, j + 3);
                    float run = 0f; for (int k = a; k < b; k++) run += Vector2.Distance(new Vector2(path[k].x, path[k].z), new Vector2(path[k + 1].x, path[k + 1].z));
                    float slope = run > 0.1f ? Mathf.Max(0.0015f, (path[a].y - path[b].y) / run) : 0.0015f;
                    float h = Mathf.Pow(q / Mathf.Sqrt(9.81f * slope / 0.05f), 2f / 3f);
                    top[j] = path[j].y + Mathf.Max(rv.depth, h);
                    if (runTopOf.TryGetValue(path, out var runTop)) top[j] = Mathf.Max(top[j], runTop[j]);
                }
                tops.Add(top);
            }
            for (int r = 0; r < Rivers.Count; r++)
            {
                var end = Rivers[r].path[Rivers[r].path.Count - 1];
                // (the water it runs into: that one's top at its nearest point to the end, if the end's in or by it)
                float into = -1e6f, best = float.MaxValue;
                for (int o = 0; o < Rivers.Count; o++)
                {
                    if (o == r) continue;
                    var op = Rivers[o].path; float reach = Rivers[o].halfWidth + 2f;
                    for (int j = 0; j < op.Count; j++)
                    {
                        float dx = op[j].x - end.x, dz = op[j].z - end.z, d2 = dx * dx + dz * dz;
                        if (d2 <= reach * reach && d2 < best) { best = d2; into = tops[o][j]; }
                    }
                }
                var top = tops[r];
                for (int j = top.Length - 1; j >= 0 && top[j] < into; j--) top[j] = into;
            }
            // the channels: every river's and creek's water and a little past it
            foreach (var rv in Rivers)
            {
                float keep = rv.halfWidth + (rv.creek ? 0.25f : 0.5f);
                foreach (var p in rv.path)
                {
                    int xa = Mathf.Max(0, Mathf.FloorToInt((p.x - keep - X0) / Cell)), xb = Mathf.Min(ResX - 1, Mathf.CeilToInt((p.x + keep - X0) / Cell));
                    int za = Mathf.Max(0, Mathf.FloorToInt((p.z - keep - Z0) / Cell)), zb = Mathf.Min(ResZ - 1, Mathf.CeilToInt((p.z + keep - Z0) / Cell));
                    for (int z = za; z <= zb; z++)
                        for (int x = xa; x <= xb; x++)
                        {
                            float dx = X0 + x * Cell - p.x, dz = Z0 + z * Cell - p.z;
                            if (dx * dx + dz * dz <= keep * keep) wet[z, x] = true;
                        }
                }
            }
            // each one's bank: from its channel's edge, at the water's top and a hand over for a few metres, then down at 1 in 2 to the land
            const float crest = 4f;
            for (int r = 0; r < Rivers.Count; r++)
            {
                var rv = Rivers[r]; var top = tops[r];
                // (Dec 11 2026: a gentle bank, not a dyke: up from the water over 5 m on a river, down its back at 1 in 3. Steep as dirt
                // stands, a boat being pulled out on its trailer caught its stern on the lip, and it was a wall to drive over)
                float keep = rv.halfWidth + (rv.creek ? 0.25f : 0.5f), free = rv.creek ? 0.5f : 1.4f, ramp = rv.creek ? 2.5f : 5f, reach = keep + ramp + crest + BackRun * MaxBankRaise;
                cells.Clear();
                for (int j = 0; j < rv.path.Count; j++)
                {
                    var p = rv.path[j];
                    int xa = Mathf.Max(0, Mathf.FloorToInt((p.x - reach - X0) / Cell)), xb = Mathf.Min(ResX - 1, Mathf.CeilToInt((p.x + reach - X0) / Cell));
                    int za = Mathf.Max(0, Mathf.FloorToInt((p.z - reach - Z0) / Cell)), zb = Mathf.Min(ResZ - 1, Mathf.CeilToInt((p.z + reach - Z0) / Cell));
                    for (int z = za; z <= zb; z++)
                        for (int x = xa; x <= xb; x++)
                        {
                            float dx = X0 + x * Cell - p.x, dz = Z0 + z * Cell - p.z, d = Mathf.Sqrt(dx * dx + dz * dz);
                            if (d > reach) continue;
                            if (stamp[z, x] != r + 1) { stamp[z, x] = r + 1; nd[z, x] = d; ntop[z, x] = top[j] + free; cells.Add(z * ResX + x); }
                            else if (d < nd[z, x]) { nd[z, x] = d; ntop[z, x] = top[j] + free; }
                        }
                }
                foreach (int c in cells)
                {
                    int z = c / ResX, x = c % ResX;
                    float d = nd[z, x];
                    if (d < keep) continue;
                    float inner = d - keep;
                    // (up from the water's edge at the water's top over a couple of metres, like a bank, not a wall straight up out of
                    // the water; then the top; then its outside face as steep as dirt stands: the top holds the water)
                    float f = inner < ramp ? ntop[z, x] - free + free * inner / ramp : ntop[z, x] - Mathf.Max(0f, inner - ramp - crest) / BackRun;
                    if (f > floor[z, x]) floor[z, x] = f;
                }
            }
            Vector2 probe = new Vector2(1e9f, 1e9f); BankWhy = "";
            { var pw = System.Environment.GetEnvironmentVariable("BANK_WHY"); if (!string.IsNullOrEmpty(pw)) { var ps = pw.Split(','); probe = new Vector2(float.Parse(ps[0]), float.Parse(ps[1])); } }
            for (int z = 0; z < ResZ; z++)
                for (int x = 0; x < ResX; x++)
                {
                    float f = floor[z, x];
                    if (Mathf.Abs(X0 + x * Cell - probe.x) < 1.2f && Mathf.Abs(Z0 + z * Cell - probe.y) < 1.2f)
                    {
                        float px = X0 + x * Cell, pz = Z0 + z * Cell;
                        BankWhy += $"[{px:0.0},{pz:0.0} h {height[z, x]:0.00} floor {f:0.00} wet {wet[z, x]} prot {Protected(px, pz):0.00} field {OutsideRect(new Vector2(px, pz), Field):0.0} hw {Mathf.Abs(px - HighwayX(pz)) - CorridorHalf:0.0} road {OnForestRoad(px, pz, 1f)}] ";
                    }
                    if (wet[z, x] || f <= height[z, x]) continue;
                    if (f - height[z, x] > MaxBankRaise) continue; // (a creek along a cliff's edge: no wall built up from the bottom)
                    float wx = X0 + x * Cell, wz = Z0 + z * Cell;
                    if (Protected(wx, wz) > 0.5f || OutsideRect(new Vector2(wx, wz), Field) < 2f) continue;
                    if (Mathf.Abs(wx - HighwayX(wz)) < CorridorHalf + 2f && wz >= Z0 && wz <= Z0 + H) continue;
                    if (OnForestRoad(wx, wz, 1f)) continue;
                    if (f - height[z, x] > BankRaisedMax) { BankRaisedMax = f - height[z, x]; BankRaisedAt = new Vector2(wx, wz); }
                    height[z, x] = f; BankRaised++;
                }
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
            // (Dec 2026) a river still under the road where the map ends: its bridge was never made (the span was only closed on the far
            // bank). Now it runs to the end
            if (!float.IsNaN(spanStart)) BridgeSpans.Add(new Vector2(spanStart - 4f, Z0 + H));
        }

        // ---------------------------------------------------------------- the mountains round the edge, the tunnels

        /// <summary>How far in from the map's edge its ring of mountains reaches (full height over the outer quarter of it).</summary>
        public static float EdgeBand => Current.Big ? 150f : 100f;
        /// <summary>How far in from the map's edge the highway's tunnels start.</summary>
        static float MouthIn => Current.Big ? 85f : 55f;
        static float mouthS = float.NaN, mouthN = float.NaN;
        /// <summary>The highway's tunnel mouths: where the road goes in (its middle, at road height), and the way in (out of the map).</summary>
        public static readonly List<(Vector3 at, Vector3 inward)> TunnelMouths = new();
        /// <summary>The z the highway runs between (its tunnel mouths); the whole map's on the hand-made one.</summary>
        public static float RoadZMin => float.IsNaN(mouthS) ? Z0 : mouthS;
        public static float RoadZMax => float.IsNaN(mouthN) ? Z0 + H : mouthN;

        /// <summary>
        /// Where the highway goes into the mountains at each end of the map: as near <see cref="MouthIn"/> in from the edge as there's
        /// no river or creek over the tunnel's first 45 m (its gorge would cut the mountain away behind the portal), always well inside
        /// the ring of mountains (a bridge on the road nearer the edge than that is left out: the road's in the mountain there). No
        /// such place: the usual distance.
        /// </summary>
        static void PlaceTunnels()
        {
            float Pick(float s)
            {
                float best = MouthIn, bestOff = float.MaxValue;
                // (inside the ring first; failing that further in, the mountain over the tunnel then reaching in to it)
                for (float d = 30f; d <= EdgeBand + 80f; d += 5f)
                {
                    if (d > EdgeBand - 15f && bestOff < float.MaxValue) break;
                    float zm = s < 0f ? Z0 + d : Z0 + H - d;
                    bool wet = false;
                    for (float a = 0f; a <= Mathf.Min(45f, d) && !wet; a += 3f)
                        foreach (float lat in new[] { -30f, -12f, 0f, 12f, 30f })
                            if (WaterEdge(HighwayX(zm + s * a) + lat, zm + s * a) < 20f) { wet = true; break; }
                    if (!wet && Mathf.Abs(d - MouthIn) < bestOff) { bestOff = Mathf.Abs(d - MouthIn); best = d; }
                }
                return s < 0f ? Z0 + best : Z0 + H - best;
            }
            mouthS = Pick(-1f); mouthN = Pick(1f);
            BridgeSpans.RemoveAll(sp => sp.y < mouthS + 5f || sp.x > mouthN - 5f);
            TunnelMouths.Clear();
            foreach (var (s, zm) in new[] { (-1f, mouthS), (1f, mouthN) })
            {
                Vector3 f = new Vector3(HighwayX(zm + s * 2f) - HighwayX(zm - s * 2f), 0f, s * 4f).normalized;
                TunnelMouths.Add((new Vector3(HighwayX(zm), HighwayY(zm), zm), f));
            }
            Debug.Log($"[WorldGen] the highway's tunnels: {mouthS - Z0:0} m in from the south edge, {Z0 + H - mouthN:0} m in from the north; {BridgeSpans.Count} bridges");
        }

        /// <summary>
        /// (Dec 2026; Nov 28 2026, the standing rule: "never a blank drop-off" at the map's edge) Tall mountains all round the map: the
        /// ground rises over the outer <see cref="EdgeBand"/> to 85..155 m (or 45 m over a hill that's there), full height over its
        /// outer quarter. Rivers and creeks leaving the map go out through a gorge in it (their water and banks as they were). The
        /// highway comes to each tunnel mouth in a cutting, and the mountain stands over the tunnel from the portal on. Not where the
        /// start area or the town are kept as they were.
        /// </summary>
        static void RaiseEdgeRing(float[,] prot)
        {
            float band = EdgeBand;
            // (Dec 2026, the lots: "check whether any lot's building, driveway or yard ends up buried in or floating off a mountain
            // slope ... keep the mountains off the lots ... without changing the lots' layout or order") every lot for sale keeps its own
            // ground: the mountains rise from LotGap off its edge, up over LotRamp. Crown land is the Crown's and takes them. A lot that
            // runs out to the map's very edge has the mountain as a cliff along the last 2 m, behind it (never a bare drop-off)
            const float LotGap = 2f, LotRamp = 40f;
            var lotD = new float[ResZ, ResX];
            for (int z = 0; z < ResZ; z++) for (int x = 0; x < ResX; x++) lotD[z, x] = LotGap + LotRamp + 1f;
            if (PropertyMarket.PlannedLots != null)
                foreach (var lot in PropertyMarket.PlannedLots)
                {
                    if (lot.crown) continue;
                    var r = lot.r; float g = LotGap + LotRamp;
                    int x0 = Mathf.Max(0, Mathf.FloorToInt((r.xMin - g - X0) / Cell)), x1 = Mathf.Min(ResX - 1, Mathf.CeilToInt((r.xMax + g - X0) / Cell));
                    int z0 = Mathf.Max(0, Mathf.FloorToInt((r.yMin - g - Z0) / Cell)), z1 = Mathf.Min(ResZ - 1, Mathf.CeilToInt((r.yMax + g - Z0) / Cell));
                    for (int z = z0; z <= z1; z++)
                        for (int x = x0; x <= x1; x++)
                        {
                            float wx = X0 + x * Cell, wz = Z0 + z * Cell;
                            float dx = Mathf.Max(0f, Mathf.Max(r.xMin - wx, wx - r.xMax)), dz = Mathf.Max(0f, Mathf.Max(r.yMin - wz, wz - r.yMax));
                            float d = Mathf.Sqrt(dx * dx + dz * dz);
                            if (d < lotD[z, x]) lotD[z, x] = d;
                        }
                }
            ringRise = new float[ResZ, ResX]; ringRiseRaw = new float[ResZ, ResX];
            for (int z = 0; z < ResZ; z++)
                for (int x = 0; x < ResX; x++)
                {
                    float wx = X0 + x * Cell, wz = Z0 + z * Cell;
                    float e = Mathf.Min(Mathf.Min(wx - X0, X0 + W - wx), Mathf.Min(wz - Z0, Z0 + H - wz));
                    float lat = Mathf.Abs(wx - HighwayX(wz));
                    // (and the ground by the highway's ends further in, where a tunnel's been brought in past the ring)
                    bool nearEnd = lat < 110f && (wz < mouthS + band || wz > mouthN - band);
                    if (e >= band + 4f && !nearEnd) continue;
                    float h = height[z, x];
                    float k = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(band, band * 0.25f, e)) * (1f - prot[z, x]);
                    float ridge = Mathf.PerlinNoise(wx / 95f + ox4, wz / 95f + oz4) * 0.7f + Mathf.PerlinNoise(wx / 31f + oz3, wz / 31f + ox3) * 0.3f;
                    float top = Mathf.Min(BaseY + SizeY - 8f, Mathf.Max(h + 45f, 85f + 70f * ridge));
                    float nh = Mathf.Lerp(h, top, k);
                    if (lat < 110f) nh = HighwayEnd(wz, lat, h, nh, band);
                    // (a river or creek leaving the map: out through a gorge, its water and banks as they were)
                    if (riverD != null && waterHalf != null && riverD[z, x] < 60f)
                    {
                        float g = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(waterHalf[z, x] + 3f, waterHalf[z, x] + 22f, riverD[z, x]));
                        nh = Mathf.Lerp(h, nh, g);
                    }
                    float rise = Mathf.Max(0f, nh - h);
                    ringRiseRaw[z, x] = rise;
                    // (off the lots; the mountain over a tunnel and its cutting stand however near a lot comes, but never on one)
                    float hold = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(LotGap, LotGap + LotRamp, lotD[z, x]));
                    // (the cliff along the map's last 2 m; the mountain over a tunnel, up steeply from LotGap off a lot beside it)
                    if (e < 2f && lotD[z, x] > Cell * 0.5f) hold = 1f;
                    else if (lat < HighwayHalf + 19f && (wz < mouthS + 2f || wz > mouthN - 2f))
                        // (right over the tunnel, out to 8 m past the road's edge, always: no lot comes within 10 m of the highway)
                        hold = lat < HighwayHalf + 8f ? 1f : Mathf.Max(hold, Mathf.InverseLerp(LotGap, LotGap + 6f, lotD[z, x]));
                    if (lotD[z, x] <= 0f) hold = 0f;
                    ringRise[z, x] = rise * hold;
                    height[z, x] = h + rise * hold;
                }
        }

        static float[,] ringRise, ringRiseRaw;
        /// <summary>How far the ring of mountains raised the ground here (`raw`: as far as it would have, not held off the lots).</summary>
        public static float RingRise(float x, float z, bool raw = false)
        {
            var a = raw ? ringRiseRaw : ringRise;
            if (a == null) return 0f;
            int ix = Mathf.Clamp(Mathf.RoundToInt((x - X0) / Cell), 0, ResX - 1), iz = Mathf.Clamp(Mathf.RoundToInt((z - Z0) / Cell), 0, ResZ - 1);
            return a[iz, ix];
        }

        /// <summary>The ground by the highway near one of its ends: a cutting up to the tunnel mouth, the road's level just inside the
        /// portal (the tunnel's floor), the mountain over the tunnel from there on.</summary>
        static float HighwayEnd(float wz, float lat, float h, float nh, float band)
        {
            float road = HighwayY(Mathf.Clamp(wz, Z0, Z0 + H));
            foreach (var (s, zm) in new[] { (-1f, mouthS), (1f, mouthN) })
            {
                float a = s * (wz - zm);   // (how far past the mouth, into the mountain)
                if (a < -band) continue;
                if (a <= 0f)
                {
                    if (lat < CorridorHalf + 1f) return h;
                    // (the cutting's sides, easing out into the mountains further off)
                    float cut = Mathf.Max(h, Mathf.Min(nh, road + (lat - CorridorHalf - 1f) * 1.1f));
                    return Mathf.Lerp(cut, nh, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(60f, 110f, lat)));
                }
                if (a < 7f && lat < HighwayHalf + 3f) return h;
                float over = Mathf.Min(BaseY + SizeY - 8f, road + 13f + a * 0.8f);
                float w = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(30f, 60f, lat));
                return Mathf.Max(nh, Mathf.Lerp(nh, over, w));
            }
            return nh;
        }

        /// <summary>A solid box where MeshKit.Strip draws one (the same place and slope).</summary>
        static void SolidStrip(Transform parent, Vector3 a, Vector3 b, float half, float thick)
        {
            Vector3 d = b - a; d.y = 0f;
            if (d.sqrMagnitude < 1e-6f) return;
            var go = new GameObject("Solid");
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation((a + b) * 0.5f - Vector3.up * thick * 0.5f,
                Quaternion.LookRotation(d.normalized) * Quaternion.Euler(-Mathf.Atan2(b.y - a.y, d.magnitude) * Mathf.Rad2Deg, 0f, 0f));
            go.AddComponent<BoxCollider>().size = new Vector3(half * 2f, thick, d.magnitude + 1f);
        }

        static void SolidBox(Transform parent, string name, Vector3 c, Vector3 size, Quaternion r)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(c, r);
            go.AddComponent<BoxCollider>().size = size;
        }

        /// <summary>A tunnel mouth at one end of the highway: a concrete portal in the mountain's face, the tunnel's first few metres
        /// (walls, roof, dark), a barrier across it and a "Coming Soon..." sign. Solid: nobody gets past it.</summary>
        static void BuildTunnel(MeshKit kit, Transform parent, string name, Vector3 at, Vector3 inward, Material concrete)
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            var rot = Quaternion.LookRotation(inward);
            Vector3 right = rot * Vector3.right;
            Vector3 At(float lat, float up, float a) => at + right * lat + Vector3.up * up + inward * a;
            var dark = Mat("Tunnel dark", new Color(0.03f, 0.03f, 0.035f), 0.1f);
            var red = Mat("Barrier red", new Color(0.75f, 0.08f, 0.06f), 0.3f);
            var white = Mat("Barrier white", new Color(0.92f, 0.92f, 0.9f), 0.3f);
            var post = Mat("Sign post", new Color(0.35f, 0.36f, 0.38f), 0.3f, 0.5f);
            float open = HighwayHalf + 1.5f, wide = HighwayHalf + 18f, high = 7f, face = 16f;
            void Piece(Material m, Vector3 c, Vector3 size, bool solid = true)
            {
                kit.Box(m, c, size, rot);
                if (solid) SolidBox(root.transform, "Solid", c, size, rot);
            }
            // the portal's face, either side of the opening and over it (a metre into the ground)
            foreach (int sd in new[] { -1, 1 })
                Piece(concrete, At(sd * (open + wide) * 0.5f, face * 0.5f - 1.5f, 0.7f), new Vector3(wide - open, face + 1f, 2.4f));
            Piece(concrete, At(0f, high + (face - high) * 0.5f - 0.5f, 0.7f), new Vector3(open * 2f, face - high, 2.4f));
            // the tunnel's first few metres: walls, roof, dark at the back
            foreach (int sd in new[] { -1, 1 })
                Piece(concrete, At(sd * (open + 0.3f), high * 0.5f - 0.5f, 3.75f), new Vector3(0.6f, high + 1f, 7.6f));
            Piece(concrete, At(0f, high + 0.3f, 3.75f), new Vector3(open * 2f + 3f, 0.6f, 7.6f));
            Piece(dark, At(0f, high * 0.5f - 0.5f, 6.5f), new Vector3(open * 2f, high + 1f, 0.4f));
            // a barrier right across (red and white boards on posts), and the sign over it
            for (int i = 0; i < 8; i++)
            {
                float w = open * 2f / 8f;
                Piece(i % 2 == 0 ? red : white, At(-open + w * (i + 0.5f), 1.05f, 2.6f), new Vector3(w, 0.4f, 0.12f), false);
            }
            foreach (int sd in new[] { -1, 1 })
            {
                Piece(post, At(sd * (open - 0.6f), 0.6f, 2.7f), new Vector3(0.15f, 1.4f, 0.15f), false);
                Piece(post, At(sd * 2.6f, 2.4f, 2.75f), new Vector3(0.14f, 2.6f, 0.14f), false);
            }
            Piece(post, At(0f, 3.6f, 2.8f), new Vector3(6.4f, 2.1f, 0.12f), false);
            var sign = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Object.Destroy(sign.GetComponent<Collider>());
            sign.name = "Coming Soon sign";
            sign.transform.SetParent(root.transform, false);
            sign.transform.SetPositionAndRotation(At(0f, 3.6f, 2.72f), rot);
            sign.transform.localScale = new Vector3(6.2f, 1.95f, 1f);
            sign.GetComponent<MeshRenderer>().sharedMaterial = SignText.Material(SignText.Make(320, 100, new Color(0.95f, 0.75f, 0.1f), new Color(0.08f, 0.07f, 0.05f),
                new[] { ("COMING SOON...", 4), ("ROAD CLOSED", 2) }));
            // nobody past the barrier: a wall right across the opening, from under the road to the roof
            SolidBox(root.transform, "Closed", At(0f, high * 0.5f - 0.5f, 4.3f), new Vector3(open * 2f, high + 1f, 4f), rot);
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
            // (Dec 2026: from one tunnel to the other, a few metres in past each mouth)
            int i0 = Mathf.Clamp(Mathf.FloorToInt(RoadZMin - Z0) - 6, 0, NZ - 1), i1 = Mathf.Clamp(Mathf.CeilToInt(RoadZMax - Z0) + 6, 0, NZ - 1);
            for (int i = i0; i < i1; i += 2) line.Add(P(i + Z0, 0f, 0.04f));
            line.Add(P(i1 + Z0, 0f, 0.04f));
            // (Nov 29 2026, "the road lines still flicker") the lines are painted into the asphalt's own picture, not strips of their own laid
            // on it: far off a 15 cm strip is thinner than a pixel, so it's drawn on some pixels and not the next (dotted) and which ones
            // changes as you move (the flicker). Painted in, the picture's smaller copies for far off blend the line into the asphalt smoothly
            road.Ribbon(asphalt, line, 0f, HighwayHalf, 0f, PaintRepeat);
            // bridges: a deck slab and girders under the road, railings, piers down to the river bed
            // (Dec 2026, "you just fall through this bridge at the end of the map") they were only drawn: nothing held you up on them
            // but the ground under them, and the river's channel is cut in that. Now the deck (to the road's top) and the railings are
            // solid, the whole length of the bridge and a little onto the road at each end
            var solidBridges = new GameObject("Bridges (solid)");
            solidBridges.transform.SetParent(built.transform, false);
            foreach (var span in BridgeSpans)
            {
                for (float z = span.x; z < span.y; z += 2f)
                {
                    float z2 = Mathf.Min(z + 2f, span.y);
                    road.Strip(concrete, P(z, 0f, -0.25f), P(z2, 0f, -0.25f), HighwayHalf + 0.6f, 0.55f);
                    SolidStrip(solidBridges.transform, P(z <= span.x ? z - 3f : z, 0f, 0.04f), P(z2 >= span.y ? z2 + 3f : z2, 0f, 0.04f), HighwayHalf + 0.6f, 0.85f);
                    foreach (int sd in new[] { -1, 1 })
                    {
                        road.Strip(concrete, P(z, sd * (HighwayHalf + 0.35f), 0.45f), P(z2, sd * (HighwayHalf + 0.35f), 0.45f), 0.18f, 0.9f);
                        SolidStrip(solidBridges.transform, P(z, sd * (HighwayHalf + 0.35f), 0.45f), P(z2, sd * (HighwayHalf + 0.35f), 0.45f), 0.18f, 0.9f);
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
                if (InBridge(z) || z < RoadZMin + 10f || z > RoadZMax - 10f) continue;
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
            // the tunnels at the highway's ends
            for (int t = 0; t < TunnelMouths.Count; t++)
                BuildTunnel(road, built.transform, t == 0 ? "Tunnel (south)" : "Tunnel (north)", TunnelMouths[t].at, TunnelMouths[t].inward, concrete);
            // and (Dec 2026) nobody walks, drives or falls off the world: a wall you can't see all round, just inside the edge (over the
            // mountain tops and down past the river beds)
            var walls = new GameObject("Map edge (solid)");
            walls.transform.SetParent(built.transform, false);
            float wy = BaseY + SizeY * 0.5f, wh = SizeY + 200f;
            SolidBox(walls.transform, "West", new Vector3(X0 - 1f, wy, Z0 + H * 0.5f), new Vector3(4f, wh, H + 20f), Quaternion.identity);
            SolidBox(walls.transform, "East", new Vector3(X0 + W + 1f, wy, Z0 + H * 0.5f), new Vector3(4f, wh, H + 20f), Quaternion.identity);
            SolidBox(walls.transform, "South", new Vector3(X0 + W * 0.5f, wy, Z0 - 1f), new Vector3(W + 20f, wh, 4f), Quaternion.identity);
            SolidBox(walls.transform, "North", new Vector3(X0 + W * 0.5f, wy, Z0 + H + 1f), new Vector3(W + 20f, wh, 4f), Quaternion.identity);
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
            waterLevel = waterHalf = runLevel = null;
            foreach (var g in natureAdded) if (g != null) Object.Destroy(g);
            natureAdded.Clear();
            DropTiles();
            X0 = -300f; Z0 = -300f; W = 1200f; H = 600f; ResX = 1025; ResZ = 513; farOut = 430f;
            Current = default; height = null; riverD = null; hwX = hwY = null; Rivers.Clear(); BridgeSpans.Clear(); PowerPoles.Clear(); PowerLine.Clear(); built = null;
            TunnelMouths.Clear(); mouthS = mouthN = float.NaN; ringRise = ringRiseRaw = null;
        }
    }
}
