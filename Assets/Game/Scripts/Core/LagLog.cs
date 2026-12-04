using FPSBase.Mining;
using FPSBase.Net;
using FPSBase.Vehicles;
using UnityEngine;

namespace FPSBase.Core
{
    /// <summary>Running totals (ms) of the big per-frame jobs, for the lag log's lines.</summary>
    public static class LagParts
    {
        public static double MapMs, WaterMs, CountryMs, GrassMs;
        /// <summary>(Nov 29 2026, "my frames dip to like 20 when digging") the dig's own jobs: the grains' steps and their drawing,
        /// the dig ground's frame work (settling, grass, clumps) and its redraw (pieces, levels, decor), the falling clods, the excavators' physics steps.</summary>
        public static double GrainStepMs, GrainDrawMs, SiteUpdMs, SiteLateMs, ClodMs, ExcavMs;
        /// <summary>(Nov 29 2026) the excavators' physics step in parts: steel kept off the piles, the bucket in the grains, the tracks, the dig's push back.</summary>
        public static double ExcavPilesMs, ExcavGrainMs, ExcavTrackMs, ExcavDigMs;
        /// <summary>(Nov 29 2026) the country's scenery trees and rocks made real round you (CountryNature).</summary>
        public static double NatureMs;
        /// <summary>(Nov 29 2026) the landscape dig ground's slowest step in the frame, if it was a slow one (for the lag log).</summary>
        public static string CountryWhat = "";
        /// <summary>(Dec 2 2026) the river water's frame in parts, if it was a slow one (for the lag log).</summary>
        public static string WaterWhat = "";
        public static long T() => System.Diagnostics.Stopwatch.GetTimestamp();
        public static double Since(long t0) => (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
    }

    /// <summary>(Nov 29 2026, "check the log": driving, the grass growing ahead and the dig ground being made landed in the same frames,
    /// 20-30 ms and 10-25 ms) the jobs done as you move into new ground take turns: one of them a frame. One that waited goes first next time.</summary>
    /// <summary>(Nov 29 2026, "bunny hopping at 24 fps": the grains took 5 ms a physics step on foot, nothing being dug) how many grains
    /// there are, how many awake, and how many of the steps since the last line had nothing to do.</summary>
    static class GrainsCount
    {
        static int idle0, steps0;
        public static string Now()
        {
            var g = FPSBase.Grains.GrainSim.I;
            if (g == null) return "";
            int idle = g.IdleSkips - idle0, steps = FPSBase.Grains.GrainPerf.PhysSteps - steps0;
            idle0 = g.IdleSkips; steps0 = FPSBase.Grains.GrainPerf.PhysSteps;
            return $"; grains {g.AliveCount} ({g.AwakeCount} awake), {idle} of {steps} grain steps idle since the last line, last step {g.StepMs:0.0} ms";
        }
    }

    public static class MoveJobs
    {
        public const int Country = 0, Grass = 1;
        /// <summary>(tests) false: the old way, each does its own whenever.</summary>
        public static bool Spread = true;
        static int frame = -1, owner = -1;
        static readonly int[] lastTurn = { -10, -10 }, lastAsked = { -10, -10 };
        /// <summary>May `who` do its work this frame? (Asking counts as wanting to.)</summary>
        public static bool Turn(int who)
        {
            if (!Spread) return true;
            int f = Time.frameCount, other = 1 - who;
            lastAsked[who] = f;
            if (frame == f) return owner == who;
            // the other wanted it last frame and didn't get it, and we did: it goes first
            if (lastAsked[other] == f - 1 && lastTurn[other] < f - 1 && lastTurn[who] == f - 1) return false;
            frame = f; owner = who; lastTurn[who] = f;
            return true;
        }
    }

    /// <summary>
    /// Writes the game's stutters to the log (Player.log): every frame that takes over 50 ms gets a line saying what
    /// went on in it (ground redrawn, physics steps, a memory clean-up, network messages), and every 30 seconds a
    /// summary of the frame rate. So a "it's laggy" can be pinned on what's really slow on that computer.
    /// </summary>
    // (Nov 29 2026, "i still get hitches running or driving fast") Unity's frame time comes a frame or two late (it's timed from
    // when frames reach the screen), so the line said what the frame *after* the slow one did: 63 ms frames whose parts came to 20.
    // Each frame's parts are kept for the last few frames now, and the slow one's are written. It runs straight after the
    // stopwatch's start (LagProbeEarly), so a frame's parts and its time are the same frame's.
    [DefaultExecutionOrder(-31999)]
    public class LagLog : MonoBehaviour
    {
        static LagLog inst;
        const float HitchMs = 50f, SummaryEvery = 30f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (inst != null || Application.isBatchMode) return;
            var go = new GameObject("Lag Log");
            DontDestroyOnLoad(go);
            inst = go.AddComponent<LagLog>();
            go.AddComponent<LagProbeEarly>();
            go.AddComponent<LagProbeLate>();
        }

