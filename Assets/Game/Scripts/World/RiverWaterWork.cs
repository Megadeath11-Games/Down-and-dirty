using System.Collections.Generic;
using FPSBase.Mining;
using UnityEngine;

namespace FPSBase.World
{
    /// <summary>
    /// (Nov 29 2026, "add working culverts so i can build roads across the water ... and make it so that water can erode a dirt dam unless
    /// you have gravel mixed into it")
    /// Washing: water running faster than about 0.45 m/s over loose dirt (dirt that's been dug, dumped or pushed there) carries it off, the
    /// faster the quicker. A dirt dam holds still water, but once the water tops it the stream over the crest cuts it down and it breaches.
    /// Gravel armours it: with a quarter gravel or more in the mix it doesn't wash at all, with less it washes slower. What's washed off is
    /// carried down the stream and settles where the water slows (or is gone down the river). Ground that was never dug doesn't wash.
    /// Culverts: a run of pipes laid end to end carries water from one open end to the other, by how much higher the water stands at the
    /// inlet than at the outlet (an orifice: 0.6 x the pipe's bore x the square root of 2 g x the head), so a road can be filled over them.
    /// </summary>
    public partial class RiverWater
    {
        // ------------------------------------------------------------------ washing loose dirt away

        /// <summary>(tests) false: water washes nothing away (the old way).</summary>
        public static bool Erosion = true;
        /// <summary>Slower than this the water moves no dirt (m/s); the thickness washed off a second for each m/s over it; the share of
        /// gravel that stops it washing at all; and how much wear a square takes before it's taken off the ground (m).</summary>
        public const float ErodeSpeed = 0.45f, ErodeRate = 0.02f, ArmourGravel = 0.25f, WearStep = 0.02f;
        /// <summary>(tests) dirt washed off, carried right away down the river, and settled again further down (m3).</summary>
        public static float Washed, WashedAway, Settled;
        readonly float[] erod = new float[S * S], wear = new float[S * S];
        readonly List<int> washList = new();

        /// <summary>How easily the ground at a point washes (0 not at all: never dug, or armoured with gravel; 1 plain loose dirt).
        /// Called right after Ground() for the same point, so the dig ground there is the one it found.</summary>
        static float Soft(float x, float z)
        {
            var p = new Vector3(x, 0f, z);
            var s = lastSite;
            if (s == null || !s.Live || !s.Contains(p)) return 0f;
            float l = s.LooseAt(p, out float gf);
            return l > 0.02f ? Mathf.Clamp01(1f - gf / ArmourGravel) : 0f;
        }

        /// <summary>(in the water's step, off the main thread) the water over a square that can wash, running fast: it wears.</summary>
        void Wear(int i, float d, float dt, List<int> washed)
        {
            float qx = 0.5f * (fx[i - 1] + fx[i]), qz = 0.5f * (fz[i - S] + fz[i]);
            float v = Mathf.Sqrt(qx * qx + qz * qz) / (d * C);
            if (v <= ErodeSpeed) return;
            float was = wear[i];
            wear[i] = was + erod[i] * ErodeRate * Mathf.Min(v - ErodeSpeed, 3f) * dt;
            if (was < WearStep && wear[i] >= WearStep) washed.Add(i);
        }

        static DigSite SiteAt(Vector3 p)
        {
            if (lastSite != null && lastSite.Live && lastSite.Contains(p)) return lastSite;
            for (int i = 0; i < DigSite.All.Count; i++)
            {
                var s = DigSite.All[i];
                if (s != null && s.Live && s.Contains(p)) return lastSite = s;
            }
            return null;
        }

        /// <summary>(main thread, the step done) the worn squares' dirt taken off the ground and carried down the stream.</summary>
        /// <summary>(tests) times a friend's game showed the bits where the host's water was cutting.</summary>
        public static int FollowerBursts;

