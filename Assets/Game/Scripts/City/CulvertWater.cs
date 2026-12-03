using System.Collections.Generic;
using FPSBase.World;
using UnityEngine;
using UnityEngine.Rendering;

namespace FPSBase.City
{
    /// <summary>
    /// (Dec 2 2026, "make them hollow so i can see the water actually flowing through it") The water you see inside a culvert pipe
    /// section while its culvert carries water: a surface across the bore at the depth that much water runs at in a pipe that size
    /// and slope (or higher, where the water below the outlet stands up in it), the wet end of it seen at the culvert's two open ends,
    /// a little fall where it pours out of the low end into lower water, and bits on the top going along with the current (the way the
    /// creek shows which way it runs). Nothing in a dry pipe, one that isn't laid in a culvert, or one far off. Added to every pipe
    /// section by ConcreteBlock; it looks again four times a second and only makes its mesh again when the water's level has changed.
    /// </summary>
    public class CulvertWater : MonoBehaviour
    {
        /// <summary>Closer than this (m) to the camera the water in it is drawn.</summary>
        public const float DrawRange = 90f;
        /// <summary>Less than this going through (m3/s) and it's drawn dry.</summary>
        public const float MinFlow = 0.002f;
        const float Manning = 0.013f; // (smooth concrete)
        const int Flecks = 7;

        ConcreteBlock block;
        GameObject go; Mesh mesh;
        float timer;
        // what's drawn: the water's depth over the invert at each end (local -z, +z), which ends show the wet end, the fall's drop
        float d0 = -1f, d1 = -1f, drop = -1f; int capMask = -1, fallEnd; float flowSign;
        /// <summary>The water's depth drawn in it (m, the mean of its two ends; 0: dry, nothing drawn).</summary>
        public float Depth { get; private set; }
        /// <summary>How fast the water's drawn running through it (m/s) and the height it pours down out of the low end (m, 0 none).</summary>
        public float Speed { get; private set; }
        public float Fall { get; private set; }
        public bool Shown => go != null && go.activeSelf;
        /// <summary>(tests) times a section's water mesh was made.</summary>
        public static int Builds;

        static Material waterMat, fleckMat; static Mesh fleckMesh;
        readonly Vector3[] fleck = new Vector3[Flecks];
        readonly Matrix4x4[] fm = new Matrix4x4[Flecks];

        void Awake() { block = GetComponent<ConcreteBlock>(); }
        void OnDisable() { if (go != null) go.SetActive(false); Depth = 0f; Speed = 0f; Fall = 0f; d0 = d1 = -1f; }
        void OnDestroy() { if (mesh != null) Destroy(mesh); if (go != null) Destroy(go); }

        void Update()
        {
            if ((timer -= Time.deltaTime) <= 0f) { timer = 0.25f + Random.value * 0.05f; Look(); }
            if (Depth > 0f && go != null && go.activeSelf) DrawFlecks(Time.deltaTime);
        }

        void Hide()
        {
            if (go != null && go.activeSelf) go.SetActive(false);
            Depth = 0f; Speed = 0f; Fall = 0f; d0 = d1 = -1f;
        }

