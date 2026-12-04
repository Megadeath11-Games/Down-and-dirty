using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using MT = FPSBase.UI.MenuTheme;

namespace FPSBase.Core
{
    /// <summary>
    /// (Dec 2026, "when i load into a world it just freezes for like 10 seconds then loads the loading screen then loads in. same when
    /// leaving") The loading screen, put up the moment you click, before the heavy work starts: loading a world builds the land and
    /// the ground, and leaving saves and reloads the scene, and all of it used to run on the click itself, so the picture stood still
    /// with nothing said until it was over. The work starts two frames after the curtain is up, says which step it's on between the
    /// steps, and the curtain fades out once the world (or the menu) has drawn a few frames. It lives through the scene being reloaded.
    /// (Dec 4 2026, "redo the loading screen a proper loading bar keeping the colour theme of the menus") In the menus' look: the
    /// title, what it's doing, and a bar that fills as the work goes (<see cref="Progress"/>; the map is made a step a frame, so it
    /// moves while the land is built too), with how far along and how long it's been.
    /// </summary>
    public class LoadCurtain : MonoBehaviour
    {
        static LoadCurtain inst;
        string text = "", step = "";
        float alpha, target;
        int hideIn = -1;
        float goal, shown, upAt, closingAt = -1f;
        GUIStyle title, head, pct, note, time;
        float stylesFor = -1f;

        /// <summary>The curtain is up (or on its way down).</summary>
        public static bool Up => inst != null && inst.alpha > 0.001f;
        /// <summary>(tests) how many times it's been put up, and the steps it's been told.</summary>
        public static int Shown, Steps;
        /// <summary>(tests) how far the bar says the work is (0 to 1), and how far it's drawn filled now.</summary>
        public static float Goal => inst != null ? inst.goal : 0f;
        public static float Filled => inst != null ? inst.shown : 0f;

        static LoadCurtain Get()
        {
            if (inst == null)
            {
                var go = new GameObject("Load Curtain");
                DontDestroyOnLoad(go);
                inst = go.AddComponent<LoadCurtain>();
            }
            return inst;
        }

        /// <summary>Up at once, with this line on it (the bar empty).</summary>
        public static void Show(string what)
        {
            Shown++;
            var c = Get();
            c.text = what; c.step = ""; c.target = 1f; c.alpha = 1f; c.hideIn = -1;
            c.goal = 0f; c.shown = 0f; c.closingAt = -1f; c.upAt = Time.realtimeSinceStartup;
        }

        /// <summary>The step the work is on now (under the bar), while it's up.</summary>
        public static void Step(string what) { Steps++; if (inst != null && inst.target > 0f) inst.step = what; }
        /// <summary>The step the work is on now, and how far along the whole of it is when it starts (0 to 1).</summary>
        public static void Step(string what, float at) { Step(what); Progress(at); }

        /// <summary>How far along the work is (0 to 1): the bar fills up to it (never back).</summary>
        public static void Progress(float at) { if (inst != null && inst.target > 0f) inst.goal = Mathf.Max(inst.goal, Mathf.Clamp01(at)); }

        /// <summary>Down again, once this many more frames have been drawn (the bar is filled first).</summary>
        public static void Hide(int afterFrames = 3) { if (inst != null) inst.hideIn = Mathf.Max(0, afterFrames); }

        /// <summary>
        /// Work done a step a frame (each step yields how far along it is, 0 to 1), the bar going from `from` to `to` with it and
        /// the step's name (`doing`) under it. `failed` gets what went wrong, if it does (and the work stops there).
        /// </summary>
        public static IEnumerator Track(IEnumerator<float> work, float from, float to, System.Func<string> doing = null, System.Action<System.Exception> failed = null)
        {
            while (true)
            {
                bool more;
                try { more = work.MoveNext(); }
                catch (System.Exception e) { if (failed != null) failed(e); else Debug.LogException(e); yield break; }
                if (!more) break;
                if (doing != null) { var d = doing(); if (!string.IsNullOrEmpty(d) && inst != null && d != inst.step) Step(d); }
                Progress(Mathf.Lerp(from, to, work.Current));
                yield return null;
            }
            Progress(to);
        }

