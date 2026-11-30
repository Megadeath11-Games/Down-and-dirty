using UnityEngine;

namespace FPSBase.Mining
{
    /// <summary>
    /// (Nov 29 2026, "make it so that water can erode a dirt dam unless you have gravel mixed into it") What running water needs of the
    /// ground: how much loose (dug, dumped, pushed) dirt lies on a square and how much of it is gravel, and washing some of it off.
    /// Ground that was never dug (the bank, the river bed) isn't loose and isn't washed.
    /// </summary>
    public partial class DigSite
    {
        /// <summary>The loose dirt at a point: how thick it lies (m) and the share of it that's gravel (0..1).</summary>
        public float LooseAt(Vector3 world, out float gravelF)
        {
            gravelF = 0f;
            if (loose == null) return 0f;
            int x = Mathf.Clamp(Mathf.RoundToInt((world.x - origin.x) / cell), 1, res - 2), z = Mathf.Clamp(Mathf.RoundToInt((world.z - origin.z) / cell), 1, res - 2);
            float l = loose[z, x];
            if (l > 1e-4f) gravelF = Mathf.Clamp01(looseGravel[z, x] / (l * cellArea));
            return l;
        }

        /// <summary>Water washes loose dirt off the squares within `half` m of a point (a square of it), up to `thickness` m off each:
        /// only loose dirt, never the ground under it. Returns what came off.</summary>
        public MaterialLoad Wash(Vector3 world, float half, float thickness)
        {
            var got = new MaterialLoad();
            if (loose == null || thickness <= 0f) return got;
            int x0 = Mathf.Clamp(Mathf.RoundToInt((world.x - half - origin.x) / cell), 1, res - 2), x1 = Mathf.Clamp(Mathf.RoundToInt((world.x + half - origin.x) / cell), 1, res - 2);
            int z0 = Mathf.Clamp(Mathf.RoundToInt((world.z - half - origin.z) / cell), 1, res - 2), z1 = Mathf.Clamp(Mathf.RoundToInt((world.z + half - origin.z) / cell), 1, res - 2);
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    float t = Mathf.Min(thickness, loose[z, x]);
                    if (t <= 1e-4f) continue;
                    got.Add(Remove(x, z, t, float.MinValue));
                    Touch(x, z);
                }
            return got;
        }
    }
}
