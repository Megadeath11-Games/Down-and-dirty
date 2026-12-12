using FPSBase.Grains;
using FPSBase.Mining;
using UnityEngine;

namespace FPSBase.Vehicles
{
    /// <summary>
    /// The excavator on grain dirt (`-graindirt`: Nakusp Logging's grains, see Grains/GrainSim.cs). The bucket's steel is a
    /// set of boxes the grains collide with; everything the bucket cuts becomes grains of the same volume and gold in the
    /// slab it came from (Nakusp's "reference dig": whatever part of the bucket cut it, whichever way it moved); the bucket
    /// carries the grains that rest in it, and they pour out when it's tipped. The load number follows the grains in it.
    /// Off (the default), nothing here runs and the bucket works with clods as before.
    /// </summary>
    public partial class MiniExcavator
    {
        GrainTool gTool; bool gMode; float gGrade; Quaternion gFrame = Quaternion.identity; Vector3 gScale = Vector3.one;
        /// <summary>The bucket is on grain dirt now.</summary>
        public bool GrainMode => gMode;
        /// <summary>Someone's working it (in the seat, or a test at the controls): it's the machine the grain window follows.</summary>
        public bool GrainWorked => gMode && (Occupied || testInputs.HasValue);
        public GrainTool GrainToolNow => gTool;
        /// <summary>(tests) dirt the bucket has turned into grains, m3.</summary>
        public float GrainCut { get; private set; }
        /// <summary>(tests) false: the linkage ears inside the bucket count as steel for the grains too.</summary>
        public static bool GrainEarsOff = true;
        /// <summary>The grid a drawn bucket's steel is built on: this many cells along the bucket's longest side, and the most boxes it's merged into.</summary>
        public static int GrainBucketCells = 14, GrainBucketMaxBoxes = 40;
        /// <summary>(tests) bucket sample points left out as the ears.</summary>
        public int GrainEarPoints { get; private set; }
        bool GrainsWanted => GrainDig.Wanted && bucketPivot != null && shellLocal != null && bucketTip != null && !HitchEmpty; // (no bucket on the quick hitch: no steel for the clods)

        /// <summary>Every physics step, before the grains step: the bucket's steel where it is now.</summary>
        void GrainFixed(float dt)
        {
            bool want = GrainsWanted && (Occupied || testInputs.HasValue || gMode);
            if (want && !gMode) GrainsOn();
            else if (!want && gMode) GrainsOff();
            if (!gMode) return;
            var sim = GrainSim.I;
            if (sim == null) { GrainsOff(); return; }
            GrainPose(out var p, out var q);
            if (ArmSmooth) ArmPoseSmooth(ref p, ref q);
            // only the machine being worked moves the grain window (two pulling it about would throw each other's dirt away)
            if ((Occupied || testInputs.HasValue) && !sim.Covers(p, 10f)) { GrainGround.Site = DigSite.At(p); sim.Center(p); }
            if (!sim.Covers(p, 0f)) { GrainsOff(); return; }
            gTool.Set(p, q);
            FreeSteelGrains(sim);
            if (gTool.BankedTotal > 0) sim.QueueRestore(gTool, gTool.Banked);
            // held in an upright bucket; tipped (the mouth turned down) or opened past the dump angle, it's free to pour out.
            // Bucket steel is smooth: dirt slides off it
            Vector3 mouthW = q * Vector3.down;
            float mouthUp = Vector3.Dot(mouthW, Vector3.up);
            MouthUp = mouthUp; TeethUp = (q * Vector3.forward).y;
            // (Nov 29 2026, "the jitter it happened when I swung right after I dug while still curling in") a bucket being curled in holds
            // its load against its back even while its mouth still faces forward: it carries it. Only carried once the mouth faced up, the
            // load in a bucket curling in from the cut was let go on slick steel as if it were being dumped, and a swing threw it about
            if (bucket < gLastBucket - 0.02f) gCurlInAt = Time.time;
            gLastBucket = bucket;
            bool curlingIn = CurlCarries && Time.time - gCurlInAt < 0.4f && mouthUp > -0.5f;
            gTool.carry = (mouthUp > 0.3f || curlingIn) && bucket <= dumpAngle;
            // (tipped to dump, the steel is slicker still and the dirt in it no longer sticks together: a clump wedged between the
            // side plates hung in the bucket)
            // (Nov 28 2026, "from when the clods are locked in the bucket to when im dumping they kinda of pop and start to fall when my bucket
            // gets uncurled and it looks un natural") slicker bit by bit as it tips, not all at once: let go at one angle with the steel gone
            // slick in the same step, the whole load dropped out as one lump at nearly the speed of a free fall. Now it starts to slide
            // at the front as the bucket tips and pours out over the lip
            gTool.friction = !GentleDump ? (gTool.carry ? 0.3f : 0.08f) : gTool.carry ? Mathf.Lerp(0.3f, 0.5f, Mathf.Clamp01((mouthUp - 0.3f) / 0.4f)) : Mathf.Lerp(0.3f, 0.08f, Mathf.Clamp01((0.3f - mouthUp) / 0.6f));
            gTool.shed = true; gTool.hold = true;
            // (Nov 27 2026, "swinging back to the hole the dirt clings to the bucket till I stop") tipped, the steel lets go: dirt touching it isn't
            // held still against it (the rest damper), so it falls out of a bucket that's still swinging
            gTool.letGo = !gTool.carry;
            // (Nov 28 2026, "the clods jitter in the bucket and constantly fall out when swinging") lifted clear of the ground, the load is packed
            // in and rides with the bucket; in the ground (digging, filling) the grains move as before
            var tipSite = DigSite.At(bucketTip.position);
            // (only while it's upright: tipping toward the dump the load comes loose first, so it's already moving with the steel's
            // slope as you uncurl, not held rigid to the last moment)
            // (opened 20 degrees from the tightest it's been curled with the load in: a bucket swung round curled right in stays packed)
            gCurl = gTool.carry ? Mathf.Min(gCurl, bucket) : bucket;
            bool tipping = GentleDump && mouthUp < PackUp && bucket > gCurl + 20f;
            // (Nov 29 2026) packed too once it's stopped cutting, low by the bank or not: curled in out of the cut and swung at once, the
            // load was still solved loose (the teeth not yet 0.3 m clear of the ground) and rattled about in the bucket with the swing
            bool outOfCut = PackOutOfCut && Time.time - gCutAt > 0.3f;
            bool lifted = PackedLoads && (outOfCut || tipSite == null || bucketTip.position.y > tipSite.SurfaceY(bucketTip.position) + 0.3f);
            gTool.packed = gTool.carry && lifted && !tipping;
            // (Nov 29 2026, "i want the bucket to not lock the clods just hold them in there with a resistance. so they dont like pop when i
            // reach that point when they are unlocked. the clods that dont get locked kinda of jitter when swinging or curling") the load
            // isn't locked to the bucket and let go at one angle: every clod in it is held by a force, four times its weight in a bucket
            // that's upright or anywhere near (it rides round a swing as one), less and less once the mouth is tipped right over toward
            // the dump, none once it faces down. So the first clods start to slide, from still, where their weight first beats the hold, and the pour builds as
            // the bucket opens. Curled in tight (the teeth up, the mouth toward the machine) it holds for longer, as it did
            gTool.resist = ResistHold;
            if (ResistHold)
            {
                float teethUp = TeethUp;
                float s = teethUp >= 0f ? Mathf.Clamp01((mouthUp + 0.3f) / 0.5f) : Mathf.Clamp01((mouthUp - ResistGone) / (ResistFull - ResistGone));
                float hg = ResistG * s * s;
                // (in the cut and curling up out of it the hold is as strong as lifted: at about a clod's own weight, a bucket curled up
                // through the dirt came out with a third of what the old carry brought up)
                if (!lifted) hg = Mathf.Min(hg, ResistDigG);
                if (curlingIn) hg = Mathf.Max(hg, ResistDigG);
                // (opened right out past the dump angle it holds nothing, whichever way the arm has the mouth facing; fading over 20 degrees)
                hg *= Mathf.Clamp01((dumpAngle + 20f - bucket) / 20f);
                gTool.resistAcc = hg * Physics.gravity.magnitude;
                gTool.packed = false;
                HoldG = hg;
            }
            // (Dec 2026, "i think we remove the resistance and just make the bucket perfect ... they should stick together on there own not
            // requiring external assistance from a resistance or locking them in manually") no force holds the load at all: the bucket's
            // steel, the clods' own friction and how they stick to each other (more when damp, wet or clay) are all that keeps it in.
            // Jerk the bucket and what its momentum takes out comes out
            if (FreeBucket) { gTool.resist = true; gTool.resistAcc = 0f; gTool.packed = false; gTool.hold = false; HoldG = 0f; }
            // the load: the grains resting in the bucket (and their weight on the machine)
            float vol = (gTool.Inside + gTool.RestoreInFlight) * GrainSim.Vg;
            bucketLoad = new MaterialLoad(Mathf.MoveTowards(bucketLoad.volume, vol, Mathf.Max(0.02f, 4f * bucketCapacity) * dt), 0f);
            bucketLoad.goldGrams = bucketLoad.volume * gGrade;
            // (its weight on the machine: with the arm's own, see MiniExcavatorWeight.cs; the old way, here)
            if (!rb.isKinematic && !ArmWeight) rb.AddForceAtPosition(Vector3.down * (vol * 1600f * Physics.gravity.magnitude), p, ForceMode.Force);
            // (Nov 28 2026, "i feel like the resistance isent quiet right yet") the clods hold the bucket back: what they push on the steel,
            // less the weight of the load it carries, against what the arm can break out (about two thirds of the machine's weight). On
            // grain dirt only the ground's cutting slowed the arm; shoving a full bucket on through a heap of clods didn't
            if (GrainResist && gTool.Updates > 0)
            {
                float g = Physics.gravity.magnitude;
                Vector3 push = gTool.Force + Vector3.up * (gTool.Inside * GrainSim.GrainMass * g);
                float breakout = 0.65f * Mathf.Max(1000f, rb.mass) * g;
                GrainPush = Mathf.Lerp(GrainPush, Mathf.Clamp01(push.magnitude / breakout), Mathf.Clamp01(dt * 8f));
                if (GrainPush > 0.35f) HeapDrag = Mathf.Max(HeapDrag, Mathf.Clamp01((GrainPush - 0.35f) / 0.65f) * 0.5f * ResFull); // (gently: a bucket in fresh-cut clods always has some on it)
            }
        }

