using System.Collections.Generic;
using FPSBase.Core;
using UnityEngine;

namespace FPSBase.Vehicles
{
    /// <summary>
    /// (Dec 10 2026, "make the trucks and dump trucks have two seats") The right-hand seat of a road truck (the pickups, the dump
    /// trucks, the mixer, water and line trucks, the semis). A player rides in it: sat there (seen through the glass like the
    /// driver), looking about from the seat or from the camera following the truck, and gets out again with E. A passenger never
    /// drives: the driver's game runs the truck, the passenger's only shows it going.
    /// The seat is the driver's eye mirrored across the cab (no model needs a marker for it; a "PassengerView" marker a builder
    /// puts in wins). Made on the truck the first time anyone looks for it.
    /// </summary>
    public class PassengerSeat : MonoBehaviour, IHudProvider
    {
        /// <summary>Road trucks have a passenger seat (not the machines: one seat in their cabs).</summary>
        public static bool Fits(VehicleBase v) => v != null && (v is DumpPickup || v is SemiTruck);

        static PassengerSeat mine;
        /// <summary>The seat the player on this game is riding in (null: not riding).</summary>
        public static PassengerSeat Mine => mine != null && mine.rider != null ? mine : null;

        /// <summary>(set by the network session) the name of the other player riding in this truck's passenger seat, or null.</summary>
        public static System.Func<VehicleBase, string> NetRider;

        VehicleBase vehicle;
        Transform eye;
        VehicleCamera cam;
        PlayerInteractor rider;
        int enteredFrame;

        public VehicleBase Vehicle => vehicle;
        /// <summary>The player on this game sitting in it (null: no one from this game).</summary>
        public PlayerInteractor Rider => rider;
        /// <summary>The passenger's camera (made the first time someone gets in).</summary>
        public VehicleCamera Camera => cam;

        /// <summary>This truck's passenger seat (null for a machine without one).</summary>
        public static PassengerSeat For(VehicleBase v)
        {
            if (!Fits(v)) return null;
            var s = v.GetComponent<PassengerSeat>();
            if (s == null) s = v.gameObject.AddComponent<PassengerSeat>();
            s.vehicle = v;
            return s;
        }

        /// <summary>The passenger's eye point in this truck's cab (null: it has no passenger seat).</summary>
        public static Transform EyeOf(VehicleBase v) { var s = For(v); return s != null ? s.Eye : null; }

        /// <summary>The passenger's eye point: the driver's mirrored across the truck.</summary>
        public Transform Eye
        {
            get
            {
                if (eye != null) return eye;
                foreach (var t in vehicle.GetComponentsInChildren<Transform>(true)) if (t.name == "PassengerView") return eye = t;
                var d = vehicle.CabEye;
                if (d == null) return null;
                var root = vehicle.transform;
                Vector3 p = root.InverseTransformPoint(d.position);
                // (the trucks are built round their middle: x = 0 down the centre. A driver sat in the middle has the passenger beside him)
                float x = Mathf.Abs(p.x) > 0.2f ? -p.x : p.x + 0.75f;
                eye = new GameObject("PassengerView").transform;
                eye.SetParent(d.parent != null ? d.parent : root, false);
                eye.SetPositionAndRotation(root.TransformPoint(new Vector3(x, p.y, p.z)), d.rotation);
                return eye;
            }
        }

        /// <summary>The look-at menu's "Ride as passenger" (after "Get in").</summary>
        public static void AddOption(VehicleBase v, List<InteractOption> list)
        {
            if (!Fits(v)) return;
            string other = NetRider?.Invoke(v);
            list.Add(new InteractOption
            {
                label = v.NetRemoteDriven ? $"Ride as passenger   ({v.NetDriverName} drives)" : "Ride as passenger",
                enabled = other == null && Mine == null,
                note = other != null ? $"{other} is riding in it" : "you're riding already",
                run = p => { var s = For(v); if (s != null) s.Ride(p); },
            });
        }

