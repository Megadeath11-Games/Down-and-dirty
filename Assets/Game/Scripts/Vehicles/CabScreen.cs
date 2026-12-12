using System.Collections.Generic;
using FPSBase.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.UI;

namespace FPSBase.Vehicles
{
    /// <summary>
    /// A machine's engine and hydraulic gauges: the coolant warms up through the thermostat in a few minutes of running and
    /// sits in the mid-80s, hotter when the engine works hard; the engine oil follows it a little hotter; the hydraulic oil
    /// warms slowest and climbs with the pressure the pump is held at; the hour meter counts engine hours (game hours, the
    /// same clock the fuel burns on). Switched off, everything cools back to the air.
    /// </summary>
    public class MachineGauges
    {
        public const float Ambient = 16f;
        public float coolant = Ambient, oil = Ambient, hyd = Ambient, hydLoad, rpm, load;
        /// <summary>Engine hours (a double: a float at thousands of hours loses the small steps it counts in).</summary>
        public double hours;
        public bool running;

        public void Step(float dt, bool run, float engineLoad, float pressure, float rpmNow, float hoursPerSec)
        {
            if (dt <= 0f) return;
            running = run;
            rpm = run ? rpmNow : Mathf.MoveTowards(rpm, 0f, 3000f * dt);
            float k = 1f - Mathf.Exp(-dt * 3f);
            load = Mathf.Lerp(load, run ? Mathf.Clamp01(engineLoad) : 0f, k);
            hydLoad = Mathf.Lerp(hydLoad, run ? Mathf.Clamp01(pressure) : 0f, k);
            float coolWant = run ? 83f + 8f * load + 3f * hydLoad : Ambient;
            coolant += (coolWant - coolant) * (1f - Mathf.Exp(-dt / (run ? 140f : 900f)));
            float oilWant = run ? coolant + 5f + 14f * load : coolant;
            oil += (oilWant - oil) * (1f - Mathf.Exp(-dt / (run ? 190f : 800f)));
            float hydWant = run ? Ambient + 24f + 40f * hydLoad + 6f * load : Ambient;
            hyd += (hydWant - hyd) * (1f - Mathf.Exp(-dt / (run ? 420f : 1300f)));
            if (run) hours += hoursPerSec * dt;
        }
    }

    public enum MachineKind { Excavator, Dozer, Loader, Grader, Truck, Other }
    public enum WorkMode { Eco, Standard, Power }

    /// <summary>
    /// The settings a machine's cab screen changes: how quick each of its functions is for the stick or key travel
    /// (sensitivity), and its work mode (Eco: the hydraulics a little slower for less fuel, Power: a little quicker for more).
    /// Kept per kind of machine between sessions, like the other settings.
    /// </summary>
    public static class CabTuning
    {
        public static MachineKind KindOf(VehicleBase v) =>
            v is MiniExcavator ? MachineKind.Excavator : v is Bulldozer ? MachineKind.Dozer : v is FrontLoader ? MachineKind.Loader :
            v is MotorGrader ? MachineKind.Grader : v is DumpPickup || v is SemiTruck ? MachineKind.Truck : MachineKind.Other;

        static readonly Dictionary<string, float> cache = new();
        static float Get(string key, float def) { if (!cache.TryGetValue(key, out float v)) cache[key] = v = PlayerPrefs.GetFloat(key, def); return v; }
        static void Set(string key, float v) { cache[key] = v; PlayerPrefs.SetFloat(key, v); }

        public static float DozerBlade { get => Get("set.dzBlade", 1f); set => Set("set.dzBlade", Mathf.Clamp(value, 0.25f, 2f)); }
        public static float LoaderArms { get => Get("set.ldArms", 1f); set => Set("set.ldArms", Mathf.Clamp(value, 0.25f, 2f)); }
        public static float LoaderBucket { get => Get("set.ldBucket", 1f); set => Set("set.ldBucket", Mathf.Clamp(value, 0.25f, 2f)); }
        public static float GraderBlade { get => Get("set.grBlade", 1f); set => Set("set.grBlade", Mathf.Clamp(value, 0.25f, 2f)); }
        public static float TruckSteer { get => Get("set.tkSteer", 1f); set => Set("set.tkSteer", Mathf.Clamp(value, 0.25f, 2f)); }
        public static float TruckHoist { get => Get("set.tkHoist", 1f); set => Set("set.tkHoist", Mathf.Clamp(value, 0.25f, 2f)); }
        public static bool RearCamera { get => Get("set.rearCam", 1f) > 0.5f; set => Set("set.rearCam", value ? 1f : 0f); }
        /// <summary>An excavator's 360 (bird's-eye) view beside the rear camera on its screen.</summary>
        public static bool TopView { get => Get("set.topCam", 1f) > 0.5f; set => Set("set.topCam", value ? 1f : 0f); }

        public static WorkMode Mode(MachineKind k) => (WorkMode)Mathf.Clamp(Mathf.RoundToInt(Get("set.mode." + k, 1f)), 0, 2);
        public static void SetMode(MachineKind k, WorkMode m) => Set("set.mode." + k, (int)m);
        public static WorkMode Mode(VehicleBase v) => Mode(KindOf(v));
        /// <summary>The work mode's hydraulic speed (Standard 1).</summary>
        public static float Speed(VehicleBase v) => Mode(v) switch { WorkMode.Eco => 0.85f, WorkMode.Power => 1.12f, _ => 1f };
        /// <summary>The work mode's fuel burn (Standard 1).</summary>
        public static float Fuel(VehicleBase v) => Mode(v) switch { WorkMode.Eco => 0.78f, WorkMode.Power => 1.15f, _ => 1f };

