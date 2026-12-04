using System.Collections;
using System.Collections.Generic;
using FPSBase.Core;
using FPSBase.Mining;
using FPSBase.Vehicles;
using UnityEngine;

namespace FPSBase.City
{
    /// <summary>
    /// (Dec 2026, "add AI dump truck drivers that you can hire in your phone and assign them a vehicle and tell them to dump a specific
    /// spot and park in a specific spot, or just have them park in a specific spot and dump at the gravel place or gold sieve") A driver
    /// you hired on your phone, in one of your dump trucks. It waits where you told it to park; once you've loaded it (or you tell it to
    /// go) it drives to where it dumps: a spot you picked on the map (it tips the load with the tail on the spot), or the gold wash plant
    /// (it backs up the ramp and tips into the hopper). Or it fetches gravel, sand or topsoil from the landscape supply (it drives under
    /// the chute, pays for a box full out of your money, and tips it on your spot). Then it comes back and parks. It finds its own way,
    /// around trees, buildings, water and banks too steep, slows for the bends, waits for anyone in its way, and backs off and tries
    /// another way when it's stuck. Paid by the trip. Getting in the truck yourself stops it until you send it again.
    /// </summary>
    public class HiredDriver : MonoBehaviour
    {
        public enum Dump { Spot, WashPlant }
        public enum Job { Haul, Fetch }
        public enum State { Parked, Waiting, ToSupply, UnderChute, BackOut, ToDump, Aligning, Backing, Tipping, Lowering, ToPark, Stuck, Broke, BackOff }
        public static readonly List<HiredDriver> All = new();
        public const float HireCost = 250f, TripPay = 40f;
        static readonly string[] Names = { "Dale", "Rita", "Gord", "Sheila", "Wade", "Lorne", "Bev", "Earl", "Darlene", "Merv", "Trudy", "Clint" };

        public DumpPickup truck;
        public string driverName = "Dale";
        public Job job = Job.Haul;
        public Dump dumpAt = Dump.Spot;
        public int fetchKind;            // the landscape supply: 0 gravel, 1 sand, 2 topsoil
        public Vector3 dumpSpot, parkSpot;
        public bool haveDump, havePark;
        /// <summary>Hauling: off it goes as soon as it's loaded (else it waits for you to send it).</summary>
        public bool goWhenFull = true;
        public State state = State.Parked;
        public int Trips { get; private set; }
        public string Status { get; private set; } = "Waiting for you to tell it where to go.";
        /// <summary>(tests) the route it's following, and how many times it had to find another way.</summary>
        public readonly List<Vector3> route = new();
        public int Replans { get; private set; }
        public float WidestSteer { get; private set; }
        /// <summary>(tests) what it's paid you out for (trips), and what it did when (the last 60 things).</summary>
        public float Paid { get; private set; }
        public readonly List<string> Trace = new();
        State traced = (State)(-1);
        void Note(string s) { Trace.Add($"{Time.time:0.0}s {s}"); if (Trace.Count > TraceMax) Trace.RemoveAt(0); }
        /// <summary>(tests) how many lines of what it did are kept.</summary>
        public static int TraceMax = 60;

        Rigidbody rb;
        float halfLen = 3f, wheelBase = 3.5f, waitT, stuckT, lastProgressT, alignDist, alignStart;
        Vector3 lastProgressAt, lineFrom, lineTo;
        int seg, alignPhase, fails;
        bool planning, wasOccupied;
        State after;
        Coroutine plan;
        int gateWas;
        bool lowerBox; // (loaded from a save with the box up: it brings it down first)

        public static HiredDriver Of(VehicleBase v) { foreach (var d in All) if (d != null && d.truck == v) return d; return null; }

        /// <summary>Hire a driver for `t` (paid for already).</summary>
        public static HiredDriver Hire(DumpPickup t)
        {
            var d = Of(t);
            if (d != null) return d;
            d = t.gameObject.AddComponent<HiredDriver>();
            d.truck = t;
            d.driverName = Names[(All.Count * 5 + Mathf.Abs(t.GetInstanceID())) % Names.Length];
            d.parkSpot = t.transform.position; d.havePark = true;
            // (in a game with friends: your game drives it, theirs show it)
            VehicleBase.NetEntered?.Invoke(t);
            return d;
        }

        public void LetGo()
        {
            if (truck != null) { truck.AutoDrive(0f, 0f, true); VehicleBase.NetExited?.Invoke(truck); }
            Destroy(this);
        }

        void OnEnable() { All.Add(this); }
        void OnDisable() { All.Remove(this); if (truck != null) truck.AutoDrive(0f, 0f, true); }

