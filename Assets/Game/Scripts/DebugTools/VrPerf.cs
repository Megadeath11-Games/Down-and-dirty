using System.Collections;
using System.Collections.Generic;
using System.Text;
using FPSBase.Core;
using FPSBase.Vehicles;
using UnityEngine;

namespace FPSBase.DebugTools
{
    /// <summary>
    /// (Dec 3 2026, "I want you to optimize the game in prep for vr") What a frame costs once everything round you is made and
    /// still: standing at the start, by a river, on the highest hill, sat in an excavator's cab, digging with it, and driving a
    /// truck. A headset wants every frame inside 11-14 ms, so this gives the main thread, the render thread and the graphics
    /// card for each, the slowest frames, and (a development build) Unity's own recording to read back in the editor.
    /// Run in the built game: -smoke report.txt with SMOKE_ONLY=vrperf.
    /// </summary>
    public static partial class VrPerf
    {
        static readonly FrameTiming[] ft = new FrameTiming[1];

        class Result { public double ms, main, render, gpu, scripts, physics, batches, setPass, tris, draws, worst, p99, p999; public int over14, over25, over33, frames, gcs; public List<(float ms, string what)> slow = new(); public List<string> marks = new(); public int[] bySteps = new int[4]; public double[] msBySteps = new double[4]; public List<string> card = new(); }

