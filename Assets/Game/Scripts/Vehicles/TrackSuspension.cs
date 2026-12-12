using System.Collections.Generic;
using FPSBase.Mining;
using UnityEngine;

namespace FPSBase.Vehicles
{
    /// <summary>
    /// Sprung ground contacts for heavy machines. Instead of a flat box sliding on the ground (which snags on every
    /// ledge, cut edge and heap), the body collider is lifted by `clearance` and the machine rides on stiff springs
    /// along each track. The end contacts sit a little higher, like the raised idlers on a real track, so the machine
    /// ramps up and over steps and mounds instead of hitting them. Also adds extra gravity so the machines feel heavy.
    /// </summary>
    [System.Serializable]
    public class TrackSuspension
    {
        [Tooltip("Fraction of the body box height the collider bottom is raised (capped by maxClearance).")]
        public float clearanceFraction = 0.32f;
        public float maxClearance = 0.6f;
        [Tooltip("How far the springs sag under the machine's weight (m). Small = stiff, heavy feel.")]
        public float sag = 0.035f;
        public float dampingRatio = 0.8f;
        [Tooltip("Extra gravity on heavy machines so they settle hard and don't bounce or float.")]
        public float gravityScale = 1.7f;
        [Tooltip("Track / brake grip against sliding downhill (friction coefficient: 0.9 holds on slopes up to ~42 degrees).")]
        public float holdFriction = 0.9f;
        [Tooltip("(set when the machine is built, see HullFit) the top of the body box once its feet are worked out: it stood as high as the cab roof; 0 = as it is")]
        public float trimTop = 0f;
        /// <summary>0 (light, 1-5 t: twitchy and tippy) .. 1 (50 t and up: soft, heavily damped, smooth over a rough cut). Set from the mass.</summary>
        public float Heft { get; private set; }
        /// <summary>Moves a contact (machine space) where it really is: an articulated loader's front ones swing with its front frame.</summary>
        [System.NonSerialized] public System.Func<Vector3, Vector3> map;
        /// <summary>Colliders the contacts don't stand on (a semi's own trailer and its load).</summary>
        [System.NonSerialized] public System.Func<Collider, bool> ignore;

        public int Touching { get; private set; }
        public int Contacts => beams != null ? wheelCount : pts?.Length ?? 0;
        public Vector3 GroundNormal { get; private set; } = Vector3.up;
        public float Clearance { get; private set; }

        Vector3[] pts;
        /// <summary>Where the tracks bear, in the body's frame: the middle, and how far out to the side (x) and along (y) they go.</summary>
        public Vector3 FootCenter { get; private set; }
        public Vector2 FootHalf { get; private set; }
        float[] lift, reachOf, smoothDist;
        Rigidbody rb;
        Transform t;
        bool ignorePiles;
        static readonly RaycastHit[] hits = new RaycastHit[16];

