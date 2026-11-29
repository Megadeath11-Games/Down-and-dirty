using UnityEngine;

namespace FPSBase.Mining
{
    /// <summary>The dig site's side of the grain dirt (FPSBase.Grains, Nakusp Logging's grains): where the ground starts, and grains landing in it.</summary>
    public partial class DigSite
    {
        /// <summary>World position of the ground's first point.</summary>
        public Vector3 Origin => origin;

        /// <summary>A grain of dirt at rest turns back into ground: its dirt goes into the loose layer, split over the four ground points round where it lay (one point alone stood up in a spike).</summary>
        public void GrainLand(Vector3 bottom, MaterialLoad l)
        {
            if (l.IsEmpty) return;
            float fx = (bottom.x - origin.x) / cell, fz = (bottom.z - origin.z) / cell;
            int x0 = Mathf.FloorToInt(fx), z0 = Mathf.FloorToInt(fz);
            float tx = fx - x0, tz = fz - z0;
            float w00 = (1f - tx) * (1f - tz), w10 = tx * (1f - tz), w01 = (1f - tx) * tz, w11 = tx * tz;
            softMark = true; // (clods coming to rest: the ground under a heap is redrawn a few times a second, not every frame)
            if (w00 > 1e-4f) AddLoose(x0, z0, l.Scaled(w00));
            if (w10 > 1e-4f) AddLoose(x0 + 1, z0, l.Scaled(w10));
            if (w01 > 1e-4f) AddLoose(x0, z0 + 1, l.Scaled(w01));
            if (w11 > 1e-4f) AddLoose(x0 + 1, z0 + 1, l.Scaled(w11));
            softMark = false;
        }
    }
}
