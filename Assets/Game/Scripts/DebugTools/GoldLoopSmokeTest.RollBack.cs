using System.Collections;
using FPSBase.Mining;
using FPSBase.Vehicles;
using UnityEngine;

namespace FPSBase.DebugTools
{
    public partial class GoldLoopSmokeTest
    {
        // (Dec 11 2026, "stop dozers and machines from free rolling down hills. if it stalls trying to climb it should not start to roll
        // backwards") a 22 t dozer set on a 36 degree concrete ramp (steeper than its slope hold alone takes) with the lever forward: it can't
        // climb it, and it doesn't slide back down; let go of the lever, it stays put. The old way, to compare. And past 40 degrees it slides
        IEnumerator RollBackTests()
        {
            var dealer = FindFirstObjectByType<VehicleDealer>();
            var pad = TestPad(new Vector3(-320f, 300f, -520f), "Rollback pad");
            var pf = Prefab0(dealer, "Medium Dozer 22 t");
            if (pf == null) { Check(false, "the dealer sells the 22 t"); yield break; }
            bool was = RealPull.NoRollBack;
            float[] slopes = { 36f, 36f, 46f };
            float[] back = new float[3], parkedBack = new float[3];
            for (int run = 0; run < 3; run++)
            {
                RealPull.On = true; RealPull.NoRollBack = run != 1;
                float sl = slopes[run];
                Vector3 foot = new Vector3(-330f + run * 14f, 300f, -520f);
                var ramp = GameObject.CreatePrimitive(PrimitiveType.Cube);
                ramp.name = "Test Ramp";
                ramp.transform.localScale = new Vector3(8f, 0.5f, 40f);
                ramp.transform.rotation = Quaternion.Euler(-sl, 0f, 0f);
                ramp.transform.position = foot + ramp.transform.forward * 20f + ramp.transform.up * -0.25f;
                Physics.SyncTransforms();
                Vector3 on = foot + ramp.transform.forward * 16f + ramp.transform.up * 1.2f;
                var m = Instantiate(pf, on, Quaternion.Euler(-sl, 0f, 0f)).GetComponent<EarthmoverBase>();
                if (m is Bulldozer bd) bd.SetBlade(0.9f);
                m.TestDrive(1f);
                for (int i = 0; i < 50; i++) yield return new WaitForFixedUpdate();
                Vector3 p0 = m.transform.position;
                for (int i = 0; i < 50 * 4; i++) yield return new WaitForFixedUpdate();
                back[run] = -Vector3.Dot(m.transform.position - p0, ramp.transform.forward);
                m.TestDrive(0f);
                Vector3 p1 = m.transform.position;
                for (int i = 0; i < 50 * 4; i++) yield return new WaitForFixedUpdate();
                parkedBack[run] = -Vector3.Dot(m.transform.position - p1, ramp.transform.forward);
                log.AppendLine($"INFO  rollback: 22 t set on a {sl:0}° concrete ramp ({(run == 1 ? "OLD" : "now")}), lever forward: {back[run]:0.00} m back down in 4 s (- = up it), let go {parkedBack[run]:0.00} m more; tilt {Vector3.Angle(m.transform.up, Vector3.up):0}°; held {RealPull.RolledBackHeld} steps so far");
                Destroy(m.gameObject); Destroy(ramp);
                yield return null;
            }
            Check(back[0] < 0.2f, $"stalled on a 36° climb with the lever forward, the 22 t doesn't roll back ({back[0]:0.00} m in 4 s; the old way {back[1]:0.00} m)");
            Check(parkedBack[0] < 0.2f, $"let go of on the 36° climb, it stays put ({parkedBack[0]:0.00} m; the old way {parkedBack[1]:0.00} m)");
            Check(back[2] > 0.5f, $"on a 46° slope, steeper than it's held on, it still slides back ({back[2]:0.00} m)");
            RealPull.NoRollBack = was;
            Destroy(pad);
        }
    }
}
