using UnityEngine;

namespace FPSBase.Vehicles
{
    /// <summary>
    /// Diesel smoke out of the exhaust stack, Groundbreak's way: while the engine runs it puffs a thin grey haze at
    /// idle; the harder the engine is loaded the faster it puffs, the bigger and darker the puffs (black under a hard
    /// dig) and the longer they hang. They rise, slow, spread and drift off on the breeze.
    /// </summary>
    public class ExhaustSmoke : MonoBehaviour
    {
        /// <summary>(tests, settings) false: no exhaust smoke.</summary>
        public static bool On = true;
        VehicleBase v;
        Transform stack;
        Transform[] stacks;
        int next;
        bool tail; // (a tailpipe out the back, not a stack)
        float lift, size = 1f, timer;
        ParticleSystem ps;
        Rigidbody rb;
        static Material mat;
        static int litFrame = -1;
        static Light sun;
        /// <summary>(tests) puffs put out, and the last one's grey (0 black .. 1 white) and size (m).</summary>
        public int Puffs { get; private set; }
        public float LastGrey { get; private set; }
        public float LastSize { get; private set; }
        public ParticleSystem System => ps;

        /// <summary>Smoke from `stackTop` (its top, if it's a visible part) on a machine about `scale` times the 20 t's size.</summary>
        public static ExhaustSmoke Attach(VehicleBase v, Transform stackTop, float scale)
        {
            if (v == null || stackTop == null) return null;
            var s = v.gameObject.GetComponent<ExhaustSmoke>() ?? v.gameObject.AddComponent<ExhaustSmoke>();
            s.v = v; s.stack = stackTop; s.stacks = new[] { stackTop }; s.size = Mathf.Max(0.3f, scale);
            s.rb = v.GetComponent<Rigidbody>();
            var r = stackTop.GetComponent<Renderer>();
            // (a visible pipe: out of its top end)
            s.lift = r != null ? Mathf.Abs(stackTop.lossyScale.y) * 0.5f : 0f;
            return s;
        }

        /// <summary>The stacks' tops (tests).</summary>
        public Transform[] Stacks => stacks;
        public bool Tailpipe => tail;
        static Material pipeMat;

