using System.Collections.Generic;
using FPSBase.Core;
using FPSBase.Player;
using FPSBase.Vehicles;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.HighDefinition;

namespace FPSBase.VR
{
    /// <summary>
    /// The headset's camera and your two hands, put where the game's own camera would be: on foot at the player (you walk
    /// with the left stick the way you're looking, turn in steps with the right stick, and walking about your room walks
    /// the player too); in a machine in its seat, moving with the cab (both stick clicks put your head back in the seat);
    /// on the main menu where the menu's camera stands. The game's own cameras stop drawing meanwhile (one picture for the
    /// headset, not two), and the sound is heard from your head. The right hand points: at a thing you can use (the
    /// pointer shows), or at the menus (VrPanel).
    /// </summary>
    [DefaultExecutionOrder(10000)]
    public class VrRig : MonoBehaviour
    {
        public static VrRig Inst { get; private set; }
        /// <summary>The headset's space (its floor, under you): the hands' and the head's poses are in it.</summary>
        public static Transform Root => Inst != null ? Inst.transform : null;
        public Camera Cam { get; private set; }
        public Transform Head => Cam.transform;
        /// <summary>(tests) the head's pose in the headset's space when there's no headset.</summary>
        public static Vector3 FakeHeadPos = new(0f, 1.65f, 0f);
        public static Quaternion FakeHeadRot = Quaternion.identity;
        /// <summary>Degrees a flick of the right stick turns you on foot.</summary>
        public static float SnapTurn = 30f;

        public enum Mode { None, Foot, Seat, View }
        public Mode Where { get; private set; }
        /// <summary>The game camera this stands in for (the player's, the machine's, the menu's).</summary>
        public Camera Standing { get; private set; }

        Transform leftHand, rightHand, pointer;
        readonly List<Camera> held = new();
        float yaw;                      // on foot: which way the headset's space faces
        Vector3 lastHead; bool haveLast;
        Vector3 calHead; float calYaw;  // seat / view: where the head was when put in place
        Vector3 viewAt; float viewYaw;
        bool calibrate;
        bool snapReady = true;
        CharacterController walker;

        public static void Create()
        {
            if (Inst != null) return;
            var go = new GameObject("VR Rig");
            DontDestroyOnLoad(go);
            Inst = go.AddComponent<VrRig>();
            go.AddComponent<VrPad>();
            go.AddComponent<VrPanel>();
        }

        void Awake()
        {
            var cgo = new GameObject("VR Camera");
            cgo.transform.SetParent(transform, false);
            cgo.tag = "MainCamera";
            Cam = cgo.AddComponent<Camera>();
            Cam.nearClipPlane = 0.03f;
            Cam.farClipPlane = 3000f;
            Cam.depth = 50f;
            cgo.AddComponent<HDAdditionalCameraData>();
            cgo.AddComponent<AudioListener>();
            if (!Vr.Fake)
            {
                var tpd = cgo.AddComponent<UnityEngine.InputSystem.XR.TrackedPoseDriver>();
                var pos = new InputAction("Head position", InputActionType.Value, expectedControlType: "Vector3");
                pos.AddBinding("<XRHMD>/centerEyePosition"); pos.AddBinding("<XRHMD>/devicePosition");
                var rot = new InputAction("Head rotation", InputActionType.Value, expectedControlType: "Quaternion");
                rot.AddBinding("<XRHMD>/centerEyeRotation"); rot.AddBinding("<XRHMD>/deviceRotation");
                pos.Enable(); rot.Enable();
                tpd.positionInput = new InputActionProperty(pos);
                tpd.rotationInput = new InputActionProperty(rot);
                tpd.trackingType = UnityEngine.InputSystem.XR.TrackedPoseDriver.TrackingType.RotationAndPosition;
                tpd.updateType = UnityEngine.InputSystem.XR.TrackedPoseDriver.UpdateType.UpdateAndBeforeRender;
            }
            leftHand = MakeHand("Left Hand");
            rightHand = MakeHand("Right Hand");
            pointer = GameObject.CreatePrimitive(PrimitiveType.Cube).transform;
            pointer.name = "Pointer";
            Destroy(pointer.GetComponent<Collider>());
            pointer.SetParent(transform, false);
            var pr = pointer.GetComponent<MeshRenderer>();
            pr.sharedMaterial = Unlit(new Color(1f, 0.62f, 0.12f));
            pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            pointer.gameObject.SetActive(false);
            PlayerInteractor.AimOverride = AimRay;
        }

