using FPSBase.Core;
using FPSBase.Mining;
using UnityEngine;

namespace FPSBase.EditorTools
{
    /// <summary>The shops in town: the fuel station, the assay office (gold buyer), the equipment dealer with its sales lot; the heavy yard by the claim.</summary>
    public static partial class ProjectBootstrap
    {
        // (Nov 27 2026, "make them actual buildings inside the town and spread them out") the outpost's yard is gone: the
        // fuel station stands at the edge of town where the road comes in, the gold buyer at the south end of East Ave and
        // the dealer with its sales lot at the north end. The heavy-equipment yard stays by the claim.
        static readonly Vector3 OutpostCenter = new Vector3(470f, 0f, 10f); // (the town: its safe zone)
        const float OutpostRadius = 150f;
        static readonly Vector3 HeavyYard = new Vector3(104f, 0f, 24f);
        static readonly Vector3 FuelAt = new Vector3(342f, 0f, 33f), AssayAt = new Vector3(543f, 0f, -78f), DealerAt = new Vector3(518f, 0f, 104f);
        /// <summary>The town ground under the shops and their lots: not diggable (BuildCity adds them).</summary>
        static readonly System.Collections.Generic.List<Rect> ShopHard = new();

        static void BuildOutpost(Mats m, VehicleMats vm, VehiclePrefabs prefabs)
        {
            ShopHard.Clear();
            var root = new GameObject("Town Shops (Safe Zone)");
            root.transform.position = OutpostCenter;
            var zone = root.AddComponent<SafeZone>();
            zone.zoneName = "Pine Hollow"; zone.radius = OutpostRadius;
            var rt = root.transform;
            BuildFuelStation(rt, FuelAt, m, vm);
            BuildAssayOffice(rt, AssayAt, m);
            BuildDealer(rt, DealerAt, m, prefabs);
            MapMark(rt.Find("Fuel Station"), "Fuel station", new Color(0.95f, 0.3f, 0.25f), new Vector3(0f, 0f, -12f));
            MapMark(rt.Find("Assay Office (Gold Buyer)"), "Gold buyer", new Color(1f, 0.85f, 0.2f), new Vector3(12f, 0f, 0f));
            MapMark(rt.Find("Equipment Dealer"), "Dealer", new Color(0.4f, 0.65f, 1f), new Vector3(30f, 0f, 0f));
            var heavy = new GameObject("Heavy Equipment Yard (marker)").transform;
            heavy.position = HeavyYard;
            MapMark(heavy, "Heavy yard", new Color(1f, 0.75f, 0.1f), new Vector3(-10f, 0f, 0f));
        }

        struct ShopMats { public Material wall, trim, roof, sign, glass, door, awning; }

