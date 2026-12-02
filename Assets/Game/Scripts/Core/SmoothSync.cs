using UnityEngine;

namespace FPSBase.Core
{
    /// <summary>
    /// (Dec 2026, "I need to be able to sustain like 60-100 frames when digging, bulldozing and high speed travel") With vsync on, a
    /// frame that misses the screen's beat waits for the next one: on a 144 Hz screen a 10 ms frame is shown at 72 a second, not 100,
    /// and a 15 ms one at 48, not 66. So while the game can't keep up with the screen (heavy digging), frames are shown as they're
    /// ready instead (no faster than the screen), and vsync comes back on once it can keep up again. Only with vsync switched on in
    /// the settings; with it off nothing here is done.
    /// </summary>
    public class SmoothSync : MonoBehaviour
    {
        public static SmoothSync Instance { get; private set; }
        /// <summary>Frames are being shown as they're ready (the game isn't keeping up with the screen).</summary>
        public static bool Free { get; private set; }
        /// <summary>(tests, the lag log) switches to free and back, and the share of the time spent free.</summary>
        public static int Switches; public static float FreeSeconds, AllSeconds;
        /// <summary>(tests) the screen's rate to go by instead of the real one (0: the real one), and run in batch mode too.</summary>
        public static float TestRefresh; public static bool TestRun;

        const int N = 120;
        readonly float[] recent = new float[N];
        int at, have;
        float sinceSwitch = 99f, goodFor, needGood = 3f, backAt = -99f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Instance != null) return;
            var go = new GameObject("Smooth Sync");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<SmoothSync>();
        }

        /// <summary>The settings were applied (vsync and the limit set from them): start again from vsync as set.</summary>
        public static void Applied() { Free = false; if (Instance != null) { Instance.have = 0; Instance.sinceSwitch = 0f; Instance.goodFor = 0f; } }

        static float Refresh()
        {
            if (TestRefresh > 0f) return TestRefresh;
            double r = Screen.currentResolution.refreshRateRatio.value;
            return r > 20.0 && r < 600.0 ? (float)r : 60f;
        }

        void Update()
        {
            if ((Application.isBatchMode || Application.isEditor) && !TestRun) return;
            if (!GameSettings.VSync) { if (Free) { Free = false; } return; }
            float dt = Time.unscaledDeltaTime;
            if (dt <= 0f || dt > 0.5f) return; // (a loading hitch isn't the frame rate)
            AllSeconds += dt; if (Free) FreeSeconds += dt;
            sinceSwitch += dt;
            recent[at] = dt; at = (at + 1) % N; if (have < N) have++;
            float beat = 1f / Refresh();
            if (have < 40) return;
            if (!Free)
            {
                // missing the beat: more than a fifth of the last frames took two beats or more
                int late = 0; for (int i = 0; i < have; i++) if (recent[i] > beat * 1.5f) late++;
                if (late > have / 5 && sinceSwitch > 1.5f)
                {
                    // (back and forth: it stays free longer each time, up to half a minute of keeping up)
                    needGood = Time.unscaledTime - backAt < 20f ? Mathf.Min(30f, needGood * 2f) : 3f;
                    Set(true);
                }
            }
            else
            {
                // keeping up again: nearly every frame done inside nine tenths of a beat, for three seconds running
                int slow = 0; for (int i = 0; i < have; i++) if (recent[i] > beat * 1.08f) slow++;
                goodFor = slow <= have / 20 ? goodFor + dt : 0f;
                if (goodFor > needGood && sinceSwitch > 4f) { backAt = Time.unscaledTime; Set(false); }
            }
        }

        void Set(bool free)
        {
            Free = free; Switches++; sinceSwitch = 0f; goodFor = 0f; have = 0;
            if (TestRun && (Application.isBatchMode || Application.isEditor)) return; // (the tests only watch what it decides)
            if (free)
            {
                int cap = Mathf.RoundToInt(Refresh());
                if (GameSettings.FpsLimit > 0) cap = Mathf.Min(cap, GameSettings.FpsLimit);
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = cap;
            }
            else
            {
                QualitySettings.vSyncCount = 1;
                Application.targetFrameRate = GameSettings.FpsLimit > 0 ? GameSettings.FpsLimit : -1;
            }
        }
    }
}