        /// <summary>Get in the passenger seat (the player on this game).</summary>
        public bool Ride(PlayerInteractor p)
        {
            if (p == null || vehicle == null || Mine != null || rider != null) return false;
            string other = NetRider?.Invoke(vehicle);
            if (other != null) { GameUI.Toast($"{other} is riding in the {vehicle.displayName}"); return false; }
            var seat = Eye;
            if (seat == null) return false;
            var det = p.GetComponent<FPSBase.Player.MetalDetector>();
            if (det != null && det.Out) det.SetOut(false);
            rider = p; mine = this; enteredFrame = Time.frameCount;
            MakeCamera();
            // the body climbs in: sat in the right-hand seat, seen through the glass, hands in its lap (not on the wheel)
            var body = p.GetComponent<FPSBase.Player.PlayerBody>();
            if (body != null)
            {
                var c = cam;
                body.SitIn(seat, () => c != null && c.isActiveAndEnabled && c.CabView);
                if (body.rig != null) body.rig.controls = null;
            }
            p.SetActive(false);
            if (cam != null) { cam.gameObject.SetActive(true); cam.SetCabView(true); }
            if (GameUI.Instance != null) GameUI.Instance.ActiveVehicle = this;
            return true;
        }

        /// <summary>Climb out of the passenger seat (on the passenger's side of the truck).</summary>
        public void Leave()
        {
            if (rider == null) return;
            var p = rider;
            rider = null;
            if (mine == this) mine = null;
            if (cam != null) cam.gameObject.SetActive(false);
            if (GameUI.Instance != null && ReferenceEquals(GameUI.Instance.ActiveVehicle, this)) GameUI.Instance.ActiveVehicle = null;
            if (p == null) return;
            Vector3 at;
            float yaw = 0f;
            if (vehicle != null)
            {
                var t = vehicle.transform;
                var lb = vehicle.LocalBounds;
                // out of the right-hand door: beside the truck, level with the seat
                float z = eye != null ? t.InverseTransformPoint(eye.position).z : lb.center.z;
                at = t.TransformPoint(new Vector3(lb.max.x + 0.9f, 0f, z));
                if (Physics.Raycast(at + Vector3.up * 4f, Vector3.down, out RaycastHit hit, 12f, ~0, QueryTriggerInteraction.Ignore)) at = hit.point + Vector3.up * 0.05f;
                yaw = t.eulerAngles.y;
            }
            else at = p.transform.position;
            p.SetActive(true);
            p.PlaceAt(at, yaw);
            var body = p.GetComponent<FPSBase.Player.PlayerBody>();
            if (body != null) body.StandUp();
        }

        /// <summary>A copy of the driver's camera, its seat the passenger's (the chase view follows the truck the same).</summary>
        void MakeCamera()
        {
            if (cam != null) return;
            var src = vehicle.vehicleCamera;
            if (src != null)
            {
                bool was = src.gameObject.activeSelf;
                if (was) src.gameObject.SetActive(false); // (the copy starts off)
                var go = Instantiate(src.gameObject, src.transform.parent, false);
                if (was) src.gameObject.SetActive(true);
                go.name = "PassengerCamera";
                cam = go.GetComponent<VehicleCamera>();
            }
            else
            {
                var go = new GameObject("PassengerCamera");
                go.SetActive(false);
                go.transform.SetParent(vehicle.transform, false);
                var c = go.AddComponent<UnityEngine.Camera>();
                c.nearClipPlane = 0.05f; c.farClipPlane = 2000f; c.fieldOfView = 65f;
                go.AddComponent<AudioListener>();
                cam = go.AddComponent<VehicleCamera>();
                cam.target = vehicle.transform; cam.distance = 9f; cam.height = 3f;
            }
            cam.seat = Eye;
            cam.AllowMouse = true;
        }

        void Update()
        {
            if (rider == null) return;
            if (vehicle == null || !vehicle.isActiveAndEnabled) { Leave(); return; }
            bool blocked = GameUI.Instance != null && GameUI.Instance.BlocksGameplay;
            if (!blocked && Controls.Pressed(GameAction.Interact) && Time.frameCount > enteredFrame) Leave();
        }

        // ---- the HUD while riding

        public string HudTitle => vehicle != null ? $"{vehicle.displayName}  —  passenger" : "Passenger";
        public string HudBody => vehicle == null ? "" : vehicle.NetRemoteDriven ? $"{vehicle.NetDriverName} is driving" : vehicle.Occupied ? "" : "No one's driving";
        public string HudControls => $"{Controls.N(GameAction.Interact)}  get out     {Controls.N(GameAction.CabView)}  seat / outside view     mouse  look around";
        public float HudBar => -1f;
        public string HudBarLabel => "";
    }
}
