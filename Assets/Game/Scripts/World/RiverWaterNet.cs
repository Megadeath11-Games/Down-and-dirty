using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using UnityEngine;
using UnityEngine.Rendering;

namespace FPSBase.World
{
    /// <summary>
    /// (Nov 28 2026, "sync all the water and dirt outside of the gold mine area in multiplayer") The river water in multiplayer. Each game
    /// runs the water round its own player; every second and a half it sends what it has changed from how the rivers run (a dam backing
    /// it up, a ditch filled, a bed run dry: the pieces of its window that aren't as the river runs, as they are now, and those that are
    /// back to how it runs) and how much of each river gets past its window. A friend's game keeps those pieces and draws them where
    /// its own window isn't (its own runs on the same ground, sent as ground); a river held back by a friend's dam upstream comes into
    /// its window that much less, and the river below their window is dry far off too. A friend who joins gets every changed piece.
    /// </summary>
    public partial class RiverWater
    {
        class Remote { public float[] passing = new float[0]; public int[] below = new int[0]; public float at; }
        static readonly Dictionary<ulong, Remote> remotes = new();
        static readonly Dictionary<Vector2Int, int> sentSig = new();   // what each changed piece of our window was when last sent
        static readonly Queue<Vector2Int> toBuild = new();
        // (friend's pieces drawn where our game didn't know the ground yet: drawn again once it does)
        static readonly HashSet<Vector2Int> waitGround = new();
        /// <summary>(tests) the highest a friend's water has been drawn over the ground under it, since the last ask (m).</summary>
        public static float KeptHighest;
        /// <summary>(tests) pieces sent and taken in from friends.</summary>
        public static int NetPiecesIn, NetPiecesOut;

        static int Sig(float[] d)
        {
            unchecked
            {
                int s = 17;
                for (int i = 0; i < d.Length; i += 5) s = s * 31 + Mathf.RoundToInt(d[i] * 20f); // (5 cm steps)
                return s;
            }
        }

        /// <summary>A piece of the window: its water as it is now, and whether it's changed from how the river runs there.</summary>
        bool WindowPiece(int ci, int cj, out float[] st)
        {
            int changedCells = 0;
            st = new float[ChunkCells * ChunkCells];
            for (int z = 0; z < ChunkCells; z++)
                for (int x = 0; x < ChunkCells; x++)
                {
                    int i = I(ci * ChunkCells + x, cj * ChunkCells + z);
                    st[z * ChunkCells + x] = h[i];
                    float n = Natural(CellX(ci * ChunkCells + x), CellZ(cj * ChunkCells + z), g[i]);
                    if (Mathf.Abs(h[i] - n) > 0.2f || (h[i] > 0.05f) != (n > 0.05f)) changedCells++;
                }
            return changedCells > 30;
        }

        /// <summary>For friends: how much of each river gets past our window, and the changed water (`all`: every changed piece we have, for one joining).</summary>
        public static void WriteNet(BinaryWriter w, bool all)
        {
            Settle();
            var w0 = Instance;
            int rn = passing.Length;
            w.Write(rn);
            for (int r = 0; r < rn; r++) { w.Write(passing[r]); w.Write(r < belowFrom.Length ? belowFrom[r] : int.MaxValue); }
            var list = new List<(Vector2Int key, float[] d)>();
            var gone = new List<Vector2Int>();
            var inWin = new HashSet<Vector2Int>();
            if (w0 != null && w0.placed)
                for (int cj = 0; cj < NC; cj++)
                    for (int ci = 0; ci < NC; ci++)
                    {
                        if (!w0.ready[cj * NC + ci]) continue;
                        var key = w0.origin + new Vector2Int(ci, cj);
                        inWin.Add(key);
                        if (w0.WindowPiece(ci, cj, out var st))
                        {
                            int sg = Sig(st);
                            if (all || !sentSig.TryGetValue(key, out int s0) || s0 != sg) { list.Add((key, st)); sentSig[key] = sg; }
                        }
                        else if (sentSig.Remove(key) || all) gone.Add(key);
                    }
            if (all) foreach (var p in pieces.Values) if (p.kept && p.stored != null && !inWin.Contains(p.key)) list.Add((p.key, p.stored));
            var raw = new MemoryStream();
            var rw = new BinaryWriter(raw);
            rw.Write(list.Count);
            foreach (var (key, d) in list)
            {
                rw.Write(key.x); rw.Write(key.y);
                foreach (float v in d) rw.Write((ushort)Mathf.Clamp(Mathf.RoundToInt(v * 1000f), 0, 65535));
            }
            rw.Write(gone.Count);
            foreach (var k in gone) { rw.Write(k.x); rw.Write(k.y); }
            rw.Flush();
            var packed = new MemoryStream();
            using (var z = new DeflateStream(packed, System.IO.Compression.CompressionLevel.Fastest, true)) z.Write(raw.GetBuffer(), 0, (int)raw.Length);
            w.Write((int)packed.Length); w.Write(packed.GetBuffer(), 0, (int)packed.Length);
            NetPiecesOut += list.Count;
        }

