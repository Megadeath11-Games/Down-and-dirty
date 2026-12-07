using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using FPSBase.Vehicles;
using UnityEngine;
using UnityEngine.Rendering;

namespace FPSBase.Grains
{
    /// <summary>
    /// (Nov 28 2026, "i want every clod accurate if he sees it in his bucket i see it in his bucket") The grain dirt in multiplayer. Each game
    /// runs the grains of its own machines (the bucket it digs with, the truck box it fills) and sends them to its friends: every grain,
    /// by its slot (which also fixes how its clod looks), its soil, and where it is: in a bucket or a truck box, where in it (so it rides
    /// with the steel as the friend's game draws the machine); anywhere else, where it is and how fast it's going. Only what's changed
    /// is sent, over the reliable channel, so a friend's copy is the same as ours: a grain lying still is sent once, one in a held load
    /// only when it shifts in the bucket, and one in flight only when it's no longer where its speed and gravity put it. The friend's
    /// game draws them as its own, moved on between messages the same way. Where they come to rest they turn into ground on our game,
    /// and that's sent as ground.
    /// </summary>
    public static class GrainNet
    {
        public const int MaxPerMessage = 6000;
        /// <summary>How far (mm) a grain in a bucket or box shifts in it before it's sent again: a big bucket's load shuffling
        /// by millimetres as it's dug was most of what went (a 70 t's ~290 KB a second), and a centimetre is too little to see.</summary>
        public static int InBucketMM = 10;
        static readonly Vector3 G = new Vector3(0f, -9.81f, 0f);

        /// <summary>Where a grain in flight is `dt` after it was at `p` going at `v` (the same on both games): not below the ground.</summary>
        public static Vector3 Predict(Vector3 p, Vector3 v, float dt)
        {
            dt = Mathf.Clamp(dt, 0f, 1.5f); // (long enough to land: a falling grain stopped in the air when a message was late)
            Vector3 q = p + v * dt + 0.5f * dt * dt * G;
            if (q.y < p.y)
            {
                var s = Mining.DigSite.At(q);
                if (s != null && s.Contains(q)) { float gy = s.SurfaceY(q) + GrainSim.GrainR * 0.6f; if (q.y < gy) q.y = Mathf.Min(p.y, gy); }
            }
            return q;
        }

        // ------------------------------------------------------------------ sending

        struct Sent { public int frame; public short x, y, z; public Vector3 p, v; public bool awake; public float t; public byte soil; }
        static readonly Dictionary<int, Sent> sent = new();
        static int lastReads = -1; static bool resetNext = true, hadSim;
        static readonly List<(GrainTool t, Vector3 p, Quaternion q)> copyTools = new();
        static readonly Dictionary<Transform, string> paths = new();
        /// <summary>(tests) grains sent and taken in, all told.</summary>
        public static long SentGrains, ReadGrains, SentGone, ReadGone, WriteCalls, WriteStale;
        public static int SentCount => sent.Count;
        /// <summary>(tests) our grains a friend has riding in machine `netId` (what GhostsIn counts on their game).</summary>
        public static int SentIn(int netId) { int n = 0; foreach (var s in sent.Values) if (s.frame == netId) n++; return n; }

        /// <summary>A friend joined (or our copies were lost): everything again from scratch.</summary>
        public static void ResendAll() { resetNext = true; }

        class FrameOut { public int netId; public string path; public Vector3 fp; public Quaternion fr, inv; public Vector3 p; public GrainTool t; }
        static readonly List<FrameOut> framesOut = new();

