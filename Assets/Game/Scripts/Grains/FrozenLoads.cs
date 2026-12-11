using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace FPSBase.Grains
{
    /// <summary>
    /// (Dec 7 2026, "after driving for a second the load turns from normal to this ... and shrinks") a container's load that left the
    /// grain window (a loaded truck driven off): its clods drawn just where they lay in it, riding with it, instead of the old striped
    /// heap. The load is still kept as a count (GrainTool.Banked); this is only how it's shown until the grains are made again.
    /// </summary>
    public static class FrozenLoads
    {
        public struct Pt { public Vector3 l; public byte soil; public Matrix4x4 look; }
        class Entry { public Transform follow; public List<Pt> pts; }
        static readonly Dictionary<Object, Entry> all = new();
        static readonly List<Object> dead = new();
        static Material[] mats;
        static readonly List<Matrix4x4>[] lists = { new(), new(), new(), new() };
        static readonly Matrix4x4[] batch = new Matrix4x4[1023];
        static GameObject drawer;

        /// <summary>Show `pts` (in `follow`'s frame; looks turned to it) for `owner` until Clear.</summary>
        public static void Set(Object owner, Transform follow, List<Pt> pts)
        {
            if (owner == null || follow == null || pts == null || pts.Count == 0) { Clear(owner); return; }
            all[owner] = new Entry { follow = follow, pts = pts };
            if (drawer == null) { drawer = new GameObject("Frozen loads"); Object.DontDestroyOnLoad(drawer); drawer.AddComponent<FrozenLoadsDraw>(); }
        }
        public static void Clear(Object owner) { if (owner != null) all.Remove(owner); }
        public static bool Has(Object owner) => owner != null && all.ContainsKey(owner);
        public static int Count(Object owner) => owner != null && all.TryGetValue(owner, out var e) ? e.pts.Count : 0;
        /// <summary>(tests) the middles of `owner`'s clods in the world, where they're drawn now.</summary>
        public static void Points(Object owner, List<Vector3> into)
        {
            if (owner == null || !all.TryGetValue(owner, out var e) || e.follow == null) return;
            float drop = GrainSim.DrawDropM;
            foreach (var pt in e.pts) into.Add(e.follow.TransformPoint(pt.l) + Vector3.up * drop);
        }

        internal static void Draw()
        {
            if (all.Count == 0) return;
            if (mats == null)
            {
                mats = new Material[4];
                int[] clodCat = { 0, 2, 1, 3 }; // (as GrainSim: topsoil, clay, sand, gravel -> the clods' dirt, clay, sand, gravel)
                for (int i = 0; i < 4; i++) { var cm = Mining.DirtGrains.ClodMaterial(clodCat[i]); if (cm != null) mats[i] = new Material(cm) { enableInstancing = true }; }
            }
            var mesh = Mining.DirtGrains.ClodMesh;
            if (mesh == null) return;
            foreach (var l in lists) l.Clear();
            dead.Clear();
            Vector3 lo = new Vector3(1e9f, 1e9f, 1e9f), hi = -lo;
            float drop = GrainSim.DrawDropM;
            foreach (var kv in all)
            {
                var e = kv.Value;
                if (kv.Key == null || e.follow == null) { dead.Add(kv.Key); continue; }
                if (!e.follow.gameObject.activeInHierarchy) continue;
                var R = Matrix4x4.Rotate(e.follow.rotation);
                foreach (var pt in e.pts)
                {
                    Vector3 w = e.follow.TransformPoint(pt.l);
                    var m = R * pt.look; m.m03 = w.x; m.m13 = w.y + drop; m.m23 = w.z;
                    lists[pt.soil & 3].Add(m);
                    lo = Vector3.Min(lo, w); hi = Vector3.Max(hi, w);
                }
            }
            foreach (var d in dead) all.Remove(d);
            if (hi.x < lo.x) return;
            var bb = new Bounds(); bb.SetMinMax(lo - Vector3.one, hi + Vector3.one);
            for (int k = 0; k < 4; k++)
            {
                var l = lists[k];
                if (l.Count == 0 || mats[k] == null) continue;
                var rp = new RenderParams(mats[k]) { shadowCastingMode = ShadowCastingMode.On, receiveShadows = true, worldBounds = bb };
                for (int s = 0; s < l.Count; s += batch.Length)
                {
                    int c = Mathf.Min(batch.Length, l.Count - s);
                    l.CopyTo(s, batch, 0, c);
                    Graphics.RenderMeshInstanced(rp, mesh, 0, batch, c);
                }
            }
        }
    }

    /// <summary>Draws the frozen loads every frame.</summary>
    public class FrozenLoadsDraw : MonoBehaviour
    {
        void LateUpdate() => FrozenLoads.Draw();
    }
}