        /// <summary>Up, then two frames later (so it's on the screen) do `work`, then down.</summary>
        public static void Run(string what, System.Action work)
        {
            Show(what);
            Get().StartCoroutine(RunLater(work));
        }
        static IEnumerator RunLater(System.Action work)
        {
            yield return null; yield return null;
            try { work?.Invoke(); }
            finally { Hide(3); }
        }

        /// <summary>Up, then two frames later do `before` (the save), then the scene loaded afresh behind it, then down.</summary>
        public static void Reload(string what, System.Action before)
        {
            Show(what);
            Get().StartCoroutine(ReloadLater(before));
        }
        static IEnumerator ReloadLater(System.Action before)
        {
            Step("Saving your world", 0.04f);
            yield return null; yield return null;
            try { before?.Invoke(); } catch (System.Exception e) { Debug.LogException(e); }
            Step("Back to the main menu", 0.35f);
            yield return null;
            var op = SceneManager.LoadSceneAsync(SceneManager.GetActiveScene().buildIndex);
            while (op != null && !op.isDone) { Progress(0.35f + 0.6f * Mathf.Clamp01(op.progress / 0.9f)); yield return null; }
            yield return null;
            Hide(4);
        }

        void Update()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f); // (a long frame behind it doesn't eat the fill or the fade: they're seen)
            if (hideIn >= 0 && --hideIn < 0) { goal = 1f; closingAt = Time.realtimeSinceStartup; }
            // the bar: quickly most of the way to where the work is, and steadily the rest
            shown = Mathf.Max(Mathf.MoveTowards(shown, goal, dt * 0.8f), Mathf.Lerp(shown, goal, 1f - Mathf.Exp(-7f * dt)));
            if (goal - shown < 0.002f) shown = goal;
            // (down once the bar's seen full, or soon after the work is done anyway)
            if (closingAt >= 0f && (shown >= 0.999f || Time.realtimeSinceStartup - closingAt > 0.6f)) target = 0f;
            alpha = Mathf.MoveTowards(alpha, target, dt * 3f);
        }

        void Styles()
        {
            MT.Begin();
            if (title != null && Mathf.Abs(stylesFor - MT.S) < 0.001f) return;
            stylesFor = MT.S;
            title = new GUIStyle(MT.Title) { alignment = TextAnchor.MiddleLeft, fontSize = (int)MT.Px(66) };
            head = new GUIStyle(MT.Subhead) { alignment = TextAnchor.LowerLeft, wordWrap = false, fontSize = (int)MT.Px(20) };
            pct = new GUIStyle(MT.MonoRight) { alignment = TextAnchor.LowerRight, fontSize = (int)MT.Px(20), fontStyle = FontStyle.Bold };
            note = new GUIStyle(MT.Label) { alignment = TextAnchor.UpperLeft, fontSize = (int)MT.Px(15) };
            time = new GUIStyle(MT.MonoSmall) { alignment = TextAnchor.UpperRight };
        }

        static Color A(Color c, float a) { c.a *= a; return c; }

        void OnGUI()
        {
            GUI.depth = -10000; // (over everything: set every event, before anything returns, or it's sorted under the menus)
            if (alpha <= 0.001f || Event.current.type != EventType.Repaint) return;
            Styles();
            float P(float v) => MT.Px(v);
            float a = alpha;
            float sw = Screen.width, sh = Screen.height;
            // the backing: the menus' dark espresso, a touch warmer through the middle
            MT.Fill(new Rect(0, 0, sw, sh), new Color(20 / 255f, 14 / 255f, 10 / 255f, a));
            MT.Fill(new Rect(0, sh * 0.3f, sw, sh * 0.4f), A(new Color(0.2f, 0.149f, 0.11f, 0.35f), a));
            MT.Fill(new Rect(0, sh * 0.3f, sw, 1f), A(MT.Hair, a));
            MT.Fill(new Rect(0, sh * 0.7f, sw, 1f), A(MT.Hair, a));

            float w = Mathf.Min(P(760), sw * 0.84f), x = Mathf.Round((sw - w) / 2f), cy = Mathf.Round(sh * 0.5f);
            // the title, as on the main menu: "DOWN AND " off-white, "DIRTY" amber
            float tw = MT.Width("DOWN AND ", title) + MT.Width("DIRTY", title);
            MT.TwoTone(new Rect(Mathf.Round((sw - tw) / 2f), cy - P(150), tw + P(8), P(80)), "DOWN AND ", "DIRTY", title, A(MT.TextCol, a), A(MT.Amber, a));
            MT.Fill(new Rect(Mathf.Round(sw / 2f - P(28)), cy - P(64), P(56), P(3)), A(MT.Amber, a));

            // what it's doing, and how far along
            int dots = 1 + (int)(Time.unscaledTime * 2f) % 3;
            MT.Text(new Rect(x, cy - P(46), w - P(90), P(34)), text.ToUpperInvariant() + new string('.', dots), head, A(MT.TextCol, a));
            MT.Text(new Rect(x + w - P(90), cy - P(46), P(90), P(34)), $"{Mathf.FloorToInt(shown * 100f + 0.001f)}%", pct, A(MT.Amber, a));

            // the bar: a dark track with a hairline round it, filled amber, its top a shade brighter, a light passing along it
            float bh = P(14);
            var track = new Rect(x, cy - bh / 2f + P(4), w, bh);
            MT.Fill(new Rect(track.x - 1f, track.y - 1f, track.width + 2f, track.height + 2f), A(new Color(0.34f, 0.29f, 0.24f, 1f), a));
            MT.Fill(track, A(new Color(0.09f, 0.065f, 0.05f, 1f), a));
            float fw = Mathf.Round(track.width * Mathf.Clamp01(shown));
            if (fw >= 1f)
            {
                var fill = new Rect(track.x, track.y, fw, track.height);
                MT.Fill(fill, A(MT.Amber, a));
                MT.Fill(new Rect(fill.x, fill.y, fill.width, Mathf.Round(fill.height * 0.4f)), A(new Color(MT.AmberBright.r, MT.AmberBright.g, MT.AmberBright.b, 0.55f), a));
                MT.Fill(new Rect(fill.x, fill.yMax - P(2), fill.width, P(2)), A(new Color(0.55f, 0.33f, 0.06f, 0.6f), a));
                // (a light passing along the filled part, so it's plainly still going between steps)
                float band = P(120), period = 1.6f;
                float bx = fill.x - band + ((Time.unscaledTime % period) / period) * (fill.width + band);
                float l = Mathf.Max(fill.x, bx), r = Mathf.Min(fill.xMax, bx + band);
                for (int i = 0; i < 6 && r > l; i++)
                {
                    float k = 1f - Mathf.Abs(i - 2.5f) / 3f; // (soft at both ends)
                    float sx = Mathf.Max(l, bx + band * i / 6f), ex = Mathf.Min(r, bx + band * (i + 1) / 6f);
                    if (ex > sx) MT.Fill(new Rect(sx, fill.y, ex - sx, fill.height), A(new Color(1f, 0.93f, 0.75f, 0.22f * k), a));
                }
                MT.Fill(new Rect(fill.xMax - P(2), fill.y, P(2), fill.height), A(new Color(1f, 0.9f, 0.6f, 0.9f), a)); // (its leading edge)
            }

            // the step under it, and how long it's been
            if (!string.IsNullOrEmpty(step)) MT.Text(new Rect(x, track.yMax + P(12), w - P(80), P(26)), step, note, A(MT.Sand, a));
            float secs = Time.realtimeSinceStartup - upAt;
            MT.Text(new Rect(x + w - P(80), track.yMax + P(12), P(80), P(26)), $"{(int)secs / 60}:{(int)secs % 60:00}", time, A(MT.Sand, a));
        }
    }
}
