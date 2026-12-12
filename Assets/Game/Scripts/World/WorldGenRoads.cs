using System.Collections.Generic;
using UnityEngine;

namespace FPSBase.World
{
    /// <summary>
    /// (Nov 29 2026, "there should be dirt forest service roads that are proc generated with the map that go to each property. not on to the
    /// property its self but just to the edge and place the buy sign next to it so i can explore on the road with my 3/4 ton and find property
    /// to buy") Dirt roads from the highway out to every lot in the country: each one the cheapest way from the lot's edge to the highway or a
    /// road already made (so they branch off each other like real logging roads), round the water, the other lots and the crown land, the
    /// long way round a hill rather than straight up it. Cut into the ground (a level bed, its banks blended into the hill) and drawn as a
    /// dirt strip; no trees or grass on them. Made the same from the map's seed on every game.
    /// </summary>
    public static partial class WorldGen
    {
        public const float ForestRoadHalf = 2.6f;
        const float ForestRoadBlend = 5f, RoadGrid = 3f;
        // (the cut reaches the bed's flat, 2.6 m past the dirt, then the blend)
        /// <summary>The forest roads: each from where it leaves the highway (or the road it branches off) to the lot's edge, a point every 2 m at the road's height.</summary>
        public static readonly List<List<Vector3>> ForestRoads = new();
        /// <summary>(tests) lots the roads couldn't reach (past water all round, or up a cliff).</summary>
        public static int ForestRoadMisses;
        static float[,] froadD;   // how far each height point is from the nearest forest road's middle (big where there's none)

        /// <summary>On a forest road (`pad` m either side of its edges).</summary>
        public static bool OnForestRoad(float x, float z, float pad) => ForestRoadDistance(x, z) < ForestRoadHalf + pad;
        /// <summary>How far to the nearest forest road's middle (a big number with none near).</summary>
        public static float ForestRoadDistance(float x, float z)
        {
            if (froadD == null || !Generated) return 1e6f;
            int ix = Mathf.RoundToInt((x - X0) / Cell), iz = Mathf.RoundToInt((z - Z0) / Cell);
            if (ix < 0 || iz < 0 || ix >= ResX || iz >= ResZ) return 1e6f;
            return froadD[iz, ix];
        }

        /// <summary>(tests) how long working the roads out took (ms).</summary>
        public static double ForestRoadMs;
        /// <summary>(tests) how much of the country a road can get to from the highway (0..1).</summary>
        public static float ForestReach;
        /// <summary>How far in from a lot's edge a road may run along its line, where there's no way round (m).</summary>
        public const float Easement = 3.5f;
        /// <summary>The steepest a road's way is laid up a hill (its height is then evened out along it, no steeper than 30 %).</summary>
        const float MaxPathGrade = 0.42f;
        /// <summary>(tests) roads not laid because they'd have doubled back on themselves.</summary>
        public static int ForestHairpins;
        /// <summary>The forest roads' bridges: which road, and the stretch of its points (from, to) the deck runs over.</summary>
        public static readonly List<(int road, int a, int b)> ForestBridges = new();
        /// <summary>A bridge deck's height over the water (m).</summary>
        const float BridgeClear = 1.3f;
        /// <summary>(tests) false: the road turns onto a bridge in one point, the way before Dec 10 2026.</summary>
        /// <summary>(tests) road points eased round onto bridges.</summary>
        public static int BridgeEased;
        public static bool BridgeEase = System.Environment.GetEnvironmentVariable("OLD_BRIDGE_ROADS") != "1";
        /// <summary>(tests) work out how much a road could reach with no hill too steep (DiagAnyGrade: grid points).</summary>
        public static bool RoadDiag; public static int DiagAnyGrade;

        /// <summary>(tests) false: no forest roads (the old way).</summary>
        public static bool ForestRoadsOn = true;

