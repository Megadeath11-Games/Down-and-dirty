using System.Collections;
using System.Collections.Generic;
using FPSBase.Core;
using FPSBase.Mining;
using FPSBase.Vehicles;
using UnityEngine;

namespace FPSBase.DebugTools
{
    public partial class GoldLoopSmokeTest
    {
        // (Dec 10 2026, "make the trucks and dump trucks have two seats") every road truck on sale: its passenger seat is across
        // the cab from the driver's, inside the cab; the player gets in it from the look-at menu, sits there (body in the seat,
        // seen through the glass), looks out from it, rides along when the truck moves, can't drive it, and climbs out on the
        // passenger's side. The machines have no passenger seat. Cab shots of a driver and a passenger sat side by side.
        IEnumerator TwoSeatTests()
        {
            var dealer = FindFirstObjectByType<VehicleDealer>();
            var pi = FindFirstObjectByType<PlayerInteractor>(FindObjectsInactive.Include);
            var pbody = pi != null ? pi.GetComponent<FPSBase.Player.PlayerBody>() : null;
            if (dealer == null || pi == null || pbody == null || pbody.rig == null) { Check(false, "two seats: the dealer and the player are there"); yield break; }
            // flat ground of its own, out of the way
            const float W = 160f, H = 20f;
            Vector3 org = new Vector3(-600f, 700f, 600f);
            var td = new TerrainData { heightmapResolution = 33 };
            td.size = new Vector3(W, H, W);
            var tgo = Terrain.CreateTerrainGameObject(td);
            tgo.name = "Two seats test ground"; tgo.transform.position = org;
            Physics.SyncTransforms();
            Vector3 mid = org + new Vector3(W * 0.5f, 0f, W * 0.5f);

            int trucks = 0, shots = 0, spot = 0;
            var trailersBefore = new HashSet<Trailer>(Trailer.All);
            void ClearTrailers() { foreach (var tr in new List<Trailer>(Trailer.All)) if (tr != null && !trailersBefore.Contains(tr)) Destroy(tr.gameObject); }
            var seen = new HashSet<string>();
            foreach (var l in dealer.listings)
            {
                if (l.prefab == null) continue;
                var pv = l.prefab.GetComponent<VehicleBase>();
                if (pv == null) continue;
                if (!PassengerSeat.Fits(pv))
                {
                    // a machine: one seat, no passenger
                    if (seen.Add(pv.GetType().Name))
                    {
                        var m = Instantiate(l.prefab, mid + new Vector3(-40f, 1.5f, -40f), Quaternion.identity).GetComponent<VehicleBase>();
                        yield return null;
                        Check(FindOption(m, "Ride as passenger") == null && PassengerSeat.For(m) == null, $"two seats: the {l.name} ({pv.GetType().Name}) has one seat, no passenger's");
                        Destroy(m.gameObject); yield return null;
                    }
                    continue;
                }
                trucks++;
                // (each on ground of its own: a semi comes with its lowboy)
                spot++;
                Vector3 at = mid + new Vector3(-60f + (spot % 4) * 40f, 1.5f, -60f + (spot / 4 % 4) * 40f);
                var v = Instantiate(l.prefab, at, Quaternion.Euler(0f, 30f, 0f)).GetComponent<VehicleBase>();
                var rb = v.GetComponent<Rigidbody>();
                yield return null;
                for (int i = 0; i < 60; i++) yield return new WaitForFixedUpdate();
                var t = v.transform;
                var drv = v.CabEye; var eye = PassengerSeat.EyeOf(v);
                if (drv == null || eye == null) { Check(false, $"two seats: the {l.name} has a driver's and a passenger's seat"); Destroy(v.gameObject); continue; }
                Vector3 dl = t.InverseTransformPoint(drv.position), el = t.InverseTransformPoint(eye.position);
                var lb = v.LocalBounds;
                Check(el.x > 0.25f && el.x - dl.x > 0.45f && Mathf.Abs(el.y - dl.y) < 0.01f && Mathf.Abs(el.z - dl.z) < 0.01f && el.x < lb.max.x - 0.2f,
                    $"two seats: the {l.name}'s passenger seat is across the cab from the driver's, inside the cab (driver x {dl.x:0.00}, passenger x {el.x:0.00}, side {lb.max.x:0.00})");

                // in from the look-at menu
                var opt = FindOption(v, "Ride as passenger");
                Check(opt != null && opt.enabled, $"two seats: the {l.name}'s menu has \"Ride as passenger\"");
                if (opt == null) { Destroy(v.gameObject); continue; }
                opt.run(pi);
                yield return null; yield return null;
                var seat = PassengerSeat.Mine;
                var cam = seat != null ? seat.Camera : null;
                Check(seat != null && seat.Vehicle == v && !pi.gameObject.activeSelf && !v.Occupied && GameUI.Instance != null && ReferenceEquals(GameUI.Instance.ActiveVehicle, seat),
                    $"two seats: in the {l.name}'s passenger seat (the player put away, the driver's seat still empty, the passenger's HUD up)");
                Check(cam != null && cam.isActiveAndEnabled && cam.CabView && (cam.transform.position - eye.position).sqrMagnitude < 0.0001f,
                    $"two seats: looking out from the passenger seat ({(cam != null ? Vector3.Distance(cam.transform.position, eye.position) : -1f):0.000} m off it)");
                Check(pbody.rig.seat == eye && pbody.rig.controls == null && pbody.rig.transform.IsChildOf(t) && pbody.rig.gameObject.activeInHierarchy,
                    $"two seats: the body sits in the {l.name}'s passenger seat (hands off the wheel)");
                Check(FindOption(v, "Ride as passenger") is InteractOption o2 && !o2.enabled, "two seats: a second passenger can't get in (the seat's taken)");

                // a passenger never drives: the throttle held does nothing (beside how far it rolls by itself, settling, with no one at it)
                Vector3 pa = t.position;
                for (float s = 0f; s < 1.5f; s += Time.deltaTime) yield return null;
                float drift = (t.position - pa).magnitude;
                Vector3 p0 = t.position;
                Controls.TestHeld.Clear(); Controls.TestHeld[GameAction.DriveForward] = 1f;
                for (float s = 0f; s < 1.5f; s += Time.deltaTime) yield return null;
                Controls.TestHeld.Clear();
                float went = (t.position - p0).magnitude;
                Check(went < Mathf.Max(0.3f, drift * 1.5f) && !v.Occupied && !v.Throttling, $"two seats: the passenger's throttle doesn't drive the {l.name} (moved {went:0.00} m, {drift:0.00} m with no throttle)");

                // it moves (someone else drives it): the passenger goes with it, the view from the seat too
                if (rb != null) rb.isKinematic = true;
                Vector3 moved = t.position + t.forward * 6f;
                t.position = moved; if (rb != null) rb.position = moved;
                Physics.SyncTransforms();
                yield return null; yield return null;
                Check(cam != null && (cam.transform.position - eye.position).sqrMagnitude < 0.0001f && Vector3.Distance(pbody.rig.transform.position, eye.position) < 1.6f,
                    $"two seats: riding along as the {l.name} moves (view and body with the seat)");
                // the outside view follows the truck too
                if (cam != null)
                {
                    cam.SetCabView(false); yield return null; yield return null;
                    float d = Vector3.Distance(cam.transform.position, t.position);
                    Check(!cam.CabView && d > 2f && d < 40f, $"two seats: the outside camera follows the {l.name} ({d:0.0} m from it)");
                    cam.SetCabView(true); yield return null;
                }

                // pictures: a driver (a copy of the player's body) and the passenger side by side
                if (shots < 4 && seen.Add("shot:" + v.GetType().Name + ":" + (l.name.Contains("GMT") ? "pk" : l.name.Contains("Dump") ? "dump" : "")))
                {
                    shots++;
                    var dcopy = Instantiate(pbody.rig.gameObject);
                    var drig = dcopy.GetComponent<FPSBase.Player.MannequinRig>();
                    drig.CloneFrom(pbody.rig);
                    foreach (var c in dcopy.GetComponentsInChildren<Collider>()) Destroy(c);
                    dcopy.transform.SetParent(drv.parent != null ? drv.parent : t, true);
                    drig.pose = FPSBase.Player.MannequinRig.Pose.Sit; drig.seat = drv; drig.controls = v.Controls3D;
                    yield return null; yield return null;
                    string nm = l.name.Replace(" ", "_").Replace("/", "-");
                    // from the passenger seat, looking across at the driver
                    if (cam != null)
                    {
                        cam.TestCabView(true, 8f, -50f);
                        for (int i = 0; i < 20; i++) yield return null;
                        var c = cam.GetComponent<Camera>();
                        var rt = new RenderTexture(1600, 900, 24);
                        c.targetTexture = rt;
                        yield return RenderLate(c, rt, $"Screenshots/twoseat_{nm}_passenger_view.png");
                        c.targetTexture = null; rt.Release();
                        cam.TestCabView(true, 0f, 0f);
                    }
                    // from outside, in front: both through the windscreen (the passenger's head shows when they're not looking out of it)
                    if (cam != null) cam.SetCabView(false);
                    Vector3 cabMid = (drv.position + eye.position) * 0.5f - t.up * 0.25f;
                    var sg = new GameObject("TwoSeatShotCam");
                    var sc = sg.AddComponent<Camera>(); sc.fieldOfView = 40f; sc.nearClipPlane = 0.05f;
                    Vector3 from = cabMid + t.forward * (lb.max.z - t.InverseTransformPoint(cabMid).z + 2.5f) + t.up * 0.6f + t.right * 0.4f;
                    sg.transform.SetPositionAndRotation(from, Quaternion.LookRotation(cabMid - from));
                    var rt2 = new RenderTexture(1600, 900, 24);
                    sc.targetTexture = rt2;
                    for (int i = 0; i < 20; i++) yield return null;
                    yield return RenderLate(sc, rt2, $"Screenshots/twoseat_{nm}_front.png", from, Quaternion.LookRotation(cabMid - from));
                    sc.targetTexture = null; rt2.Release(); Destroy(sg);
                    if (cam != null) cam.SetCabView(true);
                    Destroy(dcopy);
                }

                // out on the passenger's side, standing
                seat.Leave();
                yield return null; yield return null;
                Vector3 outL = t.InverseTransformPoint(pi.transform.position);
                Check(PassengerSeat.Mine == null && pi.gameObject.activeSelf && pbody.rig.seat == null && pbody.rig.transform.parent == pi.transform && outL.x > lb.max.x
                    && (GameUI.Instance == null || GameUI.Instance.ActiveVehicle == null) && cam != null && !cam.gameObject.activeSelf,
                    $"two seats: out of the {l.name} on the passenger's side ({outL.x:0.0} m right of its middle), standing, the HUD gone  [riding {PassengerSeat.Mine != null}, up {pi.gameObject.activeSelf}, seat {pbody.rig.seat}, rig on player {pbody.rig.transform.parent == pi.transform}, side {lb.max.x:0.0}, hud {GameUI.Instance?.ActiveVehicle}, cam on {cam != null && cam.gameObject.activeSelf}]");
                // and the driver's seat still works the same afterward
                v.Interact(pi); yield return null; yield return null;
                Check(v.Occupied && pbody.rig.seat == v.CabEye && v.vehicleCamera != null && v.vehicleCamera.gameObject.activeSelf && !cam.gameObject.activeSelf,
                    $"two seats: the {l.name}'s driver's seat works as before");
                v.Exit(); yield return null;
                Destroy(v.gameObject); ClearTrailers(); yield return null;
            }
            Check(trucks >= 4, $"two seats: road trucks on sale have a passenger seat ({trucks} of them)");
            Destroy(tgo);
        }
    }
}
