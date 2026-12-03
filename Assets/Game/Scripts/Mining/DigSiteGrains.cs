using UnityEngine;

namespace FPSBase.Mining
{
    /// <summary>The dig site's side of the grain dirt (FPSBase.Grains, Nakusp Logging's grains): where the ground starts, and grains landing in it.</summary>
    public partial class DigSite
    {
        /// <summary>World position of the ground's first point.</summary>
        public Vector3 Origin => origin;

        /// <summary>A grain of dirt at rest turns back into ground: its dirt goes into the loose layer, split over the four ground points round where it lay (one point alone stood up in a spike).</summary>
        /// <summary>(tests) false: a clod turns into ground on the four ground points round it only (the old way).</summary>
        public static bool LandSpread = true;
        static readonly float[] landW = new float[25];

        public void GrainLand(Vector3 bottom, MaterialLoad l)
        {
            if (l.IsEmpty) return;
            float fx = (bottom.x - origin.x) / cell, fz = (bottom.z - origin.z) / cell;
            // (Dec 2 2026, "dosent leave the ground smooth enough") a clod is loose dirt, not a stone: where it comes to rest it settles
            // in over the ground about two squares round it (most in the middle, none onto ground standing a hand higher than where it
            // lay), so the clods left along a cut make an even skin of loose dirt. Put on the four points round it only, one clod was a
            // lump 4 to 16 cm high on 13 cm squares, and a scraped strip was left pimpled
            if (LandSpread)
            {
                int cx = Mathf.RoundToInt(fx), cz = Mathf.RoundToInt(fz);
                float reach = 2.3f, sum = 0f; int n = 0;
                for (int dz = -2; dz <= 2; dz++)
                    for (int dx = -2; dx <= 2; dx++, n++)
                    {
                        landW[n] = 0f;
                        int x = cx + dx, z = cz + dz;
                        if (x < 1 || z < 1 || x > res - 2 || z > res - 2) continue;
                        float d = Mathf.Sqrt((x - fx) * (x - fx) + (z - fz) * (z - fz));
                        if (d >= reach || Surf(x, z) > bottom.y + 0.1f) continue;
                        float w = 1f - d / reach; w *= w;
                        landW[n] = w; sum += w;
                    }
                if (sum > 1e-4f)
                {
                    softMark = true;
                    n = 0;
                    for (int dz = -2; dz <= 2; dz++)
                        for (int dx = -2; dx <= 2; dx++, n++)
                            if (landW[n] > 0f) AddLoose(cx + dx, cz + dz, l.Scaled(landW[n] / sum));
                    softMark = false;
                    return;
                }
            }
            int x0 = Mathf.FloorToInt(fx), z0 = Mathf.FloorToInt(fz);
            float tx = fx - x0, tz = fz - z0;
            float w00 = (1f - tx) * (1f - tz), w10 = tx * (1f - tz), w01 = (1f - tx) * tz, w11 = tx * tz;
            softMark = true; // (clods coming to rest: the ground under a heap is redrawn a few times a second, not every frame)
            if (w00 > 1e-4f) AddLoose(x0, z0, l.Scaled(w00));
            if (w10 > 1e-4f) AddLoose(x0 + 1, z0, l.Scaled(w10));
            if (w01 > 1e-4f) AddLoose(x0, z0 + 1, l.Scaled(w01));
            if (w11 > 1e-4f) AddLoose(x0 + 1, z0 + 1, l.Scaled(w11));
            softMark = false;
        }
    }
}