        void Start()
        {
            rb = truck.Body;
            // its length and where its axles are, from its wheels
            float zmin = float.MaxValue, zmax = float.MinValue;
            foreach (var w in truck.wheels) if (w != null) { float z = truck.transform.InverseTransformPoint(w.transform.position).z; zmin = Mathf.Min(zmin, z); zmax = Mathf.Max(zmax, z); }
            if (zmax > zmin) wheelBase = Mathf.Max(1.5f, zmax - zmin);
            var b = new Bounds(); bool any = false;
            foreach (var r in truck.GetComponentsInChildren<MeshRenderer>())
            {
                Vector3 c = truck.transform.InverseTransformPoint(r.bounds.center);
                if (!any) { b = new Bounds(c, Vector3.zero); any = true; } else b.Encapsulate(c);
            }
            halfLen = any ? Mathf.Clamp(b.extents.z + 1f, 2.2f, 7f) : 3f;
        }

        // ------------------------------------------------------------------ what it's doing

        /// <summary>Send it now (hauling: with what's in it; fetching: off to the supply).</summary>
        public void Go()
        {
            if (!Ready(out string why)) { Say(why); return; }
            fails = 0;
            if (job == Job.Fetch) { var bin = Supply(); if (bin == null) { Say("Can't find the landscape supply."); return; } supplyIn = SupplyEntry(bin, 27f); Drive(supplyIn, State.ToSupply); Say($"On the way to the landscape supply for {KindName}."); }
            else ToDump();
        }

        /// <summary>Back to where it parks.</summary>
        public void Park() { fails = 0; if (havePark) Drive(parkSpot, State.ToPark); Say("Going to park."); }

        public bool Ready(out string why)
        {
            why = null;
            if (truck == null) { why = "It has no truck."; return false; }
            if (dumpAt == Dump.Spot && !haveDump) { why = "Pick where it dumps first (on the map)."; return false; }
            if (dumpAt == Dump.WashPlant && WashRamp(out _, out _) == false) { why = "Can't find the wash plant's ramp."; return false; }
            return true;
        }

        string KindName => fetchKind == 0 ? "gravel" : fetchKind == 1 ? "sand" : "topsoil";

        void ToDump()
        {
            if (dumpAt == Dump.WashPlant && WashRamp(out Vector3 stop, out Vector3 outDir))
            {
                Drive(stop + outDir * (halfLen * 2f + 12f), State.ToDump);
                Say("Hauling the load to the wash plant.");
            }
            else { Drive(DumpApproach(), State.ToDump); Say(job == Job.Fetch ? $"Bringing the {KindName} to your spot." : "Hauling the load to your spot."); }
        }

        // (the truck's middle when its tail is over the spot: coming at it from where it is now)
        Vector3 DumpApproach()
        {
            Vector3 dir = dumpSpot - truck.transform.position; dir.y = 0f;
            dir = dir.sqrMagnitude > 1f ? dir.normalized : truck.transform.forward;
            return dumpSpot + dir * (TailDist() - 0.6f);
        }

        float TailDist() => truck.tailgatePour != null ? Mathf.Max(1f, -truck.transform.InverseTransformPoint(truck.tailgatePour.position).z) : halfLen;

        void Drive(Vector3 to, State s)
        {
            state = s; route.Clear(); seg = 0;
            if (plan != null) StopCoroutine(plan);
            planning = true;
            Vector3 from = truck.transform.position;
            plan = StartCoroutine(RoutePlanner.Plan(from, to, truck.transform, route, ok =>
            {
                planning = false;
                if (!ok) { route.Clear(); route.Add(from); route.Add(to); } // (no way found: straight there, and see)
                var sb = new System.Text.StringBuilder(ok ? "way:" : "no way found, straight there:");
                foreach (var q in route) sb.Append($" ({q.x:0}, {q.z:0})");
                Note(sb.ToString());
                lastProgressAt = truck.transform.position; lastProgressT = Time.time;
            }));
        }

        void Say(string s) { Status = s; }
        void Tell(string s) { Status = s; if (truck != null && !truck.NetRemote) GameUI.Toast($"{driverName} ({truck.displayName}): {s}"); }

