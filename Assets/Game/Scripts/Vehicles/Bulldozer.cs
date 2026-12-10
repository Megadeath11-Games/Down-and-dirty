using FPSBase.Core;
using FPSBase.Mining;
using UnityEngine;

namespace FPSBase.Vehicles
{
    /// <summary>
    /// Crawler dozer. Everything above the blade's bottom edge gets shoved forward as you drive: lower the blade
    /// below the ground to cut, keep it at ground level to scrape and push loose dirt. The dirt piles up in front
    /// of the blade and spills off the ends as berms. Stop or back up and it stays there as a pile.
    /// Bigger dozers swing the blade on push arms and have a rear ripper that breaks hard ground into loose dirt.
    /// </summary>
    public class Bulldozer : EarthmoverBase
    {
        [Header("Blade")]
        public Transform blade;            // moves up/down; origin at the bottom of the blade
        public Transform bladeEdge;        // cutting edge (bottom front centre)
        public float bladeWidth = 2.5f;
        public Vector2 bladeRange = new Vector2(-0.35f, 0.9f); // m relative to track bottom
        public float bladeSpeed = 0.5f;    // m/s
        [Tooltip("Optional: push-arm pivot. When set, the blade height is made by swinging the arms instead of sliding the blade.")]
        public Transform liftPivot;
        [Tooltip("Heap size (m^3) the blade carries before it starts to bog the machine down.")]
        public float heapCapacity = 5f;
        [Tooltip("How far ahead of the cutting edge the pushed dirt lands (bigger blades roll it further).")]
        public float pushAhead = 0.8f;

        [Header("Blade tilt & angle")]
        [Tooltip("Tilts (one end down) and angles (swivels left / right) the blade. Empty = the blade itself.")]
        public Transform bladeSwivel;
        public float maxTilt = 9f;         // deg, + = left end down
        public float maxAngle = 25f;       // deg, + = swivelled right (right end back: dirt rolls off the right)
        public float tiltSpeed = 8f;       // deg/s
        public float angleSpeed = 16f;     // deg/s
        float bladeTilt, bladeAngle;
        Quaternion swivelRest = Quaternion.identity;
        Transform Swivel => bladeSwivel != null ? bladeSwivel : blade;

        [Header("Ripper (optional)")]
        public Transform ripperPivot;      // swings the draft arms (+ = down)
        public Transform ripperShank;      // counter-rotates so the shanks stay upright (parallelogram)
        public Transform[] ripperTips;
        public Vector2 ripperRange = new Vector2(-25f, 30f);
        public float ripperSpeed = 20f;    // deg/s
        public float ripRadius = 0.35f;

        float bladeHeight = 0.25f, ripper;
        Vector3 bladeBase, liftRest;
        float liftPivotY;
        float liftR, liftPhi;
        float fxTimer, pushRate, heapVolume, heapGold, heapTimer, ripRate;
        MaterialLoad heapMix;

        // (Dec 8 2026, "the blade on the dozer the 22 ton dosent cut at the edges", "maybe make the blade slightly wider. and give it slightly
        // more grip. to 1 get unstuck and push more") the blade cut 94 % of the width it's drawn: 10 cm at each end never touched the dirt
        // and left a ridge. It cuts a little past its drawn ends now, and its tracks grip 15 % better
        /// <summary>(tests) false: the blade cuts 94 % of its drawn width, the tracks grip as any machine's (the way before).</summary>
        public static bool WideCut = System.Environment.GetEnvironmentVariable("DOZER_OLD_BLADE") != "1";
        /// <summary>The cut's width over the width set when the machine's built (94 % of the drawn blade: 1.1 makes it 103 %).</summary>
        public const float CutWidthK = 1.1f, DozerGrip = 1.15f;
        // (Dec 8 2026, "instead of haveing the dirt infront of blade indicator remove that and just give clods there own weight per clod and give
        // the dozer a limit before it starts to slow down and struggle. but also increase that limit as right now it cant even push a full blade")
        // what's in front of the blade is weighed, each clod by its own dirt (gravel and clay heavier than topsoil), and the dozer shoves it along
        // without slowing up to a limit: 1.6 full blades of loose dirt (the 22 t: about 14 t). Past that, every tonne more holds it back hard
        // (1.2 times its weight), and it slows and struggles. No fill bar: the panel says what it's pushing
        /// <summary>(tests) false: the heap's whole weight holds it back from the first shovelful, and the fill bar shows (the way before).</summary>
        public static bool ClodWeight = System.Environment.GetEnvironmentVariable("OLD_HEAP_BAR") != "1";
        public const float FreePushK = 1.6f, OverDrag = 1.2f;
        float heapMass;
        /// <summary>What's in front of the blade weighs (kg).</summary>
        public float HeapMass => heapMass;
        /// <summary>What it pushes before it slows (kg).</summary>
        public float FreePushKg => heapCapacity * FreePushK * 1600f;
        protected override float GripScale => WideCut ? DozerGrip : 1f;

