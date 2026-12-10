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
        public float Planing => planing;
        public float SpeedKmh => speedKmh;
        public float NozzleAngle => nozzleAngle;
        /// <summary>(tests) how deep the keel is at the middle of the boat (m under the water's top, less than 0 out of it).</summary>
        public float KeelDepth { get; private set; }

        void Awake()
        {
            rb = GetComponent<Rigidbody>();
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

        void FixedUpdate()
        {
            if (rb == null || rb.isKinematic || NetRemote || RidingTrailer || pts == null) { afloat = false; return; }
            var t = transform;
            float dt = Time.fixedDeltaTime;
            float g = Physics.gravity.magnitude;
            float wet = 0f; int nWet = 0;
            Vector3 flowSum = Vector3.zero;
            bool held = !Occupied && !testing;
            float midDepth = -1f;
            for (int i = 0; i < pts.Length; i++)
            {
                var p = pts[i];
                Vector3 w = t.TransformPoint(p.at);
                if (!WaterTop(w, out float top)) continue;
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
            Vector3 lw = t.InverseTransformDirection(rb.angularVelocity);
            rb.AddRelativeTorque(new Vector3(-lw.x * 900f, -lw.y * (3200f + 1400f * spd), -lw.z * 700f) * k, ForceMode.Force);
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
            steer = Mathf.MoveTowards(steer, st, dt * 3f);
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
        }

        public override void NetRead(System.IO.BinaryReader r)
        {
            base.NetRead(r);
            throttle = r.ReadSingle(); steer = r.ReadSingle();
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
                return $"{Mathf.Abs(speedKmh):0} km/h  ·  {where}\n" + (throttle < -0.02f ? "Reverse bucket down" : $"Throttle {Mathf.Max(0f, throttle) * 100f:0}%") + $"\nFuel {fuel:0.0} / {fuelCapacity:0} L";
            }
        }

        static string N(GameAction a) => Controls.N(a);
        public override string HudControls =>
            $"{N(GameAction.DriveForward)} throttle · {N(GameAction.DriveBack)} reverse bucket · {N(GameAction.SteerLeft)}/{N(GameAction.SteerRight)} steer the jet (needs throttle to turn)\n" +
            "Load it on its trailer: back the trailer into the river, get out and winch it on from the trailer's menu";
    }
}
