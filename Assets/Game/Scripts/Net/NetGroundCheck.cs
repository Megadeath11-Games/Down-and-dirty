using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using FPSBase.Mining;
using FPSBase.Vehicles;
using Steamworks;
using UnityEngine;

namespace FPSBase.Net
{
    /// <summary>
    /// (Dec 6 2026, "the desync is still insane with 2 friends and me it dosent even amke sense what we are doing the dirt on the gbround
    /// isent accurate") Keeping the ground the same on every game, and everything else a game runs reaching a player who joins.
    ///
    /// The ground: every game sends the squares it changes, but two games changing the same squares at once, or a message that never
    /// arrived, left it different for good. Now, a slice at a time, the host sends a fingerprint of each block of worked ground (16 by
    /// 16 squares) to the friends, and each friend sends its own to the host. Where a block's fingerprint differs, the host sends
    /// its squares and the friend's game takes them (not the squares it changed itself a moment ago: those are on their way to the
    /// host). So the ground ends the same on every game, the host's way.
    ///
    /// A player who joins: only the host used to send them the world, so the machines another friend was driving stayed frozen on
    /// their game (the friend's updates were thrown away: the joiner thought the host ran them), with whatever load was in the
    /// bucket. Now everyone sends a newcomer what their own game runs: machines, trailers, blocks, buckets, rocks, grains and clods.
    /// </summary>
    public partial class NetSession
    {
        /// <summary>(tests) false: the way before Dec 6 2026 (no ground check, hello to the host only, no resend asks, the ground
        /// queued behind a full link, who's driving behind the dirt).</summary>
        public static bool Dec6Sync = true;
        const byte MsgGroundSums = 33, MsgGroundFix = 34, MsgResendAsk = 35;
        /// <summary>Seconds between slices of fingerprints.</summary>
        public static float GroundCheckEvery = 0.5f;
        const int SumsPerSlice = 256, FixBlocksPerReply = 24;
        /// <summary>A friend's game takes the host's squares except those it changed itself this recently (on their way to the host).
        /// (Square by square: waiting for a whole block to go quiet never came while a tall wall went on caving in.)</summary>
        public static float GroundQuiet = 1.5f;
        /// <summary>(Dec 7 2026, spikes on friends' games while dozing) the host only sends, and a friend only takes, squares nobody has
        /// changed for this long on that game: one that changed more lately may still be on its way, and its older copy put among
        /// the newer ones round it is a column of dirt. false: the way before (tests).</summary>
        public static bool Dec7Spikes = true;
        public static float FixCellQuiet = 4f;
        /// <summary>The same block isn't sent to the same friend again sooner than this.</summary>
        public static float FixAgainAfter = 3f;
        readonly Dictionary<(ulong, int, int), float> fixedAt = new();
        float groundSumTimer;
        int busySkips;
        readonly List<(int k, int b)> sumList = new();
        int sumAt;
        readonly Dictionary<int, DigSite> sumSites = new();
        /// <summary>(tests) fingerprints sent, blocks found different and sent / taken in.</summary>
        public static long GroundSumsSent, GroundFixSent, GroundFixBlocksTaken;

        /// <summary>The grounds whole on this game now, by their number for friends (country pieces asleep here are left out).</summary>
        void AliveGrounds(Dictionary<int, DigSite> into)
        {
            into.Clear();
            var l = DigSite.Ordered();
            for (int k = 0; k < l.Count; k++) if (l[k] != null && l[k].NetAlive) into[k] = l[k];
            FPSBase.World.CountryGround.AliveTiles(countryList);
            foreach (var (n, s) in countryList) if (s != null && s.NetAlive) into[n] = s;
        }

