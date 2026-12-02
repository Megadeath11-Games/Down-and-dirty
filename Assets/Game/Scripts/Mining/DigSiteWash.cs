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

        /// <summary>(Dec 2026) A rock sat in the ground coming loose: the ground under it goes down to its underside (a hollow its
        /// shape: `shape`'s underside, felt for from below, or else an upside-down half egg in the box `rock`), so it isn't shoved up out
        /// of the dirt it was sat in. What's cut was rock, not dirt: it isn't kept. Returns how much came out (m³).</summary>
        public float Socket(Bounds rock, Collider shape = null)
        {
            if (loose == null) return 0f;
            Vector3 c = rock.center, e = rock.extents;
            float Under(float wx, float wz)
            {
                if (shape != null)
                {
                    // (the ground between two of its points is a straight line: under a rounded underside it'd cut into the rock, so
                    // each point goes as low as the underside anywhere within half a square of it)
                    float lo = float.MaxValue; float hc = cell * 0.5f;
                    for (int k = 0; k < 5; k++)
                    {
                        float px = wx + (k == 1 ? hc : k == 2 ? -hc : 0f), pz = wz + (k == 3 ? hc : k == 4 ? -hc : 0f);
                        if (shape.Raycast(new Ray(new Vector3(px, rock.min.y - 1f, pz), Vector3.up), out var hit, rock.size.y + 2f)) lo = Mathf.Min(lo, hit.point.y);
                    }
                    return lo < float.MaxValue ? lo - 0.015f : float.MaxValue;
                }
                float u = (wx - c.x) / e.x, v = (wz - c.z) / e.z, d2 = u * u + v * v;
                return d2 >= 1f ? float.MaxValue : c.y - e.y * Mathf.Sqrt(1f - d2);
            }
            if (e.x < 0.05f || e.z < 0.05f) return 0f;
            // (felt for: the sides of the hollow slope off at about 35 degrees, as dirt round a rock does, not a step it'd have to climb)
            const int Ramp = 3;
            float pad = shape != null ? cell * (Ramp + 1) : 0f;
            int x0 = Mathf.Clamp(Mathf.FloorToInt((c.x - e.x - pad - origin.x) / cell), 1, res - 2), x1 = Mathf.Clamp(Mathf.CeilToInt((c.x + e.x + pad - origin.x) / cell), 1, res - 2);
            int z0 = Mathf.Clamp(Mathf.FloorToInt((c.z - e.z - pad - origin.z) / cell), 1, res - 2), z1 = Mathf.Clamp(Mathf.CeilToInt((c.z + e.z + pad - origin.z) / cell), 1, res - 2);
            float cut = 0f;
            int w = x1 - x0 + 1, hgt = z1 - z0 + 1;
            var low = new float[hgt, w];
            for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++) low[z - z0, x - x0] = Under(origin.x + x * cell, origin.z + z * cell);
            if (shape != null)
            {
                var o = (float[,])low.Clone();
                for (int z = 0; z < hgt; z++)
                    for (int x = 0; x < w; x++)
                    {
                        if (o[z, x] != float.MaxValue) continue;
                        float best = float.MaxValue;
                        for (int j = -Ramp; j <= Ramp; j++)
                            for (int i = -Ramp; i <= Ramp; i++)
                            {
                                int xx = x + i, zz = z + j;
                                if (xx < 0 || zz < 0 || xx >= w || zz >= hgt || o[zz, xx] == float.MaxValue) continue;
                                best = Mathf.Min(best, o[zz, xx] + 0.7f * cell * Mathf.Sqrt(i * i + j * j));
                            }
                        low[z, x] = best;
                    }
            }
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    if (hard[z, x]) continue;
                    float under = low[z - z0, x - x0];
                    if (under == float.MaxValue) continue;
                    float t = Surf(x, z) - under;
                    if (t <= 0.005f) continue;
                    cut += Remove(x, z, t, float.MinValue).volume;
                    Touch(x, z);
                }
            return cut;
        }
    }
}
