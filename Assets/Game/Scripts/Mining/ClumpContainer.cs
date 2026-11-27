using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace FPSBase.Mining
{
    /// <summary>
    /// The dirt inside a bucket or a truck bed, as live clumps (the same clods that fall when you dump).
    /// The load itself (MaterialLoad) stays the authority for volume, gold and make-up; this keeps a matching
    /// number of clumps in the container and simulates them in the container's own frame: they pile up, shake
    /// when the machine drives over bumps, slide to the lip when the bucket curls or the bed tips, and the ones
    /// nearest the lip are the ones that leave when dirt pours out.
    /// The top is open: a load can heap above the rim, and clumps that slosh or splash over the rim fall out as real
    /// dirt (taken out of the load through `takeOut`), so a hard stop, a sharp turn or a big load dumped in on top
    /// spills some over the sides.
    /// </summary>
    public class ClumpContainer : MonoBehaviour
    {
        struct Clump
        {
            public Vector3 p, v;      // box-local, metres
            public Quaternion rot;
            public float r;
            public byte cat;
        }

        Transform frame;
        Vector3 center, half;         // in frame-local units, scaled to metres
        float capacity;
        int maxN;
        float baseR;
        readonly List<Clump> clumps = new();
        Vector3 lastPos, lastVel;
        bool hasLast;
        float quiet;
        Renderer[] hidden;
        static readonly List<ClumpContainer> all = new();
        public static IReadOnlyList<ClumpContainer> All => all;

        public int Count => clumps.Count;
        public float ClumpRadius => baseR;
        /// <summary>Takes `volume` m3 out of the real load (for clumps that spill over the rim). Null = clumps can't leave.</summary>
        public System.Func<float, MaterialLoad> takeOut;
        [Tooltip("How strongly the container's own movement throws the clumps around (1 = physical).")]
        public float sloshGain = 1f;
        [Tooltip("Shaking gentler than this (m/s2) doesn't move the load at all: heavy wet dirt holds together and grips the steel.")]
        public float yieldAccel = 2.5f;
        [Tooltip("Seconds: the load feels the container's movement smoothed over this long (chassis chatter doesn't toss it).")]
        public float shakeSmoothing = 0.12f;
        Vector3 accSmooth;
        /// <summary>
        /// Which way the container opens, in its own frame (unit vector). Up for a truck bed; a bucket finds its own
        /// mouth from its mesh (AutoMouth). The box faces on that side are open: clumps leave through them whenever
        /// gravity (and shaking) carries them out, so a bucket tipped part way pours out part of its load.
        /// </summary>
        public Vector3 mouth = Vector3.up;
        /// <summary>True while the load is packed in and can't fall out (a bucket cutting into the ground).</summary>
        public System.Func<bool> packed;
        bool isPacked;
        readonly bool[] openLo = new bool[3], openHi = { false, true, false };

        public void SetMouth(Vector3 m) { mouth = m; UpdateOpen(); }

        void UpdateOpen()
        {
            for (int k = 0; k < 3; k++) { openHi[k] = mouth[k] > 0.35f; openLo[k] = mouth[k] < -0.35f; }
        }

        float Support => Mathf.Abs(mouth.x) * half.x + Mathf.Abs(mouth.y) * half.y + Mathf.Abs(mouth.z) * half.z;

        // A bucket's floor runs on past the box's open face to its cutting edge (the lip plate and the teeth). Dirt
        // sliding out rests on it until it goes off the end, instead of dropping straight through the steel.
        int lipOpen = -1, lipFloor = -1;
        float lipOpenSign, lipFloorSign, lipReach;
        /// <summary>Test switch: off = the old way (nothing under a clump once it's out past the open face).</summary>
        public static bool HoldOnLip = true;
        /// <summary>How far the cutting edge sticks out past the dirt box (m).</summary>
        public float TipPastBox { get; private set; }

        /// <summary>
        /// The bucket's cutting edge is at `tipWorld`: the floor carries on out past the open side to there.
        /// (Call after the mouth is set.)
        /// </summary>
        public void SetLip(Vector3 tipWorld)
        {
            lipOpen = lipFloor = -1;
            if (frame == null) return;
            Vector3 t = ToLocal(tipWorld);
            float best = 0f;
            for (int k = 0; k < 3; k++)
            {
                if (!(openHi[k] || openLo[k]) || Mathf.Abs(mouth[k]) <= best) continue;
                best = Mathf.Abs(mouth[k]); lipOpen = k; lipOpenSign = Mathf.Sign(mouth[k]);
            }
            if (lipOpen < 0) return;
            lipReach = t[lipOpen] * lipOpenSign - half[lipOpen];
            TipPastBox = Mathf.Max(0f, lipReach);
            // the floor: the closed side the edge sticks out past the most
            float far = 0f;
            for (int k = 0; k < 3; k++)
            {
                if (k == lipOpen || openHi[k] || openLo[k]) continue;
                float o = Mathf.Abs(t[k]) / Mathf.Max(1e-4f, half[k]);
                if (o > far) { far = o; lipFloor = k; lipFloorSign = Mathf.Sign(t[k]); }
            }
            if (lipReach <= 0f || lipFloor < 0 || far < 0.5f) lipOpen = lipFloor = -1;
        }

        /// <summary>Out past the open face but over the lip plate or teeth, and not fallen through them.</summary>
        bool OverLip(in Clump c)
        {
            if (lipOpen < 0 || !HoldOnLip) return false;
            float outBy = c.p[lipOpen] * lipOpenSign - half[lipOpen];
            if (outBy <= 0f || outBy > lipReach + c.r * 0.3f) return false;
            return c.p[lipFloor] * lipFloorSign <= half[lipFloor] - c.r * 0.7f + c.r;
        }

        /// <summary>How far the floor runs on past the open side (m; 0 = no lip).</summary>
        public float LipReach => lipOpen >= 0 ? lipReach : 0f;
        /// <summary>Test check: clumps that left down through the lip plate or teeth (under the steel, pressed onto it).</summary>
        public int SpillsThroughLip { get; private set; }
        /// <summary>Test check: clumps under the lip plate or teeth right now.</summary>
        public int UnderLip(Vector3 localG)
        {
            if (lipOpen < 0 || !PressedOnLip(localG)) return 0;
            int n = 0;
            foreach (var c in clumps)
            {
                float outBy = c.p[lipOpen] * lipOpenSign - half[lipOpen];
                if (outBy > 0f && outBy < lipReach - c.r && c.p[lipFloor] * lipFloorSign > half[lipFloor] + c.r * 0.5f) n++;
            }
            return n;
        }
        public Vector3 LocalGravity => frame != null ? Quaternion.Inverse(Rot) * Physics.gravity : Vector3.down;

        /// <summary>Gravity (and shaking) presses it down onto the lip, so the lip holds it.</summary>
        bool PressedOnLip(Vector3 localG) => lipFloor >= 0 && localG[lipFloor] * lipFloorSign > 0f;

        void LipFloor(ref Clump c, Vector3 g, float h)
        {
            int k = lipFloor;
            float lim = half[k] - c.r * 0.7f;
            if (c.p[k] * lipFloorSign <= lim) return;
            c.p[k] = lim * lipFloorSign;
            if (c.v[k] * lipFloorSign > 0f) Hit(ref c, k, lipFloorSign, g, h);
        }

        /// <summary>
        /// Finds the open side of a bucket from its own shape: the direction (from the load) where the bucket's
        /// mesh is thinnest. `exclude` = renderers that aren't the bucket (the old load mound).
        /// </summary>
        public void AutoMouth(params Renderer[] exclude)
        {
            if (frame == null) return;
            var ex = new HashSet<Renderer>(exclude);
            var dirs = new List<Vector3>();
            Vector3 o = Origin; Quaternion inv = Quaternion.Inverse(Rot);
            void Add(Vector3 world)
            {
                Vector3 d = inv * (world - o);
                if (d.sqrMagnitude > 1e-6f) dirs.Add(d.normalized);
            }
            foreach (var mf in frame.GetComponentsInChildren<MeshFilter>(true))
            {
                var r = mf.GetComponent<Renderer>();
                var m = mf.sharedMesh;
                if (r == null || m == null || ex.Contains(r)) continue;
                if (m.isReadable)
                {
                    var vs = m.vertices;
                    int step = Mathf.Max(1, vs.Length / 600);
                    for (int i = 0; i < vs.Length; i += step) Add(mf.transform.TransformPoint(vs[i]));
                }
                else
                {
                    var b = m.bounds;
                    for (int i = 0; i < 8; i++)
                        Add(mf.transform.TransformPoint(b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1))));
                }
            }
            if (dirs.Count < 8) return;
            Vector3 best = mouth; float bestScore = float.MaxValue;
            const int N = 500;
            for (int i = 0; i < N; i++)
            {
                // even spread of directions (Fibonacci sphere)
                float y = 1f - 2f * (i + 0.5f) / N, rr = Mathf.Sqrt(1f - y * y), a = i * 2.39996323f;
                var d = new Vector3(Mathf.Cos(a) * rr, y, Mathf.Sin(a) * rr);
                float score = 0f;
                foreach (var v in dirs) { float k = Vector3.Dot(v, d); if (k > 0f) score += k * k; }
                if (score < bestScore) { bestScore = score; best = d; }
            }
            mouth = best;
            UpdateOpen();
        }

        /// <summary>Volume spilled over the rim so far (m3).</summary>
        public float Spilled { get; private set; }
        FPSBase.Vehicles.VehicleBase vehicle;
        public int SpillCount { get; private set; }

        /// <summary>Forget every clump at once, nothing poured or dropped (the load is shown some other way now: the grains).</summary>
        public void ClearSilently() { clumps.Clear(); arriving.Clear(); hasLast = false; }

        void OnEnable() => all.Add(this);
        void OnDisable() => all.Remove(this);

        /// <summary>
        /// Adds a clump container to `owner`. `frame` = the transform the container moves with; `boxCenter`/`boxSize`
        /// are in `frame`'s local units (the space the old solid "mound" visual lived in). Renderers in `hide` are
        /// switched off: the clumps replace them.
        /// </summary>
        public static ClumpContainer Attach(GameObject owner, Transform frame, Vector3 boxCenter, Vector3 boxSize, float capacity,
            System.Func<MaterialLoad> source, System.Func<Vector3?> spawnAt, System.Func<Vector3> drainAt, params Renderer[] hide)
        {
            var c = owner.AddComponent<ClumpContainer>();
            c.source = source; c.spawnAt = spawnAt; c.drainAt = drainAt;
            c.frame = frame;
            c.Reshape(boxCenter, boxSize, capacity);
            c.hidden = hide;
            foreach (var r in hide) if (r != null) r.enabled = false;
            return c;
        }

        /// <summary>New box / capacity (an empty pickup bed with its tidy tank fitted or taken out).</summary>
        public void Reshape(Vector3 boxCenter, Vector3 boxSize, float cap)
        {
            Vector3 ls = frame.lossyScale;
            center = boxCenter;
            half = new Vector3(Mathf.Abs(boxSize.x * ls.x), Mathf.Abs(boxSize.y * ls.y), Mathf.Abs(boxSize.z * ls.z)) * 0.5f;
            capacity = Mathf.Max(0.01f, cap);
            maxN = Mathf.Clamp(Mathf.RoundToInt(cap * 220f), 45, 150);
            // random-packed spheres take about 7 r^3 of space each
            baseR = Mathf.Clamp(Mathf.Pow(capacity / (maxN * 7f), 1f / 3f), 0.04f, 0.3f);
            baseR = Mathf.Min(baseR, Mathf.Min(half.x, Mathf.Min(half.y, half.z)) * 0.6f);
            // a small bucket whose box is tight for its rated (heaped) load: smaller clumps, so a full load packs in
            // instead of stacking up over the rim and falling out
            float boxVol = 8f * half.x * half.y * half.z;
            float rFit = Mathf.Pow(boxVol * 1.1f / (maxN * 7f), 1f / 3f);
            baseR = Mathf.Max(0.025f, Mathf.Min(baseR, rFit));
        }

        System.Func<MaterialLoad> source;
        System.Func<Vector3?> spawnAt;

        // ------------------------------------------------------------------ handing clumps in and out

        /// <summary>Test switch: off = the old way (clumps vanish and the poured dirt starts afresh at the lip; dirt landing in pops in from above).</summary>
        public static bool Handoff = true;
        /// <summary>Test switch: off = the old way (every load pours from the same tip, at once).</summary>
        public static bool SoilSlide = true;
        float tipHeld;

        /// <summary>A clump as it leaves (or a clod as it arrives): where it is in the world, how it's moving, its size and look.</summary>
        public struct Handed { public Vector3 p, v; public Quaternion rot; public float r; public byte cat; }

        int TargetFor(in MaterialLoad load) => load.IsEmpty ? 0 : Mathf.Clamp(Mathf.CeilToInt(load.volume / capacity * maxN), 1, maxN);
        Vector3 FrameVel => hasLast ? lastVel : Vector3.zero;

        /// <summary>The container of machine `owner` (its own, or a part's) nearest `p` that has clumps in it, if any.</summary>
        /// <summary>Has `owner` a container with clumps in it?</summary>
        public static bool OwnsAny(Transform owner)
        {
            if (owner == null) return false;
            foreach (var c in all)
                if (c != null && c.clumps.Count > 0 && (c.transform == owner || c.transform.IsChildOf(owner) || owner.IsChildOf(c.transform))) return true;
            return false;
        }

        public static ClumpContainer Of(Transform owner, Vector3 p)
        {
            if (!Handoff || owner == null) return null;
            ClumpContainer best = null; float bd = float.MaxValue;
            foreach (var c in all)
            {
                if (c == null || c.frame == null || c.clumps.Count == 0) continue;
                if (c.transform != owner && !c.transform.IsChildOf(owner) && !owner.IsChildOf(c.transform)) continue;
                // (measured from its box: a 150 t shovel's bucket is bigger than the 5 m a small one's pour reaches,
                // and missed, its clumps vanished and smaller fresh clods of the load's mix fell instead)
                float d = (c.Origin - p).sqrMagnitude, reach = c.half.magnitude + 5f;
                if (d < bd && d < reach * reach) { bd = d; best = c; }
            }
            return best;
        }

        /// <summary>The container whose box (and the space just over its rim) `p` is in, if any: a clod landing in it.</summary>
        /// <summary>Is a clod (radius `r`) at `p` in this bucket: inside its box or on the lip plate out to the cutting edge?</summary>
        /// <summary>
        /// Steel plates (box colliders) over every closed side of the box, just outside it: a real rock can lie in
        /// the container and only get in or out through the open side. Named "Tool ..." like the other tool colliders.
        /// </summary>
        public List<BoxCollider> BuildRockShell(float thick, Vector3? tipWorld = null)
        {
            var list = new List<BoxCollider>();
            if (frame == null) return list;
            var holder = new GameObject("Tool Bucket Shell").transform;
            holder.SetParent(frame, false);
            holder.localPosition = center;
            holder.localRotation = Quaternion.identity;
            Vector3 ls = frame.lossyScale;
            holder.localScale = new Vector3(1f / Mathf.Max(1e-4f, Mathf.Abs(ls.x)), 1f / Mathf.Max(1e-4f, Mathf.Abs(ls.y)), 1f / Mathf.Max(1e-4f, Mathf.Abs(ls.z)));
            for (int k = 0; k < 3; k++)
                for (int s = -1; s <= 1; s += 2)
                {
                    if (s < 0 ? openLo[k] : openHi[k]) continue;
                    var go = new GameObject("Tool Bucket Shell " + "xyz"[k] + (s < 0 ? "-" : "+"));
                    go.transform.SetParent(holder, false);
                    Vector3 c = Vector3.zero; c[k] = s * (half[k] + thick * 0.5f);
                    go.transform.localPosition = c;
                    Vector3 size = (half + Vector3.one * thick) * 2f; size[k] = thick;
                    var bc = go.AddComponent<BoxCollider>();
                    bc.size = size;
                    list.Add(bc);
                }
            // the lip: a thin plate from the cutting edge back to the floor. Dragged in under a rock, its edge wedges
            // under it and the rock rides up it into the bucket (the blunt tooth box only shoved rocks along)
            if (tipWorld.HasValue)
            {
                Vector3 t = ToLocal(tipWorld.Value);
                Vector3 e = new Vector3(Mathf.Clamp(t.x, -half.x, half.x), Mathf.Clamp(t.y, -half.y, half.y), Mathf.Clamp(t.z, -half.z, half.z));
                Vector3 d = e - t; float len = d.magnitude;
                if (len > thick)
                {
                    Vector3 dir = d / len, nrm = Vector3.Cross(dir, Vector3.right);
                    if (nrm.sqrMagnitude < 1e-4f) nrm = Vector3.Cross(dir, Vector3.forward);
                    nrm.Normalize();
                    if (Vector3.Dot(nrm, -(t + e) * 0.5f) < 0f) nrm = -nrm; // (its top faces into the bucket)
                    var go = new GameObject("Tool Bucket Shell lip");
                    go.transform.SetParent(holder, false);
                    go.transform.localPosition = (t + e) * 0.5f - nrm * (thick * 0.5f);
                    go.transform.localRotation = Quaternion.LookRotation(dir, nrm);
                    var bc = go.AddComponent<BoxCollider>();
                    bc.size = new Vector3(half.x * 2f + thick * 2f, thick, len + thick);
                    list.Add(bc);
                }
            }
            return list;
        }

        /// <summary>Is a clod of radius `r` at `p` really inside (most of it within the box)?</summary>
        public bool InBox(Vector3 p, float r)
        {
            if (frame == null) return false;
            Vector3 l = ToLocal(p);
            float m = r * 0.3f;
            return Mathf.Abs(l.x) < half.x + m && Mathf.Abs(l.y) < half.y + m && Mathf.Abs(l.z) < half.z + m;
        }

        public bool InMouth(Vector3 p, float r)
        {
            if (frame == null) return false;
            Vector3 l = ToLocal(p);
            // the box, out past its open sides as far as the cutting edge (the lip plate), and a little under it there
            // (the lip is the floor running on out, the teeth below the box's bottom)
            float m = r + 0.15f * Mathf.Min(half.x, Mathf.Min(half.y, half.z));
            bool past = false;
            for (int k = 0; k < 3; k++)
            {
                float lo = -half[k] - m - (openLo[k] ? TipPastBox : 0f), hi = half[k] + m + (openHi[k] ? TipPastBox : 0f);
                if (l[k] < lo || l[k] > hi) return false;
                if ((openLo[k] && l[k] < -half[k]) || (openHi[k] && l[k] > half[k])) past = true;
            }
            if (!past) return true;
            // out on the lip: not further from the floor than the box is tall
            return Vector3.Dot(l, mouth) < Support + TipPastBox + r;
        }
        /// <summary>(tests) the box as it sees `p`.</summary>
        /// <summary>
        /// A clod the cutting edge has just shaved off, on the lip: it rides the lip plate (it can't fall through it or
        /// out past the side plates) while the bucket slides on under it, and while the bucket is pushing into the dirt
        /// the uncut ground in front holds it from sliding back off. True once it's in through the opening, in the box
        /// proper: only then is it in the bucket. `tipWorld` is the cutting edge.
        /// </summary>
        /// <summary>(tests) how far out along the lip plate, from the opening, a clod riding in counts as in the bucket (fraction of the lip).</summary>
        public static float LipInner = 0.5f;
        public int RideLip(ref Vector3 p, ref Vector3 v, float r, Vector3 tipWorld, bool pushingIn)
        {
            if (frame == null) return 0;
            Vector3 l = ToLocal(p);
            float past = Vector3.Dot(l, mouth) - Support;
            if (past <= 0f) return InBox(p, r) ? 2 : 0;
            Vector3 tl = ToLocal(tipWorld);
            float tipPast = Mathf.Max(0.05f, Vector3.Dot(tl, mouth) - Support);
            // (the inner part of the lip plate is the bucket's floor running on out: up there it's in)
            if (past < tipPast * LipInner && Mathf.Abs(l.x) < half.x && l.y < half.y && l.y > -half.y - 0.25f) return 2;
            // (the plate runs from the box's floor at the opening out to the cutting edge)
            float floor = Mathf.Lerp(-half.y, Mathf.Min(tl.y, half.y), Mathf.Clamp01(past / tipPast)) + r * 0.6f;
            // (off the end of it, out past the sides, fallen well under it or tossed up over the bucket: it's come off)
            if (past > tipPast + r * 2f || Mathf.Abs(l.x) > half.x + r * 2f || l.y < floor - 0.25f - r || l.y > half.y + r * 4f) return 0;
            Vector3 lv = Quaternion.Inverse(Rot) * (v - FrameVel);
            if (l.y < floor) { l.y = floor; if (lv.y < 0f) lv.y = 0f; }
            float side = Mathf.Max(0f, half.x - r);
            if (Mathf.Abs(l.x) > side) { l.x = Mathf.Sign(l.x) * side; lv.x = 0f; }
            if (pushingIn) { float o = Vector3.Dot(lv, mouth); if (o > 0f) lv -= mouth * o; }
            p = ToWorld(l); v = Rot * lv + FrameVel;
            return 1;
        }

        public string Explain(Vector3 p) => $"local {ToLocal(p)}, half {half}, mouth {mouth}, support {Support:0.00}, lip {TipPastBox:0.00}, frame scale {frame.lossyScale}";
        /// <summary>The middle of the box in the world, and how far its corners and lip reach from it.</summary>
        public Vector3 BoxCenter => Origin;
        public float BoxReach => half.magnitude + TipPastBox;

        public static ClumpContainer Catching(Vector3 p)
        {
            if (!Handoff) return null;
            foreach (var c in all)
            {
                if (c == null || c.frame == null) continue;
                Vector3 l = c.ToLocal(p);
                float m = c.baseR * 3f + 0.3f;
                if (Mathf.Abs(l.x) < c.half.x + m && Mathf.Abs(l.y) < c.half.y + m && Mathf.Abs(l.z) < c.half.z + m) return c;
            }
            return null;
        }

        /// <summary>
        /// Dirt is being poured out of this container (its load already taken down by it): the clumps that make up
        /// that much, the ones nearest `near` (the lip), leave the container right now and are handed back as they
        /// are, so the falling dirt carries straight on from where they were. If the pour is less than a clump's
        /// worth, the nearest clump is only looked at (the dirt starts from it) and stays.
        /// </summary>
        public void Release(Vector3 near, List<Handed> into)
        {
            if (frame == null || clumps.Count == 0) return;
            int k = clumps.Count - (source != null ? TargetFor(source()) : clumps.Count);
            bool keep = k <= 0;
            if (keep) k = 1;
            Vector3 d = ToLocal(near), cv = FrameVel;
            for (int j = 0; j < k && clumps.Count > 0; j++)
            {
                int best = 0; float bd = float.MaxValue;
                for (int i = 0; i < clumps.Count; i++)
                {
                    float dd = (clumps[i].p - d).sqrMagnitude;
                    if (dd < bd) { bd = dd; best = i; }
                }
                var c = clumps[best];
                Vector3 wv = cv + Rot * c.v;
                if (wv.sqrMagnitude > 9f) wv = wv.normalized * 3f;
                // it leaves through the side the pour is on (the lip, the tailgate): out to that face at its own spot
                // along it, never from deep in the box, where it would drop through the floor
                Vector3 lp = c.p;
                int face = -1; float most = 0f;
                for (int a = 0; a < 3; a++) { float o = Mathf.Abs(d[a]) - half[a]; if (o > most) { most = o; face = a; } }
                if (face >= 0) lp[face] = Mathf.Sign(d[face]) * Mathf.Max(Mathf.Abs(lp[face]), half[face] + c.r * 0.5f);
                else { Vector3 off = lp - d; float lim = c.r * 1.5f; if (off.sqrMagnitude > lim * lim) lp = d + off.normalized * lim; }
                into.Add(new Handed { p = ToWorld(lp), v = wv, rot = Rot * c.rot, r = c.r, cat = c.cat });
                if (!keep) { clumps[best] = clumps[clumps.Count - 1]; clumps.RemoveAt(clumps.Count - 1); }
            }
            quiet = 0f;
        }

        Handed lastArrival;
        struct Arrival { public Handed h; public float t; }
        readonly List<Arrival> arriving = new();
        /// <summary>A real clod just landed in this container at `p`: the clumps its dirt makes start there, moving as it was.</summary>
        public void Arrive(Vector3 p, Vector3 v, float r, byte cat)
        {
            if (arriving.Count > 64) arriving.RemoveAt(0);
            arriving.Add(new Arrival { h = new Handed { p = p, v = v, r = r, cat = cat, rot = Random.rotation }, t = Time.time });
        }
        /// <summary>For the tests: clumps that started where a clod came in, and clumps handed out to a pour.</summary>
        public static int ArrivedAt, HandedOut;
        /// <summary>Where dirt is coming in through the mouth right now (a bucket cutting it), else null.</summary>
        public System.Func<Vector3?> enterAt;
        System.Func<Vector3> drainAt;

        Vector3 Origin => frame.TransformPoint(center);
        Quaternion Rot => frame.rotation;
        Vector3 ToLocal(Vector3 world) => Quaternion.Inverse(Rot) * (world - Origin);
        Vector3 ToWorld(Vector3 local) => Origin + Rot * local;

        /// <summary>Match the clumps to the load: new ones appear at `spawnWorld` (or dropped in from the top), the ones nearest `drainWorld` leave.</summary>
        public void Sync(in MaterialLoad load, Vector3? spawnWorld, Vector3 drainWorld)
        {
            if (frame == null) return;
            foreach (var r in hidden) if (r != null && r.enabled) r.enabled = false;
            int target = TargetFor(load);
            for (int i = arriving.Count - 1; i >= 0; i--) if (Time.time - arriving[i].t > 0.3f) arriving.RemoveAt(i);
            if (target == clumps.Count) return;
            quiet = 0f;
            int guard = 0;
            int arrivalUsed = -1;
            while (clumps.Count < target && guard++ < 40)
            {
                // a clod that just fell in: its clumps start where it hit, as fast as it was falling (no pop)
                if (arriving.Count > 0 || arrivalUsed >= 0)
                {
                    Handed a;
                    if (arriving.Count > 0) { a = arriving[0].h; arriving.RemoveAt(0); arrivalUsed = 1; }
                    else { a = lastArrival; a.p += Random.insideUnitSphere * baseR; } // (a big clod: several clumps, round where it hit)
                    lastArrival = a;
                    Vector3 lp = ToLocal(a.p);
                    // (inside the walls across; it may be up over the rim, falling in)
                    lp.x = Mathf.Clamp(lp.x, -half.x + baseR, half.x - baseR);
                    lp.z = Mathf.Clamp(lp.z, -half.z + baseR, half.z - baseR);
                    lp.y = Mathf.Clamp(lp.y, -half.y + baseR, half.y + baseR * 6f);
                    Vector3 lv = Quaternion.Inverse(Rot) * (a.v - FrameVel);
                    if (lv.sqrMagnitude > 25f) lv = lv.normalized * 5f;
                    clumps.Add(new Clump { p = lp, v = lv, rot = Quaternion.Inverse(Rot) * a.rot, r = Mathf.Clamp(a.r, baseR * 0.8f, baseR * 1.25f), cat = a.cat });
                    ArrivedAt++;
                    continue;
                }
                // dropped in from above (a bucket dumped into a bed): they come in falling, and splash the pile.
                // Dug in (a bucket): they come in where the dirt was cut, through the mouth, and tumble on in
                bool fromAbove = !spawnWorld.HasValue;
                Vector3 p, v0;
                if (fromAbove)
                {
                    p = new Vector3(Random.Range(-half.x, half.x) * 0.7f, half.y + baseR * Random.Range(1f, 4f), Random.Range(-half.z, half.z) * 0.7f);
                    v0 = Quaternion.Inverse(Rot) * (Vector3.down * 2.6f) + Random.insideUnitSphere * 0.8f;
                }
                else if (enterAt?.Invoke() is Vector3 cutAt)
                {
                    // in front of the opening, where the cutting edge sliced it off: it rides in over the lip
                    Vector3 at = ToLocal(cutAt) + Vector3.Scale(Random.insideUnitSphere, half * 0.2f);
                    p = Clamp(at, baseR);
                    p += mouth * (Support - Vector3.Dot(p, mouth) + baseR * 1.2f); // (out to just past the lip)
                    v0 = -mouth * Random.Range(0.8f, 1.4f) + Random.insideUnitSphere * 0.2f;
                }
                else
                {
                    // a load that's just there (loaded game, another player's machine): settled in the back
                    p = Clamp(-mouth * (Support * 0.35f) + Vector3.Scale(Random.insideUnitSphere, half * 0.5f), baseR);
                    v0 = Random.insideUnitSphere * 0.3f;
                }
                clumps.Add(new Clump
                {
                    p = p, v = v0, rot = Random.rotation,
                    r = baseR * Random.Range(0.8f, 1.2f), cat = DirtGrains.PickCategory(load),
                });
            }
            if (clumps.Count > target)
            {
                Vector3 d = ToLocal(drainWorld);
                while (clumps.Count > target)
                {
                    int best = 0; float bd = float.MaxValue;
                    for (int i = 0; i < clumps.Count; i++)
                    {
                        float dd = (clumps[i].p - d).sqrMagnitude;
                        if (dd < bd) { bd = dd; best = i; }
                    }
                    clumps[best] = clumps[clumps.Count - 1];
                    clumps.RemoveAt(clumps.Count - 1);
                }
            }
        }

        Vector3 Clamp(Vector3 p, float r)
        {
            p.x = Mathf.Clamp(p.x, -half.x + r, half.x - r);
            p.y = Mathf.Clamp(p.y, -half.y + r, half.y - r);
            p.z = Mathf.Clamp(p.z, -half.z + r, half.z - r);
            return p;
        }

        // ------------------------------------------------------------------ whole rocks

        class HeldRock { public Boulder b; public Vector3 p; public Quaternion q; public bool leaving; }
        readonly List<HeldRock> rocks = new();
        readonly Dictionary<Boulder, float> justDropped = new();
        Vector3 rockLastPos; bool rockHasLast;
        /// <summary>Boulders riding in this container (m^3): they take up room.</summary>
        public float HeldRockVolume => heldVol + LooseRockVolume;
        float heldVol;
        /// <summary>Real physics rocks lying in it (a bucket with a RockShell), m^3.</summary>
        public float LooseRockVolume { get; set; }
        public int HeldRocks => rocks.Count;
        /// <summary>Catch rocks that fall in (and hold them while the open side faces up at least this much).</summary>
        public bool catchRocks = true;
        public float holdCos = -0.1f; // a bucket keeps its rocks until it's tipped mouth-down

        /// <summary>How much the open side faces up (1 = straight up).</summary>
        public float MouthUp => frame != null ? Vector3.Dot(Rot * mouth, Vector3.up) : 0f;
        public Vector3 Mouth => mouth;
        public Vector3 Half => half;
        float MinHalf => Mathf.Min(half.x, Mathf.Min(half.y, half.z));
        float MaxRockRadius => Mathf.Max(0.12f, MinHalf * 1.25f);

        bool Remote()
        {
            if (vehicle == null) vehicle = GetComponent<FPSBase.Vehicles.VehicleBase>();
            return vehicle != null && vehicle.NetRemote;
        }

        /// <summary>
        /// A bucket digging at `tip` with room for `capacity` m^3 in all: the nearest loose rock that fits rolls in.
        /// Returns the rock (or null).
        /// </summary>
        public Boulder Scoop(Vector3 tip, float reach, float capacity)
        {
            if (frame == null || !catchRocks || Remote()) return null;
            float used = (source != null ? source().volume : 0f) + HeldRockVolume;
            var b = Boulder.Nearest(tip, reach, capacity - used, MaxRockRadius);
            if (b == null || justDropped.ContainsKey(b)) return null;
            Take(b);
            return b;
        }

        void Take(Boulder b)
        {
            b.Claim(); // (ours to carry now)
            b.Hold();
            rocks.Add(new HeldRock { b = b, p = ToLocal(b.transform.position), q = Quaternion.Inverse(Rot) * b.transform.rotation });
            heldVol += b.volume;
        }

        /// <summary>
        /// Rocks ride in the container as real objects: they roll to the bottom, move with it, and slide out of
        /// the open side when it's tipped (then fall as physics rocks, into a truck bed or onto the ground).
        /// </summary>
        void UpdateRocks(float dt)
        {
            if (dt <= 0f) return;
            Vector3 pos = Origin;
            Vector3 vel = rockHasLast ? (pos - rockLastPos) / dt : Vector3.zero;
            rockLastPos = pos; rockHasLast = true;
            float up = Vector3.Dot(Rot * mouth, Vector3.up);
            if (justDropped.Count > 0)
            {
                var gone = new List<Boulder>();
                foreach (var kv in justDropped) if (kv.Key == null || Time.time > kv.Value) gone.Add(kv.Key);
                foreach (var b in gone) justDropped.Remove(b);
            }

            // rocks that fall in (dumped from a bucket into a bed, or scooped through) are caught
            if (catchRocks && up > Mathf.Min(holdCos + 0.35f, 0.95f) && !Remote())
            {
                float rMax = MaxRockRadius;
                foreach (var b in Boulder.All)
                {
                    if (b == null || b.embedded || b.Held || b.NetBusy || b.radius > rMax || justDropped.ContainsKey(b)) continue;
                    Vector3 l = ToLocal(b.transform.position);
                    float m = b.radius * 0.3f;
                    if (Mathf.Abs(l.x) > half.x + m || Mathf.Abs(l.y) > half.y + m || Mathf.Abs(l.z) > half.z + m) continue;
                    Take(b);
                    break; // one a frame is plenty
                }
            }

            if (rocks.Count == 0) return;
            Vector3 gl = Quaternion.Inverse(Rot) * Vector3.down;
            for (int i = rocks.Count - 1; i >= 0; i--)
            {
                var h = rocks[i];
                if (h.b == null) { rocks.RemoveAt(i); continue; }
                // a friend's game took it over (their machine grabbed it): it's theirs to move now
                if (!h.b.NetMine) { heldVol -= h.b.volume; rocks.RemoveAt(i); continue; }
                float r = h.b.radius * 0.85f;
                if (up < holdCos) h.leaving = true;
                if (h.leaving)
                {
                    // tipped: it slides out over the open side, then it's a falling rock again
                    Vector3 dir = (mouth * 0.6f + gl).normalized;
                    h.p += dir * (3f * dt);
                    bool outside = Mathf.Abs(h.p.x) > half.x + r * 0.6f || Mathf.Abs(h.p.y) > half.y + r * 0.6f || Mathf.Abs(h.p.z) > half.z + r * 0.6f;
                    if (outside)
                    {
                        h.b.transform.SetPositionAndRotation(ToWorld(h.p), Rot * h.q);
                        h.b.Drop(vel + Rot * dir * 1.5f);
                        justDropped[h.b] = Time.time + 1.2f;
                        heldVol -= h.b.volume;
                        rocks.RemoveAt(i);
                        continue;
                    }
                }
                else
                {
                    // settles to the bottom of the container (away from the open side)
                    Vector3 rest = Clamp(h.p + (gl - mouth).normalized * 0.5f, r);
                    h.p = Vector3.MoveTowards(Clamp(h.p, r), rest, 2.5f * dt);
                }
                h.b.transform.SetPositionAndRotation(ToWorld(h.p), Rot * h.q);
            }
            if (rocks.Count == 0) heldVol = 0f;
        }

        void LateUpdate()
        {
            if (frame == null) return;
            UpdateRocks(Time.deltaTime);
            if (source != null) Sync(source(), spawnAt?.Invoke(), drainAt != null ? drainAt() : Origin);
            if (clumps.Count == 0) { hasLast = false; return; }
            bool wasPacked = isPacked;
            isPacked = packed != null && packed();
            if (wasPacked != isPacked) quiet = 0f;
            float dt = Time.deltaTime;
            if (dt <= 0f) { Draw(); return; }

            // how the container is being shaken around: its acceleration acts on the clumps like extra gravity
            Vector3 pos = Origin, vel = hasLast ? (pos - lastPos) / dt : Vector3.zero;
            Vector3 acc = hasLast ? (vel - lastVel) / dt : Vector3.zero;
            if (acc.sqrMagnitude > 1600f) acc = acc.normalized * 40f; // teleports
            lastPos = pos; lastVel = vel; hasLast = true;
            // heavy dirt: it doesn't feel every rattle of the chassis, and it holds together until the shove is real
            accSmooth = Vector3.Lerp(accSmooth, acc, shakeSmoothing > 0f ? 1f - Mathf.Exp(-dt / shakeSmoothing) : 1f);
            acc = accSmooth;
            float am = acc.magnitude;
            acc = am > yieldAccel ? acc * ((am - yieldAccel) / am) : Vector3.zero;
            // another player's machine moves in network steps: don't let that jerkiness throw its load about
            Vector3 g = Quaternion.Inverse(Rot) * (Physics.gravity - acc * (Remote() ? 0.15f : sloshGain));

            // rest when nothing is happening (most of the time): no work at all
            Vector3 gl = g.normalized;
            bool still = acc.sqrMagnitude < 0.6f;
            // a load at rest holds its heap (dirt sticks); shaken hard it shifts, but heavily, like wet dirt (not packing peanuts)
            float damp = still ? 4f : 2.2f, stick = still ? 0.18f : 0.12f;
            // tipped toward mouth-down it pours: the dirt lets go of the steel and runs out freely. Sticky clay hangs
            // on to a steeper tip than dry sand, and it takes holding the tip a moment (a jolt doesn't let it go)
            float pour;
            if (SoilSlide && source != null)
            {
                var ld = source();
                float slide = 34f + ld.ClayF * 14f - ld.SandF * 6f + ld.GravelF * 2f;
                float tipDeg = Mathf.Acos(Mathf.Clamp(Vector3.Dot(-gl, mouth), -1f, 1f)) * Mathf.Rad2Deg;
                float start = slide + 22f;
                tipHeld = tipDeg > start ? tipHeld + dt : Mathf.Max(0f, tipHeld - dt * 2f);
                pour = Mathf.InverseLerp(start, start + 40f, tipDeg) * Mathf.Clamp01(tipHeld / 0.25f);
            }
            else pour = Mathf.InverseLerp(0.55f, -0.1f, Vector3.Dot(-gl, mouth));
            damp = Mathf.Lerp(damp, 0.8f, pour); stick = Mathf.Lerp(stick, 0.05f, pour);
            if (still && quiet > 0.6f && Vector3.Dot(gl, lastG) > 0.999f) { Draw(); return; }
            lastG = gl;

            int sub = 3;
            float h = Mathf.Min(dt, 1f / 30f) / sub;
            float maxV2 = 0f;
            for (int s = 0; s < sub; s++)
            {
                for (int i = 0; i < clumps.Count; i++)
                {
                    var c = clumps[i];
                    c.v += g * h;
                    c.v *= 1f - damp * h;
                    c.p += c.v * h;
                    Walls(ref c, g, h);
                    clumps[i] = c;
                }
                for (int i = 0; i < clumps.Count; i++)
                {
                    var a = clumps[i];
                    for (int j = i + 1; j < clumps.Count; j++)
                    {
                        var b = clumps[j];
                        Vector3 d = b.p - a.p;
                        float rs = (a.r + b.r) * 0.92f;
                        float d2 = d.sqrMagnitude;
                        if (d2 >= rs * rs || d2 < 1e-10f) continue;
                        float dist = Mathf.Sqrt(d2);
                        Vector3 n = d / dist;
                        Vector3 corr = n * ((rs - dist) * 0.5f);
                        a.p -= corr; b.p += corr;
                        Vector3 rv = b.v - a.v;
                        float vn = Vector3.Dot(rv, n);
                        if (vn < 0f) { a.v += n * (vn * 0.5f); b.v -= n * (vn * 0.5f); }
                        Vector3 vt = rv - n * Vector3.Dot(rv, n);
                        a.v += vt * stick; b.v -= vt * stick; // dirt sticks to dirt
                        clumps[j] = b;
                    }
                    clumps[i] = a;
                }
            }
            for (int i = 0; i < clumps.Count; i++)
            {
                var c = clumps[i];
                Walls(ref c, g, 0f);
                float sp = c.v.magnitude;
                maxV2 = Mathf.Max(maxV2, sp * sp);
                if (sp > 0.02f) c.rot = Quaternion.AngleAxis(sp / c.r * Mathf.Rad2Deg * dt, Vector3.Cross(Vector3.up, c.v).normalized) * c.rot;
                clumps[i] = c;
            }
            quiet = still && maxV2 < 0.01f ? quiet + dt : 0f;
            SpillOver(vel, g);
            Draw();
        }

        /// <summary>Clumps that went over the rim and out past a side leave the container as falling dirt.</summary>
        void SpillOver(Vector3 containerVel, Vector3 localG)
        {
            if (takeOut == null || source == null) return;
            // a machine another player runs: their game spills the dirt (and sends the ground), not this copy
            if (vehicle == null) vehicle = GetComponent<FPSBase.Vehicles.VehicleBase>();
            if (vehicle != null && vehicle.NetRemote) return;
            for (int i = clumps.Count - 1; i >= 0; i--)
            {
                var c = clumps[i];
                if (isPacked) break;
                // how far past an open face, and whether it is off past a closed side (slid off over the rim)
                float past = float.MinValue; bool offSide = false;
                for (int k = 0; k < 3; k++)
                {
                    float hi = c.p[k] - half[k], lo = -half[k] - c.p[k];
                    if (openHi[k]) past = Mathf.Max(past, hi); else if (hi > c.r * 0.3f) offSide = true;
                    if (openLo[k]) past = Mathf.Max(past, lo); else if (lo > c.r * 0.3f) offSide = true;
                }
                if (past <= 0f) continue;
                // still riding out over the lip plate and teeth: it goes when it slides off the end
                if (!offSide && OverLip(c) && PressedOnLip(localG)) continue;
                // gone over the side, or falling away out of the mouth (gravity / the swing carries it out)
                bool falling = past > 2f * c.r && Vector3.Dot(localG, mouth) > 0f;
                if (!offSide && !falling && past < 10f * c.r) continue;
                if (lipOpen >= 0 && PressedOnLip(localG))
                {
                    float outBy = c.p[lipOpen] * lipOpenSign - half[lipOpen];
                    if (outBy > 0f && outBy < lipReach - c.r && c.p[lipFloor] * lipFloorSign > half[lipFloor] - c.r * 2f) SpillsThroughLip++;
                }
                var load = source();
                int n = clumps.Count;
                clumps[i] = clumps[n - 1];
                clumps.RemoveAt(n - 1);
                if (load.IsEmpty || n <= 0) continue;
                var part = takeOut(load.volume / n);
                if (part.IsEmpty) continue;
                Spilled += part.volume; SpillCount++;
                Vector3 wp = ToWorld(c.p), wv = containerVel + Rot * c.v;
                if (wv.sqrMagnitude > 9f) wv = wv.normalized * 3f; // (a jolted machine doesn't fling dirt across the site)
                DirtGrains.PourClump(wp, part, transform, wv, c.r, c.cat, Rot * c.rot); // the same clod, as big and the same colour
            }
        }

        Vector3 lastG;

        [Tooltip("Dirt-on-steel friction: the load holds against gentle starts and stops and slides on hard ones.")]
        public float wallFriction = 0.55f;
        [Tooltip("How much of a hard hit on a wall surges up it (the load sloshing up and over the front on a hard stop).")]
        public float runUp = 0.35f;

        void Walls(ref Clump c, Vector3 g, float h)
        {
            // the open side (the mouth / the top of a bed) has no wall. Once a clump is out past it, the other walls
            // don't hold it either: it can slide off over the rim. Packed in (digging): nothing leaves
            bool open = !isPacked;
            if (open)
                for (int k = 0; k < 3; k++)
                    if ((openHi[k] && c.p[k] - c.r * 0.5f > half[k]) || (openLo[k] && c.p[k] + c.r * 0.5f < -half[k]))
                    {
                        // except a bucket's floor, which runs on out to the teeth
                        if (OverLip(c)) LipFloor(ref c, g, h);
                        return;
                    }
            for (int k = 0; k < 3; k++)
            {
                float lo = open && openLo[k] ? float.MinValue : -half[k] + c.r * 0.7f;
                float hi = open && openHi[k] ? float.MaxValue : half[k] - c.r * 0.7f;
                if (c.p[k] < lo) { c.p[k] = lo; if (c.v[k] < 0f) Hit(ref c, k, -1f, g, h); }
                else if (c.p[k] > hi) { c.p[k] = hi; if (c.v[k] > 0f) Hit(ref c, k, 1f, g, h); }
            }
        }

        /// <summary>A clump moving into the wall on `axis` (side `sgn`): bounce a little, surge up it, rub along it.</summary>
        void Hit(ref Clump c, int axis, float sgn, Vector3 g, float h)
        {
            float impact = Mathf.Abs(c.v[axis]);
            c.v[axis] *= -0.05f; // dirt thuds into the wall, it doesn't bounce
            // a hard hit on a side wall (not the floor) throws the load up it, like a wave hitting a wall
            var n = Vector3.zero; n[axis] = sgn;
            if (Mathf.Abs(Vector3.Dot(n, mouth)) < 0.5f && impact > 0.9f)
                c.v += mouth * ((impact - 0.9f) * runUp);
            // Coulomb friction: slows the sliding by mu x how hard it is pressed on the wall
            float press = Mathf.Max(0f, Vector3.Dot(g, n)) * h + impact * 0.3f;
            Vector3 vt = c.v; vt[axis] = 0f;
            float sp = vt.magnitude;
            if (sp < 1e-5f) return;
            float slow = Mathf.Min(sp, wallFriction * press);
            for (int k = 0; k < 3; k++) if (k != axis) c.v[k] -= vt[k] / sp * slow;
        }

        readonly List<Matrix4x4>[] lists = { new(), new(), new(), new() };

        void Draw()
        {
            var cam = TuftRenderer.ActiveCamera();
            if (cam != null && (cam.transform.position - Origin).sqrMagnitude > 160f * 160f) return;
            foreach (var l in lists) l.Clear();
            Quaternion fr = Rot;
            Vector3 o = Origin;
            foreach (var c in clumps)
                lists[c.cat].Add(Matrix4x4.TRS(o + fr * c.p, fr * c.rot, new Vector3(c.r * 1.15f, c.r * 0.9f, c.r * 1.05f)));
            var b = new Bounds(o, Vector3.one * (half.magnitude * 2f + 2f));
            for (int k = 0; k < lists.Length; k++)
                if (lists[k].Count > 0) DirtGrains.DrawInstanced(k, lists[k], b, true);
        }
    }
}
