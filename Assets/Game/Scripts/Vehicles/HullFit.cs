using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace FPSBase.Vehicles
{
    /// <summary>
    /// (Dec 2026, "double check the models and there hit boxes ... it feels like they are not accurate to the visable model")
    /// Solid boxes fitted to what's drawn of a machine's body, made once when the machine is built (the editor's fleet builder).
    /// The body's own steel (the machine itself, an excavator's house, an articulated machine's front frame) is sampled over its
    /// drawn surfaces; the parts that move (arms, buckets, blades, rippers, beds, wheels, rams) are left out, and so is anything
    /// a box already holds. What's left is filled into a grid of small cells and merged into as few boxes as it takes, put on a
    /// "Fit Hull" under the frame. The few big rough boxes over the cab, hood or house (one box a part, standing well off the
    /// model) are switched off where the fit takes their place. The boxes the machine drives on are never touched, nothing new
    /// goes below the body's floor (so nothing new touches the ground on the flat), and an excavator's house never grows past
    /// its old box (the house's dig points still come from that).
    /// </summary>
    public static class HullFit
    {
        /// <summary>(builder) false: the machines are built without it (the old boxes).</summary>
        public static bool Bake = true;
        /// <summary>The name of the fitted boxes' holder (the game leaves them out where it wants the old rough boxes).</summary>
        public const string Name = "Fit Hull";
        /// <summary>(tests) say what was left out and why.</summary>
        public static bool Verbose = false;

        /// <summary>The rough part boxes the fit may stand in for.</summary>
        static readonly HashSet<string> Rough = new() { "HouseCollider", "Cab Collider", "Cab", "Tractor Collider", "Hood Collider", "Tank Collider", "Body Collider" };
        /// <summary>Frames that are the machine's body (each gets its own fit, and its boxes go round with it).</summary>
        static readonly HashSet<string> BodyFrames = new() { "upper", "front", "frontFrame", "rearFrame" };
        /// <summary>Transform fields that only mark a place (not a part that moves).</summary>
        static readonly HashSet<string> Markers = new()
        {
            "seat", "eye", "exitPoint", "exhaust", "mailbox", "deckArea", "bedContents", "face", "target", "source", "ignore",
            "couplerPoint", "groundDrop", "pumpAt", "reelOut", "neckSocket", "deckSocket", "bay", "chuteEnd", "bucketTip",
            "bladeEdge", "bladeEndL", "bladeEndR", "ripperTips", "panel", "a", "b", "fifthWheel", "hitchPoint", "hitch"
        };

        class Frame
        {
            public Transform t;
            public bool house;
            public List<Vector3> pts = new();          // in the frame's own space
            public List<BoxCollider> rough = new();    // rough boxes on this frame that the fit stands in for
            public List<List<Vector3>> hulls = new();  // pieces made solid as drawn (their triangles, in the frame's own space)
            public float floor = float.NegativeInfinity; // (a house: its old boxes' bottom, in its own space)
        }

        public static bool IsFit(Collider c) => c != null && c.name == Name;

        struct Piece { public Transform fr; public Vector3[] wv; public int[] verts, tris; public Vector3 size; public float dent; public string who; }
        /// <summary>(Dec 2026, "they need to perfectly match the model") true: each separate piece of the body's meshes with no dents
        /// deeper than DentTol is made solid from its own corners (exactly as drawn), not boxed. (tests) false: boxes only.</summary>
        public static bool Exact = true;
        /// <summary>How deep a dent a piece may have and still be made solid from its corners (m).</summary>
        public static float DentTol = 0.01f;
        /// <summary>Pieces smaller than this (m, their longest side) are left out (bolt heads, lamps).</summary>
        public static float MinPiece = 0.05f;
        /// <summary>(builder) keeps a piece's mesh as an asset (the prefab needs it saved); null in a test (kept in memory).</summary>
        public static System.Func<Mesh, Mesh> Keep;
        /// <summary>The most parts a bent piece is cut into (a tool's: ToolParts).</summary>
        public static int MaxParts = 32, ToolParts = 16;
        /// <summary>(Dec 2026) At most this many solid pieces on a body (the house, a dozer's or truck's body), on each moving part, and on
        /// a bucket or blade: past that the nearest pieces are joined (HullPieces.Merge), as thousands of moving shapes cost ~100 ms a step.</summary>
        public static int BodyBudget = 24, ToolBudget = 4, BucketBudget = 10;
        /// <summary>A tool's pieces smaller than this (m, their longest side) are left out: its bolts, pins and hoses (every piece of a
        /// tool is a shape the physics moves every frame the arm moves, and every one the ground has to be told to let through).</summary>
        public static float MinTool = 0.12f;
        /// <summary>The name of a tool's drawn steel made solid (see FitTools).</summary>
        public const string ToolName = "Tool Exact";
        /// <summary>The layer a tool's box is moved to once its drawn steel is solid: it hits nothing (it's still there for what reads it).</summary>
        public const int GhostLayer = 27;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void GhostLayers() { for (int i = 0; i < 32; i++) Physics.IgnoreLayerCollision(GhostLayer, i, true); }
        /// <summary>A tool's drawn steel made solid under `t` (the boxes there hit nothing).</summary>
        public static bool ToolsExact(Transform t)
        {
            if (t == null) return false;
            foreach (var c in t.GetComponentsInChildren<MeshCollider>(true)) if (c.name == ToolName) return true;
            return false;
        }

        /// <summary>(tests) true: machines wake with their old boxes (the fit taken off, the rough boxes back, the drive box its full height).</summary>
        public static bool Off = false;
        /// <summary>(tests) the fit taken off a machine as it wakes.</summary>
        public static void Undo(GameObject go)
        {
            TrackSuspension.TrimOn = false;
            foreach (var c in go.GetComponentsInChildren<Collider>(true))
            {
                if (c == null) continue;
                if (IsFit(c) || c.name == ToolName) { if (c.gameObject != null) Object.DestroyImmediate(c.gameObject); continue; }
                if (!c.enabled && c is BoxCollider && Rough.Contains(c.name)) c.enabled = true;
                if (c is BoxCollider && c.gameObject.layer == GhostLayer && c.name.StartsWith("Tool")) c.gameObject.layer = go.layer;
            }
        }

        /// <summary>Fits the boxes. Returns what it did (one line).</summary>
        public static string Fit(GameObject go)
        {
            if (go == null) return "";
            var root = go.transform;
            if (go.GetComponent<Trailer>() != null) return $"{go.name}: a trailer, left as it is";
            // (fitted again: the last fit off, its rough boxes back)
            foreach (var old in root.GetComponentsInChildren<Transform>(true))
                if (old != null && (old.name == Name || old.name == ToolName)) Object.DestroyImmediate(old.gameObject);
            foreach (var c in root.GetComponentsInChildren<BoxCollider>(true))
            {
                if (!c.enabled && Rough.Contains(c.name)) c.enabled = true;
                if (c.gameObject.layer == GhostLayer && c.name.StartsWith("Tool")) c.gameObject.layer = go.layer;
            }

            // ---- the parts that move (and the body frames)
            var bound = new Dictionary<Transform, bool>(); // transform -> is a body frame
            foreach (var mb in root.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (mb == null) continue;
                var tn = mb.GetType().Name;
                if (mb.transform != root && (tn.Contains("Cylinder") || tn.Contains("Ram"))) bound[mb.transform] = false;
                for (var ty = mb.GetType(); ty != null && ty != typeof(MonoBehaviour); ty = ty.BaseType)
                    foreach (var f in ty.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    {
                        if (Markers.Contains(f.Name)) continue;
                        bool body = BodyFrames.Contains(f.Name);
                        if (f.FieldType == typeof(Transform))
                        {
                            var t = f.GetValue(mb) as Transform;
                            if (t != null && t != root && t.IsChildOf(root)) bound[t] = body || (bound.TryGetValue(t, out var was) && was);
                        }
                        else if (f.FieldType == typeof(Transform[]))
                        {
                            if (f.GetValue(mb) is Transform[] arr) foreach (var t in arr) if (t != null && t != root && t.IsChildOf(root) && !bound.ContainsKey(t)) bound[t] = false;
                        }
                        else if (f.FieldType == typeof(List<Transform>))
                        {
                            if (f.GetValue(mb) is List<Transform> li) foreach (var t in li) if (t != null && t != root && t.IsChildOf(root) && !bound.ContainsKey(t)) bound[t] = false;
                        }
                    }
            }
            foreach (var wc in root.GetComponentsInChildren<WheelCollider>(true)) if (wc.transform != root && !bound.ContainsKey(wc.transform)) bound[wc.transform] = false;
            // (a body of its own riding along: the semi's lowboy goes its own way once it wakes)
            foreach (var ob in root.GetComponentsInChildren<Rigidbody>(true)) if (ob.transform != root) bound[ob.transform] = false;
            foreach (var ov in root.GetComponentsInChildren<Trailer>(true)) if (ov.transform != root) bound[ov.transform] = false;

            var frames = new Dictionary<Transform, Frame> { [root] = new Frame { t = root } };
            foreach (var kv in bound) if (kv.Value) frames[kv.Key] = new Frame { t = kv.Key };
            // a transform's frame: the nearest body frame up from it, or null if a moving part comes first
            Transform FrameOf(Transform t)
            {
                for (var x = t; x != null; x = x.parent)
                {
                    if (frames.ContainsKey(x)) return x;
                    if (bound.ContainsKey(x)) return null;
                }
                return null;
            }

            // ---- the solid already there (kept) and the rough boxes (to stand in for)
            var kept = new List<Collider>(); var rough = new List<BoxCollider>(); var notes = new List<string>(); BoxCollider trimBox = null;
            foreach (var c in root.GetComponentsInChildren<Collider>(true))
            {
                if (c == null || c.isTrigger || !c.enabled || c is WheelCollider) continue;
                if (c is BoxCollider bx && c.transform != root && Rough.Contains(c.name) && c.GetComponent<Renderer>() == null) { rough.Add(bx); continue; }
                // (a tool's box: its steel is made solid as drawn, the box hits nothing)
                if (Exact && c.name.StartsWith("Tool")) continue;
                kept.Add(c);
            }

            // ---- the floor: nothing new below it (in the machine's own space; the house's is its old box's bottom)
            float floor = float.NegativeInfinity;
            // (its own wheels: not a trailer's riding along, the semi's lowboy)
            var wheels = new List<WheelCollider>();
            foreach (var w in root.GetComponentsInChildren<WheelCollider>(true))
                if (w.GetComponentInParent<Trailer>(true) == null && w.GetComponentInParent<Rigidbody>(true) == go.GetComponent<Rigidbody>()) wheels.Add(w);
            if (wheels.Count > 0)
            {
                floor = float.PositiveInfinity;
                foreach (var w in wheels) floor = Mathf.Min(floor, root.InverseTransformPoint(w.transform.TransformPoint(w.center)).y);
            }
            else
            {
                var gb = root.GetComponent<BoxCollider>();
                if (gb != null) floor = gb.center.y - gb.size.y * 0.5f + 0.6f * gb.size.y;
                // a machine that drives on its box (dozers, track loaders, graders, semis): the box stands as high as the whole machine,
                // hood, cab roof and all, over its whole length. Its top block is cut down to a thin slab over the low ones it drives on
                // (where its feet are worked out from is left as it was), and what stands above that is fitted
                if (gb != null && go.GetComponent<MiniExcavator>() == null && FindTracks(go) is TrackSuspension ts)
                {
                    float top = gb.center.y + gb.size.y * 0.5f, m2 = ts.MainBottom(gb.center, gb.size);
                    float cut = m2 + Mathf.Max(0.1f, 0.1f * (top - m2));
                    if (cut < top - 0.3f) { ts.trimTop = cut; trimBox = gb; floor = cut; notes.Add($"drive box cut from {top:0.00} to {cut:0.00} m"); }
                }
            }

            // ---- what's drawn, by frame
            var rnd = new System.Random(1234);
            var leftOut = new Dictionary<string, int>(); int nCovered = 0, nLow = 0;
            var all = new List<(Vector3 w, Transform fr, int pc)>();
            var pieces = new List<Piece>();
            float area = 0f;
            foreach (var mr in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!mr.enabled || !On(mr.transform, root)) continue;
                var mf = mr.GetComponent<MeshFilter>(); var mesh = mf != null ? mf.sharedMesh : null;
                if (mesh == null || !mesh.isReadable) continue;
                var fr = FrameOf(mr.transform);
                if (Verbose && fr == null) { string bn = "?"; for (var x = mr.transform; x != null; x = x.parent) if (bound.ContainsKey(x)) { bn = x.name; break; } leftOut.TryGetValue(bn, out var lc); leftOut[bn] = lc + mesh.triangles.Length / 3; }
                var v = mesh.vertices; var m4 = mr.transform.localToWorldMatrix;
                var wv = new Vector3[v.Length]; for (int k = 0; k < v.Length; k++) wv[k] = m4.MultiplyPoint3x4(v[k]);
                // (each separate piece of the mesh on its own: one with no dents is made solid from its own corners)
                foreach (var (iv, it) in (fr != null && Exact) ? HullPieces.Islands(mesh) : new List<(int[], int[])> { (null, mesh.triangles) })
                {
                    int pc = -1;
                    if (iv != null)
                    {
                        pc = pieces.Count;
                        var b0 = new Bounds(wv[iv[0]], Vector3.zero); foreach (int k in iv) b0.Encapsulate(wv[k]);
                        pieces.Add(new Piece { fr = fr, wv = wv, verts = iv, tris = it, size = b0.size, dent = HullPieces.Dent(wv, iv, it), who = mr.name });
                    }
                    for (int i = 0; i + 2 < it.Length; i += 3)
                    {
                        Vector3 a = wv[it[i]], b = wv[it[i + 1]], c = wv[it[i + 2]];
                        float ar = Vector3.Cross(b - a, c - a).magnitude * 0.5f; area += ar;
                        int n = Mathf.Clamp(Mathf.CeilToInt(ar / 0.0025f), 1, 600);
                        for (int s = 0; s < n; s++)
                        {
                            float r1 = (float)rnd.NextDouble(), r2 = (float)rnd.NextDouble(); if (r1 + r2 > 1f) { r1 = 1f - r1; r2 = 1f - r2; }
                            all.Add((a + (b - a) * r1 + (c - a) * r2, fr, pc));
                        }
                    }
                }
            }
            if (all.Count == 0) return $"{go.name}: nothing drawn to fit (meshes unreadable?)";

            // a rough box goes to the body frame most of what's drawn inside it belongs to, and is only stood in for if that's
            // most of it (else a part that moves fills it, and the fit would leave a hole there)
            foreach (var bx in rough)
            {
                int inside = 0; var by = new Dictionary<Transform, int>();
                foreach (var (w, f, _) in all) if (Inside(bx, w, 0.02f)) { inside++; if (f != null) { by.TryGetValue(f, out var k0); by[f] = k0 + 1; } }
                Transform most = null; int mostN = 0;
                foreach (var kv in by) if (kv.Value > mostN) { most = kv.Key; mostN = kv.Value; }
                float share = inside > 0 ? mostN / (float)inside : 0f;
                if (most == null || inside < 40 || share < 0.6f) { notes.Add($"kept {bx.name} ({share * 100f:0}% one frame's)"); kept.Add(bx); continue; }
                frames[most].rough.Add(bx);
                if (bx.name == "HouseCollider") frames[most].house = true;
            }

            // ---- the pieces made solid as drawn (a bent one cut into parts that aren't)
            // (a house's floor: its old boxes' bottom, where it swings over the ground)
            foreach (var fr in frames.Values)
            {
                if (!fr.house) continue;
                fr.floor = float.PositiveInfinity;
                foreach (var bx in fr.rough)
                {
                    Vector3 e = bx.size * 0.5f;
                    for (int k = 0; k < 8; k++)
                    {
                        Vector3 cl = bx.center + new Vector3((k & 1) == 0 ? -e.x : e.x, (k & 2) == 0 ? -e.y : e.y, (k & 4) == 0 ? -e.z : e.z);
                        fr.floor = Mathf.Min(fr.floor, fr.t.InverseTransformPoint(bx.transform.TransformPoint(cl)).y);
                    }
                }
            }
            var use = new int[pieces.Count]; // 0 = its points go to the boxes, 1 = made solid, 2 = left out (held already, tiny, or below the floor)
            int nHull = 0, nCut = 0, nParts = 0, nTiny = 0, nHeld = 0;
            var why = new List<string>();
            void Why(Piece q, string r) { if (Verbose && Mathf.Max(q.size.x, q.size.y, q.size.z) >= 0.3f) why.Add($"{q.who} {q.size.x:0.00}x{q.size.y:0.00}x{q.size.z:0.00}: {r}"); }
            for (int p = 0; p < pieces.Count; p++)
            {
                var pc = pieces[p]; var fr = frames[pc.fr];
                if (!fr.house && fr.t != root && HasHouse(fr.t)) { use[p] = 2; continue; }
                if (Mathf.Max(pc.size.x, pc.size.y, pc.size.z) < MinPiece) { use[p] = 2; nTiny++; continue; }
                // all of it held already (the drive box)
                bool allHeld = true; string heldBy = "";
                foreach (int k in pc.verts)
                {
                    Vector3 w = pc.wv[k]; bool h = false;
                    foreach (var c in kept) { if (c == trimBox ? InsideCut(trimBox, floor, w, 0.005f) : InsideAny(c, w, 0.005f)) { h = true; heldBy = c.name; break; } }
                    if (!h) { allHeld = false; break; }
                }
                if (allHeld) { use[p] = 2; nHeld++; Why(pc, "held by " + heldBy); continue; }
                // its triangles, cut at the floor
                var tw = new List<Vector3>(pc.tris.Length);
                foreach (int k in pc.tris) tw.Add(pc.wv[k]);
                var ft = fr.house ? fr.t : root; float fy = fr.house ? fr.floor : floor;
                if (!float.IsInfinity(fy)) { Vector3 up = ft.up; tw = HullPieces.Below(tw, -up, -Vector3.Dot(ft.TransformPoint(new Vector3(0f, fy, 0f)), up)); }
                if (tw.Count < 3) { use[p] = 2; Why(pc, "below the floor"); continue; }
                int got = Solid(tw, fr.t, fr.hulls);
                if (got == 0) { use[p] = 2; Why(pc, "nothing to it"); continue; }
                if (got > 1) { nCut++; nParts += got; }
                use[p] = 1; nHull++; Why(pc, got > 1 ? $"cut in {got}" : "solid");
            }
            if (Exact) notes.Add($"{nHull} pieces made solid as drawn ({nCut} cut into {nParts} parts where they bend), {nTiny} tiny and {nHeld} already held left out");
            if (Verbose && why.Count > 0) notes.Add("{" + string.Join(" | ", why) + "}");

            foreach (var (w, frt, pcI) in all)
            {
                if (frt == null) continue;
                if (pcI >= 0 && use[pcI] != 0) continue;
                var fr = frames[frt];
                // (a house whose old box stays: nothing new on it, its dig points come from that box)
                if (!fr.house && fr.t != root && HasHouse(fr.t)) continue;
                bool covered = false;
                foreach (var c in kept)
                {
                    if (c == trimBox) { if (InsideCut(trimBox, floor, w, 0.04f)) { covered = true; break; } continue; }
                    if (InsideAny(c, w, 0.04f)) { covered = true; break; }
                }
                if (covered) { nCovered++; continue; }
                if (fr.house)
                {
                    // the house: only inside its old box(es), and never below them
                    bool inOld = false; foreach (var bx in fr.rough) if (Inside(bx, w, 0.03f)) { inOld = true; break; }
                    if (!inOld) continue;
                }
                else if (root.InverseTransformPoint(w).y < floor) { nLow++; continue; }
                fr.pts.Add(fr.t.InverseTransformPoint(w));
            }

            // ---- fit each frame
            int total = 0;
            foreach (var fr in frames.Values)
            {
                var boxes = fr.pts.Count >= 30 ? FitBoxes(fr.pts) : new List<Bounds>();
                if (boxes.Count == 0 && fr.hulls.Count == 0) continue;
                int drawn = fr.hulls.Count;
                HullPieces.Merge(fr.hulls, BodyBudget, fr.t.lossyScale);
                if (fr.hulls.Count < drawn) notes.Add($"{(fr.t == root ? "body" : fr.t.name)} {drawn} pieces joined into {fr.hulls.Count}");
                var holder = new GameObject(Name);
                holder.layer = fr.t.gameObject.layer;
                holder.transform.SetParent(fr.t, false);
                PhysicsMaterial pm = fr.rough.Count > 0 ? fr.rough[0].sharedMaterial : root.GetComponent<Collider>() != null ? root.GetComponent<Collider>().sharedMaterial : null;
                foreach (var b in boxes)
                {
                    var bc = holder.AddComponent<BoxCollider>();
                    bc.center = b.center; bc.size = b.size; bc.sharedMaterial = pm;
                }
                int hn = 0;
                foreach (var h in fr.hulls)
                {
                    var m = HullPieces.ToMesh(h, $"{go.name} {fr.t.name} piece {hn++}");
                    if (m == null) continue;
                    if (Keep != null) m = Keep(m);
                    var mc = holder.AddComponent<MeshCollider>();
                    mc.convex = true; mc.cookingOptions = MeshColliderCookingOptions.CookForFasterSimulation | MeshColliderCookingOptions.WeldColocatedVertices | MeshColliderCookingOptions.UseFastMidphase;
                    mc.sharedMesh = m; mc.sharedMaterial = pm;
                }
                foreach (var bx in fr.rough) { bx.enabled = false; notes.Add($"off {bx.name}"); }
                total += boxes.Count + fr.hulls.Count;
                notes.Add($"{(fr.t == root ? "body" : fr.t.name)} {fr.hulls.Count} solid pieces + {boxes.Count} boxes from {fr.pts.Count} points");
            }
            if (Exact) { var tn = FitTools(go, bound); if (tn.Length > 0) notes.Add(tn); }
            if (Verbose)
            {
                var lo = new List<KeyValuePair<string, int>>(leftOut); lo.Sort((p, q) => q.Value.CompareTo(p.Value));
                var ls = new List<string>(); for (int i = 0; i < lo.Count && i < 8; i++) ls.Add($"{lo[i].Key} {lo[i].Value} tris");
                notes.Add($"[{all.Count} points; {nCovered} already held; {nLow} below the floor (y {floor:0.00}); moving parts left out: {string.Join("; ", ls)}]");
            }
            return $"{go.name}: {total} fitted boxes; {string.Join(", ", notes)}";
        }

        /// <summary>A piece's triangles (in the world) made solid as drawn, in `t`'s own space: one hull, or (bent or dented) cut into parts
        /// whose hulls stand no more than DentTol off what's drawn. Adds each part's triangles to `into`; returns how many.</summary>
        static int Solid(List<Vector3> tw, Transform t, List<List<Vector3>> into, int maxParts = -1)
        {
            // (cut in metres, along the part's own sides)
            var q = Quaternion.Inverse(t.rotation); Vector3 o = t.position, ls = t.lossyScale;
            Vector3 inv = new Vector3(1f / Mathf.Max(1e-6f, Mathf.Abs(ls.x)) * Mathf.Sign(ls.x), 1f / Mathf.Max(1e-6f, Mathf.Abs(ls.y)) * Mathf.Sign(ls.y), 1f / Mathf.Max(1e-6f, Mathf.Abs(ls.z)) * Mathf.Sign(ls.z));
            var ml = new List<Vector3>(tw.Count); foreach (var w in tw) ml.Add(q * (w - o));
            var parts = HullPieces.Concave(ml, 400) > DentTol ? HullPieces.Split(ml, DentTol, maxParts > 0 ? maxParts : MaxParts, 0.02f) : new List<List<Vector3>> { ml };
            int n = 0;
            foreach (var part in parts)
            {
                if (part.Count < 3) continue;
                var b = HullPieces.BoundsOf(part);
                if (Mathf.Max(b.size.x, b.size.y, b.size.z) < 0.004f) continue;
                var loc = new List<Vector3>(part.Count); foreach (var m in part) loc.Add(Vector3.Scale(m, inv));
                into.Add(loc); n++;
            }
            return n;
        }

        /// <summary>A holder of solid pieces under `t`, each made from triangles in its own space.</summary>
        static int Holder(string name, Transform t, List<List<Vector3>> hulls, PhysicsMaterial pm, string what)
        {
            if (hulls.Count == 0) return 0;
            var holder = new GameObject(name);
            holder.layer = t.gameObject.layer;
            holder.transform.SetParent(t, false);
            int hn = 0;
            foreach (var h in hulls)
            {
                var m = HullPieces.ToMesh(h, $"{what} {t.name} piece {hn}");
                if (m == null) continue;
                if (Keep != null) m = Keep(m);
                var mc = holder.AddComponent<MeshCollider>();
                mc.convex = true; mc.cookingOptions = MeshColliderCookingOptions.CookForFasterSimulation | MeshColliderCookingOptions.WeldColocatedVertices | MeshColliderCookingOptions.UseFastMidphase;
                mc.sharedMesh = m; mc.sharedMaterial = pm;
                hn++;
            }
            return hn;
        }

        /// <summary>
        /// (Dec 2026, "buckets they need to perfectly match the model") The working tools' steel made solid as drawn: an excavator's boom,
        /// stick, thumb and buckets (the clean-up bucket's too, stowed or not: its pieces go where it goes), a dozer's blade, a loader's
        /// arms and bucket. Each moving part with a "Tool" box gets its drawn pieces (bent ones cut into parts) under a "Tool Exact" on it.
        /// The "Tool" boxes stay where they are, the same size (the digging, the dirt, the rocks and the cutting edge all go by them), but
        /// hit nothing any more (GhostLayer): what the tools hit with is the drawn steel. An excavator's hitch is left as it was (nothing
        /// solid to it with no bucket on, so it can be lined up over a bucket's pins).
        /// </summary>
        static string FitTools(GameObject go, Dictionary<Transform, bool> bound)
        {
            var root = go.transform;
            Transform PartOf(Transform t) { for (var x = t; x != null && x != root; x = x.parent) if (bound.ContainsKey(x)) return x; return null; }
            var parts = new Dictionary<Transform, List<BoxCollider>>();
            foreach (var c in root.GetComponentsInChildren<BoxCollider>(true))
            {
                if (c == null || c.isTrigger || !c.name.StartsWith("Tool") || c.name.StartsWith("Tool Bucket Shell")) continue;
                var p = PartOf(c.transform.parent); if (p == null) continue;
                if (!parts.TryGetValue(p, out var l)) parts[p] = l = new List<BoxCollider>();
                l.Add(c);
            }
            if (parts.Count == 0) return "";
            var ex = go.GetComponent<MiniExcavator>();
            Transform ToolOf(Transform t) { for (var x = t; x != null && x != root; x = x.parent) if (parts.ContainsKey(x)) return x; return null; }
            Transform cleanTool = ex != null && ex.digBucketMesh != null && ex.cleanBucketMesh != null ? ToolOf(ex.digBucketMesh) : null;
            var byAnchor = new Dictionary<Transform, List<List<Vector3>>>(); var anchorTool = new Dictionary<Transform, Transform>();
            int nPieces = 0;
            foreach (var mr in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!mr.enabled) continue;
                var tr = mr.transform;
                bool clean = ex != null && ex.cleanBucketMesh != null && tr.IsChildOf(ex.cleanBucketMesh);
                if (!clean && !On(tr, root)) continue;
                var tool = clean ? cleanTool : ToolOf(tr);
                if (tool == null) continue;
                string nm = tr.name.ToLowerInvariant();
                if (nm.Contains("load") || nm.Contains("dirt")) continue;
                // (the excavator's hitch: only its buckets)
                if (ex != null && tool == ex.bucketPivot && !clean && !(ex.digBucketMesh != null && tr.IsChildOf(ex.digBucketMesh))) continue;
                // (a part with solid of its own already)
                bool own = false;
                var upTo = clean ? ex.cleanBucketMesh : tool;
                for (var x = tr; x != null && x != upTo && x != root; x = x.parent)
                    foreach (var oc in x.GetComponents<Collider>()) if (oc != null && !oc.isTrigger && oc.enabled && !(oc is WheelCollider) && !oc.name.StartsWith("Tool") && !IsFit(oc)) own = true;
                if (own) continue;
                var mf = mr.GetComponent<MeshFilter>(); var mesh = mf != null ? mf.sharedMesh : null;
                if (mesh == null || !mesh.isReadable) continue;
                var anchor = clean ? ex.cleanBucketMesh : PartOf(tr) ?? tool;
                if (!byAnchor.TryGetValue(anchor, out var hl)) { byAnchor[anchor] = hl = new List<List<Vector3>>(); anchorTool[anchor] = tool; }
                var v = mesh.vertices; var m4 = tr.localToWorldMatrix;
                var wv = new Vector3[v.Length]; for (int k = 0; k < v.Length; k++) wv[k] = m4.MultiplyPoint3x4(v[k]);
                foreach (var (iv, it) in HullPieces.Islands(mesh))
                {
                    var b0 = new Bounds(wv[iv[0]], Vector3.zero); foreach (int k in iv) b0.Encapsulate(wv[k]);
                    if (Mathf.Max(b0.size.x, b0.size.y, b0.size.z) < MinTool) continue;
                    var tw = new List<Vector3>(it.Length); foreach (int k in it) tw.Add(wv[k]);
                    if (Solid(tw, anchor, hl, ToolParts) > 0) nPieces++;
                }
            }
            var done = new HashSet<Transform>(); int nHulls = 0; var names = new List<string>();
            foreach (var kv in byAnchor)
            {
                var boxes = parts[anchorTool[kv.Key]];
                string an = kv.Key.name.ToLowerInvariant();
                bool big = an.Contains("bucket") || an.Contains("blade") || (ex != null && (kv.Key == ex.cleanBucketMesh || kv.Key == ex.digBucketMesh));
                HullPieces.Merge(kv.Value, big ? BucketBudget : ToolBudget, kv.Key.lossyScale);
                int got = Holder(ToolName, kv.Key, kv.Value, boxes[0].sharedMaterial, go.name);
                nHulls += got;
                if (got > 0 && done.Add(anchorTool[kv.Key])) names.Add(anchorTool[kv.Key].name);
            }
            foreach (var t in done) foreach (var bx in parts[t]) bx.gameObject.layer = GhostLayer;
            return nHulls > 0 ? $"tools ({string.Join(", ", names)}): {nPieces} pieces in {nHulls} solid parts, their boxes hit nothing" : "";
        }

        /// <summary>Switched on within the machine (the machine itself may be held switched off while it's fitted).</summary>
        static bool On(Transform t, Transform root)
        {
            for (var x = t; x != null && x != root; x = x.parent) if (!x.gameObject.activeSelf) return false;
            return true;
        }

        static TrackSuspension FindTracks(GameObject go)
        {
            foreach (var mb in go.GetComponents<MonoBehaviour>())
                for (var ty = mb.GetType(); ty != null && ty != typeof(MonoBehaviour); ty = ty.BaseType)
                    foreach (var f in ty.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                        if (f.FieldType == typeof(TrackSuspension) && f.GetValue(mb) is TrackSuspension ts) return ts;
            return null;
        }

        /// <summary>Inside the drive box as it will be once its top is cut (the box's own space has no turn or scale on the root).</summary>
        static bool InsideCut(BoxCollider b, float cutTop, Vector3 w, float grow)
        {
            Vector3 l = b.transform.InverseTransformPoint(w), c = b.center, h = b.size * 0.5f;
            return Mathf.Abs(l.x - c.x) <= h.x + grow && Mathf.Abs(l.z - c.z) <= h.z + grow && l.y >= c.y - h.y - grow && l.y <= cutTop + grow;
        }

        static bool HasHouse(Transform t)
        {
            foreach (var c in t.GetComponentsInChildren<BoxCollider>(true)) if (c.name == "HouseCollider") return true;
            return false;
        }

        static bool Inside(BoxCollider b, Vector3 w, float grow)
        {
            Vector3 l = b.transform.InverseTransformPoint(w) - b.center, ls = b.transform.lossyScale;
            Vector3 h = b.size * 0.5f;
            return Mathf.Abs(l.x) * Mathf.Abs(ls.x) <= h.x * Mathf.Abs(ls.x) + grow
                && Mathf.Abs(l.y) * Mathf.Abs(ls.y) <= h.y * Mathf.Abs(ls.y) + grow
                && Mathf.Abs(l.z) * Mathf.Abs(ls.z) <= h.z * Mathf.Abs(ls.z) + grow;
        }

        static bool InsideAny(Collider c, Vector3 w, float grow)
        {
            if (c is BoxCollider b) return Inside(b, w, grow);
            Vector3 l = c.transform.InverseTransformPoint(w);
            Bounds lb;
            if (c is SphereCollider s) lb = new Bounds(s.center, Vector3.one * s.radius * 2f);
            else if (c is CapsuleCollider cc) { var sz = Vector3.one * cc.radius * 2f; sz[cc.direction] = Mathf.Max(cc.height, cc.radius * 2f); lb = new Bounds(cc.center, sz); }
            else if (c is MeshCollider mc && mc.sharedMesh != null) lb = mc.sharedMesh.bounds;
            else return false;
            lb.Expand(grow * 2f);
            return lb.Contains(l);
        }

        /// <summary>Boxes over the points: a grid of cells, small gaps closed, merged greedily, each box pulled in to its points.</summary>
        static List<Bounds> FitBoxes(List<Vector3> pts)
        {
            Bounds pb = new Bounds(pts[0], Vector3.zero);
            foreach (var p in pts) pb.Encapsulate(p);
            float cell = Mathf.Clamp(Mathf.Max(pb.size.x, pb.size.y, pb.size.z) / 48f, 0.07f, 0.16f);
            List<Bounds> best = null;
            for (int tries = 0; tries < 5; tries++, cell *= 1.3f)
            {
                var res = FitAt(pts, pb, cell);
                best = res;
                if (res.Count <= 40) break;
            }
            return best;
        }

        static List<Bounds> FitAt(List<Vector3> pts, Bounds pb, float cell)
        {
            Vector3 o = pb.min - Vector3.one * cell * 0.5f;
            int nx = Mathf.CeilToInt(pb.size.x / cell) + 2, ny = Mathf.CeilToInt(pb.size.y / cell) + 2, nz = Mathf.CeilToInt(pb.size.z / cell) + 2;
            var cnt = new int[nx, ny, nz];
            Vector3Int C(Vector3 p) => new Vector3Int(Mathf.Clamp((int)((p.x - o.x) / cell), 0, nx - 1), Mathf.Clamp((int)((p.y - o.y) / cell), 0, ny - 1), Mathf.Clamp((int)((p.z - o.z) / cell), 0, nz - 1));
            foreach (var p in pts) { var k = C(p); cnt[k.x, k.y, k.z]++; }
            var occ = new bool[nx, ny, nz];
            for (int x = 0; x < nx; x++) for (int y = 0; y < ny; y++) for (int z = 0; z < nz; z++) occ[x, y, z] = cnt[x, y, z] > 0;
            // close gaps of up to ~0.3 m along each axis (a panel's two faces, a grille, a seam), not the cab's or a bed's insides
            int g = Mathf.Max(1, Mathf.RoundToInt(0.3f / cell));
            for (int axis = 0; axis < 3; axis++)
            {
                int n0 = axis == 0 ? nx : axis == 1 ? ny : nz;
                int a1n = axis == 0 ? ny : nx, a2n = axis == 2 ? ny : nz;
                for (int i = 0; i < a1n; i++)
                    for (int j = 0; j < a2n; j++)
                    {
                        int last = -1;
                        for (int s = 0; s < n0; s++)
                        {
                            ref bool cl = ref Cell(occ, axis, s, i, j);
                            if (!cl) continue;
                            if (last >= 0 && s - last - 1 <= g && s - last > 1) for (int u = last + 1; u < s; u++) Cell(occ, axis, u, i, j) = true;
                            last = s;
                        }
                    }
            }
            // greedy merge: along x, then y, then z
            var used = new bool[nx, ny, nz];
            var cellBoxes = new List<(Vector3Int a, Vector3Int b)>();
            for (int z = 0; z < nz; z++)
                for (int y = 0; y < ny; y++)
                    for (int x = 0; x < nx; x++)
                    {
                        if (!occ[x, y, z] || used[x, y, z]) continue;
                        int x1 = x; while (x1 + 1 < nx && occ[x1 + 1, y, z] && !used[x1 + 1, y, z]) x1++;
                        int y1 = y;
                        while (y1 + 1 < ny) { bool ok = true; for (int u = x; u <= x1 && ok; u++) ok = occ[u, y1 + 1, z] && !used[u, y1 + 1, z]; if (!ok) break; y1++; }
                        int z1 = z;
                        while (z1 + 1 < nz) { bool ok = true; for (int u = x; u <= x1 && ok; u++) for (int w = y; w <= y1 && ok; w++) ok = occ[u, w, z1 + 1] && !used[u, w, z1 + 1]; if (!ok) break; z1++; }
                        for (int u = x; u <= x1; u++) for (int w = y; w <= y1; w++) for (int q = z; q <= z1; q++) used[u, w, q] = true;
                        cellBoxes.Add((new Vector3Int(x, y, z), new Vector3Int(x1, y1, z1)));
                    }
            // each box pulled in to the points in it (a cell stands up to a whole cell proud of the surface)
            var tight = new Bounds?[cellBoxes.Count];
            var owner = new int[nx, ny, nz];
            for (int i = 0; i < cellBoxes.Count; i++)
            {
                var (a, b) = cellBoxes[i];
                for (int u = a.x; u <= b.x; u++) for (int w = a.y; w <= b.y; w++) for (int q = a.z; q <= b.z; q++) owner[u, w, q] = i + 1;
            }
            foreach (var p in pts)
            {
                var k = C(p); int i = owner[k.x, k.y, k.z] - 1; if (i < 0) continue;
                if (tight[i] == null) tight[i] = new Bounds(p, Vector3.zero); else { var t = tight[i].Value; t.Encapsulate(p); tight[i] = t; }
            }
            var res = new List<Bounds>();
            for (int i = 0; i < cellBoxes.Count; i++)
            {
                var (a, b) = cellBoxes[i];
                // the cells' own extent (closed gaps have no points of their own: keep them whole there)
                var cb = new Bounds(); cb.SetMinMax(o + (Vector3)a * cell, o + (Vector3)(b + Vector3Int.one) * cell);
                Bounds bb = cb;
                if (tight[i] != null)
                {
                    var t = tight[i].Value; Vector3 mn = cb.min, mx = cb.max;
                    // pull a face in only where the box's points stop short of it (an outside face; a face against a closed gap keeps)
                    for (int ax = 0; ax < 3; ax++)
                    {
                        if (t.min[ax] > mn[ax] + 0.01f && Edge(occ, a, b, ax, -1)) mn[ax] = t.min[ax] - 0.01f;
                        if (t.max[ax] < mx[ax] - 0.01f && Edge(occ, a, b, ax, 1)) mx[ax] = t.max[ax] + 0.01f;
                    }
                    bb.SetMinMax(mn, mx);
                }
                // the little bits (a mirror, a beacon, a bolt head): not worth a box
                Vector3 s = bb.size;
                if (Mathf.Max(s.x, s.y, s.z) < 0.18f || (s.x * s.y * s.z < 0.004f && Mathf.Min(s.x, s.y, s.z) < 0.06f)) continue;
                for (int ax = 0; ax < 3; ax++) if (s[ax] < 0.04f) { var e = bb.extents; e[ax] = 0.02f; bb.extents = e; }
                res.Add(bb);
            }
            return res;
        }

        /// <summary>True if nothing solid stands next to the box's face on this side (an outside face).</summary>
        static bool Edge(bool[,,] occ, Vector3Int a, Vector3Int b, int ax, int side)
        {
            int nx = occ.GetLength(0), ny = occ.GetLength(1), nz = occ.GetLength(2);
            int at = side < 0 ? a[ax] - 1 : b[ax] + 1;
            int n = ax == 0 ? nx : ax == 1 ? ny : nz;
            if (at < 0 || at >= n) return true;
            int filled = 0, all = 0;
            for (int u = a.x; u <= b.x; u++) for (int w = a.y; w <= b.y; w++) for (int q = a.z; q <= b.z; q++)
            {
                var k = new Vector3Int(u, w, q); if (k[ax] != (side < 0 ? a[ax] : b[ax])) continue;
                k[ax] = at; all++; if (occ[k.x, k.y, k.z]) filled++;
            }
            return filled * 2 < all;
        }

        static ref bool Cell(bool[,,] occ, int axis, int s, int i, int j)
        {
            if (axis == 0) return ref occ[s, i, j];
            if (axis == 1) return ref occ[i, s, j];
            return ref occ[i, j, s];
        }
    }
}
