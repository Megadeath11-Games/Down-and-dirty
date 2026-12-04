using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.IO.Compression;
using FPSBase.Vehicles;
using UnityEditor;
using UnityEditor.Rendering.HighDefinition;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FPSBase.EditorTools
{
    /// <summary>
    /// The fleet skins (Dec 2026): the machines from the procedural fleet viewer (tinted glass, matte paint, three
    /// paint designs that each have their own styling, full interiors), exported by its tools/unity_export.js into
    /// FleetSkins/&lt;key&gt;_d&lt;design&gt;.json (the rig: nodes, rams, markers, collider boxes, track belts, numbers) and
    /// .bytes (the meshes, gzipped). Here each one becomes the same working machine the old builder made (the same
    /// scripts, colliders and markers), on the viewer's own geometry and pivots.
    /// Designs: 0 = Arctic, 1 = Quarry Pro, 2 = Blackout. Pick one per machine in SkinPaint.
    /// A machine without its files falls back to its old builder.
    /// </summary>
    public static partial class ProjectBootstrap
    {
        const string SkinDir = "Assets/Game/Editor/FleetSkins";

        /// <summary>Which paint design each skinned machine is built in (0 Arctic, 1 Quarry Pro, 2 Blackout).</summary>
        static readonly Dictionary<string, int> SkinPaint = new()
        {
            ["exc5"] = 1, ["exc20"] = 1, ["exc50"] = 1, ["exc100"] = 1,
            ["haul10"] = 1, ["haul25"] = 1, ["haul50"] = 1, ["loader6"] = 1, ["loader15"] = 1,
            ["dozer8"] = 1, ["dozer22"] = 1, ["dozer66"] = 1, ["skidWheel"] = 1, ["skidTrack"] = 1,
            ["pickup"] = 1, ["water"] = 1, ["line"] = 1,
            ["semi25"] = 1, ["semi55"] = 1, ["semi95"] = 1, ["tilt7"] = 1, ["goose10"] = 1,
        };

        [System.Serializable] class SkMat { public string name; public float[] color, emissive; public float metal, smooth, opacity; public bool glass; }
        [System.Serializable] class SkNode { public string name, parent; public float[] pos; }
        [System.Serializable] class SkAnchor { public string node; public float[] pos; }
        [System.Serializable] class SkRam { public string name, frame; public SkAnchor a, b; public float r, rr, min, max, stageLen; public int stages; }
        [System.Serializable] class SkMember { public string node, knuckle; public float[] offset; }
        [System.Serializable] class SkWheel { public string name, parent; public bool steer; public float r, w; public float[] center; public SkMember[] members; }
        [System.Serializable] class SkMarker { public string name, node; public float[] pos; }
        [System.Serializable] class SkBox { public string node, name; public float[] center, size; public float angle; }
        [System.Serializable] class SkBelt { public float lateral, width, thick, pitch; public float[] loop; }
        [System.Serializable] class SkValue { public string k; public float v; }
        [System.Serializable]
        class SkData
        {
            public string key, kind, size, design;
            public SkMat[] mats; public SkNode[] nodes; public SkRam[] rams; public SkMarker[] markers; public SkBox[] boxes; public SkBelt[] belts; public SkWheel[] wheels; public SkValue[] values;
        }
        class SkChunk { public string name; public int mat; public Vector3[] v, n; public int[] i; }
        class Skin
        {
            public SkData d; public string id; public Material[] mats;
            public Dictionary<string, List<SkChunk>> parts = new();
            public Dictionary<string, float> val = new();
            public float V(string k, float fallback = 0f) => val.TryGetValue(k, out var x) ? x : fallback;
            public SkMarker Marker(string name) => System.Array.Find(d.markers, m => m.name == name);
            public SkBox Box(string name) => System.Array.Find(d.boxes, b => b.name == name);
        }

        /// <summary>The skin's build if its files are there, else the old one.</summary>
        static GameObject Skinned(string key, System.Func<GameObject> skin, System.Func<GameObject> old) => key != null && HasSkin(key) ? skin() : old();

        /// <summary>A road truck (water / line) from its skin if there is one, else from the old truck builder.</summary>
        static GameObject SkinnedTruck(TruckSpec s, FleetMats fm, TransportMats tm, Material dirt)
        {
            string key = TruckSkinKey(s);
            return Skinned(key, () => BuildSkinTruck(s, fm, key), () => BuildFleetTruck(s, fm, tm, dirt));
        }

        static int SkinDesign(string key) => paintOverride >= 0 ? paintOverride : SkinPaint.TryGetValue(key, out var d) ? d : 1;

        /// <summary>The paints' names and a swatch of each (the dealer's paint buttons), by design.</summary>
        static readonly string[] PaintNames = { "Arctic", "Quarry Pro", "Blackout" };
        static readonly Color[] PaintSwatches = { new Color(0.894f, 0.906f, 0.906f), new Color(0.839f, 0.384f, 0.114f), new Color(0.204f, 0.220f, 0.239f) };
        static int paintOverride = -1;

        /// <summary>A skinned machine built and saved in its own paint, then (Dec 2026, "give a colour selection option when buying the
        /// new models") in the other two, each its own prefab named for its paint (each paint is its own styling: the Quarry Pro's bull
        /// bar, the Arctic's band). Kept on `p.paints` by the first, for the dealer.</summary>
        static GameObject SkinSave(VehiclePrefabs p, string key, System.Func<GameObject> skin, System.Func<GameObject> old)
        {
            var b = SavePrefab(Skinned(key, () => Fitted(skin()), old));
            if (key == null || !HasSkin(key)) return b;
            int own = SkinDesign(key);
            var all = new GameObject[PaintNames.Length];
            all[own] = b;
            for (int d = 0; d < all.Length; d++)
            {
                if (d == own || !File.Exists(SkinPath(key, d, "json")) || !File.Exists(SkinPath(key, d, "bytes"))) continue;
                paintOverride = d;
                try { var go = Fitted(skin()); go.name += $" ({PaintNames[d]})"; all[d] = SavePrefab(go); }
                finally { paintOverride = -1; }
            }
            p.paints[b] = all;
            return b;
        }
        /// <summary>(Dec 2026) boxes fitted to what's drawn of the body (see HullFit).</summary>
        static int fittedCount;
        static GameObject Fitted(GameObject go)
        {
            if (go == null || !HullFit.Bake) return go;
            // (the pieces' solid shapes kept in one asset next to the meshes)
            EnsureFolder(Gen + "/Meshes");
            string path = $"{Gen}/Meshes/Hull_{System.Text.RegularExpressions.Regex.Replace(go.name, "[^A-Za-z0-9]+", "_")}_{fittedCount++}.asset";
            AssetDatabase.DeleteAsset(path);
            Mesh holder = null;
            HullFit.Keep = m => { if (holder == null) { AssetDatabase.CreateAsset(m, path); holder = m; } else AssetDatabase.AddObjectToAsset(m, holder); return m; };
            try { Debug.Log("HULLFIT " + HullFit.Fit(go)); }
            finally { HullFit.Keep = null; }
            if (holder != null) AssetDatabase.SaveAssets();
            return go;
        }
        static string SkinPath(string key, int design, string ext) => $"{SkinDir}/{key}_d{design}.{ext}";
        static bool HasSkin(string key) => File.Exists(SkinPath(key, SkinDesign(key), "json")) && File.Exists(SkinPath(key, SkinDesign(key), "bytes"));

        static Skin LoadSkin(string key)
        {
            int design = SkinDesign(key);
            var s = new Skin { d = JsonUtility.FromJson<SkData>(File.ReadAllText(SkinPath(key, design, "json"))), id = $"Skin_{key}_d{design}" };
            foreach (var v in s.d.values) s.val[v.k] = v.v;
            s.mats = new Material[s.d.mats.Length];
            for (int i = 0; i < s.mats.Length; i++) s.mats[i] = SkinMaterial(s.d.mats[i], $"{key}_d{design}");
            byte[] raw;
            using (var fs = File.OpenRead(SkinPath(key, design, "bytes")))
            using (var gz = new GZipStream(fs, CompressionMode.Decompress))
            using (var ms = new MemoryStream()) { gz.CopyTo(ms); raw = ms.ToArray(); }
            using (var br = new BinaryReader(new MemoryStream(raw)))
            {
                if (new string(br.ReadChars(4)) != "FSK1") throw new System.Exception("FleetSkins: bad mesh file for " + key);
                int count = br.ReadInt32();
                for (int c = 0; c < count; c++)
                {
                    var ch = new SkChunk();
                    ch.name = System.Text.Encoding.UTF8.GetString(br.ReadBytes(br.ReadInt32()));
                    ch.mat = br.ReadInt32();
                    int nv = br.ReadInt32(), ni = br.ReadInt32();
                    ch.v = new Vector3[nv]; ch.n = new Vector3[nv]; ch.i = new int[ni];
                    for (int k = 0; k < nv; k++) ch.v[k] = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
                    for (int k = 0; k < nv; k++) ch.n[k] = new Vector3(br.ReadInt16(), br.ReadInt16(), br.ReadInt16()) / 32767f;
                    for (int k = 0; k < ni; k++) ch.i[k] = br.ReadInt32();
                    if (!s.parts.TryGetValue(ch.name, out var list)) s.parts[ch.name] = list = new List<SkChunk>();
                    list.Add(ch);
                }
            }
            SkinFitCab(s);
            SkinStripControls(s);
            return s;
        }

        /// <summary>(Dec 2026) Some of the fleet models' cabs are too low for a person to sit in (the driver's head came out through the
        /// roof, the eye was up by it): the roof, and all of the cab over the top of the windows, raised until there's a seated
        /// person's room over the seat (the windows and pillars stretch), and the eye put a seated person's eye height over the seat.
        /// Looked for straight up and down through the eye: the highest seat surface under it and the first thing over that.</summary>
        static void SkinFitCab(Skin s)
        {
            var m = s.Marker("CabView");
            if (m == null || m.pos == null || !s.parts.TryGetValue(m.node, out var chunks)) return;
            Vector3 e = SkV(m.pos);
            // (Dec 2026, "make the cab a little bigger or raise the seat up so the legs look much more natual") an excavator's seat (and
            // the eye over it) up off the floor first: the head room below is then looked for over the raised seat
            if (s.d.kind == "excavator") e.y += SkinRaiseSeat(s, m, chunks, e);
            var hits = new List<(float y, bool seat)>();
            foreach (var ch in chunks)
            {
                bool seatMat = ch.mat >= 0 && ch.mat < s.d.mats.Length && s.d.mats[ch.mat].name == "seat";
                var v = ch.v;
                for (int i = 0; i + 2 < ch.i.Length; i += 3)
                {
                    Vector3 a = v[ch.i[i]], b = v[ch.i[i + 1]], c = v[ch.i[i + 2]];
                    float d = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
                    if (Mathf.Abs(d) < 1e-9f) continue;
                    float u = ((b.z - c.z) * (e.x - c.x) + (c.x - b.x) * (e.z - c.z)) / d;
                    float w = ((c.z - a.z) * (e.x - c.x) + (a.x - c.x) * (e.z - c.z)) / d;
                    if (u < 0f || w < 0f || u + w > 1f) continue;
                    hits.Add((u * a.y + w * b.y + (1f - u - w) * c.y, seatMat));
                }
            }
            // (a road truck's own steering wheel doesn't turn: the cab's working wheel goes in its place, so take it out)
            if (s.d.kind == "rigid" || s.d.kind == "semi" || s.d.kind == "adt" || s.d.kind == "pickup")
            {
                int gone = 0;
                foreach (var ch in chunks)
                {
                    string mn = ch.mat >= 0 && ch.mat < s.d.mats.Length ? s.d.mats[ch.mat].name : "";
                    if (mn != "rubber" && mn != "steel") continue;
                    bool Near(Vector3 p) => p.z - e.z > 0.05f && p.z - e.z < 0.75f && p.y - e.y > -0.9f && p.y - e.y < -0.15f && Mathf.Abs(p.x - e.x) < 0.35f;
                    var keep = new List<int>(ch.i.Length);
                    for (int i = 0; i + 2 < ch.i.Length; i += 3)
                    {
                        if (Near(ch.v[ch.i[i]]) && Near(ch.v[ch.i[i + 1]]) && Near(ch.v[ch.i[i + 2]])) { gone++; continue; }
                        keep.Add(ch.i[i]); keep.Add(ch.i[i + 1]); keep.Add(ch.i[i + 2]);
                    }
                    ch.i = keep.ToArray();
                }
                Debug.Log($"[SkinFit] {s.id}: took out its fixed steering wheel ({gone} triangles)");
            }
            float bottom = float.NegativeInfinity, top = float.PositiveInfinity;
            foreach (var h in hits) if (h.seat && h.y < e.y - 0.3f && h.y > e.y - 1.5f) bottom = Mathf.Max(bottom, h.y);
            if (float.IsNegativeInfinity(bottom)) return;
            foreach (var h in hits) if (h.y > bottom + 0.3f && h.y < e.y + 0.8f) top = Mathf.Min(top, h.y);
            if (float.IsPositiveInfinity(top)) return;
            const float Room = 0.9f;
            float raise = Room - (top - bottom);
            if (raise > 0.05f)
            {
                // (on a truck's frame, only the cab's length of it: not the tank or the body behind)
                bool zLim = m.node == "root" && s.val.ContainsKey("Z_cabX") && s.val.ContainsKey("Z_cabL");
                float z0 = s.V("Z_cabX") - s.V("Z_cabL") * 0.5f - 0.15f, z1 = s.V("Z_cabX") + s.V("Z_cabL") * 0.5f + 0.15f;
                float cut = top - 0.05f;
                // (an excavator's house: only the cab's own column, not the engine deck or rails of a big one if they stand higher)
                bool exc = s.d.kind == "excavator";
                bool In(Vector3 p) => p.y > cut && (!zLim || p.z > z0 && p.z < z1) && (!exc || Mathf.Abs(p.x - e.x) < 0.9f && Mathf.Abs(p.z - e.z) < 1.6f);
                foreach (var ch in chunks)
                    for (int k = 0; k < ch.v.Length; k++) if (In(ch.v[k])) ch.v[k].y += raise;
                foreach (var mk in s.d.markers)
                    if (mk != m && mk.node == m.node && mk.pos != null && In(SkV(mk.pos))) mk.pos[1] += raise;
                top += raise;
            }
            float eye = Mathf.Clamp(e.y, bottom + 0.7f, top - 0.15f);
            Debug.Log($"[SkinFit] {s.id}: seat {bottom:0.00}, roof {top - Mathf.Max(0f, raise):0.00}, raised {Mathf.Max(0f, raise):0.00}, eye {e.y:0.00} -> {eye:0.00}");
            m.pos[1] = eye;
        }

        /// <summary>(Dec 2026) How much higher than the fleet viewer's checked travel the new excavators' booms now go (degrees).</summary>
        const float BoomExtraUp = 10f;

        /// <summary>
        /// (Dec 2026, "all the new models the boom dosent go high enough. it needs like 10 or so more degrees of up wards. so rework the
        /// cylinders and everything that is needed for that") The boom goes <see cref="BoomExtraUp"/> higher than the viewer checked it. Its
        /// rams are drawn fixed-length (HydraulicCylinder: the barrel on one pin, the rod on the other): at the old top the rod was already
        /// most of the way out of the barrel (the 5 t's had 4 cm left in it), so 10 degrees more pulled it right out. Each boom ram's barrel
        /// is drawn longer (its front end, the gland, moved out along it) until at the new top the rod is still as far into it as it was at
        /// the old top (at least a quarter of the barrel), as long as, with the boom right down, the barrel still ends short of the rod's pin.
        /// </summary>
        static void SkinBoomRams(Skin s)
        {
            var boomNode = System.Array.Find(s.d.nodes, n => n.name == "boom");
            if (boomNode == null) return;
            Vector3 bp = SkV(boomNode.pos);
            float top = s.V("boomMax"), low = s.V("boomMin");
            // (the game turns the boom pivot by Euler(-boom, 0, 0): + is up)
            Vector3 PinAt(SkAnchor b, float deg) => bp + Quaternion.Euler(-deg, 0f, 0f) * SkV(b.pos);
            float Reach(List<SkChunk> l) { float z = 0f; foreach (var ch in l) foreach (var p in ch.v) z = Mathf.Max(z, p.z); return z; }
            for (int i = 0; i < s.d.rams.Length; i++)
            {
                var r = s.d.rams[i];
                if (r.stages > 0 || r.a.node != "upper" || r.b.node != "boom") continue;
                if (!s.parts.TryGetValue($"ram{i}:barrel", out var barrel) || !s.parts.TryGetValue($"ram{i}:rod", out var rod)) continue;
                float bl = Reach(barrel), rl = Reach(rod);
                Vector3 a = SkV(r.a.pos);
                float lOld = Vector3.Distance(a, PinAt(r.b, top)), lNew = Vector3.Distance(a, PinAt(r.b, top + BoomExtraUp)), lMin = Vector3.Distance(a, PinAt(r.b, low));
                float keep = Mathf.Max(bl + rl - lOld, 0.25f * bl);
                float grow = Mathf.Min(lNew + keep - (bl + rl), lMin - bl - 2.5f * r.rr);
                if (grow > 0.001f)
                    foreach (var ch in barrel)
                        for (int k = 0; k < ch.v.Length; k++) if (ch.v[k].z > bl * 0.5f) ch.v[k].z += grow;
                r.max = lNew;
                Debug.Log($"[SkinBoom] {s.id} {r.name}: pins {lMin:0.000}-{lOld:0.000} m apart, now to {lNew:0.000} m; barrel {bl:0.000} -> {bl + Mathf.Max(0f, grow):0.000} m, rod {rl:0.000} m: rod {bl + rl - lOld:0.000} m in the barrel at the old top, {bl + Mathf.Max(0f, grow) + rl - lNew:0.000} m at the new");
            }
        }

        /// <summary>The heights where a straight up-and-down line at (x, z) crosses the chunks' triangles.</summary>
        static List<float> SkinHitsY(List<SkChunk> chunks, float x, float z)
        {
            var ys = new List<float>();
            foreach (var ch in chunks)
            {
                var v = ch.v;
                for (int i = 0; i + 2 < ch.i.Length; i += 3)
                {
                    Vector3 a = v[ch.i[i]], b = v[ch.i[i + 1]], c = v[ch.i[i + 2]];
                    float d = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
                    if (Mathf.Abs(d) < 1e-9f) continue;
                    float u = ((b.z - c.z) * (x - c.x) + (c.x - b.x) * (z - c.z)) / d;
                    float w = ((c.z - a.z) * (x - c.x) + (a.x - c.x) * (z - c.z)) / d;
                    if (u < 0f || w < 0f || u + w > 1f) continue;
                    ys.Add(u * a.y + w * b.y + (1f - u - w) * c.y);
                }
            }
            return ys;
        }

        /// <summary>A chunk's separate pieces (its triangles joined where they share a corner), as lists of vertex indices.</summary>
        static List<List<int>> SkinIslands(SkChunk ch)
        {
            int n = ch.v.Length;
            var par = new int[n];
            for (int k = 0; k < n; k++) par[k] = k;
            int Find(int a) { while (par[a] != a) { par[a] = par[par[a]]; a = par[a]; } return a; }
            void Join(int a, int b) { a = Find(a); b = Find(b); if (a != b) par[b] = a; }
            var at = new Dictionary<Vector3Int, int>();
            for (int k = 0; k < n; k++)
            {
                var key = Vector3Int.RoundToInt(ch.v[k] * 1000f);
                if (at.TryGetValue(key, out int o)) Join(o, k); else at[key] = k;
            }
            for (int i = 0; i + 2 < ch.i.Length; i += 3) { Join(ch.i[i], ch.i[i + 1]); Join(ch.i[i], ch.i[i + 2]); }
            var groups = new Dictionary<int, List<int>>();
            for (int k = 0; k < n; k++)
            {
                int r = Find(k);
                if (!groups.TryGetValue(r, out var g)) groups[r] = g = new List<int>();
                g.Add(k);
            }
            return new List<List<int>>(groups.Values);
        }

        /// <summary>
        /// (Dec 2026, "remove all the duplicate controls i noticed in the excavators and skid steer probably more then just those but they
        /// have duplicate controls: ones your hands actually go on and move vs the model ones") The fleet models have their own joysticks
        /// and pedals drawn in, fixed; the game puts its working ones (CabInterior, the ones the hands and feet go on and that move) in
        /// the same places, so each was there twice. The model's own small pieces (rubber, steel, chrome, pins: a knob, a boot, a pedal
        /// pad; nothing over 30 cm) whose middle is right round where a working joystick stands (either side of the seat) or, in a dozer
        /// or a truck, where a working pedal is, are taken out. What only looks alike is left: a wheel loader's steering wheel (the game
        /// has none), a skid steer's or loader's own foot pedals (the game's feet just rest), a truck's gear stick and third pedal, a
        /// blade lever, armrests and lap bars.
        /// </summary>
        static void SkinStripControls(Skin s)
        {
            var m = s.Marker("CabView");
            if (m == null || m.pos == null || !s.parts.TryGetValue(m.node, out var chunks)) return;
            Vector3 e = SkV(m.pos);
            string kind = s.d.kind;
            bool truck = kind == "rigid" || kind == "semi" || kind == "adt" || kind == "pickup";
            bool sticks = kind == "excavator" || kind == "dozer" || kind == "loader" || kind == "skid";
            bool pedals = kind == "dozer" || truck;
            if (!sticks && !pedals) return;
            // the floor under the front of the seat (as SkinCab finds it for the working pedals)
            float floor = float.PositiveInfinity;
            foreach (float dx in new[] { -0.15f, 0f, 0.15f })
                foreach (float dz in new[] { 0.25f, 0.45f })
                {
                    float first = float.NegativeInfinity;
                    foreach (float y in SkinHitsY(chunks, e.x + dx, e.z + dz)) if (y < e.y - 0.6f && y > e.y - 2.2f) first = Mathf.Max(first, y);
                    if (!float.IsNegativeInfinity(first)) floor = Mathf.Min(floor, first);
                }
            float above = !float.IsPositiveInfinity(floor) ? Mathf.Clamp(e.y - floor, 0.8f, 1.5f) : 1.24f;
            // (the working joysticks: pivot 0.56 m under the eye, 0.3 m out, 0.16 m forward, the grip 0.17 m over it; the model's own
            // stood level with them or, where the eye was put up over a low seat, lower: looked for from 0.3 m under the pivot to the grip)
            bool InStick(Vector3 c)
            {
                if (!sticks) return false;
                Vector3 d = c - e;
                return Mathf.Abs(Mathf.Abs(d.x) - 0.3f) < 0.12f && Mathf.Abs(d.z - 0.16f) < 0.14f && d.y > -0.86f && d.y < -0.3f;
            }
            // (the working pedals: dozer decel / throttle 0.16 m either side, a truck's brake and throttle at -0.06 and 0.16 m; their
            // pivots 4 cm off the floor, 0.36 m forward, the pads leaning back up to 0.2 m over it)
            bool InPedal(Vector3 c)
            {
                if (!pedals) return false;
                Vector3 d = c - e;
                if (d.y < -above - 0.05f || d.y > -above + 0.32f || d.z < 0.2f || d.z > 0.62f) return false;
                foreach (float px in truck ? new[] { -0.06f, 0.16f } : new[] { -0.16f, 0.16f }) if (Mathf.Abs(d.x - px) < 0.09f) return true;
                return false;
            }
            int sticksOut = 0, pedalsOut = 0;
            foreach (var ch in chunks)
            {
                if (ch.mat < 0 || ch.mat >= s.d.mats.Length || s.d.mats[ch.mat].glass) continue;
                string mn = s.d.mats[ch.mat].name;
                // (a joystick's own buttons too: the amber and coloured ones on its top, left floating once the grip under them was out)
                bool button = mn == "amber" || mn == "accent";
                if (mn != "rubber" && mn != "steel" && mn != "chrome" && mn != "pin" && !button) continue;
                var drop = new HashSet<int>();
                foreach (var isl in SkinIslands(ch))
                {
                    Vector3 lo = Vector3.positiveInfinity, hi = Vector3.negativeInfinity;
                    foreach (int k in isl) { lo = Vector3.Min(lo, ch.v[k]); hi = Vector3.Max(hi, ch.v[k]); }
                    Vector3 size = hi - lo, c = (lo + hi) * 0.5f;
                    if (Mathf.Max(size.x, Mathf.Max(size.y, size.z)) > (button ? 0.05f : 0.3f)) continue;
                    if (InStick(c)) sticksOut++;
                    else if (button) continue;
                    else if (InPedal(c)) pedalsOut++;
                    else continue;
                    foreach (int k in isl) drop.Add(k);
                }
                if (drop.Count == 0) continue;
                var keep = new List<int>(ch.i.Length);
                for (int i = 0; i + 2 < ch.i.Length; i += 3)
                    if (!drop.Contains(ch.i[i])) { keep.Add(ch.i[i]); keep.Add(ch.i[i + 1]); keep.Add(ch.i[i + 2]); }
                ch.i = keep.ToArray();
            }
            Debug.Log($"[SkinControls] {s.id} ({kind}): took out the model's own fixed copies of the working controls: {sticksOut} joystick pieces, {pedalsOut} pedal pieces");
        }

        /// <summary>The eye's height over the cab floor the excavators' seats are put up to (the game's own cabs are laid out for 1.24 m).</summary>
        const float SeatEyeOverFloor = 1.22f;
        /// <summary>How far the excavators' seats (cushion, back, post) are moved forward under the eye, so the driver sits back in them.</summary>
        const float SeatForward = 0.12f;

        /// <summary>
        /// (Dec 2026, "make the cab a little bigger or raise the seat up so the legs look much more natual. and not clipping into anything")
        /// The fleet viewer's excavator seats sit right down on the cab floor (the 20 t's cushion 11 cm over it, the 5 t's 20): sat on one,
        /// the driver's hips were nearly on the floor and the knees folded up round the joysticks. The seat, the post under it and the
        /// joystick consoles on either side of it (each its own piece, all in the box round the seat) go up together until the eye over the
        /// seat is <see cref="SeatEyeOverFloor"/> over the floor; the post is stretched down to stand on the floor. Returns how far (m);
        /// the eye marker is moved with it. (The roof then goes up by the head room rule in SkinFitCab if it has to.)
        /// </summary>
        static float SkinRaiseSeat(Skin s, SkMarker m, List<SkChunk> chunks, Vector3 e)
        {
            // the floor: the farthest of the first surfaces down from a few points in front of the seat (a pedal under one stands proud of it)
            float floor = float.PositiveInfinity;
            foreach (float dx in new[] { -0.15f, 0f, 0.15f })
                foreach (float dz in new[] { 0.25f, 0.45f })
                {
                    float first = float.NegativeInfinity;
                    foreach (float y in SkinHitsY(chunks, e.x + dx, e.z + dz)) if (y < e.y - 0.6f && y > e.y - 2.2f) first = Mathf.Max(first, y);
                    if (!float.IsNegativeInfinity(first)) floor = Mathf.Min(floor, first);
                }
            if (float.IsPositiveInfinity(floor)) return 0f;
            // (the model's own travel levers and their pedals don't move, and the game's working ones (CabInterior) stand just in front
            // of them: on the 5 t they stood right under the driver's thighs. Taken out, as a truck's fixed steering wheel is: the pieces
            // in front of the seat, either side of the middle, standing up off the floor)
            int gone = 0;
            foreach (var ch in chunks)
            {
                if (ch.mat < 0 || ch.mat >= s.d.mats.Length || s.d.mats[ch.mat].glass) continue;
                string mn = s.d.mats[ch.mat].name;
                if (mn != "steel" && mn != "rubber") continue;
                var drop = new HashSet<int>();
                foreach (var isl in SkinIslands(ch))
                {
                    Vector3 lo = Vector3.positiveInfinity, hi = Vector3.negativeInfinity;
                    foreach (int k in isl) { lo = Vector3.Min(lo, ch.v[k]); hi = Vector3.Max(hi, ch.v[k]); }
                    float cx = (lo.x + hi.x) * 0.5f - e.x;
                    if (Mathf.Abs(cx) > 0.2f || lo.z - e.z < 0.15f || hi.z - e.z > 0.75f || lo.y < floor - 0.03f || hi.y > e.y - 0.2f || hi.y - lo.y < 0.04f) continue;
                    foreach (int k in isl) drop.Add(k);
                    gone++;
                }
                if (drop.Count == 0) continue;
                var keep = new List<int>(ch.i.Length);
                for (int i = 0; i + 2 < ch.i.Length; i += 3)
                    if (!drop.Contains(ch.i[i])) { keep.Add(ch.i[i]); keep.Add(ch.i[i + 1]); keep.Add(ch.i[i + 2]); }
                ch.i = keep.ToArray();
            }
            float lift = Mathf.Min(0.45f, SeatEyeOverFloor - (e.y - floor));
            if (lift < 0.02f) { Debug.Log($"[SkinSeat] {s.id}: eye {e.y - floor:0.00} m over the floor, the seat stays ({gone} fixed lever pieces out)"); return 0f; }
            int moved = 0;
            foreach (var ch in chunks)
            {
                if (ch.mat >= 0 && ch.mat < s.d.mats.Length && s.d.mats[ch.mat].glass) continue;
                foreach (var isl in SkinIslands(ch))
                {
                    Vector3 lo = Vector3.positiveInfinity, hi = Vector3.negativeInfinity;
                    foreach (int k in isl) { lo = Vector3.Min(lo, ch.v[k]); hi = Vector3.Max(hi, ch.v[k]); }
                    lo -= e; hi -= e;
                    // the seat's pieces: in the box round it, back of the joysticks (the travel levers, pedals and the monitor are further
                    // forward, the floor plate and the cab's walls bigger than the box)
                    if (lo.x < -0.5f || hi.x > 0.5f || lo.z < -0.6f || hi.z > 0.23f || lo.y < -1.25f || hi.y > 0.1f) continue;
                    // (the post under the cushion goes down into the house: its foot is stood on the floor)
                    bool post = lo.y < -0.98f;
                    float mid = e.y + (lo.y + hi.y) * 0.5f, footShift = floor - 0.02f - (e.y + lo.y);
                    // (and the seat itself, not its consoles, a hand forward: sat with the head at the eye the driver's back was a hand's
                    // width off the backrest, sat on the front edge of the cushion)
                    bool seat = lo.x > -0.26f && hi.x < 0.26f;
                    foreach (int k in isl)
                    {
                        ch.v[k].y += post && ch.v[k].y < mid ? Mathf.Min(lift, footShift) : lift;
                        if (seat) ch.v[k].z += SeatForward;
                    }
                    moved++;
                }
            }
            m.pos[1] += lift;
            Debug.Log($"[SkinSeat] {s.id}: floor {floor:0.00}, eye {e.y - floor:0.00} m over it -> the seat raised {lift:0.00} m ({moved} pieces), eye {e.y + lift - floor:0.00} m over the floor; {gone} fixed lever pieces out");
            return lift;
        }

        static Color SkColor(float[] c, float a = 1f) => new Color(c[0], c[1], c[2], a);

        static Material SkinMaterial(SkMat m, string tag)
        {
            if (m.glass) return CabGlass($"Skin_{tag}_{m.name}", SkColor(m.color), Mathf.Clamp(m.opacity, 0.12f, 0.9f));
            var mat = ColorMat($"Skin_{tag}_{m.name}", SkColor(m.color), m.metal, m.smooth);
            if (m.emissive != null && m.emissive.Length >= 3 && m.emissive[0] + m.emissive[1] + m.emissive[2] > 0.001f)
            {
                // (HDRP's emission is in nits: a lamp lens glows, it doesn't light the scene)
                mat.SetColor("_EmissiveColor", SkColor(m.emissive) * 24f);
                HDShaderUtils.ResetMaterialKeywords(mat);
                EditorUtility.SetDirty(mat);
            }
            return mat;
        }

        /// <summary>The part's meshes as one mesh on `t` (one submesh per material); the glass on its own, casting no shadow.</summary>
        static void SkinAttach(Skin s, string part, Transform t, string assetName)
        {
            if (!s.parts.TryGetValue(part, out var list)) return;
            var solid = new SortedDictionary<int, List<SkChunk>>();
            var glass = new SortedDictionary<int, List<SkChunk>>();
            foreach (var ch in list)
            {
                var into = s.d.mats[ch.mat].glass ? glass : solid;
                if (!into.TryGetValue(ch.mat, out var l)) into[ch.mat] = l = new List<SkChunk>();
                l.Add(ch);
            }
            void Make(SortedDictionary<int, List<SkChunk>> byMat, string goName, string asset, bool shadows)
            {
                if (byMat.Count == 0) return;
                var verts = new List<Vector3>(); var norms = new List<Vector3>(); var subs = new List<int[]>(); var mats = new List<Material>();
                foreach (var kv in byMat)
                {
                    var idx = new List<int>();
                    foreach (var ch in kv.Value)
                    {
                        int b = verts.Count;
                        verts.AddRange(ch.v); norms.AddRange(ch.n);
                        foreach (int k in ch.i) idx.Add(b + k);
                    }
                    subs.Add(idx.ToArray()); mats.Add(s.mats[kv.Key]);
                }
                var mesh = new Mesh { name = asset };
                if (verts.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                mesh.SetVertices(verts); mesh.SetNormals(norms);
                mesh.subMeshCount = subs.Count;
                for (int i = 0; i < subs.Count; i++) mesh.SetTriangles(subs[i], i, false);
                mesh.RecalculateBounds();
                EnsureFolder(Gen + "/Meshes");
                string path = $"{Gen}/Meshes/{asset}.asset";
                AssetDatabase.DeleteAsset(path);
                AssetDatabase.CreateAsset(mesh, path);
                var go = new GameObject(goName);
                go.transform.SetParent(t, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterials = mats.ToArray();
                if (!shadows) mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            string safe = assetName.Replace(':', '_').Replace(' ', '_');
            Make(solid, "Mesh", safe, true);
            Make(glass, "Glass", safe + "_Glass", false);
        }

        static Vector3 SkV(float[] a) => a == null || a.Length < 3 ? Vector3.zero : new Vector3(a[0], a[1], a[2]);

        /// <summary>Lays out the skin's nodes under `root` (game names for the ones the scripts know). `offsets` puts a
        /// part's geometry on a child turned by that many degrees (so a joint's zero can match the game's).</summary>
        static Dictionary<string, Transform> SkinNodes(Skin s, Transform root, Dictionary<string, string> names, Dictionary<string, float> offsets,
            Dictionary<string, Transform> pivots, Dictionary<string, string> reparent = null)
        {
            var map = new Dictionary<string, Transform>();
            var left = new List<SkNode>(s.d.nodes);
            for (int guard = 0; left.Count > 0 && guard < 64; guard++)
                for (int i = left.Count - 1; i >= 0; i--)
                {
                    var n = left[i];
                    if (string.IsNullOrEmpty(n.parent)) { map[n.name] = root; pivots[n.name] = root; left.RemoveAt(i); continue; }
                    string pn = reparent != null && reparent.TryGetValue(n.name, out var rp) ? rp : n.parent;
                    if (!map.TryGetValue(pn, out var parent)) continue;
                    string nm = names != null && names.TryGetValue(n.name, out var g) ? g : n.name;
                    var pivot = Node(parent, nm, SkV(n.pos));
                    pivots[n.name] = pivot;
                    if (offsets != null && offsets.TryGetValue(n.name, out var off))
                    {
                        var shape = Node(pivot, nm.Replace("Pivot", "") + " Shape", Vector3.zero);
                        shape.localRotation = Quaternion.Euler(-off, 0f, 0f);
                        map[n.name] = shape;
                    }
                    else map[n.name] = pivot;
                    left.RemoveAt(i);
                }
            return map;
        }

        /// <summary>The skin's rams: barrel and rod meshes on a hydraulic cylinder between the two anchors (a
        /// telescopic one's stages on a telescopic cylinder). Returns the cylinders, to pose with <see cref="ApplyRams"/>.</summary>
        static List<Component> SkinRams(Skin s, Dictionary<string, Transform> map, Dictionary<string, Transform> special = null)
        {
            var list = new List<Component>();
            for (int i = 0; i < s.d.rams.Length; i++)
            {
                var r = s.d.rams[i];
                Transform At(SkAnchor a) => a.node.StartsWith("#") ? special[a.node] : map[a.node];
                var pa = Node(At(r.a), r.name + " Base", SkV(r.a.pos));
                var pb = Node(At(r.b), r.name + " Rod", SkV(r.b.pos));
                var go = new GameObject(r.name);
                go.transform.SetParent(map.ContainsKey(r.frame) ? map[r.frame] : At(r.a), false);
                if (r.stages > 0)
                {
                    var st = new Transform[r.stages];
                    for (int j = 0; j < r.stages; j++)
                    {
                        st[j] = Node(go.transform, "Stage " + j, Vector3.zero);
                        SkinAttach(s, $"ram{i}:stage{j}", st[j], $"{s.id}_{r.name}_Stage{j}");
                    }
                    var tc = go.AddComponent<TelescopicCylinder>();
                    tc.a = pa; tc.b = pb; tc.stages = st; tc.stageLength = r.stageLen;
                    list.Add(tc);
                    continue;
                }
                var barrel = Node(go.transform, "Barrel", Vector3.zero);
                var rod = Node(go.transform, "Rod", Vector3.zero);
                SkinAttach(s, $"ram{i}:barrel", barrel, $"{s.id}_{r.name}_Barrel");
                SkinAttach(s, $"ram{i}:rod", rod, $"{s.id}_{r.name}_Rod");
                var hc = go.AddComponent<HydraulicCylinder>();
                hc.a = pa; hc.b = pb; hc.barrel = barrel; hc.rod = rod;
                list.Add(hc);
            }
            return list;
        }

        static void ApplyRams(List<Component> rams)
        {
            foreach (var c in rams)
            {
                if (c is HydraulicCylinder h) h.Apply();
                else if (c is TelescopicCylinder t) t.Apply();
            }
        }

        /// <summary>Every node's own mesh on its transform, except the ones in `skip` (wheels, parts placed elsewhere).</summary>
        static void SkinAttachAll(Skin s, Dictionary<string, Transform> map, HashSet<string> skip = null)
        {
            foreach (var part in s.parts.Keys)
            {
                if (part.StartsWith("ram") && part.Contains(":")) continue;
                if (skip != null && skip.Contains(part)) continue;
                if (map.TryGetValue(part, out var node)) SkinAttach(s, part, node, $"{s.id}_{part}");
            }
        }

        /// <summary>The wheel parts' names (every member and its steering knuckle), to leave out of the frames.</summary>
        static HashSet<string> SkinWheelParts(Skin s)
        {
            var set = new HashSet<string>();
            if (s.d.wheels != null)
                foreach (var w in s.d.wheels) foreach (var m in w.members) { set.Add(m.node); if (!string.IsNullOrEmpty(m.knuckle)) set.Add(m.knuckle); }
            return set;
        }

        /// <summary>The wheels in the game's order: front axle first, then back down the machine; left before right.</summary>
        static List<SkWheel> SkinWheelOrder(Skin s)
        {
            var order = new List<SkWheel>(s.d.wheels);
            order.Sort((a, b) =>
            {
                if (Mathf.Abs(a.center[2] - b.center[2]) > 0.05f) return b.center[2].CompareTo(a.center[2]);
                return a.center[0].CompareTo(b.center[0]);
            });
            return order;
        }

        /// <summary>
        /// A wheel's meshes (each tyre of a dual pair, and its knuckle) on `visual`. `axleTurn`: the scripts that pose
        /// a wheel visual as the collider turned 90 deg about z (DumpPickup) need its parts on an "Axle" child turned back.
        /// </summary>
        static void SkinWheelMeshes(Skin s, SkWheel w, Transform visual, bool axleTurn)
        {
            Transform holder = visual;
            if (axleTurn) { holder = Node(visual, "Axle", Vector3.zero); holder.localRotation = Quaternion.Euler(0f, 0f, -90f); }
            foreach (var m in w.members)
            {
                var mt = Node(holder, m.node, SkV(m.offset));
                SkinAttach(s, m.node, mt, $"{s.id}_{m.node}");
                if (!string.IsNullOrEmpty(m.knuckle)) SkinAttach(s, m.knuckle, mt, $"{s.id}_{m.knuckle}");
            }
        }

        static SkBox SkinBounds(Skin s, string node) => s.Box("bbox:" + node);

        /// <summary>The steel track belts (drawn and moved by TrackAnimator) on the skin's idler/sprocket loop.</summary>
        static void SkinBelts(Skin s, GameObject root, Material shoe)
        {
            if (s.d.belts == null || s.d.belts.Length == 0) return;
            var ta = root.GetComponent<TrackAnimator>();
            if (ta == null) ta = root.AddComponent<TrackAnimator>();
            ta.shoeMaterial = shoe;
            var belts = new List<TrackAnimator.Belt>();
            foreach (var sb in s.d.belts)
            {
                var loop = new Vector2[sb.loop.Length / 2];
                for (int i = 0; i < loop.Length; i++) loop[i] = new Vector2(sb.loop[i * 2], sb.loop[i * 2 + 1]);
                var cum = new float[loop.Length + 1];
                for (int i = 0; i < loop.Length; i++) cum[i + 1] = cum[i] + Vector2.Distance(loop[i], loop[(i + 1) % loop.Length]);
                var b = new TrackAnimator.Belt { lateral = sb.lateral, loop = loop, cum = cum, perimeter = cum[loop.Length], shoeWidth = sb.width, shoeThickness = sb.thick };
                b.shoes = Mathf.Max(8, Mathf.RoundToInt(b.perimeter / Mathf.Max(0.04f, sb.pitch)));
                belts.Add(b);
            }
            ta.belts = belts.ToArray();
        }

        static void SkinToolBox(Skin s, Dictionary<string, Transform> map, string box, string toolName)
        {
            var b = s.Box(box);
            if (b == null || !map.ContainsKey(b.node)) return;
            ToolBox(map[b.node], toolName, SkV(b.center), SkV(b.size), Quaternion.Euler(b.angle, 0f, 0f));
        }

        /// <summary>(Dec 2026, "make sure the players hands and feet get placed perfectly with the fingers wrapped around the controls")
        /// The fleet models have their cabs drawn in but nothing in them moves: the sticks, pedals or wheel the driver's hands and feet
        /// go on, set on the model's own cab floor (found straight down from in front of the seat).</summary>
        static void SkinCab(Transform eye, CabStyle style, FleetMats fm, string id)
        {
            if (eye == null || eye.parent == null) return;
            Transform root = eye.root;
            Vector3 F = eye.parent.forward, R = eye.parent.right;
            // the floor: the lowest of the first surfaces under a few points in front of the seat (a console or a pedal under one of
            // them stands proud of it)
            float drop = -1f;
            foreach (float x in new[] { -0.15f, 0f, 0.15f })
                foreach (float z in new[] { 0.25f, 0.45f })
                    drop = Mathf.Max(drop, SkinFloorBelow(root, eye.position + R * x + F * z, 0.6f, 2.2f));
            float above = drop > 0f ? Mathf.Clamp(drop, 0.8f, 1.5f) : 1.24f;
            Debug.Log($"[SkinCab] {id}: floor {drop:0.00} m under the eye");
            // (an excavator's feet rest flat on the floor: CabInterior, Dec 2026 "remove the feet control sticks from all excavators")
            CabInterior(eye, style, CabMatsFrom(fm, fm.dark), id, above, ownSeat: true, bare: true);
        }

        /// <summary>How far straight down (or up) from `from` the model's first surface is, past `min` (-1: none within `max`).</summary>
        static float SkinFloorBelow(Transform root, Vector3 from, float min, float max, bool upward = false)
        {
            float best = -1f;
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh = mf.sharedMesh;
                if (mesh == null) continue;
                var M = mf.transform.localToWorldMatrix;
                var vs = mesh.vertices; var tr = mesh.triangles;
                for (int i = 0; i + 2 < tr.Length; i += 3)
                {
                    Vector3 a = M.MultiplyPoint3x4(vs[tr[i]]), b = M.MultiplyPoint3x4(vs[tr[i + 1]]), c = M.MultiplyPoint3x4(vs[tr[i + 2]]);
                    // (straight down: is the point inside the triangle seen from above, and how far below)
                    float d = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
                    if (Mathf.Abs(d) < 1e-9f) continue;
                    float u = ((b.z - c.z) * (from.x - c.x) + (c.x - b.x) * (from.z - c.z)) / d;
                    float w = ((c.z - a.z) * (from.x - c.x) + (a.x - c.x) * (from.z - c.z)) / d;
                    if (u < 0f || w < 0f || u + w > 1f) continue;
                    float y = u * a.y + w * b.y + (1f - u - w) * c.y;
                    float t = upward ? y - from.y : from.y - y;
                    if (t > min && t < max && (best < 0f || t < best)) best = t;
                }
            }
            return best;
        }

        static Transform SkinMarker(Skin s, Dictionary<string, Transform> map, string name, string goName = null)
        {
            var m = s.Marker(name);
            if (m == null) return null;
            return Marker(map[m.node], goName ?? name, SkV(m.pos));
        }

        // ------------------------------------------------------------------ dump truck and articulated haulers

        static Vector3 SkCenter(SkBox b) => SkV(b.center);
        static Vector3 SkSize(SkBox b) => SkV(b.size);

        static GameObject BuildSkinHauler(HaulSpec s, FleetMats fm, Material dirt)
        {
            var k = LoadSkin(s.key);
            bool adt = k.d.kind == "adt";
            string id = k.id;
            var root = new GameObject(s.name);
            var t = root.transform;
            var rb = root.AddComponent<Rigidbody>();
            rb.mass = s.mass; rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.linearDamping = 0.05f; rb.angularDamping = 0.5f;
            float r = k.V("Z_r"), TG = k.V("Z_TG"), TW = k.V("Z_tw");

            var pivots = new Dictionary<string, Transform>();
            var map = SkinNodes(k, t, new Dictionary<string, string> { ["bed"] = "BedPivot", ["gate"] = "Tailgate", ["tractor"] = "Tractor" }, null, pivots);
            SkinAttachAll(k, map, SkinWheelParts(k));
            var bedPivot = map["bed"];

            // wheels: front axle first, then back down the truck, left before right
            var order = SkinWheelOrder(k);
            int n = order.Count;
            var visuals = new Transform[n];
            var at = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                at[i] = SkV(order[i].center);
                visuals[i] = Node(t, "Wheel Visual " + i, at[i]);
                SkinWheelMeshes(k, order[i], visuals[i], true);
            }

            // --- colliders: the chassis, the cab (and hood) / the tractor and rear frame
            float frameY, length;
            if (!adt)
            {
                var ch = k.Box("Chassis"); ColBox(t, "Chassis", SkCenter(ch), SkSize(ch));
                var cb = k.Box("Cab"); ColBox(t, "Cab Collider", SkCenter(cb), SkSize(cb));
                var hb = k.Box("Hood"); if (hb != null) ColBox(t, "Hood Collider", SkCenter(hb), SkSize(hb));
                frameY = ch.center[1];
                length = k.V("length");
            }
            else
            {
                frameY = r * 1.15f;
                var tb = SkinBounds(k, "tractor"); Vector3 tp = map["tractor"].localPosition;
                float y0 = Mathf.Max(tb.center[1] - tb.size[1] * 0.5f, r * 0.95f), y1 = tb.center[1] + tb.size[1] * 0.5f;
                ColBox(t, "Tractor Collider", tp + new Vector3(tb.center[0], (y0 + y1) * 0.5f, tb.center[2]), new Vector3(tb.size[0] * 0.9f, y1 - y0, tb.size[2]));
                var rf = SkinBounds(k, "root");
                float top = k.V("Z_bedPY") - 0.08f;
                ColBox(t, "Chassis", new Vector3(0f, (r * 0.95f + top) * 0.5f, rf.center[2]), new Vector3(TG * 0.7f, top - r * 0.95f, rf.size[2] * 0.9f));
                length = tp.z + tb.center[2] + tb.size[2] * 0.5f - (rf.center[2] - rf.size[2] * 0.5f);
            }

            float bL = k.V("Z_bedL"), bW = k.V("Z_bedW"), bH = k.V("Z_bedH");
            Vector3 boxAt, inner, volC, volS;
            if (!adt)
            {
                // the box: a flat floor (top 0.09 above the hinge), straight sides, the headboard at the front
                boxAt = new Vector3(0f, 0.1f, bL * 0.5f);
                ColBox(bedPivot, "Floor", new Vector3(0f, 0.05f, bL * 0.5f), new Vector3(bW, 0.08f, bL));
                foreach (int sd in new[] { -1, 1 })
                    ColBox(bedPivot, sd < 0 ? "Side L" : "Side R", new Vector3(sd * (bW * 0.5f - 0.03f), 0.05f + bH * 0.5f, bL * 0.5f), new Vector3(0.06f, bH, bL));
                ColBox(bedPivot, "Headboard", new Vector3(0f, bH * 0.62f, bL - 0.03f), new Vector3(bW, bH * 1.24f, 0.06f));
                inner = new Vector3(bW * 0.94f, bH, bL * 0.95f);
                volC = new Vector3(0f, bH * 0.6f, 0f); volS = new Vector3(bW * 0.95f, bH * 1.25f, bL * 0.95f);
            }
            else
            {
                // the body: a flat keel floor from the chute forward, the tail chute rising to the hinge, sides flared
                // out to the top rails, and the headboard at the front
                float fl = k.V("Z_flare"), chute = 0.9f, wB = bW - 2f * fl;
                boxAt = new Vector3(0f, 0.12f, (chute + bL) * 0.5f);
                ColBox(bedPivot, "Floor", new Vector3(0f, 0.06f, (chute + bL) * 0.5f), new Vector3(wB, 0.08f, bL - chute));
                float rise = 0.22f, slope = Mathf.Atan2(rise, chute) * Mathf.Rad2Deg, sLen = Mathf.Sqrt(rise * rise + chute * chute);
                ColBox(bedPivot, "Tail Chute", new Vector3(0f, 0.06f + rise * 0.5f, chute * 0.5f), new Vector3(wB, 0.08f, sLen), Quaternion.Euler(slope, 0f, 0f));
                float flareAng = Mathf.Atan2(fl, bH) * Mathf.Rad2Deg, sideH = Mathf.Sqrt(bH * bH + fl * fl);
                foreach (int sd in new[] { -1, 1 })
                    ColBox(bedPivot, sd < 0 ? "Side L" : "Side R", new Vector3(sd * (wB * 0.5f + fl * 0.5f + 0.025f), bH * 0.5f, bL * 0.5f), new Vector3(0.08f, sideH, bL),
                        Quaternion.Euler(0f, 0f, -sd * flareAng));
                ColBox(bedPivot, "Headboard", new Vector3(0f, bH * 0.6f, bL - 0.04f), new Vector3(bW, bH * 1.2f, 0.08f));
                inner = new Vector3(wB + fl, bH * 0.92f, (bL - chute) * 0.95f);
                volC = new Vector3(0f, bH * 0.5f, -chute * 0.25f); volS = new Vector3(bW * 0.9f, bH * 1.1f, bL - chute * 0.5f);
            }
            var box = Marker(bedPivot, "DumpBox", boxAt);
            var volGo = new GameObject("BedVolume");
            volGo.transform.SetParent(box, false);
            var vol = volGo.AddComponent<BoxCollider>();
            vol.isTrigger = true; vol.center = volC; vol.size = volS;
            var contents = Part(box, "Contents (dirt)", new Vector3(0f, 0.05f, 0f), new Vector3(inner.x, 0.04f, inner.z), dirt);
            contents.SetActive(false);
            var mound = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.DestroyImmediate(mound.GetComponent<Collider>());
            mound.name = "Contents mound";
            mound.transform.SetParent(box, false);
            mound.GetComponent<MeshRenderer>().sharedMaterial = dirt;
            mound.SetActive(false);

            var pk = root.AddComponent<DumpPickup>();
            pk.bedPivot = bedPivot; pk.bedContents = contents.transform; pk.bedMound = mound.transform; pk.bedVolume = vol;
            pk.bedInnerSize = inner;
            pk.tailgatePour = Marker(bedPivot, "PourPoint", adt ? new Vector3(0f, bH * 0.4f, -0.3f) : new Vector3(0f, 0.3f, -0.3f));
            pk.tailgate = map.TryGetValue("gate", out var gate) ? gate : null;
            pk.tailgateHeight = 0f;
            pk.maxTilt = k.V("maxTilt", 56f); // (the body's rams and clearances were checked to here)
            pk.displayName = s.display;
            pk.fuelCapacity = s.fuel; pk.fuel = s.fuel * 0.6f; pk.idleBurn = s.workBurn * 0.12f; pk.workBurn = s.workBurn;
            pk.capacity = s.capacity; pk.topSpeedKmh = s.topSpeed;
            pk.motorTorque = s.mass * 0.32f; pk.brakeTorque = s.mass * 1.3f;
            pk.transferCase = false;
            pk.rearLocked = adt;
            pk.lowGearBoost = 2.8f;
            pk.maxSteer = adt ? 36f : 34f;

            pk.wheels = new WheelCollider[n];
            pk.wheelVisuals = visuals;
            float perWheel = s.mass / n;
            for (int i = 0; i < n; i++)
            {
                var wgo = new GameObject("Wheel " + i);
                wgo.transform.SetParent(t, false);
                wgo.transform.localPosition = at[i] + Vector3.up * 0.1f;
                var wc = wgo.AddComponent<WheelCollider>();
                wc.radius = r; wc.mass = Mathf.Max(20f, s.mass / 60f); wc.suspensionDistance = 0.3f; wc.forceAppPointDistance = r * 0.5f;
                float spring = perWheel * 9.81f * 8f;
                wc.suspensionSpring = new JointSpring { spring = spring, damper = spring * 0.1f, targetPosition = 0.5f };
                var ff = wc.forwardFriction; ff.stiffness = 1.6f; wc.forwardFriction = ff;
                var sf = wc.sidewaysFriction; sf.stiffness = 1.8f; wc.sidewaysFriction = sf;
                pk.wheels[i] = wc;
            }
            FrameArticulation art = null;
            if (adt)
            {
                art = root.AddComponent<FrameArticulation>();
                art.front = map["tractor"]; art.maxAngle = pk.maxSteer; art.rate = 40f;
                art.wheelbase = at[0].z - (at[n - 1].z + at[n - 2].z) * 0.5f;
                pk.articulation = art;
            }

            // the rams (the hoist is telescopic), on the rest pose
            var rams = SkinRams(k, map);
            ApplyRams(rams);

            // the pintle hook under the back (tows the equipment trailers)
            if (s.hitch)
            {
                const float hookY = 0.56f;
                var rf = SkinBounds(k, "root");
                float back = rf.center[2] - rf.size[2] * 0.5f;
                float hy0 = adt ? frameY : r * 1.5f;
                var gh = new Geo();
                gh.Box(fm.dark, new Vector3(0f, (hy0 + hookY) * 0.5f, back - 0.02f), new Vector3(0.16f, Mathf.Max(0.1f, hy0 - hookY + 0.16f), 0.1f));
                gh.Box(fm.dark, new Vector3(0f, hookY, back - 0.13f), new Vector3(0.14f, 0.1f, 0.22f));
                gh.Cyl(fm.pin, new Vector3(0f, hookY, back - 0.22f), Quaternion.identity, 0.04f, 0.04f, 0.14f, 8);
                gh.Attach(t, id + "_Hitch");
                var hook = Marker(t, "Pintle Hook", new Vector3(0f, hookY, back - 0.22f));
                hook.gameObject.AddComponent<Hitch>().type = HitchType.Pintle;
            }

            // the cab: the eye over the driver's seat (the model has the whole interior), the way out and the camera
            var eye = SkinMarker(k, map, "CabView");
            SkinCab(eye, CabStyle.Truck, fm, id);
            Vector3 eyeRoot = t.InverseTransformPoint(eye.position);
            float halfW = TG * 0.5f + TW;
            pk.exitPoint = Marker(t, "ExitPoint", new Vector3(-halfW - 0.9f, 0f, eyeRoot.z));
            pk.vehicleCamera = VehicleCam(t, t, eye, length * 1.4f, eyeRoot.y + 1.3f);
            SkinMarker(k, map, "Exhaust0", "Exhaust");
            return root;
        }

        /// <summary>A wheel's visual on its frame (the frame it hangs off in the model), at the wheel's centre.</summary>
        static Transform SkinWheelOn(Skin s, SkWheel w, Transform root, Dictionary<string, Transform> pivots, string name, bool axleTurn)
        {
            var parent = pivots.TryGetValue(w.parent, out var pt) ? pt : root;
            var v = Node(parent, name, parent.InverseTransformPoint(root.TransformPoint(SkV(w.center))));
            SkinWheelMeshes(s, w, v, axleTurn);
            return v;
        }

        // ------------------------------------------------------------------ wheel loaders

        static GameObject BuildSkinLoader(LoaderSpec s, FleetMats fm, Material dirt)
        {
            var k = LoadSkin(s.key);
            string id = k.id;
            var root = new GameObject(s.name);
            var t = root.transform;
            var rb = root.AddComponent<Rigidbody>();
            rb.mass = s.mass; rb.angularDamping = 3f; rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            float r = k.V("Z_r"), TG = k.V("Z_TG"), TW = k.V("Z_tw");

            var names = new Dictionary<string, string> { ["front"] = "FrontGroup", ["boom"] = "ArmPivot", ["bucket"] = "BucketPivot", ["crank"] = "ZBar", ["zlink"] = "Pushrod" };
            // the bellcrank's and push rod's geometry sit on children turned onto the game's Z-bar zeroes
            var offsets = new Dictionary<string, float> { ["crank"] = k.V("crankOffset"), ["zlink"] = k.V("zlinkOffset") };
            var pivots = new Dictionary<string, Transform>();
            var map = SkinNodes(k, t, names, offsets, pivots, new Dictionary<string, string> { ["zlink"] = "boom" });
            SkinAttachAll(k, map, SkinWheelParts(k));
            var front = pivots["front"]; var armPivot = pivots["boom"]; var bucketPivot = pivots["bucket"];

            var order = SkinWheelOrder(k);
            var wheelList = new List<Transform>();
            for (int i = 0; i < order.Count; i++) wheelList.Add(SkinWheelOn(k, order[i], t, pivots, "Wheel " + i, false));

            // body collider (both frames), the cab
            float zf = float.MinValue, zr = float.MaxValue;
            foreach (var w in order) { zf = Mathf.Max(zf, w.center[2]); zr = Mathf.Min(zr, w.center[2]); }
            var col = root.AddComponent<BoxCollider>();
            col.center = new Vector3(0f, r * 1.09f, (zf + zr) * 0.5f);
            col.size = new Vector3((TG + TW) * 0.92f, r * 2.18f, zf - zr + r * 2f);
            var cb = k.Box("Cab"); ColBox(t, "Cab", SkCenter(cb), SkSize(cb));

            // the bucket's working points: the cutting edge, the load in it
            var bucket = map["bucket"];
            var tip = SkinMarker(k, map, "BucketTip");
            var mound = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.DestroyImmediate(mound.GetComponent<Collider>());
            mound.name = "Bucket Load (dirt)";
            mound.transform.SetParent(bucket, false);
            mound.transform.localPosition = SkV(k.Marker("BucketLoad").pos);
            mound.transform.localScale = new Vector3(k.V("loadSx"), k.V("loadSy"), k.V("loadSz"));
            mound.GetComponent<MeshRenderer>().sharedMaterial = dirt;
            mound.SetActive(false);
            SkinToolBox(k, map, "Arms", "Arms");
            SkinToolBox(k, map, "Bucket", "Bucket");

            // the Z-bar: bellcrank and push rod follow the bucket
            var zl = root.AddComponent<ZBarLinkage>();
            zl.bucketPivot = bucketPivot; zl.bellcrank = pivots["crank"]; zl.pushrod = pivots["zlink"];
            zl.tip = new Vector2(k.V("zTipZ"), k.V("zTipY")); zl.pivot = new Vector2(k.V("zPivZ"), k.V("zPivY"));
            zl.lowerArm = k.V("zLower"); zl.rodLength = k.V("zRod"); zl.ear = new Vector2(k.V("zEarZ"), k.V("zEarY"));

            var ar = root.AddComponent<FrameArticulation>();
            ar.front = front; ar.maxAngle = 38f; ar.rate = 50f; ar.wheelbase = zf - zr;

            var ld = root.AddComponent<FrontLoader>();
            ld.displayName = s.display;
            ld.fuelCapacity = s.fuel; ld.fuel = s.fuel * 0.8f; ld.idleBurn = s.workBurn * 0.2f; ld.workBurn = s.workBurn;
            ld.driveSpeed = s.drive; ld.reverseSpeed = s.reverse; ld.turnSpeed = s.turn; ld.turnInPlace = false;
            ld.centerOfMass = new Vector3(0f, r * 0.9f, (zf + zr) * 0.5f - (zf - zr) * 0.2f);
            ld.armPivot = armPivot; ld.bucketPivot = bucketPivot; ld.bucketTip = tip; ld.bucketLoadVisual = mound.transform;
            ld.wheelVisuals = wheelList.ToArray(); ld.wheelRadius = r; ld.bucketCapacity = s.bucket;
            ld.bucketMouth = new Vector3(0f, 0.7f, 0.8f).normalized;
            ld.articulation = ar;
            ld.fillRate = 0.7f * s.bucket / 0.9f; ld.curlFillRate = 0.35f * s.bucket / 0.9f; ld.dumpRate = 0.9f * s.bucket / 0.9f;
            // the arms' and bucket's travel: what the model's linkage reaches without stretching (and was checked clear)
            ld.armRange = new Vector2(k.V("armMin"), k.V("armMax"));
            ld.tiltRange = new Vector2(k.V("tiltMin"), k.V("tiltMax"));
            ld.dumpAngle = ld.tiltRange.y - 15f;

            var rams = SkinRams(k, map);
            armPivot.localRotation = Quaternion.identity; bucketPivot.localRotation = Quaternion.identity; front.localRotation = Quaternion.identity;
            zl.Solve();
            ApplyRams(rams);

            var eye = SkinMarker(k, map, "CabView");
            SkinCab(eye, CabStyle.Loader, fm, id);
            Vector3 eyeRoot = t.InverseTransformPoint(eye.position);
            float halfW = TG * 0.5f + TW;
            ld.exitPoint = Marker(t, "ExitPoint", new Vector3(-halfW - 0.8f, 0f, eyeRoot.z));
            float k2 = r / 0.55f;
            ld.vehicleCamera = VehicleCam(t, t, eye, 9f * k2, 3.2f * k2);
            SkinMarker(k, map, "Exhaust0", "Exhaust");
            return root;
        }

        // ------------------------------------------------------------------ crawler dozers

        class SkinDozerSpec { public string key, name; public float tonnes, fuel, workBurn, drive, bladeCapacity; }

        /// <summary>The skin that replaces each dozer: the small crawler and the heavy fleet's two.</summary>
        static readonly SkinDozerSpec SmallDozerSkin = new SkinDozerSpec { key = "dozer8", name = "Bulldozer (small crawler)", tonnes = 8.5f, fuel = 200f, workBurn = 14f, drive = 2.6f, bladeCapacity = 2.2f };
        static SkinDozerSpec DozerSkin(DozerCfg c) => c.id switch
        {
            "Dozer22" => new SkinDozerSpec { key = "dozer22", name = c.name, tonnes = c.tonnes, fuel = c.fuel, workBurn = c.workBurn, drive = c.drive, bladeCapacity = c.bladeCapacity },
            "Dozer66" => new SkinDozerSpec { key = "dozer66", name = c.name, tonnes = c.tonnes, fuel = c.fuel, workBurn = c.workBurn, drive = c.drive, bladeCapacity = c.bladeCapacity },
            _ => null,
        };

        static GameObject BuildSkinDozer(SkinDozerSpec c, FleetMats fm)
        {
            var k = LoadSkin(c.key);
            string id = k.id;
            var root = new GameObject(c.name);
            var t = root.transform;
            var pivots = new Dictionary<string, Transform>();
            var map = SkinNodes(k, t, new Dictionary<string, string> { ["push"] = "PushArms", ["rip"] = "RipperArms" }, null, pivots);
            // (Dec 2026, "make sure ... the multi tilt on the dozers" works) the blade is cut out of the push frame's mesh (the triangles
            // from its back face forward), to tilt on the frame's centre ball while the frame stays
            var bm = k.Marker("Blade");
            List<SkChunk> bladeChunks = null;
            if (bm != null && bm.node == "push" && k.parts.TryGetValue("push", out var pushParts))
            {
                float zCut = bm.pos[2] - k.V("bladeDepth", 0.4f) * 0.5f - 0.1f;
                bladeChunks = new List<SkChunk>();
                var frameChunks = new List<SkChunk>();
                foreach (var ch in pushParts)
                {
                    var bi = new List<int>(); var fi = new List<int>();
                    for (int i = 0; i + 2 < ch.i.Length; i += 3)
                    {
                        float cz = (ch.v[ch.i[i]].z + ch.v[ch.i[i + 1]].z + ch.v[ch.i[i + 2]].z) / 3f;
                        var into = cz > zCut ? bi : fi;
                        into.Add(ch.i[i]); into.Add(ch.i[i + 1]); into.Add(ch.i[i + 2]);
                    }
                    if (bi.Count > 0) bladeChunks.Add(new SkChunk { name = "pushBlade", mat = ch.mat, v = ch.v, n = ch.n, i = bi.ToArray() });
                    if (fi.Count > 0) frameChunks.Add(new SkChunk { name = "push", mat = ch.mat, v = ch.v, n = ch.n, i = fi.ToArray() });
                }
                if (bladeChunks.Count == 0) bladeChunks = null;
                else { k.parts["push"] = frameChunks; k.parts["pushBlade"] = bladeChunks; }
            }
            SkinAttachAll(k, map);
            SkinBelts(k, root, fm.shoe);
            var arms = pivots["push"];
            // the blade is part of the push frame in the model (one rigid C-frame): an empty swivel at its bottom, so
            // the script's tilt / angle (off: the frame doesn't swivel) never fight the arms' lift
            var bladeGrp = SkinMarker(k, map, "Blade");
            if (bladeChunks != null) SkinAttach(k, "pushBlade", Node(bladeGrp, "Blade Shape", -SkV(bm.pos)), $"{id}_Blade");
            var bladeEdge = SkinMarker(k, map, "BladeEdge");
            var bx = k.Box("BladeBox");
            ToolBox(arms, "Blade", SkCenter(bx), SkSize(bx), Quaternion.identity);
            if (bladeChunks != null)
            {
                // (the edge and the blade's box tilt with it)
                bladeEdge.SetParent(bladeGrp, true);
                var tb = arms.Find("Tool Blade"); if (tb != null) tb.SetParent(bladeGrp, true);
            }
            var seat = SkinMarker(k, map, "CabView");
            SkinCab(seat, CabStyle.Dozer, fm, id);
            var exhaust = SkinMarker(k, map, "Exhaust0", "Exhaust");

            var dz = root.AddComponent<Bulldozer>();
            dz.displayName = c.name;
            dz.fuelCapacity = c.fuel; dz.fuel = c.fuel * 0.8f; dz.idleBurn = c.workBurn * 0.2f; dz.workBurn = c.workBurn;
            dz.driveSpeed = c.drive; dz.reverseSpeed = c.drive * 1.15f; dz.turnSpeed = c.tonnes > 40f ? 22f : c.tonnes > 15f ? 30f : 35f; dz.turnInPlace = true;
            dz.acceleration = c.tonnes > 40f ? 1.6f : 2.2f;
            var body = k.Box("Body");
            dz.centerOfMass = new Vector3(0f, body.center[1] * 0.55f, 0f);
            dz.blade = bladeGrp; dz.bladeSwivel = bladeGrp; dz.bladeEdge = bladeEdge; dz.liftPivot = arms;
            dz.bladeWidth = k.V("Z_bladeW") * 0.94f; dz.heapCapacity = c.bladeCapacity; dz.pushAhead = k.V("bladeDepth") * 0.8f + 0.45f;
            dz.bladeRange = new Vector2(k.V("bladeMinH"), k.V("bladeMaxH"));
            dz.bladeSpeed = c.tonnes > 40f ? 0.6f : 0.55f;
            // (tilt on all of them)
            // (Dec 2026, "the blade on the dozers also does not swivel now left and right.") and swivel on all of them too, as the dozers
            // did before the new models: the 22 t's and the 66.5 t's were set not to (semi-U and U blades on C-frames), so G / H and the
            // bumpers did nothing on them. The blade's own mesh is on the swivel, so the blade as drawn turns; the biggest a little less
            dz.maxTilt = bladeChunks != null ? (c.tonnes > 40f ? 6f : 8f) : 0f; dz.maxAngle = bladeChunks != null ? (c.tonnes > 40f ? 20f : 25f) : 0f;
            if (pivots.TryGetValue("rip", out var rip))
            {
                dz.ripperPivot = rip; dz.ripperShank = null;
                var tips = new List<Transform>();
                for (int i = 0; i < (int)k.V("ripTips"); i++) tips.Add(SkinMarker(k, map, "RipperTip" + i, "RipperTip"));
                dz.ripperTips = tips.ToArray();
                dz.ripperRange = new Vector2(0f, 40f); // (0 = carried up, + = down into the ground; checked clear to 40)
                dz.ripRadius = tips.Count == 1 ? 0.55f : 0.32f;
            }
            var rams = SkinRams(k, map);
            ApplyRams(rams);

            var rb = root.GetComponent<Rigidbody>(); if (rb == null) rb = root.AddComponent<Rigidbody>();
            rb.mass = c.tonnes * 1000f; rb.angularDamping = 3f; rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            SkinGroundBox(root, body);

            float halfW = k.V("Z_TG") * 0.5f + k.V("Z_sw");
            dz.exitPoint = Marker(t, "ExitPoint", new Vector3(-(halfW + 1.3f), 0f, t.InverseTransformPoint(seat.position).z));
            dz.vehicleCamera = VehicleCam(t, t, seat, k.V("Z_bladeW") * 2.4f + 4f, body.center[1] + body.size[1] * 0.5f + 1.5f);
            return root;
        }

        /// <summary>A body collider from the ground up to the top of a box (the crawlers and skid steers rest on it).</summary>
        static BoxCollider SkinGroundBox(GameObject root, SkBox b)
        {
            float top = b.center[1] + b.size[1] * 0.5f;
            var col = root.AddComponent<BoxCollider>();
            col.center = new Vector3(b.center[0], top * 0.5f, b.center[2]);
            col.size = new Vector3(b.size[0], top, b.size[2]);
            return col;
        }

        // ------------------------------------------------------------------ skid steers

        static string SkidSkinKey(SkidCfg c) => c.id switch { "SkidWheel" => "skidWheel", "SkidTrack" => "skidTrack", _ => null };

        static GameObject BuildSkinSkid(SkidCfg c, FleetMats fm, string key)
        {
            var k = LoadSkin(key);
            string id = k.id;
            var root = new GameObject(c.name);
            var t = root.transform;
            var pivots = new Dictionary<string, Transform>();
            var map = SkinNodes(k, t, new Dictionary<string, string> { ["arm"] = "ArmPivot", ["coupler"] = "BucketPivot" }, null, pivots);
            bool tracked = k.V("Z_tracked", c.tracked ? 1f : 0f) > 0.5f || c.tracked;
            // tyres roll (the script spins their visuals); a tracked machine's sprockets stay on the frame
            var wheels = new List<Transform>();
            if (!tracked)
            {
                SkinAttachAll(k, map, SkinWheelParts(k));
                var order = SkinWheelOrder(k);
                for (int i = 0; i < order.Count; i++) wheels.Add(SkinWheelOn(k, order[i], t, pivots, "Wheel " + i, false));
            }
            else
            {
                // (Dec 2026, "skid steer tracks arent moving when tracking") the model's rubber tracks were one fixed mesh on the frame: they
                // never moved. They're taken out and drawn instead as live belts (TrackAnimator) on the same loop round the sprocket and
                // idler, rubber, running as far as each side of the machine goes; the sprocket hubs turn with them
                var tire = System.Array.FindIndex(k.d.mats, mm => mm.name == "tire");
                var trackChunks = new List<SkChunk>();
                if (tire >= 0 && k.parts.TryGetValue("root", out var rootChunks))
                {
                    trackChunks = rootChunks.FindAll(ch => ch.mat == tire);
                    rootChunks.RemoveAll(ch => ch.mat == tire);
                }
                SkinAttachAll(k, map);
                float hubR = 0.27f;
                foreach (int side in new[] { -1, 1 })
                {
                    Vector3 lo = Vector3.positiveInfinity, hi = Vector3.negativeInfinity;
                    foreach (var ch in trackChunks) foreach (var p in ch.v) if (p.x * side > 0f) { lo = Vector3.Min(lo, p); hi = Vector3.Max(hi, p); }
                    if (float.IsInfinity(lo.x)) continue;
                    float r = (hi.y - lo.y) * 0.5f, cy = lo.y + r;
                    // (the plates' middle a little in from the outside of the model's track, the lugs standing out to it)
                    float rr = r - 0.025f;
                    hubR = rr;
                    TrackAnimator.AddBelt(root, k.mats[tire], (lo.x + hi.x) * 0.5f, hi.x - lo.x, 0.03f, 0.09f,
                        new Vector3(lo.z + r, cy, rr), new Vector3(hi.z - r, cy, rr));
                    Debug.Log($"[SkinSkid] {id}: live {(side < 0 ? "left" : "right")} track, {hi.x - lo.x:0.00} m wide, round wheels at {lo.z + r:0.00} and {hi.z - r:0.00} m, radius {rr:0.00} m");
                }
                var ta = root.GetComponent<TrackAnimator>();
                if (ta != null)
                {
                    ta.rubber = true;
                    var hubs = new List<Transform>();
                    foreach (var n in new[] { "spL", "spR" }) if (pivots.TryGetValue(n, out var hub) && hub != null) hubs.Add(hub);
                    ta.sprockets = hubs.ToArray();
                    ta.sprocketRadius = Mathf.Max(0.1f, hubR);
                }
            }
            var armPivot = pivots["arm"]; var bucketPivot = pivots["coupler"];
            SkinToolBox(k, map, "Arms", "Arms");
            SkinToolBox(k, map, "Bucket", "Bucket");
            var tip = SkinMarker(k, map, "BucketTip");
            var mound = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.DestroyImmediate(mound.GetComponent<Collider>());
            mound.name = "Bucket Load (dirt)";
            mound.transform.SetParent(bucketPivot, false);
            mound.transform.localPosition = SkV(k.Marker("BucketLoad").pos);
            mound.transform.localScale = new Vector3(k.V("loadSx"), k.V("loadSy"), k.V("loadSz"));
            mound.GetComponent<MeshRenderer>().sharedMaterial = fm.dirt;
            mound.SetActive(false);
            var seat = SkinMarker(k, map, "CabView");
            SkinCab(seat, CabStyle.SkidSteer, fm, id);
            SkinMarker(k, map, "Exhaust0", "Exhaust");

            var ld = root.AddComponent<FrontLoader>();
            ld.displayName = c.name;
            ld.fuelCapacity = c.fuel; ld.fuel = c.fuel * 0.8f; ld.idleBurn = c.burn * 0.2f; ld.workBurn = c.burn;
            ld.driveSpeed = c.drive; ld.reverseSpeed = c.drive * 0.85f; ld.turnSpeed = c.turn; ld.turnInPlace = true; ld.skidSteer = true;
            ld.acceleration = 3f;
            ld.armPivot = armPivot; ld.bucketPivot = bucketPivot; ld.bucketTip = tip; ld.bucketLoadVisual = mound.transform;
            ld.bucketMouth = new Vector3(0f, 0.94f, 0.35f).normalized;
            ld.wheelVisuals = tracked ? null : wheels.ToArray(); ld.wheelRadius = Mathf.Max(0.1f, k.V("Z_r"));
            ld.bucketCapacity = c.capacity; ld.fillRate = c.capacity * 0.9f; ld.curlFillRate = c.capacity * 0.45f; ld.dumpRate = c.capacity * 1.3f;
            // the travel the model was checked over: arms 0 (down) to 60, the bucket held between curl and dump at any height
            ld.armSpeed = 30f; ld.tiltSpeed = 60f;
            ld.armRange = new Vector2(k.V("armMin"), k.V("armMax"));
            ld.tiltRange = new Vector2(k.V("tiltMin"), k.V("tiltMax"));
            ld.dumpAngle = ld.tiltRange.y - 14f;
            var rams = SkinRams(k, map);
            armPivot.localRotation = Quaternion.identity; bucketPivot.localRotation = Quaternion.identity;
            ApplyRams(rams);

            var rb = root.GetComponent<Rigidbody>(); if (rb == null) rb = root.AddComponent<Rigidbody>();
            rb.mass = c.tonnes * 1000f; rb.angularDamping = 3f; rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            var body = k.Box("Body");
            SkinGroundBox(root, body);
            ld.centerOfMass = new Vector3(0f, body.center[1] * 0.6f, body.center[2] - body.size[2] * 0.1f);
            float width = body.size[0];
            ld.exitPoint = Marker(t, "ExitPoint", new Vector3(-(width * 0.5f + 0.9f), 0f, 0f));
            ld.vehicleCamera = VehicleCam(t, t, seat, body.size[2] * 2.2f + 3f, body.center[1] + body.size[1] * 0.5f + 1.6f);
            return root;
        }

        // ------------------------------------------------------------------ road trucks (shared): wheels, chassis, cab

        /// <summary>
        /// A road truck's running gear on the skin: wheel visuals (front axle first, left before right), wheel
        /// colliders, and the chassis / cab / hood colliders from the model. Fills in the script's wheel arrays.
        /// </summary>
        static void SkinRoadGear(Skin k, Transform t, DumpPickup pk, float mass, float wheelMass, System.Action<WheelCollider> tune = null)
        {
            float r = k.V("Z_r");
            var order = SkinWheelOrder(k);
            int n = order.Count;
            pk.wheels = new WheelCollider[n];
            pk.wheelVisuals = new Transform[n];
            float perWheel = mass / n;
            for (int i = 0; i < n; i++)
            {
                Vector3 at = SkV(order[i].center);
                var v = Node(t, "Wheel Visual " + i, at);
                SkinWheelMeshes(k, order[i], v, true);
                pk.wheelVisuals[i] = v;
                var wgo = new GameObject("Wheel " + i);
                wgo.transform.SetParent(t, false);
                wgo.transform.localPosition = at + Vector3.up * 0.1f;
                var wc = wgo.AddComponent<WheelCollider>();
                wc.radius = r; wc.mass = wheelMass; wc.suspensionDistance = 0.3f; wc.forceAppPointDistance = r * 0.5f;
                float spring = perWheel * 9.81f * 8f;
                wc.suspensionSpring = new JointSpring { spring = spring, damper = spring * 0.1f, targetPosition = 0.5f };
                var ff = wc.forwardFriction; ff.stiffness = 1.6f; wc.forwardFriction = ff;
                var sf = wc.sidewaysFriction; sf.stiffness = 1.8f; wc.sidewaysFriction = sf;
                tune?.Invoke(wc);
                pk.wheels[i] = wc;
            }
            var ch = k.Box("Chassis"); if (ch != null) ColBox(t, "Chassis", SkCenter(ch), SkSize(ch));
            var cb = k.Box("Cab"); if (cb != null) ColBox(t, "Cab Collider", SkCenter(cb), SkSize(cb));
            var hb = k.Box("Hood"); if (hb != null) ColBox(t, "Hood Collider", SkCenter(hb), SkSize(hb));
        }

        static Transform SkinPintle(Skin k, Transform t, Vector3 at, FleetMats fm, string id, bool build)
        {
            if (build)
            {
                var gh = new Geo();
                gh.Box(fm.dark, at + new Vector3(0f, 0f, 0.12f), new Vector3(0.14f, 0.1f, 0.22f));
                gh.Cyl(fm.pin, at, Quaternion.identity, 0.04f, 0.04f, 0.14f, 8);
                gh.Attach(t, id + "_Hitch");
            }
            var hook = Marker(t, "Pintle Hook", at);
            hook.gameObject.AddComponent<Hitch>().type = HitchType.Pintle;
            return hook;
        }

        // ------------------------------------------------------------------ the starter pickup

        static GameObject BuildSkinPickup(FleetMats fm, Material dirt)
        {
            var k = LoadSkin("pickup");
            string id = k.id;
            const float mass = 2680f;
            var root = new GameObject("GMT400 3/4-Ton 4x4 Pickup");
            var t = root.transform;
            var pivots = new Dictionary<string, Transform>();
            var map = SkinNodes(k, t, new Dictionary<string, string> { ["bed"] = "BedPivot (hinge)", ["gate"] = "Tailgate Hinge", ["tidy"] = "Tidy tank", ["gnBall"] = "Gooseneck Ball" }, null, pivots);
            SkinAttachAll(k, map, SkinWheelParts(k));
            var bedPivot = map["bed"];

            // the rear hitch ball (pintle hook point) and the gooseneck ball in the bed (fitted when towing a gooseneck)
            SkinPintle(k, t, SkV(k.Marker("RearHitch").pos), fm, id, false);
            var gooseHitch = SkinMarker(k, map, "GooseBall", "Gooseneck Hitch");
            gooseHitch.gameObject.AddComponent<Hitch>().type = HitchType.Gooseneck;

            // the dump box: floor (top 0.10 over the hinge), sides, headboard; the tailgate on its top hinge
            float bl = k.V("Z_bedL"), bw = k.V("Z_bedW"), bh = k.V("Z_bedH");
            var bed = Marker(bedPivot, "DumpBox", new Vector3(0f, 0.1f, bl * 0.5f));
            ColBox(bed, "Floor", new Vector3(0f, -0.05f, 0f), new Vector3(bw, 0.08f, bl));
            foreach (int sd in new[] { -1, 1 }) ColBox(bed, sd < 0 ? "Side L" : "Side R", new Vector3(sd * (bw * 0.5f - 0.025f), bh * 0.5f - 0.05f, 0f), new Vector3(0.06f, bh, bl));
            ColBox(bed, "Headboard", new Vector3(0f, bh * 0.5f - 0.03f, bl * 0.5f - 0.03f), new Vector3(bw, bh + 0.02f, 0.06f));
            Vector3 inner = new Vector3(bw - 0.12f, bh - 0.06f, bl - 0.1f);
            var volGo = new GameObject("BedVolume");
            volGo.transform.SetParent(bed, false);
            var vol = volGo.AddComponent<BoxCollider>();
            vol.isTrigger = true; vol.center = new Vector3(0f, bh * 0.6f, 0f); vol.size = new Vector3(inner.x, bh * 1.3f, inner.z);
            var contents = Part(bed, "Contents (dirt)", new Vector3(0f, 0.05f, 0f), new Vector3(inner.x, 0.04f, inner.z), dirt);
            contents.SetActive(false);
            var mound = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.DestroyImmediate(mound.GetComponent<Collider>());
            mound.name = "Contents mound";
            mound.transform.SetParent(bed, false);
            mound.GetComponent<MeshRenderer>().sharedMaterial = dirt;
            mound.SetActive(false);

            // the tidy tank strapped at the front of the box (its own node: the script shows or hides it)
            var tank = map["tidy"].gameObject.AddComponent<FuelTank>();
            tank.label = "Tidy tank"; tank.capacity = Mathf.Max(100f, k.V("Z_tidyL", 420f)); tank.liters = tank.capacity; tank.hoseReach = 12f;

            var pk = root.AddComponent<DumpPickup>();
            pk.displayName = "GMT400 3/4-Ton 4x4 Pickup";
            pk.fuelCapacity = 130f; pk.fuel = 90f; pk.idleBurn = 2.2f; pk.workBurn = 18f;
            // (Dec 2026, "i filled the 10 ton dump truck up to the brim and its only says like half full") a box's size is the dirt it
            // holds filled level with the top of its sides, measured by filling each one with dirt (the specs test): dirt is counted as it
            // lies in the ground, and loose in a box it takes about a third more room, so the old numbers (the boxes' outsides, heaped)
            // read half full at the brim. Heaped up over the sides it holds more and reads over 100 %
            pk.capacity = 2.0f; pk.topSpeedKmh = 105f; // (the box's own size, the tidy tank out: 1.46 m3 with it in)
            pk.motorTorque = mass * 0.45f; pk.brakeTorque = mass * 1.35f;
            pk.transferCase = true; pk.lowRange = 2.6f; pk.lowRangeTopKmh = 38f; pk.driveMode = DumpPickup.DriveMode.FourHigh; pk.lowGearBoost = 1.8f;
            pk.bedPivot = bedPivot; pk.bedContents = contents.transform; pk.bedMound = mound.transform; pk.bedVolume = vol;
            pk.bedInnerSize = inner;
            pk.tailgatePour = Marker(bedPivot, "PourPoint", new Vector3(0f, 0.25f, -0.25f));
            pk.tailgate = map["gate"];
            pk.tidyTank = tank; pk.tidyTankLength = k.V("tidyLen", 0.6f); pk.tidyTankFitted = true;
            pk.gooseneckBall = map["gnBall"].gameObject; pk.gooseneckFitted = false;
            pk.maxTilt = k.V("maxTilt", 45f);

            var rb = root.GetComponent<Rigidbody>(); if (rb == null) rb = root.AddComponent<Rigidbody>();
            rb.mass = mass; rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.linearDamping = 0.05f; rb.angularDamping = 0.5f;
            SkinRoadGear(k, t, pk, mass, 45f, wc =>
            {
                var ff = wc.forwardFriction; ff.extremumSlip = 0.35f; ff.extremumValue = 1f; ff.asymptoteSlip = 1.2f; ff.asymptoteValue = 0.85f; wc.forwardFriction = ff;
            });
            ApplyRams(SkinRams(k, map));

            var seat = SkinMarker(k, map, "CabView");
            SkinCab(seat, CabStyle.Truck, fm, id);
            var eyeRoot = t.InverseTransformPoint(seat.position);
            pk.exitPoint = Marker(t, "ExitPoint", new Vector3(-k.V("Z_TG") * 0.5f - k.V("Z_tw") - 0.9f, 0f, eyeRoot.z));
            pk.vehicleCamera = VehicleCam(t, t, seat, 8f, 2.6f);
            SkinMarker(k, map, "Exhaust0", "Exhaust");
            return root;
        }

        // ------------------------------------------------------------------ water truck and line truck

        static string TruckSkinKey(TruckSpec s) => s.water ? "water" : s.line ? "line" : null;

        static GameObject BuildSkinTruck(TruckSpec s, FleetMats fm, string key)
        {
            var k = LoadSkin(key);
            string id = k.id;
            var root = new GameObject(s.name);
            var t = root.transform;
            var rb = root.AddComponent<Rigidbody>();
            rb.mass = s.mass; rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.linearDamping = 0.05f; rb.angularDamping = 0.5f;
            var pivots = new Dictionary<string, Transform>();
            var names = new Dictionary<string, string> { ["reel"] = "Hose Reel", ["turret"] = "Line Turret", ["boom"] = "Line Boom", ["tele"] = "Line Boom Telescope", ["plat"] = "Work Platform", ["poles"] = "Pole Rack" };
            var map = SkinNodes(k, t, names, null, pivots);
            var skip = SkinWheelParts(k);
            for (int i = 0; i < 4; i++) skip.Add("pole" + i);
            SkinAttachAll(k, map, skip);

            DumpPickup pk;
            if (s.water)
            {
                var wt = root.AddComponent<WaterTruck>();
                wt.tankCapacity = s.capacity;
                wt.reel = map["reel"];
                wt.reelOut = SkinMarker(k, map, "HoseOut", "Hose Out");
                wt.hatch = SkinMarker(k, map, "Hatch", "Fill Hatch");
                wt.pumpAt = SkinMarker(k, map, "Pump");
                // the pump / reel control panel at the back (the levers on the model): walk up to it to work them
                var pgo = new GameObject("Pump Panel");
                pgo.transform.SetParent(t, false);
                pgo.transform.localPosition = SkV(k.Marker("Panel").pos);
                var pc = pgo.AddComponent<BoxCollider>(); pc.isTrigger = true; pc.size = new Vector3(0.7f, 0.7f, 0.5f);
                pgo.AddComponent<WaterPanel>().truck = wt;
                wt.panel = pgo.transform;
                var tk = k.Box("Tank"); ColBox(t, "Tank Collider", SkCenter(tk), SkSize(tk));
                var rl = k.Box("Reel"); ColBox(map["reel"], "Reel Collider", SkCenter(rl), SkSize(rl));
                pk = wt;
            }
            else
            {
                var lt = root.AddComponent<LineTruck>();
                var body = k.Box("Body"); ColBox(t, "Body Collider", SkCenter(body), SkSize(body));
                // the four poles on the rack, each on its own (the script shows as many as are in stock)
                var rack = map["poles"];
                var stock = Node(rack, "Rack Poles", Vector3.zero);
                for (int i = 0; i < 4; i++) { var pn = Node(stock, "Pole " + i, Vector3.zero); SkinAttach(k, "pole" + i, pn, $"{id}_Pole{i}"); }
                lt.rackPoles = stock;
                // the boom: the truck works out swing / lift / extension, the adapter puts the model's boom there
                lt.turret = null; lt.boom = null; lt.boomExt = null; lt.boomExt2 = null;
                lt.boomTip = SkinMarker(k, map, "BoomTip", "Boom Tip");
                lt.baseBoom = k.V("baseBoom", 3f); lt.maxExtend = k.V("maxExtend", 2f);
                var adapt = root.AddComponent<LineBoomSkin>();
                adapt.truck = lt; adapt.turret = map["turret"]; adapt.boom = map["boom"]; adapt.tele = map["tele"]; adapt.platform = map["plat"];
                adapt.teleRest = map["tele"].localPosition; adapt.teleDir = new Vector3(k.V("teleDirX"), k.V("teleDirY"), k.V("teleDirZ", -1f)); adapt.teleTravel = k.V("maxExtend", 2f);
                var outs = new List<Transform>(); var rest = new List<Vector3>();
                foreach (var onm in new[] { "oFL", "oFR", "oRL", "oRR" }) if (map.TryGetValue(onm, out var ot)) { outs.Add(ot); rest.Add(ot.localPosition); }
                adapt.outriggers = outs.ToArray(); adapt.outriggerRest = rest.ToArray(); adapt.outriggerTravel = k.V("outTravel", 0.345f);
                // the auger hung off the boom tip, and the pole on the line while one's set (the game's own)
                var wood = fm.Paint(new Color(0.36f, 0.26f, 0.17f));
                var auger = Marker(t, "Auger", lt.boomTip.localPosition);
                var aspin = Marker(auger, "Auger Spin", Vector3.zero);
                var ga = new Geo();
                ga.Cyl(fm.dark, new Vector3(0f, -0.15f, 0f), Quaternion.identity, 0.16f, 0.16f, 0.3f, 12);
                ga.Cyl(fm.chrome, new Vector3(0f, -0.55f, 0f), Quaternion.identity, 0.06f, 0.06f, 0.6f, 8);
                ga.Cyl(fm.dark, new Vector3(0f, -1.55f, 0f), Quaternion.identity, 0.09f, 0.09f, 1.5f, 10);
                for (int i = 0; i < 14; i++)
                    ga.Box(fm.wear, new Vector3(Mathf.Cos(i * 1.05f) * 0.17f, -0.9f - i * 0.1f, Mathf.Sin(i * 1.05f) * 0.17f), new Vector3(0.3f, 0.03f, 0.2f), Quaternion.Euler(0f, -i * 60f, 18f));
                ga.Cyl(fm.dark, new Vector3(0f, -2.3f, 0f), Quaternion.identity, 0.02f, 0.12f, 0.2f, 8);
                ga.Attach(aspin, id + "_Auger");
                var lift = Marker(t, "Pole On The Line", Vector3.zero);
                var gl = new Geo();
                gl.Cyl(wood, Vector3.zero, Quaternion.identity, 0.14f, 0.12f, FPSBase.World.PowerLine.PoleLength, 10);
                gl.Box(wood, new Vector3(0f, FPSBase.World.PowerLine.PoleLength * 0.5f - (FPSBase.World.PowerLine.Above - FPSBase.World.PowerLine.ArmY), 0f), new Vector3(2.6f, 0.11f, 0.09f));
                gl.Attach(lift, id + "_LiftPole");
                lt.auger = auger; lt.augerSpin = aspin; lt.liftPole = lift;
                lt.outriggers = null;
                pk = lt;
            }

            float load = s.water ? s.capacity * 1000f : 2000f, pullMass = s.mass + load;
            pk.displayName = s.name;
            pk.fuelCapacity = s.fuel; pk.fuel = s.fuel * 0.6f; pk.idleBurn = s.workBurn * 0.12f; pk.workBurn = s.workBurn;
            pk.capacity = s.capacity; pk.topSpeedKmh = s.topSpeed;
            pk.motorTorque = pullMass * 0.32f; pk.brakeTorque = pullMass * 1.3f;
            pk.transferCase = false;
            pk.rearLocked = k.d.wheels.Length > 4;
            pk.lowGearBoost = 2.8f;
            SkinRoadGear(k, t, pk, pullMass, Mathf.Max(20f, s.mass / 60f));
            var rams = SkinRams(k, map);
            ApplyRams(rams);
            var rf = SkinBounds(k, "root");
            SkinPintle(k, t, new Vector3(0f, 0.56f, rf.center[2] - rf.size[2] * 0.5f - 0.22f), fm, id, true);

            var seat = SkinMarker(k, map, "CabView");
            SkinCab(seat, CabStyle.Truck, fm, id);
            var eyeRoot = t.InverseTransformPoint(seat.position);
            pk.exitPoint = Marker(t, "ExitPoint", new Vector3(-k.V("Z_TG") * 0.5f - k.V("Z_tw") - 0.9f, 0f, eyeRoot.z));
            pk.vehicleCamera = VehicleCam(t, t, seat, k.V("length", 8f) * 1.5f, eyeRoot.y + 2.4f);
            SkinMarker(k, map, "Exhaust0", "Exhaust");
            return root;
        }

        /// <summary>Lays out one branch of the skin's nodes: `rootNode` becomes `root`, and only the nodes `include` takes.</summary>
        static Dictionary<string, Transform> SkinBranch(Skin s, string rootNode, Transform root, System.Func<string, bool> include, Dictionary<string, string> names = null)
        {
            var map = new Dictionary<string, Transform> { [rootNode] = root };
            var left = s.d.nodes.Where(n => n.name != rootNode && include(n.name)).ToList();
            for (int guard = 0; left.Count > 0 && guard < 64; guard++)
                for (int i = left.Count - 1; i >= 0; i--)
                {
                    var n = left[i];
                    if (!map.TryGetValue(n.parent ?? "", out var parent)) continue;
                    string nm = names != null && names.TryGetValue(n.name, out var g) ? g : n.name;
                    map[n.name] = Node(parent, nm, SkV(n.pos));
                    left.RemoveAt(i);
                }
            return map;
        }

        // ------------------------------------------------------------------ semis with RGN lowboys

        static string SemiSkinKey(SemiCfg c) => c.id switch { "Semi25" => "semi25", "Semi55" => "semi55", "Semi95" => "semi95", _ => null };

        static GameObject BuildSkinSemi(SemiCfg c, FleetMats fm, string key)
        {
            var k = LoadSkin(key);
            string id = k.id;
            var root = new GameObject(c.name);
            var t = root.transform;
            bool rgn = k.V("T_rgn") > 0.5f;
            float kp = k.V("kingpinAhead", 0.25f);
            bool IsTractor(string n) => n.StartsWith("t_");
            var wheelParts = SkinWheelParts(k);

            // the tractor: the model's tractor frame (its origin between the drive axles) is the truck's own
            var tmap = SkinBranch(k, "t_root", t, n => IsTractor(n) && !wheelParts.Contains(n));
            // the lowboy rides on the fifth wheel: its frame's origin is on the kingpin
            var tr = Node(t, "RGN Lowboy", new Vector3(0f, 0f, kp));
            var lmap = SkinBranch(k, "root", tr, n => !IsTractor(n) && n != "tractor" && n != "tcab" && !wheelParts.Contains(n),
                new Dictionary<string, string> { ["neck"] = "Gooseneck", ["deck"] = "Well Deck", ["rampL"] = "Ramp L", ["rampR"] = "Ramp R" });
            var all = new Dictionary<string, Transform>(tmap);
            foreach (var kv in lmap) all[kv.Key] = kv.Value;
            SkinAttachAll(k, all, wheelParts);
            Vector3 InFrame(Transform f, SkWheel wh) => f.InverseTransformPoint(tr.TransformPoint(SkV(wh.center)));

            // tractor wheels: the steer pivots turn, every wheel spins (the script does both)
            var steers = new List<Transform>(); var spins = new List<Transform>();
            foreach (var w in SkinWheelOrder(k).Where(q => IsTractor(q.name)))
            {
                Transform holder;
                if (w.steer)
                {
                    var st = Node(t, "Steer " + w.name, InFrame(t, w));
                    steers.Add(st);
                    holder = Node(st, "Wheel", Vector3.zero);
                }
                else holder = Node(t, "Drive " + w.name, InFrame(t, w));
                SkinWheelMeshes(k, w, holder, false);
                spins.Add(holder);
            }
            var fifthAt = SkinMarker(k, tmap, "FifthWheel", "Fifth Wheel");
            var hitch = fifthAt.gameObject.AddComponent<Hitch>();
            hitch.type = HitchType.FifthWheel;
            var seat = SkinMarker(k, tmap, "CabView");
            SkinCab(seat, CabStyle.Truck, fm, id);
            SkinMarker(k, tmap, "Exhaust0", "Exhaust");

            var semi = root.AddComponent<SemiTruck>();
            semi.displayName = c.name;
            semi.fuelCapacity = c.fuel; semi.fuel = c.fuel * 0.7f; semi.idleBurn = c.burn * 0.1f; semi.workBurn = c.burn;
            semi.driveSpeed = c.speed; semi.reverseSpeed = 4f; semi.acceleration = c.accel; semi.turnSpeed = 15f; semi.turnInPlace = false;
            semi.steerPivots = steers.ToArray(); semi.wheelSpins = spins.ToArray(); semi.wheelRadius = k.V("Z_r", 0.52f);
            semi.fifthWheel = hitch;
            semi.centerOfMass = new Vector3(0f, 1.0f, 1.4f);
            semi.timeScaleHours = 1f / 600f;
            var rb = root.GetComponent<Rigidbody>(); if (rb == null) rb = root.AddComponent<Rigidbody>();
            rb.mass = c.mass; rb.angularDamping = 3f; rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            var tb = k.Box("TractorBody");
            SkinGroundBox(root, tb);
            var eyeT = t.InverseTransformPoint(seat.position);
            semi.exitPoint = Marker(t, "ExitPoint", new Vector3(-(tb.size[0] * 0.5f + 1.1f), 0f, eyeT.z));
            semi.brakeDecel = 4f;
            semi.vehicleCamera = VehicleCam(t, t, seat, 24f, 8f);

            // --- the lowboy: neck (removable on an RGN), well deck, kick-up, rear deck over the bogie
            float W = k.V("T_W"), nx0 = k.V("T_nx0"), nx1 = k.V("T_nx1"), dropB = k.V("T_dropB"), xw0 = k.V("T_xw0"), xw1 = k.V("T_xw1"), wt = k.V("T_wt");
            float xk = k.V("T_xk"), xEnd = k.V("T_xEnd"), bt = k.V("T_bt"), kingY = k.V("T_kingY");
            Transform neck = rgn ? lmap["neck"] : tr;
            // (builder x is the trailer's forward axis: Unity z)
            ColBox(neck, "Neck Top", new Vector3(0f, (1.18f + 1.5f) * 0.5f, (nx0 + nx1) * 0.5f), new Vector3(W, 0.32f, nx0 - nx1));
            ColBox(neck, "Neck Drop", new Vector3(0f, (dropB + 1.48f) * 0.5f, nx1 - 0.13f), new Vector3(W * 0.9f, 1.48f - dropB, 0.26f));
            ColBox(tr, "Deck", new Vector3(0f, wt - 0.12f, (xw0 + xw1) * 0.5f), new Vector3(W, 0.24f, xw0 - xw1));
            float kAng = Mathf.Atan2(bt - wt, xw1 - xk) * Mathf.Rad2Deg, kLen = Mathf.Sqrt((bt - wt) * (bt - wt) + (xw1 - xk) * (xw1 - xk));
            ColBox(tr, "Kick-up", new Vector3(0f, (bt + wt) * 0.5f - 0.12f, (xw1 + xk) * 0.5f), new Vector3(W, 0.24f, kLen), Quaternion.Euler(kAng, 0f, 0f));
            ColBox(tr, "Bogie", new Vector3(0f, bt - 0.12f, (xk + xEnd) * 0.5f), new Vector3(W, 0.24f, xk - xEnd));
            var socket = rgn ? SkinMarker(k, lmap, "DeckSocket") : null;
            var neckSocket = rgn ? SkinMarker(k, lmap, "NeckSocket") : null;
            var deckArea = SkinMarker(k, lmap, "DeckArea");

            var wheels = new List<WheelCollider>(); var vis = new List<Transform>();
            float gross = (5000f + c.payload * 300f) + c.payload * 1000f;
            var tw = SkinWheelOrder(k).Where(q => !IsTractor(q.name)).ToList();
            float perWheel = gross * 0.7f / Mathf.Max(1, tw.Count);
            float rTr = k.V("T_Rt", 0.48f);
            foreach (var w in tw)
            {
                Vector3 at = SkV(w.center);
                var wgo = new GameObject("Wheel " + wheels.Count);
                wgo.transform.SetParent(tr, false);
                wgo.transform.localPosition = at + Vector3.up * 0.1f;
                var wc = wgo.AddComponent<WheelCollider>();
                wc.radius = rTr; wc.mass = 120f; wc.suspensionDistance = 0.25f; wc.forceAppPointDistance = 0.2f;
                float spring = perWheel * 9.81f * 8f;
                wc.suspensionSpring = new JointSpring { spring = spring, damper = spring * 0.12f, targetPosition = 0.5f };
                var sf = wc.sidewaysFriction; sf.stiffness = 1.6f; wc.sidewaysFriction = sf;
                wheels.Add(wc);
                var v = Node(tr, "Wheel Visual " + vis.Count, at);
                SkinWheelMeshes(k, w, v, false);
                vis.Add(v);
            }
            var trb = tr.gameObject.AddComponent<Rigidbody>();
            trb.mass = 5000f + c.payload * 300f; trb.interpolation = RigidbodyInterpolation.Interpolate;
            trb.angularDamping = 0.6f; trb.isKinematic = true; // until it unhooks from the tractor's hierarchy
            var trl = tr.gameObject.AddComponent<Trailer>();
            trl.displayName = $"RGN lowboy ({c.payload:0} t)";
            trl.coupler = HitchType.FifthWheel;
            trl.couplerPoint = SkinMarker(k, lmap, "Kingpin");
            trl.wheels = wheels.ToArray(); trl.wheelVisuals = vis.ToArray();
            trl.parkBrake = perWheel * 3f;
            trl.payloadTons = c.payload;
            if (rgn) { trl.gooseneck = neck; trl.deckSocket = socket; trl.neckSocket = neckSocket; }
            else if (lmap.ContainsKey("rampL"))
            {
                // the fixed-neck lowboy's beavertail ramps fold down to load
                trl.ramps = new[] { lmap["rampL"], lmap["rampR"] };
                trl.rampSwing = k.V("rampSwing", 111f);
            }
            trl.deckArea = deckArea; trl.deckSize = new Vector2(W, xw0 - xw1);
            return root;
        }

        // ------------------------------------------------------------------ the pickup's equipment trailers

        static GameObject BuildSkinEquipTrailer(bool goose, FleetMats fm)
        {
            var k = LoadSkin(goose ? "goose10" : "tilt7");
            string id = k.id;
            var root = new GameObject(goose ? "Gooseneck Equipment Trailer 10 t" : "Tilt-Deck Equipment Trailer 7 t");
            var t = root.transform;
            var wheelParts = SkinWheelParts(k);
            var map = SkinBranch(k, "root", t, n => !wheelParts.Contains(n), new Dictionary<string, string> { ["tilt"] = "Tilt Deck (pivot)", ["rampL"] = "Ramp L", ["rampR"] = "Ramp R" });
            SkinAttachAll(k, map, wheelParts);
            float W = k.V("T_W");
            // (Dec 2026, "the 10 ton trailer") each carries what its name says: the gooseneck 10 t (was 6.8), the tilt deck 7 t (was 4.8)
            float tare = goose ? 2280f : 1540f, payload = goose ? 10000f : 7000f;
            var wl = SkinWheelOrder(k);
            float perWheel = (tare + payload) * 0.85f / Mathf.Max(1, wl.Count);
            float rT = k.V("Z_r", 0.37f);
            var wheels = new List<WheelCollider>(); var vis = new List<Transform>();
            foreach (var w in wl)
            {
                Vector3 at = SkV(w.center);
                var wgo = new GameObject("Wheel " + wheels.Count);
                wgo.transform.SetParent(t, false);
                wgo.transform.localPosition = at + Vector3.up * 0.15f;
                var wc = wgo.AddComponent<WheelCollider>();
                wc.radius = rT; wc.mass = goose ? 60f : 35f; wc.suspensionDistance = 0.3f; wc.forceAppPointDistance = 0.15f;
                float spring = perWheel * 9.81f * 6f;
                wc.suspensionSpring = new JointSpring { spring = spring, damper = spring * 0.16f, targetPosition = 0.1f };
                var sf = wc.sidewaysFriction; sf.stiffness = 1.5f; wc.sidewaysFriction = sf;
                wheels.Add(wc);
                var v = Node(t, "Wheel Visual " + vis.Count, at);
                SkinWheelMeshes(k, w, v, false);
                vis.Add(v);
            }
            var rb = root.AddComponent<Rigidbody>();
            rb.mass = tare; rb.interpolation = RigidbodyInterpolation.Interpolate; rb.angularDamping = 0.5f;
            var trl = root.AddComponent<Trailer>();
            trl.couplerPoint = SkinMarker(k, map, "Coupler", goose ? "Gooseneck Coupler" : "Coupler");
            trl.coupler = goose ? HitchType.Gooseneck : HitchType.Pintle;
            var jackAt = k.Marker("Jack");
            var jack = Node(t, goose ? "Landing Gear" : "Jack Foot", SkV(jackAt.pos));
            ColBox(jack, "Jack Pad", new Vector3(0f, 0.06f, 0f), new Vector3(0.22f, 0.12f, 0.22f));
            trl.jackDrop = Mathf.Max(0.05f, k.V("jackY") - 0.02f);
            trl.jack = jack;
            Transform deckArea;
            if (goose)
            {
                float xd0 = k.V("T_xd0"), xd1 = k.V("T_xd1"), dt = k.V("T_dt"), xe = k.V("T_xe"), ye = k.V("T_ye"), by = k.V("T_by");
                ColBox(t, "Deck", new Vector3(0f, dt - 0.12f, (xd0 + xd1) * 0.5f), new Vector3(W, 0.24f, xd0 - xd1));
                float bAng = Mathf.Atan2(dt - ye, xd1 - xe) * Mathf.Rad2Deg, bLen = Mathf.Sqrt((dt - ye) * (dt - ye) + (xd1 - xe) * (xd1 - xe));
                ColBox(t, "Beavertail", new Vector3(0f, (dt + ye) * 0.5f - 0.12f, (xd1 + xe) * 0.5f), new Vector3(W, 0.2f, bLen), Quaternion.Euler(-bAng, 0f, 0f)); // (falls away to the back)
                ColBox(t, "Neck", new Vector3(0f, 1.57f, -0.9f), new Vector3(W * 0.5f, 0.14f, 2.1f)); // (over the pickup's bed sides)
                deckArea = SkinMarker(k, map, "DeckArea");
                trl.ramps = new[] { map["rampL"], map["rampR"] };
                trl.rampSwing = k.V("rampSwing", 111f);
                foreach (var rn in new[] { "rampL", "rampR" }) { var rbx = SkinBounds(k, rn); if (rbx != null) ColBox(map[rn], "Ramp", SkCenter(rbx), SkSize(rbx)); }
            }
            else
            {
                var deck = map["tilt"];
                float x0 = k.V("T_x0"), x1 = k.V("T_x1"), tY = k.V("T_tY"), pv = k.V("T_pivotX"), fr = k.V("T_fr");
                ColBox(deck, "Deck", new Vector3(0f, tY - 0.06f, (x0 + x1) * 0.5f - pv), new Vector3(W, 0.13f, x0 - x1));
                ColBox(t, "Front Frame", new Vector3(0f, fr - 0.06f, (x0 - 0.1f) * 0.5f), new Vector3(W * 0.6f, 0.14f, -x0 + 0.1f));
                deckArea = SkinMarker(k, map, "DeckArea");
                trl.tiltDeck = deck;
                // (Dec 2026: at the model's 10.5 degrees the back edge of the deck stopped 0.3 m off the ground, a step to climb. 14 puts it down)
                trl.tiltMax = Mathf.Max(k.V("tiltMax", 10.5f), 14f);
            }
            ApplyRams(SkinRams(k, map));
            rb.centerOfMass = new Vector3(0f, k.V("T_by", 0.6f), SkV(wl[0].center).z * 0.5f + SkV(wl[wl.Count - 1].center).z * 0.5f + 0.2f);
            trl.displayName = goose ? "10 t gooseneck equipment trailer" : "7 t tilt-deck equipment trailer";
            trl.wheels = wheels.ToArray(); trl.wheelVisuals = vis.ToArray();
            trl.parkBrake = perWheel * 3f;
            trl.payloadTons = payload / 1000f;
            trl.deckArea = deckArea; trl.deckSize = new Vector2(W, goose ? k.V("T_xd0") - k.V("T_xd1") : k.V("T_x0") - k.V("T_x1"));
            trl.carriesOnly = new[] { "Stand-On", "Wheeled Skid Steer", "Compact Track Loader", "Compact Excavator" };
            return root;
        }

        // ------------------------------------------------------------------ excavators

        /// <summary>The skin that replaces each heavy-fleet excavator (by its id), if its files are there.</summary>
        static string ExcavatorSkinKey(ExcavatorCfg c) => c.id switch
        {
            "Exc05" => "exc5", "Exc20" => "exc20", "Exc20HW" => "exc20", "Exc50" => "exc50", "Exc90" => "exc100", _ => null,
        };

        /// <summary>The bucket as drawn (m3 heaped) for each excavator skin and paint design (0 Arctic, 1 Quarry Pro, 2 Blackout).</summary>
        static float? SkinBucketM3(string key, int design)
        {
            float[] d = key switch
            {
                "exc5" => new[] { 0.17f, 0.16f, 0.17f },
                "exc20" => new[] { 1.02f, 1.40f, 1.02f },
                "exc20hw" => new[] { 1.02f, 1.37f, 1.02f },
                "exc50" => new[] { 3.06f, 3.06f, 3.13f },
                "exc100" => new[] { 7.68f, 7.66f, 7.68f },
                _ => null,
            };
            return d != null && design >= 0 && design < d.Length ? d[design] : (float?)null;
        }

        static GameObject BuildSkinExcavator(ExcavatorCfg c, FleetMats fm, string key)
        {
            var s = LoadSkin(key);
            // (Dec 2026, "the high and wide 20 ton") the 20 t on a raised, wide-set undercarriage, from the 20 t's own model: the tracks
            // set out wider (and the blade with them), the house up on a riser
            bool hw = c.id == "Exc20HW";
            const float HwRise = 0.6f, HwOut = 0.4f;
            if (hw)
            {
                s.id = $"Skin_exc20hw_d{SkinDesign(key)}";
                if (s.parts.TryGetValue("root", out var under))
                    foreach (var ch in under)
                        for (int k = 0; k < ch.v.Length; k++)
                            ch.v[k].x += Mathf.Sign(ch.v[k].x) * HwOut * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.55f, 0.85f, Mathf.Abs(ch.v[k].x)));
                float bladeK = 1f + HwOut / Mathf.Max(0.5f, s.V("bladeWidth", 3f) * 0.5f);
                if (s.parts.TryGetValue("blade", out var bl))
                    foreach (var ch in bl) for (int k = 0; k < ch.v.Length; k++) ch.v[k].x *= bladeK;
                if (s.Box("Blade") is SkBox bb0) bb0.size[0] *= bladeK;
                if (s.Box("Base") is SkBox bb1) bb1.size[0] += 2f * HwOut;
                foreach (var b in s.d.belts) b.lateral += Mathf.Sign(b.lateral) * HwOut;
                s.val["gauge"] = s.V("gauge", c.trackGauge) + 2f * HwOut;
                s.val["bladeWidth"] = s.V("bladeWidth", 3f) * bladeK;
            }
            string id = s.id;
            var root = new GameObject(c.name);
            var t = root.transform;
            var names = new Dictionary<string, string>
            {
                ["upper"] = "Upper (swing)", ["boom"] = "BoomPivot", ["stick"] = "StickPivot", ["bucket"] = "BucketPivot",
                ["blade"] = "BladePivot", ["thumb"] = "ThumbPivot",
            };
            // the game's bucket and thumb zeroes are not the viewer's: their geometry sits on a child turned to match
            var offsets = new Dictionary<string, float> { ["bucket"] = s.V("bucketOffset") };
            if (s.val.ContainsKey("thumbOffset")) offsets["thumb"] = s.V("thumbOffset");
            var pivots = new Dictionary<string, Transform>();
            var map = SkinNodes(s, t, names, offsets, pivots);
            Transform upper = pivots["upper"], boomPivot = pivots["boom"], stickPivot = pivots["stick"], bucketPivot = pivots["bucket"];
            Transform bucket = map["bucket"];
            if (hw)
            {
                // (the house up on a steel riser over the swing ring)
                float y0 = upper.localPosition.y;
                upper.localPosition += Vector3.up * HwRise;
                var riser = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Object.DestroyImmediate(riser.GetComponent<Collider>());
                riser.name = "High Riser";
                riser.transform.SetParent(t, false);
                riser.transform.localPosition = new Vector3(0f, y0 + HwRise * 0.5f - 0.02f, 0f);
                riser.transform.localScale = new Vector3(1.75f, HwRise * 0.5f + 0.03f, 1.75f);
                riser.GetComponent<MeshRenderer>().sharedMaterial = fm.under;
            }

            // the bucket's four-bar: H-link on the stick, dog-bone to the bucket's ear, the ram on their joint
            var hLink = Node(stickPivot, "H-Link", new Vector3(0f, s.V("linkAy"), s.V("linkAx")));
            var joint = Node(hLink, "LinkJoint", new Vector3(0f, 0f, s.V("linkL1")));
            var dog = Node(stickPivot, "DogBone", Vector3.zero);
            var ear = SkinMarker(s, map, "BucketEar");
            var link = root.AddComponent<ExcavatorLinkage>();
            link.stick = stickPivot; link.bucketEar = ear; link.hLink = hLink; link.dogbone = dog;
            link.hLinkLength = s.V("linkL1"); link.dogboneLength = s.V("linkL2");
            map["link1"] = hLink; map["link2"] = dog;
            // (Dec 2026, "also put the quick hitch to use") the digging bucket on a node of its own under the hitch, so it can come off
            SkinHitchSplit(s, map);

            // every part's mesh on its node
            SkinAttachAll(s, map);
            // (Dec 2026: the boom goes 10 degrees higher than the viewer's travel: its rams' barrels drawn longer to keep the rod in them)
            SkinBoomRams(s);
            var rams = SkinRams(s, map, new Dictionary<string, Transform> { ["#linkjoint"] = joint });
            SkinBelts(s, root, fm.shoe);

            // markers: teeth, load, exhaust, blade edge, eye
            var tip = SkinMarker(s, map, "BucketTip");
            var loadAt = s.Marker("BucketLoad");
            var mound = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.DestroyImmediate(mound.GetComponent<Collider>());
            mound.name = "Bucket Load (dirt)";
            mound.transform.SetParent(bucket, false);
            mound.transform.localPosition = SkV(loadAt.pos);
            mound.transform.localScale = new Vector3(s.V("loadSx"), s.V("loadSy"), s.V("loadSz"));
            mound.GetComponent<MeshRenderer>().sharedMaterial = fm.dirt;
            mound.SetActive(false);
            var exhaustTop = SkinMarker(s, map, "Exhaust");
            var seat = SkinMarker(s, map, "CabView");
            SkinCab(seat, CabStyle.Excavator, fm, s.id);
            Transform bladePivot = pivots.TryGetValue("blade", out var bp) ? bp : null;
            Transform bladeEdge = bladePivot != null ? SkinMarker(s, map, "BladeEdge") : null;
            // (Dec 2026, "make sure all the new excavator functions thumb etc work") the fleet viewer's 50 t and 100 t came without the thumb
            // the game gives them: the 20 t's thumb and its ram, scaled to the bucket, as far back from the bucket pin as on the 20 t
            if (!pivots.ContainsKey("thumb") && c.tonnes > 15f && c.tonnes < 120f && key != "exc20" && HasSkin("exc20"))
            {
                var t20 = LoadSkin("exc20");
                t20.id = id + "_thumb";
                var tn = System.Array.Find(t20.d.nodes, n => n.name == "thumb");
                var b20 = System.Array.Find(t20.d.nodes, n => n.name == "bucket");
                var bn = System.Array.Find(s.d.nodes, n => n.name == "bucket");
                if (tn != null && b20 != null && bn != null)
                {
                    float k = s.V("bucketWidth", c.bucketWidth) / Mathf.Max(0.1f, t20.V("bucketWidth", 1.38f));
                    Vector3 tp20 = SkV(tn.pos), end20 = SkV(b20.pos), end = SkV(bn.pos);
                    var frame = Node(stickPivot, "Thumb Frame", end + (tp20 - end20) * k);
                    frame.localScale = Vector3.one * k;
                    var tpv = Node(frame, "ThumbPivot", Vector3.zero);
                    var shape = Node(tpv, "Thumb Shape", Vector3.zero);
                    shape.localRotation = Quaternion.Euler(-t20.V("thumbOffset"), 0f, 0f);
                    SkinAttach(t20, "thumb", shape, $"{id}_Thumb");
                    for (int i = 0; i < t20.d.rams.Length; i++)
                    {
                        var r = t20.d.rams[i];
                        if (r.b.node != "thumb" || r.a.node != "stick") continue;
                        var pa = Node(frame, r.name + " Base", SkV(r.a.pos) - tp20);
                        var pb = Node(shape, r.name + " Rod", SkV(r.b.pos));
                        var rgo = new GameObject(r.name);
                        rgo.transform.SetParent(frame, false);
                        var barrel = Node(rgo.transform, "Barrel", Vector3.zero);
                        var rod = Node(rgo.transform, "Rod", Vector3.zero);
                        SkinAttach(t20, $"ram{i}:barrel", barrel, $"{id}_ThumbRam_Barrel");
                        SkinAttach(t20, $"ram{i}:rod", rod, $"{id}_ThumbRam_Rod");
                        var thc = rgo.AddComponent<HydraulicCylinder>();
                        thc.a = pa; thc.b = pb; thc.barrel = barrel; thc.rod = rod;
                        rams.Add(thc);
                    }
                    pivots["thumb"] = tpv;
                    s.val["thumbMin"] = t20.V("thumbMin"); s.val["thumbMax"] = t20.V("thumbMax"); s.val["thumbDroop"] = t20.V("thumbDroop");
                    s.val["thumbReach"] = t20.V("thumbReach") * k; s.val["thumbHalfWidth"] = t20.V("thumbHalfWidth") * k;
                }
            }
            Transform thumbPivot = pivots.TryGetValue("thumb", out var tp) ? tp : null;

            // tool colliders (push other things, pass into the dirt)
            SkinToolBox(s, map, "Boom Lower", "Boom Lower");
            SkinToolBox(s, map, "Boom Upper", "Boom Upper");
            SkinToolBox(s, map, "Stick", "Stick");
            SkinToolBox(s, map, "Bucket", "Bucket");
            if (bladePivot != null) SkinToolBox(s, map, "Blade", "Blade");

            // --- machine script (as the old builder set it up)
            var ex = root.AddComponent<MiniExcavator>();
            float TH = s.V("trackHeight", c.trackHeight), bW = s.V("bucketWidth", c.bucketWidth);
            float heavy = Mathf.InverseLerp(5f, 95f, c.tonnes);
            ex.displayName = c.name;
            ex.sizeScale = Mathf.Max(1f, TH / 0.45f);
            ex.centerOfMassHeight = TH * 0.45f + (hw ? HwRise * 0.4f : 0f);
            ex.fuelCapacity = c.fuel; ex.fuel = c.fuel * 0.8f; ex.idleBurn = c.workBurn * 0.25f; ex.workBurn = c.workBurn;
            ex.bucketCapacity = c.capacity; ex.digRate = c.capacity * 1.1f; ex.digRadius = bW * 0.45f; ex.dumpRate = c.capacity * 2.5f;
            // (Dec 2026, "make sure all the specs are updated to the new models") what each drawn bucket holds (struck plus a 1:1 heap, as
            // buckets are rated), measured off its plates: each paint is its own model, so its own number
            if (SkinBucketM3(hw ? "exc20hw" : key, SkinDesign(key)) is float m3) ex.bucketCapacity = m3;
            ex.driveSpeed = c.drive; ex.turnSpeed = Mathf.Lerp(32f, 18f, heavy);
            ex.boomSpeed = Mathf.Lerp(28f, 16f, heavy); ex.stickSpeed = Mathf.Lerp(38f, 22f, heavy);
            ex.bucketSpeed = Mathf.Lerp(65f, 40f, heavy); ex.swingSpeed = Mathf.Lerp(40f, 20f, heavy);
            ex.upper = upper; ex.boomPivot = boomPivot; ex.stickPivot = stickPivot; ex.bucketPivot = bucketPivot;
            ex.bucketTip = tip; ex.bucketLoadVisual = mound.transform;
            ex.exhaust = exhaustTop;
            ex.bucketMouth = new Vector3(s.V("mouthX"), s.V("mouthY"), s.V("mouthZ"));
            // the joints' travel: what the viewer's geometry and rams were checked over (no part runs through another)
            // (Dec 2026, "all the new models the boom dosent go high enough. it needs like 10 or so more degrees of up wards") the boom
            // goes BoomExtraUp past the viewer's top; its rams were redrawn for it in SkinBoomRams
            ex.boomRange = new Vector2(s.V("boomMin"), s.V("boomMax") + BoomExtraUp);
            ex.stickRange = new Vector2(s.V("stickMin"), s.V("stickMax"));
            ex.bucketRange = new Vector2(s.V("bucketMin"), s.V("bucketMax"));
            ex.dumpAngle = ex.bucketRange.y - 45f;
            // (Dec 2026, "add a new clean up bucket. wider then the current ones. excavator specific") its clean-up bucket, stowed
            SkinCleanBucket(s, map, t, ex);
            if (bladePivot != null)
            {
                ex.blade = bladePivot; ex.bladeEdge = bladeEdge; ex.bladeWidth = s.V("bladeWidth", c.trackGauge + c.shoeWidth);
                ex.bladeRange = new Vector2(s.V("bladeMin", -12f), s.V("bladeMax", 22f));
            }
            // the thumb works on the blade keys: only the machines the game gives one (20 t - 100 t); on the others it stays folded
            if (thumbPivot != null && c.tonnes > 15f && c.tonnes < 120f)
            {
                ex.thumb = thumbPivot; ex.thumbDroop = s.V("thumbDroop"); ex.thumbReach = s.V("thumbReach"); ex.thumbHalfWidth = s.V("thumbHalfWidth");
                ex.thumbRange = new Vector2(s.V("thumbMin"), s.V("thumbMax"));
            }

            // the script's start pose, the linkage and rams on it
            boomPivot.localRotation = Quaternion.Euler(-15f, 0f, 0f);
            stickPivot.localRotation = Quaternion.Euler(95f, 0f, 0f);
            bucketPivot.localRotation = Quaternion.Euler(60f, 0f, 0f);
            if (bladePivot != null) bladePivot.localRotation = Quaternion.Euler(-8f, 0f, 0f);
            link.Apply();
            ApplyRams(rams);

            // physics + interaction
            var rb = root.GetComponent<Rigidbody>(); if (rb == null) rb = root.AddComponent<Rigidbody>();
            rb.mass = c.tonnes * 1000f; rb.angularDamping = 3f; rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            var bb = s.Box("Base");
            var col = root.AddComponent<BoxCollider>();
            col.center = SkV(bb.center); col.size = SkV(bb.size);
            var hb = s.Box("HouseCollider");
            var hc = new GameObject("HouseCollider");
            hc.transform.SetParent(upper, false);
            var hbox = hc.AddComponent<BoxCollider>();
            hbox.center = SkV(hb.center); hbox.size = SkV(hb.size);

            float halfW = s.V("gauge", c.trackGauge) * 0.5f + s.V("shoeWidth", c.shoeWidth);
            ex.exitPoint = Marker(t, "ExitPoint", new Vector3(-(halfW + 1.2f), 0f, 0f));
            ex.vehicleCamera = VehicleCam(t, upper, seat, s.V("boomLength", c.boomLength) * 1.4f + 4f, hb.center[1] + hb.size[1] * 0.5f + upper.localPosition.y + 1f);
            return root;
        }
    }
}
