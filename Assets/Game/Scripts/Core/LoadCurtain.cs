using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FPSBase.Core
{
    /// <summary>
    /// (Dec 2026, "when i load into a world it just freezes for like 10 seconds then loads the loading screen then loads in. same when
    /// leaving") A plain dark screen with a line of text, put up the moment you click, before the heavy work starts: loading a world
    /// builds the land and the ground in one go, and leaving saves and reloads the scene, and all of it used to run on the click itself,
    /// so the picture stood still with nothing said until it was over. The work now starts two frames after the curtain is up, says which
    /// step it's on between the steps, and the curtain fades out once the world (or the menu) has drawn a few frames. It lives through
    /// the scene being reloaded.
    /// </summary>
    public class LoadCurtain : MonoBehaviour
    {
        static LoadCurtain inst;
        string text = "", step = "";
        float alpha, target;
        int hideIn = -1;
        GUIStyle big, small;
        Texture2D black;

        /// <summary>The curtain is up (or on its way down).</summary>
        public static bool Up => inst != null && inst.alpha > 0.001f;
        /// <summary>(tests) how many times it's been put up, and the steps it's been told.</summary>
        public static int Shown, Steps;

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

        /// <summary>Up at once, with this line on it.</summary>
        public static void Show(string what)
        {
            Shown++;
            var c = Get();
            c.text = what; c.step = ""; c.target = 1f; c.alpha = 1f; c.hideIn = -1;
        }

        /// <summary>The step the work is on now (under the line), while it's up.</summary>
        public static void Step(string what) { Steps++; if (inst != null && inst.target > 0f) inst.step = what; }

        /// <summary>Down again, once this many more frames have been drawn.</summary>
        public static void Hide(int afterFrames = 3) { if (inst != null) inst.hideIn = Mathf.Max(0, afterFrames); }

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
            yield return null; yield return null;
            try { before?.Invoke(); } catch (System.Exception e) { Debug.LogException(e); }
            Step("Back to the main menu");
            yield return null;
            var op = SceneManager.LoadSceneAsync(SceneManager.GetActiveScene().buildIndex);
            while (op != null && !op.isDone) yield return null;
            yield return null;
            Hide(4);
        }

        void Update()
        {
            if (hideIn >= 0 && --hideIn < 0) target = 0f;
            // (a long frame behind it doesn't eat the fade: it's seen going down)
            alpha = Mathf.MoveTowards(alpha, target, Mathf.Min(Time.unscaledDeltaTime, 0.05f) * 3f);
        }

        void OnGUI()
        {
            if (alpha <= 0.001f) return;
            GUI.depth = -10000; // (over everything)
            if (black == null) { black = new Texture2D(1, 1); black.SetPixel(0, 0, Color.white); black.Apply(); }
            if (big == null)
            {
                big = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
                small = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter };
            }
            float s = Mathf.Max(0.6f, Screen.height / 1080f);
            big.fontSize = Mathf.RoundToInt(34f * s); small.fontSize = Mathf.RoundToInt(20f * s);
            var old = GUI.color;
            GUI.color = new Color(0.055f, 0.05f, 0.045f, alpha);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), black);
            int dots = 1 + (int)(Time.unscaledTime * 2f) % 3;
            GUI.color = new Color(0.95f, 0.72f, 0.2f, alpha);
            GUI.Label(new Rect(0, Screen.height * 0.5f - 60f * s, Screen.width, 60f * s), text.ToUpperInvariant() + new string('.', dots), big);
            GUI.color = new Color(0.85f, 0.8f, 0.7f, alpha * 0.9f);
            if (!string.IsNullOrEmpty(step)) GUI.Label(new Rect(0, Screen.height * 0.5f + 6f * s, Screen.width, 34f * s), step, small);
            GUI.color = old;
        }
    }
}
