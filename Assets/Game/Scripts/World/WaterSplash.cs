using System.Collections.Generic;
using FPSBase.Mining;
using FPSBase.Vehicles;
using UnityEngine;
using UnityEngine.Rendering;

namespace FPSBase.World
{
    /// <summary>
    /// (Nov 28 2026, "theres no particals or effects for when my player or any vehciles digs pushes dirt or moves or tracks in
    /// the water. there should be ripples etc") What touches the running water near you makes rings on it that spread and drift
    /// off downstream, and splashes: you wading, a machine's wheels, tracks, blade or bucket going through it, clods and loads
    /// dropped in. Faster, more and bigger; anything coming down into it hard throws up spray.
    /// </summary>
    public class WaterSplash : MonoBehaviour
    {
        public static WaterSplash Instance { get; private set; }
        /// <summary>(tests) rings and drops made so far, and showing now.</summary>
        public static int RingsMade, DropsMade;
        public static int RingsShown => Instance != null ? Instance.nRings : 0;

        // (Dec 2026, "make the water effect more transparent and not as many of them. Also not as big, they need to be smaller if it's me
        // jumping in the water vs a dozen tracking through it, and the particles need to follow the water, currently they just go flat if I
        // splash in a creek") fewer and fainter, as big as what made them, and riding the water's top as it runs downhill
        const int MaxRings = 160, MaxDrops = 240, Levels = 6;
        const float RingAlpha = 0.3f, DropAlpha = 0.4f;
        /// <summary>(tests) how far the rings showing are off the water's top at most, and the biggest of them across.</summary>
        public static float RingOffTop, BiggestRing;
        const float Reach = 70f;

        struct Ring { public Vector3 p, up; public float age, life, r0, grow, strength; }
        struct Drop { public Vector3 p, v; public float age, life, size; }
        readonly Ring[] rings = new Ring[MaxRings]; int nRings;
        readonly Drop[] drops = new Drop[MaxDrops]; int nDrops;

        class Touching { public bool wet; public float timer, seen; }
        readonly Dictionary<int, Touching> touching = new();
        readonly List<int> stale = new();
        readonly Dictionary<VehicleBase, (Collider[] cols, Rigidbody rb, float at)> parts = new();
        readonly Dictionary<int, Vector3> lastAt = new(); // (where each part was last frame: how fast it's going, whoever drives it)
        readonly List<(Vector3 p, Vector3 v, float r)> clods = new();
        FPSBase.Player.SourceMovement player; float playerLook;
        readonly System.Random rng = new(7);
        float Rand(float a, float b) => a + (float)rng.NextDouble() * (b - a);

        Mesh ringMesh, dropMesh;
        Material[] ringMats; Material dropMat;
        readonly Matrix4x4[][] ringM = new Matrix4x4[Levels][];
        readonly int[] ringN = new int[Levels];
        readonly Matrix4x4[] dropM = new Matrix4x4[MaxDrops];

        void Awake() { Instance = this; for (int i = 0; i < Levels; i++) ringM[i] = new Matrix4x4[MaxRings]; }
        void OnDestroy() { if (Instance == this) Instance = null; }

        // ------------------------------------------------------------------ what's in the water

