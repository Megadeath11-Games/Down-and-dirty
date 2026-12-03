using System.Collections.Generic;
using FPSBase.Grains;
using UnityEngine;

namespace FPSBase.Vehicles
{
    /// <summary>
    /// (Dec 2026, "the hitbox isent correct because the back of the bucket always appears empty") How well the bucket's steel for
    /// the clods (the boxes they collide with) matches the bucket as it's drawn: steel where nothing is drawn keeps the load off
    /// the back of the bucket, drawn steel with no box lets it fall through. For the tests, and to draw the boxes over the bucket.
    /// </summary>
    public partial class MiniExcavator
    {
        List<GrainTool.Box> gSteelBoxes;
        public struct SteelFit
        {
            /// <summary>Boxes; points sampled off the drawn bucket; litres of steel in all; litres of it more than 4 cm from anything drawn.</summary>
            public int boxes, meshPts; public float steelL, phantomL;
            /// <summary>Share of the drawn bucket's points more than 5 cm outside any box; how deep the drawn surface lies inside the boxes, on average and at most (m).</summary>
            public float uncovered, deepMean, deepMax;
        }

        /// <summary>The boxes, worked out afresh (in the tool's frame).</summary>
        public List<GrainTool.Box> GrainSteelBoxes() { GrainBoxes(); return gSteelBoxes; }
        /// <summary>Which way the bucket's mouth faces, in the world.</summary>
        public Vector3 GrainMouthWorld => bucketPivot.rotation * (gFrame * Vector3.down);
        public void GrainSteelWorld(GrainTool.Box b, out Vector3 pos, out Quaternion rot, out Vector3 size)
        { pos = bucketPivot.position + bucketPivot.rotation * (gFrame * b.c); rot = bucketPivot.rotation * gFrame * b.q; size = b.h * 2f; }

        /// <summary>(tests) Points off the bucket as it's drawn, in the tool's frame; w = 1 for the ones left out as the hinge ears.</summary>
        public List<Vector4> GrainBucketPoints(float step)
        {
            GrainBoxes();
            var inv = Quaternion.Inverse(gFrame); var toLocal = bucketPivot.worldToLocalMatrix; var ear = bucketPivot.Find("BucketEar"); var outp = new List<Vector4>();
            SampleMeshes(bucketPivot, t => (bucketLoadVisual != null && t.IsChildOf(bucketLoadVisual)) || t.name.Contains("Load") || t.name.Contains("dirt"), step, 400000, (w, t) =>
            {
                Vector3 l = inv * Vector3.Scale(gScale, toLocal.MultiplyPoint3x4(w)); float e = 0f;
                if (ear != null && !(t.parent == bucketPivot && t.name == "Mesh"))
                {
                    Vector3 a = bucketPivot.position, d = ear.position - a; float L = d.magnitude;
                    float u = Mathf.Clamp01(Vector3.Dot(w - a, d) / Mathf.Max(1e-6f, d.sqrMagnitude));
                    Vector3 off = w - (a + d * u);
                    float across = Mathf.Abs(Vector3.Dot(off, bucketPivot.right));
                    if (across < 0.55f * L && (off - bucketPivot.right * Vector3.Dot(off, bucketPivot.right)).magnitude < 0.6f * L) e = 1f;
                }
                outp.Add(new Vector4(l.x, l.y, l.z, e));
            });
            return outp;
        }

        /// <summary>(tests) The bucket's triangles as drawn, in the tool's frame: nine numbers and the mesh's number a line; lines starting # say what each mesh is.</summary>
        public List<string> GrainBucketTris()
        {
            GrainBoxes();
            var inv = Quaternion.Inverse(gFrame); var toLocal = bucketPivot.worldToLocalMatrix; var outp = new List<string>(); int mi = 0;
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            Vector3 tipT = inv * Vector3.Scale(gScale, toLocal.MultiplyPoint3x4(bucketTip.position));
            outp.Add($"# tip {tipT.x.ToString("0.0000", ci)} {tipT.y.ToString("0.0000", ci)} {tipT.z.ToString("0.0000", ci)} rockBox {(rockBox != null)} loadVisual {(bucketLoadVisual != null)} dumpAngle {dumpAngle.ToString("0.0", ci)} bucketRange {bucketRange.x.ToString("0.0", ci)} {bucketRange.y.ToString("0.0", ci)} capacity {bucketCapacity.ToString("0.000", ci)} size {sizeScale.ToString("0.00", ci)} boxes {(gSteelBoxes != null ? gSteelBoxes.Count : 0)}");
            foreach (var mf in bucketPivot.GetComponentsInChildren<MeshFilter>(true))
            {
                var t = mf.transform;
                if ((bucketLoadVisual != null && t.IsChildOf(bucketLoadVisual)) || t.name.Contains("Load") || t.name.Contains("dirt")) continue;
                var mesh = mf.sharedMesh; if (mesh == null) continue;
                outp.Add($"# mesh {mi} '{t.name}' in '{(t.parent != null ? t.parent.name : "")}' active {mf.gameObject.activeInHierarchy} readable {mesh.isReadable} verts {mesh.vertexCount}");
                if (mesh.isReadable)
                {
                    var m = t.localToWorldMatrix; var v = mesh.vertices; var tr = mesh.triangles; var sb = new System.Text.StringBuilder();
                    for (int i = 0; i + 2 < tr.Length; i += 3)
                    {
                        sb.Clear();
                        for (int k = 0; k < 3; k++) { Vector3 p = inv * Vector3.Scale(gScale, toLocal.MultiplyPoint3x4(m.MultiplyPoint3x4(v[tr[i + k]]))); sb.Append(p.x.ToString("0.0000", ci)).Append(',').Append(p.y.ToString("0.0000", ci)).Append(',').Append(p.z.ToString("0.0000", ci)).Append(','); }
                        sb.Append(mi); outp.Add(sb.ToString());
                    }
                }
                mi++;
            }
            return outp;
        }

