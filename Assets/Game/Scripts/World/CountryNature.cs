using System.Collections.Generic;
using FPSBase.Mining;
using FPSBase.Vehicles;
using UnityEngine;

namespace FPSBase.World
{
    /// <summary>
    /// (Nov 28 2026, "trees and rocks arent simulated out in the country. they need to be") The trees and rocks out over the map are
    /// scenery, merged into tile meshes so thousands of them cost little to draw. Round you (and the machine you're in) they become
    /// the real thing as you come up to them: a tree you can knock down (KnockTree) and a rock you can shove, dig out and load
    /// (Boulder), in the scenery's place, and the scenery's tile is merged again without it. Each has a number from its place in the
    /// map's list (the same on every game: the map's made from its seed), so saves and friends' games find the same one.
    /// </summary>
    public class CountryNature : MonoBehaviour
    {
        /// <summary>(tests) false: the country's trees and rocks stay scenery (the old way).</summary>
        public static bool On = true;
        /// <summary>How near you (or the machine you're in) the scenery becomes real, m.</summary>
        public static float Reach = 70f;
        /// <summary>Country trees are numbered from here (KnockTree.index); country rocks are numbered below zero (Boulder.NetId).</summary>
        public const int TreeIndexBase = 100000;
        /// <summary>Rocks bigger than this (radius, m) stay put as scenery: outcrops, not boulders.</summary>
        // (Nov 29 2026, "make sure these big rocks are also simulated so i can try to move them ... my 5 ton cant move it but a 150ton can")
        // up to 3 m across the middle: real rocks, 2.6 t a cubic metre (one 3 m across is about 30 t). Bigger is bedrock showing
        public static float MaxRockRadius = 3.2f;
        /// <summary>(tests) how many became real so far.</summary>
        public static int TreesMade, RocksMade;
        /// <summary>(Nov 29 2026, "i still get hitches running or driving fast") false: the old way, all that came in range made real at once.</summary>
        public static bool Spread = true;

        class Spot
        {
            public Transform t; public Vector3 p; public bool pine; public float s, yaw; public bool done;
            // (rocks, Dec 2026) the drawn rock (where its mesh is), where it first lay; the real one while there is one; a rock too big
            // to move (an outcrop); one that's come loose from the ground; one that's gone (scooped up, sold); one that's been moved
            public Transform look; public Vector3 p0; public Quaternion q0; public Boulder real; public bool outcrop, freed, gone, moved;
        }
        static readonly List<Spot> trees = new List<Spot>(), rocks = new List<Spot>();
        static int listedVersion = -1;
        float timer;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AtLoad()
        {
            if (DigSite.Instance == null) return;
            trees.Clear(); rocks.Clear(); listedVersion = -1;
            Boulder.CountryShown = RockShown; Boulder.CountryCleared = ResetRocks; Boulder.CountryLook = RockLook;
            new GameObject("Country Nature").AddComponent<CountryNature>();
        }

        /// <summary>The map's scenery trees and rocks, in an order that's the same on every game (by where they stand).</summary>
        static bool List()
        {
            if (listedVersion == NatureBatcher.Version) return trees.Count + rocks.Count > 0;
            var root = GameObject.Find("Nature");
            if (root == null || NatureBatcher.Version == 0) return false;
            // (a new map: the old one's real trees and rocks go with it)
            // (Dec 4 2026: a tree that was real when a new map was made came back as scenery wherever it stood, on the new map's
            // forest roads and in its rivers too: the map had passed it over, hidden as it was. Now it's only shown where the map keeps trees)
            foreach (var s in trees) if (s.done) { DropTree(s); if (s.t != null && !MapKeeps(s.t.position)) NatureBatcher.Hide(s.t); }
            foreach (var s in rocks) if (s.done) { DropRock(s); if (s.t != null && !MapKeeps(s.t.position)) NatureBatcher.Hide(s.t); }
            trees.Clear(); rocks.Clear();
            foreach (Transform t in root.transform)
            {
                if (t == null || KnockTree.Claims(t)) continue;
                bool tree = t.name == "Pine" || t.name == "Tree", rock = t.name == "Boulder";
                if (!tree && !rock) continue;
                if (!t.gameObject.activeSelf) continue;
                var s = new Spot { t = t, p = t.position, pine = t.name == "Pine", s = t.localScale.x, yaw = t.eulerAngles.y };
                if (rock) { var mf = t.GetComponentInChildren<MeshFilter>(true); s.look = mf != null ? mf.transform : t; s.p = s.p0 = s.look.position; s.q0 = s.look.rotation; }
                (tree ? trees : rocks).Add(s);
            }
            System.Comparison<Spot> byPlace = (a, b) =>
            {
                int ax = Mathf.RoundToInt(a.p.x * 100f), bx = Mathf.RoundToInt(b.p.x * 100f);
                if (ax != bx) return ax.CompareTo(bx);
                return Mathf.RoundToInt(a.p.z * 100f).CompareTo(Mathf.RoundToInt(b.p.z * 100f));
            };
            trees.Sort(byPlace); rocks.Sort(byPlace);
            listedVersion = NatureBatcher.Version;
            ApplyBook();
            return true;
        }

