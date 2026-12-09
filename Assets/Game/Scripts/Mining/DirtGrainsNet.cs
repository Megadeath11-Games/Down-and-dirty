using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using UnityEngine;

namespace FPSBase.Mining
{
    /// <summary>
    /// (Nov 28 2026, "i want every clod accurate") The clods in multiplayer: each game sends the clods its own digging, pushing, pouring and
    /// caving walls make (each by its number, size, kind of dirt, where it is, how fast it's going, how it's turned and spinning), and its
    /// friends draw them just so, moved on between messages by their speed and gravity as they were here. Only what's changed is sent: a
    /// clod lying still once, one in flight only when it's no longer where its speed put it (a bounce, a blade shoving it). The friends no
    /// longer make up clods of their own for what our machines do (a heap rolling off a blade, a bucket pouring out), and where ours come
    /// to rest the dirt comes to them as ground.
    /// </summary>
    public partial class DirtGrains
    {
        /// <summary>In a game with friends: our clods go to them and theirs are drawn here (none made up here for their machines).</summary>
        public static bool NetStreaming => FPSBase.Net.NetSession.InSession;
        uint nextId = 1;
        static readonly Vector3 Gv = new Vector3(0f, -9.81f, 0f);

        struct NSent { public Vector3 p, v; public float t, r; public byte cat; public bool still; }
        static readonly Dictionary<uint, NSent> nsent = new();
        static readonly HashSet<uint> nseen = new();
        static bool nreset = true;
        /// <summary>(tests) clods sent and taken in.</summary>
        public static long NetSentClods, NetReadClods;

        public static void NetResendAll() { nreset = true; }
        static readonly MemoryStream netRaw = new(), netPacked = new();
        static readonly BinaryWriter netRawW = new(netRaw);
        static readonly List<uint> netGone = new();

        static Vector3 PredictClod(Vector3 p, Vector3 v, float dt)
        {
            dt = Mathf.Clamp(dt, 0f, 1.5f); // (long enough to land: a falling clod stopped in the air when a message was late)
            Vector3 q = p + v * dt + 0.5f * dt * dt * Gv;
            if (q.y < p.y)
            {
                var s = DigSite.At(q);
                if (s != null && s.Contains(q)) { float gy = s.SurfaceY(q); if (q.y < gy) q.y = Mathf.Min(p.y, gy); }
            }
            return q;
        }

        static short Q(float v) => (short)Mathf.Clamp(Mathf.RoundToInt(v), -32767, 32767);
        static sbyte QS(float v) => (sbyte)Mathf.Clamp(Mathf.RoundToInt(v * 127f), -127, 127);

