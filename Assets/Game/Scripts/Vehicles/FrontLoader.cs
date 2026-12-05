using FPSBase.Core;
using FPSBase.Mining;
using UnityEngine;
using UnityEngine.InputSystem;

namespace FPSBase.Vehicles
{
    /// <summary>
    /// Wheel loader. Drop the bucket flat on the ground and drive into dirt or a pile to fill it, curl it back,
    /// raise the arms, and tip it forward to dump into a truck, the wash plant hopper, or onto a pile.
    /// </summary>
    public class FrontLoader : EarthmoverBase
    {
        protected override bool OnTyres => true;
        [Header("Loader arms & bucket")]
        public Transform armPivot;
        /// <summary>(the buried check measures round the machine, not out to the bucket: VehicleBase.HullSkips)</summary>
        protected override bool HullSkips(Renderer r) => armPivot != null && r.transform.IsChildOf(armPivot);
        public Transform bucketPivot;
        public Transform bucketTip;          // cutting edge centre
        public Transform bucketLoadVisual;
        [Tooltip("Which way the bucket opens, in the bucket load's parent frame (zero = work it out from the mesh).")]
        public Vector3 bucketMouth;
        public Transform[] wheelVisuals;
        public float wheelRadius = 0.55f;
        [Tooltip("Skid steer: each side's wheels turn at that side's own speed, so a spin turn runs them against each other.")]
        public bool skidSteer;
        [Tooltip("Articulated: the front frame (arms, bucket, front wheels) swings at the centre hitch as it steers.")]
        public FrameArticulation articulation;
        public Vector2 armRange = new Vector2(-38f, 48f);   // deg, + = raise
        public Vector2 tiltRange = new Vector2(-45f, 60f);  // deg (self-levelling), - = curl back, + = dump
        public float armSpeed = 22f, tiltSpeed = 55f;
        public float bucketCapacity = 0.8f;  // m^3
        public float fillRate = 0.7f;        // m^3 per metre driven into dirt
        public float curlFillRate = 0.35f;   // m^3/s while curling in dirt
        public float dumpAngle = 22f;
        public float dumpRate = 0.9f;        // m^3/s

        public MaterialLoad bucketLoad;
        float arm = -31f, tilt = -4f;
        Vector3 loadBaseScale, loadBasePos;
        string underBucket = "ground";
        float fxTimer;
        float[] spins;
        Quaternion[] wheelRest;
        float lastYaw;

        protected override void Awake()
        {
            base.Awake();
            if (bucketLoadVisual != null)
            {
                loadBaseScale = bucketLoadVisual.localScale; loadBasePos = bucketLoadVisual.localPosition;
                var cc = ClumpContainer.Attach(gameObject, bucketLoadVisual.parent, loadBasePos, loadBaseScale, bucketCapacity,
                    () => bucketLoad, () => bucketTip != null ? bucketTip.position : (Vector3?)null, () => bucketTip != null ? bucketTip.position : transform.position,
                    bucketLoadVisual.GetComponentsInChildren<Renderer>(true));
                cc.takeOut = v => bucketLoad.Take(v);
                // (Dec 3 2026, "the clods are still teleporting into the buckets on all the vehicles") what it cuts comes in at the cutting
                // edge and rides in over the lip; with nowhere given it turned up settled at the back of the bucket
                if (ClumpsAtEdge) cc.enterAt = () => scoopedAt;
                // the builder knows which way the bucket opens; otherwise find it from the bucket's shape
                if (bucketMouth.sqrMagnitude > 0.01f) cc.SetMouth(bucketMouth.normalized);
                else cc.AutoMouth(bucketLoadVisual.GetComponentsInChildren<Renderer>(true));
                // while the bucket is cutting into the ground the load is packed in: nothing falls out
                cc.packed = () =>
                {
                    var s = DigSite.At(bucketTip != null ? bucketTip.position : transform.position) /* (the ground under the tool: out in the country the next piece may hold it) */;
                    if (bucketTip == null) return false;
                    Vector3 t = bucketTip.position;
                    return s != null && s.Contains(t) && s.SurfaceY(t) > t.y - 0.08f;
                };
                // real rocks lie in it (on steel plates over its closed sides) instead of snapping in
                RockShell.Add(gameObject, cc, bucketLoadVisual.parent, bucketTip, RockShell.SolidOf(bucketPivot != null ? bucketPivot : transform));
            }
            BuildShell();
            SetPose(arm, tilt); // clamps the start pose into this machine's range (bucket on the ground)
            comBase = rb.centerOfMass; restArm = ArmMid(); restBucket = BucketMid(); weightOk = armPivot != null && bucketPivot != null;
            UpdateLoadVisual();
            if (wheelVisuals != null)
            {
                spins = new float[wheelVisuals.Length];
                wheelRest = new Quaternion[wheelVisuals.Length];
                for (int i = 0; i < wheelVisuals.Length; i++)
                    wheelRest[i] = wheelVisuals[i] != null ? wheelVisuals[i].localRotation : Quaternion.identity;
            }
            lastYaw = transform.eulerAngles.y;
        }