        static readonly List<Vector3> centres = new List<Vector3>();
        void Update()
        {
            if ((timer -= Time.unscaledDeltaTime) > 0f) return;
            timer = 0.5f;
            if (!On || !WorldGen.Generated || WorldGen.Busy) return;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            try { MakeNear(); }
            finally { FPSBase.Core.LagParts.NatureMs += sw.Elapsed.TotalMilliseconds; }
        }

        void MakeNear()
        {
            if (!List()) return;
            centres.Clear();
            var cam = Camera.main; if (cam != null) centres.Add(cam.transform.position);
            var me = VehicleBase.LastDriven; if (me != null && me.Occupied) centres.Add(me.transform.position);
            if (centres.Count == 0) return;
            float r2 = Reach * Reach; int made = 0;
            bool Near(Vector3 p) { foreach (var c in centres) { float dx = p.x - c.x, dz = p.z - c.z; if (dx * dx + dz * dz < r2) return true; } return false; }
            float rr2 = RockReach * RockReach;
            bool NearR(Vector3 p) { foreach (var c in centres) { float dx = p.x - c.x, dz = p.z - c.z; if (dx * dx + dz * dz < rr2) return true; } return false; }
            // (Nov 29 2026) a few at a time, back again in a tenth of a second while there's more: driving fast, 16 trees and 24 rocks
            // and the scenery tiles merged again without them, all in one frame, was a stutter of its own
            int treeCap = Spread ? 3 : 16, allCap = Spread ? 6 : 24; bool more = false;
            for (int i = 0; i < trees.Count; i++) if (!trees[i].done && trees[i].t != null && Near(trees[i].p)) { if (made >= treeCap) { more = true; break; } MakeTree(i); made++; }
            for (int i = 0; i < rocks.Count; i++) if (!rocks[i].done && rocks[i].t != null && NearR(rocks[i].p)) { if (made >= allCap) { more = true; break; } MakeRock(i); made++; }
            // (Dec 2026) the real rocks: simulated near you, lying still (not simulated) further off, drawn again where they lie far off
            RealRocks();
            if (!Spread) { if (made > 0) Finish(); return; }
            // (the scenery tiles merged again one at a time; the real trees' own tiles are merged a few a frame as it is)
            if (NatureBatcher.RebuildSome(1)) more = true;
            if (more) timer = 0.1f;
        }

        static void Finish() { NatureBatcher.RebuildDirty(); KnockTree.RebuildTiles(); }

        // ------------------------------------------------------------------ trees

        static KnockTree MakeTree(int i)
        {
            var s = trees[i];
            s.done = true;
            var foot = s.p + Vector3.up * (0.08f * s.s);   // (as the field's scenery trees are made knockable: KnockTree.ClaimNearField)
            var k = KnockTree.Make(foot, s.pine, s.s, 5000 + i, s.yaw);
            k.index = TreeIndexBase + i;
            NatureBatcher.Hide(s.t);
            TreesMade++;
            return k;
        }

        /// <summary>Where a generated map keeps its scenery trees and rocks (as WorldGen clears them: off the highway, the forest roads, the water and the cliffs).</summary>
        static bool MapKeeps(Vector3 p) => !WorldGen.Generated || WorldGen.Protected(p.x, p.z) > 0.999f ||
            (Mathf.Abs(p.x - WorldGen.HighwayX(p.z)) > 15f && WorldGen.WaterEdge(p.x, p.z) > 3f && WorldGen.Slope(p.x, p.z) < 0.9f && !WorldGen.OnForestRoad(p.x, p.z, 3f));

