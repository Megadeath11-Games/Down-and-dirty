using System.Collections.Generic;
using FPSBase.Core;
using UnityEngine;

namespace FPSBase.World
{
    /// <summary>
    /// (Dec 10 2026) A thrown sticky charge: six sticks of explosive taped in a bundle on a tacky pad, a detonator on top with a blinking
    /// light and an aerial, two wires into a blasting cap. It flies as thrown, sticks to whatever it hits (a rock face, the ground, a
    /// machine, a rock) and rides along with it, beeps and blinks faster and faster for <see cref="Fuse"/> seconds, then goes off
    /// (<see cref="Blast"/>). On a friend's game a copy flies the same way, is put where it stuck, and goes off when we say it did.
    /// </summary>
    public class StickyCharge : MonoBehaviour
    {
        /// <summary>Seconds from sticking to going off; the most from the throw if it never sticks anywhere.</summary>
        public static float Fuse = 4f, MaxFlight = 8f;
        static readonly List<StickyCharge> all = new();
        public static IReadOnlyList<StickyCharge> All => all;

        public int Id { get; private set; }
        /// <summary>Our game threw it (it goes off here and tells the others).</summary>
        public bool Ours { get; private set; }
        public bool Stuck { get; private set; }
        public Vector3 StuckNormal { get; private set; } = Vector3.up;
        /// <summary>(tests) what it stuck to.</summary>
        public string StuckTo { get; private set; } = "";
        public float Age { get; private set; }
        float stuckAt = -1f, nextBeep;
        bool ledOn;
        Rigidbody rb;
        Collider col;
        Renderer led;
        AudioSource beep;
        static AudioClip beepClip;
        static Material ledOnMat, ledOffMat;

        /// <summary>Hooked up by NetSession: thrown (id, from, velocity), stuck (id, where, facing, machine id or 0, its local pose), went off (id, where, facing).</summary>
        public static System.Action<int, Vector3, Vector3> NetThrown;
        public static System.Action<int, Vector3, Quaternion, Vector3, int, Vector3, Quaternion> NetStuck;
        public static System.Action<int, Vector3, Vector3> NetBlast;

        static System.Random idRng;

        void OnEnable() => all.Add(this);
        void OnDisable() => all.Remove(this);

        /// <summary>Throw one from `from` at `velocity` (`ignore`: the thrower, not hit on the way out).</summary>
        public static StickyCharge Throw(Vector3 from, Vector3 velocity, Collider ignore)
        {
            idRng ??= new System.Random(System.Environment.TickCount ^ 0x5bd1e995);
            var c = Make(idRng.Next(1, int.MaxValue), from, velocity, true, ignore);
            NetThrown?.Invoke(c.Id, from, velocity);
            return c;
        }

        static StickyCharge Make(int id, Vector3 from, Vector3 velocity, bool ours, Collider ignore)
        {
            var go = new GameObject("Sticky charge");
            go.transform.position = from;
            go.transform.rotation = velocity.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(velocity) * Quaternion.Euler(-70f, 0f, 0f) : Quaternion.identity;
            var c = go.AddComponent<StickyCharge>();
            c.Id = id; c.Ours = ours;
            c.led = BuildModel(go.transform);
            var bc = go.AddComponent<BoxCollider>();
            bc.center = new Vector3(0f, 0.045f, 0f); bc.size = new Vector3(0.21f, 0.11f, 0.13f);
            c.col = bc;
            c.rb = go.AddComponent<Rigidbody>();
            c.rb.mass = 1.8f;
            c.rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            c.rb.interpolation = RigidbodyInterpolation.Interpolate;
            c.rb.linearVelocity = velocity;
            c.rb.angularVelocity = new Vector3(Random.Range(-6f, 6f), Random.Range(-3f, 3f), Random.Range(-6f, 6f));
            if (ignore != null) Physics.IgnoreCollision(bc, ignore);
            c.nextBeep = 0.3f;
            return c;
        }

