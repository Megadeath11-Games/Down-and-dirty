using System.Collections.Generic;
using UnityEngine;

namespace FPSBase.Mining
{
    /// <summary>
    /// A bucket that real rocks lie in. The bucket's solid tool box is swapped (for rocks only) for steel plates over
    /// its closed sides (see ClumpContainer.BuildRockShell), so a boulder rolls in over the lip when you scoop under
    /// it, lies in the bottom, and goes where the bucket goes only as far as friction holds it: swing hard or tip the
    /// bucket past about 30 degrees and it slides, and a big rock perched on the edge has to be balanced. Nothing
    /// snaps into the bucket; what's in it is whatever is really lying in it.
    /// </summary>
    public class RockShell : MonoBehaviour
    {
        static readonly List<RockShell> all = new();
        public static IReadOnlyList<RockShell> All => all;
        /// <summary>(tests) false: rocks snap into the bucket the old way (picked up when the bucket digs next to one).</summary>
        public static bool On = true;
        /// <summary>Rock on bucket steel: how hard it can grip (a friction coefficient).</summary>
        public const float Grip = 0.6f;
        /// <summary>The plates are on a layer of their own that only touches the rocks' layer: to everything else (the
        /// ground, a slope it's parked on, a truck) the bucket is still its solid tool box, as before.</summary>
        public const int ShellLayer = 28, RockLayer = 29;
        static bool layersSet;
        public static void SetLayers()
        {
            if (layersSet) return;
            layersSet = true;
            for (int i = 0; i < 32; i++) Physics.IgnoreLayerCollision(ShellLayer, i, i != RockLayer);
        }

        readonly HashSet<Collider> plates = new();
        Collider[] solid;
        ClumpContainer cc;
        Rigidbody body;
        Transform frame;
        Vector3 lastPos; Quaternion lastRot; bool has;
        public Vector3 LinVel { get; private set; }
        public Vector3 AngVel { get; private set; }
        public ClumpContainer Container => cc;
        public Rigidbody Body => body;
        static PhysicsMaterial slick;

        /// <summary>Give `owner`'s bucket (its clump container `cc`, moving with `frame`) a rock shell. `solid` = the
        /// bucket's solid tool box(es): rocks pass through those and lie on the plates instead.</summary>
        public static RockShell Add(GameObject owner, ClumpContainer cc, Transform frame, Transform tip, params Collider[] solid)
        {
            if (!On || cc == null || frame == null) return null;
            var s = owner.AddComponent<RockShell>();
            s.cc = cc; s.frame = frame; s.solid = solid; s.body = owner.GetComponent<Rigidbody>();
            // (the steel itself is slick: the grip is worked out here, from how the bucket moves, see Boulder.Carry)
            slick ??= new PhysicsMaterial("Bucket steel")
            {
                dynamicFriction = 0.05f, staticFriction = 0.05f, bounciness = 0f,
                frictionCombine = PhysicsMaterialCombine.Minimum, bounceCombine = PhysicsMaterialCombine.Minimum,
            };
            Vector3 h = cc.Half;
            float thick = Mathf.Clamp(Mathf.Min(h.x, Mathf.Min(h.y, h.z)) * 0.25f, 0.04f, 0.2f);
            SetLayers();
            foreach (var c in cc.BuildRockShell(thick, tip != null ? tip.position : (Vector3?)null)) { c.sharedMaterial = slick; c.gameObject.layer = ShellLayer; s.plates.Add(c); }
            cc.catchRocks = false; // (no picking rocks up by magic: they have to be scooped in)
            foreach (var b in Boulder.All) s.Ignore(b);
            return s;
        }

        /// <summary>The solid "Tool Bucket" and "Tool Teeth" boxes under `root` (the plates and the lip stand in for them).</summary>
        public static Collider[] SolidOf(Transform root)
        {
            var l = new List<Collider>();
            if (root != null) foreach (var c in root.GetComponentsInChildren<Collider>(true)) if (c.name == "Tool Bucket" || c.name == "Tool Teeth") l.Add(c);
            return l.ToArray();
        }

        void OnEnable() => all.Add(this);
        void OnDisable() => all.Remove(this);

        public IEnumerable<Collider> Plates => plates;
        public bool IsPlate(Collider c) => c != null && plates.Contains(c);

        /// <summary>Rocks don't hit the bucket's solid box (they'd never get inside it), only its plates.</summary>
        public void Ignore(Boulder b)
        {
            if (solid == null || b == null) return;
            foreach (var bc in b.GetComponents<Collider>())
                foreach (var c in solid) if (c != null && bc != null) Physics.IgnoreCollision(bc, c, true);
        }

        void Start()
        {
            foreach (var terr in FindObjectsByType<TerrainCollider>(FindObjectsSortMode.None))
                foreach (var c in plates) if (c != null) Physics.IgnoreCollision(c, terr, true);
        }

        // how the bucket is moving (it's posed each frame, not by physics): what a rock lying in it is dragged along by
        void LateUpdate()
        {
            float dt = Time.deltaTime;
            Vector3 p = frame.position; Quaternion q = frame.rotation;
            if (has && dt > 1e-5f)
            {
                Vector3 v = (p - lastPos) / dt;
                (q * Quaternion.Inverse(lastRot)).ToAngleAxis(out float ang, out Vector3 axis);
                if (ang > 180f) ang -= 360f;
                Vector3 w = float.IsFinite(axis.x) && axis.sqrMagnitude > 0.5f ? axis.normalized * (ang * Mathf.Deg2Rad / dt) : Vector3.zero;
                // (a reposition or a respawn is a jump, not a swing)
                if (v.sqrMagnitude > 900f) { v = Vector3.zero; w = Vector3.zero; }
                float k = 1f - Mathf.Exp(-dt / 0.05f);
                LinVel = Vector3.Lerp(LinVel, v, k);
                AngVel = Vector3.Lerp(AngVel, Vector3.ClampMagnitude(w, 6f), k);
            }
            lastPos = p; lastRot = q; has = true;

            // the rocks lying in it take up room
            float vol = 0f;
            foreach (var b in Boulder.All)
                if (b != null && !b.Held && !b.embedded && cc.InBox(b.transform.position, b.radius)) vol += b.volume;
            cc.LooseRockVolume = vol;
        }

        public Vector3 PointVelocity(Vector3 p) => LinVel + Vector3.Cross(AngVel, p - frame.position);
    }
}
