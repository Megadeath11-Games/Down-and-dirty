using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace FPSBase.EditorTools
{
    /// <summary>Takes the old base-builder movement course and demo base out of the saved map.</summary>
    public static class MapCleanup
    {
        static readonly string[] Old = { "MovementCourse", "DemoBase" };

        [MenuItem("Tools/FPS Base/Remove Old Base-Builder Pieces")]
        public static void Run()
        {
            var scene = EditorSceneManager.OpenScene("Assets/Game/Scenes/MovementPlayground.unity", OpenSceneMode.Single);
            int n = 0;
            foreach (var go in scene.GetRootGameObjects())
                if (System.Array.IndexOf(Old, go.name) >= 0) { Object.DestroyImmediate(go); n++; }
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"MapCleanup: removed {n} old pieces");
        }

        public static void RunBatch()
        {
            Run();
            EditorApplication.Exit(0);
        }
    }
}