        /// <summary>Our clods as they've changed since last time (false: nothing new).</summary>
        public static bool NetWrite(BinaryWriter w)
        {
            var me = inst;
            bool reset = nreset; nreset = false;
            if (reset) nsent.Clear();
            int n = me != null ? me.count : 0;
            if (n == 0 && nsent.Count == 0 && !reset) return false;
            Vector3 o = Vector3.zero;
            var cam = Camera.main; if (cam != null) o = cam.transform.position;
            if (n > 0) o = me.g[0].p;
            o = new Vector3(Mathf.Round(o.x), Mathf.Round(o.y), Mathf.Round(o.z));
            float now = Time.time;
            // (Dec 9 2026, frame time) the same buffers each time, emptied (new ones 15 times a second, grown to a few hundred kB with a heap
            // of clods moving, were all garbage for the memory clean-up to stop the game for); the bytes sent are the same
            var raw = netRaw; raw.SetLength(0); raw.Position = 0; var rw = netRawW;
            rw.Write(0);
            int entries = 0;
            nseen.Clear();
            for (int i = 0; i < n; i++)
            {
                ref Grain q = ref me.g[i];
                if (q.visual) continue; // (only for show: made up here, as theirs are on their game)
                if (q.id == 0) q.id = me.nextId++;
                nseen.Add(q.id);
                bool still = q.v.sqrMagnitude < 1e-4f;
                if (nsent.TryGetValue(q.id, out var s0) && s0.cat == q.cat && Mathf.Abs(s0.r - q.r) < 0.006f)
                {
                    Vector3 pr = s0.still ? s0.p : PredictClod(s0.p, s0.v, now - s0.t);
                    if ((pr - q.p).sqrMagnitude < 0.03f * 0.03f && still == s0.still) continue;
                }
                if (entries >= 4000) continue;
                Vector3 rp = q.p - o;
                short x = Q(rp.x * 100f), y = Q(rp.y * 100f), z = Q(rp.z * 100f);
                short vx = Q(q.v.x * 100f), vy = Q(q.v.y * 100f), vz = Q(q.v.z * 100f);
                rw.Write(q.id); rw.Write(q.cat); rw.Write((ushort)Mathf.Clamp(Mathf.RoundToInt(q.r * 2000f), 1, 65535));
                rw.Write(x); rw.Write(y); rw.Write(z);
                rw.Write((byte)(still ? 1 : 0));
                if (!still) { rw.Write(vx); rw.Write(vy); rw.Write(vz); }
                var rq = q.rot; if (rq.w < 0f) { rq.x = -rq.x; rq.y = -rq.y; rq.z = -rq.z; rq.w = -rq.w; }
                rw.Write(QS(rq.x)); rw.Write(QS(rq.y)); rw.Write(QS(rq.z)); rw.Write(QS(rq.w));
                rw.Write(QS(q.spinAxis.x)); rw.Write(QS(q.spinAxis.y)); rw.Write(QS(q.spinAxis.z));
                rw.Write((ushort)Mathf.Clamp(Mathf.RoundToInt(still ? 0f : q.spin), 0, 65535));
                nsent[q.id] = new NSent { p = o + new Vector3(x, y, z) / 100f, v = still ? Vector3.zero : new Vector3(vx, vy, vz) / 100f, t = now, r = q.r, cat = q.cat, still = still };
                entries++;
            }
            var gone = netGone; gone.Clear();
            foreach (var k in nsent.Keys) if (!nseen.Contains(k)) gone.Add(k);
            foreach (var k in gone) nsent.Remove(k);
            if (entries == 0 && gone.Count == 0 && !reset) return false;
            rw.Write(gone.Count); foreach (var k in gone) rw.Write(k);
            rw.Flush();
            long end = raw.Position; raw.Position = 0; rw.Write(entries); rw.Flush(); raw.Position = end;
            NetSentClods += entries;
            w.Write(reset); w.Write(o.x); w.Write(o.y); w.Write(o.z);
            var packed = netPacked; packed.SetLength(0); packed.Position = 0;
            using (var zs = new DeflateStream(packed, System.IO.Compression.CompressionLevel.Fastest, true)) zs.Write(raw.GetBuffer(), 0, (int)raw.Length);
            w.Write((int)packed.Length); w.Write(packed.GetBuffer(), 0, (int)packed.Length);
            w.Write(nsent.Count); // (Dec 6 2026: how many of ours a friend should have now; one that missed some asks for them all again)
            return true;
        }

        // ------------------------------------------------------------------ a friend's clods

        class NGhost { public byte cat; public float r, spin; public Vector3 p, v, axis; public Quaternion rot; public float t; public bool still; }
        static readonly Dictionary<ulong, Dictionary<uint, NGhost>> nfriends = new();

        /// <summary>(tests) a friend's clods we have.</summary>
        public static int NetGhostCount { get { int n = 0; foreach (var d in nfriends.Values) n += d.Count; return n; } }
        /// <summary>(tests) our own clods for friends, and where each friend's is drawn now.</summary>
        public static int NetOwnCount { get { if (inst == null) return 0; int n = 0; for (int i = 0; i < inst.count; i++) if (!inst.g[i].visual) n++; return n; } }
        public static void NetOwn(List<(uint id, Vector3 p)> into) { into.Clear(); if (inst == null) return; for (int i = 0; i < inst.count; i++) if (!inst.g[i].visual && inst.g[i].id != 0) into.Add((inst.g[i].id, inst.g[i].p)); }
        public static void NetGhosts(List<(uint id, Vector3 p)> into)
        {
            into.Clear(); float now = Time.time;
            foreach (var d in nfriends.Values) foreach (var kv in d) into.Add((kv.Key, kv.Value.still ? kv.Value.p : PredictClod(kv.Value.p, kv.Value.v, now - kv.Value.t)));
        }

        /// <summary>(tests) times a friend's clods here weren't what they'd sent.</summary>
        public static long NetOutOfStep;

