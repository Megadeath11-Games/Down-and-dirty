using System.Collections.Generic;
using System.IO;
using FPSBase.Mining;
using UnityEngine;
using UnityEngine.Rendering;

namespace FPSBase.World
{
    /// <summary>
    /// (Nov 28 2026, "work on the rivers now and if i block off the river it should actually stop flow and start to rise")
    /// The rivers' and creeks' water. Round you (a 120 m square that follows you in 24 m steps) it's run for real on the ground as
    /// it is now, dug or filled: shallow water in half-metre squares, pushed by the slope of its top and held back by the ground's
    /// roughness, so it runs downhill, fills hollows, backs up and rises behind anything in its way, spills over the top, and runs
    /// into a ditch dug from it. It comes into the square where each river or creek runs in, at the river's own flow. Further off
    /// it's drawn as it runs untouched, except below a river you've blocked (dry there), and where water you changed was left
    /// (kept as you left it, and in the save). Flecks on the top show which way it's going; stones lie in the beds.
    /// </summary>
    public partial class RiverWater : MonoBehaviour
    {
        public const float C = 0.5f;                 // a square's side (m)
        /// <summary>(Nov 29 2026, "the water is flowing over the dirt but the dirt is higher then the water just by a hair. and it only happens
        /// sometimes") water shallower than this isn't drawn (m). A square's ground is read at its middle, and dug dirt is bumpier than half a
        /// metre: a film of 1 to 2 cm running over it was drawn as a sheet the dirt poked through, blue smudges on dirt as high as the water.
        /// (It still runs and wets; it's only not drawn.) Was 1 cm.</summary>
        public static float DrawMin = 0.025f, DrawSink = 0.01f;
        public const int ChunkCells = 48;            // squares a side of one piece of the window
        public const float ChunkM = C * ChunkCells;  // 24 m
        const int Blk = 16;
        static int NC = 5;                           // pieces a side in the window (Options: 3, 5, 7 or 9)
        static int N = NC * ChunkCells;              // squares a side in the window
        static int S = N + 2;                        // with a ring of squares round it (just outside: where water leaves)
        static int NB = N / Blk;                     // the window in blocks: only those with water in or next to them are run
        const float G = 9.81f, Cf = 0.05f, StepDt = 1f / 30f, Wet = 0.004f;
        public static bool Enabled = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-nowater") < 0;
        public static RiverWater Instance { get; private set; }

        // the window
        readonly float[] g = new float[S * S], h = new float[S * S], fx = new float[S * S], fz = new float[S * S], k = new float[S * S];
        readonly bool[] active = new bool[NB * NB], wet = new bool[NB * NB];
        readonly bool[] ready = new bool[NC * NC];
        readonly float[] edgeOut = new float[S * S];   // water gone out of the window over each edge square this step (m3)
        Vector2Int origin;                              // the window's bottom-left piece
        bool placed;
        float acc, hMax = 2f;

        // the pieces: drawn water, and what was left as it was where it was changed
        class Piece { public Vector2Int key; public GameObject go; public Mesh mesh; public float[] stored; public bool kept; public float changed = 1f; }
        static readonly Dictionary<Vector2Int, Piece> pieces = new();

        // the far-off water, drawn as it runs untouched: per river, per piece of ground
        class Far { public int river, first; public GameObject go; public Vector2Int key; }
        static readonly List<Far> far = new();
        static readonly Dictionary<Vector2Int, List<Far>> farAt = new();

        // where each river and creek comes into the window and goes out of it
        struct Inlet { public int river; public List<int> cells; public float flow, flow0; public int at; }
        readonly List<Inlet> inlets = new();
        struct Outlet { public int river, index; public Vector2 at; public float radius; }
        readonly List<Outlet> outlets = new();
        static float[] passing = new float[0];        // how much of each river gets past the window (1 = all of it), smoothed
        static int[] belowFrom = new int[0];          // the river's far-off water from this point on is below the window

        static Material waterMat, fleckMat;
        static Mesh fleckMesh, stoneMesh; static Material stoneMat;

        /// <summary>For the tests and the readout.</summary>
        public static double StepMs; public static int ActiveBlocks, Steps;

        public static void EnsureRunning()
        {
            if (Instance != null || !Enabled) return;
            Instance = new GameObject("River Water").AddComponent<RiverWater>();
            Instance.gameObject.AddComponent<WaterSplash>(); // (rings and splashes where things go through it)
        }

        void Awake()
        {
            FPSBase.Grains.GrainGround.OnFineCell -= GroundCell;
            FPSBase.Grains.GrainGround.OnFineCell += GroundCell;
            Boulder.BedLook = id => StoneLook(id);
        }

        void OnDestroy()
        {
            Join();
            FPSBase.Grains.GrainGround.OnFineCell -= GroundCell;
            if (Instance == this) Instance = null;
        }

        /// <summary>How many 24 m pieces a side the running water's window is (3, 5, 7 or 9), and how far it reaches from you to its edge.</summary>
        public static int WindowPieces => NC;
        public static float WindowReach(int nc) => nc * ChunkM * 0.5f;

        /// <summary>(Options) the window made bigger or smaller: what's in it now put away as it is (as when you walk off), and a new window
        /// of the new size round you, read in again piece by piece.</summary>
        public static void SetWindow(int nc)
        {
            nc = Mathf.Clamp(nc | 1, 3, 9);
            if (nc == NC) return;
            var w = Instance;
            if (w != null)
            {
                w.Join();
                if (w.placed)
                    for (int cj = 0; cj < NC; cj++)
                        for (int ci = 0; ci < NC; ci++)
                            if (w.ready[cj * NC + ci]) w.PutAway(w.origin + new Vector2Int(ci, cj), ci, cj, w.g, w.h);
                w.enabled = false;
                Instance = null;
                Destroy(w.gameObject);
            }
            NC = nc; N = NC * ChunkCells; S = N + 2; NB = N / Blk;
            if (w != null) EnsureRunning();
        }

        /// <summary>A new generated map: its water from scratch.</summary>
        public static void MapMade()
        {
            Clear();
            if (!Enabled || !WorldGen.Generated) return;
            EnsureRunning();
            BuildFar();
        }

        /// <summary>All the water gone (a new map, or the hand-made one).</summary>
        public static void Clear()
        {
            Settle();
            foreach (var p in pieces.Values) if (p.go != null) { Destroy(p.mesh); Destroy(p.go); }
            pieces.Clear();
            foreach (var f in far) if (f.go != null) { var mf = f.go.GetComponent<MeshFilter>(); if (mf != null) Destroy(mf.sharedMesh); Destroy(f.go); }
            far.Clear(); farAt.Clear();
            stones.Clear(); stoneIds.Clear(); realBed.Clear();
            if (Instance != null) Instance.ClearSilt();
            ClearNet();
            if (Instance != null) Instance.placed = false;
        }

        // ------------------------------------------------------------------ the ground

        static DigSite lastSite;
        /// <summary>Ground above this is off the map (Ground says 10 km there).</summary>
        const float OffMap = 1000f;
        /// <summary>The ground's top at a point, dug or filled: the dig ground there, or the hills as drawn.</summary>
        public static float Ground(float x, float z)
        {
            if (SiteGround(x, z, out float sy)) return sy;
            return LowPolyTerrain.DrawnHeightAt(x, z, out float y) ? y : 1e4f;
        }

        // the dig grounds that aren't pieces of the country's (the few: yards, claims), listed once a frame
        static readonly List<DigSite> otherSites = new();
        static int otherFrame = -1;

        /// <summary>The dig ground's top here, if there's dig ground here. The country's pieces are found by their square of the
        /// grid, not by asking every one of them (hundreds, with the dig-able ground set far out).</summary>
        static bool SiteGround(float x, float z, out float y)
        {
            var p = new Vector3(x, 0f, z);
            if (lastSite != null && lastSite.Live && lastSite.Contains(p)) { y = lastSite.SurfaceY(p); return true; }
            if (otherFrame != Time.frameCount)
            {
                otherFrame = Time.frameCount;
                otherSites.Clear();
                for (int i = 0; i < DigSite.All.Count; i++) { var o = DigSite.All[i]; if (o != null && !o.countryTile) otherSites.Add(o); }
            }
            for (int i = 0; i < otherSites.Count; i++)
            {
                var s = otherSites[i];
                if (s != null && s.Live && s.Contains(p)) { lastSite = s; y = s.SurfaceY(p); return true; }
            }
            var c = CountryGround.SiteAt(x, z);
            if (c != null && c.Live && c.Contains(p)) { lastSite = c; y = c.SurfaceY(p); return true; }
            y = 0f;
            return false;
        }

        static readonly float[,] pieceH = new float[ChunkCells, ChunkCells];
        static readonly bool[,] pieceGot = new bool[ChunkCells, ChunkCells];

        float CellX(int x) => origin.x * ChunkM + (x + 0.5f) * C;
        float CellZ(int z) => origin.y * ChunkM + (z + 0.5f) * C;
        static int I(int x, int z) => (z + 1) * S + (x + 1);

