using System.Collections.Generic;
using FPSBase.Core;
using FPSBase.World;
using UnityEngine;

namespace FPSBase.Vehicles
{
    /// <summary>
    /// (Dec 10 2026, "make models for jetboats that are detailed and float on the water along with a trailer, that carrys it")
    /// A welded-aluminium river jetboat: no propeller, a pump that sucks water up through a grate in the bottom and throws it out
    /// of a nozzle in the transom. It floats on the rivers' own water: points spread over the hull's bottom each feel how deep
    /// they are under the water's top (the running water where it's run round you, the river as it flows untouched further off)
    /// and are pushed up by the water they put aside, so it sits about 25 cm deep, rocks, leans and pitches on its own.
    /// The jet only pushes while the grate is under water; it steers by turning the nozzle (so it needs throttle to turn, as a
    /// real one does) and goes backwards by dropping the reverse bucket over the nozzle. Up to speed it climbs onto the plane:
    /// the bow comes up over the hump, then it lies flat and skims, with far less of it in the water dragging.
    /// The river's current carries it along; left with nobody in it, it's tied off where it is (it doesn't drift away).
    /// </summary>
    public class JetBoat : VehicleBase
    {
        // ------------------------------------------------------------------ the hull's shape (the model's builder uses it too)

        public const float Length = 5.7f, Stern = -2.85f;

        /// <summary>The hull's cross-section `z` metres along (local: +z forward, y up, keel at the stern y = 0).</summary>
        public static void Section(float z, out float keelY, out float chineHalf, out float chineY, out float sheerHalf, out float sheerY)
        {
            float t = Mathf.Clamp01((z - Stern) / Length);
            float u = Mathf.Clamp01((t - 0.5f) / 0.5f);       // 0 over the back half, 1 at the bow
            sheerHalf = 1.08f * (1f - Mathf.Pow(u, 2.2f) * 0.96f);
            chineHalf = 0.93f * (1f - Mathf.Pow(u, 1.6f) * 0.98f);
            keelY = 0.62f * Mathf.Pow(u, 2.3f);              // the bow's rocker
            float deadrise = Mathf.Lerp(12f, 38f, u) * Mathf.Deg2Rad;
            chineY = keelY + chineHalf * Mathf.Tan(deadrise);
            sheerY = 0.92f + 0.22f * Mathf.Pow(u, 1.5f);
        }

        /// <summary>The bottom's height `x` across at `z` along (the chine and above it: the side).</summary>
        public static float BottomY(float x, float z)
        {
            Section(z, out float k, out float ch, out float cy, out _, out _);
            float a = Mathf.Abs(x);
            return a <= ch ? Mathf.Lerp(k, cy, ch > 1e-4f ? a / ch : 1f) : cy;
        }

        [Header("Jet")]
        [Tooltip("The jet's push at full throttle (N).")]
        public float thrust = 7200f;
        [Tooltip("How far the nozzle turns either way (deg).")]
        public float nozzleMax = 24f;
        [Tooltip("The reverse bucket throws this much of the push forward.")]
        public float reverseShare = 0.42f;
        public float topSpeedKmh = 62f;
        /// <summary>(tests) false: turning damped as before Dec 11 2026 (hard to turn at speed).</summary>
        public static bool SharpTurn = System.Environment.GetEnvironmentVariable("OLD_BOAT_TURN") != "1";
        [Tooltip("The nozzle (turns left and right), the reverse bucket (drops over it) and the steering wheel.")]
        public Transform nozzle, reverseBucket, steeringWheel;
        [Tooltip("Where the pump's grate is (under the hull, near the back): the jet only pushes when it's under water.")]
        public Transform intake;

        // the hull's points
        struct Pt { public Vector3 at; public float area, height; }
        Pt[] pts;
        float area;
        Rigidbody rb;
        const float Rho = 1000f;

        float throttle, steer, nozzleAngle, bucket, wheelAngle, wetShare, planing, speedKmh;
        bool jetWet, afloat;
        /// <summary>(tests) held throttle and steering, with nobody in it.</summary>
        float testThrottle, testSteer; bool testing;