        /// <summary>
        /// A shop building in `root`'s frame, its front (local +z) on the street: walls with a glass store front and a
        /// door you can walk through, a flat roof behind a parapet, a sign band over the windows, an awning.
        /// </summary>
        static void Shop(Transform root, float w, float d, float h, ShopMats s, string sign)
        {
            {
                // its floor: the town ground is kept below it, not dug, no grass inside
                bool turned = Mathf.Abs(Mathf.Sin(root.eulerAngles.y * Mathf.Deg2Rad)) > 0.5f;
                float sx = turned ? d : w, sz = turned ? w : d;
                ShopHard.Add(new Rect(root.position.x - sx / 2f, root.position.z - sz / 2f, sx, sz));
            }
            float t = 0.25f, fz = d / 2f;
            Part(root, "Wall Back", new Vector3(0f, h / 2f, -fz), new Vector3(w, h, t), s.wall, true);
            Part(root, "Wall L", new Vector3(-w / 2f, h / 2f, 0f), new Vector3(t, h, d), s.wall, true);
            Part(root, "Wall R", new Vector3(w / 2f, h / 2f, 0f), new Vector3(t, h, d), s.wall, true);
            // the front: brick piers, store windows each side of a door
            float doorW = 1.8f, pier = 0.9f, glassW = (w - doorW) / 2f - pier;
            Part(root, "Pier L", new Vector3(-w / 2f + pier / 2f, h / 2f, fz), new Vector3(pier, h, t), s.wall, true);
            Part(root, "Pier R", new Vector3(w / 2f - pier / 2f, h / 2f, fz), new Vector3(pier, h, t), s.wall, true);
            foreach (int sd in new[] { -1, 1 })
            {
                float cx = sd * (doorW / 2f + glassW / 2f);
                Part(root, "Store Window", new Vector3(cx, 1.55f, fz), new Vector3(glassW, 2.3f, 0.08f), s.glass, true);
                Part(root, "Window Sill", new Vector3(cx, 0.25f, fz), new Vector3(glassW, 0.5f, t), s.trim, true);
                Part(root, "Window Head", new Vector3(cx, 2.85f, fz + 0.02f), new Vector3(glassW, 0.12f, t), s.trim);
                for (int k = 1; k < 3; k++) Part(root, "Mullion", new Vector3(cx - glassW / 2f + glassW * k / 3f, 1.55f, fz + 0.05f), new Vector3(0.08f, 2.3f, 0.06f), s.trim);
            }
            Part(root, "Door", new Vector3(0f, 1.15f, fz - 0.6f), new Vector3(doorW - 0.2f, 2.3f, 0.06f), s.door);
            Part(root, "Over Door", new Vector3(0f, (2.9f + h) / 2f, fz), new Vector3(doorW, h - 2.9f, t), s.wall, true);
            Part(root, "Front Band", new Vector3(0f, (2.9f + h) / 2f, fz), new Vector3(w - 2f * pier, h - 2.9f, t * 0.9f), s.wall, true);
            // the sign band, the roof behind a parapet, the awning
            Part(root, "Sign Band", new Vector3(0f, h - 0.75f, fz + 0.16f), new Vector3(w * 0.8f, 0.9f, 0.08f), s.sign);
            Part(root, "Sign Letters", new Vector3(0f, h - 0.75f, fz + 0.21f), new Vector3(w * 0.6f, 0.32f, 0.02f), s.trim);
            Part(root, "Roof", new Vector3(0f, h + 0.1f, 0f), new Vector3(w + 0.1f, 0.2f, d + 0.1f), s.roof, true);
            Part(root, "Parapet Front", new Vector3(0f, h + 0.45f, fz), new Vector3(w + 0.3f, 0.7f, 0.3f), s.trim);
            Part(root, "Parapet Back", new Vector3(0f, h + 0.3f, -fz), new Vector3(w + 0.3f, 0.4f, 0.3f), s.trim);
            foreach (int sd in new[] { -1, 1 }) Part(root, "Parapet Side", new Vector3(sd * w / 2f, h + 0.3f, 0f), new Vector3(0.3f, 0.4f, d + 0.3f), s.trim);
            var aw = Part(root, "Awning", new Vector3(0f, 3.05f, fz + 0.75f), new Vector3(w - 2f * pier, 0.08f, 1.6f), s.awning);
            aw.transform.localRotation = Quaternion.Euler(-14f, 0f, 0f);
            Part(root, "Floor", new Vector3(0f, 0.06f, 0f), new Vector3(w, 0.12f, d), s.trim, true);
            Part(root, "Front Step", new Vector3(0f, 0.06f, fz + 0.8f), new Vector3(doorW + 1.4f, 0.12f, 1.4f), s.trim, true);
            var label = root.gameObject.AddComponent<FPSBase.City.StreetSign>();
            label.text = sign; label.showWithin = 45f;
        }

        static ShopMats ShopLook(string name, Color wall, Color sign, Color awning) => new ShopMats
        {
            wall = ColorMat($"Shop_{name}_Wall", wall, 0f, 0.15f),
            trim = ColorMat("Shop_Trim", new Color(0.92f, 0.91f, 0.88f), 0f, 0.25f),
            roof = ColorMat("Shop_Roof", new Color(0.24f, 0.24f, 0.25f), 0f, 0.2f),
            sign = ColorMat($"Shop_{name}_Sign", sign, 0f, 0.35f),
            glass = ColorMat("Shop_Glass", new Color(0.18f, 0.27f, 0.33f), 0.3f, 0.92f),
            door = ColorMat("Shop_Door_Glass", new Color(0.22f, 0.3f, 0.34f), 0.3f, 0.9f),
            awning = ColorMat($"Shop_{name}_Awning", awning, 0f, 0.3f),
        };

