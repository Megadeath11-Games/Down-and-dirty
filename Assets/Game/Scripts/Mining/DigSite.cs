using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace FPSBase.Mining
{
    /// <summary>
    /// The work area: a deformable dirt field (0.5 m grid) drawn as faceted low-poly ground.
    /// Every cell has its native ground height plus a layer of loose dirt on top. Loose dirt keeps track of its gold
    /// and slumps down to its angle of repose, so dumped and pushed dirt forms real heaps, berms and windrows.
    /// Native ground is layered: overburden (almost no gold) -> pay dirt (gold inside the claim) -> bedrock.
    /// A hidden Terrain + TerrainCollider gives the physics surface; it's refreshed whenever the dirt moves.
    /// </summary>
    [RequireComponent(typeof(Terrain))]
    public partial class DigSite : MonoBehaviour
    {
        /// <summary>The main ground: the dirt field with the gold claim, wash plant and yards.</summary>
        public static DigSite Instance { get; private set; }
        /// <summary>Every diggable ground in the world (the main dirt field, the city's yards...).</summary>
        public static readonly List<DigSite> All = new();
        static readonly HashSet<Collider> siteColliders = new();

        /// <summary>The ground that covers this point (falls back to the main one, so callers can still check Contains).</summary>
        public static DigSite At(Vector3 world)
        {
            // (Dec 12 2026) looked up straight from the country's grid of pieces, then the few grounds that aren't country pieces (the claim, the
            // town's): it went through all of them, 140 on a worked map, for every rock every step and every point of a bucket or a blade.
            // Where a country piece isn't whole there (none made yet, or asleep) it looks through them all as before
            if (FastAt)
            {
                var c = FPSBase.World.CountryGround.SiteAt(world.x, world.z);
                if (c != null)
                {
                    if (plainCount != All.Count || Time.frameCount - plainFrame > 30) { plain.Clear(); foreach (var s in All) if (s != null && !s.countryTile) plain.Add(s); plainCount = All.Count; plainFrame = Time.frameCount; }
                    bool inC = c.data != null && c.Contains(world);
                    for (int i = 0; i < plain.Count; i++)
                    {
                        var s = plain[i];
                        if (s == null || s.data == null || !s.Contains(world)) continue;
                        // (both hold it: whichever comes first among all of them, as before)
                        return inC && All.IndexOf(c) < All.IndexOf(s) ? c : s;
                    }
                    if (inC) return c;
                }
            }
            for (int i = 0; i < All.Count; i++) { var s = All[i]; if (s != null && s.data != null && s.Contains(world)) return s; }
            return Instance;
        }
        /// <summary>(tests) false: At looks through every ground in turn (OLD_SITE_AT=1, the way before Dec 12 2026).</summary>
        public static bool FastAt = System.Environment.GetEnvironmentVariable("OLD_SITE_AT") != "1";
        static readonly List<DigSite> plain = new(); static int plainCount = -1, plainFrame;

        /// <summary>The grounds in the same order on every game (by where they lie): 0 is the main one.</summary>
        public static List<DigSite> Ordered()
        {
            var l = new List<DigSite>();
            // (Nov 28 2026, "in mutli player there are these weird towers appearing") not the country pieces: they go by where they are
            // (CountryGround.NetIndex). Counted in here, by place among whichever pieces each game had made, a friend's dug squares were
            // written into a different piece of ground on your game (towers and pits), and a save's into the wrong one on loading
            foreach (var s in All) if (s != null && s != Instance && !s.countryTile) l.Add(s);
            l.Sort((a, b) => { int c = a.transform.position.x.CompareTo(b.transform.position.x); return c != 0 ? c : a.transform.position.z.CompareTo(b.transform.position.z); });
            if (Instance != null) l.Insert(0, Instance);
            return l;
        }

        /// <summary>Is this the physics collider of one of the grounds?</summary>
        public static bool IsSiteCollider(Collider c) => c != null && siteColliders.Contains(c);

        [Tooltip("The main ground (the one with the gold claim). A second ground (the city) leaves this off.")]
        public bool primary = true;

        // (Nov 28 2026, "make the entire map simulated dirt like the gold mine area") a piece of the countryside made as you come
        // near (<see cref="FPSBase.World.CountryGround"/>): it owns `ownRect` and keeps a 2 m strip of each neighbour's ground round
        // it (copied both ways, so a ditch dug across the line is the same on both); the strip, and anything under a dirt field
        // in `holeRects`, isn't drawn, isn't solid and isn't this one's to dig or settle
        [System.NonSerialized] public bool countryTile;
        [System.NonSerialized] public Rect ownRect;
        [System.NonSerialized] public List<Rect> holeRects;
        [System.NonSerialized] public System.Func<float, float, bool> hardAt;
        bool[,] hidden;
        int ownX0, ownZ0, ownX1, ownZ1;
        /// <summary>Has anything been done to this ground since the game started (dug, filled, rutted)?</summary>
        public bool Worked => everChanged.Count > 0;
        /// <summary>For the tests: tufts drawn, squares that can't be dug.</summary>
        public int TuftCount { get { int n = 0; if (chunkTufts != null) foreach (var l in chunkTufts) n += l?.Count ?? 0; return n; } }
        public int HardCount { get { int n = 0; if (hard != null) foreach (var b in hard) if (b) n++; return n; } }
        [Tooltip("Areas that can't be dug (under houses and streets).")]
        public List<Rect> hardRects = new();
        [Tooltip("Gold nuggets buried for the metal detector (none in town).")]
        public int nuggetCount = -1;
        bool[,] hard;

        [Header("Geology (depths below original surface, m)")]
        public float overburdenDepth = 1.2f;
        public float bedrockDepth = 12f;
        /// <summary>Depth of the main pay streak. The gravel gets richer down to here, then a little richer still toward bedrock.</summary>
        public float payDepth = 4.5f;
        [Tooltip("Gold grade in the pay layer, grams per cubic meter (min..max across the claim).")]
        public float minGrade = 2f, maxGrade = 14f;
        public float overburdenGrade = 0.15f;
        public int seed = 1337;
        [Tooltip("World X/Z rectangle of the gold claim. Outside it the dirt has (almost) no gold and you can't dig as deep.")]
        public Rect claimRect = new Rect(50f, -30f, 40f, 40f);
        public float offClaimDigDepth = 6f;

        [Header("Loose dirt")]
        [Tooltip("Steepest slope loose dirt can hold (degrees).")]
        public float reposeAngle = 34f;
        [Tooltip("Max cells relaxed per frame.")]
        public int slumpBudget = 15000;

        [Header("Look")]
        public Material pileMaterial;                // falling clumps
        public Material[] surfaceMaterials = new Material[11]; // grassA, grassB, looseA, looseB, topsoil, paydirt, deep, bedrock, sand, clay, gravel
        public Material rockMaterial;                // boulders
        public Mesh grassTuftMesh;
        public Material grassTuftMaterial;
        public float grassDrawDistance = 120f;
        public float edgeMargin = 1.5f;
        public int chunkCells = 32;

        const int GrassA = 0, GrassB = 1, LooseA = 2, LooseB = 3, Topsoil = 4, Paydirt = 5, Deep = 6, Bedrock = 7, SandCat = 8, ClayCat = 9, GravelCat = 10, RockFace = 11;

        /// <summary>
        /// How much finer the dirt is than the ground's map: 2 = 25 cm squares on a 0.5 m map, so ditches and holes
        /// can have near-straight walls. The same on every game (the squares are sent to friends by number).
        /// </summary>
        public static int GroundDetail = ArgInt("-grounddetail", 4);
        static int ArgInt(string name, int def)
        {
            var a = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(a, name);
            return i >= 0 && i + 1 < a.Length && int.TryParse(a[i + 1], out int v) ? v : def;
        }
        int detail = 1;
        /// <summary>Squares a side (heightmap points).</summary>
        public int Res => res;
        /// <summary>Size of one square (m).</summary>
        public float Cell => cell;
        /// <summary>How many of this ground's squares make one of the map's (1 = none finer).</summary>
        public int Detail => detail;

        Terrain terrain;
        TerrainData data;
        // (Nov 29 2026, "digging with the 50 ton its still dropping to like 24 fps": Contains asked the engine for data.size each time, and the
        // bucket's steel asks it for 10 000 points a physics step: 3-4 ms a step. Kept here; the ground's size never changes once it's set up)
        Vector3 dataSize;
        int res;
        float cell, cellArea, baseY, sizeY, maxStep;
        Vector3 origin;
        float[,] orig, native, loose, looseGold, looseSand, looseGravel, looseClay;
        bool[,] trampled;
        /// <summary>How hard the loose dirt in a cell has been packed by machines (0 = fluffy, 1 = fully: <see cref="CompactShrink"/> less volume).</summary>
        float[,] packed;
        public const float CompactShrink = 0.25f;

        // change tracking
        int dx0 = int.MaxValue, dz0 = int.MaxValue, dx1 = -1, dz1 = -1;
        int chunksX, chunksZ;
        bool[,] chunkDirty;
        // (Nov 28 2026, "check my log on my multiplayer host to see why my fps is low": a heap of clods turning back into ground, a few
        // hundred a step, had the pieces under it redrawn every frame, 3 to 7 of them at 3 ms each, for as long as the heap lasted)
        // a piece changed only by dirt settling (slumping, clods landing) is redrawn at most SoftRedraw seconds apart; one dug, filled
        // or driven on is redrawn straight away as before. Its collider is put right at once either way
        bool[,] chunkSoft; float[,] chunkBuiltAt;
        public static float SoftRedraw = 0.3f;
        /// <summary>(Dec 2026, "I need more frames") a piece being dug or pushed every frame is redrawn no more often than this (30 times a
        /// second): at 60 to 100 frames a second it was redrawn every one of them, 2 ms a time. What you dig and drive on changes at once.</summary>
        public static float HardRedraw = 0.03f;
        static bool softMark;
        /// <summary>(Dec 2026) what's changed from here on is the ground's own doing (the creek washing dirt off and laying it down), not
        /// somebody's digging: its pieces are redrawn a few times a second, not that frame.</summary>
        public static void Soft(bool on) => softMark = on;
        static float hardMarkAt = -99f;
        /// <summary>Nobody's dug, dumped or pushed anything for a couple of seconds: what's still moving is settling and the water's
        /// work, and it has a small share of each frame (it had the whole of the digging's share, for ever, beside a creek).</summary>
        public static bool Quiet => QuietThrottle && Time.unscaledTime - hardMarkAt > 2f;
        /// <summary>(tests) false: the old way, settling and the water's work at full share all the time.</summary>
        public static bool QuietThrottle = true;
        Mesh[,] chunkMesh;
        List<Matrix4x4>[,] chunkTufts;
        Bounds[,] chunkBounds;

        // slumping work queue
        readonly List<int> active = new(), next = new();
        readonly HashSet<int> queued = new();
        // (Dec 8 2026, "optimize the code for digging etc to stop lag when dirt is moving") the settling asked a HashSet whether each
        // square was queued 17 times for every square it moved dirt from, and marked each of its 8 neighbours changed (ten or so more
        // look-ups each: what to redraw, what to send friends, what the grains and the river re-read) once for every square round it that
        // slid. Now: a number per square says which round it was queued in, and a square is marked once in a settling call however many
        // slide into it (nothing reads the marks until the call is over). The dirt moves exactly as before
        /// <summary>(tests) false: the settling's queue is a HashSet and every slide marks its squares again (the way before).</summary>
        public static bool QuickSettle = System.Environment.GetEnvironmentVariable("OLD_SETTLE") != "1";
        int[] queuedAt, relaxMarkAt; int queueGen = 1, relaxPass = 1;
        bool QueuedAdd(int i)
        {
            if (!QuickSettle) return queued.Add(i);
            if (queuedAt == null || queuedAt.Length != res * res) queuedAt = new int[res * res];
            if (queuedAt[i] == queueGen) return false;
            queuedAt[i] = queueGen; return true;
        }
        void QueuedClear()
        {
            queued.Clear();
            if (++queueGen == int.MaxValue) { if (queuedAt != null) System.Array.Clear(queuedAt, 0, queuedAt.Length); queueGen = 1; }
        }
        void RelaxMark(int x, int z)
        {
            if (!QuickSettle) { MarkHeights(x, z); return; }
            if (relaxMarkAt == null || relaxMarkAt.Length != res * res) relaxMarkAt = new int[res * res];
            int i = z * res + x;
            if (relaxMarkAt[i] == relaxPass) return;
            relaxMarkAt[i] = relaxPass; MarkHeights(x, z);
        }

        // ------------------------------------------------------------------ setup

        void Awake()
        {
            All.Add(this);
            long wk0 = Core.LagParts.T();
            if (primary || Instance == null) Instance = this;
            terrain = GetComponent<Terrain>();
            // (Dec 4 2026) a country piece's ground was made for it just now (CountryGround): it's used as it is, not copied (and its
            // solid ground made a second time from the copy)
            bool own = countryTile && CountryKeepsData;
            data = own ? terrain.terrainData : Instantiate(terrain.terrainData); // never modify the saved asset
            if (!own) terrain.terrainData = data;
            var col = GetComponent<TerrainCollider>();
            if (col != null) { if (!own) col.terrainData = data; siteColliders.Add(col); FPSBase.Vehicles.ToolColliders.NewGround(col); }
            if (countryTile) WakeParts[0] += Core.LagParts.Since(wk0);
            terrain.drawHeightmap = false;            // we draw the faceted mesh ourselves
            terrain.drawTreesAndFoliage = false;

            // a finer grid than the map: fill in the points between the map's ones (straight lines, so the ground
            // looks just the same until it's dug)
            int srcRes = data.heightmapResolution;
            detail = Mathf.Clamp(GroundDetail, 1, 4);
            while (detail > 1 && (srcRes - 1) * detail + 1 > 4097 && !countryTile) detail--;
            if (!Mathf.IsPowerOfTwo(srcRes - 1)) detail = 1;
            if (detail > 1 && !countryTile)
            {
                var src = data.GetHeights(0, 0, srcRes, srcRes);
                int nr = (srcRes - 1) * detail + 1;
                var fine = new float[nr, nr];
                for (int z = 0; z < nr; z++)
                {
                    int z0 = z / detail; float tz = (z - z0 * detail) / (float)detail; int z1 = Mathf.Min(z0 + 1, srcRes - 1);
                    for (int x = 0; x < nr; x++)
                    {
                        int x0 = x / detail; float tx = (x - x0 * detail) / (float)detail; int x1 = Mathf.Min(x0 + 1, srcRes - 1);
                        float a = Mathf.Lerp(src[z0, x0], src[z0, x1], tx), b = Mathf.Lerp(src[z1, x0], src[z1, x1], tx);
                        fine[z, x] = Mathf.Lerp(a, b, tz);
                    }
                }
                var size = data.size;
                data.heightmapResolution = nr;
                data.size = size;
                if (data.heightmapResolution == nr) data.SetHeights(0, 0, fine);
                else { detail = 1; data.heightmapResolution = srcRes; data.size = size; data.SetHeights(0, 0, src); }
            }
            chunkCells = ArgInt("-chunkcells", chunkCells * detail); // (the same size pieces in metres: more, smaller ones cost more to draw)
            slumpBudget *= detail * detail; // (as many squares as before per square metre: the same slumping per frame)

            res = data.heightmapResolution;
            cell = data.size.x / (res - 1);
            cellArea = cell * cell;
            origin = transform.position;
            baseY = origin.y;
            sizeY = data.size.y;
            dataSize = data.size;
            maxStep = cell * Mathf.Tan(reposeAngle * Mathf.Deg2Rad);

            if (!countryTile) MatchLandscapeEdge();
            wk0 = Core.LagParts.T();
            var h = data.GetHeights(0, 0, res, res);
            orig = new float[res, res]; native = new float[res, res];
            loose = new float[res, res]; looseGold = new float[res, res];
            looseSand = new float[res, res]; looseGravel = new float[res, res]; looseClay = new float[res, res];
            trampled = new bool[res, res];
            packed = new float[res, res];
            for (int z = 0; z < res; z++)
                for (int x = 0; x < res; x++)
                    orig[z, x] = native[z, x] = h[z, x] * sizeY + baseY;
            hard = new bool[res, res];
            foreach (var hr in hardRects)
            {
                int ax = Mathf.Clamp(Mathf.FloorToInt((hr.xMin - origin.x) / cell), 0, res - 1), bx = Mathf.Clamp(Mathf.CeilToInt((hr.xMax - origin.x) / cell), 0, res - 1);
                int az = Mathf.Clamp(Mathf.FloorToInt((hr.yMin - origin.z) / cell), 0, res - 1), bz = Mathf.Clamp(Mathf.CeilToInt((hr.yMax - origin.z) / cell), 0, res - 1);
                for (int z = az; z <= bz; z++) for (int x = ax; x <= bx; x++) hard[z, x] = true;
            }
            if (primary && !countryTile) RoadHard();
            if (countryTile) { WakeParts[1] += Core.LagParts.Since(wk0); wk0 = Core.LagParts.T(); }
            if (countryTile) SetUpCountryTile();
            ApplyBlasted(); // (Dec 10 2026: where charges went off, the hard standing stays broken)
            if (countryTile) { WakeParts[2] += Core.LagParts.Since(wk0); wk0 = Core.LagParts.T(); }

            GenerateGeology();
            if (countryTile) { WakeParts[3] += Core.LagParts.Since(wk0); wk0 = Core.LagParts.T(); }
            BuildChunks();
            if (countryTile) WakeParts[4] += Core.LagParts.Since(wk0);
        }
        /// <summary>(tests) a country piece waking, in parts (ms, running totals): its ground taken up, its dirt's lists, its masks, what's in the ground, its drawing set up.</summary>
        public static readonly double[] WakeParts = new double[5];
        /// <summary>(tests) false: a country piece copies the ground it's given (the way before).</summary>
        public static bool CountryKeepsData = System.Environment.GetEnvironmentVariable("VR_OLD_GROUND") != "1";
        /// <summary>A country piece's river bed worked out this many rows a call (0: all at once).</summary>
        public static int PrepRows;

        /// <summary>(Nov 28 2026, "make the transition between the mine area and town seamless, there's a line; fix the gap between
        /// areas") the field's outer edge was the landscape's height sampled finely, but the landscape is drawn in bigger facets: along
        /// the edge one stood a few cm proud of the other, a line with a shadow. The edge now sits exactly on the landscape's facets,
        /// easing back to the field's own ground over 3 m.</summary>
        void MatchLandscapeEdge()
        {
            var hs = data.GetHeights(0, 0, res, res);
            float sy = data.size.y, by = transform.position.y, cl = data.size.x / (res - 1);
            int band = Mathf.Max(2, Mathf.CeilToInt(3f / cl));
            bool any = false;
            for (int z = 0; z < res; z++)
                for (int x = 0; x < res; x++)
                {
                    int d = Mathf.Min(Mathf.Min(x, z), Mathf.Min(res - 1 - x, res - 1 - z));
                    if (d > band) { x = Mathf.Max(x, res - 2 - band); continue; }
                    float wx = transform.position.x + x * cl, wz = transform.position.z + z * cl;
                    if (!FPSBase.World.LowPolyTerrain.DrawnHeightAt(wx, wz, out float my)) continue;
                    float w = 1f - d / (float)band; w = w * w * (3f - 2f * w);
                    float y0 = hs[z, x] * sy + by;
                    hs[z, x] = Mathf.Clamp01((Mathf.Lerp(y0, my, w) - by) / sy);
                    any = true;
                }
            if (any) data.SetHeights(0, 0, hs);
        }

        /// <summary>A country piece: what's under roads and buildings can't be dug, and only its own square is drawn and solid.</summary>
        // (Nov 28 2026, "the bed of the rivers should be rocky like a real river bed") a river's or creek's bed here: gravel and stones
        bool[,] bed;
        bool BedWorld(float wx, float wz)
        {
            if (bed == null) return false;
            int x = Mathf.Clamp(Mathf.RoundToInt((wx - origin.x) / cell), 0, res - 1), z = Mathf.Clamp(Mathf.RoundToInt((wz - origin.z) / cell), 0, res - 1);
            return bed[z, x];
        }
        // (Nov 28 2026, "i really like the look of steeper faces being made of rocks or gravel etc but when i get close it just turns
        // to dirt with grass") where the hills are drawn as rock (a facet steeper than about 39 degrees), the dig ground there is
        // rock to look at, gravel and stones a way down, and grows no grass
        bool[,] rocky;
        /// <summary>Where digging isn't allowed (crown land): set by the property market.</summary>
        public static System.Func<float, float, bool> NoDigAt;
        bool[,] noDig;
        bool RockyWorld(float wx, float wz)
        {
            if (rocky == null) return false;
            int x = Mathf.Clamp(Mathf.RoundToInt((wx - origin.x) / cell), 0, res - 1), z = Mathf.Clamp(Mathf.RoundToInt((wz - origin.z) / cell), 0, res - 1);
            return rocky[z, x];
        }
        /// <summary>Grass tufts the river's water has come up over are taken away (only pieces of ground by a river).</summary>
        public void DrownTufts()
        {
            if (chunkTufts == null || bed == null || chunkBounds == null) return;
            for (int j = 0; j < chunksZ; j++)
                for (int i = 0; i < chunksX; i++)
                {
                    var l = chunkTufts[j, i];
                    if (l == null || l.Count == 0) continue;
                    var b = chunkBounds[j, i];
                    if (FPSBase.World.WorldGen.WaterEdge(b.center.x, b.center.z) > b.extents.x * 1.5f + 3f) continue;
                    l.RemoveAll(m => FPSBase.World.RiverWater.DepthAt(m.GetColumn(3), out float d, out _) && d > 0.03f);
                }
        }
        /// <summary>(tests) where the grass tufts on this ground stand.</summary>
        public IEnumerable<Vector3> TuftPositions()
        {
            if (chunkTufts == null) yield break;
            foreach (var l in chunkTufts) if (l != null) foreach (var m in l) yield return m.GetColumn(3);
        }
        /// <summary>(tests) is this point a rock face (steep, drawn as rock)?</summary>
        public bool IsRockFace(Vector3 p) => RockyWorld(p.x, p.z);
        bool Stony(int x, int z) => bed != null && bed[z, x] || rocky != null && rocky[z, x];
        /// <summary>Has its ground (not torn down).</summary>
        public bool Live => data != null;
        /// <summary>(tests) is this point the stony bed of a river or creek?</summary>
        public bool IsRiverBed(Vector3 p) => BedWorld(p.x, p.z);

        /// <summary>(Nov 29 2026, "i still get hitches running or driving fast") a country piece's river bed, rock faces, crown land,
        /// what can't be dug and the part of it that's its own: worked out in two parts on frames of their own before it wakes
        /// (CountryGround makes it a step a frame), so the frame it wakes in is short. Without one it's all worked out as it wakes.</summary>
        public class CountryPrep { public bool[,] bed, rocky, noDig, hardAdd, hidden, solid; public int ownX0, ownX1, ownZ0, ownZ1, done; public bool[,] bedSoFar; public int row; public bool anyBed, bedDone; }
        [System.NonSerialized] public CountryPrep countryPrep;

        /// <summary>One part of a country piece's prep: 0 the river bed and the rock faces, 1 the rest. `origY` is its ground's height
        /// at each point (as stored: times `sy` plus `by`).</summary>
        public static void PrepCountry(CountryPrep p, int part, Vector3 origin, int res, float cell, float[,] origY, float sy, float by, Rect ownRect, List<Rect> holeRects, System.Func<float, float, bool> hardAt)
        {
            if (part == 0)
            {
                // (Dec 4 2026: the bed PrepRows rows a call, then the rock faces on a call of their own: the two together were a 5-7 ms step)
                if (FPSBase.World.WorldGen.Generated && !p.bedDone)
                {
                    bool any = p.anyBed;
                    var b = p.bedSoFar ??= new bool[res, res];
                    int zEnd = PrepRows > 0 ? Mathf.Min(res, p.row + PrepRows) : res;
                    for (int z = p.row; z < zEnd; z++)
                        for (int x = 0; x < res; x++)
                        {
                            // (the bed, and the banks as far as the river's water comes up them: no grass under the water)
                            float wx = origin.x + x * cell, wz = origin.z + z * cell, we = FPSBase.World.WorldGen.WaterEdge(wx, wz);
                            if (we < 0.9f || we < 2.5f && FPSBase.World.WorldGen.WaterLevel(wx, wz) > origY[z, x] * sy + by - 0.05f) { b[z, x] = true; any = true; }
                        }
                    p.anyBed = any; p.row = zEnd;
                    if (zEnd < res) return;
                    p.bed = any ? b : null; p.bedSoFar = null; p.bedDone = true;
                    if (PrepRows > 0) return;
                }
                {
                    // (the slope where the hills are drawn, every half metre, all in one go: one point at a time was slow)
                    bool any = false;
                    var rk = new bool[res, res];
                    const int Q = 2;
                    float step = Q * cell;
                    int n = (res - 1) / Q + 2;
                    var hy = new float[n, n]; var got = new bool[n, n];
                    FPSBase.World.LowPolyTerrain.DrawnHeights(origin.x, origin.z, step, n, hy, got);
                    for (int j = 0; j + 1 < n; j++)
                        for (int i = 0; i + 1 < n; i++)
                        {
                            if (!got[j, i] || !got[j, i + 1] || !got[j + 1, i] || !got[j + 1, i + 1]) continue;
                            float gx = (hy[j, i + 1] - hy[j, i] + hy[j + 1, i + 1] - hy[j + 1, i]) * 0.5f / step;
                            float gz = (hy[j + 1, i] - hy[j, i] + hy[j + 1, i + 1] - hy[j, i + 1]) * 0.5f / step;
                            if (1f / Mathf.Sqrt(1f + gx * gx + gz * gz) >= 0.78f) continue; // (as LowPolyTerrain: rock on steep facets)
                            int x = i * Q, z = j * Q;
                            for (int dz = 0; dz < Q && z + dz < res; dz++)
                                for (int dx = 0; dx < Q && x + dx < res; dx++) rk[z + dz, x + dx] = true;
                            any = true;
                        }
                    p.rocky = any ? rk : null;
                }
                p.done = 1;
                return;
            }
            if (NoDigAt != null)
            {
                // (crown land: none of it can be dug)
                bool any = false;
                var nd = new bool[res, res];
                // (Dec 2 2026, "still getting hitching ... when driving": asked at every square, this step was 20-27 ms a piece in the log.
                // Crown land is big blocks: asked every fourth square, and at every square only where the answers round it differ)
                const int Q = 4;
                int nq = (res - 1 + Q - 1) / Q + 1;
                var cq = new bool[nq, nq];
                for (int zq = 0; zq < nq; zq++)
                    for (int xq = 0; xq < nq; xq++)
                        cq[zq, xq] = NoDigAt(origin.x + Mathf.Min(xq * Q, res - 1) * cell, origin.z + Mathf.Min(zq * Q, res - 1) * cell);
                for (int zq = 0; zq + 1 < nq; zq++)
                    for (int xq = 0; xq + 1 < nq; xq++)
                    {
                        bool a = cq[zq, xq];
                        bool same = a == cq[zq, xq + 1] && a == cq[zq + 1, xq] && a == cq[zq + 1, xq + 1];
                        if (same && !a) continue;
                        int x0 = Mathf.Min(xq * Q, res - 1), x1 = Mathf.Min((xq + 1) * Q, res - 1), z0 = Mathf.Min(zq * Q, res - 1), z1 = Mathf.Min((zq + 1) * Q, res - 1);
                        for (int z = z0; z <= z1; z++)
                            for (int x = x0; x <= x1; x++)
                                if (same || NoDigAt(origin.x + x * cell, origin.z + z * cell)) { nd[z, x] = true; any = true; }
                    }
                p.noDig = any ? nd : null;
            }
            if (hardAt != null)
            {
                bool any = false;
                var hd = new bool[res, res];
                for (int z = 0; z < res; z++)
                    for (int x = 0; x < res; x++)
                        if (hardAt(origin.x + x * cell, origin.z + z * cell)) { hd[z, x] = true; any = true; }
                p.hardAdd = any ? hd : null;
            }
            int ox0 = Mathf.RoundToInt((ownRect.xMin - origin.x) / cell), ox1 = Mathf.RoundToInt((ownRect.xMax - origin.x) / cell);
            int oz0 = Mathf.RoundToInt((ownRect.yMin - origin.z) / cell), oz1 = Mathf.RoundToInt((ownRect.yMax - origin.z) / cell);
            p.ownX0 = ox0; p.ownX1 = ox1; p.ownZ0 = oz0; p.ownZ1 = oz1;
            var hidden = new bool[res - 1, res - 1];
            var solid = new bool[res - 1, res - 1];
            for (int z = 0; z < res - 1; z++)
                for (int x = 0; x < res - 1; x++)
                {
                    bool hid = x < ox0 || x >= ox1 || z < oz0 || z >= oz1;
                    if (!hid && holeRects != null)
                    {
                        var c = new Vector2(origin.x + (x + 0.5f) * cell, origin.z + (z + 0.5f) * cell);
                        foreach (var r in holeRects) if (r.Contains(c)) { hid = true; break; }
                    }
                    hidden[z, x] = hid; solid[z, x] = !hid;
                }
            p.hidden = hidden; p.solid = solid;
            p.done = 2;
        }

        void SetUpCountryTile()
        {
            var p = countryPrep ?? new CountryPrep();
            countryPrep = null;
            while (p.done < 1) PrepCountry(p, 0, origin, res, cell, orig, 1f, 0f, ownRect, holeRects, hardAt);
            if (p.done < 2) PrepCountry(p, 1, origin, res, cell, orig, 1f, 0f, ownRect, holeRects, hardAt);
            bed = p.bed; rocky = p.rocky; noDig = p.noDig;
            if (p.hardAdd != null)
                for (int z = 0; z < res; z++)
                    for (int x = 0; x < res; x++)
                        if (p.hardAdd[z, x]) hard[z, x] = true;
            ownX0 = p.ownX0; ownX1 = p.ownX1; ownZ0 = p.ownZ0; ownZ1 = p.ownZ1;
            hidden = p.hidden;
            data.SetHoles(0, 0, p.solid);
        }

        /// <summary>Is the square at x, z (or the block of `st` from it) left out here?</summary>
        bool SqHidden(int x, int z, int st)
        {
            if (hidden == null) return false;
            int h = st / 2;
            return hidden[Mathf.Clamp(z + h, 0, res - 2), Mathf.Clamp(x + h, 0, res - 2)];
        }

        /// <summary>A country piece: the ground at a point of another piece next to it changed: the same here.</summary>
        internal static bool edgeSyncing;
        internal void CopyCellFrom(DigSite s, int sx, int sz, int x, int z)
        {
            if (x < 0 || z < 0 || x >= res || z >= res) return;
            if (native[z, x] == s.native[sz, sx] && loose[z, x] == s.loose[sz, sx] && trampled[z, x] == s.trampled[sz, sx] && packed[z, x] == s.packed[sz, sx]) return;
            native[z, x] = s.native[sz, sx]; loose[z, x] = s.loose[sz, sx]; looseGold[z, x] = s.looseGold[sz, sx];
            looseSand[z, x] = s.looseSand[sz, sx]; looseGravel[z, x] = s.looseGravel[sz, sx]; looseClay[z, x] = s.looseClay[sz, sx];
            trampled[z, x] = s.trampled[sz, sx]; packed[z, x] = s.packed[sz, sx];
            edgeSyncing = true;
            try { if (Owns(x, z)) Touch(x, z); else MarkHeights(x, z); }
            finally { edgeSyncing = false; }
        }

        bool Owns(int x, int z) => !countryTile || (x >= ownX0 && x <= ownX1 && z >= ownZ0 && z <= ownZ1);

        /// <summary>Far away: drawn coarse once more, and the dirt itself let go (the drawing and the solid ground stay).</summary>
        public void Hibernate()
        {
            var far = origin + new Vector3(-1e5f, 0f, -1e5f);
            for (int j = 0; j < chunksZ; j++) for (int i = 0; i < chunksX; i++) RebuildChunk(i, j, far);
            Flush(int.MaxValue);
        }

        /// <summary>(Nov 29 2026, "fix those issues": a country piece drawn whole as it woke was 30-40 ms in one frame) set while one is woken
        /// a step a frame: its bits aren't drawn as it wakes but a few a frame after (BuildSomeChunks), nearest first, and shown together at the end.</summary>
        public static bool DeferChunksNext;
        bool[,] chunkUnbuilt; int chunksUnbuilt;
        /// <summary>Bits of it still to be drawn the first time.</summary>
        public bool ChunksPending => chunksUnbuilt > 0;

        /// <summary>Draws bits not drawn yet, nearest `eye` first, till `ms` is used (one at least). True once all are, and then they're shown.</summary>
        public bool BuildSomeChunks(Vector3 eye, double ms)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (chunksUnbuilt > 0)
            {
                int bi = -1, bj = -1; float bd = float.MaxValue;
                for (int j = 0; j < chunksZ; j++)
                    for (int i = 0; i < chunksX; i++)
                    {
                        if (!chunkUnbuilt[j, i]) continue;
                        float dx = origin.x + (i + 0.5f) * chunkCells * cell - eye.x, dz = origin.z + (j + 0.5f) * chunkCells * cell - eye.z;
                        float d = dx * dx + dz * dz;
                        if (d < bd) { bd = d; bi = i; bj = j; }
                    }
                if (bi < 0) { chunksUnbuilt = 0; break; }
                RebuildChunk(bi, bj, eye);
                if (sw.Elapsed.TotalMilliseconds > ms) break;
            }
            return chunksUnbuilt == 0;
        }

        void ChunkBuilt(int ci, int cj)
        {
            if (chunkUnbuilt == null || !chunkUnbuilt[cj, ci]) return;
            chunkUnbuilt[cj, ci] = false;
            if (--chunksUnbuilt > 0) return;
            foreach (var g in chunkGo) if (g != null) g.SetActive(true);
        }

        void BuildChunks()
        {
            bool defer = countryTile && DeferChunksNext;
            int cells = res - 1;
            chunksX = chunksZ = Mathf.CeilToInt(cells / (float)chunkCells);
            chunkDirty = new bool[chunksZ, chunksX];
            chunkSoft = new bool[chunksZ, chunksX]; chunkBuiltAt = new float[chunksZ, chunksX];
            chunkMesh = new Mesh[chunksZ, chunksX];
            chunkTufts = new List<Matrix4x4>[chunksZ, chunksX];
            chunkBounds = new Bounds[chunksZ, chunksX];
            var mats = surfaceMaterials;
            for (int j = 0; j < chunksZ; j++)
                for (int i = 0; i < chunksX; i++)
                {
                    var go = new GameObject($"DirtChunk {i},{j}");
                    go.transform.SetParent(transform, false);
                    go.layer = gameObject.layer;
                    var mesh = new Mesh { name = go.name };
                    mesh.MarkDynamic();
                    mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32; // (a close-up piece of fine ground has more than 65k corners)
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var mr = go.AddComponent<MeshRenderer>();
                    mr.sharedMaterials = mats;
                    mr.shadowCastingMode = ShadowCastingMode.On;
                    pieceRenderer[mesh] = mr;
                    chunkMesh[j, i] = mesh;
                    chunkGo ??= new GameObject[chunksZ, chunksX];
                    chunkGo[j, i] = go;
                    chunkTufts[j, i] = new List<Matrix4x4>(1023);
                    if (defer) { (chunkUnbuilt ??= new bool[chunksZ, chunksX])[j, i] = true; chunksUnbuilt++; go.SetActive(false); }
                    else RebuildChunk(i, j);
                }
        }

        // ------------------------------------------------------------------ queries

        public bool Contains(Vector3 world)
        {
            if (countryTile)
            {
                var q = new Vector2(world.x, world.z);
                if (!ownRect.Contains(q)) return false;
                if (holeRects != null) foreach (var r in holeRects) if (r.Contains(q)) return false;
                return true;
            }
            Vector3 p = world - origin;
            return p.x > edgeMargin && p.z > edgeMargin && p.x < dataSize.x - edgeMargin && p.z < dataSize.z - edgeMargin;
        }

        float Surf(int x, int z) => native[z, x] + loose[z, x];

        /// <summary>Height of the dirt surface (including loose dirt) at a world X/Z.</summary>
        public float SurfaceY(Vector3 world)
        {
            float fx = Mathf.Clamp((world.x - origin.x) / cell, 0f, res - 1.001f);
            float fz = Mathf.Clamp((world.z - origin.z) / cell, 0f, res - 1.001f);
            int x = (int)fx, z = (int)fz;
            float tx = fx - x, tz = fz - z;
            float a = Mathf.Lerp(Surf(x, z), Surf(x + 1, z), tx);
            float b = Mathf.Lerp(Surf(x, z + 1), Surf(x + 1, z + 1), tx);
            return Mathf.Lerp(a, b, tz);
        }

        /// <summary>
        /// (Dec 9 2026, "big dozer pushes") SurfaceY and SurfaceNormal together, from the 12 points round it read once: the same height and
        /// slope (SurfaceNormal is four more SurfaceY's a cell either side, 40 look-ups in all; each of 4000 clods in a push asks both every step).
        /// Near the field's edge it asks them the usual way.
        /// </summary>
        public float SurfaceYN(Vector3 world, out Vector3 normal)
        {
            float fx = (world.x - origin.x) / cell, fz = (world.z - origin.z) / cell;
            if (!(fx >= 1f && fz >= 1f && fx < res - 2.001f && fz < res - 2.001f)) { normal = SurfaceNormal(world); return SurfaceY(world); }
            int x = (int)fx, z = (int)fz;
            float tx = fx - x, tz = fz - z;
            var na = native; var lo = loose;
            float a0 = na[z - 1, x] + lo[z - 1, x], a1 = na[z - 1, x + 1] + lo[z - 1, x + 1];
            float b0 = na[z, x - 1] + lo[z, x - 1], b1 = na[z, x] + lo[z, x], b2 = na[z, x + 1] + lo[z, x + 1], b3 = na[z, x + 2] + lo[z, x + 2];
            float c0 = na[z + 1, x - 1] + lo[z + 1, x - 1], c1 = na[z + 1, x] + lo[z + 1, x], c2 = na[z + 1, x + 1] + lo[z + 1, x + 1], c3 = na[z + 1, x + 2] + lo[z + 1, x + 2];
            float d0 = na[z + 2, x] + lo[z + 2, x], d1 = na[z + 2, x + 1] + lo[z + 2, x + 1];
            float y = Mathf.Lerp(Mathf.Lerp(b1, b2, tx), Mathf.Lerp(c1, c2, tx), tz);
            float yE = Mathf.Lerp(Mathf.Lerp(b2, b3, tx), Mathf.Lerp(c2, c3, tx), tz), yW = Mathf.Lerp(Mathf.Lerp(b0, b1, tx), Mathf.Lerp(c0, c1, tx), tz);
            float yN = Mathf.Lerp(Mathf.Lerp(c1, c2, tx), Mathf.Lerp(d0, d1, tx), tz), yS = Mathf.Lerp(Mathf.Lerp(a0, a1, tx), Mathf.Lerp(b1, b2, tx), tz);
            normal = new Vector3(-(yE - yW), 2f * cell, -(yN - yS)).normalized;
            return y;
        }

        /// <summary>
        /// (Dec 4 2026, "make sure dumping a large dump trucks is smooth") The surface at every point of a grid at once: the points
        /// (x0 + x * step, z0 + z * step), x under n, rows r0 to r1, into `into[z * n + x]`, marking `got`, for the ones this ground
        /// holds that aren't got yet. Only where the grid is this ground's own (the same squares, on its points): then each is read
        /// straight off, where SurfaceY works out a place between four for each (the loose dirt's patch is 200 000 points, read
        /// whenever it moves: 30 ms of an 80 ms stutter as a hauled truck's box went up). False if the grid isn't this ground's.
        /// </summary>
        public bool SurfaceGrid(float x0, float z0, float step, int n, int r0, int r1, float[] into, bool[] got)
        {
            if (native == null || loose == null || data == null || Mathf.Abs(step - cell) > 1e-5f) return false;
            float fx0 = (x0 - origin.x) / cell, fz0 = (z0 - origin.z) / cell;
            int ix0 = Mathf.RoundToInt(fx0), iz0 = Mathf.RoundToInt(fz0);
            if (Mathf.Abs(fx0 - ix0) > 0.01f || Mathf.Abs(fz0 - iz0) > 0.01f) return false;
            int xa = Mathf.Max(0, -ix0), xb = Mathf.Min(n - 1, res - 1 - ix0), za = Mathf.Max(r0, -iz0), zb = Mathf.Min(r1, res - 1 - iz0);
            for (int z = za; z <= zb; z++)
            {
                int gz = iz0 + z; float wz = z0 + z * step;
                for (int x = xa; x <= xb; x++)
                {
                    int k = z * n + x;
                    if (got[k] || !Contains(new Vector3(x0 + x * step, 0f, wz))) continue;
                    into[k] = native[gz, ix0 + x] + loose[gz, ix0 + x]; got[k] = true;
                }
            }
            return true;
        }

        /// <summary>Height of the unbroken ground (under any loose dirt) at a world X/Z.</summary>
        public float NativeY(Vector3 world)
        {
            float fx = Mathf.Clamp((world.x - origin.x) / cell, 0f, res - 1.001f);
            float fz = Mathf.Clamp((world.z - origin.z) / cell, 0f, res - 1.001f);
            int x = (int)fx, z = (int)fz;
            float tx = fx - x, tz = fz - z;
            float a = Mathf.Lerp(native[z, x], native[z, x + 1], tx);
            float b = Mathf.Lerp(native[z + 1, x], native[z + 1, x + 1], tx);
            return Mathf.Lerp(a, b, tz);
        }

        public bool IsUnderground(Vector3 tip) => Contains(tip) && tip.y < SurfaceY(tip) - 0.02f;

        bool InClaim(float wx, float wz) => claimRect.Contains(new Vector2(wx, wz));

        float Floor(int x, int z) => solidFloor != null && !float.IsNaN(solidFloor[z, x]) ? solidFloor[z, x] : hard[z, x] || noDig != null && noDig[z, x] ? orig[z, x] : orig[z, x] - (InClaim(origin.x + x * cell, origin.z + z * cell) ? bedrockDepth : offClaimDigDepth);

        void OnDestroy()
        {
            All.Remove(this);
            var col = GetComponent<TerrainCollider>();
            if (col != null) siteColliders.Remove(col);
            if (Instance == this) Instance = All.Count > 0 ? All[0] : null;
        }

        /// <summary>Gold grade (g/m^3) of the native ground at a world x/z and depth below the original surface.</summary>
        public float GradeAt(float worldX, float worldZ, float depth)
        {
            if (!InClaim(worldX, worldZ)) return 0.02f;
            if (depth < overburdenDepth) return overburdenGrade;
            float n = Mathf.PerlinNoise(worldX * 0.06f + seed * 0.13f, worldZ * 0.06f - seed * 0.07f);
            float streak = Mathf.PerlinNoise(worldX * 0.15f + 50f, worldZ * 0.02f + seed); // narrow rich channels
            float grade = Mathf.Lerp(minGrade, maxGrade, n * n);
            if (streak > 0.68f) grade *= 2f;
            // richest just above bedrock, like a real placer deposit
            float mul = depth <= payDepth
                ? Mathf.Lerp(0.6f, 1.4f, Mathf.InverseLerp(overburdenDepth, payDepth, depth))
                : Mathf.Lerp(1.4f, 1.9f, Mathf.InverseLerp(payDepth, bedrockDepth, depth));
            return grade * mul * LayerAt(worldX, worldZ, depth).gradeMul;
        }

        /// <summary>Loose dirt (m^3) and its gold within `radius` of a point.</summary>
        public float LooseVolume(Vector3 center, float radius, out float gold) => LooseVolume(center, radius, out gold, float.MinValue);

        /// <summary>Loose dirt within `radius`, only the part standing above height `above` (world m).</summary>
        public float LooseVolume(Vector3 center, float radius, out float gold, float above)
        {
            gold = 0f; float v = 0f;
            Range(center, radius, out int x0, out int z0, out int x1, out int z1);
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    float ddx = origin.x + x * cell - center.x, ddz = origin.z + z * cell - center.z;
                    if (ddx * ddx + ddz * ddz > radius * radius) continue;
                    float l = loose[z, x];
                    if (l <= 0f) continue;
                    float part = above == float.MinValue ? l : Mathf.Clamp(Surf(x, z) - above, 0f, l);
                    v += part * cellArea; gold += looseGold[z, x] * (part / l);
                }
            return v;
        }

        /// <summary>Loose dirt standing above height `above` in the strip `length` long and `halfW` to each side, ahead of `edge` along `fwd`
        /// (what a blade there has in front of it: not the dirt beside it, behind it or under the machine).</summary>
        public float LooseVolumeAhead(Vector3 edge, Vector3 fwd, float halfW, float length, out float gold, float above)
        {
            gold = 0f; float v = 0f;
            fwd.y = 0f; if (fwd.sqrMagnitude < 1e-6f) return 0f; fwd.Normalize();
            Range(edge + fwd * (length * 0.5f), Mathf.Sqrt(halfW * halfW + length * length * 0.25f), out int x0, out int z0, out int x1, out int z1);
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    float l = loose[z, x];
                    if (l <= 0f) continue;
                    float rx = origin.x + x * cell - edge.x, rz = origin.z + z * cell - edge.z;
                    float lon = rx * fwd.x + rz * fwd.z, lat = rx * fwd.z - rz * fwd.x;
                    if (lon < 0f || lon > length || Mathf.Abs(lat) > halfW) continue;
                    float part = Mathf.Clamp(Surf(x, z) - above, 0f, l);
                    v += part * cellArea; gold += looseGold[z, x] * (part / l);
                }
            return v;
        }

        /// <summary>Total loose dirt on the whole field (m^3).</summary>
        public float TotalLoose()
        {
            float v = 0f;
            for (int z = 0; z < res; z++) for (int x = 0; x < res; x++) v += loose[z, x];
            return v * cellArea;
        }

        void Range(Vector3 c, float r, out int x0, out int z0, out int x1, out int z1)
        {
            x0 = Mathf.Clamp(Mathf.FloorToInt((c.x - r - origin.x) / cell), 1, res - 2);
            x1 = Mathf.Clamp(Mathf.CeilToInt((c.x + r - origin.x) / cell), 1, res - 2);
            z0 = Mathf.Clamp(Mathf.FloorToInt((c.z - r - origin.z) / cell), 1, res - 2);
            z1 = Mathf.Clamp(Mathf.CeilToInt((c.z + r - origin.z) / cell), 1, res - 2);
        }

        // ------------------------------------------------------------------ digging / dumping

        /// <summary>Dig with a bucket tip anywhere: inside the dirt field, otherwise from a loose pile.</summary>
        public static MaterialLoad DigAnywhere(Vector3 tip, float radius, float maxVolume)
        {
            var site = At(tip);
            if (site != null && site.Contains(tip)) return site.Dig(tip, radius, maxVolume);
            var pile = DirtPile.FindContaining(tip);
            if (pile != null) return pile.Dig(maxVolume);
            return default;
        }

        /// <summary>Drop dirt on the ground at a point (onto the dirt field if it's there, otherwise a pile).</summary>
        public static void DropAt(Vector3 ground, MaterialLoad load)
        {
            if (load.IsEmpty) return;
            var rocks = load.TakeRocks();
            if (!rocks.IsEmpty) Boulder.SpawnFromLoad(ground, rocks);
            if (load.IsEmpty) return;
            var site = At(ground);
            if (site != null && site.Contains(ground)) site.Deposit(site.RollOff(ground, load.volume), load);
            else DirtPile.DropAt(ground, load);
        }

        /// <summary>Remove up to `want` m thickness from a cell: loose dirt first, then native ground (not below `floor`).</summary>
        MaterialLoad Remove(int x, int z, float thickness, float minY)
        {
            var got = new MaterialLoad();
            if (thickness <= 0f) return got;
            float fromLoose = Mathf.Min(thickness, loose[z, x]);
            if (fromLoose > 0f)
            {
                float f = loose[z, x] > 1e-6f ? fromLoose / loose[z, x] : 0f;
                float g = looseGold[z, x] * f, sa = looseSand[z, x] * f, gr = looseGravel[z, x] * f, cl = looseClay[z, x] * f;
                loose[z, x] -= fromLoose; looseGold[z, x] -= g;
                looseSand[z, x] -= sa; looseGravel[z, x] -= gr; looseClay[z, x] -= cl;
                if (loose[z, x] < 1e-5f) ClearLoose(x, z);
                got.volume += fromLoose * cellArea; got.goldGrams += g;
                got.sand += sa; got.gravel += gr; got.clay += cl;
                thickness -= fromLoose;
            }
            if (thickness > 0f)
            {
                float lowest = Mathf.Max(minY, Floor(x, z));
                float cut = Mathf.Min(thickness, native[z, x] - lowest);
                if (cut > 0f)
                {
                    float midDepth = orig[z, x] - (native[z, x] - cut * 0.5f);
                    float vol = cut * cellArea;
                    float wx = origin.x + x * cell, wz = origin.z + z * cell;
                    var layer = LayerAt(wx, wz, midDepth);
                    CutEnergyJ += vol * CutEnergyOf(layer.kind); CutBankM3 += vol;
                    // (out of the bank it bulks up: the same dirt, and the same gold, in more room)
                    float bulk = SoilSwell ? 1f + SwellOf(layer.kind) : 1f;
                    got.Add(MaterialLoad.Mix(vol * bulk, vol * GradeAt(wx, wz, midDepth), layer.sand, layer.gravel, layer.clay));
                    native[z, x] -= cut;
                    if (orig[z, x] - native[z, x] > waterTableDepth) Soak(x, z);
                }
            }
            return got;
        }

        /// <summary>Cut dirt with nowhere else to go, put down at `to` over a patch about as wide as it is deep would be
        /// tall (no square more than about 25 cm higher for it).</summary>
        void DropSpread(Vector3 to, MaterialLoad m)
        {
            float depthOne = (m.volume - m.rock) / cellArea;
            if (depthOne <= 0.25f) { AddLoose(Mathf.RoundToInt((to.x - origin.x) / cell), Mathf.RoundToInt((to.z - origin.z) / cell), m); return; }
            // (area needed for ~0.25 m deep, as a disc; the weights fall off to the edge, so a little wider)
            float r = Mathf.Clamp(Mathf.Sqrt(m.volume / (0.25f * Mathf.PI)) * 1.3f, cell * 1.5f, 2.5f);
            Deposit(to, m, r);
        }

        /// <summary>(tests) the most dirt put into one square at once, and what put it there.</summary>
        public static bool WatchDrops; public static float BigDrop; public static string BigDropWho = "";
        /// <summary>(tests) the most loose dirt put into one square over one frame (m), how many drops made it, and the last one's caller.</summary>
        public static float BigFrame; public static int BigFrameDrops; public static string BigFrameWho = "";
        static readonly System.Collections.Generic.Dictionary<int, (float d, int n)> frameAdds = new();
        static int frameAddsAt = -1;

        /// <summary>(tests) on: every bit of dirt put on the ground is added up by what put it there (AddsBy, m3).</summary>
        public static bool TraceAdds; public static readonly System.Collections.Generic.Dictionary<string, float> AddsBy = new();
        // (tests) dirt taken up and put straight back in the same square (a ripper loosening the ground): not counted as put down
        static bool addInPlace;
        // (tests, while WatchDrops) the last few lots of dirt put into each square: frame, metres, by what
        readonly System.Collections.Generic.Dictionary<int, System.Collections.Generic.List<(int f, float d, string who)>> cellAdds = new();
        /// <summary>(tests) the last few lots of dirt put into the square at `p` while WatchDrops was on, newest last.</summary>
        public string AddsAt(Vector3 p)
        {
            if (!CellOf(p, out int x, out int z) || !cellAdds.TryGetValue(z * res + x, out var l)) return "nothing";
            var sb = new System.Text.StringBuilder();
            foreach (var a in l) sb.Append($" [{Time.frameCount - a.f} frames ago {a.d:0.00} m by {a.who}]");
            return sb.Append($" (owned {Owns(x, z)}, loose {loose[z, x]:0.00} m)").ToString();
        }
        void AddLoose(int x, int z, MaterialLoad l)
        {
            x = Mathf.Clamp(x, 1, res - 2); z = Mathf.Clamp(z, 1, res - 2);
            OffBlock(ref x, ref z); // (landing on a block: it slides off beside it)
            float v = l.volume - l.rock; // boulders never go into the loose dirt
            if (v <= 0f) return;
            if (WatchDrops && !addInPlace)
            {
                var st = new System.Diagnostics.StackTrace(1, false); string k = ""; int got = 0;
                for (int i = 0; i < st.FrameCount && got < 3; i++)
                {
                    var mm = st.GetFrame(i).GetMethod(); if (mm == null || mm.Name == "Deposit" || mm.Name == "AddLoose") continue;
                    k += (got > 0 ? " < " : "") + mm.DeclaringType?.Name + "." + mm.Name; got++;
                }
                int ck = z * res + x;
                if (!cellAdds.TryGetValue(ck, out var cl)) cellAdds[ck] = cl = new System.Collections.Generic.List<(int, float, string)>();
                cl.Add((Time.frameCount, v / cellArea, k)); if (cl.Count > 8) cl.RemoveAt(0);
            }
            if (TraceAdds && !addInPlace)
            {
                var st = new System.Diagnostics.StackTrace(1, false); string k = ""; int got = 0;
                for (int i = 0; i < st.FrameCount && got < 2; i++)
                {
                    var mm = st.GetFrame(i).GetMethod(); if (mm == null || mm.Name == "Deposit" || mm.Name == "AddLoose") continue;
                    k += (got > 0 ? " < " : "") + mm.DeclaringType?.Name + "." + mm.Name; got++;
                }
                AddsBy.TryGetValue(k, out float t0); AddsBy[k] = t0 + v;
            }
            float was = loose[z, x];
            loose[z, x] += v / cellArea;
            if (WatchDrops && !addInPlace && v / cellArea > BigDrop) { BigDrop = v / cellArea; BigDropWho = new System.Diagnostics.StackTrace(1, false).ToString().Replace(System.Environment.NewLine, " < "); }
            if (WatchDrops && !addInPlace)
            {
                if (frameAddsAt != Time.frameCount) { frameAdds.Clear(); frameAddsAt = Time.frameCount; }
                int key = z * res + x; frameAdds.TryGetValue(key, out var fa); fa.d += v / cellArea; fa.n++; frameAdds[key] = fa;
                if (fa.d > BigFrame) { BigFrame = fa.d; BigFrameDrops = fa.n; BigFrameWho = new System.Diagnostics.StackTrace(1, false).ToString().Replace(System.Environment.NewLine, " < "); }
            }
            packed[z, x] *= was / loose[z, x]; // fresh fluffy dirt on top
            looseGold[z, x] += l.goldGrams;
            looseSand[z, x] += l.sand; looseGravel[z, x] += l.gravel; looseClay[z, x] += l.clay;
            Touch(x, z);
        }

        /// <summary>
        /// Dig with a bucket tip at `tip`: lowers the dirt around the tip toward the tip's height,
        /// removing at most `maxVolume` m^3 (loose dirt first), and returns what was removed.
        /// </summary>
        MaterialLoad DigCore(Vector3 tip, float radius, float maxVolume)
        {
            var removed = new MaterialLoad();
            if (maxVolume <= 0f) return removed;
            radius = Mathf.Max(radius, cell * 0.75f);
            Range(tip, radius, out int x0, out int z0, out int x1, out int z1);

            float potential = 0f;
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    float w = DigWeight(x, z, tip, radius);
                    if (w <= 0f) continue;
                    float target = Mathf.Max(tip.y, Floor(x, z));
                    float s = Surf(x, z);
                    if (s <= target) continue;
                    // (loose dirt comes out as it is; native ground bulks up as it comes out)
                    float th = s - target, lo = Mathf.Min(th, loose[z, x]), na = th - lo;
                    float bulk = SoilSwell && na > 0f ? 1f + SwellOf(LayerAt(origin.x + x * cell, origin.z + z * cell, orig[z, x] - native[z, x] + na * 0.5f).kind) : 1f;
                    potential += (lo + na * bulk) * w * cellArea;
                }
            if (potential <= 1e-6f) return removed;
            float scale = Mathf.Min(1f, maxVolume / potential);

            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    float w = DigWeight(x, z, tip, radius);
                    if (w <= 0f) continue;
                    float s = Surf(x, z);
                    float target = Mathf.Max(tip.y, Floor(x, z));
                    if (s <= target) continue;
                    removed.Add(Remove(x, z, (s - target) * w * scale, tip.y));
                    Touch(x, z);
                }
            return removed;
        }

        /// <summary>A bucket takes all the dirt across its width and almost none past its sides (straight walls).</summary>
        float DigWeight(int x, int z, Vector3 c, float radius)
        {
            float ddx = origin.x + x * cell - c.x, ddz = origin.z + z * cell - c.z;
            return Mathf.Clamp01((1.1f - Mathf.Sqrt(ddx * ddx + ddz * ddz) / radius) * 4f);
        }

        float Weight(int x, int z, Vector3 c, float radius)
        {
            float ddx = origin.x + x * cell - c.x, ddz = origin.z + z * cell - c.z;
            return Mathf.Clamp01(1.25f - Mathf.Sqrt(ddx * ddx + ddz * ddz) / radius);
        }

        /// <summary>Drop loose dirt at a point. It spreads a little, then slumps into a natural heap.</summary>
        public void Deposit(Vector3 at, MaterialLoad load) => Deposit(at, load, 0f);

        /// <summary>As above, spread over `radius` m (0 = by how much there is).</summary>
        float[] depW;
        public void Deposit(Vector3 at, MaterialLoad load, float radius)
        {
            if (load.IsEmpty) return;
            var rocks = load.TakeRocks();
            if (!rocks.IsEmpty) Boulder.SpawnFromLoad(at, rocks);
            if (load.IsEmpty) return;
            float r = radius > 0f ? Mathf.Max(radius, cell * 0.6f) : Mathf.Clamp(Mathf.Sqrt(load.volume) * 0.9f, Mathf.Max(cell * 0.6f, 0.3f), 1.6f); // (at least 30 cm across however fine the squares)
            Range(at, r, out int x0, out int z0, out int x1, out int z1);
            float sum = 0f;
            bool keep = keeps.Count > 0; // (not under a pushing dozer: DigSiteFlow)
            int nw = (x1 - x0 + 1) * (z1 - z0 + 1); bool cache = QuickSettle && nw > 0;
            if (cache && (depW == null || depW.Length < nw)) depW = new float[Mathf.NextPowerOfTwo(nw)];
            for (int z = z0, k = 0; z <= z1; z++) for (int x = x0; x <= x1; x++, k++)
            {
                float w = !keep || Behind(origin.x + x * cell, origin.z + z * cell, out _) <= 0f ? Weight(x, z, at, r) : -1f;
                if (cache) depW[k] = w;
                if (w >= 0f) sum += w;
            }
            if (sum <= 0f)
            {
                if (keep) at = OutFromUnder(at);
                AddLoose(Mathf.RoundToInt((at.x - origin.x) / cell), Mathf.RoundToInt((at.z - origin.z) / cell), load);
                return;
            }
            for (int z = z0, k = 0; z <= z1; z++)
                for (int x = x0; x <= x1; x++, k++)
                {
                    if (cache) { if (depW[k] < 0f) continue; }
                    else if (keep && Behind(origin.x + x * cell, origin.z + z * cell, out _) > 0f) continue;
                    float w = (cache ? depW[k] : Weight(x, z, at, r)) / sum;
                    if (w <= 0f) continue;
                    AddLoose(x, z, load.Scaled(w));
                }
        }

        /// <summary>
        /// A dozer blade (or a full loader bucket) moving forward: everything above the blade's bottom edge in the
        /// strip under the blade is shoved into the cells just ahead of it. The heap that builds up spills to the
        /// sides as berms. Returns the volume moved this call (m^3).
        /// </summary>
        public float BladePush(Vector3 edge, Vector3 forward, float width, float bottomY) => BladePush(edge, forward, width, bottomY, 0.8f, out _);

        struct CutBlock { public int bx, bz; public MaterialLoad m; public float top, lat, band; public int n; }
        readonly List<CutBlock> cutBlocks = new();

        void AddCutBlock(int bx, int bz, MaterialLoad m, float top, float lat, float band)
        {
            for (int k = 0; k < cutBlocks.Count; k++)
            {
                var c = cutBlocks[k];
                if (c.bx != bx || c.bz != bz) continue;
                c.m.Add(m); c.top = Mathf.Max(c.top, top); c.lat += lat; c.band += band; c.n++;
                cutBlocks[k] = c;
                return;
            }
            cutBlocks.Add(new CutBlock { bx = bx, bz = bz, m = m, top = top, lat = lat, band = band, n = 1 });
        }

        /// <summary>Blades cut dirt into real clods that they push along (off: it moves straight to the cells ahead).</summary>
        public static bool PushClods = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-noclods") < 0;
        /// <summary>The whole blade's width while a machine pushes in pieces (an angled blade: 4 pieces), for the clod size.</summary>
        public static float BladeWidthHint;
        public void BladeWidthHintSet(float w) => BladeWidthHint = w;

        /// <summary>As above; `ahead` = how far in front of the edge the dirt lands, `fromNative` = how much was cut from unbroken ground.</summary>
        public float BladePush(Vector3 edge, Vector3 forward, float width, float bottomY, float ahead, out float fromNative)
            => BladePush(edge, forward, width, bottomY, ahead, float.MaxValue, out fromNative);

        /// <summary>
        /// Spread dirt (an excavator bucket dragged or swung through a pile): like BladePush, but it takes the
        /// loose layer plus at most `nativeCut` metres of the unbroken ground under it, so a dragged bucket can
        /// shave high ground and grade it, like a real one. Returns m^3 moved.
        /// </summary>
        public float Spread(Vector3 edge, Vector3 dir, float width, float bottomY, float ahead, float nativeCut = 0f)
            => BladePush(edge, dir, width, bottomY, ahead, Mathf.Max(0f, nativeCut), out _);
        /// <summary>As above; `fromNative` = how much of it was cut from the unbroken ground.</summary>
        public float Spread(Vector3 edge, Vector3 dir, float width, float bottomY, float ahead, float nativeCut, out float fromNative)
            => BladePush(edge, dir, width, bottomY, ahead, Mathf.Max(0f, nativeCut), out fromNative);

        float BladePush(Vector3 edge, Vector3 forward, float width, float bottomY, float ahead, float nativeLimit, out float fromNative)
        {
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            try { return BladePushCore(edge, forward, width, bottomY, ahead, nativeLimit, out fromNative); }
            finally { PushMs += (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency; }
        }

        /// <summary>(tests) dirt a blade cut that went straight onto the ground ahead instead of becoming clods, m^3.</summary>
        public static float BladeAsGround;

        float BladePushCore(Vector3 edge, Vector3 forward, float width, float bottomY, float ahead, float nativeLimit, out float fromNative)
        {
            fromNative = 0f;
            forward.y = 0f; forward.Normalize();
            Vector3 right = new Vector3(forward.z, 0f, -forward.x);
            const float back = 0.35f, front = 0.3f;
            float reach = width * 0.5f + 1f;
            bool clods = PushClods && Application.isPlaying;
            if (clods) DirtGrains.Blade(edge, forward, width, Mathf.Clamp(width * 0.32f, 0.5f, 2.2f), BladeWidthHint);
            float bladeWidthNow = BladeWidthHint > 0f ? BladeWidthHint : width;
            Range(edge, reach, out int x0, out int z0, out int x1, out int z1);
            float moved = 0f;
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    float rx = origin.x + x * cell - edge.x, rz = origin.z + z * cell - edge.z;
                    float lat = rx * right.x + rz * right.z;
                    float lon = rx * forward.x + rz * forward.z;
                    if (Mathf.Abs(lat) > width * 0.5f || lon < -back || lon > front) continue;
                    float s = Surf(x, z);
                    if (s <= bottomY + 0.01f) continue;
                    float looseHere = loose[z, x] * cellArea;
                    float cutDepth = Mathf.Min(s - bottomY, loose[z, x] + nativeLimit);
                    if (cutDepth <= 0.002f) continue;
                    var m = Remove(x, z, cutDepth, bottomY);
                    if (m.IsEmpty) continue;
                    fromNative += Mathf.Max(0f, m.volume - looseHere);
                    Touch(x, z);
                    // each cut row lands in its own row of the heap in front (not all in one row: that made a spike)
                    float band = Mathf.InverseLerp(-back, front, lon);
                    // the cut dirt becomes clods right where it was, and the blade face shoves them along (a real
                    // rolling heap); only if there are too many clods about already does it drop ahead the old way
                    // (on fine ground the cut is gathered into blocks of the map's squares first: clods as big and as many
                    // as before, not four times as many little ones)
                    if (clods && detail > 1) AddCutBlock(x / detail, z / detail, m, s, lat, band);
                    else if (!(clods && DirtGrains.Cut(new Vector3(origin.x + x * cell, 0f, origin.z + z * cell), cell, bottomY, s, m, null, false, Mathf.Clamp(bladeWidthNow * 0.004f, 0.006f, 0.022f))))
                    {
                        if (clods) BladeAsGround += m.volume;
                        Vector3 to = edge + right * lat + forward * (ahead + band * Mathf.Max(cell * 1.5f, ahead * 0.6f));
                        // (spread over a patch as big as the dirt is: a machine's hull dragged through a deep heap cut a
                        // column metres tall, and all of it into the one square ahead stood up as a spike)
                        DropSpread(to, m);
                    }
                    // a few bits fly off the cut
                    if (Random.value < (clods ? 0.05f : 0.18f) / (detail * detail))
                        DirtGrains.Spray(new Vector3(origin.x + x * cell, s - 0.05f, origin.z + z * cell),
                            forward * Random.Range(1.2f, 2.6f) + Vector3.up * Random.Range(0.8f, 2.2f) + right * Random.Range(-0.7f, 0.7f),
                            DirtGrains.PickCategory(m), Random.Range(0.06f, 0.13f));
                    moved += m.volume;
                }
            for (int k = 0; k < cutBlocks.Count; k++)
            {
                var cb = cutBlocks[k];
                float half = (detail - 1) * 0.5f;
                var at = new Vector3(origin.x + (cb.bx * detail + half) * cell, 0f, origin.z + (cb.bz * detail + half) * cell);
                if (!DirtGrains.Cut(at, cell * detail, bottomY, cb.top, cb.m, null, false, Mathf.Clamp(bladeWidthNow * 0.004f, 0.006f, 0.022f)))
                {
                    BladeAsGround += cb.m.volume;
                    // (spread over a block of squares as big as the one it was cut from: all in one fine square made
                    // a spike metres tall that took the slumping half a second a frame to bring down)
                    Vector3 to = edge + right * (cb.lat / cb.n) + forward * (ahead + cb.band / cb.n * Mathf.Max(cell * 1.5f, ahead * 0.6f));
                    int tx = Mathf.RoundToInt((to.x - origin.x) / cell) - detail / 2, tz = Mathf.RoundToInt((to.z - origin.z) / cell) - detail / 2;
                    if (cb.m.volume / (cellArea * detail * detail) > 0.25f) DropSpread(to, cb.m);
                    else
                    {
                        var part = cb.m.Scaled(1f / (detail * detail));
                        for (int dz = 0; dz < detail; dz++) for (int dx = 0; dx < detail; dx++) AddLoose(tx + dx, tz + dz, part);
                    }
                }
            }
            cutBlocks.Clear();
            if (moved > 0f)
            {
                AfterGroundMoved(edge, reach + 0.5f, edge + forward * ahead);
                // the heap slumps now, before this frame's ground is drawn (for at most a few milliseconds a frame in
                // all: a slow frame runs more physics steps, and slumping a huge heap for each made the next frame
                // slower still; what's left slumps in this frame's Update, still before the ground is drawn)
                if (Time.frameCount != bladeRelaxFrame) { bladeRelaxFrame = Time.frameCount; bladeRelaxMs = 0f; }
                if (bladeRelaxMs < BladeSlumpMs)
                {
                    long r0 = System.Diagnostics.Stopwatch.GetTimestamp();
                    Relax(3000 * detail * detail, BladeSlumpMs - bladeRelaxMs);
                    bladeRelaxMs += (float)((System.Diagnostics.Stopwatch.GetTimestamp() - r0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
                }
            }
            return moved;
        }

        /// <summary>
        /// A ripper shank dragged through the ground: breaks the native ground around the tip down to the tip's
        /// depth into loose dirt, in place. Loose dirt is quicker to dig and easier to push. Returns m^3 broken.
        /// </summary>
        public float Rip(Vector3 tip, float radius)
        {
            if (!Contains(tip)) return 0f;
            Range(tip, radius, out int x0, out int z0, out int x1, out int z1);
            float broken = 0f;
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    float ddx = origin.x + x * cell - tip.x, ddz = origin.z + z * cell - tip.z;
                    if (ddx * ddx + ddz * ddz > radius * radius) continue;
                    float target = Mathf.Max(tip.y, Floor(x, z));
                    float t = native[z, x] - target;
                    if (t <= 0.01f) continue;
                    var m = Remove(x, z, loose[z, x] + t, target); // all loose on top + the broken native layer
                    broken += t * cellArea;
                    addInPlace = true;
                    AddLoose(x, z, m);                            // ...goes straight back as loose dirt
                    addInPlace = false;
                }
            Boulder.Loosen(tip, radius + 0.7f);
            if (broken > 0f) AfterGroundMoved(tip, radius + 0.5f, tip);
            return broken;
        }

        /// <summary>Wheels and tracks scuff the grass off, leaving dirt ruts.</summary>
        public void Trample(Vector3 at, float radius)
        {
            if (!Contains(at)) return;
            Range(at, radius, out int x0, out int z0, out int x1, out int z1);
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    if (trampled[z, x]) continue;
                    float ddx = origin.x + x * cell - at.x, ddz = origin.z + z * cell - at.z;
                    if (ddx * ddx + ddz * ddz > radius * radius) continue;
                    trampled[z, x] = true;
                    MarkChunks(x, z);
                }
        }

        // ------------------------------------------------------------------ slumping

        void Touch(int x, int z)
        {
            Queue(x, z);
            Queue(x - 1, z); Queue(x + 1, z); Queue(x, z - 1); Queue(x, z + 1);
            MarkHeights(x, z);
        }

        void Queue(int x, int z)
        {
            if (x < 1 || z < 1 || x > res - 2 || z > res - 2) return;
            // (the strip round it is its neighbour's to settle; Dec 6 2026, "when my friend is bulldozing we both see these huge spikes
            // of dirt": not where there's no neighbour there to do it, at the edge of the map by the mountains or where the next piece is
            // asleep: dirt pushed into that strip stood up in spikes that never slid down)
            if (countryTile && !Owns(x, z) && (!EdgeSettle || NeighbourSettles(x, z))) return;
            int i = z * res + x;
            if (QueuedAdd(i)) next.Add(i);
        }

        static readonly int[] nx = { 1, -1, 0, 0 }, nz = { 0, 0, 1, -1 };
        readonly float[] excess = new float[8];
        // loose dirt slides to all 8 squares round it (only the 4 beside it made square pyramids with long flat faces)
        static readonly int[] nx8 = { 1, -1, 0, 0, 1, 1, -1, -1 }, nz8 = { 0, 0, 1, -1, 1, -1, 1, -1 };
        const float Diag = 1.41421356f;

        int bladeRelaxFrame = -1; float bladeRelaxMs;
        /// <summary>
        /// Most milliseconds a frame the slumping may take while playing (blades, and the rest of the frame): a huge
        /// heap of loose dirt on fine ground could take a quarter of a second a frame to settle. Light work never gets
        /// near it; past it the heap carries on slumping next frame.
        /// </summary>
        // (Dec 8 2026) the quick settling (QuickSettle) gets 2.8 times as many squares done a millisecond: its time a frame is cut to 0.4 of
        // what it was, so as much dirt slides each frame as before (a heap settles at the same pace), in well under half the time
        static float SlumpScale => QuickSettle ? 0.4f : 1f;
        static float BladeSlumpMs => 3f * SlumpScale;
        static float FrameSlumpMs => 4f * SlumpScale;
        static float FrameSlumpAllMs => 2.5f * SlumpScale;
        /// <summary>(tests) false: each dig ground settles for its own 4 ms a frame (the old way).</summary>
        public static bool SharedSlump = true;
        static int slumpFrame = -1, slumpSites, slumpSitesLast;

        /// <summary>Let loose dirt slide off anything steeper than its angle of repose.</summary>
        public void Relax(int budget) => Relax(budget, float.MaxValue);

        /// <summary>As above, stopping after about `maxMs` milliseconds.</summary>
        public void Relax(int budget, float maxMs)
        {
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            if (heldWait.Count > 0) HeldWaitTick();
            relaxStop = maxMs >= float.MaxValue ? long.MaxValue : t0 + (long)(maxMs * System.Diagnostics.Stopwatch.Frequency / 1000.0);
            if (++relaxPass == int.MaxValue) { if (relaxMarkAt != null) System.Array.Clear(relaxMarkAt, 0, relaxMarkAt.Length); relaxPass = 1; }
            softMark = true; spikePass = false;
            try { using (pmRelax.Auto()) RelaxCore(budget); }
            finally { softMark = false; RelaxMs += (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency; }
        }

        long relaxStop = long.MaxValue;
        bool[] sliding;
        /// <summary>Tests: off = the old way (every bit over its angle slides, however little).</summary>
        public static bool SettleBand = true;
        /// <summary>For the tests: squares the slumping looked at, and squares it actually moved dirt from.</summary>
        public static long RelaxLooks, RelaxMoves;

        void RelaxCore(int budget)
        {
            // (Dec 12 2026) the round it was part way through is carried on next frame where it left off: putting the rest of it back on the
            // queue every frame went through all of a big dozer's 20,000 waiting squares to look at a hundred. The new squares that stand up
            // steep still go first: every fourth frame they're taken out of the queue and put next in the round
            bool spikeFrame = SpikesFirst && !spikePass && ((Time.frameCount + (GetInstanceID() & 3)) & 3) == 0;
            if (KeepPlace && spikeFrame && activePos < active.Count && next.Count > 0) { spikePass = true; using (pmSpk.Auto()) SpikesFromNext(); }
            while (budget > 0 && (next.Count > 0 || (KeepPlace && activePos < active.Count)))
            {
                if (!KeepPlace || activePos >= active.Count)
                {
                    active.Clear(); active.AddRange(next);
                    next.Clear(); QueuedClear(); activePos = 0;
                    // (every fourth frame: looking down the whole queue took 2 ms a frame with a big dozer's 20,000 squares waiting)
                    if (spikeFrame && !spikePass && active.Count > 1500) { spikePass = true; using (pmSpk.Auto()) SpikesToFront(); }
                }
                int processed = activePos;
                for (; processed < active.Count && budget > 0; processed++, budget--)
                {
                    if ((budget & 127) == 0 && relaxStop != long.MaxValue && System.Diagnostics.Stopwatch.GetTimestamp() > relaxStop) { budget = 0; break; } // (out of time: the rest waits)
                    int i = active[processed];
                    int x = i % res, z = i / res;
                    if (netHeld.Count > 0 && NetHeld(i)) { HeldWait(i); continue; } // (a friend's game is settling it: looked at again once it's ours)
                    RelaxLooks++;
                    using (pmWall.Auto()) CheckWall(x, z);
                    float l = loose[z, x];
                    if (l <= 1e-5f) continue;
                    float s = native[z, x] + l;
                    float total = 0f;
                    float step = MaxStepAt(x, z);
                    // a slope that has come to rest stays put until it's a little (about 2°) past its angle; once
                    // sliding it goes all the way down to its angle. So a heap near its angle isn't fussed with every
                    // frame for nothing, and it settles to a clean slope instead of creeping.
                    sliding ??= new bool[res * res];
                    if (SettleBand && !sliding[i]) { float tn = step / cell; step += cell * 0.035f * (1f + tn * tn); }
                    for (int k = 0; k < 8; k++)
                    {
                        int ax = x + nx8[k], az = z + nz8[k];
                        if (netHeld.Count > 0 && NetHeld(az * res + ax)) { excess[k] = 0f; HeldWait(az * res + ax); continue; }
                        float d = s - Held(ax, az) - (k < 4 ? step : step * Diag);
                        excess[k] = d > 0f ? (k < 4 ? d : d * 0.5f) : 0f; // (a diagonal is further: it takes less)
                        total += excess[k];
                    }
                    if (total <= 1e-4f) { sliding[i] = false; continue; }
                    // move a share of the excess (damped so piles settle smoothly instead of oscillating)
                    float move = Mathf.Min(l, total * 0.4f);
                    // (a fraction of a millimetre: it's at rest)
                    if (SettleBand && move < 2e-4f) { sliding[i] = false; continue; }
                    sliding[i] = true;
                    RelaxMoves++; LastMoveSite = this; LastMovePos = new Vector3(origin.x + x * cell, move, origin.z + z * cell);
                    float fr = move / l;
                    float g = looseGold[z, x] * fr, sa = looseSand[z, x] * fr, gr = looseGravel[z, x] * fr, cl = looseClay[z, x] * fr;
                    loose[z, x] -= move; looseGold[z, x] -= g;
                    looseSand[z, x] -= sa; looseGravel[z, x] -= gr; looseClay[z, x] -= cl;
                    // a bit of dirt visibly tumbling down the face of a slide
                    if (move > 0.03f && Random.value < 0.04f / (detail * detail))
                    {
                        int k0 = excess[0] >= excess[1] && excess[0] >= excess[2] && excess[0] >= excess[3] ? 0 : excess[1] >= excess[2] && excess[1] >= excess[3] ? 1 : excess[2] >= excess[3] ? 2 : 3;
                        DirtGrains.Spray(CellPos(x, z) + Vector3.up * 0.05f, new Vector3(nx[k0], -0.3f, nz[k0]) * 1.2f, 0, Random.Range(0.04f, 0.09f));
                    }
                    for (int k = 0; k < 8; k++)
                    {
                        if (excess[k] <= 0f) continue;
                        float f = excess[k] / total;
                        int ax = x + nx8[k], az = z + nz8[k];
                        float was = loose[az, ax];
                        loose[az, ax] += move * f; looseGold[az, ax] += g * f;
                        packed[az, ax] *= was / loose[az, ax];
                        looseSand[az, ax] += sa * f; looseGravel[az, ax] += gr * f; looseClay[az, ax] += cl * f;
                        sliding[az * res + ax] = true;
                        Queue(ax, az);
                        RelaxMark(ax, az);
                    }
                    Queue(x, z); Queue(x - 1, z); Queue(x + 1, z); Queue(x, z - 1); Queue(x, z + 1);
                    Queue(x - 1, z - 1); Queue(x + 1, z - 1); Queue(x - 1, z + 1); Queue(x + 1, z + 1);
                    RelaxMark(x, z);
                }
                // anything we ran out of budget for goes back on the queue
                // (Dec 11 2026, "still when dozing i keep getting spikes": at the front of it. Behind the squares this round had just set
                // sliding, a dozer kept the front of the queue full with fresh ones by its blade and those at the back were put back again
                // every frame: a column of dirt 3 m over everything round it stood queued, and never looked at, as long as it was pushing)
                activePos = processed;
                if (KeepPlace) continue;
                using var _lf = pmLeft.Auto();
                if (FairSettle && processed < active.Count && next.Count > 0)
                {
                    leftover.Clear();
                    for (; processed < active.Count; processed++) { int i = active[processed]; if (QueuedAdd(i)) leftover.Add(i); }
                    next.InsertRange(0, leftover);
                }
                for (; processed < active.Count; processed++)
                {
                    int i = active[processed];
                    if (QueuedAdd(i)) next.Add(i);
                }
                activePos = active.Count;
            }
        }
        /// <summary>(tests) false: what a round ran out of time for goes back on the queue every frame (OLD_QUEUE=1, the way before Dec 12 2026).</summary>
        public static bool KeepPlace = System.Environment.GetEnvironmentVariable("OLD_QUEUE") != "1";
        int activePos;
        /// <summary>Squares still to settle: the queue and what's left of the round under way.</summary>
        int Pending => next.Count + Mathf.Max(0, active.Count - activePos);
        bool IsSpike(int i)
        {
            int x = i % res, z = i / res;
            if (x < 1 || z < 1 || x > res - 2 || z > res - 2 || loose[z, x] <= 0.05f) return false;
            float s = native[z, x] + loose[z, x];
            float a = native[z, x + 1] + loose[z, x + 1], b = native[z, x - 1] + loose[z, x - 1], c = native[z + 1, x] + loose[z + 1, x], d = native[z - 1, x] + loose[z - 1, x];
            return s - Mathf.Min(Mathf.Min(a, b), Mathf.Min(c, d)) > 0.5f;
        }
        /// <summary>The squares in the queue standing steep: taken out of it and settled next in the round under way.</summary>
        void SpikesFromNext()
        {
            spikeTmp.Clear();
            int w = 0;
            for (int k = 0; k < next.Count; k++) { int i = next[k]; if (IsSpike(i)) spikeTmp.Add(i); else next[w++] = i; }
            if (spikeTmp.Count == 0) return;
            next.RemoveRange(w, next.Count - w);
            active.InsertRange(activePos, spikeTmp);
            // (no longer marked queued: settled a share at a time, it must be able to queue itself again for the rest)
            foreach (int i in spikeTmp) { if (queuedAt != null && i < queuedAt.Length) queuedAt[i] = 0; queued.Remove(i); }
            SpikesFronted += spikeTmp.Count;
        }

        /// <summary>True while dirt is still sliding somewhere.</summary>
        public bool Settling => Pending > 0;
        /// <summary>(tests) false: a long queue is settled in the order it came (OLD_SPIKE_ORDER=1, the way before Dec 11 2026).</summary>
        public static bool SpikesFirst = System.Environment.GetEnvironmentVariable("OLD_SPIKE_ORDER") != "1";
        /// <summary>(tests) squares put to the front of the queue for standing up steep.</summary>
        public static long SpikesFronted;
        bool spikePass;
        readonly List<int> spikeTmp = new();
        // (Dec 11 2026, "still getting clod spikes" (a picture: thin poles of dirt metres tall at a cliff's edge with the 66.5 t dozing over it))
        // while a big dozer pushes, 5,000 to 13,000 squares wait to settle and only a few thousand get a turn a frame; a pole of loose dirt
        // 3.5 m over every square round it waited its turn behind thousands that had a centimetre to go. Once a frame, with the queue that
        // long, the squares standing more than half a metre over the lowest one beside them go first
        void SpikesToFront()
        {
            spikeTmp.Clear();
            int w = 0;
            for (int k = 0; k < active.Count; k++)
            {
                int i = active[k], x = i % res, z = i / res;
                if (x < 1 || z < 1 || x > res - 2 || z > res - 2 || loose[z, x] <= 0.05f) { active[w++] = i; continue; }
                float s = native[z, x] + loose[z, x];
                // (the bare ground round it, not a block's top on it: a dictionary looked in four times for each of 20,000 squares)
                float a = native[z, x + 1] + loose[z, x + 1], b = native[z, x - 1] + loose[z, x - 1], c = native[z + 1, x] + loose[z + 1, x], d = native[z - 1, x] + loose[z - 1, x];
                float lo = Mathf.Min(Mathf.Min(a, b), Mathf.Min(c, d));
                if (s - lo > 0.5f) spikeTmp.Add(i); else active[w++] = i;
            }
            if (spikeTmp.Count == 0) return;
            active.RemoveRange(w, active.Count - w);
            active.InsertRange(0, spikeTmp);
            SpikesFronted += spikeTmp.Count;
        }
        /// <summary>(tests) false: squares the settling ran out of time for went to the back of the queue (the way before).</summary>
        public static bool FairSettle = System.Environment.GetEnvironmentVariable("OLD_SETTLE_ORDER") != "1";
        readonly List<int> leftover = new();

        // ------------------------------------------------------------------ change tracking + rendering

        /// <summary>Goes up whenever a height here changes (the forest roads over it look again: World/ForestRoadLive).</summary>
        [System.NonSerialized] public int HeightEdits;
        static readonly Unity.Profiling.ProfilerMarker pmSpk = new("DigSite.SpikesToFront"), pmLeft = new("DigSite.Leftovers"), pmRelax = new("DigSite.RelaxCore"), pmMark = new("DigSite.MarkHeights"), pmWall = new("DigSite.CheckWall"), pmNet = new("DigSite.NetMark"), pmGG = new("DigSite.GrainCell");
        void MarkHeights(int x, int z)
        {
            using var _m = pmMark.Auto();
            HeightEdits++;
            if (x < dx0) dx0 = x; if (x > dx1) dx1 = x;
            if (z < dz0) dz0 = z; if (z > dz1) dz1 = z;
            ColMark(x, z);
            MarkChunks(x, z);
            using (pmGG.Auto()) FPSBase.Grains.GrainGround.CellChanged(this, origin.x + x * cell, origin.z + z * cell); // (grain dirt: the grains re-read the ground here)
        }

        void MarkChunks(int x, int z)
        {
            if (softMark) SoftMarks++; else { HardMarks++; hardMarkAt = Time.unscaledTime; }
            NetMark(x, z);
            int i0 = Mathf.Clamp((x - 1) / chunkCells, 0, chunksX - 1), i1 = Mathf.Clamp(x / chunkCells, 0, chunksX - 1);
            int j0 = Mathf.Clamp((z - 1) / chunkCells, 0, chunksZ - 1), j1 = Mathf.Clamp(z / chunkCells, 0, chunksZ - 1);
            if (chunkDirtyAt == null || chunkDirtyAt.GetLength(0) != chunksZ || chunkDirtyAt.GetLength(1) != chunksX) chunkDirtyAt = new float[chunksZ, chunksX];
            for (int j = j0; j <= j1; j++) for (int i = i0; i <= i1; i++)
            {
                // (tests) when it first needed redrawing as dug (not only settled)
                if (!softMark && (!chunkDirty[j, i] || chunkSoft[j, i])) chunkDirtyAt[j, i] = Time.unscaledTime;
                chunkSoft[j, i] = softMark && (!chunkDirty[j, i] || chunkSoft[j, i]); chunkDirty[j, i] = true;
            }
            if (quarterDirty == null) return;
            int hc = chunkCells / 2;
            for (int dz = -1; dz <= 0; dz++)
                for (int dx = -1; dx <= 0; dx++)
                {
                    int qx = Mathf.Clamp(x + dx, 0, res - 2), qz = Mathf.Clamp(z + dz, 0, res - 2);
                    int i = Mathf.Min(qx / chunkCells, chunksX - 1), j = Mathf.Min(qz / chunkCells, chunksZ - 1);
                    int q = ((qx - i * chunkCells) >= hc ? 1 : 0) | ((qz - j * chunkCells) >= hc ? 2 : 0);
                    quarterDirty[j, i] |= (byte)(1 << q);
                }
        }

        /// <summary>(tests) false: every piece of ground settles and has its physics redone at full rate wherever it is (NEAR_ONLY=0, the way before Dec 11 2026).</summary>
        // (off: on the save's timing runs it only put the settling off, a whole digging's dirt still settling minutes later in the next machine; NEAR_ONLY=1 to try it)
        public static bool NearOnly = System.Environment.GetEnvironmentVariable("NEAR_ONLY") == "1";
        /// <summary>(tests) settling turns skipped on ground with nothing near, and physics redos put off.</summary>
        public static long FarSkips, FarColSkips;
        static int agentFrame = -1;
        static readonly List<Vector3> agents = new();
        /// <summary>What can move dirt this frame: where you're looking from, and every machine someone's in or that's moving.</summary>
        static void Agents()
        {
            if (agentFrame == Time.frameCount) return;
            agentFrame = Time.frameCount; agents.Clear();
            var cam = TuftRenderer.ActiveCamera();
            if (cam != null) agents.Add(cam.transform.position);
            foreach (var v in FPSBase.Vehicles.VehicleBase.All)
            {
                if (v == null) continue;
                var rb = v.GetComponent<Rigidbody>();
                if (v.Occupied || (rb != null && !rb.isKinematic && rb.linearVelocity.sqrMagnitude > 0.01f)) agents.Add(v.transform.position);
            }
            if (cam == null && agents.Count == 0) agents.Add(new Vector3(0f, 0f, 0f));
        }
        Rect AreaRect => countryTile ? ownRect : new Rect(origin.x, origin.z, (res - 1) * cell, (res - 1) * cell);
        /// <summary>Is anything that can move dirt within `reach` m of this rectangle (x/z)?</summary>
        static bool NearAgent(Rect r, float reach)
        {
            Agents();
            foreach (var a in agents)
            {
                float dx = Mathf.Max(0f, Mathf.Max(r.xMin - a.x, a.x - r.xMax)), dz = Mathf.Max(0f, Mathf.Max(r.yMin - a.z, a.z - r.yMax));
                if (dx * dx + dz * dz < reach * reach) return true;
            }
            return false;
        }

        void Update()
        {
            long t0 = Core.LagParts.T();
            TestUpdates++;
            if (heldWait.Count > 0) HeldWaitTick();
            // (Dec 2026, "I need more frames") the settling shares one bit of the frame between all the dig grounds: the mine, the town
            // and each piece of the landscape took 4 ms each (12-16 ms a frame after a load, with dirt settling on all of them)
            if (Time.frameCount != slumpFrame) { slumpFrame = Time.frameCount; slumpSitesLast = slumpSites; slumpSites = 0; }
            // (Dec 11 2026, "only actually check simulated dirt when its within range of something that can effect it") a piece of ground
            // with nothing near it that can move its dirt (you, a machine at work) settles one frame in eight: its dirt still comes to rest,
            // just slower, and the frame's settling time goes to the ground round you and the machines
            if (Pending > 0 && NearOnly && !NearAgent(AreaRect, 60f) && ((Time.frameCount + (GetInstanceID() & 7)) & 7) != 0) { FarSkips++; }
            else if (Pending > 0)
            {
                slumpSites++;
                bool quiet = Quiet;
                Relax(slumpBudget, SharedSlump ? Mathf.Max((quiet ? 0.15f : 0.4f) * SlumpScale, (quiet ? 1f * SlumpScale : FrameSlumpAllMs) / Mathf.Max(1, slumpSitesLast)) : FrameSlumpMs);
            }
            using (pmDry.Auto()) DryOut(Time.deltaTime);
            using (pmCrumbles.Auto()) ProcessCrumbles(false);
            using (pmGrass.Auto()) DrawGrass();
            using (pmClumps.Auto()) DrawClumps();
            Core.LagParts.SiteUpdMs += Core.LagParts.Since(t0);
        }

        // redraw what changed: as many pieces as fit in a few milliseconds (a busy heap stays smooth), nearest first
        void LateUpdate() { long t0 = Core.LagParts.T(); using (pmLods.Auto()) { UpdateLods(); FlatShadowsTick(); } using (pmFlush.Auto()) Flush(64, 2f); TestAfterFlush?.Invoke(this); using (pmDecor.Auto()) CatchUpDecor(); Core.LagParts.SiteLateMs += Core.LagParts.Since(t0); }
        static readonly Unity.Profiling.ProfilerMarker pmDry = new("DigSite.DryOut"), pmCrumbles = new("DigSite.Crumbles"), pmGrass = new("DigSite.Grass"), pmClumps = new("DigSite.Clumps"),
            pmLods = new("DigSite.Lods"), pmFlush = new("DigSite.Flush"), pmDecor = new("DigSite.Decor");

        /// <summary>Push height changes to the physics collider and rebuild up to `maxChunks` changed meshes.</summary>
        public void Flush(int maxChunks) => Flush(maxChunks, float.MaxValue);

        static readonly System.Diagnostics.Stopwatch flushWatch = new();
        /// <summary>(tests) false: each dig ground has its own few milliseconds of redrawing a frame (the old way), not one share for all of them.</summary>
        public static bool SharedFlush = true;
        /// <summary>The time CountryGround spent making new ground in the frame NewGroundFrame (ms).</summary>
        public static double NewGroundMs; public static int NewGroundFrame = -1;
        /// <summary>Other work done as you move (new ground, the river's window moved) this frame: counted against the redrawing's time.</summary>
        public static void MovingWork(double ms) { if (NewGroundFrame == Time.frameCount) NewGroundMs += ms; else { NewGroundFrame = Time.frameCount; NewGroundMs = ms; } }
        /// <summary>(tests) false: the redrawing has its time whatever the new ground took (the way before).</summary>
        public static bool ShareWithNewGround = System.Environment.GetEnvironmentVariable("VR_OLD_GROUND") != "1";
        static int frameOf = -1, frameBuilt; static double frameMs;
        bool flushOwed;
        /// <summary>(tests) false: at least two pieces a frame for each ground, and every owed ground its turn (the way before).</summary>
        public static bool TightFlush = true;
        static int candFrame = -1, candNextSince = int.MaxValue, owedFrame = -1, lodNearFrame = -1; static DigSite candNow, candNext;
        int owedSince;
        // (when the redrawing's time is up: a close piece's other quarters wait for the next frame)
        static long pieceStop = long.MaxValue;
        /// <summary>(tests) close pieces left part redrawn (their other quarters the next frame).</summary>
        public static int QuartersPutOff;
        /// <summary>(tests) a piece of it is waiting to be redrawn (and it's its turn: one changed only by settling waits a little).</summary>
        public bool RedrawDue => AnyDueChunk(Time.unscaledTime, Eye());
        /// <summary>(tests) pieces of this one redrawn so far.</summary>
        public int MyRebuilds;
        /// <summary>(tests) the drawn piece of ground under `p` is waiting to be redrawn; how long since it was last drawn (s).</summary>
        public bool TestPieceWaiting(Vector3 p, out float since)
        {
            int ci = Mathf.Clamp(Mathf.FloorToInt((p.x - origin.x) / cell) / chunkCells, 0, chunksX - 1), cj = Mathf.Clamp(Mathf.FloorToInt((p.z - origin.z) / cell) / chunkCells, 0, chunksZ - 1);
            // (only a piece changed by digging, pushing or dumping: one changed only by settling waits its turn on purpose)
            if (!chunkDirty[cj, ci] || chunkSoft[cj, ci] || chunkDirtyAt == null) { since = 0f; return false; }
            since = Time.unscaledTime - Mathf.Max(chunkDirtyAt[cj, ci], chunkBuiltAt[cj, ci]); return true;
        }
        float[,] chunkDirtyAt;
        /// <summary>(tests) the highest the physics ground can stand, and the lowest (m).</summary>
        public float TestCeiling => baseY + sizeY; public float TestFloorY => baseY;
        /// <summary>(tests) the height of the physics ground (what machines stand on) at `p`; NaN off it.</summary>
        /// <summary>(tests) called once a ground has sent its changed heights to the physics this frame (what the next physics step stands on).</summary>
        public static System.Action<DigSite> TestAfterFlush;
        public string TestColNote(Vector3 p)
        {
            int x = Mathf.Clamp(Mathf.RoundToInt((p.x - origin.x) / cell), 0, res - 1), z = Mathf.Clamp(Mathf.RoundToInt((p.z - origin.z) / cell), 0, res - 1);
            int ci = Mathf.Clamp(x / chunkCells, 0, chunksX - 1), cj = Mathf.Clamp(z / chunkCells, 0, chunksZ - 1);
            bool pend = cbx0 != null && cbx1[cj, ci] >= cbx0[cj, ci];
            float held = data != null ? baseY + data.GetHeight(x, z) : float.NaN;
            return $"square dirt {Surf(x, z):0.00}, heightmap holds {held:0.00}, physics marked waiting {pend}, box {dx0}..{dx1}";
        }
        public float TestColliderY(Vector3 p)
        {
            var col = GetComponent<TerrainCollider>();
            return col != null && col.Raycast(new Ray(new Vector3(p.x, baseY + sizeY + 20f, p.z), Vector3.down), out var h, sizeY + 60f) ? h.point.y : float.NaN;
        }
        /// <summary>(tests) every piece of it to be redrawn, as if dug; how many that is.</summary>
        public int TestDirtyAll() { hardMarkAt = Time.unscaledTime; for (int j = 0; j < chunksZ; j++) for (int i = 0; i < chunksX; i++) { chunkDirty[j, i] = true; chunkSoft[j, i] = false; } return chunksX * chunksZ; }
        bool AnyDueChunk(float now, Vector3 eye)
        {
            for (int j = 0; j < chunksZ; j++) for (int i = 0; i < chunksX; i++)
            {
                if (!chunkDirty[j, i]) continue;
                if (!chunkSoft[j, i]) { if (now - chunkBuiltAt[j, i] >= HardRedraw) return true; continue; }
                float cx = origin.x + (i + 0.5f) * chunkCells * cell - eye.x, cz = origin.z + (j + 0.5f) * chunkCells * cell - eye.z;
                if (now - chunkBuiltAt[j, i] >= SoftWait(cx * cx + cz * cz)) return true;
            }
            return false;
        }

        /// <summary>How long a piece changed only by settling waits between redraws, `dd` m² from the eye: a few times a second close
        /// up, once a second across the yard, every few seconds far off.</summary>
        static float SoftWait(float dd) => NearSoftFast && dd < NearSoftM * NearSoftM ? HardRedraw : dd < 24f * 24f ? SoftRedraw * (NearSoftFast ? 0.5f : 1f) : dd < 60f * 60f ? SoftRedraw * 3.3f : SoftRedraw * 8f;
        // (Dec 8 2026, "fix the ground not updating immediately when digging") dirt settling or landing near you (a bucket's spill, clods coming to
        // rest, a wall slumping into the cut) was drawn a third of a second late even right beside you: within 14 m it's drawn as fast as dug
        // ground, out to 24 m twice as often as before
        /// <summary>(tests) false: settling near you is drawn at most 3 times a second (the way before).</summary>
        public static bool NearSoftFast = System.Environment.GetEnvironmentVariable("OLD_SOFT_REDRAW") != "1";
        public const float NearSoftM = 14f;
        /// <summary>(tests) the drawn piece of ground under `p` is waiting to be redrawn, for any reason (settling too); how long since it changed (s).</summary>
        public bool TestPieceWaitingAny(Vector3 p, out float since)
        {
            int ci = Mathf.Clamp(Mathf.FloorToInt((p.x - origin.x) / cell) / chunkCells, 0, chunksX - 1), cj = Mathf.Clamp(Mathf.FloorToInt((p.z - origin.z) / cell) / chunkCells, 0, chunksZ - 1);
            if (!chunkDirty[cj, ci]) { since = 0f; return false; }
            since = Time.unscaledTime - chunkBuiltAt[cj, ci]; return true;
        }

        // (Dec 2026, "it feels so bad when im digging and its lagging") what's changed for the physics, piece by piece: it was one box
        // round everything changed since the last frame, so a dozer's heap and some slumping across the ground from it were one box of
        // 380 000 squares redone (15 ms, and 1.5 MB of garbage) for a few hundred changed. Now each run of changed pieces along a row is
        // its own box, made in a kept buffer
        int[,] cbx0, cbz0, cbx1, cbz1;
        // (Dec 2026, "I need more frames") a piece changed only by settling or the creek's washing has its physics heights redone eight
        // times a second, and no more than 24 000 points of them a frame between all the dig grounds: beside a creek every water step
        // redid 70 000 points at once (3 ms). One dug, dumped on or pushed is still redone that frame
        bool[,] cbHard; float[,] cbAt;
        static int softColFrame = -1, softColPts;
        /// <summary>(tests) false: every changed piece's physics heights are redone that frame (the way before).</summary>
        public static bool SoftHeights = true;
        /// <summary>(tests) false: the nearest changed piece is always redrawn first however long another has waited (the way before).</summary>
        public static bool AgedRedraw = System.Environment.GetEnvironmentVariable("AGEDREDRAW") != "0";
        /// <summary>(tests) false: settling near you waits its turn for the physics too (the way before). NearHeightsM: how near (m, to a piece's middle).</summary>
        public static bool NearHeights = System.Environment.GetEnvironmentVariable("NEARHEIGHTS") != "0"; public static float NearHeightsM = 24f;
        static readonly System.Collections.Generic.Dictionary<long, float[,]> colBuf = new();

        void ColMark(int x, int z)
        {
            if (cbx0 == null || cbx0.GetLength(0) != chunksZ || cbx0.GetLength(1) != chunksX)
            {
                cbx0 = new int[chunksZ, chunksX]; cbz0 = new int[chunksZ, chunksX]; cbx1 = new int[chunksZ, chunksX]; cbz1 = new int[chunksZ, chunksX];
                cbHard = new bool[chunksZ, chunksX]; cbAt = new float[chunksZ, chunksX];
                for (int j = 0; j < chunksZ; j++) for (int i = 0; i < chunksX; i++) { cbx0[j, i] = cbz0[j, i] = int.MaxValue; cbx1[j, i] = cbz1[j, i] = -1; }
            }
            int ci = Mathf.Clamp(x / chunkCells, 0, chunksX - 1), cj = Mathf.Clamp(z / chunkCells, 0, chunksZ - 1);
            if (x < cbx0[cj, ci]) cbx0[cj, ci] = x; if (x > cbx1[cj, ci]) cbx1[cj, ci] = x;
            if (z < cbz0[cj, ci]) cbz0[cj, ci] = z; if (z > cbz1[cj, ci]) cbz1[cj, ci] = z;
            if (!softMark) cbHard[cj, ci] = true;
        }

        void ColUpload(int x0, int z0, int x1, int z1)
        {
            using var _cu = pmCol.Auto();
            int w = x1 - x0 + 1, h = z1 - z0 + 1;
            if (w <= 0 || h <= 0) return;
            long key = ((long)h << 20) | (long)w;
            if (!colBuf.TryGetValue(key, out var sub)) { if (colBuf.Count > 200) colBuf.Clear(); colBuf[key] = sub = new float[h, w]; ColBuffersMade++; }
            for (int z = 0; z < h; z++)
                for (int x = 0; x < w; x++)
                    sub[z, x] = Mathf.Clamp01((Surf(x0 + x, z0 + z) - baseY) / sizeY);
            long c0 = System.Diagnostics.Stopwatch.GetTimestamp();
            // (without redoing the hidden terrain's own drawing levels, which cost ~12 ms a time on the fine ground
            // however little changed: the physics collider is still updated straight away)
            data.SetHeightsDelayLOD(x0, z0, sub);
            ColliderMs += (System.Diagnostics.Stopwatch.GetTimestamp() - c0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            ColliderSamples += w * h; ColliderCalls++;
        }

        /// <summary>(tests) false: the physics redone in one box round everything changed (the old way).</summary>
        public static bool ColliderPieces = true;
        /// <summary>(tests) false: a box round each run of changed pieces, any size (the way before).</summary>
        public static bool ColliderKept = true;
        /// <summary>(tests) height buffers made for the physics so far.</summary>
        public static int ColBuffersMade;

        public void Flush(int maxChunks, float maxMs)
        {
            if (dx1 >= dx0)
            {
                bool colWaiting = false;
                if (!ColliderPieces || cbx0 == null) ColUpload(dx0, dz0, dx1, dz1);
                else if (ColliderKept)
                {
                    // (Dec 2026) each changed piece's own box, its sides rounded up to 16 squares: the buffers are then a few sizes, kept,
                    // where a box round each run of pieces was a new size nearly every frame (200-300 KB of garbage a frame)
                    bool allNow = maxMs >= float.MaxValue || !SoftHeights || !Application.isPlaying; float nowC = Time.unscaledTime;
                    // (Dec 7 2026, "the dozers still get stuck on nothing") a heap slumping beside the machine you're in had its physics
                    // heights waiting their turn: the ground it drove on stood up to 1.5 m off the dirt for a third of a second, an unseen
                    // bump. Close to you (your camera: in a machine, its cab) they're redone that frame like dug ground
                    Vector3 colEye = NearHeights ? Eye() : new Vector3(1e9f, 0f, 1e9f);
                    if (Time.frameCount != softColFrame) { softColFrame = Time.frameCount; softColPts = 0; }
                    for (int j = 0; j < chunksZ; j++)
                        for (int i = 0; i < chunksX; i++)
                        {
                            if (cbx1[j, i] < cbx0[j, i]) continue;
                            int w = Mathf.Min(res, ((cbx1[j, i] - cbx0[j, i]) / 16 + 1) * 16), h = Mathf.Min(res, ((cbz1[j, i] - cbz0[j, i]) / 16 + 1) * 16);
                            float pcx = origin.x + (i + 0.5f) * chunkCells * cell - colEye.x, pcz = origin.z + (j + 0.5f) * chunkCells * cell - colEye.z;
                            if (!allNow && !cbHard[j, i] && pcx * pcx + pcz * pcz > NearHeightsM * NearHeightsM)
                            {
                                if (nowC - cbAt[j, i] < 0.12f || softColPts > 24000) { colWaiting = true; continue; }
                                // (Dec 11 2026) nothing near enough to drive or roll on it: the physics heights wait (up to 3 s) until something is
                                float pwx = origin.x + (i + 0.5f) * chunkCells * cell, pwz = origin.z + (j + 0.5f) * chunkCells * cell;
                                if (NearOnly && nowC - cbAt[j, i] < 3f && !NearAgent(new Rect(pwx - 12f, pwz - 12f, 24f, 24f), 30f)) { colWaiting = true; FarColSkips++; continue; }
                                softColPts += w * h;
                            }
                            int x0 = Mathf.Min(cbx0[j, i], res - w), z0 = Mathf.Min(cbz0[j, i], res - h);
                            ColUpload(x0, z0, x0 + w - 1, z0 + h - 1);
                            cbx0[j, i] = cbz0[j, i] = int.MaxValue; cbx1[j, i] = cbz1[j, i] = -1; cbHard[j, i] = false; cbAt[j, i] = nowC;
                        }
                }
                else
                    for (int j = 0; j < chunksZ; j++)
                    {
                        int rx0 = int.MaxValue, rz0 = int.MaxValue, rx1 = -1, rz1 = -1;
                        for (int i = 0; i <= chunksX; i++)
                        {
                            bool dirty = i < chunksX && cbx1[j, i] >= cbx0[j, i];
                            if (dirty)
                            {
                                rx0 = Mathf.Min(rx0, cbx0[j, i]); rx1 = Mathf.Max(rx1, cbx1[j, i]); rz0 = Mathf.Min(rz0, cbz0[j, i]); rz1 = Mathf.Max(rz1, cbz1[j, i]);
                                continue;
                            }
                            if (rx1 >= rx0) ColUpload(rx0, rz0, rx1, rz1);
                            rx0 = rz0 = int.MaxValue; rx1 = rz1 = -1;
                        }
                    }
                if (colWaiting) { dx0 = dz0 = 0; dx1 = dz1 = 0; } // (some are waiting their turn: looked at again the next frame)
                else
                {
                    if (cbx0 != null) for (int j = 0; j < chunksZ; j++) for (int i = 0; i < chunksX; i++) { cbx0[j, i] = cbz0[j, i] = int.MaxValue; cbx1[j, i] = cbz1[j, i] = -1; cbHard[j, i] = false; }
                    dx0 = dz0 = int.MaxValue; dx1 = dz1 = -1;
                }
            }
            int built = 0;
            if (maxMs >= float.MaxValue)
            {
                for (int j = 0; j < chunksZ && built < maxChunks; j++)
                    for (int i = 0; i < chunksX && built < maxChunks; i++)
                        if (chunkDirty[j, i]) { RebuildChunk(i, j); built++; }
                if (chunkDecorStale != null)
                    for (int j = 0; j < chunksZ; j++) for (int i = 0; i < chunksX; i++) if (chunkDecorStale[j, i]) RebuildDecor(i, j);
                return;
            }
            // nearest the camera first, and stop when the time's up (at least 2 a frame, so nothing waits forever)
            // (the camera you're looking through: in a machine that's its own camera, not the player's)
            // (Nov 29 2026, "my frames dip to like 20 when digging") the time's shared by all the dig grounds: the landscape's are pieces of
            // their own, and where the digging is on the corner of several each redrew its two or three, 5 to 7 pieces a frame at 2.5 ms each.
            // One that got none (the others had used the time) has its turn the next frame
            if (Time.frameCount != frameOf)
            {
                frameOf = Time.frameCount; frameMs = 0; frameBuilt = 0;
                // (Dec 4 2026, "no stuttering or jitter": driving, a step of new dig ground (3-5 ms) and 5-7 ms of pieces redrawn finer
                // landed in the same frames, 20-25 ms) a frame that made new ground has that counted against the redrawing's time
                if (ShareWithNewGround && NewGroundFrame == Time.frameCount && NewGroundMs > 1.5) { frameMs = NewGroundMs; frameBuilt = 1; }
            }
            Vector3 eye = Eye();
            float now = Time.unscaledTime;
            flushWatch.Restart();
            // (Dec 2026) one ground a frame has a turn it was owed (the one that's waited longest), not every one of them
            if (Time.frameCount != candFrame) { candFrame = Time.frameCount; candNow = candNext; candNext = null; candNextSince = int.MaxValue; }
            if (flushOwed && owedSince < candNextSince) { candNextSince = owedSince; candNext = this; }
            bool owedTurn = flushOwed && (!TightFlush || candNow == this || (candNow == null && owedFrame != Time.frameCount));
            if (owedTurn) { owedFrame = Time.frameCount; flushOwed = false; }
            int least = TightFlush ? 1 : 2;
            float lodMs = maxMs;
            if (Quiet) maxMs = Mathf.Min(maxMs, 1f); // (only settling and the water's work to draw: a small share)
            pieceStop = SharedFlush && TightFlush ? System.Diagnostics.Stopwatch.GetTimestamp() + (long)(Mathf.Max(0.3f, maxMs - (float)frameMs) * System.Diagnostics.Stopwatch.Frequency / 1000.0) : long.MaxValue;
            while (built < maxChunks)
            {
                if (SharedFlush && !owedTurn && frameBuilt + built >= least && frameMs + flushWatch.Elapsed.TotalMilliseconds > maxMs)
                {
                    bool owe = AnyDueChunk(now, eye);
                    if (owe && !flushOwed) owedSince = Time.frameCount;
                    flushOwed = owe; break;
                }
                int bi = -1, bj = -1; float bd = float.MaxValue;
                for (int j = 0; j < chunksZ; j++)
                    for (int i = 0; i < chunksX; i++)
                    {
                        if (!chunkDirty[j, i]) continue;
                        float cx = origin.x + (i + 0.5f) * chunkCells * cell - eye.x, cz = origin.z + (j + 0.5f) * chunkCells * cell - eye.z;
                        float dd = cx * cx + cz * cz;
                        if (now - chunkBuiltAt[j, i] < (chunkSoft[j, i] ? SoftWait(dd) : HardRedraw)) continue; // (settling only: it waits its turn)
                        // (Dec 7 2026, "the spikes and terrian not updating even in single player") nearest first, but one that's waited comes
                        // forward: pushing with a dozer, the piece under you changes every frame and below about 33 frames a second it was due
                        // again every frame, so it was the one redrawn every frame and the piece beside it, changed too, waited 3 s and more:
                        // dirt standing up as a step or a spike where the two met
                        if (AgedRedraw && !chunkSoft[j, i]) { float wq = (now - chunkBuiltAt[j, i]) / 0.15f; dd /= 1f + wq * wq; }
                        if (dd < bd) { bd = dd; bi = i; bj = j; }
                    }
                if (bi < 0) break;
                RebuildChunk(bi, bj, eye); built++;
                if (built >= least && flushWatch.Elapsed.TotalMilliseconds > maxMs) break;
                owedTurn = false;
            }
            // then one piece the camera got nearer to (or further from), nearest first (two if the frame is quiet)
            frameMs += flushWatch.Elapsed.TotalMilliseconds; frameBuilt += built;
            // (Nov 29 2026, "check the log": driving, every piece of the landscape's dig ground redrew one or two of its bits finer or coarser
            // each frame, outside the shared time: 35 ms frames. They share it now; past it, only a bit close to you (under 25 m) is redrawn)
            maxMs = lodMs;
            bool spent = SharedFlush && frameBuilt > 0 && frameMs > maxMs;
            pieceStop = long.MaxValue;
            if (chunkLodStale == null) return;
            int lodBuilt = 0, lodMax = built == 0 ? 2 : 1;
            flushWatch.Restart();
            while (lodBuilt < lodMax)
            {
                int bi = -1, bj = -1; float bd = float.MaxValue;
                for (int j = 0; j < chunksZ; j++)
                    for (int i = 0; i < chunksX; i++)
                    {
                        if (!chunkLodStale[j, i]) continue;
                        float cx = origin.x + (i + 0.5f) * chunkCells * cell - eye.x, cz = origin.z + (j + 0.5f) * chunkCells * cell - eye.z;
                        float dd = cx * cx + cz * cz;
                        if (dd < bd) { bd = dd; bi = i; bj = j; }
                    }
                if (bi < 0) break;
                bool over = spent || SharedFlush && frameMs + flushWatch.Elapsed.TotalMilliseconds > maxMs && frameBuilt + lodBuilt > 0;
                // (Dec 4 2026: with the frame's time gone only one right by you, under 8 m: two pieces in a frame were 6-7 ms)
                if (over && bd > (ShareWithNewGround ? 8f * 8f : 25f * 25f)) break;
                // (and past the time, one close piece a frame between all the grounds)
                if (over && TightFlush) { if (lodNearFrame == Time.frameCount) break; lodNearFrame = Time.frameCount; }
                RebuildChunk(bi, bj, eye); lodBuilt++;
            }
            frameMs += flushWatch.Elapsed.TotalMilliseconds; frameBuilt += lodBuilt;
        }

        /// <summary>Let all the dirt settle and redraw everything right now (used by the automated test).</summary>
        public void SettleNow()
        {
            for (int n = 0; n < 400; n++)
            {
                DirtGrains.FastForward();
                Relax(slumpBudget);
                ProcessCrumbles(true);
                if (!Settling && crumbles.Count == 0 && DirtGrains.Live == 0) break;
            }
            Flush(int.MaxValue);
        }

        int Category(int x, int z, out int score)
        {
            if (loose[z, x] > 0.04f)
            {
                score = 3;
                float lv = loose[z, x] * cellArea;
                if (looseClay[z, x] > lv * 0.45f) return ClayCat;
                if (looseSand[z, x] > lv * 0.5f) return SandCat;
                if (looseGravel[z, x] > lv * 0.45f) return GravelCat;
                return (((x / detail) * 7 + (z / detail) * 13) & 3) == 0 ? LooseB : LooseA;
            }
            float cut = orig[z, x] - native[z, x];
            if (cut > 0.03f) // (a few cm shaved off, by a grader: the grass is gone, it's dirt)
            {
                score = 2;
                if (native[z, x] <= Floor(x, z) + 0.05f && InClaim(origin.x + x * cell, origin.z + z * cell)) return Bedrock;
                if (rocky != null && rocky[z, x] && cut < 0.6f) return Bedrock; // (broken into, a rock face is still rock)
                if (Stony(x, z) && cut < 0.7f) return GravelCat;
                if (cut < overburdenDepth) return Topsoil;
                switch (LayerAt(origin.x + x * cell, origin.z + z * cell, cut - 0.05f).kind)
                {
                    case SoilKind.Clay: return ClayCat;
                    case SoilKind.Sand: return SandCat;
                    case SoilKind.PayGravel: return Paydirt;
                    case SoilKind.Gravel: return GravelCat;
                    default: return Topsoil;
                }
            }
            if (trampled[z, x] || loose[z, x] > 0.005f) { score = 1; return LooseB; }
            score = 0;
            int gx = x / detail, gz = z / detail;
            if (bed != null && bed[z, x]) return Mathf.PerlinNoise(gx * 0.6f + 5.3f, gz * 0.6f + 1.7f) > 0.62f ? Bedrock : GravelCat; // (a stony river bed)
            if (rocky != null && rocky[z, x]) return surfaceMaterials.Length > RockFace && surfaceMaterials[RockFace] != null ? RockFace : Bedrock; // (a rock face, as the hills draw it)
            float n = Mathf.PerlinNoise(gx * 0.09f + 3.1f, gz * 0.09f + 7.7f) + (((gx * 31 + gz * 17) % 5) - 2) * 0.06f;
            return n > 0.55f ? GrassB : GrassA;
        }

        // (Dec 2026, "I need more frames") the facets go into kept arrays, not lists: 50 000 corners a frame, each added to three lists
        // (Dec 11 2026) each thread its own: a big piece is drawn in bands on several cores at once (see BuildPiece)
        [System.ThreadStatic] static Vector3[] vA, nA; [System.ThreadStatic] static int vN;
        [System.ThreadStatic] static int[][] tA; [System.ThreadStatic] static int[] tN;
        [System.ThreadStatic] static int[] catBuf, scoreBuf;
        [System.ThreadStatic] static Vector3[] vBuf;
        [System.ThreadStatic] static List<Vector3> clipA, clipB;
        static void EnsureBufs()
        {
            if (vA != null) return;
            vA = new Vector3[8192]; nA = new Vector3[8192]; tA = new int[12][]; tN = new int[12];
            catBuf = new int[0]; scoreBuf = new int[0]; vBuf = new Vector3[0]; clipA = new List<Vector3>(8); clipB = new List<Vector3>(8);
        }
        int[,] chunkLod;
        bool[,] chunkLodStale; // only wants drawing finer or coarser (nothing changed): done with spare time
        float lodTimer;

        /// <summary>Where the camera is (far off when there's none yet: everything starts coarse and fills in).</summary>
        Vector3 Eye()
        {
            var cam = TuftRenderer.ActiveCamera();
            return cam != null ? cam.transform.position : origin + new Vector3(-1e5f, 0f, -1e5f);
        }

        /// <summary>
        /// How fine a piece of ground is drawn: every square close up, every 2nd further off, every 4th far away
        /// (the map's own squares are kept to the middle distance, so the hills look just as they did).
        /// </summary>
        int WantedStep(int ci, int cj, Vector3 eye)
        {
            if (detail <= 1) return 1;
            float half = chunkCells * cell * 0.5f;
            float cx = origin.x + ci * chunkCells * cell + half - eye.x, cz = origin.z + cj * chunkCells * cell + half - eye.z;
            float dist = Mathf.Max(0f, Mathf.Sqrt(cx * cx + cz * cz) - half * 1.41f);
            // (12.5 cm squares: every one close up, then every 2nd (25 cm), the map's own 50 cm, then 1 m far off)
            int st = detail >= 4
                ? (dist < 10f ? 1 : dist < 35f ? detail / 2 : dist < 90f ? detail : detail * 2)
                : (dist < 45f ? 1 : dist < 120f ? detail : detail * 2);
            return Mathf.Min(st, chunkCells);
        }

        /// <summary>Pieces that should be drawn finer or coarser now that the camera moved get redrawn.</summary>
        void UpdateLods()
        {
            if (detail <= 1 || chunkLod == null) return;
            if ((lodTimer -= Time.unscaledDeltaTime) > 0f) return;
            lodTimer = 0.2f;
            Vector3 eye = Eye();
            for (int j = 0; j < chunksZ; j++)
                for (int i = 0; i < chunksX; i++)
                    chunkLodStale[j, i] = WantedStep(i, j, eye) != chunkLod[j, i];
        }

        void RebuildChunk(int ci, int cj) => RebuildChunk(ci, cj, Eye());

        /// <summary>(tests) false: every ground piece casts shadows, however flat (the old way). True: one more than `FlatShadowNear` m
        /// off with no slope in it steeper than the sun is high doesn't.</summary>
        public static bool FlatNoShadow = true;
        public static float FlatShadowNear = 45f;
        static Light sunLight; static int sunFrame = -1; static float sunElev;
        /// <summary>How high the sun is, degrees (0 with none: then everything casts).</summary>
        static float SunElevation()
        {
            if (sunFrame == Time.frameCount) return sunElev;
            sunFrame = Time.frameCount;
            if (sunLight == null || !sunLight.isActiveAndEnabled) sunLight = RenderSettings.sun;
            sunElev = sunLight != null && sunLight.isActiveAndEnabled ? Mathf.Asin(Mathf.Clamp(-sunLight.transform.forward.y, -1f, 1f)) * Mathf.Rad2Deg : 0f;
            return sunElev;
        }
        readonly Dictionary<Mesh, float> pieceRise = new();
        float flatCheckAt;

        void FlatShadow(MeshRenderer mr, float rise, Vector3 eye)
        {
            var want = !FlatNoShadow || rise > SunElevation() - 5f || mr.bounds.SqrDistance(eye) < FlatShadowNear * FlatShadowNear ? ShadowCastingMode.On : ShadowCastingMode.Off;
            if (mr.shadowCastingMode != want) mr.shadowCastingMode = want;
        }

        /// <summary>Twice a second: the flat pieces you've come near cast shadows again, the ones you've left stop.</summary>
        void FlatShadowsTick()
        {
            if (Time.unscaledTime < flatCheckAt || pieceRise.Count == 0) return;
            flatCheckAt = Time.unscaledTime + 0.45f + Random.value * 0.1f;
            Vector3 eye = Eye();
            foreach (var kv in pieceRise) if (pieceRenderer.TryGetValue(kv.Key, out var mr) && mr != null) FlatShadow(mr, kv.Value, eye);
        }

        /// <summary>For the frame-time experiments: every ground piece casts shadows (true) or none do.</summary>
        public static void TestShadows(bool on)
        {
            foreach (var s in All)
                if (s != null)
                    foreach (var mr in s.GetComponentsInChildren<MeshRenderer>(true))
                        mr.shadowCastingMode = on ? ShadowCastingMode.On : ShadowCastingMode.Off;
        }

        /// <summary>Time spent redrawing ground pieces (for the frame-rate readout).</summary>
        public static double RebuildMs, RelaxMs, PushMs; public static int Rebuilds;
        /// <summary>For the tests: the ground piece redrawn last, and where the slumping last moved dirt.</summary>
        public static (DigSite site, int ci, int cj) LastRebuild; public static Vector3 LastMovePos; public static DigSite LastMoveSite;
        static readonly System.Diagnostics.Stopwatch statWatch = new();

        static readonly Unity.Profiling.ProfilerMarker pmRebuild = new("DigSite.RebuildChunk"), pmCol = new("DigSite.ColUpload");
        void RebuildChunk(int ci, int cj, Vector3 eye)
        {
            using var _rb = pmRebuild.Auto();
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            try { RebuildChunkCore(ci, cj, eye); ChunkBuilt(ci, cj); }
            finally { RebuildMs += (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency; Rebuilds++; MyRebuilds++; LastRebuild = (this, ci, cj); }
        }

        // close up, a piece of fine ground is drawn as four quarters, so digging in one redraws only that quarter
        GameObject[,] chunkGo;
        Mesh[,][] quarterMesh;
        byte[,] quarterDirty;
        bool UseQuarters => detail >= 4 && chunkCells >= 32;

        Mesh Quarter(int ci, int cj, int q)
        {
            quarterMesh ??= new Mesh[chunksZ, chunksX][];
            var qs = quarterMesh[cj, ci] ??= new Mesh[4];
            if (qs[q] != null) return qs[q];
            var go = new GameObject($"Quarter {q}");
            go.transform.SetParent(chunkGo[cj, ci].transform, false);
            go.layer = gameObject.layer;
            var mesh = new Mesh { name = $"{chunkGo[cj, ci].name} q{q}" };
            mesh.MarkDynamic();
            mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = surfaceMaterials;
            mr.shadowCastingMode = ShadowCastingMode.On;
            pieceRenderer[mesh] = mr;
            return qs[q] = mesh;
        }

        void RebuildChunkCore(int ci, int cj, Vector3 eye)
        {
            bool changed = chunkDirty[cj, ci] || chunkLod == null || chunkLod[cj, ci] == 0; // (not just drawn finer/coarser)
            chunkDirty[cj, ci] = false; chunkSoft[cj, ci] = false; chunkBuiltAt[cj, ci] = Time.unscaledTime;
            chunkLod ??= new int[chunksZ, chunksX];
            chunkLodStale ??= new bool[chunksZ, chunksX];
            chunkLodStale[cj, ci] = false;
            if (UseQuarters) quarterDirty ??= new byte[chunksZ, chunksX];
            int was = chunkLod[cj, ci];
            int st = WantedStep(ci, cj, eye);
            chunkLod[cj, ci] = st;
            int xa = ci * chunkCells, xb = Mathf.Min(xa + chunkCells, res - 1);
            int za = cj * chunkCells, zb = Mathf.Min(za + chunkCells, res - 1);
            float minY, maxY;
            long tm;
            if (UseQuarters && st == 1 && Application.isPlaying)
            {
                // only the quarters whose ground changed (all four when it just came close)
                int mask = was == 1 ? quarterDirty[cj, ci] : 0xF;
                if (mask == 0) mask = 0xF;
                quarterDirty[cj, ci] = 0;
                int hx = xa + chunkCells / 2, hz = za + chunkCells / 2;
                minY = chunkBounds[cj, ci].size.y > 0f && was == 1 ? chunkBounds[cj, ci].min.y - origin.y + 1.5f : float.MaxValue;
                maxY = chunkBounds[cj, ci].size.y > 0f && was == 1 ? chunkBounds[cj, ci].max.y - origin.y - 1.5f : float.MinValue;
                tm = System.Diagnostics.Stopwatch.GetTimestamp();
                for (int q = 0; q < 4; q++)
                {
                    if ((mask & (1 << q)) == 0) continue;
                    int qa = (q & 1) == 0 ? xa : Mathf.Min(hx, xb), qb = (q & 1) == 0 ? Mathf.Min(hx, xb) : xb;
                    int ra = (q & 2) == 0 ? za : Mathf.Min(hz, zb), rb = (q & 2) == 0 ? Mathf.Min(hz, zb) : zb;
                    var qm = Quarter(ci, cj, q);
                    if (qb <= qa || rb <= ra) { EmptyPiece(qm); continue; }
                    BuildPiece(qm, qa, qb, ra, rb, 1, out float lo, out float hi);
                    minY = Mathf.Min(minY, lo); maxY = Mathf.Max(maxY, hi);
                    // (out of time: its other changed quarters the next frame; each is a quarter of the work)
                    mask &= ~(1 << q);
                    if (was == 1 && mask != 0 && System.Diagnostics.Stopwatch.GetTimestamp() > pieceStop)
                    {
                        quarterDirty[cj, ci] |= (byte)mask; chunkDirty[cj, ci] = true; chunkBuiltAt[cj, ci] -= HardRedraw; QuartersPutOff++;
                        break;
                    }
                }
                if (was != 1) EmptyPiece(chunkMesh[cj, ci]);
            }
            else
            {
                BuildPiece(chunkMesh[cj, ci], xa, xb, za, zb, st, out minY, out maxY);
                tm = System.Diagnostics.Stopwatch.GetTimestamp();
                if (was == 1 && quarterMesh != null && quarterMesh[cj, ci] != null)
                    foreach (var qm in quarterMesh[cj, ci]) if (qm != null) EmptyPiece(qm);
                if (quarterDirty != null) quarterDirty[cj, ci] = 0;
            }
            chunkBounds[cj, ci] = new Bounds(
                origin + new Vector3((xa + xb) * 0.5f * cell, (minY + maxY) * 0.5f, (za + zb) * 0.5f * cell),
                new Vector3((xb - xa) * cell + 1f, maxY - minY + 3f, (zb - za) * cell + 1f));
            long tt = System.Diagnostics.Stopwatch.GetTimestamp();
            // grass and the clods on loose dirt: at most every 0.15 s while a piece keeps changing (a blade at work)
            chunkDecorAt ??= new float[chunksZ, chunksX];
            chunkDecorStale ??= new bool[chunksZ, chunksX];
            float now = Time.realtimeSinceStartup;
            if (!changed) { }
            else if (!Application.isPlaying || now - chunkDecorAt[cj, ci] > 0.15f) RebuildDecor(ci, cj);
            else chunkDecorStale[cj, ci] = true;
            long te = System.Diagnostics.Stopwatch.GetTimestamp();
            double fq = 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            DecorMs += (te - tt) * fq;
        }

        /// <summary>The points of rows `p0`..`p1` of a piece and the facets between them (with its skirts), into this thread's buffers.</summary>
        void BuildBand(int xa, int xb, int za, int zb, int st, int nxp, int nzp, int p0, int p1, bool anyHidden, bool e0, bool e1, bool e2, bool e3, out float minY, out float maxY, out float maxD)
        {
            vN = 0;
            for (int k = 0; k < tN.Length; k++) tN[k] = 0;
            int np = nxp * nzp;
            if (vBuf.Length < np) { vBuf = new Vector3[np]; catBuf = new int[np]; scoreBuf = new int[np]; }
            minY = float.MaxValue; maxY = float.MinValue;
            int half = st / 2;
            for (int pz = p0; pz <= p1; pz++)
                for (int px = 0; px < nxp; px++)
                {
                    int x = Mathf.Min(xa + px * st, xb), z = Mathf.Min(za + pz * st, zb);
                    int k = pz * nxp + px;
                    var v = V(x, z);
                    catBuf[k] = Category(x, z, out scoreBuf[k]);
                    // dug and dumped dirt is lumpy, not glassy-smooth: a few cm up or down at each point (only how it's
                    // drawn: what you drive on and dig is unchanged), so every small facet catches the light its own way
                    // (ground that is actually smooth, a graded road or a trimmed floor, keeps its finish)
                    if (scoreBuf[k] > 0) v.y += Rough(x, z) * (scoreBuf[k] == 3 ? 0.05f : scoreBuf[k] == 2 ? 0.035f : 0.015f) * Lumpy(x, z);
                    vBuf[k] = v;
                    if (v.y < minY) minY = v.y;
                    if (v.y > maxY) maxY = v.y;
                    // a coarse piece still shows dug or dumped ground in the squares it skips
                    if (half > 0 && scoreBuf[k] == 0)
                        for (int dz = -half; dz <= half; dz += half)
                            for (int dx = -half; dx <= half; dx += half)
                            {
                                if (dx == 0 && dz == 0) continue;
                                int qx = Mathf.Clamp(x + dx, 0, res - 1), qz = Mathf.Clamp(z + dz, 0, res - 1);
                                int c2 = Category(qx, qz, out int s2);
                                if (s2 > scoreBuf[k]) { scoreBuf[k] = s2; catBuf[k] = c2; }
                            }
                }
            maxD = 0f; // (the most a square's corners differ in height across it: how steep it gets)
            for (int pz = p0; pz < p1; pz++)
                for (int px = 0; px < nxp - 1; px++)
                {
                    int ka = pz * nxp + px, kb = ka + 1, kc = ka + nxp, kd = kc + 1;
                    if (anyHidden)
                    {
                        int sx = xa + px * st, sz = za + pz * st;
                        if (SqHidden(sx, sz, st)) continue;
                        if (sz - st >= 0 && SqHidden(sx, sz - st, st)) Skirt(ka, kb);
                        if (sz + st < res - 1 && SqHidden(sx, sz + st, st)) Skirt(kd, kc);
                        if (sx - st >= 0 && SqHidden(sx - st, sz, st)) Skirt(kc, ka);
                        if (sx + st < res - 1 && SqHidden(sx + st, sz, st)) Skirt(kb, kd);
                    }
                    // split each square along the diagonal whose corners are closest in height: a wall or the edge of a
                    // cut then runs along the facets instead of zig-zagging across them (no saw teeth)
                    float dAD = vBuf[ka].y - vBuf[kd].y, dBC = vBuf[kb].y - vBuf[kc].y;
                    if (dAD < 0f) dAD = -dAD; if (dBC < 0f) dBC = -dBC;
                    if (dAD > maxD) maxD = dAD; if (dBC > maxD) maxD = dBC;
                    float dd2 = dAD - dBC;
                    bool alongAD = dd2 > 0.02f || dd2 < -0.02f ? dAD < dBC : ((px + pz + (xa + za) / st) & 1) == 0;
                    if (alongAD) { TriK(ka, kc, kd); TriK(ka, kd, kb); }
                    else { TriK(ka, kc, kb); TriK(kb, kc, kd); }
                }
            // a coarse piece gets a short skirt round its edge, so no gap shows against a finer neighbour; and (Nov 28 2026, "fix the
            // gap between areas") every piece on the field's outer edge gets one there, so no crack shows where it meets the hills
            if (e0 && p0 == 0) for (int px = 0; px < nxp - 1; px++) if (!SqHidden(xa + px * st, za, st)) Skirt(px, px + 1);
            if (e1 && p1 == nzp - 1) for (int px = 0; px < nxp - 1; px++) if (!SqHidden(xa + px * st, za + (nzp - 2) * st, st)) Skirt((nzp - 1) * nxp + px + 1, (nzp - 1) * nxp + px);
            for (int pz = p0; pz < p1; pz++)
            {
                if (e2 && !SqHidden(xa, za + pz * st, st)) Skirt((pz + 1) * nxp, pz * nxp);
                if (e3 && !SqHidden(xa + (nxp - 2) * st, za + pz * st, st)) Skirt(pz * nxp + nxp - 1, (pz + 1) * nxp + nxp - 1);
            }
        }

        /// <summary>Draw the ground from square `xa`..`xb`, `za`..`zb`, every `st` squares, into `mesh`.</summary>
        /// <summary>(tests) false: a piece's facets are all worked out on the main thread, one row after another (PIECE_THREADS=0, the way before Dec 11 2026).</summary>
        public static bool ParallelPieces = System.Environment.GetEnvironmentVariable("PIECE_THREADS") != "0";
        /// <summary>(tests) pieces drawn in bands on several cores, and how many bands in all.</summary>
        public static long ParallelBuilt, ParallelBands;
        class BandOut { public Vector3[] v = new Vector3[0], n = new Vector3[0]; public int vn; public int[][] t = new int[12][]; public int[] tn = new int[12]; public float lo, hi, md; }
        static readonly BandOut[] bandOut = { new(), new(), new(), new(), new(), new(), new(), new() };
        void BuildPiece(Mesh mesh, int xa, int xb, int za, int zb, int st, out float minY, out float maxY)
        {
            EnsureBufs();
            // the points this piece uses, each looked at once (not once for every facet it's a corner of)
            int nxp = (xb - xa + st - 1) / st + 1, nzp = (zb - za + st - 1) / st + 1;
            int np = nxp * nzp;
            // (most pieces have nothing hidden under a building: looked at once, not five times a square)
            bool anyHidden = false;
            if (hidden != null)
            {
                int hx0 = Mathf.Max(0, xa - st), hx1 = Mathf.Min(res - 2, xb + st), hz0 = Mathf.Max(0, za - st), hz1 = Mathf.Min(res - 2, zb + st);
                for (int hz = hz0; hz <= hz1 && !anyHidden; hz++) for (int hx = hx0; hx <= hx1; hx++) if (hidden[hz, hx]) { anyHidden = true; break; }
            }
            bool e0 = st > 1 || za == 0 && !countryTile, e1 = st > 1 || zb >= res - 1 && !countryTile, e2 = st > 1 || xa == 0 && !countryTile, e3 = st > 1 || xb >= res - 1 && !countryTile;
            long tp0 = System.Diagnostics.Stopwatch.GetTimestamp();
            float maxD;
            // (Dec 11 2026, "the frames should stay at bare minimum 60fps") a big piece (a quarter of fine ground is 4,000 squares, 3 ms of
            // the frame on one core) is worked out in bands of rows at once on the other cores, each into its own buffers, then put together;
            // what it draws is exactly the same
            int bands = ParallelPieces && Application.isPlaying && np >= 2000 ? Mathf.Clamp((nzp - 1) / 10, 2, Mathf.Min(bandOut.Length, System.Environment.ProcessorCount)) : 1;
            if (bands > 1)
            {
                try
                {
                    System.Threading.Tasks.Parallel.For(0, bands, b =>
                    {
                        int p0 = b * (nzp - 1) / bands, p1 = (b + 1) * (nzp - 1) / bands;
                        EnsureBufs();
                        BuildBand(xa, xb, za, zb, st, nxp, nzp, p0, p1, anyHidden, e0, e1, e2, e3, out float lo, out float hi, out float md);
                        var o = bandOut[b];
                        if (o.v.Length < vN) { o.v = new Vector3[vN * 2]; o.n = new Vector3[vN * 2]; }
                        System.Array.Copy(vA, o.v, vN); System.Array.Copy(nA, o.n, vN); o.vn = vN;
                        for (int k = 0; k < tN.Length; k++)
                        {
                            o.tn[k] = tN[k];
                            if (tN[k] == 0) continue;
                            if (o.t[k] == null || o.t[k].Length < tN[k]) o.t[k] = new int[tN[k] * 2];
                            System.Array.Copy(tA[k], o.t[k], tN[k]);
                        }
                        o.lo = lo; o.hi = hi; o.md = md;
                    });
                }
                catch (System.Exception ex) { Debug.LogWarning("ground piece in bands: " + ex.Message); bands = 1; }
            }
            if (bands > 1)
            {
                ParallelBuilt++; ParallelBands += bands;
                vN = 0; for (int k = 0; k < tN.Length; k++) tN[k] = 0;
                minY = float.MaxValue; maxY = float.MinValue; maxD = 0f;
                for (int b = 0; b < bands; b++)
                {
                    var o = bandOut[b];
                    int off = vN;
                    if (vA.Length < off + o.vn) { int sz = Mathf.Max(vA.Length * 2, off + o.vn); System.Array.Resize(ref vA, sz); System.Array.Resize(ref nA, sz); }
                    System.Array.Copy(o.v, 0, vA, off, o.vn); System.Array.Copy(o.n, 0, nA, off, o.vn); vN = off + o.vn;
                    for (int k = 0; k < tN.Length; k++)
                    {
                        int c = o.tn[k]; if (c == 0) continue;
                        var t = tA[k]; int tn = tN[k];
                        if (t == null || tn + c > t.Length) { System.Array.Resize(ref tA[k], Mathf.Max(t == null ? 2048 : t.Length * 2, tn + c)); t = tA[k]; }
                        var src = o.t[k];
                        for (int q = 0; q < c; q++) t[tn + q] = src[q] + off;
                        tN[k] = tn + c;
                    }
                    if (o.lo < minY) minY = o.lo; if (o.hi > maxY) maxY = o.hi; if (o.md > maxD) maxD = o.md;
                }
            }
            else BuildBand(xa, xb, za, zb, st, nxp, nzp, 0, nzp - 1, anyHidden, e0, e1, e2, e3, out minY, out maxY, out maxD);
            if (e0 || e1 || e2 || e3) minY -= 2f;
            long tp1 = System.Diagnostics.Stopwatch.GetTimestamp(); PointsMs += (tp1 - tp0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency; PiecePoints += np;
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            PieceVerts += vN;
            mesh.Clear();
            mesh.SetVertices(vA, 0, vN);
            mesh.SetNormals(nA, 0, vN);
            // only the kinds of ground this piece has: each sub-mesh is a draw call (and another for its shadow) even
            // with nothing in it, and most pieces are all grass (2 of the 11)
            int mask = 0, used = 0;
            for (int k = 0; k < tN.Length; k++) if (tN[k] > 0) { mask |= 1 << k; used++; }
            if (used == 0) { mask = 1; used = 1; }
            mesh.subMeshCount = used;
            for (int k = 0, sm = 0; k < tN.Length; k++) if ((mask & (1 << k)) != 0) mesh.SetTriangles(tA[k] ?? (tA[k] = new int[3]), 0, tN[k], sm++, false);
            SetPieceMaterials(mesh, mask);
            // (Dec 8 2026, "i still drop to 20 fps when digging or dozing solo") a piece further off with no slope in it as steep as the sun is
            // high casts no shadow anything could show: the slopes facing away are dark from the light alone, and what stands on it casts
            // its own. Each was drawn again into the sun's shadow maps, a third of all the draws a frame. Near you, or with a bank, a pit's
            // wall or a heap's face steeper than the sun, it still does (with the sun low, all of them)
            if (pieceRenderer.TryGetValue(mesh, out var pmr) && pmr != null)
            {
                float steep = Mathf.Atan(maxD / Mathf.Max(1e-4f, st * cell * 1.4142f)) * Mathf.Rad2Deg;
                pieceRise[mesh] = steep; FlatShadow(pmr, steep, Eye());
            }
            var lb = new Bounds();
            lb.SetMinMax(new Vector3(xa * cell, minY, za * cell), new Vector3(xb * cell, maxY, zb * cell));
            mesh.bounds = lb;
            UploadMs += (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        }

        public static double UploadMs, DecorMs, ColliderMs; public static long ColliderSamples, ColliderCalls;
        /// <summary>(tests) a piece's redraw in parts: its points looked up, its facets made; how many of each; squares marked changed by the settling and by anything else.</summary>
        public static double PointsMs, TrisMs; public static long PiecePoints, PieceVerts, SoftMarks, HardMarks;

        // each ground piece's renderer, and which kinds of ground (materials) it's drawing now
        readonly Dictionary<Mesh, MeshRenderer> pieceRenderer = new();
        readonly Dictionary<Mesh, int> pieceMask = new();
        readonly Dictionary<int, Material[]> matsForMask = new();

        void SetPieceMaterials(Mesh mesh, int mask)
        {
            if (pieceMask.TryGetValue(mesh, out int was) && was == mask) return;
            pieceMask[mesh] = mask;
            if (!pieceRenderer.TryGetValue(mesh, out var mr) || mr == null) return;
            if (!matsForMask.TryGetValue(mask, out var mats))
            {
                var list = new List<Material>();
                for (int k = 0; k < surfaceMaterials.Length; k++) if ((mask & (1 << k)) != 0) list.Add(surfaceMaterials[k]);
                matsForMask[mask] = mats = list.ToArray();
            }
            mr.sharedMaterials = mats;
        }

        /// <summary>A ground piece with nothing in it (drawn finer or coarser by another piece now).</summary>
        void EmptyPiece(Mesh mesh)
        {
            mesh.Clear();
            mesh.subMeshCount = 1;
            SetPieceMaterials(mesh, 1);
        }
        float[,] chunkDecorAt;
        bool[,] chunkDecorStale;

        void RebuildDecor(int ci, int cj)
        {
            int xa = ci * chunkCells, xb = Mathf.Min(xa + chunkCells, res - 1);
            int za = cj * chunkCells, zb = Mathf.Min(za + chunkCells, res - 1);
            RebuildTufts(ci, cj, xa, xb, za, zb);
            RebuildClumps(ci, cj, xa, xb, za, zb);
            chunkDecorAt[cj, ci] = Time.realtimeSinceStartup;
            chunkDecorStale[cj, ci] = false;
        }

        /// <summary>Grass and clods held back while their piece was busy: put them right once it's had a moment.</summary>
        void CatchUpDecor()
        {
            if (chunkDecorStale == null) return;
            float now = Time.realtimeSinceStartup;
            int done = 0;
            for (int j = 0; j < chunksZ && done < 3; j++)
                for (int i = 0; i < chunksX && done < 3; i++)
                    if (chunkDecorStale[j, i] && now - chunkDecorAt[j, i] > 0.15f) { RebuildDecor(i, j); done++; }
        }

        void TriK(int a, int b, int c)
        {
            int sa = scoreBuf[a], sb = scoreBuf[b], sc = scoreBuf[c];
            int cat = sa >= sb && sa >= sc ? catBuf[a] : sb >= sc ? catBuf[b] : catBuf[c];
            if (sa >= 2 || sb >= 2 || sc >= 2)
            {
                float ya = vBuf[a].y, yb = vBuf[b].y, yc = vBuf[c].y;
                float lo = ya < yb ? (ya < yc ? ya : yc) : (yb < yc ? yb : yc), hi = ya > yb ? (ya > yc ? ya : yc) : (yb > yc ? yb : yc);
                if (hi - lo > LayerStep * 1.5f) { LayeredTri(vBuf[a], vBuf[b], vBuf[c], cat, lo, hi); return; }
            }
            // (the facet written straight from the points: this is done 50 000 times a frame while digging)
            int i = vN;
            if (i + 3 > vA.Length) { System.Array.Resize(ref vA, vA.Length * 2); System.Array.Resize(ref nA, nA.Length * 2); }
            Vector3 A = vBuf[a], B = vBuf[b], C = vBuf[c];
            vA[i] = A; vA[i + 1] = B; vA[i + 2] = C;
            float ux = B.x - A.x, uy = B.y - A.y, uz = B.z - A.z, wx = C.x - A.x, wy = C.y - A.y, wz = C.z - A.z;
            Vector3 n; n.x = uy * wz - uz * wy; n.y = uz * wx - ux * wz; n.z = ux * wy - uy * wx;
            float m = n.x * n.x + n.y * n.y + n.z * n.z;
            if (m > 1e-10f) { m = 1f / (float)System.Math.Sqrt(m); n.x *= m; n.y *= m; n.z *= m; } else n = default;
            nA[i] = n; nA[i + 1] = n; nA[i + 2] = n;
            vN = i + 3;
            var t = tA[cat]; int tn = tN[cat];
            if (t == null || tn + 3 > t.Length) { System.Array.Resize(ref tA[cat], t == null ? 2048 : t.Length * 2); t = tA[cat]; }
            t[tn] = i; t[tn + 1] = i + 1; t[tn + 2] = i + 2; tN[cat] = tn + 3;
        }

        const float LayerStep = 0.1f;

        /// <summary>
        /// A steep facet of dug ground (the side of a cut) drawn in the colours of the layers it cuts through: it is
        /// sliced along level lines shared by the whole field (every 10 cm of height, only where the layer changes),
        /// and each slice takes the colour of the ground at its own depth. Before, the whole facet took one corner's
        /// colour, so a facet from the topsoil down to the sand drew a long spike of topsoil into the sand, and the
        /// walls were jagged with teeth; now the layers run along the wall in level bands.
        /// </summary>
        void LayeredTri(Vector3 A, Vector3 B, Vector3 C, int cat, float lo, float hi)
        {
            Vector3 mid = (A + B + C) / 3f;
            int k0 = Mathf.FloorToInt(lo / LayerStep), k1 = Mathf.CeilToInt(hi / LayerStep);
            float runFrom = lo; int runCat = -1;
            for (int k = k0; k < k1; k++)
            {
                float y0 = Mathf.Max(lo, k * LayerStep), y1 = Mathf.Min(hi, (k + 1) * LayerStep);
                if (y1 <= y0) continue;
                int c = WallCat(new Vector3(mid.x, (y0 + y1) * 0.5f, mid.z), cat);
                if (runCat < 0) { runCat = c; runFrom = y0; continue; }
                if (c == runCat) continue;
                Slice(A, B, C, runFrom, y0, runCat);
                runCat = c; runFrom = y0;
            }
            if (runCat >= 0) Slice(A, B, C, runFrom, hi, runCat);
        }

        /// <summary>The part of triangle ABC between heights y0 and y1, drawn in `cat` (same winding).</summary>
        void Slice(Vector3 A, Vector3 B, Vector3 C, float y0, float y1, int cat)
        {
            clipA.Clear(); clipA.Add(A); clipA.Add(B); clipA.Add(C);
            ClipY(clipA, clipB, y0, true);
            ClipY(clipB, clipA, y1, false);
            for (int i = 1; i + 1 < clipA.Count; i++) Tri(clipA[0], clipA[i], clipA[i + 1], cat);
        }

        /// <summary>Keep the part of polygon `src` above (`above`) or below the level `y`, into `dst`.</summary>
        static void ClipY(List<Vector3> src, List<Vector3> dst, float y, bool above)
        {
            dst.Clear();
            int n = src.Count;
            for (int i = 0; i < n; i++)
            {
                Vector3 p = src[i], q = src[(i + 1) % n];
                bool pin = above ? p.y >= y : p.y <= y, qin = above ? q.y >= y : q.y <= y;
                if (pin) dst.Add(p);
                if (pin != qin) dst.Add(Vector3.Lerp(p, q, (y - p.y) / (q.y - p.y)));
            }
        }

        /// <summary>
        /// A ground square that's a tall wall (the side of a cut, 45 cm or more top to bottom): drawn as flat bands
        /// about 35 cm high instead of two long slivers, and, dug into the ground, each band coloured by the layer at
        /// its own depth, so a pit wall shows the topsoil, clay and sand in bands instead of streaks.
        /// Corners: a (x,z), b (x+1,z), c (x,z+1), d (x+1,z+1). False if it's not a wall (drawn the usual way).
        /// </summary>
        bool WallQuad(int ka, int kb, int kc, int kd)
        {
            Vector3 A = vBuf[ka], B = vBuf[kb], C = vBuf[kc], D = vBuf[kd];
            float lo = Mathf.Min(Mathf.Min(A.y, B.y), Mathf.Min(C.y, D.y)), hi = Mathf.Max(Mathf.Max(A.y, B.y), Mathf.Max(C.y, D.y));
            int best = Mathf.Max(Mathf.Max(scoreBuf[ka], scoreBuf[kb]), Mathf.Max(scoreBuf[kc], scoreBuf[kd]));
            if (hi - lo < 0.45f || best == 0) return false;
            int k = scoreBuf[ka] == best ? ka : scoreBuf[kb] == best ? kb : scoreBuf[kc] == best ? kc : kd;
            int cat = catBuf[k];
            int n = Mathf.Clamp(Mathf.CeilToInt((hi - lo) / 0.35f), 2, 16);
            // the wall falls across x (a-b, c-d differ) or across z (a-c, b-d differ): the bands run the other way
            bool acrossZ = Mathf.Abs(A.y - C.y) + Mathf.Abs(B.y - D.y) >= Mathf.Abs(A.y - B.y) + Mathf.Abs(C.y - D.y);
            for (int i = 0; i < n; i++)
            {
                float t0 = i / (float)n, t1 = (i + 1) / (float)n;
                Vector3 p0, q0, p1, q1; // p = the a side, q = the other: the band from t0 to t1
                if (acrossZ) { p0 = Vector3.Lerp(A, C, t0); p1 = Vector3.Lerp(A, C, t1); q0 = Vector3.Lerp(B, D, t0); q1 = Vector3.Lerp(B, D, t1); }
                else { p0 = Vector3.Lerp(A, B, t0); p1 = Vector3.Lerp(A, B, t1); q0 = Vector3.Lerp(C, D, t0); q1 = Vector3.Lerp(C, D, t1); }
                int bc = best >= 2 ? WallCat((p0 + p1 + q0 + q1) * 0.25f, cat) : cat;
                // (same winding as the plain square: a-c-d and a-d-b)
                if (acrossZ) { Tri(p0, p1, q1, bc); Tri(p0, q1, q0, bc); }
                else { Tri(p0, q0, q1, bc); Tri(p0, q1, p1, bc); }
            }
            return true;
        }

        /// <summary>The colour of the ground dug into at a point of a wall (local to the field): the layer at its depth.</summary>
        int WallCat(Vector3 local, int fallback)
        {
            int x = Mathf.Clamp(Mathf.RoundToInt(local.x / cell), 0, res - 1), z = Mathf.Clamp(Mathf.RoundToInt(local.z / cell), 0, res - 1);
            float y = local.y + baseY, cut = orig[z, x] - y;
            if (cut < 0.03f) return fallback;
            if (y <= Floor(x, z) + 0.05f && InClaim(origin.x + x * cell, origin.z + z * cell)) return Bedrock;
            if (cut < overburdenDepth) return Topsoil;
            switch (LayerAt(origin.x + x * cell, origin.z + z * cell, cut - 0.05f).kind)
            {
                case SoilKind.Clay: return ClayCat;
                case SoilKind.Sand: return SandCat;
                case SoilKind.PayGravel: return Paydirt;
                case SoilKind.Gravel: return GravelCat;
                default: return Topsoil;
            }
        }

        void Skirt(int a, int b)
        {
            // (deep enough to cover the seam at a tall cut wall, and drawn as dirt: it's the side of the ground)
            Vector3 pa = vBuf[a], pb = vBuf[b], da = pa + Vector3.down * 2f, db = pb + Vector3.down * 2f;
            int cat = scoreBuf[a] >= scoreBuf[b] ? catBuf[a] : catBuf[b];
            // (on grass the skirt is grass too: drawn as dirt it was the brown line where the field met the hills)
            Tri(pa, db, da, cat); Tri(pa, pb, db, cat);
        }

        Vector3 V(int x, int z) => new Vector3(x * cell, Surf(x, z) - baseY, z * cell);

        /// <summary>Which camera the ground's detail follows, and where it is (for the test log).</summary>
        public static string EyeInfo { get { var c = TuftRenderer.ActiveCamera(); return c == null ? "no camera" : $"camera '{c.name}' at {c.transform.position}"; } }

        /// <summary>How finely the piece of ground under a point is drawn right now (squares per facet), for the test.</summary>
        public int DrawStepAt(Vector3 p)
        {
            if (chunkLod == null) return 0;
            int i = Mathf.Clamp(Mathf.FloorToInt((p.x - origin.x) / cell / chunkCells), 0, chunksX - 1);
            int j = Mathf.Clamp(Mathf.FloorToInt((p.z - origin.z) / cell / chunkCells), 0, chunksZ - 1);
            return chunkLod[j, i];
        }

        /// <summary>A steady -1..1 for each point (the same every time and on every game).</summary>
        /// <summary>0 where the ground is smooth (a graded road), 1 where it is broken up: how lumpy to draw it.</summary>
        float Lumpy(int x, int z)
        {
            if (x < 1 || z < 1 || x >= res - 1 || z >= res - 1) return 1f;
            float c = Surf(x, z) * 2f;
            float d = Mathf.Abs(Surf(x - 1, z) + Surf(x + 1, z) - c) + Mathf.Abs(Surf(x, z - 1) + Surf(x, z + 1) - c);
            return Mathf.Clamp01((d - 0.01f) / 0.04f);
        }

        static float Rough(int x, int z)
        {
            uint h = (uint)(x * 73856093) ^ (uint)(z * 19349663) ^ 0x2545F491u;
            h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
            return (h & 1023) / 511.5f - 1f;
        }

        void Tri(Vector3 a, Vector3 b, Vector3 c, int cat)
        {
            int i = vN;
            if (i + 3 > vA.Length) { System.Array.Resize(ref vA, vA.Length * 2); System.Array.Resize(ref nA, nA.Length * 2); }
            vA[i] = a; vA[i + 1] = b; vA[i + 2] = c;
            // every facet its own flat normal
            float ux = b.x - a.x, uy = b.y - a.y, uz = b.z - a.z, wx = c.x - a.x, wy = c.y - a.y, wz = c.z - a.z;
            Vector3 n; n.x = uy * wz - uz * wy; n.y = uz * wx - ux * wz; n.z = ux * wy - uy * wx;
            float m = n.x * n.x + n.y * n.y + n.z * n.z;
            if (m > 1e-10f) { m = 1f / (float)System.Math.Sqrt(m); n.x *= m; n.y *= m; n.z *= m; } else n = default;
            nA[i] = n; nA[i + 1] = n; nA[i + 2] = n;
            vN = i + 3;
            var t = tA[cat]; int tn = tN[cat];
            if (t == null || tn + 3 > t.Length) { System.Array.Resize(ref tA[cat], t == null ? 2048 : t.Length * 2); t = tA[cat]; }
            t[tn] = i; t[tn + 1] = i + 1; t[tn + 2] = i + 2; tN[cat] = tn + 3;
        }

        // ------------------------------------------------------------------ grass tufts

        void RebuildTufts(int ci, int cj, int xa, int xb, int za, int zb)
        {
            var list = chunkTufts[cj, ci];
            list.Clear();
            if (grassTuftMesh == null || grassTuftMaterial == null) return;
            int st = detail;
            for (int z = za; z + st <= zb && list.Count < 1023; z += st)
                for (int x = xa; x + st <= xb && list.Count < 1023; x += st)
                {
                    int gx = x / st, gz = z / st;
                    uint hsh = (uint)(gx * 73856093) ^ (uint)(gz * 19349663) ^ (uint)seed;
                    hsh ^= hsh >> 13; hsh *= 0x5bd1e995; hsh ^= hsh >> 15;
                    if ((hsh & 7) == 0) continue; // a few bare spots
                    if (!IsGrass(x, z) || !IsGrass(x + st, z) || !IsGrass(x, z + st) || !IsGrass(x + st, z + st) || st > 1 && !IsGrass(x + st / 2, z + st / 2)) continue;
                    float ox = ((hsh >> 4) & 255) / 255f, oz = ((hsh >> 12) & 255) / 255f;
                    float rot = ((hsh >> 20) & 255) / 255f * 360f;
                    float sc = 0.7f + ((hsh >> 8) & 15) / 15f * 0.7f;
                    Vector3 p = origin + new Vector3((x + ox * st) * cell, 0f, (z + oz * st) * cell);
                    p.y = SurfaceY(p);
                    if (countryTile && FPSBase.World.RiverWater.DepthAt(p, out float wd, out _) && wd > 0.01f) continue; // (none under the water)
                    list.Add(Matrix4x4.TRS(p, Quaternion.Euler(0f, rot, 0f), Vector3.one * sc));
                }
            TuftRenderer.Shuffle(list, ci * 7919 + cj * 104729 + seed);
        }

        bool IsGrass(int x, int z) => !Stony(x, z) && (hidden == null || !hidden[Mathf.Min(z, res - 2), Mathf.Min(x, res - 2)]) && !trampled[z, x] && !hard[z, x] && loose[z, x] <= 0.005f && orig[z, x] - native[z, x] <= 0.03f;

        void DrawGrass()
        {
            if (grassTuftMesh == null || grassTuftMaterial == null) return;
            var cam = TuftRenderer.ActiveCamera();
            if (cam == null) return;
            var planes = TuftRenderer.Planes(cam);
            for (int j = 0; j < chunksZ; j++)
                for (int i = 0; i < chunksX; i++)
                {
                    var list = chunkTufts[j, i];
                    if (list.Count == 0) continue;
                    var b = chunkBounds[j, i];
                    float d2 = b.SqrDistance(cam.transform.position);
                    if (d2 > grassDrawDistance * grassDrawDistance) continue;
                    if (!GeometryUtility.TestPlanesAABB(planes, b)) continue;
                    TuftRenderer.Draw(grassTuftMesh, grassTuftMaterial, list, b, Mathf.Sqrt(d2), grassDrawDistance);
                }
        }
    }

    /// <summary>Draws lots of grass tufts with GPU instancing (no GameObjects).</summary>
    public static class TuftRenderer
    {
        static readonly Plane[] planes = new Plane[6];
        static Camera cached;

        public static Camera ActiveCamera()
        {
            if (cached != null && cached.isActiveAndEnabled) return cached;
            cached = Camera.main;
            if (cached != null && cached.isActiveAndEnabled) return cached;
            foreach (var c in Camera.allCameras) if (c.isActiveAndEnabled) { cached = c; return c; }
            return null;
        }

        public static Plane[] Planes(Camera cam)
        {
            GeometryUtility.CalculateFrustumPlanes(cam, planes);
            return planes;
        }

        /// <summary>
        /// A patch's tufts, thinned out with distance: all of them close up, a fifth at the far edge of the grass.
        /// (Each tuft drawn costs the CPU a little every frame; far off they're specks. The lists are in no order, so
        /// the first so many are spread all over the patch.)
        /// </summary>
        public static void Draw(Mesh mesh, Material mat, List<Matrix4x4> instances, Bounds bounds, float distance, float maxDistance)
        {
            if (instances == null || instances.Count == 0) return;
            const float full = 20f;
            float f = distance <= full ? 1f : Mathf.Lerp(1f, 0.2f, (distance - full) / Mathf.Max(1f, maxDistance - full));
            int n = Mathf.Clamp(Mathf.CeilToInt(instances.Count * f), 1, instances.Count);
            var rp = new RenderParams(mat) { shadowCastingMode = ShadowCastingMode.Off, receiveShadows = true, worldBounds = bounds };
            Graphics.RenderMeshInstanced(rp, mesh, 0, instances, n);
        }

        /// <summary>Put a patch's tufts in a random order (the same each time for the same seed).</summary>
        public static void Shuffle(List<Matrix4x4> list, int seed)
        {
            var rng = new System.Random(seed);
            for (int i = list.Count - 1; i > 0; i--) { int k = rng.Next(i + 1); (list[i], list[k]) = (list[k], list[i]); }
        }

        public static void Draw(Mesh mesh, Material mat, List<Matrix4x4> instances, Bounds bounds)
        {
            var rp = new RenderParams(mat)
            {
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = true,
                worldBounds = bounds,
            };
            if (instances == null || instances.Count == 0) return; // (an empty instanced draw crashes the D3D12 player)
            Graphics.RenderMeshInstanced(rp, mesh, 0, instances);
        }
    }
}
