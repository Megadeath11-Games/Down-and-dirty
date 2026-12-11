using FPSBase.Core;
using FPSBase.Mining;
using UnityEngine;
using UnityEngine.InputSystem;

namespace FPSBase.Vehicles
{
    /// <summary>
    /// 3/4-ton pickup (the GMT400 starter truck) with a hydraulic dump box. Load it with the excavator, back up the wash plant ramp,
    /// raise the box to tip the load into the hopper.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public partial class DumpPickup : VehicleBase, IMaterialReceiver, IGrainCatch
    {
        [Header("Wheels (FL, FR, RL, RR)")]
        public WheelCollider[] wheels = new WheelCollider[4];
        public Transform[] wheelVisuals = new Transform[4];

        [Header("Drive")]
        public float motorTorque = 900f;     // per wheel, 4x4
        public float brakeTorque = 3500f;
        public float maxSteer = 32f;
        [Tooltip("An articulated hauler: the front frame swings at the hitch as it steers (the front wheels go with it).")]
        public FrameArticulation articulation;
        public float topSpeedKmh = 95f;
        [Tooltip("Has a transfer case: 2WD (rear) / 4-high / 4-low. Without one it's rear drive only.")]
        public bool transferCase;
        [Tooltip("4-low gear reduction: this much more torque at the wheels, top speed lowRangeTopKmh.")]
        public float lowRange = 2.6f;
        public float lowRangeTopKmh = 38f;

        public enum DriveMode { TwoHigh, FourHigh, FourLow }
        static readonly string[] DriveNames = { "2WD", "4-HIGH", "4-LOW" };
        public DriveMode driveMode = DriveMode.FourHigh;
        [Tooltip("Rear diff locked: both rear wheels turn together (one in the air or in mud doesn't steal the drive). Open: the wheel with the least grip gets it.")]
        public bool rearLocked;
        public void SetDrive(DriveMode m, bool locked) { driveMode = transferCase ? m : DriveMode.TwoHigh; rearLocked = locked; }

        [Header("Dump box")]
        public Transform bedPivot;           // hinge at the back of the box
        public Transform bedContents;        // dirt visual inside the box
        public Transform tailgatePour;       // where material leaves when tipping
        public Vector3 bedInnerSize = new Vector3(1.7f, 0.6f, 2.1f); // local to bedPivot's child "BedVolume"
        public BoxCollider bedVolume;
        public float capacity = 1.5f;        // m^3 (about 2 cubic yards)
        public float maxTilt = 50f;
        public float tiltSpeed = 12f;
        public float pourStartTilt = 28f;
        public float pourRate = 0.35f;       // m^3/s at full tilt
        [Tooltip("Seconds a full box takes to rush out with the tailgate fully open and the box all the way up.")]
        public float fullDumpSeconds = 4f;
        [Tooltip("Tailgate, hinged along its top edge: swings out as the load pushes on it.")]
        public Transform tailgate;
        public float tailgateMaxSwing = 75f;
        [Tooltip("How far the tailgate hangs down from its hinge (0: the box's full depth).")]
        public float tailgateHeight = 0f;

        /// <summary>How far the tailgate chains let it open: full dump, half, quarter, a crack to spread a thin even layer, latched shut.</summary>
        public static readonly float[] GateSettings = { 1f, 0.5f, 0.25f, 0.1f, 0f };
        static readonly string[] GateNames = { "FULL OPEN", "HALF", "QUARTER", "SPREAD (thin layer)", "LATCHED" };
        public int gateSetting;
        /// <summary>What the tailgate chains are set to, in words (the cab screen).</summary>
        public string GateName => GateNames[Mathf.Clamp(gateSetting, 0, GateNames.Length - 1)];
        float gateSwing, gateVel;
        /// <summary>(tests) how far the tailgate's swung out from the box (degrees), and how fast.</summary>
        public float GateSwing => gateSwing;
        public float GateSwingSpeed => gateVel;
        /// <summary>(tests) false: the tailgate opens on a set schedule with the box's tilt, as before, not hanging free by its own weight.</summary>
        public static bool GateSwingsFree = true;
        /// <summary>Volume poured out of the tailgate so far (m3).</summary>
        public float Poured { get; private set; }
        public float Tilt => tilt;
        public override float[] SavePose() => new[] { tilt };
        public override void LoadPose(float[] p) { if (p != null && p.Length >= 1) SetTilt(p[0]); }
        public void SetTilt(float deg) { tilt = Mathf.Clamp(deg, 0f, maxTilt); if (bedPivot != null) bedPivot.localRotation = Quaternion.Euler(-tilt, 0f, 0f); }

        public MaterialLoad load;
        [Tooltip("Low gears: how many times the engine's pull at a crawl (fading to 1x by about a third of top speed). Big trucks climb ramps on this.")]
        public float lowGearBoost = 1f;
        float tilt;
        Rigidbody rb;

        public float FreeSpace => Mathf.Max(0f, capacity - load.volume);

        public BoxCollider GrainCatchVolume => gBedOn ? null : bedVolume;   // (a grain box: the grains stay grains in it, see DumpPickupGrains.cs)
        public bool AcceptsAt(Vector3 worldPoint)
        {
            if (tilt > 8f || bedVolume == null || GooseneckFitted) return false;
            Vector3 l = bedVolume.transform.InverseTransformPoint(worldPoint) - bedVolume.center;
            Vector3 h = bedVolume.size * 0.5f;
            return Mathf.Abs(l.x) <= h.x && Mathf.Abs(l.z) <= h.z;
        }

        public void Receive(MaterialLoad l)
        {
            // another player runs this truck: the dirt goes into it on their game
            if (NetRemote && NetForwardLoad != null) { NetForwardLoad(this, l); return; }
            if (GrainReceive(l)) return;
            if (GrainBedWanted) gLoadCameAt = Time.time; // (it brings the grain window to the box: see GrainBedStep)
            load.Add(l); UpdateContents();
        }

        float netTilt = float.NaN, netGate;
        public override void NetWrite(System.IO.BinaryWriter w) { base.NetWrite(w); w.Write(tilt); w.Write(gateSwing); w.Write(gateSetting); NetIO.Write(w, load); w.Write(GooseneckFitted); }
        public override void NetRead(System.IO.BinaryReader r)
        {
            base.NetRead(r);
            netTilt = r.ReadSingle(); netGate = r.ReadSingle(); gateSetting = r.ReadInt32();
            var was = load; load = NetIO.ReadLoad(r);
            // their box tipped and the load went down: draw it pouring out of the tailgate here too
            if (was.volume - load.volume > 1e-4f && netTilt > pourStartTilt * 0.8f) { netSpill += was.volume - load.volume; netSpillMix = was; }
            bool goose = r.ReadBoolean();
            if (gooseneckBall != null && goose != gooseneckFitted) { gooseneckFitted = goose; gooseneckBall.SetActive(goose); PlaceGate(); }
        }
        protected override void NetShow(float dt)
        {
            if (float.IsNaN(netTilt)) return;
            SetTilt(NetIO.Ease(tilt, netTilt, dt));
            gateSwing = NetIO.Ease(gateSwing, netGate, dt);
            if (tailgate != null && !gateStowed) tailgate.localRotation = Quaternion.Euler(gateSwing, 0f, 0f); // swings out the back
            UpdateContents();
            RemoteGrainLook();
            NetWheels();
            if (FPSBase.Mining.DirtGrains.NetStreaming) netSpill = 0f; // (they send what really pours out: grains or clods)
            if (netSpill > 1e-5f && tailgatePour != null)
            {
                float give = Mathf.Min(netSpill, Mathf.Max(0.004f, netSpill * Mathf.Clamp01(dt * 6f)));
                netSpill -= give;
                Vector3 across = (bedPivot != null ? bedPivot.right : transform.right) * (Random.Range(-1f, 1f) * bedInnerSize.x * 0.45f);
                FPSBase.Mining.DirtGrains.PourVisual(tailgatePour.position + across, netSpillMix.Scaled(give / Mathf.Max(1e-4f, netSpillMix.volume)), transform);
            }
        }
        float netSpill; MaterialLoad netSpillMix;

        // another player drives it: its wheel physics is off here, so roll the wheels by how far it moves on screen
        float[] netSpin; Vector3 netLastPos; bool netHasPos;
        void NetWheels()
        {
            if (wheels == null || wheelVisuals == null || RidingTrailer) { netHasPos = false; return; }
            if (netSpin == null || netSpin.Length != wheels.Length) netSpin = new float[wheels.Length];
            Vector3 pos = transform.position;
            float moved = netHasPos ? Vector3.Dot(pos - netLastPos, transform.forward) : 0f;
            if (Mathf.Abs(moved) > Mathf.Max(3f, Time.deltaTime * 40f)) moved = 0f; // a teleport (tow / reposition), not driving
            netLastPos = pos; netHasPos = true;
            for (int i = 0; i < wheels.Length && i < wheelVisuals.Length; i++)
            {
                var w = wheels[i];
                if (w == null || wheelVisuals[i] == null) continue;
                netSpin[i] = Mathf.Repeat(netSpin[i] + moved / Mathf.Max(0.1f, w.radius) * Mathf.Rad2Deg, 360f);
                w.GetWorldPose(out Vector3 p, out _);
                Quaternion q = transform.rotation * Quaternion.Euler(netSpin[i], 0f, 0f);
                if (articulation != null && i < 2) Articulate(ref p, ref q, transform.rotation);
                wheelVisuals[i].SetPositionAndRotation(p, q * Quaternion.Euler(0f, 0f, 90f));
            }
        }
        /// <summary>Tests: how far wheel `i` has rolled on screen while another player drives (deg).</summary>
        public float NetWheelSpin(int i) => netSpin != null && i < netSpin.Length ? netSpin[i] : 0f;

        protected void Awake()
        {
            if (HullFit.Off) HullFit.Undo(gameObject);
            rb = GetComponent<Rigidbody>();
            rb.centerOfMass = new Vector3(0f, 0.35f, 0.2f);
            baseMass = rb.mass; baseCom = rb.centerOfMass;
            TuneSuspension();
            // the same fine wheel substeps at every speed: switching counts at 5 m/s made heavy-laden wheels lock up
            if (wheels != null && wheels.Length > 0 && wheels[0] != null) wheels[0].ConfigureVehicleSubsteps(5f, 12, 12);
            if (gooseneckBall != null) gooseneckBall.SetActive(gooseneckFitted);
            if (bedContents != null)
            {
                fullInner = bedInnerSize; fullCap = capacity; fullContentsZ = bedContents.localPosition.z;
                if (bedVolume != null) { fullVolC = bedVolume.center; fullVolS = bedVolume.size; }
                if (tidyTank != null) ApplyBed(tidyTankFitted);
            }
            PlaceGate();
            if (bedContents != null)
            {
                // the load rides in the bed as live clumps that shake about and slide out of the tailgate when tipped
                float h = bedInnerSize.y; // the real side walls: a load can heap above them and slosh over
                var hide = new System.Collections.Generic.List<Renderer>(bedContents.GetComponentsInChildren<Renderer>(true));
                if (bedMound != null) hide.AddRange(bedMound.GetComponentsInChildren<Renderer>(true));
                var cc = ClumpContainer.Attach(gameObject, bedContents.parent,
                    new Vector3(bedContents.localPosition.x, 0.05f + h * 0.5f, bedContents.localPosition.z), new Vector3(bedInnerSize.x, h, bedInnerSize.z), capacity,
                    () => load, () => null, () => tailgatePour != null ? tailgatePour.position : transform.position - transform.forward * 3f, hide.ToArray());
                cc.takeOut = v => load.Take(v);
                cc.holdCos = Mathf.Cos(pourStartTilt * Mathf.Deg2Rad); // rocks slide out once the box tips past the pour angle
                clumps = cc;
            }
            UpdateContents();
            AddTyreBodies();
        }

        // ------------------------------------------------------------------ suspension, the load's weight, the drive

        /// <summary>Tests: off = the old short, stiff suspension (30 cm of travel), the load weighing nothing and rear drive only.</summary>
        public static bool RideTuning = true;
        /// <summary>A load's weight (kg per m3 of dirt in the box).</summary>
        public static float LoadDensity = 1500f;
        float baseMass; Vector3 baseCom; float[] springPerKg;

        /// <summary>
        /// (Nov 27 2026, "no suspension travel, stuck very easy") real travel: half a metre or more instead of 30 cm, a
        /// quarter of it each way at rest, on softer springs (about 1 Hz) damped a little under half critical, so a wheel
        /// follows the ground down into a dip instead of hanging in the air. The wheels rest where they did (the mounts move
        /// up by the extra droop), so beds, decks and hitches line up as before.
        /// </summary>
        void TuneSuspension()
        {
            if (!RideTuning || wheels == null || wheels.Length == 0) return;
            int n = 0; foreach (var w in wheels) if (w != null) n++;
            if (n == 0) return;
            float per = rb.mass / n;
            float travel = Mathf.Lerp(0.5f, 0.66f, Mathf.InverseLerp(3000f, 48000f, rb.mass));
            springPerKg = new float[wheels.Length];
            for (int i = 0; i < wheels.Length; i++)
            {
                var w = wheels[i];
                if (w == null || w.suspensionDistance >= travel - 1e-3f) continue;
                float rest0 = w.suspensionDistance * (1f - w.suspensionSpring.targetPosition);
                const float target = 0.5f;
                float rest = travel * (1f - target);
                w.center += Vector3.up * (rest - rest0);
                w.suspensionDistance = travel;
                float k = per * 9.81f * 4.5f;
                w.suspensionSpring = new JointSpring { spring = k, damper = 2f * 0.45f * Mathf.Sqrt(k * per), targetPosition = target };
                springPerKg[i] = 4.5f * 9.81f;
            }
        }

        float massShown = -1f;
        /// <summary>
        /// The load weighs what it would (the box's dirt was weightless: a full truck drove and pulled like an empty one, and
        /// had no more grip on its back wheels): the truck's mass is its own plus the load's, the centre of mass moves back over
        /// the box with it, and the springs stiffen in step so a full truck sits at the same height.
        /// </summary>
        void LoadWeight()
        {
            if (!RideTuning || rb == null || rb.isKinematic || baseMass <= 0f) return;
            float lm = Mathf.Max(0f, load.volume) * LoadDensity;
            float m = baseMass + lm;
            if (massShown >= 0f && Mathf.Abs(m - massShown) < baseMass * 0.01f) return;
            massShown = m;
            rb.mass = m;
            Vector3 box = baseCom;
            if (bedVolume != null) { box = transform.InverseTransformPoint(bedVolume.transform.TransformPoint(bedVolume.center)); box.x = 0f; }
            rb.centerOfMass = Vector3.Lerp(baseCom, box, lm / m);
            if (springPerKg == null) return;
            int n = 0; foreach (var w in wheels) if (w != null) n++;
            float per = m / Mathf.Max(1, n);
            for (int i = 0; i < wheels.Length; i++)
            {
                var w = wheels[i];
                if (w == null || i >= springPerKg.Length || springPerKg[i] <= 0f) continue;
                float k = per * springPerKg[i];
                var sp = w.suspensionSpring; sp.spring = k; sp.damper = 2f * 0.45f * Mathf.Sqrt(k * per); w.suspensionSpring = sp;
            }
        }
        /// <summary>The truck's own mass, empty (kg).</summary>
        public float EmptyMass => baseMass > 0f ? baseMass : (rb != null ? rb.mass : 0f);

        // ------------------------------------------------------------------ tyres you can stand on a ledge with

        /// <summary>
        /// Tests: each tyre is a solid body too (off: the old way, held up only by the wheel's ray down from the middle
        /// of the tyre, so one with half its tread still on a ledge dropped straight off it).
        /// </summary>
        public static bool TyreBodies = true;
        static PhysicsMaterial slick;
        static readonly System.Collections.Generic.Dictionary<int, Mesh> tyreMeshes = new();
        /// <summary>The solid tyre shapes (for the test).</summary>
        public MeshCollider[] TyreSupports { get; private set; }

        /// <summary>
        /// A solid tyre round each wheel, a little smaller than it (so on the ground the wheel does the work and the tyre
        /// never drags), at the wheel's resting height. Off the edge of a deck with part of its tread still on it, the
        /// wheel's ray finds nothing but the tyre sits on the edge and holds the truck up. Slick, so it never brakes it.
        /// </summary>
        void AddTyreBodies()
        {
            if (!TyreBodies || wheels == null || TyreSupports != null) return;
            if (slick == null) slick = new PhysicsMaterial("Tyre Support") { dynamicFriction = 0f, staticFriction = 0f, bounciness = 0f, frictionCombine = PhysicsMaterialCombine.Minimum, bounceCombine = PhysicsMaterialCombine.Minimum };
            var list = new System.Collections.Generic.List<MeshCollider>();
            treadW = new float[wheels.Length]; treadOff = new float[wheels.Length]; treadC0 = new Vector3[wheels.Length];
            for (int i = 0; i < wheels.Length; i++)
            {
                var w = wheels[i];
                if (w == null) continue;
                float width = TyreWidth(i, w);
                treadW[i] = width; treadC0[i] = w.center;
                var go = new GameObject("Tyre Support");
                go.layer = w.gameObject.layer;
                go.transform.SetParent(w.transform, false);
                float rest = w.suspensionDistance * (1f - w.suspensionSpring.targetPosition);
                go.transform.localPosition = w.center - Vector3.up * rest;
                var mc = go.AddComponent<MeshCollider>();
                mc.sharedMesh = TyreMesh(w.radius * 0.88f, width);
                mc.convex = true;
                mc.sharedMaterial = slick;
                list.Add(mc);
            }
            TyreSupports = list.ToArray();
        }

        float[] treadW, treadOff; Vector3[] treadC0;

        /// <summary>Parked: the ground under its wheels (from the first wheel to the last, side to side) holds.</summary>
        protected override bool ParkFootprint(out Vector3 min, out Vector3 max)
        {
            min = max = default;
            if (wheels == null) return false;
            bool any = false;
            for (int i = 0; i < wheels.Length; i++)
            {
                var w = wheels[i];
                if (w == null) continue;
                float rest = w.suspensionDistance * (1f - w.suspensionSpring.targetPosition);
                Vector3 c = transform.InverseTransformPoint(w.transform.TransformPoint(w.center - Vector3.up * rest));
                float hw = (treadW != null && i < treadW.Length && treadW[i] > 0f ? treadW[i] : 0.4f) * 0.5f;
                Vector3 a = c - new Vector3(hw, w.radius, w.radius), b = c + new Vector3(hw, w.radius, w.radius);
                if (!any) { min = a; max = b; any = true; } else { min = Vector3.Min(min, a); max = Vector3.Max(max, b); }
            }
            return any;
        }
        static readonly RaycastHit[] treadHits = new RaycastHit[12];
        /// <summary>How far each wheel stands off its middle, along the axle, onto the part of its tread with ground under it (m, for the test).</summary>
        public float TreadOffset(int i) => treadOff != null && i < treadOff.Length ? treadOff[i] : 0f;

        /// <summary>
        /// A wheel stands on the highest ground under any part of its tread, not just under its middle: with the middle
        /// past the edge of a ledge and the inner half still on it, it's held up by (and grips on) that inner half.
        /// (The wheel's contact moves over to that part of the tread; the tyre is still drawn where it is.)
        /// </summary>
        void TreadStep()
        {
            if (!TyreBodies || treadW == null || rb == null || rb.isKinematic) return;
            for (int i = 0; i < wheels.Length && i < treadW.Length; i++)
            {
                var w = wheels[i];
                if (w == null || treadW[i] <= 0f) continue;
                Vector3 up = w.transform.up, axle = w.transform.right;
                Vector3 mid = w.transform.TransformPoint(treadC0[i]);
                float reach = w.radius + w.suspensionDistance + 0.15f;
                // the ground under five spots across the tread (distance down: smaller is higher)
                float best = float.MaxValue, bestOff = 0f, cur = float.MaxValue, middle = float.MaxValue;
                for (int k = 0; k < 5; k++)
                {
                    // (from the middle outwards, so the middle, then the spots nearest it, win a tie)
                    int j = k == 0 ? 0 : (k + 1) / 2 * (k % 2 == 1 ? -1 : 1);
                    float off = treadW[i] * 0.2f * j;
                    float d = TreadRay(mid + axle * off + up * 0.1f, -up, reach + 0.1f);
                    if (j == 0) middle = d;
                    if (Mathf.Abs(off - treadOff[i]) < 1e-3f) cur = d;
                    if (d < best - 0.02f) { best = d; bestOff = off; }
                }
                float want;
                if (best == float.MaxValue || middle <= best + (treadOff[i] != 0f ? 0.05f : 0.1f)) want = 0f; // the middle's on the ground (bumps and all): as normal
                else if (cur <= best + 0.03f) want = treadOff[i];                       // where it stands is as good: no hunting about
                else want = bestOff;                                                    // the middle's off the edge: onto the part that's on
                if (Mathf.Abs(want - treadOff[i]) > 1e-4f)
                {
                    treadOff[i] = want;
                    w.center = treadC0[i] + Vector3.right * want;
                }
            }
        }

        float TreadRay(Vector3 from, Vector3 dir, float len)
        {
            int n = Physics.RaycastNonAlloc(from, dir, treadHits, len, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            for (int k = 0; k < n; k++)
            {
                var c = treadHits[k].collider;
                if (c == null || c.attachedRigidbody == rb) continue;
                if (treadHits[k].distance < best) best = treadHits[k].distance;
            }
            return best;
        }

        /// <summary>How wide the tyre is across (m): from its model, along the axle.</summary>
        float TyreWidth(int i, WheelCollider w)
        {
            var vis = wheelVisuals != null && i < wheelVisuals.Length ? wheelVisuals[i] : null;
            var mf = vis != null ? vis.GetComponentInChildren<MeshFilter>() : null;
            if (mf == null || mf.sharedMesh == null) return Mathf.Max(0.2f, w.radius * 0.6f);
            // (the model's thinnest way across: a tyre is narrower than it is tall, whichever way the model is turned yet)
            Vector3 s = Vector3.Scale(mf.sharedMesh.bounds.size, mf.transform.lossyScale);
            float width = Mathf.Min(Mathf.Abs(s.x), Mathf.Min(Mathf.Abs(s.y), Mathf.Abs(s.z)));
            return Mathf.Clamp(width, 0.15f, w.radius * 1.6f);
        }

        /// <summary>A plain 16-sided cylinder along x: the solid tyre.</summary>
        static Mesh TyreMesh(float r, float width)
        {
            int key = Mathf.RoundToInt(r * 100f) * 1000 + Mathf.RoundToInt(width * 100f);
            if (tyreMeshes.TryGetValue(key, out var m) && m != null) return m;
            const int n = 16;
            var v = new Vector3[n * 2];
            for (int k = 0; k < n; k++)
            {
                float a = k * Mathf.PI * 2f / n;
                float y = Mathf.Cos(a) * r, z = Mathf.Sin(a) * r;
                v[k] = new Vector3(-width * 0.5f, y, z);
                v[k + n] = new Vector3(width * 0.5f, y, z);
            }
            var t = new System.Collections.Generic.List<int>();
            for (int k = 0; k < n; k++)
            {
                int a = k, b = (k + 1) % n;
                t.AddRange(new[] { a, b, b + n, a, b + n, a + n });
                if (k > 0 && k < n - 1) { t.AddRange(new[] { 0, b, a }); t.AddRange(new[] { n, a + n, b + n }); }
            }
            m = new Mesh { name = "Tyre Support", vertices = v, triangles = t.ToArray() };
            m.RecalculateBounds();
            tyreMeshes[key] = m;
            return m;
        }

        // ------------------------------------------------------------------ tidy tank (diesel transfer tank at the front of the bed)

        [Header("Tidy tank (front of the bed, can be taken out)")]
        public FuelTank tidyTank;
        [Tooltip("Bed length the tank takes up (m).")]
        public float tidyTankLength = 0.68f;
        public bool tidyTankFitted = true;
        Vector3 fullInner, fullVolC, fullVolS; float fullCap, fullContentsZ;
        ClumpContainer clumps;

        public bool TidyTankFitted => tidyTank != null && tidyTankFitted;

        [Header("Gooseneck ball (in the bed floor, just ahead of the rear axle)")]
        public GameObject gooseneckBall;
        public bool gooseneckFitted;
        public bool GooseneckFitted => gooseneckBall != null && gooseneckFitted;
        Hitch GooseHitch => gooseneckBall != null ? gooseneckBall.GetComponentInChildren<Hitch>(true) : null;

        /// <summary>Fit or take out the gooseneck ball. Fitting needs an empty box, down; taking it out needs nothing hitched to it.</summary>
        public bool SetGooseneck(bool fit)
        {
            if (gooseneckBall == null) return false;
            if (fit && (!load.IsEmpty || tilt > 1f)) return false;
            if (!fit && GooseHitch != null && GooseHitch.Attached != null) return false;
            gooseneckFitted = fit;
            gooseneckBall.SetActive(fit);
            PlaceGate();
            return true;
        }

        // (Dec 2026, "the goose neck hits the tail gate") with the gooseneck ball in the box the tailgate is off its hinges and
        // strapped down flat on the floor at the back of the box: the trailer's neck comes in over the back of the box, right
        // through where the gate hung. (Not stood up at the front: with the tidy tank in there's a hand's width between it and
        // the neck's nose, which swings as the truck turns.) It's hung again when the ball comes out.
        bool gateStowed, gateHomeKnown; Vector3 gateHomePos; Quaternion gateHomeRot; GameObject gateStraps; Bounds gateBox;
        /// <summary>The tailgate is off its hinges and strapped in at the front of the box (the gooseneck ball is fitted).</summary>
        public bool GateStowed => gateStowed;
        /// <summary>(tests) the tailgate's own box in its hinge's frame, and where its hinge is when it hangs on the box (world).</summary>
        public Bounds GateBox => gateBox;
        public Vector3 GateHungAt => tailgate != null && tailgate.parent != null && gateHomeKnown ? tailgate.parent.TransformPoint(gateHomePos) : Vector3.zero;
        public Quaternion GateHungRot => tailgate != null && tailgate.parent != null && gateHomeKnown ? tailgate.parent.rotation * gateHomeRot : Quaternion.identity;
        void PlaceGate()
        {
            if (tailgate == null || tailgate.parent == null || gooseneckBall == null) return;
            if (!gateHomeKnown)
            {
                gateHomePos = tailgate.localPosition; gateHomeRot = tailgate.localRotation; gateHomeKnown = true;
                // the gate's own size, in its hinge's frame
                bool any = false;
                foreach (var mf in tailgate.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (mf.sharedMesh == null) continue;
                    var mb = mf.sharedMesh.bounds;
                    for (int i = 0; i < 8; i++)
                    {
                        Vector3 c = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f));
                        Vector3 l = tailgate.InverseTransformPoint(mf.transform.TransformPoint(c));
                        if (!any) { gateBox = new Bounds(l, Vector3.zero); any = true; } else gateBox.Encapsulate(l);
                    }
                }
                if (!any) gateBox = new Bounds(new Vector3(0f, -0.25f, 0f), new Vector3(1.4f, 0.5f, 0.06f));
            }
            gateStowed = GooseneckFitted;
            if (!gateStowed)
            {
                tailgate.localPosition = gateHomePos; tailgate.localRotation = gateHomeRot * Quaternion.Euler(gateSwing, 0f, 0f);
                if (gateStraps != null) gateStraps.SetActive(false);
                return;
            }
            gateSwing = 0f; gateVel = 0f;
            var par = tailgate.parent;
            // the box's floor and its back end, in the frame the gate hangs in
            float floorY = gateHomePos.y - Mathf.Max(0.3f, gateBox.size.y), rearZ = gateHomePos.z;
            if (bedVolume != null)
            {
                Vector3 low = par.InverseTransformPoint(bedVolume.transform.TransformPoint(bedVolume.center - new Vector3(0f, bedVolume.size.y * 0.5f, bedVolume.size.z * 0.5f)));
                floorY = low.y + 0.03f; rearZ = low.z;
            }
            // laid down on its inside face, its bottom edge toward the cab: how far its steel reaches down and back from its hinge
            Quaternion lie = gateHomeRot * Quaternion.Euler(-90f, 0f, 0f);
            float minY = float.MaxValue, minZ = float.MaxValue;
            for (int i = 0; i < 8; i++)
            {
                Vector3 c = gateBox.center + Vector3.Scale(gateBox.extents, new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f));
                Vector3 q = lie * Vector3.Scale(c, tailgate.localScale);
                minY = Mathf.Min(minY, q.y); minZ = Mathf.Min(minZ, q.z);
            }
            tailgate.localRotation = lie;
            tailgate.localPosition = new Vector3(gateHomePos.x, floorY - minY, rearZ + 0.03f - minZ);
            if (gateStraps == null)
            {
                gateStraps = new GameObject("Tailgate straps");
                gateStraps.transform.SetParent(tailgate, false);
                var sh = Shader.Find("HDRP/Lit");
                Material mat = sh != null ? new Material(sh) { name = "Tailgate strap" } : null;
                if (mat != null) { mat.SetColor("_BaseColor", new Color(0.85f, 0.55f, 0.08f)); mat.color = new Color(0.85f, 0.55f, 0.08f); mat.SetFloat("_Smoothness", 0.2f); }
                void Band(Vector3 c, Vector3 s)
                {
                    var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    var gc = g.GetComponent<Collider>(); if (gc != null) { gc.enabled = false; Destroy(gc); }
                    g.name = "Strap"; g.transform.SetParent(gateStraps.transform, false);
                    g.transform.localPosition = c; g.transform.localScale = s;
                    if (mat != null) g.GetComponent<MeshRenderer>().sharedMaterial = mat;
                }
                // two ratchet straps over it, down to the floor each end
                Vector3 bc = gateBox.center, bs = gateBox.size;
                foreach (int sd in new[] { -1, 1 }) Band(new Vector3(bc.x + sd * bs.x * 0.28f, bc.y, bc.z), new Vector3(0.05f, bs.y + 0.14f, bs.z + 0.016f));
            }
            gateStraps.SetActive(true);
        }

        /// <summary>Fit or take out the tidy tank (only with the bed empty and down). Returns false if it can't.</summary>
        public bool SetTidyTank(bool fit)
        {
            if (tidyTank == null || !load.IsEmpty || tilt > 1f) return false;
            ApplyBed(fit);
            UpdateContents();
            return true;
        }

        void ApplyBed(bool fit)
        {
            tidyTankFitted = fit;
            if (tidyTank != null) tidyTank.gameObject.SetActive(fit);
            float cut = fit ? tidyTankLength + 0.05f : 0f;
            bedInnerSize = new Vector3(fullInner.x, fullInner.y, Mathf.Max(0.5f, fullInner.z - cut));
            gatePlaceAfterBed = true;
            capacity = fullCap * bedInnerSize.z / fullInner.z;
            var p = bedContents.localPosition; p.z = fullContentsZ - cut * 0.5f; bedContents.localPosition = p;
            if (bedVolume != null) { bedVolume.center = fullVolC - new Vector3(0f, 0f, cut * 0.5f); bedVolume.size = fullVolS - new Vector3(0f, 0f, cut); }
            if (clumps != null)
                clumps.Reshape(new Vector3(bedContents.localPosition.x, 0.05f + bedInnerSize.y * 0.5f, bedContents.localPosition.z), bedInnerSize, capacity);
            // (the tank in or out with the gate strapped up front: the gate stands behind the tank, or back at the headboard)
            if (gatePlaceAfterBed && gateHomeKnown) PlaceGate();
        }
        bool gatePlaceAfterBed;

        protected override void ExtraOptions(System.Collections.Generic.List<InteractOption> list)
        {
            if (gooseneckBall != null)
            {
                bool empty = load.IsEmpty && tilt < 1f && !Occupied && !NetRemoteDriven;
                if (!GooseneckFitted)
                    list.Add(new InteractOption { label = "Fit the gooseneck ball   (for gooseneck trailers: locks the dump box down, the tailgate comes off and is strapped down in the box)", enabled = empty,
                        note = !load.IsEmpty ? "empty the dump box first" : tilt >= 1f ? "lower the dump box first" : "someone's in the truck",
                        run = p => { if (SetGooseneck(true)) GameUI.Toast("Gooseneck ball fitted in the bed, tailgate off and strapped down in the box: back up under a gooseneck trailer's coupler"); } });
                else
                {
                    bool hooked = GooseHitch != null && GooseHitch.Attached != null;
                    list.Add(new InteractOption { label = "Take the gooseneck ball out   (dump box free again, tailgate back on)", enabled = !hooked && !Occupied,
                        note = hooked ? "unhitch the gooseneck trailer first" : "someone's in the truck",
                        run = p => { if (SetGooseneck(false)) GameUI.Toast("Gooseneck ball out, tailgate hung again: the dump box works again"); } });
                }
            }
            if (tidyTank == null) return;
            bool can = load.IsEmpty && tilt < 1f && !Occupied && !NetRemoteDriven;
            string note = !load.IsEmpty ? "empty the dump box first" : tilt >= 1f ? "lower the dump box first" : "someone's in the truck";
            list.Add(tidyTankFitted
                ? new InteractOption { label = $"Take the tidy tank out   (whole bed for dirt: {fullCap:0.0} m³)", enabled = can, note = note,
                    run = p => { if (SetTidyTank(false)) GameUI.Toast($"Tidy tank unstrapped and set aside: the dump box holds {capacity:0.0} m³"); } }
                : new InteractOption { label = $"Fit the tidy tank   ({tidyTank.capacity:0} L of diesel for your machines, box {fullCap * Mathf.Max(0.5f, fullInner.z - tidyTankLength - 0.05f) / fullInner.z:0.0} m³)", enabled = can, note = note,
                    run = p => { if (SetTidyTank(true)) GameUI.Toast($"Tidy tank strapped in ({tidyTank.liters:0}/{tidyTank.capacity:0} L): park by a machine and look at it to refuel it"); } });
        }

        protected override void DriveUpdate(float dt)
        {
            if (vehicleCamera != null) vehicleCamera.AllowMouse = true;

            float tiltIn = Controls.Axis(GameAction.BoxUp, GameAction.BoxDown);
            if (!HasFuel) tiltIn = Mathf.Min(tiltIn, 0f); // box can always come down (gravity)
            if (GooseneckFitted)
            {
                if (Controls.Pressed(GameAction.BoxUp)) GameUI.Toast("Dump box locked: the gooseneck ball is fitted (take it out from the truck's menu)");
                tiltIn = Mathf.Min(tiltIn, 0f);
            }
            SetTilt(tilt + tiltIn * tiltSpeed * CabTuning.TruckHoist * CabTuning.Speed(this) * dt); // (the cab screen's sensitivity and work mode)
            if (Controls.Pressed(GameAction.Tailgate))
            {
                gateSetting = (gateSetting + 1) % GateSettings.Length;
                GameUI.Toast($"Tailgate: {GateNames[gateSetting]}");
            }
            DumpStep(dt);
            if (transferCase && Controls.Pressed(GameAction.TransferCase))
            {
                driveMode = (DriveMode)(((int)driveMode + 1) % 3);
                GameUI.Toast(driveMode == DriveMode.TwoHigh ? "2WD: rear wheels only (fastest, least grip)"
                    : driveMode == DriveMode.FourHigh ? "4-HIGH: all four wheels"
                    : $"4-LOW: all four wheels, {lowRange:0.0}x the pull, top speed {lowRangeTopKmh:0} km/h (hills, mud, heavy trailers)");
            }
            if (Controls.Pressed(GameAction.DiffLock))
            {
                rearLocked = !rearLocked;
                GameUI.Toast(rearLocked ? "Rear diff LOCKED: both rear wheels pull together" : "Rear diff open");
            }

            float throttle = Controls.Axis(GameAction.DriveForward, GameAction.DriveBack);
            cab.wheel = Controls.Axis(GameAction.SteerRight, GameAction.SteerLeft);
            cab.pedalR = Mathf.Max(0f, throttle);
            cab.pedalL = Mathf.Max(0f, -throttle);
            cab.right = new Vector2(0f, -tiltIn); // dump box lever
            workAmount = Mathf.Abs(throttle) + Mathf.Abs(tiltIn) * 0.5f;
            hydraulicAmount = Mathf.Abs(tiltIn) * (tilt > 0.01f && tilt < maxTilt - 0.01f ? 1f : 0.3f);
            ApplyDrive(HasFuel ? throttle : 0f, Controls.Axis(GameAction.SteerRight, GameAction.SteerLeft), Controls.Held(GameAction.Handbrake));
        }

        // nobody in the cab: the box stays where it was left and keeps emptying
        protected override void IdleUpdate(float dt)
        {
            DumpStep(dt);
            // (Dec 10 2026) parked with nobody in it, its box down and still: asleep, its wheels left as they are (see ParkSleep)
            if (!restLooked) { restLooked = true; rest = ParkSleep.For(this, rb, wheels); }
            if (rest != null && rest.Step(Mathf.Abs(testThrottle) < 0.01f && Mathf.Abs(testSteer) < 0.01f && !testCoast && tilt < 0.01f, AnyWheelDown(), dt)) return;
            ApplyDrive(testThrottle, testSteer, Mathf.Abs(testThrottle) < 0.01f && !testCoast);
        }
        ParkSleep rest; bool restLooked;
        /// <summary>Asleep where it was left (see ParkSleep).</summary>
        public bool ParkedAsleep => rest != null && rest.Sleeping;
        bool AnyWheelDown() { foreach (var w in wheels) if (w != null && w.isGrounded) return true; return false; }
        float testThrottle, testSteer;
        public override bool AutoDriven => !Occupied && (Mathf.Abs(testThrottle) > 0.01f || Mathf.Abs(testSteer) > 0.01f);
        /// <summary>Tests: steer with nobody in the cab (-1 left … 1 right).</summary>
        public void TestSteer(float steer) => testSteer = steer;
        /// <summary>Automated tests: drive with nobody in the cab.</summary>
        public void TestDrive(float throttle) { testThrottle = throttle; testCoast = false; }
        /// <summary>Tests: off the gas with nobody in it, without the parked handbrake (like a driver coasting).</summary>
        public void TestCoast() { testThrottle = 0f; testCoast = true; }
        bool testCoast;

        /// <summary>
        /// Tipping: once the box is steep enough the load slides back against the tailgate, which swings open as far
        /// as its setting lets it. The flow is set by the box angle and how far the gate is open, and it leaves along
        /// the whole width of the gate, so a cracked gate while driving lays down an even strip (gravel on a road).
        /// </summary>
        Vector3 lastPourAt; bool pourTrail;

        /// <summary>
        /// (Nov 29 2026, "when dumping with any truck the tailgate doesn't follow gravity if its unlatched it should swing like a real loose
        /// tailgate slowly open") an unlatched gate is a heavy plate hanging from its top hinge: it swings to hang plumb as the box tips, slow
        /// to start (its weight), past it a little and back, damped by the hinge, and comes to rest against the box or at the end of its chains
        /// with a clank. The load sliding back against it shoves it open further; a bump or a stop on the road rocks it. Latched it doesn't move
        /// </summary>
        void GateHang(float gate, bool flowing, float dt)
        {
            float lim = gate * tailgateMaxSwing;
            if (lim <= 0.01f) { gateSwing = Mathf.MoveTowards(gateSwing, 0f, 120f * dt); gateVel = 0f; return; }
            // which way is down, in the hinge's frame: the gate (its +x swing turns its bottom out the back, to -z) hangs plumb at this angle
            Vector3 gl = tailgate.parent.InverseTransformDirection(Vector3.down);
            float plumb = Mathf.Atan2(-gl.z, -gl.y) * Mathf.Rad2Deg;
            // (a plate on its top edge: ω² = 3g / 2L)
            float hang = tailgateHeight > 0.05f ? tailgateHeight : Mathf.Max(0.4f, bedInnerSize.y);
            float k = 1.5f * Physics.gravity.magnitude / hang;
            float acc = k * Mathf.Sin((plumb - gateSwing) * Mathf.Deg2Rad) * Mathf.Rad2Deg;
            // (the truck's own lurches: braking or a stop swings it out the back, speeding up shuts it)
            if (gateRb == null) gateRb = GetComponent<Rigidbody>();
            if (gateRb != null && !gateRb.isKinematic)
            {
                Vector3 a = (gateRb.linearVelocity - gatePrevVel) / Mathf.Max(1e-3f, dt); gatePrevVel = gateRb.linearVelocity;
                float along = Vector3.Dot(Vector3.ClampMagnitude(a, 15f), tailgate.parent.forward);
                acc += k * (-along / Physics.gravity.magnitude) * Mathf.Cos(gateSwing * Mathf.Deg2Rad) * Mathf.Rad2Deg * 0.5f;
            }
            // (the load leaning on it, sliding back as the box tips: a steady shove out)
            if (flowing) acc += k * 0.35f * Mathf.Rad2Deg * Mathf.Clamp01(load.volume / Mathf.Max(0.1f, capacity) * 2f);
            acc -= 2.2f * gateVel; // (the hinge pins: rusty, a slow heavy swing that settles)
            gateVel += acc * dt;
            gateSwing += gateVel * dt;
            if (gateSwing < 0f) { gateSwing = 0f; if (gateVel < 0f) gateVel = -gateVel * 0.2f; }       // (against the box)
            if (gateSwing > lim) { gateSwing = lim; if (gateVel > 0f) gateVel = -gateVel * 0.15f; }    // (the chains snap tight)
        }
        Vector3 gatePrevVel; Rigidbody gateRb;

        void DumpStep(float dt)
        {
            float gate = GateSettings[Mathf.Clamp(gateSetting, 0, GateSettings.Length - 1)];
            bool flowing = tilt > pourStartTilt && !load.IsEmpty && gate > 0f;
            // the gate hangs from its top hinge: the load pushes it open when tipped, it swings shut as the box comes down
            if (GateSwingsFree && tailgate != null && tailgate.parent != null) GateHang(gate, flowing, dt);
            else
            {
                float want = tilt > pourStartTilt * 0.6f ? gate * tailgateMaxSwing * Mathf.Clamp01((tilt - pourStartTilt * 0.6f) / 12f) : 0f;
                gateSwing = Mathf.MoveTowards(gateSwing, want, 90f * dt);
            }
            if (tailgate != null && !gateStowed) tailgate.localRotation = Quaternion.Euler(gateSwing, 0f, 0f); // swings out the back
            GrainVisuals();
            if (gBedOn) { pourTrail = false; return; }   // grains: the load slides out by itself
            if (!flowing || tailgatePour == null) { pourTrail = false; return; }
            float f = Mathf.InverseLerp(pourStartTilt, maxTilt, tilt);
            // a fully unlatched gate lets the whole load rush out in a few seconds, like a real dump truck
            float rate = Mathf.Max(pourRate, capacity / Mathf.Max(0.5f, fullDumpSeconds) / 1.25f);
            var pour = load.Take(rate * (0.25f + f) * Mathf.Pow(gate, 1.2f) * dt);
            if (pour.IsEmpty) return;
            Poured += pour.volume;
            // out along the gate's width, and along the ground the gate went over since last frame: in pieces, a random
            // spot across the gate each. (All of a frame's pour in one spot, on a slow frame the truck had gone a hand's
            // width or more and a cracked gate laid lumps with bare gaps between instead of an even strip.)
            Vector3 at = tailgatePour.position, side = bedPivot != null ? bedPivot.right : transform.right;
            Vector3 from = pourTrail && (at - lastPourAt).sqrMagnitude < 4f ? lastPourAt : at;
            lastPourAt = at; pourTrail = true;
            int n = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max((at - from).magnitude / 0.12f, pour.volume / 0.00035f)), 1, 8); // (a third of a litre a clod at most: on a slow frame, more clods, not bigger ones)
            float r = clumps != null ? clumps.ClumpRadius : 0f;
            for (int k = 0; k < n; k++)
            {
                var part = k == n - 1 ? pour : pour.Take(pour.volume / (n - k));
                if (part.IsEmpty) continue;
                Vector3 across = side * (Random.Range(-1f, 1f) * bedInnerSize.x * 0.45f);
                MaterialTransfer.Pour(Vector3.Lerp(from, at, (k + 0.5f) / n) + across, part, transform, r);
            }
            UpdateContents();
        }

        float lastThrottle; bool lastBraking, lastHandbrake;
        protected override bool DriveInput => Mathf.Abs(lastThrottle) > 0.05f;
        public override int BrakePedal => lastBraking || lastHandbrake ? 1 : 0;

        /// <summary>
        /// The firmer front end (on for every truck; off only for the tests' comparison): the steering winds on
        /// over a moment instead of snapping to full lock, keeps more of its lock at speed, and the front tyres bite
        /// harder the faster it goes. Pushed too hard it still slides, it just turns in first.
        /// </summary>
        public static bool FirmSteering = true;
        float steerNow;
        float[] sideGrip;

        protected void ApplyDrive(float throttle, float steer, bool handbrake)
        {
            TreadStep();
            LoadWeight();
            lastThrottle = throttle;
            float speed = Vector3.Dot(rb.linearVelocity, transform.forward);
            float kmh = Mathf.Abs(speed) * 3.6f;
            float fast = Mathf.Clamp01(kmh / Mathf.Max(1f, topSpeedKmh));
            if (FirmSteering)
            {
                // (quick at a crawl, steadier at speed: a full swing of the wheel takes a moment on the road)
                float rate = Mathf.Lerp(4f, 1.8f, fast) * CabTuning.TruckSteer; // (the cab screen's steering sensitivity)
                steerNow = Mathf.MoveTowards(steerNow, steer, rate * Time.deltaTime * (Mathf.Abs(steer) < Mathf.Abs(steerNow) ? 1.6f : 1f));
                steer = steerNow;
            }
            else if (Mathf.Abs(CabTuning.TruckSteer - 1f) > 0.01f) steer = steerNow = Mathf.MoveTowards(steerNow, steer, 5f * CabTuning.TruckSteer * Time.deltaTime);   // (set slower or quicker on the cab screen; as it came, the wheel follows the stick at once)
            else steerNow = steer;
            float steerAngle = steer * maxSteer * Mathf.Lerp(1f, FirmSteering ? 0.42f : 0.35f, fast);
            // the front tyres' side grip: more of it as the speed comes up (it's what turns a truck in at speed)
            if (sideGrip == null || sideGrip.Length != wheels.Length)
            {
                sideGrip = new float[wheels.Length];
                for (int i = 0; i < wheels.Length; i++) sideGrip[i] = wheels[i] != null ? wheels[i].sidewaysFriction.stiffness : 1f;
            }
            GroundGrip();
            // (the rears a little too, or the bitier front swings the tail round at speed)
            for (int i = 0; i < wheels.Length; i++)
            {
                if (wheels[i] == null) continue;
                var sf = wheels[i].sidewaysFriction;
                float g = Mathf.Clamp01(kmh / 60f);
                float want = sideGrip[i] * (FirmSteering ? (i < 2 ? Mathf.Lerp(1.1f, 1.35f, g) : Mathf.Lerp(1f, 1.3f, g)) : 1f) * TyreGrip(i);
                if (Mathf.Abs(sf.stiffness - want) > 0.01f) { sf.stiffness = want; wheels[i].sidewaysFriction = sf; }
            }
            // S while rolling forward brakes. W while rolling back just drives forward (the engine fights the roll):
            // on a hill that's what pulls it up again instead of locking the wheels and sliding down
            // (rolling back faster than a walk with W held, it's lost the hill: brake rather than run away backwards)
            bool braking = (throttle < -0.1f && speed > 1.5f) || (throttle > 0.1f && speed < -3f);
            lastBraking = braking; lastHandbrake = handbrake;
            if (Mathf.Abs(throttle) > 0.01f && rb.IsSleeping()) rb.WakeUp(); // wheel torque alone doesn't wake a parked truck

            // engine torque to the axles: 2WD sends it all to the rear, 4-high splits it, 4-low multiplies it
            DriveMode mode = transferCase ? driveMode : DriveMode.TwoHigh;
            bool low = mode == DriveMode.FourLow;
            float top = low ? lowRangeTopKmh : topSpeedKmh;
            float total = (!braking && kmh < top) ? throttle * motorTorque * 4f * (low ? lowRange : 1f) : 0f;
            total *= Mathf.Lerp(lowGearBoost, 1f, kmh / Mathf.Max(1f, top * 0.35f)); // low gears at a crawl
            if (RideTuning)
            {
                // the engine and gearing are sized for the truck loaded: the pull goes up with the load's weight; and big
                // tyres need more torque for the same push (the torque was set from the mass for a half-metre tyre)
                total *= rb.mass / Mathf.Max(1f, EmptyMass);
                if (wheels.Length > 0 && wheels[0] != null) total *= Mathf.Clamp(wheels[0].radius / 0.5f, 1f, 2f);
            }
            if (axleOut.Length != wheels.Length) axleOut = new float[wheels.Length];
            int rearAxles = Mathf.Max(1, wheels.Length / 2 - 1);
            // an articulated hauler drives every axle, all of them locked at a crawl (6x6, like the real ones); a rigid dump truck's front
            // axle drives too at a crawl (an off-road tipper's: rear drive alone couldn't back up a loose ramp at all); and a rigid dump
            // truck's rear diff locks itself at a crawl (the driver would lock it): one tyre spinning on loose fill no longer
            // takes the drive from the other
            bool awd = RideTuning && (articulation != null || (!transferCase && kmh < 15f));
            bool crawlLock = RideTuning && !transferCase && kmh < 12f;
            if (awd)
            {
                int axles = wheels.Length / 2;
                for (int a = 0; a < axles; a++) AxleTorque(a * 2, a * 2 + 1, total / axles, crawlLock || rearLocked);
            }
            else
            {
                float front = mode == DriveMode.TwoHigh ? 0f : total * 0.5f, rear = total - front;
                AxleTorque(0, 1, front, false);      // the front diff is always open
                // the rear drive is shared over every rear axle (the 25 t hauler's tandem gets half each)
                for (int a = 1; a <= rearAxles; a++) AxleTorque(a * 2, a * 2 + 1, rear / rearAxles, rearLocked || crawlLock);
            }

            if (articulation != null) articulation.SetAngle(steerAngle);
            for (int i = 0; i < wheels.Length; i++)
            {
                var w = wheels[i];
                if (w == null) continue;
                // (an articulated hauler's front wheels ride on the front frame: they point the way it's swung right now)
                if (i < 2) w.steerAngle = articulation != null && articulation.CarriesWheels ? articulation.Angle : steerAngle;
                // (exactly zero motor torque makes a WheelCollider grab like a brake and lock up: a hair of torque lets it roll)
                float mt = axleOut[i];
                // a tyre spinning on loose ground can't turn faster than the engine revs in the gear it's in: a few
                // metres a second over the truck's own speed (less in low range)
                float surf = Mathf.Abs(w.rpm) * w.radius * (Mathf.PI / 30f), lim = Mathf.Abs(speed) + (low ? 4f : 8f);
                // (and at a crawl the tyres are kept near the slip they grip best at: spinning a metre or two a second past the
                // truck's speed on loose fill they kept half their bite and dug in)
                if (RideTuning && kmh < 15f) lim = Mathf.Abs(speed) * 1.25f + (low ? 0.9f : 1.3f);
                if (surf > lim) mt *= Mathf.Clamp01(1f - (surf - lim) / 2f);
                w.motorTorque = Mathf.Abs(mt) < 1e-3f ? 1e-4f : mt;
                float b = 0f;
                if (braking) b = brakeTorque;
                else if (Mathf.Abs(throttle) < 0.05f) b = kmh < 1.2f ? brakeTorque : 70f; // stopped: hold it on the brakes (no creeping down hills); rolling: a light engine drag, it coasts
                // anti-lock: a locked wheel has no side grip and lets the tail swing round; ease off as it starts to skid
                if (braking && !handbrake && w.GetGroundHit(out WheelHit wh) && Mathf.Abs(wh.forwardSlip) > 0.4f) b *= 0.35f;
                if (handbrake) b = brakeTorque * 1.5f;
                w.brakeTorque = b;

                if (wheelVisuals.Length > i && wheelVisuals[i] != null && !RidingTrailer) // on a trailer deck the tyres hold still
                {
                    w.GetWorldPose(out Vector3 p, out Quaternion q);
                    // (standing on part of its tread off to one side: the tyre itself is still where it is)
                    if (treadOff != null && i < treadOff.Length && treadOff[i] != 0f) p -= w.transform.right * treadOff[i];
                    // an articulated hauler's front wheels turn with the front frame, not on steering knuckles
                    if (articulation != null && i < 2) Articulate(ref p, ref q, transform.rotation * Quaternion.Euler(0f, w.steerAngle, 0f));
                    wheelVisuals[i].SetPositionAndRotation(p, q * Quaternion.Euler(0f, 0f, 90f));
                }
            }
        }

        float[] axleOut = new float[4];

        // ------------------------------------------------------------------ the ground under each tyre

        float[] fwdGrip0, fwdAsym0, tyreGrip, tyreRoll;
        /// <summary>
        /// (Dec 7 2026, "spinning all 6 wheels but cant climb out of this ditch") Tests: off = the old way. Unity counts any spin of a
        /// wheel on a truck that's standing still as all slip, and these tyres were set to keep only half their grip slipping: stuck at a
        /// bank, every wheel spinning, the truck pushed with half of what it has. On dirt a spinning tyre digs in and still pulls nearly
        /// as hard (on a road it does lose its bite, as before).
        /// </summary>
        public static bool DirtSpinGrip = true;
        /// <summary>How well tyre `i` grips where it is now, against firm ground or a road (1), and its rolling drag (for the test).</summary>
        public float TyreGrip(int i) => RealPull.On && tyreGrip != null && i < tyreGrip.Length ? tyreGrip[i] : 1f;
        public float TyreRolling(int i) => tyreRoll != null && i < tyreRoll.Length ? tyreRoll[i] : 0f;
        /// <summary>Tests: the extra drag of the ground on the tyres last step (N).</summary>
        public float GroundDrag { get; private set; }

        /// <summary>
        /// Each tyre grips as well as the ground under it lets it (a road or firm dry earth well, loose fill less,
        /// dry sand least), and ploughing through loose dirt drags on it. Driving it in packs it, and that grips again.
        /// </summary>
        void GroundGrip()
        {
            if (wheels == null) return;
            if (fwdGrip0 == null || fwdGrip0.Length != wheels.Length)
            {
                fwdGrip0 = new float[wheels.Length]; fwdAsym0 = new float[wheels.Length]; tyreGrip = new float[wheels.Length]; tyreRoll = new float[wheels.Length];
                for (int i = 0; i < wheels.Length; i++) { fwdGrip0[i] = wheels[i] != null ? wheels[i].forwardFriction.stiffness : 1f; fwdAsym0[i] = wheels[i] != null ? wheels[i].forwardFriction.asymptoteValue : 0.5f; tyreGrip[i] = 1f; }
            }
            GroundDrag = 0f;
            Vector3 vel = rb.linearVelocity;
            for (int i = 0; i < wheels.Length; i++)
            {
                var w = wheels[i];
                if (w == null) continue;
                float grip = 1f, roll = 0f; bool dirt = false;
                if (RealPull.On && w.GetGroundHit(out WheelHit hit))
                {
                    dirt = DigSite.IsSiteCollider(hit.collider) || hit.collider is TerrainCollider;
                    RealPull.Ground(hit.point, hit.collider, false, out float mu, out float rolling);
                    // (the tyres were set up for a road: grip there is 1. Never so slick it can't be driven out)
                    // (loose fill is slick enough to spin the tyres in, floored at a crawl)
                    grip = Mathf.Clamp(mu / 0.85f, 0.38f, 1.05f);
                    roll = rolling;
                    // the extra drag over a road's (the WheelCollider has none of its own), against the way it's rolling
                    Vector3 pv = rb.GetPointVelocity(hit.point);
                    Vector3 along = Vector3.ProjectOnPlane(pv, hit.normal);
                    float sp = along.magnitude;
                    float extra = Mathf.Max(0f, rolling - 0.015f) * Mathf.Max(0f, hit.force);
                    if (sp > 0.2f && extra > 0f)
                    {
                        float f = Mathf.Min(extra, rb.mass * sp / Time.fixedDeltaTime * 0.25f / wheels.Length);
                        // (this runs every frame, not every physics step: as an impulse for this frame's time, so it's
                        // the same drag at any frame rate)
                        rb.AddForceAtPosition(-along / sp * f * Mathf.Min(Time.deltaTime, 0.1f), hit.point, ForceMode.Impulse);
                        GroundDrag += f;
                    }
                }
                tyreGrip[i] = grip; tyreRoll[i] = roll;
                var ff = w.forwardFriction;
                float wantF = fwdGrip0[i] * grip;
                float wantA = DirtSpinGrip && dirt ? Mathf.Max(fwdAsym0[i], ff.extremumValue * 0.85f) : fwdAsym0[i];
                if (Mathf.Abs(ff.stiffness - wantF) > 0.01f || Mathf.Abs(ff.asymptoteValue - wantA) > 0.01f) { ff.stiffness = wantF; ff.asymptoteValue = wantA; w.forwardFriction = ff; }
            }
        }

        /// <summary>A front wheel on the articulated front frame: swung about the hitch by the frame's angle, facing the frame's way.</summary>
        void Articulate(ref Vector3 p, ref Quaternion q, Quaternion steered)
        {
            if (articulation.front == null) return;
            float a = articulation.Angle;
            Vector3 h = articulation.front.position;
            // (wheels carried on the front frame are already where it's swung them)
            if (!articulation.CarriesWheels) p = h + Quaternion.AngleAxis(a, transform.up) * (p - h);
            Quaternion spin = Quaternion.Inverse(steered) * q; // (just the roll)
            q = transform.rotation * Quaternion.Euler(0f, a, 0f) * spin;
        }

        /// <summary>
        /// Split an axle's torque between its two wheels. Open diff: equal torque, but no more than the wheel with
        /// the least grip can take, so a wheel in the air or spinning in mud robs the other. Locked: the axle turns
        /// as one, so a wheel with grip gets the drive (all of it if the other is in the air).
        /// </summary>
        void AxleTorque(int a, int b, float t, bool locked)
        {
            axleOut[a] = axleOut[b] = 0f;
            if (a >= wheels.Length || b >= wheels.Length || wheels[a] == null || wheels[b] == null) { if (a < wheels.Length && wheels[a] != null) axleOut[a] = t; return; }
            bool ga = wheels[a].GetGroundHit(out WheelHit ha), gb = wheels[b].GetGroundHit(out WheelHit hb);
            float half = t * 0.5f;
            if (locked)
            {
                if (ga && !gb) axleOut[a] = t;
                else if (gb && !ga) axleOut[b] = t;
                else axleOut[a] = axleOut[b] = half;
                return;
            }
            // an open diff gives both wheels the same torque: no more than the one with less grip can push against.
            // A wheel off the ground has nothing to push against and just spins; but bouncing over loose fill a tyre
            // leaves the ground for a moment again and again, and cutting the drive each time left a 4x4 crawling up a
            // dozed road (its grip is how hard it's been pressed down lately, not this instant)
            float ca = HeldGrip(a, ga, ha), cb = HeldGrip(b, gb, hb);
            float k = Mathf.Clamp(Mathf.Min(ca, cb) * 1.15f / Mathf.Max(1f, Mathf.Abs(half)), 0.12f, 1f);
            axleOut[a] = axleOut[b] = half * k;
        }

        float[] heldLoad;
        // (the torque a tyre's grip can take, from its load over the last fifth of a second or so)
        float HeldGrip(int i, bool grounded, WheelHit h)
        {
            if (heldLoad == null || heldLoad.Length != wheels.Length) heldLoad = new float[wheels.Length];
            float now = grounded ? Mathf.Max(0f, h.force) : 0f;
            heldLoad[i] = Mathf.Lerp(heldLoad[i], now, 1f - Mathf.Exp(-Mathf.Min(Time.deltaTime, 0.1f) / 0.2f));
            var w = wheels[i];
            var f = w.forwardFriction;
            return heldLoad[i] * f.stiffness * f.extremumValue * w.radius;
        }

        public Transform bedMound;           // heaped dirt on top of the flat layer

        void UpdateContents()
        {
            if (bedContents == null) return;
            float f = Mathf.Clamp01(load.volume / capacity);
            bedContents.gameObject.SetActive(f > 0.002f);
            // sqrt so the first few bucketfuls are clearly visible
            float layer = Mathf.Lerp(0.04f, bedInnerSize.y * 0.8f, Mathf.Sqrt(f));
            Vector3 s = bedContents.localScale; s.y = layer; bedContents.localScale = s;
            Vector3 p = bedContents.localPosition; p.y = layer * 0.5f + 0.05f; bedContents.localPosition = p;
            if (bedMound != null)
            {
                bedMound.gameObject.SetActive(f > 0.02f);
                float m = Mathf.Lerp(0.1f, 1f, f);
                float spread = Mathf.Lerp(0.5f, 1f, f);
                bedMound.localScale = new Vector3(bedInnerSize.x * 0.95f * spread, bedInnerSize.y * 0.7f * m, bedInnerSize.z * 0.95f * spread);
                bedMound.localPosition = new Vector3(0f, layer + 0.05f, bedContents.localPosition.z);
            }
        }

        protected override System.Collections.Generic.IEnumerable<Vector3> ContactPoints()
        {
            foreach (var w in wheels)
                if (w != null) yield return w.transform.position - transform.up * (w.radius + w.suspensionDistance * 0.5f);
        }

        public override float HudBar => load.volume / capacity;
        // (heaped over the sides it holds more than its size: says so instead of a bar past its end)
        public override string HudBarLabel => $"Dump box {load.volume:0.00} / {capacity:0.0} m³" + (load.volume > capacity * 1.02f ? $"  (heaped, {load.volume / capacity * 100f:0} %)" : "");

        public override string HudBody
        {
            get
            {
                float kmh = rb != null ? rb.linearVelocity.magnitude * 3.6f : 0f;
                return $"Fuel {fuel:0.0} / {fuelCapacity:0} L    Speed {kmh:0} km/h\n" +
                       $"Dump box {load.volume:0.00} / {capacity:0.0} m³   ({load.goldGrams:0.0} g gold, {load.Grade:0.0} g/m³)\n" +
                       $"Load: {load.Describe()}\n" +
                       $"Box tilt {tilt:0}°   Tailgate {GateNames[Mathf.Clamp(gateSetting, 0, GateNames.Length - 1)]}\n" +
                       $"Drive {(transferCase ? DriveNames[(int)driveMode] : "rear")}   Rear diff {(rearLocked ? "LOCKED" : "open")}" +
                       (GooseneckFitted ? "   Gooseneck ball fitted (box locked)" : "");
            }
        }

        public override string HudControls =>
            $"{N(GameAction.DriveForward)}/{N(GameAction.DriveBack)} throttle / brake-reverse · {N(GameAction.SteerLeft)}/{N(GameAction.SteerRight)} steer · {N(GameAction.Handbrake)} handbrake\n" +
            $"{N(GameAction.BoxUp)} raise dump box · {N(GameAction.BoxDown)} lower dump box (pours above {pourStartTilt:0}°) · {N(GameAction.Tailgate)} tailgate opening (crack it and drive to spread gravel)\n" +
            (transferCase ? $"{N(GameAction.TransferCase)} 2WD / 4-high / 4-low · " : "") + $"{N(GameAction.DiffLock)} rear diff lock\n" +
            $"Mouse look · {N(GameAction.CabView)} cab view · {N(GameAction.Interact)} get out";

        static string N(GameAction a) => Controls.N(a);
    }
}
