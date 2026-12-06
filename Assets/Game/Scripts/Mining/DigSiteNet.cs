using System.Collections.Generic;
using System.IO;
using Mathf = UnityEngine.Mathf;

namespace FPSBase.Mining
{
    /// <summary>
    /// Multiplayer: every ground cell that changes (dug, filled, pushed, rutted, scuffed) is remembered, so the
    /// changes can be sent to the other players, and a player who joins later can be sent the whole worked site.
    /// Cells received from another player are written straight in and are not sent back out again.
    /// </summary>
    public partial class DigSite
    {
        readonly HashSet<int> netChanged = new();   // changed since the last send
        readonly HashSet<int> everChanged = new();  // changed since the game started (sent to a player who joins)
        bool applyingNet;
        /// <summary>(tests) country squares changed by this game itself.</summary>
        public static long CountryMarks;
        struct NetCutBlock { public int bx, bz; public float bottom, top, vol; }
        readonly Dictionary<int, NetCutBlock> netCut = new();
        // (Nov 28 2026, "it just keeps respawning/generating dirt") cells a friend's game just sent us, till when: this
        // game's own slumping, caving walls and packing leave them alone that long. Both games settling the same heap
        // and sending it back to each other fought for ever (each undoing the other, a wall caving on both and its
        // dirt landing twice), the heap caving in and building itself back, and the messages piled up into lag.
        readonly Dictionary<int, float> netHeld = new();
        const float NetHoldSeconds = 1.25f;
        /// <summary>(tests) cells this game left alone because a friend's game had them.</summary>
        public static long NetHeldSkips;

        // (Dec 6 2026, "when my friend is bulldozing we both see these huge spikes of dirt") a square the slumping came to while a
        // friend's game had it was dropped and never looked at again: with both games holding a heap someone kept pushing dirt
        // into, neither settled it and it stood up in a spike. Now it's looked at again once the hold's over.
        readonly HashSet<int> heldWait = new();
        /// <summary>(tests) false: the strip round a country piece is always left to the next piece (the way before).</summary>
        public static bool EdgeSettle = true;
        /// <summary>(tests) squares waiting for a friend's hold to end; squares held.</summary>
        public string TestHoldNote => $"{heldWait.Count} waiting, {netHeld.Count} held, {next.Count} queued; updated {TestUpdates} times, on {isActiveAndEnabled}, time {UnityEngine.Time.time:0.00}";
        [System.NonSerialized] public int TestUpdates;
        float heldWaitAt;
        /// <summary>Off for now: looking again at a friend's squares once the hold's over put the two games out of step (a square
        /// dug on one stayed undug on the other, the multiplayer test's ground check). The map's edge was the spikes' cause.</summary>
        public static bool HeldRetry = false;
        void HeldWait(int i) { if (HeldRetry) heldWait.Add(i); }
        void HeldWaitTick()
        {
            if (UnityEngine.Time.time < heldWaitAt) return;
            heldWaitAt = UnityEngine.Time.time + 0.25f;
            List<int> free = null;
            foreach (int i in heldWait) if (!NetHeld(i)) (free ??= new List<int>()).Add(i);
            if (free == null) return;
            foreach (int i in free) { heldWait.Remove(i); Queue(i % res, i / res); }
        }

        /// <summary>A country piece's strip round it: a neighbouring piece is whole there to settle it (else this one does).</summary>
        bool NeighbourSettles(int x, int z)
        {
            var o = FPSBase.World.CountryGround.SiteAt(origin.x + x * cell, origin.z + z * cell);
            return o != null && o != this;
        }

        /// <summary>(tests) a column of loose dirt `h` high put straight on the square at p, to be settled.</summary>
        public void TestPile(UnityEngine.Vector3 p, float h)
        {
            int x = Mathf.Clamp(Mathf.RoundToInt((p.x - origin.x) / cell), 1, res - 2), z = Mathf.Clamp(Mathf.RoundToInt((p.z - origin.z) / cell), 1, res - 2);
            loose[z, x] += h;
            Queue(x, z); MarkHeights(x, z);
        }
        /// <summary>(tests) the square at p as if a friend's game had just sent it.</summary>
        public void TestHold(UnityEngine.Vector3 p)
        {
            int x = Mathf.Clamp(Mathf.RoundToInt((p.x - origin.x) / cell), 1, res - 2), z = Mathf.Clamp(Mathf.RoundToInt((p.z - origin.z) / cell), 1, res - 2);
            HoldForNet(z * res + x);
        }
        /// <summary>(tests) the strip round a country piece: whether this piece settles the square at p.</summary>
        public bool TestSettlesAt(UnityEngine.Vector3 p)
        {
            int x = Mathf.RoundToInt((p.x - origin.x) / cell), z = Mathf.RoundToInt((p.z - origin.z) / cell);
            return Owns(x, z) || !NeighbourSettles(x, z);
        }