        /// <summary>How deep the water would be here if the river ran untouched.</summary>
        static float Natural(float x, float z, float ground)
        {
            if (WorldGen.WaterEdge(x, z) > 2.5f) return 0f;
            float l = WorldGen.RunLevel(x, z);
            return l > ground ? l - ground : 0f;
        }

        readonly Queue<int> dirty = new();
        readonly bool[] dirtyMark = new bool[S * S];

        void GroundCell(float x, float z)
        {
            StonesChanged(x, z);
            if (!placed) return;
            int cx = Mathf.FloorToInt((x - origin.x * ChunkM) / C), cz = Mathf.FloorToInt((z - origin.y * ChunkM) / C);
            if (cx < -1 || cz < -1 || cx > N || cz > N) return;
            int i = I(cx, cz);
            if (dirtyMark[i]) return;
            dirtyMark[i] = true; dirty.Enqueue(i);
        }

        /// <summary>The ground over this rectangle came or changed all at once (a piece of country ground was made there).</summary>
        public static void GroundChanged(Rect r)
        {
            var w = Instance;
            if (w == null || !w.placed) return;
            for (float z = r.yMin; z <= r.yMax; z += C)
                for (float x = r.xMin; x <= r.xMax; x += C) w.GroundCell(x, z);
        }

        void Resample(int budget)
        {
            while (budget-- > 0 && dirty.Count > 0)
            {
                int i = dirty.Dequeue();
                dirtyMark[i] = false;
                int x = i % S - 1, z = i / S - 1;
                if (!ReadyAt(x, z)) continue;
                float ng = Ground(CellX(x), CellZ(z)), dg = ng - g[i];
                g[i] = ng; erod[i] = Soft(CellX(x), CellZ(z));
                if (dg > 0f) h[i] = Mathf.Max(0f, h[i] - dg); // (filled: the water there is pushed out of it)
                Activate(x, z);
            }
        }

        bool ReadyAt(int x, int z)
        {
            int cx = Mathf.Clamp(x, 0, N - 1) / ChunkCells, cz = Mathf.Clamp(z, 0, N - 1) / ChunkCells;
            return ready[cz * NC + cx];
        }

        void Activate(int x, int z)
        {
            int bx = Mathf.Clamp(x, 0, N - 1) / Blk, bz = Mathf.Clamp(z, 0, N - 1) / Blk;
            for (int j = Mathf.Max(0, bz - 1); j <= Mathf.Min(NB - 1, bz + 1); j++)
                for (int i = Mathf.Max(0, bx - 1); i <= Mathf.Min(NB - 1, bx + 1); i++) active[j * NB + i] = true;
        }

        // ------------------------------------------------------------------ the window following you

        static readonly Unity.Profiling.ProfilerMarker mFollow = new("RiverWater.Follow"), mStep = new("RiverWater.Step"), mMeasure = new("RiverWater.Measure"),
            mDraw = new("RiverWater.Draw"), mFlecks = new("RiverWater.Flecks");

        /// <summary>(tests) false: the water's steps run on the main thread in the frame, the old way.</summary>
        public static bool Threaded = true;
        System.Threading.Tasks.Task stepping;

        // (Dec 3 2026, getting ready for VR: by a river the frame waited 28 ms for the water's steps, on a hill over a lake 170 ms)
        // the frame never waits for more than the part-step being done: asked to stop, the steps left are owed to the next frame
        // (the water runs a little slow rather than the frame)
        volatile bool stopAsk;
        /// <summary>(tests) false: a frame waits for the water's steps to finish (OLD_WATER_WAIT=1, the way before Dec 12 2026).</summary>
        public static bool NoWait = System.Environment.GetEnvironmentVariable("OLD_WATER_WAIT") != "1";
        /// <summary>(tests) frames the water's work was left for the next one, its steps still running.</summary>
        public static int WaitsSkipped;
        int skippedRun;
        int owedSteps, owedSub; float owedDt;
        /// <summary>(tests) false: the frame waits for all of the water's steps, however long.</summary>
        public static bool CutShort = true;
        /// <summary>(tests) how many times the steps were cut short for the frame.</summary>
        public static int Cuts;

        void RunSteps(int due)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            for (int d = 0; d < due; d++)
            {
                if (owedSub == 0)
                {
                    owedSub = Mathf.Clamp(Mathf.CeilToInt(StepDt * Mathf.Sqrt(2f * G * Mathf.Max(hMax, 0.1f)) / (0.45f * C)), 1, 8);
                    owedDt = StepDt / owedSub;
                }
                while (owedSub > 0)
                {
                    if (stopAsk && sw.Elapsed.TotalMilliseconds > 0.5) { owedSteps = due - d; Cuts++; StepMs = sw.Elapsed.TotalMilliseconds; return; }
                    Step(owedDt); owedSub--;
                }
                Steps++;
            }
            owedSteps = 0;
            StepMs = sw.Elapsed.TotalMilliseconds;
        }

        /// <summary>Wait for the steps running on the other core (before the water's read or changed here).</summary>
        void Join()
        {
            if (stepping == null) return;
            try
            {
                // (a moment's grace: mostly they're done, or nearly)
                if (CutShort && !stepping.Wait(1)) stopAsk = true;
                stepping.Wait();
            }
            catch (System.Exception e) { Debug.LogException(e); }
            stopAsk = false;
            stepping = null;
        }

        /// <summary>The water still, no steps running (before it's saved, moved or cleared).</summary>
        public static void Settle() { if (Instance != null) Instance.Join(); }

        void Update()
        {
            if (!WorldGen.Generated || WorldGen.Busy || far.Count == 0) return;
            var cam = TuftRenderer.ActiveCamera();
            if (cam == null) return;
            Vector3 eye = cam.transform.position;
            var all = System.Diagnostics.Stopwatch.StartNew();
            long tp = FPSBase.Core.LagParts.T();
            // (the last frame's steps, run alongside it on another core, done before anything here reads the water)
            // (Dec 12 2026, "the frames should stay at bare minimum 60fps") its steps not done on the other core yet: they're asked to stop and the
            // water's left as it is this frame, not waited for (18 to 60 ms frames, waiting for a long step); it carries on next frame
            // (two frames at most: past that it's waited for, so the water never stands still on the screen or stops following you)
            if (NoWait && stepping != null && !stepping.IsCompleted && skippedRun < 2) { stopAsk = true; WaitsSkipped++; skippedRun++; return; }
            skippedRun = 0;
            mStep.Begin(); Join(); mStep.End();
            Part(0, ref tp);
            ApplyRemote(); // (a friend's water)
            DigSite.Soft(true); // (the water's own work on the ground: drawn a few times a second, not every frame)
            try { Erode(); // (what the water wore off the loose dirt last step)
            SiltStep(Time.deltaTime, false, true); } // (and what it's carrying)
            finally { DigSite.Soft(false); }
            FPSBase.City.Culvert.Refresh(); SetPipes();
            Part(1, ref tp);
            mFollow.Begin(); Follow(eye); Part(2, ref tp); Resample(3000); mFollow.End();
            Part(3, ref tp);
            mMeasure.Begin(); Measure(); mMeasure.End();
            Part(4, ref tp);
            mDraw.Begin(); Draw(eye); mDraw.End();
            Part(5, ref tp);
            mFlecks.Begin(); Flecks(eye, Time.deltaTime); Stones(eye); mFlecks.End();
            Part(6, ref tp);
            if ((drownTick -= Time.deltaTime) <= 0f)
            {
                drownTick = 1f;
                foreach (var s in DigSite.All)
                    if (s != null && s.countryTile && s.Live && (s.transform.position - eye).sqrMagnitude < 150f * 150f) s.DrownTufts();
            }
            // (last: from here to the next frame's start the water's being stepped on the other core)
            acc = Mathf.Min(acc + Time.deltaTime, 0.2f);
            int due = 0;
            while (acc >= StepDt) { acc -= StepDt; due++; }
            due = Mathf.Min(due + owedSteps, 6); // (what was cut short last frame; never more than 0.2 s behind)
            if (due > 0)
            {
                if (Threaded) stepping = System.Threading.Tasks.Task.Run(() => RunSteps(due));
                else RunSteps(due);
            }
            Part(7, ref tp);
            double allMs = all.Elapsed.TotalMilliseconds;
            FPSBase.Core.LagParts.WaterMs += allMs;
            if (allMs > 5.0)
            {
                // (for the lag log: what the slow frame's water time was)
                var sb = new System.Text.StringBuilder();
                for (int k = 0; k < PartNames.Length; k++) if (partNow[k] > 1.0) sb.Append(sb.Length > 0 ? ", " : "").Append(PartNames[k]).Append(' ').Append(partNow[k].ToString("0.0"));
                FPSBase.Core.LagParts.WaterWhat = sb.ToString();
            }
            System.Array.Clear(partNow, 0, partNow.Length);
        }

