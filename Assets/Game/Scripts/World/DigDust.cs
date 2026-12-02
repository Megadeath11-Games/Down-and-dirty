using FPSBase.Grains;
using FPSBase.Mining;
using FPSBase.Vehicles;
using UnityEngine;

namespace FPSBase.World
{
    /// <summary>
    /// (Dec 2026, "more particles ... just more particles and sound effects in general") Dust off the digging itself: a soft puff of
    /// soil-coloured dust where a bucket's teeth or a blade's edge bites into the ground, the more the faster it goes through the dirt
    /// and the bigger the tool, and a puff where dumped dirt lands (on the ground or in a truck's box), bigger for more dirt and a longer
    /// fall. Less off wet ground, none in the water, none far from you. One particle system for all of it, a few puffs a frame at most.
    /// </summary>
    public class DigDust : MonoBehaviour
    {
        public static DigDust Instance { get; private set; }
        /// <summary>(tests, settings) false: none.</summary>
        public static bool On = true;
        /// <summary>(tests) puffs made so far: where the steel bites the ground, and where dumped dirt lands (clods, grains, in a box).</summary>
        public static int DigMade, LandMade;
        /// <summary>(tests) why a bite made nothing: far from you, in the water, too slow, too many this frame.</summary>
        public static readonly int[] Skips = new int[4];

        const float Reach = 70f;
        const int DigPerFrame = 4, LandPerFrame = 6, MaxLive = 400;
        static readonly Color Pale = new Color(0.74f, 0.66f, 0.54f);

        static ParticleSystem ps;
        static Material mat;
        static Light sun;
        static int frame = -1, digThisFrame, landThisFrame, eyeFrame = -1, lightFrame = -1;
        static Vector3 eye; static bool haveEye;
        static readonly System.Random rng = new(11);
        static float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);

        // the tools biting the ground: where each was last, to know how fast it's going through the dirt
        const int Tools = 8;
        static readonly Object[] who = new Object[Tools];
        static readonly Vector3[] lastAt = new Vector3[Tools];
        static readonly float[] lastT = new float[Tools], carry = new float[Tools], speed = new float[Tools];

        // grains turning back into ground this frame, gathered by the square they land in (a dump lands as many at once)
        const int Cells = 16; const float CellM = 1.5f; const int CellMin = 8;
        static readonly long[] cellKey = new long[Cells];
        static readonly Vector3[] cellSum = new Vector3[Cells];
        static readonly int[] cellN = new int[Cells], cellSoil = new int[Cells];
        static int cellsUsed;
        // grains caught in a truck's box or a hopper, by the box
        static readonly GrainTool[] box = new GrainTool[Tools];
        static readonly float[] boxCarry = new float[Tools];
        const float BoxPer = 10f;
        static bool pending;

