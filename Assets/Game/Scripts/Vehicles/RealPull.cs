using FPSBase.Mining;
using UnityEngine;

namespace FPSBase.Vehicles
{
    /// <summary>
    /// Real pulling force for the machines that drive by setting their speed (tracked machines, wheel loaders, the
    /// grader and the semis). A machine can only push as hard as its engine and the ground let it:
    ///  - the engine: pull = power / speed, so a crawler has huge pull at a crawl and much less flat out;
    ///  - the ground: pull is at most grip x weight (firm dry earth grips tracks far better than loose fill or sand);
    ///  - rolling drag: a few percent of the weight on firm ground, much more ploughing through loose dirt;
    ///  - whatever holds it back (a full blade, a cut, a heavy trailer on the hitch, a hill) uses up that pull.
    /// So a full blade slows a dozer down, a steep loose bank stops it, and a heavy lowboy makes a semi crawl uphill.
    /// The figures are the usual earthmoving handbook ones (traction coefficients and rolling resistance by ground).
    /// </summary>
    public static class RealPull
    {
        /// <summary>Tests: off = the old way (the machine simply goes the speed it's asked to).</summary>
        public static bool On = true;

        /// <summary>Standing still the tracks grip better than sliding (static over sliding friction): what holds a parked machine.</summary>
        public const float StaticGrip = 1.3f;

        /// <summary>Engine power at the tracks or wheels (W) a machine has if it doesn't say: from its weight and kind.</summary>
        public static float DefaultPower(VehicleBase v, float mass)
        {
            float perKg = v is SemiTruck ? 18f : v is MiniExcavator ? 5.5f : v is MotorGrader ? 7f : v is FrontLoader ? 8f : 7f;
            return Mathf.Clamp(mass * perKg, 20000f, 900000f);
        }

        /// <summary>Grip (traction coefficient) and rolling drag where a machine stands, for tracks or rubber tyres.</summary>
        public static void Ground(Vector3 at, Collider under, bool tracks, out float mu, out float rolling)
        {
            var site = DigSite.At(at);
            if (site != null && site.Contains(at) && (under == null || DigSite.IsSiteCollider(under))) { site.GripAt(at, tracks, out mu, out rolling); return; }
            if (under is TerrainCollider) { mu = tracks ? 0.85f : 0.6f; rolling = tracks ? 0.04f : 0.035f; return; }
            // concrete, a road, a deck, a building's slab: tyres grip it well, steel tracks don't
            mu = tracks ? 0.5f : 0.85f; rolling = tracks ? 0.03f : 0.015f;
        }

        /// <summary>The result of one step (for the tests and the readouts).</summary>
        /// <summary>(tests) false: the hold on a slope comes off the grip going downhill too (the way before).</summary>
        public static bool DownhillFree = System.Environment.GetEnvironmentVariable("DOWNHILLFREE") != "0";
        public struct Step { public float pull, cap, mu, rolling, resist; public bool limited, slipping; }
        /// <summary>(tests) false: a stalled machine rolls back down a climb (the way before Dec 11 2026; OLD_ROLLBACK=1). And how often one was held.</summary>
        public static bool NoRollBack = System.Environment.GetEnvironmentVariable("OLD_ROLLBACK") != "1";
        public static long RolledBackHeld;
        /// <summary>The steepest climb (degrees, along the way it faces) a stalled machine is held on.</summary>
        public static float HoldSteepest = 40f;