        /// <summary>(Dec 2 2026, "still getting hitching ... when driving": the log's slow frames were 20-48 ms of river water, with nothing
        /// to say which part) the frame's water work in parts, for the lag log and the tests: totals, and the worst frame of each.</summary>
        public static readonly string[] PartNames = { "waiting for its steps", "wear and silt", "the window following you", "ground read again", "measuring", "drawing", "flecks and stones", "the rest" };
        public static readonly double[] PartMs = new double[8], PartWorst = new double[8];
        static readonly double[] partNow = new double[8];
        static void Part(int k, ref long t0)
        {
            double ms = FPSBase.Core.LagParts.Since(t0);
            PartMs[k] += ms; partNow[k] += ms; if (ms > PartWorst[k]) PartWorst[k] = ms;
            t0 = FPSBase.Core.LagParts.T();
        }

        /// <summary>(tests) put the window round a point now, everything in it read in.</summary>
        public static void Place(Vector3 at)
        {
            var w = Instance;
            if (w == null) return;
            w.Join();
            w.Follow(at);
            for (int i = 0; i < NC * NC; i++) w.ReadyOne();
            w.Resample(1 << 20);
        }

        /// <summary>(tests) run the water on for a while (seconds of it).</summary>
        public static void Run(float seconds)
        {
            var w = Instance;
            if (w == null) return;
            w.Join();
            w.testRun = true;
            FPSBase.City.Culvert.Refresh(true); w.SetPipes(true);
            for (float t = 0f; t < seconds; t += StepDt)
            {
                if (t < seconds - 5f && t + StepDt >= seconds - 5f) System.Array.Clear(w.edgeOut, 0, w.edgeOut.Length); // (how much gets past: over the last few seconds)
                int n = Mathf.Clamp(Mathf.CeilToInt(StepDt * Mathf.Sqrt(2f * G * Mathf.Max(w.hMax, 0.1f)) / (0.45f * C)), 1, 8);
                for (int s = 0; s < n; s++) w.Step(StepDt / n);
                w.Erode();
                w.SiltStep(StepDt, false);
                w.Resample(1 << 20);
            }
            w.SiltStep(0f, true);
            w.testRun = false;
            w.Measure(Mathf.Min(5f, seconds), true);
        }

        void Follow(Vector3 eye)
        {
            var c = new Vector2Int(Mathf.FloorToInt(eye.x / ChunkM), Mathf.FloorToInt(eye.z / ChunkM));
            var o = c - new Vector2Int(NC / 2, NC / 2);
            // (the window moving and a piece read in aren't done in the one frame)
            if (!placed || o != origin) { bool first = !placed; Move(o); if (!first) return; }
            ReadyOne();
        }

        /// <summary>The window moves: what's still in it kept, what's left behind put away (kept as it is where it was changed).</summary>
        /// <summary>The frame the window last moved in (a slow step: other work as you move waits a frame).</summary>
        public static int MovedFrame = -1;
        void Move(Vector2Int o)
        {
            MovedFrame = Time.frameCount; long mv0 = FPSBase.Core.LagParts.T();
            try { MoveCore(o); } finally { DigSite.MovingWork(FPSBase.Core.LagParts.Since(mv0)); }
        }
        float[] mvG, mvH, mvFx, mvFz, mvE;
        static float[] Kept(ref float[] to, float[] from) { if (to == null || to.Length != from.Length) to = new float[from.Length]; System.Array.Copy(from, to, from.Length); return to; }
        void MoveCore(Vector2Int o)
        {
            // (Dec 4 2026: kept copies, not new ones each move: five big lists of garbage a move, and a memory clean-up in the same frame)
            var oldG = Kept(ref mvG, g); var oldH = Kept(ref mvH, h); var oldFx = Kept(ref mvFx, fx); var oldFz = Kept(ref mvFz, fz);
            var oldE = Kept(ref mvE, erod);
            System.Array.Clear(erod, 0, erod.Length); System.Array.Clear(wear, 0, wear.Length); washList.Clear();
            var oldReady = (bool[])ready.Clone();
            var oldO = origin; bool was = placed;
            // the pieces leaving
            if (was)
                for (int cj = 0; cj < NC; cj++)
                    for (int ci = 0; ci < NC; ci++)
                    {
                        var key = oldO + new Vector2Int(ci, cj);
                        if (InWindow(key, o) || !oldReady[cj * NC + ci]) continue;
                        PutAway(key, ci, cj, oldG, oldH);
                    }
            System.Array.Clear(h, 0, h.Length); System.Array.Clear(fx, 0, fx.Length); System.Array.Clear(fz, 0, fz.Length);
            for (int i = 0; i < g.Length; i++) g[i] = 1e4f;
            System.Array.Clear(ready, 0, ready.Length); System.Array.Clear(active, 0, active.Length);
            origin = o; placed = true;
            dirty.Clear(); System.Array.Clear(dirtyMark, 0, dirtyMark.Length);
            // the pieces staying: their water and ground just as they were
            if (was)
                for (int cj = 0; cj < NC; cj++)
                    for (int ci = 0; ci < NC; ci++)
                    {
                        var key = o + new Vector2Int(ci, cj);
                        int oi = key.x - oldO.x, oj = key.y - oldO.y;
                        if (oi < 0 || oj < 0 || oi >= NC || oj >= NC || !oldReady[oj * NC + oi]) continue;
                        int dx = (oi - ci) * ChunkCells, dz = (oj - cj) * ChunkCells;
                        for (int z = cj * ChunkCells; z < (cj + 1) * ChunkCells; z++)
                            for (int x = ci * ChunkCells; x < (ci + 1) * ChunkCells; x++)
                            {
                                int a = I(x, z), b = I(x + dx, z + dz);
                                g[a] = oldG[b]; h[a] = oldH[b]; fx[a] = oldFx[b]; fz[a] = oldFz[b]; erod[a] = oldE[b];
                            }
                        ready[cj * NC + ci] = true;
                    }
            for (int z = 0; z < N; z++) for (int x = 0; x < N; x++) if (h[I(x, z)] > Wet) Activate(x, z);
            FindInlets();
            RingGround();
            FarShown();
        }

        static bool InWindow(Vector2Int key, Vector2Int o) => key.x >= o.x && key.y >= o.y && key.x < o.x + NC && key.y < o.y + NC;

        /// <summary>One piece of the window not read in yet: its ground, and its water (as it was left, or as the river runs).</summary>
        void ReadyOne()
        {
            int best = -1; float bd = float.MaxValue;
            var cam = TuftRenderer.ActiveCamera();
            Vector2 eye = cam != null ? new Vector2(cam.transform.position.x, cam.transform.position.z) : new Vector2((origin.x + NC / 2f) * ChunkM, (origin.y + NC / 2f) * ChunkM);
            for (int i = 0; i < NC * NC; i++)
            {
                if (ready[i]) continue;
                var c = new Vector2((origin.x + i % NC + 0.5f) * ChunkM, (origin.y + i / NC + 0.5f) * ChunkM);
                float d = (c - eye).sqrMagnitude;
                if (d < bd) { bd = d; best = i; }
            }
            if (best < 0) return;
            int ci = best % NC, cj = best / NC;
            var key = origin + new Vector2Int(ci, cj);
            pieces.TryGetValue(key, out var pc);
            // where there's no dig ground the hills as drawn, read for the whole piece at once the first time one's wanted
            // (asked point by point they cost a few thousandths of a second a piece)
            bool drawn = false;
            for (int z = cj * ChunkCells; z < (cj + 1) * ChunkCells; z++)
                for (int x = ci * ChunkCells; x < (ci + 1) * ChunkCells; x++)
                {
                    int i = I(x, z);
                    float wx = CellX(x), wz = CellZ(z);
                    if (!SiteGround(wx, wz, out g[i]))
                    {
                        if (!drawn)
                        {
                            drawn = true;
                            System.Array.Clear(pieceGot, 0, pieceGot.Length);
                            LowPolyTerrain.DrawnHeights(CellX(ci * ChunkCells), CellZ(cj * ChunkCells), C, ChunkCells, pieceH, pieceGot);
                        }
                        int lx = x - ci * ChunkCells, lz = z - cj * ChunkCells;
                        g[i] = pieceGot[lz, lx] ? pieceH[lz, lx] : 1e4f;
                    }
                    erod[i] = Soft(wx, wz);
                    h[i] = pc != null && pc.stored != null ? pc.stored[(z - cj * ChunkCells) * ChunkCells + (x - ci * ChunkCells)] : Natural(wx, wz, g[i]);
                    if (g[i] > OffMap) h[i] = 0f;
                    fx[i] = fz[i] = 0f;
                    if (h[i] > Wet) Activate(x, z);
                }
            if (pc != null) { pc.stored = null; pc.kept = false; pc.changed = 1f; }
            ready[best] = true;
            // the ground just outside the window, along this piece only (the rest of it hasn't changed)
            for (int t = 0; t < ChunkCells; t++)
            {
                int x = ci * ChunkCells + t, z = cj * ChunkCells + t;
                if (cj == 0) SetRing(x, -1, x, 0);
                if (cj == NC - 1) SetRing(x, N, x, N - 1);
                if (ci == 0) SetRing(-1, z, 0, z);
                if (ci == NC - 1) SetRing(N, z, N - 1, z);
            }
            FindInlets();
            FarShown();
        }

