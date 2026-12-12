using System.Collections;
using System.Collections.Generic;
using FPSBase.Mining;
using FPSBase.Vehicles;
using UnityEngine;

namespace FPSBase.DebugTools
{
    public partial class GoldLoopSmokeTest
    {
        // (Dec 11 2026, "im stilll getting the clod spikes", a picture of a column of clods standing metres up beside the 22 t's blade)
        // the 22 t pushes a big pile of loose dirt for 12 s: how high the clods stand above the ground under them, frame by frame (only
        // ones moving slowly: lying or stacked, not flying), and the most stacked on top of each other
        IEnumerator ClodTowerTests()
        {
            var site = DigSite.Instance;
            var dealer = FindFirstObjectByType<VehicleDealer>();
            var pf = Prefab0(dealer, "Medium Dozer 22 t");
            if (pf == null || site == null) { Check(false, "the 22 t and the dig ground"); yield break; }
            Vector3 st = new Vector3(20f, 0f, -160f); st.y = site.SurfaceY(st);
            var d = Instantiate(pf, st + Vector3.up * 0.4f, Quaternion.identity).GetComponent<Bulldozer>();
            d.fuel = d.fuelCapacity; d.SetBlade(0.3f);
            for (int i = 0; i < 100; i++) yield return new WaitForFixedUpdate();
            float w = d.bladeWidth;
            Vector3 pc = d.bladeEdge.position + Vector3.forward * 3f;
            for (int i = 0; i < 9; i++) { Vector3 q = pc + new Vector3((i % 3 - 1) * w * 0.3f, 0f, (i / 3) * 1.5f); q.y = site.SurfaceY(q); site.Deposit(q, MaterialLoad.Mix(d.heapCapacity * 0.45f, 0f, 0f, 0f, 0f), w * 0.4f); }
            site.SettleNow();
            yield return null;
            var snap = new List<(Vector3 born, Vector3 p, Vector3 v, bool pushed, int how)>();
            var hs = new List<float>(); float worst = 0f; string worstWhere = ""; int frames = 0, most = 0;
            d.TestDrive(1f); d.SetBlade(-0.05f);
            for (float t = 0f; t < 12f; t += Time.deltaTime)
            {
                if (Mathf.Abs(d.ForwardSpeed) <= 0.05f && !Bulldozer.TestAsDriven) d.Work(d.ForwardSpeed, Time.deltaTime);
                yield return null; frames++;
                if (frames % 2 != 0) continue;
                DirtGrains.TestSnapshot(snap);
                most = Mathf.Max(most, snap.Count);
                float hi = 0f; Vector3 at = default;
                foreach (var c in snap)
                {
                    if (c.v.sqrMagnitude > 1.5f * 1.5f) continue; // (flying: not stacked)
                    var s = DigSite.At(c.p); if (s == null || !s.Contains(c.p)) continue;
                    float h = c.p.y - s.SurfaceY(c.p);
                    if (h > hi) { hi = h; at = c.p; }
                }
                hs.Add(hi);
                if (hi > worst) { worst = hi; worstWhere = $"{at - d.bladeEdge.position:0.0} from the blade's edge at {t:0.0} s"; }
            }
            d.TestDrive(0f);
            hs.Sort();
            float p99 = hs.Count > 0 ? hs[Mathf.Clamp(Mathf.CeilToInt(hs.Count * 0.99f) - 1, 0, hs.Count - 1)] : 0f, med = hs.Count > 0 ? hs[hs.Count / 2] : 0f;
            log.AppendLine($"INFO  clod tower ({(DirtGrains.BumpBehind ? "now" : "OLD_CLODS")}): the 22 t pushed {Vector3.Distance(st, d.transform.position):0.0} m; up to {most} clods; the highest lying clod above the ground under it: median {med:0.00} m, 1 in 100 {p99:0.00} m, worst {worst:0.00} m ({worstWhere})");
            Check(worst < 2.5f, $"clods pushed by the 22 t don't stack up into a column (highest lying clod {worst:0.00} m over the ground, 1 in 100 frames {p99:0.00} m)");
            Destroy(d.gameObject);
            DirtGrains.ClearAll();
        }
    }
}
