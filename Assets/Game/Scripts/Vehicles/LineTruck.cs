using System.Collections.Generic;
using FPSBase.Core;
using FPSBase.World;
using UnityEngine;

namespace FPSBase.Vehicles
{
    /// <summary>
    /// (Nov 29 2026, "add the powerline truck ... with real world examples and measurements and specs ... a way to put posts in the ground and
    /// the cables automatically connect if within range of the main power line that follows the paved highway")
    /// A digger derrick on a tandem chassis, built like the usual utility line truck: a turret at the back with a 3-section telescopic boom
    /// (6 m in, 14 m out, swings all the way round), a 24 inch (0.61 m) auger hung off the boom tip on its own drive, outriggers that come down
    /// when the boom's off its cradle, and a rack of four 40 ft (12.2 m) class 4 wooden poles down the side. Park it, swing the boom with the
    /// arrow keys, run it out and in (E / Q), put the auger over the spot and press R: it digs the hole 1.83 m (6 ft) deep, picks a pole off
    /// the rack, swings it up and stands it in. A pole in reach of the highway's power line (or of a pole that's wired already) is wired up
    /// on its own. R over a pole pulls it back out onto the rack.
    /// </summary>
    public class LineTruck : DumpPickup
    {
        [Header("Digger derrick")]
        public Transform turret, boom, boomExt, boomExt2, boomTip, auger, augerSpin, rackPoles, liftPole;
        public Transform[] outriggers;
        public float baseBoom = 6.0f, maxExtend = 8.0f, swingSpeed = 18f, liftSpeed = 9f, extendSpeed = 0.9f;
        public int rackSize = 4;
        public float polePrice = 600f;

        public float Yaw { get; private set; }
        public float Lift { get; private set; }
        public float Extend { get; private set; }
        public int Stock { get; private set; } = 4;
        public int Phase { get; private set; } // 0 idle, 1 digging, 2 setting the pole, 3 pulling one
        public float PhaseT { get; private set; }
        public bool Stowed => Lift < 2f && Extend < 0.05f && Mathf.Abs(Yaw) < 2f;
        public int PolesSet { get; private set; }

        Vector3 hole; float holeAt;
        Rigidbody rb;
        float outrig; float testYaw, testLift, testExt; bool testOn;
        const float DigTime = 6f, SetTime = 5f, PullTime = 5f, AugerLen = 2.2f;

        void Start()
        {
            rb = GetComponent<Rigidbody>();
            Stock = Mathf.Clamp(Stock, 0, rackSize);
            ShowRack();
            if (liftPole != null) liftPole.gameObject.SetActive(false);
            Apply(0f);
        }

        /// <summary>Tests and saves.</summary>
        public void SetStock(int n) { Stock = Mathf.Clamp(n, 0, rackSize); ShowRack(); }
        /// <summary>Tests: work the boom with nobody in the cab (eases there).</summary>
        public void TestBoom(float yaw, float lift, float ext) { testOn = true; testYaw = yaw; testLift = lift; testExt = ext; }
        /// <summary>Tests: press R with nobody in the cab.</summary>
        public bool TestSetOrPull() => SetOrPull();

        void ShowRack()
        {
            if (rackPoles == null) return;
            for (int i = 0; i < rackPoles.childCount; i++) rackPoles.GetChild(i).gameObject.SetActive(i < Stock);
        }