        /// <summary>(tests) false: clods caught inside the bucket's steel stay there (the way before).</summary>
        public static bool SteelFree = true;
        /// <summary>(tests) clods moved out of the bucket's steel so far.</summary>
        public int SteelFreed { get; private set; }
        int steelAt, steelNb; Quaternion[] steelInv; float[] steelRad; bool[] steelFlat;
        System.Collections.Generic.Dictionary<int, int> steelSeen = new System.Collections.Generic.Dictionary<int, int>(), steelNext = new System.Collections.Generic.Dictionary<int, int>();
        static readonly System.Collections.Generic.List<(GrainTool t, Vector3 p, Quaternion q)> steelTools = new System.Collections.Generic.List<(GrainTool t, Vector3 p, Quaternion q)>();

        // (Dec 2026: on the new 20 t, now and then, a few dozen clods ended up in the middle of the plates by the bucket's hinge, still marked
        // as carried, and rode there for good: through a swing, through a dump, 0.04 m3 that never came out.) A clod whose middle has been
        // inside the bucket's steel for a second or more is put at the mouth of the bucket instead: it drops onto the load, or out with it.
        // Looked at a couple of times a second, on the copy of the clods that's read back anyway
        void FreeSteelGrains(GrainSim sim)
        {
            if (!SteelFree || gTool == null || gTool.boxes.Count == 0) return;
            float r = GrainSim.GrainR;
            // (the copy can be a step off the bucket's place in it: swung fast, the bucket goes 9 cm a step, and every clod riding by
            // its leading plate looked 9 cm inside it, was "freed", and a tenth of the load was thrown out over a swing. A clod only
            // counts as in the steel deeper than the bucket moves in a step and a half; moving faster than that, none are looked at)
            float slip = Mathf.Max(
                (gTool.pos + gTool.rot * gTool.capMin - (gTool.posPrev + gTool.rotPrev * gTool.capMin)).magnitude,
                (gTool.pos + gTool.rot * gTool.capMax - (gTool.posPrev + gTool.rotPrev * gTool.capMax)).magnitude);
            float deepAt = 0.03f + 1.5f * slip;
            if (deepAt > 0.065f) return;
            int n = sim.NetCopy(out var pos, out _, out var st, out _, out _);
            if (n == 0) return;
            // (the bucket where it was when that copy of the clods was read)
            sim.NetCopyTools(steelTools);
            bool have = false; Vector3 tp = default; Quaternion tq = default;
            foreach (var c in steelTools) if (c.t == gTool) { tp = c.p; tq = c.q; have = true; break; }
            if (!have) return;
            // (a fiftieth of the clods a step, the lot every second, and each against only the plates it's near: every clod against
            // every plate in one step was 200 000 box tests with a full bucket, a hitch of its own twice a second; a twentieth a step
            // still cost a fifth of a millisecond a frame)
            int nb = gTool.boxes.Count;
            if (steelInv == null || steelInv.Length < nb) { steelInv = new Quaternion[nb]; steelRad = new float[nb]; steelFlat = new bool[nb]; steelNb = 0; }
            if (steelAt == 0 || steelNb != nb)
            {
                steelNb = nb;
                for (int k = 0; k < nb; k++) { var bq = gTool.boxes[k].q; steelInv[k] = Quaternion.Inverse(bq); steelFlat[k] = Quaternion.Angle(bq, Quaternion.identity) < 0.05f; steelRad[k] = gTool.boxes[k].h.sqrMagnitude; }
            }
            Quaternion inv = Quaternion.Inverse(tq);
            Vector3 lo = gTool.capMin - Vector3.one * 0.4f, hi = gTool.capMax + Vector3.one * 0.4f;
            if (steelAt >= n) steelAt = 0;
            int end = Mathf.Min(n, steelAt + Mathf.Max(64, n / 50 + 1)), moved = 0;
            for (int i = steelAt; i < end; i++)
            {
                if ((st[i] & 1u) == 0u || !sim.SlotAlive(i)) continue;
                Vector3 l = inv * ((Vector3)pos[i] - tp);
                if (l.x < lo.x || l.x > hi.x || l.y < lo.y || l.y > hi.y || l.z < lo.z || l.z > hi.z) continue;
                float depth = 0f;
                for (int k = 0; k < nb; k++)
                {
                    var bx = gTool.boxes[k]; Vector3 d = l - bx.c;
                    if (d.sqrMagnitude > steelRad[k]) continue;
                    Vector3 q = steelFlat[k] ? d : steelInv[k] * d;
                    float dk = Mathf.Min(bx.h.x - Mathf.Abs(q.x), Mathf.Min(bx.h.y - Mathf.Abs(q.y), bx.h.z - Mathf.Abs(q.z)));
                    if (dk > depth) depth = dk;
                }
                if (depth < deepAt) continue;
                steelSeen.TryGetValue(i, out int seen); seen++;
                if (seen < 3 || moved >= 8) { steelNext[i] = seen; continue; }
                // out at the mouth (the tool's -y), over the middle of the bucket, clear of every plate
                Vector3 to = new Vector3(Mathf.Clamp(l.x, gTool.capMin.x + 0.15f, gTool.capMax.x - 0.15f), gTool.rimY - 1.5f * r,
                    Mathf.Clamp(l.z, Mathf.Lerp(gTool.capMin.z, gTool.capMax.z, 0.3f), Mathf.Lerp(gTool.capMin.z, gTool.capMax.z, 0.8f)));
                for (int k = 0; k < 12 && SteelDepth(to) > -r; k++) to.y -= r;
                Vector3 w = gTool.pos + gTool.rot * to;
                if (sim.Relocate(i, pos[i], w, rb != null ? rb.GetPointVelocity(w) : Vector3.zero)) { moved++; SteelFreed++; }
                else steelNext[i] = seen;
            }
            steelAt = end;
            // (round the lot: what was seen this time is what's counted from next time; a clod not seen in the steel again starts over)
            if (steelAt >= n) { steelAt = 0; var sw = steelSeen; steelSeen = steelNext; steelNext = sw; steelNext.Clear(); }
        }
        /// <summary>How far inside the bucket's steel a point in the bucket's frame is (m; negative: that far outside it).</summary>
        float SteelDepth(Vector3 l)
        {
            float m = 9f;
            for (int k = 0; k < gTool.boxes.Count; k++)
            {
                var bx = gTool.boxes[k]; Vector3 q = Quaternion.Inverse(bx.q) * (l - bx.c);
                Vector3 d = new Vector3(Mathf.Abs(q.x), Mathf.Abs(q.y), Mathf.Abs(q.z)) - bx.h;
                float sd = Vector3.Max(d, Vector3.zero).magnitude + Mathf.Min(Mathf.Max(d.x, Mathf.Max(d.y, d.z)), 0f);
                if (sd < m) m = sd;
            }
            return -m;
        }

