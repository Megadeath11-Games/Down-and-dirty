using UnityEngine;

namespace FPSBase.Vehicles
{
    /// <summary>
    /// (Dec 10 2026, "go through and optimise all the vehicles because i have 3 dozers, two excavators 20 tons and 1 truck and a boat
    /// in the water and im at 33 fps") A machine left standing with nobody in it goes to sleep: its body is put to rest (the physics
    /// leaves it out) and its own step skips the springs under its tracks, the grip, the drive and the ground looks. Before, every
    /// parked machine set its own speed each step, which kept its body awake and every one of its shapes in the physics, and looked
    /// at the ground under each track roller 50 times a second, to stay exactly where it was.
    /// It wakes the moment anything touches it (the physics wakes the body: a machine bumping it, a load put on it), someone gets
    /// in, a friend's game drives it, a test drives it, or the ground under it changes (looked at four times a second at its four
    /// corners: dug out from under it, or filled up against it).
    /// PARK_SLEEP=0: the old way (always awake), for the tests and A/B timing.
    /// </summary>
    public sealed class ParkSleep
    {
        public static bool On = System.Environment.GetEnvironmentVariable("PARK_SLEEP") != "0";
        /// <summary>How long it has to have stood still before it sleeps (s), how still (m/s, rad/s).</summary>
        public const float StillFor = 1.0f, StillSpeed = 0.03f, StillTurn = 0.03f;
        /// <summary>How often the ground under a sleeping machine is looked at (s), and how far it may have moved before it wakes (m).</summary>
        public const float LookEvery = 0.25f, GroundMoved = 0.015f;
        /// <summary>(tests / timing) machines asleep now, and how many times one woke and why.</summary>
        public static int Asleep, WokeTouched, WokeGround, WokeUsed;
        /// <summary>(tests) this one's wakings, by why.</summary>
        public int Touched, Ground, Used;
        /// <summary>(tests) every machine's, by its machine (only kept while Track is on).</summary>
        public static bool Track;
        public static readonly System.Collections.Generic.Dictionary<VehicleBase, ParkSleep> Of = new();

        readonly VehicleBase v;
        readonly Rigidbody rb;
        readonly Vector3[] corners = new Vector3[4];
        // (Dec 11 2026) the dig ground's height over the footprint and a metre round it (6 x 4 points): dirt heaped against its sides
        // changed none of the corners, it slept on, and the bury check found it buried in when it woke (the 22 t couldn't drive out)
        readonly Vector3[] around = new Vector3[24];
        readonly float[] aroundY = new float[24];
        Mining.DigSite aroundSite;
        readonly float[] dist = new float[4];
        readonly System.Func<Vector3, float> probe;
        float still, lookAt, mass, tolerance = GroundMoved;
        Vector3 sleptAt;
        float lastStep = -1f;
        /// <summary>Asked just before it goes to sleep: true, not now (a boat with its hull caught in the bank stays awake).</summary>
        public System.Func<bool> Veto;
        bool sleeping;
        static readonly RaycastHit[] hits = new RaycastHit[12];

        public bool Sleeping => sleeping;

        /// <summary>`footMin`, `footMax`: the footprint's corners in the machine's own space (its bottom). `probe`: what's looked at under
        /// a corner (a world point) to see if it's changed; none: how far down the ground is (a boat gives the water's top).</summary>
        public ParkSleep(VehicleBase v, Rigidbody rb, Vector3 footMin, Vector3 footMax, System.Func<Vector3, float> probe = null)
        {
            this.v = v; this.rb = rb; this.probe = probe;
            if (Track && v != null) Of[v] = this;
            float y = footMin.y;
            corners[0] = new Vector3(footMin.x, y, footMin.z); corners[1] = new Vector3(footMax.x, y, footMin.z);
            corners[2] = new Vector3(footMin.x, y, footMax.z); corners[3] = new Vector3(footMax.x, y, footMax.z);
            for (int a = 0; a < 6; a++) for (int b = 0; b < 4; b++)
                around[a * 4 + b] = new Vector3(Mathf.Lerp(footMin.x - 1.2f, footMax.x + 1.2f, b / 3f), y, Mathf.Lerp(footMin.z - 1.2f, footMax.z + 1.2f, a / 5f));
        }

