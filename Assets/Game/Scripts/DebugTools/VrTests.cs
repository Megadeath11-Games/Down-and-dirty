using System.Collections;
using System.Text;
using FPSBase.Core;
using FPSBase.Mining;
using FPSBase.Player;
using FPSBase.Vehicles;
using FPSBase.VR;
using UnityEngine;

namespace FPSBase.DebugTools
{
    /// <summary>
    /// (Dec 2026) The VR parts, checked with no headset: run the built game with -vrfake (the headset stood in for: the head
    /// 1.65 m up, the controllers as the test holds them) and SMOKE_ONLY=vr. The view on foot and in a cab, walking and
    /// turning with the sticks and the room, the controllers as a gamepad, taking hold of an excavator's joysticks and levers
    /// and a truck's wheel, and the menus drawn into the floating panel and clicked by pointing.
    /// </summary>
    public static class VrTests
    {
        static GameObject Spawn(string name, Vector3 at, float yaw)
        {
            var dealer = Object.FindFirstObjectByType<VehicleDealer>();
            if (dealer == null) return null;
            foreach (var l in dealer.listings)
                if (!l.hidden && l.prefab != null && l.name == name)
                {
                    var go = Object.Instantiate(l.prefab, VehicleDealer.GroundAt(at) + Vector3.up * 0.4f, Quaternion.Euler(0f, yaw, 0f));
                    var rb = go.GetComponent<Rigidbody>(); if (rb != null) rb.isKinematic = true;
                    var v = go.GetComponent<VehicleBase>(); if (v != null) v.fuel = v.fuelCapacity;
                    return go;
                }
            return null;
        }

        static IEnumerator Frames(int n) { for (int i = 0; i < n; i++) yield return null; }