        void FixedUpdate()
        {
            if (truck == null || rb == null) { Destroy(this); return; }
            if (truck.NetRemote) return; // (a friend's game drives it now)
            float dt = Time.fixedDeltaTime;
            if (truck.Occupied)
            {
                // you got in: it stops what it was doing
                if (!wasOccupied && state != State.Parked && state != State.Waiting) Say("Stopped: you're driving it. Send it again from your phone.");
                wasOccupied = true;
                if (state != State.Waiting) state = State.Parked;
                return;
            }
            wasOccupied = false;
            if (lowerBox) { truck.AutoDrive(0f, 0f, true); truck.AutoHoist(-1f, dt); if (truck.Tilt < 0.5f) lowerBox = false; return; }
            float speed = Vector3.Dot(rb.linearVelocity, truck.transform.forward);
            if (state != traced) { traced = state; Note($"{state} at {truck.transform.position:F0}, {speed:0.0} m/s, load {truck.load.volume:0.0}"); }
            switch (state)
            {
                case State.Parked:
                case State.Stuck:
                case State.Broke:
                    truck.AutoDrive(0f, 0f, true);
                    if (state == State.Parked && job == Job.Haul && goWhenFull && truck.load.volume > truck.capacity * 0.85f && Ready(out _)) { Tell("Loaded. Off to dump it."); fails = 0; ToDump(); }
                    break;
                case State.Waiting:
                    truck.AutoDrive(0f, 0f, true);
                    break;
                case State.ToSupply:
                    if (Follow(speed, dt, 0f)) { var bin = Supply(); lineFrom = supplyIn; lineTo = bin.chute.position; state = State.UnderChute; Say("Driving under the chute."); }
                    break;
                case State.UnderChute: UnderChute(speed, dt); break;
                case State.BackOut:
                    if (!swinging)
                    {
                        if (Reverse(lineTo, speed, dt, 1.2f))
                        {
                            swinging = true; swingT = Time.time; swingDist = 0f; swingLast = truck.transform.position;
                            swingTo = dumpAt == Dump.WashPlant && WashRamp(out Vector3 ws, out Vector3 wo) ? ws + wo * (halfLen * 2f + 12f) : dumpSpot;
                        }
                        break;
                    }
                    // (Dec 2026) backed out, it goes on back with the wheel over, so its nose comes round to where it's going, the way
                    // you back out of a drive into the street. Setting off forward on full lock from where it stood it swung wide
                    // off the street, came up along a garden fence and followed it into the street sign on the corner
                    {
                        Vector3 sp = truck.transform.position;
                        float off = Vector3.SignedAngle(Flat(truck.transform.forward), Flat(swingTo - sp), Vector3.up);
                        swingDist += Flat(sp - swingLast).magnitude; swingLast = sp;
                        float st = Time.time - swingT;
                        if (Mathf.Abs(off) < 50f || swingDist > 14f || st > 14f || (st > 2f && Mathf.Abs(speed) < 0.1f) || Standing(false, 1.5f))
                        {
                            Note($"backed round {swingDist:0.0} m: where it's going is {off:0}° off its nose now");
                            swinging = false; ToDump(); break;
                        }
                        if (Blocked(false, speed)) { truck.AutoDrive(0f, 0f, true); swingT += dt; break; } // (someone behind it)
                        truck.AutoDrive(Mathf.Clamp((1.2f + speed) * 0.6f + 0.25f, -0.4f, 0.9f) * -1f, -Mathf.Sign(off), false);
                    }
                    break;
                case State.ToDump:
                    if (Follow(speed, dt, 0f))
                    {
                        if (dumpAt == Dump.WashPlant && WashRamp(out Vector3 stop, out Vector3 outDir)) { lineTo = stop; lineFrom = stop + outDir * (halfLen * 2f + 12f); StartAlign(); after = State.Backing; Say("Lining up to back up the ramp."); }
                        else StartTip();
                    }
                    break;
                case State.Aligning: Align(speed, dt); break;
                case State.Backing:
                    {
                        // back up the ramp until the tail's over the hopper (the wheels come up against the stop)
                        Vector3 tail = truck.tailgatePour != null ? truck.tailgatePour.position : truck.transform.position - truck.transform.forward * halfLen;
                        Vector3 dir = (lineTo - lineFrom); dir.y = 0f; dir.Normalize();
                        float past = Vector3.Dot(tail - lineTo, dir);
                        bool stalled = Mathf.Abs(speed) < 0.15f && Time.time - lineStartT > 3f;
                        if (past > 0.4f || (stalled && past > -2.5f)) { StartTip(); break; }
                        if (stalled && (stuckT += dt) > 4f) { Note($"backing stalled {past:0.0} m short; {StuckWhy()}"); StartAlignAgain(); break; } else if (!stalled) stuckT = 0f;
                        Line(lineFrom, lineTo, false, speed, 1.1f, dt);
                        break;
                    }
                case State.Tipping:
                    {
                        truck.AutoDrive(0f, 0f, true);
                        truck.AutoHoist(1f, dt);
                        waitT += dt;
                        if ((truck.load.IsEmpty && truck.Tilt > truck.maxTilt - 1f && waitT > 2f) || waitT > 25f) { state = State.Lowering; waitT = 0f; Say("Dumped. Bringing the box down."); }
                        break;
                    }
                case State.Lowering:
                    truck.AutoDrive(0f, 0f, true);
                    truck.AutoHoist(-1f, dt);
                    if (truck.Tilt < 0.5f)
                    {
                        truck.gateSetting = gateWas;
                        Trips++;
                        bool paid = Economy.Instance == null || Economy.Instance.TrySpend(TripPay);
                        if (paid) Paid += TripPay;
                        if (!paid) { state = State.Broke; Tell($"Trip done, but you're short the ${TripPay:0} to pay me. I'll wait here."); break; }
                        if (havePark) { Drive(parkSpot, State.ToPark); Say($"Trip {Trips} done (${TripPay:0}). Going back to park."); }
                        else { state = State.Parked; Say($"Trip {Trips} done (${TripPay:0})."); }
                    }
                    break;
                case State.BackOff:
                    backT -= dt;
                    if (backT > 0f) { truck.AutoDrive(backT > 0.5f ? -0.5f : 0f, backSteer, backT <= 0.5f); break; }
                    if (backBlocks) RoutePlanner.Block(truck.transform.position + truck.transform.forward * (halfLen + 3f));
                    backBlocks = true;
                    Drive(backTo, backState);
                    break;
                case State.ToPark:
                    if (Follow(speed, dt, 0f)) { state = State.Parked; Tell(job == Job.Haul ? (goWhenFull ? "Parked. Load me up and I'll go." : "Parked. Send me when it's loaded.") : "Parked."); }
                    break;
            }
        }