        void OnCollisionEnter(Collision hit)
        {
            if (Stuck || hit.contactCount == 0) return;
            if (!Ours) return; // (a friend's copy waits to be told where it stuck)
            var cp = hit.GetContact(0);
            Vector3 n = cp.normal;
            // (the contact's normal points from what it hit to us)
            if (Vector3.Dot(n, transform.position - cp.point) < 0f) n = -n;
            StickTo(cp.point, n, hit.collider);
        }

        void StickTo(Vector3 point, Vector3 normal, Collider onto)
        {
            Stuck = true; stuckAt = Age;
            StuckNormal = normal.sqrMagnitude > 1e-4f ? normal.normalized : Vector3.up;
            rb.isKinematic = true; rb.interpolation = RigidbodyInterpolation.None;
            col.enabled = false;
            // pad flat on the surface, the bundle turned the way it was flying
            Vector3 fwd = Vector3.ProjectOnPlane(transform.forward, StuckNormal);
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.ProjectOnPlane(Vector3.forward, StuckNormal);
            transform.SetPositionAndRotation(point + StuckNormal * 0.005f, Quaternion.LookRotation(fwd.normalized, StuckNormal));
            var body = onto != null ? onto.attachedRigidbody : null;
            int machine = 0;
            if (body != null)
            {
                transform.SetParent(body.transform, true);
                var v = body.GetComponentInParent<FPSBase.Vehicles.VehicleBase>();
                if (v != null) machine = v.NetId;
            }
            StuckTo = onto == null ? "nothing" : FPSBase.Mining.DigSite.IsSiteCollider(onto) || onto is TerrainCollider || body == null && onto.gameObject.isStatic ? "ground" : body != null && body.GetComponentInParent<FPSBase.Vehicles.VehicleBase>() != null ? "machine"
                : body != null && body.GetComponent<FPSBase.Mining.Boulder>() != null ? "rock" : onto.name;
            if (Ours) NetStuck?.Invoke(Id, transform.position, transform.rotation, StuckNormal, machine,
                transform.parent != null ? transform.localPosition : Vector3.zero, transform.parent != null ? transform.localRotation : Quaternion.identity);
            Sfx.Knock(point, 3f, 0.15f);
        }

        void Update()
        {
            Age += Time.deltaTime;
            float left = Stuck ? Fuse - (Age - stuckAt) : MaxFlight - Age;
            // the beeps and the light: slow at first, quicker and quicker
            float gap = Stuck ? Mathf.Lerp(0.09f, 0.6f, Mathf.Clamp01(left / Fuse)) : 0.6f;
            nextBeep -= Time.deltaTime;
            if (nextBeep <= 0f) { nextBeep = gap; Blink(true); Beep(left); }
            else if (ledOn && nextBeep < gap - 0.05f) Blink(false);
            // fell off the world
            if (transform.position.y < -200f) { Destroy(gameObject); return; }
            if (left <= 0f)
            {
                if (Ours) GoOff();
                else if (left < -6f) Destroy(gameObject); // (a friend's that never went off: we never heard)
            }
        }

        void Blink(bool on)
        {
            ledOn = on;
            if (led != null) led.sharedMaterial = on ? LedOn() : LedOff();
        }

        void Beep(float left)
        {
            if (Application.isBatchMode) return;
            if (beep == null)
            {
                beep = gameObject.AddComponent<AudioSource>();
                beep.spatialBlend = 1f; beep.minDistance = 2f; beep.maxDistance = 40f; beep.dopplerLevel = 0f; beep.playOnAwake = false;
            }
            beep.pitch = left < 1.2f ? 1.25f : 1f;
            beep.PlayOneShot(BeepClip(), 0.5f * GameSettings.EffectsVolume);
        }

        /// <summary>It goes off now (ours: breaks the ground, tells the others).</summary>
        public void GoOff()
        {
            Vector3 at = transform.position, n = Stuck ? transform.up : Vector3.up;
            if (Ours) NetBlast?.Invoke(Id, at, n);
            Destroy(gameObject);
            Blast.Go(at, n, Ours);
        }