        void Erode()
        {
            if (washList.Count == 0) return;
            bool follower = KnockTree.NetFollower != null && KnockTree.NetFollower();
            bool off = !Erosion || !placed || follower; // (a friend's game: the host's water washes)
            // (Dec 2026, multiplayer) on a friend's game the bits it kicks up are still shown where the water's cutting loose dirt
            bool show = follower && Erosion && placed && !testRun;
            int done = 0;
            for (; done < washList.Count && done < 600; done++)
            {
                int i = washList[done];
                float t = wear[i]; wear[i] = 0f;
                if ((off && !show) || t <= 0f) continue;
                int x = i % S - 1, z = i / S - 1;
                if (x < 0 || z < 0 || x >= N || z >= N) continue;
                var p = new Vector3(CellX(x), 0f, CellZ(z));
                var site = SiteAt(p);
                if (site == null) continue;
                if (off)
                {
                    float there = site.LooseAt(p, out _);
                    if (there > 0.005f) { SiltFx.Burst(new Vector3(p.x, g[i] + h[i], p.z), Vel(i), Mathf.Min(Mathf.Min(t, 0.08f), there) * C * C); FollowerBursts++; }
                    continue;
                }
                var load = site.Wash(p, C * 0.5f, Mathf.Min(t, 0.08f));
                if (load.IsEmpty) continue;
                Washed += load.volume;
                // (Dec 2026) carried off in the water, bit by bit, and laid down where it settles
                if (SiltCarried) { AddSilt(p.x, p.z, load); if (!testRun) SiltFx.Burst(new Vector3(p.x, g[i] + h[i], p.z), Vel(i), load.volume); continue; }
                // carried along with the water till it slows in deeper water (it settles there), or out of the window (gone down the river)
                Vector2 q = new Vector2(x + 0.5f, z + 0.5f); bool settles = false; int j = i;
                for (int k = 0; k < 80; k++)
                {
                    Vector3 v = Vel(j); float sp = v.magnitude;
                    if (k >= 4 && sp < 0.25f && h[j] > 0.08f) { settles = true; break; }
                    if (sp < 0.02f) { settles = k >= 3; break; }
                    q += new Vector2(v.x, v.z) / sp * 0.9f;
                    int nx = Mathf.FloorToInt(q.x), nz = Mathf.FloorToInt(q.y);
                    if (nx < 1 || nz < 1 || nx > N - 2 || nz > N - 2) break;
                    j = I(nx, nz);
                }
                if (!settles) { WashedAway += load.volume; continue; }
                var to = new Vector3(CellX(j % S - 1), 0f, CellZ(j / S - 1));
                var ds = SiteAt(to);
                if (ds == null) { WashedAway += load.volume; continue; }
                Settled += load.volume;
                ds.Deposit(to, load, 0.9f);
            }
            washList.RemoveRange(0, done);
        }

        // ------------------------------------------------------------------ the dirt carried in the water

        // (Dec 2026, "make sure the erosion has particles and the dirt actually gets washed away and placed down on the river bed later
        // when the dirt settles") What's washed off is carried in the water as silt: lumps of it that go along with the current at its
        // speed, letting fall a share of what they carry the slower the water runs (and a little even in fast water), and all of it where
        // the water's gone. What falls is laid on the bed there a moment later, a few millimetres at a time. You see it as bits of dirt
        // going along in the water.
        /// <summary>(tests) false: what's washed off is put down at once where the water's slow further down (the old way).</summary>
        public static bool SiltCarried = true;
        /// <summary>Slower than this (m/s) silt starts to settle out, the slower the quicker; the share a second that settles out of
        /// still water, and out of running water anyway.</summary>
        public const float SettleSpeed = 0.35f, SettleRate = 0.5f, SettleAnyway = 0.015f;
        const int MaxSilt = 600;
        class Silt { public float x, z, age; public MaterialLoad load; }
        readonly List<Silt> silt = new();
        // (what's settled out, square by square, till it's laid on the bed)
        readonly Dictionary<long, (Vector3 at, MaterialLoad load)> laying = new();
        readonly List<long> laid = new();
        float layTimer;
        bool testRun;
        void ClearSilt() { silt.Clear(); laying.Clear(); }
        /// <summary>(tests) the lumps of silt in the water now, what they carry (m3), and where what's been laid down lies on average.</summary>
        public static int SiltLumps => Instance != null ? Instance.silt.Count : 0;
        public static float SiltCarrying { get { float v = 0f; if (Instance != null) foreach (var s in Instance.silt) v += s.load.volume; return v; } }
        public static Vector3 LaidSum; public static float LaidVol;