        protected override void Awake()
        {
            base.Awake();
            if (WideCut) bladeWidth *= CutWidthK;
            if (blade != null) bladeBase = blade.localPosition;
            if (liftPivot != null && bladeEdge != null)
            {
                liftPivot.localRotation = Quaternion.identity;
                // cutting edge relative to the arm pivot (in the pivot's parent space) with the arms at rest
                liftRest = liftPivot.parent.InverseTransformPoint(bladeEdge.position) - liftPivot.localPosition;
                liftR = new Vector2(liftRest.z, liftRest.y).magnitude;
                liftPhi = Mathf.Atan2(liftRest.y, liftRest.z);
                liftPivotY = liftPivot.localPosition.y; // blade height is measured from the track bottom (= ground)
            }
            ripper = ripperRange.x;
            if (Swivel != null) swivelRest = Swivel.localRotation;
            ApplyBlade();
        }

        float netBlade = float.NaN, netRip;
        float netTilt, netAngle;
        public override void NetWrite(System.IO.BinaryWriter w) { base.NetWrite(w); w.Write(bladeHeight); w.Write(ripper); w.Write(bladeTilt); w.Write(bladeAngle); }
        public override void NetRead(System.IO.BinaryReader r) { base.NetRead(r); netBlade = r.ReadSingle(); netRip = r.ReadSingle(); netTilt = r.ReadSingle(); netAngle = r.ReadSingle(); }
        protected override void NetShow(float dt)
        {
            if (float.IsNaN(netBlade)) return;
            bladeHeight = NetIO.Ease(bladeHeight, netBlade, dt); ripper = NetIO.Ease(ripper, netRip, dt);
            bladeTilt = NetIO.Ease(bladeTilt, netTilt, dt); bladeAngle = NetIO.Ease(bladeAngle, netAngle, dt);
            ApplyBlade();
            // a friend pushing dirt: their blade shoves the clods shown on this screen too, face for face as on theirs
            if (bladeEdge != null && FPSBase.Mining.DigSite.PushClods)
            {
                var site = FPSBase.Mining.DigSite.At(bladeEdge.position);
                Vector3 e = bladeEdge.position;
                if (site != null && site.Contains(e) && e.y < site.SurfaceY(e + transform.forward * 0.6f) + 0.15f)
                {
                    float h = Mathf.Clamp(bladeWidth * 0.32f, 0.5f, 2.2f);
                    BladeFaces(out Vector3 f, out Vector3 bladeRight, out bool square);
                    if (square) FPSBase.Mining.DirtGrains.Blade(e, transform.forward, bladeWidth, h);
                    else
                        for (int i = 0; i < 4; i++)
                            FPSBase.Mining.DirtGrains.Blade(e + bladeRight * ((i + 0.5f) / 4 - 0.5f) * bladeWidth, f, bladeWidth / 4 + 0.04f, h, bladeWidth);
                }
            }
        }

        /// <summary>Which way the blade's face pushes (`f`), its own right, and whether it's square (not tilted or angled).</summary>
        void BladeFaces(out Vector3 f, out Vector3 bladeRight, out bool square)
        {
            bladeRight = Swivel != null ? Swivel.right : transform.right;
            Vector3 flatRight = Vector3.ProjectOnPlane(bladeRight, Vector3.up).normalized;
            if (flatRight.sqrMagnitude < 0.5f) flatRight = transform.right;
            f = Vector3.Cross(flatRight, Vector3.up).normalized;
            Vector3 travel = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            if (travel.sqrMagnitude > 0.5f && Vector3.Dot(f, travel) > 0f) f = Vector3.Slerp(travel, f, 0.75f).normalized;
            square = Mathf.Abs(bladeTilt) < 0.5f && Mathf.Abs(bladeAngle) < 0.5f;
        }