        float lineStartT;

        void StartTip()
        {
            state = State.Tipping; waitT = 0f;
            gateWas = truck.gateSetting; truck.gateSetting = 0; // (the tailgate chains let right out)
            Say(dumpAt == Dump.WashPlant ? "Tipping into the hopper." : "Tipping the load.");
        }

        // ------------------------------------------------------------------ the landscape supply

        static GravelBin Supply() => FindFirstObjectByType<GravelBin>();

        // the bin is driven under along it or across it (its legs stand clear both ways; its heaps are out front), from whichever
        // side a street or a pad leads up to it. (Dec 2026: it always came in from behind, through the back gardens of the houses
        // there, and had no room among them to turn round and leave: it backed into hedges and walls until it gave up)
        static Vector3 SupplyEntry(GravelBin bin, float back)
        {
            Vector3 f = bin.transform.forward; f.y = 0f; f.Normalize();
            Vector3 r = Vector3.Cross(Vector3.up, f);
            Vector3 c = bin.chute != null ? bin.chute.position : bin.transform.position;
            c.y = bin.transform.position.y;
            Vector3 best = c - f * back; float bestCost = float.MaxValue;
            foreach (var d in new[] { f, r, -r })
            {
                // (the way in from 8 m short of the chute on out: the bin's own legs and hopper don't count against it)
                float cost = 0f;
                for (float s = 8f; s <= back + 0.1f; s += 2f) cost += RoutePlanner.CostAt(c - d * s);
                if (cost < bestCost - 0.5f) { bestCost = cost; best = c - d * back; }
            }
            return best;
        }
        Vector3 supplyIn;

        bool bought; float boughtT;
        void UnderChute(float speed, float dt)
        {
            var bin = Supply();
            if (bin == null) { state = State.Stuck; Tell("The landscape supply's gone."); return; }
            Vector3 bed = truck.bedVolume != null ? truck.bedVolume.transform.TransformPoint(truck.bedVolume.center) : truck.transform.position;
            Vector3 dir = lineTo - lineFrom; dir.y = 0f; dir.Normalize();
            float short_ = Vector3.Dot(lineTo - bed, dir);
            if (!bought)
            {
                if (short_ > 0.3f) { Line(lineFrom, lineTo + dir * 6f, true, speed, Mathf.Clamp(short_ * 0.6f, 0.6f, 3f), dt); return; }
                truck.AutoDrive(0f, 0f, true);
                if (Mathf.Abs(speed) > 0.2f) return;
                float m3 = truck.FreeSpace * 0.95f;
                if (m3 < 0.2f) { bought = true; boughtT = Time.time; return; }
                if (!bin.Buy(fetchKind, m3)) { state = State.Broke; Tell($"Can't pay for the {KindName}. Parked under the chute."); return; }
                bought = true; boughtT = Time.time;
                Say($"Loading {m3:0.#} m³ of {KindName}.");
                return;
            }
            truck.AutoDrive(0f, 0f, true);
            if (bin.Pouring || Time.time - boughtT < 3f) return;
            bought = false;
            // back out the way it came
            lineTo = lineFrom; lineFrom = bin.chute.position; lineStartT = Time.time;
            state = State.BackOut;
            Say($"Loaded with {KindName}. Backing out.");
        }

        // ------------------------------------------------------------------ the wash plant ramp

        static Transform rampStop, rampDeck;
        /// <summary>Where a truck's tail stops at the top of the wash plant's ramp, and the way out from it (down the ramp).</summary>
        public static bool WashRamp(out Vector3 stop, out Vector3 outDir)
        {
            stop = outDir = Vector3.zero;
            if (rampStop == null || rampDeck == null)
            {
                var root = GameObject.Find("WashPlant Loading Ramp");
                if (root == null) return false;
                rampStop = root.transform.Find("WheelStop"); rampDeck = root.transform.Find("Ramp");
                if (rampStop == null || rampDeck == null) return false;
            }
            outDir = rampDeck.position - rampStop.position; outDir.y = 0f; outDir.Normalize();
            stop = rampStop.position + outDir * 0.1f;
            return true;
        }

        // ------------------------------------------------------------------ turning it round (a few goes back and forth)

