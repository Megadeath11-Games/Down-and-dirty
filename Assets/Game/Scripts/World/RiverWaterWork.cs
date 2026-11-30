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
        void Wear(int i, float d, float dt)
        {
            float qx = 0.5f * (fx[i - 1] + fx[i]), qz = 0.5f * (fz[i - S] + fz[i]);
            float v = Mathf.Sqrt(qx * qx + qz * qz) / (d * C);
            if (v <= ErodeSpeed) return;
            float was = wear[i];
            wear[i] = was + erod[i] * ErodeRate * Mathf.Min(v - ErodeSpeed, 3f) * dt;
            if (was < WearStep && wear[i] >= WearStep) washList.Add(i);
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
        void Erode()
        {
            if (washList.Count == 0) return;
            bool off = !Erosion || !placed || (KnockTree.NetFollower != null && KnockTree.NetFollower()); // (a friend's game: the host's water washes)
            int done = 0;
            for (; done < washList.Count && done < 600; done++)
            {
                int i = washList[done];
                float t = wear[i]; wear[i] = 0f;
                if (off || t <= 0f) continue;
                int x = i % S - 1, z = i / S - 1;
                if (x < 0 || z < 0 || x >= N || z >= N) continue;
                var p = new Vector3(CellX(x), 0f, CellZ(z));
                var site = SiteAt(p);
                if (site == null) continue;
                var load = site.Wash(p, C * 0.5f, Mathf.Min(t, 0.08f));
                if (load.IsEmpty) continue;
                Washed += load.volume;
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