        public float Arm => arm;
        public float Tilt => tilt;

        /// <summary>(tests) false: the centre of the machine's weight stays where it was put, whatever the arms do (the old way).</summary>
        public static bool ArmWeight = true;
        /// <summary>The share of the machine's weight in its lift arms (with their linkage) and in its bucket.</summary>
        public static float ArmShare = 0.09f, BucketShare = 0.055f;
        Vector3 comBase, restArm, restBucket; bool weightOk, loadBoxSeen; ClumpContainer loadBox;
        /// <summary>(tests) how far the arms have moved the centre of the machine's weight, in its own frame (m); what's in the bucket weighs this on it (N).</summary>
        public Vector3 ComShift { get; private set; }
        public float LoadWeight { get; private set; }
        /// <summary>(tests) false: only the teeth are looked at for the pile ahead (the old way): a curled bucket meets none.</summary>
        public static bool LowEdge = true;
        float lowTimer; int lowIdx;
        /// <summary>(tests) loose dirt the belly of a curled bucket has shoved ahead, m3.</summary>
        public float LowPushed { get; private set; }
        // (in the machine's own frame, m)
        Vector3 ArmMid() => armPivot != null && bucketPivot != null ? Quaternion.Inverse(transform.rotation) * ((armPivot.position + bucketPivot.position) * 0.5f - transform.position) : Vector3.zero;
        Vector3 BucketMid() => bucketPivot != null ? Quaternion.Inverse(transform.rotation) * ((bucketTip != null ? (bucketPivot.position + bucketTip.position) * 0.5f : bucketPivot.position) - transform.position) : Vector3.zero;

        // (Nov 29 2026, "make the excavators front loaders etc move there weight depending on arm postion ... if i have a full bucket way
        // out i should be able to feel the weight") the lift arms and the bucket are about a seventh of a loader: the centre of its
        // weight moves with them from where it sits with the bucket on the ground (there it's where it always was), and what's in the
        // bucket weighs on the bucket where it is. Arms up with a full bucket, the weight is high and forward: it noses down under
        // braking, leans on a side slope, and the back wheels go light
        protected override void FixedUpdate()
        {
            LoadWeight = 0f;
            if (weightOk && rb != null && !rb.isKinematic)
            {
                if (!ArmWeight) { if (ComShift != Vector3.zero) { rb.centerOfMass = comBase; ComShift = Vector3.zero; } }
                else
                {
                    Vector3 sh = ArmShare * (ArmMid() - restArm) + BucketShare * (BucketMid() - restBucket);
                    if ((sh - ComShift).sqrMagnitude > 1e-8f) { ComShift = sh; rb.centerOfMass = comBase + sh; }
                    if (!loadBoxSeen) { loadBoxSeen = true; loadBox = GetComponent<ClumpContainer>(); }
                    float kg = bucketLoad.volume * 1600f + (loadBox != null ? loadBox.HeldRockVolume * 2600f : 0f);
                    if (kg > 1f)
                    {
                        LoadWeight = kg * -Physics.gravity.y * suspension.gravityScale;
                        rb.AddForceAtPosition(Vector3.down * LoadWeight, transform.position + transform.rotation * BucketMid(), ForceMode.Force);
                    }
                }
            }
            base.FixedUpdate();
        }