        void StartAlign() { state = State.Aligning; alignPhase = 0; alignStart = Time.time; alignDist = 0f; lastAlignAt = truck.transform.position; }
        void StartAlignAgain() { Replans++; if (++fails > 4) { state = State.Stuck; Tell("I can't get it up the ramp. Give me a hand?"); return; } StartAlign(); }
        Vector3 lastAlignAt;

        void Align(float speed, float dt)
        {
            Vector3 want = lineTo - lineFrom; want.y = 0f; want = -want.normalized; // (facing away from where it backs to)
            Vector3 f = truck.transform.forward; f.y = 0f; f.Normalize();
            float err = Vector3.SignedAngle(f, want, Vector3.up);
            // (and near the line: off to the side, it drives along it first)
            Vector3 p = truck.transform.position; p.y = 0f;
            Vector3 a = lineFrom; a.y = 0f;
            float side = Vector3.Dot(p - a, Vector3.Cross(Vector3.up, want));
            // (how far out along the line from the stop it is, and how far out it backs from)
            float outFrom = Vector3.Dot(p - Flat(lineTo), want), need = Flat(lineFrom - lineTo).magnitude;
            if (Mathf.Abs(err) < 12f && Mathf.Abs(side) < 1.5f && outFrom > need - 8f) { state = after; lineStartT = Time.time; stuckT = 0f; Say("Backing up to the hopper."); return; }
            alignDist += Vector3.Distance(truck.transform.position, lastAlignAt); lastAlignAt = truck.transform.position;
            if (Mathf.Abs(err) < 35f)
            {
                // near enough round: on out along the line, forward (that brings it onto the line), then back up it
                bool end = Line(lineTo, lineFrom + want * 16f, true, speed, 2.2f, dt);
                bool stall = Time.time - alignStart > 3f && Mathf.Abs(speed) < 0.1f;
                if (end || stall)
                {
                    Note($"lined up {err:0}° off, {side:0.0} m to the side, {outFrom:0} m out ({(end ? "far enough out" : "stalled")})");
                    // (backing up the line, it comes onto it on the way)
                    if (Mathf.Abs(err) < 30f && Mathf.Abs(side) < 5f) { state = after; lineStartT = Time.time; stuckT = 0f; Say("Backing up to the hopper."); return; }
                    StartAlignAgain(); alignPhase = 1; // (a go back the other way, round some more)
                }
                else if (Mathf.Abs(speed) > 0.1f) alignStart = Mathf.Max(alignStart, Time.time - 3f);
                return;
            }
            bool fwd = alignPhase % 2 == 0;
            // forward toward the line ahead of it; back with the wheel the other way
            float goal = err;
            float st = Mathf.Clamp(goal / 25f, -1f, 1f);
            truck.AutoDrive(fwd ? 0.35f : -0.35f, fwd ? st : -st, false);
            WidestSteer = Mathf.Max(WidestSteer, Mathf.Abs(st));
            float leg = Mathf.Abs(err) > 30f ? 7f : 4f;
            if (alignDist > leg || (Time.time - alignStart > 2.5f && Mathf.Abs(speed) < 0.1f) || Time.time - alignStart > 9f)
            {
                alignPhase++; alignDist = 0f; alignStart = Time.time;
                Note($"turning round: {err:0}° off, {side:0.0} m to the side, {outFrom:0} m out");
                if (alignPhase > 14) { StartAlignAgain(); }
            }
        }

        // ------------------------------------------------------------------ following the road it found