        public void Setup(Rigidbody body, BoxCollider box, bool ignoreDirtPiles)
        {
            rb = body; t = body.transform; ignorePiles = ignoreDirtPiles;
            Heft = Mathf.InverseLerp(5000f, 50000f, body.mass);
            // heavy machines: their inertia irons out the ground, so they don't buck over every facet of a cut
            body.angularDamping = Mathf.Max(body.angularDamping, Mathf.Lerp(0.05f, 9f, Heft));
            if (box == null) return;
            Vector3 c = box.center, s = box.size;
            float bottom = c.y - s.y * 0.5f, top = c.y + s.y * 0.5f;
            Clearance = Mathf.Min(maxClearance, s.y * clearanceFraction);

            var p = new List<Vector3>(); var l = new List<float>();
            float hx = s.x * 0.4f, hz = s.z * 0.5f;
            float[] zs = { -1.12f, -0.62f, -0.22f, 0.22f, 0.62f, 1.12f };
            foreach (float side in new[] { -1f, 1f })
                foreach (float z in zs)
                {
                    p.Add(new Vector3(c.x + side * hx, bottom, c.z + z * hz));
                    // the end ones are the idlers: raised, so they only bear when the ground ahead is higher
                    l.Add(Mathf.Abs(z) > 1f ? Clearance * 0.45f : 0f);
                }
            pts = p.ToArray(); lift = l.ToArray();
            FootCenter = new Vector3(c.x, bottom, c.z); FootHalf = new Vector2(hx, hz * 0.8f);
            smoothDist = new float[pts.Length];
            for (int i = 0; i < smoothDist.Length; i++) smoothDist[i] = -1f;
            // idlers look much higher, so a steep pile or bank face ahead is climbed instead of rammed
            float idlerReach = Mathf.Max(Clearance + 0.3f, (top - bottom) * 0.75f);
            reachOf = new float[pts.Length];
            for (int i = 0; i < pts.Length; i++) reachOf[i] = lift[i] > 0f ? idlerReach : Clearance + 0.3f;

            // lift the body collider off the ground, and cut back its lower front and rear corners (a second,
            // shorter box) so the idlers reach a bank or pile face before the hull does and ramp the machine up it
            float nb = Mathf.Min(bottom + Clearance, top - 0.2f);
            // (stepped like a ramp: the lower the slice, the shorter it is)
            float h = top - nb, m1 = nb + h * 0.3f, m2 = nb + h * 0.6f;
            box.center = new Vector3(c.x, (top + m2) * 0.5f, c.z);
            box.size = new Vector3(s.x, top - m2, s.z);
            Slice(box, c, s, m1, m2, 0.88f);
            Slice(box, c, s, nb, m1, 0.72f);
            // (Dec 2026, "not accurate to the visable model") the top block cut down to a thin slab: boxes fitted to the model stand
            // above it instead (the hood, the cab), not one block as high as the roof over the whole machine
            if (trimTop > m2 + 0.05f && trimTop < top - 0.05f && TrimOn)
            {
                box.center = new Vector3(c.x, (m2 + trimTop) * 0.5f, c.z);
                box.size = new Vector3(s.x, trimTop - m2, s.z);
            }
        }

        /// <summary>(tests) false: the body box keeps its full height.</summary>
        public static bool TrimOn = true;

        /// <summary>Where the full-length top block of a body box of this size starts (its cut lower corners stand below it).</summary>
        public float MainBottom(Vector3 c, Vector3 s)
        {
            float bottom = c.y - s.y * 0.5f, top = c.y + s.y * 0.5f;
            float cl = Mathf.Min(maxClearance, s.y * clearanceFraction);
            float nb = Mathf.Min(bottom + cl, top - 0.2f);
            return nb + (top - nb) * 0.6f;
        }

        static void Slice(BoxCollider box, Vector3 c, Vector3 s, float y0, float y1, float lengthFraction)
        {
            var b = box.gameObject.AddComponent<BoxCollider>();
            b.sharedMaterial = box.sharedMaterial;
            b.center = new Vector3(c.x, (y0 + y1) * 0.5f, c.z);
            b.size = new Vector3(s.x, y1 - y0, s.z * lengthFraction);
        }

        // ------------------------------------------------------------------ wheels on rocking beams

        /// <summary>A set of wheels on one beam that rocks on a centre pin (a grader's front axle, a tandem).</summary>
        class Beam { public Transform[] wheels; public Vector3[] rest; public float[] x; public float stop; }
        Beam[] beams;
        int wheelCount;
        float wheelR;
        /// <summary>How far each beam rocks either way (deg).</summary>
        public float beamSwing = 15f;
        /// <summary>The last step: how far each beam is rocked (m, end to end difference of its wheels) and how hard it's loaded (N).</summary>
        public float[] BeamTilt { get; private set; }
        public float[] BeamForce { get; private set; }

