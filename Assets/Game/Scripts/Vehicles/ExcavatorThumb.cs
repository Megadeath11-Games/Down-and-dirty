using System.Collections.Generic;
using FPSBase.Core;
using FPSBase.Mining;
using FPSBase.World;
using UnityEngine;

namespace FPSBase.Vehicles
{
    /// <summary>
    /// The hydraulic thumb (the 20 t to 90 t excavators): a toothed jaw on the bucket pin that folds up under the stick
    /// and swings down to close on the bucket, so the bucket and the thumb pinch what's between them like a finger and
    /// thumb. The two jaws meet but never pass through each other, or through a rock or a log caught between them. A
    /// rock or a fallen tree pinched between them is gripped: it goes where the arm goes until either jaw opens.
    /// Folded right up, the thumb is out of the way and the bucket digs as it always did.
    /// It works on the blade keys (the machines with a thumb have no front blade).
    /// </summary>
    public partial class MiniExcavator
    {
        [Header("Thumb (optional)")]
        public Transform thumb;                                  // pivots on the bucket pin: 0 = folded up, + = down to the bucket
        public Vector2 thumbRange = new Vector2(0f, 150f);
        public float thumbSpeed = 32f;
        [Tooltip("How far below the stick's line it lies folded up (deg).")]
        public float thumbDroop = 20f;
        [Tooltip("Pin to the tips of its tines (m).")]
        public float thumbReach = 1f;
        public float thumbHalfWidth = 0.4f;
        float thumbAngle;

        public bool HasThumb => thumb != null;
        public float ThumbAngle => thumbAngle;
        public void SetThumb(float deg) { thumbAngle = Mathf.Clamp(deg, thumbRange.x, thumbRange.y); ApplyPose(); }
        /// <summary>What the thumb and bucket have hold of (null: nothing).</summary>
        public Boulder GripRock => gripRock;
        public KnockTree GripTree => gripTree;
        public bool Gripping => gripRock != null || gripTree != null;
        /// <summary>The jaws pressed together on something (or on each other) last frame.</summary>
        public bool ThumbPressing { get; private set; }
        /// <summary>(tests) how far apart the thumb's tines and the bucket's teeth are round the pin (deg; 0 = meeting).</summary>
        public float JawGap => thumb == null || float.IsNaN(tipRest) ? 999f : TipAng(bucket) - JawAng(thumbAngle);
        /// <summary>The biggest rock it can get hold of (radius, m).</summary>
        public float ThumbMaxRock => thumbReach * 0.6f;

        const float StowFree = 6f, TeethGap = 3f;
        Boulder gripRock; KnockTree gripTree;
        Vector3 gripPos, gripLast, gripVel; Quaternion gripRot; float gripT, gripB;
        readonly List<(Collider, Collider)> gripIgnored = new();
        float tipRest = float.NaN;

        static float Norm(float a) { a %= 360f; if (a < 0f) a += 360f; if (a < 90f) a += 360f; return a; }
        // round the pin, in the stick's frame (deg; 180 = straight back along the stick, 270 = straight down)
        float JawAng(float t) => 180f + thumbDroop + t;
        float TipAng(float b) => Norm(tipRest + b);

        void Around(Vector3 w, out float ang, out float r, out float side)
        {
            Vector3 v = stickPivot.InverseTransformPoint(w) - bucketPivot.localPosition;
            ang = Norm(Mathf.Atan2(v.y, v.z) * Mathf.Rad2Deg); r = new Vector2(v.y, v.z).magnitude; side = v.x;
        }