        /// <summary>A friend's water (see <see cref="WriteNet"/>).</summary>
        public static void ReadNet(BinaryReader r, ulong from)
        {
            int rn = r.ReadInt32();
            var pass = new float[rn]; var below = new int[rn];
            for (int i = 0; i < rn; i++) { pass[i] = r.ReadSingle(); below[i] = r.ReadInt32(); }
            int len = r.ReadInt32();
            var packed = new MemoryStream(r.ReadBytes(len));
            if (!WorldGen.Generated || !Enabled) return;
            Settle();
            EnsureRunning();
            if (!remotes.TryGetValue(from, out var rm)) remotes[from] = rm = new Remote();
            rm.passing = pass; rm.below = below; rm.at = Time.time;
            var raw = new MemoryStream();
            using (var z = new DeflateStream(packed, CompressionMode.Decompress)) z.CopyTo(raw);
            raw.Position = 0;
            var br = new BinaryReader(raw);
            var w0 = Instance;
            // (where our own window runs the water, ours stands: it runs on the same ground)
            bool Ours(Vector2Int k) => w0 != null && w0.placed && InWindow(k, w0.origin) && w0.ready[(k.y - w0.origin.y) * NC + (k.x - w0.origin.x)];
            int n = br.ReadInt32();
            for (int k = 0; k < n; k++)
            {
                var key = new Vector2Int(br.ReadInt32(), br.ReadInt32());
                var d = new float[ChunkCells * ChunkCells];
                for (int i = 0; i < d.Length; i++) d[i] = br.ReadUInt16() / 1000f;
                if (Ours(key)) continue;
                if (!pieces.TryGetValue(key, out var pc)) pieces[key] = pc = new Piece { key = key };
                pc.stored = d; pc.kept = true; pc.changed = 1f;
                if (!toBuild.Contains(key)) toBuild.Enqueue(key);
                NetPiecesIn++;
            }
            int gn = br.ReadInt32();
            for (int k = 0; k < gn; k++)
            {
                var key = new Vector2Int(br.ReadInt32(), br.ReadInt32());
                if (Ours(key)) continue;
                if (pieces.TryGetValue(key, out var pc) && pc.kept)
                {
                    if (pc.go != null) { Destroy(pc.mesh); Destroy(pc.go); }
                    pieces.Remove(key);
                }
            }
            if (w0 != null) w0.FarShown();
        }

        /// <summary>(tests) a piece of water as a friend's game would send it, `depth` deep all over, kept to be drawn.</summary>
        public static void TestFriendPiece(Vector2Int key, float depth)
        {
            var d = new float[ChunkCells * ChunkCells];
            for (int i = 0; i < d.Length; i++) d[i] = depth;
            if (!pieces.TryGetValue(key, out var pc)) pieces[key] = pc = new Piece { key = key };
            pc.stored = d; pc.kept = true; pc.changed = 1f;
            if (!toBuild.Contains(key)) toBuild.Enqueue(key);
        }

