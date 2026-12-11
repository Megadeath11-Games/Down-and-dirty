using FPSBase.Core;
using System.Collections.Generic;
using FPSBase.Mining;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace FPSBase.Vehicles
{
    /// <summary>
    /// Shared driving for heavy machines that push into dirt (bulldozer, wheel loader):
    /// grippy direct-velocity drive, and they drive *through* loose dirt piles instead of bumping off them
    /// (the blade/bucket takes the dirt instead).
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public abstract class EarthmoverBase : VehicleBase
    {
        [Header("Drive")]
        public float driveSpeed = 2.5f;      // m/s forward
        public float reverseSpeed = 2.5f;
        public float turnSpeed = 40f;        // deg/s
        public float acceleration = 2.5f;    // m/s^2
        [Tooltip("Slowing down (0 = same as acceleration). Road trucks have brakes much stronger than their engines.")]
        public float brakeDecel = 0f;
        [Tooltip("Tracked machines can spin in place; wheeled ones turn only while moving.")]
        public bool turnInPlace = true;
        public float groundCheck = 0.6f;
        public Vector3 centerOfMass = new Vector3(0f, 0.45f, 0f);
        [Tooltip("Sprung track/wheel contacts: the body rides over ledges and mounds instead of snagging on them.")]
        public TrackSuspension suspension = new TrackSuspension();

        protected Rigidbody rb;
        protected float throttle, steer;
        /// <summary>Set by subclasses: pushing a big heap slows the machine down (1 = full speed).</summary>
        protected float speedFactor = 1f;
        float speed;
        [Header("Pull")]
        [Tooltip("Engine power at the tracks/wheels (W). 0 = worked out from its weight and kind.")]
        public float drivePower = 0f;
        /// <summary>Set by subclasses: what's holding the machine back besides rolling drag (a full blade, a cut), N.</summary>
        protected float resistForce;
        /// <summary>Extra weight on its drive (a semi carries part of its trailer on the fifth wheel), N.</summary>
        protected virtual float ExtraDriveWeight => 0f;
        /// <summary>Rubber tyres (true) or tracks (false), for how it grips the ground.</summary>
        protected virtual bool OnTyres => false;
        /// <summary>The last step's pull: what it pushed with, its limit, the ground's grip (for tests and readouts).</summary>
        public RealPull.Step Pull { get; private set; }

        public float DrivePower => drivePower > 0f ? drivePower : RealPull.DefaultPower(this, rb != null ? rb.mass : 10000f);
        Collider[] myColliders, tools;
        readonly HashSet<int> ignoredPiles = new();
        float testThrottle;
        ParkSleep rest; bool restLooked;
        /// <summary>Asleep where it was left (see ParkSleep).</summary>
        public bool ParkedAsleep => rest != null && rest.Sleeping;

        /// <summary>Automated tests: drive without a player in the seat.</summary>
        public void TestDrive(float throttleInput) => testThrottle = throttleInput;
        public override bool AutoDriven => !Occupied && (Mathf.Abs(testThrottle) > 0.01f || Mathf.Abs(testSteer) > 0.01f);
        protected override float TestWork => Mathf.Abs(testThrottle);
        float testSteer;
        /// <summary>Steering with nobody in the seat (the automated test).</summary>
        public void TestSteer(float steerInput) => testSteer = steerInput;
        protected override bool DriveInput => Mathf.Abs(throttle) > 0.05f || Mathf.Abs(testThrottle) > 0.05f;
        public TrackSuspension Suspension => suspension;

        /// <summary>Forward speed in m/s (negative = reversing).</summary>
        public float ForwardSpeed => rb != null && !rb.isKinematic ? Vector3.Dot(rb.linearVelocity, transform.forward) : NetSpeed;

        protected virtual void Awake()
        {
            if (HullFit.Off) HullFit.Undo(gameObject);
            rb = GetComponent<Rigidbody>();
            rb.centerOfMass = centerOfMass;
            rb.angularDamping = Mathf.Max(rb.angularDamping, 4f);
            suspension.Setup(rb, GetComponent<BoxCollider>(), true);
            // an articulated machine: its front frame takes the front of the hull and its ground contacts with it
            var art = GetComponent<FrameArticulation>();
            if (art != null) { art.Split(); suspension.map = art.MapPoint; }
            myColliders = GetComponentsInChildren<Collider>();
            tools = ToolColliders.Find(transform);
            BellySlide();
        }

        // (Dec 6 2026, "the bulldozer gets stuck very easily and like if u hold w when ur stuck it slowly rocks frowardsa nd back till it
        // finally gets going even when not pushing any dirt", "the grader also gets stuck to easlily") the body is steel and slides over
        // dirt: it had the default grip (0.6, a tyre's on a road), so a belly or frame resting on a ridge held the machine as hard as the
        // tracks pushed it: it stopped, lurched, stopped. The tracks' and wheels' own grip is the suspension's, not the body's.
        /// <summary>(tests) false: the body grips like a tyre (the way before).</summary>
        public static bool SlideBody = true;
        static PhysicsMaterial slide;
        void BellySlide()
        {
            if (!SlideBody || myColliders == null) return;
            slide ??= new PhysicsMaterial("Body Slide") { dynamicFriction = 0.2f, staticFriction = 0.25f, bounciness = 0f, frictionCombine = PhysicsMaterialCombine.Minimum, bounceCombine = PhysicsMaterialCombine.Minimum };
            foreach (var c in myColliders)
            {
                if (c == null || c.isTrigger || (tools != null && System.Array.IndexOf(tools, c) >= 0)) continue;
                c.sharedMaterial = slide;
            }
        }

        protected virtual void Start() => ToolColliders.IgnoreGround(tools);

        protected override void OnEnterVehicle() => rb.isKinematic = false;

        protected void ReadDriveKeys()
        {
            throttle = Controls.Axis(GameAction.DriveForward, GameAction.DriveBack);
            steer = Controls.Axis(GameAction.SteerRight, GameAction.SteerLeft);
            if (!HasFuel) throttle = steer = 0f;
            if (vehicleCamera != null) vehicleCamera.AllowMouse = true;
            // drive joystick (left hand): forward / back, left / right
            cab.left = new Vector2(steer, throttle);
            cab.pedalR = Mathf.Max(0f, throttle);
        }

        /// <summary>Steel (a blade) forced into the ground further than it cuts pushes the machine up. Each machine knows its own.</summary>
        protected virtual void GroundPushBack() { }
        /// <summary>The tracks' or tyres' grip over the ground's usual (a dozer's grousers: a little more).</summary>
        protected virtual float GripScale => 1f;
        /// <summary>(tests) false: no cap on a sudden kick of speed (the way before).</summary>
        public static bool SpeedCap = System.Environment.GetEnvironmentVariable("NO_SPEED_CAP") != "1";
        /// <summary>(tests) times a kick of speed was taken off.</summary>
        public static int SpeedCapped;

        protected virtual void FixedUpdate()
        {
            IgnorePileCollisions();
            if (!Occupied) { throttle = testThrottle; steer = testSteer; }
            if (rb.isKinematic) return;
            // (Dec 10 2026) parked with nobody in it and still: asleep, nothing to work out (see ParkSleep)
            if (!restLooked) { restLooked = true; rest = ParkSleep.For(this, rb, suspension); }
            if (rest != null && rest.Step(Mathf.Abs(throttle) < 0.01f && Mathf.Abs(steer) < 0.01f, suspension.Contacts == 0 || suspension.Touching > 0, Time.fixedDeltaTime)) return;
            suspension.Step();
            GroundPushBack();
            bool grounded = suspension.Contacts > 0 ? suspension.Touching > 0
                : Physics.Raycast(transform.position + Vector3.up * 0.3f, Vector3.down, groundCheck, ~0, QueryTriggerInteraction.Ignore);
            float target = (throttle >= 0f ? throttle * driveSpeed : throttle * reverseSpeed) * speedFactor;
            bool slowing = Mathf.Abs(target) < Mathf.Abs(speed) || target * speed < 0f;
            speed = Mathf.MoveTowards(speed, target, (slowing && brakeDecel > 0f ? brakeDecel : acceleration) * Time.fixedDeltaTime);
            if (!grounded) { suspension.ResetTrack(); return; }
            // tracks grip: set the velocity along the ground, keep what the springs/gravity do across it
            Vector3 n = suspension.Touching > 0 ? suspension.GroundNormal : Vector3.up;
            Vector3 fwd = Vector3.ProjectOnPlane(transform.forward, n).normalized;
            Vector3 v = rb.linearVelocity;
            float vn = Vector3.Dot(v, n);
            float grip = suspension.Grip;
            Vector3 want = suspension.Contacts > 0 ? suspension.TrackVelocity(v, fwd * speed, n, grip) : Vector3.Lerp(v, fwd * speed + n * vn, grip);
            if (RealPull.On)
            {
                want = RealPull.Limit(rb, this, v, want, fwd, n, DrivePower, !OnTyres, ExtraDriveWeight, resistForce, suspension.LastGround, grip, out var ps, suspension.HoldForce, suspension.gravityScale, GripScale);
                Pull = ps;
                suspension.HoldMu = ps.mu * RealPull.StaticGrip;
                suspension.Commit(want, n);
                // (held back: what it's asked for creeps up from where it really is, so letting go doesn't lurch it)
                float real = Vector3.Dot(want, fwd);
                SetBeltSlip(ps, target, real);
                if (ps.limited && Mathf.Abs(speed) > Mathf.Abs(real)) speed = Mathf.MoveTowards(speed, real, Mathf.Abs(speed - real) * 0.5f);
            }
            // (Dec 8 2026, "when pushing with the dozer blade i just got a weird speed glitch where i like speed up and flew like 20 meters
            // forward") ground changing under it (dirt landing in under its tracks, a wall of the cut caving in) can kick a machine out of
            // it at many times its top speed, and then only its grip slows it: 20 m. On its tracks or wheels on the ground it goes no faster
            // than it drives, and nothing throws it up off the ground faster than a hop
            if (SpeedCap)
            {
                float top = Mathf.Max(driveSpeed, reverseSpeed) * 1.3f + 1f, al = Vector3.Dot(want, fwd), up = Vector3.Dot(want, n);
                bool kicked = false;
                if (Mathf.Abs(al) > top) { want -= fwd * (al - Mathf.Sign(al) * top); kicked = true; }
                if (up > 2.5f) { want -= n * (up - 2.5f); kicked = true; }
                if (kicked && SpeedCapped++ % 50 == 0) Debug.Log($"[Drive] {name}: a kick of speed taken off ({al:0.0} m/s along, {up:0.0} up; it drives at {top:0.0} at most)");
            }
            rb.linearVelocity = want;
            float turnFactor = turnInPlace ? 1f : Mathf.Clamp(speed / 1.2f, -1f, 1f);
            if (!turnInPlace && Mathf.Abs(speed) < 0.05f) turnFactor = 0f;
            if (Mathf.Abs(steer) > 0.01f)
                rb.MoveRotation(rb.rotation * Quaternion.Euler(0f, steer * turnSpeed * turnFactor * Time.fixedDeltaTime, 0f));
            rb.angularVelocity = new Vector3(rb.angularVelocity.x, 0f, rb.angularVelocity.z);
        }

        void IgnorePileCollisions()
        {
            foreach (var p in DirtPile.All)
            {
                if (p == null || !ignoredPiles.Add(p.GetInstanceID())) continue;
                var pc = p.GetComponent<Collider>();
                if (pc == null) continue;
                foreach (var c in myColliders) if (c != null && !c.isTrigger) Physics.IgnoreCollision(c, pc, true);
            }
        }

        /// <summary>Height of the solid ground below a point (optionally counting dirt piles), ignoring this machine.</summary>
        protected float GroundBelow(Vector3 p, bool includePiles = false)
        {
            float best = float.NegativeInfinity;
            foreach (var h in Physics.RaycastAll(p + Vector3.up * 3f, Vector3.down, 12f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (h.collider.transform.IsChildOf(transform)) continue;
                if (!includePiles && h.collider.TryGetComponent<DirtPile>(out _)) continue;
                if (h.point.y > best) best = h.point.y;
            }
            return best;
        }

        protected static string Describe(IMaterialReceiver rec) => rec switch
        {
            DumpPickup t => $"{t.displayName}: {t.load.volume:0.00} / {t.capacity:0.0} m³",
            WashPlant w => $"Wash plant hopper: {w.hopper.volume:0.00} / {w.hopperSize.Value:0.#} m³",
            DirtPile p => $"Dirt pile ({p.load.volume:0.0} m³)",
            _ => "ground (makes a pile)",
        };

        protected static float Axis(KeyControl pos, KeyControl neg) => (pos.isPressed ? 1f : 0f) - (neg.isPressed ? 1f : 0f);
    }
}