        /// <summary>
        /// Stand on real wheels instead of springs spread along the body: each group of wheels is on a beam that
        /// rocks on a pin at its middle (a grader's front axle on its centre pin, each rear tandem on its drive case).
        /// A bump under one wheel tips its beam, and the frame only feels half of it, at the pin: the machine rests
        /// on three points (the front pin, the two tandem pins) and keeps level over rough ground.
        /// </summary>
        public void UseWheels(float radius, params Transform[][] groups)
        {
            wheelR = Mathf.Max(0.1f, radius);
            var list = new List<Beam>();
            wheelCount = 0;
            foreach (var g in groups)
            {
                var ws = new List<Transform>();
                if (g != null) foreach (var w in g) if (w != null) ws.Add(w);
                if (ws.Count == 0) continue;
                Vector3 c = Vector3.zero;
                foreach (var w in ws) c += t.InverseTransformPoint(w.position);
                c /= ws.Count;
                float span = 0f;
                foreach (var w in ws) span = Mathf.Max(span, (t.InverseTransformPoint(w.position) - c).magnitude);
                var rest = new Vector3[ws.Count];
                for (int i = 0; i < rest.Length; i++) rest[i] = ws[i].localPosition;
                list.Add(new Beam { wheels = ws.ToArray(), rest = rest, x = new float[ws.Count], stop = span * Mathf.Sin(beamSwing * Mathf.Deg2Rad) * 2f });
                wheelCount += ws.Count;
            }
            beams = list.Count > 0 ? list.ToArray() : null;
            BeamTilt = new float[list.Count]; BeamForce = new float[list.Count];
        }

        /// <summary>How far the ground pushes into the tyre at `hub` (m; below 0 = clear of it), felt across its tread.</summary>
        float TyreIn(Vector3 hub, Vector3 up, Vector3 fwd, float sagEff, out Vector3 normal)
        {
            const float above = 0.45f;
            float best = float.NegativeInfinity; normal = Vector3.up;
            for (int j = -1; j <= 1; j++)
            {
                float dx = j * 0.6f * wheelR;
                float under = Mathf.Sqrt(wheelR * wheelR - dx * dx); // (the tyre's round: a step ahead is met higher up)
                if (!Cast(hub + fwd * dx + up * above, -up, above + under + 0.6f, out RaycastHit hit)) continue;
                float x = above + under + sagEff - hit.distance;
                if (x > best) { best = x; normal = hit.normal; }
            }
            return best;
        }

        void StepWheels(float m, float g, ref Vector3 nsum)
        {
            int n = beams.Length;
            float sagEff = sag * (1f + Heft * 1.4f);
            float k = m * g / (n * sagEff);
            float cDamp = 2f * Mathf.Min(1.2f, dampingRatio + Heft * 0.35f) * Mathf.Sqrt(k * m / n);
            Vector3 up = t.up, fwd = t.forward;
            for (int b = 0; b < n; b++)
            {
                var beam = beams[b];
                Vector3 pin = Vector3.zero; float sum = 0f, hi = float.NegativeInfinity, lo = float.PositiveInfinity;
                int wn = beam.wheels.Length, down = 0;
                Vector3 nb = Vector3.zero;
                for (int i = 0; i < wn; i++)
                {
                    var w = beam.wheels[i];
                    Vector3 hub = w.parent != null ? w.parent.TransformPoint(beam.rest[i]) : beam.rest[i]; // (where it sits with the beam level)
                    pin += hub;
                    float x = TyreIn(hub, up, fwd, sagEff, out Vector3 nrm);
                    if (float.IsNegativeInfinity(x)) x = -(wheelR + 0.6f);
                    beam.x[i] = x;
                    sum += x; hi = Mathf.Max(hi, x); lo = Mathf.Min(lo, x);
                    if (x > 0f) { down++; nb += nrm; }
                }
                pin /= wn;
                // the beam rocks until its wheels share the load, as far as its stops let it
                float X = Mathf.Max(sum / wn, hi - beam.stop * 0.5f);
                BeamTilt[b] = hi - lo; BeamForce[b] = 0f;
                // and the wheels are seen to rock with it: up over the bump, down into the dip
                for (int i = 0; i < wn; i++)
                {
                    var w = beam.wheels[i];
                    float d = Mathf.Clamp(beam.x[i] - X, -beam.stop * 0.5f, beam.stop * 0.5f);
                    w.localPosition = beam.rest[i] + (w.parent != null ? w.parent.InverseTransformVector(up * d) : up * d);
                }
                if (X <= 0f) continue;
                float v = Vector3.Dot(rb.GetPointVelocity(pin), up);
                float f = Mathf.Clamp(k * X - cDamp * v, 0f, m * g * 1.5f);
                rb.AddForceAtPosition(up * f, pin, ForceMode.Force);
                BeamForce[b] = f;
                Touching += Mathf.Max(1, down);
                nsum += down > 0 ? nb : up;
            }
        }