        /// <summary>
        /// (Dec 3 2026, "my friend sees my bucket is still full of clods when i dumped it") Which part of the machine a load rides
        /// on, by the names down from the machine to it ("Boom/Stick/Bucket Pivot", "#k" for the k-th of the same name), not by its
        /// place in the list of all its parts: on a friend's game that list is different (the driver sitting in the cab is put in
        /// the machine there, and parts are added as it's played), so the load was drawn on some other part (a heap by the cab) and
        /// stayed there after the bucket was emptied.
        /// </summary>
        static string PathOf(VehicleBase v, Transform t)
        {
            if (paths.TryGetValue(t, out var s) && s != null) return s;
            var sb = new System.Text.StringBuilder();
            var root = v.transform;
            for (var c = t; c != root; c = c.parent)
            {
                if (c == null) return null; // (not in this machine)
                int k = 0; var par = c.parent;
                if (par != null) for (int j = 0; j < par.childCount; j++) { var o = par.GetChild(j); if (o == c) break; if (o.name == c.name) k++; }
                string seg = k > 0 ? c.name + "#" + k : c.name;
                sb.Insert(0, sb.Length > 0 ? seg + "/" : seg);
            }
            s = sb.ToString();
            if (paths.Count > 256) paths.Clear();
            paths[t] = s;
            return s;
        }

        /// <summary>A friend's machine's part by those names (null: it hasn't got it).</summary>
        static Transform Resolve(Transform root, string path)
        {
            if (string.IsNullOrEmpty(path)) return root;
            var t = root;
            foreach (var seg in path.Split('/'))
            {
                string name = seg; int k = 0, h = seg.LastIndexOf('#');
                if (h > 0 && int.TryParse(seg.Substring(h + 1), out int kk)) { name = seg.Substring(0, h); k = kk; }
                Transform next = null;
                for (int j = 0; j < t.childCount; j++) { var o = t.GetChild(j); if (o.name != name) continue; if (k-- == 0) { next = o; break; } }
                if (next == null) return null;
                t = next;
            }
            return t;
        }

