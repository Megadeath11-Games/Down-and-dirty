using UnityEngine;

namespace FPSBase.Vehicles
{
    /// <summary>
    /// A hydraulic ram between two pins. The barrel sits on pin A and points at B, the chrome rod sits on pin B and
    /// points back at A, so it looks like it slides in and out as the joints move. Both parts are fixed length.
    /// </summary>
    [DefaultExecutionOrder(100)] // after the machine poses its joints and after the bucket linkage
    public class HydraulicCylinder : MonoBehaviour
    {
        public Transform a, b;           // pins
        public Transform barrel, rod;    // meshes along their local +Z

        void LateUpdate() => Apply();
        Vector3 lastA = new Vector3(float.NaN, 0f, 0f), lastB;
        /// <summary>(tests) false: set every frame (the way before).</summary>
        public static bool Same = System.Environment.GetEnvironmentVariable("PARK_SLEEP") != "0";

        public void Apply()
        {
            if (a == null || b == null || barrel == null || rod == null) return;
            Vector3 pa = a.position, pb = b.position, d = pb - pa;
            if (d.sqrMagnitude < 1e-8f) return;
            // (Dec 10 2026) the pins where they were last frame (a machine standing still): nothing to move. Set again anyway, the
            // barrel and rod came out a hair off each frame on a machine that's never quite still, and the physics took every
            // shape on them again
            if (Same && pa == lastA && pb == lastB) return;
            lastA = pa; lastB = pb;
            // the pins are all across the machine, so its sideways axis gives a stable roll
            Vector3 side = transform.parent != null ? transform.parent.right : Vector3.right;
            Vector3 up = Vector3.Cross(d, side);
            if (up.sqrMagnitude < 1e-8f) up = Vector3.up;
            barrel.SetPositionAndRotation(pa, Quaternion.LookRotation(d, up));
            rod.SetPositionAndRotation(pb, Quaternion.LookRotation(-d, up));
        }
    }
}
