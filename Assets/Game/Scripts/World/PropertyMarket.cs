using System.Collections.Generic;
using System.IO;
using FPSBase.Core;
using FPSBase.UI;
using FPSBase.Vehicles;
using UnityEngine;

namespace FPSBase.World
{
    /// <summary>
    /// Land for sale on a generated map (Nov 27 2026): lots along the highway and out in the country, each with a
    /// price from its size, its highway frontage, a creek through it, how flat it is and how near town it is. Buy one
    /// on the phone's Property page. What you do with it adds to what it's worth: a road in from the highway (drive a
    /// dozer or grader over it with the blade on the ground), power (run in from the highway's line: the power truck
    /// is coming) and a house on it.
    /// </summary>
    public class PropertyMarket : MonoBehaviour
    {
        public static PropertyMarket Instance { get; private set; }

        public class Lot
        {
            public int id;
            public Rect r;
            public string name;
            public float price;
            public bool frontage, creek;
            public float flat;          // 0.6 (rough) .. 1.2 (flat)
            public ulong owner;         // 0 = for sale
            public readonly List<Vector3> road = new();
            public float roadLen;
            public bool roadLinked, power, house;
            public GameObject sign, stakes;
            public bool Road => roadLen >= RoadNeeded && roadLinked;
            public float Area => r.width * r.height;
        }

        public const float RoadNeeded = 30f;
        public readonly List<Lot> Lots = new();
        public static ulong Me => FPSBase.Net.NetSession.InSession && FPSBase.Net.NetSession.Instance != null ? FPSBase.Net.NetSession.Instance.MyId : 1UL;
        /// <summary>Something about the lots changed (bought, a road laid): multiplayer tells the others.</summary>
        public static event System.Action Changed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Hook() { WorldGen.OnGenerated -= OnMap; WorldGen.OnGenerated += OnMap; }

        static void OnMap()
        {
            if (Instance == null) new GameObject("Property Market").AddComponent<PropertyMarket>();
            Instance.Layout();
        }

        void Awake() => Instance = this;
        void OnDestroy() { if (Instance == this) Instance = null; }

        // ---------------------------------------------------------------- the lots

        static Material matSale, matSold, matPost, matStake, matRoad;
        static Material M(Color c)
        {
            var m = new Material(Shader.Find("HDRP/Lit"));
            m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", 0.2f);
            return m;
        }

        void Layout()
        {
            foreach (var l in Lots) { if (l.sign != null) Destroy(l.sign); if (l.stakes != null) Destroy(l.stakes); if (roadRoot != null) Destroy(roadRoot); }
            Lots.Clear();
            var rng = new System.Random(WorldGen.Current.seed * 31 + 7);
            var b = WorldGen.Bounds;
            // along the highway, both sides
            for (float z = b.yMin + 15f; z + 60f <= b.yMax - 10f; z += 72f)
            {
                float zc = z + 30f;
                foreach (int side in new[] { -1, 1 })
                {
                    float edge = WorldGen.HighwayX(zc) + side * (WorldGen.HighwayHalf + 20f);
                    float depth = 60f + (float)rng.NextDouble() * 30f;
                    var r = side > 0 ? new Rect(edge, z, depth, 60f) : new Rect(edge - depth, z, depth, 60f);
                    TryAdd(r, true); // (a highway lot may come nearer the start area)
                }
            }
            // out in the country
            for (float x = b.xMin + 10f; x + 80f <= b.xMax - 10f; x += 90f)
                for (float z = b.yMin + 10f; z + 80f <= b.yMax - 10f; z += 90f)
                {
                    float w = 60f + (float)rng.NextDouble() * 25f, h = 60f + (float)rng.NextDouble() * 25f;
                    TryAdd(new Rect(x + (float)rng.NextDouble() * (85f - w), z + (float)rng.NextDouble() * (85f - h), w, h), false);
                }
            int n = 0;
            foreach (var l in Lots)
            {
                l.id = n++;
                Vector2 c = l.r.center;
                string where = l.frontage ? $"Highway {10 + WorldGen.Current.seed % 80}, {(c.y >= 0f ? "north" : "south")}" :
                    (c.x < 0f ? "West" : c.x > 450f ? "East" : "Ridge") + (l.creek ? " Creek" : c.y >= 0f ? " Hills North" : " Hills South");
                l.name = $"Lot {l.id + 1}, {where}";
                MakeSign(l);
            }
            Debug.Log($"[Property] {Lots.Count} lots for sale ({Lots.FindAll(l => l.frontage).Count} on the highway)");
        }