        readonly FrameTiming[] ft = new FrameTiming[1];
        double sFixed, sPhys, sUpd, sRest, sGpu, sRender, wGpu; int nGpu;

        /// <summary>The graphics card's and the render thread's time for the latest frame it has (ms), -1 if it can't say.</summary>
        void Gpu(out double gpu, out double render)
        {
            gpu = -1; render = -1;
            FrameTimingManager.CaptureFrameTimings();
            if (FrameTimingManager.GetLatestTimings(1, ft) > 0) { gpu = ft[0].gpuFrameTime; render = ft[0].cpuRenderThreadFrameTime; }
        }

        static string Ms(double v) => v < 0 ? "n/a" : $"{v:0.0} ms";

        static string Setup()
        {
            string bat = SystemInfo.batteryStatus == BatteryStatus.Discharging ? $"ON BATTERY ({SystemInfo.batteryLevel * 100f:0}%)"
                : SystemInfo.batteryStatus == BatteryStatus.Unknown ? "mains" : $"plugged in ({SystemInfo.batteryStatus})";
            return $"{Screen.width}x{Screen.height}, quality {QualitySettings.names[QualitySettings.GetQualityLevel()]}, vsync {QualitySettings.vSyncCount}, fps limit {Application.targetFrameRate}, {bat}, {SystemInfo.graphicsDeviceName}";
        }

        // the counters as they were at the last snapshot (one a frame), and each of the last few frames' share of them
        enum F { Ms, Fix, Phys, Upd, Rest, Gpu, Render, RbN, Rb, Col, Up, De, Rl, Steps, Gc, NSend, NRead, Out, In, Map, Water, Country, Grass, Nature, GrStep, GrDraw, SiteUpd, SiteLate, Clod, Excav, XPiles, XGrain, XTrack, XDig, Count }
        const int Ring = 4;
        readonly double[][] ring = { new double[(int)F.Count], new double[(int)F.Count], new double[(int)F.Count], new double[(int)F.Count] };
        int ringAt;
        double mp0, wa0, cg0, gr0, na0, gs0, gd0, su0, sl0, cl0, ex0, xp0, xg0, xt0, xd0;
        double rb0, co0, up0, de0, rl0, ns0, nr0; long out0, in0; int gc0, gc1_0, rbn0; float fixed0;
        float sumTimer, lastLine; int frames, hitches, gcs; float worst, total; long sumOut, sumIn;

        void Snap()
        {
            rb0 = DigSite.RebuildMs; co0 = DigSite.ColliderMs; up0 = DigSite.UploadMs; de0 = DigSite.DecorMs; rl0 = DigSite.RelaxMs; rbn0 = DigSite.Rebuilds;
            mp0 = LagParts.MapMs; wa0 = LagParts.WaterMs; cg0 = LagParts.CountryMs; gr0 = LagParts.GrassMs; na0 = LagParts.NatureMs;
            gs0 = LagParts.GrainStepMs; gd0 = LagParts.GrainDrawMs; su0 = LagParts.SiteUpdMs; sl0 = LagParts.SiteLateMs; cl0 = LagParts.ClodMs; ex0 = LagParts.ExcavMs; xp0 = LagParts.ExcavPilesMs; xg0 = LagParts.ExcavGrainMs; xt0 = LagParts.ExcavTrackMs; xd0 = LagParts.ExcavDigMs;
            ns0 = NetSession.TerrainSendMs; nr0 = NetSession.TerrainReadMs; out0 = NetSession.BytesOut; in0 = NetSession.BytesIn;
            gc0 = System.GC.CollectionCount(0); gc1_0 = System.GC.CollectionCount(1); fixed0 = Time.fixedTime;
        }

