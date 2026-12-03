using System.Collections.Generic;
using FPSBase.Vehicles;
using UnityEngine;

namespace FPSBase.EditorTools
{
    /// <summary>
    /// (Dec 2026, "also put the quick hitch to use. add a new clean up bucket. wider then the current ones. excavator specific")
    /// Each skinned excavator's clean-up (ditching / grading) bucket, made to its own digging bucket: hung off the same hitch (its top
    /// plate up against the hitch's underside, its cutting edge out where the digging bucket's teeth are), about two thirds wider,
    /// shallower, a long flat floor to a straight cutting edge with no teeth, in the machine's own paint. MiniExcavatorBuckets.cs
    /// swaps it on and off.
    /// </summary>
    public static partial class ProjectBootstrap
    {
        /// <summary>How much wider the clean-up bucket is than the digging bucket.</summary>
        const float CleanWide = 1.65f;
        /// <summary>How deep it is (from its mouth to its back) against the digging bucket.</summary>
        const float CleanDeep = 0.7f;

        /// <summary>
        /// The 50 t's and the 100 t's models have the bucket and the hitch in one part: the bucket (the wide plates) goes on a node of its
        /// own under the hitch, as the 5 t's and the 20 t's models already have it, so it can come off. Before the meshes are made.
        /// </summary>
        static void SkinHitchSplit(Skin s, Dictionary<string, Transform> map)
        {
            if (map.ContainsKey("bucketDig") || !map.ContainsKey("bucket") || !s.parts.TryGetValue("bucket", out var parts)) return;
            float bw = s.V("bucketWidth", 1f);
            var dig = new List<SkChunk>(); var hitch = new List<SkChunk>();
            foreach (var ch in parts)
            {
                float mx = 0f; foreach (var v in ch.v) mx = Mathf.Max(mx, Mathf.Abs(v.x));
                // (the hitch: the narrow pieces between the pins; the bucket's plates go out to its full width)
                (mx <= 0.45f * bw && ch.v.Length >= 200 ? hitch : dig).Add(ch);
            }
            if (dig.Count == 0 || hitch.Count == 0) return;
            foreach (var ch in dig) ch.name = "bucketDig";
            s.parts["bucket"] = hitch; s.parts["bucketDig"] = dig;
            map["bucketDig"] = Node(map["bucket"], "bucketDig", Vector3.zero);
        }

