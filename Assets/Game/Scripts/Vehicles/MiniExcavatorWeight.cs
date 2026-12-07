using FPSBase.Grains;
using UnityEngine;

namespace FPSBase.Vehicles
{
    /// <summary>
    /// (Nov 29 2026, "make the excavators front loaders etc move there weight depending on arm postion etc. like if i have a full
    /// bucket way out i should be able to feel the weight. or if im balancing in the middle of my track and swing my arm around and
    /// extend it i should start to tip that way") The machine's weight is where its parts are. The boom, the stick and the bucket are
    /// about a seventh of an excavator; the centre of its weight moves every physics step by where they've gone from the pose it
    /// balances in (the arm tucked in: there the house's counterweight cancels them and the weight sits over the middle of the
    /// tracks, as it always did), turned with the house. What's in the bucket weighs on the bucket, out where it is. So reaching out
    /// loads the tracks on that side and lightens the others, a full bucket far out more, and perched on a hump the machine tips the
    /// way the arm goes.
    /// </summary>
    public partial class MiniExcavator
    {
        /// <summary>(tests) false: the centre of the machine's weight stays where it was put, whatever the arm does (the old way).</summary>
        public static bool ArmWeight = true;
        /// <summary>The share of the machine's weight in its boom, its stick, and its bucket with the linkage.</summary>
        public static float BoomShare = 0.075f, StickShare = 0.04f, BucketShare = 0.035f;
        Vector3 comBase; Vector3[] armRest; readonly Vector3[] armNow = new Vector3[3];
        /// <summary>(tests) how far the arm has moved the centre of the machine's weight, in the machine's own frame (m).</summary>
        public Vector3 ComShift { get; private set; }
        /// <summary>(tests) what's in the bucket weighs this much on it (N).</summary>
        public float LoadWeight { get; private set; }
        /// <summary>(tests) false: the arm stalls against ground it can't cut and the machine stays put (the old way).</summary>
        public static bool ArmJacks = true;

        /// <summary>Once, with the body and the arm there: where the arm's parts are in the pose the machine balances in.</summary>
        void ArmWeightSetup()
        {
            comBase = rb.centerOfMass;
            if (upper == null || boomPivot == null || stickPivot == null || bucketPivot == null || bucketTip == null) return;
            float b0 = boom, s0 = stick, k0 = bucket, w0 = swing;
            boom = Mathf.Clamp(30f, boomRange.x, boomRange.y); stick = Mathf.Clamp(-120f, stickRange.x, stickRange.y); bucket = Mathf.Clamp(-100f, bucketRange.x, bucketRange.y); swing = 0f;
            ApplyPose();
            armRest = new Vector3[3]; ArmPoints(armRest);
            boom = b0; stick = s0; bucket = k0; swing = w0;
            ApplyPose();
        }

        /// <summary>The middles of the boom, the stick and the bucket, in the house's frame (m).</summary>
        void ArmPoints(Vector3[] o)
        {
            Quaternion inv = Quaternion.Inverse(upper.rotation); Vector3 u = upper.position;
            Vector3 a = boomPivot.position, b = stickPivot.position, c = bucketPivot.position, d = bucketTip.position;
            o[0] = inv * ((a + b) * 0.5f - u); o[1] = inv * ((b + c) * 0.5f - u); o[2] = inv * ((c + d) * 0.5f - u);
        }

        /// <summary>Every physics step the body is live: the weight where the arm has it now, and the load's weight on the bucket.</summary>
        void ArmWeightStep()
        {
            LoadWeight = 0f;
            if (armRest == null) return;
            if (!ArmWeight) { if (ComShift != Vector3.zero) { rb.centerOfMass = comBase; ComShift = Vector3.zero; } return; }
            ArmPoints(armNow);
            Vector3 sh = BoomShare * (armNow[0] - armRest[0]) + StickShare * (armNow[1] - armRest[1]) + BucketShare * (armNow[2] - armRest[2]);
            Vector3 local = Quaternion.Inverse(transform.rotation) * (upper.rotation * sh);
            if ((local - ComShift).sqrMagnitude > 1e-8f) { ComShift = local; rb.centerOfMass = comBase + local; }
            // what's in the bucket: clods by their count, the old dirt by its volume, rocks at stone's weight
            float kg = gMode && gTool != null ? (gTool.Inside + gTool.RestoreInFlight) * GrainSim.GrainMass : bucketLoad.volume * 1600f;
            if (rockBox != null) kg += rockBox.HeldRockVolume * 2600f;
            if (kg < 1f) return;
            LoadWeight = kg * -Physics.gravity.y * suspension.gravityScale;
            rb.AddForceAtPosition(Vector3.down * LoadWeight, (bucketPivot.position + bucketTip.position) * 0.5f, ForceMode.Force);
        }

