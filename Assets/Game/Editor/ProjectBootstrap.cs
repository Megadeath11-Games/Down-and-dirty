using System.IO;
using System.Linq;
using FPSBase.Player;
using FPSBase.UI;
using UnityEditor;
using UnityEditor.Rendering.HighDefinition;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace FPSBase.EditorTools
{
    /// <summary>
    /// One-click (or command line) project setup:
    ///   Tools > FPS Base > Setup Project And Build Test Map
    ///   Unity.exe -batchmode -executeMethod FPSBase.EditorTools.ProjectBootstrap.RunBatch
    /// Sets up HDRP, imports Poly Haven textures as HDRP materials, and builds the movement test map.
    /// Safe to re-run: it regenerates the generated folder and scene.
    /// </summary>
    public static partial class ProjectBootstrap
    {
        const string PH = "Assets/ThirdParty/PolyHaven";
        const string Gen = "Assets/Game/Generated";
        const string ScenePath = "Assets/Game/Scenes/MovementPlayground.unity";

        [MenuItem("Tools/FPS Base/Setup Project And Build Test Map")]
        public static void Run()
        {
            EnsureFolder(Gen); EnsureFolder(Gen + "/Materials"); EnsureFolder(Gen + "/Masks"); EnsureFolder("Assets/Game/Scenes");
            SetupHdrp();
            var mats = BuildStylizedMaterials();
            BuildScene(mats);
            AssetDatabase.SaveAssets();
            Debug.Log("[ProjectBootstrap] Done. Open " + ScenePath + " and press Play.");
        }

        public static void RunBatch()
        {
            try { Run(); EditorApplication.Exit(0); }
            catch (System.Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
        }

        // ------------------------------------------------------------------ HDRP

        static void SetupHdrp()
        {
            var asset = GraphicsSettings.defaultRenderPipeline as HDRenderPipelineAsset;
            if (asset == null)
            {
                string path = "Assets/Game/Settings/HDRP_HighQuality.asset";
                EnsureFolder("Assets/Game/Settings");
                asset = AssetDatabase.LoadAssetAtPath<HDRenderPipelineAsset>(path);
                if (asset == null)
                {
                    asset = ScriptableObject.CreateInstance<HDRenderPipelineAsset>();
                    AssetDatabase.CreateAsset(asset, path);
                }
                GraphicsSettings.defaultRenderPipeline = asset;
            }
            // The claim sits in a hole cut in the big terrain; without this HDRP still draws the big terrain over it.
            var rps = asset.currentPlatformRenderPipelineSettings;
            rps.supportTerrainHole = true;
            rps.supportVolumetricClouds = true;
            asset.currentPlatformRenderPipelineSettings = rps;

            for (int i = 0; i < QualitySettings.names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.renderPipeline = asset;
            }
            QualitySettings.SetQualityLevel(QualitySettings.names.Length - 1, false);
            PlayerSettings.colorSpace = ColorSpace.Linear;
            EditorUtility.SetDirty(asset);
        }

        // ------------------------------------------------------------------ materials

        class Mats
        {
            public Material ground, rock, wood, stone, metal;
            public System.Collections.Generic.Dictionary<string, Material> models = new();
        }

        // ------------------------------------------------------------------ scene

        static Mesh tuftMesh;
        static Material tuftMat;

        static void BuildScene(Mats m)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            BuildStylizedLighting();
            var terrain = BuildTerrain(m);
            tuftMesh = GrassTuftMesh();
            tuftMat = GrassTuftMaterial();
            SetupLowPolyTerrain(terrain, tuftMesh, tuftMat);
            BuildEastTerrain();

            // (Nov 27 2026) the old base-builder movement course (pads, ramps, walls) and demo base are gone from the map
            ScatterNature(terrain);
            var player = BuildPlayer(new Vector3(56f, 0.3f, 8f));
            player.transform.rotation = Quaternion.Euler(0f, 150f, 0f);
            BuildMiningArea(m, terrain, player);

            var hud = new GameObject("MovementHUD").AddComponent<MovementHud>();
            hud.movement = player.GetComponent<SourceMovement>();

            EditorSceneManager.SaveScene(scene, ScenePath);
            var list = EditorBuildSettings.scenes.Where(s => s.path != ScenePath).ToList();
            list.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = list.ToArray();
        }

        static Terrain BuildTerrain(Mats m)
        {
            const int res = 513;
            var data = new TerrainData { heightmapResolution = res, size = new Vector3(600f, 60f, 600f) };
            var hs = new float[res, res];
            for (int y = 0; y < res; y++)
                for (int x = 0; x < res; x++)
                {
                    float wx = x / (float)(res - 1) * 600f - 300f, wz = y / (float)(res - 1) * 600f - 300f;
                    hs[y, x] = WorldHeight01(wx, wz); // flat play area in the middle (claim, outpost), hills, the pass to town
                }
            data.SetHeights(0, 0, hs);

            AssetDatabase.CreateAsset(data, $"{Gen}/TerrainData.asset");

            var go = Terrain.CreateTerrainGameObject(data);
            go.name = "Terrain";
            go.transform.position = new Vector3(-300f, -2f, -300f);
            var t = go.GetComponent<Terrain>();
            t.heightmapPixelError = 3f;
            t.basemapDistance = 400f;
            t.drawInstanced = true;
            return t;
        }

        static GameObject BuildPlayer(Vector3 pos)
        {
            var go = new GameObject("Player");
            go.transform.position = pos;
            var cc = go.AddComponent<CharacterController>();
            cc.radius = 0.4f; cc.skinWidth = 0.03f;
            go.AddComponent<PlayerInput>();
            go.AddComponent<SourceMovement>();

            var camRoot = new GameObject("CameraRoot").transform;
            camRoot.SetParent(go.transform, false);
            camRoot.localPosition = new Vector3(0, 1.63f, 0);
            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            camGo.transform.SetParent(camRoot, false);
            var cam = camGo.AddComponent<Camera>();
            cam.nearClipPlane = 0.03f;
            cam.farClipPlane = 2000f;
            cam.fieldOfView = 74f;
            camGo.AddComponent<HDAdditionalCameraData>();
            camGo.AddComponent<AudioListener>();

            var look = go.AddComponent<PlayerLook>();
            look.cameraRoot = camRoot;
            look.viewCamera = cam;
            go.AddComponent<FPSBase.Core.PlayerInteractor>().viewCamera = cam;
            go.AddComponent<MetalDetector>().viewCamera = cam;
            AddPlayerBody(go);
            return go;
        }

        // ------------------------------------------------------------------ helpers

        static GameObject Block(Transform parent, string name, Vector3 pos, Vector3 size, Material mat, float uvScale)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, true);
            go.transform.position = pos;
            go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = Triplanar(mat, uvScale);
            return go;
        }

        static readonly System.Collections.Generic.Dictionary<string, Material> triplanar = new();

        /// <summary>World-space triplanar copy of a material: textures tile at real-world scale on any block size.</summary>
        static Material Triplanar(Material baseMat, float metersPerTile)
        {
            string key = $"{baseMat.name}_Tri{metersPerTile:0.#}";
            if (triplanar.TryGetValue(key, out var cached) && cached != null) return cached;
            string path = $"{Gen}/Materials/{key}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(baseMat);
                AssetDatabase.CreateAsset(mat, path);
            }
            else mat.CopyPropertiesFromMaterial(baseMat);
            mat.SetFloat("_UVBase", 5f);               // Triplanar
            mat.SetFloat("_ObjectSpaceUVMapping", 0f); // World space
            mat.SetFloat("_TexWorldScale", 1f / metersPerTile);
            HDShaderUtils.ResetMaterialKeywords(mat);
            EditorUtility.SetDirty(mat);
            triplanar[key] = mat;
            return mat;
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
