using FPSBase.Core;
using FPSBase.Grains;
using FPSBase.Mining;
using UnityEngine;

namespace FPSBase.Vehicles
{
    /// <summary>
    /// (Dec 2026, "also put the quick hitch to use. add a new clean up bucket. wider then the current ones. excavator specific")
    /// The quick hitch: every excavator carries a second bucket of its own size, a clean-up (ditching / grading) bucket: about two
    /// thirds wider than its digging bucket, shallower, a straight cutting edge with no teeth, on the same hitch (Editor:
    /// FleetCleanBucket.cs builds it). From the seat, with the bucket empty and held clear of the ground, the hitch key swaps them.
    /// The bucket that's on hangs off the hitch under the bucket's pivot (its steel is what cuts the ground and holds the clods); the
    /// other one is stowed, out from under the pivot and hidden. Which one's on is saved with the machine and sent to a friend's game.
    /// </summary>
    public partial class MiniExcavator
    {
        [Header("Quick hitch: the clean-up bucket")]
        [Tooltip("The digging bucket's own meshes (a child of the bucket's shape, under the hitch).")]
        public Transform digBucketMesh;
        [Tooltip("The clean-up bucket's meshes: kept stowed (out from under the bucket's pivot, hidden) while the digging bucket is on.")]
        public Transform cleanBucketMesh;
        [Tooltip("The clean-up bucket's cutting edge (its middle), where its load sits (box) and its solid tool box, in the bucket shape's frame.")]
        public Vector3 cleanTipLocal, cleanLoadPos, cleanLoadScale, cleanToolPos, cleanToolSize;
        public Quaternion cleanToolRot = Quaternion.identity;
        [Tooltip("What the clean-up bucket holds (m3, from its shape against the digging bucket's), and both buckets' widths (m).")]
        public float cleanCapacity, cleanWidth, digWidth;

        /// <summary>The clean-up bucket is on (not the digging bucket).</summary>
        public bool CleanBucketOn { get; private set; }
        /// <summary>This machine has the clean-up bucket to swap to.</summary>
        public bool HasCleanBucket => cleanBucketMesh != null && digBucketMesh != null && bucketTip != null && bucketPivot != null;
        /// <summary>Why the last swap was refused: "load" (dirt in it), "ground" (in the ground), "none" (no other bucket); "" = it wasn't.</summary>
        public string SwapRefused { get; private set; } = "";
        /// <summary>The width of the bucket that's on (m).</summary>
        public float BucketWidthNow => CleanBucketOn ? cleanWidth : digWidth;

        // the digging bucket's own numbers, kept from before the first swap
        bool digKept; Vector3 digTipLocal, digLoadPos, digLoadScale, digToolPos, digToolSize; Quaternion digToolRot;
        float digCap, digRad, digRateK, dumpRateK; Transform digHome, stowed; BoxCollider toolBucket;

        void KeepDigBucket()
        {
            if (digKept) return;
            digKept = true;
            digHome = digBucketMesh.parent; stowed = cleanBucketMesh.parent;
            digTipLocal = bucketTip.localPosition;
            digLoadPos = loadBasePos; digLoadScale = loadBaseScale;
            foreach (var c in bucketPivot.GetComponentsInChildren<BoxCollider>(true)) if (c.name == "Tool Bucket") { toolBucket = c; break; }
            if (toolBucket != null) { digToolPos = toolBucket.transform.localPosition; digToolRot = toolBucket.transform.localRotation; digToolSize = toolBucket.size; }
            digCap = bucketCapacity; digRad = digRadius;
            digRateK = digRate / Mathf.Max(1e-4f, bucketCapacity); dumpRateK = dumpRate / Mathf.Max(1e-4f, bucketCapacity);
        }

        /// <summary>Dirt in the bucket (its load, or grains held in it).</summary>
        bool BucketHasDirt() => bucketLoad.volume > 0.004f || (gMode && gTool != null && gTool.Inside * GrainSim.Vg > 0.004f);