        /// <summary>(tests) a friend's piece as it's drawn on our game: false if it isn't; `top` the highest it's drawn.</summary>
        public static bool KeptDrawn(Vector2Int key, out float top)
        {
            top = 0f;
            if (!pieces.TryGetValue(key, out var pc) || pc.go == null || !pc.go.activeSelf || pc.mesh == null) return false;
            top = pc.mesh.bounds.max.y;
            return true;
        }

        /// <summary>A friend left: their river readings no longer count (the water they changed stays, as a save keeps it).</summary>
        public static void Forget(ulong from) => remotes.Remove(from);

        static void ClearNet() { remotes.Clear(); sentSig.Clear(); toBuild.Clear(); waitGround.Clear(); }

        /// <summary>(main thread, the steps joined) a friend's water drawn, a piece a frame; and what comes into our window less what their dam upstream holds back.</summary>
        void ApplyRemote()
        {
            if (toBuild.Count > 0)
            {
                var k = toBuild.Dequeue();
                if (pieces.TryGetValue(k, out var pc) && pc.kept && pc.stored != null && !(placed && InWindow(k, origin) && ready[(k.y - origin.y) * NC + (k.x - origin.x)]))
                {
                    if (BuildStored(pc)) waitGround.Add(k); else waitGround.Remove(k);
                    FarShown();
                }
            }
            else if (waitGround.Count > 0 && Time.frameCount % 30 == 0)
            {
                foreach (var k in waitGround) toBuild.Enqueue(k);
                waitGround.Clear();
            }
            for (int i = 0; i < inlets.Count; i++)
            {
                var inl = inlets[i];
                float f = inl.flow0 * UpstreamPassing(inl.river, inl.at);
                if (f != inl.flow) { inl.flow = f; inlets[i] = inl; }
            }
        }

        /// <summary>How much of river `r` gets past every friend's window that's upstream of point `j` on it.</summary>
        static float UpstreamPassing(int r, int j)
        {
            float s = 1f;
            foreach (var rm in remotes.Values)
            {
                if (Time.time - rm.at > 12f || r >= rm.passing.Length) continue;
                if (rm.below[r] <= j) s = Mathf.Min(s, rm.passing[r]);
            }
            return s;
        }

        /// <summary>The river below a friend's window, where hardly any of it gets past them: dry.</summary>
        static bool RemoteBlocked(int r, int first)
        {
            foreach (var rm in remotes.Values)
                if (Time.time - rm.at <= 12f && r < rm.passing.Length && rm.passing[r] < 0.3f && first >= rm.below[r]) return true;
            return false;
        }

        /// <summary>(tests) the top of the water a friend sent for the piece at a point (false: none kept there).</summary>
        public static bool KeptTopAt(Vector3 p, out float top, out float depth)
        {
            top = depth = 0f;
            var key = new Vector2Int(Mathf.FloorToInt(p.x / ChunkM), Mathf.FloorToInt(p.z / ChunkM));
            if (!pieces.TryGetValue(key, out var pc) || !pc.kept || pc.stored == null) return false;
            int x = Mathf.Clamp(Mathf.FloorToInt((p.x - key.x * ChunkM) / C), 0, ChunkCells - 1), z = Mathf.Clamp(Mathf.FloorToInt((p.z - key.y * ChunkM) / C), 0, ChunkCells - 1);
            depth = pc.stored[z * ChunkCells + x];
            top = Ground(p.x, p.z) + depth;
            return true;
        }

        /// <summary>(tests) is the far-off drawing of river `r` showing at a point (not hidden: dry below a dam, or run there)?</summary>
        public static bool AnyFarShownNear(int r, Vector3 p, float radius)
        {
            foreach (var f in far)
            {
                if (f.river != r || f.go == null) continue;
                var c = new Vector2((f.key.x + 0.5f) * ChunkM, (f.key.y + 0.5f) * ChunkM);
                if ((c - new Vector2(p.x, p.z)).sqrMagnitude > radius * radius) continue;
                if (f.go.activeSelf) return true;
            }
            return false;
        }

        static readonly List<Vector3> smv = new(); static readonly List<int> smt = new();
        static readonly int[] sIdx = new int[(ChunkCells + 1) * (ChunkCells + 1)];
        static readonly float[] sGround = new float[ChunkCells * ChunkCells];