        /// <summary>The tool's frame: on the bucket, its -y out of the mouth and +z along the teeth (the way Nakusp's grains expect a container).</summary>
        void GrainPose(out Vector3 pos, out Quaternion rot) { pos = bucketPivot.position; rot = bucketPivot.rotation * gFrame; }

        /// <summary>(tests) false: the clods see the bucket where the arm's angles put it this frame (the old way).</summary>
        public static bool ArmSmooth = true;
        /// <summary>(tests) how upright the bucket's mouth is (1 = straight up) and its teeth (above 0 = pointing up), as the clods see it.</summary>
        public float MouthUp { get; private set; }
        public float TeethUp { get; private set; }
        // (Nov 29 2026, "the clods that dont get locked kinda of jitter when swinging or curling") the arm's angles change once a drawn
        // frame; the clods step 50 times a second. So the clods saw the bucket move a frame's worth in one of their steps and not at all in
        // the next (at 25 frames a second: double speed, stopped, double speed, stopped; at 60: one step in five at double speed), and
        // every clod that wasn't locked to the steel was knocked about by it. They see the arm now as it was one frame ago, moved evenly
        // from that frame's angles to the next's: the arm's angles of the last few frames are kept with their times, and each step takes
        // the angles for its own time less a frame. The load is drawn moved on to where the bucket's drawn (as before), so nothing trails
        const int JN = 8;
        readonly float[] jT = new float[JN]; readonly Vector4[] jA = new Vector4[JN]; int jCount, jNext; float jLag, jAt, jUse, jNowAt = -1f; Vector4 jNow;
        void LateUpdate() { if (gMode) JointSample(); }
        void JointSample()
        {
            var a = new Vector4(boom, swing, stick, bucket); float t = Time.time;
            if (jCount > 0)
            {
                int last = (jNext + JN - 1) % JN; float d = t - jT[last]; Vector4 da = a - jA[last];
                if (d <= 1e-6f) { jA[last] = a; return; }
                // (placed by a test, or a long stop: not a move to follow through)
                if (Mathf.Abs(da.x) > 20f || Mathf.Abs(da.y) > 20f || Mathf.Abs(da.z) > 20f || Mathf.Abs(da.w) > 20f || d > 0.5f) { jCount = 0; jLag = 0f; jAt = 0f; jUse = 0f; }
                // (a frame behind, and a bit: the longest of the last few frames and a fifth, so a frame that comes late doesn't leave
                // a step with nowhere new to go)
                else { float want = d * 1.2f + 0.002f; jLag = Mathf.Min(0.3f, want > jLag ? want : Mathf.Lerp(jLag, want, 0.03f)); }
            }
            jT[jNext] = t; jA[jNext] = a; jNext = (jNext + 1) % JN; if (jCount < JN) jCount++;
        }
        /// <summary>The bucket's pin and frame for this physics step's own time, less a frame (see above); left as given if there's no history yet.</summary>
        void ArmPoseSmooth(ref Vector3 pos, ref Quaternion rot)
        {
            if (jCount < 2 || upper == null || boomPivot == null || stickPivot == null) return;
            int newest = (jNext + JN - 1) % JN, oldest = (jNext + JN - jCount) % JN;
            // (falling further behind is taken up a tenth of a step at a time: all at once, the bucket stood still for that step)
            jUse = jUse <= 0f ? jLag : Mathf.MoveTowards(jUse, jLag, 0.1f * Time.fixedDeltaTime);
            // (and after a frame that came late, it makes the time up at half speed again, not in one jump: a big bucket's steel going a
            // frame's worth in one step is 20 m/s, and nothing rides that)
            float ts = Mathf.Max(jAt, Time.time - jUse);
            if (jAt > 0f) ts = Mathf.Min(ts, jAt + 1.5f * Time.fixedDeltaTime);
            ts = Mathf.Clamp(ts, jT[oldest], jT[newest]); jAt = ts;
            Vector4 a = jA[newest];
            for (int k = 0; k + 1 < jCount; k++)
            {
                int i0 = (oldest + k) % JN, i1 = (oldest + k + 1) % JN;
                if (ts <= jT[i1]) { a = Vector4.Lerp(jA[i0], jA[i1], Mathf.InverseLerp(jT[i0], jT[i1], ts)); break; }
            }
            jNow = a; jNowAt = Time.time;
            if (!ChainPose(bucketPivot, a, out var cp, out var cq)) return;
            pos = cp; rot = cq * gFrame;
        }
        /// <summary>Where a part of the arm is with the arm at those angles (boom, swing, stick, bucket): from the part up the arm to the machine.</summary>
        bool ChainPose(Transform leaf, Vector4 a, out Vector3 pos, out Quaternion rot)
        {
            Vector3 p = Vector3.zero; Quaternion q = Quaternion.identity; Transform t = leaf;
            for (; t != null && t != transform; t = t.parent)
            {
                Quaternion lr = t == bucketPivot ? Quaternion.Euler(-a.w, 0f, 0f) : t == stickPivot ? Quaternion.Euler(-a.z, 0f, 0f) : t == boomPivot ? Quaternion.Euler(-a.x, 0f, 0f) : t == upper ? Quaternion.Euler(0f, a.y, 0f) : t.localRotation;
                p = t.localPosition + lr * Vector3.Scale(t.localScale, p); q = lr * q;
            }
            pos = default; rot = default;
            if (t == null) return false;
            pos = transform.TransformPoint(p); rot = transform.rotation * q;
            return true;
        }
        /// <summary>For the rest of this machine's steel that pushes clods (its stick and boom): where that part is at the same moment the
        /// bucket's clods see the bucket, so the arm's parts stay together for them. False: use the part where it is.</summary>
        public bool GrainFramePose(Transform frame, out Vector3 pos, out Quaternion rot)
        {
            pos = default; rot = default;
            if (!gMode || !ArmSmooth || jNowAt != Time.time || frame == null) return false;
            return ChainPose(frame, jNow, out pos, out rot);
        }
        /// <summary>(tests) how far the bucket's pin worked out from the arm's angles is from where it really is (m, and degrees), right now.</summary>
        public Vector2 ArmPoseError()
        {
            int c = jCount; float lag = jLag, at = jAt; var t0 = jT[0]; var a0 = jA[0]; var t1 = jT[1]; var a1 = jA[1]; int nx = jNext;
            float use = jUse, nowAt = jNowAt; Vector4 now = jNow;
            jCount = 2; jNext = 2; jT[0] = Time.time - 1f; jT[1] = Time.time + 1f; jA[0] = jA[1] = new Vector4(boom, swing, stick, bucket); jAt = 0f; jLag = 0f; jUse = 0f;
            Vector3 p = Vector3.one * 1e6f; Quaternion q = Quaternion.identity;
            ArmPoseSmooth(ref p, ref q);
            jCount = c; jLag = lag; jAt = at; jT[0] = t0; jA[0] = a0; jT[1] = t1; jA[1] = a1; jNext = nx; jUse = use; jNowAt = nowAt; jNow = now;
            return new Vector2((p - bucketPivot.position).magnitude, Quaternion.Angle(q, bucketPivot.rotation * gFrame));
        }