        public SteelFit GrainSteelFit()
        {
            var f = new SteelFit(); var boxes = GrainSteelBoxes();
            if (boxes == null || boxes.Count == 0) return f;
            f.boxes = boxes.Count;
            var inv = Quaternion.Inverse(gFrame); var toLocal = bucketPivot.worldToLocalMatrix;
            var mp = new List<Vector3>();
            SampleMeshes(bucketPivot, t => (bucketLoadVisual != null && t.IsChildOf(bucketLoadVisual)) || t.name.Contains("Load") || t.name.Contains("dirt"), 0.025f, 120000,
                (w, t) => mp.Add(inv * Vector3.Scale(gScale, toLocal.MultiplyPoint3x4(w))));
            f.meshPts = mp.Count; if (mp.Count == 0) return f;
            var binv = new Quaternion[boxes.Count]; for (int i = 0; i < boxes.Count; i++) binv[i] = Quaternion.Inverse(boxes[i].q);
            float Steel(Vector3 pt)
            {
                float m = 9f;
                for (int i = 0; i < boxes.Count; i++)
                {
                    Vector3 l = binv[i] * (pt - boxes[i].c); Vector3 d = new Vector3(Mathf.Abs(l.x), Mathf.Abs(l.y), Mathf.Abs(l.z)) - boxes[i].h;
                    float sd = Vector3.Max(d, Vector3.zero).magnitude + Mathf.Min(Mathf.Max(d.x, Mathf.Max(d.y, d.z)), 0f);
                    if (sd < m) m = sd;
                }
                return m;
            }
            int un = 0; float deep = 0f;
            var bb = new Bounds(mp[0], Vector3.zero);
            const float hc = 0.04f; var near = new HashSet<long>();
            long Key(int x, int y, int z) => ((long)x * 73856093L) ^ ((long)y * 19349663L) ^ ((long)z * 83492791L);
            foreach (var p in mp)
            {
                bb.Encapsulate(p);
                float d = Steel(p); if (d > 0.05f) un++; if (d < 0f) { deep += -d; f.deepMax = Mathf.Max(f.deepMax, -d); }
                near.Add(Key(Mathf.FloorToInt(p.x / hc), Mathf.FloorToInt(p.y / hc), Mathf.FloorToInt(p.z / hc)));
            }
            f.uncovered = un / (float)mp.Count; f.deepMean = deep / mp.Count;
            foreach (var bx in boxes) bb.Encapsulate(new Bounds(bx.c, Vector3.one * (2f * bx.h.magnitude)));
            float g = Mathf.Max(0.03f, Mathf.Max(bb.size.x, Mathf.Max(bb.size.y, bb.size.z)) / 55f), cellL = g * g * g * 1000f;   // (a big bucket on a coarser grid: the 100 t took four minutes)
            for (float x = bb.min.x; x <= bb.max.x; x += g)
                for (float y = bb.min.y; y <= bb.max.y; y += g)
                    for (float z = bb.min.z; z <= bb.max.z; z += g)
                    {
                        var p = new Vector3(x, y, z);
                        if (Steel(p) >= 0f) continue;
                        f.steelL += cellL;
                        int ix = Mathf.FloorToInt(x / hc), iy = Mathf.FloorToInt(y / hc), iz = Mathf.FloorToInt(z / hc); bool hit = false;
                        for (int a = -1; a <= 1 && !hit; a++) for (int b = -1; b <= 1 && !hit; b++) for (int c = -1; c <= 1 && !hit; c++) hit = near.Contains(Key(ix + a, iy + b, iz + c));
                        if (!hit) f.phantomL += cellL;
                    }
            return f;
        }
    }
}
