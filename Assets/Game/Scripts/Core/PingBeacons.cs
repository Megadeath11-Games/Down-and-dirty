using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace FPSBase.Core
{
    /// <summary>
    /// (Dec 10 2026, "make the pings on the map appear in game so i can just look around and see it. like a tall yellow translucent
    /// obolisk") Every ping up on the map (yours and your friends') stands in the world too: a tall see-through yellow obelisk on the
    /// ground where it was marked, 40 m high so it shows over hills and trees from far off. It goes when the ping goes.
    /// Plain HDRP Unlit, drawn like anything else in the world (the same in VR).
    /// </summary>
    public class PingBeacons : MonoBehaviour
    {
        public const float Height = 40f;
        static PingBeacons instance;
        static Mesh mesh;
        static Material mat;
        readonly Dictionary<Vector2, (float y, float at)> ground = new();

        /// <summary>(tests) how many were drawn last frame, and where the last one stood.</summary>
        public static int Drawn { get; private set; }
        public static Vector3 LastAt { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (instance != null) return;
            var go = new GameObject("Ping Beacons");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<PingBeacons>();
        }

        void LateUpdate()
        {
            Drawn = 0;
            var pings = MapPings.All;
            if (pings.Count == 0) { ground.Clear(); return; }
            if (mesh == null) Make();
            float now = Time.unscaledTime;
            foreach (var p in pings)
            {
                // (where the ground is under it, looked at again now and then: it's dug, or the pieces of ground there are made as you come)
                if (!ground.TryGetValue(p.at, out var g) || now - g.at > 2f) { g = (Ground(p.at), now); ground[p.at] = g; }
                // (it fades in and gently breathes, and fades out in its last few seconds)
                float age = now - p.time, left = MapPings.Lasts - age;
                float a = Mathf.Clamp01(age * 2f) * Mathf.Clamp01(left / 5f) * (0.9f + 0.1f * Mathf.Sin(now * 2.2f));
                if (a <= 0.01f) continue;
                Vector3 at = new Vector3(p.at.x, g.y - 0.5f, p.at.y);
                var mp = new MaterialPropertyBlock();
                mp.SetColor("_UnlitColor", new Color(1f, 0.82f, 0.1f, 0.45f * a));
                Graphics.RenderMesh(new RenderParams(mat) { shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false, matProps = mp, worldBounds = new Bounds(at + Vector3.up * Height * 0.5f, new Vector3(3f, Height + 2f, 3f)) },
                    mesh, 0, Matrix4x4.Translate(at));
                Drawn++; LastAt = at;
            }
            if (ground.Count > 32) ground.Clear();
        }

        static float Ground(Vector2 at)
        {
            // the top of what's there (dirt, rock, a road), not the trees: the highest ground under it
            var hits = Physics.RaycastAll(new Vector3(at.x, 3000f, at.y), Vector3.down, 6000f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.NegativeInfinity;
            foreach (var h in hits)
            {
                if (h.collider is TerrainCollider || h.collider is MeshCollider) best = Mathf.Max(best, h.point.y);
            }
            if (float.IsNegativeInfinity(best)) best = FPSBase.World.WorldGen.GroundY(at.x, at.y);
            return best;
        }

        static void Make()
        {
            // an obelisk: a square shaft narrowing as it goes up, a pyramid on top
            const float b = 0.8f, t = 0.5f, shaft = Height - 3f;
            var v = new List<Vector3>(); var tri = new List<int>();
            Vector3[] bot = { new(-b, 0, -b), new(b, 0, -b), new(b, 0, b), new(-b, 0, b) };
            Vector3[] top = { new(-t, shaft, -t), new(t, shaft, -t), new(t, shaft, t), new(-t, shaft, t) };
            Vector3 tip = new(0f, Height, 0f);
            for (int i = 0; i < 4; i++)
            {
                int j = (i + 1) % 4, q = v.Count;
                v.Add(bot[i]); v.Add(bot[j]); v.Add(top[j]); v.Add(top[i]);
                tri.AddRange(new[] { q, q + 2, q + 1, q, q + 3, q + 2 });
                q = v.Count;
                v.Add(top[i]); v.Add(top[j]); v.Add(tip);
                tri.AddRange(new[] { q, q + 2, q + 1 });
            }
            mesh = new Mesh { name = "Ping obelisk" };
            mesh.SetVertices(v); mesh.SetTriangles(tri, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            var sh = Shader.Find("HDRP/Unlit") ?? Shader.Find("Unlit/Transparent");
            mat = new Material(sh) { name = "Ping obelisk" };
            mat.SetColor("_UnlitColor", new Color(1f, 0.85f, 0.15f, 0.32f));
            mat.SetFloat("_SurfaceType", 1f); mat.SetFloat("_BlendMode", 0f); mat.SetFloat("_ZWrite", 0f);
            mat.SetFloat("_DoubleSidedEnable", 1f); // (seen from inside it too, standing on it)
            mat.SetFloat("_EnableFogOnTransparent", 0f); // (yellow from far off, not hazed blue like the hills behind it)
            try { UnityEngine.Rendering.HighDefinition.HDMaterial.ValidateMaterial(mat); } catch { }
        }
    }
}
