using UnityEngine;

namespace FPSBase.Vehicles
{
    /// <summary>
    /// (Dec 3 2026, getting ready for VR) A machine's steel is hundreds of solid shapes, and Unity worked the body's balance out
    /// again from every one of them each physics step that a boom, a stick or a bucket moved: 10 ms a step, which took digging
    /// with the 5 t from 14 ms a frame to 52. The balance is worked out once here and kept; again when something's put on or
    /// taken off the machine, and scaled with the body's weight as that changes.
    /// </summary>
    public class SteadyBalance : MonoBehaviour
    {
        /// <summary>(tests) false: Unity works the balance out itself, every step something moves (the old way).</summary>
        public static bool Use = true;

        Rigidbody rb; int parts = -1, wait; float mass;

        public static void On(GameObject go)
        {
            if (go.GetComponent<Rigidbody>() != null && go.GetComponent<SteadyBalance>() == null) go.AddComponent<SteadyBalance>();
        }

        void FixedUpdate()
        {
            if (rb == null) { rb = GetComponent<Rigidbody>(); if (rb == null) { enabled = false; return; } }
            if (!Use) { if (!rb.automaticInertiaTensor) rb.automaticInertiaTensor = true; parts = -1; return; }
            int n = transform.hierarchyCount;
            if (n != parts)
            {
                // (something put on or taken off: Unity's own for a few steps, then kept again)
                parts = n; wait = 3;
                if (!rb.automaticInertiaTensor) rb.automaticInertiaTensor = true;
                return;
            }
            if (wait > 0)
            {
                if (--wait > 0) return;
                var it = rb.inertiaTensor; var ir = rb.inertiaTensorRotation;
                rb.automaticInertiaTensor = false; rb.inertiaTensor = it; rb.inertiaTensorRotation = ir;
                mass = rb.mass;
                return;
            }
            // (a load taken on or tipped off: as hard to turn as its weight)
            float m = rb.mass;
            if (mass > 0f && Mathf.Abs(m - mass) > mass * 0.005f) { rb.inertiaTensor = rb.inertiaTensor * (m / mass); mass = m; }
        }

        void OnDisable() { if (rb != null && !rb.automaticInertiaTensor) { rb.automaticInertiaTensor = true; } parts = -1; }
    }
}
