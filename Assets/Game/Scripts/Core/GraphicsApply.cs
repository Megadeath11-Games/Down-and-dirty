using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace FPSBase.Core
{
    /// <summary>Pushes the saved graphics settings into Unity / HDRP. Safe to call any time.</summary>
    public static class GraphicsApply
    {
        public static readonly int[] FpsChoices = { 0, 30, 60, 90, 120, 144, 165, 240 };
        public static readonly string[] AaNames = { "Off", "FXAA", "SMAA", "TAA" };
        static readonly List<VolumeProfile> profiles = new();

        /// <summary>Everything: window, quality, frame rate, post effects, cameras.</summary>
        public static void All()
        {
            if (GameSettings.Quality >= 0 && GameSettings.Quality < QualitySettings.names.Length && QualitySettings.GetQualityLevel() != GameSettings.Quality)
                QualitySettings.SetQualityLevel(GameSettings.Quality, true);
            Window();
            QualitySettings.vSyncCount = GameSettings.VSync ? 1 : 0;
            Application.targetFrameRate = GameSettings.FpsLimit > 0 ? GameSettings.FpsLimit : -1;
            // (VR: the headset sets the pace, not the monitor's V-Sync or a frame cap)
            if (FPSBase.VR.Vr.On) { QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1; }
            SmoothSync.Applied(); // (it starts again from vsync as set)
            AudioListener.volume = GameSettings.TestMute ? 0f : GameSettings.MasterVolume;
            AutoRes.On = GameSettings.AutoResolution || FPSBase.VR.Vr.On; // (in VR always: a late frame in a headset is a jump of the whole world)
            Resolution();
            PostFx();
            Cameras();
            foreach (var site in FPSBase.Mining.DigSite.All) if (site != null) site.grassDrawDistance = GameSettings.GrassDistance;
            foreach (var t in Object.FindObjectsByType<FPSBase.World.LowPolyTerrain>(FindObjectsSortMode.None)) t.grassDrawDistance = GameSettings.GrassDistance * 0.92f;
            FPSBase.World.RiverWater.SetWindow(GameSettings.WaterRange);
            FPSBase.World.CountryGround.SetRange(GameSettings.DetailRange);
            FPSBase.World.CountryNature.SetRockRange(GameSettings.RockDistance);
        }

        public static void Window()
        {
            if (Application.isEditor) return; // don't fight the editor's game view
            var cl = System.Environment.GetCommandLineArgs();
            if (System.Array.IndexOf(cl, "-allocprobe") >= 0 || System.Array.IndexOf(cl, "-smoke") >= 0 || System.Array.IndexOf(cl, "-menushot") >= 0) return; // (a dev run in a small window, or the menu photos at the size asked for)
            var mode = (FullScreenMode)GameSettings.WindowMode;
            int w = GameSettings.ResolutionW, h = GameSettings.ResolutionH;
            if (w <= 0 || h <= 0) { w = Display.main.systemWidth; h = Display.main.systemHeight; }
            if (Screen.width != w || Screen.height != h || Screen.fullScreenMode != mode) Screen.SetResolution(w, h, mode);
        }

        static Volume settingsVolume;

        /// <summary>
        /// Shadow distance and motion blur: one global volume of our own, above everything else, so it also
        /// overrides HDRP's default settings profile (which has motion blur on).
        /// </summary>
        public static void PostFx()
        {
            if (settingsVolume == null)
            {
                var go = new GameObject("Player Settings Volume");
                Object.DontDestroyOnLoad(go);
                settingsVolume = go.AddComponent<Volume>();
                settingsVolume.isGlobal = true;
                settingsVolume.priority = 1000f;
                settingsVolume.sharedProfile = ScriptableObject.CreateInstance<VolumeProfile>();
            }
            var p = settingsVolume.sharedProfile;
            if (!p.TryGet(out MotionBlur mb)) mb = p.Add<MotionBlur>(true);
            mb.intensity.overrideState = true;
            mb.intensity.value = GameSettings.MotionBlur && !FPSBase.VR.Vr.On ? 0.4f : 0f; // (never in VR: it makes people feel sick)
            if (!p.TryGet(out HDShadowSettings sh)) sh = p.Add<HDShadowSettings>();
            sh.maxShadowDistance.overrideState = true;
            sh.maxShadowDistance.value = Mathf.Min(GameSettings.ShadowDistance, Tier.shadowCap);
            // clouds and fog light shafts are the dearest things HDRP draws: off on the lowest levels
            if (!p.TryGet(out VolumetricClouds vc)) vc = p.Add<VolumetricClouds>();
            vc.enable.overrideState = !Tier.clouds; vc.enable.value = false;
            if (!p.TryGet(out Fog fog)) fog = p.Add<Fog>();
            fog.enableVolumetricFog.overrideState = !Tier.volumetrics; fog.enableVolumetricFog.value = false;
            // the sun's shadow map: sharper (and dearer) the higher the level
            foreach (var l in Object.FindObjectsByType<HDAdditionalLightData>(FindObjectsSortMode.None))
            {
                var lt = l.GetComponent<Light>();
                if (lt == null || lt.type != LightType.Directional) continue;
                l.SetShadowResolutionOverride(true);
                l.SetShadowResolution(Tier.sunShadow);
            }
        }

        /// <summary>What each quality level (Very Low .. Ultra) really changes on the graphics card. They all share
        /// one HDRP settings file, so without this every level drew exactly the same.</summary>
        struct QualityTier
        {
            public int renderPercent, sunShadow; public float shadowCap;
            public bool ssao, contactShadows, volumetrics, clouds, subsurface;
        }
        static readonly QualityTier[] Tiers =
        {
            new QualityTier { renderPercent = 60,  sunShadow = 1024, shadowCap = 40f },                                                         // Very Low
            new QualityTier { renderPercent = 70,  sunShadow = 1024, shadowCap = 60f },                                                         // Low
            new QualityTier { renderPercent = 80,  sunShadow = 2048, shadowCap = 90f,  ssao = true },                                           // Medium
            new QualityTier { renderPercent = 90,  sunShadow = 2048, shadowCap = 120f, ssao = true, volumetrics = true, subsurface = true },     // High
            new QualityTier { renderPercent = 100, sunShadow = 4096, shadowCap = 150f, ssao = true, volumetrics = true, clouds = true, subsurface = true, contactShadows = true }, // Very High
            new QualityTier { renderPercent = 100, sunShadow = 4096, shadowCap = 1e6f, ssao = true, volumetrics = true, clouds = true, subsurface = true, contactShadows = true }, // Ultra
        };
        static QualityTier Tier
        {
            get
            {
                int q = Mathf.Clamp(QualitySettings.GetQualityLevel(), 0, Tiers.Length - 1);
                if (!FPSBase.VR.Vr.On) return Tiers[q];
                // (a headset draws two big pictures 72-120 times a second: Medium's effects at most, no fog light shafts
                // or clouds, and the resolution left to the automatic resolution)
                var t = Tiers[Mathf.Min(q, 2)];
                t.renderPercent = 100;
                return t;
            }
        }

        static bool scalerSet;
        /// <summary>Lower levels draw the 3D world at fewer pixels and scale it up (the menus stay sharp).</summary>
        static void Resolution()
        {
            if (scalerSet) return;
            scalerSet = true;
            DynamicResolutionHandler.SetDynamicResScaler(() => AutoRes.Percent(Tier.renderPercent), DynamicResScalePolicyType.ReturnsPercentage);
        }

        /// <summary>(tests) false: the depth pre-pass and decals as HDRP has them by default.</summary>
        public static bool NoPrepass = true;

        static readonly FrameSettingsField[] TierFields =
        {
            FrameSettingsField.SSAO, FrameSettingsField.ContactShadows, FrameSettingsField.Volumetrics,
            FrameSettingsField.VolumetricClouds, FrameSettingsField.SubsurfaceScattering, FrameSettingsField.Transmission,
            // (never wanted: the ground and everything solid drawn twice a frame, once just for its depth; nothing uses decals,
            // and having them on makes that whole extra pass happen)
            FrameSettingsField.DepthPrepassWithDeferredRendering, FrameSettingsField.Decals,
        };
        static bool TierWants(FrameSettingsField f)
        {
            var t = Tier;
            return f switch
            {
                FrameSettingsField.SSAO => t.ssao,
                FrameSettingsField.ContactShadows => t.contactShadows,
                FrameSettingsField.Volumetrics => t.volumetrics,
                FrameSettingsField.VolumetricClouds => t.clouds,
                FrameSettingsField.DepthPrepassWithDeferredRendering => !NoPrepass,
                FrameSettingsField.Decals => !NoPrepass,
                _ => t.subsurface,
            };
        }

        /// <summary>Turn this level's dear effects off on a camera that draws the game (not the shop previews).</summary>
        static void CameraTier(HDAdditionalCameraData hd)
        {
            hd.allowDynamicResolution = true;
            bool any = false;
            foreach (var f in TierFields) if (!TierWants(f)) any = true;
            if (!any && !hd.customRenderingSettings) return;
            hd.customRenderingSettings = true;
            foreach (var f in TierFields)
            {
                bool off = !TierWants(f);
                hd.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)f] = off;
                if (off) hd.renderingPathCustomFrameSettings.SetEnabled(f, false);
            }
        }

        /// <summary>Anti-aliasing on every camera, field of view on vehicle cameras (the player's is set by PlayerLook).</summary>
        public static void Cameras()
        {
            var aa = GameSettings.AntiAliasing switch
            {
                0 => HDAdditionalCameraData.AntialiasingMode.None,
                2 => HDAdditionalCameraData.AntialiasingMode.SubpixelMorphologicalAntiAliasing,
                3 => HDAdditionalCameraData.AntialiasingMode.TemporalAntialiasing,
                _ => HDAdditionalCameraData.AntialiasingMode.FastApproximateAntialiasing,
            };
            foreach (var cam in Camera.allCameras)
            {
                if (cam.TryGetComponent(out HDAdditionalCameraData hd))
                {
                    if (hd.antialiasing != aa) hd.antialiasing = aa;
                    if (cam.targetTexture == null) CameraTier(hd);
                }
                if (cam.GetComponentInParent<FPSBase.Player.PlayerLook>() == null && cam.targetTexture == null) cam.fieldOfView = GameSettings.Fov;
            }
        }

        /// <summary>Resolutions the monitor offers (unique sizes, biggest first).</summary>
        public static List<Vector2Int> Resolutions()
        {
            var list = new List<Vector2Int>();
            foreach (var r in Screen.resolutions)
            {
                var v = new Vector2Int(r.width, r.height);
                if (!list.Contains(v)) list.Add(v);
            }
            if (list.Count == 0) list.Add(new Vector2Int(Screen.width, Screen.height));
            list.Sort((a, b) => (b.x * b.y).CompareTo(a.x * a.y));
            return list;
        }
    }
}