        void AddSilt(float x, float z, MaterialLoad load)
        {
            // (with a lump just put in close by: one lump)
            for (int k = silt.Count - 1; k >= 0 && k >= silt.Count - 12; k--)
            {
                var o = silt[k];
                if ((o.x - x) * (o.x - x) + (o.z - z) * (o.z - z) < 0.36f && o.age < 0.5f) { o.load.Add(load); return; }
            }
            if (silt.Count >= MaxSilt)
            {
                int best = 0; float bd = float.MaxValue;
                for (int k = 0; k < silt.Count; k++) { float d = (silt[k].x - x) * (silt[k].x - x) + (silt[k].z - z) * (silt[k].z - z); if (d < bd) { bd = d; best = k; } }
                silt[best].load.Add(load);
                return;
            }
            silt.Add(new Silt { x = x, z = z, load = load });
        }

        int SquareAt(float wx, float wz)
        {
            int x = Mathf.FloorToInt((wx - origin.x * ChunkM) / C), z = Mathf.FloorToInt((wz - origin.y * ChunkM) / C);
            if (x < 1 || z < 1 || x > N - 2 || z > N - 2) return -1;
            return I(x, z);
        }

        /// <summary>(main thread) the silt carried on `dt` s: moved with the water, a share settling out.</summary>
        void SiltStep(float dt, bool now = false, bool shown = false)
        {
            if (silt.Count > 0)
            {
                for (int k = silt.Count - 1; k >= 0; k--)
                {
                    var s = silt[k];
                    s.age += dt;
                    int j = SquareAt(s.x, s.z);
                    if (j < 0) { WashedAway += s.load.volume; silt.RemoveAt(k); continue; } // (out of the water we run: gone down the river)
                    float d = h[j];
                    if (d < 0.03f) { Lay(s.x, s.z, s.load); silt.RemoveAt(k); continue; }  // (the water's gone: it's left where it lay)
                    Vector3 v = Vel(j); float sp = v.magnitude;
                    // (substeps: a lump never jumps a square at a time)
                    float left = dt;
                    while (left > 1e-5f)
                    {
                        float st = Mathf.Min(left, sp > 0.01f ? 0.4f * C / sp : left);
                        s.x += v.x * st; s.z += v.z * st; left -= st;
                        int jj = SquareAt(s.x, s.z); if (jj < 0 || jj == j) continue;
                        j = jj; if (h[j] < 0.03f) break; v = Vel(j); sp = v.magnitude;
                    }
                    float f = Mathf.Min(1f, dt * (SettleRate * Mathf.Clamp01(1f - sp / SettleSpeed) + SettleAnyway));
                    if (f > 0f)
                    {
                        var part = s.load.Scaled(f);
                        s.load = s.load.Scaled(1f - f);
                        Lay(s.x, s.z, part);
                    }
                    if (s.load.volume < 2e-6f) { Lay(s.x, s.z, s.load); silt.RemoveAt(k); continue; }
                    if (shown) SiltFx.Carry(new Vector3(s.x, g[j] + h[j], s.z), v, d, s.load.volume, dt);
                }
            }
            if ((layTimer -= dt) <= 0f || now) { layTimer = 0.5f; LayDown(now); }
        }

        void Lay(float x, float z, MaterialLoad load)
        {
            if (load.volume <= 0f) return;
            long key = ((long)Mathf.FloorToInt(x / C) << 32) ^ (uint)Mathf.FloorToInt(z / C);
            if (laying.TryGetValue(key, out var e)) { e.load.Add(load); laying[key] = (e.at, e.load); }
            else laying[key] = (new Vector3((Mathf.FloorToInt(x / C) + 0.5f) * C, 0f, (Mathf.FloorToInt(z / C) + 0.5f) * C), load);
        }

