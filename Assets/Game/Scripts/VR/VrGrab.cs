using FPSBase.Core;
using FPSBase.Vehicles;
using UnityEngine;

namespace FPSBase.VR
{
    /// <summary>
    /// (Dec 2026, "do both options for the controls: joysticks, and grabbing the physical sticks in the cab") In a cab,
    /// reach out to a joystick, a travel lever, the blade lever or the steering wheel and squeeze the grip: your hand holds
    /// it. Push it, pull it, tip it to the side (the wheel: turn it) and the machine does what that control does, as far as
    /// you push it. Let go and it springs back to the middle (the wheel comes back slowly, so you can go hand over hand).
    /// The thumbsticks work all the while too. The machines read the cab controls as the actions they already know
    /// (Controls.VrHeld), worked back from how each machine moves its controls (CabControls / CabInput).
    /// </summary>
    public static class VrGrab
    {
        /// <summary>How near (m) a hand has to be to a handle to take hold of it.</summary>
        public const float Reach = 0.13f;

        enum Ctl { None = -1, StickL, StickR, LeverL, LeverR, Aux, Wheel, Count }

        struct HandState
        {
            public Ctl ctl;
            public bool squeezed;
            public Vector3 start;        // the hand where it took hold, in the control's own frame (it moves with the cab)
            public Vector2 v0;           // the control's value then
            public Vector3 wheelDir;     // (the wheel) the hand's direction round it last frame, in the wheel's own frame
            public float wheelTurned;    // (the wheel) degrees turned since taking hold
        }

        static HandState left, right;
        static readonly Vector2[] value = new Vector2[(int)Ctl.Count];
        static readonly float[] handle = new float[(int)Ctl.Count];   // how far up the handle is from its pivot (m)
        static float wheelRadius, wheelLetGo = -9f;
        static CabControls measured;

        /// <summary>This hand is holding a cab control.</summary>
        public static bool Holding(bool leftHand) => (leftHand ? left : right).ctl != Ctl.None;

        /// <summary>Where the hand holding a control has hold of it (to show the hand there).</summary>
        public static bool HeldAt(bool leftHand, out Vector3 at)
        {
            var st = leftHand ? left : right;
            at = default;
            var cc = measured;
            if (st.ctl == Ctl.None || cc == null) return false;
            var p = Pivot(cc, st.ctl);
            if (p == null) return false;
            if (st.ctl == Ctl.Wheel) { at = p.position + cc.RestWorld(p) * st.start; return true; }
            at = p.position + p.up * handle[(int)st.ctl];
            return true;
        }

        /// <summary>(tests) what's held: the control's value (x, y), and its name.</summary>
        public static string Held(bool leftHand, out Vector2 v)
        {
            var st = leftHand ? left : right;
            v = st.ctl == Ctl.None ? default : value[(int)st.ctl];
            return st.ctl.ToString();
        }

        static Transform Pivot(CabControls cc, Ctl c) => c switch
        {
            Ctl.StickL => cc.leftStick, Ctl.StickR => cc.rightStick, Ctl.LeverL => cc.leftLever, Ctl.LeverR => cc.rightLever,
            Ctl.Aux => cc.auxLever, Ctl.Wheel => cc.wheel, _ => null,
        };

        /// <summary>The top of each control (its handle), from what's drawn of it; the wheel's rim.</summary>
        static void Measure(CabControls cc)
        {
            measured = cc;
            for (int i = 0; i < (int)Ctl.Count; i++)
            {
                var p = Pivot(cc, (Ctl)i);
                handle[i] = 0.12f;
                if (p == null) continue;
                var rest = cc.RestWorld(p);
                float top = 0f, rim = 0f;
                foreach (var r in p.GetComponentsInChildren<Renderer>(true))
                {
                    var b = r.bounds;
                    for (int k = 0; k < 8; k++)
                    {
                        var c = new Vector3((k & 1) == 0 ? b.min.x : b.max.x, (k & 2) == 0 ? b.min.y : b.max.y, (k & 4) == 0 ? b.min.z : b.max.z);
                        var lp = Quaternion.Inverse(rest) * (c - p.position);
                        top = Mathf.Max(top, lp.y);
                        rim = Mathf.Max(rim, new Vector2(lp.x, lp.y).magnitude);
                    }
                }
                if ((Ctl)i == Ctl.Wheel) wheelRadius = Mathf.Clamp(rim, 0.15f, 0.35f);
                else handle[i] = Mathf.Clamp(top * 0.85f, 0.05f, 0.4f);
            }
        }

        static void ReleaseAll()
        {
            left.ctl = right.ctl = Ctl.None;
            for (int i = 0; i < value.Length; i++) value[i] = Vector2.zero;
        }