        public override float[] SavePose() => new[] { bladeHeight, ripper, bladeTilt, bladeAngle };
        public override void LoadPose(float[] p)
        {
            if (p == null || p.Length < 4) return;
            bladeHeight = Mathf.Clamp(p[0], bladeRange.x, bladeRange.y);
            ripper = Mathf.Clamp(p[1], ripperRange.x, ripperRange.y);
            bladeTilt = Mathf.Clamp(p[2], -maxTilt, maxTilt);
            bladeAngle = Mathf.Clamp(p[3], -maxAngle, maxAngle);
            ApplyBlade();
        }
        public void SetBlade(float height) { bladeHeight = Mathf.Clamp(height, bladeRange.x, bladeRange.y); ApplyBlade(); }
        public float BladeHeight => bladeHeight;
        /// <summary>Loose dirt (m^3) sitting right in front of the blade.</summary>
        public float HeapVolume => heapVolume;
        public bool HasRipper => ripperPivot != null;
        public void SetRipper(float deg) { ripper = Mathf.Clamp(deg, ripperRange.x, ripperRange.y); ApplyBlade(); }
        /// <summary>Blade tilt (deg, + = left end down) and angle (deg, + = swivelled right).</summary>
        public void SetBladeTilt(float deg) { bladeTilt = Mathf.Clamp(deg, -maxTilt, maxTilt); ApplyBlade(); }
        public void SetBladeAngle(float deg) { bladeAngle = Mathf.Clamp(deg, -maxAngle, maxAngle); ApplyBlade(); }
        public float BladeTilt => bladeTilt;
        public float BladeAngle => bladeAngle;

        void ApplyBlade()
        {
            if (liftPivot != null && liftR > 0.01f)
            {
                // swing the push arms so the cutting edge sits `bladeHeight` above the ground under the tracks
                float y = Mathf.Clamp((bladeHeight - liftPivotY) / liftR, -1f, 1f);
                float theta = Mathf.Asin(y) - liftPhi;
                liftPivot.localRotation = Quaternion.Euler(-theta * Mathf.Rad2Deg, 0f, 0f);
            }
            else if (blade != null) blade.localPosition = bladeBase + Vector3.up * bladeHeight;
            // angle about the vertical, then tilt about the blade's own fore-aft axis
            if (Swivel != null) Swivel.localRotation = swivelRest * Quaternion.Euler(0f, bladeAngle, 0f) * Quaternion.Euler(0f, 0f, bladeTilt);
            if (ripperPivot != null) ripperPivot.localRotation = Quaternion.Euler(-ripper, 0f, 0f);
            if (ripperShank != null) ripperShank.localRotation = Quaternion.Euler(ripper, 0f, 0f);
        }

        /// <summary>How hard the ground pushes back on the blade, as a fraction of the machine's weight (for the test).</summary>
        public float BladePushBack { get; private set; }
        float pushState;

        // the blade lowered into unbroken ground further than it's cutting lifts the front, like on pavement
        protected override void GroundPushBack()
        {
            BladePushBack = 0f;
            if (bladeEdge == null) return;
            // (just inside the ends: right at an end half the ground under it is the uncut edge of the cut)
            Vector3 r = (Swivel != null ? Swivel.right : transform.right) * (bladeWidth * 0.45f);
            // (felt through the whole blade and eased in over a moment: going by the single deepest point, the push
            // jumped about from frame to frame as the cut squares changed under the edge, and the machine porpoised)
            BladePushBack = GroundPush.EdgeSmooth(rb, suspension.gravityScale, bladeEdge.position - r, bladeEdge.position + r, 9, 0.04f, 0.12f, ref pushState);
        }