        float netArm = float.NaN, netTilt;
        public override void NetWrite(System.IO.BinaryWriter w) { base.NetWrite(w); w.Write(arm); w.Write(tilt); NetIO.Write(w, bucketLoad); }
        public override void NetRead(System.IO.BinaryReader r)
        {
            base.NetRead(r); netArm = r.ReadSingle(); netTilt = r.ReadSingle();
            var was = bucketLoad; bucketLoad = NetIO.ReadLoad(r);
            // their bucket is tipped and emptying: draw it pouring here too
            if (was.volume - bucketLoad.volume > 1e-4f && netTilt > dumpAngle) { netSpill += was.volume - bucketLoad.volume; netSpillMix = was; }
        }
        float netSpill; MaterialLoad netSpillMix;
        protected override void NetShow(float dt)
        {
            if (float.IsNaN(netArm)) return;
            arm = NetIO.Ease(arm, netArm, dt); tilt = NetIO.Ease(tilt, netTilt, dt);
            ApplyPose(); UpdateLoadVisual();
            if (FPSBase.Mining.DirtGrains.NetStreaming) netSpill = 0f; // (they send the clods that really pour out)
            if (netSpill > 1e-5f && bucketTip != null)
            {
                float give = Mathf.Min(netSpill, Mathf.Max(0.004f, netSpill * Mathf.Clamp01(dt * 6f)));
                netSpill -= give;
                FPSBase.Mining.DirtGrains.PourVisual(bucketTip.position + transform.forward * 0.15f, netSpillMix.Scaled(give / Mathf.Max(1e-4f, netSpillMix.volume)), transform);
            }
        }

        public override float[] SavePose() => new[] { arm, tilt };
        public override void LoadPose(float[] p) { if (p != null && p.Length >= 2) SetPose(p[0], p[1]); }

        public void SetPose(float armDeg, float tiltDeg)
        {
            arm = Mathf.Clamp(armDeg, armRange.x, armRange.y);
            tilt = Mathf.Clamp(tiltDeg, tiltRange.x, tiltRange.y);
            ApplyPose();
        }

        void ApplyPose()
        {
            if (armPivot != null) armPivot.localRotation = Quaternion.Euler(-arm, 0f, 0f);
            // parallel linkage: the bucket keeps its angle to the ground as the arms lift
            if (bucketPivot != null) bucketPivot.localRotation = Quaternion.Euler(arm + tilt, 0f, 0f);
        }

        protected override void DriveUpdate(float dt)
        {
            ReadDriveKeys();
            float armIn = Controls.Axis(GameAction.ArmsUp, GameAction.ArmsDown);
            float tiltIn = Controls.Axis(GameAction.BucketDump, GameAction.BucketCurl);
            if (!HasFuel) { armIn = Mathf.Min(armIn, 0f); tiltIn = 0f; }
            float wm = CabTuning.Speed(this); // (the cab screen's sensitivity and work mode)
            SetPose(arm + armIn * armSpeed * CabTuning.LoaderArms * wm * dt, tilt + tiltIn * tiltSpeed * CabTuning.LoaderBucket * wm * dt);
            cab.right = new Vector2(tiltIn, -armIn); // loader joystick: forward = lower, right = dump
            // shoving into a pile counts as driving into it even when the pile has stopped the machine
            Work(Mathf.Max(ForwardSpeed, throttle > 0.1f ? throttle * 0.6f : 0f), tiltIn, dt);
            workAmount = Mathf.Clamp01(Mathf.Abs(throttle) + Mathf.Abs(armIn) * 0.5f + Mathf.Abs(tiltIn) * 0.3f);
            hydraulicAmount = Mathf.Clamp01(Mathf.Abs(armIn) + Mathf.Abs(tiltIn) * 0.8f);
        }

