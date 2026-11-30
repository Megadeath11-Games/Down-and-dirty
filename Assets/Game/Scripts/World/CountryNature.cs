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

        class Spot { public Transform t; public Vector3 p; public bool pine; public float s, yaw; public bool done; }
        static readonly List<Spot> trees = new List<Spot>(), rocks = new List<Spot>();
        static int listedVersion = -1;
        float timer;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AtLoad()
        {
            if (DigSite.Instance == null) return;
            trees.Clear(); rocks.Clear(); listedVersion = -1;
            Boulder.CountryShown = RockShown; Boulder.CountryCleared = ResetRocks;
            new GameObject("Country Nature").AddComponent<CountryNature>();
        }

        /// <summary>The map's scenery trees and rocks, in an order that's the same on every game (by where they stand).</summary>
        static bool List()
        {
            if (listedVersion == NatureBatcher.Version) return trees.Count + rocks.Count > 0;
            var root = GameObject.Find("Nature");
            if (root == null || NatureBatcher.Version == 0) return false;
            // (a new map: the old one's real trees and rocks go with it)
            foreach (var s in trees) if (s.done) DropTree(s);
            foreach (var s in rocks) if (s.done) DropRock(s);
            trees.Clear(); rocks.Clear();
            foreach (Transform t in root.transform)
            {
                if (t == null || KnockTree.Claims(t)) continue;
                bool tree = t.name == "Pine" || t.name == "Tree", rock = t.name == "Boulder";
                if (!tree && !rock) continue;
                if (!t.gameObject.activeSelf) continue;
                var s = new Spot { t = t, p = t.position, pine = t.name == "Pine", s = t.localScale.x, yaw = t.eulerAngles.y };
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
            return true;
        }

        static readonly List<Vector3> centres = new List<Vector3>();
        void Update()
        {
            if ((timer -= Time.unscaledDeltaTime) > 0f) return;
            timer = 0.5f;
            if (!On || !WorldGen.Generated) return;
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
            // (Nov 29 2026) a few at a time, back again in a tenth of a second while there's more: driving fast, 16 trees and 24 rocks
            // and the scenery tiles merged again without them, all in one frame, was a stutter of its own
            int treeCap = Spread ? 3 : 16, allCap = Spread ? 6 : 24; bool more = false;
            for (int i = 0; i < trees.Count; i++) if (!trees[i].done && trees[i].t != null && Near(trees[i].p)) { if (made >= treeCap) { more = true; break; } MakeTree(i); made++; }
            for (int i = 0; i < rocks.Count; i++) if (!rocks[i].done && rocks[i].t != null && Near(rocks[i].p)) { if (made >= allCap) { more = true; break; } MakeRock(i); made++; }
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

        static void MakeRock(int i)
        {
            var s = rocks[i];
            s.done = true;
            var mr = s.t.GetComponentInChildren<MeshRenderer>(true);
            Bounds b = mr != null ? mr.bounds : new Bounds(s.p, Vector3.one);
            if (mr != null && !mr.enabled) { var mf = mr.GetComponent<MeshFilter>(); if (mf != null && mf.sharedMesh != null) b = TransformBounds(mr.transform, mf.sharedMesh.bounds); }
            float r = Mathf.Max(0.2f, Mathf.Min(b.extents.x, b.extents.z));
            if (r > MaxRockRadius) return;   // (an outcrop: it stays as it is)
            Vector3 squash = new Vector3(b.extents.x / r, Mathf.Clamp(b.extents.y / r, 0.5f, 1.2f), b.extents.z / r);
            var rock = Boulder.Country(-(i + 1), new Vector3(b.center.x, b.min.y + b.extents.y * 0.85f, b.center.z), Quaternion.Euler(0f, s.yaw, 0f), r, squash, i & 3);
            if (rock == null) { s.done = false; return; }
            NatureBatcher.Hide(s.t);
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
            s.done = false;
            if (s.t != null) NatureBatcher.Show(s.t);
        }

        /// <summary>A friend's game sent country rock `id` (below zero): its scenery goes here too.</summary>
        public static void RockShown(int id)
        {
            int i = -id - 1;
            if (!List() || i < 0 || i >= rocks.Count) return;
            var s = rocks[i]; if (s.done) return;
            s.done = true;
            if (s.t != null) { NatureBatcher.Hide(s.t); NatureBatcher.RebuildDirty(); }
        }

        /// <summary>Every rock's gone (a friend's game's rocks coming): the country's are scenery again till you come near.</summary>
        public static void ResetRocks()
        {
            foreach (var s in rocks) if (s.done) DropRock(s);
            NatureBatcher.RebuildDirty();
        }
    }
}
