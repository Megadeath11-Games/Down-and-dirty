using FPSBase.Mining;
using UnityEngine;

namespace FPSBase.World
{
    /// <summary>
    /// (Nov 29 2026, "if i try to bury a tree make it so that it gets buried realistically deforming the branches if any are left")
    /// A fallen tree lying still, with dirt coming down on it: it used to ride up on top of the dirt (the ground rising under it pushed it up
    /// like a float). Now the dirt holds it where it lies and covers it. Its branches that end up under the dirt are pressed flat by its
    /// weight: bent down along the ground and squashed, and they stay that way (the ones still sticking out of the dirt stand as they were).
    /// A buried tree stays put till it's dug out: with most of the trunk clear again a machine can shove it or a thumb can pick it up, and
    /// with the ground gone from under it, it drops.
    /// </summary>
    public partial class KnockTree
    {
        /// <summary>(tests) false: a fallen tree rides up on dirt dumped on it (the old way).</summary>
        public static bool Burying = true;
        /// <summary>Held where it lies by the dirt on and round it.</summary>
        public bool Buried { get; private set; }
        /// <summary>How much of the trunk's length is in the dirt (0..1).</summary>
        public float Cover { get; private set; }
        /// <summary>Branches pressed flat under the dirt.</summary>
        public int PressedBranches { get { int n = 0; foreach (var b in branches) if (b.go != null && b.press > 0.5f) n++; return n; } }

        const int BurySamples = 7;
        readonly float[] restG = new float[BurySamples], curG = new float[BurySamples];
        readonly Vector3[] restAt = new Vector3[BurySamples]; // (where the ground was looked at when it came to rest)
        float buryTick, restFor, touchedAt = -9f;
        bool haveRest, justLaid;
        Vector3 restPos; Quaternion restRot = Quaternion.identity;
        DigSite burySite;

        bool GroundAt(Vector3 p, out float y)
        {
            if (burySite == null || !burySite.Live || !burySite.Contains(p))
            {
                burySite = DigSite.At(p);
                if (burySite == null || !burySite.Live || !burySite.Contains(p)) { burySite = null; y = 0f; return false; }
            }
            y = burySite.SurfaceY(p);
            return true;
        }

        /// <summary>A machine (or anything else that moves) against it.</summary>
        void BuryTouched(Collision c)
        {
            var rb = c.rigidbody;
            if (rb == null || rb.isKinematic) return;
            var part = rb.GetComponent<TreePart>();
            if (part != null && part.tree == this) return; // (its own branch)
            touchedAt = Time.time;
        }

        void BuryStep()
        {
            if (!Burying || Body == null || hinge != null) return;
            PressBranches(Time.deltaTime);
            if ((buryTick -= Time.deltaTime) > 0f) return;
            buryTick = 0.12f;
            int n = 0, covered = 0, hanging = 0, risen = 0; float rise = 0f;
            for (int k = 0; k < BurySamples; k++)
            {
                float s = height * Mathf.Lerp(0.06f, 0.9f, k / (BurySamples - 1f)), r = trunkR * Mathf.Lerp(1f, 0.3f, s / Mathf.Max(0.1f, height));
                Vector3 p = transform.position + transform.up * s;
                if (!GroundAt(p, out float g)) { curG[k] = float.NaN; continue; }
                n++;
                curG[k] = g;
                if (g >= p.y + 0.4f * r) covered++;
                // (the ground gone from under it since the dirt took hold of it: a tree lying propped on its branches has air under its
                // trunk anyway, and isn't hanging)
                if (Buried && !float.IsNaN(restG[k]) && g < restG[k] - 0.3f && g < p.y - r - 0.15f) hanging++;
                // (how much the ground's come up at the very spots it lay over when it came to rest: not under where the trunk is now,
                // which on bumpy ground reads as a rise when the tree's only shifted, and held a falling tree in the air)
                // (and at two places along it at least, not counting its foot: the hole its roots tore slumps back in a little there, and
                // that's not dirt being put on it)
                if (haveRest && !Buried && k > 0 && !float.IsNaN(restG[k]) && GroundAt(restAt[k], out float gr)) { rise = Mathf.Max(rise, gr - restG[k]); if (gr - restG[k] > 0.05f) risen++; }
            }
            if (n < 3) { if (Buried && NetMine) Release(); justLaid = false; return; }
            Cover = covered / (float)n;
            if (NetMine)
            {
                bool touched = Time.time - touchedAt < 0.5f;
                if (Gripped) { if (Buried) Release(); haveRest = false; restFor = 0f; }
                else if (!Buried)
                {
                    // dirt's come down on or against it where it lay (the ground under it higher than when it came to rest, and nothing's
                    // shoved it): held there, put back where it lay if the rising ground had started to lift it
                    Vector3 moved = transform.position - restPos; moved.y = 0f;
                    if (justLaid && Cover > 0.2f) { System.Array.Copy(curG, restG, BurySamples); Hold(false); }
                    else if (haveRest && risen >= 2 && !touched && moved.sqrMagnitude < 0.3f * 0.3f && Vector3.Angle(transform.up, restRot * Vector3.up) < 12f) Hold(true);
                    else
                    {
                        bool still = Body.IsSleeping() || (Body.linearVelocity.sqrMagnitude < 0.01f && Body.angularVelocity.sqrMagnitude < 0.01f);
                        if (!still || touched) { restFor = 0f; haveRest = false; }
                        else if ((restFor += 0.12f) > 1f && !haveRest)
                        {
                            haveRest = true; restPos = transform.position; restRot = transform.rotation;
                            System.Array.Copy(curG, restG, BurySamples);
                            for (int k = 0; k < BurySamples; k++) restAt[k] = transform.position + transform.up * (height * Mathf.Lerp(0.06f, 0.9f, k / (BurySamples - 1f)));
                        }
                    }
                }
                // (buried: free again with the ground gone from under it, or most of it dug clear and a machine against it)
                else if (hanging * 2 > n || (Cover < 0.35f && touched)) Release();
            }
            justLaid = false;
            // which branches the dirt's over
            foreach (var b in branches)
            {
                if (b.go == null) continue;
                var t = b.go.transform;
                Vector3 mid = t.position + t.forward * (b.len * 0.55f);
                if (!GroundAt(mid, out float g)) continue;
                float depth = g - mid.y; // (dirt over its middle)
                if (b.broken && NetMine && b.rb != null)
                {
                    // a branch lying loose: the same as the trunk, held where it lies when dirt comes down on it
                    if (!b.held)
                    {
                        bool still = b.rb.IsSleeping() || (b.rb.linearVelocity.sqrMagnitude < 0.01f && b.rb.angularVelocity.sqrMagnitude < 0.01f);
                        if (b.haveRest && g - b.restG > 0.05f && (t.position - b.restPos).sqrMagnitude < 0.09f)
                        {
                            b.rb.linearVelocity = Vector3.zero; b.rb.angularVelocity = Vector3.zero;
                            b.rb.isKinematic = true; b.held = true;
                            t.SetPositionAndRotation(b.restPos, b.restRot);
                            mid = t.position + t.forward * (b.len * 0.55f); depth = g - mid.y;
                        }
                        else if (!still) { b.restFor = 0f; b.haveRest = false; }
                        else if ((b.restFor += 0.12f) > 0.45f && !b.haveRest) { b.haveRest = true; b.restG = g; b.restPos = t.position; b.restRot = t.rotation; }
                    }
                    else if (depth < -0.3f) { b.rb.isKinematic = false; b.rb.WakeUp(); b.held = false; b.haveRest = false; b.restFor = 0f; }
                }
                bool inDirt = b.broken ? b.held || !NetMine : Buried || !NetMine;
                if (inDirt) b.pressTo = Mathf.Max(b.pressTo, Mathf.Clamp01((depth + 0.05f) / 0.3f));
            }
        }

