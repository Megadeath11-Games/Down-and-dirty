using System.Collections;
using System.Collections.Generic;
using FPSBase.Mining;
using FPSBase.Vehicles;
using UnityEngine;

namespace FPSBase.City
{
    /// <summary>
    /// (Dec 2026, hired drivers) The way a truck can drive from one place to another: over the ground in 4 m squares, not through
    /// anything standing (trees, walls, houses, fences, the plant), not into water deeper than its wheels, not up or down a bank
    /// steeper than a loaded truck can take; roads and pads preferred. Worked out a little a frame, then straightened out where a
    /// straight line will do.
    /// </summary>
    public static class RoutePlanner
    {
        public const float Cell = 4f;
        /// <summary>Steepest grade between squares (rise over run) a loaded truck goes up or down.</summary>
        public static float MaxGrade = 0.3f;
        /// <summary>(tests, the lag log) squares looked at, and the last route's search.</summary>
        public static int Sampled, LastExpanded;
        public static double LastMs;

        struct Info { public float y, cost, t; public bool blocked, pit; }
        static readonly Dictionary<long, Info> cache = new();
        static readonly Dictionary<long, float> blockedUntil = new();
        static long Key(int x, int z) => ((long)x << 32) ^ (uint)z;
        static int X(float w) => Mathf.RoundToInt(w / Cell);
        static Vector3 W(int x, int z) => new Vector3(x * Cell, 0f, z * Cell);

        /// <summary>A truck got stuck here: keep off this square for a minute.</summary>
        public static void Block(Vector3 p) { long k = Key(X(p.x), X(p.z)); blockedUntil[k] = Time.time + 60f; cache.Remove(k); }
        /// <summary>Something parked in the way (a machine): the squares under it, and a truck's half width round it, aren't driven for a while.</summary>
        public static void Block(Bounds b, float pad)
        {
            int x0 = Mathf.FloorToInt((b.min.x - pad) / Cell + 0.5f), x1 = Mathf.CeilToInt((b.max.x + pad) / Cell - 0.5f);
            int z0 = Mathf.FloorToInt((b.min.z - pad) / Cell + 0.5f), z1 = Mathf.CeilToInt((b.max.z + pad) / Cell - 0.5f);
            for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++) { long k = Key(x, z); blockedUntil[k] = Time.time + 90f; cache.Remove(k); }
        }

        static readonly RaycastHit[] down = new RaycastHit[16];

        /// <summary>(tests) off: dig-able ground is looked at only in the middle of each square, as before.</summary>
        public static bool PitCheck = true;
        /// <summary>The most the ground steps from one look to the next (1.3 m on) in a square a truck drives over.</summary>
        public static float PitStep = 0.7f;
        /// <summary>(tests) forget what's known of the ground: it's looked at afresh.</summary>
        public static void Forget() { cache.Clear(); fine.Clear(); }
        static readonly float[] nine = new float[9];
        static bool Pitted(Collider ground, Vector3 p, float mid)
        {
            const float s = Cell / 3f;
            for (int j = -1; j <= 1; j++)
                for (int i = -1; i <= 1; i++)
                    nine[(j + 1) * 3 + i + 1] = (i == 0 && j == 0) ? mid
                        : ground.Raycast(new Ray(new Vector3(p.x + i * s, mid + 40f, p.z + j * s), Vector3.down), out var hit, 120f) ? hit.point.y : mid;
            for (int j = 0; j < 3; j++)
                for (int i = 0; i < 3; i++)
                {
                    float y = nine[j * 3 + i];
                    if (i < 2 && Mathf.Abs(nine[j * 3 + i + 1] - y) > PitStep) return true;
                    if (j < 2 && Mathf.Abs(nine[(j + 1) * 3 + i] - y) > PitStep) return true;
                }
            return false;
        }