        /// <summary>The clean-up bucket for excavator `ex` (after its digging bucket, markers and tool boxes are made): built stowed.</summary>
        static void SkinCleanBucket(Skin s, Dictionary<string, Transform> map, Transform root, MiniExcavator ex)
        {
            if (!map.TryGetValue("bucket", out var shape) || !map.TryGetValue("bucketDig", out var digNode)) return;
            if (!s.parts.TryGetValue("bucketDig", out var digParts) || !s.parts.TryGetValue("bucket", out var hitchParts)) return;
            var tipM = s.Marker("BucketTip");
            if (tipM == null) return;
            // the digging bucket and the hitch, in the bucket shape's frame
            Vector3 dOff = digNode.localPosition;
            var dig = new List<Vector3>(); var hitch = new List<Vector3>();
            foreach (var ch in digParts) foreach (var v in ch.v) dig.Add(v + dOff);
            foreach (var ch in hitchParts) foreach (var v in ch.v) hitch.Add(v);
            if (dig.Count < 10 || hitch.Count < 10) return;
            float wd = 0f, hy = float.MaxValue, hz = float.MaxValue;
            foreach (var v in dig) wd = Mathf.Max(wd, Mathf.Abs(v.x) * 2f);
            foreach (var v in hitch) { hy = Mathf.Min(hy, v.y); hz = Mathf.Min(hz, v.z); }
            // side view (z, y): the top plate's front edge under the front of the hitch, the cutting edge on the line out to the teeth
            Vector2 F = new Vector2(hz + 0.02f, hy - 0.01f), T0 = new Vector2(tipM.pos[2], tipM.pos[1]);
            Vector2 T = F + (T0 - F) * 0.93f;
            float Lm = (T - F).magnitude;
            Vector2 u = (T - F) / Lm, n = new Vector2(-u.y, u.x);
            if (n.x < 0f) n = -n; // (toward the bucket's back)
            float dd = 0f; foreach (var v in dig) dd = Mathf.Max(dd, Vector2.Dot(new Vector2(v.z, v.y) - F, n));
            float D = dd * CleanDeep;
            Vector2 X(float sAlong, float d) => F + u * (sAlong * Lm) + n * d;
            // its inside: the top plate back from the front edge, round the back, down a long flat floor to the edge
            float topLen = 0.9f * D / Mathf.Max(0.3f, n.x);
            Vector2 P1 = F + new Vector2(topLen, 0f);
            float s1 = Vector2.Dot(P1 - F, u) / Lm;
            var ctrl = new List<Vector2> { P1, X(Mathf.Max(s1 + 0.05f, 0.2f), 0.99f * D), X(0.5f, 0.95f * D), X(0.76f, 0.46f * D), T };
            var ext = new List<Vector2>(ctrl); ext.Insert(0, ctrl[0] - (ctrl[1] - ctrl[0])); ext.Add(ctrl[ctrl.Count - 1] + (ctrl[ctrl.Count - 1] - ctrl[ctrl.Count - 2]));
            var P = new List<Vector2> { F };
            for (int i = 1; i < ext.Count - 2; i++)
                for (int k = 0; k < 8; k++)
                {
                    float t = k / 8f;
                    Vector2 p0 = ext[i - 1], p1 = ext[i], p2 = ext[i + 1], p3 = ext[i + 2];
                    P.Add(0.5f * (2f * p1 + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t * t + (-p0 + 3f * p1 - 3f * p2 + p3) * t * t * t));
                }
            P.Add(T);
            float wc = wd * CleanWide, th = Mathf.Clamp(0.022f * Lm, 0.02f, 0.07f);
            Vector2 cen = Vector2.zero; foreach (var p in P) cen += p; cen /= P.Count;
            // each point's outward way (away from the inside), and the outer face a plate's thickness out
            var N = new List<Vector2>(); var O = new List<Vector2>();
            for (int i = 0; i < P.Count; i++)
            {
                Vector2 a = P[Mathf.Max(0, i - 1)], b = P[Mathf.Min(P.Count - 1, i + 1)], tg = (b - a).normalized, nn = new Vector2(-tg.y, tg.x);
                if (Vector2.Dot(nn, P[i] - cen) < 0f) nn = -nn;
                N.Add(nn); O.Add(P[i] + nn * th);
            }

            // ---- the meshes, flat shaded, one list per material
            int Mat(string name, int fb) { for (int i = 0; i < s.d.mats.Length; i++) if (s.d.mats[i].name == name) return i; return fb; }
            int paint = Mat("paint", 0), wear = Mat("wear", paint), steel = Mat("steel", wear);
            var geo = new Dictionary<int, (List<Vector3> v, List<Vector3> nr, List<int> i)>();
            Vector3 V3(Vector2 p, float x) => new Vector3(x, p.y, p.x);
            void Quad(int mat, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 want)
            {
                if (!geo.TryGetValue(mat, out var g)) geo[mat] = g = (new List<Vector3>(), new List<Vector3>(), new List<int>());
                Vector3 nr = Vector3.Cross(b - a, c - a);
                if (nr.sqrMagnitude < 1e-12f) nr = want;
                bool flip = Vector3.Dot(nr, want) < 0f;
                nr = (flip ? -nr : nr).normalized;
                int o = g.v.Count;
                g.v.Add(a); g.v.Add(b); g.v.Add(c); g.v.Add(d);
                for (int k = 0; k < 4; k++) g.nr.Add(nr);
                // (a triangle a, b, c faces along (b - a) x (c - a) in Unity)
                if (!flip) { g.i.Add(o); g.i.Add(o + 1); g.i.Add(o + 2); g.i.Add(o); g.i.Add(o + 2); g.i.Add(o + 3); }
                else { g.i.Add(o); g.i.Add(o + 2); g.i.Add(o + 1); g.i.Add(o); g.i.Add(o + 3); g.i.Add(o + 2); }
            }
            void Tri(int mat, Vector3 a, Vector3 b, Vector3 c, Vector3 want) => Quad(mat, a, b, c, c, want);
            void Box(int mat, Vector3 c, Vector3 ax, Vector3 ay, Vector3 az)
            {
                for (int k = 0; k < 3; k++)
                {
                    Vector3 f = k == 0 ? ax : k == 1 ? ay : az, g1 = k == 0 ? ay : k == 1 ? az : ax, g2 = k == 0 ? az : k == 1 ? ax : ay;
                    foreach (int sg in new[] { -1, 1 })
                    {
                        Vector3 m = c + f * sg;
                        Quad(mat, m - g1 - g2, m + g1 - g2, m + g1 + g2, m - g1 + g2, f * sg);
                    }
                }
            }
            float hO = wc * 0.5f, hI = hO - th;
            for (int i = 0; i + 1 < P.Count; i++)
            {
                Vector2 sn = (N[i] + N[i + 1]).normalized;
                Vector3 wantOut = new Vector3(0f, sn.y, sn.x);
                // the shell: painted outside, bare worn steel inside
                Quad(paint, V3(O[i], -hO), V3(O[i + 1], -hO), V3(O[i + 1], hO), V3(O[i], hO), wantOut);
                Quad(wear, V3(P[i], -hI), V3(P[i + 1], -hI), V3(P[i + 1], hI), V3(P[i], hI), -wantOut);
                // the side plates, outside and inside faces, in pieces from the middle of the bucket's side
                foreach (int sg in new[] { -1, 1 })
                {
                    Tri(paint, V3(cen, sg * hO), V3(O[i], sg * hO), V3(O[i + 1], sg * hO), new Vector3(sg, 0f, 0f));
                    Tri(wear, V3(cen, sg * hI), V3(P[i], sg * hI), V3(P[i + 1], sg * hI), new Vector3(-sg, 0f, 0f));
                }
            }
            {
                // the side plates out to the mouth (the line from the top plate's front edge to the cutting edge), and their front edges
                Vector2 mouthOut = -n;
                foreach (int sg in new[] { -1, 1 })
                {
                    Tri(paint, V3(cen, sg * hO), V3(O[P.Count - 1], sg * hO), V3(O[0], sg * hO), new Vector3(sg, 0f, 0f));
                    Tri(wear, V3(cen, sg * hI), V3(P[P.Count - 1], sg * hI), V3(P[0], sg * hI), new Vector3(-sg, 0f, 0f));
                    float x0 = sg * hI, x1 = sg * hO;
                    Quad(paint, V3(O[0], x0), V3(O[P.Count - 1], x0), V3(O[P.Count - 1], x1), V3(O[0], x1), new Vector3(0f, mouthOut.y, mouthOut.x));
                }
                // the top plate's front edge
                Vector2 fwd = (P[0] - P[1]).normalized;
                Quad(paint, V3(P[0], -hO), V3(O[0], -hO), V3(O[0], hO), V3(P[0], hO), new Vector3(0f, fwd.y, fwd.x));
            }
            // the cutting edge: a straight bar right across, bolted on the end of the floor (no teeth)
            Vector2 fl = (T - P[P.Count - 4]).normalized, fn = N[P.Count - 1];
            float barL = 0.07f * Lm, barT = th * 0.9f;
            Vector2 bc = T - fl * (barL * 0.35f) + fn * (th * 0.5f);
            Box(steel, V3(bc, 0f), new Vector3(hO + th * 0.4f, 0f, 0f), new Vector3(0f, fl.y, fl.x) * barL * 0.5f, new Vector3(0f, fn.y, fn.x) * barT);
            // two wear strips under the floor, from the heel to near the edge
            int heel = P.Count * 3 / 5;
            for (int sg = -1; sg <= 1; sg += 2)
                for (int i = heel; i + 2 < P.Count - 1; i++)
                {
                    Vector2 a = O[i] + N[i] * th * 0.5f, b = O[i + 1] + N[i + 1] * th * 0.5f, dir = b - a;
                    float len = dir.magnitude; if (len < 1e-4f) continue;
                    Vector2 mid = (a + b) * 0.5f, nn = (N[i] + N[i + 1]).normalized;
                    Box(wear, V3(mid, sg * wc * 0.3f), new Vector3(wc * 0.035f, 0f, 0f), new Vector3(0f, dir.y, dir.x) * 0.5f, new Vector3(0f, nn.y, nn.x) * th * 0.5f);
                }
            var chunks = new List<SkChunk>();
            foreach (var kv in geo) chunks.Add(new SkChunk { name = "bucketClean", mat = kv.Key, v = kv.Value.v.ToArray(), n = kv.Value.nr.ToArray(), i = kv.Value.i.ToArray() });
            s.parts["bucketClean"] = chunks;
            // stowed: hidden, out from under the bucket's pivot (its steel isn't the bucket's until it's swapped on)
            var stow = Node(root, "Stowed Bucket", Vector3.zero);
            var cleanNode = Node(stow, "Bucket Clean", Vector3.zero);
            SkinAttach(s, "bucketClean", cleanNode, $"{s.id}_BucketClean");
            stow.gameObject.SetActive(false);

            // ---- what the machine needs to know of it (in the bucket shape's frame)
            float area = 0f;
            for (int i = 0; i < P.Count; i++) { Vector2 a = P[i], b = P[(i + 1) % P.Count]; area += a.x * b.y - b.x * a.y; }
            area = Mathf.Abs(area) * 0.5f;
            // the digging bucket's side, its outline (the hull of its plates seen from the side)
            var pts = new List<Vector2>(); foreach (var v in dig) pts.Add(new Vector2(v.z, v.y));
            pts.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y));
            float Cr(Vector2 o, Vector2 a, Vector2 b) => (a.x - o.x) * (b.y - o.y) - (a.y - o.y) * (b.x - o.x);
            var hull = new List<Vector2>();
            for (int pass = 0; pass < 2; pass++)
            {
                int start = hull.Count;
                for (int k = 0; k < pts.Count; k++)
                {
                    var p = pts[pass == 0 ? k : pts.Count - 1 - k];
                    while (hull.Count >= start + 2 && Cr(hull[hull.Count - 2], hull[hull.Count - 1], p) <= 0f) hull.RemoveAt(hull.Count - 1);
                    hull.Add(p);
                }
                hull.RemoveAt(hull.Count - 1);
            }
            float digArea = 0f;
            for (int i = 0; i < hull.Count; i++) { Vector2 a = hull[i], b = hull[(i + 1) % hull.Count]; digArea += a.x * b.y - b.x * a.y; }
            digArea = Mathf.Abs(digArea) * 0.5f;
            float ratio = digArea > 1e-4f ? area * (wc - 2f * th) / (digArea * wd) : 1f;
            ex.digBucketMesh = digNode; ex.cleanBucketMesh = cleanNode;
            ex.digWidth = wd; ex.cleanWidth = wc;
            ex.cleanCapacity = ex.bucketCapacity * Mathf.Clamp(ratio, 0.9f, 1.3f);
            ex.cleanTipLocal = V3(T + fl * (barL * 0.15f), 0f);
            // its load's box: where the digging bucket's sits against what it holds, in the clean-up bucket's middle
            float ymin = float.MaxValue, ymax = float.MinValue, zmin = float.MaxValue, zmax = float.MinValue;
            foreach (var p in P) { ymin = Mathf.Min(ymin, p.y); ymax = Mathf.Max(ymax, p.y); zmin = Mathf.Min(zmin, p.x); zmax = Mathf.Max(zmax, p.x); }
            float digBox = s.V("loadSx") * s.V("loadSy") * s.V("loadSz"), per = digBox / Mathf.Max(0.01f, ex.bucketCapacity);
            float sx = wc * 0.82f, k2 = Mathf.Sqrt(Mathf.Max(1e-4f, per * ex.cleanCapacity / (sx * (ymax - ymin) * (zmax - zmin))));
            k2 = Mathf.Clamp(k2, 0.4f, 0.85f);
            Vector2 areaC = Vector2.zero; foreach (var p in P) areaC += p; areaC /= P.Count;
            ex.cleanLoadPos = V3(areaC, 0f);
            ex.cleanLoadScale = new Vector3(sx, (ymax - ymin) * k2, (zmax - zmin) * k2);
            // its solid box: the smallest box round its side outline, tipped about the pin's axis
            float best = float.MaxValue;
            for (float ang = -80f; ang <= 80f; ang += 2f)
            {
                var q = Quaternion.Euler(ang, 0f, 0f); var iq = Quaternion.Inverse(q);
                float y0 = float.MaxValue, y1 = float.MinValue, z0 = float.MaxValue, z1 = float.MinValue;
                foreach (var p in O) { Vector3 l = iq * V3(p, 0f); y0 = Mathf.Min(y0, l.y); y1 = Mathf.Max(y1, l.y); z0 = Mathf.Min(z0, l.z); z1 = Mathf.Max(z1, l.z); }
                float a2 = (y1 - y0) * (z1 - z0);
                if (a2 >= best) continue;
                best = a2;
                ex.cleanToolRot = q; ex.cleanToolPos = q * new Vector3(0f, (y0 + y1) * 0.5f, (z0 + z1) * 0.5f);
                ex.cleanToolSize = new Vector3(wc, y1 - y0, z1 - z0);
            }
            Debug.Log($"[CleanBucket] {s.id}: digging bucket {wd:0.00} m wide, {dd:0.00} deep; clean-up bucket {wc:0.00} m wide, {D:0.00} deep, holds {ex.cleanCapacity:0.00} m3 (the digging one {ex.bucketCapacity:0.00}; shapes {ratio:0.00})");
        }
    }
}
