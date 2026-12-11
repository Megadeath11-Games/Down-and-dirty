using UnityEngine;

namespace FPSBase.Vehicles
{
    /// <summary>
    /// A telescopic (multi-stage) hydraulic ram between two pins, like a dump body's hoist: the stages nest inside
    /// each other and slide out evenly as the pins move apart. Stage 0 (the outer barrel) sits on pin A; the last
    /// stage's top eye ends on pin B. Each stage is a mesh along its local +Z, `stageLength` long.
    /// </summary>
    [DefaultExecutionOrder(100)] // after the machine poses its joints
    public class TelescopicCylinder : MonoBehaviour
    {
        public Transform a, b;           // pins
        public Transform[] stages;       // outer barrel first
        public float stageLength = 1f;

        void LateUpdate() => Apply();
        Vector3 lastA = new Vector3(float.NaN, 0f, 0f), lastB;

        public void Apply()
        {
            if (a == null || b == null || stages == null || stages.Length == 0) return;
            Vector3 pa = a.position, pb = b.position, d = pb - pa;
            // (Dec 10 2026) the pins where they were last frame: nothing to move (see HydraulicCylinder)
            if (HydraulicCylinder.Same && pa == lastA && pb == lastB) return;
            lastA = pa; lastB = pb;
            float len = d.magnitude;
            if (len < 1e-5f) return;
            Vector3 side = transform.parent != null ? transform.parent.right : Vector3.right;
            Vector3 up = Vector3.Cross(d, side);
            if (up.sqrMagnitude < 1e-8f) up = Vector3.up;
            var rot = Quaternion.LookRotation(d, up);
            Vector3 u = d / len;
            int k = stages.Length;
            float scale = transform.lossyScale.z == 0f ? 1f : transform.lossyScale.z;
            float travel = Mathf.Max(0f, len - stageLength * scale);
            for (int j = 0; j < k; j++)
            {
                if (stages[j] == null) continue;
                float off = k > 1 ? j * travel / (k - 1) : 0f;
                stages[j].SetPositionAndRotation(pa + u * off, rot);
            }
        }
    }
}