        // nobody in the seat: a bucket left tipped keeps emptying
        // (driven with no one in it, by a hired driver or a test, the pile still holds it back)
        protected override void IdleUpdate(float dt) { if (!AutoDriven) resistForce = 0f; if (bucketTip != null) DumpStep(dt); UpdateLoadVisual(); }

        /// <summary>(tests) false: the bucket goes into a pile with nothing holding the machine back (the old way).</summary>
        public static bool PileResistOn = true;
        /// <summary>What the dirt in front of the bucket holds the machine back with, N (tests, and the cab's readout).</summary>
        public float PileLoad => resistForce;
        float pileVolume, pileTimer, cutLoad, cutEnergyDensity = 2e5f;
        /// <summary>
        /// (Nov 28 2026, "the skid steer when digging or grabbing dirt from a pile the bucket has no resistance same with the front loader. i
        /// should be able to run full speed with my bucket down into a pile and fill up not worry about going straight through or over the
        /// pile") the dirt standing up in front of the bucket's edge holds the machine back, as the dozer's heap does its blade: an empty
        /// bucket slices into the pile (only a wedge of it has to give: a quarter of its weight), a filling one pushes more and more of it
        /// along, and a full one shoves it all like a blade. Unbroken ground costs what it takes to break. The drive (RealPull) has to beat
        /// it with the machine's grip: run into a pile flat out and it slows, fills, and stops at the pile instead of going through or
        /// over it.
        /// </summary>
        void PileResist(DigSite site, Vector3 tip, float v, double cutE0, double cutV0, float dt)
        {
            if (!PileResistOn || site == null || !site.Contains(tip) || !RealPull.On) { resistForce = 0f; return; }
            Vector3 fwd = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            float halfW = Mathf.Max(0.3f, shellHalfW);
            if ((pileTimer -= dt) <= 0f)
            {
                pileTimer = 0.1f;
                // the loose dirt above the cutting edge in the bucket's width just ahead of it, and the clods there
                pileVolume = site.LooseVolume(tip + fwd * (halfW * 0.6f), halfW, out _, tip.y - 0.03f);
                pileVolume += DirtGrains.VolumeNear(tip + fwd * 0.3f, halfW, out _);
            }
            float fill = Mathf.Clamp01(bucketLoad.volume / Mathf.Max(0.05f, bucketCapacity));
            float pileKg = pileVolume * 1700f;
            double cv = DigSite.CutBankM3 - cutV0;
            if (cv > 1e-5) cutEnergyDensity = Mathf.Lerp(cutEnergyDensity, (float)((DigSite.CutEnergyJ - cutE0) / cv), 0.3f);
            float depthIn = Mathf.Max(0f, site.NativeY(tip + fwd * 0.3f) - tip.y);
            float cutWant = v > 0.02f ? cutEnergyDensity * halfW * 2f * Mathf.Min(depthIn, 0.4f) : 0f;
            cutLoad = Mathf.Lerp(cutLoad, cutWant, 1f - Mathf.Exp(-dt * 8f));
            // (crowding a bucket into a pile takes most of what the machine can push: a real loader digs a face at nearly full
            // tractive effort, more as the bucket packs full. So besides the pile's own weight, a share of the machine's weight
            // as deep as the bucket is into the pile.)
            float deep = Mathf.Clamp01(pileVolume / Mathf.Max(0.05f, bucketCapacity * 0.5f));
            float crowd = (rb != null ? rb.mass : 5000f) * 9.81f * Mathf.Lerp(0.18f, 0.55f, fill) * deep;
            float want = v > -0.02f ? Mathf.Max(pileKg * 9.81f * 0.9f * Mathf.Lerp(0.28f, 1f, fill * fill), crowd) + cutLoad : 0f;
            resistForce = Mathf.Lerp(resistForce, want, 1f - Mathf.Exp(-dt * 10f));
        }

        float lastCutAt = -10f;

