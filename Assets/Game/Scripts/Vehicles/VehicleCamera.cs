using FPSBase.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace FPSBase.Vehicles
{
    /// <summary>Third-person orbit camera that follows a vehicle; V toggles a seat (cab) view.</summary>
    public class VehicleCamera : MonoBehaviour
    {
        public Transform target;        // what to orbit around (e.g. excavator upper house)
        public Transform seat;          // cab view position
        public float distance = 7f;
        public float height = 2.2f;
        public float pitch = 14f;
        public bool followTargetYaw = true;
        public bool AllowMouse { get; set; } = true;

        float yawOffset, pitchOffset;
        float zoom = 1f;
        /// <summary>Chase camera zoom (1 = default distance; scroll in to shrink, out to grow).</summary>
        public float Zoom => zoom;
        bool cabView;
        /// <summary>True while looking out from the seat.</summary>
        public bool CabView => cabView;

        /// <summary>Into the seat (or back out to the chase camera), looking straight ahead.</summary>
        public void SetCabView(bool on) { if (seat == null || cabView == on) return; cabView = on; yawOffset = 0f; pitchOffset = 0f; }

        Transform focus; Vector2 focusSize; float focusBlend;
        /// <summary>The cab screen: look down at `face` (its +z away from you) and close in on it until it fills the view, `blend` of the way (0 = the normal view).</summary>
        public void Focus(Transform face, Vector2 size, float blend) { focus = face; focusSize = size; focusBlend = Mathf.Clamp01(blend); }

        /// <summary>Automated tests: look out from the seat, `down` degrees below the default.</summary>
        public void TestCabView(bool on, float down = 0f, float yaw = 0f) { cabView = on; pitchOffset = down; yawOffset = yaw; }

        void LateUpdate()
        {
            if (target == null) return;
            // (VR) the headset is your head in the seat (the VR rig draws it): this camera stays in the seat, off
            if (FPSBase.VR.Vr.On)
            {
                cabView = seat != null;
                if (seat != null) transform.SetPositionAndRotation(seat.position, target.rotation);
                return;
            }
            var mouse = Mouse.current;
            var kb = Keyboard.current;
            bool blocked = GameUI.Instance != null && GameUI.Instance.BlocksGameplay;
            bool screen = CabScreen.IsOpen; // (working the cab screen: the mouse and sticks are on the screen, not looking about)

            if (!blocked && !screen && Controls.Pressed(GameAction.CabView) && seat != null)
            {
                cabView = !cabView;
                yawOffset = 0f; pitchOffset = 0f; // into the seat (or back out): looking straight ahead
            }
            // scroll wheel zooms the chase camera (not in the seat, and not when the mouse runs the machine)
            if (!blocked && AllowMouse && !cabView && mouse != null)
            {
                float sc = mouse.scroll.ReadValue().y;
                if (sc > 0.01f) zoom *= 0.88f; else if (sc < -0.01f) zoom /= 0.88f;
                zoom = Mathf.Clamp(zoom, 0.35f, 3f);
            }

            if (!blocked && !screen && AllowMouse && mouse != null)
            {
                Vector2 d = mouse.delta.ReadValue() * GameSettings.MouseSensitivity * 0.022f;
                if (GameSettings.InvertY) d.y = -d.y;
                yawOffset += d.x;
                pitchOffset = Mathf.Clamp(pitchOffset - d.y, cabView ? -60f : -10f, cabView ? 60f : 60f);
            }
            // controller: the right stick looks around. Trucks don't use it for anything else; on a machine it runs
            // the blade / arms / boom, so hold L3 (left stick click) to look with it instead
            var gp = Gamepad.current;
            bool padLook = false;
            if (!blocked && !screen && gp != null)
            {
                var vb = target.GetComponentInParent<VehicleBase>();
                bool free = vb is DumpPickup || vb is SemiTruck;
                if (!free && gp.leftStickButton.isPressed) { Controls.PadLooking(); free = true; }
                Vector2 st = gp.rightStick.ReadValue();
                if (free && st.sqrMagnitude > 0.01f)
                {
                    padLook = true;
                    if (GameSettings.InvertY) st.y = -st.y;
                    yawOffset += st.x * 140f * Time.deltaTime;
                    pitchOffset = Mathf.Clamp(pitchOffset - st.y * 90f * Time.deltaTime, cabView ? -60f : -10f, 60f);
                }
            }
            if (!AllowMouse && !padLook) { yawOffset = Mathf.MoveTowards(yawOffset, 0f, 90f * Time.deltaTime); pitchOffset = Mathf.MoveTowards(pitchOffset, 0f, 60f * Time.deltaTime); }

            float baseYaw = followTargetYaw ? target.eulerAngles.y : 0f;
            if (cabView)
            {
                transform.position = seat.position;
                // looking round from the seat is relative to the machine: on a slope you tilt with the cab (turned round
                // on a hill, you're still looking out of the windscreen, not at the roof or the floor)
                transform.rotation = followTargetYaw
                    ? target.rotation * Quaternion.Euler(10f + pitchOffset, yawOffset, 0f)
                    : Quaternion.Euler(10f + pitchOffset, baseYaw + yawOffset, 0f);
                if (focus != null && focusBlend > 0.001f)
                {
                    // the screen fills most of the view: as close as the lens needs, never nearer than its near plane allows
                    var cam = GetComponent<Camera>();
                    float fov = cam != null ? cam.fieldOfView : 60f, aspect = cam != null ? cam.aspect : 16f / 9f;
                    float tv = Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad);
                    float dist = Mathf.Max(focusSize.y * 0.5f / (tv * 0.8f), focusSize.x * 0.5f / (tv * aspect * 0.85f));
                    dist = Mathf.Max(dist, (cam != null ? cam.nearClipPlane : 0.05f) + 0.03f);
                    transform.position = Vector3.Lerp(seat.position, focus.position - focus.forward * dist, focusBlend);
                    transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(focus.forward, focus.up), focusBlend);
                }
                return;
            }

            var rot = Quaternion.Euler(pitch + pitchOffset, baseYaw + yawOffset, 0f);
            Vector3 pivot = target.position + Vector3.up * height;
            Vector3 want = pivot - rot * Vector3.forward * distance * zoom;
            // keep the camera out of the ground
            if (Physics.Linecast(pivot, want, out RaycastHit hit, ~0, QueryTriggerInteraction.Ignore) && !hit.collider.transform.IsChildOf(transform.root))
                want = hit.point + hit.normal * 0.3f;
            transform.position = want;
            transform.rotation = rot;
        }
    }
}
