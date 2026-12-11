using System.Collections.Generic;
using FPSBase.Core;
using FPSBase.Mining;
using UnityEngine;
using UnityEngine.InputSystem;

namespace FPSBase.Vehicles
{
    /// <summary>Shared vehicle logic: get in/out with E, fuel tank, own camera, HUD text.</summary>
    public abstract class VehicleBase : Interactable, IHudProvider
    {
        [Header("Vehicle")]
        public string displayName = "Vehicle";
        public float fuelCapacity = 60f;      // liters
        public float fuel = 60f;
        public float idleBurn = 1.5f;         // liters per hour at idle
        public float workBurn = 8f;           // liters per hour at full work
        [Tooltip("Game hours of fuel burn per real second. 1/600 = 10 real minutes per engine hour.")]
        public float timeScaleHours = 1f / 600f;

        public Transform exitPoint;
        public VehicleCamera vehicleCamera;

        static readonly List<VehicleBase> all = new();
        /// <summary>Every machine in the world (for the map, recall and the compass).</summary>
        public static IReadOnlyList<VehicleBase> All => all;
        /// <summary>The machine the player drove last.</summary>
        public static VehicleBase LastDriven { get; private set; }

        protected virtual void OnEnable() { all.Add(this); SteadyBalance.On(gameObject); }
        protected virtual void OnDisable() { all.Remove(this); ParkRelease(); }

        EngineAudio engine;
        bool smokeFitted;
        /// <summary>The engine and hydraulic gauges and the hour meter (the cab screen shows them).</summary>
        public readonly MachineGauges Gauges = new MachineGauges();
        bool gaugesSeeded;
        /// <summary>A save put the hour meter and temperatures back.</summary>
        public void LoadGauges(double hours, float coolant, float oil, float hyd)
        {
            gaugesSeeded = true;
            Gauges.hours = System.Math.Max(0.0, hours); Gauges.coolant = coolant; Gauges.oil = oil; Gauges.hyd = hyd;
        }
        void StepGauges()
        {
            // a machine that was here when you came (not one you bought new off the lot) has some hours on it
            if (!gaugesSeeded) { gaugesSeeded = true; if (GetComponent<BoughtFrom>() == null && Gauges.hours <= 0f) Gauges.hours = 600f + Mathf.Abs((displayName + name).GetHashCode() % 5400); }
            bool run = engine != null && engine.Running;
            Gauges.Step(Time.deltaTime, run, engine != null ? engine.EngineLoad : 0f, engine != null ? engine.Pressure : 0f, engine != null ? engine.Rpm : 0f, timeScaleHours);
        }

        public bool Occupied { get; private set; }
        public bool HasFuel => fuel > 0f;
        public float FuelFraction => fuel / Mathf.Max(fuelCapacity, 0.01f);

        protected PlayerInteractor driver;
        int enteredFrame;
        protected float workAmount; // 0..1 set by subclasses each frame for fuel burn
        // for the sound, set by subclasses each frame (0..1): rams moving, pushing hard into the ground, an edge scraping
        protected float hydraulicAmount, strainAmount, scrapeAmount;
        /// <summary>This frame's hydraulic pressure (0..1, &lt; 0: none given, the strain stands in) and the relief valve blowing (0..1), for the engine's sound.</summary>
        protected float pressureAmount = -1f, reliefAmount;
        /// <summary>The machine's sound (once it's made: the first frame).</summary>
        public EngineAudio Engine => engine;

        public override string Prompt => NetRemoteDriven ? $"{displayName}  —  {NetDriverName} is driving it"
                                                         : $"Get in {displayName}   (fuel {fuel:0}/{fuelCapacity:0} L)";

        // ------------------------------------------------------------------ multiplayer

        /// <summary>Another player's game runs this machine (they drive it, or drove it last): this copy only shows it.</summary>
        public bool NetRemote { get; private set; }
        /// <summary>Another player is sitting in it right now.</summary>
        public bool NetRemoteDriven { get; set; }
        /// <summary>(Dec 2026) Driven with no one in the seat: by a hired driver, or a test. Its lights work as if someone were in it.</summary>
        public virtual bool AutoDriven => false;
        /// <summary>(Dec 2026) A friend's hired driver has it going (no player in it): its lights and engine run here too.</summary>
        public bool NetAuto { get; set; }
        VehicleLights netLamps;
        bool LampsOn
        {
            get { if (netLamps == null) netLamps = GetComponentInChildren<VehicleLights>(true); return netLamps == null || netLamps.On; }
            set { if (netLamps == null) netLamps = GetComponentInChildren<VehicleLights>(true); if (netLamps != null) netLamps.On = value; }
        }
        public string NetDriverName { get; set; } = "your friend";
        /// <summary>Forward speed the owner reported (wheels and tracks of a remote machine turn at this).</summary>
        public float NetSpeed { get; set; }
        /// <summary>Same on every player's game: which machine this is.</summary>
        public int NetId { get; set; }
        /// <summary>Chained down on a trailer deck: it moves with the trailer, its own wheels and tracks don't turn.</summary>
        public bool RidingTrailer { get; set; }
        /// <summary>How much faster than the machine is really going its tracks are running (m/s, + forward): stuck,
        /// with the ground too slick for the pull, they spin.</summary>
        public float BeltSlip { get; protected set; }
        protected void SetBeltSlip(in RealPull.Step ps, float asked, float real)
        {
            float want = ps.slipping && asked * real >= 0f && Mathf.Abs(asked) > Mathf.Abs(real) ? asked - real : 0f;
            BeltSlip = Mathf.MoveTowards(BeltSlip, want, 4f * Time.fixedDeltaTime);
        }
        float netWork;
        RigidbodyInterpolation netInterp = RigidbodyInterpolation.Interpolate;
        /// <summary>The local player got in / out (the network session claims the machine).</summary>
        public static System.Action<VehicleBase> NetEntered, NetExited;
        /// <summary>Dirt poured into a machine another player runs goes to their game (set by the network session).</summary>
        public static System.Action<VehicleBase, MaterialLoad> NetForwardLoad;

