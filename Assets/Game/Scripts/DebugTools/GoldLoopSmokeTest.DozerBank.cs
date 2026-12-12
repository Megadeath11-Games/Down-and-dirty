using System.Collections;
using System.Collections.Generic;
using FPSBase.Mining;
using FPSBase.Vehicles;
using UnityEngine;

namespace FPSBase.DebugTools
{
    public partial class GoldLoopSmokeTest
    {
        /// <summary>(Dec 10 2026, "still when dozing i keep getting spikes and the dirt spawns at the top of the blade on the 66.5ton"; the user's
        /// pictures: a column of dirt metres tall at a river's bank where the 66.5 t pushed dirt off it) the 66.5 t dozing off a river bank, out in
        /// the country: the ground round the blade looked at every frame for dirt standing up in a spike, and the clods for any made up over the blade.</summary>
        static int bankRun;
        IEnumerator DozerBankTests()
        {
            var dealer = FindFirstObjectByType<VehicleDealer>();
            GameObject pf = null;
            foreach (var l in dealer.listings) if (l.prefab != null && l.name.StartsWith("Mining Dozer 66.5")) pf = l.prefab;
            Check(pf != null, "the 66.5 t dozer");
            if (pf == null) yield break;
            var ms = FPSBase.World.MapSettings.Default; ms.seed = 4242; ms.hills = 0.7f; ms.cliffs = 0.4f; ms.mountains = 0.8f; ms.rivers = 3;
            FPSBase.World.WorldGen.Generate(ms);
            yield return null;
            var cam = Camera.main != null ? Camera.main : TuftRenderer.ActiveCamera();
            var player = cam != null ? cam.GetComponentInParent<FPSBase.Player.SourceMovement>() : null;
            if (player != null) { player.enabled = false; var pl = player.GetComponent<FPSBase.Player.PlayerLook>(); if (pl != null) pl.enabled = false; }
            var vcam = cam != null ? cam.GetComponent<VehicleCamera>() : null; if (vcam != null) vcam.enabled = false;
            FPSBase.World.RiverWater.EnsureRunning();
            var gb = FPSBase.World.WorldGen.Bounds;
            Vector3 at = Vector3.zero, dir = Vector3.forward; bool found = false;
            foreach (float maxAng in new[] { 15f, 30f, 60f })
                foreach (var rv in FPSBase.World.WorldGen.Rivers)
                {
                    if (rv.creek || found) continue;
                    float step = rv.path.Count > 1 ? Mathf.Max(0.5f, Vector3.Distance(rv.path[0], rv.path[1])) : 4f;
                    int k = Mathf.Max(2, Mathf.RoundToInt(25f / step));
                    for (int j = 2 * k; j < rv.path.Count - 6 * k && !found; j += k)
                    {
                        var q = rv.path[j];
                        if (q.x < gb.xMin + 120f || q.x > gb.xMax - 120f || q.z < gb.yMin + 120f || q.z > gb.yMax - 120f) continue;
                        Vector3 a = rv.path[j + k] - q, b = rv.path[j + 3 * k] - rv.path[j + k]; a.y = b.y = 0f;
                        if (Vector3.Angle(a, b) > maxAng) continue;
                        at = q; dir = a.normalized; found = true;
                    }
                }
            Check(found, "a straight stretch of river");
            if (!found) yield break;
            at += dir * (24f * bankRun); bankRun++;
            Vector3 across = Vector3.Cross(Vector3.up, dir);
            // on the bank: dry ground 9 m back from the water's edge, facing the river
            Vector3 bank = at; float edgeO = 0f;
            for (float o = 1f; o < 60f; o += 0.5f) { var q = at + across * o; if (FPSBase.World.WorldGen.WaterEdge(q.x, q.z) > 0f && edgeO == 0f) edgeO = o; if (FPSBase.World.WorldGen.WaterEdge(q.x, q.z) > 9f) { bank = q; break; } }
            Vector3 edge = at + across * edgeO;
            for (int i = 0; i < 80; i++) { FPSBase.World.CountryGround.Step(bank); if (cam != null) cam.transform.SetPositionAndRotation(bank + Vector3.up * 12f + across * 10f, Quaternion.LookRotation(-across * 10f - Vector3.up * 12f)); yield return null; }
            FPSBase.World.RiverWater.Place(at);
            FPSBase.World.RiverWater.Run(40f);
            var site0 = DigSite.At(bank);
            Check(site0 != null && site0.Contains(bank), "the bank's country ground is made");
            if (site0 == null) yield break;
            bank.y = site0.SurfaceY(bank);
            log.AppendLine($"INFO  bank at {bank:0.0}, {Vector3.Distance(bank, edge):0.0} m from the water's edge, {bank.y - FPSBase.World.WorldGen.WaterLevel(edge.x, edge.z):0.0} m over the water; the piece {site0.name} owns {site0.ownRect}");
            var d = Instantiate(pf, bank + Vector3.up * 0.6f, Quaternion.LookRotation(-across)).GetComponent<Bulldozer>();
            var rb = d.GetComponent<Rigidbody>(); rb.isKinematic = false;
            d.fuel = d.fuelCapacity;
            for (int i = 0; i < 100; i++) yield return new WaitForFixedUpdate();
            float worst = 0f, worstLoose = 0f; Vector3 worstAt = default; string worstWhen = "", worstPiece = "", worstAdds = "";
            float clodOver = -9f; int clodsOver = 0; var clods = new List<(Vector3 p, Vector3 v, float r)>();
            float bladeTop = 0f, vTop = 0f; string vTopWhen = "";
            { var rs = d.blade != null ? d.blade.GetComponentsInChildren<Renderer>() : new Renderer[0]; foreach (var r in rs) bladeTop = Mathf.Max(bladeTop, r.bounds.max.y - d.bladeEdge.position.y); }
            void Scan(string phase)
            {
                { float v = rb.linearVelocity.magnitude; if (v > vTop) { vTop = v; vTopWhen = $"{phase}, forward {d.ForwardSpeed:0.0} m/s, up {rb.linearVelocity.y:0.0} m/s, at the water's edge {FPSBase.World.WorldGen.WaterEdge(d.transform.position.x, d.transform.position.z):0.0} m, {DirtGrains.Live} clods"; } }
                Vector3 o = d.bladeEdge.position;
                for (float x = -6f; x <= 6f; x += 0.25f)
                    for (float z = -6f; z <= 6f; z += 0.25f)
                    {
                        Vector3 p = new Vector3(o.x + x, 0f, o.z + z);
                        var s = DigSite.At(p);
                        if (s == null || !s.Contains(p)) continue;
                        float c = s.Cell * 2f, hh = s.SurfaceY(p), nb = float.MinValue;
                        for (int a = 0; a < 8; a++) { float ang = a * Mathf.PI / 4f; var q = p + new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * c; var s2 = DigSite.At(q); if (s2 != null && s2.Contains(q)) nb = Mathf.Max(nb, s2.SurfaceY(q)); }
                        if (nb == float.MinValue || hh - nb <= worst) continue;
                        worst = hh - nb; worstAt = p; worstLoose = hh - s.NativeY(p); worstAdds = s.AddsAt(p);
                        bool owned = s.ownRect.Contains(new Vector2(p.x, p.z));
                        worstPiece = $"{s.name}{(owned ? "" : " (in the strip it shares with the next piece)")}, {Mathf.Min(Mathf.Min(p.x - s.ownRect.xMin, s.ownRect.xMax - p.x), Mathf.Min(p.z - s.ownRect.yMin, s.ownRect.yMax - p.z)):0.0} m from its own edge, water edge {FPSBase.World.WorldGen.WaterEdge(p.x, p.z):0.0} m";
                        worstWhen = $"{phase}, {Vector3.Distance(new Vector3(o.x, 0f, o.z), p):0.0} m from the blade, {DirtGrains.Live} clods";
                    }
                DirtGrains.Moving(clods, 0f);
                foreach (var (cp, cv, cr) in clods)
                {
                    Vector3 l = d.transform.InverseTransformPoint(cp);
                    Vector3 el = d.transform.InverseTransformPoint(d.bladeEdge.position);
                    if (Mathf.Abs(l.x) > 3.5f || l.z < el.z - 1.5f || l.z > el.z + 2.5f) continue;
                    float over = cp.y - (d.bladeEdge.position.y + bladeTop);
                    if (over > 0.3f && cv.y > 0.5f) clodsOver++;
                    clodOver = Mathf.Max(clodOver, over);
                }
            }
            DigSite.WatchDrops = true; DigSite.BigDrop = 0f; DigSite.BigFrame = 0f; DigSite.TraceAdds = true; DigSite.AddsBy.Clear();
            // three passes: push to the water, back up, again
            for (int pass = 0; pass < 3; pass++)
            {
                d.SetBlade(pass == 0 ? -0.15f : 0f);
                for (float t = 0f; t < 14f; t += Time.deltaTime)
                {
                    d.TestDrive(0.7f);
                    Scan($"pass {pass + 1} pushing, {t:0.0} s");
                    if (cam != null) cam.transform.SetPositionAndRotation(d.transform.position + Vector3.up * 9f + dir * 12f, Quaternion.LookRotation(d.transform.position - (d.transform.position + Vector3.up * 9f + dir * 12f)));
                    Vector3 front = d.bladeEdge.position;
                    if (FPSBase.World.WorldGen.WaterEdge(front.x, front.z) < -1.5f) break; // (out over the water: enough)
                    yield return null;
                }
                d.SetBlade(0.5f);
                for (float t = 0f; t < 6f; t += Time.deltaTime) { d.TestDrive(-0.7f); Scan($"pass {pass + 1} backing"); yield return null; }
            }
            d.TestDrive(0f);
            DigSite.WatchDrops = false; DigSite.TraceAdds = false;
            { var ab = new List<KeyValuePair<string, float>>(DigSite.AddsBy); ab.Sort((a, b) => b.Value.CompareTo(a.Value)); var sb = new System.Text.StringBuilder(); for (int i = 0; i < Mathf.Min(8, ab.Count); i++) sb.Append($" [{ab[i].Value:0.00} m3 by {ab[i].Key}]"); log.AppendLine($"INFO  DOZBANK dirt put down by:{sb}"); }
            log.AppendLine($"INFO  DOZBANK biggest single drop {DigSite.BigDrop:0.00} m deep by {DigSite.BigDropWho}");
            log.AppendLine($"INFO  DOZBANK most into one square in a frame {DigSite.BigFrame:0.00} m ({DigSite.BigFrameDrops} drops) by {DigSite.BigFrameWho}");
            log.AppendLine($"INFO  DOZBANK the worst spike's square was given:{worstAdds}");
            Vector3 duringP = worstAt;
            float during = worst; string duringAt = $"{worstWhen}; {worstPiece}; {worstLoose:0.00} m loose there";
            worst = 0f;
            for (float t = 0f; t < 6f; t += Time.deltaTime) { Scan("left to settle"); yield return null; }
            foreach (var (lbl, wp) in new[] { ("worst while dozing", duringP), ("worst left", worstAt) })
                foreach (var ds in FindObjectsByType<DigSite>(FindObjectsSortMode.None))
                    if (ds.Contains(wp)) log.AppendLine($"INFO  DOZBANK {lbl} now: {ds.CellNote(wp)}");
            log.AppendLine($"INFO  DOZBANK settle order: {(DigSite.SpikesFirst ? "steep squares first" : "as queued")}, {DigSite.SpikesFronted} squares put first");
            log.AppendLine($"INFO  DOZBANK spikes: worst while dozing {during:0.00} m over the highest ground beside it ({duringAt}); after 6 s settling {worst:0.00} m ({worstWhen}; {worstPiece}); clods up over the blade's top: {clodsOver}, highest {clodOver:0.00} m over it (blade {bladeTop:0.00} m tall)");
            if (cam != null)
            {
                var rt = new RenderTexture(1600, 900, 24); var was = cam.targetTexture; cam.targetTexture = rt;
                yield return RenderLate(cam, rt, "Screenshots/dozer_bank.png", d.transform.position + Vector3.up * 10f + dir * 14f, Quaternion.LookRotation(-Vector3.up * 10f - dir * 14f));
                cam.targetTexture = was;
            }
            Check(during < 1.0f, $"dozing dirt off a river bank, no spike of dirt stands up ({during:0.00} m at most; {duringAt})");
            Check(worst < 0.5f, $"and none's left standing once it's settled ({worst:0.00} m)");
            log.AppendLine($"INFO  DOZBANK fastest it went: {vTop:0.0} m/s ({vTopWhen}); its top speed driving is about {d.driveSpeed:0.0} m/s");
            Check(vTop < 6f, $"it never takes off pushing dirt into the water ({vTop:0.0} m/s at most; {vTopWhen})");
            Check(clodsOver < 20, $"no clods made up over the top of the blade ({clodsOver}, highest {clodOver:0.00} m over it)");
            Destroy(d.gameObject);
        }
    }
}