        /// <summary>
        /// Call first thing in the machine's physics step. True: it's asleep, skip the step's work. `free`: nothing is asking it to
        /// move (nobody in it, no friend driving it, no test input, no work of its own going on); `grounded`: it stands on something.
        /// </summary>
        public bool Step(bool free, bool grounded, float dt)
        {
            // (not looked at for a while: it was a friend's, on a trailer, held still by hand, someone was in it. Whatever it was
            // doing then, it starts again awake: a boat handed back from a friend's game floats again at once)
            float now = Time.time;
            if (now - lastStep > 0.25f && sleeping) { if (rb != null) rb.WakeUp(); Used++; Wake(ref WokeUsed); }
            lastStep = now;
            free = free && On && rb != null && !rb.isKinematic && !v.Occupied && !v.NetRemote && !v.AutoDriven && !v.NetAuto && !v.RidingTrailer;
            if (sleeping)
            {
                if (!free) { Used++; Wake(ref WokeUsed); return false; }
                if (!rb.IsSleeping()) { Touched++; Wake(ref WokeTouched); return false; }
                // (moved by hand while it slept: put somewhere else, it starts again from there)
                if ((rb.position - sleptAt).sqrMagnitude > 1e-4f) { rb.WakeUp(); Used++; Wake(ref WokeUsed); return false; }
                // (a load put in it or taken out: it settles on its springs again)
                if (Mathf.Abs(rb.mass - mass) > mass * 0.01f) { rb.WakeUp(); Used++; Wake(ref WokeUsed); return false; }
                if (Time.time >= lookAt)
                {
                    lookAt = Time.time + LookEvery;
                    for (int i = 0; i < 4; i++)
                        if (Mathf.Abs(Look(i) - dist[i]) > tolerance) { rb.WakeUp(); Ground++; Wake(ref WokeGround); return false; }
                    if (probe == null && AroundChanged()) { rb.WakeUp(); Ground++; Wake(ref WokeGround); return false; }
                }
                return true;
            }
            if (!free || !grounded) { still = 0f; return false; }
            bool calm = rb.linearVelocity.sqrMagnitude < StillSpeed * StillSpeed && rb.angularVelocity.sqrMagnitude < StillTurn * StillTurn;
            still = calm ? still + dt : 0f;
            if (still < StillFor) return false;
            if (Veto != null && Veto()) { still = 0f; return false; }
            // (asleep: where the ground is under its four corners now, to see if it's changed)
            for (int i = 0; i < 4; i++) dist[i] = Look(i);
            if (probe == null) AroundRead();
            mass = rb.mass; sleptAt = rb.position;
            rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero;
            rb.Sleep();
            sleeping = true; Asleep++;
            lookAt = Time.time + LookEvery * (0.5f + 0.5f * Random.value); // (not every machine's look in the same step)
            return true;
        }

        /// <summary>For a machine on tracks or sprung wheels: its footprint is the track frame's (none: null, it never sleeps).</summary>
        public static ParkSleep For(VehicleBase v, Rigidbody rb, TrackSuspension s)
        {
            if (s == null || s.FootHalf.sqrMagnitude < 1e-4f) return null;
            Vector3 c = s.FootCenter, h = new Vector3(s.FootHalf.x, 0f, s.FootHalf.y);
            return new ParkSleep(v, rb, c - h, c + h);
        }

        /// <summary>For a machine on wheel colliders: its footprint is its wheels'.</summary>
        public static ParkSleep For(VehicleBase v, Rigidbody rb, WheelCollider[] wheels)
        {
            if (wheels == null) return null;
            Vector3 mn = new Vector3(1e9f, 1e9f, 1e9f), mx = -mn; int n = 0;
            foreach (var w in wheels)
            {
                if (w == null) continue;
                Vector3 l = v.transform.InverseTransformPoint(w.transform.position);
                mn = Vector3.Min(mn, l); mx = Vector3.Max(mx, l); n++;
            }
            return n >= 2 ? new ParkSleep(v, rb, mn, mx) : null;
        }

        /// <summary>For a boat: its hull's points' bounds; what's looked at under them is the water's top (it wakes if that moves
        /// more than `tolerance`).</summary>
        public static ParkSleep ForHull(VehicleBase v, Rigidbody rb, Vector3 min, Vector3 max, System.Func<Vector3, float> waterTop, float tolerance)
            => new ParkSleep(v, rb, min, max, waterTop) { tolerance = tolerance };

        /// <summary>Wake it now (something's to happen to it: it's moved, recovered, towed).</summary>
        public void Wake()
        {
            int dummy = 0;
            if (sleeping) { if (rb != null) rb.WakeUp(); Wake(ref dummy); }
            still = 0f;
        }

        void Wake(ref int why)
        {
            sleeping = false; still = 0f; why++; Asleep--;
        }

        void AroundRead()
        {
            aroundSite = Mining.DigSite.At(v.transform.position);
            if (aroundSite == null) return;
            for (int i = 0; i < around.Length; i++)
            {
                Vector3 p = v.transform.TransformPoint(around[i]);
                aroundY[i] = aroundSite.Contains(p) ? aroundSite.SurfaceY(p) : float.NaN;
            }
        }

        bool AroundChanged()
        {
            if (aroundSite == null || !AroundOn) return false;
            for (int i = 0; i < around.Length; i++)
            {
                if (float.IsNaN(aroundY[i])) continue;
                Vector3 p = v.transform.TransformPoint(around[i]);
                if (!aroundSite.Contains(p) || Mathf.Abs(aroundSite.SurfaceY(p) - aroundY[i]) > tolerance) return true;
            }
            return false;
        }
        /// <summary>(tests) false: only the four corners are looked at while it sleeps (as in Update 128).</summary>
        public static bool AroundOn = System.Environment.GetEnvironmentVariable("SLEEP_CORNERS_ONLY") != "1";

        /// <summary>How far down from just above a corner to the first thing under it that isn't the machine (or 99: nothing); or the probe's.</summary>
        float Look(int i)
        {
            Vector3 p = v.transform.TransformPoint(corners[i]);
            if (probe != null) return probe(p);
            p += Vector3.up * 1.5f;
            int n = Physics.RaycastNonAlloc(p, Vector3.down, hits, 6f, ~0, QueryTriggerInteraction.Ignore);
            float best = 99f;
            for (int k = 0; k < n; k++)
            {
                var h = hits[k];
                if (h.distance >= best || h.colliderInstanceID == 0) continue;
                if (h.rigidbody == rb) continue;
                best = h.distance;
            }
            return best;
        }
    }
}