        // ------------------------------------------------------------------ a friend's

        /// <summary>A friend threw one: a copy flies the same way here.</summary>
        public static void NetThrow(int id, Vector3 from, Vector3 velocity)
        {
            foreach (var c in all) if (c != null && c.Id == id) return;
            Make(id, from, velocity, false, null);
        }

        /// <summary>A friend's stuck: put it there (on the machine, if it's on one).</summary>
        public static void NetStick(int id, Vector3 p, Quaternion q, Vector3 n, Transform machine, Vector3 lp, Quaternion lq)
        {
            StickyCharge c = null;
            foreach (var o in all) if (o != null && o.Id == id) { c = o; break; }
            if (c == null) { c = Make(id, p, Vector3.zero, false, null); }
            c.Stuck = true; c.stuckAt = c.Age; c.StuckNormal = n;
            c.rb.isKinematic = true; c.rb.interpolation = RigidbodyInterpolation.None; c.col.enabled = false;
            if (machine != null) { c.transform.SetParent(machine, false); c.transform.SetLocalPositionAndRotation(lp, lq); }
            else c.transform.SetPositionAndRotation(p, q);
            c.StuckTo = machine != null ? "machine" : "where they said";
        }

        /// <summary>A friend's went off: the flash, the bang, the shove here (the ground and the rocks come from their game).</summary>
        public static void NetGoOff(int id, Vector3 at, Vector3 n)
        {
            foreach (var o in new List<StickyCharge>(all)) if (o != null && o.Id == id) Destroy(o.gameObject);
            Blast.Go(at, n, false);
        }

        /// <summary>Every charge gone (a load, leaving a game).</summary>
        public static void ClearAll()
        {
            foreach (var c in new List<StickyCharge>(all)) if (c != null) Destroy(c.gameObject);
            all.Clear();
        }

        // ------------------------------------------------------------------ the model

        static readonly Dictionary<int, Material> mats = new();
        static Material Mat(Color c, float smooth = 0.3f, float metal = 0f)
        {
            int key = (Mathf.RoundToInt(c.r * 255) << 16) ^ (Mathf.RoundToInt(c.g * 255) << 8) ^ Mathf.RoundToInt(c.b * 255) ^ (Mathf.RoundToInt(smooth * 100) << 24) ^ (Mathf.RoundToInt(metal * 7) << 28);
            if (mats.TryGetValue(key, out var m) && m != null) return m;
            m = new Material(Shader.Find("HDRP/Lit")) { name = "Charge part" };
            m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", metal);
            mats[key] = m;
            return m;
        }
        static Material Unlit(Color c, string name)
        {
            var m = new Material(Shader.Find("HDRP/Unlit")) { name = name };
            m.SetColor("_UnlitColor", c);
            return m;
        }
        static Material LedOn() => ledOnMat != null ? ledOnMat : ledOnMat = Unlit(new Color(1f, 0.08f, 0.04f) * 2.2f, "Charge light (on)");
        static Material LedOff() => ledOffMat != null ? ledOffMat : ledOffMat = Unlit(new Color(0.22f, 0.02f, 0.02f), "Charge light (off)");

        static Transform Part(PrimitiveType t, Transform parent, Vector3 pos, Vector3 scale, Material m, Quaternion? rot = null)
        {
            var go = GameObject.CreatePrimitive(t);
            Object.Destroy(go.GetComponent<Collider>());
            go.name = t.ToString();
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos; go.transform.localScale = scale;
            if (rot.HasValue) go.transform.localRotation = rot.Value;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go.transform;
        }