        static void DropTree(Spot s)
        {
            s.done = false;
            if (s.t != null) NatureBatcher.Show(s.t);
        }

        /// <summary>The country tree numbered `index` (KnockTree.index), made real now if it's still scenery (a friend's game felled it).</summary>
        public static KnockTree TreeFor(int index)
        {
            int i = index - TreeIndexBase;
            if (!On || i < 0 || !List() || i >= trees.Count) return null;
            if (!trees[i].done && trees[i].t != null) { var k = MakeTree(i); Finish(); return k; }
            foreach (var t in KnockTree.All) if (t != null && t.index == index) return t;
            return null;
        }

        /// <summary>A country tree standing within `within` m of `p` made real now (a save says it's down).</summary>
        public static KnockTree TreeNear(Vector3 p, float within)
        {
            if (!On || !List()) return null;
            int best = -1; float bd = within * within;
            for (int i = 0; i < trees.Count; i++)
            {
                if (trees[i].done || trees[i].t == null) continue;
                float dx = trees[i].p.x - p.x, dz = trees[i].p.z - p.z, d = dx * dx + dz * dz;
                if (d < bd) { bd = d; best = i; }
            }
            if (best < 0) return null;
            var k = MakeTree(best); Finish(); return k;
        }

        /// <summary>Every tree's gone (a save loading, a friend's trees coming): the country's are scenery again till you come near.</summary>
        public static void ResetTrees()
        {
            foreach (var s in trees) if (s.done) DropTree(s);
            NatureBatcher.RebuildDirty();
        }

        // ------------------------------------------------------------------ rocks

        /// <summary>(Dec 2026) Near you (or the machine you're in) a loose real rock is simulated; further off, lying still, it isn't
        /// (Boulder.Parked); further than this past the reach it's drawn again, where it lies.</summary>
        public static float WakeReach = 35f, DrawAgain = 20f;
        /// <summary>(Dec 2026, "add a option for the simulated rocks to increasase or decrease distance") The setting: loose rocks are
        /// simulated out to `m` from you. Drawn rocks turn real a little past that at least (never nearer than they did), and the big
        /// stones of a river bed in step with it.</summary>
        public static void SetRockRange(float m)
        {
            WakeReach = Mathf.Clamp(m, 15f, 80f);
            RiverWater.RealReach = Mathf.Clamp(16f * WakeReach / 35f, 8f, 30f);
        }
        /// <summary>How near you a drawn rock turns real (m).</summary>
        public static float RockReach => Mathf.Max(Reach, WakeReach + 10f);
        /// <summary>(tests) false: a real rock stays real wherever you go (the old way).</summary>
        public static bool Retiring = true;
        /// <summary>(tests) how many went back to being drawn.</summary>
        public static int RocksRetired;

        static void MakeRock(int i)
        {
            var s = rocks[i];
            s.done = true;
            if (s.gone || s.outcrop || s.look == null) return;
            var mf = s.look.GetComponent<MeshFilter>();
            var mr = s.look.GetComponent<MeshRenderer>();
            if (mf == null || mf.sharedMesh == null) return;
            Bounds b = TransformBounds(s.look, mf.sharedMesh.bounds);
            float r = Mathf.Max(0.2f, Mathf.Min(b.extents.x, b.extents.z));
            if (r > MaxRockRadius) { s.outcrop = true; return; }   // (an outcrop: it stays as it is)
            // (Dec 2026, "fix the rocks popping in like 5cm above the ground and resetting") the drawn rock's own shape, exactly where it's
            // drawn (sat down in the ground, as it's drawn): nothing moves when it turns real
            NatureBatcher.Hide(s.t);
            var rock = Boulder.CountryFrom(-(i + 1), mf.sharedMesh, mr != null ? mr.sharedMaterials : null, s.look.position, s.look.rotation, s.look.lossyScale, r, !s.freed);
            if (rock == null) { s.done = false; NatureBatcher.Show(s.t); return; }
            s.real = rock;
            if (s.freed) rock.Park();
            RocksMade++;
        }

        static Bounds TransformBounds(Transform t, Bounds lb)
        {
            var b = new Bounds(t.TransformPoint(lb.center), Vector3.zero);
            for (int k = 0; k < 8; k++)
                b.Encapsulate(t.TransformPoint(lb.center + Vector3.Scale(lb.extents, new Vector3((k & 1) == 0 ? -1 : 1, (k & 2) == 0 ? -1 : 1, (k & 4) == 0 ? -1 : 1))));
            return b;
        }

