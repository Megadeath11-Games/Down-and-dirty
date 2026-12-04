using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace FPSBase.Vehicles
{
    /// <summary>
    /// (Dec 2026, "make sure the hitboxes are very refined especially for the counter weight. and buckets they need to perfectly match
    /// the model") A machine's drawn meshes split into their separate pieces (triangles joined where they share a corner), and how far
    /// each piece is from being dent-free (a piece with no dents can be made solid from its own corners, exactly as drawn).
    /// </summary>
    public static class HullPieces
    {
        public struct Piece
        {
            public Renderer r;
            public int[] verts;      // indices into the mesh
            public int[] tris;       // triangle corner indices into the mesh
            public Vector3 size;     // in the world's metres
            public float dent;       // the deepest a corner stands outside a face's plane on the far side (m); 0 = no dents
        }

        /// <summary>The pieces of a mesh (corners within 0.05 mm count as joined).</summary>
        public static List<(int[] verts, int[] tris)> Islands(Mesh mesh)
        {
            var v = mesh.vertices; var tri = mesh.triangles; int n = v.Length;
            var par = new int[n];
            for (int k = 0; k < n; k++) par[k] = k;
            int Find(int a) { while (par[a] != a) { par[a] = par[par[a]]; a = par[a]; } return a; }
            void Join(int a, int b) { a = Find(a); b = Find(b); if (a != b) par[b] = a; }
            var at = new Dictionary<Vector3Int, int>();
            for (int k = 0; k < n; k++)
            {
                var key = Vector3Int.RoundToInt(v[k] * 20000f);
                if (at.TryGetValue(key, out int o)) Join(o, k); else at[key] = k;
            }
            for (int i = 0; i + 2 < tri.Length; i += 3) { Join(tri[i], tri[i + 1]); Join(tri[i], tri[i + 2]); }
            var vs = new Dictionary<int, List<int>>(); var ts = new Dictionary<int, List<int>>();
            for (int k = 0; k < n; k++) { int r = Find(k); if (!vs.TryGetValue(r, out var l)) vs[r] = l = new List<int>(); l.Add(k); }
            for (int i = 0; i + 2 < tri.Length; i += 3)
            {
                int r = Find(tri[i]);
                if (!ts.TryGetValue(r, out var l)) ts[r] = l = new List<int>();
                l.Add(tri[i]); l.Add(tri[i + 1]); l.Add(tri[i + 2]);
            }
            var res = new List<(int[], int[])>();
            foreach (var kv in ts) res.Add((vs[kv.Key].ToArray(), kv.Value.ToArray()));
            return res;
        }

        /// <summary>How deep the deepest dent in a piece is, in the mesh's own units (the far side of every face's plane from the
        /// piece's other corners: a piece with none is dent-free).</summary>
        public static float Dent(Vector3[] v, int[] verts, int[] tris)
        {
            float worst = 0f;
            int step = Mathf.Max(1, tris.Length / 3 / 1500);
            for (int f = 0; f + 2 < tris.Length; f += 3 * step)
            {
                Vector3 a = v[tris[f]], b = v[tris[f + 1]], c = v[tris[f + 2]];
                Vector3 nrm = Vector3.Cross(b - a, c - a);
                float len = nrm.magnitude; if (len < 1e-9f) continue;
                nrm /= len;
                float lo = 0f, hi = 0f;
                foreach (int k in verts) { float d = Vector3.Dot(v[k] - a, nrm); if (d < lo) lo = d; if (d > hi) hi = d; }
                worst = Mathf.Max(worst, Mathf.Min(hi, -lo));
            }
            return worst;
        }

        /// <summary>The corners of triangles (three in a row), each once (corners within 0.1 mm are one).</summary>
        public static List<Vector3> Corners(List<Vector3> tri)
        {
            var res = new List<Vector3>(); var seen = new HashSet<Vector3Int>();
            foreach (var p in tri) if (seen.Add(Vector3Int.RoundToInt(p * 10000f))) res.Add(p);
            return res;
        }

        public static Bounds BoundsOf(List<Vector3> pts)
        {
            var b = new Bounds(pts[0], Vector3.zero);
            foreach (var p in pts) b.Encapsulate(p);
            return b;
        }

        /// <summary>Triangles (three corners in a row) cut by a plane: what's on the side `n` points away from (dot(p, n) &lt;= d), with
        /// new corners where the plane crosses their edges.</summary>
        public static List<Vector3> Below(List<Vector3> tri, Vector3 n, float d)
        {
            var res = new List<Vector3>(tri.Count); var poly = new List<Vector3>(4);
            for (int i = 0; i + 2 < tri.Count; i += 3)
            {
                poly.Clear();
                for (int e = 0; e < 3; e++)
                {
                    Vector3 a = tri[i + e], b = tri[i + (e + 1) % 3];
                    float da = Vector3.Dot(a, n) - d, db = Vector3.Dot(b, n) - d;
                    if (da <= 0f) poly.Add(a);
                    if ((da <= 0f) != (db <= 0f)) poly.Add(Vector3.Lerp(a, b, da / (da - db)));
                }
                for (int k = 1; k + 1 < poly.Count; k++) { res.Add(poly[0]); res.Add(poly[k]); res.Add(poly[k + 1]); }
            }
            return res;
        }

        /// <summary>How far a piece's convex hull would stand out past its drawn faces: the furthest any of its corners stands out in
        /// front of a face (0 = no dents or bends: its hull is exactly as drawn). Its faces are taken as pointing the way most of them do
        /// (outwards, or a mirrored part's inwards).</summary>
        public static float Concave(List<Vector3> tri, int maxFaces)
        {
            var pts = Corners(tri);
            if (pts.Count < 4) return 0f;
            Vector3 mid = Vector3.zero; foreach (var p in pts) mid += p; mid /= pts.Count;
            float vol = 0f;
            for (int i = 0; i + 2 < tri.Count; i += 3) vol += Vector3.Dot(tri[i] - mid, Vector3.Cross(tri[i + 1] - mid, tri[i + 2] - mid));
            float sgn = vol >= 0f ? 1f : -1f, worst = 0f;
            int faces = tri.Count / 3, step = Mathf.Max(1, faces / Mathf.Max(1, maxFaces)), ps = Mathf.Max(1, pts.Count / 800);
            for (int f = 0; f < faces; f += step)
            {
                Vector3 a = tri[f * 3];
                Vector3 n = Vector3.Cross(tri[f * 3 + 1] - a, tri[f * 3 + 2] - a) * sgn;
                float len = n.magnitude; if (len < 1e-10f) continue;
                n /= len;
                for (int k = 0; k < pts.Count; k += ps) { float x = Vector3.Dot(pts[k] - a, n); if (x > worst) worst = x; }
            }
            return worst;
        }

        /// <summary>A bent or dented piece cut, again and again where it helps most (across its own sides, in the middle), into parts
        /// whose hulls stand out no more than `tol` past what's drawn (at most `maxParts`; none thinner than `minSide` across a cut).</summary>
        public static List<List<Vector3>> Split(List<Vector3> tri, float tol, int maxParts, float minSide)
        {
            var done = new List<List<Vector3>>();
            var todo = new List<(List<Vector3> t, float c)> { (tri, Concave(tri, 400)) };
            while (todo.Count > 0)
            {
                int wi = 0; for (int i = 1; i < todo.Count; i++) if (todo[i].c > todo[wi].c) wi = i;
                var (t, c) = todo[wi]; todo.RemoveAt(wi);
                if (c <= tol || done.Count + todo.Count + 2 > maxParts) { done.Add(t); continue; }
                var b = BoundsOf(t);
                List<Vector3> bl = null, bh = null; float bs = float.MaxValue, cl = 0f, ch = 0f;
                for (int ax = 0; ax < 3; ax++)
                {
                    if (b.size[ax] < 2f * minSide) continue;
                    Vector3 n = Vector3.zero; n[ax] = 1f;
                    float d = b.center[ax];
                    var lo = Below(t, n, d); var hi = Below(t, -n, -d);
                    if (lo.Count == 0 || hi.Count == 0) continue;
                    float a = Concave(lo, 150), z = Concave(hi, 150), s = Mathf.Max(a, z) + 0.1f * (a + z);
                    if (s < bs) { bs = s; bl = lo; bh = hi; cl = a; ch = z; }
                }
                if (bl == null) { done.Add(t); continue; }
                todo.Add((bl, cl)); todo.Add((bh, ch));
            }
            return done;
        }

        /// <summary>A mesh of the triangles (each corner once; made solid, it's their convex hull). One with no thickness to it (a flat
        /// panel) is given 4 mm behind its face. Null if there's nothing to it.</summary>
        /// <summary>(Dec 2026: thousands of moving solid shapes cost about 100 ms a physics step with 16 machines working) Joins pieces
        /// until there are no more than `budget`, each time the two whose joined box adds the least empty room (sizes in metres via
        /// `scale`, every side counted at least `minSide` thick, so flat plates far apart in one plane aren't joined for nothing).
        /// The pieces stay lists of drawn triangles, so a joined piece is still made solid as the hull of what's drawn.</summary>
        public static void Merge(List<List<Vector3>> hulls, int budget, Vector3 scale, float minSide = 0.05f)
        {
            int n = hulls.Count; if (budget < 1 || n <= budget) return;
            var lo = new Vector3[n]; var hi = new Vector3[n]; var alive = new bool[n];
            Vector3 s = new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
            for (int i = 0; i < n; i++) { var b = BoundsOf(hulls[i]); lo[i] = Vector3.Scale(b.min, s); hi[i] = Vector3.Scale(b.max, s); alive[i] = true; }
            float Vol(Vector3 a, Vector3 b) => Mathf.Max(minSide, b.x - a.x) * Mathf.Max(minSide, b.y - a.y) * Mathf.Max(minSide, b.z - a.z);
            float Cost(int i, int j) => Vol(Vector3.Min(lo[i], lo[j]), Vector3.Max(hi[i], hi[j])) - Vol(lo[i], hi[i]) - Vol(lo[j], hi[j]);
            var cost = new float[n, n];
            for (int i = 0; i < n; i++) for (int j = i + 1; j < n; j++) cost[i, j] = Cost(i, j);
            int left = n;
            while (left > budget)
            {
                int bi = -1, bj = -1; float best = float.MaxValue;
                for (int i = 0; i < n; i++) if (alive[i]) for (int j = i + 1; j < n; j++) if (alive[j] && cost[i, j] < best) { best = cost[i, j]; bi = i; bj = j; }
                if (bi < 0) break;
                hulls[bi].AddRange(hulls[bj]); alive[bj] = false; left--;
                lo[bi] = Vector3.Min(lo[bi], lo[bj]); hi[bi] = Vector3.Max(hi[bi], hi[bj]);
                for (int k = 0; k < n; k++) if (alive[k] && k != bi) { if (k < bi) cost[k, bi] = Cost(k, bi); else cost[bi, k] = Cost(bi, k); }
            }
            int w = 0; for (int i = 0; i < n; i++) if (alive[i]) hulls[w++] = hulls[i];
            hulls.RemoveRange(w, n - w);
        }

        public static Mesh ToMesh(List<Vector3> tri, string name)
        {
            var idx = new Dictionary<Vector3Int, int>(); var v = new List<Vector3>(); var t = new List<int>(tri.Count);
            foreach (var p in tri)
            {
                var k = Vector3Int.RoundToInt(p * 10000f);
                if (!idx.TryGetValue(k, out int i)) { i = v.Count; idx[k] = i; v.Add(p); }
                t.Add(i);
            }
            if (v.Count < 3) return null;
            Vector3 n = Vector3.zero, o = v[0]; float best = 0f;
            for (int i = 0; i + 2 < tri.Count; i += 3)
            {
                var c = Vector3.Cross(tri[i + 1] - tri[i], tri[i + 2] - tri[i]);
                if (c.sqrMagnitude > best) { best = c.sqrMagnitude; n = c; o = tri[i]; }
            }
            if (best < 1e-14f) return null;
            n.Normalize();
            float lo = 0f, hi = 0f;
            foreach (var p in v) { float dd = Vector3.Dot(p - o, n); lo = Mathf.Min(lo, dd); hi = Mathf.Max(hi, dd); }
            if (hi - lo < 0.001f)
            {
                int m = v.Count, tc = t.Count;
                for (int i = 0; i < m; i++) v.Add(v[i] - n * 0.004f);
                for (int i = 0; i + 2 < tc; i += 3) { t.Add(t[i] + m); t.Add(t[i + 2] + m); t.Add(t[i + 1] + m); }
            }
            var mesh = new Mesh { name = name };
            if (v.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(v); mesh.SetTriangles(t, 0, true);
            return mesh;
        }

        public static List<Piece> Of(GameObject go)
        {
            var res = new List<Piece>();
            foreach (var mr in go.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!mr.enabled) continue;
                bool on = true; for (var x = mr.transform; x != null && x != go.transform; x = x.parent) if (!x.gameObject.activeSelf) on = false;
                if (!on) continue;
                var mf = mr.GetComponent<MeshFilter>(); var mesh = mf != null ? mf.sharedMesh : null;
                if (mesh == null || !mesh.isReadable) continue;
                var v = mesh.vertices; Vector3 ls = mr.transform.lossyScale; float sc = Mathf.Abs(ls.x);
                foreach (var (vs, ts) in Islands(mesh))
                {
                    var b = new Bounds(v[vs[0]], Vector3.zero); foreach (int k in vs) b.Encapsulate(v[k]);
                    res.Add(new Piece { r = mr, verts = vs, tris = ts, size = Vector3.Scale(b.size, new Vector3(Mathf.Abs(ls.x), Mathf.Abs(ls.y), Mathf.Abs(ls.z))), dent = Dent(v, vs, ts) * sc });
                }
            }
            return res;
        }

        static string Path(Transform t, Transform root)
        {
            var sb = new StringBuilder(t.name);
            for (var x = t.parent; x != null && x != root; x = x.parent) sb.Insert(0, x.name + "/");
            return sb.ToString();
        }

        /// <summary>(tests) a report: how many pieces, how many dent-free, the biggest dented ones, and the counterweight's and buckets' pieces.</summary>
        public static string Report(GameObject go)
        {
            var ps = Of(go);
            int free = 0, flat = 0, tiny = 0, tris = 0;
            var dented = new List<Piece>();
            foreach (var p in ps)
            {
                tris += p.tris.Length / 3;
                float mx = Mathf.Max(p.size.x, p.size.y, p.size.z), mn = Mathf.Min(p.size.x, p.size.y, p.size.z);
                if (mx < 0.03f) tiny++;
                if (mn < 0.0005f) flat++;
                if (p.dent <= 0.0005f) free++; else dented.Add(p);
            }
            dented.Sort((a, b) => (b.size.x * b.size.y * b.size.z).CompareTo(a.size.x * a.size.y * a.size.z));
            var sb = new StringBuilder();
            sb.AppendLine($"INFO  PIECES {go.name}: {ps.Count} pieces ({tris} triangles), {free} dent-free, {dented.Count} dented, {flat} flat sheets, {tiny} under 3 cm");
            for (int i = 0; i < dented.Count && i < 10; i++)
            {
                var p = dented[i];
                sb.AppendLine($"INFO     dented: {Path(p.r.transform, go.transform)} {p.size.x:0.00} x {p.size.y:0.00} x {p.size.z:0.00} m, {p.tris.Length / 3} tris, dent {p.dent * 1000f:0} mm");
            }
            foreach (var key in new[] { "ounter", "ucket" })
            {
                var by = new Dictionary<string, (int n, int free, float dent, int t)>();
                foreach (var p in ps)
                {
                    string path = Path(p.r.transform, go.transform);
                    if (!path.Contains(key)) continue;
                    by.TryGetValue(path, out var e);
                    by[path] = (e.n + 1, e.free + (p.dent <= 0.0005f ? 1 : 0), Mathf.Max(e.dent, p.dent), e.t + p.tris.Length / 3);
                }
                foreach (var kv in by) sb.AppendLine($"INFO     {kv.Key}: {kv.Value.n} pieces, {kv.Value.free} dent-free, deepest dent {kv.Value.dent * 1000f:0} mm, {kv.Value.t} tris");
            }
            return sb.ToString().TrimEnd();
        }
    }
}