        /// <summary>The frame just ended (LagTiming's last): its time and its share of every counter, into the ring.</summary>
        double[] Keep(double gpu, double render)
        {
            var r = ring[ringAt]; ringAt = (ringAt + 1) % Ring;
            r[(int)F.Ms] = LagTiming.LastMs; r[(int)F.Fix] = LagTiming.LastFixedScripts; r[(int)F.Phys] = LagTiming.LastPhysics; r[(int)F.Upd] = LagTiming.LastUpdate; r[(int)F.Rest] = LagTiming.LastRest;
            r[(int)F.Gpu] = gpu; r[(int)F.Render] = render;
            r[(int)F.RbN] = DigSite.Rebuilds - rbn0; r[(int)F.Rb] = DigSite.RebuildMs - rb0; r[(int)F.Col] = DigSite.ColliderMs - co0; r[(int)F.Up] = DigSite.UploadMs - up0; r[(int)F.De] = DigSite.DecorMs - de0; r[(int)F.Rl] = DigSite.RelaxMs - rl0;
            r[(int)F.Steps] = Mathf.RoundToInt((Time.fixedTime - fixed0) / Mathf.Max(1e-4f, Time.fixedDeltaTime));
            r[(int)F.Gc] = System.GC.CollectionCount(0) != gc0 ? (System.GC.CollectionCount(1) != gc1_0 ? 2 : 1) : 0;
            r[(int)F.NSend] = NetSession.TerrainSendMs - ns0; r[(int)F.NRead] = NetSession.TerrainReadMs - nr0; r[(int)F.Out] = NetSession.BytesOut - out0; r[(int)F.In] = NetSession.BytesIn - in0;
            r[(int)F.Map] = LagParts.MapMs - mp0; r[(int)F.Water] = LagParts.WaterMs - wa0; r[(int)F.Country] = LagParts.CountryMs - cg0; r[(int)F.Grass] = LagParts.GrassMs - gr0; r[(int)F.Nature] = LagParts.NatureMs - na0;
            r[(int)F.GrStep] = LagParts.GrainStepMs - gs0; r[(int)F.GrDraw] = LagParts.GrainDrawMs - gd0; r[(int)F.SiteUpd] = LagParts.SiteUpdMs - su0; r[(int)F.SiteLate] = LagParts.SiteLateMs - sl0; r[(int)F.Clod] = LagParts.ClodMs - cl0; r[(int)F.Excav] = LagParts.ExcavMs - ex0; r[(int)F.XPiles] = LagParts.ExcavPilesMs - xp0; r[(int)F.XGrain] = LagParts.ExcavGrainMs - xg0; r[(int)F.XTrack] = LagParts.ExcavTrackMs - xt0; r[(int)F.XDig] = LagParts.ExcavDigMs - xd0;
            return r;
        }

        void Start() => Snap();