        // ------------------------------------------------------------------ the machine moving round its bucket

        // (Dec 2026, "the resistance is blocking me from being able to lift up the machine and spin. or push my self up a hill or pull. if
        // my bucket bottom is flat on the ground it should just compact it a little and then start to lift the machine") A bucket pressed
        // into the ground holds where it is there, as far as what's pressing it down lets it grip (the teeth bitten into unbroken ground
        // grip more): moving the arm then moves the machine round it. Pull the stick in and the machine comes to the bucket; swing with
        // the front jacked up on it and the tracks turn under the house; push the boom down on a slope ahead and it helps the machine up.
        // The tracks only grip with the weight that's still on them.
        /// <summary>How hard the bucket grips the ground for each newton pressing it into it; and, its teeth bitten in, a share of the
        /// machine's weight more.</summary>
        public static float BiteMu = 0.8f, TeethBite = 0.25f;
        Vector3 anchor, anchorLocal; bool anchored; float pressS, lastPress = -9f;
        /// <summary>The tracks' grip on the ground (for each newton of the machine's weight still on them).</summary>
        public static float TrackMu = 0.6f;
        /// <summary>(tests) the bucket's planted and holding (and how hard it's pulling or pushing the machine, N).</summary>
        public bool Anchored => anchored;
        public float AnchorPull { get; private set; }
        /// <summary>(tests) times it took hold, and steps it slipped.</summary>
        public int Anchorings { get; private set; }
        public int AnchorSlips { get; private set; }

        /// <summary>The mass a push along `n` at world point `p` has to move: the machine's own, less for the turn the push gives it.</summary>
        float EffMass(Vector3 p, Vector3 n)
        {
            Vector3 a = Quaternion.Inverse(rb.rotation * rb.inertiaTensorRotation) * Vector3.Cross(p - rb.worldCenterOfMass, n); Vector3 I = rb.inertiaTensor;
            return 1f / (1f / rb.mass + a.x * a.x / Mathf.Max(1e-3f, I.x) + a.y * a.y / Mathf.Max(1e-3f, I.y) + a.z * a.z / Mathf.Max(1e-3f, I.z));
        }
        /// <summary>(in DigResistance) the ground pushing up on the bucket at `tip` with `press` N, its teeth bitten in or not.</summary>
        void Anchor(Vector3 tip, float press, bool bitten)
        {
            AnchorPull = 0f;
            if (!ArmJacks || bucketPivot == null) { anchored = false; pressS = 0f; if (angDamp0 >= 0f) Damp(false); return; }
            float dt = Time.fixedDeltaTime;
            // (the bucket bounces on the ground: pressed one step, just clear the next. It holds where it is through that, a moment,
            // and what's pressing it is taken steadily; let go, it lets go)
            if (press > 0f) { pressS = Mathf.Max(press, Mathf.Lerp(pressS, press, dt / 0.1f)); lastPress = Time.fixedTime; }
            else pressS = Mathf.Lerp(pressS, 0f, dt / 0.15f);
            if (press <= 0f && (!anchored || Time.fixedTime - lastPress > 0.3f)) { anchored = false; Damp(false); return; }
            Damp(true);
            // (a point on the bucket, held where it was on the ground, whichever bit of the bucket is bearing hardest from step to step)
            if (!anchored) { anchored = true; anchor = tip; anchorLocal = bucketPivot.InverseTransformPoint(tip); Anchorings++; }
            tip = bucketPivot.TransformPoint(anchorLocal);
            press = pressS;
            float m = rb.mass, w = m * -Physics.gravity.y * suspension.gravityScale;
            Vector3 d = anchor - tip; d.y = 0f;
            Vector3 v = rb.GetPointVelocity(tip); v.y = 0f;
            float k = m * 40f, c = 1.4f * Mathf.Sqrt(k * m);
            // (Dec 4 2026, "when i push down with lower resistance the machine starts to jiggle and freak out") out at the bucket, a push
            // sideways turns the machine more than it shifts it: it has a thirteenth of the machine's mass to move there (a 20 t at full
            // reach). The hold's brake was sized for the whole mass, which is more in a step than stops that little: it threw the bucket
            // back the other way every step, and the machine shook from side to side and round, 4 deg/s each way fifty times a second,
            // for as long as the boom pressed. Sized now for what it moves, and never more than stops it in a step
            if (MiniExcavator.SmoothStall)
            {
                float me = Mathf.Min(EffMass(tip, transform.right), EffMass(tip, transform.forward));
                k = Mathf.Min(k, 0.2f * me / (dt * dt)); c = Mathf.Min(1.4f * Mathf.Sqrt(k * me), 0.8f * me / dt);
            }
            Vector3 f = k * d - c * v;
            float lim = BiteMu * press + (bitten ? TeethBite * w : 0f);
            // (Dec 7 2026) digging with the setting turned down the ground gives round the teeth too: the bucket's hold on it is that much
            // weaker (at 0% a third). Deep in, its pull levered the 50 t's tracks up off the ground
            if (bitten) lim *= 1f - 0.65f * digSoftNow;
            if (f.magnitude > lim)
            {
                // (slipping: the bucket drags through the ground, and holds again where it's got to)
                f = f.normalized * lim;
                anchor = tip + Vector3.ClampMagnitude(d, lim / k);
                AnchorSlips++;
            }
            rb.AddForceAtPosition(f, tip, ForceMode.Force);
            AnchorPull = f.magnitude;
            anchorLim = lim;
        }

