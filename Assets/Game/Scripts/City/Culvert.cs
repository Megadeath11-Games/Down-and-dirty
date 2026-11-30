using System.Collections.Generic;
using FPSBase.World;
using UnityEngine;

namespace FPSBase.City
{
    /// <summary>
    /// (Nov 29 2026, "add working culverts so i can build roads across the water") Culvert pipes are precast concrete pipe sections from the
    /// block yard (ConcreteBlock kinds with a bore): set down on the ground, the ones lying end to end in a line make one culvert, and the
    /// water runs through it from one open end to the other (RiverWater does the flow). Fill a road over the middle and leave the ends clear.
    /// </summary>
    public static class Culvert
    {
        static readonly Dictionary<ConcreteBlock, RiverWater.CulvertRun> runOf = new();
        static float tick; static long lastSig = -1; static int lastN = -1;

        /// <summary>The culvert a pipe section is part of (null if it isn't laid: on the chain, on a trailer).</summary>
        public static RiverWater.CulvertRun RunOf(ConcreteBlock b) { Refresh(); return b != null && runOf.TryGetValue(b, out var r) ? r : null; }
        public static int Count { get { Refresh(); return RiverWater.Culverts.Count; } }

        static bool Laid(ConcreteBlock b) => b != null && b.Info.pipe > 0f && b.HookedBy == null && b.ChainedTo == null && b.Registered && Mathf.Abs(b.transform.forward.y) < 0.5f;

        /// <summary>Looks at the pipes again (twice a second at most, or `now`) and joins the ones laid end to end into runs.</summary>
        public static void Refresh(bool now = false)
        {
            if (!now && Time.time - tick < 0.5f && Time.time >= tick) return;
            tick = Time.time;
            long sig = 17;
            var ps = new List<ConcreteBlock>();
            foreach (var b in ConcreteBlock.All)
            {
                if (!Laid(b)) continue;
                ps.Add(b);
                Vector3 p = b.transform.position, f = b.transform.forward;
                unchecked { sig = sig * 31 + Mathf.RoundToInt(p.x * 50f); sig = sig * 31 + Mathf.RoundToInt(p.y * 50f); sig = sig * 31 + Mathf.RoundToInt(p.z * 50f); sig = sig * 31 + Mathf.RoundToInt(f.x * 100f); sig = sig * 31 + Mathf.RoundToInt(f.z * 100f); sig = sig * 31 + b.kind; }
            }
            if (sig == lastSig && ps.Count == lastN) return;
            lastSig = sig; lastN = ps.Count;
            int n = ps.Count;
            var c = new Vector3[n]; var e = new Vector3[n, 2]; var used = new bool[n, 2]; var group = new int[n];
            for (int i = 0; i < n; i++)
            {
                var t = ps[i].transform; Vector3 s = ps[i].Size;
                c[i] = t.position + t.up * (s.y * 0.5f);
                e[i, 0] = c[i] - t.forward * (s.z * 0.5f); e[i, 1] = c[i] + t.forward * (s.z * 0.5f);
                group[i] = i;
            }
            int Find(int i) { while (group[i] != i) i = group[i] = group[group[i]]; return i; }
            for (int i = 0; i < n; i++)
                for (int j = i + 1; j < n; j++)
                {
                    if (ps[i].kind != ps[j].kind || Mathf.Abs(Vector3.Dot(ps[i].transform.forward, ps[j].transform.forward)) < 0.9f) continue;
                    for (int s = 0; s < 2; s++)
                        for (int t = 0; t < 2; t++)
                            if (!used[i, s] && !used[j, t] && (e[i, s] - e[j, t]).sqrMagnitude < 0.5f * 0.5f) { used[i, s] = used[j, t] = true; group[Find(i)] = Find(j); }
                }
            var old = new List<RiverWater.CulvertRun>(RiverWater.Culverts);
            RiverWater.Culverts.Clear(); runOf.Clear();
            for (int g = 0; g < n; g++)
            {
                if (Find(g) != g) continue;
                var free = new List<(Vector3 p, Vector3 dir)>(); int sections = 0;
                for (int i = 0; i < n; i++)
                {
                    if (Find(i) != g) continue;
                    sections++;
                    for (int s = 0; s < 2; s++) if (!used[i, s]) free.Add((e[i, s], (e[i, s] - c[i]).normalized));
                }
                if (free.Count != 2) continue; // (a ring, or a fork: not a culvert)
                // (the higher end first: water mostly runs a to b)
                if (free[0].p.y < free[1].p.y) free.Reverse();
                RiverWater.CulvertRun run = null;
                foreach (var o in old) if ((o.a - free[0].p).sqrMagnitude < 0.01f && (o.b - free[1].p).sqrMagnitude < 0.01f) run = o; // (the same culvert as before: its flow kept)
                run ??= new RiverWater.CulvertRun();
                run.a = free[0].p; run.outA = free[0].dir; run.b = free[1].p; run.outB = free[1].dir; run.sections = sections;
                for (int i = 0; i < n; i++) if (Find(i) == g) { run.bore = ps[i].Info.pipe; runOf[ps[i]] = run; }
                RiverWater.Culverts.Add(run);
            }
            RiverWater.CulvertsVersion++;
        }

        /// <summary>What a pipe section says when you look at it.</summary>
        public static string Status(ConcreteBlock b)
        {
            var r = RunOf(b);
            if (r == null) return b.HookedBy != null || b.ChainedTo != null ? "" : "set it down in the creek bed, end to end with the next";
            string len = r.sections > 1 ? $"{r.sections} sections, {Vector3.Distance(r.a, r.b):0.0} m" : "1 section";
            if (!r.openA || !r.openB) return $"culvert, {len}: an end's buried, dig it clear";
            float q = Mathf.Abs(r.flow) * 1000f;
            return q >= 1f ? $"culvert, {len}: {q:0} L/s running through" : $"culvert, {len}: dry";
        }
    }
}
