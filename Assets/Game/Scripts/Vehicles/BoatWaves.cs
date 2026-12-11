using System.Collections.Generic;
using FPSBase.World;
using UnityEngine;
using UnityEngine.Rendering;

namespace FPSBase.Vehicles
{
    /// <summary>
    /// (Dec 10 2026, "make waves") A jetboat going through the water leaves a wake: two waves running off its stern in a vee
    /// that spreads (about 19 degrees each side, as a real boat's), a foamy wash down the middle from the jet, carried off by
    /// the river's current and dying away over a few seconds. Biggest just off the plane (the hull's pushing the most water
    /// about), smaller once it's skimming. They're real waves: a boat crossing one (yours turning back over your own, or a
    /// friend's) is lifted and rocked by it, and they're drawn raised off the water as they are.
    /// Every game makes the wakes of every boat it shows from how it moves, so a friend's boat leaves the same wake on yours.
    /// </summary>
    public class BoatWaves : MonoBehaviour
    {
        struct Sample { public Vector3 p, side; public float v, t, top; }

        class Trail
        {
            public JetBoat boat;
            public readonly Sample[] s = new Sample[Max];
            public int head = -1, count;
            public float nextAt;
            public Vector3 lastPos; public float lastTime; public bool hasLast; public float speed;
            public Vector2 min, max; // (the ground the wake covers, flat: quick "not near it")
            public Mesh mesh;
            public bool live; public Sample now; // (the stern as it is this frame: the wake's newest end)
            public Sample At(int k) => s[(head - k + Max * 4) % Max]; // k = 0 newest
        }

        const int Max = 46;
        const float Every = 0.11f, Life = 5f, Spread = 0.33f, HalfBeam = 0.95f;
        static readonly List<Trail> trails = new();
        static BoatWaves instance;

        /// <summary>(tests) how many wake points a boat has laid down that are still there.</summary>
        public static int SamplesFor(JetBoat b) { foreach (var t in trails) if (t.boat == b) return t.count; return 0; }
        /// <summary>(tests) how many triangles of wake were drawn last frame.</summary>
        public static int TrianglesDrawn;

        static void Ensure()
        {
            if (instance != null) return;
            var go = new GameObject("Boat Waves");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<BoatWaves>();
        }

        /// <summary>The boat (on any game, run there or a friend's) is where it is this frame: lays down its wake.</summary>
        public static void Track(JetBoat b)
        {
            Ensure();
            Trail tr = null;
            foreach (var t in trails) if (t.boat == b) { tr = t; break; }
            if (tr == null) { tr = new Trail { boat = b }; trails.Add(tr); }
            var bt = b.transform;
            float now = Time.time;
            Vector3 pos = bt.position;
            if (tr.hasLast && ((pos - tr.lastPos).sqrMagnitude > 25f || now - tr.lastTime > 1f)) { tr.speed = 0f; tr.hasLast = false; } // (set down somewhere else: no wake across)
            if (tr.hasLast && now > tr.lastTime + 1e-4f)
            {
                Vector3 d = pos - tr.lastPos; d.y = 0f;
                float sp = d.magnitude / (now - tr.lastTime);
                tr.speed = Mathf.Lerp(tr.speed, Mathf.Min(sp, 30f), Mathf.Clamp01((now - tr.lastTime) * 6f));
            }
            tr.lastPos = pos; tr.lastTime = now; tr.hasLast = true;
            Vector3 fwd = Vector3.ProjectOnPlane(bt.forward, Vector3.up);
            if (fwd.sqrMagnitude < 1e-4f) { tr.live = false; return; }
            fwd.Normalize();
            Vector3 stern = bt.TransformPoint(new Vector3(0f, 0f, JetBoat.Stern + 0.15f));
            // (only in the water: its keel down at the water's top, give or take)
            bool wet = JetBoat.WaterTop(stern, out float top) && stern.y < top + 0.12f && stern.y > top - 1.2f && !b.RidingTrailer;
            tr.live = wet && tr.speed > 0.8f;
            if (!tr.live) return;
            var smp = new Sample { p = new Vector3(stern.x, top, stern.z), side = Vector3.Cross(Vector3.up, fwd), v = tr.speed, t = now, top = top };
            tr.now = smp;
            if (now >= tr.nextAt)
            {
                tr.nextAt = now + Every;
                tr.head = (tr.head + 1) % Max;
                tr.s[tr.head] = smp;
                tr.count = Mathf.Min(Max, tr.count + 1);
            }
        }

