using UnityEngine;

namespace FPSBase.Vehicles
{
    public partial class DumpPickup
    {
        // ------------------------------------------------------------------ tyres that climb a lip

        /// <summary>
        /// (Dec 7 2026, "the dumptruck and trucks in general still getting stuck easily. like its spinning all 6 wheels but cant climb
        /// out of this ditch") Tests: off = the old way. A wheel stands on the ground only through the ray down from its middle; the rest of
        /// the tyre is the slick solid tyre round it (AddTyreBodies), which never grips. So with its front against the lip of a ditch half a
        /// metre high it just pressed on it, slid, and the wheels spun on the flat in front: a truck stuck at a step any real 6x6 rolls
        /// over. Now a driven tyre pressed against a lip below its axle grips the edge the way a real turning tyre does: it rolls up
        /// over it (pushed up along its own tread, as hard as the dirt's grip and the wheel's drive allow). Against a face at or above
        /// the axle (a wall, or a step taller than about its radius) it still gets nothing, so walls stay walls. And on lumpy dug dirt,
        /// where the lumps hold part of the truck up on those slick tyres (the wheels' own rays carrying a third of its weight), the
        /// spinning tread pulls on the lumps it's sitting on too. Only while the tread is turning faster than the truck goes over the
        /// ground there (it's the spin that grips), never with the brakes on.
        /// </summary>
        public static bool TyreClimb = false; // (off until its tests are through; Dec 7 2026)
        /// <summary>(tests) true: the spinning tread pulls on lumps it's sitting on too, not only on a lip ahead of it. Off: it climbed
        /// no better with it, and a truck stuck at a bank too steep for it hardly spun its wheels.</summary>
        public static bool TyreLumpGrip = false;
        /// <summary>(tests) the most lift the tyres have had climbing a lip (N, all of them together, one physics step).</summary>
        public float ClimbLift { get; private set; }

        static readonly ContactPoint[] climbBuf = new ContactPoint[32];
        float climbStep = -1f, climbNow;

        protected override void OnBodyContact(Collision c)
        {
            if (!TyreClimb || TyreSupports == null || rb == null || rb.isKinematic || c == null || c.collider == null) return;
            // (only against something that stays put: the ground, a deck, a kerb; not a loose rock or another machine)
            if (c.rigidbody != null && !c.rigidbody.isKinematic) return;
            if (Mathf.Abs(lastThrottle) < 0.05f || lastBraking) return;
            if (climbStep != Time.fixedTime) { climbStep = Time.fixedTime; ClimbLift = Mathf.Max(ClimbLift * 0.98f, climbNow); climbNow = 0f; }
            int n = c.GetContacts(climbBuf);
            float dt = Mathf.Max(1e-4f, Time.fixedDeltaTime);
            for (int k = 0; k < n; k++)
            {
                var p = climbBuf[k];
                int i = SupportIndex(p.thisCollider);
                if (i < 0 || i >= wheels.Length || wheels[i] == null) continue;
                var w = wheels[i];
                // the drive this wheel has (before the spin limit: spinning against the lip is just when it needs it)
                float drive = i < axleOut.Length ? axleOut[i] : 0f;
                if (Mathf.Abs(drive) < 1f) continue;
                float sgn = Mathf.Sign(drive);
                Vector3 axle = w.transform.right, centre = p.thisCollider.transform.position;
                // from where it touches to the tyre's middle, in the wheel's own plane
                Vector3 r = Vector3.ProjectOnPlane(centre - p.point, axle);
                if (r.sqrMagnitude < 1e-4f) continue;
                Vector3 rh = r.normalized;
                // below the axle (a face level with it or above is a wall: no lift)
                if (rh.y < 0.12f) continue;
                // under the tyre (sitting on a lump), or on the side it's driving towards (forward: the front of the tyre; backing up: the back)
                Vector3 fwd = Vector3.ProjectOnPlane(transform.forward, axle).normalized;
                if (rh.y < 0.9f ? Vector3.Dot(-rh, fwd) * sgn <= 0f : !TyreLumpGrip) continue;
                // a tyre only rolls over what's lower than its axle: the top of the lip, just beyond where it touches, has to be
                // under the middle of the tyre (else it's a wall with lumps on its face, and the tyre would walk up it)
                if (rh.y < 0.9f && !LipBelowAxle(p.point + fwd * (sgn * w.radius * 0.25f), centre.y - w.radius * 0.1f)) continue;
                // the edge pushes the tyre off it (the contact's push), and the turning tread grips it: up along the tread
                float push = p.impulse.magnitude / dt;
                if (push < 1f) continue;
                Vector3 t = Vector3.Cross(rh, axle);
                // (the way the tread pushes off: up the lip, or along the way it's driving when it's sat on a lump)
                if (rh.y < 0.9f ? t.y < 0f : Vector3.Dot(t, fwd) * sgn < 0f) t = -t;
                // the tread has to be sliding over it that way: the spin is what grips (a tyre rolling along has nothing to give)
                float tread = Mathf.Abs(w.rpm) * w.radius * (Mathf.PI / 30f);
                float over = tread - Vector3.Dot(rb.GetPointVelocity(p.point), t);
                if (over < 0.05f) continue;
                RealPull.Ground(p.point, p.otherCollider, false, out float mu, out _);
                // (no more than the wheel's drive could turn it with, nor than the tyre's own share of the weight lifted twice over)
                float f = Mathf.Min(mu * push, Mathf.Abs(drive) / Mathf.Max(0.1f, w.radius), rb.mass * 9.81f * 2f / wheels.Length) * Mathf.Clamp01(over / 0.3f);
                rb.AddForceAtPosition(t * f, p.point, ForceMode.Force);
                climbNow += f * t.y;
            }
        }

        static readonly RaycastHit[] lipHits = new RaycastHit[8];
        /// <summary>Nothing solid (but this truck) at `at` higher than `under` (looked for from 3 m above it).</summary>
        bool LipBelowAxle(Vector3 at, float under)
        {
            Vector3 from = new Vector3(at.x, under + 3f, at.z);
            int n = Physics.RaycastNonAlloc(from, Vector3.down, lipHits, 3f, ~0, QueryTriggerInteraction.Ignore);
            for (int k = 0; k < n; k++)
            {
                var col = lipHits[k].collider;
                if (col == null || col.attachedRigidbody == rb) continue;
                if (col.attachedRigidbody != null && !col.attachedRigidbody.isKinematic) continue;
                return false;
            }
            return true;
        }

        int SupportIndex(Collider col)
        {
            if (col == null || col.name != "Tyre Support") return -1;
            var parent = col.transform.parent;
            for (int i = 0; i < wheels.Length; i++) if (wheels[i] != null && wheels[i].transform == parent) return i;
            return -1;
        }
    }
}