        /// <summary>Where the auger would dig: the ground straight under the boom tip.</summary>
        public bool Spot(out Vector3 at, out float tipHeight)
        {
            at = boomTip != null ? boomTip.position : transform.position; tipHeight = 0f;
            var hits = Physics.RaycastAll(at + Vector3.up * 0.2f, Vector3.down, 30f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue; bool got = false;
            foreach (var h in hits)
            {
                if (h.collider.attachedRigidbody != null && h.collider.attachedRigidbody == rb) continue;
                if (h.collider.GetComponentInParent<LineTruck>() == this) continue;
                if (h.distance < best) { best = h.distance; at = h.point; got = true; }
            }
            if (got) tipHeight = boomTip.position.y - at.y;
            return got;
        }

        string WhyNot(Vector3 at, float tipH, bool pulling)
        {
            if (rb != null && rb.linearVelocity.magnitude > 0.5f) return "stop the truck first";
            if (!HasFuel) return "out of fuel: the derrick runs off the engine";
            Vector3 flat = at - (turret != null ? turret.position : transform.position); flat.y = 0f;
            // (Nov 29 2026, "the pole truck just places a pole in the middle of it and it gets stuck") stowed, the boom tip's over the truck's
            // own body: the hole was dug under it and the pole stood up through it. Not on the truck, or within a metre of its sides
            if (Stowed) return "the boom's stowed: swing it out to the side, raise it and run it out first";
            if (OverTruck(at, 1.2f)) return "that's under the truck: swing the boom out to the side, clear of it";
            if (flat.magnitude < 2.5f) return "too close in to the truck: swing the boom out";
            if (tipH > AugerLen + 7f) return "the boom tip's too high over the ground: lower the boom";
            if (tipH < AugerLen + 0.3f) return "the boom tip's too low for the auger: raise the boom";
            if (pulling) return null;
            if (Stock <= 0) return "the pole rack's empty: get out and buy poles for it";
            if (RiverWater.DepthAt(at, out float d, out _) && d > 0.15f) return "that's in the water";
            int near = PowerLine.Nearest(at, 6f);
            if (near >= 0) return "there's a pole there already (R over one pulls it out)";
            foreach (var h in WorldGen.PowerPoles) { Vector3 q = h - at; q.y = 0f; if (q.magnitude < 6f) return "that's on the highway line's pole"; }
            return null;
        }

        /// <summary>Is `p` on the truck's footprint (its body, `pad` metres more all round)?</summary>
        public bool OverTruck(Vector3 p, float pad)
        {
            var box = GetComponent<BoxCollider>();
            Vector3 half = box != null ? box.size * 0.5f : new Vector3(1.3f, 0f, 5.2f), c = box != null ? box.center : Vector3.zero;
            Vector3 l = transform.InverseTransformPoint(p) - c;
            return Mathf.Abs(l.x) < half.x + pad && Mathf.Abs(l.z) < half.z + pad;
        }

        bool SetOrPull()
        {
            if (Phase != 0) return false;
            if (!Spot(out var at, out float tipH)) { GameUI.Toast("No ground under the boom tip"); return false; }
            bool pull = PowerLine.Nearest(at, 3f) >= 0;
            string why = WhyNot(at, tipH, pull);
            if (why != null) { GameUI.Toast("Can't " + (pull ? "pull the pole" : "set a pole") + ": " + why); return false; }
            if (pull && Stock >= rackSize) { GameUI.Toast("The rack's full: no room for that pole"); return false; }
            if (pull) { int i = PowerLine.Nearest(at, 3f); hole = PowerLine.Poles[i].at; }
            else hole = at;
            holeAt = hole.y;
            Phase = pull ? 3 : 1; PhaseT = 0f;
            GameUI.Toast(pull ? "Pulling the pole: the boom takes its weight and draws it up out of the hole" : "Digging the hole: 24 in auger, 6 ft down");
            return true;
        }

        // ------------------------------------------------------------------ every frame

        protected override void DriveUpdate(float dt)
        {
            if (vehicleCamera != null) vehicleCamera.AllowMouse = true;
            float yawIn = Controls.Axis(GameAction.ChuteRight, GameAction.ChuteLeft);
            float liftIn = Controls.Axis(GameAction.ChuteUp, GameAction.ChuteDown);
            float extIn = Controls.Axis(GameAction.BoxUp, GameAction.BoxDown);
            if (Controls.Pressed(GameAction.ConcreteLoad)) SetOrPull();
            if (Controls.Pressed(GameAction.DiffLock)) { rearLocked = !rearLocked; GameUI.Toast(rearLocked ? "Rear diff LOCKED" : "Rear diff open"); }
            bool moving = rb != null && rb.linearVelocity.magnitude > 0.6f;
            if (moving && (Mathf.Abs(yawIn) + Mathf.Abs(liftIn) + Mathf.Abs(extIn) > 0.1f) && !Stowed) { yawIn = liftIn = extIn = 0f; }
            Work(yawIn, liftIn, extIn, dt);

            float throttle = Controls.Axis(GameAction.DriveForward, GameAction.DriveBack);
            if (!Stowed && Mathf.Abs(throttle) > 0.1f)
            {
                if (Controls.Pressed(GameAction.DriveForward) || Controls.Pressed(GameAction.DriveBack))
                    GameUI.Toast($"The boom's off its cradle (the outriggers are down): stow it to drive — swing it to the front, run it in ({Controls.N(GameAction.BoxDown)}) and lower it ({Controls.N(GameAction.ChuteDown)})");
                throttle = 0f;
            }
            cab.wheel = Controls.Axis(GameAction.SteerRight, GameAction.SteerLeft);
            cab.pedalR = Mathf.Max(0f, throttle); cab.pedalL = Mathf.Max(0f, -throttle);
            cab.right = new Vector2(yawIn, -liftIn);
            workAmount = Mathf.Abs(throttle) + (Phase != 0 ? 0.6f : 0f) + (Mathf.Abs(yawIn) + Mathf.Abs(liftIn) + Mathf.Abs(extIn)) * 0.3f;
            hydraulicAmount = Mathf.Max(Mathf.Abs(yawIn), Mathf.Max(Mathf.Abs(liftIn), Mathf.Abs(extIn))) * 0.7f + (Phase != 0 ? 0.5f : 0f);
            ApplyDrive(HasFuel ? throttle : 0f, Controls.Axis(GameAction.SteerRight, GameAction.SteerLeft), Controls.Held(GameAction.Handbrake) || !Stowed);
        }

        protected override void IdleUpdate(float dt)
        {
            base.IdleUpdate(dt);
            float y = 0f, l = 0f, e = 0f;
            if (testOn)
            {
                y = Mathf.Clamp((Mathf.DeltaAngle(Yaw, testYaw)) / 5f, -1f, 1f);
                l = Mathf.Clamp((testLift - Lift) / 3f, -1f, 1f);
                e = Mathf.Clamp((testExt - Extend) / 0.5f, -1f, 1f);
            }
            Work(y, l, e, dt);
            if (Phase != 0 || testOn) workAmount = Mathf.Max(workAmount, 0.4f);
        }

        void Work(float yawIn, float liftIn, float extIn, float dt)
        {
            if (Phase != 0 || !HasFuel) { yawIn = liftIn = extIn = 0f; }
            Yaw = Mathf.Repeat(Yaw + yawIn * swingSpeed * dt + 180f, 360f) - 180f;
            Lift = Mathf.Clamp(Lift + liftIn * liftSpeed * dt, 0f, 75f);
            Extend = Mathf.Clamp(Extend + extIn * extendSpeed * dt, 0f, maxExtend);
            // (down near the cradle with the boom run in, it settles onto it, straight ahead)
            if (Lift < 8f && Extend < 0.05f && Mathf.Abs(Yaw) < 25f && liftIn <= 0f && Mathf.Abs(yawIn) < 0.01f) Yaw = Mathf.MoveTowards(Yaw, 0f, swingSpeed * dt);
            PhaseStep(dt);
            Apply(dt);
        }

        void PhaseStep(float dt)
        {
            if (Phase == 0) return;
            PhaseT += dt;
            if ((Phase == 1 || Phase == 2) && OverTruck(hole, 0.5f)) { Phase = 0; PhaseT = 0f; GameUI.Toast("Stopped: the truck's moved over the hole"); return; }
            if (Phase == 1 && PhaseT >= DigTime) { Phase = 2; PhaseT = 0f; Stock--; ShowRack(); GameUI.Toast("Hole dug: the boom picks a pole off the rack and stands it in"); }
            else if (Phase == 2 && PhaseT >= SetTime)
            {
                Phase = 0; PhaseT = 0f;
                var p = PowerLine.Add(hole);
                PolesSet++;
                if (p.Live)
                {
                    float d = p.parent == -1 ? Vector3.Distance(Flat(p.hw), Flat(p.at)) : Vector3.Distance(Flat(PowerLine.Poles[p.parent].at), Flat(p.at));
                    GameUI.Toast($"Pole set and wired: {(p.parent == -1 ? "off the highway line" : "off the last pole")}, a {d:0} m span. {Stock} pole{(Stock == 1 ? "" : "s")} left on the rack");
                }
                else
                {
                    float d = PowerLine.LiveDistance(p.at, out _);
                    GameUI.Toast($"Pole set, but it's not wired: the nearest live line is {d:0} m off (a span reaches {PowerLine.Reach:0} m). Set one between");
                }
            }
            else if (Phase == 3 && PhaseT >= PullTime)
            {
                Phase = 0; PhaseT = 0f;
                if (PowerLine.RemoveNear(hole, 3f)) { Stock = Mathf.Min(rackSize, Stock + 1); ShowRack(); GameUI.Toast($"Pole pulled and back on the rack ({Stock} of {rackSize})"); }
            }
        }

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

        void Apply(float dt)
        {
            if (turret != null) turret.localRotation = Quaternion.Euler(0f, Yaw, 0f);
            if (boom != null) boom.localRotation = Quaternion.Euler(-Lift, 0f, 0f);
            if (boomExt != null) boomExt.localPosition = new Vector3(0f, 0f, Extend * 0.5f);
            if (boomExt2 != null) boomExt2.localPosition = new Vector3(0f, 0f, Extend * 0.5f);
            outrig = Mathf.MoveTowards(outrig, Stowed && Phase == 0 ? 0f : 1f, dt * 0.8f);
            if (outriggers != null) foreach (var o in outriggers) if (o != null) o.localScale = new Vector3(1f, Mathf.Lerp(0.15f, 1f, outrig), 1f);
            // the auger hangs plumb off the tip; digging, it's run down into the ground and turns
            if (auger != null && boomTip != null)
            {
                float drop = 0f;
                if ((Phase == 1 || Phase == 3) && boomTip != null)
                {
                    float toGround = Mathf.Max(0f, boomTip.position.y - holeAt - AugerLen);
                    float k = Phase == 1 ? Mathf.Clamp01(PhaseT / (DigTime * 0.25f)) : 0f;
                    float into = Phase == 1 ? Mathf.Clamp01((PhaseT - DigTime * 0.25f) / (DigTime * 0.6f)) * PowerLine.SetDepth * (PhaseT < DigTime * 0.9f ? 1f : Mathf.Lerp(1f, 0f, (PhaseT - DigTime * 0.9f) / (DigTime * 0.1f))) : 0f;
                    drop = toGround * (Phase == 1 ? (PhaseT < DigTime * 0.9f ? k : Mathf.Lerp(1f, 0f, (PhaseT - DigTime * 0.9f) / (DigTime * 0.1f))) : 0f) + into;
                }
                auger.SetPositionAndRotation(boomTip.position + Vector3.down * drop, Quaternion.LookRotation(Vector3.ProjectOnPlane(transform.forward, Vector3.up), Vector3.up));
                if (augerSpin != null && Phase == 1 && PhaseT > DigTime * 0.2f) augerSpin.Rotate(0f, 300f * dt, 0f, Space.Self);
            }
            // the pole on the line: picked up near its top, its foot swung into the hole and stood up (or drawn up out of it)
            if (liftPole != null)
            {
                bool show = Phase == 2 || Phase == 3;
                if (liftPole.gameObject.activeSelf != show) liftPole.gameObject.SetActive(show);
                if (show && boomTip != null)
                {
                    float k = Phase == 2 ? Mathf.SmoothStep(0f, 1f, PhaseT / SetTime) : 1f - Mathf.SmoothStep(0f, 1f, PhaseT / PullTime);
                    Vector3 foot = hole + Vector3.down * PowerLine.SetDepth * k;
                    Vector3 grip = boomTip.position + Vector3.down * 0.6f;
                    Vector3 up = (grip - foot); if (up.sqrMagnitude < 0.01f) up = Vector3.up;
                    Vector3 dir = Vector3.Slerp(up.normalized, Vector3.up, k);
                    liftPole.SetPositionAndRotation(foot + dir * PowerLine.PoleLength * 0.5f, Quaternion.FromToRotation(Vector3.up, dir));
                }
            }
        }

        // ------------------------------------------------------------------ menu, multiplayer, HUD

        protected override void ExtraOptions(List<InteractOption> list)
        {
            base.ExtraOptions(list);
            int room = rackSize - Stock;
            float cost = room * polePrice;
            list.Add(new InteractOption
            {
                label = room > 0 ? $"Load the pole rack   ({room} × 40 ft class 4 pole, ${cost:N0})" : "Pole rack full (4 × 40 ft poles)",
                enabled = room > 0 && !NetRemote, note = room > 0 ? "a friend's game runs this truck" : "the rack's full",
                run = p =>
                {
                    if (Economy.Instance != null && !Economy.Instance.TrySpend(cost)) { GameUI.Toast($"Not enough money: {room} poles are ${cost:N0}"); return; }
                    SetStock(rackSize);
                    GameUI.Toast($"Pole rack loaded: {rackSize} poles");
                },
            });
        }

        float netYaw, netLift, netExt; bool netSeen;
        public override void NetWrite(System.IO.BinaryWriter w)
        {
            base.NetWrite(w);
            w.Write(Yaw); w.Write(Lift); w.Write(Extend); w.Write((byte)Phase); w.Write(PhaseT); w.Write((byte)Stock);
            w.Write(hole.x); w.Write(hole.y); w.Write(hole.z);
            // (the poles that are up: every couple of seconds, not every packet)
            bool send = Time.frameCount % 90 == 0;
            w.Write(send ? PowerLine.Poles.Count : -1);
            if (send) foreach (var p in PowerLine.Poles) { w.Write(p.at.x); w.Write(p.at.y); w.Write(p.at.z); }
        }
        public override void NetRead(System.IO.BinaryReader r)
        {
            base.NetRead(r);
            netYaw = r.ReadSingle(); netLift = r.ReadSingle(); netExt = r.ReadSingle(); Phase = r.ReadByte(); PhaseT = r.ReadSingle();
            int st = r.ReadByte(); if (st != Stock) { Stock = st; ShowRack(); }
            hole = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); holeAt = hole.y;
            int n = r.ReadInt32();
            if (n >= 0)
            {
                var at = new List<Vector3>(n);
                for (int i = 0; i < n; i++) at.Add(new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()));
                PowerLine.SetFrom(at);
            }
            netSeen = true;
        }
        protected override void NetShow(float dt)
        {
            base.NetShow(dt);
            if (!netSeen) return;
            Yaw = Mathf.LerpAngle(Yaw, netYaw, 1f - Mathf.Exp(-dt * 10f));
            Lift = Mathf.Lerp(Lift, netLift, 1f - Mathf.Exp(-dt * 10f));
            Extend = Mathf.Lerp(Extend, netExt, 1f - Mathf.Exp(-dt * 10f));
            Apply(dt);
        }

