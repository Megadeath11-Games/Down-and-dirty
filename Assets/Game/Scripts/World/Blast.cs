using System.Collections.Generic;
using System.IO;
using FPSBase.Core;
using FPSBase.Mining;
using FPSBase.Vehicles;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace FPSBase.World
{
    /// <summary>
    /// (Dec 10 2026, "a sticky bomb of sorts to throw onto the wall to explode the stone into rocks you could push or grab with your
    /// thumb") A charge going off: a flash, a bang, a burst of dust and flying chips, and (on the game that set it off) a crater broken
    /// out of the stone, its rock thrown out as loose rocks (the ones a dozer pushes and a bucket or thumb picks up) and a spill of
    /// broken rock on the ground. Everyone near is shoved away from it, machines too (nobody is hurt). The ground, the rocks and the
    /// broken hard standing go to friends and in the save; the flash, bang and shove happen on each game for its own players.
    /// </summary>
    public static class Blast
    {
        /// <summary>The ball broken out of the ground (m), and how far above it a cliff comes down with it.</summary>
        public const float CraterR = 1.45f, Overhang = 1.1f;
        /// <summary>How far (m) people and machines are shoved.</summary>
        public const float ShoveR = 9f;
        /// <summary>Of the broken stone, the part that comes out as loose rocks (the rest is rubble on the ground).</summary>
        public const float RockPart = 0.5f;
        const int MaxRocks = 12;

        /// <summary>(tests) the last blast: stone broken (m3), rocks made, crown squares left, where.</summary>
        public static float LastBroken; public static int LastRocks, LastCrown, Count; public static Vector3 LastAt;
        public static readonly List<Boulder> LastRockList = new();
        /// <summary>The rocks blasts made (they go in the save).</summary>
        static readonly List<Boulder> made = new();
        public static IReadOnlyList<Boulder> Made => made;
        /// <summary>(tests) bangs asked for (none are played in batch mode).</summary>
        public static int Bangs;

        /// <summary>
        /// A charge goes off at `at`, stuck to a surface facing `normal`. `ours`: our game set it off (breaks the ground, makes the rocks).
        /// </summary>
        public static void Go(Vector3 at, Vector3 normal, bool ours)
        {
            if (normal.sqrMagnitude < 1e-4f) normal = Vector3.up;
            normal.Normalize();
            Count++; LastAt = at;
            Fx(at, normal);
            Bang(at);
            if (ours) Break(at, normal);
            else Remember(at);
            Shove(at);
        }

        // ------------------------------------------------------------------ the ground and the rocks

        static readonly List<Vector3> floor = new();

        static void Break(Vector3 at, Vector3 n)
        {
            // (the ball a little out from the face: a charge stuck on rock breaks a bowl, not a pit as deep as it's wide)
            Vector3 c = at + n * 0.3f;
            floor.Clear();
            var got = DigSite.BlastAll(c, CraterR, Overhang, out int crown, floor);
            Remember(at);
            LastBroken = got.volume; LastCrown = crown; LastRocks = 0; LastRockList.Clear();
            if (got.volume < 0.02f)
            {
                if (crown > 0) GameUI.Toast("Crown land: the blast only scorches the face. No breaking ground here.");
                return;
            }
            // the rocks: about half of it, in a handful of pieces
            float rockV = got.volume * RockPart;
            var rng = new System.Random(unchecked((int)(at.x * 73.1f) ^ (int)(at.z * 37.7f) ^ Count * 7919));
            float Rr(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            Vector3 side = Vector3.ProjectOnPlane(n, Vector3.up);
            bool wall = side.magnitude > 0.5f;
            side = side.sqrMagnitude > 1e-4f ? side.normalized : Vector3.zero;
            int k = 0;
            while (rockV > 0.02f && k < MaxRocks)
            {
                float r = Mathf.Clamp(Boulder.RadiusFor(Mathf.Min(rockV, Rr(0.06f, 0.5f))), 0.18f, 0.55f);
                Vector3 from = floor.Count > 0 ? floor[rng.Next(floor.Count)] : c;
                Vector3 p = from + n * (r + 0.1f) + Vector3.up * (r * 0.6f + 0.15f);
                var site = DigSite.At(p);
                if (site != null && site.Contains(p)) p.y = Mathf.Max(p.y, site.SurfaceY(p) + r * 0.9f + 0.05f);
                var b = Boulder.Spawn(p, r, false);
                if (b == null) break;
                rockV -= b.volume;
                var rb = b.GetComponent<Rigidbody>();
                if (rb != null && !rb.isKinematic)
                {
                    Vector3 rnd = new Vector3(Rr(-1f, 1f), 0f, Rr(-1f, 1f));
                    Vector3 v = (wall ? side * Rr(2.5f, 5f) : rnd.normalized * Rr(1.5f, 3.5f)) + Vector3.up * Rr(1.5f, 3.5f) + rnd * 0.8f;
                    rb.linearVelocity = v; rb.angularVelocity = Random.insideUnitSphere * 4f;
                }
                b.NetDirty = true;
                made.Add(b); LastRockList.Add(b);
                k++;
            }
            LastRocks = k;
            // the rubble: what's left, as broken rock (gravel), spilt round the crater (out in front of a face, at its foot)
            float rub = Mathf.Max(0f, got.volume - (got.volume * RockPart - rockV));
            if (rub > 0.01f)
            {
                var load = new MaterialLoad(rub, got.goldGrams) { gravel = rub * 0.85f, sand = rub * 0.05f };
                int parts = 6;
                for (int i = 0; i < parts; i++)
                {
                    float a = (i + Rr(0f, 0.8f)) / parts * Mathf.PI * 2f;
                    Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    if (wall) dir = (side * 1.3f + dir * 0.7f).normalized;
                    Vector3 g = c + dir * (CraterR + Rr(0.2f, 1.6f));
                    var s = DigSite.At(g);
                    if (s == null || !s.Contains(g)) continue;
                    g.y = s.SurfaceY(g);
                    DigSite.DropAt(g, load.Scaled(1f / parts));
                }
            }
        }

        /// <summary>Where it went off: the hard standing there is broken (kept, sent, saved).</summary>
        public static void Remember(Vector3 at)
        {
            foreach (var v in DigSite.Blasted) if ((new Vector3(v.x, v.y, v.z) - at).sqrMagnitude < 0.01f) return;
            DigSite.Blasted.Add(new Vector4(at.x, at.y, at.z, CraterR + 0.4f));
            DigSite.ApplyBlastedAll();
        }

        // ------------------------------------------------------------------ the shove

        static void Shove(Vector3 at)
        {
            // us, on foot
            var ui = GameUI.Instance;
            if (ui != null && ui.player != null && ui.ActiveVehicle == null)
            {
                var mv = ui.player.GetComponent<FPSBase.Player.SourceMovement>();
                Vector3 d = ui.player.transform.position + Vector3.up - at;
                float f = 1f - d.magnitude / ShoveR;
                if (mv != null && f > 0f)
                {
                    Vector3 h = Vector3.ProjectOnPlane(d, Vector3.up);
                    mv.Shove((h.sqrMagnitude > 1e-4f ? h.normalized : Vector3.forward) * (10f * f) + Vector3.up * (4.2f + 3f * f));
                    if (f > 0.4f) GameUI.Toast("Knocked off your feet by the blast! Stand further back.");
                }
            }
            // the machines this game runs (a friend's game shoves theirs)
            foreach (var v in VehicleBase.All)
            {
                if (v == null || v.NetRemote) continue;
                var rb = v.GetComponent<Rigidbody>();
                if (rb == null || rb.isKinematic) continue;
                Vector3 cp = rb.worldCenterOfMass, d = cp - at;
                float f = 1f - d.magnitude / ShoveR;
                if (f <= 0f) continue;
                Vector3 dir = (d.sqrMagnitude > 1e-4f ? d.normalized : Vector3.up) + Vector3.up * 0.35f;
                float dv = Mathf.Min(4f, 16000f * f / Mathf.Max(500f, rb.mass)); // (a pickup jumps, a big excavator rocks)
                rb.AddForceAtPosition(dir.normalized * dv * rb.mass, Vector3.Lerp(cp, at, 0.3f), ForceMode.Impulse);
            }
            // loose rocks this game runs
            foreach (var b in Boulder.All)
            {
                if (b == null || !b.NetMine || b.Held || b.embedded) continue;
                var rb = b.GetComponent<Rigidbody>();
                if (rb == null || rb.isKinematic) continue;
                Vector3 d = b.transform.position - at;
                float f = 1f - d.magnitude / (ShoveR * 0.6f);
                if (f <= 0f || LastRockList.Contains(b)) continue;
                rb.AddForce(((d.sqrMagnitude > 1e-4f ? d.normalized : Vector3.up) + Vector3.up * 0.4f).normalized * 5f * f, ForceMode.VelocityChange);
                b.NetDirty = true;
            }
        }

        // ------------------------------------------------------------------ the flash, the dust, the chips, the bang

        static ParticleSystem dust;
        static Material dustMat, chipMat, flashMat;
        static Mesh chipMesh;
        static AudioClip bangClip;
        static GameObject host;

        static GameObject Host()
        {
            if (host != null) return host;
            host = new GameObject("Blasts");
            Object.DontDestroyOnLoad(host);
            return host;
        }

        static void Fx(Vector3 at, Vector3 n)
        {
            if (Application.isBatchMode && !FxInBatch) return;
            var h = Host();
            // the flash: a bright ball for a blink, and a light on everything round it
            var fl = new GameObject("Blast flash");
            fl.transform.SetParent(h.transform, false);
            fl.transform.position = at + n * 0.3f;
            var ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.Destroy(ball.GetComponent<Collider>());
            ball.transform.SetParent(fl.transform, false);
            if (flashMat == null)
            {
                flashMat = new Material(Shader.Find("HDRP/Unlit")) { name = "Blast flash" };
                flashMat.SetColor("_UnlitColor", new Color(1f, 0.82f, 0.45f));
            }
            var br = ball.GetComponent<MeshRenderer>();
            br.sharedMaterial = flashMat; br.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var lgo = new GameObject("light");
            lgo.transform.SetParent(fl.transform, false);
            var hd = lgo.AddHDLight(LightType.Point);
            var lt = lgo.GetComponent<Light>();
            lt.lightUnit = UnityEngine.Rendering.LightUnit.Lumen;
            lt.color = new Color(1f, 0.75f, 0.45f); lt.range = 30f; lt.intensity = 150000f; lt.shadows = LightShadows.None;
            fl.AddComponent<Flash>().Init(ball.transform, lt);

            // the chips: bits of rock flying out and falling
            var chips = new GameObject("Blast chips");
            chips.transform.SetParent(h.transform, false);
            chips.AddComponent<Chips>().Init(at, n, ChipMat(at), ChipMesh());

            // the dust: a cloud billowing out and up, then drifting off
            var s = Dust();
            Color tone = DustTone(at);
            var rng = new System.Random(Count * 31 + 5);
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            for (int i = 0; i < 46; i++)
            {
                Vector3 dir = (n * R(0.4f, 1.2f) + new Vector3(R(-1f, 1f), R(-0.2f, 1f), R(-1f, 1f))).normalized;
                float sp = R(2f, 9f);
                var c = tone; c.a = R(0.45f, 0.8f);
                s.Emit(new ParticleSystem.EmitParams
                {
                    position = at + n * 0.3f + dir * R(0.1f, 0.8f), velocity = dir * sp + Vector3.up * R(0.5f, 2f),
                    startSize = R(1.2f, 2.8f), startLifetime = R(2.5f, 5.5f), startColor = c, rotation = R(0f, 360f),
                }, 1);
            }
        }
        /// <summary>(screenshots) draw the flash, dust and chips in batch mode too.</summary>
        public static bool FxInBatch;

        static Color DustTone(Vector3 at)
        {
            var site = DigSite.At(at);
            bool rock = site != null && site.Contains(at) && site.IsRockFace(at);
            return rock ? new Color(0.66f, 0.64f, 0.6f) : new Color(0.7f, 0.62f, 0.5f);
        }

        static ParticleSystem Dust()
        {
            if (dust != null) return dust;
            var go = new GameObject("Blast dust");
            go.transform.SetParent(Host().transform, false);
            dust = go.AddComponent<ParticleSystem>();
            dust.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = dust.main;
            main.loop = false; main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startSpeed = 0f; main.gravityModifier = 0.02f; main.maxParticles = 300;
            var em = dust.emission; em.enabled = false;
            var sh = dust.shape; sh.enabled = false;
            var col = dust.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.04f), new GradientAlphaKey(0.6f, 0.45f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var sz = dust.sizeOverLifetime; sz.enabled = true;
            sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.4f), new Keyframe(0.3f, 1.4f), new Keyframe(1f, 2.6f)));
            var lim = dust.limitVelocityOverLifetime; lim.enabled = true; lim.limit = 100f; lim.drag = 2.2f; lim.multiplyDragByParticleSize = false; lim.multiplyDragByParticleVelocity = false;
            var vel = dust.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(0.3f); vel.y = new ParticleSystem.MinMaxCurve(0.25f); vel.z = new ParticleSystem.MinMaxCurve(0.15f);
            var rot = dust.rotationOverLifetime; rot.enabled = true; rot.z = new ParticleSystem.MinMaxCurve(-0.4f, 0.4f);
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.sortMode = ParticleSystemSortMode.Distance;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.maxParticleSize = 0.5f;
            dustMat = new Material(ExhaustSmoke.SmokeMaterial()) { name = "Blast dust" };
            dustMat.SetFloat("_Light", 1f);
            r.sharedMaterial = dustMat;
            dust.Play();
            return dust;
        }

        static Material ChipMat(Vector3 at)
        {
            if (chipMat != null) return chipMat;
            var site = DigSite.Instance;
            if (site != null && site.rockMaterial != null) chipMat = new Material(site.rockMaterial) { name = "Blast chips" };
            else
            {
                chipMat = new Material(Shader.Find("HDRP/Lit")) { name = "Blast chips" };
                chipMat.SetColor("_BaseColor", new Color(0.45f, 0.43f, 0.4f));
            }
            chipMat.enableInstancing = true; // (drawn as instances)
            return chipMat;
        }

        static Mesh ChipMesh()
        {
            if (chipMesh != null) return chipMesh;
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            chipMesh = go.GetComponent<MeshFilter>().sharedMesh;
            Object.Destroy(go);
            return chipMesh;
        }

        static void Bang(Vector3 at)
        {
            Bangs++;
            if (Application.isBatchMode) return; // (tests are silent)
            var cam = TuftRenderer.ActiveCamera();
            if (cam != null && (cam.transform.position - at).sqrMagnitude > 400f * 400f) return;
            var go = new GameObject("Blast bang");
            go.transform.SetParent(Host().transform, false);
            go.transform.position = at;
            var src = go.AddComponent<AudioSource>();
            src.clip = BangClip(); src.spatialBlend = 1f; src.minDistance = 12f; src.maxDistance = 400f;
            src.rolloffMode = AudioRolloffMode.Logarithmic; src.dopplerLevel = 0f;
            src.volume = GameSettings.EffectsVolume; src.pitch = Random.Range(0.92f, 1.06f);
            src.Play();
            Object.Destroy(go, src.clip.length + 0.2f);
        }

        /// <summary>A bang made here (no audio file): a sharp crack, then a low rumble rolling away.</summary>
        static AudioClip BangClip()
        {
            if (bangClip != null) return bangClip;
            const int rate = 44100; int n = (int)(rate * 2.6f);
            var d = new float[n];
            var rng = new System.Random(42);
            float lp1 = 0f, lp2 = 0f, lp3 = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float w = (float)rng.NextDouble() * 2f - 1f;
                lp1 += (w - lp1) * 0.5f;           // crack (bright)
                lp2 += (w - lp2) * 0.04f;          // body
                lp3 += (lp2 - lp3) * 0.02f;        // rumble (deep)
                float crack = lp1 * Mathf.Exp(-t * 38f) * 1.1f;
                float body = lp2 * Mathf.Exp(-t * 4.5f) * 3.2f;
                float rumble = lp3 * (Mathf.Exp(-t * 1.3f)) * 9f * (0.7f + 0.3f * Mathf.Sin(t * 13f));
                float thump = Mathf.Sin(2f * Mathf.PI * (46f - t * 10f) * t) * Mathf.Exp(-t * 6f) * 0.8f;
                float a = Mathf.Clamp01(t / 0.002f);
                d[i] = Mathf.Clamp((crack + body + rumble + thump) * a, -1f, 1f);
            }
            bangClip = AudioClip.Create("Blast", n, 1, rate, false);
            bangClip.SetData(d, 0);
            return bangClip;
        }

        class Flash : MonoBehaviour
        {
            Transform ball; Light lt; float t;
            public void Init(Transform b, Light l) { ball = b; lt = l; }
            void Update()
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / 0.22f);
                if (ball != null) { float s = Mathf.Lerp(0.6f, 3.2f, Mathf.Sqrt(k)); ball.localScale = Vector3.one * s; if (k > 0.5f) ball.gameObject.SetActive(false); }
                if (lt != null) lt.intensity = 150000f * (1f - k) * (1f - k);
                if (t > 0.3f) Destroy(gameObject);
            }
        }

        /// <summary>Chips of rock flying out: drawn as instances, falling under gravity till they reach the ground, then gone.</summary>
        class Chips : MonoBehaviour
        {
            const int N = 40;
            readonly Vector3[] p = new Vector3[N], v = new Vector3[N], spin = new Vector3[N], sz = new Vector3[N];
            readonly Quaternion[] q = new Quaternion[N];
            readonly bool[] down = new bool[N];
            readonly Matrix4x4[] m = new Matrix4x4[N];
            Material mat; Mesh mesh; float t;
            public void Init(Vector3 at, Vector3 n, Material mt, Mesh me)
            {
                mat = mt; mesh = me;
                for (int i = 0; i < N; i++)
                {
                    Vector3 dir = (n * Random.Range(0.5f, 1.4f) + Random.insideUnitSphere).normalized;
                    p[i] = at + n * 0.25f + Random.insideUnitSphere * 0.3f;
                    v[i] = dir * Random.Range(4f, 13f) + Vector3.up * Random.Range(1f, 4f);
                    spin[i] = Random.insideUnitSphere * 720f;
                    float s = Random.Range(0.04f, 0.16f);
                    sz[i] = new Vector3(s * Random.Range(0.7f, 1.3f), s * Random.Range(0.5f, 1f), s * Random.Range(0.7f, 1.4f));
                    q[i] = Random.rotation;
                }
            }
            void Update()
            {
                float dt = Mathf.Min(Time.deltaTime, 0.05f);
                t += dt;
                int live = 0;
                for (int i = 0; i < N; i++)
                {
                    if (!down[i])
                    {
                        v[i] += Physics.gravity * dt;
                        Vector3 np = p[i] + v[i] * dt;
                        var site = DigSite.At(np);
                        if (site != null && site.Contains(np) && np.y < site.SurfaceY(np)) { down[i] = true; np.y = site.SurfaceY(np) + sz[i].y * 0.5f; }
                        p[i] = np;
                        q[i] = Quaternion.Euler(spin[i] * dt) * q[i];
                    }
                    m[live++] = Matrix4x4.TRS(p[i], q[i], sz[i]);
                }
                if (mat != null && mesh != null) Graphics.DrawMeshInstanced(mesh, 0, mat, m, live, null, UnityEngine.Rendering.ShadowCastingMode.Off, false);
                if (t > 3.5f) Destroy(gameObject);
            }
        }

        // ------------------------------------------------------------------ save

        const int Tag = 0x424C5354; // "BLST" (Dec 10 2026): where charges went off, the rocks they made, the charges you carry. Older saves end before it.

        public static void SaveWrite(BinaryWriter w)
        {
            w.Write(Tag);
            w.Write(DigSite.Blasted.Count);
            foreach (var v in DigSite.Blasted) { w.Write(v.x); w.Write(v.y); w.Write(v.z); w.Write(v.w); }
            made.RemoveAll(b => b == null);
            var keep = new List<Boulder>();
            foreach (var b in made) if (!b.Held) keep.Add(b);
            w.Write(keep.Count);
            foreach (var b in keep)
            {
                var t = b.transform;
                w.Write(t.position.x); w.Write(t.position.y); w.Write(t.position.z);
                w.Write(t.rotation.x); w.Write(t.rotation.y); w.Write(t.rotation.z); w.Write(t.rotation.w);
                w.Write(b.radius);
            }
            w.Write(FPSBase.Player.StickyBomb.Carried);
        }

        /// <summary>Clears what's here first (a load, or the start of one that ends before it).</summary>
        public static void Clear()
        {
            DigSite.Blasted.Clear();
            foreach (var b in made) if (b != null) Object.Destroy(b.gameObject);
            made.Clear(); LastRockList.Clear();
            StickyCharge.ClearAll();
        }

        public static void SaveRead(BinaryReader r)
        {
            Clear();
            long at = r.BaseStream.Position;
            if (r.BaseStream.Length - at < 4 || r.ReadInt32() != Tag) { r.BaseStream.Position = at; return; }
            int n = r.ReadInt32();
            for (int i = 0; i < n; i++) DigSite.Blasted.Add(new Vector4(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle()));
            int k = r.ReadInt32();
            for (int i = 0; i < k; i++)
            {
                var p = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                var q = new Quaternion(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                float rad = r.ReadSingle();
                var b = Boulder.Spawn(p, rad, false);
                if (b == null) continue;
                b.transform.rotation = q;
                var rb = b.GetComponent<Rigidbody>();
                if (rb != null) { rb.position = p; rb.rotation = q; }
                b.NetDirty = true;
                made.Add(b);
            }
            FPSBase.Player.StickyBomb.Carried = r.ReadInt32();
            DigSite.ApplyBlastedAll();
        }
    }
}