        void Update()
        {
            if (!WorldGen.Generated || WorldGen.Busy || RiverWater.Instance == null) return;
            var cam = TuftRenderer.ActiveCamera();
            if (cam == null) return;
            Vector3 eye = cam.transform.position;
            float dt = Mathf.Min(Time.deltaTime, 0.1f), now = Time.time;
            var sw = System.Diagnostics.Stopwatch.StartNew();

            // you, wading
            if (player == null && (playerLook -= Time.unscaledDeltaTime) <= 0f) { playerLook = 2f; player = Object.FindFirstObjectByType<FPSBase.Player.SourceMovement>(); }
            if (player != null && player.isActiveAndEnabled)
            {
                Vector3 f = player.transform.position;
                Touch(1, f, f.y, f.y + 1.7f, 0.35f, player.Velocity, now, dt);
            }
            // (Dec 2026, "everything in the game should be the exact same in multiplayer") your friends wading or jumping in: their
            // splashes on your game too (it was only your own)
            var net = FPSBase.Net.NetSession.Instance;
            if (net != null)
            {
                others.Clear(); net.OthersOnFoot(others);
                foreach (var (oid, op) in others)
                {
                    if ((op - eye).sqrMagnitude > Reach * Reach) continue;
                    Vector3 ov = lastAt.TryGetValue(oid, out var owas) && dt > 1e-4f ? Vector3.ClampMagnitude((op - owas) / dt, 12f) : Vector3.zero;
                    lastAt[oid] = op;
                    Touch(oid, op, op.y, op.y + 1.7f, 0.35f, ov, now, dt);
                    FriendTouches++;
                }
            }
            // the machines: their wheels, tracks, blades and buckets
            foreach (var v in VehicleBase.All)
            {
                if (v == null || (v.transform.position - eye).sqrMagnitude > Reach * Reach) continue;
                // (a jetboat under way makes its own wake and spray (BoatWaves): its hull isn't throwing rings off as well)
                if (v is JetBoat jb && Mathf.Abs(jb.NetRemote ? jb.NetSpeed : jb.SpeedKmh / 3.6f) > 1.5f) continue;
                if (!parts.TryGetValue(v, out var pr) || now - pr.at > 5f)
                {
                    pr = (SplashParts(v), v.GetComponent<Rigidbody>(), now);
                    parts[v] = pr;
                }
                foreach (var c in pr.cols)
                {
                    if (c == null || !c.enabled || c.isTrigger || !c.gameObject.activeInHierarchy) continue;
                    Vector3 at; float bottom, top, rad;
                    if (c is WheelCollider wc)
                    {
                        wc.GetWorldPose(out at, out _);
                        rad = wc.radius * wc.transform.lossyScale.y;
                        bottom = at.y - rad; top = at.y + rad;
                    }
                    else
                    {
                        var b = c.bounds;
                        at = b.center; bottom = b.min.y; top = b.max.y;
                        rad = Mathf.Clamp(Mathf.Min(b.extents.x, b.extents.z), 0.2f, 3f);
                    }
                    int id = c.GetInstanceID();
                    Vector3 vel = lastAt.TryGetValue(id, out var was) && dt > 1e-4f ? Vector3.ClampMagnitude((at - was) / dt, 25f) : Vector3.zero;
                    lastAt[id] = at;
                    Touch(id, at, bottom, top, rad, vel, now, dt);
                }
            }
            // clods and loads coming down into it
            DirtGrains.Moving(clods, 2f);
            int splashes = 0;
            foreach (var (p, v, r) in clods)
            {
                if (splashes >= 10 || v.y > -1.5f || (p - eye).sqrMagnitude > Reach * Reach) continue;
                if (!RiverWater.DepthAt(p, out float d, out float wtop) || d < 0.05f) continue;
                // (it went through the top this frame)
                if (p.y > wtop || p.y - v.y * dt < wtop) continue;
                splashes++;
                float hit = Mathf.Clamp01(-v.y / 8f) * Mathf.Clamp01(r / 0.15f + 0.3f);
                Sfx.Splash(new Vector3(p.x, wtop, p.z), hit, r * 2f);
                AddRing(new Vector3(p.x, wtop, p.z), Mathf.Max(0.08f, r), (0.7f + hit) * SizeK(r), 1.2f, 0.35f + hit * 0.5f);
                Spray(new Vector3(p.x, wtop, p.z), Vector3.zero, Mathf.RoundToInt(1 + hit * 4), (1.2f + hit * 2f) * Mathf.Sqrt(SizeK(r)), Mathf.Max(0.1f, r), SizeK(r));
            }
            // forget what's gone
            stale.Clear();
            foreach (var kv in touching) if (now - kv.Value.seen > 3f) stale.Add(kv.Key);
            foreach (var k in stale) { touching.Remove(k); lastAt.Remove(k); }
            if (lastAt.Count > 4000) lastAt.Clear();

            Animate(dt);
            Draw();
            FPSBase.Core.LagParts.WaterMs += sw.Elapsed.TotalMilliseconds;
        }

        /// <summary>Something (its foot or its bottom at `bottom`, its top at `top`) at a spot: is it through the water's top there?</summary>
        readonly System.Collections.Generic.List<(int id, Vector3 pos)> others = new();
        /// <summary>(tests) times a friend on foot was looked at for a splash.</summary>
        public static int FriendTouches;

