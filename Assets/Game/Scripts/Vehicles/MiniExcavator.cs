using FPSBase.Core;
using FPSBase.Mining;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace FPSBase.Vehicles
{
    /// <summary>
    /// Tracked excavator: drive on tracks, swing the house, move boom / stick / bucket.
    /// Two control schemes (switch in Esc menu): Realistic ISO joysticks on keys, or Simplified mouse controls.
    /// Digs where the bucket tip is underground while curling or pulling the stick in; dumps when the bucket opens.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public partial class MiniExcavator : VehicleBase
    {
        [Header("Rig")]
        public Transform upper;        // swings
        public Transform boomPivot;
        /// <summary>(the buried check measures round the tracks and house, not out to where the arm reaches: VehicleBase.HullSkips)</summary>
        protected override bool HullSkips(Renderer r) => boomPivot != null && r.transform.IsChildOf(boomPivot);
        public Transform stickPivot;
        public Transform bucketPivot;
        public Transform bucketTip;
        public Transform bucketLoadVisual;
        [Tooltip("Which way the bucket opens, in the bucket load's parent frame (zero = work it out from the mesh).")]
        public Vector3 bucketMouth;

        [Header("Joint limits (deg)")]
        public Vector2 boomRange = new Vector2(-35f, 60f);     // + = raise
        public Vector2 stickRange = new Vector2(-155f, -35f);  // relative to boom, + = out
        public Vector2 bucketRange = new Vector2(-150f, 25f);  // relative to stick, - = curl
        public float boomSpeed = 28f, stickSpeed = 40f, bucketSpeed = 70f, swingSpeed = 40f;

        [Header("Tracks")]
        public float driveSpeed = 1.6f;   // m/s (mini excavators are slow)
        /// <summary>The last step's pull (see RealPull).</summary>
        public RealPull.Step Pull { get; private set; }
        public float turnSpeed = 35f;     // deg/s

        [Header("Bucket")]
        public float bucketCapacity = 0.08f; // m^3
        public float digRate = 0.12f;        // m^3/s at full input
        /// <summary>(tests) false: a full grain bucket cuts on at full rate (the old way). GrainHeaped: how full (of its rated size) it heaps.</summary>
        public static bool GrainFullStall = true; public static float GrainHeaped = 1.25f;
        /// <summary>(Dec 7 2026, "this bucket is considered 114% full when the dirt isn't even heaping in it") a grain stands for 1.25 L of dirt
        /// (GrainSim.Vg, at its packing of 0.42) but takes up only about two thirds of that in the bucket (grains lie at about 0.62): counted
        /// by the dirt they stand for, the 20 t's bucket was full at two thirds of its room, and what it cut on (4.6 m3 in one pull of the stick)
        /// was dropped behind it. On: full is when the room's full, a little heaped (GrainFullRoom of its rated size); off: the old count.</summary>
        public static bool GrainFullByRoom = true; public static float GrainFullRoom = 1.05f, GrainRoomPack = 0.62f;
        /// <summary>How much dirt (m3, as the grains count it) the bucket holds when it's full.</summary>
        public float GrainFullAt => GrainFullByRoom ? bucketCapacity * GrainFullRoom * GrainRoomPack / Mathf.Max(0.1f, FPSBase.Grains.GrainSim.Packing) : bucketCapacity * GrainHeaped;
        /// <summary>How full the bucket's room is (1 = its rated size), from the grains in it.</summary>
        public float GrainRoomFill => bucketCapacity > 0f && gTool != null ? gTool.Inside * FPSBase.Grains.GrainSim.Vg * (GrainFullByRoom ? Mathf.Max(0.1f, FPSBase.Grains.GrainSim.Packing) / GrainRoomPack : 1f) / bucketCapacity : 0f;
        /// <summary>(tests) how hard a full bucket holds the arm back: its drag (0..1), and the stall shoved on into the bank (power asked past the pump's).</summary>
        public static float FullDrag = 0.35f, FullStall = 1f;
        public float digRadius = 0.35f;
        public float dumpRate = 0.25f;       // m^3/s
        public float dumpAngle = -25f;       // bucket angle above which material pours out

        [Tooltip("Uniform size of this model (1 = 1.5 t mini). Scales ground checks.")]
        public float sizeScale = 1f;
        public float centerOfMassHeight = 0.15f;
        [Tooltip("Digging already-loose dirt (ripped, pushed or dumped) is this much faster.")]
        public float looseDigBonus = 1.6f;

        [Header("Front backfill blade (optional)")]
        public Transform blade;        // pivot on the undercarriage, + = raise
        public Transform bladeEdge;
        public float bladeWidth = 2f;
        public Vector2 bladeRange = new Vector2(-12f, 22f);
        public float bladeSpeed = 25f;
        float bladeAngle = 8f;

        [Header("Ground & dig resistance")]
        public TrackSuspension suspension = new TrackSuspension();
        [Tooltip("How far (m) the bucket tip can be forced below the dirt surface before the ground pushes back.")]
        public float allowedPenetration = -1f; // < 0 = from the bucket size
        [Tooltip("Overload (m past the allowed depth) at which the ground pushes back with the machine's full weight.")]
        public float resistanceTravel = 0.25f;
        /// <summary>0..1: how hard the ground is pushing back on the bucket, as a fraction of the machine's weight.</summary>
        public float Overload { get; private set; }
        public float MaxTilt { get; private set; }
        Collider[] tools;
        readonly System.Collections.Generic.HashSet<int> toolPiles = new();

        public MaterialLoad bucketLoad;
        string underBucket = "ground";
        Vector3 loadBaseScale, loadBasePos;

        float boom = 15f, stick = -95f, bucket = -60f, swing;
        Rigidbody rb;
        float trackInput, turnInput;

        void Awake()
        {
            if (HullFit.Off) HullFit.Undo(gameObject);
            rb = GetComponent<Rigidbody>();
            rb.centerOfMass = new Vector3(0f, centerOfMassHeight, 0f);
            rb.angularDamping = Mathf.Max(rb.angularDamping, 3f);
            suspension.Setup(rb, GetComponent<BoxCollider>(), false);
            BuildShell();
            if (GetComponent<BucketChain>() == null) gameObject.AddComponent<BucketChain>();
            if (bucketLoadVisual != null)
            {
                loadBaseScale = bucketLoadVisual.localScale; loadBasePos = bucketLoadVisual.localPosition;
                // the dirt in the bucket is live clumps: new ones come in at the teeth, the ones at the teeth leave first
                var cc = ClumpContainer.Attach(gameObject, bucketLoadVisual.parent, loadBasePos, loadBaseScale, bucketCapacity,
                    () => bucketLoad, () => bucketTip != null ? bucketTip.position : (Vector3?)null, () => bucketTip != null ? bucketTip.position : transform.position,
                    bucketLoadVisual.GetComponentsInChildren<Renderer>(true));
                cc.takeOut = v => bucketLoad.Take(v);
                cc.enterAt = () => scoopedAt;
                // the marker shows where the load lands once the bucket opens, not where the teeth are now
                var dmk = DumpMarker.Attach(gameObject, bucketTip, Mathf.Max(0.35f, digRadius * 1.3f));
                dmk.sourceAt = () => DumpAim;
                // (Dec 10 2026, "the drawn indicator in 3rd person is way off") its line runs from the bucket down to where the load lands, not
                // straight down from a spot out in the air past the bucket (where it's carried as it falls)
                dmk.lineFrom = () => gMode ? PourLip : DumpAim;
                // the builder knows which way the bucket opens; otherwise find it from the bucket's shape
                if (bucketMouth.sqrMagnitude > 0.01f) cc.SetMouth(bucketMouth.normalized);
                else cc.AutoMouth(bucketLoadVisual.GetComponentsInChildren<Renderer>(true));
                // the floor carries on out to the teeth: dirt sliding out rides over the lip plate, not through it
                if (bucketTip != null) cc.SetLip(bucketTip.position);
                // while the bucket is cutting into the ground the load is packed in: nothing falls out
                // (the bucket cuts its own way now, so the teeth are never buried: cutting just now counts)
                cc.packed = Packed;
                // real rocks lie in it (on steel plates over its closed sides) instead of snapping in
                RockShell.Add(gameObject, cc, bucketLoadVisual.parent, bucketTip, RockShell.SolidOf(bucketPivot));
            }
            tools = ToolColliders.Find(transform);
            ApplyPose();
            ArmWeightSetup();
        }

        void Start()
        {
            ToolColliders.IgnoreGround(tools);
            // Groundbreak's diesel smoke out of the stack (the builder marks its top; the mini's is a visible pipe)
            ExhaustSmoke.Attach(this, ExhaustPoint(), Mathf.Pow(Mathf.Max(500f, rb.mass) / 20000f, 1f / 3f));
            GrainFitWarm(); // (the bucket's steel for the clods, worked out in the background: MiniExcavatorPlates.cs)
        }

        [Header("Exhaust")]
        [Tooltip("The top of the exhaust stack: the smoke comes out here.")]
        public Transform exhaust;
        Transform ExhaustPoint()
        {
            if (exhaust != null) return exhaust;
            foreach (var t in GetComponentsInChildren<Transform>(true)) if (t.name == "Exhaust") return exhaust = t;
            return null;
        }

        // ------------------------------------------------------------------ the hydraulics' power (Groundbreak)
        /// <summary>(tests) false: the arm digs as fast whatever it's cutting (the old way: no power limit).</summary>
        public static bool PowerLimit = true;
        /// <summary>The cutting the hydraulics have the power for: this many times the dig rate (m³/s of unbroken ground).</summary>
        public static float PowerRate = 3.2f;
        /// <summary>(Dec 2 2026, "i just think the bucket fills too fast") How much of that the cutting really gets (1 = all of it, the old
        /// way). At 3.2 dig rates the arm went through unbroken ground at full speed whatever the bite, and cut a bucketful in a third
        /// of a second: a 20 t was half full after 0.6 s and 20 cm of pull. Now the hydraulics have the power for about 0.4 of a bucket
        /// of unbroken ground a second: a skim comes off at the arm's full speed, a proper bite slows the arm down in the dirt, as a real
        /// one does, and a bucket takes a good two seconds of pulling to fill. Loose dirt (dumped, pushed, dug before) costs a third of
        /// what unbroken ground does: it's light, and scoops up nearly as fast as the arm goes.</summary>
        public static float FillPace = 0.11f, LooseCost = 0.3f;
        /// <summary>The same for the bucket curling in. Its ram has the most force on the machine (the breakout force), and curling is
        /// how a bucket's filled and comes out of the bank: held to the stick's pace, a bucket buried in a bite took 7 seconds to curl
        /// round and most of what it had cut was left behind. A curl and a pull together are somewhere between.</summary>
        public static float CurlPace = 0.2f;   // (Dec 2026, "curl in slowly depending on how much dirt": 0.35 left power to spare through a full bite)
        /// <summary>How deep in (a size) the bucket's steel can be with the curl still cutting its way on, not held as against bedrock.</summary>
        public static float CurlFreeDepth = 0.65f;
        /// <summary>How far (a size) the curl's cut can fall behind the steel before the curl is down to its slowest; and that slowest.</summary>
        public static float CurlBehind = 0.12f, CurlSlowest = 0.12f;
        /// <summary>(tests) how much the last curl stalled in the dirt was slowed (1 = not).</summary>
        public float CurlSlowed { get; private set; } = 1f;
        /// <summary>The slowest the dig holds the rams to (of their full speed).</summary>
        static float SlowFloor => FillPace < 0.99f ? 0.15f : 0.25f;
        /// <summary>(tests) false: the clean-up bucket's edge leaves the ground as its cut left it (the old way), not evened out behind it.</summary>
        public static bool CleanGrades = true;
        /// <summary>(Dec 3 2026, "keep my bucket flat and pull towards me cut a small bit of dirt") a bucket held with its mouth up and pulled
        /// teeth first along the ground skims: the edge slices a layer off and it rides in over the lip. Only dragged mouth first did a
        /// bucket cut before, so a flat one was taken as stabbed in: the teeth crept and the stick stalled. (tests) false: the old way.</summary>
        public static bool FlatSkim = true;
        /// <summary>(Dec 3 2026, "the resistance is too great when digging currently ... add a slider to adjust it ... for the curl stick and boom
        /// and swing") the player's four digging resistance settings (the Game menu and the cab screen): how hard the dirt holds back each
        /// function, 1 as built. The stick and the curl: the power the cut costs (so the arm slows less, and cuts as fast as it goes); the boom
        /// and the swing: their share of the pump's slowing and of a heap's drag, and the swing's hold on a buried bucket.
        /// (tests) false: as built, whatever's set.</summary>
        public static bool ResistFromSettings = true;
        /// <summary>(tests) with ResistFromSettings off: all four settings at this.</summary>
        public static float TestResist = 1f;
        static float ResSwing => ResistFromSettings ? GameSettings.ExSwingResist : TestResist;
        static float ResBoom => ResistFromSettings ? GameSettings.ExBoomResist : TestResist;
        static float ResStick => ResistFromSettings ? GameSettings.ExStickResist : TestResist;
        static float ResCurl => ResistFromSettings ? GameSettings.ExBucketResist : TestResist;
        /// <summary>(Dec 5 2026, "add a slider for a full bucket aswell") how hard a full bucket holds the arm back (the setting; tests: TestFull).</summary>
        public static float TestFull = 1f;
        internal static float ResFull => ResistFromSettings ? GameSettings.ExFullResist : TestFull;
        /// <summary>(tests) what the last dig step saw: how hard the levers were pushed, how the edge moved against the mouth and the teeth.</summary>
        /// <summary>(tests) the last frame's scoop test, as words: put together only when asked for (Dec 12 2026: it was made every frame).</summary>
        public string DbgScoop => $"dig {dbgDig:0.00}, tip {dbgTsp:0.00} m/s, steep {dbgSteep:0.00}, edge in {dbgEdgeIn}, mouth {dbgMouth:0.00} (up {Vector3.Dot(dbgMouth, Vector3.up):0.00}), along the mouth {(dbgTsp > 1e-4f ? Vector3.Dot(dbgVTip, dbgMouth) / dbgTsp : 0f):0.00}, along the teeth {(dbgTsp > 1e-4f ? Vector3.Dot(dbgVTip, dbgTeeth) / dbgTsp : 0f):0.00}";
        float dbgDig, dbgTsp, dbgSteep; bool dbgEdgeIn; Vector3 dbgMouth, dbgVTip, dbgTeeth;
        /// <summary>
        /// How much of the hydraulics' power the dig is asking for at the arm's speed (1 = all of it). Cutting costs power
        /// (clay more than sand, a deep bite more than a skim): past full power the rams slow to what the power can push
        /// (DigSlow), the pressure is at the relief setting and the engine lugs.
        /// </summary>
        public float DigPower { get; private set; }
        /// <summary>1: the rams at full speed; less: held back by the dig (the hydraulics at full power).</summary>
        public float DigSlow { get; private set; } = 1f;
        /// <summary>0..1: the hydraulic pressure (1 = at the relief setting).</summary>
        public float HydPressure { get; private set; }
        /// <summary>The relief valve is blowing: a ram held against something it can't move.</summary>
        public bool ReliefBlowing { get; private set; }
        float digPowerNow;
        bool stalledNow, endStopNow;

        // after the frame's dig: how hard it was, and so how fast the rams can go on the next
        void PowerStep(float dt)
        {
            DigPower = digPowerNow;
            // (what the dig would ask for at full speed: the arm was already slowed this frame)
            float ask = digPowerNow / Mathf.Max(SlowFloor, DigSlow);
            float want = PowerLimit && ask > 1f ? Mathf.Max(SlowFloor, 1f / ask) : 1f;
            DigSlow = Mathf.MoveTowards(DigSlow, want, dt * (want < DigSlow ? 4f : 1.5f));
            float p = Mathf.Clamp01(ask);
            if (HeapDrag > 0.05f) p = Mathf.Max(p, 0.5f + 0.5f * HeapDrag);
            if (SwingHeld > 0.2f) p = Mathf.Max(p, 0.7f + 0.3f * SwingHeld);
            if (stalledNow || endStopNow) p = 1f;
            HydPressure = p;
            ReliefBlowing = stalledNow || endStopNow || SwingHeld > 0.5f || (PowerLimit && ask > 1.25f);
            pressureAmount = p; reliefAmount = ReliefBlowing ? 1f : 0f;
        }

        protected override void OnEnterVehicle() => rb.isKinematic = false;

        protected override void DriveUpdate(float dt)
        {
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            bool simplified = GameSettings.ExcavatorControls == ExcavatorControlMode.Simplified && !FPSBase.VR.Vr.On; // (VR: the mouse isn't to hand)
            armOnMouse = simplified;
            if (vehicleCamera != null) vehicleCamera.AllowMouse = !simplified;

            float boomIn, stickIn, bucketIn, swingIn;
            if (!simplified)
            {
                // ISO pattern. Left stick: W/S = stick out/in, A/D = swing. Right stick: I/K = boom down/up, J/L = bucket curl/dump.
                stickIn = Controls.Axis(GameAction.StickOut, GameAction.StickIn);
                swingIn = Controls.Axis(GameAction.SwingRight, GameAction.SwingLeft);
                boomIn = Controls.Axis(GameAction.BoomUp, GameAction.BoomDown);
                bucketIn = Controls.Axis(GameAction.ExBucketDump, GameAction.ExBucketCurl);
                trackInput = Controls.Axis(GameAction.TracksForward, GameAction.TracksBack);
                turnInput = Controls.Axis(GameAction.TracksRight, GameAction.TracksLeft);
                // (Dec 11 2026) each track on its own (controller: LT / RT forward, LB / RB back): both the same way go straight, one
                // alone pivots round the other, opposite ways spins on the spot
                float lTrack = Controls.Axis(GameAction.LeftTrackForward, GameAction.LeftTrackBack), rTrack = Controls.Axis(GameAction.RightTrackForward, GameAction.RightTrackBack);
                trackInput = Mathf.Clamp(trackInput + (lTrack + rTrack) * 0.5f, -1f, 1f);
                turnInput = Mathf.Clamp(turnInput + (lTrack - rTrack) * 0.5f, -1f, 1f);
                // controller (the triggers set back to drive both tracks): while a trigger drives the tracks, the left stick steers them
                var gp = Gamepad.current;
                bool triggersDrive = Controls.PadOf(GameAction.TracksForward) == Pad.RT || Controls.PadOf(GameAction.TracksForward) == Pad.LT;
                if (triggersDrive && gp != null && !(GameUI.Instance != null && GameUI.Instance.BlocksGameplay) && Mathf.Max(gp.leftTrigger.ReadValue(), gp.rightTrigger.ReadValue()) > 0.1f)
                {
                    float sx = gp.leftStick.ReadValue().x;
                    turnInput = Mathf.Clamp(turnInput + sx, -1f, 1f);
                    swingIn = Mathf.Clamp(swingIn - sx, -1f, 1f);
                }
            }
            else
            {
                Vector2 md = mouse.delta.ReadValue() * GameSettings.MouseSensitivity * 0.05f;
                swingIn = Mathf.Clamp(md.x, -1.5f, 1.5f);
                boomIn = Mathf.Clamp(md.y, -1.5f, 1.5f);
                float scroll = mouse.scroll.ReadValue().y;
                stickIn = Mathf.Clamp(scroll * 0.05f, -3f, 3f) * 3f;
                bucketIn = (mouse.rightButton.isPressed ? 1f : 0f) - (mouse.leftButton.isPressed ? 1f : 0f);
                if (mouse.leftButton.isPressed) stickIn -= 0.4f; // digging pulls the stick in a little, like a real dig cycle
                trackInput = Controls.Axis(GameAction.DriveForward, GameAction.DriveBack);
                turnInput = Controls.Axis(GameAction.SteerRight, GameAction.SteerLeft);
            }

            float bladeIn = blade != null ? Controls.Axis(GameAction.ExBladeUp, GameAction.ExBladeDown) : 0f;
            HitchKeys(); // (the quick hitch: MiniExcavatorBuckets.cs)
            Operate(boomIn, stickIn, bucketIn, swingIn, bladeIn, dt);
        }

        ClumpContainer rockBoxC; bool rockBoxLooked;
        ClumpContainer rockBox { get { if (!rockBoxLooked) { rockBoxC = GetComponent<ClumpContainer>(); rockBoxLooked = true; } return rockBoxC; } }
        Vector3 lastTip; bool hasLastTip;
        /// <summary>Dirt the bucket spread last frame (m^3).</summary>
        public float LastSpread { get; private set; }

        // ---- the bucket's steel: points all over its shell, so it cuts the ground in its own shape
        Vector3[] shellLocal, shellW, shellPrev, shellVel;
        float shellSpan = 1f; // (the bucket's longest side)
        Vector3[] sweepW, sweepV; float[] sweepL; bool[] sweepS; // (the shell plus the teeth's path since the last frame)
        float[] shellLim; bool[] shellScoop, shellTooth;
        bool shellHasPrev;
        Vector3 shellMid;
        Vector3? scoopedAt;
        // the boom and stick: they can't go into the ground at all (they push back on the machine instead)
        Vector3[] armLocal; Transform[] armFrame;
        // (Dec 2026, "I need more frames") the points looked at against the ground each step: the ones that stick out furthest every way
        // (they're the ones that touch first), the teeth, and a share of the rest. It was half of all the bucket's points and every one
        // of the arm's (up to 14 000 a step, for each excavator, parked or not: 0.3 ms each)
        int[] shellKey, armKey;
        /// <summary>(tests) false: half the bucket's points and all the arm's, every step (the way before).</summary>
        public static bool KeyPoints = true;
        /// <summary>(tests) how many points are looked at against the ground a step, and how many there are.</summary>
        public int KeyPointCount => (shellKey != null ? shellKey.Length : 0) + (armKey != null ? armKey.Length : 0);
        public int AllPointCount => (shellLocal != null ? shellLocal.Length : 0) + (armLocal != null ? armLocal.Length : 0);
        static Vector3[] keyDirs;

        /// <summary>The points of `p[from..to)` that stick out furthest in each of `dirs` directions, any `keep` picks, and every `every`th.</summary>
        static void Keys(Vector3[] p, int from, int to, int dirs, int every, System.Func<int, bool> keep, System.Collections.Generic.List<int> into)
        {
            if (keyDirs == null)
            {
                keyDirs = new Vector3[192];
                for (int d = 0; d < keyDirs.Length; d++)
                {
                    float y = 1f - 2f * (d + 0.5f) / keyDirs.Length, r = Mathf.Sqrt(Mathf.Max(0f, 1f - y * y)), a = d * 2.39996323f;
                    keyDirs[d] = new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r);
                }
            }
            int n = to - from;
            if (n <= 0) return;
            var mark = new bool[n];
            for (int d = 0; d < dirs; d++)
            {
                Vector3 dir = keyDirs[d * keyDirs.Length / dirs]; int best = 0; float bd = float.MinValue;
                for (int i = 0; i < n; i++) { Vector3 q = p[from + i]; float s = q.x * dir.x + q.y * dir.y + q.z * dir.z; if (s > bd) { bd = s; best = i; } }
                mark[best] = true;
            }
            for (int i = 0; i < n; i++) if (mark[i] || i % every == 0 || (keep != null && keep(from + i))) into.Add(from + i);
        }
        /// <summary>Points on the bucket's steel (for the test).</summary>
        public int ShellPoints => shellLocal != null ? shellLocal.Length : 0;
        /// <summary>(tests) the bucket's steel points where they are now, in the world.</summary>
        public Vector3[] ShellWorld()
        {
            if (shellLocal == null || bucketPivot == null) return new Vector3[0];
            var m = bucketPivot.localToWorldMatrix; var w = new Vector3[shellLocal.Length];
            for (int i = 0; i < w.Length; i++) w[i] = m.MultiplyPoint3x4(shellLocal[i]);
            return w;
        }
        /// <summary>How deep the bucket's steel is under the drawn dirt right now, at its deepest point (m; for the test).</summary>
        public float DeepestInDirt()
        {
            var site = DigSite.At(bucketTip != null ? bucketTip.position : transform.position) /* (the ground under the tool: out in the country the next piece may hold it) */;
            if (site == null || shellLocal == null) return 0f;
            var m = bucketPivot.localToWorldMatrix;
            float d = 0f;
            for (int i = 0; i < shellLocal.Length; i++)
            {
                Vector3 p = m.MultiplyPoint3x4(shellLocal[i]);
                if (site.Contains(p)) d = Mathf.Max(d, site.SurfaceY(p) - p.y);
            }
            return d;
        }
        /// <summary>(tests) false: the swing moves a buried bucket as freely as one in the air, the old way.</summary>
        public static bool SwingResist = true;
        /// <summary>How much the dirt round the bucket held the swing back last frame (0 free .. 1 buried).</summary>
        public float SwingHeld { get; private set; }
        /// <summary>(Nov 29 2026, "if u hit a hill with your counter weight you should feel the hydralics stop and have to give it more swing to
        /// push the dirt out of the way") how hard the dirt in the way of the back of the house holds the swing back now (0..1).</summary>
        public float HouseHeld { get; private set; }
        /// <summary>(tests) false: the house swings through dirt as if it weren't there (the old way).</summary>
        public static bool HouseResist = true;
        /// <summary>(tests) dirt the back of the house has shoved out of its way (m3).</summary>
        public float HouseShoved;
        /// <summary>(tests) the points round the house's steel it feels the dirt at.</summary>
        public int HousePointCount { get { HousePoints(); return houseLocal != null ? houseLocal.Length : 0; } }
        /// <summary>(tests) how far out from the turntable the house's steel reaches (m), and how low its bottom is in its own frame.</summary>
        public float HouseReach { get { HousePoints(); float r = 0f; if (houseLocal != null) foreach (var p in houseLocal) r = Mathf.Max(r, new Vector2(p.x, p.z).magnitude); return r; } }
        /// <summary>(tests) what the house feels swung each way, and the most dirt over any of its points where they are.</summary>
        public string HouseProbe()
        {
            HousePoints();
            var site = DigSite.At(upper.position);
            float most = -99f, lo = 99f, hi = -99f; int inSite = 0;
            if (houseLocal != null && site != null)
            {
                var m = upper.localToWorldMatrix;
                foreach (var lp in houseLocal) { Vector3 p = m.MultiplyPoint3x4(lp); lo = Mathf.Min(lo, p.y); hi = Mathf.Max(hi, p.y); if (!site.Contains(p)) continue; inSite++; most = Mathf.Max(most, site.SurfaceY(p) - p.y); }
            }
            return $"swung + {HouseBuried(1f, 0f):0.00}, swung - {HouseBuried(-1f, 0f):0.00}; {inSite} points on the dig ground, from {lo:0.00} to {hi:0.00} up, the dirt over them by {most:0.00} m at most; site {(site != null ? site.name : "none")}";
        }
        Vector3[] houseLocal; Collider[] houseCols; float houseNorm = 1f, houseReach;
        /// <summary>(tests) how far the dirt stands over the bottom of the house's steel where it is now, at most (m): the loose
        /// and unbroken ground as the dig ground has it, the unbroken ground alone, and the ground as the physics has it.</summary>
        public void HouseOver(out float data, out float native, out float coll, out Vector3 where)
        {
            data = native = coll = -99f; where = Vector3.zero;
            HousePoints();
            var site = DigSite.At(upper.position);
            if (houseCols == null || site == null) return;
            foreach (var c in houseCols)
            {
                var bx = c as BoxCollider; if (bx == null) continue;
                for (int ix = 0; ix <= 10; ix++)
                    for (int iz = 0; iz <= 10; iz++)
                    {
                        Vector3 p = bx.transform.TransformPoint(bx.center + new Vector3(bx.size.x * (ix / 10f - 0.5f), -bx.size.y * 0.5f, bx.size.z * (iz / 10f - 0.5f)));
                        if (!site.Contains(p)) continue;
                        float d = site.SurfaceY(p) - p.y; if (d > data) { data = d; where = upper.InverseTransformPoint(p); }
                        native = Mathf.Max(native, site.NativeY(p) - p.y);
                        foreach (var h in Physics.RaycastAll(p + Vector3.up * 8f, Vector3.down, 12f, ~0, QueryTriggerInteraction.Ignore))
                            if (DigSite.IsSiteCollider(h.collider)) coll = Mathf.Max(coll, h.point.y - p.y);
                    }
            }
        }
        /// <summary>(tests) false: the house feels the dirt at five points a side however big it is (the old way).</summary>
        public static bool HouseDense = true;

        /// <summary>The house's steel (not the arm): the bottom corners and edges of its boxes, in the house's frame.</summary>
        void HousePoints()
        {
            if (houseLocal != null || upper == null) return;
            var pts = new System.Collections.Generic.List<Vector3>();
            var cols = new System.Collections.Generic.List<Collider>();
            foreach (var bc in upper.GetComponentsInChildren<Collider>())
            {
                // (the fitted boxes are left out: the house still feels the dirt where its old rough box stood, which holds them all)
                if (bc.isTrigger || HullFit.IsFit(bc) || (boomPivot != null && bc.transform.IsChildOf(boomPivot))) continue;
                // (its box in its own frame: a box's own, a mesh's bounds, a capsule's or sphere's outline)
                Vector3 c, h;
                if (bc is BoxCollider bx) { c = bx.center; h = bx.size * 0.5f; }
                else if (bc is MeshCollider mc && mc.sharedMesh != null) { c = mc.sharedMesh.bounds.center; h = mc.sharedMesh.bounds.extents; }
                else if (bc is CapsuleCollider cc) { c = cc.center; h = Vector3.one * cc.radius; h[cc.direction] = cc.height * 0.5f; }
                else if (bc is SphereCollider sc) { c = sc.center; h = Vector3.one * sc.radius; }
                else continue;
                cols.Add(bc);
                // the bottom face (its -y in its own frame) and the lower half of its sides: what meets a bank as it comes round
                // (Dec 2026: the big machines swung hard into a bank were thrown 15 to 25 degrees. The house is one box, felt at five
                // points a side: on a 50 t they're nearly two metres apart, and each clears a strip of dirt a good half metre wide in
                // front of itself. The ground between the strips was never cut, the steel went into it and the ground threw the
                // machine out again. Now the points stand no further apart than the strips are wide)
                Vector3 ls = bc.transform.lossyScale;
                float gap = HouseDense ? 0.5f : 1e6f;
                int nx = Mathf.Clamp(Mathf.CeilToInt(2f * h.x * Mathf.Abs(ls.x) / gap), 4, 28), nz = Mathf.Clamp(Mathf.CeilToInt(2f * h.z * Mathf.Abs(ls.z) / gap), 4, 28);
                for (int ix = 0; ix <= nx; ix++)
                    for (int iz = 0; iz <= nz; iz++)
                    {
                        if (ix != 0 && ix != nx && iz != 0 && iz != nz) continue; // (the rim only)
                        foreach (float fy in new[] { -1f, -0.4f })
                            pts.Add(upper.InverseTransformPoint(bc.transform.TransformPoint(c + new Vector3(h.x * (2f * ix / nx - 1f), h.y * fy, h.z * (2f * iz / nz - 1f)))));
                    }
            }
            houseLocal = pts.ToArray(); houseCols = cols.ToArray();
            houseNorm = cols.Count > 0 ? Mathf.Max(1f, pts.Count / (32f * cols.Count)) : 1f;
            houseReach = 0f; foreach (var hp in houseLocal) houseReach = Mathf.Max(houseReach, new Vector2(hp.x, hp.z).magnitude);
        }

        /// <summary>How much dirt stands in the way of the back and sides of the house swung this way (0..1), and shoves some aside if `shove` (m a step of unbroken ground).</summary>
        float HouseBuried(float swingDir, float shove) => HouseBuried(swingDir, shove, out _);
        /// <summary>(tests) how fast (m of unbroken ground a physics step, for a machine of size 1) the back of the house swung hard
        /// into a bank cuts it away, and whether the swing waits for it (off: the old way, it came on at half speed whatever stood there).</summary>
        public static float HouseShoveRate = 0.012f; public static bool HouseWaits = true;
        /// <summary>As above; `wall`: unbroken ground still stands right in front of the steel, where it would be in a few steps.</summary>
        float HouseBuried(float swingDir, float shove, out bool wall)
        {
            wall = false;
            HousePoints();
            if (houseLocal == null || houseLocal.Length == 0) return 0f;
            var site = DigSite.At(upper.position);
            if (site == null) return 0f;
            Vector3 axis = upper.position, up = transform.up; float sgn = Mathf.Sign(swingDir);
            float ahead = Mathf.Max(0.3f * sizeScale, 3f * site.Cell);
            float sum = 0f; int n = 0;
            var m = upper.localToWorldMatrix;
            float movedNow = 0f; Vector3 movedAt = Vector3.zero, movedTan = Vector3.forward;
            for (int i = 0; i < houseLocal.Length; i++)
            {
                Vector3 p = m.MultiplyPoint3x4(houseLocal[i]);
                Vector3 r = p - axis; r -= up * Vector3.Dot(r, up);
                if (r.sqrMagnitude < 0.25f) continue; // (by the turntable: barely moves)
                Vector3 tan = Vector3.Cross(up, r).normalized * sgn; tan.y = 0f;
                Vector3 q = p + tan * ahead;
                n++;
                if (!site.Contains(q)) continue;
                // (right in front of it, a hand or two on: ground that has never been dug standing over the steel there is a wall)
                Vector3 q1 = p + tan * (0.1f * sizeScale + 0.05f);
                bool wallHere = site.Contains(q1) && site.NativeY(q1) > p.y + 0.06f;
                if (wallHere) wall = true;
                float over = site.SurfaceY(q) - p.y;
                // (a sliver of unbroken ground right at the steel with nothing standing further on is cut away too, or the swing
                // waited on it for good)
                if (over <= 0.02f && !(HouseDense && wallHere)) continue;
                bool hard = (HouseDense && wallHere) || site.NativeY(q) > p.y + 0.02f;
                sum += hard ? 1f : Mathf.Clamp01(over / (0.35f * sizeScale)) * 0.9f;
                if (shove > 0f)
                {
                    float moved;
                    if (HouseDense)
                    {
                        // (Dec 2026: and the dirt goes outward, up onto the bank past the reach of the house, straight onto the ground
                        // there. Shoved on ahead as clods it rolled back down into the cut the machine stood in and under its own
                        // tracks: six cubic metres of it lifted a 100 t most of a metre on one side and tipped it 15 degrees. The patch
                        // cleared starts at the steel itself and is as long, the way it's swinging, as it goes in a moment)
                        Vector3 rn = new Vector3(r.x, 0f, r.z).normalized;
                        float half = Mathf.Max(0.3f, 0.12f * sizeScale);
                        bool pc = DigSite.PushClods; DigSite.PushClods = false;
                        // (spread over a ring a few metres wide out there: all of it in one narrow band stood a metre high and slumped
                        // straight back down into the cut)
                        float outBy = Mathf.Max(0.5f, houseReach - r.magnitude + 0.6f + 0.1f * sizeScale) + Random.Range(0f, 1.5f + 0.5f * sizeScale);
                        try { moved = site.Spread(p + tan * half, rn, 2f * half, p.y - 0.03f, outBy, shove, out _); }
                        finally { DigSite.PushClods = pc; }
                        if (moved > movedNow) { movedAt = p; movedTan = tan; }
                        movedNow += moved;
                    }
                    else moved = site.Spread(p + tan * (ahead * 0.5f), tan, Mathf.Max(0.35f, 0.25f * sizeScale), p.y - 0.03f, 0.4f + 0.15f * sizeScale, shove, out _);
                    HouseShoved += moved;
                }
            }
            // (a few points deep in a bank is a counterweight against it: it doesn't take the whole rim)
            // (dust where the steel scrapes the bank)
            if (movedNow > 0f) FPSBase.World.DigDust.Bite(upper, movedAt, Vector3.up * (0.3f * sizeScale), movedNow / Mathf.Max(Time.deltaTime, 1e-4f));
            return n > 0 ? Mathf.Clamp01(sum / (4f * houseNorm)) : 0f;
        }

        /// <summary>
        /// How much dirt stands right beside the bucket the way it's swinging (`swingDir` +1 / -1; 0: either side,
        /// whichever has more), as a share of the bucket's steel (0..1): the dirt it would have to shove sideways.
        /// Unbroken ground counts in full, loose dirt by how deep the steel is under it. (A bucket down in its own cut has the
        /// cut's walls either side of it.)
        /// </summary>
        public float SideBuried(float swingDir = 0f)
        {
            if (swingDir == 0f) return Mathf.Max(SideBuried(1f), SideBuried(-1f));
            var site = DigSite.At(bucketTip != null ? bucketTip.position : transform.position) /* (the ground under the tool: out in the country the next piece may hold it) */;
            if (site == null || shellLocal == null || bucketPivot == null) return 0f;
            var m = bucketPivot.localToWorldMatrix;
            Vector3 axis = transform.position, up = transform.up;
            float ahead = Mathf.Max(Mathf.Max(0.12f, 0.1f * sizeScale), 1.6f * site.Cell), sgn = Mathf.Sign(swingDir);
            // the bucket's middle, and the way its steel moves round the machine's upright as it swings (+ turns right)
            Vector3 c = Vector3.zero;
            for (int i = 0; i < shellLocal.Length; i++) c += m.MultiplyPoint3x4(shellLocal[i]);
            c /= shellLocal.Length;
            Vector3 tan = Vector3.Cross(up, c - axis); tan.y = 0f;
            if (tan.sqrMagnitude < 1e-6f) return 0f;
            tan = tan.normalized * sgn;
            // how far the bucket's side reaches that way, so every point is read just past its leading side (the
            // bucket's own hole in the dirt doesn't count; the dirt standing beside it does)
            float reach = 0f;
            for (int i = 0; i < shellLocal.Length; i++) reach = Mathf.Max(reach, Vector3.Dot(m.MultiplyPoint3x4(shellLocal[i]) - c, tan));
            float sum = 0f; int n = 0;
            for (int i = 0; i < shellLocal.Length; i += 3)
            {
                Vector3 p = m.MultiplyPoint3x4(shellLocal[i]);
                n++;
                Vector3 q = p + tan * (reach + ahead - Vector3.Dot(p - c, tan));
                if (!site.Contains(q)) continue;
                if (site.NativeY(q) > q.y + 0.02f) sum += 1f;
                // loose dirt: the deeper the steel is under it, the harder it is to shove aside (a bucket buried in a
                // heap has the whole heap's weight on the dirt in its way)
                else { float over = site.SurfaceY(q) - q.y; if (over > 0.02f) sum += 0.85f * Mathf.Clamp01(over / (0.5f * sizeScale)); }
            }
            return n > 0 ? sum / n : 0f;
        }

        /// <summary>Whether the bucket was being dragged mouth first through the dirt last frame (for the test).</summary>
        public bool LastScooping { get; private set; }
        /// <summary>Dirt the bucket took in through its mouth last frame (m^3).</summary>
        public float LastScooped { get; private set; }
        /// <summary>How far any steel was in the unbroken ground past what it may (m), last physics step (for the test).</summary>
        public float LastPenetration { get; private set; }

        internal static void SampleMeshes(Transform root, System.Func<Transform, bool> skip, float step, int cap,
            System.Action<Vector3, Transform> add)
        {
            float q = step * 0.7f;
            var seen = new System.Collections.Generic.HashSet<long>();
            int count = 0;
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (skip(mf.transform)) continue;
                var mesh = mf.sharedMesh;
                if (mesh == null) continue;
                var m = mf.transform.localToWorldMatrix;
                void AddW(Vector3 w)
                {
                    long key = ((long)Mathf.RoundToInt(w.x / q) * 73856093L) ^ ((long)Mathf.RoundToInt(w.y / q) * 19349663L) ^ ((long)Mathf.RoundToInt(w.z / q) * 83492791L);
                    if (count < cap && seen.Add(key)) { add(w, mf.transform); count++; }
                }
                void Tri(Vector3 a, Vector3 b, Vector3 c)
                {
                    float L = Mathf.Max((b - a).magnitude, Mathf.Max((c - a).magnitude, (c - b).magnitude));
                    int k = Mathf.Clamp(Mathf.CeilToInt(L / step), 1, 80);
                    for (int u = 0; u <= k; u++)
                        for (int w = 0; u + w <= k; w++)
                            AddW(a + (b - a) * (u / (float)k) + (c - a) * (w / (float)k));
                }
                if (mesh.isReadable)
                {
                    var v = mesh.vertices; var t = mesh.triangles;
                    for (int i = 0; i + 2 < t.Length && count < cap; i += 3)
                        Tri(m.MultiplyPoint3x4(v[t[i]]), m.MultiplyPoint3x4(v[t[i + 1]]), m.MultiplyPoint3x4(v[t[i + 2]]));
                }
                else
                {
                    // can't read the mesh: its box
                    var bb = mesh.bounds;
                    Vector3 C(int i) => m.MultiplyPoint3x4(bb.center + Vector3.Scale(bb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
                    int[] f = { 0, 1, 3, 2, 4, 5, 7, 6, 0, 1, 5, 4, 2, 3, 7, 6, 0, 2, 6, 4, 1, 3, 7, 5 };
                    for (int i = 0; i < 24; i += 4) { Tri(C(f[i]), C(f[i + 1]), C(f[i + 2])); Tri(C(f[i]), C(f[i + 2]), C(f[i + 3])); }
                }
            }
        }

        /// <summary>
        /// Sample the bucket's steel (every plate, the teeth, the cutting edge) as points in the bucket's frame, and
        /// mark the ones at the teeth; the teeth also get a hitbox of their own (they used to poke through things).
        /// The boom and stick are sampled too, more coarsely: they push back on the machine if forced into the ground.
        /// </summary>
        void BuildShell()
        {
            if (bucketPivot == null || bucketTip == null) return;
            var pts = new System.Collections.Generic.List<Vector3>();
            var toLocal = bucketPivot.worldToLocalMatrix;
            float step = Mathf.Clamp(0.045f * Mathf.Max(1f, sizeScale), 0.04f, 0.09f);
            bool NotSteel(Transform t) =>
                (bucketLoadVisual != null && t.IsChildOf(bucketLoadVisual)) || t.name.Contains("Load") || t.name.Contains("dirt");
            SampleMeshes(bucketPivot, NotSteel, step, 20000, (w, _) => pts.Add(toLocal.MultiplyPoint3x4(w)));
            if (pts.Count == 0) return;
            shellLocal = pts.ToArray();
            int n = shellLocal.Length;
            shellW = new Vector3[n]; shellPrev = new Vector3[n]; shellVel = new Vector3[n];
            shellLim = new float[n]; shellScoop = new bool[n]; shellTooth = new bool[n];
            // the teeth and cutting edge: the points near the tip
            Vector3 tipL = toLocal.MultiplyPoint3x4(bucketTip.position);
            var all = new Bounds(shellLocal[0], Vector3.zero);
            foreach (var p in shellLocal) all.Encapsulate(p);
            shellMid = all.center;
            shellSpan = Mathf.Max(all.size.x, all.size.y, all.size.z);
            float teethR = Mathf.Max(0.09f, all.size.magnitude * 0.16f);
            Bounds teeth = default; bool any = false;
            for (int i = 0; i < n; i++)
            {
                if ((shellLocal[i] - tipL).magnitude > teethR) continue;
                shellTooth[i] = true;
                if (!any) { teeth = new Bounds(shellLocal[i], Vector3.zero); any = true; } else teeth.Encapsulate(shellLocal[i]);
            }
            if (any && bucketPivot.Find("Tool Teeth") == null)
            {
                var go = new GameObject("Tool Teeth");
                go.transform.SetParent(bucketPivot, false);
                if (HullFit.ToolsExact(bucketPivot)) go.layer = HullFit.GhostLayer; // (the drawn steel is what hits)
                go.transform.localPosition = teeth.center;
                var bc = go.AddComponent<BoxCollider>();
                Vector3 sz = teeth.size, ls = bucketPivot.lossyScale;
                float thin = 0.03f / Mathf.Max(0.01f, Mathf.Abs(ls.x));
                bc.size = new Vector3(Mathf.Max(sz.x, thin), Mathf.Max(sz.y, thin), Mathf.Max(sz.z, thin));
            }

            // the arm: boom and stick steel (not the bucket), each point kept in the frame of the part it's on
            var arm = new System.Collections.Generic.List<Vector3>();
            var frames = new System.Collections.Generic.List<Transform>();
            Transform armRoot = boomPivot != null ? boomPivot : stickPivot;
            if (armRoot != null)
                SampleMeshes(armRoot, t => t.IsChildOf(bucketPivot) || NotSteel(t), step * 2.5f, 4000,
                    (w, t) => { arm.Add(t.InverseTransformPoint(w)); frames.Add(t); });
            armLocal = arm.ToArray(); armFrame = frames.ToArray();
            var keys = new System.Collections.Generic.List<int>();
            Keys(shellLocal, 0, shellLocal.Length, 192, 8, i => shellTooth[i] && i % 3 == 0, keys);
            shellKey = keys.ToArray();
            keys.Clear();
            for (int i = 0; i < armLocal.Length;)
            {
                int j = i; while (j < armLocal.Length && armFrame[j] == armFrame[i]) j++;
                Keys(armLocal, i, j, 48, 3, null, keys);
                i = j;
            }
            armKey = keys.ToArray();
        }

        /// <summary>
        /// The bucket in the ground: every bit of its steel cuts the dirt it moves through, in its own shape. Moving
        /// mouth first (curling, crowding, dragging in) the dirt it cuts goes in through the mouth: it really scoops.
        /// Moving any other way (curled out into a pile, swung sideways, the back pushed along) the steel shoves the
        /// dirt ahead of it like a small blade. The teeth bite into unbroken ground whichever way they go; the back
        /// of the bucket only scrapes it; and no more is cut than the machine has the force for (the rest of the
        /// bucket stays against the ground and pushes back: see DigResistance).
        /// </summary>
        /// <summary>The bucket is being pressed straight down on its bottom: it packs the dirt and lifts the machine instead of cutting.</summary>
        public bool Pressing { get; private set; }

        /// <summary>Half the bucket's width (m): spilled and shoved dirt spreads across it instead of piling up in a spike.</summary>
        float BucketHalfWidth()
        {
            if (bucketHalfWidth > 0f) return bucketHalfWidth;
            float lo = float.MaxValue, hi = float.MinValue;
            foreach (var p in shellLocal) { lo = Mathf.Min(lo, p.x); hi = Mathf.Max(hi, p.x); }
            bucketHalfWidth = hi > lo ? (hi - lo) * 0.5f * Mathf.Abs(bucketPivot.lossyScale.x) : 0.3f * sizeScale;
            return bucketHalfWidth;
        }
        float bucketHalfWidth, pressUntil = -10f;
        /// <summary>A full bucket drags its heap along in front (off: the old way, spilled off its back; for the tests' comparison).</summary>
        public static bool HeapAhead = true;
        /// <summary>0..1: how hard a heap in front of a full bucket is holding the arm back (it slows the rams).</summary>
        public float HeapDrag { get; private set; }
        /// <summary>Dirt (m³) the full bucket pushed along ahead of it this frame.</summary>
        public float LastHeaped { get; private set; }
        bool pressIntent;

        /// <summary>(tests) off: a bucket driven straight down scoops like one dragged through.</summary>
        public static bool StabResist = true;
        /// <summary>(tests) false: the resistance setting only changes how fast the mouth cuts, not the rest of the bucket (as before).</summary>
        public static bool DigSoftens = true;
        float digSoftNow;
        /// <summary>(tests) true: with the setting down the back and teeth also cut quicker and a steep stab still scoops.</summary>
        public static bool DigCutSoft = true;
        /// <summary>(tests) how much more than full a bucket cuts each second at 0% full-bucket resistance, in buckets (it spills behind the bucket).</summary>
        public static float PastFullRate = 0f;
        /// <summary>(tests) off: a bucket scoops when it's dragged mouth first, whether its cutting edge is in the ground or not.</summary>
        public static bool EdgeMustCut = true;
        /// <summary>(tests) how steeply the teeth went down last step (0 dragged through .. 1 stabbed straight in).</summary>
        public float LastSteep { get; private set; }

        void Carve(bool room, float digInput, float dt)
        {
            LastSpread = 0f; LastScooped = 0f; LastHeaped = 0f; scoopedAt = null; Pressing = false; digPowerNow = 0f;
            onLip *= Mathf.Exp(-dt / 0.6f); // (what didn't go in falls off the lip and is gone after a moment)
            HeapDrag = Mathf.MoveTowards(HeapDrag, 0f, dt * 2.5f);
            if (shellLocal == null || bucketTip == null || bucketPivot == null || HitchEmpty) return; // (no bucket on the quick hitch: nothing cuts)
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
            var site = DigSite.At(bucketTip.position);
            if (site == null || !site.Contains(bucketTip.position)) return;
            var cc = rockBox;
            Vector3 mouthW = cc != null && bucketLoadVisual != null ? (bucketLoadVisual.parent.rotation * cc.mouth).normalized : bucketPivot.up;
            // The bucket scoops only when it's dragged through the dirt mouth first (curling or pulling the stick in):
            // then the cutting edge slices the dirt off and it goes in through the mouth. Shoved straight down
            // the teeth only creep in a little and the rest of the steel just presses on the ground (which pushes the
            // machine up): you can't fill a bucket by stamping it in. The back or side first, it shoves loose dirt
            // along and barely scrapes the unbroken ground.
            // (Dec 6 2026, "even at 0% resistance it still can just lift the machine up trying to dig") digging (the stick or the curl working),
            // the resistance setting is how soft the ground is to the whole bucket, not only to its mouth: at 100% as before, the back only
            // scrapes and a bucket driven steeply down is stabbed in; turned down, the rest of the steel cuts what it's pushed into too (at 0%
            // seven times as fast) and a steep bite still scoops. It was a few cm a second whatever the setting, so with the stick and curl let
            // go quicker the bucket was driven into the ground faster than that and the ground lifted the machine: 0.7 m on the 20 t
            float digCs = LastInputs.bucket < -0.05f ? -LastInputs.bucket / (-LastInputs.bucket + Mathf.Abs(LastInputs.stick) + 1e-3f) : 0f;
            bool digWorking = Mathf.Abs(LastInputs.stick) > 0.05f || LastInputs.bucket < -0.05f;
            float soft = DigSoftens && digWorking ? 1f - Mathf.Clamp01(Mathf.Lerp(ResStick, ResCurl, digCs)) : 0f;
            digSoftNow = soft;
            if (!DigCutSoft) soft = 0f;   // (the steel cuts as at 100%; only the ground's push and the teeth's hold soften)
            // (the back and sides only twice as fast at 0%: seven times, they shaved 16 m3 of ground aside in a 20 t's dig, against 1 m3 at
            // 100%, and that was dirt the mouth never got: the bucket came up four-fifths full. What holds the machine down now is the
            // ground's softer push, in DigResistance)
            float scrape = 0.04f * sizeScale * dt * (1f + 1f * soft);
            Vector3 teethW = (bucketTip.position - m.MultiplyPoint3x4(shellMid)).normalized;
            Vector3 vTip = Vector3.zero; int nt = 0;
            for (int i = 0; i < n; i++) if (shellTooth[i]) { vTip += shellVel[i]; nt++; }
            if (nt > 0) vTip /= nt;
            float tsp = vTip.magnitude;
            // (the rams that drag a bucket through the dirt are the stick and the curl: the boom alone only presses)
            // (Nov 27 2026, "not enough resistance: boom and stick down and push, and it makes a bunch of clods") a bucket driven steeply down
            // into the ground is stabbed in, not dragged through it: it doesn't scoop, the teeth only creep and the rest presses (so the
            // ground pushes the machine up); a bit less steep, it cuts slower. Sweep it through at a shallower angle to fill it.
            float steep = tsp > 0.01f && StabResist ? Mathf.Clamp01((-vTip.y / tsp - 0.55f) / 0.3f) * (1f - soft) : 0f;
            // (Nov 27 2026, "dragged across the ground curled right in it fills, the dirt clips through the bottom and sides") only the cutting
            // edge scoops: with the bucket curled in, its mouth faces back and up and the teeth are in the air, and what its back scraped was
            // put in it through the steel. The edge has to be in the ground.
            bool edgeIn = !EdgeMustCut || site.SurfaceY(bucketTip.position) > bucketTip.position.y - 0.03f * sizeScale;
            bool scooping = digInput > 0.05f && tsp > 0.01f && Vector3.Dot(vTip, mouthW) > 0.2f * tsp && steep < 1f && edgeIn;
            dbgDig = digInput; dbgTsp = tsp; dbgSteep = steep; dbgEdgeIn = edgeIn; dbgMouth = mouthW; dbgVTip = vTip; dbgTeeth = teethW;
            // (a skim: the mouth facing up, the edge leading along the ground)
            if (!scooping && FlatSkim && digInput > 0.05f && tsp > 0.01f && steep < 1f && edgeIn && Vector3.Dot(mouthW, Vector3.up) > 0.45f && Vector3.Dot(vTip, teethW) > 0.6f * tsp && Vector3.Dot(vTip, mouthW) > -0.3f * tsp)
                scooping = true;
            bool teethIn = !scooping && tsp > 0.01f && Vector3.Dot(vTip, teethW) > 0.5f * tsp;
            float creep = 0.05f * sizeScale * dt * (1f + 6f * soft);
            // Pressed straight down on its flat bottom (taking the weight off the tracks to turn): the steel doesn't
            // cut or shove anything, it packs the dirt under it and the ground pushes the machine up (see Penetration).
            // (the boom held down with nothing else working is that.) Any steel going mostly straight down packs the
            // dirt under it rather than shoving it out of the way; teeth first, only the teeth creep in.
            // (held a moment so a frame where the stalled arm doesn't move, or the machine rocks, doesn't drop it)
            if (!scooping && pressIntent) pressUntil = Time.time + 0.4f;
            Pressing = !scooping && Time.time < pressUntil;
            for (int i = 0; i < n; i++)
            {
                Vector3 v = shellVel[i]; float sp = v.magnitude;
                if (sp < 0.01f || sp > 30f) { shellLim[i] = -1f; shellScoop[i] = false; continue; }
                if (teethIn && shellTooth[i]) { shellLim[i] = creep; shellScoop[i] = false; continue; }
                if (Pressing || (!scooping && v.y < -0.5f * sp)) { shellLim[i] = v.y < 0f ? -2f : -1f; shellScoop[i] = false; continue; }
                // (a full bucket still cuts when dragged: what it slices off can't get in, so it heaps up in front of
                // the mouth and gets pushed or pulled along with the bucket, like a little blade)
                shellScoop[i] = scooping;
                shellLim[i] = shellScoop[i] ? 10f : (scooping || teethIn) && shellTooth[i] ? creep : scrape;
            }
            LastScooping = scooping; LastSteep = steep;
            // how much unbroken ground the hydraulics can cut this frame (clay is slower, sand quicker)
            site.GroundNameAt(bucketTip.position, out float ease);
            if (ease <= 0f) ease = 1f;
            // (no more than about twice what the power's for: past that the steel is held up by the ground, not let through it. Without
            // this a hard bite still filled the bucket in two seconds with the arm slowed right down; with it, a good three)
            float curlShare = LastInputs.bucket < -0.05f ? -LastInputs.bucket / (-LastInputs.bucket + Mathf.Abs(LastInputs.stick) + 1e-3f) : 0f;
            float pace = FillPace < 0.99f ? Mathf.Lerp(FillPace / Mathf.Max(0.05f, ResStick), Mathf.Max(FillPace, CurlPace) / Mathf.Max(0.05f, ResCurl), curlShare) : FillPace;
            // (and turned down, the hydraulics can cut that much more each frame before the steel is held up by the ground: 0% four times as much)
            float budget = digRate * Mathf.Min(2.5f / Mathf.Max(0.25f, Mathf.Lerp(ResStick, ResCurl, curlShare)), PowerRate * pace * 2.2f) * ease * dt * Mathf.Lerp(1f, 0.3f, steep);
            double bankWas = DigSite.CutBankM3;
            // teeth that moved more than about a square since the last frame (a big bucket, or a slow frame) cut the
            // squares they passed through on the way as well, not just where they are now: else a stump of ground is
            // left standing in the middle of a bite
            Vector3[] cW = shellW, cV = shellVel; float[] cL = shellLim; bool[] cS = shellScoop; int cn = n;
            float sweepStep = site.Cell * 0.7f;
            for (int i = 0; i < n; i++)
            {
                if (!shellTooth[i] || shellLim[i] < 0f) continue;
                Vector3 d = shellVel[i] * dt;
                int extra = Mathf.Min(8, Mathf.FloorToInt(d.magnitude / sweepStep));
                if (extra <= 0) continue;
                if (cW == shellW)
                {
                    if (sweepW == null || sweepW.Length < n + 64) { int cap = n * 2 + 64; sweepW = new Vector3[cap]; sweepV = new Vector3[cap]; sweepL = new float[cap]; sweepS = new bool[cap]; }
                    System.Array.Copy(shellW, sweepW, n); System.Array.Copy(shellVel, sweepV, n);
                    System.Array.Copy(shellLim, sweepL, n); System.Array.Copy(shellScoop, sweepS, n);
                    cW = sweepW; cV = sweepV; cL = sweepL; cS = sweepS;
                }
                for (int j = 1; j <= extra && cn < cW.Length; j++)
                {
                    cW[cn] = shellW[i] - d * (j / (extra + 1f)); cV[cn] = shellVel[i]; cL[cn] = shellLim[i]; cS[cn] = shellScoop[i];
                    cn++;
                }
            }
            // only what the mouth slices through as it moves goes in: a stroke about as long as the bucket fills it
            // (pressed deep into loose dirt, a nudge of the stick used to put everything above the whole bucket in it at once)
            float stroke = scooping ? Mathf.Max(0f, Vector3.Dot(vTip, mouthW)) * dt : 0f;
            float scoopBudget = scooping ? bucketCapacity * (stroke / Mathf.Max(0.1f, shellSpan * 0.8f) + 0.01f) : float.MaxValue;
            // clods in the mouth or on the lip go in (the ones it cut last frame, and any lying where it scoops)
            float roomNow = Mathf.Max(0f, bucketCapacity * (scooping ? Mathf.Max(HoldFraction, 0.75f) : HoldFraction) - bucketLoad.volume - (cc != null ? cc.HeldRockVolume : 0f));
            if (gMode) { } // (grain dirt: the grains ride in or not by themselves)
            else if (PhysicalScoop && cc != null && Vector3.Dot(mouthW, Vector3.up) > -0.7f) TakeClodsIn(cc, roomNow);
            else if (PhysicalScoop && cc != null && scooping) StatMouthDown++;
            // (Nov 28 2026, "if i stick the excavator arm down in the ground i can go through the ground and just create a laggy hole of
            // clods") on grain dirt a bucket that's heaped full can't take more: what it can still cut is what fits (and a little that heaps
            // on the lip), and driven on into the bank the arm stalls against it at the relief setting, as a real one does. It cut on at
            // full rate before, every bit of it turned into clods: one pull of the 70 t's stick made 90 m3 of them
            float gRoom = float.MaxValue, gRoomIn = float.MaxValue;
            if (gMode && GrainFullStall && scooping)
            {
                gRoom = Mathf.Max(0f, GrainFullAt - GrainHeld());
                // (the drag is for a bucket that really is full: what it cut lately and is still falling in caps the cut, but dragged
                // the curl of a half-full one, and the load fell out as it slowly came round)
                gRoomIn = gTool != null ? Mathf.Max(0f, GrainFullAt - (gTool.Inside + gTool.RestoreInFlight) * FPSBase.Grains.GrainSim.Vg) : gRoom;
                // (the full bucket setting: under 100% it cuts on past full, the extra heaping up and spilling over, so the bank doesn't hold
                // the arm: at 0% up to one and a half more buckets a second). Not while curling: curling in is how a full bucket comes out of
                // the bank, and cutting on there only slowed the curl
                // (Dec 6 2026) curling too, when the setting's turned down: a full bucket curled on with the boom pressed couldn't cut, and the
                // steel stuck in the bank lifted the machine (the 50 t 0.6 m at 0%)
                // (Dec 7 2026, "spikes when digging with the 20 ton ... dirt build up behind the bucket") a fifth of a bucket a second at 0%, not
                // one and a half: the 20 t's dig at 0% cut 14.5 m3 past full, ten bucketfuls, all dropped behind it
                float pastFull = LastInputs.bucket > -0.1f || DigSoftens ? PastFullRate * Mathf.Max(0f, 1f - ResFull) : 0f;
                budget = Mathf.Min(budget, gRoom + bucketCapacity * (0.1f + pastFull) * dt);
            }
            float cut = site.CarveBelow(cW, cL, cS, cV, cn, budget, out var sc, out var pu, out var sAt, out var pAt);
            if (gRoom < float.MaxValue && edgeIn)
            {
                float over = Mathf.Clamp01(1f - gRoom / Mathf.Max(0.01f, bucketCapacity * 0.3f));   // 0 with room for a third of it, 1 full
                float overIn = Mathf.Clamp01(1f - gRoomIn / Mathf.Max(0.01f, bucketCapacity * 0.3f));
                // (Nov 29 2026, "the resistance when the bucket is full is to high") gentler: a full bucket drags a little (0.35, was 0.85),
                // shoved on into the bank the stick slows to half at most (was a quarter), and the curl is never held back by it: curling
                // in is how a full bucket comes out of the bank. The cut's still capped, so it makes no more clods
                if (overIn > 0f) HeapDrag = Mathf.Max(HeapDrag, FullDrag * overIn * ResFull);
                if (over > 0f && cut >= budget * 0.9f && LastInputs.bucket > -0.1f && ResFull > 0.01f) digPowerNow = Mathf.Max(digPowerNow, 1f + FullStall * over * ResFull);   // (the rams at their relief setting)
            }
            // (the power it took: cutting ground costs the hydraulics, harder ground more)
            // (unbroken ground at its full cost, bulked as it comes out; the loose dirt in the cut at a third of that, whatever the soil)
            float cutNative = Mathf.Min(cut, (float)(DigSite.CutBankM3 - bankWas) * 1.25f);
            float costly = FillPace < 0.99f ? cutNative + (cut - cutNative) * LooseCost * ease : cut;
            digPowerNow = Mathf.Max(digPowerNow, costly / Mathf.Max(1e-6f, digRate * PowerRate * pace * ease * dt));
            // (Dec 2 2026, "dosent leave the ground smooth enough ... when im just scraping with a clean up bucket") the clean-up bucket's
            // straight edge evens the strip it has just passed over, as a grader's moldboard does: what stood above the edge it cut off,
            // and the low spots behind it are filled to the line of the edge from the loose dirt it's rolling along in front
            // (Dec 7 2026, "clearing the bottom of a trench with the clean up bucket it seems to not make any progress digging down ... just
            // kinda caves in behind it", "the ground can move without turning into clods") only when it's dragged without scooping (smoothing,
            // not digging), only the dips of a few cm, and only from loose ground in front, not the clods it's digging: it filled what it had
            // just cut back up to the edge with the dirt in front of it, every frame, as ground
            if (CleanGrades && CleanBucketOn && tsp > 0.05f && edgeIn && !scooping)
            {
                Vector3 gradeV = vTip; gradeV.y = 0f;
                if (gradeV.sqrMagnitude > 0.0025f)
                {
                    Vector3 edgeHalf = bucketPivot.right * (BucketWidthNow * 0.47f);
                    site.GradeBehind(bucketTip.position - edgeHalf, bucketTip.position + edgeHalf, gradeV, Mathf.Max(0.01f, gradeV.magnitude * BucketWidthNow * 0.15f * dt), 0.04f * sizeScale, false);
                }
            }
            if (cut > 0f && scooping) lastCutAt = Time.time;
            if (cut > 0f) StatCut += cut;
            if (cut > 0f) FPSBase.World.DigDust.Bite(this, bucketTip.position, bucketTip.right * BucketHalfWidth(), cut / Mathf.Max(dt, 1e-4f)); // (dust where the teeth bite)
            if (cut <= 0f) return;
            if (gMode)
            {
                GrainCarve(site, sc, pu, sAt, pAt);
                strainAmount = Mathf.Max(strainAmount, Mathf.Clamp01(cut / dt / Mathf.Max(0.01f, digRate * 2f)));
                if (scooping && Random.value < 0.15f) PourFx.Dig(bucketTip.position);
                return;
            }
            if (!sc.IsEmpty)
            {
                // (dragged through the dirt, the ground packs the load in: an open bucket fills to three quarters before
                // what it cuts heaps up in front of it, not a fifth; right to the brim still takes curling it in)
                float space = Mathf.Max(0f, bucketCapacity * (scooping ? Mathf.Max(HoldFraction, 0.75f) : HoldFraction) - bucketLoad.volume - (cc != null ? cc.HeldRockVolume : 0f));
                // (clods already shaved off onto the lip and not in yet count too: else every frame sliced off a whole
                // bucket's room again and the extra was left heaped in front)
                if (PhysicalScoop) space = Mathf.Max(0f, space - (LipRides ? DirtGrains.OnLip(transform) * LipCounts : onLip));
                var into = sc.Take(Mathf.Min(space, scoopBudget)); // (the rest heaps up in front of the mouth)
                // the cutting edge slices it off into clods right there, on the lip: they ride in over it (next frame,
                // as the mouth comes on over them), not appearing inside the bucket
                bool asClods = false;
                if (PhysicalScoop && cc != null && !into.IsEmpty)
                {
                    // (along the lip, just behind the teeth, across the bucket's width: the dirt the edge shaves off rolls
                    // over it into the mouth. Put down where the cut was, under the bucket's floor on a deep bite, the
                    // mouth never came over it and it was left behind in a heap)
                    float hw0 = BucketHalfWidth();
                    // (at the edge itself, held by the ground about as still as it lay: the bucket slides on under it and
                    // it rides in over the lip. Put down a quarter of the way in, moving with the bucket, it was in the
                    // bucket the next frame: the dirt jumped in)
                    Vector3 lip = Vector3.Lerp(bucketTip.position, cc.BoxCenter, LipRides ? 0.04f : 0.25f), across = bucketPivot.right;
                    float lump = Mathf.Clamp(hw0 * 0.15f, 0.04f, 0.3f);
                    var part = into.Scaled(1f / 3f);
                    asClods = true;
                    for (int k = -1; k <= 1 && asClods; k++)
                    {
                        Vector3 p = lip + across * (k * hw0 * 0.55f);
                        if (cc.InMouth(p, 0.05f)) StatLipIn++; else StatLipOut++;
                        asClods = DirtGrains.Cut(p, Mathf.Max(site.Cell, hw0 * 0.4f), p.y - lump, p.y + lump, part, transform, false, Mathf.Clamp(hw0 * 0.01f, 0.006f, 0.022f), DirtGrains.BucketClodCap, true, Vector3.ClampMagnitude(vTip, 3f) * (LipRides ? 0.2f : 1f));
                        if (asClods) { into.Take(part.volume); onLip += part.volume; StatLip += part.volume; } // (what's left, if a cut finds no room, goes straight in)
                    }
                }
                if (!asClods && !into.IsEmpty) { bucketLoad.Add(into); LastScooped += into.volume; StatDirect += into.volume; }
                scoopedAt = sAt;
                if (!sc.IsEmpty) // heaped over: the full bucket drags the rest along in front of its mouth
                {
                    // (it goes the way the bucket is going: pulled in, the heap comes towards the machine; dropped off the
                    // back of the bucket it fell into the ditch just dug and filled it in again. Put down just clear of the
                    // mouth and spread wide across the bucket, the next frame's cut takes it on again, so it's shoved along
                    // like a little blade rather than piling into a spike, and the heap holds the arm back)
                    Vector3 ahead = Vector3.ProjectOnPlane(vTip, Vector3.up) * (HeapAhead ? 1f : -1f);
                    ahead = ahead.sqrMagnitude > 1e-6f ? ahead.normalized : Vector3.ProjectOnPlane(mouthW, Vector3.up).normalized;
                    if (ahead.sqrMagnitude < 0.5f) ahead = -transform.forward;
                    float reach = 0f;
                    for (int i = 0; i < n; i++) reach = Mathf.Max(reach, Vector3.Dot(shellW[i] - sAt, ahead));
                    float hw = BucketHalfWidth(), spread = Mathf.Max(site.Cell * 1.5f, hw * 0.5f);
                    Vector3 off = sAt + ahead * (reach + spread * 0.8f), side = Vector3.Cross(Vector3.up, ahead);
                    var third = sc.Scaled(1f / 3f);
                    for (int k = -1; k <= 1; k++) Shove(site, off + side * (k * hw * 0.6f), third, spread);
                    // (and the bucket shoves those clods along in front of it, like a little blade)
                    if (ClodsAhead) DirtGrains.Blade(sAt + ahead * reach, ahead, hw * 2f, Mathf.Max(0.3f, hw));
                    LastHeaped = HeapAhead ? sc.volume : 0f;
                    // (the heap is taken on again every frame, so this is its size: a bucketful heaped in front holds it right back)
                    if (HeapAhead) HeapDrag = Mathf.Max(HeapDrag, Mathf.Clamp01(sc.volume / Mathf.Max(0.01f, bucketCapacity)) * 0.85f);
                    // (as clods, the heap isn't cut again each frame: it's the clods piled up in front of the mouth that hold it)
                    if (HeapAhead && ClodsAhead)
                    {
                        float piled = DirtGrains.VolumeNear(sAt + ahead * (reach + spread), Mathf.Max(hw * 1.3f, spread * 1.5f), out _);
                        HeapDrag = Mathf.Max(HeapDrag, Mathf.Clamp01((piled + sc.volume) / Mathf.Max(0.01f, bucketCapacity)) * 0.85f);
                    }
                }
            }
            if (!pu.IsEmpty)
            {
                // (shoved dirt spread across the bucket's width where it lands: dropped round one point a hand across,
                // it stood up in a spike)
                float hw = BucketHalfWidth(), spread = Mathf.Max(site.Cell * 1.5f, hw * 0.4f);
                Vector3 pv = Vector3.ProjectOnPlane(vTip, Vector3.up), side = pv.sqrMagnitude > 1e-6f ? Vector3.Cross(Vector3.up, pv.normalized) : transform.right;
                var third = pu.Scaled(1f / 3f);
                for (int k = -1; k <= 1; k++) Shove(site, pAt + side * (k * hw * 0.6f), third, spread);
                LastSpread = pu.volume;
                if (ClodsAhead && pv.sqrMagnitude > 1e-4f) DirtGrains.Blade(pAt - pv.normalized * spread * 0.5f, pv.normalized, hw * 2f, Mathf.Max(0.3f, hw));
            }
            strainAmount = Mathf.Max(strainAmount, Mathf.Clamp01(cut / dt / Mathf.Max(0.01f, digRate * 2f)));
            if (scooping && Random.value < 0.15f) PourFx.Dig(bucketTip.position);
        }

        /// <summary>(tests) false: clods the edge cuts are in the bucket as soon as they're on the lip (the old way: the dirt jumped in).</summary>
        public static bool LipRides = true;
        /// <summary>(tests) how much of the dirt riding in on the lip counts as in already, when the bucket decides how much more to cut.</summary>
        public static float LipCounts = 0.5f;
        /// <summary>(tests) false: what the bucket cuts goes straight into it, the old way (clumps appearing at the lip).</summary>
        public static bool PhysicalScoop = true;
        float onLip; // m^3 shaved off onto the lip, not in the bucket yet
        /// <summary>(tests) running totals, m^3: cut off the ground, put on the lip as clods, caught in the bucket, shoved or heaped aside, put straight in.</summary>
        public float StatCut, StatLip, StatCaught, StatShoved, StatDirect; public int StatLipIn, StatLipOut, StatMouthDown;
        readonly System.Collections.Generic.List<DirtGrains.Caught> caught = new();

        // the clods in the mouth or on the lip go into the bucket: each one's dirt joins the load, and the clump it
        // makes starts where it was, moving as it was
        void TakeClodsIn(ClumpContainer cc, float room)
        {
            Vector3 tip = bucketTip.position; bool pushing = lastCutAt > Time.time - 0.25f;
            float got = DirtGrains.TakeIn(cc.BoxCenter, cc.BoxReach + 0.5f, cc.InMouth, cc.InBox, transform, room, caught,
                LipRides ? (ref Vector3 p, ref Vector3 v, float r) => cc.RideLip(ref p, ref v, r, tip, pushing) : null);
            onLip = Mathf.Max(0f, onLip - got); StatCaught += got;
            if (got <= 0f) return;
            foreach (var c in caught) { cc.Arrive(c.p, c.v, c.r, c.cat); bucketLoad.Add(c.load); }
            LastScooped += got;
        }

        /// <summary>(tests) false: dirt the bucket heaps up or shoves goes straight onto the ground, the old way.</summary>
        public static bool ClodsAhead = true;

        // dirt the bucket shoves or heaps up in front of it: clods, not the ground itself rising (pulled in, the
        // ground beside the steel stood up in spikes taller than the machine)
        void Shove(DigSite site, Vector3 at, MaterialLoad load, float spread)
        {
            if (load.IsEmpty) return;
            StatShoved += load.volume;
            if (ClodsAhead)
            {
                // (on top of the highest ground they're scattered over: beside a trench wall the middle is low)
                float y = site.SurfaceY(at);
                for (int c = 0; c < 4; c++) y = Mathf.Max(y, site.SurfaceY(at + new Vector3((c & 1) == 0 ? -spread : spread, 0f, (c & 2) == 0 ? -spread : spread)));
                if (DirtGrains.Cut(at, spread * 2f, y, y + Mathf.Max(0.2f, spread), load, transform, false, Mathf.Clamp(BucketHalfWidth() * 0.01f, 0.006f, 0.022f), DirtGrains.BucketClodCap)) return;
            }
            site.Deposit(at, load, spread * (ClodsAhead ? 2.5f : 1f)); // (no room for clods: spread wide, not a spike)
        }

        /// <summary>The operator's inputs this frame (-1..1 each), for the cab controls and the network.</summary>
        public struct Inputs { public float boom, stick, bucket, swing, tracks, turn, blade; }
        public Inputs LastInputs { get; private set; }
        Inputs? testInputs;
        /// <summary>Drive the controls without anyone in the seat (tests, remote players). Null releases them.</summary>
        public void TestControl(Inputs? i) => testInputs = i;

        /// <summary>One frame of work from the controls: moves the arm, digs, pushes the blade, dumps.</summary>
        // (Dec 2026) the arm's work in parts, for the profiler (what the frame's time goes on while digging)
        static readonly Unity.Profiling.ProfilerMarker mCarve = new("Excavator.Carve"), mStall = new("Excavator.Stall"), mSwingRes = new("Excavator.SwingResist"),
            mRecv = new("Excavator.FindReceiver"), mDump = new("Excavator.Dump"), mBlade = new("Excavator.BladeWork"), mPose = new("Excavator.Pose"), mPower = new("Excavator.Power");
        void Operate(float boomIn, float stickIn, float bucketIn, float swingIn, float bladeIn, float dt)
        {
            bool fuelOk = HasFuel;
            if (!fuelOk) { boomIn = stickIn = bucketIn = swingIn = trackInput = turnInput = 0f; bladeIn = Mathf.Min(bladeIn, 0f); }
            LastInputs = new Inputs { boom = boomIn, stick = stickIn, bucket = bucketIn, swing = swingIn, tracks = trackInput, turn = turnInput, blade = bladeIn };
            DigLogTick(dt);
            // ISO pilot controls in the cab: left stick = swing / stick, right stick = bucket / boom (forward = down),
            // a travel lever per track, the blade lever on the right
            cab.left = new Vector2(Mathf.Clamp(swingIn, -1f, 1f), Mathf.Clamp(stickIn, -1f, 1f));
            cab.right = new Vector2(Mathf.Clamp(bucketIn, -1f, 1f), Mathf.Clamp(-boomIn, -1f, 1f));
            cab.leverL = Mathf.Clamp(trackInput + turnInput, -1f, 1f);
            cab.leverR = Mathf.Clamp(trackInput - turnInput, -1f, 1f);
            cab.aux = bladeIn;
            // (the oil comes up to speed and stops over a moment: MiniExcavatorRamp.cs)
            ArmRamps(ref boomIn, ref stickIn, ref bucketIn, ref swingIn, dt);
            bladeAngle = Mathf.Clamp(bladeAngle + bladeIn * bladeSpeed * dt, bladeRange.x, bladeRange.y);
            using (mBlade.Auto()) BladeWork();

            float boom0 = boom, stick0 = stick, bucket0 = bucket, swing0 = swing;
            // a full bucket shoving a heap along: the arm works hard and slows (the stick most, it does the dragging)
            float heapSlow = Mathf.Max(0.05f, 1f - 0.6f * HeapDrag * ResStick);
            stickIn *= heapSlow; swingIn *= Mathf.Max(0.05f, 1f - 0.35f * HeapDrag * ResSwing); boomIn *= Mathf.Max(0.05f, 1f - 0.35f * HeapDrag * ResBoom);
            // cutting more than the hydraulics have the power for: the rams that drag the bucket through slow to what
            // the power can push (the stick and the curl most; the boom and the swing share the pump)
            if (PowerLimit && DigSlow < 1f)
            {
                // (Dec 5 2026, "the resistance sliders arent doing anything") the stick and curl resistance settings say how much of that
                // slowing the player gets: 0% none (the dirt doesn't slow the ram), 100% as built, 200% the slowing over again. Before, the
                // settings only scaled the power the cut asked for, and a real bite asked for so much more than the pump has that the arm
                // was at its slowest at every setting (the stick 10 to 17 degrees in 3 s from 0% to 200%)
                stickIn *= Mathf.Max(0.04f, Mathf.Pow(DigSlow, ResStick)); bucketIn *= Mathf.Max(0.04f, Mathf.Pow(DigSlow, ResCurl));
                boomIn *= Mathf.Max(0.05f, Mathf.LerpUnclamped(1f, DigSlow, 0.5f * ResBoom)); swingIn *= Mathf.Max(0.05f, Mathf.LerpUnclamped(1f, DigSlow, 0.5f * ResSwing));
            }
            // a bucket down in the dirt swung sideways has to shove all the dirt beside it out of the way, flat side
            // on: the swing motor hasn't the power for a buried bucket (it creeps, the relief valve groans). Lift it
            // out, or dig it out, to swing
            var swr = mSwingRes.Auto();
            SwingHeld = 0f;
            if (SwingResist && Mathf.Abs(swingIn) > 0.01f)
            {
                float f = SideBuried(swingIn);
                SwingHeld = Mathf.Clamp01((f - 0.15f) / 0.6f);
                swingIn *= 1f - Mathf.Min(0.97f, 0.95f * SwingHeld * ResSwing);
                if (SwingHeld > 0.2f) strainAmount = Mathf.Max(strainAmount, 0.5f + 0.4f * SwingHeld);
            }
            // the back of the house swung into a bank: the swing motor stalls against it (the relief valve groans). Give it the full stick and it
            // shoves the dirt out of the way, slowly; half a stick and it just stops there
            HouseHeld = 0f;
            if (HouseResist && Mathf.Abs(swingIn) > 0.01f && upper != null)
            {
                float hard = Mathf.Clamp01((Mathf.Abs(swingIn) - 0.5f) / 0.5f);
                float f = HouseBuried(swingIn, hard > 0f ? (HouseWaits ? HouseShoveRate : 0.004f) * sizeScale * hard : 0f, out bool wall);
                HouseHeld = Mathf.Clamp01((f - 0.05f) / 0.45f);
                if (HouseHeld > 0f)
                {
                    swingIn *= 1f - HouseHeld * (1f - 0.55f * hard);
                    strainAmount = Mathf.Max(strainAmount, 0.5f + 0.4f * HouseHeld);
                }
                // (Dec 2026: the 100 t, swung hard into a bank of unbroken ground, was tipped 15 degrees by it. The house came on at
                // half speed whatever stood in its way, its steel went into ground it hadn't cut away yet, and the ground threw the
                // whole machine out again. Now the swing motor stalls against ground that's still standing right in front of the steel
                // and only comes on as it's shoved clear, as the stick does against a bank)
                if (HouseWaits && wall)
                {
                    swingIn = 0f; HouseHeld = Mathf.Max(HouseHeld, 0.6f);
                    strainAmount = Mathf.Max(strainAmount, 0.9f);
                }
            }
            swr.Dispose();
            if (HeapDrag > 0.1f) strainAmount = Mathf.Max(strainAmount, 0.4f + 0.4f * HeapDrag);
            // (each function as quick as the player has set it in the settings)
            // (and the work mode the cab screen is set to: Eco a touch slower, Power a touch quicker)
            float wm = CabTuning.Speed(this);
            float swStep = swingIn * swingSpeed * GameSettings.ExSwingSens * wm * dt;
            swing += swStep;
            boom = Mathf.Clamp(boom + boomIn * boomSpeed * GameSettings.ExBoomSens * wm * dt, boomRange.x, boomRange.y);
            stick = Mathf.Clamp(stick + stickIn * stickSpeed * GameSettings.ExStickSens * wm * dt, stickRange.x, stickRange.y);
            bucket = Mathf.Clamp(bucket + bucketIn * bucketSpeed * GameSettings.ExBucketSens * wm * dt, bucketRange.x, bucketRange.y);
            // the thumb (on the blade keys: the machines with one have no blade): it and the bucket close on each other
            using (mPose.Auto())
            {
                if (thumb != null) ThumbWork(bladeIn, bucket0, dt);
                ApplyPose();
                ThumbCarry(dt);
            }

            workAmount = Mathf.Clamp01(Mathf.Abs(boomIn) + Mathf.Abs(stickIn) * 0.5f + Mathf.Abs(bucketIn) * 0.5f + Mathf.Abs(trackInput) + Mathf.Abs(swingIn) * 0.3f);
            hydraulicAmount = Mathf.Clamp01(Mathf.Abs(boomIn) + Mathf.Abs(stickIn) * 0.8f + Mathf.Abs(bucketIn) * 0.7f + Mathf.Abs(swingIn) * 0.6f + Mathf.Abs(bladeIn) * 0.5f);
            // a ram held against the end of its travel: the relief valve groans
            endStopNow = false; stalledNow = false;
            if ((boomIn > 0.1f && boom >= boomRange.y - 0.01f) || (boomIn < -0.1f && boom <= boomRange.x + 0.01f) ||
                (stickIn > 0.1f && stick >= stickRange.y - 0.01f) || (stickIn < -0.1f && stick <= stickRange.x + 0.01f) ||
                (bucketIn > 0.1f && bucket >= bucketRange.y - 0.01f) || (bucketIn < -0.1f && bucket <= bucketRange.x + 0.01f)) { strainAmount = 0.6f; endStopNow = true; }
            scrapeAmount = Mathf.Clamp01(LastBladeMoved * 40f);

            // Dig: bucket tip in the ground while curling or pulling in (an opened-out bucket drags instead)
            float digInput = Mathf.Max(-bucketIn, -stickIn, 0f);
            float rockRoom = rockBox != null ? rockBox.HeldRockVolume : 0f;
            bool room = bucketLoad.volume + rockRoom < bucketCapacity && bucket < dumpAngle;
            bool digging = digInput > 0f && room;
            // (dragged through the dirt even opened out, the dirt is packed in as it's cut: it only pours out of an
            // open bucket once it stops cutting)
            pressIntent = boomIn < -0.1f && Mathf.Abs(stickIn) < 0.3f && Mathf.Abs(bucketIn) < 0.3f && Mathf.Abs(swingIn) < 0.3f;
            using (mCarve.Auto()) Carve(bucketLoad.volume + rockRoom < bucketCapacity * HoldFraction, digInput, dt);
            var stm = mStall.Auto();
            // the hydraulics stall against ground they can't cut: the arm stops there (and the ground pushes the
            // machine up instead), so no steel goes into the earth
            // (only the rams that are pushing it in stop: the boom stalls, the bucket can still curl)
            float pen = Penetration(out _);
            float stallAt = Mathf.Max(0.04f * sizeScale, lastPen + 0.001f);
            if (pen > stallAt)
            {
                // stop the ram that helps most, then the next, until it's out of the ground again
                float[] now = { boom, swing, stick, bucket }, was = { boom0, swing0, stick0, bucket0 };
                var held = new bool[4];
                // (Nov 29 2026, "the bucket curl is too weak. i can stick my bucket down in the dirt but am unable to curl inwards before i lift")
                // curling in, the bucket's dragged mouth first through the dirt: that's how it cuts, so the curl is never the ram that's held
                // (held, the bucket didn't move, so the next frame saw no mouth-first motion, cut nothing, and held it again: it was stuck for
                // good). Only far into ground it can't cut (bedrock) does it stop
                // (Dec 2026, "a buried bucket should curl in slowly depending on how much dirt you're trying to cut") a proper bite has the teeth
                // 0.75 m in on a 20 t: past 0.3 m a size the curl was taken for bedrock and held dead every frame. Now it's held only deeper in than a
                // bucket is; short of that it curls on, as slowly as the power cutting all that dirt allows (DigSlow), quick through a skim
                if (CurlCuts && bucketIn < -0.05f && pen < CurlFreeDepth * sizeScale) held[3] = false;
                bool curlFree = CurlCuts && bucketIn < -0.05f && pen < CurlFreeDepth * sizeScale;
                for (int round = 0; round < 4 && pen > stallAt; round++)
                {
                    int best = -1; float bestPen = pen;
                    for (int j = 0; j < 4; j++)
                    {
                        if (held[j] || now[j] == was[j] || (j == 3 && curlFree)) continue;
                        SetJoints(j, was, now, held);
                        // (Dec 2026, perf) the guesses which ram to stop look at a third of the points; the last look is the full one
                        float p = Penetration(out _, 6, 3);
                        if (p < bestPen - 1e-4f) { bestPen = p; best = j; }
                    }
                    if (best < 0) break;
                    // (Dec 4 2026, "when i push down with lower resistance the machine starts to jiggle and freak out") the ram that's held
                    // goes as far as the ground lets it, not nowhere: all or nothing, a boom pressed down stood still till the ground had
                    // lifted the machine a little, went its whole step at once, and stood again, twice a second, and the machine rocked
                    // on its bucket with every go (the harder the less the dirt's set to slow the boom)
                    if (SmoothStall && bestPen < stallAt && pen > bestPen + 1e-5f) was[best] = Mathf.Lerp(was[best], now[best], 0.85f * Mathf.Clamp01((stallAt - bestPen) / (pen - bestPen)));
                    held[best] = true; pen = bestPen;
                }
                SetJoints(-1, was, now, held);
                pen = Penetration(out _);
                // (Dec 2026) curling through more than it can cut, the ram slows: as far behind as the cut has fallen (steel still in unbroken
                // ground), so through a skim it keeps its speed and through a deep bite it goes slowly, cutting all the way, never stuck
                if (curlFree && pen > stallAt && bucket != bucket0)
                {
                    float f = Mathf.Clamp(1f - (pen - stallAt) / (CurlBehind * sizeScale), CurlSlowest, 1f);
                    f = Mathf.Clamp(1f - (1f - f) * ResCurl, 0.03f, 1f);   // (the curl resistance setting)
                    bucket = Mathf.Lerp(bucket0, bucket, f); ApplyPose(); pen = Penetration(out _);
                    CurlSlowed = f;
                }
                if (held[3]) CurlHeld++;
                strainAmount = 0.8f; Stalls++; stalledNow = true;
                if (shellLocal != null && shellHasPrev)
                {
                    var bm = bucketPivot.localToWorldMatrix;
                    for (int i = 0; i < shellLocal.Length; i++) shellPrev[i] = shellW[i] = bm.MultiplyPoint3x4(shellLocal[i]);
                }
            }
            lastPen = pen;
            stm.Dispose();
            // (how fast the house really swung this frame, after the ground's held what it holds)
            houseRate = dt > 0f ? Mathf.DeltaAngle(swing0, swing) / dt : 0f;
            using (mPower.Auto()) PowerStep(dt);
            if (digging)
            {
                var site = DigSite.At(bucketTip != null ? bucketTip.position : transform.position) /* (the ground under the tool: out in the country the next piece may hold it) */;
                // off the dirt field (a dumped pile somewhere else): the old way, from the pile under the teeth
                if ((site == null || !site.Contains(bucketTip.position)) && DirtPile.FindContaining(bucketTip.position) != null)
                {
                    float rate = digRate;
                    rate *= looseDigBonus;
                    float want = Mathf.Min(rate * digInput * dt, bucketCapacity - bucketLoad.volume - rockRoom);
                    var got = DigSite.DigAnywhere(bucketTip.position, digRadius, want);
                    bucketLoad.Add(got);
                    if (!got.IsEmpty) { PourFx.Dig(bucketTip.position); strainAmount = Mathf.Max(strainAmount, digInput); }
                }
                // boulders small enough to fit roll into the bucket (they ride in it as real rocks)
                var cc = rockBox;
                if (cc != null && cc.Scoop(bucketTip.position, digRadius * 1.4f, bucketCapacity) is Boulder b)
                    GameUI.Toast($"Scooped up a {b.volume:0.0#} m³ boulder");
            }

            using (mDump.Auto()) { DumpStep(dt); UpdateBucketVisual(); }

            // What would the bucket dump into right now?
            var rcm = mRecv.Auto();
            var rec = MaterialTransfer.FindReceiverBelow(DumpPoint(AimAngle), transform, out _);
            underBucket = rec switch
            {
                DumpPickup t => $"{t.displayName}: {t.load.volume:0.00} / {t.capacity:0.0} m³",
                WashPlant w => $"Wash plant hopper: {w.hopper.volume:0.00} / {w.hopperSize.Value:0.#} m³",
                DirtPile p => $"Dirt pile ({p.load.volume:0.0} m³)",
                _ => "ground (makes a pile)",
            };
            rcm.Dispose();
        }

        // nobody in the seat: a bucket left open keeps emptying
        protected override void IdleUpdate(float dt)
        {
            if (testInputs is Inputs t)
            {
                trackInput = t.tracks; turnInput = t.turn; armOnMouse = false;
                Operate(t.boom, t.stick, t.bucket, t.swing, t.blade, dt);
                return;
            }
            LastInputs = default; ArmRampsReset();
            DumpStep(dt); UpdateBucketVisual();
        }

        /// <summary>The bucket angle the load comes out at: now if it's open, else a typical dump (part way open).</summary>
        float AimAngle => bucket > dumpAngle ? bucket : Mathf.Lerp(dumpAngle, bucketRange.y, 0.5f);
        /// <summary>Where the load will come out of the bucket (what the dump marker shows).</summary>
        public Vector3 DumpAim => gMode ? GrainPourPoint(false) : DumpPoint(AimAngle);

        /// <summary>
        /// Where the load leaves the bucket opened to `angle`: across its mouth, between the hinge and the teeth.
        /// (Curled in, the teeth point up and back: the dirt doesn't come out there.)
        /// </summary>
        public Vector3 DumpPoint(float angle)
        {
            if (bucketTip == null) return transform.position;
            if (bucketPivot == null || bucketPivot.parent == null) return bucketTip.position;
            Vector3 tipLocal = Vector3.Scale(bucketPivot.localScale, bucketPivot.InverseTransformPoint(bucketTip.position));
            Vector3 tip = bucketPivot.parent.TransformPoint(bucketPivot.localPosition + Quaternion.Euler(-angle, 0f, 0f) * tipLocal);
            return Vector3.Lerp(bucketPivot.position, tip, 0.6f);
        }

        /// <summary>How much of a full load the bucket holds at its angle: all of it curled in, under half opened out.</summary>
        float HoldFraction => bucket <= dumpAngle ? 1f : Mathf.Lerp(0.4f, 0f, Mathf.InverseLerp(dumpAngle, bucketRange.y, bucket));

        /// <summary>While the bucket is cutting, or still down in the hole it cut, the load is packed in: nothing falls out.</summary>
        bool Packed()
        {
            if (Time.time - lastCutAt < 0.35f) return true;
            var s = DigSite.At(bucketTip != null ? bucketTip.position : transform.position) /* (the ground under the tool: out in the country the next piece may hold it) */;
            if (bucketTip == null) return false;
            Vector3 t = bucketTip.position;
            if (s == null || !s.Contains(t)) return false;
            // still down in the hole it cut: the walls round it hold the load in
            float r = 0.6f * sizeScale, top = s.SurfaceY(t);
            top = Mathf.Max(top, Mathf.Max(s.SurfaceY(t + new Vector3(r, 0f, 0f)), s.SurfaceY(t - new Vector3(r, 0f, 0f))));
            top = Mathf.Max(top, Mathf.Max(s.SurfaceY(t + new Vector3(0f, 0f, r)), s.SurfaceY(t - new Vector3(0f, 0f, r))));
            return top > t.y - 0.08f;
        }

        /// <summary>Dump: bucket opened past the dump angle pours its load out (driven or not).</summary>
        void DumpStep(float dt)
        {
            if (gMode) return; // (grain dirt: the grains pour out of the tipped bucket by themselves)
            if (bucket > dumpAngle && !bucketLoad.IsEmpty && bucketTip != null && !Packed())
            {
                float open = Mathf.InverseLerp(dumpAngle, bucketRange.y, bucket);
                var pour = bucketLoad.Take(dumpRate * (0.3f + open) * dt);
                // (across the width of the bucket, a random spot each frame, not all from its middle)
                Vector3 across = shellLocal != null && bucketPivot != null ? bucketPivot.right * (Random.Range(-1f, 1f) * BucketHalfWidth() * 0.8f) : Vector3.zero;
                Vector3 from = DumpPoint(bucket), at = from + across;
                // (over a truck or hopper, only the bit of the bucket that's over it)
                var rec = MaterialTransfer.FindReceiverBelow(from, transform, out _);
                if (rec != null && MaterialTransfer.FindReceiverBelow(at, transform, out _) != rec) at = from;
                MaterialTransfer.Pour(at, pour, transform, rockBox != null ? rockBox.ClumpRadius : 0f);
            }
        }

        void UpdateBucketVisual()
        {
            if (bucketLoadVisual == null || gMode) return;
            // (a friend's machine whose bucket's grains they send: those are drawn in it, not a heap)
            if (NetRemote && FPSBase.Grains.GrainNet.Streamed(NetId)) { if (bucketLoadVisual.gameObject.activeSelf) bucketLoadVisual.gameObject.SetActive(false); return; }
            float f = bucketCapacity > 1e-5f ? Mathf.Clamp01(bucketLoad.volume / bucketCapacity) : 0f; // (no bucket on the quick hitch: none)
            bucketLoadVisual.gameObject.SetActive(f > 0.01f);
            // mound grows from a thin layer to a heaped bucket
            float h = Mathf.Lerp(0.2f, 1f, Mathf.Sqrt(f));
            float w = Mathf.Lerp(0.6f, 1f, Mathf.Sqrt(f));
            bucketLoadVisual.localScale = new Vector3(loadBaseScale.x * w, loadBaseScale.y * h, loadBaseScale.z * w);
            bucketLoadVisual.localPosition = loadBasePos + Vector3.up * loadBaseScale.y * (h - 1f) * 0.5f;
        }

        ParkSleep rest; bool restLooked;
        /// <summary>Asleep where it was left (see ParkSleep).</summary>
        public bool ParkedAsleep => rest != null && rest.Sleeping;
        void FixedUpdate() { long t0 = Core.LagParts.T(); FixedUpdateCore(); Core.LagParts.ExcavMs += Core.LagParts.Since(t0); }
        void FixedUpdateCore()
        {
            if (!Occupied && !testInputs.HasValue) { trackInput = turnInput = 0f; }
            long q0 = Core.LagParts.T(); // (Nov 29 2026, "digging with the 50 ton its still dropping to like 24 fps": which part)
            ToolColliders.IgnorePiles(tools, toolPiles);
            long q1 = Core.LagParts.T(); Core.LagParts.ExcavPilesMs += Core.LagParts.Since(q0);
            GrainFixed(Time.fixedDeltaTime);
            long q2 = Core.LagParts.T(); Core.LagParts.ExcavGrainMs += Core.LagParts.Since(q1);
            if (rb.isKinematic) { Overload = 0f; return; }
            // (Dec 10 2026) parked with nobody in it and still: asleep, nothing to work out (see ParkSleep)
            if (!restLooked) { restLooked = true; rest = ParkSleep.For(this, rb, suspension); }
            if (rest != null && rest.Step(!testInputs.HasValue && !gMode && Mathf.Abs(trackInput) < 0.01f && Mathf.Abs(turnInput) < 0.01f, suspension.Contacts == 0 || suspension.Touching > 0, Time.fixedDeltaTime)) { Overload = 0f; return; }
            ArmWeightStep();
            suspension.Step();
            long q3 = Core.LagParts.T(); Core.LagParts.ExcavTrackMs += Core.LagParts.Since(q2);
            DigResistance();
            Core.LagParts.ExcavDigMs += Core.LagParts.Since(q3);
            float tilt = Vector3.Angle(transform.up, Vector3.up);
            MaxTilt = Mathf.Max(MaxTilt * 0.999f, tilt);
            bool grounded = suspension.Contacts > 0 ? suspension.Touching > 0
                : Physics.Raycast(transform.position + Vector3.up * 0.3f * sizeScale, Vector3.down, 0.6f * sizeScale + 0.1f, ~0, QueryTriggerInteraction.Ignore);
            if (!grounded) { suspension.ResetTrack(); return; }
            // tracks grip hard: set the velocity along the ground, keep what the springs and gravity do across it
            Vector3 n = suspension.Touching > 0 ? suspension.GroundNormal : Vector3.up;
            // (only standing still: driving, the big machines need the track forces' twist to climb over a windrow)
            bool parked = Mathf.Abs(trackInput) < 0.01f && Mathf.Abs(turnInput) < 0.01f;
            // (Dec 2026) the tracks hold it only with the weight that's on them: jacked up on the bucket, the bucket holds it
            float onTracks = OnTracks;
            if (parked)
            {
                // (Nov 28 2026, "with the blade down it slowly rotates to the left on a hill") and they don't let the pushes on it turn it about
                // the ground: the blade (or the bucket) pressed down pushes straight up at one end, and on a machine tilted across a slope that
                // twists it about its own up. Turned 2 deg a second, parked with the blade down
                Vector3 ng = (n + transform.up).normalized;
                if (!anchored) rb.AddTorque(-ng * Vector3.Dot(rb.GetAccumulatedTorque(), ng), ForceMode.Force);
            }
            Vector3 fwd = Vector3.ProjectOnPlane(transform.forward, n).normalized;
            Vector3 v = rb.linearVelocity;
            float grip = suspension.Grip;
            Vector3 want = suspension.Contacts > 0 ? suspension.TrackVelocity(v, fwd * trackInput * driveSpeed, n, grip) : Vector3.Lerp(v, fwd * trackInput * driveSpeed + n * Vector3.Dot(v, n), grip);
            if (RealPull.On)
            {
                want = RealPull.Limit(rb, this, v, want, fwd, n, RealPull.DefaultPower(this, rb.mass), true, 0f, 0f, suspension.LastGround, grip, out var ps, suspension.HoldForce, suspension.gravityScale);
                Pull = ps;
                suspension.HoldMu = ps.mu * RealPull.StaticGrip;
                suspension.Commit(want, n);
                SetBeltSlip(ps, trackInput * driveSpeed, Vector3.Dot(want, fwd));
            }
            if (anchored) want = v + Vector3.ClampMagnitude(want - v, TrackHold(onTracks));
            rb.linearVelocity = want;
            if (Mathf.Abs(turnInput) > 0.01f)
                rb.MoveRotation(rb.rotation * Quaternion.Euler(0f, turnInput * turnSpeed * Time.fixedDeltaTime, 0f));
            // the tracks don't let it turn about the ground under them (Nov 28 2026: it was about the world's up only; tilted on a slope with
            // the blade down, the pitch and roll it rocked through on the blade wound it round about its own up, 20 to 30 deg in 15 s)
            Vector3 w = rb.angularVelocity, nu = (n + transform.up).normalized;
            if (parked && anchored)
            {
                // (planted on its bucket: the tracks hold against its turning only as hard as they grip with the weight left on them)
                float wn = Vector3.Dot(w, nu), cap = TrackTurnHold(onTracks, TrackLen);
                // (the house swung with the bucket holding: the tracks turn under it, round the swing ring)
                float react = PlantedTurn(onTracks, nu, out Vector3 ring);
                if (react != 0f)
                {
                    // (turned straight round, as the tracks steer it: a spin set on it was eaten by the tracks' grip each step)
                    rb.angularVelocity = w - nu * wn;
                    rb.MoveRotation(Quaternion.AngleAxis(react * Mathf.Rad2Deg * Time.fixedDeltaTime, nu) * rb.rotation);
                }
                else rb.angularVelocity = w - nu * Mathf.Clamp(wn, -cap, cap);
            }
            else if (parked) rb.angularVelocity = w - nu * Vector3.Dot(w, nu);
            else { w.y = 0f; rb.angularVelocity = w; }
        }

        /// <summary>
        /// The ground pushes back on a bucket that is forced in deeper than it can cut (bucket full, not curling,
        /// bedrock, or just shoving too fast). The push acts at the bucket tip, so a hard shove lifts the tracks
        /// on that side of the machine — the bigger the machine, the more it can take.
        /// </summary>
        /// <summary>
        /// How far the steel is into unbroken ground past what it may be (m), and where: the bucket where it couldn't
        /// cut, or the boom or stick, which can't cut at all. Loose dirt doesn't count: it just gets shoved.
        /// </summary>
        float Penetration(out Vector3 at) => Penetration(out at, 2, 1);
        float Penetration(out Vector3 at, int stride, int armStride)
        {
            at = bucketTip != null ? bucketTip.position : transform.position;
            var site = DigSite.At(bucketTip != null ? bucketTip.position : transform.position) /* (the ground under the tool: out in the country the next piece may hold it) */;
            if (site == null || bucketTip == null || !site.Contains(bucketTip.position)) return 0f;
            float allowed = allowedPenetration >= 0f ? allowedPenetration : 0.03f * sizeScale;
            float excess = 0f;
            PenetrationBy = "bucket";
            if (shellLocal == null) return Mathf.Max(0f, site.SurfaceY(at) - at.y - digRadius * 0.45f);
            var bm = bucketPivot.localToWorldMatrix;
            bool keyed = KeyPoints && shellKey != null && armKey != null;
            // (the guesses which ram to stop look at the same points as the full look now: there are few enough, and a third of them missed
            // the ones that stick out, so a guess never matched the look that followed and every ram was held)
            int sN = keyed ? shellKey.Length : shellLocal.Length, sStep = keyed ? 1 : stride;
            if (keyed) armStride = 1;
            for (int ii = 0; ii < sN; ii += sStep)
            {
                int i = keyed ? shellKey[ii] : ii;
                Vector3 p = bm.MultiplyPoint3x4(shellLocal[i]);
                var ps = site.Contains(p) ? site : DigSite.At(p); // (the bucket across two pieces of country ground)
                if (!ps.Contains(p)) continue;
                // (pressed down flat, the packed dirt on top holds it up too)
                float d = (Pressing ? ps.SurfaceY(p) : ps.NativeY(p)) - p.y - allowed;
                if (d > excess) { excess = d; at = p; }
            }
            // (the points come part by part: each part's matrix fetched once, not a TransformPoint each)
            Transform lastF = null; Matrix4x4 fm = default;
            int aN = armLocal == null ? 0 : keyed ? armKey.Length : armLocal.Length;
            for (int ii = 0; ii < aN; ii += armStride)
            {
                int i = keyed ? armKey[ii] : ii;
                if (armFrame[i] != lastF) { lastF = armFrame[i]; fm = lastF.localToWorldMatrix; }
                Vector3 p = fm.MultiplyPoint3x4(armLocal[i]);
                var ps = site.Contains(p) ? site : DigSite.At(p);
                if (!ps.Contains(p)) continue;
                float d = ps.NativeY(p) - p.y - allowed;
                if (d > excess) { excess = d; at = p; PenetrationBy = armFrame[i].name; }
            }
            return excess;
        }

        float lastPen, lastCutAt = -10f;

        /// <summary>The arm at its new angles, with the rams `held` (and `also`, if set) back where they were.</summary>
        void SetJoints(int also, float[] was, float[] now, bool[] held)
        {
            float J(int j) => held[j] || j == also ? was[j] : now[j];
            boom = J(0); swing = J(1); stick = J(2); bucket = J(3);
            ApplyPose();
        }
        /// <summary>Which part is furthest into the ground (for the test).</summary>
        public string PenetrationBy { get; private set; } = "";
        public int Stalls { get; private set; }
        /// <summary>(tests) frames the bucket's curl was held still by the ground (a ram stalled against what it can't cut).</summary>
        public int CurlHeld { get; private set; }
        /// <summary>(tests) false: the ground can hold the curl still like any other ram (it then could stay stuck buried).</summary>
        public static bool CurlCuts = true;
        public int TeethPoints { get { int k = 0; if (shellTooth != null) foreach (var b in shellTooth) if (b) k++; return k; } }

        bool penHave; float penExcess, penAtY; Vector3 penAtLocal; int penTick;
        /// <summary>(tests) false: a parked excavator looks at all its points against the ground every step (the way before).</summary>
        public static bool ParkedLooks = true;

        /// <summary>(tests) false: a ram the ground holds doesn't move at all that step, and the ground pushes back at whichever point
        /// of the bucket is deepest that step (the way before).</summary>
        public static bool SmoothStall = true;
        Vector3 pushAtLocal; float pushAtTime = -9f;
        void DigResistance()
        {
            Overload = 0f;
            // the backfill blade pushed down into unbroken ground lifts the machine (like on pavement)
            if (blade != null && bladeEdge != null)
            {
                Vector3 r = blade.right * (bladeWidth * 0.5f);
                Overload = GroundPush.Edge(rb, suspension.gravityScale, bladeEdge.position - r, bladeEdge.position + r, 7, 0.04f, 0.1f * sizeScale, out _);
            }
            // (Dec 2026) nobody in it: the full look every fifth step; between them, how far the spot that was deepest has moved up or down
            float excess; Vector3 tip;
            if (ParkedLooks && penHave && bucketPivot != null && !Occupied && !testInputs.HasValue && (penTick = (penTick + 1) % 5) != 0)
            {
                tip = bucketPivot.TransformPoint(penAtLocal);
                excess = penExcess > 0f ? Mathf.Max(0f, penExcess - (tip.y - penAtY)) : 0f;
            }
            else
            {
                excess = Penetration(out tip);
                penHave = bucketPivot != null;
                if (penHave) { penExcess = excess; penAtLocal = bucketPivot.InverseTransformPoint(tip); penAtY = tip.y; }
            }
            LastPenetration = excess;
            if (excess <= 0f) { Anchor(tip, 0f, false); return; }
            float m = rb.mass, w = m * -Physics.gravity.y * suspension.gravityScale;
            float k = w / Mathf.Max(0.03f, Mathf.Min(resistanceTravel, 0.08f) * sizeScale);
            // (digging with the resistance turned down, the ground gives under the steel: it pushes back softer, at 0% a third as hard; pressed
            // down on its bottom with the boom alone it still lifts the machine as before)
            if (!Pressing) k *= 1f - 0.65f * digSoftNow;
            // (and the ground bears on the bucket where it has been bearing, moving over a moment, not at whichever corner tooth is the
            // deepest this step: from one corner to the other and back, that push rolled the machine from side to side)
            if (SmoothStall && bucketPivot != null && PenetrationBy == "bucket")
            {
                Vector3 pl = bucketPivot.InverseTransformPoint(tip);
                pushAtLocal = Time.fixedTime - pushAtTime > 0.3f ? pl : Vector3.Lerp(pushAtLocal, pl, 1f - Mathf.Exp(-Time.fixedDeltaTime / 0.25f));
                pushAtTime = Time.fixedTime;
                Vector3 sm = bucketPivot.TransformPoint(pushAtLocal); tip = new Vector3(sm.x, tip.y, sm.z);
            }
            float vUp = rb.GetPointVelocity(tip).y;
            float cUp = Mathf.Sqrt(k * m);
            if (SmoothStall) cUp = Mathf.Min(cUp, 0.8f * EffMass(tip, Vector3.up) / Time.fixedDeltaTime);   // (the same for the push up: no more brake than stops what it moves in a step)
            // (and when digging with the setting turned down it can't take more than a share of the machine's weight: at 0% a quarter, so
            // the tracks stay down and the bucket cuts on; pressed down on its bottom with the boom alone it still lifts as before)
            float fMax = w * (Pressing ? 0.9f : Mathf.Lerp(0.9f, 0.25f, digSoftNow));
            // (Dec 6 2026) and no more than tips it back on its tracks: out on a long arm even a quarter of its weight levered the big ones up
            // over the far edge of the tracks (the 50 t 0.5 m at 0%)
            if (!Pressing && digSoftNow > 0f && suspension.FootHalf.x > 0f)
            {
                Vector3 lc = transform.InverseTransformPoint(rb.worldCenterOfMass), lt = transform.InverseTransformPoint(tip);
                Vector2 dir = new Vector2(lt.x - lc.x, lt.z - lc.z); float d = dir.magnitude;
                if (d > 1e-3f)
                {
                    dir /= d;
                    Vector2 fc = new Vector2(suspension.FootCenter.x - lc.x, suspension.FootCenter.z - lc.z);
                    float ex = Mathf.Abs(dir.x) > 1e-3f ? suspension.FootHalf.x / Mathf.Abs(dir.x) : 1e6f, ez = Mathf.Abs(dir.y) > 1e-3f ? suspension.FootHalf.y / Mathf.Abs(dir.y) : 1e6f;
                    float e = Mathf.Max(0.1f, Mathf.Min(ex, ez) + Vector2.Dot(fc, dir));
                    if (d > e + 0.05f) fMax = Mathf.Min(fMax, Mathf.Lerp(fMax, 0.6f * w * e / (d - e), digSoftNow));
                }
            }
            float f = Mathf.Clamp(k * excess - cUp * vUp, 0f, fMax);
            rb.AddForceAtPosition(Vector3.up * f, tip, ForceMode.Force);
            Overload = Mathf.Max(Overload, f / w);
            Anchor(tip, f, !Pressing && PenetrationBy == "bucket");
        }

        void ApplyPose()
        {
            if (upper != null) upper.localRotation = Quaternion.Euler(0f, swing, 0f);
            if (boomPivot != null) boomPivot.localRotation = Quaternion.Euler(-boom, 0f, 0f);
            if (stickPivot != null) stickPivot.localRotation = Quaternion.Euler(-stick, 0f, 0f);
            if (bucketPivot != null) bucketPivot.localRotation = Quaternion.Euler(-bucket, 0f, 0f);
            if (blade != null) blade.localRotation = Quaternion.Euler(-bladeAngle, 0f, 0f);
            if (thumb != null) thumb.localRotation = Quaternion.Euler(-thumbAngle, 0f, 0f);
        }

        public bool HasBlade => blade != null;
        public void SetBlade(float deg) { bladeAngle = Mathf.Clamp(deg, bladeRange.x, bladeRange.y); ApplyPose(); }
        float[] netPose;
        public override void NetWrite(System.IO.BinaryWriter w)
        {
            base.NetWrite(w);
            // (a machine with a thumb has a blade too: both go, or a friend never saw the blade move)
            w.Write(boom); w.Write(stick); w.Write(bucket); w.Write(swing); w.Write(thumbAngle); w.Write(bladeAngle);
            NetIO.Write(w, bucketLoad);
            NetWriteHitch(w); // (which bucket's on the quick hitch)
            // the lifting chain: let down or stowed, and how long (a friend saw it only with a block on it)
            var ch = GetComponent<BucketChain>();
            w.Write(ch != null && ch.Out); w.Write(ch != null ? ch.Length : 0f);
        }
        public override void NetRead(System.IO.BinaryReader r)
        {
            base.NetRead(r);
            netPose ??= new float[6];
            for (int i = 0; i < 6; i++) netPose[i] = r.ReadSingle();
            var was = bucketLoad; bucketLoad = NetIO.ReadLoad(r);
            // their bucket is open and emptying: draw it pouring here too
            if (was.volume - bucketLoad.volume > 1e-4f && netPose[2] > dumpAngle) { netSpill += was.volume - bucketLoad.volume; netSpillMix = was; }
            NetReadHitch(r);
            bool chOut = r.ReadBoolean(); float chLen = r.ReadSingle();
            GetComponent<BucketChain>()?.NetSet(chOut, chLen);
        }
        float netSpill; MaterialLoad netSpillMix;
        protected override void NetShow(float dt)
        {
            if (netPose == null) return;
            boom = NetIO.Ease(boom, netPose[0], dt); stick = NetIO.Ease(stick, netPose[1], dt); bucket = NetIO.Ease(bucket, netPose[2], dt);
            swing = Mathf.LerpAngle(swing, netPose[3], 1f - Mathf.Exp(-14f * dt));
            if (thumb != null) thumbAngle = NetIO.Ease(thumbAngle, netPose[4], dt);
            if (blade != null) bladeAngle = NetIO.Ease(bladeAngle, netPose[5], dt);
            ApplyPose(); UpdateBucketVisual();
            if (FPSBase.Mining.DirtGrains.NetStreaming) netSpill = 0f; // (they send what really pours out: grains or clods)
            if (netSpill > 1e-5f)
            {
                float give = Mathf.Min(netSpill, Mathf.Max(0.004f, netSpill * Mathf.Clamp01(dt * 6f)));
                netSpill -= give;
                FPSBase.Mining.DirtGrains.PourVisual(DumpPoint(bucket), netSpillMix.Scaled(give / Mathf.Max(1e-4f, netSpillMix.volume)), transform);
            }
        }

        public override float[] SavePose()
        {
            var p = new System.Collections.Generic.List<float> { boom, stick, bucket, swing, thumb != null ? thumbAngle : bladeAngle };
            HitchSave(p); // (the quick hitch: the bucket on it, and the ones carried: MiniExcavatorBuckets.cs)
            if (thumb != null && blade != null) p.Add(bladeAngle); // (a thumb machine's blade, last: the thumb has slot 4)
            return p.ToArray();
        }
        public override void LoadPose(float[] p)
        {
            if (p == null || p.Length < 5) return;
            // (the last slot is the thumb on a machine with one; a save from before it had one says 8, the blade's rest)
            if (thumb != null) thumbAngle = p[4] <= 8.5f ? 0f : Mathf.Clamp(p[4], thumbRange.x, thumbRange.y);
            else bladeAngle = Mathf.Clamp(p[4], bladeRange.x, bladeRange.y);
            netPose = null;
            HitchLoad(p); // (the bucket on the quick hitch and the ones carried; a save from before it: the digging bucket on, the clean-up one carried)
            if (thumb != null && blade != null && p.Length >= 8)
            {
                int bi = 8 + Mathf.Clamp(Mathf.RoundToInt(p[7]), 0, p.Length - 8);
                if (p.Length > bi) bladeAngle = Mathf.Clamp(p[bi], bladeRange.x, bladeRange.y);
            }
            SetPose(p[0], p[1], p[2], p[3]);
        }

        public void SetPose(float boomDeg, float stickDeg, float bucketDeg, float swingDeg)
        {
            boom = Mathf.Clamp(boomDeg, boomRange.x, boomRange.y);
            stick = Mathf.Clamp(stickDeg, stickRange.x, stickRange.y);
            bucket = Mathf.Clamp(bucketDeg, bucketRange.x, bucketRange.y);
            swing = swingDeg;
            ApplyPose();
        }

        /// <summary>
        /// The backfill blade works like a small dozer blade: down and driving forward it cuts and pushes dirt
        /// ahead; reversing with it on the ground drags loose dirt back (backfilling a trench toward the machine).
        /// </summary>
        public float BladeWork()
        {
            var site = DigSite.At(bladeEdge != null ? bladeEdge.position : transform.position);
            if (blade == null || bladeEdge == null || site == null || rb == null) return 0f;
            float v = Vector3.Dot(rb.linearVelocity, transform.forward);
            Vector3 e = bladeEdge.position;
            if (!site.Contains(e)) return LastBladeMoved = 0f;
            // it cuts a little below the ground it's on, not deeper (pushed down further, it lifts the machine instead)
            if (v > 0.05f) return LastBladeMoved = site.BladePush(e, transform.forward, bladeWidth, Mathf.Max(e.y, site.SurfaceY(e + transform.forward * 0.3f * sizeScale) - 0.08f * sizeScale));
            if (v < -0.05f) return LastBladeMoved = site.BladePush(e - transform.forward * 0.15f * sizeScale, -transform.forward, bladeWidth, e.y + 0.02f, 0.45f * sizeScale, out _);
            return LastBladeMoved = 0f;
        }
        /// <summary>Dirt the blade moved last frame (m^3).</summary>
        public float LastBladeMoved { get; private set; }
        public float BladeAngle => bladeAngle;
        /// <summary>The arm's angles now (deg): for something driving the controls by itself (the menu's machines).</summary>
        public float BoomAngle => boom;
        public float StickAngle => stick;
        public float BucketAngle => bucket;
        public float SwingAngle => swing;

        string TipGround
        {
            get
            {
                var site = DigSite.At(bucketTip != null ? bucketTip.position : transform.position) /* (the ground under the tool: out in the country the next piece may hold it) */;
                if (site == null || bucketTip == null) return "—";
                string g = site.GroundNameAt(bucketTip.position, out float ease);
                return ease > 0f && ease < 0.8f ? g + " (sticky, slow)" : ease > 1.1f ? g + " (digs fast)" : g;
            }
        }

        static float Axis(KeyControl pos, KeyControl neg) => (pos.isPressed ? 1f : 0f) - (neg.isPressed ? 1f : 0f);

        public override string HudBody =>
            $"Fuel {fuel:0.0} / {fuelCapacity:0} L\n" +
            (HitchEmpty ? "Bucket: none on the quick hitch\n" : $"Bucket: {BucketFill()}{bucketLoad.Describe()} · {bucketLoad.Grade:0.0} g/m³\n") +
            $"Bucket tip in: {TipGround} · Under bucket: {underBucket}\n" +
            $"Controls: {(GameSettings.ExcavatorControls == ExcavatorControlMode.Realistic ? "Realistic" : "Simplified")} (change in Esc menu)\n" +
            $"Moving now: {MovingNow()}" +
            (blade != null ? $"\nFront blade {(bladeAngle < -1f ? "down (pushes when you drive forward)" : bladeAngle > 6f ? "up" : "at ground")} - {N(GameAction.ExBladeUp)}/{N(GameAction.ExBladeDown)} blade up/down" : "") +
            ThumbLine + HitchLine +
            ChainLine();

        // (Nov 27 2026) no bucket bar: the bucket's full when it's heaped and spilling over, not at a number. The bar only comes up to warn of digging too hard
        // (Dec 6 2026, "remove the digging to hard notification at the bottom of the screen") no bar at all now
        public override float HudBar => -1f;
        public override string HudBarLabel => Overload > 0.12f
            ? $"DIGGING TOO HARD  —  the ground is lifting the machine ({Overload * 100f:0}% of its weight). Ease off the boom or curl slower."
            : $"Bucket {bucketLoad.volume * 1000f:0} L";   // (no "full": the bucket's full when it's heaped and spilling over)

        public override string HudControls => GameSettings.ExcavatorControls == ExcavatorControlMode.Realistic
            ? (Controls.UsingPad && Controls.PadOf(GameAction.LeftTrackForward) != Pad.None
                ? $"Tracks: {N(GameAction.LeftTrackForward)}/{N(GameAction.RightTrackForward)} left/right forward, {N(GameAction.LeftTrackBack)}/{N(GameAction.RightTrackBack)} left/right back\n"
                : $"Tracks: {N(GameAction.TracksForward)}/{N(GameAction.TracksBack)}/{N(GameAction.TracksLeft)}/{N(GameAction.TracksRight)}\n") +
              $"{N(GameAction.StickOut)}/{N(GameAction.StickIn)} stick out/in · {N(GameAction.SwingLeft)}/{N(GameAction.SwingRight)} swing\n" +
              $"{N(GameAction.BoomDown)}/{N(GameAction.BoomUp)} boom down/up · {N(GameAction.ExBucketCurl)}/{N(GameAction.ExBucketDump)} bucket curl/dump{(Controls.UsingPad ? "" : " (or numpad 8/5, 4/6)")}\n" +
              $"Dig: tip in the ground + curl or pull stick in · Dump: open bucket\n{N(GameAction.CabView)} cab view · {N(GameAction.Interact)} get out" + HitchHint + ChainKeys()
            : $"{N(GameAction.DriveForward)}{N(GameAction.SteerLeft)}{N(GameAction.DriveBack)}{N(GameAction.SteerRight)}: drive tracks\nMouse X swing · Mouse Y boom · Scroll stick\nHold LMB curl/dig · Hold RMB dump\n{N(GameAction.CabView)} cab view · {N(GameAction.Interact)} get out" + HitchHint + ChainKeys();

        /// <summary>The bucket chain's keys: always the chain itself, and the block keys while one's on the hook.</summary>
        string ChainKeys()
        {
            var c = GetComponent<BucketChain>();
            if (c == null) return "";
            string s = $"\nChain: {N(GameAction.Hook)} down / hook / let go · {N(GameAction.ChainLonger)}/{N(GameAction.ChainShorter)} longer/shorter";
            if (c.Held != null)
                s += $"\nBlock: {N(GameAction.ChainTurnLeft)}/{N(GameAction.ChainTurnRight)} turn · {N(GameAction.ChainLevel)} land level: {(BucketChain.LandLevel ? "ON" : "off")}";
            return s;
        }

        static string N(GameAction a) => Controls.N(a);

        string ChainLine()
        {
            var c = GetComponent<BucketChain>();
            if (c == null) return "";
            if (c.Held != null) return $"\nChain: {c.Held.Info.name.ToLower()} ({c.Held.Info.kg:N0} kg) on the hook - {N(GameAction.Hook)} let it go";
            if (c.Out) return c.Nearest(0.75f) != null ? $"\nChain down: the hook's by a block's loop - {N(GameAction.Hook)} hook it" : $"\nChain down: put the hook by a block's loop ({N(GameAction.Hook)} away from one stows it)";
            foreach (var b in FPSBase.City.ConcreteBlock.All) if (b != null && (b.transform.position - transform.position).sqrMagnitude < 400f) return $"\nConcrete blocks nearby: {N(GameAction.Hook)} lets the bucket chain down to lift them";
            return "";
        }

        /// <summary>Which functions the controls are working this moment (all of them can move together).</summary>
        string MovingNow()
        {
            var i = LastInputs;
            var l = new System.Collections.Generic.List<string>();
            if (Mathf.Abs(i.boom) > 0.05f) l.Add(i.boom > 0f ? "boom up" : "boom down");
            if (Mathf.Abs(i.stick) > 0.05f) l.Add(i.stick > 0f ? "stick out" : "stick in");
            if (Mathf.Abs(i.bucket) > 0.05f) l.Add(i.bucket < 0f ? "curl" : "open");
            if (Mathf.Abs(i.swing) > 0.05f) l.Add(i.swing > 0f ? "swing right" : "swing left");
            if (Mathf.Abs(i.tracks) > 0.05f || Mathf.Abs(i.turn) > 0.05f) l.Add("tracks");
            if (Mathf.Abs(i.blade) > 0.05f) l.Add("blade");
            return l.Count == 0 ? "-" : string.Join(" + ", l);
        }
    }
}
