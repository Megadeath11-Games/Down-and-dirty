using System.Collections;
using System.Collections.Generic;
using FPSBase.Core;
using FPSBase.Mining;
using FPSBase.Net;
using FPSBase.Vehicles;
using UnityEngine;

namespace FPSBase.DebugTools
{
    /// <summary>
    /// (Dec 10 2026, "make the jet boat sync in multiplayer") Two players at a river on a made map: the host's jetboat floats where it
    /// is on both games; the friend takes it and drives it, the host sees it go, its nozzle turn and its wake; the friend ties its bow
    /// rope to the host's trailer and the host pulls the trailer out (the boat rides up and is strapped on the friend's game, and sits
    /// on the trailer on the host's); the host backs it in again and it floats off on its rope on both; the host unties it.
    /// </summary>
    public partial class NetBot
    {
        IEnumerator BoatScript()
        {
            var net = NetSession.Instance;
            var dealer = FindFirstObjectByType<VehicleDealer>();
            if (host)
            {
                var ms = FPSBase.World.MapSettings.Default; ms.seed = 4242; ms.hills = 0.7f; ms.cliffs = 0.4f; ms.mountains = 0.8f; ms.rivers = 3;
                FPSBase.World.WorldGen.Generate(ms);
                yield return Frames(10);
                net.Host();
                yield return Expect(() => NetSession.InSession && net.IsHost, 5f, "the host's game is up (on a made map with rivers)");
                Mark("hosted");
            }
            else
            {
                yield return Wait("hosted");
                net.JoinLan();
                yield return Expect(() => NetSession.InSession && !net.IsHost, 20f, "joined the host's game");
            }
            yield return Sync("in");
            yield return Expect(() => FPSBase.World.WorldGen.Generated, 30f, "the host's made map is on your game");
            yield return Expect(() => GameUI.Instance != null && !GameUI.Instance.InMainMenu, 10f, "in the world");
            var errors = new List<string>();
            void OnLog(string m, string st, LogType t) { if (t == LogType.Exception || t == LogType.Error) errors.Add(m + " " + st.Split('\n')[0]); }
            Application.logMessageReceived += OnLog;

            // the same straight stretch of river on both (the same map)
            var gb = FPSBase.World.WorldGen.Bounds;
            Vector3 at = Vector3.zero, dir = Vector3.forward; bool found = false;
            foreach (float maxAng in new[] { 15f, 30f, 60f })
                foreach (var rv in FPSBase.World.WorldGen.Rivers)
                {
                    if (rv.creek || found) continue;
                    float step = rv.path.Count > 1 ? Mathf.Max(0.5f, Vector3.Distance(rv.path[0], rv.path[1])) : 4f;
                    int k = Mathf.Max(2, Mathf.RoundToInt(25f / step));
                    for (int j = 2 * k; j < rv.path.Count - 6 * k && !found; j += k)
                    {
                        var q = rv.path[j];
                        if (q.x < gb.xMin + 120f || q.x > gb.xMax - 120f || q.z < gb.yMin + 120f || q.z > gb.yMax - 120f) continue;
                        Vector3 a = rv.path[j + k] - q, b = rv.path[j + 3 * k] - rv.path[j + k]; a.y = b.y = 0f;
                        if (Vector3.Angle(a, b) > maxAng) continue;
                        at = q; dir = a.normalized; found = true;
                    }
                }
            Check(found, "a straight stretch of river");
            if (!found) { yield return End(); yield break; }
            Vector3 across = Vector3.Cross(Vector3.up, dir);
            // both stand on the bank there (the running water's made round where you are)
            Vector3 bank = at;
            for (float o = 4f; o < 40f; o += 1f) { var q = at - across * o; if (FPSBase.World.WorldGen.WaterEdge(q.x, q.z) > 3f) { bank = q; break; } }
            Me.PlaceAt(VehicleDealer.GroundAt(bank + dir * (host ? 0f : 3f)) + Vector3.up * 0.3f, Quaternion.LookRotation(across).eulerAngles.y);
            FPSBase.World.RiverWater.EnsureRunning();
            for (int i = 0; i < 40; i++) { FPSBase.World.CountryGround.Step(at); yield return null; }
            FPSBase.World.RiverWater.Place(at);
            FPSBase.World.RiverWater.Run(40f);
            yield return Sync("at-river");

            int boatId = 0, trlId = 0; Vector3 deep = at; float wt = 0f;
            if (host)
            {
                float bestD = 0f;
                for (float o = -8f; o <= 8f; o += 0.5f)
                    if (FPSBase.World.RiverWater.DepthAt(at + across * o, out float d, out float tp) && d > bestD) { bestD = d; wt = tp; deep = at + across * o; }
                deep.y = wt;
                Check(bestD > 0.6f, $"the river's deep enough for a boat ({bestD:0.00} m)");
                dealer.DevDeliver(Listing(dealer, "Jetboat 5.7")); yield return Frames(10);
                var b0 = Newest(typeof(JetBoat)) as JetBoat;
                dealer.DevDeliver(Listing(dealer, "Jetboat Trailer")); yield return Frames(10);
                Trailer t0 = null;
                foreach (var t in Trailer.All) if (t != null && t.GetComponent<BoatTrailer>() != null && t.NetMine && t.NetId >= NetSession.SpawnIdBase) t0 = t;
                Check(b0 != null && t0 != null, "the host buys a jetboat and its trailer");
                if (b0 != null)
                {
                    b0.fuel = b0.fuelCapacity;
                    var rb = b0.Body; rb.isKinematic = true;
                    b0.transform.SetPositionAndRotation(deep + Vector3.up * 0.4f, Quaternion.LookRotation(dir)); rb.position = b0.transform.position; rb.rotation = b0.transform.rotation;
                    rb.isKinematic = false;
                    boatId = b0.NetId;
                }
                if (t0 != null)
                {
                    // parked up on the bank out of the way for now
                    var trb = t0.Body; trb.isKinematic = true;
                    Vector3 park = VehicleDealer.GroundAt(bank - across * 6f) + Vector3.up * 0.6f;
                    t0.transform.SetPositionAndRotation(park, Quaternion.LookRotation(dir)); trb.position = park; trb.rotation = t0.transform.rotation;
                    trlId = t0.NetId;
                }
                Share("ids", $"{boatId};{trlId};{V(deep)};{F(wt)}");
                for (float s = 0f; s < 6f; s += Time.deltaTime) yield return null;
                if (b0 != null) { Share("bp", V(b0.transform.position)); Check(b0.Afloat, "the boat floats on the river on the host's game"); }
            }
            else
            {
                yield return Get("ids");
                var a = (got ?? "0;0;0,0,0;0").Split(';');
                boatId = int.Parse(a[0]); trlId = int.Parse(a[1]); deep = PV(a[2]); wt = P(a[3]);
            }
            yield return Sync("placed");
            var boat = ById(boatId) as JetBoat;
            var trl = TrailerById(trlId);
            var bt = trl != null ? trl.GetComponent<BoatTrailer>() : null;
            yield return Expect(() => (boat = ById(boatId) as JetBoat) != null && (trl = TrailerById(trlId)) != null, 15f, "the jetboat and its trailer are on this game");
            if (boat == null || trl == null) { yield return End(); yield break; }
            bt = trl.GetComponent<BoatTrailer>();
            if (!host)
            {
                yield return Get("bp"); Vector3 hp = PV(got ?? "0,0,0");
                yield return Expect(() => boat.NetRemote && Vector3.Distance(boat.transform.position, hp) < 0.4f && boat.transform.up.y > 0.97f, 10f,
                    "the host's boat floats on the river on your game, where it is on theirs (run by the host)", () => $"{Vector3.Distance(boat.transform.position, hp):0.00} m off, up {boat.transform.up.y:0.000}");
            }
            yield return Sync("seen");

            // ---------------- the friend takes it and drives it about; the host watches
            Vector3 start = boat.transform.position;
            if (!host)
            {
                boat.NetTakeOver();
                Check(!boat.NetRemote, "you take the host's boat: your game runs it now");
                bool afloat = true; float vmax = 0f;
                for (float s = 0f; s < 7f; s += Time.deltaTime) { boat.TestDrive(0.8f, s < 3.5f ? 0.5f : -0.5f); if (s > 1f) afloat &= boat.Afloat; vmax = Mathf.Max(vmax, boat.SpeedKmh); yield return null; }
                Check(afloat && vmax > 15f, $"it floats and goes on your game as you drive it ({vmax:0} km/h)");
                boat.TestDrive(0f, 0f);
                for (float s = 0f; s < 5f; s += Time.deltaTime) yield return null;
                boat.TestStop();
                for (float s = 0f; s < 2f; s += Time.deltaTime) yield return null;
                Share("jp", V(boat.transform.position)); Share("jq", F(boat.transform.eulerAngles.y));
            }
            else
            {
                yield return Expect(() => boat.NetRemote, 8f, "your friend takes your boat (their game runs it now)");
                float noz = 0f, moved = 0f; int wake = 0;
                for (float s = 0f; s < 10f; s += Time.deltaTime)
                {
                    noz = Mathf.Max(noz, Mathf.Abs(boat.NozzleAngle)); moved = Mathf.Max(moved, Vector3.Distance(boat.transform.position, start));
                    wake = Mathf.Max(wake, BoatWaves.SamplesFor(boat));
                    yield return null;
                }
                Check(moved > 8f, $"you see their boat go ({moved:0} m)");
                Check(noz > 3f, $"its jet's nozzle turns as they steer ({noz:0}°)");
                Check(wake > 8, $"and it leaves its wake on your game ({wake} points of it)");
                yield return Get("jp"); Vector3 jp = PV(got ?? "0,0,0");
                yield return Get("jq"); float jq = P(got ?? "0");
                yield return Expect(() => Vector3.Distance(boat.transform.position, jp) < 0.5f && Mathf.Abs(Mathf.DeltaAngle(boat.transform.eulerAngles.y, jq)) < 4f, 8f,
                    "where they stopped it, it's the same on both games", () => $"{Vector3.Distance(boat.transform.position, jp):0.00} m, {Mathf.DeltaAngle(boat.transform.eulerAngles.y, jq):0.0}° off");
            }
            yield return Sync("driven");

            // ---------------- the host backs the trailer into the river; the friend ties the boat's rope on; the host pulls out
            Quaternion facing = Quaternion.LookRotation(across) * Quaternion.Euler(-8f, 0f, 0f);
            // (backed in far enough that the whole boat's over water deep enough to float it: not grounded on the bank)
            float backIn = 2.4f;
            for (float o = 2.4f; o > -9f; o -= 0.25f)
            {
                bool ok = true;
                for (float z = -3.6f; z <= 3.3f && ok; z += 0.3f)
                    ok = FPSBase.World.RiverWater.DepthAt(deep + across * (o + z), out float dz, out _) && dz > 0.6f;
                if (ok) { backIn = o; break; }
            }
            Vector3 inWater = deep + across * backIn; inWater.y = wt - 1.4f;
            float stand = 0.5f;
            if (host)
            {
                var trb = trl.Body; trb.isKinematic = true;
                stand = trl.transform.position.y - FPSBase.World.WorldGen.GroundY(trl.transform.position.x, trl.transform.position.z);
                trl.transform.SetPositionAndRotation(inWater, facing); trb.position = inWater; trb.rotation = facing;
            }
            yield return Seconds(3f);
            yield return Sync("backed-in");
            if (!host)
            {
                yield return Expect(() => Vector3.Distance(trl.transform.position, inWater) < 0.5f, 8f, "the host's trailer is backed into the river on your game");
                // brought up behind it
                Vector3 sf = Vector3.ProjectOnPlane(bt.boatSeat.forward, Vector3.up).normalized;
                Vector3 bp = bt.boatSeat.position - sf * 7.5f; bp.y = wt + 0.25f;
                var rb = boat.Body; rb.isKinematic = true;
                boat.transform.SetPositionAndRotation(bp, Quaternion.LookRotation(sf)); rb.position = bp; rb.rotation = boat.transform.rotation;
                rb.isKinematic = false; rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero;
                for (float s = 0f; s < 3f; s += Time.deltaTime) yield return null;
                Check(bt.StartWinch(boat), "you tie its bow rope onto the host's trailer and the winch takes it in");
            }
            else
            {
                yield return Expect(() => boat.RopeTo == bt && boat.RopeReel, 8f, "your friend ties their boat's bow rope to your trailer: tied on your game too");
                yield return Expect(() => boat.Rope != null && boat.Rope.Shown, 4f, "you see the rope");
                yield return Expect(() => Vector3.Distance(bt.RopeAnchor(boat), boat.BowEye) < 1.4f, 20f, "the winch draws their boat up to your trailer",
                    () => $"{Vector3.Distance(bt.RopeAnchor(boat), boat.BowEye):0.0} m, {boat.RopeLength:0.0} m of rope");
            }
            yield return Sync("reeled");
            if (host)
            {
                var trb = trl.Body;
                Vector3 p0 = trl.transform.position, outDir = Vector3.ProjectOnPlane(trl.transform.forward, Vector3.up).normalized;
                for (float s = 0f; s < 14f; s += Time.fixedDeltaTime)
                {
                    Vector3 q = p0 + outDir * 13f * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(s / 12f));
                    float gy = FPSBase.World.WorldGen.GroundY(q.x, q.z) + stand;
                    q.y = Mathf.Max(Mathf.Lerp(p0.y, Mathf.Max(gy, p0.y), Mathf.Clamp01(s / 4f)), gy);
                    Vector3 f2 = q + outDir * 2f, b2 = q - outDir * 2f;
                    float pitch = Mathf.Atan2(FPSBase.World.WorldGen.GroundY(f2.x, f2.z) - FPSBase.World.WorldGen.GroundY(b2.x, b2.z), 4f) * Mathf.Rad2Deg;
                    trb.MovePosition(q);
                    trb.MoveRotation(Quaternion.LookRotation(outDir) * Quaternion.Euler(-Mathf.Lerp(8f, pitch, Mathf.Clamp01(s / 4f)), 0f, 0f));
                    yield return new WaitForFixedUpdate();
                }
                Mark("pulled");
                yield return Expect(() => boat.RidingTrailer && Vector3.Distance(boat.transform.position, bt.boatSeat.position) < 0.3f, 25f,
                    "you pull your trailer out: their boat's on it in its place on your game", () => $"riding {boat.RidingTrailer}, {Vector3.Distance(boat.transform.position, bt.boatSeat.position):0.00} m off");
            }
            else
            {
                yield return Wait("pulled");
                yield return Expect(() => boat.RidingTrailer && bt.Boat == boat, 25f, "the host pulls out: the boat rides up the bunks and is strapped down on your game",
                    () => $"rope {boat.RopeLength:0.0} m, {Vector3.Distance(boat.transform.position, bt.boatSeat.position):0.00} m off its place");
            }
            yield return Sync("loaded");