        void Awake() { Instance = this; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Instance != null) return;
            var go = new GameObject("Dig Dust");
            DontDestroyOnLoad(go);
            go.AddComponent<DigDust>();
        }
        void OnDestroy() { if (Instance == this) Instance = null; }

        /// <summary>
        /// A machine's tool (`tool`: the machine) cutting or pushing dirt at `at` (the middle of its edge), `across` from there to one end
        /// of the edge, moving `rate` m3/s of dirt: a puff of dust now and then, the more the faster it goes through the dirt and the
        /// wider the tool. Call it every step it's cutting.
        /// </summary>
        public static void Bite(Object tool, Vector3 at, Vector3 across, float rate)
        {
            if (!On || tool == null) return;
            if (!Near(at)) { Skips[0]++; return; }
            float now = Time.time;
            int s = Slot(tool);
            float dt = now - lastT[s];
            if (dt > 0.3f || dt < 0f) { lastAt[s] = at; lastT[s] = now; speed[s] = 0f; carry[s] = R(0f, 0.6f); return; } // (just started: no speed yet)
            if (dt < 1e-4f) return; // (twice in one step)
            Vector3 move = at - lastAt[s];
            float sp = Mathf.Min(move.magnitude / dt, 4f);
            speed[s] = Mathf.Lerp(speed[s], sp, 0.5f);
            lastAt[s] = at; lastT[s] = now;
            if (speed[s] < 0.08f || rate <= 0f) { Skips[2]++; return; } // (still: nothing)
            if (InWater(at)) { Skips[1]++; return; }
            float half = across.magnitude, sz = Mathf.Clamp(half / 0.6f, 0.6f, 3f);
            var site = DigSite.At(at);
            float wet = site != null && site.Contains(at) ? site.WetnessAt(at) : 0f;
            float pps = (speed[s] - 0.05f) * 3.5f * sz * (0.6f + 0.4f * Mathf.Clamp01(rate / (0.15f * sz))) * Mathf.Lerp(1f, 0.3f, wet); // puffs a second, about
            carry[s] = Mathf.Min(carry[s] + Mathf.Min(pps, 14f) * dt, 2f);
            if (carry[s] < 1f) return;
            NewFrame();
            if (digThisFrame >= DigPerFrame || Full()) { Skips[3]++; return; }
            carry[s] -= 1f;
            digThisFrame++; DigMade++;
            Vector3 dir = move / Mathf.Max(1e-5f, move.magnitude);
            int soil = site != null && site.Contains(at) ? SoilAt(site, at) : 0;
            float top = site != null && site.Contains(at) ? site.SurfaceY(at) : at.y;
            Vector3 p = at + across * R(-0.9f, 0.9f);
            p.y = Mathf.Max(p.y, top) + 0.1f * sz;
            float tone = Mathf.Clamp01(speed[s] / 1.5f);
            Puff(p, dir * speed[s] * 0.25f + new Vector3(R(-0.25f, 0.25f), R(0.25f, 0.6f), R(-0.25f, 0.25f)),
                R(0.35f, 0.6f) * Mathf.Sqrt(sz), R(1.2f, 2f), Tone(soil, R(0.1f, 0.2f) * (0.6f + 0.4f * tone) * (1f - 0.65f * wet)));
        }

        /// <summary>A clod of the old dirt (`clodCat`: 0 dirt, 1 sand, 2 clay, 3 gravel), `r` across, landing hard at `speed` m/s at `at`:
        /// a puff off some of them (a bucketful lands as a shower of clods), the bigger and faster ones the more.</summary>
        public static void Land(Vector3 at, float speed, float r, int clodCat)
        {
            if (!On || speed < 3.5f || !Near(at)) return;
            float chance = Mathf.Clamp01(r / 0.12f) * Mathf.Clamp01((speed - 3f) / 5f) * 0.18f; // (a 1.3 m3 bucketful: 30 or so, not a wall of it)
            if (R(0f, 1f) > chance) return;
            NewFrame();
            if (landThisFrame >= LandPerFrame || Full() || InWater(at)) return;
            var site = DigSite.At(at);
            float wet = site != null && site.Contains(at) ? site.WetnessAt(at) : 0f;
            float fall = speed * speed / 19.6f; // (how far it fell, m)
            int soil = clodCat == 1 ? GrainSoil.Sand : clodCat == 2 ? GrainSoil.Clay : clodCat == 3 ? GrainSoil.Gravel : GrainSoil.Topsoil;
            LandPuff(at, Mathf.Clamp(0.35f + r * 2.5f + fall * 0.06f, 0.35f, 1.4f), Mathf.Clamp01(fall / 4f), soil, wet);
        }

        /// <summary>(GrainSim) a grain of `soil` turned back into ground at `p`, lying on top: many at once in one place is a dump landing.</summary>
        public static void Settled(Vector3 p, int soil)
        {
            if (!On || !Near(p)) return;
            long k = ((long)Mathf.FloorToInt(p.x / CellM) << 32) ^ (uint)Mathf.FloorToInt(p.z / CellM);
            for (int i = 0; i < cellsUsed; i++)
                if (cellKey[i] == k) { cellSum[i] += p; cellN[i]++; return; }
            if (cellsUsed >= Cells) return;
            cellKey[cellsUsed] = k; cellSum[cellsUsed] = p; cellN[cellsUsed] = 1; cellSoil[cellsUsed] = soil;
            cellsUsed++; pending = true;
        }

        /// <summary>(GrainSim) `n` more grains came into a truck's box or a hopper (`t`) since the last read-back: dirt landing in it.</summary>
        public static void Caught(GrainTool t, int n)
        {
            if (!On || t == null || n <= 0 || t.RestoreInFlight > 0 || !Near(t.pos)) return; // (a parked load put back isn't landing)
            int s = -1;
            for (int i = 0; i < Tools; i++) if (box[i] == t) { s = i; break; }
            if (s < 0) for (int i = 0; i < Tools; i++) if (box[i] == null || !box[i].active || boxCarry[i] <= 0f) { s = i; box[i] = t; boxCarry[i] = 0f; break; }
            if (s < 0) return;
            boxCarry[s] = Mathf.Min(boxCarry[s] + n, BoxPer * 3f);
            pending = true;
        }

        void LateUpdate()
        {
            if (!pending) return;
            pending = false;
            NewFrame();
            // grains landing on the ground: a puff where a lot of them came down at once
            for (int i = 0; i < cellsUsed; i++)
            {
                int n = cellN[i];
                if (n < CellMin || landThisFrame >= LandPerFrame || Full()) continue;
                Vector3 c = cellSum[i] / n;
                if (InWater(c)) continue;
                var site = DigSite.At(c);
                float wet = site != null && site.Contains(c) ? site.WetnessAt(c) : 0f;
                int puffs = 1 + Mathf.Min(2, n / 40);
                for (int k = 0; k < puffs && landThisFrame < LandPerFrame; k++)
                    LandPuff(c + new Vector3(R(-0.4f, 0.4f), 0f, R(-0.4f, 0.4f)), Mathf.Clamp(0.4f + n * 0.012f, 0.4f, 1.5f), Mathf.Clamp01(n / 60f), cellSoil[i], wet);
            }
            cellsUsed = 0;
            // grains landing in a box: a puff out of its mouth every so many
            float dt = Mathf.Min(Time.deltaTime, 0.1f);
            for (int i = 0; i < Tools; i++)
            {
                var t = box[i];
                if (t == null || boxCarry[i] <= 0f) continue;
                if (!t.active) { boxCarry[i] = 0f; continue; }
                if (boxCarry[i] >= BoxPer && landThisFrame < LandPerFrame && !Full())
                {
                    boxCarry[i] -= BoxPer;
                    Vector3 mid = (t.capMin + t.capMax) * 0.5f, h = (t.capMax - t.capMin) * 0.5f;
                    Vector3 a = t.pos + t.rot * new Vector3(mid.x, t.capMin.y, mid.z), b = t.pos + t.rot * new Vector3(mid.x, t.capMax.y, mid.z);
                    Vector3 mouth = a.y > b.y ? a : b, c = Vector3.Lerp(mouth, (a + b) * 0.5f, 0.3f);
                    c += t.rot * new Vector3(R(-h.x, h.x) * 0.6f, 0f, R(-h.z, h.z) * 0.6f);
                    LandPuff(c, Mathf.Clamp(0.5f + h.x * 0.25f, 0.5f, 1.2f), 0.6f, GrainSoil.Topsoil, 0f);
                }
                boxCarry[i] = Mathf.Max(0f, boxCarry[i] - dt * 4f); // (a trickle doesn't add up to a puff)
                if (boxCarry[i] > 0f) pending = true;
            }
        }

        // a low cloud rolling out from where it landed
        static void LandPuff(Vector3 at, float size, float hard, int soil, float wet)
        {
            landThisFrame++; LandMade++;
            float a = R(0f, Mathf.PI * 2f), out_ = R(0.4f, 1f) * (0.5f + hard);
            Puff(at + Vector3.up * 0.15f, new Vector3(Mathf.Cos(a) * out_, R(0.2f, 0.5f) + hard * 0.3f, Mathf.Sin(a) * out_),
                size, R(1.3f, 2.2f), Tone(soil, R(0.12f, 0.22f) * (0.7f + 0.3f * hard) * (1f - 0.65f * wet)));
        }

        static void Puff(Vector3 p, Vector3 v, float size, float life, Color c)
        {
            var s = Sys;
            if (lightFrame != Time.frameCount) { lightFrame = Time.frameCount; Daylight(); }
            s.Emit(new ParticleSystem.EmitParams
            {
                position = p, velocity = v, startSize = size, startLifetime = life, startColor = c, rotation = R(0f, 360f),
            }, 1);
        }

        // the dust's colour: the soil's, paler (fine dust in the air), alpha as given
        static Color Tone(int soil, float alpha)
        {
            Color t = GrainSoil.Tint[Mathf.Clamp(soil, 0, 3)];
            float k = R(0.92f, 1.08f);
            return new Color(Mathf.Lerp(t.r, Pale.r, 0.5f) * k, Mathf.Lerp(t.g, Pale.g, 0.5f) * k, Mathf.Lerp(t.b, Pale.b, 0.5f) * k, Mathf.Clamp01(alpha));
        }

        // what the tool's in: loose dirt (as topsoil), or the native layer there
        static int SoilAt(DigSite site, Vector3 p)
        {
            float nat = site.NativeY(p);
            if (site.SurfaceY(p) - nat > 0.05f && p.y > nat - 0.05f) return GrainSoil.Topsoil;
            switch (site.LayerAt(p.x, p.z, site.OriginalY(p) - p.y).kind)
            {
                case SoilKind.Clay: return GrainSoil.Clay;
                case SoilKind.Sand: return GrainSoil.Sand;
                case SoilKind.Gravel: case SoilKind.PayGravel: return GrainSoil.Gravel;
                default: return GrainSoil.Topsoil;
            }
        }

        static int Slot(Object tool)
        {
            int old = 0;
            for (int i = 0; i < Tools; i++)
            {
                if (ReferenceEquals(who[i], tool)) return i;
                if (lastT[i] < lastT[old]) old = i;
            }
            who[old] = tool; lastT[old] = -10f; speed[old] = 0f; carry[old] = 0f;
            return old;
        }

        static bool Near(Vector3 p)
        {
            if (eyeFrame != Time.frameCount)
            {
                eyeFrame = Time.frameCount;
                var cam = TuftRenderer.ActiveCamera();
                haveEye = cam != null;
                if (haveEye) eye = cam.transform.position;
            }
            return haveEye && (eye - p).sqrMagnitude < Reach * Reach;
        }

        static bool InWater(Vector3 p) => RiverWater.Instance != null && RiverWater.DepthAt(p, out float wd, out _) && wd > 0.03f;

        static void NewFrame()
        {
            if (frame == Time.frameCount) return;
            frame = Time.frameCount; digThisFrame = landThisFrame = 0;
        }

        static bool Full() => ps != null && ps.particleCount >= MaxLive;

        static ParticleSystem Sys
        {
            get
            {
                if (ps != null) return ps;
                var go = new GameObject("Dig dust");
                if (Instance != null) go.transform.SetParent(Instance.transform, false);
                ps = go.AddComponent<ParticleSystem>();
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = ps.main;
                main.loop = false; main.playOnAwake = false;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.startSpeed = 0f; main.gravityModifier = 0f;
                main.maxParticles = MaxLive;
                var em = ps.emission; em.enabled = false;
                var sh = ps.shape; sh.enabled = false;
                // (soft: fades in quick, thins out and spreads as it drifts off)
                var col = ps.colorOverLifetime; col.enabled = true;
                var g = new Gradient();
                g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                    new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.1f), new GradientAlphaKey(0.5f, 0.5f), new GradientAlphaKey(0f, 1f) });
                col.color = g;
                var sz = ps.sizeOverLifetime; sz.enabled = true;
                sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.5f), new Keyframe(1f, 2.4f)));
                var lim = ps.limitVelocityOverLifetime; lim.enabled = true; lim.limit = 100f; lim.drag = 1.5f; lim.multiplyDragByParticleSize = false; lim.multiplyDragByParticleVelocity = false;
                var vel = ps.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
                vel.x = new ParticleSystem.MinMaxCurve(0.25f); vel.y = new ParticleSystem.MinMaxCurve(0.05f); vel.z = new ParticleSystem.MinMaxCurve(0.1f);
                var rot = ps.rotationOverLifetime; rot.enabled = true; rot.z = new ParticleSystem.MinMaxCurve(-0.3f, 0.3f);
                var r = go.GetComponent<ParticleSystemRenderer>();
                r.renderMode = ParticleSystemRenderMode.Billboard;
                r.sortMode = ParticleSystemSortMode.Distance;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
                r.maxParticleSize = 0.25f; // (never a cloud over the whole screen: close up it stays a quarter of it at most)
                mat = new Material(ExhaustSmoke.SmokeMaterial()) { name = "Dig dust" };
                r.sharedMaterial = mat;
                ps.Play();
                return ps;
            }
        }

        static void Daylight()
        {
            if (mat == null) return;
            if (sun == null || !sun.isActiveAndEnabled) sun = RenderSettings.sun;
            float up = sun != null ? Mathf.Clamp01(-sun.transform.forward.y * 2.5f) : 1f;
            mat.SetFloat("_Light", 0.25f + 0.75f * up);
        }
    }
}