        protected override void FixedUpdate()
        {
            // nobody driving (parked, or rolling / test-driven without a driver): the blade still works the ground it
            // moves through, and a heap it pushed earlier and left behind doesn't keep holding the machine back
            if (!Occupied && !NetRemote && !(TestAsDriven && AutoDriven))
            {
                if (Mathf.Abs(ForwardSpeed) > 0.05f) Work(ForwardSpeed, Time.fixedDeltaTime);
                // (stopped: the heap it's up against still pushes back, or the machine lurches into it every time it
                // nearly stalls and bounces off; it can't push the machine backwards, so parked it holds nothing)
                else if (!RealPull.On) { speedFactor = 1f; heapVolume = 0f; heapTimer = 0f; resistForce = 0f; }
            }
            base.FixedUpdate();
        }

        /// <summary>(tests) a test-driven dozer works its blade every frame, as one with a driver does, not every physics step.</summary>
        public static bool TestAsDriven;
        protected override void IdleUpdate(float dt) { if (TestAsDriven && AutoDriven && !NetRemote) Work(ForwardSpeed, dt); }

        protected override void DriveUpdate(float dt)
        {
            ReadDriveKeys();
            float bladeIn = Controls.Axis(GameAction.BladeUp, GameAction.BladeDown);
            if (!HasFuel) bladeIn = Mathf.Min(bladeIn, 0f);
            float bs = CabTuning.DozerBlade * CabTuning.Speed(this); // (the cab screen's sensitivity and work mode)
            SetBlade(bladeHeight + bladeIn * bladeSpeed * bs * dt);
            float ripIn = 0f;
            if (HasRipper)
            {
                ripIn = Controls.Axis(GameAction.RipperDown, GameAction.RipperUp);
                if (!HasFuel) ripIn = Mathf.Min(ripIn, 0f);
                SetRipper(ripper + ripIn * ripperSpeed * bs * dt);
            }
            float tiltIn = Controls.Axis(GameAction.BladeTiltLeft, GameAction.BladeTiltRight);
            float angleIn = Controls.Axis(GameAction.BladeAngleRight, GameAction.BladeAngleLeft);
            if (!HasFuel) { tiltIn = 0f; angleIn = 0f; }
            if (tiltIn != 0f) SetBladeTilt(bladeTilt + tiltIn * tiltSpeed * bs * dt);
            if (angleIn != 0f) SetBladeAngle(bladeAngle + angleIn * angleSpeed * bs * dt);
            cab.right = new Vector2(-tiltIn, -bladeIn); // blade joystick: forward = lower, sideways = tilt
            cab.aux = ripIn != 0f ? ripIn : angleIn;
            Work(ForwardSpeed, dt);
            workAmount = Mathf.Clamp01(Mathf.Abs(throttle) + (Mathf.Abs(bladeIn) + Mathf.Abs(tiltIn) + Mathf.Abs(angleIn)) * 0.3f + Mathf.Abs(ripIn) * 0.3f + Mathf.Clamp01(pushRate) * 0.5f);
            hydraulicAmount = Mathf.Clamp01(Mathf.Abs(bladeIn) + Mathf.Abs(tiltIn) + Mathf.Abs(angleIn) + Mathf.Abs(ripIn));
            scrapeAmount = Mathf.Clamp01(pushRate * 1.2f);
            strainAmount = Mathf.Clamp01(pushRate * 0.6f);
        }

        /// <summary>One step of blade (and ripper) work at forward speed `v` (m/s). Public so the automated test can drive it.</summary>
        /// <summary>Energy it takes the blade to break a cubic metre of unbroken ground (J).</summary>
        public const float BladeCutEnergy = 100000f;
        float cutLoad, cutEnergyDensity = 45000f;
        /// <summary>What the blade's heap and cut are holding the dozer back with (N).</summary>
        public float BladeLoad => resistForce;
        /// <summary>The heap's drag as a share of its weight (tests: 0.9 = as before).</summary>
        public static float HeapDrag = 0.6f;
        /// <summary>For the tests: the cut's share of the blade load (N).</summary>
        public float CutLoad => cutLoad;

