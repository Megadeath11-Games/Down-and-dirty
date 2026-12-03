using UnityEngine;

namespace FPSBase.Vehicles
{
    /// <summary>
    /// (Dec 2026, "i think we remove the resistance and just make the bucket perfect ... they should stick together on there own not
    /// requiring external assistance from a resistance or locking them in manually") The arm's rams and the swing motor take a moment to
    /// come up to speed and to stop, as oil under pressure does. The arm used to be at full speed the frame a lever was pushed and stood
    /// still the frame it was let go: the bucket of a 20 t went from nothing to 4 m/s in a fiftieth of a second, a jolt of twenty times
    /// a clod's weight that nothing in a real bucket ever feels, and the reason its load had to be held in by a force. With no force
    /// holding it, the load has to be able to ride the bucket on its own: so the bucket moves the way a machine's does.
    /// </summary>
    public partial class MiniExcavator
    {
        /// <summary>(tests) false: the arm's at full speed and stopped dead in one frame (the old way).</summary>
        public static bool ArmRamp = true;
        /// <summary>From standing to full speed on a 20 t, seconds: the swing, the boom, the stick, the bucket; stopping (and turning back)
        /// takes this share of it; on the mouse (the simple controls) the arm follows the hand this far behind.</summary>
        public static float RampSwing = 0.7f, RampBoom = 0.35f, RampStick = 0.3f, RampBucket = 0.2f, RampStop = 0.65f, RampMouse = 0.1f;
        /// <summary>(Dec 3 2026, "suddenly stop and go back out with the stick and it will shoot the dirt out because of momentum") a lever
        /// slammed from one way to the other stops its ram this much quicker than one let go: the valve shuts the oil off and sends it the
        /// other way at once, and the ram stops in a few hundredths of a second. A load riding a bucket that stops that hard carries on and
        /// flies out; let go, or eased off, it stops at the old rate and the load stays put. (tests) 1: a slammed lever stops it no harder.</summary>
        public static float RampReverse = 0.25f;
        float rSwing, rBoom, rStick, rBucket, mSwing, mBoom, mStick;
        // (the arm's on the mouse: what comes in is how far the mouse moved this frame, not a lever held over)
        bool armOnMouse;

        static float Ramp1(float cur, float want, float secs, float dt)
        {
            if (secs <= 1e-4f) return want;
            // (let go, eased off or turned back: toward where it's going by way of zero, the quicker rate; pushed further: the ram's own)
            if (want * cur < 0f) return Mathf.MoveTowards(cur, 0f, dt / (secs * RampStop * Mathf.Lerp(1f, RampReverse, Mathf.Clamp01(Mathf.Abs(want)))));
            bool slowing = Mathf.Abs(want) < Mathf.Abs(cur);
            return Mathf.MoveTowards(cur, want, dt / (slowing ? secs * RampStop : secs));
        }

        void ArmRampsReset() { rSwing = rBoom = rStick = rBucket = mSwing = mBoom = mStick = 0f; }

        /// <summary>The levers as the oil follows them.</summary>
        void ArmRamps(ref float boomIn, ref float stickIn, ref float bucketIn, ref float swingIn, float dt)
        {
            if (!ArmRamp || dt <= 0f) { rSwing = swingIn; rBoom = boomIn; rStick = stickIn; rBucket = bucketIn; mSwing = mBoom = mStick = 0f; return; }
            // (a mini's little rams are quicker off the mark than a 100 t's)
            float k = Mathf.Clamp(sizeScale / 2.37f, 0.6f, 1.5f);
            if (armOnMouse)
            {
                // (every bit the mouse moved still gets there, spread over a moment)
                float a = 1f - Mathf.Exp(-dt / Mathf.Max(0.01f, RampMouse * k));
                mSwing += swingIn * dt; float os = mSwing * a; mSwing -= os; swingIn = rSwing = os / dt;
                mBoom += boomIn * dt; float ob = mBoom * a; mBoom -= ob; boomIn = rBoom = ob / dt;
                mStick += stickIn * dt; float ot = mStick * a; mStick -= ot; stickIn = rStick = ot / dt;
            }
            else
            {
                swingIn = rSwing = Ramp1(rSwing, swingIn, RampSwing * k, dt);
                boomIn = rBoom = Ramp1(rBoom, boomIn, RampBoom * k, dt);
                stickIn = rStick = Ramp1(rStick, stickIn, RampStick * k, dt);
                mSwing = mBoom = mStick = 0f;
            }
            bucketIn = rBucket = Ramp1(rBucket, bucketIn, RampBucket * k, dt);
        }
    }
}
