using System.IO;
using Steamworks;
using UnityEngine;

namespace FPSBase.Net
{
    /// <summary>A spot marked on the map (<see cref="FPSBase.Core.MapPings"/>): sent to everyone in the session.</summary>
    public partial class NetSession
    {
        const byte MsgPing = 31;

        /// <summary>Tell everyone about my map ping (on), or that I took it away.</summary>
        public static void SendPing(Vector2 at, bool on)
        {
            if (Instance == null || !InSession) return;
            var w = Begin(MsgPing);
            w.Write(on); w.Write(at.x); w.Write(at.y);
            Instance.Send(w, true, null);
        }

        void ReadPing(CSteamID from, BinaryReader r)
        {
            bool on = r.ReadBoolean();
            var at = new Vector2(r.ReadSingle(), r.ReadSingle());
            if (!float.IsFinite(at.x) || !float.IsFinite(at.y)) return;
            string name = NameOf(from);
            FPSBase.Core.MapPings.Receive(from.m_SteamID, name, at, on);
            if (on) AddChat(name, "marked a spot on the map", false);
        }
    }
}