        /// <summary>One adjustable line on the screen.</summary>
        public class Knob
        {
            public string label; public System.Func<string> show; public System.Action<int> step;
        }

        static Knob Sens(string label, System.Func<float> get, System.Action<float> set) => new Knob
        {
            label = label, show = () => $"{get() * 100f:0}%",
            step = d => set(Mathf.Clamp(Mathf.Round((get() + d * 0.05f) * 20f) / 20f, 0.25f, 2f)),
        };

        static Knob Res(string label, System.Func<float> get, System.Action<float> set) => new Knob
        {
            label = label, show = () => $"{get() * 100f:0}%",
            step = d => set(Mathf.Clamp(Mathf.Round((get() + d * 0.05f) * 20f) / 20f, 0f, 2f)),
        };

        public static List<Knob> Sensitivity(VehicleBase v)
        {
            var l = new List<Knob>();
            switch (KindOf(v))
            {
                case MachineKind.Excavator:
                    l.Add(Sens("Swing", () => GameSettings.ExSwingSens, x => GameSettings.ExSwingSens = x));
                    l.Add(Sens("Boom", () => GameSettings.ExBoomSens, x => GameSettings.ExBoomSens = x));
                    l.Add(Sens("Stick", () => GameSettings.ExStickSens, x => GameSettings.ExStickSens = x));
                    l.Add(Sens("Bucket", () => GameSettings.ExBucketSens, x => GameSettings.ExBucketSens = x));
                    // (how hard the dirt holds each one back: 0% none .. 200%)
                    l.Add(Res("Swing resistance", () => GameSettings.ExSwingResist, x => GameSettings.ExSwingResist = x));
                    l.Add(Res("Boom resistance", () => GameSettings.ExBoomResist, x => GameSettings.ExBoomResist = x));
                    l.Add(Res("Stick resistance", () => GameSettings.ExStickResist, x => GameSettings.ExStickResist = x));
                    l.Add(Res("Curl resistance", () => GameSettings.ExBucketResist, x => GameSettings.ExBucketResist = x));
                    l.Add(Res("Full bucket resistance", () => GameSettings.ExFullResist, x => GameSettings.ExFullResist = x));
                    break;
                case MachineKind.Dozer: l.Add(Sens("Blade and ripper", () => DozerBlade, x => DozerBlade = x)); break;
                case MachineKind.Loader:
                    l.Add(Sens("Lift arms", () => LoaderArms, x => LoaderArms = x));
                    l.Add(Sens("Bucket", () => LoaderBucket, x => LoaderBucket = x));
                    break;
                case MachineKind.Grader: l.Add(Sens("Blade", () => GraderBlade, x => GraderBlade = x)); break;
                case MachineKind.Truck:
                    l.Add(Sens("Steering", () => TruckSteer, x => TruckSteer = x));
                    if (v is DumpPickup) l.Add(Sens("Dump box", () => TruckHoist, x => TruckHoist = x));
                    break;
            }
            l.Add(Sens("Look (mouse)", () => GameSettings.MouseSensitivity / 2f, x => GameSettings.MouseSensitivity = x * 2f));
            return l;
        }

        public static List<Knob> Modes(VehicleBase v)
        {
            var k = KindOf(v);
            var l = new List<Knob>();
            if (k != MachineKind.Other)
                l.Add(new Knob
                {
                    label = "Work mode", show = () => Mode(k) switch { WorkMode.Eco => "ECO", WorkMode.Power => "POWER", _ => "STANDARD" },
                    step = d => SetMode(k, (WorkMode)(((int)Mode(k) + d + 3) % 3)),
                });
            if (k == MachineKind.Excavator)
                l.Add(new Knob
                {
                    label = "Controls", show = () => GameSettings.ExcavatorControls == ExcavatorControlMode.Realistic ? "REALISTIC" : "SIMPLIFIED",
                    step = d => GameSettings.ExcavatorControls = GameSettings.ExcavatorControls == ExcavatorControlMode.Realistic ? ExcavatorControlMode.Simplified : ExcavatorControlMode.Realistic,
                });
            if (v is DumpPickup pk && pk.tailgate != null && !(v is MixerTruck))
                l.Add(new Knob
                {
                    label = "Tailgate chains", show = () => pk.GateName,
                    step = d => pk.gateSetting = (pk.gateSetting + d + DumpPickup.GateSettings.Length) % DumpPickup.GateSettings.Length,
                });
            if (v is MiniExcavator)
                l.Add(new Knob { label = "360 view", show = () => TopView ? "ON" : "OFF", step = d => TopView = !TopView });
            l.Add(new Knob { label = "Rear camera", show = () => RearCamera ? "ON" : "OFF", step = d => RearCamera = !RearCamera });
            return l;
        }
    }

    /// <summary>
    /// The little screen in a machine's cab. Driving, it shows the rear camera (what's behind you) with the gauges along
    /// the bottom. Press the cab screen key (Tab, or hold R3 on a controller) and the driver looks down at it, the view
    /// closes in on it, and you work it with the mouse (a pointer on the screen, click / scroll) or the keys / D-pad
    /// (up and down choose a line, left and right change it, Q / E or LB / RB the page): the stats, the sensitivity of
    /// each of the machine's functions, and its modes. The same key, Backspace, right-click or B looks back up.
    /// </summary>
    public class CabScreen : MonoBehaviour
    {
        /// <summary>The screen being worked right now (null: none).</summary>
        public static CabScreen Open { get; private set; }
        public static bool IsOpen => Open != null;