        /// <summary>The height of the ground (or a road, a pad) at a spot, not counting machines on it.</summary>
        public static float GroundAt(Vector3 p)
        {
            int n = Physics.RaycastNonAlloc(new Vector3(p.x, 600f, p.z), Vector3.down, down, 1300f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue, y = p.y;
            for (int i = 0; i < n; i++) { var c = down[i].collider; if (c == null || Moves(c)) continue; if (down[i].distance < best) { best = down[i].distance; y = down[i].point.y; } }
            return y;
        }
        static readonly Collider[] over = new Collider[24];
        /// <summary>How good the ground at a spot is to drive a truck on: 0.5 a street, 0.6 a road or a pad, 1 open ground, 3 a ford, 20 what it can't get through.</summary>
        public static float CostAt(Vector3 p) { var i = Sample(X(p.x), X(p.z)); return i.blocked ? 20f : i.cost; }

        static bool Ground(Collider c) => c is TerrainCollider || DigSite.IsSiteCollider(c);
        static bool Moves(Collider c) => c.attachedRigidbody != null && (!c.attachedRigidbody.isKinematic || c.GetComponentInParent<VehicleBase>() != null);

        static Info Sample(int x, int z)
        {
            long k = Key(x, z);
            if (cache.TryGetValue(k, out var inf) && Time.time - inf.t < 30f) return inf;
            Sampled++;
            inf = new Info { t = Time.time, cost = 1f };
            Vector3 p = W(x, z);
            int n = Physics.RaycastNonAlloc(new Vector3(p.x, 600f, p.z), Vector3.down, down, 1300f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue; RaycastHit h = default;
            for (int i = 0; i < n; i++)
            {
                var c = down[i].collider;
                if (c == null || Moves(c)) continue;
                if (down[i].distance < best) { best = down[i].distance; h = down[i]; }
            }
            if (best == float.MaxValue) { inf.blocked = true; cache[k] = inf; return inf; }
            inf.y = h.point.y;
            // (Dec 2026: a driver drove into a pit dug in the field and couldn't get out again. The ground was looked at once a
            // square, in its middle, and a pit or a trench narrower than the 4 m between two looks wasn't seen at all.) Dig-able
            // ground is looked at every 1.3 m across the square: a drop of over 0.7 m from one look to the next is a pit's wall or
            // the side of a heap, and the square isn't driven over.
            if (PitCheck && DigSite.IsSiteCollider(h.collider) && Pitted(h.collider, p, inf.y)) { inf.blocked = true; inf.pit = true; }
            // something standing on it: a tree, a wall, a house, a fence
            if (!Ground(h.collider) && h.normal.y < 0.8f) inf.blocked = true;
            int m = Physics.OverlapCapsuleNonAlloc(h.point + Vector3.up * 2.2f, h.point + Vector3.up * 3.4f, 1.8f, over, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < m && !inf.blocked; i++)
            {
                var c = over[i];
                if (c == null || Ground(c) || Moves(c)) continue;
                inf.blocked = true;
            }
            // water deeper than the wheels (not a bridge over it)
            if (FPSBase.World.RiverWater.Instance != null && FPSBase.World.RiverWater.DepthAt(h.point, out float d, out float top) && h.point.y < top + 0.2f)
            {
                if (d > 0.6f) inf.blocked = true; else if (d > 0.1f) inf.cost = 3f;
            }
            // a road or a pad: the way to go
            string nm = h.collider.name;
            if (inf.cost <= 1f && (nm.Contains("Road") || nm.Contains("Street") || nm.Contains("Pad") || nm.Contains("Asphalt") || nm.Contains("Lot") || FPSBase.World.WorldGen.OnForestRoad(p.x, p.z, 0.5f) || FPSBase.World.RoadPaint.OnFieldRoad(p.x, p.z, 0f))) inf.cost = 0.6f;
            // (Dec 2026: the town's streets go by their names, West Ave, Maple St: they weren't taken for roads, and the trucks cut
            // through the gardens between the houses)
            if (inf.cost <= 1f && h.collider.GetComponentInParent<Street>() != null) inf.cost = 0.5f;
            if (blockedUntil.TryGetValue(k, out float u) && u > Time.time) inf.blocked = true;
            cache[k] = inf;
            if (cache.Count > 60000) cache.Clear();
            return inf;
        }

        // ---- a little heap
        static void Push(List<(float f, long k)> heap, float f, long k)
        {
            heap.Add((f, k)); int i = heap.Count - 1;
            while (i > 0) { int p = (i - 1) / 2; if (heap[p].f <= heap[i].f) break; (heap[p], heap[i]) = (heap[i], heap[p]); i = p; }
        }
        static long Pop(List<(float f, long k)> heap)
        {
            long top = heap[0].k; var last = heap[heap.Count - 1]; heap.RemoveAt(heap.Count - 1);
            if (heap.Count > 0)
            {
                heap[0] = last; int i = 0;
                while (true)
                {
                    int l = i * 2 + 1, r = l + 1, s = i;
                    if (l < heap.Count && heap[l].f < heap[s].f) s = l;
                    if (r < heap.Count && heap[r].f < heap[s].f) s = r;
                    if (s == i) break;
                    (heap[s], heap[i]) = (heap[i], heap[s]); i = s;
                }
            }
            return top;
        }

        static readonly int[] DX = { 1, -1, 0, 0, 1, 1, -1, -1 }, DZ = { 0, 0, 1, -1, 1, -1, 1, -1 };
        // (a square next to a pit: driven when there's no other way, a truck's wheel is not far from the edge there)
        static bool BesidePit(int x, int z) { for (int d = 0; d < 8; d++) if (Sample(x + DX[d], z + DZ[d]).pit) return true; return false; }

        /// <summary>Work out a way from `from` to `to` into `into` (a few milliseconds a frame); `done(found)`.</summary>
        public static IEnumerator Plan(Vector3 from, Vector3 to, Transform self, List<Vector3> into, System.Action<bool> done)
        {
            var total = System.Diagnostics.Stopwatch.StartNew();
            var frame = System.Diagnostics.Stopwatch.StartNew();
            int sx = X(from.x), sz = X(from.z), gx = X(to.x), gz = X(to.z);
            long start = Key(sx, sz), goal = Key(gx, gz);
            var g = new Dictionary<long, float> { [start] = 0f };
            var came = new Dictionary<long, long>();
            var pos = new Dictionary<long, (int x, int z)> { [start] = (sx, sz), [goal] = (gx, gz) };
            var closed = new HashSet<long>();
            var heap = new List<(float f, long k)>();
            float H(int x, int z) => Mathf.Sqrt((x - gx) * (x - gx) + (z - gz) * (z - gz)) * Cell * 0.5f;
            Push(heap, H(sx, sz), start);
            bool found = false; int expanded = 0;
            // (it can always get out of where it is, and into where it's going: under a chute, beside a heap)
            while (heap.Count > 0 && expanded < 25000)
            {
                long k = Pop(heap);
                if (!closed.Add(k)) continue;
                if (k == goal) { found = true; break; }
                expanded++;
                var (x, z) = pos[k];
                var here = Sample(x, z);
                for (int d = 0; d < 8; d++)
                {
                    int nx = x + DX[d], nz = z + DZ[d];
                    long nk = Key(nx, nz);
                    if (closed.Contains(nk)) continue;
                    var there = Sample(nx, nz);
                    bool end = nk == goal;
                    if (there.blocked && !end && !(Mathf.Abs(nx - sx) <= 1 && Mathf.Abs(nz - sz) <= 1)) continue;
                    // (corners: not cut across a blocked square)
                    if (d >= 4 && (Sample(x + DX[d], z).blocked || Sample(x, z + DZ[d]).blocked) && !end) continue;
                    float run = d >= 4 ? Cell * 1.414f : Cell;
                    float grade = Mathf.Abs(there.y - here.y) / run;
                    if (grade > MaxGrade && !end) continue;
                    float step = run * (here.cost + there.cost) * 0.5f * (1f + grade * grade * 30f);
                    // (out of where it stands through a square with something on it only when there's no clear one to take: it
                    // set off from the kerb straight at a street sign, again and again)
                    if (there.blocked && !end) step += 60f;
                    if (PitCheck && !end && BesidePit(nx, nz)) step += 12f;
                    float ng = g[k] + step;
                    if (g.TryGetValue(nk, out float og) && og <= ng) continue;
                    g[nk] = ng; came[nk] = k; pos[nk] = (nx, nz);
                    Push(heap, ng + H(nx, nz), nk);
                }
                if (frame.Elapsed.TotalMilliseconds > 2.5)
                {
                    yield return null; frame.Restart();
                }
            }
            LastExpanded = expanded;
            into.Clear();
            if (found)
            {
                var cells = new List<Vector3>();
                for (long k = goal; ; k = came[k])
                {
                    var (x, z) = pos[k];
                    var w = W(x, z); w.y = Sample(x, z).y;
                    cells.Add(w);
                    if (k == start || !came.ContainsKey(k)) break;
                }
                cells.Reverse();
                cells[0] = from; cells[cells.Count - 1] = to;
                // straightened: from each point, on to the farthest one a straight drive reaches
                into.Add(from);
                int i = 0;
                while (i < cells.Count - 1)
                {
                    int j = cells.Count - 1;
                    while (j > i + 1 && !Straight(cells[i], cells[j])) j--;
                    into.Add(cells[j]);
                    i = j;
                }
            }
            LastMs = total.Elapsed.TotalMilliseconds;
            done?.Invoke(found);
        }

        // nothing standing within a truck's width of `p` (on a 1 m grid, kept a while)
        static readonly Dictionary<long, (float t, bool ok)> fine = new();
        static bool Clear(Vector3 p)
        {
            int x = Mathf.RoundToInt(p.x), z = Mathf.RoundToInt(p.z);
            long k = ((long)(x + 100000) << 32) | (uint)(z + 100000);
            if (fine.TryGetValue(k, out var f) && Time.time - f.t < 30f) return f.ok;
            bool ok = true;
            int n = Physics.RaycastNonAlloc(new Vector3(x, 600f, z), Vector3.down, down, 1300f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue; Vector3 at = p;
            for (int i = 0; i < n; i++) { var c = down[i].collider; if (c == null || Moves(c)) continue; if (down[i].distance < best) { best = down[i].distance; at = down[i].point; } }
            if (best < float.MaxValue)
            {
                int m = Physics.OverlapCapsuleNonAlloc(at + Vector3.up * 2.0f, at + Vector3.up * 3.4f, 1.6f, over, ~0, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < m && ok; i++) { var c = over[i]; if (c == null || Ground(c) || Moves(c)) continue; ok = false; }
            }
            fine[k] = (Time.time, ok);
            if (fine.Count > 80000) fine.Clear();
            return ok;
        }

        // nothing in the way along a straight drive from `a` to `b` (every 2 m), nor too steep
        static bool Straight(Vector3 a, Vector3 b)
        {
            Vector3 d = b - a; d.y = 0f;
            float len = d.magnitude;
            if (len < 0.1f) return true;
            int n = Mathf.CeilToInt(len / 2f);
            float lastY = float.NaN; Vector3 lastP = a;
            // (a pit beside the way: a truck is wider than the line it drives and wanders a little off it. The straight way to the
            // road skimmed the corner of a pit's square, and the truck put a wheel in it and sat there)
            Vector3 side = new Vector3(-d.z, 0f, d.x) / len * 2.4f;
            for (int s = 1; s < n; s++)
            {
                Vector3 p = a + d * (s / (float)n);
                var inf = Sample(X(p.x), X(p.z));
                if (inf.blocked) return false;
                if (PitCheck && (Sample(X(p.x + side.x), X(p.z + side.z)).pit || Sample(X(p.x - side.x), X(p.z - side.z)).pit)) return false;
                if (!Clear(p)) return false; // (and nothing small in the way right along it: a generator, a post)
                if (!float.IsNaN(lastY) && Mathf.Abs(inf.y - lastY) > MaxGrade * Mathf.Max(Cell, (p - lastP).magnitude) * 1.05f) return false;
                lastY = inf.y; lastP = p;
            }
            return true;
        }
    }
}