        void TryAdd(Rect r, bool frontage)
        {
            var b = WorldGen.Bounds;
            if (r.xMin < b.xMin + 2f || r.xMax > b.xMax - 2f || r.yMin < b.yMin + 2f || r.yMax > b.yMax - 2f) return;
            // clear of the start area, the town and their roads, the highway and the other lots
            for (int i = 0; i <= 4; i++)
                for (int j = 0; j <= 4; j++)
                {
                    float x = Mathf.Lerp(r.xMin, r.xMax, i / 4f), z = Mathf.Lerp(r.yMin, r.yMax, j / 4f);
                    if (WorldGen.Protected(x, z) > (frontage ? 0.45f : 0.15f)) return;
                    if (Mathf.Abs(x - WorldGen.HighwayX(z)) < WorldGen.HighwayHalf + 10f) return;
                }
            var grow = new Rect(r.x - 4f, r.y - 4f, r.width + 8f, r.height + 8f);
            foreach (var o in Lots) if (o.r.Overlaps(grow)) return;
            // how rough the ground is, a creek through it
            float sum = 0f, sum2 = 0f; int k = 0; bool creek = false; float wet = 0f;
            for (int i = 0; i <= 6; i++)
                for (int j = 0; j <= 6; j++)
                {
                    float x = Mathf.Lerp(r.xMin, r.xMax, i / 6f), z = Mathf.Lerp(r.yMin, r.yMax, j / 6f);
                    float y = WorldGen.GroundY(x, z); sum += y; sum2 += y * y; k++;
                    if (WorldGen.RiverDistance(x, z) < 8f) { creek = true; wet += 1f; }
                }
            if (wet > 12f) return; // (mostly river)
            float mean = sum / k, sd = Mathf.Sqrt(Mathf.Max(0f, sum2 / k - mean * mean));
            if (sd > 22f) return; // (a mountainside, not a lot)
            var l = new Lot { r = r, frontage = frontage, creek = creek, flat = Mathf.Clamp(1.2f - sd / 15f, 0.6f, 1.2f) };
            float near = 1f + 0.4f * (1f - Mathf.Clamp01(Vector2.Distance(r.center, new Vector2(150f, -20f)) / 700f));
            float p = l.Area * 3.5f * (frontage ? 1.6f : 1f) * (creek ? 1.25f : 1f) * l.flat * near;
            l.price = Mathf.Round(p / 500f) * 500f;
            Lots.Add(l);
        }

        /// <summary>What a lot is worth now: its price, more with a road in, power and a house on it.</summary>
        public static float Value(Lot l) => l.price * (1f + (l.Road ? 0.35f : 0f) + (l.power ? 0.3f : 0f)) + (l.house ? l.price * 1.0f + 40000f : 0f);

        /// <summary>The lot under a point (null if none).</summary>
        public Lot At(Vector3 p)
        {
            foreach (var l in Lots) if (l.r.Contains(new Vector2(p.x, p.z))) return l;
            return null;
        }

