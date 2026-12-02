using System.Collections.Generic;
using System.IO;
using FPSBase.Mining;
using FPSBase.Vehicles;
using FPSBase.World;
using Steamworks;
using UnityEngine;

namespace FPSBase.Net
{
    /// <summary>
    /// Rocks and trees in multiplayer. Each rock, and each fallen tree, is run by one player's game: whoever dug it
    /// out, dumped it or felled it, and after that whoever's machine last came up to it while it lay still. That
    /// game moves it by physics and sends where it is while it moves (and once more, reliably, when it comes to
    /// rest); on everyone else's game it's a copy that follows. A standing tree being pushed is pushed on the
    /// pusher's game, which sends how far it leans. The ground they tear up and dent goes out as ground.
    /// A friend joining gets the host's rocks and trees (theirs go first).
    /// </summary>
    public partial class NetSession
    {
        const byte MsgRocks = 22, MsgRockGone = 23, MsgTrees = 24, MsgRockBook = 30;
        float natureTimer, claimTimer;
        // (a friend's game: nothing of ours is sent till the host's rocks and trees are here)
        bool rocksSynced, treesSynced;
        readonly HashSet<int> rocksGone = new();
        readonly List<Boulder> rockSend = new();
        readonly List<KnockTree> treeSend = new();
        readonly Dictionary<VehicleBase, Collider[]> machineCols = new();

        void HookNature()
        {
            Boulder.NetFollower = () => InSession && !IsHost;
            KnockTree.NetFollower = () => InSession && !IsHost;
            Boulder.NetGone = b =>
            {
                if (b == null || b.NetId == 0) return;
                rocksGone.Add(b.NetId);
                if (!InSession) return;
                var w = Begin(MsgRockGone); w.Write(1); w.Write(b.NetId);
                Send(w, true, null);
            };
        }

        void ResetNature()
        {
            rocksSynced = treesSynced = false;
            rocksGone.Clear();
            machineCols.Clear();
        }

        bool NatureSynced(bool trees) => IsHost || (trees ? treesSynced : rocksSynced);

        // ------------------------------------------------------------------ every frame

        void NatureTick(float dt)
        {
            Boulder.NetMe = KnockTree.NetMe = MyId;
            if ((claimTimer -= dt) <= 0f) { claimTimer = 0.05f; ClaimNear(); }
            if ((natureTimer -= dt) > 0f) return;
            natureTimer = 0.1f;
            if (NatureSynced(false)) SendRockUpdates();
            if (NatureSynced(true)) SendTreeUpdates();
        }

        /// <summary>Our machine coming up to a rock or a fallen tree a friend's game runs (lying still there): ours now.</summary>
        void ClaimNear()
        {
            foreach (var v in VehicleBase.All)
            {
                if (v == null || v.NetRemote || !v.Occupied) continue;
                if (!machineCols.TryGetValue(v, out var cols) || cols == null) machineCols[v] = cols = v.GetComponentsInChildren<Collider>();
                bool any = false; Bounds box = default;
                foreach (var c in cols)
                {
                    if (c == null || !c.enabled || c.isTrigger || !c.gameObject.activeInHierarchy) continue;
                    if (!any) { box = c.bounds; any = true; } else box.Encapsulate(c.bounds);
                }
                if (!any) continue;
                foreach (var b in Boulder.All)
                {
                    if (b == null || b.NetMine || b.NetBusy || b.NetHeldThere) continue;
                    var e = box; e.Expand(2f * (b.radius + 1.2f));
                    if (e.Contains(b.transform.position)) b.Claim();
                }
                foreach (var t in KnockTree.All)
                    if (t != null && t.Down && !t.NetMine && !t.NetBusy && t.NetNear(box, 1.2f)) t.Claim();
            }
        }

        // ------------------------------------------------------------------ rocks

        void SendRockUpdates()
        {
            rockSend.Clear();
            bool reliable = false;
            foreach (var b in Boulder.All)
            {
                if (b == null || !b.NetMine) continue;
                var tr = b.transform;
                bool moving = (tr.position - b.NetSentP).sqrMagnitude > 1e-4f || Quaternion.Angle(tr.rotation, b.NetSentQ) > 0.5f;
                bool was = b.NetWasMoving;
                b.NetWasMoving = moving;
                if (b.NetDirty || moving || was)
                {
                    rockSend.Add(b);
                    if (b.NetDirty || (was && !moving)) reliable = true;
                }
            }
            if (rockSend.Count == 0) return;
            SendRockList(rockSend, 0, reliable, null);
            foreach (var b in rockSend) { b.NetDirty = false; b.NetSentP = b.transform.position; b.NetSentQ = b.transform.rotation; }
        }