        void GrainsOn()
        {
            jCount = 0; jAt = 0f; jLag = 0f; jUse = 0f;
            var site = DigSite.At(bucketTip.position);
            if (site == null) return;
            GrainGround.Site = site;
            var sim = GrainSim.Ensure(); if (sim == null) return;
            GrainBoxes();
            GrainPose(out var p, out var q);
            if (!sim.WindowValid || !sim.Covers(p, 10f)) sim.Center(p);
            if (!sim.Covers(p, 0f)) return;
            gTool = sim.AddTool(); if (gTool == null) return;
            gTool.owner = this; gTool.hasOwner = true;
            gTool.follow = bucketPivot; gTool.followPos = Vector3.zero; gTool.followRot = gFrame;
            GrainBoxes(); gTool.Set(p, q);
            gMode = true;
            // the clumps in the bucket are grains now: a load it already holds is poured into it as grains
            if (rockBox != null) rockBox.enabled = false;
            if (bucketLoadVisual != null) bucketLoadVisual.gameObject.SetActive(false);
            if (bucketLoad.volume > 0.002f)
            {
                gGrade = bucketLoad.Grade;
                Vector3 at = p + q * (0.5f * (gTool.capMin + gTool.capMax));
                sim.Emit(at, 0.3f * BucketHalfWidth(), at.y + 0.2f * BucketHalfWidth(), bucketLoad);
                bucketLoad = new MaterialLoad();
            }
        }

        void GrainsOff()
        {
            var sim = GrainSim.I;
            if (gTool != null && sim != null) sim.RemoveTool(gTool);
            // grains the window took out of the bucket as it left: back to a load number
            if (gTool != null && gTool.BankedTotal > 0)
            {
                bucketLoad = new MaterialLoad(gTool.BankedTotal * GrainSim.Vg, gTool.BankedGold);
                System.Array.Clear(gTool.Banked, 0, 4); gTool.BankedGold = 0f;
            }
            else bucketLoad = new MaterialLoad();
            gTool = null; gMode = false;
            if (rockBox != null) rockBox.enabled = true;
        }

        /// <summary>The bucket's steel (the points it digs with) as boxes in the tool's frame, and the cavity it carries dirt in.</summary>
        /// <summary>The bucket's frame for the grains, in its pivot's: -y out of the mouth, +z along the teeth.</summary>
        Quaternion GrainFrameOf()
        {
            var cc = rockBox;
            Vector3 mouthW = cc != null && bucketLoadVisual != null ? (bucketLoadVisual.parent.rotation * cc.mouth).normalized : bucketPivot.up;
            Vector3 mouthL = (Quaternion.Inverse(bucketPivot.rotation) * mouthW).normalized;
            Vector3 sc = bucketPivot.lossyScale;
            Vector3 tipL = Vector3.Scale(sc, bucketPivot.InverseTransformPoint(bucketTip.position)), midL = Vector3.Scale(sc, shellMid);
            Vector3 teeth = Vector3.ProjectOnPlane(tipL - midL, mouthL);
            if (teeth.sqrMagnitude < 1e-6f) teeth = Vector3.ProjectOnPlane(Vector3.forward, mouthL);
            return Quaternion.LookRotation(teeth.normalized, -mouthL);
        }

        /// <summary>How far the mouth has tipped over (1 = facing straight up) when the middle of a load is on its way out, and how far along from the pin to the teeth it leaves.</summary>
        public static float GrainPourUp = 0.35f, GrainPourLip = 0.9f;

        /// <summary>
        /// (Dec 2026) On grain dirt the load slides out over the teeth as the mouth tips over, whatever the bucket's angle is then. With
        /// the stick reached out that's long before the bucket is opened right out, and the dump marker (and a truck parked by it) stood
        /// a couple of metres past where the dirt came down. This is where the teeth are when the mouth has tipped most of the way,
        /// for the boom, stick and swing as they are; opened further than that already, where the teeth are now (`fromCurled`: not that).
        /// </summary>
        public Vector3 GrainPourPoint(bool fromCurled)
        {
            if (bucketTip == null || bucketPivot == null || bucketPivot.parent == null) return DumpPoint(bucket);
            Quaternion pr = bucketPivot.parent.rotation; Vector3 mouthL = (gMode ? gFrame : GrainFrameOf()) * Vector3.down;
            float a = bucketRange.y;
            for (float t = bucketRange.x; t <= bucketRange.y; t += 2f)
                if ((pr * (Quaternion.Euler(-t, 0f, 0f) * mouthL)).y < GrainPourUp) { a = t; break; }
            if (!fromCurled) a = Mathf.Max(a, bucket);
            Vector3 tipLocal = Vector3.Scale(bucketPivot.localScale, bucketPivot.InverseTransformPoint(bucketTip.position));
            Vector3 tip = bucketPivot.parent.TransformPoint(bucketPivot.localPosition + Quaternion.Euler(-a, 0f, 0f) * tipLocal);
            Vector3 at = Vector3.Lerp(bucketPivot.position, tip, GrainPourLip);
            if (!fromCurled) PourLip = at;
            // it comes off the teeth already moving, the bucket still opening outwards, and carries on that way as it falls: three
            // quarters of a metre further out from the machine, out of a 20 t's bucket four metres up
            float reach = (tip - bucketPivot.position).magnitude;
            Vector3 along = bucketPivot.position - (upper != null ? upper.position : transform.position); along.y = 0f;
            if (GrainPourThrow > 0f && along.sqrMagnitude > 1e-4f)
            {
                float floor = float.MinValue;
                int n = Physics.RaycastNonAlloc(at, Vector3.down, pourHits, 14f, ~0, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < n; i++) { var h = pourHits[i]; if (h.collider.transform.IsChildOf(transform)) continue; if (h.point.y > floor) floor = h.point.y; }
                if (floor == float.MinValue) { var s = DigSite.At(at); floor = s != null ? s.SurfaceY(at) : at.y; }
                // (Dec 10 2026, "the drawn indicator in 3rd person is way off") only as far out as it goes falling into a truck's bed: tipped from
                // high over a hole the marker went on out with the drop, 1.8 m past where the load really came down from 7 m up
                float drop = Mathf.Min(Mathf.Max(0f, at.y - floor), GrainPourDropMax);
                at += along.normalized * ((FreeBucket ? GrainPourThrowFree : GrainPourThrow) * Mathf.Sqrt(Mathf.Max(0.1f, reach)) * Mathf.Sqrt(2f * drop / 9.81f));
            }
            return at;
        }
        static readonly RaycastHit[] pourHits = new RaycastHit[24];
        /// <summary>(Dec 10 2026) Where the load leaves the bucket's lip (before it's carried on out as it falls): the dump marker's line starts here.</summary>
        public Vector3 PourLip { get; private set; }
        /// <summary>How fast the load is going forward as it leaves the teeth, m/s for a bucket a metre from pin to teeth (it goes with the square root of that); 0: no throw.</summary>
        public static float GrainPourThrow = 0.9f;
        /// <summary>(Dec 10 2026) The most of the fall that carries the load out (m): from higher it comes down no further out.</summary>
        public static float GrainPourDropMax = 2.5f;
        /// <summary>(Dec 2026) The same with nothing holding the load in: it slides off the floor sooner and faster, and came down 0.6 m past the marker (half of it over the far side of a truck's bed).</summary>
        /// (Dec 8 2026) Since the bucket's room counts full when it's full and the back plate goes up to the hinge (Updates 116-117) the load
        /// leaves faster again: it came down 0.5-0.75 m past the marker, a quarter of it over the far side of a truck parked by it. Now the main
        /// pour comes down within 0.1 m of it. A heaped bucket's heap runs off over the teeth first as it opens, 1-2 m short of that.
        public static float GrainPourThrowFree = 2.15f;

