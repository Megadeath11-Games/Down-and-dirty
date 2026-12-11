using System.Collections;
using System.Collections.Generic;
using FPSBase.Mining;
using FPSBase.Vehicles;
using UnityEngine;

namespace FPSBase.DebugTools
{
    public partial class GoldLoopSmokeTest
    {
        // (Dec 10 2026, "the dirt in the bed of the truck doesn't settle. it should remain clods but settle to a mound that gravity pulls it
        // down to and then freeze. with minimal slosh not like this screenshot where bits are floating etc") two bucket loads dropped into
        // a GMT400's box and a 10 t's: after a short wait every clod rests on the floor or on another clod (nothing hanging with a gap under
        // it), the heap is still, it barely moves as the truck drives off, and once the truck is out of the grain window the clods shown in
        // its box (frozen as they lay) are where the heap was, resting on each other too
        IEnumerator BedHeapTests()
        {
            var site = DigSite.Instance;
            var dealer = FindFirstObjectByType<VehicleDealer>();
            FPSBase.Grains.GrainArgs.GrainDirt = true;
            FPSBase.Grains.GrainGround.Site = site;
            var sim = FPSBase.Grains.GrainSim.Ensure();
            Check(sim != null, "bed heap: grain dirt starts");
            if (sim == null) { FPSBase.Grains.GrainArgs.GrainDirt = false; yield break; }
            float r = FPSBase.Grains.GrainSim.GrainR;
            int k = 0;
            foreach (var nm in new[] { "GMT400", "Dump Truck 10 t" })
            {
                var pf = Prefab0(dealer, nm);
                if (pf == null || pf.GetComponent<DumpPickup>() == null) { log.AppendLine($"INFO  bed heap: no {nm}"); continue; }
                Vector3 at = new Vector3(-30f + 30f * k, 0f, -40f); k++;
                at.y = site.SurfaceY(at) + 1.2f;
                var tk = Instantiate(pf, at, Quaternion.identity).GetComponent<DumpPickup>();
                tk.fuel = tk.fuelCapacity;
                for (int i = 0; i < 120; i++) yield return new WaitForFixedUpdate();
                tk.load = default;
                var vol = tk.bedVolume; var vt = vol.transform;
                sim.Center(vol.bounds.center);
                for (int i = 0; i < 10; i++) yield return new WaitForFixedUpdate();
                Check(tk.GrainBed, $"bed heap {nm}: its box is grain steel");
                if (!tk.GrainBed) { Destroy(tk.gameObject); continue; }
                // two bucket loads, each a lump of dug dirt (a loose ball, the four soils mixed) let go 1.2 m over the rim, the second
                // a little behind the first, as an excavator drops them
                Vector3 c = vol.center, sz = vol.size;
                float each = Mathf.Min(tk.capacity * 0.4f, 1.2f);
                int perLoad = Mathf.RoundToInt(each / FPSBase.Grains.GrainSim.Vg), made = 0;
                float ball = Mathf.Pow(perLoad * 8f * r * r * r * 1.3f * 3f / (4f * Mathf.PI), 1f / 3f);
                for (int load = 0; load < 2; load++)
                {
                    Vector3 mid = vt.TransformPoint(new Vector3(c.x, c.y + sz.y * 0.5f, c.z + (load == 0 ? 0.1f : -0.15f) * sz.z)) + Vector3.up * (1.2f + ball);
                    int n = 0;
                    float sp = 2.1f * r;
                    for (float x = -ball; x <= ball && n < perLoad; x += sp)
                        for (float y = -ball; y <= ball && n < perLoad; y += sp)
                            for (float z = -ball; z <= ball && n < perLoad; z += sp)
                            {
                                if (x * x + y * y + z * z > ball * ball) continue;
                                if (sim.SpawnRaw(mid + new Vector3(x, y, z), Vector3.down * 1.5f, (n * 7 + load) % 4, false, 0.1f) >= 0) { n++; made++; }
                            }
                    for (int i = 0; i < 40; i++) yield return new WaitForFixedUpdate();
                }
                // a short wait: it should be a still heap by then
                for (int i = 0; i < 150; i++) yield return new WaitForFixedUpdate();
                var gt = tk.GrainBedTool;
                List<Vector3> InBed(out int awake, out float meanV)
                {
                    sim.Snapshot(out var gp, out var gs); sim.SnapshotVel(out var gv);
                    var o = new List<Vector3>(); awake = 0; meanV = 0f;
                    Vector3 bv = tk.GetComponent<Rigidbody>().linearVelocity;
                    for (int i = 0; i < sim.HighWater; i++)
                    {
                        if ((gs[i] & 1u) == 0u) continue;
                        Vector3 l = vt.InverseTransformPoint(gp[i]) - c;
                        if (Mathf.Abs(l.x) > sz.x * 0.5f + 0.1f || Mathf.Abs(l.z) > sz.z * 0.5f + 0.1f || l.y < -sz.y * 0.5f - 0.2f || l.y > sz.y * 0.5f + 1.5f) continue;
                        o.Add(gp[i]); if ((gs[i] & 2u) == 0u) awake++; meanV += ((Vector3)gv[i] - bv).magnitude;
                    }
                    meanV /= Mathf.Max(1, o.Count);
                    return o;
                }
                var heap = InBed(out int aw, out float mv);
                string sup = Support(heap, vt, r, out int floating, out float worst);
                log.AppendLine($"INFO  bed heap {nm}: {made} grains dropped in, {heap.Count} in the box, {aw} awake, mean speed {mv:0.000} m/s; {sup}");
                Vector3 bc = vol.bounds.center;
                yield return ShotAt(bc + tk.transform.right * 2.6f + Vector3.up * 2.2f - tk.transform.forward * 1.2f, bc, $"Screenshots/bedheap_{k}_settled.png");
                Check(heap.Count > made * 0.85f, $"bed heap {nm}: the two loads land in the box ({heap.Count} of {made})");
                Check(floating <= Mathf.Max(2, heap.Count / 100), $"bed heap {nm}: settled, every clod rests on the floor or on another clod ({floating} of {heap.Count} with a gap under it over a clod's radius; worst {worst * 100f:0} cm)");
                Check(aw < heap.Count / 10 && mv < 0.05f, $"bed heap {nm}: settled, the heap is still ({aw} of {heap.Count} awake, mean speed {mv:0.000} m/s)");
                // drive off: the heap rides with the box (only a little slosh)
                var was = new Dictionary<int, Vector3>();
                {
                    sim.Snapshot(out var gp, out var gs);
                    for (int i = 0; i < sim.HighWater; i++) { if ((gs[i] & 1u) == 0u) continue; Vector3 l = vt.InverseTransformPoint(gp[i]) - c; if (Mathf.Abs(l.x) <= sz.x * 0.5f + 0.1f && Mathf.Abs(l.z) <= sz.z * 0.5f + 0.1f && l.y > -sz.y * 0.5f - 0.2f && l.y < sz.y * 0.5f + 1.5f) was[i] = vt.InverseTransformPoint(gp[i]); }
                }
                tk.TestDrive(0.6f);
                float tDrive = 0f, vMax = 0f;
                for (; tDrive < 3f; tDrive += Time.fixedDeltaTime) { yield return new WaitForFixedUpdate(); vMax = Mathf.Max(vMax, tk.GetComponent<Rigidbody>().linearVelocity.magnitude); }
                tk.TestDrive(0f); // (nobody in it: off the gas, the handbrake's on)
                for (int i = 0; i < 75; i++) yield return new WaitForFixedUpdate();
                {
                    sim.Snapshot(out var gp, out var gs); int moved = 0, gone = 0; float most = 0f;
                    foreach (var kv in was)
                    {
                        if ((gs[kv.Key] & 1u) == 0u) { gone++; continue; }
                        float d = (vt.InverseTransformPoint(gp[kv.Key]) - kv.Value).magnitude; most = Mathf.Max(most, d); if (d > 0.1f) moved++;
                    }
                    var after = InBed(out int aw2, out float mv2);
                    string sup2 = Support(after, vt, r, out int fl2, out float worst2);
                    log.AppendLine($"INFO  bed heap {nm}: drove off ({vMax * 3.6f:0} km/h) and braked: of {was.Count} clods {moved} moved over 10 cm in the box (most {most:0.00} m), {gone} gone; {aw2} awake; {sup2}");
                    Check(moved <= was.Count / 10 && gone <= was.Count / 20, $"bed heap {nm}: driving off and braking, the heap stays put in the box ({moved} of {was.Count} moved over 10 cm, {gone} gone)");
                    Check(fl2 <= Mathf.Max(2, after.Count / 100), $"bed heap {nm}: driven, every clod still rests on something ({fl2} of {after.Count} with a gap under it; worst {worst2 * 100f:0} cm)");
                }
                // out of the grain window: the clods shown as they lay, frozen, riding with the box
                tk.TestDrive(0.6f);
                Vector3 away = vol.bounds.center + new Vector3(0f, 0f, 90f); away.y = site.SurfaceY(away);
                sim.Center(away);
                for (int i = 0; i < 25; i++) yield return new WaitForFixedUpdate();
                var fr = FrozenWorld(tk);
                string sup3 = Support(fr, vt, r, out int fl3, out float worst3);
                // and the frozen clods are in the box (not shifted against it by the truck's speed)
                float outBy = 0f; foreach (var w in fr) { Vector3 l = vt.InverseTransformPoint(w) - c; outBy = Mathf.Max(outBy, Mathf.Abs(l.x) - sz.x * 0.5f, Mathf.Abs(l.z) - sz.z * 0.5f, -sz.y * 0.5f - l.y); }
                log.AppendLine($"INFO  bed heap {nm}: out of the window while driving ({tk.GetComponent<Rigidbody>().linearVelocity.magnitude * 3.6f:0} km/h): {fr.Count} clods frozen as they lay (shown {tk.FrozenShown}); {sup3}; furthest out of the box {outBy * 100f:0} cm");
                yield return ShotAt(vol.bounds.center + tk.transform.right * 2.6f + Vector3.up * 2.2f - tk.transform.forward * 1.2f, vol.bounds.center, $"Screenshots/bedheap_{k}_frozen.png", vt);
                tk.TestDrive(0f);
                Check(tk.FrozenShown && fr.Count > heap.Count * 0.85f, $"bed heap {nm}: out of the grain window, its clods are shown as they lay ({fr.Count} of {heap.Count})");
                Check(fl3 <= Mathf.Max(2, fr.Count / 100) && outBy < r, $"bed heap {nm}: the frozen clods rest on the floor or each other, inside the box ({fl3} of {fr.Count} with a gap under it, worst {worst3 * 100f:0} cm; {outBy * 100f:0} cm out of the box)");
                Destroy(tk.gameObject);
                yield return null;
                sim.ClearAll();
            }
            FPSBase.Grains.GrainArgs.GrainDirt = false;
        }

