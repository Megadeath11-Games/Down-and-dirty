using System.Collections.Generic;
using FPSBase.Mining;
using FPSBase.Vehicles;
using UnityEngine;

namespace FPSBase.World
{
    /// <summary>
    /// (Dec 2026, "more particles when tracking") What a machine's tracks and tyres kick up off the dirt as it goes: flecks of dirt
    /// flung up off the back of each track or wheel that fall back down, and a haze of dust behind it, the faster it goes (and the
    /// more a wheel spins) the more. More off loose dirt than off hard ground, none off the water or the roads. One particle system
    /// for all of them, only the machines near you.
    /// </summary>
    public class TrackDirt : MonoBehaviour
    {
        public static TrackDirt Instance { get; private set; }
        /// <summary>(tests, settings) false: none.</summary>
        public static bool On = true;
        /// <summary>(tests) flecks and dust puffs put out so far.</summary>
        public static int FlecksMade, DustMade;
        /// <summary>(tests) why nothing came off: no world, no camera, no feet, not on the dig ground, off the ground, in water, too slow,
        /// on paving (or on anything built that isn't the dirt).</summary>
        public static readonly int[] Skips = new int[8];
        const float Reach = 80f;

        class Feet { public Vector3[] local; public WheelCollider[] wheels; public Rigidbody rb; public float at; public float[] timer; }
        readonly Dictionary<VehicleBase, Feet> feet = new();
        readonly List<VehicleBase> gone = new();
        ParticleSystem flecks, dust;
        Material fleckMat, dustMat;
        static Light sun;
        readonly System.Random rng = new(5);
        float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);