        /// <summary>
        /// A machine whose model has no stack marked gets one: a dozer's on the hood ahead of the cab, a loader's and a
        /// grader's on the engine behind it (a skid steer's low at the back), a truck's up the back of the cab to the roof
        /// (a semi's both sides), a pickup's tailpipe out under the back.
        /// </summary>
        public static ExhaustSmoke Fit(VehicleBase v)
        {
            if (v == null || v is MiniExcavator) return null;
            var rb = v.GetComponent<Rigidbody>();
            float mass = rb != null ? rb.mass : 10000f;
            float k = Mathf.Pow(Mathf.Max(800f, mass) / 20000f, 1f / 3f);
            foreach (var t in v.GetComponentsInChildren<Transform>(true)) if (t.name == "Exhaust") return Attach(v, t, k);
            if (!(v is EarthmoverBase) && !(v is DumpPickup)) return null;
            Transform root = v.transform;
            // its size in its own frame
            bool any = false; Bounds b = default;
            foreach (var r in v.GetComponentsInChildren<MeshRenderer>(false))
            {
                var wb = r.bounds;
                for (int c = 0; c < 8; c++)
                {
                    Vector3 p = root.InverseTransformPoint(new Vector3((c & 1) == 0 ? wb.min.x : wb.max.x, (c & 2) == 0 ? wb.min.y : wb.max.y, (c & 4) == 0 ? wb.min.z : wb.max.z));
                    if (!any) { b = new Bounds(p, Vector3.zero); any = true; } else b.Encapsulate(p);
                }
            }
            if (!any) return null;
            var eye = v.CabEye;
            Vector3 cab = eye != null ? root.InverseTransformPoint(eye.position) : new Vector3(0f, b.max.y - 0.8f, b.center.z);
            float halfW = b.extents.x;
            float kt = Mathf.Clamp(k, 0.75f, 1.3f);
            var want = new System.Collections.Generic.List<(Vector3 at, float h, bool roof)>();
            bool tailpipe = false;
            if (v is Bulldozer) want.Add((new Vector3(halfW * 0.18f, 0f, cab.z + (b.max.z - cab.z) * 0.38f), 0.6f * k, false));
            else if (v is FrontLoader)
            {
                if (mass < 6500f) want.Add((new Vector3(halfW * 0.45f, 0f, b.min.z + b.size.z * 0.12f), 0.35f * k, false));
                else want.Add((new Vector3(halfW * 0.3f, 0f, cab.z - (cab.z - b.min.z) * 0.55f), 0.6f * k, false));
            }
            else if (v is MotorGrader) want.Add((new Vector3(halfW * 0.3f, 0f, cab.z - (cab.z - b.min.z) * 0.55f), 0.6f * k, false));
            else if (v is SemiTruck)
            {
                float x = Mathf.Min(halfW, 1.25f) * 0.9f;
                want.Add((new Vector3(x, 0f, cab.z - 1.3f), 0f, true));
                want.Add((new Vector3(-x, 0f, cab.z - 1.3f), 0f, true));
            }
            else if (v is DumpPickup)
            {
                if (mass < 4500f && !(v is MixerTruck)) tailpipe = true;
                else want.Add((new Vector3(Mathf.Min(halfW, 1.3f) * 0.85f, 0f, cab.z - 0.9f * kt), 0f, true));
            }
            else return null;
            if (pipeMat == null)
            {
                var sh = Shader.Find("HDRP/Lit");
                pipeMat = new Material(sh != null ? sh : Shader.Find("Standard")) { name = "Exhaust pipe" };
                pipeMat.SetColor("_BaseColor", new Color(0.1f, 0.095f, 0.09f)); pipeMat.SetFloat("_Metallic", 0.55f); pipeMat.SetFloat("_Smoothness", 0.35f);
            }
            var tops = new System.Collections.Generic.List<Transform>();
            var cols = v.GetComponentsInChildren<Collider>();
            if (tailpipe)
            {
                Vector3 local = new Vector3(halfW * 0.5f, b.min.y + 0.42f, b.min.z + 0.12f);
                float d = 0.07f;
                var top = Pipe(root, root, root.TransformPoint(local + Vector3.forward * 0.3f), root.TransformPoint(local), d);
                tops.Add(top);
            }
            else
                foreach (var (at, h, roof) in want)
                {
                    // the machine's own top under it (its body's colliders), and the part it's on (a loader's rear frame swings)
                    Vector3 from = root.TransformPoint(new Vector3(at.x, b.max.y + 1f, at.z));
                    var ray = new Ray(from, -root.up);
                    float best = float.MaxValue; Transform on = root;
                    foreach (var c in cols)
                    {
                        if (c == null || c.isTrigger || c is WheelCollider || !c.enabled) continue;
                        if (c.Raycast(ray, out var hit, b.size.y + 2f) && hit.distance < best) { best = hit.distance; on = c.transform; }
                    }
                    Vector3 baseW = best < float.MaxValue ? from - root.up * best : root.TransformPoint(new Vector3(at.x, cab.y - 0.8f, at.z));
                    float baseY = root.InverseTransformPoint(baseW).y;
                    float height = roof ? Mathf.Max(0.5f, cab.y + 0.55f * kt - baseY) : Mathf.Max(0.25f, h);
                    float d = roof ? 0.13f * kt : Mathf.Clamp(0.12f * k, 0.06f, 0.3f);
                    tops.Add(Pipe(root, on, baseW - root.up * 0.05f, baseW + root.up * height, d));
                }
            if (tops.Count == 0) return null;
            var s = Attach(v, tops[0], tailpipe ? 0.5f : k);
            if (s == null) return null;
            s.stacks = tops.ToArray(); s.tail = tailpipe; s.lift = 0f;
            return s;
        }

        // a dark steel pipe from `from` to `to`, on `parent`; returns its open end
        static Transform Pipe(Transform root, Transform parent, Vector3 from, Vector3 to, float d)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            DestroyImmediate(go.GetComponent<Collider>()); // (not part of the machine's body)
            go.name = "Exhaust pipe";
            go.layer = root.gameObject.layer;
            float len = Vector3.Distance(from, to);
            go.transform.SetPositionAndRotation((from + to) * 0.5f, Quaternion.FromToRotation(Vector3.up, (to - from).normalized) );
            go.transform.localScale = new Vector3(d, len * 0.5f, d);
            go.transform.SetParent(parent, true);
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = pipeMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            var top = new GameObject("Exhaust").transform;
            top.SetPositionAndRotation(to, Quaternion.FromToRotation(Vector3.up, (to - from).normalized));
            top.SetParent(parent, true);
            return top;
        }