        static void DropRock(Spot s)
        {
            if (s.real != null) s.real.Retire();
            s.real = null;
            s.done = false;
            if (s.t != null && !s.gone) NatureBatcher.Show(s.t);
        }

        /// <summary>The real country rocks, a share of them each time round: simulated near you, lying still further off, drawn again
        /// (where they lie, exactly) far off. A rock our game doesn't run (a friend's machine has it) isn't parked or drawn again while
        /// it's moving.</summary>
        static int realAt;
        void RealRocks()
        {
            if (rocks.Count == 0) return;
            float wake2 = WakeReach * WakeReach, park2 = (WakeReach + 10f) * (WakeReach + 10f), far = RockReach + DrawAgain, far2 = far * far;
            int n = Mathf.Min(rocks.Count, 400);
            for (int k = 0; k < n; k++)
            {
                realAt = (realAt + 1) % rocks.Count;
                var s = rocks[realAt];
                if (!s.done || s.outcrop || s.gone) continue;
                var b = s.real;
                if (b == null)
                {
                    // (made real and gone since: scooped into a bucket, sold, lost off the map)
                    if (!ReferenceEquals(b, null)) { s.gone = true; s.real = null; s.moved = true; }
                    continue;
                }
                if (b.Held || b.NetHeldThere) continue;
                Vector3 p = b.transform.position; float d2 = float.MaxValue;
                foreach (var c in centres) { float dx = p.x - c.x, dz = p.z - c.z; d2 = Mathf.Min(d2, dx * dx + dz * dz); }
                if (b.NetMine && !b.embedded)
                {
                    if (d2 < wake2) b.Unpark();
                    else if (d2 > park2 && b.AtRest) b.Park();
                }
                if (Retiring && d2 > far2 && !b.NetBusy && (b.Parked || b.embedded || !b.NetMine || b.AtRest)) Retire(s);
            }
        }

        static void Retire(Spot s)
        {
            var b = s.real;
            if (b == null || s.look == null) return;
            Vector3 p = b.PoseP; Quaternion q = b.PoseQ;
            if ((p - s.look.position).sqrMagnitude > 1e-6f || Quaternion.Angle(q, s.look.rotation) > 0.05f) s.look.SetPositionAndRotation(p, q);
            s.moved = (p - s.p0).sqrMagnitude > 1e-4f || Quaternion.Angle(q, s.q0) > 0.5f;
            if (!b.embedded) s.freed = true;
            s.p = p;
            b.Retire();
            s.real = null;
            s.done = false;
            NatureBatcher.Show(s.t);
            RocksRetired++;
        }

        /// <summary>A friend's game sent country rock `b` (numbered below zero): its scenery goes here too.</summary>
        public static void RockShown(Boulder b)
        {
            if (b == null) return;
            int i = -b.NetId - 1;
            if (!List() || i < 0 || i >= rocks.Count) return;
            var s = rocks[i];
            s.real = b; s.gone = false;
            if (s.done) return;
            s.done = true;
            if (s.t != null) { NatureBatcher.Hide(s.t); NatureBatcher.RebuildDirty(); }
        }

        /// <summary>The look of country rock `id` (for one a friend's game sent).</summary>
        static (Mesh mesh, Material[] mats, Vector3 p, Quaternion q, Vector3 scale)? RockLook(int id)
        {
            int i = -id - 1;
            if (!List() || i < 0 || i >= rocks.Count || rocks[i].look == null) return null;
            var l = rocks[i].look;
            var mf = l.GetComponent<MeshFilter>(); var mr = l.GetComponent<MeshRenderer>();
            if (mf == null || mf.sharedMesh == null) return null;
            return (mf.sharedMesh, mr != null ? mr.sharedMaterials : null, l.position, l.rotation, l.lossyScale);
        }

        /// <summary>Every rock's gone (a friend's game's rocks coming): the country's are drawn again till you come near, where the
        /// host's game said they lie (it sends that first: Read).</summary>
        public static void ResetRocks()
        {
            foreach (var s in rocks)
            {
                s.real = null;
                if (s.done) { s.done = false; if (s.t != null && !s.gone) NatureBatcher.Show(s.t); }
            }
            NatureBatcher.RebuildDirty();
        }