        void Awake() { Instance = this; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Instance != null) return;
            var go = new GameObject("Track Dirt");
            DontDestroyOnLoad(go);
            go.AddComponent<TrackDirt>();
        }
        void OnDestroy() { if (Instance == this) Instance = null; }

        void LateUpdate()
        {
            if (!On) return;
            if (DigSite.All.Count == 0) { Skips[0]++; return; }
            var cam = TuftRenderer.ActiveCamera();
            if (cam == null) { Skips[1]++; return; }
            var sw = System.Diagnostics.Stopwatch.StartNew();
            if (flecks == null) Make();
            Daylight();
            Vector3 eye = cam.transform.position;
            float dt = Mathf.Min(Time.deltaTime, 0.1f), now = Time.time;
            foreach (var v in VehicleBase.All)
            {
                if (v == null || !v.isActiveAndEnabled || (v.transform.position - eye).sqrMagnitude > Reach * Reach) continue;
                if (!feet.TryGetValue(v, out var f) || now - f.at > 6f) feet[v] = f = Find(v, now);
                // (a friend's machine is moved, not driven, here: it kicks dirt up all the same)
                if (f.rb == null || (f.rb.isKinematic && !v.NetRemote) || f.local.Length == 0) { Skips[2]++; continue; }
                Kick(v, f, dt);
            }
            if (feet.Count > 64)
            {
                gone.Clear();
                foreach (var kv in feet) if (kv.Key == null) gone.Add(kv.Key);
                foreach (var k in gone) feet.Remove(k);
            }
            FPSBase.Core.LagParts.WaterMs += sw.Elapsed.TotalMilliseconds;
        }

        // where it stands on the ground: each wheel, or a track's two ends (out of its body's bottom)
        static Feet Find(VehicleBase v, float now)
        {
            var f = new Feet { rb = v.GetComponent<Rigidbody>(), at = now };
            var wl = new List<WheelCollider>(v.GetComponentsInChildren<WheelCollider>());
            if (wl.Count > 0)
            {
                f.wheels = wl.ToArray();
                f.local = new Vector3[f.wheels.Length];
            }
            else
            {
                // (the body's own boxes, in its own frame: the rear and front corners at track width)
                bool any = false; Bounds b = default;
                var root = v.transform;
                foreach (var c in v.GetComponentsInChildren<Collider>())
                {
                    if (c == null || c.isTrigger || !c.enabled || FPSBase.Vehicles.HullFit.IsFit(c) || c.name.StartsWith("Tool") || c.attachedRigidbody != f.rb) continue;
                    var wb = c.bounds;
                    for (int k = 0; k < 8; k++)
                    {
                        Vector3 p = root.InverseTransformPoint(new Vector3((k & 1) == 0 ? wb.min.x : wb.max.x, (k & 2) == 0 ? wb.min.y : wb.max.y, (k & 4) == 0 ? wb.min.z : wb.max.z));
                        if (!any) { b = new Bounds(p, Vector3.zero); any = true; } else b.Encapsulate(p);
                    }
                }
                if (!any) { f.local = new Vector3[0]; f.timer = new float[0]; return f; }
                float hx = b.extents.x * 0.78f;
                f.local = new[]
                {
                    new Vector3(b.center.x - hx, b.min.y, b.min.z + b.size.z * 0.08f), new Vector3(b.center.x + hx, b.min.y, b.min.z + b.size.z * 0.08f),
                    new Vector3(b.center.x - hx, b.min.y, b.max.z - b.size.z * 0.08f), new Vector3(b.center.x + hx, b.min.y, b.max.z - b.size.z * 0.08f),
                };
            }
            f.timer = new float[f.local.Length];
            return f;
        }

        void Kick(VehicleBase v, Feet f, float dt)
        {
            var t = v.transform;
            Vector3 fwd = t.forward;
            for (int i = 0; i < f.local.Length; i++)
            {
                Vector3 at; float r; float spin = 0f; Collider under = null; bool looked = false;
                if (f.wheels != null)
                {
                    var wc = f.wheels[i];
                    if (wc == null) continue;
                    r = wc.radius * wc.transform.lossyScale.y;
                    if (f.rb.isKinematic) { at = wc.transform.TransformPoint(wc.center) - t.up * (r + wc.suspensionDistance * 0.5f); }
                    else
                    {
                    if (!wc.enabled || !wc.GetGroundHit(out var hit)) continue;
                    at = hit.point; under = hit.collider; looked = true;
                    // (spinning on the spot: a wheel throws a rooster tail)
                    spin = Mathf.Abs(hit.forwardSlip) * 4f;
                    }
                }
                else
                {
                    at = t.TransformPoint(f.local[i]);
                    r = 0.5f;
                }
                var site = DigSite.At(at);
                if (site == null || !site.Contains(at)) { Skips[3]++; continue; }
                float gy = site.SurfaceY(at);
                // (off the ground: a track's body sits up off it on its rollers)
                if (at.y - gy > (f.wheels != null ? 0.45f : 1.1f) || at.y - gy < -1.2f) { Skips[4]++; continue; }
                if (RiverWater.Instance != null && RiverWater.DepthAt(at, out float wd, out _) && wd > 0.02f) { Skips[5]++; continue; } // (the water splashes, not this)
                // (Dec 2026, "when tracking on highway there should be no dirt particals. as im not on dirt.") nothing off the highway or the
                // road across the field: the dig ground runs on under their asphalt, so it was kicked up as off the dirt beside them
                if (OnPavedRoad(at)) { Skips[7]++; continue; }
                Vector3 pv = f.rb.isKinematic ? fwd * v.NetSpeed : f.rb.GetPointVelocity(at);
                Vector3 flat = new Vector3(pv.x, 0f, pv.z);
                float speed = flat.magnitude + spin;
                if (speed < 0.6f) { Skips[6]++; f.timer[i] = Mathf.Min(f.timer[i], R(0f, 0.2f)); continue; }
                float loose = Mathf.Clamp01((gy - site.NativeY(at)) / 0.3f);
                float rate = (speed - 0.4f) * (0.6f + loose * 1.4f) * Mathf.Lerp(0.7f, 1.4f, Mathf.Clamp01(r / 0.8f)); // flecks a second, about
                f.timer[i] -= dt * rate;
                if (f.timer[i] > 0f) continue;
                f.timer[i] += R(0.15f, 0.3f);
                // (nor off anything built it's on that isn't the dirt: the road to town, the town's streets and lots, a bridge or a trailer's
                // deck, a slab. Looked for only when something would come off, not every frame)
                if (!looked) under = GroundUnder(at, f.rb);
                if (under != null && !DigSite.IsSiteCollider(under) && !(under is TerrainCollider)) { Skips[7]++; continue; }
                Vector3 g = new Vector3(at.x, gy + 0.05f, at.z);
                Vector3 back = speed > 0.01f && flat.sqrMagnitude > 0.0001f ? -flat.normalized : -fwd;
                float sp = Mathf.Min(speed, 8f);
                // flecks: up off the back of it, landing where they started's height
                int n = 1 + Mathf.Min(4, (int)(sp * 0.5f + loose * 2f));
                for (int k = 0; k < n; k++)
                {
                    float up = R(1.0f, 2.2f) + sp * R(0.1f, 0.3f);
                    Vector3 vel = flat * 0.5f + back * sp * R(0.15f, 0.45f) + Vector3.up * up + new Vector3(R(-0.6f, 0.6f), 0f, R(-0.6f, 0.6f));
                    float shade = R(0.18f, 0.32f);
                    flecks.Emit(new ParticleSystem.EmitParams
                    {
                        position = g + new Vector3(R(-0.25f, 0.25f), 0f, R(-0.25f, 0.25f)) * r,
                        velocity = vel,
                        startLifetime = 2f * up / 9.81f + 0.05f,
                        startSize = R(0.035f, 0.09f) * Mathf.Lerp(0.7f, 1.3f, Mathf.Clamp01(r / 0.8f)),
                        startColor = new Color(shade * 1.1f, shade * 0.85f, shade * 0.6f, 1f),
                        rotation = R(0f, 360f),
                    }, 1);
                    FlecksMade++;
                }
                // dust: a haze off it that hangs behind (less off wet or hard ground)
                if (R(0f, 1f) < 0.35f + loose * 0.4f)
                {
                    float s = (0.5f + sp * 0.12f) * Mathf.Lerp(0.8f, 1.5f, Mathf.Clamp01(r / 0.8f));
                    float tone = R(0.48f, 0.6f);
                    dust.Emit(new ParticleSystem.EmitParams
                    {
                        position = g + Vector3.up * 0.15f + back * r * 0.5f,
                        velocity = flat * 0.35f + back * sp * 0.1f + Vector3.up * R(0.15f, 0.45f),
                        startLifetime = R(1.6f, 2.6f),
                        startSize = s,
                        startColor = new Color(tone, tone * 0.86f, tone * 0.68f, Mathf.Lerp(0.12f, 0.28f, Mathf.Clamp01(sp / 6f)) * (0.6f + loose * 0.4f)),
                        rotation = R(0f, 360f),
                    }, 1);
                    DustMade++;
                }
            }
        }

        /// <summary>(Dec 2026) On the highway's or the field road's asphalt (the dig ground runs on under both).</summary>
        public static bool OnPavedRoad(Vector3 at) => WorldGen.OnHighway(at.x, at.z, 0.1f) || RoadPaint.OnFieldRoad(at.x, at.z, 0f);

        static readonly RaycastHit[] underHits = new RaycastHit[12];
        /// <summary>What a track stands on at `at`: the nearest thing straight down that isn't the machine itself (nor a loose rock or clod on
        /// the ground). Null: nothing found.</summary>
        static Collider GroundUnder(Vector3 at, Rigidbody own)
        {
            int n = Physics.RaycastNonAlloc(at + Vector3.up * 0.6f, Vector3.down, underHits, 1.8f, ~0, QueryTriggerInteraction.Ignore);
            Collider best = null; float bd = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                var c = underHits[i].collider;
                if (c == null || underHits[i].distance >= bd) continue;
                var cr = c.attachedRigidbody;
                if (cr != null && (cr == own || (!cr.isKinematic && cr.mass < 1000f))) continue;
                best = c; bd = underHits[i].distance;
            }
            return best;
        }

        void Make()
        {
            flecks = MakeSystem("Dirt flecks", 1500, 1f, false);
            dust = MakeSystem("Dust", 500, 0f, true);
            var src = ExhaustSmoke.SmokeMaterial();
            fleckMat = new Material(src) { name = "Dirt flecks" };
            dustMat = new Material(src) { name = "Dust" };
            flecks.GetComponent<ParticleSystemRenderer>().sharedMaterial = fleckMat;
            dust.GetComponent<ParticleSystemRenderer>().sharedMaterial = dustMat;
            fleckMat.SetTexture("_MainTex", Fleck());
        }

        ParticleSystem MakeSystem(string name, int max, float gravity, bool soft)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var p = go.AddComponent<ParticleSystem>();
            p.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = p.main;
            main.loop = false; main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startSpeed = 0f; main.gravityModifier = gravity;
            main.maxParticles = max;
            var em = p.emission; em.enabled = false;
            var sh = p.shape; sh.enabled = false;
            if (soft)
            {
                var col = p.colorOverLifetime; col.enabled = true;
                var g = new Gradient();
                g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                    new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.12f), new GradientAlphaKey(0.55f, 0.5f), new GradientAlphaKey(0f, 1f) });
                col.color = g;
                var sz = p.sizeOverLifetime; sz.enabled = true;
                sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.6f), new Keyframe(1f, 2.6f)));
                var lim = p.limitVelocityOverLifetime; lim.enabled = true; lim.limit = 100f; lim.drag = 1.2f; lim.multiplyDragByParticleSize = false; lim.multiplyDragByParticleVelocity = false;
                var vel = p.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
                vel.x = new ParticleSystem.MinMaxCurve(0.25f); vel.y = new ParticleSystem.MinMaxCurve(0f); vel.z = new ParticleSystem.MinMaxCurve(0.1f);
                var rot = p.rotationOverLifetime; rot.enabled = true; rot.z = new ParticleSystem.MinMaxCurve(-0.3f, 0.3f);
            }
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.sortMode = soft ? ParticleSystemSortMode.Distance : ParticleSystemSortMode.None;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            p.Play();
            return p;
        }

        // a hard little lump of dirt
        static Texture2D Fleck()
        {
            const int n = 16;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "Dirt fleck" };
            var px = new Color32[n * n];
            var rng = new System.Random(3);
            float[] edge = new float[8];
            for (int i = 0; i < 8; i++) edge[i] = 0.65f + (float)rng.NextDouble() * 0.35f;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = (x + 0.5f) / n * 2f - 1f, w = (y + 0.5f) / n * 2f - 1f;
                    float a = Mathf.Atan2(w, u) / (Mathf.PI * 2f) * 8f; if (a < 0f) a += 8f;
                    int i0 = (int)a % 8; float e = Mathf.Lerp(edge[i0], edge[(i0 + 1) % 8], a - (int)a);
                    float d = Mathf.Sqrt(u * u + w * w) / e;
                    byte al = (byte)(Mathf.Clamp01((1f - d) * 5f) * 255f);
                    byte sh = (byte)(Mathf.Lerp(255f, 170f, Mathf.Clamp01(d)) );
                    px[y * n + x] = new Color32(sh, sh, sh, al);
                }
            t.SetPixels32(px);
            t.Apply(false, true);
            return t;
        }

        void Daylight()
        {
            if (sun == null || !sun.isActiveAndEnabled) sun = RenderSettings.sun;
            float up = sun != null ? Mathf.Clamp01(-sun.transform.forward.y * 2.5f) : 1f;
            float l = 0.25f + 0.75f * up;
            fleckMat.SetFloat("_Light", l);
            dustMat.SetFloat("_Light", l);
        }
    }
}