        /// <summary>Along the route; true once it's there (stopped).</summary>
        bool Follow(float speed, float dt, float _)
        {
            if (planning || route.Count < 2) { truck.AutoDrive(0f, 0f, true); return false; }
            Vector3 p = truck.transform.position;
            // how far along it is
            while (seg < route.Count - 2)
            {
                Vector3 a = route[seg], b = route[seg + 1];
                Vector3 ab = b - a; ab.y = 0f;
                float t = Vector3.Dot(Flat(p - a), ab) / Mathf.Max(0.01f, ab.sqrMagnitude);
                if (t > 1f || Flat(p - b).magnitude < 5f) seg++; else break;
            }
            Vector3 end = route[route.Count - 1];
            float left = Flat(end - p).magnitude;
            Vector3 lastA = route[route.Count - 2];
            bool passed = Vector3.Dot(Flat(p - end), Flat(end - lastA)) > 0f && seg >= route.Count - 2;
            if ((left < 1.6f || passed) && Mathf.Abs(speed) < 1.2f) { truck.AutoDrive(0f, 0f, true); return true; }
            if (left < 1.6f || passed) { truck.AutoDrive(-0.6f, 0f, false); return false; }

            float look = Mathf.Clamp(Mathf.Abs(speed) * 1.4f + 3f, 4.5f, 14f);
            Vector3 target = Ahead(p, look);
            // the bend coming up: slow for it
            Vector3 far = Ahead(p, look + 12f);
            float bend = Vector3.Angle(Flat(target - p), Flat(far - target));
            float vmax = truck.load.volume > truck.capacity * 0.3f ? 8f : 11f;
            float v = Mathf.Min(vmax, Mathf.Sqrt(2f * 1.6f * left) + 0.6f, Mathf.Lerp(vmax, 2.5f, Mathf.Clamp01(bend / 90f)));
            // uphill slower, steep downhill slower still
            float pitch = Vector3.Dot(truck.transform.forward, Vector3.up);
            if (pitch < -0.12f) v = Mathf.Min(v, 4f);
            if (Blocked(true, speed))
            {
                truck.AutoDrive(0f, 0f, true); waitT += dt; if (waitT > 1.5f) Say("Waiting for the way to clear."); lastProgressT = Time.time;
                // (a machine parked there isn't going to move: round it)
                if (waitT > 4f && blockedBy != null && !blockedBy.Occupied && !blockedBy.NetRemoteDriven && !blockedBy.AutoDriven
                    && (blockedBy.GetComponent<Rigidbody>() is not Rigidbody br || br.linearVelocity.sqrMagnitude < 0.1f))
                {
                    var bb = new Bounds(blockedBy.transform.position, Vector3.one * 2f);
                    foreach (var c in blockedBy.GetComponentsInChildren<Collider>()) if (c.enabled && !c.isTrigger) bb.Encapsulate(c.bounds);
                    RoutePlanner.Block(bb, 2.2f);
                    Note($"round the {blockedBy.displayName} parked at {blockedBy.transform.position:F0}");
                    waitT = 0f; Replans++;
                    backState = state; backTo = route.Count > 0 ? route[route.Count - 1] : parkSpot;
                    backSteer = 0f; backT = 2.0f; backBlocks = false;
                    state = State.BackOff;
                    Say("Something's parked in the way: going round it.");
                }
                return false;
            }
            waitT = 0f;
            float steer = Pursue(target, true, speed);
            float off = Vector3.Angle(Flat(truck.transform.forward), Flat(target - p));
            if (off > 45f) v = Mathf.Min(v, 2.5f); // (turning round)
            float throttle = Mathf.Clamp((v - speed) * 0.45f + 0.2f, -1f, 1f);
            if (speed > v + 1.5f) throttle = -0.7f;
            truck.AutoDrive(throttle, steer, false);
            Progress(speed, dt);
            return false;
        }

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

        bool swinging; float swingT, swingDist; Vector3 swingLast, swingTo;
        // something standing (a wall, a hedge, a post: not the ground, nor a machine or a person, which Blocked sees) within `gap` of
        // its nose or its tail
        bool Standing(bool forward, float gap)
        {
            Vector3 f = Flat(forward ? truck.transform.forward : -truck.transform.forward).normalized;
            Vector3 from = truck.transform.position + Vector3.up * 1.5f;
            int n = Physics.SphereCastNonAlloc(from, 1.1f, f, hits, Mathf.Max(0.5f, halfLen - 1f + gap), ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var c = hits[i].collider;
                if (c == null || c.transform.IsChildOf(truck.transform) || (c.attachedRigidbody != null && c.attachedRigidbody == rb)) continue;
                if (c is TerrainCollider || DigSite.IsSiteCollider(c) || hits[i].normal.y > 0.7f) continue;
                if (c.attachedRigidbody != null && !c.attachedRigidbody.isKinematic) continue; // (something loose)
                return true;
            }
            return false;
        }

        // the point `d` along the route from the nearest point to `p`
        Vector3 Ahead(Vector3 p, float d)
        {
            Vector3 a = route[seg], b = route[seg + 1];
            Vector3 ab = Flat(b - a);
            float t = Mathf.Clamp01(Vector3.Dot(Flat(p - a), ab) / Mathf.Max(0.01f, ab.sqrMagnitude));
            Vector3 q = a + (b - a) * t;
            int i = seg;
            while (true)
            {
                Vector3 nb = route[i + 1];
                float s = Flat(nb - q).magnitude;
                if (s >= d || i + 2 >= route.Count) return s >= d ? q + (nb - q) * (d / Mathf.Max(0.01f, s)) : nb;
                d -= s; q = nb; i++;
            }
        }

        // steering to bring the front (forward) or the tail (backing) onto `target`
        float Pursue(Vector3 target, bool forward, float speed)
        {
            Vector3 f = truck.transform.forward; if (!forward) f = -f;
            Vector3 to = Flat(target - truck.transform.position);
            float alpha = Vector3.SignedAngle(Flat(f), to, Vector3.up) * Mathf.Deg2Rad;
            float ld = Mathf.Max(2f, to.magnitude);
            float k = 2f * Mathf.Sin(alpha) / ld;
            float wheel = Mathf.Atan(k * wheelBase) * Mathf.Rad2Deg;
            float kmh = Mathf.Abs(speed) * 3.6f;
            float lockNow = truck.maxSteer * Mathf.Lerp(1f, 0.42f, Mathf.Clamp01(kmh / Mathf.Max(1f, truck.topSpeedKmh)));
            float st = Mathf.Clamp(wheel / Mathf.Max(5f, lockNow), -1f, 1f);
            // (where it's going is well round to the side or behind: full lock round to it, not straight on)
            if (Mathf.Abs(alpha) > 70f * Mathf.Deg2Rad) st = Mathf.Sign(alpha);
            WidestSteer = Mathf.Max(WidestSteer, Mathf.Abs(st));
            return forward ? st : -st; // (backing, the wheel turns the other way to bring the tail round)
        }

