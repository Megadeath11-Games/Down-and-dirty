using System.Collections;
using System.Collections.Generic;
using System.IO;
using FPSBase.Core;
using FPSBase.Mining;
using FPSBase.Net;
using FPSBase.Vehicles;
using UnityEngine;

namespace FPSBase.DebugTools
{
    /// <summary>
    /// (Dec 10 2026, "make the trucks and dump trucks have two seats") Two players and the host's pickup (NETBOT_SCRIPT=seats): the
    /// host gets in and drives; the friend rides as passenger. Each sees the other in the cab (the driver at the wheel, the passenger
    /// in the right-hand seat), the friend rides along as the host drives off, gets out and in again; the host gets out with the friend
    /// still sat there, and the friend's still riding; a dump truck the same. Cab pictures from both seats.
    /// </summary>
    public partial class NetBot
    {
        IEnumerator SeatsScript()
        {
            var net = NetSession.Instance;
            var dealer = FindFirstObjectByType<VehicleDealer>();
            var site = DigSite.Instance;
            var ui = GameUI.Instance;
            if (host)
            {
                net.Host();
                yield return Expect(() => NetSession.InSession && net.IsHost, 5f, "the host's game is up");
                Mark("hosted");
            }
            else
            {
                yield return Wait("hosted");
                net.JoinLan();
                yield return Expect(() => NetSession.InSession && !net.IsHost, 20f, "joined the host's game");
            }
            yield return Sync("in");
            yield return Expect(() => ui != null && !ui.InMainMenu, 10f, "in the world");
            var errors = new List<string>();
            void OnLog(string m, string st, LogType t) { if (t == LogType.Exception || t == LogType.Error) errors.Add(m + " " + st.Split('\n')[0]); }
            Application.logMessageReceived += OnLog;
            var pi = Me;
            var myBody = pi.GetComponent<FPSBase.Player.PlayerBody>();

            // the other player's body (not ours) sat at `eye`
            bool OtherSitsAt(Transform eye)
            {
                if (eye == null) return false;
                foreach (var r in FindObjectsByType<FPSBase.Player.MannequinRig>(FindObjectsSortMode.None))
                    if (r != null && (myBody == null || r != myBody.rig) && r.seat == eye && r.pose == FPSBase.Player.MannequinRig.Pose.Sit && r.gameObject.activeInHierarchy
                        && Vector3.Distance(r.transform.position, eye.position) < 1.6f) return true;
                return false;
            }

            int round = 0;
            foreach (var what in new[] { "GMT400", "Dump Truck 10 t" })
            {
                round++;
                Vector3 st = new Vector3(30f + round * 12f, 0f, -125f); st.y = site.SurfaceY(st) + 0.8f;
                if (host)
                {
                    int li = Listing(dealer, what);
                    if (li < 0) { Fail($"{what} is on sale"); Share("v" + round, "0"); }
                    else
                    {
                        dealer.DevDeliver(li); yield return Frames(30);
                        var v0 = Newest(typeof(DumpPickup));
                        var rb = v0.GetComponent<Rigidbody>();
                        rb.isKinematic = true; v0.transform.SetPositionAndRotation(st, Quaternion.identity); rb.position = st; rb.rotation = Quaternion.identity; rb.isKinematic = false;
                        v0.fuel = v0.fuelCapacity;
                        Physics.SyncTransforms();
                        Share("v" + round, v0.NetId.ToString());
                    }
                }
                yield return Seconds(4f);
                yield return Sync("placed" + round);
                int id;
                if (host) { var nv = Newest(typeof(DumpPickup)); id = nv != null ? nv.NetId : 0; } else { yield return Get("v" + round); id = int.Parse(got ?? "0"); }
                VehicleBase v = null;
                yield return Expect(() => (v = ById(id)) != null, 20f, $"the {what} is on this game");
                if (v == null) { yield return End(); yield break; }
                Transform drv = v.CabEye, pas = PassengerSeat.EyeOf(v);
                Check(drv != null && pas != null, $"the {what} has a driver's and a passenger's seat");

                // ---- the host drives, the friend rides
                if (host) { v.Interact(pi); Check(v.Occupied, $"the host gets in the {what} to drive"); }
                yield return Sync("driving" + round);
                if (!host)
                {
                    yield return Expect(() => v.NetRemoteDriven, 10f, $"the friend sees the host in the {what}'s driver's seat");
                    var opts = new List<InteractOption>(); v.GetOptions(opts);
                    InteractOption ride = null, drive = null;
                    foreach (var o in opts) { if (o.label.Contains("Ride as passenger")) ride = o; if (o == opts[0]) drive = o; }
                    Check(drive != null && !drive.enabled, $"the {what}'s driver's seat is taken (\"{drive?.label}\")");
                    Check(ride != null && ride.enabled, $"the friend can ride as passenger (\"{ride?.label}\")");
                    ride?.run(pi);
                    yield return Frames(3);
                    Check(PassengerSeat.Mine != null && PassengerSeat.Mine.Vehicle == v && !v.Occupied && v.NetRemote, "the friend sits in the passenger seat (the host's game still runs the truck)");
                }
                yield return Sync("riding" + round);
                if (host) yield return Expect(() => OtherSitsAt(pas), 10f, $"the host sees the friend sat in the {what}'s passenger seat");
                else
                {
                    yield return Expect(() => OtherSitsAt(drv), 10f, $"the friend sees the host sat in the {what}'s driver's seat");
                    Check(myBody != null && myBody.rig.seat == pas, "the friend's own body is sat in the passenger seat");
                }
                // nobody else can squeeze in: on the host's game the seat shows taken
                if (host)
                {
                    var opts = new List<InteractOption>(); v.GetOptions(opts);
                    bool taken = false; foreach (var o in opts) if (o.label.Contains("Ride as passenger") && !o.enabled) taken = true;
                    Check(taken, "the host's menu shows the passenger seat taken");
                }
                yield return Shots(v, $"r{round}_sat");
                yield return Sync("shot" + round);

                // ---- the host drives off; the friend rides along
                Vector3 before = v.transform.position;
                if (host)
                {
                    Controls.TestHeld.Clear(); Controls.TestHeld[GameAction.DriveForward] = 1f;
                    yield return Seconds(4f);
                    Controls.TestHeld.Clear(); Controls.TestHeld[GameAction.DriveBack] = 1f;
                    yield return Seconds(1.5f);
                    Controls.TestHeld.Clear();
                    yield return Seconds(2.5f);
                    Share("at" + round, V(v.transform.position));
                    Check(Vector3.Distance(before, v.transform.position) > 4f, $"the host drives the {what} off ({Vector3.Distance(before, v.transform.position):0.0} m)");
                }
                else
                {
                    yield return Get("at" + round);
                    Vector3 hp = PV(got ?? "0,0,0");
                    var cam = PassengerSeat.Mine != null ? PassengerSeat.Mine.Camera : null;
                    yield return Expect(() => Vector3.Distance(v.transform.position, hp) < 1f, 10f, $"the friend rides along: the {what} is where the host drove it",
                        () => $"{Vector3.Distance(v.transform.position, hp):0.00} m off");
                    Check(cam != null && cam.isActiveAndEnabled && Vector3.Distance(cam.transform.position, pas.position) < 0.05f && Vector3.Distance(myBody.rig.transform.position, pas.position) < 1.6f,
                        "the friend's view and body went with the seat");
                    Check(OtherSitsAt(drv), "the host's still shown at the wheel");
                }
                yield return Sync("drove" + round);

                // ---- the friend gets out, then back in
                if (!host)
                {
                    PassengerSeat.Mine?.Leave();
                    yield return Frames(3);
                    string occ = ""; foreach (var o in VehicleBase.All) if (o != null && o.Occupied) occ += o.displayName + " ";
                    Check(PassengerSeat.Mine == null && pi.gameObject.activeSelf && v.transform.InverseTransformPoint(pi.transform.position).x > 0.8f, $"the friend gets out on the passenger's side  [in here: '{occ}']");
                }
                yield return Sync("out" + round);
                if (host)
                {
                    // (strictly: no one's body has that seat, wherever it's drawn)
                    yield return Expect(() => !WhoSits(pas).Contains("at eye True"), 10f, "the host sees the friend get out (the seat's empty)", () => WhoSits(pas));
                    Info("after getting out: " + WhoSits(pas));
                }
                yield return Sync("seen" + round); // (the friend waits for the host to look before getting back in)
                if (!host)
                {
                    var s = PassengerSeat.For(v);
                    Check(s != null && s.Ride(pi), "the friend gets back in the passenger seat");
                }
                yield return Sync("in2" + round);
                if (host) yield return Expect(() => OtherSitsAt(pas), 10f, "the host sees the friend sat in the passenger seat again");

                // ---- the host gets out with the friend sat there
                if (host) { v.Exit(); Check(!v.Occupied && pi.gameObject.activeSelf, "the host gets out"); }
                yield return Sync("hostout" + round);
                if (!host)
                {
                    yield return Expect(() => !v.NetRemoteDriven && !OtherSitsAt(drv), 10f, "the friend sees the driver's seat empty");
                    Check(PassengerSeat.Mine != null && PassengerSeat.Mine.Vehicle == v && myBody.rig.seat == pas, "the friend's still riding (nothing broke)");
                }
                else yield return Expect(() => OtherSitsAt(pas), 5f, "the friend's still in the passenger seat on the host's game");
                yield return Shots(v, $"r{round}_hostout");
                yield return Sync("shot2" + round);
                // the host can get back in and drive with the friend there
                if (host) { v.Interact(pi); Check(v.Occupied, "the host gets back in to drive"); }
                yield return Sync("back" + round);
                if (!host) yield return Expect(() => v.NetRemoteDriven && OtherSitsAt(drv), 10f, "the friend sees the host back at the wheel");
                if (!host) { PassengerSeat.Mine?.Leave(); yield return Frames(3); }
                if (host) { yield return Seconds(1f); v.Exit(); }
                yield return Sync("end" + round);
            }

            Application.logMessageReceived -= OnLog;
            Check(errors.Count == 0, $"no errors ({errors.Count}{(errors.Count > 0 ? ": " + errors[0] : "")})");
            yield return End();
        }

