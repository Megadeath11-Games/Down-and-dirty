using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using FPSBase.Mining;
using UnityEngine;

namespace FPSBase.World
{
    /// <summary>
    /// (Nov 28 2026, "make the entire map simulated dirt like the gold mine area is") the whole landscape can be dug: round
    /// wherever you are it's made into pieces of dig ground (28 m squares, as fine as the mine's: 12.5 cm), each sampled from
    /// the hills exactly as they're drawn, so nothing shows where one starts. Each keeps a 2 m strip of its neighbours' ground
    /// round it, copied both ways as it changes, so a ditch dug across the line between two is one ditch. Pieces nobody has
    /// touched are let go again once you're well away; worked ones are kept: far off they keep only their drawing and their
    /// solid ground, and come back whole as you near them. Worked pieces go in the save and to friends.
    /// </summary>
    public class CountryGround : MonoBehaviour
    {
        public const float Own = 28f, Band = 2f, Span = Own + 2f * Band;
        public const int TileRes = 257; // (32 m in 12.5 cm squares)
        public const int NetBase = 1 << 24;
        public static bool Enabled = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-nocountry") < 0;
        public static float MakeRadius = 70f, DropRadius = 120f;
        /// <summary>(Options) how far round you the landscape is made into dig ground; pieces are let go 50 m past that.</summary>
        public static void SetRange(float m) { MakeRadius = Mathf.Clamp(m, 40f, 160f); DropRadius = MakeRadius + 50f; }
        public static CountryGround Instance { get; private set; }
        /// <summary>(Nov 29 2026) false: the old way, a piece made whole in one frame.</summary>
        public static bool Spread = true;
        /// <summary>(tests) what it's in the middle of.</summary>
        public static string State => $"making {(making != null ? making.stage.ToString() : "none")}, drawing {(drawing != null ? drawing.name : "none")}, hills due {landDue.Count}, made {Made}";

        class Tile
        {
            public Vector2Int key;
            public GameObject go;
            public DigSite site;        // null while asleep (or none can be made here)
            public bool none;           // no landscape here, or all under a dirt field
            public byte[] stored; public int storedCount;
            public float netUntil;      // a friend's digging here: kept whole till then (else made and put to sleep again with every change they send)
        }
        static readonly Dictionary<Vector2Int, Tile> tiles = new();
        static readonly List<Tile> scratch = new();
        float tick;

        /// <summary>For the tests and the readout: pieces whole now, and asleep (worked, far off).</summary>
        public static int AliveCount, AsleepCount;
        public static double LandMs, LoopMs, MakeMs, HeightsMs, HardMs, WakeMs; public static int Made;
        /// <summary>(tests) of HardMs: waiting for the rays (running total up to then), and up to the end of going through them.</summary>
        public static double HardWaitMs, HardLoopMs;
        // (Dec 4 2026, "no stuttering or jitter" in VR) a piece's making in smaller steps: its heights read a band of rows a frame
        // (they were one 9-12 ms step, the slowest of them all), its drawing 4 ms of bits a frame and not 8, and the rays for
        // what can't be dug never waited for (gathered the frame they're back)
        /// <summary>(tests) false: the heights in one step, 8 ms of drawing a frame, the rays waited for (the way before).</summary>
        public static bool SmallSteps = System.Environment.GetEnvironmentVariable("VR_OLD_GROUND") != "1";
        const int HeightRowsAStep = 52;

        public static void EnsureRunning()
        {
            if (Instance != null || !Enabled) return;
            var go = new GameObject("Country Ground");
            Instance = go.AddComponent<CountryGround>();
        }

        void OnDestroy()
        {
            if (Instance != this) return;
            Instance = null;
            tiles.Clear();
            making?.Drop(); making = null; landDue.Clear(); drawing = null;
        }

        public static Vector2Int KeyAt(float x, float z) => new Vector2Int(Mathf.FloorToInt(x / Own), Mathf.FloorToInt(z / Own));
        static Rect OwnRect(Vector2Int k) => new Rect(k.x * Own, k.y * Own, Own, Own);