        /// <summary>Along a straight line from `a` to `b` (forward, or backing up it); true when the truck's past `b`.</summary>
        bool Line(Vector3 a, Vector3 b, bool forward, float speed, float v, float dt)
        {
            Vector3 dir = Flat(b - a).normalized;
            Vector3 refP = forward ? truck.transform.position : truck.transform.position - truck.transform.forward * (wheelBase * 0.5f);
            float along = Vector3.Dot(Flat(refP - a), dir);
            float len = Flat(b - a).magnitude;
            if (along > len) { truck.AutoDrive(0f, 0f, true); return true; }
            Vector3 target = a + dir * Mathf.Min(len + 3f, along + Mathf.Max(3.5f, wheelBase * 1.2f));
            float st = Pursue(target, forward, speed);
            float sp = forward ? speed : -speed;
            float th = Mathf.Clamp((v - sp) * 0.6f + 0.25f, -0.4f, 0.9f);
            if (!forward && Blocked(false, speed)) { truck.AutoDrive(0f, 0f, true); return false; }
            truck.AutoDrive(forward ? th : -th, st, false);
            return false;
        }

        bool Reverse(Vector3 to, float speed, float dt, float v)
        {
            // straight back to `to` (from wherever it is now)
            if (Line(lineFrom, to, false, speed, v, dt)) return true;
            if (Time.time - lineStartT > 30f) return true;
            return false;
        }

        // someone or something in the way just ahead (or behind, backing)
        static readonly RaycastHit[] hits = new RaycastHit[12];
        bool Blocked(bool forward, float speed)
        {
            Vector3 f = forward ? truck.transform.forward : -truck.transform.forward;
            Vector3 from = truck.transform.position + Vector3.up * 1.4f + f * (halfLen - 1.2f);
            float reach = Mathf.Abs(speed) * 1.6f + 3f;
            int n = Physics.SphereCastNonAlloc(from, 1.1f, f, hits, reach, ~0, QueryTriggerInteraction.Ignore);
            blockedBy = null;
            for (int i = 0; i < n; i++)
            {
                var c = hits[i].collider;
                if (c == null || c.transform.IsChildOf(truck.transform)) continue;
                if (c.attachedRigidbody != null && c.attachedRigidbody == rb) continue;
                if (c is CharacterController) return true; // (a person)
                var vb = c.GetComponentInParent<VehicleBase>();
                if (vb != null && vb != truck) { blockedBy = vb; return true; }
            }
            return false;
        }

        // not getting anywhere: back off a bit and find another way
        float backOffT; Vector3 lastStuckAt;
        void Progress(float speed, float dt)
        {
            if (Flat(truck.transform.position - lastProgressAt).magnitude > 1.5f)
            {
                lastProgressAt = truck.transform.position; lastProgressT = Time.time;
                // (well on its way again since it was last stuck: that trouble's behind it, and doesn't count against the next)
                if (fails > 0 && Flat(lastProgressAt - lastStuckAt).magnitude > 40f) fails = 0;
                return;
            }
            if (Time.time - lastProgressT < 6f) return;
            lastProgressT = Time.time; lastStuckAt = truck.transform.position;
            Replans++;
            Note($"stuck at {truck.transform.position:F0} (route point {seg + 1} of {route.Count}, {speed:0.0} m/s; {StuckWhy()})");
            if (++fails > 5) { state = State.Stuck; Tell("I'm stuck. Can you give me a hand?"); return; }
            backState = state; backTo = route.Count > 0 ? route[route.Count - 1] : parkSpot;
            // (where it's going is off to one side or behind: back with the wheel the other way, so the nose comes round to it)
            float al = route.Count >= 2 ? Vector3.SignedAngle(Flat(truck.transform.forward), Flat(Ahead(truck.transform.position, 8f) - truck.transform.position), Vector3.up) : 0f;
            backSteer = Mathf.Abs(al) > 25f ? -Mathf.Sign(al) : (Random.value < 0.5f ? -1f : 1f); backT = 2.5f;
            state = State.BackOff;
            Say("Stuck: backing off to try another way.");
        }
        State backState; Vector3 backTo; float backSteer, backT; bool backBlocks = true;
        VehicleBase blockedBy;