        /// <summary>A friend's game says country rock `id` is gone (scooped up, sold): gone here too, real or drawn.</summary>
        public static void RockGone(int id)
        {
            int i = -id - 1;
            if (!List() || i < 0 || i >= rocks.Count) return;
            var s = rocks[i];
            s.gone = true; s.done = true; s.real = null;
            if (s.t != null) { NatureBatcher.Hide(s.t); NatureBatcher.RebuildDirty(); }
        }

        // ------------------------------------------------------------------ where they've been moved to (saves, a friend joining)

        struct Moved { public int i; public byte f; public Vector3 p; public Quaternion q; }
        static readonly List<Moved> book = new();
        static bool bookDue;

        /// <summary>The country rocks moved, loosened or gone: (number, 1 loose | 2 gone, where, which way). Real ones where they are now.</summary>
        static List<Moved> Book()
        {
            var l = new List<Moved>();
            for (int i = 0; i < rocks.Count; i++)
            {
                var s = rocks[i];
                bool gone = s.gone || s.done && !s.outcrop && s.real == null && !ReferenceEquals(s.real, null);
                bool freed = s.freed || s.real != null && !s.real.embedded;
                Vector3 p = s.real != null ? s.real.PoseP : s.look != null ? s.look.position : s.p0;
                Quaternion q = s.real != null ? s.real.PoseQ : s.look != null ? s.look.rotation : s.q0;
                bool moved = s.moved || (p - s.p0).sqrMagnitude > 1e-4f || Quaternion.Angle(q, s.q0) > 0.5f;
                if (!gone && !freed && !moved) continue;
                l.Add(new Moved { i = i, f = (byte)((freed ? 1 : 0) | (gone ? 2 : 0)), p = p, q = q });
            }
            return l;
        }

        public static void Write(System.IO.BinaryWriter w)
        {
            var l = List() ? Book() : new List<Moved>(book);
            w.Write(l.Count);
            foreach (var m in l)
            {
                w.Write(m.i); w.Write(m.f);
                w.Write(m.p.x); w.Write(m.p.y); w.Write(m.p.z);
                w.Write(m.q.x); w.Write(m.q.y); w.Write(m.q.z); w.Write(m.q.w);
            }
        }

        /// <summary>A save loading, or the host's game saying where its country rocks are: they're put there (the real ones near you
        /// are made again from it).</summary>
        public static void Read(System.IO.BinaryReader r)
        {
            book.Clear();
            int n = r.ReadInt32();
            for (int k = 0; k < n; k++)
            {
                var m = new Moved { i = r.ReadInt32(), f = r.ReadByte() };
                m.p = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                m.q = new Quaternion(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                book.Add(m);
            }
            bookDue = true;
            if (listedVersion == NatureBatcher.Version && rocks.Count > 0) ApplyBook();
        }

        /// <summary>Nothing moved (a new game).</summary>
        public static void ClearBook() { book.Clear(); bookDue = true; if (listedVersion == NatureBatcher.Version && rocks.Count > 0) ApplyBook(); }

        static void ApplyBook()
        {
            if (!bookDue) return;
            bookDue = false;
            // (all as they first lay, then each moved one where it was left)
            foreach (var s in rocks)
            {
                if (s.real != null) { s.real.Retire(); }
                s.real = null;
                if (s.look != null && (s.moved || s.gone)) s.look.SetPositionAndRotation(s.p0, s.q0);
                if (s.look != null) s.p = s.p0;
                bool was = s.done || s.gone || s.moved;
                s.done = s.gone = s.moved = s.freed = false;
                if (was && s.t != null) NatureBatcher.Show(s.t);
            }
            foreach (var m in book)
            {
                if (m.i < 0 || m.i >= rocks.Count) continue;
                var s = rocks[m.i];
                if (s.look == null) continue;
                s.freed = (m.f & 1) != 0; s.gone = (m.f & 2) != 0;
                s.look.SetPositionAndRotation(m.p, m.q);
                s.moved = (m.p - s.p0).sqrMagnitude > 1e-4f || Quaternion.Angle(m.q, s.q0) > 0.5f;
                s.p = m.p;
                if (s.t != null) { if (s.gone) { s.done = true; NatureBatcher.Hide(s.t); } else NatureBatcher.Show(s.t); }
            }
            book.Clear();
            NatureBatcher.RebuildDirty();
        }
    }
}