        /// <summary>The whole piece's dig ground this point's square of the grid belongs to (null if none's whole there).</summary>
        public static DigSite SiteAt(float x, float z) => tiles.TryGetValue(KeyAt(x, z), out var t) ? t.site : null;
        /// <summary>Is this point in a piece that's there now (whole or asleep)?</summary>
        public static bool Covers(float x, float z) => tiles.TryGetValue(KeyAt(x, z), out var t) && t.go != null;
        /// <summary>Strictly inside one (not on its edge).</summary>
        public static bool CoversInside(float x, float z)
        {
            if (!tiles.TryGetValue(KeyAt(x, z), out var t) || t.go == null) return false;
            var r = OwnRect(t.key);
            return x > r.xMin && x < r.xMax && z > r.yMin && z < r.yMax;
        }

        void Update()
        {
            if (DigSite.Instance == null || LowPolyTerrain.Live.Count == 0 || WorldGen.Busy) return; // (the map being made a step a frame: not on half of it)
            // (a piece being made goes on every frame, a step a frame; between pieces, a look round every 0.08 s)
            bool busy = making != null || landDue.Count > 0 || drawing != null;
            if (busy && Spread && !FPSBase.Core.MoveJobs.Turn(FPSBase.Core.MoveJobs.Country)) return; // (the grass's turn this frame)
            if (busy && SmallSteps && RiverWater.MovedFrame == Time.frameCount) return; // (the river's window moved this frame, 5 ms: the next one)
            if (!busy && (tick -= Time.unscaledDeltaTime) > 0f) return;
            if (!busy) tick = 0.08f;
            var cam = TuftRenderer.ActiveCamera();
            if (cam == null) return;
            Vector3 eye = cam.transform.position;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            stepName = "look round";
            Step(eye);
            double ms = sw.Elapsed.TotalMilliseconds;
            DigSite.MovingWork(ms);
            FPSBase.Core.LagParts.CountryMs += ms;
            if (ms > slowMs) { slowMs = ms; SlowStep = $"{stepName} {ms:0.0} ms"; }
            if (ms > 5.0) FPSBase.Core.LagParts.CountryWhat = stepName;
        }

        // (Nov 29 2026) the rays down for what can't be dug, sent off in the frame's scripts and gathered at its end: they run alongside
        void LateUpdate()
        {
            if (making == null || !making.rays || WorldGen.Busy) return;
            if (SmallSteps) return; // (gathered as a step of its own in the next frame's turn: here it came on top of that frame's step and the redrawing)
            var sw = System.Diagnostics.Stopwatch.StartNew();
            HardEnd(making);
            double ms = sw.Elapsed.TotalMilliseconds;
            making.ms += ms; FPSBase.Core.LagParts.CountryMs += ms;
            if (ms > 5.0) FPSBase.Core.LagParts.CountryWhat = "what can't be dug (the rays back)";
        }

        // (Nov 29 2026, "i still get hitches running or driving fast") a piece of dig ground was made all in one frame as you came
        // near it, 60-110 ms: a stutter every time you crossed into new ground. It's made over a few frames now, a step a frame:
        // where it goes and the dirt fields there; the heights; what can't be dug; the piece itself; the hills round it redrawn.
        class Making
        {
            public Vector2Int k; public int stage; public double ms;
            public Rect own; public Vector2 o; public List<Rect> holes;
            public float[,] hs; public float baseY, sizeY, cell; public int res, hn;
            public bool[,] hgot; public int hrow; // (the heights, read so far)
            public bool[,] hard; public TerrainData td;
            public System.Func<float, float, bool> hardAt; public DigSite.CountryPrep prep;
            // the rays down, sent off and not gathered yet
            public bool rays; public Unity.Jobs.JobHandle job; public Unity.Collections.NativeArray<RaycastCommand> cmds; public Unity.Collections.NativeArray<RaycastHit> hits; public float[] gys;
            public void Drop()
            {
                if (rays) { job.Complete(); cmds.Dispose(); hits.Dispose(); rays = false; }
                if (td != null) Destroy(td); td = null;
            }
        }
        static Making making;
        /// <summary>(tests) the slowest step so far, and what it was.</summary>
        public static string SlowStep = ""; static double slowMs; static string stepName;
        public static void ResetSlowStep() { SlowStep = ""; slowMs = 0; }
        static readonly List<Rect> landDue = new();
        // (Nov 29 2026) the piece just woken, its bits drawn a few a frame (the hills round it are redrawn once they're all done)
        static DigSite drawing; static Rect drawingRect;