        void MakeSign(Lot l)
        {
            matSale ??= M(new Color(0.75f, 0.12f, 0.1f));
            matSold ??= M(new Color(0.15f, 0.55f, 0.2f));
            matPost ??= M(new Color(0.85f, 0.85f, 0.82f));
            matStake ??= M(new Color(0.95f, 0.45f, 0.08f));
            if (l.sign != null) Destroy(l.sign);
            if (l.stakes != null) Destroy(l.stakes);
            // the sign at the front of the lot (the highway side for a highway lot)
            Vector2 c = l.r.center;
            Vector2 at = c;
            if (l.frontage) at = new Vector2(WorldGen.HighwayX(c.y) < c.x ? l.r.xMin + 2f : l.r.xMax - 2f, c.y);
            var root = new GameObject($"For Sale: {l.name}");
            root.transform.SetParent(transform, false);
            float y = WorldGen.GroundY(at.x, at.y);
            root.transform.position = new Vector3(at.x, y, at.y);
            if (l.frontage) root.transform.rotation = Quaternion.LookRotation(WorldGen.HighwayX(c.y) < c.x ? Vector3.left : Vector3.right);
            Part(root.transform, new Vector3(-0.7f, 0.9f, 0f), new Vector3(0.1f, 1.8f, 0.1f), matPost);
            Part(root.transform, new Vector3(0.7f, 0.9f, 0f), new Vector3(0.1f, 1.8f, 0.1f), matPost);
            Part(root.transform, new Vector3(0f, 1.45f, 0f), new Vector3(1.7f, 0.9f, 0.06f), l.owner == 0 ? matSale : matSold);
            Part(root.transform, new Vector3(0f, 1.45f, 0.035f), new Vector3(1.3f, 0.12f, 0.01f), matPost);
            var mk = root.AddComponent<MapMarker>();
            mk.label = l.owner == 0 ? $"For sale ${l.price:N0}" : l.owner == Me ? "Your land" : "Sold";
            mk.color = l.owner == 0 ? new Color(0.9f, 0.3f, 0.25f) : new Color(0.3f, 0.85f, 0.35f);
            mk.travel = false;
            l.sign = root;
            if (l.owner == 0) return;
            // bought: orange stakes at the corners
            var st = new GameObject("Stakes");
            st.transform.SetParent(transform, false);
            foreach (var p in new[] { new Vector2(l.r.xMin, l.r.yMin), new Vector2(l.r.xMax, l.r.yMin), new Vector2(l.r.xMin, l.r.yMax), new Vector2(l.r.xMax, l.r.yMax) })
                Part(st.transform, new Vector3(p.x, WorldGen.GroundY(p.x, p.y) + 0.6f, p.y), new Vector3(0.12f, 1.2f, 0.12f), matStake, true);
            l.stakes = st;
        }

        static void Part(Transform parent, Vector3 p, Vector3 size, Material m, bool world = false)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(g.GetComponent<Collider>());
            g.transform.SetParent(parent, false);
            if (world) g.transform.position = p; else g.transform.localPosition = p;
            g.transform.localScale = size;
            g.GetComponent<MeshRenderer>().sharedMaterial = m;
        }

        // ---------------------------------------------------------------- buying

        public bool Buy(Lot l)
        {
            if (l == null || l.owner != 0) return false;
            var eco = Economy.Instance;
            if (eco == null || !eco.TrySpend(l.price)) { GameUI.Toast($"You need ${l.price:N0} for {l.name}"); return false; }
            l.owner = Me;
            MakeSign(l);
            GameUI.Toast($"You bought {l.name} for ${l.price:N0}. Orange stakes mark its corners.");
            Changed?.Invoke();
            return true;
        }

        // ---------------------------------------------------------------- roads, power and houses

        GameObject roadRoot;
        float scanTimer, houseTimer;