        /// <summary>The ground just outside the window (where water runs out of it).</summary>
        void RingGround()
        {
            for (int t = -1; t <= N; t++)
            {
                SetRing(t, -1, t, 0); SetRing(t, N, t, N - 1); SetRing(-1, t, 0, t); SetRing(N, t, N - 1, t);
            }
        }

        void SetRing(int x, int z, int ix, int iz)
        {
            if (ix < 0 || iz < 0 || ix >= N || iz >= N) return;
            int i = I(x, z);
            g[i] = ReadyAt(ix, iz) ? Ground(CellX(x), CellZ(z)) : 1e4f;
        }

        /// <summary>A piece left behind: kept as it is if its water was changed from how the river runs, else let go.</summary>
        void PutAway(Vector2Int key, int ci, int cj, float[] gg, float[] hh)
        {
            int changedCells = 0;
            var st = new float[ChunkCells * ChunkCells];
            for (int z = 0; z < ChunkCells; z++)
                for (int x = 0; x < ChunkCells; x++)
                {
                    int i = I(ci * ChunkCells + x, cj * ChunkCells + z);
                    float d = hh[i];
                    st[z * ChunkCells + x] = d;
                    float n = Natural(CellX(ci * ChunkCells + x), CellZ(cj * ChunkCells + z), gg[i]);
                    if (Mathf.Abs(d - n) > 0.2f || (d > 0.05f) != (n > 0.05f)) changedCells++;
                }
            pieces.TryGetValue(key, out var pc);
            if (changedCells > 30)
            {
                pc ??= pieces[key] = new Piece { key = key };
                pc.stored = st; pc.kept = true;
            }
            else if (pc != null)
            {
                if (pc.go != null) { Destroy(pc.mesh); Destroy(pc.go); }
                pieces.Remove(key);
            }
        }

        /// <summary>(tests) false: a river's fed its whole flow again wherever its middle line comes back into the window (the way before Dec 10 2026).</summary>
        // (Dec 11 2026: off. With it on, a river's channel poking out past the window's edge let its water run out there and it wasn't fed
        // again where it came back: the river below read dry, its far-off water wasn't drawn and a boat there sat on the bed)
        public static bool OnlyRealExits = System.Environment.GetEnvironmentVariable("REALEXITS") == "1";

        void FindInlets()
        {
            inlets.Clear(); outlets.Clear();
            var rivers = WorldGen.Rivers;
            if (passing.Length != rivers.Count) { passing = new float[rivers.Count]; for (int r = 0; r < passing.Length; r++) passing[r] = 1f; belowFrom = new int[rivers.Count]; }
            float x0 = origin.x * ChunkM + 1f, z0 = origin.y * ChunkM + 1f, x1 = x0 + N * C - 2f, z1 = z0 + N * C - 2f;
            bool Inside(Vector3 p)
            {
                if (p.x < x0 || p.z < z0 || p.x > x1 || p.z > z1) return false;
                return ReadyAt(Mathf.FloorToInt((p.x - origin.x * ChunkM) / C), Mathf.FloorToInt((p.z - origin.y * ChunkM) / C));
            }
            for (int r = 0; r < rivers.Count; r++)
            {
                var path = rivers[r].path;
                bool inPrev = false, left = true; int lastOut = -1;
                // (Dec 10 2026, "spots where the banks are not high enough and it floods when you get close") a river winding just past the
                // window's edge and back: its middle line went out, but its channel and its water never left the window. It was fed its
                // whole flow again where it came back in, so it ran twice the river (a metre deeper) and over its banks. Fed again only
                // where it really went out (further than its own width past the edge) and came back
                float clear = OnlyRealExits ? rivers[r].halfWidth + 4f : 0f;
                for (int j = 0; j < path.Count; j++)
                {
                    bool inNow = Inside(path[j]);
                    if (!inNow && !left)
                    {
                        var pp = path[j];
                        bool inRect = pp.x >= x0 && pp.z >= z0 && pp.x <= x1 && pp.z <= z1;
                        if (inRect || pp.x < x0 - clear || pp.z < z0 - clear || pp.x > x1 + clear || pp.z > z1 + clear) left = true; // (in the window but a piece not read in yet: no water there either)
                    }
                    if (inNow && !inPrev && !left) { inPrev = inNow; continue; }
                    if (inNow) left = false;
                    if (inNow && !inPrev)
                    {
                        // comes in here (or starts here: a creek's spring)
                        var cells = new List<int>();
                        float rad = Mathf.Max(rivers[r].halfWidth * 0.8f, 0.8f);
                        int cx = Mathf.FloorToInt((path[j].x - origin.x * ChunkM) / C), cz = Mathf.FloorToInt((path[j].z - origin.y * ChunkM) / C);
                        int rc = Mathf.CeilToInt(rad / C);
                        for (int z = cz - rc; z <= cz + rc; z++)
                            for (int x = cx - rc; x <= cx + rc; x++)
                            {
                                if (x < 0 || z < 0 || x >= N || z >= N || !ReadyAt(x, z)) continue;
                                float dx = CellX(x) - path[j].x, dz = CellZ(z) - path[j].z;
                                if (dx * dx + dz * dz <= rad * rad) cells.Add(I(x, z));
                            }
                        if (cells.Count == 0) { inPrev = inNow; continue; }
                        inlets.Add(new Inlet { river = r, cells = cells, flow = rivers[r].flow * UpstreamPassing(r, j), flow0 = rivers[r].flow, at = j });
                        foreach (int c in cells) Activate(c % S - 1, c / S - 1);
                    }
                    if (!inNow && inPrev) lastOut = j;
                    inPrev = inNow;
                }
                if (lastOut >= 0)
                {
                    outlets.Add(new Outlet { river = r, index = lastOut, at = new Vector2(path[lastOut].x, path[lastOut].z), radius = rivers[r].halfWidth + 10f });
                    belowFrom[r] = lastOut;
                }
                else belowFrom[r] = int.MaxValue;
            }
        }

        // ------------------------------------------------------------------ the water running

        /// <summary>(tests) false: the water's step on one core.</summary>
        public static bool ManyCores = true;
        static readonly System.Threading.Tasks.ParallelOptions stepCores = new() { MaxDegreeOfParallelism = Mathf.Clamp(System.Environment.ProcessorCount / 2 - 1, 1, 6) };
        float[] rowMax = new float[0]; List<int>[] rowWash = new List<int>[0];
        bool spreadRows;
        /// <summary>One pass of the step, a row of blocks at a time: rows on several cores when there's enough water to be worth it
        /// (each pass only writes its own squares and reads what the pass before left).</summary>
        void Rows(System.Action<int> row)
        {
            if (spreadRows) System.Threading.Tasks.Parallel.For(0, NB, stepCores, row);
            else for (int bz = 0; bz < NB; bz++) row(bz);
        }