        /// <summary>Make (or wake) the nearest missing piece in range, a step a frame, and let go of one well out of it.</summary>
        public static void Step(Vector3 eye)
        {
            if (!Spread) { StepAllAtOnce(eye); return; }
            if (drawing != null)
            {
                stepName = "the piece drawn";
                // (8 ms of bits a frame: a piece is drawn in two or three frames; less, and the pieces came too slowly to keep up with a fast drive)
                if (drawing.BuildSomeChunks(eye, SmallSteps ? 4.0 : 8.0)) { landDue.Add(drawingRect); drawing = null; }
                return;
            }
            drawing = null; // (gone meanwhile)
            // the hills round a piece just made, redrawn on a frame of their own
            if (landDue.Count > 0)
            {
                var lw = System.Diagnostics.Stopwatch.StartNew();
                var r = landDue[0]; landDue.RemoveAt(0); stepName = "the hills redrawn";
                LowPolyTerrain.TilesChanged(r);
                LandMs += lw.Elapsed.TotalMilliseconds;
                return;
            }
            if (making != null)
            {
                bool gone = tiles.TryGetValue(making.k, out var mt) && (mt.site != null || mt.none); // (made meanwhile: a friend's digging, the save)
                if (gone || Dist(making.k, eye) > DropRadius) { making.Drop(); making = null; }
                else { Advance(making); return; }
            }
            var c = KeyAt(eye.x, eye.z);
            int rings = Mathf.CeilToInt(MakeRadius / Own) + 1;
            Vector2Int bestKey = default; float bd = float.MaxValue;
            for (int j = c.y - rings; j <= c.y + rings; j++)
                for (int i = c.x - rings; i <= c.x + rings; i++)
                {
                    var k = new Vector2Int(i, j);
                    tiles.TryGetValue(k, out var t);
                    if (t != null && (t.none || t.site != null)) continue;
                    float d = Dist(k, eye);
                    if (d > MakeRadius || d >= bd) continue;
                    bd = d; bestKey = k;
                }
            if (bd < float.MaxValue)
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                stepName = "where it goes (and one let go)";
                var m = Begin(bestKey);
                if (m == null) tiles[bestKey] = new Tile { key = bestKey, none = true };
                else { m.ms = sw.Elapsed.TotalMilliseconds; making = m; }
            }
            SleepOne(eye);
            Count();
        }

        /// <summary>The next step of the piece being made.</summary>
        static void Advance(Making m)
        {
            if (SmallSteps && m.stage == 1 && m.rays && !m.job.IsCompleted) return; // (the rays aren't back: not waited for)
            var sw = System.Diagnostics.Stopwatch.StartNew();
            stepName = m.stage == 0 ? "heights" : m.stage == 1 ? "what can't be dug" : m.stage == 2 ? "river bed and rock faces" : m.stage == 3 ? "crown land and its own part" : "the piece itself";
            if (m.stage < 4) Prep(m);
            else
            {
                making = null;
                tiles.TryGetValue(m.k, out var t);
                Finish(m, t, false, sw);
                return;
            }
            m.ms += sw.Elapsed.TotalMilliseconds;
        }

        static void SleepOne(Vector3 eye)
        {
            // one out of range: an untouched one goes, a worked one sleeps
            scratch.Clear();
            foreach (var t in tiles.Values) if (t.site != null && Dist(t.key, eye) > DropRadius && t.netUntil < Time.time) scratch.Add(t);
            if (scratch.Count > 0) Sleep(scratch[0]);
        }

        /// <summary>(the old way, for the tests) the nearest missing piece made whole in this frame.</summary>
        static void StepAllAtOnce(Vector3 eye)
        {
            var c = KeyAt(eye.x, eye.z);
            int rings = Mathf.CeilToInt(MakeRadius / Own) + 1;
            Tile best = null; Vector2Int bestKey = default; float bd = float.MaxValue;
            for (int j = c.y - rings; j <= c.y + rings; j++)
                for (int i = c.x - rings; i <= c.x + rings; i++)
                {
                    var k = new Vector2Int(i, j);
                    tiles.TryGetValue(k, out var t);
                    if (t != null && (t.none || t.site != null)) continue;
                    float d = Dist(k, eye);
                    if (d > MakeRadius || d >= bd) continue;
                    bd = d; best = t; bestKey = k;
                }
            if (bd < float.MaxValue) Ensure(bestKey);
            SleepOne(eye);
            Count();
        }