        void Touch(int id, Vector3 at, float bottom, float top, float rad, Vector3 vel, float now, float dt)
        {
            if (!RiverWater.DepthAt(at, out float d, out float wtop) || d < 0.04f) { Leave(id); return; }
            if (bottom > wtop + 0.04f || top < wtop - 0.6f) { Leave(id); return; }
            if (!touching.TryGetValue(id, out var t)) touching[id] = t = new Touching { timer = Rand(0f, 0.3f) };
            t.seen = now;
            Vector3 flat = new Vector3(vel.x, 0f, vel.z);
            float speed = flat.magnitude;
            Vector3 c = new Vector3(at.x, wtop, at.z);
            if (!t.wet)
            {
                t.wet = true;
                // in it: a splash, as hard as it came
                float hit = Mathf.Clamp01((-vel.y + speed * 0.4f) / 5f);
                if (hit > 0.1f)
                {
                    float k = SizeK(rad);
                    AddRing(c, rad, (0.5f + hit * 1.0f) * k, 1.3f, 0.4f + hit * 0.6f);
                    Sfx.Splash(c, hit, rad);
                    Spray(c, flat * 0.3f, Mathf.RoundToInt(1 + hit * 5 * Mathf.Sqrt(k)), (1.4f + hit * 2.5f) * Mathf.Sqrt(k), rad, k);
                }
            }
            // moving through it: rings off it as it goes, spray off the front when it's quick
            t.timer -= dt * (0.4f + speed * 1.3f);
            if (t.timer > 0f) return;
            t.timer = speed > 0.25f ? 0.8f : 2.4f;
            float strength = speed > 0.25f ? Mathf.Clamp(0.3f + speed * 0.25f, 0.3f, 1f) : 0.22f;
            float sk = SizeK(rad);
            AddRing(c - flat * 0.06f, rad * 0.9f, (0.5f + speed * 0.35f) * sk, 1.3f + Mathf.Min(speed, 3f) * 0.15f, strength);
            if (speed > 1.6f)
            {
                Vector3 dir = flat / speed;
                Spray(c + dir * rad * 0.9f, dir * speed * 0.45f, Mathf.RoundToInt(Mathf.Min(speed - 1.4f, 4f)), (0.8f + Mathf.Min(speed, 6f) * 0.3f) * Mathf.Sqrt(sk), rad * 0.8f, sk);
            }
        }

        /// <summary>(tests) the most parts of one machine that make rings and spray.</summary>
        public static int MaxPartsPerMachine = 8;
        static readonly List<Collider> partPick = new List<Collider>();
        // (Nov 28 2026, "the animations from the water are too much, and laggy when using the 30 ton wheel loader it makes so many it lags")
        // only what meets the water splashes: its wheels, the tool (bucket, blade), and its lowest few parts (tracks, the belly), not every
        // box of its body and frame, each throwing its own rings and spray: a big loader in a river was dozens of them at once
        static Collider[] SplashParts(VehicleBase v)
        {
            partPick.Clear();
            var all = v.GetComponentsInChildren<Collider>();
            foreach (var c in all) if (c is WheelCollider || (!c.isTrigger && c.name.StartsWith("Tool"))) partPick.Add(c);
            if (partPick.Count < MaxPartsPerMachine)
            {
                var rest = new List<Collider>();
                foreach (var c in all) if (!(c is WheelCollider) && !c.isTrigger && !c.name.StartsWith("Tool")) rest.Add(c);
                rest.Sort((a, b) => a.bounds.min.y.CompareTo(b.bounds.min.y));
                int want = partPick.Count == 0 ? 4 : 2;
                for (int i = 0; i < rest.Count && i < want && partPick.Count < MaxPartsPerMachine; i++) partPick.Add(rest[i]);
            }
            if (partPick.Count > MaxPartsPerMachine) partPick.RemoveRange(MaxPartsPerMachine, partPick.Count - MaxPartsPerMachine);
            return partPick.ToArray();
        }

        void Leave(int id) { if (touching.TryGetValue(id, out var t)) t.wet = false; }

        /// <summary>How big what it makes is for the size of what made it: a person's foot (0.35 m) about a third of a dozer's track.</summary>
        static float SizeK(float rad) => Mathf.Lerp(0.3f, 1.1f, Mathf.Clamp01((rad - 0.1f) / 2f));

        /// <summary>(tests) something `rad` across coming into the water at `at`, at `vel`.</summary>
        public void Poke(int id, Vector3 at, float rad, Vector3 vel)
        {
            Leave(id);
            Touch(id, at, at.y - 0.05f, at.y + rad, rad, vel, Time.time, Time.deltaTime);
        }

