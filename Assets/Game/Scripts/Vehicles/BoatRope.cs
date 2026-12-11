using FPSBase.World;
using UnityEngine;
using UnityEngine.Rendering;

namespace FPSBase.Vehicles
{
    /// <summary>
    /// (Dec 10 2026, "a short rope that floats on the water and has physics") The yellow bow rope from the trailer's winch post to
    /// the jetboat's bow eye, while it's tied: a string of points that hang, swing and fall slack, float on the water's top
    /// (it's floating rope) and drift with the current, pulled straight when the boat's at the end of it. What holds the boat
    /// is the trailer's (BoatTrailer); this is the rope you see, on every player's game.
    /// </summary>
    public class BoatRope : MonoBehaviour
    {
        const int N = 18;
        const float Radius = 0.012f;
        readonly Vector3[] p = new Vector3[N], was = new Vector3[N];
        bool has;
        JetBoat boat;
        Mesh mesh;
        static Material mat;
        readonly Vector3[] verts = new Vector3[N * Sides];
        const int Sides = 5;
        int[] tris;
        static readonly RaycastHit[] hits = new RaycastHit[8];

        /// <summary>(tests) how many of its points are floating on the water's top right now, and how far apart the ends are.</summary>
        public int Floating { get; private set; }
        public bool Shown { get; private set; }
        public Vector3 Point(int i) => p[Mathf.Clamp(i, 0, N - 1)];

        void Awake() => boat = GetComponent<JetBoat>();

        void LateUpdate()
        {
            var to = boat != null ? boat.RopeTo : null;
            Shown = to != null && !boat.RidingTrailer;
            if (!Shown) { has = false; Floating = 0; return; }
            Vector3 a = to.RopeAnchor(boat), e = boat.BowEye;
            float L = Mathf.Max(boat.RopeLength, 0.05f);
            if (!has || (p[0] - a).sqrMagnitude > 25f || (p[N - 1] - e).sqrMagnitude > 25f)
            {
                for (int i = 0; i < N; i++) { float t = i / (N - 1f); p[i] = was[i] = Vector3.Lerp(a, e, t) + Vector3.down * Mathf.Sin(t * Mathf.PI) * L * 0.2f; }
                has = true;
            }
            float dt = Mathf.Clamp(Time.deltaTime, 0.001f, 1f / 30f);
            float seg = L / (N - 1);
            int floating = 0;
            for (int i = 1; i < N - 1; i++)
            {
                Vector3 v = (p[i] - was[i]) * 0.985f;
                was[i] = p[i];
                p[i] += v + Physics.gravity * dt * dt;
                // floating rope: lies on the water's top and goes with it
                if (JetBoat.WaterTop(p[i], out float top) && p[i].y < top + 0.01f)
                {
                    Vector3 f = RiverWater.FlowAt(p[i]); f.y = 0f;
                    p[i].y = Mathf.Lerp(p[i].y, top + 0.01f, 0.6f);
                    p[i] += f * dt * 0.8f;
                    was[i] = Vector3.Lerp(was[i], p[i], 0.25f); // (the water slows it)
                    floating++;
                }
            }
            for (int it = 0; it < 14; it++)
            {
                p[0] = a; p[N - 1] = e;
                for (int i = 0; i + 1 < N; i++)
                {
                    Vector3 d = p[i + 1] - p[i];
                    float l = d.magnitude;
                    if (l < 1e-5f || l <= seg) continue; // (a rope only pulls)
                    Vector3 c = d * ((l - seg) / l * 0.5f);
                    if (i > 0) p[i] += c; else p[i + 1] -= c;
                    if (i + 1 < N - 1) p[i + 1] -= c; else p[i] += c;
                }
            }
            p[0] = a; p[N - 1] = e;
            // (it doesn't hang through the ground or the trailer's bunks)
            for (int i = 1; i < N - 1; i++)
            {
                int n = Physics.RaycastNonAlloc(p[i] + Vector3.up * 0.25f, Vector3.down, hits, 0.25f + Radius, ~0, QueryTriggerInteraction.Ignore);
                float y = p[i].y;
                for (int h = 0; h < n; h++)
                    if (hits[h].collider.attachedRigidbody == null || hits[h].collider.attachedRigidbody.gameObject != boat.gameObject) // (not its own boat: it drapes off the bow)
                        y = Mathf.Max(y, hits[h].point.y + Radius);
                p[i].y = y;
            }
            Floating = floating;
            Draw();
        }

        void Draw()
        {
            var cam = FPSBase.Mining.TuftRenderer.ActiveCamera();
            if (cam == null || (cam.transform.position - p[0]).sqrMagnitude > 160f * 160f) return;
            if (mat == null)
            {
                mat = new Material(Shader.Find("HDRP/Lit")) { name = "Bow rope" };
                mat.SetColor("_BaseColor", new Color(0.95f, 0.78f, 0.12f)); mat.SetFloat("_Smoothness", 0.35f);
                mat.SetFloat("_DoubleSidedEnable", 1f);
                try { UnityEngine.Rendering.HighDefinition.HDMaterial.ValidateMaterial(mat); } catch { }
            }
            if (mesh == null)
            {
                mesh = new Mesh { name = "Bow rope" }; mesh.MarkDynamic();
                tris = new int[(N - 1) * Sides * 6];
                int k = 0;
                for (int i = 0; i + 1 < N; i++)
                    for (int j = 0; j < Sides; j++)
                    {
                        int a0 = i * Sides + j, a1 = i * Sides + (j + 1) % Sides, b0 = a0 + Sides, b1 = a1 + Sides;
                        tris[k++] = a0; tris[k++] = b0; tris[k++] = a1; tris[k++] = a1; tris[k++] = b0; tris[k++] = b1;
                    }
            }
            for (int i = 0; i < N; i++)
            {
                Vector3 d = (i + 1 < N ? p[i + 1] : p[i]) - (i > 0 ? p[i - 1] : p[i]);
                if (d.sqrMagnitude < 1e-8f) d = Vector3.forward;
                d.Normalize();
                Vector3 u = Vector3.Cross(d, Mathf.Abs(d.y) < 0.9f ? Vector3.up : Vector3.right).normalized, w = Vector3.Cross(d, u);
                for (int j = 0; j < Sides; j++)
                {
                    float an = j * Mathf.PI * 2f / Sides;
                    verts[i * Sides + j] = p[i] + (u * Mathf.Cos(an) + w * Mathf.Sin(an)) * Radius;
                }
            }
            mesh.vertices = verts;
            if (mesh.GetIndexCount(0) == 0) mesh.triangles = tris;
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            Graphics.RenderMesh(new RenderParams(mat) { shadowCastingMode = ShadowCastingMode.On, worldBounds = mesh.bounds }, mesh, 0, Matrix4x4.identity);
        }

        void OnDestroy() { if (mesh != null) Destroy(mesh); }
    }
}