        string WhoSits(Transform eye)
        {
            var sb = new System.Text.StringBuilder();
            var mb = Me != null ? Me.GetComponent<FPSBase.Player.PlayerBody>() : null;
            foreach (var r in FindObjectsByType<FPSBase.Player.MannequinRig>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (r != null && r.pose == FPSBase.Player.MannequinRig.Pose.Sit)
                    sb.Append($"{r.transform.root.name}/{r.name} mine {(mb != null && r == mb.rig)} seat {(r.seat != null ? r.seat.name : "-")} at eye {(r.seat == eye)} {Vector3.Distance(r.transform.position, eye.position):0.0} m; ");
            if (NetSession.Instance != null) sb.Append(" | " + NetSession.Instance.AvatarsInfo());
            return sb.ToString();
        }

        /// <summary>A picture from where this player sits (the driver looks across at the passenger, the passenger at the driver).</summary>
        IEnumerator Shots(VehicleBase v, string tag)
        {
            VehicleCamera vc = PassengerSeat.Mine != null ? PassengerSeat.Mine.Camera : v.Occupied ? v.vehicleCamera : null;
            if (vc == null) yield break;
            bool passenger = PassengerSeat.Mine != null;
            vc.TestCabView(true, 8f, passenger ? -50f : 50f);
            yield return Frames(20);
            var cam = vc.GetComponent<Camera>();
            if (cam == null) yield break;
            var rt = new RenderTexture(1280, 720, 24);
            cam.targetTexture = rt;
            yield return new WaitForEndOfFrame();
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply();
            RenderTexture.active = null; cam.targetTexture = null; rt.Release();
            try { File.WriteAllBytes(Path.Combine(dir, $"seats_{role}_{tag}.png"), tex.EncodeToPNG()); } catch { }
            vc.TestCabView(true, 0f, 0f);
        }
    }
}