        static void PlanForestRoads(List<PropertyMarket.Lot> lots, List<PropertyMarket.Lot> crown)
        {
            ForestRoads.Clear(); ForestBridges.Clear(); ForestRoadMisses = 0; ForestHairpins = 0; froadD = null;
            if (lots == null || lots.Count == 0 || !ForestRoadsOn) return;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            int nx = Mathf.FloorToInt(W / RoadGrid) + 1, nz = Mathf.FloorToInt(H / RoadGrid) + 1, nn = nx * nz;
            float GX(int i) => X0 + i * RoadGrid; float GZ(int j) => Z0 + j * RoadGrid;
            var y = new float[nn]; var blocked = new bool[nn]; var net = new bool[nn]; var ford = new bool[nn]; var bank = new bool[nn]; var easement = new bool[nn]; var span = new bool[nn];
            // (a lot's ground and a little round it; the crown land; the rivers; the start area and the town. The lots are close together:
            // a road runs along the lot lines between them, its edge on the line)
            const float margin = 1.5f;
            var rects = new List<Rect>();
            foreach (var l in lots) rects.Add(new Rect(l.r.x - margin, l.r.y - margin, l.r.width + 2f * margin, l.r.height + 2f * margin));
            foreach (var c in crown) rects.Add(new Rect(c.r.x - margin, c.r.y - margin, c.r.width + 2f * margin, c.r.height + 2f * margin));
            for (int j = 0; j < nz; j++)
                for (int i = 0; i < nx; i++)
                {
                    int k = j * nx + i; float x = GX(i), z = GZ(j);
                    y[k] = GroundY(x, z);
                    bool b = x < X0 + 6f || x > X0 + W - 6f || z < Z0 + 6f || z > Z0 + H - 6f || Protected(x, z) > 0.3f;
                    // (a creek's forded, slowly; a river's too deep to ford: a timber bridge over it, dearer still. Over the water a road's
                    // as high as the bridge's deck, not down in the bed)
                    float we = WaterEdge(x, z);
                    if (!b && we < 4f)
                    {
                        float half = RiverDistance(x, z) - we;
                        if (half > 3.6f) { span[k] = true; if (we < 1.5f) y[k] = Mathf.Max(y[k], WaterLevel(x, z) + BridgeClear); }
                        else ford[k] = true;
                    }
                    // (the highway's own cut and fill banks: a road's graded down them where it comes off)
                    bank[k] = OnHighway(x, z, CorridorHalf - HighwayHalf + 14f);
                    if (!b) foreach (var r in rects) if (r.Contains(new Vector2(x, z))) { b = true; break; }
                    // (the lots are packed close: where there's no way round, a road may run along the line between two, on the edge of a lot
                    // (an easement, its outer few metres), at a cost. Never across a lot, nor on crown land)
                    if (b && !ford[k] && !span[k] && WaterEdge(x, z) >= 4f && Protected(x, z) <= 0.3f && x >= X0 + 6f && x <= X0 + W - 6f && z >= Z0 + 6f && z <= Z0 + H - 6f)
                    {
                        bool deep = false;
                        foreach (var l in lots) { var r = l.r; if (new Rect(r.x + Easement, r.y + Easement, r.width - 2f * Easement, r.height - 2f * Easement).Contains(new Vector2(x, z))) { deep = true; break; } }
                        if (!deep) foreach (var c in crown) if (c.r.Contains(new Vector2(x, z))) { deep = true; break; }
                        if (!deep) { b = false; easement[k] = true; }
                    }
                    // (Dec 2026) not by a tunnel's mouth or over it: its cutting and the mountain over it stay as they are
                    if (Mathf.Abs(x - HighwayX(z)) < 40f && (z < RoadZMin + 15f || z > RoadZMax - 15f)) { b = true; easement[k] = false; }
                    blocked[k] = b;
                    net[k] = !InBridge(z - 20f) && !InBridge(z + 20f) && !InBridge(z) && Mathf.Abs(x - HighwayX(z)) < HighwayHalf + 4f && z > RoadZMin + 25f && z < RoadZMax - 25f; // (Dec 2026: not off its ends, in the mountains)
                    if (net[k]) blocked[k] = false;
                }
            // the cheapest way from everywhere to the highway, all at once: each lot's road is the way back from its edge, and two lots'
            // ways that meet run on together, so the roads branch off each other like real logging roads
            var dist = new float[nn]; var prev = new int[nn];
            for (int k = 0; k < nn; k++) { dist[k] = float.MaxValue; prev[k] = -1; }
            var heap = new List<(float c, int k)>();
            void Push(float c, int k)
            {
                heap.Add((c, k)); int i = heap.Count - 1;
                while (i > 0) { int p = (i - 1) / 2; if (heap[p].c <= heap[i].c) break; (heap[p], heap[i]) = (heap[i], heap[p]); i = p; }
            }
            (float c, int k) Pop()
            {
                var top = heap[0]; var last = heap[heap.Count - 1]; heap.RemoveAt(heap.Count - 1);
                if (heap.Count > 0)
                {
                    heap[0] = last; int i = 0;
                    while (true)
                    {
                        int a = 2 * i + 1, b = a + 1, m = i;
                        if (a < heap.Count && heap[a].c < heap[m].c) m = a;
                        if (b < heap.Count && heap[b].c < heap[m].c) m = b;
                        if (m == i) break;
                        (heap[m], heap[i]) = (heap[i], heap[m]); i = m;
                    }
                }
                return top;
            }
            // (the eight round it and the eight a knight's move off: a road can climb a hillside slantwise, in switchbacks)
            int[] dx = { 1, -1, 0, 0, 1, 1, -1, -1, 2, 2, -2, -2, 1, 1, -1, -1 }, dz = { 0, 0, 1, -1, 1, -1, 1, -1, 1, -1, 1, -1, 2, -2, 2, -2 };
            // (tests) first, how much a road could get to if no hill were too steep: what the hills keep a road from
            if (RoadDiag)
            {
                Solve(true);
                int r1 = 0; for (int k = 0; k < nn; k++) if (!blocked[k] && dist[k] < float.MaxValue) r1++;
                DiagAnyGrade = r1;
                for (int k = 0; k < nn; k++) { dist[k] = float.MaxValue; prev[k] = -1; }
            }
            Solve(false);
            void Solve(bool anyGrade)
            {
            heap.Clear();
            for (int k = 0; k < nn; k++) if (net[k]) { dist[k] = 0f; Push(0f, k); }
            while (heap.Count > 0)
            {
                var (cst, k) = Pop();
                if (cst > dist[k]) continue;
                int ci = k % nx, cj = k / nx;
                for (int d = 0; d < 16; d++)
                {
                    int ni = ci + dx[d], nj = cj + dz[d];
                    if (ni < 0 || nj < 0 || ni >= nx || nj >= nz) continue;
                    int nk = nj * nx + ni;
                    if (blocked[nk]) continue;
                    // (a knight's move: not past a corner of something in the way)
                    if (d >= 8) { int mi = ci + dx[d] / 2, mj = cj + dz[d] / 2; if (blocked[mj * nx + mi]) continue; }
                    float len = RoadGrid * Mathf.Sqrt(dx[d] * dx[d] + dz[d] * dz[d]), g = Mathf.Abs(y[nk] - y[k]) / len;
                    // (Nov 29 2026, "just make it slowly climb it no zig zags": a road may climb a steep hill straight on rather than in hairpins;
                    // steepness still costs, so it climbs slantwise across a hill where it can)
                    if (g > MaxPathGrade && !(bank[nk] || bank[k] || ford[nk] || ford[k] || span[nk] || span[k]) && !anyGrade) continue; // (too steep for a road)
                    if (g > MaxPathGrade) g = MaxPathGrade;
                    // (steep costs: a road takes the long way round a hill; a ford costs more)
                    // (a river's bridged straight across, never run along: every metre over the water is dear)
                    float step = len * (1f + 25f * g * g + (g > 0.2f ? 2f : 0f) + (ford[nk] ? 12f : 0f) + (easement[nk] ? 8f : 0f) + (span[nk] ? 90f : 0f));
                    float nc = cst + step;
                    if (nc >= dist[nk]) continue;
                    dist[nk] = nc; prev[nk] = k; Push(nc, nk);
                }
            }
            }
            // the lots nearest the highway first: the further ones join their roads
            var order = new List<PropertyMarket.Lot>();
            foreach (var l in lots) if (!l.frontage) order.Add(l);
            order.Sort((a, b) => Mathf.Abs(a.r.center.x - HighwayX(a.r.center.y)).CompareTo(Mathf.Abs(b.r.center.x - HighwayX(b.r.center.y))));
            var onRoad = new Dictionary<int, (int road, int at)>(); // (the grid points the roads made so far run through)
            var bestD = new float[ResZ, ResX]; var roadY = new float[ResZ, ResX];
            for (int z = 0; z < ResZ; z++) for (int x = 0; x < ResX; x++) bestD[z, x] = 1e6f;
            foreach (var l in order)
            {
                // from the middle of a side, out past its margin: the side the highway's cheapest to get to from
                var r = l.r; Vector2 c = r.center;
                int bestK = -1; Vector2 edge = default, outDir = default; float best = float.MaxValue;
                foreach (var (p, o) in new[] { (new Vector2(c.x, r.yMin), Vector2.down), (new Vector2(c.x, r.yMax), Vector2.up), (new Vector2(r.xMin, c.y), Vector2.left), (new Vector2(r.xMax, c.y), Vector2.right) })
                    for (float outM = margin + RoadGrid * 0.75f; outM < margin + RoadGrid * 3f; outM += RoadGrid * 0.5f)
                    {
                        Vector2 q = p + o * outM;
                        int i = Mathf.RoundToInt((q.x - X0) / RoadGrid), j = Mathf.RoundToInt((q.y - Z0) / RoadGrid);
                        if (i < 0 || j < 0 || i >= nx || j >= nz) continue;
                        int k = j * nx + i;
                        if (blocked[k] || dist[k] == float.MaxValue) continue;
                        float cst = dist[k] + outM * 2f;
                        if (cst < best) { best = cst; bestK = k; edge = p; outDir = o; }
                        break;
                    }
                if (bestK < 0) { ForestRoadMisses++; continue; }
                // the way back from the lot to the highway, or to where it meets a road already made
                // (Nov 29 2026, "the dirt roads when they y off look weird they dont follow the terrain at all and overlap") it joins where it
                // first comes within a few metres of a road already made, right onto that road's middle: not on beside it, overlapping it
                var cells = new List<Vector2>(); int joinRoad = -1; Vector2 joinAt = default;
                var rawCells = new List<int>();
                for (int k = bestK; k >= 0; k = prev[k])
                {
                    cells.Add(new Vector2(GX(k % nx), GZ(k / nx))); rawCells.Add(k);
                    int ki = k % nx, kj = k / nx; bool hitIt = false;
                    for (int dj = -2; dj <= 2 && !hitIt; dj++)
                        for (int di = -2; di <= 2 && !hitIt; di++)
                        {
                            int qi = ki + di, qj = kj + dj; if (qi < 0 || qj < 0 || qi >= nx || qj >= nz) continue;
                            if (onRoad.TryGetValue(qj * nx + qi, out var hit)) { joinRoad = hit.road; var jp = ForestRoads[hit.road][hit.at]; joinAt = new Vector2(jp.x, jp.z); hitIt = true; }
                        }
                    if (hitIt) break;
                }
                if (joinRoad >= 0) { if (Vector2.Distance(cells[cells.Count - 1], joinAt) < 1f) cells.RemoveAt(cells.Count - 1); cells.Add(joinAt); }
                cells.Reverse(); // (from the join to the lot)
                if (cells.Count < 2) { ForestRoadMisses++; continue; }
                // straight out from the lot's edge to the first grid point (no corner cut across it)
                Vector2 last = cells[cells.Count - 1];
                Vector2 foot = edge + outDir * Mathf.Max(margin, Vector2.Dot(last - edge, outDir));
                if (Vector2.Distance(foot, last) > 0.5f) cells.Add(foot);
                // straightened: from each point on, as far as a straight line runs clear (up to 15 m, no steeper than the way it took), so the
                // grid's little zig-zags go; then smoothed into long curves, then a point every 2 m
                bool LineClear(Vector2 a, Vector2 b)
                {
                    float l = Vector2.Distance(a, b);
                    if (Mathf.Abs(GroundY(b.x, b.y) - GroundY(a.x, a.y)) > l * MaxPathGrade * 0.8f) return false;
                    for (float t = 0f; t <= l; t += 1f)
                    {
                        Vector2 p = Vector2.Lerp(a, b, l > 0f ? t / l : 0f);
                        int gi = Mathf.RoundToInt((p.x - X0) / RoadGrid), gj = Mathf.RoundToInt((p.y - Z0) / RoadGrid);
                        if (gi < 0 || gj < 0 || gi >= nx || gj >= nz) return false;
                        int gk = gj * nx + gi;
                        if ((blocked[gk] && !net[gk]) || easement[gk]) return false; // (and only along a lot line where the way did)
                    }
                    return true;
                }
                {
                    var keep = new List<Vector2> { cells[0] };
                    int at = 0;
                    while (at < cells.Count - 1)
                    {
                        int next = at + 1;
                        for (int j = at + 2; j < cells.Count && Vector2.Distance(cells[at], cells[j]) <= 15f; j++) if (LineClear(cells[at], cells[j])) next = j;
                        keep.Add(cells[next]); at = next;
                    }
                    cells = keep;
                }
                for (int pass = 0; pass < 4; pass++)
                {
                    var sm = new List<Vector2> { cells[0] };
                    for (int i = 0; i + 1 < cells.Count; i++) { sm.Add(Vector2.Lerp(cells[i], cells[i + 1], 0.25f)); sm.Add(Vector2.Lerp(cells[i], cells[i + 1], 0.75f)); }
                    sm.Add(cells[cells.Count - 1]); cells = sm;
                }
                cells.Add(edge); // (right up to its edge, square on)
                var pts = new List<Vector2> { cells[0] }; float carry = 0f;
                for (int i = 0; i + 1 < cells.Count; i++)
                {
                    Vector2 a = cells[i], b = cells[i + 1]; float sl = Vector2.Distance(a, b);
                    if (sl < 1e-4f) continue;
                    for (float t = 2f - carry; t <= sl; t += 2f) pts.Add(Vector2.Lerp(a, b, t / sl));
                    carry = (carry + sl) % 2f;
                }
                if (Vector2.Distance(pts[pts.Count - 1], edge) > 0.3f) pts.Add(edge);
                // its height: the ground's, evened out along it; where it joins, the highway's or the other road's; and never steeper than a
                // pickup can climb (cut in or built up where the ground is)
                var hy = new float[pts.Count];
                for (int i = 0; i < pts.Count; i++) hy[i] = GroundY(pts[i].x, pts[i].y);
                // the bridges: where it's over a river, from bank to bank (out to dry ground each side), its deck level over the water
                var fixedY = new bool[pts.Count]; var bridges = new List<(int a, int b)>(); int lastB = -1;
                for (int i = 0; i < pts.Count; i++)
                {
                    float we = WaterEdge(pts[i].x, pts[i].y);
                    if (we >= 0.5f || RiverDistance(pts[i].x, pts[i].y) - we <= 3.6f) continue;
                    int a = i, b = i;
                    while (b + 1 < pts.Count && (WaterEdge(pts[b + 1].x, pts[b + 1].y) < 0.5f && RiverDistance(pts[b + 1].x, pts[b + 1].y) - WaterEdge(pts[b + 1].x, pts[b + 1].y) > 3.6f)) b++;
                    while (a > 0 && WaterEdge(pts[a].x, pts[a].y) < 3.5f && i - a < 20) a--;
                    while (b + 1 < pts.Count && WaterEdge(pts[b].x, pts[b].y) < 3.5f && b - i < 40) b++;
                    if (a < 2) { i = b; continue; } // (not off the highway straight onto a bridge)
                    // (two that meet are one bridge)
                    if (a <= lastB + 2 && bridges.Count > 0) { a = bridges[bridges.Count - 1].a; bridges.RemoveAt(bridges.Count - 1); }
                    lastB = b;
                    // (a bridge runs straight from bank to bank: one deck, no joints on a bend)
                    for (int q = a + 1; q < b; q++) pts[q] = Vector2.Lerp(pts[a], pts[b], (q - a) / (float)(b - a));
                    // (Dec 10 2026, "theres also road issues still") and the road swings round onto the bridge's line over the 14 m before and
                    // after it: it came at the bank at whatever angle it was going and turned onto the deck in one point, a sharp corner where its
                    // dirt strip folded over on itself
                    if (BridgeEase)
                    {
                        // (the approach smoothed out: the piece onto the deck lies on its line, the points before it eased in between, so
                        // a road that came at the bank turning hard swings round over 20 m, not in a point)
                        Vector2 bd = (pts[b] - pts[a]).normalized;
                        int prevEnd = bridges.Count > 0 ? bridges[bridges.Count - 1].b : 0;
                        const int Ease = 10;
                        int a0 = Mathf.Max(Mathf.Max(1, prevEnd + 2), a - Ease), b1 = Mathf.Min(pts.Count - 2, b + Ease);
                        // (a curve from the road's own way at the far end to the bridge's line at the deck: the turn spread along it)
                        Vector2 Way(int q) { var d = pts[Mathf.Min(pts.Count - 1, q + 1)] - pts[Mathf.Max(0, q - 1)]; return d.sqrMagnitude > 1e-6f ? d.normalized : bd; }
                        void Curve(int q0, int q1, Vector2 t0, Vector2 t1)
                        {
                            Vector2 P0 = pts[q0], P3 = pts[q1]; float L = Vector2.Distance(P0, P3) / 3f;
                            Vector2 P1 = P0 + t0 * L, P2 = P3 - t1 * L;
                            for (int q = q0 + 1; q < q1; q++)
                            {
                                float t = (q - q0) / (float)(q1 - q0), u = 1f - t;
                                pts[q] = u * u * u * P0 + 3f * u * u * t * P1 + 3f * u * t * t * P2 + t * t * t * P3;
                            }
                        }
                        if (a - a0 >= 2) Curve(a0, a, Way(a0), bd);
                        if (b1 - b >= 2) Curve(b, b1, bd, Way(b1));
                        for (int q = a0 + 1; q < a; q++) { hy[q] = GroundY(pts[q].x, pts[q].y); BridgeEased++; }
                        for (int q = b + 1; q < b1; q++) { hy[q] = GroundY(pts[q].x, pts[q].y); BridgeEased++; }
                    }
                    float deck = Mathf.Max(GroundY(pts[a].x, pts[a].y), GroundY(pts[b].x, pts[b].y));
                    for (int q = a; q <= b; q++) deck = Mathf.Max(deck, WaterLevel(pts[q].x, pts[q].y) + BridgeClear);
                    for (int q = a; q <= b; q++) { hy[q] = deck; fixedY[q] = true; }
                    bridges.Add((a, b));
                    i = b;
                }
                for (int pass = 0; pass < 6; pass++)
                {
                    var o = (float[])hy.Clone();
                    for (int i = 1; i + 1 < pts.Count; i++) { if (fixedY[i]) continue; float s = 0f; int n = 0; for (int w = -8; w <= 8; w++) { int q = Mathf.Clamp(i + w, 0, pts.Count - 1); s += o[q]; n++; } hy[i] = s / n; }
                }
                Vector2 j0 = pts[0];
                float joinY = OnHighway(j0.x, j0.y, 5f) ? HighwayY(j0.y) - 0.05f : hy[0];
                if (joinRoad >= 0) { float bd = float.MaxValue; foreach (var q in ForestRoads[joinRoad]) { float dd = (q.x - j0.x) * (q.x - j0.x) + (q.z - j0.y) * (q.z - j0.y); if (dd < bd) { bd = dd; joinY = q.y; } } }
                hy[0] = joinY; fixedY[0] = true;
                const float maxGrade = 0.3f;
                // (never steeper than that, the join and the bridge decks held where they are: the ground's built up or cut down to them)
                for (int pass = 0; pass < 3; pass++)
                {
                    for (int i = 1; i < pts.Count; i++) { if (fixedY[i]) continue; float run = Vector2.Distance(pts[i], pts[i - 1]) * maxGrade; hy[i] = Mathf.Clamp(hy[i], hy[i - 1] - run, hy[i - 1] + run); }
                    for (int i = pts.Count - 2; i >= 0; i--) { if (fixedY[i]) continue; float run = Vector2.Distance(pts[i], pts[i + 1]) * maxGrade; hy[i] = Mathf.Clamp(hy[i], hy[i + 1] - run, hy[i + 1] + run); }
                }
                // (and once more from the join on, so it comes off the highway or the other road at that grade too)
                for (int i = 1; i < pts.Count; i++) { if (fixedY[i]) continue; float run = Vector2.Distance(pts[i], pts[i - 1]) * maxGrade; hy[i] = Mathf.Clamp(hy[i], hy[i - 1] - run, hy[i - 1] + run); }
                // (held at both ends, the join and a bridge too close to it, it can't be laid no steeper than a pickup climbs: not laid)
                {
                    float worst = 0f;
                    for (int i = 1; i < pts.Count; i++) worst = Mathf.Max(worst, Mathf.Abs(hy[i] - hy[i - 1]) / Mathf.Max(0.1f, Vector2.Distance(pts[i], pts[i - 1])));
                    if (worst > 0.34f) { if (RoadDiag) Debug.Log($"[Map] too steep to lay ({worst * 100f:0} %), from {pts[0]}"); ForestRoadMisses++; continue; }
                }
                var road = new List<Vector3>(pts.Count);
                for (int i = 0; i < pts.Count; i++) road.Add(new Vector3(pts[i].x, hy[i], pts[i].y));
                // (no hairpins: a road that has to double back on itself up a hill isn't laid; the lot's left without one)
                {
                    bool hairpin = false;
                    // (its last few metres, turning in off a lot line to the gate, and where it comes off another road, are a corner: fine)
                    int hpAt = -1;
                    // (a bend's fine; turning back on itself, more than 110 degrees in 32 m, is a switchback)
                    for (int i = 8; i + 10 < pts.Count && !hairpin; i++)
                    {
                        Vector2 u = pts[i] - pts[i - 8], v = pts[Mathf.Min(pts.Count - 1, i + 8)] - pts[i];
                        if (u.sqrMagnitude > 1f && v.sqrMagnitude > 1f && Vector2.Angle(u, v) > 110f) { hairpin = true; hpAt = i; }
                    }
                    if (hairpin)
                    {
                        if (RoadDiag) Debug.Log($"[Map] hairpin at point {hpAt} of {pts.Count} ({pts[hpAt]}, ground {GroundY(pts[hpAt].x, pts[hpAt].y):0.0}, from {GroundY(pts[0].x, pts[0].y):0.0} to {GroundY(edge.x, edge.y):0.0})");
                        ForestRoadMisses++; ForestHairpins++; continue;
                    }
                }
                int ri = ForestRoads.Count;
                ForestRoads.Add(road);
                foreach (var (a, b) in bridges) ForestBridges.Add((ri, a, b));
                l.gate = edge; l.gateDir = -outDir; // (the way the road comes in: into the lot)
                // the later lots join it where their way back meets it (its smoothed line, and the grid way it was laid along)
                for (int i = 0; i < pts.Count; i++)
                {
                    int gi = Mathf.RoundToInt((pts[i].x - X0) / RoadGrid), gj = Mathf.RoundToInt((pts[i].y - Z0) / RoadGrid);
                    if (gi >= 0 && gj >= 0 && gi < nx && gj < nz) onRoad.TryAdd(gj * nx + gi, (ri, i));
                }
                foreach (int k in rawCells)
                {
                    if (onRoad.ContainsKey(k)) continue;
                    Vector2 kp = new Vector2(GX(k % nx), GZ(k / nx)); int bi = 0; float bd = float.MaxValue;
                    for (int i = 0; i < pts.Count; i++) { float d = (pts[i] - kp).sqrMagnitude; if (d < bd) { bd = d; bi = i; } }
                    if (bd < 36f) onRoad.TryAdd(k, (ri, bi));
                }
                Stamp(road, bestD, roadY);
            }
            // cut into the ground: a level bed the road's width, its banks blended into the hill. Through a creek only cut, never filled:
            // the road fords it, the creek runs on over it
            float reach = ForestRoadHalf + 2.6f + ForestRoadBlend;
            for (int z = 0; z < ResZ; z++)
                for (int x = 0; x < ResX; x++)
                {
                    float d = bestD[z, x];
                    if (d >= reach) continue;
                    float wx = X0 + x * Cell, wz = Z0 + z * Cell;
                    if (OutsideRect(new Vector2(wx, wz), Field) < 2f || OnHighway(wx, wz, CorridorHalf - HighwayHalf + 2f) || Protected(wx, wz) > 0.5f) continue;
                    // (flat a drawn ground triangle out past the dirt's edge: the low-poly ground is drawn every other height point, and a
                    // triangle reaching from under the road out to the bank stuck up through the dirt on a hillside, "the grass sticks into them")
                    const float bed = ForestRoadHalf + 2.6f;
                    float k = d <= bed ? 1f : 1f - Mathf.SmoothStep(0f, 1f, (d - bed) / ForestRoadBlend);
                    float to = Mathf.Lerp(height[z, x], roadY[z, x] - 0.02f, k);
                    // (in the water, only ever cut: a creek's forded and runs on over it, a river runs on under its bridge)
                    height[z, x] = WaterEdge(wx, wz) < 1f ? Mathf.Min(height[z, x], to) : to;
                }
            froadD = bestD;
            ForestRoadMs = sw.Elapsed.TotalMilliseconds;
            int open = 0, reached = 0, wet = 0, kept = 0, owned = 0; for (int k = 0; k < nn; k++) if (!blocked[k]) { open++; if (dist[k] < float.MaxValue) reached++; }
            for (int j = 0; j < nz; j++) for (int i = 0; i < nx; i++) { int k = j * nx + i; if (!blocked[k] || net[k]) continue; float x = GX(i), z = GZ(j); if (WaterEdge(x, z) < 4f) wet++; else if (Protected(x, z) > 0.3f) kept++; else owned++; }
            ForestReach = open > 0 ? (float)reached / open : 0f;
            Debug.Log($"[Map] forest roads: {nn} grid points, {open} open ({reached} reached{(RoadDiag ? $"; {DiagAnyGrade} if no hill were too steep" : "")}), {ForestBridges.Count} bridges, blocked: {wet} by the rivers, {kept} the start and the town, {owned} the lots, crown land and the edges");
            Debug.Log($"[Map] {ForestRoads.Count} forest roads out to the lots ({ForestRoadMisses} lots out of reach), worked out in {ForestRoadMs:0} ms; {ForestReach * 100f:0} % of the open country can be reached");
        }