        /// <summary>
        /// The charge, built under `parent` (its pad at the parent's origin, the bundle up along +y, the sticks along x). Returns the
        /// detonator's light (to blink).
        /// </summary>
        public static Renderer BuildModel(Transform parent)
        {
            var root = new GameObject("Charge model").transform;
            root.SetParent(parent, false);
            var paper = Mat(new Color(0.66f, 0.13f, 0.08f), 0.25f);
            var paperEnd = Mat(new Color(0.83f, 0.75f, 0.58f), 0.15f);
            var tape = Mat(new Color(0.55f, 0.56f, 0.58f), 0.55f, 0.2f);
            var pad = Mat(new Color(0.42f, 0.35f, 0.16f), 0.85f);      // tacky putty, wet-looking
            var black = Mat(new Color(0.07f, 0.07f, 0.075f), 0.4f);
            var steel = Mat(new Color(0.72f, 0.72f, 0.74f), 0.7f, 0.9f);
            var redW = Mat(new Color(0.75f, 0.08f, 0.05f), 0.45f);
            var yelW = Mat(new Color(0.9f, 0.75f, 0.1f), 0.45f);
            var label = Mat(new Color(0.95f, 0.62f, 0.05f), 0.3f);

            // the sticky pad: a slab of putty with its edges squeezed out a little
            Part(PrimitiveType.Cube, root, new Vector3(0f, 0.008f, 0f), new Vector3(0.2f, 0.016f, 0.12f), pad);
            Part(PrimitiveType.Sphere, root, new Vector3(0.09f, 0.006f, 0.045f), new Vector3(0.035f, 0.012f, 0.03f), pad);
            Part(PrimitiveType.Sphere, root, new Vector3(-0.085f, 0.006f, -0.05f), new Vector3(0.04f, 0.012f, 0.028f), pad);
            Part(PrimitiveType.Sphere, root, new Vector3(-0.07f, 0.006f, 0.055f), new Vector3(0.03f, 0.01f, 0.025f), pad);

            // six sticks, two layers of three, lying along x
            const float sr = 0.0165f, len = 0.19f;
            var side = Quaternion.Euler(0f, 0f, 90f);
            for (int layer = 0; layer < 2; layer++)
                for (int i = 0; i < 3; i++)
                {
                    float z = (i - 1) * (sr * 2.05f) + (layer == 1 ? sr * 0.0f : 0f);
                    float y = 0.016f + sr + layer * sr * 1.8f;
                    if (layer == 1 && i == 1) continue; // (five sticks and the detonator sat in the gap on top)
                    Part(PrimitiveType.Cylinder, root, new Vector3(0f, y, z), new Vector3(sr * 2f, len * 0.5f, sr * 2f), paper, side);
                    // the paper's folded ends
                    Part(PrimitiveType.Cylinder, root, new Vector3(len * 0.5f, y, z), new Vector3(sr * 1.7f, 0.002f, sr * 1.7f), paperEnd, side);
                    Part(PrimitiveType.Cylinder, root, new Vector3(-len * 0.5f, y, z), new Vector3(sr * 1.7f, 0.002f, sr * 1.7f), paperEnd, side);
                }
            // a warning label round the middle stick of the bottom layer
            Part(PrimitiveType.Cylinder, root, new Vector3(-0.045f, 0.016f + sr, 0f), new Vector3(sr * 2.06f, 0.016f, sr * 2.06f), label, side);

            // two bands of tape round the bundle
            float topY = 0.016f + sr * 2f + sr * 1.8f;
            foreach (float bx in new[] { -0.05f, 0.05f })
            {
                Part(PrimitiveType.Cube, root, new Vector3(bx, topY + 0.001f, 0f), new Vector3(0.026f, 0.003f, sr * 6.4f), tape);      // over the top
                Part(PrimitiveType.Cube, root, new Vector3(bx, (0.016f + topY) * 0.5f, sr * 3.2f), new Vector3(0.026f, topY - 0.016f, 0.003f), tape);  // sides
                Part(PrimitiveType.Cube, root, new Vector3(bx, (0.016f + topY) * 0.5f, -sr * 3.2f), new Vector3(0.026f, topY - 0.016f, 0.003f), tape);
            }

            // the detonator: a black box sat in the gap on top, a switch, an aerial, the light
            float dy = 0.016f + sr * 2f + sr * 0.8f;
            var det = Part(PrimitiveType.Cube, root, new Vector3(0.0f, dy + 0.012f, 0f), new Vector3(0.07f, 0.034f, 0.042f), black);
            Part(PrimitiveType.Cube, root, new Vector3(0.0f, dy + 0.03f, 0f), new Vector3(0.05f, 0.003f, 0.03f), Mat(new Color(0.15f, 0.16f, 0.17f), 0.6f)); // face plate
            Part(PrimitiveType.Cylinder, root, new Vector3(-0.022f, dy + 0.034f, 0.008f), new Vector3(0.006f, 0.008f, 0.006f), steel); // toggle switch
            Part(PrimitiveType.Cube, root, new Vector3(-0.022f, dy + 0.031f, 0.008f), new Vector3(0.014f, 0.003f, 0.01f), steel);
            Part(PrimitiveType.Cylinder, root, new Vector3(0.028f, dy + 0.075f, -0.014f), new Vector3(0.003f, 0.045f, 0.003f), black, Quaternion.Euler(-12f, 0f, 8f)); // aerial
            Part(PrimitiveType.Sphere, root, new Vector3(0.036f, dy + 0.118f, -0.023f), Vector3.one * 0.006f, black);
            var ledT = Part(PrimitiveType.Sphere, root, new Vector3(0.016f, dy + 0.031f, -0.007f), new Vector3(0.011f, 0.007f, 0.011f), LedOff());
            Part(PrimitiveType.Cylinder, root, new Vector3(0.016f, dy + 0.0295f, -0.007f), new Vector3(0.016f, 0.0015f, 0.016f), steel); // the light's bezel

            // the blasting cap in the end of a stick, and its two wires from the detonator
            float capY = 0.016f + sr, capZ = sr * 2.05f;
            Part(PrimitiveType.Cylinder, root, new Vector3(len * 0.5f + 0.012f, capY, capZ), new Vector3(0.008f, 0.014f, 0.008f), steel, side);
            Vector3 a = new Vector3(0.035f, dy + 0.012f, 0.012f), b = new Vector3(len * 0.5f + 0.026f, capY, capZ);
            Wire(root, a, Vector3.Lerp(a, b, 0.5f) + new Vector3(0.02f, 0.02f, 0.01f), b, redW);
            Wire(root, a + new Vector3(0f, -0.006f, 0.006f), Vector3.Lerp(a, b, 0.5f) + new Vector3(0.026f, 0.01f, 0.018f), b + new Vector3(0f, 0.002f, -0.003f), yelW);
            return ledT.GetComponent<Renderer>();
        }

