using System.Collections.Generic;
using FPSBase.Core;
using FPSBase.Grains;
using FPSBase.Mining;
using UnityEngine;

namespace FPSBase.Vehicles
{
    /// <summary>
    /// (Dec 2026, "also put the quick hitch to use. add a new clean up bucket. wider then the current ones. excavator specific")
    /// The quick hitch: every excavator has a second bucket of its own size, a clean-up (ditching / grading) bucket: about two
    /// thirds wider than its digging bucket, shallower, a straight cutting edge with no teeth, on the same hitch (Editor:
    /// FleetCleanBucket.cs builds it).
    /// (Dec 2026, "The way I want to change attachments between buckets is you can just hit an unload attachment button that will unload
    /// whatever attachment you want from the machine and it spawns just in front of the blade, and then you can use a hot key to
    /// disconnect your quick hitch with your bucket on it and it falls off with real gravity, and then you line up your new bucket and
    /// re-enable your quick hitch, and store your old bucket with the scrolling menu on the machine.")
    /// The machine carries the buckets that aren't on its hitch (to start: the clean-up bucket). Its menu unloads one (set down on the
    /// ground in front of the blade, a real body: LooseBucket.cs) and stores one lying near it. The hitch key, from the seat, lets the
    /// bucket on the hitch go (it falls off; the machine has no bucket then: the arm works, nothing digs), and with the hitch open
    /// couples a bucket made for this machine whose pins it's lined up over. The bucket that's on hangs off the hitch under the bucket's
    /// pivot (its steel is what cuts the ground and holds the clods); one that isn't is stowed, out from under the pivot and hidden.
    /// What's on the hitch and what's stored are saved with the machine and sent to a friend's game.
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

        /// <summary>The clean-up bucket is on (not the digging bucket). With the hitch open: the one that was on last.</summary>
        public bool CleanBucketOn { get; private set; }
        /// <summary>This machine has the quick hitch and its two buckets.</summary>
        public bool HasCleanBucket => cleanBucketMesh != null && digBucketMesh != null && bucketTip != null && bucketPivot != null;
        /// <summary>Why the last swap was refused: "load" (dirt in it), "ground" (in the ground), "none" (no other bucket); "" = it wasn't.</summary>
        public string SwapRefused { get; private set; } = "";
        /// <summary>The width of the bucket that's on (m; 0 with the hitch open).</summary>
        public float BucketWidthNow => HitchEmpty ? 0f : CleanBucketOn ? cleanWidth : digWidth;

        /// <summary>The quick hitch is open: no bucket on it (the arm works; nothing digs, holds dirt or pushes clods).</summary>
        public bool HitchEmpty { get; private set; }
        /// <summary>Which bucket is on the hitch: LooseBucket.Dig, LooseBucket.Clean, or -1 (none).</summary>
        public int OnHitch => HitchEmpty ? -1 : CleanBucketOn ? LooseBucket.Clean : LooseBucket.Dig;
        /// <summary>Why the hitch key last did nothing: "load", "ground" (letting go), "reach" (nothing lined up), "model" (one lined up that
        /// isn't made for this machine), "none" (no quick hitch here); "" = it did.</summary>
        public string HitchNote { get; private set; } = "";
        /// <summary>How far the hitch can be from a bucket's pins and still couple it (m): a good hand's width on the 5 t, more on the big ones.</summary>
        public float HitchReach => 0.35f * Mathf.Max(1f, sizeScale / 1.442f);
        /// <summary>How far (deg) the hitch can be turned about its pins from the bucket's and still couple it.</summary>
        public static float CoupleAngle = 75f;
        /// <summary>How far from the machine (m, outside its footprint) a bucket can lie and still be stored from its menu.</summary>
        public float StoreReach => 3.5f * Mathf.Max(1f, sizeScale / 2.37f);

        // the buckets carried on the machine (not on the hitch): LooseBucket.Dig / .Clean
        readonly List<int> stored = new(); bool storedInit;
        /// <summary>The buckets carried on the machine (not on the hitch).</summary>
        public IReadOnlyList<int> StoredBuckets { get { InitStored(); return stored; } }
        void InitStored()
        {
            if (storedInit) return;
            storedInit = true;
            if (HasCleanBucket) stored.Add(CleanBucketOn ? LooseBucket.Dig : LooseBucket.Clean);
        }