        void GroundCheckTick(float dt)
        {
            if (!Dec6Sync || (groundSumTimer -= dt) > 0f) return;
            groundSumTimer = GroundCheckEvery;
            // (the ground's own changes first: on a full link only every fourth time, the fingerprints are small, and a link that's
            // always full (64 KB a second, a wall caving in) never put anything right)
            if (peers.Count == 0) return;
            if (LinkBusy() && (++busySkips & 3) != 0) return;
            if (!IsHost && !peers.Contains(HostSteam)) return;
            AliveGrounds(sumSites);
            if (sumAt >= sumList.Count)
            {
                sumList.Clear(); sumAt = 0;
                var bl = new List<int>();
                foreach (var kv in sumSites) { kv.Value.WorkedBlocks(bl); foreach (int b in bl) sumList.Add((kv.Key, b)); }
                if (sumList.Count == 0) return;
            }
            var pick = new List<(int k, int b, uint h)>();
            while (sumAt < sumList.Count && pick.Count < SumsPerSlice)
            {
                var (k, b) = sumList[sumAt++];
                // (not a block this game is changing right now: it's bound to differ till that arrives)
                if (!sumSites.TryGetValue(k, out var s) || !s.BlockOwnQuiet(b, 1f)) continue;
                pick.Add((k, b, s.BlockHash(b)));
            }
            if (pick.Count == 0) return;
            var w = Begin(MsgGroundSums);
            WriteSums(w, pick);
            GroundSumsSent += pick.Count;
            if (IsHost) Send(w, true, null); else Send(HostSteam, w, true);
        }

        static void WriteSums(BinaryWriter w, List<(int k, int b, uint h)> pick)
        {
            w.Write(pick.Count);
            foreach (var (k, b, h) in pick) { w.Write(k); w.Write(b); w.Write(h); }
        }

        void ReadGroundSums(CSteamID from, BinaryReader r)
        {
            int n = r.ReadInt32();
            var differ = new List<(int k, int b, uint h)>();
            if (IsHost)
            {
                // a friend's fingerprints: where ours differ, our squares go to them (not the same block again too soon)
                var fix = new Dictionary<int, List<int>>();
                int blocks = 0;
                float now = Time.unscaledTime;
                if (fixedAt.Count > 4096) fixedAt.Clear();
                for (int e = 0; e < n; e++)
                {
                    int k = r.ReadInt32(), b = r.ReadInt32(); uint h = r.ReadUInt32();
                    if (blocks >= FixBlocksPerReply) continue; // (the rest when they come round again)
                    var s = FPSBase.World.CountryGround.ByNet(k); // (a country piece asleep here is woken: it has the squares)
                    if (s == null || !s.NetAlive || !s.BlockValid(b) || s.BlockHash(b) == h) continue;
                    if (fixedAt.TryGetValue((from.m_SteamID, k, b), out float ft) && now - ft < FixAgainAfter) continue;
                    fixedAt[(from.m_SteamID, k, b)] = now;
                    if (!fix.TryGetValue(k, out var cells)) fix[k] = cells = new List<int>();
                    cells.AddRange(s.BlockCells(b));
                    blocks++;
                }
                foreach (var kv in fix) SendGroundFix(kv.Key, FPSBase.World.CountryGround.ByNet(kv.Key), kv.Value, from);
                GroundFixSent += blocks;
            }
            else
            {
                // the host's: where ours differ, we send ours back, and the host sends its squares
                AliveGrounds(sumSites);
                for (int e = 0; e < n; e++)
                {
                    int k = r.ReadInt32(), b = r.ReadInt32(); uint h = r.ReadUInt32();
                    if (!sumSites.TryGetValue(k, out var s) || !s.BlockValid(b)) continue;
                    uint mine = s.BlockHash(b);
                    if (mine != h) differ.Add((k, b, mine));
                }
                if (differ.Count > 0 && from == HostSteam)
                {
                    var w = Begin(MsgGroundSums);
                    WriteSums(w, differ);
                    Send(HostSteam, w, true);
                }
            }
        }

        void SendGroundFix(int k, DigSite site, List<int> cells, CSteamID to)
        {
            if (site == null) return;
            if (Dec7Spikes) { cells.RemoveAll(i => !site.CellQuiet(i, FixCellQuiet)); }
            if (cells.Count == 0) return;
            var raw = new MemoryStream(cells.Count * DigSite.NetCellBytes);
            var rw = new BinaryWriter(raw);
            foreach (int i in cells) site.WriteCell(rw, i);
            var packed = new MemoryStream();
            using (var z = new DeflateStream(packed, System.IO.Compression.CompressionLevel.Fastest, true)) z.Write(raw.GetBuffer(), 0, (int)raw.Length);
            var w = Begin(MsgGroundFix);
            w.Write(k); w.Write(cells.Count); w.Write((int)packed.Length); w.Write(packed.GetBuffer(), 0, (int)packed.Length);
            Send(to, w, true);
        }