        bool TipInGround()
        {
            if (bucketTip == null) return false;
            var site = DigSite.At(bucketTip != null ? bucketTip.position : transform.position) /* (the ground under the tool: out in the country the next piece may hold it) */;
            return site != null && site.Contains(bucketTip.position) && site.IsUnderground(bucketTip.position + Vector3.up * 0.05f);
        }

        /// <summary>Dump: bucket tipped forward past the dump angle pours its load out. Returns where it pours.</summary>
        Vector3 DumpStep(float dt)
        {
            Vector3 pourAt = bucketTip.position + transform.forward * 0.15f;
            // (not while the edge is cutting into the dirt: tipped down and driven in, the dirt is packed in as it's cut)
            if (tilt > dumpAngle && !bucketLoad.IsEmpty && Time.time - lastCutAt > 0.35f && !TipInGround())
            {
                float open = Mathf.InverseLerp(dumpAngle, tiltRange.y, tilt);
                var pour = bucketLoad.Take(dumpRate * (0.3f + open) * dt);
                var lcc = GetComponent<ClumpContainer>();
                // out along the whole cutting edge (a random spot each frame: spread evenly over time), not just its middle
                Vector3 side = bucketLoadVisual != null ? bucketLoadVisual.parent.right : transform.right;
                float halfW = lcc != null ? lcc.Half.x : 0.4f;
                Vector3 at = pourAt + side * (Random.Range(-1f, 1f) * halfW * 0.85f);
                // (over a truck or hopper, only the bit of the edge that's over it: a bucket wider than the bed doesn't miss it)
                var rec = MaterialTransfer.FindReceiverBelow(pourAt, transform, out _);
                // (and a quarter metre in from its edge: poured right on the rim, dirt bounced off the side)
                Vector3 inset = at + side * (Mathf.Sign(Vector3.Dot(at - pourAt, side)) * 0.25f);
                if (rec != null && (MaterialTransfer.FindReceiverBelow(at, transform, out _) != rec || MaterialTransfer.FindReceiverBelow(inset, transform, out _) != rec)) at = pourAt;
                MaterialTransfer.Pour(at, pour, transform, lcc != null ? lcc.ClumpRadius : 0f);
            }
            return pourAt;
        }

        /// <summary>Articulated: the tyres' tracks are where the tyres are (the front pair swing out with the front frame).</summary>
        protected override System.Collections.Generic.IEnumerable<Vector3> ContactPoints()
        {
            if (articulation == null || wheelVisuals == null || wheelVisuals.Length == 0)
            {
                foreach (var p in base.ContactPoints()) yield return p;
                yield break;
            }
            foreach (var w in wheelVisuals)
                if (w != null) yield return w.position - transform.up * wheelRadius;
        }

        protected override void Update()
        {
            base.Update();
            // (steered by someone here, or a test; parked, the frame stays where it was left)
            if (articulation != null && (Occupied || Mathf.Abs(steer) > 0.01f)) articulation.SetInput(steer);
            float yaw = transform.eulerAngles.y;
            float yawRate = Time.deltaTime > 1e-5f ? Mathf.DeltaAngle(lastYaw, yaw) * Mathf.Deg2Rad / Time.deltaTime : 0f;
            lastYaw = yaw;
            if (wheelVisuals == null || spins == null || RidingTrailer) return; // chained on a trailer: wheels hold still
            for (int i = 0; i < wheelVisuals.Length; i++)
            {
                var w = wheelVisuals[i];
                if (w == null) continue;
                // a skid steer's left and right wheels each roll at their own side's ground speed
                float side = skidSteer ? transform.InverseTransformPoint(w.position).x : 0f;
                float v = ForwardSpeed - yawRate * side; // turning right (yaw up) runs the left side faster
                spins[i] += v * Time.deltaTime / Mathf.Max(0.1f, wheelRadius) * Mathf.Rad2Deg;
                w.localRotation = Quaternion.Euler(spins[i], 0f, 0f) * wheelRest[i];
            }
        }

