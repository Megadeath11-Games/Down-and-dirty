using System.Collections.Generic;
using FPSBase.Mining;
using UnityEngine;
using UnityEngine.Rendering;

namespace FPSBase.World
{
    /// <summary>
    /// Draws the big landscape terrain as faceted low-poly ground (flat-shaded triangles in a few greens, rock on
    /// steep slopes) plus instanced grass tufts around the play area. The Terrain keeps its collider for physics.
    /// </summary>
    [RequireComponent(typeof(Terrain))]
    public class LowPolyTerrain : MonoBehaviour
    {
        [Tooltip("grassA, grassB, darkGrass (hills), rock")]
        public Material[] materials = new Material[4];
        [Tooltip("Heightmap samples per facet edge.")]
        public int step = 2;
        public int chunkCells = 32;
        [Tooltip("World X/Z area not drawn here (the dirt field draws itself).")]
        public Rect excludeRect;

        [Header("Grass tufts")]
        public Mesh tuftMesh;
        public Material tuftMaterial;
        [Tooltip("(old: grass only here) Grass now grows over the whole terrain, made as you come near.")]
        public Rect grassArea = new Rect(-60f, -110f, 240f, 240f);
        [Tooltip("(unused now: the scene kept the old sparse 0.45)")]
        public float grassPerSquareMeter = 0.45f;
        /// <summary>Tufts per square metre, about the dirt field's (one to each of its 0.5 m cells, with a few bare).</summary>
        public const float GrassDensity = 3.2f;
        public float grassDrawDistance = 110f;
        public Vector2 noGrassCenter;
        public float noGrassRadius;

        // (Nov 28 2026, "continue the grass for the whole map": it was only round the dirt field, and sparse, so the line
        // where the field's thick grass met the hills showed) patches of tufts over the whole terrain, made as the camera
        // comes near and dropped again once it's well away
        const float GrassChunk = 16f;
        readonly Dictionary<Vector2Int, (Bounds b, List<Matrix4x4> m)> grass = new();
        readonly List<Vector2Int> grassDrop = new();
        Terrain grassTerrain;
        static Mesh fallbackTuft; static Material fallbackTuftMat;

        void Awake()
        {
            var terrain = GetComponent<Terrain>();
            terrain.drawHeightmap = false;
            terrain.drawTreesAndFoliage = false;
            BuildMesh(terrain);
            BuildGrass(terrain);
        }

        /// <summary>Draw it again from the terrain's heights (a generated map has reshaped it).</summary>
        public void Rebuild()
        {
            var terrain = GetComponent<Terrain>();
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                var c = transform.GetChild(i);
                if (c.name.StartsWith("LowPolyTerrain")) Destroy(c.gameObject);
            }
            grass.Clear();
            BuildMesh(terrain);
            BuildGrass(terrain);
        }

        /// <summary>The height of the ground as drawn here (the facets, with the bit under a dirt field tucked down), at a spot on
        /// any of the landscape tiles: false if none covers it.</summary>
        public static bool DrawnHeightAt(float wx, float wz, out float y)
        {
            foreach (var lp in FindObjectsByType<LowPolyTerrain>(FindObjectsSortMode.None))
            {
                var t = lp.GetComponent<Terrain>();
                if (t == null || t.terrainData == null) continue;
                var data = t.terrainData;
                Vector3 pos = t.transform.position;
                int res = data.heightmapResolution, st = Mathf.Max(1, lp.step), cells = (res - 1) / st;
                float cs = data.size.x / cells;
                float gx = (wx - pos.x) / cs, gz = (wz - pos.z) / cs;
                if (gx < 0f || gz < 0f || gx > cells || gz > cells) continue;
                int x = Mathf.Min(Mathf.FloorToInt(gx), cells - 1), z = Mathf.Min(Mathf.FloorToInt(gz), cells - 1);
                float fx = gx - x, fz = gz - z;
                float H(int cx, int cz)
                {
                    float v = data.GetHeight(cx * st, cz * st) + pos.y;
                    float px = pos.x + cx * cs, pz = pos.z + cz * cs;
                    var r = lp.excludeRect;
                    if (px > r.xMin && px < r.xMax && pz > r.yMin && pz < r.yMax) v -= 0.1f;
                    return v;
                }
                float a = H(x, z), b = H(x + 1, z), c = H(x, z + 1), d = H(x + 1, z + 1);
                // the same split of each square as BuildMesh
                if (((x + z) & 1) == 0) y = fz > fx ? a + (d - c) * fx + (c - a) * fz : a + (b - a) * fx + (d - b) * fz;
                else y = fx + fz < 1f ? a + (b - a) * fx + (c - a) * fz : d + (c - d) * (1f - fx) + (b - d) * (1f - fz);
                return true;
            }
            y = 0f;
            return false;
        }