        void Step(float dt)
        {
            int nActive = 0;
            float c2 = C * C;
            // water coming in where the rivers and creeks run into the window
            foreach (var inl in inlets)
            {
                float add = inl.flow * dt / (inl.cells.Count * c2);
                foreach (int i in inl.cells) h[i] += add;
            }
            // the edge squares just outside: as deep as the square inside them (water runs out over the edge, never in)
            for (int t = 0; t < N; t++)
            {
                h[I(t, -1)] = h[I(t, 0)]; h[I(t, N)] = h[I(t, N - 1)]; h[I(-1, t)] = h[I(0, t)]; h[I(N, t)] = h[I(N - 1, t)];
            }
            // (Nov 28 2026, "at the edge of the map the water just like spikes up sometimes") past the map's edge there's no ground (it reads
            // as 10 km up): no water stands there. A square there that took the depth of the one inside it was drawn 10 km high
            for (int t = -1; t <= N; t++)
            {
                int a = I(t, -1), b = I(t, N), c = I(-1, t), d = I(N, t);
                if (g[a] > OffMap) h[a] = 0f; if (g[b] > OffMap) h[b] = 0f; if (g[c] > OffMap) h[c] = 0f; if (g[d] > OffMap) h[d] = 0f;
            }
            // 1: the flow across each side of each square (pushed by the slope of the water's top, held back by the ground)
            for (int b = 0; b < NB * NB; b++) if (active[b]) nActive++;
            spreadRows = ManyCores && nActive >= 16 && stepCores.MaxDegreeOfParallelism > 1;
            Rows(bz =>
            {
                for (int bx = 0; bx < NB; bx++)
                {
                    int b = bz * NB + bx;
                    if (!active[b]) continue;
                    for (int z = bz * Blk; z < bz * Blk + Blk; z++)
                    {
                        int row = (z + 1) * S + 1;
                        for (int x = bx * Blk; x < bx * Blk + Blk; x++)
                        {
                            int i = row + x;
                            fx[i] = Face(i, i + 1, fx[i], dt);
                            fz[i] = Face(i, i + S, fz[i], dt);
                            if (x == N - 1 && fx[i] < 0f) fx[i] = 0f;   // (never in from outside)
                            if (z == N - 1 && fz[i] < 0f) fz[i] = 0f;
                            if (x == 0) { float f = Face(i - 1, i, fx[i - 1], dt); fx[i - 1] = Mathf.Min(0f, f); }
                            if (z == 0) { float f = Face(i - S, i, fz[i - S], dt); fz[i - S] = Mathf.Min(0f, f); }
                        }
                    }
                }
            });
            ActiveBlocks = nActive;
            // 2: no square gives more water than it has
            Rows(bz =>
            {
                for (int bx = 0; bx < NB; bx++)
                {
                    if (!active[bz * NB + bx]) continue;
                    for (int z = bz * Blk; z < bz * Blk + Blk; z++)
                    {
                        int row = (z + 1) * S + 1;
                        for (int x = bx * Blk; x < bx * Blk + Blk; x++)
                        {
                            int i = row + x;
                            float o = Mathf.Max(0f, fx[i]) + Mathf.Max(0f, -fx[i - 1]) + Mathf.Max(0f, fz[i]) + Mathf.Max(0f, -fz[i - S]);
                            float v = h[i] * c2;
                            k[i] = o * dt > v ? v / (o * dt) : 1f;
                        }
                    }
                }
            });
            Rows(bz =>
            {
                for (int bx = 0; bx < NB; bx++)
                {
                    if (!active[bz * NB + bx]) continue;
                    for (int z = bz * Blk; z < bz * Blk + Blk; z++)
                    {
                        int row = (z + 1) * S + 1;
                        for (int x = bx * Blk; x < bx * Blk + Blk; x++)
                        {
                            int i = row + x;
                            float f = fx[i]; fx[i] = f * (f > 0f ? k[i] : (x == N - 1 ? 1f : k[i + 1]));
                            f = fz[i]; fz[i] = f * (f > 0f ? k[i] : (z == N - 1 ? 1f : k[i + S]));
                            if (x == 0) fx[i - 1] *= k[i];
                            if (z == 0) fz[i - S] *= k[i];
                        }
                    }
                }
            });
            // 3: the water in each square, and which blocks have any
            if (rowMax.Length != NB) { rowMax = new float[NB]; rowWash = new List<int>[NB]; for (int q = 0; q < NB; q++) rowWash[q] = new List<int>(); }
            Rows(bz =>
            {
                float hm = 0f; var wash = rowWash[bz];
                for (int bx = 0; bx < NB; bx++)
                {
                    int b = bz * NB + bx;
                    if (!active[b]) { wet[b] = false; continue; }
                    bool any = false;
                    for (int z = bz * Blk; z < bz * Blk + Blk; z++)
                    {
                        int row = (z + 1) * S + 1;
                        for (int x = bx * Blk; x < bx * Blk + Blk; x++)
                        {
                            int i = row + x;
                            float d = h[i] + dt * (fx[i - 1] - fx[i] + fz[i - S] - fz[i]) / c2;
                            if (d < 1e-4f) d = 0f;
                            h[i] = d;
                            if (d > 0.03f && erod[i] > 0f) Wear(i, d, dt, wash);
                            if (d > Wet) any = true;
                            if (d > hm) hm = d;
                            if (x == 0) edgeOut[i - 1] += -fx[i - 1] * dt;
                            if (z == 0) edgeOut[i - S] += -fz[i - S] * dt;
                            if (x == N - 1) edgeOut[i + 1] += fx[i] * dt;
                            if (z == N - 1) edgeOut[i + S] += fz[i] * dt;
                        }
                    }
                    wet[b] = any;
                }
                rowMax[bz] = hm;
            });
            // (the rows' own lists and deepest water, put together in the rows' order: the same as one core's)
            float hmAll = 0f;
            for (int q = 0; q < NB; q++) { if (rowMax[q] > hmAll) hmAll = rowMax[q]; if (rowWash[q].Count > 0) { washList.AddRange(rowWash[q]); rowWash[q].Clear(); } }
            hMax = hmAll;
            // a block runs while it or one next to it has water; one that dries out and has none round it stops (still)
            for (int bz = 0; bz < NB; bz++)
                for (int bx = 0; bx < NB; bx++)
                {
                    bool on = false;
                    for (int j = Mathf.Max(0, bz - 1); j <= Mathf.Min(NB - 1, bz + 1) && !on; j++)
                        for (int i = Mathf.Max(0, bx - 1); i <= Mathf.Min(NB - 1, bx + 1); i++) if (wet[j * NB + i]) { on = true; break; }
                    int b = bz * NB + bx;
                    if (active[b] && !on)
                        for (int z = bz * Blk; z < bz * Blk + Blk; z++)
                            for (int x = bx * Blk; x < bx * Blk + Blk; x++) { int i = I(x, z); fx[i] = fz[i] = 0f; }
                    active[b] = on;
                }
            foreach (var inl in inlets) foreach (int i in inl.cells) Activate(i % S - 1, i / S - 1);
            if (pipes.Length > 0) PipeFlow(dt); // (the culverts)
        }

        float Face(int a, int b, float f, float dt)
        {
            float ga = g[a], gb = g[b], ea = ga + h[a], eb = gb + h[b];
            float hf = (ea > eb ? ea : eb) - (ga > gb ? ga : gb);
            if (hf <= 1e-3f) return 0f;
            f += dt * G * hf * (ea - eb);
            float v = (f < 0f ? -f : f) / (hf * C);
            return f / (1f + dt * Cf * v / hf);
        }

        /// <summary>How much of each river gets out of the window below you (a blocked river: little; below it, dry).</summary>
        void Measure(float dtOverride = -1f, bool nowOnly = false)
        {
            float dt = dtOverride > 0f ? dtOverride : Time.deltaTime;
            if (dt <= 0f) return;
            foreach (var o in outlets)
            {
                float sum = 0f;
                for (int t = -1; t <= N; t++)
                {
                    sum += Near(t, -1, o) + Near(t, N, o);
                    if (t >= 0 && t < N) sum += Near(-1, t, o) + Near(N, t, o);
                }
                float q = WorldGen.Rivers[o.river].flow;
                float frac = Mathf.Clamp01(sum / Mathf.Max(1e-3f, q * dt));
                passing[o.river] = nowOnly ? frac : Mathf.Lerp(passing[o.river], frac, 1f - Mathf.Exp(-dt / 4f));
            }
            System.Array.Clear(edgeOut, 0, edgeOut.Length);
            FarShown();
        }

        float Near(int x, int z, Outlet o)
        {
            float dx = CellX(x) - o.at.x, dz = CellZ(z) - o.at.y;
            return dx * dx + dz * dz <= o.radius * o.radius ? edgeOut[I(x, z)] : 0f;
        }

        // ------------------------------------------------------------------ the water far off

        static void BuildFar()
        {
            if (waterMat == null)
            {
                // (see-through a little: the stony bed shows in the shallows)
                waterMat = new Material(Shader.Find("HDRP/Lit")) { name = "River water" };
                waterMat.SetColor("_BaseColor", new Color(0.13f, 0.3f, 0.34f, 0.72f)); waterMat.SetFloat("_Smoothness", 0.95f);
                waterMat.SetFloat("_SurfaceType", 1f); waterMat.SetFloat("_BlendMode", 0f); waterMat.SetFloat("_ZWrite", 0f);
                try { UnityEngine.Rendering.HighDefinition.HDMaterial.ValidateMaterial(waterMat); } catch { }
            }
            var root = GameObject.Find("Generated Map");
            var rivers = WorldGen.Rivers;
            for (int r = 0; r < rivers.Count; r++)
            {
                var rv = rivers[r];
                var parts = new Dictionary<Vector2Int, (List<Vector3> v, List<Vector2> uv, List<int> t, int first)>();
                float along = 0f;
                for (int i = 0; i + 1 < rv.path.Count; i++)
                {
                    Vector3 a = rv.path[i], b = rv.path[i + 1];
                    a.y += rv.depth; b.y += rv.depth;
                    Vector3 d = b - a; d.y = 0f;
                    float len = d.magnitude;
                    if (len < 1e-3f) continue;
                    var key = new Vector2Int(Mathf.FloorToInt((a.x + b.x) * 0.5f / ChunkM), Mathf.FloorToInt((a.z + b.z) * 0.5f / ChunkM));
                    if (!parts.TryGetValue(key, out var p)) parts[key] = p = (new List<Vector3>(), new List<Vector2>(), new List<int>(), i);
                    float half = rv.halfWidth + (rv.creek ? 0.5f : 1.5f);
                    Vector3 side = new Vector3(d.z, 0f, -d.x) / len * half;
                    // (a little past each end so the pieces overlap: no gaps where it bends)
                    Vector3 ext = d / len * 0.6f;
                    int n0 = p.v.Count;
                    p.v.Add(a - ext - side); p.v.Add(a - ext + side); p.v.Add(b + ext + side); p.v.Add(b + ext - side);
                    p.uv.Add(new Vector2(0f, along)); p.uv.Add(new Vector2(1f, along)); p.uv.Add(new Vector2(1f, along + len)); p.uv.Add(new Vector2(0f, along + len));
                    p.t.AddRange(new[] { n0, n0 + 2, n0 + 1, n0, n0 + 3, n0 + 2 });
                    along += len;
                }
                foreach (var kv in parts)
                {
                    var mesh = new Mesh { name = $"River water {r} {kv.Key.x},{kv.Key.y}" };
                    mesh.SetVertices(kv.Value.v); mesh.SetUVs(0, kv.Value.uv); mesh.SetTriangles(kv.Value.t, 0);
                    mesh.RecalculateNormals(); mesh.RecalculateBounds();
                    var go = new GameObject(mesh.name);
                    if (root != null) go.transform.SetParent(root.transform, false);
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = waterMat; mr.shadowCastingMode = ShadowCastingMode.Off;
                    var f = new Far { river = r, first = kv.Value.first, go = go, key = kv.Key };
                    far.Add(f);
                    if (!farAt.TryGetValue(kv.Key, out var l)) farAt[kv.Key] = l = new List<Far>();
                    l.Add(f);
                }
            }
            passing = new float[rivers.Count]; for (int r = 0; r < passing.Length; r++) passing[r] = 1f;
            belowFrom = new int[rivers.Count]; for (int r = 0; r < belowFrom.Length; r++) belowFrom[r] = int.MaxValue;
        }