        // ---- the bucket's steel: points all over it, so it cuts the dirt in its own shape (its whole width, not a
        // little circle at the middle of the edge that let the rest of the bucket slide through the heap)
        Vector3[] shellLocal, shellW, shellPrev, shellVel;
        float[] shellLim; bool[] shellScoop;
        bool shellHasPrev;
        Vector3? scoopedAt;
        /// <summary>(tests) false: the clods for what the bucket cuts turn up at the back of the bucket (the old way).</summary>
        public static bool ClumpsAtEdge = true;
        float shellHalfW = 0.5f;
        /// <summary>Dirt the bucket took in last frame (m³, for the test).</summary>
        public float LastScooped { get; private set; }

        void BuildShell()
        {
            if (bucketPivot == null || bucketTip == null) return;
            var pts = new System.Collections.Generic.List<Vector3>();
            var toLocal = bucketPivot.worldToLocalMatrix;
            bool NotSteel(Transform t) =>
                (bucketLoadVisual != null && t.IsChildOf(bucketLoadVisual)) || t.name.Contains("Load") || t.name.Contains("dirt");
            MiniExcavator.SampleMeshes(bucketPivot, NotSteel, 0.06f, 12000, (w, _) => pts.Add(toLocal.MultiplyPoint3x4(w)));
            if (pts.Count == 0) return;
            shellLocal = pts.ToArray();
            int n = shellLocal.Length;
            shellW = new Vector3[n]; shellPrev = new Vector3[n]; shellVel = new Vector3[n];
            shellLim = new float[n]; shellScoop = new bool[n];
            float lo = float.MaxValue, hi = float.MinValue;
            foreach (var p in shellLocal) { lo = Mathf.Min(lo, p.x); hi = Mathf.Max(hi, p.x); }
            shellHalfW = Mathf.Max(0.2f, (hi - lo) * 0.5f * Mathf.Abs(bucketPivot.lossyScale.x));
        }

        /// <summary>One step of bucket work. `v` = forward speed, `tiltIn` = -1 curl … +1 dump. Public for the automated test.</summary>
        public void Work(float v, float tiltIn, float dt)
        {
            Vector3 tip = bucketTip.position;
            var site = DigSite.At(bucketTip != null ? bucketTip.position : transform.position) /* (the ground under the tool: out in the country the next piece may hold it) */;
            LastScooped = 0f; scoopedAt = null;
            bool tippedDown = tilt >= dumpAngle;
            bool full = bucketLoad.volume >= bucketCapacity * 0.98f;

            // a full bucket held low acts like a small dozer blade and shoves dirt along
            if (site != null && full && v > 0.05f && tilt < 15f && site.Contains(tip))
                site.BladePush(tip, transform.forward, shellHalfW * 2f, tip.y + 0.05f);
            // (Dec 2026, the new wheel loader drove up over the heap it had just filled from, nose 70 degrees in the air) curled back, a
            // full bucket's teeth are up off the ground but its belly is still down in the pile: that shoves the loose dirt ahead too,
            // and the pile holds the machine back as it did. With only the teeth looked at, a curled bucket met no dirt at all, and
            // the front wheels climbed what it had left
            Vector3 edge = tip;
            if (LowEdge && shellLocal != null && bucketPivot != null && shellLocal.Length > 0)
            {
                if ((lowTimer -= dt) <= 0f || lowIdx >= shellLocal.Length)
                {
                    lowTimer = 0.1f; float ly = float.MaxValue; var lm = bucketPivot.localToWorldMatrix;
                    for (int i = 0; i < shellLocal.Length; i += 3) { float y = lm.MultiplyPoint3x4(shellLocal[i]).y; if (y < ly) { ly = y; lowIdx = i; } }
                }
                float low = bucketPivot.TransformPoint(shellLocal[lowIdx]).y;
                if (tip.y - low > 0.15f)
                {
                    edge.y = low + 0.05f;
                    // (full or not: it's the back of the bucket that meets the dirt then, and that doesn't scoop)
                    if (site != null && v > 0.05f && site.Contains(tip)) LowPushed += site.Spread(edge, transform.forward, shellHalfW * 2f, edge.y, 0.8f, 0f);
                }
            }

            double cutE0 = DigSite.CutEnergyJ, cutV0 = DigSite.CutBankM3;
            if (site != null && site.Contains(tip) && shellLocal != null) Carve(site, v, tiltIn, full, tippedDown, dt);
            else if (DirtPile.FindContaining(tip) is DirtPile pile && !full && (!tippedDown || v > 0.05f))
            {
                // a dirt pile off the dig field (no ground to cut): driven or curled into, it fills as before
                float want = Mathf.Max(v, 0f) * fillRate * dt + Mathf.Max(-tiltIn, 0f) * curlFillRate * dt;
                want = Mathf.Min(want, bucketCapacity - bucketLoad.volume);
                var got = want > 0f ? pile.Dig(want) : default;
                if (!got.IsEmpty) { bucketLoad.Add(got); lastCutAt = Time.time; LastScooped = got.volume; scrapeAmount = 0.6f; scoopedAt = tip; }
            }
            PileResist(site, edge, v, cutE0, cutV0, dt);
            if (LastScooped > 0f)
            {
                var cc = GetComponent<ClumpContainer>();
                if (cc != null && cc.Scoop(tip, 0.9f, bucketCapacity) is Boulder b) GameUI.Toast($"Scooped up a {b.volume:0.0#} m³ boulder");
                strainAmount = Mathf.Clamp01(LastScooped / Mathf.Max(1e-4f, fillRate * dt) + 0.3f);
                scrapeAmount = 0.6f;
                FPSBase.World.DigDust.Bite(this, tip, transform.right * shellHalfW, LastScooped / Mathf.Max(dt, 1e-4f)); // (dust off the bucket's edge)
                if ((fxTimer -= dt) <= 0f) { PourFx.Dig(tip); fxTimer = 0.25f; }
            }

            Vector3 pourAt = DumpStep(dt);
            underBucket = Describe(MaterialTransfer.FindReceiverBelow(pourAt, transform, out _));
            UpdateLoadVisual();
        }