        void ReadGroundFix(CSteamID from, BinaryReader r)
        {
            int k = r.ReadInt32();
            int n = r.ReadInt32(), len = r.ReadInt32();
            var packed = new MemoryStream(r.ReadBytes(len));
            if (IsHost || from != HostSteam) return; // (only the host's ground is the one to go by)
            var raw = new MemoryStream();
            using (var z = new DeflateStream(packed, CompressionMode.Decompress)) z.CopyTo(raw);
            raw.Position = 0;
            var site = FPSBase.World.CountryGround.ByNet(k);
            if (site == null || !site.NetAlive) return;
            GroundFixBlocksTaken += site.ReadHostFix(new BinaryReader(raw), n, Dec7Spikes ? FixCellQuiet : GroundQuiet);
        }

        // ------------------------------------------------------------------ a friend's grains or clods out of step

        readonly Dictionary<(ulong, byte), float> askedAt = new();
        /// <summary>(tests) times we asked a friend for all their grains or clods again, and times we were asked.</summary>
        public static long ResendAsks, ResendAsked;

        /// <summary>What we have of a friend's grains (1) or clods (2) isn't what they've sent: ask for it all again (not too often).</summary>
        void AskResend(CSteamID from, byte kind)
        {
            if (!Dec6Sync) return;
            float now = Time.unscaledTime;
            if (askedAt.TryGetValue((from.m_SteamID, kind), out float t) && now - t < 3f) return;
            askedAt[(from.m_SteamID, kind)] = now;
            ResendAsks++;
            var w = Begin(MsgResendAsk); w.Write(kind);
            Send(from, w, true);
        }

        static void ReadResendAsk(BinaryReader r)
        {
            byte kind = r.ReadByte();
            ResendAsked++;
            if (kind == 1) FPSBase.Grains.GrainNet.ResendAll();
            else if (kind == 2) FPSBase.Mining.DirtGrains.NetResendAll();
        }

        // ------------------------------------------------------------------ a player joining: everyone sends what their game runs

        readonly Dictionary<ulong, float> ownDue = new();

        /// <summary>A player said hello (they've just joined): the host sends the world, everyone else what their own game runs.</summary>
        void Hello(CSteamID from)
        {
            RefreshPeers(true); // (so what goes to everyone goes to them too)
            if (IsHost) SendWorldTo(from);
            else { ownDue.Remove(from.m_SteamID); SendOwnTo(from); }
        }

        /// <summary>A new player in the game and their hello never came: what our game runs goes to them anyway, a moment later.</summary>
        void OwnDueTick()
        {
            if (ownDue.Count == 0) return;
            List<ulong> due = null;
            foreach (var kv in ownDue) if (Time.unscaledTime >= kv.Value) (due ??= new List<ulong>()).Add(kv.Key);
            if (due == null) return;
            foreach (var id in due)
            {
                ownDue.Remove(id);
                var p = new CSteamID(id);
                if (!IsHost && peers.Contains(p)) SendOwnTo(p);
            }
        }

        /// <summary>(tests) whose game runs machine `id` (0: ours, or nobody's said).</summary>
        public ulong OwnerOf(int id) => owner.TryGetValue(id, out var o) ? o.m_SteamID : 0;

        /// <summary>(tests) times this game sent a newcomer what it runs.</summary>
        public static int OwnSends;

        void SendOwnTo(CSteamID to)
        {
            OwnSends++;
            // the machines and trailers we bought first (so the newcomer has them for what follows)
            foreach (var kv in spawnedListing) if (kv.Key != null && !kv.Key.NetRemote) SendSpawn(kv.Key, kv.Value, to);
            foreach (var kv in spawnedTrailers) if (kv.Key != null && !kv.Key.NetRemote) SendSpawnTrailer(kv.Key, kv.Value, to);
            // the machines this game runs: their owner (us), where they are and what's in them
            foreach (var v in VehicleBase.All)
            {
                if (v == null || v.NetRemote || v.NetId == 0) continue;
                var w = Begin(MsgClaim);
                w.Write(v.NetId); w.Write(v.Occupied);
                WriteV3(w, v.transform.position); WriteQ(w, v.transform.rotation);
                v.NetWrite(w);
                SendFirst(w, to);
            }
            SendTrailers(true, to);
            SendBlocksTo(to);
            SendAttachTo(to);
            SendNatureTo(to);
            GrainsResend(); // (our grains and clods all over again, from scratch)
        }
    }
}