        /// <summary>Far-off water shows except in the window (run there), where water was left changed, and below a blocked river.</summary>
        void FarShown()
        {
            foreach (var f in far)
            {
                if (f.go == null) continue;
                bool hide = false;
                if (placed && InWindow(f.key, origin) && ready[(f.key.y - origin.y) * NC + (f.key.x - origin.x)]) hide = true;
                else if (pieces.TryGetValue(f.key, out var pc) && pc.kept && pc.go != null && pc.go.activeSelf) hide = true;
                else if (f.river < passing.Length && passing[f.river] < 0.3f && f.first >= belowFrom[f.river]) hide = true;
                else if (RemoteBlocked(f.river, f.first)) hide = true; // (below a friend's dam)
                if (f.go.activeSelf == hide) f.go.SetActive(!hide);
            }
        }

        // ------------------------------------------------------------------ drawing the water that's run

        readonly List<Vector3> mv = new(); readonly List<int> mt = new();
        readonly int[] vIndex = new int[(ChunkCells + 1) * (ChunkCells + 1)];
        int drawNext;

        void Draw(Vector3 eye)
        {
            // a few pieces a frame, the most changed and the nearest first
            for (int n = 0; n < 3; n++)
            {
                int best = -1; float bs = 0f;
                for (int q = 0; q < NC * NC; q++)
                {
                    int i = (drawNext + q) % (NC * NC);
                    if (!ready[i]) continue;
                    var key = origin + new Vector2Int(i % NC, i / NC);
                    pieces.TryGetValue(key, out var pc);
                    float ch = pc != null ? pc.changed : 1f;
                    if (ch > bs) { bs = ch; best = i; }
                }
                if (best < 0 || bs <= 0.004f) break;
                Build(best);
                drawNext = (best + 1) % (NC * NC);
            }
            // how much each piece has changed since it was last drawn
            for (int q = 0; q < NC * NC; q++)
            {
                if (!ready[q]) continue;
                var key = origin + new Vector2Int(q % NC, q / NC);
                if (!pieces.TryGetValue(key, out var pc)) { pieces[key] = pc = new Piece { key = key }; }
                pc.changed += ChangeIn(q);
            }
        }

        readonly float[] drawnH = new float[S * S];
        float ChangeIn(int q)
        {
            int ci = q % NC, cj = q / NC;
            float m = 0f;
            for (int z = cj * ChunkCells; z < (cj + 1) * ChunkCells; z += 3)
                for (int x = ci * ChunkCells; x < (ci + 1) * ChunkCells; x += 3)
                {
                    int i = I(x, z);
                    float d = Mathf.Abs(h[i] - drawnH[i]);
                    if (d > m) m = d;
                }
            return m * 0.5f;
        }

        void Build(int q)
        {
            int ci = q % NC, cj = q / NC;
            var key = origin + new Vector2Int(ci, cj);
            if (!pieces.TryGetValue(key, out var pc)) pieces[key] = pc = new Piece { key = key };
            pc.changed = 0f;
            mv.Clear(); mt.Clear();
            for (int i = 0; i < vIndex.Length; i++) vIndex[i] = -1;
            int x0 = ci * ChunkCells, z0 = cj * ChunkCells;
            float ox = origin.x * ChunkM + x0 * C, oz = origin.y * ChunkM + z0 * C;
            int V(int vx, int vz)
            {
                int vi = vz * (ChunkCells + 1) + vx;
                if (vIndex[vi] >= 0) return vIndex[vi];
                // the water's top at a corner: the wet squares round it
                float sum = 0f; int n = 0;
                for (int dz = -1; dz <= 0; dz++)
                    for (int dx = -1; dx <= 0; dx++)
                    {
                        int x = x0 + vx + dx, z = z0 + vz + dz;
                        if (x < -1 || z < -1 || x > N || z > N) continue;
                        int i = I(x, z);
                        if (h[i] > DrawMin && g[i] < OffMap) { sum += g[i] + h[i]; n++; }
                    }
                vIndex[vi] = mv.Count;
                // (a centimetre down: a corner's top is the wet squares' round it averaged, a hair over the dirt on a bump between them)
                mv.Add(new Vector3(ox + vx * C, n > 0 ? sum / n - DrawSink : 0f, oz + vz * C));
                return vIndex[vi];
            }
            for (int z = 0; z < ChunkCells; z++)
                for (int x = 0; x < ChunkCells; x++)
                {
                    int i = I(x0 + x, z0 + z);
                    drawnH[i] = h[i];
                    if (h[i] <= DrawMin) continue;
                    int a = V(x, z), b = V(x + 1, z), c = V(x, z + 1), d = V(x + 1, z + 1);
                    mt.Add(a); mt.Add(c); mt.Add(d); mt.Add(a); mt.Add(d); mt.Add(b);
                }
            if (mt.Count == 0)
            {
                if (pc.go != null) pc.go.SetActive(false);
                return;
            }
            if (pc.go == null)
            {
                pc.go = new GameObject($"River water (running) {key.x},{key.y}");
                pc.mesh = new Mesh { name = pc.go.name };
                pc.go.AddComponent<MeshFilter>().sharedMesh = pc.mesh;
                var mr = pc.go.AddComponent<MeshRenderer>(); mr.sharedMaterial = waterMat; mr.shadowCastingMode = ShadowCastingMode.Off;
            }
            pc.go.SetActive(true);
            pc.mesh.Clear();
            pc.mesh.SetVertices(mv); pc.mesh.SetTriangles(mt, 0);
            pc.mesh.RecalculateNormals(); pc.mesh.RecalculateBounds();
        }

        // ------------------------------------------------------------------ flecks on the top: which way it runs

        // (Dec 12 2026: 300, was 600; each one's water looked up every frame, 0.6 ms of it)
        const int MaxFlecks = 300;
        readonly Vector3[] fp = new Vector3[MaxFlecks]; readonly float[] fl = new float[MaxFlecks]; int nFlecks;
        readonly Matrix4x4[] fm = new Matrix4x4[MaxFlecks];
        readonly System.Random frng = new System.Random(7);

        /// <summary>Which way and how fast the water runs at a point in the window (zero outside it or where it's dry).</summary>
        public static Vector3 FlowAt(Vector3 p)
        {
            var w = Instance;
            if (w == null || !w.placed) return Vector3.zero;
            int x = Mathf.FloorToInt((p.x - w.origin.x * ChunkM) / C), z = Mathf.FloorToInt((p.z - w.origin.y * ChunkM) / C);
            if (x < 0 || z < 0 || x >= N || z >= N) return Vector3.zero;
            return w.Vel(I(x, z));
        }
        /// <summary>How deep the water is at a point in the window, and its top (false outside the window).</summary>
        public static bool DepthAt(Vector3 p, out float depth, out float top)
        {
            depth = 0f; top = 0f;
            var w = Instance;
            if (w == null || !w.placed) return false;
            int x = Mathf.FloorToInt((p.x - w.origin.x * ChunkM) / C), z = Mathf.FloorToInt((p.z - w.origin.y * ChunkM) / C);
            if (x < 0 || z < 0 || x >= N || z >= N || !w.ReadyAt(x, z)) return false;
            int i = I(x, z);
            depth = w.h[i]; top = w.g[i] + w.h[i];
            return true;
        }
        /// <summary>(tests) how much of a river gets past the window below you (1 all, 0 none).</summary>
        public static float Passing(int river) => river >= 0 && river < passing.Length ? passing[river] : 1f;
        /// <summary>(tests) is the far-off water of this river drawn at this point?</summary>
        public static bool FarShownAt(int river, Vector3 p)
        {
            var key = new Vector2Int(Mathf.FloorToInt(p.x / ChunkM), Mathf.FloorToInt(p.z / ChunkM));
            if (!farAt.TryGetValue(key, out var l)) return false;
            foreach (var f in l) if (f.river == river && f.go != null && f.go.activeSelf) return true;
            return false;
        }
        /// <summary>(tests) pieces of water kept as they were left.</summary>
        public static int KeptPieces { get { int n = 0; foreach (var p in pieces.Values) if (p.kept) n++; return n; } }

