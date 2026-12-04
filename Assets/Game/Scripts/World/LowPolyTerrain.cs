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

        /// <summary>The landscape tiles in the scene.</summary>
        public static readonly List<LowPolyTerrain> Live = new();
        Terrain land;

        void Awake()
        {
            var terrain = GetComponent<Terrain>();
            land = terrain;
            terrain.drawHeightmap = false;
            terrain.drawTreesAndFoliage = false;
            // (its own copy: holes are cut in it under the country dig ground as that's made, never in the saved asset)
            if (Application.isPlaying && terrain.terrainData != null)
            {
                var copy = Instantiate(terrain.terrainData);
                terrain.terrainData = copy;
                var tc = GetComponent<TerrainCollider>();
                if (tc != null) tc.terrainData = copy;
            }
            Live.Add(this);
            BuildMesh(terrain);
            BuildGrass(terrain);
            CountryGround.EnsureRunning();
        }

        void OnDestroy() => Live.Remove(this);

        // the heights, kept (read point by point through the terrain they cost ~30 ms for each piece of country ground)
        float[,] hcache; TerrainData hcacheOf;
        float[,] Heights()
        {
            var d = land.terrainData;
            if (hcache == null || hcacheOf != d) { hcache = d.GetHeights(0, 0, d.heightmapResolution, d.heightmapResolution); hcacheOf = d; }
            return hcache;
        }

        /// <summary>Country dig ground came or went over `r`: draw the hills round it again (not under it), cut or fill the
        /// physics ground's holes there and grow the grass again.</summary>
        public static void TilesChanged(Rect r)
        {
            foreach (var lp in Live) if (lp != null) lp.OnTiles(r);
        }

        void OnTiles(Rect r)
        {
            if (land == null || land.terrainData == null) return;
            var data = land.terrainData;
            Vector3 pos = land.transform.position;
            if (r.xMax < pos.x || r.yMax < pos.z || r.xMin > pos.x + data.size.x || r.yMin > pos.z + data.size.z) return;
            int res = data.heightmapResolution, cells = (res - 1) / step;
            float cs = data.size.x / cells, span = cs * chunkCells;
            int i0 = Mathf.FloorToInt((r.xMin - cs - pos.x) / span), i1 = Mathf.FloorToInt((r.xMax + cs - pos.x) / span);
            int j0 = Mathf.FloorToInt((r.yMin - cs - pos.z) / span), j1 = Mathf.FloorToInt((r.yMax + cs - pos.z) / span);
            int chunks = Mathf.CeilToInt(cells / (float)chunkCells);
            for (int j = Mathf.Max(0, j0); j <= Mathf.Min(chunks - 1, j1); j++)
                for (int i = Mathf.Max(0, i0); i <= Mathf.Min(chunks - 1, i1); i++) BuildChunk(i, j);
            // the physics ground: a hole where it's all under dig ground (country or field), solid again where it isn't
            int hr = data.holesResolution;
            float hcs = data.size.x / hr;
            int x0 = Mathf.Clamp(Mathf.FloorToInt((r.xMin - pos.x) / hcs) - 1, 0, hr - 1), x1 = Mathf.Clamp(Mathf.CeilToInt((r.xMax - pos.x) / hcs) + 1, 0, hr - 1);
            int z0 = Mathf.Clamp(Mathf.FloorToInt((r.yMin - pos.z) / hcs) - 1, 0, hr - 1), z1 = Mathf.Clamp(Mathf.CeilToInt((r.yMax - pos.z) / hcs) + 1, 0, hr - 1);
            var solid = new bool[z1 - z0 + 1, x1 - x0 + 1];
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                    solid[z - z0, x - x0] = !CellCovered(pos.x + x * hcs, pos.z + z * hcs, hcs);
            data.SetHoles(x0, z0, solid);
            // and the tufts there made again (none under the dig ground: it grows its own)
            grassDrop.Clear();
            var b = new Bounds(new Vector3(r.center.x, 0f, r.center.y), new Vector3(r.width + 2f, 1e5f, r.height + 2f));
            foreach (var kv in grass) if (kv.Value.b.Intersects(b)) grassDrop.Add(kv.Key);
            foreach (var k in grassDrop) grass.Remove(k);
        }

        /// <summary>Is the square from (x, z) `size` a side all under a dirt field or the country dig ground?</summary>
        bool CellCovered(float x, float z, float size)
        {
            const float e = 0.01f;
            for (int c = 0; c < 4; c++)
            {
                float px = (c & 1) == 0 ? x + e : x + size - e, pz = (c & 2) == 0 ? z + e : z + size - e;
                if (excludeRect.Contains(new Vector2(px, pz))) continue;
                if (!CountryGround.Covers(px, pz)) return false;
            }
            return true;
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
            meshChunks.Clear();
            hcache = null;
            BuildMesh(terrain);
            BuildGrass(terrain);
        }

        /// <summary><see cref="DrawnHeightAt"/> for a whole grid of points at once (n x n from ox, oz, `stepM` apart): false where no tile covers one.</summary>
        public static void DrawnHeights(float ox, float oz, float stepM, int n, float[,] into, bool[,] got) => DrawnHeights(ox, oz, stepM, n, into, got, 0, n - 1);

        /// <summary>The same for rows r0..r1 of the grid only (a big grid read a band a frame).</summary>
        public static void DrawnHeights(float ox, float oz, float stepM, int n, float[,] into, bool[,] got, int r0, int r1)
        {
            foreach (var lp in Live)
            {
                var t = lp != null ? lp.land : null;
                if (t == null || t.terrainData == null) continue;
                var data = t.terrainData;
                Vector3 pos = t.transform.position;
                int res = data.heightmapResolution, st = Mathf.Max(1, lp.step), cells = (res - 1) / st;
                float cs = data.size.x / cells, sy = data.size.y;
                // (Dec 2 2026: only the part of the grid that's over this piece of land, not all of it for every piece)
                float span = cells * cs;
                int xa = Mathf.Max(0, Mathf.FloorToInt((pos.x - ox) / stepM) - 1), xb = Mathf.Min(n - 1, Mathf.CeilToInt((pos.x + span - ox) / stepM) + 1);
                int za = Mathf.Max(r0, Mathf.FloorToInt((pos.z - oz) / stepM) - 1), zb = Mathf.Min(r1, Mathf.CeilToInt((pos.z + span - oz) / stepM) + 1);
                if (xa > xb || za > zb) continue;
                var hc = lp.Heights();
                var r = lp.excludeRect;
                for (int zi = za; zi <= zb; zi++)
                    for (int xi = xa; xi <= xb; xi++)
                    {
                        if (got[zi, xi]) continue;
                        float wx = ox + xi * stepM, wz = oz + zi * stepM;
                        float gx = (wx - pos.x) / cs, gz = (wz - pos.z) / cs;
                        if (gx < 0f || gz < 0f || gx > cells || gz > cells) continue;
                        int x = Mathf.Min((int)gx, cells - 1), z = Mathf.Min((int)gz, cells - 1);
                        float fx = gx - x, fz = gz - z;
                        float a = Hc(hc, x, z, st, sy, pos, cs, r), b = Hc(hc, x + 1, z, st, sy, pos, cs, r), c = Hc(hc, x, z + 1, st, sy, pos, cs, r), d = Hc(hc, x + 1, z + 1, st, sy, pos, cs, r);
                        float y;
                        if (((x + z) & 1) == 0) y = fz > fx ? a + (d - c) * fx + (c - a) * fz : a + (b - a) * fx + (d - b) * fz;
                        else y = fx + fz < 1f ? a + (b - a) * fx + (c - a) * fz : d + (c - d) * (1f - fx) + (b - d) * (1f - fz);
                        into[zi, xi] = y; got[zi, xi] = true;
                    }
            }
        }

        static float Hc(float[,] hc, int cx, int cz, int st, float sy, Vector3 pos, float cs, Rect r)
        {
            float v = hc[cz * st, cx * st] * sy + pos.y;
            float px = pos.x + cx * cs, pz = pos.z + cz * cs;
            if (px > r.xMin && px < r.xMax && pz > r.yMin && pz < r.yMax) v -= 0.1f;
            return v;
        }

        /// <summary>The height of the ground as drawn here (the facets, with the bit under a dirt field tucked down), at a spot on
        /// any of the landscape tiles: false if none covers it.</summary>
        public static bool DrawnHeightAt(float wx, float wz, out float y)
        {
            foreach (var lp in Live)
            {
                var t = lp != null ? lp.land : null;
                if (t == null || t.terrainData == null) continue;
                var data = t.terrainData;
                Vector3 pos = t.transform.position;
                int res = data.heightmapResolution, st = Mathf.Max(1, lp.step), cells = (res - 1) / st;
                float cs = data.size.x / cells;
                float gx = (wx - pos.x) / cs, gz = (wz - pos.z) / cs;
                if (gx < 0f || gz < 0f || gx > cells || gz > cells) continue;
                int x = Mathf.Min(Mathf.FloorToInt(gx), cells - 1), z = Mathf.Min(Mathf.FloorToInt(gz), cells - 1);
                float fx = gx - x, fz = gz - z;
                var hc = lp.Heights();
                float H(int cx, int cz)
                {
                    float v = hc[cz * st, cx * st] * data.size.y + pos.y;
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

        readonly Dictionary<Vector2Int, GameObject> meshChunks = new();
        readonly List<Vector3> mVerts = new();
        readonly List<int>[] mTris = { new(), new(), new(), new() };

        void BuildMesh(Terrain terrain)
        {
            land = terrain;
            var data = terrain.terrainData;
            int cells = (data.heightmapResolution - 1) / step;
            int chunks = Mathf.CeilToInt(cells / (float)chunkCells);
            for (int j = 0; j < chunks; j++)
                for (int i = 0; i < chunks; i++) BuildChunk(i, j);
        }

        /// <summary>Draw one piece of the hills (again), leaving out what's under the dirt fields and the country dig ground.</summary>
        void BuildChunk(int i, int j)
        {
            var key = new Vector2Int(i, j);
            if (meshChunks.TryGetValue(key, out var old) && old != null)
            {
                var omf = old.GetComponent<MeshFilter>();
                if (omf != null && omf.sharedMesh != null) Destroy(omf.sharedMesh);
                Destroy(old);
            }
            meshChunks.Remove(key);
            var terrain = land;
            var data = terrain.terrainData;
            int res = data.heightmapResolution;
            int cells = (res - 1) / step;
            float cs = data.size.x / cells;
            Vector3 pos = terrain.transform.position;
            int xa = i * chunkCells, xb = Mathf.Min(xa + chunkCells, cells);
            int za = j * chunkCells, zb = Mathf.Min(za + chunkCells, cells);
            int sx0 = xa * step, sz0 = za * step, sw = (xb - xa) * step + 1, sh = (zb - za) * step + 1;
            var h = data.GetHeights(sx0, sz0, sw, sh);
            float H(int cx, int cz) => h[cz * step - sz0, cx * step - sx0] * data.size.y;
            var verts = mVerts; var tris = mTris;
            verts.Clear(); foreach (var t in tris) t.Clear();
            for (int z = za; z < zb; z++)
                for (int x = xa; x < xb; x++)
                {
                    float wx0 = pos.x + x * cs, wz0 = pos.z + z * cs;
                    if (CellCovered(wx0, wz0, cs)) continue;
                    Vector3 a = P(x, z), b = P(x + 1, z), c = P(x, z + 1), d = P(x + 1, z + 1);
                    if (((x + z) & 1) == 0) { Tri(a, c, d, x, z, 0); Tri(a, d, b, x, z, 1); }
                    else { Tri(a, c, b, x, z, 0); Tri(b, c, d, x, z, 1); }
                }
            if (verts.Count == 0) return;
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
            meshChunks[key] = go;

            Vector3 P(int cx, int cz)
            {
                var v = new Vector3(cx * cs, H(cx, cz), cz * cs);
                // tuck the ground under the dirt field's edge so the two never fight (and a little under the country dig ground)
                float wx = pos.x + v.x, wz = pos.z + v.z;
                if (wx > excludeRect.xMin && wx < excludeRect.xMax && wz > excludeRect.yMin && wz < excludeRect.yMax) v.y -= 0.1f;
                else if (CountryGround.CoversInside(wx, wz)) v.y -= 0.03f;
                return v;
            }

            void Tri(Vector3 a, Vector3 b, Vector3 c, int x, int z, int half)
            {
                Vector3 n = Vector3.Cross(b - a, c - a).normalized;
                int cat;
                if (n.y < 0.78f) cat = 3; // rock on steep slopes
                else if (WorldGen.Generated && WorldGen.WaterEdge(pos.x + (a.x + b.x + c.x) / 3f, pos.z + (a.z + b.z + c.z) / 3f) < 0.8f) cat = 3; // (and the stony bed of a river or creek)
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
        static readonly List<Vector4> grassSpots = new(1023);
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
            // (Nov 29 2026, "check the log": a patch was 20-30 ms in a frame while driving, a ray down for each tuft one at a time)
            // the spots first, then all their rays down at once, run alongside on the other cores
            var spots = grassSpots; spots.Clear();
            for (int k = 0; k < n; k++)
            {
                float x = cx + (float)rng.NextDouble() * GrassChunk, z = cz + (float)rng.NextDouble() * GrassChunk;
                float s = 0.7f + (float)rng.NextDouble() * 0.7f, rot = (float)rng.NextDouble() * 360f;
                float u = (x - tp.x) / data.size.x, v = (z - tp.z) / data.size.z;
                if (u < 0f || u > 1f || v < 0f || v > 1f) continue;
                if (excludeRect.Contains(new Vector2(x, z))) continue;
                if (CountryGround.Covers(x, z)) continue; // (the country dig ground grows its own)
                if (noGrassRadius > 0f && Vector2.Distance(new Vector2(x, z), noGrassCenter) < noGrassRadius) continue;
                // a few bare patches (as on the field: about one in eight)
                if (Mathf.PerlinNoise(x * 0.06f + 3f, z * 0.06f + 9f) < 0.2f) continue;
                if (data.GetInterpolatedNormal(u, v).y < 0.8f) continue; // rock
                if (gen && (WorldGen.OnHighway(x, z, 1f) || WorldGen.WaterEdge(x, z) < 1.5f || WorldGen.OnForestRoad(x, z, 1.2f))) continue; // (no tuft's blades reach in over the dirt)
                float y = terrain.SampleHeight(new Vector3(x, 0f, z)) + tp.y;
                spots.Add(new Vector4(x, y, z, s + Mathf.Floor(rot) * 4f)); // (size 0.7-1.4 and the turn packed in one: w = s + 4 * whole degrees)
            }
            if (spots.Count > 0)
            {
                var cmds = new Unity.Collections.NativeArray<RaycastCommand>(spots.Count, Unity.Collections.Allocator.TempJob);
                var hits = new Unity.Collections.NativeArray<RaycastHit>(spots.Count, Unity.Collections.Allocator.TempJob);
                var qp = new QueryParameters(~0, false, QueryTriggerInteraction.Ignore, false);
                for (int k = 0; k < spots.Count; k++) cmds[k] = new RaycastCommand(new Vector3(spots[k].x, spots[k].y + 6f, spots[k].z), Vector3.down, qp, 7f);
                RaycastCommand.ScheduleBatch(cmds, hits, 32, 1).Complete();
                for (int k = 0; k < spots.Count; k++)
                {
                    var sp = spots[k]; float y = sp.y;
                    // something else on the ground here (a road, a building, a pad)
                    var hit = hits[k];
                    if (hit.collider != null && !(hit.collider is TerrainCollider) && hit.rigidbody == null && hit.point.y > y - 0.2f) continue;
                    float rot = Mathf.Floor(sp.w / 4f), s = sp.w - rot * 4f;
                    minY = Mathf.Min(minY, y); maxY = Mathf.Max(maxY, y);
                    list.Add(Matrix4x4.TRS(new Vector3(sp.x, y, sp.z), Quaternion.Euler(0f, rot, 0f), Vector3.one * s));
                }
                cmds.Dispose(); hits.Dispose();
            }
            TuftRenderer.Shuffle(list, key.x * 7919 + key.y * 104729);
            if (list.Count == 0) { minY = maxY = tp.y; }
            return (new Bounds(new Vector3(cx + GrassChunk / 2f, (minY + maxY) / 2f, cz + GrassChunk / 2f), new Vector3(GrassChunk, maxY - minY + 1.5f, GrassChunk)), list);
        }

        void Update()
        {
            if (grassTerrain == null || WorldGen.Busy) return;
            if (tuftMesh == null || tuftMaterial == null) { BuildGrass(grassTerrain); if (tuftMesh == null || tuftMaterial == null) return; }
            var cam = TuftRenderer.ActiveCamera();
            if (cam == null) return;
            Vector3 cp = cam.transform.position;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            float reach = grassDrawDistance + GrassChunk;
            // make the patches coming into range, a few a frame, nearest first
            var data = grassTerrain.terrainData; Vector3 tp = grassTerrain.transform.position;
            int i0 = Mathf.FloorToInt(tp.x / GrassChunk), i1 = Mathf.FloorToInt((tp.x + data.size.x - 0.01f) / GrassChunk);
            int j0 = Mathf.FloorToInt(tp.z / GrassChunk), j1 = Mathf.FloorToInt((tp.z + data.size.z - 0.01f) / GrassChunk);
            int ci = Mathf.FloorToInt(cp.x / GrassChunk), cj = Mathf.FloorToInt(cp.z / GrassChunk), rings = Mathf.CeilToInt(reach / GrassChunk);
            // (one time budget a frame for all the tiles together: each making 3 a frame was 27 patches, 50 ms frames, for
            // a while after a new big map)
            if (budgetFrame != Time.frameCount) { budgetFrame = Time.frameCount; budget.Restart(); madeThisFrame = 0; }
            int made = 0;
            for (int ring = 0; made < 3 && ring <= rings; ring++)
                for (int j = cj - ring; j <= cj + ring && made < 3; j++)
                    for (int i = ci - ring; i <= ci + ring && made < 3; i++)
                    {
                        if (madeThisFrame > 0 && budget.Elapsed.TotalMilliseconds > GrassBudgetMs) { made = 3; break; }
                        if (madeThisFrame > 0 && FPSBase.Core.MoveJobs.Spread) { made = 3; break; } // (Nov 29 2026: one a frame)
                        if (Mathf.Max(Mathf.Abs(i - ci), Mathf.Abs(j - cj)) != ring || i < i0 || i > i1 || j < j0 || j > j1) continue;
                        var key = new Vector2Int(i, j);
                        if (grass.ContainsKey(key)) continue;
                        if (new Vector2((i + 0.5f) * GrassChunk - cp.x, (j + 0.5f) * GrassChunk - cp.z).magnitude > reach) continue;
                        if (!FPSBase.Core.MoveJobs.Turn(FPSBase.Core.MoveJobs.Grass)) { made = 3; break; } // (the dig ground's turn this frame)
                        grass[key] = MakeGrassPatch(key); made++; madeThisFrame++;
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
            FPSBase.Core.LagParts.GrassMs += sw.Elapsed.TotalMilliseconds;
        }

        const double GrassBudgetMs = 2.0;
        static readonly System.Diagnostics.Stopwatch budget = new();
        static int budgetFrame = -1, madeThisFrame;

        /// <summary>Patches made so far, and how many tufts the patch at a spot has (-1: not made yet), for the test.</summary>
        public int GrassPatches => grass.Count;
        public int GrassTuftsAt(Vector3 p) { var k = new Vector2Int(Mathf.FloorToInt(p.x / GrassChunk), Mathf.FloorToInt(p.z / GrassChunk)); return grass.TryGetValue(k, out var g) ? g.m.Count : -1; }
    }
}