        /// <summary>The water's top under a spot and which way its face is turned (as it runs downhill), from the cells either side.</summary>
        static bool WaterFace(Vector3 p, out float top, out Vector3 up)
        {
            up = Vector3.up;
            if (!RiverWater.DepthAt(p, out float d, out top) || d < 0.01f) return false;
            const float e = 0.6f;
            float tx0 = top, tx1 = top, tz0 = top, tz1 = top;
            if (RiverWater.DepthAt(p - Vector3.right * e, out float a, out float t) && a > 0.01f) tx0 = t;
            if (RiverWater.DepthAt(p + Vector3.right * e, out a, out t) && a > 0.01f) tx1 = t;
            if (RiverWater.DepthAt(p - Vector3.forward * e, out a, out t) && a > 0.01f) tz0 = t;
            if (RiverWater.DepthAt(p + Vector3.forward * e, out a, out t) && a > 0.01f) tz1 = t;
            up = new Vector3(-(tx1 - tx0) / (2f * e), 1f, -(tz1 - tz0) / (2f * e)).normalized;
            if (up.y < 0.7f) up = Vector3.up;
            return true;
        }

        void AddRing(Vector3 p, float r0, float grow, float life, float strength)
        {
            if (nRings >= MaxRings) return;
            WaterFace(p, out _, out var up);
            rings[nRings++] = new Ring { p = p, up = up, r0 = r0, grow = grow, life = life, strength = Mathf.Clamp01(strength) };
            RingsMade++;
        }

        /// <summary>Drops thrown up off the water (also the jetboat's spray).</summary>
        public void Spray(Vector3 p, Vector3 push, int n, float up, float spread, float size = 1f)
        {
            // (thrown up off water that's running: it carries on the way the water goes)
            push += RiverWater.FlowAt(p) * 0.8f;
            for (int i = 0; i < n && nDrops < MaxDrops; i++)
            {
                float a = Rand(0f, 6.283f), r = Rand(0f, spread);
                Vector3 o = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                drops[nDrops++] = new Drop
                {
                    p = p + o * r + Vector3.up * 0.03f,
                    v = push + o * Rand(0.3f, 1.4f) + Vector3.up * Rand(up * 0.5f, up),
                    life = Rand(0.5f, 1.0f), size = Rand(0.6f, 1.3f) * Mathf.Clamp(size, 0.4f, 1.2f),
                };
                DropsMade++;
            }
        }

        void Animate(float dt)
        {
            float off = 0f, big = 0f;
            for (int i = 0; i < nRings; i++)
            {
                ref var r = ref rings[i];
                r.age += dt;
                if (r.age >= r.life) { rings[i] = rings[--nRings]; i--; continue; }
                r.p += RiverWater.FlowAt(r.p) * dt; // (carried off downstream)
                // (on the water's top where it's got to, tipped with it: a creek runs downhill)
                if (WaterFace(r.p, out float top, out var up)) { r.p.y = top; r.up = Vector3.Slerp(r.up, up, Mathf.Clamp01(dt * 8f)); }
                else if (RiverWater.DepthAt(r.p, out _, out _)) { rings[i] = rings[--nRings]; i--; continue; } // (run up onto the bank)
                if (RiverWater.DepthAt(r.p, out _, out float t2)) off = Mathf.Max(off, Mathf.Abs(r.p.y - t2));
                float k = r.age / r.life;
                big = Mathf.Max(big, r.r0 + r.grow * r.life * (1f - (1f - k) * (1f - k)));
            }
            RingOffTop = off; BiggestRing = big;
            for (int i = 0; i < nDrops; i++)
            {
                ref var d = ref drops[i];
                d.age += dt;
                d.v.y -= 9.81f * dt;
                d.p += d.v * dt;
                bool under = d.v.y < 0f && RiverWater.DepthAt(d.p, out _, out float top) && d.p.y < top;
                if (d.age >= d.life || under)
                {
                    if (under && d.size > 1.1f) AddRing(new Vector3(d.p.x, d.p.y, d.p.z), 0.03f, 0.35f, 0.6f, 0.25f);
                    drops[i] = drops[--nDrops]; i--;
                }
            }
        }

        // ------------------------------------------------------------------ drawing

