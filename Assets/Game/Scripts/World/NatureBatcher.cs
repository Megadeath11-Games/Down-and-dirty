using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace FPSBase.World
{
    /// <summary>
    /// The trees, bushes and rocks round the map are thousands of little objects, each its own draw (twice, with the
    /// trunk and the leaves, and again for every shadow cascade): that was a third of everything drawn and most of the
    /// render's CPU time. At load they're merged into one mesh per material per 96 m tile; each tree keeps its own
    /// collider, only its renderer goes. Distant tiles stop casting shadows (they're too far to see one anyway).
    /// A tree or rock that becomes the real thing (CountryNature) is hidden and its tile merged again without it.
    /// </summary>
    public class NatureBatcher : MonoBehaviour
    {
        public const float Tile = 96f;
        public static int MergedRenderers, Tiles;
        /// <summary>Goes up each time the whole map's scenery is merged (a new map): CountryNature lists it again.</summary>
        public static int Version;
        static readonly string[] Names = { "Pine", "Tree", "Bush", "Boulder" };
        static NatureBatcher inst;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AtLoad()
        {
            var root = GameObject.Find("Nature");
            if (root == null || root.GetComponent<NatureBatcher>() != null) return;
            KnockTree.ClaimNearField(); // (the trees near the dig field are knocked down: they're left out)
            root.AddComponent<NatureBatcher>().Merge();
        }

        void Awake() { inst = this; }
        void OnDestroy() { if (inst == this) inst = null; }

        class Group { public readonly List<CombineInstance> parts = new(); public int verts; public bool shadows; }

        // each tile's scenery, and the merged meshes drawn for it
        readonly Dictionary<(int, int), List<MeshRenderer>> tileSrc = new();
        readonly Dictionary<(int, int), List<(MeshRenderer r, Vector3 c)>> tileOut = new();
        readonly List<MeshRenderer> mergedFrom = new();
        static readonly HashSet<(int, int)> dirtyTiles = new();

        static (int, int) TileOf(Vector3 p) => (Mathf.FloorToInt(p.x / Tile), Mathf.FloorToInt(p.z / Tile));

        /// <summary>Merge again (a generated map moved the trees onto its ground, and took some away).</summary>
        public void Rebuild()
        {
            foreach (var l in tileOut.Values) foreach (var (r, _) in l) if (r != null) Destroy(r.gameObject);
            tileOut.Clear(); tileSrc.Clear(); dirtyTiles.Clear();
            foreach (var mr in mergedFrom) if (mr != null) mr.enabled = true;
            mergedFrom.Clear();
            Merge();
        }

        void Merge()
        {
            int merged = 0;
            foreach (var mr in GetComponentsInChildren<MeshRenderer>(false))
            {
                if (!mr.enabled || !IsNature(mr.name) || KnockTree.Claims(mr.transform)) continue;
                var mf = mr.GetComponent<MeshFilter>();
                var mesh = mf != null ? mf.sharedMesh : null;
                if (mesh == null || !mesh.isReadable) continue;
                var k = TileOf(mr.transform.position);
                if (!tileSrc.TryGetValue(k, out var l)) tileSrc[k] = l = new List<MeshRenderer>();
                l.Add(mr);
                mr.enabled = false;
                mergedFrom.Add(mr);
                merged++;
            }
            foreach (var k in tileSrc.Keys) BuildTile(k);
            int n = 0; foreach (var l in tileOut.Values) n += l.Count;
            MergedRenderers = merged; Tiles = n; Version++;
            Debug.Log($"[Nature] merged {merged} trees, bushes and rocks into {n} tile meshes");
        }

        /// <summary>One tile's meshes, from its scenery that's still there (not hidden, not made a real tree or rock).</summary>
        void BuildTile((int, int) key)
        {
            if (tileOut.TryGetValue(key, out var old)) foreach (var (r, _) in old) if (r != null) Destroy(r.gameObject);
            var outs = new List<(MeshRenderer r, Vector3 c)>();
            tileOut[key] = outs;
            if (!tileSrc.TryGetValue(key, out var src)) return;
            var groups = new Dictionary<(Material, int), Group>();
            var order = new List<(Material, int)>();
            foreach (var mr in src)
            {
                if (mr == null || !mr.gameObject.activeInHierarchy || KnockTree.Claims(mr.transform)) continue;
                var mf = mr.GetComponent<MeshFilter>();
                var mesh = mf != null ? mf.sharedMesh : null;
                if (mesh == null) continue;
                var mats = mr.sharedMaterials;
                var m = mr.transform.localToWorldMatrix;
                for (int s = 0; s < mesh.subMeshCount && s < mats.Length; s++)
                {
                    // (a tile's mesh can't pass 4 billion verts, but keep them a sensible size: start a new part past 200k)
                    int part = 0; (Material, int) k; Group g;
                    while (true)
                    {
                        k = (mats[s], part);
                        if (!groups.TryGetValue(k, out g)) { g = new Group { shadows = mr.shadowCastingMode != ShadowCastingMode.Off }; groups[k] = g; order.Add(k); }
                        if (g.verts + mesh.vertexCount <= 200000) break;
                        part++;
                    }
                    g.parts.Add(new CombineInstance { mesh = mesh, subMeshIndex = s, transform = m });
                    g.verts += mesh.vertexCount;
                }
            }
            foreach (var k in order)
            {
                var g = groups[k];
                var mesh = new Mesh { name = $"Nature {key.Item1},{key.Item2} {k.Item1.name}", indexFormat = IndexFormat.UInt32 };
                mesh.CombineMeshes(g.parts.ToArray(), true, true, false);
                mesh.RecalculateBounds();
                mesh.UploadMeshData(true);
                var go = new GameObject(mesh.name); // (at the scene root: the parts are in world space)
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = k.Item1;
                r.shadowCastingMode = g.shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
                outs.Add((r, mesh.bounds.center));
            }
        }

        /// <summary>A scenery tree or rock goes (it's the real thing now): hidden, and its tile merged again without it (RebuildDirty).</summary>
        public static void Hide(Transform t)
        {
            if (t == null || !t.gameObject.activeSelf) return;
            t.gameObject.SetActive(false);
            dirtyTiles.Add(TileOf(t.position));
        }

        /// <summary>Back as scenery (the real one went: a save loading, a friend's trees coming).</summary>
        public static void Show(Transform t)
        {
            if (t == null || t.gameObject.activeSelf) return;
            t.gameObject.SetActive(true);
            dirtyTiles.Add(TileOf(t.position));
        }

        /// <summary>Merge again the tiles that lost (or got back) a tree or rock.</summary>
        public static void RebuildDirty()
        {
            if (dirtyTiles.Count == 0) return;
            if (inst != null) foreach (var k in dirtyTiles) inst.BuildTile(k);
            dirtyTiles.Clear();
        }

        /// <summary>(Nov 29 2026) at most `max` of them merged again now (the rest wait their turn): true if any are left.</summary>
        public static bool RebuildSome(int max)
        {
            if (inst == null) { dirtyTiles.Clear(); return false; }
            while (max-- > 0 && dirtyTiles.Count > 0)
            {
                (int, int) k = default;
                foreach (var t in dirtyTiles) { k = t; break; }
                dirtyTiles.Remove(k);
                inst.BuildTile(k);
            }
            return dirtyTiles.Count > 0;
        }

        static bool IsNature(string n)
        {
            foreach (var s in Names) if (n == s) return true;
            return false;
        }

        // far tiles: no shadow (the shadow distance cuts them off anyway, this just saves the culling work)
        float timer;
        void Update()
        {
            if ((timer -= Time.unscaledDeltaTime) > 0f) return;
            timer = 0.5f;
            var cam = Camera.main != null ? Camera.main : FindActiveCamera();
            if (cam == null) return;
            Vector3 c = cam.transform.position;
            foreach (var l in tileOut.Values)
                foreach (var (r, centre) in l)
                {
                    if (r == null) continue;
                    float d = Vector2.Distance(new Vector2(c.x, c.z), new Vector2(centre.x, centre.z));
                    var want = d < 260f ? ShadowCastingMode.On : ShadowCastingMode.Off;
                    if (r.shadowCastingMode != want) r.shadowCastingMode = want;
                }
        }

        static Camera FindActiveCamera()
        {
            foreach (var c in Camera.allCameras) if (c.isActiveAndEnabled) return c;
            return null;
        }
    }
}