        void Update()
        {
            if (Lots.Count == 0) return;
            if ((scanTimer -= Time.deltaTime) <= 0f)
            {
                scanTimer = 0.2f;
                foreach (var v in VehicleBase.All)
                {
                    if (v == null || v.NetRemote || !v.Occupied) continue;
                    Vector3 edge; bool down;
                    if (v is Bulldozer bd && bd.bladeEdge != null) edge = bd.bladeEdge.position;
                    else if (v is MotorGrader mg && mg.bladeEndL != null && mg.bladeEndR != null) edge = (mg.bladeEndL.position + mg.bladeEndR.position) * 0.5f;
                    else continue;
                    down = edge.y - WorldGen.GroundY(edge.x, edge.z) < 0.3f;
                    var rb = v.GetComponent<Rigidbody>();
                    if (!down || rb == null || rb.linearVelocity.magnitude < 0.6f) continue;
                    var l = At(edge);
                    if (l == null || l.owner != Me) continue;
                    var p = new Vector3(edge.x, WorldGen.GroundY(edge.x, edge.z), edge.z);
                    if (l.road.Count > 0 && Vector3.Distance(l.road[l.road.Count - 1], p) < 2.5f) continue;
                    AddRoad(l, p, true);
                }
            }
            if ((houseTimer -= Time.deltaTime) <= 0f)
            {
                houseTimer = 5f;
                var houses = new List<Vector3>();
                foreach (var h in Object.FindObjectsByType<FPSBase.City.House>(FindObjectsSortMode.None)) houses.Add(h.transform.position);
                foreach (var s in Object.FindObjectsByType<FPSBase.City.ConstructionSite>(FindObjectsSortMode.None)) houses.Add(s.transform.position);
                foreach (var l in Lots)
                {
                    if (l.owner == 0) continue;
                    bool had = l.house; l.house = false;
                    foreach (var p in houses) if (l.r.Contains(new Vector2(p.x, p.z))) { l.house = true; break; }
                    if (l.house && !had && l.owner == Me) GameUI.Toast($"{l.name} has a house on it now: it's worth ${Value(l):N0}");
                }
            }
        }

        /// <summary>A piece of road laid on a lot (by your dozer or grader's blade, or from a save or a friend).</summary>
        public void AddRoad(Lot l, Vector3 p, bool mine)
        {
            bool had = l.Road;
            Vector3 prev = l.road.Count > 0 ? l.road[l.road.Count - 1] : p;
            l.road.Add(p);
            float seg = Vector3.Distance(prev, p);
            if (seg < 8f) { l.roadLen += seg; DrawRoad(prev, p); }
            // linked: it reaches the highway (or a linked road on the next lot)
            if (Mathf.Abs(p.x - WorldGen.HighwayX(p.z)) < WorldGen.HighwayHalf + 30f) l.roadLinked = true;
            if (!l.roadLinked)
                foreach (var o in Lots)
                    if (o != l && o.roadLinked) foreach (var q in o.road) if ((q - p).sqrMagnitude < 12f * 12f) { l.roadLinked = true; break; }
            if (mine && l.Road && !had) GameUI.Toast($"{l.name} has a road in from the highway: it's worth ${Value(l):N0} now");
            if (mine) { dirtyTimer = 2f; }
        }

        float dirtyTimer;
        void LateUpdate()
        {
            if (dirtyTimer > 0f && (dirtyTimer -= Time.deltaTime) <= 0f) Changed?.Invoke();
        }

        void DrawRoad(Vector3 a, Vector3 b)
        {
            if ((b - a).sqrMagnitude < 0.01f) return;
            matRoad ??= M(new Color(0.42f, 0.33f, 0.24f));
            if (roadRoot == null) { roadRoot = new GameObject("Lot roads"); roadRoot.transform.SetParent(transform, false); }
            var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(g.GetComponent<Collider>());
            g.transform.SetParent(roadRoot.transform, false);
            g.transform.position = (a + b) * 0.5f + Vector3.up * 0.03f;
            g.transform.rotation = Quaternion.LookRotation(b - a);
            g.transform.localScale = new Vector3(4f, 0.06f, (b - a).magnitude + 1f);
            g.GetComponent<MeshRenderer>().sharedMaterial = matRoad;
        }

        // ---------------------------------------------------------------- saving and multiplayer

        public void Write(BinaryWriter w)
        {
            w.Write(Lots.Count);
            foreach (var l in Lots)
            {
                w.Write(l.owner); w.Write(l.power);
                w.Write(l.road.Count);
                foreach (var p in l.road) { w.Write(p.x); w.Write(p.y); w.Write(p.z); }
            }
        }