        /// <summary>A flat paved area (a forecourt or a lot), not diggable, with white lines where asked.</summary>
        static void Paving(Transform parent, string name, Vector3 c, Vector2 size, Material mat)
        {
            var p = Block(parent, name, c + new Vector3(0f, 0.04f - 0.15f, 0f), new Vector3(size.x, 0.3f, size.y), mat, 4f);
            UnityEditor.GameObjectUtility.SetStaticEditorFlags(p, UnityEditor.StaticEditorFlags.BatchingStatic);
            ShopHard.Add(new Rect(c.x - size.x / 2f, c.z - size.y / 2f, size.x, size.y));
        }

        static void BuildFuelStation(Transform parent, Vector3 at, Mats m, VehicleMats vm)
        {
            // where the road comes into town: a forecourt off the road, a canopy over two diesel islands, the store behind
            var root = new GameObject("Fuel Station").transform;
            root.SetParent(parent, true);
            root.position = at;
            root.rotation = Quaternion.Euler(0f, 180f, 0f); // (its front, local +z, faces south to the road)
            var asphalt = Flat("Forecourt_Asphalt", new Color(0.2f, 0.2f, 0.21f), 0.15f);
            var paint = Flat("Line_White", new Color(0.9f, 0.9f, 0.88f), 0.2f);
            Paving(parent, "Fuel Station Forecourt", at + new Vector3(0f, 0f, -3f), new Vector2(30f, 26f), asphalt);
            var red = ColorMat("Fuel_Red", new Color(0.78f, 0.12f, 0.1f), 0f, 0.4f);
            var white = ColorMat("Fuel_White", new Color(0.93f, 0.93f, 0.9f), 0f, 0.3f);
            // the canopy (local: toward the road is +z)
            Vector3 cc = new Vector3(0f, 0f, 6f);
            for (int i = 0; i < 4; i++)
                Part(root, "Canopy Post", cc + new Vector3(i < 2 ? -5f : 5f, 2.75f, i % 2 == 0 ? -3.2f : 3.2f), new Vector3(0.35f, 5.5f, 0.35f), white, true);
            Part(root, "Canopy Roof", cc + new Vector3(0f, 5.7f, 0f), new Vector3(14f, 0.5f, 9f), white, true);
            Part(root, "Canopy Fascia", cc + new Vector3(0f, 5.7f, 0f), new Vector3(14.1f, 0.42f, 9.1f), red);
            Part(root, "Canopy Stripe", cc + new Vector3(0f, 5.45f, 0f), new Vector3(14.15f, 0.08f, 9.15f), white);
            for (int k = 0; k < 2; k++)
            {
                float ix = k == 0 ? -2.6f : 2.6f;
                Part(root, "Pump Island", cc + new Vector3(ix, 0.12f, 0f), new Vector3(1.3f, 0.24f, 5.4f), white, true);
                var pump = new GameObject("Diesel Pump " + (k + 1));
                pump.transform.SetParent(root, false);
                pump.transform.localPosition = cc + new Vector3(ix, 0f, 0f);
                pump.AddComponent<FuelPump>().range = 10f;
                Part(pump.transform, "Pump Body", new Vector3(0f, 1.05f, 0f), new Vector3(0.75f, 1.7f, 0.55f), red, true);
                Part(pump.transform, "Pump Top", new Vector3(0f, 2.0f, 0f), new Vector3(0.8f, 0.2f, 0.6f), white);
                Part(pump.transform, "Pump Display", new Vector3(0f, 1.5f, 0.28f), new Vector3(0.5f, 0.3f, 0.02f), vm.display);
                Part(pump.transform, "Pump Display B", new Vector3(0f, 1.5f, -0.28f), new Vector3(0.5f, 0.3f, 0.02f), vm.display);
                Part(pump.transform, "Hose", new Vector3(0.42f, 1.1f, 0f), new Vector3(0.06f, 0.9f, 0.06f), vm.rubber);
                Part(pump.transform, "Bollard", new Vector3(0f, 0.6f, 2.4f), new Vector3(0.22f, 0.9f, 0.22f), ColorMat("Bollard_Yellow", new Color(0.95f, 0.75f, 0.1f), 0f, 0.3f), true);
            }
            // painted bays on the forecourt
            for (int k = 0; k < 3; k++) Part(root, "Bay Line", new Vector3(8f + k * 3.2f, 0.045f, -3.5f), new Vector3(0.12f, 0.01f, 5f), paint);
            // the store
            var store = new GameObject("Store").transform;
            store.SetParent(root, false);
            store.localPosition = new Vector3(0f, 0f, -6f);
            Shop(store, 14f, 9f, 4.2f, ShopLook("Fuel", new Color(0.85f, 0.82f, 0.76f), new Color(0.78f, 0.12f, 0.1f), new Color(0.78f, 0.12f, 0.1f)), "Pine Hollow Fuel\nDiesel for your machines");
            // the bulk tank beside it, the price sign by the road
            var tank = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            tank.name = "Bulk Diesel Tank";
            tank.transform.SetParent(root, false);
            tank.transform.localPosition = new Vector3(-11.5f, 1.5f, -7f);
            tank.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            tank.transform.localScale = new Vector3(2.6f, 3.4f, 2.6f);
            tank.GetComponent<MeshRenderer>().sharedMaterial = white;
            var pole = new GameObject("Price Sign").transform;
            pole.SetParent(root, false);
            pole.localPosition = new Vector3(-12f, 0f, 11.5f);
            Part(pole, "Pole", new Vector3(0f, 3f, 0f), new Vector3(0.3f, 6f, 0.3f), white, true);
            Part(pole, "Board", new Vector3(0f, 6.2f, 0f), new Vector3(2.6f, 1.8f, 0.3f), red);
            Part(pole, "Board Face", new Vector3(0f, 5.9f, 0.16f), new Vector3(2.2f, 0.7f, 0.02f), white);
            Part(pole, "Board Face B", new Vector3(0f, 5.9f, -0.16f), new Vector3(2.2f, 0.7f, 0.02f), white);
        }