        public bool Afloat => afloat;
        public float WetShare => wetShare;
        public bool JetWet => jetWet;
        // (tests) what its hull's touching (other than the trailer it's on: those are let through)
        readonly HashSet<string> touching = new(); int touchStep;
        public string Touching => touchStep >= stepNo - 2 && touching.Count > 0 ? string.Join(",", touching) : "nothing";
        int stepNo;
        void OnCollisionStay(Collision c) { if (touchStep != stepNo) { touching.Clear(); touchStep = stepNo; } touching.Add(c.collider.name); }
        public float Planing => planing;
        public float SpeedKmh => speedKmh;
        public float NozzleAngle => nozzleAngle;
        /// <summary>(tests) how deep the keel is at the middle of the boat (m under the water's top, less than 0 out of it).</summary>
        public float KeelDepth { get; private set; }
        public Rigidbody Body => rb != null ? rb : (rb = GetComponent<Rigidbody>());

        // ------------------------------------------------------------------ (Dec 10 2026) the bow rope, tied to a trailer's winch post

        /// <summary>The trailer its bow rope's tied to (null: not tied).</summary>
        public BoatTrailer RopeTo { get; private set; }
        /// <summary>How much rope's out (m): the boat can float this far from the winch post.</summary>
        public float RopeLength { get; set; }
        /// <summary>The winch is reeling it in.</summary>
        public bool RopeReel { get; private set; }
        /// <summary>How hard the rope's pulling (N; on the game that runs the boat).</summary>
        public float RopeTension { get; set; }
        public void Tie(BoatTrailer t, float length, bool reel) { RopeTo = t; RopeLength = length; RopeReel = reel; if (rope == null) rope = gameObject.AddComponent<BoatRope>(); }
        public void Untie() { RopeTo = null; RopeReel = false; RopeTension = 0f; }
        BoatRope rope;
        public BoatRope Rope => rope;

        Transform bowEye;
        /// <summary>The bow eye (where the rope and the winch strap hook on), on the boat and in the world.</summary>
        public Vector3 BowEyeLocal => bowEye != null ? transform.InverseTransformPoint(bowEye.position) : new Vector3(0f, 0.9f, 2.79f);
        public Vector3 BowEye => bowEye != null ? bowEye.position : transform.TransformPoint(new Vector3(0f, 0.9f, 2.79f));

        /// <summary>(Dec 10 2026, "when launching my boat from this angle it just went through the map and disappeared") How far the
        /// hull's bottom is down in the ground at its worst (m, 0 = out of it).</summary>
        public float InGround()
        {
            float worst = 0f;
            foreach (float z in new[] { -2.6f, -1.2f, 0.4f, 1.9f })
                foreach (float x in new[] { -0.75f, 0f, 0.75f })
                {
                    Vector3 w = transform.TransformPoint(new Vector3(x, BottomY(x, z), z));
                    worst = Mathf.Max(worst, VehicleSpot.Floor(w).y - w.y);
                }
            return worst;
        }

        /// <summary>Its hull caught down in the ground (let off a trailer backed into a steep bank, set down in a bad place): lifted
        /// straight up out of it, so it can't fall through the map. True if it was.</summary>
        public bool KeepOutOfGround()
        {
            var b = Body;
            if (b == null || b.isKinematic) return false;
            float d = InGround();
            if (d < 0.08f) return false;
            Vector3 up = Vector3.up * (d + 0.05f);
            transform.position += up; b.position = transform.position;
            var v = b.linearVelocity; if (v.y < 0f) v.y = 0f; b.linearVelocity = v;
            GroundRescues++;
            return true;
        }
        /// <summary>(tests) how many times a boat's been lifted out of the ground.</summary>
        public static int GroundRescues;
        float groundCheckAt;

        /// <summary>How much of its weight the water it's in would hold up where it is now (1 = it floats; worked out with it held still: on the bunks).</summary>
        public float FloatShare()
        {
            if (pts == null || Body == null) return 0f;
            float lift = 0f;
            foreach (var p in pts)
            {
                Vector3 w = transform.TransformPoint(p.at);
                if (!WaterTop(w, out float top)) continue;
                float d = Mathf.Min(top - w.y, p.height);
                if (d > 0f) lift += Rho * p.area * d;
            }
            return lift / Mathf.Max(1f, Body.mass);
        }

