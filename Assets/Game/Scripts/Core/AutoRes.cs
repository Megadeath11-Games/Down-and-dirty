using UnityEngine;

namespace FPSBase.Core
{
    /// <summary>
    /// (Dec 4 2026, "add an option that lowers the resolution by itself when the card runs over its frame time, and raises it
    /// again when there's room") Automatic resolution: the share of the screen's pixels the 3D world is drawn at (the menus
    /// stay sharp), moved a little at a time by how long the graphics card took over the last frames against the time a frame
    /// has: your frame rate limit, or the screen's own rate with V-Sync, or 60. Never above what the quality preset draws at.
    /// </summary>
    public static class AutoRes
    {
        /// <summary>The option, as last applied (GraphicsApply.All).</summary>
        public static bool On;
        /// <summary>(tests) on whatever the option says, and the time a frame has (ms; 0 = from the frame rate).</summary>
        public static bool TestOn; public static float TestBudgetMs;
        /// <summary>(tests) draw at this percent, whatever else (0 = not).</summary>
        public static float TestForce;
        /// <summary>The percent drawn at now, and the lowest it goes.</summary>
        public static float Now = 100f; public const float Lowest = 55f;
        /// <summary>The graphics card's time over the last frames (ms), as this goes by.</summary>
        public static float CardMs => cardMs;

        static float cardMs, nextAt; static int lastFrame = -1;
        static readonly FrameTiming[] ft = new FrameTiming[1];

        /// <summary>The time a frame has, ms.</summary>
        public static float Budget()
        {
            if (TestBudgetMs > 0f) return TestBudgetMs;
            if (FPSBase.VR.Vr.On) return 1000f / Mathf.Clamp(FPSBase.VR.Vr.RefreshRate, 60f, 144f); // (the headset's own rate)
            float fps = Application.targetFrameRate > 0 ? Application.targetFrameRate : QualitySettings.vSyncCount > 0 ? Mathf.Max(30f, (float)Screen.currentResolution.refreshRateRatio.value) : 60f;
            return 1000f / Mathf.Clamp(fps, 30f, 240f);
        }

        /// <summary>The percent to draw at this frame (HDRP asks every frame), given the quality preset's own.</summary>
        public static float Percent(float presets)
        {
            if (TestForce > 0f) { Now = TestForce; return TestForce; }
            if (!On && !TestOn) { Now = presets; cardMs = 0f; return presets; }
            if (Time.frameCount != lastFrame) { lastFrame = Time.frameCount; Tick(presets); }
            Now = Mathf.Clamp(Now, Mathf.Min(Lowest, presets), presets);
            return Now;
        }

        static void Tick(float top)
        {
            FrameTimingManager.CaptureFrameTimings();
            if (FrameTimingManager.GetLatestTimings(1, ft) == 0 || ft[0].gpuFrameTime <= 0.0) return;
            float g = (float)ft[0].gpuFrameTime;
            if (g > 250f) return; // (a loading stall, not the picture)
            cardMs = cardMs <= 0f ? g : Mathf.Lerp(cardMs, g, 0.12f);
            if (Time.unscaledTime < nextAt) return;
            nextAt = Time.unscaledTime + 0.3f;
            float budget = Budget(), was = Now;
            // (down quickly when it's well over, a step when it's just over; up a step only with room to spare, so it doesn't go to and fro)
            if (cardMs > budget * 1.2f) Now -= 10f;
            else if (cardMs > budget * 0.93f) Now -= 5f;
            else if (cardMs < budget * 0.7f) Now += 5f;
            Now = Mathf.Clamp(Now, Mathf.Min(Lowest, top), top);
            // (the card's time goes about with the pixels drawn: reckoned on at once, not waited for)
            if (Now != was) cardMs *= Mathf.Lerp(1f, (Now * Now) / (was * was), 0.8f);
        }
    }
}
