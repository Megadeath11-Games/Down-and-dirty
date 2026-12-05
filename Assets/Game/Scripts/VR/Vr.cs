using System.Collections.Generic;
using FPSBase.Core;
using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.Management;

namespace FPSBase.VR
{
    /// <summary>
    /// (Dec 2026, "add the vr option for the quest") Playing in a VR headset: a Quest 3 over Link / Air Link / Steam Link,
    /// or any PC headset, through OpenXR (whichever VR program is running on the PC: Meta's Quest Link or SteamVR).
    /// The game starts on the screen as always. With the option on (Settings, Graphics: "VR headset") or "-vr" on the
    /// command line it starts the headset before the first scene; with no headset to be found it says so and stays on
    /// the screen. Tests: "-vrfake" runs everything VR does with no headset (the head where a standing player's would be).
    /// </summary>
    public static class Vr
    {
        /// <summary>Playing in a headset (or the test stand-in for one).</summary>
        public static bool On { get; private set; }
        /// <summary>(tests) the VR rig, pad and panel with no headset.</summary>
        public static bool Fake { get; private set; }
        /// <summary>Why VR didn't start, when it was wanted (null: it did, or wasn't wanted).</summary>
        public static string Failed { get; private set; }
        /// <summary>The headset's frames a second (90 if it doesn't say).</summary>
        public static float RefreshRate
        {
            get
            {
                if (Fake) return 90f;
                float r = XRDevice.refreshRate;
                return r > 20f ? r : 90f;
            }
        }

        static bool Arg(string a) => System.Array.IndexOf(System.Environment.GetCommandLineArgs(), a) >= 0;
        /// <summary>Runs the game makes for its own checks: never in a headset unless the run asks for it.</summary>
        static bool TestRun => Arg("-smoke") || Arg("-netbot") || Arg("-allocprobe") || Arg("-menushot") || Arg("-vehicleshots");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot()
        {
            if (Application.isBatchMode) return;
            if (Arg("-vrfake")) { Fake = true; On = true; return; }
            bool want = Arg("-vr") || (!TestRun && GameSettings.VrMode);
            if (!want) return;
            try { Start(); }
            catch (System.Exception e) { Failed = "VR didn't start: " + e.Message; Debug.LogException(e); }
        }

        static void Start()
        {
            var gs = XRGeneralSettings.Instance;
            if (gs == null || gs.Manager == null) { Failed = "VR isn't in this copy of the game"; return; }
            if (gs.Manager.activeLoader == null) gs.Manager.InitializeLoaderSync();
            if (gs.Manager.activeLoader == null)
            {
                Failed = "No VR headset found. Start Quest Link (or Air Link / Steam Link with SteamVR) first, then the game.";
                Debug.LogWarning("[VR] " + Failed);
                return;
            }
            gs.Manager.StartSubsystems();
            On = true;
            Floor();
            // the window on the monitor shows the left eye, not both side by side
            XRSettings.gameViewRenderMode = GameViewRenderMode.LeftEye;
            Application.quitting += Stop;
            Debug.Log($"[VR] started: {gs.Manager.activeLoader.name}, {XRSettings.loadedDeviceName}, {RefreshRate:0} Hz");
        }

        static readonly List<XRInputSubsystem> inputs = new();
        /// <summary>The headset's height is your real height off your floor (standing), not from where it was switched on.</summary>
        public static void Floor()
        {
            if (Fake) return;
            SubsystemManager.GetSubsystems(inputs);
            foreach (var s in inputs) s.TrySetTrackingOriginMode(TrackingOriginModeFlags.Floor);
        }

        static void Stop()
        {
            var gs = XRGeneralSettings.Instance;
            if (gs == null || gs.Manager == null || gs.Manager.activeLoader == null) return;
            gs.Manager.StopSubsystems();
            gs.Manager.DeinitializeLoader();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AfterLoad()
        {
            if (On) VrRig.Create();
            else if (Failed != null) VrNotice.Show(Failed);
        }
    }
}
