using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FPSBase.Core
{
    /// <summary>
    /// (Dec 4 2026, "players can ping on the map and that shows on the compass") A spot marked on the map (right-click it, M): it
    /// shows on everyone's map, minimap and compass with who marked it, for five minutes. One each: a new one moves yours, and
    /// right-clicking on your own takes it away.
    /// </summary>
    public static class MapPings
    {
        public struct Ping { public ulong who; public string name; public Vector2 at; public float time; public bool mine; }

        /// <summary>How long a ping stays up (seconds).</summary>
        public const float Lasts = 300f;
        public static readonly Color Mine = new Color(1f, 0.86f, 0.2f), Theirs = new Color(0.4f, 0.85f, 1f);

        static readonly List<Ping> all = new();
        /// <summary>The pings up now (yours and your friends').</summary>
        public static IReadOnlyList<Ping> All { get { all.RemoveAll(p => Time.unscaledTime - p.time > Lasts); return all; } }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Hook() { SceneManager.sceneLoaded += (_, __) => all.Clear(); } // (a new world, or back to the menu: none left over)

        /// <summary>Mark this spot (moving your last one there), or take yours away if this is within `removeWithin` metres of it.</summary>
        public static void Place(Vector2 at, float removeWithin)
        {
            int i = all.FindIndex(p => p.mine);
            if (i >= 0 && Vector2.Distance(all[i].at, at) <= removeWithin)
            {
                all.RemoveAt(i);
                FPSBase.Net.NetSession.SendPing(at, false);
                return;
            }
            if (i >= 0) all.RemoveAt(i);
            all.Add(new Ping { name = "You", at = at, time = Time.unscaledTime, mine = true });
            FPSBase.Net.NetSession.SendPing(at, true);
        }

        /// <summary>(network) a friend marked a spot (on), or took theirs away.</summary>
        public static void Receive(ulong who, string name, Vector2 at, bool on)
        {
            all.RemoveAll(p => !p.mine && p.who == who);
            if (on) all.Add(new Ping { who = who, name = name, at = at, time = Time.unscaledTime });
        }
    }
}
