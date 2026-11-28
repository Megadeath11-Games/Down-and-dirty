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
            public float Acres => Area / Acre;
            /// <summary>Crown land: kept by the Crown, not for sale, and no digging on it.</summary>
            public bool crown;
        }

        public const float Acre = 4046.86f;
        /// <summary>The crown land (not for sale, no digging).</summary>
        public readonly List<Lot> Crown = new();
        /// <summary>Is this spot crown land?</summary>
        public bool IsCrown(float x, float z)
        {
            foreach (var c in Crown) if (c.r.Contains(new Vector2(x, z))) return true;
            return false;
        }
        public static bool CrownAt(float x, float z) => Instance != null && Instance.IsCrown(x, z);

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

        void Awake() { Instance = this; FPSBase.Mining.DigSite.NoDigAt = CrownAt; }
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
            foreach (var l in Lots) { if (l.sign != null) Destroy(l.sign); if (l.stakes != null) Destroy(l.stakes); }
            foreach (var l in Crown) if (l.sign != null) Destroy(l.sign);
            if (roadRoot != null) Destroy(roadRoot);
            Lots.Clear(); Crown.Clear();
            // (Nov 28 2026, "make the property for sale all differnt sizes measured in acres and prices and locations etc. with
            // some being crown land you cannot buy and cannot dig there")
            var rng = new System.Random(WorldGen.Current.seed * 31 + 7);
            float R(float a, float c) => a + (float)rng.NextDouble() * (c - a);
            var b = WorldGen.Bounds;
            // the crown land first: big pieces out in the country
            int wantCrown = WorldGen.Current.Big ? 7 : 3;
            for (int t = 0; t < 300 && Crown.Count < wantCrown; t++)
            {
                float w = R(180f, 420f), h = R(180f, 420f);
                var r = new Rect(R(b.xMin + 10f, b.xMax - 10f - w), R(b.yMin + 10f, b.yMax - 10f - h), w, h);
                if (!Clear(r, 0.05f, 40f)) continue;
                var grow = new Rect(r.x - 80f, r.y - 80f, r.width + 160f, r.height + 160f);
                if (Crown.Exists(o => o.r.Overlaps(grow))) continue;
                Crown.Add(new Lot { r = r, crown = true, id = -1 - Crown.Count });
            }
            // along the highway, both sides: all widths and depths
            foreach (int side in new[] { -1, 1 })
                for (float z = b.yMin + 15f; z < b.yMax - 50f;)
                {
                    float len = R(40f, 150f), depth = R(50f, 220f);
                    if (z + len > b.yMax - 10f) break;
                    float edge = WorldGen.HighwayX(z + len / 2f) + side * (WorldGen.HighwayHalf + 20f);
                    TryAdd(side > 0 ? new Rect(edge, z, depth, len) : new Rect(edge - depth, z, depth, len), true, rng); // (a highway lot may come nearer the start area)
                    z += len + R(6f, 30f);
                }
            // out in the country: from half an acre to forty, the big ones laid out first (else the small ones fill every gap)
            for (int t = 0; t < 6000; t++)
            {
                float acres = t < 1200 ? R(15f, 40f) : t < 2600 ? R(6f, 15f) : t < 4200 ? R(2f, 6f) : R(0.5f, 2f);
                if (t < 1200 && Lots.FindAll(l => l.Acres >= 15f).Count >= 10) continue;
                if (t >= 1200 && t < 2600 && Lots.FindAll(l => l.Acres >= 6f && l.Acres < 15f).Count >= 25) continue;
                float a = acres * Acre, asp = R(0.6f, 1.7f), w = Mathf.Sqrt(a * asp), h = a / w;
                if (w > b.width - 20f || h > b.height - 20f) continue;
                TryAdd(new Rect(R(b.xMin + 4f, b.xMax - 4f - w), R(b.yMin + 4f, b.yMax - 4f - h), w, h), false, rng);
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
            foreach (var c in Crown) MakeSign(c);
            Debug.Log($"[Property] {Lots.Count} lots for sale ({Lots.FindAll(l => l.frontage).Count} on the highway, {Lots.FindAll(l => l.Acres < 2f).Count} under 2 acres, {Lots.FindAll(l => l.Acres >= 10f).Count} of 10 acres or more), {Crown.Count} pieces of crown land");
        }

        /// <summary>Clear of the start area, the town and their roads, and the highway (`hwPad` off it), all on the map.</summary>
        static bool Clear(Rect r, float protMax, float hwPad)
        {
            var b = WorldGen.Bounds;
            if (r.xMin < b.xMin + 2f || r.xMax > b.xMax - 2f || r.yMin < b.yMin + 2f || r.yMax > b.yMax - 2f) return false;
            int n = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(r.width, r.height) / 25f), 4, 16);
            for (int i = 0; i <= n; i++)
                for (int j = 0; j <= n; j++)
                {
                    float x = Mathf.Lerp(r.xMin, r.xMax, i / (float)n), z = Mathf.Lerp(r.yMin, r.yMax, j / (float)n);
                    if (WorldGen.Protected(x, z) > protMax) return false;
                    if (Mathf.Abs(x - WorldGen.HighwayX(z)) < WorldGen.HighwayHalf + hwPad) return false;
                }
            return true;
        }

        void TryAdd(Rect r, bool frontage, System.Random rng)
        {
            if (!Clear(r, frontage ? 0.45f : 0.15f, 10f)) return;
            foreach (var c in Crown) if (c.r.Overlaps(r)) return;
            var l = Assess(r, frontage, Lots, false);
            if (l == null) return;
            // (a bit up or down on what the land's like, as prices are)
            l.price = Round(l.price * (0.85f + (float)rng.NextDouble() * 0.3f));
            Lots.Add(l);
        }

        static float Round(float p) => p < 100000f ? Mathf.Round(p / 500f) * 500f : Mathf.Round(p / 1000f) * 1000f;

        /// <summary>A lot here if it's clear of the others and fit to sell, priced (`oldPrices`: as before Update 85).</summary>
        static Lot Assess(Rect r, bool frontage, List<Lot> others, bool oldPrices)
        {
            var grow = new Rect(r.x - 4f, r.y - 4f, r.width + 8f, r.height + 8f);
            foreach (var o in others) if (o.r.Overlaps(grow)) return null;
            // how rough the ground is, a creek through it
            float sum = 0f, sum2 = 0f; int k = 0; bool creek = false; float wet = 0f;
            for (int i = 0; i <= 6; i++)
                for (int j = 0; j <= 6; j++)
                {
                    float x = Mathf.Lerp(r.xMin, r.xMax, i / 6f), z = Mathf.Lerp(r.yMin, r.yMax, j / 6f);
                    float y = WorldGen.GroundY(x, z); sum += y; sum2 += y * y; k++;
                    if (WorldGen.WaterEdge(x, z) < 3f) { creek = true; wet += 1f; }
                }
            if (wet > 12f) return null; // (mostly river)
            float mean = sum / k, sd = Mathf.Sqrt(Mathf.Max(0f, sum2 / k - mean * mean));
            if (sd > 22f * (oldPrices ? 1f : Mathf.Sqrt(Mathf.Max(1f, r.width * r.height / Acre / 4f)))) return null; // (a mountainside, not a lot; a big lot has more ups and downs in it)
            var l = new Lot { r = r, frontage = frontage, creek = creek, flat = Mathf.Clamp(1.2f - sd / 15f, 0.6f, 1.2f) };
            float near = 1f + 0.4f * (1f - Mathf.Clamp01(Vector2.Distance(r.center, new Vector2(150f, -20f)) / 700f));
            // (an acre comes cheaper the more of them there are)
            float bulk = oldPrices ? 1f : Mathf.Pow(Mathf.Max(l.Acres, 0.5f) / 2f, -0.2f);
            float p = l.Area * 3.5f * bulk * (frontage ? 1.6f : 1f) * (creek ? 1.25f : 1f) * l.flat * near;
            l.price = oldPrices ? Mathf.Round(p / 500f) * 500f : Round(p);
            return l;
        }

        /// <summary>The lots as they were laid out before Update 85 (to move a saved game's land over).</summary>
        static List<Lot> OldLayout()
        {
            var lots = new List<Lot>();
            var rng = new System.Random(WorldGen.Current.seed * 31 + 7);
            var b = WorldGen.Bounds;
            bool OldClear(Rect r, bool frontage)
            {
                if (r.xMin < b.xMin + 2f || r.xMax > b.xMax - 2f || r.yMin < b.yMin + 2f || r.yMax > b.yMax - 2f) return false;
                for (int i = 0; i <= 4; i++)
                    for (int j = 0; j <= 4; j++)
                    {
                        float x = Mathf.Lerp(r.xMin, r.xMax, i / 4f), z = Mathf.Lerp(r.yMin, r.yMax, j / 4f);
                        if (WorldGen.Protected(x, z) > (frontage ? 0.45f : 0.15f)) return false;
                        if (Mathf.Abs(x - WorldGen.HighwayX(z)) < WorldGen.HighwayHalf + 10f) return false;
                    }
                return true;
            }
            void Add(Rect r, bool frontage) { if (!OldClear(r, frontage)) return; var l = Assess(r, frontage, lots, true); if (l != null) lots.Add(l); }
            for (float z = b.yMin + 15f; z + 60f <= b.yMax - 10f; z += 72f)
            {
                float zc = z + 30f;
                foreach (int side in new[] { -1, 1 })
                {
                    float edge = WorldGen.HighwayX(zc) + side * (WorldGen.HighwayHalf + 20f);
                    float depth = 60f + (float)rng.NextDouble() * 30f;
                    Add(side > 0 ? new Rect(edge, z, depth, 60f) : new Rect(edge - depth, z, depth, 60f), true);
                }
            }
            for (float x = b.xMin + 10f; x + 80f <= b.xMax - 10f; x += 90f)
                for (float z = b.yMin + 10f; z + 80f <= b.yMax - 10f; z += 90f)
                {
                    float w = 60f + (float)rng.NextDouble() * 25f, h = 60f + (float)rng.NextDouble() * 25f;
                    Add(new Rect(x + (float)rng.NextDouble() * (85f - w), z + (float)rng.NextDouble() * (85f - h), w, h), false);
                }
            return lots;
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
            matCrown ??= M(new Color(0.1f, 0.3f, 0.18f));
            if (l.sign != null) Destroy(l.sign);
            if (l.stakes != null) Destroy(l.stakes);
            if (l.crown)
            {
                // crown land: a sign in the middle of each side, facing out
                var croot = new GameObject("Crown Land");
                croot.transform.SetParent(transform, false);
                var face = Face(l);
                var cc = l.r.center;
                foreach (var (p, outward) in new[] { (new Vector2(cc.x, l.r.yMin), Vector3.back), (new Vector2(cc.x, l.r.yMax), Vector3.forward), (new Vector2(l.r.xMin, cc.y), Vector3.left), (new Vector2(l.r.xMax, cc.y), Vector3.right) })
                {
                    if (WorldGen.WaterEdge(p.x, p.y) < 2f) continue;
                    var s = Board(croot.transform, new Vector3(p.x, WorldGen.FootY(p.x, p.y), p.y), Quaternion.LookRotation(-outward), matCrown, face);
                    s.AddComponent<LotSign>().lot = l;
                }
                l.sign = croot;
                return;
            }
            // the sign at the front of the lot (the highway side for a highway lot)
            Vector2 c = l.r.center;
            Vector2 at = c;
            if (l.frontage) at = new Vector2(WorldGen.HighwayX(c.y) < c.x ? l.r.xMin + 2f : l.r.xMax - 2f, c.y);
            var root = Board(transform, new Vector3(at.x, WorldGen.FootY(at.x, at.y), at.y),
                l.frontage ? Quaternion.LookRotation(WorldGen.HighwayX(c.y) < c.x ? Vector3.left : Vector3.right) : Quaternion.identity, l.owner == 0 ? matSale : matSold, Face(l));
            root.name = $"For Sale: {l.name}";
            root.AddComponent<LotSign>().lot = l;
            var mk = root.AddComponent<MapMarker>();
            mk.label = l.owner == 0 ? $"For sale ${l.price:N0}, {l.Acres:0.#} ac" : l.owner == Me ? "Your land" : "Sold";
            mk.color = l.owner == 0 ? new Color(0.9f, 0.3f, 0.25f) : new Color(0.3f, 0.85f, 0.35f);
            mk.travel = false;
            l.sign = root;
            if (l.owner == 0) return;
            // bought: orange stakes at the corners
            var st = new GameObject("Stakes");
            st.transform.SetParent(transform, false);
            foreach (var p in new[] { new Vector2(l.r.xMin, l.r.yMin), new Vector2(l.r.xMax, l.r.yMin), new Vector2(l.r.xMin, l.r.yMax), new Vector2(l.r.xMax, l.r.yMax) })
                Part(st.transform, new Vector3(p.x, WorldGen.FootY(p.x, p.y) + 0.6f, p.y), new Vector3(0.12f, 1.2f, 0.12f), matStake, true);
            l.stakes = st;
        }

        static Material matCrown;
        static readonly System.Globalization.CultureInfo Inv = System.Globalization.CultureInfo.InvariantCulture;

        /// <summary>What's painted on a lot's sign (Nov 28 2026, "make the red forsale signs have the price and acres etc on them").</summary>
        Material Face(Lot l)
        {
            Color white = new Color(0.97f, 0.95f, 0.9f);
            string acres = $"{l.Acres.ToString(l.Acres < 10f ? "0.0" : "0", Inv)} ACRES";
            Texture2D t;
            if (l.crown) t = SignText.Make(256, 136, new Color(0.1f, 0.3f, 0.18f), new Color(0.98f, 0.85f, 0.3f), new[] { ("CROWN LAND", 4), ("NOT FOR SALE", 3), ("NO DIGGING", 4) });
            else if (l.owner == 0) t = SignText.Make(256, 136, new Color(0.72f, 0.1f, 0.08f), white, new[] { ("FOR SALE", 4), ("$" + l.price.ToString("N0", Inv), 5), (acres, 3), ($"LOT {l.id + 1}", 2) });
            else if (l.owner == Me) t = SignText.Make(256, 136, new Color(0.15f, 0.5f, 0.2f), white, new[] { ("SOLD", 5), ("YOUR LAND", 3), (acres, 3), ($"LOT {l.id + 1}", 2) });
            else t = SignText.Make(256, 136, new Color(0.15f, 0.5f, 0.2f), white, new[] { ("SOLD", 6), (acres, 3) });
            return SignText.Material(t);
        }

        /// <summary>A sign on two posts, the board painted with `face` both sides; looked at, it's the lot's (E to buy).</summary>
        GameObject Board(Transform parent, Vector3 at, Quaternion rot, Material board, Material face)
        {
            var root = new GameObject("Sign");
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(at, rot);
            // (the posts either side of the board, not over the lettering)
            Part(root.transform, new Vector3(-0.9f, 0.95f, 0f), new Vector3(0.1f, 1.9f, 0.1f), matPost);
            Part(root.transform, new Vector3(0.9f, 0.95f, 0f), new Vector3(0.1f, 1.9f, 0.1f), matPost);
            Part(root.transform, new Vector3(0f, 1.45f, 0f), new Vector3(1.7f, 0.9f, 0.06f), board);
            foreach (float side in new[] { -1f, 1f })
            {
                var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
                Destroy(q.GetComponent<Collider>());
                q.transform.SetParent(root.transform, false);
                q.transform.localPosition = new Vector3(0f, 1.45f, side * 0.032f);
                q.transform.localRotation = side < 0f ? Quaternion.identity : Quaternion.Euler(0f, 180f, 0f);
                q.transform.localScale = new Vector3(1.64f, 0.86f, 1f);
                q.GetComponent<MeshRenderer>().sharedMaterial = face;
            }
            // (looked at: a trigger round it, so it doesn't stop you)
            var bc = root.AddComponent<BoxCollider>();
            bc.isTrigger = true; bc.center = new Vector3(0f, 1.2f, 0f); bc.size = new Vector3(1.8f, 1.4f, 0.4f);
            return root;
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

        bool wasCrown; float crownTold = -99f;

        void Update()
        {
            if (Lots.Count == 0) return;
            {
                var cam = Camera.main;
                bool inCrown = cam != null && IsCrown(cam.transform.position.x, cam.transform.position.z);
                if (inCrown && !wasCrown && Time.time - crownTold > 20f) { crownTold = Time.time; GameUI.Toast("Crown land: it's not for sale, and you can't dig here"); }
                wasCrown = inCrown;
            }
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
            w.Write(-2); // (the lots of Update 85: before it, the count came first)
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
            bool old = n >= 0;
            if (!old) n = r.ReadInt32();
            List<Lot> was = null;
            for (int i = 0; i < n; i++)
            {
                ulong owner = r.ReadUInt64(); bool power = r.ReadBoolean();
                int nr = r.ReadInt32();
                var pts = new List<Vector3>(nr);
                for (int k = 0; k < nr; k++) pts.Add(new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()));
                if (old)
                {
                    // a save from before the lots changed: the land you'd bought goes to the new lot most over it, or you get
                    // what you paid back if it's crown land now or no lot's there
                    if (owner == 0) continue;
                    was ??= OldLayout();
                    if (i >= was.Count) continue;
                    var o = was[i];
                    Lot best = null; float bestA = 0f;
                    foreach (var l2 in Lots)
                    {
                        if (l2.owner != 0) continue;
                        var a = Rect.MinMaxRect(Mathf.Max(o.r.xMin, l2.r.xMin), Mathf.Max(o.r.yMin, l2.r.yMin), Mathf.Min(o.r.xMax, l2.r.xMax), Mathf.Min(o.r.yMax, l2.r.yMax));
                        float area = a.width > 0f && a.height > 0f ? a.width * a.height : 0f;
                        if (area > bestA) { bestA = area; best = l2; }
                    }
                    if (best == null || bestA < o.Area * 0.25f) { Economy.Instance?.Earn(o.price); Debug.Log($"[Property] an old lot ({o.r}) has no lot now: ${o.price:N0} back"); continue; }
                    best.owner = FPSBase.Net.NetSession.InSession ? owner : Me; best.power = power;
                    foreach (var p in pts) if (best.r.Contains(new Vector2(p.x, p.z))) AddRoad(best, p, false);
                    MakeSign(best);
                    continue;
                }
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
            rows.Sort((a, b) => a.price.CompareTo(b.price));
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
                    $"{l.Acres:0.0} acres   ·   ${(l.owner == 0 ? l.price : Value(l)):N0}{(l.frontage ? "   ·   highway" : "")}{(l.creek ? "   ·   creek" : "")}", ShopTheme.DimStyle);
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
                Line("Size", $"{acres:0.0} acres ({lot.r.width:0} × {lot.r.height:0} m), ${lot.price / Mathf.Max(0.1f, acres):N0} an acre"),
                Line("Where", $"{d.magnitude:0} m {dir} of you{(lot.frontage ? ", on the highway" : "")} (the red For Sale sign is on the map)"),
                Line("Ground", lot.flat > 1.05f ? "flat" : lot.flat > 0.85f ? "rolling" : "rough and steep") + (lot.creek ? ", a creek runs through it" : ""),
                "Or walk up to its sign and buy it there.  Crown land (green signs) isn't for sale, and there's no digging on it.",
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

    /// <summary>A lot's sign: look at it to see what it is, E to buy it there (Nov 28 2026, "be able to buy them from the sign").</summary>
    public class LotSign : Interactable
    {
        public PropertyMarket.Lot lot;

        public override string Prompt
        {
            get
            {
                if (lot == null) return "";
                if (lot.crown) return "Crown land: not for sale, and no digging on it";
                if (lot.owner == 0) return $"{lot.name}:  {lot.Acres:0.0} acres for ${lot.price:N0}";
                if (lot.owner == PropertyMarket.Me) return $"{lot.name}:  your land, {lot.Acres:0.0} acres, worth ${PropertyMarket.Value(lot):N0}";
                return $"{lot.name}:  sold";
            }
        }

        public override void GetOptions(List<InteractOption> list)
        {
            if (lot == null || lot.crown || lot.owner != 0) return;
            bool can = Economy.Instance != null && Economy.Instance.CanAfford(lot.price);
            list.Add(new InteractOption { label = $"Buy it for ${lot.price:N0}", enabled = can, note = can ? null : $"You need ${lot.price:N0} for {lot.name}", run = _ => PropertyMarket.Instance?.Buy(lot) });
        }

        public override void Interact(PlayerInteractor player)
        {
            if (lot != null && !lot.crown && lot.owner == 0) PropertyMarket.Instance?.Buy(lot);
        }
    }
}