        void Hold(bool putBack)
        {
            Buried = true;
            Body.linearVelocity = Vector3.zero; Body.angularVelocity = Vector3.zero;
            Body.isKinematic = true;
            if (putBack) { transform.SetPositionAndRotation(restPos, restRot); Body.position = restPos; Body.rotation = restRot; }
            foreach (var b in branches)
            {
                if (b.go == null || b.broken || b.rb == null) continue;
                b.rb.linearVelocity = Vector3.zero; b.rb.angularVelocity = Vector3.zero;
                b.rb.isKinematic = true; b.held = true;
                b.go.transform.position = transform.TransformPoint(b.localPos);
            }
            NetDirty = true;
        }

        void Release()
        {
            Buried = false; haveRest = false; restFor = 0f;
            if (Body != null) { Body.isKinematic = !NetMine; Body.WakeUp(); }
            foreach (var b in branches)
            {
                if (b.go == null || b.broken || b.rb == null || !b.held) continue;
                b.held = false;
                b.rb.isKinematic = false;
                // (pressed flat under the dirt, its wood's broken at the trunk: it comes away)
                if (b.press > 0.3f) { if (b.joint != null) Destroy(b.joint); BranchBroke(b); }
                b.rb.WakeUp();
            }
        }

        /// <summary>The branches the dirt's on go down under it: bent over flat along the ground and squashed (every frame, eased).</summary>
        void PressBranches(float dt)
        {
            foreach (var b in branches)
            {
                if (b.go == null || b.press >= b.pressTo) continue;
                var t = b.go.transform;
                if (!b.pressInit) { b.pressInit = true; b.rot0 = t.rotation; b.scale0 = t.localScale; }
                b.press = Mathf.MoveTowards(b.press, b.pressTo, dt * 0.7f);
                float k = Mathf.SmoothStep(0f, 1f, b.press);
                // (bent: only where this game runs it and the dirt's holding it; a friend's copy takes its bend from the game that runs it)
                if (NetMine && b.rb != null && b.rb.isKinematic)
                {
                    Vector3 f = b.rot0 * Vector3.forward, flat = new Vector3(f.x, 0f, f.z);
                    if (flat.sqrMagnitude < 1e-4f) flat = Vector3.ProjectOnPlane(transform.up, Vector3.up);
                    if (flat.sqrMagnitude < 1e-4f) flat = Vector3.forward;
                    var down = Quaternion.LookRotation((flat.normalized + Vector3.down * 0.12f).normalized, Vector3.up);
                    t.rotation = Quaternion.Slerp(b.rot0, down, k);
                }
                t.localScale = new Vector3(b.scale0.x * (1f + 0.15f * k), b.scale0.y * Mathf.Lerp(1f, 0.3f, k), b.scale0.z);
            }
        }
    }
}
