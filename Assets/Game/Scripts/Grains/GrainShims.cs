using System;
using System.Diagnostics;
using FPSBase.Mining;
using UnityEngine;

namespace FPSBase.Grains
{
    // The grain dirt (GrainSim.cs and Resources/Shaders/GrainSolver.compute) is Nakusp Logging's (github.com/dosocob/nakusp-logging,
    // docs/DIRT_NOTES.md), used with the owner's permission. It was written against Nakusp's own World / Soil / Boot / PerfStats;
    // these are those calls, answered by this game's DigSite.

    /// <summary>Launch switches for the grain dirt (Nakusp's Boot.Flag / Boot.Arg).</summary>
    public static class GrainArgs
    {
        static string[] args;
        static string[] Args => args ??= Environment.GetCommandLineArgs();
        public static bool Flag(string name) => Array.IndexOf(Args, name) >= 0;
        public static string Arg(string name) { int i = Array.IndexOf(Args, name); return i >= 0 && i + 1 < Args.Length ? Args[i + 1] : null; }

        static bool? on;
        /// <summary>
        /// Grain dirt on: always in the game (it's the dirt now, there's no setting). The test runner (batch mode) keeps the clod
        /// dirt unless a test sets this, or `-graindirt` / GRAINDIRT=1 is given; `-nograindirt` turns it off anywhere.
        /// </summary>
        public static bool GrainDirt
        {
            get => on ?? (!Flag("-nograindirt") && (!UnityEngine.Application.isBatchMode || Flag("-graindirt") || Environment.GetEnvironmentVariable("GRAINDIRT") == "1"));
            set => on = value;
        }
    }

    /// <summary>The soil kinds a grain can be: Nakusp's four (topsoil, clay, sand, gravel), from this game's dirt mix.</summary>
    public static class GrainSoil
    {
        public const int Topsoil = 0, Clay = 1, Sand = 2, Gravel = 3;
        public static readonly string[] Names = { "dirt", "clay", "sand", "gravel" };
        /// <summary>How a lump of each looks in the light (the grains' colour).</summary>
        public static readonly Color[] Tint = { new Color(0.36f, 0.25f, 0.16f), new Color(0.42f, 0.24f, 0.14f), new Color(0.62f, 0.52f, 0.33f), new Color(0.45f, 0.43f, 0.40f) };
        /// <summary>Nakusp stands the ground's loose dirt at the grain piles' own slopes, so a pile keeps its shape when its grains turn back into ground.</summary>
        public static void UseReferenceRepose() => GrainGround.ReferenceRepose();
        /// <summary>The soil a load of dirt mostly is.</summary>
        public static int KindOf(in MaterialLoad l)
        {
            float v = Mathf.Max(1e-6f, l.volume - l.rock), s = l.sand / v, g = l.gravel / v, c = l.clay / v;
            if (c >= 0.4f && c >= s && c >= g) return Clay;
            if (s >= 0.5f && s >= g) return Sand;
            if (g >= 0.5f) return Gravel;
            return Topsoil;
        }
        /// <summary>A grain's worth of dirt of this kind (m3), with this much gold.</summary>
        public static MaterialLoad Load(int kind, float vol, float gold)
        {
            switch (kind)
            {
                case Clay: return MaterialLoad.Mix(vol, gold, 0f, 0f, 1f);
                case Sand: return MaterialLoad.Mix(vol, gold, 1f, 0f, 0f);
                case Gravel: return MaterialLoad.Mix(vol, gold, 0f, 1f, 0f);
                default: return MaterialLoad.Mix(vol, gold, 0f, 0f, 0f);
            }
        }
    }