        static void BuildAssayOffice(Transform parent, Vector3 at, Mats m)
        {
            // the gold buyer: a brick office at the south end of East Ave, its front on the avenue (east)
            var root = new GameObject("Assay Office (Gold Buyer)");
            root.transform.SetParent(parent, true);
            root.transform.position = at;
            root.transform.rotation = Quaternion.Euler(0f, 90f, 0f);
            root.AddComponent<GoldBuyer>();
            var t = root.transform;
            Paving(parent, "Gold Buyer Parking", at + new Vector3(12f, 0f, 0f), new Vector2(14f, 22f), Flat("Lot_Asphalt", new Color(0.22f, 0.22f, 0.23f), 0.15f));
            Shop(t, 15f, 11f, 4.6f, ShopLook("Assay", new Color(0.55f, 0.27f, 0.2f), new Color(0.12f, 0.2f, 0.36f), new Color(0.12f, 0.2f, 0.36f)), "Pine Hollow Assay & Gold Exchange\nWe buy gold");
            var wood = ColorMat("Assay_Counter", new Color(0.45f, 0.3f, 0.18f), 0f, 0.3f);
            Part(t, "Counter", new Vector3(0f, 0.6f, -1.5f), new Vector3(8f, 1.1f, 0.7f), wood, true);
            Part(t, "Scale", new Vector3(1.5f, 1.25f, -1.5f), new Vector3(0.5f, 0.2f, 0.4f), ColorMat("Brass", new Color(0.75f, 0.6f, 0.25f), 0.8f, 0.6f));
            Part(t, "Safe", new Vector3(-5.5f, 0.8f, -4.5f), new Vector3(1.2f, 1.6f, 1f), ColorMat("Safe_Green", new Color(0.18f, 0.28f, 0.22f), 0.5f, 0.4f), true);
        }