        /// <summary>(tests) false: the load is everything in a circle round a point ahead of the blade, at any height, as before.</summary>
        public static bool LoadAhead = true;
        /// <summary>(Dec 9 2026, "big dozer pushes") true: the loose dirt and the clods ahead of the blade are each looked over once for their
        /// volume, gold and weight, and the heap's mix once (it was each twice, every frame under 66 fps). false: as before (OLD_CLODS=1).</summary>
        public static bool OneLookAhead = System.Environment.GetEnvironmentVariable("OLD_CLODS") != "1";
        /// <summary>(tests) false: the cut's held to the unbroken ground ahead of the blade's middle (or each angled piece's own), as before.</summary>
        public static bool LowestAhead = true;

        /// <summary>The lowest unbroken ground just ahead of the blade, across its width (what of it is on this piece of ground).</summary>
        float LowestNativeAhead(DigSite site, Vector3 edge, Vector3 right, Vector3 f)
        {
            float low = float.MaxValue;
            for (int i = 0; i < 7; i++)
            {
                Vector3 p = edge + right * ((i / 6f - 0.5f) * bladeWidth * 0.92f) + f * 0.4f;
                if (site.Contains(p)) low = Mathf.Min(low, site.NativeY(p));
            }
            return low < float.MaxValue ? low : site.NativeY(edge + f * 0.4f);
        }