        /// <summary>
        /// The bucket in the dig field: every bit of its steel cuts the dirt it moves through. Driven in flat, or
        /// curled while it's in the dirt, what the cutting edge slices off goes in through the mouth: it fills
        /// across its whole width. Lowered straight down it only presses; the back or the sides shove loose dirt
        /// along. Unbroken ground is cut no faster than the machine has the push for; loose dirt (a heap) always goes.
        /// </summary>
        void Carve(DigSite site, float v, float tiltIn, bool full, bool tippedDown, float dt)
        {
            int n = shellLocal.Length;
            var m = bucketPivot.localToWorldMatrix;
            bool fresh = !shellHasPrev || dt <= 1e-4f;
            for (int i = 0; i < n; i++)
            {
                var w = m.MultiplyPoint3x4(shellLocal[i]);
                shellVel[i] = fresh ? Vector3.zero : (w - shellPrev[i]) / dt;
                shellPrev[i] = shellW[i] = w;
            }
            shellHasPrev = true;
            if (fresh) return;
            Vector3 fwd = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            // (a stalled machine shoving at a heap still counts as driving into it: its bucket is pushing)
            bool driving = v > 0.05f;
            bool scooping = !full && (driving || (!tippedDown && tiltIn < -0.05f));
            float scrape = 0.03f * dt;
            for (int i = 0; i < n; i++)
            {
                Vector3 vel = shellVel[i];
                if (driving) vel += fwd * Mathf.Max(0f, v - Vector3.Dot(vel, fwd)); // (shoving at a heap that holds the machine)
                shellVel[i] = vel;
                float sp = vel.magnitude;
                if (sp < 0.01f || sp > 30f) { shellLim[i] = -1f; shellScoop[i] = false; continue; }
                if (!scooping && vel.y < -0.5f * sp) { shellLim[i] = -1f; shellScoop[i] = false; continue; } // pressed down: packs
                shellScoop[i] = scooping;
                shellLim[i] = scooping ? 10f : scrape;
            }
            site.GroundNameAt(bucketTip.position, out float ease);
            if (ease <= 0f) ease = 1f;
            // how much unbroken ground the machine can cut this frame (driven in hard, or curled in)
            float budget = (Mathf.Max(v, 0f) * fillRate * 1.6f + Mathf.Max(-tiltIn, 0f) * curlFillRate * 2f + 0.05f) * ease * dt;
            float cut = site.CarveBelow(shellW, shellLim, shellScoop, shellVel, n, budget, out var sc, out var pu, out var sAt, out var pAt);
            if (cut <= 0f) return;
            Vector3 side = Vector3.Cross(Vector3.up, fwd);
            if (!sc.IsEmpty)
            {
                var cc = GetComponent<ClumpContainer>();
                float space = Mathf.Max(0f, bucketCapacity - bucketLoad.volume - (cc != null ? cc.HeldRockVolume : 0f));
                var into = sc.Take(space);
                bucketLoad.Add(into);
                LastScooped = into.volume;
                if (into.volume > 0f) { lastCutAt = Time.time; scoopedAt = sAt; }
                // brim full: the rest heaps up in front of the edge, spread across its width (pushed along from there)
                if (!sc.IsEmpty)
                {
                    float spread = Mathf.Max(site.Cell * 1.5f, shellHalfW * 0.4f);
                    Vector3 at = bucketTip.position + fwd * spread;
                    var third = sc.Scaled(1f / 3f);
                    for (int k = -1; k <= 1; k++) site.Deposit(at + side * (k * shellHalfW * 0.6f), third, spread);
                }
            }
            if (!pu.IsEmpty)
            {
                float spread = Mathf.Max(site.Cell * 1.5f, shellHalfW * 0.4f);
                var third = pu.Scaled(1f / 3f);
                for (int k = -1; k <= 1; k++) site.Deposit(pAt + side * (k * shellHalfW * 0.6f), third, spread);
            }
        }