        Vector3 Vel(int i)
        {
            float d = h[i];
            if (d < 0.02f) return Vector3.zero;
            float vx = 0.5f * (fx[i - 1] + fx[i]) / (d * C), vz = 0.5f * (fz[i - S] + fz[i]) / (d * C);
            return new Vector3(Mathf.Clamp(vx, -6f, 6f), 0f, Mathf.Clamp(vz, -6f, 6f));
        }

        void Flecks(Vector3 eye, float dt)
        {
            if (fleckMesh == null)
            {
                fleckMesh = new Mesh { name = "Water fleck" };
                fleckMesh.SetVertices(new[] { new Vector3(-0.06f, 0f, -0.03f), new Vector3(0.05f, 0f, -0.04f), new Vector3(0.06f, 0f, 0.035f), new Vector3(-0.045f, 0f, 0.04f) });
                fleckMesh.SetTriangles(new[] { 0, 2, 1, 0, 3, 2 }, 0);
                fleckMesh.RecalculateNormals(); fleckMesh.RecalculateBounds();
                fleckMat = new Material(Shader.Find("HDRP/Lit")) { name = "Water fleck", enableInstancing = true };
                fleckMat.SetColor("_BaseColor", new Color(0.62f, 0.68f, 0.64f)); fleckMat.SetFloat("_Smoothness", 0.3f);
            }
            // new ones on running water near you
            for (int t = 0; t < 40 && nFlecks < MaxFlecks; t++)
            {
                float a = (float)frng.NextDouble() * 6.283f, r = 2f + (float)frng.NextDouble() * 38f;
                var p = new Vector3(eye.x + Mathf.Cos(a) * r, 0f, eye.z + Mathf.Sin(a) * r);
                if (!DepthAt(p, out float d, out float top) || d < 0.08f) continue;
                if (FlowAt(p).sqrMagnitude < 0.02f) continue;
                fp[nFlecks] = new Vector3(p.x, top, p.z); fl[nFlecks] = 4f + (float)frng.NextDouble() * 6f; nFlecks++;
                if (t > 4) break;
            }
            int n = 0;
            for (int i = 0; i < nFlecks; i++)
            {
                var v = FlowAt(fp[i]);
                fl[i] -= dt;
                if (fl[i] <= 0f || v.sqrMagnitude < 0.0004f || !DepthAt(fp[i], out float d, out float top) || d < 0.03f) { fp[i] = fp[nFlecks - 1]; fl[i] = fl[nFlecks - 1]; nFlecks--; i--; continue; }
                fp[i] += v * dt;
                fp[i].y = top + 0.015f;
                fm[n++] = Matrix4x4.TRS(fp[i], Quaternion.LookRotation(v.normalized == Vector3.zero ? Vector3.forward : v.normalized) * Quaternion.Euler(0f, 90f, 0f), Vector3.one * Mathf.Clamp01(fl[i]));
            }
            if (n > 0) Graphics.RenderMeshInstanced(new RenderParams(fleckMat) { shadowCastingMode = ShadowCastingMode.Off }, fleckMesh, 0, fm, n);
        }

        // ------------------------------------------------------------------ stones in the beds

        static readonly Dictionary<Vector2Int, List<Matrix4x4>> stones = new();
        // (the stones' numbers, the same order: a stone's number is the same on every game, from where it lies)
        static readonly Dictionary<Vector2Int, List<int>> stoneIds = new();
        static readonly List<Vector2Int> stoneDrop = new();
        float stoneTick;

        // (Nov 29 2026, "the rocks are not movable or simulated in the river beds") the bigger stones in a bed near you (or the machine
        // you're in) are real rocks, as the country's boulders are: shove them, roll them, dig them out and load them. The little ones
        // stay drawn (thousands of them), and go when the bed's dug.
        /// <summary>(tests) false: the bed's stones are only drawn (the old way).</summary>
        public static bool RealStones = true;
        /// <summary>Stones this big and up (their size, about their width, m) near you become real rocks.</summary>
        public static float RealSize = 0.34f;
        /// <summary>How near you they become real (m).</summary>
        public static float RealReach = 16f;
        /// <summary>A bed stone's rock number starts here (below zero, like the country's rocks; far below theirs).</summary>
        public const int BedIdBase = -1000000000;
        /// <summary>The bed stones made real (here or on a friend's game): never drawn again (one that's been dug out and sold stays gone).</summary>
        static readonly HashSet<int> realBed = new();
        static readonly HashSet<int> realNow = new();
        static float stoneR = -1f;
        public static int RealMade;
        static int BedId(Vector2Int k, int s) => BedIdBase - ((((k.x + 128) & 255) << 19) | (((k.y + 128) & 255) << 11) | (s & 2047));
        static Vector2Int BedChunk(int id) { int v = BedIdBase - id; return new Vector2Int(((v >> 19) & 255) - 128, ((v >> 11) & 255) - 128); }
        public static bool IsBedStone(int id) => id <= BedIdBase && id > BedIdBase - (1 << 27);
        /// <summary>(tests) the drawn stones, and their numbers.</summary>
        public static IEnumerable<(Vector3 at, float size, int id)> DrawnStones()
        {
            foreach (var kv in stones)
            {
                var ids = stoneIds.TryGetValue(kv.Key, out var l) ? l : null;
                for (int i = 0; i < kv.Value.Count; i++) yield return (kv.Value[i].GetColumn(3), kv.Value[i].lossyScale.x, ids != null && i < ids.Count ? ids[i] : 0);
            }
        }

        /// <summary>The big stones near the eye become real rocks, and the drawn copies of any that are real (made here or sent by a friend) go.</summary>
        void RealNear(Vector3 eye)
        {
            if (stoneR < 0f) stoneR = Mathf.Max(0.05f, Mathf.Min(stoneMesh.bounds.extents.x, stoneMesh.bounds.extents.z));
            realNow.Clear();
            foreach (var b in Boulder.All) if (b != null && IsBedStone(b.NetId)) { realNow.Add(b.NetId); realBed.Add(b.NetId); }
            int made = 0;
            var c = new Vector2Int(Mathf.FloorToInt(eye.x / ChunkM), Mathf.FloorToInt(eye.z / ChunkM));
            float r2 = RealReach * RealReach;
            var me = FPSBase.Vehicles.VehicleBase.LastDriven; Vector3 m = me != null && me.Occupied ? me.transform.position : eye;
            foreach (var kv in stones)
            {
                if (!stoneIds.TryGetValue(kv.Key, out var ids)) continue;
                bool near = Mathf.Abs(kv.Key.x - c.x) <= 1 && Mathf.Abs(kv.Key.y - c.y) <= 1;
                var l = kv.Value;
                for (int i = l.Count - 1; i >= 0; i--)
                {
                    int id = ids[i];
                    bool real = realNow.Contains(id);
                    if (!real && near && made < 6 && RealStones)
                    {
                        Vector3 p = l[i].GetColumn(3); float size = l[i].lossyScale.x;
                        float dx = p.x - eye.x, dz = p.z - eye.z, mx = p.x - m.x, mz = p.z - m.z;
                        if (size >= RealSize && (dx * dx + dz * dz < r2 || mx * mx + mz * mz < r2))
                        {
                            // (Dec 2026, "fix the rocks popping in like 5cm above the ground and resetting") exactly where and as the
                            // drawn one was, its foot down in the gravel: sat fast till it's dug round or shoved
                            float r = size * stoneR;
                            var rock = Boulder.CountryFrom(id, stoneMesh, new[] { stoneMat }, p, l[i].rotation, l[i].lossyScale, r, true);
                            if (rock != null) { real = true; realBed.Add(id); made++; RealMade++; }
                        }
                    }
                    if (real) { l.RemoveAt(i); ids.RemoveAt(i); }
                }
            }
            // playing alone: one left lying as it was, far behind you, is a drawn stone again (so a long drive down a river doesn't fill
            // the game with rocks). Moved, it stays real where it's been left
            if (!FPSBase.Net.NetSession.InSession)
            {
                drop.Clear();
                foreach (var b in Boulder.All)
                {
                    if (b == null || !IsBedStone(b.NetId) || b.Held) continue;
                    var k = BedChunk(b.NetId);
                    if (Mathf.Abs(k.x - c.x) <= 3 && Mathf.Abs(k.y - c.y) <= 3) continue;
                    Vector3 d = b.transform.position - b.Born; d.y = 0f;
                    if (d.sqrMagnitude < 0.05f * 0.05f) drop.Add(b);
                }
                foreach (var b in drop) { realBed.Remove(b.NetId); StonesChanged((BedChunk(b.NetId).x + 0.5f) * ChunkM, (BedChunk(b.NetId).y + 0.5f) * ChunkM); b.NetRemove(); }
            }
        }
        static readonly List<Boulder> drop = new();