        void Update()
        {
            float ms = Time.unscaledDeltaTime * 1000f;
            frames++; total += ms; worst = Mathf.Max(worst, ms);
            Gpu(out double gpu, out double render);
            sFixed += LagTiming.LastFixedScripts; sPhys += LagTiming.LastPhysics; sUpd += LagTiming.LastUpdate; sRest += LagTiming.LastRest;
            if (gpu >= 0) { sGpu += gpu; sRender += render; nGpu++; wGpu = System.Math.Max(wGpu, gpu); }
            Keep(gpu, render);
            int gcNow = System.GC.CollectionCount(0);
            if (gcNow != gc0) gcs++;
            sumOut += NetSession.BytesOut - out0; sumIn += NetSession.BytesIn - in0;
            if ((ms > HitchMs || LagTiming.LastMs > HitchMs) && Time.unscaledTime > 20f)
            {
                hitches++;
                // (at most a few lines a second: a slow patch shouldn't flood the log and slow it further)
                if (Time.unscaledTime - lastLine > 0.25f)
                {
                    lastLine = Time.unscaledTime;
                    // the slowest of the last few frames, as timed here (Unity's own time is a frame or two behind)
                    double[] r = ring[0];
                    foreach (var q in ring) if (q[(int)F.Ms] > r[(int)F.Ms]) r = q;
                    double V(F f) => r[(int)f];
                    string gcs1 = V(F.Gc) >= 2 ? "YES (big)" : V(F.Gc) >= 1 ? "yes" : "no";
                    var me = VehicleBase.LastDriven != null && VehicleBase.LastDriven.Occupied ? VehicleBase.LastDriven : null;
                    Debug.Log($"[Lag] {ms:0} ms frame (Unity's time; the slowest of the last {Ring} as timed here {V(F.Ms):0} ms, that one's parts follow): ground redrawn {V(F.RbN):0} pieces {V(F.Rb):0.0} ms, collider {V(F.Col):0.0} ms, upload {V(F.Up):0.0} ms, decor {V(F.De):0.0} ms, settling {V(F.Rl):0.0} ms; "
                        + $"{V(F.Steps):0} physics steps; memory clean-up {gcs1}; "
                        + $"network: ground out {V(F.NSend):0.0} ms / in {V(F.NRead):0.0} ms, {V(F.Out) / 1024f:0.0} KB out, {V(F.In) / 1024f:0.0} KB in, {NetSession.Backlog} waiting; "
                        + $"in {(me != null ? me.displayName : "nothing (on foot)")}, {DirtGrains.Live} clods");
                    Debug.Log($"[Lag]   that frame's time: physics-step scripts {V(F.Fix):0.0} ms, physics engine {V(F.Phys):0.0} ms, frame scripts {V(F.Upd):0.0} ms, drawing and waiting {V(F.Rest):0.0} ms; graphics card {Ms(V(F.Gpu))}, render thread {Ms(V(F.Render))}; map picture {V(F.Map):0.0} ms, river water {V(F.Water):0.0} ms{(V(F.Water) > 5 && LagParts.WaterWhat.Length > 0 ? $" ({LagParts.WaterWhat})" : "")}, landscape dig ground {V(F.Country):0.0} ms{(V(F.Country) > 5 && LagParts.CountryWhat.Length > 0 ? $" (slowest step: {LagParts.CountryWhat})" : "")}, grass {V(F.Grass):0.0} ms, trees and rocks made real {V(F.Nature):0.0} ms");
                    Debug.Log($"[Lag]   the dig: grain steps {V(F.GrStep):0.0} ms, grain drawing {V(F.GrDraw):0.0} ms, dig ground frame {V(F.SiteUpd):0.0} ms, dig ground redraw {V(F.SiteLate):0.0} ms, clods {V(F.Clod):0.0} ms, excavators {V(F.Excav):0.0} ms{(V(F.Excav) > 3 ? $" (kept off the piles {V(F.XPiles):0.0}, the bucket in the grains {V(F.XGrain):0.0}, tracks {V(F.XTrack):0.0}, the dig pushing back {V(F.XDig):0.0})" : "")}{GrainsCount.Now()}");
                }
            }
            if ((sumTimer += Time.unscaledDeltaTime) >= SummaryEvery)
            {
                if (Time.unscaledTime > 20f)
                {
                    Debug.Log($"[Lag] last {sumTimer:0} s: {frames / sumTimer:0} fps average, worst frame {worst:0} ms, {hitches} frames over {HitchMs:0} ms, {gcs} memory clean-ups, network {sumOut / 1024f / sumTimer:0.0} KB/s out, {sumIn / 1024f / sumTimer:0.0} KB/s in{(NetSession.InSession ? (NetSession.Instance.IsHost ? " (hosting)" : " (joined)") : "")}{(NetSession.InSession && NetSession.Ping > 0 ? $", ping {NetSession.Ping} ms, Steam's queue {NetSession.WorstQueueMs:0} ms at most" : "")}");
                    NetSession.WorstQueueMs = 0f;
                    int f = Mathf.Max(1, frames);
                    Debug.Log($"[Lag]   average frame: physics-step scripts {sFixed / f:0.0} ms, physics engine {sPhys / f:0.0} ms, frame scripts {sUpd / f:0.0} ms, drawing and waiting {sRest / f:0.0} ms; graphics card {(nGpu > 0 ? $"{sGpu / nGpu:0.0} ms (worst {wGpu:0.0})" : "n/a")}, render thread {(nGpu > 0 ? $"{sRender / nGpu:0.0} ms" : "n/a")}; {Setup()}");
                }
                sumTimer = 0f; frames = 0; hitches = 0; gcs = 0; worst = 0f; total = 0f; sumOut = 0; sumIn = 0;
                sFixed = sPhys = sUpd = sRest = sGpu = sRender = wGpu = 0; nGpu = 0;
            }
            Snap();
            if (Time.unscaledTime - lastLine > 1f) { LagParts.CountryWhat = ""; LagParts.WaterWhat = ""; }
        }
    }
}