        /// <summary>A piece kept as a friend left it (not in our window): drawn from its depths on the ground as it is here.
        /// True: some of it is on ground our game doesn't know yet (left out for now, to be drawn again).</summary>
        /// <remarks>(Dec 6 2026, "my friends still see the rivers going straight up") where our game has no ground (a piece of the map not
        /// made yet, or past its edge) the ground reads as 10 km up, and the friend's water there was drawn standing on it: a column of water
        /// into the sky. The water our own game runs had been kept off such spots (Nov 28); a friend's wasn't.</remarks>
        static bool BuildStored(Piece pc)
        {
            var d = pc.stored;
            float ox = pc.key.x * ChunkM, oz = pc.key.y * ChunkM;
            for (int z = 0; z < ChunkCells; z++)
                for (int x = 0; x < ChunkCells; x++)
                    sGround[z * ChunkCells + x] = d[z * ChunkCells + x] > 0.01f ? Ground(ox + (x + 0.5f) * C, oz + (z + 0.5f) * C) : 0f;
            bool missing = false;
            bool Wet(int i) { if (d[i] <= 0.01f) return false; if (sGround[i] > OffMap) { missing = true; return false; } return true; }
            smv.Clear(); smt.Clear();
            for (int i = 0; i < sIdx.Length; i++) sIdx[i] = -1;
            int V(int vx, int vz)
            {
                int vi = vz * (ChunkCells + 1) + vx;
                if (sIdx[vi] >= 0) return sIdx[vi];
                float sum = 0f; int n = 0;
                for (int dz = -1; dz <= 0; dz++)
                    for (int dx = -1; dx <= 0; dx++)
                    {
                        int x = vx + dx, z = vz + dz;
                        if (x < 0 || z < 0 || x >= ChunkCells || z >= ChunkCells) continue;
                        if (Wet(z * ChunkCells + x)) { sum += sGround[z * ChunkCells + x] + d[z * ChunkCells + x]; n++; }
                    }
                sIdx[vi] = smv.Count;
                smv.Add(new Vector3(ox + vx * C, n > 0 ? sum / n : 0f, oz + vz * C));
                return sIdx[vi];
            }
            for (int z = 0; z < ChunkCells; z++)
                for (int x = 0; x < ChunkCells; x++)
                {
                    if (!Wet(z * ChunkCells + x)) continue;
                    int a = V(x, z), b = V(x + 1, z), c = V(x, z + 1), e = V(x + 1, z + 1);
                    smt.Add(a); smt.Add(c); smt.Add(e); smt.Add(a); smt.Add(e); smt.Add(b);
                }
            if (smt.Count == 0) { if (pc.go != null) pc.go.SetActive(false); return missing; }
            if (pc.go == null)
            {
                pc.go = new GameObject($"River water (running) {pc.key.x},{pc.key.y}");
                pc.mesh = new Mesh { name = pc.go.name };
                pc.go.AddComponent<MeshFilter>().sharedMesh = pc.mesh;
                var mr = pc.go.AddComponent<MeshRenderer>(); mr.sharedMaterial = waterMat; mr.shadowCastingMode = ShadowCastingMode.Off;
            }
            pc.go.SetActive(true);
            pc.mesh.Clear();
            pc.mesh.SetVertices(smv); pc.mesh.SetTriangles(smt, 0);
            pc.mesh.RecalculateNormals(); pc.mesh.RecalculateBounds();
            // (tests) how high over the ground the drawn top stands, at worst
            for (int z = 0; z < ChunkCells; z++)
                for (int x = 0; x < ChunkCells; x++)
                    if (d[z * ChunkCells + x] > 0.01f && sGround[z * ChunkCells + x] < OffMap)
                    {
                        int vi = sIdx[z * (ChunkCells + 1) + x];
                        if (vi >= 0) KeptHighest = Mathf.Max(KeptHighest, smv[vi].y - sGround[z * ChunkCells + x]);
                    }
            return missing;
        }
    }
}