        // (the body's own turning damper stood in for the tracks' grip on the ground: planted on its bucket, the tracks' grip is worked
        // out (TrackTurnHold), and the damper on top of it held the machine still while the house swung round on it)
        float angDamp0 = -1f;
        void Damp(bool planted)
        {
            if (angDamp0 < 0f) angDamp0 = rb.angularDamping;
            float want = planted ? Mathf.Min(angDamp0, 0.2f) : angDamp0;
            if (rb.angularDamping != want) rb.angularDamping = want;
        }

        /// <summary>How much of the machine's weight is still on its tracks (0..1): the rest is on the bucket or the blade.</summary>
        float OnTracks => ArmJacks ? Mathf.Clamp01(1f - Overload) : 1f;

        /// <summary>(planted on the bucket) the tracks hold the machine only as hard as the weight still on them lets them grip: how much
        /// of a change to its way along the ground (m/s) they can make in a step.</summary>
        float TrackHold(float onTracks) => TrackMu * -Physics.gravity.y * suspension.gravityScale * onTracks * Time.fixedDeltaTime;

        /// <summary>The same for its turning about the ground (rad/s in a step): the tracks' grip times about a quarter of their length.</summary>
        float trackLen;
        float TrackLen => trackLen > 0f ? trackLen : (trackLen = GetComponent<BoxCollider>() is BoxCollider b ? Mathf.Max(1f, b.size.z * transform.lossyScale.z) : 4f * sizeScale);
        // (Dec 2026) The swing is turned a set amount each frame: against a planted bucket, the grip slipped every step (the bucket slid
        // 7 m across the ground while the house went round). The bucket holding harder about the swing ring than the tracks hold the
        // ground, it's the tracks that turn, under the house, as fast as it's swung (on a real machine: the house stays, the tracks go round).
        /// <summary>(tests) false: swinging against a planted bucket only pulls on it.</summary>
        public static bool PlantedSwing = true;
        float houseRate, anchorLim;
        /// <summary>How fast (rad/s, about `nu`) the planted bucket turns the tracks under the swinging house; 0 if it can't hold them.</summary>
        float PlantedTurn(float onTracks, Vector3 nu, out Vector3 ring)
        {
            ring = upper != null ? upper.position : transform.position;
            if (!PlantedSwing || !anchored || upper == null || Mathf.Abs(houseRate) < 0.05f) return 0f;
            Vector3 tip = bucketPivot.TransformPoint(anchorLocal);
            float reach = Vector3.ProjectOnPlane(tip - ring, nu).magnitude;
            float w = rb.mass * -Physics.gravity.y * suspension.gravityScale;
            float hold = anchorLim * reach, tracks = TrackMu * w * onTracks * TrackLen * 0.25f;
            float frac = Mathf.Clamp01((hold - tracks) / Mathf.Max(1f, 0.5f * tracks));
            return -houseRate * Mathf.Deg2Rad * frac * Mathf.Sign(Vector3.Dot(upper.up, nu));
        }

        float TrackTurnHold(float onTracks, float length)
        {
            float w = rb.mass * -Physics.gravity.y * suspension.gravityScale * onTracks;
            float iy = Mathf.Max(1f, rb.inertiaTensor.y);
            return TrackMu * w * length * 0.25f / iy * Time.fixedDeltaTime;
        }
    }
}
