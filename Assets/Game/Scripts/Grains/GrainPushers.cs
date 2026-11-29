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
                p.tool.Set(p.frame.position, p.frame.rotation);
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
                Transform skipUnder = ex != null && ex.GrainMode ? ex.bucketPivot : null;
                var groups = new Dictionary<Transform, List<GrainTool.Box>>();
                foreach (var col in v.GetComponentsInChildren<BoxCollider>())
                {
                    if (col.isTrigger || !col.enabled || !col.name.StartsWith("Tool")) continue;
                    if (skipUnder != null && col.transform.IsChildOf(skipUnder)) continue;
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
                foreach (var kv in groups) want.Add(((vp - c).sqrMagnitude, kv.Key, kv.Value, v));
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