        /// <summary>Every frame, before the controllers are turned into the gamepad (VrPad).</summary>
        public static void Step()
        {
            Controls.VrHeld.Clear();
            var ui = GameUI.Instance;
            var veh = ui != null ? ui.ActiveVehicle as VehicleBase : null;
            var root = VrRig.Root;
            var cc = veh != null ? veh.Controls3D : null;
            if (!GameSettings.VrGrab || cc == null || root == null || CabScreen.IsOpen || ui.BlocksGameplay)
            {
                ReleaseAll();
                left.squeezed = VrPad.Left.grip > 0.6f; right.squeezed = VrPad.Right.grip > 0.6f;
                return;
            }
            if (cc != measured) { ReleaseAll(); Measure(cc); }

            Hand(ref left, ref right, VrPad.Left, root, cc);
            Hand(ref right, ref left, VrPad.Right, root, cc);

            // the wheel: held, it stays where it's turned to (hand over hand); let go of, it comes back to the middle
            int w = (int)Ctl.Wheel;
            if (left.ctl == Ctl.Wheel || right.ctl == Ctl.Wheel) wheelLetGo = Time.time;
            else if (Time.time - wheelLetGo > 0.4f) value[w].x = Mathf.MoveTowards(value[w].x, 0f, Time.deltaTime * 0.8f);

            Apply(veh, cc);
        }

        static void Hand(ref HandState st, ref HandState other, in VrHand h, Transform root, CabControls cc)
        {
            bool squeeze = h.grip > 0.6f;
            bool was = st.squeezed;
            st.squeezed = squeeze;
            Vector3 hp = root.TransformPoint(h.pos);
            if (st.ctl == Ctl.None)
            {
                if (!squeeze || was) return;
                // squeezed just now: take hold of the nearest handle in reach (not one the other hand has)
                Ctl best = Ctl.None; float bd = Reach;
                for (int i = 0; i < (int)Ctl.Count; i++)
                {
                    var c = (Ctl)i;
                    var p = Pivot(cc, c);
                    if (p == null || other.ctl == c) continue;
                    float d;
                    if (c == Ctl.Wheel)
                    {
                        Vector3 axis = cc.RestWorld(p) * Vector3.forward, off = hp - p.position;
                        float along = Vector3.Dot(off, axis);
                        d = Mathf.Max(Mathf.Abs(Vector3.ProjectOnPlane(off, axis).magnitude - wheelRadius), Mathf.Abs(along) - 0.05f);
                    }
                    else d = Vector3.Distance(hp, p.position + p.up * handle[i]);
                    if (d < bd) { bd = d; best = c; }
                }
                if (best == Ctl.None) return;
                st.ctl = best;
                { var bp = Pivot(cc, best); st.start = Quaternion.Inverse(cc.RestWorld(bp)) * (hp - bp.position); }
                st.v0 = value[(int)best];
                if (best == Ctl.Wheel)
                {
                    var p = Pivot(cc, best);
                    st.wheelDir = Vector3.ProjectOnPlane(Quaternion.Inverse(cc.RestWorld(p)) * (hp - p.position), Vector3.forward);
                    st.wheelTurned = 0f;
                }
                return;
            }
            if (!squeeze)
            {
                // let go: a joystick or lever springs back to the middle
                if (st.ctl != Ctl.Wheel) value[(int)st.ctl] = Vector2.zero;
                st.ctl = Ctl.None;
                return;
            }
            var piv = Pivot(cc, st.ctl);
            if (piv == null) { st.ctl = Ctl.None; return; }
            var restW = cc.RestWorld(piv);
            int ix = (int)st.ctl;
            if (st.ctl == Ctl.Wheel)
            {
                // (in the wheel's own frame: the truck turning under you doesn't turn the wheel)
                Vector3 dir = Vector3.ProjectOnPlane(Quaternion.Inverse(restW) * (hp - piv.position), Vector3.forward);
                if (dir.sqrMagnitude > 1e-4f && st.wheelDir.sqrMagnitude > 1e-4f) st.wheelTurned += Vector3.SignedAngle(st.wheelDir, dir, Vector3.forward);
                st.wheelDir = dir;
                // (the wheel is drawn turned -value x wheelAngle about its axis: turning the rim by +a is -a / wheelAngle)
                value[ix] = new Vector2(Mathf.Clamp(st.v0.x - st.wheelTurned / Mathf.Max(30f, cc.wheelAngle), -1f, 1f), 0f);
                return;
            }
            // how far the hand has moved the handle, in the control's own frame (+z forward, +x right), against how far
            // the handle's top travels at full push
            // (measured against the control, which moves with the machine: driving along or swinging doesn't push it)
            Vector3 moved = Quaternion.Inverse(restW) * (hp - piv.position) - st.start;
            bool stick = st.ctl == Ctl.StickL || st.ctl == Ctl.StickR;
            float travel = Mathf.Max(0.035f, handle[ix] * Mathf.Tan((stick ? cc.stickAngle : cc.leverAngle) * Mathf.Deg2Rad));
            var v = new Vector2(stick ? st.v0.x + moved.x / travel : 0f, st.v0.y + moved.z / travel);
            if (v.sqrMagnitude > 1f) v.Normalize();
            value[ix] = v;
        }