        /// <summary>Our grains as they've changed since last time: false when there's nothing new to send.</summary>
        public static bool Write(BinaryWriter w)
        {
            var sim = GrainSim.I;
            bool live = sim != null && sim.isActiveAndEnabled;
            if (!live)
            {
                // (our grains are gone: theirs of ours too)
                if (!hadSim && !resetNext) return false;
                hadSim = false; resetNext = false; sent.Clear(); lastReads = -1;
                w.Write(true); w.Write(0f); w.Write(0f); w.Write(0f); w.Write(0f); w.Write((ushort)0);
                WritePacked(w, new MemoryStream());
                w.Write(0); // (how many of ours they should have now: none)
                return true;
            }
            int n = sim.NetCopy(out var pos, out var vel, out var st, out float ct, out int reads);
            WriteCalls++;
            if (reads == lastReads && !resetNext)
            {
                WriteStale++;
                // (no new copy: the grains have all gone into the ground and the copying stopped. Those that went still
                // have to go from the friends' games, or they hang there where they were last: Nov 28 2026, "lots of
                // clods arent going back to being earth")
                if (sent.Count == 0) return false;
                List<int> gone = null;
                foreach (var k in sent.Keys) if (!sim.SlotAlive(k)) (gone ??= new List<int>()).Add(k);
                if (gone == null) return false;
                foreach (var k in gone) sent.Remove(k);
                SentGone += gone.Count;
                w.Write(false); w.Write(0f); w.Write(0f); w.Write(0f); w.Write(0f); w.Write((ushort)0);
                var rr = new MemoryStream(); var rrw = new BinaryWriter(rr);
                rrw.Write(0); rrw.Write(gone.Count); foreach (int k in gone) WriteSlot(rrw, k); rrw.Flush();
                WritePacked(w, rr);
                w.Write(sent.Count);
                return true;
            }
            lastReads = reads; hadSim = true;
            bool reset = resetNext; resetNext = false;
            if (reset) sent.Clear();
            Vector3 o = sim.Origin;
            // the containers: whose, and which part of it the load rides on
            framesOut.Clear();
            sim.NetCopyTools(copyTools);
            foreach (var (t, p, q) in copyTools)
            {
                if (!t.hasOwner || !(t.owner is VehicleBase v) || v == null || v.NetId == 0 || v.NetRemote || t.follow == null) continue;
                string path = PathOf(v, t.follow);
                if (path == null) continue;
                framesOut.Add(new FrameOut { netId = v.NetId, path = path, fp = t.followPos, fr = t.followRot, inv = Quaternion.Inverse(q), p = p, t = t });
            }
            w.Write(reset); w.Write(o.x); w.Write(o.y); w.Write(o.z); w.Write(ct);
            w.Write((ushort)framesOut.Count);
            foreach (var f in framesOut) { w.Write(f.netId); w.Write(f.path); W3(w, f.fp); WQ(w, f.fr); }
            var raw = new MemoryStream();
            var rw = new BinaryWriter(raw);
            long countAt = 0; int entries = 0;
            rw.Write(0); // (the count, filled in below)
            var removed = new List<int>();
            bool full = false;
            for (int i = 0; i < n; i++)
            {
                bool alive = (st[i] & 1u) != 0u && sim.SlotAlive(i);
                if (!alive) { if (sent.Remove(i)) removed.Add(i); continue; }
                if (full) continue;
                byte soil = (byte)((st[i] >> 3) & 3u);
                bool awake = (st[i] & 2u) == 0u;
                Vector3 wp = pos[i];
                int fi = -1; Vector3 l = Vector3.zero;
                for (int k = 0; k < framesOut.Count; k++)
                {
                    var tl = framesOut[k].t;
                    Vector3 lc = framesOut[k].inv * (wp - framesOut[k].p);
                    if (lc.x < tl.capMin.x - 0.1f || lc.x > tl.capMax.x + 0.1f || lc.z < tl.capMin.z - 0.1f || lc.z > tl.capMax.z + 0.1f || lc.y < tl.capMin.y - tl.heapAbove - 0.1f || lc.y > tl.capMax.y + 0.1f) continue;
                    fi = k; l = lc; break;
                }
                sent.TryGetValue(i, out var s0); bool had = sent.ContainsKey(i);
                Sent s;
                if (fi >= 0)
                {
                    short lx = Q(l.x * 1000f), ly = Q(l.y * 1000f), lz = Q(l.z * 1000f);
                    if (had && s0.frame == framesOut[fi].netId && s0.soil == soil && Mathf.Abs(s0.x - lx) <= InBucketMM && Mathf.Abs(s0.y - ly) <= InBucketMM && Mathf.Abs(s0.z - lz) <= InBucketMM) continue;
                    s = new Sent { frame = framesOut[fi].netId, x = lx, y = ly, z = lz, soil = soil };
                    WriteSlot(rw, i); rw.Write((byte)(soil | 8)); rw.Write((byte)fi); rw.Write(lx); rw.Write(ly); rw.Write(lz);
                }
                else
                {
                    Vector3 v = awake ? (Vector3)vel[i] : Vector3.zero;
                    if (had && s0.frame == 0 && s0.soil == soil)
                    {
                        Vector3 pr = s0.awake ? Predict(s0.p, s0.v, ct - s0.t) : s0.p;
                        if ((pr - wp).sqrMagnitude < 0.03f * 0.03f && (awake == s0.awake || (!awake && (s0.p - wp).sqrMagnitude < 0.01f * 0.01f))) continue;
                    }
                    Vector3 rp = wp - o;
                    short x = Q(rp.x * 100f), y = Q(rp.y * 100f), z = Q(rp.z * 100f);
                    // (what the friend gets, rounded: the next prediction starts from that)
                    Vector3 qp = o + new Vector3(x, y, z) / 100f;
                    s = new Sent { frame = 0, p = qp, awake = awake, t = ct, soil = soil };
                    WriteSlot(rw, i); rw.Write((byte)(soil | (awake ? 4 : 0))); rw.Write(x); rw.Write(y); rw.Write(z);
                    if (awake)
                    {
                        short vx = Q(v.x * 100f), vy = Q(v.y * 100f), vz = Q(v.z * 100f);
                        rw.Write(vx); rw.Write(vy); rw.Write(vz);
                        s.v = new Vector3(vx, vy, vz) / 100f;
                    }
                }
                sent[i] = s; entries++;
                if (entries >= MaxPerMessage) full = true; // (the rest next time)
            }
            // and the slots past the copy (it got shorter)
            if (sent.Count > 0)
            {
                List<int> past = null;
                foreach (var k in sent.Keys) if (k >= n) (past ??= new List<int>()).Add(k);
                if (past != null) foreach (var k in past) { sent.Remove(k); removed.Add(k); }
            }
            rw.Write(removed.Count); SentGone += removed.Count;
            foreach (int k in removed) WriteSlot(rw, k);
            rw.Flush();
            long end = raw.Position; raw.Position = countAt; rw.Write(entries); rw.Flush(); raw.Position = end;
            SentGrains += entries;
            WritePacked(w, raw);
            // (Dec 6 2026, "peoples buckets are full") how many of our grains a friend should have now: one that missed some (still
            // joining, a broken link) has a bucket that never empties, and asks for them all again
            w.Write(sent.Count);
            return true;
        }