        Vector3 lastSet; bool hasLast;
        /// <summary>
        /// Tracks grip: the velocity along the ground becomes `along` (blended by Grip), the part across the ground
        /// is kept. The tracks also take back the little the springs and gravity added since the last step (it
        /// added up to a slow sideways creep down every slope); a real shove from a collision is left alone.
        /// </summary>
        public Vector3 TrackVelocity(Vector3 v, Vector3 along, Vector3 n, float grip)
        {
            Vector3 vPlane = Vector3.ProjectOnPlane(v, n);
            Vector3 drift = hasLast ? Vector3.ProjectOnPlane(v - lastSet, n) : Vector3.zero;
            if (drift.magnitude > 0.15f) drift = Vector3.zero;
            Vector3 set = Vector3.Lerp(vPlane, along - drift, grip);
            lastSet = set; hasLast = true;
            return set + n * Vector3.Dot(v, n);
        }
        /// <summary>The velocity really given the body this step (when something limited what TrackVelocity asked for).</summary>
        public void Commit(Vector3 v, Vector3 n) { lastSet = Vector3.ProjectOnPlane(v, n); hasLast = true; }
        /// <summary>The ground's grip, from the last drive step (caps how steep a slope it's held on).</summary>
        public float HoldMu = 0.9f;
        /// <summary>The force holding it on the slope this step (N): taken out of what the tracks have left to drive with.</summary>
        public float HoldForce { get; private set; }
        /// <summary>A collider the contacts are standing on (for the ground's grip), null if not known.</summary>
        public Collider LastGround { get; private set; }

        /// <summary>Off the ground (or not driving the body): forget the last step.</summary>
        public void ResetTrack() => hasLast = false;

        /// <summary>How much of the drive the tracks get (0..1): full with a third of the contacts down, some even when high-centred.</summary>
        public float Grip => Contacts == 0 ? 1f : Touching == 0 ? 0f : Mathf.Clamp(Touching / (Contacts * 0.34f), 0.45f, 1f);