        // the digging bucket's own numbers, kept from before the first swap
        bool digKept; Vector3 digTipLocal, digLoadPos, digLoadScale, digToolPos, digToolSize; Quaternion digToolRot;
        float digCap, digRad, digRateK, dumpRateK; Transform digHome, stowed; BoxCollider toolBucket;
        bool rockShellOff;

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
        /// Puts the clean-up bucket on (`on`) or the digging bucket, straight from the machine's store (the one coming off goes into it).
        /// Refused (false, and <see cref="SwapRefused"/> says why) with dirt in the bucket or the bucket in the ground, unless `force` (a
        /// save being loaded). With the hitch open, that bucket goes straight on.
        /// </summary>
        public bool SetCleanBucket(bool on, bool force = false)
        {
            SwapRefused = "";
            if (!HasCleanBucket) { SwapRefused = "none"; return false; }
            InitStored();
            int want = on ? LooseBucket.Clean : LooseBucket.Dig;
            if (HitchEmpty)
            {
                int i = stored.IndexOf(want); if (i >= 0) stored.RemoveAt(i);
                PutOn(on);
                return true;
            }
            if (on == CleanBucketOn) return true;
            if (!force)
            {
                if (BucketHasDirt()) { SwapRefused = "load"; return false; }
                if (BucketInGround()) { SwapRefused = "ground"; return false; }
            }
            int j = stored.IndexOf(want); if (j >= 0) stored.RemoveAt(j);
            stored.Add(on ? LooseBucket.Dig : LooseBucket.Clean);
            PutOn(on);
            return true;
        }

        /// <summary>The clean-up bucket (`on`) or the digging bucket onto the hitch, with all that goes with it (from either bucket, or none).</summary>
        void PutOn(bool on)
        {
            KeepDigBucket();
            HitchEmpty = false;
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
                toolBucket.enabled = true;
                toolBucket.transform.localPosition = on ? cleanToolPos : digToolPos;
                toolBucket.transform.localRotation = on ? cleanToolRot : digToolRot;
                toolBucket.size = on ? cleanToolSize : digToolSize;
            }
            var ttc = TeethCollider(); if (ttc != null) ttc.enabled = true;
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
                if (rs != null || rockShellOff)
                {
                    if (rs != null) Destroy(rs);
                    rockShellOff = false;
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
        }

        Collider TeethCollider()
        {
            var tt = bucketPivot != null ? bucketPivot.Find("Tool Teeth") : null;
            return tt != null ? tt.GetComponent<Collider>() : null;
        }

