using System.Collections;
using System.Collections.Generic;
using FPSBase.Core;
using FPSBase.Mining;
using FPSBase.Vehicles;
using FPSBase.World;
using UnityEngine;

namespace FPSBase.DebugTools
{
    public partial class GoldLoopSmokeTest
    {
        // (Dec 10 2026, "i need you to model a sticky bomb of sorts to throw onto the wall to explode the stone into rocks you could push
        // or grab with your thumb") Charges bought, one thrown from the player's hands at a country rock face: it flies, sticks to the face,
        // beeps and goes off. The crater is in the stone, the rocks made are loose physics rocks the size a bucket or thumb takes, broken
        // rock lies at the foot, and nothing is left hanging in the air. A second on the claim's hard road: the road there can be dug after.
        // A pickup and the player near it are shoved. Saved and loaded: the crater, the rocks, the broken road and the charges carried
        // come back. Pictures of the charge, stuck on the face, going off, and the crater.
        IEnumerator BlastTests()
        {
            var ms = FPSBase.World.MapSettings.Default; ms.seed = 12345; ms.hills = 0.21f; ms.cliffs = 1f; ms.mountains = 1f; ms.rivers = 4; ms.size = 2;
            FPSBase.World.WorldGen.Generate(ms);
            yield return null;
            Boulder.ClearScattered();
            var cam = Camera.main != null ? Camera.main : TuftRenderer.ActiveCamera();
            var pi = FindFirstObjectByType<PlayerInteractor>(FindObjectsInactive.Include);
            var player = pi != null ? pi.GetComponent<FPSBase.Player.SourceMovement>() : null;
            if (player != null) { player.enabled = false; var pl = player.GetComponent<FPSBase.Player.PlayerLook>(); if (pl != null) pl.enabled = false; }
            var vcam = cam != null ? cam.GetComponent<VehicleCamera>() : null; if (vcam != null) vcam.enabled = false;
            if (pi == null) { Check(false, "blast: the player is there"); yield break; }
            var bomb = pi.GetComponent<FPSBase.Player.StickyBomb>() ?? pi.gameObject.AddComponent<FPSBase.Player.StickyBomb>();
            yield return null;

            // bought at the dealer: the shop's buttons take the money and add to what you carry
            var eco = Economy.Instance;
            FPSBase.Player.StickyBomb.Carried = 0;
            float money0 = eco != null ? eco.Money : 0f;
            if (eco != null && !eco.Unlimited) eco.Earn(5000f);
            bool spent = eco != null && eco.TrySpend(FPSBase.Player.StickyBomb.Price * 5);
            if (spent) FPSBase.Player.StickyBomb.Carried += 5;
            Check(FPSBase.Player.StickyBomb.Carried == 5, $"blast: bought 5 sticky charges ({FPSBase.Player.StickyBomb.Carried} carried)");
            bomb.SetOut(true);
            Check(bomb.Out, "blast: one taken out in the hands");
            var det = pi.GetComponent<FPSBase.Player.MetalDetector>();
            if (det != null) { det.SetOut(true); yield return null; Check(!bomb.Out, "blast: taking the metal detector out puts the charge away"); det.SetOut(false); bomb.SetOut(true); }

            // the charge up close
            {
                var at = new Vector3(-700f, 820f, 700f);
                var table = GameObject.CreatePrimitive(PrimitiveType.Cube);
                table.transform.position = at - new Vector3(0f, 0.05f, 0f); table.transform.localScale = new Vector3(1.5f, 0.1f, 1.5f);
                var tm = new Material(Shader.Find("HDRP/Lit")); tm.SetColor("_BaseColor", new Color(0.33f, 0.3f, 0.27f)); table.GetComponent<MeshRenderer>().sharedMaterial = tm;
                var show = new GameObject("Charge (shown)").transform; show.position = at; show.rotation = Quaternion.Euler(0f, 25f, 0f);
                var led = StickyCharge.BuildModel(show);
                int parts = show.GetComponentsInChildren<MeshRenderer>().Length;
                Check(parts >= 30 && led != null, $"blast: the charge is modelled in detail ({parts} parts: sticks, tape, pad, detonator with its light, aerial, wires, cap)");
                Blast.FxInBatch = true;
                yield return ShotAt(at + new Vector3(0.32f, 0.26f, -0.34f), at + new Vector3(0f, 0.05f, 0f), "Screenshots/blast_charge.png");
                Destroy(show.gameObject); Destroy(table);
            }

            // a country rock face
            var gb = FPSBase.World.WorldGen.Bounds;
            Vector3 steep = Vector3.zero; bool ok = false; float bestSlope = 0f;
            var rng = new System.Random(7);
            for (int t = 0; t < 6000; t++)
            {
                float x = gb.xMin + 120f + (float)rng.NextDouble() * (gb.width - 240f), z = gb.yMin + 120f + (float)rng.NextDouble() * (gb.height - 240f);
                if (FPSBase.World.WorldGen.Protected(x, z) > 0.01f || FPSBase.World.WorldGen.WaterEdge(x, z) < 12f || PropertyMarket.CrownAt(x, z)) continue;
                float s = FPSBase.World.WorldGen.Slope(x, z);
                // (a face, not a sheer cliff: you stand at its foot and throw up at it)
                if (s > 1.2f && s < 2.2f) { bestSlope = s; steep = new Vector3(x, 0f, z); ok = true; break; }
            }
            Check(ok && bestSlope > 1.1f, $"blast: a steep rock face out in the country (slope {bestSlope:0.00})");
            if (!ok) { Blast.FxInBatch = false; yield break; }
            for (int i = 0; i < 60; i++) { if (cam != null) cam.transform.position = steep + Vector3.up * 20f; CountryGround.Step(steep); yield return null; }
            var site = CountryGround.Ensure(CountryGround.KeyAt(steep.x, steep.z));
            Check(site != null && site.Contains(steep), "blast: the face is dig ground");
            if (site == null) { Blast.FxInBatch = false; yield break; }
            steep.y = site.SurfaceY(steep);
            Check(site.IsRockFace(steep), $"blast: the spot is drawn as rock ({site.GroundNameAt(steep + Vector3.down * 0.2f, out _)})");
            Vector3 down = new Vector3(WorldGen.GroundY(steep.x + 1.5f, steep.z) - WorldGen.GroundY(steep.x - 1.5f, steep.z), 0f, WorldGen.GroundY(steep.x, steep.z + 1.5f) - WorldGen.GroundY(steep.x, steep.z - 1.5f));
            Vector3 back = down.sqrMagnitude > 1e-4f ? -down.normalized : Vector3.back;   // (away from the face, downhill)
            Vector3 foot = steep + back * 5f; foot.y = site.Contains(foot) ? site.SurfaceY(foot) : WorldGen.GroundY(foot.x, foot.z);
            // the player stands back from it
            pi.transform.position = foot + Vector3.up * 0.05f;
            Physics.SyncTransforms();

            // measured before: the face round the spot, the loose dirt below it, the rocks there
            static float SY(Vector3 q) { var s = DigSite.At(q); return s != null && s.Contains(q) ? s.SurfaceY(q) : float.NaN; }
            var hb = new Dictionary<Vector2Int, float>();
            for (int i = -14; i <= 14; i++) for (int j = -14; j <= 14; j++) { var q = steep + new Vector3(i * 0.25f, 0f, j * 0.25f); if (site.Contains(q)) hb[new Vector2Int(i, j)] = SY(q); }
            float loose0 = DigSite.At(steep).LooseVolume(steep, 5f, out _);
            int rocks0 = Boulder.All.Count;
            int blasts0 = Blast.Count;

            // thrown from the hands: aimed so it lands on the face 0.6 s later
            Vector3 from = foot + Vector3.up * 1.5f + (steep - foot).normalized * 0.4f;
            Vector3 target = steep + Vector3.up * 0.15f;
            const float T = 0.6f;
            Vector3 v = (target - from) / T - 0.5f * Physics.gravity * T;
            int carried0 = FPSBase.Player.StickyBomb.Carried;
            var c = bomb.ThrowNow(from, v);
            Check(c != null && FPSBase.Player.StickyBomb.Carried == carried0 - 1, $"blast: thrown from the hands ({FPSBase.Player.StickyBomb.Carried} left)");
            if (c == null) { Blast.FxInBatch = false; yield break; }
            var path = new List<Vector3>();
            for (float t = 0f; t < 3f && c != null && !c.Stuck; t += Time.deltaTime) { path.Add(c.transform.position); yield return null; }
            Check(c != null && c.Stuck, $"blast: it sticks where it lands ({(c != null ? c.StuckTo : "gone")})");
            if (c == null) { Blast.FxInBatch = false; yield break; }
            float apex = 0f;
            foreach (var pp0 in path) { float u = Mathf.Clamp01(Vector3.Dot(pp0 - from, c.transform.position - from) / Mathf.Max(1e-4f, (c.transform.position - from).sqrMagnitude)); apex = Mathf.Max(apex, pp0.y - Vector3.Lerp(from, c.transform.position, u).y); }
            Check(apex > 0.05f, $"blast: it flies in an arc (up to {apex:0.00} m over the straight line)");
            Vector3 stuckAt = c.transform.position;
            float miss = Vector3.Distance(stuckAt, target);
            Check(c.StuckTo == "ground" && miss < 1.6f, $"blast: stuck on the rock face ({c.StuckTo}, {miss:0.00} m from where it was aimed)");
            yield return new WaitForSeconds(0.5f);
            Check(c != null && c.Stuck && Vector3.Distance(c.transform.position, stuckAt) < 0.01f, "blast: it stays put while it beeps");
            Vector3 n = c.transform.up;
            // stuck on the face, beeping
            if (cam != null)
            {
                Vector3 cp = stuckAt + n * 1.6f + back * 0.6f + Vector3.up * 0.5f;
                var rt0 = new RenderTexture(1600, 900, 24); cam.targetTexture = rt0;
                cam.transform.SetPositionAndRotation(cp, Quaternion.LookRotation(stuckAt - cp));
                yield return RenderLate(cam, rt0, "Screenshots/blast_stuck.png", cp, Quaternion.LookRotation(stuckAt - cp));
                cam.targetTexture = null;
            }

            // the blast, pictured from back by the player: the flash, then the dust
            Vector3 shotP = foot + back * 6f + Vector3.up * 3f;
            var rt = new RenderTexture(1600, 900, 24);
            if (cam != null) { cam.targetTexture = rt; cam.transform.SetPositionAndRotation(shotP, Quaternion.LookRotation(stuckAt - shotP)); }
            // a pickup parked near the face
            DumpPickup pickup = null;
            var dealer = FindFirstObjectByType<VehicleDealer>();
            if (dealer != null)
                foreach (var l in dealer.listings)
                    if (l.prefab != null && l.prefab.GetComponent<DumpPickup>() != null && l.name.Contains("ickup"))
                    {
                        Vector3 pp = stuckAt + back * 3f + Vector3.Cross(Vector3.up, back) * 1.5f;
                        pp.y = (site.Contains(pp) ? site.SurfaceY(pp) : WorldGen.GroundY(pp.x, pp.z)) + 1.2f;
                        pickup = Instantiate(l.prefab, pp, Quaternion.LookRotation(back)).GetComponent<DumpPickup>();
                        break;
                    }
            for (int i = 0; i < 50 * 2; i++) yield return new WaitForFixedUpdate();
            var prb = pickup != null ? pickup.GetComponent<Rigidbody>() : null;
            pi.transform.position = stuckAt + n * 4f; Physics.SyncTransforms(); // (the player, 4 m from it)
            // (held still 5 m from it till it goes off: on a slope this steep it would roll away)
            Vector3 holdP = stuckAt + n * 4.5f + Vector3.Cross(Vector3.up, back) * 2f; Quaternion holdQ = prb != null ? prb.rotation : Quaternion.identity;
            while (c != null) { if (prb != null) { prb.position = holdP; prb.rotation = holdQ; prb.linearVelocity = Vector3.zero; prb.angularVelocity = Vector3.zero; } if (cam != null) cam.transform.SetPositionAndRotation(shotP, Quaternion.LookRotation(stuckAt - shotP)); yield return null; }
            yield return new WaitForFixedUpdate(); yield return new WaitForFixedUpdate();
            float pickV = prb != null ? Mathf.Max(prb.linearVelocity.magnitude, prb.angularVelocity.magnitude) : 0f;
            Check(Blast.Count == blasts0 + 1, $"blast: it went off by itself after its {StickyCharge.Fuse:0} s fuse");
            Vector3 pv = player != null ? player.Velocity : Vector3.zero;
            if (cam != null)
            {
                yield return null;
                yield return RenderLate(cam, rt, "Screenshots/blast_flash.png", shotP, Quaternion.LookRotation(stuckAt - shotP));
                for (float t = 0f; t < 0.7f; t += Time.deltaTime) yield return null;
                yield return RenderLate(cam, rt, "Screenshots/blast_dust.png", shotP, Quaternion.LookRotation(stuckAt - shotP));
                cam.targetTexture = null;
            }
            yield return new WaitForFixedUpdate();
            Check(pv.magnitude > 1.5f, $"blast: the player 4 m away is knocked back ({pv.magnitude:0.0} m/s)");
            if (prb != null) Check(pickV > 1f, $"blast: the pickup near it is shoved ({pickV:0.00} m/s, {Vector3.Distance(prb.worldCenterOfMass, stuckAt):0.0} m away)");
            if (player != null) player.Teleport(foot + Vector3.up * 0.1f);

            // the crater
            int deeper = 0; float deepest = 0f, rose = 0f;
            foreach (var kv in hb)
            {
                var q = steep + new Vector3(kv.Key.x * 0.25f, 0f, kv.Key.y * 0.25f);
                float d = kv.Value - SY(q);
                if (d > 0.1f) deeper++;
                deepest = Mathf.Max(deepest, d);
                if (Vector3.Distance(new Vector3(q.x, 0f, q.z), new Vector3(stuckAt.x, 0f, stuckAt.z)) < 1f) rose = Mathf.Max(rose, -d);
            }
            log.AppendLine($"INFO  blast: {Blast.LastBroken:0.00} m3 of stone broken, {Blast.LastRocks} rocks, crater {deeper} squares (a quarter metre) at least 10 cm deeper, deepest {deepest:0.00} m");
            Check(Blast.LastBroken > 1f && Blast.LastBroken < 20f, $"blast: it breaks stone out of the face ({Blast.LastBroken:0.00} m3)");
            Check(deeper >= 12 && deepest > 0.6f, $"blast: a crater is left in the face ({deeper} spots lower, up to {deepest:0.00} m)");
            Check(rose < 0.15f, $"blast: the crater itself isn't filled back up ({rose:0.00} m higher at most within a metre of the charge)");
            Check(Blast.LastRocks >= 4, $"blast: it makes loose rocks ({Blast.LastRocks})");
            bool sizes = true; foreach (var b in Blast.LastRockList) if (b != null && (b.radius < 0.17f || b.radius > 0.56f)) sizes = false;
            Check(sizes, "blast: the rocks are the size a bucket or thumb picks up (0.18 to 0.55 m)");
            // left a while to land
            for (int i = 0; i < 50 * 8; i++) yield return new WaitForFixedUpdate();
            int live = 0, still = 0, hanging = 0, under = 0; string bad = "";
            foreach (var b in Blast.LastRockList)
            {
                if (b == null) continue;
                live++;
                var rb = b.GetComponent<Rigidbody>();
                if (b.AtRest) still++;
                Vector3 bp = b.transform.position;
                float ext = b.GetComponent<Collider>().bounds.extents.y;
                bool held = Physics.Raycast(bp, Vector3.down, out var hit, ext + 0.4f, ~0, QueryTriggerInteraction.Ignore) || Physics.SphereCast(bp, b.radius * 0.5f, Vector3.down, out hit, ext + 0.4f, ~0, QueryTriggerInteraction.Ignore);
                if (!held) { hanging++; bad += $" {bp}"; }
                var s2 = DigSite.At(bp);
                if (s2 != null && s2.Contains(bp) && bp.y < s2.SurfaceY(bp) - b.radius * 0.8f) under++;
                if (rb != null && rb.isKinematic) bad += " (stuck kinematic)";
            }
            Check(live >= 4 && hanging == 0, $"blast: nothing left floating: every rock lies on something ({live} rocks, {hanging} hanging{bad})");
            Check(under == 0, $"blast: no rock sunk in the ground ({under})");
            Check(still >= live - 1, $"blast: the rocks come to rest ({still} of {live})");
            // grass on the crater floor?
            int tuftsUp = 0;
            foreach (var m in DigSite.At(stuckAt).TuftPositions()) if (Vector3.Distance(new Vector3(m.x, 0f, m.z), new Vector3(stuckAt.x, 0f, stuckAt.z)) < 1.2f && m.y > SY(m) + 0.2f) tuftsUp++;
            Check(tuftsUp == 0, $"blast: no grass left hanging over the crater ({tuftsUp})");
            float loose1 = DigSite.At(steep).LooseVolume(steep, 5f, out _);
            float hFace = SY(stuckAt - n * 0.2f); // (the crater floor, while its ground is here)
            Check(loose1 > loose0 + 0.2f, $"blast: broken rock lies round the foot of it ({loose1 - loose0:0.00} m3 loose more within 5 m)");
            Check(Boulder.All.Count >= rocks0 + Blast.LastRocks - 1, $"blast: the rocks are real rocks a dozer pushes ({Boulder.All.Count} rocks about)");
            // a rock can be put in a bucket: as any loose rock, it rolls into a bucket and rides as rock (Boulder.TryScoop)
            if (Blast.LastRockList.Count > 0 && Blast.LastRockList[0] != null)
            {
                var r0 = Blast.LastRockList[0];
                var got = Boulder.TryScoop(r0.transform.position, r0.radius + 0.3f, 2f);
                Check(got.rock > 0.01f, $"blast: one of its rocks scoops into a bucket as rock ({got.rock:0.00} m3)");
                if (got.rock > 0.01f) Boulder.SpawnFromLoad(r0 != null ? r0.transform.position : stuckAt + back, got);
            }
            {
                float rx = 0f; foreach (var b in Blast.LastRockList) if (b != null) rx = Mathf.Max(rx, Vector3.Distance(b.transform.position, stuckAt));
                Vector3 look = stuckAt - n * 0.4f;
                yield return ShotAt(stuckAt + n * 5f + back * 3f + Vector3.up * 3.5f, look, "Screenshots/blast_crater.png");
            }

            // hard standing: the claim's road, blasted
            var main = DigSite.Instance;
            Vector3 road = Vector3.zero; bool haveRoad = false;
            if (main != null)
            {
                for (float x = main.claimRect.xMin - 40f; x < main.claimRect.xMax + 40f && !haveRoad; x += 1f)
                    for (float z = main.claimRect.yMin - 40f; z < main.claimRect.yMax + 40f && !haveRoad; z += 1f)
                    {
                        var q = new Vector3(x, 0f, z);
                        if (!main.Contains(q) || !main.TestHard(q)) continue;
                        bool all = true; for (int i = -4; i <= 4 && all; i++) for (int j = -4; j <= 4 && all; j++) if (!main.TestHard(q + new Vector3(i * 0.25f, 0f, j * 0.25f))) all = false;
                        if (all) { road = q; haveRoad = true; }
                    }
            }
            Check(haveRoad, "blast: hard standing (a road) on the claim to try");
            if (haveRoad)
            {
                road.y = main.SurfaceY(road);
                string before = main.GroundNameAt(road + Vector3.down * 0.3f, out float ease0);
                foreach (var b in new List<Boulder>(Boulder.All)) if (b != null && (b.transform.position - road).sqrMagnitude < 25f) Destroy(b.gameObject);
                pi.transform.position = road + new Vector3(12f, 0.1f, 0f);
                Physics.SyncTransforms();
                var c2 = bomb.ThrowNow(road + Vector3.up * 0.7f, Vector3.down * 3f);
                for (float t = 0f; t < 2f && c2 != null && !c2.Stuck; t += Time.deltaTime) yield return null;
                Check(c2 != null && c2.Stuck && c2.StuckTo == "ground", $"blast: dropped on the road, it sticks to it ({(c2 != null ? c2.StuckTo : "gone")})");
                while (c2 != null) yield return null;
                yield return null;
                string after = main.GroundNameAt(road + Vector3.down * 0.9f, out float ease1);
                Check(!main.TestHard(road), $"blast: the road is broken where it went off (it was hard standing: '{before}', ease {ease0:0.00})");
                Check(ease1 > 0.05f && main.SurfaceY(road) < road.y - 0.4f, $"blast: and it can be dug there now ('{after}', ease {ease1:0.00}, {road.y - main.SurfaceY(road):0.00} m down)");
            }

            // saved and loaded
            {
                int blasted = DigSite.Blasted.Count;
                int madeN = 0; foreach (var b in Blast.Made) if (b != null && !b.Held) madeN++;
                int carried = FPSBase.Player.StickyBomb.Carried;
                Vector3 craterP = stuckAt - n * 0.2f;
                string wasName = SaveGame.CurrentName; var wasMode = SaveGame.CurrentMode;
                string err = SaveGame.Save("smoke test blast", SaveGame.Mode.SinglePlayer);
                var listed = SaveGame.List(SaveGame.Mode.SinglePlayer).Find(x => x.name == "smoke test blast");
                Check(err == null && listed != null, $"blast: saved ({err ?? "ok"})");
                if (listed != null)
                {
                    FPSBase.Player.StickyBomb.Carried = 0;
                    string loadErr = "never finished";
                    yield return SaveGame.Load(listed.path, e => loadErr = e);
                    SaveGame.CurrentName = wasName; SaveGame.CurrentMode = wasMode;
                    Check(loadErr == null, $"blast: loaded back ({loadErr ?? "ok"})");
                    for (int i = 0; i < 60; i++) { if (cam != null) cam.transform.position = craterP + Vector3.up * 20f; CountryGround.Step(craterP); yield return null; }
                    var s3 = CountryGround.Ensure(CountryGround.KeyAt(craterP.x, craterP.z));
                    float h3 = SY(craterP);
                    Check(s3 != null && Mathf.Abs(h3 - hFace) < 0.12f, $"blast: the crater is still there after loading ({h3:0.00}, was {hFace:0.00})");
                    int madeN2 = 0; foreach (var b in Blast.Made) if (b != null) madeN2++;
                    Check(madeN2 == madeN, $"blast: its rocks come back ({madeN2}, saved {madeN})");
                    Check(DigSite.Blasted.Count == blasted && FPSBase.Player.StickyBomb.Carried == carried, $"blast: the broken ground and the charges carried come back ({DigSite.Blasted.Count} of {blasted} places, {FPSBase.Player.StickyBomb.Carried} of {carried} charges)");
                    if (haveRoad && DigSite.Instance != null) Check(!DigSite.Instance.TestHard(road), "blast: the road stays broken after loading");
                    for (int i = 0; i < 50 * 3; i++) yield return new WaitForFixedUpdate();
                    int hang2 = 0;
                    foreach (var b in Blast.Made)
                    {
                        if (b == null) continue;
                        float ext = b.GetComponent<Collider>().bounds.extents.y;
                        if (!Physics.Raycast(b.transform.position, Vector3.down, ext + 0.4f, ~0, QueryTriggerInteraction.Ignore) && !Physics.SphereCast(b.transform.position, b.radius * 0.5f, Vector3.down, out _, ext + 0.4f, ~0, QueryTriggerInteraction.Ignore)) hang2++;
                    }
                    Check(hang2 == 0, $"blast: after loading no rock hangs in the air ({hang2})");
                    SaveGame.Delete(listed);
                }
                else { SaveGame.CurrentName = wasName; SaveGame.CurrentMode = wasMode; }
            }
            if (pickup != null) Destroy(pickup.gameObject);
            bomb.SetOut(false);
            Blast.FxInBatch = false;
            if (eco != null && !eco.Unlimited) { float d = eco.Money - money0; if (d > 0f) eco.TrySpend(d); }
        }
    }
}