        /// <summary>How tall a boat's wake is going `v` m/s (m): pushing water hardest just off the plane, less once it skims.</summary>
        static float Amp(float v) => 0.17f * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.8f, 6f, v)) * Mathf.Lerp(1f, 0.55f, Mathf.InverseLerp(9f, 15f, v));

        /// <summary>The wake's height across from its line: the crest `c` out, a little trough inside it.</summary>
        static float Profile(float d, float c, float w)
        {
            float x = (Mathf.Abs(d) - c) / w;
            float y = x + 1.4f;
            return Mathf.Exp(-x * x) - 0.3f * Mathf.Exp(-y * y);
        }

        /// <summary>How far the wakes about lift (or drop) the water's top at a point (m). A boat doesn't feel its own newest wake
        /// (that's the water it's pushing aside itself), only its old one once it comes back across it.</summary>
        public static float Height(Vector3 p, JetBoat self = null)
        {
            if (trails.Count == 0) return 0f;
            float h = 0f, now = Time.time;
            foreach (var tr in trails)
            {
                if (tr.count < 2 || tr.boat == null) continue;
                if (p.x < tr.min.x || p.x > tr.max.x || p.z < tr.min.y || p.z > tr.max.y) continue;
                bool own = tr.boat == self;
                for (int k = 0; k + 1 < tr.count; k++)
                {
                    Sample a = tr.At(k), b = tr.At(k + 1);
                    float ageA = now - a.t;
                    if (ageA > Life) break;
                    if (own && ageA < 1.4f) continue;
                    Vector3 seg = b.p - a.p; seg.y = 0f;
                    float L2 = seg.sqrMagnitude;
                    Vector3 rel = p - a.p; rel.y = 0f;
                    float u = L2 > 1e-4f ? Vector3.Dot(rel, seg) / L2 : 0f;
                    if (u < 0f || u >= 1f) continue;
                    Vector3 side = Vector3.Lerp(a.side, b.side, u);
                    float d = Vector3.Dot(rel - seg * u, side);
                    float age = Mathf.Lerp(ageA, now - b.t, u), v = Mathf.Lerp(a.v, b.v, u);
                    float c = HalfBeam + Spread * v * age, w = 0.45f + 0.22f * age;
                    if (Mathf.Abs(Mathf.Abs(d) - c) > 3f * w) continue;
                    h += Amp(v) * Mathf.Exp(-age / 2f) * Mathf.Clamp01(age * 4f) * Profile(d, c, w);
                }
            }
            return h;
        }

        // ------------------------------------------------------------------ carried off and drawn

        static Material[] mats;
        static readonly float[] Alpha = { 0.42f, 0.28f, 0.16f, 0.07f };
        const int Buckets = 4;
        static readonly int[] Sides = { -1, 1 }; // (one array, not a new one for every section of every wake every frame)
        static readonly float[] Lat = { -0.45f, 0f, 0.45f }; // (across one crest, in its widths: the white line along its top)
        readonly List<Vector3> verts = new();
        readonly List<int>[] tris = { new(), new(), new(), new() };

        void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.1f), now = Time.time;
            for (int i = trails.Count - 1; i >= 0; i--)
            {
                var tr = trails[i];
                if (tr.boat == null) { if (tr.mesh != null) Destroy(tr.mesh); trails.RemoveAt(i); continue; }
                // the river carries what's laid down off downstream
                Vector2 mn = new Vector2(1e9f, 1e9f), mx = new Vector2(-1e9f, -1e9f);
                int alive = 0;
                for (int k = 0; k < tr.count; k++)
                {
                    int idx = (tr.head - k + Max * 4) % Max;
                    ref var s = ref tr.s[idx];
                    float age = now - s.t;
                    if (age > Life) break;
                    alive++;
                    Vector3 f = RiverWater.FlowAt(s.p); f.y = 0f;
                    s.p += f * dt;
                    float reach = HalfBeam + Spread * s.v * age + 1.5f;
                    mn = Vector2.Min(mn, new Vector2(s.p.x - reach, s.p.z - reach));
                    mx = Vector2.Max(mx, new Vector2(s.p.x + reach, s.p.z + reach));
                }
                tr.count = alive;
                tr.min = mn; tr.max = mx;
            }
        }

        void LateUpdate()
        {
            TrianglesDrawn = 0;
            var cam = FPSBase.Mining.TuftRenderer.ActiveCamera();
            if (cam == null) return;
            Vector3 eye = cam.transform.position;
            float now = Time.time;
            foreach (var tr in trails)
            {
                if (tr.boat == null || tr.count < 1) continue;
                if ((tr.At(0).p - eye).sqrMagnitude > 220f * 220f) continue;
                if (mats == null) MakeMats();
                if (tr.mesh == null) { tr.mesh = new Mesh { name = "Boat wake" }; tr.mesh.MarkDynamic(); }
                verts.Clear(); foreach (var t in tris) t.Clear();
                // the sections, newest (the stern now) to oldest
                int n = tr.count + (tr.live ? 1 : 0);
                const int per = 8; // 3 across each crest, 2 for the wash
                for (int k = 0; k < n; k++)
                {
                    Sample s = tr.live ? (k == 0 ? tr.now : tr.At(k - 1)) : tr.At(k);
                    float age = Mathf.Max(0f, now - s.t);
                    float amp = Amp(s.v) * Mathf.Exp(-age / 2f) * Mathf.Clamp01(age * 4f + 0.25f);
                    float c = HalfBeam + Spread * s.v * age, w = 0.45f + 0.22f * age;
                    foreach (int sg in Sides)
                        for (int j = 0; j < Lat.Length; j++)
                        {
                            float d = sg * (c + Lat[j] * w);
                            verts.Add(OnWater(s.p + s.side * d, s.top, amp * Profile(d, c, w) + 0.018f));
                        }
                    // the jet's wash down the middle: white, spreading and going soon
                    float wash = 0.45f + 0.35f * age;
                    float washUp = age < 2.6f ? 0.022f : -0.3f;
                    verts.Add(OnWater(s.p - s.side * wash, s.top, washUp));
                    verts.Add(OnWater(s.p + s.side * wash, s.top, washUp));
                    if (k == 0) continue;
                    int b = Mathf.Clamp((int)(age / (Life / Buckets)), 0, Buckets - 1);
                    if (s.v < 1.2f) b = Mathf.Min(Buckets - 1, b + 1);
                    var tl = tris[b];
                    int i0 = (k - 1) * per, i1 = k * per;
                    for (int arm = 0; arm < 2; arm++)
                        for (int j = 0; j + 1 < Lat.Length; j++)
                        {
                            int a0 = i0 + arm * 3 + j, a1 = a0 + 1, b0 = i1 + arm * 3 + j, b1 = b0 + 1;
                            // (facing up: the arm out on the right runs the other way across)
                            if (arm == 0) { tl.Add(a0); tl.Add(b0); tl.Add(a1); tl.Add(a1); tl.Add(b0); tl.Add(b1); }
                            else { tl.Add(a0); tl.Add(a1); tl.Add(b0); tl.Add(a1); tl.Add(b1); tl.Add(b0); }
                        }
                    if (age < 2.6f)
                    {
                        int w0 = i0 + 6, w1 = i1 + 6;
                        tl.Add(w0); tl.Add(w0 + 1); tl.Add(w1); tl.Add(w0 + 1); tl.Add(w1 + 1); tl.Add(w1);
                    }
                }
                var m = tr.mesh;
                m.Clear();
                if (n < 2) continue;
                m.SetVertices(verts);
                m.subMeshCount = Buckets;
                for (int b = 0; b < Buckets; b++) m.SetTriangles(tris[b], b, false);
                m.RecalculateNormals(); m.RecalculateBounds();
                for (int b = 0; b < Buckets; b++)
                {
                    if (tris[b].Count == 0) continue;
                    Graphics.RenderMesh(new RenderParams(mats[b]) { shadowCastingMode = ShadowCastingMode.Off, worldBounds = m.bounds }, m, b, Matrix4x4.identity);
                    TrianglesDrawn += tris[b].Count / 3;
                }
            }
        }

        /// <summary>A point of the wake: on the water's top there (lifted `up`), tucked under the bank where there's no water.</summary>
        static Vector3 OnWater(Vector3 p, float top, float up)
        {
            if (JetBoat.WaterTop(p, out float t) && Mathf.Abs(t - top) < 0.5f) return new Vector3(p.x, t + up, p.z);
            return new Vector3(p.x, top - 0.45f, p.z);
        }

        static void MakeMats()
        {
            mats = new Material[Buckets];
            for (int i = 0; i < Buckets; i++)
            {
                var m = new Material(Shader.Find("HDRP/Lit")) { name = "Boat wake " + i };
                m.SetColor("_BaseColor", new Color(0.86f, 0.93f, 0.95f, Alpha[i])); m.SetFloat("_Smoothness", 0.92f);
                m.SetFloat("_SurfaceType", 1f); m.SetFloat("_BlendMode", 0f); m.SetFloat("_ZWrite", 0f);
                m.SetFloat("_DoubleSidedEnable", 1f); // (backing up, the wake runs the other way)
                try { UnityEngine.Rendering.HighDefinition.HDMaterial.ValidateMaterial(m); } catch { }
                mats[i] = m;
            }
        }
    }
}