        bool NetHeld(int i)
        {
            if (netHeld.Count == 0 || !netHeld.TryGetValue(i, out float until)) return false;
            if (UnityEngine.Time.time < until) { NetHeldSkips++; return true; }
            netHeld.Remove(i);
            return false;
        }

        /// <summary>(tests) this game settles the ground round a point too, as it does where its own player walks or digs.</summary>
        public void NetTestStir(UnityEngine.Vector3 p, float r)
        {
            Range(p, r, out int x0, out int z0, out int x1, out int z1);
            for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++) Queue(x, z);
        }

        /// <summary>(tests) how much is piled up over the ground as made, in m³, round a point.</summary>
        public float NetTestVolume(UnityEngine.Vector3 p, float r)
        {
            Range(p, r, out int x0, out int z0, out int x1, out int z1);
            double v = 0;
            for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++) v += Surf(x, z) - orig[z, x];
            return (float)(v * cellArea);
        }

        // (the old ones cleared out now and then, not every time: a friend joining gets the whole worked site at once,
        // and looking through all of it for every square was a wait of minutes)
        int netHeldPurgeAt = 40000;
        bool holdingForNet;

        void HoldForNet(int i)
        {
            netHeld[i] = UnityEngine.Time.time + NetHoldSeconds;
            if (netHeld.Count > netHeldPurgeAt)
            {
                float now = UnityEngine.Time.time; var old = new List<int>();
                foreach (var kv in netHeld) if (kv.Value <= now) old.Add(kv.Key);
                foreach (int k in old) netHeld.Remove(k);
                netHeldPurgeAt = Mathf.Max(40000, netHeld.Count * 2);
            }
        }

        /// <summary>
        /// Cells from a friend's game (<see cref="ReadCells(BinaryReader, int)"/>), theirs to settle for a moment. (A save
        /// being loaded is ours: Nov 28 2026, "i cant load my old multiplayer world it takes forever".)
        /// </summary>
        public void ReadFriendCells(BinaryReader r, int count)
        {
            holdingForNet = true;
            try { ReadCells(r, count); } finally { holdingForNet = false; }
        }

        void NetMark(int x, int z)
        {
            if (applyingNet || orig == null) return;
            if (countryTile) CountryMarks++;
            int i = z * res + x;
            scratchTouched?.Add(i); // (changed by this game's own machines during a scratch)
            everChanged.Add(i);
            netChanged.Add(i);
            // a country piece: the strips it shares with the pieces round it are kept the same in both
            if (countryTile && !edgeSyncing && (x <= 33 || z <= 33 || x >= res - 34 || z >= res - 34)) FPSBase.World.CountryGround.SyncCell(this, x, z);
        }

        /// <summary>Cells changed since the last call (cleared). `all` = every cell changed since the start.</summary>
        public List<int> TakeChangedCells(bool all)
        {
            var list = new List<int>(all ? everChanged : netChanged);
            if (!all) netChanged.Clear();
            return list;
        }

        public void ForgetChanges() => netChanged.Clear();

        /// <summary>(tests) the ground's numbers at a point: as made, as it is, loose on top, and whether it's been changed.</summary>
        public string NetDebugAt(UnityEngine.Vector3 p)
        {
            int x = Mathf.Clamp(Mathf.RoundToInt((p.x - origin.x) / cell), 0, res - 1), z = Mathf.Clamp(Mathf.RoundToInt((p.z - origin.z) / cell), 0, res - 1);
            return $"o{orig[z, x]:0.00} n{native[z, x]:0.00} l{loose[z, x]:0.00}{(everChanged.Contains(z * res + x) ? " ch" : "")}";
        }

        public const int NetCellBytes = 4 + 6 * 4 + 1;

        /// <summary>The cells as <see cref="WriteCell"/> writes them, the same bytes, straight into an array (for the saves:
        /// through a writer one number at a time a big worked ground took most of a tenth of a second, the game stood still).</summary>
        public int WriteCells(List<int> cells, ref byte[] buf)
        {
            int need = cells.Count * NetCellBytes;
            if (buf == null || buf.Length < need) buf = new byte[need];
            var b = new System.Span<byte>(buf);
            int o = 0;
            foreach (int i in cells)
            {
                int x = i % res, z = i / res;
                System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(b.Slice(o), i); o += 4;
                F(b, ref o, native[z, x]); F(b, ref o, loose[z, x]); F(b, ref o, looseGold[z, x]);
                F(b, ref o, looseSand[z, x]); F(b, ref o, looseGravel[z, x]); F(b, ref o, looseClay[z, x]);
                b[o++] = (byte)((trampled[z, x] ? 1 : 0) | (UnityEngine.Mathf.RoundToInt(UnityEngine.Mathf.Clamp01(packed[z, x]) * 127f) << 1));
            }
            return o;
        }

        static void F(System.Span<byte> b, ref int o, float v)
        {
            System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(b.Slice(o), System.BitConverter.SingleToInt32Bits(v)); o += 4;
        }

        public void WriteCell(BinaryWriter w, int i)
        {
            int x = i % res, z = i / res;
            w.Write(i);
            w.Write(native[z, x]); w.Write(loose[z, x]); w.Write(looseGold[z, x]);
            w.Write(looseSand[z, x]); w.Write(looseGravel[z, x]); w.Write(looseClay[z, x]);
            w.Write((byte)((trampled[z, x] ? 1 : 0) | (UnityEngine.Mathf.RoundToInt(UnityEngine.Mathf.Clamp01(packed[z, x]) * 127f) << 1)));
        }

        /// <summary>
        /// A save from before the town ground was fixed: its dug cells hold heights on the old, wrong ground (the
        /// hills squeezed toward one corner, the east and north strips 8 m down). Work out that old ground and move
        /// each saved cell onto the new one, keeping how deep it was dug or how high it was filled.
        /// </summary>
        public void RebaseOldTownGround()
        {
            if (primary || orig == null || (res - 1) % 512 != 0) return;
            float k = 512f / (res - 1); // (this ground's squares in the old map's)
            UnityEngine.Terrain hills = null;
            foreach (var t in UnityEngine.Terrain.activeTerrains)
                if (t != null && t.GetComponent<DigSite>() == null && t.terrainData.size.x > 500f &&
                    t.transform.position.x > 250f && t.transform.position.x < 350f) hills = t;
            if (hills == null) return;
            const int oldRes = 449; const float oldCell = 0.5f;
            int moved = 0;
            foreach (int i in new List<int>(everChanged)) // (a copy: MarkHeights adds to the set)
            {
                int x = i % res, z = i / res;
                float ox = x * k, oz = z * k;
                float old;
                if (ox > oldRes - 1 || oz > oldRes - 1) old = origin.y; // never filled in: the bottom of the ground
                else
                {
                    var w = origin + new UnityEngine.Vector3(ox * oldCell, 0f, oz * oldCell);
                    old = hills.SampleHeight(w) + hills.transform.position.y;
                    bool edge = ox < 0.5f || oz < 0.5f || ox > oldRes - 1.5f || oz > oldRes - 1.5f;
                    if (!edge) old += (UnityEngine.Mathf.PerlinNoise(w.x * 0.4f + 5f, w.z * 0.4f + 2f) - 0.5f) * 0.05f;
                }
                float shift = orig[z, x] - old;
                if (UnityEngine.Mathf.Abs(shift) < 0.005f) continue;
                native[z, x] += shift;
                MarkHeights(x, z);
                moved++;
            }
            UnityEngine.Debug.Log($"[Save] moved {moved} of {everChanged.Count} dug town cells onto the fixed town ground");
        }

        /// <summary>
        /// Read `count` cells written on a ground of `fromRes` squares a side (a save from before the ground got
        /// finer): each one's dig, fill and dirt is spread over the finer squares around it.
        /// </summary>
        public void ReadCells(BinaryReader r, int count, int fromRes)
        {
            if (fromRes <= 1 || fromRes == res) { ReadCells(r, count); return; }
            int f = (res - 1) / (fromRes - 1);
            if (f < 2 || f * (fromRes - 1) != res - 1) { r.BaseStream.Position += (long)count * NetCellBytes; return; }
            var got = new Dictionary<int, float[]>(count);
            for (int n = 0; n < count; n++)
            {
                int i = r.ReadInt32();
                var v = new float[8];
                for (int k = 0; k < 6; k++) v[k] = r.ReadSingle();
                byte tb = r.ReadByte();
                v[6] = (tb & 1) != 0 ? 1f : 0f; v[7] = (tb >> 1) / 127f;
                int ox = i % fromRes, oz = i / fromRes;
                if (ox < 0 || oz < 0 || ox >= fromRes || oz >= fromRes) continue;
                v[0] -= orig[oz * f, ox * f];           // how far it was dug (-) or built up (+)
                float oldArea = cellArea * f * f;
                for (int k = 2; k <= 5; k++) v[k] /= oldArea; // gold and dirt kinds: per square metre
                got[i] = v;
            }
            float[] Old(int ox, int oz) => ox >= 0 && oz >= 0 && ox < fromRes && oz < fromRes && got.TryGetValue(oz * fromRes + ox, out var v) ? v : null;
            var fineCells = new HashSet<int>();
            foreach (int i in got.Keys)
            {
                int ox = i % fromRes, oz = i / fromRes;
                for (int z = Mathf.Max(0, (oz - 1) * f + 1); z <= Mathf.Min(res - 1, (oz + 1) * f - 1); z++)
                    for (int x = Mathf.Max(0, (ox - 1) * f + 1); x <= Mathf.Min(res - 1, (ox + 1) * f - 1); x++)
                        fineCells.Add(z * res + x);
            }
            applyingNet = true;
            try
            {
                var val = new float[8];
                foreach (int i in fineCells)
                {
                    int x = i % res, z = i / res;
                    int ox = x / f, oz = z / f; float tx = (x - ox * f) / (float)f, tz = (z - oz * f) / (float)f;
                    System.Array.Clear(val, 0, 8);
                    bool any = false;
                    for (int c = 0; c < 4; c++)
                    {
                        int cx = ox + (c & 1), cz = oz + (c >> 1);
                        float w = ((c & 1) != 0 ? tx : 1f - tx) * ((c >> 1) != 0 ? tz : 1f - tz);
                        if (w <= 0f) continue;
                        var v = Old(cx, cz);
                        if (v == null) continue;
                        any = true;
                        for (int k = 0; k < 8; k++) val[k] += v[k] * w;
                    }
                    if (!any) continue;
                    native[z, x] = orig[z, x] + val[0];
                    loose[z, x] = Mathf.Max(0f, val[1]);
                    looseGold[z, x] = val[2] * cellArea; looseSand[z, x] = val[3] * cellArea;
                    looseGravel[z, x] = val[4] * cellArea; looseClay[z, x] = val[5] * cellArea;
                    trampled[z, x] = val[6] >= 0.5f; packed[z, x] = Mathf.Clamp01(val[7]);
                    everChanged.Add(i);
                    MarkHeights(x, z);
                }
            }
            finally { applyingNet = false; }
        }

        /// <summary>Read `count` cells written by WriteCell on another player's game and put them in this ground.</summary>
        public void ReadCells(BinaryReader r, int count)
        {
            applyingNet = true;
            try
            {
                for (int n = 0; n < count; n++)
                {
                    int i = r.ReadInt32();
                    float nat = r.ReadSingle(), lo = r.ReadSingle(), go = r.ReadSingle(), sa = r.ReadSingle(), gr = r.ReadSingle(), cl = r.ReadSingle();
                    byte tb = r.ReadByte();
                    bool tr = (tb & 1) != 0;
                    float pk = (tb >> 1) / 127f;
                    int x = i % res, z = i / res;
                    if (x < 0 || z < 0 || x >= res || z >= res) continue;
                    float was = Surf(x, z);
                    native[z, x] = nat; loose[z, x] = lo; looseGold[z, x] = go;
                    looseSand[z, x] = sa; looseGravel[z, x] = gr; looseClay[z, x] = cl;
                    trampled[z, x] = tr; packed[z, x] = pk;
                    if (holdingForNet) HoldForNet(i); // (theirs to settle for now)
                    // a friend's blade cut this away: show it as clods rolling in front of their blade (only for show:
                    // the dirt itself arrives as ground from their game when their clods come to rest)
                    // (gathered into blocks of the map's squares first, like your own blade does: on fine ground one clod
                    // per small square was 16 times as many clods as your own pushing makes)
                    float now = Surf(x, z);
                    // (and not when they send us their clods as they are: those are drawn instead)
                    if (was - now > 0.02f && PushClods && !DirtGrains.NetStreaming)
                    {
                        int key = (z / detail) * 65536 + (x / detail);
                        if (netCut.TryGetValue(key, out var b)) { b.bottom = Mathf.Min(b.bottom, now); b.top = Mathf.Max(b.top, was); b.vol += (was - now) * cellArea; netCut[key] = b; }
                        else netCut[key] = new NetCutBlock { bx = x / detail, bz = z / detail, bottom = now, top = was, vol = (was - now) * cellArea };
                    }
                    everChanged.Add(i);
                    MarkHeights(x, z);
                }
                foreach (var b in netCut.Values)
                {
                    float half = (detail - 1) * 0.5f;
                    var cp = new UnityEngine.Vector3(origin.x + (b.bx * detail + half) * cell, 0f, origin.z + (b.bz * detail + half) * cell);
                    if (DirtGrains.NearBlade(cp, 1.2f + cell * detail * 0.5f))
                        DirtGrains.Cut(cp, cell * detail, b.bottom, b.top, new MaterialLoad(b.vol, 0f), null, true, DirtGrains.NearBladeClod(cp));
                }
            }
            finally { applyingNet = false; netCut.Clear(); }
        }
    }
}