        // (the dig ground's materials and one more: the hills' own rock, for the rock faces)
        static Material[] withRock, withRockFrom;
        static Material[] WithRockFace(Material[] m)
        {
            if (m == null) return m;
            if (withRock != null && withRockFrom == m) return withRock;
            Material rock = null;
            foreach (var lp in LowPolyTerrain.Live)
                if (lp != null && lp.materials != null && lp.materials.Length > 3 && lp.materials[3] != null) { rock = lp.materials[3]; break; }
            var a = new Material[Mathf.Max(12, m.Length)];
            System.Array.Copy(m, a, m.Length);
            if (a[11] == null) a[11] = rock != null ? rock : m.Length > 7 ? m[7] : null;
            withRock = a; withRockFrom = m;
            return a;
        }

        static float Dist(Vector2Int k, Vector3 eye)
        {
            var r = OwnRect(k);
            float dx = Mathf.Max(0f, Mathf.Max(r.xMin - eye.x, eye.x - r.xMax)), dz = Mathf.Max(0f, Mathf.Max(r.yMin - eye.z, eye.z - r.yMax));
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        static void Count()
        {
            AliveCount = AsleepCount = 0;
            foreach (var t in tiles.Values) { if (t.site != null) AliveCount++; else if (t.go != null) AsleepCount++; }
        }

        /// <summary>The piece of dig ground at this key, whole now (made or woken), or null if there can't be one.</summary>
        public static DigSite Ensure(Vector2Int k)
        {
            if (!Enabled || DigSite.Instance == null) return null;
            EnsureRunning();
            tiles.TryGetValue(k, out var t);
            if (t != null && t.site != null) return t.site;
            if (t != null && t.none) return null;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            // (the one being made a step a frame, if it's this one: finished now)
            Making m = making != null && making.k == k ? making : null;
            if (m != null) making = null;
            else m = Begin(k);
            if (m == null) { tiles[k] = new Tile { key = k, none = true }; return null; }
            while (m.stage < 4) Prep(m);
            return Finish(m, t, true, sw);
        }

        /// <summary>The piece itself made (it wakes), in the list, the dirt it had put back; the hills round it redrawn now or on a frame of their own.</summary>
        static DigSite Finish(Making m, Tile t, bool landNow, System.Diagnostics.Stopwatch sw)
        {
            var k = m.k;
            byte[] stored = t?.stored; int storedCount = t?.storedCount ?? 0;
            if (t != null && t.go != null) DestroyTile(t.go); // (asleep: its drawing kept till now)
            DigSite.DeferChunksNext = !landNow && Spread;
            DigSite site;
            try { site = Wake(m, out var go0); t = new Tile { key = k, go = go0, site = site }; }
            finally { DigSite.DeferChunksNext = false; }
            tiles[k] = t;
            if (stored != null) site.ReadCells(new BinaryReader(new MemoryStream(stored)), storedCount);
            RiverWater.GroundChanged(OwnRect(k)); // (the water there runs on this ground now)
            MakeMs += m.ms + sw.Elapsed.TotalMilliseconds; Made++;
            { var cam = FPSBase.Mining.TuftRenderer.ActiveCamera(); MadeLog.Add($"{k} {(stored != null ? "woken" : "new")}{(netAsk ? " for a friend's ground" : "")} at {Time.time:0.0} s, {(cam != null ? Dist(k, cam.transform.position) : -1f):0} m off"); if (MadeLog.Count > 400) MadeLog.RemoveRange(0, 200); }
            if (landNow)
            {
                sw.Restart();
                LowPolyTerrain.TilesChanged(OwnRect(k));
                LandMs += sw.Elapsed.TotalMilliseconds;
            }
            else if (site.ChunksPending) { drawing = site; drawingRect = OwnRect(k); }
            else landDue.Add(OwnRect(k));
            Count();
            return site;
        }

        /// <summary>(multiplayer) a piece about to sleep or go: its number and ground, to send what's changed there not sent yet.</summary>
        public static System.Action<int, DigSite> BeforeSleep;

        /// <summary>(tests) each piece made or woken: where, why, when, how far from the camera; each one put to sleep.</summary>
        public static readonly List<string> MadeLog = new();
        /// <summary>(Dec 10 2026) how long a piece a friend's digging woke stays awake after their last change to it (s). At 15 s, a friend
        /// digging far off who paused that long had the piece put to sleep and made whole again for their next change (a 40 ms frame here
        /// each time; the country net test caught it with the host's ground still settling 30 s on). OLD_NETKEEP=1: 15 s, as before.</summary>
        public static float NetKeepSecs = System.Environment.GetEnvironmentVariable("OLD_NETKEEP") == "1" ? 15f : 60f;
        static bool netAsk;
        static void Sleep(Tile t)
        {
            if (t.site == null) return;
            MadeLog.Add($"{t.key} asleep at {Time.time:0.0} s");
            BeforeSleep?.Invoke(NetIndex(t.key), t.site);
            ForestRoadLive.CheckSite(t.site); // (the road over it as it's left)
            if (!t.site.Worked)
            {
                DestroyTile(t.go);
                tiles.Remove(t.key);
                LowPolyTerrain.TilesChanged(OwnRect(t.key));
                return;
            }
            t.stored = CellBytes(t.site, out t.storedCount);
            t.site.Hibernate();
            Destroy(t.site);
            t.site = null;
        }

        static void DestroyTile(GameObject go)
        {
            if (go == null) return;
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true)) if (mf.sharedMesh != null) Destroy(mf.sharedMesh);
            var tr = go.GetComponent<Terrain>();
            if (tr != null && tr.terrainData != null) Destroy(tr.terrainData);
            Destroy(go);
        }

        /// <summary>Every piece let go (a new map was made: they were on the old ground).</summary>
        public static void Clear()
        {
            var rects = new List<Rect>();
            foreach (var t in tiles.Values) if (t.go != null) { DestroyTile(t.go); rects.Add(OwnRect(t.key)); }
            tiles.Clear();
            making?.Drop(); making = null; landDue.Clear(); drawing = null;
            foreach (var r in rects) LowPolyTerrain.TilesChanged(r);
            Count();
        }

        static byte[] CellBytes(DigSite s, out int count)
        {
            var cells = s.TakeChangedCells(true);
            count = cells.Count;
            var ms = new MemoryStream(cells.Count * DigSite.NetCellBytes);
            var w = new BinaryWriter(ms);
            foreach (int i in cells) s.WriteCell(w, i);
            w.Flush();
            return ms.ToArray();
        }

        // ------------------------------------------------------------------ making one

        /// <summary>Where it goes and the dirt fields there (left out of it): null if there's no landscape here, or it's all under one.</summary>
        static Making Begin(Vector2Int k)
        {
            var own = OwnRect(k);
            Vector2 o = new Vector2(own.xMin - Band, own.yMin - Band);
            // not past the edge of the landscape
            if (!LowPolyTerrain.DrawnHeightAt(o.x, o.y, out _) || !LowPolyTerrain.DrawnHeightAt(o.x + Span, o.y, out _) ||
                !LowPolyTerrain.DrawnHeightAt(o.x, o.y + Span, out _) || !LowPolyTerrain.DrawnHeightAt(o.x + Span, o.y + Span, out _)) return null;
            // the dirt fields here (left out of this piece)
            var holes = new List<Rect>();
            foreach (var s in DigSite.All)
            {
                if (s == null || s.countryTile) continue;
                float size = (s.Res - 1) * s.Cell;
                var fr = new Rect(s.Origin.x, s.Origin.z, size, size);
                if (fr.Overlaps(own)) holes.Add(fr);
                if (fr.Contains(own.min) && fr.Contains(own.max - new Vector2(0.01f, 0.01f))) return null; // (all of it under one)
            }
            return new Making { k = k, own = own, o = o, holes = holes };
        }

        /// <summary>The next step before the piece itself: its heights, what can't be dug, then its masks in two parts.</summary>
        static void Prep(Making m)
        {
            if (m.stage == 0) { Heights(m); return; }
            if (m.stage == 1) { if (!m.rays) HardBegin(m); else HardEnd(m); return; }
            m.prep ??= new DigSite.CountryPrep();
            DigSite.PrepRows = SmallSteps ? 90 : 0;
            try { DigSite.PrepCountry(m.prep, m.stage - 2, new Vector3(m.o.x, m.baseY, m.o.y), m.res, m.cell, m.hs, m.sizeY, m.baseY, m.own, m.holes, m.hardAt); }
            finally { DigSite.PrepRows = 0; }
            if (m.prep.done <= m.stage - 2) return; // (more of this part to do)
            if (++m.stage == 4) m.hs = null;
        }

        /// <summary>The ground just as the hills are drawn.</summary>
        static void Heights(Making m)
        {
            var o = m.o;
            var tw = System.Diagnostics.Stopwatch.StartNew();
            int res = TileRes;
            float cell = Span / (res - 1);
            float lo = float.MaxValue, hi = float.MinValue;
            if (m.hgot == null) { m.hs = new float[res, res]; m.hgot = new bool[res, res]; m.hrow = 0; }
            var hs = m.hs; var got = m.hgot;
            if (SmallSteps)
            {
                // a band of rows a frame, then the rest of it on a frame of its own
                if (m.hrow < res)
                {
                    int r1 = Mathf.Min(res - 1, m.hrow + HeightRowsAStep - 1);
                    LowPolyTerrain.DrawnHeights(o.x, o.y, cell, res, hs, got, m.hrow, r1);
                    m.hrow = r1 + 1;
                    HeightsMs += tw.Elapsed.TotalMilliseconds;
                    return;
                }
            }
            else if (m.hrow < res) { LowPolyTerrain.DrawnHeights(o.x, o.y, cell, res, hs, got, m.hrow, res - 1); m.hrow = res; }
            m.hgot = null;
            for (int z = 0; z < res; z++)
                for (int x = 0; x < res; x++)
                {
                    if (!got[z, x]) hs[z, x] = x > 0 ? hs[z, x - 1] : z > 0 ? hs[z - 1, x] : 0f;
                    float y = hs[z, x];
                    if (y < lo) lo = y; if (y > hi) hi = y;
                }
            LoopMs += tw.Elapsed.TotalMilliseconds;
            float baseY = lo - 8f, sizeY = hi - lo + 24f;
            for (int z = 0; z < res; z++) for (int x = 0; x < res; x++) hs[z, x] = (hs[z, x] - baseY) / sizeY;
            HeightsMs += tw.Elapsed.TotalMilliseconds;
            m.hs = hs; m.baseY = baseY; m.sizeY = sizeY; m.cell = cell; m.res = res; m.stage = 1;
        }

        /// <summary>What can't be dug: the rays down sent off (gathered at the end of the frame, or straight away when it's wanted now).</summary>
        static void HardBegin(Making m)
        {
            var tw = System.Diagnostics.Stopwatch.StartNew();
            var o = m.o; var hs = m.hs; float baseY = m.baseY, sizeY = m.sizeY, cell = m.cell; int res = m.res;
            // what can't be dug: under roads, buildings, trees, rocks, posts (anything solid standing on the ground), the highway
            const float hc = 0.5f;
            int hn = Mathf.RoundToInt(Span / hc) + 1;
            // (all the rays down at once, run alongside: one at a time they were 90 ms a piece by the town)
            var cmds = new Unity.Collections.NativeArray<RaycastCommand>(hn * hn, Unity.Collections.Allocator.TempJob);
            var hits = new Unity.Collections.NativeArray<RaycastHit>(hn * hn, Unity.Collections.Allocator.TempJob);
            var gys = new float[hn * hn];
            var qp = new QueryParameters(~0, false, QueryTriggerInteraction.Ignore, false);
            for (int z = 0; z < hn; z++)
                for (int x = 0; x < hn; x++)
                {
                    float wx = o.x + x * hc, wz = o.y + z * hc;
                    float gy = baseY + hs[Mathf.Min(res - 1, Mathf.RoundToInt(z * hc / cell)), Mathf.Min(res - 1, Mathf.RoundToInt(x * hc / cell))] * sizeY;
                    gys[z * hn + x] = gy;
                    cmds[z * hn + x] = new RaycastCommand(new Vector3(wx, gy + 40f, wz), Vector3.down, qp, 41f);
                }
            m.job = RaycastCommand.ScheduleBatch(cmds, hits, 64, 1);
            m.cmds = cmds; m.hits = hits; m.gys = gys; m.hn = hn; m.rays = true;
            HardMs += tw.Elapsed.TotalMilliseconds;
        }

        /// <summary>The rays back: what can't be dug, and the piece's ground to make it from.</summary>
        static void HardEnd(Making m)
        {
            var tw = System.Diagnostics.Stopwatch.StartNew();
            m.job.Complete();
            HardWaitMs += tw.Elapsed.TotalMilliseconds;
            var o = m.o; var hs = m.hs; float sizeY = m.sizeY; int res = m.res, hn = m.hn;
            var cmds = m.cmds; var hits = m.hits; var gys = m.gys; m.rays = false; m.gys = null;
            const float hc = 0.5f;
            var hard = new bool[hn, hn];
            bool gen = WorldGen.Generated;
            for (int z = 0; z < hn; z++)
                for (int x = 0; x < hn; x++)
                {
                    float wx = o.x + x * hc, wz = o.y + z * hc;
                    bool h = gen && (WorldGen.OnHighway(wx, wz, 0.5f) || (!ForestRoadLive.On && WorldGen.OnForestRoad(wx, wz, -1.5f))); // (Dec 8 2026: the forest roads can be dug now: ForestRoadLive) // (a forest road's packed gravel bed, like the highway: not dug; its middle, never over a lot line)
                    var hit = hits[z * hn + x];
                    if (!h && hit.collider != null)
                        h = !(hit.collider is TerrainCollider) && !(hit.collider is CharacterController) /* (Dec 8 2026: not the player standing there) */ && hit.rigidbody == null && hit.point.y > gys[z * hn + x] - 0.3f;
                    hard[z, x] = h;
                }
            cmds.Dispose(); hits.Dispose();
            HardLoopMs += tw.Elapsed.TotalMilliseconds;
            var td = new TerrainData { heightmapResolution = res };
            td.size = new Vector3(Span, sizeY, Span);
            td.SetHeightsDelayLOD(0, 0, hs); // (it's never drawn as a terrain: no drawing levels wanted)
            m.hard = hard; m.hn = hn; m.td = td; m.stage = 2;
            bool HardAt(float wx, float wz)
            {
                int x = Mathf.Clamp(Mathf.RoundToInt((wx - o.x) / hc), 0, hn - 1), z = Mathf.Clamp(Mathf.RoundToInt((wz - o.y) / hc), 0, hn - 1);
                return hard[z, x];
            }
            m.hardAt = HardAt;
            HardMs += tw.Elapsed.TotalMilliseconds;
        }

        /// <summary>The piece itself (it wakes up: its dirt, its rocks, its drawing).</summary>
        static DigSite Wake(Making m, out GameObject go)
        {
            var tw = System.Diagnostics.Stopwatch.StartNew();
            var main = DigSite.Instance;
            var k = m.k; var own = m.own; var o = m.o; var holes = m.holes; var td = m.td; m.td = null;
            float baseY = m.baseY;
            go = new GameObject($"Country Ground {k.x},{k.y}");
            go.SetActive(false);
            var land = LowPolyTerrain.Live[0];
            go.layer = land.gameObject.layer;
            go.transform.SetParent(Instance != null ? Instance.transform : null, false);
            go.transform.position = new Vector3(o.x, baseY, o.y);
            var terrain = go.AddComponent<Terrain>();
            terrain.terrainData = td;
            terrain.drawHeightmap = false; terrain.drawTreesAndFoliage = false;
            go.AddComponent<TerrainCollider>().terrainData = td;
            var site = go.AddComponent<DigSite>();
            JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(main), site);
            site.primary = false;
            site.chunkCells = 32; site.slumpBudget = 15000; // (the main ground's were scaled up for its fine squares as it woke: these are scaled again)
            site.surfaceMaterials = WithRockFace(main.surfaceMaterials); site.pileMaterial = main.pileMaterial; site.rockMaterial = main.rockMaterial;
            site.grassTuftMesh = main.grassTuftMesh; site.grassTuftMaterial = main.grassTuftMaterial;
            site.claimRect = new Rect(0f, 0f, 0f, 0f);
            site.nuggetCount = 0; site.goldNuggets = 0;
            site.junkIron = 3; site.oldCoins = (k.x * 7 + k.y * 13 & 3) == 0 ? 1 : 0; site.relics = 0;
            site.boulderDensity = 1.5f;
            site.seed = k.x * 7919 + k.y * 104729 + 17;
            site.edgeMargin = 0f;
            site.hardRects = new List<Rect>();
            site.countryTile = true; site.ownRect = own; site.holeRects = holes; site.hardAt = m.hardAt; site.countryPrep = m.prep;
            go.SetActive(true); // (wakes up: Awake)
            WakeMs += tw.Elapsed.TotalMilliseconds;
            if (!DigSite.CountryKeepsData) Destroy(td); // (it made its own copy)
            return site;
        }