        void Stones(Vector3 eye)
        {
            if (stoneMesh == null)
            {
                var nature = GameObject.Find("Nature");
                if (nature != null)
                    foreach (var mr in nature.GetComponentsInChildren<MeshRenderer>(true))
                        if (mr.name == "Boulder") { var mf = mr.GetComponent<MeshFilter>(); if (mf != null && mf.sharedMesh != null) { stoneMesh = mf.sharedMesh; stoneMat = new Material(mr.sharedMaterial) { enableInstancing = true }; break; } }
                if (stoneMesh == null) return;
            }
            if ((stoneTick -= Time.deltaTime) <= 0f)
            {
                stoneTick = 0.25f;
                var c = new Vector2Int(Mathf.FloorToInt(eye.x / ChunkM), Mathf.FloorToInt(eye.z / ChunkM));
                int made = 0;
                for (int j = c.y - 4; j <= c.y + 4 && made < 2; j++)
                    for (int i = c.x - 4; i <= c.x + 4 && made < 2; i++)
                    {
                        var k = new Vector2Int(i, j);
                        if (stones.ContainsKey(k)) continue;
                        var ids = new List<int>();
                        stones[k] = MakeStones(k, ids); stoneIds[k] = ids; made++;
                    }
                stoneDrop.Clear();
                foreach (var k in stones.Keys) if (Mathf.Abs(k.x - c.x) > 6 || Mathf.Abs(k.y - c.y) > 6) stoneDrop.Add(k);
                foreach (var k in stoneDrop) { stones.Remove(k); stoneIds.Remove(k); }
                RealNear(eye);
            }
            var rp = new RenderParams(stoneMat) { shadowCastingMode = ShadowCastingMode.Off };
            foreach (var l in stones.Values)
                for (int s = 0; s < l.Count; s += 1023)
                    Graphics.RenderMeshInstanced(rp, stoneMesh, 0, l, Mathf.Min(1023, l.Count - s), s);
        }

        /// <summary>(Dec 2026) Where bed stone `id` is drawn (as MakeStones lays it), for one a friend's game sent: null if it isn't one.</summary>
        static (Mesh, Material[], Vector3, Quaternion, Vector3)? StoneLook(int id)
        {
            if (!IsBedStone(id) || stoneMesh == null) return null;
            var k = BedChunk(id);
            int sn = 0;
            float x0 = k.x * ChunkM, z0 = k.y * ChunkM;
            var rng = new System.Random(k.x * 92821 ^ k.y * 68917 ^ 31);
            for (float z = z0; z < z0 + ChunkM; z += 1f)
                for (float x = x0; x < x0 + ChunkM; x += 1f)
                {
                    if (WorldGen.WaterEdge(x, z) > 0.6f) continue;
                    int n = rng.Next(3);
                    for (int s = 0; s < n; s++)
                    {
                        float px = x + (float)rng.NextDouble(), pz = z + (float)rng.NextDouble();
                        float size = 0.12f + (float)(rng.NextDouble() * rng.NextDouble()) * 0.5f;
                        var rot = Quaternion.Euler((float)rng.NextDouble() * 30f, (float)rng.NextDouble() * 360f, (float)rng.NextDouble() * 30f);
                        if (BedId(k, sn++) != id) continue;
                        float gy = Ground(px, pz);
                        if (gy > 1e3f) return null;
                        return (stoneMesh, new[] { stoneMat }, new Vector3(px, gy - size * 0.35f, pz), rot, new Vector3(size, size * 0.6f, size));
                    }
                }
            return null;
        }

        static List<Matrix4x4> MakeStones(Vector2Int k, List<int> ids)
        {
            var l = new List<Matrix4x4>();
            int sn = 0;
            float x0 = k.x * ChunkM, z0 = k.y * ChunkM;
            var rng = new System.Random(k.x * 92821 ^ k.y * 68917 ^ 31);
            for (float z = z0; z < z0 + ChunkM; z += 1f)
                for (float x = x0; x < x0 + ChunkM; x += 1f)
                {
                    float e = WorldGen.WaterEdge(x, z);
                    if (e > 0.6f) continue;
                    int n = rng.Next(3);
                    for (int s = 0; s < n; s++)
                    {
                        float px = x + (float)rng.NextDouble(), pz = z + (float)rng.NextDouble();
                        float size = 0.12f + (float)(rng.NextDouble() * rng.NextDouble()) * 0.5f;
                        var rot = Quaternion.Euler((float)rng.NextDouble() * 30f, (float)rng.NextDouble() * 360f, (float)rng.NextDouble() * 30f);
                        int id = BedId(k, sn++);
                        if (realBed.Contains(id)) continue; // (a real rock now, or gone)
                        float gy = Ground(px, pz);
                        if (gy > 1e3f) continue;
                        // (none where the bed's been dug out or filled in)
                        if (LowPolyTerrain.DrawnHeightAt(px, pz, out float dy) && Mathf.Abs(gy - dy) > 0.2f) continue;
                        l.Add(Matrix4x4.TRS(new Vector3(px, gy - size * 0.35f, pz), rot, new Vector3(size, size * 0.6f, size))); ids.Add(id);
                    }
                }
            return l;
        }

        float drownTick;

        /// <summary>The ground changed: the stones there are laid again.</summary>
        void LateUpdate()
        {
            // (cheap: a piece's stones are made again a while after the ground in it last changed)
            if (dirtyStones.Count == 0 || WorldGen.Busy) return;
            stoneDrop.Clear();
            foreach (var kv in dirtyStones) if (Time.time > kv.Value) stoneDrop.Add(kv.Key);
            foreach (var key in stoneDrop) { dirtyStones.Remove(key); stones.Remove(key); stoneIds.Remove(key); }
        }
        static readonly Dictionary<Vector2Int, float> dirtyStones = new();
        public static void StonesChanged(float x, float z) => dirtyStones[new Vector2Int(Mathf.FloorToInt(x / ChunkM), Mathf.FloorToInt(z / ChunkM))] = Time.time + 1f;

        // ------------------------------------------------------------------ the save

        const int Tag = 0x52544157; // "WATR"

        public static void Write(BinaryWriter w)
        {
            Settle();
            var w0 = Instance;
            var list = new List<(Vector2Int key, float[] d)>();
            foreach (var p in pieces.Values) if (p.kept && p.stored != null) list.Add((p.key, p.stored));
            if (w0 != null && w0.placed)
                for (int cj = 0; cj < NC; cj++)
                    for (int ci = 0; ci < NC; ci++)
                    {
                        if (!w0.ready[cj * NC + ci]) continue;
                        var key = w0.origin + new Vector2Int(ci, cj);
                        int changedCells = 0;
                        var st = new float[ChunkCells * ChunkCells];
                        for (int z = 0; z < ChunkCells; z++)
                            for (int x = 0; x < ChunkCells; x++)
                            {
                                int i = I(ci * ChunkCells + x, cj * ChunkCells + z);
                                st[z * ChunkCells + x] = w0.h[i];
                                float n = Natural(w0.CellX(ci * ChunkCells + x), w0.CellZ(cj * ChunkCells + z), w0.g[i]);
                                if (Mathf.Abs(w0.h[i] - n) > 0.2f || (w0.h[i] > 0.05f) != (n > 0.05f)) changedCells++;
                            }
                        if (changedCells > 30) list.Add((key, st));
                    }
            if (list.Count == 0) return;
            w.Write(Tag);
            w.Write(list.Count);
            foreach (var (key, d) in list)
            {
                w.Write(key.x); w.Write(key.y);
                foreach (float v in d) w.Write((ushort)Mathf.Clamp(Mathf.RoundToInt(v * 1000f), 0, 65535));
            }
        }

        public static void Read(BinaryReader r)
        {
            if (r.BaseStream.Position >= r.BaseStream.Length) return;
            long at = r.BaseStream.Position;
            if (r.ReadInt32() != Tag) { r.BaseStream.Position = at; return; }
            Settle();
            int n = r.ReadInt32();
            EnsureRunning();
            for (int k = 0; k < n; k++)
            {
                var key = new Vector2Int(r.ReadInt32(), r.ReadInt32());
                var d = new float[ChunkCells * ChunkCells];
                for (int i = 0; i < d.Length; i++) d[i] = r.ReadUInt16() / 1000f;
                if (!pieces.TryGetValue(key, out var pc)) pieces[key] = pc = new Piece { key = key };
                pc.stored = d; pc.kept = true; pc.changed = 1f;
            }
            if (Instance != null) Instance.placed = false; // (the window is read in again round you, from these)
        }
    }
}
