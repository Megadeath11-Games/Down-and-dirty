using System.Collections.Generic;
using UnityEngine;

namespace FPSBase.Core
{
    /// <summary>A named place shown on the compass and the map (M), and a fast-travel spot.</summary>
    public class MapMarker : MonoBehaviour
    {
        static readonly List<MapMarker> all = new();
        public static IReadOnlyList<MapMarker> All => all;

        public string label = "Place";
        public Color color = Color.white;
        [Tooltip("Can travel here from the map when on foot.")]
        public bool travel = true;
        [Tooltip("Where the player lands, relative to the marker.")]
        public Vector3 arriveOffset = new Vector3(0f, 0f, -6f);
        [Tooltip("Shown on the compass strip too (else only on the map).")]
        public bool compass = true;
        [Tooltip("Drawn as a small dot with no name on the map: what it is shows when you point at it (details).")]
        public bool dot;
        /// <summary>What the map says about it when you point at it (worked out then, so it's always current).</summary>
        public System.Func<string> details;
        /// <summary>What a click on it on the map (M) does (Dec 4 2026: a lot's dot opens its page on the phone, to buy it).</summary>
        public System.Action click;

        void OnEnable() => all.Add(this);
        void OnDisable() => all.Remove(this);
    }
}
