using UnityEngine;

namespace FPSBase.Mining
{
    /// <summary>Square-by-square looks at the ground, for the house foundations (pads and footing trenches).</summary>
    public partial class DigSite
    {
        /// <summary>The square a world point is on (false off the field).</summary>
        public bool CellOf(Vector3 p, out int x, out int z)
        {
            x = Mathf.RoundToInt((p.x - origin.x) / cell); z = Mathf.RoundToInt((p.z - origin.z) / cell);
            return data != null && x >= 1 && z >= 1 && x < res - 1 && z < res - 1;
        }

        /// <summary>The surface (loose dirt included) of a square.</summary>
        public float CellSurface(int x, int z) => Surf(x, z);

        /// <summary>(tests) cut the ground in a rectangle down to `heightAt(world x, world z)` (only ever lower; the
        /// loose dirt there goes too, and it stops at bedrock).</summary>
        public void TestCut(Vector3 center, float halfX, float halfZ, System.Func<float, float, float> heightAt)
        {
            Range(center, Mathf.Max(halfX, halfZ) * 1.42f, out int x0, out int z0, out int x1, out int z1);
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    float wx = origin.x + x * cell, wz = origin.z + z * cell;
                    if (Mathf.Abs(wx - center.x) > halfX || Mathf.Abs(wz - center.z) > halfZ) continue;
                    float y = Mathf.Max(heightAt(wx, wz), Floor(x, z) + 0.05f), s = Surf(x, z);
                    if (s > y) { Remove(x, z, s - y, y); Touch(x, z); }
                }
            AfterGroundMoved(center, Mathf.Max(halfX, halfZ) * 1.5f, center);
        }

        /// <summary>(tests) heap loose dirt in a rectangle up to `heightAt(world x, world z)` (only ever higher).</summary>
        public void TestFill(Vector3 center, float halfX, float halfZ, System.Func<float, float, float> heightAt)
        {
            Range(center, Mathf.Max(halfX, halfZ) * 1.42f, out int x0, out int z0, out int x1, out int z1);
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    float wx = origin.x + x * cell, wz = origin.z + z * cell;
                    if (Mathf.Abs(wx - center.x) > halfX || Mathf.Abs(wz - center.z) > halfZ) continue;
                    float y = heightAt(wx, wz), s = Surf(x, z);
                    if (y > s) { loose[z, x] += y - s; Touch(x, z); }
                }
        }

        /// <summary>(Dec 2026) the road on across the field to the heavy yard (World/RoadPaint): the ground under it isn't dug.</summary>
        void RoadHard()
        {
            float x0 = float.MaxValue, x1 = float.MinValue, z0 = float.MaxValue, z1 = float.MinValue;
            foreach (var p in FPSBase.World.RoadPaint.FieldRoute) { x0 = Mathf.Min(x0, p.x); x1 = Mathf.Max(x1, p.x); z0 = Mathf.Min(z0, p.y); z1 = Mathf.Max(z1, p.y); }
            int ax = Mathf.Clamp(Mathf.FloorToInt((x0 - 6f - origin.x) / cell), 0, res - 1), bx = Mathf.Clamp(Mathf.CeilToInt((x1 + 6f - origin.x) / cell), 0, res - 1);
            int az = Mathf.Clamp(Mathf.FloorToInt((z0 - 6f - origin.z) / cell), 0, res - 1), bz = Mathf.Clamp(Mathf.CeilToInt((z1 + 6f - origin.z) / cell), 0, res - 1);
            for (int z = az; z <= bz; z++)
                for (int x = ax; x <= bx; x++)
                    if (FPSBase.World.RoadPaint.OnFieldRoad(origin.x + x * cell, origin.z + z * cell, 0.3f)) { hard[z, x] = true; RoadCells++; }
        }
        /// <summary>(tests) squares under the field road.</summary>
        public int RoadCells { get; private set; }
        /// <summary>The ground's heights are there to be read.</summary>
        public bool GroundReady => native != null;

        /// <summary>Under a street or a house (can't be dug).</summary>
        public bool CellHard(int x, int z) => hard != null && hard[z, x];

        /// <summary>The squares a side, and a square's index (z * res + x) back to x, z.</summary>
        public int CellIndex(int x, int z) => z * res + x;
        public void CellXZ(int i, out int x, out int z) { x = i % res; z = i / res; }

        // squares with concrete in them: the ground's top is the concrete's, and it can't be dug below it
        float[,] solidFloor;

        /// <summary>Concrete in a square up to `y`: the ground comes up to it (any loose dirt it's poured on is buried), and digging stops there.</summary>
        public void SetSolid(int x, int z, float y, bool cut = false)
        {
            if (data == null || x < 1 || z < 1 || x > res - 2 || z > res - 2) return;
            if (solidFloor == null)
            {
                solidFloor = new float[res, res];
                for (int j = 0; j < res; j++) for (int i = 0; i < res; i++) solidFloor[j, i] = float.NaN;
            }
            if (cut && Surf(x, z) > y) Remove(x, z, Surf(x, z) - y, y); // screeded off flat
            if (native[z, x] < y)
            {
                if (loose[z, x] > 0f) Remove(x, z, loose[z, x], native[z, x]);
                native[z, x] = y;
            }
            solidFloor[z, x] = y;
            Touch(x, z);
        }

        /// <summary>The square's diggable again (the site was given up).</summary>
        public void ClearSolid(int x, int z)
        {
            if (solidFloor == null || x < 1 || z < 1 || x > res - 2 || z > res - 2) return;
            solidFloor[z, x] = float.NaN;
        }

        public bool CellSolid(int x, int z) => solidFloor != null && !float.IsNaN(solidFloor[z, x]);
    }
}