        /// <summary>The road's distance and height at each height point near it (the nearest stretch of road wins).</summary>
        static void Stamp(List<Vector3> road, float[,] bestD, float[,] roadY)
        {
            float reach = ForestRoadHalf + 2.6f + ForestRoadBlend;
            for (int s = 0; s + 1 < road.Count; s++)
            {
                Vector3 a = road[s], b = road[s + 1];
                Vector2 a2 = new Vector2(a.x, a.z), ab = new Vector2(b.x - a.x, b.z - a.z); float l2 = Mathf.Max(1e-6f, ab.sqrMagnitude);
                int x0 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(a.x, b.x) - reach - X0) / Cell)), x1 = Mathf.Min(ResX - 1, Mathf.CeilToInt((Mathf.Max(a.x, b.x) + reach - X0) / Cell));
                int z0 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(a.z, b.z) - reach - Z0) / Cell)), z1 = Mathf.Min(ResZ - 1, Mathf.CeilToInt((Mathf.Max(a.z, b.z) + reach - Z0) / Cell));
                for (int z = z0; z <= z1; z++)
                    for (int x = x0; x <= x1; x++)
                    {
                        Vector2 p = new Vector2(X0 + x * Cell, Z0 + z * Cell);
                        float t = Mathf.Clamp01(Vector2.Dot(p - a2, ab) / l2);
                        float d = Vector2.Distance(p, a2 + ab * t);
                        if (d < bestD[z, x]) { bestD[z, x] = d; roadY[z, x] = Mathf.Lerp(a.y, b.y, t); }
                    }
            }
        }

        /// <summary>The forest roads drawn: a dirt strip along each, a little over its bed.</summary>
        static void DrawForestRoads(MeshKit kit, Transform parent)
        {
            if (ForestRoads.Count == 0) return;
            // (Dec 8 2026) the dirt strips drawn so they change with the ground under them (ForestRoadLive); the bridges here as before
            if (ForestRoadLive.On) ForestRoadLive.Make(parent, ForestRoads, ForestBridges);
            var dirt = Mat("Forest road dirt", new Color(0.47f, 0.38f, 0.27f), 0.08f);
            var verge = Mat("Forest road gravel", new Color(0.55f, 0.5f, 0.42f), 0.08f);
            var timber = Mat("Forest bridge timber", new Color(0.36f, 0.27f, 0.18f), 0.1f);
            for (int r = 0; r < ForestRoads.Count; r++)
            {
                var rd = ForestRoads[r];
                var over = new bool[rd.Count];
                foreach (var (road, a, b) in ForestBridges) if (road == r) for (int q = a + 1; q < b; q++) over[q] = true;
                // (in pieces, broken where a bridge carries it)
                var line = new List<Vector3>(rd.Count);
                void Flush()
                {
                    if (line.Count >= 2 && !ForestRoadLive.On)
                    {
                        kit.Ribbon(dirt, line, 0f, ForestRoadHalf - 0.3f, 0f);
                        // (two worn wheel tracks of lighter gravel)
                        kit.Ribbon(verge, line, 0.9f, 0.28f, 0.035f);
                        kit.Ribbon(verge, line, -0.9f, 0.28f, 0.035f);
                    }
                    line.Clear();
                }
                for (int i = 0; i < rd.Count; i++) { if (over[i]) { Flush(); continue; } line.Add(rd[i] + Vector3.up * 0.07f); }
                Flush();
            }
            // the bridges: one straight plank deck from bank to bank, its top level with the road's dirt where it meets it, on log
            // stringers, a low rail each side, a sill log under each end set into the bank; solid (one box to drive on)
            var solid = new GameObject("Forest road bridges"); solid.transform.SetParent(parent, false);
            const float top = 0.07f, thick = 0.24f;
            foreach (var (road, a, b) in ForestBridges)
            {
                var rd = ForestRoads[road];
                Vector3 p = rd[a] + Vector3.up * top, q = rd[b] + Vector3.up * top; Vector3 d = q - p;
                if (new Vector2(d.x, d.z).sqrMagnitude < 1e-4f) continue;
                var rot = Quaternion.LookRotation(d.normalized);
                // (a little onto the road at each end, under its dirt: no gap, no step)
                float len = d.magnitude + 1.2f;
                Vector3 c = (p + q) * 0.5f + rot * Vector3.down * (thick * 0.5f);
                kit.Box(timber, c, new Vector3(ForestRoadHalf * 2f, thick, len), rot);
                foreach (int sd in new[] { -1, 1 })
                {
                    Vector3 s = rot * Vector3.right * sd;
                    kit.Box(timber, c + s * (ForestRoadHalf - 0.1f) + rot * Vector3.up * 0.4f, new Vector3(0.16f, 0.16f, len - 2.4f), rot);
                    kit.Box(timber, c + s * (ForestRoadHalf * 0.6f) + rot * Vector3.down * 0.4f, new Vector3(0.42f, 0.42f, len - 0.6f), rot);
                }
                foreach (var e in new[] { p, q })
                    kit.Box(timber, e + Vector3.down * (thick + 0.35f), new Vector3(ForestRoadHalf * 2f + 0.4f, 0.5f, 0.6f), rot);
                var deck = new GameObject("Deck"); deck.transform.SetParent(solid.transform, false);
                deck.transform.SetPositionAndRotation(c, rot);
                var bc = deck.AddComponent<BoxCollider>(); bc.size = new Vector3(ForestRoadHalf * 2f, thick, len);
            }
        }
    }
}