        void GrainBoxes()
        {
            // which way the mouth faces and the teeth point, in the bucket's frame
            gScale = bucketPivot.lossyScale;
            gFrame = GrainFrameOf();
            if (gTool != null) gTool.followRot = gFrame;
            var inv = Quaternion.Inverse(gFrame);
            if (GrainPlates && GrainShapeBoxes(inv, out var plates, out var pMin, out var pMax))
            {
                GrainBoxCount = plates.Count; gSteelBoxes = plates;
                if (GrainPlateCheck != null)
                {
                    // (tests) the plates against the bucket's meshes: mesh points no plate is near, plates no mesh is near
                    var mp = new System.Collections.Generic.List<Vector3>(); var tl = bucketPivot.worldToLocalMatrix;
                    SampleMeshes(bucketPivot, t => t.name.Contains("Load") || t.name.Contains("dirt"), 0.05f, 20000, (w, t) => mp.Add(inv * Vector3.Scale(gScale, tl.MultiplyPoint3x4(w))));
                    float SD(GrainTool.Box bx, Vector3 pt) { Vector3 l = Quaternion.Inverse(bx.q) * (pt - bx.c); Vector3 d = new Vector3(Mathf.Abs(l.x), Mathf.Abs(l.y), Mathf.Abs(l.z)) - bx.h; return Vector3.Max(d, Vector3.zero).magnitude + Mathf.Min(Mathf.Max(d.x, Mathf.Max(d.y, d.z)), 0f); }
                    var sb = new System.Text.StringBuilder(); int miss = 0; var missB = new Bounds(); bool mb = false;
                    foreach (var pt in mp) { float m = 9f; foreach (var bx in plates) m = Mathf.Min(m, SD(bx, pt)); if (m > 0.08f) { miss++; if (!mb) { missB = new Bounds(pt, Vector3.zero); mb = true; } else missB.Encapsulate(pt); } }
                    sb.Append($"{mp.Count} mesh points, {miss} more than 8 cm off any plate (in {missB.min:0.00} .. {missB.max:0.00}); plates far from the mesh:");
                    for (int i = 0; i < plates.Count; i++) { float m = 9f; foreach (var pt in mp) m = Mathf.Min(m, SD(plates[i], pt)); if (m > 0.05f) sb.Append($" #{i} at {plates[i].c:0.00} ({m:0.00} m)"); }
                    GrainPlateCheck(sb.ToString());
                }
                if (gTool == null) return;
                gTool.SetBoxes(plates);
                // the carry reaches out over the heap above the rim (the old boxes' cavity did, down to the teeth), the count a bit beyond
                float h = pMax.y - pMin.y;
                gTool.capMin = pMin - new Vector3(0f, GrainCarryBeyond * h, 0f); gTool.capMax = pMax;
                gTool.heapAbove = 0.3f * h;
                gTool.mound = HeapMound; gTool.rimY = pMin.y;
                gTool.carry = true;
                return;
            }
            // (Dec 2026) a drawn bucket's steel: plates fitted to its faces (MiniExcavatorPlates.cs); the blocks below if it can't be read
            if (GrainFitPlates && GrainFitBoxes()) return;
            if (gTool != null) { gTool.hasLid = false; }
            GrainFitNote = "";
            // the bucket's own plates, teeth and pin, not the linkage ears: on these models they hang down inside the bucket from its
            // top plate to the pin (a real bucket has them on its back), and the grains caught on them like shelves and never poured out
            Transform ear = null;
            foreach (var t in bucketPivot.GetComponentsInChildren<Transform>(true)) if (t.name == "BucketEar") { ear = t; break; }
            var toLocal = bucketPivot.worldToLocalMatrix;
            var list = new System.Collections.Generic.List<Vector3>(); int earPts = 0;
            float step = Mathf.Clamp(0.045f * Mathf.Max(1f, sizeScale), 0.04f, 0.09f);
            bool Skip(Transform t) => (bucketLoadVisual != null && t.IsChildOf(bucketLoadVisual)) || t.name.Contains("Load") || t.name.Contains("dirt");
            SampleMeshes(bucketPivot, Skip, step, 20000, (w, t) =>
            {
                Vector3 l = inv * Vector3.Scale(gScale, toLocal.MultiplyPoint3x4(w));
                if (ear != null && !(t.parent == bucketPivot && t.name == "Mesh") && GrainEarsOff)
                {
                    // the ears: near the line from the pin to the ear marker, and near the middle of the bucket's width
                    Vector3 a = bucketPivot.position, d = ear.position - a; float L = d.magnitude;
                    float u = Mathf.Clamp01(Vector3.Dot(w - a, d) / Mathf.Max(1e-6f, d.sqrMagnitude));
                    Vector3 off = w - (a + d * u);
                    float across = Mathf.Abs(Vector3.Dot(off, bucketPivot.right));
                    if (across < 0.55f * L && (off - bucketPivot.right * Vector3.Dot(off, bucketPivot.right)).magnitude < 0.6f * L) { earPts++; return; }
                }
                list.Add(l);
            });
            if (list.Count < 20) for (int i = 0; i < shellLocal.Length; i++) list.Add(inv * Vector3.Scale(gScale, shellLocal[i]));
            var pts = list.ToArray();
            var b = new Bounds(pts[0], Vector3.zero); foreach (var pt in pts) b.Encapsulate(pt);
            float cell = Mathf.Max(0.04f, Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z)) / GrainBucketCells);
            var boxes = GrainDig.BoxesFromPoints(pts, cell, 0.01f, GrainBucketMaxBoxes);
            gSteelBoxes = boxes;
            GrainEarPoints = earPts;
            if (gTool == null) return;
            gTool.SetBoxes(boxes);
            // the cavity: inside the plates, from the back (+y) out to the mouth (-y); the heap above the rim counts too
            gTool.capMin = new Vector3(b.min.x + cell, b.min.y, b.min.z + cell);
            gTool.capMax = new Vector3(b.max.x - cell, b.max.y - cell, b.max.z - cell);
            gTool.heapAbove = 0.45f * b.size.y;
            gTool.mound = HeapMound; gTool.rimY = b.min.y;
            gTool.carry = true;
        }

        /// <summary>(tests) false: a heaped bucket holds a flat-topped block past its rim (the old way), not a mound.</summary>
        public static bool HeapMound = true;
        /// <summary>(tests) false: the clods push on the bucket but don't slow the arm (the old way).</summary>
        public static bool GrainResist = true;
        /// <summary>How hard the clods push on the bucket, 0..1 of what the arm can break out (smoothed).</summary>
        public float GrainPush { get; private set; }
        /// <summary>(tests) false: what the bucket's back and sides scrape off becomes grains too (the old way), not shoved ground.</summary>
        // (Dec 8 2026, "when swinging and spreading dirt with the bucket i noticed the dirt dosent turn into clods it just moves", "now that clods
        // are optimized up the limit") what the back and sides scrape is clods too again
        public static bool PushAsGround = System.Environment.GetEnvironmentVariable("OLD_SCRAPE_GROUND") == "1";
        /// <summary>(tests) dirt the mouth cut into grains, and dirt the rest of the steel scraped aside, m3.</summary>
        public float GrainScooped { get; private set; }
        public float GrainPushed { get; private set; }

        /// <summary>In grain mode, what the bucket cut: it all becomes grains where it was (a full bucket's extra heaps up in front of it by itself).</summary>
        // what the mouth has sliced into clods lately: a clod cut isn't in the bucket yet (it's falling in, or piling up in front of a
        // full one), so counting only what's inside never filled it and a stick pushed into the bank cut on and on. Kept while it's still
        // cutting (a full bucket shoved on into the bank spills what it cut in front of it, and that's no room made), forgotten over 1.5 s
        // once it's out of the cut
        float gRecent, gRecentAt, gCutAt = -10f;
        /// <summary>How much grain dirt the bucket has, for the room left: what's in it, or what it cut lately less half a bucket (a good
        /// scoop spills some off its heap: that's not the bucket shoved on into the bank) if that's more.</summary>
        // (Dec 2026, "espically with the 20 ton is almost impossible to get a full scoop of dirt in the bucket") The room left went by
        // all the dirt cut since the bucket went in, less half a bucket, for as long as it kept cutting. Digging through loose heaps,
        // or shallow, where half of what's cut slides past the sides and never gets in, it had cut a bucketful and three quarters
        // with the bucket half empty, took itself for heaped full, and cut no more until it was lifted clear. Now it goes by what
        // is really in it, plus what was cut in the last half second and hasn't landed yet. What's cut and doesn't get in is
        // counted on its own (gSpilt, forgotten over a few seconds): past a bucketful of that the cut stops as it did, so a stick
        // shoved on into the bank still can't cut on and on into clods.
        public static bool HeldByInside = true;
        float gFresh, gSpilt, gInsideWas;
        /// <summary>(tests) dirt cut that hasn't got into the bucket (m3, forgotten over a few seconds).</summary>
        public float GrainSpiltNow => gSpilt;
        public float GrainHeld()
        {
            if (HeldByInside)
            {
                float now = Time.time, gap = Mathf.Max(0f, now - gRecentAt);
                gRecentAt = now;
                float inNow = gTool != null ? (gTool.Inside + gTool.RestoreInFlight) * GrainSim.Vg : 0f;
                if (gap > 0f) { gFresh *= Mathf.Exp(-gap / 0.5f); gSpilt *= Mathf.Exp(-gap / 4f); }
                float came = inNow - gInsideWas; gInsideWas = inNow;
                if (came > 0f) gSpilt = Mathf.Max(0f, gSpilt - came);   // (it got in: not spilt)
                if (gSpilt > bucketCapacity * 1.5f) return GrainFullAt;   // (a bucketful and a half lying outside it: no more cut for now)
                return inNow + Mathf.Min(gFresh, gSpilt);
            }
            float from = Mathf.Max(gRecentAt, gCutAt + 0.3f);
            if (Time.time > from) gRecent *= Mathf.Exp(-(Time.time - from) / 1.5f);
            gRecentAt = Time.time;
            float inside = gTool != null ? (gTool.Inside + gTool.RestoreInFlight) * GrainSim.Vg : 0f;
            return Mathf.Max(inside, gRecent - bucketCapacity * 0.5f);
        }

        /// <summary>(tests) what a full bucket spilled over its sides (m3).</summary>
        /// <summary>(tests) off: what's cut past full (counted with what's still to get in) is dropped behind the bucket, as before.</summary>
        public static bool SpillWhenRoomFull = true;
        public float GrainSpilled; Vector3 gSpillTip, gSpillTipNext; float gSpillTipAt = -10f;
        void GrainCarve(DigSite site, MaterialLoad scooped, MaterialLoad pushed, Vector3 sAt, Vector3 pAt)
        {
            var sim = GrainSim.I; if (sim == null) return;
            // (where the teeth were a moment ago, for which way is behind the bucket)
            if (Time.time - gSpillTipAt > 0.25f) { gSpillTip = gSpillTipAt < Time.time - 1f ? bucketTip.position : gSpillTipNext; gSpillTipNext = bucketTip.position; gSpillTipAt = Time.time; }
            GrainHeld(); gCutAt = Time.time;
            float hw = BucketHalfWidth();
            // (Nov 28 2026) a bucket heaped full takes no more: what it cuts past that is shoved aside as ground with the rest, not clods
            if (!scooped.IsEmpty && GrainFullStall && gTool != null)
            {
                // (a little more heaps on the lip: a tenth of the bucket a second, not 5% of it every frame, which was 16 m3 a second)
                // (Dec 7 2026) only once it really is full: counted with what was cut and hasn't got in yet, a 20 t dragged in on the stick
                // alone was "full" two thirds of the way and dropped 2.4 m3 behind it. The cut's still held back by that count (Carve)
                float room = Mathf.Max(0f, GrainFullAt - (SpillWhenRoomFull ? (gTool.Inside + gTool.RestoreInFlight) * GrainSim.Vg : GrainHeld())) + bucketCapacity * 0.1f * Time.deltaTime;
                // (Nov 29 2026, "my frames dip to like 20 when digging with the 70 ton") what a full bucket can't take spills over its sides,
                // as ground: it went with what the back scraped, to where that was shoved, and when that was nothing there was no such
                // place and it went to the map's (0, 0): a heap growing in the middle of the map, and the ground's collider redone from the
                // hole to there, 400 000 points a frame. (Put back where it was cut, or beside it, it slid back in the bucket's way and was
                // cut again, 60 m3 over in 8 s, and that was dig work slowing the arm.) It falls behind the bucket, in the cut it's just made
                if (scooped.volume > room)
                {
                    var keep = scooped.Take(room);
                    Vector3 back = gSpillTip - bucketTip.position; back.y = 0f;
                    if (back.sqrMagnitude < 1e-6f) { back = transform.position - bucketTip.position; back.y = 0f; back = -back; } // (barely moving: the far side, away from the machine)
                    back = back.sqrMagnitude > 1e-6f ? back.normalized : -transform.forward;
                    // (spread across the bucket's width in three, as the scraped dirt is: in one spot it stood up in a spike)
                    float sp = Mathf.Max(site.Cell * 1.5f, hw * 0.5f);
                    Vector3 across = bucketPivot.right; across.y = 0f; across = across.sqrMagnitude > 1e-6f ? across.normalized : Vector3.Cross(Vector3.up, back);
                    var spill3 = scooped.Scaled(1f / 3f);
                    for (int k = -1; k <= 1; k++) site.Deposit(sAt + back * (hw * 1.2f + sp) + across * (k * hw * 0.65f), spill3, sp);
                    GrainPushed += scooped.volume; GrainSpilled += scooped.volume; // (tests)
                    scooped = keep;
                }
            }
            if (!scooped.IsEmpty)
            {
                gGrade = Mathf.Lerp(gGrade, scooped.Grade, Mathf.Clamp01(scooped.volume / Mathf.Max(0.01f, bucketCapacity)));
                // (Dec 2026) what the mouth slices comes loose inside the bucket, behind its cutting edge (GrainSim.EmitInto)
                GrainSim.EmitInto = GrainEmitInside && FreeBucket && gTool != null && gTool.hasLid && gTool.lidTab != null ? gTool : null;
                sim.Emit(sAt, Mathf.Max(site.Cell, hw * 0.8f), sAt.y + Mathf.Max(0.1f, hw * 0.3f), scooped);
                GrainSim.EmitInto = null;
                GrainCut += scooped.volume;
                GrainHeld(); gRecent += scooped.volume; gFresh += scooped.volume; gSpilt += scooped.volume;
            }
            if (!scooped.IsEmpty) GrainScooped += scooped.volume;
            if (pushed.IsEmpty) return;
            GrainPushed += pushed.volume;
            // (Nov 28 2026, "the amount of clods generated when digging feels like its to many compared to how many get into your bucket")
            // only what the mouth slices off becomes clods; what the back and sides of the bucket scrape is shoved aside as ground, spread
            // across the bucket's width, as it was before the grains
            if (PushAsGround)
            {
                float spread = Mathf.Max(site.Cell * 1.5f, hw * 0.4f);
                Vector3 side = bucketPivot.right; var third = pushed.Scaled(1f / 3f);
                for (int k = -1; k <= 1; k++) site.Deposit(pAt + side * (k * hw * 0.6f), third, spread);
                return;
            }
            sim.Emit(pAt, Mathf.Max(site.Cell, hw * 0.6f), pAt.y + Mathf.Max(0.1f, hw * 0.3f), pushed); GrainCut += pushed.volume;
        }

        /// <summary>(tests) false: the bucket's load is held in by a force (the old way, see ResistHold), not left to the steel and itself.</summary>
        public static bool FreeBucket = true;
        /// <summary>(tests) false: the dirt a bucket cuts comes loose on the ground about the cut and is moved up through the steel over it (the old way).</summary>
        public static bool GrainEmitInside = true;
        /// <summary>(tests) false: a lifted bucket's load is locked to it (asleep, rigid) and let go all at once as it tips (the old way).</summary>
        public static bool ResistHold = true;
        /// <summary>The hold's force in an upright bucket and in the cut, in clod weights; how upright the mouth is (1 = straight up) where the hold is whole and where it's gone, tipping toward the dump.</summary>
        // (whole down to 0.35, 70 degrees over: a bucket curled right in on a raised boom and a stick held out has its mouth at 0.4 to 0.5,
        // and the locked load rode there; fading from 0.7 it dribbled away on the way to the truck)
        // (four clod weights, not two and a half: the heap of a load that isn't locked gives a little under what lands and slides on it,
        // and the bucket came up out of a cut with a seventh less; and it fades right round to the mouth facing a bit down, so the
        // weight of the clods beats it at a different moment for each)
        public static float ResistG = 4f, ResistDigG = 4f, ResistFull = 0.35f, ResistGone = -0.3f;
        /// <summary>(tests) the hold's force now, in clod weights.</summary>
        public float HoldG { get; private set; }
        /// <summary>(tests) false: a bucket carries its load only once its mouth faces up, even while it's being curled in (the old way).</summary>
        public static bool CurlCarries = true;
        /// <summary>(tests) false: the load packs only once the teeth are 0.3 m clear of the ground (the old way), not as soon as it's stopped cutting.</summary>
        public static bool PackOutOfCut = true;
        float gLastBucket, gCurlInAt = -10f;
        /// <summary>(tests) the bucket's steel built from its plates (off: from boxes gathered off its meshes).</summary>
        public static bool GrainPlates = true;
        /// <summary>(tests) the shell's thickness (share of the bucket's radius: thinner, 0.1 to 0.13, let the load leak out between its plates as it curled), the side plates' slices (7 the old), each tooth its own (false: one slab).</summary>
        public static float GrainShellT = 0.16f; public static int GrainCheekBands = 12; public static bool GrainTeethEach = true;
        /// <summary>(tests) set to hear how the plates match the bucket's meshes.</summary>
        public static System.Action<string> GrainPlateCheck;
        /// <summary>(tests) how far past the rim the carry reaches, a share of the bucket's depth.</summary>
        public static float GrainCarryBeyond = 0.45f;
        /// <summary>(tests) false: a lifted bucket's grains are held only once they're still (the old rule).</summary>
        public static bool PackedLoads = true;
        /// <summary>(tests) false: the dump as before (packed to the last, slick at once). PackUp: how upright the mouth must be for the load to stay packed.</summary>
        float gCurl;
        public static bool GentleDump = System.Environment.GetEnvironmentVariable("GENTLEDUMP") != "0"; public static float PackUp = 0.7f;
        public int GrainBoxCount { get; private set; }

        /// <summary>
        /// The bucket's steel as the plates it's built of (Editor/FleetBuilder.cs draws the same shape): the shell's inner face
        /// in thin plates along its curve, the side plates, the cutting edge and teeth, the cross bar on its back. Not the pin
        /// or the linkage ears, which on these models hang down inside the mouth and held a shelf of dirt in a tipped bucket.
        /// Smooth plates, not boxes on a grid: steps in the steel caught grains. False if this bucket isn't built that way.
        /// </summary>
        bool GrainShapeBoxes(Quaternion inv, out System.Collections.Generic.List<GrainTool.Box> boxes, out Vector3 capMin, out Vector3 capMax)
        {
            boxes = null; capMin = capMax = Vector3.zero;
            Transform shape = null, tip = null; BoxCollider tool = null;
            foreach (Transform c in bucketPivot) if (c.name == "Bucket") { shape = c; break; }
            if (shape == null) return false;
            foreach (Transform c in shape) { if (c.name == "BucketTip") tip = c; else if (c.name == "Tool Bucket") tool = c.GetComponent<BoxCollider>(); }
            if (tip == null || tool == null) return false;
            float bR = -tip.localPosition.z / 1.12f, bW = tool.size.x / 0.95f;
            if (bR <= 0.05f || bW <= 0.1f) return false;
            // (Nov 28 2026, "refine the hitbox of the bucket because dirt can sit like 5 inches in the air on the side of the bucket") the
            // dirt held off the side plates is the side plates' slices (below); the shell stays 0.16 of the radius thick, never under 12 cm:
            // thinner plates round its curve overlap less, and a curled bucket lost a fifth more of its load between them
            float st = Mathf.Max(0.028f, bR * 0.082f), T = Mathf.Max(0.12f, bR * GrainShellT), W = Mathf.Max(0.1f, st * 1.15f);
            Vector2 V(float x, float y) => new Vector2(x * bR, y * bR);
            void Quad(System.Collections.Generic.List<Vector2> l, Vector2 ctrl, Vector2 end, int steps)
            { Vector2 a = l[l.Count - 1]; for (int i = 1; i <= steps; i++) { float u = i / (float)steps; l.Add((1 - u) * (1 - u) * a + 2 * (1 - u) * u * ctrl + u * u * end); } }
            // the shell's inner face, from the lip along the floor, round the heel and up the back to the top plate
            var inner = new System.Collections.Generic.List<Vector2> { V(-0.48f, -1.02f), V(0.38f, -1.05f) };
            Quad(inner, V(1.04f, -0.96f), V(1.10f, -0.44f), 4);
            Quad(inner, V(1.06f, 0.16f), V(0.42f, 0.28f), 4);
            inner.Add(V(0.10f, 0.34f));
            Vector2 mid = V(0.40f, -0.40f);
            var list = new System.Collections.Generic.List<GrainTool.Box>();
            var sScale = Vector3.Scale(gScale, shape.localScale);
            float lin = (Mathf.Abs(sScale.x) + Mathf.Abs(sScale.y) + Mathf.Abs(sScale.z)) / 3f;
            // a box in the shape's frame (x across the bucket, y up, z = FleetBuilder's x) into the tool's
            Vector3 ToTool(Vector3 c) => inv * Vector3.Scale(gScale, shape.localPosition + shape.localRotation * c);
            void Add(Vector3 c, Vector3 size, Quaternion q)
            {
                list.Add(new GrainTool.Box { c = ToTool(c), h = size * 0.5f * lin + Vector3.one * 0.008f, q = inv * shape.localRotation * q });   // (skin 8 mm, was 2 cm: the load sat on a cushion of air over the steel)
            }
            Vector3 S(Vector2 p) => new Vector3(0f, p.y, p.x);
            for (int i = 0; i + 1 < inner.Count; i++)
            {
                Vector2 a = inner[i], b = inner[i + 1], d = b - a; float len = d.magnitude; if (len < 1e-4f) continue;
                Vector2 n = new Vector2(-d.y, d.x) / len; if (Vector2.Dot(n, (a + b) * 0.5f - mid) < 0f) n = -n;   // out of the cavity
                Vector2 c = (a + b) * 0.5f + n * (T * 0.5f);
                Add(S(c), new Vector3(bW, T, len + T * 0.6f), Quaternion.LookRotation(S(d).normalized, S(n)));
            }
            // the side plates, in slices: each from the front edge of the plate to the back of the shell at that height
            var cheek = new System.Collections.Generic.List<Vector2> { V(-0.16f, 0.12f), V(0.10f, 0.42f), V(0.46f, 0.36f) };
            Quad(cheek, V(1.18f, 0.24f), V(1.22f, -0.44f), 8);
            Quad(cheek, V(1.16f, -1.04f), V(0.42f, -1.14f), 8);
            cheek.Add(V(-0.48f, -1.10f)); cheek.Add(V(-0.08f, -0.46f));
            // (Nov 28 2026) in thinner slices, each as wide as the plate at its middle: 7 slices each as wide as the widest the plate got
            // in it stood out up to a fifth of the bucket's radius past its slanted front edge, and dirt sat on nothing beside the bucket
            int bands = GrainCheekBands; float y0 = -1.14f * bR, y1 = 0.42f * bR, bh = (y1 - y0) / bands;
            for (int k = 0; k < bands; k++)
            {
                float lo = y0 + k * bh, hi = lo + bh, ym = (lo + hi) * 0.5f, xmin = 9f, xmax = -9f;
                for (int i = 0; i < cheek.Count; i++)
                {
                    Vector2 a = cheek[i], b = cheek[(i + 1) % cheek.Count];
                    if ((a.y - ym) * (b.y - ym) > 0f || Mathf.Abs(b.y - a.y) < 1e-6f) continue;
                    float x = Mathf.Lerp(a.x, b.x, (ym - a.y) / (b.y - a.y));
                    xmin = Mathf.Min(xmin, x); xmax = Mathf.Max(xmax, x);
                }
                if (xmax <= xmin) continue;
                foreach (float zs in new[] { -1f, 1f })
                    Add(new Vector3(zs * (bW * 0.5f - st * 1.15f + W * 0.5f), (lo + hi) * 0.5f, (xmin + xmax) * 0.5f), new Vector3(W, bh + 0.02f, xmax - xmin), Quaternion.identity);
            }
            // the cutting edge and the teeth on it, and the cross bar along the back of the top
            Add(new Vector3(0f, -1.06f * bR, -0.42f * bR), new Vector3(bW * 1.04f, st * 1.9f, 0.38f * bR), Quaternion.identity);
            // (Nov 28 2026, "refine the hit box of the teeth make the hit box jagged and follow the teeth exactly") each tooth as it's drawn
            // (Editor/FleetBuilder.cs): its adapter, then the point tapering to its tip, the middle ones further out; dirt goes between them,
            // not onto one slab across the whole width
            int teeth = bW > 2f ? 6 : bW > 1.1f ? 5 : 4;
            if (!GrainTeethEach) Add(new Vector3(0f, -1.06f * bR, -0.70f * bR), new Vector3(bW * 0.9f, st * 2.25f, 0.30f * bR), Quaternion.identity);
            else for (int tI = 0; tI < teeth; tI++)
            {
                float tz = -bW * 0.42f + tI / (float)(teeth - 1) * bW * 0.84f;
                float lead = (1f - Mathf.Abs(tI / (float)(teeth - 1) * 2f - 1f)) * bR * 0.08f;
                Add(new Vector3(tz, -1.06f * bR, -0.56f * bR - lead), new Vector3(bW / (teeth * 2.3f), st * 2.25f, 0.26f * bR), Quaternion.identity);
                float r0 = st * 1.7f, x0 = -0.58f * bR - lead, len = 0.48f * bR;   // the point: radius r0 at x0 down to nothing at x0 - len
                Add(new Vector3(tz, -1.06f * bR, x0 - len * 0.25f), new Vector3(r0 * 1.5f, r0 * 1.5f, len * 0.5f), Quaternion.identity);
                Add(new Vector3(tz, -1.06f * bR, x0 - len * 0.72f), new Vector3(r0 * 0.7f, r0 * 0.7f, len * 0.44f), Quaternion.identity);
            }
            // the wear plates on the outside of the side plates' front edges
            if (GrainTeethEach)
                foreach (float zs in new[] { -bW * 0.5f, bW * 0.5f })
                    Add(new Vector3(zs, -0.76f * bR, -0.28f * bR), new Vector3(st * 1.65f, 0.64f * bR, 0.2f * bR), Quaternion.Euler(0.52f * Mathf.Rad2Deg, 0f, 0f));
            Add(new Vector3(0f, 0.34f * bR, 0.24f * bR), new Vector3(bW * 1.02f, 0.2f * bR, 0.46f * bR), Quaternion.identity);
            boxes = list;
            // the cavity: within the inner face and the side plates, from the back (+y in the tool's frame) out to the mouth
            var bb = new Bounds(ToTool(S(inner[0])), Vector3.zero);
            for (int i = 0; i < inner.Count; i++)
                foreach (float zs in new[] { -1f, 1f })
                    bb.Encapsulate(ToTool(new Vector3(zs * (bW * 0.5f - st * 1.15f), inner[i].y, inner[i].x)));
            capMin = bb.min; capMax = bb.max;
            return true;
        }

        void OnDestroy() { if (gMode) GrainsOff(); }
    }
}