        /// <summary>Any of the bucket's steel in the ground (more than a couple of centimetres).</summary>
        bool BucketInGround() => DeepestInDirt() > 0.03f;

        /// <summary>
        /// Puts the clean-up bucket on (`on`) or the digging bucket. Refused (false, and <see cref="SwapRefused"/> says why) with dirt in
        /// the bucket or the bucket in the ground, unless `force` (a save being loaded, a friend's game saying which is on).
        /// </summary>
        public bool SetCleanBucket(bool on, bool force = false)
        {
            SwapRefused = "";
            if (!HasCleanBucket) { SwapRefused = "none"; return false; }
            if (on == CleanBucketOn) return true;
            if (!force)
            {
                if (BucketHasDirt()) { SwapRefused = "load"; return false; }
                if (BucketInGround()) { SwapRefused = "ground"; return false; }
            }
            KeepDigBucket();
            CleanBucketOn = on;
            // the bucket that's on hangs off the hitch (under the bucket's pivot: the clods' steel and the bucket's cut are made from the
            // meshes under it); the other is stowed, out from under it and hidden
            Transform onMesh = on ? cleanBucketMesh : digBucketMesh, offMesh = on ? digBucketMesh : cleanBucketMesh;
            offMesh.SetParent(stowed, false);
            onMesh.SetParent(digHome, false);
            // its cutting edge, its size and how fast it fills and pours
            bucketTip.localPosition = on ? cleanTipLocal : digTipLocal;
            bucketCapacity = on ? cleanCapacity : digCap;
            digRadius = on ? digRad * cleanWidth / Mathf.Max(0.05f, digWidth) : digRad;
            digRate = bucketCapacity * digRateK; dumpRate = bucketCapacity * dumpRateK;
            // its solid box (pushes things, rocks lie on its plates)
            if (toolBucket != null)
            {
                toolBucket.transform.localPosition = on ? cleanToolPos : digToolPos;
                toolBucket.transform.localRotation = on ? cleanToolRot : digToolRot;
                toolBucket.size = on ? cleanToolSize : digToolSize;
            }
            // where its load sits
            loadBasePos = on ? cleanLoadPos : digLoadPos; loadBaseScale = on ? cleanLoadScale : digLoadScale;
            if (bucketLoadVisual != null) { bucketLoadVisual.localPosition = loadBasePos; bucketLoadVisual.localScale = loadBaseScale; }
            var cc = rockBox;
            if (cc != null && bucketLoadVisual != null)
            {
                cc.ClearSilently();
                cc.Reshape(loadBasePos, loadBaseScale, bucketCapacity);
                if (bucketMouth.sqrMagnitude > 0.01f) cc.SetMouth(bucketMouth.normalized);
                cc.SetLip(bucketTip.position);
                // the plates real rocks lie on, round this bucket's load
                var rs = GetComponent<RockShell>();
                if (rs != null)
                {
                    Destroy(rs);
                    RockShell.Add(gameObject, cc, bucketLoadVisual.parent, bucketTip, RockShell.SolidOf(bucketPivot));
                }
            }
            // its steel: the points that cut the ground, the cutting edge's own box
            BuildShell(); shellHasPrev = false; bucketHalfWidth = 0f;
            HitchTeeth(on);
            var dm = GetComponent<DumpMarker>(); if (dm != null) dm.ringRadius = Mathf.Max(0.35f, digRadius * 1.3f);
            tools = ToolColliders.Find(transform); ToolColliders.IgnoreGround(tools); toolPiles.Clear();
            // and the clods' hitbox, made from the bucket that's on now
            GrainBoxes();
            return true;
        }

