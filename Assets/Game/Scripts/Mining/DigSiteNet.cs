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
        /// <summary>(tests) false: the squares are noted for friends even playing alone (OLD_SOLO_NET=1, the way before Dec 12 2026).</summary>
        public static bool SoloSkip = System.Environment.GetEnvironmentVariable("OLD_SOLO_NET") != "1";
        static int netFrame = -1; static bool netNow;
        /// <summary>In a game with friends (looked at once a frame).</summary>
        static bool InNet { get { if (UnityEngine.Time.frameCount != netFrame) { netFrame = UnityEngine.Time.frameCount; netNow = FPSBase.Net.NetSession.InSession; } return netNow; } }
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
        public string TestHoldNote => $"{heldWait.Count} waiting, {netHeld.Count} held, {Pending} queued; updated {TestUpdates} times, on {isActiveAndEnabled}, time {UnityEngine.Time.time:0.00}";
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
        /// <summary>(tests) everything about the square at p that says whether its loose dirt slides: who settles it, whether it's
        /// queued, its step, and how far above each square round it it stands (* a block there).</summary>
        public string CellNote(UnityEngine.Vector3 p)
        {
            if (!CellOf(p, out int x, out int z)) return $"{name}: not here";
            int i = z * res + x;
            var sb = new System.Text.StringBuilder();
            sb.Append($"{name} cell {x},{z}: owns {Owns(x, z)}, settles here {Owns(x, z) || !NeighbourSettles(x, z)}, awake {isActiveAndEnabled}, queued {next.Contains(i) || active.IndexOf(i, System.Math.Min(activePos, active.Count)) >= 0} ({Pending} in queue), sliding {(sliding != null && sliding[i])}, loose {loose[z, x]:0.00}, native {native[z, x]:0.00}, packed {packed[z, x]:0.00}, wet {WetAt(x, z):0.00}, step {MaxStepAt(x, z):0.00} (cell {cell:0.000}), held by friend {NetHeld(i)}, block {solid.ContainsKey(i)}; over the squares round it:");
            float s = native[z, x] + loose[z, x];
            for (int k = 0; k < 8; k++) { int ax = x + nx8[k], az = z + nz8[k]; sb.Append($" {s - Held(ax, az):0.00}{(solid.ContainsKey(az * res + ax) ? "*" : "")}"); }
            return sb.ToString();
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

        // ------------------------------------------------------------------ the same ground on every game
        // (Dec 6 2026, "the desync is still insane with 2 friends and me ... the dirt on the ground isent accurate") Every game sends
        // the squares it changes, but two games changing the same squares at once, or a message that never got there (a friend
        // still joining, a link that broke and came back), left the ground different for good. Now the ground is looked at in
        // blocks of 16 by 16 squares: the host and each friend swap a fingerprint of every worked block, and where one differs
        // and nobody has changed it for a few seconds, the host's squares are sent and the friend's game takes them.

        public const int NetBlock = 16;
        readonly Dictionary<int, float> blockAny = new(), blockOwn = new();
        /// <summary>When this game last changed each square itself (the last few seconds): those are on their way to the host.</summary>
        readonly Dictionary<int, float> ownCellAt = new();
        bool OwnCellQuiet(int i, float s) => !ownCellAt.TryGetValue(i, out float t) || UnityEngine.Time.time - t > s;
        /// <summary>When each square last changed here, by this game or a friend's (the last few seconds).</summary>
        readonly Dictionary<int, float> anyCellAt = new();
        /// <summary>Square `i` hasn't changed here, by anyone, for `s` seconds.</summary>
        public bool CellQuiet(int i, float s) => !anyCellAt.TryGetValue(i, out float t) || UnityEngine.Time.time - t > s;
        float blockPurgeAt;
        int BlocksX => (res + NetBlock - 1) / NetBlock;
        int BlockOfCell(int i) => ((i / res) / NetBlock) * BlocksX + (i % res) / NetBlock;

        void TouchBlock(int i, bool own)
        {
            int b = BlockOfCell(i); float t = UnityEngine.Time.time;
            blockAny[b] = t; anyCellAt[i] = t; if (own) { blockOwn[b] = t; ownCellAt[i] = t; }
            if (t > blockPurgeAt && (blockAny.Count > 4096 || ownCellAt.Count > 20000 || anyCellAt.Count > 40000))
            {
                blockPurgeAt = t + 10f;
                var old = new List<int>();
                foreach (var kv in blockAny) if (t - kv.Value > 30f) old.Add(kv.Key);
                foreach (int k in old) { blockAny.Remove(k); blockOwn.Remove(k); }
                old.Clear();
                foreach (var kv in ownCellAt) if (t - kv.Value > 10f) old.Add(kv.Key);
                foreach (int k in old) ownCellAt.Remove(k);
                old.Clear();
                foreach (var kv in anyCellAt) if (t - kv.Value > 10f) old.Add(kv.Key);
                foreach (int k in old) anyCellAt.Remove(k);
            }
        }

        // (Dec 6 2026, "after some digging espicially near a tall wall that starts to erode it just ruins the sync. my friends cant even
        // see my bulldozer") A steep wall caves in after a random few seconds (up to ten in clay), the hold on a friend's squares is a
        // second and a bit: every game caved the same wall its own way, at its own moment, with its own clods, and sent it to the
        // others, which caved it again. The ground went different on every game, and the flood of it held up everything else (who's
        // driving the dozer). Now a wall is caved only by the game whose own machines last changed it, or the hole at its foot:
        // the others get it as ground.
        readonly HashSet<int> friendLast = new();
        /// <summary>A friend's square still for this long (seconds) is the host's to cave in: only a backstop (a wall both games took for
        /// the other's), long enough that one the friend's game is caving isn't caved on the host's as well. (5 s, on a slow link the
        /// friend's squares came late and the host caved thousands of their walls a second time: columns on the friend's game)</summary>
        public static float FriendWallTakeOver = 20f;
        readonly List<(int i, float at)> friendWallsLater = new();
        readonly HashSet<int> friendWallLaterSet = new();
        /// <summary>(tests) walls the host took over from a friend's game after they'd stood still a while.</summary>
        public static long FriendWallsTakenOver;

        /// <summary>The host: friends' walls left standing a while, looked at again (they're the host's to cave in now).</summary>
        void FriendWallsLaterTick()
        {
            if (friendWallsLater.Count == 0) return;
            float now = UnityEngine.Time.time;
            for (int k = friendWallsLater.Count - 1; k >= 0; k--)
            {
                var (i, at) = friendWallsLater[k];
                if (now < at) continue;
                friendWallsLater[k] = friendWallsLater[friendWallsLater.Count - 1]; friendWallsLater.RemoveAt(friendWallsLater.Count - 1);
                friendWallLaterSet.Remove(i);
                if (orig == null) continue;
                FriendWallsTakenOver++;
                CheckWall(i % res, i / res);
            }
        }

        /// <summary>(tests) walls left to a friend's game to cave in.</summary>
        public static long FriendWallSkips;
        bool FriendsWall(int x, int z)
        {
            if (friendLast.Count == 0 || !FPSBase.Net.NetSession.Dec6Sync) return false;
            if (FPSBase.Net.NetSession.Dec7Spikes)
            {
                // (Dec 7 2026, spikes while dozing) only the square's own last changer caves it: going by the square it falls into as
                // well, a wall the host dug over a trench a friend's dozer filled was the friend's on the host's game and the host's on
                // the friend's, and nobody caved it: a column of ground stood on every game. And a friend's square that's been still a
                // while is the host's to cave (the host looks at it again once that while is up)
                int i = z * res + x;
                if (!friendLast.Contains(i)) return false;
                bool host = FPSBase.Net.NetSession.Instance != null && FPSBase.Net.NetSession.Instance.IsHost;
                if (host && CellQuiet(i, FriendWallTakeOver)) return false;
                FriendWallSkips++;
                if (host && friendWallsLater.Count < 8192 && friendWallLaterSet.Add(i)) friendWallsLater.Add((i, UnityEngine.Time.time + FriendWallTakeOver + 0.1f));
                return true;
            }
            if (friendLast.Contains(z * res + x)) { FriendWallSkips++; return true; }
            LowestNeighbour(x, z, out int lk);
            int ax = x + nx[lk], az = z + nz[lk];
            if (ax >= 0 && az >= 0 && ax < res && az < res && friendLast.Contains(az * res + ax)) { FriendWallSkips++; return true; }
            return false;
        }

        /// <summary>The ground's arrays are here (not a far-off piece let go).</summary>
        public bool NetAlive => orig != null;
        /// <summary>Nobody (this game or a friend's) has changed block `b` for `s` seconds.</summary>
        public bool BlockQuiet(int b, float s) => !blockAny.TryGetValue(b, out float t) || UnityEngine.Time.time - t > s;
        /// <summary>This game's own machines haven't changed block `b` for `s` seconds.</summary>
        public bool BlockOwnQuiet(int b, float s) => !blockOwn.TryGetValue(b, out float t) || UnityEngine.Time.time - t > s;
        public bool BlockValid(int b) => b >= 0 && b < BlocksX * BlocksX;

        /// <summary>Every block with a square changed since the start, in order.</summary>
        public void WorkedBlocks(List<int> into)
        {
            into.Clear();
            var set = new HashSet<int>();
            foreach (int i in everChanged) set.Add(BlockOfCell(i));
            into.AddRange(set); into.Sort();
        }

        /// <summary>A fingerprint of block `b`: its squares as they go to a friend (so a copy that came over the network matches exactly).</summary>
        public uint BlockHash(int b)
        {
            int bx = b % BlocksX, bz = b / BlocksX;
            int x0 = bx * NetBlock, z0 = bz * NetBlock, x1 = Mathf.Min(res, x0 + NetBlock), z1 = Mathf.Min(res, z0 + NetBlock);
            uint h = 2166136261u;
            for (int z = z0; z < z1; z++)
                for (int x = x0; x < x1; x++)
                {
                    H(ref h, native[z, x]); H(ref h, loose[z, x]); H(ref h, looseGold[z, x]);
                    H(ref h, looseSand[z, x]); H(ref h, looseGravel[z, x]); H(ref h, looseClay[z, x]);
                    Hi(ref h, (trampled[z, x] ? 1 : 0) | (Mathf.RoundToInt(Mathf.Clamp01(packed[z, x]) * 127f) << 1));
                }
            return h;
        }
        static void H(ref uint h, float v) => Hi(ref h, System.BitConverter.SingleToInt32Bits(v));
        static void Hi(ref uint h, int v) { unchecked { h = (h ^ (uint)v) * 16777619u; h ^= h >> 13; } }

        /// <summary>Every square of block `b`.</summary>
        public List<int> BlockCells(int b)
        {
            int bx = b % BlocksX, bz = b / BlocksX;
            int x0 = bx * NetBlock, z0 = bz * NetBlock, x1 = Mathf.Min(res, x0 + NetBlock), z1 = Mathf.Min(res, z0 + NetBlock);
            var l = new List<int>((x1 - x0) * (z1 - z0));
            for (int z = z0; z < z1; z++) for (int x = x0; x < x1; x++) l.Add(z * res + x);
            return l;
        }

        float fixOwnQuiet = -1f;
        readonly HashSet<int> fixTaken = new();

        /// <summary>
        /// The host's squares for blocks that differed here: taken in as a friend's (theirs to settle for a moment), but not in a block
        /// this game's own machine changed in the last `ownQuiet` seconds (that's on its way to the host). Returns the blocks changed.
        /// </summary>
        public int ReadHostFix(BinaryReader r, int count, float ownQuiet)
        {
            fixOwnQuiet = ownQuiet; fixTaken.Clear();
            holdingForNet = true;
            try { ReadCells(r, count); } finally { holdingForNet = false; fixOwnQuiet = -1f; }
            return fixTaken.Count;
        }

        /// <summary>
        /// (tests) tall thin columns within `radius` of `centre`: squares more than `over` above the mean of their eight neighbours and
        /// higher than every one of them (the spikes friends see while a dozer works). Their square numbers go in `cells`; returns
        /// how many, and the worst height above the neighbours' mean.
        /// </summary>
        public int NetSpikes(UnityEngine.Vector3 centre, float radius, float over, List<int> cells, out float worst)
        {
            cells?.Clear(); worst = 0f;
            if (orig == null) return 0;
            int cx = UnityEngine.Mathf.RoundToInt((centre.x - origin.x) / cell), cz = UnityEngine.Mathf.RoundToInt((centre.z - origin.z) / cell);
            int rr = UnityEngine.Mathf.CeilToInt(radius / cell), n = 0;
            for (int z = UnityEngine.Mathf.Max(1, cz - rr); z <= UnityEngine.Mathf.Min(res - 2, cz + rr); z++)
                for (int x = UnityEngine.Mathf.Max(1, cx - rr); x <= UnityEngine.Mathf.Min(res - 2, cx + rr); x++)
                {
                    float h = Surf(x, z), sum = 0f, top = float.MinValue;
                    for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++)
                        {
                            if (dx == 0 && dz == 0) continue;
                            float o = Surf(x + dx, z + dz); sum += o; if (o > top) top = o;
                        }
                    float above = h - sum / 8f;
                    if (above <= over || h <= top + 0.05f) continue;
                    n++; cells?.Add(z * res + x); if (above > worst) worst = above;
                }
            return n;
        }

        /// <summary>(tests) what a square is: where, its native ground and loose dirt, its neighbours, whose it was last.</summary>
        public string NetSpikeInfo(int i)
        {
            int x = i % res, z = i / res;
            if (orig == null || x < 1 || z < 1 || x >= res - 1 || z >= res - 1) return "?";
            float sum = 0f, lo = float.MaxValue;
            for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++) { if (dx == 0 && dz == 0) continue; float o = Surf(x + dx, z + dz); sum += o; lo = UnityEngine.Mathf.Min(lo, o); }
            var p = CellPos(x, z);
            return $"({p.x:0.0}, {p.z:0.0}) native {native[z, x]:0.00} loose {loose[z, x]:0.00}, round it {sum / 8f:0.00} (lowest {lo:0.00}), " +
                   $"{(friendLast.Contains(i) ? "a friend's" : "ours")}, still {(anyCellAt.TryGetValue(i, out float t) ? $"{UnityEngine.Time.time - t:0.0} s" : "10 s+")}, {(crumbleSet.Contains(i) ? "to cave" : "standing")}";
        }

        /// <summary>(tests) how many worked blocks this ground has, and a fingerprint of them all.</summary>
        public string NetFingerprint()
        {
            if (orig == null) return "asleep";
            var l = new List<int>(); WorkedBlocks(l);
            uint h = 2166136261u;
            foreach (int b in l) { Hi(ref h, b); Hi(ref h, (int)BlockHash(b)); }
            return $"{l.Count} blocks {h:x8}";
        }

        /// <summary>(tests) the blocks whose fingerprint isn't the one given (block:hash pairs).</summary>
        public Dictionary<int, uint> NetBlockHashes()
        {
            var d = new Dictionary<int, uint>();
            if (orig == null) return d;
            var l = new List<int>(); WorkedBlocks(l);
            foreach (int b in l) d[b] = BlockHash(b);
            return d;
        }

        void NetMark(int x, int z)
        {
            if (applyingNet || orig == null) return;
            using var _n = pmNet.Auto();
            if (countryTile) CountryMarks++;
            int i = z * res + x;
            // (Dec 12 2026) playing alone, nobody to send it to or hold it from: a thousand squares a frame each went into four tables of
            // when it changed and a set of squares to send, a millisecond a frame dozing (a friend who joins is sent everything changed)
            bool net = !SoloSkip || InNet;
            if (net) TouchBlock(i, true);
            if (friendLast.Count > 0) friendLast.Remove(i);
            scratchTouched?.Add(i); // (changed by this game's own machines during a scratch)
            everChanged.Add(i);
            if (net) netChanged.Add(i);
            if (NetWhyOn && (++netWhyN % 500) == 0) NetWhySample();
            // a country piece: the strips it shares with the pieces round it are kept the same in both
            if (countryTile && !edgeSyncing && (x <= 33 || z <= 33 || x >= res - 34 || z >= res - 34)) FPSBase.World.CountryGround.SyncCell(this, x, z);
        }

        // ------------------------------------------------------------------ (tests, NET_WHY=1) why squares are sent to friends

        /// <summary>(tests) sample one marked square in 500: what changed it (the methods above NetMark), counted.</summary>
        public static readonly bool NetWhyOn = System.Environment.GetEnvironmentVariable("NET_WHY") == "1";
        static int netWhyN;
        public static readonly Dictionary<string, int> NetWhy = new();
        static void NetWhySample()
        {
            var st = new System.Diagnostics.StackTrace(2, false);
            var sb = new System.Text.StringBuilder();
            for (int f = 0; f < st.FrameCount && f < 7; f++)
            {
                var m = st.GetFrame(f).GetMethod(); if (m == null) continue;
                string n = m.Name;
                if (n == "MarkChunks" || n == "MarkHeights" || n == "NetMark") continue;
                sb.Append(m.DeclaringType != null ? m.DeclaringType.Name : "?").Append('.').Append(n).Append(" < ");
            }
            string k = sb.ToString(); NetWhy.TryGetValue(k, out int c); NetWhy[k] = c + 1;
        }
        /// <summary>(tests) of the squares sent, how many were the same bytes as when last sent (counted per send).</summary>
        public static long NetSentSame, NetSentAll;
        readonly Dictionary<int, ulong> netSentHash = new();
        /// <summary>(tests, NET_WHY=1) count the squares in this send that hadn't changed since they were last sent.</summary>
        public void NetWhyCount(List<int> cells, int from, int count, byte[] buf)
        {
            for (int k = 0; k < count; k++)
            {
                ulong h = 1469598103934665603UL; int o = k * NetCellBytes;
                for (int b = 4; b < NetCellBytes; b++) h = (h ^ buf[o + b]) * 1099511628211UL;
                int i = cells[from + k];
                if (netSentHash.TryGetValue(i, out ulong was) && was == h) NetSentSame++;
                netSentHash[i] = h; NetSentAll++;
            }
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
        public int WriteCells(List<int> cells, ref byte[] buf) => WriteCells(cells, 0, cells.Count, ref buf);

        /// <summary>(Dec 11 2026) `count` of them from `from` on: the friends' ground updates go this way too (through a writer, this
        /// Mono's made garbage for every number: 5,000 allocations a frame hosting a friend's dozer).</summary>
        public int WriteCells(List<int> cells, int from, int count, ref byte[] buf)
        {
            int need = count * NetCellBytes;
            if (buf == null || buf.Length < need) buf = new byte[need];
            var b = new System.Span<byte>(buf);
            int o = 0;
            for (int k = from; k < from + count; k++)
            {
                int i = cells[k];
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
                    if (fixOwnQuiet > 0f)
                    {
                        // (the host's squares putting a block right: not a square this game changed itself a moment ago (that's on its
                        // way to the host), and only those that differ. Square by square, not the block: a wall caving in for a minute
                        // kept its blocks busy and nothing round it was put right)
                        // (Dec 7 2026, "theres still spiking in multiplayer especially on my freinds that arent hosting when dozing") nor
                        // one that's changed here at all a moment ago: a friend's dozer's squares reach each game by its own way, the host's
                        // copy can be the older one, and taking it here among the newer squares round it stood up a column of dirt
                        if (FPSBase.Net.NetSession.Dec7Spikes ? !CellQuiet(i, fixOwnQuiet) : !OwnCellQuiet(i, fixOwnQuiet)) continue;
                        if (native[z, x] == nat && loose[z, x] == lo && looseGold[z, x] == go && looseSand[z, x] == sa && looseGravel[z, x] == gr &&
                            looseClay[z, x] == cl && trampled[z, x] == tr && Mathf.RoundToInt(Mathf.Clamp01(packed[z, x]) * 127f) == (tb >> 1)) continue;
                        fixTaken.Add(BlockOfCell(i));
                    }
                    float was = Surf(x, z);
                    native[z, x] = nat; loose[z, x] = lo; looseGold[z, x] = go;
                    looseSand[z, x] = sa; looseGravel[z, x] = gr; looseClay[z, x] = cl;
                    trampled[z, x] = tr; packed[z, x] = pk;
                    if (holdingForNet) { HoldForNet(i); friendLast.Add(i); } // (theirs to settle for now, and their walls to cave in)
                    TouchBlock(i, false);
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