        public void SetNetRemote(bool remote)
        {
            if (remote == NetRemote) return;
            if (remote && Occupied) Exit();
            NetRemote = remote;
            if (body == null) body = GetComponent<Rigidbody>();
            if (body != null)
            {
                if (remote) netInterp = body.interpolation;
                body.isKinematic = remote;
                body.interpolation = remote ? RigidbodyInterpolation.None : netInterp;
                if (!remote) { body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; }
            }
            if (!remote) { NetRemoteDriven = false; NetAuto = false; NetSpeed = 0f; }
            hasPose = false;
        }

        /// <summary>For the save: where its arms / blade / box are (null: nothing to keep).</summary>
        public virtual float[] SavePose() => null;
        /// <summary>From the save: put its arms / blade / box back where they were.</summary>
        public virtual void LoadPose(float[] p) { }

        /// <summary>This machine's state for the other players (the owner sends it ~15 times a second).</summary>
        public virtual void NetWrite(System.IO.BinaryWriter w)
        {
            w.Write(fuel); w.Write(workAmount);
            NetIO.Write(w, cab);
            w.Write(LampsOn); // (Dec 2026: the light switch, the same on a friend's game)
        }

        public virtual void NetRead(System.IO.BinaryReader r)
        {
            fuel = r.ReadSingle(); netWork = r.ReadSingle();
            cab = NetIO.ReadCab(r);
            LampsOn = r.ReadBoolean();
        }

        /// <summary>Remote copy, every frame: move the arms / blade / box toward the last state received.</summary>
        protected virtual void NetShow(float dt) { }

        public override void Interact(PlayerInteractor player)
        {
            if (Occupied || NetRemoteDriven) return;
            Trailer.ReleaseCargo(this); // chained down on a lowboy: the chains come off
            if (NetRemote) SetNetRemote(false); // take it over: this game runs it from now on
            NetEntered?.Invoke(this);
            enteredBuried = Buried;
            driver = player;
            Occupied = true;
            enteredFrame = Time.frameCount;
            LastDriven = this;
            var det = player.GetComponent<FPSBase.Player.MetalDetector>();
            if (det != null && det.Out) det.SetOut(false);
            // the driver's body climbs in: it sits in the seat, visible through the cab glass
            var body = player.GetComponent<FPSBase.Player.PlayerBody>();
            Transform eye = vehicleCamera != null && vehicleCamera.seat != null ? vehicleCamera.seat : FindCabView();
            if (body != null && eye != null)
            {
                var cam = vehicleCamera;
                body.SitIn(eye, () => cam != null && cam.isActiveAndEnabled && cam.CabView);
            }
            player.SetActive(false);
            if (vehicleCamera != null) vehicleCamera.gameObject.SetActive(true);
            if (GameUI.Instance != null) GameUI.Instance.ActiveVehicle = this;
            OnEnterVehicle();
            try { CabScreen.For(this); } catch (System.Exception e) { Debug.LogException(e); } // (the screen in the cab: made the first time you sit in it)
            if (enteredBuried)
            {
                var rbody = GetComponent<Rigidbody>();
                if (BuryDepth >= hullHeight * 0.4f)
                {
                    if (rbody != null) rbody.isKinematic = true;
                    GameUI.Toast($"{displayName} is buried ({BuryDepth:0.0} m deep): dig it out to drive it");
                }
                else Unbury();
            }
        }

        // ------------------------------------------------------------------ burying

        /// <summary>
        /// Dirt piled up all round it (backfilled in a pit, or buried on purpose): the machine stays where it is
        /// instead of the ground floating it up, until it's dug out. A machine buried deep can't drive; an
        /// excavator can still work its arm (dig itself out).
        /// </summary>
        public bool Buried { get; private set; }
        /// <summary>How deep the dirt round the machine is above the bottom of its tracks / wheels (m).</summary>
        public float BuryDepth { get; private set; }
        public string BuryDebug => $"hull {hullMin}..{hullMax} bottomY {hullMinY:0.00} kin {(body != null && body.isKinematic)}";
        float buryTimer, hullMinY, hullHeight;
        Vector3 hullMin, hullMax;
        bool hullKnown, buryWasKinematic;