        void Make()
        {
            ringMesh = new Mesh { name = "Water ring" };
            const int seg = 40;
            var v = new List<Vector3>(); var t = new List<int>();
            for (int i = 0; i < seg; i++)
            {
                float a = i * Mathf.PI * 2f / seg;
                var o = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                v.Add(o * 0.84f); v.Add(o);
            }
            for (int i = 0; i < seg; i++)
            {
                int j = (i + 1) % seg;
                t.AddRange(new[] { i * 2, j * 2 + 1, i * 2 + 1, i * 2, j * 2, j * 2 + 1 });
            }
            ringMesh.SetVertices(v); ringMesh.SetTriangles(t, 0);
            ringMesh.SetNormals(v.ConvertAll(_ => Vector3.up)); ringMesh.RecalculateBounds();
            ringMats = new Material[Levels];
            for (int i = 0; i < Levels; i++)
            {
                var m = new Material(Shader.Find("HDRP/Lit")) { name = "Water ring " + i, enableInstancing = true };
                m.SetColor("_BaseColor", new Color(0.82f, 0.9f, 0.92f, (i + 1f) / Levels * RingAlpha)); m.SetFloat("_Smoothness", 0.9f);
                m.SetFloat("_SurfaceType", 1f); m.SetFloat("_BlendMode", 0f); m.SetFloat("_ZWrite", 0f);
                try { UnityEngine.Rendering.HighDefinition.HDMaterial.ValidateMaterial(m); } catch { }
                ringMats[i] = m;
            }
            // a drop: a little diamond
            dropMesh = new Mesh { name = "Water drop" };
            dropMesh.SetVertices(new[] { new Vector3(0, 0.035f, 0), new Vector3(0.025f, 0, 0), new Vector3(0, 0, 0.025f), new Vector3(-0.025f, 0, 0), new Vector3(0, 0, -0.025f), new Vector3(0, -0.035f, 0) });
            dropMesh.SetTriangles(new[] { 0, 2, 1, 0, 3, 2, 0, 4, 3, 0, 1, 4, 5, 1, 2, 5, 2, 3, 5, 3, 4, 5, 4, 1 }, 0);
            dropMesh.RecalculateNormals(); dropMesh.RecalculateBounds();
            dropMat = new Material(Shader.Find("HDRP/Lit")) { name = "Water drop", enableInstancing = true };
            dropMat.SetColor("_BaseColor", new Color(0.8f, 0.88f, 0.92f, DropAlpha)); dropMat.SetFloat("_Smoothness", 0.95f);
            dropMat.SetFloat("_SurfaceType", 1f); dropMat.SetFloat("_BlendMode", 0f); dropMat.SetFloat("_ZWrite", 0f);
            try { UnityEngine.Rendering.HighDefinition.HDMaterial.ValidateMaterial(dropMat); } catch { }
        }

        void Draw()
        {
            if (nRings == 0 && nDrops == 0) return;
            if (ringMesh == null) Make();
            for (int l = 0; l < Levels; l++) ringN[l] = 0;
            for (int i = 0; i < nRings; i++)
            {
                var r = rings[i];
                float k = r.age / r.life;
                float a = r.strength * Mathf.Pow(1f - k, 1.4f) * Mathf.Clamp01(r.age * 12f);
                int l = Mathf.Clamp(Mathf.FloorToInt(a * Levels), -1, Levels - 1);
                if (l < 0) continue;
                // (it eases out as it spreads)
                float s = r.r0 + r.grow * r.life * (1f - (1f - k) * (1f - k));
                ringM[l][ringN[l]++] = Matrix4x4.TRS(r.p + r.up * 0.02f, Quaternion.FromToRotation(Vector3.up, r.up), new Vector3(s, 1f, s));
            }
            for (int l = 0; l < Levels; l++)
                if (ringN[l] > 0) Graphics.RenderMeshInstanced(new RenderParams(ringMats[l]) { shadowCastingMode = ShadowCastingMode.Off }, ringMesh, 0, ringM[l], ringN[l]);
            for (int i = 0; i < nDrops; i++)
            {
                var d = drops[i];
                float sc = d.size * (1f - 0.5f * d.age / d.life);
                dropM[i] = Matrix4x4.TRS(d.p, Quaternion.LookRotation(d.v.sqrMagnitude > 1e-4f ? d.v : Vector3.up), Vector3.one * sc);
            }
            if (nDrops > 0) Graphics.RenderMeshInstanced(new RenderParams(dropMat) { shadowCastingMode = ShadowCastingMode.Off }, dropMesh, 0, dropM, nDrops);
        }
    }
}