        public static IEnumerator Run(StringBuilder log, System.Action<bool, string> Check)
        {
            if (!Vr.Fake) { Check(false, "the VR checks run with -vrfake on the command line"); yield break; }
            if (!World.WorldGen.Generated)
            {
                var ms = World.MapSettings.Default; ms.seed = 12345; ms.size = 1;
                World.WorldGen.Generate(ms);
            }
            yield return Frames(60);
            var rig = VrRig.Inst;
            var look = Object.FindFirstObjectByType<PlayerLook>();
            var pi = Object.FindFirstObjectByType<PlayerInteractor>();
            if (rig == null || look == null || pi == null) { Check(false, $"a VR rig ({rig != null}), a player ({look != null})"); yield break; }
            VrPad.TestHands = true; VrPad.TestLeft = default; VrPad.TestRight = default;
            VrPad.TestLeft.rot = VrPad.TestRight.rot = VrPad.TestLeft.aimRot = VrPad.TestRight.aimRot = Quaternion.identity;
            VrRig.FakeHeadPos = new Vector3(0f, 1.65f, 0f); VrRig.FakeHeadRot = Quaternion.identity;
            yield return Frames(5);

            // ---- on foot
            var pcam = look.GetComponentInChildren<Camera>(true);
            Check(Camera.main == rig.Cam && rig.Where == VrRig.Mode.Foot && pcam != null && !pcam.enabled,
                $"on foot: the headset's camera draws (main camera {(Camera.main != null ? Camera.main.name : "none")}), standing in for the player's (switched off: {pcam != null && !pcam.enabled}); mode {rig.Where}");
            Vector3 hp = rig.Head.position, fp = look.transform.position;
            Check(new Vector2(hp.x - fp.x, hp.z - fp.z).magnitude < 0.05f && Mathf.Abs(hp.y - fp.y - 1.65f) < 0.05f,
                $"on foot: the head is over the player's feet at your own height ({new Vector2(hp.x - fp.x, hp.z - fp.z).magnitude:0.000} m off, {hp.y - fp.y:0.00} m up)");
            VrRig.FakeHeadRot = Quaternion.Euler(0f, 60f, 0f);
            yield return Frames(3);
            Check(Mathf.Abs(Mathf.DeltaAngle(look.transform.eulerAngles.y, rig.Head.eulerAngles.y)) < 1f,
                $"turning your head turns the player the same way (player {look.transform.eulerAngles.y:0}°, head {rig.Head.eulerAngles.y:0}°)");

            // walking with the left stick goes the way you look
            Vector3 p0 = look.transform.position, hf = rig.Head.forward; hf.y = 0f; hf.Normalize();
            VrPad.TestLeft.stick = new Vector2(0f, 1f);
            yield return Frames(60);
            VrPad.TestLeft.stick = Vector2.zero;
            yield return Frames(10);
            Vector3 moved = look.transform.position - p0; moved.y = 0f;
            Check(moved.magnitude > 1f && Vector3.Angle(moved, hf) < 25f, $"the left stick walks the way you look ({moved.magnitude:0.0} m, {Vector3.Angle(moved, hf):0}° off your look)");

            // a flick of the right stick turns a step
            float y0 = rig.transform.eulerAngles.y;
            VrPad.TestRight.stick = new Vector2(1f, 0f); yield return Frames(3);
            VrPad.TestRight.stick = Vector2.zero; yield return Frames(3);
            float turned = Mathf.DeltaAngle(y0, rig.transform.eulerAngles.y);
            Check(Mathf.Abs(turned - VrRig.SnapTurn) < 1f, $"a flick of the right stick turns you {VrRig.SnapTurn:0}° ({turned:0.0}°), once");

            // walking about the room walks the player
            p0 = look.transform.position;
            VrRig.FakeHeadPos = new Vector3(0.3f, 1.65f, 0f);
            yield return Frames(3);
            float walked = new Vector2(look.transform.position.x - p0.x, look.transform.position.z - p0.z).magnitude;
            hp = rig.Head.position; fp = look.transform.position;
            Check(walked > 0.2f && new Vector2(hp.x - fp.x, hp.z - fp.z).magnitude < 0.05f, $"stepping 30 cm in your room steps the player ({walked:0.00} m) and the head stays over it");
            VrRig.FakeHeadPos = new Vector3(0f, 1.65f, 0f); VrRig.FakeHeadRot = Quaternion.identity;
            yield return Frames(3);

            // the controllers as a gamepad
            Check(Controls.PadName(GameAction.Map) == "Hold Menu" && Controls.PadName(GameAction.Recover) == "L-stick held + down" && Controls.PadName(GameAction.Interact) == "X",
                $"the hints name the Quest's buttons (map: {Controls.PadName(GameAction.Map)}, flip: {Controls.PadName(GameAction.Recover)}, use: {Controls.PadName(GameAction.Interact)})");
            VrPad.TestLeft.stickClick = true; VrPad.TestLeft.stick = new Vector2(0f, -1f);
            yield return Frames(3);
            bool dDown = VrPad.Device != null && VrPad.Device.dpad.down.isPressed, ls0 = VrPad.Device != null && VrPad.Device.leftStick.ReadValue().sqrMagnitude < 0.01f;
            VrPad.TestLeft.stickClick = false; VrPad.TestLeft.stick = Vector2.zero;
            VrPad.TestLeft.trigger = 1f; VrPad.TestRight.primary = true;
            yield return Frames(3);
            bool sprint = Controls.Held(GameAction.Sprint), jump = Controls.Held(GameAction.Jump);
            VrPad.TestLeft.trigger = 0f; VrPad.TestRight.primary = false;
            yield return Frames(3);
            Check(dDown && ls0 && sprint && jump, $"left stick held down and pushed is the D-pad (down: {dDown}, the stick itself still: {ls0}); on foot the left trigger sprints ({sprint}); A jumps ({jump})");

            // ---- the menus on the panel
            var probe = new GameObject("VR GUI probe").AddComponent<VrGuiProbe>();
            yield return Frames(5);
            var pic = VrPanel.Picture;
            bool upright = false, drawn = false;
            if (pic != null)
            {
                var tex = new Texture2D(pic.width, pic.height, TextureFormat.RGBA32, false);
                var was = RenderTexture.active; RenderTexture.active = pic;
                tex.ReadPixels(new Rect(0, 0, pic.width, pic.height), 0, 0); tex.Apply();
                RenderTexture.active = was;
                Color top = tex.GetPixel(60, pic.height - 60), bottom = tex.GetPixel(60, 60);
                upright = top.r > 0.8f && top.g < 0.3f && top.a > 0.8f;
                int seen = 0; for (int y = 0; y < pic.height; y += 8) for (int x = 0; x < pic.width; x += 8) if (tex.GetPixel(x, y).a > 0.1f) seen++;
                drawn = seen > 50;
                log.AppendLine($"INFO  menus' picture {pic.width}x{pic.height}: top left {top}, bottom left {bottom}; {seen} of {(pic.width / 8) * (pic.height / 8)} sampled pixels drawn on");
                Object.Destroy(tex);
            }
            Check(pic != null && drawn && upright, $"the menus are drawn into the VR panel's picture, the right way up (picture: {pic != null}, drawn on: {drawn}, upright: {upright})");

            GameUI.Instance.OpenPanel("VR test", () => GUILayout.Label("A menu for the VR test"), 400f);
            yield return Frames(5);
            var panel = VrPanel.Inst;
            Check(panel != null && panel.MenuMode, "a menu up puts the panel in front of you to point at");
            // point the right hand at the probe's button and pull the trigger
            Rect br = VrGuiProbe.ButtonRect;
            var px = new Vector2(br.center.x, Screen.height - br.center.y);
            var pr = (RectTransform)panel.transform.Find("VR Panel");
            if (pr == null) foreach (var c in rig.GetComponentsInChildren<Canvas>(true)) if (c.name == "VR Panel") pr = (RectTransform)c.transform;
            if (pr != null)
            {
                var target = pr.TransformPoint(new Vector3((px.x / Screen.width - 0.5f) * pr.sizeDelta.x, (px.y / Screen.height - 0.5f) * pr.sizeDelta.y, 0f));
                Vector3 handAt = rig.transform.InverseTransformPoint(rig.Head.position + rig.Head.right * 0.2f - rig.Head.up * 0.3f);
                VrPad.TestRight.aimPos = handAt;
                VrPad.TestRight.aimRot = Quaternion.Inverse(rig.transform.rotation) * Quaternion.LookRotation(target - rig.transform.TransformPoint(handAt));
                yield return Frames(3);
                var at = VrPanel.PointerPx;
                Check(at.HasValue && (at.Value - px).magnitude < 4f, $"pointing at the panel puts the menus' pointer there (at {(at.HasValue ? at.Value.ToString("0") : "none")}, aimed at {px:0})");
                int c0 = probe.clicks, s0 = WindowMouse.Sent;
                VrPad.TestRight.trigger = 1f; yield return Frames(4);
                VrPad.TestRight.trigger = 0f; yield return Frames(6);
                Check(WindowMouse.Sent - s0 == 2 && probe.clicks == c0 + 1, $"the trigger clicks a menu button where it points ({probe.clicks - c0} click, {WindowMouse.Sent - s0} presses sent)");
            }
            else Check(false, "the VR panel to point at");
            GameUI.Instance.ClosePanel();
            Object.Destroy(probe.gameObject);
            VrPad.TestRight.aimRot = Quaternion.identity;
            yield return Frames(5);
            Check(!panel.MenuMode, "with the menu shut the panel goes back to the hints");

            // ---- in an excavator's seat
            Vector3 spot = look.transform.position + look.transform.forward * 8f;
            var exGo = Spawn("Excavator 20 t", spot, look.transform.eulerAngles.y);
            if (exGo == null) { Check(false, "an Excavator 20 t to sit in"); }
            else
            {
                yield return Frames(3);
                var ex = exGo.GetComponent<MiniExcavator>();
                var vc = ex.vehicleCamera;
                ex.Interact(pi);
                yield return Frames(90); // (it settles onto the ground)
                yield return new WaitForEndOfFrame(); // (read after the view is put in place this frame)
                var vcam = vc != null ? vc.GetComponent<Camera>() : null;
                float off = vc != null && vc.seat != null ? Vector3.Distance(rig.Head.position, vc.seat.position) : 9f;
                Check(rig.Where == VrRig.Mode.Seat && off < 0.02f && vcam != null && !vcam.enabled && Camera.main == rig.Cam,
                    $"in the excavator the head is in the seat ({off:0.000} m off), the machine's own camera switched off ({vcam != null && !vcam.enabled})");
                VrRig.FakeHeadPos = new Vector3(0.1f, 1.2f, 0.05f);
                yield return Frames(3);
                yield return new WaitForEndOfFrame();
                off = Vector3.Distance(rig.Head.position, vc.seat.position);
                Check(off > 0.05f, $"leaning in the seat moves your head ({off:0.00} m from the seat's eye)");
                VrRig.Inst.Recenter(); yield return Frames(3);
                yield return new WaitForEndOfFrame();
                off = Vector3.Distance(rig.Head.position, vc.seat.position);
                Check(off < 0.02f, $"recentring puts the head back in the seat ({off:0.000} m off)");

                var cc = ex.Controls3D;
                if (cc == null || cc.rightStick == null) Check(false, "the excavator's cab controls");
                else
                {
                    // the right joystick, pulled back: the boom comes up, and the joystick in the cab goes back with the hand
                    Vector3 handle = cc.rightStick.position + cc.rightStick.up * 0.1f;
                    Vector3 back = cc.RestWorld(cc.rightStick) * Vector3.back;
                    VrPad.TestRight.pos = rig.transform.InverseTransformPoint(handle);
                    VrPad.TestRight.grip = 1f;
                    yield return Frames(2);
                    string held = VrGrab.Held(false, out _);
                    bool rb = VrPad.Device.rightShoulder.isPressed;
                    for (int i = 1; i <= 8; i++) { VrPad.TestRight.pos = rig.transform.InverseTransformPoint(handle + back * (0.006f * i)); yield return null; }
                    yield return Frames(15);
                    float boom = Controls.Axis(GameAction.BoomUp, GameAction.BoomDown);
                    float drawnY = cc.Current.right.y;
                    Check(held == "StickR" && !rb && boom > 0.5f && drawnY < -0.3f,
                        $"squeezing the grip on the right joystick takes hold of it ({held}; not a bumper press: {!rb}); pulled back 5 cm the boom comes up ({boom:0.00}) and the joystick goes back with your hand ({drawnY:0.00})");
                    VrPad.TestRight.grip = 0f; yield return Frames(3);
                    Check(Mathf.Abs(Controls.Axis(GameAction.BoomUp, GameAction.BoomDown)) < 0.01f && VrGrab.Held(false, out _) == "None", "let go, it springs back to the middle");

                    // the left joystick, pushed right: the house swings right
                    handle = cc.leftStick.position + cc.leftStick.up * 0.1f;
                    Vector3 right = cc.RestWorld(cc.leftStick) * Vector3.right;
                    VrPad.TestLeft.pos = rig.transform.InverseTransformPoint(handle); VrPad.TestLeft.grip = 1f; yield return Frames(2);
                    for (int i = 1; i <= 8; i++) { VrPad.TestLeft.pos = rig.transform.InverseTransformPoint(handle + right * (0.006f * i)); yield return null; }
                    yield return Frames(3);
                    float swing = Controls.Axis(GameAction.SwingRight, GameAction.SwingLeft);
                    VrPad.TestLeft.grip = 0f; yield return Frames(3);
                    Check(swing > 0.5f, $"the left joystick pushed right swings right ({swing:0.00})");

                    // both travel levers forward: the tracks drive forward
                    if (cc.leftLever != null && cc.rightLever != null)
                    {
                        Vector3 hL = cc.leftLever.position + cc.leftLever.up * 0.15f, hR = cc.rightLever.position + cc.rightLever.up * 0.15f;
                        Vector3 fL = cc.RestWorld(cc.leftLever) * Vector3.forward, fR = cc.RestWorld(cc.rightLever) * Vector3.forward;
                        VrPad.TestLeft.pos = rig.transform.InverseTransformPoint(hL); VrPad.TestRight.pos = rig.transform.InverseTransformPoint(hR);
                        VrPad.TestLeft.grip = VrPad.TestRight.grip = 1f; yield return Frames(2);
                        string gl = VrGrab.Held(true, out _), gr = VrGrab.Held(false, out _);
                        for (int i = 1; i <= 10; i++)
                        {
                            VrPad.TestLeft.pos = rig.transform.InverseTransformPoint(hL + fL * (0.007f * i));
                            VrPad.TestRight.pos = rig.transform.InverseTransformPoint(hR + fR * (0.007f * i));
                            yield return null;
                        }
                        float fwd = Controls.Axis(GameAction.TracksForward, GameAction.TracksBack), turn = Controls.Axis(GameAction.TracksRight, GameAction.TracksLeft);
                        VrPad.TestLeft.grip = VrPad.TestRight.grip = 0f; yield return Frames(3);
                        Check(gl == "LeverL" && gr == "LeverR" && fwd > 0.5f && Mathf.Abs(turn) < 0.2f, $"both travel levers pushed forward drive the tracks forward ({gl}, {gr}: forward {fwd:0.00}, turn {turn:0.00})");
                    }
                    else log.AppendLine("INFO  no travel levers in this cab");
                }
                VrPad.TestLeft.pos = VrPad.TestRight.pos = Vector3.zero;
                VrRig.FakeHeadPos = new Vector3(0f, 1.65f, 0f);
                ex.Exit();
                yield return Frames(5);
                Check(rig.Where == VrRig.Mode.Foot && Camera.main == rig.Cam, $"out of the machine the view is the player's again ({rig.Where})");
                Object.Destroy(exGo);
            }

            // ---- a truck's steering wheel
            var trGo = Spawn("Dump Truck 10 t", look.transform.position + look.transform.forward * 10f, look.transform.eulerAngles.y);
            var tr = trGo != null ? trGo.GetComponent<VehicleBase>() : null;
            var tcc = tr != null ? tr.Controls3D : null;
            if (tcc == null || tcc.wheel == null) Check(false, "a Dump Truck 10 t with a steering wheel");
            else
            {
                tr.Interact(pi);
                yield return Frames(5);
                // hand on the top of the rim, turned a quarter round to the right (as the driver sees it: clockwise)
                var restW = tcc.RestWorld(tcc.wheel);
                Vector3 c = tcc.wheel.position, up = restW * Vector3.up, rt = restW * Vector3.right, axis = restW * Vector3.forward;
                // (the driver looks along the axis the way from the seat to the wheel)
                Vector3 view = c - tr.CabEye.position;
                float side = Vector3.Dot(view, axis) >= 0f ? 1f : -1f;
                float rad = 0.18f;
                VrPad.TestRight.pos = rig.transform.InverseTransformPoint(c + up * rad); VrPad.TestRight.grip = 1f; yield return Frames(2);
                string held = VrGrab.Held(false, out _);
                for (int i = 1; i <= 15; i++)
                {
                    float a = i / 15f * 90f * Mathf.Deg2Rad;
                    VrPad.TestRight.pos = rig.transform.InverseTransformPoint(c + (up * Mathf.Cos(a) + rt * side * Mathf.Sin(a)) * rad);
                    yield return null;
                }
                yield return Frames(10);
                float steer = Controls.Axis(GameAction.SteerRight, GameAction.SteerLeft), shown = tr.CabState.wheel;
                Check(held == "Wheel" && steer > 0.1f && shown > 0.1f, $"turning the steering wheel clockwise steers right ({held}: steer {steer:0.00}, the wheel in the cab {shown:0.00}; the wheel's axis {(side > 0 ? "away from" : "towards")} the driver)");
                VrPad.TestRight.grip = 0f;
                yield return Frames(120);
                Check(Mathf.Abs(Controls.Axis(GameAction.SteerRight, GameAction.SteerLeft)) < 0.05f, "let go, the wheel comes back to the middle");
                tr.Exit();
                yield return Frames(3);
            }
            if (trGo != null) Object.Destroy(trGo);
            VrPad.TestHands = false;
        }
    }
}
