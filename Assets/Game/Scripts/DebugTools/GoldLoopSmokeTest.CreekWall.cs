using System.Collections;
using FPSBase.Mining;
using UnityEngine;

namespace FPSBase.DebugTools
{
    public partial class GoldLoopSmokeTest
    {
        /// <summary>(Dec 11 2026, "when digging into the creek wall with the excavator sometimes the dirt would get effected like a far way back
        /// from the bucket ... that i never touched") a few bites out of a creek's bank at the water: how far back from them the ground changes.</summary>
        IEnumerator CreekWallTests()
        {
            // (a creek spot with a steep bank: the steepest half metre of ground climbing out of it, on either side, a few places looked at)
            Vector3 bank = Vector3.zero, outward = Vector3.zero, dir = Vector3.forward; DigSite site = null; float steep = 0f;
            for (int spot = 0; spot < 5 && steep < 1.2f; spot++)
            {
                Vector3 p = Vector3.zero; DigSite s0 = null;
                yield return CreekSpot((a, b, c) => { p = a; dir = b; s0 = c; }, spot * 2);
                if (s0 == null) continue;
                // (anywhere in the ground round it: the steepest slope the land was made with, any way)
                for (float ox = -20f; ox <= 20f; ox += 0.5f)
                    for (float oz = -20f; oz <= 20f; oz += 0.5f)
                    {
                        Vector3 c = p + new Vector3(ox, 0f, oz);
                        if (!s0.Contains(c)) continue;
                        float y0 = s0.NativeY(c);
                        for (int k = 0; k < 8; k++)
                        {
                            Vector3 w = Quaternion.Euler(0f, k * 45f, 0f) * Vector3.forward, c2 = c + w * 0.5f;
                            if (!s0.Contains(c2)) continue;
                            float s = (s0.NativeY(c2) - y0) / 0.5f;
                            if (s > steep) { steep = s; bank = c; outward = w; site = s0; }
                        }
                    }
            }
            Check(site != null && steep > 0.8f, $"a creek with a steep bank by it ({steep:0.00} rise a metre at the steepest)");
            if (site == null) yield break;
            const float R = 10f, St = 0.25f; int n = Mathf.RoundToInt(2f * R / St) + 1;
            var before = new float[n, n];
            for (int i = 0; i < n; i++) for (int j = 0; j < n; j++) before[i, j] = site.NativeY(bank + new Vector3(-R + i * St, 0f, -R + j * St));
            // three bites into the foot of the bank, a hand under the water's edge
            for (int k = 0; k < 3; k++)
            {
                Vector3 tip = bank - outward * 0.3f + dir * (k - 1) * 0.6f; tip.y = site.NativeY(tip) - 0.2f;
                site.Dig(tip, 0.45f, 0.35f);
                for (int f = 0; f < 10; f++) yield return null;
            }
            float c0 = site.CollapsedVolume;
            for (float s = 0f; s < 15f; s += Time.deltaTime) yield return null;
            float far = 0f; int changedFar = 0, changed = 0;
            for (int i = 0; i < n; i++) for (int j = 0; j < n; j++)
                {
                    Vector3 c = bank + new Vector3(-R + i * St, 0f, -R + j * St);
                    if (Mathf.Abs(site.NativeY(c) - before[i, j]) < 0.05f) continue;
                    changed++;
                    float d = Vector3.Distance(new Vector3(c.x, 0f, c.z), new Vector3(bank.x, 0f, bank.z));
                    far = Mathf.Max(far, d); if (d > 2.5f) changedFar++;
                }
            log.AppendLine($"INFO  CREEKWALL bank at {bank} ({steep:0.00} rise a metre out), dug 3 bites at its foot: {changed} spots of ground changed, the furthest {far:0.0} m away, {changedFar} over 2.5 m away; {site.CollapsedVolume - c0:0.00} m³ caved in after ({(DigSite.OwnShape ? "new" : "old")} walls)");
            Check(changedFar < 8 && far < 4f, $"digging the foot of a creek's bank leaves the ground further back alone ({changedFar} spots over 2.5 m away, furthest {far:0.0} m)");
        }
    }
}
