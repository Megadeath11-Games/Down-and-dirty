using FPSBase.Mining;
using UnityEngine;

namespace FPSBase.Grains
{
    /// <summary>Helpers for the machines: this game's dirt (a MaterialLoad) in and out of grains.</summary>
    public static class GrainDig
    {
        /// <summary>The grain dirt can run here (switched on, the graphics card can compute, and not in a game with friends: each game's grains are its own, so the dirt would come out different on each).</summary>
        // (Nov 28 2026, "i want every clod accurate if he sees it in his bucket i see it in his bucket") with friends too: each game's grains are
        // its own machines', and it sends them to the others (GrainNet), who draw them where it has them
        public static bool Wanted => GrainSim.Wanted;
        static float friendsAt = -9f; static bool friends;
        /// <summary>A friend is in the game with you (a multiplayer world on your own counts as single player here). Looked up once a second.</summary>
        public static bool WithFriends
        {
            get
            {
                if (!FPSBase.Net.NetSession.InSession) return false;
                if (UnityEngine.Time.unscaledTime - friendsAt > 1f || friendsAt < 0f)
                {
                    friendsAt = UnityEngine.Time.unscaledTime;
                    var ns = FPSBase.Net.NetSession.Instance;
                    friends = ns == null || ns.CrewSize > 1;
                }
                return friends;
            }
        }

        /// <summary>
        /// Dirt `load` was just cut out of the ground over a square of half-width `half` round `at` (at.y = the new
        /// surface, `surf` = the old one): it becomes grains in the slab it came from, split into its soils, carrying its gold.
        /// </summary>
        public static void Emit(this GrainSim sim, Vector3 at, float half, float surf, MaterialLoad load)
        {
            if (sim == null || load.IsEmpty) return;
            float v = load.volume - load.rock;
            if (v <= 1e-6f) return;
            float grade = load.goldGrams / v;
            float sand = Mathf.Clamp(load.sand, 0f, v), gravel = Mathf.Clamp(load.gravel, 0f, v - sand), clay = Mathf.Clamp(load.clay, 0f, v - sand - gravel);
            float top = v - sand - gravel - clay;
            GrainSim.EmitDamp = DampAt(at);
            if (top > 1e-6f) sim.Emit(at, half, surf, top, GrainSoil.Topsoil, grade);
            if (clay > 1e-6f) sim.Emit(at, half, surf, clay, GrainSoil.Clay, grade);
            if (sand > 1e-6f) sim.Emit(at, half, surf, sand, GrainSoil.Sand, grade);
            if (gravel > 1e-6f) sim.Emit(at, half, surf, gravel, GrainSoil.Gravel, grade);
            GrainSim.EmitDamp = 0;
        }

        /// <summary>(tests) false: no dirt comes out of the ground damp.</summary>
        public static bool DampDirt = true;
        /// <summary>
        /// (Dec 2026, "make the clods stick together if they are more damp or wet or are clay. they should stick together on there own")
        /// How damp the dirt cut at a place is, 0 (dry: the top of the ground) to 3 (wet through). Wet ground (rain, a cut below the water
        /// table, a river's edge) by how wet it is; and dirt from more than 0.8 m under where the ground first lay is a little damp, as
        /// it is down any hole.
        /// </summary>
        public static int DampAt(Vector3 at)
        {
            if (!DampDirt) return 0;
            var site = GrainGround.Site != null && GrainGround.Site.Contains(at) ? GrainGround.Site : DigSite.At(at);
            if (site == null) return 0;
            float wet = site.WetnessAt(at);
            if (wet >= 0.7f) return 3;
            if (wet >= 0.3f) return 2;
            return site.OriginalY(at) - at.y > 0.8f ? 1 : 0;
        }

        /// <summary>
        /// A machine's steel as boxes for the grains: its sample points (in the tool's frame) gathered on a grid of `cell`
        /// and merged into as few boxes as the grid allows (runs along x, then rows along z, then slabs along y).
        /// </summary>
        public static System.Collections.Generic.List<GrainTool.Box> BoxesFromPoints(Vector3[] pts, float cell, float skin, int maxBoxes)
        {
            var list = new System.Collections.Generic.List<GrainTool.Box>();
            if (pts == null || pts.Length == 0) return list;
            for (int attempt = 0; attempt < 6; attempt++, cell *= 1.3f)
            {
                list.Clear();
                var b = new Bounds(pts[0], Vector3.zero);
                foreach (var p in pts) b.Encapsulate(p);
                int nx = Mathf.Max(1, Mathf.CeilToInt(b.size.x / cell) + 1), ny = Mathf.Max(1, Mathf.CeilToInt(b.size.y / cell) + 1), nz = Mathf.Max(1, Mathf.CeilToInt(b.size.z / cell) + 1);
                var occ = new bool[nx, ny, nz];
                foreach (var p in pts)
                {
                    int ix = Mathf.Clamp(Mathf.FloorToInt((p.x - b.min.x) / cell), 0, nx - 1), iy = Mathf.Clamp(Mathf.FloorToInt((p.y - b.min.y) / cell), 0, ny - 1), iz = Mathf.Clamp(Mathf.FloorToInt((p.z - b.min.z) / cell), 0, nz - 1);
                    occ[ix, iy, iz] = true;
                }
                var used = new bool[nx, ny, nz];
                for (int y = 0; y < ny; y++)
                    for (int z = 0; z < nz; z++)
                        for (int x = 0; x < nx; x++)
                        {
                            if (!occ[x, y, z] || used[x, y, z]) continue;
                            int x1 = x; while (x1 + 1 < nx && occ[x1 + 1, y, z] && !used[x1 + 1, y, z]) x1++;
                            int z1 = z;
                            bool Row(int zz, int yy) { for (int xx = x; xx <= x1; xx++) if (!occ[xx, yy, zz] || used[xx, yy, zz]) return false; return true; }
                            while (z1 + 1 < nz && Row(z1 + 1, y)) z1++;
                            int y1 = y;
                            bool Slab(int yy) { for (int zz = z; zz <= z1; zz++) if (!Row(zz, yy)) return false; return true; }
                            while (y1 + 1 < ny && Slab(y1 + 1)) y1++;
                            for (int yy = y; yy <= y1; yy++) for (int zz = z; zz <= z1; zz++) for (int xx = x; xx <= x1; xx++) used[xx, yy, zz] = true;
                            Vector3 lo = b.min + new Vector3(x, y, z) * cell, hi = b.min + new Vector3(x1 + 1, y1 + 1, z1 + 1) * cell;
                            list.Add(new GrainTool.Box { c = (lo + hi) * 0.5f, h = (hi - lo) * 0.5f + Vector3.one * skin, q = Quaternion.identity });
                        }
                if (list.Count <= maxBoxes) return list;
            }
            if (list.Count > maxBoxes) list.RemoveRange(maxBoxes, list.Count - maxBoxes);
            return list;
        }
    }
}