        /// <summary>
        /// The velocity the machine actually gets this step, given the one its drive wants (`want`, from the tracks'
        /// grip as before): sideways it's held as before, along the way it's going the change is limited to what the
        /// engine and ground can push, after rolling drag and `resist` (N, a blade's load and so on) have had their share.
        /// </summary>
        public static Vector3 Limit(Rigidbody rb, VehicleBase machine, Vector3 v, Vector3 want, Vector3 fwd, Vector3 n, float power, bool tracks,
                                    float extraWeight, float resist, Collider under, float grip, out Step s, float holding = 0f, float gravityScale = 1f, float muScale = 1f)
        {
            s = default;
            // (the machine's own weight, as its suspension and slope hold feel it: they use the same gravity)
            float dt = Time.fixedDeltaTime, m = Mathf.Max(1f, rb.mass), g = -Physics.gravity.y * Mathf.Max(0.1f, gravityScale);
            Ground(rb.worldCenterOfMass, under, tracks, out s.mu, out s.rolling);
            s.mu *= muScale;
            // what's pressing it onto the ground (and, for a semi, the trailer's weight on the fifth wheel)
            // (`grip` counts the track contacts touching: a dozer whose blade has lifted its nose rides on the back
            // of its tracks, but its weight is still on them, so only a machine nearly off the ground loses its grip)
            float N = (m * g * Mathf.Max(0.2f, n.y) + extraWeight) * (grip > 0.01f ? Mathf.Lerp(0.75f, 1f, Mathf.Clamp01(grip)) : 0f);
            float vl = Vector3.Dot(v, fwd);
            // the drag first: rolling (it's always there) and whatever holds it back, never more than stops it
            s.resist = resist;
            float drag = (s.rolling * N + Mathf.Max(0f, resist)) * dt / m;
            float vl2 = Mathf.MoveTowards(vl, 0f, drag);
            float wantL = Vector3.Dot(want, fwd);
            Vector3 lat = (want - v) - fwd * Vector3.Dot(want - v, fwd);
            float dl = wantL - vl2;
            // pushing on (or setting off): the engine and the grip; holding back or stopping: just the grip (brakes)
            bool driving = Mathf.Abs(vl2) < 0.05f || dl * vl2 > 0f;
            // (what's already holding it on a slope comes out of the same grip; nearly stopped, it grips as well
            // as standing still does, so a machine parked on a slope it can hold also stops on it)
            // (and parked, the brakes lock the tracks and the grousers bite: it stops with its standing grip)
            bool parked = Mathf.Abs(wantL) < 0.05f;
            float muNow = s.mu * (parked ? StaticGrip : Mathf.Lerp(StaticGrip, 1f, Mathf.InverseLerp(0.1f, 0.5f, Mathf.Abs(vl))));
            // (Dec 7 2026, "the dozers still get stuck on nothing") what holds it on the slope was taken off its grip whichever way it went:
            // on a heap of loose dirt steep enough that holding it there took all the grip, it could go neither up nor down, nose stuck
            // down into a dip or up on its own spoil heap, for good. Going the way gravity pulls, the hold along the way it's going is let go
            // and gravity helps; only the hold across the slope still takes its share. Uphill the climb still has to beat the hold
            float traction;
            Vector3 ga = Vector3.ProjectOnPlane(Physics.gravity, n); float gaM = ga.magnitude;
            float share = DownhillFree && gaM > 1e-3f ? Mathf.Clamp(Vector3.Dot(ga, fwd) / gaM, -1f, 1f) : 0f;
            if (share * dl > 0f) traction = Mathf.Max(0f, muNow * N - holding * Mathf.Sqrt(1f - share * share) + holding * Mathf.Abs(share));
            else traction = Mathf.Max(0f, muNow * N - holding);
            float engine = power * 0.85f / Mathf.Max(Mathf.Abs(vl2), 0.4f);
            s.cap = driving ? Mathf.Min(traction, engine) : traction;
            float maxDv = s.cap * dt / m;
            float applied = Mathf.Clamp(dl, -maxDv, maxDv);
            s.limited = Mathf.Abs(applied) < Mathf.Abs(dl) - 1e-4f;
            // (held back by the ground's grip, not the engine: the tracks spin)
            s.slipping = s.limited && driving && traction < engine;
            s.pull = applied * m / dt + (vl - vl2) * m / dt * Mathf.Sign(vl); // (what it's pushing with, drag included)
            float newL = vl2 + applied;
            // (Dec 11 2026, "stop dozers and machines from free rolling down hills. if it stalls trying to climb it should not start to roll
            // backwards") the drive holds the tracks or wheels: asked forward (or to stop) and stalled on a climb, it stays where it is, as long
            // as the ground's standing grip can hold it on that slope; only a slope steeper than the ground grips lets it slide back. The same
            // backing up a hill. (What gravity adds over the step that the slope hold doesn't take is given back up the slope first)
            if (NoRollBack)
            {
                float gAlong = Vector3.Dot(Physics.gravity, fwd) * Mathf.Max(0.1f, gravityScale);
                // (held on any climb up to HoldSteepest along the way it faces: the drive and the grousers hold it there, past what the
                // slope hold alone takes; steeper than that it slides back, as the ground goes from under it)
                bool canHold = Mathf.Abs(Vector3.Dot(Vector3.up, fwd)) <= Mathf.Sin(HoldSteepest * Mathf.Deg2Rad);
                float left = Mathf.Max(0f, Mathf.Abs(gAlong) - holding / m) * dt; // (what the slope hold leaves of gravity this step)
                // facing up the hill, asked forward or to stop, going backwards: held (the step's gravity given back first)
                if (canHold && gAlong < 0f && wantL >= -0.01f && newL < 0f) { RolledBackHeld++; newL = left; }
                // facing down it, asked back or to stop, going forwards: held
                else if (canHold && gAlong > 0f && wantL <= 0.01f && newL > 0f) { RolledBackHeld++; newL = -left; }
            }
            return v + lat + fwd * (newL - vl);
        }
    }
}