        void FindHull()
        {
            hullKnown = true;
            bool any = false;
            Vector3 mn = Vector3.zero, mx = Vector3.zero;
            foreach (var r in GetComponentsInChildren<MeshRenderer>())
            {
                if (r.GetComponentInParent<CabControls>() != null || HullSkips(r)) continue;
                var b = r.bounds;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 c = transform.InverseTransformPoint(new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z));
                    if (!any) { mn = mx = c; any = true; } else { mn = Vector3.Min(mn, c); mx = Vector3.Max(mx, c); }
                }
            }
            if (!any) { mn = new Vector3(-1f, 0f, -1.5f); mx = new Vector3(1f, 2f, 1.5f); }
            hullMin = mn; hullMax = mx;
            hullHeight = Mathf.Max(0.5f, mx.y - mn.y);
            // the bottom of the tracks / wheels: the lowest point near the middle of the machine (not a bucket down a hole)
            hullMinY = mn.y;
            GroundUnder();
        }

        /// <summary>
        /// Where its wheels / tracks stand: the ground straight under its middle. Measured again at every check while
        /// it isn't buried: measured once, when it was just bought and still dropping in (wheels hanging at full
        /// stretch), a truck that then settled looked most of a metre deep in dirt all round and was frozen as buried.
        /// </summary>
        void GroundUnder()
        {
            if (Physics.Raycast(transform.position + Vector3.up * 0.2f, Vector3.down, out var hit, 3f, ~0, QueryTriggerInteraction.Ignore) && hit.collider.GetComponentInParent<VehicleBase>() != this)
                hullMinY = Mathf.Max(hullMin.y, transform.InverseTransformPoint(hit.point).y - 0.05f);
        }

        void BuryCheck()
        {
            var site = DigSite.At(transform.position);
            if (site == null || !site.Contains(transform.position)) { ParkRelease(); if (Buried) Unbury(); return; }
            if (body == null) body = GetComponent<Rigidbody>();
            // (stopped dead for a moment: a truck creeping along spreading gravel off its tailgate isn't parked, nor
            // one being moved along by something else, held still in the physics but going somewhere)
            bool stopped = (transform.position - parkLast).sqrMagnitude < 0.015f * 0.015f
                && (body == null || body.isKinematic || body.linearVelocity.sqrMagnitude < 0.0025f);
            parkLast = transform.position;
            parkStill = stopped && !Occupied && !DriveInput ? parkStill + 0.3f : 0f;
            ParkCheck(site, parkStill >= 1.5f);
            if (!hullKnown) FindHull();
            else if (!Buried) GroundUnder();
            // sample the ground just outside the machine's footprint, all the way round
            float sum = 0f; int deep = 0, n = 0;
            int[] sideN = new int[4], sideDeep = new int[4];
            Vector3 lo = hullMin - new Vector3(0.3f, 0f, 0.3f), hi = hullMax + new Vector3(0.3f, 0f, 0.3f);
            for (int i = 0; i < 12; i++)
            {
                float t = i / 12f * 4f;
                int side = (int)t; float f = t - side;
                float x = side switch { 0 => Mathf.Lerp(lo.x, hi.x, f), 1 => hi.x, 2 => Mathf.Lerp(hi.x, lo.x, f), _ => lo.x };
                float z = side switch { 0 => lo.z, 1 => Mathf.Lerp(lo.z, hi.z, f), 2 => hi.z, _ => Mathf.Lerp(hi.z, lo.z, f) };
                Vector3 p = transform.TransformPoint(new Vector3(x, hullMinY, z));
                if (!site.Contains(p)) continue;
                float d = site.SurfaceY(p) - p.y;
                sum += Mathf.Max(0f, d); n++; sideN[side]++;
                if (d > 0.15f) { deep++; sideDeep[side]++; }
            }
            BuryDepth = n > 0 ? sum / n : 0f;
            // dirt up against every side: backed up to a bank or parked down in a pit with one side open isn't buried
            bool surrounded = n > 0 && deep >= n * 0.65f;
            for (int k = 0; k < 4; k++) if (sideN[k] > 0 && sideDeep[k] * 2 < sideN[k]) surrounded = false;
            if (body == null) body = GetComponent<Rigidbody>();
            if (!Buried)
            {
                bool still = body == null || body.isKinematic || body.linearVelocity.sqrMagnitude < 0.25f;
                if (!Occupied && !DriveInput && still && surrounded && BuryDepth > BuryAt) Bury();
            }
            else
            {
                // dug out (or one side dug clear to drive out of), or (with someone in it) only shallow enough to drive out of
                if (BuryDepth < BuryAt * 0.5f || !surrounded || (Occupied && BuryDepth < hullHeight * 0.4f)) Unbury();
                else if (body != null && !body.isKinematic)
                {
                    // something released it (a script, the test, a respawn): when it's dug out, it stays a physics body
                    buryWasKinematic = false;
                    body.isKinematic = true;
                }
            }
        }

        float BuryAt => Mathf.Max(0.3f, hullHeight * 0.15f);

        // ------------------------------------------------------------------ parked on the dirt

        /// <summary>Off: loose dirt slumps in under a parked truck's tyres and floats it up (for the tests' comparison).</summary>
        public static bool ParkHold = true;
        DigSite parkSite; Vector3 parkPos; Quaternion parkRot; float parkStill; Vector3 parkLast;
        readonly System.Collections.Generic.List<int> parkCells = new();

        /// <summary>Where its wheels stand (local x/z min..max) and how high they come up (local y max), or false for none.</summary>
        protected virtual bool ParkFootprint(out Vector3 min, out Vector3 max) { min = max = default; return false; }

        /// <summary>
        /// Standing still with nobody in it, the ground under its wheels is held, like under a concrete block: dirt
        /// piled or poured round it banks up against the tyres instead of slumping in under them and lifting a 20 t
        /// truck up on top of the pile. When it drives off, the ground is just ground again.
        /// </summary>
        void ParkCheck(DigSite site, bool still)
        {
            bool free = ParkHold && site != null && !Occupied && !DriveInput && !NetRemote;
            // (stopped a while to take hold; once held, dirt landing against it jolting it a little doesn't let go:
            // only really moving does)
            bool want = free && (still || parkSite == site);
            if (want && parkSite == site && (transform.position - parkPos).sqrMagnitude < 0.01f && Quaternion.Angle(transform.rotation, parkRot) < 2f) return;
            ParkRelease();
            if (!want || !ParkFootprint(out Vector3 mn, out Vector3 mx)) return;
            var t = transform;
            var wb = new Bounds(t.TransformPoint(mn), Vector3.zero);
            for (int i = 1; i < 8; i++) wb.Encapsulate(t.TransformPoint(new Vector3((i & 1) == 0 ? mn.x : mx.x, (i & 2) == 0 ? mn.y : mx.y, (i & 4) == 0 ? mn.z : mx.z)));
            parkCells.Clear();
            site.CellsUnder(wb, p => { var l = t.InverseTransformPoint(p); return l.x >= mn.x && l.x <= mx.x && l.z >= mn.z && l.z <= mx.z; }, parkCells);
            if (parkCells.Count == 0) return;
            site.AddSolid(this, parkCells, t.TransformPoint(new Vector3(0f, mx.y, 0f)).y);
            parkSite = site; parkPos = t.position; parkRot = t.rotation;
        }

        void ParkRelease()
        {
            if (parkSite == null) return;
            parkSite.RemoveSolid(this);
            parkSite = null;
        }
        /// <summary>Being driven (or test-driven): a machine pushing into a berm isn't buried.</summary>
        protected virtual bool DriveInput => false;
        /// <summary>The driver is on the throttle (a trailer's brakes let go when it pulls away).</summary>
        public bool Throttling => DriveInput;
        /// <summary>The driver's brake pedal for a trailer's brake controller: 1 on, 0 off, -1 this vehicle doesn't say (the trailer goes by how hard it slows).</summary>
        public virtual int BrakePedal => -1;

        void Bury()
        {
            Buried = true;
            if (body == null) return;
            buryWasKinematic = body.isKinematic;
            if (!body.isKinematic) { body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; }
            body.isKinematic = true;
        }

        void Unbury()
        {
            if (!Buried) return;
            Buried = false;
            // (it's held kinematic while buried: if it isn't now, something released it, and it stays released)
            if (body != null) body.isKinematic = NetRemote || (!Occupied && buryWasKinematic && body.isKinematic);
            if (Occupied) GameUI.Toast($"{displayName} is dug out");
        }

        /// <summary>The driver's eye point in the cab.</summary>
        public Transform CabEye => vehicleCamera != null && vehicleCamera.seat != null ? vehicleCamera.seat : FindCabView();

        Transform FindCabView()
        {
            foreach (var t in GetComponentsInChildren<Transform>(true)) if (t.name == "CabView") return t;
            return null;
        }

        public void Exit()
        {
            if (!Occupied) return;
            Occupied = false;
            NetExited?.Invoke(this);
            OnExitVehicle();
            if (vehicleCamera != null) vehicleCamera.gameObject.SetActive(false);
            if (GameUI.Instance != null && ReferenceEquals(GameUI.Instance.ActiveVehicle, this)) GameUI.Instance.ActiveVehicle = null;

            Vector3 p = exitPoint != null ? exitPoint.position : transform.position + transform.right * -2f;
            if (Physics.Raycast(p + Vector3.up * 3f, Vector3.down, out RaycastHit hit, 10f, ~0, QueryTriggerInteraction.Ignore)) p = hit.point + Vector3.up * 0.05f;
            driver.SetActive(true);
            driver.PlaceAt(p, transform.eulerAngles.y);
            var body = driver.GetComponent<FPSBase.Player.PlayerBody>();
            if (body != null) body.StandUp();
            driver = null;
        }

        // ------------------------------------------------------------------ look-at menu: refuel, reposition, tow

        public override void GetOptions(List<InteractOption> list)
        {
            bool friend = NetRemoteDriven;
            list.Add(new InteractOption
            {
                label = friend ? $"{NetDriverName} is driving it" : $"Get in   (fuel {fuel:0}/{fuelCapacity:0} L)",
                enabled = !friend, note = friend ? "a friend is in it" : null, run = Interact,
            });
            PassengerSeat.AddOption(this, list); // (Dec 10 2026: the trucks' right-hand seat)
            var tank = FuelTank.Near(this);
            if (tank != null)
            {
                float need = fuelCapacity - fuel;
                bool can = need >= 0.5f && tank.liters >= 0.5f && !friend;
                list.Add(new InteractOption
                {
                    label = $"Refuel from the {tank.label.ToLower()}   ({tank.liters:0}/{tank.capacity:0} L in it)",
                    enabled = can,
                    note = friend ? "a friend is in it" : need < 0.5f ? "tank's full" : "the tank is empty: fill it at the fuel pump",
                    run = p =>
                    {
                        float l = tank.FillMachine(this);
                        GameUI.Toast($"Pumped {l:0} L from the {tank.label.ToLower()} into {displayName}  ({tank.liters:0} L left in it)");
                    },
                });
            }
            foreach (var t in GetComponentsInChildren<FuelTank>())
                list.Add(FPSBase.Mining.FuelPump.FillOption(t, t.transform.position));
            ExtraOptions(list);
            Trailer.AddTruckOptions(this, list);
            list.Add(new InteractOption
            {
                label = "Reposition   (unstick it / set it upright nearby)",
                enabled = !friend && !Occupied && !(Buried && BuryDepth > hullHeight * 0.4f),
                note = friend ? "a friend is in it" : $"it's buried ({BuryDepth:0.0} m of dirt round it): dig one side clear first",
                run = p => Reposition(),
            });
            list.Add(new InteractOption
            {
                label = "Call a tow truck   (pick a spot on the map, you ride along)",
                // (the tow truck pulls out whatever Reposition can: one sunk part way in dirt that isn't banked up past a good part of it)
                enabled = !friend && !Occupied && !(Buried && BuryDepth > hullHeight * 0.4f),
                note = friend ? "a friend is in it" : $"it's buried ({BuryDepth:0.0} m of dirt round it): dig one side clear first",
                run = p => GameUI.Instance.OpenTow(this),
            });
        }

        /// <summary>Machine-specific look-at choices (a pickup's tidy tank).</summary>
        protected virtual void ExtraOptions(List<InteractOption> list) { }

        /// <summary>(Dec 5 2026, "it says its burried and i cant tow it away") parts left out of the machine's footprint for the buried
        /// check: an excavator's boom, stick and bucket (or a loader's arm) reach metres out past its tracks, and an excavator that had
        /// dug itself down had the ground looked at out there, up above its tracks on every side, so it counted as buried.</summary>
        protected virtual bool HullSkips(Renderer r) => false;

        /// <summary>Bounds of the machine in its own space (footprint and height).</summary>
        public Bounds LocalBounds
        {
            get
            {
                if (!localBoundsKnown) { localBounds = VehicleSpot.LocalBounds(transform); localBoundsKnown = true; }
                return localBounds;
            }
        }
        Bounds localBounds; bool localBoundsKnown;

        /// <summary>Tow price: a call-out fee, plus distance and the machine's weight.</summary>
        public float TowCost(Vector3 dest)
        {
            if (body == null) body = GetComponent<Rigidbody>();
            float km = Vector3.Distance(transform.position, dest) / 1000f;
            float tons = body != null ? body.mass / 1000f : 5f;
            return Mathf.Round(150f + km * 900f + tons * 6f);
        }

        /// <summary>Unstick: set it upright on clear, flat ground as close as possible to where it is.</summary>
        public void Reposition()
        {
            if (Occupied) return;
            TakeOver();
            float yaw = Heading();
            Place(FindRigSpot(transform.position, yaw, 25f), yaw);
            GameUI.Toast($"{displayName} repositioned");
        }

        /// <summary>
        /// Clear ground near `near` for it and its hooked trailers. With a trailer on, each spot is tried (the rig set
        /// down there) and kept only if the trailer's wheels meet the ground and nothing of either is in it (Dec 10 2026,
        /// "the trailer gets stuck in hills": on rolling ground it was set down straddling a hump, its wheels in the air).
        /// </summary>
        Vector3 FindRigSpot(Vector3 near, float yaw, float radius)
        {
            var hooked = Trailer.Hooked(this);
            if (hooked.Count == 0 || !RigFit) return VehicleSpot.FindFree(near, yaw, WithTrailers(), transform, radius);
            var others = new List<Transform>();
            foreach (var (t, _, _) in hooked) if (t != null) others.Add(t.transform);
            if (body == null) body = GetComponent<Rigidbody>();
            Vector3 p0 = transform.position; Quaternion r0 = transform.rotation;
            var back = new List<(Trailer t, Vector3 p, Quaternion r)>();
            foreach (var (t, _, _) in hooked) if (t != null) back.Add((t, t.transform.position, t.transform.rotation));
            float Misfit(Vector3 at)
            {
                Pose(at, yaw, hooked);
                Physics.SyncTransforms();
                float bad = 0.02f * VehicleSpot.BodyInGround(transform);
                foreach (var (t, _, _) in hooked) if (t != null) bad += t.GroundMisfit();
                return bad;
            }
            Vector3 spot = VehicleSpot.FindFree(near, yaw, WithTrailers(), transform, radius, others, Misfit);
            // (back where they were: Place moves them for real)
            transform.SetPositionAndRotation(p0, r0);
            if (body != null) { body.position = p0; body.rotation = r0; }
            foreach (var (t, p, r) in back) { t.transform.SetPositionAndRotation(p, r); t.Body.position = p; t.Body.rotation = r; }
            Physics.SyncTransforms();
            return spot;
        }

        /// <summary>(tests: variant hill0) off: a moved machine is set down dead level and its trailer only tipped up or down behind it, the old way.</summary>
        public static bool RigFit = true;

        /// <summary>Set it (and its trailers behind it) down at `ground` facing `yaw`, along the ground and out of it.</summary>
        void Pose(Vector3 ground, float yaw, List<(Trailer t, Vector3 p, Quaternion r)> hooked)
        {
            transform.SetPositionAndRotation(ground + Vector3.up * 0.6f, RigFit ? AlongGround(ground, yaw) : Quaternion.Euler(0f, yaw, 0f));
            if (RigFit) LiftClear();
            if (body != null) { body.position = transform.position; body.rotation = transform.rotation; }
            Trailer.Follow(this, hooked);
        }

        /// <summary>Its footprint, and a hooked trailer's straight out behind it (it's set down there with it).</summary>
        Bounds WithTrailers()
        {
            var b = LocalBounds;
            foreach (var (t, _, _) in Trailer.Hooked(this))
            {
                if (t == null) continue;
                var tb = VehicleSpot.LocalBounds(t.transform);
                b.Encapsulate(new Vector3(b.center.x, b.min.y, b.min.z - tb.size.z));
                b.Encapsulate(new Vector3(b.center.x - tb.extents.x, b.min.y, b.min.z));
                b.Encapsulate(new Vector3(b.center.x + tb.extents.x, b.min.y, b.min.z));
            }
            return b;
        }

        /// <summary>The way it points on the map, even rolled on its side or roof (eulerAngles.y can swing round then).</summary>
        float Heading()
        {
            Vector3 f = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            return f.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(f).eulerAngles.y : transform.eulerAngles.y;
        }

        /// <summary>A tow truck takes it to `dest` (paid); the player rides along and gets dropped next to it.</summary>
        public bool TowTo(Vector3 dest, PlayerInteractor player)
        {
            if (Occupied || Buried) return false;
            var eco = Economy.Instance;
            float cost = TowCost(dest);
            if (eco != null && !eco.TrySpend(cost)) return false;
            TakeOver();
            float yaw = Heading();
            // (its hooked trailer too: it's set down straight out behind the truck, so that has to be clear ground as well)
            Place(FindRigSpot(dest, yaw, 40f), yaw);
            if (player != null)
            {
                // you climb out of the tow truck beside it
                var lb = LocalBounds;
                Vector3 side = transform.right * (lb.extents.x + 1.5f) + transform.TransformDirection(new Vector3(lb.center.x, 0f, lb.center.z));
                Vector3 me = FPSBase.Mining.VehicleDealer.GroundAt(transform.position + side) + Vector3.up * 0.1f;
                player.PlaceAt(me, Quaternion.LookRotation(Vector3.ProjectOnPlane(transform.position - me, Vector3.up).normalized + Vector3.forward * 1e-4f).eulerAngles.y);
            }
            GameUI.Toast(eco != null && eco.Unlimited ? $"{displayName} towed (free in test mode)" : $"{displayName} towed for ${cost:N0}");
            return true;
        }

        /// <summary>(Dec 2026) A friend's game ran it last: this game runs it from now (the jetboat's bow rope tied or untied from a trailer).</summary>
        public void NetTakeOver() => TakeOver();

        /// <summary>A friend's game ran it last: this game takes it over before moving it, so it sticks.</summary>
        void TakeOver()
        {
            if (!NetRemote) return;
            SetNetRemote(false);
            NetEntered?.Invoke(this);
            NetExited?.Invoke(this);
        }

        void Place(Vector3 ground, float yaw)
        {
            if (body == null) body = GetComponent<Rigidbody>();
            if (Buried) Unbury();
            Trailer.ReleaseCargo(this);
            var hooked = Trailer.Hooked(this);
            Pose(ground, yaw, hooked);
            if (body != null && !body.isKinematic) { body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; }
            Physics.SyncTransforms();
        }

        /// <summary>
        /// (Dec 10 2026, "the trailer gets stuck in hills") Facing `yaw`, tipped to lie along the ground under its footprint
        /// (30 degrees at most). It was set down dead level: on a hillside its nose or tail went into the slope, it couldn't
        /// drive off, and its trailer was set down off a hitch the wrong height for the ground behind.
        /// </summary>
        Quaternion AlongGround(Vector3 at, float yaw)
        {
            var lb = LocalBounds;
            var flat = Quaternion.Euler(0f, yaw, 0f);
            Vector3 f = flat * Vector3.forward, r = flat * Vector3.right;
            Vector3 c = at + flat * new Vector3(lb.center.x, 0f, lb.center.z);
            float hz = Mathf.Max(0.5f, lb.extents.z * 0.8f), hx = Mathf.Max(0.5f, lb.extents.x * 0.8f);
            float yf = VehicleSpot.Floor(c + f * hz).y, yb = VehicleSpot.Floor(c - f * hz).y;
            float yr = VehicleSpot.Floor(c + r * hx).y, yl = VehicleSpot.Floor(c - r * hx).y;
            Vector3 n = Vector3.Cross(f * (2f * hz) + Vector3.up * (yf - yb), r * (2f * hx) + Vector3.up * (yr - yl)).normalized;
            if (n.y < 0.1f) return flat;
            if (Vector3.Angle(n, Vector3.up) > 30f) n = Vector3.RotateTowards(Vector3.up, n, 30f * Mathf.Deg2Rad, 0f);
            return Quaternion.LookRotation(Vector3.ProjectOnPlane(f, n).normalized, n);
        }

        /// <summary>
        /// Set on its wheels: the lowest of them, hanging at rest on its spring, just clear of the ground, none down in it (on a
        /// hump, or the ground rising under one end). (Its LocalBounds won't do for this: measured while it stood tipped, they reach well below its wheels.)
        /// </summary>
        void LiftClear()
        {
            // and down onto them: it was dropped from 60 cm up, and a trailer behind it was jolted about as it landed
            float need = float.MinValue;
            foreach (var w in GetComponentsInChildren<WheelCollider>())
            {
                if (!w.enabled) continue;
                Vector3 top = w.transform.TransformPoint(w.center);
                Vector3 b = top - w.transform.up * (w.suspensionDistance * w.suspensionSpring.targetPosition + w.radius);
                need = Mathf.Max(need, VehicleSpot.Floor(b).y + 0.05f - b.y);
            }
            if (need > float.MinValue) transform.position += Vector3.up * Mathf.Max(need, -0.6f);
        }

        /// <summary>Tipped over or stuck: lift the machine a little and set it back on its tracks/wheels.</summary>
        public void Recover()
        {
            if (body == null) body = GetComponent<Rigidbody>();
            Vector3 p = transform.position;
            float y = FPSBase.Mining.VehicleDealer.GroundAt(p).y;
            transform.SetPositionAndRotation(new Vector3(p.x, Mathf.Max(p.y, y) + 1.2f, p.z), Quaternion.Euler(0f, transform.eulerAngles.y, 0f));
            if (body != null && !body.isKinematic) { body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; }
            Physics.SyncTransforms();
            GameUI.Toast($"{displayName} set back upright");
        }

        /// <summary>Bring an empty machine to a spot (map "Recall").</summary>
        public bool RecallTo(Vector3 spot, float yaw)
        {
            if (Occupied) return false;
            if (body == null) body = GetComponent<Rigidbody>();
            float y = FPSBase.Mining.VehicleDealer.GroundAt(spot).y;
            transform.SetPositionAndRotation(new Vector3(spot.x, y + 0.8f, spot.z), Quaternion.Euler(0f, yaw, 0f));
            if (body != null && !body.isKinematic) { body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; }
            Physics.SyncTransforms();
            return true;
        }

        public void Refuel(float liters) => fuel = Mathf.Min(fuelCapacity, fuel + liters);

        /// <summary>What the operator is doing with the cab controls this frame (set by DriveUpdate).</summary>
        protected CabInput cab;
        public CabInput CabState => cab;
        CabControls cabControls;
        bool cabLooked;
        public CabControls Controls3D
        {
            get
            {
                if (!cabLooked) { cabControls = GetComponentInChildren<CabControls>(true); cabLooked = true; }
                return cabControls;
            }
        }

        protected virtual void Update()
        {
            if (NetRemote)
            {
                ParkRelease(); // (a friend runs it: it moves when they say)
                workAmount = netWork;
                if (Controls3D != null) Controls3D.Set(cab);
                NetShow(Time.deltaTime);
                if (!smokeFitted) { smokeFitted = true; VehicleLights.Fit(this); }
                if (engine == null) engine = EngineAudio.Attach(this);
                // (a friend's machine: only how hard it's working comes over; the rams take most of it when it isn't driving)
                engine.Drive((NetRemoteDriven || NetAuto) && fuel > 0f, workAmount, Mathf.Abs(NetSpeed), Mathf.Clamp01(workAmount - Mathf.Abs(NetSpeed) / 6f), 0f, 0f);
                StepGauges();
                return;
            }
            if ((buryTimer -= Time.deltaTime) <= 0f) { buryTimer = 0.3f; BuryCheck(); }
            // (someone got in, or it was moved: it's not standing there any more)
            else if (parkSite != null && (Occupied || (transform.position - parkPos).sqrMagnitude > 0.01f)) ParkRelease();
            workAmount = 0f;
            hydraulicAmount = strainAmount = scrapeAmount = 0f;
            pressureAmount = -1f; reliefAmount = 0f;
            cab = default;
            bool blocked = GameUI.Instance != null && GameUI.Instance.BlocksGameplay;
            if (Occupied && !blocked)
            {
                if (Controls.Pressed(GameAction.Interact) && Time.frameCount > enteredFrame) { Exit(); return; }
                if (Controls.Pressed(GameAction.Recover)) Recover();
                DriveUpdate(Time.deltaTime);
            }
            else { IdleUpdate(Time.deltaTime); workAmount = Mathf.Max(workAmount, TestWork); }
            if (Controls3D != null) Controls3D.Set(cab);

            if ((trampleTimer -= Time.deltaTime) <= 0f) { trampleTimer = 0.1f; TrampleGround(); }
            if (engine == null) engine = EngineAudio.Attach(this);
            // (every machine smokes: the excavators mark their own stacks, the rest get one fitted)
            if (!smokeFitted) { smokeFitted = true; if (GetComponent<ExhaustSmoke>() == null) ExhaustSmoke.Fit(this); VehicleLights.Fit(this); }
            if (body == null) body = GetComponent<Rigidbody>();
            engine.Hydraulics(pressureAmount, reliefAmount);
            engine.Drive(Occupied && fuel > 0f, workAmount, body != null && !body.isKinematic ? body.linearVelocity.magnitude : 0f, hydraulicAmount, strainAmount, scrapeAmount);
            StepGauges();

            if (Occupied && fuel > 0f)
            {
                float lph = Mathf.Lerp(idleBurn, workBurn, Mathf.Clamp01(workAmount)) * CabTuning.Fuel(this); // (the work mode: Eco burns less, Power more)
                fuel = Mathf.Max(0f, fuel - lph * timeScaleHours * Time.deltaTime);
                if (fuel <= 0f) GameUI.Toast($"{displayName} is out of fuel! Buy fuel at the fuel pump.");
            }
        }

        // the body scraping the dirt (a bumper in a dip, a belly on a hump) shoves it aside rather than stopping dead
        void OnCollisionEnter(Collision c) { BodyDirt.Contact(body != null ? body : (body = GetComponent<Rigidbody>()), c); OnBodyContact(c); }
        void OnCollisionStay(Collision c) { BodyDirt.Contact(body != null ? body : (body = GetComponent<Rigidbody>()), c); OnBodyContact(c); }
        /// <summary>Something solid touching the machine this physics step (a truck's tyres climbing a lip use it).</summary>
        protected virtual void OnBodyContact(Collision c) { }

        float trampleTimer, lastTrample;
        Rigidbody body;
        Vector3 lastPos;
        Quaternion lastRot;
        bool hasPose;
        TrackAnimator tracks;
        bool tracksLooked;

        /// <summary>
        /// Wheels/tracks scuff the grass off the dirt field, rut loose dirt and press into the ground while the
        /// machine moves. Each contact's own movement counts, so a tracked machine turning on the spot (which
        /// barely moves its body) still scrubs both track ends round.
        /// </summary>
        void TrampleGround()
        {
            var site = DigSite.At(transform.position);
            if (site == null) return;
            if (body == null) body = GetComponent<Rigidbody>();
            if (body == null || body.isKinematic) { hasPose = false; return; }
            float dt = Time.time - lastTrample;
            lastTrample = Time.time;
            Vector3 prevPos = lastPos; Quaternion prevRot = lastRot;
            bool had = hasPose && dt > 0.01f && dt < 0.5f;
            lastPos = transform.position; lastRot = transform.rotation; hasPose = true;
            if (!had) return;
            if ((transform.position - prevPos).sqrMagnitude > 9f) return; // recovered / teleported
            int nc = 0;
            foreach (var _ in ContactPoints()) nc++;
            float perContact = body.mass / Mathf.Max(1, nc);
            float tonnes = body.mass / 1000f;
            Quaternion inv = Quaternion.Inverse(transform.rotation);
            foreach (var p in ContactPoints())
            {
                Vector3 before = prevPos + prevRot * (inv * (p - transform.position));
                Vector3 v = (p - before) / dt;
                v.y = 0f;
                if (v.sqrMagnitude < 0.04f) continue;
                site.Trample(p, ContactRadius);
                site.Rut(p, ContactRadius, perContact, v);
                site.Compact(p, ContactRadius * 1.1f, tonnes);
                site.TrackPress(p, ContactRadius, tonnes, transform.forward, v);
            }
        }

        TrackAnimator Tracks
        {
            get
            {
                if (!tracksLooked) { tracks = GetComponent<TrackAnimator>(); tracksLooked = true; }
                return tracks;
            }
        }

        protected virtual float ContactRadius => Tracks != null ? Mathf.Max(0.2f, Tracks.ShoeWidth * 0.6f) : 0.35f;

        /// <summary>Where the machine touches the ground: along the bottom of each track, else four points under the main box collider.</summary>
        protected virtual IEnumerable<Vector3> ContactPoints()
        {
            if (Tracks != null)
            {
                foreach (var p in Tracks.GroundPoints()) yield return p;
                yield break;
            }
            var box = GetComponent<BoxCollider>();
            if (box == null) yield break;
            Vector3 c = box.center, s = box.size;
            float y = c.y - s.y * 0.5f;
            for (int i = 0; i < 4; i++)
                yield return transform.TransformPoint(new Vector3((i % 2 == 0 ? -0.36f : 0.36f) * s.x, y, (i < 2 ? -0.38f : 0.38f) * s.z));
        }

        protected virtual void OnEnterVehicle() { }
        bool enteredBuried;
        protected virtual void OnExitVehicle() { }
        protected abstract void DriveUpdate(float dt);
        protected virtual void IdleUpdate(float dt) { }
        /// <summary>(tests) driven with nobody in the seat: the throttle the test holds, revving the engine as a driver's would.</summary>
        protected virtual float TestWork => 0f;

        public string HudTitle => displayName;
        public virtual string HudBody => $"Fuel {fuel:0.0} / {fuelCapacity:0} L";
        public abstract string HudControls { get; }
        public virtual float HudBar => -1f;
        public virtual string HudBarLabel => "";
    }
}