    /// <summary>The ground the grains lie on: the dig site the grain window is over (Nakusp's World).</summary>
    public static class GrainGround
    {
        static DigSite site;
        /// <summary>The dig site under the grains (the main one until a machine moves the window).</summary>
        public static DigSite Site { get => site != null ? site : DigSite.Instance; set => site = value; }
        public static float FC => Site != null ? Site.Cell : 0.125f;
        public static float MinX => Site != null ? Site.Origin.x : 0f;
        public static float MinZ => Site != null ? Site.Origin.z : 0f;
        // (Nov 28 2026: the countryside is dig ground in 28 m pieces now, so the grains' window often spans several: each point is
        // read off whichever ground holds it)
        static DigSite lastHeightSite;
        public static float Height(float x, float z)
        {
            var s = Site;
            if (s == null) return 0f;
            var p = new Vector3(x, 0f, z);
            if (!s.Contains(p))
            {
                if (lastHeightSite != null && lastHeightSite.Contains(p)) s = lastHeightSite;
                else { var o = DigSite.At(p); if (o != null && o.Contains(p)) s = lastHeightSite = o; else if (FPSBase.World.LowPolyTerrain.DrawnHeightAt(x, z, out float hy)) return hy; }
            }
            return s.SurfaceY(p);
        }
        static bool[] gridGot;
        /// <summary>(tests) false: every point of the grid read one by one with Height (the way before).</summary>
        public static bool GridRead = Environment.GetEnvironmentVariable("VR_OLD_DUMP") != "1";
        /// <summary>The ground at every point of a grid (x0 + x * step, z0 + z * step), x under n, rows r0 to r1, into `into[z * n + x]`:
        /// the same answers as Height for each, read off each dig ground's own points where the grid is its own.</summary>
        public static void Heights(float x0, float z0, float step, int n, int r0, int r1, float[] into)
        {
            if (gridGot == null || gridGot.Length < n * n) gridGot = new bool[n * n];
            Array.Clear(gridGot, r0 * n, (r1 - r0 + 1) * n);
            var s = Site;
            if (GridRead && s != null)
            {
                s.SurfaceGrid(x0, z0, step, n, r0, r1, into, gridGot);
                var all = DigSite.All;
                for (int i = 0; i < all.Count; i++) { var o = all[i]; if (o != null && o != s) o.SurfaceGrid(x0, z0, step, n, r0, r1, into, gridGot); }
            }
            for (int z = r0; z <= r1; z++) for (int x = 0; x < n; x++) { int k = z * n + x; if (!gridGot[k]) into[k] = Height(x0 + x * step, z0 + z * step); }
        }
        /// <summary>A ground point changed (world x, z): the grains re-read the ground there.</summary>
        public static event Action<float, float> OnFineCell;
        public static int HookEpoch;
        public static int DropWalk = 0;
        internal static void CellChanged(DigSite s, float x, float z) { if (s == Site || s.countryTile) OnFineCell?.Invoke(x, z); }

        /// <summary>Dirt handed back to the ground by grains (m3), and what fell outside it.</summary>
        public static float LooseFlushed, LooseLost;
        /// <summary>A grain at rest turns back into ground: its dirt (and gold) goes into the loose layer at `bottom`, split over the four ground points round it.</summary>
        public static void Land(Vector3 bottom, float vol, int kind, float gold)
        {
            var s = Site;
            if (s != null && !s.Contains(bottom)) { var o = DigSite.At(bottom); if (o != null && o.Contains(bottom)) s = o; }
            if (s == null || !s.Contains(bottom)) { LooseLost += vol; return; }
            LooseFlushed += vol;
            s.GrainLand(bottom, GrainSoil.Load(kind, vol, gold));
        }
        public static void DropLoose(Vector3 p, float vol, float radius, int kind) => Land(p, vol, kind, 0f);
        public static void DropLooseLowest(Vector3 p, float vol, int kind) => Land(p, vol, kind, 0f);

        static float reposeWas = -1f;
        /// <summary>Loose dirt stands at about 45 degrees (Nakusp's topsoil: the grain piles' own slope), so a heap of grains keeps its shape as it becomes ground.</summary>
        public static void ReferenceRepose()
        {
            foreach (var s in DigSite.All)
            {
                if (reposeWas < 0f) reposeWas = s.reposeAngle;
                s.reposeAngle = Mathf.Max(s.reposeAngle, 45f);
            }
        }
        /// <summary>Back to this game's own slopes (grain dirt switched off).</summary>
        public static void OwnRepose() { if (reposeWas < 0f) return; foreach (var s in DigSite.All) s.reposeAngle = reposeWas; }
    }

    /// <summary>Nakusp's timing counters: switched off here (the calls stay so the solver's code is as it was).</summary>
    public static class GrainPerf
    {
        public const int Step = 0, Ground = 1, Tools = 2, Subs = 3, Readback = 4, SettleRb = 5, DropLoose = 6, Draw = 14, ToolAcc = 15, Spawn = 16, Emit = 20, PushOut = 21, RefRows = 22, RefDirty = 23, UpLoop = 24, UpSet = 25;
        public static int PhysSteps, IdleSteps, RepeatUnit, RepeatN, SkipMask; public static long StepsTotal;
        public static bool SkipDraw, SkipSolve, NoChipShadow;
        public static void Ensure() { }
        /// <summary>(Dec 8 2026) ms spent in each part of the grain steps since the start (read by VrPerf): it was a no-op shim.</summary>
        public static readonly double[] Ms = new double[32];
        public static long T() => System.Diagnostics.Stopwatch.GetTimestamp();
        public static void Add(int slot, long t0) { if (slot >= 0 && slot < Ms.Length) Ms[slot] += (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency; }
    }
}