        static void Put(GameAction a, float v) { if (v > 0.02f) Controls.VrHeld[a] = Mathf.Min(1f, v); }
        static void Ax(GameAction positive, GameAction negative, float v) { Put(positive, v); Put(negative, -v); }
        static bool Has(Ctl c) => left.ctl == c || right.ctl == c;

        /// <summary>The controls held, as the actions each machine reads (its own CabInput worked backwards).</summary>
        static void Apply(VehicleBase veh, CabControls cc)
        {
            Vector2 L = value[(int)Ctl.StickL], R = value[(int)Ctl.StickR];
            bool hl = Has(Ctl.StickL), hr = Has(Ctl.StickR);
            if (Has(Ctl.Wheel) || Mathf.Abs(value[(int)Ctl.Wheel].x) > 0.02f) Ax(GameAction.SteerRight, GameAction.SteerLeft, value[(int)Ctl.Wheel].x);
            switch (veh)
            {
                case MiniExcavator:
                    // ISO: left = swing (x) and stick (y); right = bucket (x: right dumps) and boom (pull back: up)
                    if (hl) { Ax(GameAction.SwingRight, GameAction.SwingLeft, L.x); Ax(GameAction.StickOut, GameAction.StickIn, L.y); }
                    if (hr) { Ax(GameAction.ExBucketDump, GameAction.ExBucketCurl, R.x); Ax(GameAction.BoomUp, GameAction.BoomDown, -R.y); }
                    if (Has(Ctl.LeverL) || Has(Ctl.LeverR))
                    {
                        // a lever for each track: both forward drives forward, one more than the other turns
                        float ll = value[(int)Ctl.LeverL].y, lr = value[(int)Ctl.LeverR].y;
                        Ax(GameAction.TracksForward, GameAction.TracksBack, (ll + lr) * 0.5f);
                        Ax(GameAction.TracksRight, GameAction.TracksLeft, (ll - lr) * 0.5f);
                    }
                    if (Has(Ctl.Aux)) Ax(GameAction.ExBladeUp, GameAction.ExBladeDown, value[(int)Ctl.Aux].y);
                    break;
                case Bulldozer:
                    // blade joystick: forward lowers, sideways tilts; the left one drives and steers
                    if (hr) { Ax(GameAction.BladeTiltLeft, GameAction.BladeTiltRight, -R.x); Ax(GameAction.BladeUp, GameAction.BladeDown, -R.y); }
                    if (hl) Drive(L);
                    if (Has(Ctl.Aux)) Ax(GameAction.BladeAngleRight, GameAction.BladeAngleLeft, value[(int)Ctl.Aux].y);
                    break;
                case FrontLoader:
                    // loader joystick: forward lowers the arms, right dumps
                    if (hr) { Ax(GameAction.BucketDump, GameAction.BucketCurl, R.x); Ax(GameAction.ArmsUp, GameAction.ArmsDown, -R.y); }
                    if (hl) Drive(L);
                    break;
                case MotorGrader:
                    // a lift lever for each end of the blade (both back raises it, one more than the other tilts it), the
                    // right one's sideways push shifts it; the left one's sideways push steers
                    if (hl || hr)
                    {
                        float ly = hl ? L.y : 0f, ry = hr ? R.y : 0f;
                        Ax(GameAction.GraderBladeUp, GameAction.GraderBladeDown, -(ly + ry) * 0.5f);
                        Ax(GameAction.GraderTiltRight, GameAction.GraderTiltLeft, (ly - ry) * 0.5f);
                    }
                    if (hl) Ax(GameAction.SteerRight, GameAction.SteerLeft, L.x);
                    if (hr) Ax(GameAction.GraderShiftRight, GameAction.GraderShiftLeft, R.x);
                    if (Has(Ctl.Aux)) Ax(GameAction.GraderRipperDown, GameAction.GraderRipperUp, value[(int)Ctl.Aux].y);
                    break;
                case MixerTruck:
                    if (hr) { Ax(GameAction.ChuteRight, GameAction.ChuteLeft, R.x); Ax(GameAction.ChuteDown, GameAction.ChuteUp, -R.y); }
                    break;
                case LineTruck:
                    if (hr) { Ax(GameAction.ChuteRight, GameAction.ChuteLeft, R.x); Ax(GameAction.ChuteUp, GameAction.ChuteDown, -R.y); }
                    break;
                case DumpPickup:
                    // the dump box lever: pulled back raises it
                    if (hr) Ax(GameAction.BoxUp, GameAction.BoxDown, -R.y);
                    break;
                case EarthmoverBase:
                    if (hl) Drive(L);
                    break;
            }
        }

        /// <summary>A drive joystick: forward / back, left / right.</summary>
        static void Drive(Vector2 v) { Ax(GameAction.SteerRight, GameAction.SteerLeft, v.x); Ax(GameAction.DriveForward, GameAction.DriveBack, v.y); }
    }
}