        /// <summary>The cutting edge's points and its box. The clean-up bucket's edge bites all the way across (the digging bucket's
        /// teeth are the points round its tip, as BuildShell marks them).</summary>
        void HitchTeeth(bool clean)
        {
            if (shellLocal == null || shellTooth == null) return;
            Vector3 tipL = bucketPivot.InverseTransformPoint(bucketTip.position);
            if (clean)
            {
                float r = Mathf.Max(0.06f, 0.06f * tipL.magnitude);
                for (int i = 0; i < shellLocal.Length; i++)
                {
                    Vector3 d = shellLocal[i] - tipL; d.x = 0f;
                    shellTooth[i] = d.magnitude < r;
                }
                var keys = new System.Collections.Generic.List<int>();
                Keys(shellLocal, 0, shellLocal.Length, 192, 8, i => shellTooth[i] && i % 3 == 0, keys);
                shellKey = keys.ToArray();
            }
            Bounds teeth = default; bool any = false;
            for (int i = 0; i < shellLocal.Length; i++)
            {
                if (!shellTooth[i]) continue;
                if (!any) { teeth = new Bounds(shellLocal[i], Vector3.zero); any = true; } else teeth.Encapsulate(shellLocal[i]);
            }
            var tt = bucketPivot.Find("Tool Teeth");
            if (!any || tt == null) return;
            tt.localPosition = teeth.center; tt.localRotation = Quaternion.identity;
            var bc = tt.GetComponent<BoxCollider>();
            if (bc == null) return;
            Vector3 sz = teeth.size, ls = bucketPivot.lossyScale;
            float thin = 0.03f / Mathf.Max(0.01f, Mathf.Abs(ls.x));
            bc.center = Vector3.zero;
            bc.size = new Vector3(Mathf.Max(sz.x, thin), Mathf.Max(sz.y, thin), Mathf.Max(sz.z, thin));
        }

        /// <summary>(tests) the width across the cutting edge of the bucket that's on, measured off its drawn meshes (m).</summary>
        public float DrawnBucketWidth()
        {
            if (bucketPivot == null || bucketTip == null) return 0f;
            float lo = float.MaxValue, hi = float.MinValue;
            Vector3 right = bucketPivot.right, tip = bucketTip.position;
            foreach (var mf in bucketPivot.GetComponentsInChildren<MeshFilter>())
            {
                if (mf.sharedMesh == null || !mf.sharedMesh.isReadable || mf.transform.name.Contains("Load") || mf.transform.name.Contains("dirt")) continue;
                var vs = mf.sharedMesh.vertices; var m = mf.transform.localToWorldMatrix;
                for (int i = 0; i < vs.Length; i++)
                {
                    float x = Vector3.Dot(m.MultiplyPoint3x4(vs[i]) - tip, right);
                    lo = Mathf.Min(lo, x); hi = Mathf.Max(hi, x);
                }
            }
            return hi > lo ? hi - lo : 0f;
        }

        /// <summary>The hitch's key (Controls: X, pad Y).</summary>
        static GameAction SwapKey => GameAction.SwapBucket;

        /// <summary>From the seat: the hitch key swaps the bucket, and says which is on (or what to do first).</summary>
        void HitchKeys()
        {
            if (!HasCleanBucket || !Controls.Pressed(SwapKey)) return;
            bool want = !CleanBucketOn;
            if (SetCleanBucket(want))
                GameUI.Toast(want ? $"Quick hitch: clean-up bucket on ({cleanWidth:0.0} m wide, smooth edge)" : $"Quick hitch: digging bucket on ({digWidth:0.0} m wide)");
            else GameUI.Toast(SwapRefused == "load" ? "Quick hitch: empty the bucket first" : "Quick hitch: lift the bucket clear of the ground first");
        }

        string HitchLine => !HasCleanBucket ? "" : $"\nBucket on the hitch: {(CleanBucketOn ? $"clean-up ({cleanWidth:0.0} m)" : $"digging ({digWidth:0.0} m)")} - {N(SwapKey)} swap (empty, held clear)";
        string HitchHint => !HasCleanBucket ? "" : $"\n{N(SwapKey)} swap bucket (quick hitch): digging / clean-up";

        // which one's on goes to a friend's game with the arm's pose, and is saved with it
        void NetWriteHitch(System.IO.BinaryWriter w) => w.Write(CleanBucketOn);
        void NetReadHitch(System.IO.BinaryReader r) { bool on = r.ReadBoolean(); if (on != CleanBucketOn) SetCleanBucket(on, true); }
    }
}