        /// <summary>The water in the pipe as it is now.</summary>
        void Look()
        {
            if (block == null || block.Info.pipe <= 0f) { Hide(); return; }
            var cam = Camera.main;
            if (cam != null && (cam.transform.position - transform.position).sqrMagnitude > DrawRange * DrawRange) { Hide(); return; }
            var run = Culvert.RunOf(block);
            if (run == null || !run.openA || !run.openB || Mathf.Abs(run.flow) < MinFlow) { Hide(); return; }
            float q = Mathf.Abs(run.flow), D = block.Info.pipe, ri = D * 0.5f, L = block.Size.z, cy = block.Size.y * 0.5f;
            float len = Mathf.Max(0.5f, Vector3.Distance(run.a, run.b));
            float slope = Mathf.Max(Mathf.Abs(run.a.y - run.b.y) / len, 0.002f);
            float yn = NormalDepth(q, D, slope);
            // the water below the outlet: standing higher than that, it backs up into the pipe (level)
            bool ab = run.flow > 0f;
            Vector3 outEnd = ab ? run.b : run.a, outDir = ab ? run.outB : run.outA, inEnd = ab ? run.a : run.b;
            float outInvert = outEnd.y - ri;
            float tail = outInvert - 2f;
            if (RiverWater.DepthAt(outEnd + outDir * 0.75f, out float td, out float tt) && td > 0.01f) tail = tt;
            else { var site = FPSBase.Mining.DigSite.At(outEnd + outDir * 0.75f); if (site != null && site.Contains(outEnd + outDir * 0.75f)) tail = site.SurfaceY(outEnd + outDir * 0.75f); }
            float Level(float z)
            {
                Vector3 inv = transform.TransformPoint(new Vector3(0f, cy - ri, z));
                return Mathf.Clamp(Mathf.Max(inv.y + yn, tail) - inv.y, 0.01f, D * 0.94f);
            }
            float e0 = Level(-L * 0.5f), e1 = Level(L * 0.5f);
            // which of its ends are the culvert's open ends (the wet end shown there), and which pours out
            Vector3 endM = transform.TransformPoint(new Vector3(0f, cy, -L * 0.5f)), endP = transform.TransformPoint(new Vector3(0f, cy, L * 0.5f));
            int caps = 0, fall = 0;
            foreach (var e in new[] { run.a, run.b })
            {
                if ((e - endM).sqrMagnitude < 0.3f * 0.3f) caps |= 1;
                if ((e - endP).sqrMagnitude < 0.3f * 0.3f) caps |= 2;
            }
            if ((outEnd - endM).sqrMagnitude < 0.3f * 0.3f) fall = -1;
            else if ((outEnd - endP).sqrMagnitude < 0.3f * 0.3f) fall = 1;
            float outLevel = fall < 0 ? e0 : e1;
            float dr = fall != 0 ? Mathf.Clamp(outInvert + outLevel - tail, 0f, 1.5f) : 0f;
            if (dr < 0.04f) { dr = 0f; fall = 0; }
            float area = Wet(Mathf.Clamp((e0 + e1) * 0.5f, 0.01f, D * 0.94f), D, out _);
            Speed = Mathf.Clamp(q / Mathf.Max(area, 1e-4f), 0.15f, 4f);
            // (which way it runs along this section: + along its own forward)
            float sign = Mathf.Sign(Vector3.Dot(transform.forward, (ab ? run.b - run.a : run.a - run.b)));
            Depth = (e0 + e1) * 0.5f; Fall = dr;
            bool rebuild = go == null || !go.activeSelf || Mathf.Abs(e0 - d0) > 0.01f || Mathf.Abs(e1 - d1) > 0.01f || caps != capMask || fall != fallEnd
                           || Mathf.Abs(dr - drop) > 0.03f || sign != flowSign;
            if (!rebuild) return;
            d0 = e0; d1 = e1; capMask = caps; fallEnd = fall; drop = dr; flowSign = sign;
            Build(ri, cy, L, e0, e1, caps, fall, dr);
            for (int i = 0; i < Flecks; i++) fleck[i] = new Vector3(Random.Range(-0.6f, 0.6f), 0f, Random.Range(-L * 0.5f, L * 0.5f));
        }

        /// <summary>The wet area and the wetted wall (m2, m) of a pipe D across running y deep.</summary>
        static float Wet(float y, float D, out float perim)
        {
            float th = 2f * Mathf.Acos(Mathf.Clamp(1f - 2f * y / D, -1f, 1f));
            perim = D * th * 0.5f;
            return D * D / 8f * (th - Mathf.Sin(th));
        }

        /// <summary>How deep `q` m3/s runs in a concrete pipe D across at this slope (Manning's formula), up to nearly full.</summary>
        public static float NormalDepth(float q, float D, float slope)
        {
            float Q(float y) { float a = Wet(y, D, out float p); return a <= 0f ? 0f : a * Mathf.Pow(a / p, 2f / 3f) * Mathf.Sqrt(slope) / Manning; }
            float lo = 0.002f, hi = D * 0.94f;
            if (Q(hi) <= q) return hi;
            for (int i = 0; i < 22; i++) { float m = 0.5f * (lo + hi); if (Q(m) < q) lo = m; else hi = m; }
            return 0.5f * (lo + hi);
        }

