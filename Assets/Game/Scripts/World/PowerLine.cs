using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace FPSBase.World
{
    /// <summary>
    /// (Nov 29 2026, "a way to put posts in the ground and the cables automatically connect if within range of the main power line that
    /// follows the paved highway") The poles the line truck sets. A pole within a span's reach (70 m, a long rural span) of the highway line,
    /// or of a pole that's wired already, is wired to the nearest of them on its own: three conductors off its cross arm, sagging like the
    /// highway's. Pull a pole out and the ones that hung off it go dead (and wire up again to anything else in reach).
    /// </summary>
    public static class PowerLine
    {
        public class Pole
        {
            public Vector3 at;           // where it stands (the ground at its foot)
            public int parent = -2;      // -2 dead, -1 the highway line, else the pole it hangs off
            public Vector3 hw;           // the highway pole it's wired to (parent -1)
            public Vector3 arm = Vector3.right;
            public GameObject go, wires;
            public bool Live => parent != -2;
            public Vector3 Wire(float ax) => at + Vector3.up * WireY + arm * ax;
        }

        public static readonly List<Pole> Poles = new();
        /// <summary>The longest span: a pole farther than this from a live one stays dead.</summary>
        public const float Reach = 70f;
        /// <summary>A 40 ft (12.2 m) class 4 pole set 1.83 m (6 ft) deep: 10.4 m stands out of the ground.</summary>
        public const float PoleLength = 12.2f, SetDepth = 1.83f, Above = PoleLength - SetDepth, ArmY = 9.9f, WireY = 10.1f;
        /// <summary>The highway poles' wire height (WorldGen.BuildRoadAndPower) and their arm's spread.</summary>
        const float HwWireY = 10.7f, Spread = 1.1f;
        public static int Live { get { int n = 0; foreach (var p in Poles) if (p.Live) n++; return n; } }
        /// <summary>Bumped on every change (the line trucks send the poles to friends when it moves).</summary>
        public static int Stamp { get; private set; }

        static Material wood, wireMat, glassMat;
        static Transform root;

        static Material Mat(ref Material m, Color c, float smooth)
        {
            if (m != null) return m;
            var sh = Shader.Find("HDRP/Lit") ?? Shader.Find("Standard");
            m = new Material(sh) { color = c };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            return m;
        }

        /// <summary>Set a pole at `at` (its foot, on the ground). Returns it; it's wired up if it's in reach of a live line.</summary>
        public static Pole Add(Vector3 at)
        {
            var p = new Pole { at = at };
            Poles.Add(p);
            Rewire();
            return p;
        }

        /// <summary>Pull the nearest pole within `radius` of `near` out. False if there's none.</summary>
        public static bool RemoveNear(Vector3 near, float radius)
        {
            int best = Nearest(near, radius);
            if (best < 0) return false;
            Kill(Poles[best]);
            Poles.RemoveAt(best);
            Rewire();
            return true;
        }

        public static int Nearest(Vector3 near, float radius)
        {
            int best = -1; float bd = radius * radius;
            for (int i = 0; i < Poles.Count; i++)
            {
                Vector3 d = Poles[i].at - near; d.y = 0f;
                if (d.sqrMagnitude < bd) { bd = d.sqrMagnitude; best = i; }
            }
            return best;
        }

        /// <summary>How far `p` is from the nearest live point on the line (a highway pole or a wired pole), flat.</summary>
        public static float LiveDistance(Vector3 p, out Vector3 at)
        {
            float bd = float.MaxValue; at = p;
            foreach (var h in WorldGen.PowerPoles) { float d = Flat(h, p); if (d < bd) { bd = d; at = h; } }
            foreach (var q in Poles) if (q.Live) { float d = Flat(q.at, p); if (d > 0.5f && d < bd) { bd = d; at = q.at; } }
            return bd;
        }

        static float Flat(Vector3 a, Vector3 b) { a.y = 0f; b.y = 0f; return Vector3.Distance(a, b); }

        public static void Clear()
        {
            foreach (var p in Poles) Kill(p);
            Poles.Clear();
            Stamp++;
        }

        static void Kill(Pole p)
        {
            if (p.go != null) Object.Destroy(p.go);
            if (p.wires != null) Object.Destroy(p.wires);
            p.go = p.wires = null;
        }

        /// <summary>Work out what's live (nearest first: the highway, then out pole by pole) and draw it all again.</summary>
        static void Rewire()
        {
            Stamp++;
            foreach (var p in Poles) { p.parent = -2; if (p.wires != null) Object.Destroy(p.wires); p.wires = null; }
            // the ones in reach of the highway line hang off the nearest highway pole
            for (int i = 0; i < Poles.Count; i++)
            {
                float bd = Reach; var p = Poles[i];
                foreach (var h in WorldGen.PowerPoles) { float d = Flat(h, p.at); if (d < bd) { bd = d; p.parent = -1; p.hw = h; } }
            }
            // then out from those: each dead pole in reach of a live one hangs off the nearest (the closest pairs first)
            for (int guard = 0; guard < Poles.Count; guard++)
            {
                int bi = -1, bj = -1; float bd = Reach;
                for (int i = 0; i < Poles.Count; i++)
                {
                    if (Poles[i].Live) continue;
                    for (int j = 0; j < Poles.Count; j++)
                    {
                        if (i == j || !Poles[j].Live) continue;
                        float d = Flat(Poles[i].at, Poles[j].at);
                        if (d < bd) { bd = d; bi = i; bj = j; }
                    }
                }
                if (bi < 0) break;
                Poles[bi].parent = bj;
            }
            // (a pole's arm is square to the span it hangs off: the highway poles' arms run east-west)
            bool any = true;
            var done = new bool[Poles.Count];
            for (int pass = 0; any && pass <= Poles.Count; pass++)
            {
                any = false;
                for (int i = 0; i < Poles.Count; i++)
                {
                    var p = Poles[i];
                    if (done[i]) continue;
                    if (p.parent >= 0 && !done[p.parent]) continue;
                    Vector3 from = p.parent == -1 ? p.hw : p.parent >= 0 ? Poles[p.parent].at : p.at + Vector3.forward;
                    Vector3 span = p.at - from; span.y = 0f;
                    Vector3 arm = span.sqrMagnitude > 0.01f ? Vector3.Cross(Vector3.up, span.normalized) : Vector3.right;
                    Vector3 parentArm = p.parent == -1 ? Vector3.right : p.parent >= 0 ? Poles[p.parent].arm : arm;
                    if (Vector3.Dot(arm, parentArm) < 0f) arm = -arm; // (so the wires don't cross over)
                    p.arm = arm;
                    done[i] = true; any = true;
                }
            }
            if (root == null) root = new GameObject("Power poles (line truck)").transform;
            foreach (var p in Poles) Draw(p);
        }

        static void Draw(Pole p)
        {
            Mat(ref wood, new Color(0.33f, 0.24f, 0.16f), 0.15f);
            Mat(ref wireMat, new Color(0.12f, 0.12f, 0.13f), 0.5f);
            Mat(ref glassMat, new Color(0.62f, 0.7f, 0.66f), 0.85f);
            if (p.go != null) Object.Destroy(p.go);
            var go = new GameObject("Power pole");
            go.transform.SetParent(root, false);
            go.transform.position = p.at;
            go.transform.rotation = Quaternion.LookRotation(Vector3.Cross(p.arm, Vector3.up), Vector3.up);
            // the pole (its butt 1.83 m down in the hole), the cross arm with its braces, three pin insulators
            Part(go.transform, PrimitiveType.Cylinder, wood, new Vector3(0f, PoleLength * 0.5f - SetDepth, 0f), Quaternion.identity, new Vector3(0.28f, PoleLength * 0.5f, 0.28f));
            Part(go.transform, PrimitiveType.Cube, wood, new Vector3(0f, ArmY, 0f), Quaternion.identity, new Vector3(2.6f, 0.11f, 0.09f));
            foreach (int sd in new[] { -1, 1 })
                Part(go.transform, PrimitiveType.Cube, wood, new Vector3(sd * 0.35f, ArmY - 0.35f, 0f), Quaternion.Euler(0f, 0f, sd * 45f), new Vector3(0.04f, 0.9f, 0.04f));
            foreach (float ax in new[] { -Spread, 0f, Spread })
                Part(go.transform, PrimitiveType.Cylinder, glassMat, new Vector3(ax, ArmY + 0.13f, 0f), Quaternion.identity, new Vector3(0.1f, 0.09f, 0.1f));
            Part(go.transform, PrimitiveType.Cylinder, wood, new Vector3(0f, 0.08f, 0f), Quaternion.identity, new Vector3(0.6f, 0.08f, 0.6f)); // the tamped dirt round its foot
            var col = go.AddComponent<CapsuleCollider>(); col.radius = 0.15f; col.height = Above; col.center = new Vector3(0f, Above * 0.5f, 0f);
            p.go = go;
            if (!p.Live) return;
            var wires = new GameObject("Power pole wires");
            wires.transform.SetParent(root, false);
            foreach (float ax in new[] { -Spread, 0f, Spread })
            {
                Vector3 a = p.Wire(ax);
                Vector3 b = p.parent == -1 ? p.hw + new Vector3(Mathf.Sign(Vector3.Dot(p.arm, Vector3.right) + 1e-4f) * ax, HwWireY, 0f) : Poles[p.parent].Wire(ax);
                float sag = Vector3.Distance(a, b) * 0.025f;
                Vector3 prev = a;
                for (int k = 1; k <= 10; k++)
                {
                    float t = k / 10f;
                    Vector3 q = Vector3.Lerp(a, b, t) + Vector3.down * (4f * sag * t * (1f - t));
                    Vector3 d = q - prev; float l = d.magnitude;
                    if (l > 1e-3f) Part(wires.transform, PrimitiveType.Cylinder, wireMat, (prev + q) * 0.5f, Quaternion.FromToRotation(Vector3.up, d / l), new Vector3(0.035f, l * 0.5f, 0.035f), world: true);
                    prev = q;
                }
            }
            p.wires = wires;
        }

        static void Part(Transform parent, PrimitiveType type, Material m, Vector3 pos, Quaternion rot, Vector3 scale, bool world = false)
        {
            var g = GameObject.CreatePrimitive(type);
            Object.Destroy(g.GetComponent<Collider>());
            g.transform.SetParent(parent, false);
            if (world) g.transform.SetPositionAndRotation(pos, rot); else { g.transform.localPosition = pos; g.transform.localRotation = rot; }
            g.transform.localScale = scale;
            var r = g.GetComponent<MeshRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        }

        // ------------------------------------------------------------------ saves, friends

        public static void Write(BinaryWriter w)
        {
            w.Write(Poles.Count);
            foreach (var p in Poles) { w.Write(p.at.x); w.Write(p.at.y); w.Write(p.at.z); }
        }

        public static void Read(BinaryReader r)
        {
            Clear();
            int n = r.ReadInt32();
            for (int i = 0; i < n; i++) Poles.Add(new Pole { at = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()) });
            Rewire();
        }

        /// <summary>A friend's game: put the poles where theirs are (only when it's changed).</summary>
        public static void SetFrom(List<Vector3> at)
        {
            bool same = at.Count == Poles.Count;
            for (int i = 0; same && i < at.Count; i++) same = (Poles[i].at - at[i]).sqrMagnitude < 0.01f;
            if (same) return;
            Clear();
            foreach (var a in at) Poles.Add(new Pole { at = a });
            Rewire();
        }
    }
}
