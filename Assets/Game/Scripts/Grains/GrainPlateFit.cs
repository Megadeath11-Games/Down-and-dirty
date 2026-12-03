using System.Collections.Generic;
using UnityEngine;

namespace FPSBase.Grains
{
    /// <summary>
    /// (Dec 2026, "i think its a issue between the old bucket model and the updated one. the hitbox isent correct because the back of
    /// the bucket always appears empty") A container's steel for the grains, built from the faces of its mesh as it's drawn. The new
    /// models' buckets had their steel laid out as blocks on a coarse grid over the drawn bucket (cells of 15 to 20 cm on the 20 t, 36 cm
    /// on the 100 t): a staircase standing up to 18 cm inside the curved back and the sloping floor, a third of the 20 t bucket's room
    /// taken up by steel that isn't drawn (two thirds of the 100 t's). Here the triangles are sorted into flat patches (the same way
    /// facing, in the same plane), the two faces of one plate are paired up, each patch is drawn onto a grid in its own plane (bolt
    /// holes and seams closed) and covered with rectangles: thin boxes lying in the drawn steel, their faces on its faces.
    /// </summary>
    public static class GrainPlateFit
    {
        /// <summary>(tests) what the last fit found.</summary>
        public static int LastClusters, LastPaired, LastTris; public static float LastCell;

        class Cl { public Vector3 n, cen; public float d, area; public List<int> idx; public bool used; }

        /// <summary>The boxes for a mesh given as triangles (three corners each, in the tool's frame). k = how big the thing is (1 = the
        /// 20 t's bucket): the grid and the smallest patch that gets a plate grow with it. Coarser until it fits in maxBoxes.</summary>
        public static List<GrainTool.Box> Fit(IList<Vector3> tri, float k, int maxBoxes)
        {
            float cell = Mathf.Max(0.045f, 0.08f * k), amin = 0.05f * k * k;
            List<GrainTool.Box> best = null;
            for (int attempt = 0; attempt < 5; attempt++, cell *= 1.2f, amin *= 1.35f)
            {
                best = FitOnce(tri, cell, amin, 0.03f * k, 0.12f * k, Mathf.Max(0.02f, 0.02f * k), k);
                LastCell = cell;
                if (best.Count <= maxBoxes) break;
            }
            if (best.Count > maxBoxes) best.RemoveRange(maxBoxes, best.Count - maxBoxes); // (the biggest plates come first)
            return best;
        }