        /// <summary>The silt that's settled laid on the bed: a square's once it's 3 mm thick there, or all of it (`all`).</summary>
        void LayDown(bool all)
        {
            if (laying.Count == 0) return;
            laid.Clear();
            foreach (var kv in laying)
            {
                if (!all && kv.Value.load.volume < 0.003f * C * C) continue;
                laid.Add(kv.Key);
                var at = kv.Value.at; var load = kv.Value.load;
                var ds = SiteAt(at);
                if (ds == null) { WashedAway += load.volume; continue; }
                Settled += load.volume; LaidSum += at * load.volume; LaidVol += load.volume;
                ds.Deposit(at, load, C * 0.7f);
            }
            foreach (var k in laid) laying.Remove(k);
        }

        // ------------------------------------------------------------------ culverts

        /// <summary>A run of culvert pipes: its two open ends (the middle of each end's bore), which way each faces, and its bore.</summary>
        public class CulvertRun
        {
            public Vector3 a, b, outA, outB; public float bore; public int sections;
            /// <summary>Water going through (m3/s, + from a to b), and whether each end's mouth is clear of the dirt.</summary>
            public float flow; public bool openA = true, openB = true;
        }
        /// <summary>The culverts laid about (City.Culvert keeps it), and a number that changes when they do.</summary>
        public static readonly List<CulvertRun> Culverts = new();
        public static int CulvertsVersion;
        /// <summary>(tests) false: no water goes through the pipes.</summary>
        public static bool CulvertsOn = true;

        struct Pipe { public int[] ca, cb; public float za, zb, bore, q; public int na, nb; public CulvertRun run; }
        Pipe[] pipes = new Pipe[0];
        int pipesVersion = -1; Vector2Int pipesOrigin; float pipesTick; bool pipesWereOn = true;

        /// <summary>(main thread, the step done) which squares each culvert's ends open onto in the window as it is now.</summary>
        void SetPipes(bool now = false)
        {
            for (int k = 0; k < pipes.Length; k++)
                if (pipes[k].run != null) { pipes[k].run.flow = pipes[k].q; pipes[k].run.openA = pipes[k].na > 0; pipes[k].run.openB = pipes[k].nb > 0; }
            pipesTick -= Time.deltaTime;
            if (!now && pipesVersion == CulvertsVersion && pipesOrigin == origin && pipesTick > 0f && pipesWereOn == CulvertsOn) return;
            pipesTick = 1f; pipesWereOn = CulvertsOn;
            var list = new List<Pipe>();
            if (placed && CulvertsOn)
                foreach (var r in Culverts)
                {
                    var ca = Mouth(r.a + r.outA * 0.75f); var cb = Mouth(r.b + r.outB * 0.75f);
                    if (ca == null || cb == null) continue;
                    float q = 0f;
                    foreach (var o in pipes) if (o.run == r) q = o.q;
                    list.Add(new Pipe { ca = ca, cb = cb, za = r.a.y - r.bore * 0.5f, zb = r.b.y - r.bore * 0.5f, bore = r.bore, q = q, run = r, na = 1, nb = 1 });
                }
            pipes = list.ToArray();
            // (Dec 2 2026) a culvert no longer worked out here (out of the water that's run, or the pipes stopped) has nothing going
            // through it: the last flow left on it read as water still running (and was drawn in the pipe)
            foreach (var r in Culverts) { bool on = false; foreach (var o in pipes) if (o.run == r) on = true; if (!on) r.flow = 0f; }
            pipesVersion = CulvertsVersion; pipesOrigin = origin;
        }

        /// <summary>The nine squares round a point just outside a pipe's end (null if they're not all in the window and read in).</summary>
        int[] Mouth(Vector3 p)
        {
            int cx = Mathf.FloorToInt((p.x - origin.x * ChunkM) / C), cz = Mathf.FloorToInt((p.z - origin.y * ChunkM) / C);
            if (cx < 2 || cz < 2 || cx > N - 3 || cz > N - 3 || !ReadyAt(cx, cz)) return null;
            var c = new int[9]; int n = 0;
            for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++) c[n++] = I(cx + dx, cz + dz);
            return c;
        }