        /// <summary>Run every FixedUpdate on a non-kinematic body.</summary>
        public void Step()
        {
            if (rb == null || pts == null || rb.isKinematic) { Touching = 0; return; }
            rb.AddForce(Physics.gravity * (gravityScale - 1f), ForceMode.Acceleration);
            float m = rb.mass, g = -Physics.gravity.y * gravityScale;
            if (beams != null)
            {
                Touching = 0;
                Vector3 ns = Vector3.zero;
                StepWheels(m, g, ref ns);
                Vector3 nw = Touching > 0 ? ns.normalized : Vector3.up;
                GroundNormal = Touching > 0 && Heft > 0.01f ? Vector3.Slerp(GroundNormal, nw, 1f - Mathf.Exp(-Time.fixedDeltaTime / (Heft * 0.12f))) : nw;
                Hold();
                return;
            }
            int bearing = pts.Length - 4; // the four idler contacts normally carry nothing
            // heavier = a longer, slower, better damped ride (a 66 t dozer wallows, a 1 t loader chatters)
            float sagEff = sag * (1f + Heft * 1.4f);
            float k = m * g / (bearing * sagEff);
            float cDamp = 2f * Mathf.Min(1.2f, dampingRatio + Heft * 0.35f) * Mathf.Sqrt(k * m / bearing);
            // and the ground under each contact is felt through a long track frame: smooth it over a few frames
            float follow = Heft > 0.01f ? 1f - Mathf.Exp(-Time.fixedDeltaTime / (Heft * 0.07f)) : 1f;
            Vector3 up = t.up;
            Touching = 0;
            Vector3 nsum = Vector3.zero;
            for (int i = 0; i < pts.Length; i++)
            {
                Vector3 p = t.TransformPoint(map != null ? map(pts[i]) : pts[i]);
                float reach = reachOf[i];
                if (!Cast(p + up * reach, -up, reach + 0.6f, out RaycastHit hit)) { smoothDist[i] = -1f; continue; }
                float dist = hit.distance;
                // smooth only small changes (facets, cut chatter); a real step is felt straight away
                if (smoothDist[i] >= 0f && Mathf.Abs(dist - smoothDist[i]) < 0.12f) dist = smoothDist[i] = Mathf.Lerp(smoothDist[i], dist, follow);
                else smoothDist[i] = dist;
                float x = reach + sagEff - lift[i] - dist;
                if (x <= 0f) continue;
                float v = Vector3.Dot(rb.GetPointVelocity(p), up);
                float f = Mathf.Clamp(k * x - cDamp * v, 0f, m * g * 1.5f);
                rb.AddForceAtPosition(up * f, p, ForceMode.Force);
                Touching++;
                nsum += hit.normal;
            }
            Vector3 nNew = Touching > 0 ? nsum.normalized : Vector3.up;
            GroundNormal = Touching > 0 && Heft > 0.01f ? Vector3.Slerp(GroundNormal, nNew, 1f - Mathf.Exp(-Time.fixedDeltaTime / (Heft * 0.12f))) : nNew;
            Hold();
        }

        /// <summary>
        /// Tracks (and parked brakes) grip: cancel the part of gravity along the ground, as static friction would, up
        /// to `holdFriction`. Without it the machines creep down every slope, parked or with someone in the seat.
        /// </summary>
        void Hold()
        {
            HoldForce = 0f;
            if (Touching == 0 || holdFriction <= 0f) return;
            Vector3 g = Physics.gravity * gravityScale;
            Vector3 n = GroundNormal;
            Vector3 along = Vector3.ProjectOnPlane(g, n);
            float a = along.magnitude;
            if (a < 1e-3f) return;
            // (with real pull, holding it on the slope is the tracks' grip too: no more than the ground gives)
            float hf = RealPull.On ? Mathf.Min(holdFriction, HoldMu) : holdFriction;
            // (Dec 11 2026) as hard as the weight on the tracks grips, as the pull does: by how many rollers touched, it halved as the nose
            // came up over a heap and a stalled dozer rolled back down
            float hold = Mathf.Min(1f, hf * Mathf.Abs(Vector3.Dot(g, n)) / a) * (RealPull.NoRollBack ? Mathf.Lerp(0.75f, 1f, Mathf.Clamp01(Grip)) : Grip);
            rb.AddForce(-along * hold, ForceMode.Acceleration);
            HoldForce = hold * a * rb.mass;
        }

        bool Cast(Vector3 origin, Vector3 dir, float len, out RaycastHit best)
        {
            best = default;
            int n = Physics.RaycastNonAlloc(origin, dir, hits, len, ~0, QueryTriggerInteraction.Ignore);
            float bd = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                var h = hits[i];
                if (h.collider.attachedRigidbody == rb) continue;
                // (Dec 2026, the new wheel loader reared up 70 degrees as its bucket curled) the plates that carry rocks in a bucket are a
                // body of their own (Mining/RockShell.cs), so they weren't the machine's own steel here: curled back over the front
                // wheels they were "ground" to stand on, the springs lifted the machine onto its own bucket, and the bucket went up with it
                if (h.collider.gameObject.layer == RockShell.ShellLayer) continue;
                if (ignorePiles && h.collider.TryGetComponent<DirtPile>(out _)) continue;
                if (ignore != null && ignore(h.collider)) continue;
                if (h.distance < bd) { bd = h.distance; best = h; }
            }
            if (bd < float.MaxValue) LastGround = best.collider;
            return bd < float.MaxValue;
        }