            // ---------------- the host backs in again: it floats off on its rope on both games
            if (host) { var trb = trl.Body; trl.transform.SetPositionAndRotation(inWater, facing); trb.position = inWater; trb.rotation = facing; Mark("in-again"); }
            else yield return Wait("in-again");
            yield return Expect(() => !boat.RidingTrailer && boat.RopeTo == bt, 20f, host ? "backed in again, their boat floats off your trailer on its bow rope" : "the host backs in: your boat floats off on its bow rope",
                () => $"riding {boat.RidingTrailer}, rope {(boat.RopeTo != null ? boat.RopeLength.ToString("0.0") : "none")}");
            yield return Sync("floated");
            // ---------------- the host unties it (takes the boat)
            if (host)
            {
                bt.Untie(boat);
                Check(!boat.NetRemote && boat.RopeTo == null, "you untie it from your trailer: it's free, and your game runs it");
                for (float s = 0f; s < 4f; s += Time.deltaTime) yield return null;
                Check(boat.Afloat, "it floats on your game");
            }
            else yield return Expect(() => boat.NetRemote && boat.RopeTo == null, 8f, "the host unties it: untied on your game too (theirs runs it now)");
            yield return Sync("untied");
            Application.logMessageReceived -= OnLog;
            Check(errors.Count == 0, $"no errors ({errors.Count}{(errors.Count > 0 ? ": " + errors[0] : "")})");
            yield return End();
        }
    }
}