        static void WritePacked(BinaryWriter w, MemoryStream raw)
        {
            var packed = new MemoryStream();
            using (var z = new DeflateStream(packed, System.IO.Compression.CompressionLevel.Fastest, true)) z.Write(raw.GetBuffer(), 0, (int)raw.Length);
            w.Write((int)packed.Length); w.Write(packed.GetBuffer(), 0, (int)packed.Length);
        }

        static short Q(float v) => (short)Mathf.Clamp(Mathf.RoundToInt(v), -32767, 32767);
        static void WriteSlot(BinaryWriter w, int i) { w.Write((byte)(i & 255)); w.Write((byte)((i >> 8) & 255)); w.Write((byte)((i >> 16) & 255)); }
        static int ReadSlot(BinaryReader r) => r.ReadByte() | (r.ReadByte() << 8) | (r.ReadByte() << 16);
        static void W3(BinaryWriter w, Vector3 v) { w.Write(v.x); w.Write(v.y); w.Write(v.z); }
        static void WQ(BinaryWriter w, Quaternion q) { w.Write(q.x); w.Write(q.y); w.Write(q.z); w.Write(q.w); }
        static Vector3 R3(BinaryReader r) => new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
        static Quaternion RQ(BinaryReader r) => new Quaternion(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());

        // ------------------------------------------------------------------ a friend's grains

        class Frame { public int netId; public string path; public Vector3 fp; public Quaternion fr = Quaternion.identity; public Transform follow; public float lookAt = -9f; }
        class Ghost { public byte soil; public bool awake; public Frame f; public Vector3 l, p, v; public float t; public Matrix4x4 look; }
        class Sender { public readonly Dictionary<int, Ghost> g = new(); public readonly Dictionary<(int, string), Frame> frames = new(); }
        static readonly Dictionary<ulong, Sender> senders = new();
        static readonly Dictionary<int, float> streamedAt = new();

        /// <summary>A friend's machine whose bucket or box holds grains they send (draw those, not a heap of its own).</summary>
        public static bool Streamed(int netId) => netId != 0 && ((streamedAt.TryGetValue(netId, out float t) && Time.time - t < 2f) || HasGhosts(netId));

        // (Dec 6 2026, "peoples buckets are full") on a full link a friend's grains wait their turn behind the ground, for more than the two
        // seconds above: their bucket then drew a full heap of its own on top of their grains still riding in it. A bucket with a
        // friend's grains in it is theirs to show, however long since the last word.
        static int ghostFrame = -1;
        static readonly HashSet<int> ghostIds = new();
        static bool HasGhosts(int netId)
        {
            if (ghostFrame != Time.frameCount)
            {
                ghostFrame = Time.frameCount; ghostIds.Clear();
                foreach (var s in senders.Values) foreach (var g in s.g.Values) if (g.f != null) ghostIds.Add(g.f.netId);
            }
            return ghostIds.Contains(netId);
        }