        void UpdateLoadVisual()
        {
            if (bucketLoadVisual == null) return;
            float f = Mathf.Clamp01(bucketLoad.volume / bucketCapacity);
            bucketLoadVisual.gameObject.SetActive(f > 0.01f);
            float h = Mathf.Lerp(0.2f, 1f, Mathf.Sqrt(f));
            float w = Mathf.Lerp(0.6f, 1f, Mathf.Sqrt(f));
            bucketLoadVisual.localScale = new Vector3(loadBaseScale.x * w, loadBaseScale.y * h, loadBaseScale.z * w);
            bucketLoadVisual.localPosition = loadBasePos + Vector3.up * loadBaseScale.y * (h - 1f) * 0.5f;
        }

        // (Nov 27 2026) no bucket bar: the bucket's full when it's heaped and spilling over, not at a number
        public override float HudBar => -1f;
        public override string HudBarLabel => $"Bucket {bucketLoad.volume:0.00} m³";   // (no "full": the bucket's full when it's heaped and spilling over)
        public override string HudBody => $"Fuel {fuel:0.0} / {fuelCapacity:0} L    Speed {Mathf.Abs(ForwardSpeed) * 3.6f:0.0} km/h\n" +
                                          $"Arms {arm:0}° · Bucket {(tilt < -2f ? "curled" : tilt > dumpAngle ? "DUMPING" : "flat")} ({tilt:0}°)\n" +
                                          $"Bucket: {bucketLoad.Describe()}\n" +
                                          $"Under bucket: {underBucket}";
        public override string HudControls =>
            $"{N(GameAction.DriveForward)}/{N(GameAction.DriveBack)} drive · {N(GameAction.SteerLeft)}/{N(GameAction.SteerRight)} steer\n" +
            $"{N(GameAction.ArmsUp)} raise arms · {N(GameAction.ArmsDown)} lower arms · {N(GameAction.BucketCurl)} curl back · {N(GameAction.BucketDump)} tip / dump\n" +
            "Fill: arms down, bucket flat, drive into dirt or a pile\n" +
            $"Mouse look · {N(GameAction.CabView)} cab view · {N(GameAction.Interact)} get out";

        static string N(GameAction a) => Controls.N(a);
    }
}