        void Start()
        {
            Vr.Floor();
            GraphicsApply.All(); // (the headset's camera gets the quality level's settings; no V-Sync or frame cap of the monitor's)
        }

        void OnDestroy()
        {
            if (Inst == this) Inst = null;
            if (PlayerInteractor.AimOverride == (System.Func<Ray>)AimRay) PlayerInteractor.AimOverride = null;
        }

        Transform MakeHand(string n)
        {
            var t = GameObject.CreatePrimitive(PrimitiveType.Cube).transform;
            t.name = n;
            Destroy(t.GetComponent<Collider>());
            t.SetParent(transform, false);
            t.localScale = new Vector3(0.045f, 0.035f, 0.11f);
            var mr = t.GetComponent<MeshRenderer>();
            var m = new Material(Shader.Find("HDRP/Lit")) { name = "VR hand" };
            m.SetColor("_BaseColor", new Color(0.09f, 0.09f, 0.1f));
            m.SetFloat("_Smoothness", 0.4f);
            mr.sharedMaterial = m;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return t;
        }

        static Material Unlit(Color c)
        {
            var m = new Material(Shader.Find("HDRP/Unlit")) { name = "VR pointer" };
            m.SetColor("_UnlitColor", c);
            m.SetColor("_EmissiveColor", c * 3f);
            return m;
        }

        /// <summary>The right hand's pointing ray (the head's look when the hand isn't seen).</summary>
        public Ray AimRay()
        {
            if (!VrPad.Right.tracked && !VrPad.TestHands) return new Ray(Head.position, Head.forward);
            return new Ray(transform.TransformPoint(VrPad.Right.aimPos), transform.rotation * VrPad.Right.aimRot * Vector3.forward);
        }

        /// <summary>Put the view back where it belongs next frame (the seat; in front of the menu).</summary>
        public void Recenter() => calibrate = true;

        void LateUpdate()
        {
            Vr.FitEyes();
            if (Vr.Fake) { Head.localPosition = FakeHeadPos; Head.localRotation = FakeHeadRot; }
            if (VrPad.Recenter) calibrate = true;

            var shown = TakeCameras();
            Mode mode = Mode.None;
            PlayerLook look = null; VehicleCamera vc = null;
            if (shown != null)
            {
                look = shown.GetComponentInParent<PlayerLook>();
                vc = look == null ? shown.GetComponent<VehicleCamera>() : null;
                mode = look != null ? Mode.Foot : vc != null && vc.seat != null && vc.target != null ? Mode.Seat : Mode.View;
            }
            if (mode != Where || shown != Standing) { Where = mode; Standing = shown; calibrate = true; haveLast = false; walker = null; }

            Vector3 hl = Head.localPosition;
            float headYaw = Head.localEulerAngles.y;
            switch (mode)
            {
                case Mode.Foot: Foot(look, hl, headYaw); break;
                case Mode.Seat:
                    if (calibrate) { calHead = hl; calYaw = headYaw; calibrate = false; }
                    // the cab's own frame (an excavator's turns with its house); a tilted machine tilts you with it
                    var frame = vc.followTargetYaw ? vc.target.rotation : Quaternion.Euler(0f, vc.target.eulerAngles.y, 0f);
                    transform.rotation = frame * Quaternion.Euler(0f, -calYaw, 0f);
                    transform.position = vc.seat.position - transform.rotation * calHead;
                    break;
                case Mode.View:
                    if (calibrate) { calHead = hl; calYaw = headYaw; viewAt = shown.transform.position; viewYaw = shown.transform.eulerAngles.y; calibrate = false; }
                    transform.rotation = Quaternion.Euler(0f, viewYaw - calYaw, 0f);
                    transform.position = viewAt - transform.rotation * calHead;
                    break;
            }
            Hands();
        }