        static List<GrainTool.Box> FitOnce(IList<Vector3> tri, float cell, float amin, float tol, float pairGap, float ht, float k)
        {
            int nt = tri.Count / 3;
            var A = new List<Vector3>(nt); var B = new List<Vector3>(nt); var C = new List<Vector3>(nt);
            var N = new List<Vector3>(nt); var cen = new List<Vector3>(nt); var area = new List<float>(nt);
            for (int t = 0; t < nt; t++)
            {
                Vector3 a = tri[t * 3], b = tri[t * 3 + 1], c = tri[t * 3 + 2];
                Vector3 nn = Vector3.Cross(b - a, c - a); float m = nn.magnitude;
                if (m < 1e-10f) continue;
                A.Add(a); B.Add(b); C.Add(c); N.Add(nn / m); area.Add(0.5f * m); cen.Add((a + b + c) / 3f);
            }
            int n = A.Count; LastTris = n;
            var boxes = new List<GrainTool.Box>();
            if (n == 0) { LastClusters = LastPaired = 0; return boxes; }
            var order = new int[n]; for (int i = 0; i < n; i++) order[i] = i;
            System.Array.Sort(order, (x, y) => area[y].CompareTo(area[x]));
            var taken = new bool[n]; var tried = new bool[n];
            float cosang = Mathf.Cos(10f * Mathf.Deg2Rad), seedMin = 3e-4f * k * k;
            var cls = new List<Cl>(); var mem = new List<int>(1024); var dist = new List<float>(1024);

            // ---- flat patches: from the biggest triangle not yet in one, everything facing its way in its plane
            foreach (int s in order)
            {
                if (taken[s] || tried[s]) continue;
                if (area[s] < seedMin) break;
                Vector3 n0 = N[s]; float d0 = Vector3.Dot(n0, cen[s]), sumA = 0f;
                for (int it = 0; it < 2; it++)
                {
                    mem.Clear(); sumA = 0f; Vector3 ns = Vector3.zero;
                    for (int i = 0; i < n; i++)
                    {
                        if (taken[i] || Vector3.Dot(N[i], n0) <= cosang || Mathf.Abs(Vector3.Dot(cen[i], n0) - d0) >= tol) continue;
                        mem.Add(i); sumA += area[i]; ns += N[i] * area[i];
                    }
                    if (mem.Count == 0) break;
                    Vector3 n1 = ns.normalized; float ds = 0f;
                    foreach (int i in mem) ds += area[i] * Vector3.Dot(cen[i], n1);
                    n0 = n1; d0 = ds / sumA;
                }
                if (mem.Count == 0) { tried[s] = true; continue; }
                if (sumA < amin) { foreach (int i in mem) tried[i] = true; tried[s] = true; continue; } // (too small for a plate of its own: bolts, fillets, pins)
                var cl = new Cl { n = n0, area = sumA, idx = new List<int>(mem) };
                // (its face: the outermost of its layers, wear strips and all)
                dist.Clear(); Vector3 cs = Vector3.zero;
                foreach (int i in mem) { taken[i] = true; dist.Add(Vector3.Dot(A[i], n0)); dist.Add(Vector3.Dot(B[i], n0)); dist.Add(Vector3.Dot(C[i], n0)); cs += cen[i] * area[i]; }
                dist.Sort(); cl.d = dist[Mathf.Clamp(Mathf.RoundToInt(0.92f * (dist.Count - 1)), 0, dist.Count - 1)]; cl.cen = cs / sumA;
                cls.Add(cl);
            }
            cls.Sort((x, y) => y.area.CompareTo(x.area));
            LastClusters = cls.Count; LastPaired = 0;

            var pu = new List<float>(4096); var pv = new List<float>(4096);
            for (int ci = 0; ci < cls.Count; ci++)
            {
                var c = cls[ci];
                if (c.used) continue;
                c.used = true;
                Vector3 nrm = c.n; var idx = c.idx; float loD = c.d - 2f * ht;
                // ---- the other face of the same plate: facing the other way, a plate's thickness behind, over the same place
                for (int cj = ci + 1; cj < cls.Count; cj++)
                {
                    var c2 = cls[cj];
                    if (c2.used || Vector3.Dot(c2.n, nrm) > -0.97f) continue;
                    float gap = c.d + c2.d;
                    if (gap <= 0.004f || gap > pairGap) continue;
                    Vector3 off = c2.cen - c.cen; off -= nrm * Vector3.Dot(off, nrm);
                    if (off.magnitude > 0.5f * Mathf.Sqrt(Mathf.Max(c.area, c2.area))) continue;
                    c2.used = true; idx = new List<int>(idx); idx.AddRange(c2.idx); loD = Mathf.Min(loD, -c2.d); LastPaired++;
                    break;
                }
                // ---- the grid in its plane, turned the way that boxes it in tightest
                Vector3 u0 = Vector3.Cross(nrm, Vector3.right);
                if (u0.magnitude < 0.3f) u0 = Vector3.Cross(nrm, Vector3.up);
                u0.Normalize(); Vector3 v0 = Vector3.Cross(nrm, u0);
                Vector3 u = u0, v = v0; float bestA = float.MaxValue;
                for (int deg = 0; deg < 90; deg += 5)
                {
                    float cc = Mathf.Cos(deg * Mathf.Deg2Rad), ss0 = Mathf.Sin(deg * Mathf.Deg2Rad);
                    Vector3 ut = cc * u0 + ss0 * v0, vt = -ss0 * u0 + cc * v0;
                    float ua = float.MaxValue, ub = float.MinValue, va = float.MaxValue, vb = float.MinValue;
                    foreach (int i in idx)
                        for (int q = 0; q < 3; q++)
                        {
                            Vector3 p = q == 0 ? A[i] : q == 1 ? B[i] : C[i];
                            float x = Vector3.Dot(p, ut), y = Vector3.Dot(p, vt);
                            if (x < ua) ua = x; if (x > ub) ub = x; if (y < va) va = y; if (y > vb) vb = y;
                        }
                    float ra = (ub - ua) * (vb - va);
                    if (ra < bestA) { bestA = ra; u = ut; v = vt; }
                }
                float uMin = float.MaxValue, uMax = float.MinValue, vMin = float.MaxValue, vMax = float.MinValue;
                pu.Clear(); pv.Clear();
                foreach (int i in idx)
                    for (int q = 0; q < 3; q++)
                    {
                        Vector3 p = q == 0 ? A[i] : q == 1 ? B[i] : C[i];
                        float x = Vector3.Dot(p, u), y = Vector3.Dot(p, v); pu.Add(x); pv.Add(y);
                        if (x < uMin) uMin = x; if (x > uMax) uMax = x; if (y < vMin) vMin = y; if (y > vMax) vMax = y;
                    }
                int nu = Mathf.Max(1, Mathf.CeilToInt((uMax - uMin) / cell - 0.15f)), nv = Mathf.Max(1, Mathf.CeilToInt((vMax - vMin) / cell - 0.15f));
                float cu = Mathf.Max((uMax - uMin) / nu, 1e-4f), cv = Mathf.Max((vMax - vMin) / nv, 1e-4f);
                const int SS = 3; int su = nu * SS, sv = nv * SS; float fu = cu / SS, fv = cv / SS;
                var cov = new bool[sv, su];
                for (int t = 0; t < idx.Count; t++)
                {
                    float ax = pu[t * 3], ay = pv[t * 3], bx = pu[t * 3 + 1], by = pv[t * 3 + 1], cx = pu[t * 3 + 2], cy = pv[t * 3 + 2];
                    float den = (by - cy) * (ax - cx) + (cx - bx) * (ay - cy);
                    if (Mathf.Abs(den) < 1e-12f) continue;
                    int i0 = Mathf.Max(0, (int)((Mathf.Min(ax, Mathf.Min(bx, cx)) - uMin) / fu)), i1 = Mathf.Min(su - 1, (int)((Mathf.Max(ax, Mathf.Max(bx, cx)) - uMin) / fu));
                    int j0 = Mathf.Max(0, (int)((Mathf.Min(ay, Mathf.Min(by, cy)) - vMin) / fv)), j1 = Mathf.Min(sv - 1, (int)((Mathf.Max(ay, Mathf.Max(by, cy)) - vMin) / fv));
                    for (int j = j0; j <= j1; j++)
                    {
                        float Y = vMin + (j + 0.5f) * fv;
                        for (int i = i0; i <= i1; i++)
                        {
                            float X = uMin + (i + 0.5f) * fu;
                            float l1 = ((by - cy) * (X - cx) + (cx - bx) * (Y - cy)) / den, l2 = ((cy - ay) * (X - cx) + (ax - cx) * (Y - cy)) / den;
                            if (l1 >= -1e-6f && l2 >= -1e-6f && l1 + l2 <= 1f + 1e-6f) cov[j, i] = true;
                        }
                    }
                }
                var g = new bool[nv, nu];
                for (int j = 0; j < nv; j++)
                    for (int i = 0; i < nu; i++)
                    {
                        int cnt = 0;
                        for (int a = 0; a < SS; a++) for (int b = 0; b < SS; b++) if (cov[j * SS + a, i * SS + b]) cnt++;
                        g[j, i] = cnt >= 4;
                    }
                g = CloseFill(g, nv, nu);
                float th = 0.5f * (c.d - loD);
                var q4 = Quaternion.LookRotation(nrm, v);
                foreach (var r in Rects(g, nv, nu, 2))
                {
                    Vector3 centre = u * (uMin + (r.x + r.z * 0.5f) * cu) + v * (vMin + (r.y + r.w * 0.5f) * cv) + nrm * (c.d - th);
                    boxes.Add(new GrainTool.Box { c = centre, h = new Vector3(r.z * cu * 0.5f, r.w * cv * 0.5f, th), q = q4 });
                }
            }
            return boxes;
        }

