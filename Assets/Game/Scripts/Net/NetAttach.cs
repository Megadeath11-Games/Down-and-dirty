using System.Collections.Generic;
using System.IO;
using FPSBase.Vehicles;
using Steamworks;
using UnityEngine;

namespace FPSBase.Net
{
    /// <summary>
    /// (Dec 2026) Excavator buckets lying off their machines (the quick hitch's attachments, Vehicles/LooseBucket.cs) in multiplayer, as
    /// the concrete blocks are: whoever set one down or let it go off their hitch runs it and sends where it is while it moves (and
    /// straight away, reliably, when it's made or comes to rest); everyone else's copy follows. Coupled or stored on any game, it's gone
    /// on every game. The host sends every one to a friend who joins. What's on each machine's hitch and what it carries go with the
    /// machine (MiniExcavator.NetWrite).
    /// </summary>
    public partial class NetSession
    {
        const byte MsgAttach = 41;
        float attachTimer;
        readonly List<LooseBucket> attachSend = new();
        readonly Dictionary<LooseBucket, bool> attachWasMoving = new();

        void AttachTick(float dt)
        {
            // coupled or stored here: gone on everyone's game
            if (LooseBucket.NetGoneIds.Count > 0)
            {
                var g = Begin(MsgAttach);
                g.Write((byte)1); g.Write(LooseBucket.NetGoneIds.Count);
                foreach (int id in LooseBucket.NetGoneIds) g.Write(id);
                LooseBucket.NetGoneIds.Clear();
                Send(g, true, null);
            }
            if ((attachTimer -= dt) > 0f) return;
            attachTimer = 0.1f;
            attachSend.Clear();
            bool anyDirty = false;
            foreach (var b in LooseBucket.All)
            {
                if (b == null || !b.NetMine || b.Body == null) continue;
                bool moving = !b.Body.isKinematic && !b.Body.IsSleeping() && b.Body.linearVelocity.sqrMagnitude > 1e-4f;
                bool was = attachWasMoving.TryGetValue(b, out bool w) && w;
                attachWasMoving[b] = moving;
                if (b.NetDirty || moving || was) { attachSend.Add(b); if (b.NetDirty || (was && !moving)) anyDirty = true; }
            }
            if (attachWasMoving.Count > LooseBucket.All.Count + 16)
                foreach (var k in new List<LooseBucket>(attachWasMoving.Keys)) if (k == null) attachWasMoving.Remove(k);
            if (attachSend.Count == 0) return;
            SendAttachList(attachSend, anyDirty, null);
            foreach (var b in attachSend) b.NetDirty = false;
        }

        void SendAttachList(List<LooseBucket> list, bool reliable, CSteamID? to)
        {
            const int per = 30;
            for (int s = 0; s < list.Count; s += per)
            {
                int n = Mathf.Min(per, list.Count - s);
                var w = Begin(MsgAttach);
                w.Write((byte)0); w.Write(n);
                for (int i = 0; i < n; i++) LooseBucket.NetWriteOne(w, list[s + i]);
                if (to.HasValue) Send(to.Value, w, true); else Send(w, reliable, null);
            }
        }

        void ReadAttach(BinaryReader r)
        {
            byte op = r.ReadByte();
            int n = r.ReadInt32();
            for (int i = 0; i < n; i++)
            {
                if (op == 1) LooseBucket.NetGone(r.ReadInt32());
                else LooseBucket.NetReadOne(r);
            }
        }

        /// <summary>A friend joined: the loose buckets we run (the host: every one, so none go missing).</summary>
        void SendAttachTo(CSteamID to)
        {
            attachSend.Clear();
            foreach (var b in LooseBucket.All) if (b != null && (b.NetMine || IsHost)) attachSend.Add(b);
            if (attachSend.Count > 0) SendAttachList(attachSend, true, to);
        }
    }
}