        /// <summary>Contact points in world space (for trampling grass).</summary>
        public IEnumerable<Vector3> WorldContacts()
        {
            if (beams != null)
            {
                foreach (var b in beams) foreach (var w in b.wheels) if (w != null) yield return w.position - t.up * wheelR;
                yield break;
            }
            if (pts == null) yield break;
            for (int i = 0; i < pts.Length; i++) if (lift[i] == 0f) yield return t.TransformPoint(map != null ? map(pts[i]) : pts[i]);
        }
    }

    /// <summary>
    /// Colliders on a machine's working tools (excavator boom/stick/bucket, dozer blade). Named "Tool …" by the
    /// builder. They shove other vehicles and hit buildings, but pass into the dirt (digging is handled by the dig
    /// code, and the dig resistance spring stands in for the ground pushing back).
    /// </summary>
    /// <summary>
    /// Unbroken ground pushes back on steel forced into it further than the machine can cut (a blade or bucket
    /// shoved down into the dirt lifts the machine, the way it does on pavement). Loose dirt doesn't: it gets shoved.
    /// </summary>
    public static class GroundPush
    {
        /// <summary>Along an edge from `a` to `b`: pushes up at its deepest point. Returns the push as a fraction of the machine's weight.</summary>
        public static float Edge(Rigidbody rb, float gravityScale, Vector3 a, Vector3 b, int n, float allowed, float travel, out float depth)
        {
            depth = 0f;
            var site = DigSite.At((a + b) * 0.5f);
            if (site == null || rb == null || rb.isKinematic) return 0f;
            float best = 0f; Vector3 at = default;
            for (int i = 0; i < n; i++)
            {
                Vector3 p = Vector3.Lerp(a, b, n > 1 ? i / (n - 1f) : 0.5f);
                if (!site.Contains(p)) continue;
                float e = site.NativeY(p) - p.y - allowed;
                if (e > best) { best = e; at = p; }
            }
            depth = best;
            return best > 0f ? Push(rb, gravityScale, at, best, travel) : 0f;
        }

        /// <summary>
        /// As Edge, but by how deep the edge is on average where it's in (weighted to the deepest), eased in and
        /// out over ~0.12 s (`state` keeps it between steps): a blade dragged through a cut feels it steadily.
        /// </summary>
        public static float EdgeSmooth(Rigidbody rb, float gravityScale, Vector3 a, Vector3 b, int n, float allowed, float travel, ref float state)
        {
            var site = DigSite.At((a + b) * 0.5f);
            if (site == null || rb == null || rb.isKinematic) { state = 0f; return 0f; }
            float best = 0f, sum = 0f, wsum = 0f; Vector3 at = (a + b) * 0.5f;
            for (int i = 0; i < n; i++)
            {
                Vector3 p = Vector3.Lerp(a, b, n > 1 ? i / (n - 1f) : 0.5f);
                if (!site.Contains(p)) continue;
                float e = site.NativeY(p) - p.y - allowed;
                if (e <= 0f) continue;
                sum += e * e; wsum += e;
                if (e > best) best = e;
            }
            float target = wsum > 0f ? sum / wsum : 0f; // (each point weighted by its own depth)
            state = Mathf.Lerp(state, target, 1f - Mathf.Exp(-Time.fixedDeltaTime / 0.12f));
            if (best <= 0f && state < 0.002f) { state = 0f; return 0f; }
            return state > 0f ? Push(rb, gravityScale, at, state, travel, true) : 0f;
        }

        /// <summary>A stiff, damped spring at `at`, `excess` m deep: up to 90% of the machine's weight.</summary>
        public static float Push(Rigidbody rb, float gravityScale, Vector3 at, float excess, float travel, bool byPointMass = false)
        {
            float m = rb.mass, w = m * -Physics.gravity.y * gravityScale;
            if (!byPointMass)
            {
                float k0 = w / Mathf.Max(0.05f, travel);
                float f0 = Mathf.Clamp(k0 * excess - Mathf.Sqrt(k0 * m) * rb.GetPointVelocity(at).y, 0f, w * 0.9f);
                rb.AddForceAtPosition(Vector3.up * f0, at, ForceMode.Force);
                return f0 / Mathf.Max(1e-3f, w);
            }
            // How heavy the machine feels at that point when pushed up there. Far out on a blade or a bucket that
            // is a fraction of its mass: it pitches more than it lifts. The spring and its damping go by that mass,
            // and are held to what one physics step can take. Too stiff or too damped for the step, the push
            // overshoots each step and the machine shudders and bounces on its blade.
            Vector3 rn = Vector3.Cross(at - rb.worldCenterOfMass, Vector3.up);
            Vector3 l = Quaternion.Inverse(rb.rotation * rb.inertiaTensorRotation) * rn;
            Vector3 I = rb.inertiaTensor;
            float inv = 1f / m + l.x * l.x / Mathf.Max(1e-3f, I.x) + l.y * l.y / Mathf.Max(1e-3f, I.y) + l.z * l.z / Mathf.Max(1e-3f, I.z);
            float me = 1f / inv, dt = Time.fixedDeltaTime;
            float k = Mathf.Min(w / Mathf.Max(0.05f, travel), 0.2f * me / (dt * dt));
            float c = Mathf.Min(2f * Mathf.Sqrt(k * me), 0.5f * me / dt);
            float vUp = rb.GetPointVelocity(at).y;
            float f = Mathf.Clamp(k * excess - c * vUp, 0f, w * 0.9f);
            rb.AddForceAtPosition(Vector3.up * f, at, ForceMode.Force);
            return f / Mathf.Max(1e-3f, w);
        }
    }

    public static class ToolColliders
    {
        public static Collider[] Find(Transform root)
        {
            var list = new List<Collider>();
            foreach (var c in root.GetComponentsInChildren<Collider>(true))
                if (c.name.StartsWith("Tool")) list.Add(c);
            return list.ToArray();
        }

        public static void IgnoreGround(Collider[] tools)
        {
            if (tools == null) return;
            foreach (var terr in Object.FindObjectsByType<TerrainCollider>(FindObjectsSortMode.None))
                foreach (var c in tools) if (c != null) Physics.IgnoreCollision(c, terr, true);
            if (!known.Contains(tools)) known.Add(tools);
        }

        // (Nov 28 2026, "digging outside of the zone ... is still verry hard" / "just when i m away from the zone its hard") every machine's
        // tools, kept, so ground made after the machine started (the country's dig pieces, made round you as you go; the generated map's
        // hills) is passed through too. Only the ground there when a machine started was: out in the country the bucket's steel struck the
        // dig ground as solid, couldn't go into it, and shoved the machine up off its tracks instead of cutting.
        static readonly List<Collider[]> known = new();

        /// <summary>A ground collider just made: every machine's bucket and blade steel goes through it (it cuts the ground instead).</summary>
        public static void NewGround(Collider terr)
        {
            if (terr == null) return;
            for (int i = known.Count - 1; i >= 0; i--)
            {
                var tl = known[i]; bool any = false;
                foreach (var c in tl) if (c != null) { any = true; Physics.IgnoreCollision(c, terr, true); }
                if (!any) known.RemoveAt(i); // (that machine's gone)
            }
        }

        public static void IgnorePiles(Collider[] tools, HashSet<int> done)
        {
            foreach (var p in DirtPile.All)
            {
                if (p == null || !done.Add(p.GetInstanceID())) continue;
                var pc = p.GetComponent<Collider>();
                if (pc == null) continue;
                foreach (var c in tools) if (c != null) Physics.IgnoreCollision(c, pc, true);
            }
        }
    }
}