        /// <summary>Gaps a cell wide closed and holes filled: a plate with bolt holes or a seam in it is one plate.</summary>
        static bool[,] CloseFill(bool[,] g, int nv, int nu)
        {
            var dil = new bool[nv, nu];
            for (int j = 0; j < nv; j++)
                for (int i = 0; i < nu; i++)
                {
                    bool any = false;
                    for (int dj = -1; dj <= 1 && !any; dj++) for (int di = -1; di <= 1 && !any; di++) { int a = j + dj, b = i + di; if (a >= 0 && b >= 0 && a < nv && b < nu && g[a, b]) any = true; }
                    dil[j, i] = any;
                }
            var c = new bool[nv, nu];
            for (int j = 0; j < nv; j++)
                for (int i = 0; i < nu; i++)
                {
                    if (g[j, i]) { c[j, i] = true; continue; }
                    bool all = true; // (off the grid counts as filled, so the outline isn't eaten back)
                    for (int dj = -1; dj <= 1 && all; dj++) for (int di = -1; di <= 1 && all; di++) { int a = j + dj, b = i + di; if (a >= 0 && b >= 0 && a < nv && b < nu && !dil[a, b]) all = false; }
                    c[j, i] = all;
                }
            // holes: what the outside can't reach over empty cells
            var outside = new bool[nv, nu]; var stack = new Stack<int>();
            for (int j = 0; j < nv; j++) { stack.Push(j * nu); stack.Push(j * nu + nu - 1); }
            for (int i = 0; i < nu; i++) { stack.Push(i); stack.Push((nv - 1) * nu + i); }
            while (stack.Count > 0)
            {
                int kx = stack.Pop(); int j = kx / nu, i = kx % nu;
                if (outside[j, i] || c[j, i]) continue;
                outside[j, i] = true;
                if (j + 1 < nv) stack.Push((j + 1) * nu + i); if (j > 0) stack.Push((j - 1) * nu + i);
                if (i + 1 < nu) stack.Push(j * nu + i + 1); if (i > 0) stack.Push(j * nu + i - 1);
            }
            for (int j = 0; j < nv; j++) for (int i = 0; i < nu; i++) c[j, i] = !outside[j, i];
            return c;
        }

