using System.Collections.Generic;
using UnityEngine;

namespace FPSBase.Mining
{
    /// <summary>
    /// (Dec 10 2026, "a sticky bomb of sorts to throw onto the wall to explode the stone into rocks") A charge going off on or in the
    /// ground: it breaks a round hollow out of whatever's there (rock face, hard standing, plain dirt), the broken stone handed back
    /// to be thrown out as loose rocks and rubble. The ground it broke can be dug from then on (it isn't hard standing any more).
    /// Crown land isn't touched.
    /// </summary>
    public partial class DigSite
    {
        /// <summary>Where charges have gone off (centre, radius): the hard standing in them stays broken, also on a piece of the
        /// country made again later, after a load, and on a friend's game. Kept by <see cref="FPSBase.World.Blast"/>.</summary>
        public static readonly List<Vector4> Blasted = new();

        /// <summary>
        /// Break out a crater: a ball of radius `r` round `c` is taken out of the ground (a column whose top is up to `overhang` above the
        /// ball comes down with it, as a cliff above a blast would). Every ground the ball reaches is cut (the strips the country pieces
        /// share are cut the same in both, counted once). Returns the broken stone (m3 as it lay, bulked up as it comes out) and how
        /// many squares were crown land and left. `sample` gets a few points on the new crater floor (to throw the rocks from).
        /// </summary>
        public static MaterialLoad BlastAll(Vector3 c, float r, float overhang, out int crownLeft, List<Vector3> sample)
        {
            var got = new MaterialLoad(); crownLeft = 0;
            for (int i = 0; i < All.Count; i++)
            {
                var s = All[i];
                if (s == null || s.data == null || s.orig == null) continue;
                var b = s.SiteBounds;
                if (c.x + r < b.xMin || c.x - r > b.xMax || c.z + r < b.yMin || c.z - r > b.yMax) continue;
                got.Add(s.BlastHere(c, r, overhang, ref crownLeft, sample));
            }
            return got;
        }

        Rect SiteBounds => new Rect(origin.x, origin.z, (res - 1) * cell, (res - 1) * cell);

        MaterialLoad BlastHere(Vector3 c, float r, float overhang, ref int crownLeft, List<Vector3> sample)
        {
            var got = new MaterialLoad();
            Range(c, r, out int x0, out int z0, out int x1, out int z1);
            bool any = false;
            for (int z = Mathf.Max(1, z0); z <= Mathf.Min(res - 2, z1); z++)
                for (int x = Mathf.Max(1, x0); x <= Mathf.Min(res - 2, x1); x++)
                {
                    float dx = origin.x + x * cell - c.x, dz = origin.z + z * cell - c.z;
                    float d2 = dx * dx + dz * dz;
                    if (d2 >= r * r) continue;
                    float h = Mathf.Sqrt(r * r - d2);
                    float bottom = c.y - h, top = c.y + h;
                    float surf = Surf(x, z);
                    if (surf <= bottom + 0.005f || surf > top + overhang) continue;
                    if (noDig != null && noDig[z, x]) { if (Owns(x, z)) crownLeft++; continue; }
                    // (the hard standing here is broken now: it can be dug)
                    hard[z, x] = false;
                    var m = Remove(x, z, surf - bottom, bottom);
                    if (m.volume > 0f || loose[z, x] > 0f)
                    {
                        if (Owns(x, z)) got.Add(m);
                        trampled[z, x] = true; // (no grass in the hole)
                        packed[z, x] = 0f;
                        Touch(x, z);
                        any = true;
                        if (sample != null && Owns(x, z) && (sample.Count < 48) && (x + z) % 5 == 0) sample.Add(new Vector3(origin.x + x * cell, Surf(x, z), origin.z + z * cell));
                    }
                }
            if (any)
            {
                AfterGroundMoved(c, r, c);
                Boulder.Loosen(c, r + 0.8f);
            }
            return got;
        }

        /// <summary>The hard standing where charges went off is broken (called as a ground is set up, and when a blast is heard of).</summary>
        public void ApplyBlasted()
        {
            if (hard == null || Blasted.Count == 0) return;
            var b = SiteBounds;
            foreach (var v in Blasted)
            {
                float r = v.w;
                if (v.x + r < b.xMin || v.x - r > b.xMax || v.z + r < b.yMin || v.z - r > b.yMax) continue;
                Range(new Vector3(v.x, v.y, v.z), r, out int x0, out int z0, out int x1, out int z1);
                for (int z = Mathf.Max(0, z0); z <= Mathf.Min(res - 1, z1); z++)
                    for (int x = Mathf.Max(0, x0); x <= Mathf.Min(res - 1, x1); x++)
                    {
                        float dx = origin.x + x * cell - v.x, dz = origin.z + z * cell - v.z;
                        if (dx * dx + dz * dz < r * r) hard[z, x] = false;
                    }
            }
        }

        /// <summary>Every ground there is now: the hard standing where charges went off is broken.</summary>
        public static void ApplyBlastedAll()
        {
            for (int i = 0; i < All.Count; i++) { var s = All[i]; if (s != null && s.data != null) s.ApplyBlasted(); }
        }

        /// <summary>(tests) is the ground at `p` hard standing?</summary>
        public bool TestHard(Vector3 p)
        {
            if (hard == null || !Contains(p)) return false;
            int x = Mathf.Clamp(Mathf.RoundToInt((p.x - origin.x) / cell), 0, res - 1), z = Mathf.Clamp(Mathf.RoundToInt((p.z - origin.z) / cell), 0, res - 1);
            return hard[z, x];
        }
    }
}