        void Awake()
        {
            rb = GetComponent<Rigidbody>();
            foreach (var c in GetComponentsInChildren<Transform>(true)) if (c.name == "Bow Eye") { bowEye = c; break; }
            const int nz = 14, nx = 4;
            var list = new List<Pt>();
            float dz = Length / nz;
            for (int i = 0; i < nz; i++)
            {
                float z = Stern + (i + 0.5f) * dz;
                Section(z, out _, out float ch, out _, out float sh, out float sy);
                float width = ch + sh; // (a little of the side above the chine counts too)
                for (int j = 0; j < nx; j++)
                {
                    float x = ((j + 0.5f) / nx * 2f - 1f) * ch;
                    float y = BottomY(x, z);
                    var p = new Pt { at = new Vector3(x, y, z), area = width / nx * dz, height = Mathf.Max(0.1f, sy - y) };
                    list.Add(p); area += p.area;
                }
            }
            pts = list.ToArray();
        }

        /// <summary>The water's top over a point: the running water round you, else the river as it runs untouched (false: none).</summary>
        public static bool WaterTop(Vector3 p, out float top)
        {
            if (RiverWater.DepthAt(p, out float d, out top)) return d > 0.02f;
            if (WorldGen.WaterEdge(p.x, p.z) < 0f) { top = WorldGen.WaterLevel(p.x, p.z); return top > -1e5f; }
            top = 0f; return false;
        }

