using System.Collections.Generic;
using FPSBase.Core;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace FPSBase.Vehicles
{
    /// <summary>
    /// (Dec 2026, "make sure the lights are simulated from where they actually come from on each model. And make sure the headlights.
    /// Reverse lights. Brake lights etc all work and cast shadows when dirt is dumped or if your bucket gets in the way") A machine's
    /// own lamps, found on its model: the lens, tail-lamp and amber pieces, one light at each lamp (or each bar of them), pointing out the
    /// way the lamp faces, on the part it's fitted to (a boom's work lights go up and down with the boom, the house's swing with it).
    /// Head and work lights come on with the engine when you get in (the lights key turns them off and on), brake lights when it slows
    /// or stands with the brakes on, reverse lights going back, the beacon turning. The machine you're in casts its lights' shadows:
    /// the bucket in front of them, dirt falling through them.
    /// </summary>
    public class VehicleLights : MonoBehaviour
    {
        public enum Kind { Head, Work, Brake, Reverse, Beacon }

        class Lamp
        {
            public Kind kind; public Transform on; public Vector3 pos, dir; public float size;
            public Light light; public HDAdditionalLightData hd; public float lumen;
        }
        struct Glow { public Renderer r; public int sub; public Kind kind; public Color baseColor; }

        readonly List<Lamp> lamps = new();
        readonly List<Glow> glows = new();
        VehicleBase v; Rigidbody rb;
        bool wheeled;
        float lastFwd; Vector3 lastPos; float brakeHold, reverseHold;
        MaterialPropertyBlock mpb;
        static readonly int EmissiveId = Shader.PropertyToID("_EmissiveColor");

        /// <summary>The driver's lights switch (head and work lights): on when you get in.</summary>
        public bool On = true;
        /// <summary>(tests) what it's showing now.</summary>
        public bool HeadOn { get; private set; }
        public bool BrakeOn { get; private set; }
        public bool ReverseOn { get; private set; }
        public int LampCount => lamps.Count;
        public int GlowCount => glows.Count;
        public int Count(Kind k) { int n = 0; foreach (var l in lamps) if (l.kind == k) n++; return n; }
        public bool Shadowed { get; private set; }
        /// <summary>(tests) the lamps: where they are and which way they shine.</summary>
        public IEnumerable<(Kind kind, Vector3 at, Vector3 dir, Light light)> Lamps() { foreach (var l in lamps) yield return (l.kind, l.on.TransformPoint(l.pos), l.on.TransformDirection(l.dir), l.light); }

        /// <summary>Lights too far off to see aren't lit (they cost the graphics card even off screen).</summary>
        public static float Reach = 90f;
        /// <summary>How many lights the machine you're driving casts shadows with (each one is a shadow map drawn every frame).</summary>
        public static int ShadowLights = 4;
        /// <summary>(settings, tests) the driven machine's lights cast shadows.</summary>
        public static bool Shadows = true;
        int glowKey = -1;

        public static void Fit(VehicleBase v)
        {
            if (v == null || v.GetComponent<VehicleLights>() != null) return;
            var l = v.gameObject.AddComponent<VehicleLights>();
            l.v = v;
        }

        void Start()
        {
            if (v == null) v = GetComponent<VehicleBase>();
            rb = GetComponent<Rigidbody>();
            wheeled = GetComponentInChildren<WheelCollider>(true) != null;
            Find();
            if (lamps.Count == 0 && glows.Count == 0) { enabled = false; return; }
            mpb = new MaterialPropertyBlock();
            lastPos = transform.position;
            Show(false, false, false, false);
        }

        // ------------------------------------------------------------------ finding the lamps on the model

        struct Piece { public Vector3 c, n; public float a; }
        /// <summary>One mesh's lamps, worked out once and shared by every machine built on it.</summary>
        static readonly Dictionary<(Mesh, int), List<(Vector3 c, Vector3 n, float size)>> found = new();

        static Kind? KindOf(Material m)
        {
            if (m == null) return null;
            string n = m.name;
            if (n.EndsWith("_lens") || n.EndsWith("_lens (Instance)")) return Kind.Head;
            if (n.EndsWith("_tail") || n.EndsWith("_tail (Instance)")) return Kind.Brake;
            if (n.EndsWith("_amber") || n.EndsWith("_amber (Instance)")) return Kind.Beacon;
            return null;
        }

        void Find()
        {
            var bounds = new Bounds(transform.position, Vector3.zero); bool any = false;
            foreach (var r in GetComponentsInChildren<MeshRenderer>(true)) { if (!any) { bounds = r.bounds; any = true; } else bounds.Encapsulate(r.bounds); }
            if (!any) return;
            Vector3 mid = transform.InverseTransformPoint(bounds.center);
            float topY = transform.InverseTransformPoint(bounds.max).y, botY = transform.InverseTransformPoint(bounds.min).y;
            var raw = new List<Lamp>();
            foreach (var r in GetComponentsInChildren<MeshRenderer>(true))
            {
                var mf = r.GetComponent<MeshFilter>();
                var mesh = mf != null ? mf.sharedMesh : null;
                if (mesh == null) continue;
                var mats = r.sharedMaterials;
                for (int s = 0; s < mats.Length && s < mesh.subMeshCount; s++)
                {
                    var k = KindOf(mats[s]);
                    if (k == null) continue;
                    Color ec = mats[s].HasProperty(EmissiveId) ? mats[s].GetColor(EmissiveId) : Color.black;
                    glows.Add(new Glow { r = r, sub = s, kind = k.Value, baseColor = ec });
                    if (!mesh.isReadable) continue;
                    foreach (var (c, n, size) in Lamps(mesh, s))
                    {
                        // (in the machine's own frame, built square: forward +z)
                        Vector3 cw = r.transform.TransformPoint(c), nw = r.transform.TransformDirection(n);
                        Vector3 cl = transform.InverseTransformPoint(cw), nl = transform.InverseTransformDirection(nw);
                        Kind kind = k.Value;
                        if (kind == Kind.Head)
                        {
                            float h = Mathf.InverseLerp(botY, topY, cl.y);
                            if (nl.z < -0.55f) kind = wheeled && h < 0.6f ? Kind.Reverse : Kind.Work;
                            else if (nl.z > 0.55f) kind = wheeled && h < 0.55f ? Kind.Head : Kind.Work;
                            else kind = Kind.Work;
                        }
                        else if (kind == Kind.Brake && nl.z > -0.3f) continue; // (a red lens not facing back: a marker, not a brake light)
                        raw.Add(new Lamp { kind = kind, on = r.transform, pos = c, dir = n, size = size });
                    }
                }
            }
            // (a light bar is a row of little lamps: one light for a bar, and only so many of each kind on a machine)
            var merged = new List<Lamp>();
            foreach (var l in raw)
            {
                Lamp into = null;
                foreach (var m in merged)
                    if (m.kind == l.kind && m.on == l.on && Vector3.Distance(m.pos, l.pos) < 0.7f && Vector3.Dot(m.dir, l.dir) > 0.7f) { into = m; break; }
                if (into == null) { merged.Add(new Lamp { kind = l.kind, on = l.on, pos = l.pos, dir = l.dir, size = l.size }); continue; }
                float w0 = into.size, w1 = l.size;
                into.pos = (into.pos * w0 + l.pos * w1) / Mathf.Max(1e-5f, w0 + w1);
                into.dir = (into.dir * w0 + l.dir * w1).normalized;
                into.size = w0 + w1;
            }
            int[] cap = { 2, 4, 2, 2, 1 };
            merged.Sort((a, b) => b.size.CompareTo(a.size));
            var taken = new int[5];
            foreach (var l in merged)
            {
                if (taken[(int)l.kind] >= cap[(int)l.kind]) continue;
                taken[(int)l.kind]++;
                lamps.Add(l);
                Make(l);
            }
        }

        /// <summary>The separate lamps in one submesh: pieces of it that touch (or nearly) are one lamp, facing out of the machine.</summary>
        static List<(Vector3 c, Vector3 n, float size)> Lamps(Mesh mesh, int sub)
        {
            if (found.TryGetValue((mesh, sub), out var have)) return have;
            var outl = new List<(Vector3, Vector3, float)>();
            found[(mesh, sub)] = outl;
            var tri = mesh.GetTriangles(sub);
            var vs = mesh.vertices;
            if (tri.Length < 3) return outl;
            var pieces = new List<Piece>(tri.Length / 3);
            for (int i = 0; i + 2 < tri.Length; i += 3)
            {
                Vector3 a = vs[tri[i]], b = vs[tri[i + 1]], c = vs[tri[i + 2]];
                Vector3 cr = Vector3.Cross(b - a, c - a);
                float ar = cr.magnitude * 0.5f;
                if (ar < 1e-7f) continue;
                pieces.Add(new Piece { c = (a + b + c) / 3f, n = cr / (ar * 2f), a = ar });
            }
            // (gathered by where they are: within 12 cm of a lamp's middle is that lamp)
            var groups = new List<(Vector3 sum, float area, List<int> idx)>();
            for (int i = 0; i < pieces.Count; i++)
            {
                int g = -1;
                for (int j = 0; j < groups.Count; j++)
                    if ((groups[j].sum / groups[j].area - pieces[i].c).sqrMagnitude < 0.12f * 0.12f) { g = j; break; }
                if (g < 0) { groups.Add((pieces[i].c * pieces[i].a, pieces[i].a, new List<int> { i })); continue; }
                var gg = groups[g]; gg.sum += pieces[i].c * pieces[i].a; gg.area += pieces[i].a; gg.idx.Add(i); groups[g] = gg;
            }
            foreach (var g in groups)
            {
                Vector3 c = g.sum / g.area;
                // (which way it faces: its biggest faces' way, of the ones looking out from its middle; a box lens's back faces the body)
                var byDir = new Dictionary<Vector3Int, (Vector3 n, float a)>();
                foreach (int i in g.idx)
                {
                    var p = pieces[i];
                    var key = new Vector3Int(Mathf.RoundToInt(p.n.x * 2f), Mathf.RoundToInt(p.n.y * 2f), Mathf.RoundToInt(p.n.z * 2f));
                    byDir.TryGetValue(key, out var e); e.n += p.n * p.a; e.a += p.a; byDir[key] = e;
                }
                Vector3 best = Vector3.forward; float bestA = -1f;
                foreach (var kv in byDir)
                {
                    Vector3 n = kv.Value.n.normalized;
                    float score = kv.Value.a * (1f + 0.5f * Mathf.Max(0f, Vector3.Dot(n, c.normalized)));
                    if (score > bestA) { bestA = score; best = n; }
                }
                outl.Add((c, best, g.area));
            }
            return outl;
        }

        void Make(Lamp l)
        {
            var go = new GameObject($"Lamp ({l.kind})");
            go.transform.SetParent(l.on, false);
            Vector3 dir = l.dir;
            // (a headlight dips onto the road, a work light onto the ground in front of it)
            if (l.kind == Kind.Head || l.kind == Kind.Reverse) dir = (dir - l.on.InverseTransformDirection(transform.up) * 0.14f).normalized;
            else if (l.kind == Kind.Work) dir = (dir - l.on.InverseTransformDirection(transform.up) * 0.35f).normalized;
            go.transform.localPosition = l.pos + l.dir * 0.03f;
            go.transform.localRotation = Quaternion.LookRotation(dir, Mathf.Abs(Vector3.Dot(dir, Vector3.up)) > 0.95f ? Vector3.forward : Vector3.up);
            bool spot = l.kind == Kind.Head || l.kind == Kind.Work || l.kind == Kind.Reverse;
            var hd = go.AddHDLight(spot ? LightType.Spot : LightType.Point);
            var lt = go.GetComponent<Light>();
            lt.lightUnit = UnityEngine.Rendering.LightUnit.Lumen;
            switch (l.kind)
            {
                case Kind.Head: l.lumen = 5000f; lt.spotAngle = 70f; lt.innerSpotAngle = 35f; lt.range = 70f; lt.colorTemperature = 5600f; break;
                case Kind.Work: l.lumen = 8000f; lt.spotAngle = 105f; lt.innerSpotAngle = 60f; lt.range = 45f; lt.colorTemperature = 5800f; break;
                case Kind.Reverse: l.lumen = 2500f; lt.spotAngle = 90f; lt.innerSpotAngle = 50f; lt.range = 25f; lt.colorTemperature = 6000f; break;
                case Kind.Brake: l.lumen = 260f; lt.range = 6f; lt.color = new Color(1f, 0.08f, 0.04f); break;
                case Kind.Beacon: l.lumen = 500f; lt.range = 12f; lt.color = new Color(1f, 0.62f, 0.1f); break;
            }
            if (spot) lt.useColorTemperature = true;
            lt.intensity = l.lumen;
            lt.shadows = LightShadows.None;
            hd.SetShadowResolutionOverride(true);
            hd.SetShadowResolution(512);
            // (fades out with distance, as the game's other lights)
            hd.fadeDistance = Reach;
            lt.enabled = false;
            l.light = lt; l.hd = hd;
        }

        // ------------------------------------------------------------------ on and off

        void Update()
        {
            if (v == null) return;
            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            bool driven = v.Occupied || v.NetRemoteDriven || v.AutoDriven || v.NetAuto;
            bool running = driven && v.HasFuel;
            if (v.Occupied && !Controls.Typing && Controls.Pressed(GameAction.Lights)) { On = !On; GameUI.Toast(On ? $"{v.displayName}: lights on" : $"{v.displayName}: lights off"); }
            // which way it's going, from how it moved (the same on a friend's game)
            Vector3 p = transform.position;
            Vector3 vel = (p - lastPos) / dt; lastPos = p;
            float fwd = Vector3.Dot(vel, transform.forward);
            float accel = (Mathf.Abs(fwd) - Mathf.Abs(lastFwd)) / dt; lastFwd = Mathf.Lerp(lastFwd, fwd, 0.5f);
            bool braking = false, reversing = false;
            if (running)
            {
                int pedal = v.BrakePedal;
                bool slowing = Mathf.Abs(fwd) > 0.6f && accel < -1.6f && !v.Throttling;
                bool standing = Mathf.Abs(fwd) < 0.25f && !v.Throttling; // (stood with the brakes on)
                brakeHold = pedal == 1 || slowing || standing ? 0.25f : brakeHold - dt;
                braking = brakeHold > 0f;
                reverseHold = fwd < -0.3f ? 0.4f : reverseHold - dt;
                reversing = reverseHold > 0f;
            }
            // (the camera that's drawing: in a machine its own camera is, not the main one; and the one you're in is always near)
            bool near = v.Occupied;
            var cam = FPSBase.Mining.TuftRenderer.ActiveCamera();
            if (!near && cam != null) near = (cam.transform.position - p).sqrMagnitude < Reach * Reach;
            Show(running && On, braking, reversing, near);
        }

        void Show(bool head, bool brake, bool reverse, bool near)
        {
            HeadOn = head; BrakeOn = brake; ReverseOn = reverse;
            // (the machine you're in casts shadows with its brightest few; no one else's does)
            bool shadows = near && v != null && v.Occupied && Shadows;
            Shadowed = shadows && head;
            int shadowed = 0;
            float beacon = Mathf.Repeat(Time.time * 1.6f, 1f);
            foreach (var l in lamps)
            {
                bool on = near && l.kind switch
                {
                    Kind.Head or Kind.Work => head,
                    Kind.Reverse => reverse,
                    Kind.Brake => brake || head,
                    Kind.Beacon => head,
                    _ => false,
                };
                if (l.light.enabled != on) l.light.enabled = on;
                if (!on) continue;
                if (l.kind == Kind.Brake) l.light.intensity = l.lumen * (brake ? 1f : 0.3f);
                if (l.kind == Kind.Beacon) l.light.intensity = l.lumen * (beacon < 0.5f ? 1f : 0.05f);
                var want = shadows && (l.kind == Kind.Head || l.kind == Kind.Work || l.kind == Kind.Reverse) && shadowed < ShadowLights ? LightShadows.Soft : LightShadows.None;
                if (want != LightShadows.None) shadowed++;
                if (l.light.shadows != want) l.light.shadows = want;
            }
            // the lenses themselves: lit when their lights are (a brake lamp bright when braking, dim with the lights on)
            bool flash = head && beacon < 0.5f;
            int key = (head ? 1 : 0) | (brake ? 2 : 0) | (reverse ? 4 : 0) | (flash ? 8 : 0);
            if (key == glowKey) return; // (nothing's changed: the lenses stay as they are)
            glowKey = key;
            foreach (var g in glows)
            {
                if (g.r == null) continue;
                float k = g.kind switch
                {
                    Kind.Head or Kind.Work or Kind.Reverse => head ? 1f : reverse ? 0.7f : 0.04f,
                    Kind.Brake => brake ? 1.6f : head ? 0.45f : 0.04f,
                    Kind.Beacon => head ? (beacon < 0.5f ? 1.3f : 0.1f) : 0.04f,
                    _ => 1f,
                };
                g.r.GetPropertyBlock(mpb, g.sub);
                mpb.SetColor(EmissiveId, g.baseColor * k);
                g.r.SetPropertyBlock(mpb, g.sub);
            }
        }
    }
}