        public void Read(BinaryReader r)
        {
            int n = r.ReadInt32();
            for (int i = 0; i < n; i++)
            {
                ulong owner = r.ReadUInt64(); bool power = r.ReadBoolean();
                int nr = r.ReadInt32();
                var pts = new List<Vector3>(nr);
                for (int k = 0; k < nr; k++) pts.Add(new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()));
                if (i >= Lots.Count) continue;
                var l = Lots[i];
                // (a saved game played alone: the lots you bought are yours)
                if (owner != 0 && !FPSBase.Net.NetSession.InSession) owner = Me;
                bool signs = l.owner != owner;
                l.owner = owner; l.power = power;
                if (pts.Count != l.road.Count)
                {
                    l.road.Clear(); l.roadLen = 0f; l.roadLinked = false;
                    foreach (var p in pts) AddRoad(l, p, false);
                }
                if (signs) MakeSign(l);
            }
        }

        // ---------------------------------------------------------------- the phone's Property page

        int sel = -1;
        Vector2 scroll;
        bool showMine;

        public void DrawPage(Rect area)
        {
            var e = Event.current;
            const float listW = 340f, gap = 16f;
            var list = new Rect(area.x, area.y, listW, area.height);
            ShopTheme.Fill(list, ShopTheme.Card);
            if (Lots.Count == 0)
            {
                GUI.Label(new Rect(list.x + 12, list.y + 12, area.width - 24, 120),
                    "No land for sale on this map. Land comes up for sale on generated maps: start a new world with \"Generate the map\" on.", ShopTheme.Body);
                return;
            }
            int mine = 0; foreach (var l in Lots) if (l.owner == Me) mine++;
            if (GUI.Button(new Rect(list.x + 6, list.y + 6, listW / 2 - 9, 30), "For sale", !showMine ? ShopTheme.TabOn : ShopTheme.Tab)) showMine = false;
            if (GUI.Button(new Rect(list.x + listW / 2 + 3, list.y + 6, listW / 2 - 9, 30), $"Yours  ({mine})", showMine ? ShopTheme.TabOn : ShopTheme.Tab)) showMine = true;
            var rows = new List<Lot>();
            foreach (var l in Lots) if (showMine ? l.owner == Me : l.owner == 0) rows.Add(l);
            rows.Sort((a, b) => (b.frontage ? 1 : 0).CompareTo(a.frontage ? 1 : 0) != 0 ? (b.frontage ? 1 : 0).CompareTo(a.frontage ? 1 : 0) : a.price.CompareTo(b.price));
            const float rowH = 58f;
            var view = new Rect(0, 0, listW - 36, Mathf.Max(list.height - 54, rows.Count * (rowH + 6)));
            scroll = GUI.BeginScrollView(new Rect(list.x + 6, list.y + 44, listW - 12, list.height - 50), scroll, view);
            float y = 0f;
            foreach (var l in rows)
            {
                var rr = new Rect(0, y, view.width, rowH);
                ShopTheme.Fill(rr, sel == l.id || rr.Contains(e.mousePosition) ? ShopTheme.CardHover : ShopTheme.Deep);
                GUI.Label(new Rect(rr.x + 12, rr.y + 6, rr.width - 24, 22), l.name, ShopTheme.CardName);
                GUI.Label(new Rect(rr.x + 12, rr.y + 28, rr.width - 24, 26),
                    $"{l.r.width:0} × {l.r.height:0} m   ·   ${(l.owner == 0 ? l.price : Value(l)):N0}{(l.frontage ? "   ·   highway" : "")}{(l.creek ? "   ·   creek" : "")}", ShopTheme.DimStyle);
                if (e.type == EventType.MouseDown && e.button == 0 && rr.Contains(e.mousePosition)) { sel = l.id; e.Use(); }
                y += rowH + 6;
            }
            if (rows.Count == 0) GUI.Label(new Rect(12, 12, view.width - 24, 80), showMine ? "You don't own any land yet." : "Everything's sold.", ShopTheme.Body);
            GUI.EndScrollView();

            // right: the lot
            var info = new Rect(area.x + listW + gap, area.y, area.width - listW - gap, area.height);
            ShopTheme.Fill(info, ShopTheme.Card);
            var lot = sel >= 0 && sel < Lots.Count ? Lots[sel] : null;
            if (lot == null) { GUI.Label(new Rect(info.x + 16, info.y + 16, info.width - 32, 80), "Pick a lot to see it.", ShopTheme.Body); return; }
            float x0 = info.x + 20, w = info.width - 40, yy = info.y + 16;
            GUI.Label(new Rect(x0, yy, w, 34), lot.name, ShopTheme.Heading); yy += 40;
            float acres = lot.Area / 4047f;
            Vector2 c = lot.r.center;
            Vector3 me = Camera.main != null ? Camera.main.transform.position : Vector3.zero;
            Vector2 d = c - new Vector2(me.x, me.z);
            string dir = Mathf.Abs(d.x) > Mathf.Abs(d.y) ? (d.x > 0 ? "east" : "west") : (d.y > 0 ? "north" : "south");
            string Line(string a, string b) => $"{a}:  {b}";
            var lines = new List<string>
            {
                Line("Size", $"{lot.r.width:0} × {lot.r.height:0} m ({acres:0.0} acres)"),
                Line("Where", $"{d.magnitude:0} m {dir} of you{(lot.frontage ? ", on the highway" : "")} (the red For Sale sign is on the map)"),
                Line("Ground", lot.flat > 1.05f ? "flat" : lot.flat > 0.85f ? "rolling" : "rough and steep") + (lot.creek ? ", a creek runs through it" : ""),
            };
            foreach (var s in lines) { GUI.Label(new Rect(x0, yy, w, 26), s, ShopTheme.Body); yy += 28; }
            yy += 8;
            if (lot.owner == 0)
            {
                GUI.Label(new Rect(x0, yy, w, 30), $"${lot.price:N0}", ShopTheme.Price); yy += 40;
                GUI.Label(new Rect(x0, yy, w, 80), "What it'll be worth: +35 % with a road in from the highway, +30 % with power, and a house adds the most.", ShopTheme.DimStyle); yy += 60;
                bool can = Economy.Instance != null && Economy.Instance.CanAfford(lot.price);
                GUI.enabled = can;
                if (GUI.Button(new Rect(x0, yy, 260, 46), can ? $"Buy for ${lot.price:N0}" : "Not enough money", ShopTheme.BuyButton)) Buy(lot);
                GUI.enabled = true;
            }
            else if (lot.owner != Me) GUI.Label(new Rect(x0, yy, w, 30), "Sold to someone else.", ShopTheme.Body);
            else
            {
                GUI.Label(new Rect(x0, yy, w, 30), $"Worth ${Value(lot):N0}  (you paid ${lot.price:N0})", ShopTheme.Price); yy += 44;
                string Tick(bool b) => b ? "✓" : "–";
                GUI.Label(new Rect(x0, yy, w, 26), $"{Tick(lot.Road)}  Road in from the highway  (+35 %)   {(lot.Road ? "" : $"{lot.roadLen:0} of {RoadNeeded:0} m{(lot.roadLinked || lot.roadLen < 1f ? "" : ", not joined to the highway yet")}")}", ShopTheme.Body); yy += 28;
                GUI.Label(new Rect(x0, yy, w, 26), $"{Tick(lot.power)}  Power  (+30 %)   {(lot.power ? "" : "the power truck is coming: poles from the highway's line")}", ShopTheme.Body); yy += 28;
                GUI.Label(new Rect(x0, yy, w, 26), $"{Tick(lot.house)}  A house  (+100 % and $40,000)", ShopTheme.Body); yy += 36;
                GUI.Label(new Rect(x0, yy, w, 80), "Lay the road with a dozer or the grader: drive in from the highway with the blade on the ground.", ShopTheme.DimStyle);
            }
        }
    }
}