        /// <summary>Takes a friend's clods in; false when what we have of theirs isn't what they say we should (ask for it all again).</summary>
        public static bool NetRead(BinaryReader r, ulong from)
        {
            bool reset = r.ReadBoolean();
            Vector3 o = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            int len = r.ReadInt32();
            var packed = new MemoryStream(r.ReadBytes(len));
            int expect = r.BaseStream.Length - r.BaseStream.Position >= 4 ? r.ReadInt32() : -1;
            var raw = new MemoryStream();
            using (var zs = new DeflateStream(packed, CompressionMode.Decompress)) zs.CopyTo(raw);
            raw.Position = 0;
            var br = new BinaryReader(raw);
            if (!nfriends.TryGetValue(from, out var d)) nfriends[from] = d = new Dictionary<uint, NGhost>();
            if (reset) d.Clear();
            int n = br.ReadInt32();
            float now = Time.time;
            for (int e = 0; e < n; e++)
            {
                uint id = br.ReadUInt32();
                bool had = d.TryGetValue(id, out var g); if (!had) d[id] = g = new NGhost();
                // (how fast it was falling, by what we last heard of it)
                float fell = had && !g.still ? -(g.v.y - 9.81f * Mathf.Clamp(now - g.t, 0f, 0.5f)) : 0f;
                g.cat = br.ReadByte(); g.r = br.ReadUInt16() / 2000f;
                g.p = o + new Vector3(br.ReadInt16(), br.ReadInt16(), br.ReadInt16()) / 100f;
                g.still = br.ReadByte() != 0;
                g.v = g.still ? Vector3.zero : new Vector3(br.ReadInt16(), br.ReadInt16(), br.ReadInt16()) / 100f;
                // (Dec 2026, "everything in the game should be the exact same in multiplayer": a friend's clod is heard landing here
                // as ours are: it was falling, and now it lies still or has bounced)
                if (fell > 3f && (g.still || g.v.y > -fell * 0.4f)) { FPSBase.World.Sfx.Thud(g.p, fell, g.r); FPSBase.World.DigDust.Land(g.p, fell, g.r, g.cat); }
                g.rot = new Quaternion(br.ReadSByte() / 127f, br.ReadSByte() / 127f, br.ReadSByte() / 127f, br.ReadSByte() / 127f);
                float m = Mathf.Sqrt(g.rot.x * g.rot.x + g.rot.y * g.rot.y + g.rot.z * g.rot.z + g.rot.w * g.rot.w);
                g.rot = m > 1e-3f ? new Quaternion(g.rot.x / m, g.rot.y / m, g.rot.z / m, g.rot.w / m) : Quaternion.identity;
                g.axis = new Vector3(br.ReadSByte(), br.ReadSByte(), br.ReadSByte()) / 127f;
                g.spin = br.ReadUInt16();
                g.t = now;
            }
            int gn = br.ReadInt32();
            for (int e = 0; e < gn; e++) d.Remove(br.ReadUInt32());
            NetReadClods += n;
            if (n > 0) _ = Instance; // (something to draw them)
            if (expect >= 0 && d.Count != expect) { NetOutOfStep++; return false; }
            return true;
        }

        public static void NetForget(ulong from) => nfriends.Remove(from);
        public static void NetForgetAll() { nfriends.Clear(); nreset = true; }

        /// <summary>The friends' clods into this frame's draw lists.</summary>
        void NetDrawGhosts()
        {
            if (nfriends.Count == 0) return;
            float now = Time.time, k = DrawSize; // (drawn as big as their dirt, as ours are)
            foreach (var d in nfriends.Values)
                foreach (var g in d.Values)
                {
                    float dt = Mathf.Clamp(now - g.t, 0f, 0.35f);
                    Vector3 p = g.still ? g.p : PredictClod(g.p, g.v, now - g.t);
                    Quaternion rot = g.still || g.axis.sqrMagnitude < 1e-4f ? g.rot : Quaternion.AngleAxis(g.spin * dt, g.axis) * g.rot;
                    Vector3 sc = new Vector3(g.r * k * 1.1f, g.r * k * 0.85f, g.r * k);
                    lists[g.cat & 3].Add(Matrix4x4.TRS(p, rot, sc));
                }
        }
    }
}
