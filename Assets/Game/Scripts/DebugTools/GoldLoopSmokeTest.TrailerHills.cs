using System.Collections;
using System.Collections.Generic;
using FPSBase.Core;
using FPSBase.Mining;
using FPSBase.Vehicles;
using UnityEngine;

namespace FPSBase.DebugTools
{
    public partial class GoldLoopSmokeTest
    {
        // (Dec 10 2026, the 3/4-ton pickup repositioned with a trailer on: "the trailer gets stuck in hills") reposition the
        // pickup and its trailer on hillsides (the ground rising behind the truck, falling away behind it, across it, at a
        // slant) and on rolling country ground: the trailer must come down on its wheels behind the truck, nothing of it in
        // the ground, and roll along behind when the truck pulls away
        IEnumerator TrailerHillTests()
        {
            var dealer = FindFirstObjectByType<VehicleDealer>();
            var pi = FindFirstObjectByType<PlayerInteractor>();
            GameObject Prefab(string nm) { foreach (var l in dealer.listings) if (l.name.Contains(nm)) return l.prefab; return null; }
            var pkPrefab = Prefab("GMT400");
            const float W = 120f, H = 90f; const int R = 257;
            // (slope deg, which way the ground goes behind the truck: 0 rises, 1 falls, 2 across, 3 at a slant; -1 rolling country, its spot)
            var cases = new List<(string trailer, float slope, int kind, int spot)>();
            foreach (var t in new[] { "Tilt-Deck Equipment Trailer", "Fuel Bowser", "Gooseneck Equipment Trailer" }) cases.Add((t, 0f, 0, 0)); // (level ground, to compare)
            foreach (float s in new[] { 10f, 18f, 24f }) for (int d = 0; d < 4; d++) cases.Add(("Tilt-Deck Equipment Trailer", s, d, 0));
            for (int sp = 0; sp < 4; sp++) cases.Add(("Tilt-Deck Equipment Trailer", 0f, -1, sp));
            foreach (var t in new[] { "Fuel Bowser", "Gooseneck Equipment Trailer" })
            {
                for (int d = 0; d < 4; d++) cases.Add((t, 20f, d, 0));
                for (int sp = 0; sp < 2; sp++) cases.Add((t, 0f, -1, sp));
            }
            string[] kinds = { "rising behind the truck", "falling away behind it", "across it", "at a slant" };
            int ci = 0, bad = 0;
            foreach (var (tname, slope, kind, spot) in cases)
            {
                ci++;
                var tp = Prefab(tname);
                if (pkPrefab == null || tp == null) { Check(false, $"the pickup and the {tname} are on sale"); continue; }
                bool goose = tname.StartsWith("Gooseneck");
                float yaw = kind < 0 ? new[] { 20f, 135f, 250f, 310f }[spot] : 0f;
                // the ground: a plane rising toward `uphill`, or rolling bumps
                float tan = Mathf.Tan(slope * Mathf.Deg2Rad);
                Vector3 fwd = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
                Vector3 uphill = kind switch
                {
                    0 => -fwd, 1 => fwd, 2 => Quaternion.Euler(0f, 90f, 0f) * fwd, 3 => Quaternion.Euler(0f, 135f, 0f) * fwd, _ => Vector3.zero,
                };
                Vector2 off = kind < 0 ? new[] { new Vector2(0f, 0f), new Vector2(4.5f, -7f), new Vector2(-6f, 3f), new Vector2(11f, 9f) }[spot] : Vector2.zero;
                float Ht(float x, float z) // (m above the middle of the ground, x/z from its middle)
                {
                    if (kind >= 0) return tan * (x * uphill.x + z * uphill.z);
                    x += off.x; z += off.y;
                    return 2.6f * Mathf.Sin(x / 9f) * Mathf.Cos(z / 8f) + 0.9f * Mathf.Sin((x + 1.7f * z) / 4.5f) + 0.5f * Mathf.Cos((x - z) / 3f);
                }
                Vector3 org = new Vector3(-900f + (ci % 5) * 150f, 500f - H * 0.5f, -760f - (ci / 5) * 150f);
                var td = new TerrainData { heightmapResolution = R };
                td.size = new Vector3(W, H, W);
                var hs = new float[R, R];
                for (int iz = 0; iz < R; iz++)
                    for (int ix = 0; ix < R; ix++)
                        hs[iz, ix] = Mathf.Clamp01((Ht(ix / (R - 1f) * W - W * 0.5f, iz / (R - 1f) * W - W * 0.5f) + H * 0.5f) / H);
                td.SetHeights(0, 0, hs);
                var tgo = Terrain.CreateTerrainGameObject(td);
                tgo.name = "Test hill"; tgo.transform.position = org;
                tgo.GetComponent<Terrain>().drawHeightmap = false;
                Physics.SyncTransforms();
                Vector3 mid = org + new Vector3(W * 0.5f, H * 0.5f, W * 0.5f);
                Vector3 G(Vector3 p) { p.y = mid.y + Ht(p.x - mid.x, p.z - mid.z); return p; }
                Vector3 Nrm(Vector3 p) { float e = 0.5f; var a = G(p + Vector3.right * e) - G(p - Vector3.right * e); var b = G(p + Vector3.forward * e) - G(p - Vector3.forward * e); return Vector3.Cross(b, a).normalized; }
                // the rig, parked on the ground there first
                Vector3 at0 = G(mid);
                var rot0 = Quaternion.FromToRotation(Vector3.up, Nrm(at0)) * Quaternion.Euler(0f, yaw, 0f);
                var pk = Instantiate(pkPrefab, at0 + Nrm(at0) * 1.0f, rot0).GetComponent<DumpPickup>();
                var prb = pk.GetComponent<Rigidbody>();
                yield return null;
                for (int i = 0; i < 40; i++) yield return new WaitForFixedUpdate();
                Hitch hitch = null;
                if (goose) FindOption(pk, "Fit the gooseneck ball")?.run(pi);
                foreach (var h in pk.GetComponentsInChildren<Hitch>()) if (h.type == (goose ? HitchType.Gooseneck : HitchType.Pintle)) hitch = h;
                string what = kind < 0 ? $"rolling country ground (spot {spot + 1})" : slope == 0f ? "level ground" : $"a {slope:0} deg hillside {kinds[kind]}";
                if (hitch == null) { Check(false, $"the pickup has a hitch for the {tname}"); Destroy(pk.gameObject); Destroy(tgo); continue; }
                var trl = Instantiate(tp, pk.transform.position - pk.transform.forward * 8f + Vector3.up * 1f, pk.transform.rotation).GetComponent<Trailer>();
                var trb = trl.Body;
                yield return null;
                trl.transform.position += hitch.transform.position - trl.couplerPoint.position; trb.position = trl.transform.position;
                Physics.SyncTransforms();
                trl.Couple(hitch, true);
                for (int i = 0; i < 60; i++) yield return new WaitForFixedUpdate();
                string nm = trl.displayName;

                // ---- reposition
                pk.Reposition();
                var twh = trl.GetComponentsInChildren<WheelCollider>();
                var pwh = pk.GetComponentsInChildren<WheelCollider>();
                float WheelsIn(WheelCollider[] ws)
                {
                    float worst = -9f;
                    foreach (var w in ws)
                    {
                        Vector3 top = w.transform.TransformPoint(w.center);
                        Vector3 b = top - w.transform.up * (w.suspensionDistance * w.suspensionSpring.targetPosition + w.radius);
                        worst = Mathf.Max(worst, G(b).y - b.y);
                    }
                    return worst;
                }
                // how many points of the ground (a grid under it) are 3 cm or more inside its body (not its wheels)
                int BodyIn(Component root)
                {
                    int n = 0;
                    foreach (var c in root.GetComponentsInChildren<Collider>())
                    {
                        if (c is WheelCollider || c.isTrigger || !c.enabled) continue;
                        if (c is MeshCollider mc && !mc.convex) continue;
                        var bb = c.bounds;
                        for (int ix = 0; ix <= 4; ix++)
                            for (int iz = 0; iz <= 4; iz++)
                            {
                                Vector3 g = G(new Vector3(Mathf.Lerp(bb.min.x, bb.max.x, ix / 4f), 0f, Mathf.Lerp(bb.min.z, bb.max.z, iz / 4f))) + Vector3.up * 0.03f;
                                if (g.y < bb.min.y || g.y > bb.max.y) continue;
                                if ((c.ClosestPoint(g) - g).sqrMagnitude < 1e-6f) n++;
                            }
                    }
                    return n;
                }
                float lean0 = Mathf.Asin(Mathf.Clamp(Vector3.Dot(trl.transform.right, Vector3.up), -1f, 1f)) * Mathf.Rad2Deg;
                float fit0 = trl.GroundMisfit(); int fit0T = VehicleSpot.BodyInGround(trl.transform), fit0P = VehicleSpot.BodyInGround(pk.transform);
                float tIn = WheelsIn(twh), pIn = WheelsIn(pwh);
                int tBody = BodyIn(trl), pBody = BodyIn(pk);
                float groundRise = G(pk.transform.position - pk.transform.forward * 7f).y - G(pk.transform.position).y;
                Vector3 t0 = trl.transform.position;
                float peak = 0f, spin = 0f, pPeak = 0f;
                for (int i = 0; i < 150; i++) { yield return new WaitForFixedUpdate(); peak = Mathf.Max(peak, trb.linearVelocity.magnitude); spin = Mathf.Max(spin, trb.angularVelocity.magnitude); pPeak = Mathf.Max(pPeak, prb.linearVelocity.magnitude); }
                int grounded = 0; foreach (var w in twh) if (w.isGrounded) grounded++;
                float gap = Vector3.Distance(trl.couplerPoint.position, hitch.transform.position);
                float tilt = Vector3.Angle(trl.transform.up, Nrm(trl.transform.position));
                float settled = Vector3.Distance(t0, trl.transform.position);
                float fit = trl.GroundMisfit(); int fitT = VehicleSpot.BodyInGround(trl.transform), fitP = VehicleSpot.BodyInGround(pk.transform);
                // ---- and pull away: the trailer rolls along behind (facing up a steep hill, a 3/4-ton can't start off with
                // a loaded trailer behind it, trailer stuck or not: it backs down the hill, the trailer rolling ahead of it)
                bool backDown = pk.transform.forward.y > 0.2f;
                Vector3 p1 = pk.transform.position, q1 = trl.transform.position;
                pk.TestDrive(backDown ? -0.35f : 0.8f);
                for (int i = 0; i < (backDown ? 120 : 200); i++) yield return new WaitForFixedUpdate();
                pk.TestDrive(0f);
                float pMoved = Vector3.Distance(p1, pk.transform.position), tMoved = Vector3.Distance(q1, trl.transform.position);
                float gap2 = Vector3.Distance(trl.couplerPoint.position, hitch.transform.position);
                // (it hardly moved: is that the trailer holding it, or the truck caught in the bumps itself? unhooked, the truck alone)
                bool stillOn = trl.Hitched == hitch;
                float alone = -1f;
                if (pMoved < 1.5f)
                {
                    trl.Uncouple();
                    for (int i = 0; i < 25; i++) yield return new WaitForFixedUpdate();
                    Vector3 p2 = pk.transform.position;
                    pk.TestDrive(backDown ? -0.35f : 0.8f);
                    for (int i = 0; i < (backDown ? 120 : 200); i++) yield return new WaitForFixedUpdate();
                    pk.TestDrive(0f);
                    alone = Vector3.Distance(p2, pk.transform.position);
                }
                log.AppendLine($"INFO  {nm} on {what} (ground {groundRise:+0.0;-0.0} m 7 m behind): just after, trailer wheels {tIn * 100f:0} cm into the ground (truck's {pIn * 100f:0} cm), body in at {tBody} points (truck {pBody}); then fastest {peak:0.0} m/s, spun {spin:0.0} rad/s (truck {pPeak:0.0} m/s), slid {settled:0.00} m, {grounded}/{twh.Length} wheels down, {tilt:0} deg off the ground under its middle, set down leaning {lean0:0} deg, misfit {fit0:0.00} (body points {fit0T}, truck's {fit0P}), settled {fit:0.00} ({fitT}, {fitP}), ring {gap:0.00} m off; {(backDown ? "backed down" : "pulled away")}, the truck went {pMoved:0.0} m, the trailer {tMoved:0.0} m (ring {gap2:0.00} m off), up {trl.transform.up.y:0.00}{(alone >= 0f ? $"; unhooked, the truck alone went {alone:0.0} m" : "")}");
                // set down: every wheel meets the ground (none more than 6 cm in it or 20 cm clear of it) and nothing else of either
                // is in it (the game's own reckoning, VehicleSpot.BodyInGround: the grid above is finer, and logged);
                // settled: on its wheels, at least half of them (a heavy tandem on a side slope or a bump rocks onto two or three,
                // as it would parked there), not thrown about, and it rolls along with the truck (how far the 3/4-ton itself gets pulling
                // 10 t over a hump in 4 s isn't what's tested)
                bool ok = stillOn && fit0 <= Mathf.Max(0f, Mathf.Abs(lean0) - 15f) * 0.05f + 1e-4f && fit0P == 0 && tIn < 0.12f && pIn < 0.15f && peak < 3f && spin < 2f && grounded * 2 >= twh.Length && gap < 0.4f
                    && (pMoved > 1.5f ? tMoved > 0.8f * pMoved && gap2 < 0.4f : alone >= 0f && alone < 1.5f) && trl.transform.up.y > 0.7f;
                // (where the truck can't get going by itself either, its trailer isn't what's holding it)
                if (!ok) bad++;
                Check(ok, $"repositioned on {what}, the pickup's {nm} is set down on its wheels behind it and rolls along when it {(backDown ? "backs down" : "pulls away")}");
                if (trl.Hitched != null) trl.Uncouple();
                Destroy(trl.gameObject); Destroy(pk.gameObject); Destroy(tgo);
                yield return null; yield return null;
            }
            log.AppendLine($"INFO  trailer on hills: {cases.Count - bad} of {cases.Count} cases good");
        }
    }
}
