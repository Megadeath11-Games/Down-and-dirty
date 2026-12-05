using FPSBase.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace FPSBase.VR
{
    /// <summary>One VR controller, as read this frame (its pose is in the headset's own space: the rig's local space).</summary>
    public struct VrHand
    {
        public Vector2 stick;
        public float trigger, grip;
        public bool primary, secondary, stickClick, menu, tracked;
        /// <summary>Where the controller is held (grip) and where it points from (aim), rig-local.</summary>
        public Vector3 pos, aimPos;
        public Quaternion rot, aimRot;
    }

    /// <summary>
    /// The two VR controllers play the game as its controller does: they're turned into a gamepad the rest of the game
    /// already knows (every machine, menu and hint works with it, and it can be rebound the same way). Quest layout:
    /// sticks = sticks, triggers = triggers, grips = bumpers (LB / RB), A B X Y = A B X Y, the stick clicks = L3 / R3,
    /// Menu = Start (held: the map). What the Quest has no buttons for: hold the left stick down and push it = the D-pad.
    /// On foot the left trigger sprints (L3 on a pad). In a cab, a grip squeezed with the hand on a joystick, lever or
    /// the wheel takes hold of it instead (VrGrab). Both sticks clicked together: recentre the view.
    /// </summary>
    [DefaultExecutionOrder(-300)]
    public class VrPad : MonoBehaviour
    {
        public static VrHand Left, Right;
        /// <summary>Both sticks clicked together this frame: put the view back (the seat, or in front of the menu).</summary>
        public static bool Recenter { get; private set; }
        /// <summary>The gamepad the controllers play as.</summary>
        public static Gamepad Device { get; private set; }
        /// <summary>(tests) the controllers as given here, not as read.</summary>
        public static bool TestHands;
        public static VrHand TestLeft, TestRight;
        /// <summary>The gamepad state sent this frame (tests).</summary>
        public static GamepadState Sent { get; private set; }

        InputAction[] l, r;
        InputAction hmdPos;
        float menuDownAt = -1f; bool selectSent;
        bool bothWas;

        // which control of a hand each action reads (usages first: every OpenXR controller tags them; the names as a fallback)
        static readonly string[][] Paths =
        {
            new[] { "/{Primary2DAxis}", "/thumbstick", "/joystick" },
            new[] { "/{Trigger}", "/trigger" },
            new[] { "/{Grip}", "/grip" },
            new[] { "/{PrimaryButton}", "/primaryButton" },
            new[] { "/{SecondaryButton}", "/secondaryButton" },
            new[] { "/{Primary2DAxisClick}", "/thumbstickClicked", "/joystickClicked", "/primary2DAxisClick" },
            new[] { "/{MenuButton}", "/menu", "/menuButton" },
            new[] { "/devicePosition" },
            new[] { "/deviceRotation" },
            new[] { "/pointerPosition" },
            new[] { "/pointerRotation" },
            new[] { "/isTracked" },
        };
        const int Stick = 0, Trig = 1, Grip = 2, Pri = 3, Sec = 4, Click = 5, Menu = 6, Pos = 7, Rot = 8, AimPos = 9, AimRot = 10, Tracked = 11;

        InputAction[] Make(string hand)
        {
            var a = new InputAction[Paths.Length];
            for (int i = 0; i < Paths.Length; i++)
            {
                string type = i == Stick ? "Vector2" : i == Pos || i == AimPos ? "Vector3" : i == Rot || i == AimRot ? "Quaternion" : null;
                a[i] = new InputAction($"{hand} {i}", InputActionType.Value, expectedControlType: type);
                foreach (var p in Paths[i]) a[i].AddBinding($"<XRController>{{{hand}}}{p}");
                a[i].Enable();
            }
            return a;
        }

        void Awake()
        {
            l = Make("LeftHand");
            r = Make("RightHand");
            Device = InputSystem.AddDevice<Gamepad>("VR Controllers");
        }

        void OnDestroy()
        {
            foreach (var a in l) a.Dispose();
            foreach (var a in r) a.Dispose();
            if (Device != null && Device.added) InputSystem.RemoveDevice(Device);
            Device = null;
        }

        static VrHand Read(InputAction[] a)
        {
            var h = new VrHand
            {
                stick = a[Stick].ReadValue<Vector2>(),
                trigger = a[Trig].ReadValue<float>(),
                grip = a[Grip].ReadValue<float>(),
                primary = a[Pri].ReadValue<float>() > 0.5f,
                secondary = a[Sec].ReadValue<float>() > 0.5f,
                stickClick = a[Click].ReadValue<float>() > 0.5f,
                menu = a[Menu].ReadValue<float>() > 0.5f,
                pos = a[Pos].ReadValue<Vector3>(),
                rot = a[Rot].ReadValue<Quaternion>(),
                tracked = a[Tracked].ReadValue<float>() > 0.5f || a[Pos].activeControl != null,
            };
            if (h.rot.x == 0f && h.rot.y == 0f && h.rot.z == 0f && h.rot.w == 0f) h.rot = Quaternion.identity;
            // the aim pose (where a pointer comes out); controllers without one point the way they're held
            if (a[AimPos].activeControl != null)
            {
                h.aimPos = a[AimPos].ReadValue<Vector3>();
                h.aimRot = a[AimRot].ReadValue<Quaternion>();
                if (h.aimRot.x == 0f && h.aimRot.y == 0f && h.aimRot.z == 0f && h.aimRot.w == 0f) h.aimRot = h.rot;
            }
            else { h.aimPos = h.pos; h.aimRot = h.rot * Quaternion.Euler(40f, 0f, 0f); }
            return h;
        }

        void Update()
        {
            if (TestHands) { Left = TestLeft; Right = TestRight; }
            else { Left = Read(l); Right = Read(r); }

            bool both = Left.stickClick && Right.stickClick;
            Recenter = both && !bothWas;
            bothWas = both;

            // a hand on a cab control holds it (its grip isn't a bumper meanwhile)
            VrGrab.Step();

            var ui = GameUI.Instance;
            bool onFoot = ui == null || ui.ActiveVehicle == null;
            var s = new GamepadState { rightStick = Right.stick, rightTrigger = Right.trigger };

            // left stick held down: the stick is the D-pad
            Vector2 ls = Left.stick;
            bool dUp = false, dDown = false, dLeft = false, dRight = false;
            if (Left.stickClick && !both)
            {
                if (ls.sqrMagnitude > 0.3f)
                {
                    if (Mathf.Abs(ls.x) > Mathf.Abs(ls.y)) { dRight = ls.x > 0f; dLeft = ls.x < 0f; }
                    else { dUp = ls.y > 0f; dDown = ls.y < 0f; }
                }
                ls = Vector2.zero;
            }
            s.leftStick = ls;
            // on foot the left trigger sprints (the pad's L3); in a machine it's the left trigger
            s.leftTrigger = onFoot ? 0f : Left.trigger;
            bool sprint = onFoot && Left.trigger > 0.5f;

            // Menu: a tap is Start (pause), held half a second is the map (the pad's View button)
            bool start = false, select = false;
            if (Left.menu)
            {
                if (menuDownAt < 0f) { menuDownAt = Time.unscaledTime; selectSent = false; }
                else if (!selectSent && Time.unscaledTime - menuDownAt > 0.5f) { select = true; selectSent = true; }
            }
            else if (menuDownAt >= 0f)
            {
                if (!selectSent) start = true;
                menuDownAt = -1f;
            }

            s = s.WithButton(GamepadButton.South, Right.primary)
                 .WithButton(GamepadButton.East, Right.secondary)
                 .WithButton(GamepadButton.West, Left.primary)
                 .WithButton(GamepadButton.North, Left.secondary)
                 .WithButton(GamepadButton.LeftShoulder, Left.grip > 0.6f && !VrGrab.Holding(true))
                 .WithButton(GamepadButton.RightShoulder, Right.grip > 0.6f && !VrGrab.Holding(false))
                 .WithButton(GamepadButton.LeftStick, sprint)
                 .WithButton(GamepadButton.RightStick, Right.stickClick && !Left.stickClick)
                 .WithButton(GamepadButton.Start, start)
                 .WithButton(GamepadButton.Select, select)
                 .WithButton(GamepadButton.DpadUp, dUp).WithButton(GamepadButton.DpadDown, dDown)
                 .WithButton(GamepadButton.DpadLeft, dLeft).WithButton(GamepadButton.DpadRight, dRight);
            Sent = s;
            if (Device != null) InputSystem.QueueStateEvent(Device, s);
        }

        /// <summary>A controller input's name on a Quest controller (the hints on screen in VR).</summary>
        public static string Name(Pad p) => p switch
        {
            Core.Pad.None => null,
            Core.Pad.LB => "L-grip", Core.Pad.RB => "R-grip", Core.Pad.LT => "L-trigger", Core.Pad.RT => "R-trigger",
            Core.Pad.L3 => "L-trigger", Core.Pad.R3 => "R-stick click", Core.Pad.Start => "Menu", Core.Pad.Select => "Hold Menu",
            Core.Pad.DUp => "L-stick held + up", Core.Pad.DDown => "L-stick held + down", Core.Pad.DLeft => "L-stick held + left", Core.Pad.DRight => "L-stick held + right",
            Core.Pad.LUp => "L-stick up", Core.Pad.LDown => "L-stick down", Core.Pad.LLeft => "L-stick left", Core.Pad.LRight => "L-stick right",
            Core.Pad.RUp => "R-stick up", Core.Pad.RDown => "R-stick down", Core.Pad.RLeft => "R-stick left", Core.Pad.RRight => "R-stick right",
            var o => o.ToString(),
        };
    }
}
