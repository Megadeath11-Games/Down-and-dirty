using FPSBase.Mining;
using UnityEngine;

namespace FPSBase.Vehicles
{
    /// <summary>Finds a clear patch of ground big enough for a machine (deliveries, tows, unsticking).</summary>
    public static class VehicleSpot
    {
        static readonly Collider[] hits = new Collider[64];

        /// <summary>Local-space bounds of everything that renders on `root` (its footprint and height).</summary>
        public static Bounds LocalBounds(Transform root)
        {
            bool any = false; var b = new Bounds(Vector3.zero, Vector3.zero);
            foreach (var r in root.GetComponentsInChildren<Renderer>())
            {
                if (r is ParticleSystemRenderer || r is LineRenderer || r is TrailRenderer) continue;
                var wb = r.bounds;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 c = root.InverseTransformPoint(new Vector3((i & 1) == 0 ? wb.min.x : wb.max.x, (i & 2) == 0 ? wb.min.y : wb.max.y, (i & 4) == 0 ? wb.min.z : wb.max.z));
                    if (!any) { b = new Bounds(c, Vector3.zero); any = true; } else b.Encapsulate(c);
                }
            }
            if (!any) b = new Bounds(new Vector3(0f, 1f, 0f), new Vector3(2.5f, 2f, 4f));
            return b;
        }

        /// <summary>Would a machine with local bounds `lb` fit standing at ground point `at` facing `yaw`?</summary>
        public static bool IsClear(Vector3 at, float yaw, Bounds lb, Transform ignore, float margin = 0.4f) => IsClear(at, yaw, lb, ignore, margin, false);

        /// <summary>As above; `flat` = only near-level ground (about 5° at most), not just "not a steep slope".</summary>
        public static bool IsClear(Vector3 at, float yaw, Bounds lb, Transform ignore, float margin, bool flat)
        {
            var rot = Quaternion.Euler(0f, yaw, 0f);
            Vector3 half = new Vector3(lb.extents.x + margin, Mathf.Max(0.3f, lb.extents.y * 0.5f), lb.extents.z + margin);
            // a box from a little above the ground up through the machine's height
            Vector3 c = at + rot * new Vector3(lb.center.x, 0f, lb.center.z) + Vector3.up * (0.4f + half.y);
            int n = Physics.OverlapBoxNonAlloc(c, half, hits, rot, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var h = hits[i];
                if (h == null || h is TerrainCollider) continue;
                if (ignore != null && h.transform.IsChildOf(ignore)) continue;
                if (h.GetComponentInParent<DirtPile>() != null) continue;
                if (h is CharacterController) continue;
                return false; // another machine, a rock, a building, a fence...
            }
            // not on a steep slope or into a pit: the corners shouldn't differ much in height
            if (Raised(at)) return false;
            float lo = float.MaxValue, hi = float.MinValue;
            for (int i = 0; i < 4; i++)
            {
                Vector3 k = at + rot * new Vector3(lb.center.x + ((i & 1) == 0 ? -1f : 1f) * lb.extents.x, 0f, lb.center.z + ((i & 2) == 0 ? -1f : 1f) * lb.extents.z);
                var g = Floor(k);
                lo = Mathf.Min(lo, g.y); hi = Mathf.Max(hi, g.y);
            }
            return hi - lo < (flat ? Mathf.Max(0.3f, lb.size.z * 0.09f) : Mathf.Max(0.8f, lb.size.z * 0.25f));
        }

        static readonly RaycastHit[] under = new RaycastHit[32];
        /// <summary>
        /// (Dec 2026) The ground a machine stands on at `p`: under a roof, not on it. GroundAt takes the highest static
        /// surface, so a tow to the fuel pump set the pickup down on top of the pump's canopy roof (5.7 m up), and its
        /// bowser, set down behind it off the edge of the roof, fell off when it was unhitched. This takes the terrain
        /// (or the lowest solid surface) and anything sat on it (a road, a slab, the pump island), never something with a storey of
        /// open air under it. In the dig field it's the dirt's own surface.
        /// </summary>
        public static Vector3 Floor(Vector3 p)
        {
            var site = DigSite.At(p);
            // (Dec 8 2026) only when it's down at the dirt: the tests' pads float high above the dig field, and a truck repositioned
            // up there was set down on whatever dirt lay 400 m below it
            if (site != null && site.Contains(p)) { Vector3 dirt = VehicleDealer.GroundAt(p); if (p.y - dirt.y < 20f) return dirt; }
            int n = Physics.RaycastNonAlloc(new Vector3(p.x, p.y + 60f, p.z), Vector3.down, under, 120f, ~0, QueryTriggerInteraction.Ignore);
            // (the terrain is the ground where there is any: nothing that might lie under it counts)
            float low = float.MaxValue, terrain = float.MinValue;
            for (int i = 0; i < n; i++)
            {
                if (under[i].rigidbody != null) continue;
                low = Mathf.Min(low, under[i].point.y);
                if (under[i].collider is TerrainCollider) terrain = Mathf.Max(terrain, under[i].point.y);
            }
            if (terrain > float.MinValue) low = terrain;
            if (low == float.MaxValue) return VehicleDealer.GroundAt(p);
            float best = low;
            for (int i = 0; i < n; i++) if (under[i].rigidbody == null && under[i].point.y < low + 1.5f) best = Mathf.Max(best, under[i].point.y);
            p.y = best;
            return p;
        }

        /// <summary>Is `g` on top of something (a roof) rather than the ground?</summary>
        static bool Raised(Vector3 g) => Floor(g).y < g.y - 1.5f;

        /// <summary>The clear spot nearest `near` (searching rings outward), on the ground. Falls back to `near`.</summary>
        public static Vector3 FindFree(Vector3 near, float yaw, Bounds lb, Transform ignore, float maxRadius = 40f)
        {
            Vector3 g = Floor(near);
            // level ground first (set down on a hillside, a truck and its trailer came to rest at different angles);
            // only if there's none near enough, any ground that isn't too steep
            for (int pass = 0; pass < 2; pass++)
            {
                bool flat = pass == 0;
                if (IsClear(g, yaw, lb, ignore, 0.4f, flat)) return g;
                float step = Mathf.Max(1.5f, Mathf.Min(lb.size.x, lb.size.z) * 0.6f);
                for (float rad = step; rad <= maxRadius; rad += step)
                {
                    int count = Mathf.Max(8, Mathf.CeilToInt(2f * Mathf.PI * rad / step));
                    for (int i = 0; i < count; i++)
                    {
                        float a = i / (float)count * Mathf.PI * 2f;
                        Vector3 p = Floor(near + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * rad);
                        if (IsClear(p, yaw, lb, ignore, 0.4f, flat)) return p;
                    }
                }
            }
            return g;
        }
    }
}