        /// <summary>One end of a pipe: the water's top there (the invert if it's dry), how much water stands above the invert on the squares
        /// that are clear of the dirt (m3), and how many are clear (none: that end's buried).</summary>
        void PipeEnd(int[] cells, float invert, float bore, out float top, out float avail, out int open)
        {
            top = invert; avail = 0f; open = 0; float sum = 0f; int wetN = 0;
            for (int k = 0; k < cells.Length; k++)
            {
                int c = cells[k];
                if (g[c] >= invert + bore) continue; // (dirt over the top of the pipe there: no way in)
                open++;
                if (h[c] <= Wet) continue;
                float e = g[c] + h[c];
                if (e <= invert) continue;
                sum += e; wetN++;
                avail += Mathf.Min(h[c], e - invert) * C * C;
            }
            if (wetN > 0) top = sum / wetN;
        }

        /// <summary>(in the water's step) the water through each culvert this step.</summary>
        void PipeFlow(float dt)
        {
            float c2 = C * C;
            for (int k = 0; k < pipes.Length; k++)
            {
                ref var p = ref pipes[k];
                PipeEnd(p.ca, p.za, p.bore, out float ea, out float va, out int na);
                PipeEnd(p.cb, p.zb, p.bore, out float eb, out float vb, out int nb);
                p.na = na; p.nb = nb;
                float q = 0f;
                if (na > 0 && nb > 0 && Mathf.Abs(ea - eb) > 0.002f)
                {
                    bool ab = ea > eb;
                    float eS = ab ? ea : eb, eD = ab ? eb : ea, zS = ab ? p.za : p.zb, zD = ab ? p.zb : p.za, avail = ab ? va : vb;
                    int nS = ab ? na : nb, nD = ab ? nb : na;
                    float yin = eS - zS, head = eS - Mathf.Max(eD, zD);
                    if (yin > 0.01f && head > 0.002f && avail > 1e-5f)
                    {
                        float area = Mathf.PI * 0.25f * p.bore * p.bore * Mathf.Clamp01(yin / p.bore) * Mathf.Min(1f, nS / 3f) * Mathf.Min(1f, nD / 3f);
                        float vol = 0.6f * area * Mathf.Sqrt(2f * G * head) * dt;
                        vol = Mathf.Min(vol, 0.4f * avail);
                        if (eD > zD) vol = Mathf.Min(vol, 0.4f * (eS - eD) * Mathf.Min(nS, nD) * c2); // (both ends under water: no more than evens them out)
                        if (vol > 0f)
                        {
                            var src = ab ? p.ca : p.cb; var dst = ab ? p.cb : p.ca;
                            float share = vol / avail, top = zD + p.bore;
                            for (int n = 0; n < src.Length; n++)
                            {
                                int c = src[n];
                                if (g[c] >= zS + p.bore || h[c] <= Wet) continue;
                                float e = g[c] + h[c];
                                if (e > zS) h[c] -= Mathf.Min(h[c], e - zS) * share;
                            }
                            float each = vol / (nD * c2);
                            for (int n = 0; n < dst.Length; n++) { int c = dst[n]; if (g[c] < top) h[c] += each; }
                            q = (ab ? vol : -vol) / dt;
                            Activate(src[4] % S - 1, src[4] / S - 1); Activate(dst[4] % S - 1, dst[4] / S - 1);
                        }
                    }
                }
                p.q = Mathf.Lerp(p.q, q, 0.05f);
            }
        }

        /// <summary>(tests) the water going through the culverts in the window now (m3/s, summed, whichever way), and how many are in it.</summary>
        public static float CulvertFlow { get { float s = 0f; var w = Instance; if (w != null) { w.Join(); foreach (var p in w.pipes) s += Mathf.Abs(p.q); } return s; } }
        public static int CulvertsRunning { get { var w = Instance; if (w == null) return 0; w.Join(); return w.pipes.Length; } }
    }
}