        /// <summary>One frame of the thumb: moved by its control, stopped where it meets the bucket or what's between
        /// them (and the bucket's curl stopped the same way), and gripping what's caught there.</summary>
        void ThumbWork(float thumbIn, float bucket0, float dt)
        {
            ThumbPressing = false;
            if (thumb == null || bucketPivot == null || bucketTip == null || stickPivot == null) return;
            if (float.IsNaN(tipRest)) { Vector3 l = bucketPivot.InverseTransformPoint(bucketTip.position); tipRest = Mathf.Atan2(l.y, l.z) * Mathf.Rad2Deg; }
            float t0 = thumbAngle;
            float t = Mathf.Clamp(thumbAngle - thumbIn * thumbSpeed * dt, thumbRange.x, thumbRange.y);
            float b = bucket;
            if (Gripping)
            {
                // holding something: neither jaw closes any further; opening either lets it go
                t = Mathf.Min(t, gripT); b = Mathf.Max(b, gripB);
                bool valid = gripRock != null ? gripRock.Held && gripRock.NetMine : gripTree != null && gripTree.NetMine && gripTree.Body != null;
                if (!valid || t < gripT - 3f || b > gripB + 3f) ThumbLetGo();
                else ThumbPressing = thumbIn < -0.1f || bucket < bucket0 - 0.01f;
            }
            else if (t > StowFree || t0 > StowFree)
            {
                float jaw0 = JawAng(t0), tip0 = TipAng(bucket0);
                // what's between the jaws: rocks, and fallen trees where their trunk crosses them
                Boulder bestRock = null; KnockTree bestTree = null; Vector3 bestAt = default;
                float reachR = thumbReach, wide = Mathf.Max(thumbHalfWidth, BucketHalfWidth());
                foreach (var r in Boulder.All)
                {
                    if (r == null || r.Held || r.NetBusy) continue;
                    Vector3 c = r.transform.position;
                    // (Nov 28 2026, "the thumb will not pinch a rock and lift it") one still bedded in the ground counts if most of it is
                    // out (the ground below its middle): pinched, the jaws pull it free. It used to have to be dug right out first
                    if (r.embedded)
                    {
                        var rs = DigSite.At(c);
                        if (rs != null && rs.Contains(c) && rs.SurfaceY(c) > c.y + r.radius * 0.25f) continue;
                    }
                    if ((c - bucketPivot.position).sqrMagnitude > (reachR + r.radius) * (reachR + r.radius) * 1.2f) continue;
                    if (Jaws(c, r.radius, wide, jaw0, tip0, t0, bucket0, ref t, ref b) && r.radius <= ThumbMaxRock && bestRock == null && bestTree == null) { bestRock = r; bestAt = c; }
                }
                foreach (var tr in KnockTree.All)
                {
                    if (tr == null || !tr.Loose || tr.NetBusy) continue;
                    if (!tr.TrunkCrossing(bucketPivot.position, stickPivot.right, out Vector3 c, out float rad)) continue;
                    if ((c - bucketPivot.position).sqrMagnitude > (reachR + rad) * (reachR + rad) * 1.2f) continue;
                    if (Jaws(c, rad, wide, jaw0, tip0, t0, bucket0, ref t, ref b) && rad <= ThumbMaxRock && bestRock == null && bestTree == null) { bestTree = tr; bestAt = c; }
                }
                // the thumb's tines and the bucket's teeth meet, they don't pass
                float over = JawAng(t) + TeethGap - TipAng(b);
                if (over > 0f)
                {
                    if (b < bucket0) { b = Mathf.Min(bucket0, b + over); over = JawAng(t) + TeethGap - TipAng(b); }
                    if (over > 0f && t > t0) t = Mathf.Max(t0, t - over);
                    ThumbPressing = true;
                }
                if (bestRock != null || bestTree != null) Grip(bestRock, bestTree, t, b);
            }
            if (ThumbPressing && (thumbIn < -0.1f || bucket < bucket0 - 0.01f)) strainAmount = Mathf.Max(strainAmount, 0.55f);
            thumbAngle = t; bucket = b;
        }

        // something round (centre `c`, radius `rad`) near the jaws: if it's between them neither closes through it.
        // True when both have hold of it (the thumb on one side, the bucket's teeth or its bowl on the other)
        bool Jaws(Vector3 c, float rad, float wide, float jaw0, float tip0, float t0, float bucket0, ref float t, ref float b)
        {
            Around(c, out float psi, out float rc, out float side);
            if (rc < thumbReach * 0.22f || rc > thumbReach + rad * 0.3f || Mathf.Abs(side) > wide + rad * 0.5f) return false;
            // in front of the thumb (the bucket's side of it), and not round past the back of the bucket
            if (psi < jaw0 || psi > tip0 + 120f) return false;
            float w = Mathf.Asin(Mathf.Min(0.95f, rad / Mathf.Max(rc, 1e-3f))) * Mathf.Rad2Deg;
            // the thumb comes down on it
            float over = JawAng(t) - (psi - w);
            if (over > 0f && t > t0) t = Mathf.Max(t0, t - over);
            // the bucket curls onto it (one in the bucket's bowl is the bucket's own load: the thumb holds it in)
            bool inBowl = psi > tip0;
            if (!inBowl)
            {
                over = psi + w - TipAng(b);
                if (over > 0f && b < bucket0) b = Mathf.Min(bucket0, b + over);
            }
            bool thumbOn = JawAng(t) >= psi - w - 3f, bucketOn = TipAng(b) <= psi + w + 3f;
            if (thumbOn) ThumbPressing = true;
            return thumbOn && bucketOn;
        }