        ParticleSystem Make()
        {
            var go = new GameObject("Exhaust smoke");
            go.transform.SetParent(transform, false);
            var p = go.AddComponent<ParticleSystem>();
            p.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = p.main;
            main.loop = false; main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startSpeed = 0f; main.gravityModifier = 0f;
            main.maxParticles = 300;
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            var em = p.emission; em.enabled = false;
            var sh = p.shape; sh.enabled = false;
            // fades in fast, then thins out as it spreads (Groundbreak's min(1, (1 - t) * 6) * t)
            var col = p.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.83f, 0.16f), new GradientAlphaKey(0.5f, 0.5f), new GradientAlphaKey(0.2f, 0.8f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var sz = p.sizeOverLifetime; sz.enabled = true;
            sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 4.2f)));
            // rising slows (the air holds it), and the breeze takes it
            var lim = p.limitVelocityOverLifetime; lim.enabled = true; lim.limit = 100f; lim.drag = 0.8f; lim.multiplyDragByParticleSize = false; lim.multiplyDragByParticleVelocity = false;
            var vel = p.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(0.25f); vel.y = new ParticleSystem.MinMaxCurve(0f); vel.z = new ParticleSystem.MinMaxCurve(0.1f);
            var rot = p.rotationOverLifetime; rot.enabled = true; rot.z = new ParticleSystem.MinMaxCurve(-0.4f, 0.4f);
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.sortMode = ParticleSystemSortMode.Distance;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.sharedMaterial = Material();
            p.Play();
            return p;
        }

        /// <summary>(the dust off the tracks is drawn the same way)</summary>
        internal static Material SmokeMaterial() => Material();

        static Material Material()
        {
            if (mat != null) return mat;
            var sh = Resources.Load<Shader>("Shaders/ExhaustSmoke");
            if (sh == null || !sh.isSupported) sh = Shader.Find("HDRP/Unlit");
            mat = new Material(sh) { name = "Exhaust smoke" };
            mat.SetTexture("_MainTex", Puff());
            mat.SetFloat("_Light", 1f);
            return mat;
        }

        // a soft round puff, a little lumpy
        static Texture2D Puff()
        {
            const int n = 64;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "Smoke puff" };
            var px = new Color32[n * n];
            var rng = new System.Random(7);
            var blobs = new Vector3[7];
            for (int b = 0; b < blobs.Length; b++)
                blobs[b] = new Vector3((float)rng.NextDouble() * 0.5f + 0.25f, (float)rng.NextDouble() * 0.5f + 0.25f, 0.16f + (float)rng.NextDouble() * 0.14f);
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = (x + 0.5f) / n, w = (y + 0.5f) / n;
                    float d = Vector2.Distance(new Vector2(u, w), new Vector2(0.5f, 0.5f)) * 2f;
                    float a = Mathf.Clamp01(1f - d); a = a * a * (3f - 2f * a);
                    float lump = 0f;
                    foreach (var b in blobs) { float e = Vector2.Distance(new Vector2(u, w), new Vector2(b.x, b.y)) / b.z; lump = Mathf.Max(lump, Mathf.Clamp01(1f - e * e)); }
                    a *= 0.55f + 0.45f * lump;
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            t.SetPixels32(px);
            t.Apply(false, true);
            return t;
        }

        void LateUpdate()
        {
            var e = v != null ? v.Engine : null;
            if (!On || e == null || !e.Running || stack == null || stacks == null) return;
            if (ps == null) ps = Make();
            Daylight();
            timer -= Time.deltaTime;
            // (8 puffs a second at idle, 25 flat out: more than one a frame when it's working hard)
            for (int n = 0; timer <= 0f && n < 4; n++) Puff(e);
        }

        void Puff(EngineAudio e)
        {
            // (revved: a stab of the throttle throws a big dark puff, high revs blow it out faster)
            float kick = e.Kick, revs = e.Revs01;
            float load = Mathf.Clamp01(Mathf.Max(e.EngineLoad, kick));
            timer += 0.12f - load * 0.08f;
            if (timer < -0.2f) timer = 0f;
            var st = stacks[next++ % stacks.Length];
            if (st == null) return;
            Vector3 dir = tail ? (st.up * 0.85f + Vector3.up * 0.3f).normalized : Vector3.up;
            Vector3 at = st.position + st.up * lift;
            Vector3 carry = rb != null && !rb.isKinematic ? rb.GetPointVelocity(at) * 0.6f : Vector3.zero;
            float k = Mathf.Sqrt(size);
            float grey = Mathf.Max(0.05f, 0.12f + (1f - load) * 0.35f - kick * 0.04f);
            float s = (0.25f + load * 0.5f + kick * 0.1f) * k;
            var ep = new ParticleSystem.EmitParams
            {
                position = at + Random.insideUnitSphere * 0.03f * k,
                velocity = carry + dir * (1.5f + Random.value + revs * 1.0f + kick * 0.8f) * k + new Vector3(Random.value - 0.5f, 0f, Random.value - 0.5f) * 0.3f * k + new Vector3(0.4f, 0f, 0f),
                startLifetime = (1.2f + load) * Mathf.Lerp(1f, k, 0.5f),
                startSize = s,
                startColor = new Color(grey, grey, grey, 0.32f + 0.5f * load),
            };
            ps.Emit(ep, 1);
            Puffs++; LastGrey = grey; LastSize = s;
        }

        // smoke in the shade of the day: grey in the sun, dim at dusk
        static void Daylight()
        {
            if (litFrame == Time.frameCount || mat == null) return;
            litFrame = Time.frameCount;
            if (sun == null || !sun.isActiveAndEnabled)
            {
                sun = RenderSettings.sun;
                if (sun == null) foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l.type == LightType.Directional && l.isActiveAndEnabled) { sun = l; break; }
            }
            float up = sun != null ? Mathf.Clamp01(-sun.transform.forward.y * 2.5f) : 1f;
            mat.SetFloat("_Light", 0.25f + 0.75f * up);
        }
    }
}
