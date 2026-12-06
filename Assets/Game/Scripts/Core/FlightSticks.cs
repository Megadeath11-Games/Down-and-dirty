using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace FPSBase.Core
{
    /// <summary>
    /// (Dec 6 2026, "i plugged in two thrust master sticks i need them to work with the game") flight sticks and other joysticks
    /// (Thrustmaster, Logitech...: anything Windows calls a game controller that isn't an Xbox / PlayStation pad), one or two of
    /// them. Stick 1 is the left hand, Stick 2 the right (Swap sticks if they come up the other way round). Out of the box two
    /// sticks work an excavator like its real ISO joysticks (left: swing and stick, right: boom and bucket, the left hat drives the
    /// tracks), drive with the left stick, and work blades and arms with the right. Every action can be bound to any axis, button
    /// or hat direction of either stick in Settings > Controls (the Sticks column), the same way as keys and controller buttons.
    /// </summary>
    public static class FlightSticks
    {
        /// <summary>A stick input: which stick (0 = Stick 1, 1 = Stick 2), the control on it ("stick/y", "trigger", "hat/up",
        /// "button3", "rz"...) and which way (+1 / -1; buttons +1).</summary>
        public readonly struct Bind
        {
            public readonly int stick; public readonly string path; public readonly int sign; public readonly float zero;
            public Bind(int s, string p, int sg, float z = 0f) { stick = s; path = p; sign = sg; zero = z; }
            public bool None => string.IsNullOrEmpty(path);
            public string Save() => None ? "" : $"{stick}|{path}|{sign}|{zero.ToString(System.Globalization.CultureInfo.InvariantCulture)}";
            public static Bind Load(string s)
            {
                if (string.IsNullOrEmpty(s)) return default;
                var p = s.Split('|');
                if (p.Length < 3 || !int.TryParse(p[0], out int st) || !int.TryParse(p[2], out int sg)) return default;
                float z = 0f;
                if (p.Length > 3) float.TryParse(p[3], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out z);
                return new Bind(st, p[1], sg, z);
            }
        }

        static Bind B(int s, string p, int sg) => new Bind(s, p, sg);
        /// <summary>Two sticks out of the box (left = Stick 1, right = Stick 2). Pushing a stick forward is "up" (+y).</summary>
        public static readonly Dictionary<GameAction, Bind> Defaults = new()
        {
            // excavator, ISO like the real thing: left stick swings and runs the stick (forward = out), right stick boom (forward = down) and bucket (left = curl)
            [GameAction.SwingLeft] = B(0, "stick/x", -1), [GameAction.SwingRight] = B(0, "stick/x", 1),
            [GameAction.StickOut] = B(0, "stick/y", 1), [GameAction.StickIn] = B(0, "stick/y", -1),
            [GameAction.BoomDown] = B(1, "stick/y", 1), [GameAction.BoomUp] = B(1, "stick/y", -1),
            [GameAction.ExBucketCurl] = B(1, "stick/x", -1), [GameAction.ExBucketDump] = B(1, "stick/x", 1),
            // tracks on the left hat, the front blade on the right hat
            [GameAction.TracksForward] = B(0, "hat/up", 1), [GameAction.TracksBack] = B(0, "hat/down", 1),
            [GameAction.TracksLeft] = B(0, "hat/left", 1), [GameAction.TracksRight] = B(0, "hat/right", 1),
            [GameAction.ExBladeUp] = B(1, "hat/down", 1), [GameAction.ExBladeDown] = B(1, "hat/up", 1),
            // driving (trucks, dozers, loaders, graders): the left stick, forward = gas, back = brake / reverse, sideways steers
            [GameAction.DriveForward] = B(0, "stick/y", 1), [GameAction.DriveBack] = B(0, "stick/y", -1),
            [GameAction.SteerLeft] = B(0, "stick/x", -1), [GameAction.SteerRight] = B(0, "stick/x", 1),
            [GameAction.Handbrake] = B(0, "trigger", 1),
            // the right stick works the blade, arms or bucket (pull back raises, like the controller's right stick)
            [GameAction.BladeUp] = B(1, "stick/y", -1), [GameAction.BladeDown] = B(1, "stick/y", 1),
            [GameAction.BladeTiltLeft] = B(1, "stick/x", -1), [GameAction.BladeTiltRight] = B(1, "stick/x", 1),
            [GameAction.ArmsUp] = B(1, "stick/y", -1), [GameAction.ArmsDown] = B(1, "stick/y", 1),
            [GameAction.BucketCurl] = B(1, "stick/x", -1), [GameAction.BucketDump] = B(1, "stick/x", 1),
            [GameAction.GraderBladeUp] = B(1, "stick/y", -1), [GameAction.GraderBladeDown] = B(1, "stick/y", 1),
            [GameAction.GraderTiltLeft] = B(1, "stick/x", -1), [GameAction.GraderTiltRight] = B(1, "stick/x", 1),
            [GameAction.BoxUp] = B(1, "hat/up", 1), [GameAction.BoxDown] = B(1, "hat/down", 1),
            // (getting in and out is left on F / the controller: a trigger pulled while digging would throw you out of the seat)
        };

        static Dictionary<GameAction, Bind> over;
        static Dictionary<GameAction, Bind> Over()
        {
            if (over != null) return over;
            over = new Dictionary<GameAction, Bind>();
            foreach (GameAction a in System.Enum.GetValues(typeof(GameAction)))
                if (PlayerPrefs.HasKey("stk." + a)) over[a] = Bind.Load(PlayerPrefs.GetString("stk." + a));
            return over;
        }
        /// <summary>The stick input for an action: the player's own if they've set one (or cleared it), else the default.</summary>
        public static Bind Of(GameAction a) => Over().TryGetValue(a, out var b) ? b : Defaults.TryGetValue(a, out var d) ? d : default;
        public static void Set(GameAction a, Bind b) { Over()[a] = b; PlayerPrefs.SetString("stk." + a, b.Save()); PlayerPrefs.Save(); }
        public static void ResetAll()
        {
            foreach (GameAction a in System.Enum.GetValues(typeof(GameAction))) PlayerPrefs.DeleteKey("stk." + a);
            over = new Dictionary<GameAction, Bind>();
            PlayerPrefs.Save();
        }

        /// <summary>Stick 1 and Stick 2 the other way round (saved).</summary>
        public static bool Swapped { get => PlayerPrefs.GetInt("stk.swap", 0) == 1; set { PlayerPrefs.SetInt("stk.swap", value ? 1 : 0); PlayerPrefs.Save(); } }

        static readonly List<Joystick> found = new();
        static int foundFrame = -1;
        /// <summary>The sticks plugged in, Stick 1 first (in the order Windows found them, or the other way round if swapped).</summary>
        public static List<Joystick> Sticks
        {
            get
            {
                if (foundFrame == Time.frameCount) return found;
                foundFrame = Time.frameCount;
                found.Clear();
                foreach (var d in InputSystem.devices) if (d is Joystick j && j.enabled && j.added) found.Add(j);
                found.Sort((x, y) => x.deviceId.CompareTo(y.deviceId));
                if (Swapped && found.Count >= 2) (found[0], found[1]) = (found[1], found[0]);
                return found;
            }
        }
        public static int Count => Sticks.Count;
        public static string StickName(int i) { var s = Sticks; return i < s.Count ? (s[i].description.product ?? s[i].displayName ?? s[i].name) : null; }

        static AxisControl Control(in Bind b)
        {
            if (b.None) return null;
            var s = Sticks;
            if (b.stick < 0 || b.stick >= s.Count) return null;
            return s[b.stick].TryGetChildControl<AxisControl>(b.path);
        }

        /// <summary>Axes that sit in the middle when let go (the stick, its twist, a hat): the rest (throttles, sliders) are measured from
        /// where they were when bound.</summary>
        static bool Centred(string path) => path.StartsWith("stick/") || path == "rz" || path == "twist" || path.StartsWith("hat");

        const float Dead = 0.08f;
        static readonly Dictionary<AxisControl, Vector2> seen = new();
        /// <summary>How far an action's stick input is pushed, 0..1.</summary>
        public static float Value(GameAction a)
        {
            var b = Of(a);
            var c = Control(b);
            if (c == null) return 0f;
            float v = c.ReadValue();
            if (c is ButtonControl) return v > 0.5f ? 1f : 0f;
            float zero = Centred(b.path) ? 0f : b.zero, push;
            if (Centred(b.path)) push = b.sign * v;
            else
            {
                // (a throttle or slider: from where it sat when bound out to the furthest it's been seen to go that way)
                if (!seen.TryGetValue(c, out var lohi)) lohi = new Vector2(zero - 0.3f, zero + 0.3f);
                lohi = new Vector2(Mathf.Min(lohi.x, v), Mathf.Max(lohi.y, v)); seen[c] = lohi;
                push = b.sign > 0 ? (v - zero) / Mathf.Max(0.05f, lohi.y - zero) : (zero - v) / Mathf.Max(0.05f, zero - lohi.x);
            }
            return Mathf.Clamp01((push - Dead) / (1f - Dead));
        }

        static readonly Dictionary<GameAction, (int frame, float now, float was)> edge = new();
        /// <summary>The action's stick input went past half way this frame (a button pressed, an axis pushed).</summary>
        public static bool PressedNow(GameAction a)
        {
            var b = Of(a);
            var c = Control(b);
            if (c == null) return false;
            if (c is ButtonControl bc) return bc.wasPressedThisFrame;
            int f = Time.frameCount;
            edge.TryGetValue(a, out var e);
            if (e.frame != f) e = (f, Value(a), e.frame == f - 1 ? e.now : 0f);
            edge[a] = e;
            return e.now > 0.5f && e.was <= 0.5f;
        }

        /// <summary>The bound input's name, e.g. "S1 fwd", "S2 trigger", "S1 hat up", "S2 btn 3", or null.</summary>
        public static string Name(GameAction a) => Name(Of(a));
        public static string Name(in Bind b)
        {
            if (b.None) return null;
            string s = "S" + (b.stick + 1) + " ";
            switch (b.path)
            {
                case "stick/y": return s + (b.sign > 0 ? "fwd" : "back");
                case "stick/x": return s + (b.sign > 0 ? "right" : "left");
                case "rz": case "twist": return s + (b.sign > 0 ? "twist R" : "twist L");
                case "trigger": return s + "trigger";
            }
            if (b.path.StartsWith("hat/")) return s + "hat " + b.path.Substring(4);
            if (b.path.StartsWith("button")) return s + "btn " + b.path.Substring(6);
            return s + b.path + (b.sign > 0 ? "+" : "-");
        }

        // --- binding: watch every axis and button of every stick, and take the first one moved well away from where it sat
        static readonly Dictionary<AxisControl, float> rest = new();
        static IEnumerable<(int stick, AxisControl c, string path)> All()
        {
            var s = Sticks;
            for (int i = 0; i < s.Count; i++)
                foreach (var ctl in s[i].allControls)
                {
                    if (ctl is not AxisControl ax || ctl.children.Count > 0) continue;
                    // (a stick's up / down / left / right are made from its x / y: use those; a hat's are its own)
                    if (ctl.synthetic && ctl.parent is StickControl) continue;
                    if (ctl.parent is DpadControl && ctl is not ButtonControl) continue;
                    yield return (i, ax, ctl.path.Substring(s[i].path.Length + 1));
                }
        }
        /// <summary>Start watching for a stick input (where everything sits now is "let go").</summary>
        public static void BeginCapture() { rest.Clear(); foreach (var (_, c, _) in All()) rest[c] = c.ReadValue(); }
        /// <summary>Whichever stick input was moved well away from where it sat (a button pressed), or None.</summary>
        public static Bind Moved()
        {
            foreach (var (i, c, path) in All())
            {
                float v = c.ReadValue();
                if (!rest.TryGetValue(c, out float r)) { rest[c] = v; continue; }
                if (c is ButtonControl) { if (v > 0.5f && r < 0.5f) return new Bind(i, path, 1); continue; }
                if (Mathf.Abs(v - r) > 0.5f) return new Bind(i, path, v > r ? 1 : -1, Centred(path) ? 0f : r);
            }
            return default;
        }

        /// <summary>A stick is being moved (or a button on it held) right now.</summary>
        public static bool Active()
        {
            var s = Sticks;
            for (int i = 0; i < s.Count; i++)
            {
                var j = s[i];
                if (j.stick != null && j.stick.ReadValue().sqrMagnitude > 0.16f) return true;
                foreach (var ctl in j.allControls) if (ctl is ButtonControl bc && !bc.synthetic && bc.isPressed) return true;
            }
            return false;
        }
    }
}