        // (for the trace) what's in front of it
        string StuckWhy()
        {
            Vector3 f = truck.transform.forward, p = truck.transform.position;
            string what = "nothing ahead";
            int n = Physics.SphereCastNonAlloc(p + Vector3.up * 1.2f, 1.0f, f, hits, halfLen + 3f, ~0, QueryTriggerInteraction.Ignore);
            float best = 99f;
            for (int i = 0; i < n; i++)
            {
                var c = hits[i].collider;
                if (c == null || c.transform.IsChildOf(truck.transform) || (c.attachedRigidbody != null && c.attachedRigidbody == rb)) continue;
                if (hits[i].distance < best) { best = hits[i].distance; what = $"{c.transform.root.name}/{c.name} {hits[i].distance:0.0} m ahead"; }
            }
            float g0 = RoutePlanner.GroundAt(p), g1 = RoutePlanner.GroundAt(p + Flat(f).normalized * (halfLen + 2f));
            return $"{what}; ground {g1 - g0:+0.0;-0.0} m over {halfLen + 2f:0} m, nose {Mathf.Asin(Mathf.Clamp(f.y, -1f, 1f)) * Mathf.Rad2Deg:0}°";
        }

        // ------------------------------------------------------------------ the save

        // (Dec 2026, "the drivers I hired are gone when I load my save") each driver goes in the save: its truck (where it is in the
        // save's list of machines), its name, its orders, where it dumps and parks, its trips and what it's been paid. It comes back
        // stopped where the truck is, its orders kept: hauling and told to go when it's loaded, with a load in it, it sets off again by
        // itself; else it waits to be sent. A box left up (saved while it tipped) it brings down first. Not hired again: no fee.
        const int SaveVersion = 1;

        /// <summary>Write every driver whose truck is in `machines`; how many were written.</summary>
        public static int Write(System.IO.BinaryWriter w, List<VehicleBase> machines)
        {
            var list = new List<(HiredDriver d, int i)>();
            foreach (var d in All) if (d != null && d.truck != null) { int i = machines.IndexOf(d.truck); if (i >= 0) list.Add((d, i)); }
            w.Write(SaveVersion); w.Write(list.Count);
            foreach (var (d, i) in list)
            {
                w.Write(i); w.Write(d.driverName ?? "");
                w.Write((byte)d.job); w.Write((byte)d.dumpAt); w.Write(d.fetchKind);
                w.Write(d.dumpSpot.x); w.Write(d.dumpSpot.y); w.Write(d.dumpSpot.z);
                w.Write(d.parkSpot.x); w.Write(d.parkSpot.y); w.Write(d.parkSpot.z);
                w.Write((byte)((d.haveDump ? 1 : 0) | (d.havePark ? 2 : 0) | (d.goWhenFull ? 4 : 0)));
                w.Write(d.Trips); w.Write(d.Paid);
                w.Write((byte)d.state);
                // (tipping, the tailgate's let right out: the setting it had before goes back)
                w.Write(d.state == State.Tipping || d.state == State.Lowering ? d.gateWas : -1);
            }
            return list.Count;
        }

        /// <summary>Put the saved drivers back in their trucks (`machines`: the save's machines, in its order).</summary>
        public static void Read(System.IO.BinaryReader r, List<VehicleBase> machines)
        {
            int ver = r.ReadInt32();
            if (ver > SaveVersion) return; // (from a newer game)
            int n = r.ReadInt32();
            for (int k = 0; k < n; k++)
            {
                int i = r.ReadInt32(); string name = r.ReadString();
                var job = (Job)r.ReadByte(); var dumpAt = (Dump)r.ReadByte(); int fetchKind = r.ReadInt32();
                var dump = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                var park = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                int flags = r.ReadByte();
                int trips = r.ReadInt32(); float paid = r.ReadSingle();
                var was = (State)r.ReadByte(); int gate = r.ReadInt32();
                var t = i >= 0 && i < machines.Count ? machines[i] as DumpPickup : null;
                if (t == null) continue;
                var d = Hire(t);
                if (!string.IsNullOrEmpty(name)) d.driverName = name;
                d.job = job; d.dumpAt = dumpAt; d.fetchKind = Mathf.Clamp(fetchKind, 0, 2);
                d.dumpSpot = dump; d.parkSpot = park;
                d.haveDump = (flags & 1) != 0; d.havePark = (flags & 2) != 0; d.goWhenFull = (flags & 4) != 0;
                d.Trips = trips; d.Paid = paid;
                d.state = State.Parked;
                if (gate >= 0) t.gateSetting = gate;
                d.lowerBox = t.Tilt > 0.5f;
                d.Say(was == State.Parked ? "Parked." : "Stopped where it was when the game was saved. Send it again from your phone.");
            }
        }

        /// <summary>Send every driver home at once (a save being loaded: the ones in the scene belong to the world being left).</summary>
        public static void ClearAll()
        {
            foreach (var d in new List<HiredDriver>(All))
            {
                if (d == null) continue;
                if (d.truck != null) VehicleBase.NetExited?.Invoke(d.truck);
                d.enabled = false; // (off the list now: Destroy waits for the end of the frame)
                Destroy(d);
            }
        }

        // ------------------------------------------------------------------ the phone

        /// <summary>One line for the phone's list.</summary>
        public string Line1 => $"{driverName}: {Status}";
    }
}