        /// <summary>The frozen load's clods in the world, where they're drawn this frame (their middles).</summary>
        static List<Vector3> FrozenWorld(DumpPickup tk)
        {
            var o = new List<Vector3>();
            FPSBase.Grains.FrozenLoads.Points(tk, o);
            return o;
        }

        /// <summary>Which clods have nothing under them: a clod is resting if it lies on the bottom layer (within a radius of the lowest
        /// clod) or has a clod under it (lower by a quarter radius) no more than a radius from touching. `up` is the box's up.</summary>
        static string Support(List<Vector3> pts, Transform box, float r, out int floating, out float worst)
        {
            floating = 0; worst = 0f;
            if (pts.Count == 0) return "no clods";
            var l = new Vector3[pts.Count]; float ymin = 1e9f, ymax = -1e9f;
            for (int i = 0; i < pts.Count; i++) { l[i] = Quaternion.Inverse(box.rotation) * (pts[i] - box.position); ymin = Mathf.Min(ymin, l[i].y); ymax = Mathf.Max(ymax, l[i].y); }
            // a grid of cells 2r wide for the neighbours
            float cs = 2f * r; var grid = new Dictionary<Vector3Int, List<int>>();
            Vector3Int Cell(Vector3 p) => new Vector3Int(Mathf.FloorToInt(p.x / cs), Mathf.FloorToInt(p.y / cs), Mathf.FloorToInt(p.z / cs));
            for (int i = 0; i < l.Length; i++) { var cc = Cell(l[i]); if (!grid.TryGetValue(cc, out var li)) grid[cc] = li = new List<int>(); li.Add(i); }
            int bottom = 0, onOthers = 0; float gapSum = 0f;
            for (int i = 0; i < l.Length; i++)
            {
                if (l[i].y - ymin < r) { bottom++; continue; }
                float best = 9f; var ci = Cell(l[i]);
                for (int dx = -2; dx <= 2; dx++) for (int dy = -2; dy <= 0; dy++) for (int dz = -2; dz <= 2; dz++)
                {
                    if (!grid.TryGetValue(ci + new Vector3Int(dx, dy, dz), out var li)) continue;
                    foreach (int j in li)
                    {
                        if (j == i || l[j].y > l[i].y - 0.25f * r) continue;
                        float g = (l[j] - l[i]).magnitude - 2f * r;
                        if (g < best) best = g;
                    }
                }
                if (best > r) { floating++; worst = Mathf.Max(worst, Mathf.Min(best, 9f)); }
                else { onOthers++; gapSum += Mathf.Max(0f, best); }
            }
            return $"{bottom} on the bottom, {onOthers} on other clods (mean gap {gapSum / Mathf.Max(1, onOthers) * 100f:0.0} cm), {floating} with nothing under them; heap {(ymax - ymin + 2f * r) * 100f:0} cm high";
        }
    }
}
