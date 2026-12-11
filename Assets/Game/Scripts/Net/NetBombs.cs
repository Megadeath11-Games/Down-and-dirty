using System.Collections.Generic;
using System.IO;
using FPSBase.World;
using Steamworks;
using UnityEngine;

namespace FPSBase.Net
{
    /// <summary>
    /// (Dec 10 2026) Sticky charges with friends: one thrown flies the same on their game, is put where it stuck (on the machine it
    /// stuck to), and goes off when it goes off on ours: their flash, bang and shove for their own players and machines. The crater
    /// and the rocks come to them as any ground and rocks do (ours broke them); where charges went off (the hard standing broken) is
    /// sent with it, and the whole list to a friend who joins. A friend holding one is shown with it in their hand.
    /// </summary>
    public partial class NetSession
    {
        const byte MsgBomb = 44;
        const byte BombThrown = 1, BombStuck = 2, BombWent = 3, BombList = 4;

        void HookBombs()
        {
            StickyCharge.NetThrown = (id, from, v) =>
            {
                if (!InSession) return;
                var w = Begin(MsgBomb); w.Write(BombThrown); w.Write(id); WriteV3(w, from); WriteV3(w, v);
                Send(w, true, null);
            };
            StickyCharge.NetStuck = (id, p, q, n, machine, lp, lq) =>
            {
                if (!InSession) return;
                var w = Begin(MsgBomb); w.Write(BombStuck); w.Write(id); WriteV3(w, p); WriteQ(w, q); WriteV3(w, n);
                w.Write(machine); WriteV3(w, lp); WriteQ(w, lq);
                Send(w, true, null);
            };
            StickyCharge.NetBlast = (id, p, n) =>
            {
                if (!InSession) return;
                var w = Begin(MsgBomb); w.Write(BombWent); w.Write(id); WriteV3(w, p); WriteV3(w, n);
                Send(w, true, null);
            };
        }

        /// <summary>A friend joining: every place a charge went off here.</summary>
        void SendBlastsTo(CSteamID to)
        {
            var w = Begin(MsgBomb); w.Write(BombList);
            var l = FPSBase.Mining.DigSite.Blasted;
            w.Write(l.Count);
            foreach (var v in l) { w.Write(v.x); w.Write(v.y); w.Write(v.z); w.Write(v.w); }
            Send(to, w, true);
        }

        static bool Finite(Vector3 v) => float.IsFinite(v.x) && float.IsFinite(v.y) && float.IsFinite(v.z);

        void ReadBomb(BinaryReader r)
        {
            byte kind = r.ReadByte();
            switch (kind)
            {
                case BombThrown:
                {
                    int id = r.ReadInt32(); var from = ReadV3(r); var v = ReadV3(r);
                    if (Finite(from) && Finite(v)) StickyCharge.NetThrow(id, from, v);
                    break;
                }
                case BombStuck:
                {
                    int id = r.ReadInt32(); var p = ReadV3(r); var q = ReadQ(r); var n = ReadV3(r);
                    int machine = r.ReadInt32(); var lp = ReadV3(r); var lq = ReadQ(r);
                    if (!Finite(p) || !Finite(n)) break;
                    var veh = machine != 0 ? Find(machine) : null;
                    // (the part of the machine it stuck to: its body, as on their game)
                    Transform on = null;
                    if (veh != null) { var body = veh.GetComponent<Rigidbody>(); on = body != null ? body.transform : veh.transform; }
                    StickyCharge.NetStick(id, p, q, n, on, lp, lq);
                    break;
                }
                case BombWent:
                {
                    int id = r.ReadInt32(); var p = ReadV3(r); var n = ReadV3(r);
                    if (Finite(p) && Finite(n)) StickyCharge.NetGoOff(id, p, n);
                    break;
                }
                case BombList:
                {
                    int c = r.ReadInt32();
                    if (c < 0 || c > 100000) break;
                    FPSBase.Mining.DigSite.Blasted.Clear();
                    for (int i = 0; i < c; i++) FPSBase.Mining.DigSite.Blasted.Add(new Vector4(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle()));
                    FPSBase.Mining.DigSite.ApplyBlastedAll();
                    break;
                }
            }
        }

        // ------------------------------------------------------------------ a friend holding one

        readonly Dictionary<Avatar, GameObject> heldBombs = new();
        readonly HashSet<Avatar> bombOut = new();
        /// <summary>(tests) the other players shown holding a sticky charge.</summary>
        public int AvatarsHoldingBomb { get { int n = 0; foreach (var kv in heldBombs) if (kv.Value != null && kv.Value.activeSelf) n++; return n; } }

        /// <summary>Our hands byte: bit 4, a charge out.</summary>
        static int BombHands() => FPSBase.Player.StickyBomb.Local != null && FPSBase.Player.StickyBomb.Local.Out ? 4 : 0;

        void ReadBombHands(Avatar a, byte hands) { if ((hands & 4) != 0) bombOut.Add(a); else bombOut.Remove(a); }

        void ShowHeldBomb(Avatar a, bool onFoot)
        {
            bool show = onFoot && bombOut.Contains(a) && a.root != null;
            heldBombs.TryGetValue(a, out var g);
            if (show && g == null)
            {
                g = new GameObject("Sticky charge (held)");
                g.transform.SetParent(a.root.transform, false);
                g.transform.localPosition = new Vector3(0.3f, 1.02f, 0.32f);
                g.transform.localRotation = Quaternion.Euler(-60f, -15f, 0f);
                StickyCharge.BuildModel(g.transform);
                heldBombs[a] = g;
            }
            if (g != null && g.activeSelf != show) g.SetActive(show);
        }
    }
}