        /// <summary>A country piece's ground changed at one of its points near its edge: the pieces round it that hold that point get it too.</summary>
        public static void SyncCell(DigSite s, int x, int z)
        {
            float cell = s.Cell;
            float wx = s.Origin.x + x * cell, wz = s.Origin.z + z * cell;
            var k0 = KeyAt(s.ownRect.center.x, s.ownRect.center.y);
            for (int j = k0.y - 1; j <= k0.y + 1; j++)
                for (int i = k0.x - 1; i <= k0.x + 1; i++)
                {
                    if (i == k0.x && j == k0.y) continue;
                    if (!tiles.TryGetValue(new Vector2Int(i, j), out var t) || t.site == null) continue;
                    var o = t.site;
                    int nx = Mathf.RoundToInt((wx - o.Origin.x) / cell), nz = Mathf.RoundToInt((wz - o.Origin.z) / cell);
                    if (nx < 0 || nz < 0 || nx >= o.Res || nz >= o.Res) continue;
                    o.CopyCellFrom(s, x, z, nx, nz);
                }
        }

        // ------------------------------------------------------------------ the save and friends

        const int Tag = 0x43545259; // "CTRY": the worked country pieces. Older saves end before it.

        public static void Write(BinaryWriter w)
        {
            var list = new List<(Vector2Int k, byte[] raw, int n, int res)>();
            foreach (var t in tiles.Values)
            {
                if (t.site != null) { if (t.site.Worked) list.Add((t.key, CellBytes(t.site, out int n), n, t.site.Res)); }
                else if (t.stored != null) list.Add((t.key, t.stored, t.storedCount, TileRes));
            }
            if (list.Count == 0) return;
            w.Write(Tag); w.Write(list.Count);
            foreach (var (k, raw, n, res) in list)
            {
                w.Write(k.x); w.Write(k.y); w.Write(res); w.Write(n);
                FPSBase.Core.SaveGame.WritePacked(w, raw, raw.Length); // (squeezed small; alongside the game when it's an autosave)
            }
        }

