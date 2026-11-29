using System.IO;
using Steamworks;
using UnityEngine;

namespace FPSBase.Net
{
    /// <summary>
    /// The river water in multiplayer (see <see cref="FPSBase.World.RiverWater.WriteNet"/>): every game sends its changed water and how
    /// much of each river gets past it every second and a half; a friend who joins gets all of it.
    /// </summary>
    public partial class NetSession
    {
        const byte MsgWater = 27;
        float waterTimer;

        void WaterTick(float dt)
        {
            if (!FPSBase.World.WorldGen.Generated || FPSBase.World.RiverWater.Instance == null) return;
            if ((waterTimer -= dt) > 0f) return;
            waterTimer = 1.5f;
            var w = Begin(MsgWater);
            FPSBase.World.RiverWater.WriteNet(w, false);
            Send(w, true, null);
        }

        void SendWaterTo(CSteamID to)
        {
            if (!FPSBase.World.WorldGen.Generated || FPSBase.World.RiverWater.Instance == null) return;
            var w = Begin(MsgWater);
            FPSBase.World.RiverWater.WriteNet(w, true);
            Send(to, w, true);
        }

        void ReadWater(CSteamID from, BinaryReader r)
        {
            try { FPSBase.World.RiverWater.ReadNet(r, from.m_SteamID); }
            catch (System.Exception e) { Debug.LogWarning($"[Net] couldn't read a friend's water: {e.Message}"); }
        }

        /// <summary>A country piece about to be put to sleep: its changes not sent yet go now (else the last moment's digging there was lost to friends).</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void HookCountrySleep()
        {
            FPSBase.World.CountryGround.BeforeSleep = (n, s) =>
            {
                if (!InSession || Instance == null || s == null) return;
                var cells = s.TakeChangedCells(false);
                if (cells.Count > 0) Instance.SendCells(n, s, cells, null);
            };
        }
    }
}
