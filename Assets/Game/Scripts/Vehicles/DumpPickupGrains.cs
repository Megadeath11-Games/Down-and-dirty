using System.Collections.Generic;
using FPSBase.Grains;
using FPSBase.Mining;
using UnityEngine;

namespace FPSBase.Vehicles
{
    /// <summary>
    /// The dump box on grain dirt: its floor, sides, headboard and tailgate are steel the grains collide with, so dirt dumped
    /// in stays grains (it used to turn into the box's clods). Resting in the box, the load rides with the truck; tipped, it lets
    /// go and slides down the floor, gathering speed, against the tailgate, and out of the back once the gate swings open.
    /// The load number is the grains in the box. Away from the grain window (driven off, or the window moved), the grains are
    /// kept as a count and the box shows a heap of dirt; raise the box on a dig site and the window comes to the truck and the
    /// heap is grains again. In a game with a friend the box keeps the clods as before.
    /// </summary>
    public partial class DumpPickup
    {
        /// <summary>(tests) false: the box keeps its clods on grain dirt too (grains falling in become its load, as before).</summary>
        public static bool GrainBeds = true;
        /// <summary>(tests) true: a box only turns to grains on the same piece of ground as the grain window (the old way).</summary>
        public static bool BedSameGround = false;
        /// <summary>(tests) false: a box past the grain window's edge waits for the window to come to it (the old way).</summary>
        public static bool BedPullsWindow = true;
        /// <summary>How near the excavator's bucket a box brings the grain window over to it, m.</summary>
        public static float PullReach = 30f;
        float gPullAt = -9f, gLoadCameAt = -9f, gWindowCameAt = -9f;
        /// <summary>(tests) false: a box the grain window was just brought to turns its load to grains in the same step (the way before).</summary>
        public static bool SpreadBedOn = System.Environment.GetEnvironmentVariable("VR_OLD_DUMP") != "1";
        float frozenVol = -1f;   // (the load shown as its clods as they lay: see FrozenLoads)
        GrainTool gBed; bool gBedOn; float gMixAt = -9f; MaterialLoad gMix; float gRimH; bool gBankShown;
        readonly int[] gCount = new int[4];
        readonly List<GrainTool.Box> gBoxes = new List<GrainTool.Box>();
        /// <summary>The box's load is grains now.</summary>
        public bool GrainBed => gBedOn;
        public GrainTool GrainBedTool => gBed;
        /// <summary>(tests) the box's load is a count kept while the grain window is elsewhere (shown as a heap).</summary>
        public bool GrainBanked => gBankShown;
        /// <summary>(tests) how many times the box's load has been made grains.</summary>
        public int BedOns { get; private set; }
        /// <summary>(tests) off: a load driven out of the grain window is shown as the old heap. FrozenShown: it's shown as its clods now.</summary>
        public static bool FrozenShow = true; public bool FrozenShown => frozenVol >= 0f && FrozenLoads.Has(this);
        /// <summary>(tests) volume that's left the box as grains since it was made (m3).</summary>
        public float GrainPoured { get; private set; }
        // (not a friend's truck: its box's grains are on their game, sent here to be drawn)
        bool GrainBedWanted => GrainBeds && GrainDig.Wanted && !NetRemote && bedVolume != null && bedPivot != null && !(this is MixerTruck) && !GooseneckFitted;