        /// <summary>The bucket comes off the hitch (stowed out of sight: the loose one is made by whoever let it go). The hitch is open:
        /// the machine has no bucket, no load, nothing that digs or holds clods; the hitch's own steel still can't go into the ground.</summary>
        void TakeOff()
        {
            if (HitchEmpty || !HasCleanBucket) return;
            KeepDigBucket();
            if (gMode) GrainsOff();
            (CleanBucketOn ? cleanBucketMesh : digBucketMesh).SetParent(stowed, false);
            HitchEmpty = true;
            bucketLoad = default; onLip = 0f;
            bucketCapacity = 0f;
            var cc = rockBox; if (cc != null) cc.ClearSilently();
            var rs = GetComponent<RockShell>(); if (rs != null) { Destroy(rs); rockShellOff = true; }
            if (toolBucket != null) toolBucket.enabled = false;
            var ttc = TeethCollider(); if (ttc != null) ttc.enabled = false;
            if (bucketLoadVisual != null) bucketLoadVisual.gameObject.SetActive(false);
            // (the steel the ground holds back now: the hitch's)
            shellLocal = null; BuildShell(); shellHasPrev = false; bucketHalfWidth = 0f;
            tools = ToolColliders.Find(transform); ToolColliders.IgnoreGround(tools); toolPiles.Clear();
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
                var keys = new List<int>();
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

        // ------------------------------------------------------------------ the buckets off the machine

        /// <summary>The drawn shape of this machine's bucket `kind`, in the hitch pin's frame (LooseBucket.Shape). Null: no quick hitch.</summary>
        public LooseBucket.Shape BucketShape(int kind)
        {
            if (!HasCleanBucket) return null;
            Transform root = kind == LooseBucket.Clean ? cleanBucketMesh : digBucketMesh;
            Transform home = digKept ? digHome : digBucketMesh.parent;
            return LooseBucket.ShapeOf(this, kind, root, home, bucketPivot);
        }

        /// <summary>The dealer listing this machine is (its paint), -1 if it isn't one.</summary>
        int PaintListing { get { var bf = GetComponent<BoughtFrom>(); return bf != null ? bf.listing : -1; } }

        /// <summary>
        /// Lets the bucket on the hitch go: it comes off where it hangs as a real body and falls (refused with dirt in it, or with it down
        /// in the ground: <see cref="HitchNote"/> says why). Returns the loose bucket.
        /// </summary>
        public LooseBucket ReleaseHitch()
        {
            HitchNote = "";
            if (!HasCleanBucket || HitchEmpty) { HitchNote = "none"; return null; }
            if (BucketHasDirt()) { HitchNote = "load"; return null; }
            if (DeepestInDirt() > 0.12f * Mathf.Max(1f, sizeScale / 1.442f)) { HitchNote = "ground"; return null; }
            KeepDigBucket();
            var s = BucketShape(OnHitch);
            if (s == null) { HitchNote = "none"; return null; }
            var b = LooseBucket.Make(s, PaintListing, bucketPivot.position, bucketPivot.rotation);
            if (b == null) { HitchNote = "none"; return null; }
            b.IgnoreWhileClear(this);
            if (rb != null && !rb.isKinematic) b.Body.linearVelocity = rb.GetPointVelocity(bucketPivot.position);
            TakeOff();
            return b;
        }

        /// <summary>
        /// With the hitch open: couples the bucket made for this machine whose pins the hitch is lined up over (within
        /// <see cref="HitchReach"/>, turned no more than <see cref="CoupleAngle"/> from it). It becomes the machine's bucket, with its own
        /// size, steel and cut. False (and <see cref="HitchNote"/>) if there's none.
        /// </summary>
        public bool CoupleHitch()
        {
            HitchNote = "";
            if (!HasCleanBucket || !HitchEmpty) { HitchNote = "none"; return false; }
            var b = BucketInReach(out var other);
            if (b == null) { HitchNote = other != null ? "model" : "reach"; return false; }
            bool on = b.kind == LooseBucket.Clean;
            var mats = b.Materials();
            b.Remove(true);
            PutOn(on);
            // (in the paint it was: a bucket off another machine of this model)
            int i = 0;
            foreach (var mf in (on ? cleanBucketMesh : digBucketMesh).GetComponentsInChildren<MeshFilter>(true))
            {
                var mr = mf.GetComponent<MeshRenderer>();
                if (mf.sharedMesh == null || mr == null) continue;
                if (i < mats.Count && mats[i] != null && mats[i].Length == mr.sharedMaterials.Length) mr.sharedMaterials = mats[i];
                i++;
            }
            return true;
        }

        /// <summary>The loose bucket made for this machine lined up under the open hitch (null: none). `otherModel`: one lined up that isn't.</summary>
        public LooseBucket BucketInReach(out LooseBucket otherModel)
        {
            otherModel = null;
            if (bucketPivot == null) return null;
            LooseBucket best = null; float bd = float.MaxValue, od = float.MaxValue, reach = HitchReach;
            Vector3 axis = bucketPivot.right;
            foreach (var b in LooseBucket.All)
            {
                if (b == null || b.shape == null) continue;
                Vector3 hitchEar = bucketPivot.position + bucketPivot.rotation * b.shape.ear;
                float d = (b.EarWorld - hitchEar).magnitude;
                if (d > reach) continue;
                // lined up: its pins across the hitch's (not turned round or lying on its side), and not turned too far about them
                if (Vector3.Dot(b.transform.right, axis) < 0.8f) continue;
                if (Vector3.Angle(Vector3.ProjectOnPlane(b.transform.up, axis), Vector3.ProjectOnPlane(bucketPivot.up, axis)) > CoupleAngle) continue;
                if (b.model != displayName) { if (d < od) { od = d; otherModel = b; } continue; }
                if (d < bd) { bd = d; best = b; }
            }
            return best;
        }

        /// <summary>Loose buckets made for this machine lying near enough to store (with how far each is).</summary>
        public List<(LooseBucket b, float d)> BucketsToStore()
        {
            var l = new List<(LooseBucket, float)>();
            var lb = LocalBounds;
            foreach (var b in LooseBucket.All)
            {
                if (b == null || b.model != displayName || b.Col == null) continue;
                Vector3 p = transform.InverseTransformPoint(b.Col.bounds.center);
                float dx = Mathf.Max(0f, Mathf.Abs(p.x - lb.center.x) - lb.extents.x), dz = Mathf.Max(0f, Mathf.Abs(p.z - lb.center.z) - lb.extents.z);
                float d = Mathf.Sqrt(dx * dx + dz * dz) - b.Col.bounds.extents.magnitude * 0.5f;
                if (d <= StoreReach && Mathf.Abs(p.y) < 12f) l.Add((b, Mathf.Max(0f, d)));
            }
            l.Sort((a, c) => a.Item2.CompareTo(c.Item2));
            return l;
        }

        /// <summary>A loose bucket made for this machine goes onto it, out of the world.</summary>
        public bool StoreBucket(LooseBucket b)
        {
            if (b == null || b.model != displayName || !HasCleanBucket) return false;
            InitStored();
            stored.Add(b.kind);
            b.Remove(true);
            return true;
        }

        /// <summary>A bucket carried on the machine is set down on the ground in front of it (in front of the blade, clear of the tracks and
        /// the arm), a real body resting there. Null: it hasn't one of those.</summary>
        public LooseBucket UnloadBucket(int kind)
        {
            InitStored();
            int i = stored.IndexOf(kind);
            if (i < 0) return null;
            var s = BucketShape(kind);
            if (s == null) return null;
            UnloadSpot(s, out var p, out var q);
            var b = LooseBucket.Make(s, PaintListing, p, q);
            if (b == null) return null;
            stored.RemoveAt(i);
            return b;
        }

        static readonly Collider[] unloadNear = new Collider[48];

        /// <summary>Where a bucket of shape `s` is set down: just past the front of the tracks or the blade, sitting on its back with its pins
        /// up, squared to the machine (so it's driven straight up to, to couple), on the ground; further out if something's in the way.</summary>
        void UnloadSpot(LooseBucket.Shape s, out Vector3 pos, out Quaternion rot)
        {
            Vector3 fwd = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
            fwd.Normalize();
            Quaternion up = LooseBucket.EarUp(s);
            rot = Quaternion.LookRotation(fwd, Vector3.up) * up;
            // the bucket's own back (toward the machine) and bottom, turned the way it's set down
            float minZ = float.MaxValue, minY = float.MaxValue;
            foreach (var p in s.pts) { Vector3 v = up * p; minZ = Mathf.Min(minZ, v.z); minY = Mathf.Min(minY, v.y); }
            // the front of the machine below the house (the tracks, the blade): everything drawn that doesn't swing with the house
            float front = 0f;
            var hull = GetComponent<BoxCollider>();
            if (hull != null) front = (hull.center.z + hull.size.z * 0.5f) * transform.lossyScale.z;
            if (bladeEdge != null) front = Mathf.Max(front, Vector3.Dot(bladeEdge.position - transform.position, fwd));
            Vector3 af = new Vector3(Mathf.Abs(fwd.x), 0f, Mathf.Abs(fwd.z));
            foreach (var r in GetComponentsInChildren<Renderer>())
            {
                if (!r.enabled || r is ParticleSystemRenderer || r is LineRenderer || (upper != null && r.transform.IsChildOf(upper))) continue;
                if (bucketLoadVisual != null && r.transform.IsChildOf(bucketLoadVisual)) continue;
                var bb = r.bounds;
                if (bb.size.magnitude > 30f) continue;
                front = Mathf.Max(front, Vector3.Dot(bb.center - transform.position, fwd) + Vector3.Dot(bb.extents, af));
            }
            float k = Mathf.Max(1f, sizeScale / 1.442f), gap = 0.3f * k;
            pos = transform.position;
            for (int step = 0; step < 14; step++)
            {
                Vector3 at = transform.position + fwd * (front + gap + step * 0.35f * k - minZ);
                pos = new Vector3(at.x, GroundY(at) - minY + 0.02f, at.z);
                if (SpotClear(s, pos, rot)) return;
            }
        }

        /// <summary>The top of the ground (or whatever solid's lying on it, not this machine) at `at`.</summary>
        float GroundY(Vector3 at)
        {
            float top = float.MinValue;
            foreach (var h in Physics.RaycastAll(new Vector3(at.x, at.y + 30f, at.z), Vector3.down, 80f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (h.collider.transform.IsChildOf(transform) || h.collider.attachedRigidbody != null) continue;
                if (h.point.y > top) top = h.point.y;
            }
            var site = DigSite.At(at);
            if (site != null && site.Contains(at)) top = Mathf.Max(top, site.SurfaceY(at));
            return top > float.MinValue ? top : at.y;
        }

        /// <summary>Nothing of a machine (this one or another), a block or another bucket where a bucket of shape `s` would stand.</summary>
        bool SpotClear(LooseBucket.Shape s, Vector3 p, Quaternion q)
        {
            Vector3 half = s.bounds.extents * 0.97f + Vector3.one * 0.05f;
            int n = Physics.OverlapBoxNonAlloc(p + q * s.bounds.center + Vector3.up * 0.04f, half, unloadNear, q, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var c = unloadNear[i];
                if (c == null) continue;
                if (c.transform.IsChildOf(transform) || c.attachedRigidbody != null) return false;
            }
            return true;
        }

        /// <summary>A friend's game ran it last: this game takes it over before changing what's on it, so it sticks.</summary>
        void TakeOverHitch()
        {
            if (!NetRemote) return;
            SetNetRemote(false);
            NetEntered?.Invoke(this);
            NetExited?.Invoke(this);
        }

        static string Cap(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpper(s[0]) + s.Substring(1);

        /// <summary>The machine's menu: unload a bucket it carries, store one lying by it.</summary>
        protected override void ExtraOptions(List<InteractOption> list)
        {
            base.ExtraOptions(list);
            if (!HasCleanBucket) return;
            InitStored();
            bool friend = NetRemoteDriven;
            var shown = new HashSet<int>();
            foreach (int k in stored)
            {
                if (!shown.Add(k)) continue;
                int kk = k, count = 0;
                foreach (int s in stored) if (s == k) count++;
                list.Add(new InteractOption
                {
                    label = $"Unload the {LooseBucket.KindName(kk)}   (set it down in front of the machine{(count > 1 ? $", {count} on it" : "")})",
                    enabled = !friend, note = friend ? "a friend is in it" : null,
                    run = _ =>
                    {
                        TakeOverHitch();
                        var b = UnloadBucket(kk);
                        GameUI.Toast(b != null ? $"Unloaded the {LooseBucket.KindName(kk)} in front of the {displayName}: line the open quick hitch up over its pins and press {N(SwapKey)} in the seat to couple it"
                            : $"The {displayName} has no {LooseBucket.KindName(kk)} on it");
                    },
                });
            }
            foreach (var (b, d) in BucketsToStore())
            {
                var bb = b;
                list.Add(new InteractOption
                {
                    label = $"Store the {LooseBucket.KindName(bb.kind)}   (lying {d:0.0} m away)",
                    enabled = !friend, note = friend ? "a friend is in it" : null,
                    run = _ =>
                    {
                        TakeOverHitch();
                        if (bb != null && StoreBucket(bb)) GameUI.Toast($"{Cap(LooseBucket.KindName(bb.kind))} stored on the {displayName}");
                    },
                });
            }
        }

        /// <summary>The hitch's key (Controls: X, pad Y).</summary>
        static GameAction SwapKey => GameAction.SwapBucket;

        /// <summary>From the seat: the hitch key lets the bucket go, or with the hitch open couples the bucket lined up under it.</summary>
        void HitchKeys()
        {
            if (!HasCleanBucket || !Controls.Pressed(SwapKey)) return;
            if (!HitchEmpty)
            {
                string what = LooseBucket.KindName(OnHitch);
                if (ReleaseHitch() != null) GameUI.Toast($"Quick hitch open: the {what} drops off. Line the hitch up over a bucket's pins and press {N(SwapKey)} to couple it");
                else GameUI.Toast(HitchNote == "load" ? "Quick hitch: empty the bucket first" : "Quick hitch: lift the bucket clear of the ground first");
                return;
            }
            if (CoupleHitch()) GameUI.Toast($"Quick hitch: {LooseBucket.KindName(OnHitch)} coupled ({BucketWidthNow:0.0} m wide, holds {bucketCapacity:0.00} m³)");
            else GameUI.Toast(HitchNote == "model" ? $"Quick hitch: that bucket isn't made for the {displayName}" : "Quick hitch: no bucket's pins in reach - line the open hitch up over a bucket's pins and try again");
        }

        string StoredText()
        {
            InitStored();
            if (stored.Count == 0) return "none";
            var l = new List<string>(); foreach (int k in stored) l.Add(LooseBucket.KindName(k));
            return string.Join(", ", l);
        }

        string HitchLine
        {
            get
            {
                if (!HasCleanBucket) return "";
                if (HitchEmpty)
                {
                    var near = BucketInReach(out var other);
                    string s = near != null ? $"the {LooseBucket.KindName(near.kind)}'s pins are in reach - {N(SwapKey)} couple it"
                        : other != null ? "the bucket under it isn't made for this machine" : $"line it up over a bucket's pins, then {N(SwapKey)}";
                    return $"\nQuick hitch open, no bucket on (nothing digs): {s}\nOn the machine: {StoredText()} (unload from its menu)";
                }
                return $"\nBucket on the quick hitch: {(CleanBucketOn ? $"clean-up ({cleanWidth:0.0} m)" : $"digging ({digWidth:0.0} m)")} - {N(SwapKey)} let it go (empty, held clear)\nOn the machine: {StoredText()} (unload from its menu)";
            }
        }
        string HitchHint => !HasCleanBucket ? "" : $"\n{N(SwapKey)} quick hitch: let the bucket go / couple one lined up under it";

        // what's on the hitch and what's carried go to a friend's game with the arm's pose
        readonly List<int> netKinds = new();
        void NetWriteHitch(System.IO.BinaryWriter w)
        {
            InitStored();
            w.Write((byte)(HitchEmpty ? 0 : CleanBucketOn ? 2 : 1));
            w.Write((byte)Mathf.Min(255, stored.Count));
            for (int i = 0; i < stored.Count && i < 255; i++) w.Write((byte)stored[i]);
        }
        void NetReadHitch(System.IO.BinaryReader r)
        {
            int code = r.ReadByte(), n = r.ReadByte();
            netKinds.Clear();
            for (int i = 0; i < n; i++) netKinds.Add(r.ReadByte());
            SetHitchState(code, netKinds);
        }

        /// <summary>What's on the hitch (0 none, 1 the digging bucket, 2 the clean-up bucket) and what's carried, as they're given (a save, a
        /// friend's game): nothing is let go or picked up, it's just so.</summary>
        public void SetHitchState(int code, IList<int> kinds)
        {
            if (!HasCleanBucket) return;
            InitStored();
            if (code == 0) { if (!HitchEmpty) TakeOff(); }
            else { bool on = code == 2; if (HitchEmpty || on != CleanBucketOn) PutOn(on); }
            stored.Clear();
            foreach (int k in kinds) if (k == LooseBucket.Dig || k == LooseBucket.Clean) stored.Add(k);
        }

        // the save: after the pose, the bucket that's on (as before: 1 the clean-up bucket), then what's on the hitch and what's carried
        void HitchSave(List<float> p)
        {
            InitStored();
            p.Add(CleanBucketOn && !HitchEmpty ? 1f : 0f);
            p.Add(HitchEmpty ? 0f : CleanBucketOn ? 2f : 1f);
            p.Add(stored.Count);
            foreach (int k in stored) p.Add(k);
        }
        void HitchLoad(float[] p)
        {
            if (p.Length >= 8)
            {
                int n = Mathf.Clamp(Mathf.RoundToInt(p[7]), 0, p.Length - 8);
                var kinds = new List<int>();
                for (int i = 0; i < n; i++) kinds.Add(Mathf.RoundToInt(p[8 + i]));
                SetHitchState(Mathf.RoundToInt(p[6]), kinds);
            }
            // (a save from before the hitch could be let go: that bucket on, the other carried; from before the hitch, the digging bucket on)
            else if (p.Length >= 6) SetCleanBucket(p[5] > 0.5f, true);
        }
    }
}
