using System.Collections.Generic;
using FPSBase.Vehicles;
using UnityEngine;

namespace FPSBase.Grains
{
    /// <summary>
    /// The rest of the machines' steel for the grains: every machine near the grain window pushes grains with its tool boxes
    /// (the "Tool ..." colliders its blade, bucket, arms and stick dig and shove with), each moving part its own grain tool.
    /// They only push (no carrying): grains lying about are shoved aside by a dozer's blade or a loader's bucket, and by an
    /// excavator's stick and boom, instead of the steel passing through them. (The excavator's bucket in grain mode is its
    /// own container: MiniExcavatorGrains.cs.)
    /// </summary>
    public static class GrainPushers
    {
        class Part { public Transform frame; public GrainTool tool; public List<GrainTool.Box> boxes; public bool live; public Object owner; }
        static readonly List<Part> parts = new List<Part>();
        static float scanAt = -9f;
        static GrainSim scanned;
        /// <summary>(tests) parts pushing grains now, and boxes among them.</summary>
        public static int PartCount, BoxCount;
        /// <summary>(tests) false: each part pushes with its rough "Tool" collider boxes (the old way), not the shape it's drawn.</summary>
        public static bool MeshShaped = true;
        /// <summary>(tests) the grid the drawn shape is built on, m, and the most boxes one part gets.</summary>
        public static float ShapeCell = 0.06f; public static int ShapeMaxBoxes = 28;
        static readonly Dictionary<Transform, List<GrainTool.Box>> shapes = new Dictionary<Transform, List<GrainTool.Box>>();
        // (Nov 28 2026, "make sure they match on all the excavators and loaders and dozer blades etc") a part's steel for the grains is
        // the shape it's drawn: its meshes (not those of a part further down that moves on its own, nor the dirt drawn in it) sampled
        // and built up in boxes on a fine grid. A dozer's one collider box was its whole curved blade filled in, a loader's its
        // whole bucket, so the clods sat on air round them. Made once per part.
        // (an excavator's arm: nothing within the bucket's reach of its pin. The bucket's linkage hangs down into its mouth from there
        // and moves with it, and drawn into the stick's shape it was a shelf that kept a fifth of the load in a tipped bucket)
        static bool Shaped(Transform frame, Dictionary<Transform, List<GrainTool.Box>> frames, Transform skipUnder, out List<GrainTool.Box> boxes, Vector3 pin = default, float pinR = 0f)
        {
            if (shapes.TryGetValue(frame, out boxes)) return boxes != null;
            var pts = new List<Vector3>(); Quaternion inv = Quaternion.Inverse(frame.rotation); Vector3 o = frame.position;
            bool Skip(Transform t)
            {
                if (t.name.Contains("Load") || t.name.Contains("dirt") || t.name.Contains("Dirt")) return true;
                if (skipUnder != null && t.IsChildOf(skipUnder)) return true;
                for (var a = t; a != null && a != frame; a = a.parent) if (frames.ContainsKey(a)) return true; // (a moving part of its own)
                return false;
            }
            MiniExcavator.SampleMeshes(frame, Skip, ShapeCell * 0.6f, 40000, (w, t) => { if (pinR <= 0f || (w - pin).sqrMagnitude > pinR * pinR) pts.Add(inv * (w - o)); });
            if (pts.Count < 20) { shapes[frame] = null; boxes = null; return false; }
            boxes = GrainDig.BoxesFromPoints(pts.ToArray(), ShapeCell, 0.008f, ShapeMaxBoxes);
            shapes[frame] = boxes;
            return boxes.Count > 0;
        }

        /// <summary>Off: only the excavator buckets touch the grains (as before).</summary>
        public static bool On = true;

        /// <summary>Every grain step, before the solver: each part's steel where it is now.</summary>
        public static void Step(GrainSim sim)
        {
            if (sim != scanned) { parts.Clear(); scanned = sim; scanAt = -9f; }
            DumpPickup.GrainStepAll(sim);   // the dump boxes first: they're containers, not pushers
            if (!On) { Clear(sim); return; }
            if (Time.time - scanAt > 1f || scanAt < 0f) { scanAt = Time.time; Scan(sim); }
            PartCount = 0; BoxCount = 0;
            for (int i = parts.Count - 1; i >= 0; i--)
            {
                var p = parts[i];
                if (p.frame == null || p.owner == null || p.tool == null || !p.tool.active) { if (p.tool != null) sim.RemoveTool(p.tool); parts.RemoveAt(i); continue; }
                // (an excavator in the grains: its stick and boom where they are at the moment its bucket's clods see the bucket, see
                // MiniExcavator.ArmSmooth; else the arm's parts were a frame apart for the clods)
                if (p.owner is MiniExcavator mex && mex.GrainFramePose(p.frame, out var fp, out var fq)) p.tool.Set(fp, fq);
                else p.tool.Set(p.frame.position, p.frame.rotation);
                // steel appearing round grains throws them out: a part only becomes steel where no grain is
                if (p.tool.boxes.Count == 0 && !sim.AnyIn(p.tool, p.boxes, GrainSim.GrainR)) p.tool.SetBoxes(p.boxes);
                if (p.tool.boxes.Count > 0) { PartCount++; BoxCount += p.boxes.Count; }
            }
        }