        static IEnumerator Measure(int frames, Result o, System.Action each = null, System.Func<bool> until = null)
        {
            var rb = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "Batches Count");
            var rs = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "SetPass Calls Count");
            var rt = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "Triangles Count");
            var rd = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "Draw Calls Count");
            double main = 0, render = 0, gpu = 0, scripts = 0, physics = 0, batches = 0, setPass = 0, tris = 0, draws = 0; int ng = 0;
            var each1 = new List<float>(frames);
            var mk = new Unity.Profiling.ProfilerRecorder[markNames.Length];
            for (int q = 0; q < markNames.Length; q++) mk[q] = Unity.Profiling.ProfilerRecorder.StartNew(markCats[q], markNames[q], 1);
            var mkv = new List<float[]>(frames);
            var cardMs = new List<float>(frames); var did = new List<string>(frames); int rb0 = Mining.DigSite.Rebuilds;
            int gcAll0 = System.GC.CollectionCount(0); var all = System.Diagnostics.Stopwatch.StartNew(); var one = new System.Diagnostics.Stopwatch();
            int asked = frames; frames = 0;
            for (int i = 0; i < asked && (until == null || frames < 30 || !until()); i++)
            {
                frames++;
                each?.Invoke();
                var lp0 = new[] { LagParts.CountryMs, LagParts.WaterMs, LagParts.SiteUpdMs, LagParts.SiteLateMs, LagParts.GrassMs, LagParts.NatureMs, LagParts.MapMs, LagParts.GrainStepMs, LagParts.GrainDrawMs };
                int gc0 = System.GC.CollectionCount(0); int clods0 = Mining.DirtGrains.Live; var fp0 = FineParts(); World.CountryGround.ResetSlowStep(); LagParts.WaterWhat = "";
                float fx0 = Time.fixedTime;
                one.Restart();
                yield return null;
                each1.Add((float)one.Elapsed.TotalMilliseconds);
                { var mv = new float[markNames.Length]; for (int q = 0; q < markNames.Length; q++) mv[q] = mk[q].Valid ? (markCats[q].Name == "Memory" ? mk[q].LastValue / 1024f : mk[q].LastValue * 1e-6f) : -1f; mkv.Add(mv); }
                int fsteps = Mathf.Clamp(Mathf.RoundToInt((Time.fixedTime - fx0) / Mathf.Max(1e-4f, Time.fixedDeltaTime)), 0, 3); o.bySteps[fsteps]++; o.msBySteps[fsteps] += one.Elapsed.TotalMilliseconds;
                // (the slow ones, and what was in them: this frame's own scripts so far, the last one's late work and drawing)
                if (one.Elapsed.TotalMilliseconds > 19.0)
                {
                    o.slow.Add(((float)one.Elapsed.TotalMilliseconds, $"scripts {LagTiming.LastUpdate:0.0}, physics-step scripts {LagTiming.LastFixedScripts:0.0}, physics {LagTiming.LastPhysics:0.0}, the rest {LagTiming.LastRest:0.0}; new ground {LagParts.CountryMs - lp0[0]:0.0} [{World.CountryGround.SlowStep}], river {LagParts.WaterMs - lp0[1]:0.0} [{LagParts.WaterWhat}], dig ground {LagParts.SiteUpdMs - lp0[2]:0.0}+{LagParts.SiteLateMs - lp0[3]:0.0}, grass {LagParts.GrassMs - lp0[4]:0.0}, trees {LagParts.NatureMs - lp0[5]:0.0}, map {LagParts.MapMs - lp0[6]:0.0}, grains {LagParts.GrainStepMs - lp0[7]:0.0}+{LagParts.GrainDrawMs - lp0[8]:0.0}{(System.GC.CollectionCount(0) != gc0 ? ", MEMORY CLEAN-UP" : "")}; {Mining.DigSite.Rebuilds - rb0} pieces redrawn, clods {clods0}->{Mining.DirtGrains.Live}; at frame {frames - 1}, {fsteps} physics steps; in it:{FineDiff(fp0)}"));
                    o.slow.Sort((a, b) => b.ms.CompareTo(a.ms)); if (o.slow.Count > 40) o.slow.RemoveAt(40);
                }
                FrameTimingManager.CaptureFrameTimings();
                if (FrameTimingManager.GetLatestTimings(1, ft) > 0) { main += ft[0].cpuMainThreadFrameTime; render += ft[0].cpuRenderThreadFrameTime; gpu += ft[0].gpuFrameTime; ng++; }
                // (the graphics card's time frame by frame, and what was made in each: its slow ones come a few frames after their cause)
                cardMs.Add((float)ft[0].gpuFrameTime);
                did.Add($"{(World.CountryGround.SlowStep.Length > 0 ? World.CountryGround.SlowStep : "-")}{(Mining.DigSite.Rebuilds != rb0 ? $", {Mining.DigSite.Rebuilds - rb0} pieces redrawn" : "")}{(World.RiverWater.MovedFrame >= Time.frameCount - 1 ? ", river window moved" : "")}");
                rb0 = Mining.DigSite.Rebuilds;
                scripts += LagTiming.LastUpdate + LagTiming.LastFixedScripts; physics += LagTiming.LastPhysics;
                batches += rb.LastValue; setPass += rs.LastValue; tris += rt.LastValue / 1000.0; draws += rd.LastValue;
            }
            o.frames = frames; o.ms = all.Elapsed.TotalMilliseconds / frames; o.gcs = System.GC.CollectionCount(0) - gcAll0;
            o.main = ng > 0 ? main / ng : -1; o.render = ng > 0 ? render / ng : -1; o.gpu = ng > 0 ? gpu / ng : -1;
            o.scripts = scripts / frames; o.physics = physics / frames; o.batches = batches / frames; o.setPass = setPass / frames; o.tris = tris / frames; o.draws = draws / frames;
            {
                var order = new List<int>(); for (int i = 0; i < cardMs.Count; i++) order.Add(i);
                order.Sort((a, b) => cardMs[b].CompareTo(cardMs[a]));
                var seen = new HashSet<int>();
                foreach (int i in order)
                {
                    if (o.card.Count >= 6 || cardMs[i] < 14f) break;
                    bool near = false; for (int k = -3; k <= 3; k++) if (seen.Contains(i + k)) near = true;
                    if (near) continue;
                    seen.Add(i);
                    var sbc = new StringBuilder($"graphics card {cardMs[i]:0.0} ms at frame {i}; the frames up to it:");
                    for (int k = Mathf.Max(0, i - 6); k <= i; k++) sbc.Append($" [{k}: card {cardMs[k]:0.0}, frame {each1[k]:0.0}; {did[k]}]");
                    o.card.Add(sbc.ToString());
                }
            }
            {
                // (Dec 8 2026) the slow frames with Unity's own timers: the frame the wait ends in, then the next
                var idx = new List<int>(); for (int i = 0; i < each1.Count; i++) if (each1[i] > 25f) idx.Add(i);
                idx.Sort((a, b) => each1[b].CompareTo(each1[a]));
                for (int z = 0; z < Mathf.Min(30, idx.Count); z++)
                {
                    int i = idx[z]; var sbm = new StringBuilder($"{each1[i]:0.0} ms at {i}:");
                    for (int h = i; h <= Mathf.Min(i + 1, mkv.Count - 1); h++)
                    {
                        sbm.Append(h == i ? " [" : " then ["); var v = mkv[h];
                        for (int q = 0; q < v.Length; q++) if (v[q] >= (markCats[q].Name == "Memory" ? 64f : 1.5f)) sbm.Append($"{markShort[q]} {v[q]:0.0}; ");
                        sbm.Append("]");
                    }
                    o.marks.Add(sbm.ToString());
                }
                var sumv = new double[markNames.Length]; foreach (var v in mkv) for (int q = 0; q < v.Length; q++) if (v[q] > 0) sumv[q] += v[q];
                var sbs = new StringBuilder("Unity's timers, average a frame:"); for (int q = 0; q < markNames.Length; q++) sbs.Append($" {markShort[q]} {(mk[q].Valid ? (sumv[q] / Mathf.Max(1, mkv.Count)).ToString("0.00") : "n/a")};");
                o.marks.Insert(0, sbs.ToString());
                foreach (var r0 in mk) r0.Dispose();
            }
            each1.Sort();
            o.worst = each1[each1.Count - 1]; o.p99 = each1[Mathf.Clamp(Mathf.CeilToInt(each1.Count * 0.99f) - 1, 0, each1.Count - 1)];
            o.p999 = each1[Mathf.Clamp(Mathf.CeilToInt(each1.Count * 0.999f) - 1, 0, each1.Count - 1)];
            o.over14 = 0; o.over25 = 0; o.over33 = 0; foreach (float f in each1) { if (f > 14f) o.over14++; if (f > 25f) o.over25++; if (f > 33.4f) o.over33++; }
            rb.Dispose(); rs.Dispose(); rt.Dispose(); rd.Dispose();
        }

        static readonly string[] markNames = { "PlayerLoop", "FixedUpdate.PhysicsFixedUpdate", "FixedBehaviourUpdate", "BehaviourUpdate", "LateBehaviourUpdate", "GC.Collect", "Physics.Simulate", "Physics.Processing", "Physics.BakeCollisionMeshes", "Physics.SyncColliderTransform", "Gfx.WaitForPresentOnGfxThread", "Gfx.WaitForRenderThread", "Gfx.WaitForGfxCommandsFromMainThread", "Loading.ReadObject", "Shader.CreateGPUProgram", "Mesh.UploadMeshData", "Mesh.CreateMesh", "Physics.CreateMeshCollider", "PostLateUpdate.FinishFrameRendering", "Inl_HDRenderPipeline", "Camera.Render", "Culling", "AsyncUploadManager.ScheduleAsyncRead", "Directors.Update", "PreUpdate.AIUpdatePostScript", "GC Allocated In Frame" };
        static readonly string[] markShort = { "whole loop", "physics step", "physics scripts", "Update", "LateUpdate", "MEMORY CLEAN-UP", "physics sim", "physics work", "collider bake", "collider sync", "wait present", "wait render thread", "render waits main", "loading", "shader build", "mesh upload", "mesh make", "mesh collider", "finish rendering", "HDRP", "camera render", "culling", "async upload", "directors", "AI", "garbage KB" };
        static readonly Unity.Profiling.ProfilerCategory[] markCats = MakeCats();
        static Unity.Profiling.ProfilerCategory[] MakeCats() { var c = new Unity.Profiling.ProfilerCategory[markNames.Length]; for (int i = 0; i < c.Length; i++) c[i] = markNames[i] == "GC Allocated In Frame" ? Unity.Profiling.ProfilerCategory.Memory : Unity.Profiling.ProfilerCategory.Internal; return c; }
        static readonly string[] fineNames = { "clods", "excavators", "settling", "blade pushing", "piece redraw", "collider", "clods moving", "clod blades", "clod bumping", "clod drawing", "grain step", "grain draw", "clod sinking" };
        static readonly string[] grainNames = { "step", "ground", "tools", "substeps", "readback", "settle readback", "drop loose", "catch", "8", "9", "10", "11", "12", "13", "draw", "tool acc", "spawn", "17", "18", "19", "emit", "push out", "ground rows", "ground dirty", "upload loop", "upload set" };
        static double[] FineParts()
        {
            var g = Grains.GrainPerf.Ms; var a = new double[fineNames.Length + g.Length];
            a[0] = LagParts.ClodMs; a[1] = LagParts.ExcavMs; a[2] = Mining.DigSite.RelaxMs; a[3] = Mining.DigSite.PushMs; a[4] = Mining.DigSite.RebuildMs; a[5] = Mining.DigSite.ColliderMs;
            a[6] = Mining.DirtGrains.StepMs; a[7] = Mining.DirtGrains.PushersMs; a[8] = Mining.DirtGrains.CollideMs; a[9] = Mining.DirtGrains.DrawMs; a[10] = LagParts.GrainStepMs; a[11] = LagParts.GrainDrawMs; a[12] = Mining.DirtGrains.SinkMs;
            for (int i = 0; i < g.Length; i++) a[fineNames.Length + i] = g[i];
            return a;
        }
        static string FineDiff(double[] a0)
        {
            var a = FineParts(); var sb = new StringBuilder();
            for (int i = 0; i < a.Length; i++)
            {
                double v = a[i] - a0[i]; if (v < 0.8) continue;
                int gi = i - fineNames.Length;
                sb.Append($" {(gi < 0 ? fineNames[i] : "grains " + (gi < grainNames.Length ? grainNames[gi] : gi.ToString()))} {v:0.0};");
            }
            return sb.ToString();
        }

        static string Line(Result r) => $"{r.ms:0.0} ms a frame ({1000.0 / System.Math.Max(0.01, r.ms):0} fps), 1 in 100 over {r.p99:0.0}, worst {r.worst:0.0}, 1 in 1000 over {r.p999:0.0} (1% low {1000.0 / System.Math.Max(0.01, r.p99):0} fps, 0.1% low {1000.0 / System.Math.Max(0.01, r.p999):0} fps), {r.over14} of {r.frames} over 14 ms, {r.over25} over 25, {r.over33} over 33, {r.gcs} memory clean-ups; frames with 0/1/2/3+ physics steps {r.bySteps[0]}/{r.bySteps[1]}/{r.bySteps[2]}/{r.bySteps[3]} at {r.msBySteps[0] / System.Math.Max(1, r.bySteps[0]):0.0}/{r.msBySteps[1] / System.Math.Max(1, r.bySteps[1]):0.0}/{r.msBySteps[2] / System.Math.Max(1, r.bySteps[2]):0.0}/{r.msBySteps[3] / System.Math.Max(1, r.bySteps[3]):0.0} ms: main thread {r.main:0.0}, render thread {r.render:0.0}, graphics card {r.gpu:0.0}; scripts {r.scripts:0.0}, physics {r.physics:0.0}; {r.batches:0} batches, {r.setPass:0} set-passes, {r.draws:0} draw calls, {r.tris:0}k triangles";

        /// <summary>Wait till the dig ground round you is all made and the map's picture is done (or `max` frames).</summary>
        static IEnumerator Settle(int max, System.Action each = null)
        {
            int same = 0, made = World.CountryGround.Made;
            for (int i = 0; i < max && same < 120; i++)
            {
                each?.Invoke();
                yield return null;
                bool map = MapView.Instance == null || MapView.Instance.Baked;
                if (World.CountryGround.Made == made && map) same++; else { same = 0; made = World.CountryGround.Made; }
            }
        }

        /// <summary>What the frame's draw calls are: the renderers drawn (by the camera or into the shadows), by what they belong to.</summary>
        static string Census()
        {
            var d = new Dictionary<string, int[]>(); int nr = 0, nm = 0;
            foreach (var rr in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (!(rr is MeshRenderer || rr is SkinnedMeshRenderer) || !rr.enabled || !rr.gameObject.activeInHierarchy || !rr.isVisible) continue;
                string k;
                var site = rr.GetComponentInParent<Mining.DigSite>();
                if (site != null) k = rr.name.StartsWith("Quarter") ? "dig ground quarters" : "dig ground " + rr.name.Split(' ')[0];
                else
                {
                    var t = rr.transform; while (t.parent != null && t.parent.parent != null) t = t.parent; // (the thing under its group)
                    k = (t.parent != null ? t.parent.name + "/" : "") + t.name;
                    k = k.Replace("(Clone)", "").Trim(); int cut = k.Length; while (cut > 0 && (char.IsDigit(k[cut - 1]) || k[cut - 1] == ' ' || k[cut - 1] == '_')) cut--; k = k.Substring(0, cut);
                }
                if (!d.TryGetValue(k, out var a)) d[k] = a = new int[3];
                int m = rr.sharedMaterials.Length;
                a[0]++; a[1] += m; if (rr.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.Off) a[2] += m;
                nr++; nm += m;
            }
            var l = new List<KeyValuePair<string, int[]>>(d); l.Sort((p, q) => q.Value[1].CompareTo(p.Value[1]));
            var sb = new StringBuilder($"{nr} renderers, {nm} materials;");
            for (int i = 0; i < Mathf.Min(14, l.Count); i++) sb.Append($" {l[i].Key} {l[i].Value[0]}/{l[i].Value[1]}/{l[i].Value[2]};");
            return sb.ToString();
        }

        static IEnumerator Spot(StringBuilder log, string reportPath, string name, int n, int frames, System.Action each, bool record = true)
        {
            var r = new Result();
            int steps0 = World.RiverWater.Steps, cuts0 = World.RiverWater.Cuts;
            var gp0 = (double[])Grains.GrainPerf.Ms.Clone(); double gs0 = LagParts.GrainStepMs, gd0 = LagParts.GrainDrawMs, cl0 = LagParts.ClodMs, su0 = LagParts.SiteUpdMs, sl0 = LagParts.SiteLateMs, ex0 = LagParts.ExcavMs;
            double ds0 = Mining.DirtGrains.StepMs, dp0 = Mining.DirtGrains.PushersMs, dc0 = Mining.DirtGrains.CollideMs, dd0 = Mining.DirtGrains.DrawMs;
            double gR0 = Mining.DigSite.RebuildMs, gP0 = Mining.DigSite.PointsMs, gT0 = Mining.DigSite.TrisMs, gU0 = Mining.DigSite.UploadMs, gX0 = Mining.DigSite.RelaxMs, gB0 = Mining.DigSite.PushMs, gD0 = Mining.DigSite.DecorMs, gC0 = Mining.DigSite.ColliderMs; int gN0 = Mining.DigSite.Rebuilds;
            long rl0 = Mining.DigSite.RelaxLooks, rm0 = Mining.DigSite.RelaxMoves; double cm0 = Mining.DirtGrains.CastMs, sk0 = Mining.DirtGrains.SinkMs, bw0 = Mining.DirtGrains.BumpWaitMs;
            yield return Measure(frames, r, each);
            log.AppendLine($"INFO  {name}: {Line(r)}");
            {
                string[] gn = { "step", "ground", "tools", "substeps", "readback", "settle readback", "drop loose", "catch", "8", "9", "10", "11", "12", "13", "draw", "tool acc", "spawn", "17", "18", "19", "emit", "push out", "ground rows", "ground dirty", "upload loop", "upload set" };
                var sb = new StringBuilder(); int fr = Mathf.Max(1, r.frames);
                for (int k = 0; k < gn.Length; k++) { double v = (Grains.GrainPerf.Ms[k] - gp0[k]) / fr; if (v >= 0.05) sb.Append($" {gn[k]} {v:0.0};"); }
                if (Grains.GrainSim.I != null) log.AppendLine($"INFO    the loose dirt: {Grains.GrainSim.I.QuietWhy()}; quiet steps so far {Grains.GrainSim.QuietRowSteps}");
                log.AppendLine($"INFO    ms a frame: grain steps {(LagParts.GrainStepMs - gs0) / fr:0.0} (in them:{sb}), grain drawing {(LagParts.GrainDrawMs - gd0) / fr:0.0}, clods {(LagParts.ClodMs - cl0) / fr:0.0} (moving {(Mining.DirtGrains.StepMs - ds0) / fr:0.0}, blades {(Mining.DirtGrains.PushersMs - dp0) / fr:0.0}, bumping {(Mining.DirtGrains.CollideMs - dc0) / fr:0.0}, drawing {(Mining.DirtGrains.DrawMs - dd0) / fr:0.0}), dig ground {(LagParts.SiteUpdMs - su0) / fr:0.0}+{(LagParts.SiteLateMs - sl0) / fr:0.0}, excavators {(LagParts.ExcavMs - ex0) / fr:0.0}");
            }
            { float fr9 = Mathf.Max(1, r.frames);
              log.AppendLine($"INFO    dig ground a frame: {(Mining.DigSite.Rebuilds - gN0) / fr9:0.00} pieces redrawn in {(Mining.DigSite.RebuildMs - gR0) / fr9:0.00} ms (points {(Mining.DigSite.PointsMs - gP0) / fr9:0.00}, facets {(Mining.DigSite.TrisMs - gT0) / fr9:0.00}, upload {(Mining.DigSite.UploadMs - gU0) / fr9:0.00}, grass and clods {(Mining.DigSite.DecorMs - gD0) / fr9:0.00}), settling {(Mining.DigSite.RelaxMs - gX0) / fr9:0.00}, blade pushing {(Mining.DigSite.PushMs - gB0) / fr9:0.00} (its settling in it), collider {(Mining.DigSite.ColliderMs - gC0) / fr9:0.00}");
              double rms = Mining.DigSite.RelaxMs - gX0;
              log.AppendLine($"INFO    settling: {(Mining.DigSite.RelaxLooks - rl0) / fr9:0} squares looked at a frame, {(Mining.DigSite.RelaxMoves - rm0) / fr9:0} slid, {(Mining.DigSite.RelaxLooks - rl0) / System.Math.Max(0.001, rms):0} looked at a ms; clods: looks {(Mining.DirtGrains.CastMs - cm0) / fr9:0.00} ms, sinking {(Mining.DirtGrains.SinkMs - sk0) / fr9:0.00} ms a frame, waiting for the bumping {(Mining.DirtGrains.BumpWaitMs - bw0) / fr9:0.00} ms a frame; old ways: {(Mining.DigSite.QuickSettle ? "" : "settling ")}{(Mining.DirtGrains.SinkInParts ? "" : "sinking ")}{(Mining.DirtGrains.BumpBehind ? "" : "clods")}"); }
            log.AppendLine($"INFO    drawn: {Census()}");
            { var sb2 = new StringBuilder(); int nh = 0;
              var town = GameObject.Find("Town");
              if (town != null) foreach (var rr in town.GetComponentsInChildren<MeshRenderer>(false))
              {
                  if (!rr.enabled || !rr.isVisible || rr.transform.parent == null || rr.name.StartsWith("Town tile")) continue;
                  var t = rr.transform; string path = t.name; while (t.parent != null && t.parent != town.transform) { t = t.parent; path = t.name + "/" + path; }
                  if (!path.StartsWith("House")) continue;
                  if (nh++ >= 8) continue;
                  var mf = rr.GetComponent<MeshFilter>(); var sbc = new StringBuilder();
                  for (var p = rr.transform; p != null && p != town.transform; p = p.parent) foreach (var mb in p.GetComponents<MonoBehaviour>()) if (mb != null) sbc.Append(mb.GetType().Name + ",");
                  sb2.Append($" {path} [mesh {(mf != null && mf.sharedMesh != null ? mf.sharedMesh.name + (mf.sharedMesh.isReadable ? "" : " unreadable") : "none")}, rb {rr.GetComponentInParent<Rigidbody>() != null}, {sbc}];");
              }
              log.AppendLine($"INFO    town parts drawn on their own: {nh};{sb2}"); }
            foreach (var c in r.card) log.AppendLine($"INFO    {c}");
            foreach (var c in r.marks) log.AppendLine($"INFO    timers: {c}");
            for (int si = 0; si < Mathf.Min(r.frames > 2000 ? 40 : 8, r.slow.Count); si++) log.AppendLine($"INFO    a {r.slow[si].ms:0.0} ms frame: {r.slow[si].what}");
            var w = World.RiverWater.Instance;
            log.AppendLine($"INFO    {name}: river water {World.RiverWater.ActiveBlocks} blocks running, its steps {World.RiverWater.StepMs:0.0} ms ({World.RiverWater.Steps - steps0} steps in {frames} frames, cut short {World.RiverWater.Cuts - cuts0} times); {Mining.DirtGrains.Live} clods; {Physics.simulationMode}, {Time.fixedDeltaTime * 1000f:0} ms steps");
            if (record && Debug.isDebugBuild)
            {
                // (Unity's own recording of the same thing, read back in the editor: slower while it records, so not in the numbers above)
                UnityEngine.Profiling.Profiler.logFile = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(reportPath)), $"perf_spot{n}");
                UnityEngine.Profiling.Profiler.enableBinaryLog = true; UnityEngine.Profiling.Profiler.enabled = true;
                for (int i = 0; i < 150; i++) { each?.Invoke(); yield return null; }
                UnityEngine.Profiling.Profiler.enabled = false; UnityEngine.Profiling.Profiler.enableBinaryLog = false; UnityEngine.Profiling.Profiler.logFile = "";
            }
        }

        /// <summary>Which solid shapes moved against their body (or the world, with none) from one frame to the next: each one is
        /// written to the physics again, every frame.</summary>
        static IEnumerator MovedShapes(StringBuilder log, string name, System.Action each = null)
        {
            var cols = Object.FindObjectsByType<Collider>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            var pos = new Vector3[cols.Length]; var rot = new Quaternion[cols.Length];
            var moved = new Dictionary<string, int>(); int total = 0, noBody = 0, scaled = 0, rescaled = 0; const int Frames = 20;
            var scl = new Vector3[cols.Length];
            for (int i = 0; i < cols.Length; i++) if (cols[i] != null) { scl[i] = cols[i].transform.lossyScale; if ((scl[i] - Vector3.one).sqrMagnitude > 1e-6f) scaled++; }
            void Read(int i, out Vector3 p, out Quaternion q)
            {
                var c = cols[i]; var rb = c.attachedRigidbody;
                if (rb != null) { p = rb.transform.InverseTransformPoint(c.transform.position); q = Quaternion.Inverse(rb.transform.rotation) * c.transform.rotation; }
                else { p = c.transform.position; q = c.transform.rotation; }
            }
            for (int i = 0; i < cols.Length; i++) if (cols[i] != null) Read(i, out pos[i], out rot[i]);
            for (int f = 0; f < Frames; f++)
            {
                each?.Invoke();
                yield return null;
                for (int i = 0; i < cols.Length; i++)
                {
                    if (cols[i] == null || !cols[i].enabled) continue;
                    Read(i, out var p, out var q);
                    var ls = cols[i].transform.lossyScale; if (ls != scl[i]) { rescaled++; scl[i] = ls; }
                    if ((p - pos[i]).sqrMagnitude > 1e-10f || Quaternion.Angle(q, rot[i]) > 0.001f)
                    {
                        total++;
                        bool body = cols[i].attachedRigidbody != null; if (!body) noBody++;
                        string k = cols[i].transform.root.name + (body ? "" : " (no body)") + " / " + cols[i].GetType().Name;
                        moved.TryGetValue(k, out int c); moved[k] = c + 1;
                    }
                    pos[i] = p; rot[i] = q;
                }
            }
            var list = new List<KeyValuePair<string, int>>(moved); list.Sort((a, b) => b.Value.CompareTo(a.Value));
            var sb = new StringBuilder();
            for (int i = 0; i < Mathf.Min(14, list.Count); i++) sb.Append($" {list[i].Key} {list[i].Value / (float)Frames:0.#};");
            int rbs = 0, awake = 0, kin = 0;
            foreach (var rb in Object.FindObjectsByType<Rigidbody>(FindObjectsSortMode.None)) { rbs++; if (rb.isKinematic) kin++; else if (!rb.IsSleeping()) awake++; }
            log.AppendLine($"INFO    {name}: {cols.Length} solid shapes, {total / (float)Frames:0} of them moved a frame against their body ({noBody / (float)Frames:0} with no body), {scaled} not at their own size and {rescaled / (float)Frames:0} a frame changing size; {rbs} bodies, {awake} awake, {kin} moved by hand:{sb}");
        }

        public static IEnumerator Run(StringBuilder log, string reportPath)
        {
            if (System.Environment.GetEnvironmentVariable("VRPERF_ONLY") == "save") { yield return RunSave(log, reportPath); yield break; }
            if (System.Environment.GetEnvironmentVariable("VRPERF_ONLY") == "fleet") { yield return RunFleet(log, reportPath); yield break; }
            if (!World.WorldGen.Generated)
            {
                var ms = World.MapSettings.Default; ms.seed = 12345; ms.hills = 0.21f; ms.cliffs = 1f; ms.mountains = 1f; ms.rivers = 4; ms.size = 2;
                World.WorldGen.Generate(ms);
            }
            if (System.Environment.GetEnvironmentVariable("VRPERF_OLD") == "1")
            {
                SteadyBalance.Use = false; World.RiverWater.CutShort = false; World.RiverWater.ManyCores = false;
                log.AppendLine("INFO  the old ways: each machine's balance worked out by Unity every step, the frame waiting for the river water's steps, run on one core");
            }
            yield return null;
            int vs0 = QualitySettings.vSyncCount, fl0 = Application.targetFrameRate;
            QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
            var cam = Camera.main != null ? Camera.main : Mining.TuftRenderer.ActiveCamera();
            if (cam == null) { log.AppendLine("FAIL  a camera to look through"); yield break; }
            var pi = Object.FindFirstObjectByType<PlayerInteractor>();
            var player = cam.GetComponentInParent<Player.SourceMovement>();
            var look = player != null ? player.GetComponent<Player.PlayerLook>() : null;
            Vector3 start = player != null ? player.transform.position : cam.transform.position;
            Vector3 fwd = cam.transform.forward; fwd.y = 0f; if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward; fwd.Normalize();
            log.AppendLine($"INFO  {Screen.width}x{Screen.height}, quality {QualitySettings.names[QualitySettings.GetQualityLevel()]}, {SystemInfo.graphicsDeviceName}, {SystemInfo.processorType}; water window {GameSettings.WaterRange}, dig ground {GameSettings.DetailRange:0} m, rocks {GameSettings.RockDistance:0} m, grass {GameSettings.GrassDistance:0} m, shadows {GameSettings.ShadowDistance:0} m");
            void Free(bool on) { if (player != null) player.enabled = !on; if (look != null) look.enabled = !on; }
            System.Action Hold(Vector3 at, Vector3 to) => () => cam.transform.SetPositionAndRotation(at, Quaternion.LookRotation(to - at));
            var gb = World.WorldGen.Bounds;
            int n = 0;
            if (System.Environment.GetEnvironmentVariable("VRPERF_ONLY") == "gpu")
            {
                Free(true);
                var stand = Hold(start + Vector3.up * 1.6f, start + Vector3.up * 1.6f + fwd * 50f);
                if (System.Environment.GetEnvironmentVariable("VRPERF_GPU") == "vr")
                {
                    yield return Settle(3000, stand);
                    yield return RunVrLook(log, cam, stand, "where you start");
                    Vector3 hill = start; float best = -1e9f; var rng = new System.Random(3);
                    for (int t = 0; t < 600; t++)
                    {
                        float x = gb.xMin + 60f + (float)rng.NextDouble() * (gb.width - 120f), z = gb.yMin + 60f + (float)rng.NextDouble() * (gb.height - 120f);
                        float y = World.WorldGen.GroundY(x, z);
                        if (y > best && World.WorldGen.Protected(x, z) < 0.01f) { best = y; hill = new Vector3(x, y, z); }
                    }
                    var top = Hold(hill + Vector3.up * 2f, new Vector3(gb.center.x, hill.y - 20f, gb.center.y));
                    yield return Settle(3000, top);
                    yield return RunVrLook(log, cam, top, "on the highest hill");
                    Free(false);
                    QualitySettings.vSyncCount = vs0; Application.targetFrameRate = fl0;
                    log.AppendLine("PASS  measured");
                    yield break;
                }
                yield return Settle(3000, stand);
                yield return RunGpu(log, reportPath, cam, stand);
                Free(false);
                QualitySettings.vSyncCount = vs0; Application.targetFrameRate = fl0;
                log.AppendLine("PASS  measured");
                yield break;
            }
            if (System.Environment.GetEnvironmentVariable("VRPERF_ONLY") == "dump")
            {
                Free(true);
                yield return Settle(3000, Hold(start + Vector3.up * 1.6f, start + Vector3.up * 1.6f + fwd * 50f));
                yield return RunDump(log, reportPath, cam, Free);
                QualitySettings.vSyncCount = vs0; Application.targetFrameRate = fl0;
                log.AppendLine("PASS  measured");
                yield break;
            }

            // standing where you start
            Free(true);
            var here = Hold(start + Vector3.up * 1.6f, start + Vector3.up * 1.6f + fwd * 50f);
            yield return Settle(3000, here);
            yield return Spot(log, reportPath, "where you start", n++, 400, here);
            yield return MovedShapes(log, "where you start");

            // by a river
            foreach (var rv in World.WorldGen.Rivers)
            {
                if (rv.creek || rv.path.Count < 30) continue;
                var q = rv.path[rv.path.Count / 2];
                Vector3 d = rv.path[rv.path.Count / 2 + 3] - rv.path[rv.path.Count / 2 - 3]; d.y = 0f; d.Normalize();
                Vector3 at = q + new Vector3(d.z, 0f, -d.x) * (rv.halfWidth + 6f); at.y = World.WorldGen.GroundY(at.x, at.z) + 1.7f;
                var river = Hold(at, q + d * 30f);
                yield return Settle(3000, river);
                yield return Spot(log, reportPath, "by a river", n++, 400, river);
                break;
            }
            if (n == 1) n++;

            // on the highest hill
            {
                Vector3 hill = start; float best = -1e9f; var rng = new System.Random(3);
                for (int t = 0; t < 600; t++)
                {
                    float x = gb.xMin + 60f + (float)rng.NextDouble() * (gb.width - 120f), z = gb.yMin + 60f + (float)rng.NextDouble() * (gb.height - 120f);
                    float y = World.WorldGen.GroundY(x, z);
                    if (y > best && World.WorldGen.Protected(x, z) < 0.01f) { best = y; hill = new Vector3(x, y, z); }
                }
                var top = Hold(hill + Vector3.up * 2f, new Vector3(gb.center.x, hill.y - 20f, gb.center.y));
                yield return Settle(3000, top);
                yield return Spot(log, reportPath, "on the highest hill, looking over the map", n++, 400, top);
            }

            // sat in an excavator's cab; then digging with it
            Free(false);
            MiniExcavator ex = null;
            foreach (var e in Object.FindObjectsByType<MiniExcavator>(FindObjectsSortMode.None)) if (ex == null || e.displayName.Contains("20 t")) ex = e;
            var site = Mining.DigSite.Instance;
            if (ex != null && pi != null && site != null)
            {
                var rb = ex.GetComponent<Rigidbody>();
                Vector3 ep = new Vector3(56f, 0f, -98f); ep.y = site.SurfaceY(ep) + 0.4f;
                rb.isKinematic = true; ex.transform.SetPositionAndRotation(ep, Quaternion.identity); rb.position = ep; rb.rotation = Quaternion.identity; rb.isKinematic = false;
                Physics.SyncTransforms();
                pi.PlaceAt(ep + Vector3.left * 4f, 90f);
                yield return Settle(3000);
                ex.Interact(pi);
                var vcam = ex.vehicleCamera;
                System.Action cab = () => { if (vcam != null) vcam.TestCabView(true, 18f, 0f); };
                for (int i = 0; i < 120; i++) { cab(); yield return null; }
                yield return Spot(log, reportPath, $"in the cab of the {ex.displayName}", n++, 400, cab);
                yield return MovedShapes(log, "in the cab");
                // digging: reach out and down, pull in and curl, lift and swing, tip out, swing back
                float t0 = Time.time;
                System.Action dig = () =>
                {
                    cab();
                    float t = (Time.time - t0) % 11f;
                    Controls.TestHeld.Clear();
                    if (t < 2.5f) { Controls.TestHeld[GameAction.BoomDown] = 0.8f; Controls.TestHeld[GameAction.StickOut] = 0.6f; }
                    else if (t < 5.5f) { Controls.TestHeld[GameAction.StickIn] = 1f; Controls.TestHeld[GameAction.ExBucketCurl] = 0.7f; Controls.TestHeld[GameAction.BoomDown] = 0.15f; }
                    else if (t < 7.5f) { Controls.TestHeld[GameAction.BoomUp] = 1f; Controls.TestHeld[GameAction.SwingLeft] = 0.8f; Controls.TestHeld[GameAction.ExBucketCurl] = 0.3f; }
                    else if (t < 9f) { Controls.TestHeld[GameAction.ExBucketDump] = 1f; Controls.TestHeld[GameAction.StickOut] = 0.5f; }
                    else { Controls.TestHeld[GameAction.SwingRight] = 0.8f; Controls.TestHeld[GameAction.BoomDown] = 0.3f; }
                };
                for (int i = 0; i < 300; i++) { dig(); yield return null; }
                yield return Spot(log, reportPath, $"digging with the {ex.displayName}", n++, 900, dig);
                yield return MovedShapes(log, "digging", dig);
                {
                    var byType = new Dictionary<string, int>();
                    foreach (var c in ex.GetComponentsInChildren<Collider>()) { string k = c.GetType().Name + (c.enabled ? "" : " (off)") + (c.isTrigger ? " (trigger)" : ""); byType.TryGetValue(k, out int v); byType[k] = v + 1; }
                    var sb = new StringBuilder(); foreach (var kv in byType) sb.Append($" {kv.Value} {kv.Key};");
                    log.AppendLine($"INFO    the {ex.displayName}'s shapes:{sb} body: {rb.interpolation}, its own balance worked out by Unity {rb.automaticInertiaTensor} / {rb.automaticCenterOfMass}, {rb.collisionDetectionMode}");
                }
                Controls.TestHeld.Clear();
                if (vcam != null) vcam.TestCabView(false);
                ex.Exit();
                for (int i = 0; i < 10; i++) yield return null;
            }
            else { log.AppendLine("INFO  no excavator to sit in"); n += 2; }

            // (Dec 3 2026, "make sure 3-4 excavators can be digging and dumping at the same time with frames holding at 50-60")
            // four excavators round one pit in the mine, each digging, swinging and tipping out, all in view
            // (round one pit: the loose dirt is worked out in one 56 m patch that follows the machine at work. Side by side over 42 m
            // each pulled the patch to itself every step, which threw the others' dirt away: 254 ms a frame)
            var dealer = Object.FindFirstObjectByType<Mining.VehicleDealer>();
            if (dealer != null && site != null)
            {
                string[] want = { "Compact Excavator 5 t", "Excavator 20 t", "Excavator 20 t High", "Excavator 20 t" };
                var four = new List<MiniExcavator>();
                Vector3 mid = Vector3.zero;
                for (int k = 0; k < want.Length; k++)
                {
                    GameObject pf = null;
                    foreach (var l in dealer.listings) if (!l.hidden && l.prefab != null && l.name.Contains(want[k]) && l.prefab.GetComponent<MiniExcavator>() != null) { pf = l.prefab; break; }
                    if (pf == null) { log.AppendLine($"INFO  no {want[k]} at the dealer"); continue; }
                    Vector3 pit = new Vector3(41f, 0f, -125f);
                    // (in a row, close, each at its own hole: every bucket has to stay within 18 m of where the patch was put, swinging
                    // out to tip too. Round one pit they dug it out from under each other and a 20 t rolled in)
                    Vector3 at = pit + new Vector3((k - 1.5f) * 4.2f, 0f, 0f); at.y = site.SurfaceY(at) + 0.4f;
                    var e = Object.Instantiate(pf, at, Quaternion.identity).GetComponent<MiniExcavator>();
                    e.fuel = e.fuelCapacity;
                    four.Add(e); mid += at;
                }
                if (four.Count > 0)
                {
                    mid /= four.Count;
                    Free(true);
                    var watch = Hold(mid + new Vector3(0f, 7f, -20f), mid + new Vector3(0f, 1f, 0f));
                    for (int i = 0; i < 120; i++) { watch(); yield return null; }
                    float t0 = Time.time;
                    System.Action work = () =>
                    {
                        watch();
                        for (int k = 0; k < four.Count; k++)
                        {
                            float t = (Time.time - t0 + k * 2.7f) % 11f;
                            var inp = new MiniExcavator.Inputs();
                            if (t < 2.5f) { inp.boom = -0.8f; inp.stick = 0.6f; }
                            else if (t < 5.5f) { inp.stick = -1f; inp.bucket = -0.7f; inp.boom = -0.15f; }
                            else if (t < 7.5f) { inp.boom = 1f; inp.swing = -0.2f; inp.bucket = -0.3f; }
                            else if (t < 9f) { inp.bucket = 1f; inp.stick = 0.5f; }
                            else { inp.swing = 0.2f; inp.boom = -0.3f; }
                            four[k].TestControl(inp);
                        }
                    };
                    for (int i = 0; i < 600; i++) { work(); yield return null; }
                    var r4 = new Result();
                    int moved0 = Grains.GrainSim.I != null ? Grains.GrainSim.I.Recentres : 0;
                    yield return Measure(1500, r4, work);
                    log.AppendLine($"INFO  {four.Count} excavators digging and tipping at once: {Line(r4)}");
                    log.AppendLine($"INFO    {Mining.DirtGrains.Live} clods, river water {World.RiverWater.ActiveBlocks} blocks; loose dirt: {(Grains.GrainSim.I != null ? Grains.GrainSim.I.AliveCount : 0)} grains, its patch moved {(Grains.GrainSim.I != null ? Grains.GrainSim.I.Recentres - moved0 : 0)} times");
                    foreach (var e in four) log.AppendLine($"INFO    {e.displayName}: cut {e.StatCut:0.00} m3, tilted {e.MaxTilt:0} deg at most, at {e.transform.position:0.0}");
                    // (the patch pulled about between them is the test's doing, not the game's: only one machine on a PC is being worked)
                    int moved4 = Grains.GrainSim.I != null ? Grains.GrainSim.I.Recentres - moved0 : 0;
                    if (moved4 > 0) log.AppendLine($"INFO  not a fair reading: the four pulled the loose dirt's patch about between them {moved4} times");
                    else log.AppendLine($"{(1000.0 / r4.ms >= 50.0 ? "PASS" : "FAIL")}  {four.Count} excavators digging and tipping at once, all worked on this PC, hold 50 frames a second ({1000.0 / r4.ms:0})");
                    yield return Spot(log, reportPath, $"{four.Count} excavators digging (again, recorded)", n++, 300, work);
                    foreach (var e in four) { e.TestControl(null); Object.Destroy(e.gameObject); }
                    for (int i = 0; i < 10; i++) yield return null;
                    Free(false);
                }
            }

            // driving a truck
            var truck = Object.FindFirstObjectByType<DumpPickup>();
            if (truck != null && pi != null)
            {
                pi.PlaceAt(truck.transform.position + truck.transform.right * -3f, 0f);
                yield return null;
                truck.Interact(pi);
                var vcam = truck.vehicleCamera;
                System.Action drive = () => { if (vcam != null) vcam.TestCabView(true, 4f, 0f); Controls.TestHeld[GameAction.DriveForward] = 0.55f; };
                for (int i = 0; i < 120; i++) { drive(); yield return null; }
                Vector3 p0 = truck.transform.position;
                var wp0 = (double[])Mining.DigSite.WakeParts.Clone();
                int made0 = World.CountryGround.Made; double cH = World.CountryGround.HeightsMs, cHard = World.CountryGround.HardMs, cW = World.CountryGround.WakeMs, cM = World.CountryGround.MakeMs, cL = World.CountryGround.LandMs, cHw = World.CountryGround.HardWaitMs, cHl = World.CountryGround.HardLoopMs;
                World.CountryGround.ResetSlowStep();
                yield return Spot(log, reportPath, $"driving the {truck.displayName}", n++, 600, drive, false);
                log.AppendLine($"INFO    it drove {Vector3.Distance(p0, truck.transform.position):0} m");
                {
                    int made = Mathf.Max(1, World.CountryGround.Made - made0);
                    { var wp = Mining.DigSite.WakeParts; int mn = Mathf.Max(1, World.CountryGround.Made - made0); log.AppendLine($"INFO    a piece waking, on average: its ground taken up {(wp[0] - wp0[0]) / mn:0.0} ms, its dirt's lists {(wp[1] - wp0[1]) / mn:0.0}, its masks {(wp[2] - wp0[2]) / mn:0.0}, what's in the ground {(wp[3] - wp0[3]) / mn:0.0}, its drawing set up {(wp[4] - wp0[4]) / mn:0.0}"); }
                    log.AppendLine($"INFO    new dig ground on the way: {World.CountryGround.Made - made0} pieces; each on average: heights {(World.CountryGround.HeightsMs - cH) / made:0.0} ms, what can't be dug {(World.CountryGround.HardMs - cHard) / made:0.0} ms, the piece itself {(World.CountryGround.WakeMs - cW) / made:0.0} ms, all its making {(World.CountryGround.MakeMs - cM) / made:0.0} ms, the hills redrawn {(World.CountryGround.LandMs - cL) / made:0.0} ms; the slowest step: {World.CountryGround.SlowStep}");
                }
                yield return Spot(log, reportPath, $"driving the {truck.displayName} (again, recorded)", n++, 200, drive);
                Controls.TestHeld.Clear();
                if (vcam != null) vcam.TestCabView(false);
                truck.Exit();
            }
            Controls.TestHeld.Clear();
            QualitySettings.vSyncCount = vs0; Application.targetFrameRate = fl0;
            log.AppendLine("PASS  measured");
        }

        // ------------------------------------------------------------------ a player's own save (VRPERF_ONLY=save, VRPERF_SAVE=its path)

        /// <summary>
        /// (Dec 8 2026, "i still drop to 20 fps when digging or dozing solo ... make sure I can hold 60fps when digging and around
        /// 90 to 100 when driving or walking") The player's own world, as they play it: a copy of their save loaded (never saved
        /// over), then walking about, dozing back and forth with their dozer, digging with their 20 t from the cab, and driving.
        /// The made-up map the other readings use has none of a played world's dug ground, clods and machines.
        /// </summary>
        /// <summary>What each thing that could be cut is worth: the same work measured with it as it is and with it changed (in turn).</summary>
        static IEnumerator Tries(StringBuilder log, string what, System.Action each)
        {
            if (System.Environment.GetEnvironmentVariable("VRPERF_TRIES") == "0") yield break;
            var tries = new (string name, System.Action on, System.Action off)[]
            {
                ("as it is", null, null),
                ("the dig ground casts no shadows", () => Mining.DigSite.TestShadows(false), () => Mining.DigSite.TestShadows(true)),
                ("cab screen cameras 6 times a second", () => CabScreen.CamRate = 6f, () => CabScreen.CamRate = 12f),
                ("cab screen cameras off", () => CabScreen.CamRate = 0.001f, () => CabScreen.CamRate = 12f),
                ("no on-screen text (GameUI off)", () => { if (GameUI.Instance != null) GameUI.Instance.enabled = false; }, () => { if (GameUI.Instance != null) GameUI.Instance.enabled = true; }),
                ("as it is (again)", null, null),
            };
            foreach (var t in tries)
            {
                t.on?.Invoke();
                for (int i = 0; i < 60; i++) { each?.Invoke(); yield return null; }
                var r = new Result();
                yield return Measure(450, r, each);
                t.off?.Invoke();
                log.AppendLine($"INFO    {what}, {t.name}: {Line(r)}");
            }
        }

        // (Dec 8 2026, "make sure that 55 to 60 fps is actually real and dosent hitch") VRPERF_FRAMES makes the dozing and digging runs long
        static int LongN => int.TryParse(System.Environment.GetEnvironmentVariable("VRPERF_FRAMES"), out int f) && f > 0 ? f : 900;
        static bool OnlyWork => System.Environment.GetEnvironmentVariable("VRPERF_WORK") == "1";

        static IEnumerator RunSave(StringBuilder log, string reportPath)
        {
            string path = System.Environment.GetEnvironmentVariable("VRPERF_SAVE");
            if (string.IsNullOrEmpty(path) || !System.IO.File.Exists(path)) { log.AppendLine($"FAIL  the save to measure is there ({path})"); yield break; }
            string err = "never finished";
            var sw = System.Diagnostics.Stopwatch.StartNew();
            yield return SaveGame.Load(path, e => err = e);
            SaveGame.CurrentName = null; // (a copy: nothing is ever saved into the player's own)
            if (err != null) { log.AppendLine($"FAIL  loaded the save ({err})"); yield break; }
            log.AppendLine($"INFO  loaded {System.IO.Path.GetFileName(path)} in {sw.Elapsed.TotalSeconds:0.0} s");
            int vs0 = QualitySettings.vSyncCount, fl0 = Application.targetFrameRate;
            QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
            for (int i = 0; i < 30; i++) yield return null;
            var cam = Camera.main != null ? Camera.main : Mining.TuftRenderer.ActiveCamera();
            var pi = Object.FindFirstObjectByType<PlayerInteractor>();
            log.AppendLine($"INFO  {Screen.width}x{Screen.height}, quality {QualitySettings.names[QualitySettings.GetQualityLevel()]}, {SystemInfo.graphicsDeviceName}, {SystemInfo.processorType}; water window {GameSettings.WaterRange}");
            var vs = Object.FindObjectsByType<VehicleBase>(FindObjectsSortMode.None);
            { var sb = new StringBuilder(); foreach (var v in vs) sb.Append($" {v.displayName} at {v.transform.position:0};"); log.AppendLine($"INFO  {vs.Length} machines:{sb}; {Mining.DigSite.All.Count} dig grounds, {Mining.DirtGrains.Live} clods"); }
            int n = 40;
            yield return Settle(3000);

            // walking about where the save left you
            Controls.TestHeld.Clear();
            float tw = Time.time;
            System.Action walk = () => { Controls.TestHeld.Clear(); Controls.TestHeld[((Time.time - tw) % 8f) < 4f ? GameAction.MoveForward : GameAction.MoveBack] = 1f; };
            for (int i = 0; i < 120; i++) { walk(); yield return null; }
            if (!OnlyWork) yield return Spot(log, reportPath, "walking about", n++, 600, walk);
            Controls.TestHeld.Clear();
            for (int i = 0; i < 10; i++) yield return null;

            VehicleBase Pick(System.Func<VehicleBase, bool> f) { foreach (var v in vs) if (v != null && f(v)) return v; return null; }
            // dozing: blade down a little and push, blade up and back, again
            var dz = Pick(v => v is Bulldozer && v.displayName.Contains("22 t")) ?? Pick(v => v is Bulldozer);
            if (dz != null && pi != null)
            {
                var d = (Bulldozer)dz;
                pi.PlaceAt(d.transform.position - d.transform.right * 3f, 0f);
                yield return null;
                d.SetBlade(0f);
                d.Interact(pi);
                var vcam = d.vehicleCamera;
                float t0 = Time.time; Vector3 p0 = d.transform.position; int most = 0;
                System.Action doze = () =>
                {
                    if (vcam != null) vcam.TestCabView(true, 10f, 0f);
                    Controls.TestHeld.Clear();
                    float t = (Time.time - t0) % 14f;
                    if (t < 0.8f) { Controls.TestHeld[GameAction.BladeDown] = 1f; Controls.TestHeld[GameAction.DriveForward] = 0.8f; }
                    else if (t < 8f) Controls.TestHeld[GameAction.DriveForward] = 0.8f;
                    else if (t < 8.8f) Controls.TestHeld[GameAction.BladeUp] = 1f;
                    else Controls.TestHeld[GameAction.DriveBack] = 0.8f;
                    most = Mathf.Max(most, Mining.DirtGrains.Live);
                };
                for (int i = 0; i < 300; i++) { doze(); yield return null; }
                yield return Spot(log, reportPath, $"dozing with the {d.displayName}", n++, LongN, doze);
                yield return Tries(log, "dozing", doze);
                log.AppendLine($"INFO    up to {most} clods; it went {Vector3.Distance(p0, d.transform.position):0} m from where it was");
                Controls.TestHeld.Clear();
                if (vcam != null) vcam.TestCabView(false);
                d.Exit();
                for (int i = 0; i < 10; i++) yield return null;
            }
            else log.AppendLine("INFO  no dozer in the save");

            // digging from the cab of the 20 t
            var ex = (MiniExcavator)(Pick(v => v is MiniExcavator && v.displayName.Contains("20 t")) ?? Pick(v => v is MiniExcavator));
            if (ex != null && pi != null)
            {
                pi.PlaceAt(ex.transform.position - ex.transform.right * 4f, 0f);
                yield return null;
                ex.Interact(pi);
                var vcam = ex.vehicleCamera;
                System.Action cab = () => { if (vcam != null) vcam.TestCabView(true, 18f, 0f); };
                float t0 = Time.time;
                System.Action dig = () =>
                {
                    cab();
                    float t = (Time.time - t0) % 11f;
                    Controls.TestHeld.Clear();
                    if (t < 2.5f) { Controls.TestHeld[GameAction.BoomDown] = 0.8f; Controls.TestHeld[GameAction.StickOut] = 0.6f; }
                    else if (t < 5.5f) { Controls.TestHeld[GameAction.StickIn] = 1f; Controls.TestHeld[GameAction.ExBucketCurl] = 0.7f; Controls.TestHeld[GameAction.BoomDown] = 0.15f; }
                    else if (t < 7.5f) { Controls.TestHeld[GameAction.BoomUp] = 1f; Controls.TestHeld[GameAction.SwingLeft] = 0.8f; Controls.TestHeld[GameAction.ExBucketCurl] = 0.3f; }
                    else if (t < 9f) { Controls.TestHeld[GameAction.ExBucketDump] = 1f; Controls.TestHeld[GameAction.StickOut] = 0.5f; }
                    else { Controls.TestHeld[GameAction.SwingRight] = 0.8f; Controls.TestHeld[GameAction.BoomDown] = 0.3f; }
                };
                for (int i = 0; i < 300; i++) { dig(); yield return null; }
                yield return Spot(log, reportPath, $"digging with the {ex.displayName}", n++, LongN, dig);
                yield return Tries(log, "digging", dig);
                log.AppendLine($"INFO    cut {ex.StatCut:0.00} m3; loose dirt {(Grains.GrainSim.I != null ? Grains.GrainSim.I.AliveCount : 0)} grains, {Mining.DirtGrains.Live} clods");
                Controls.TestHeld.Clear();
                if (vcam != null) vcam.TestCabView(false);
                ex.Exit();
                for (int i = 0; i < 10; i++) yield return null;
            }
            else log.AppendLine("INFO  no excavator in the save");

            // driving: a pickup or truck of the save's
            var tr = (DumpPickup)(Pick(v => v is DumpPickup && !v.displayName.Contains(" t")) ?? Pick(v => v is DumpPickup));
            if (tr != null && pi != null && !OnlyWork)
            {
                pi.PlaceAt(tr.transform.position - tr.transform.right * 3f, 0f);
                yield return null;
                tr.Interact(pi);
                var vcam = tr.vehicleCamera;
                float t0 = Time.time;
                System.Action drive = () => { if (vcam != null) vcam.TestCabView(true, 4f, 0f); Controls.TestHeld.Clear(); Controls.TestHeld[GameAction.DriveForward] = 0.6f; Controls.TestHeld[((Time.time - t0) % 12f) < 6f ? GameAction.SteerLeft : GameAction.SteerRight] = 0.25f; };
                for (int i = 0; i < 120; i++) { drive(); yield return null; }
                Vector3 p0 = tr.transform.position;
                yield return Spot(log, reportPath, $"driving the {tr.displayName}", n++, 900, drive);
                log.AppendLine($"INFO    it drove {Vector3.Distance(p0, tr.transform.position):0} m");
                Controls.TestHeld.Clear();
                if (vcam != null) vcam.TestCabView(false);
                tr.Exit();
            }
            else log.AppendLine("INFO  no truck in the save");
            Controls.TestHeld.Clear();
            QualitySettings.vSyncCount = vs0; Application.targetFrameRate = fl0;
            log.AppendLine("PASS  measured");
        }

        // ------------------------------------------------------------------ four players, four excavators (NETBOT_SCRIPT=vrperf)

        /// <summary>
        /// (Dec 4 2026, "make sure 3-4 excavators can be digging and dumping at the same time with frames holding at 50-60") The same
        /// four excavators in a row, as it is in a real game with friends: four copies of the game on this PC over the local test
        /// link, each player sat in their own machine, digging and tipping. Only the host's frames count (the others are small
        /// windows): its PC works one machine and shows the other three. Run by the bot: -nettest host|join 27960 -netbot folder
        /// role 4, with NETBOT_SCRIPT=vrperf. Roles: host, join, join2, join3.
        /// </summary>
        public static IEnumerator RunNet(string role, string dir, int crew)
        {
            var log = new StringBuilder();
            string[] roles = { "host", "join", "join2", "join3" };
            int me = System.Math.Max(0, System.Array.IndexOf(roles, role));
            bool host = me == 0;
            string reportPath = System.IO.Path.Combine(dir, role + ".txt");
            void Flush() { try { System.IO.File.WriteAllText(reportPath, log.ToString()); } catch { } }
            void Mark(string step) { try { System.IO.File.WriteAllText(System.IO.Path.Combine(dir, $"{role}.{step}"), ""); } catch { } }
            bool Has(string who, string step) => System.IO.File.Exists(System.IO.Path.Combine(dir, $"{who}.{step}"));
            bool AllAt(string step) { for (int k = 0; k < crew; k++) if (!Has(roles[k], step)) return false; return true; }
            IEnumerator Until(System.Func<bool> c, float secs, string what)
            {
                float u0 = Time.realtimeSinceStartup; bool ok = false;
                while (Time.realtimeSinceStartup - u0 < secs) { try { ok = c(); } catch { ok = false; } if (ok) break; yield return null; }
                log.AppendLine($"{(ok ? "PASS" : "FAIL")}  {what}  ({Time.realtimeSinceStartup - u0:0.0} s)"); Flush();
            }
            var net = Net.NetSession.Instance;
            if (net == null) { log.AppendLine("FAIL  the multiplayer is there"); Flush(); Application.Quit(); yield break; }
            QualitySettings.vSyncCount = 0; Application.targetFrameRate = host ? -1 : 60;
            if (host) { net.Host(); yield return Until(() => Net.NetSession.InSession && net.IsHost, 10f, "the host's game is up"); Mark("hosted"); }
            else
            {
                yield return Until(() => Has("host", "hosted"), 180f, "the host is up");
                float w0 = Time.realtimeSinceStartup; while (Time.realtimeSinceStartup - w0 < 2f + me * 4f) yield return null;
                net.JoinLan();
                yield return Until(() => Net.NetSession.InSession && !net.IsHost, 40f, "joined the host's game");
            }
            yield return Until(() => net.CrewSize == crew, 120f, $"all {crew} players are in");
            yield return Until(() => GameUI.Instance != null && !GameUI.Instance.InMainMenu, 30f, "in the world");
            Mark("in");
            yield return Until(() => AllAt("in"), 120f, "everyone is in the world");
            for (int i = 0; i < 120; i++) yield return null;

            var site = Mining.DigSite.Instance;
            var dealer = Object.FindFirstObjectByType<Mining.VehicleDealer>();
            var pi = Object.FindFirstObjectByType<PlayerInteractor>(FindObjectsInactive.Include);
            if (site == null || dealer == null || pi == null) { log.AppendLine("FAIL  the mine, the dealer and you are there"); Flush(); Mark("placed"); Mark("digging"); Mark("done"); Application.Quit(); yield break; }
            string[] want = { "Compact Excavator 5 t", "Excavator 20 t", "Excavator 20 t High", "Excavator 20 t" };
            Vector3 pit = new Vector3(41f, 0f, -125f);
            Vector3 Place(int k) { Vector3 a = pit + new Vector3((k - 1.5f) * 4.2f, 0f, 0f); a.y = site.SurfaceY(a) + 0.4f; return a; }
            Vector3 at = Place(me);
            pi.PlaceAt(Mining.VehicleDealer.GroundAt(at + new Vector3(0f, 0f, -5f)) + Vector3.up * 0.3f, 0f);
            { float w0 = Time.realtimeSinceStartup; while (Time.realtimeSinceStartup - w0 < me * 1.5f) yield return null; }
            int li = -1; for (int i = 0; i < dealer.listings.Length; i++) if (li < 0 && !dealer.listings[i].hidden && dealer.listings[i].prefab != null && dealer.listings[i].name.Contains(want[me]) && dealer.listings[i].prefab.GetComponent<MiniExcavator>() != null) li = i;
            if (li >= 0) dealer.DevDeliver(li);
            for (int i = 0; i < 10; i++) yield return null;
            MiniExcavator ex = null;
            foreach (var v in VehicleBase.All) if (v is MiniExcavator m && m != null && m.NetId >= Net.NetSession.SpawnIdBase && !m.NetRemote) ex = m;
            if (ex == null) { log.AppendLine($"FAIL  a {want[me]} of your own from the dealer"); Flush(); Mark("placed"); Mark("digging"); Mark("done"); if (!host) Application.Quit(); yield break; }
            {
                var rb = ex.GetComponent<Rigidbody>();
                rb.isKinematic = true; ex.transform.SetPositionAndRotation(at, Quaternion.identity); rb.position = at; rb.rotation = Quaternion.identity; rb.isKinematic = false;
                Physics.SyncTransforms();
                ex.fuel = ex.fuelCapacity;
            }
            for (int i = 0; i < 30; i++) yield return null;
            ex.Interact(pi);
            for (int i = 0; i < 30; i++) yield return null;
            log.AppendLine($"INFO  {role}: in the {ex.displayName} at {ex.transform.position:0.0} (sat in it: {ex.Occupied}), {Screen.width}x{Screen.height}, quality {QualitySettings.names[QualitySettings.GetQualityLevel()]}");
            Mark("placed");
            yield return Until(() => AllAt("placed"), 120f, "everyone is sat in their excavator");

            var vcam = ex.vehicleCamera;
            float yawLook = 0f;
            Camera friendCam = null;
            bool friendsIdle = System.Environment.GetEnvironmentVariable("VRPERF_IDLE") == "1";
            if (friendsIdle) log.AppendLine("INFO  the friends sit still in their machines this time");
            float t0 = Time.time;
            System.Action work = () =>
            {
                if (vcam != null && vcam.enabled) vcam.TestCabView(true, 12f, yawLook);
                // (a friend's copy draws into a corner of its window: four full pictures at once is the graphics card's work, not the game's)
                if (!host) foreach (var c in Camera.allCameras) { if (c.rect.width > 0.2f) c.rect = new Rect(0f, 0f, 0.05f, 0.05f); if (friendCam == null) friendCam = c; else if (c != friendCam) c.enabled = false; }
                if (!host && Time.frameCount % 4 != 0 && friendCam != null) friendCam.enabled = false; else if (!host && friendCam != null) friendCam.enabled = true;
                float t = (Time.time - t0 + me * 2.7f) % 11f;
                var inp = new MiniExcavator.Inputs();
                // (VRPERF_IDLE=1: the friends sit still in their machines, to tell their digging from four copies sharing one PC)
                if (!host && friendsIdle) { }
                else if (t < 2.5f) { inp.boom = -0.8f; inp.stick = 0.6f; }
                else if (t < 5.5f) { inp.stick = -1f; inp.bucket = -0.7f; inp.boom = -0.15f; }
                else if (t < 7.5f) { inp.boom = 1f; inp.swing = -0.2f; inp.bucket = -0.3f; }
                else if (t < 9f) { inp.bucket = 1f; inp.stick = 0.5f; }
                else { inp.swing = 0.2f; inp.boom = -0.3f; }
                ex.TestControl(inp);
            };
            Mark("digging");
            if (!host)
            {
                // a friend: dig till the host has its numbers, say how this copy ran, and go
                var sw = System.Diagnostics.Stopwatch.StartNew(); int frames = 0; float worst = 0f; var one = System.Diagnostics.Stopwatch.StartNew();
                while (!Has("host", "done") && sw.Elapsed.TotalSeconds < 600.0) { work(); one.Restart(); yield return null; frames++; if (frames > 300) worst = Mathf.Max(worst, (float)one.Elapsed.TotalMilliseconds); }
                log.AppendLine($"INFO  {role}: dug for {sw.Elapsed.TotalSeconds:0} s at {frames / System.Math.Max(0.1, sw.Elapsed.TotalSeconds):0} frames a second (worst frame {worst:0} ms); cut {ex.StatCut:0.00} m3, tilted {ex.MaxTilt:0} deg at most; {(Grains.GrainSim.I != null ? Grains.GrainSim.I.AliveCount : 0)} grains of its own");
                Flush();
                Application.Quit();
                yield break;
            }
            yield return Until(() => AllAt("digging"), 60f, "everyone is digging");
            // the friends' machines, as this game has them
            var theirs = new List<MiniExcavator>();
            foreach (var v in VehicleBase.All) if (v is MiniExcavator m && m != null && m != ex && m.NetRemote && m.NetId >= Net.NetSession.SpawnIdBase) theirs.Add(m);
            Camera Cam() => Camera.main != null ? Camera.main : Mining.TuftRenderer.ActiveCamera();
            int InView()
            {
                var c = Cam(); if (c == null) return -1;
                var planes = GeometryUtility.CalculateFrustumPlanes(c); int n = 0;
                foreach (var m in theirs) { if (m == null) continue; var b = new Bounds(m.transform.position + Vector3.up * 1.5f, Vector3.one * 3f); if (GeometryUtility.TestPlanesAABB(planes, b)) n++; }
                return n;
            }
            // look across at the others from the cab: whichever way has them in view
            int bestSeen = -1; float bestYaw = 0f;
            foreach (float y in new[] { 55f, -55f, 35f, -35f })
            {
                yawLook = y; for (int i = 0; i < 20; i++) { work(); yield return null; }
                int s = InView(); if (s > bestSeen) { bestSeen = s; bestYaw = y; }
            }
            yawLook = bestYaw;
            for (int i = 0; i < 900; i++) { work(); yield return null; }
            int driven = 0, streamed = 0; foreach (var m in theirs) { if (m.NetRemoteDriven) driven++; if (Grains.GrainNet.Streamed(m.NetId)) streamed++; }
            log.AppendLine($"INFO  the host sees {theirs.Count} friends' excavators: {driven} being driven, {streamed} with their bucket's dirt shown grain for grain; {InView()} of them in view from the cab");
            int moved0 = Grains.GrainSim.I != null ? Grains.GrainSim.I.Recentres : 0;
            var r = new Result();
            yield return Measure(1500, r, work);
            log.AppendLine($"INFO  host, from the cab, {crew} players each digging and tipping: {Line(r)}");
            log.AppendLine($"INFO    {Mining.DirtGrains.Live} clods; loose dirt worked here: {(Grains.GrainSim.I != null ? Grains.GrainSim.I.AliveCount : 0)} grains, its patch moved {(Grains.GrainSim.I != null ? Grains.GrainSim.I.Recentres - moved0 : 0)} times; friends' grains shown here: {Grains.GrainNet.GhostCount}");
            double cabMs = r.ms;
            Flush();
            yield return Spot(log, reportPath, "host, from the cab (again, recorded)", 20, 300, work);
            Flush();
            // from outside, all four in view (the same view as the four worked on one PC)
            Vector3 mid = (Place(0) + Place(crew - 1)) * 0.5f;
            var cam = Cam();
            double outMs = -1;
            if (cam != null)
            {
                if (vcam != null) vcam.enabled = false;
                Vector3 cp = mid + new Vector3(0f, 7f, -20f); Quaternion cq = Quaternion.LookRotation(mid + new Vector3(0f, 1f, 0f) - cp);
                System.Action outside = () => { cam.transform.SetPositionAndRotation(cp, cq); work(); };
                for (int i = 0; i < 200; i++) { outside(); yield return null; }
                var r2 = new Result();
                int seen = InView();
                yield return Measure(1200, r2, outside);
                log.AppendLine($"INFO  host, watching from outside ({seen} friends' machines in view): {Line(r2)}");
                outMs = r2.ms;
                yield return Spot(log, reportPath, "host, from outside (again, recorded)", 21, 300, outside);
                if (vcam != null) vcam.enabled = true;
            }
            foreach (var m in theirs) if (m != null) log.AppendLine($"INFO    friend's {m.displayName}: at {m.transform.position:0.0}, driven {m.NetRemoteDriven}");
            log.AppendLine($"INFO    host's {ex.displayName}: cut {ex.StatCut:0.00} m3, tilted {ex.MaxTilt:0} deg at most");
            double slow = System.Math.Max(cabMs, outMs);
            bool fair = theirs.Count == crew - 1 && driven == crew - 1;
            if (!fair) log.AppendLine($"INFO  not a fair reading: {theirs.Count} friends' excavators here, {driven} of them driven");
            else log.AppendLine($"{(1000.0 / slow >= 50.0 ? "PASS" : "FAIL")}  {crew} players each digging and tipping with their own excavator: the host holds 50 frames a second ({1000.0 / cabMs:0} from the cab, {(outMs > 0 ? 1000.0 / outMs : 0):0} from outside)");
            Flush();
            Mark("done");
            { float w0 = Time.realtimeSinceStartup; while (Time.realtimeSinceStartup - w0 < 4f) yield return null; }
            Application.Quit();
        }

        // ------------------------------------------------------------------ tipping a big dump truck (VRPERF_ONLY=dump)

        /// <summary>
        /// (Dec 4 2026, "make sure dumping a large dump trucks is smooth") A full box of grain dirt tipped out on the mine's ground,
        /// for the big trucks: what a frame costs with the box full and still, while it tips and the load runs out, and as the
        /// heap settles after. The last truck is tipped again with Unity's recording on, onto the heaps already there.
        /// </summary>
        static IEnumerator RunDump(StringBuilder log, string reportPath, Camera cam, System.Action<bool> free)
        {
            var site = Mining.DigSite.Instance;
            var dealer = Object.FindFirstObjectByType<Mining.VehicleDealer>();
            var sim = Grains.GrainSim.Ensure();
            if (site == null || dealer == null || sim == null) { log.AppendLine("FAIL  the mine, the dealer and the grain dirt are there"); yield break; }
            free(true);
            string only = System.Environment.GetEnvironmentVariable("VRPERF_TRUCK");
            string[] names = string.IsNullOrEmpty(only) ? new[] { "Haul Truck 25t", "Articulated Haul Truck 50 t", "Articulated Haul Truck 50 t", "Articulated Haul Truck 50 t", "Haul Truck 25t" } : new[] { only, only, only, only, only };
            int n = 30;
            for (int k = 0; k < names.Length; k++)
            {
                string nm = names[k]; bool rec = k == 2;
                // (the last two: loaded and driven off, as you do: tipped 75 m and more from the dig, where the loose dirt's patch isn't. Its
                // load is a heap till the box goes up; then the patch comes over to the truck and the dirt left at the dig is put back as ground)
                bool far = k >= 3;
                GameObject pf = null;
                foreach (var l in dealer.listings) if (pf == null && !l.hidden && l.prefab != null && l.prefab.GetComponent<DumpPickup>() != null && l.name.Contains(nm)) pf = l.prefab;
                if (pf == null) { log.AppendLine($"INFO  no {nm} at the dealer"); continue; }
                Vector3 at = new Vector3(41f + 9f * Mathf.Min(k, 1), 0f, -118f);
                Mining.DigSite ground = site;
                if (far)
                {
                    bool found = false;
                    foreach (var d in new[] { new Vector3(-75f, 0f, 0f), new Vector3(75f, 0f, 0f), new Vector3(0f, 0f, 75f), new Vector3(0f, 0f, -75f), new Vector3(-110f, 0f, 0f), new Vector3(0f, 0f, 110f), new Vector3(110f, 0f, 0f) })
                    {
                        Vector3 c = at + d * (k == 4 ? 1.45f : 1f); var g = Mining.DigSite.At(c);
                        if (g == null || !g.Contains(c) || !g.Contains(c + Vector3.forward * 8f) || !g.Contains(c - Vector3.forward * 12f)) continue;
                        at = c; ground = g; found = true; break;
                    }
                    if (!found) { log.AppendLine($"INFO  {nm}: nowhere 75 m off on dig ground to tip it"); continue; }
                }
                at.y = ground.SurfaceY(at) + 1.2f;
                var tk = Object.Instantiate(pf, at, Quaternion.identity).GetComponent<DumpPickup>();
                tk.fuel = tk.fuelCapacity;
                var vol = tk.bedVolume;
                Vector3 look = vol.bounds.center - tk.transform.forward * 5f;
                Vector3 cp = look + tk.transform.right * 13f - tk.transform.forward * 5f + Vector3.up * 5f; Quaternion cq = Quaternion.LookRotation(look - cp);
                System.Action watch = () => cam.transform.SetPositionAndRotation(cp, cq);
                for (int i = 0; i < 150; i++) { watch(); yield return null; }
                for (int i = 0; i < 30; i++) { watch(); yield return null; }
                // (a box the loose dirt's patch already reaches is grain steel from the start: the load goes in on top, a tenth at a time)
                int moved0 = sim.Recentres;
                if (far) { for (int i = 0; i < 60; i++) { watch(); yield return null; } log.AppendLine($"INFO  {nm}, hauled {Vector3.Distance(at, new Vector3(41f, at.y, -118f)):0} m from the dig (on {(ground == site ? "the mine's ground" : "another piece of ground")}): grain steel before it's raised {tk.GrainBed}"); tk.load = new Mining.MaterialLoad(tk.capacity, 0f); }
                else if (tk.GrainBed) for (int j = 0; j < 10; j++) { tk.Receive(new Mining.MaterialLoad(tk.capacity * 0.1f, 0f)); for (int i = 0; i < 25; i++) { watch(); yield return null; } }
                else { tk.load = new Mining.MaterialLoad(tk.capacity, 0f); sim.Center(vol.bounds.center); }
                // the load turns to grains, packed in from the floor, and comes to rest
                int same = 0, last = -1;
                for (int i = 0; i < 1500 && same < 90 && !far; i++) { watch(); yield return null; int now = tk.GrainBedTool != null ? tk.GrainBedTool.Inside : 0; if (now == last && now > 0) same++; else { same = 0; last = now; } }
                for (int i = 0; i < 200; i++) { watch(); yield return null; }
                float v0 = tk.load.volume;
                log.AppendLine($"INFO  {nm}: its {tk.capacity:0.0} m3 box holds {v0:0.0} m3 as {(tk.GrainBedTool != null ? tk.GrainBedTool.Inside : 0)} grains (grain steel {tk.GrainBed}); {sim.AliveCount} grains in all");
                if ((!tk.GrainBed && !far) || v0 < tk.capacity * 0.3f) { log.AppendLine($"FAIL  {nm}: a full box of grain dirt to tip"); Object.Destroy(tk.gameObject); continue; }
                var r0 = new Result();
                yield return Measure(300, r0, watch);
                log.AppendLine($"INFO  {nm}, full and still: {Line(r0)}");
                // tip it as the game does (its own tilt speed), and hold it up till the box is empty and 3 s more
                tk.gateSetting = 0;
                float t0 = Time.time, emptyAt = -1f, looseAt = -1f; int sec = -1; var secMs = new System.Diagnostics.Stopwatch(); int secFrames = 0; float secWorst = 0f; var one = new System.Diagnostics.Stopwatch();
                var perSec = new StringBuilder();
                System.Action tip = () =>
                {
                    watch();
                    float tt = Time.time - t0;
                    tk.SetTilt(Mathf.Min(tk.maxTilt, tt * tk.tiltSpeed));
                    if (looseAt < 0f && tk.load.volume < v0 * 0.95f) looseAt = tt;
                    if (emptyAt < 0f && tk.load.volume < v0 * 0.05f) emptyAt = tt;
                    if (secFrames > 0) secWorst = Mathf.Max(secWorst, (float)one.Elapsed.TotalMilliseconds);
                    one.Restart();
                    if (Mathf.FloorToInt(tt) != sec)
                    {
                        if (secFrames > 0) perSec.Append($" {sec}s:{secMs.Elapsed.TotalMilliseconds / secFrames:0.0}/{secWorst:0}ms({tk.load.volume / Mathf.Max(0.01f, v0) * 100f:0}%)");
                        sec = Mathf.FloorToInt(tt); secMs.Restart(); secFrames = 0; secWorst = 0f;
                    }
                    secFrames++;
                };
                System.Func<bool> done = () => Time.time - t0 > 40f || (emptyAt >= 0f && Time.time - t0 > emptyAt + 3f);
                if (rec && Debug.isDebugBuild)
                {
                    UnityEngine.Profiling.Profiler.logFile = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(reportPath)), $"perf_spot{n}");
                    UnityEngine.Profiling.Profiler.enableBinaryLog = true;
                }
                var r1 = new Result();
                int recFrames = 0;
                yield return Measure(100000, r1, () => { tip(); if (rec && Debug.isDebugBuild && looseAt >= 0f && recFrames < 260) { UnityEngine.Profiling.Profiler.enabled = true; recFrames++; } else if (UnityEngine.Profiling.Profiler.enabled && recFrames >= 260) UnityEngine.Profiling.Profiler.enabled = false; }, done);
                if (rec && Debug.isDebugBuild) { UnityEngine.Profiling.Profiler.enabled = false; UnityEngine.Profiling.Profiler.enableBinaryLog = false; UnityEngine.Profiling.Profiler.logFile = ""; }
                log.AppendLine($"INFO  {nm}, tipping {v0:0.0} m3{(rec ? " (Unity recording part of it: slower)" : "")}{(far ? $" away from the dig (the loose dirt's patch moved {sim.Recentres - moved0} times)" : "")}: {Line(r1)}");
                log.AppendLine($"INFO    it let go at {looseAt:0.0} s, empty at {emptyAt:0.0} s, {tk.load.volume:0.00} m3 left; {sim.AliveCount} grains in all, {Mining.DirtGrains.Live} clods; each second, average/worst frame (load left):{perSec}");
                if (!rec) log.AppendLine($"{(r1.ms <= 20.0 && r1.p99 <= 33.4 && r1.worst <= 50.0 ? "PASS" : "FAIL")}  {nm}{(far ? ", hauled off" : "")}: tipping a full box holds 50 frames a second, no frame in 100 over 33 ms and none over 50 ({1000.0 / r1.ms:0} fps, 1 in 100 over {r1.p99:0.0} ms, worst {r1.worst:0.0})");
                var r2 = new Result();
                yield return Measure(400, r2, tip);
                log.AppendLine($"INFO  {nm}, the heap settling after: {Line(r2)}");
                for (float t = 0f; t < 3f; t += Time.deltaTime) { watch(); tk.SetTilt(Mathf.Max(0f, tk.Tilt - tk.maxTilt * Time.deltaTime / 3f)); yield return null; }
                Object.Destroy(tk.gameObject);
                for (int i = 0; i < 300; i++) { watch(); yield return null; }
                n++;
            }
            // what moving the loose dirt's patch costs, part by part (it moves when a box is raised away from it)
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                sim.Snapshot(out var gp, out var gs);
                double snapMs = sw.Elapsed.TotalMilliseconds;
                int gn = Grains.GrainSim.GN; float fc = Grains.GrainGround.FC; Vector3 wc = sim.WindowCenter; float sum = 0f;
                sw.Restart();
                for (int z = 0; z < gn; z++) for (int x = 0; x < gn; x++) sum += Grains.GrainGround.Height(wc.x + (x - gn / 2) * Grains.GrainGround.FC, wc.z + (z - gn / 2) * Grains.GrainGround.FC);
                double readMs = sw.Elapsed.TotalMilliseconds;
                sw.Restart();
                for (int z = 0; z < gn; z++) for (int x = 0; x < gn; x++) sum += Grains.GrainGround.Height(wc.x + (x - gn / 2) * fc, wc.z + (z - gn / 2) * fc);
                double read2Ms = sw.Elapsed.TotalMilliseconds;
                {
                    float x0 = sim.gx0, z0 = sim.gz0; var a = new float[gn * gn]; var b = new float[gn * gn];
                    sw.Restart(); Grains.GrainGround.Heights(x0, z0, fc, gn, 0, gn - 1, a); double bulkMs = sw.Elapsed.TotalMilliseconds;
                    Grains.GrainGround.GridRead = false; Grains.GrainGround.Heights(x0, z0, fc, gn, 0, gn - 1, b); Grains.GrainGround.GridRead = true;
                    float worstD = 0f; int off = 0; for (int i = 0; i < a.Length; i++) { float dd = Mathf.Abs(a[i] - b[i]); if (dd > worstD) worstD = dd; if (dd > 0.002f) off++; }
                    log.AppendLine($"INFO  the ground under the patch read in one go: {bulkMs:0.0} ms; against one by one, {off} of {a.Length} points differ by more than 2 mm (most {worstD * 1000f:0.0} mm)");
                    log.AppendLine($"{(off == 0 ? "PASS" : "FAIL")}  the ground read in one go is the same ground ({off} points off, most {worstD * 1000f:0.0} mm)");
                }
                int alive = sim.AliveCount;
                Vector3 back = wc;
                sw.Restart(); sim.Center(new Vector3(41f, 0f, -118f)); double c1 = sw.Elapsed.TotalMilliseconds; int alive1 = sim.AliveCount;
                for (int i = 0; i < 30; i++) yield return null;
                sw.Restart(); sim.Center(back); double c2 = sw.Elapsed.TotalMilliseconds;
                for (int i = 0; i < 30; i++) yield return null;
                sw.Restart(); sim.Center(new Vector3(41f, 0f, -118f)); double c3 = sw.Elapsed.TotalMilliseconds;
                log.AppendLine($"INFO  moving the loose dirt's patch ({gn} x {gn} ground points, {alive} grains out): a copy of every grain read back {snapMs:0.0} ms; the ground under it read {readMs:0.0} ms ({read2Ms:0.0} with the square's size looked up once); the whole move {c1:0.0} ms with {alive} grains to put back as ground, {c2:0.0} ms with {alive1}, {c3:0.0} ms again");
            }
            free(false);
        }

        // ------------------------------------------------------------------ the graphics card at headset size (VRPERF_ONLY=gpu)

        /// <summary>
        /// (Dec 4 2026, "run vrperf at 3840x2160 and measure each quality tier ... what each effect costs there") The game's picture
        /// drawn at 3840 x 2160 (about what a Quest 3 wants over Link) off the screen, standing where you start: every quality
        /// preset, then from Ultra each dear thing switched off on its own, to see what it costs the graphics card. Nothing is
        /// saved: the presets and switches are set on the camera for the run and put back. VRPERF_RES=WxH for another size.
        /// </summary>
        // Ultra with every distance at its furthest, drawn at a headset's size (both eyes' pixels in one picture: the graphics
        // card's work per pixel, not the two-eyes cost on the processor)
        static IEnumerator RunVrLook(StringBuilder log, Camera cam, System.Action hold, string where)
        {
            int w = 4128, h = 2208;
            string rs = System.Environment.GetEnvironmentVariable("VRPERF_RES");
            if (!string.IsNullOrEmpty(rs) && rs.Contains("x")) { int.TryParse(rs.Split('x')[0], out w); int.TryParse(rs.Split('x')[1], out h); }
            var hd = cam.GetComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalCameraData>();
            if (hd == null) { log.AppendLine("FAIL  the camera's HDRP settings"); yield break; }
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { name = "VrPerf picture" };
            int q0 = QualitySettings.GetQualityLevel();
            void Apply() { cam.targetTexture = null; GraphicsApply.PostFx(); GraphicsApply.Cameras(); cam.targetTexture = rt; }
            IEnumerator M(string name, int settle = 60)
            {
                for (int i = 0; i < settle; i++) { hold(); yield return null; }
                var r = new Result();
                yield return Measure(150, r, hold);
                log.AppendLine($"INFO  {where}, {w}x{h}, {name}: graphics card {r.gpu:0.0} ms ({r.ms:0.0} ms a frame, 1 in 100 over {r.p99:0.0}, worst {r.worst:0.0}; main thread {r.main:0.0}, render thread {r.render:0.0}; {r.batches:0} batches, {r.tris:0}k triangles; drawn at {AutoRes.Now:0}%)");
            }
            QualitySettings.SetQualityLevel(QualitySettings.names.Length - 1, true); Apply();
            yield return M($"Ultra, distances as set (shadows {GameSettings.ShadowDistance:0} m, grass {GameSettings.GrassDistance:0} m, dig ground {GameSettings.DetailRange:0} m)", 90);
            // every distance at its furthest (the sliders' ends)
            void Grass(float m) { foreach (var s in Mining.DigSite.All) if (s != null) s.grassDrawDistance = m; foreach (var t in Object.FindObjectsByType<World.LowPolyTerrain>(FindObjectsSortMode.None)) t.grassDrawDistance = m * 0.92f; }
            var vgo = new GameObject("VrPerf volume"); var vol = vgo.AddComponent<UnityEngine.Rendering.Volume>(); vol.isGlobal = true; vol.priority = 2000f; vol.sharedProfile = ScriptableObject.CreateInstance<UnityEngine.Rendering.VolumeProfile>();
            var sh = vol.sharedProfile.Add<UnityEngine.Rendering.HighDefinition.HDShadowSettings>();
            sh.maxShadowDistance.overrideState = true; sh.maxShadowDistance.value = 400f;
            Grass(250f); World.CountryGround.SetRange(160f);
            yield return Settle(4000, hold);
            Grass(250f); // (dig ground made since)
            yield return M("Ultra, everything out to its furthest (shadows 400 m, grass 250 m, dig ground 160 m)", 120);
            foreach (float p in new[] { 85f, 75f, 65f }) { AutoRes.TestForce = p; yield return M($"the same at {p:0}% of the pixels each way"); }
            AutoRes.TestForce = 0f;
            hd.customRenderingSettings = true;
            var cl = UnityEngine.Rendering.HighDefinition.FrameSettingsField.VolumetricClouds;
            hd.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)cl] = true; hd.renderingPathCustomFrameSettings.SetEnabled(cl, false);
            yield return M("the same at full pixels with flat clouds (no volumetric ones)");
            hd.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)cl] = false; hd.renderingPathCustomFrameSettings.SetEnabled(cl, true);
            Apply();
            foreach (var (hz, budget) in new[] { (72, 13.9f), (90, 11.1f) })
            {
                AutoRes.TestOn = true; AutoRes.TestBudgetMs = budget * 0.9f; AutoRes.Now = 100f;
                for (int i = 0; i < 500; i++) { hold(); yield return null; }
                var ra = new Result();
                yield return Measure(200, ra, hold);
                log.AppendLine($"INFO  {where}, {w}x{h}, Ultra at its furthest with automatic resolution for a {hz} Hz headset: settled at {AutoRes.Now:0}% of the pixels each way, graphics card {ra.gpu:0.0} ms (1 frame in 100 over {ra.p99:0.0} ms, worst {ra.worst:0.0})");
                log.AppendLine($"{(ra.gpu <= budget ? "PASS" : "FAIL")}  {where}: Ultra at its furthest fits a {hz} Hz headset's {budget:0.0} ms on this graphics card with automatic resolution ({ra.gpu:0.0} ms at {AutoRes.Now:0}%)");
            }
            AutoRes.TestOn = false; AutoRes.TestBudgetMs = 0f; AutoRes.Now = 100f;
            Object.Destroy(vgo);
            Grass(GameSettings.GrassDistance); World.CountryGround.SetRange(GameSettings.DetailRange);
            QualitySettings.SetQualityLevel(q0, true);
            cam.targetTexture = null; GraphicsApply.PostFx(); GraphicsApply.Cameras();
            rt.Release(); Object.Destroy(rt);
        }

        static IEnumerator RunGpu(StringBuilder log, string reportPath, Camera cam, System.Action hold)
        {
            int w = 3840, h = 2160;
            string rs = System.Environment.GetEnvironmentVariable("VRPERF_RES");
            if (!string.IsNullOrEmpty(rs) && rs.Contains("x")) { int.TryParse(rs.Split('x')[0], out w); int.TryParse(rs.Split('x')[1], out h); }
            var hd = cam.GetComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalCameraData>();
            if (hd == null) { log.AppendLine("FAIL  the camera's HDRP settings"); yield break; }
            // what's in view, by what it's made of (the draw calls)
            for (int i = 0; i < 60; i++) { hold(); yield return null; }
            {
                var by = new Dictionary<string, int>(); int vis = 0, casters = 0, noInst = 0; var mats = new HashSet<Material>(); var meshes = new HashSet<Mesh>();
                foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                {
                    if (!r.isVisible || !r.enabled) continue;
                    vis++; if (r.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.Off) casters++;
                    var m = r.sharedMaterial; if (m != null) { mats.Add(m); if (!m.enableInstancing) noInst++; }
                    var mf = r.GetComponent<MeshFilter>(); Mesh me = mf != null ? mf.sharedMesh : null; if (me != null) meshes.Add(me);
                    string root = r.transform.root.name; int cut = root.IndexOfAny(new[] { ' ', '(', '_' }); if (cut > 3) root = root.Substring(0, cut);
                    string k = $"{root} / {(me != null ? me.name : r.GetType().Name)} / {(m != null ? m.name : "-")}{(r.sharedMaterials.Length > 1 ? $" x{r.sharedMaterials.Length}" : "")}";
                    if (k.Length > 90) k = k.Substring(0, 90);
                    by.TryGetValue(k, out int c); by[k] = c + r.sharedMaterials.Length;
                }
                var list = new List<KeyValuePair<string, int>>(by); list.Sort((a, b) => b.Value.CompareTo(a.Value));
                log.AppendLine($"INFO  in view (the camera or a shadow): {vis} things drawn, {casters} casting shadows, {mats.Count} materials, {meshes.Count} shapes; {noInst} on a material that can't be drawn many at once");
                for (int i = 0; i < Mathf.Min(40, list.Count); i++) log.AppendLine($"INFO    {list[i].Value,5}  {list[i].Key}");
            }
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { name = "VrPerf picture" };
            int q0 = QualitySettings.GetQualityLevel();
            var aa0 = hd.antialiasing;
            void Apply() { cam.targetTexture = null; GraphicsApply.PostFx(); GraphicsApply.Cameras(); cam.targetTexture = rt; }
            var rows = new List<(string name, double gpu, double ms, double batches)>();
            IEnumerator M(string name, int settle = 45)
            {
                for (int i = 0; i < settle; i++) { hold(); yield return null; }
                var r = new Result();
                yield return Measure(100, r, hold);
                rows.Add((name, r.gpu, r.ms, r.batches));
                log.AppendLine($"INFO  {w}x{h} {name}: graphics card {r.gpu:0.0} ms ({r.ms:0.0} ms a frame, main thread {r.main:0.0}, render thread {r.render:0.0}; {r.batches:0} batches, {r.tris:0}k triangles; drawn at {AutoRes.Now:0}%)");
            }
            var names = QualitySettings.names;
            for (int q = 0; q < names.Length; q++)
            {
                QualitySettings.SetQualityLevel(q, true); Apply();
                yield return M($"preset {names[q]}", 90);
            }
            QualitySettings.SetQualityLevel(names.Length - 1, true); Apply();
            yield return M("Ultra (again, to compare the rest with)", 90);
            double baseGpu = rows[rows.Count - 1].gpu;
            int from = rows.Count;
            // one thing off at a time
            var F = new (string name, UnityEngine.Rendering.HighDefinition.FrameSettingsField[] f)[]
            {
                ("fog light shafts (volumetric fog) off", new[] { UnityEngine.Rendering.HighDefinition.FrameSettingsField.Volumetrics }),
                ("clouds (volumetric) off", new[] { UnityEngine.Rendering.HighDefinition.FrameSettingsField.VolumetricClouds }),
                ("reflections (SSR) off", new[] { UnityEngine.Rendering.HighDefinition.FrameSettingsField.SSR }),
                ("corner shading (SSAO) off", new[] { UnityEngine.Rendering.HighDefinition.FrameSettingsField.SSAO }),
                ("contact shadows off", new[] { UnityEngine.Rendering.HighDefinition.FrameSettingsField.ContactShadows }),
                ("subsurface and light through leaves off", new[] { UnityEngine.Rendering.HighDefinition.FrameSettingsField.SubsurfaceScattering, UnityEngine.Rendering.HighDefinition.FrameSettingsField.Transmission }),
                ("all fog and haze off", new[] { UnityEngine.Rendering.HighDefinition.FrameSettingsField.AtmosphericScattering, UnityEngine.Rendering.HighDefinition.FrameSettingsField.Volumetrics }),
                ("see-through things off", new[] { UnityEngine.Rendering.HighDefinition.FrameSettingsField.TransparentObjects }),
                ("bloom off", new[] { UnityEngine.Rendering.HighDefinition.FrameSettingsField.Bloom }),
                ("all the finishing effects (post) off", new[] { UnityEngine.Rendering.HighDefinition.FrameSettingsField.Postprocess }),
                ("every shadow off", new[] { UnityEngine.Rendering.HighDefinition.FrameSettingsField.ShadowMaps }),
                ("shafts, clouds, SSR, SSAO, contact shadows and subsurface all off", new[] { UnityEngine.Rendering.HighDefinition.FrameSettingsField.Volumetrics, UnityEngine.Rendering.HighDefinition.FrameSettingsField.VolumetricClouds, UnityEngine.Rendering.HighDefinition.FrameSettingsField.SSR, UnityEngine.Rendering.HighDefinition.FrameSettingsField.SSAO, UnityEngine.Rendering.HighDefinition.FrameSettingsField.ContactShadows, UnityEngine.Rendering.HighDefinition.FrameSettingsField.SubsurfaceScattering, UnityEngine.Rendering.HighDefinition.FrameSettingsField.Transmission }),
            };
            foreach (var (name, fs) in F)
            {
                hd.customRenderingSettings = true;
                foreach (var f in fs) { hd.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)f] = true; hd.renderingPathCustomFrameSettings.SetEnabled(f, false); }
                yield return M(name);
                foreach (var f in fs) { hd.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)f] = false; hd.renderingPathCustomFrameSettings.SetEnabled(f, true); }
                Apply();
            }
            // anti-aliasing
            foreach (var (name, mode) in new[] { ("anti-aliasing off", UnityEngine.Rendering.HighDefinition.HDAdditionalCameraData.AntialiasingMode.None), ("anti-aliasing FXAA", UnityEngine.Rendering.HighDefinition.HDAdditionalCameraData.AntialiasingMode.FastApproximateAntialiasing), ("anti-aliasing SMAA", UnityEngine.Rendering.HighDefinition.HDAdditionalCameraData.AntialiasingMode.SubpixelMorphologicalAntiAliasing), ("anti-aliasing TAA", UnityEngine.Rendering.HighDefinition.HDAdditionalCameraData.AntialiasingMode.TemporalAntialiasing) })
            {
                hd.antialiasing = mode;
                yield return M($"{name}{(mode == aa0 ? " (as set now)" : "")}");
            }
            hd.antialiasing = aa0;
            // the sun's shadows: how sharp, how far, how many rings
            var suns = new List<UnityEngine.Rendering.HighDefinition.HDAdditionalLightData>();
            foreach (var l in Object.FindObjectsByType<UnityEngine.Rendering.HighDefinition.HDAdditionalLightData>(FindObjectsSortMode.None)) { var lt = l.GetComponent<Light>(); if (lt != null && lt.type == LightType.Directional) suns.Add(l); }
            foreach (int res in new[] { 2048, 1024 }) { foreach (var l in suns) l.SetShadowResolution(res); yield return M($"sun shadow map {res} (Ultra's is 4096)"); }
            Apply();
            var vgo = new GameObject("VrPerf volume"); var vol = vgo.AddComponent<UnityEngine.Rendering.Volume>(); vol.isGlobal = true; vol.priority = 2000f; vol.sharedProfile = ScriptableObject.CreateInstance<UnityEngine.Rendering.VolumeProfile>();
            var sh = vol.sharedProfile.Add<UnityEngine.Rendering.HighDefinition.HDShadowSettings>();
            foreach (float d in new[] { 120f, 80f, 50f })
            {
                sh.maxShadowDistance.overrideState = true; sh.maxShadowDistance.value = d;
                yield return M($"shadows out to {d:0} m (now {GameSettings.ShadowDistance:0} m)");
            }
            sh.maxShadowDistance.overrideState = false;
            sh.cascadeShadowSplitCount.overrideState = true; sh.cascadeShadowSplitCount.value = 2;
            yield return M("sun shadows in 2 rings, not 4");
            sh.cascadeShadowSplitCount.overrideState = false;
            Object.Destroy(vgo);
            // grass
            float g0 = GameSettings.GrassDistance;
            void Grass(float m) { foreach (var s in Mining.DigSite.All) if (s != null) s.grassDrawDistance = m; foreach (var t in Object.FindObjectsByType<World.LowPolyTerrain>(FindObjectsSortMode.None)) t.grassDrawDistance = m * 0.92f; }
            foreach (float d in new[] { 60f, 0f }) { Grass(d); yield return M($"grass out to {d:0} m (now {g0:0} m)", 90); }
            Grass(g0);
            // fewer pixels
            foreach (float p in new[] { 85f, 70f, 55f }) { AutoRes.TestForce = p; yield return M($"drawn at {p:0}% of the pixels each way"); }
            AutoRes.TestForce = 0f;
            log.AppendLine($"INFO  what each saves the graphics card at {w}x{h}, from Ultra's {baseGpu:0.0} ms:");
            var saved = new List<(string name, double d)>(); for (int i = from; i < rows.Count; i++) saved.Add((rows[i].name, baseGpu - rows[i].gpu));
            saved.Sort((a, b) => b.d.CompareTo(a.d));
            foreach (var (name, d) in saved) log.AppendLine($"INFO    {d,5:0.0} ms  {name}");
            // the automatic resolution, given 12 ms a frame
            AutoRes.TestOn = true; AutoRes.TestBudgetMs = 12f; AutoRes.Now = 100f;
            var trace = new StringBuilder();
            for (int i = 0; i < 500; i++) { hold(); yield return null; if (i % 50 == 49) trace.Append($" {AutoRes.Now:0}%/{AutoRes.CardMs:0.0}ms"); }
            var ra = new Result();
            yield return Measure(150, ra, hold);
            log.AppendLine($"INFO  automatic resolution at Ultra, given 12 ms a frame: settled at {AutoRes.Now:0}% with the graphics card at {ra.gpu:0.0} ms; on the way:{trace}");
            log.AppendLine($"{(ra.gpu <= 13.5 || AutoRes.Now <= AutoRes.Lowest + 0.5f ? "PASS" : "FAIL")}  automatic resolution brings the graphics card to the frame's time, or as low as it goes ({ra.gpu:0.0} ms at {AutoRes.Now:0}%)");
            AutoRes.TestBudgetMs = 100f;
            for (int i = 0; i < 400; i++) { hold(); yield return null; }
            log.AppendLine($"{(AutoRes.Now >= 99.5f ? "PASS" : "FAIL")}  and with time to spare it goes back up to full ({AutoRes.Now:0}%)");
            AutoRes.TestOn = false; AutoRes.TestBudgetMs = 0f;
            QualitySettings.SetQualityLevel(q0, true);
            cam.targetTexture = null; GraphicsApply.PostFx(); GraphicsApply.Cameras();
            rt.Release(); Object.Destroy(rt);
        }
    }
}