        public void Work(float v, float dt)
        {
            var site = DigSite.At(bladeEdge != null ? bladeEdge.position : transform.position) /* (the ground under the blade: out in the country the next piece may hold it) */;
            if (site == null || bladeEdge == null) return;
            Vector3 edge = bladeEdge.position;
            float moved = 0f, hard = 0f;
            // the blade's face: an angled blade pushes off to one side, a tilted one cuts deeper at its low end
            Vector3 bladeRight = Swivel != null ? Swivel.right : transform.right;
            Vector3 flatRight = Vector3.ProjectOnPlane(bladeRight, Vector3.up).normalized;
            if (flatRight.sqrMagnitude < 0.5f) flatRight = transform.right;
            Vector3 f = Vector3.Cross(flatRight, Vector3.up).normalized, r = flatRight;
            // the dirt rides along the blade face and only part of it slides off the trailing end: push it mostly
            // the way the machine is going (straight off the face, all of it went sideways in a few metres)
            Vector3 travel = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            if (travel.sqrMagnitude > 0.5f && Vector3.Dot(f, travel) > 0f) f = Vector3.Slerp(travel, f, 0.75f).normalized;
            bool square = Mathf.Abs(bladeTilt) < 0.5f && Mathf.Abs(bladeAngle) < 0.5f;
            // (Dec 8 2026, "the dirt rebuilds right under my track and makes me cut all wonky") the heap's dirt settling stays in front of
            // the blade, not spread back under the machine
            if (site.Contains(edge) && travel.sqrMagnitude > 0.5f) DigSite.KeepClear(bladeEdge.position, travel, bladeWidth * 0.5f + 0.4f, bladeWidth * 1.6f + 2.5f);
            double cutE0 = FPSBase.Mining.DigSite.CutEnergyJ, cutV0 = FPSBase.Mining.DigSite.CutBankM3;
            if (v > 0.05f && site.Contains(edge))
            {
                // the blade cuts as deep as it's set below the tracks, not deeper: when the nose dips into the cut the
                // blade would go lower still and dig itself in (a driver eases it up; this keeps the cut even)
                // (measured from the unbroken ground ahead, not the top of the heap in front of the blade: that held the
                // cut up as the heap grew, and the ground then lifted the machine instead of being cut)
                float deepest = Mathf.Min(bladeHeight, 0f) - 0.08f;
                // (Dec 2026, "if I cut a road into the side of a hill and want to take off more from the hill the blade seems to pop up
                // onto the hill and it lifts the whole thing ... in real life it would cut like butter because all the pressure of the
                // machine is pin pointed onto the one corner of the blade") held to the lowest unbroken ground ahead across the whole
                // blade, not the middle's (or, angled, each piece's own): with one end in the bank, the bank ahead of that end held it
                // to a skim off the top, the rest of the end stayed buried in the bank, and the ground lifted the machine up onto it
                float limit = (LowestAhead ? LowestNativeAhead(site, bladeEdge.position, bladeRight, f) : site.NativeY(edge + f * 0.4f)) + deepest;
                edge.y = Mathf.Max(edge.y, limit);
                if (square) moved = site.BladePush(edge, transform.forward, bladeWidth, edge.y, pushAhead, out hard);
                else
                {
                    const int segs = 4;
                    float w = bladeWidth / segs;
                    site.BladeWidthHintSet(bladeWidth);
                    for (int i = 0; i < segs; i++)
                    {
                        Vector3 p = bladeEdge.position + bladeRight * ((i + 0.5f) / segs - 0.5f) * bladeWidth;
                        if (!site.Contains(p)) continue;
                        p.y = Mathf.Max(p.y, (LowestAhead ? limit : site.NativeY(p + f * 0.4f) + deepest) + Mathf.Min(0f, p.y - bladeEdge.position.y)); // (a tilted blade's low end still goes deeper)
                        moved += site.BladePush(p, f, w + 0.04f, p.y, pushAhead, out float h);
                        hard += h;
                    }
                    site.BladeWidthHintSet(0f);
                }
            }
            pushRate = Mathf.Lerp(pushRate, moved / Mathf.Max(dt, 1e-4f), 1f - Mathf.Exp(-dt * 6f));
            if (moved > 0f) FPSBase.World.DigDust.Bite(this, edge + f * 0.3f, bladeRight * (bladeWidth * 0.5f), moved / Mathf.Max(dt, 1e-4f)); // (dust off the blade's edge)
            if (moved > 0f && (fxTimer -= dt) <= 0f) { PourFx.Dig(edge + f * 0.6f + Vector3.up * 0.3f); fxTimer = 0.2f; }
            if (moved > 0f)
            {
                // the heap rolls: clods come over the top of it and tumble down its front and sides
                int n = Random.value < 0.35f ? 1 : 0;
                for (int i = 0; i < n; i++)
                {
                    Vector3 at = edge + f * (pushAhead + Random.Range(-0.1f, 0.3f)) + r * Random.Range(-0.45f, 0.45f) * bladeWidth;
                    at.y = site.SurfaceY(at) + 0.08f;
                    DirtGrains.Spray(at, f * Random.Range(0.8f, 2f) + r * Random.Range(-0.8f, 0.8f) + Vector3.up * Random.Range(0.2f, 1f),
                        DirtGrains.PickCategory(heapMix), Random.Range(0.06f, 0.14f));
                }
            }

            if ((heapTimer -= dt) <= 0f || dt > 0.015f && moved > 0f)
            {
                heapTimer = 0.2f;
                // (only what stands up against the blade, above its cutting edge: a field of loose dirt it's driving
                // over with the blade up isn't a load)
                // (Dec 4 2026, "its counting this as a very full load of dirt in front of the blade", "the dozer seems to get stuck after pushing a
                // big pile. lifting the blade and trying to go forward does nothing") only what is ahead of the blade, across its width, and above
                // its edge. It was everything in a circle round a point ahead: the dirt under the machine's nose and beside the blade, and every
                // clod near it at any height (3 m up or down), so the clods lying on a heap it had climbed read as a full blade, and with the
                // blade lifted right over them they still held the machine back with their whole weight
                float clodGold; bool mixDone = false;
                if (LoadAhead && OneLookAhead)
                {
                    float reach = pushAhead + 0.1f + bladeWidth * 0.55f;
                    float looseV = site.LooseVolumeAhead(edge, f, bladeWidth * 0.5f, reach, out heapGold, edge.y - 0.03f);
                    heapVolume = looseV;
                    heapVolume += FPSBase.Mining.DirtGrains.VolumeMassAhead(edge, f, bladeWidth * 0.5f, reach, edge.y - 0.1f, out clodGold, out float clodKg);
                    heapMix = site.LooseLoad(edge + f * (pushAhead + 0.1f), bladeWidth * 0.55f); mixDone = true;
                    float perM3 = heapMix.volume > 1e-4f ? FPSBase.Mining.DirtGrains.LooseKg(heapMix) / heapMix.volume : 1500f;
                    heapMass = looseV * perM3 + clodKg;
                }
                else if (LoadAhead)
                {
                    float reach = pushAhead + 0.1f + bladeWidth * 0.55f;
                    heapVolume = site.LooseVolumeAhead(edge, f, bladeWidth * 0.5f, reach, out heapGold, edge.y - 0.03f);
                    heapVolume += FPSBase.Mining.DirtGrains.VolumeAhead(edge, f, bladeWidth * 0.5f, reach, edge.y - 0.1f, out clodGold);
                    // (what it weighs: the loose ground ahead by the heap's mix, the clods each by their own)
                    float looseV = site.LooseVolumeAhead(edge, f, bladeWidth * 0.5f, reach, out _, edge.y - 0.03f);
                    var mixNow = site.LooseLoad(edge + f * (pushAhead + 0.1f), bladeWidth * 0.55f);
                    float perM3 = mixNow.volume > 1e-4f ? FPSBase.Mining.DirtGrains.LooseKg(mixNow) / mixNow.volume : 1500f;
                    heapMass = looseV * perM3 + FPSBase.Mining.DirtGrains.MassAhead(edge, f, bladeWidth * 0.5f, reach, edge.y - 0.1f);
                }
                else
                {
                heapVolume = site.LooseVolume(edge + f * (pushAhead + 0.1f), bladeWidth * 0.55f, out heapGold, edge.y - 0.03f);
                // plus the clods rolling in front of the blade (cut dirt the blade is shoving along)
                heapVolume += FPSBase.Mining.DirtGrains.VolumeNear(edge + f * (pushAhead * 0.5f + 0.3f), bladeWidth * 0.6f, out clodGold);
                }
                heapGold += clodGold;
                if (!mixDone) heapMix = site.LooseLoad(edge + f * (pushAhead + 0.1f), bladeWidth * 0.55f);
            }
            // a big heap slows the machine down, and so does cutting unbroken ground
            float hardRate = hard / Mathf.Max(dt, 1e-4f);
            if (RealPull.On)
            {
                // as real forces the drive has to beat: the heap shoved along the ground (its weight times the
                // dirt's friction on dirt, and more for the dirt rolling up and over the face), and the cut (the
                // energy it takes to break a cubic metre of ground, times how much is cut per metre driven)
                speedFactor = 1f;
                float heapKg = heapVolume * 1700f;
                // (what the soil it's cutting takes to break, per cubic metre: clay about three times sand; times the
                // blade's cross-section in the bank, which is what it has to break for every metre it goes. Not the
                // cut of the one step: the first touch takes a whole strip at once, which isn't a force)
                double cv = FPSBase.Mining.DigSite.CutBankM3 - cutV0;
                if (cv > 1e-5) cutEnergyDensity = Mathf.Lerp(cutEnergyDensity, (float)((FPSBase.Mining.DigSite.CutEnergyJ - cutE0) / cv), 0.3f);
                float depthIn = Mathf.Max(0f, site.NativeY(edge + f * 0.4f) - edge.y);
                float cutWant = v > 0.02f && cv > 1e-6 ? cutEnergyDensity * bladeWidth * depthIn : 0f;
                cutLoad = Mathf.Lerp(cutLoad, cutWant, 1f - Mathf.Exp(-dt * 8f));
                // (going forward into it, or stopped against it: backing away, the heap's left behind)
                // (Dec 2026, "dozers slow down too much when pushing a full blade") the heap slides on the ground under it, dirt on dirt,
                // about 0.6 of its weight; at 0.9 a full blade held every dozer to half its speed (the medium 4.8 of 9.8 km/h)
                // (Dec 8 2026, "it seems to get stuck still espically backing up") and not once you're backing away from it: stopped
                // with the lever back, the heap still held it, a full blade's weight against the reverse taking hold
                // (and since the heap's dirt stays in front of the blade, not slipping back under the tracks, a full blade is half as much dirt
                // again: the heap rolls ahead of the blade more than it slides, 0.45 of its weight, so it pushes it as fast as it did the smaller one)
                float heapPush = ClodWeight ? Mathf.Max(0f, heapMass - FreePushKg) * 9.81f * OverDrag : heapKg * 9.81f * HeapDrag * (WideCut ? 0.75f : 1f);
                resistForce = v > -0.02f && !(WideCut && throttle < -0.05f) ? heapPush + cutLoad : 0f;
            }
            else
            {
                speedFactor = Mathf.Lerp(1f, 0.35f, Mathf.Clamp01(heapVolume / (heapCapacity * 1.4f)));
                speedFactor *= Mathf.Lerp(1f, 0.6f, Mathf.Clamp01(hardRate / (bladeWidth * 0.5f)));
                resistForce = 0f;
            }

            // ripper: shanks below the ground break the native ground into loose dirt as you drive
            float broken = 0f;
            if (ripperTips != null && v > 0.05f)
                foreach (var t in ripperTips)
                    if (t != null && site.IsUnderground(t.position)) broken += site.Rip(t.position, ripRadius);
            ripRate = Mathf.Lerp(ripRate, broken / Mathf.Max(dt, 1e-4f), 1f - Mathf.Exp(-dt * 6f));
            if (ripRate > 0.01f) speedFactor *= 0.75f;
        }