        readonly List<Vector3> v = new(); readonly List<int> t = new();
        void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 outward)
        {
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), outward) < 0f) (b, c) = (c, b);
            int i = v.Count; v.Add(a); v.Add(b); v.Add(c); t.Add(i); t.Add(i + 1); t.Add(i + 2);
        }

        void Build(float ri, float cy, float L, float e0, float e1, int caps, int fall, float dr)
        {
            Builds++;
            v.Clear(); t.Clear();
            float r = ri * 0.985f; // (a hair in from the bore's wall)
            float y0 = e0 - ri, y1 = e1 - ri;
            float h0 = Mathf.Sqrt(Mathf.Max(0f, r * r - y0 * y0)), h1 = Mathf.Sqrt(Mathf.Max(0f, r * r - y1 * y1));
            float za = -L * 0.5f, zb = L * 0.5f;
            // the top of the water, the width of the bore at that height, the whole length of the section
            Vector3 A = new Vector3(-h0, cy + y0, za), B = new Vector3(h0, cy + y0, za), C = new Vector3(h1, cy + y1, zb), Dd = new Vector3(-h1, cy + y1, zb);
            Tri(A, B, C, Vector3.up); Tri(A, C, Dd, Vector3.up);
            // the wet end at the culvert's open ends: the water filling the bottom of the bore
            for (int s = 0; s < 2; s++)
            {
                if ((caps & (1 << s)) == 0) continue;
                float y = s == 0 ? y0 : y1, z = s == 0 ? za : zb;
                Vector3 o = s == 0 ? Vector3.back : Vector3.forward;
                float al = Mathf.Acos(Mathf.Clamp(-y / r, -1f, 1f));
                const int n = 12;
                Vector3 mid = new Vector3(0f, cy + y, z);
                Vector3 Arc(int k) { float a = -al + 2f * al * k / n; return new Vector3(r * Mathf.Sin(a), cy - r * Mathf.Cos(a), z); }
                for (int k = 0; k < n; k++) Tri(mid, Arc(k), Arc(k + 1), o);
            }
            // pouring out of the low end into lower water: a sheet that leaves level and curves down
            if (fall != 0 && dr > 0f)
            {
                float y = fall < 0 ? y0 : y1, z = fall < 0 ? za : zb, hw = fall < 0 ? h0 : h1;
                float sp = Mathf.Clamp(Speed, 0.4f, 1.6f); // (it spreads and slows leaving the pipe: a short spout, not a long plank)
                const int n = 8;
                float tEnd = Mathf.Sqrt(2f * dr / 9.81f);
                Vector3 prevL = new Vector3(-hw, cy + y, z), prevR = new Vector3(hw, cy + y, z);
                for (int k = 1; k <= n; k++)
                {
                    float tt = tEnd * k / n, w = Mathf.Lerp(hw, hw * 0.55f, k / (float)n);
                    Vector3 c = new Vector3(0f, cy + y - 4.905f * tt * tt, z + fall * sp * tt);
                    Vector3 l = c + Vector3.left * w, rr = c + Vector3.right * w;
                    // (both sides: seen from above and from under the lip)
                    Vector3 up = Vector3.Cross(rr - l, c - (prevL + prevR) * 0.5f) * fall;
                    Tri(prevL, prevR, rr, up); Tri(prevL, rr, l, up);
                    Tri(prevL, prevR, rr, -up); Tri(prevL, rr, l, -up);
                    prevL = l; prevR = rr;
                }
            }
            if (go == null)
            {
                go = new GameObject("Culvert water");
                go.transform.SetParent(transform, false);
                mesh = new Mesh { name = "Culvert water" };
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = Mat(); mr.shadowCastingMode = ShadowCastingMode.Off;
            }
            go.SetActive(true);
            mesh.Clear();
            mesh.SetVertices(v); mesh.SetTriangles(t, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
        }

        /// <summary>The same water as the creek's (RiverWater): a little see-through, glassy.</summary>
        static Material Mat()
        {
            if (waterMat != null) return waterMat;
            waterMat = new Material(Shader.Find("HDRP/Lit")) { name = "Culvert water" };
            waterMat.SetColor("_BaseColor", new Color(0.13f, 0.3f, 0.34f, 0.72f)); waterMat.SetFloat("_Smoothness", 0.95f);
            waterMat.SetFloat("_SurfaceType", 1f); waterMat.SetFloat("_BlendMode", 0f); waterMat.SetFloat("_ZWrite", 0f);
            try { UnityEngine.Rendering.HighDefinition.HDMaterial.ValidateMaterial(waterMat); } catch { }
            return waterMat;
        }

        /// <summary>Bits on the top going along with the water (the same flecks the creek has).</summary>
        void DrawFlecks(float dt)
        {
            if (fleckMesh == null)
            {
                fleckMesh = new Mesh { name = "Culvert water fleck" };
                fleckMesh.SetVertices(new[] { new Vector3(-0.06f, 0f, -0.03f), new Vector3(0.05f, 0f, -0.04f), new Vector3(0.06f, 0f, 0.035f), new Vector3(-0.045f, 0f, 0.04f) });
                fleckMesh.SetTriangles(new[] { 0, 2, 1, 0, 3, 2 }, 0);
                fleckMesh.RecalculateNormals(); fleckMesh.RecalculateBounds();
                fleckMat = new Material(Shader.Find("HDRP/Lit")) { name = "Culvert water fleck", enableInstancing = true };
                fleckMat.SetColor("_BaseColor", new Color(0.62f, 0.68f, 0.64f)); fleckMat.SetFloat("_Smoothness", 0.3f);
            }
            float L = block.Size.z, cy = block.Size.y * 0.5f, ri = block.Info.pipe * 0.5f;
            float y0 = d0 - ri, y1 = d1 - ri;
            var m = transform.localToWorldMatrix;
            for (int i = 0; i < Flecks; i++)
            {
                var f = fleck[i];
                f.z += flowSign * Speed * dt;
                if (f.z > L * 0.5f) f.z -= L; else if (f.z < -L * 0.5f) f.z += L;
                fleck[i] = f;
                float k = Mathf.InverseLerp(-L * 0.5f, L * 0.5f, f.z), y = Mathf.Lerp(y0, y1, k);
                float hw = Mathf.Sqrt(Mathf.Max(0f, ri * ri - y * y)) * 0.8f;
                fm[i] = m * Matrix4x4.TRS(new Vector3(f.x * hw, cy + y + 0.004f, f.z), Quaternion.Euler(0f, i * 47f, 0f), Vector3.one);
            }
            var rp = new RenderParams(fleckMat) { shadowCastingMode = ShadowCastingMode.Off, receiveShadows = true };
            Graphics.RenderMeshInstanced(rp, fleckMesh, 0, fm, Flecks);
        }
    }
}
