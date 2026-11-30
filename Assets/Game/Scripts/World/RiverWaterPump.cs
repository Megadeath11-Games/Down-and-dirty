using UnityEngine;

namespace FPSBase.World
{
    /// <summary>
    /// (Nov 29 2026) A pump's hose in the water: water taken out of the squares round its end, or put in there. It's the window's own water,
    /// so what's taken leaves a hollow the river fills back in, and what's put in runs off downhill like any other.
    /// </summary>
    public partial class RiverWater
    {
        /// <summary>Take up to `m3` of water from round `p` (within `radius`), the deepest squares first. Returns what was taken (m3).</summary>
        public static float TakeAt(Vector3 p, float radius, float m3)
        {
            var w = Instance;
            if (w == null || !w.placed || m3 <= 0f) return 0f;
            w.Join();
            int cx = Mathf.FloorToInt((p.x - w.origin.x * ChunkM) / C), cz = Mathf.FloorToInt((p.z - w.origin.y * ChunkM) / C);
            int r = Mathf.Max(1, Mathf.CeilToInt(radius / C));
            float have = 0f;
            for (int z = cz - r; z <= cz + r; z++)
                for (int x = cx - r; x <= cx + r; x++)
                {
                    if (x < 0 || z < 0 || x >= N || z >= N || !w.ReadyAt(x, z)) continue;
                    have += Mathf.Max(0f, w.h[I(x, z)] - Wet);
                }
            have *= C * C;
            if (have <= 1e-6f) return 0f;
            float share = Mathf.Clamp01(m3 / have), took = 0f;
            for (int z = cz - r; z <= cz + r; z++)
                for (int x = cx - r; x <= cx + r; x++)
                {
                    if (x < 0 || z < 0 || x >= N || z >= N || !w.ReadyAt(x, z)) continue;
                    int i = I(x, z);
                    float d = Mathf.Max(0f, w.h[i] - Wet) * share;
                    w.h[i] -= d; took += d * C * C;
                    w.Activate(x, z);
                }
            return took;
        }

        /// <summary>Put `m3` of water in at `p` (spread over the squares within `radius`). Returns what went in (0 outside the window).</summary>
        public static float AddAt(Vector3 p, float radius, float m3)
        {
            var w = Instance;
            if (w == null || !w.placed || m3 <= 0f) return 0f;
            w.Join();
            int cx = Mathf.FloorToInt((p.x - w.origin.x * ChunkM) / C), cz = Mathf.FloorToInt((p.z - w.origin.y * ChunkM) / C);
            int r = Mathf.Max(0, Mathf.CeilToInt(radius / C));
            int n = 0;
            for (int z = cz - r; z <= cz + r; z++)
                for (int x = cx - r; x <= cx + r; x++)
                    if (x >= 0 && z >= 0 && x < N && z < N && w.ReadyAt(x, z)) n++;
            if (n == 0) return 0f;
            float each = m3 / (n * C * C);
            for (int z = cz - r; z <= cz + r; z++)
                for (int x = cx - r; x <= cx + r; x++)
                {
                    if (x < 0 || z < 0 || x >= N || z >= N || !w.ReadyAt(x, z)) continue;
                    w.h[I(x, z)] += each;
                    w.Activate(x, z);
                }
            w.hMax = Mathf.Max(w.hMax, each);
            return m3;
        }

        /// <summary>Is the window running round `p` (so water can be taken or put in there)?</summary>
        public static bool Covers(Vector3 p)
        {
            var w = Instance;
            if (w == null || !w.placed) return false;
            int x = Mathf.FloorToInt((p.x - w.origin.x * ChunkM) / C), z = Mathf.FloorToInt((p.z - w.origin.y * ChunkM) / C);
            return x >= 0 && z >= 0 && x < N && z < N && w.ReadyAt(x, z);
        }
    }
}