        ParkSleep rest;
        /// <summary>Asleep where it was left (see ParkSleep).</summary>
        public bool ParkedAsleep => rest != null && rest.Sleeping;
        void FixedUpdate()
        {
            stepNo++;
            // (every so often: not down in the ground, or fallen through it)
            if (Time.time >= groundCheckAt && rb != null && !rb.isKinematic && !NetRemote && !RidingTrailer)
            {
                groundCheckAt = Time.time + 0.2f;
                Vector3 keel = transform.TransformPoint(new Vector3(0f, 0f, -0.4f));
                if (VehicleSpot.Floor(keel).y - keel.y > 0.25f) KeepOutOfGround();
            }
            if (rb == null || rb.isKinematic || NetRemote || RidingTrailer || pts == null) { afloat = false; return; }
            // (Dec 10 2026) tied off with nobody in it and still on still water: asleep, the hull's 56 points not floated each step
            // (it wakes when the water under it rises or falls 2 cm, a wake comes by, or anything touches it; see ParkSleep)
            if (rest == null)
            {
                Vector3 mn = new Vector3(1e9f, 1e9f, 1e9f), mx = -mn;
                foreach (var q in pts) { mn = Vector3.Min(mn, q.at); mx = Vector3.Max(mx, q.at); }
                rest = ParkSleep.ForHull(this, rb, mn, mx, w => WaterTop(w, out float tp) ? tp + BoatWaves.Height(w, this) : -99f, 0.02f);
                rest.Veto = () => wetShare < 0.5f || InGround() > 0.02f; // (only floating free: not aground, not caught in a bank)
            }
            if (rest.Step(!Occupied && !testing && RopeTo == null && Mathf.Abs(throttle) < 0.01f, afloat, Time.fixedDeltaTime)) return;
            var t = transform;
            float dt = Time.fixedDeltaTime;
            float g = Physics.gravity.magnitude;
            float wet = 0f; int nWet = 0;
            Vector3 flowSum = Vector3.zero;
            bool held = !Occupied && !testing && RopeTo == null; // (on its rope it swings on the current at the end of it)
            float midDepth = -1f;
            for (int i = 0; i < pts.Length; i++)
            {
                var p = pts[i];
                Vector3 w = t.TransformPoint(p.at);
                if (!WaterTop(w, out float top)) continue;
                top += BoatWaves.Height(w, this); // (the wakes about: a friend's, or its own come back across)
                float d = Mathf.Min(top - w.y, p.height);
                if (Mathf.Abs(p.at.z) < 0.25f && Mathf.Abs(p.at.x) < 0.3f) midDepth = Mathf.Max(midDepth, top - w.y);
                if (d <= 0f) continue;
                // the water it puts aside pushes it up; bobbing up and down is damped by the water it shoves
                Vector3 v = rb.GetPointVelocity(w);
                float up = Rho * g * p.area * d - 1100f * p.area * v.y;
                rb.AddForceAtPosition(Vector3.up * up, w, ForceMode.Force);
                wet += p.area; nWet++;
                if (nWet <= 6) flowSum += held ? Vector3.zero : RiverWater.FlowAt(w);
            }
            KeelDepth = midDepth;
            wetShare = area > 0f ? wet / area : 0f;
            afloat = wetShare > 0.02f;
            if (!afloat) { planing = Mathf.MoveTowards(planing, 0f, dt); jetWet = false; return; }

            // drag through the water (against the water, not the ground: the current carries it)
            Vector3 flow = nWet > 0 ? flowSum / Mathf.Min(nWet, 6) : Vector3.zero;
            flow.y = 0f;
            Vector3 rel = rb.linearVelocity - flow;
            Vector3 lv = t.InverseTransformDirection(rel);
            float fwd = lv.z, side = lv.x;
            float spd = Mathf.Abs(fwd);
            planing = Mathf.MoveTowards(planing, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(4.5f, 10f, spd)), dt * 0.8f);
            float k = Mathf.Clamp01(wetShare * 3f); // (barely in: barely any drag)
            float quad = Mathf.Lerp(58f, 12f, planing);
            float fx = -(1600f * side + 900f * side * Mathf.Abs(side)) * k;
            float fz = -(160f * fwd + quad * fwd * Mathf.Abs(fwd)) * k;
            if (held) { fx -= 2500f * side; fz -= 2500f * fwd; } // (tied off: nobody's in it)
            Vector3 drag = t.TransformDirection(new Vector3(fx, 0f, fz));
            drag.y = 0f;
            rb.AddForceAtPosition(drag, t.TransformPoint(new Vector3(0f, 0.35f, -0.2f)), ForceMode.Force);
            // turning and rolling are damped by the hull in the water
            // (Dec 11 2026, "make turning at higher speed easier on the jet boat": the turn was damped more and more the faster it went,
            // 1400 more for every m/s, so flat out the nozzle swung it at under 20°/s, a wide lazy arc down the whole river. Up on the
            // plane only a strip of the hull's in the water: damped a little more with speed, not seven times as much)
            Vector3 lw = t.InverseTransformDirection(rb.angularVelocity);
            float yawDamp = SharpTurn ? 3200f + Mathf.Lerp(700f, 380f, planing) * spd : 3200f + 1400f * spd;
            rb.AddRelativeTorque(new Vector3(-lw.x * 900f, -lw.y * yawDamp, -lw.z * 700f) * k, ForceMode.Force);
            // climbing onto the plane: the bow comes up over the hump, then the hull lifts and lies flat
            float hump = Mathf.Sin(Mathf.PI * planing) * Mathf.Clamp01(fwd / 4f);
            rb.AddRelativeTorque(new Vector3(-2600f * hump, 0f, 0f), ForceMode.Force);
            rb.AddForceAtPosition(Vector3.up * rb.mass * g * 0.22f * planing * Mathf.Clamp01(fwd / 8f),
                t.TransformPoint(new Vector3(0f, 0.2f, -0.4f)), ForceMode.Force);
            // leans into a turn
            float yawRate = lw.y;
            rb.AddRelativeTorque(new Vector3(0f, 0f, -yawRate * spd * 260f * k), ForceMode.Force);

            // the jet: water up through the grate, out of the nozzle
            Vector3 grate = intake != null ? intake.position : t.TransformPoint(new Vector3(0f, 0.02f, -2.1f));
            jetWet = WaterTop(grate, out float gt) && gt > grate.y + 0.03f;
            if (jetWet && fuel > 0f && Mathf.Abs(throttle) > 0.01f)
            {
                float push = thrust * Mathf.Abs(throttle) * (throttle < 0f ? -reverseShare : 1f);
                // (it can't push the boat past its top speed: the pump's water only comes out so fast)
                if (throttle > 0f) push *= Mathf.Clamp01(1.25f - fwd / (topSpeedKmh / 3.6f) * 0.25f);
                Vector3 nz = nozzle != null ? nozzle.position : t.TransformPoint(new Vector3(0f, 0.18f, -3.0f));
                Vector3 dir = t.rotation * (Quaternion.Euler(0f, -nozzleAngle, 0f) * Vector3.forward);
                dir.y = 0f;
                rb.AddForceAtPosition(dir.normalized * push, nz, ForceMode.Force);
            }
        }

