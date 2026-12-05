using System.Runtime.InteropServices;
using FPSBase.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace FPSBase.VR
{
    /// <summary>
    /// The game's menus and on-screen hints are drawn for a monitor (Unity's immediate-mode GUI). In VR they're drawn
    /// into a picture instead (VrGuiFirst / VrGuiLast round all the others) and shown on a screen floating in front of
    /// you: with a menu up it stands still in front of you, a metre and a half away, and the right hand points at it
    /// (the trigger clicks, the right stick scrolls, B goes back); in play it hangs further off and follows your look
    /// lazily, so the hints and messages are there without getting in the way. It's always drawn over the world
    /// (a cab's walls never hide it).
    /// </summary>
    public class VrPanel : MonoBehaviour
    {
        public static VrPanel Inst { get; private set; }
        /// <summary>The picture the menus are drawn into this frame (the monitor's size).</summary>
        public static RenderTexture Picture { get; private set; }
        /// <summary>(tests) the menus' picture is drawn into, though there's no headset (Vr.Fake does too).</summary>
        public static bool Capture => Vr.On;
        /// <summary>A menu is up: the panel stands still and is pointed at.</summary>
        public bool MenuMode { get; private set; }
        /// <summary>Where on the monitor the hand points (pixels from the bottom left), when it's on the panel.</summary>
        public static Vector2? PointerPx { get; private set; }

        Canvas canvas; RectTransform rect; RawImage image;
        bool placedForMenu;
        float pointDist;
        bool triggerWas;
        static RenderTexture prev;
        static Texture2D dot;

        void Awake()
        {
            Inst = this;
            var fgo = new GameObject("VR GUI first"); fgo.transform.SetParent(transform, false); fgo.AddComponent<VrGuiFirst>();
            var lgo = new GameObject("VR GUI last"); lgo.transform.SetParent(transform, false); lgo.AddComponent<VrGuiLast>();

            var go = new GameObject("VR Panel", typeof(RectTransform));
            go.transform.SetParent(transform, false);
            canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            rect = (RectTransform)go.transform;
            rect.sizeDelta = new Vector2(1000f, 1000f * 9f / 16f);
            image = new GameObject("Menus", typeof(RectTransform)).AddComponent<RawImage>();
            image.rectTransform.SetParent(rect, false);
            image.rectTransform.anchorMin = Vector2.zero; image.rectTransform.anchorMax = Vector2.one;
            image.rectTransform.offsetMin = image.rectTransform.offsetMax = Vector2.zero;
            image.raycastTarget = false;
            // drawn over everything, whatever's nearer (inside a cab its walls would hide it otherwise)
            var m = new Material(Shader.Find("UI/Default")) { name = "VR panel (over all)" };
            m.SetInt("unity_GUIZTestMode", (int)CompareFunction.Always);
            image.material = m;
        }

        void OnDestroy() { if (Inst == this) Inst = null; if (Picture != null) { Picture.Release(); Destroy(Picture); } }

        // ------------------------------------------------------------------ drawing the menus into the picture

        /// <summary>Before the first of the game's menus is drawn (each frame's repaint).</summary>
        public static void BeginGui()
        {
            if (!Capture) return;
            int w = Mathf.Max(64, Screen.width), h = Mathf.Max(64, Screen.height);
            if (Picture == null || Picture.width != w || Picture.height != h)
            {
                if (Picture != null) { Picture.Release(); Destroy(Picture); }
                Picture = new RenderTexture(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { name = "VR menus", useMipMap = true, autoGenerateMips = false };
                Picture.Create();
                if (Inst != null) Inst.image.texture = Picture;
            }
            prev = RenderTexture.active;
            RenderTexture.active = Picture;
            GL.Clear(false, true, new Color(0f, 0f, 0f, 0f));
        }

        /// <summary>After the last of them: the pointer dot, and back to the monitor.</summary>
        public static void EndGui()
        {
            if (!Capture || RenderTexture.active != Picture) return;
            if (PointerPx is Vector2 px && Inst != null && Inst.MenuMode)
            {
                if (dot == null) dot = Dot();
                GUI.DrawTexture(new Rect(px.x - 9f, Screen.height - px.y - 9f, 18f, 18f), dot);
            }
            RenderTexture.active = prev;
            // (softer far off: the headset sees it smaller than the monitor did)
            Picture.GenerateMips();
        }

        static Texture2D Dot()
        {
            var t = new Texture2D(32, 32, TextureFormat.RGBA32, false);
            for (int y = 0; y < 32; y++)
                for (int x = 0; x < 32; x++)
                {
                    float r = new Vector2(x - 15.5f, y - 15.5f).magnitude;
                    float a = Mathf.Clamp01(15.5f - r);
                    Color c = r < 11f ? new Color(1f, 0.68f, 0.2f, a) : new Color(0.05f, 0.05f, 0.05f, a);
                    t.SetPixel(x, y, c);
                }
            t.Apply();
            return t;
        }

        // ------------------------------------------------------------------ where the panel is

        void LateUpdate()
        {
            var rig = VrRig.Inst;
            if (rig == null) return;
            var ui = GameUI.Instance;
            bool menu = ui == null || ui.BlocksGameplay || FPSBase.UI.MenuScene.Showing;
            var head = rig.Head;
            var root = rig.transform;
            // the panel lives in the headset's space: in a cab it moves with the cab
            if (rect.parent != root) rect.SetParent(root, false);
            float aspect = Screen.height > 0 ? (float)Screen.width / Screen.height : 16f / 9f;
            rect.sizeDelta = new Vector2(1000f, 1000f / aspect);

            Vector3 hl = root.InverseTransformPoint(head.position);
            Vector3 fwd = root.InverseTransformDirection(head.forward); fwd.y = 0f;
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
            fwd.Normalize();
            if (menu)
            {
                // a menu: in front of you, still, 1.5 m off, 1.6 m wide (put back in front by both stick clicks)
                if (!MenuMode || !placedForMenu || VrPad.Recenter)
                {
                    rect.localPosition = hl + fwd * 1.5f + Vector3.down * 0.1f;
                    rect.localRotation = Quaternion.LookRotation(fwd);
                    rect.localScale = Vector3.one * (1.6f / 1000f);
                    placedForMenu = true;
                }
            }
            else
            {
                // in play: 2.4 m off, 2.6 m wide (about the view a monitor fills), a little low, catching up with your
                // look only when it's turned well away
                placedForMenu = false;
                Vector3 want = hl + fwd * 2.4f + Vector3.down * 0.15f;
                Vector3 now = rect.localPosition - hl; now.y = 0f;
                float off = Vector3.Angle(now, fwd);
                if (!MenuMode && off < 25f && (rect.localPosition - want).sqrMagnitude < 4f)
                {
                    rect.localPosition = new Vector3(rect.localPosition.x, want.y, rect.localPosition.z);
                }
                else
                {
                    float k = MenuMode ? 1f : 1f - Mathf.Exp(-Time.unscaledDeltaTime * 3f);
                    rect.localPosition = Vector3.Lerp(rect.localPosition, want, k);
                    rect.localRotation = Quaternion.Slerp(rect.localRotation, Quaternion.LookRotation(fwd), k);
                }
                rect.localScale = Vector3.one * (2.6f / 1000f);
            }
            MenuMode = menu;
            Point(rig);
        }

        // ------------------------------------------------------------------ pointing at it

        /// <summary>The right hand is pointing at the menu panel (how far off it is).</summary>
        public static bool Pointing(out float dist)
        {
            dist = Inst != null ? Inst.pointDist : 0f;
            return Inst != null && Inst.MenuMode && PointerPx.HasValue;
        }

        void Point(VrRig rig)
        {
            PointerPx = null;
            if (!MenuMode) { if (triggerWas) Click(false, default); triggerWas = false; return; }
            var ray = rig.AimRay();
            var plane = new Plane(-rect.forward, rect.position);
            if (!plane.Raycast(ray, out float t) || t <= 0f || t > 10f) { Release(); return; }
            Vector3 lp = rect.InverseTransformPoint(ray.GetPoint(t));
            Vector2 size = rect.sizeDelta;
            float u = lp.x / size.x + 0.5f, v = lp.y / size.y + 0.5f;
            if (u < 0f || u > 1f || v < 0f || v > 1f) { Release(); return; }
            pointDist = t;
            var px = new Vector2(u * Screen.width, v * Screen.height);
            PointerPx = px;
            // the game's pointer follows the hand (the menus see the mouse there)
            var mouse = Mouse.current;
            if (mouse != null && (mouse.position.ReadValue() - px).sqrMagnitude > 0.25f && !Vr.Fake) mouse.WarpCursorPosition(px);
            bool trig = VrPad.Right.trigger > 0.6f;
            if (trig != triggerWas) Click(trig, px);
            triggerWas = trig;
        }

        void Release()
        {
            if (triggerWas) Click(false, Vector2.zero);
            triggerWas = false;
        }

        /// <summary>The trigger is the left mouse button, at the pointer (told to the game's own window only).</summary>
        static void Click(bool down, Vector2 px) => WindowMouse.Button(down, px);
    }

    /// <summary>Mouse clicks sent to this game's own window (never to whatever window might be under the pointer).</summary>
    public static class WindowMouse
    {
        /// <summary>(tests) the clicks sent.</summary>
        public static int Sent;
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        [DllImport("user32.dll")] static extern bool PostMessage(System.IntPtr hWnd, uint msg, System.IntPtr w, System.IntPtr l);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc f, System.IntPtr l);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(System.IntPtr h, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(System.IntPtr h, System.Text.StringBuilder s, int n);
        delegate bool EnumProc(System.IntPtr h, System.IntPtr l);
        static System.IntPtr hwnd;

        static System.IntPtr Window()
        {
            if (hwnd != System.IntPtr.Zero) return hwnd;
            uint me = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
            var sb = new System.Text.StringBuilder(64);
            EnumWindows((h, l) =>
            {
                GetWindowThreadProcessId(h, out uint pid);
                if (pid != me) return true;
                sb.Length = 0; GetClassName(h, sb, 64);
                if (sb.ToString() != "UnityWndClass") return true;
                hwnd = h; return false;
            }, System.IntPtr.Zero);
            return hwnd;
        }

        public static void Button(bool down, Vector2 px)
        {
            var h = Window();
            if (h == System.IntPtr.Zero) return;
            int x = Mathf.RoundToInt(px.x), y = Mathf.RoundToInt(Screen.height - px.y);
            var lp = (System.IntPtr)((y << 16) | (x & 0xFFFF));
            PostMessage(h, 0x0200, System.IntPtr.Zero, lp); // WM_MOUSEMOVE
            PostMessage(h, down ? 0x0201u : 0x0202u, (System.IntPtr)(down ? 1 : 0), lp); // WM_LBUTTONDOWN / UP
            Sent++;
        }
#else
        public static void Button(bool down, Vector2 px) { Sent++; }
#endif
    }
}