        public override float HudBar => Stock / (float)Mathf.Max(1, rackSize);
        public override string HudBarLabel => $"Pole rack {Stock} / {rackSize} (40 ft class 4)";
        public override string HudBody
        {
            get
            {
                float kmh = rb != null ? rb.linearVelocity.magnitude * 3.6f : 0f;
                string spot = "";
                if (boomTip != null && Spot(out var at, out float tipH))
                {
                    bool pull = PowerLine.Nearest(at, 3f) >= 0;
                    string why = WhyNot(at, tipH, pull);
                    float live = PowerLine.LiveDistance(at, out _);
                    spot = why != null ? $"Here: {why}" : pull ? "Here: a pole — R pulls it" : $"Here: R sets a pole ({(live <= PowerLine.Reach ? $"it'll wire up: {live:0} m to the live line" : $"not in reach of the line: {live:0} m, {PowerLine.Reach:0} m at most")})";
                }
                string phase = Phase == 1 ? $"Digging {PhaseT / DigTime * 100f:0}%" : Phase == 2 ? $"Setting the pole {PhaseT / SetTime * 100f:0}%" : Phase == 3 ? $"Pulling the pole {PhaseT / PullTime * 100f:0}%" : Stowed ? "Boom stowed" : "Boom out (outriggers down)";
                return $"Fuel {fuel:0.0} / {fuelCapacity:0} L    Speed {kmh:0} km/h\n" +
                       $"{phase}   Boom {Lift:0}° up, swung {Yaw:0}°, reach {baseBoom + Extend:0.0} m\n" +
                       $"{spot}\n" +
                       $"Poles up {PowerLine.Poles.Count} ({PowerLine.Live} live)";
            }
        }
        public override string HudControls =>
            $"{Controls.N(GameAction.DriveForward)}/{Controls.N(GameAction.DriveBack)} throttle / brake-reverse · {Controls.N(GameAction.SteerLeft)}/{Controls.N(GameAction.SteerRight)} steer · {Controls.N(GameAction.Handbrake)} handbrake\n" +
            $"{Controls.N(GameAction.ChuteLeft)}/{Controls.N(GameAction.ChuteRight)} swing the boom · {Controls.N(GameAction.ChuteUp)}/{Controls.N(GameAction.ChuteDown)} boom up / down · {Controls.N(GameAction.BoxUp)}/{Controls.N(GameAction.BoxDown)} run it out / in · {Controls.N(GameAction.ConcreteLoad)} set a pole / pull one (under the boom tip)\n" +
            $"{Controls.N(GameAction.DiffLock)} rear diff lock · Mouse look · {Controls.N(GameAction.CabView)} cab view · get out to buy poles for the rack";
    }
}