        public VehicleBase vehicle;
        /// <summary>The screen's face (its +z points away from the driver), and its size in metres.</summary>
        public Transform face;
        public Vector2 size;
        public int page;      // 0 stats, 1 sensitivity, 2 mode
        public int sel;
        public Camera rearCam;
        public RenderTexture rearTex;
        /// <summary>Frames the rear camera has drawn (for the tests).</summary>
        public int RearFrames { get; private set; }
        /// <summary>(excavators) the 360 view: a camera straight down over the house, the cab's way up the picture.</summary>
        public Camera topCam;
        public RenderTexture topTex;
        /// <summary>Frames the 360 view has drawn (for the tests).</summary>
        public int TopFrames { get; private set; }
        /// <summary>The text on the screen right now (for the tests).</summary>
        public string Shown
        {
            get
            {
                if (header == null) return "";
                var sb = new System.Text.StringBuilder(header.text).Append("  ").Append(tabs.text).Append('\n');
                for (int i = 0; i < Rows; i++) if (rowL[i].enabled) sb.Append(rowL[i].text).Append(' ').Append(rowV[i].text).Append('\n');
                return sb.Append(foot.text).ToString();
            }
        }

        static readonly string[] Pages = { "STATS", "SENSITIVITY", "MODE" };
        const float W = 800f;
        Canvas canvas; RectTransform cRect;
        Text header, tabs, foot, strip; RawImage rear, top; Image bg, hi, pointer;
        /// <summary>How wide the 360 view is on the screen, beside the rear camera (canvas units).</summary>
        const float TopW = 360f;
        const int Rows = 8;
        readonly Text[] rowL = new Text[Rows], rowV = new Text[Rows];
        float H;
        Vector2 cursor = new(400f, 200f);
        bool wasCab, cabAtPress; float r3Held; float openBlend;
        List<CabTuning.Knob> knobs = new();
        static Font font;

        // ------------------------------------------------------------------ where the screen goes

        /// <summary>The machine's screen (made the first time).</summary>
        /// <summary>(tests) how far to the right of the seat the boom's foot is (m; excavators).</summary>
        public float BoomSide { get; private set; }

        public static CabScreen For(VehicleBase v)
        {
            if (v == null) return null;
            var s = v.GetComponent<CabScreen>();
            if (s == null) { s = v.gameObject.AddComponent<CabScreen>(); s.vehicle = v; s.Build(); }
            return s;
        }

        void Build()
        {
            var cc = vehicle.GetComponentInChildren<CabControls>(true);
            // (Nov 27 2026, "the 5 t's arm blocks the screen") from the driver's eye, the cab view's seat: the cab controls' origin isn't always
            // where the driver sits (on the 5 t it's outside the cab beside the boom, and the screen hung out there)
            Transform seat = vehicle.vehicleCamera != null ? vehicle.vehicleCamera.seat : null;
            Transform at = seat != null ? seat : cc != null ? cc.transform : vehicle.transform;
            Vector3 pos; Quaternion rot; bool backing;
            if (cc != null && cc.leftLever != null) { pos = new Vector3(0.36f, -0.3f, 0.42f); rot = Quaternion.Euler(-15f, -25f, 0f); size = new Vector2(0.2f, 0.14f); backing = false; }      // the excavator's monitor on its post
            else if (cc != null && cc.leftPedal != null && cc.wheel == null) { pos = new Vector3(0f, -0.44f, 0.55f); rot = Quaternion.Euler(-20f, 0f, 0f); size = new Vector2(0.22f, 0.12f); backing = false; } // the dozer's / grader's dash screen
            else if (cc != null && cc.wheel != null) { pos = new Vector3(0.34f, -0.36f, 0.53f); rot = Quaternion.Euler(-18f, -20f, 0f); size = new Vector2(0.2f, 0.125f); backing = true; }  // a truck: on the dash, right of the wheel
            else { pos = new Vector3(0.28f, -0.34f, 0.36f); rot = Quaternion.Euler(-15f, -28f, 0f); size = new Vector2(0.18f, 0.115f); backing = true; }                            // a loader / skid steer: on the right-hand post
            // (Nov 27 2026, "the 5 t's arm blocks the screen") on a machine whose boom comes up right beside the cab on the screen's side (the
            // compacts: the boom's foot is within a metre or so of the seat), the screen goes on the front-left post instead, clear of the arm
            if (vehicle is MiniExcavator mx && mx.boomPivot != null && at != null)
            {
                Vector3 bl = at.InverseTransformPoint(mx.boomPivot.position);
                if (bl.x > -0.2f && bl.x < 1.4f) pos.x = -Mathf.Abs(pos.x) * 0.9f;
                BoomSide = bl.x;
            }
            var mount = new GameObject("Cab Screen").transform;
            mount.SetParent(at, false);
            // turned to face the driver's eye (the interior's origin), upright; in its own housing over the panel the cab came with
            if (cc != null) rot = Quaternion.LookRotation(pos.normalized, Vector3.up);
            backing = true;
            mount.localPosition = pos; mount.localRotation = rot;
            if (backing)
            {
                var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(box.GetComponent<Collider>());
                box.name = "Screen Housing";
                box.transform.SetParent(mount, false);
                box.transform.localPosition = new Vector3(0f, 0f, 0.015f);
                box.transform.localScale = new Vector3(size.x + 0.025f, size.y + 0.025f, 0.03f);
                // (Nov 29 2026, "fix the purple outline of the screen, make it so that its black and make sure it fits on the dash") its own
                // black plastic, always: borrowed from the cab's panel it was sometimes the default material, which the game hasn't got (purple)
                Material dark = HousingBlack();
                box.GetComponent<MeshRenderer>().sharedMaterial = dark;
                var arm = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(arm.GetComponent<Collider>());
                arm.name = "Screen Arm";
                arm.transform.SetParent(mount, false);
                arm.transform.localPosition = new Vector3(0f, -size.y * 0.5f - 0.04f, 0.03f);
                arm.transform.localScale = new Vector3(0.03f, 0.08f, 0.03f);
                arm.GetComponent<MeshRenderer>().sharedMaterial = dark;
                // (and a little black pod it stands on, set down on the dash, so it doesn't float)
                var pod = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(pod.GetComponent<Collider>());
                pod.name = "Screen Pod";
                pod.transform.SetParent(mount, false);
                pod.transform.localPosition = new Vector3(0f, -size.y * 0.5f - 0.1f, 0.04f);
                pod.transform.localScale = new Vector3(size.x * 0.75f, 0.05f, 0.12f);
                pod.GetComponent<MeshRenderer>().sharedMaterial = dark;
            }
            face = new GameObject("Screen Face").transform;
            face.SetParent(mount, false);
            face.localPosition = new Vector3(0f, 0f, -0.002f);
            BuildCanvas();
            BuildRearCamera();
        }