        void Foot(PlayerLook look, Vector3 hl, float headYaw)
        {
            var p = look.transform;
            if (calibrate) { yaw = p.eulerAngles.y - headYaw; calibrate = false; }
            bool blocked = GameUI.Instance != null && GameUI.Instance.BlocksGameplay;
            // walking about the room walks the player (into walls no further than the player could)
            if (walker == null) walker = p.GetComponent<CharacterController>();
            if (haveLast && walker != null && walker.enabled && !blocked)
            {
                Vector3 d = Quaternion.Euler(0f, yaw, 0f) * (hl - lastHead);
                d.y = 0f;
                if (d.sqrMagnitude > 1e-8f && d.sqrMagnitude < 0.25f) walker.Move(d);
            }
            lastHead = hl; haveLast = true;
            // a flick of the right stick turns you a step (turning smoothly makes most people feel sick)
            float sx = VrPad.Right.stick.x;
            if (!blocked && snapReady && Mathf.Abs(sx) > 0.7f) { yaw += Mathf.Sign(sx) * SnapTurn; snapReady = false; }
            else if (Mathf.Abs(sx) < 0.3f) snapReady = true;
            // the head over the player's feet, at your own height off the ground
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            transform.position = p.position - transform.rotation * new Vector3(hl.x, 0f, hl.z);
            // the player faces where you look: the left stick walks that way
            p.rotation = Quaternion.Euler(0f, Head.eulerAngles.y, 0f);
        }

        void Hands()
        {
            Place(leftHand, VrPad.Left, true);
            Place(rightHand, VrPad.Right, false);
            // the pointer: out of the right hand to what it's pointing at (a thing to use, or the menu)
            bool show = false; float len = 0f;
            var ray = AimRay();
            if (VrPanel.Pointing(out float d)) { show = true; len = d; }
            else if (Where == Mode.Foot && Physics.Raycast(ray, out RaycastHit hit, 3.5f, ~0, QueryTriggerInteraction.Collide) && hit.collider.GetComponentInParent<Interactable>() != null)
            { show = true; len = hit.distance; }
            pointer.gameObject.SetActive(show);
            if (show)
            {
                pointer.SetPositionAndRotation(ray.origin + ray.direction * (len * 0.5f), Quaternion.LookRotation(ray.direction));
                pointer.localScale = new Vector3(0.004f, 0.004f, len);
            }
        }

        void Place(Transform t, in VrHand h, bool isLeft)
        {
            bool on = h.tracked || VrPad.TestHands;
            if (t.gameObject.activeSelf != on) t.gameObject.SetActive(on);
            if (!on) return;
            t.localPosition = h.pos;
            t.localRotation = h.rot;
            // holding a cab control: the hand's on its handle
            if (VrGrab.HeldAt(isLeft, out Vector3 at)) t.position = at;
        }

        /// <summary>
        /// The game's cameras that would draw the screen are switched off (the headset's draws instead); the one that
        /// would be on top is the one stood in for. Their sound is switched off too (it's heard from the headset).
        /// </summary>
        Camera TakeCameras()
        {
            foreach (var c in Camera.allCameras)
            {
                if (c == Cam || c.targetTexture != null || c.cameraType != CameraType.Game) continue;
                c.enabled = false;
                if (!held.Contains(c)) held.Add(c);
            }
            Camera top = null;
            for (int i = held.Count - 1; i >= 0; i--)
            {
                var c = held[i];
                if (c == null) { held.RemoveAt(i); continue; }
                if (c.targetTexture != null) { held.RemoveAt(i); continue; } // (it draws into a picture now: leave it be)
                if (c.TryGetComponent(out AudioListener al) && al.enabled) al.enabled = false;
                if (!c.gameObject.activeInHierarchy) continue;
                if (top == null || c.depth > top.depth) top = c;
            }
            // match the near / far clip of what's stood in for
            if (top != null) { Cam.farClipPlane = Mathf.Max(top.farClipPlane, 100f); }
            return top;
        }
    }
}