        /// <summary>(tests) a friend's grains we have, and those riding in a machine of theirs.</summary>
        public static int GhostCount { get { int n = 0; foreach (var s in senders.Values) n += s.g.Count; return n; } }
        public static int GhostsIn(int netId) { int n = 0; foreach (var s in senders.Values) foreach (var g in s.g.Values) if (g.f != null && g.f.netId == netId) n++; return n; }
        /// <summary>(tests) where a friend's grain in slot `slot` is drawn now (false: we don't have it).</summary>
        public static bool GhostAt(int slot, out Vector3 p) { p = default; foreach (var s in senders.Values) if (s.g.TryGetValue(slot, out var g)) return Place(g, out p); return false; }
        /// <summary>(tests) every friend's grain's slot and where it's drawn now.</summary>
        public static void Ghosts(List<(int slot, Vector3 p, bool carried)> into)
        {
            into.Clear();
            foreach (var s in senders.Values) foreach (var kv in s.g) if (Place(kv.Value, out var p)) into.Add((kv.Key, p, kv.Value.f != null));
        }

        /// <summary>Takes a friend's grains in; false when what we have of theirs isn't what they say we should (ask for it all again).</summary>
        public static bool Read(BinaryReader r, ulong from)
        {
            bool reset = r.ReadBoolean();
            Vector3 o = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            r.ReadSingle();
            int nf = r.ReadUInt16();
            if (!senders.TryGetValue(from, out var sd)) senders[from] = sd = new Sender();
            if (reset) sd.g.Clear();
            var fl = new Frame[nf];
            for (int k = 0; k < nf; k++)
            {
                int id = r.ReadInt32(); string path = r.ReadString(); Vector3 fp = R3(r); Quaternion fr = RQ(r);
                // (by machine and part: a machine with two things holding dirt had them both drawn on the one)
                if (!sd.frames.TryGetValue((id, path), out var f)) sd.frames[(id, path)] = f = new Frame { netId = id, path = path };
                f.fp = fp; f.fr = fr;
                fl[k] = f;
                streamedAt[id] = Time.time;
            }
            int len = r.ReadInt32();
            var packed = new MemoryStream(r.ReadBytes(len));
            int expect = r.BaseStream.Length - r.BaseStream.Position >= 4 ? r.ReadInt32() : -1;
            var raw = new MemoryStream();
            using (var z = new DeflateStream(packed, CompressionMode.Decompress)) z.CopyTo(raw);
            raw.Position = 0;
            var br = new BinaryReader(raw);
            if (raw.Length < 4) return expect < 0 || sd.g.Count == expect;
            int n = br.ReadInt32();
            float now = Time.time;
            for (int e = 0; e < n; e++)
            {
                int slot = ReadSlot(br);
                byte b = br.ReadByte();
                if (!sd.g.TryGetValue(slot, out var g)) { sd.g[slot] = g = new Ghost { look = GrainSim.LookOf(slot) }; }
                g.soil = (byte)(b & 3);
                if ((b & 8) != 0)
                {
                    int fi = br.ReadByte();
                    g.l = new Vector3(br.ReadInt16(), br.ReadInt16(), br.ReadInt16()) / 1000f;
                    g.f = fi < fl.Length ? fl[fi] : null; g.awake = false;
                }
                else
                {
                    g.f = null;
                    g.p = o + new Vector3(br.ReadInt16(), br.ReadInt16(), br.ReadInt16()) / 100f;
                    g.awake = (b & 4) != 0;
                    g.v = g.awake ? new Vector3(br.ReadInt16(), br.ReadInt16(), br.ReadInt16()) / 100f : Vector3.zero;
                    g.t = now;
                }
            }
            int nr = br.ReadInt32();
            for (int e = 0; e < nr; e++) sd.g.Remove(ReadSlot(br));
            ReadGone += nr;
            ReadGrains += n;
            EnsureDrawer();
            if (expect >= 0 && sd.g.Count != expect) { OutOfStep++; return false; }
            return true;
        }
        /// <summary>(tests) times a friend's grains here weren't what they'd sent.</summary>
        public static long OutOfStep;