        void Grip(Boulder r, KnockTree tr, float t, float b)
        {
            gripT = t; gripB = b;
            Transform it;
            if (r != null)
            {
                if (r.embedded) r.Free();
                r.Claim(); r.Hold(); gripRock = r; it = r.transform;
            }
            else
            {
                tr.Claim();
                tr.Gripped = true; gripTree = tr; it = tr.transform;
                tr.Body.isKinematic = true; tr.Body.interpolation = RigidbodyInterpolation.None;
                // (a log held in the jaws mustn't shove the machine holding it)
                var mine = GetComponentsInChildren<Collider>();
                foreach (var tc in tr.GetComponentsInChildren<Collider>())
                    foreach (var mc in mine)
                        if (tc != null && mc != null && !Physics.GetIgnoreCollision(tc, mc)) { Physics.IgnoreCollision(tc, mc, true); gripIgnored.Add((tc, mc)); }
            }
            gripPos = stickPivot.InverseTransformPoint(it.position);
            gripRot = Quaternion.Inverse(stickPivot.rotation) * it.rotation;
            gripLast = it.position; gripVel = Vector3.zero;
            ThumbPressing = true;
        }

        /// <summary>Whatever the jaws hold goes where the arm goes.</summary>
        void ThumbCarry(float dt)
        {
            if (thumb != null) thumb.localRotation = Quaternion.Euler(-thumbAngle, 0f, 0f);
            if (!Gripping) return;
            Transform it = gripRock != null ? gripRock.transform : gripTree.transform;
            Vector3 p = stickPivot.TransformPoint(gripPos);
            if (dt > 1e-4f) gripVel = Vector3.Lerp(gripVel, (p - gripLast) / dt, 0.5f);
            gripLast = p;
            if (gripTree != null && gripTree.Body != null) { gripTree.Body.position = p; gripTree.Body.rotation = stickPivot.rotation * gripRot; }
            it.SetPositionAndRotation(p, stickPivot.rotation * gripRot);
        }

        /// <summary>Open the jaws on whatever they hold: it's a physics rock or log again, moving as the arm was.</summary>
        public void ThumbLetGo()
        {
            Vector3 v = Vector3.ClampMagnitude(gripVel, 8f);
            if (gripRock != null) { if (gripRock.Held) gripRock.Drop(v); gripRock.NetDirty = true; }
            if (gripTree != null)
            {
                gripTree.Gripped = false;
                if (gripTree.Body != null && gripTree.NetMine)
                {
                    gripTree.Body.isKinematic = false; gripTree.Body.interpolation = RigidbodyInterpolation.Interpolate;
                    gripTree.Body.linearVelocity = v; gripTree.Body.WakeUp();
                }
                gripTree.NetDirty = true;
            }
            foreach (var (a, c) in gripIgnored) if (a != null && c != null) Physics.IgnoreCollision(a, c, false);
            gripIgnored.Clear();
            gripRock = null; gripTree = null;
        }

        protected override void OnDisable() { ThumbLetGo(); base.OnDisable(); }

        string ThumbLine => thumb == null ? "" :
            $"\nThumb {(Gripping ? (gripRock != null ? "gripping a rock" : "gripping a log") : thumbAngle <= StowFree ? "folded up" : ThumbPressing ? "closed on the bucket" : "down")} - {N(GameAction.ExBladeUp)}/{N(GameAction.ExBladeDown)} thumb up/down (close it and curl the bucket to grab a rock or a log)";
    }
}