        /// <summary>A wire bent once: two thin cylinders, from `a` by `mid` to `b`.</summary>
        static void Wire(Transform root, Vector3 a, Vector3 mid, Vector3 b, Material m)
        {
            Seg(root, a, mid, m); Seg(root, mid, b, m);
        }
        static void Seg(Transform root, Vector3 a, Vector3 b, Material m)
        {
            Vector3 d = b - a;
            Part(PrimitiveType.Cylinder, root, (a + b) * 0.5f, new Vector3(0.0035f, d.magnitude * 0.5f, 0.0035f), m, Quaternion.FromToRotation(Vector3.up, d.normalized));
        }

        static AudioClip BeepClip()
        {
            if (beepClip != null) return beepClip;
            const int rate = 44100; int n = (int)(rate * 0.07f);
            var d = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float env = Mathf.Clamp01(t / 0.004f) * Mathf.Clamp01((0.07f - t) / 0.01f);
                d[i] = (Mathf.Sign(Mathf.Sin(2f * Mathf.PI * 2700f * t)) * 0.25f + Mathf.Sin(2f * Mathf.PI * 2700f * t) * 0.35f) * env;
            }
            beepClip = AudioClip.Create("Charge beep", n, 1, rate, false);
            beepClip.SetData(d, 0);
            return beepClip;
        }
    }
}
