using UnityEngine;

namespace FPSBase.Vehicles
{
    /// <summary>
    /// Poses the fleet-viewer line truck's own boom from the <see cref="LineTruck"/> controls. The model's boom sits
    /// on a turret behind the cab and lies back over the body when stowed: it raises the other way round from the
    /// old derrick, its telescope slides out of its back end, the work platform stays level, and the outriggers slide
    /// straight down. So the truck script only works out the swing, lift and extension (and the boom tip), and this
    /// puts the model's parts there each frame (before the rams follow).
    /// </summary>
    [DefaultExecutionOrder(60)]
    public class LineBoomSkin : MonoBehaviour
    {
        public LineTruck truck;
        public Transform turret, boom, tele, platform;
        public Vector3 teleRest, teleDir = Vector3.back;
        [Tooltip("The telescope's travel (m) at the truck's full extension.")]
        public float teleTravel = 2f;
        public Transform[] outriggers;
        public Vector3[] outriggerRest;
        public float outriggerTravel = 0.35f;
        float outrig;

        void LateUpdate() => Apply(Time.deltaTime);

        public void Apply(float dt)
        {
            if (truck == null) return;
            if (turret != null) turret.localRotation = Quaternion.Euler(0f, truck.Yaw, 0f);
            // (the boom points back from the turret: raising it turns it the other way to a boom that points forward)
            if (boom != null) boom.localRotation = Quaternion.Euler(truck.Lift, 0f, 0f);
            if (tele != null) tele.localPosition = teleRest + teleDir * (teleTravel * Mathf.Clamp01(truck.Extend / Mathf.Max(0.01f, truck.maxExtend)));
            if (platform != null) platform.localRotation = Quaternion.Euler(-truck.Lift, 0f, 0f);
            outrig = Mathf.MoveTowards(outrig, truck.Stowed && truck.Phase == 0 ? 0f : 1f, dt * 0.8f);
            if (outriggers != null)
                for (int i = 0; i < outriggers.Length; i++)
                    if (outriggers[i] != null && outriggerRest != null && i < outriggerRest.Length)
                        outriggers[i].localPosition = outriggerRest[i] + Vector3.down * (outriggerTravel * outrig);
        }
    }
}