        static Material housingBlack;
        static Material HousingBlack()
        {
            if (housingBlack != null) return housingBlack;
            var sh = Shader.Find("HDRP/Lit") ?? Shader.Find("Standard");
            housingBlack = new Material(sh) { name = "Cab screen housing" };
            housingBlack.color = new Color(0.025f, 0.025f, 0.028f);
            if (housingBlack.HasProperty("_BaseColor")) housingBlack.SetColor("_BaseColor", new Color(0.025f, 0.025f, 0.028f));
            if (housingBlack.HasProperty("_Smoothness")) housingBlack.SetFloat("_Smoothness", 0.35f);
            return housingBlack;
        }

        void BuildCanvas()
        {
            if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            H = W * size.y / size.x;
            var go = new GameObject("Canvas", typeof(RectTransform));
            go.transform.SetParent(face, false);
            canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            var scaler = go.AddComponent<CanvasScaler>(); scaler.dynamicPixelsPerUnit = 2f;
            cRect = (RectTransform)go.transform;
            cRect.sizeDelta = new Vector2(W, H);
            cRect.localScale = Vector3.one * (size.x / W);
            bg = Img("Background", new Color(0.02f, 0.03f, 0.05f), 0f, 0f, W, H);
            rear = new GameObject("Rear Camera", typeof(RectTransform)).AddComponent<RawImage>();
            Place(rear.rectTransform, 0f, 0f, W, H);
            rear.uvRect = new Rect(1f, 0f, -1f, 1f); // a backup camera's picture is mirrored, like a mirror
            rear.color = Color.white;
            top = new GameObject("360 View", typeof(RectTransform)).AddComponent<RawImage>();
            Place(top.rectTransform, 0f, 0f, TopW, H);
            top.color = Color.white; top.enabled = false;
            hi = Img("Selected", new Color(0.95f, 0.62f, 0.1f, 0.28f), 0f, 0f, W, 10f);
            header = Txt("Header", 25, TextAnchor.MiddleLeft, 18f, H - 64f, W - 36f - TabsW, 58f);
            tabs = Txt("Pages", 29, TextAnchor.MiddleRight, W - 18f - TabsW, H - 64f, TabsW, 58f);
            // the lines: a label on the left, its value in a column of its own
            LineH = Mathf.Min(46f, (BodyTop - 50f) / 7f);
            for (int i = 0; i < Rows; i++)
            {
                float y = BodyTop - (i + 1) * LineH;
                rowL[i] = Txt("Label " + i, 31, TextAnchor.MiddleLeft, 30f, y, 360f, LineH);
                rowV[i] = Txt("Value " + i, 31, TextAnchor.MiddleLeft, 400f, y, W - 420f, LineH);
            }
            foot = Txt("Footer", 22, TextAnchor.MiddleCenter, 10f, 6f, W - 20f, 40f);
            strip = Txt("Gauges", 26, TextAnchor.MiddleLeft, 14f, 4f, W - 28f, 44f);
            pointer = Img("Pointer", new Color(1f, 1f, 1f, 0.9f), 0f, 0f, 14f, 14f);
        }

        Image Img(string n, Color c, float x, float y, float w, float h)
        {
            var i = new GameObject(n, typeof(RectTransform)).AddComponent<Image>();
            Place(i.rectTransform, x, y, w, h); i.color = c; i.raycastTarget = false; return i;
        }
        Text Txt(string n, int sizePx, TextAnchor a, float x, float y, float w, float h)
        {
            var t = new GameObject(n, typeof(RectTransform)).AddComponent<Text>();
            Place(t.rectTransform, x, y, w, h);
            t.font = font; t.fontSize = sizePx; t.alignment = a; t.color = new Color(0.86f, 0.93f, 0.9f); t.supportRichText = true;
            t.horizontalOverflow = HorizontalWrapMode.Overflow; t.verticalOverflow = VerticalWrapMode.Overflow; t.raycastTarget = false;
            return t;
        }
        /// <summary>A rectangle on the screen, from its bottom left corner (canvas units).</summary>
        void Place(RectTransform r, float x, float y, float w, float h)
        {
            r.SetParent(cRect, false);
            r.anchorMin = r.anchorMax = Vector2.zero; r.pivot = Vector2.zero;
            r.anchoredPosition = new Vector2(x, y); r.sizeDelta = new Vector2(w, h);
        }

