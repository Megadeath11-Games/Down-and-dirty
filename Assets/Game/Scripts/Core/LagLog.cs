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
        public static long T() => System.Diagnostics.Stopwatch.GetTimestamp();
        public static double Since(long t0) => (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
    }

    /// <summary>
    /// Writes the game's stutters to the log (Player.log): every frame that takes over 50 ms gets a line saying what
    /// went on in it (ground redrawn, physics steps, a memory clean-up, network messages), and every 30 seconds a
    /// summary of the frame rate. So a "it's laggy" can be pinned on what's really slow on that computer.
    /// </summary>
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

        double mp0, wa0, cg0, gr0, gs0, gd0, su0, sl0, cl0, ex0;
        double rb0, co0, up0, de0, rl0, ns0, nr0; long out0, in0; int gc0, gc1_0, rbn0; float fixed0;
        float sumTimer, lastLine; int frames, hitches, gcs; float worst, total; long sumOut, sumIn;

        void Snap()
        {
            rb0 = DigSite.RebuildMs; co0 = DigSite.ColliderMs; up0 = DigSite.UploadMs; de0 = DigSite.DecorMs; rl0 = DigSite.RelaxMs; rbn0 = DigSite.Rebuilds;
            mp0 = LagParts.MapMs; wa0 = LagParts.WaterMs; cg0 = LagParts.CountryMs; gr0 = LagParts.GrassMs;
            gs0 = LagParts.GrainStepMs; gd0 = LagParts.GrainDrawMs; su0 = LagParts.SiteUpdMs; sl0 = LagParts.SiteLateMs; cl0 = LagParts.ClodMs; ex0 = LagParts.ExcavMs;
            ns0 = NetSession.TerrainSendMs; nr0 = NetSession.TerrainReadMs; out0 = NetSession.BytesOut; in0 = NetSession.BytesIn;
            gc0 = System.GC.CollectionCount(0); gc1_0 = System.GC.CollectionCount(1); fixed0 = Time.fixedTime;
        }

        void Start() => Snap();

        void Update()
        {
            float ms = Time.unscaledDeltaTime * 1000f;
            frames++; total += ms; worst = Mathf.Max(worst, ms);
            Gpu(out double gpu, out double render);
            sFixed += LagTiming.LastFixedScripts; sPhys += LagTiming.LastPhysics; sUpd += LagTiming.LastUpdate; sRest += LagTiming.LastRest;
            if (gpu >= 0) { sGpu += gpu; sRender += render; nGpu++; wGpu = System.Math.Max(wGpu, gpu); }
            int gcNow = System.GC.CollectionCount(0);
            if (gcNow != gc0) gcs++;
            sumOut += NetSession.BytesOut - out0; sumIn += NetSession.BytesIn - in0;
            if (ms > HitchMs && Time.unscaledTime > 20f)
            {
                hitches++;
                // (at most a few lines a second: a slow patch shouldn't flood the log and slow it further)
                if (Time.unscaledTime - lastLine > 0.25f)
                {
                    lastLine = Time.unscaledTime;
                    int steps = Mathf.RoundToInt((Time.fixedTime - fixed0) / Mathf.Max(1e-4f, Time.fixedDeltaTime));
                    var me = VehicleBase.LastDriven != null && VehicleBase.LastDriven.Occupied ? VehicleBase.LastDriven : null;
                    Debug.Log($"[Lag] {ms:0} ms frame: ground redrawn {DigSite.Rebuilds - rbn0} pieces {DigSite.RebuildMs - rb0:0.0} ms, collider {DigSite.ColliderMs - co0:0.0} ms, upload {DigSite.UploadMs - up0:0.0} ms, decor {DigSite.DecorMs - de0:0.0} ms, settling {DigSite.RelaxMs - rl0:0.0} ms; "
                        + $"{steps} physics steps; memory clean-up {(gcNow != gc0 ? (System.GC.CollectionCount(1) != gc1_0 ? "YES (big)" : "yes") : "no")}; "
                        + $"network: ground out {NetSession.TerrainSendMs - ns0:0.0} ms / in {NetSession.TerrainReadMs - nr0:0.0} ms, {(NetSession.BytesOut - out0) / 1024f:0.0} KB out, {(NetSession.BytesIn - in0) / 1024f:0.0} KB in, {NetSession.Backlog} waiting; "
                        + $"in {(me != null ? me.displayName : "nothing (on foot)")}, {DirtGrains.Live} clods");
                    // where the frame's time went, part by part (the frame just before this one, the one that was slow)
                    Debug.Log($"[Lag]   that frame's time: physics-step scripts {LagTiming.LastFixedScripts:0.0} ms, physics engine {LagTiming.LastPhysics:0.0} ms, frame scripts {LagTiming.LastUpdate:0.0} ms, drawing and waiting {LagTiming.LastRest:0.0} ms; graphics card {Ms(gpu)}, render thread {Ms(render)}; map picture {LagParts.MapMs - mp0:0.0} ms, river water {LagParts.WaterMs - wa0:0.0} ms, landscape dig ground {LagParts.CountryMs - cg0:0.0} ms, grass {LagParts.GrassMs - gr0:0.0} ms");
                    Debug.Log($"[Lag]   the dig: grain steps {LagParts.GrainStepMs - gs0:0.0} ms, grain drawing {LagParts.GrainDrawMs - gd0:0.0} ms, dig ground frame {LagParts.SiteUpdMs - su0:0.0} ms, dig ground redraw {LagParts.SiteLateMs - sl0:0.0} ms, clods {LagParts.ClodMs - cl0:0.0} ms, excavators {LagParts.ExcavMs - ex0:0.0} ms");
                }
            }
            if ((sumTimer += Time.unscaledDeltaTime) >= SummaryEvery)
            {
                if (Time.unscaledTime > 20f)
                {
                    Debug.Log($"[Lag] last {sumTimer:0} s: {frames / sumTimer:0} fps average, worst frame {worst:0} ms, {hitches} frames over {HitchMs:0} ms, {gcs} memory clean-ups, network {sumOut / 1024f / sumTimer:0.0} KB/s out, {sumIn / 1024f / sumTimer:0.0} KB/s in{(NetSession.InSession ? (NetSession.Instance.IsHost ? " (hosting)" : " (joined)") : "")}");
                    int f = Mathf.Max(1, frames);
                    Debug.Log($"[Lag]   average frame: physics-step scripts {sFixed / f:0.0} ms, physics engine {sPhys / f:0.0} ms, frame scripts {sUpd / f:0.0} ms, drawing and waiting {sRest / f:0.0} ms; graphics card {(nGpu > 0 ? $"{sGpu / nGpu:0.0} ms (worst {wGpu:0.0})" : "n/a")}, render thread {(nGpu > 0 ? $"{sRender / nGpu:0.0} ms" : "n/a")}; {Setup()}");
                }
                sumTimer = 0f; frames = 0; hitches = 0; gcs = 0; worst = 0f; total = 0f; sumOut = 0; sumIn = 0;
                sFixed = sPhys = sUpd = sRest = sGpu = sRender = wGpu = 0; nGpu = 0;
            }
            Snap();
        }
    }
}