        static void Clear(GrainSim sim)
        {
            foreach (var p in parts) if (p.tool != null) sim.RemoveTool(p.tool);
            parts.Clear();
        }

        /// <summary>Which machines' parts push grains: those near the window, nearest first, as many as the sim has tools and boxes left for.</summary>
        static void Scan(GrainSim sim)
        {
            foreach (var p in parts) p.live = false;
            var want = new List<(float d, Transform frame, List<GrainTool.Box> boxes, Object owner)>();
            Vector3 c = sim.WindowCenter;
            foreach (var v in VehicleBase.All)
            {
                if (v == null || !v.isActiveAndEnabled) continue;
                // (a friend's machine: it moves here in steps, as its places come over the network, and steel jumping
                // into the grains flung them everywhere. Our grains are ours to push: Nov 28 2026, "the grains just fly
                // everwhere when digging with the 70 ton")
                if (v.NetRemote) continue;
                Vector3 vp = v.transform.position;
                if (!sim.Covers(vp, -6f)) continue;
                var ex = v as MiniExcavator;
                // (an excavator's bucket is always its own grain steel, never a pusher: looked over before it had come into grain mode,
                // its bucket's drawn shape went in as a solid lump, and a tipped bucket kept a fifth of its load on it)
                Transform skipUnder = ex != null ? ex.bucketPivot : null;
                var groups = new Dictionary<Transform, List<GrainTool.Box>>();
                foreach (var col in v.GetComponentsInChildren<BoxCollider>())
                {
                    if (col.isTrigger || !col.enabled || !col.name.StartsWith("Tool")) continue;
                    if (skipUnder != null && col.transform.IsChildOf(skipUnder)) continue;
                    // (Dec 2026: the plates that carry real rocks in a bucket, see RockShell, are a rough box of their own body under the
                    // machine, not under its bucket: they went in as steel too, a hand's width inside the new 20 t's drawn bucket, and a
                    // bucket opened all the way kept four tenths of its load pinched between the two)
                    if (col.name.StartsWith("Tool Bucket Shell")) continue;
                    var frame = col.transform.parent != null ? col.transform.parent : col.transform;
                    if (!groups.TryGetValue(frame, out var list)) groups[frame] = list = new List<GrainTool.Box>();
                    // the box in its part's frame (the collider's own transform sits in it)
                    var ct = col.transform; Vector3 ls = ct.lossyScale, fs = frame.lossyScale;
                    Vector3 cw = ct.TransformPoint(col.center);
                    Vector3 cl = Quaternion.Inverse(frame.rotation) * (cw - frame.position);
                    Quaternion q = Quaternion.Inverse(frame.rotation) * ct.rotation;
                    Vector3 h = Vector3.Scale(col.size * 0.5f, new Vector3(Mathf.Abs(ls.x), Mathf.Abs(ls.y), Mathf.Abs(ls.z)));
                    list.Add(new GrainTool.Box { c = cl, h = h + Vector3.one * 0.01f, q = q });
                }
                Vector3 pin = ex != null && ex.bucketPivot != null ? ex.bucketPivot.position : Vector3.zero;
                float pinR = ex != null && ex.bucketPivot != null && ex.bucketTip != null ? 1.15f * Vector3.Distance(ex.bucketTip.position, pin) : 0f;
                foreach (var kv in groups) want.Add(((vp - c).sqrMagnitude, kv.Key, MeshShaped && Shaped(kv.Key, groups, skipUnder, out var sb, pin, pinR) ? sb : kv.Value, v));
            }
            want.Sort((a, b) => a.d.CompareTo(b.d));
            // room left after the buckets (and the parts already pushing), keeping room for one more bucket to come into grain mode
            int toolsLeft = GrainSim.MaxTools - sim.ToolsInUse - 2, boxesLeft = GrainSim.MaxBoxes - sim.BoxesInUse - 32;
            foreach (var p in parts) if (p.tool != null && p.tool.active) { toolsLeft++; boxesLeft += p.tool.boxes.Count; }
            foreach (var w in want)
            {
                var have = parts.Find(p => p.frame == w.frame);
                if (w.boxes.Count > boxesLeft || toolsLeft <= 0) continue;
                if (have == null)
                {
                    var t = sim.AddTool(); if (t == null) break;
                    t.carry = false; t.hold = false; t.shed = false; t.heapAbove = 0f; t.capMin = t.capMax = Vector3.zero; t.friction = 0.4f;
                    t.owner = w.owner; t.hasOwner = true;
                    t.Set(w.frame.position, w.frame.rotation);
                    have = new Part { frame = w.frame, tool = t, owner = w.owner };
                    parts.Add(have);
                }
                have.boxes = w.boxes; have.live = true;
                if (have.tool.boxes.Count > 0) have.tool.SetBoxes(w.boxes);
                toolsLeft--; boxesLeft -= w.boxes.Count;
            }
            for (int i = parts.Count - 1; i >= 0; i--) if (!parts[i].live) { if (parts[i].tool != null) sim.RemoveTool(parts[i].tool); parts.RemoveAt(i); }
        }
    }
}