        void BuildRearCamera()
        {
            // on the back of the machine, high up, looking back and down. An excavator's is on its counterweight (it swings with the house)
            var cc = vehicle.GetComponentInChildren<CabControls>(true);
            Transform parent = cc != null && cc.leftLever != null && cc.transform.parent != null ? cc.transform.parent : vehicle.transform;
            bool any = false; Vector3 lo = Vector3.zero, hi3 = Vector3.zero;
            foreach (var r in vehicle.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (parent != vehicle.transform && !r.transform.IsChildOf(parent)) continue;
                var b = r.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var c = parent.InverseTransformPoint(new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z));
                    if (!any) { lo = hi3 = c; any = true; } else { lo = Vector3.Min(lo, c); hi3 = Vector3.Max(hi3, c); }
                }
            }
            var go = new GameObject("Rear Camera");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0f, Mathf.Lerp(lo.y, hi3.y, 0.62f), lo.z - 0.05f);
            go.transform.localRotation = Quaternion.Euler(28f, 180f, 0f);
            rearCam = go.AddComponent<Camera>();
            rearCam.enabled = false;
            rearCam.fieldOfView = 95f; rearCam.nearClipPlane = 0.08f; rearCam.farClipPlane = 250f;
            rearTex = new RenderTexture(448, 252, 24, RenderTextureFormat.ARGB32) { name = "Rear Camera" };
            rearCam.targetTexture = rearTex;
            try
            {
                var hd = go.AddComponent<HDAdditionalCameraData>();
                hd.customRenderingSettings = true;
                foreach (var f in new[] { FrameSettingsField.Volumetrics, FrameSettingsField.SSR, FrameSettingsField.SSAO, FrameSettingsField.ContactShadows,
                                          FrameSettingsField.MotionVectors, FrameSettingsField.SSGI, FrameSettingsField.Decals, FrameSettingsField.TransparentObjects,
                                          FrameSettingsField.ScreenSpaceShadows, FrameSettingsField.SubsurfaceScattering })
                {
                    hd.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)f] = true;
                    hd.renderingPathCustomFrameSettings.SetEnabled(f, false);
                }
                // (Dec 8 2026, "i still drop to 20 fps when digging or dozing solo") no shadow maps of its own: each picture drew the sun's
                // shadows over its whole view again (most of its 3-4 ms), for a picture a few hundred pixels across
                if (!CamShadows) { hd.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)FrameSettingsField.ShadowMaps] = true; hd.renderingPathCustomFrameSettings.SetEnabled(FrameSettingsField.ShadowMaps, false); }
            }
            catch (System.Exception e) { Debug.LogWarning("rear camera frame settings: " + e.Message); }
            rear.texture = rearTex;
            if (vehicle is MiniExcavator) BuildTopCamera(parent, lo);
        }

        /// <summary>
        /// (Dec 2026, "I want a 360 top down view like the new trucks have for the excavators on the screen aswell") a bird's-eye view, as on
        /// a new machine with cameras all round: straight down from over the house, the way the cab faces up the picture, the machine in the
        /// middle with the ground a couple of metres out all round it, past the counterweight's swing.
        /// </summary>
        void BuildTopCamera(Transform house, Vector3 houseLo)
        {
            float aspect = TopW / H;
            float k = vehicle is MiniExcavator mx ? Mathf.Max(0.5f, mx.sizeScale) : 1f;
            // round the swing centre: the tracks' ends and sides, and the back of the house (the counterweight's swing)
            float reach = -houseLo.z;
            var hull = vehicle.GetComponent<BoxCollider>();
            if (hull != null)
            {
                Vector3 hs = Vector3.Scale(hull.size, vehicle.transform.lossyScale) * 0.5f, hc = Vector3.Scale(hull.center, vehicle.transform.lossyScale);
                reach = Mathf.Max(reach, Mathf.Min(hs.z, Mathf.Abs(hc.z) + hs.z), hs.x);
            }
            reach = Mathf.Max(reach, 1.2f * k);
            // (the machine big in the picture: a couple of metres of ground ahead and behind, a metre or so past the counterweight's swing at the sides)
            float halfH = Mathf.Max(reach + 2f * k, (reach + 0.8f * k) / aspect);
            float topY = 0f;
            foreach (var r in vehicle.GetComponentsInChildren<MeshRenderer>(true)) { var b = r.bounds; if (b.size.magnitude < 40f) topY = Mathf.Max(topY, house.InverseTransformPoint(b.max).y); }
            var go = new GameObject("360 Camera");
            go.transform.SetParent(house, false);
            go.transform.localPosition = new Vector3(0f, topY + 8f, 0f);
            go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);   // looking straight down, the house's forward up the picture
            topCam = go.AddComponent<Camera>();
            topCam.enabled = false;
            topCam.orthographic = true; topCam.orthographicSize = halfH;
            topCam.nearClipPlane = 0.3f; topCam.farClipPlane = topY + 8f + 60f;
            topTex = new RenderTexture(Mathf.RoundToInt(448f * aspect), 448, 24, RenderTextureFormat.ARGB32) { name = "360 View" };
            topCam.targetTexture = topTex;
            try
            {
                var hd = go.AddComponent<HDAdditionalCameraData>();
                hd.customRenderingSettings = true;
                foreach (var f in new[] { FrameSettingsField.Volumetrics, FrameSettingsField.SSR, FrameSettingsField.SSAO, FrameSettingsField.ContactShadows,
                                          FrameSettingsField.MotionVectors, FrameSettingsField.SSGI, FrameSettingsField.Decals, FrameSettingsField.TransparentObjects,
                                          FrameSettingsField.ScreenSpaceShadows, FrameSettingsField.SubsurfaceScattering, FrameSettingsField.AtmosphericScattering })
                {
                    hd.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)f] = true;
                    hd.renderingPathCustomFrameSettings.SetEnabled(f, false);
                }
                // (Dec 8 2026, "i still drop to 20 fps when digging or dozing solo") no shadow maps of its own: each picture drew the sun's
                // shadows over its whole view again (most of its 3-4 ms), for a picture a few hundred pixels across
                if (!CamShadows) { hd.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)FrameSettingsField.ShadowMaps] = true; hd.renderingPathCustomFrameSettings.SetEnabled(FrameSettingsField.ShadowMaps, false); }
            }
            catch (System.Exception e) { Debug.LogWarning("360 camera frame settings: " + e.Message); }
            top.texture = topTex;
        }

        void OnDestroy()
        {
            if (Open == this) Close();
            if (rearTex != null) { rearTex.Release(); Destroy(rearTex); }
            if (topTex != null) { topTex.Release(); Destroy(topTex); }
        }

        // ------------------------------------------------------------------ using it

        /// <summary>Tests: the screen runs as if the player were sitting in the machine.</summary>
        public bool testDrive;
        bool LocalDriving => vehicle != null && ((vehicle.Occupied && !vehicle.NetRemote) || testDrive);

        void OpenIt()
        {
            if (Open != null && Open != this) Open.Close();
            Open = this;
            var vc = vehicle.vehicleCamera;
            wasCab = vc != null && vc.CabView;
            if (vc != null) vc.SetCabView(true);
            Controls.ScreenHeld = true;   // (the machine's own controls let go while you're at the screen)
            sel = Mathf.Clamp(sel, 0, 99);
            cursor = new Vector2(W * 0.5f, H * 0.5f);
            RefreshKnobs();
        }

        public void Close()
        {
            if (Open != this) return;
            Open = null;
            Controls.ScreenHeld = false;
            var vc = vehicle != null ? vehicle.vehicleCamera : null;
            if (vc != null && !wasCab) vc.SetCabView(false);
        }

        void RefreshKnobs() => knobs = page == 1 ? CabTuning.Sensitivity(vehicle) : page == 2 ? CabTuning.Modes(vehicle) : new List<CabTuning.Knob>();

        /// <summary>The tests: work the screen as a player would (open it, a page, a line, a step).</summary>
        public void TestOpen(bool on) { if (on) OpenIt(); else Close(); }
        public void TestPick(int pg, int line, int step) { page = pg; RefreshKnobs(); sel = line; if (step != 0 && sel < knobs.Count) knobs[sel].step(step); Draw(); }

        void Update()
        {
            if (vehicle == null) { Destroy(this); return; }
            bool driving = LocalDriving;
            var ui = GameUI.Instance;
            bool menu = ui != null && ui.BlocksGameplay;
            if (Open == this && (!driving || menu)) Close();
            if (driving && !menu)
            {
                var kb = Keyboard.current; var gp = Gamepad.current;
                bool key = kb != null && kb.tabKey.wasPressedThisFrame && !kb.shiftKey.isPressed;
                // a controller: hold R3 (a tap is the cab view: the view it was in when R3 went down is the one to go back to)
                bool padOpen = false;
                if (gp != null && gp.rightStickButton.wasPressedThisFrame && vehicle.vehicleCamera != null) cabAtPress = vehicle.vehicleCamera.CabView;
                if (gp != null && gp.rightStickButton.isPressed) { r3Held += Time.unscaledDeltaTime; if (r3Held > 0.45f && r3Held - Time.unscaledDeltaTime <= 0.45f) { key = true; padOpen = Open != this; } }
                else r3Held = 0f;
                if (Open == this)
                {
                    bool back = key || (kb != null && (kb.backspaceKey.wasPressedThisFrame || kb.escapeKey.wasPressedThisFrame)) || (Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame) || (gp != null && gp.buttonEast.wasPressedThisFrame);
                    if (back) Close(); else Work(kb, gp);
                }
                else if (key) { OpenIt(); if (padOpen) wasCab = cabAtPress; }
            }
            openBlend = Mathf.MoveTowards(openBlend, Open == this ? 1f : 0f, Time.unscaledDeltaTime * 3.5f);
            if (vehicle.vehicleCamera != null && driving) vehicle.vehicleCamera.Focus(face, size, Mathf.SmoothStep(0f, 1f, openBlend));
            Draw();
        }

        void Work(Keyboard kb, Gamepad gp)
        {
            int dy = 0, dx = 0, dp = 0;
            if (kb != null)
            {
                if (kb.upArrowKey.wasPressedThisFrame || kb.wKey.wasPressedThisFrame) dy--;
                if (kb.downArrowKey.wasPressedThisFrame || kb.sKey.wasPressedThisFrame) dy++;
                if (kb.leftArrowKey.wasPressedThisFrame || kb.aKey.wasPressedThisFrame) dx--;
                if (kb.rightArrowKey.wasPressedThisFrame || kb.dKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame) dx++;
                if (kb.qKey.wasPressedThisFrame || kb.pageUpKey.wasPressedThisFrame) dp--;
                if (kb.eKey.wasPressedThisFrame || kb.pageDownKey.wasPressedThisFrame) dp++;
                if (kb.digit1Key.wasPressedThisFrame) { page = 0; RefreshKnobs(); }
                if (kb.digit2Key.wasPressedThisFrame) { page = 1; RefreshKnobs(); }
                if (kb.digit3Key.wasPressedThisFrame) { page = 2; RefreshKnobs(); }
            }
            if (gp != null)
            {
                if (gp.dpad.up.wasPressedThisFrame) dy--;
                if (gp.dpad.down.wasPressedThisFrame) dy++;
                if (gp.dpad.left.wasPressedThisFrame) dx--;
                if (gp.dpad.right.wasPressedThisFrame || gp.buttonSouth.wasPressedThisFrame) dx++;
                if (gp.leftShoulder.wasPressedThisFrame) dp--;
                if (gp.rightShoulder.wasPressedThisFrame) dp++;
                // the left stick moves the pointer
                Vector2 st = gp.leftStick.ReadValue();
                if (st.sqrMagnitude > 0.04f) cursor += st * W * 0.6f * Time.unscaledDeltaTime;
            }
            if (dp != 0) { page = (page + dp + Pages.Length) % Pages.Length; sel = 0; RefreshKnobs(); }
            if (knobs.Count > 0)
            {
                sel = Mathf.Clamp(sel + dy, 0, knobs.Count - 1);
                if (dx != 0) knobs[sel].step(dx);
            }
            // the mouse: a pointer on the screen; click a page's name to go to it, a line's left half to lower it and right half to raise it, or scroll on it
            var m = Mouse.current;
            if (m != null)
            {
                cursor += m.delta.ReadValue() * 1.4f;
                cursor = new Vector2(Mathf.Clamp(cursor.x, 0f, W), Mathf.Clamp(cursor.y, 0f, H));
                int line = LineAt(cursor.y);
                if (line >= 0 && line < knobs.Count && Mathf.Abs(m.delta.ReadValue().y) > 0.5f) sel = line;
                bool click = m.leftButton.wasPressedThisFrame;
                float sc = m.scroll.ReadValue().y;
                if (click && cursor.y > H - 64f) { int pg = Mathf.Clamp(Mathf.FloorToInt((cursor.x - TabX0) / TabW), -1, Pages.Length - 1); if (pg >= 0) { page = pg; sel = 0; RefreshKnobs(); } }
                else if (line >= 0 && line < knobs.Count && (click || Mathf.Abs(sc) > 0.01f))
                {
                    sel = line;
                    int d = Mathf.Abs(sc) > 0.01f ? (sc > 0f ? 1 : -1) : (cursor.x < W * 0.62f ? -1 : 1);
                    knobs[sel].step(d);
                }
            }
            cursor = new Vector2(Mathf.Clamp(cursor.x, 0f, W), Mathf.Clamp(cursor.y, 0f, H));
        }

        // the page names along the top right: three of TabW each
        const float TabsW = 420f, TabW = TabsW / 3f;
        static float TabX0 => W - 18f - TabsW;
        float LineH = 46f;
        float BodyTop => H - 86f;
        int LineAt(float y) => Mathf.FloorToInt((BodyTop - y) / LineH);

        // ------------------------------------------------------------------ drawing it

        /// <summary>How many times a second the rear camera and the 360 view are each drawn.</summary>
        public static float CamRate = 12f;
        /// <summary>(Dec 12 2026, the frame rate wanted at 60 and over) true: under 60 frames a second each cab camera's picture is drawn
        /// SlowRate times a second, not CamRate (each is a whole drawing of the world, 3-6 ms of the frame). Off unless CAB_SLOW=1 (the
        /// player hasn't said yet whether a choppier cab screen is worth it).</summary>
        public static bool SlowWhenBusy = System.Environment.GetEnvironmentVariable("CAB_SLOW") == "1";
        public static float SlowRate = 6f;
        static float smoothDt = 1f / 60f; static int smoothFrame = -1;
        static float CamRateNow()
        {
            if (smoothFrame != Time.frameCount) { smoothFrame = Time.frameCount; smoothDt = Mathf.Lerp(smoothDt, Mathf.Min(Time.unscaledDeltaTime, 0.2f), 0.05f); }
            return SlowWhenBusy && smoothDt > 1f / 60f ? Mathf.Min(SlowRate, CamRate) : CamRate;
        }
        /// <summary>(tests) true: the cab's camera pictures draw shadows (the old way).</summary>
        public static bool CamShadows = false;
        /// <summary>(tests) false: drawn whether or not the screen is in your view (the way before).</summary>
        public static bool CamsOnlySeen = true;
        static int camFrame = -1; float rearDue, topDue;
        static readonly Vector3[] seenCorners = new Vector3[4];
        /// <summary>Is any of the screen in the picture you're looking at (a corner or its middle)?</summary>
        bool ScreenSeen()
        {
            if (!CamsOnlySeen || cRect == null) return true;
            var c = FPSBase.Mining.TuftRenderer.ActiveCamera();
            if (c == null) return true;
            cRect.GetWorldCorners(seenCorners);
            Vector3 mid = (seenCorners[0] + seenCorners[2]) * 0.5f;
            for (int i = 0; i < 5; i++)
            {
                Vector3 v = c.WorldToViewportPoint(i < 4 ? seenCorners[i] : mid);
                if (v.z > 0f && v.x > -0.05f && v.x < 1.05f && v.y > -0.05f && v.y < 1.05f) return true;
            }
            return false;
        }

        float drawAt = -1f;
        void Draw()
        {
            if (canvas == null) return;
            var g = vehicle.Gauges;
            bool live = LocalDriving;
            bool power = live && (g.running || vehicle.HasFuel);
            bool open = Open == this;
            // the rear camera: only while you're driving it and the screen can be seen (the cab view, or working the screen)
            var vc = vehicle.vehicleCamera;
            bool showRear = power && !open && CabTuning.RearCamera && vc != null && vc.CabView;
            // (Dec 4 2026, "render them by time ... never render both in the same frame ... skip them when the screen is out of view")
            // each picture is a whole drawing of the world (3-4 ms): CamRate times a second each, whatever the frame rate (every 3rd
            // frame was 30-50 a second each), one camera a frame between every cab screen there is, and none while the screen itself
            // isn't in your view
            bool camSeen = power && !open && ScreenSeen(); float camNow = Time.unscaledTime;
            float rate = CamRateNow();
            // (the one that's waited longest goes first: at a low frame rate the rear camera took every frame and the 360 view never came)
            bool topFirst = topCam != null && CabTuning.TopView && vc != null && vc.CabView && topDue < rearDue;
            if (showRear && rearCam != null && camSeen && camNow >= rearDue && !topFirst && camFrame != Time.frameCount) { camFrame = Time.frameCount; rearDue = camNow + 1f / rate; rearCam.Render(); RearFrames++; }
            rear.enabled = showRear;
            if (topCam != null)
            {
                // (an excavator) the 360 view on the left, the rear camera beside it, each its own shape (the rear's picture trimmed at the sides)
                bool showTop = power && !open && CabTuning.TopView && vc != null && vc.CabView;
                if (showTop && camSeen && camNow >= topDue && camFrame != Time.frameCount) { camFrame = Time.frameCount; topDue = camNow + 1f / rate; topCam.Render(); TopFrames++; }
                top.enabled = showTop;
                float rx = showTop ? TopW : 0f;
                Place(top.rectTransform, showRear ? 0f : (W - TopW) * 0.5f, 0f, TopW, H);
                Place(rear.rectTransform, rx, 0f, W - rx, H);
                float uw = rearTex != null ? Mathf.Min(1f, (W - rx) / H / (rearTex.width / (float)rearTex.height)) : 1f;
                rear.uvRect = new Rect(0.5f + uw * 0.5f, 0f, -uw, 1f);
            }
            bg.color = power ? new Color(0.02f, 0.035f, 0.055f) : new Color(0.005f, 0.005f, 0.008f);
            strip.enabled = power && !open;
            header.enabled = tabs.enabled = foot.enabled = hi.enabled = pointer.enabled = open;
            for (int i = 0; i < Rows; i++) rowL[i].enabled = rowV[i].enabled = open;
            if (!power) return;
            if (!open)
            {
                if (Time.unscaledTime - drawAt < 0.25f) return;
                drawAt = Time.unscaledTime;
                strip.text = (topCam != null && CabTuning.TopView ? "<color=#f0a030>360</color>   " : "") + (CabTuning.RearCamera ? "<color=#f0a030>REAR</color>   " : "") +
                    $"{T(g.coolant)} coolant   {T(g.hyd)} hyd   {g.hours:0.0} h";
                return;
            }
            string nm = Short(vehicle.displayName);
            header.text = nm.Length > 22 ? nm.Substring(0, 21) + "." : nm;
            tabs.text = TabsText();
            int n = 0;
            void Row(string l, string v) { if (n >= Rows) return; rowL[n].text = l; rowV[n].text = v; n++; }
            if (page == 0)
            {
                Row("Engine", g.running ? $"<color=#7dff9a>RUNNING</color>   {g.rpm:0} rpm" : "<color=#ff8060>OFF</color>");
                Row("Coolant temp", Col(g.coolant, 98f, 104f));
                Row("Engine oil temp", Col(g.oil, 108f, 118f));
                Row("Hydraulic temp", Col(g.hyd, 75f, 85f));
                if (CabTuning.KindOf(vehicle) != MachineKind.Truck || vehicle is DumpPickup)
                    Row("Hydraulic load", $"{Bar(g.hydLoad)}  {g.hydLoad * 100f:0}%");
                Row("Fuel", $"{vehicle.FuelFraction * 100f:0}%   ({vehicle.fuel:0} L)");
                Row("Engine hours", $"{g.hours:0.0} h");
                hi.enabled = false;
            }
            else
            {
                for (int i = 0; i < knobs.Count; i++)
                    Row(knobs[i].label, i == sel ? $"<color=#f0a030><   {knobs[i].show()}   ></color>" : $"<   {knobs[i].show()}   >");
                if (knobs.Count == 0) Row("(nothing to set here)", "");
                hi.enabled = knobs.Count > 0;
                Place(hi.rectTransform, 14f, BodyTop - (sel + 1) * LineH, W - 28f, LineH);
            }
            for (int i = n; i < Rows; i++) { rowL[i].text = ""; rowV[i].text = ""; rowL[i].enabled = rowV[i].enabled = false; }
            foot.text = Gamepad.current != null ? "D-pad choose / change   LB RB page   B back" : "W S choose   A D change   Q E page   Tab back";
            Place(pointer.rectTransform, cursor.x - 7f, cursor.y - 7f, 14f, 14f);
        }

        string TabsText()
        {
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < Pages.Length; i++)
            {
                string n = i == 1 ? "SENS" : Pages[i];
                sb.Append(i == page ? $"<color=#f0a030>[{n}]</color>" : $" {n} ").Append("  ");
            }
            return sb.ToString();
        }

        static string Short(string n) => string.IsNullOrEmpty(n) ? "" : n.ToUpperInvariant();
        static string T(float c) => $"{c:0}°C";
        static string Col(float c, float warn, float hot) => c >= hot ? $"<color=#ff5040>{T(c)}  HOT</color>" : c >= warn ? $"<color=#ffc040>{T(c)}</color>" : c < 40f ? $"<color=#80b0ff>{T(c)}  cold</color>" : T(c);
        static string Bar(float x) { int n = Mathf.Clamp(Mathf.RoundToInt(x * 10f), 0, 10); return "[" + new string('|', n) + new string('.', 10 - n) + "]"; }
    }
}