        float sprayAt;
        static readonly int[] Sides = { -1, 1 };
        protected override void Update()
        {
            base.Update();
            if (!ReferenceEquals(RopeTo, null) && (RopeTo == null || !RopeTo.isActiveAndEnabled)) Untie(); // (the trailer's gone: sold)
            BoatWaves.Track(this);
            // spray: the jet's rooster tail at speed, off the bow climbing over the hump
            if (Time.time < sprayAt || WaterSplash.Instance == null || RidingTrailer) return;
            sprayAt = Time.time + 0.06f;
            var t = transform;
            Vector3 fwd = t.forward;
            float v = wakeSpeed.Update(t.position, Time.time);
            Vector3 jet = nozzle != null ? nozzle.position : t.TransformPoint(new Vector3(0f, 0.18f, -3.0f));
            if (!WaterTop(jet, out float top) || jet.y > top + 0.5f) return;
            bool going = Mathf.Abs(NetRemote ? NetSpeed : speedKmh / 3.6f) > 1f || Mathf.Abs(throttle) > 0.15f;
            if (going && throttle > 0.15f)
                WaterSplash.Instance.Spray(new Vector3(jet.x, top, jet.z) - fwd * 0.3f, -fwd * (1.5f + throttle * 3f + v * 0.2f), Mathf.RoundToInt(1 + throttle * 3f), 1.2f + throttle * 2.2f, 0.25f, 0.7f);
            if (v > 3f && v < 12f)
            {
                float hump = Mathf.Sin(Mathf.InverseLerp(3f, 12f, v) * Mathf.PI);
                foreach (int sd in Sides)
                {
                    Vector3 bow = t.TransformPoint(new Vector3(sd * 0.75f, 0.2f, 0.9f));
                    WaterSplash.Instance.Spray(new Vector3(bow.x, top, bow.z), t.right * sd * (1.5f + v * 0.25f) + fwd * v * 0.3f, Mathf.RoundToInt(hump * 3f), 0.8f + hump * 1.6f, 0.3f, 0.8f);
                }
            }
        }
        // (how fast it's really going, on any game: from where it's got to)
        struct Speedo { Vector3 p; float t, v; bool has; public float Update(Vector3 at, float now) { if (has && now > t + 1e-3f) { Vector3 d = at - p; d.y = 0f; v = Mathf.Lerp(v, d.magnitude / (now - t), 0.5f); } p = at; t = now; has = true; return v; } }
        Speedo wakeSpeed;

        // ------------------------------------------------------------------ driving

        protected override void DriveUpdate(float dt)
        {
            if (vehicleCamera != null) vehicleCamera.AllowMouse = true;
            float th = Controls.Axis(GameAction.DriveForward, GameAction.DriveBack);
            float st = Controls.Axis(GameAction.SteerRight, GameAction.SteerLeft);
            Steer(th, st, dt);
        }

        protected override void IdleUpdate(float dt)
        {
            if (testing) Steer(testThrottle, testSteer, dt);
            else Steer(0f, 0f, dt);
        }

        void Steer(float th, float st, float dt)
        {
            if (fuel <= 0f) th = 0f;
            throttle = Mathf.MoveTowards(throttle, th, dt * 1.6f);
            steer = Mathf.MoveTowards(steer, st, dt * (SharpTurn ? 4f : 3f));
            nozzleAngle = steer * nozzleMax;
            bucket = Mathf.MoveTowards(bucket, throttle < -0.02f ? 1f : 0f, dt * 2.5f);
            wheelAngle = steer * 220f;
            workAmount = Mathf.Max(0.08f, Mathf.Abs(throttle));
            if (rb != null) speedKmh = Vector3.Dot(rb.linearVelocity, transform.forward) * 3.6f;
            Pose();
        }

