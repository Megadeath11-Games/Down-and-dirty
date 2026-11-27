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
            s.v = v; s.stack = stackTop; s.size = Mathf.Max(0.3f, scale);
            s.rb = v.GetComponent<Rigidbody>();
            var r = stackTop.GetComponent<Renderer>();
            // (a visible pipe: out of its top end)
            s.lift = r != null ? Mathf.Abs(stackTop.lossyScale.y) * 0.5f : 0f;
            return s;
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
            if (!On || e == null || !e.Running || stack == null) return;
            if (ps == null) ps = Make();
            Daylight();
            timer -= Time.deltaTime;
            // (8 puffs a second at idle, 25 flat out: more than one a frame when it's working hard)
            for (int n = 0; timer <= 0f && n < 4; n++) Puff(e);
        }

        void Puff(EngineAudio e)
        {
            float load = Mathf.Clamp01(e.EngineLoad);
            timer += 0.12f - load * 0.08f;
            if (timer < -0.2f) timer = 0f;
            Vector3 at = stack.position + stack.up * lift;
            Vector3 carry = rb != null && !rb.isKinematic ? rb.GetPointVelocity(at) * 0.6f : Vector3.zero;
            float k = Mathf.Sqrt(size);
            float grey = 0.12f + (1f - load) * 0.35f;
            float s = (0.25f + load * 0.5f) * k;
            var ep = new ParticleSystem.EmitParams
            {
                position = at + Random.insideUnitSphere * 0.03f * k,
                velocity = carry + Vector3.up * (1.5f + Random.value) * k + new Vector3(Random.value - 0.5f, 0f, Random.value - 0.5f) * 0.3f * k + new Vector3(0.4f, 0f, 0f),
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