        /// <summary>A friend left (or a new world): their grains go.</summary>
        public static void Forget(ulong from) { senders.Remove(from); }
        public static void ForgetAll() { senders.Clear(); streamedAt.Clear(); ResendAll(); }

        static bool Place(Ghost g, out Vector3 p)
        {
            if (g.f != null)
            {
                var f = g.f;
                if (f.follow == null && Time.time - f.lookAt > 1f)
                {
                    f.lookAt = Time.time;
                    foreach (var v in VehicleBase.All)
                        if (v != null && v.NetId == f.netId)
                        {
                            f.follow = Resolve(v.transform, f.path);
                            break;
                        }
                }
                if (f.follow == null) { p = default; return false; }
                p = f.follow.TransformPoint(f.fp) + f.follow.rotation * f.fr * g.l;
                return true;
            }
            p = g.awake ? Predict(g.p, g.v, Time.time - g.t) : g.p;
            return true;
        }

        // ------------------------------------------------------------------ drawing them

        static Material[] mats;
        static readonly List<Matrix4x4>[] lists = { new(), new(), new(), new() };
        static readonly Matrix4x4[] batch = new Matrix4x4[1023];
        static GameObject drawer;

        static void EnsureDrawer()
        {
            if (drawer != null) return;
            drawer = new GameObject("Friends' grains");
            Object.DontDestroyOnLoad(drawer);
            drawer.AddComponent<GrainNetDraw>();
        }

        internal static void Draw()
        {
            if (senders.Count == 0) return;
            if (mats == null)
            {
                mats = new Material[4];
                int[] clodCat = { 0, 2, 1, 3 }; // (as GrainSim: topsoil, clay, sand, gravel -> the clods' dirt, clay, sand, gravel)
                for (int i = 0; i < 4; i++) { var cm = Mining.DirtGrains.ClodMaterial(clodCat[i]); if (cm != null) mats[i] = new Material(cm) { enableInstancing = true }; }
            }
            var mesh = Mining.DirtGrains.ClodMesh;
            if (mesh == null) return;
            foreach (var l in lists) l.Clear();
            Vector3 lo = new Vector3(1e9f, 1e9f, 1e9f), hi = -lo;
            float drop = GrainSim.DrawDropM;
            foreach (var s in senders.Values)
                foreach (var g in s.g.Values)
                {
                    if (!Place(g, out var p)) continue;
                    var m = g.look; m.m03 = p.x; m.m13 = p.y + drop; m.m23 = p.z;
                    lists[g.soil & 3].Add(m);
                    lo = Vector3.Min(lo, p); hi = Vector3.Max(hi, p);
                }
            var bb = new Bounds(); bb.SetMinMax(lo - Vector3.one, hi + Vector3.one);
            for (int k = 0; k < 4; k++)
            {
                var l = lists[k];
                if (l.Count == 0 || mats[k] == null) continue;
                var rp = new RenderParams(mats[k]) { shadowCastingMode = ShadowCastingMode.On, receiveShadows = true, worldBounds = bb };
                for (int s = 0; s < l.Count; s += batch.Length)
                {
                    int c = Mathf.Min(batch.Length, l.Count - s);
                    l.CopyTo(s, batch, 0, c);
                    Graphics.RenderMeshInstanced(rp, mesh, 0, batch, c);
                }
            }
        }
    }

    /// <summary>Draws the friends' grains every frame.</summary>
    public class GrainNetDraw : MonoBehaviour
    {
        void LateUpdate() => GrainNet.Draw();
    }
}