        protected override bool DriveInput => Mathf.Abs(throttle) > 0.02f;
        protected override float TestWork => testing ? Mathf.Abs(testThrottle) : 0f;
        public override bool AutoDriven => testing;

        /// <summary>(tests) hold the throttle (-1..1) and the wheel (-1 left .. 1 right) with nobody in it; null lets go.</summary>
        public void TestDrive(float th, float st) { testing = true; testThrottle = th; testSteer = st; }
        public void TestStop() { testing = false; testThrottle = testSteer = 0f; }

        Quaternion nozzleRest, bucketRest, wheelRest; bool rests;
        void Pose()
        {
            if (!rests)
            {
                rests = true;
                if (nozzle != null) nozzleRest = nozzle.localRotation;
                if (reverseBucket != null) bucketRest = reverseBucket.localRotation;
                if (steeringWheel != null) wheelRest = steeringWheel.localRotation;
            }
            if (nozzle != null) nozzle.localRotation = nozzleRest * Quaternion.Euler(0f, -nozzleAngle, 0f);
            if (reverseBucket != null) reverseBucket.localRotation = bucketRest * Quaternion.Euler(-150f * bucket, 0f, 0f);
            if (steeringWheel != null) steeringWheel.localRotation = wheelRest * Quaternion.Euler(0f, 0f, -wheelAngle);
        }

        // ------------------------------------------------------------------ multiplayer: the nozzle, bucket and wheel show on a friend's game

        public override void NetWrite(System.IO.BinaryWriter w)
        {
            base.NetWrite(w);
            w.Write(throttle); w.Write(steer);
            // (Dec 10 2026) its bow rope: which trailer it's tied to, how much is out, the winch reeling it
            w.Write(RopeTo != null ? RopeTo.Trailer.NetKey : 0); w.Write(RopeLength); w.Write(RopeReel);
        }

        public override void NetRead(System.IO.BinaryReader r)
        {
            base.NetRead(r);
            throttle = r.ReadSingle(); steer = r.ReadSingle();
            int key = r.ReadInt32(); float len = r.ReadSingle(); bool reel = r.ReadBoolean();
            BoatTrailer to = null;
            if (key != 0) foreach (var bt in BoatTrailer.All) if (bt != null && bt.Trailer.NetKey == key) { to = bt; break; }
            if (to != null) Tie(to, len, reel); else Untie();
        }

        protected override void NetShow(float dt)
        {
            nozzleAngle = steer * nozzleMax;
            bucket = Mathf.MoveTowards(bucket, throttle < -0.02f ? 1f : 0f, dt * 2.5f);
            wheelAngle = steer * 220f;
            Pose();
        }

        // ------------------------------------------------------------------ the HUD

        public override string HudBody
        {
            get
            {
                string where = RidingTrailer ? "on its trailer" : !afloat ? "aground (out of the water)" : !jetWet ? "the jet's grate is out of the water" : planing > 0.8f ? "on the plane" : planing > 0.2f ? "climbing onto the plane" : "in the water";
                string rope = RopeTo != null ? (RopeReel ? $"\nBow rope on the trailer's winch: {RopeLength:0.0} m out, reeling in" : $"\nBow rope tied to the trailer ({RopeLength:0.0} m): untie it from the trailer's menu") : "";
                return $"{Mathf.Abs(speedKmh):0} km/h  ·  {where}{rope}\n" + (throttle < -0.02f ? "Reverse bucket down" : $"Throttle {Mathf.Max(0f, throttle) * 100f:0}%") + $"\nFuel {fuel:0.0} / {fuelCapacity:0} L";
            }
        }

        static string N(GameAction a) => Controls.N(a);
        public override string HudControls =>
            $"{N(GameAction.DriveForward)} throttle · {N(GameAction.DriveBack)} reverse bucket · {N(GameAction.SteerLeft)}/{N(GameAction.SteerRight)} steer the jet (needs throttle to turn)\n" +
            "Load it: back the trailer into the river, bring the boat up behind it, get out and tie the bow rope on from the trailer's menu, then pull the trailer out";
    }
}