        /// <summary>The filled cells covered with rectangles, the biggest first (x, y = the corner cell; z, w = cells wide and high); each
        /// grown over filled cells others already cover; ones narrower than minSide left out (a sliver along an edge).</summary>
        static List<Vector4> Rects(bool[,] g, int nv, int nu, int minSide)
        {
            var rem = (bool[,])g.Clone(); var outp = new List<Vector4>();
            var h = new int[nu]; var stI = new int[nu + 1]; var stH = new int[nu + 1];
            for (int guard = 0; guard < 4096; guard++)
            {
                int bestA = 0, bi = 0, bj = 0, bw = 0, bh = 0;
                System.Array.Clear(h, 0, nu);
                for (int j = 0; j < nv; j++)
                {
                    for (int i = 0; i < nu; i++) h[i] = rem[j, i] ? h[i] + 1 : 0;
                    int sp = 0;
                    for (int i = 0; i <= nu; i++)
                    {
                        int cur = i < nu ? h[i] : 0, start = i;
                        while (sp > 0 && stH[sp - 1] >= cur)
                        {
                            sp--; int si = stI[sp], sh = stH[sp], ar = sh * (i - si);
                            if (ar > bestA) { bestA = ar; bi = si; bj = j - sh + 1; bw = i - si; bh = sh; }
                            start = si;
                        }
                        stI[sp] = start; stH[sp] = cur; sp++;
                    }
                }
                if (bestA == 0) break;
                bool Col(int i, int j0, int hh) { for (int j = j0; j < j0 + hh; j++) if (!g[j, i]) return false; return true; }
                bool Row(int j, int i0, int w) { for (int i = i0; i < i0 + w; i++) if (!g[j, i]) return false; return true; }
                while (bi > 0 && Col(bi - 1, bj, bh)) { bi--; bw++; }
                while (bi + bw < nu && Col(bi + bw, bj, bh)) bw++;
                while (bj > 0 && Row(bj - 1, bi, bw)) { bj--; bh++; }
                while (bj + bh < nv && Row(bj + bh, bi, bw)) bh++;
                for (int j = bj; j < bj + bh; j++) for (int i = bi; i < bi + bw; i++) rem[j, i] = false;
                if (Mathf.Min(bw, bh) >= minSide) outp.Add(new Vector4(bi, bj, bw, bh));
            }
            return outp;
        }

        /// <summary>How far along a ray (from o, the way dir points, both in the boxes' frame) the first box is; max if none within it.</summary>
        public static float Ray(IList<GrainTool.Box> boxes, Quaternion[] inv, Vector3 o, Vector3 dir, float max)
        {
            float best = max;
            for (int k = 0; k < boxes.Count; k++)
            {
                var b = boxes[k];
                Vector3 lo = inv[k] * (o - b.c), ld = inv[k] * dir;
                float t0 = 0f, t1 = best; bool hit = true;
                for (int a = 0; a < 3 && hit; a++)
                {
                    float oa = lo[a], da = ld[a], ha = b.h[a];
                    if (Mathf.Abs(da) < 1e-7f) { if (Mathf.Abs(oa) > ha) hit = false; continue; }
                    float ta = (-ha - oa) / da, tb = (ha - oa) / da;
                    if (ta > tb) { float sw = ta; ta = tb; tb = sw; }
                    if (ta > t0) t0 = ta; if (tb < t1) t1 = tb;
                    if (t0 > t1) hit = false;
                }
                if (hit) best = t0;
            }
            return best;
        }
    }
}