        /// <summary>mode 0: updates; 1: the host's rocks for a friend joining (theirs go first), 2: more of them.</summary>
        void SendRockList(List<Boulder> list, byte mode, bool reliable, CSteamID? to)
        {
            const int per = 40;
            for (int s = 0; s < list.Count || (s == 0 && mode == 1); s += per)
            {
                int n = Mathf.Min(per, list.Count - s);
                var w = Begin(MsgRocks);
                w.Write(s == 0 ? mode : (byte)(mode == 1 ? 2 : mode));
                w.Write(n);
                for (int i = 0; i < n; i++) WriteRock(w, list[s + i]);
                if (to.HasValue) Send(to.Value, w, true); else Send(w, reliable, null);
                if (n == 0) break;
            }
        }

        void WriteRock(BinaryWriter w, Boulder b)
        {
            w.Write(b.NetId); w.Write(b.NetSeq); w.Write(b.NetMine ? MyId : b.NetOwner);
            byte f = 0;
            if (b.embedded) f |= 1;
            if (b.Held || b.NetHeldThere) f |= 2;
            if (b.Bedded) f |= 4;
            if (b.IsScattered) f |= 8;
            w.Write(f);
            WriteV3(w, b.transform.position); WriteQ(w, b.transform.rotation);
            w.Write(b.radius); WriteV3(w, b.Squash); w.Write((byte)b.Variant); w.Write(b.BuriedIndex);
        }

        void ReadRocks(CSteamID from, BinaryReader r)
        {
            byte mode = r.ReadByte();
            int n = r.ReadInt32();
            if (mode == 1 && !IsHost)
            {
                // the host's rocks: ours go (every game put its own about at load)
                Boulder.NetClearAll();
                rocksGone.Clear();
                rocksSynced = true;
            }
            var byId = new Dictionary<int, Boulder>();
            foreach (var o in Boulder.All) if (o != null) byId[o.NetId] = o;
            for (int i = 0; i < n; i++)
            {
                int id = r.ReadInt32(); int seq = r.ReadInt32(); ulong owner = r.ReadUInt64();
                byte f = r.ReadByte();
                Vector3 p = ReadV3(r); Quaternion q = ReadQ(r);
                float radius = r.ReadSingle(); Vector3 squash = ReadV3(r); int variant = r.ReadByte(); int buried = r.ReadInt32();
                if (rocksGone.Contains(id) || owner == MyId && mode == 0) continue;
                bool emb = (f & 1) != 0, held = (f & 2) != 0, bedded = (f & 4) != 0, scat = (f & 8) != 0;
                if (!byId.TryGetValue(id, out var b) || b == null)
                {
                    b = Boulder.NetMake(id, p, q, radius, squash, variant, emb, scat, seq, owner);
                    byId[id] = b;
                }
                else
                {
                    if (seq < b.NetSeq) continue;                                   // an old update from whoever ran it before
                    if (b.NetMine && seq == b.NetSeq && owner <= MyId) continue;     // (taken at the same moment: the higher id keeps it)
                    b.NetSetRemote(seq, owner);
                }
                b.NetApply(p, q, emb, held, bedded);
                if (buried >= 0) DigSite.At(p)?.NetExposed(buried);
            }
        }

        void ReadRockGone(BinaryReader r)
        {
            int n = r.ReadInt32();
            var ids = new HashSet<int>();
            for (int i = 0; i < n; i++) { int id = r.ReadInt32(); ids.Add(id); rocksGone.Add(id); }
            foreach (var b in new List<Boulder>(Boulder.All)) if (b != null && ids.Contains(b.NetId)) b.NetRemove();
            foreach (int id in ids) if (id < 0 && !FPSBase.World.RiverWater.IsBedStone(id)) CountryNature.RockGone(id); // (one we'd drawn again)
        }

        /// <summary>(Dec 2026) The host's game: where its country rocks have been moved to, which are loose, which are gone.</summary>
        void ReadRockBook(BinaryReader r)
        {
            if (IsHost) return;
            CountryNature.Read(r);
        }

        // ------------------------------------------------------------------ trees

        void SendTreeUpdates()
        {
            treeSend.Clear();
            bool reliable = false;
            foreach (var t in KnockTree.All)
            {
                if (t == null || t.index < 0) continue;
                if (!t.Down) { if (t.NetLeanDirty) { treeSend.Add(t); reliable = true; } continue; }
                if (!t.NetMine) continue;
                bool moving = t.NetMoving || (t.transform.position - t.NetSentP).sqrMagnitude > 1e-4f;
                bool was = t.NetWasMoving;
                t.NetWasMoving = moving;
                if (t.NetDirty || moving || was)
                {
                    treeSend.Add(t);
                    if (t.NetDirty || (was && !moving)) reliable = true;
                }
            }
            if (treeSend.Count == 0) return;
            const int per = 12;
            for (int s = 0; s < treeSend.Count; s += per)
            {
                int n = Mathf.Min(per, treeSend.Count - s);
                var w = Begin(MsgTrees);
                w.Write((byte)0); w.Write(n);
                for (int i = 0; i < n; i++) WriteTree(w, treeSend[s + i]);
                Send(w, reliable, null);
            }
            foreach (var t in treeSend) { t.NetDirty = false; t.NetLeanDirty = false; t.NetSentP = t.transform.position; }
        }