        public static void Read(BinaryReader r)
        {
            long at = r.BaseStream.Position;
            if (r.BaseStream.Length - at < 8 || r.ReadInt32() != Tag) { r.BaseStream.Position = at; return; }
            int count = r.ReadInt32();
            for (int i = 0; i < count; i++)
            {
                var k = new Vector2Int(r.ReadInt32(), r.ReadInt32());
                int res = r.ReadInt32(), n = r.ReadInt32(), len = r.ReadInt32();
                var packed = new MemoryStream(r.ReadBytes(len));
                var raw = new MemoryStream();
                using (var z = new DeflateStream(packed, CompressionMode.Decompress)) z.CopyTo(raw);
                raw.Position = 0;
                var s = Ensure(k);
                if (s != null && s.Res == res) { s.ReadCells(new BinaryReader(raw), n); ForestRoadLive.CheckSite(s); }
            }
        }

        /// <summary>A ground's number for friends: the fixed ones by <see cref="DigSite.Ordered"/>, country pieces by where they are.</summary>
        public static int NetIndex(Vector2Int k) => NetBase + (k.x + 2048) * 4096 + (k.y + 2048);

        public static DigSite ByNet(int n)
        {
            if (n < NetBase) { var l = DigSite.Ordered(); return n >= 0 && n < l.Count ? l[n] : null; }
            n -= NetBase;
            var k = new Vector2Int(n / 4096 - 2048, n % 4096 - 2048);
            netAsk = true; DigSite s;
            try { s = Ensure(k); } finally { netAsk = false; }
            if (s != null && tiles.TryGetValue(k, out var t)) t.netUntil = Time.time + NetKeepSecs;
            return s;
        }

        /// <summary>The country pieces whole now, by their number for friends.</summary>
        public static void AliveTiles(List<(int n, DigSite s)> into)
        {
            into.Clear();
            foreach (var t in tiles.Values) if (t.site != null) into.Add((NetIndex(t.key), t.site));
        }

        /// <summary>Every worked piece's number (asleep ones are woken to send them).</summary>
        public static List<Vector2Int> WorkedKeys()
        {
            var l = new List<Vector2Int>();
            foreach (var t in tiles.Values) if ((t.site != null && t.site.Worked) || t.stored != null) l.Add(t.key);
            return l;
        }
    }
}