        void BuildMesh(Terrain terrain)
        {
            var data = terrain.terrainData;
            int res = data.heightmapResolution;
            int cells = (res - 1) / step;
            float cs = data.size.x / cells;
            Vector3 pos = terrain.transform.position;
            var h = data.GetHeights(0, 0, res, res);
            float H(int cx, int cz) => h[cz * step, cx * step] * data.size.y;

            int chunks = Mathf.CeilToInt(cells / (float)chunkCells);
            var verts = new List<Vector3>();
            var tris = new List<int>[] { new(), new(), new(), new() };
            for (int j = 0; j < chunks; j++)
                for (int i = 0; i < chunks; i++)
                {
                    verts.Clear(); foreach (var t in tris) t.Clear();
                    int xa = i * chunkCells, xb = Mathf.Min(xa + chunkCells, cells);
                    int za = j * chunkCells, zb = Mathf.Min(za + chunkCells, cells);
                    for (int z = za; z < zb; z++)
                        for (int x = xa; x < xb; x++)
                        {
                            float wx0 = pos.x + x * cs, wz0 = pos.z + z * cs;
                            bool inside = wx0 >= excludeRect.xMin && wx0 + cs <= excludeRect.xMax && wz0 >= excludeRect.yMin && wz0 + cs <= excludeRect.yMax;
                            if (inside) continue;
                            Vector3 a = P(x, z), b = P(x + 1, z), c = P(x, z + 1), d = P(x + 1, z + 1);
                            if (((x + z) & 1) == 0) { Tri(a, c, d, x, z, 0); Tri(a, d, b, x, z, 1); }
                            else { Tri(a, c, b, x, z, 0); Tri(b, c, d, x, z, 1); }
                        }
                    if (verts.Count == 0) continue;
                    var mesh = new Mesh { name = $"LowPolyTerrain {i},{j}" };
                    if (verts.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
                    mesh.SetVertices(verts);
                    mesh.subMeshCount = tris.Length;
                    for (int k = 0; k < tris.Length; k++) mesh.SetTriangles(tris[k], k, false);
                    mesh.RecalculateNormals();
                    mesh.RecalculateBounds();
                    var go = new GameObject(mesh.name);
                    go.transform.SetParent(transform, false);
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var mr = go.AddComponent<MeshRenderer>();
                    mr.sharedMaterials = materials;
                }

            Vector3 P(int cx, int cz)
            {
                var v = new Vector3(cx * cs, H(cx, cz), cz * cs);
                // tuck the ground under the dirt field's edge so the two never fight
                float wx = pos.x + v.x, wz = pos.z + v.z;
                if (wx > excludeRect.xMin && wx < excludeRect.xMax && wz > excludeRect.yMin && wz < excludeRect.yMax) v.y -= 0.1f;
                return v;
            }

            void Tri(Vector3 a, Vector3 b, Vector3 c, int x, int z, int half)
            {
                Vector3 n = Vector3.Cross(b - a, c - a).normalized;
                int cat;
                if (n.y < 0.78f) cat = 3; // rock on steep slopes
                else
                {
                    float noise = Mathf.PerlinNoise(x * 0.07f + 11.3f, z * 0.07f + 4.1f) + ((x * 13 + z * 7 + half) % 5 - 2) * 0.05f;
                    float height = (a.y + b.y + c.y) / 3f;
                    cat = height > 9f && noise > 0.45f ? 2 : noise > 0.55f ? 1 : 0;
                }
                int idx = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(c);
                tris[cat].Add(idx); tris[cat].Add(idx + 1); tris[cat].Add(idx + 2);
            }
        }

        void BuildGrass(Terrain terrain)
        {
            grassTerrain = terrain;
            // the town's tile was set up with no tufts of its own: borrow the dirt fields' (the same grass)
            if (tuftMesh == null || tuftMaterial == null)
            {
                if (fallbackTuft == null)
                    foreach (var s in DigSite.All)
                        if (s != null && s.grassTuftMesh != null && s.grassTuftMaterial != null) { fallbackTuft = s.grassTuftMesh; fallbackTuftMat = s.grassTuftMaterial; break; }
                tuftMesh = fallbackTuft; tuftMaterial = fallbackTuftMat;
            }
        }

        /// <summary>One patch of tufts: everywhere on the terrain that's grass (not under the dirt fields, roads, buildings
        /// or water, not on rock), about as thick as the dirt field's.</summary>
        (Bounds, List<Matrix4x4>) MakeGrassPatch(Vector2Int key)
        {
            var terrain = grassTerrain;
            var data = terrain.terrainData;
            Vector3 tp = terrain.transform.position;
            float cx = key.x * GrassChunk, cz = key.y * GrassChunk;
            var rng = new System.Random(key.x * 73856093 ^ key.y * 19349663 ^ 4242);
            var list = new List<Matrix4x4>(1023);
            int n = Mathf.Min(1023, Mathf.RoundToInt(GrassChunk * GrassChunk * GrassDensity));
            float minY = float.MaxValue, maxY = float.MinValue;
            bool gen = WorldGen.Generated;
            for (int k = 0; k < n; k++)
            {
                float x = cx + (float)rng.NextDouble() * GrassChunk, z = cz + (float)rng.NextDouble() * GrassChunk;
                float s = 0.7f + (float)rng.NextDouble() * 0.7f, rot = (float)rng.NextDouble() * 360f;
                float u = (x - tp.x) / data.size.x, v = (z - tp.z) / data.size.z;
                if (u < 0f || u > 1f || v < 0f || v > 1f) continue;
                if (excludeRect.Contains(new Vector2(x, z))) continue;
                if (noGrassRadius > 0f && Vector2.Distance(new Vector2(x, z), noGrassCenter) < noGrassRadius) continue;
                // a few bare patches (as on the field: about one in eight)
                if (Mathf.PerlinNoise(x * 0.06f + 3f, z * 0.06f + 9f) < 0.2f) continue;
                if (data.GetInterpolatedNormal(u, v).y < 0.8f) continue; // rock
                if (gen && (Mathf.Abs(x - WorldGen.HighwayX(z)) < WorldGen.HighwayHalf + 1f || WorldGen.RiverDistance(x, z) < 8f)) continue;
                float y = terrain.SampleHeight(new Vector3(x, 0f, z)) + tp.y;
                // something else on the ground here (a road, a building, a pad)
                if (Physics.Raycast(new Vector3(x, y + 6f, z), Vector3.down, out var hit, 7f, ~0, QueryTriggerInteraction.Ignore) && !(hit.collider is TerrainCollider) && hit.rigidbody == null && hit.point.y > y - 0.2f) continue;
                minY = Mathf.Min(minY, y); maxY = Mathf.Max(maxY, y);
                list.Add(Matrix4x4.TRS(new Vector3(x, y, z), Quaternion.Euler(0f, rot, 0f), Vector3.one * s));
            }
            TuftRenderer.Shuffle(list, key.x * 7919 + key.y * 104729);
            if (list.Count == 0) { minY = maxY = tp.y; }
            return (new Bounds(new Vector3(cx + GrassChunk / 2f, (minY + maxY) / 2f, cz + GrassChunk / 2f), new Vector3(GrassChunk, maxY - minY + 1.5f, GrassChunk)), list);
        }

        void Update()
        {
            if (grassTerrain == null) return;
            if (tuftMesh == null || tuftMaterial == null) { BuildGrass(grassTerrain); if (tuftMesh == null || tuftMaterial == null) return; }
            var cam = TuftRenderer.ActiveCamera();
            if (cam == null) return;
            Vector3 cp = cam.transform.position;
            float reach = grassDrawDistance + GrassChunk;
            // make the patches coming into range, a few a frame, nearest first
            var data = grassTerrain.terrainData; Vector3 tp = grassTerrain.transform.position;
            int i0 = Mathf.FloorToInt(tp.x / GrassChunk), i1 = Mathf.FloorToInt((tp.x + data.size.x - 0.01f) / GrassChunk);
            int j0 = Mathf.FloorToInt(tp.z / GrassChunk), j1 = Mathf.FloorToInt((tp.z + data.size.z - 0.01f) / GrassChunk);
            int ci = Mathf.FloorToInt(cp.x / GrassChunk), cj = Mathf.FloorToInt(cp.z / GrassChunk), rings = Mathf.CeilToInt(reach / GrassChunk);
            int made = 0;
            for (int ring = 0; made < 3 && ring <= rings; ring++)
                for (int j = cj - ring; j <= cj + ring && made < 3; j++)
                    for (int i = ci - ring; i <= ci + ring && made < 3; i++)
                    {
                        if (Mathf.Max(Mathf.Abs(i - ci), Mathf.Abs(j - cj)) != ring || i < i0 || i > i1 || j < j0 || j > j1) continue;
                        var key = new Vector2Int(i, j);
                        if (grass.ContainsKey(key)) continue;
                        if (new Vector2((i + 0.5f) * GrassChunk - cp.x, (j + 0.5f) * GrassChunk - cp.z).magnitude > reach) continue;
                        grass[key] = MakeGrassPatch(key); made++;
                    }
            var planes = TuftRenderer.Planes(cam);
            float d2 = grassDrawDistance * grassDrawDistance, drop2 = (reach + 48f) * (reach + 48f);
            grassDrop.Clear();
            foreach (var kv in grass)
            {
                var (b, m) = kv.Value;
                float bd2 = b.SqrDistance(cp);
                if (bd2 > drop2) { grassDrop.Add(kv.Key); continue; }
                if (m.Count == 0 || bd2 > d2 || !GeometryUtility.TestPlanesAABB(planes, b)) continue;
                TuftRenderer.Draw(tuftMesh, tuftMaterial, m, b, Mathf.Sqrt(bd2), grassDrawDistance);
            }
            foreach (var k in grassDrop) grass.Remove(k);
        }

        /// <summary>Patches made so far, and how many tufts the patch at a spot has (-1: not made yet), for the test.</summary>
        public int GrassPatches => grass.Count;
        public int GrassTuftsAt(Vector3 p) { var k = new Vector2Int(Mathf.FloorToInt(p.x / GrassChunk), Mathf.FloorToInt(p.z / GrassChunk)); return grass.TryGetValue(k, out var g) ? g.m.Count : -1; }
    }
}
