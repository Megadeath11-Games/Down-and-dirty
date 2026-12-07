using System.IO;
using Steamworks;
using UnityEngine;

namespace FPSBase.Net
{
    /// <summary>
    /// The dirt in flight and in the buckets, clod for clod, in multiplayer (see <see cref="FPSBase.Grains.GrainNet"/> and
    /// <see cref="FPSBase.Mining.DirtGrains.NetWrite"/>): fifteen times a second each game sends what's changed in its own grains and clods.
    /// </summary>
    public partial class NetSession
    {
        const byte MsgGrains = 28, MsgClods = 29;
        float grainTimer;

        void GrainsTick(float dt)
        {
            if ((grainTimer -= dt) > 0f) return;
            grainTimer = 1f / 15f;
            // (the link backed up: the ground goes first, the clods catch up once it's through. What hasn't gone is
            // still to go: only what's sent is remembered as sent)
            // (Dec 7 2026, "peoples buckets are full") but not the grains in the buckets for more than a moment: held back the whole time the
            // link was full (walls caving, a dozer working), a friend's bucket that had been emptied was drawn full on the others' games
            // for seconds. Now they wait at most GrainsMaxHold and go ahead of the queued ground, every one of them that way (they're
            // only the changes since the last: one overtaking another would undo it)
            bool busy = LinkBusy();
            if (Dec7Grains)
            {
                if (busy && Time.unscaledTime - grainsSentAt < GrainsMaxHold) GrainsHeldBack++;
                else
                {
                    var wg = Begin(MsgGrains);
                    if (FPSBase.Grains.GrainNet.Write(wg)) { GrainBytesOut += wg.BaseStream.Length; SendFirst(wg, null); if (busy) GrainsWentAhead++; }
                    grainsSentAt = Time.unscaledTime;
                }
                if (busy) return;
            }
            else if (busy) { GrainsHeldBack++; return; }
            var w = Begin(MsgGrains);
            if (!Dec7Grains && FPSBase.Grains.GrainNet.Write(w)) { GrainBytesOut += w.BaseStream.Length; Send(w, true, null); }
            var wc = Begin(MsgClods);
            if (FPSBase.Mining.DirtGrains.NetWrite(wc)) { GrainBytesOut += wc.BaseStream.Length; Send(wc, true, null); }
        }

        /// <summary>false: the bucket grains wait for a full link like the clods (the way before Dec 7 2026, tests).</summary>
        public static bool Dec7Grains = true;
        /// <summary>The longest the bucket grains wait for a full link (seconds).</summary>
        public static float GrainsMaxHold = 0.4f;
        float grainsSentAt = -9f;
        /// <summary>(tests) times the bucket grains went ahead of a full link.</summary>
        public static long GrainsWentAhead;

        /// <summary>(tests) times the clods waited for a full link.</summary>
        public static long GrainsHeldBack;
        /// <summary>(tests) bytes of grains and clods sent.</summary>
        public static long GrainBytesOut;

        /// <summary>
        /// Messages are waiting to go to a friend (ours, or Steam's own queue more than about a fifth of a second deep):
        /// adding the clods' stream then only makes everything later, the ground with it.
        /// </summary>
        bool LinkBusy()
        {
            foreach (var q in backlog.Values) if (q.Count > 0) return true;
            if (lan != null) { foreach (var p in peers) if (lan.QueuedMs(p.m_SteamID) > 200.0) return true; return false; } // (the test link: as Steam's, a fifth of a second waiting)
            foreach (var p in peers)
            {
                var id = new SteamNetworkingIdentity(); id.SetSteamID(p);
                try
                {
                    SteamNetworkingMessages.GetSessionConnectionInfo(ref id, out _, out SteamNetConnectionRealTimeStatus_t st);
                    if (st.m_cbPendingReliable > 96 * 1024) return true;
                    if (st.m_nSendRateBytesPerSecond > 0 && st.m_cbPendingReliable > st.m_nSendRateBytesPerSecond / 5) return true;
                }
                catch { }
            }
            return false;
        }

        /// <summary>A friend joined: all our grains and clods again (they've none of them yet).</summary>
        static void GrainsResend() { FPSBase.Grains.GrainNet.ResendAll(); FPSBase.Mining.DirtGrains.NetResendAll(); }

        void ReadGrains(CSteamID from, BinaryReader r)
        {
            try { if (!FPSBase.Grains.GrainNet.Read(r, from.m_SteamID)) AskResend(from, 1); }
            catch (System.Exception e) { Debug.LogWarning($"[Net] couldn't read a friend's grains: {e.Message}"); }
        }

        void ReadClods(CSteamID from, BinaryReader r)
        {
            try { if (!FPSBase.Mining.DirtGrains.NetRead(r, from.m_SteamID)) AskResend(from, 2); }
            catch (System.Exception e) { Debug.LogWarning($"[Net] couldn't read a friend's clods: {e.Message}"); }
        }

        static void GrainsForget(CSteamID p) { FPSBase.Grains.GrainNet.Forget(p.m_SteamID); FPSBase.Mining.DirtGrains.NetForget(p.m_SteamID); }
        static void GrainsForgetAll() { FPSBase.Grains.GrainNet.ForgetAll(); FPSBase.Mining.DirtGrains.NetForgetAll(); }
    }
}