        bool remoteGrainsShown;
        /// <summary>(a friend's truck) its box's grains as they send them, drawn in it: then not a heap or clods of its own.</summary>
        void RemoteGrainLook()
        {
            bool on = GrainNet.Streamed(NetId);
            if (on)
            {
                if (clumps != null && clumps.enabled) { clumps.ClearSilently(); clumps.enabled = false; }
                if (!remoteGrainsShown)
                {
                    if (bedContents != null) foreach (var r in bedContents.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
                    if (bedMound != null) foreach (var r in bedMound.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
                }
            }
            else if (remoteGrainsShown) ShowLoadAs(false); // (back to its own clods)
            remoteGrainsShown = on;
        }

        /// <summary>Every grain step, before the solver (GrainPushers.Step): each dump box's steel where it is now.</summary>
        public static void GrainStepAll(GrainSim sim)
        {
            foreach (var v in VehicleBase.All) if (v is DumpPickup d && d != null && d.isActiveAndEnabled) d.GrainBedStep(sim);
        }

        void GrainBedStep(GrainSim sim)
        {
            Vector3 c = bedVolume != null ? bedVolume.bounds.center : transform.position;
            var site = GrainBedWanted ? DigSite.At(c) : null;
            bool onSite = site != null && site.Contains(c);
            // raising the box with a load on a dig site: the grain window comes to the truck (only then: following a truck about
            // the field would re-read the ground under the window every few seconds)
            if (onSite && !load.IsEmpty && tilt > 0.5f && !gBedOn && (!sim.WindowValid || !sim.Covers(c, 6f))) { GrainGround.Site = site; sim.Center(c); gWindowCameAt = Time.fixedTime; }
            // (Nov 28 2026, "the little dump trucks have the old clod model") the window reaching the box is enough: out in the country the
            // ground is in pieces, and a truck parked on the piece next to the one the excavator was digging kept its old heap of dirt
            // (Dec 8 2026, "after driving like a couple meters i lost like 90% of my load of gravel it just keeps getting redrawn") the box
            // let go of its grains only once its middle was 2 m from the window's edge: a long box's back end was already out past it, and
            // the grains there went into the ground. It lets them go while the whole box is still well inside, and takes them on again
            // only further in (not on and off at the edge)
            float edge = 2f;
            if (BedEdgeClear && bedVolume != null) { var e = bedVolume.bounds.extents; edge = Mathf.Sqrt(e.x * e.x + e.z * e.z) + (gBedOn ? 3.5f : 4.5f); }
            bool covered = onSite && sim.WindowValid && (GrainGround.Site == site || !BedSameGround) && sim.Covers(c, edge);
            // (Nov 29 2026, "the dumptruck still uses the old model. intell i go to dump it changes") parked beside the excavator being
            // worked but past the edge of the grain window (it follows the bucket, and moves only when the bucket nears its edge), the box
            // took the clods poured into it as the old heap of dirt. A box within the bucket's reach brings the window over the two of them
            // (Nov 29 2026, "fix the multiplayer issues with it") a friend's excavator too: on their game the dirt they pour into your truck
            // is sent to yours (it's your truck), and here it went in as the old heap, as nothing of ours was digging to bring the window
            if (onSite && !covered && sim.WindowValid && BedPullsWindow && Time.time - gPullAt > 2f)
            {
                foreach (var v in VehicleBase.All)
                {
                    if (!(v is MiniExcavator ex) || ex == null || ex.bucketTip == null || !(ex.GrainWorked || (ex.NetRemote && ex.NetRemoteDriven))) continue;
                    Vector3 b = ex.bucketTip.position;
                    float dx = b.x - c.x, dz = b.z - c.z;
                    if (dx * dx + dz * dz > PullReach * PullReach) continue;
                    gPullAt = Time.time;
                    sim.Center((b + c) * 0.5f); gWindowCameAt = Time.fixedTime;
                    covered = sim.WindowValid && sim.Covers(c, 2f);
                    break;
                }
            }
            // dirt coming into the box from anything (a friend's bucket, sent from their game; a loader; a chute) while the window's elsewhere,
            // or there's none yet on this game: the window comes to the box, and the dirt is grains in it, not a heap until you tip it
            if (onSite && !covered && BedPullsWindow && Time.time - gLoadCameAt < 1.5f && Time.time - gPullAt > 2f)
            {
                gPullAt = Time.time;
                GrainGround.Site = site; sim.Center(c); gWindowCameAt = Time.fixedTime;
                covered = sim.WindowValid && sim.Covers(c, 2f);
            }
            // (Dec 4 2026, "make sure dumping a large dump trucks is smooth") the window brought over on this step: the load is made
            // grains two steps on, not in the same one. The two together were one long frame as a hauled truck's box started up
            if (covered && !gBedOn && SpreadBedOn && Time.fixedTime - gWindowCameAt < Time.fixedDeltaTime * 1.5f && Time.fixedTime >= gWindowCameAt) return;
            if (covered && !gBedOn) BedOn(sim);
            else if (!covered && gBedOn) BedOff(sim);
            if (!gBedOn) return;
            BedPose(out var p, out var q);
            gBed.Set(p, q);
            BedBoxes(p, q);
            // grains the window took with it when it moved (the truck still in it): back into the box
            if (gBed.BankedTotal > 0) sim.QueueRestore(gBed, gBed.Banked);
            // level, the load rests and rides with the truck. Tipping, it holds on the steel (dirt grips a dump box: it doesn't creep off
            // a few degrees up) until the box is steep enough to break it loose, BreakLoose degrees; then the steel's slick and the dirt
            // no longer sticks together (like a tipped bucket's), and the whole load slides at once, gathering speed, and shoots out
            bool loose = tilt >= BreakLoose;
            gBed.carry = tilt < 6f; gBed.hold = true; gBed.shed = loose; gBed.letGo = !gBed.carry;
            gBed.friction = gBed.carry ? 0.35f : loose ? 0.1f : 0.6f;
            SyncGrainLoad(sim);
        }

        /// <summary>(tests) false: the box keeps its grains till its middle is 2 m from the window's edge (the way before).</summary>
        public static bool BedEdgeClear = System.Environment.GetEnvironmentVariable("OLD_BED_EDGE") != "1";

        /// <summary>(tests, OLD_FROZEN_AT=1: false) the frozen load's clods placed against the box as it is now, not as the grains last had it.</summary>
        public static bool FrozenFromSolved = System.Environment.GetEnvironmentVariable("OLD_FROZEN_AT") != "1";

        /// <summary>How steep (degrees) a dump box has to be before its load breaks loose and slides out.</summary>
        public static float BreakLoose = 30f;

        /// <summary>The tool's frame: the middle of the bed volume, its -y up out of the box (the way the grains expect a container's mouth).</summary>
        void BedPose(out Vector3 pos, out Quaternion rot)
        {
            var vt = bedVolume.transform;
            pos = vt.TransformPoint(bedVolume.center);
            rot = vt.rotation * Quaternion.Euler(180f, 0f, 0f);
        }

        void BedOn(GrainSim sim)
        {
            gBed = sim.AddTool(); if (gBed == null) return;
            BedOns++;
            gBed.KeepBankedPts = true; FrozenLoads.Clear(this); frozenVol = -1f;
            gBed.follow = bedVolume.transform; gBed.followPos = bedVolume.center; gBed.followRot = Quaternion.Euler(180f, 0f, 0f);
            gBed.owner = this; gBed.hasOwner = true; gBed.carry = true; gBed.hold = true; gBed.shed = false; gBed.friction = 0.35f;
            gBed.settle = true;   // (Dec 10 2026: the load settles into a mound of clods, not a sticky cloud: see GrainTool.settle)
            BedPose(out var p, out var q);
            gBed.Set(p, q);
            BedBoxes(p, q);
            gBedOn = true; gBankShown = false;
            ShowLoadAs(false);
            // what the box holds (a saved load, the count kept while it was away, or clods from before) is grains now, packed in from the floor
            int total = 0;
            float v = Mathf.Max(0f, load.volume - load.rock);
            if (v > GrainSim.Vg * 0.5f)
            {
                float sand = Mathf.Clamp(load.sand, 0f, v), gravel = Mathf.Clamp(load.gravel, 0f, v - sand), clay = Mathf.Clamp(load.clay, 0f, v - sand - gravel), top = v - sand - gravel - clay;
                gCount[GrainSoil.Topsoil] = Mathf.RoundToInt(top / GrainSim.Vg); gCount[GrainSoil.Clay] = Mathf.RoundToInt(clay / GrainSim.Vg);
                gCount[GrainSoil.Sand] = Mathf.RoundToInt(sand / GrainSim.Vg); gCount[GrainSoil.Gravel] = Mathf.RoundToInt(gravel / GrainSim.Vg);
                for (int k = 0; k < 4; k++) total += gCount[k];
                gMix = load; gMixAt = Time.time;
                gBed.BankedGold = load.goldGrams;
                sim.QueueRestore(gBed, gCount);
            }
            GrainVisuals();
        }

        void BedOff(GrainSim sim)
        {
            if (gBed != null && sim != null)
            {
                // the grains in the box leave with it: counted per soil, out of the sim
                if (gBed.active) { if (BedEdgeClear) sim.BankToolAll(gBed, 0.3f); else sim.BankTool(gBed); }
                sim.RemoveTool(gBed);      // (what wasn't yet put back in goes back into the count)
                int n = gBed.BankedTotal;
                if (n > 0)
                {
                    var l = new MaterialLoad();
                    for (int k = 0; k < 4; k++) if (gBed.Banked[k] > 0) l.Add(GrainSoil.Load(k, gBed.Banked[k] * GrainSim.Vg, gBed.BankedGold * gBed.Banked[k] / n));
                    l.rock = 0f; float rock = load.rock;
                    load = l; if (rock > 0f) { load.rock = rock; load.volume += rock; }
                }
                else { float rock = load.rock; load = new MaterialLoad(); if (rock > 0f) { load.rock = rock; load.volume = rock; } }
                // (Dec 7 2026, "after driving for a second the load turns from normal to this and shrinks") its clods are shown just as they lay,
                // riding in the box, not the old striped heap, until they're grains again or the load changes
                if (n > 0 && gBed.BankedPts.Count > 0 && bedPivot != null && FrozenShow)
                {
                    // (Dec 10 2026) each clod's place taken in the box as the grains last had it (the tool's pose they were solved against), then
                    // put in the box as it is now: taken straight from the world against the box now, the box had moved on since the grains'
                    // last step (at 30 km/h, 17 cm a step), and the whole heap was frozen that much back in it
                    var turn = Matrix4x4.Rotate(Quaternion.Inverse(bedPivot.rotation));
                    BedPose(out var nowP, out var nowQ); Quaternion solvedInv = Quaternion.Inverse(gBed.rot);
                    var pts = new List<FrozenLoads.Pt>(gBed.BankedPts.Count);
                    foreach (var b in gBed.BankedPts)
                    {
                        Vector3 w = FrozenFromSolved ? nowP + nowQ * (solvedInv * (b.p - gBed.pos)) : b.p;
                        pts.Add(new FrozenLoads.Pt { l = bedPivot.InverseTransformPoint(w), soil = b.soil, look = turn * GrainSim.LookOf(b.slot) });
                    }
                    FrozenLoads.Set(this, bedPivot, pts); frozenVol = load.volume;
                }
                gBed.BankedPts.Clear();
                System.Array.Clear(gBed.Banked, 0, 4); gBed.BankedGold = 0f;
            }
            gBed = null; gBedOn = false;
            UpdateContents(); GrainVisuals();
        }

        /// <summary>The box's load: the grains in it (counted on the graphics card), in the soils and gold they carry.</summary>
        void SyncGrainLoad(GrainSim sim)
        {
            int n = gBed.Inside + gBed.RestoreInFlight;
            if (Time.time - gMixAt > 0.5f)
            {
                gMixAt = Time.time;
                if (sim.CountHeld(gBed, gCount, out float gold) > 0)
                {
                    int t = gCount[0] + gCount[1] + gCount[2] + gCount[3];
                    var l = new MaterialLoad();
                    for (int k = 0; k < 4; k++) if (gCount[k] > 0) l.Add(GrainSoil.Load(k, gCount[k] * GrainSim.Vg, gold * gCount[k] / t));
                    gMix = l;
                }
            }
            float was = load.volume, rock = load.rock;
            float v = n * GrainSim.Vg;
            var mix = gMix.IsEmpty ? new MaterialLoad(1f, 0f) : gMix;
            load = mix.Scaled(v / Mathf.Max(1e-6f, mix.volume));
            if (rock > 0f) { load.rock = rock; load.volume += rock; }
            if (tilt > 6f && was > load.volume) GrainPoured += was - load.volume;
            UpdateContents();
        }

        /// <summary>The box's steel as boxes in the tool's frame: its floor, sides, headboard and tail lip (thickened outwards, so a grain can't
        /// pass through a thin plate in one step), and the tailgate where it's swung to now. And the cavity, from the floor up to the rim.</summary>
        void BedBoxes(Vector3 pos, Quaternion rot)
        {
            var inv = Quaternion.Inverse(rot);
            var vt = bedVolume.transform; Vector3 ls = vt.lossyScale;
            Vector3 hv = Vector3.Scale(bedVolume.size * 0.5f, new Vector3(Mathf.Abs(ls.x), Mathf.Abs(ls.y), Mathf.Abs(ls.z)));
            if (gRimH <= 0f)
            {
                Vector3 ps = bedPivot.lossyScale;
                gRimH = Mathf.Clamp(bedInnerSize.y * Mathf.Abs(ps.y), 0.2f, 2f * hv.y);
            }
            gBoxes.Clear();
            void Add(Vector3 wc, Vector3 h, Quaternion wq)
            {
                // thicken it away from the middle of the box along its thin side
                int thin = h.x <= h.y && h.x <= h.z ? 0 : (h.y <= h.z ? 1 : 2);
                Vector3 ax = Vector3.zero; ax[thin] = 1f;
                Vector3 axW = wq * ax; if (Vector3.Dot(axW, wc - pos) < 0f) axW = -axW;
                const float grow = 0.12f;
                h[thin] += grow * 0.5f; wc += axW * (grow * 0.5f);
                gBoxes.Add(new GrainTool.Box { c = inv * (wc - pos), h = h + Vector3.one * 0.005f, q = inv * wq });
            }
            foreach (var col in bedPivot.GetComponentsInChildren<BoxCollider>())
            {
                if (col.isTrigger || !col.enabled) continue;
                string nm = col.name;
                if (nm != "Floor" && nm != "Side L" && nm != "Side R" && nm != "Headboard" && nm != "Tail Lip") continue;
                if (tailgate != null && col.transform.IsChildOf(tailgate)) continue;
                var ct = col.transform; Vector3 cs = ct.lossyScale;
                Add(ct.TransformPoint(col.center), Vector3.Scale(col.size * 0.5f, new Vector3(Mathf.Abs(cs.x), Mathf.Abs(cs.y), Mathf.Abs(cs.z))), ct.rotation);
            }
            if (gBoxes.Count == 0)
            {
                // no colliders to go by: the box's own shape from its volume
                Vector3 up = vt.up, fw = vt.forward, rt = vt.right; Quaternion r = vt.rotation;
                Add(pos - up * (hv.y + 0.03f), new Vector3(hv.x, 0.03f, hv.z), r);
                Add(pos - up * (hv.y - gRimH * 0.5f) + rt * (hv.x + 0.03f), new Vector3(0.03f, gRimH * 0.5f, hv.z), r);
                Add(pos - up * (hv.y - gRimH * 0.5f) - rt * (hv.x + 0.03f), new Vector3(0.03f, gRimH * 0.5f, hv.z), r);
                Add(pos - up * (hv.y - gRimH * 0.5f) + fw * (hv.z + 0.03f), new Vector3(hv.x, gRimH * 0.5f, 0.03f), r);
            }
            if (tailgate != null)
            {
                // the gate hangs from its hinge along the top of the back: a plate the width of the box down to the floor
                float gw = hv.x + 0.04f, gh = (tailgateHeight > 0.05f ? tailgateHeight : gRimH * 0.95f) * 0.5f;
                Add(tailgate.position - tailgate.up * gh, new Vector3(gw, gh, 0.025f), tailgate.rotation);
            }
            gBed.SetBoxes(gBoxes);
            gBed.capMin = new Vector3(-hv.x, hv.y - gRimH, -hv.z);
            gBed.capMax = new Vector3(hv.x, hv.y, hv.z);
            // (tipped, what's above the floor reaches out behind the box, over the pile it pours: only what's in the box is its load then)
            // (Nov 28 2026: until it breaks loose: a heaped load held in place as the box starts up is still all in it; the load read 20 % less at 6 deg)
            gBed.heapAbove = tilt < BreakLoose ? 0.6f * gRimH : 0f;
        }

        /// <summary>Dirt arriving from anything else (a loader's clods, a chute): grains on top of what's in the box, where it came in.</summary>
        bool GrainReceive(in MaterialLoad l)
        {
            var sim = GrainSim.I;
            if (!gBedOn || sim == null || gBed == null) return false;
            float v = l.volume - l.rock;
            if (v <= GrainSim.Vg * 0.5f) return false;
            BedPose(out var p, out var q);
            float fill = Mathf.Clamp01(load.volume / Mathf.Max(0.01f, capacity)) * gRimH;
            float r = GrainSim.GrainR, sp = 2.05f * r;
            Vector3 mn = gBed.capMin, mx = gBed.capMax;
            float grade = l.goldGrams / Mathf.Max(1e-6f, v);
            float sand = Mathf.Clamp(l.sand, 0f, v), gravel = Mathf.Clamp(l.gravel, 0f, v - sand), clay = Mathf.Clamp(l.clay, 0f, v - sand - gravel);
            float[] vols = { v - sand - gravel - clay, clay, sand, gravel };
            int nx = Mathf.Max(1, Mathf.FloorToInt((mx.x - mn.x - 2f * r) / sp)), nz = Mathf.Max(1, Mathf.FloorToInt((mx.z - mn.z - 2f * r) / sp));
            int slot = 0;
            Vector3 vel = rb != null ? rb.linearVelocity : Vector3.zero;
            for (int k = 0; k < 4; k++)
            {
                int n = Mathf.RoundToInt(vols[k] / GrainSim.Vg);
                for (int i = 0; i < n; i++, slot++)
                {
                    int layer = slot / (nx * nz), cell = slot % (nx * nz);
                    // (tool frame: -y is up out of the box)
                    Vector3 lp = new Vector3(mn.x + r + (cell % nx + 0.5f) * sp, mx.y - fill - r - 0.02f - layer * sp, mn.z + r + (cell / nx + 0.5f) * sp);
                    sim.SpawnRaw(p + q * lp, vel, k, false, grade * GrainSim.Vg);
                }
            }
            load.Add(l); UpdateContents();
            return true;
        }

        /// <summary>How the load is shown: grains (nothing of the box's own), the heap (a load kept as a count while the grains are elsewhere), or the clods.</summary>
        void ShowLoadAs(bool heap)
        {
            gBankShown = heap;
            bool clods = !gBedOn && !heap;
            if (clumps != null)
            {
                if (!clods && clumps.enabled) { clumps.ClearSilently(); clumps.enabled = false; }
                else if (clods && !clumps.enabled) clumps.enabled = true;
            }
            if (bedContents != null) foreach (var r in bedContents.GetComponentsInChildren<Renderer>(true)) r.enabled = heap;
            if (bedMound != null) foreach (var r in bedMound.GetComponentsInChildren<Renderer>(true)) r.enabled = heap;
        }

        /// <summary>Every frame: which way the load is shown (see ShowLoadAs).</summary>
        void GrainVisuals()
        {
            if (gBedOn) { if (gBankShown || (clumps != null && clumps.enabled)) ShowLoadAs(false); return; }
            if (frozenVol >= 0f)
            {
                if (!load.IsEmpty && Mathf.Abs(load.volume - frozenVol) <= 0.03f * Mathf.Max(0.1f, frozenVol) && tilt < 2f && FrozenLoads.Has(this))
                {
                    if (clumps != null && clumps.enabled) { clumps.ClearSilently(); clumps.enabled = false; }
                    if (gBankShown) { gBankShown = false; if (bedContents != null) foreach (var r in bedContents.GetComponentsInChildren<Renderer>(true)) r.enabled = false; if (bedMound != null) foreach (var r in bedMound.GetComponentsInChildren<Renderer>(true)) r.enabled = false; }
                    return;
                }
                FrozenLoads.Clear(this); frozenVol = -1f;
                ShowLoadAs(GrainBedWanted && !load.IsEmpty);
            }
            bool heap = GrainBedWanted && !load.IsEmpty;
            if (heap != gBankShown || (clumps != null && clumps.enabled == heap)) ShowLoadAs(heap);
        }
    }
}
