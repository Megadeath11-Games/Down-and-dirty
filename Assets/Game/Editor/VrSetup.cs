using System.Linq;
using UnityEditor;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEngine;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;

namespace FPSBase.EditorTools
{
    /// <summary>
    /// (Dec 2026) Sets the project up for VR headsets on Windows: OpenXR as the way to the headset (Quest Link, SteamVR, or
    /// any other OpenXR program on the PC), both eyes drawn in one pass, the controllers of a Quest (2 / 3 / Pro), an Index,
    /// a Vive, and the plain OpenXR one. Not started with the game: the game starts the headset itself when VR is chosen
    /// (FPSBase.VR.Vr), so on a PC without one nothing changes.
    ///   Command line: Unity.exe -batchmode -quit -projectPath ... -executeMethod FPSBase.EditorTools.VrSetup.Run
    /// </summary>
    public static class VrSetup
    {
        static readonly string[] Controllers =
        {
            "OculusTouchControllerProfile", "MetaQuestTouchPlusControllerProfile", "MetaQuestTouchProControllerProfile",
            "ValveIndexControllerProfile", "HTCViveControllerProfile", "KHRSimpleControllerProfile",
        };

        [MenuItem("Tools/FPS Base/Set up VR (OpenXR)")]
        public static void Run()
        {
            const BuildTargetGroup G = BuildTargetGroup.Standalone;
            System.IO.Directory.CreateDirectory("Assets/XR");

            // the XR settings for each kind of build, and the Windows one's list of ways to a headset
            EditorBuildSettings.TryGetConfigObject(XRGeneralSettings.k_SettingsKey, out XRGeneralSettingsPerBuildTarget perTarget);
            if (perTarget == null)
            {
                perTarget = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
                AssetDatabase.CreateAsset(perTarget, "Assets/XR/XRGeneralSettingsPerBuildTarget.asset");
                EditorBuildSettings.AddConfigObject(XRGeneralSettings.k_SettingsKey, perTarget, true);
            }
            var settings = perTarget.SettingsForBuildTarget(G);
            if (settings == null)
            {
                settings = ScriptableObject.CreateInstance<XRGeneralSettings>();
                settings.name = "Standalone Settings";
                perTarget.SetSettingsForBuildTarget(G, settings);
                AssetDatabase.AddObjectToAsset(settings, perTarget);
            }
            if (settings.Manager == null)
            {
                var mgr = ScriptableObject.CreateInstance<XRManagerSettings>();
                mgr.name = "Standalone Providers";
                settings.Manager = mgr;
                AssetDatabase.AddObjectToAsset(mgr, perTarget);
            }
            // never started with the game: it starts the headset itself, only when VR is chosen
            var so = new SerializedObject(settings);
            var init = so.FindProperty("m_InitManagerOnStart");
            if (init != null) { init.boolValue = false; so.ApplyModifiedPropertiesWithoutUndo(); }
            else Debug.LogWarning("[VrSetup] couldn't find 'initialize XR on startup'");
            EditorUtility.SetDirty(settings); EditorUtility.SetDirty(settings.Manager); EditorUtility.SetDirty(perTarget);

            bool assigned = XRPackageMetadataStore.AssignLoader(settings.Manager, "UnityEngine.XR.OpenXR.OpenXRLoader", G);
            Debug.Log($"[VrSetup] OpenXR loader assigned: {assigned}; loaders now: {string.Join(", ", settings.Manager.activeLoaders.Select(l => l != null ? l.name : "null"))}");

            // OpenXR: both eyes in one pass (much the cheaper with HDRP), and the controllers it knows
            UnityEditor.XR.OpenXR.Features.FeatureHelpers.RefreshFeatures(G);
            var ox = OpenXRSettings.GetSettingsForBuildTargetGroup(G);
            if (ox == null) { Debug.LogError("[VrSetup] no OpenXR settings"); return; }
            ox.renderMode = OpenXRSettings.RenderMode.SinglePassInstanced;
            var on = new System.Collections.Generic.List<string>();
            foreach (var f in ox.GetFeatures())
            {
                if (f == null) continue;
                bool want = System.Array.IndexOf(Controllers, f.GetType().Name) >= 0;
                if (want && !f.enabled) f.enabled = true;
                if (f.enabled) on.Add(f.GetType().Name);
                EditorUtility.SetDirty(f);
            }
            EditorUtility.SetDirty(ox);
            AssetDatabase.SaveAssets();
            Debug.Log($"[VrSetup] OpenXR render mode {ox.renderMode}; features on: {string.Join(", ", on)}; start with the game: {settings.InitManagerOnStart}");
        }
    }
}