        static void BuildDealer(Transform parent, Vector3 at, Mats m, VehiclePrefabs prefabs)
        {
            // the equipment dealer: a showroom with a service bay at the north end of East Ave, the sales lot in front
            var root = new GameObject("Equipment Dealer");
            root.transform.SetParent(parent, true);
            root.transform.position = at;
            root.transform.rotation = Quaternion.Euler(0f, 90f, 0f); // (its front faces the avenue, east)
            var dealer = root.AddComponent<VehicleDealer>();
            var t = root.transform;
            var look = ShopLook("Dealer", new Color(0.82f, 0.83f, 0.84f), new Color(0.95f, 0.65f, 0.05f), new Color(0.95f, 0.65f, 0.05f));
            Shop(t, 20f, 14f, 6f, look, "Pine Hollow Equipment Sales\nExcavators · dozers · trucks");
            Part(t, "Service Bay Door", new Vector3(-10.02f, 2.4f, 1.5f), new Vector3(0.1f, 4.8f, 5f), look.trim);
            Part(t, "Sales Desk", new Vector3(0f, 0.6f, -2f), new Vector3(4f, 1.1f, 0.9f), ColorMat("Dealer_Desk", new Color(0.3f, 0.3f, 0.32f), 0.2f, 0.4f), true);
            // the sales lot between the showroom and the avenue
            Paving(parent, "Dealer Sales Lot", at + new Vector3(26.5f, 0f, -1f), new Vector2(39f, 26f), Flat("Lot_Asphalt", new Color(0.22f, 0.22f, 0.23f), 0.15f));
            var spots = new Transform[4];
            for (int i = 0; i < 4; i++)
            {
                var s = new GameObject("Lot Spot " + (i + 1)).transform;
                s.SetParent(parent, true);
                s.position = at + new Vector3(22f + (i / 2) * 12f, 0.1f, -6.5f + (i % 2) * 13f);
                s.rotation = Quaternion.Euler(0f, 90f, 0f);
                spots[i] = s;
            }
            dealer.lotSpots = spots;
            // flag poles along the lot's front
            var flagM = ColorMat("Dealer_Flag", new Color(0.95f, 0.65f, 0.05f), 0f, 0.3f);
            var poleM = ColorMat("Flag_Pole", new Color(0.8f, 0.8f, 0.82f), 0.7f, 0.5f);
            for (int i = 0; i < 4; i++)
            {
                var fp = new GameObject("Flag Pole").transform;
                fp.SetParent(parent, true);
                fp.position = at + new Vector3(43f, 0f, -12f + i * 8f);
                Part(fp, "Pole", new Vector3(0f, 3.5f, 0f), new Vector3(0.12f, 7f, 0.12f), poleM, true);
                Part(fp, "Flag", new Vector3(0f, 6.4f, 0.6f), new Vector3(0.03f, 0.9f, 1.2f), flagM);
            }

            // heavy-equipment yard on the dirt field, east of the wash plant: room for 90 t machines
            var yard = new GameObject("Heavy Equipment Yard").transform;
            yard.SetParent(parent, true);
            var heavy = new Transform[6];
            for (int i = 0; i < 6; i++)
            {
                var s = new GameObject("Heavy Spot " + (i + 1)).transform;
                s.SetParent(yard, true);
                s.position = HeavyYard + new Vector3((i % 3) * 18f, 0f, (i / 3) * 20f);
                s.rotation = Quaternion.Euler(0f, 180f, 0f);
                heavy[i] = s;
            }
            dealer.heavyLotSpots = heavy;
            var flag = Flat("SurveyFlag", new Color(1f, 0.45f, 0.05f));
            foreach (var corner in new[] { new Vector3(-8f, 0f, -10f), new Vector3(44f, 0f, -10f), new Vector3(-8f, 0f, 30f), new Vector3(44f, 0f, 30f) })
            {
                var post = new GameObject("Yard Post").transform;
                post.SetParent(yard, true);
                post.position = HeavyYard + corner;
                Part(post, "Post", new Vector3(0f, 1f, 0f), new Vector3(0.15f, 2f, 0.15f), m.wood);
                Part(post, "Flag", new Vector3(0.3f, 1.75f, 0f), new Vector3(0.55f, 0.32f, 0.03f), flag);
            }

            string ex = "Machines of 20 t and up are delivered to the heavy-equipment yard east of the wash plant.";
            VehicleDealer.Listing L(string cat, string name, float price, GameObject prefab, bool big, string desc) =>
                new VehicleDealer.Listing { category = cat, name = name, price = price, prefab = prefab, heavy = big, description = desc };
            // (Dec 2026) a machine no longer sold: kept in its place in the list (a save keeps a machine by it), out of the shop, on the
            // machine that took its place
            VehicleDealer.Listing Gone(VehicleDealer.Listing l) { l.hidden = true; return l; }
            var e = prefabs.excavators; var dz = prefabs.dozers;
            dealer.listings = new[]
            {
                Gone(L("Starter machines", "Mini Excavator 1.5t", 18000f, prefabs.mini, false, "Another 1.5 t mini excavator: 80 L bucket and a backfill blade.")),
                L("Starter machines", "GMT400 3/4-Ton 4x4 Pickup", 11500f, prefabs.pickup, false, "Another '90s starter pickup: dump box (2.0 m³, or 1.5 m³ with the tank in), 265 L tidy tank to refuel your machines in the field (take it out for a bigger box), pintle hook for the fuel bowser and the tilt trailer, and a gooseneck ball you can fit in the bed for the gooseneck trailer. 2WD / 4-high / 4-low. 130 L tank."),
                L("Excavators", "Compact Excavator 5 t", 48000f, e[0], false, "160 L bucket (170 L on the Arctic and Blackout models) and a front backfill blade (blade up/down keys): push dirt forward, or drag it back in reverse. 75 L tank."),
                L("Excavators", "Excavator 20 t", 165000f, e[1], true, "1.4 m³ bucket (1.0 m³ on the Arctic and Blackout models), twin boom rams and a dozer blade for backfilling. The workhorse: reaches bedrock easily. 340 L tank. " + ex),
                L("Excavators", "Heavy Excavator 50 t", 420000f, e[2], true, "3.1 m³ bucket, catwalks and handrails. Fills a haul truck in four passes. 700 L tank."),
                Gone(L("Excavators", "Mass Excavator 70 t", 680000f, e[2], true, "5.4 m³ mining bucket with wear shrouds. Late-game production machine. 950 L tank.")),
                L("Excavators", "Mining Excavator 100 t", 950000f, e[3], true, "7.7 m³ bucket - the biggest digger on the claim. Slow, hungry, unstoppable. 1,300 L tank."),
                L("Dozers & loaders", "Bulldozer (small crawler)", 85000f, prefabs.dozer, false, "2.5 m blade. Cuts and pushes dirt, strips overburden fast, builds piles. 200 L tank."),
                L("Dozers & loaders", "Medium Dozer 22 t", 260000f, dz[0], true, "3.45 m semi-U blade on push arms (5.6 m³) and a 3-shank ripper: rip hard ground, then push it. 400 L tank."),
                L("Dozers & loaders", "Mining Dozer 66.5 t", 820000f, dz[1], true, "4.7 m U blade (18.5 m³) and a single giant ripper shank. Moves a hillside. 1,100 L tank."),
                L("Dozers & loaders", "Wheel Loader 6 t", 65000f, prefabs.loader, false, "Compact articulated loader, 1.05 m³ bucket on a Z-bar linkage: it bends in the middle to steer. Scoops piles, carries dirt and loads trucks or the hopper. 150 L tank."),
                Gone(L("Skid steers & grader", "Stand-On Mini Track Loader 1 t", 32000f, prefabs.skids[0], false, "Ride-on-the-back mini track loader with a 160 L bucket. Tiny, nimble, fits anywhere. 30 L tank.")),
                L("Skid steers & grader", "Wheeled Skid Steer 3.6 t", 62000f, prefabs.skids[1], false, "0.48 m³ bucket, skid steering: spins on the spot. Quick on hard ground. 95 L tank."),
                L("Skid steers & grader", "Compact Track Loader 5.2 t", 89000f, prefabs.skids[2], false, "0.78 m³ bucket on rubber tracks: pushes and carries in soft dirt. 105 L tank."),
                L("Skid steers & grader", "Motor Grader 19.5 t", 340000f, prefabs.grader, true, "4.27 m moldboard on a drawbar and circle: lift each end, turn, side-shift and pitch it, plus articulation, wheel lean and a rear ripper. Cuts and spreads dirt and gravel into flat roads. 416 L tank. " + ex),
                Gone(L("Trucks", "Single-Axle Dump Truck", 58000f, prefabs.dumpTruck, false, "6 m³ dump box (4x the pickup). 250 L tank.")),
                L("Trucks", "Articulated Haul Truck 25t", 220000f, prefabs.hauler, false, "6x6 articulated dump truck with an 8 m³ scow body (level with its sides; it heaps to about 12): it bends at the hitch to steer and all six wheels drive, so it goes where a road truck can't. Slow but moves a mountain. 400 L tank."),
                L("Transport & fuel", "Field Fuel Bowser 3,500 L", 18000f, prefabs.bowser, false, "Tandem-axle diesel trailer with a pump, meter and hose reel. Tow it with a pickup's pintle hook, fill it at the fuel pump (look at it, scroll to Refuel), park it by your machines to fuel them. Comes with 1,200 L."),
                L("Transport & fuel", "Tilt-Deck Equipment Trailer 7 t", 9500f, prefabs.tilt7, false, "Bumper-pull tandem trailer (4.9 m oak deck, 7 t payload) for the pickup's hitch. Hydraulic tilt deck: tilt it down from its menu, drive on over the back, level it and the machine is chained down. Carries the skid steers and the 5 t excavator."),
                L("Transport & fuel", "Gooseneck Equipment Trailer 10 t", 14500f, prefabs.goose10, false, "Tandem-dual gooseneck trailer (7 m deck, 10 t payload). Fit the gooseneck ball in the pickup's bed and back in under the coupler. Folding ramps at the back: lower them, drive on, park and it's chained down. Carries the skid steers and the 5 t excavator."),
                L("Transport & fuel", "Semi Truck 25 t + RGN Lowboy", 145000f, prefabs.semis[0], true, "Tandem-drive tractor with a condo sleeper and a 25 t removable-gooseneck lowboy (6.4 m deck). Detach the neck to drop the deck, drive a machine on over the front, hook the neck back on and haul it. 600 L tank."),
                L("Transport & fuel", "Semi Truck 55 t + RGN Lowboy", 230000f, prefabs.semis[1], true, "Tri-drive heavy hauler with a 55 t RGN lowboy (7.4 m deck, 3 axles). Carries the 20 t and 50 t excavators and the 22 t dozer. 900 L tank."),
                L("Transport & fuel", "Semi Truck 95 t + RGN Lowboy", 360000f, prefabs.semis[2], true, "Quad-drive mining hauler, 95 t RGN lowboy with a 5.2 m wide deck and a two-axle booster. Moves the 100 t excavator and the mining dozer. 1,200 L tank."),
                // (new machines go on the end: a save keeps a machine by its place in this list)
                Gone(L("Excavators", "Mining Shovel 150 t", 1650000f, e[3], true, "12.5 m³ bucket on a 9.4 m boom: just massive. Two-storey house with catwalks, fills the 60 t mining haul truck in three passes. Too big for any lowboy: it's delivered to the heavy yard and walks from there. 2,200 L tank.")),
                L("Trucks", "Articulated Haul Truck 50 t", 780000f, prefabs.miningHauler, true, "Heavy 6x6 articulated hauler, 13.5 m³ rock body (level with its sides; it heaps to about 19) with a cab-protector canopy, ladder and handrails. The 50 t excavator fills it in four to six passes. 800 L tank. " + ex),
                L("Trucks", "Concrete Mixer Truck", 135000f, prefabs.mixer, false, "Tandem-axle ready-mix truck with an 8 m³ drum. Back the hopper in under the chute at the concrete plant (east of the block yard) and order a load, drive it to your house site with the drum turning, swing the chute with the arrow keys and hold the pour key. Concrete stays workable for 20 minutes after it's batched. 300 L tank."),
                Gone(L("Trucks", "Dump Truck 5 t (cab-over)", 42000f, prefabs.dump5, false, "Cab-over site dump truck, 3.6 m³ box with dual rear wheels and a side ladder. Small, quick and cheap to run: gravel, topsoil and spoil around town. 150 L tank.")),
                L("Trucks", "Dump Truck 10 t", 72000f, prefabs.dump10, false, "Conventional-hood dump truck, 3.2 m³ box (level with its sides; it heaps to about 5.5, 9 t of dirt) with a cab shield and a tarp arm, dual rear wheels. Tows the equipment trailers. 250 L tank."),
                L("Dozers & loaders", "Wheel Loader 15 t", 185000f, prefabs.loader15, false, "Medium articulated loader, 2.65 m³ bucket on a Z-bar linkage. Fills the 10 t truck in two passes. 280 L tank."),
                L("Trucks", "Water Truck 2,000 gal", 96000f, prefabs.water, false, "Single rear axle on duals, a 2,000 US gal (7,570 L) steel tank, a 3 in self-priming pump off the PTO (about 1,500 L a minute) and 30 m of 3 in hose on a reel at the back. Get out at the pump panel (back, right side): take the hose, walk it to a creek or a pond or another water truck's hatch and drop it in, then suck in or pump out from the panel. Free-wheel the reel to walk it out, retract to wind it back in. 300 L tank."),
                L("Trucks", "Line Truck (Digger Derrick)", 245000f, prefabs.lineTruck, false, "Tandem utility truck with a digger derrick: a 3-section telescopic boom (6 to 14 m) on a turret, a 24 in auger and a rack of four 40 ft class 4 poles. Park it, swing and run the boom out with the arrow keys and E / Q, and R sets a pole under the tip: it digs the hole 6 ft deep and stands the pole in. Within 70 m of the highway's power line (or a pole that's wired) it's wired up on its own. R over a pole pulls it. Restock the rack from the truck's menu. 380 L tank."),
                Gone(L("Dozers & loaders", "Wheel Loader 30 t", 390000f, prefabs.loader30, true, "Heavy quarry loader, 4.8 m³ rock bucket with teeth, a wide stance and a full cab. Fills the 25 t hauler in three passes. 520 L tank. " + ex)),
                L("Excavators", "Excavator 20 t High & Wide", 215000f, e[4], true, "The 20 t on a raised, wide-set undercarriage: the house sits 0.6 m higher and the tracks 0.8 m further apart, so it's steadier lifting over the side, sees over its work and walks through deep water and soft ground. 1.4 m³ bucket (1.0 m³ on the Arctic and Blackout models), hydraulic thumb and a wide dozer blade. 400 L tank. " + ex),
            };
            // (Dec 2026) every machine in its other two paints: hidden listings on the end that the paint buttons pick (a save keeps a
            // machine by its place in the list: a machine added later goes after these, and gets its paints after it in turn)
            dealer.listings = WithPaints(dealer.listings, prefabs);
            // (Dec 10 2026) the jetboat and its trailer, after the paints (a save keeps a machine by its place in this list)
            var more = new System.Collections.Generic.List<VehicleDealer.Listing>(dealer.listings)
            {
                L("Transport & fuel", "Jetboat 5.7 m", 52000f, prefabs.jetboat, false, "Welded-aluminium river jetboat: a V-bottom hull that floats about 25 cm deep, a big-block driving a water jet (no propeller to hit rocks), about 60 km/h on the plane. Steer by turning the jet's nozzle (it needs throttle to turn), reverse bucket to back up. Runs the rivers and creeks; tied off where you leave it. Two bucket seats, a rear bench, 150 L tank. Haul it on the jetboat trailer."),
                L("Transport & fuel", "Jetboat Trailer", 6500f, prefabs.boatTrailer, false, "Galvanised single-axle bumper-pull boat trailer for the pickup's pintle hook: carpeted bunks, keel rollers, winch post with a bow stop and strap. Back it into the river and the jetboat floats off on its short bow rope (untie it from the menu); to load, tie the rope on, pull out of the water and the winch draws it up the bunks."),
            };
            dealer.listings = more.ToArray();
        }

        static VehicleDealer.Listing[] WithPaints(VehicleDealer.Listing[] list, VehiclePrefabs prefabs)
        {
            var all = new System.Collections.Generic.List<VehicleDealer.Listing>(list);
            for (int i = 0; i < list.Length; i++)
            {
                var l = list[i];
                if (l.hidden || l.prefab == null || l.paints != null && l.paints.Length > 0 || !prefabs.paints.TryGetValue(l.prefab, out var v)) continue;
                var idx = new int[v.Length];
                for (int d = 0; d < v.Length; d++)
                {
                    if (v[d] == l.prefab) { idx[d] = i; continue; }
                    if (v[d] == null) { idx[d] = -1; continue; }
                    idx[d] = all.Count;
                    all.Add(new VehicleDealer.Listing { category = l.category, name = $"{l.name} ({PaintNames[d]})", price = l.price, prefab = v[d], heavy = l.heavy, description = l.description, hidden = true });
                }
                l.paints = idx; l.paintNames = PaintNames; l.paintColors = PaintSwatches;
            }
            return all.ToArray();
        }
    }
}
