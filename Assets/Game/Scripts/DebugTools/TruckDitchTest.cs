using System.Collections;
using System.Collections.Generic;
using FPSBase.Mining;
using FPSBase.Vehicles;
using UnityEngine;

namespace FPSBase.DebugTools
{
    public partial class GoldLoopSmokeTest
    {
        /// <summary>
        /// (Dec 7 2026, "the dumptruck and trucks in general still getting stuck easily. like its spinning all 6 wheels but cant climb
        /// out of this ditch") Each truck sits in the bottom of a ditch dug in the dig site, rough loose dug dirt over it, its nose a few
        /// metres from a bank, and drives at it flat out for 25 s. It should climb out of the shallow ditches a real 6x6 would, and still
        /// not up a 2 m wall. SMOKE_ONLY=ditch.
        /// </summary>
        IEnumerator TruckDitchTests()
        {
            var site = DigSite.Instance;
            var dealer = FindFirstObjectByType<VehicleDealer>();
            if (site == null || dealer == null) { Check(false, "ditch: there's a dig site and a dealer"); yield break; }
            GameObject Prefab(string name) { foreach (var l in dealer.listings) if (l.prefab != null && l.name.Contains(name)) return l.prefab; return null; }
            bool collapse = site.wallCollapse; site.wallCollapse = false;

            // kind 0: a slope cut in the ground; 1: a step (dug straight down, lumpy loose dirt on it); 2: loose spoil heaped against a
            // dug face at `angle`. (depth, angle, kind, the box full, should it get out?) null: just logged. A depth under 0 is that many of
            // the truck's tyre radius (a 6x6 rolls up a step half its tyre's radius high, and the 0.5 m lip the truck was stuck at). It starts stopped with its front tyres at the
            // foot of the bank (no run at it), lumpy loose dug dirt over everything.
            var cases = new (float depth, float angle, int kind, bool full, bool? should)[]
            {
                (0.6f, 30f, 0, false, true),
                (1.0f, 45f, 0, true, true),
                (-0.5f, 90f, 1, true, true),
                (-0.7f, 90f, 1, true, null),
                (-0.7f, 90f, 1, false, null),
                (0.5f, 90f, 1, true, true),
                (0.5f, 90f, 1, false, true),
                (-1.0f, 90f, 1, false, null),
                (-2.2f, 90f, 1, false, false),
                (0.9f, 35f, 2, true, true),
                (1.0f, 40f, 2, false, true),
                (2.0f, 75f, 0, false, false),
                (1.6f, 90f, 1, false, false),
            };
            string[] kinds = { "cut bank", "step", "bank of loose spoil" };
            string[] trucks = { "Haul Truck 25t", "Dump Truck 10 t", "Articulated Haul Truck 50 t", "GMT400" };
            string only = System.Environment.GetEnvironmentVariable("DITCH_TRUCK");
            int spot = 0;
            bool climbWas = DumpPickup.TyreClimb, spinWas = DumpPickup.DirtSpinGrip;
            DumpPickup.TyreClimb = DumpPickup.DirtSpinGrip = System.Environment.GetEnvironmentVariable("DITCH_OLD") != "1";
            log.AppendLine($"INFO  ditch: tyres climbing a lip and gripping spinning on dirt {(DumpPickup.TyreClimb ? "on" : "off (the old way)")}");
            foreach (var tn in trucks)
            {
                if (!string.IsNullOrEmpty(only) && !tn.Contains(only)) continue;
                var pf = Prefab(tn);
                if (pf == null) { log.AppendLine($"INFO  ditch: no {tn} at the dealer"); continue; }
                bool pickup = tn.StartsWith("GMT");
                string kindOnly = System.Environment.GetEnvironmentVariable("DITCH_KIND");
                foreach (var cs in cases)
                {
                    if (!string.IsNullOrEmpty(kindOnly) && kindOnly != cs.kind.ToString()) continue;
                    if (!FindFlat(site, spot++, out Vector3 c)) { log.AppendLine("INFO  ditch: no flat spot left"); break; }
                    var pd = pf.GetComponent<DumpPickup>();
                    float r = pd.wheels[0].radius;
                    float y0 = site.SurfaceY(c), D = cs.depth < 0f ? -cs.depth * r : cs.depth, tan = Mathf.Tan(Mathf.Min(cs.angle, 89f) * Mathf.Deg2Rad);
                    // the ditch runs along x (the truck crosses it along +z): its floor 14 m long, the bank at +z, a gentle ramp in at -z
                    float zf = c.z + 4f, zb = c.z - 10f, cutTan = cs.kind != 0 ? Mathf.Tan(84f * Mathf.Deg2Rad) : tan;
                    float foot = cs.kind == 2 ? zf - D / Mathf.Max(0.05f, tan) : zf;
                    site.TestCut(c, 5f, 13f, (wx, wz) =>
                    {
                        float up = wz > zf ? (wz - zf) * cutTan : wz < zb ? (zb - wz) * 0.2f : 0f;
                        return y0 - D + up;
                    });
                    // a bank of spoil: loose dug dirt heaped up the bank's slope (the ground under it cut nearly straight down)
                    if (cs.kind == 2) site.TestFill(new Vector3(c.x, 0f, zf), 5f, 3f, (wx, wz) => wz > foot ? Mathf.Min(y0, y0 - D + (wz - foot) * tan) : -1e4f);
                    // dug dirt: lumpy loose spoil over the floor and the bank, up to 25 cm of it in lumps
                    var rnd = new System.Random(spot * 7919);
                    for (float zz = c.z - 9f; zz < c.z + 9f; zz += 0.4f)
                        for (float xx = c.x - 4.5f; xx < c.x + 4.5f; xx += 0.4f)
                        {
                            Vector3 at = new Vector3(xx, 0f, zz); at.y = site.SurfaceY(at);
                            float h = 0.05f + (float)rnd.NextDouble() * 0.2f;
                            site.Deposit(at, MaterialLoad.Mix(h * 0.16f, 0f, 0.1f, 0.1f, 0f), 0.2f);
                        }
                    site.SettleNow();
                    for (int i = 0; i < 5; i++) yield return null;
                    if (System.Environment.GetEnvironmentVariable("DITCH_PROFILE") == "1")
                    {
                        // the ground up the bank along the middle: the dirt's height and the solid ground's (a ray down)
                        var sb = new System.Text.StringBuilder();
                        for (float dz = -1f; dz <= 3.01f; dz += 0.25f)
                        {
                            Vector3 q = new Vector3(c.x - 1.16f, 0f, foot + dz);
                            float sy = site.SurfaceY(q) - (y0 - D);
                            string ry = Physics.Raycast(q + Vector3.up * (y0 + 5f), Vector3.down, out RaycastHit rh, 20f, ~0, QueryTriggerInteraction.Ignore) ? $"{rh.point.y - (y0 - D):0.00}" : "-";
                            sb.Append($"{dz:+0.00;-0.00}:{sy:0.00}/{ry} ");
                        }
                        log.AppendLine($"INFO  ditch profile ({D:0.0} m {cs.angle:0}° {(kinds[cs.kind])}), up from the floor (dirt/solid): {sb}");
                    }
                    // stopped with its front tyres 0.3 m short of the foot of the bank
                    float frontZ = pd.wheels[0].transform.position.z - pf.transform.position.z;
                    Vector3 st = new Vector3(c.x, 0f, foot - 0.3f - r - frontZ); st.y = site.SurfaceY(st) + 1.4f;
                    var t = Instantiate(pf, st, Quaternion.identity).GetComponent<DumpPickup>();
                    var rb = t.GetComponent<Rigidbody>();
                    var touch = t.gameObject.AddComponent<DitchTouchLog>();
                    yield return null;
                    if (cs.full) t.load = new MaterialLoad(t.capacity, 0f);
                    if (t.transferCase) t.SetDrive(DumpPickup.DriveMode.FourLow, false);
                    for (int i = 0; i < 100; i++) yield return new WaitForFixedUpdate();
                    float zStart = t.transform.position.z, front0 = t.wheels[0].transform.position.y;
                    touch.names.Clear();
                    t.TestDrive(1f);
                    float bestRise = 0f, spin = 0f, ground = 0f; int n = 0; float outAt = -1f, lastZ = zStart, lastMove = 0f;
                    float topZ = foot + D / Mathf.Max(0.05f, tan);
                    for (int i = 0; i < 50 * 25; i++)
                    {
                        yield return new WaitForFixedUpdate();
                        bestRise = Mathf.Max(bestRise, t.wheels[0].transform.position.y - front0);
                        if (t.transform.position.z > lastZ + 0.2f) { lastZ = t.transform.position.z; lastMove = i / 50f; }
                        if (i >= 50 * 17)
                        {
                            float s = 0f; foreach (var w in t.wheels) s += Mathf.Abs(w.rpm) * w.radius * Mathf.PI / 30f / t.wheels.Length;
                            spin += s; ground += Mathf.Abs(Vector3.Dot(rb.linearVelocity, t.transform.forward)); n++;
                            if (i == 50 * 20)
                            {
                                var sb2 = new System.Text.StringBuilder();
                                foreach (var w in t.wheels)
                                    sb2.Append(w.GetGroundHit(out WheelHit wh) ? $"[slip {wh.forwardSlip:0.00} load {wh.force / 1000f:0}kN torque {w.motorTorque / 1000f:0.0}kNm {Mathf.Abs(w.rpm) * w.radius * Mathf.PI / 30f:0.0}m/s] " : "[off] ");
                                log.AppendLine($"INFO  ditch wheels at 20 s: {sb2}");
                            }
                        }
                        // out: the front axle is a couple of metres past the top
                        if (t.wheels[0].transform.position.y > y0 - 0.2f && t.wheels[0].transform.position.z > topZ + 2f) { outAt = i / 50f; break; }
                    }
                    t.TestDrive(0f);
                    bool outOk = outAt >= 0f;
                    string grip = "", roll = "";
                    for (int i = 0; i < t.wheels.Length; i++) { grip += $"{t.TyreGrip(i):0.00} "; roll += $"{t.TyreRolling(i):0.00} "; }
                    string what = $"{tn}{(cs.full ? " full" : " empty")}, {D:0.00} m {(cs.kind == 1 ? $"({D / r:0.0} of its tyre's radius) " : $"deep, {cs.angle:0}° ")}{kinds[cs.kind]}";
                    log.AppendLine($"INFO  ditch: {what}: " +
                                   (outOk ? $"drove out in {outAt:0.0} s" : $"stuck (front axle rose {bestRise:0.00} m, moved {lastZ - zStart:0.0} m, last moved at {lastMove:0.0} s; last 8 s tyres {spin / Mathf.Max(1, n):0.00} m/s, truck {ground / Mathf.Max(1, n):0.00} m/s)") +
                                   $"; tyre grip {grip}rolling {roll}; {rb.mass / 1000f:0.0} t; lift on the tyres {t.ClimbLift / 1000f:0} kN; touching {string.Join(", ", touch.names)}");
                    bool? should = pickup && cs.should == true && (cs.depth > 0.7f || cs.kind == 1 && cs.depth > 0f) ? null : cs.should;
                    if (should.HasValue)
                        Check(outOk == should.Value, $"{what}: {(should.Value ? "drives out from a standstill at the foot of the bank" : "can't climb out")} ({(outOk ? $"out in {outAt:0.0} s" : $"front rose {bestRise:0.00} m")})");
                    if (!outOk && should == true && tn.StartsWith("Haul")) yield return ShotAt(t.transform.position + new Vector3(9f, 3f, -2f), t.transform.position, $"Screenshots/truck_ditch_{spot}.png");
                    Destroy(t.gameObject);
                    for (int i = 0; i < 5; i++) yield return null;
                }
            }
            site.wallCollapse = collapse;
            DumpPickup.TyreClimb = climbWas; DumpPickup.DirtSpinGrip = spinWas;
        }

        static readonly List<Vector3> ditchSpots = new();
        /// <summary>A 10 x 26 m patch of the dig site, nearly flat, with nothing standing on it (the k-th such patch).</summary>
        bool FindFlat(DigSite site, int k, out Vector3 c)
        {
            if (ditchSpots.Count == 0)
            {
                Vector3 o = site.transform.position;
                for (float z = -300f; z <= 300f; z += 14f)
                    for (float x = -300f; x <= 300f; x += 12f)
                    {
                        Vector3 p = new Vector3(x, 0f, z);
                        if (!site.Contains(p + new Vector3(-6f, 0f, -14f)) || !site.Contains(p + new Vector3(6f, 0f, 14f))) continue;
                        float lo = float.MaxValue, hi = float.MinValue;
                        for (float dz = -13f; dz <= 13f; dz += 2f)
                            for (float dx = -5f; dx <= 5f; dx += 2.5f)
                            {
                                float h = site.SurfaceY(p + new Vector3(dx, 0f, dz));
                                lo = Mathf.Min(lo, h); hi = Mathf.Max(hi, h);
                            }
                        if (hi - lo > 0.8f) continue;
                        p.y = site.SurfaceY(p);
                        bool clear = true;
                        foreach (var col in Physics.OverlapBox(p + Vector3.up * 3f, new Vector3(6f, 2.8f, 14f)))
                            if (!col.isTrigger && !DigSite.IsSiteCollider(col) && !(col is TerrainCollider)) { clear = false; break; }
                        if (clear) ditchSpots.Add(p);
                    }
                log.AppendLine($"INFO  ditch: {ditchSpots.Count} flat clear spots");
            }
            c = k < ditchSpots.Count ? ditchSpots[k] : default;
            return k < ditchSpots.Count;
        }
    }
}
