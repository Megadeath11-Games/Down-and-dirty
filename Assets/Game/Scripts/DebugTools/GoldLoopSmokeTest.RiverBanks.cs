using System.Collections;
using System.Collections.Generic;
using FPSBase.Mining;
using FPSBase.Vehicles;
using UnityEngine;
using WG = FPSBase.World.WorldGen;
using RW = FPSBase.World.RiverWater;

namespace FPSBase.DebugTools
{
    public partial class GoldLoopSmokeTest
    {
        /// <summary>(Dec 10 2026, "when loading in the rivers there are spots where the banks are not high enough and it floods when you get
        /// close. fix that") On a few generated maps: every river's and creek's banks checked from the map's heights (the ground beside the
        /// water higher than its top), then the running water's window walked down every river and creek, run a while at each stop, and no
        /// water may stand more than a metre past the river's drawn edge on ground nobody's touched.</summary>
        IEnumerator RiverBankTests()
        {
            var maps = new List<FPSBase.World.MapSettings>();
            { var ms = FPSBase.World.MapSettings.Default; ms.seed = 4242; ms.hills = 0.7f; ms.cliffs = 0.4f; ms.mountains = 0.8f; ms.rivers = 3; maps.Add(ms); }
            { var ms = FPSBase.World.MapSettings.Default; ms.seed = 9157; ms.hills = 0.3f; ms.cliffs = 0.1f; ms.mountains = 0.3f; ms.rivers = 4; maps.Add(ms); }
            string only = System.Environment.GetEnvironmentVariable("BANK_MAPS"); // (e.g. "0" for the first map only)
            // (the banks alone, from the heights: quick, so on more maps)
            var staticSeeds = new[] { 4242, 9157, 12345, 777, 31337, 2026 };
            var cam = Camera.main != null ? Camera.main : TuftRenderer.ActiveCamera();
            var player = cam != null ? cam.GetComponentInParent<FPSBase.Player.SourceMovement>() : null;
            if (player != null) { player.enabled = false; var pl = player.GetComponent<FPSBase.Player.PlayerLook>(); if (pl != null) pl.enabled = false; }
            var vcam = cam != null ? cam.GetComponent<VehicleCamera>() : null; if (vcam != null) vcam.enabled = false;

            foreach (int seed in staticSeeds)
            {
                var ms = FPSBase.World.MapSettings.Default; ms.seed = seed; ms.rivers = 3;
                if (seed == 4242) { ms.hills = 0.7f; ms.cliffs = 0.4f; ms.mountains = 0.8f; }
                if (seed == 9157) { ms.hills = 0.3f; ms.cliffs = 0.1f; ms.mountains = 0.3f; ms.rivers = 4; }
                if (seed == 777) { ms.hills = 0.9f; ms.mountains = 1f; ms.cliffs = 0.6f; }
                if (seed == 2026) { ms.size = 1; ms.rivers = 4; }
                WG.Generate(ms);
                yield return null;
                int pts = 0, low = 0, open = 0; string worst = ""; float worstBy = 0f;
                var rivers = WG.Rivers;
                for (int r = 0; r < rivers.Count; r++)
                {
                    var rv = rivers[r];
                    float edge = rv.halfWidth + (rv.creek ? 0.5f : 1.5f);
                    for (int j = 1; j < rv.path.Count - 1; j++)
                    {
                        Vector3 p = rv.path[j];
                        if (!Inland(p)) continue;
                        Vector3 dir = rv.path[j + 1] - rv.path[j - 1]; dir.y = 0f; if (dir.sqrMagnitude < 1e-4f) continue; dir.Normalize();
                        Vector3 side = new Vector3(dir.z, 0f, -dir.x);
                        float top = p.y + rv.depth;
                        foreach (int sd in new[] { -1, 1 })
                        {
                            pts++;
                            // past the drawn edge + 1 m, out to 10 m more: where's ground under the water's top, before the bank's higher than it
                            float below = 0f; bool shut = false, crossed = false;
                            for (float o = edge + 1f; o <= edge + 11f; o += 0.5f)
                            {
                                Vector3 q = p + side * (sd * o);
                                if (WG.WaterEdge(q.x, q.z) < 1f) { crossed = true; break; } // (into other water: a confluence, not a bank)
                                float gy = RW.Ground(q.x, q.z);
                                if (gy > 900f) { shut = true; break; }
                                if (gy >= top + 0.05f) { shut = true; break; }
                                below = Mathf.Max(below, top - gy);
                            }
                            if (crossed) continue;
                            if (below > 0.03f) { low++; if (below > worstBy) { worstBy = below; worst = $"{(rv.creek ? "creek" : "river")} {r} point {j}/{rv.path.Count} at ({p.x:0},{p.z:0}) side {sd}: ground {below:0.00} m under the water's top"; } }
                            if (!shut) open++;
                        }
                    }
                }
                if (WG.BankWhy.Length > 0) log.AppendLine($"INFO  map {seed} bank why: {WG.BankWhy}");
                log.AppendLine($"INFO  map {seed}: {rivers.Count - WG.CreekCount} rivers, {WG.CreekCount} creeks ({WG.BankRaised} heights raised for banks, at most {WG.BankRaisedMax:0.00} m, at ({WG.BankRaisedAt.x:0},{WG.BankRaisedAt.y:0}) by water {WG.WaterEdge(WG.BankRaisedAt.x, WG.BankRaisedAt.y):0.0} m away, its top {WG.WaterLevel(WG.BankRaisedAt.x, WG.BankRaisedAt.y):0.0}); banks looked at {pts}: {low} with ground under the water's top past the edge ({open} never rising above it within 10 m); worst {worst}");
                Check(low == 0, $"map {seed}: the ground beside every river and creek is higher than its water ({low} of {pts} bank spots lower; worst {worstBy:0.00} m)");
            }

            for (int mi = 0; mi < maps.Count; mi++)
            {
                if (!string.IsNullOrEmpty(only) && !only.Contains(mi.ToString())) continue;
                var ms = maps[mi];
                WG.Generate(ms);
                yield return null;
                var rivers = WG.Rivers;
                var flooded = new HashSet<long>();
                var spots = new List<(float area, string what, Vector3 at)>();
                int stops = 0, profiles = 0; float fordWet = 0f, deepWet = 0f, nearRoad = 0f; var sw = System.Diagnostics.Stopwatch.StartNew();
                for (int r = 0; r < rivers.Count; r++)
                {
                    var rv = rivers[r];
                    float stride = 90f, run = 1e9f; Vector3 last = Vector3.zero;
                    for (int j = 0; j < rv.path.Count; j++)
                    {
                        Vector3 p = rv.path[j];
                        if (j > 0) run += Vector3.Distance(new Vector3(p.x, 0f, p.z), new Vector3(last.x, 0f, last.z));
                        last = p;
                        bool end = j == rv.path.Count - 1;
                        if (run < stride && !(end && run > 30f)) continue;
                        if (!Inland(p)) continue;
                        run = 0f; stops++;
                        Vector3 at = new Vector3(p.x, WG.GroundY(p.x, p.z), p.z);
                        for (int i = 0; i < 30; i++)
                        {
                            if (cam != null) cam.transform.SetPositionAndRotation(at + new Vector3(0f, 8f, -12f), Quaternion.LookRotation(new Vector3(0f, -8f, 12f)));
                            FPSBase.World.CountryGround.Step(at);
                            yield return null;
                        }
                        RW.Place(at);
                        string dumpAt = System.Environment.GetEnvironmentVariable("BANK_DUMP"); // ("seed,river,point": the window's ground and water written out there)
                        if (dumpAt == $"{ms.seed},{r},{j}")
                        {
                            float tRun = 0f;
                            foreach (float tt in new[] { 0f, 2f, 8f, 25f })
                            {
                                if (tt > tRun) { RW.Run(tt - tRun); tRun = tt; }
                                var sbd = new System.Text.StringBuilder("x,z,ground,depth,edge,plan,road\n");
                                for (float dz = -60f; dz <= 60f; dz += RW.C)
                                    for (float dx = -60f; dx <= 60f; dx += RW.C)
                                    {
                                        Vector3 q = new Vector3(at.x + dx, 0f, at.z + dz);
                                        if (!RW.DepthAt(q, out float d, out float tp)) continue;
                                        sbd.Append($"{q.x:0.00},{q.z:0.00},{tp - d:0.000},{d:0.000},{WG.WaterEdge(q.x, q.z):0.00},{WG.WaterLevel(q.x, q.z):0.00},{(WG.OnForestRoad(q.x, q.z, 0f) ? 1 : 0)}\n");
                                    }
                                System.IO.File.WriteAllText($"Logs/bankdump_{tt:0}.csv", sbd.ToString());
                            }
                            var sbp = new System.Text.StringBuilder("x,z,bed,top\n");
                            foreach (var pq in rv.path) sbp.Append($"{pq.x:0.00},{pq.z:0.00},{pq.y:0.000},{pq.y + rv.depth:0.000}\n");
                            System.IO.File.WriteAllText("Logs/bankdump_path.csv", sbp.ToString());
                            log.AppendLine($"INFO  (dumped the window at {at})");
                        }
                        else RW.Run(float.TryParse(System.Environment.GetEnvironmentVariable("BANK_RUN"), out float brun) ? brun : 25f);
                        // the window's squares near you (its outer ring left out: water running out over the window's edge piles a little there)
                        float area = 0f, deepest = 0f; Vector3 wAt = at; string why = "";
                        for (float dz = -46f; dz <= 46f; dz += RW.C)
                            for (float dx = -46f; dx <= 46f; dx += RW.C)
                            {
                                Vector3 q = new Vector3(at.x + dx, 0f, at.z + dz);
                                if (!RW.DepthAt(q, out float d, out float tp) || d <= RW.DrawMin) continue;
                                if (!Inland(q)) continue;
                                float we = WG.WaterEdge(q.x, q.z), half = WG.RiverDistance(q.x, q.z) - we;
                                float edge = half + (half < 2.5f ? 0.5f : 1.5f);
                                if (WG.RiverDistance(q.x, q.z) <= edge + 1f) continue;
                                if (PastEveryEdge(q) <= 1f) continue; // (in a wide river's channel where a creek comes in: the creek's middle is nearer, its edge isn't)
                                if (WG.OnForestRoad(q.x, q.z, 1.5f)) { fordWet += RW.C * RW.C; continue; } // (a ford: the road runs down through the water)
                                long key = ((long)Mathf.FloorToInt(q.x / RW.C) << 32) ^ (uint)Mathf.FloorToInt(q.z / RW.C);
                                if (!flooded.Add(key)) continue;
                                area += RW.C * RW.C;
                                if (d > 0.3f) deepWet += RW.C * RW.C;
                                if (WG.OnForestRoad(q.x, q.z, 12f) || Mathf.Abs(q.x - WG.HighwayX(q.z)) < 30f) nearRoad += RW.C * RW.C;
                                if (d > deepest)
                                {
                                    deepest = d; wAt = q;
                                    float lvl = WG.WaterLevel(q.x, q.z);
                                    why = $"{d:0.00} m deep, {WG.RiverDistance(q.x, q.z) - edge:0.0} m past the edge; ground {tp - d:0.00} (map {WG.GroundY(q.x, q.z):0.00}), the river's top there {lvl:0.00}{(WG.OnForestRoad(q.x, q.z, 3f) ? ", on a forest road" : "")}";
                                }
                            }
                        if (area > 100f && profiles < 6 && System.Environment.GetEnvironmentVariable("BANK_PROFILE") == "1")
                        {
                            profiles++;
                            var sb = new System.Text.StringBuilder($"INFO    profile {(rv.creek ? "creek" : "river")} {r} at {j} (half {rv.halfWidth:0.0}, depth {rv.depth:0.00}, flow {rv.flow:0.0}): k bed/ground/top-sim/top-plan/min-across ");
                            for (int k = Mathf.Max(1, j - 16); k <= Mathf.Min(rv.path.Count - 2, j + 24); k += 2)
                            {
                                var c = rv.path[k]; Vector3 dir = rv.path[k + 1] - rv.path[k - 1]; dir.y = 0f; dir.Normalize(); var sd = new Vector3(dir.z, 0f, -dir.x);
                                float gmin = 1e9f, tmax = -1e9f;
                                for (float o = -rv.halfWidth; o <= rv.halfWidth; o += 0.5f) { var q = c + sd * o; gmin = Mathf.Min(gmin, RW.Ground(q.x, q.z)); if (RW.DepthAt(q, out float dd, out float tt) && dd > 0.01f) tmax = Mathf.Max(tmax, tt); }
                                RW.DepthAt(c, out float d0, out float t0);
                                sb.Append($"| {k}{(WG.OnForestRoad(c.x, c.z, 2f) ? "R" : "")}{(Mathf.Abs(c.x - WG.HighwayX(c.z)) < 12f ? "H" : "")}: {c.y:0.00}/{RW.Ground(c.x, c.z):0.00}/{(d0 > 0.01f ? t0 : -1f):0.00}/{c.y + rv.depth:0.00}/{gmin:0.00} ");
                            }
                            log.AppendLine(sb.ToString());
                        }
                        if (area > 0.5f) spots.Add((area, $"{(rv.creek ? "creek" : "river")} {r} point {j}/{rv.path.Count}: {area:0} m² flooded, deepest at ({wAt.x:0},{wAt.z:0}) {why}", wAt));
                    }
                }
                spots.Sort((a, b) => b.area.CompareTo(a.area));
                float total = 0f; foreach (var s in spots) total += s.area;
                log.AppendLine($"INFO  map {ms.seed}: the running water walked down {rivers.Count} rivers and creeks, {stops} stops in {sw.Elapsed.TotalSeconds:0} s; {total:0} m² of water past the banks at {spots.Count} stops (and {fordWet:0} m² on forest roads where they ford the water, not counted); {deepWet:0} m² of it deeper than 30 cm, {nearRoad:0} m² within 12 m of a forest road or 30 m of the highway");
                for (int k = 0; k < Mathf.Min(8, spots.Count); k++) log.AppendLine($"INFO    {spots[k].what}");
                if (spots.Count > 0 && System.Environment.GetEnvironmentVariable("BANK_SHOTS") == "1")
                {
                    var w = spots[0].at; w.y = WG.GroundY(w.x, w.z);
                    yield return ShotAt(w + new Vector3(10f, 9f, -14f), w, $"Screenshots/riverbank_flood_{ms.seed}.png");
                }
                // (a few square metres here and there of water lapping just over a metre past: not a flood)
                Check(total < 20f && (spots.Count == 0 || spots[0].area < 8f), $"map {ms.seed}: walking down every river and creek, the running water stays in its banks ({total:0} m² past them in all, at {spots.Count} of {stops} stops)");
            }
        }

        /// <summary>Out in the country: not by the map's edge (the gorges through the mountains round it) nor the start area and town.</summary>
        /// <summary>How far past the nearest edge of any river's or creek's water (its bank's margin included), or very far.</summary>
        static float PastEveryEdge(Vector3 q)
        {
            float best = 1e6f;
            foreach (var rv in WG.Rivers)
            {
                float margin = rv.halfWidth + (rv.halfWidth < 2.5f ? 0.5f : 1.5f);
                var path = rv.path;
                for (int j = 0; j < path.Count; j++)
                {
                    float dx = path[j].x - q.x, dz = path[j].z - q.z;
                    if (Mathf.Abs(dx) > margin + best || Mathf.Abs(dz) > margin + best) continue;
                    best = Mathf.Min(best, Mathf.Sqrt(dx * dx + dz * dz) - margin);
                }
            }
            return best;
        }

        static bool Inland(Vector3 p)
        {
            var gb = WG.Bounds;
            if (p.x < gb.xMin + 70f || p.x > gb.xMax - 70f || p.z < gb.yMin + 70f || p.z > gb.yMax - 70f) return false;
            return WG.Protected(p.x, p.z) < 0.05f;
        }
    }
}