        /// <summary>Depth of the deepest ripper tip below the surface (m), 0 when out of the ground.</summary>
        public float RipperDepth
        {
            get
            {
                var site = DigSite.At(transform.position);
                float d = 0f;
                if (site != null && ripperTips != null)
                    foreach (var t in ripperTips)
                        if (t != null && site.Contains(t.position)) d = Mathf.Max(d, site.SurfaceY(t.position) - t.position.y);
                return d;
            }
        }

        public override float HudBar => ClodWeight ? -1f : Mathf.Clamp01(heapVolume / heapCapacity);
        public override string HudBarLabel => $"Dirt in front of the blade: {heapVolume:0.0} / {heapCapacity:0.#} m³" + (pushRate > 0.05f ? "  —  pushing" : "");
        public override string HudBody => $"Fuel {fuel:0.0} / {fuelCapacity:0} L    Speed {Mathf.Abs(ForwardSpeed) * 3.6f:0.0} km/h\n" +
                                          $"Blade height {bladeHeight * 100f:+0;-0;0} cm  ({(bladeHeight < -0.02f ? "cutting" : bladeHeight < 0.08f ? "scraping" : "carried")})\n" +
                                          $"Blade tilt {(Mathf.Abs(bladeTilt) < 0.5f ? "level" : $"{Mathf.Abs(bladeTilt):0}° {(bladeTilt > 0f ? "left" : "right")} end down")} · angle {(Mathf.Abs(bladeAngle) < 0.5f ? "straight" : $"{Mathf.Abs(bladeAngle):0}° {(bladeAngle > 0f ? "right" : "left")}")}\n" +
                                          (ClodWeight ? $"Pushing: {(heapMass > 50f ? $"{heapMass / 1000f:0.0} t of {heapMix.Describe()}" : "nothing")}{(heapMass > FreePushKg ? $" — over the {FreePushKg / 1000f:0} t it pushes easily" : "")} · {heapGold:0.0} g gold"
                                                       : $"Heap: {(heapVolume > 0.05f ? heapMix.Describe() : "none")} · {heapGold:0.0} g gold") +
                                          (HasRipper ? "\nRipper " + (RipperDepth > 0.02f ? $"in the ground {RipperDepth * 100f:0} cm" + (ripRate > 0.01f ? " — ripping" : "") : "up") : "");
        public override string HudControls =>
            $"{N(GameAction.DriveForward)}/{N(GameAction.DriveBack)} forward / reverse · {N(GameAction.SteerLeft)}/{N(GameAction.SteerRight)} turn (tracks spin in place)\n" +
            $"{N(GameAction.BladeUp)} blade up · {N(GameAction.BladeDown)} blade down (below 0 cm = cutting)\n" +
            $"{N(GameAction.BladeTiltLeft)}/{N(GameAction.BladeTiltRight)} tilt blade (left / right end down) · {N(GameAction.BladeAngleLeft)}/{N(GameAction.BladeAngleRight)} swivel blade left / right\n" +
            (HasRipper ? $"{N(GameAction.RipperDown)} ripper down · {N(GameAction.RipperUp)} ripper up (rip hard ground, then push it)\n" : "") +
            "Drive forward to push · stop or back up to leave a pile\n" +
            $"Mouse look · {N(GameAction.CabView)} cab view · {N(GameAction.Interact)} get out";

        static string N(GameAction a) => Controls.N(a);
    }
}