        void WriteTree(BinaryWriter w, KnockTree t)
        {
            w.Write(t.index);
            if (!t.Down) { w.Write((byte)0); t.NetWriteLean(w); return; }
            w.Write((byte)1); w.Write(t.NetSeq); w.Write(t.NetMine ? MyId : t.NetOwner);
            t.NetWriteDown(w);
        }

        void ReadTrees(CSteamID from, BinaryReader r)
        {
            byte mode = r.ReadByte();
            if (mode == 1)
            {
                if (IsHost) return;
                KnockTree.NetReadWorld(r);
                treesSynced = true;
                return;
            }
            int n = r.ReadInt32();
            var byIndex = new Dictionary<int, KnockTree>();
            foreach (var t in KnockTree.All) if (t != null && t.index >= 0) byIndex[t.index] = t;
            for (int i = 0; i < n; i++)
            {
                int ix = r.ReadInt32(); byte kind = r.ReadByte();
                byIndex.TryGetValue(ix, out var t);
                if (t == null && ix >= FPSBase.World.CountryNature.TreeIndexBase) { t = FPSBase.World.CountryNature.TreeFor(ix); if (t != null) byIndex[ix] = t; } // (a country tree we've not come near)
                if (kind == 0)
                {
                    if (t != null) t.NetReadLean(r); else { ReadV3(r); ReadV3(r); }
                    continue;
                }
                int seq = r.ReadInt32(); ulong owner = r.ReadUInt64();
                bool take = t != null && owner != MyId;
                if (take && t.Down)
                {
                    if (seq < t.NetSeq) take = false;
                    else if (t.NetMine && seq == t.NetSeq && owner <= MyId) take = false;
                }
                if (!take) { KnockTree.SkipDown(r); continue; }
                if (!t.Down) t.NetFall(seq, owner); else t.NetSetRemote(seq, owner);
                t.NetReadDown(r);
            }
        }

        // ------------------------------------------------------------------ a friend joining, leaving

        /// <summary>A friend joined: the host sends every rock and tree; everyone else the ones their game runs.</summary>
        void SendNatureTo(CSteamID to)
        {
            rockSend.Clear();
            foreach (var b in Boulder.All) if (b != null && (IsHost || b.NetMine)) rockSend.Add(b);
            // (Dec 2026) where the country's rocks lie first (the ones drawn far off too), then the real ones
            if (IsHost) { var wb = Begin(MsgRockBook); CountryNature.Write(wb); Send(to, wb, true); }
            if (IsHost) SendRockList(rockSend, 1, true, to);
            else if (rockSend.Count > 0) SendRockList(rockSend, 0, true, to);
            if (IsHost)
            {
                var w = Begin(MsgTrees); w.Write((byte)1);
                KnockTree.NetWriteWorld(w, MyId);
                Send(to, w, true);
            }
            else
            {
                treeSend.Clear();
                foreach (var t in KnockTree.All) if (t != null && t.index >= 0 && t.Down && t.NetMine) treeSend.Add(t);
                if (treeSend.Count > 0)
                {
                    var w = Begin(MsgTrees); w.Write((byte)0); w.Write(treeSend.Count);
                    foreach (var t in treeSend) WriteTree(w, t);
                    Send(to, w, true);
                }
            }
        }

        /// <summary>A friend left: the rocks and trees their game ran are the host's now.</summary>
        void NaturePeerLeft(CSteamID p)
        {
            foreach (var b in Boulder.All)
                if (b != null && !b.NetMine && b.NetOwner == p.m_SteamID) { if (IsHost) b.Claim(); else b.NetOwner = HostSteam.m_SteamID; }
            foreach (var t in KnockTree.All)
                if (t != null && t.Down && !t.NetMine && t.NetOwner == p.m_SteamID) { if (IsHost) t.Claim(); else t.NetOwner = HostSteam.m_SteamID; }
        }

        /// <summary>Out of the game: every rock and tree runs on this game again.</summary>
        void NatureAllMine()
        {
            foreach (var b in Boulder.All) if (b != null && !b.NetMine) b.Claim();
            foreach (var t in KnockTree.All) if (t != null && !t.NetMine) t.Claim();
            ResetNature();
        }
    }
}
