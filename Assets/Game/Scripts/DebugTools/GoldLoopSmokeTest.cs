using System.Collections;
using System.IO;
using System.Text;
using FPSBase.City;
using FPSBase.Core;
using FPSBase.Mining;
using FPSBase.Vehicles;
using UnityEngine;

namespace FPSBase.DebugTools
{
    /// <summary>
    /// Automated check of the gold loop (no input needed): dig -> pour into truck -> pour into hopper -> wash -> clean up -> sell.
    /// Also checks the vehicles settle on the ground. Writes Logs/smoketest.txt and a screenshot.
    /// </summary>
    public class GoldLoopSmokeTest : MonoBehaviour
    {
        public string reportPath = "Logs/smoketest.txt";
        public string shotPath = "Screenshots/mining.png";
        public bool Done { get; private set; }

        readonly StringBuilder log = new();
        public string Report => log.ToString();
        int fails;

        void Check(bool ok, string what) { log.AppendLine((ok ? "PASS  " : "FAIL  ") + what); if (!ok) fails++; }

        IEnumerator Start()
        {
            // (the rocks lying about the map would be in the way of the test spots)
            Boulder.ScatterOnLoad = false; Boulder.ClearScattered();
            FPSBase.World.KnockTree.ScatterOnLoad = false; FPSBase.World.KnockTree.ClearAll();
            // SMOKE_OFF=swell,wet,band,handoff,smooth,slide,pull: run with those changes switched off (the old way)
            string off = System.Environment.GetEnvironmentVariable("SMOKE_OFF") ?? "";
            if (off.Length > 0)
            {
                foreach (var o in off.Split(','))
                    switch (o.Trim())
                    {
                        case "swell": DigSite.SoilSwell = false; break;
                        case "wet": DigSite.WetGround = false; break;
                        case "band": DigSite.SettleBand = false; break;
                        case "handoff": ClumpContainer.Handoff = false; break;
                        case "smooth": DirtGrains.SmoothLanding = false; break;
                        case "slide": ClumpContainer.SoilSlide = false; break;
                        case "pull": RealPull.On = false; break;
                        case "tyres": DumpPickup.TyreBodies = false; break;
                        case "park": VehicleBase.ParkHold = false; break;
                        case "burst": DirtGrains.BurstBump = false; break;
                    }
                log.AppendLine($"INFO  switched off for this run: {off}");
            }
            // SMOKE_ONLY=dig,machines,... runs just those parts (fast iteration); unset runs everything
            string only = System.Environment.GetEnvironmentVariable("SMOKE_ONLY");
            // (timing experiments: GRAIN_MASK=kernels left out, GRAIN_NODRAW=1, GRAIN_NOSHADOW=1)
            if (int.TryParse(System.Environment.GetEnvironmentVariable("GRAIN_MASK") ?? "", out int gmask)) { FPSBase.Grains.GrainPerf.SkipMask = gmask; log.AppendLine($"INFO  grain kernels left out: {gmask}"); }
            if (System.Environment.GetEnvironmentVariable("GRAIN_NODRAW") == "1") { FPSBase.Grains.GrainPerf.SkipDraw = true; log.AppendLine("INFO  grains not drawn"); }
            if (System.Environment.GetEnvironmentVariable("GRAIN_NOSOLVE") == "1") { FPSBase.Grains.GrainPerf.SkipSolve = true; log.AppendLine("INFO  grain solver off"); }
            if (System.Environment.GetEnvironmentVariable("GRAIN_NOSHADOW") == "1") { FPSBase.Grains.GrainPerf.NoChipShadow = true; log.AppendLine("INFO  grains cast no shadows"); }
            if (!string.IsNullOrEmpty(only))
            {
                for (int i = 0; i < 100; i++) yield return new WaitForFixedUpdate();
                foreach (var part0 in only.Split(','))
                {
                    // "grains@shell16+cheek7+teeth0": that case with the bucket's grain steel the old way in those respects
                    string part = part0.Trim(); string vary = "";
                    int at = part.IndexOf('@'); if (at > 0) { vary = part.Substring(at + 1); part = part.Substring(0, at); }
                    float shellT = MiniExcavator.GrainShellT; int bands = MiniExcavator.GrainCheekBands; bool each = MiniExcavator.GrainTeethEach;
                    foreach (var v in vary.Split('+'))
                    {
                        if (v == "shell16") MiniExcavator.GrainShellT = 0.16f;
                        else if (v == "shell13") MiniExcavator.GrainShellT = 0.13f;
                        else if (v == "cheek7") MiniExcavator.GrainCheekBands = 7;
                        else if (v == "teeth0") MiniExcavator.GrainTeethEach = false;
                        else if (v == "bed1") DumpPickup.BedSameGround = true;
                        else if (v == "stall0") MiniExcavator.GrainFullStall = false;
                        else if (v == "push0") FPSBase.Grains.GrainPushers.MeshShaped = false;
                        else if (v == "curl0") MiniExcavator.CurlCarries = false;
                        else if (v == "pack0") MiniExcavator.PackOutOfCut = false;
                        else if (v == "flush0") DigSite.SharedFlush = false;
                        else if (v == "country1") { FPSBase.World.CountryGround.Spread = false; FPSBase.World.CountryNature.Spread = false; FPSBase.Core.MoveJobs.Spread = false; }
                        else if (v == "beach0") { BodyDirt.Squash = false; MiniExcavator.HouseResist = false; }
                        else if (v == "froad0") FPSBase.World.WorldGen.ForestRoadsOn = false;
                        else if (v == "stone0") FPSBase.World.RiverWater.RealStones = false;
                        else if (v == "sling0") FPSBase.Grains.GrainSim.OverflowNear = false;
                        else if (v == "lock1") MiniExcavator.ResistHold = false;
                        else if (v == "arm0") MiniExcavator.ArmSmooth = false;
                        else if (v == "curlcut0") MiniExcavator.CurlCuts = false;
                        else if (v == "gate0") DumpPickup.GateSwingsFree = false;
                        else if (v == "erode0") FPSBase.World.RiverWater.Erosion = false;
                        else if (v == "bury0") FPSBase.World.KnockTree.Burying = false;
                        else if (v == "root14") { FPSBase.World.KnockTree.RootPlate = 1.4f; FPSBase.World.KnockTree.RootPlateKg = 120f; }
                        else if (v == "water1") { FPSBase.World.RiverWater.DrawMin = 0.01f; FPSBase.World.RiverWater.DrawSink = 0f; }
                        else if (v == "fullold") { MiniExcavator.FullDrag = 0.85f; MiniExcavator.FullStall = 3f; }
                    }
                    if (vary.Length > 0) log.AppendLine($"INFO  ---- {part} with {vary}");
                    switch (part)
                    {
                        case "dig": yield return DigCycleTests(); break;
                        case "menudig": yield return MenuDigTests(); break;
                        case "exload": yield return ExcavatorLoadTests(); break;
                        case "grains": yield return GrainDigTests(false); break;
                        case "graintruck": yield return GrainDigTests(true); break;
                        case "grainhopper": yield return GrainHopperTests(); break;
                        case "grainpush": yield return GrainPushTests(); break;
                        case "grainbeds": yield return GrainBedTests(); break;
                        case "graindrive": yield return GrainDriveTests(); break;
                        case "cabscreen": yield return CabScreenTests(); break;
                        case "swingcurl": yield return SwingCurlTests(); break;
                        case "deepcurl": yield return DeepCurlTests(); break;
                        case "gate": yield return GateTests(); break;
                        case "treehit": yield return TreeHitTests(); break;
                        case "watertruck": yield return WaterTruckTests(); break;
                        case "linetruck": yield return LineTruckTests(); break;
                        case "pumppond": yield return PumpPondTests(); break;
                        case "culvert": yield return CulvertTests(); break;
                        case "erode": yield return ErodeTests(); break;
                        case "treebury": yield return TreeBuryTests(); break;
                        case "bedwindow": DumpPickup.BedPullsWindow = false; yield return BedWindowTests(); DumpPickup.BedPullsWindow = true; yield return BedWindowTests(); break;
                        case "bigfill":
                            {
                                // (Nov 28 2026, "the 150 ton bucket only ever fills like 1/4 way full") a long drag through the dirt with each big bucket: how full it comes up, and how much is left lying outside it
                                var dl = FindFirstObjectByType<VehicleDealer>(); var names = new System.Collections.Generic.List<string>();
                                foreach (var l in dl.listings) if (l.prefab != null && l.prefab.GetComponent<ExcavatorLinkage>() != null && (l.name.Contains("150 t") || l.name.Contains("70 t") || l.name.Contains("20 t"))) names.Add(l.name);
                                grainDigCut = 3f;
                                // (spots 6 to 8: a row of fresh ground away from where the grain dig tests dig, spot 0)
                                for (int k = 0; k < names.Count; k++) yield return GrainDigTests(false, names[k], k + 6);
                                grainDigCut = 1.1f;
                                break;
                            }
                        case "grainperf": grainPerf = true; yield return GrainDigTests(false, "Mining Shovel 150 t", 5); grainPerf = false; break;
                        case "dirtcompare":
                            yield return DirtCompareShots(false, false); yield return DirtCompareShots(true, false);
                            yield return DirtCompareShots(false, true); yield return DirtCompareShots(true, true);
                            break;
                        case "grainall":
                            {
                                var dl = FindFirstObjectByType<VehicleDealer>(); var names = new System.Collections.Generic.List<string>();
                                foreach (var l in dl.listings) if (l.prefab != null && l.prefab.GetComponent<ExcavatorLinkage>() != null) names.Add(l.name);
                                for (int k = 0; k < names.Count; k++) yield return GrainDigTests(false, names[k], k);
                                break;
                            }
                        case "menudigold": MiniExcavator.LipRides = false; yield return MenuDigTests(); MiniExcavator.LipRides = true; break;
                        case "loader": yield return LoaderDigTests(); break;
                        case "newfleet": yield return NewFleetTests(); break;
                        case "sway": yield return TrailerSwayTests(); break;
                        case "blockdirt": yield return BlockDirtTests(); break;
                        case "house": yield return HouseSiteTests(); break;
                        case "mixer": yield return MixerTests(); break;
                        case "bucket": yield return BucketTests(); break;
                        case "press": yield return PressProbe(); break;
                        case "spike": yield return SpikeTests(); break;
                        case "bigdig": yield return BigDigSpikeTests(); break;
                        case "rocks": yield return RockTests(); break;
                        case "swingdig": yield return SwingDigTests(); break;
                        case "thumb": yield return ThumbTests(); break;
                        case "swingdigold": MiniExcavator.SwingResist = false; yield return SwingDigTests(); MiniExcavator.SwingResist = true; break;
                        case "menulive": yield return MenuLiveSpikeTests(); break;
                        case "menuliveold": MiniExcavator.SwingResist = false; yield return MenuLiveSpikeTests(); MiniExcavator.SwingResist = true; break;
                        case "trees": yield return TreeTests(); break;
                        case "bigdigold": DirtGrains.SinkSpread = false; DirtGrains.OldBucketCap = true; MiniExcavator.PhysicalScoop = false; yield return BigDigSpikeTests(); DirtGrains.SinkSpread = true; DirtGrains.OldBucketCap = false; MiniExcavator.PhysicalScoop = true; break;
                        case "spikesink": DirtGrains.SinkSpread = false; yield return SpikeTests(); DirtGrains.SinkSpread = true; break;
                        case "dumpclods": yield return DumpClodTests(); break;
                        case "dumpold": DirtGrains.SinkSpread = false; MiniExcavator.PhysicalScoop = false; yield return DumpClodTests(); DirtGrains.SinkSpread = true; MiniExcavator.PhysicalScoop = true; break;
                        case "spikeold": MiniExcavator.ClodsAhead = false; yield return SpikeTests(); MiniExcavator.ClodsAhead = true; break;
                        case "multi": yield return MultiControlTests(); break;
                        case "fleet2": yield return Fleet2Tests(); break;
                        case "net": yield return NetSyncTests(); yield return NetMirrorTests(); break;
                        case "update3": yield return Update3Tests(); break;
                        case "berm": yield return BermTests(); break;
                        case "services": yield return ServiceTests(); break;
                        case "cabfp": yield return CabFirstPersonTests(); break;
                        case "transport": yield return TransportTests(); break;
                        case "save": yield return SaveTests(); break;
                        case "dozerblade": yield return DozerBladeTests(); break;
                        case "dozercut": yield return DozerCutTests(); break;
                        case "dozerperf": yield return DozerPerfTests(); break;
                        case "sidehill": yield return SideHillClodTests(); break;
                        case "bladehill": yield return BladeHillTests(); break;
                        case "blocks": yield return BlockTests(); break;
                        case "grade": yield return GradeTests(); break;
                        case "fine": yield return FineGroundTests(); break;
                        case "dirtphys": yield return DirtPhysicsTests(DigSite.Instance, FindFirstObjectByType<DumpPickup>()); break;
                        case "hill": yield return PickupHillTests(); break;
                        case "truckride": yield return TruckRideTests(); break;
                        case "cabview5": yield return CabView5Tests(); break;
                        case "exroad": yield return ExRoadTests(); break;
                        case "exroadx": yield return ExRoadExperiment(); break;
                        case "procgen": yield return ProcGenTests(); break;
                        case "loosehill": yield return LooseHillTests(); break;
                        case "heavy": yield return HeavyTests(); break;
                        case "skidcarry": yield return SkidCarryTests(); break;
                        case "equip": yield return EquipTrailerTests(); break;
                        case "update8": yield return Update8Tests(); break;
                        case "update9": yield return Update9Tests(); break;
                        case "town": yield return TownTests(); break;
                        case "shops": yield return ShopShots(); break;
                        case "seam": yield return SeamShots(); break;
                        case "country": yield return CountryTests(); break;
                        case "sharedflush": yield return SharedFlushTests(); break;
                        case "rivers": yield return RiverTests(); break;
                        case "usermap": yield return UserMapTests(); break;
                        case "countrydig": yield return CountryDigTests(); break;
                        case "land": yield return LandTests(); break;
                        case "waterfx": yield return WaterFxTests(); break;
                        case "perf": yield return PerfTests(); break;
                        case "exhaust": yield return ExhaustTests(); break;
                        case "grainfall": yield return GrainFallTests(); break;
                        case "riverdig": yield return RiverDigTests(); break;
                        case "softhold": yield return SoftHoldTests(); break;
                        case "dumppop": MiniExcavator.GentleDump = false; yield return DumpPopTests(); MiniExcavator.GentleDump = true; yield return DumpPopTests(); break;
                        case "hitch": yield return DumpHitchTests(); break;
                        case "lip": yield return BucketLipTests(); break;
                        case "graderride": yield return GraderRideTests(); break;
                        case "blockyard": yield return BlockYardTests(); break;
                        case "mixerpit": yield return MixerPitTests(); break;
                        case "blockbed": yield return BlockBedTests(); break;
                        case "cabtilt": yield return CabTiltTests(); break;
                        case "blocksave": yield return BlockSaveTests(); break;
                        case "dozerread": yield return DozerReadTests(); break;
                        case "chat": yield return ChatTests(); break;
                        case "vehshots": yield return VehicleShots(); break;
                        case "artic": yield return ArticulationTests(); break;
                        case "steer": yield return SteeringTests(); break;
                        case "bodyshove": yield return BodyShoveTests(); break;
                        case "cabreach": yield return CabReachTests(); break;
                        case "clods": yield return ClodLandingTests(); break;
                        case "blocksupport": yield return BlockSupportTests(); break;
                        case "tyreledge": yield return TyreLedgeTests(); break;
                        case "perfsave": yield return PerfSaveTests(); break;
                        case "settlewatch": yield return SettleWatchTests(); break;
                        case "grainstab": yield return GrainStabTests(); break;
                        case "grainstab50": stabMachine = "50 t"; yield return GrainStabTests(); stabMachine = "70 t"; break; // (Nov 29 2026, "digging with the 50 ton its still dropping to like 24 fps")
                        case "beached": yield return BeachedTests(); break;
                        case "bedrocks": yield return BedRockTests(); break;
                        case "countrynature": yield return CountryNatureTests(); break;
                        case "pull": yield return PullTests(); break;
                        case "handoff": yield return HandoffTests(); break;
                        case "soil": yield return SoilTests(); break;
                        case "washfuel": yield return WashFuelTests(); break;
                        case "fasttravel": yield return FastTravelTests(); break;
                        case "fasttravelold": FPSBase.World.CountryGround.Spread = false; FPSBase.World.CountryNature.Spread = false; FPSBase.Core.MoveJobs.Spread = false; yield return FastTravelTests(); FPSBase.World.CountryGround.Spread = true; FPSBase.World.CountryNature.Spread = true; break;
                        case "slosh": yield return SloshTests(DigSite.Instance, FindFirstObjectByType<DumpPickup>()); break;
                        case "materials": yield return MaterialsTests(DigSite.Instance, Economy.Instance, FindFirstObjectByType<WashPlant>(), FindFirstObjectByType<DumpPickup>()); break;
                        default: log.AppendLine($"INFO  unknown quick test '{part}'"); break;
                    }
                    MiniExcavator.GrainShellT = shellT; MiniExcavator.GrainCheekBands = bands; MiniExcavator.GrainTeethEach = each;
                    FPSBase.World.CountryGround.Spread = true; FPSBase.World.CountryNature.Spread = true; FPSBase.Core.MoveJobs.Spread = true;
                    MiniExcavator.ResistHold = true; MiniExcavator.ArmSmooth = true;
                    MiniExcavator.CurlCarries = true; MiniExcavator.PackOutOfCut = true; MiniExcavator.FullDrag = 0.35f; MiniExcavator.FullStall = 1f; DigSite.SharedFlush = true; BodyDirt.Squash = true; MiniExcavator.HouseResist = true; FPSBase.World.WorldGen.ForestRoadsOn = true; FPSBase.World.RiverWater.RealStones = true; FPSBase.Grains.GrainSim.OverflowNear = true; MiniExcavator.CurlCuts = true; DumpPickup.GateSwingsFree = true; FPSBase.World.RiverWater.Erosion = true; FPSBase.World.RiverWater.CulvertsOn = true; FPSBase.World.KnockTree.Burying = true; FPSBase.World.KnockTree.RootPlate = 0.85f; FPSBase.World.KnockTree.RootPlateKg = 50f; FPSBase.World.RiverWater.DrawMin = 0.025f; FPSBase.World.RiverWater.DrawSink = 0.01f; DumpPickup.BedSameGround = false; MiniExcavator.GrainFullStall = true; FPSBase.Grains.GrainPushers.MeshShaped = true;
                }
                Finish();
                yield break;
            }
            var ex = FindFirstObjectByType<MiniExcavator>();
            var truck = FindFirstObjectByType<DumpPickup>();
            var plant = FindFirstObjectByType<WashPlant>();
            var buyer = FindFirstObjectByType<GoldBuyer>();
            var eco = Economy.Instance;
            Check(ex && truck && plant && buyer && eco && DigSite.Instance, "scene has excavator, pickup, wash plant, buyer, economy, dig site");
            Vector3 ex0 = ex.transform.position, tr0 = truck.transform.position;
            foreach (var p in new[] { new Vector3(54f, 0f, 4f), new Vector3(54f, 0f, 14f), new Vector3(70f, 0f, -10f), new Vector3(60f, 0f, -35f), new Vector3(45f, 0f, -10f), new Vector3(95f, 0f, -10f) })
            {
                string s = $"INFO  ray at ({p.x},{p.z}): ";
                foreach (var h in Physics.RaycastAll(p + Vector3.up * 20f, Vector3.down, 40f))
                    s += $"{h.collider.name}@{h.point.y:0.00}  ";
                log.AppendLine(s);
            }
            foreach (var t in Terrain.activeTerrains)
                log.AppendLine($"INFO  terrain {t.name} pos {t.transform.position} size {t.terrainData.size} res {t.terrainData.heightmapResolution} h(center) {t.terrainData.GetHeight(t.terrainData.heightmapResolution / 2, t.terrainData.heightmapResolution / 2):0.00}");

            for (int i = 0; i < 150; i++) yield return new WaitForFixedUpdate();
            Check(Mathf.Abs(ex.transform.position.y - ex0.y) < 0.5f, $"excavator settled (y {ex0.y:0.00} -> {ex.transform.position.y:0.00})");
            Check(Mathf.Abs(truck.transform.position.y - tr0.y) < 0.8f && truck.transform.up.y > 0.9f, $"pickup settled upright (y {tr0.y:0.00} -> {truck.transform.position.y:0.00})");

            // dig: lots of bucketfuls down to the pay layer
            var site = DigSite.Instance;
            Vector3 hole = new Vector3(70f, 0f, -20f);
            // strip the overburden first (top ~1.2 m has almost no gold), dumping it aside
            var overburden = new MaterialLoad();
            for (int i = 0; i < 2000 && site.SurfaceY(hole) > -1.35f; i++)
                overburden.Add(DigSite.DigAnywhere(hole + Vector3.down * 1.4f, 0.9f, 0.05f));
            log.AppendLine($"INFO  stripped {overburden.volume:0.00} m³ overburden ({overburden.Grade:0.00} g/m³)");
            var dug = new MaterialLoad();
            for (int i = 0; i < 2000 && dug.volume < 1.4f; i++)
            {
                float depth = Mathf.Min(4f, 1.4f + i * 0.01f);
                dug.Add(DigSite.DigAnywhere(hole + Vector3.down * depth, 0.9f, 0.05f));
            }
            Check(dug.volume > 1.0f, $"dug {dug.volume:0.00} m³ from the claim");
            Check(dug.goldGrams > 0.5f, $"dug dirt contains {dug.goldGrams:0.00} g gold ({dug.Grade:0.0} g/m³)");
            Check(site.SurfaceY(hole) < -0.5f, $"ground lowered at dig spot (surface y {site.SurfaceY(hole):0.00})");

            // the bucket can be *inside* the bed volume when dumping: the receiver must still be found
            Vector3 inBed = truck.bedVolume.transform.TransformPoint(truck.bedVolume.center);
            Check(MaterialTransfer.FindReceiverBelow(inBed, null, out _) == (IMaterialReceiver)truck, "pour point inside the truck bed still finds the truck");

            // pour into the truck bed from above (tidy tank out: the whole box)
            bool hadTank = truck.TidyTankFitted;
            truck.SetTidyTank(false);
            Vector3 bedTop = truck.bedVolume.transform.TransformPoint(truck.bedVolume.center) + Vector3.up * 1.5f;
            MaterialTransfer.Pour(bedTop, dug, null);
            DirtGrains.FastForward();
            Check(truck.load.volume > 1.0f, $"truck bed received {truck.load.volume:0.00} m³");

            // pour truck load into hopper from above
            Vector3 hopTop = plant.hopperVolume.transform.TransformPoint(plant.hopperVolume.center) + Vector3.up * 1.5f;
            var load = truck.load.Take(truck.load.volume);
            MaterialTransfer.Pour(hopTop, load, null);
            DirtGrains.FastForward();
            Check(plant.hopper.volume > 1.0f, $"hopper received {plant.hopper.volume:0.00} m³");
            if (hadTank) truck.SetTidyTank(true);

            // a pour onto bare ground leaves loose dirt that keeps its gold
            Vector3 pp = new Vector3(60f, 3f, -25f);
            float lv0 = site.LooseVolume(pp, 4f, out float lg0);
            MaterialTransfer.Pour(pp, new MaterialLoad(0.3f, 1f), null);
            site.SettleNow();
            float lv1 = site.LooseVolume(pp, 4f, out float lg1);
            Check(lv1 - lv0 > 0.28f && lg1 - lg0 > 0.9f, $"pouring on the ground leaves {lv1 - lv0:0.00} m³ of loose dirt holding {lg1 - lg0:0.00} g gold");

            // a big dump slumps into a cone at the angle of repose and no dirt is lost
            Vector3 cone = new Vector3(66f, 0f, 0f);
            float g0 = site.SurfaceY(cone), tot0 = site.TotalLoose();
            site.Deposit(cone, new MaterialLoad(3f, 0f));
            site.SettleNow();
            float peakH = site.SurfaceY(cone) - g0;
            Check(Mathf.Abs(site.TotalLoose() - tot0 - 3f) < 0.01f, $"3 m³ dump: volume kept ({site.TotalLoose() - tot0:0.000} m³)");
            Check(peakH > 0.5f && peakH < 1.6f, $"3 m³ dump slumped into a heap {peakH:0.00} m tall");

            // wash for a while (speed up time)
            Time.timeScale = 10f;
            float t0 = Time.time;
            while (plant.hopper.volume > 0.01f && Time.time - t0 < 400f) yield return null;
            Time.timeScale = 1f;
            Check(plant.hopper.volume < 0.05f, $"hopper processed (left {plant.hopper.volume:0.00} m³)");
            // (by how much gold went in: dug dirt bulks up, so the same digging brings out less of the ground, and less gold)
            Check(plant.sluiceGold > 0.15f && plant.sluiceGold > dug.goldGrams * 0.18f, $"sluice caught {plant.sluiceGold:0.00} g gold of the {dug.goldGrams:0.00} g dug ({plant.sluiceGold / Mathf.Max(0.01f, dug.goldGrams) * 100f:0}%)");

            // clean up + sell
            float money0 = eco.Money;
            eco.AddGold(plant.sluiceGold); plant.sluiceGold = 0f;
            float g = eco.TakeAllGold(); eco.Earn(g * buyer.pricePerGram);
            Check(eco.Money > money0, $"sold {g:0.00} g for ${eco.Money - money0:N0}");

            // outpost + dealer: every machine for sale spawns and settles upright
            Check(SafeZone.At(new Vector3(470f, 0f, 10f)) != null, "the town's safe zone exists");
            Check(FindObjectsByType<FuelPump>(FindObjectsSortMode.None).Length >= 2, "outpost has fuel pumps");
            var dealer = FindFirstObjectByType<VehicleDealer>();
            Check(dealer != null && dealer.listings.Length >= 4, "equipment dealer has listings");
            yield return FleetTests(dealer, site);

            // ---- bulldozer: cut + push dirt, then raise the blade to leave a pile
            var dozer = FindFirstObjectByType<Bulldozer>();
            var loader = FindFirstObjectByType<FrontLoader>();
            Check(dozer != null && loader != null, "scene has a bulldozer and a wheel loader");
            Check(dozer.transform.up.y > 0.9f && loader.transform.up.y > 0.9f, "bulldozer and loader sit upright");
            Check(eco.Unlimited && eco.TrySpend(1e9f), "unlimited money test mode is on (a $1B purchase goes through)");

            var drb = dozer.GetComponent<Rigidbody>(); drb.isKinematic = true;
            Quaternion south = Quaternion.Euler(0f, 180f, 0f);
            Vector3 dpos = new Vector3(82f, 0f, 4f); dpos.y = site.SurfaceY(dpos);
            dozer.transform.SetPositionAndRotation(dpos, south);
            Vector3 fwd = dozer.transform.forward, right = dozer.transform.right;
            dozer.SetBlade(-0.15f);
            const float step = 0.02f;
            for (int i = 0; i < 300; i++) // 6 m at 1 m/s
            {
                Vector3 np = dozer.transform.position + fwd * step;
                np.y = site.SurfaceY(np);
                dozer.transform.position = np;
                dozer.Work(1f, step);
                site.Relax(4000);
            }
            site.SettleNow();
            Vector3 front = dozer.bladeEdge.position + fwd * 1.0f;
            float heap = site.LooseVolume(front, 2.6f, out float heapGold);
            Check(heap > 1.0f, $"dozer cut and pushed a {heap:0.00} m³ heap ({heapGold:0.0} g gold) over 6 m");
            Check(site.SurfaceY(dpos + fwd * 3f) < dpos.y - 0.08f, $"the blade cut the ground down ({site.SurfaceY(dpos + fwd * 3f) - dpos.y:0.00} m)");
            float berm = site.LooseVolume(dpos + fwd * 3f + right * 1.7f, 0.7f, out _) + site.LooseVolume(dpos + fwd * 3f - right * 1.7f, 0.7f, out _);
            log.AppendLine($"INFO  berms beside the cut: {berm:0.00} m³");
            for (int i = 0; i < 150; i++) // back off 3 m
            {
                dozer.transform.position -= fwd * step;
                dozer.Work(-1f, step);
            }
            site.SettleNow();
            float heapAfter = site.LooseVolume(front, 2.6f, out _);
            float pileTop = site.SurfaceY(front) - dpos.y;
            Check(heapAfter > heap * 0.98f && pileTop > 0.3f, $"backing off leaves it as a pile ({heapAfter:0.00} m³, {pileTop:0.00} m high)");

            // ---- wheel loader: drive the bucket into the dozer's pile, then dump it into the truck
            var lrb = loader.GetComponent<Rigidbody>(); lrb.isKinematic = true;
            loader.SetPose(-36f, 0f);
            loader.transform.rotation = south;
            float reach = Vector3.Dot(loader.bucketTip.position - loader.transform.position, loader.transform.forward);
            Vector3 lpos = front - fwd * (reach + 2.2f);
            lpos.y = site.SurfaceY(lpos);
            loader.transform.position = lpos;
            for (int i = 0; i < 300 && loader.bucketLoad.volume < loader.bucketCapacity * 0.95f; i++)
            {
                loader.transform.position += fwd * step;
                loader.Work(1f, 0f, step);
                site.Relax(4000);
            }
            float scooped = loader.bucketLoad.volume;
            Check(scooped > 0.5f, $"loader scooped {scooped:0.00} m³ ({loader.bucketLoad.goldGrams:0.0} g gold) from the pile");
            // (a bucket that's just been cutting keeps its load for a moment: let the clock move on)
            yield return new WaitForSeconds(0.45f);
            loader.SetPose(45f, 55f);
            truck.load = default;
            Vector3 bedC = truck.bedVolume.transform.TransformPoint(truck.bedVolume.center);
            Vector3 tipNow = loader.bucketTip.position + loader.transform.forward * 0.15f - loader.transform.position;
            loader.transform.position = bedC + Vector3.up * 1.2f - tipNow;
            Physics.SyncTransforms();
            for (int i = 0; i < 300 && !loader.bucketLoad.IsEmpty; i++) loader.Work(0f, 1f, step);
            DirtGrains.FastForward();
            Check(truck.load.volume > scooped * 0.9f, $"loader dumped into the truck bed ({truck.load.volume:0.00} m³)");

            // trampling: driving over grass leaves dirt ruts (visual only)
            site.Trample(new Vector3(70f, 0f, 5f), 0.5f);

            // stage the screenshot: dozer back at its heap, loader beside it with a full bucket
            site.SettleNow();
            float bladeReach = Vector3.Dot(dozer.bladeEdge.position - dozer.transform.position, fwd);
            Vector3 dz = front - fwd * (bladeReach + 1.4f); dz.y = site.SurfaceY(dz);
            dozer.transform.SetPositionAndRotation(dz, south);
            dozer.SetBlade(0f);
            Vector3 lz = front + right * 4.5f - fwd * 2f; lz.y = site.SurfaceY(lz);
            loader.transform.SetPositionAndRotation(lz, Quaternion.Euler(0f, 200f, 0f));
            loader.SetPose(15f, -25f);
            loader.bucketLoad = new MaterialLoad(loader.bucketCapacity, 0f);
            Physics.SyncTransforms();
            yield return ShotAt(front - right * 7f + fwd * 6f + Vector3.up * 4f, front + Vector3.up * 0.3f, "Screenshots/dozer_loader.png");
            yield return ShotAt(new Vector3(40f, 22f, -48f), new Vector3(78f, 0f, 2f), "Screenshots/world.png");
            // looking straight down used to cull the grass on the dirt field
            yield return ShotAt(new Vector3(58f, 2.5f, 8f), new Vector3(58f, 0f, 8.3f), "Screenshots/grass_down.png");

            Check(Controls.Get(GameAction.Interact) == UnityEngine.InputSystem.Key.F, $"default interact / enter vehicle key is F ({Controls.N(GameAction.Interact)})");
            Check(Controls.Get(GameAction.BladeDown) == UnityEngine.InputSystem.Key.Q && Controls.Get(GameAction.BladeUp) == UnityEngine.InputSystem.Key.E,
                $"dozer blade down = Q, up = E ({Controls.N(GameAction.BladeDown)}/{Controls.N(GameAction.BladeUp)})");
            foreach (var bind in Controls.Defaults)
            {
                string clash = Controls.Conflicts(bind.action);
                if (clash != null) Check(false, $"default key clash: {bind.category} / {bind.label} {clash}");
            }

            yield return Shot(new Vector3(63f, 0.3f, -13f), 150f, 30f, "Screenshots/dug_hole.png");
            ex.bucketLoad = new MaterialLoad(ex.bucketCapacity, 0f);
            truck.Receive(new MaterialLoad(truck.capacity * 0.6f, 0f));
            Vector3 b = ex.bucketTip.position;
            for (int i = 0; i < 5; i++) yield return null;
            var exClumps = ex.GetComponent<ClumpContainer>();
            Check(exClumps != null && exClumps.Count > 30, $"a full bucket holds live clumps ({(exClumps != null ? exClumps.Count : 0)} clods of {(exClumps != null ? exClumps.ClumpRadius * 100f : 0f):0} cm)");
            yield return ShotAt(b + ex.transform.right * 1.6f + Vector3.up * 1.1f + ex.transform.forward * 0.6f, b, "Screenshots/bucket.png");
            Vector3 bc = truck.bedVolume.transform.TransformPoint(truck.bedVolume.center);
            var bedClumps = truck.GetComponent<ClumpContainer>();
            Check(bedClumps != null && bedClumps.Count > 30, $"the truck bed load is live clumps ({(bedClumps != null ? bedClumps.Count : 0)} clods)");
            yield return ShotAt(bc + truck.transform.right * 3.2f + Vector3.up * 2.6f - truck.transform.forward * 2f, bc, "Screenshots/truck_bed.png");
            Check(site.ClumpDecorations > 40, $"loose dirt heaps show some clods ({site.ClumpDecorations})");
            ex.bucketLoad = default;
            for (int i = 0; i < 3; i++) yield return null;
            Check(exClumps != null && exClumps.Count == 0, "emptying the bucket removes its clumps");
            yield return Shot(new Vector3(60f, 0.3f, 58f), 0f, 6f, "Screenshots/outpost.png");

            yield return MaterialsTests(site, eco, plant, truck);
            yield return DirtPhysicsTests(site, truck);
            yield return SloshTests(site, truck);
            yield return PlayerTests(site, truck);

            yield return DigCycleTests();
            yield return MenuDigTests();
            yield return DozerPerfTests();
            yield return SideHillClodTests();
            yield return LoaderDigTests();
            yield return TrailerSwayTests();
            yield return BlockDirtTests();
            yield return HouseSiteTests();
            yield return MixerTests();
            yield return BucketTests();
            yield return MultiControlTests();
            yield return SaveTests();
            yield return DozerBladeTests();
            yield return FineGroundTests();
            yield return PickupHillTests();
            yield return HeavyTests();
            yield return SkidCarryTests();
            yield return EquipTrailerTests();
            yield return LooseHillTests();
            yield return SpikeTests();
            yield return DumpClodTests();
            yield return RockTests();
            yield return TreeTests();
            Finish();
        }

        /// <summary>Save a world, change everything, load it back: the ground, machines, bought gear and money return.</summary>
        IEnumerator SaveTests()
        {
            var site = DigSite.Instance;
            var eco = Economy.Instance;
            var dealer = FindFirstObjectByType<VehicleDealer>();
            var deliver = typeof(VehicleDealer).GetMethod("Deliver", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            VehicleDealer.Listing L(string n) { foreach (var l in dealer.listings) if (l.name.StartsWith(n)) return l; return null; }
            T Nearest<T>(Vector3 at, System.Collections.Generic.HashSet<BoughtFrom> skip) where T : Component
            {
                T best = null; float bd = float.MaxValue;
                foreach (var b in FindObjectsByType<BoughtFrom>(FindObjectsSortMode.None))
                    if ((skip == null || !skip.Contains(b)) && b.GetComponent<T>() is T c && Vector3.Distance(c.transform.position, at) < bd) { bd = Vector3.Distance(c.transform.position, at); best = c; }
                return best;
            }
            var had = new System.Collections.Generic.HashSet<BoughtFrom>(FindObjectsByType<BoughtFrom>(FindObjectsSortMode.None));
            // dig a hole
            Vector3 p = new Vector3(70f, 0f, -12f);
            Check(site.Contains(p), "save test spot is on the dig site");
            p.y = site.SurfaceY(p);
            site.Dig(p + Vector3.down * 0.6f, 1.2f, 3f);
            site.Flush(9999);
            float h1 = site.SurfaceY(p);
            // buy a pickup and a bowser, set them up
            deliver.Invoke(dealer, new object[] { L("GMT400") });
            deliver.Invoke(dealer, new object[] { L("Field Fuel Bowser") });
            for (int i = 0; i < 20; i++) yield return new WaitForFixedUpdate();
            var pk = Nearest<DumpPickup>(dealer.transform.position, had);
            var bw = Nearest<Trailer>(dealer.transform.position, had);
            Check(pk != null && bw != null, "bought a pickup and a bowser for the save test");
            if (pk == null || bw == null) yield break;
            pk.fuel = 13f;
            pk.SetTidyTank(false);
            bw.Tank.liters = 777f;
            MiniExcavator ex = null;
            foreach (var m in FindObjectsByType<MiniExcavator>(FindObjectsSortMode.None)) if (m.GetComponent<BoughtFrom>() == null) ex = m;
            ex.fuel = 7f;
            for (int i = 0; i < 50; i++) yield return new WaitForFixedUpdate();
            pk.Receive(new MaterialLoad(0.3f, 0f)); // after it has settled on the lot (landing shakes some out)
            for (int i = 0; i < 5; i++) yield return null;
            Vector3 exAt = ex.transform.position, pkAt = pk.transform.position, bwAt = bw.transform.position;
            float money = eco.Money, bedAt = pk.load.volume;
            int boughtBefore = FindObjectsByType<BoughtFrom>(FindObjectsSortMode.None).Length;

            var plantS = FindFirstObjectByType<WashPlant>();
            plantS.throughput.level = 2; plantS.recovery.level = 1; plantS.scrubber.level = 3; plantS.hopperSize.level = 1;
            string err = SaveGame.Save("smoke test world", SaveGame.Mode.SinglePlayer);
            Check(err == null, $"saved the world ({err ?? "ok"})");
            var listed = SaveGame.List(SaveGame.Mode.SinglePlayer).Find(s => s.name == "smoke test world");
            Check(listed != null && SaveGame.List(SaveGame.Mode.Multiplayer).Find(s => s.name == "smoke test world") == null, "the save is listed under single player (not multiplayer)");
            if (listed == null) yield break;
            {
                // closing a hosted world (Alt+F4) can end the session before it saves: it still saves as multiplayer
                string wasName = SaveGame.CurrentName; var wasMode = SaveGame.CurrentMode;
                SaveGame.CurrentName = "smoke hosted world"; SaveGame.CurrentMode = SaveGame.Mode.Multiplayer;
                var m = SaveGame.ModeFor("smoke hosted world", false);
                string e2 = SaveGame.Save("smoke hosted world", m);
                var mp = SaveGame.List(SaveGame.Mode.Multiplayer).Find(s => s.name == "smoke hosted world");
                string e3 = SaveGame.Save("smoke hosted world", SaveGame.ModeFor("smoke hosted world", false)); // saved again over itself
                var mp2 = SaveGame.List(SaveGame.Mode.Multiplayer).Find(s => s.name == "smoke hosted world");
                bool bak = mp2 != null && File.Exists(mp2.path + ".bak");
                Check(m == SaveGame.Mode.Multiplayer && e2 == null && e3 == null && mp != null && mp2 != null && bak,
                    $"a hosted world saved after its session has closed (closing the game) stays in the Multiplayer list, and saving over it keeps the last one as a backup (mode {m}, listed {mp2 != null}, backup {bak})");
                if (mp2 != null) SaveGame.Delete(mp2);
                Check(mp2 == null || (!File.Exists(mp2.path) && !File.Exists(mp2.path + ".bak")), "deleting a world deletes its backup too");
                SaveGame.CurrentName = wasName; SaveGame.CurrentMode = wasMode;
            }
            log.AppendLine($"INFO  save file {new FileInfo(listed.path).Length / 1024f:0.0} KB");

            // change everything
            site.Dig(p + Vector3.down * 1.4f, 1.2f, 3f);
            site.Flush(9999);
            float h2 = site.SurfaceY(p);
            eco.Earn(5000f);
            ex.fuel = 40f;
            plantS.throughput.level = 0; plantS.recovery.level = 0; plantS.scrubber.level = 0; plantS.hopperSize.level = 0;
            ex.transform.position += Vector3.right * 6f;
            var exRb = ex.GetComponent<Rigidbody>(); if (exRb != null) exRb.position = ex.transform.position;
            Destroy(pk.gameObject); Destroy(bw.gameObject);
            for (int i = 0; i < 5; i++) yield return null;

            string loadErr = "never finished";
            yield return SaveGame.Load(listed.path, e => loadErr = e);
            Check(loadErr == null, $"loaded the world back ({loadErr ?? "ok"})");
            for (int i = 0; i < 10; i++) yield return new WaitForFixedUpdate();
            site.Flush(9999);
            float h3 = site.SurfaceY(p);
            Check(h2 < h1 - 0.2f && Mathf.Abs(h3 - h1) < 0.05f, $"the dug ground comes back as saved (saved {h1:0.00}, dug deeper {h2:0.00}, loaded {h3:0.00})");
            Check(Mathf.Abs(eco.Money - money) < 1f, $"money comes back (${eco.Money:N0}, saved ${money:N0})");
            Check(plantS.throughput.level == 2 && plantS.recovery.level == 1 && plantS.scrubber.level == 3 && plantS.hopperSize.level == 1,
                $"the wash plant's upgrades come back (throughput {plantS.throughput.level}, recovery {plantS.recovery.level}, scrubber {plantS.scrubber.level}, hopper {plantS.hopperSize.level}; saved 2 / 1 / 3 / 1)");
            Check(Vector3.Distance(ex.transform.position, exAt) < 0.6f && Mathf.Abs(ex.fuel - 7f) < 0.5f, $"the claim's excavator is back where it was with its fuel ({Vector3.Distance(ex.transform.position, exAt):0.00} m off, {ex.fuel:0.0} L)");
            int boughtAfter = FindObjectsByType<BoughtFrom>(FindObjectsSortMode.None).Length;
            Check(boughtAfter == boughtBefore, $"every bought machine comes back once ({boughtAfter}, saved {boughtBefore})");
            var pk2 = Nearest<DumpPickup>(pkAt, null);
            var bw2 = Nearest<Trailer>(bwAt, null);
            Check(pk2 != null && Vector3.Distance(pk2.transform.position, pkAt) < 0.8f && Mathf.Abs(pk2.fuel - 13f) < 0.5f && !pk2.TidyTankFitted && bedAt > 0.01f && Mathf.Abs(pk2.load.volume - bedAt) < 0.03f,
                  $"the bought pickup comes back: place, fuel, tidy tank off, dirt in the box ({(pk2 != null ? $"{Vector3.Distance(pk2.transform.position, pkAt):0.00} m off, {pk2.fuel:0.0} L, tank {pk2.TidyTankFitted}, {pk2.load.volume:0.00} m³ of {bedAt:0.00}" : "missing")})");
            Check(bw2 != null && Vector3.Distance(bw2.transform.position, bwAt) < 0.8f && bw2.Tank != null && Mathf.Abs(bw2.Tank.liters - 777f) < 1f,
                  $"the bowser comes back with its fuel ({(bw2 != null && bw2.Tank != null ? $"{Vector3.Distance(bw2.transform.position, bwAt):0.00} m off, {bw2.Tank.liters:0} L" : "missing")})");
            SaveGame.Delete(listed);
            Check(!File.Exists(listed.path), "deleting a save removes the file");
        }

        /// <summary>The finer ground: ditches with straight walls, and a save from the old 0.5 m squares loads onto it.</summary>
        IEnumerator FineGroundTests()
        {
            var site = DigSite.Instance;
            Check(site.Cell < 0.14f && site.Detail >= 4, $"the ground is in {site.Cell * 100f:0} cm squares ({site.Detail} to each of the map's)");
            // a ditch in topsoil, dug with a bucket: 1 m deep, its sides straight down, and they stay up
            Vector3 d0 = new Vector3(40f, 0f, -110f);
            for (int pass = 0; pass < 8; pass++)
                for (float s = 0f; s <= 5f; s += 0.15f)
                {
                    Vector3 tip = d0 + new Vector3(0f, 0f, s);
                    tip.y = site.OriginalY(tip) - 1f;
                    site.Dig(tip, 0.3f, 0.08f);
                }
            Vector3 mid = d0 + new Vector3(0f, 0f, 2.5f);
            for (int i = 0; i < 120; i++) yield return null;
            site.SettleNow();
            float inDitch = site.CutDepth(mid), wall = site.CutDepth(mid + Vector3.right * 0.6f);
            Check(inDitch > 0.9f && wall < 0.05f, $"a bucket digs a ditch with straight walls: {inDitch:0.00} m deep in the middle, {wall:0.00} m just 0.6 m to the side, still standing after settling");
            yield return ShotAt(mid + new Vector3(2.2f, 1.6f, -2.2f), mid + Vector3.down * 0.6f, "Screenshots/fine_ditch.png");
            // what you drive on follows the digging: the physics ground in the ditch is down at the dug bottom
            {
                var tc = site.GetComponent<TerrainCollider>();
                bool hit = tc.Raycast(new Ray(mid + Vector3.up * 20f, Vector3.down), out var rh, 60f);
                float gap = hit ? rh.point.y - site.SurfaceY(mid) : 99f;
                Check(hit && Mathf.Abs(gap) < 0.05f, $"the ground you drive on is dug out too ({gap:+0.00;-0.00} m from the drawn bottom of the ditch)");
            }

            // a cell from a save on the old squares: it lands on the same spot, as deep, with its loose dirt kept
            int coarseRes = (site.Res - 1) / site.Detail + 1;
            Vector3 p = new Vector3(30f, 0f, -120f);
            float c0 = site.Cell * site.Detail;
            int ox = Mathf.RoundToInt((p.x - site.transform.position.x) / c0), oz = Mathf.RoundToInt((p.z - site.transform.position.z) / c0);
            p = site.transform.position + new Vector3(ox * c0, 0f, oz * c0);
            float looseBefore = site.TotalLoose();
            var ms = new System.IO.MemoryStream();
            var w = new System.IO.BinaryWriter(ms);
            w.Write(oz * coarseRes + ox);
            w.Write(site.OriginalY(p) - 0.5f); w.Write(0.2f); w.Write(0f); w.Write(0f); w.Write(0f); w.Write(0f); w.Write((byte)1);
            w.Flush(); ms.Position = 0;
            site.ReadCells(new System.IO.BinaryReader(ms), 1, coarseRes);
            float added = site.TotalLoose() - looseBefore, want = 0.2f * c0 * c0;
            float there = site.CutDepth(p) + 0.2f, half = site.CutDepth(p + Vector3.right * c0 * 0.5f) + 0.1f;
            Check(Mathf.Abs(there - 0.5f) < 0.03f && Mathf.Abs(half - 0.25f) < 0.05f && Mathf.Abs(added - want) < want * 0.15f,
                $"an old save's dug square loads onto the finer ground ({there:0.00} m deep where it was, {half:0.00} m halfway to the next, {added:0.000} of {want:0.000} m³ loose dirt)");
            yield return null;
        }

        /// <summary>Dozer blades tilt (one end down) and swivel (angle): an angled blade rolls its dirt off to that side.</summary>
        /// <summary>A grader with its blade on the ground drives over a rough strip (bumps and holes): it leaves it smooth.</summary>
        IEnumerator GradeTests()
        {
            var site = DigSite.Instance;
            var dealer = FindFirstObjectByType<VehicleDealer>();
            var pf = Prefab0(dealer, "Grader");
            if (pf == null) foreach (var l in dealer.listings) if (l.prefab != null && l.prefab.GetComponent<MotorGrader>() != null) pf = l.prefab;
            if (pf == null) { Check(false, "a grader for sale"); yield break; }
            Vector3 st = new Vector3(20f, 0f, -95f); st.y = site.SurfaceY(st);
            // rough up a strip 3 m wide and 24 m long ahead of it: lumps of dumped dirt and dug holes
            Random.InitState(7);
            for (int i = 0; i < 70; i++)
            {
                Vector3 p = st + new Vector3(Random.Range(-1.6f, 1.6f), 0f, Random.Range(6f, 30f));
                if (i % 2 == 0) site.Deposit(new Vector3(p.x, site.SurfaceY(p), p.z), MaterialLoad.Mix(Random.Range(0.03f, 0.09f), 0f, 0f, 0f, 0f), 0.35f);
                else { p.y = site.SurfaceY(p) - 0.12f; site.Dig(p, 0.3f, 0.05f); }
            }
            site.SettleNow();
            float Rough(out float mean)
            {
                // how far the strip's surface is from a straight, even road (RMS of each point vs a 3 m running average)
                float sum = 0f, sumM = 0f; int n = 0;
                for (float z = 10f; z <= 26f; z += site.Cell)
                    for (float x = -0.8f; x <= 0.8f; x += site.Cell)
                    {
                        Vector3 p = st + new Vector3(x, 0f, z);
                        float avg = 0f; int m = 0;
                        for (float a = -1.5f; a <= 1.5f; a += 0.25f) for (float b = -0.75f; b <= 0.75f; b += 0.25f) { avg += site.SurfaceY(p + new Vector3(b, 0f, a)); m++; }
                        avg /= m;
                        float d = site.SurfaceY(p) - avg; sum += d * d; sumM += site.SurfaceY(p); n++;
                    }
                mean = sumM / Mathf.Max(1, n);
                return Mathf.Sqrt(sum / Mathf.Max(1, n));
            }
            float before = Rough(out _);
            var gr = Instantiate(pf, st + Vector3.up * 0.5f, Quaternion.identity).GetComponent<MotorGrader>();
            for (int i = 0; i < 100; i++) yield return new WaitForFixedUpdate();
            gr.fuel = gr.fuelCapacity;
            // blade straight across (no angle), lowered until it just touches
            gr.SetBlade(4f, 0f, 0f, 0f, 5f);
            for (int i = 0; i < 400 && gr.EdgeHeight > -0.04f; i++) { gr.Operate(0f, -1f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0.02f); yield return new WaitForFixedUpdate(); }
            float startEdge = gr.EdgeHeight;
            gr.TestDrive(0.5f);
            var path = new System.Text.StringBuilder();
            float nextLog = 0f;
            for (float t = 0f; t < 40f && Vector3.Dot(gr.transform.position - st, Vector3.forward) < 34f; t += Time.deltaTime)
            {
                gr.Operate(0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, Time.deltaTime);
                if (t >= nextLog)
                {
                    nextLog += 1f;
                    Vector3 ea = gr.bladeEndL.position, eb = gr.bladeEndR.position, em = (ea + eb) * 0.5f;
                    path.Append($" [{em.z - st.z:0.0} m: edge {em.y - st.y:+0.00;-0.00} (ends {ea.y - eb.y:+0.00;-0.00}), pitch {Vector3.SignedAngle(Vector3.up, gr.transform.up, gr.transform.right):0.0}, cut {gr.CutRate:0.00}]");
                }
                yield return null;
            }
            log.AppendLine("INFO  grader blade path:" + path);
            gr.TestDrive(0f);
            for (int i = 0; i < 60; i++) yield return null;
            DirtGrains.FastForward(); site.SettleNow();
            float after = Rough(out _);
            var prof = new System.Text.StringBuilder();
            for (float z = 8f; z <= 28f; z += 1f)
            {
                Vector3 p = st + new Vector3(0f, 0f, z);
                prof.Append($" {z:0}:{site.SurfaceY(p) - st.y:+0.00;-0.00}/{site.SurfaceY(p + Vector3.right * 0.6f) - st.y:+0.00;-0.00}/{site.SurfaceY(p - Vector3.right * 0.6f) - st.y:+0.00;-0.00}");
            }
            log.AppendLine("INFO  graded strip, height at the middle / 0.6 m right / left every metre:" + prof);
            log.AppendLine($"INFO  grader over a rough strip: edge started {startEdge:+0.00;-0.00} m, drove to {Vector3.Dot(gr.transform.position - st, Vector3.forward):0.0} m, bumpiness {before * 100f:0.0} cm before, {after * 100f:0.0} cm after");
            Check(after < before * 0.4f && after < 0.02f, $"the grader leaves a smooth road ({before * 100f:0.0} cm bumps before, {after * 100f:0.0} cm after)");
            yield return ShotAt(st + new Vector3(3f, 2.5f, 4f), st + new Vector3(0f, 0f, 18f), "Screenshots/graded_road.png");
            Destroy(gr.gameObject);
        }

        /// <summary>Each dozer drives into fresh topsoil with its blade right down: it gets a real cut, as deep as the blade's set.</summary>
        /// <summary>
        /// What dozer pushing costs a frame: each dozer cuts in and pushes a growing berm for 10 s on fresh ground,
        /// timed part by part (clods, ground redraw, slumping, the blade), with how much dirt it moved.
        /// </summary>
        /// <summary>Clods that come off a blade onto a steep side hill (38°) dig in where they land: they don't skate
        /// metres down it.</summary>
        /// <summary>(Nov 28 2026) "With the excavator's blade down it slowly rotates to the left on a hill": parked across a slope with its
        /// blade pressed down, it stays pointing the way it was.</summary>
        IEnumerator BladeHillTests()
        {
            var site = DigSite.Instance;
            var dealer = FindFirstObjectByType<VehicleDealer>();
            const float slope = 14f;
            float tan = Mathf.Tan(slope * Mathf.Deg2Rad);
            Vector3 c = new Vector3(110f, 0f, -85f); c.y = site.SurfaceY(c);
            if (!site.Contains(c)) { log.AppendLine("INFO  blade hill: the spot isn't in the dig field"); yield break; }
            float top = c.y;
            bool collapse = site.wallCollapse; site.wallCollapse = false;
            // the ground falls away to +x at 14 degrees across 16 m
            site.TestCut(c, 8f, 8f, (wx, wz) => top - tan * Mathf.Clamp(wx - (c.x - 8f), 0f, 16f));
            for (int i = 0; i < 5; i++) yield return null;
            var pf = Prefab0(dealer, "Compact Excavator 5 t");
            if (pf == null) { Check(false, "the 5 t compact excavator is at the dealer"); site.wallCollapse = collapse; yield break; }
            foreach (bool down in new[] { false, true })
            {
                Vector3 at = c; at.y = site.SurfaceY(at) + 1.2f;
                var e = Instantiate(pf, at, Quaternion.identity).GetComponent<MiniExcavator>();
                e.fuel = e.fuelCapacity;
                for (int i = 0; i < 150; i++) yield return new WaitForFixedUpdate();
                if (down) for (float t = 0f; t < 2.5f; t += Time.deltaTime) { e.TestControl(new MiniExcavator.Inputs { blade = -1f }); yield return null; }
                e.TestControl(new MiniExcavator.Inputs());
                for (int i = 0; i < 30; i++) yield return new WaitForFixedUpdate();
                float yaw0 = e.transform.eulerAngles.y; Vector3 p0 = e.transform.position;
                var erb = e.GetComponent<Rigidbody>();
                for (float t = 0f; t < 15f; t += Time.deltaTime)
                {
                    e.TestControl(new MiniExcavator.Inputs());
                    if (down && Mathf.FloorToInt(t / 1.5f) != Mathf.FloorToInt((t - Time.deltaTime) / 1.5f))
                        log.AppendLine($"INFO    {t:0.0} s: yaw {Mathf.DeltaAngle(yaw0, e.transform.eulerAngles.y):0.0}, spin {erb.angularVelocity:0.000}, swing {e.SwingAngle:0.0}, blade push {e.Overload:0.00}, tilt {Vector3.Angle(e.transform.up, Vector3.up):0.0}, last inputs turn {e.LastInputs.turn:0.00} tracks {e.LastInputs.tracks:0.00} swing {e.LastInputs.swing:0.00}");
                    yield return null;
                }
                float turn = Mathf.DeltaAngle(yaw0, e.transform.eulerAngles.y), slid = Vector3.Distance(p0, e.transform.position);
                log.AppendLine($"INFO  blade {(down ? "down" : "up")} across a {slope:0} deg slope: turned {turn:0.0} deg and moved {slid:0.00} m in 15 s (blade push {e.Overload:0.00} of its weight)");
                Check(Mathf.Abs(turn) < 1.5f && slid < 0.3f, $"5 t excavator, blade {(down ? "pressed down" : "up")}, parked across a {slope:0} deg slope: it stays put ({turn:0.0} deg, {slid:0.00} m in 15 s)");
                Destroy(e.gameObject);
                yield return null;
            }
            site.wallCollapse = collapse;
        }

        IEnumerator SideHillClodTests()
        {
            var site = DigSite.Instance;
            const float slope = 38f, len = 9f;
            float tan = Mathf.Tan(slope * Mathf.Deg2Rad);
            // a side hill cut into the dig field: the ground falls away to +x at 38 degrees for 9 m, then a flat floor
            Vector3 c = new Vector3(110f, 0f, -85f); c.y = site.SurfaceY(c); // (well clear of where the other tests drive)
            if (!site.Contains(c)) { log.AppendLine("INFO  side hill: the spot isn't in the dig field"); yield break; }
            float xTop = c.x - 7f, top = c.y;
            bool collapse = site.wallCollapse; site.wallCollapse = false;
            site.TestCut(c, 7f, 7f, (wx, wz) => top - tan * Mathf.Clamp(wx - xTop, 0f, len));
            DirtGrains.ClearAll();
            for (int i = 0; i < 5; i++) yield return null;
            // clods come off the end of a blade a third of the way down
            float dropX = xTop + 3f;
            for (int i = 0; i < 30; i++)
            {
                Vector3 at = new Vector3(dropX + Random.Range(-0.4f, 0.4f), 0f, c.z + Random.Range(-2.5f, 2.5f));
                at.y = site.SurfaceY(at) + 0.25f;
                DirtGrains.Cut(at, 0.25f, at.y, at.y + 0.35f, MaterialLoad.Mix(0.03f, 0f, 0.3f, 0.3f, 0.2f), null);
            }
            var pos = new System.Collections.Generic.List<Vector3>();
            float far = 0f, worst = 0f; // (how far down the furthest tenth of them got, and the very furthest one)
            var down = new System.Collections.Generic.List<float>();
            for (float t = 0f; t < 4f; t += Time.deltaTime)
            {
                yield return null;
                DirtGrains.Positions(pos);
                down.Clear();
                foreach (var p in pos) if (Mathf.Abs(p.z - c.z) < 4f) down.Add((p.x - (dropX + 0.4f)) / Mathf.Cos(slope * Mathf.Deg2Rad));
                if (down.Count == 0) continue;
                down.Sort();
                far = Mathf.Max(far, down[(int)(down.Count * 0.9f)]);
                worst = Mathf.Max(worst, down[down.Count - 1]);
            }
            log.AppendLine($"INFO  side hill: ground at the drop {site.SurfaceY(new Vector3(dropX, 0f, c.z)) - top:0.00} m, 3 m on {site.SurfaceY(new Vector3(dropX + 3f, 0f, c.z)) - top:0.00} m");
            Check(far < 1.6f, $"clods of dirt coming off a blade onto a {slope:0}° side hill stay about where they land, they don't slide down it (the furthest tenth {far:0.0} m, the very furthest {worst:0.0} m)");
            DirtGrains.ClearAll();
            site.wallCollapse = collapse;
        }

        IEnumerator DozerPerfTests()
        {
            var site = DigSite.Instance;
            var dealer = FindFirstObjectByType<VehicleDealer>();
            int k = 0;
            foreach (var l in dealer.listings)
            {
                if (l.prefab == null || l.prefab.GetComponent<Bulldozer>() == null) continue;
                var d = Instantiate(l.prefab, new Vector3(0f, -50f, 0f), Quaternion.identity).GetComponent<Bulldozer>();
                var drb = d.GetComponent<Rigidbody>();
                drb.isKinematic = true;
                Vector3 st = new Vector3(30f + k * 25f, 0f, -175f); st.y = site.SurfaceY(st); k++;
                d.transform.SetPositionAndRotation(st + Vector3.up * 0.3f, Quaternion.identity);
                d.SetBlade(0.3f);
                Physics.SyncTransforms();
                yield return null;
                drb.isKinematic = false;
                for (int i = 0; i < 80; i++) yield return new WaitForFixedUpdate();
                d.fuel = d.fuelCapacity;
                d.TestDrive(1f);
                for (float t = 0f; t < 1.5f; t += Time.deltaTime) { d.SetBlade(Mathf.MoveTowards(d.BladeHeight, d.bladeRange.x, 0.5f * Time.deltaTime)); yield return null; }
                double g0 = DirtGrains.StepMs, gp0 = DirtGrains.PushersMs, gc0 = DirtGrains.CollideMs, gd0 = DirtGrains.DrawMs;
                double r0 = DigSite.RebuildMs, u0 = DigSite.UploadMs, c0 = DigSite.ColliderMs, x0 = DigSite.RelaxMs, p0 = DigSite.PushMs, dc0 = DigSite.DecorMs;
                float asGround0 = DigSite.BladeAsGround;
                double lfix = 0, lphys = 0, lupd = 0, lall = 0, lgpu = 0; int lgn = 0; var ftm = new FrameTiming[1];
                float tStart = Time.realtimeSinceStartup, worst = 0f, moved = 0f, slipMax = 0f; int frames = 0, most = 0, slow = 0;
                var ft = new System.Collections.Generic.List<float>();
                for (float t = 0f; t < 10f; t += Time.deltaTime)
                {
                    yield return null;
                    frames++; ft.Add(Time.unscaledDeltaTime * 1000f);
                    worst = Mathf.Max(worst, Time.unscaledDeltaTime * 1000f);
                    most = Mathf.Max(most, DirtGrains.Live);
                    moved = Mathf.Max(moved, d.HeapVolume); slipMax = Mathf.Max(slipMax, d.BeltSlip);
                    if (Time.unscaledDeltaTime > 0.04f) slow++;
                    lfix += FPSBase.Core.LagTiming.LastFixedScripts; lphys += FPSBase.Core.LagTiming.LastPhysics; lupd += FPSBase.Core.LagTiming.LastUpdate; lall += FPSBase.Core.LagTiming.LastMs;
                    FrameTimingManager.CaptureFrameTimings();
                    if (FrameTimingManager.GetLatestTimings(1, ftm) > 0 && ftm[0].gpuFrameTime > 0) { lgpu += ftm[0].gpuFrameTime; lgn++; }
                }
                d.TestDrive(0f);
                if (!Application.isBatchMode) log.AppendLine($"INFO    in the game: whole frame {lall / Mathf.Max(1, frames):0.0} ms = physics-step scripts {lfix / Mathf.Max(1, frames):0.0}, physics {lphys / Mathf.Max(1, frames):0.0}, frame scripts {lupd / Mathf.Max(1, frames):0.0}, the rest drawing; graphics card {(lgn > 0 ? lgpu / lgn : -1):0.0} ms");
                ft.Sort();
                float secs = Time.realtimeSinceStartup - tStart;
                double pf(double now, double was) => (now - was) / Mathf.Max(1, frames);
                log.AppendLine($"INFO  dozer perf {d.displayName}: {frames / secs:0} fps, median {ft[ft.Count / 2]:0.0} ms, 95% under {ft[(int)(ft.Count * 0.95f)]:0.0} ms, slowest {worst:0} ms, {slow} frames over 40 ms, up to {most} clods, heap up to {moved:0.0} m³, drove {Vector3.Distance(d.transform.position, st):0.0} m, tracks slipping up to {slipMax:0.00} m/s");
                log.AppendLine($"INFO    per frame: clods {pf(DirtGrains.StepMs, g0):0.00} ms (pushers {pf(DirtGrains.PushersMs, gp0):0.00}, collide {pf(DirtGrains.CollideMs, gc0):0.00}), clod draw {pf(DirtGrains.DrawMs, gd0):0.00}, blade {pf(DigSite.PushMs, p0):0.00}, relax {pf(DigSite.RelaxMs, x0):0.00}, ground redraw {pf(DigSite.RebuildMs, r0):0.00}, upload {pf(DigSite.UploadMs, u0):0.00}, collider {pf(DigSite.ColliderMs, c0):0.00}, decor {pf(DigSite.DecorMs, dc0):0.00}");
                // (a huge heap on fine ground used to take the slumping half a second a frame, and the clods bumping
                // each other twice a frame once it was slow made it slower still)
                Check(worst < 250f && slow < frames / 5, $"{d.displayName}: pushing a big heap doesn't stall the game (slowest frame {worst:0} ms, {slow} of {frames} over 40 ms)");
                // all the pushed dirt moves as clods: none of it just appears on the ground in front of the heap
                float asGround = DigSite.BladeAsGround - asGround0;
                Check(asGround < Mathf.Max(0.05f, moved * 0.03f), $"{d.displayName}: a big push stays clods, the ground in front doesn't rise by itself ({asGround * 1000f:0} L of {moved:0.0} m³ went straight onto the ground)");
                Destroy(d.gameObject);
                yield return null;
            }
        }

        IEnumerator DozerCutTests()
        {
            var site = DigSite.Instance;
            var dealer = FindFirstObjectByType<VehicleDealer>();
            int k = 0;
            foreach (var l in dealer.listings)
            {
                if (l.prefab == null || l.prefab.GetComponent<Bulldozer>() == null) continue;
                var d = Instantiate(l.prefab, new Vector3(0f, -50f, 0f), Quaternion.identity).GetComponent<Bulldozer>();
                var drb = d.GetComponent<Rigidbody>();
                drb.isKinematic = true;
                Vector3 st = new Vector3(30f + k * 25f, 0f, -175f); st.y = site.SurfaceY(st); k++;
                // (the flattest strip near there: a slope tips the machine and lifts a long blade off the ground)
                float bestSlope = float.MaxValue; Vector3 bestSt = st;
                for (float ox = -10f; ox <= 10f; ox += 5f)
                    for (float oz = -20f; oz <= 20f; oz += 5f)
                    {
                        Vector3 c = st + new Vector3(ox, 0f, oz);
                        if (!site.Contains(c) || !site.Contains(c + Vector3.forward * 16f)) continue;
                        float sl = 0f, y0 = site.OriginalY(c);
                        for (float a = 2f; a <= 16f; a += 2f) sl = Mathf.Max(sl, Mathf.Abs(site.OriginalY(c + Vector3.forward * a) - y0));
                        if (sl < bestSlope) { bestSlope = sl; bestSt = c; }
                    }
                st = bestSt; st.y = site.SurfaceY(st);
                log.AppendLine($"INFO  dozer cut test at {st}: ground rises or falls {bestSlope:0.00} m over the 16 m ahead");
                if (!site.Contains(st)) log.AppendLine($"INFO  dozer cut test spot {st} is off the dig site");
                d.transform.SetPositionAndRotation(st + Vector3.up * 0.3f, Quaternion.identity);
                d.SetBlade(0.3f);
                Physics.SyncTransforms();
                yield return null;
                drb.isKinematic = false;
                for (int i = 0; i < 80; i++) yield return new WaitForFixedUpdate();
                d.fuel = d.fuelCapacity;
                // drive off and drop the blade right down on the way (like a driver starting a cut)
                d.TestDrive(1f);
                float want = -d.bladeRange.x, maxPush = 0f;
                // bounce: how much the machine pitches and heaves while cutting (after the blade is down)
                double pitchSq = 0, heaveSq = 0; int bn = 0, flips = 0; float lastVy = 0f, worstPitch = 0f;
                for (float t = 0f; t < 8f; t += Time.deltaTime)
                {
                    d.SetBlade(Mathf.MoveTowards(d.BladeHeight, d.bladeRange.x, 0.5f * Time.deltaTime));
                    maxPush = Mathf.Max(maxPush, d.BladePushBack);
                    if (t > 3f)
                    {
                        float pr = Vector3.Dot(drb.angularVelocity, d.transform.right) * Mathf.Rad2Deg, vy = drb.linearVelocity.y;
                        pitchSq += pr * pr; heaveSq += vy * vy; bn++; worstPitch = Mathf.Max(worstPitch, Mathf.Abs(pr));
                        if (Mathf.Abs(vy) > 0.05f && Mathf.Sign(vy) != Mathf.Sign(lastVy) && Mathf.Abs(lastVy) > 0.05f) flips++;
                        if (Mathf.Abs(vy) > 0.05f) lastVy = vy;
                        if (t > 5f && t < 6.2f && System.Environment.GetEnvironmentVariable("BOUNCE_TRACE") == "1")
                            log.AppendLine($"TRACE {d.displayName} t {t:0.000} vy {vy * 100f:+0;-0} cm/s pitch rate {pr:+0.0;-0.0} touching {d.suspension.Touching} push {d.BladePushBack * 100f:0}% fwd {Vector3.Dot(drb.linearVelocity, d.transform.forward):0.00} heap {d.HeapVolume:0.0}");
                    }
                    if ((int)(t * 2f) != (int)((t + Time.deltaTime) * 2f))
                    {
                        Vector3 ed = d.bladeEdge.position;
                        log.AppendLine($"INFO    {t:0.0} s: blade {d.BladeHeight:0.00}, edge {ed.y - site.NativeY(ed):+0.00;-0.00} vs the ground under it, {ed.y - site.NativeY(ed + d.transform.forward * 0.4f):+0.00;-0.00} vs ahead, {ed.y - site.OriginalY(ed):+0.00;-0.00} vs before, pitch {Vector3.SignedAngle(Vector3.up, d.transform.up, d.transform.right):0.0}, push {d.BladePushBack * 100f:0}%, speed {Vector3.Dot(drb.linearVelocity, d.transform.forward):0.0}, edge {Vector3.Dot(ed - d.transform.position, d.transform.forward):0.0} m ahead of the middle");
                    }
                    yield return null;
                }
                d.TestDrive(0f);
                Vector3 fw = d.transform.forward;
                float went = Vector3.Dot(d.transform.position - st, fw);
                // how deep it cut along the second half of the run (after the blade was down)
                float sum = 0f, deepest = 0f; int n = 0;
                Vector3 edge0 = st + fw * (went * 0.4f);
                for (float a = 0f; a < went * 0.35f; a += 0.25f)
                {
                    Vector3 p = edge0 + fw * a;
                    float c = site.OriginalY(p) - site.NativeY(p);
                    sum += c; n++; deepest = Mathf.Max(deepest, c);
                }
                float avg = n > 0 ? sum / n : 0f;
                float pitchRms = bn > 0 ? Mathf.Sqrt((float)(pitchSq / bn)) : 0f, heaveRms = bn > 0 ? Mathf.Sqrt((float)(heaveSq / bn)) : 0f;
                log.AppendLine($"INFO  {d.displayName} bounce while cutting: pitching {pitchRms:0.0} deg/s on average ({worstPitch:0} worst), heaving {heaveRms * 100f:0.0} cm/s, {flips} up-down flips in 5 s");
                Check(pitchRms < 4f && flips < 12, $"{d.displayName}: cutting with the blade down doesn't bounce (pitching {pitchRms:0.0} deg/s, {flips} up-down flips in 5 s)");
                log.AppendLine($"INFO  {d.displayName}: blade down to {want:0.00} m, drove {went:0.0} m in 8 s, cut {avg:0.00} m deep on average ({deepest:0.00} deepest), ground pushing back up to {maxPush * 100f:0}% of its weight, heap {d.HeapVolume:0.0} m3");
                Check(avg > want * 0.6f && went > 3f, $"{d.displayName}: driving in with the blade down cuts the topsoil ({avg * 100f:0} cm of {want * 100f:0} cm set, {went:0.0} m)");
                Destroy(d.gameObject);
                yield return null;
            }
        }

        IEnumerator DozerBladeTests()
        {
            var site = DigSite.Instance;
            var dealer = FindFirstObjectByType<VehicleDealer>();
            int k = 0;
            foreach (var l in dealer.listings)
            {
                if (l.prefab == null || l.prefab.GetComponent<Bulldozer>() == null) continue;
                var d = Instantiate(l.prefab, new Vector3(0f, -50f, 0f), Quaternion.identity).GetComponent<Bulldozer>();
                d.GetComponent<Rigidbody>().isKinematic = true;
                Vector3 st = new Vector3(60f + k * 32f, 0f, -70f); st.y = site.SurfaceY(st); k++;
                d.transform.SetPositionAndRotation(st, Quaternion.identity);
                Physics.SyncTransforms();
                yield return null;
                var sw = d.bladeSwivel != null ? d.bladeSwivel : d.blade;
                // tilt: the left end of the cutting edge drops, the right end rises
                d.SetBlade(0.3f); d.SetBladeAngle(0f); d.SetBladeTilt(d.maxTilt);
                Physics.SyncTransforms();
                Vector3 e = d.bladeEdge.position, r = sw.right * d.bladeWidth * 0.5f;
                float drop = (e + r).y - (e - r).y;
                Check(drop > d.bladeWidth * Mathf.Sin(d.maxTilt * Mathf.Deg2Rad) * 0.8f, $"{d.displayName}: tilting drops the left end ({drop:0.00} m across {d.bladeWidth:0.0} m, {d.BladeTilt:0}°)");
                // angle: the blade swivels about the vertical
                d.SetBladeTilt(0f); d.SetBladeAngle(d.maxAngle);
                Physics.SyncTransforms();
                float yaw = Vector3.SignedAngle(d.transform.right, Vector3.ProjectOnPlane(sw.right, Vector3.up), Vector3.up);
                Check(Mathf.Abs(yaw - d.maxAngle) < 2f, $"{d.displayName}: the blade swivels right {yaw:0}° (max {d.maxAngle:0}°)");
                yield return ShotAt(st + d.transform.forward * (d.bladeWidth * 1.4f + 3f) + Vector3.up * 3f + d.transform.right * 2f, d.bladeEdge.position + Vector3.up * 0.5f, $"Screenshots/dozer_blade_angled_{k}.png");
                // push with it angled right: dirt rolls off the right end, not the left
                d.SetBlade(-0.15f);
                Vector3 fw = d.transform.forward, rt = d.transform.right;
                float before = site.TotalLoose();
                // (what was lying there already, from earlier tests: only the change counts)
                float gs = site.Cell; // (every square once, however fine the ground)
                var was = new System.Collections.Generic.Dictionary<(int, int), float>();
                for (int ia = 0; ia * gs <= 12f; ia++)
                    for (int ib = 0; -d.bladeWidth * 1.5f + ib * gs <= d.bladeWidth * 1.5f; ib++)
                        was[(ia, ib)] = site.LooseVolume(st + fw * (ia * gs) + rt * (-d.bladeWidth * 1.5f + ib * gs), gs * 0.5f, out _);
                for (int i = 0; i < 300; i++) { Vector3 np = d.transform.position + fw * 0.02f; np.y = site.SurfaceY(np); d.transform.position = np; d.Work(1f, 0.02f); DirtGrains.Tick(0.02f); }
                DirtGrains.FastForward(); site.SettleNow();
                // where the pushed dirt went, sideways from the line the machine drove along
                float sum = 0f, moment = 0f;
                for (int ia = 0; ia * gs <= 12f; ia++)
                    for (int ib = 0; -d.bladeWidth * 1.5f + ib * gs <= d.bladeWidth * 1.5f; ib++)
                    {
                        float a = ia * gs, b = -d.bladeWidth * 1.5f + ib * gs;
                        float v = Mathf.Max(0f, site.LooseVolume(st + fw * a + rt * b, gs * 0.5f, out _) - was[(ia, ib)]);
                        sum += v; moment += v * b;
                    }
                float side = sum > 1e-4f ? moment / sum : 0f;
                Check(site.TotalLoose() - before > 0.2f && side > 0.25f, $"{d.displayName}: an angled blade pushes its dirt off to the right (heap centre {side:+0.00;-0.00} m from the cut line)");
                yield return ShotAt(st + fw * 8f + rt * 6f + Vector3.up * 4f, st + fw * 3f, $"Screenshots/dozer_windrow_{k}.png");
                d.SetBladeAngle(0f); d.SetBladeTilt(0f);
                Destroy(d.gameObject);
            }
            Check(k >= 3, $"all the dozers were tried ({k})");
        }

        /// <summary>An empty 3/4-ton climbs a freshly dozed (loose, unpacked) 12-degree road in 4-high, and stuck
        /// at the foot of a steep loose bank its wheels spin.</summary>
        IEnumerator LooseHillTests()
        {
            var site = DigSite.Instance;
            var dealer = FindFirstObjectByType<VehicleDealer>();
            GameObject pkPrefab = null; foreach (var l in dealer.listings) if (l.name.Contains("GMT400")) pkPrefab = l.prefab;
            // (the field here is a natural hill of about 11 degrees, rising toward -z)
            Vector3 c = new Vector3(172f, 0f, -80f);
            if (pkPrefab == null || !site.Contains(c + Vector3.forward * 22f) || !site.Contains(c - Vector3.forward * 22f)) { log.AppendLine("INFO  loose hill: no spot / no GMT400"); yield break; }
            bool collapse = site.wallCollapse; site.wallCollapse = false;
            float climbed = 0f, slopeDeg = 0f, spinStuck = 0f, groundStuck = 0f;
            for (int run = 0; run < 2; run++)
            {
                float x = c.x + run * 14f;
                float zLow = c.z + 18f, low = site.SurfaceY(new Vector3(x, 0f, zLow));
                if (run == 1)
                {
                    // a steep bank: a flat pad dug at the foot of the hill, ending in a 32-degree face
                    float tan = Mathf.Tan(32f * Mathf.Deg2Rad), zb = c.z + 8f;
                    site.TestCut(new Vector3(x, low, c.z), 4f, 20f, (wx, wz) => low + tan * Mathf.Max(0f, zb - wz));
                }
                // a dozer's pass of fresh loose fill over it, 30 cm deep, not packed
                for (float zz = c.z - 19.75f; zz < c.z + 20f; zz += 0.5f)
                    for (float xx = x - 3.75f; xx < x + 4f; xx += 0.5f)
                    {
                        Vector3 at = new Vector3(xx, 0f, zz); at.y = site.SurfaceY(at);
                        site.Deposit(at, MaterialLoad.Mix(0.075f, 0f, 0.1f, 0.1f, 0f), 0.5f);
                    }
                site.SettleNow();
                for (int i = 0; i < 5; i++) yield return null;
                if (run == 0) slopeDeg = Mathf.Atan2(site.SurfaceY(new Vector3(x, 0f, c.z - 15f)) - site.SurfaceY(new Vector3(x, 0f, c.z + 15f)), 30f) * Mathf.Rad2Deg;
                Vector3 st = new Vector3(x, 0f, c.z + 17f); st.y = site.SurfaceY(st) + 1.0f;
                var pk = Instantiate(pkPrefab, st, Quaternion.Euler(0f, 180f, 0f)).GetComponent<DumpPickup>();
                var prb = pk.GetComponent<Rigidbody>();
                yield return null;
                pk.SetDrive(DumpPickup.DriveMode.FourHigh, false);
                for (int i = 0; i < 60; i++) yield return new WaitForFixedUpdate();
                Vector3 p0 = pk.transform.position;
                site.GripAt(new Vector3(x, 0f, c.z), false, out float mu, out float roll);
                pk.TestDrive(1f);
                float spinSum = 0f, groundSum = 0f, rise = 0f; int n = 0;
                for (int i = 0; i < 50 * 10; i++)
                {
                    yield return new WaitForFixedUpdate();
                    rise = Mathf.Max(rise, pk.transform.position.y - p0.y);
                    if (i < 50 * 6) continue;
                    float surf = 0f;
                    foreach (var w in pk.wheels) surf += Mathf.Abs(w.rpm) * w.radius * 2f * Mathf.PI / 60f / pk.wheels.Length;
                    spinSum += surf; groundSum += Mathf.Abs(Vector3.Dot(prb.linearVelocity, pk.transform.forward)); n++;
                }
                float spin = spinSum / Mathf.Max(1, n), ground = groundSum / Mathf.Max(1, n);
                pk.TestDrive(0f);
                log.AppendLine($"INFO  loose hill: {(run == 0 ? $"a {slopeDeg:0}° hill" : "a 32° bank")} under 30 cm of fresh loose fill, empty in 4-high: climbed {rise:0.0} m in 10 s; last 4 s tyres turning {spin:0.00} m/s, truck moving {ground:0.00} m/s; ground mu {mu:0.00} rolling {roll:0.00}");
                if (run == 0) { climbed = rise; yield return ShotAt(pk.transform.position + Vector3.right * 9f + Vector3.up * 3f, pk.transform.position, "Screenshots/pickup_loose_hill.png"); }
                else { spinStuck = spin; groundStuck = ground; }
                Destroy(pk.gameObject);
                yield return null;
            }
            Check(slopeDeg < 8f || climbed > 5f, $"an empty 3/4-ton drives up a {slopeDeg:0}° hill of freshly dozed loose fill in 4-high, no 4-low needed (up {climbed:0.0} m in 10 s)");
            Check(groundStuck > 1.5f || spinStuck > groundStuck * 2f + 0.5f, $"stuck at a steep loose bank with the throttle down, its wheels spin (tyres {spinStuck:0.00} m/s, truck {groundStuck:0.00} m/s)");
            site.wallCollapse = collapse;
        }

        /// <summary>
        /// The trucks' ride: their suspension has travel both ways at rest; they drive over a course of bumps under one side
        /// and then the other without hanging up; and loaded and empty they back up a 16-degree ramp (the wash plant's is 13).
        /// </summary>
        IEnumerator TruckRideTests()
        {
            var dealer = FindFirstObjectByType<VehicleDealer>();
            string[] names = { "GMT400", "Single-Axle Dump Truck", "Dump Truck 5 t", "Dump Truck 10 t", "Haul Truck 25t", "Articulated Haul Truck 50 t" };
            const float slope = 16f;
            Vector3 rampBase = new Vector3(-150f, 400f, 150f), padAt = new Vector3(150f, 400f, 150f);
            Quaternion up = Quaternion.Euler(-slope, 0f, 0f);
            var ramp = GameObject.CreatePrimitive(PrimitiveType.Cube); ramp.name = "Test ramp";
            ramp.transform.SetPositionAndRotation(rampBase + up * new Vector3(0f, -0.5f, 40f), up);
            ramp.transform.localScale = new Vector3(14f, 1f, 110f);
            var pad = GameObject.CreatePrimitive(PrimitiveType.Cube); pad.name = "Test pad";
            pad.transform.position = padAt + Vector3.down * 0.5f; pad.transform.localScale = new Vector3(30f, 1f, 160f);
            // the bumps: 22 cm high, 60 cm long, under one side then the other, every 6 m
            var bumps = new System.Collections.Generic.List<GameObject>();
            for (int k = 0; k < 10; k++)
            {
                var b = GameObject.CreatePrimitive(PrimitiveType.Cube); b.name = "Test bump";
                b.transform.position = padAt + new Vector3((k % 2 == 0 ? -1f : 1f) * 1.4f, 0.11f, -40f + k * 6f);
                b.transform.localScale = new Vector3(2.6f, 0.22f, 0.6f);
                bumps.Add(b);
            }
            Physics.SyncTransforms();
            // a dirt ramp on the dig site: cut at 15 degrees into the natural hill, with a flat pad at its foot, all under
            // 30 cm of fresh loose fill (what a dozer leaves)
            var site = DigSite.Instance;
            const float dirtSlope = 15f;
            float rx = 200f, zTop = -98f, zFoot = zTop + 20f;
            bool dirt = site != null && site.Contains(new Vector3(rx - 5f, 0f, zTop - 2f)) && site.Contains(new Vector3(rx + 5f, 0f, zFoot + 16f));
            bool collapse = site != null && site.wallCollapse;
            float yTop = 0f;
            if (dirt)
            {
                site.wallCollapse = false;
                yTop = site.SurfaceY(new Vector3(rx, 0f, zTop));
                float tan = Mathf.Tan(dirtSlope * Mathf.Deg2Rad);
                site.TestCut(new Vector3(rx, 0f, zTop + 18f), 5f, 18f, (wx, wz) => yTop - tan * Mathf.Clamp(wz - zTop, 0f, zFoot - zTop));
                for (float zz = zTop - 1.75f; zz < zFoot + 16f; zz += 0.5f)
                    for (float xx = rx - 4.75f; xx < rx + 5f; xx += 0.5f)
                    {
                        Vector3 at = new Vector3(xx, 0f, zz); at.y = site.SurfaceY(at);
                        site.Deposit(at, MaterialLoad.Mix(0.075f, 0f, 0.1f, 0.1f, 0f), 0.5f);
                    }
                site.SettleNow();
                for (int i = 0; i < 5; i++) yield return null;
                float realDeg = Mathf.Atan2(site.SurfaceY(new Vector3(rx, 0f, zTop + 3f)) - site.SurfaceY(new Vector3(rx, 0f, zFoot - 3f)), zFoot - zTop - 6f) * Mathf.Rad2Deg;
                log.AppendLine($"INFO  dirt ramp: {realDeg:0}° over {zFoot - zTop:0} m, {site.SurfaceY(new Vector3(rx, 0f, zTop)) - site.SurfaceY(new Vector3(rx, 0f, zFoot + 6f)):0.0} m high");
            }
            else log.AppendLine("INFO  truck ride: no room on the dig site for the dirt ramp");
            foreach (var nm in names)
            {
                var pf = Prefab0(dealer, nm);
                if (pf == null) { log.AppendLine($"INFO  truck ride: no {nm}"); continue; }
                // --- backing up the dirt ramp, empty and loaded (in 4-high if it has it)
                for (int loaded = 0; loaded < 2 && dirt; loaded++)
                {
                    Vector3 st = new Vector3(rx, 0f, zFoot + 9f); st.y = site.SurfaceY(st) + 1.2f;
                    var tk = Instantiate(pf, st, Quaternion.identity).GetComponent<DumpPickup>();
                    var trb = tk.GetComponent<Rigidbody>();
                    yield return null;
                    if (tk.transferCase) tk.SetDrive(DumpPickup.DriveMode.FourHigh, false);
                    if (loaded == 1) tk.Receive(MaterialLoad.Mix(tk.capacity, 0f, 0.2f, 0.2f, 0.1f));
                    for (int i = 0; i < 60; i++) yield return new WaitForFixedUpdate();
                    float y0 = tk.transform.position.y, best = 0f, tt = 0f;
                    tk.TestDrive(-1f);
                    while (tt < 15f && tk.transform.position.z > zTop + 1f)
                    {
                        yield return new WaitForFixedUpdate(); tt += Time.fixedDeltaTime;
                        best = Mathf.Max(best, tk.transform.position.y - y0);
                    }
                    float surf = 0f; foreach (var w in tk.wheels) surf += Mathf.Abs(w.rpm) * w.radius * 2f * Mathf.PI / 60f / tk.wheels.Length;
                    float v = trb.linearVelocity.magnitude;
                    tk.TestDrive(0f);
                    bool top = tk.transform.position.z <= zTop + 1f;
                    log.AppendLine($"INFO  {nm} {(loaded == 1 ? "loaded" : "empty")}: backing up the {dirtSlope:0}° loose dirt ramp, {(top ? $"at the top in {tt:0.0} s" : $"got {best:0.0} m up in 15 s")}; at the end {v * 3.6f:0.0} km/h, tyres turning {surf:0.00} m/s; mass {trb.mass:0} kg");
                    Check(top, $"{nm} {(loaded == 1 ? "loaded" : "empty")} backs up a {dirtSlope:0}° ramp of loose dirt ({(top ? $"{tt:0.0} s" : $"stuck {best:0.0} m up")})");
                    if (nm.Contains("10 t") && loaded == 1) yield return ShotAt(tk.transform.position + Vector3.right * 12f + Vector3.up * 3f, tk.transform.position, "Screenshots/truck_dirt_ramp.png");
                    Destroy(tk.gameObject); yield return null;
                }
                // --- at rest on the flat: how far each wheel can go up and down
                var pk = Instantiate(pf, padAt + new Vector3(10f, 1.5f, -70f), Quaternion.identity).GetComponent<DumpPickup>();
                var rb = pk.GetComponent<Rigidbody>();
                yield return null;
                if (pk.transferCase) pk.SetDrive(DumpPickup.DriveMode.FourHigh, false);
                for (int i = 0; i < 100; i++) yield return new WaitForFixedUpdate();
                float upMin = 9f, downMin = 9f; string per = "";
                foreach (var w in pk.wheels)
                {
                    w.GetWorldPose(out Vector3 wp, out _);
                    float drop = Vector3.Dot(w.transform.TransformPoint(w.center) - wp, w.transform.up);
                    float upT = drop, downT = w.suspensionDistance - drop;
                    upMin = Mathf.Min(upMin, upT); downMin = Mathf.Min(downMin, downT);
                    per += $" {upT:0.00}/{downT:0.00}";
                }
                log.AppendLine($"INFO  {nm}: at rest each wheel can go up / down (m):{per}; travel {pk.wheels[0].suspensionDistance:0.00}, spring {pk.wheels[0].suspensionSpring.spring:0} damper {pk.wheels[0].suspensionSpring.damper:0} target {pk.wheels[0].suspensionSpring.targetPosition:0.00}, mass {rb.mass:0}");
                Check(upMin > 0.08f && downMin > 0.06f, $"{nm}: at rest the suspension has travel both ways (at least {upMin:0.00} m up and {downMin:0.00} m down)");
                Destroy(pk.gameObject); yield return null;
                // --- the bump course at a steady throttle
                pk = Instantiate(pf, padAt + new Vector3(0f, 1.5f, -60f), Quaternion.identity).GetComponent<DumpPickup>();
                rb = pk.GetComponent<Rigidbody>();
                yield return null;
                if (pk.transferCase) pk.SetDrive(DumpPickup.DriveMode.FourHigh, false);
                for (int i = 0; i < 60; i++) yield return new WaitForFixedUpdate();
                pk.TestDrive(0.5f);
                int air = 0, steps = 0; float t = 0f, z0 = pk.transform.position.z;
                while (pk.transform.position.z < padAt.z + 25f && t < 30f)
                {
                    yield return new WaitForFixedUpdate(); t += Time.fixedDeltaTime;
                    if (pk.transform.position.z < padAt.z - 42f) continue;
                    steps++;
                    foreach (var w in pk.wheels) if (!w.isGrounded) { air++; break; }
                    if (rb.linearVelocity.magnitude * 3.6f > 14f) pk.TestDrive(0f); else pk.TestDrive(0.5f);
                }
                pk.TestDrive(0f);
                float airShare = air / (float)Mathf.Max(1, steps);
                log.AppendLine($"INFO  {nm}: bump course {pk.transform.position.z - z0:0} m in {t:0.0} s, a wheel off the ground {airShare:P0} of the time");
                Check(t < 30f, $"{nm}: drives over 22 cm bumps under one side then the other without hanging up ({t:0.0} s)");
                Destroy(pk.gameObject); yield return null;
                // --- backing up the ramp, empty and loaded
                for (int loaded = 0; loaded < 2; loaded++)
                {
                    // nose down the ramp, the back to the top
                    Quaternion facing = up * Quaternion.Euler(0f, 180f, 0f);
                    pk = Instantiate(pf, rampBase + up * new Vector3(0f, 2f, 12f), facing).GetComponent<DumpPickup>();
                    rb = pk.GetComponent<Rigidbody>();
                    yield return null;
                    if (pk.transferCase) pk.SetDrive(DumpPickup.DriveMode.FourHigh, false);
                    if (loaded == 1) pk.Receive(MaterialLoad.Mix(pk.capacity, 0f, 0.2f, 0.2f, 0.1f));
                    for (int i = 0; i < 60; i++) yield return new WaitForFixedUpdate();
                    Vector3 p0 = pk.transform.position;
                    pk.TestDrive(-1f);
                    float spin = 0f; int n = 0;
                    for (int i = 0; i < 50 * 10; i++)
                    {
                        yield return new WaitForFixedUpdate();
                        if (i < 50 * 6) continue;
                        float surf = 0f; foreach (var w in pk.wheels) surf += Mathf.Abs(w.rpm) * w.radius * 2f * Mathf.PI / 60f / pk.wheels.Length;
                        spin += surf; n++;
                    }
                    float d = Vector3.Dot(pk.transform.position - p0, up * Vector3.forward);
                    float v = Vector3.Dot(rb.linearVelocity, up * Vector3.forward);
                    pk.TestDrive(0f);
                    log.AppendLine($"INFO  {nm} {(loaded == 1 ? $"loaded ({pk.load.volume:0.0} m³)" : "empty")}: backed up the {slope:0}° ramp {d:0.0} m in 10 s, {v * 3.6f:0.0} km/h at the end, tyres turning {spin / Mathf.Max(1, n):0.00} m/s; mass {rb.mass:0} kg");
                    Check(d > 15f, $"{nm} {(loaded == 1 ? "loaded" : "empty")} backs up a {slope:0}° ramp ({d:0.0} m in 10 s)");
                    Destroy(pk.gameObject); yield return null;
                }
            }
            Destroy(ramp); Destroy(pad); foreach (var b in bumps) Destroy(b);
            if (site != null) site.wallCollapse = collapse;
        }

        /// <summary>
        /// Every excavator tracks up a freshly dozed road: 30 cm of loose fill over the natural hill (about 11 degrees), with a
        /// dozer's windrow (45 cm) across it halfway and the loose edge of the cut along its sides. None of them hangs up.
        /// </summary>
        IEnumerator ExRoadTests()
        {
            var site = DigSite.Instance;
            var dealer = FindFirstObjectByType<VehicleDealer>();
            float x = 0f, z0 = -60f, z1 = -104f; bool room = false;
            foreach (float cx in new[] { 150f, 140f, 160f, 130f, 120f, 110f, 100f, 90f })
                if (site.Contains(new Vector3(cx - 6f, 0f, z1)) && site.Contains(new Vector3(cx + 6f, 0f, z0)) && site.Contains(new Vector3(cx - 6f, 0f, z0)) && site.Contains(new Vector3(cx + 6f, 0f, z1))) { x = cx; room = true; break; }
            if (!room) { log.AppendLine("INFO  ex road: no room"); yield break; }
            bool collapse = site.wallCollapse; site.wallCollapse = false;
            for (float zz = z1; zz < z0; zz += 0.5f)
                for (float xx = x - 4.75f; xx < x + 5f; xx += 0.5f)
                {
                    Vector3 at = new Vector3(xx, 0f, zz); at.y = site.SurfaceY(at);
                    float deep = 0.3f + (Mathf.Abs(zz - (z0 + z1) * 0.5f) < 0.9f ? 0.45f : 0f) + (Mathf.Abs(xx - x) > 4f ? 0.25f : 0f);
                    site.Deposit(at, MaterialLoad.Mix(0.25f * deep, 0f, 0.1f, 0.1f, 0f), 0.5f);
                }
            site.SettleNow();
            for (int i = 0; i < 5; i++) yield return null;
            float slopeDeg = Mathf.Atan2(site.SurfaceY(new Vector3(x, 0f, z1 + 4f)) - site.SurfaceY(new Vector3(x, 0f, z0 - 4f)), z0 - z1 - 8f) * Mathf.Rad2Deg;
            float ridge = site.SurfaceY(new Vector3(x, 0f, (z0 + z1) * 0.5f)) - 0.5f * (site.SurfaceY(new Vector3(x, 0f, (z0 + z1) * 0.5f + 3f)) + site.SurfaceY(new Vector3(x, 0f, (z0 + z1) * 0.5f - 3f)));
            log.AppendLine($"INFO  ex road: {slopeDeg:0}° under loose fill, the windrow {ridge:0.00} m proud");
            foreach (var l in dealer.listings)
            {
                if (l.prefab == null || l.prefab.GetComponent<MiniExcavator>() == null) continue;
                Vector3 st = new Vector3(x, 0f, z0 - 3f); st.y = site.SurfaceY(st) + 1.5f;
                var ex = Instantiate(l.prefab, st, Quaternion.Euler(0f, 180f, 0f)).GetComponent<MiniExcavator>();
                yield return null;
                ex.fuel = ex.fuelCapacity;
                for (int i = 0; i < 90; i++) { ex.TestControl(new MiniExcavator.Inputs { boom = 1f, blade = 1f }); yield return new WaitForFixedUpdate(); }
                for (int i = 0; i < 30; i++) { ex.TestControl(new MiniExcavator.Inputs()); yield return new WaitForFixedUpdate(); }
                Vector3 p0 = ex.transform.position; float t = 0f, slowest = 99f; int stuckFor = 0, worstStuck = 0;
                Vector3 last = p0;
                while (t < 40f && ex.transform.position.z > z1 + 5f)
                {
                    ex.TestControl(new MiniExcavator.Inputs { tracks = 1f });
                    yield return new WaitForFixedUpdate(); t += Time.fixedDeltaTime;
                    float v = Vector3.Dot(ex.GetComponent<Rigidbody>().linearVelocity, -Vector3.forward);
                    if (t > 2f) slowest = Mathf.Min(slowest, v);
                    if (v < 0.1f) { stuckFor++; worstStuck = Mathf.Max(worstStuck, stuckFor); } else stuckFor = 0;
                    if (stuckFor == 50) log.AppendLine("INFO    stuck: " + StuckWhy(ex, ex.Pull, ex.suspension, site));
                }
                ex.TestControl(new MiniExcavator.Inputs());
                float went = p0.z - ex.transform.position.z;
                bool through = ex.transform.position.z <= z1 + 5f;
                log.AppendLine($"INFO  {l.name}: up the dozed road {went:0.0} m in {t:0.0} s (asks {ex.driveSpeed:0.0} m/s; stopped at most {worstStuck * Time.fixedDeltaTime:0.0} s at a time)");
                if (l.name.Contains("5 t")) yield return ShotAt(ex.transform.position + Vector3.right * 8f + Vector3.up * 3f, ex.transform.position, "Screenshots/exroad_5t.png");
                Check(through && worstStuck * Time.fixedDeltaTime < 2f, $"{l.name} tracks up a freshly dozed {slopeDeg:0}° road over a windrow without hanging up ({went:0.0} m in {t:0.0} s)");
                Destroy(ex.gameObject); yield return null;
            }
            // the dozers, blade up, the same way
            foreach (var l in dealer.listings)
            {
                if (l.prefab == null || l.prefab.GetComponent<Bulldozer>() == null) continue;
                Vector3 st = new Vector3(x, 0f, z0 - 3f); st.y = site.SurfaceY(st) + 1.5f;
                var dz = Instantiate(l.prefab, st, Quaternion.Euler(0f, 180f, 0f)).GetComponent<Bulldozer>();
                yield return null;
                dz.fuel = dz.fuelCapacity;
                dz.SetBlade(dz.bladeRange.y);
                for (int i = 0; i < 60; i++) yield return new WaitForFixedUpdate();
                Vector3 p0 = dz.transform.position; float t = 0f; int stuckFor = 0, worstStuck = 0;
                dz.TestDrive(1f);
                while (t < 40f && dz.transform.position.z > z1 + 5f)
                {
                    yield return new WaitForFixedUpdate(); t += Time.fixedDeltaTime;
                    float v = Vector3.Dot(dz.GetComponent<Rigidbody>().linearVelocity, -Vector3.forward);
                    if (v < 0.1f) { stuckFor++; worstStuck = Mathf.Max(worstStuck, stuckFor); } else stuckFor = 0;
                    if (stuckFor == 50) log.AppendLine("INFO    stuck: " + StuckWhy(dz, dz.Pull, dz.Suspension, site));
                }
                dz.TestDrive(0f);
                float went = p0.z - dz.transform.position.z;
                bool through = dz.transform.position.z <= z1 + 5f;
                log.AppendLine($"INFO  {l.name}: up the dozed road {went:0.0} m in {t:0.0} s (stopped at most {worstStuck * Time.fixedDeltaTime:0.0} s at a time)");
                Check(through && worstStuck * Time.fixedDeltaTime < 2f, $"{l.name} drives up a freshly dozed {slopeDeg:0}° road over a windrow without hanging up ({went:0.0} m in {t:0.0} s)");
                Destroy(dz.gameObject); yield return null;
            }
            site.wallCollapse = collapse;
        }

        /// <summary>
        /// A generated map: the start area, its stores and the town stay as they were; the land round them changes
        /// with the seed; a highway with a power line runs the length of it, no steeper than 7 %; lots go up for
        /// sale and one can be bought.
        /// </summary>
        IEnumerator ProcGenTests()
        {
            var probes = new[] { new Vector3(56f, 0f, 8f), new Vector3(60f, 0f, 88f), new Vector3(300f, 0f, 16f), new Vector3(470f, 0f, 10f) };
            float Land(Vector3 q)
            {
                float best = float.MinValue;
                foreach (var t in Terrain.activeTerrains)
                {
                    if (t == null || t.GetComponent<DigSite>() != null || t.terrainData.size.x < 500f) continue;
                    var tp = t.transform.position; var sz = t.terrainData.size;
                    if (q.x < tp.x || q.x > tp.x + sz.x || q.z < tp.z || q.z > tp.z + sz.z) continue;
                    best = Mathf.Max(best, t.SampleHeight(q) + tp.y);
                }
                return best;
            }
            var before = new float[probes.Length];
            for (int i = 0; i < probes.Length; i++) before[i] = Land(probes[i]);
            float farBefore = Land(new Vector3(-250f, 0f, 250f));
            var ms = FPSBase.World.MapSettings.Default; ms.seed = 4242; ms.hills = 0.7f; ms.cliffs = 0.4f; ms.mountains = 0.8f; ms.rivers = 3;
            float t0 = Time.realtimeSinceStartup;
            FPSBase.World.WorldGen.Generate(ms);
            float took = Time.realtimeSinceStartup - t0;
            yield return null; yield return null;
            Check(FPSBase.World.WorldGen.Generated, $"a map generates from seed {ms.seed} ({took:0.0} s)");
            // (Nov 28 2026, "make the proc gen maps 4x bigger") a new map is 1.8 x 1.8 km, the start area in the middle
            var gb = FPSBase.World.WorldGen.Bounds;
            Check(ms.size == 2 && gb.width >= 1799f && gb.height >= 1799f && gb.Contains(new Vector2(40f, -40f)) && Mathf.Abs(gb.center.x) < 1f && Mathf.Abs(gb.center.y) < 1f,
                $"a new generated map is the big one, 1.8 x 1.8 km round the start area ({gb.width:0} x {gb.height:0} m from {gb.xMin:0}, {gb.yMin:0})");
            Check(FPSBase.World.WorldGen.ExtraTiles == 7, $"the land is made out to the edges: seven more tiles round the scene's two ({FPSBase.World.WorldGen.ExtraTiles})");
            {
                int ground = 0, drawn = 0, k = 0;
                foreach (var c in new[] { new Vector2(-850f, -850f), new Vector2(-850f, 850f), new Vector2(850f, 850f), new Vector2(850f, -850f), new Vector2(-600f, 0f), new Vector2(0f, 600f), new Vector2(0f, -600f) })
                {
                    k++;
                    if (Physics.Raycast(new Vector3(c.x, 500f, c.y), Vector3.down, out var gh, 1000f, ~0, QueryTriggerInteraction.Ignore) && gh.point.y > -15f) ground++;
                    if (FPSBase.World.LowPolyTerrain.DrawnHeightAt(c.x, c.y, out float dy) && Mathf.Abs(dy - Land(new Vector3(c.x, 0f, c.y))) < 0.6f) drawn++;
                }
                Check(ground == k && drawn == k, $"out to the corners there's ground to stand on, drawn where it is ({ground} solid, {drawn} drawn of {k})");
                // where the tiles meet each side is the generated land (so they meet: no step, whatever the slope there)
                float worstStep = 0f;
                foreach (float e in new[] { -300f, 300f })
                    for (float u = -880f; u <= 880f; u += 40f)
                        foreach (var q in new[] { new Vector3(e - 0.05f, 0f, u), new Vector3(e + 0.05f, 0f, u), new Vector3(u, 0f, e - 0.05f), new Vector3(u, 0f, e + 0.05f) })
                            worstStep = Mathf.Max(worstStep, Mathf.Abs(Land(q) - FPSBase.World.WorldGen.GroundY(q.x, q.z)));
                Check(worstStep < 0.3f, $"no steps where the tiles meet (each side off the land by at most {worstStep:0.00} m)");
            }
            log.AppendLine($"INFO  big map: {FPSBase.World.WorldGen.NatureAdded} trees, bushes and rocks added on the new tiles");
            Check(FPSBase.World.WorldGen.NatureAdded > 500, $"trees, bushes and rocks out on the new land ({FPSBase.World.WorldGen.NatureAdded})");
            {
                var mw = new System.IO.MemoryStream(); var bw = new System.IO.BinaryWriter(mw); ms.Write(bw); bw.Flush(); mw.Position = 0;
                var back = FPSBase.World.MapSettings.Read(new System.IO.BinaryReader(mw));
                var old = new System.IO.MemoryStream(); var ow = new System.IO.BinaryWriter(old);
                ow.Write(true); ow.Write(7); ow.Write(0.5f); ow.Write(0.2f); ow.Write(0.3f); ow.Write(2); ow.Flush(); old.Position = 0;
                var was = FPSBase.World.MapSettings.Read(new System.IO.BinaryReader(old), false);
                Check(back.size == 2 && back.seed == ms.seed && was.size == 1 && was.seed == 7, "the map's size is in the save and sent to friends; an older save's map stays the small size");
            }
            float moved = 0f;
            for (int i = 0; i < probes.Length; i++) moved = Mathf.Max(moved, Mathf.Abs(Land(probes[i]) - before[i]));
            Check(moved < 0.05f, $"the start area, the stores, the town road and the town stay as they were (moved at most {moved:0.000} m)");
            float farAfter = Land(new Vector3(-250f, 0f, 250f));
            log.AppendLine($"INFO  far corner: {farBefore:0.0} m before, {farAfter:0.0} m after; {FPSBase.World.WorldGen.Rivers.Count} rivers, {FPSBase.World.WorldGen.BridgeSpans.Count} bridges, {FPSBase.World.WorldGen.PowerPoles.Count} power poles");
            float hi = float.MinValue, lo = float.MaxValue;
            for (float x = -290f; x < 890f; x += 20f) for (float z = -290f; z < 290f; z += 20f) { float y = Land(new Vector3(x, 0f, z)); hi = Mathf.Max(hi, y); lo = Mathf.Min(lo, y); }
            Check(hi - lo > 25f, $"the land has hills and mountains ({lo:0} to {hi:0} m)");
            Check(FPSBase.World.WorldGen.Rivers.Count >= 1, $"rivers run across it ({FPSBase.World.WorldGen.Rivers.Count} of the 3 asked for)");
            // the highway: end to end, gentle, its road on the ground, and the power line along it
            float steep = 0f, off = 0f, steepZ = 0f, offZ = 0f;
            for (float z = gb.yMin + 2f; z < gb.yMax - 2f; z += 1f)
            {
                { float g = Mathf.Abs(FPSBase.World.WorldGen.HighwayY(z + 1f) - FPSBase.World.WorldGen.HighwayY(z)); if (g > steep) { steep = g; steepZ = z; } }
                bool bridge = false; foreach (var b in FPSBase.World.WorldGen.BridgeSpans) if (z > b.x && z < b.y) bridge = true;
                if (!bridge) { float o = Mathf.Abs(Land(new Vector3(FPSBase.World.WorldGen.HighwayX(z), 0f, z)) - FPSBase.World.WorldGen.HighwayY(z)); if (o > off) { off = o; offZ = z; } }
            }
            { var sb = new System.Text.StringBuilder("INFO  highway near the steepest:"); for (float z = steepZ - 6f; z <= steepZ + 6f; z += 1f) sb.Append($" {z:0}:{FPSBase.World.WorldGen.HighwayY(z):0.00}/{FPSBase.World.WorldGen.Protected(FPSBase.World.WorldGen.HighwayX(z), z):0.00}"); log.AppendLine(sb.ToString()); }
            Check(steep <= 0.071f, $"the highway runs the length of the map no steeper than 7 % (steepest {steep * 100f:0.0} % at z {steepZ:0})");
            log.AppendLine($"INFO  highway at z {offZ:0}: river {FPSBase.World.WorldGen.RiverDistance(FPSBase.World.WorldGen.HighwayX(offZ), offZ):0.0} m away, protected {FPSBase.World.WorldGen.Protected(FPSBase.World.WorldGen.HighwayX(offZ), offZ):0.00}");
            Check(off < 0.3f, $"the ground under the highway is the road's height (off by at most {off:0.00} m at z {offZ:0})");
            Check(FPSBase.World.WorldGen.PowerPoles.Count >= 36, $"a power line runs along the highway ({FPSBase.World.WorldGen.PowerPoles.Count} poles)");
            // the same seed makes the same map
            float a1 = Land(new Vector3(-200f, 0f, -200f));
            // the lots
            var mk = FPSBase.World.PropertyMarket.Instance;
            Check(mk != null && mk.Lots.Count >= 15, $"land goes up for sale ({(mk != null ? mk.Lots.Count : 0)} lots, {(mk != null ? mk.Lots.FindAll(l => l.frontage).Count : 0)} on the highway)");
            if (mk != null && mk.Lots.Count > 0)
            {
                var lot = mk.Lots.Find(l => l.frontage) ?? mk.Lots[0];
                log.AppendLine($"INFO  {lot.name}: {lot.r.width:0} x {lot.r.height:0} m, ${lot.price:N0}, flat {lot.flat:0.00}{(lot.creek ? ", creek" : "")}");
                var eco = Economy.Instance;
                eco.Earn(lot.price + 1000f);
                float m0 = eco.Money;
                bool bought = mk.Buy(lot);
                Check(bought && lot.owner == FPSBase.World.PropertyMarket.Me && (eco.Unlimited || Mathf.Abs(m0 - eco.Money - lot.price) < 1f), $"buying {lot.name} takes ${lot.price:N0} and it's yours");
                float v0 = FPSBase.World.PropertyMarket.Value(lot);
                // a road from the highway into it
                float zc = lot.r.center.y, hx = FPSBase.World.WorldGen.HighwayX(zc);
                float x0 = hx < lot.r.center.x ? lot.r.xMin + 1f : lot.r.xMax - 1f, dir = hx < lot.r.center.x ? 1f : -1f;
                for (float u = 0f; u < 40f; u += 3f) { float x = x0 + dir * u; mk.AddRoad(lot, new Vector3(x, FPSBase.World.WorldGen.GroundY(x, zc), zc), true); }
                Check(lot.Road && FPSBase.World.PropertyMarket.Value(lot) > v0 * 1.3f, $"a road in from the highway puts its value up (${v0:N0} to ${FPSBase.World.PropertyMarket.Value(lot):N0})");
                // saved and read back
                var ms2 = new System.IO.MemoryStream(); var w = new System.IO.BinaryWriter(ms2); mk.Write(w); w.Flush();
                lot.owner = 0; lot.road.Clear(); lot.roadLen = 0f; lot.roadLinked = false;
                ms2.Position = 0; mk.Read(new System.IO.BinaryReader(ms2));
                Check(lot.owner == FPSBase.World.PropertyMarket.Me && lot.Road, "the lots save and load (owner and road)");
                Vector3 sign = lot.sign != null ? lot.sign.transform.position : new Vector3(lot.r.center.x, 0f, lot.r.center.y);
                yield return ShotAt(sign + new Vector3(-dir * 18f, 8f, -14f), sign, "Screenshots/procgen_lot.png");
            }
            // views: the highway, a bridge, the hills
            float zs = -120f;
            Vector3 hw = new Vector3(FPSBase.World.WorldGen.HighwayX(zs), FPSBase.World.WorldGen.HighwayY(zs), zs);
            yield return ShotAt(hw + new Vector3(4f, 5f, -30f), hw + new Vector3(0f, 2f, 40f), "Screenshots/procgen_highway.png");
            if (FPSBase.World.WorldGen.BridgeSpans.Count > 0)
            {
                float zb = (FPSBase.World.WorldGen.BridgeSpans[0].x + FPSBase.World.WorldGen.BridgeSpans[0].y) * 0.5f;
                Vector3 bp = new Vector3(FPSBase.World.WorldGen.HighwayX(zb), FPSBase.World.WorldGen.HighwayY(zb), zb);
                yield return ShotAt(bp + new Vector3(30f, 6f, -25f), bp, "Screenshots/procgen_bridge.png");
            }
            yield return ShotAt(new Vector3(150f, 140f, -260f), new Vector3(200f, 10f, 100f), "Screenshots/procgen_overview.png");
            Check(Mathf.Abs(Land(new Vector3(-200f, 0f, -200f)) - a1) < 0.001f, "the map holds still");
        }

        /// <summary>(diagnosis) the 5 t on the dozed road with one thing at a time switched off: what holds it back.</summary>
        IEnumerator ExRoadExperiment()
        {
            var site = DigSite.Instance;
            var dealer = FindFirstObjectByType<VehicleDealer>();
            var pf = Prefab0(dealer, "Compact Excavator 5 t");
            float x = 150f, z0 = -60f, z1 = -104f;
            bool collapse = site.wallCollapse; site.wallCollapse = false;
            for (int run = 0; run < 6; run++)
            {
                float cx = x - 12f * run;
                bool loose = run != 5;
                if (loose)
                    for (float zz = z1; zz < z0; zz += 0.5f)
                        for (float xx = cx - 4.75f; xx < cx + 5f; xx += 0.5f)
                        {
                            Vector3 at = new Vector3(xx, 0f, zz); at.y = site.SurfaceY(at);
                            site.Deposit(at, MaterialLoad.Mix(0.075f, 0f, 0.1f, 0.1f, 0f), 0.5f);
                        }
                site.SettleNow();
                for (int i = 0; i < 5; i++) yield return null;
                float rut = site.rutScale, press = site.trackPressScale; bool pull = RealPull.On;
                string what = run switch { 0 => "as it is", 1 => "no ruts", 2 => "no track press", 3 => "no real pull", 4 => "no ruts, press or pull", _ => "no loose fill" };
                if (run == 1 || run == 4) site.rutScale = 0f;
                if (run == 2 || run == 4) site.trackPressScale = 0f;
                if (run == 3 || run == 4) RealPull.On = false;
                Vector3 st = new Vector3(cx, 0f, z0 - 3f); st.y = site.SurfaceY(st) + 1.5f;
                var ex = Instantiate(pf, st, Quaternion.Euler(0f, 180f, 0f)).GetComponent<MiniExcavator>();
                yield return null;
                ex.fuel = ex.fuelCapacity;
                for (int i = 0; i < 90; i++) { ex.TestControl(new MiniExcavator.Inputs { boom = 1f, blade = 1f }); yield return new WaitForFixedUpdate(); }
                for (int i = 0; i < 30; i++) { ex.TestControl(new MiniExcavator.Inputs()); yield return new WaitForFixedUpdate(); }
                var rb = ex.GetComponent<Rigidbody>();
                Vector3 p0 = ex.transform.position; string trace = "";
                for (int i = 0; i < 50 * 12; i++)
                {
                    ex.TestControl(new MiniExcavator.Inputs { tracks = 1f });
                    yield return new WaitForFixedUpdate();
                    if (i % 50 == 25) trace += $" [{i / 50}s v {Vector3.Dot(rb.linearVelocity, -Vector3.forward):0.00} vy {rb.linearVelocity.y:0.00} pull {ex.Pull.pull:0}/{ex.Pull.cap:0} touch {ex.suspension.Touching}]";
                }
                ex.TestControl(new MiniExcavator.Inputs());
                log.AppendLine($"INFO  5 t, {what}: {p0.z - ex.transform.position.z:0.0} m in 12 s;{trace}");
                if (run == 0) log.AppendLine("INFO    " + StuckWhy(ex, ex.Pull, ex.suspension, site));
                site.rutScale = rut; site.trackPressScale = press; RealPull.On = pull;
                Destroy(ex.gameObject); yield return null;
            }
            site.wallCollapse = collapse;
        }

        /// <summary>Why a tracked machine has stopped: its pull, its springs, and which of its colliders are pressed into what.</summary>
        static string StuckWhy(VehicleBase m, RealPull.Step ps, TrackSuspension su, DigSite site)
        {
            var sb = new System.Text.StringBuilder();
            var rb = m.GetComponent<Rigidbody>();
            sb.Append($"at z {m.transform.position.z:0.0}, pitch {Vector3.SignedAngle(Vector3.ProjectOnPlane(m.transform.forward, Vector3.up), m.transform.forward, m.transform.right):0}°, ");
            sb.Append($"pull {ps.pull:0} cap {ps.cap:0} mu {ps.mu:0.00} rolling {ps.rolling:0.00} resist {ps.resist:0} limited {ps.limited} slipping {ps.slipping}; ");
            sb.Append($"springs touching {su.Touching}/{su.Contacts}, clearance {su.Clearance:0.00}; mass {rb.mass:0}; hull:");
            var near = Physics.OverlapSphere(m.transform.position, 12f, ~0, QueryTriggerInteraction.Ignore);
            foreach (var c in m.GetComponentsInChildren<Collider>())
            {
                if (c.isTrigger || !c.enabled) continue;
                foreach (var o in near)
                {
                    if (o.attachedRigidbody == rb || o.transform.IsChildOf(m.transform)) continue;
                    if (Physics.ComputePenetration(c, c.transform.position, c.transform.rotation, o, o.transform.position, o.transform.rotation, out Vector3 dir, out float d) && d >= 0f)
                        sb.Append($" {c.name}/{c.GetType().Name} into {o.name} {d:0.000} m (push {dir:0.0})");
                }
            }
            return sb.ToString();
        }

        /// <summary>From the driver's eye, every excavator's cab screen is in clear view with the boom right up (nothing of the arm in front of it).</summary>
        IEnumerator CabView5Tests()
        {
            var dealer = FindFirstObjectByType<VehicleDealer>();
            int k = 0;
            foreach (var l in dealer.listings)
            {
                if (l.prefab == null || l.prefab.GetComponent<MiniExcavator>() == null) continue;
                var ex = Instantiate(l.prefab, new Vector3(-300f + 40f * k++, 300f, -300f), Quaternion.identity).GetComponent<MiniExcavator>();
                ex.GetComponent<Rigidbody>().isKinematic = true;
                yield return null;
                var s = CabScreen.For(ex);
                for (int i = 0; i < 150; i++) { ex.TestControl(new MiniExcavator.Inputs { boom = 1f }); yield return null; }
                ex.TestControl(new MiniExcavator.Inputs());
                var cc = ex.GetComponentInChildren<CabControls>(true);
                Vector3 eye = ex.vehicleCamera != null && ex.vehicleCamera.seat != null ? ex.vehicleCamera.seat.position : cc.transform.position;
                // anything of the machine (not the screen itself) on the line from the eye to the screen's corners and middle
                string hit = "";
                var face = s.face;
                foreach (var off in new[] { Vector2.zero, new Vector2(-0.45f, -0.45f), new Vector2(0.45f, 0.45f), new Vector2(-0.45f, 0.45f), new Vector2(0.45f, -0.45f) })
                {
                    Vector3 tgt = face.position + face.right * off.x * s.size.x + face.up * off.y * s.size.y;
                    var ray = new Ray(eye, tgt - eye); float d = (tgt - eye).magnitude;
                    foreach (var r in ex.GetComponentsInChildren<Renderer>())
                    {
                        if (r.transform.IsChildOf(s.transform) || r.name.Contains("Screen") || r.GetComponentInParent<Canvas>() != null) continue;
                        if (r.bounds.IntersectRay(ray, out float t) && t < d - 0.03f && t > 0.05f)
                        {
                            // (bounds are loose: only count meshes whose triangles the ray really meets)
                            var mf = r.GetComponent<MeshFilter>(); if (mf == null || mf.sharedMesh == null) continue;
                            if (MeshHit(mf, ray, d - 0.03f)) { if (!hit.Contains(r.name)) hit += r.name + " "; }
                        }
                    }
                }
                if (l.name.Contains("5 t") || l.name.Contains("20 t"))
                {
                    yield return ShotAt(eye, eye + ex.vehicleCamera.seat.forward * 6f - ex.vehicleCamera.seat.up * 1.2f, $"Screenshots/cabview_{l.name.Replace(" ", "_")}_ahead.png");
                    yield return ShotAt(eye + ex.transform.right * 3.5f + Vector3.up * 1.5f + ex.transform.forward * 2f, eye, $"Screenshots/cabview_{l.name.Replace(" ", "_")}_outside.png");
                }
                log.AppendLine($"INFO  {l.name}: boom's foot {s.BoomSide:0.00} m right of the seat; boom {ex.BoomAngle:0}°, screen at {cc.transform.InverseTransformPoint(face.position):0.00} from the eye; in the way: {(hit.Length > 0 ? hit : "nothing")}");
                yield return ShotAt(eye, face.position, $"Screenshots/cabview_{l.name.Replace(" ", "_")}.png");
                Check(hit.Length == 0, $"{l.name}: with the boom up, nothing of the machine is between the driver and the cab screen ({(hit.Length > 0 ? hit : "clear")})");
                Destroy(ex.gameObject); yield return null;
            }
        }
        static bool MeshHit(MeshFilter mf, Ray worldRay, float maxD)
        {
            var m = mf.sharedMesh; if (!m.isReadable) return true;
            var tr = mf.transform; var v = m.vertices; var tris = m.triangles;
            Vector3 o = worldRay.origin, dir = worldRay.direction.normalized;
            for (int i = 0; i < tris.Length; i += 3)
            {
                Vector3 a = tr.TransformPoint(v[tris[i]]), b = tr.TransformPoint(v[tris[i + 1]]), c = tr.TransformPoint(v[tris[i + 2]]);
                Vector3 e1 = b - a, e2 = c - a, pv = Vector3.Cross(dir, e2); float det = Vector3.Dot(e1, pv);
                if (Mathf.Abs(det) < 1e-9f) continue;
                float inv = 1f / det; Vector3 tv = o - a; float u = Vector3.Dot(tv, pv) * inv; if (u < 0f || u > 1f) continue;
                Vector3 qv = Vector3.Cross(tv, e1); float w = Vector3.Dot(dir, qv) * inv; if (w < 0f || u + w > 1f) continue;
                float t = Vector3.Dot(e2, qv) * inv; if (t > 0.05f && t < maxD) return true;
            }
            return false;
        }

        /// <summary>The GMT400 pulls a full bowser up an 18-degree ramp in 4-low, and the drive modes and diff lock behave.</summary>
        IEnumerator PickupHillTests()
        {
            var dealer = FindFirstObjectByType<VehicleDealer>();
            GameObject Prefab(string nm) { foreach (var l in dealer.listings) if (l.name.Contains(nm)) return l.prefab; return null; }
            var pkPrefab = Prefab("GMT400"); var bwPrefab = Prefab("Fuel Bowser");
            if (pkPrefab == null || bwPrefab == null) { Check(false, "GMT400 and bowser for the hill test"); yield break; }
            const float slope = 18f;
            Vector3 basePt = new Vector3(-150f, 400f, 150f);
            Quaternion up = Quaternion.Euler(-slope, 0f, 0f); // facing +z, nose up
            var ramp = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ramp.name = "Test ramp";
            ramp.transform.SetPositionAndRotation(basePt + up * new Vector3(0f, -0.5f, 30f), up);
            ramp.transform.localScale = new Vector3(8f, 1f, 80f);
            Physics.SyncTransforms();
            float[] climbed = new float[3];
            for (int run = 0; run < 3; run++)
            {
                // 0: 4-low with a full bowser, 1: 4-high with a full bowser, 2: 2WD alone, rear diff locked vs (logged) open
                var pk = Instantiate(pkPrefab, basePt + up * new Vector3(0f, 1.2f, 12f), up).GetComponent<DumpPickup>();
                var prb = pk.GetComponent<Rigidbody>();
                Trailer bw = null;
                yield return null;
                pk.SetDrive(run == 0 ? DumpPickup.DriveMode.FourLow : run == 1 ? DumpPickup.DriveMode.FourHigh : DumpPickup.DriveMode.TwoHigh, run == 2);
                if (run < 2)
                {
                    var pintle = pk.GetComponentInChildren<Hitch>();
                    bw = Instantiate(bwPrefab, pk.transform.position - pk.transform.forward * 6f, up).GetComponent<Trailer>();
                    yield return null;
                    bw.Tank.liters = bw.Tank.capacity;
                    bw.transform.position += pintle.transform.position - bw.couplerPoint.position;
                    bw.GetComponent<Rigidbody>().position = bw.transform.position;
                    Physics.SyncTransforms();
                    bw.Couple(pintle, true);
                }
                for (int i = 0; i < 40; i++) yield return new WaitForFixedUpdate();
                Vector3 p0 = pk.transform.position;
                pk.TestDrive(1f);
                for (int i = 0; i < 50 * 8; i++) yield return new WaitForFixedUpdate();
                float d = Vector3.Dot(pk.transform.position - p0, up * Vector3.forward);
                climbed[run] = d;
                pk.TestDrive(0f);
                log.AppendLine($"INFO  hill {slope:0}° run {run} ({pk.driveMode}, rear {(pk.rearLocked ? "locked" : "open")}, {(bw != null ? $"bowser {bw.Body.mass:0} kg" : "no trailer")}): climbed {d:0.0} m in 8 s, speed {prb.linearVelocity.magnitude * 3.6f:0} km/h, torque FL {pk.wheels[0].motorTorque:0} RL {pk.wheels[2].motorTorque:0}");
                if (run == 0) yield return ShotAt(pk.transform.position + pk.transform.right * 9f + Vector3.up * 2f - pk.transform.forward * 4f, pk.transform.position - pk.transform.forward * 3f, "Screenshots/pickup_hill_4lo.png");
                if (bw != null) Destroy(bw.gameObject);
                Destroy(pk.gameObject);
                yield return null;
            }
            Check(climbed[0] > 12f, $"in 4-low the GMT400 pulls a full 3,500 L bowser up an {slope:0}° ramp ({climbed[0]:0.0} m in 8 s)");
            Check(climbed[0] > climbed[1] + 1f || climbed[1] < 10f, $"4-low pulls harder than 4-high up the ramp ({climbed[0]:0.0} vs {climbed[1]:0.0} m)");
            Check(climbed[2] > 5f, $"on its own in 2WD with the rear locked it still climbs the ramp ({climbed[2]:0.0} m)");
            Destroy(ramp);

            // --- braking hard with a full bowser on: the trailer brakes itself, the rig stops straight (no push, no jackknife)
            {
                Vector3 padAt = new Vector3(-150f, 400f, -150f);
                var pad = GameObject.CreatePrimitive(PrimitiveType.Cube);
                pad.name = "Test pad"; pad.transform.position = padAt + Vector3.down * 0.5f; pad.transform.localScale = new Vector3(40f, 1f, 400f);
                Physics.SyncTransforms();
                var pk = Instantiate(pkPrefab, padAt + new Vector3(0f, 1.2f, -150f), Quaternion.identity).GetComponent<DumpPickup>();
                yield return null;
                pk.SetDrive(DumpPickup.DriveMode.FourHigh, false);
                var pintle = pk.GetComponentInChildren<Hitch>();
                var bw = Instantiate(bwPrefab, pk.transform.position - Vector3.forward * 6f, Quaternion.identity).GetComponent<Trailer>();
                yield return null;
                bw.Tank.liters = bw.Tank.capacity;
                bw.transform.position += pintle.transform.position - bw.couplerPoint.position;
                bw.Body.position = bw.transform.position;
                Physics.SyncTransforms();
                bw.Couple(pintle, true);
                var prb = pk.GetComponent<Rigidbody>();
                {
                    // hitched: the tongue passes through the truck's back end, but the tank and cabinet still hit the truck
                    Collider tank = null, tongue = null, chassis = pk.GetComponent<BoxCollider>(), cab = null;
                    foreach (var c in bw.GetComponentsInChildren<Collider>()) { if (c.name == "Tank") tank = c; if (c.name == "Tongue") tongue = c; }
                    foreach (var c in pk.GetComponentsInChildren<Collider>()) if (c.name == "Cab Collider") cab = c;
                    bool tankHits = tank != null && chassis != null && !Physics.GetIgnoreCollision(tank, chassis) && cab != null && !Physics.GetIgnoreCollision(tank, cab);
                    bool tongueFree = tongue != null && chassis != null && Physics.GetIgnoreCollision(tongue, chassis);
                    Check(tankHits && tongueFree, $"hitched, the bowser's tank still collides with the truck (only the tongue at the hitch passes through: {tongueFree})");
                }
                for (int i = 0; i < 40; i++) yield return new WaitForFixedUpdate();
                float deckY = bw.transform.position.y - padAt.y;
                pk.TestDrive(1f);
                for (int i = 0; i < 50 * 14 && Vector3.Dot(prb.linearVelocity, pk.transform.forward) < 14f; i++) yield return new WaitForFixedUpdate();
                float v0 = Vector3.Dot(prb.linearVelocity, pk.transform.forward);
                float yaw0 = pk.transform.eulerAngles.y;
                // a little sideways nudge on the trailer as the brakes go on (a bump, a crosswind, a bit of steering)
                bw.Body.AddTorque(Vector3.up * 0.35f, ForceMode.VelocityChange);
                pk.TestDrive(-1f);
                float maxHitch = 0f, maxBrake = 0f; int t = 0;
                for (; t < 50 * 8 && prb.linearVelocity.magnitude > 0.3f; t++)
                {
                    yield return new WaitForFixedUpdate();
                    maxHitch = Mathf.Max(maxHitch, Mathf.Abs(Mathf.DeltaAngle(pk.transform.eulerAngles.y, bw.transform.eulerAngles.y)));
                    maxBrake = Mathf.Max(maxBrake, bw.BrakeLevel);
                }
                pk.TestDrive(0f);
                float yawDrift = Mathf.Abs(Mathf.DeltaAngle(yaw0, pk.transform.eulerAngles.y));
                log.AppendLine($"INFO  hard stop with the bowser: from {v0 * 3.6f:0} km/h in {t / 50f:0.0} s, hitch angle max {maxHitch:0}°, truck yawed {yawDrift:0}°, trailer brakes up to {maxBrake * 100f:0}%, bowser deck {deckY:0.00} m up");
                Check(v0 > 10f && maxHitch < 12f && yawDrift < 8f, $"braking hard from {v0 * 3.6f:0} km/h with a full bowser: no jackknife (hitch {maxHitch:0}°, truck yawed {yawDrift:0}°)");
                Check(maxBrake > 0.3f, $"the bowser's own brakes come on when the truck slows ({maxBrake * 100f:0}%)");
                for (int i = 0; i < 50; i++) yield return new WaitForFixedUpdate();
                Check(bw.BrakeLevel > 0.9f, $"stopped, the bowser's brakes hold it with the truck ({bw.BrakeLevel * 100f:0}%)");
                pk.TestDrive(0.6f);
                Vector3 bp = bw.transform.position;
                for (int i = 0; i < 50 * 2; i++) yield return new WaitForFixedUpdate();
                pk.TestDrive(0f);
                Check(Vector3.Distance(bw.transform.position, bp) > 0.6f && bw.BrakeLevel < 0.2f, $"pulling away, they let go ({Vector3.Distance(bw.transform.position, bp):0.0} m, brakes {bw.BrakeLevel * 100f:0}%)");
                Destroy(bw.gameObject); Destroy(pk.gameObject); Destroy(pad);
                yield return null;
            }
        }

        /// <summary>Parked machines hold on a 30-degree slope; heavy machines pack the loose dirt they cross, light ones hardly.</summary>
        IEnumerator HeavyTests()
        {
            var site = DigSite.Instance;
            var dealer = FindFirstObjectByType<VehicleDealer>();
            // --- parked on a 30 degree ramp, nobody in it, and with the engine idling (occupied machines run the same code)
            const float slope = 30f;
            Vector3 basePt = new Vector3(150f, 420f, -150f);
            Quaternion up = Quaternion.Euler(-slope, 0f, 0f);
            var ramp = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ramp.name = "Test ramp 30";
            ramp.transform.SetPositionAndRotation(basePt + up * new Vector3(0f, -0.5f, 0f), up);
            ramp.transform.localScale = new Vector3(14f, 1f, 30f);
            Physics.SyncTransforms();
            string[] names = { "Mining Dozer", "Medium Dozer", "Bulldozer (small", "Compact Track Loader", "Mini Excavator", "Excavator 20" };
            foreach (var nm in names)
            {
                GameObject pf = null; foreach (var l in dealer.listings) if (l.name.Contains(nm)) { pf = l.prefab; break; }
                if (pf == null) { log.AppendLine($"INFO  no {nm} for the slope test"); continue; }
                foreach (float yaw in new[] { 0f, 90f }) // facing up the slope, and across it
                {
                    Quaternion rot = up * Quaternion.Euler(0f, yaw, 0f);
                    var v = Instantiate(pf, basePt + up * new Vector3(0f, 1.0f, 0f), rot).GetComponent<VehicleBase>();
                    var vrb = v.GetComponent<Rigidbody>(); vrb.isKinematic = false;
                    for (int i = 0; i < 50 * 2; i++) yield return new WaitForFixedUpdate(); // settle
                    Vector3 p0 = v.transform.position;
                    for (int i = 0; i < 50 * 5; i++) yield return new WaitForFixedUpdate();
                    float slid = Vector3.Distance(v.transform.position, p0);
                    Check(slid < 0.15f, $"{v.displayName} parked on a {slope:0}° slope ({(yaw == 0f ? "facing up it" : "side-on")}) holds still ({slid:0.00} m in 5 s)");
                    Destroy(v.gameObject);
                    yield return null;
                }
            }
            Destroy(ramp);

            // --- parked side-on on the flank of a loose dirt heap (uneven, faceted ground): no creep sideways
            {
                Vector3 hc = new Vector3(20f, 0f, -150f); hc.y = site.SurfaceY(hc);
                for (int k = 0; k < 14; k++)
                {
                    for (int bx = -6; bx <= 6; bx++)
                        for (int bz = -6; bz <= 6; bz++)
                        {
                            float d = Mathf.Sqrt(bx * bx + bz * bz);
                            if (d > 6.5f - k * 0.4f) continue;
                            Vector3 at = hc + new Vector3(bx * 0.7f, 0f, bz * 0.7f);
                            site.Deposit(new Vector3(at.x, site.SurfaceY(at), at.z), MaterialLoad.Mix(0.12f, 0f, 0f, 0f, 0f));
                        }
                    site.Relax(20000);
                }
                for (int i = 0; i < 30; i++) { site.Relax(20000); yield return null; }
                foreach (var nm in new[] { "Medium Dozer", "Mining Dozer" })
                {
                    GameObject pf = null; foreach (var l in dealer.listings) if (l.name.Contains(nm)) { pf = l.prefab; break; }
                    if (pf == null) continue;
                    Vector3 at = hc + Vector3.right * (nm.StartsWith("Mining") ? 4.5f : 3.6f); at.y = site.SurfaceY(at);
                    Vector3 dn = new Vector3(site.SurfaceY(at + Vector3.right * 0.5f) - site.SurfaceY(at - Vector3.right * 0.5f), 0f, 0f);
                    var v = Instantiate(pf, at + Vector3.up * 0.8f, Quaternion.LookRotation(Vector3.forward)).GetComponent<VehicleBase>();
                    var vrb = v.GetComponent<Rigidbody>(); vrb.isKinematic = false;
                    for (int i = 0; i < 50 * 3; i++) yield return new WaitForFixedUpdate();
                    Vector3 p0 = v.transform.position;
                    float side = Vector3.Angle(v.transform.right, Vector3.ProjectOnPlane(v.transform.right, Vector3.up));
                    for (int i = 0; i < 50 * 15; i++) yield return new WaitForFixedUpdate();
                    float slid = Vector3.ProjectOnPlane(v.transform.position - p0, Vector3.up).magnitude;
                    Check(slid < 0.15f, $"{v.displayName} parked side-on on a heap's flank ({side:0}° side slope) doesn't creep ({slid:0.00} m in 15 s)");
                    Destroy(v.gameObject);
                    yield return null;
                }
            }

            // --- packing a loose berm: the 66 t dozer packs its ruts down, the 1 t stand-on hardly
            foreach (var (nm, heavy) in new[] { ("Mining Dozer", true), ("Stand-On", false) })
            {
                GameObject pf = null; foreach (var l in dealer.listings) if (l.name.Contains(nm)) { pf = l.prefab; break; }
                if (pf == null) { Check(false, $"{nm} for the packing test"); continue; }
                Vector3 st = new Vector3(heavy ? 70f : 100f, 0f, -110f); st.y = site.SurfaceY(st);
                // a low loose berm across the path, 6 m ahead
                Vector3 berm = st + Vector3.forward * 6f;
                for (int bx = -4; bx <= 4; bx++)
                    for (int bz = -1; bz <= 1; bz++)
                    {
                        Vector3 at = berm + new Vector3(bx * 0.8f, 0f, bz * 0.8f);
                        site.Deposit(new Vector3(at.x, site.SurfaceY(at), at.z), MaterialLoad.Mix(0.35f, 0f, 0f, 0f, 0f));
                    }
                for (int i = 0; i < 30; i++) yield return null;
                float c0 = site.CompactedVolume;
                var v = Instantiate(pf, st + Vector3.up * 0.4f, Quaternion.identity).GetComponent<EarthmoverBase>();
                var vrb = v.GetComponent<Rigidbody>(); vrb.isKinematic = false;
                if (v is Bulldozer bd) bd.SetBlade(1f); // blade up: drive over it, don't push it
                if (v is FrontLoader fl) fl.SetPose(fl.armRange.y * 0.6f, 30f);
                for (int i = 0; i < 25; i++) yield return new WaitForFixedUpdate();
                v.TestDrive(0.6f);
                float maxPacked = 0f;
                for (int i = 0; i < 50 * 10 && Vector3.Dot(v.transform.position - berm, Vector3.forward) < 6f; i++)
                {
                    yield return new WaitForFixedUpdate();
                    if (i % 10 == 0) foreach (float lx in new[] { -1.2f, -0.8f, 0.8f, 1.2f }) maxPacked = Mathf.Max(maxPacked, site.PackedAt(new Vector3(v.transform.position.x + lx * (heavy ? 1.6f : 0.6f), 0f, berm.z)));
                }
                v.TestDrive(0f);
                float squeezed = site.CompactedVolume - c0;
                if (heavy)
                {
                    Check(maxPacked > 0.5f && squeezed > 0.05f, $"{v.displayName} packs the loose berm down in its track ruts (packed {maxPacked * 100f:0}%, {squeezed:0.00} m³ squeezed out)");
                    yield return ShotAt(berm + new Vector3(6f, 4f, -3f), berm, "Screenshots/dozer_packed_ruts.png");
                }
                else Check(maxPacked < 0.2f, $"the light {v.displayName} hardly packs it (packed {maxPacked * 100f:0}%, {squeezed:0.00} m³)");
                Destroy(v.gameObject);
                yield return null;
            }
        }

        /// <summary>Skid steers carry a full bucket (curled back, low) through starts, a hard reverse and stops without losing much of it.</summary>
        static string WheelInfo(WheelCollider[] ws)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var w in ws) { if (w == null) continue; bool g = w.GetGroundHit(out WheelHit h); sb.Append($"[{w.rpm:0} {(g ? $"s{h.forwardSlip:0.00} {h.collider.name}" : "air")} mt{w.motorTorque:0.####} en{(w.enabled ? 1 : 0)}]"); }
            return sb.ToString();
        }

        static string Touching(GameObject go, GameObject except)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var c in go.GetComponentsInChildren<Collider>())
            {
                if (c is WheelCollider || c.isTrigger) continue;
                var b = c.bounds; b.Expand(0.04f);
                foreach (var h in Physics.OverlapBox(b.center, b.extents))
                    if (!h.transform.IsChildOf(go.transform) && !Physics.GetIgnoreCollision(c, h) && Physics.ComputePenetration(c, c.transform.position, c.transform.rotation, h, h.transform.position, h.transform.rotation, out _, out float d) && d > 0.001f)
                        sb.Append($"{c.name}x{h.name}({d:0.00}) ");
            }
            return sb.Length == 0 ? "nothing" : sb.ToString();
        }

        /// <summary>
        /// Multiplayer bits that don't need Steam: a friend's pickup rolls its wheels on your screen as it moves; on a
        /// friend's game the wash plant sends dumped dirt to the host and shows the host's plant.
        /// </summary>
        IEnumerator NetMirrorTests()
        {
            var site = DigSite.Instance;
            var dealer = FindFirstObjectByType<VehicleDealer>();
            var pf = Prefab0(dealer, "GMT400");
            Vector3 at = new Vector3(30f, 0f, -175f); at.y = site.SurfaceY(at);
            var pk = Instantiate(pf, at + Vector3.up * 0.6f, Quaternion.identity).GetComponent<DumpPickup>();
            yield return null;
            pk.SetNetRemote(true);
            var ms0 = new System.IO.MemoryStream(); pk.NetWrite(new System.IO.BinaryWriter(ms0)); ms0.Position = 0; pk.NetRead(new System.IO.BinaryReader(ms0));
            Quaternion r0 = pk.wheelVisuals[0].rotation;
            float s0 = pk.NetWheelSpin(0);
            for (int i = 0; i < 60; i++) { pk.transform.position += pk.transform.forward * 0.08f; yield return null; }
            float rolled = Mathf.DeltaAngle(s0, pk.NetWheelSpin(0));
            float expect = 60 * 0.08f / pk.wheels[0].radius * Mathf.Rad2Deg;
            Check(Mathf.Abs(Mathf.Repeat(expect, 360f) - Mathf.Repeat(pk.NetWheelSpin(0) - s0, 360f)) < 25f && Quaternion.Angle(r0, pk.wheelVisuals[0].rotation) > 5f,
                $"a friend's pickup driving on your screen rolls its wheels ({Mathf.Repeat(pk.NetWheelSpin(0) - s0, 360f):0}° for {Mathf.Repeat(expect, 360f):0}° expected)");
            Destroy(pk.gameObject);

            // a friend tows a trailer: your copy rides on your copy of their truck, follows it and matches its deck
            {
                Vector3 padAt = new Vector3(-150f, 400f, 150f);
                var pad = GameObject.CreatePrimitive(PrimitiveType.Cube);
                pad.name = "Test pad"; pad.transform.position = padAt + Vector3.down * 0.5f; pad.transform.localScale = new Vector3(60f, 1f, 200f);
                Physics.SyncTransforms();
                var trP = Prefab0(dealer, "Tilt-Deck Equipment Trailer");
                Vector3 off = Vector3.right * 20f;
                // their game: the truck and its trailer, running for real
                var pa = Instantiate(pf, padAt + new Vector3(0f, 1.2f, -40f), Quaternion.identity).GetComponent<DumpPickup>();
                // your game: copies of both
                var pb = Instantiate(pf, padAt + off + new Vector3(0f, 1.2f, -40f), Quaternion.identity).GetComponent<DumpPickup>();
                pa.NetId = pb.NetId = 777001;
                yield return null;
                pb.SetNetRemote(true);
                Hitch ha = null, hb = null;
                foreach (var h in pa.GetComponentsInChildren<Hitch>()) if (h.type == HitchType.Pintle) ha = h;
                foreach (var h in pb.GetComponentsInChildren<Hitch>()) if (h.type == HitchType.Pintle) hb = h;
                var ta = Instantiate(trP, pa.transform.position - Vector3.forward * 7f, Quaternion.identity).GetComponent<Trailer>();
                var tb = Instantiate(trP, pb.transform.position - Vector3.forward * 7f, Quaternion.identity).GetComponent<Trailer>();
                ta.NetId = tb.NetId = 777002;
                yield return null;
                ta.transform.position += ha.transform.position - ta.couplerPoint.position; ta.Body.position = ta.transform.position;
                Physics.SyncTransforms();
                ta.Couple(ha, true);
                tb.NetSetRemote(true);
                for (int i = 0; i < 50; i++) yield return new WaitForFixedUpdate();
                System.Func<int, VehicleBase> findB = id => id == pa.NetId ? pb : null;
                void Relay()
                {
                    // what their game sends, applied on yours (the pickup through its own update, the trailer through its)
                    pb.transform.SetPositionAndRotation(pa.transform.position + off, pa.transform.rotation);
                    var m1 = new System.IO.MemoryStream(); pa.NetWrite(new System.IO.BinaryWriter(m1)); m1.Position = 0; pb.NetRead(new System.IO.BinaryReader(m1));
                    var m2 = new System.IO.MemoryStream(); ta.NetWriteState(new System.IO.BinaryWriter(m2)); m2.Position = 0;
                    tb.NetTarget(ta.transform.position + off, ta.transform.rotation);
                    tb.NetReadState(new System.IO.BinaryReader(m2), findB);
                }
                Relay();
                yield return null;
                Check(tb.Hitched == hb && tb.Body.isKinematic && tb.GetComponent<ConfigurableJoint>() == null,
                    $"your copy of a friend's trailer is hitched to your copy of their truck, with no physics of its own (hitched {(tb.Hitched == hb)}, kinematic {tb.Body.isKinematic})");
                pa.TestDrive(0.6f);
                float gapW = 0f, angW = 0f, tS0 = tb.NetWheelSpin(0);
                for (float t = 0f, i = 0; t < 6f; t += Time.deltaTime, i++)
                {
                    Relay();
                    yield return null; // (what you see: measured after the frame's update, as drawn)
                    if (t > 1f) { gapW = Mathf.Max(gapW, Vector3.Distance(tb.couplerPoint.position, hb.transform.position)); angW = Mathf.Max(angW, Quaternion.Angle(tb.transform.rotation, ta.transform.rotation)); }
                }
                pa.TestDrive(-1f);
                for (int i = 0; i < 50 * 3; i++) { yield return new WaitForFixedUpdate(); Relay(); }
                pa.TestDrive(0f);
                Check(gapW < 0.05f && angW < 6f && Vector3.Distance(ta.transform.position, padAt) > 5f, $"it follows their trailer as they tow it, its coupler staying on the hitch ({gapW:0.00} m off, {angW:0.0}° behind)");
                Check(Mathf.Abs(tb.NetWheelSpin(0) - tS0) > 1f, $"and its wheels roll ({tb.NetWheelSpin(0) - tS0:0}°)");
                ta.SetDeckTilt(true);
                for (int i = 0; i < 50 * 5; i++) { yield return new WaitForFixedUpdate(); Relay(); }
                Check(Mathf.Abs(tb.DeckTilt - ta.DeckTilt) < 0.5f && ta.DeckTilt > 5f, $"they tilt the deck: yours tilts too ({tb.DeckTilt:0.0} vs {ta.DeckTilt:0.0}°)");
                ta.SetDeckTilt(false);
                for (int i = 0; i < 50 * 5; i++) { yield return new WaitForFixedUpdate(); Relay(); }
                ta.Uncouple();
                Relay();
                yield return null;
                Check(tb.Hitched == null && hb.Attached == null, "they unhitch it: your copy unhitches too");
                // you take the parked trailer: it runs on your game again
                tb.NetTake();
                Check(!tb.NetRemote && !tb.Body.isKinematic && tb.NetMine, "you use the parked trailer: it runs on your game (they'd follow yours)");
                Destroy(ta.gameObject); Destroy(tb.gameObject); Destroy(pa.gameObject); Destroy(pb.gameObject); Destroy(pad);
                yield return null;
            }

            var plant = FindFirstObjectByType<WashPlant>();
            if (plant == null) { Check(false, "a wash plant for the multiplayer test"); yield break; }
            var keepFwd = WashPlant.NetForwardLoad;
            var saved = new System.IO.MemoryStream(); plant.NetWrite(new System.IO.BinaryWriter(saved));
            float sentVol = 0f;
            WashPlant.NetForwardLoad = (p, l) => sentVol += l.volume;
            plant.hopper = default;
            plant.NetMirror = true;
            plant.Receive(MaterialLoad.Mix(0.8f, 4f, 0f, 0f, 0f));
            Check(Mathf.Abs(sentVol - 0.8f) < 0.01f, $"on a friend's game, dirt dumped in the wash plant goes to the host's plant ({sentVol:0.00} of 0.80 m³ sent)");
            float before = plant.hopper.volume;
            for (int i = 0; i < 30; i++) yield return null;
            Check(Mathf.Abs(plant.hopper.volume - before) < 1e-4f, "a friend's copy of the plant doesn't wash it itself (the host does)");
            // the host's plant, with a friend's load in it, as everyone else's game shows it
            var host = new System.IO.MemoryStream(); var hw = new System.IO.BinaryWriter(host);
            var hostState = MaterialLoad.Mix(2.4f, 9f, 0f, 0f, 0f);
            plant.hopper = hostState; plant.sluiceGold = 3.5f;
            plant.NetWrite(hw);
            plant.hopper = default; plant.sluiceGold = 0f;
            host.Position = 0; plant.NetRead(new System.IO.BinaryReader(host));
            Check(Mathf.Abs(plant.hopper.volume - 2.4f) < 0.01f && Mathf.Abs(plant.sluiceGold - 3.5f) < 0.01f && host.Position == host.Length,
                $"the host's plant shows on everyone's game: hopper {plant.hopper.volume:0.0} m³, sluice {plant.sluiceGold:0.0} g");
            Check(plant.hopperContents == null || plant.hopperContents.gameObject.activeSelf, "and its hopper shows the dirt");
            float g = plant.ApplyNetAction(0);
            Check(Mathf.Abs(g - 3.5f) < 0.01f && plant.sluiceGold == 0f, $"a friend cleaning up the host's sluice gets its gold ({g:0.0} g)");
            plant.NetMirror = false;
            WashPlant.NetForwardLoad = keepFwd;
            saved.Position = 0; plant.NetRead(new System.IO.BinaryReader(saved));
        }

        /// <summary>
        /// Update 8: a controller's sticks and triggers work the controls; the 25 t haul truck climbs a 13 deg ramp
        /// forwards and backing up; the excavator's load lands where the dump marker shows (not under the teeth);
        /// a friend's dump shows dirt falling on your screen; a machine gets chained on a trailer a friend runs.
        /// </summary>
        /// <summary>Update 10: the town over the hill, its customers, the phone and the landscape supply.</summary>
        IEnumerator TownTests()
        {
            var main = DigSite.Instance;
            var jobs = FPSBase.City.Jobs.Instance;
            var eco = Economy.Instance;
            var houses = FPSBase.City.House.All;
            DigSite town = null;
            foreach (var g in DigSite.All) if (g != main) town = g;
            Check(town != null && jobs != null && houses.Count >= 40 && FPSBase.City.Street.All.Count >= 5,
                $"the town is there: its own ground, {houses.Count} houses, {FPSBase.City.Street.All.Count} streets, the customer jobs");
            if (town == null || jobs == null || houses.Count == 0) yield break;
            var h0 = houses[0];
            Check(DigSite.At(new Vector3(h0.driveway.center.x, 0f, h0.driveway.center.y)) == town && DigSite.At(new Vector3(70f, 0f, -12f)) == main, "each place uses the ground it's on (town yards / the mine)");
            Check(DigSite.Ordered()[0] == main && DigSite.Ordered().Count == 2, "the grounds are numbered the same on every game");

            // the town's ground lies on the hills round it everywhere (no squeezed hills in the yards, no 8 m pit by East Ave)
            {
                Terrain hills = null;
                foreach (var t in Terrain.activeTerrains) if (t.GetComponent<DigSite>() == null && t.transform.position.x > 250f && t.transform.position.x < 350f) hills = t;
                float worst = 0f; Vector3 worstAt = Vector3.zero;
                if (hills != null)
                    for (float x = 360f; x <= 580f; x += 4f)
                        for (float z = -100f; z <= 120f; z += 4f)
                        {
                            var p = new Vector3(x, 0f, z);
                            if (!town.Contains(p)) continue;
                            bool nearPaving = false; // (kept down under the roads and lots, easing back over 7 m)
                            foreach (var hr in town.hardRects)
                                if ((hr.width > 7f || hr.height > 7f) && p.x > hr.xMin - 7.5f && p.x < hr.xMax + 7.5f && p.z > hr.yMin - 7.5f && p.z < hr.yMax + 7.5f) nearPaving = true;
                            if (nearPaving) continue;
                            float d = Mathf.Abs(town.OriginalY(p) - (hills.SampleHeight(p) + hills.transform.position.y));
                            if (d > worst) { worst = d; worstAt = p; }
                        }
                Check(hills != null && worst < 0.3f, $"the town's ground meets the hills everywhere (worst {worst:0.00} m off at {worstAt.x:0}, {worstAt.z:0})");
            }
            // an old save's dug town cells move onto the fixed ground, as deep as they were dug
            {
                var nat = (float[,])typeof(DigSite).GetField("native", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(town);
                var ever = (System.Collections.Generic.HashSet<int>)typeof(DigSite).GetField("everChanged", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(town);
                var o = town.transform.position; int res = nat.GetLength(0); float c = 224f / (res - 1);
                Vector3 pit = new Vector3(575f, 0f, 30f), mid = new Vector3(470f, 0f, 30f); // (the old pit by East Ave; the middle of town, flat both times)
                int Idx(Vector3 p) => Mathf.RoundToInt((p.z - o.z) / c) * res + Mathf.RoundToInt((p.x - o.x) / c);
                int ip = Idx(pit), im = Idx(mid);
                float keepP = nat[ip / res, ip % res], keepM = nat[im / res, im % res];
                nat[ip / res, ip % res] = o.y - 0.3f;                    // dug 0.3 m into the old pit's floor
                nat[im / res, im % res] = town.OriginalY(mid) - 0.4f;      // dug 0.4 m
                ever.Add(ip); ever.Add(im);
                town.RebaseOldTownGround();
                Check(Mathf.Abs(town.CutDepth(pit) - 0.3f) < 0.06f && Mathf.Abs(town.CutDepth(mid) - 0.4f) < 0.06f,
                    $"an old save's dug town ground moves onto the fixed ground ({town.CutDepth(pit):0.00} m and {town.CutDepth(mid):0.00} m deep, were 0.30 and 0.40)");
                nat[ip / res, ip % res] = keepP; nat[im / res, im % res] = keepM;
                town.Flush(9999);
            }

            // a driveway job
            int texts0 = jobs.texts.Count;
            var j = jobs.NewRequest(h0, FPSBase.City.JobKind.Driveway);
            Check(j != null && j.pay > 1000f && jobs.texts.Count > texts0 && jobs.Unread > 0, $"{h0.first} at {h0.Address} texts about a gravel driveway for ${j?.pay:N0}");
            GameUI.Instance.ClosePanel();
            jobs.OpenPhone(h0);
            Check(GameUI.Instance.PanelTitle == FPSBase.City.Jobs.PhoneTitle && GameUI.Instance.BlocksGameplay, "the phone opens on their messages");
            yield return null;
            GameUI.Instance.ClosePanel();
            jobs.Accept(j);
            Check(j.state == FPSBase.City.JobState.Accepted && !j.ready && GameObject.Find($"Job stakes: {h0.Address}") != null, "accepting stakes it out, and it isn't done yet");
            var r = h0.driveway;
            // one big pile in the middle: not good enough (it has to be spread)
            DigSite.DropAt(new Vector3(r.center.x, 0f, r.center.y), FPSBase.City.GravelBin.Make(0, r.width * r.height * 0.11f));
            town.Flush(9999);
            jobs.Check(j);
            log.AppendLine($"INFO  driveway with one dumped pile: {j.status}");
            Check(!j.ready, "a dumped pile of gravel on the drive doesn't pass");
            // spread it out evenly (as a skid steer would): take the drive's loose dirt back up and lay it flat
            for (float x = r.xMin + 0.25f; x < r.xMax; x += 0.5f)
                for (float z = r.yMin + 0.25f; z < r.yMax; z += 0.5f)
                    for (int k = 0; k < 4; k++) town.Dig(new Vector3(x, town.OriginalY(new Vector3(x, 0f, z)) + 0.01f, z), 0.4f, 5f);
            for (float x = r.xMin + 0.125f; x < r.xMax; x += 0.25f)
                for (float z = r.yMin + 0.125f; z < r.yMax; z += 0.25f)
                    DigSite.DropAt(new Vector3(x, 0f, z), FPSBase.City.GravelBin.Make(0, 0.0625f * (j.depth + 0.03f)));
            town.Flush(9999);
            jobs.Check(j);
            log.AppendLine($"INFO  driveway spread out: {j.status}");
            float m0 = eco.Money;
            bool paid = jobs.Finish(j);
            Check(paid && j.state == FPSBase.City.JobState.Paid && eco.Money >= m0 + j.pay - 1f, $"spread evenly it passes and pays (${eco.Money - m0:N0})");

            // a ditch job
            var h1 = houses[5];
            var dj = jobs.NewRequest(h1, FPSBase.City.JobKind.Ditch);
            jobs.Accept(dj);
            Check(!dj.ready, "the ditch isn't dug yet");
            Vector3 A = dj.a, B = dj.b;
            log.AppendLine($"INFO  trench at {h1.Address}: {FPSBase.City.Job.Places[dj.place]}, {dj.Length:0.0} m long, {dj.depth:0.0#} m deep, {dj.width * 100f:0} cm wide, ${dj.pay:N0}");
            Check(GameObject.Find($"Job stakes: {h1.Address}")?.transform.Find("Trench Box") != null, "the trench is marked with a see-through box its size");
            {
                // the box follows the ground: every piece's bottom is the trench's depth below the ground under it
                float worst = 0f; int pieces = 0;
                foreach (Transform t in GameObject.Find($"Job stakes: {h1.Address}").transform)
                {
                    if (t.name != "Trench Box") continue;
                    pieces++;
                    float bottom = t.position.y - t.up.y * t.localScale.y / 2f;
                    worst = Mathf.Max(worst, Mathf.Abs(town.OriginalY(t.position) - dj.depth - bottom));
                }
                Check(pieces >= Mathf.CeilToInt(dj.Length) && worst < 0.08f, $"the blue box follows the ground ({pieces} pieces, bottom at most {worst * 100f:0} cm off the depth)");
            }
            {
                // and on a slope too: a trench up the hill at the town's south-east corner
                var slopeJob = jobs.NewRequest(houses[6], FPSBase.City.JobKind.Ditch);
                slopeJob.a = new Vector3(552f, 0f, -96f); slopeJob.b = new Vector3(566f, 0f, -96f); slopeJob.depth = 0.6f; slopeJob.width = 0.8f;
                jobs.Accept(slopeJob);
                var root = GameObject.Find($"Job stakes: {houses[6].Address}");
                float worst = 0f, rise = town.OriginalY(slopeJob.b) - town.OriginalY(slopeJob.a);
                if (root != null)
                    foreach (Transform t in root.transform)
                        if (t.name == "Trench Box")
                            worst = Mathf.Max(worst, Mathf.Abs(town.OriginalY(t.position) - slopeJob.depth - (t.position.y - t.up.y * t.localScale.y / 2f)));
                Check(root != null && rise > 1f && worst < 0.1f, $"on a slope ({rise:0.0} m rise) the box still follows the ground ({worst * 100f:0} cm off)");
                jobs.Cancel(slopeJob);
            }
            DigTrench(town, dj);
            jobs.Check(dj);
            log.AppendLine($"INFO  ditch dug: {dj.status}");
            float dm0 = eco.Money;
            Check(dj.ready && jobs.Finish(dj), "dug to its depth and width, the trench passes and pays");
            Check(dj.damage <= 0f ? eco.Money >= dm0 + dj.pay - 1f : true, $"dug carefully, nothing's damaged and it pays in full (damage {dj.damage:P0}, hits {string.Join(",", dj.hits)})");
            Check(town.CutDepth(Vector3.Lerp(A, B, 0.5f)) > 0.3f && main.SurfaceY(new Vector3(70f, 0f, -12f)) > -1f, "the ditch is in the town's ground (the mine's isn't touched)");

            // trenches vary: where on the lot, how deep, how wide, how long; and they never go through the house or the drive
            {
                var places = new System.Collections.Generic.HashSet<int>(); var depths = new System.Collections.Generic.HashSet<float>(); var widths = new System.Collections.Generic.HashSet<float>();
                float minL = 999f, maxL = 0f; bool allFit = true;
                for (int k = 0; k < houses.Count; k++)
                {
                    var tj = jobs.NewRequest(houses[k], FPSBase.City.JobKind.Ditch);
                    if (tj == null) continue;
                    places.Add(tj.place); depths.Add(tj.depth); widths.Add(tj.width); minL = Mathf.Min(minL, tj.Length); maxL = Mathf.Max(maxL, tj.Length);
                    var f = houses[k].Footprint;
                    for (float t = 0f; t <= 1f; t += 0.05f) { var q = Vector3.Lerp(tj.a, tj.b, t); if (f.Contains(new Vector2(q.x, q.z)) || houses[k].driveway.Contains(new Vector2(q.x, q.z))) allFit = false; }
                    jobs.Decline(tj);
                }
                log.AppendLine($"INFO  trench variety: places {string.Join(",", places)}, depths {string.Join(",", depths)}, widths {string.Join(",", widths)}, lengths {minL:0.0}..{maxL:0.0} m");
                Check(places.Count >= 4 && depths.Count >= 4 && widths.Count >= 3 && maxL - minL > 5f, "trenches come in different places, depths, widths and lengths");
                Check(allFit, "no trench goes under a house or across a driveway");
            }

            // the town isn't copy-paste: different sizes, roofs, colours
            {
                var sizes = new System.Collections.Generic.HashSet<string>(); var colours = new System.Collections.Generic.HashSet<Material>(); var roofs = new System.Collections.Generic.HashSet<string>();
                foreach (var hh in houses)
                {
                    sizes.Add($"{hh.houseLocal.width:0.0}x{hh.houseLocal.height:0.0}");
                    var wl = hh.transform.Find("Walls"); if (wl != null) colours.Add(wl.GetComponent<Renderer>().sharedMaterial);
                    var rf = hh.transform.Find("Roof"); if (rf != null) { var bs = rf.GetComponent<Renderer>().bounds.size; roofs.Add($"{bs.x:0.0}/{bs.y:0.0}/{bs.z:0.0}"); }
                }
                log.AppendLine($"INFO  houses: {sizes.Count} sizes, {colours.Count} wall colours, {roofs.Count} roof shapes");
                Check(sizes.Count > 30 && colours.Count >= 8 && roofs.Count > 10, "the houses are all different (sizes, colours, roofs)");
                Check(FindObjectsByType<FPSBase.City.StreetSign>(FindObjectsSortMode.None).Length >= 7, "street signs at the corners and a welcome board");
                Check(houses[20].Directions.Contains(houses[20].street) && houses[20].Directions.Contains("house on your"), $"directions to the house: {houses[20].Directions}");
            }

            // hitting the mailbox on a job takes a share off the bill
            {
                var hd = houses[22];
                var mj = jobs.NewRequest(hd, FPSBase.City.JobKind.Ditch);
                jobs.Accept(mj);
                var box = hd.Part("mailbox");
                Check(box != null, "the mailbox can be damaged");
                if (box != null)
                {
                    Quaternion r0 = hd.mailbox.rotation;
                    jobs.Damage(hd, box, "Skid Steer");
                    jobs.Damage(hd, box, "Skid Steer"); // the same thing twice only counts once
                    Check(Mathf.Abs(mj.damage - box.penalty) < 0.001f && mj.hits.Count == 1 && Quaternion.Angle(r0, hd.mailbox.rotation) > 30f,
                        $"knocking the mailbox over takes {mj.damage:P0} off the bill and it falls over");
                    Check(jobs.texts.Exists(t => t.house == hd.index && t.body.Contains("mailbox")), "the customer texts about it");
                    // the save keeps the damage
                    var ms = new MemoryStream(); jobs.Write(new BinaryWriter(ms)); ms.Position = 0; jobs.Read(new BinaryReader(ms), true);
                    var mb = jobs.ById(mj.id);
                    Check(mb != null && mb.hits.Contains("mailbox") && Mathf.Abs(mb.damage - box.penalty) < 0.001f, "the damage is in the save (and sent to friends)");
                    // they hold back that share when it's paid
                    DigTrench(town, mb);
                    float pm = eco.Money;
                    bool ok = jobs.Finish(mb);
                    log.AppendLine($"INFO  damaged job: {mb.status}; paid ${eco.Money - pm:N0} of ${mb.pay:N0}");
                    Check(ok && Mathf.Abs((eco.Money - pm) - mb.pay * (1f - mb.damage)) < 2f, $"the bill is paid less the damage (${eco.Money - pm:N0} of ${mb.pay:N0})");
                }
                // with no job there, they bill you
                var hn = houses[30]; var post = hn.Part("mailbox");
                float bm = eco.Money;
                if (post != null) jobs.Damage(hn, post, "Pickup");
                Check(post != null && (eco.Unlimited || Mathf.Abs(bm - eco.Money - post.fine) < 1f), "wreck a mailbox with no job there and they bill you");
            }

            // the house's lot is hard under the house
            Vector3 under = new Vector3(h1.Footprint.center.x, 0f, h1.Footprint.center.y);
            float before = town.SurfaceY(under);
            town.Dig(under + Vector3.down * 0.8f, 0.5f, 2f);
            Check(Mathf.Abs(town.SurfaceY(under) - before) < 0.02f, "you can't dig under a house");

            // the landscape supply loads a truck
            var bin = FindFirstObjectByType<FPSBase.City.GravelBin>();
            var dealer = FindFirstObjectByType<VehicleDealer>();
            var pf = Prefab0(dealer, "Single-Axle Dump");
            if (bin != null && pf != null)
            {
                Vector3 at = bin.chute.position; at.y = 0.3f;
                var tk = Instantiate(pf, at + Vector3.up * 0.4f, Quaternion.Euler(0f, 90f, 0f)).GetComponent<DumpPickup>();
                // the bed under the chute
                Vector3 bed = tk.transform.InverseTransformPoint(tk.tailgatePour != null ? tk.tailgatePour.position : tk.transform.position);
                tk.transform.position -= tk.transform.TransformVector(new Vector3(0f, 0f, bed.z * 0.5f));
                var trb = tk.GetComponent<Rigidbody>(); if (trb != null) trb.position = tk.transform.position;
                for (int i = 0; i < 60; i++) yield return new WaitForFixedUpdate();
                eco.Earn(5000f);
                float before2 = eco.Money;
                Check(bin.Buy(0, 3f), "bought 3 m³ of gravel at the landscape supply");
                for (int i = 0; i < 50 * 6; i++) yield return new WaitForFixedUpdate();
                log.AppendLine($"INFO  truck under the bin: {tk.load.volume:0.00} m³ in the bed ({tk.load.gravel:0.00} gravel), paid ${before2 - eco.Money:N0}");
                Check(tk.load.gravel > 2.4f && (eco.Unlimited || Mathf.Abs(before2 - eco.Money - 3f * bin.gravelPrice) < 1f), $"the gravel pours into the truck's bed ({tk.load.gravel:0.0} m³) and costs ${3f * bin.gravelPrice:N0}");
                Destroy(tk.gameObject);
                for (int i = 0; i < 5; i++) yield return null;
            }
            else Check(false, "found the landscape supply and the dump truck");

            // drive the road over the hill to town
            {
                var hp = Prefab0(dealer, "GMT400");
                Vector3 a = new Vector3(222f, 0f, 21.6f);
                Vector3 b = new Vector3(366f, 0f, 10f);
                Vector3 dir = (b - a).normalized;
                var pk = Instantiate(hp, VehicleDealer.GroundAt(a) + Vector3.up * 0.8f, Quaternion.LookRotation(dir)).GetComponent<DumpPickup>();
                for (int i = 0; i < 50; i++) yield return new WaitForFixedUpdate();
                pk.TestDrive(0.7f);
                float lowest = float.MaxValue, highest = float.MinValue;
                for (int i = 0; i < 50 * 18; i++)
                {
                    yield return new WaitForFixedUpdate();
                    lowest = Mathf.Min(lowest, pk.transform.position.y); highest = Mathf.Max(highest, pk.transform.position.y);
                    if (Vector3.Dot(pk.transform.position - a, dir) > 140f) break;
                }
                pk.TestDrive(0f);
                float went = Vector3.Dot(pk.transform.position - a, dir);
                log.AppendLine($"INFO  pickup on the road to town: {went:0} m along, {pk.transform.position}, height {lowest:0.0}..{highest:0.0}, up {pk.transform.up.y:0.00}");
                Check(went > 100f && pk.transform.up.y > 0.9f, $"the road through the pass drives to town ({went:0} m)");
                Destroy(pk.gameObject);
                for (int i = 0; i < 5; i++) yield return null;
            }

            // the map picture, the machine icons (Update 11)
            {
                var mv = MapView.Instance;
                Check(mv != null, "the map is there");
                if (mv != null)
                {
                    mv.BakeAll();
                    var hp = houses[0].transform.position;
                    Check(mv.Baked && mv.World.Contains(new Vector2(hp.x, hp.z)) && mv.World.Contains(new Vector2(main.FieldRect.center.x, main.FieldRect.center.y)),
                        $"the map covers the mine and the town ({mv.World})");
                }
                var kinds = new System.Collections.Generic.HashSet<string>();
                foreach (var v in FPSBase.Vehicles.VehicleBase.All) { kinds.Add(MapView.KindOf(v)); Check(MapView.IconFor(v) != null, $"{v.displayName} has a map icon ({MapView.KindOf(v)})"); }
                log.AppendLine($"INFO  machine icons: {string.Join(", ", kinds)}");
                Check(MapView.Arrow != null && GameUI.MinimapRect.width > 100f, "players are arrows, and the minimap sits bottom right");
            }

            // multiplayer jobs: a friend takes one just for themself (Update 11)
            {
                var J = FPSBase.City.Jobs.ActAccept;
                var h3 = houses[14];
                var fj = jobs.NewRequest(h3, FPSBase.City.JobKind.Ditch);
                jobs.ApplyAction(fj.id, FPSBase.City.Jobs.ActAccept, false, 777UL, "Friend");
                Check(fj.state == FPSBase.City.JobState.Accepted && fj.owner == 777UL && fj.ownerName == "Friend" && !fj.shared,
                    "a friend can take a job just for themself (it's theirs, with their name)");
                bool friendText = jobs.texts.Exists(t => t.house == h3.index && t.from == "Friend");
                Check(friendText, "their answer shows in the conversation with their name");

                jobs.ApplyAction(fj.id, FPSBase.City.Jobs.ActFinish, false, 555UL, "Someone else");
                jobs.ApplyAction(fj.id, FPSBase.City.Jobs.ActCancel, false, 555UL, "Someone else");
                Check(fj.state == FPSBase.City.JobState.Accepted, "someone else can't finish or cancel a friend's own job");
                jobs.ApplyAction(fj.id, FPSBase.City.Jobs.ActFinish, false, 777UL, "Friend");
                Check(fj.state == FPSBase.City.JobState.Paid, "the friend who took it can finish it");
                // the list as the host sends it: owners and names come through, and this phone keeps its read marks
                var gj = jobs.NewRequest(houses[15], FPSBase.City.JobKind.Driveway);
                jobs.ApplyAction(gj.id, J, true, 888UL, "Pal");
                var ms = new MemoryStream(); jobs.Write(new BinaryWriter(ms));
                for (int i = 0; i < jobs.texts.Count; i++) { var t = jobs.texts[i]; t.read = true; jobs.texts[i] = t; }
                int unread0 = jobs.Unread, nj = jobs.jobs.Count;
                ms.Position = 0; jobs.Read(new BinaryReader(ms), true);
                var back2 = jobs.ById(gj.id);
                Check(back2 != null && back2.owner == 888UL && back2.ownerName == "Pal" && jobs.jobs.Count == nj && jobs.Unread == unread0,
                    $"the host's job list reads back on a friend's phone (owner {back2?.ownerName}, {jobs.Unread} unread)");
                Check(GameObject.Find($"Job stakes: {houses[15].Address}") != null, "a friend's phone stakes out the jobs too");
                jobs.ApplyAction(gj.id, FPSBase.City.Jobs.ActCancel, false, 888UL, "Pal"); yield return null;
                Check(GameObject.Find($"Job stakes: {houses[15].Address}") == null, "and pulls the stakes when it's cancelled");
            }

            // saved and loaded: the jobs and the town's ground
            var h2 = houses[9];
            var sj = jobs.NewRequest(h2, FPSBase.City.JobKind.Ditch);
            jobs.Accept(sj);
            Vector3 dp = Vector3.Lerp(sj.a, sj.b, 0.5f);
            town.Dig(new Vector3(dp.x, town.OriginalY(dp) - 0.7f, dp.z), 0.6f, 3f);
            town.Flush(9999);
            float cut = town.CutDepth(dp);
            int nJobs = jobs.jobs.Count, nTexts = jobs.texts.Count;
            string err = SaveGame.Save("smoke test town", SaveGame.Mode.SinglePlayer);
            var listed = SaveGame.List(SaveGame.Mode.SinglePlayer).Find(x => x.name == "smoke test town");
            Check(err == null && listed != null, $"saved with the town ({err ?? "ok"})");
            if (listed == null) yield break;
            jobs.Cancel(sj);
            town.Dig(new Vector3(dp.x, town.OriginalY(dp) - 1.5f, dp.z), 0.6f, 3f);
            town.Flush(9999);
            string loadErr = "never finished";
            yield return SaveGame.Load(listed.path, e => loadErr = e);
            for (int i = 0; i < 10; i++) yield return new WaitForFixedUpdate();
            town.Flush(9999);
            var back = jobs.OpenJobAt(h2);
            Check(back != null && (back.a - sj.a).sqrMagnitude < 0.01f && (back.b - sj.b).sqrMagnitude < 0.01f && Mathf.Abs(back.width - sj.width) < 0.001f && back.place == sj.place,
                "the trench's place, length and width come back from the save");
            Check(loadErr == null && back != null && back.state == FPSBase.City.JobState.Accepted && jobs.jobs.Count == nJobs && jobs.texts.Count == nTexts,
                $"jobs and texts come back from the save ({jobs.jobs.Count} jobs, {jobs.texts.Count} texts; saved {nJobs} / {nTexts})");
            Check(Mathf.Abs(town.CutDepth(dp) - cut) < 0.05f, $"the town's dug ground comes back ({town.CutDepth(dp):0.00} m deep, saved {cut:0.00})");
            Check(GameObject.Find($"Job stakes: {h2.Address}") != null, "the accepted job's stakes come back");
            File.Delete(listed.path);
        }

        /// <summary>Dig a job's trench out to its depth across its width (as an excavator would).</summary>
        static void DigTrench(DigSite town, FPSBase.City.Job j)
        {
            Vector3 dir = j.b - j.a; dir.y = 0f; float len = dir.magnitude; dir /= Mathf.Max(len, 0.01f);
            Vector3 side = Vector3.Cross(Vector3.up, dir);
            float half = Mathf.Max(0f, j.width / 2f - 0.12f);
            int lanes = Mathf.Max(1, Mathf.CeilToInt(2f * half / 0.15f));
            for (int pass = 0; pass < 3; pass++)
                for (int l = 0; l <= lanes; l++)
                    for (float t = 0f; t <= len; t += 0.15f)
                    {
                        Vector3 q = j.a + dir * t + side * (-half + 2f * half * l / lanes);
                        town.Dig(new Vector3(q.x, town.OriginalY(q) - j.depth - 0.08f, q.z), 0.18f, 2f);
                    }
            town.Flush(9999);
        }

        /// <summary>Update 11: both dump trucks tow the equipment trailers (gravel in the box, a skid steer behind).</summary>
        IEnumerator DumpHitchTests()
        {
            var dealer = FindFirstObjectByType<VehicleDealer>();
            GameObject Prefab(string nm) { foreach (var l in dealer.listings) if (l.name.Contains(nm)) return l.prefab; return null; }
            var tiltPrefab = Prefab("Tilt-Deck Equipment Trailer");
            foreach (var truckName in new[] { "Single-Axle Dump Truck", "Haul Truck 25t" })
            {
                var tp = Prefab(truckName);
                if (tp == null || tiltPrefab == null) { Check(false, $"{truckName} and the tilt trailer are on sale"); continue; }
                Vector3 padAt = new Vector3(150f, 400f, truckName.StartsWith("Haul") ? 250f : -250f);
                var pad = GameObject.CreatePrimitive(PrimitiveType.Cube);
                pad.name = "Test pad"; pad.transform.position = padAt + Vector3.down * 0.5f; pad.transform.localScale = new Vector3(40f, 1f, 260f);
                Physics.SyncTransforms();
                var tk = Instantiate(tp, padAt + new Vector3(0f, 1.5f, -60f), Quaternion.identity).GetComponent<DumpPickup>();
                yield return null;
                for (int i = 0; i < 60; i++) yield return new WaitForFixedUpdate();
                Hitch hitch = null;
                foreach (var h in tk.GetComponentsInChildren<Hitch>()) if (h.type == HitchType.Pintle) hitch = h;
                Check(hitch != null, $"the {truckName} has a pintle hook");
                if (hitch == null) { Destroy(tk.gameObject); Destroy(pad); continue; }
                var trl = Instantiate(tiltPrefab, tk.transform.position - Vector3.forward * 9f, Quaternion.identity).GetComponent<Trailer>();
                yield return null;
                trl.transform.position += hitch.transform.position - trl.couplerPoint.position;
                trl.Body.position = trl.transform.position;
                Physics.SyncTransforms();
                trl.Couple(hitch, true);
                for (int i = 0; i < 100; i++) yield return new WaitForFixedUpdate();
                float pitch = Mathf.Abs(Mathf.DeltaAngle(0f, trl.transform.eulerAngles.x));
                Check(trl.Hitched == hitch && pitch < 4f, $"the tilt trailer hitches to the {truckName} and sits level ({pitch:0.0} deg)");
                // a load of gravel in the box, then drive off with the trailer behind
                tk.Receive(FPSBase.City.GravelBin.Make(0, tk.capacity * 0.8f));
                Vector3 t0 = trl.transform.position;
                tk.TestDrive(1f);
                for (int i = 0; i < 50 * 8; i++) yield return new WaitForFixedUpdate();
                tk.TestDrive(0f);
                for (int i = 0; i < 50 * 3; i++) yield return new WaitForFixedUpdate();
                float moved = Vector3.Distance(trl.transform.position, t0);
                float gap = Vector3.Distance(trl.couplerPoint.position, hitch.transform.position);
                log.AppendLine($"INFO  {truckName} towing: trailer moved {moved:0.0} m, coupler gap {gap:0.00} m, trailer up {trl.transform.up.y:0.00}");
                Check(trl.Hitched == hitch && moved > 10f && gap < 0.4f && trl.transform.up.y > 0.95f, $"the {truckName} pulls the loaded trailer ({moved:0} m)");
                trl.Uncouple();
                Check(trl.Hitched == null && hitch.Attached == null, "and unhitches it at the customer's");
                Destroy(trl.gameObject); Destroy(tk.gameObject); Destroy(pad);
                for (int i = 0; i < 5; i++) yield return null;
            }
        }

        IEnumerator Update9Tests()
        {
            var dealer = FindFirstObjectByType<VehicleDealer>();
            var site = DigSite.Instance;
            // --- controller: with a menu up the sticks drive the pointer, not the player
            {
                var ins = UnityEngine.InputSystem.InputSystem.settings;
                var bg0 = ins.backgroundBehavior; var ed0 = ins.editorInputBehaviorInPlayMode;
                ins.backgroundBehavior = UnityEngine.InputSystem.InputSettings.BackgroundBehavior.IgnoreFocus;
                ins.editorInputBehaviorInPlayMode = UnityEngine.InputSystem.InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                var gp = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Gamepad>();
                gp.MakeCurrent();
                yield return null;
                UnityEngine.InputSystem.InputSystem.QueueStateEvent(gp, new UnityEngine.InputSystem.LowLevel.GamepadState { leftStick = new Vector2(0f, 1f), rightTrigger = 1f });
                UnityEngine.InputSystem.InputSystem.Update();
                float free = Controls.Axis(GameAction.MoveForward, GameAction.MoveBack);
                GameUI.Instance.OpenPanel("test", () => GUILayout.Label("test"));
                float onMenu = Controls.Axis(GameAction.MoveForward, GameAction.MoveBack);
                float gasOnMenu = Controls.Axis(GameAction.DriveForward, GameAction.DriveBack);
                GameUI.Instance.ClosePanel();
                Check(free > 0.9f && Mathf.Abs(onMenu) < 0.01f && Mathf.Abs(gasOnMenu) < 0.01f,
                    $"controller: the left stick walks ({free:0.00}) but not with a menu open ({onMenu:0.00}, gas {gasOnMenu:0.00})");
                UnityEngine.InputSystem.InputSystem.RemoveDevice(gp);
                ins.backgroundBehavior = bg0; ins.editorInputBehaviorInPlayMode = ed0;
            }

            // --- how deep the 90 t can reach, and the ground lets it
            {
                var pf = Prefab0(dealer, "Mining Excavator");
                Check(pf != null, "found the 90 t mining excavator");
                if (pf != null)
                {
                    var ex = Instantiate(pf, new Vector3(-300f, 600f, -300f), Quaternion.identity).GetComponent<MiniExcavator>();
                    var rb = ex.GetComponent<Rigidbody>(); if (rb != null) rb.isKinematic = true;
                    yield return null;
                    var T = typeof(MiniExcavator);
                    var fb = T.GetField("boom", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                    var fs = T.GetField("stick", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                    var fk = T.GetField("bucket", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                    var ap = T.GetMethod("ApplyPose", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                    float baseY = float.MaxValue;
                    foreach (var c in ex.GetComponentsInChildren<Collider>()) if (!c.isTrigger) baseY = Mathf.Min(baseY, c.bounds.min.y);
                    float low = float.MaxValue;
                    for (float b = ex.boomRange.x; b <= ex.boomRange.y; b += 2.5f)
                        for (float st = ex.stickRange.x; st <= ex.stickRange.y; st += 5f)
                        {
                            fb.SetValue(ex, b); fs.SetValue(ex, st); fk.SetValue(ex, -60f); ap.Invoke(ex, null);
                            low = Mathf.Min(low, ex.bucketTip.position.y);
                        }
                    float reach = baseY - low;
                    log.AppendLine($"INFO  90 t excavator: deepest the bucket teeth reach is {reach:0.0} m below its tracks; ground goes {site.bedrockDepth:0.#} m to bedrock on the claim, {site.offClaimDigDepth:0.#} m off it");
                    Check(reach > 5f && site.bedrockDepth >= reach, $"the 90 t can dig as deep as its arm reaches ({reach:0.0} m, bedrock at {site.bedrockDepth:0.#} m)");
                    Destroy(ex.gameObject);
                }
                // dig a deep hole on the claim
                Vector2 c2 = site.claimRect.center + new Vector2(-30f, 25f);
                Vector3 at = new Vector3(c2.x, 0f, c2.y); at.y = site.SurfaceY(at);
                float top = at.y;
                for (int i = 0; i < 400; i++)
                {
                    float sy = site.SurfaceY(at);
                    site.BladePush(at + Vector3.up * 0.2f, Vector3.forward, 2.5f, sy - 0.6f, 6f, out _);
                    if (sy < top - 11.5f) break;
                }
                float deep = top - site.SurfaceY(at);
                Check(deep > 9f, $"the claim can be dug 9+ m deep ({deep:0.0} m)");
                float g45 = 0f, g10 = 0f;
                for (int i = 0; i < 20; i++) { g45 += site.GradeAt(c2.x + i, c2.y, 4.4f); g10 += site.GradeAt(c2.x + i, c2.y, 10f); }
                Check(g10 > g45, $"the gravel gets richer toward bedrock ({g45 / 20f:0.0} g/m3 at 4.4 m, {g10 / 20f:0.0} at 10 m)");
            }

            // --- a fully unlatched dump truck empties in a few seconds
            foreach (var nm in new[] { "Single-Axle Dump", "Haul Truck" })
            {
                var pf = Prefab0(dealer, nm);
                if (pf == null) { Check(false, $"found the {nm}"); continue; }
                var t = Instantiate(pf, new Vector3(-260f, 600f, -260f), Quaternion.identity).GetComponent<DumpPickup>();
                var rb = t.GetComponent<Rigidbody>(); if (rb != null) rb.isKinematic = true;
                t.load = new MaterialLoad(t.capacity, 0f);
                t.gateSetting = 0;
                yield return null;
                float tStart = Time.time; float tiltNow = 0f;
                while (!t.load.IsEmpty && Time.time - tStart < 30f)
                {
                    tiltNow = Mathf.Min(t.maxTilt, tiltNow + t.tiltSpeed * Time.deltaTime);
                    t.SetTilt(tiltNow);
                    yield return null;
                }
                // from when it starts to pour (the box reaching the pour angle)
                float secs = Time.time - tStart - t.pourStartTilt / t.tiltSpeed;
                Check(t.load.IsEmpty && secs < 6f, $"{nm} ({t.capacity:0.#} m3), gate fully open: the load is out {secs:0.0} s after it starts to pour");
                Destroy(t.gameObject);
                for (int i = 0; i < 5; i++) yield return null;
            }

            // --- a dragged bucket reshapes unbroken ground
            {
                Vector2 c2 = site.claimRect.center + new Vector2(25f, -30f);
                Vector3 at = new Vector3(c2.x, 0f, c2.y);
                float y0 = site.SurfaceY(at);
                float oldWay = site.Spread(at + Vector3.up * 0.3f, Vector3.right, 2f, y0 - 0.3f, 0.6f, 0f);
                float moved = 0f;
                for (int i = 0; i < 40; i++) moved += site.Spread(at + Vector3.right * (i * 0.05f), Vector3.right, 2f, y0 - 0.3f, 0.6f, 1.2f / 50f);
                float y1 = site.SurfaceY(at);
                Check(oldWay < 0.001f && moved > 0.2f && y1 < y0 - 0.12f,
                    $"dragging the bucket over undug ground shaves it (before: {oldWay:0.000} m3; now {moved:0.00} m3, ground down {y0 - y1:0.00} m)");
            }
            yield break;
        }

        IEnumerator Update8Tests()
        {
            var dealer = FindFirstObjectByType<VehicleDealer>();
            // --- controller
            {
                var ins = UnityEngine.InputSystem.InputSystem.settings;
                var bg0 = ins.backgroundBehavior; var ed0 = ins.editorInputBehaviorInPlayMode;
                ins.backgroundBehavior = UnityEngine.InputSystem.InputSettings.BackgroundBehavior.IgnoreFocus;
                ins.editorInputBehaviorInPlayMode = UnityEngine.InputSystem.InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                var gp = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Gamepad>();
                gp.MakeCurrent();
                yield return null;
                void PadState(UnityEngine.InputSystem.LowLevel.GamepadState st) { UnityEngine.InputSystem.InputSystem.QueueStateEvent(gp, st); UnityEngine.InputSystem.InputSystem.Update(); }
                PadState(new UnityEngine.InputSystem.LowLevel.GamepadState { rightTrigger = 1f, leftStick = new Vector2(-0.6f, 0f) });
                log.AppendLine($"INFO  virtual pad: current {(UnityEngine.InputSystem.Gamepad.current == gp)}, enabled {gp.enabled}, RT {gp.rightTrigger.ReadValue():0.00}, L-stick {gp.leftStick.ReadValue()}");
                float thr = Controls.Axis(GameAction.DriveForward, GameAction.DriveBack), st = Controls.Axis(GameAction.SteerRight, GameAction.SteerLeft);
                Check(thr > 0.95f && st < -0.3f && st > -0.9f, $"controller: RT is the gas ({thr:0.00}), the left stick steers in proportion ({st:0.00} for 60% left)");
                PadState(new UnityEngine.InputSystem.LowLevel.GamepadState().WithButton(UnityEngine.InputSystem.LowLevel.GamepadButton.Y));
                Check(Controls.Pressed(GameAction.Tailgate), "controller: Y works the tailgate");
                PadState(new UnityEngine.InputSystem.LowLevel.GamepadState { rightStick = new Vector2(0f, -1f) });
                float boom = Controls.Axis(GameAction.BoomUp, GameAction.BoomDown);
                Controls.PadLooking();
                float boomLooking = Controls.Axis(GameAction.BoomUp, GameAction.BoomDown);
                Check(boom > 0.9f && Mathf.Abs(boomLooking) < 0.01f, $"controller: right stick back raises the boom ({boom:0.00}), not while L3 looks around with it ({boomLooking:0.00})");
                PadState(new UnityEngine.InputSystem.LowLevel.GamepadState());
                yield return null; yield return null;
                Check(Mathf.Abs(Controls.Axis(GameAction.DriveForward, GameAction.DriveBack)) < 0.01f, "controller: let go, nothing pushed");
                UnityEngine.InputSystem.InputSystem.RemoveDevice(gp);
                ins.backgroundBehavior = bg0; ins.editorInputBehaviorInPlayMode = ed0;
            }

            // --- the 25 t haul truck: back it up the wash plant's loading ramp (12.7 deg, 8 m), then steeper test ramps
            {
                var hp = Prefab0(dealer, "Haul Truck");
                Transform rampT = null;
                foreach (var tr in FindObjectsByType<Transform>(FindObjectsSortMode.None)) if (tr.name == "Ramp" && tr.parent != null && tr.parent.name == "WashPlant Loading Ramp") rampT = tr;
                Check(rampT != null, "found the wash plant's loading ramp");
                IEnumerator Run(Vector3 start, Quaternion rot, float throttle, bool old, float seconds, System.Action<float> got)
                {
                    var t = Instantiate(hp, start + Vector3.up * 1.2f, rot).GetComponent<DumpPickup>();
                    if (old) { t.lowGearBoost = 1f; t.rearLocked = false; }
                    t.load = new MaterialLoad(t.capacity, 0f);
                    for (int i = 0; i < 75; i++) yield return new WaitForFixedUpdate();
                    float y0 = t.wheels[t.wheels.Length - 1].transform.position.y;
                    t.TestDrive(throttle);
                    float best = 0f;
                    for (int i = 0; i < 50 * seconds; i++)
                    {
                        yield return new WaitForFixedUpdate();
                        // how high the last axle got (backing up: it leads the way up)
                        best = Mathf.Max(best, (throttle < 0f ? t.wheels[t.wheels.Length - 1] : t.wheels[0]).transform.position.y - y0);
                    }
                    t.TestDrive(0f);
                    got(best);
                    Destroy(t.gameObject);
                    for (int i = 0; i < 10; i++) yield return new WaitForFixedUpdate();
                }
                if (rampT != null)
                {
                    // up the slope = the ramp's +x; back up it: nose pointing down the slope, the rear axles going up first
                    Vector3 up = Vector3.ProjectOnPlane(rampT.right, Vector3.up).normalized;
                    float slant = rampT.localScale.x;
                    Vector3 bottom = rampT.position - rampT.right * slant * 0.5f;
                    Vector3 start = VehicleDealer.GroundAt(bottom - up * 7.5f);
                    Quaternion back = Quaternion.LookRotation(-up);
                    float hOld = 0f, hNew = 0f;
                    yield return Run(start, back, -1f, true, 14, h => hOld = h);
                    yield return Run(start, back, -1f, false, 14, h => hNew = h);
                    log.AppendLine($"INFO  backing the full haul truck up the wash plant ramp: its back axle got {hOld:0.00} m up before the fix, {hNew:0.00} m now (the deck is 1.8 m up)");
                    Check(hNew > 1.5f, $"the 25 t haul truck, full, backs up the wash plant ramp ({hNew:0.00} m up)");
                }
                foreach (float ang in new[] { 18f, 22f })
                {
                    Vector3 padAt = new Vector3(300f, 400f, ang * 20f);
                    var pad = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    pad.transform.position = padAt + Vector3.down * 0.5f; pad.transform.localScale = new Vector3(80f, 1f, 120f);
                    const float len = 18f;
                    float rise = len * Mathf.Sin(ang * Mathf.Deg2Rad), runL = len * Mathf.Cos(ang * Mathf.Deg2Rad);
                    var ramp = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    ramp.transform.rotation = Quaternion.Euler(-ang, 0f, 0f);
                    ramp.transform.localScale = new Vector3(6f, 0.5f, len);
                    ramp.transform.position = padAt + new Vector3(0f, rise * 0.5f, runL * 0.5f) - ramp.transform.up * 0.25f;
                    var top = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    top.transform.localScale = new Vector3(6f, rise, 16f);
                    top.transform.position = padAt + new Vector3(0f, rise * 0.5f, runL + 8f);
                    Physics.SyncTransforms();
                    float hOld = 0f, hF = 0f, hB = 0f;
                    yield return Run(padAt + new Vector3(0f, 0f, -8f), Quaternion.identity, 1f, true, 18, h => hOld = h);
                    yield return Run(padAt + new Vector3(0f, 0f, -8f), Quaternion.identity, 1f, false, 18, h => hF = h);
                    yield return Run(padAt + new Vector3(0f, 0f, -8f), Quaternion.Euler(0f, 180f, 0f), -1f, false, 18, h => hB = h);
                    log.AppendLine($"INFO  full haul truck on a {ang:0} deg slope ({rise:0.0} m up): before the fix {hOld:0.0} m; now forwards {hF:0.0} m, backing {hB:0.0} m");
                    if (ang < 20f)
                    {
                        Check(hF > rise - 0.6f, $"the full haul truck drives up an {ang:0} deg hill ({hF:0.0} of {rise:0.0} m)");
                        Check(hB > rise - 0.6f, $"and backs up it ({hB:0.0} of {rise:0.0} m)");
                    }
                    Destroy(pad); Destroy(ramp); Destroy(top);
                    yield return null;
                }
            }

            // --- the excavator's load lands where the marker points (where the open bucket's mouth will be)
            {
                Vector3 padAt = new Vector3(420f, 400f, 0f);
                var pad = GameObject.CreatePrimitive(PrimitiveType.Cube);
                pad.transform.position = padAt + Vector3.down * 0.5f; pad.transform.localScale = new Vector3(60f, 1f, 60f);
                Physics.SyncTransforms();
                var ex = Instantiate(Prefab0(dealer, "Excavator 20 t"), padAt + Vector3.up * 0.4f, Quaternion.identity).GetComponent<MiniExcavator>();
                for (int i = 0; i < 50; i++) yield return new WaitForFixedUpdate();
                ex.SetPose(35f, -80f, -130f, 0f); // carrying: boom up, bucket curled in
                yield return null;
                float aim = Mathf.Lerp(ex.dumpAngle, ex.bucketRange.y, 0.5f);
                Vector3 P = ex.DumpPoint(aim), teeth = ex.bucketTip.position;
                Vector2 Flat(Vector3 v) => new Vector2(v.x, v.z);
                log.AppendLine($"INFO  bucket curled: the teeth are {Vector2.Distance(Flat(teeth), Flat(P)):0.00} m (across the ground) from where the load will come out");
                var tk = Instantiate(Prefab0(dealer, "Single-Axle Dump Truck"), padAt + new Vector3(0f, 1f, 9f), Quaternion.Euler(0f, 90f, 0f)).GetComponent<DumpPickup>();
                yield return null;
                Transform bedV = null; foreach (var tr in tk.GetComponentsInChildren<Transform>()) if (tr.name == "BedVolume") bedV = tr;
                Vector3 bc = bedV != null ? bedV.position : tk.transform.position;
                tk.transform.position += new Vector3(P.x - bc.x, 0f, P.z - bc.z); tk.GetComponent<Rigidbody>().position = tk.transform.position;
                Physics.SyncTransforms();
                for (int i = 0; i < 50 * 2; i++) yield return new WaitForFixedUpdate();
                float load = ex.bucketCapacity;
                ex.bucketLoad = new MaterialLoad(load, 0f);
                yield return null;
                ex.SetPose(35f, -80f, aim, 0f); // open it to dump
                for (int i = 0; i < 50 * 6; i++) yield return new WaitForFixedUpdate();
                DirtGrains.FastForward();
                yield return null;
                Check(tk.load.volume > load * 0.8f, $"lined up on the marker, the excavator's dump lands in the truck ({tk.load.volume:0.00} of {load:0.00} m³ in the bed)");
                Destroy(ex.gameObject); Destroy(tk.gameObject); Destroy(pad);
                yield return null;
            }

            // --- a friend tips their dump truck: you see the dirt falling (just for show: no dirt lands twice)
            {
                Vector3 at = new Vector3(470f, 400f, 0f);
                var pad = GameObject.CreatePrimitive(PrimitiveType.Cube);
                pad.transform.position = at + Vector3.down * 0.5f; pad.transform.localScale = new Vector3(30f, 1f, 30f);
                Physics.SyncTransforms();
                var b = Instantiate(Prefab0(dealer, "Single-Axle Dump Truck"), at + Vector3.up * 0.8f, Quaternion.identity).GetComponent<DumpPickup>();
                yield return null;
                b.load = new MaterialLoad(b.capacity, 0f); b.SetTilt(50f);
                var m1 = new System.IO.MemoryStream(); b.NetWrite(new System.IO.BinaryWriter(m1));
                b.load = new MaterialLoad(b.capacity * 0.8f, 0f);
                var m2 = new System.IO.MemoryStream(); b.NetWrite(new System.IO.BinaryWriter(m2));
                b.SetNetRemote(true);
                m1.Position = 0; b.NetRead(new System.IO.BinaryReader(m1));
                int g0 = DirtGrains.Live; float poured0 = b.Poured;
                m2.Position = 0; b.NetRead(new System.IO.BinaryReader(m2));
                int most = 0;
                for (int i = 0; i < 40; i++) { yield return null; most = Mathf.Max(most, DirtGrains.Live - g0); }
                Check(most > 10 && b.Poured == poured0, $"a friend tipping their truck: dirt falls out of the tailgate on your screen ({most} clods; this copy poured {b.Poured - poured0:0.00} m³ itself)");
                Destroy(b.gameObject); Destroy(pad);
                yield return null;
            }

            // --- a friend sits in the truck: the trailer is theirs, but your machine still gets chained on it
            {
                Vector3 at = new Vector3(520f, 400f, 0f);
                var pad = GameObject.CreatePrimitive(PrimitiveType.Cube);
                pad.transform.position = at + Vector3.down * 0.5f; pad.transform.localScale = new Vector3(40f, 1f, 40f);
                Physics.SyncTransforms();
                var t = Instantiate(Prefab0(dealer, "Tilt-Deck Equipment Trailer"), at + Vector3.up * 1f, Quaternion.identity).GetComponent<Trailer>();
                for (int i = 0; i < 50 * 2; i++) yield return new WaitForFixedUpdate();
                t.NetSetRemote(true);
                var m = Instantiate(Prefab0(dealer, "Compact Track Loader"), t.deckArea.position + Vector3.up * 0.8f, t.transform.rotation).GetComponent<VehicleBase>();
                for (int i = 0; i < 50 * 4 && !t.Carries(m); i++) yield return new WaitForFixedUpdate();
                Check(t.NetRemote && t.Carries(m), $"on a trailer a friend's game runs (they're sitting in the truck), your parked machine is chained down (remote {t.NetRemote}, chained {t.Carries(m)})");
                Trailer.ReleaseCargo(m);
                Destroy(m.gameObject); Destroy(t.gameObject); Destroy(pad);
                yield return null;
            }
        }

        IEnumerator BlockTests()
        {
            var yard = FPSBase.City.BlockYard.Instance;
            var dealer = FindFirstObjectByType<VehicleDealer>();
            var pi = FindFirstObjectByType<PlayerInteractor>();
            var eco = Economy.Instance;
            var site = DigSite.Instance;
            var kinds = FPSBase.City.ConcreteBlock.Kinds;
            Check(yard != null && yard.prefabs != null && yard.prefabs.Length == kinds.Length && yard.bay != null, "the block yard is there with a prefab for every block size and a loading bay");
            if (yard == null) yield break;
            eco.SetState(500000f, eco.GoldGrams);

            // --- nothing in the bay: they're set down on the pad
            float m0 = eco.Money;
            int n0 = yard.Buy(0, 2);
            Check(n0 == 2 && (eco.Unlimited || Mathf.Abs(m0 - eco.Money - 2 * kinds[0].price) < 0.5f), $"with nothing in the bay, 2 half blocks are set down on the pad and paid for (${m0 - eco.Money:0})");

            // --- a tilt-deck trailer in the bay: they load it
            var tpf = Prefab0(dealer, "Tilt-Deck Equipment Trailer");
            var tr = Instantiate(tpf, yard.bay.position + Vector3.up * 3f, yard.bay.rotation).GetComponent<Trailer>();
            var trb = tr.GetComponent<Rigidbody>();
            trb.isKinematic = true;
            yield return null;
            Vector3 off = tr.deckArea.position - tr.transform.position; off.y = 0f;
            Vector3 at = yard.bay.position - off; at.y = VehicleDealer.GroundAt(at).y + 0.05f;
            tr.transform.SetPositionAndRotation(at, yard.bay.rotation); trb.position = at; trb.rotation = yard.bay.rotation;
            Physics.SyncTransforms();
            yield return null;
            m0 = eco.Money;
            int before = FPSBase.City.ConcreteBlock.All.Count;
            int n = yard.Buy(1, 12);
            var bought = new System.Collections.Generic.List<FPSBase.City.ConcreteBlock>();
            for (int i = before; i < FPSBase.City.ConcreteBlock.All.Count; i++) bought.Add(FPSBase.City.ConcreteBlock.All[i]);
            float room = (tr.payloadTons > 0f ? tr.payloadTons : 8f) * 1000f;
            Check(n > 0 && n * kinds[1].kg <= room + 1f && bought.Count == n, $"bought lock blocks onto the {tr.displayName}: {n} loaded ({n * kinds[1].kg / 1000f:0.0} t of {room / 1000f:0.0} t), ${m0 - eco.Money:0}");
            for (int i = 0; i < 90; i++) yield return new WaitForFixedUpdate();
            int onDeck = 0;
            foreach (var b in bought) if (b != null && b.CarrierBelow(out var d) && d.root == tr.transform.root) onDeck++;
            int chained = 0; foreach (var b in bought) if (b.ChainedTo != null) chained++;
            Check(onDeck == bought.Count && chained == bought.Count, $"they settle on the deck and are chained down by themselves ({onDeck}/{bought.Count} on it, {chained} chained)");
            {
                float want = 0f; foreach (var bb in bought) if (bb != null) want += bb.Info.kg / 1000f;
                yield return new WaitForSeconds(0.6f);
                Check(Mathf.Abs(tr.LoadTons - want) < 0.05f && tr.Loaded, $"the {tr.displayName} counts the blocks' weight ({tr.LoadTons:0.0} t on it, bought {want:0.0} t)");
            }
            if (bought.Count == 0) yield break;
            // the trailer moves: the load goes with it
            Vector3 bp = bought[0].transform.position, tp0 = tr.transform.position;
            for (int i = 0; i < 50; i++) { trb.MovePosition(tp0 + tr.transform.forward * (3f * (i + 1) / 50f)); yield return new WaitForFixedUpdate(); }
            yield return null;
            float moved = Vector3.Distance(bought[0].transform.position, bp);
            Check(Mathf.Abs(moved - 3f) < 0.2f, $"a chained block rides with the trailer ({moved:0.00} m of 3 m)");
            var opt = FindOption(bought[0], "Undo the chains on every block");
            opt?.run(pi);
            chained = 0; foreach (var b in bought) if (b.ChainedTo != null) chained++;
            Check(opt != null && chained == 0, "and unchained again");
            for (int i = 0; i < 75; i++) yield return new WaitForFixedUpdate();
            chained = 0; foreach (var b in bought) if (b.ChainedTo != null) chained++;
            Check(chained == 0, $"unchained by hand, they stay loose on the deck ({chained} chained again)");
            foreach (var b in bought) if (b != null) Destroy(b.gameObject);
            Destroy(tr.gameObject);

            // --- lifting one with the excavator's bucket chain
            var exP = Prefab0(dealer, "Excavator 20 t");
            Vector3 st = new Vector3(150f, 0f, -150f); st.y = site.SurfaceY(st);
            var ex = Instantiate(exP, st + Vector3.up * 0.4f, Quaternion.identity).GetComponent<MiniExcavator>();
            for (int i = 0; i < 100; i++) yield return new WaitForFixedUpdate();
            var chain = ex.GetComponent<BucketChain>();
            Check(chain != null, "the excavator has a bucket chain");
            if (chain == null) yield break;
            chain.Toggle();
            Check(chain.Out && chain.PaidOut < chain.Length * 0.5f, $"chain key lets the chain down: it runs out, it doesn't just appear ({chain.PaidOut:0.00} of {chain.Length:0.00} m out at first)");
            for (int i = 0; i < 200 && chain.PaidOut < chain.Length - 0.01f; i++) yield return null;
            for (int i = 0; i < 60; i++) yield return new WaitForFixedUpdate();
            Check(Mathf.Abs(chain.HookEnd.y - (chain.Shackle.y - chain.Length)) < 0.2f || chain.HookEnd.y < chain.Shackle.y - 0.5f, $"the free chain hangs down from the shackle under its own weight (hook {chain.Shackle.y - chain.HookEnd.y:0.00} m below it, {chain.Length:0.00} m of chain)");
            Vector3 hook = chain.HookEnd;
            Vector3 bpos = new Vector3(hook.x, site.SurfaceY(hook), hook.z);
            var blk = FPSBase.City.BlockYard.Spawn(1, bpos, ex.transform.rotation);
            for (int i = 0; i < 60; i++) yield return new WaitForFixedUpdate();
            float dEye = Vector3.Distance(blk.eye.position, chain.HookEnd);
            var hmk = ex.GetComponent<DumpMarker>();
            log.AppendLine($"INFO  chain out: marker in hook mode {(hmk != null && hmk.HookMode)}, green {(hmk != null && hmk.OverReceiver)} (loop {dEye:0.00} m from the hook)");
            log.AppendLine($"INFO  hook {dEye:0.00} m from the block's loop (chain {chain.Length:0.00} m, shackle {chain.Shackle.y - bpos.y:0.00} m above the ground)");
            if (chain.Nearest(0.75f) != blk)
            {
                // (the arm's rest pose may hold the hook off the ground: bring the block up to it for the test)
                blk.Body.isKinematic = true;
                blk.transform.position += chain.HookEnd - blk.eye.position;
                Physics.SyncTransforms();
                blk.Body.isKinematic = false;
            }
            // another block set on top of it: the one under is locked in, the hook (low, right by the bottom one's
            // loop) goes to the top one
            {
                var top = FPSBase.City.BlockYard.Spawn(1, blk.transform.position + blk.transform.up * blk.Size.y + Vector3.up * 0.002f, blk.transform.rotation);
                top.Body.isKinematic = true; blk.Body.isKinematic = true;
                Physics.SyncTransforms();
                yield return null;
                var pick = chain.Nearest(BucketChain.Reach);
                log.AppendLine($"INFO  hook by the bottom block's loop with one on top: bottom {Vector3.Distance(blk.eye.position, chain.HookEnd):0.00} m, top {Vector3.Distance(top.eye.position, chain.HookEnd):0.00} m from the hook; picks {(pick == top ? "the top one" : pick == blk ? "the bottom one" : "none")}");
                Check(blk.Covered() && !top.Covered() && pick != blk, $"a block with another on top can't be hooked (covered {blk.Covered()}, the hook picks {(pick == top ? "the top one" : pick == blk ? "the bottom one" : "none")})");
                Check(pick == top, "the hook low by the bottom block's loop takes the top one instead");
                BucketChain.ShowWhenEmpty = true;
                for (int i = 0; i < 3; i++) yield return null;
                Check(top.Highlighted && !blk.Highlighted && chain.Targeted == top, $"the block the hook will take is drawn green: the top one, not the one under it (top {top.Highlighted}, bottom {blk.Highlighted})");
                {
                    // (the tint really reaches what's drawn: the block's own material takes a base colour, and it's set)
                    var rr = top.GetComponentInChildren<MeshRenderer>();
                    var mpb = new MaterialPropertyBlock(); if (rr != null) rr.GetPropertyBlock(mpb);
                    bool tinted = rr != null && rr.sharedMaterial != null && rr.sharedMaterial.HasProperty("_BaseColor") && mpb.GetColor("_BaseColor").g > 0.8f && mpb.GetColor("_BaseColor").r < 0.5f;
                    Check(tinted, $"the green is on the block's own surface ({(rr != null && rr.sharedMaterial != null ? rr.sharedMaterial.shader.name : "no renderer")})");
                }
                Destroy(top.gameObject);
                yield return null;
                Physics.SyncTransforms();
                blk.Body.isKinematic = false;
                Check(!blk.Covered(), "with the top one lifted off, the bottom one can be hooked again");
                for (int i = 0; i < 3; i++) yield return null;
                Check(blk.Highlighted && chain.Targeted == blk, "with the top one gone, the bottom one turns green");
            }
            // (chained down, as on a trailer deck: the chain key takes the tie-downs off and hooks it, from the cab)
            var testDeck = new GameObject("Test Deck").transform;
            testDeck.position = blk.transform.position;
            blk.ChainTo(testDeck);
            bool wasChained = blk.ChainedTo == testDeck;
            chain.Toggle();
            Check(wasChained && chain.Held == blk && blk.ChainedTo == null && blk.transform.parent != testDeck, $"a chained-down block is unchained by itself when the chain hooks it (chained first {wasChained}, now {(blk.ChainedTo != null ? "still chained" : "free")})");
            Destroy(testDeck.gameObject);
            Check(chain.Held == blk && blk.HookedBy == chain, "chain key again with the hook by the loop hooks the block");
            for (int i = 0; i < 2; i++) yield return null;
            Check(!blk.Highlighted, "hooked, it goes back to its own colour");
            BucketChain.ShowWhenEmpty = false;
            {
                float l0 = chain.Length;
                chain.ChangeLength(-10f);
                float shortest = chain.Length;
                chain.ChangeLength(0.6f);
                Check(Mathf.Abs(shortest - chain.MinLength) < 1e-3f && chain.MinLength > 0.6f && chain.Length > shortest + 0.5f,
                    $"the chain can be taken in and let out, never shorter than {chain.MinLength:0.00} m so a block hangs clear of the bucket (was {l0:0.00}, now {chain.Length:0.00})");
                var bkt = ex.bucketPivot.Find("Tool Bucket") ? ex.bucketPivot.Find("Tool Bucket").GetComponent<Collider>() : null;
                bool hits = true; foreach (var c in blk.GetComponentsInChildren<Collider>()) foreach (var t in ex.GetComponentsInChildren<Collider>()) if (t.name.StartsWith("Tool") && Physics.GetIgnoreCollision(c, t)) hits = false;
                Check(hits, "a block on the chain collides with the bucket and the arm");
            }
            float g0 = site.SurfaceY(blk.transform.position);
            ex.TestControl(new MiniExcavator.Inputs { boom = 1f });
            for (int i = 0; i < 150; i++) yield return new WaitForFixedUpdate();
            float lift = blk.transform.position.y - g0;
            float hang = Vector3.Distance(blk.eye.position, chain.Shackle);
            Check(lift > 0.4f && hang < chain.Length + 0.2f, $"boom up lifts the block on the chain ({lift:0.00} m off the ground, {hang:0.00} m below the shackle)");
            Vector3 h0 = blk.transform.position;
            ex.TestControl(new MiniExcavator.Inputs { swing = 1f });
            for (int i = 0; i < 120; i++) yield return new WaitForFixedUpdate();
            Vector3 hv = blk.transform.position - h0; hv.y = 0f;
            Check(hv.magnitude > 1f, $"it swings round with the house ({hv.magnitude:0.0} m)");
            ex.TestControl(new MiniExcavator.Inputs { boom = -1f });
            for (int i = 0; i < 200; i++) { yield return new WaitForFixedUpdate(); if (blk.transform.position.y - site.SurfaceY(blk.transform.position) < 0.08f) break; }
            ex.TestControl(new MiniExcavator.Inputs());
            chain.Toggle();
            Check(chain.Held == null && blk.HookedBy == null, "chain key lets it go");
            // lift the bucket clear (the block may have come down on it)
            ex.TestControl(new MiniExcavator.Inputs { boom = 1f });
            for (int i = 0; i < 60; i++) yield return new WaitForFixedUpdate();
            ex.TestControl(new MiniExcavator.Inputs());
            for (int i = 0; i < 150; i++) yield return new WaitForFixedUpdate();
            {
                string under = "";
                foreach (var hh in Physics.RaycastAll(blk.transform.position + Vector3.up * 0.3f, Vector3.down, 1.5f, ~0, QueryTriggerInteraction.Ignore))
                    if (!hh.collider.transform.IsChildOf(blk.transform)) under += $" {hh.collider.name}@{hh.distance - 0.3f:0.00}";
                var hb = blk.Size * 0.5f + Vector3.one * 0.05f;
                foreach (var oc in Physics.OverlapBox(blk.transform.position + blk.transform.up * (blk.Size.y * 0.5f), hb, blk.transform.rotation, ~0, QueryTriggerInteraction.Ignore))
                    if (!oc.transform.IsChildOf(blk.transform)) under += $" touching {oc.name}({(oc.attachedRigidbody != null ? oc.attachedRigidbody.name + (oc.attachedRigidbody.isKinematic ? " kin" : "") : "static")})";
                under += $" up {blk.transform.up.y:0.00} last touch {FPSBase.City.ConcreteBlock.LastTouch}";
                log.AppendLine($"INFO  let go block: under it{under}; pinned {blk.Pinned}, kinematic {blk.Body.isKinematic}, speed {blk.Body.linearVelocity.magnitude:0.00}, surface {site.SurfaceY(blk.transform.position):0.00}, y {blk.transform.position.y:0.00}");
            }
            Check(blk.Registered, $"set down on the dig ground, it holds the ground it stands on ({(blk.Registered ? "yes" : "no")}, {blk.transform.position.y - site.SurfaceY(blk.transform.position):0.00} m up)");
            // knocked with the bucket (boom down on it and swung back and forth through it): it doesn't budge
            {
                Vector3 bp0 = blk.transform.position; Quaternion br0 = blk.transform.rotation;
                int sh0 = FPSBase.City.ConcreteBlock.Shoves;
                ex.TestControl(new MiniExcavator.Inputs { boom = -1f });
                for (int i = 0; i < 40; i++) yield return new WaitForFixedUpdate();
                foreach (float sw in new[] { -1f, 1f, -1f })
                {
                    ex.TestControl(new MiniExcavator.Inputs { swing = sw, boom = -0.3f });
                    for (int i = 0; i < 70; i++) yield return new WaitForFixedUpdate();
                }
                ex.TestControl(new MiniExcavator.Inputs { boom = 1f });
                for (int i = 0; i < 60; i++) yield return new WaitForFixedUpdate();
                ex.TestControl(new MiniExcavator.Inputs());
                float bm = Vector3.Distance(bp0, blk.transform.position), ba = Quaternion.Angle(br0, blk.transform.rotation);
                int bumps = FPSBase.City.ConcreteBlock.Shoves - sh0;
                log.AppendLine($"INFO  bucket knocked into the set-down block {bumps} times: moved {bm:0.000} m, turned {ba:0.0}°");
                Check(!blk.Locked && (bumps == 0 || bm > 0.02f || ba > 0.5f), $"set down on its own (not against another block), it's loose: the bucket knocking into it shoves it ({bumps} knocks, moved {bm:0.000} m, turned {ba:0.0}°, locked {blk.Locked})");
            }
            ex.TestControl(null);
            Destroy(blk.gameObject); Destroy(ex.gameObject);

            // --- a wall of blocks holds back dirt piled behind it
            Vector3 w = new Vector3(120f, 0f, -120f);
            float bestSl = float.MaxValue; Vector3 bestW = w;
            for (float ox = -20f; ox <= 20f; ox += 5f)
                for (float oz = -20f; oz <= 20f; oz += 5f)
                {
                    Vector3 c = w + new Vector3(ox, 0f, oz); float y0 = site.OriginalY(c), sl = 0f;
                    if (!site.Contains(c) || !site.Contains(c + new Vector3(12f, 0f, 0f))) continue;
                    for (float a = -4f; a <= 4f; a += 1f)
                    {
                        sl = Mathf.Max(sl, Mathf.Abs(site.OriginalY(c + new Vector3(a, 0f, 0f)) - y0));
                        sl = Mathf.Max(sl, Mathf.Abs(site.OriginalY(c + new Vector3(0f, 0f, a)) - y0));
                        sl = Mathf.Max(sl, Mathf.Abs(site.OriginalY(c + new Vector3(a + 8f, 0f, 0f)) - site.OriginalY(c + new Vector3(8f, 0f, 0f))));
                    }
                    if (sl < bestSl) { bestSl = sl; bestW = c; }
                }
            w = bestW;
            var wall = new System.Collections.Generic.List<FPSBase.City.ConcreteBlock>();
            for (int i = -2; i <= 2; i++)
            {
                Vector3 p = w + new Vector3(0f, 0f, i * 1.24f); p.y = site.SurfaceY(p) + 0.02f;
                wall.Add(FPSBase.City.BlockYard.Spawn(1, p, Quaternion.identity));
            }
            for (int i = 0; i < 90; i++) yield return new WaitForFixedUpdate();
            int held = 0; foreach (var b in wall) if (b.Registered) held++;
            Check(held == wall.Count, $"a row of 5 lock blocks stands on the ground as a wall ({held}/5 holding, ground within {bestSl:0.00} m)");
            Vector3 ctl = w + new Vector3(8f, 0f, 0f);
            float far0 = site.SurfaceY(w + new Vector3(-0.8f, 0f, 0f)), ctl0 = site.SurfaceY(ctl + new Vector3(-1.8f, 0f, 0f));
            for (int i = 0; i < 12; i++)
            {
                Vector3 a = w + new Vector3(1.0f, 0f, 0f), c = ctl;
                site.Deposit(new Vector3(a.x, site.SurfaceY(a), a.z), MaterialLoad.Mix(0.35f, 0f, 0f, 0f, 0f), 0.5f);
                site.Deposit(new Vector3(c.x, site.SurfaceY(c), c.z), MaterialLoad.Mix(0.35f, 0f, 0f, 0f, 0f), 0.5f);
                for (int f = 0; f < 15; f++) yield return null;
            }
            for (int f = 0; f < 240; f++) yield return null;
            float farRise = site.SurfaceY(w + new Vector3(-0.8f, 0f, 0f)) - far0, ctlRise = site.SurfaceY(ctl + new Vector3(-1.8f, 0f, 0f)) - ctl0;
            float back = site.SurfaceY(w + new Vector3(0.45f, 0f, 0f)) - site.OriginalY(w + new Vector3(0.45f, 0f, 0f));
            Check(farRise < 0.02f && ctlRise > farRise + 0.03f, $"dirt piled against the wall stays behind it: {farRise * 100f:0} cm came through, {ctlRise * 100f:0} cm with no wall; {back:0.00} m deep against its back");
            foreach (var b in wall) if (b != null) Destroy(b.gameObject);
            yield return null;
        }

        static GameObject Prefab0(VehicleDealer dealer, string n) { foreach (var l in dealer.listings) if (l.name.Contains(n)) return l.prefab; return null; }

        IEnumerator SkidCarryTests()
        {
            var site = DigSite.Instance;
            var dealer = FindFirstObjectByType<VehicleDealer>();
            int k = 0;
            foreach (var l in dealer.listings)
            {
                if (l.prefab == null) continue;
                var fl0 = l.prefab.GetComponent<FrontLoader>();
                if (fl0 == null || !fl0.skidSteer) continue;
                Vector3 st = new Vector3(40f + k * 16f, 0f, -130f); st.y = site.SurfaceY(st); k++;
                var fl = Instantiate(l.prefab, st + Vector3.up * 0.4f, Quaternion.identity).GetComponent<FrontLoader>();
                var frb = fl.GetComponent<Rigidbody>(); frb.isKinematic = false;
                fl.SetPose(Mathf.Lerp(fl.armRange.x, fl.armRange.y, 0.2f), fl.tiltRange.x); // carry: low and curled right back
                fl.bucketLoad = MaterialLoad.Mix(fl.bucketCapacity, 0f, 0f, 0f, 0f);
                var ccb = fl.GetComponent<ClumpContainer>();
                for (int i = 0; i < 60; i++) yield return new WaitForFixedUpdate();
                float full = fl.bucketLoad.volume;
                log.AppendLine($"INFO  {fl.displayName} carry: capacity {fl.bucketCapacity:0.00}, after settling {full:0.00} (spilled {(ccb != null ? ccb.Spilled : 0f):0.00}), mouth up {(ccb != null ? ccb.MouthUp : 0f):0.00}, box half {(ccb != null ? ccb.Half : Vector3.zero)}, clumps {(ccb != null ? ccb.Count : 0)}, arm {fl.Arm:0}");
                float[] th = { 0.8f, -0.8f, 1f, 0f };
                float[] secs = { 3f, 1.5f, 2f, 1.5f };
                for (int s = 0; s < th.Length; s++)
                {
                    fl.TestDrive(th[s]);
                    for (int i = 0; i < 50 * secs[s]; i++) yield return new WaitForFixedUpdate();
                }
                fl.TestDrive(0f);
                float lost = (full - fl.bucketLoad.volume) / Mathf.Max(1e-4f, full);
                Check(full > fl.bucketCapacity * 0.85f && lost < 0.12f, $"{fl.displayName} carries a full bucket ({full:0.00} m³) through a start, a hard reverse and a stop, losing {lost * 100f:0}%");
                if (k == 1 && ccb != null)
                {
                    // dumped from a little way up: it pours out along the whole edge, not in one stream from the middle
                    for (int i = 0; i < 40; i++) yield return new WaitForFixedUpdate();
                    frb.isKinematic = true;
                    fl.SetPose(Mathf.Lerp(fl.armRange.x, fl.armRange.y, 0.35f), fl.tiltRange.x);
                    fl.bucketLoad = MaterialLoad.Mix(fl.bucketCapacity, 0f, 0f, 0f, 0f);
                    Physics.SyncTransforms();
                    for (int i = 0; i < 10; i++) yield return null;
                    Vector3 lip = fl.bucketTip.position, side = fl.bucketLoadVisual.parent.right; side.y = 0f; side.Normalize();
                    Vector3 fwd = fl.transform.forward; fwd.y = 0f; fwd.Normalize();
                    float bw = ccb.Half.x * 2f, c = site.Cell;
                    var before = new System.Collections.Generic.Dictionary<Vector2Int, float>();
                    for (int a = -24; a <= 24; a++) for (int b = -4; b <= 20; b++)
                        { Vector3 p = lip + side * (a * c) + fwd * (b * c); before[new Vector2Int(a, b)] = site.SurfaceY(p); }
                    fl.SetPose(fl.Arm, fl.tiltRange.y);
                    for (float t = 0f; t < 5f; t += Time.deltaTime) { fl.SetPose(fl.Arm, fl.tiltRange.y); yield return null; }
                    float lo = 99f, hi = -99f, landed = 0f;
                    foreach (var kv in before)
                    {
                        Vector3 p = lip + side * (kv.Key.x * c) + fwd * (kv.Key.y * c);
                        float rise = site.SurfaceY(p) - kv.Value;
                        if (rise < 0.01f) continue;
                        landed += rise * c * c;
                        lo = Mathf.Min(lo, kv.Key.x * c); hi = Mathf.Max(hi, kv.Key.x * c);
                    }
                    float width = hi - lo;
                    log.AppendLine($"INFO  {fl.displayName} dump: {landed:0.00} m³ landed in front, {width:0.00} m wide (bucket {bw:0.00} m), {fl.bucketLoad.volume:0.00} m³ left in the bucket");
                    Check(width > bw * 1.3f,$"{fl.displayName}: a dumped bucket pours along its whole edge ({width:0.00} m wide from a {bw:0.00} m bucket)");
                }
                Destroy(fl.gameObject);
                yield return null;
            }
            Check(k >= 3, $"all the skid steers were tried ({k})");

            // a bucket at 16 deg (the HUD calls it flat) pushed into a heap, the machine stalled against it: it fills
            {
                var pf = Prefab0(dealer, "Wheeled Skid Steer");
                Vector3 hc = new Vector3(40f, 0f, -170f); hc.y = site.SurfaceY(hc);
                for (int k2 = 0; k2 < 10; k2++)
                {
                    for (int bx = -4; bx <= 4; bx++)
                        for (int bz = -4; bz <= 4; bz++)
                        {
                            if (Mathf.Sqrt(bx * bx + bz * bz) > 4.5f - k2 * 0.4f) continue;
                            Vector3 at = hc + new Vector3(bx * 0.6f, 0f, bz * 0.6f);
                            site.Deposit(new Vector3(at.x, site.SurfaceY(at), at.z), MaterialLoad.Mix(0.1f, 0f, 0f, 0f, 0f));
                        }
                    site.Relax(20000);
                }
                var fl = Instantiate(pf, Vector3.down * 300f, Quaternion.identity).GetComponent<FrontLoader>();
                var frb = fl.GetComponent<Rigidbody>(); frb.isKinematic = true;
                fl.SetPose(fl.armRange.x, 16f);
                float reach = Vector3.Dot(fl.bucketTip.position - fl.transform.position, fl.transform.forward);
                // bucket lip just into the toe of the heap, and stopped there (speed 0, throttle on)
                Vector3 pos = hc - Vector3.forward * (reach + 2.2f);
                pos.y = site.SurfaceY(pos); fl.transform.position = pos;
                Physics.SyncTransforms();
                fl.TestDrive(1f);
                float dt = 0.02f;
                for (int i = 0; i < 100 && !site.IsUnderground(fl.bucketTip.position + Vector3.up * 0.12f); i++) { fl.transform.position += Vector3.forward * 0.03f; Physics.SyncTransforms(); }
                for (int i = 0; i < 150; i++) fl.Work(0.6f, 0f, dt); // what the drive passes in when the throttle's on and the pile has stopped it
                Check(fl.bucketLoad.volume > fl.bucketCapacity * 0.5f, $"{fl.displayName}: bucket at 16° shoved into a pile fills ({fl.bucketLoad.volume:0.00} of {fl.bucketCapacity:0.00} m³)");

                // tipped down (past the dump angle) and driven into unbroken ground: the edge cuts in and the dirt
                // stays in the bucket while it's cutting; lifted out still tipped, it pours
                fl.bucketLoad = default;
                fl.SetPose(fl.armRange.x, fl.dumpAngle + 10f);
                Vector3 fresh = new Vector3(70f, 0f, -170f);
                Vector3 tipOff = fl.bucketTip.position - fl.transform.position;
                Vector3 fp = fresh - tipOff; fp.y = site.SurfaceY(fp); // (standing on the ground, arms right down)
                fl.transform.position = fp; Physics.SyncTransforms();
                float tipDepth = site.SurfaceY(fl.bucketTip.position) - fl.bucketTip.position.y;
                for (int i = 0; i < 300; i++) { fl.transform.position += Vector3.forward * 0.01f; Physics.SyncTransforms(); fl.Work(0.5f, 0f, dt); }
                log.AppendLine($"INFO  {fl.displayName}: tipped down to {fl.Tilt:0}° with the arms down, the edge is {tipDepth * 100f:0} cm into the ground");
                float cut = fl.bucketLoad.volume;
                Check(cut > fl.bucketCapacity * 0.25f, $"{fl.displayName}: bucket tipped down ({fl.Tilt:0}°) and driven into the ground cuts in and keeps the dirt ({cut:0.00} of {fl.bucketCapacity:0.00} m³)");
                fl.transform.position += Vector3.up * 1.5f; Physics.SyncTransforms();
                for (int i = 0; i < 90; i++) { fl.Work(0f, 0f, Time.deltaTime); yield return null; }
                Check(fl.bucketLoad.volume < cut * 0.7f, $"{fl.displayName}: lifted out still tipped down, it pours ({cut:0.00} to {fl.bucketLoad.volume:0.00} m³)");
                Destroy(fl.gameObject);
                yield return null;
            }
        }

        /// <summary>
        /// The two equipment trailers behind the GMT400: the 7 t bumper-pull tilts its deck down to the ground, a skid
        /// steer drives on, the deck levels and it's chained; the 10 t gooseneck goes on the ball fitted in the bed,
        /// lowers its ramps, a track loader drives up them and is chained. Both haul their load away. Only the skid
        /// steers and the 5 t excavator are carried.
        /// </summary>
        IEnumerator EquipTrailerTests()
        {
            var dealer = FindFirstObjectByType<VehicleDealer>();
            var pi = FindFirstObjectByType<PlayerInteractor>();
            GameObject Prefab(string nm) { foreach (var l in dealer.listings) if (l.name.Contains(nm)) return l.prefab; return null; }
            var pkPrefab = Prefab("GMT400");
            var tiltPrefab = Prefab("Tilt-Deck Equipment Trailer"); var goosePrefab = Prefab("Gooseneck Equipment Trailer");
            if (pkPrefab == null || tiltPrefab == null || goosePrefab == null) { Check(false, "the pickup and both equipment trailers are on sale"); yield break; }

            // who rides: the 3 skid steers and the 5 t excavator; not the mini excavator or the big machines
            {
                var tr = tiltPrefab.GetComponent<Trailer>();
                string ok = "", bad = "";
                foreach (var n in new[] { "Stand-On Mini Track Loader", "Wheeled Skid Steer", "Compact Track Loader", "Compact Excavator 5 t" })
                { var p = Prefab(n); if (p == null || !tr.CanCarry(p.GetComponent<VehicleBase>())) bad += n + "; "; else ok += n + "; "; }
                foreach (var n in new[] { "Mini Excavator", "Excavator 20 t", "Medium Dozer" })
                { var p = Prefab(n); if (p != null && tr.CanCarry(p.GetComponent<VehicleBase>())) bad += "(should refuse) " + n + "; "; }
                Check(bad == "", $"the equipment trailers take the skid steers and the 5 t excavator, and nothing else ({ok}{bad})");
            }

            for (int which = 0; which < 2; which++)
            {
                bool goose = which == 1;
                Vector3 padAt = new Vector3(150f, 400f, goose ? 250f : -250f);
                var pad = GameObject.CreatePrimitive(PrimitiveType.Cube);
                pad.name = "Test pad"; pad.transform.position = padAt + Vector3.down * 0.5f; pad.transform.localScale = new Vector3(40f, 1f, 400f); // (long: towing briskly covers ground)
                Physics.SyncTransforms();
                var pk = Instantiate(pkPrefab, padAt + new Vector3(0f, 1.2f, 30f), Quaternion.identity).GetComponent<DumpPickup>();
                var prb = pk.GetComponent<Rigidbody>();
                yield return null;
                for (int i = 0; i < 50; i++) yield return new WaitForFixedUpdate();
                pk.SetDrive(DumpPickup.DriveMode.FourHigh, false);
                Hitch hitch = null;
                if (goose)
                {
                    var fit = FindOption(pk, "Fit the gooseneck ball");
                    Check(fit != null && fit.enabled, "the pickup's menu offers to fit the gooseneck ball (box empty and down)");
                    fit?.run(pi);
                    Check(pk.GooseneckFitted && !pk.AcceptsAt(pk.bedVolume != null ? pk.bedVolume.transform.TransformPoint(pk.bedVolume.center) : pk.transform.position), "ball fitted: the dump box is locked and takes no dirt");
                    foreach (var h in pk.GetComponentsInChildren<Hitch>()) if (h.type == HitchType.Gooseneck) hitch = h;
                }
                else foreach (var h in pk.GetComponentsInChildren<Hitch>()) if (h.type == HitchType.Pintle) hitch = h;
                if (hitch == null) { Check(false, $"the pickup has a {(goose ? "gooseneck ball" : "pintle hook")}"); Destroy(pk.gameObject); Destroy(pad); continue; }
                var trl = Instantiate(goose ? goosePrefab : tiltPrefab, pk.transform.position - Vector3.forward * 8f, Quaternion.identity).GetComponent<Trailer>();
                yield return null;
                trl.transform.position += hitch.transform.position - trl.couplerPoint.position;
                trl.Body.position = trl.transform.position;
                Physics.SyncTransforms();
                trl.Couple(hitch, true);
                Check(trl.Hitched == hitch, $"the {trl.displayName} hitches to the pickup's {(goose ? "gooseneck ball" : "pintle hook")}");
                for (int i = 0; i < 50 * 2; i++) yield return new WaitForFixedUpdate();
                float pitch = Mathf.Abs(Mathf.DeltaAngle(0f, trl.transform.eulerAngles.x));
                log.AppendLine($"INFO  {trl.displayName}: hitched pitch {pitch:0.0} deg, deck {trl.deckArea.position.y - padAt.y:0.00} m up, pickup pitch {Mathf.DeltaAngle(0f, pk.transform.eulerAngles.x):0.0}");
                Check(pitch < 3f, $"hitched and parked, the {trl.displayName} sits level ({pitch:0.0} deg)");
                if (goose) Check(!pk.SetGooseneck(false), "the ball can't come out with the trailer on it");

                // get the deck ready to load
                Vector3 rearEnd() => trl.deckArea.position - trl.deckArea.forward * trl.deckSize.y * 0.5f;
                if (goose)
                {
                    var o = FindOption(trl, "Lower the loading ramps");
                    Check(o != null && o.enabled, "the gooseneck's menu offers to lower the ramps");
                    o?.run(pi);
                    for (int i = 0; i < 50 * 4; i++) yield return new WaitForFixedUpdate();
                    float tipMax = 0f;
                    foreach (var r in trl.ramps) tipMax = Mathf.Max(tipMax, r.TransformPoint(Vector3.up * 2.4f).y - padAt.y);
                    Check(trl.RampsDown > 0.99f && tipMax < 0.2f, $"ramps down: their ends rest on the ground ({tipMax:0.00} m up)");
                }
                else
                {
                    var o = FindOption(trl, "Tilt the deck down");
                    Check(o != null && o.enabled, "the tilt trailer's menu offers to tilt the deck");
                    o?.run(pi);
                    for (int i = 0; i < 50 * 5; i++) yield return new WaitForFixedUpdate();
                    float rearY = rearEnd().y - padAt.y;
                    Check(trl.DeckTilt > trl.tiltMax - 0.1f && rearY < 0.25f, $"deck tilted {trl.DeckTilt:0.0} deg: its back edge is down at the ground ({rearY:0.00} m up)");
                }
                yield return ShotAt(trl.transform.position + trl.transform.right * 7f + Vector3.up * 2.5f - trl.transform.forward * 5f, rearEnd(),
                    goose ? "Screenshots/equip_goose_ramps.png" : "Screenshots/equip_tilt_down.png");

                // drive a machine on over the back
                var mPrefab = Prefab(goose ? "Compact Track Loader" : "Wheeled Skid Steer");
                var m = Instantiate(mPrefab, Vector3.down * 400f, Quaternion.identity).GetComponent<EarthmoverBase>();
                Vector3 start = rearEnd() - trl.transform.forward * 3.2f; start.y = padAt.y + 0.3f;
                m.transform.SetPositionAndRotation(start, Quaternion.LookRotation(trl.transform.forward));
                if (m is FrontLoader carry)
                {
                    float baseY = start.y - 0.3f, a = carry.armRange.x;
                    for (; a < carry.armRange.y; a += 1f) { carry.SetPose(a, 30f); if (carry.bucketTip != null && carry.bucketTip.position.y > baseY + 0.6f) break; }
                }
                var mrb = m.GetComponent<Rigidbody>(); mrb.isKinematic = false; mrb.position = m.transform.position; mrb.rotation = m.transform.rotation;
                Physics.SyncTransforms();
                for (int i = 0; i < 50; i++) yield return new WaitForFixedUpdate();
                m.TestDrive(0.6f);
                for (int i = 0; i < 50 * 14; i++)
                {
                    yield return new WaitForFixedUpdate();
                    Vector3 l = trl.deckArea.InverseTransformPoint(m.transform.position);
                    if (i % 50 == 0) log.AppendLine($"INFO  {m.displayName} loading t {i / 50}: deck-local {l} vel {mrb.linearVelocity.magnitude:0.00}");
                    if (l.z > -0.2f) break;
                }
                m.TestDrive(0f);
                for (int i = 0; i < 50 * 2; i++) yield return new WaitForFixedUpdate();
                if (goose) { FindOption(trl, "Fold the ramps up")?.run(pi); }
                else
                {
                    Check(FindOption(trl, "Level the deck") is InteractOption lv && lv.enabled, "loaded: the menu offers to level the deck");
                    FindOption(trl, "Level the deck")?.run(pi);
                }
                for (int i = 0; i < 50 * 5; i++) yield return new WaitForFixedUpdate();
                Vector3 onDeck = trl.deckArea.InverseTransformPoint(m.transform.position);
                Check(trl.Carries(m) && Mathf.Abs(onDeck.y) < 0.45f && trl.DeckTilt < 0.1f,
                    $"the {m.displayName} drives on and is chained down (deck-local {onDeck.x:0.0}, {onDeck.y:0.00}, {onDeck.z:0.0}; tilt {trl.DeckTilt:0.0}, ramps {trl.RampsDown:0.0})");
                if (!goose)
                {
                    var td = FindOption(trl, "Tilt the deck down");
                    Check(td != null && td.enabled, "with a machine chained on, the menu still offers to tilt the deck");
                    td?.run(pi);
                    for (int i = 0; i < 50 * 5; i++) yield return new WaitForFixedUpdate();
                    float mPitch = Mathf.Abs(Mathf.DeltaAngle(0f, m.transform.eulerAngles.x));
                    Vector3 onTilted = trl.deckArea.InverseTransformPoint(m.transform.position);
                    Check(trl.DeckTilt > trl.tiltMax - 0.5f && trl.Carries(m) && Mathf.Abs(mPitch - trl.DeckTilt) < 3f && Vector3.Distance(onTilted, onDeck) < 0.1f,
                        $"tilted with the machine chained on: it tilts with the deck ({mPitch:0.0} vs {trl.DeckTilt:0.0} deg) and stays put on it");
                    FindOption(trl, "Level the deck")?.run(pi);
                    for (int i = 0; i < 50 * 5; i++) yield return new WaitForFixedUpdate();
                    Check(trl.DeckTilt < 0.1f && trl.Carries(m), "levelled again, still chained");
                }

                // haul it
                Vector3 c0 = m.transform.position;
                pk.TestDrive(0.6f);
                for (int i = 0; i < 50 * 7; i++) yield return new WaitForFixedUpdate();
                {
                    // let off the gas: it coasts, the trailer brakes stay off
                    float vC0 = Vector3.Dot(prb.linearVelocity, pk.transform.forward), trBrake = 0f;
                    pk.TestCoast();
                    for (int i = 0; i < 50 * 2; i++)
                    {
                        yield return new WaitForFixedUpdate(); trBrake = Mathf.Max(trBrake, trl.BrakeLevel);
                        if (i % 10 == 0) log.AppendLine($"INFO  coast t {i / 50f:0.0}: {Vector3.Dot(prb.linearVelocity, pk.transform.forward) * 3.6f:0.0} km/h, trailer {Vector3.Dot(trl.Body.linearVelocity, trl.transform.forward) * 3.6f:0.0} km/h brakes {trl.BrakeLevel * 100f:0}%, pedal {pk.BrakePedal}, truck wheel brake {pk.wheels[0].brakeTorque:0}/{pk.wheels[2].brakeTorque:0}, trailer wheel brake {trl.wheels[0].brakeTorque:0}, pk at {pk.transform.position - padAt}, tilt {trl.DeckTilt:0.0}, trl euler {trl.transform.eulerAngles}, m kin {m.GetComponent<Rigidbody>().isKinematic} parent {(m.transform.parent != null ? m.transform.parent.name : "-")}, touching {Touching(trl.gameObject, pad)} / truck {Touching(pk.gameObject, pad)}, rpm truck {WheelInfo(pk.wheels)} trailer {WheelInfo(trl.wheels)}");
                    }
                    float vC1 = Vector3.Dot(prb.linearVelocity, pk.transform.forward);
                    float decel = (vC0 - vC1) / 2f;
                    Check(vC0 > 3f && decel < 1.3f && trBrake < 0.05f, $"letting off the gas it coasts ({vC0 * 3.6f:0} to {vC1 * 3.6f:0} km/h in 2 s, {decel:0.00} m/s²), trailer brakes off ({trBrake * 100f:0}%)");
                    pk.TestDrive(0.6f);
                    for (int i = 0; i < 50; i++) yield return new WaitForFixedUpdate();
                }
                pk.TestDrive(-1f);
                for (int i = 0; i < 50 * 4 && prb.linearVelocity.magnitude > 0.3f; i++) yield return new WaitForFixedUpdate();
                pk.TestDrive(0f);
                for (int i = 0; i < 50 * 2; i++) yield return new WaitForFixedUpdate();
                Vector3 still = trl.deckArea.InverseTransformPoint(m.transform.position);
                float hitchAng = Mathf.Abs(Mathf.DeltaAngle(pk.transform.eulerAngles.y, trl.transform.eulerAngles.y));
                Check(Vector3.Distance(m.transform.position, c0) > 8f && trl.Carries(m) && Mathf.Abs(still.z - onDeck.z) < 0.2f && hitchAng < 10f,
                    $"the pickup hauls the {m.displayName} away and stops ({Vector3.Distance(m.transform.position, c0):0.0} m, slid {Mathf.Abs(still.z - onDeck.z):0.00} m, hitch {hitchAng:0} deg, load {trl.CargoTons:0.0} t of {trl.payloadTons:0.0})");
                yield return ShotAt(trl.transform.position + trl.transform.right * 8f + Vector3.up * 3.5f + trl.transform.forward * 3f, trl.deckArea.position,
                    goose ? "Screenshots/equip_goose_loaded.png" : "Screenshots/equip_tilt_loaded.png");
                Trailer.ReleaseCargo(m);
                Destroy(m.gameObject);

                if (!goose)
                {
                    // the 5 t excavator chained on: pulls away on the flat in 2WD (no 4-low needed)
                    var exP = Prefab("Compact Excavator 5 t");
                    var ex = Instantiate(exP, trl.deckArea.position + trl.deckArea.up * 0.3f, trl.transform.rotation).GetComponent<VehicleBase>();
                    var exrb = ex.GetComponent<Rigidbody>(); exrb.isKinematic = false;
                    for (int i = 0; i < 50 * 3 && !trl.Carries(ex); i++) yield return new WaitForFixedUpdate();
                    Check(trl.Carries(ex), $"the {ex.displayName} is chained on the tilt trailer");
                    pk.SetDrive(DumpPickup.DriveMode.TwoHigh, false);
                    for (int i = 0; i < 50; i++) yield return new WaitForFixedUpdate();
                    Vector3 s0 = pk.transform.position;
                    pk.TestDrive(1f);
                    float v5 = 0f;
                    for (int i = 0; i < 50 * 8; i++) { yield return new WaitForFixedUpdate(); if (i == 50 * 5) v5 = Vector3.Dot(prb.linearVelocity, pk.transform.forward); }
                    float v8 = Vector3.Dot(prb.linearVelocity, pk.transform.forward);
                    pk.TestDrive(-1f);
                    for (int i = 0; i < 50 * 6 && prb.linearVelocity.magnitude > 0.3f; i++) yield return new WaitForFixedUpdate();
                    pk.TestDrive(0f);
                    log.AppendLine($"INFO  2WD with the 5 t excavator on: {v5 * 3.6f:0} km/h after 5 s, {v8 * 3.6f:0} after 8 s, {Vector3.Distance(pk.transform.position, s0):0} m; trailer {trl.CargoTons:0.0} t on, rig {(prb.mass + trl.Body.mass) / 1000f:0.0} t");
                    Check(v5 > 4.2f && v8 > 6f, $"2WD on the flat pulls the 5 t excavator on the tilt trailer briskly ({v5 * 3.6f:0} km/h after 5 s, {v8 * 3.6f:0} after 8 s)");
                    Trailer.ReleaseCargo(ex);
                    Destroy(ex.gameObject);

                    // tip the trailer over hitched, reposition the truck: the trailer comes back upright behind it
                    trl.transform.rotation = Quaternion.AngleAxis(70f, trl.transform.forward) * trl.transform.rotation;
                    trl.Body.rotation = trl.transform.rotation;
                    Physics.SyncTransforms();
                    for (int i = 0; i < 10; i++) yield return new WaitForFixedUpdate();
                    pk.Reposition();
                    for (int i = 0; i < 50 * 2; i++) yield return new WaitForFixedUpdate();
                    log.AppendLine($"INFO    reposition spot: truck at {pk.transform.position}, ground there leans {Vector3.Angle(Vector3.up, Physics.Raycast(pk.transform.position + Vector3.up * 3f, Vector3.down, out RaycastHit rh, 10f) ? rh.normal : Vector3.up):0} deg, trailer roll vs world {Vector3.Angle(trl.transform.up, Vector3.up):0}, truck {Vector3.Angle(pk.transform.up, Vector3.up):0}");
                    float roll = Vector3.Angle(trl.transform.up, pk.transform.up); // (the reposition spot may be on a slope: upright with the truck)
                    log.AppendLine($"INFO  after reposition: trailer euler {trl.transform.eulerAngles}, truck euler {pk.transform.eulerAngles}, trailer y {trl.transform.position.y - padAt.y:0.00}, truck y {pk.transform.position.y - padAt.y:0.00}");
                    float gapH = Vector3.Distance(trl.couplerPoint.position, hitch.transform.position);
                    Check(roll < 8f && trl.Hitched == hitch && gapH < 0.4f, $"reposition the truck: its trailer comes back upright behind it ({roll:0} deg off the truck's upright, coupler {gapH:0.00} m from the hitch)");
                }
                Destroy(trl.gameObject); Destroy(pk.gameObject); Destroy(pad);
                yield return null;
            }

            // a bowser tipped on its side stays put (it used to glide along on its side)
            {
                Vector3 padAt = new Vector3(150f, 400f, 0f);
                var pad = GameObject.CreatePrimitive(PrimitiveType.Cube);
                pad.name = "Test pad"; pad.transform.position = padAt + Vector3.down * 0.5f; pad.transform.localScale = new Vector3(40f, 1f, 40f);
                Physics.SyncTransforms();
                var bw = Instantiate(Prefab("Fuel Bowser"), padAt + Vector3.up * 1.6f, Quaternion.Euler(0f, 0f, 90f)).GetComponent<Trailer>();
                for (int i = 0; i < 50 * 2; i++) yield return new WaitForFixedUpdate();
                Vector3 b0 = bw.transform.position;
                for (int i = 0; i < 50 * 5; i++) yield return new WaitForFixedUpdate();
                float glide = Vector3.ProjectOnPlane(bw.transform.position - b0, Vector3.up).magnitude;
                Check(bw.Tipped && glide < 0.2f, $"a bowser tipped on its side stays put ({glide:0.00} m in 5 s)");
                var up = FindOption(bw, "Set it back upright");
                Check(up != null, "a tipped trailer's menu offers to set it back upright");
                up?.run(pi);
                for (int i = 0; i < 50 * 2; i++) yield return new WaitForFixedUpdate();
                Check(!bw.Tipped && Vector3.Angle(bw.transform.up, Vector3.up) < 8f, $"set back upright ({Vector3.Angle(bw.transform.up, Vector3.up):0} deg)");
                Destroy(bw.gameObject); Destroy(pad);
                yield return null;
            }

            var gb = FindFirstObjectByType<GoldBuyer>();
            Check(gb != null && Mathf.Abs(gb.pricePerGram * 0.01f - 75f) < 0.01f, $"gold sells at $75 per 0.01 g (${(gb != null ? gb.pricePerGram : 0f):0}/g)");
        }

        void Finish()
        {
            log.AppendLine(fails == 0 ? "ALL PASSED" : $"{fails} FAILED");
            Directory.CreateDirectory(Path.GetDirectoryName(reportPath));
            File.WriteAllText(reportPath, log.ToString());
            Done = true;
        }

        /// <summary>
        /// A real dig cycle through the controls, like a player: boom down into the ground, pull the stick in and
        /// curl, lift out, swing. The dirt must stay in the bucket (it used to fall straight out of it).
        /// </summary>
        static InteractOption FindOption(Interactable it, string contains)
        {
            var list = new System.Collections.Generic.List<InteractOption>();
            it.GetOptions(list);
            foreach (var o in list) if (o.label != null && o.label.Contains(contains)) return o;
            return null;
        }

        /// <summary>
        /// Transport fleet: the GMT400's tidy tank comes out and goes back in, the fuel bowser hitches to its pintle
        /// hook, follows it, is towed with it, fills at the pump from its menu and fuels a machine; a semi's RGN lowboy
        /// drops its deck when the gooseneck comes off, a machine drives on and is chained down, the neck goes back on
        /// and the load rides along.
        /// </summary>
        IEnumerator TransportTests()
        {
            var dealer = FindFirstObjectByType<VehicleDealer>();
            var pi = FindFirstObjectByType<PlayerInteractor>();
            GameObject Prefab(string n) { foreach (var l in dealer.listings) if (l.name.Contains(n)) return l.prefab; return null; }
            Vector3 yard = dealer.heavyLotSpots[0].position;
            Vector3 G(Vector3 p) => VehicleDealer.GroundAt(p);

            // --- GMT400 + tidy tank
            var pkPrefab = Prefab("GMT400"); var bwPrefab = Prefab("Fuel Bowser");
            Check(pkPrefab != null && bwPrefab != null, "dealer sells the GMT400 pickup and the fuel bowser");
            if (pkPrefab == null || bwPrefab == null) yield break;
            var starter = FindFirstObjectByType<DumpPickup>();
            Check(starter != null && starter.displayName.Contains("GMT400") && starter.TidyTankFitted, $"the starter truck is the GMT400 with its tidy tank ({(starter != null ? starter.displayName : "none")})");
            Quaternion yawX = Quaternion.Euler(0f, 90f, 0f);
            var pk = Instantiate(pkPrefab, yard + Vector3.down * 300f, yawX).GetComponent<DumpPickup>();
            {
                Vector3 at = VehicleSpot.FindFree(yard + new Vector3(2f, 0f, 8f), 90f, VehicleSpot.LocalBounds(pk.transform), pk.transform, 40f);
                pk.transform.SetPositionAndRotation(at + Vector3.up * 0.5f, yawX);
                var r = pk.GetComponent<Rigidbody>(); r.position = pk.transform.position; r.rotation = yawX;
                Physics.SyncTransforms();
            }
            for (int i = 0; i < 60; i++) yield return new WaitForFixedUpdate();
            float capWith = pk.capacity;
            Check(pk.TidyTankFitted && pk.tidyTank.capacity >= 420f && ContainsTank(pk.tidyTank), $"GMT400 carries a {pk.tidyTank.capacity:0} L tidy tank (box {capWith:0.00} m³ with it in)");
            var opt = FindOption(pk, "Take the tidy tank out");
            Check(opt != null && opt.enabled, "the pickup's menu offers to take the tidy tank out");
            opt?.run(pi);
            Check(!pk.TidyTankFitted && !pk.tidyTank.gameObject.activeSelf && pk.capacity > capWith + 0.3f && !ContainsTank(pk.tidyTank),
                $"tank out: the whole bed holds {pk.capacity:0.00} m³");
            opt = FindOption(pk, "Fit the tidy tank");
            opt?.run(pi);
            Check(pk.TidyTankFitted && Mathf.Abs(pk.capacity - capWith) < 0.01f, "and fitted again");

            {
                var r0 = pk.GetComponent<Rigidbody>(); Vector3 p0 = pk.transform.position;
                pk.TestDrive(1f);
                for (int i = 0; i < 100; i++) yield return new WaitForFixedUpdate();
                pk.TestDrive(0f);
                log.AppendLine($"INFO  pickup alone, 2 s full throttle: {Vector3.Distance(pk.transform.position, p0):0.0} m, vel {r0.linearVelocity.magnitude:0.0}, rpm {pk.wheels[0].rpm:0}, y {pk.transform.position.y:0.00}");
                var touch = new System.Text.StringBuilder();
                foreach (var c in Physics.OverlapBox(pk.transform.TransformPoint(new Vector3(0f, 1.0f, 0f)), new Vector3(1.2f, 1.1f, 3.0f), pk.transform.rotation, ~0, QueryTriggerInteraction.Ignore))
                    if (!c.transform.IsChildOf(pk.transform)) touch.Append(c.name).Append(c.attachedRigidbody != null ? "(rb) " : " ");
                var own = new System.Text.StringBuilder();
                foreach (var c in pk.GetComponentsInChildren<Collider>()) if (!(c is WheelCollider) && !c.isTrigger) own.Append(c.name).Append(' ').Append(c.bounds.min.y.ToString("0.00")).Append("; ");
                log.AppendLine($"INFO  pickup overlaps: {touch}  | ground {G(pk.transform.position).y:0.00} | own colliders (bottom y): {own}");
                for (int i = 0; i < 100; i++) yield return new WaitForFixedUpdate();
            }
            // --- bowser on the pintle hook
            Hitch pintle = pk.GetComponentInChildren<Hitch>();
            var bw = Instantiate(bwPrefab, pk.transform.position - pk.transform.forward * 6f, pk.transform.rotation).GetComponent<Trailer>();
            yield return null;
            bw.transform.position += (pintle.transform.position - pk.transform.forward * 0.8f) - bw.couplerPoint.position;
            var bwrb = bw.GetComponent<Rigidbody>(); bwrb.position = bw.transform.position;
            Physics.SyncTransforms();
            for (int i = 0; i < 80; i++) yield return new WaitForFixedUpdate();
            opt = FindOption(bw, "Hitch to");
            Check(opt != null && opt.enabled, $"backing up to the bowser: its menu offers to hitch it ({Vector3.Distance(pintle.transform.position, bw.couplerPoint.position):0.00} m)");
            opt?.run(pi);
            Check(bw.Hitched == pintle, "bowser hitched to the pickup's pintle hook");
            Vector3 b0 = bw.transform.position;
            pk.TestDrive(0.6f);
            var pkrb = pk.GetComponent<Rigidbody>();
            for (int i = 0; i < 50 * 6; i++)
            {
                yield return new WaitForFixedUpdate();
                if (i % 50 == 0) log.AppendLine($"INFO  pickup t {i / 50}: pos {pk.transform.position} vel {pkrb.linearVelocity.magnitude:0.00} kin {pkrb.isKinematic} sleep {pkrb.IsSleeping()} w0 grounded {pk.wheels[0].isGrounded} rpm {pk.wheels[0].rpm:0} torque {pk.wheels[0].motorTorque:0} brake {pk.wheels[0].brakeTorque:0} bowser vel {bwrb.linearVelocity.magnitude:0.00} brake {bw.wheels[0].brakeTorque:0} jack {bw.jack.localPosition.y:0.00}");
            }
            pk.TestDrive(0f);
            for (int i = 0; i < 50 * 2; i++) yield return new WaitForFixedUpdate();
            float gap = Vector3.Distance(pintle.transform.position, bw.couplerPoint.position);
            Check(Vector3.Distance(bw.transform.position, b0) > 6f && gap < 0.25f && bw.transform.up.y > 0.9f,
                $"the pickup pulls the bowser ({Vector3.Distance(bw.transform.position, b0):0.0} m, ring {gap:0.00} m from the hook, upright {bw.transform.up.y:0.00})");
            {
                // tip the bowser over hitched (and the truck with it), reposition the truck: the bowser comes back upright on the hook
                Vector3 rigP = pk.transform.position; Quaternion rigR = pk.transform.rotation;
                bw.transform.rotation = Quaternion.AngleAxis(85f, bw.transform.forward) * bw.transform.rotation;
                bwrb.rotation = bw.transform.rotation;
                Physics.SyncTransforms();
                for (int i = 0; i < 50 * 2; i++) yield return new WaitForFixedUpdate();
                log.AppendLine($"INFO  bowser tipped: up {bw.transform.up.y:0.00}, hitched {bw.Hitched != null}, truck up {pk.transform.up.y:0.00}");
                pk.Reposition();
                for (int i = 0; i < 50 * 3; i++) yield return new WaitForFixedUpdate();
                float bRoll = Vector3.Angle(bw.transform.up, pk.transform.up);
                float bGap = Vector3.Distance(pintle.transform.position, bw.couplerPoint.position);
                Check(bRoll < 8f && bw.Hitched == pintle && bGap < 0.4f, $"reposition the truck: its tipped bowser comes back upright on the hook ({bRoll:0} deg off the truck's upright, ring {bGap:0.00} m from the hook, up {bw.transform.up.y:0.00})");
                // leaning on the hook: its own menu sets it back upright, still hitched
                bw.transform.rotation = Quaternion.AngleAxis(60f, bw.transform.forward) * bw.transform.rotation;
                bwrb.rotation = bw.transform.rotation;
                Physics.SyncTransforms();
                var up = FindOption(bw, "Set it back upright");
                Check(up != null, $"a hitched bowser leaning on its side offers \"Set it back upright\" (up {bw.transform.up.y:0.00})");
                up?.run(pi);
                for (int i = 0; i < 50 * 2; i++) yield return new WaitForFixedUpdate();
                Check(bw.transform.up.y > 0.9f && bw.Hitched == pintle && Vector3.Distance(pintle.transform.position, bw.couplerPoint.position) < 0.4f,
                    $"and it stands back up on the hook (up {bw.transform.up.y:0.00}, ring {Vector3.Distance(pintle.transform.position, bw.couplerPoint.position):0.00} m)");
                // unhitched and on its side: the same
                bw.Uncouple();
                bw.transform.rotation = Quaternion.AngleAxis(88f, bw.transform.forward) * bw.transform.rotation;
                bwrb.rotation = bw.transform.rotation;
                Physics.SyncTransforms();
                up = FindOption(bw, "Set it back upright");
                up?.run(pi);
                for (int i = 0; i < 50 * 2; i++) yield return new WaitForFixedUpdate();
                Check(up != null && bw.transform.up.y > 0.9f, $"an unhitched bowser on its side sets back upright from its menu (up {bw.transform.up.y:0.00})");
                // put the rig back where it was for the pump tests
                pk.transform.SetPositionAndRotation(rigP + Vector3.up * 0.3f, rigR);
                pkrb.position = pk.transform.position; pkrb.rotation = rigR; pkrb.linearVelocity = Vector3.zero; pkrb.angularVelocity = Vector3.zero;
                Physics.SyncTransforms();
                for (int i = 0; i < 30; i++) yield return new WaitForFixedUpdate();
                bw.transform.SetPositionAndRotation(pk.transform.position - pk.transform.forward * 5f, pk.transform.rotation);
                bwrb.position = bw.transform.position; bwrb.rotation = bw.transform.rotation;
                Physics.SyncTransforms();
                for (int i = 0; i < 30; i++) yield return new WaitForFixedUpdate();
                bw.transform.position += pintle.transform.position - bw.couplerPoint.position;
                bwrb.position = bw.transform.position;
                Physics.SyncTransforms();
                FindOption(bw, "Hitch to")?.run(pi);
            }
            {
                // the 25 t haul truck: all three axles' wheels sit on their wheels and all four rear wheels drive
                var hp = Prefab("Haul Truck");
                Check(hp != null, "dealer sells the 25 t haul truck");
                if (hp != null)
                {
                    Vector3 hAt = VehicleSpot.FindFree(yard + new Vector3(-14f, 0f, -10f), 90f, VehicleSpot.LocalBounds(hp.transform), null, 60f);
                    var ht = Instantiate(hp, hAt + Vector3.up * 0.8f, yawX).GetComponent<DumpPickup>();
                    for (int i = 0; i < 50 * 2; i++) yield return new WaitForFixedUpdate();
                    ht.TestDrive(1f);
                    for (int i = 0; i < 50 * 2; i++) yield return new WaitForFixedUpdate();
                    float worst = 0f; int driven = 0;
                    for (int i = 0; i < ht.wheels.Length; i++)
                    {
                        ht.wheels[i].GetWorldPose(out Vector3 wp, out _);
                        worst = Mathf.Max(worst, Vector3.Distance(wp, ht.wheelVisuals[i].position));
                        if (i >= 2 && ht.wheels[i].motorTorque > 1f) driven++;
                    }
                    ht.TestDrive(0f);
                    Check(ht.wheels.Length == 6 && worst < 0.05f, $"haul truck: all {ht.wheels.Length} wheels show on their axles (worst {worst:0.00} m off)");
                    Check(driven == 4, $"haul truck: both rear axles drive ({driven} of 4 rear wheels pulling)");
                    Destroy(ht.gameObject);
                }
            }
            yield return ShotAt(pk.transform.position + pk.transform.right * 7f + Vector3.up * 3f - pk.transform.forward * 2f, pk.transform.position - pk.transform.forward * 3f + Vector3.up * 1f, "Screenshots/transport_bowser.png");

            // tow the rig to the fuel pump: the bowser comes along; fill it from its menu
            var pump = FindFirstObjectByType<FuelPump>();
            float tank0 = bw.Tank.liters;
            bool towed = pk.TowTo(pump.transform.position + pump.transform.right * 6f, null);
            for (int i = 0; i < 30; i++) yield return new WaitForFixedUpdate();
            gap = Vector3.Distance(pintle.transform.position, bw.couplerPoint.position);
            Check(towed && gap < 0.4f && bw.Hitched == pintle, $"towing the pickup brings its hitched bowser along (ring {gap:0.00} m from the hook)");
            opt = FindOption(bw, "Refuel the fuel bowser at the pump");
            Check(opt != null && opt.enabled, $"at the pump the bowser's menu offers a refuel ({Vector3.Distance(bw.Tank.transform.position, pump.transform.position):0.0} m from the pump)");
            opt?.run(pi);
            Check(bw.Tank.liters >= bw.Tank.capacity - 0.5f && bw.Tank.liters > tank0, $"bowser filled: {tank0:0} -> {bw.Tank.liters:0} L");
            opt = FindOption(pk, "Refuel the tidy tank at the pump");
            Check(opt != null, "the pickup's menu offers to refuel its tidy tank at the pump");
            opt = FindOption(bw, "Unhitch");
            Check(opt != null && opt.enabled, "the bowser's menu offers to unhitch it");
            opt?.run(pi);
            Check(bw.Hitched == null, "bowser unhitched");
            // a machine parked by the bowser is fuelled from it
            var mini = Instantiate(Prefab("Mini Excavator"), bw.transform.position + bw.transform.right * 4f + Vector3.up * 0.5f, bw.transform.rotation).GetComponent<VehicleBase>();
            for (int i = 0; i < 40; i++) yield return new WaitForFixedUpdate();
            mini.fuel = 1f;
            opt = FindOption(mini, "Refuel from the fuel bowser");
            Check(opt != null && opt.enabled, "a machine parked by the bowser can refuel from it");
            float bl0 = bw.Tank.liters;
            opt?.run(pi);
            Check(mini.fuel > mini.fuelCapacity - 0.5f && bw.Tank.liters < bl0, $"machine fuelled from the bowser ({bl0:0} -> {bw.Tank.liters:0} L)");
            for (int i = 0; i < 50 * 2; i++) yield return new WaitForFixedUpdate();
            float ringUp = -1f;
            foreach (var h in Physics.RaycastAll(bw.couplerPoint.position + Vector3.up * 1f, Vector3.down, 4f, ~0, QueryTriggerInteraction.Ignore))
                if (h.collider.GetComponentInParent<Trailer>() != bw) ringUp = Mathf.Max(ringUp, 1f - h.distance);
            ringUp = ringUp < 0f ? -1f : bw.couplerPoint.position.y - (bw.couplerPoint.position.y + 1f - (1f - ringUp));
            float ringH = -1f;
            {
                float best = float.MaxValue;
                foreach (var h in Physics.RaycastAll(bw.couplerPoint.position + Vector3.up * 1f, Vector3.down, 4f, ~0, QueryTriggerInteraction.Ignore))
                    if (h.collider.GetComponentInParent<Trailer>() != bw && h.distance < best) best = h.distance;
                if (best < float.MaxValue) ringH = best - 1f;
            }
            Check(bw.transform.up.y > 0.95f && ringH > 0.35f, $"unhitched, the bowser stands on its jack (ring {ringH:0.00} m up, upright {bw.transform.up.y:0.00})");
            pk.TestDrive(0.5f);
            for (int i = 0; i < 50 * 3; i++) yield return new WaitForFixedUpdate();
            pk.TestDrive(0f);
            for (int i = 0; i < 50; i++) yield return new WaitForFixedUpdate();
            Check(!bw.IgnoresCollisionWith(pk.transform), $"pulled clear of the unhitched bowser, the pickup collides with it again ({Vector3.Distance(pk.transform.position, bw.transform.position):0.0} m apart)");
            {
                var cc = pi.GetComponent<CharacterController>();
                if (cc == null) cc = pi.GetComponentInParent<CharacterController>();
                Check(cc != null, "player has a character controller");
                if (cc != null)
                {
                    Vector3 keep = cc.transform.position;
                    Vector3 side = bw.transform.right;
                    Vector3 c = bw.Tank.transform.position;
                    Vector3 start = c + side * 3f; start.y = bw.transform.position.y + 0.1f + cc.height * 0.5f - cc.center.y; // standing on the ground beside it (not on the pump canopy above)
                    cc.enabled = false; cc.transform.position = start; cc.enabled = true;
                    Physics.SyncTransforms();
                    for (int i = 0; i < 20; i++) cc.Move(-side * 0.2f);
                    float reached = Vector3.Dot(cc.transform.position - c, side);
                    {
                        var sb = new System.Text.StringBuilder();
                        foreach (var h in Physics.RaycastAll(start, -side, 6f, ~0, QueryTriggerInteraction.Ignore)) sb.Append(h.collider.name).Append(" @").Append(h.distance.ToString("0.0")).Append(" L").Append(h.collider.gameObject.layer).Append(Physics.GetIgnoreCollision(h.collider, cc) ? " IGN" : "").Append("; ");
                        log.AppendLine($"INFO  player sweep: cc on {cc.gameObject.name} layer {cc.gameObject.layer} active {cc.gameObject.activeInHierarchy} enabled {cc.enabled} start {start} tank {c} end {cc.transform.position} hits: {sb}");
                    }
                    Check(reached > 0.6f, $"walking into the bowser's side, the player is stopped by it ({reached:0.00} m from its middle)");
                    cc.enabled = false; cc.transform.position = keep; cc.enabled = true;
                }
            }
            Destroy(mini.gameObject); Destroy(bw.gameObject); Destroy(pk.gameObject);
            yield return null;

            // --- semis with RGN lowboys
            var semis = new System.Collections.Generic.List<SemiTruck>();
            string[] names = { "Semi Truck 25", "Semi Truck 55", "Semi Truck 95" };
            for (int k = 0; k < 3; k++)
            {
                var pf = Prefab(names[k]);
                Check(pf != null, $"dealer sells the {names[k]} t");
                if (pf == null) continue;
                var s = Instantiate(pf, G(yard + new Vector3(10f, 0f, -2f + k * 14f)) + Vector3.up * 0.4f, yawX).GetComponent<SemiTruck>();
                semis.Add(s);
            }
            for (int i = 0; i < 50 * 3; i++) yield return new WaitForFixedUpdate();
            foreach (var s in semis)
            {
                var tw = s.Towing;
                Check(tw != null && tw.Hitched == s.fifthWheel && tw.NeckOn && s.transform.up.y > 0.97f && tw.transform.up.y > 0.97f,
                    $"{s.displayName}: lowboy on the fifth wheel, both standing level (tractor {s.transform.up.y:0.000}, trailer {(tw != null ? tw.transform.up.y : 0f):0.000}, y {s.transform.position.y - G(s.transform.position).y:0.00})");
            }
            if (semis.Count == 3)
                yield return ShotAt(semis[2].transform.position + new Vector3(-14f, 9f, 18f), semis[1].transform.position + Vector3.left * 6f, "Screenshots/transport_semis.png");
            var semi = semis.Count > 0 ? semis[0] : null;
            if (semi == null) yield break;
            for (int k = 1; k < semis.Count; k++) { if (semis[k].Towing != null) semis[k].Towing.gameObject.SetActive(false); semis[k].gameObject.SetActive(false); }
            var low = semi.Towing;
            if (low == null) yield break;
            Vector3 s0 = semi.transform.position;
            semi.TestDrive(0.6f);
            for (int i = 0; i < 50 * 5; i++) yield return new WaitForFixedUpdate();
            semi.TestDrive(0f);
            var srb = semi.GetComponent<Rigidbody>();
            for (int i = 0; i < 50 * 10 && (i < 50 || srb.linearVelocity.magnitude > 0.2f); i++) yield return new WaitForFixedUpdate();
            float kp = Vector3.Distance(low.couplerPoint.position, semi.fifthWheel.transform.position);
            Check(Vector3.Distance(semi.transform.position, s0) > 10f && kp < 0.3f && low.transform.up.y > 0.95f,
                $"{semi.displayName} pulls its lowboy ({Vector3.Distance(semi.transform.position, s0):0.0} m, kingpin {kp:0.00} m from the fifth wheel)");

            opt = FindOption(low, "Detach the gooseneck");
            Check(opt != null && opt.enabled, "the lowboy's menu offers to detach the gooseneck");
            opt?.run(pi);
            for (int i = 0; i < 50 * 2; i++) yield return new WaitForFixedUpdate();
            float lip = low.deckSocket.position.y - G(low.deckSocket.position).y;
            Check(!low.NeckOn && low.Hitched == null && low.NeckCarrier == semi.fifthWheel && lip < 0.3f,
                $"gooseneck off: it stays on the tractor and the deck front drops to the ground ({lip:0.00} m up)");
            semi.TestDrive(0.3f);
            for (int i = 0; i < 50 * 3; i++) yield return new WaitForFixedUpdate();
            semi.TestDrive(0f);
            for (int i = 0; i < 50 * 6 && (i < 50 || srb.linearVelocity.magnitude > 0.2f); i++) yield return new WaitForFixedUpdate();
            float pulled = Vector3.Distance(low.neckSocket.position, low.deckSocket.position);
            Check(pulled > 3f, $"the tractor drives off with the neck, leaving the deck ({pulled:0.0} m)");
            yield return ShotAt(low.deckSocket.position + low.transform.right * 8f + Vector3.up * 3f + low.transform.forward * 4f, low.deckSocket.position - low.transform.forward * 2f, "Screenshots/transport_deck_down.png");

            // drive a compact track loader on over the front of the deck
            var ctl = Instantiate(Prefab("Compact Track Loader"), Vector3.down * 400f, Quaternion.identity).GetComponent<EarthmoverBase>();
            Vector3 front = low.deckSocket.position + low.transform.forward * 3.2f;
            ctl.transform.SetPositionAndRotation(G(front) + Vector3.up * 0.3f, Quaternion.LookRotation(-low.transform.forward));
            if (ctl is FrontLoader carry)
            {
                // bucket up to carry height (its edge ~0.6 m above the track bottoms), curled back, not catching the deck
                float baseY = ctl.transform.position.y - 0.3f;
                float a = carry.armRange.x;
                for (; a < carry.armRange.y; a += 1f) { carry.SetPose(a, 30f); if (carry.bucketTip != null && carry.bucketTip.position.y > baseY + 0.6f) break; }
                log.AppendLine($"INFO  track loader carry pose: arm {a:0} deg, edge {carry.bucketTip.position.y - baseY:0.00} m up");
            }
            var crb = ctl.GetComponent<Rigidbody>(); crb.isKinematic = false; crb.position = ctl.transform.position; crb.rotation = ctl.transform.rotation;
            Physics.SyncTransforms();
            for (int i = 0; i < 50; i++) yield return new WaitForFixedUpdate();
            ctl.TestDrive(0.7f);
            for (int i = 0; i < 50 * 14; i++)
            {
                yield return new WaitForFixedUpdate();
                if (i % 50 == 0) log.AppendLine($"INFO  loader t {i / 50}: pos {ctl.transform.position} vel {crb.linearVelocity.magnitude:0.00} kin {crb.isKinematic} touching {ctl.Suspension.Touching}/{ctl.Suspension.Contacts} parent {(ctl.transform.parent != null ? ctl.transform.parent.name : "-")} occupied {ctl.Occupied}");
                Vector3 l = low.deckArea.InverseTransformPoint(ctl.transform.position);
                if (Mathf.Abs(l.z) < 0.6f) break;
            }
            ctl.TestDrive(0f);
            for (int i = 0; i < 50 * 3; i++) yield return new WaitForFixedUpdate();
            Vector3 onDeck = low.deckArea.InverseTransformPoint(ctl.transform.position);
            Check(low.Carries(ctl) && Mathf.Abs(onDeck.y) < 0.35f,
                $"{ctl.displayName} drives up onto the deck and is chained down (deck-local {onDeck.x:0.0}, {onDeck.y:0.00}, {onDeck.z:0.0})");

            // back the tractor up to the deck and pin the neck back on
            semi.TestDrive(-0.6f);
            float dist = 99f;
            for (int i = 0; i < 50 * 20; i++)
            {
                yield return new WaitForFixedUpdate();
                low.NeckLinedUp(out dist, out _);
                if (dist < 1.4f) break;
            }
            semi.TestDrive(0f);
            for (int i = 0; i < 50 * 6 && (i < 50 || srb.linearVelocity.magnitude > 0.2f); i++) yield return new WaitForFixedUpdate();
            low.NeckLinedUp(out dist, out float yaw);
            opt = FindOption(low, "Attach the gooseneck");
            Check(opt != null && opt.enabled, $"backed up to the deck: the menu offers to attach the gooseneck ({dist:0.00} m, {yaw:0.0} deg off)");
            opt?.run(pi);
            for (int i = 0; i < 50 * 3; i++) yield return new WaitForFixedUpdate();
            Check(low.NeckOn && low.Hitched == semi.fifthWheel && low.Carries(ctl), "gooseneck back on: hitched, the machine still chained on the deck");
            Vector3 c0 = ctl.transform.position;
            var cta = ctl.GetComponentInChildren<TrackAnimator>();
            float belt0 = cta != null ? cta.Travel(0) : 0f, belt1 = cta != null ? cta.Travel(1) : 0f;
            semi.TestDrive(0.6f);
            for (int i = 0; i < 50 * 6; i++) yield return new WaitForFixedUpdate();
            semi.TestDrive(0f);
            for (int i = 0; i < 50 * 3; i++) yield return new WaitForFixedUpdate();
            Vector3 still = low.deckArea.InverseTransformPoint(ctl.transform.position);
            Check(Vector3.Distance(ctl.transform.position, c0) > 8f && Mathf.Abs(still.z - onDeck.z) < 0.2f && semi.LoadFraction > 0.1f,
                $"the load rides along ({Vector3.Distance(ctl.transform.position, c0):0.0} m, slid {Mathf.Abs(still.z - onDeck.z):0.00} m, load {semi.LoadFraction * 100f:0}% of {low.payloadTons:0} t)");
            float beltRun = cta != null ? Mathf.Max(Mathf.Abs(cta.Travel(0) - belt0), Mathf.Abs(cta.Travel(1) - belt1)) : 0f;
            Check(cta != null && ctl.RidingTrailer && beltRun < 0.05f, $"the chained machine's tracks hold still while the lowboy drives ({beltRun:0.00} m of belt)");
            yield return ShotAt(low.transform.position + low.transform.right * 9f + Vector3.up * 4f + low.transform.forward * 2f, low.deckArea.position, "Screenshots/transport_loaded.png");
            Trailer.ReleaseCargo(ctl);
            Check(!low.Carries(ctl) && !crb.isKinematic && ctl.transform.parent == null && !ctl.RidingTrailer, "getting in (or towing) the machine takes the chains off");

            Destroy(ctl.gameObject);
            // the big excavators fit their lowboys: drive the 50 t onto the 55 t, the 90 t onto the 95 t
            if (semis.Count == 3)
            {
                semi.gameObject.SetActive(false); low.gameObject.SetActive(false);
                yield return WideLoad(semis[1], "Heavy Excavator 50", pi);
                semis[1].gameObject.SetActive(false); if (semis[1].Towing != null) semis[1].Towing.gameObject.SetActive(false);
                yield return WideLoad(semis[2], "Mining Excavator 90", pi);
            }
            foreach (var s in semis) { if (s.Towing != null) Destroy(s.Towing.gameObject); Destroy(s.gameObject); }
            yield return null;
        }

        static string Overlapping(Component a, Component b)
        {
            var sb = new StringBuilder();
            foreach (var ca in a.GetComponentsInChildren<Collider>())
            {
                if (ca.isTrigger || !ca.enabled) continue;
                foreach (var cb in b.GetComponentsInChildren<Collider>())
                    if (!cb.isTrigger && cb.enabled && Physics.ComputePenetration(ca, ca.transform.position, ca.transform.rotation, cb, cb.transform.position, cb.transform.rotation, out _, out float d))
                        sb.Append($" {ca.name}/{cb.name} {d:0.00}");
            }
            return sb.Length == 0 ? "none" : sb.ToString();
        }

        /// <summary>Drop the lowboy's neck, drive the machine on over the front: both tracks stay on the deck and it's chained down.</summary>
        IEnumerator WideLoad(SemiTruck s, string machine, PlayerInteractor pi)
        {
            var dealer = FindFirstObjectByType<VehicleDealer>();
            GameObject pf = null; foreach (var l in dealer.listings) if (l.name.Contains(machine)) pf = l.prefab;
            Check(pf != null, $"dealer sells the {machine} t");
            if (pf == null) yield break;
            s.gameObject.SetActive(true);
            var low = s.Towing;
            if (low == null) { Check(false, $"{s.displayName} has its lowboy"); yield break; }
            low.gameObject.SetActive(true);
            for (int i = 0; i < 50; i++) yield return new WaitForFixedUpdate();
            FindOption(low, "Detach the gooseneck")?.run(pi);
            for (int i = 0; i < 50 * 2; i++) yield return new WaitForFixedUpdate();
            var srb = s.GetComponent<Rigidbody>();
            s.TestDrive(0.4f);
            for (int i = 0; i < 50 * 7; i++) yield return new WaitForFixedUpdate();
            s.TestDrive(0f);
            for (int i = 0; i < 50 * 6 && (i < 50 || srb.linearVelocity.magnitude > 0.2f); i++) yield return new WaitForFixedUpdate();
            Check(!low.NeckOn && Vector3.Distance(low.neckSocket.position, low.deckSocket.position) > 8f, $"{low.displayName}: gooseneck off, deck down, the tractor pulled clear ({Vector3.Distance(low.neckSocket.position, low.deckSocket.position):0.0} m)");

            var m = Instantiate(pf, Vector3.down * 400f, Quaternion.identity).GetComponent<VehicleBase>();
            var mex = m as MiniExcavator; var mem = m as EarthmoverBase;
            void Go(float t) { if (mex != null) mex.TestControl(t == 0f ? (MiniExcavator.Inputs?)null : new MiniExcavator.Inputs { tracks = t }); else mem?.TestDrive(t); }
            var tb = m.GetComponent<BoxCollider>(); // the track frame: gauge plus a shoe across, track length long
            // (in its travel pose before it's put down: a big machine's bucket, out flat, reaches over the end of the
            // deck and it was set down with it through the deck, which flung the trailer away)
            if (mex != null) mex.SetPose(30f, -70f, -100f, 0f);
            Vector3 front = low.deckSocket.position + low.transform.forward * ((tb != null ? tb.size.z * 0.5f : 3f) + 0.8f);
            m.transform.SetPositionAndRotation(VehicleDealer.GroundAt(front) + Vector3.up * 0.3f, Quaternion.LookRotation(-low.transform.forward));
            var mrb = m.GetComponent<Rigidbody>(); mrb.isKinematic = false; mrb.position = m.transform.position; mrb.rotation = m.transform.rotation;
            Physics.SyncTransforms();
            log.AppendLine($"INFO  {m.displayName} set down: deck-local {low.deckArea.InverseTransformPoint(m.transform.position)}, overlapping the trailer: {Overlapping(m, low)}");
            if (mex != null)
            {
                // boom up a bit so the bucket rides clear of the deck
                mex.TestControl(new MiniExcavator.Inputs { boom = 1f });
                for (int i = 0; i < 50; i++) yield return new WaitForFixedUpdate();
            }
            for (int i = 0; i < 50; i++) yield return new WaitForFixedUpdate();
            Go(0.7f);
            float worstX = 0f; Vector3 deck0 = low.transform.position;
            for (int i = 0; i < 50 * 25; i++)
            {
                yield return new WaitForFixedUpdate();
                Vector3 l = low.deckArea.InverseTransformPoint(m.transform.position);
                if (i % 50 == 0) log.AppendLine($"INFO    t {i / 50}: deck-local ({l.x:0.00}, {l.y:0.00}, {l.z:0.00}) yaw {Vector3.SignedAngle(low.deckArea.forward, m.transform.forward, low.deckArea.up):0} pitch {Vector3.Angle(m.transform.up, low.deckArea.up):0.0} deck up {low.transform.up.y:0.000} deck moved {Vector3.Distance(low.transform.position, deck0):0.00} touching {(m is EarthmoverBase eb ? eb.Suspension.Touching : (m is MiniExcavator mx ? mx.suspension.Touching : -1))}");
                if (l.z < low.deckSize.y * 0.5f) worstX = Mathf.Max(worstX, Mathf.Abs(l.x));
                if (Mathf.Abs(l.z) < 0.6f) break;
            }
            Go(0f);
            for (int i = 0; i < 50 * 3; i++) yield return new WaitForFixedUpdate();
            Vector3 on = low.deckArea.InverseTransformPoint(m.transform.position);
            // the outside of the tracks, across the machine (its bounds without the boom: the track frame is the widest low part)
            float trackHalf = tb != null ? tb.size.x * 0.5f : 0f;
            float edge = Mathf.Abs(on.x) + trackHalf;
            log.AppendLine($"INFO  carried {low.Carries(m)}, deck-local z {on.z:0.00} y {on.y:0.00}");
            log.AppendLine($"INFO  {m.displayName} on the {low.displayName}: deck {low.deckSize.x:0.00} m wide, tracks {trackHalf * 2f:0.00} m across, off-centre {on.x:0.00} m (worst {worstX:0.00} m), tilt {Vector3.Angle(m.transform.up, low.transform.up):0.0} deg");
            Check(low.Carries(m) && Mathf.Abs(on.y) < 0.4f && edge < low.deckSize.x * 0.5f + 0.02f && Vector3.Angle(m.transform.up, low.transform.up) < 4f,
                $"the {m.displayName} drives onto the {low.displayName} and is chained, both tracks on the deck (outer edge {edge:0.00} m of {low.deckSize.x * 0.5f:0.00} m half-width)");
            Trailer.ReleaseCargo(m);
            Destroy(m.gameObject);
        }

        static bool ContainsTank(FuelTank t) { foreach (var x in FuelTank.All) if (x == t) return true; return false; }

        /// <summary>First person in the cab: your arms and legs are drawn on the controls, the head isn't in the way.</summary>
        IEnumerator CabFirstPersonTests()
        {
            var pi = FindFirstObjectByType<PlayerInteractor>();
            var body = pi != null ? pi.GetComponent<FPSBase.Player.PlayerBody>() : null;
            if (body == null || body.rig == null) { Check(false, "player body found"); yield break; }
            var machines = new System.Collections.Generic.List<VehicleBase>();
            foreach (var e in FindObjectsByType<MiniExcavator>(FindObjectsSortMode.None)) if (e.displayName.Contains("5 t")) { machines.Add(e); break; }
            var dz = FindFirstObjectByType<Bulldozer>(); if (dz != null) machines.Add(dz);
            var tr = FindFirstObjectByType<DumpPickup>(); if (tr != null) machines.Add(tr);
            var fl = FindFirstObjectByType<FrontLoader>(); if (fl != null) machines.Add(fl);
            var smr = body.rig.GetComponentInChildren<SkinnedMeshRenderer>();
            int k = 0;
            foreach (var v in machines)
            {
                var vrb = v.GetComponent<Rigidbody>(); vrb.isKinematic = true;
                pi.PlaceAt(v.transform.position + v.transform.right * -3f, 0f);
                yield return null;
                v.Interact(pi);
                var vcam = v.vehicleCamera;
                for (int i = 0; i < 20; i++) { if (vcam != null) vcam.TestCabView(true, 38f, -10f); yield return null; }
                Transform eye = null;
                foreach (var t in v.GetComponentsInChildren<Transform>(true)) if (t.name == "CabView") eye = t;
                var cc = v.Controls3D;
                float hand = cc != null && cc.rightGrip != null ? Vector3.Distance(body.rig.RightHand.position, cc.rightGrip.position) : -1f;
                Check(body.rig.LimbsInView && smr.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.On && smr.enabled,
                    $"{v.displayName}: in cab view your arms and legs are drawn (limbs {body.rig.LimbsInView}, hand {hand:0.00} m from the grip, near clip {(vcam != null ? vcam.GetComponent<Camera>().nearClipPlane : -1f):0.00})");
                float headGap = eye != null && body.rig.Head != null ? Vector3.Distance(body.rig.Head.position, eye.position) : 0f;
                Check(headGap < 0.45f, $"{v.displayName}: the body still sits in the seat under the eye point ({headGap:0.00} m)");
                if (vcam != null)
                {
                    var cam = vcam.GetComponent<Camera>();
                    var rt = new RenderTexture(1600, 900, 24);
                    var prev = cam.targetTexture;
                    cam.targetTexture = rt;
                    for (int i = 0; i < 30; i++) { vcam.TestCabView(true, 38f, -10f); yield return null; }
                    yield return RenderLate(cam, rt, $"Screenshots/cab_fp_{k}.png");
                    cam.targetTexture = prev; rt.Release();
                }
                if (vcam != null) vcam.TestCabView(false);
                v.Exit();
                for (int i = 0; i < 5; i++) yield return null;
                Check(!body.rig.LimbsInView, $"{v.displayName}: getting out puts things back (limbs view off)");
                k++;
            }
        }

        /// <summary>Dealer deliveries never overlap; tidy tank refuelling; reposition; paid towing.</summary>
        IEnumerator ServiceTests()
        {
            var site = DigSite.Instance;
            var dealer = FindFirstObjectByType<VehicleDealer>();
            var deliver = typeof(VehicleDealer).GetMethod("Deliver", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            // ---- buy six machines in a row (small and heavy): each lands on clear ground
            var bought = new System.Collections.Generic.List<VehicleBase>();
            foreach (string want in new[] { "Excavator 20 t", "Excavator 20 t", "Excavator 20 t", "Compact Track Loader", "Compact Track Loader", "Compact Track Loader", "Mining Dozer", "Mining Dozer" })
            {
                VehicleDealer.Listing l = null;
                foreach (var x in dealer.listings) if (x.name.StartsWith(want)) { l = x; break; }
                if (l == null) { log.AppendLine($"INFO  no listing {want}"); continue; }
                var before = new System.Collections.Generic.HashSet<VehicleBase>(VehicleBase.All);
                deliver.Invoke(dealer, new object[] { l });
                GameUI.Instance.ClosePanel();
                foreach (var v in VehicleBase.All) if (!before.Contains(v)) bought.Add(v);
                yield return null;
            }
            int overlaps = 0; string ov = "";
            for (int i = 0; i < bought.Count; i++)
                for (int j = i + 1; j < bought.Count; j++)
                {
                    var a = bought[i]; var b = bought[j];
                    float ra = Mathf.Min(a.LocalBounds.extents.x, a.LocalBounds.extents.z), rb2 = Mathf.Min(b.LocalBounds.extents.x, b.LocalBounds.extents.z);
                    Vector3 d = a.transform.TransformPoint(a.LocalBounds.center) - b.transform.TransformPoint(b.LocalBounds.center); d.y = 0f;
                    if (d.magnitude < ra + rb2) { overlaps++; ov += $" {a.displayName}/{b.displayName} {d.magnitude:0.0}m"; }
                }
            Check(bought.Count >= 6 && overlaps == 0, $"{bought.Count} machines bought in a row all land on their own clear spot ({overlaps} overlapping{ov})");
            for (int i = 0; i < 90; i++) yield return new WaitForFixedUpdate();
            int upright = 0; foreach (var v in bought) if (v.transform.up.y > 0.9f) upright++;
            Check(upright == bought.Count, $"delivered machines settle upright ({upright}/{bought.Count})");
            yield return ShotAt(bought[0].transform.position + new Vector3(14f, 12f, -14f), bought[0].transform.position, "Screenshots/dealer_lot.png");

            // ---- the pickup has a tidy tank; a machine parked next to it refuels from it
            var truck = FindFirstObjectByType<DumpPickup>();
            var tank = truck != null ? truck.GetComponentInChildren<FPSBase.Vehicles.FuelTank>() : null;
            Check(tank != null && tank.capacity > 150f, $"the pickup carries a tidy tank ({(tank != null ? tank.capacity : 0f):0} L)");
            var ex = bought.Count > 0 ? bought[0] : null;
            if (tank != null && ex != null)
            {
                var trb = truck.GetComponent<Rigidbody>(); trb.isKinematic = true;
                trb.interpolation = RigidbodyInterpolation.None;
                Vector3 near = ex.transform.position + ex.transform.right * 7f;
                truck.transform.position = VehicleDealer.GroundAt(near) + Vector3.up * 0.6f;
                Physics.SyncTransforms();
                ex.fuel = 5f;
                var opts = new System.Collections.Generic.List<InteractOption>();
                ex.GetOptions(opts);
                var refuel = opts.Find(x => x.label.StartsWith("Refuel"));
                log.AppendLine("INFO  menu: " + string.Join(" | ", opts.ConvertAll(x => x.label + (x.enabled ? "" : " (off)"))));
                float t0 = tank.liters;
                if (refuel != null && refuel.enabled) refuel.run(null);
                Check(refuel != null && ex.fuel > 5f + 50f && tank.liters < t0 - 50f, $"looking at a machine near the truck offers Refuel from the tidy tank ({ex.fuel:0} L in it now, {tank.liters:0} L left in the tank)");
                yield return ShotAt(truck.transform.position + new Vector3(-3f, 3f, -4f), truck.bedVolume.transform.position, "Screenshots/tidy_tank.png");
                // fill the tank back up at the fuel pump
                var pump = FindFirstObjectByType<FuelPump>();
                if (pump != null)
                {
                    truck.transform.position = VehicleDealer.GroundAt(pump.transform.position + pump.transform.forward * 3f + pump.transform.right * 2f) + Vector3.up * 0.6f;
                    Physics.SyncTransforms();
                    float l1 = tank.liters;
                    pump.Interact(null);
                    Check(tank.liters > l1 + 50f, $"the fuel pump fills the tidy tank ({l1:0} → {tank.liters:0} L)");
                }
                trb.isKinematic = false;
            }

            // ---- reposition: a machine on its side gets set upright on clear ground
            var dz = bought.Find(v => v is Bulldozer);
            if (dz != null)
            {
                var drb = dz.GetComponent<Rigidbody>();
                drb.interpolation = RigidbodyInterpolation.None;
                dz.transform.rotation = Quaternion.Euler(0f, 30f, 95f);
                Physics.SyncTransforms();
                for (int i = 0; i < 30; i++) yield return new WaitForFixedUpdate();
                dz.Reposition();
                for (int i = 0; i < 90; i++) yield return new WaitForFixedUpdate();
                Check(dz.transform.up.y > 0.9f, $"Reposition sets a tipped machine back on its tracks (up {dz.transform.up.y:0.00})");
            }

            // ---- tow: costs money, puts it (and you) at the spot picked on the map
            if (ex != null)
            {
                var eco = Economy.Instance;
                bool unl = GameSettings.UnlimitedMoney;
                GameSettings.UnlimitedMoney = false;
                eco.Earn(100000f);
                float m0 = eco.Money;
                Vector3 dest = new Vector3(60f, 0f, -60f);
                float cost = ex.TowCost(dest);
                var pi = FindFirstObjectByType<PlayerInteractor>();
                bool ok = ex.TowTo(dest, pi);
                for (int i = 0; i < 10; i++) yield return null;
                float off = Vector3.Distance(new Vector3(ex.transform.position.x, 0f, ex.transform.position.z), new Vector3(dest.x, 0f, dest.z));
                float pd = pi != null ? Vector3.Distance(pi.transform.position, ex.transform.position) : 0f;
                Check(ok && Mathf.Abs(m0 - eco.Money - cost) < 1f && cost > 100f && off < 15f && pd < 12f,
                    $"towing costs ${cost:N0} and drops the machine {off:0.0} m from the picked spot, you {pd:0.0} m from it");
                GameSettings.UnlimitedMoney = unl;
            }
        }

        /// <summary>Every dozer drives over a spoil berm (with a log of what holds it up).</summary>
        IEnumerator BermTests()
        {
            var site = DigSite.Instance;
            var dealer = FindFirstObjectByType<VehicleDealer>();
            var dozers = new System.Collections.Generic.List<Bulldozer>();
            foreach (var l in dealer.listings)
                if (l.prefab != null && l.prefab.GetComponent<Bulldozer>() != null)
                    dozers.Add(Instantiate(l.prefab, new Vector3(0f, -50f, 0f), Quaternion.identity).GetComponent<Bulldozer>());
            // same order and state as the full run: the ripper dozers, after ripping and pushing a strip
            dozers.RemoveAll(d => !d.HasRipper);
            for (int k = 0; k < dozers.Count; k++)
            {
                var d = dozers[k];
                d.GetComponent<Rigidbody>().isKinematic = true;
                Vector3 st = new Vector3(75f + k * 30f, 0f, -30f); st.y = site.SurfaceY(st);
                d.transform.SetPositionAndRotation(st, Quaternion.Euler(0f, 180f, 0f));
                Vector3 fw = d.transform.forward;
                d.SetBlade(d.bladeRange.y); d.SetRipper(d.ripperRange.y);
                Physics.SyncTransforms();
                for (int i = 0; i < 300; i++) { Vector3 np = d.transform.position + fw * 0.02f; np.y = site.SurfaceY(np); d.transform.position = np; d.Work(1f, 0.02f); }
                d.SetRipper(d.ripperRange.x);
                Vector3 bk = st - fw * 3f; bk.y = site.SurfaceY(bk); d.transform.position = bk;
                d.SetBlade(-0.2f);
                for (int i = 0; i < 450; i++) { Vector3 np = d.transform.position + fw * 0.02f; np.y = site.SurfaceY(np); d.transform.position = np; d.Work(1f, 0.02f); site.Relax(4000); }
                site.SettleNow();
            }
            Collider terrain = FindFirstObjectByType<TerrainCollider>();
            for (int k = 0; k < dozers.Count; k++)
            {
                var d = dozers[k];
                Vector3 start = new Vector3(70f + k * 30f, 0f, 0f); start.y = site.SurfaceY(start) + 0.3f;
                d.transform.SetPositionAndRotation(start, Quaternion.Euler(0f, 180f, 0f));
                Vector3 fwd = d.transform.forward;
                Vector3 mound = start + fwd * 9f; mound.y = site.SurfaceY(mound);
                for (float off = -4f; off <= 4.01f; off += 1f)
                    site.Deposit(mound + d.transform.right * off, new MaterialLoad(2.2f, 0f));
                site.SettleNow();
                float moundH = site.SurfaceY(mound) - mound.y;
                d.SetBlade(d.bladeRange.y); d.SetRipper(d.ripperRange.x);
                var rb = d.GetComponent<Rigidbody>();
                rb.isKinematic = false;
                Physics.SyncTransforms();
                for (int i = 0; i < 60; i++) yield return new WaitForFixedUpdate();
                d.TestDrive(1f);
                Vector3 p0 = d.transform.position; float maxY = p0.y;
                var cols = d.GetComponentsInChildren<Collider>();
                for (int i = 0; i < 50 * 9; i++)
                {
                    yield return new WaitForFixedUpdate(); maxY = Mathf.Max(maxY, d.transform.position.y);
                    if (i % 25 == 0)
                    {
                        var sb = new System.Text.StringBuilder();
                        foreach (var c in cols)
                        {
                            if (c == null || c.isTrigger || !c.enabled || terrain == null) continue;
                            if (Physics.GetIgnoreCollision(c, terrain)) continue;
                            if (Physics.ComputePenetration(c, c.transform.position, c.transform.rotation, terrain, terrain.transform.position, terrain.transform.rotation, out _, out float dist))
                                sb.Append($" {c.name}({c.GetType().Name[0]}) {dist:0.00}");
                        }
                        log.AppendLine($"INFO  {d.displayName} t={i / 50f:0.0} kin {rb.isKinematic} buried {d.Buried} {d.BuryDepth:0.00} heap {d.HeapVolume:0.0} rip {d.RipperDepth:0.00} along {Vector3.Dot(d.transform.position - p0, fwd):0.00} up {d.transform.position.y - p0.y:0.00} pitch {Vector3.SignedAngle(Vector3.ProjectOnPlane(d.transform.forward, Vector3.up), d.transform.forward, d.transform.right):0} v {d.ForwardSpeed:0.00} touch {d.Suspension.Touching}/{d.Suspension.Contacts} hits:{sb}");
                    }
                }
                d.TestDrive(0f);
                float went = Vector3.Dot(d.transform.position - p0, fwd);
                Check(went > 11f && maxY > p0.y + moundH * 0.4f && d.transform.up.y > 0.85f,
                    $"{d.displayName}: drives over a {moundH:0.00} m berm ({went:0.0} m in 9 s, climbed {maxY - p0.y:0.00} m, upright {d.transform.up.y:0.00})");
                rb.isKinematic = true;
                d.transform.position += Vector3.down * 80f;
            }
        }

        /// <summary>Rocks as real objects in buckets and beds, spreading with the bucket, burying a machine.</summary>
        IEnumerator Update3Tests()
        {
            var site = DigSite.Instance;
            MiniExcavator ex = null;
            foreach (var e in FindObjectsByType<MiniExcavator>(FindObjectsSortMode.None)) if (e.displayName.Contains("5 t")) ex = e;
            var truck = FindFirstObjectByType<DumpPickup>();
            Check(ex != null && FindFirstObjectByType<Bulldozer>() is Bulldozer dz0 && dz0.HasRipper && FindFirstObjectByType<FrontLoader>() is FrontLoader fl0 && fl0.skidSteer,
                  "the starting machines are the new models (5 t excavator, ripper dozer, track loader)");
            if (ex == null || truck == null) yield break;

            // ---- a rock rolls into the bucket, rides along, and tips out into the truck bed
            var erb = ex.GetComponent<Rigidbody>(); erb.isKinematic = true;
            erb.interpolation = RigidbodyInterpolation.None; // teleported: no smoothing from where it was
            Vector3 at = new Vector3(40f, 0f, -132f); at.y = site.SurfaceY(at);
            ex.transform.SetPositionAndRotation(at, Quaternion.identity);
            ex.SetPose(-5f, -70f, -40f, 0f);
            Physics.SyncTransforms();
            for (int i = 0; i < 3; i++) yield return null;
            var cc = ex.GetComponent<ClumpContainer>();
            Vector3 tip = ex.bucketTip.position;
            Vector3 rp = tip + ex.transform.forward * 1.2f; rp.y = site.SurfaceY(rp) + 0.12f;
            var rock = Boulder.Spawn(rp, RockShell.On ? 0.11f : 0.16f, false); // (one that really fits in the 5 t's little bucket)
            log.AppendLine($"INFO  ex {ex.displayName} at {ex.transform.position} tip {tip} rock spawned {rock.transform.position} buried {ex.Buried}");
            for (int i = 0; i < 5; i++) yield return new WaitForFixedUpdate();
            log.AppendLine($"INFO  rock r {rock.radius:0.00} v {rock.volume:0.000} embedded {rock.embedded} dist {Vector3.Distance(rock.transform.position, ex.bucketTip.position) - rock.radius:0.00} bucket load {ex.bucketLoad.volume:0.00}/{ex.bucketCapacity:0.00} cc {cc != null} rocks {Boulder.All.Count}");
            if (!RockShell.On)
            {
                var got = cc.Scoop(ex.bucketTip.position, 2f, ex.bucketCapacity);
                Check(got == rock && rock.Held && cc.HeldRocks == 1, $"a {rock.volume:0.00} m³ rock rolls into the bucket ({cc.HeldRocks} held)");
            }
            // lift it up and swing over the truck: it rides along in the bucket
            log.AppendLine($"INFO  bucket mouth {cc.Mouth} half {cc.Half} up {cc.MouthUp:0.00} held {rock.Held}");
            for (float t = 0f; t < 2f; t += Time.deltaTime) { float u = Mathf.SmoothStep(0f, 1f, t / 2f); ex.SetPose(Mathf.Lerp(-5f, 40f, u), Mathf.Lerp(-70f, -60f, u), Mathf.Lerp(-40f, -110f, u), 0f); yield return null; }
            ex.SetPose(40f, -60f, -110f, 0f);
            for (int i = 0; i < 40; i++) yield return null;
            if (RockShell.On)
            {
                // (rocks aren't picked up by magic any more: this one is laid in the raised bucket, clear of the ground;
                // see RockTests for scooping one up off the ground)
                rock.transform.position = cc.BoxCenter; rock.GetComponent<Rigidbody>().linearVelocity = Vector3.zero;
                Physics.SyncTransforms();
                for (int i = 0; i < 40; i++) yield return new WaitForFixedUpdate();
                Check(cc.InMouth(rock.transform.position, rock.radius), $"a {rock.volume:0.000} m³ rock lies in the bucket, on its steel ({cc.Explain(rock.transform.position)})");
            }
            log.AppendLine($"INFO  raised: up {cc.MouthUp:0.00} held {rock.Held}");
            float inBucket = Vector3.Distance(rock.transform.position, ex.bucketTip.position);
            Check((rock.Held || cc.InMouth(rock.transform.position, rock.radius)) && inBucket < 1.2f, $"the rock rides in the raised bucket ({inBucket:0.00} m from the teeth)");
            var trb = truck.GetComponent<Rigidbody>(); trb.isKinematic = true;
            truck.SetTilt(0f); truck.load = default;
            // (the bed goes under where the load comes out of the bucket, which is a little out past the teeth)
            Vector3 bucketPos = ex.DumpAim;
            truck.transform.SetPositionAndRotation(new Vector3(bucketPos.x, at.y + 0.1f, bucketPos.z) - truck.transform.forward * 0f, Quaternion.Euler(0f, 90f, 0f));
            Vector3 bedC = truck.bedVolume.transform.TransformPoint(truck.bedVolume.center);
            truck.transform.position += new Vector3(bucketPos.x - bedC.x, 0f, bucketPos.z - bedC.z);
            Physics.SyncTransforms();
            var tcc = truck.GetComponent<ClumpContainer>();
            {
                // the driver sees where the load will land: a green ring in the truck bed
                var pi = FindFirstObjectByType<PlayerInteractor>();
                ex.Interact(pi);
                erb.isKinematic = true;
                for (int i = 0; i < 10; i++) yield return null;
                var mk = ex.GetComponent<DumpMarker>();
                log.AppendLine($"INFO  marker {mk != null} occupied {ex.Occupied} tip {ex.bucketTip.position} ground {site.SurfaceY(ex.bucketTip.position):0.00}");
                Check(mk != null && mk.Visible && mk.OverReceiver, $"dump marker shows the load will land in the truck (visible {mk != null && mk.Visible}, over truck {mk != null && mk.OverReceiver})");
                yield return ShotAt(ex.transform.position + new Vector3(4f, 3.5f, -4f), bucketPos, "Screenshots/rock_in_bucket.png");
                ex.Exit();
                erb.isKinematic = true;
                ex.transform.SetPositionAndRotation(at, Quaternion.identity);
                Physics.SyncTransforms();
                yield return null;
            }
            // open the bucket: the rock slides out and drops into the bed
            for (float t = 0f; t < 1.5f; t += Time.deltaTime) { ex.SetPose(40f, -60f, Mathf.Lerp(-110f, 25f, t / 1.0f), 0f); yield return null; }
            log.AppendLine($"INFO  after dump: held {rock.Held} rock at {rock.transform.position} bed {bedC} bed half {(tcc != null ? tcc.Half : Vector3.zero)} bed up {(tcc != null ? tcc.MouthUp : 0f):0.00}");
            for (int i = 0; i < 120 && !(tcc != null && tcc.HeldRocks > 0); i++) yield return new WaitForFixedUpdate();
            log.AppendLine($"INFO  later: rock at {rock.transform.position}");
            Check(!rock.Held || (tcc != null && tcc.HeldRocks == 1), "dumping tips the rock out of the bucket");
            Check(tcc != null && tcc.HeldRocks == 1, $"the rock lands in the truck bed and rides there ({(tcc != null ? tcc.HeldRocks : 0)} in the bed)");
            yield return ShotAt(truck.transform.position + new Vector3(3.5f, 3.5f, -3.5f), bedC, "Screenshots/rock_in_bed.png");
            // tip the box: out it comes
            for (float t = 0f; t < 2f; t += Time.deltaTime) { truck.SetTilt(Mathf.Lerp(0f, truck.maxTilt, t / 1.2f)); yield return null; }
            for (int i = 0; i < 60; i++) yield return new WaitForFixedUpdate();
            Check(rock != null && !rock.Held && tcc.HeldRocks == 0, $"tipping the box dumps the rock out ({(rock != null ? rock.transform.position.y - site.SurfaceY(rock.transform.position) : -1f):0.00} m above the ground)");
            truck.SetTilt(0f);
            truck.transform.position += Vector3.right * 15f;
            ex.SetPose(10f, -70f, 0f, 0f);

            // ---- spreading: swing the bucket through a heap of loose dirt
            Vector3 heap = ex.transform.position + ex.transform.forward * 3.2f; heap.y = site.SurfaceY(heap);
            MaterialTransfer.PourInstant(heap + Vector3.up * 2f, MaterialLoad.Mix(2.5f, 0f, 0f, 0f, 0f), null);
            site.SettleNow();
            float peak0 = site.SurfaceY(heap);
            // bucket down into the heap, curled flat, then swing back and forth
            float reachBoom = -10f;
            ex.SetPose(reachBoom, -80f, -60f, -35f);
            for (int i = 0; i < 5; i++) yield return null;
            float spread = 0f;
            for (int pass = 0; pass < 4; pass++)
                for (float t = 0f; t < 1.2f; t += Time.deltaTime)
                {
                    ex.TestControl(new MiniExcavator.Inputs { swing = pass % 2 == 0 ? 1f : -1f, boom = -0.15f });
                    spread += ex.LastSpread;
                    yield return null;
                }
            ex.TestControl(null);
            site.SettleNow();
            float peak1 = site.SurfaceY(heap);
            Check(spread > 0.2f && peak1 < peak0 - 0.1f, $"swinging the bucket through a heap spreads it ({spread:0.00} m³ moved, heap {peak0 - at.y:0.00} → {peak1 - at.y:0.00} m high)");
            yield return ShotAt(heap + new Vector3(5f, 4f, -5f), heap, "Screenshots/bucket_spread.png");

            // ---- bury the dozer: backfill dirt all round it, it stays put instead of floating up
            var dz = FindFirstObjectByType<Bulldozer>();
            var drb = dz.GetComponent<Rigidbody>();
            Vector3 pit = new Vector3(78f, 0f, -140f); pit.y = site.SurfaceY(pit);
            log.AppendLine($"INFO  burial spot in the dig site: {site.Contains(pit)}");
            drb.isKinematic = false;
            dz.transform.SetPositionAndRotation(pit + Vector3.up * 0.5f, Quaternion.identity);
            drb.linearVelocity = Vector3.zero;
            Physics.SyncTransforms();
            for (int i = 0; i < 150; i++) yield return new WaitForFixedUpdate();
            float y0 = dz.transform.position.y;
            var bounds = new Bounds(dz.transform.position, Vector3.zero);
            foreach (var r in dz.GetComponentsInChildren<MeshRenderer>()) bounds.Encapsulate(r.bounds);
            // dirt poured in rings round it, rising past the tracks
            for (int layer = 0; layer < 6; layer++)
            {
                for (float a = 0f; a < 360f; a += 12f)
                {
                    Vector3 d = Quaternion.Euler(0f, a, 0f) * Vector3.forward;
                    Vector3 q = bounds.center + new Vector3(d.x * (bounds.extents.x + 0.6f), 0f, d.z * (bounds.extents.z + 0.6f));
                    q.y = site.SurfaceY(q) + 0.3f;
                    MaterialTransfer.PourInstant(q, MaterialLoad.Mix(0.35f, 0f, 0f, 0f, 0f), null);
                }
                site.SettleNow();
                for (int i = 0; i < 30; i++) yield return new WaitForFixedUpdate();
            }
            for (int i = 0; i < 60; i++) yield return null;
            float rise = dz.transform.position.y - y0;
            log.AppendLine($"INFO  dozer {dz.BuryDebug} at {dz.transform.position} contains {site.Contains(dz.transform.position)} ground beside {site.SurfaceY(bounds.center + new Vector3(bounds.extents.x + 0.6f, 0f, 0f)) - y0:0.00} bounds {bounds}");
            Check(dz.Buried && rise < 0.25f, $"backfilled dozer is buried and stays put (buried {dz.Buried}, {dz.BuryDepth:0.00} m of dirt round it, moved up {rise:0.00} m)");
            yield return ShotAt(dz.transform.position + new Vector3(9f, 6f, -9f), dz.transform.position, "Screenshots/buried_dozer.png");
            // dig it out (remove the dirt round it): it's free again
            for (int pass = 0; pass < 4; pass++)
            {
                for (float x = -bounds.extents.x - 3.5f; x <= bounds.extents.x + 3.5f; x += 0.5f)
                    for (float z = -bounds.extents.z - 3.5f; z <= bounds.extents.z + 3.5f; z += 0.5f)
                    {
                        if (Mathf.Abs(x) < bounds.extents.x && Mathf.Abs(z) < bounds.extents.z) continue;
                        Vector3 q = new Vector3(bounds.center.x + x, y0 - 0.3f, bounds.center.z + z);
                        DigSite.DigAnywhere(q, 0.5f, 5f);
                    }
                site.SettleNow();
            }
            for (float t = 0f; t < 0.8f; t += Time.deltaTime) yield return null;
            Check(!dz.Buried, $"dug out, the dozer is free again ({dz.BuryDepth:0.00} m of dirt left round it)");
        }

        /// <summary>Multiplayer state without Steam: each machine's state copied onto a second copy that only shows it.</summary>
        IEnumerator NetSyncTests()
        {
            var site = DigSite.Instance;
            var dealer = FindFirstObjectByType<VehicleDealer>();
            var types = new System.Collections.Generic.Dictionary<System.Type, VehicleDealer.Listing>();
            foreach (var l in dealer.listings)
                if (l.prefab != null && l.prefab.GetComponent<VehicleBase>() is VehicleBase vb0 && !types.ContainsKey(vb0.GetType())) types[vb0.GetType()] = l;
            int k = 0;
            foreach (var kv in types)
            {
                Vector3 at = new Vector3(30f + k * 14f, 0f, -150f); at.y = site.SurfaceY(at); k++;
                var a = Instantiate(kv.Value.prefab, at + Vector3.up * 0.4f, Quaternion.identity).GetComponent<VehicleBase>();
                var b = Instantiate(kv.Value.prefab, at + Vector3.right * 6f + Vector3.up * 0.4f, Quaternion.identity).GetComponent<VehicleBase>();
                b.SetNetRemote(true);
                yield return null;
                // pose the owner's copy
                if (a is MiniExcavator ex) { ex.SetPose(25f, -60f, -30f, 40f); ex.SetBlade(-10f); ex.bucketLoad = MaterialLoad.Mix(ex.bucketCapacity * 0.7f, 2f, 0f, 0f, 0f); }
                if (a is FrontLoader fl) { fl.SetPose(20f, -20f); fl.bucketLoad = MaterialLoad.Mix(fl.bucketCapacity * 0.6f, 1f, 0f, 0f, 0f); }
                if (a is MotorGrader gr) gr.SetBlade(5f, 3f, -20f, 0.4f, 10f);
                if (a is Bulldozer dz) dz.SetBlade(0.6f);
                if (a is DumpPickup tr) { tr.SetTilt(20f); tr.load = MaterialLoad.Mix(tr.capacity * 0.5f, 3f, 0f, 0f, 0f); }
                bool threw = false;
                for (float t = 0f; t < 1.5f; t += Time.deltaTime)
                {
                    var ms = new System.IO.MemoryStream();
                    a.NetWrite(new System.IO.BinaryWriter(ms));
                    ms.Position = 0;
                    try { b.NetRead(new System.IO.BinaryReader(ms)); } catch (System.Exception e) { threw = true; log.AppendLine("INFO  " + e); }
                    if (ms.Position != ms.Length) { threw = true; log.AppendLine($"INFO  {a.GetType().Name} read {ms.Position} of {ms.Length} bytes"); }
                    yield return null;
                }
                // compare every moving part's local rotation / position
                var ta = a.GetComponentsInChildren<Transform>(); var tb = b.GetComponentsInChildren<Transform>();
                float worst = 0f; string worstName = "";
                for (int i = 0; i < ta.Length && i < tb.Length; i++)
                {
                    float d = Quaternion.Angle(ta[i].localRotation, tb[i].localRotation);
                    string nm = ta[i].name;
                    bool joint = nm.Contains("Pivot") || nm.Contains("Upper") || nm.Contains("Hinge") || nm.Contains("Drawbar") || nm.Contains("Circle") || nm.Contains("Frame");
                    if (!joint) continue; // wheels, camera mount: they move on their own
                    if (d > 1f) log.AppendLine($"INFO    {nm} differs {d:0.0}°");
                    if (d > worst) { worst = d; worstName = nm; }
                }
                log.AppendLine($"INFO  worst: {worstName}");
                float la = a is MiniExcavator e1 ? e1.bucketLoad.volume : a is FrontLoader f1 ? f1.bucketLoad.volume : a is DumpPickup d1 ? d1.load.volume : 0f;
                float lb = b is MiniExcavator e2 ? e2.bucketLoad.volume : b is FrontLoader f2 ? f2.bucketLoad.volume : b is DumpPickup d2 ? d2.load.volume : 0f;
                var rb = b.GetComponent<Rigidbody>();
                Check(!threw && worst < 2f && Mathf.Abs(la - lb) < 0.03f * Mathf.Max(la, 0.01f) && rb.isKinematic,
                      $"{a.GetType().Name} ({kv.Value.name}) state copies over the network (worst joint {worst:0.0}°, load {la:0.00}/{lb:0.00} m³)");
                // a friend driving it: you can't get in
                b.NetRemoteDriven = true;
                Check(b.Prompt.Contains("driving"), $"{a.GetType().Name} copy says your friend is driving it");
                b.SetNetRemote(false);
                Check(!b.GetComponent<Rigidbody>().isKinematic && !b.NetRemoteDriven, $"{a.GetType().Name} runs locally again when the friend leaves");
                Destroy(a.gameObject); Destroy(b.gameObject);
            }
            // ground: changed cells are recorded, written and read back
            site.TakeChangedCells(false);
            Vector3 p = new Vector3(40f, 0f, -170f); p.y = site.SurfaceY(p);
            float before = site.SurfaceY(p);
            DigSite.DigAnywhere(p + Vector3.down * 0.3f, 0.8f, 0.5f);
            var cells = site.TakeChangedCells(false);
            float after = site.SurfaceY(p);
            var ms2 = new System.IO.MemoryStream(); var w2 = new System.IO.BinaryWriter(ms2);
            foreach (int c in cells) site.WriteCell(w2, c);
            site.SettleNow();
            site.TakeChangedCells(false);
            ms2.Position = 0;
            site.ReadCells(new System.IO.BinaryReader(ms2), cells.Count);
            var echo = site.TakeChangedCells(false);
            Check(cells.Count > 0 && ms2.Length == cells.Count * DigSite.NetCellBytes && Mathf.Abs(site.SurfaceY(p) - after) < 0.05f && after < before - 0.01f,
                  $"dug ground is recorded for the network ({cells.Count} cells, {ms2.Length / 1024f:0.0} KB) and reads back ({before:0.00} → {after:0.00} → {site.SurfaceY(p):0.00} m)");
            Check(echo.Count == 0, $"ground received from a friend isn't sent back out ({echo.Count} echoed)");
            yield return null;
        }

        /// <summary>Skid steers, motor grader, excavator dozer blades, and the moving cab controls.</summary>
        IEnumerator Fleet2Tests()
        {
            var site = DigSite.Instance;
            var dealer = FindFirstObjectByType<VehicleDealer>();
            Check(site != null && dealer != null, "dig site and dealer present");
            if (site == null || dealer == null) yield break;
            var skids = new System.Collections.Generic.List<FrontLoader>();
            MotorGrader grader = null;
            var exs = new System.Collections.Generic.List<MiniExcavator>();
            int k = 0;
            foreach (var l in dealer.listings)
            {
                if (l.prefab == null) continue;
                bool skid = l.prefab.GetComponent<FrontLoader>() is FrontLoader fl0 && fl0.skidSteer;
                bool gr = l.prefab.GetComponent<MotorGrader>() != null;
                bool ex = l.prefab.GetComponent<ExcavatorLinkage>() != null && (l.name.Contains("20") || l.name.Contains("5 t"));
                if (!skid && !gr && !ex) continue;
                Vector3 at = new Vector3(30f + k * 22f, 0f, -120f); at.y = site.SurfaceY(at); k++;
                var go = Instantiate(l.prefab, at + Vector3.up * 0.4f, Quaternion.identity);
                if (skid) skids.Add(go.GetComponent<FrontLoader>());
                if (gr) grader = go.GetComponent<MotorGrader>();
                if (ex) exs.Add(go.GetComponent<MiniExcavator>());
            }
            MiniExcavator mini = null;
            foreach (var m in FindObjectsByType<MiniExcavator>(FindObjectsSortMode.None)) if (m.GetComponent<ExcavatorLinkage>() == null) mini = m;
            Check(skids.Count == 3 && grader != null, $"dealer sells 3 skid steers ({skids.Count}) and a grader ({grader != null})");
            for (int i = 0; i < 150; i++) yield return new WaitForFixedUpdate();

            // skid steers: bucket down, drive into the dirt, the bucket fills; raise the arms and the load stays in
            foreach (var s in skids)
            {
                var rb = s.GetComponent<Rigidbody>();
                Check(s.transform.up.y > 0.9f, $"{s.displayName} sits upright");
                s.SetPose(-90f, 0f);
                s.bucketLoad = default;
                for (int i = 0; i < 10; i++) yield return null;
                s.TestDrive(0.6f);
                for (float t = 0f; t < 5f && s.bucketLoad.volume < s.bucketCapacity * 0.95f; t += Time.deltaTime)
                {
                    s.Work(Mathf.Max(0.3f, s.ForwardSpeed), -0.3f, Time.deltaTime);
                    yield return null;
                }
                s.TestDrive(0f);
                float filled = s.bucketLoad.volume;
                log.AppendLine($"INFO  {s.displayName}: arm {s.Arm:0} (min {s.armRange.x:0}), edge {s.bucketTip.position.y - site.SurfaceY(s.bucketTip.position):0.00} m vs ground, speed {s.ForwardSpeed:0.00}");
                for (float t = 0f; t < 2.5f; t += Time.deltaTime) { s.SetPose(s.Arm + 20f * Time.deltaTime, Mathf.Max(s.tiltRange.x, s.Tilt - 30f * Time.deltaTime)); yield return null; }
                Check(filled > s.bucketCapacity * 0.5f && s.bucketLoad.volume > filled * 0.8f,
                      $"{s.displayName} fills its bucket ({filled:0.00} / {s.bucketCapacity:0.00} m³) and keeps it raised ({s.bucketLoad.volume:0.00})");
                yield return ShotAt(s.transform.position + s.transform.right * 4f + s.transform.forward * 4f + Vector3.up * 2.2f, s.transform.position + Vector3.up * 0.8f,
                    $"Screenshots/skid_{s.displayName.Split(' ')[0]}_{skids.IndexOf(s)}.png");
            }

            // grader: blade angled and dropped, drive forward, it cuts and windrows dirt
            if (grader != null)
            {
                Check(grader.transform.up.y > 0.9f, $"{grader.displayName} sits upright");
                grader.SetBlade(-9f, 0f, 30f, 0f, 5f);
                grader.TestDrive(0.7f);
                float cut = 0f;
                for (float t = 0f; t < 4f; t += Time.deltaTime)
                {
                    grader.Operate(0f, -0.3f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, Time.deltaTime);
                    cut += grader.CutRate * Time.deltaTime;
                    yield return null;
                }
                grader.TestDrive(0f);
                Check(cut > 0.05f, $"grader blade cuts and moves dirt ({cut:0.00} m³)");
                var g = grader.transform;
                yield return ShotAt(g.position + g.right * 9f + g.forward * 6f + Vector3.up * 4f, g.position + Vector3.up * 1f, "Screenshots/grader.png");
                yield return ShotAt(g.position - g.right * 7f - g.forward * 3f + Vector3.up * 3f, g.position + g.forward * 2f, "Screenshots/grader_blade.png");
            }

            // excavator dozer blades: blade down, track forward pushes dirt, reverse drags it back
            if (mini != null) exs.Insert(0, mini);
            foreach (var e in exs)
            {
                if (e.blade == null) { Check(false, $"{e.displayName} has a dozer blade"); continue; }
                var rb = e.GetComponent<Rigidbody>();
                Vector3 at = e.transform.position; at.x += 0f; at.z += 30f; at.y = site.SurfaceY(at);
                rb.isKinematic = true; e.transform.SetPositionAndRotation(at + Vector3.up * 0.3f, Quaternion.identity); Physics.SyncTransforms();
                rb.isKinematic = false;
                e.SetPose(30f, -40f, 0f, 0f);
                e.SetBlade(-30f);
                for (int i = 0; i < 60; i++) yield return new WaitForFixedUpdate();
                float fwd = 0f, back = 0f;
                for (float t = 0f; t < 3f; t += Time.deltaTime) { e.TestControl(new MiniExcavator.Inputs { tracks = 1f, blade = -0.2f }); fwd += e.LastBladeMoved; yield return null; }
                for (float t = 0f; t < 2f; t += Time.deltaTime) { e.TestControl(new MiniExcavator.Inputs { tracks = -1f, blade = -0.2f }); back += e.LastBladeMoved; yield return null; }
                e.TestControl(new MiniExcavator.Inputs { swing = 1f });
                var cc = e.Controls3D;
                Quaternion r0 = cc != null && cc.leftStick != null ? cc.leftStick.localRotation : Quaternion.identity;
                for (int i = 0; i < 20; i++) yield return null;
                float stickMove = cc != null && cc.leftStick != null ? Quaternion.Angle(r0, cc.leftStick.localRotation) : 0f;
                e.TestControl(null);
                Check(fwd > 0.01f, $"{e.displayName} blade pushes dirt driving forward ({fwd:0.00} m³), reverse drags {back:0.00} m³ (blade {e.BladeAngle:0}°)");
                Check(cc != null && stickMove > 3f, $"{e.displayName} cab joystick moves with the swing control ({stickMove:0}°)");
                yield return ShotAt(e.transform.position + e.transform.right * 4f * e.sizeScale + e.transform.forward * 5f * e.sizeScale + Vector3.up * 2f * e.sizeScale,
                    e.transform.position + e.transform.forward * 1.5f * e.sizeScale, $"Screenshots/ex_blade_{exs.IndexOf(e)}.png");
            }

            // seated driver reaches the pilot controls
            var pi = FindFirstObjectByType<PlayerInteractor>();
            var body = pi != null ? pi.GetComponent<FPSBase.Player.PlayerBody>() : null;
            var seatTests = new System.Collections.Generic.List<VehicleBase>();
            foreach (var e in exs) if (e.displayName.Contains("20")) seatTests.Add(e);
            if (skids.Count > 0) seatTests.Add(skids[skids.Count - 1]);
            if (grader != null) seatTests.Add(grader);
            if (body != null && body.rig != null)
                foreach (var v in seatTests)
                {
                    var vrb = v.GetComponent<Rigidbody>(); vrb.isKinematic = true;
                    v.Interact(pi);
                    for (int i = 0; i < 30; i++) yield return null;
                    var cc = v.Controls3D;
                    float d = cc != null && cc.rightGrip != null && body.rig.RightHand != null ? Vector3.Distance(body.rig.RightHand.position, cc.rightGrip.position) : 99f;
                    Check(d < 0.2f, $"driver's right hand is on the {v.displayName} control ({d:0.00} m)");
                    Transform eye = null;
                    foreach (var t in v.GetComponentsInChildren<Transform>(true)) if (t.name == "CabView") eye = t;
                    if (eye != null)
                        yield return ShotAt(eye.position + v.transform.right * -1.6f + v.transform.forward * 1.3f + Vector3.up * 0.2f, eye.position - Vector3.up * 0.4f + v.transform.forward * 0.2f,
                            $"Screenshots/cab_{seatTests.IndexOf(v)}.png");
                    v.Exit();
                    for (int i = 0; i < 5; i++) yield return null;
                }
        }

        /// <summary>Holding stick in, swing, curl and boom up together (through the real key reading): all four move.</summary>
        IEnumerator MultiControlTests()
        {
            MiniExcavator ex = null;
            foreach (var v in VehicleBase.All) if (v is MiniExcavator m && (ex == null || m.displayName.Contains("20"))) ex = m;
            var pi = FindFirstObjectByType<PlayerInteractor>();
            if (ex == null || pi == null) { Check(false, "an excavator to test the controls on"); yield break; }
            ex.SetPose(15f, -90f, -40f, 0f);
            Quaternion u0 = ex.upper.localRotation, b0 = ex.boomPivot.localRotation, s0 = ex.stickPivot.localRotation, k0 = ex.bucketPivot.localRotation;
            ex.Interact(pi);
            for (int i = 0; i < 5; i++) yield return null;
            Controls.TestHeld[GameAction.StickIn] = 1f; Controls.TestHeld[GameAction.SwingLeft] = 1f;
            Controls.TestHeld[GameAction.ExBucketCurl] = 1f; Controls.TestHeld[GameAction.BoomUp] = 1f;
            for (float t = 0f; t < 0.6f; t += Time.deltaTime) yield return null;
            var inp = ex.LastInputs;
            Controls.TestHeld.Clear();
            float du = Quaternion.Angle(u0, ex.upper.localRotation), db = Quaternion.Angle(b0, ex.boomPivot.localRotation);
            float ds = Quaternion.Angle(s0, ex.stickPivot.localRotation), dk = Quaternion.Angle(k0, ex.bucketPivot.localRotation);
            log.AppendLine($"INFO  four at once: inputs boom {inp.boom:0.0} stick {inp.stick:0.0} bucket {inp.bucket:0.0} swing {inp.swing:0.0}; moved swing {du:0.0} boom {db:0.0} stick {ds:0.0} bucket {dk:0.0} deg");
            Check(inp.boom > 0.5f && inp.stick < -0.5f && inp.bucket < -0.5f && inp.swing < -0.5f, "excavator: four controls held at once all register");
            Check(du > 2f && db > 2f && ds > 2f && dk > 2f, "excavator: swing, boom, stick and bucket all move at the same time");
            ex.Exit();
            for (int i = 0; i < 5; i++) yield return null;
        }

        /// <summary>
        /// The bucket cuts the ground in its own shape (no steel buried in drawn dirt), scoops only through its
        /// mouth, shoves dirt with its back; the ground pushes back on a bucket, arm or blade forced into it.
        /// </summary>
        /// <summary>Every excavator (the 150 t shovel too) tips a full bucket out: the clumps in it carry on as the
        /// falling clods, as big and the same colour, not fresh smaller clods of the load's mix.</summary>
        IEnumerator DumpClodTests()
        {
            var site = DigSite.Instance;
            var dealer = FindFirstObjectByType<VehicleDealer>();
            int k = 0;
            foreach (var l in dealer.listings)
            {
                if (l.prefab == null || l.prefab.GetComponent<ExcavatorLinkage>() == null) continue;
                var e = Instantiate(l.prefab, new Vector3(0f, -50f, 0f), Quaternion.identity).GetComponent<MiniExcavator>();
                if (e == null) continue;
                var rb = e.GetComponent<Rigidbody>();
                Vector3 at = new Vector3(-25f + k * 40f, 0f, -150f); at.y = site.SurfaceY(at);
                rb.isKinematic = true;
                e.transform.SetPositionAndRotation(at + Vector3.up * 0.2f, Quaternion.identity);
                e.SetPose(40f, -40f, -120f, 0f);
                e.fuel = e.fuelCapacity;
                Physics.SyncTransforms();
                yield return null;
                rb.isKinematic = false;
                e.bucketLoad = MaterialLoad.Mix(e.bucketCapacity * 0.9f, 0f, 0.15f, 0.2f, 0.25f);
                for (int i = 0; i < 90; i++) yield return null;
                var cc = e.GetComponentInChildren<ClumpContainer>();
                int clumps = cc != null ? cc.Count : 0, h0 = ClumpContainer.HandedOut, f0 = DirtGrains.FreshFromContainer;
                float v0 = e.bucketLoad.volume;
                for (float t = 0f; t < 4f && e.bucketLoad.volume > v0 * 0.05f; t += Time.deltaTime)
                {
                    e.TestControl(new MiniExcavator.Inputs { bucket = 1f });
                    yield return null;
                }
                e.TestControl(null);
                int handed = ClumpContainer.HandedOut - h0, fresh = DirtGrains.FreshFromContainer - f0;
                log.AppendLine($"INFO  dump {e.displayName}: {clumps} clumps in the bucket, {handed} carried on as the falling clods, {fresh} pours fell as fresh clods instead; {v0 - e.bucketLoad.volume:0.00} of {v0:0.00} m3 out");
                Check(clumps == 0 || (handed >= clumps / 2 && fresh <= Mathf.Max(1, handed / 10)), $"{e.displayName}: tipping the bucket out, the clods falling are the ones that were in it, as big and the same colour ({handed} of {clumps} handed on, {fresh} fresh pours)");
                // where it landed: no field of spikes while the clods sink in (each sinking clod used to put all its
                // dirt into the one square under it). Three bucketfuls onto the same heap, watched for a while.
                Vector3 under = e.bucketTip.position; under.y = 0f;
                float worstSpike = 0f, worstAt = 0f;
                for (int round = 0; round < 3; round++)
                {
                    if (round > 0)
                    {
                        e.TestControl(null);
                        e.SetPose(40f, -40f, -120f, 0f);
                        e.bucketLoad = MaterialLoad.Mix(e.bucketCapacity * 0.9f, 0f, 0.15f, 0.2f, 0.25f);
                        for (int i = 0; i < 60; i++) yield return null;
                        for (float t = 0f; t < 4f && e.bucketLoad.volume > v0 * 0.05f; t += Time.deltaTime) { e.TestControl(new MiniExcavator.Inputs { bucket = 1f }); yield return null; }
                        e.TestControl(null);
                    }
                    for (float t = 0f; t < (round == 2 ? 12f : 4f); t += Time.deltaTime)
                    {
                        yield return null;
                        if (Time.frameCount % 10 != 0) continue;
                        float c = site.Cell, r2 = 2f * c, reach = 3f * Mathf.Max(1f, e.sizeScale);
                        for (float x = -reach; x <= reach; x += c)
                            for (float z = -reach; z <= reach; z += c)
                            {
                                Vector3 p = under + new Vector3(x, 0f, z);
                                float hh = site.SurfaceY(p), nb = float.MinValue;
                                for (int a = 0; a < 8; a++) { float ang = a * Mathf.PI / 4f; nb = Mathf.Max(nb, site.SurfaceY(p + new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * r2)); }
                                if (hh - nb > worstSpike) { worstSpike = hh - nb; worstAt = round * 100 + t; }
                            }
                    }
                }
                log.AppendLine($"INFO  dump {e.displayName}: three bucketfuls on one heap: tallest spike {worstSpike:0.00} m over the ground round it (round {(int)(worstAt / 100) + 1}, {worstAt % 100:0.0} s after tipping), {DirtGrains.Live} clods still out");
                Check(worstSpike < 0.25f, $"{e.displayName}: tipped out, the dirt lands as a heap, not a field of spikes ({worstSpike:0.00} m tallest)");
                e.bucketLoad = default;
                Destroy(e.gameObject); k++;
                DirtGrains.ClearAll();
                yield return null;
            }
        }

        /// <summary>The 150 t shovel digs and dumps beside itself five times over: the ground round about never stands
        /// up in a field of thin spikes (they used to appear and slump away again over a minute).</summary>
        /// <summary>Rocks lying about the map, and a bucket that really scoops one up: it rolls in over the lip, rides
        /// along on a swing (friction holding it), and slides out when the bucket's opened. Nothing snaps in.</summary>
        /// <summary>Trees: they stand still till something knocks them; a dozer pushes one over, it falls, its branches snap, it dents the ground; digging under one fells it; a save keeps them down.</summary>
        IEnumerator TreeTests()
        {
            var site = DigSite.Instance;
            // ---- trees about
            FPSBase.World.KnockTree.ClearAll();
            for (int i = 0; i < 2; i++) yield return null;
            int made = FPSBase.World.KnockTree.Scatter();
            int inField = 0, pines = 0;
            foreach (var t in FPSBase.World.KnockTree.All) { if (site.Contains(t.Base)) inField++; if (t.pine) pines++; }
            Check(made >= 100 && inField >= 25, $"trees stand about the dig field and the hills round it ({made} put down, {inField} in the field, {pines} pines)");
            for (float t = 0f; t < 4f; t += Time.deltaTime) yield return null;
            int down = 0, leaning = 0;
            foreach (var t in FPSBase.World.KnockTree.All) { if (t.Down) down++; else if (t.Lean > 0.3f) leaning++; }
            Check(down == 0 && leaning == 0, $"they stand still, none falling or leaning by themselves ({down} down, {leaning} leaning)");
            FPSBase.World.KnockTree.ClearAll();
            yield return null;

            // ---- a dozer drives into a pine and pushes it over
            var dealer = FindFirstObjectByType<VehicleDealer>();
            Bulldozer d = null;
            foreach (var l in dealer.listings)
                if (l.prefab != null && l.prefab.GetComponent<Bulldozer>() != null) { d = Instantiate(l.prefab, new Vector3(0f, -50f, 0f), Quaternion.identity).GetComponent<Bulldozer>(); break; }
            if (d == null) { Check(false, "a dozer to push a tree with"); yield break; }
            var drb = d.GetComponent<Rigidbody>();
            drb.isKinematic = true;
            Vector3 st = new Vector3(120f, 0f, -150f); st.y = site.SurfaceY(st);
            d.transform.SetPositionAndRotation(st + Vector3.up * 0.3f, Quaternion.identity);
            d.SetBlade(0.5f);
            Physics.SyncTransforms();
            yield return null;
            drb.isKinematic = false;
            for (int i = 0; i < 60; i++) yield return new WaitForFixedUpdate();
            Vector3 foot = st + Vector3.forward * 10f; foot.y = site.SurfaceY(foot);
            var tree = FPSBase.World.KnockTree.Make(foot, true, 1.1f, 77, 0f);
            float footY0 = foot.y;
            float dented0 = FPSBase.World.KnockTree.Dented;
            for (int i = 0; i < 20; i++) yield return new WaitForFixedUpdate();
            d.fuel = d.fuelCapacity;
            d.TestDrive(1f);
            float tPush = 0f, leanMax = 0f;
            for (; tPush < 14f && !tree.Down; tPush += Time.deltaTime) { leanMax = Mathf.Max(leanMax, tree.Lean); yield return null; }
            d.TestDrive(0f);
            log.AppendLine($"INFO  tree: pushed {tPush:0.0} s, leaned up to {leanMax:0.0} deg, biggest push at its foot {tree.MaxMoment / 1000f:0} kN m (its roots hold {FPSBase.World.KnockTree.RootMoment * tree.size * tree.size * tree.size / 1000f:0} kN m), dozer at {d.transform.position}");
            Check(tree.Down, $"driving a dozer into a pine pushes it over: the roots give ({tPush:0.0} s, leaned {leanMax:0.0} deg first)");
            if (!tree.Down) { Destroy(d.gameObject); yield break; }
            for (float t = 0f; t < 1.2f; t += Time.deltaTime) { d.TestDrive(-1f); yield return null; }
            d.TestDrive(0f);
            for (float t = 0f; t < 6f; t += Time.deltaTime) yield return null;
            float tilt = Vector3.Angle(tree.transform.up, Vector3.up);
            float speed = tree.Body.linearVelocity.magnitude;
            int broke = tree.BrokenBranches;
            log.AppendLine($"INFO  tree down: tilted {tilt:0} deg, moving {speed:0.00} m/s, {broke} of {tree.branches.Count} branches snapped off, trunk at {tree.transform.position} (foot was {foot})");
            Check(tilt > 60f && speed < 0.5f, $"it falls and lies on the ground ({tilt:0} deg over, still moving {speed:0.00} m/s)");
            Check(broke >= 1 && broke < tree.branches.Count, $"landing snaps some branches off, not all ({broke} of {tree.branches.Count})");
            float dentVol = FPSBase.World.KnockTree.Dented - dented0;
            log.AppendLine($"INFO  ground: {dentVol * 1000f:0} L pressed or shoved, the foot {(site.SurfaceY(foot) - footY0) * 100f:0.0} cm");
            Check(dentVol > 0.02f, $"it dents the dig field where it lands, and its roots tear up the ground at its foot ({dentVol * 1000f:0} L moved)");
            Destroy(d.gameObject);
            yield return null;

            // ---- a 20 t excavator swings its arm into a tree and knocks it over
            {
                MiniExcavator ex = null;
                foreach (var l in dealer.listings)
                    if (l.prefab != null && l.prefab.GetComponent<MiniExcavator>() != null && l.prefab.GetComponent<MiniExcavator>().displayName.Contains("20 t"))
                    { ex = Instantiate(l.prefab, new Vector3(0f, -50f, 0f), Quaternion.identity).GetComponent<MiniExcavator>(); break; }
                if (ex != null)
                {
                    var erb = ex.GetComponent<Rigidbody>();
                    Vector3 at = new Vector3(60f, 0f, -110f); at.y = site.SurfaceY(at);
                    erb.isKinematic = true;
                    ex.transform.SetPositionAndRotation(at + Vector3.up * 0.2f, Quaternion.identity);
                    ex.SetPose(0f, -40f, -60f, 0f);
                    ex.fuel = ex.fuelCapacity;
                    Physics.SyncTransforms();
                    yield return null;
                    erb.isKinematic = false;
                    for (int i = 0; i < 60; i++) yield return new WaitForFixedUpdate();
                    Vector3 tip = ex.bucketTip.position, c0 = ex.transform.position;
                    Vector3 reach = tip - c0; reach.y = 0f;
                    var hitTrees = new System.Collections.Generic.List<FPSBase.World.KnockTree>();
                    foreach (float a in new[] { 50f, -50f })
                    {
                        Vector3 fp = c0 + Quaternion.Euler(0f, a, 0f) * (reach * 0.8f); fp.y = site.SurfaceY(fp);
                        hitTrees.Add(FPSBase.World.KnockTree.Make(fp, false, 1f, 90 + hitTrees.Count, 0f));
                    }
                    for (int i = 0; i < 20; i++) yield return new WaitForFixedUpdate();
                    float tSw = 0f;
                    bool anyDown() { foreach (var h in hitTrees) if (h.Down) return true; return false; }
                    for (; tSw < 10f && !anyDown(); tSw += Time.deltaTime) { ex.TestControl(new MiniExcavator.Inputs { swing = 1f }); yield return null; }
                    ex.TestControl(null);
                    float mm = 0f; foreach (var h in hitTrees) mm = Mathf.Max(mm, h.MaxMoment);
                    Check(anyDown(), $"swinging a 20 t excavator's arm into a tree knocks it over ({tSw:0.0} s swinging, biggest push at its foot {mm / 1000f:0} kN m, its roots hold {FPSBase.World.KnockTree.RootMoment / 1000f:0} kN m)");
                    Destroy(ex.gameObject);
                    foreach (var h in hitTrees) if (h != null) Destroy(h.gameObject);
                    yield return null;
                }
            }

            // ---- digging out from under a tree fells it
            Vector3 f2 = new Vector3(150f, 0f, -110f); f2.y = site.SurfaceY(f2);
            var t2 = FPSBase.World.KnockTree.Make(f2, false, 1f, 78, 0f);
            for (int i = 0; i < 20; i++) yield return new WaitForFixedUpdate();
            for (int i = 0; i < 6; i++) site.Dig(f2 + Vector3.right * (0.4f * i - 1f) + Vector3.down * 1.2f, 1.2f, 3f);
            site.Flush(9999);
            for (float t = 0f; t < 2f && !t2.Down; t += Time.deltaTime) yield return null;
            Check(t2.Down, $"digging the ground out from under a tree fells it (the ground {f2.y - site.SurfaceY(f2):0.00} m down at its foot)");
            FPSBase.World.KnockTree.ClearAll();
            yield return null;

            // ---- a save keeps the fallen ones down, where they lie
            FPSBase.World.KnockTree.Scatter();
            FPSBase.World.KnockTree pick = null;
            foreach (var t in FPSBase.World.KnockTree.All) if (site.Contains(t.Base)) { pick = t; break; }
            pick.Fall(Vector3.right, 0.6f);
            for (float t = 0f; t < 5f; t += Time.deltaTime) yield return null;
            Vector3 grew = pick.Base, lay = pick.transform.position;
            string err = SaveGame.Save("smoke test trees", SaveGame.Mode.SinglePlayer);
            var listed = SaveGame.List(SaveGame.Mode.SinglePlayer).Find(x => x.name == "smoke test trees");
            FPSBase.World.KnockTree.ResetAll();
            yield return null;
            bool stoodUp = true;
            foreach (var t in FPSBase.World.KnockTree.All) if (t.Down) stoodUp = false;
            string loadErr = "never finished";
            if (listed != null) yield return SaveGame.Load(listed.path, e => loadErr = e);
            FPSBase.World.KnockTree back = null; int downAfter = 0;
            foreach (var t in FPSBase.World.KnockTree.All) if (t.Down) { downAfter++; if ((t.Base - grew).sqrMagnitude < 0.25f) back = t; }
            float off = back != null ? Vector3.Distance(back.transform.position, lay) : 99f;
            Check(err == null && loadErr == null && stoodUp && back != null && downAfter == 1 && off < 0.3f,
                $"a save keeps a fallen tree down where it lay ({err ?? "saved"}, {loadErr ?? "loaded"}, {downAfter} down, {off:0.00} m from where it lay)");
            if (listed != null) SaveGame.Delete(listed);
            FPSBase.World.KnockTree.ClearAll();
            yield return null;
        }

        IEnumerator RockTests()
        {
            var site = DigSite.Instance;
            // ---- rocks lying about
            Boulder.ClearScattered();
            for (int i = 0; i < 2; i++) yield return null;
            int made = Boulder.Scatter();
            int inField = 0; float big = 0f;
            foreach (var b in Boulder.All) if (b != null && b.name == "Boulder" && !b.embedded) { if (site.Contains(b.transform.position)) inField++; big = Mathf.Max(big, b.radius); }
            Check(made >= 50 && inField >= 20, $"rocks and boulders lie about the dig field and the land round it ({made} put down, {inField} in the field, biggest {big * 2f:0.0} m across)");
            float sink = 0f, fast = 0f;
            for (float t = 0f; t < 6f; t += Time.deltaTime) yield return null;
            int lost = 0; string fastWhere = "";
            foreach (var b in Boulder.All)
            {
                if (b == null || b.embedded) continue;
                var rb0 = b.GetComponent<Rigidbody>();
                if (rb0.linearVelocity.magnitude > fast) fastWhere = $"r {b.radius:0.00} at {b.transform.position} (in the field {site.Contains(b.transform.position)}), moved {Vector3.Distance(b.transform.position, b.Born):0.0} m";
                fast = Mathf.Max(fast, rb0.linearVelocity.magnitude);
                if (Physics.Raycast(b.transform.position + Vector3.up * 50f, Vector3.down, out var gh, 200f, ~0, QueryTriggerInteraction.Ignore) && gh.collider.GetComponent<Boulder>() == null)
                    sink = Mathf.Max(sink, gh.point.y - b.transform.position.y);
                if (b.transform.position.y < -55f) lost++;
            }
            log.AppendLine($"INFO  rocks: {Boulder.Scattered} lying about after 6 s, fastest still moving {fast:0.00} m/s, deepest below the ground {sink:0.00} m, {lost} fell out of the world; the fastest {fastWhere}");
            Check(Boulder.Scattered >= made - 2 && fast < 0.5f && lost == 0, $"they lie still where they are, none falling through the ground (fastest {fast:0.00} m/s, {Boulder.Scattered} of {made} still there)");
            Boulder.ClearScattered();
            yield return null;

            // ---- a 20 t scoops a rock up for real
            var dealer = FindFirstObjectByType<VehicleDealer>();
            MiniExcavator e = null;
            foreach (var l in dealer.listings)
                if (l.prefab != null && l.prefab.GetComponent<MiniExcavator>() != null && l.prefab.GetComponent<MiniExcavator>().displayName.Contains("20 t"))
                { e = Instantiate(l.prefab, new Vector3(0f, -50f, 0f), Quaternion.identity).GetComponent<MiniExcavator>(); break; }
            Check(e != null && e.GetComponent<RockShell>() != null, "the 20 t excavator's bucket is steel plates a rock can lie in");
            if (e == null) yield break;
            var rb = e.GetComponent<Rigidbody>();
            var cc = e.GetComponent<ClumpContainer>();
            float rr = 0.24f;
            Vector3 pick = Vector3.zero; Boulder rock = null; bool inAfter = false;
            for (int run = 0; run < 2; run++)
            {
                // (first a dry run where the teeth go, then the same stroke with a rock lying in their way)
                Vector3 at = new Vector3(-25f + run * 16f, 0f, -122f);
                at.y = site.SurfaceY(at);
                DirtGrains.ClearAll();
                rb.isKinematic = true;
                e.transform.SetPositionAndRotation(at + Vector3.up * 0.2f, Quaternion.identity);
                e.SetPose(10f, -70f, -60f, 0f);
                e.bucketLoad = default; e.fuel = e.fuelCapacity;
                Physics.SyncTransforms();
                yield return null;
                rb.isKinematic = false; rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero;
                for (int i = 0; i < 40; i++) yield return new WaitForFixedUpdate();
                if (run == 1)
                {
                    Vector3 rp = e.transform.TransformPoint(pick); rp.y = site.SurfaceY(rp) + rr * 0.6f;
                    rock = Boulder.Spawn(rp, rr, false);
                    for (int i = 0; i < 30; i++) yield return new WaitForFixedUpdate();
                }
                for (float t = 0f; t < 6f && !site.IsUnderground(e.bucketTip.position + Vector3.down * 0.2f); t += Time.deltaTime)
                {
                    e.TestControl(new MiniExcavator.Inputs { boom = -1f });
                    yield return null;
                }
                var path = new System.Collections.Generic.List<Vector3>();
                for (float t = 0f; t < 3f; t += Time.deltaTime)
                {
                    e.TestControl(new MiniExcavator.Inputs { stick = -1f, boom = -0.1f });
                    yield return null;
                    path.Add(e.transform.InverseTransformPoint(e.bucketTip.position));
                    if (run == 1 && rock != null && Time.frameCount % 20 == 0 && t < 1.5f)
                        log.AppendLine($"INFO    t {t:0.00}: rock moved {Vector3.Distance(rock.transform.position, rock.Born):0.00}, {rock.transform.position.y - site.SurfaceY(rock.transform.position):0.00} over the ground, touching {rock.LastHit}, load {e.bucketLoad.volume:0.00}, tip {e.bucketTip.position - rock.transform.position} from it, bucket local {cc.Explain(rock.transform.position).Split(',')[0]}");
                }
                // curl it in and lift it out of the ground
                for (float t = 0f; t < 1.6f; t += Time.deltaTime) { e.TestControl(new MiniExcavator.Inputs { bucket = -1f, stick = -0.3f }); yield return null; }
                for (float t = 0f; t < 2f; t += Time.deltaTime) { e.TestControl(new MiniExcavator.Inputs { boom = 1f, bucket = -0.3f }); yield return null; }
                e.TestControl(null);
                for (int i = 0; i < 30; i++) yield return null;
                // (early in the stroke, while the bucket still has room: once it's full, the heap in front of it shoves
                // a rock along the ground ahead of it like a blade would)
                if (run == 0) { pick = path[Mathf.Clamp(path.Count / 6, 0, path.Count - 1)]; continue; }
                if (rock != null) log.AppendLine($"INFO  rock scoop: rock {Vector3.Distance(rock.transform.position, rock.Born):0.00} m from where it lay, {rock.transform.position.y - site.SurfaceY(rock.transform.position):0.00} m over the ground, bucket {cc.Explain(rock.transform.position)}, mouth up {cc.MouthUp:0.00}, load {e.bucketLoad.volume:0.00}");
                inAfter = rock != null && cc.InBox(rock.transform.position, rock.radius);
                Check(inAfter, $"dragging the bucket in under a {rock.radius * 2f:0.00} m rock and curling scoops it up: it rolls in over the lip and lies in the bucket (in the box {inAfter}, on the steel {rock != null && rock.InBucket != null})");
            }
            if (rock != null && !inAfter)
            {
                // (put it in, so the rest still gets checked)
                rock.transform.position = cc.BoxCenter; rock.GetComponent<Rigidbody>().linearVelocity = Vector3.zero;
                Physics.SyncTransforms();
                for (int i = 0; i < 40; i++) yield return new WaitForFixedUpdate();
            }
            if (rock == null) { Destroy(e.gameObject); yield break; }
            // ---- swing round with it: friction holds it in
            float y0 = e.transform.eulerAngles.y;
            Vector3 r0 = rock.transform.position;
            for (float t = 0f; t < 3f; t += Time.deltaTime) { e.TestControl(new MiniExcavator.Inputs { swing = 1f }); yield return null; }
            e.TestControl(null);
            for (int i = 0; i < 30; i++) yield return null;
            bool stayed = cc.InBox(rock.transform.position, rock.radius);
            Vector3 moved = rock.transform.position - r0; moved.y = 0f;
            Check(stayed && moved.magnitude > 1f, $"swinging round with it, it rides along in the bucket (moved {moved.magnitude:0.0} m, still in {stayed})");
            // ---- tip the bucket open: it slides out
            float upAtOut = 1f; bool gone = false;
            for (float t = 0f; t < 4f && !gone; t += Time.deltaTime)
            {
                e.TestControl(new MiniExcavator.Inputs { bucket = 1f });
                yield return null;
                if (!cc.InBox(rock.transform.position, rock.radius * 2f)) { gone = true; upAtOut = cc.MouthUp; }
            }
            e.TestControl(null);
            log.AppendLine($"INFO  rock slid out with the mouth facing {Mathf.Acos(Mathf.Clamp(upAtOut, -1f, 1f)) * Mathf.Rad2Deg:0} deg from straight up");
            Check(gone, $"opening the bucket tips the rock out (it slid out {gone})");
            for (int i = 0; i < 90; i++) yield return new WaitForFixedUpdate();
            Check(rock != null && rock.transform.position.y > site.SurfaceY(rock.transform.position) - rock.radius, "it falls to the ground and lies on it");
            if (rock != null) Destroy(rock.gameObject);
            Destroy(e.gameObject);
            yield return null;
        }

        IEnumerator BigDigSpikeTests()
        {
            var site = DigSite.Instance;
            var dealer = FindFirstObjectByType<VehicleDealer>();
            GameObject pf = null; foreach (var l in dealer.listings) if (l.name.Contains("150")) pf = l.prefab;
            if (pf == null) { Check(false, "found the 150 t shovel"); yield break; }
            var e = Instantiate(pf, new Vector3(0f, -50f, 0f), Quaternion.identity).GetComponent<MiniExcavator>();
            var rb = e.GetComponent<Rigidbody>();
            bool old = !DirtGrains.SinkSpread;
            Vector3 at = new Vector3(old ? 40f : 120f, 0f, -150f); at.y = site.SurfaceY(at);
            DirtGrains.ClearAll();
            rb.isKinematic = true;
            e.transform.SetPositionAndRotation(at + Vector3.up * 0.2f, Quaternion.identity);
            e.SetPose(10f, -70f, -60f, 0f);
            e.bucketLoad = default; e.fuel = e.fuelCapacity;
            Physics.SyncTransforms();
            yield return null;
            rb.isKinematic = false;
            for (int i = 0; i < 40; i++) yield return new WaitForFixedUpdate();
            float worst = 0f, worstT = 0f; int refused0 = DirtGrains.CutRefused, most = 0; float t0 = Time.time;
            float nextLook = 0f;
            IEnumerator Look()
            {
                if (Time.time < nextLook) yield break;
                nextLook = Time.time + 0.5f;
                float c = site.Cell, r2 = 2f * c;
                for (float x = -15f; x <= 15f; x += c * 2f)
                    for (float z = -6f; z <= 24f; z += c * 2f)
                    {
                        Vector3 p = at + new Vector3(x, 0f, z);
                        if (!site.Contains(p)) continue;
                        float hh = site.SurfaceY(p), nb = float.MinValue;
                        for (int a = 0; a < 8; a++) { float ang = a * Mathf.PI / 4f; nb = Mathf.Max(nb, site.SurfaceY(p + new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * r2)); }
                        if (hh - nb > worst) { worst = hh - nb; worstT = Time.time - t0; }
                    }
            }
            IEnumerator Hold(MiniExcavator.Inputs inp, float secs, System.Func<bool> until = null)
            {
                for (float t = 0f; t < secs && (until == null || !until()); t += Time.deltaTime)
                {
                    e.TestControl(inp); yield return null;
                    most = Mathf.Max(most, DirtGrains.Live);
                    yield return Look();
                }
                e.TestControl(new MiniExcavator.Inputs());
            }
            for (int cyc = 0; cyc < 5; cyc++)
            {
                yield return Hold(new MiniExcavator.Inputs { boom = -1f }, 5f, () => site.IsUnderground(e.bucketTip.position + Vector3.down * 0.25f * e.sizeScale));
                yield return Hold(new MiniExcavator.Inputs { stick = -1f, bucket = -0.6f, boom = -0.15f }, 6f, () => e.bucketLoad.volume >= e.bucketCapacity * 0.95f);
                yield return Hold(new MiniExcavator.Inputs { bucket = -1f, boom = 1f }, 2.5f);
                yield return Hold(new MiniExcavator.Inputs { swing = 1f, boom = 0.3f }, 4f, () => Mathf.Abs(Mathf.DeltaAngle(e.SwingAngle, 70f)) < 5f);
                yield return Hold(new MiniExcavator.Inputs { bucket = 1f, stick = 0.5f }, 4f, () => e.bucketLoad.volume < e.bucketCapacity * 0.05f);
                yield return Hold(new MiniExcavator.Inputs { swing = -1f, stick = 1f }, 4f, () => Mathf.Abs(Mathf.DeltaAngle(e.SwingAngle, 0f)) < 5f);
            }
            yield return Hold(new MiniExcavator.Inputs(), 10f);
            e.TestControl(null);
            log.AppendLine($"INFO  big dig 150 t{(old ? " (OLD: Update 66)" : "")}: five dig-and-dump cycles, up to {most} clods out, cut dirt with no room to be clods {DirtGrains.CutRefused - refused0} times, tallest thin spike {worst:0.00} m ({worstT:0} s in)");
            yield return ShotAt(at + new Vector3(-14f, 7f, -10f), at + new Vector3(0f, 0f, 10f), old ? "Screenshots/bigdig_old.png" : "Screenshots/bigdig.png");
            if (!old) Check(worst < 0.35f, $"the 150 t digging and dumping over and over: no field of thin spikes round it ({worst:0.00} m tallest)");
            Destroy(e.gameObject);
            DirtGrains.ClearAll();
            yield return null;
        }

        /// <summary>Every excavator digs in and pulls its bucket towards itself (empty and open, then full): the dirt it
        /// shoves or heaps up comes off as clods, the ground beside the steel never stands up in a spike.</summary>
        IEnumerator SpikeTests()
        {
            var site = DigSite.Instance;
            var dealer = FindFirstObjectByType<VehicleDealer>();
            int k = 0;
            foreach (var l in dealer.listings)
            {
                if (l.prefab == null || l.prefab.GetComponent<ExcavatorLinkage>() == null) continue;
                var e = Instantiate(l.prefab, new Vector3(0f, -50f, 0f), Quaternion.identity).GetComponent<MiniExcavator>();
                if (e == null) continue;
                var rb = e.GetComponent<Rigidbody>();
                for (int full = 0; full < 2; full++)
                {
                    Vector3 at = new Vector3(-25f + k * 40f + full * 18f, 0f, -186f); // (along the south edge of the dig field)
                    if (!site.Contains(at)) { log.AppendLine($"INFO  spike: no room for {e.displayName}"); continue; }
                    at.y = site.SurfaceY(at);
                    DirtGrains.ClearAll();
                    rb.isKinematic = true;
                    e.transform.SetPositionAndRotation(at + Vector3.up * 0.2f, Quaternion.identity);
                    e.SetPose(10f, -70f, -60f, 0f);
                    e.bucketLoad = default; e.fuel = e.fuelCapacity;
                    Physics.SyncTransforms();
                    yield return null;
                    rb.isKinematic = false; rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero;
                    for (int i = 0; i < 40; i++) yield return new WaitForFixedUpdate();
                    // the ground ahead of the machine as it was
                    float reach = 9f * e.sizeScale, stepG = 0.5f * Mathf.Max(0.5f, e.sizeScale);
                    var spots = new System.Collections.Generic.List<(Vector3 p, float y)>();
                    for (float zz = 0f; zz <= reach; zz += stepG) for (float xx = -2.5f * e.sizeScale; xx <= 2.5f * e.sizeScale; xx += stepG)
                        { Vector3 q = at + new Vector3(xx, 0f, zz); spots.Add((q, site.SurfaceY(q))); }
                    for (float t = 0f; t < 6f && !site.IsUnderground(e.bucketTip.position + Vector3.down * 0.25f * e.sizeScale); t += Time.deltaTime)
                    {
                        e.TestControl(new MiniExcavator.Inputs { boom = -1f });
                        if (full == 1) e.bucketLoad = new MaterialLoad(e.bucketCapacity, 0f);
                        yield return null;
                    }
                    float clods = 0f; int refused0 = DirtGrains.CutRefused;
                    for (float t = 0f; t < 5f; t += Time.deltaTime)
                    {
                        e.TestControl(new MiniExcavator.Inputs { stick = -1f, boom = -0.15f });
                        yield return null;
                        clods = Mathf.Max(clods, DirtGrains.Live);
                    }
                    e.TestControl(null);
                    for (int i = 0; i < 30; i++) yield return null;
                    float rise = 0f; Vector3 where = at;
                    foreach (var (q, y) in spots) { float d = site.SurfaceY(q) - y; if (d > rise) { rise = d; where = q; } }
                    // then while the shoved clods sink in: no field of thin spikes (a big clod sinking used to put all
                    // its dirt into the one square under it, many metres tall, until it slumped a minute later)
                    float thin = 0f;
                    for (float t = 0f; t < 10f; t += Time.deltaTime)
                    {
                        yield return null;
                        if (Time.frameCount % 15 != 0) continue;
                        float c = site.Cell, r2 = 2f * c;
                        foreach (var (q, y) in spots)
                            for (float ox = 0f; ox < stepG; ox += c * 2f)
                                for (float oz = 0f; oz < stepG; oz += c * 2f)
                                {
                                    Vector3 pp = q + new Vector3(ox, 0f, oz);
                                    float hh = site.SurfaceY(pp), nb = float.MinValue;
                                    for (int a = 0; a < 8; a++) { float ang = a * Mathf.PI / 4f; nb = Mathf.Max(nb, site.SurfaceY(pp + new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * r2)); }
                                    thin = Mathf.Max(thin, hh - nb);
                                }
                    }
                    log.AppendLine($"INFO  spike {e.displayName} {(full == 1 ? "full" : "empty")}{(DirtGrains.SinkSpread ? "" : " (OLD: sinking clods into one square)")}: tallest thin spike while the clods sank in {thin:0.00} m; cut dirt with no room to be clods {DirtGrains.CutRefused - refused0} times");
                    Check(!DirtGrains.SinkSpread || thin < 0.3f, $"{e.displayName}: the clods it shoved sink in without standing the ground up in thin spikes ({thin:0.00} m)");
                    log.AppendLine($"INFO  spike {e.displayName} {(full == 1 ? "full bucket" : "empty bucket")} pulled in{(MiniExcavator.ClodsAhead ? "" : " (OLD: shoved dirt straight onto the ground)")}: highest the ground rose {rise:0.00} m ({Vector3.Distance(where, at):0.0} m out), up to {clods:0} clods, load {e.bucketLoad.volume / e.bucketCapacity * 100f:0}%");
                    Check(!MiniExcavator.ClodsAhead || rise < Mathf.Max(0.5f, 0.45f * e.sizeScale), $"{e.displayName}: pulling the {(full == 1 ? "full" : "empty")} bucket in through the dirt doesn't stand the ground up in a spike (it rose {rise:0.00} m at most)");
                }
                e.bucketLoad = default;
                Destroy(e.gameObject); k++;
                yield return null;
            }
            DirtGrains.ClearAll();
        }

        /// <summary>Every excavator pressed down flat with its weight, on unbroken and on loose dirt: the weight alone
        /// doesn't fill the bucket (a big one pressed into loose dirt used to fill in a couple of frames).</summary>
        IEnumerator PressProbe()
        {
            var site = DigSite.Instance;
            var dealer = FindFirstObjectByType<VehicleDealer>();
            int k = 0;
            foreach (var l in dealer.listings)
            {
                if (l.prefab == null || l.prefab.GetComponent<ExcavatorLinkage>() == null) continue;
                var e = Instantiate(l.prefab, new Vector3(0f, -50f, 0f), Quaternion.identity).GetComponent<MiniExcavator>();
                if (e == null) continue;
                var rb = e.GetComponent<Rigidbody>();
                for (int loose = 0; loose < 2; loose++)
                    foreach (var (bk, stickIn, tag) in new[] { (-100f, 0f, "boom only"), (-100f, -0.25f, "boom + some stick"), (-40f, 0f, "bucket curled a bit") })
                    {
                        Vector3 at = new Vector3(30f + k * 22f, 0f, -60f + loose * 30f + (bk > -90f ? 15f : 0f) + stickIn * 20f); at.y = site.SurfaceY(at);
                        rb.isKinematic = true;
                        e.transform.SetPositionAndRotation(at + Vector3.up * 0.2f, Quaternion.identity);
                        e.SetPose(10f, -70f, bk, 0f);
                        e.bucketLoad = default; e.fuel = e.fuelCapacity;
                        Physics.SyncTransforms();
                        yield return null;
                        if (loose == 1)
                        {
                            Vector3 under = e.bucketTip.position; under.y = site.SurfaceY(under);
                            MaterialTransfer.PourInstant(under + Vector3.up * 2f, MaterialLoad.Mix(1.5f * e.sizeScale * e.sizeScale, 0f, 0f, 0f, 0f), null);
                            site.SettleNow();
                        }
                        rb.isKinematic = false; rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero;
                        for (int i = 0; i < 80; i++) yield return new WaitForFixedUpdate();
                        e.bucketLoad = default;
                        int pr = 0, sc = 0, n2 = 0; float lift = 0f, scoopedL = 0f, spreadL = 0f;
                        e.StatCut = e.StatLip = e.StatCaught = e.StatShoved = e.StatDirect = 0f; int live0 = DirtGrains.Live;
                        for (float t = 0f; t < 5f; t += Time.deltaTime)
                        {
                            e.TestControl(new MiniExcavator.Inputs { boom = -1f, stick = stickIn });
                            yield return null;
                            n2++; if (e.Pressing) pr++; if (e.LastScooping) sc++; lift = Mathf.Max(lift, e.Overload);
                            scoopedL += e.LastScooped; spreadL += e.LastSpread;
                        }
                        e.TestControl(new MiniExcavator.Inputs());
                        float full = e.bucketLoad.volume / e.bucketCapacity;
                        string where = $"{e.displayName} pressed down flat on {(loose == 1 ? "loose" : "unbroken")} ground, {tag}";
                        log.AppendLine($"INFO  {where}: bucket {full * 100f:0}% full ({scoopedL * 1000f:0} L scooped, {spreadL * 1000f:0} L shoved), pressing {pr}/{n2} frames, scooping {sc}/{n2}, lift {lift * 100f:0}%; cut {e.StatCut * 1000f:0} L, onto the lip {e.StatLip * 1000f:0}, caught {e.StatCaught * 1000f:0}, straight in {e.StatDirect * 1000f:0}, shoved {e.StatShoved * 1000f:0}, clods {live0} then {DirtGrains.Live}");
                        // the weight alone never fills it; dragging it a little fills it a little, never the lot in a moment
                        if (stickIn == 0f) Check(full < 0.03f, $"{where}: the weight alone puts nothing in the bucket ({full * 100f:0}% full)");
                        else Check(sc == 0 || full / sc < 0.05f, $"{where}: it only fills as the mouth slices through ({full * 100f:0}% in {sc} frames of scooping)");
                    }
                Destroy(e.gameObject); k++;
                yield return null;
            }
        }

        IEnumerator BucketTests()
        {
            var site = DigSite.Instance;
            var dealer = FindFirstObjectByType<VehicleDealer>();
            MiniExcavator e = null;
            foreach (var l in dealer.listings)
                if (l.prefab != null && l.prefab.GetComponent<MiniExcavator>() != null && l.name.Contains("5 t"))
                { e = Instantiate(l.prefab, new Vector3(0f, -50f, 0f), Quaternion.identity).GetComponent<MiniExcavator>(); break; }
            if (e == null) { Check(false, "a 5 t excavator for sale"); yield break; }
            Check(e.ShellPoints > 150 && e.bucketPivot.Find("Tool Teeth") != null, $"the bucket cuts with its whole shell ({e.ShellPoints} points) and the teeth have a hitbox of their own");
            var rb = e.GetComponent<Rigidbody>();
            Vector3 at = new Vector3(40f, 0f, -150f); at.y = site.SurfaceY(at);
            IEnumerator Place(float boom, float stick, float bucket)
            {
                e.TestControl(null);
                rb.isKinematic = true;
                e.transform.SetPositionAndRotation(at + Vector3.up * 0.2f, Quaternion.identity);
                e.SetPose(boom, stick, bucket, 0f);
                e.bucketLoad = default; e.fuel = 50f;
                Physics.SyncTransforms();
                yield return null;
                rb.isKinematic = false; rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero;
                for (int i = 0; i < 80; i++) yield return new WaitForFixedUpdate();
            }
            // ---- a dig cycle with the machine free on its tracks
            yield return Place(10f, -70f, 0f);
            float deepest = 0f, sumDeep = 0f, peak = 0f; int frames = 0, phase = 0, deepAt = 0, deepPhase = 0; string deepWhy = "";
            void Watch() { float d = e.DeepestInDirt(); if (d > deepest) { deepest = d; deepAt = frames; deepPhase = phase; deepWhy = $"load {e.bucketLoad.volume:0.000}, scooped {e.LastScooped * 1000f:0.0} L, shoved {e.LastSpread * 1000f:0.0} L, scooping {e.LastScooping}, past the firm ground {e.LastPenetration:0.000} m"; } sumDeep += d; frames++; peak = Mathf.Max(peak, e.bucketLoad.volume); }
            for (float t = 0f; t < 6f && !site.IsUnderground(e.bucketTip.position + Vector3.down * 0.25f * e.sizeScale); t += Time.deltaTime)
            { e.TestControl(new MiniExcavator.Inputs { boom = -1f }); yield return null; Watch(); }
            phase = 1;
            for (float t = 0f; t < 5f && e.bucketLoad.volume < e.bucketCapacity * 0.98f; t += Time.deltaTime)
            { e.TestControl(new MiniExcavator.Inputs { stick = -1f, bucket = -0.6f, boom = -0.15f }); yield return null; Watch(); }
            phase = 2;
            for (float t = 0f; t < 3f; t += Time.deltaTime)
            { e.TestControl(new MiniExcavator.Inputs { bucket = -1f, boom = 1f }); yield return null; Watch(); }
            e.TestControl(new MiniExcavator.Inputs());
            float avg = sumDeep / Mathf.Max(1, frames);
            log.AppendLine($"INFO  bucket dig: peak {peak:0.000} of {e.bucketCapacity:0.00} m3, steel under the dirt: deepest {deepest:0.000} m (frame {deepAt}, {(deepPhase == 0 ? "lowering" : deepPhase == 1 ? "digging" : "curling up")}: {deepWhy}), average {avg:0.000} m over {frames} frames");
            Check(peak > e.bucketCapacity * 0.6f, $"the bucket scoops a load ({peak / e.bucketCapacity * 100f:0}%)");
            Check(avg < 0.05f && deepest < 0.25f, $"the bucket stays out of the drawn dirt while digging (average {avg * 100f:0.0} cm, worst {deepest * 100f:0} cm)");
            yield return ShotAt(at + new Vector3(3f, 3f, 5f), e.bucketTip.position, "Screenshots/bucket_cut.png");

            // ---- swung sideways through a heap: it shoves the dirt, nothing jumps into the bucket
            yield return Place(10f, -70f, -60f);
            Vector3 heap = e.transform.position + e.transform.forward * 3.2f; heap.y = site.SurfaceY(heap);
            MaterialTransfer.PourInstant(heap + Vector3.up * 2f, MaterialLoad.Mix(1.5f, 0f, 0f, 0f, 0f), null);
            site.SettleNow();
            float peak0 = site.SurfaceY(heap);
            e.SetPose(-10f, -80f, -60f, -35f);
            for (int i = 0; i < 5; i++) yield return null;
            float spread = 0f, took = 0f;
            for (int pass = 0; pass < 2; pass++)
                for (float t = 0f; t < 1.2f; t += Time.deltaTime)
                {
                    e.TestControl(new MiniExcavator.Inputs { swing = pass % 2 == 0 ? 1f : -1f, boom = -0.15f });
                    yield return null;
                    spread += e.LastSpread; took += e.LastScooped;
                }
            e.TestControl(new MiniExcavator.Inputs());
            site.SettleNow();
            float peak1 = site.SurfaceY(heap);
            log.AppendLine($"INFO  bucket swung through a heap: {spread:0.00} m3 shoved, {took:0.00} m3 into the bucket, heap {peak0 - at.y:0.00} to {peak1 - at.y:0.00} m");
            Check(spread > 0.1f && peak1 < peak0 - 0.05f && took < spread * 0.5f,
                $"swung sideways the bucket shoves the heap along ({spread:0.00} m3 shoved, {took:0.00} m3 went in the bucket)");

            // ---- shoved straight down as hard as it goes (teeth first, then flat): it doesn't fill, barely digs
            Vector3 atWas = at;
            foreach (float bk in new[] { -40f, -100f })
            {
                at = atWas + Vector3.right * (bk < -50f ? 14f : 7f); at.y = site.SurfaceY(at); // (fresh ground each time)
                yield return Place(10f, -70f, bk);
                Vector3 under = e.bucketTip.position; float g0 = site.SurfaceY(under);
                float load = 0f;
                for (float t = 0f; t < 3f; t += Time.deltaTime)
                { e.TestControl(new MiniExcavator.Inputs { boom = -1f }); yield return null; load = Mathf.Max(load, e.bucketLoad.volume); }
                e.TestControl(new MiniExcavator.Inputs());
                float sunk = g0 - site.SurfaceY(under);
                log.AppendLine($"INFO  bucket at {bk:0} deg shoved straight down: {load * 1000f:0} L got in, ground there down {sunk:0.00} m, machine tilted {Vector3.Angle(e.transform.up, Vector3.up):0.0} deg");
                Check(load < e.bucketCapacity * 0.1f && sunk < 0.25f, $"shoving the bucket straight down (at {bk:0} deg) doesn't fill it or dig a hole ({load * 1000f:0} L in, {sunk * 100f:0} cm down)");
            }
            at = atWas;

            // ---- boom forced down with the bucket's back to the ground: the ground lifts the machine
            yield return Place(10f, -60f, 20f);
            float pitch0 = Vector3.Angle(e.transform.up, Vector3.up), over = 0f, pen = 0f;
            for (float t = 0f; t < 3f; t += Time.deltaTime)
            { e.TestControl(new MiniExcavator.Inputs { boom = -1f }); yield return null; over = Mathf.Max(over, e.Overload); pen = Mathf.Max(pen, e.LastPenetration); }
            float pitch1 = Vector3.Angle(e.transform.up, Vector3.up);
            e.TestControl(new MiniExcavator.Inputs());
            log.AppendLine($"INFO  boom forced down: push-back {over * 100f:0}% of the weight, steel {pen:0.00} m past where it may go, tilt {pitch0:0.0} to {pitch1:0.0} deg");
            Check(over > 0.15f && pen < 0.3f, $"forcing the bucket down into hard ground pushes the machine up ({over * 100f:0}% of its weight, {pen * 100f:0} cm in)");

            // ---- pressed down flat on dug (loose) dirt to take the weight off the tracks: lifts the machine, packs the dirt, shoves next to none
            at = atWas + Vector3.right * 21f; at.y = site.SurfaceY(at);
            yield return Place(10f, -70f, -100f);
            {
                Vector3 under = e.bucketTip.position; under.y = site.SurfaceY(under);
                MaterialTransfer.PourInstant(under + Vector3.up * 2f, MaterialLoad.Mix(1.2f, 0f, 0f, 0f, 0f), null);
                site.SettleNow();
                float g0 = site.SurfaceY(under), shoved = 0f, overL = 0f, worst = 0f; int pressed = 0, nf = 0;
                for (float t = 0f; t < 3f; t += Time.deltaTime)
                {
                    float t0 = Time.realtimeSinceStartup;
                    e.TestControl(new MiniExcavator.Inputs { boom = -1f });
                    yield return null;
                    worst = Mathf.Max(worst, Time.unscaledDeltaTime);
                    shoved += e.LastSpread + e.LastScooped; overL = Mathf.Max(overL, e.Overload); nf++;
                    if (e.Pressing) pressed++;
                }
                e.TestControl(new MiniExcavator.Inputs());
                float sunk = g0 - site.SurfaceY(under);
                log.AppendLine($"INFO  bucket pressed flat on loose dirt: pressing {pressed} of {nf} frames, {shoved * 1000f:0} L shoved or scooped, push-back {overL * 100f:0}% of the weight, ground there down {sunk:0.00} m, slowest frame {worst * 1000f:0} ms");
                Check(shoved < 0.3f && overL > 0.15f && sunk < 0.35f,
                    $"pressing the bucket down flat on loose dirt lifts the machine instead of shoving dirt ({overL * 100f:0}% of its weight, {shoved * 1000f:0} L moved, {sunk * 100f:0} cm down)");
            }
            at = atWas;

            // ---- the backfill blade pushed down: lifts the front, like on pavement
            if (e.HasBlade)
            {
                yield return Place(25f, -60f, -30f);
                float o = 0f;
                for (float t = 0f; t < 2f; t += Time.deltaTime)
                { e.TestControl(new MiniExcavator.Inputs { blade = -1f }); yield return null; o = Mathf.Max(o, e.Overload); }
                e.TestControl(new MiniExcavator.Inputs());
                Check(o > 0.1f, $"the 5 t blade pushed into the ground lifts the machine ({o * 100f:0}% of its weight)");
            }
            Destroy(e.gameObject);

            // ---- a dozer blade lowered into the ground while standing still
            foreach (var l in dealer.listings)
            {
                if (l.prefab == null || l.prefab.GetComponent<Bulldozer>() == null) continue;
                var d = Instantiate(l.prefab, new Vector3(0f, -50f, 0f), Quaternion.identity).GetComponent<Bulldozer>();
                var drb = d.GetComponent<Rigidbody>();
                drb.isKinematic = true;
                d.transform.SetPositionAndRotation(at + Vector3.up * 0.2f + Vector3.right * 12f, Quaternion.identity);
                d.SetBlade(0.2f);
                Physics.SyncTransforms();
                yield return null;
                drb.isKinematic = false;
                for (int i = 0; i < 80; i++) yield return new WaitForFixedUpdate();
                float p0 = Vector3.SignedAngle(Vector3.up, d.transform.up, d.transform.right), push = 0f;
                for (float t = 0f; t < 1.5f; t += Time.fixedDeltaTime) { d.SetBlade(d.BladeHeight - 0.6f * Time.fixedDeltaTime); yield return new WaitForFixedUpdate(); push = Mathf.Max(push, d.BladePushBack); }
                float p1 = Vector3.SignedAngle(Vector3.up, d.transform.up, d.transform.right);
                Check(push > 0.1f, $"{d.displayName}: the blade lowered into the ground lifts the front ({push * 100f:0}% of its weight, pitch {p0:0.0} to {p1:0.0} deg)");
                Destroy(d.gameObject);
                yield return null;
            }
        }

        /// <summary>
        /// The main menu's excavator: the 20 t digs the same spot over and over (boom down, crowd, curl out, swing
        /// round and tip), as behind the menu. After each cycle: the tallest point of dirt standing up over
        /// everything round it, near the trench.
        /// </summary>
        /// <summary>
        /// The wheel loader for real (physics on, wheels on the ground): all four wheels are drawn, driving the bucket
        /// into a heap fills it across its whole width, and curled and raised it carries the load across the yard.
        /// </summary>
        IEnumerator LoaderDigTests(string loaderName = "Wheel Loader")
        {
            var site = DigSite.Instance;
            var dealer = FindFirstObjectByType<VehicleDealer>();
            var pf = Prefab0(dealer, loaderName);
            if (pf == null) { Check(false, $"the dealer sells the {loaderName}"); yield break; }
            Vector3 st = new Vector3(60f, 0f, -150f); st.y = site.SurfaceY(st);
            var fl = Instantiate(pf, st + Vector3.up * 0.3f, Quaternion.identity).GetComponent<FrontLoader>();
            var rb = fl.GetComponent<Rigidbody>(); rb.isKinematic = false;
            int drawn = 0;
            foreach (var w in fl.wheelVisuals)
                if (w != null && w.GetComponentInChildren<MeshFilter>() is MeshFilter mf && mf.sharedMesh != null && mf.sharedMesh.vertexCount > 0
                    && w.GetComponentInChildren<MeshRenderer>() is MeshRenderer mr && mr.enabled) drawn++;
            Check(drawn == 4, $"the {fl.displayName} has all four wheels drawn ({drawn}/4)");
            for (int i = 0; i < 80; i++) yield return new WaitForFixedUpdate();
            float low = 99f, high = -99f;
            foreach (var w in fl.wheelVisuals) { float g = w.position.y - fl.wheelRadius - site.SurfaceY(w.position); low = Mathf.Min(low, g); high = Mathf.Max(high, g); }
            log.AppendLine($"INFO  loader tyres stand {low:0.00} .. {high:0.00} m off the ground");

            // a heap of loose dirt ahead
            Vector3 fwd = fl.transform.forward;
            Vector3 heapAt = fl.bucketTip.position + fwd * 4f;
            for (int i = 0; i < 8; i++) site.Deposit(new Vector3(heapAt.x, site.SurfaceY(heapAt), heapAt.z), MaterialLoad.Mix(0.75f, 0f, 0f, 0f, 0f), 1.6f);
            site.SettleNow();
            float heap0 = site.LooseVolume(heapAt, 3f, out _);
            float cap = fl.bucketCapacity;
            // arms down, bucket flat on the ground, drive in
            fl.SetPose(fl.armRange.x + 6f, 0f);
            Vector3 p0 = fl.transform.position;
            float t = 0f;
            fl.TestDrive(0.7f);
            for (; t < 8f && fl.bucketLoad.volume < cap * 0.95f; t += Time.deltaTime)
            {
                fl.Work(Mathf.Max(fl.ForwardSpeed, 0.6f * 0.7f), 0f, Time.deltaTime);
                yield return null;
            }
            float got = fl.bucketLoad.volume, went = Vector3.Dot(fl.transform.position - p0, fwd);
            // then curl it back while still in the heap, to the brim
            for (float c = 0f; c < 1.2f; c += Time.deltaTime)
            {
                fl.SetPose(fl.Arm, fl.Tilt - fl.tiltSpeed * Time.deltaTime);
                fl.Work(Mathf.Max(fl.ForwardSpeed, 0f), -1f, Time.deltaTime);
                yield return null;
            }
            fl.TestDrive(0f);
            float full = fl.bucketLoad.volume;
            float heap1 = site.LooseVolume(heapAt, 3f, out _);
            log.AppendLine($"INFO  loader into a {heap0:0.00} m³ heap: {got:0.00} of {cap:0.00} m³ in {t:0.0} s over {went:0.0} m, {full:0.00} after curling; heap now {heap1:0.00} m³ (took {heap0 - heap1:0.00}), front tyres {fl.wheelVisuals[0].position.y - site.SurfaceY(fl.wheelVisuals[0].position):0.00} m over the ground");
            Check(got > cap * 0.7f && t < 7f, $"driven into a heap with the bucket flat, the {fl.displayName} fills it ({got:0.00} of {cap:0.00} m³ in {t:0.0} s)");
            Check(full > cap * 0.9f, $"curled back in the heap, the bucket is full ({full:0.00} of {cap:0.00} m³)");
            Check(heap0 - heap1 > full * 0.6f, $"the dirt in the bucket came out of the heap ({heap0 - heap1:0.00} m³ gone from it)");

            // raised a little and carried: back out, drive across
            for (float c = 0f; c < 1.5f; c += Time.deltaTime)
            {
                fl.SetPose(fl.Arm + fl.armSpeed * Time.deltaTime, fl.Tilt);
                fl.Work(0f, 0f, Time.deltaTime);
                yield return null;
            }
            float carried0 = fl.bucketLoad.volume;
            float[] th = { -0.8f, 0f, 0.9f, 0f };
            float[] secs = { 2f, 1f, 3f, 1.5f };
            for (int s = 0; s < th.Length; s++)
            {
                fl.TestDrive(th[s]);
                for (float c = 0f; c < secs[s]; c += Time.deltaTime) { fl.Work(fl.ForwardSpeed, 0f, Time.deltaTime); yield return null; }
            }
            fl.TestDrive(0f);
            float lost = (carried0 - fl.bucketLoad.volume) / Mathf.Max(1e-4f, carried0);
            Check(lost < 0.12f, $"curled and raised, the loader carries its bucket across the yard ({carried0:0.00} m³, {lost * 100f:0}% lost)");

            // and on flat unbroken ground: arms down so the edge bites, it scrapes up a load as it drives
            fl.bucketLoad = default;
            for (int i = 0; i < 30; i++) yield return new WaitForFixedUpdate();
            Vector3 flat = fl.transform.position + fl.transform.right * 6f;
            flat.y = site.SurfaceY(flat) + 0.3f;
            rb.isKinematic = true; fl.transform.position = flat; rb.position = flat; rb.isKinematic = false;
            Physics.SyncTransforms();
            for (int i = 0; i < 40; i++) yield return new WaitForFixedUpdate();
            fl.SetPose(fl.armRange.x, 0f);
            fl.TestDrive(0.6f);
            for (float c = 0f; c < 4f; c += Time.deltaTime) { fl.Work(Mathf.Max(fl.ForwardSpeed, 0.36f), 0f, Time.deltaTime); yield return null; }
            fl.TestDrive(0f);
            log.AppendLine($"INFO  loader scraping flat ground for 4 s, arms right down: {fl.bucketLoad.volume:0.00} m³, upright {fl.transform.up.y:0.00}");
            Check(fl.bucketLoad.volume > 0.1f && fl.transform.up.y > 0.95f, $"arms right down on flat ground, it scrapes up dirt as it drives ({fl.bucketLoad.volume:0.00} m³) and stays on its wheels");
            Destroy(fl.gameObject);
            yield return null;
        }

        /// <summary>
        /// The haul trucks and wheel loaders from the heavy-haul fleet: every one is on sale and drawn; the trucks
        /// sit on their tyres, take a load, drive, steer (the articulated haulers bend at the hitch, their front
        /// wheels with the tractor), and tip it out; the loaders steer by bending in the middle (arms, bucket and
        /// Z-bar going with it) and dig, fill, carry and scrape like the old loader.
        /// </summary>
        /// <summary>
        /// The block yard and the blocks: the drive-through lane is solid road its whole length and a semi drives
        /// through it; buying blocks again and again onto its trailer stacks them neatly (none flung about); blocks
        /// let go by a set-down block snap into a wall off it (end to end, on top over the joint, at a corner);
        /// a block on the chain turns with the keys; the phone's clean up collects only the loose ones.
        /// </summary>
        /// <summary>Pictures of every loader and dump truck from round about (looking for see-through wheels and cabs).</summary>
        IEnumerator VehicleShots()
        {
            var dealer = FindFirstObjectByType<VehicleDealer>();
            int k = 0;
            foreach (var l in dealer.listings)
            {
                if (l.prefab == null || (l.prefab.GetComponent<FrontLoader>() == null && l.prefab.GetComponent<DumpPickup>() == null)) continue;
                Vector3 at = new Vector3(0f, 300f + k * 40f, 0f);
                var go = Instantiate(l.prefab, at, Quaternion.identity);
                foreach (var rb in go.GetComponentsInChildren<Rigidbody>()) rb.isKinematic = true;
                var b = new Bounds(at, Vector3.zero);
                foreach (var r in go.GetComponentsInChildren<Renderer>()) b.Encapsulate(r.bounds);
                float sz = b.extents.magnitude;
                string nm = l.prefab.name.Replace(" ", "_");
                // a front wheel close up, from outside and a little below, and the cab from the side
                Transform wheel = null; float wz = float.MinValue;
                foreach (var t in go.GetComponentsInChildren<Transform>()) if (t.name.ToLower().Contains("wheel") && t.GetComponent<WheelCollider>() == null && t.position.x > at.x && t.position.z > wz) { wz = t.position.z; wheel = t; }
                Vector3 wp = wheel != null ? wheel.position : b.center;
                yield return ShotAt(wp + new Vector3(sz * 0.55f, 0.2f, sz * 0.25f), wp, $"Screenshots/veh_{nm}_a.png");
                yield return ShotAt(wp + new Vector3(sz * 0.45f, -0.3f, -sz * 0.35f), wp, $"Screenshots/veh_{nm}_b.png");
                Vector3 cab = b.center + Vector3.up * b.extents.y * 0.5f;
                yield return ShotAt(cab + new Vector3(-sz * 0.8f, 0.3f, sz * 0.2f), cab, $"Screenshots/veh_{nm}_c.png");
                log.AppendLine($"INFO  shot {l.prefab.name} ({l.name})");
                Destroy(go);
                k++;
                yield return null;
            }
            Check(k > 0, $"pictured {k} loaders and dump trucks");
        }

        static GameObject TestPad(Vector3 at, string name)
        {
            var pad = GameObject.CreatePrimitive(PrimitiveType.Cube);
            pad.name = name; pad.transform.position = at + Vector3.down * 0.5f; pad.transform.localScale = new Vector3(400f, 1f, 400f);
            Physics.SyncTransforms();
            return pad;
        }

        /// <summary>
        /// Articulated haulers and wheel loaders: steered, the front frame's hit box, its wheels and the tyres'
        /// contacts swing with the model, and they still drive round a turn.
        /// </summary>
        IEnumerator ArticulationTests()
        {
            var dealer = FindFirstObjectByType<VehicleDealer>();
            Vector3 padAt = new Vector3(300f, 400f, -300f);
            var pad = TestPad(padAt, "Artic pad");
            int k = 0;
            foreach (var l in dealer.listings)
            {
                if (l.prefab == null || l.prefab.GetComponent<FrameArticulation>() == null) continue;
                var go = Instantiate(l.prefab, padAt + new Vector3(k * 30f - 60f, 1.5f, 0f), Quaternion.identity);
                k++;
                var art = go.GetComponent<FrameArticulation>();
                var pk = go.GetComponent<DumpPickup>(); var ld = go.GetComponent<FrontLoader>();
                var rb = go.GetComponent<Rigidbody>();
                for (int i = 0; i < 100; i++) yield return new WaitForFixedUpdate();
                // the front frame's hull: the colliders on it, and where they are straight
                Collider frontCol = null;
                foreach (var c in art.front.GetComponentsInChildren<Collider>())
                    if (!c.isTrigger && !(c is WheelCollider) && ToolColliders.Find(go.transform) is var tl && System.Array.IndexOf(tl, c) < 0 && (frontCol == null || c.bounds.size.sqrMagnitude > frontCol.bounds.size.sqrMagnitude)) frontCol = c;
                WheelCollider fw = null;
                if (pk != null) fw = pk.wheels[1];
                Vector3 local0 = frontCol != null ? go.transform.InverseTransformPoint(frontCol.bounds.center) : Vector3.zero;
                // (the same contacts before and after: the ones ahead of the hitch when it's straight)
                var before = new System.Collections.Generic.List<Vector3>();
                if (ld != null) foreach (var p in ld.Suspension.WorldContacts()) before.Add(go.transform.InverseTransformPoint(p));
                Vector3 contact0 = Vector3.zero; int nc0 = 0;
                foreach (var lp in before) if (lp.z > art.HitchLocal.z + 0.5f) { contact0 += lp; nc0++; }
                if (nc0 > 0) contact0 /= nc0;
                // steer full right while creeping, so the frame swings
                if (pk != null) { pk.TestDrive(0.25f); pk.TestSteer(1f); } else { ld.TestDrive(0.25f); ld.TestSteer(1f); }
                float yawPrev = go.transform.eulerAngles.y, turnedSum = 0f;
                for (int i = 0; i < 50 * 3; i++) { yield return new WaitForFixedUpdate(); turnedSum += Mathf.DeltaAngle(yawPrev, go.transform.eulerAngles.y); yawPrev = go.transform.eulerAngles.y; }
                float ang = art.Angle;
                Vector3 local1 = frontCol != null ? go.transform.InverseTransformPoint(frontCol.bounds.center) : Vector3.zero;
                float swungX = local1.x - local0.x;
                log.AppendLine($"INFO  artic {l.name}: frame at {ang:0}°, front hit box ({(frontCol != null ? frontCol.name : "none")}) moved {swungX:+0.00;-0.00} m sideways, carries wheels {art.CarriesWheels}, hitch {art.HitchLocal}, {nc0} front contacts at {contact0}" +
                    (ld != null ? $", touching {ld.Suspension.Touching}/{ld.Suspension.Contacts}, turn speed {ld.turnSpeed}, {rb.linearVelocity.magnitude * 3.6f:0} km/h" : ""));
                Check(frontCol != null && ang > 10f && swungX > 0.15f, $"{l.name}: steered right, the front frame's hit box swings right with the model ({swungX:+0.00;-0.00} m at {ang:0}°)");
                if (pk != null)
                {
                    int vi = 1;
                    var wv = pk.wheelVisuals[vi];
                    float off = wv != null ? Vector3.Distance(wv.position, fw.transform.position) : 99f;
                    fw.GetWorldPose(out Vector3 wp, out _);
                    float poseOff = wv != null ? Vector3.Distance(wv.position, wp) : 99f;
                    Check(art.CarriesWheels && poseOff < 0.05f, $"{l.name}: the front tyre's physics wheel is where the tyre is drawn ({poseOff:0.00} m apart)");
                }
                if (ld != null)
                {
                    Vector3 c1 = Vector3.zero; int n1 = 0, j = 0;
                    foreach (var p in ld.Suspension.WorldContacts())
                    {
                        if (j < before.Count && before[j].z > art.HitchLocal.z + 0.5f) { c1 += go.transform.InverseTransformPoint(p); n1++; }
                        j++;
                    }
                    if (n1 > 0) c1 /= n1;
                    Check(nc0 > 0 && c1.x - contact0.x > 0.1f, $"{l.name}: the front ground contacts (what it rides on, where its tracks are) swing with the front frame ({c1.x - contact0.x:+0.00;-0.00} m)");
                }
                // and it drives round a turn: steady, upright, turning
                if (pk != null) pk.TestDrive(0.6f); else ld.TestDrive(0.6f);
                float maxV = 0f;
                for (int i = 0; i < 50 * 5; i++)
                {
                    yield return new WaitForFixedUpdate();
                    maxV = Mathf.Max(maxV, rb.angularVelocity.magnitude);
                    turnedSum += Mathf.DeltaAngle(yawPrev, go.transform.eulerAngles.y); yawPrev = go.transform.eulerAngles.y;
                }
                float turned = Mathf.Abs(turnedSum);
                log.AppendLine($"INFO  artic {l.name}: turned {turned:0}° in 8 s, fastest spin {maxV:0.00} rad/s, upright {go.transform.up.y:0.00}, {rb.linearVelocity.magnitude * 3.6f:0} km/h");
                Check(turned > 25f && maxV < 2f && go.transform.up.y > 0.9f, $"{l.name}: drives round a steady turn on the articulation ({turned:0}°)");
                if (k == 1) yield return ShotAt(go.transform.position + Vector3.up * 14f + go.transform.right * 3f, go.transform.position, "Screenshots/artic_turn.png");
                Destroy(go);
                yield return null;
            }
            Check(k >= 3, $"tried {k} articulated machines");
            Destroy(pad);
        }

        /// <summary>
        /// A truck's bumper clipping a clump of dirt: it shoves it over and keeps going (compared with the same run
        /// with bodies hitting the dirt like a wall), but a bank of unbroken ground still stops it.
        /// </summary>
        IEnumerator BodyShoveTests()
        {
            var site = DigSite.Instance;
            var dealer = FindFirstObjectByType<VehicleDealer>();
            var prefab = Prefab0(dealer, "GMT400");
            float[] went = new float[2]; float[] endKmh = new float[2]; float shoved = 0f;
            for (int run = 0; run < 2; run++)
            {
                BodyDirt.On = run == 1;
                // (the run with the shove on gets the first patch of ground)
                Vector3 start = new Vector3(100f - run * 40f, 0f, -175f);
                if (!site.Contains(start) || !site.Contains(start + Vector3.forward * 40f)) { Check(false, $"the body shove test ground is on the dirt field ({start})"); yield break; }
                start.y = site.SurfaceY(start);
                // a clump of loose dirt in the middle of the way, between where the wheels run: the tyres go either
                // side of it, the bumper and the axle hit it
                Vector3 mound = start + Vector3.forward * 16f;
                float g0 = site.SurfaceY(mound);
                for (int i = -1; i <= 1; i++) site.Deposit(mound + Vector3.right * (i * 0.3f), new MaterialLoad(0.35f, 0f), 0.45f);
                site.SettleNow();
                site.Flush(0);
                Physics.SyncTransforms();
                float top = 0f;
                for (float dz = -0.6f; dz <= 0.6f; dz += 0.1f) top = Mathf.Max(top, site.SurfaceY(mound + Vector3.forward * dz) - g0);
                float side = Mathf.Max(site.SurfaceY(mound + Vector3.right * 0.8f), site.SurfaceY(mound - Vector3.right * 0.8f)) - g0;
                var go = Instantiate(prefab, start + Vector3.up * 1f, Quaternion.identity);
                var pk = go.GetComponent<DumpPickup>(); var rb = go.GetComponent<Rigidbody>();
                for (int i = 0; i < 60; i++) yield return new WaitForFixedUpdate();
                float s0 = BodyDirt.Shoved; int seen0 = BodyDirt.Seen;
                // (about 15 km/h: through a dip, not flying over it)
                for (int i = 0; i < 50 * 7; i++)
                {
                    pk.TestDrive(Vector3.Dot(rb.linearVelocity, go.transform.forward) < 4.2f ? 0.5f : 0f);
                    yield return new WaitForFixedUpdate();
                }
                went[run] = Vector3.Dot(go.transform.position - start, Vector3.forward);
                endKmh[run] = rb.linearVelocity.magnitude * 3.6f;
                if (run == 1) shoved = BodyDirt.Shoved - s0;
                log.AppendLine($"INFO  body shove {(run == 1 ? "on" : "off (wall)")}: clump {top:0.00} m high at 16 m ({side:0.00} m where the tyres run); truck went {went[run]:0.0} m in 7 s, {endKmh[run]:0} km/h at the end; shoved {BodyDirt.Shoved - s0:0.00} m3 ({BodyDirt.Seen - seen0} body contacts with the dirt)");
                pk.TestDrive(0f);
                Destroy(go);
                yield return null;
            }
            BodyDirt.On = true;
            Check(shoved > 0.01f, $"a truck's bumper hitting a clump of dirt shoves some of it aside ({shoved:0.00} m3)");
            Check(went[1] > 19f && went[1] >= went[0] - 0.5f, $"with the clump its bumper hits shoved over, the truck keeps going ({went[1]:0.0} m, against {went[0]:0.0} m hitting it like a wall)");
        }

        /// <summary>
        /// The soil: dug out of the bank it swells; a hole below the water table is wet, and wet dirt stands flatter;
        /// a heap settles to the same shape with less work (a slope at rest isn't fussed with).
        /// </summary>
        IEnumerator SoilTests()
        {
            var site = DigSite.Instance;
            if (site == null) { Check(false, "found the dig ground"); yield break; }
            Vector3 G(Vector3 p) { p.y = site.SurfaceY(p); return p; }
            string[] how = { "new", "OLD" };

            // ---- swell: what comes out of a hole takes more room than the hole
            float[] ratio = new float[2];
            for (int run = 0; run < 2; run++)
            {
                DigSite.SoilSwell = run == 0;
                Vector3 at = G(new Vector3(-40f, 0f, -150f + run * 10f));
                float v0 = site.ExcavatedVolume(at, 2.5f);
                var got = new MaterialLoad();
                for (int k = 0; k < 6; k++) got.Add(site.Dig(at + Vector3.down * (0.3f + k * 0.15f), 0.8f, 0.4f));
                float hole = site.ExcavatedVolume(at, 2.5f) - v0;
                ratio[run] = got.volume / Mathf.Max(1e-4f, hole);
                log.AppendLine($"INFO  soil: dug a hole ({how[run]}): hole {hole:0.00} m3, the loose dirt out of it {got.volume:0.00} m3 (x{ratio[run]:0.00})");
                site.Deposit(at + Vector3.right * 6f, got);
                site.SettleNow();
            }
            DigSite.SoilSwell = true;
            Check(ratio[0] > 1.08f && ratio[0] < 1.35f && Mathf.Abs(ratio[1] - 1f) < 0.03f, $"dug out, the dirt swells: {ratio[0]:0.00} times the hole (the old way {ratio[1]:0.00})");

            // ---- wet ground: a heap on soaked ground stands flatter than the same heap on dry ground
            float[] peak = new float[2];
            for (int run = 0; run < 2; run++)
            {
                Vector3 at = G(new Vector3(-10f, 0f, -150f + run * 12f));
                if (run == 0) site.Soak(at, 4f);
                float b = site.SurfaceY(at);
                site.Deposit(at + Vector3.up * 0.3f, MaterialLoad.Mix(3f, 0f, 0f, 0f, 0.6f), 0.6f);
                site.SettleNow();
                peak[run] = site.SurfaceY(at) - b;
                log.AppendLine($"INFO  soil: 3 m3 of clayey dirt dropped on {(run == 0 ? "soaked" : "dry")} ground: the heap stands {peak[run]:0.00} m high (wet {site.WetnessAt(at):0.0})");
            }
            Check(peak[0] < peak[1] * 0.92f, $"wet dirt slumps flatter ({peak[0]:0.00} m high against {peak[1]:0.00} m dry)");
            // a hole dug below the water table is wet
            {
                Vector3 at = G(new Vector3(20f, 0f, -150f));
                int w0 = site.WetCells;
                for (int k = 0; k < 40; k++) { var m = site.Dig(at + Vector3.down * (0.3f + k * 0.12f), 0.9f, 0.5f); if (k % 5 == 0) site.Deposit(at + Vector3.right * 8f, m); }
                site.SettleNow();
                float depth = site.OriginalY(at) - site.SurfaceY(at);
                log.AppendLine($"INFO  soil: a hole dug {depth:0.0} m deep: {site.WetCells - w0} squares of wet ground, wet {site.WetnessAt(at):0.0} at the bottom");
                Check(depth < site.waterTableDepth || site.WetnessAt(at) > 0.9f, $"a hole below the water table ({site.waterTableDepth:0} m) is wet at the bottom ({depth:0.0} m deep, wet {site.WetnessAt(at):0.0})");
            }

            // ---- settling: the same heap, less work
            long[] looks = new long[2]; float[] h = new float[2];
            for (int run = 0; run < 2; run++)
            {
                DigSite.SettleBand = run == 0;
                Vector3 at = G(new Vector3(30f, 0f, -60f + run * 14f));
                float b = site.SurfaceY(at);
                long l0 = DigSite.RelaxLooks;
                for (int k = 0; k < 8; k++) site.Deposit(at + Vector3.up * 0.3f, MaterialLoad.Mix(1.5f, 0f, 0.2f, 0f, 0f), 0.8f);
                site.SettleNow();
                looks[run] = DigSite.RelaxLooks - l0; h[run] = site.SurfaceY(at) - b;
                log.AppendLine($"INFO  soil: 12 m3 heap settled ({how[run]}): {looks[run]} squares looked at, {h[run]:0.00} m high");
            }
            DigSite.SettleBand = true;
            Check(looks[0] < looks[1] * 0.85f && Mathf.Abs(h[0] - h[1]) < h[1] * 0.12f, $"a heap settles to the same shape ({h[0]:0.00} m against {h[1]:0.00} m) with less work ({looks[0]} squares looked at, against {looks[1]})");
        }

        /// <summary>
        /// Dirt going in and out of beds, buckets and blades smoothly, against the old way: poured out of a truck bed
        /// it carries on from where its clumps were; dirt falling into a bed starts its clumps where it landed; clods
        /// in front of a blade are eased out ahead of it (no big jumps); clods at rest sink into the ground a bit at a time.
        /// </summary>
        IEnumerator HandoffTests()
        {
            var dealer = FindFirstObjectByType<VehicleDealer>();
            var site = DigSite.Instance;
            var pf = Prefab0(dealer, "GMT400");
            var dzPf = Prefab0(dealer, "Medium Dozer 22 t");
            if (pf == null || dzPf == null || site == null) { Check(false, "found the pickup, the 22 t dozer and the dig ground"); yield break; }
            Vector3 G(Vector3 p) { p.y = site.SurfaceY(p); return p; }
            string[] how = { "smooth", "OLD" };

            // ---- pouring out of a truck bed: the clumps carry on as the falling dirt
            int[] handed = new int[2]; float[] fromClumps = new float[2];
            for (int run = 0; run < 2; run++)
            {
                ClumpContainer.Handoff = run == 0; DirtGrains.SmoothLanding = run == 0;
                Vector3 at = G(new Vector3(60f, 0f, -140f + run * 14f));
                var pk = Instantiate(pf, at + Vector3.up * 1.2f, Quaternion.Euler(0f, 90f, 0f)).GetComponent<DumpPickup>();
                for (int i = 0; i < 60; i++) yield return new WaitForFixedUpdate();
                pk.Receive(MaterialLoad.Mix(0.9f, 0f, 0f, 0f, 0.2f));
                for (int i = 0; i < 60; i++) yield return null;
                var cc = pk.GetComponent<ClumpContainer>();
                int h0 = ClumpContainer.HandedOut;
                Vector3 bed = cc != null ? cc.transform.position : pk.transform.position;
                pk.gateSetting = 0; // (gate fully open)
                for (int i = 0; i < 50 * 4; i++)
                {
                    pk.SetTilt(Mathf.Min(50f, i * 0.5f));
                    yield return null;
                }
                handed[run] = ClumpContainer.HandedOut - h0;
                log.AppendLine($"INFO  handoff: pickup bed tipped ({how[run]}): {handed[run]} clumps handed out as falling dirt, {pk.load.volume:0.00} m3 left in, clumps {(cc != null ? cc.Count : -1)}");
                Destroy(pk.gameObject);
                DirtGrains.FastForward(); site.SettleNow();
                yield return null;
            }
            Check(handed[0] > 5 && handed[1] == 0, $"tipping a bed, the dirt pours out of it as the clumps that were in it ({handed[0]} handed on; the old way {handed[1]})");

            // ---- dirt falling into a bed: its clumps start where it landed
            {
                ClumpContainer.Handoff = true; DirtGrains.SmoothLanding = true;
                Vector3 at = G(new Vector3(60f, 0f, -110f));
                var pk = Instantiate(pf, at + Vector3.up * 1.2f, Quaternion.Euler(0f, 90f, 0f)).GetComponent<DumpPickup>();
                for (int i = 0; i < 60; i++) yield return new WaitForFixedUpdate();
                int a0 = ClumpContainer.ArrivedAt;
                Vector3 over = (pk.bedVolume != null ? pk.bedVolume.transform.TransformPoint(pk.bedVolume.center) : pk.transform.position - pk.transform.forward * 1.2f) + Vector3.up * 2.5f;
                DirtGrains.Pour(over, MaterialLoad.Mix(0.4f, 0f, 0f, 0f, 0.2f), null);
                for (float t = 0f; t < 3f; t += Time.deltaTime) yield return null;
                int arr = ClumpContainer.ArrivedAt - a0;
                log.AppendLine($"INFO  handoff: 0.4 m3 dropped into an empty bed: {pk.load.volume:0.00} m3 caught, {arr} clumps began where the dirt landed");
                Check(pk.load.volume > 0.2f && arr > 3, $"dirt dropped into a bed: its clumps start where it landed ({arr} of them, {pk.load.volume:0.00} m3 caught)");
                Destroy(pk.gameObject);
                yield return null;
            }

            // ---- a dozer pushing a windrow, then backing off: no big jumps, the heap goes into the ground gently
            float[] jump = new float[2], landStep = new float[2]; int[] sank = new int[2];
            for (int run = 0; run < 2; run++)
            {
                ClumpContainer.Handoff = run == 0; DirtGrains.SmoothLanding = run == 0;
                Vector3 at = G(new Vector3(60f, 0f, -170f + run * 14f));
                for (int k = 0; k < 10; k++) site.Deposit(G(at + Vector3.right * (4f + k * 1.2f)) + Vector3.up * 0.2f, MaterialLoad.Mix(2.2f, 0f, 0f, 0f, 0f), 1.6f);
                site.SettleNow();
                DirtGrains.MaxPushJump = 0f; DirtGrains.BiggestLandStep = 0f; int s0 = DirtGrains.Sank;
                var m = Instantiate(dzPf, at + Vector3.up * 0.6f, Quaternion.Euler(0f, 90f, 0f)).GetComponent<Bulldozer>();
                for (int i = 0; i < 60; i++) yield return new WaitForFixedUpdate();
                m.TestDrive(1f);
                for (int i = 0; i < 50 * 8; i++) { m.SetBlade(0f); yield return new WaitForFixedUpdate(); }
                m.TestDrive(-0.6f);
                for (int i = 0; i < 50 * 2; i++) { m.SetBlade(0.9f); yield return new WaitForFixedUpdate(); }
                m.TestDrive(0f);
                for (int i = 0; i < 50 * 4; i++) yield return new WaitForFixedUpdate();
                jump[run] = DirtGrains.MaxPushJump; landStep[run] = DirtGrains.BiggestLandStep; sank[run] = DirtGrains.Sank - s0;
                log.AppendLine($"INFO  handoff: dozer pushing a windrow ({how[run]}): biggest jump of a clod in front of the blade {jump[run] * 100f:0} cm in a step, most dirt one clod put into the ground in a step {landStep[run] * 1000f:0.0} L, {sank[run]} clods sank in gently, {DirtGrains.Live} still about");
                Destroy(m.gameObject);
                DirtGrains.FastForward(); site.SettleNow();
                yield return null;
            }
            Check(jump[0] < 0.25f && jump[0] < jump[1] * 0.7f, $"clods behind the blade face come out in front smoothly ({jump[0] * 100f:0} cm a step at most, the old way {jump[1] * 100f:0} cm)");
            Check(sank[0] > 10 && landStep[0] < landStep[1] * 0.6f, $"clods at rest sink into the ground a bit at a time ({sank[0]} sank, at most {landStep[0] * 1000f:0.0} L a step against {landStep[1] * 1000f:0.0} L)");
            ClumpContainer.Handoff = true; DirtGrains.SmoothLanding = true;
        }

        /// <summary>
        /// Real pull, against the old way (the machine simply went the speed it was asked): the same top speed on
        /// firm ground; a full blade slows a dozer; a steep ramp a dozer could drive straight up it can't any more; a
        /// loaded semi pulls away slower than an empty one; truck tyres grip less and drag in loose fill.
        /// </summary>
        IEnumerator PullTests()
        {
            var dealer = FindFirstObjectByType<VehicleDealer>();
            var site = DigSite.Instance;
            var dzPf = Prefab0(dealer, "Medium Dozer 22 t");
            if (dzPf == null || site == null) { Check(false, "found the 22 t dozer and the dig ground"); yield break; }
            Vector3 G(Vector3 p) { p.y = site.SurfaceY(p); return p; }
            IEnumerator Drive(GameObject pf, Vector3 at, Quaternion rot, float seconds, float blade, System.Action<EarthmoverBase, float, float> got)
            {
                var m = Instantiate(pf, at + Vector3.up * 0.6f, rot).GetComponent<EarthmoverBase>();
                for (int i = 0; i < 60; i++) yield return new WaitForFixedUpdate();
                if (m is Bulldozer bd) bd.SetBlade(blade);
                Vector3 p0 = m.transform.position;
                m.TestDrive(1f);
                float top = 0f, load = 0f;
                for (int i = 0; i < 50 * seconds; i++)
                {
                    if (m is Bulldozer b2) { b2.SetBlade(blade); load = Mathf.Max(load, b2.BladeLoad); }
                    yield return new WaitForFixedUpdate();
                    top = Mathf.Max(top, m.ForwardSpeed);
                }
                m.TestDrive(0f);
                got(m, Vector3.Distance(p0, m.transform.position), load);
                Destroy(m.gameObject);
                yield return null;
            }

            // ---- on firm dig ground, blade up: just as fast as before
            float[] went = new float[2]; string[] how = { "real pull", "OLD" };
            for (int run = 0; run < 2; run++)
            {
                RealPull.On = run == 0;
                Vector3 at = G(new Vector3(40f, 0f, -120f + run * 14f));
                float d = 0f; RealPull.Step ps = default;
                yield return Drive(dzPf, at, Quaternion.Euler(0f, 90f, 0f), 8f, 0.9f, (m, dist, l) => { d = dist; ps = m.Pull; });
                went[run] = d;
                log.AppendLine($"INFO  pull: 22 t dozer, blade up, 8 s on firm ground ({how[run]}): {d:0.0} m (grip {ps.mu:0.00}, rolling {ps.rolling:0.000}, limit {ps.cap / 1000f:0} kN)");
            }
            Check(went[0] > went[1] * 0.85f, $"on firm ground a dozer drives about as fast as before ({went[0]:0.0} m against {went[1]:0.0} m in 8 s)");

            // ---- pushing into a big heap, blade down: real pull slows it, and the load is a real force
            float[] pushed = new float[2]; float heapLoad = 0f;
            for (int run = 0; run < 2; run++)
            {
                RealPull.On = run == 0;
                Vector3 at = G(new Vector3(40f, 0f, -150f + run * 14f));
                // (a long windrow of loose dirt ahead of it: the blade gathers more and more)
                for (int k = 0; k < 10; k++) site.Deposit(G(at + Vector3.right * (4f + k * 1.2f)) + Vector3.up * 0.2f, MaterialLoad.Mix(2.2f, 0f, 0f, 0f, 0f), 1.6f);
                site.SettleNow();
                float d = 0f, l = 0f; RealPull.Step ps = default;
                yield return Drive(dzPf, at, Quaternion.Euler(0f, 90f, 0f), 8f, 0f, (m, dist, ld) => { d = dist; l = ld; ps = m.Pull; });
                pushed[run] = d; if (run == 0) heapLoad = l;
                log.AppendLine($"INFO  pull: 22 t dozer pushing a windrow, blade down ({how[run]}): {d:0.0} m in 8 s, blade load up to {l / 1000f:0} kN (pull limit {ps.cap / 1000f:0} kN, grip {ps.mu:0.00})");
            }
            Check(heapLoad > 20000f, $"the heap on the blade holds the dozer back with a real force ({heapLoad / 1000f:0} kN)");
            Check(pushed[0] < went[0] * 0.8f, $"pushing a heap it goes slower than driving free ({pushed[0]:0.0} m against {went[0]:0.0} m)");

            // ---- steep ramps (concrete): 14° it climbs; 32° (steeper than steel tracks grip on concrete) it can't now
            var pad = TestPad(new Vector3(-200f, 300f, -400f), "Pull pad");
            float[,] climbed = new float[2, 2];
            float[] slopes = { 14f, 32f };
            for (int si = 0; si < 2; si++)
                for (int run = 0; run < 2; run++)
                {
                    RealPull.On = run == 0;
                    Vector3 foot = new Vector3(-200f + si * 40f + run * 20f, 300f, -400f);
                    var ramp = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    ramp.name = "Test Ramp";
                    ramp.transform.localScale = new Vector3(8f, 0.5f, 30f);
                    ramp.transform.rotation = Quaternion.Euler(-slopes[si], 0f, 0f);
                    ramp.transform.position = foot + ramp.transform.forward * 15f + ramp.transform.up * -0.25f + Vector3.forward * 6f;
                    Physics.SyncTransforms();
                    float rose = 0f;
                    yield return Drive(dzPf, foot, Quaternion.identity, 12f, 0.9f, (m, dist, l) => { rose = m.transform.position.y - 300f; });
                    climbed[si, run] = rose;
                    log.AppendLine($"INFO  pull: 22 t dozer up a {slopes[si]:0}° concrete ramp ({how[run]}): got {rose:0.0} m up in 12 s");
                    Destroy(ramp);
                }
            Check(climbed[0, 0] > 3f, $"it drives up a 14° ramp ({climbed[0, 0]:0.0} m up)");
            Check(climbed[1, 0] < climbed[1, 1] - 2f, $"a 32° concrete ramp is too steep for steel tracks to grip now ({climbed[1, 0]:0.0} m up, against {climbed[1, 1]:0.0} m the old way)");

            // ---- a semi: loaded (60 t on the lowboy) pulls away slower than empty
            var spf = Prefab0(dealer, "Semi Truck 55");
            float[] at10 = new float[2];
            RealPull.On = true;
            for (int run = 0; run < 2 && spf != null; run++)
            {
                var s = Instantiate(spf, new Vector3(-150f + run * 30f, 300.5f, -420f), Quaternion.identity).GetComponent<SemiTruck>();
                for (int i = 0; i < 50 * 3; i++) yield return new WaitForFixedUpdate();
                var tw = s.Towing;
                // (the trailer works out its own weight from what's on it: give it 60 t more of its own)
                if (run == 1 && tw != null) { var fm = typeof(Trailer).GetField("emptyMass", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance); if (fm != null) fm.SetValue(tw, (float)fm.GetValue(tw) + 60000f); }
                for (int i = 0; i < 10; i++) yield return new WaitForFixedUpdate();
                s.TestDrive(1f);
                float t = 0f;
                for (int i = 0; i < 50 * 25 && s.ForwardSpeed < 8f; i++) { yield return new WaitForFixedUpdate(); t += Time.fixedDeltaTime; }
                at10[run] = t;
                log.AppendLine($"INFO  pull: 55 t semi {(run == 0 ? "empty" : "with 60 t on the lowboy")} (lowboy {(tw != null ? tw.Body.mass / 1000f : 0f):0} t): 0 to 8 m/s in {t:0.0} s (pull limit {s.Pull.cap / 1000f:0} kN, {s.DrivePower / 1000f:0} kW)");
                s.TestDrive(0f);
                if (tw != null) Destroy(tw.gameObject);
                Destroy(s.gameObject);
                yield return null;
            }
            Check(at10[1] > at10[0] * 1.4f, $"a loaded semi pulls away slower than an empty one ({at10[1]:0.0} s against {at10[0]:0.0} s to 8 m/s)");

            // ---- a pickup's tyres in loose fill (a 25 cm spread of it): less grip, more drag, still drives through
            float[] pkWent = new float[2]; float minGrip = 1f, maxDrag = 0f;
            for (int run = 0; run < 2; run++)
            {
                RealPull.On = run == 0;
                var pf = Prefab0(dealer, "GMT400");
                Vector3 at = G(new Vector3(30f, 0f, -95f + run * 12f));
                for (int k = 0; k < 14; k++) site.Deposit(G(at + Vector3.right * (k * 1.5f)) + Vector3.up * 0.05f, MaterialLoad.Mix(0.9f, 0f, 0f, 0f, 0f), 1.8f);
                site.SettleNow();
                float fill = site.SurfaceY(at + Vector3.right * 8f) - site.OriginalY(at + Vector3.right * 8f);
                var pk = Instantiate(pf, G(at) + Vector3.up * 1.2f, Quaternion.Euler(0f, 90f, 0f)).GetComponent<DumpPickup>();
                for (int i = 0; i < 60; i++) yield return new WaitForFixedUpdate();
                pk.TestDrive(0.6f);
                Vector3 p0 = pk.transform.position;
                for (int i = 0; i < 50 * 4; i++) { yield return new WaitForFixedUpdate(); if (run == 0) { minGrip = Mathf.Min(minGrip, pk.TyreGrip(2)); maxDrag = Mathf.Max(maxDrag, pk.GroundDrag); } }
                pk.TestDrive(0f);
                pkWent[run] = Vector3.Distance(p0, pk.transform.position);
                log.AppendLine($"INFO  pull: pickup through {fill * 100f:0} cm of loose fill ({how[run]}): went {pkWent[run]:0.0} m in 4 s{(run == 0 ? $", tyre grip down to {minGrip:0.00} of a road's, ground drag up to {maxDrag:0} N" : "")}");
                Destroy(pk.gameObject);
                yield return null;
            }
            Check(minGrip < 0.8f && maxDrag > 100f, $"in loose fill the tyres grip less and the dirt drags on them (grip {minGrip:0.00}, drag {maxDrag:0} N)");
            Check(pkWent[0] > 4f && pkWent[0] < pkWent[1] * 1.02f, $"and it still drives through, a bit slower ({pkWent[0]:0.0} m against {pkWent[1]:0.0} m the old way)");
            RealPull.On = true;
            Destroy(pad);
        }

        /// <summary>
        /// Where the time goes in a player's save (PERF_SAVE = its path): every script's Update/FixedUpdate and the
        /// physics, standing about and then driving each big machine in it. Not a pass/fail test: a report.
        /// </summary>
        IEnumerator PerfSaveTests()
        {
            string path = System.Environment.GetEnvironmentVariable("PERF_SAVE");
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) { Check(false, $"the save to time is there ({path})"); yield break; }
            string err = "never finished";
            var sw = System.Diagnostics.Stopwatch.StartNew();
            yield return SaveGame.Load(path, e => err = e);
            Check(err == null, $"loaded {Path.GetFileName(path)} ({err ?? "ok"}, {sw.Elapsed.TotalSeconds:0.0} s)");
            for (int i = 0; i < 120; i++) yield return null;
            int bodies = 0, awake = 0, cols = 0, meshCols = 0;
            foreach (var r in FindObjectsByType<Rigidbody>(FindObjectsSortMode.None)) { bodies++; if (!r.isKinematic && !r.IsSleeping()) awake++; }
            foreach (var c in FindObjectsByType<Collider>(FindObjectsSortMode.None)) { cols++; if (c is MeshCollider) meshCols++; }
            var vs = FindObjectsByType<VehicleBase>(FindObjectsSortMode.None);
            var names = new System.Collections.Generic.List<string>(); foreach (var v in vs) names.Add(v.displayName);
            log.AppendLine($"INFO  perf: {vs.Length} machines ({string.Join(", ", names)}), {FindObjectsByType<Trailer>(FindObjectsSortMode.None).Length} trailers, {ConcreteBlock.All.Count} blocks, {DirtGrains.Live} clods, {bodies} rigidbodies ({awake} awake), {cols} colliders ({meshCols} mesh), {FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None).Length} scripts");
            yield return PerfMeasure("standing about", 10f);
            VehicleBase Find(System.Func<VehicleBase, bool> f) { foreach (var v in vs) if (v != null && f(v)) return v; return null; }
            var semi = Find(v => v is SemiTruck);
            var hauler = Find(v => v.displayName.Contains("50 t") && v is DumpPickup);
            var ex50 = Find(v => v.displayName.Contains("50 t") && v is EarthmoverBase && !(v is SemiTruck));
            foreach (var v in new[] { semi, hauler, ex50 })
            {
                if (v == null) continue;
                var cam = Camera.main; if (cam != null) cam.transform.SetPositionAndRotation(v.transform.position + v.transform.up * 6f - v.transform.forward * 12f, Quaternion.LookRotation(v.transform.forward - v.transform.up * 0.3f));
                if (v is EarthmoverBase em) em.TestDrive(1f); else if (v is DumpPickup dp) dp.TestDrive(1f);
                yield return PerfMeasure($"driving the {v.displayName}", 10f);
                if (v is EarthmoverBase em2) em2.TestDrive(0f); else if (v is DumpPickup dp2) dp2.TestDrive(0f);
            }
            log.AppendLine("PASS  perf report written");
        }

        // (Nov 28 2026, "trees and rocks arent simulated out in the country. they need to be" and "the trees seem like they explode when
        // they are knocked over") out over a generated map the trees and rocks round you become real; one knocked over lies down whole
        IEnumerator CountryNatureTests()
        {
            var ms = FPSBase.World.MapSettings.Default; ms.seed = 12345; ms.size = 2;
            FPSBase.World.WorldGen.Generate(ms);
            yield return null;
            var cam = Camera.main != null ? Camera.main : TuftRenderer.ActiveCamera();
            var player = cam != null ? cam.GetComponentInParent<FPSBase.Player.SourceMovement>() : null;
            if (player != null) { player.enabled = false; var pl = player.GetComponent<FPSBase.Player.PlayerLook>(); if (pl != null) pl.enabled = false; }
            var gb = FPSBase.World.WorldGen.Bounds;
            int t0 = FPSBase.World.CountryNature.TreesMade, r0 = FPSBase.World.CountryNature.RocksMade;
            // a spot out in the country with scenery trees round it
            Vector3 spot = Vector3.zero; int best = 0;
            var nature = GameObject.Find("Nature");
            for (int k = 0; k < 40 && nature != null; k++)
            {
                var p = new Vector3(Mathf.Lerp(gb.xMin + 60f, gb.xMax - 60f, (k % 8 + 0.5f) / 8f), 0f, Mathf.Lerp(gb.yMin + 60f, gb.yMax - 60f, (k / 8 + 0.5f) / 5f));
                if (FPSBase.World.WorldGen.Protected(p.x, p.z) > 0.01f) continue;
                int n = 0; foreach (Transform t in nature.transform) if ((t.name == "Pine" || t.name == "Tree") && t.gameObject.activeSelf && (t.position - p).sqrMagnitude < 50f * 50f) n++;
                if (n > best) { best = n; spot = p; }
            }
            Check(best > 0, $"a spot out in the country with scenery trees ({best} within 50 m at {spot:F0})");
            if (best == 0) yield break;
            spot.y = FPSBase.World.WorldGen.GroundY(spot.x, spot.z) + 2f;
            cam.transform.position = spot;
            for (float t = 0f; t < 4f; t += Time.deltaTime) { cam.transform.position = spot; yield return null; }
            int madeT = FPSBase.World.CountryNature.TreesMade - t0, madeR = FPSBase.World.CountryNature.RocksMade - r0;
            log.AppendLine($"INFO  round {spot:F0}: {madeT} trees and {madeR} rocks made real, {FPSBase.World.KnockTree.All.Count} trees you can knock down in all");
            Check(madeT > 0, $"standing out in the country, the trees round you become trees you can knock down ({madeT})");
            int sceneryLeft = 0; foreach (Transform t in nature.transform) if ((t.name == "Pine" || t.name == "Tree") && t.gameObject.activeSelf && (t.position - spot).sqrMagnitude < 40f * 40f) sceneryLeft++;
            Check(sceneryLeft == 0, $"and the scenery they stood in for is gone (none left within 40 m: {sceneryLeft})");
            // knock one over: it goes down whole, its branches with it, nothing flung off
            FPSBase.World.KnockTree tree = null;
            foreach (var t in FPSBase.World.KnockTree.All) if (t != null && t.index >= FPSBase.World.CountryNature.TreeIndexBase && !t.Down && (tree == null || t.height > tree.height)) tree = t;
            Check(tree != null, "a country tree to knock over");
            if (tree == null) yield break;
            tree.Fall(Vector3.Cross(Vector3.up, Vector3.right), 0.4f);
            float far = 0f, fast = 0f, trunkFast = 0f, apart = 0f; Vector3 b0 = tree.Base; string when = "";
            for (float t = 0f; t < 6f; t += Time.deltaTime)
            {
                yield return null;
                Vector3 tp = tree.transform.position; Vector3 up = tree.transform.up;
                foreach (var br in tree.branches) if (br.go != null)
                {
                    far = Mathf.Max(far, (br.go.transform.position - b0).magnitude);
                    // how far the branch is from the trunk's line (a piece flung off is far from it)
                    Vector3 rel = br.go.transform.position - tp; float a = (rel - up * Mathf.Clamp(Vector3.Dot(rel, up), 0f, tree.height)).magnitude;
                    if (a > apart) { apart = a; when = $"{t:0.00}s, {(br.broken ? "broken off" : "on")}"; }
                    if (br.rb != null) fast = Mathf.Max(fast, br.rb.linearVelocity.magnitude);
                }
                if (tree.Body != null) trunkFast = Mathf.Max(trunkFast, tree.Body.linearVelocity.magnitude);
            }
            log.AppendLine($"INFO  a {tree.height:0.0} m tree knocked over: branches at most {fast:0.0} m/s, trunk {trunkFast:0.0} m/s; the trunk's foot went {(tree.transform.position - b0).magnitude:0.0} m; a branch at most {apart:0.0} m off the trunk ({when}); {tree.BrokenBranches} of {tree.branches.Count} broke");
            // (a tall tree's top comes down fast, and the trunk with it on a slope: a branch no faster than the trunk by much is falling with it)
            Check(apart < tree.height * 0.7f && fast < Mathf.Max(15f, trunkFast + 5f), $"it falls without blowing apart (no branch more than {apart:0.0} m off its trunk, pieces at most {fast:0.0} m/s)");
        }

        // (Nov 29 2026, "the jitter it happened when I swung right after I dug while still curling in") the 70 t digs, then swings at once
        // while the bucket is still curling in: how much the clods in it move against the bucket from frame to frame (in the sim and as
        // drawn), and whether the bucket itself shakes
        // (Nov 29 2026, "the dumptruck still uses the old model. intell i go to dump it changes") a truck parked beside the excavator
        // being worked, just past the edge of the grain window: its box should be grain steel (and the clods poured in stay clods) before
        // it's ever raised
        static int bedRuns;
        IEnumerator BedWindowTests()
        {
            var site = DigSite.Instance;
            FPSBase.Grains.GrainArgs.GrainDirt = true;
            var dealer = FindFirstObjectByType<VehicleDealer>();
            GameObject prefab = null;
            foreach (var l in dealer.listings) if (l.prefab != null && l.prefab.GetComponent<ExcavatorLinkage>() != null && l.name.Contains("70 t")) prefab = l.prefab;
            Vector3 at = new Vector3(30f - 30f * bedRuns++, 0f, -60f); at.y = site.SurfaceY(at);
            var e = Instantiate(prefab, at, Quaternion.identity).GetComponent<MiniExcavator>();
            var rb = e.GetComponent<Rigidbody>(); rb.isKinematic = true;
            e.SetPose(10f, -70f, 0f, 0f); e.fuel = e.fuelCapacity; Physics.SyncTransforms();
            e.TestControl(new MiniExcavator.Inputs());
            for (int i = 0; i < 10; i++) yield return new WaitForFixedUpdate();
            var sim = FPSBase.Grains.GrainSim.I;
            var tk = FindFirstObjectByType<DumpPickup>();
            Check(sim != null && e.GrainMode && tk != null, "grain dirt on, the excavator in it, and a truck");
            if (sim == null || tk == null) { Destroy(e.gameObject); yield break; }
            // the window to one side of the excavator (as it is when the bucket's been working that side), the truck parked on the other
            Vector3 side = e.transform.right;
            sim.Center(e.bucketTip.position - side * 14f);
            Vector3 tp = e.bucketTip.position + side * 12f; tp.y = site.SurfaceY(tp) + 1.2f;
            var trb = tk.GetComponent<Rigidbody>(); bool wasK = trb != null && trb.isKinematic; if (trb != null) trb.isKinematic = true;
            tk.transform.SetPositionAndRotation(tp, Quaternion.LookRotation(e.transform.forward)); Physics.SyncTransforms();
            for (int i = 0; i < 5; i++) yield return new WaitForFixedUpdate();
            bool before = tk.GrainBed;
            float t = 0f; for (; t < 4f && !tk.GrainBed; t += Time.deltaTime) { e.TestControl(new MiniExcavator.Inputs()); yield return null; }
            log.AppendLine($"INFO  {(DumpPickup.BedPullsWindow ? "now" : "before")}: the truck {Vector3.Distance(tk.bedVolume.bounds.center, e.bucketTip.position):0.0} m from the bucket, its box grain steel at first {before}, after {t:0.0} s {tk.GrainBed}; the window round {sim.WindowCenter:0}, the bucket still in it {sim.Covers(e.bucketTip.position, 4f)}");
            if (DumpPickup.BedPullsWindow)
                Check(tk.GrainBed && sim.Covers(e.bucketTip.position, 4f), $"a truck parked beside the excavator past the grain window's edge: its box is grain steel before it's raised, and the bucket's still in the window ({tk.GrainBed} after {t:0.0} s)");
            if (trb != null) trb.isKinematic = wasK;
            e.TestControl(null);
            Destroy(e.gameObject);
            for (int i = 0; i < 10; i++) yield return new WaitForFixedUpdate();
            FPSBase.Grains.GrainArgs.GrainDirt = false;
        }

        static int swingRuns;
        IEnumerator SwingCurlTests()
        {
            var site = DigSite.Instance;
            FPSBase.Grains.GrainArgs.GrainDirt = true;
            var dealer = FindFirstObjectByType<VehicleDealer>();
            GameObject prefab = null;
            string which = System.Environment.GetEnvironmentVariable("SWING_MACHINE") ?? "70 t";
            foreach (var l in dealer.listings) if (l.prefab != null && l.prefab.GetComponent<ExcavatorLinkage>() != null && l.name.Contains(which)) prefab = l.prefab;
            var e = Instantiate(prefab, new Vector3(0f, -50f, 0f), Quaternion.identity).GetComponent<MiniExcavator>();
            var rb = e.GetComponent<Rigidbody>();
            // (each run on fresh ground: a second run in the first one's hole digs and fills differently)
            // (away from where the grain dig tests dig, z -100 and -76)
            Vector3 at = new Vector3(30f - 22f * swingRuns++, 0f, -150f); at.y = site.SurfaceY(at);
            rb.isKinematic = true; e.transform.SetPositionAndRotation(at, Quaternion.identity);
            e.SetPose(10f, -70f, 0f, 0f); e.fuel = e.fuelCapacity; Physics.SyncTransforms();
            e.TestControl(new MiniExcavator.Inputs());
            for (int i = 0; i < 10; i++) yield return new WaitForFixedUpdate();
            rb.isKinematic = false;
            var sim = FPSBase.Grains.GrainSim.I;
            Check(sim != null && e.GrainMode, $"grain dirt on and the {which} bucket in it");
            if (sim == null) yield break;
            float cap = e.bucketCapacity;
            for (float t = 0f; t < 4f && !site.IsUnderground(e.bucketTip.position + Vector3.down * 0.25f * e.sizeScale); t += Time.deltaTime) { e.TestControl(new MiniExcavator.Inputs { boom = -1f }); yield return null; }
            for (float t = 0f; t < 6f && e.GrainCut < cap * 1.1f; t += Time.deltaTime) { e.TestControl(new MiniExcavator.Inputs { stick = -1f, bucket = -0.6f, boom = -0.15f }); yield return null; }
            log.AppendLine($"INFO  dug {e.GrainCut:0.00} m3 into a {cap:0.00} m3 bucket");
            var phases = new (string tag, MiniExcavator.Inputs inp, float secs)[]
            {
                ("curling in, swinging at once", new MiniExcavator.Inputs { bucket = -1f, boom = 0.4f, swing = 1f }, 2.5f),
                ("swinging, curled", new MiniExcavator.Inputs { bucket = -1f, boom = 0.3f, swing = 1f }, 2f),   // (curled on in, as a driver holds it)
                ("stopped", new MiniExcavator.Inputs(), 1.5f),
            };
            foreach (var (tag, inp, secs) in phases)
            {
                var gt = e.GrainToolNow;
                Vector4[] prev = null; uint[] prevS = null; Quaternion prevRot = Quaternion.identity; Vector3 prevPos = Vector3.zero;
                Vector3[] lastStep = null; int revN = 0, movN = 0; float jerkSum = 0f;
                float simMove = 0f; int simN = 0, frames = 0;
                float drawMove = 0f, drawRough = 0f; int drawN = 0; Vector3 lastDraw = Vector3.zero, lastDrawStep = Vector3.zero; bool haveDraw = false, haveStep = false;
                float angRough = 0f, angSum = 0f; int angFlip = 0, angN = 0; float lastBucket = e.BucketAngle, lastDb = 0f;
                float bodyAng = 0f, lastSw = e.SwingAngle, lastDs = 0f, swRough = 0f, swSum = 0f; int swN = 0;
                int tracked = -1, catch0 = sim.CatchUps, carryN = 0, holdN = 0, pickedAt = 0, packN = 0; float cut0 = e.StatCut;
                float simTrRough = 0f; int simTrN = 0; Vector3 lastSimTr = Vector3.zero, lastSimStep = Vector3.zero; bool haveSimTr = false, haveSimStep = false;
                for (float t = 0f; t < secs; t += Time.deltaTime)
                {
                    e.TestControl(inp); yield return null; frames++;
                    gt = e.GrainToolNow; if (gt == null) continue;
                    sim.Snapshot(out var gp, out var gs);
                    if (tracked < 0 || (gs.Length > tracked && (gs[tracked] & 1u) == 0u))
                    {
                        // a grain near the top of the load, in the middle
                        float best = -99f;
                        for (int i = 0; i < sim.HighWater; i++)
                        {
                            if ((gs[i] & 1u) == 0u) continue;
                            Vector3 l = Quaternion.Inverse(gt.rot) * ((Vector3)gp[i] - gt.pos);
                            if (l.x < gt.capMin.x || l.x > gt.capMax.x || l.z < gt.capMin.z || l.z > gt.capMax.z || l.y < gt.capMin.y - gt.heapAbove || l.y > gt.capMax.y) continue;
                            float score = -l.y - Mathf.Abs(l.x);
                            if (score > best) { best = score; tracked = i; }
                        }
                        sim.TrackSlot = tracked; sim.TrackTool = gt; haveDraw = false; haveStep = false; haveSimTr = false; haveSimStep = false; pickedAt = Time.frameCount;
                    }
                    if (gt.carry) carryN++; if (gt.hold) holdN++; if (gt.packed) packN++;
                    if (tracked >= 0 && tracked < gp.Length)
                    {
                        Vector3 ls = Quaternion.Inverse(gt.rot) * ((Vector3)gp[tracked] - gt.pos);
                        if (haveSimTr) { Vector3 st = ls - lastSimTr; if (haveSimStep) { simTrRough += (st - lastSimStep).magnitude; simTrN++; } lastSimStep = st; haveSimStep = true; }
                        if (frames <= 12 && tag != "curling in, swinging at once") log.AppendLine($"INFO      f{frames} slot {tracked}: sim local {ls:0.000}, drawn local {sim.TrackedLocal:0.000} (drawn in frame {sim.TrackedFrame - Time.frameCount}), reads {sim.DrawReads}, carry {gt.carry}, tool at {gt.pos:0.00}, drawn tool at {(gt.follow != null ? gt.follow.position : Vector3.zero):0.00}");
                        lastSimTr = ls; haveSimTr = true;
                    }
                    if (prev != null)
                    {
                        // the grains in the bucket, in its frame, last frame and now
                        Quaternion inv0 = Quaternion.Inverse(prevRot), inv1 = Quaternion.Inverse(gt.rot);
                        for (int i = 0; i < sim.HighWater && i < prev.Length; i++)
                        {
                            if ((gs[i] & 1u) == 0u || (prevS[i] & 1u) == 0u) continue;
                            Vector3 l0 = inv0 * ((Vector3)prev[i] - prevPos), l1 = inv1 * ((Vector3)gp[i] - gt.pos);
                            if (l1.x < gt.capMin.x || l1.x > gt.capMax.x || l1.z < gt.capMin.z || l1.z > gt.capMax.z || l1.y < gt.capMin.y - gt.heapAbove || l1.y > gt.capMax.y) continue;
                            simMove += (l1 - l0).magnitude; simN++;
                            // shaking: a grain whose motion against the bucket turns back on itself from one frame to the next
                            Vector3 stp = l1 - l0;
                            if (lastStep != null && i < lastStep.Length && lastStep[i] != Vector3.zero && stp.magnitude > 0.004f && lastStep[i].magnitude > 0.004f)
                            { movN++; if (Vector3.Dot(stp, lastStep[i]) < 0f) revN++; jerkSum += (stp - lastStep[i]).magnitude; }
                            if (lastStep == null || lastStep.Length < gp.Length) { var ns = new Vector3[gp.Length]; if (lastStep != null) System.Array.Copy(lastStep, ns, lastStep.Length); lastStep = ns; }
                            lastStep[i] = stp;
                        }
                    }
                    prev = gp; prevS = gs; prevRot = gt.rot; prevPos = gt.pos;
                    if (sim.TrackedFrame >= Time.frameCount - 1 && tracked >= 0 && Time.frameCount - pickedAt >= 2)   // (the first frame after picking it shows the last one's)
                    {
                        Vector3 d = sim.TrackedLocal;
                        if (haveDraw) { Vector3 step = d - lastDraw; drawMove += step.magnitude; if (haveStep) drawRough += (step - lastDrawStep).magnitude; lastDrawStep = step; haveStep = true; drawN++; }
                        lastDraw = d; haveDraw = true;
                    }
                    float db = e.BucketAngle - lastBucket; lastBucket = e.BucketAngle;
                    if (angN > 0 && Mathf.Abs(db) > 0.05f && Mathf.Abs(lastDb) > 0.05f && Mathf.Sign(db) != Mathf.Sign(lastDb)) angFlip++;
                    if (angN > 0) angRough += Mathf.Abs(db - lastDb);
                    angSum += Mathf.Abs(db); lastDb = db; angN++;
                    float ds = Mathf.DeltaAngle(lastSw, e.SwingAngle) / Mathf.Max(1e-4f, Time.deltaTime); lastSw = e.SwingAngle;
                    if (swN > 0) swRough += Mathf.Abs(ds - lastDs); swSum += Mathf.Abs(ds); lastDs = ds; swN++;
                    bodyAng = Mathf.Max(bodyAng, rb.angularVelocity.x * rb.angularVelocity.x + rb.angularVelocity.z * rb.angularVelocity.z);
                }
                float simPer = simN > 0 ? simMove / simN : 0f;
                float revShare = movN > 0 ? (float)revN / movN : 0f;
                log.AppendLine($"INFO    {tag}: shaking: of the grains moving over 4 mm a frame against the bucket, {revShare * 100f:0}% turn back the next frame ({movN} seen), jerk {(movN > 0 ? jerkSum / movN * 1000f : 0f):0.0} mm");
                float drawUneven = drawN > 1 ? drawRough / (drawN - 1) : 0f;
                log.AppendLine($"INFO  {tag}: {frames} frames ({frames / secs:0} fps); {(e.GrainToolNow != null ? e.GrainToolNow.Inside : 0)} grains in the bucket, each moving {simPer * 1000f:0.0} mm a frame against it (sim); "
                    + $"a top grain as drawn moves {(drawN > 0 ? drawMove / drawN * 1000f : 0f):0.0} mm a frame, unevenly by {drawUneven * 1000f:0.0} mm; "
                    + $"bucket {angSum / Mathf.Max(1, angN):0.00} deg a frame, unevenly by {angRough / Mathf.Max(1, angN - 1):0.00}, {angFlip} reversals; body tilting up to {Mathf.Sqrt(bodyAng) * Mathf.Rad2Deg:0.0} deg/s; the same grain in the sim uneven by {(simTrN > 0 ? simTrRough / simTrN * 1000f : 0f):0.0} mm; carrying {carryN}/{frames} frames, holding {holdN}, packed {packN}; cut {e.StatCut - cut0:0.00} m3 in it; {sim.CatchUps - catch0} grain steps merged; the house swung {swSum / Mathf.Max(1, swN):0.0} deg/s, its speed jumping {swRough / Mathf.Max(1, swN - 1):0.0} deg/s a frame");
                int inNow = e.GrainToolNow != null ? e.GrainToolNow.Inside : 0, full = Mathf.RoundToInt(cap / FPSBase.Grains.GrainSim.Vg);
                // curling in out of the cut and swinging at once: the dirt is still flowing in (the bucket slices the bank as it goes), but it
                // stays in, and doesn't rattle about; once curled, it rides still
                // (from run to run it keeps 1500 to 2800 grains of the 70 t's 4300 and 11 to 27% turn back; the old way kept 1100 to 1400)
                if (tag.StartsWith("curling")) Check(inNow > full * 0.33f && revShare < 0.3f, $"{tag}: the load stays in and doesn't rattle ({inNow} grains of a bucketful's {full}; {revShare * 100f:0}% of the moving ones turn back each frame)");
                else Check(simPer < 0.006f, $"{tag}: the load sits still in the bucket ({simPer * 1000f:0.0} mm a frame against it)");
                Check(angFlip <= 1, $"{tag}: the bucket holds steady ({angFlip} reversals)");
            }
            sim.TrackSlot = -1; sim.TrackTool = null;
            // (its clods back into the ground: left lying about, the next test counted them settling as its own)
            e.TestControl(null); Destroy(e.gameObject);
            for (int i = 0; i < 5; i++) yield return new WaitForFixedUpdate();
            for (float w = 0f; w < 5f && (sim.AliveCount > 0 || sim.PendingVolume > 0f); w += Time.deltaTime) { sim.FlushAll(); yield return null; }
            FPSBase.Grains.GrainArgs.GrainDirt = false;
        }

        // (Nov 29 2026, "the rocks are not movable or simulated in the river beds...") a river's bed: the big stones near you are real rocks
        IEnumerator BedRockTests()
        {
            var ms = FPSBase.World.MapSettings.Default; ms.seed = 4242; ms.hills = 0.7f; ms.cliffs = 0.4f; ms.mountains = 0.8f; ms.rivers = 3;
            FPSBase.World.WorldGen.Generate(ms);
            yield return null;
            var rivers = FPSBase.World.WorldGen.Rivers;
            var gb = FPSBase.World.WorldGen.Bounds;
            Vector3 p = default; bool got = false;
            foreach (var rv in rivers)
            {
                if (rv.creek || got) continue;
                for (int j = 20; j < rv.path.Count - 40 && !got; j += 4)
                {
                    var q = rv.path[j];
                    if (FPSBase.World.WorldGen.Protected(q.x, q.z) > 0.01f || Mathf.Abs(q.x - FPSBase.World.WorldGen.HighwayX(q.z)) < 90f) continue;
                    if (q.x < gb.xMin + 90f || q.x > gb.xMax - 90f || q.z < gb.yMin + 90f || q.z > gb.yMax - 90f) continue;
                    p = q; got = true;
                }
            }
            Check(got, "a stretch of river out in the country to test on");
            if (!got) yield break;
            p.y = FPSBase.World.WorldGen.GroundY(p.x, p.z);
            var cam = Camera.main != null ? Camera.main : TuftRenderer.ActiveCamera();
            var player = cam != null ? cam.GetComponentInParent<FPSBase.Player.SourceMovement>() : null;
            if (player != null) { player.enabled = false; var pl = player.GetComponent<FPSBase.Player.PlayerLook>(); if (pl != null) pl.enabled = false; }
            var vcam = cam != null ? cam.GetComponent<VehicleCamera>() : null; if (vcam != null) vcam.enabled = false;
            int made0 = FPSBase.World.RiverWater.RealMade;
            for (int i = 0; i < 240; i++)
            {
                if (cam != null) cam.transform.SetPositionAndRotation(p + new Vector3(0f, 6f, -10f), Quaternion.LookRotation(new Vector3(0f, -6f, 10f)));
                FPSBase.World.CountryGround.Step(p);
                yield return null;
            }
            FPSBase.World.RiverWater.Place(p);
            yield return null;
            var real = new System.Collections.Generic.List<Boulder>();
            foreach (var b in Boulder.All) if (b != null && FPSBase.World.RiverWater.IsBedStone(b.NetId)) real.Add(b);
            int drawn = 0, twins = 0;
            var ids = new System.Collections.Generic.HashSet<int>(); foreach (var b in real) ids.Add(b.NetId);
            foreach (var (at, size, id) in FPSBase.World.RiverWater.DrawnStones()) { drawn++; if (ids.Contains(id)) twins++; }
            {
                int big = 0, bigNear = 0; float maxS = 0f; var eyeC = TuftRenderer.ActiveCamera();
                foreach (var (at, size, id) in FPSBase.World.RiverWater.DrawnStones()) { maxS = Mathf.Max(maxS, size); if (size >= FPSBase.World.RiverWater.RealSize) { big++; if (Vector2.Distance(new Vector2(at.x, at.z), new Vector2(p.x, p.z)) < 16f) bigNear++; } }
                log.AppendLine($"INFO  (drawn: {big} big enough, {bigNear} of them within 16 m; the biggest {maxS:0.00}; the eye at {(eyeC != null ? eyeC.transform.position.ToString() : "none")}, {cam?.name})");
            }
            // (stood by the nearest big stone in the bed)
            {
                Vector3 nb = p; float nd = float.MaxValue;
                foreach (var (at, size, id) in FPSBase.World.RiverWater.DrawnStones()) if (size >= FPSBase.World.RiverWater.RealSize) { float dd = (at - p).sqrMagnitude; if (dd < nd) { nd = dd; nb = at; } }
                if (nd < float.MaxValue)
                {
                    p = nb;
                    for (int i = 0; i < 90; i++) { if (cam != null) cam.transform.SetPositionAndRotation(p + new Vector3(0f, 6f, -10f), Quaternion.LookRotation(new Vector3(0f, -6f, 10f))); FPSBase.World.CountryGround.Step(p); yield return null; }
                }
                real.Clear(); foreach (var b in Boulder.All) if (b != null && FPSBase.World.RiverWater.IsBedStone(b.NetId)) real.Add(b);
                ids.Clear(); foreach (var b in real) ids.Add(b.NetId);
                drawn = 0; twins = 0; foreach (var (at, size, id) in FPSBase.World.RiverWater.DrawnStones()) { drawn++; if (ids.Contains(id)) twins++; }
            }
            log.AppendLine($"INFO  by the river at {p}: {real.Count} of its stones real rocks ({FPSBase.World.RiverWater.RealMade - made0} made), {drawn} little ones drawn");
            Check(real.Count >= 5, $"the big stones in the bed near you are real rocks ({real.Count})");
            Check(drawn > 50, $"the little ones still drawn ({drawn})");
            Check(twins == 0, $"none drawn twice ({twins})");
            if (real.Count == 0) yield break;
            // lying still in the bed, then shoved
            yield return new WaitForSeconds(1f);
            Boulder rock = real[0]; float bestD = float.MaxValue;
            foreach (var b in real) { float d = (b.transform.position - p).sqrMagnitude; if (d < bestD) { bestD = d; rock = b; } }
            Vector3 r0 = rock.transform.position; var rrb = rock.GetComponent<Rigidbody>();
            float settled = (rock.transform.position - rock.Born).magnitude;
            Check(settled < 0.35f, $"one lies still where it was in the bed ({settled:0.00} m from it)");
            for (int i = 0; i < 20; i++) { rrb.AddForce(Vector3.right * rrb.mass * 30f); yield return new WaitForFixedUpdate(); }
            for (int i = 0; i < 60; i++) yield return new WaitForFixedUpdate();
            float moved = Vector3.Distance(rock.transform.position, r0);
            log.AppendLine($"INFO  a {rrb.mass:0} kg bed rock shoved: it moved {moved:0.00} m");
            Check(moved > 0.3f, $"and shoved, it moves ({moved:0.00} m)");
            // the bed's stones laid again (the ground changed there): the real one isn't drawn back in
            FPSBase.World.RiverWater.StonesChanged(r0.x, r0.z);
            for (int i = 0; i < 120; i++) { if (cam != null) cam.transform.SetPositionAndRotation(p + new Vector3(0f, 6f, -10f), Quaternion.LookRotation(new Vector3(0f, -6f, 10f))); yield return null; }
            twins = 0; foreach (var (at, size, id) in FPSBase.World.RiverWater.DrawnStones()) if (id == rock.NetId) twins++;
            Check(twins == 0, "laid again, the moved one isn't drawn back where it was");
            if (player != null) { player.enabled = true; var pl = player.GetComponent<FPSBase.Player.PlayerLook>(); if (pl != null) pl.enabled = true; }
            if (vcam != null) vcam.enabled = true;
        }

        // (Nov 29 2026, "the excavators stil get stuck to easily ... its currently beached on two little peaks of dirt ... it needs to deform the
        // ground if your dragging your belly or if u hit a hill with your counter weight you should feel the hydralics stop and have to give it
        // more swing to push the dirt out of the way with the counter weight") the 50 t and 70 t left on two humps of dirt under the belly, then
        // driven on; and swung round into a bank behind the house
        static int beachRuns;
        IEnumerator BeachedTests()
        {
            var site = DigSite.Instance;
            var dealer = FindFirstObjectByType<VehicleDealer>();
            foreach (var which in new[] { "50 t", "70 t" })
            {
                GameObject prefab = null;
                foreach (var l in dealer.listings) if (l.prefab != null && l.prefab.GetComponent<ExcavatorLinkage>() != null && l.name.Contains(which)) prefab = l.prefab;
                if (prefab == null) { log.AppendLine($"INFO  no {which} excavator"); continue; }
                var e = Instantiate(prefab, new Vector3(0f, -50f, 0f), Quaternion.identity).GetComponent<MiniExcavator>();
                var rb = e.GetComponent<Rigidbody>();
                // (its own ground)
                Vector3 at = Vector3.zero; int bk = beachRuns++;
                foreach (var cand in new[] { new Vector3(70f + 30f * bk, 0f, -140f), new Vector3(70f + 30f * bk, 0f, -100f), new Vector3(-40f - 30f * bk, 0f, -100f) })
                    if (site.Contains(cand + Vector3.forward * 12f) && site.Contains(cand - Vector3.forward * 12f) && site.Contains(cand + Vector3.right * 12f) && site.Contains(cand - Vector3.right * 12f)) { at = cand; break; }
                at.y = site.SurfaceY(at);
                Check(site.Contains(at + Vector3.forward * 12f) && site.Contains(at - Vector3.forward * 12f), $"{which}: dig ground there ({at})");
                // two humps of loose dirt between the tracks, a few metres apart, as high as the belly's clearance and a bit
                float len = 0f; foreach (var col in e.GetComponentsInChildren<Collider>()) if (!col.isTrigger) len = Mathf.Max(len, col.bounds.extents.z);
                Vector3 h1 = at + Vector3.forward * 1.2f * e.sizeScale, h2 = at - Vector3.forward * 1.2f * e.sizeScale;
                for (int k = 0; k < 6; k++) { site.Deposit(h1, new MaterialLoad(0.35f * e.sizeScale, 0f), 0.6f * e.sizeScale); site.Deposit(h2, new MaterialLoad(0.35f * e.sizeScale, 0f), 0.6f * e.sizeScale); }
                site.SettleNow();
                float hump0 = Mathf.Max(site.SurfaceY(h1), site.SurfaceY(h2)) - at.y;
                // dropped onto them (the belly on the humps), and let settle
                rb.isKinematic = true;
                e.transform.SetPositionAndRotation(at + Vector3.up * (hump0 + 0.6f), Quaternion.identity); rb.position = e.transform.position; rb.rotation = Quaternion.identity;
                e.SetPose(30f, -60f, -30f, 0f); e.fuel = e.fuelCapacity; Physics.SyncTransforms();
                e.TestControl(new MiniExcavator.Inputs());
                for (int i = 0; i < 5; i++) yield return new WaitForFixedUpdate();
                rb.isKinematic = false;
                for (float t = 0f; t < 3f; t += Time.fixedDeltaTime) yield return new WaitForFixedUpdate();
                var susp = e.suspension;
                log.AppendLine($"INFO  {which}: humps {hump0:0.00} m high under the belly; it sits {e.transform.position.y - at.y:0.00} m up, {(susp != null ? susp.Touching : -1)} of {(susp != null ? susp.Contacts : -1)} track points on the ground");
                // driven on
                Vector3 p0 = e.transform.position; float shoved0 = BodyDirt.Shoved;
                for (float t = 0f; t < 8f; t += Time.fixedDeltaTime) { e.TestControl(new MiniExcavator.Inputs { tracks = 1f }); yield return new WaitForFixedUpdate(); }
                e.TestControl(new MiniExcavator.Inputs());
                Vector3 d = e.transform.position - p0; d.y = 0f;
                float hump1 = Mathf.Max(site.SurfaceY(h1), site.SurfaceY(h2)) - at.y;
                log.AppendLine($"INFO  {which}: driven 8 s it went {d.magnitude:0.0} m; the humps {hump0:0.00} -> {hump1:0.00} m; {BodyDirt.Shoved - shoved0:0.00} m3 shoved by the body; {(susp != null ? susp.Touching : -1)} track points down");
                Check(d.magnitude > 2.5f, $"{which}: beached on two humps of dirt, it squashes them and drives off ({d.magnitude:0.0} m in 8 s)");
                // the house swung round into a bank: a heap behind it, to its right
                rb.isKinematic = true; yield return new WaitForFixedUpdate();
                Vector3 bAt = e.transform.position; bAt.y = site.SurfaceY(bAt);
                e.transform.SetPositionAndRotation(bAt + Vector3.up * 0.3f, Quaternion.identity); rb.position = e.transform.position; rb.rotation = Quaternion.identity;
                e.SetPose(30f, -60f, -30f, 0f); Physics.SyncTransforms();
                // (a bank of unbroken ground the back of the house comes round into, 60 degrees on: the machine down in a pit dug round it, the
                // pit's wall standing a little higher than the bottom of the counterweight. A heap of loose dirt that high runs out under the tracks)
                float rear = e.HouseReach;
                float cwBottom = float.MaxValue; foreach (var col in e.upper.GetComponentsInChildren<Collider>()) { if (col.isTrigger || col.transform.IsChildOf(e.boomPivot)) continue; cwBottom = Mathf.Min(cwBottom, col.bounds.min.y); }
                Bounds under = new Bounds(bAt, Vector3.zero); foreach (var col in e.GetComponentsInChildren<Collider>()) { if (col.isTrigger || col.transform.IsChildOf(e.upper)) continue; under.Encapsulate(col.bounds); }
                float deep = cwBottom - (bAt.y + 0.3f) + 0.6f, gy0 = bAt.y;
                Vector3 axis = bAt;
                site.TestCut(bAt, rear + 3f, rear + 3f, (x, z) =>
                {
                    Vector3 d = new Vector3(x - axis.x, 0f, z - axis.z);
                    bool tracks = Mathf.Abs(d.x) < under.extents.x + 0.4f && Mathf.Abs(d.z) < under.extents.z + 0.4f;
                    float ang = Vector3.SignedAngle(Vector3.back, d, Vector3.up); // (the swing angle the back of the house points here at)
                    bool wall = ang > 20f && ang < 150f && d.magnitude > rear * 0.55f;
                    return tracks || !wall ? gy0 - deep : 1e4f;
                });
                site.SettleNow();
                bAt.y = gy0 - deep;
                e.transform.SetPositionAndRotation(bAt + Vector3.up * 0.3f, Quaternion.identity); rb.position = e.transform.position; rb.rotation = Quaternion.identity;
                Physics.SyncTransforms();
                cwBottom -= deep;
                Vector3 bank = bAt + Quaternion.Euler(0f, 60f, 0f) * Vector3.back * rear * 0.9f;
                log.AppendLine($"INFO  {which}: the counterweight reaches {rear:0.0} m behind, its bottom {cwBottom - bAt.y:0.00} m up; the bank there {site.SurfaceY(bank) - bAt.y:0.00} m up; the house feels the dirt at {e.HousePointCount} points");
                rb.isKinematic = false;
                for (int i = 0; i < 60; i++) yield return new WaitForFixedUpdate();
                log.AppendLine($"INFO  {which}: the house feels: {e.HouseProbe()}");
                // half a stick: it stops at the bank (the swing stalls)
                float s0 = e.SwingAngle; float heldMax = 0f; float tiltMax = 0f;
                for (float t = 0f; t < 4f; t += Time.fixedDeltaTime) { e.TestControl(new MiniExcavator.Inputs { swing = 0.4f }); yield return new WaitForFixedUpdate(); heldMax = Mathf.Max(heldMax, e.HouseHeld); tiltMax = Mathf.Max(tiltMax, Vector3.Angle(e.transform.up, Vector3.up)); }
                float half = e.SwingAngle - s0;
                log.AppendLine($"INFO  {which}: after half a stick ({half:0} deg): {e.HouseProbe()}");
                // the stick all the way: it shoves the dirt out of the way and comes round
                for (float t = 0f; t < 10f; t += Time.fixedDeltaTime) { e.TestControl(new MiniExcavator.Inputs { swing = 1f }); yield return new WaitForFixedUpdate(); heldMax = Mathf.Max(heldMax, e.HouseHeld); tiltMax = Mathf.Max(tiltMax, Vector3.Angle(e.transform.up, Vector3.up)); }
                e.TestControl(new MiniExcavator.Inputs());
                float full = e.SwingAngle - s0 - half;
                log.AppendLine($"INFO  {which}: swung into the bank: half a stick {half:0} deg in 4 s, then the full stick {full:0} deg in 10 s; held back up to {heldMax:0.00}; the machine tipped up to {tiltMax:0.0} deg; the bank now {site.SurfaceY(bank) - bAt.y:0.00} m up");
                Check(heldMax > 0.3f, $"{which}: the counterweight hitting the bank holds the swing back ({heldMax:0.00})");
                Check(half < 70f, $"{which}: a little swing won't push it through ({half:0} deg)");
                Check(full + half > 120f, $"{which}: full swing shoves the dirt out of the way and comes round ({full + half:0} deg in all)");
                Check(tiltMax < 12f, $"{which}: without throwing the machine about ({tiltMax:0.0} deg)");
                Destroy(e.gameObject);
                yield return new WaitForFixedUpdate();
            }
        }

        // (Nov 29 2026, "my frames dip to like 20 when digging") digging where four of the landscape's dig ground pieces meet: each redrew
        // its own two or three pieces a frame, 5 to 7 in all at 2.5 ms each. Now they share the few milliseconds, and none is left out
        IEnumerator SharedFlushTests()
        {
            Check(FPSBase.World.CountryGround.Enabled, "the country dig ground is on");
            if (!FPSBase.World.CountryGround.Enabled) yield break;
            float G(float x, float z) => FPSBase.World.LowPolyTerrain.DrawnHeightAt(x, z, out float y) ? y : 0f;
            // out on the hills east of the mine, where four pieces meet (28 m pieces)
            Vector3 p = new Vector3(252f, 0f, -56f); p.y = G(p.x, p.z);
            var cam = Camera.main;
            for (int i = 0; i < 160; i++)
            {
                foreach (var c in new[] { cam, TuftRenderer.ActiveCamera() })
                    if (c != null) c.transform.SetPositionAndRotation(p + new Vector3(0f, 4f, -10f), Quaternion.LookRotation(new Vector3(0f, -4f, 10f)));
                FPSBase.World.CountryGround.Step(p); yield return null;
            }
            var sites = new System.Collections.Generic.List<DigSite>();
            foreach (var d in new[] { new Vector3(-1.5f, 0f, -1.5f), new Vector3(1.5f, 0f, -1.5f), new Vector3(-1.5f, 0f, 1.5f), new Vector3(1.5f, 0f, 1.5f) })
            {
                var s = DigSite.At(p + d); if (s != null && s.countryTile && !sites.Contains(s)) sites.Add(s);
            }
            int awake = sites.FindAll(s => s.isActiveAndEnabled).Count;
            log.AppendLine($"INFO  {sites.Count} pieces meet there, {awake} of them awake");
            sites.RemoveAll(s => !s.isActiveAndEnabled); // (one asleep isn't redrawn at all: it's drawn far, as it was)
            Check(sites.Count >= 3, $"three or four pieces of dig ground meet there, awake ({sites.Count})");
            if (sites.Count == 0) yield break;
            // (stood there all along: away from them, the country lets the far pieces go)
            void StandThere()
            {
                foreach (var c in new[] { cam, TuftRenderer.ActiveCamera() })
                    if (c != null) c.transform.SetPositionAndRotation(p + new Vector3(0f, 4f, -10f), Quaternion.LookRotation(new Vector3(0f, -4f, 10f)));
                FPSBase.World.CountryGround.Step(p);
            }
            for (int i = 0; i < 20; i++) { StandThere(); yield return null; }
            int was = sites.Count; sites.RemoveAll(s => s == null);
            if (sites.Count < was) log.AppendLine($"INFO    {was - sites.Count} of them was made again meanwhile, left out");
            Check(sites.Count >= 3, $"three or four pieces still there ({sites.Count})");
            if (sites.Count == 0) yield break;
            // all four dug all over at once (each is drawn in pieces): how many pieces a frame, and does each get its turn
            int total = 0; foreach (var s in sites) total += s.TestDirtyAll();
            int n = 0, most = 0, firstAll = -1; double worstMs = 0, sumMs = 0; int[] firstAt = new int[sites.Count], mine = new int[sites.Count];
            for (int k = 0; k < firstAt.Length; k++) firstAt[k] = -1;
            bool AllDone() => !sites.Exists(s => s == null || s.RedrawDue);
            for (int f = 0; f < 600 && !AllDone(); f++)
            {
                for (int k = 0; k < sites.Count; k++) mine[k] = sites[k].MyRebuilds;
                StandThere();
                if (sites.Exists(s => s == null)) { log.AppendLine($"INFO    piece {sites.FindIndex(s => s == null)} went on frame {f}"); break; }
                double ms0 = DigSite.RebuildMs;
                yield return null;
                int pieces = 0;
                for (int k = 0; k < sites.Count; k++) { int d = sites[k].MyRebuilds - mine[k]; pieces += d; if (d > 0 && firstAt[k] < 0) firstAt[k] = f; }
                double ms = DigSite.RebuildMs - ms0;
                most = Mathf.Max(most, pieces); worstMs = System.Math.Max(worstMs, ms); sumMs += ms; n++;
                if (firstAll < 0 && System.Array.TrueForAll(firstAt, a => a >= 0)) firstAll = f;
            }
            log.AppendLine($"INFO  four pieces of dig ground all redrawn at once ({total} pieces): {(DigSite.SharedFlush ? "sharing the time" : "each its own time (the old way)")}, up to {most} pieces a frame, {sumMs / Mathf.Max(1, n):0.0} ms a frame on average, worst {worstMs:0.0}; done in {n} frames; each first had a turn on frame {string.Join(", ", firstAt)}");
            Check(!sites.Exists(s => s == null), "stood there, the pieces stay");
            Check(AllDone(), $"all of them are redrawn in the end ({n} frames)");
            Check(firstAll >= 0 && firstAll <= 3, $"none is left waiting: each has a turn within the first few frames ({string.Join(", ", firstAt)})");
            if (DigSite.SharedFlush) Check(most <= 5, $"they don't each redraw their two or three a frame: {most} pieces at most in a frame (of the four's)");
        }

        // (Nov 29 2026, "my frames dip to like 20 when digging") the dig's jobs, totalled, for a time per frame
        static double[] LagNow() => new[] { FPSBase.Core.LagParts.GrainStepMs, FPSBase.Core.LagParts.GrainDrawMs, FPSBase.Core.LagParts.SiteUpdMs, FPSBase.Core.LagParts.SiteLateMs,
            FPSBase.Core.LagParts.ClodMs, FPSBase.Core.LagParts.ExcavMs, DigSite.RebuildMs, DigSite.Rebuilds, DigSite.RelaxMs, DigSite.ColliderMs, FPSBase.Core.LagParts.CountryMs, FPSBase.Core.LagParts.GrassMs, DigSite.ColliderSamples, DigSite.ColliderCalls,
            FPSBase.Core.LagParts.ExcavPilesMs, FPSBase.Core.LagParts.ExcavGrainMs, FPSBase.Core.LagParts.ExcavTrackMs, FPSBase.Core.LagParts.ExcavDigMs };
        static string LagSince(double[] a, int frames)
        {
            var b = LagNow(); float f = Mathf.Max(1, frames);
            return $"grain steps {(b[0] - a[0]) / f:0.0}, grain drawing {(b[1] - a[1]) / f:0.0}, dig ground frame {(b[2] - a[2]) / f:0.0} (settling {(b[8] - a[8]) / f:0.0}), dig ground redraw {(b[3] - a[3]) / f:0.0} "
                + $"({(b[7] - a[7]) / f:0.0} pieces, {(b[6] - a[6]) / f:0.0} ms, collider {(b[9] - a[9]) / f:0.0} for {(b[12] - a[12]) / Mathf.Max(1f, (float)(b[13] - a[13])):0} points a time, {(b[13] - a[13]) / f:0.00} times a frame), clods {(b[4] - a[4]) / f:0.0}, excavators {(b[5] - a[5]) / f:0.0} (kept off the piles {(b[14] - a[14]) / f:0.0}, the bucket in the grains {(b[15] - a[15]) / f:0.0}, tracks {(b[16] - a[16]) / f:0.0}, the dig pushing back {(b[17] - a[17]) / f:0.0}), landscape {(b[10] - a[10]) / f:0.0}, grass {(b[11] - a[11]) / f:0.0}";
        }

        // (Nov 28 2026, "if i stick the excavator arm down in the ground i can go through the ground and just create a laggy hole of clods")
        // the 70 t's arm driven down into the ground with grain dirt on: how deep the steel goes, how many clods it makes, how the frames go
        static int stabRuns; static string stabMachine = "70 t";
        IEnumerator GrainStabTests()
        {
            var site = DigSite.Instance;
            FPSBase.Grains.GrainArgs.GrainDirt = true;
            var dealer = FindFirstObjectByType<VehicleDealer>();
            GameObject prefab = null;
            foreach (var l in dealer.listings) if (l.prefab != null && l.prefab.GetComponent<ExcavatorLinkage>() != null && l.name.Contains(stabMachine)) prefab = l.prefab;
            var e = Instantiate(prefab, new Vector3(0f, -50f, 0f), Quaternion.identity).GetComponent<MiniExcavator>();
            var rb = e.GetComponent<Rigidbody>();
            // (its own ground: not where the grain dig tests dig, at (30, -100))
            Vector3 at = new Vector3(70f + 25f * stabRuns++, 0f, -100f); at.y = site.SurfaceY(at);
            rb.isKinematic = true; e.transform.SetPositionAndRotation(at, Quaternion.identity);
            e.SetPose(10f, -70f, 0f, 0f); e.fuel = e.fuelCapacity; Physics.SyncTransforms();
            e.TestControl(new MiniExcavator.Inputs());
            for (int i = 0; i < 10; i++) yield return new WaitForFixedUpdate();
            rb.isKinematic = false;
            var sim = FPSBase.Grains.GrainSim.I;
            Check(sim != null && e.GrainMode, "grain dirt on and the 70 t's bucket in it");
            if (sim == null) yield break;
            foreach (var (tag, inp) in new[] { ("boom down, stick out", new MiniExcavator.Inputs { boom = -1f, stick = 1f }), ("boom down, stick in", new MiniExcavator.Inputs { boom = -1f, stick = -1f }), ("boom down, stick in, bucket curling", new MiniExcavator.Inputs { boom = -1f, stick = -1f, bucket = -1f }) })
            {
                float ground0 = site.SurfaceY(e.bucketTip.position); int g0 = sim.AliveCount; float cut0 = e.StatCut; double dug0 = sim.DigVolume;
                float stick0 = e.StickAngle, bucket0 = e.BucketAngle; float dragMax = 0f, slowMin = 1f, spill0 = e.GrainSpilled;
                float deepest = 0f, worst = 0f, sum = 0f; int n = 0;
                double[] lp0 = LagNow(); double upd = 0, fix = 0;
                for (float t = 0f; t < 8f; t += Time.deltaTime)
                {
                    e.TestControl(inp); yield return null;
                    float ms = Time.unscaledDeltaTime * 1000f; worst = Mathf.Max(worst, ms); sum += ms; n++;
                    upd += FPSBase.Core.LagTiming.LastUpdate; fix += FPSBase.Core.LagTiming.LastFixedScripts;
                    Vector3 tip = e.bucketTip.position; float surf = site.SurfaceY(tip);
                    deepest = Mathf.Max(deepest, surf - tip.y);
                    dragMax = Mathf.Max(dragMax, e.HeapDrag); slowMin = Mathf.Min(slowMin, e.DigSlow);
                    if (n % 120 == 0) log.AppendLine($"INFO    {tag} {t:0.0}s: tip {surf - tip.y:0.00} m under the ground there ({tip.y - ground0:0.00} m from where it started), boom {e.BoomAngle:0} stick {e.StickAngle:0} bucket {e.BucketAngle:0}, machine lifted {e.transform.position.y - at.y:0.00} m, grains {sim.AliveCount}, dug {sim.DigVolume - dug0:0.00} m3, pressing {e.Pressing}, scooping {e.LastScooping}; scooped {e.GrainScooped:0.00} pushed {e.GrainPushed:0.00} held {e.GrainHeld():0.00} of {e.bucketCapacity:0.00}, tool {(e.GrainToolNow != null ? e.GrainToolNow.Inside : -1)}");
                }
                e.TestControl(new MiniExcavator.Inputs());
                log.AppendLine($"INFO  {tag}: deepest the teeth got under the ground {deepest:0.00} m; {sim.AliveCount - g0} more grains, cut {e.StatCut - cut0:0.00} m3, frames {sum / Mathf.Max(1, n):0} ms on average, worst {worst:0}");
                log.AppendLine($"INFO  {tag}: a frame's time (ms): frame scripts {upd / Mathf.Max(1, n):0.0}, physics-step scripts {fix / Mathf.Max(1, n):0.0}; " + LagSince(lp0, n));
                // (a full bucket's overflow went to the map's (0, 0): the collider was redone from the hole to there, 430 000 points a frame, 25 ms)
                double colPts = (DigSite.ColliderSamples - lp0[12]) / System.Math.Max(1.0, DigSite.ColliderCalls - lp0[13]);
                Check(colPts < 60000, $"{tag}: only the ground round the bucket is redone for the physics ({colPts:0} points a time)");
                // (put back where it was cut, the overflow was cut again and again: 657 m3 "cut" in 8 s)
                Check(e.StatCut - cut0 < 40f, $"{tag}: a full bucket doesn't cut the same dirt over and over (cut {e.StatCut - cut0:0.0} m3, {e.GrainSpilled - spill0:0.0} m3 of it spilled behind the bucket)");
                log.AppendLine($"INFO  {tag}: the stick went {e.StickAngle - stick0:0} deg, the bucket {e.BucketAngle - bucket0:0} deg in 8 s; heap drag up to {dragMax:0.00}, slowed to {slowMin:0.00} of full speed at most; {(e.GrainToolNow != null ? e.GrainToolNow.Inside : 0)} grains in the bucket");
                // (the 70 t's bucket is 5.4 m3, about 4300 grains: under two bucketfuls, not the 32 000 it made before)
                Check(sim.AliveCount - g0 < 8000, $"{tag}: shoving the arm down doesn't make a hole full of clods ({sim.AliveCount - g0} grains)");
                yield return To(e, 10f, -70f, 0f, 4f);
            }
            Destroy(e.gameObject); FPSBase.Grains.GrainArgs.GrainDirt = false;
            IEnumerator To(MiniExcavator m, float boom, float stick, float bucket, float secs)
            {
                for (float t = 0f; t < secs; t += Time.deltaTime)
                {
                    float eb = boom - m.BoomAngle, es = stick - m.StickAngle, ek = bucket - m.BucketAngle;
                    if (Mathf.Abs(eb) < 1.5f && Mathf.Abs(es) < 2f && Mathf.Abs(ek) < 3f) break;
                    m.TestControl(new MiniExcavator.Inputs { boom = Mathf.Clamp(eb / 6f, -1f, 1f), stick = Mathf.Clamp(es / 8f, -1f, 1f), bucket = Mathf.Clamp(ek / 10f, -1f, 1f) });
                    yield return null;
                }
                m.TestControl(new MiniExcavator.Inputs());
            }
        }

        // (Nov 28 2026, "check my log on my multiplayer host to see why my fps is low": the log had the ground redrawn and
        // slumping every frame with no one digging) a saved world, left alone: does its ground come to rest, and where doesn't it
        IEnumerator SettleWatchTests()
        {
            string path = System.Environment.GetEnvironmentVariable("PERF_SAVE");
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) { Check(false, $"the save is there ({path})"); yield break; }
            string err = "never finished";
            yield return SaveGame.Load(path, e => err = e);
            Check(err == null, $"loaded {Path.GetFileName(path)} ({err ?? "ok"})");
            var cam = Camera.main;
            log.AppendLine($"INFO  camera at {(cam != null ? cam.transform.position.ToString("F0") : "none")}");
            float secs = 60f; double t0 = Time.realtimeSinceStartupAsDouble; int lastRb = 0; long lastMv = 0;
            int rb0 = DigSite.Rebuilds; long mv0 = DigSite.RelaxMoves, lk0 = DigSite.RelaxLooks; double rl0 = DigSite.RelaxMs, rbm0 = DigSite.RebuildMs; int gc0 = System.GC.CollectionCount(0); int fr = 0;
            var pieces = new System.Collections.Generic.Dictionary<string, int>();
            while (Time.realtimeSinceStartupAsDouble - t0 < secs)
            {
                yield return null; fr++;
                if (DigSite.Rebuilds != lastRb && DigSite.LastRebuild.site != null) { string k = $"{DigSite.LastRebuild.site.name} piece {DigSite.LastRebuild.ci},{DigSite.LastRebuild.cj}"; pieces[k] = pieces.TryGetValue(k, out int c) ? c + 1 : 1; }
                lastRb = DigSite.Rebuilds;
                double el = Time.realtimeSinceStartupAsDouble - t0;
                if (fr % 60 == 0)
                {
                    log.AppendLine($"INFO  {el:0}s: {fr} frames, pieces redrawn {DigSite.Rebuilds - rb0} ({DigSite.RebuildMs - rbm0:0} ms), slumping {DigSite.RelaxMs - rl0:0} ms looked {DigSite.RelaxLooks - lk0} moved {DigSite.RelaxMoves - mv0} (last at {DigSite.LastMovePos.x:0.0},{DigSite.LastMovePos.z:0.0} by {DigSite.LastMovePos.y * 1000f:0.00} mm on {(DigSite.LastMoveSite != null ? DigSite.LastMoveSite.name : "-")}), memory clean-ups {System.GC.CollectionCount(0) - gc0}, grains {(FPSBase.Grains.GrainSim.I != null ? FPSBase.Grains.GrainSim.I.AliveCount : 0)}, clods {DirtGrains.Live}");
                    rb0 = DigSite.Rebuilds; mv0 = DigSite.RelaxMoves; lk0 = DigSite.RelaxLooks; rl0 = DigSite.RelaxMs; rbm0 = DigSite.RebuildMs; gc0 = System.GC.CollectionCount(0); fr = 0;
                }
            }
            var top = new System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<string, int>>(pieces);
            top.Sort((a, b) => b.Value.CompareTo(a.Value));
            for (int i = 0; i < Mathf.Min(10, top.Count); i++) log.AppendLine($"INFO  most redrawn: {top[i].Key} x{top[i].Value}");
            log.AppendLine("PASS  settle watch written");
        }

        IEnumerator PerfMeasure(string label, float seconds)
        {
            UnityEngine.Profiling.Profiler.enabled = true;
            var handles = new System.Collections.Generic.List<Unity.Profiling.LowLevel.Unsafe.ProfilerRecorderHandle>();
            Unity.Profiling.LowLevel.Unsafe.ProfilerRecorderHandle.GetAvailable(handles);
            var recs = new System.Collections.Generic.List<(string name, Unity.Profiling.ProfilerRecorder r)>();
            var seen = new System.Collections.Generic.HashSet<string>();
            foreach (var h in handles)
            {
                var d = Unity.Profiling.LowLevel.Unsafe.ProfilerRecorderHandle.GetDescription(h);
                string n = d.Name;
                if (n == null || !seen.Add(n)) continue;
                bool want = n.Contains("()") || n == "Physics.Simulate" || n == "FixedUpdate.PhysicsFixedUpdate" || n == "PlayerLoop"
                    || n == "Physics.Processing" || n == "Physics.ProcessReports" || n == "FixedBehaviourUpdate" || n == "BehaviourUpdate" || n == "PostLateUpdate.FinishFrameRendering"
                    || n == "Gfx.WaitForPresentOnGfxThread" || n == "GC.Collect" || n == "GC.Alloc" || n == "Physics.UpdateBodies" || n == "Physics.Interpolation" || n == "Physics.SyncColliderTransform" || n == "Physics.SyncRigidbodyTransform" || n == "GC Allocated In Frame" || n == "Main Thread" || n == "Render Thread" || n == "CPU Main Thread Frame Time" || n == "CPU Render Thread Frame Time";
                if (!want) continue;
                var r = Unity.Profiling.ProfilerRecorder.StartNew(d.Category, n, 1);
                if (r.Valid) recs.Add((n, r)); else r.Dispose();
            }
            var tot = new double[recs.Count]; var peak = new double[recs.Count];
            var frames = new System.Collections.Generic.List<double>();
            double last = Time.realtimeSinceStartupAsDouble, end = last + seconds;
            yield return null;
            last = Time.realtimeSinceStartupAsDouble;
            int fixedSteps = 0; float fs0 = Time.fixedTime;
            // the worst frames, and what the dirt was doing in them
            var worst = new System.Collections.Generic.List<(double ms, string what)>();
            double rb0 = DigSite.RebuildMs, co0 = DigSite.ColliderMs, up0 = DigSite.UploadMs, de0 = DigSite.DecorMs, rl0 = DigSite.RelaxMs, pu0 = DigSite.PushMs; long cs0 = DigSite.ColliderSamples; int rbn0 = DigSite.Rebuilds;
            int iDig = recs.FindIndex(x => x.name.Contains("DigSite.LateUpdate")), iPhys = recs.FindIndex(x => x.name == "Physics.Simulate"), iGc = recs.FindIndex(x => x.name == "GC Allocated In Frame"), iBeh = recs.FindIndex(x => x.name == "BehaviourUpdate"), iFix = recs.FindIndex(x => x.name == "FixedBehaviourUpdate");
            int iGrain = recs.FindIndex(x => x.name.Contains("DirtGrains.") && x.name.Contains("Update"));
            // what multiplayer would send: the ground cells changed, gathered every 0.12 s as the game does
            foreach (var s0 in DigSite.Ordered()) s0.TakeChangedCells(false);
            float netTimer = 0.12f; long netCells = 0, netBytes = 0, netPeak = 0; int netSends = 0;
            while (Time.realtimeSinceStartupAsDouble < end)
            {
                yield return null;
                double now = Time.realtimeSinceStartupAsDouble;
                frames.Add((now - last) * 1000.0); last = now;
                double V(int i, double div = 1e6) => i >= 0 ? recs[i].r.LastValue / div : -1;
                string what = $"dig late {V(iDig):0.0} (rebuilds {DigSite.Rebuilds - rbn0} = {DigSite.RebuildMs - rb0:0.0} ms, collider {DigSite.ColliderMs - co0:0.0} ms / {DigSite.ColliderSamples - cs0} pts, upload {DigSite.UploadMs - up0:0.0}, decor {DigSite.DecorMs - de0:0.0}, relax {DigSite.RelaxMs - rl0:0.0}, push {DigSite.PushMs - pu0:0.0}), physics {V(iPhys):0.0}, scripts {V(iBeh):0.0} + fixed {V(iFix):0.0}, grains {V(iGrain):0.0}, GC {V(iGc, 1024.0):0} KB";
                rb0 = DigSite.RebuildMs; co0 = DigSite.ColliderMs; up0 = DigSite.UploadMs; de0 = DigSite.DecorMs; rl0 = DigSite.RelaxMs; pu0 = DigSite.PushMs; cs0 = DigSite.ColliderSamples; rbn0 = DigSite.Rebuilds;
                worst.Add((frames[frames.Count - 1], what));
                if ((netTimer -= Time.unscaledDeltaTime) <= 0f)
                {
                    netTimer = 0.12f;
                    long sendBytes = 0;
                    foreach (var site in DigSite.Ordered())
                    {
                        var cells = site.TakeChangedCells(false);
                        if (cells.Count == 0) continue;
                        var raw = new MemoryStream(); var rw = new BinaryWriter(raw);
                        foreach (int c in cells) site.WriteCell(rw, c);
                        var packed = new MemoryStream();
                        using (var z = new System.IO.Compression.DeflateStream(packed, System.IO.Compression.CompressionLevel.Fastest, true)) z.Write(raw.GetBuffer(), 0, (int)raw.Length);
                        netCells += cells.Count; sendBytes += packed.Length;
                    }
                    if (sendBytes > 0) { netSends++; netBytes += sendBytes; netPeak = System.Math.Max(netPeak, sendBytes); }
                }
                if (worst.Count > 6) { worst.Sort((a, b) => b.ms.CompareTo(a.ms)); worst.RemoveAt(worst.Count - 1); }
                for (int i = 0; i < recs.Count; i++) { double ms = recs[i].r.LastValue / 1e6; if (recs[i].name == "GC Allocated In Frame") ms = recs[i].r.LastValue / 1024.0; else if (recs[i].name == "GC.Alloc") ms = recs[i].r.LastValue; tot[i] += ms; if (ms > peak[i]) peak[i] = ms; }
            }
            fixedSteps = Mathf.RoundToInt((Time.fixedTime - fs0) / Time.fixedDeltaTime);
            frames.Sort();
            int nf = Mathf.Max(1, frames.Count);
            double mean = 0; foreach (var f in frames) mean += f; mean /= nf;
            log.AppendLine($"INFO  perf {label}: {frames.Count} frames in {seconds:0} s, frame mean {mean:0.0} ms, median {frames[nf / 2]:0.0}, 95% {frames[(int)(nf * 0.95f)]:0.0}, worst {frames[nf - 1]:0.0} ms; {fixedSteps} physics steps ({fixedSteps / Mathf.Max(1, frames.Count):0.0} a frame)");
            var order = new System.Collections.Generic.List<int>(); for (int i = 0; i < recs.Count; i++) order.Add(i);
            order.Sort((a, b) => tot[b].CompareTo(tot[a]));
            for (int k = 0; k < order.Count && k < 28; k++)
            {
                int i = order[k];
                if (tot[i] / nf < 0.05) break;
                log.AppendLine(recs[i].name.StartsWith("GC")
                    ? $"INFO  perf {label}:    {recs[i].name,-58} {tot[i] / nf,8:0.0} {(recs[i].name == "GC.Alloc" ? "allocs" : "KB")} a frame (peak {peak[i]:0})"
                    : $"INFO  perf {label}:    {recs[i].name,-58} {tot[i] / nf,8:0.00} ms a frame (peak {peak[i]:0.0})");
            }
            log.AppendLine($"INFO  perf {label}:    multiplayer ground updates: {netCells / seconds:0} cells a second changed, {netBytes / 1024f / seconds:0.0} KB a second to send (biggest single send {netPeak / 1024f:0.0} KB, {netSends} sends)");
            worst.Sort((a, b) => b.ms.CompareTo(a.ms));
            foreach (var w in worst) log.AppendLine($"INFO  perf {label}:    slow frame {w.ms:0.0} ms: {w.what}");
            foreach (var x in recs) x.r.Dispose();
        }

        /// <summary>
        /// A haul truck stood with one side's tyres over the edge of a ledge (more than half the tread still on it):
        /// the solid tyres hold it up there. The old way (only the wheel's ray, from the middle of the tyre) it dropped off.
        /// </summary>
        IEnumerator TyreLedgeTests()
        {
            var dealer = FindFirstObjectByType<VehicleDealer>();
            Vector3 padAt = new Vector3(-300f, 400f, 300f);
            var pad = TestPad(padAt, "Ledge pad");
            float width = 0f;
            foreach (string name in new[] { "Haul Truck 25t", "Articulated Haul Truck 50 t", "Dump Truck 10 t" })
            {
                var pf = Prefab0(dealer, name);
                if (pf == null) { Check(false, $"found the {name}"); continue; }
                float[] roll = new float[2]; float[] drop = new float[2]; float[] sag = new float[2]; float[] rollDriven = new float[2];
                for (int run = 0; run < 2; run++)
                {
                    DumpPickup.TyreBodies = run == 0;
                    Vector3 at = padAt + new Vector3(run * 40f - 20f, 0f, name.Length * 3f);
                    // a ledge 1.2 m high, its edge running along x = at.x
                    var ledge = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    ledge.name = "Test Ledge";
                    ledge.transform.position = at + new Vector3(-6f, 0.6f, 0f);
                    ledge.transform.localScale = new Vector3(12f, 1.2f, 30f);
                    var t = Instantiate(pf, at + new Vector3(-20f, 3f, 0f), Quaternion.identity).GetComponent<DumpPickup>();
                    var trb = t.GetComponent<Rigidbody>();
                    yield return null;
                    if (run == 0 && t.TyreSupports != null && t.TyreSupports.Length > 0) width = t.TyreSupports[0].sharedMesh.bounds.size.x;
                    // the right-hand tyres: their middles 15% of the tread past the edge (so only 35% of it still on the ledge)
                    float right = float.MinValue;
                    foreach (var w in t.wheels) if (w != null) right = Mathf.Max(right, t.transform.InverseTransformPoint(w.transform.TransformPoint(w.center)).x);
                    float tw = width > 0f ? width : 0.5f;
                    trb.isKinematic = true;
                    t.transform.position = at + new Vector3(-right + tw * 0.15f, 1.2f + 1.2f, 0f);
                    trb.position = t.transform.position;
                    Physics.SyncTransforms();
                    yield return new WaitForFixedUpdate();
                    trb.isKinematic = false;
                    for (int i = 0; i < 50 * 2; i++) yield return new WaitForFixedUpdate();
                    float y0 = t.transform.position.y;
                    for (int i = 0; i < 50 * 4; i++) yield return new WaitForFixedUpdate();
                    roll[run] = Vector3.Angle(t.transform.up, Vector3.up);
                    drop[run] = (at.y + 2.4f) - t.transform.position.y;
                    // the tyres over the edge, as drawn: sitting on the ledge, or hanging down past it
                    float ledgeTop = at.y + 1.2f; string offs = "";
                    for (int i = 0; i < t.wheels.Length && i < t.wheelVisuals.Length; i++)
                    {
                        var w = t.wheels[i];
                        if (w == null || t.wheelVisuals[i] == null || t.transform.InverseTransformPoint(w.transform.position).x < 0f) continue;
                        sag[run] = Mathf.Max(sag[run], ledgeTop + w.radius - t.wheelVisuals[i].position.y);
                        offs += $" {t.TreadOffset(i):+0.00;-0.00}";
                    }
                    // and driven slowly along the edge: it stays up there
                    t.TestDrive(0.5f);
                    for (int i = 0; i < 50 * 4; i++) yield return new WaitForFixedUpdate();
                    t.TestDrive(0f);
                    rollDriven[run] = Vector3.Angle(t.transform.up, Vector3.up);
                    log.AppendLine($"INFO  {name} ({(run == 0 ? "solid tyres" : "OLD")}): the tyres over the edge drawn {sag[run]:0.00} m lower than sitting on the ledge (contact moved{offs} m); driven 4 s along the edge, leaning {rollDriven[run]:0.0}°");
                    log.AppendLine($"INFO  {name} with its right tyres 15% of the tread over a 1.2 m ledge ({(run == 0 ? "solid tyres" : "OLD: ray only")}, tyre {tw:0.00} m wide): leaning {roll[run]:0.0}°, {drop[run]:0.00} m down from where it was set, still going {trb.linearVelocity.magnitude:0.00} m/s");
                    Destroy(t.gameObject); Destroy(ledge);
                    yield return null;
                }
                Check(roll[0] < 5f && roll[1] > roll[0] + 10f, $"{name}: with a third of its tyres' tread still on a ledge, it stays up on it ({roll[0]:0.0}° lean, against {roll[1]:0.0}° the old way)");
                Check(sag[0] < 0.08f, $"{name}: and the tyres are drawn sitting on the ledge, not hanging off it ({sag[0]:0.00} m low, against {sag[1]:0.00} m the old way)");
                if (width > 0.5f) Check(rollDriven[0] < 5f, $"{name}: driven along the edge like that, it stays up on the ledge ({rollDriven[0]:0.0}° lean, against {rollDriven[1]:0.0}° the old way)");
            }
            DumpPickup.TyreBodies = true;
            // the solid tyres don't hold a truck back on flat ground
            {
                var pf = Prefab0(dealer, "Haul Truck 25t");
                float[] went = new float[2];
                for (int run = 0; run < 2 && pf != null; run++)
                {
                    DumpPickup.TyreBodies = run == 0;
                    var t = Instantiate(pf, padAt + new Vector3(run * 30f - 15f, 1.5f, -150f), Quaternion.identity).GetComponent<DumpPickup>();
                    for (int i = 0; i < 75; i++) yield return new WaitForFixedUpdate();
                    Vector3 p0 = t.transform.position;
                    t.TestDrive(1f);
                    for (int i = 0; i < 50 * 8; i++) yield return new WaitForFixedUpdate();
                    went[run] = Vector3.Distance(p0, t.transform.position);
                    Destroy(t.gameObject);
                    yield return null;
                }
                log.AppendLine($"INFO  25 t haul truck on the flat, 8 s full throttle: {went[0]:0.0} m with solid tyres, {went[1]:0.0} m the old way");
                Check(went[0] > went[1] * 0.95f, $"the solid tyres don't drag on flat ground ({went[0]:0.0} m against {went[1]:0.0} m)");
            }
            DumpPickup.TyreBodies = true;
            Destroy(pad);
        }

        /// <summary>
        /// The wash plant's generator is filled from a tidy tank or fuel trailer brought up to it, for nothing (that
        /// diesel was paid for at the pump). With none in reach it can't be filled.
        /// </summary>
        IEnumerator WashFuelTests()
        {
            var plant = FindFirstObjectByType<WashPlant>();
            var dealer = FindFirstObjectByType<VehicleDealer>();
            if (plant == null) { Check(false, "found the wash plant"); yield break; }
            // (anything already parked by it moved out of the way)
            foreach (var t0 in new System.Collections.Generic.List<FuelTank>(FuelTank.All)) if (t0 != null && plant.NearTank() == t0) { var v0 = t0.GetComponentInParent<VehicleBase>(); if (v0 != null) v0.transform.position += Vector3.up * 500f; }
            yield return null;
            plant.fuel = 10f;
            Check(plant.NearTank() == null, "with no tidy tank or fuel trailer near it, the wash plant's generator can't be filled");
            Check(plant.RefillFrom(plant.NearTank()) == 0f && plant.fuel == 10f, "and nothing goes in");
            var pf = Prefab0(dealer, "GMT400");
            var pk = Instantiate(pf, plant.transform.position + new Vector3(0f, 1.5f, -9f), Quaternion.identity).GetComponent<DumpPickup>();
            for (int i = 0; i < 50; i++) yield return new WaitForFixedUpdate();
            var tank = plant.NearTank();
            Check(tank != null && tank == pk.tidyTank, $"a pickup with a tidy tank parked by the plant: its hose reaches ({(tank != null ? tank.label : "none")}, {Vector3.Distance(pk.transform.position, plant.transform.position):0.0} m from the hopper)");
            if (tank != null)
            {
                tank.liters = 200f;
                var eco = Economy.Instance;
                float m0 = eco.Money;
                float l = plant.RefillFrom(tank);
                Check(Mathf.Abs(plant.fuel - plant.fuelCapacity) < 0.01f && Mathf.Abs(tank.liters - (200f - l)) < 0.01f && l > 80f, $"the generator is filled from the tank ({l:0} L moved, generator {plant.fuel:0}/{plant.fuelCapacity:0} L, {tank.liters:0} L left in the tank)");
                Check(Mathf.Abs(eco.Money - m0) < 0.01f, $"filling it costs nothing: the diesel's already paid for (money {m0:N0} → {eco.Money:N0})");
                plant.fuel = 10f; tank.liters = 30f;
                l = plant.RefillFrom(tank);
                Check(Mathf.Abs(l - 30f) < 0.01f && tank.liters < 0.01f && Mathf.Abs(plant.fuel - 40f) < 0.01f, $"a nearly empty tank gives what it has ({l:0} L, generator {plant.fuel:0} L)");
            }
            Destroy(pk.gameObject);
        }

        /// <summary>
        /// A block only snaps in where there's something under it: beside a block up on the second course, past the
        /// end of the course below, there's only air, so it doesn't go there (it used to, and then fell). Beside the
        /// bottom one, on the ground, it still does.
        /// </summary>
        IEnumerator BlockSupportTests()
        {
            var site = DigSite.Instance;
            Vector3 at = new Vector3(80f, 0f, -140f);
            if (!site.Contains(at)) { Check(false, $"block support test ground is on the dirt field ({at})"); yield break; }
            at.y = site.SurfaceY(at);
            var a = FPSBase.City.BlockYard.Spawn(1, at, Quaternion.identity);
            for (int i = 0; i < 80; i++) yield return new WaitForFixedUpdate();
            var b = FPSBase.City.BlockYard.Spawn(1, a.transform.position + Vector3.up * (a.Size.y + 0.01f), a.transform.rotation);
            for (int i = 0; i < 80; i++) yield return new WaitForFixedUpdate();
            float h = a.Size.y;
            log.AppendLine($"INFO  block support: bottom at {a.transform.position.y - at.y:+0.00;-0.00} m, top block {b.transform.position.y - a.transform.position.y:0.00} m over it (block {a.Size})");
            // held past the top block's end, at its height: nothing below but air (the bottom block ends under the top one's end)
            var c = FPSBase.City.BlockYard.Spawn(1, b.transform.position + b.transform.forward * (b.Size.z + 0.08f) + Vector3.up * 0.05f, b.transform.rotation);
            c.Body.isKinematic = true;
            Physics.SyncTransforms();
            yield return null;
            bool found = c.FindSnap(out Vector3 p, out Quaternion q, out var to);
            bool hanging = found && to == b && Mathf.Abs(p.y - b.transform.position.y) < 0.15f;
            log.AppendLine($"INFO  block support: held beside the top block over air: {(found ? $"would snap {(to == b ? "beside the top one" : to == a ? "beside the bottom one" : "elsewhere")} at {p.y - at.y:+0.00;-0.00} m" : "doesn't snap")}");
            Check(!hanging, "a block doesn't snap in beside one up on the second course with nothing under it");
            Check(!found || c.Beneath(p, q) || to == b && p.y > b.transform.position.y + h * 0.5f, "wherever it does snap, there's something under it");
            Destroy(c.gameObject);
            // beside the bottom one, on the ground: it still goes in
            var d = FPSBase.City.BlockYard.Spawn(1, a.transform.position - a.transform.forward * (a.Size.z + 0.1f) + Vector3.up * 0.3f, a.transform.rotation);
            d.Body.isKinematic = true;
            Physics.SyncTransforms();
            yield return null;
            bool ok = d.FindSnap(out Vector3 p2, out _, out var to2);
            Check(ok && to2 == a && Mathf.Abs(p2.y - a.transform.position.y) < 0.2f, $"beside the bottom block, on the ground, it still snaps in ({(ok ? (to2 == a ? "beside it" : "elsewhere") : "no snap")})");
            Destroy(d.gameObject); Destroy(b.gameObject); Destroy(a.gameObject);
        }

        /// <summary>
        /// Clods poured out of a bucket: dropped from high up they go into the ground almost at once, and poured onto
        /// the side of a heap they don't roll far down it (each compared with the old way).
        /// </summary>
        IEnumerator ClodLandingTests()
        {
            var site = DigSite.Instance;
            float[] flatAir = new float[2], flatRoll = new float[2], slopeRoll = new float[2], lowRoll = new float[2];
            for (int run = 0; run < 2; run++)
            {
                DirtGrains.Thud = run == 1;
                string what = run == 1 ? "new" : "old";
                Vector3 flat = new Vector3(60f + run * 40f, 0f, -170f), heap = flat + Vector3.forward * 12f;
                if (!site.Contains(flat) || !site.Contains(heap + Vector3.forward * 4f)) { Check(false, $"clod test ground is on the dirt field ({flat})"); yield break; }
                // 1. a bucketful let go 3 m over flat ground
                DirtGrains.ClearAll(); DirtGrains.ResetStats();
                flat.y = site.SurfaceY(flat);
                DirtGrains.Pour(flat + Vector3.up * 3f, new MaterialLoad(0.4f, 0f), null);
                for (float t = 0f; t < 1.1f; t += Time.deltaTime) yield return null;
                flatAir[run] = DirtGrains.InFlight / 0.4f;
                for (float t = 0f; t < 8f && DirtGrains.InFlight > 1e-4f; t += Time.deltaTime) yield return null;
                flatRoll[run] = DirtGrains.MaxRoll;
                // 2. tipped onto the side of a heap from 2.5 m, the bucket swinging out a little
                site.Deposit(heap, new MaterialLoad(3f, 0f), 1.6f);
                site.SettleNow(); site.Flush(0);
                Vector3 side = heap + Vector3.right * 1.3f; side.y = site.SurfaceY(side);
                Vector3 nrm = site.SurfaceNormal(side);
                float slope = Vector3.Angle(nrm, Vector3.up);
                DirtGrains.ClearAll(); DirtGrains.ResetStats();
                DirtGrains.Pour(side + Vector3.up * 2.5f, new MaterialLoad(0.4f, 0f), null, Vector3.right * 0.6f);
                for (float t = 0f; t < 8f && DirtGrains.InFlight > 1e-4f; t += Time.deltaTime) yield return null;
                slopeRoll[run] = DirtGrains.MaxRoll;
                // 3. let go just over the heap's side (a low, gentle pour)
                Vector3 side2 = heap - Vector3.right * 1.3f; side2.y = site.SurfaceY(side2);
                DirtGrains.ClearAll(); DirtGrains.ResetStats();
                DirtGrains.Pour(side2 + Vector3.up * 0.35f, new MaterialLoad(0.2f, 0f), null);
                for (float t = 0f; t < 8f && DirtGrains.InFlight > 1e-4f; t += Time.deltaTime) yield return null;
                lowRoll[run] = DirtGrains.MaxRoll;
                log.AppendLine($"INFO  clods {what}: 3 m drop on flat: {flatAir[run] * 100f:0}% still loose after 1.1 s, furthest {flatRoll[run]:0.00} m out; onto a {slope:0}° heap side from 2.5 m: furthest {slopeRoll[run]:0.00} m; low pour on its other side: furthest {lowRoll[run]:0.00} m");
            }
            DirtGrains.Thud = true;
            Check(flatAir[1] < 0.15f, $"dirt dropped 3 m goes into the ground almost at once ({flatAir[1] * 100f:0}% still loose after 1.1 s, against {flatAir[0] * 100f:0}% the old way)");
            Check(slopeRoll[1] < 1.0f && slopeRoll[1] <= slopeRoll[0], $"dumped onto the side of a heap it doesn't roll off down it ({slopeRoll[1]:0.00} m furthest, against {slopeRoll[0]:0.00} m the old way)");
            Check(lowRoll[1] < 1.0f && lowRoll[1] <= lowRoll[0] + 0.1f, $"a low pour onto a heap's side stays put too ({lowRoll[1]:0.00} m, against {lowRoll[0]:0.00} m)");
        }

        /// <summary>Sat in every machine for sale: the palms are on the grips (or the wheel) and the balls of the feet on the pedals.</summary>
        IEnumerator CabReachTests()
        {
            var dealer = FindFirstObjectByType<VehicleDealer>();
            var pi = FindFirstObjectByType<PlayerInteractor>();
            var body = pi != null ? pi.GetComponent<FPSBase.Player.PlayerBody>() : null;
            if (body == null || body.rig == null) { Check(false, "a player body to sit in the cabs"); yield break; }
            int k = 0; float worstHand = 0f, worstFoot = 0f; string wh = "", wf = "";
            var seen = new System.Collections.Generic.HashSet<GameObject>();
            foreach (var l in dealer.listings)
            {
                if (l.prefab == null || !seen.Add(l.prefab) || l.prefab.GetComponentInChildren<CabControls>(true) == null || l.prefab.GetComponent<VehicleBase>() == null) continue;
                var go = Instantiate(l.prefab, new Vector3(-200f + k * 25f, 500f, 400f), Quaternion.identity);
                foreach (var rb in go.GetComponentsInChildren<Rigidbody>()) rb.isKinematic = true;
                var v = go.GetComponent<VehicleBase>();
                yield return null;
                v.Interact(pi);
                for (int i = 0; i < 20; i++) yield return null;
                var cc = v.Controls3D;
                var rig = body.rig;
                string line = $"INFO  cab reach {l.name}:";
                float hand = 0f, foot = 0f;
                if (cc != null)
                {
                    if (cc.leftGrip != null) { float d = Vector3.Distance(rig.Palm(false), cc.leftGrip.position); hand = Mathf.Max(hand, d); line += $" left hand {d * 100f:0} cm"; }
                    if (cc.rightGrip != null) { float d = Vector3.Distance(rig.Palm(true), cc.rightGrip.position); hand = Mathf.Max(hand, d); line += $", right hand {d * 100f:0} cm"; }
                    if (!cc.standing && cc.leftFoot != null) { float d = Vector3.Distance(rig.BallOfFoot(false), cc.leftFoot.position); foot = Mathf.Max(foot, d); line += $", left foot {d * 100f:0} cm"; }
                    if (!cc.standing && cc.rightFoot != null) { float d = Vector3.Distance(rig.BallOfFoot(true), cc.rightFoot.position); foot = Mathf.Max(foot, d); line += $", right foot {d * 100f:0} cm"; }
                }
                log.AppendLine(line);
                if (hand > worstHand) { worstHand = hand; wh = l.name; }
                if (foot > worstFoot) { worstFoot = foot; wf = l.name; }
                if (k < 4 || hand > 0.05f || foot > 0.06f)
                {
                    Transform eye = null;
                    foreach (var t in go.GetComponentsInChildren<Transform>(true)) if (t.name == "CabView") eye = t;
                    Vector3 c = eye != null ? eye.position : go.transform.position + Vector3.up * 2f;
                    yield return ShotAt(c + go.transform.right * -1.4f + go.transform.forward * 1.1f - Vector3.up * 0.1f, c - Vector3.up * 0.6f + go.transform.forward * 0.3f,
                        $"Screenshots/reach_{l.prefab.name.Replace(" ", "_")}.png");
                }
                v.Exit();
                for (int i = 0; i < 3; i++) yield return null;
                Destroy(go);
                k++;
            }
            Check(k > 5 && worstHand < 0.05f, $"sat in {k} machines: the palms are on the grips (worst {worstHand * 100f:0} cm, {wh})");
            Check(worstFoot < 0.06f, $"and the balls of the feet on the pedals (worst {worstFoot * 100f:0} cm, {wf})");
        }

        /// <summary>Every truck on its wheels: at speed on full lock, how tight it turns and how far its front end slides.</summary>
        IEnumerator SteeringTests()
        {
            var dealer = FindFirstObjectByType<VehicleDealer>();
            Vector3 padAt = new Vector3(-300f, 420f, -300f);
            var pad = TestPad(padAt, "Steer pad");
            var seen = new System.Collections.Generic.HashSet<GameObject>();
            var list = new System.Collections.Generic.List<VehicleDealer.Listing>();
            foreach (var l in dealer.listings) if (l.prefab != null && l.prefab.GetComponent<DumpPickup>() != null && seen.Add(l.prefab)) list.Add(l);
            int better = 0, worse = 0, total = 0;
            foreach (var l in list)
            for (int run = 0; run < 4; run++)
            {
                bool firm = run % 2 == 1, quick = run >= 2;
                DumpPickup.FirmSteering = firm;
                var go = Instantiate(l.prefab, padAt + new Vector3(run * 45f - 70f, 1.5f, -150f), Quaternion.identity);
                var pk = go.GetComponent<DumpPickup>(); var rb = go.GetComponent<Rigidbody>();
                for (int i = 0; i < 60; i++) yield return new WaitForFixedUpdate();
                float want = Mathf.Min(quick ? 65f : 40f, pk.topSpeedKmh * (quick ? 0.9f : 0.8f)) / 3.6f;
                pk.TestDrive(1f);
                for (int i = 0; i < 50 * 25 && Vector3.Dot(rb.linearVelocity, go.transform.forward) < want; i++) yield return new WaitForFixedUpdate();
                float v0 = rb.linearVelocity.magnitude;
                // (holding the speed while it turns, so each run is at the speed it says)
                pk.TestSteer(1f);
                float yaw = 0f, slip = 0f, rear = 0f, tip = 1f; int n = 0;
                float lastYaw = go.transform.eulerAngles.y;
                for (int i = 0; i < 50 * 3; i++)
                {
                    pk.TestDrive(Vector3.Dot(rb.linearVelocity, go.transform.forward) < want ? 0.7f : 0f);
                    yield return new WaitForFixedUpdate();
                    tip = Mathf.Min(tip, go.transform.up.y);
                    if (i < 75) { lastYaw = go.transform.eulerAngles.y; continue; }
                    yaw += Mathf.Abs(rb.angularVelocity.y); n++;
                    // the sideways slide at the front and the back axle (deg between where it points and where it goes)
                    Vector3 fp = pk.wheels[0].transform.position, rp = pk.wheels[pk.wheels.Length - 1].transform.position;
                    Vector3 fv = rb.GetPointVelocity(fp), rv = rb.GetPointVelocity(rp);
                    Vector3 ff = Quaternion.AngleAxis(pk.wheels[0].steerAngle, go.transform.up) * (pk.articulation != null ? pk.articulation.front.forward : go.transform.forward);
                    if (fv.magnitude > 1f) slip = Mathf.Max(slip, Vector3.Angle(Vector3.ProjectOnPlane(fv, go.transform.up), ff));
                    if (rv.magnitude > 1f) rear = Mathf.Max(rear, Vector3.Angle(Vector3.ProjectOnPlane(rv, go.transform.up), go.transform.forward));
                }
                yaw = n > 0 ? yaw / n * Mathf.Rad2Deg : 0f;
                float v1 = rb.linearVelocity.magnitude, radius = yaw > 0.1f ? v1 / (yaw * Mathf.Deg2Rad) : 999f;
                log.AppendLine($"INFO  steering {l.name} {(firm ? "FIRM" : "old ")}: from {v0 * 3.6f:0} km/h on full lock: turning {yaw:0.0}°/s, radius {radius:0.0} m at {v1 * 3.6f:0} km/h, front sliding up to {slip:0}°, rear {rear:0}°, upright {tip:0.00}");
                Check(tip > 0.75f, $"{l.name}: stays on its wheels on full lock at {v0 * 3.6f:0} km/h{(firm ? "" : " (old steering)")}");
                string key = l.name + (quick ? " fast" : " slow");
                if (!firm) SteerResults[key] = (yaw, slip, rear);
                else if (SteerResults.TryGetValue(key, out var old))
                {
                    total++;
                    // turns in as well or better, and doesn't spin round (the back end stays behind it); the front
                    // may still slide some at speed, that's how a truck goes
                    bool ok = yaw >= old.yaw * 0.97f && rear <= Mathf.Max(old.radius + 3f, 10f) && slip <= old.slip + 8f;
                    if (ok) better++; else worse++;
                    log.AppendLine($"INFO  steering {key}: turning {old.yaw:0.0} → {yaw:0.0}°/s, front slide {old.slip:0} → {slip:0}°, rear {old.radius:0} → {rear:0}°{(ok ? "" : "  (not better)")}");
                }
                pk.TestDrive(0f); pk.TestSteer(0f);
                Destroy(go);
                yield return null;
            }
            DumpPickup.FirmSteering = true;
            Check(total > 0 && worse == 0, $"the firmer front end turns every truck in better without spinning it round ({better} of {total} runs better, {worse} not)");
            Destroy(pad);
        }
        static readonly System.Collections.Generic.Dictionary<string, (float yaw, float slip, float radius)> SteerResults = new();

        /// <summary>Text chat: T opens it except in a machine that uses T, and typing turns the game's controls off.</summary>
        IEnumerator ChatTests()
        {
            var t = Controls.Get(GameAction.Chat);
            Check(t == UnityEngine.InputSystem.Key.T, $"the chat key is T ({t})");
            Check(Controls.KeyUsedIn(t, new[] { "Bulldozer", "Driving" }), "in the dozer T tilts the blade, so T doesn't open chat there (Enter does)");
            Check(!Controls.KeyUsedIn(t, new[] { "On foot", "Metal detector (on foot)", "Setting out a house" }) && !Controls.KeyUsedIn(t, new[] { "Dump truck", "Driving" }),
                "on foot and in a truck, T is free for chat");
            Controls.Typing = true;
            bool quiet = !Controls.Held(GameAction.MoveForward) && !Controls.Pressed(GameAction.Interact);
            Controls.Typing = false;
            Check(quiet, "while typing, the game's controls are off");
            int n0 = FPSBase.Net.NetSession.ChatLog.Count;
            FPSBase.Net.NetSession.Say("hello");
            Check(FPSBase.Net.NetSession.ChatLog.Count == n0, "not in a multiplayer game, nothing is sent or shown");
            yield return null;
        }

        /// <summary>The dozer's "dirt in front of the blade": driving over deep loose dirt with the blade up it reads about nothing; blade down pushing, it fills.</summary>
        IEnumerator DozerReadTests()
        {
            var site = DigSite.Instance;
            var dealer = FindFirstObjectByType<VehicleDealer>();
            GameObject dzPrefab = null;
            foreach (var l in dealer.listings) if (dzPrefab == null && l.prefab != null && l.prefab.GetComponent<Bulldozer>() != null) dzPrefab = l.prefab;
            Check(site != null && dzPrefab != null, "a dig site and a dozer for sale");
            if (site == null || dzPrefab == null) yield break;
            Vector3 at = new Vector3(40f, 0f, -150f); at.y = site.SurfaceY(at);
            // a field of deep loose fill
            for (int i = -2; i <= 2; i++)
                for (int j = -1; j <= 8; j++)
                {
                    Vector3 q = at + new Vector3(i * 1.5f, 0f, j * 1.5f); q.y = site.SurfaceY(q);
                    site.Deposit(q, MaterialLoad.Mix(2.5f, 0f, 0f, 0f, 0f), 1.4f);
                }
            site.SettleNow();
            for (int i = 0; i < 30; i++) yield return new WaitForFixedUpdate();
            Vector3 from = at + Vector3.back * 4f; from.y = site.SurfaceY(from);
            var d = Instantiate(dzPrefab, from + Vector3.up * 0.4f, Quaternion.identity).GetComponent<Bulldozer>();
            var drb = d.GetComponent<Rigidbody>();
            d.SetBlade(d.bladeRange.y);
            for (int i = 0; i < 80; i++) yield return new WaitForFixedUpdate();
            d.fuel = d.fuelCapacity;
            float most = 0f;
            d.TestDrive(0.6f);
            for (int i = 0; i < 50 * 5; i++) { d.SetBlade(d.bladeRange.y); yield return new WaitForFixedUpdate(); if (i > 50) most = Mathf.Max(most, d.HeapVolume); }
            d.TestDrive(0f);
            log.AppendLine($"INFO  dozer over deep loose fill, blade up: most it read {most:0.00} m³ in front of the blade");
            Check(most < 0.4f, $"blade up over loose fill, the dozer doesn't read dirt in front of the blade ({most:0.00} m³)");
            // blade down: it does
            float got = 0f;
            d.TestDrive(0.6f);
            for (int i = 0; i < 50 * 5; i++) { d.SetBlade(-0.15f); yield return new WaitForFixedUpdate(); got = Mathf.Max(got, d.HeapVolume); }
            d.TestDrive(0f);
            Check(got > 0.5f, $"blade down in it, the dirt it's pushing shows ({got:0.00} m³)");
            Destroy(d.gameObject);
            yield return null;
        }

        /// <summary>Saved and loaded: set-down blocks come back exactly where they were, and a machine's arm where it was left.</summary>
        IEnumerator BlockSaveTests()
        {
            var site = DigSite.Instance;
            Check(site != null, "a dig site");
            if (site == null) yield break;
            var want = new System.Collections.Generic.List<(Vector3 p, Quaternion q)>();
            int k = 0;
            foreach (var spot in new[] { new Vector3(70f, 0f, -120f), new Vector3(76f, 0f, -120f), new Vector3(70f, 0f, -120f) })
            {
                k++;
                Vector3 at = spot; at.y = site.SurfaceY(at) + (k == 3 ? 3.5f : 1.5f);
                var b = BlockYard.Spawn(1, at, Quaternion.Euler(0f, 20f * k, 0f));
                b.Claim();
                var bb = b.Body; bb.isKinematic = true;
                yield return new WaitForFixedUpdate();
                bb.isKinematic = false;
                b.SetLevel();
                for (int i = 0; i < 50; i++) yield return new WaitForFixedUpdate();
                Check(b.Pinned, $"block {k} set down level and pinned");
                want.Add((b.transform.position, b.transform.rotation));
            }
            var ex = FindFirstObjectByType<MiniExcavator>();
            Check(ex != null, "an excavator to leave with its arm up");
            if (ex == null) yield break;
            ex.SetPose(55f, -50f, -20f, 40f);
            var pose = ex.SavePose();
            yield return null;
            string err = SaveGame.Save("smoke test blocks", SaveGame.Mode.SinglePlayer);
            var listed = SaveGame.List(SaveGame.Mode.SinglePlayer).Find(x => x.name == "smoke test blocks");
            Check(err == null && listed != null, $"saved ({err ?? "ok"})");
            if (listed == null) yield break;
            ex.SetPose(0f, -95f, -60f, 0f);
            string loadErr = "never finished";
            yield return SaveGame.Load(listed.path, e => loadErr = e);
            Check(loadErr == null, $"loaded ({loadErr ?? "ok"})");
            for (int i = 0; i < 50 * 3; i++) yield return new WaitForFixedUpdate();
            for (int j = 0; j < want.Count; j++)
            {
                ConcreteBlock best = null; float bd = 99f;
                foreach (var o in ConcreteBlock.All) if (o != null) { float d = Vector3.Distance(o.transform.position, want[j].p); if (d < bd) { bd = d; best = o; } }
                float turned = best != null ? Quaternion.Angle(best.transform.rotation, want[j].q) : 99f;
                Check(best != null && bd < 0.01f && turned < 0.3f && best.Pinned,
                    $"block {j + 1} comes back where it was set down ({bd * 100f:0.0} cm off, {turned:0.00}° turned, pinned {best != null && best.Pinned})");
            }
            ex = FindFirstObjectByType<MiniExcavator>();
            var back = ex != null ? ex.SavePose() : null;
            bool same = back != null && back.Length == pose.Length;
            for (int i = 0; same && i < 4; i++) same = Mathf.Abs(Mathf.DeltaAngle(back[i], pose[i])) < 1f;
            Check(same, $"the excavator's arm is still up where it was left (boom {(back != null ? back[0] : 0f):0}°, saved {pose[0]:0}°)");
            File.Delete(listed.path);
        }

        /// <summary>The cab view tilts with the machine: turned round on a slope, you still look out of the windscreen.</summary>
        IEnumerator CabTiltTests()
        {
            var dealer = FindFirstObjectByType<VehicleDealer>();
            var pf = Prefab0(dealer, "Compact Excavator");
            Check(pf != null, "the dealer sells the 5 t excavator");
            if (pf == null) yield break;
            var ex = Instantiate(pf, new Vector3(0f, 60f, 0f), Quaternion.identity).GetComponent<VehicleBase>();
            ex.GetComponent<Rigidbody>().isKinematic = true;
            var cam = ex.GetComponentInChildren<VehicleCamera>(true);
            Check(cam != null, "it has a cab camera");
            if (cam == null) yield break;
            cam.gameObject.SetActive(true);
            foreach (var pose in new[] { Quaternion.Euler(-15f, 0f, 0f), Quaternion.Euler(-15f, 180f, 0f) * Quaternion.Euler(0f, 0f, 0f), Quaternion.Euler(12f, 90f, 8f) })
            {
                ex.transform.rotation = pose;
                for (int i = 0; i < 3; i++) { cam.TestCabView(true, 0f, 0f); yield return null; }
                Vector3 want = ex.transform.rotation * Quaternion.Euler(10f, 0f, 0f) * Vector3.forward;
                float off = Vector3.Angle(cam.transform.forward, want), roll = Vector3.Angle(cam.transform.up, ex.transform.rotation * Quaternion.Euler(10f, 0f, 0f) * Vector3.up);
                Check(off < 1f && roll < 1f, $"in the cab with the machine at {pose.eulerAngles}, the view is square to the cab ({off:0.0}° off, {roll:0.0}° of roll)");
            }
            cam.TestCabView(false);
            Destroy(ex.gameObject);
            yield return null;
        }

        /// <summary>Land level on bumpy dirt: the block gets a flat bed and stays put, square and upright.</summary>
        IEnumerator BlockBedTests()
        {
            var site = DigSite.Instance;
            Check(site != null, "a dig site");
            if (site == null) yield break;
            int k = 0;
            foreach (var spot in new[] { new Vector3(70f, 0f, -110f), new Vector3(78f, 0f, -110f), new Vector3(86f, 0f, -110f) })
            {
                k++;
                Vector3 at = spot; at.y = site.SurfaceY(at);
                // lumps and a dip under where it'll land
                for (int i = 0; i < 6; i++)
                {
                    Vector3 q = at + new Vector3(Random.Range(-0.7f, 0.7f), 0f, Random.Range(-0.9f, 0.9f)); q.y = site.SurfaceY(q) + 0.3f;
                    MaterialTransfer.PourInstant(q, MaterialLoad.Mix(0.05f + 0.04f * k, 0f, 0f, 0f, 0f), null);
                }
                DigSite.DigAnywhere(at + new Vector3(0.4f, -0.15f * k, -0.5f), 0.35f, 0.3f);
                site.SettleNow();
                float lo = 99f, hi = -99f;
                for (float x = -0.4f; x <= 0.4f; x += 0.2f) for (float z = -0.7f; z <= 0.7f; z += 0.2f) { float y = site.SurfaceY(at + new Vector3(x, 0f, z)); lo = Mathf.Min(lo, y); hi = Mathf.Max(hi, y); }
                var b = BlockYard.Spawn(1 + (k == 3 ? 4 : 0), at + new Vector3(0f, 1.6f, 0f), Quaternion.Euler(12f, 25f * k, -8f));
                b.Claim();
                var bb = b.Body; bool wk = bb.isKinematic; bb.isKinematic = true;
                yield return new WaitForFixedUpdate();
                bb.isKinematic = wk;
                bool set = b.SetLevel();
                Vector3 p0 = b.transform.position;
                for (int i = 0; i < 50 * 4; i++) yield return new WaitForFixedUpdate();
                float tilt = Vector3.Angle(b.transform.up, Vector3.up), moved = Vector3.Distance(p0, b.transform.position);
                Check(set && tilt < 1f && moved < 0.05f && b.Pinned,
                    $"land level on bumpy dirt ({hi - lo:0.00} m of bumps): {b.Info.name} gets a flat bed and stays put, square ({(set ? "set" : "not set")}, {tilt:0.0}° off level, moved {moved:0.00} m, pinned {b.Pinned})");
                if (k == 1) yield return ShotAt(b.transform.position + new Vector3(3f, 2.5f, -3f), b.transform.position, "Screenshots/block_bed.png");
                // and one let go hanging off its end, over more bumps: it snaps in end to end, level with it, and stays
                if (k < 3)
                {
                    Vector3 endAt = b.transform.TransformPoint(new Vector3(0.2f, 0f, b.Size.z + 0.4f));
                    for (int i = 0; i < 4; i++)
                    {
                        Vector3 q = endAt + new Vector3(Random.Range(-0.4f, 0.4f), 0f, Random.Range(-0.5f, 0.5f)); q.y = site.SurfaceY(q) + 0.3f;
                        MaterialTransfer.PourInstant(q, MaterialLoad.Mix(0.06f, 0f, 0f, 0f, 0f), null);
                    }
                    DigSite.DigAnywhere(endAt + new Vector3(-0.3f, -0.12f, 0.3f), 0.3f, 0.2f);
                    site.SettleNow();
                    var n = BlockYard.Spawn(1, endAt + Vector3.up * 1.3f, Quaternion.Euler(-10f, b.Heading + 7f, 6f));
                    n.Claim();
                    var nb = n.Body; bool nk = nb.isKinematic; nb.isKinematic = true;
                    yield return new WaitForFixedUpdate();
                    nb.isKinematic = nk;
                    bool sn = n.SnapToWall();
                    Vector3 n0 = n.transform.position;
                    for (int i = 0; i < 50 * 3; i++) yield return new WaitForFixedUpdate();
                    Vector3 ln = b.transform.InverseTransformPoint(n.transform.position);
                    float nt = Vector3.Angle(n.transform.up, Vector3.up), nm = Vector3.Distance(n0, n.transform.position);
                    Check(sn && n.LastSnapTo == b && nt < 1f && nm < 0.05f && Mathf.Abs(ln.y) < 0.03f && n.Pinned,
                        $"snapped in end to end over bumpy dirt, it sits level with the block it's against and stays ({(sn ? "snapped" : "not snapped")}, {nt:0.0}° off level, {ln.y:+0.00;-0.00} m off its height, moved {nm:0.00} m, pinned {n.Pinned})");
                    Destroy(n.gameObject);
                }
                Destroy(b.gameObject);
                yield return null;
            }
        }

        /// <summary>A mixer truck parked down in a dug pit, a little spilled dirt round its wheels: not buried, it can be repositioned.</summary>
        IEnumerator MixerPitTests()
        {
            var site = DigSite.Instance;
            var dealer = FindFirstObjectByType<VehicleDealer>();
            int li = dealer != null ? System.Array.FindIndex(dealer.listings, l => l.name == "Concrete Mixer Truck") : -1;
            Check(site != null && li >= 0, "a dig site and the mixer truck at the dealer");
            if (site == null || li < 0) yield break;
            Vector3 at = new Vector3(70f, 0f, -150f); at.y = site.SurfaceY(at);
            Check(site.Contains(at), $"the test spot is in the dig site ({at})");
            var go = Instantiate(dealer.listings[li].prefab, at + Vector3.up * 0.6f, Quaternion.identity);
            var v = go.GetComponent<VehicleBase>();
            for (int i = 0; i < 50 * 3; i++) yield return new WaitForFixedUpdate();
            var opts = new System.Collections.Generic.List<InteractOption>();
            bool CanReposition() { opts.Clear(); v.GetOptions(opts); var o = opts.Find(x => x.label.StartsWith("Reposition")); return o != null && o.enabled; }
            log.AppendLine($"INFO  mixer on flat dirt: buried {v.Buried} {v.BuryDepth:0.00} m, {v.BuryDebug}");
            Check(!v.Buried && CanReposition(), $"on flat dirt the mixer isn't buried and can be repositioned ({v.BuryDepth:0.00} m)");

            // dig a pit round it, a metre and a half deep and a little bigger than the truck, and let it settle in
            var lb = v.LocalBounds;
            Vector3 c = v.transform.TransformPoint(lb.center);
            for (int pass = 0; pass < 6; pass++)
            {
                for (float x = -lb.extents.x - 1.2f; x <= lb.extents.x + 1.2f; x += 0.5f)
                    for (float z = -lb.extents.z - 1.2f; z <= lb.extents.z + 1.2f; z += 0.5f)
                    {
                        Vector3 q = new Vector3(c.x + x, at.y - 1.5f, c.z + z);
                        if (site.SurfaceY(q) > q.y + 0.05f) DigSite.DigAnywhere(q + Vector3.up * 0.25f, 0.5f, 5f);
                    }
                site.SettleNow();
                for (int i = 0; i < 25; i++) yield return new WaitForFixedUpdate();
            }
            // spilled dirt round the back wheels
            foreach (float sx in new[] { -1f, 1f })
                for (float z = -lb.extents.z; z < -lb.extents.z + 2.5f; z += 0.6f)
                {
                    Vector3 q = v.transform.TransformPoint(new Vector3(sx * (lb.extents.x + 0.4f), 0f, lb.center.z + z));
                    q.y = site.SurfaceY(q) + 0.3f;
                    MaterialTransfer.PourInstant(q, MaterialLoad.Mix(0.12f, 0f, 0f, 0f, 0f), null);
                }
            site.SettleNow();
            for (int i = 0; i < 50 * 4; i++) yield return new WaitForFixedUpdate();
            log.AppendLine($"INFO  mixer in the pit: {v.transform.position.y - at.y:+0.00;-0.00} m down, buried {v.Buried} {v.BuryDepth:0.00} m, {v.BuryDebug}");
            Check(!v.Buried && CanReposition(), $"parked down in a dug pit with dirt spilled round its wheels, the mixer isn't buried and can be repositioned ({v.BuryDepth:0.00} m, {v.transform.position.y - at.y:+0.00;-0.00} m down)");

            // backed into a dug bay: dirt banked high behind it and along both sides, only the front open
            for (int layer = 0; layer < 14; layer++)
            {
                for (float x = -lb.extents.x - 0.6f; x <= lb.extents.x + 0.6f; x += 0.6f)
                {
                    Vector3 q = v.transform.TransformPoint(new Vector3(x, 0f, lb.min.z - 0.7f)); q.y = site.SurfaceY(q) + 0.3f;
                    MaterialTransfer.PourInstant(q, MaterialLoad.Mix(0.3f, 0f, 0f, 0f, 0f), null);
                }
                foreach (float sx in new[] { lb.min.x - 0.7f, lb.max.x + 0.7f })
                    for (float z = lb.min.z; z <= lb.max.z - 1.5f; z += 0.7f)
                    {
                        Vector3 q = v.transform.TransformPoint(new Vector3(sx, 0f, z)); q.y = site.SurfaceY(q) + 0.3f;
                        MaterialTransfer.PourInstant(q, MaterialLoad.Mix(0.3f, 0f, 0f, 0f, 0f), null);
                    }
                site.SettleNow();
                for (int i = 0; i < 20; i++) yield return new WaitForFixedUpdate();
            }
            for (int i = 0; i < 50 * 3; i++) yield return new WaitForFixedUpdate();
            Vector3 behind = v.transform.TransformPoint(new Vector3(0f, 0f, lb.min.z - 0.5f));
            log.AppendLine($"INFO  mixer against the bank: bank {site.SurfaceY(behind) - v.transform.position.y:0.00} m above it, buried {v.Buried} {v.BuryDepth:0.00} m");
            var tow = opts.Find(x => x.label.StartsWith("Call a tow"));
            Check(!v.Buried && CanReposition() && tow != null && tow.enabled, $"backed into a dug bay (banks behind and both sides, the front open), the mixer isn't buried and can be repositioned ({v.BuryDepth:0.00} m of dirt round it on average)");
            yield return ShotAt(v.transform.position + new Vector3(9f, 6f, -9f), v.transform.position, "Screenshots/mixer_pit.png");

            // now really bury it, on fresh flat ground: dirt in rings all round, over the wheels
            Vector3 fresh = at + new Vector3(0f, 0f, 22f); fresh.y = site.SurfaceY(fresh);
            var vrb = v.GetComponent<Rigidbody>();
            vrb.isKinematic = false;
            v.transform.SetPositionAndRotation(fresh + Vector3.up * 0.6f, Quaternion.identity);
            vrb.linearVelocity = Vector3.zero; vrb.angularVelocity = Vector3.zero;
            Physics.SyncTransforms();
            for (int i = 0; i < 50 * 3; i++) yield return new WaitForFixedUpdate();
            Vector3 mc = v.transform.TransformPoint(lb.center);
            for (int layer = 0; layer < 24 && !v.Buried; layer++)
            {
                // (evenly all the way round the long rectangle of it)
                float ex = lb.extents.x + 0.6f, ez = lb.extents.z + 0.6f, per = 4f * (ex + ez);
                for (float u = 0f; u < per; u += 0.7f)
                {
                    float w = u; Vector3 o;
                    if (w < 2f * ex) o = new Vector3(-ex + w, 0f, ez);
                    else if ((w -= 2f * ex) < 2f * ez) o = new Vector3(ex, 0f, ez - w);
                    else if ((w -= 2f * ez) < 2f * ex) o = new Vector3(ex - w, 0f, -ez);
                    else { w -= 2f * ex; o = new Vector3(-ex, 0f, -ez + w); }
                    Vector3 q = mc + v.transform.right * o.x + v.transform.forward * o.z;
                    q.y = site.SurfaceY(q) + 0.3f;
                    MaterialTransfer.PourInstant(q, MaterialLoad.Mix(0.3f, 0f, 0f, 0f, 0f), null);
                }
                site.SettleNow();
                for (int i = 0; i < 40; i++) yield return new WaitForFixedUpdate();
            }
            string Sides() { var sb = new StringBuilder(); foreach (var o in new[] { new Vector3(0f, 0f, lb.max.z + 0.3f), new Vector3(lb.max.x + 0.3f, 0f, lb.center.z), new Vector3(0f, 0f, lb.min.z - 0.3f), new Vector3(lb.min.x - 0.3f, 0f, lb.center.z) }) sb.Append($" {site.SurfaceY(v.transform.TransformPoint(o)) - v.transform.position.y:+0.00;-0.00}"); return sb.ToString(); }
            log.AppendLine($"INFO  mixer backfilled: buried {v.Buried} {v.BuryDepth:0.00} m, dirt front/right/back/left:{Sides()}");
            Check(v.Buried, $"backfilled all round, the mixer counts as buried ({v.BuryDepth:0.00} m of dirt round it)");
            // dig just the front clear, down to its wheels: it can drive out that way, so it's not buried any more
            float wheelY = v.transform.position.y;
            for (int pass = 0; pass < 6; pass++)
            {
                for (float x = -lb.extents.x - 1.5f; x <= lb.extents.x + 1.5f; x += 0.5f)
                    for (float z = 0.1f; z < 4f; z += 0.5f)
                    {
                        Vector3 q = v.transform.TransformPoint(new Vector3(x, 0f, lb.max.z + z)); q.y = wheelY - 0.3f;
                        DigSite.DigAnywhere(q, 0.5f, 5f);
                    }
                site.SettleNow();
                for (int i = 0; i < 20; i++) yield return new WaitForFixedUpdate();
            }
            for (int i = 0; i < 50 * 2; i++) yield return new WaitForFixedUpdate();
            log.AppendLine($"INFO  mixer with its front dug clear: buried {v.Buried} {v.BuryDepth:0.00} m, dirt front/right/back/left:{Sides()}");
            Check(!v.Buried && CanReposition(), $"with its front dug clear, the mixer isn't buried any more and can be repositioned ({v.BuryDepth:0.00} m of dirt round the rest)");
            yield return ShotAt(v.transform.position + new Vector3(9f, 6f, 9f), v.transform.position, "Screenshots/mixer_dugout.png");
            Destroy(go);
            yield return null;
        }

        IEnumerator BlockYardTests()
        {
            var yard = BlockYard.Instance;
            var dealer = FindFirstObjectByType<VehicleDealer>();
            if (yard == null) { Check(false, "there's a block yard"); yield break; }
            var eco = Economy.Instance;
            if (eco != null) eco.Earn(500000f);
            Physics.SyncTransforms();

            // --- the lane: a road the whole way, from the end of West Ave past the concrete plant
            var bay = yard.bay;
            Vector3 along = bay.forward; along.y = 0f; along.Normalize(); // (the bay's length runs east)
            Vector3 mid = bay.position;
            var west = GameObject.Find("Block Yard Lane West"); var east = GameObject.Find("Block Yard Lane East");
            Check(west != null && east != null, "the lane carries on as a road both ways out of the yard");
            if (west == null || east == null) yield break;
            float x0 = west.GetComponent<Collider>().bounds.min.x, x1 = (GameObject.Find("Block Yard Lane East End") ?? east).GetComponent<Collider>().bounds.max.x;
            var ground = new System.Text.StringBuilder();
            bool solid = true; float lo = 99f, hi = -99f;
            for (float x = x0 + 1f; x < x1; x += 6f)
                foreach (float dz in new[] { -2f, 1f })
                {
                    Vector3 at = new Vector3(x, 40f, mid.z + dz);
                    if (!Physics.Raycast(at, Vector3.down, out RaycastHit h, 80f, ~0, QueryTriggerInteraction.Ignore)) { solid = false; ground.Append($" {x:0}: nothing;"); continue; }
                    lo = Mathf.Min(lo, h.point.y); hi = Mathf.Max(hi, h.point.y);
                    bool road = h.collider.name.Contains("Lane") || h.collider.name.Contains("Pad") || h.collider.name.Contains("Ave") || h.collider.name.Contains("Ground");
                    if (!road || Mathf.Abs(h.point.y - mid.y) > 0.25f) { solid = false; ground.Append($" {x:0},{dz:0}: {h.collider.name} at {h.point.y - mid.y:+0.00;-0.00};"); }
                    // what's under the road there (is it buried in a hillside, or floating?)
                    float terr = float.NaN;
                    foreach (var t in Terrain.activeTerrains) { var tb = t.terrainData.bounds; Vector3 tl = new Vector3(x, 0f, mid.z + dz) - t.transform.position; if (tl.x >= 0 && tl.z >= 0 && tl.x <= tb.size.x && tl.z <= tb.size.z) terr = t.SampleHeight(new Vector3(x, 0f, mid.z + dz)) + t.transform.position.y; }
                    if (!float.IsNaN(terr) && Mathf.Abs(terr - mid.y) > 0.35f) ground.Append($" {x:0},{dz:0}: terrain {terr - mid.y:+0.00;-0.00};");
                }
            log.AppendLine($"INFO  the lane from x {x0:0} to {x1:0}: surface {lo - mid.y:+0.00;-0.00} to {hi - mid.y:+0.00;-0.00} m;{ground}");
            Check(solid, $"the drive-through lane is road all the way ({x1 - x0:0} m){(solid ? "" : ":" + ground)}");

            // --- a semi with its lowboy drives in at the west end and out at the east
            var spf = Prefab0(dealer, "Semi Truck 25");
            SemiTruck semi = null;
            if (spf == null) Check(false, "the dealer sells the 25 t semi");
            else
            {
                // (on the lane, its lowboy still on the west apron)
                Vector3 st = new Vector3(x0 + 20f, mid.y + 0.4f, mid.z);
                semi = Instantiate(spf, st, Quaternion.LookRotation(along)).GetComponent<SemiTruck>();
                for (int i = 0; i < 50 * 3; i++) yield return new WaitForFixedUpdate();
                var low = semi.Towing;
                bool inBay = false; float startX = semi.transform.position.x;
                semi.TestDrive(0.45f);
                var path = new System.Text.StringBuilder();
                for (float t = 0f; t < 70f; t += Time.fixedDeltaTime)
                {
                    yield return new WaitForFixedUpdate();
                    // keep to the lane's middle line
                    float off = semi.transform.position.z - mid.z;
                    semi.TestSteer(Mathf.Clamp(off * 0.25f + Vector3.Dot(semi.transform.forward, Vector3.forward) * 1.5f, -1f, 1f));
                    if (Mathf.Repeat(t, 2f) < Time.fixedDeltaTime) path.Append($" {semi.transform.position.x - mid.x:0},{semi.transform.position.z - mid.z:+0.0;-0.0}");
                    if (yard.CarrierInBay(out _, out var dk) && low != null && dk == low.deckArea) inBay = true;
                    // stop with the lowboy in the bay, the first time through
                    if (inBay && low != null && low.deckArea.position.x > mid.x - 7f) break; // (it rolls on a few metres)
                }
                semi.TestDrive(0f); semi.TestSteer(0f);
                var srb = semi.GetComponent<Rigidbody>();
                for (int i = 0; i < 50 * 8 && (i < 50 || srb.linearVelocity.magnitude > 0.15f); i++) yield return new WaitForFixedUpdate();
                inBay = yard.CarrierInBay(out _, out var stopDeck) && low != null && stopDeck == low.deckArea;
                log.AppendLine($"INFO  the semi's way in (x, z off the lane):{path}");
                if (low != null) log.AppendLine($"INFO  the lowboy's deck in the bay's frame: {yard.bay.InverseTransformPoint(low.deckArea.position)} (bay {yard.baySize})");
                Check(inBay, $"the semi's lowboy pulls into the loading bay and stops in it ({semi.transform.position.x - startX:0.0} m in, deck {(low != null ? low.deckArea.position.x - mid.x : 0f):+0.0;-0.0} m from the bay's middle)");

                // --- buying again and again onto it: neat rows, nothing flung about
                if (inBay && low != null)
                {
                    int before = ConcreteBlock.All.Count;
                    int got = 0;
                    for (int i = 0; i < 6; i++) got += yard.Buy(1, 4); // (the button spammed: six lots in the same moment)
                    var mine = new System.Collections.Generic.List<ConcreteBlock>();
                    var spot = new System.Collections.Generic.Dictionary<ConcreteBlock, Vector3>();
                    for (int i = before; i < ConcreteBlock.All.Count; i++) { var b = ConcreteBlock.All[i]; mine.Add(b); spot[b] = low.deckArea.InverseTransformPoint(b.transform.position); }
                    for (int i = 0; i < 50 * 4; i++) yield return new WaitForFixedUpdate();
                    float moved = 0f; int off = 0, overlapping = 0;
                    foreach (var b in mine)
                    {
                        if (b == null) continue;
                        Vector3 l = low.deckArea.InverseTransformPoint(b.transform.position);
                        moved = Mathf.Max(moved, Vector3.Distance(l, spot[b]));
                        if (!b.CarrierBelow(out _)) off++;
                        foreach (var o in mine)
                        {
                            if (o == null || o == b) continue;
                            // (really inside each other, not just touching)
                            var bc = b.GetComponent<Collider>(); var oc = o.GetComponent<Collider>();
                            if (Physics.ComputePenetration(bc, bc.transform.position, bc.transform.rotation, oc, oc.transform.position, oc.transform.rotation, out _, out float pen) && pen > 0.05f) overlapping++;
                        }
                    }
                    var where = new System.Text.StringBuilder();
                    foreach (var b in mine) if (b != null) { Vector3 l = low.deckArea.InverseTransformPoint(b.transform.position); where.Append($" ({spot[b].x:0.00},{spot[b].y:0.00},{spot[b].z:0.00})->({l.x:0.00},{l.y:0.00},{l.z:0.00});"); }
                    log.AppendLine($"INFO  the load, spot -> where it ended up on the deck:{where}");
                    Check(got == mine.Count && got >= 8 && moved < 0.25f && off == 0 && overlapping == 0,
                        $"buying lock blocks six times at once onto the lowboy loads them neatly ({got} loaded, the most any moved {moved:0.00} m, {off} off the deck, {overlapping / 2} overlapping)");
                    yield return ShotAt(low.deckArea.position + new Vector3(-6f, 5f, -7f), low.deckArea.position, "Screenshots/blockyard_load.png");
                    foreach (var b in mine) if (b != null) Destroy(b.gameObject);
                    yield return null;
                }
                // and on out the east end
                semi.TestDrive(0.5f);
                for (float t = 0f; t < 70f && semi.transform.position.x < x1 - 6f; t += Time.fixedDeltaTime)
                {
                    yield return new WaitForFixedUpdate();
                    float off = semi.transform.position.z - mid.z;
                    semi.TestSteer(Mathf.Clamp(off * 0.25f + Vector3.Dot(semi.transform.forward, Vector3.forward) * 1.5f, -1f, 1f));
                }
                semi.TestDrive(0f); semi.TestSteer(0f);
                bool through = semi.transform.position.x >= x1 - 6f;
                float trailerEnd = low != null ? low.transform.position.x : 0f;
                Check(through && (low == null || trailerEnd > yard.bay.position.x + 13f), $"the semi drives on out the far side ({semi.transform.position.x - x0:0} m along the lane, trailer {(low != null ? $"past the yard: {trailerEnd > yard.bay.position.x + 13f}" : "none")})");
                yield return ShotAt(semi.transform.position + new Vector3(-10f, 6f, -12f), semi.transform.position, "Screenshots/blockyard_through.png");
                if (low != null) Destroy(low.gameObject);
                Destroy(semi.gameObject);
                yield return null;
            }

            // --- a wall, off the first block
            Vector3 wallAt = yard.bay.position + new Vector3(-5f, 0f, 7.75f); // (on the yard pad north of the lane, clear of the stock)
            wallAt.y = mid.y + 0.05f;
            var a = BlockYard.Spawn(1, wallAt, Quaternion.Euler(0f, 23f, 0f));
            a.Claim();
            for (int i = 0; i < 50 * 2; i++) yield return new WaitForFixedUpdate();
            Vector3 fwd = a.transform.forward, right = a.transform.right;
            // end to end: let go a little off and turned a little
            var b2 = BlockYard.Spawn(1, a.transform.position + fwd * (a.Size.z + 0.35f) + right * 0.2f + Vector3.up * 0.3f, Quaternion.Euler(0f, 23f + 7f, 0f));
            b2.Claim(); yield return new WaitForFixedUpdate();
            bool s1 = b2.SnapToWall();
            Vector3 lb = a.transform.InverseTransformPoint(b2.transform.position);
            Check(s1 && b2.LastSnapTo == a && Mathf.Abs(Mathf.DeltaAngle(a.Heading, b2.Heading)) < 0.5f && Mathf.Abs(lb.x) < 0.01f && Mathf.Abs(lb.z - a.Size.z) < 0.01f,
                $"a block let go by the first one squares up and butts on to its end ({lb.x:0.000}, {lb.y:0.000}, {lb.z:0.000} from it, turned {Mathf.DeltaAngle(a.Heading, b2.Heading):0.0}°)");
            for (int i = 0; i < 50; i++) yield return new WaitForFixedUpdate();
            // on top, over the joint (like brickwork)
            var c3 = BlockYard.Spawn(1, a.transform.TransformPoint(new Vector3(0.1f, a.Size.y + 0.25f, a.Size.z * 0.42f)), Quaternion.Euler(0f, 23f - 5f, 0f));
            c3.Claim(); yield return new WaitForFixedUpdate();
            bool s2 = c3.SnapToWall();
            Vector3 lc = a.transform.InverseTransformPoint(c3.transform.position);
            Check(s2 && Mathf.Abs(lc.y - a.Size.y) < 0.01f && Mathf.Abs(lc.z - a.Size.z * 0.5f) < 0.01f && Mathf.Abs(lc.x) < 0.01f,
                $"one let go over the joint sits on top across it ({lc.x:0.000}, {lc.y:0.000}, {lc.z:0.000})");
            // turned near square: it goes in square (a corner)
            var d4 = BlockYard.Spawn(1, a.transform.TransformPoint(new Vector3(a.Size.x * 0.5f + a.Size.z * 0.5f + 0.3f, 0.2f, -a.Size.z * 0.5f + a.Size.x * 0.5f)), Quaternion.Euler(0f, 23f + 82f, 0f));
            d4.Claim(); yield return new WaitForFixedUpdate();
            bool s3 = d4.SnapToWall();
            float turn = Mathf.DeltaAngle(a.Heading, d4.Heading);
            Check(s3 && Mathf.Abs(Mathf.Abs(turn) - 90f) < 0.5f, $"one let go turned near square goes in square, a corner ({turn:0.0}°)");
            // the way you really let go: still hanging in the air, a bit off and turned a bit
            var extra = new System.Collections.Generic.List<ConcreteBlock>();
            IEnumerator HangAndLet(string what, Vector3 local, float yawOff, System.Func<ConcreteBlock, Vector3, bool> ok)
            {
                var h = BlockYard.Spawn(1, a.transform.TransformPoint(local), Quaternion.Euler(0f, a.Heading + yawOff, 0f));
                h.Claim(); extra.Add(h);
                var hb = h.Body; bool wasK = hb.isKinematic; hb.isKinematic = true; // (held still in the air, as if on the chain)
                yield return new WaitForFixedUpdate();
                hb.isKinematic = wasK;
                bool sn = h.SnapToWall();
                Vector3 l = a.transform.InverseTransformPoint(h.transform.position);
                Check(sn && ok(h, l), $"{what} ({(sn ? $"snapped against {(h.LastSnapTo == a ? "the first block" : "the next")}, at {l.x:0.00}, {l.y:0.00}, {l.z:0.00} from the first, turned {Mathf.DeltaAngle(a.Heading, h.Heading):0.0}°" : "didn't snap")})");
                for (int i = 0; i < 25; i++) yield return new WaitForFixedUpdate();
            }
            bool Square(ConcreteBlock h) => Mathf.Abs(Mathf.Repeat(Mathf.DeltaAngle(a.Heading, h.Heading) + 45f, 90f) - 45f) < 0.5f;
            // hanging 1.6 m up, off the far end of the first block (the other end from the second)
            yield return HangAndLet("one let go hanging 1.6 m up off the first block's other end drops into place end to end", new Vector3(0.18f, 1.6f, -a.Size.z - 0.5f), -9f,
                (h, l) => Square(h) && Mathf.Abs(l.x) < 0.01f && Mathf.Abs(l.z + a.Size.z) < 0.01f && Mathf.Abs(l.y) < 0.06f);
            // hanging 1.2 m up beside it: side by side, face to face
            yield return HangAndLet("one let go hanging 1.2 m up beside the first block goes in side by side against it", new Vector3(-a.Size.x - 0.45f, 1.2f, 0.2f), 6f,
                (h, l) => Square(h) && Mathf.Abs(l.x + a.Size.x) < 0.01f && Mathf.Abs(l.y) < 0.06f);
            // hanging 1 m over the joint between the first block and the one just put on its end (the top's free there): it goes on top
            yield return HangAndLet("one let go hanging 1 m over a joint goes down on top across it", new Vector3(-0.12f, a.Size.y + 1f, -a.Size.z * 0.5f - 0.15f), 11f,
                (h, l) => Square(h) && Mathf.Abs(l.y - a.Size.y) < 0.01f && Mathf.Abs(l.z + a.Size.z * 0.5f) < 0.01f && Mathf.Abs(l.x) < 0.01f);

            // land level: let go hanging crooked, well away from the wall, it's set down flat right under where it hung
            {
                Vector3 over = wallAt + new Vector3(4.5f, 1.5f, 3f);
                var lv = BlockYard.Spawn(1, over, Quaternion.Euler(14f, 40f, -9f));
                lv.Claim(); extra.Add(lv);
                var lvb = lv.Body; bool lk = lvb.isKinematic; lvb.isKinematic = true;
                yield return new WaitForFixedUpdate();
                lvb.isKinematic = lk;
                float g = float.NaN; foreach (var gh in Physics.RaycastAll(over + Vector3.up, Vector3.down, 10f, ~0, QueryTriggerInteraction.Ignore)) if (!gh.collider.transform.IsChildOf(lv.transform) && (float.IsNaN(g) || gh.point.y > g)) g = gh.point.y;
                bool snapped = lv.SnapToWall(), levelled = !snapped && lv.SetLevel();
                float tilt = Vector3.Angle(lv.transform.up, Vector3.up), dy = lv.transform.position.y - g;
                for (int i = 0; i < 50; i++) yield return new WaitForFixedUpdate();
                float moved = Vector3.Distance(lv.transform.position, new Vector3(lv.transform.position.x, g + dy, lv.transform.position.z));
                Check(levelled && tilt < 0.5f && Mathf.Abs(dy) < 0.08f && Mathf.Abs(Mathf.DeltaAngle(lv.Heading, 40f)) < 2f,
                    $"land level: one let go hanging crooked away from the wall is set down flat under it, turned as it hung ({(snapped ? "snapped to the wall" : levelled ? "set level" : "not set")}, {tilt:0.0}° off level, {dy:+0.00;-0.00} m off the ground, facing {lv.Heading:0}°)");
            }

            // far from anything: left where it is
            var e5 = BlockYard.Spawn(1, wallAt + new Vector3(0f, 0f, 6f), Quaternion.Euler(0f, 60f, 0f));
            e5.Claim(); yield return new WaitForFixedUpdate();
            Vector3 e0 = e5.transform.position;
            Check(!e5.SnapToWall() && (e5.transform.position - e0).magnitude < 0.001f, "one let go away from any block stays where it's put");
            for (int i = 0; i < 50 * 3; i++) yield return new WaitForFixedUpdate();
            Check(a.InWall() && b2.InWall() && c3.InWall() && d4.InWall() && !e5.InWall(), $"the wall's blocks count as in a wall, the lone one doesn't ({a.InWall()} {b2.InWall()} {c3.InWall()} {d4.InWall()} / {e5.InWall()})");
            yield return ShotAt(a.transform.position + new Vector3(-4f, 3f, -5f), a.transform.position + Vector3.up * 0.5f, "Screenshots/blockyard_wall.png");

            // --- clean up: only the loose one goes, and half its price comes back
            var loose = ConcreteBlock.Loose();
            float m0 = eco != null ? eco.Money : 0f;
            bool onlyLoose = loose.Contains(e5) && !loose.Contains(a) && !loose.Contains(b2) && !loose.Contains(c3) && !loose.Contains(d4);
            int collected = ConcreteBlock.CollectLoose(out float refund);
            yield return null;
            Check(onlyLoose && e5 == null && a != null && b2 != null && c3 != null && d4 != null && (eco == null || Mathf.Abs(eco.Money - m0 - refund) < 0.5f) && refund >= ConcreteBlock.Kinds[1].price * 0.5f - 0.01f,
                $"the phone's clean up collects the loose blocks and leaves the wall ({collected} collected, ${refund:0} back)");

            // --- a block on an excavator's chain turns with the keys, and goes into the wall when let go
            var xpf = Prefab0(dealer, "Compact Excavator");
            if (xpf != null)
            {
                Vector3 xa = a.transform.position + a.transform.forward * -6f + a.transform.right * 3f; xa.y = mid.y + 0.3f;
                var ex = Instantiate(xpf, xa, Quaternion.LookRotation(-a.transform.right)).GetComponent<MiniExcavator>();
                for (int i = 0; i < 50 * 2; i++) yield return new WaitForFixedUpdate();
                var chain = ex.GetComponent<BucketChain>();
                var f6 = BlockYard.Spawn(1, chain.Shackle + Vector3.down * (chain.Length + 0.2f + ConcreteBlock.Kinds[1].size.y), Quaternion.Euler(0f, 10f, 0f));
                f6.Claim(); yield return new WaitForFixedUpdate();
                chain.Hook(f6);
                for (int i = 0; i < 50 * 2; i++) yield return new WaitForFixedUpdate();
                string keys = ex.HudControls;
                Check(keys.Contains(Controls.N(GameAction.ChainLonger)) && keys.Contains(Controls.N(GameAction.ChainTurnLeft)) && keys.Contains(Controls.N(GameAction.ChainLevel)) && keys.Contains("land level"),
                    $"with a block on the chain, the excavator's panel lists the chain keys (longer/shorter, turn, land level): {keys.Substring(Mathf.Max(0, keys.IndexOf("Chain:"))).Replace("\n", " / ")}");
                float h0 = f6.Heading;
                chain.TurnBy(90f);
                for (int i = 0; i < 50 * 4; i++) yield return new WaitForFixedUpdate();
                float turned = Mathf.DeltaAngle(h0, f6.Heading);
                Check(chain.Held == f6 && Mathf.Abs(turned - 90f) < 6f, $"turning the block on the chain turns it and it holds there ({turned:0.0}° of 90)");
                // swing it in by the end of the wall and let go
                chain.Release();
                Destroy(f6.gameObject);
                var g7 = BlockYard.Spawn(1, b2.transform.position + b2.transform.forward * (b2.Size.z + 0.5f) + Vector3.up * 0.4f, Quaternion.Euler(0f, b2.Heading + 4f, 0f));
                g7.Claim(); yield return new WaitForFixedUpdate();
                chain.Hook(g7);
                var g7b = g7.Body; bool g7k = g7b.isKinematic; g7b.isKinematic = true; // (held where it is: the chain's not long enough to reach from the machine)
                for (float t = 0f; t < 0.3f; t += Time.deltaTime) yield return null;
                bool shown = chain.SnapShown;
                g7b.isKinematic = g7k;
                chain.Release();
                Check(shown, "while a block hangs on the chain by the wall, a green outline shows where it'll go");
                Check(g7.LastSnapTo != null && g7.InWall(), $"a block let go off the chain by the end of the wall goes into it ({(g7.LastSnapTo != null ? "against the " + (g7.LastSnapTo == b2 ? "end block" : "another block") : "not snapped")})");
                Destroy(ex.gameObject); Destroy(g7.gameObject);
            }
            foreach (var bk in new[] { a, b2, c3, d4 }) if (bk != null) Destroy(bk.gameObject);
            foreach (var bk in extra) if (bk != null) Destroy(bk.gameObject);
            yield return null;
        }

        /// <summary>
        /// The grader on a hard pad over bumps: one under the left wheels only (the front axle and the left tandem
        /// rock over it, the frame stays near level and the blade hardly moves), and a windrow down the middle
        /// (it straddles it, nothing lifts). Run the old way first for comparison.
        /// </summary>
        IEnumerator GraderRideTests()
        {
            var dealer = FindFirstObjectByType<VehicleDealer>();
            var pf = Prefab0(dealer, "Grader");
            if (pf == null) { Check(false, "the dealer sells a grader"); yield break; }
            Vector3 padAt = new Vector3(-300f, 400f, -300f);
            var made = new System.Collections.Generic.List<GameObject>();
            GameObject Block(Vector3 at, Vector3 size, Quaternion r)
            {
                var b = GameObject.CreatePrimitive(PrimitiveType.Cube);
                b.name = "Test bump"; b.transform.SetPositionAndRotation(at, r); b.transform.localScale = size;
                made.Add(b); return b;
            }
            Block(padAt + Vector3.down * 0.5f, new Vector3(120f, 1f, 120f), Quaternion.identity);
            // lane 1: a 25 cm ridge under the left wheels only; lane 2: a 45 cm windrow down the middle, between the wheels
            const float bump = 0.247f;
            Vector3 lane1 = padAt + new Vector3(-20f, 0f, -30f), lane2 = padAt + new Vector3(20f, 0f, -30f);
            Block(lane1 + new Vector3(-1.09f, 0f, 10f), new Vector3(0.7f, 0.35f, 0.35f), Quaternion.Euler(45f, 0f, 0f));
            Block(lane2 + new Vector3(0f, 0.225f, 12f), new Vector3(0.8f, 0.45f, 8f), Quaternion.identity);
            // lane 3: a 60 cm mound across the whole path, 15 degree ramps up and down
            Vector3 lane3 = padAt + new Vector3(0f, 0f, 20f);
            {
                const float hM = 0.6f, ang = 15f;
                float ramp = hM / Mathf.Sin(ang * Mathf.Deg2Rad), run = hM / Mathf.Tan(ang * Mathf.Deg2Rad);
                float z0 = 9f;
                Block(lane3 + new Vector3(0f, hM * 0.5f - 0.3f * Mathf.Cos(ang * Mathf.Deg2Rad), z0 + run * 0.5f + 0.3f * Mathf.Sin(ang * Mathf.Deg2Rad)), new Vector3(5f, 0.6f, ramp), Quaternion.Euler(-ang, 0f, 0f));
                Block(lane3 + new Vector3(0f, hM * 0.5f, z0 + run + 2f), new Vector3(5f, hM, 4f), Quaternion.identity);
                Block(lane3 + new Vector3(0f, hM * 0.5f - 0.3f * Mathf.Cos(ang * Mathf.Deg2Rad), z0 + run + 4f + run * 0.5f - 0.3f * Mathf.Sin(ang * Mathf.Deg2Rad)), new Vector3(5f, 0.6f, ramp), Quaternion.Euler(ang, 0f, 0f));
            }
            Physics.SyncTransforms();
            for (int pass = 0; pass < 2; pass++)
            {
                MotorGrader.UseBeams = pass == 1;
                string how = pass == 1 ? "now" : "the old way";
                for (int lane = 0; lane < 3; lane++)
                {
                    Vector3 st = lane == 0 ? lane1 : lane == 1 ? lane2 : lane3;
                    var gr = Instantiate(pf, st + Vector3.up * 0.3f, Quaternion.identity).GetComponent<MotorGrader>();
                    gr.fuel = gr.fuelCapacity;
                    for (int i = 0; i < 120; i++) yield return new WaitForFixedUpdate();
                    gr.SetBlade(gr.liftRange.y, 0f, 0f, 0f, 5f);
                    for (int i = 0; i < 30; i++) yield return new WaitForFixedUpdate();
                    float y0 = gr.transform.position.y;
                    float b0 = (gr.bladeEndL.position.y + gr.bladeEndR.position.y) * 0.5f;
                    float maxRoll = 0f, maxBlade = 0f, maxBody = 0f, minRear = float.MaxValue, frontGap = 0f;
                    string gapWhere = "";
                    gr.TestDrive(0.4f);
                    for (float t = 0f; t < 30f && gr.transform.position.z - st.z < 20f; t += Time.deltaTime)
                    {
                        gr.Operate(0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, Time.deltaTime);
                        maxRoll = Mathf.Max(maxRoll, Mathf.Abs(Mathf.Asin(Mathf.Clamp(gr.transform.right.y, -1f, 1f)) * Mathf.Rad2Deg));
                        maxBlade = Mathf.Max(maxBlade, Mathf.Abs((gr.bladeEndL.position.y + gr.bladeEndR.position.y) * 0.5f - b0));
                        maxBody = Mathf.Max(maxBody, gr.transform.position.y - y0);
                        var bf = gr.Suspension.BeamForce;
                        if (bf != null && bf.Length == 3) minRear = Mathf.Min(minRear, Mathf.Min(bf[1], bf[2]));
                        // how far the front tyres are off the ground (the lower of the two: an axle that rocks keeps one down at least)
                        float gap = float.MaxValue;
                        for (int w = 4; w < 6 && w < gr.wheelSpins.Length; w++)
                        {
                            Vector3 hub = gr.wheelSpins[w].position;
                            foreach (var gh in Physics.RaycastAll(hub, Vector3.down, 3f, ~0, QueryTriggerInteraction.Ignore))
                                if (gh.collider.attachedRigidbody == null) gap = Mathf.Min(gap, gh.distance - gr.wheelRadius);
                        }
                        if (gap < float.MaxValue && gap > frontGap)
                        {
                            frontGap = gap;
                            var gd = new System.Text.StringBuilder();
                            for (int w = 4; w < 6 && w < gr.wheelSpins.Length; w++)
                            {
                                Vector3 hub = gr.wheelSpins[w].position; float gg = 9f; string on = "";
                                foreach (var gh in Physics.RaycastAll(hub, Vector3.down, 3f, ~0, QueryTriggerInteraction.Ignore))
                                    if (gh.collider.attachedRigidbody == null && gh.distance - gr.wheelRadius < gg) { gg = gh.distance - gr.wheelRadius; on = gh.collider.name; }
                                gd.Append($" wheel {w} {gg * 100f:0} cm over {on} at x {hub.x - st.x:0.00} z {hub.z - st.z:0.00};");
                            }
                            gapWhere = $" (worst at {gr.transform.position.z - st.z:0.0} m:{gd})";
                        }
                        yield return null;
                    }
                    gr.TestDrive(0f);
                    float went = gr.transform.position.z - st.z;
                    string rear = minRear < float.MaxValue ? $", least load on a tandem {minRear / (gr.GetComponent<Rigidbody>().mass * 9.81f) * 100f:0}% of the weight" : "";
                    string what = lane == 0 ? $"a {bump * 100f:0} cm ridge under the left wheels" : lane == 1 ? "a 45 cm windrow down the middle" : "a 60 cm mound";
                    log.AppendLine($"INFO  grader over {what}, {how}: drove {went:0.0} m, frame rolled up to {maxRoll:0.0}°, blade moved up to {maxBlade * 100f:0} cm, body rose up to {maxBody * 100f:0} cm, front tyres up to {frontGap * 100f:0} cm off the ground{gapWhere}{rear}");
                    if (pass == 1)
                    {
                        Check(went > 15f, $"the grader drives over {what} ({went:0.0} m)");
                        if (lane == 0)
                        {
                            Check(maxRoll < 4f, $"over {what} the frame stays near level: the front axle and tandem rock instead ({maxRoll:0.0}°)");
                            Check(maxBlade < bump * 0.75f, $"over {what} the blade moves less than the bump ({maxBlade * 100f:0} cm for a {bump * 100f:0} cm bump)");
                        }
                        else if (lane == 1) Check(maxBody < 0.06f && maxBlade < 0.08f, $"the grader straddles {what}: nothing lifts (body {maxBody * 100f:0} cm, blade {maxBlade * 100f:0} cm)");
                        // (a sharp ridge hit at speed hops the front a moment, as it would a real one: that lane is only logged)
                        if (lane != 0) Check(frontGap < 0.1f, $"over {what} the front tyres stay on the ground (up to {frontGap * 100f:0} cm off it)");
                        Check(minRear > 0f, $"over {what} both rear tandems stay on the ground");
                        if (lane == 0) yield return ShotAt(gr.transform.position + new Vector3(-9f, 3f, 8f), gr.transform.position + Vector3.up, "Screenshots/grader_ride.png");
                    }
                    Destroy(gr.gameObject);
                    yield return null;
                }
            }
            MotorGrader.UseBeams = true;
            foreach (var b in made) Destroy(b);
        }

        /// <summary>
        /// Every excavator, its bucket full and tipped slowly out to the dump angle: the dirt that slides out rides
        /// over the lip plate and teeth and drops off their end; none falls down through the steel.
        /// </summary>
        IEnumerator BucketLipTests()
        {
            var dealer = FindFirstObjectByType<VehicleDealer>();
            Vector3 padAt = new Vector3(-300f, 400f, -300f);
            int k = 0;
            foreach (var l in dealer.listings)
            {
                if (l.prefab == null || l.prefab.GetComponent<MiniExcavator>() == null) continue;
                var ex = Instantiate(l.prefab, padAt + new Vector3(-120f + k * 30f, 6f, 0f), Quaternion.identity).GetComponent<MiniExcavator>();
                k++;
                ex.GetComponent<Rigidbody>().isKinematic = true;
                yield return null;
                var cc = ex.GetComponent<ClumpContainer>();
                if (cc == null) { Check(false, $"{l.prefab.name}: the bucket holds its dirt as clumps"); Destroy(ex.gameObject); continue; }
                Check(cc.LipReach > 0.01f || cc.TipPastBox < 0.05f, $"{l.prefab.name}: the bucket floor runs on out to the teeth ({cc.LipReach:0.00} m past the dirt box; the edge is {cc.TipPastBox:0.00} m out)");
                float b0 = ex.bucketRange.x * 0.5f;
                int through = 0, under = 0, c0 = 0; float v0 = 0f;
                // the old way first (nothing under the dirt past the box), to show the check sees it; then as played
                for (int pass = 0; pass < 2; pass++)
                {
                    ClumpContainer.HoldOnLip = pass == 1;
                    ex.SetPose(10f, -40f, b0, 0f);
                    Physics.SyncTransforms();
                    ex.bucketLoad = MaterialLoad.Mix(ex.bucketCapacity, 0f, 0.2f, 0.2f, 0.2f);
                    for (int i = 0; i < 60; i++) yield return null;
                    int s0 = cc.SpillsThroughLip; c0 = cc.SpillCount; under = 0;
                    v0 = ex.bucketLoad.volume;
                    // tip it slowly out to just short of the dump angle, and hold it there
                    bool shot = pass == 0 || !(k == 2 || l.prefab.name.Contains("50"));
                    for (float t = 0f; t < 5f; t += Time.deltaTime)
                    {
                        if (!shot && t > 2.4f)
                        {
                            // (side on, as the dirt starts sliding out over the lip)
                            shot = true;
                            var tip = ex.bucketTip.position;
                            float back = 2.5f + cc.LipReach * 5f;
                            yield return ShotAt(tip + ex.upper.right * back + Vector3.up * 0.4f, tip, $"Screenshots/lip_{k}.png");
                        }
                        ex.SetPose(10f, -40f, Mathf.Lerp(b0, ex.dumpAngle - 1f, Mathf.Clamp01(t / 3f)), 0f);
                        under = Mathf.Max(under, cc.UnderLip(cc.LocalGravity));
                        yield return null;
                    }
                    through = cc.SpillsThroughLip - s0;
                    if (pass == 0) log.AppendLine($"INFO  {l.prefab.name}, the old way: {through} of {cc.SpillCount - c0} clods went through the lip, {under} under it");
                    DirtGrains.FastForward();
                    ex.bucketLoad = default;
                    for (int i = 0; i < 5; i++) yield return null;
                }
                ClumpContainer.HoldOnLip = true;
                Check(through == 0 && under == 0,
                    $"{l.prefab.name}: tipped to the dump angle, no dirt falls through the lip plate or teeth ({through} of {cc.SpillCount - c0} clods that slid out went through, {under} under the steel; {(v0 - ex.bucketLoad.volume) / Mathf.Max(1e-4f, v0) * 100f:0}% slid out)");
                DirtGrains.FastForward();
                Destroy(ex.gameObject);
                yield return null;
            }
            Check(k >= 3, $"checked every excavator the dealer sells ({k})");
        }

        IEnumerator NewFleetTests()
        {
            var dealer = FindFirstObjectByType<VehicleDealer>();
            Vector3 padAt = new Vector3(-300f, 400f, -300f);
            var pad = GameObject.CreatePrimitive(PrimitiveType.Cube);
            pad.name = "Test pad"; pad.transform.position = padAt + Vector3.down * 0.5f; pad.transform.localScale = new Vector3(300f, 1f, 400f);
            Physics.SyncTransforms();
            string[] trucks = { "Dump Truck 5 t", "Dump Truck 10 t", "Articulated Haul Truck 25t", "Articulated Haul Truck 50 t" };
            for (int k = 0; k < trucks.Length; k++)
            {
                var pf = Prefab0(dealer, trucks[k]);
                if (pf == null) { Check(false, $"the dealer sells the {trucks[k]}"); continue; }
                Vector3 st = padAt + new Vector3(-110f + k * 70f, 1.5f, -150f);
                var tk = Instantiate(pf, st, Quaternion.identity).GetComponent<DumpPickup>();
                var trb = tk.GetComponent<Rigidbody>();
                yield return null;
                for (int i = 0; i < 80; i++) yield return new WaitForFixedUpdate();
                int drawn = 0; float low = 99f, high = -99f;
                for (int i = 0; i < tk.wheelVisuals.Length; i++)
                {
                    var w = tk.wheelVisuals[i];
                    if (w != null && w.GetComponentInChildren<MeshFilter>() is MeshFilter mf && mf.sharedMesh != null && mf.sharedMesh.vertexCount > 0) drawn++;
                    float g = w.position.y - tk.wheels[i].radius - padAt.y;
                    low = Mathf.Min(low, g); high = Mathf.Max(high, g);
                }
                bool adt = tk.articulation != null;
                Check(drawn == tk.wheels.Length && drawn >= 4 && low > -0.12f && high < 0.12f && tk.transform.up.y > 0.98f,
                    $"{tk.displayName}: {drawn} wheels drawn, standing on them ({low:0.00} .. {high:0.00} m from the ground, upright {tk.transform.up.y:0.000}){(adt ? ", articulated" : "")}");
                if (k < 2 || k == 2) Check(tk.GetComponentInChildren<Hitch>() != null, $"{tk.displayName} has a pintle hook for the equipment trailers");
                // a load in the box
                tk.Receive(FPSBase.City.GravelBin.Make(0, tk.capacity * 0.9f));
                for (int i = 0; i < 50; i++) yield return new WaitForFixedUpdate();
                float loaded = tk.load.volume;
                Check(loaded > tk.capacity * 0.8f, $"{tk.displayName} takes a load ({loaded:0.0} of {tk.capacity:0.0} m³)");
                yield return ShotAt(tk.transform.position + new Vector3(-9f, 4.5f, 11f) * (adt ? 1.35f : 1f), tk.transform.position + Vector3.up * 1.2f, $"Screenshots/fleet_truck{k}.png");
                // drive off
                Vector3 p0 = tk.transform.position;
                tk.TestDrive(1f);
                for (int i = 0; i < 50 * 6; i++) yield return new WaitForFixedUpdate();
                float went = Vector3.Dot(tk.transform.position - p0, Vector3.forward), kmh = trb.linearVelocity.magnitude * 3.6f;
                Check(went > 15f && tk.transform.up.y > 0.97f, $"{tk.displayName} drives off loaded ({went:0} m in 6 s, {kmh:0} km/h)");
                // steer: slowed to a walk first (full lock at a run spins anything round)
                tk.TestDrive(-1f);
                for (int i = 0; i < 50 * 8 && trb.linearVelocity.magnitude > 3f; i++) yield return new WaitForFixedUpdate();
                tk.TestDrive(0.35f); tk.TestSteer(1f);
                float yaw0 = tk.transform.eulerAngles.y;
                for (int i = 0; i < 50 * 3; i++) yield return new WaitForFixedUpdate();
                float turned = Mathf.DeltaAngle(yaw0, tk.transform.eulerAngles.y);
                string bend = "";
                if (adt)
                {
                    var fw = tk.wheelVisuals[0];
                    float frontYaw = Mathf.DeltaAngle(tk.transform.eulerAngles.y, tk.articulation.front.eulerAngles.y);
                    // the wheel's axle (its Axle child points along it) against the tractor's
                    Vector3 ax = Vector3.ProjectOnPlane(fw.Find("Axle") != null ? fw.Find("Axle").right : fw.rotation * Quaternion.Euler(0f, 0f, -90f) * Vector3.right, tk.transform.up);
                    float wheelYaw = Vector3.SignedAngle(Vector3.ProjectOnPlane(tk.transform.right, tk.transform.up), ax, tk.transform.up);
                    if (wheelYaw > 90f) wheelYaw -= 180f; else if (wheelYaw < -90f) wheelYaw += 180f;
                    bend = $", tractor at {frontYaw:0}° and its wheels at {wheelYaw:0}°";
                    Check(tk.articulation.Angle > 12f && Mathf.Abs(frontYaw - tk.articulation.Angle) < 1f && Mathf.Abs(wheelYaw - frontYaw) < 3f,
                        $"{tk.displayName} bends at the hitch as it steers (articulated {tk.articulation.Angle:0}°{bend})");
                    yield return ShotAt(tk.transform.position + tk.transform.right * -8f + Vector3.up * 10f + tk.transform.forward * 4f, tk.transform.position, $"Screenshots/fleet_truck{k}_turn.png");
                }
                Check(turned > 25f, $"{tk.displayName} turns right ({turned:0}° in 3 s{bend})");
                tk.TestSteer(0f); tk.TestDrive(0f);
                for (int i = 0; i < 50 * 4; i++) yield return new WaitForFixedUpdate();
                // tip it
                float before = tk.load.volume;
                for (float a = 0f; a <= tk.maxTilt; a += 1f) { tk.SetTilt(a); yield return new WaitForFixedUpdate(); }
                for (int i = 0; i < 50 * 8; i++) yield return new WaitForFixedUpdate();
                Check(tk.load.volume < before * 0.3f, $"{tk.displayName} tips its load out ({before:0.0} to {tk.load.volume:0.0} m³ with the box up {tk.Tilt:0}°)");
                if (k == 3) yield return ShotAt(tk.transform.position + new Vector3(-12f, 5f, -12f), tk.transform.position + Vector3.up * 2f, "Screenshots/fleet_truck_tipped.png");
                tk.SetTilt(0f);
                Destroy(tk.gameObject);
                yield return null;
            }
            foreach (var pile in new System.Collections.Generic.List<DirtPile>(DirtPile.All)) if (pile != null && pile.transform.position.y > 300f) Destroy(pile.gameObject);
            Destroy(pad);

            // the loaders: bend to steer, then the full loader dig test each
            string[] loaders = { "Wheel Loader 6 t", "Wheel Loader 15 t", "Wheel Loader 30 t" };
            var site = DigSite.Instance;
            for (int k = 0; k < loaders.Length; k++)
            {
                var pf = Prefab0(dealer, loaders[k]);
                if (pf == null) { Check(false, $"the dealer sells the {loaders[k]}"); continue; }
                Vector3 st = new Vector3(20f + k * 22f, 0f, -110f); st.y = site.SurfaceY(st);
                var fl = Instantiate(pf, st + Vector3.up * 0.3f, Quaternion.identity).GetComponent<FrontLoader>();
                for (int i = 0; i < 60; i++) yield return new WaitForFixedUpdate();
                var art = fl.articulation;
                Check(art != null && fl.GetComponent<ZBarLinkage>() != null, $"{fl.displayName} is articulated with a Z-bar bucket linkage");
                if (art == null) { Destroy(fl.gameObject); continue; }
                fl.SetPose(Mathf.Lerp(fl.armRange.x, fl.armRange.y, 0.3f), 0f);
                yield return ShotAt(fl.transform.position + new Vector3(-7f, 3.5f, 9f) * (fl.wheelRadius / 0.55f), fl.transform.position + Vector3.up * 1.2f, $"Screenshots/fleet_loader{k}.png");
                Vector3 tip0 = fl.transform.InverseTransformPoint(fl.bucketTip.position);
                var zb = fl.GetComponent<ZBarLinkage>();
                Quaternion crank0 = zb.bellcrank.localRotation;
                for (float c = 0f; c < 1.5f; c += Time.deltaTime) { art.SetInput(1f); yield return null; }
                Vector3 tip1 = fl.transform.InverseTransformPoint(fl.bucketTip.position);
                Check(art.Angle > 30f && tip1.x - tip0.x > 1f, $"{fl.displayName} bends in the middle to steer: front frame at {art.Angle:0}°, the bucket swung {tip1.x - tip0.x:0.0} m right");
                yield return ShotAt(fl.transform.position + new Vector3(0f, 9f, 2f) * (fl.wheelRadius / 0.55f), fl.transform.position, $"Screenshots/fleet_loader{k}_turn.png");
                for (float c = 0f; c < 1.5f; c += Time.deltaTime) { art.SetInput(0f); yield return null; }
                // tipping the bucket moves the Z-bar
                fl.SetPose(fl.Arm, fl.tiltRange.y);
                yield return null; yield return null;
                float crank = Quaternion.Angle(crank0, zb.bellcrank.localRotation);
                Check(crank > 10f, $"{fl.displayName}: tipping the bucket swings the Z-bar bellcrank ({crank:0}°)");
                Destroy(fl.gameObject);
                yield return null;
                yield return LoaderDigTests(loaders[k]);
            }
        }

        /// <summary>
        /// The tilt-deck trailer behind the pickup, empty and then with the barrier block on it (chained down by
        /// itself): driven at speed and thrown into a sharp turn, then straightened, it follows and settles straight
        /// behind the truck instead of wagging side to side.
        /// </summary>
        IEnumerator TrailerSwayTests()
        {
            var dealer = FindFirstObjectByType<VehicleDealer>();
            var pkPrefab = Prefab0(dealer, "GMT400"); var trPrefab = Prefab0(dealer, "Tilt-Deck Equipment Trailer");
            if (pkPrefab == null || trPrefab == null) { Check(false, "GMT400 and tilt-deck trailer for the sway test"); yield break; }
            Vector3 padAt = new Vector3(-300f, 400f, 300f);
            var pad = GameObject.CreatePrimitive(PrimitiveType.Cube);
            pad.name = "Test pad"; pad.transform.position = padAt + Vector3.down * 0.5f; pad.transform.localScale = new Vector3(400f, 1f, 400f);
            Physics.SyncTransforms();
            for (int run = 0; run < 4; run++)
            {
                // runs 0, 1: as the game has it (empty, then with the block); 2, 3: the same with no anti-sway, for comparison
                Trailer.AntiSway = run < 2;
                bool loaded = run % 2 == 1;
                var pk = Instantiate(pkPrefab, padAt + new Vector3(run * 60f - 90f, 1.2f, -150f), Quaternion.identity).GetComponent<DumpPickup>();
                yield return null;
                pk.SetDrive(DumpPickup.DriveMode.TwoHigh, false);
                var pintle = pk.GetComponentInChildren<Hitch>();
                var tr = Instantiate(trPrefab, pk.transform.position - Vector3.forward * 7f, Quaternion.identity).GetComponent<Trailer>();
                yield return null;
                tr.transform.position += pintle.transform.position - tr.couplerPoint.position;
                tr.Body.position = tr.transform.position;
                Physics.SyncTransforms();
                tr.Couple(pintle, true);
                FPSBase.City.ConcreteBlock blk = null;
                if (loaded)
                {
                    blk = FPSBase.City.BlockYard.Spawn(5, tr.deckArea.position + tr.deckArea.up * 0.6f, tr.transform.rotation);
                    for (int i = 0; i < 100 && blk.ChainedTo == null; i++) yield return new WaitForFixedUpdate();
                    Check(blk.ChainedTo != null && blk.ChainedTo.root == tr.transform, $"the barrier block set down on the tilt-deck trailer is chained down by itself ({(blk.ChainedTo != null ? "chained" : "loose")})");
                    Check(tr.Body.mass > 1540f + 3000f, $"the trailer carries the chained block's weight ({tr.Body.mass:0} kg)");
                }
                for (int i = 0; i < 40; i++) yield return new WaitForFixedUpdate();
                var prb = pk.GetComponent<Rigidbody>();
                pk.TestDrive(1f);
                for (int i = 0; i < 50 * 12 && Vector3.Dot(prb.linearVelocity, pk.transform.forward) < 11f; i++) yield return new WaitForFixedUpdate();
                float v0 = prb.linearVelocity.magnitude;
                pk.TestDrive(0.5f);
                float Hitch() => Mathf.DeltaAngle(pk.transform.eulerAngles.y, tr.transform.eulerAngles.y);
                float maxIn = 0f, slip = 0f;
                pk.TestSteer(1f);
                for (int i = 0; i < 90; i++)
                {
                    if (i == 45) pk.TestSteer(-1f); // (a swerve: sharp one way, snapped back the other)
                    yield return new WaitForFixedUpdate();
                    maxIn = Mathf.Max(maxIn, Mathf.Abs(Hitch()));
                    Vector3 tv = tr.Body.linearVelocity;
                    if (tv.magnitude > 2f) slip = Mathf.Max(slip, Mathf.Abs(Vector3.Dot(tv, tr.transform.right)) / tv.magnitude);
                }
                pk.TestSteer(0f);
                // after: how often it swings across, and how far it still swings in the last 3 s
                // (the swing measured about where it points on average: the truck may still be curving gently)
                int crossings = 0; float last = 0f, lateMax = 0f, lo = 999f, hi = -999f;
                var hs = new System.Collections.Generic.List<float>();
                for (int i = 0; i < 50 * 6; i++) { yield return new WaitForFixedUpdate(); hs.Add(Hitch()); }
                for (int i = 0; i < hs.Count; i++)
                {
                    int a0 = Mathf.Max(0, i - 25), a1 = Mathf.Min(hs.Count - 1, i + 25); float mean = 0f;
                    for (int j = a0; j <= a1; j++) mean += hs[j];
                    mean /= a1 - a0 + 1;
                    float h = hs[i] - mean;
                    if (Mathf.Abs(h) > 1f && Mathf.Abs(last) > 1f && Mathf.Sign(h) != Mathf.Sign(last)) crossings++;
                    if (Mathf.Abs(h) > 1f) last = h;
                    if (i >= 150) { lo = Mathf.Min(lo, hs[i]); hi = Mathf.Max(hi, hs[i]); }
                }
                lateMax = (hi - lo) * 0.5f;
                pk.TestDrive(0f);
                string what = (loaded ? "with the 3.65 t barrier block" : "empty") + (Trailer.AntiSway ? "" : " (no anti-sway, for comparison)");
                log.AppendLine($"INFO  trailer sway {what}: from {v0 * 3.6f:0} km/h, swerve hitch up to {maxIn:0}°, trailer sliding sideways up to {slip * 100f:0}% of its speed; after straightening {crossings} swings across, last 3 s swinging ±{lateMax:0.0}°, upright {tr.transform.up.y:0.00}");
                if (Trailer.AntiSway)
                    Check(v0 > 9f && crossings <= 2 && lateMax < 1.5f && tr.transform.up.y > 0.9f, $"the tilt-deck trailer {what} follows a hard swerve and settles straight, no wagging ({crossings} swings across, last 3 s ±{lateMax:0.0}°)");
                if (blk != null) Destroy(blk.gameObject);
                Destroy(tr.gameObject); Destroy(pk.gameObject);
                yield return null;
            }
            Trailer.AntiSway = true;
            Destroy(pad);
        }

        /// <summary>
        /// Concrete blocks and the dirt: set down on loose dirt the barrier block presses into it by its weight, and
        /// dirt poured onto a block slides off beside it instead of going into the ground under it.
        /// </summary>
        IEnumerator BlockDirtTests()
        {
            var site = DigSite.Instance;
            Vector3 at = new Vector3(15f, 0f, -168f); at.y = site.SurfaceY(at);
            Check(site.Contains(at), "the block-on-dirt spot is on the dig field");
            // a bed of fresh loose dirt
            for (int i = 0; i < 10; i++) site.Deposit(new Vector3(at.x, site.SurfaceY(at), at.z), MaterialLoad.Mix(1.2f, 0f, 0f, 0f, 0f), 2.2f);
            site.SettleNow();
            for (int i = 0; i < 50; i++) yield return new WaitForFixedUpdate();
            float bed = site.SurfaceY(at) - site.NativeY(at);
            float g0 = site.SurfaceY(at);
            Vector3 ringAt = at + Vector3.right * (0.91f * 0.5f + 0.25f);
            float ring0 = site.SurfaceY(ringAt);
            var blk = FPSBase.City.BlockYard.Spawn(5, new Vector3(at.x, g0 + 0.05f, at.z), Quaternion.identity);
            for (int i = 0; i < 50 * 4; i++) yield return new WaitForFixedUpdate();
            float g1 = site.SurfaceY(at);
            float ring = site.SurfaceY(ringAt) - ring0;
            log.AppendLine($"INFO  barrier block on {bed:0.00} m of loose dirt: ground under it went down {(g0 - g1) * 100f:0} cm (pressed {blk.LastSink * 100f:0} cm), packed {site.PackedAt(at):0.00}, dirt squeezed up beside it {ring * 100f:0} cm, block bottom {(blk.transform.position.y - g0) * 100f:0} cm from where the top was, holding {blk.Registered} ({blk.RegWhy}), at {blk.transform.position}, up {blk.transform.up.y:0.00}");
            Check(blk.Registered && g0 - g1 > 0.04f && site.PackedAt(at) > 0.3f, $"set down on loose dirt, the 3.65 t barrier block presses into it ({(g0 - g1) * 100f:0} cm down, packed {site.PackedAt(at):0.00})");
            Check(blk.transform.position.y < g0 - 0.02f, $"and it sits down in it, not on the fluffy top ({(blk.transform.position.y - g0) * 100f:0} cm)");
            // dirt poured onto its top
            float under0 = site.SurfaceY(at);
            float beside0 = site.LooseVolume(at, 2.2f, out _);
            Vector3 top = blk.transform.position + Vector3.up * (blk.Size.y + 0.1f);
            site.Deposit(top, MaterialLoad.Mix(0.4f, 0f, 0f, 0f, 0f), 0.3f);
            float under1 = site.SurfaceY(at), beside1 = site.LooseVolume(at, 2.2f, out _);
            Check(under1 - under0 < 0.01f && beside1 - beside0 > 0.3f, $"dirt poured on a block slides off beside it, not into the ground under it ({(under1 - under0) * 100f:0} cm under, {beside1 - beside0:0.00} of 0.40 m³ beside)");
            // clods rained on it and against its sides, and dirt heaped up round it: it stays where it was set down
            for (int i = 0; i < 50; i++) yield return new WaitForFixedUpdate();
            Check(blk.Pinned, "a block set down on the ground is pinned there");
            Vector3 p0 = blk.transform.position; Quaternion r0 = blk.transform.rotation;
            for (int k = 0; k < 12; k++)
            {
                Vector3 side = Quaternion.Euler(0f, k * 30f, 0f) * Vector3.right;
                DirtGrains.Pour(blk.transform.position + side * 1.6f + Vector3.up * 1.8f, MaterialLoad.Mix(0.25f, 0f, 0f, 0f, 0.5f), null, -side * 5f + Vector3.down * 2f);
                DirtGrains.Pour(blk.transform.position + Vector3.up * (blk.Size.y + 1.5f), MaterialLoad.Mix(0.15f, 0f, 0f, 0f, 0f), null, Vector3.down * 3f);
                site.Deposit(blk.transform.position + side * 0.75f + Vector3.up * 0.5f, MaterialLoad.Mix(0.3f, 0f, 0f, 0f, 0f), 0.5f);
                for (int i = 0; i < 10; i++) yield return new WaitForFixedUpdate();
            }
            for (int i = 0; i < 50 * 4; i++) yield return new WaitForFixedUpdate();
            float moved = Vector3.Distance(blk.transform.position, p0), turned = Quaternion.Angle(blk.transform.rotation, r0);
            log.AppendLine($"INFO  set-down barrier block under clods and heaped dirt: moved {moved * 100f:0.0} cm, turned {turned:0.0}°, pinned {blk.Pinned}");
            Check(moved < 0.02f && turned < 1f, $"clods and dirt heaped round a set-down block don't shove it ({moved * 100f:0.0} cm, {turned:0.0}°)");
            // a machine does move it: a dozer driven into it, blade low (on firm ground, clear of the loose bed above)
            var dealer = FindFirstObjectByType<VehicleDealer>();
            GameObject dzPrefab = null;
            foreach (var l in dealer.listings) if (dzPrefab == null && l.prefab != null && l.prefab.GetComponent<Bulldozer>() != null) dzPrefab = l.prefab;
            FPSBase.City.ConcreteBlock anchor = null;
            string[] how = { "dropped", "set down level on its own", "snapped in beside another" };
            for (int pass = 0; pass < 3 && dzPrefab != null; pass++)
            {
                Vector3 bAt = at + Vector3.right * (12f + 8f * pass); bAt.y = site.SurfaceY(bAt);
                if (pass == 2)
                {
                    // (pass 2: a block set down, and this one snapped in end to end against it, as off the chain)
                    anchor = FPSBase.City.BlockYard.Spawn(5, bAt + Vector3.up * 0.05f, Quaternion.identity);
                    for (int i = 0; i < 50 * 3; i++) yield return new WaitForFixedUpdate();
                    anchor.Claim(); anchor.SetLevel();
                    for (int i = 0; i < 20; i++) yield return new WaitForFixedUpdate();
                    bAt = anchor.transform.position + Vector3.right * (anchor.Size.x + 0.15f);
                }
                var blk2 = FPSBase.City.BlockYard.Spawn(5, bAt + Vector3.up * (pass == 2 ? 0.3f : 0.05f), Quaternion.identity);
                if (pass == 2) { blk2.Body.isKinematic = true; Physics.SyncTransforms(); yield return null; blk2.Claim(); bool sn = blk2.SnapToWall(); Check(sn && blk2.Locked, $"snapped in beside another block, it's held fast there (snapped {sn}, locked {blk2.Locked})"); }
                else for (int i = 0; i < 50 * 3; i++) yield return new WaitForFixedUpdate();
                // (pass 1: put in its place with land level, as off the chain, but on its own)
                if (pass == 1) { blk2.Claim(); blk2.SetLevel(); for (int i = 0; i < 20; i++) yield return new WaitForFixedUpdate(); Check(!blk2.Locked, "set down level on its own, a block isn't held fast: it's loose"); }
                for (int i = 0; i < 20; i++) yield return new WaitForFixedUpdate();
                Check(blk2.Pinned, $"a block {how[pass]} on firm ground is pinned there too (locked {blk2.Locked})");
                if (blk != null) Destroy(blk.gameObject);
                blk = blk2;
                Vector3 bp = blk.transform.position;
                Vector3 from = bp + Vector3.back * 9f; from.y = site.SurfaceY(from);
                var d = Instantiate(dzPrefab, new Vector3(0f, -50f, 0f), Quaternion.identity).GetComponent<Bulldozer>();
                var drb = d.GetComponent<Rigidbody>();
                drb.isKinematic = true;
                d.transform.SetPositionAndRotation(from + Vector3.up * 0.3f, Quaternion.identity);
                // (the blade's edge held a hand above the bottom of the block, clear of the ground, as a driver pushes
                // one: raised all the way it's as high as the block, which slipped in under it; at a fixed height,
                // coming down the slope at it, the edge landed on top of the block and pressed it into the ground
                // with the dozer's weight)
                void PushAt()
                {
                    if (d.bladeEdge == null) { d.SetBlade(0.4f); return; }
                    Vector3 e = d.bladeEdge.position;
                    float want = Mathf.Max(blk.transform.position.y + 0.3f, site.SurfaceY(e) + 0.1f);
                    d.SetBlade(d.BladeHeight + (want - e.y) * 0.5f);
                }
                d.SetBlade(0.4f);
                Physics.SyncTransforms();
                yield return null;
                drb.isKinematic = false;
                for (int i = 0; i < 80; i++) yield return new WaitForFixedUpdate();
                d.fuel = d.fuelCapacity;
                d.TestDrive(1f);
                int sh0 = FPSBase.City.ConcreteBlock.Shoves; float closest = 99f; FPSBase.City.ConcreteBlock.LastTouch = "";
                for (int i = 0; i < 50 * 10; i++) { PushAt(); yield return new WaitForFixedUpdate(); closest = Mathf.Min(closest, Vector3.Distance(d.transform.position, bp)); }
                d.TestDrive(0f);
                float shoved = Vector3.Distance(new Vector3(blk.transform.position.x, 0f, blk.transform.position.z), new Vector3(bp.x, 0f, bp.z));
                log.AppendLine($"INFO  dozer driven into the set-down block: block moved {shoved:0.00} m, knocked loose {FPSBase.City.ConcreteBlock.Shoves - sh0} times, last touch {FPSBase.City.ConcreteBlock.LastTouch}, dozer closest {closest:0.0} m");
                if (pass < 2) Check(shoved > 0.3f, $"a dozer driven into a block {how[pass]} shoves it (moved {shoved:0.00} m, bumped {FPSBase.City.ConcreteBlock.Shoves - sh0} times)");
                else Check(shoved < 0.05f && blk.Pinned, $"a machine driven into a block snapped into a wall doesn't move it: only the chain does (moved {shoved:0.00} m, bumped {FPSBase.City.ConcreteBlock.Shoves - sh0} times, pinned {blk.Pinned})");
                Destroy(d.gameObject);
                if (anchor != null) { Destroy(anchor.gameObject); anchor = null; }
                for (int i = 0; i < 5; i++) yield return null;
            }
            Destroy(blk.gameObject);
            yield return null;
        }

        IEnumerator MixerTests()
        {
            var plant = FPSBase.City.ConcretePlant.Instance;
            Check(plant != null && plant.chute != null, "the concrete plant is there, with its loading chute");
            var dealer = FindFirstObjectByType<VehicleDealer>();
            int li = dealer != null ? System.Array.FindIndex(dealer.listings, l => l.name == "Concrete Mixer Truck") : -1;
            Check(li >= 0 && dealer.listings[li].prefab != null, $"the dealer sells the mixer truck ({li} of {(dealer != null ? dealer.listings.Length : 0)})");
            if (plant == null || li < 0 || dealer.listings[li].prefab == null) yield break;
            Vector3 ch = plant.chute.position;
            var go = Instantiate(dealer.listings[li].prefab, VehicleDealer.GroundAt(ch) + Vector3.up * 0.5f, Quaternion.identity);
            var m = go.GetComponent<MixerTruck>();
            Check(m != null && m.drum != null && m.hopper != null && m.chuteEnd != null, "the mixer truck has its drum, hopper and chute");
            if (m == null) { Destroy(go); yield break; }
            // set it down, let it settle on its springs, and nudge it back under the chute until it stays there
            for (int tries = 0; tries < 3; tries++)
            {
                Vector3 off = ch - m.hopper.position; off.y = 0f;
                if (tries > 0 && off.magnitude < 0.3f) break;
                if (tries > 0) log.AppendLine($"INFO  mixer settled {off.magnitude:0.00} m off the chute: set it back");
                go.transform.position += off;
                var body = go.GetComponent<Rigidbody>(); body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;
                for (int i = 0; i < 90; i++) yield return new WaitForFixedUpdate();
            }
            var rb = go.GetComponent<Rigidbody>();
            float empty = rb.mass;
            log.AppendLine($"INFO  mixer under the chute: hopper {m.hopper.position.y:0.00} m up, chute {ch.y:0.00} m, {Vector2.Distance(new Vector2(ch.x, ch.z), new Vector2(m.hopper.position.x, m.hopper.position.z)):0.00} m off; {empty:0} kg empty");
            Check(plant.IsUnder(m) && FPSBase.City.ConcretePlant.Under(m) == plant, "parked with the hopper under the chute, the plant sees it");
            Economy.Instance.Earn(5000f);
            float money = Economy.Instance.Money;
            bool ordered = plant.Order(m, 4f, out string why);
            float paid = money - Economy.Instance.Money;
            Check(ordered && (Economy.Instance.Unlimited || Mathf.Abs(paid - 4f * plant.pricePerM3) < 0.5f), $"ordered 4 m³ and paid ${4f * plant.pricePerM3:N0} ({why ?? "ok"}, paid ${paid:N0}{(Economy.Instance.Unlimited ? ", unlimited money" : "")})");
            float maxRpm = 0f, t0 = Time.time; bool shot = false;
            while (plant.Loading && Time.time - t0 < 20f)
            {
                maxRpm = Mathf.Max(maxRpm, m.DrumRpm);
                if (!shot && Time.time - t0 > 1.5f) { shot = true; yield return ShotAt(ch + new Vector3(-8f, -0.8f, 11f), ch + Vector3.down * 2f, "Screenshots/mixer_plant.png"); }
                yield return null;
            }
            Check(Mathf.Abs(m.Concrete - 4f) < 0.02f && maxRpm > 8f, $"the plant charged the drum: {m.Concrete:0.00} m³ in {Time.time - t0:0.0} s, drum turning fast while loading ({maxRpm:0} rpm)");
            Check(Mathf.Abs(rb.mass - empty - m.Concrete * m.concreteKg) < 1f && rb.mass - empty > 9000f, $"the truck is heavier by the concrete ({rb.mass - empty:0} kg)");
            // order more than fits: it only batches what the drum has room for
            plant.Order(m, 10f, out _);
            Check(Mathf.Abs(plant.Owed - 4f) < 0.01f, $"order 10 m³ with room for 4: it batches 4 ({plant.Owed:0.0})");
            t0 = Time.time;
            while (plant.Loading && Time.time - t0 < 20f) yield return null;
            bool more = plant.Order(m, 1f, out string why2);
            Check(Mathf.Abs(m.Concrete - m.drumCapacity) < 0.02f && !more, $"filled to the brim ({m.Concrete:0.00} m³), then it won't take more ({why2})");
            // drive it out of the lane
            Vector3 start = go.transform.position;
            m.TestDrive(1f);
            for (int i = 0; i < 200; i++) yield return new WaitForFixedUpdate();
            m.TestDrive(0f);
            for (int i = 0; i < 100; i++) yield return new WaitForFixedUpdate();
            float moved = Vector3.Distance(go.transform.position, start);
            Check(moved > 6f && m.DrumRpm > 1f, $"loaded, it drives ({moved:0.0} m in 4 s) with the drum turning slowly ({m.DrumRpm:0.0} rpm)");
            // swing the chute out to the right and pour
            Vector3 endWas = go.transform.InverseTransformPoint(m.chuteEnd.position);
            m.TestChute(70f, 30f);
            t0 = Time.time;
            while (Time.time - t0 < 2.5f) yield return null;
            Vector3 endNow = go.transform.InverseTransformPoint(m.chuteEnd.position);
            Check(endNow.x - endWas.x > 1.2f && Mathf.Abs(m.ChuteYawDeg - 70f) < 1f, $"the chute swings round to the right ({m.ChuteYawDeg:0}°: its end moved {endNow.x - endWas.x:0.0} m sideways)");
            float wasted = FPSBase.City.ConcreteFlow.Wasted, before = m.Concrete;
            m.TestPour(true);
            t0 = Time.time; shot = false;
            while (Time.time - t0 < 8f)
            {
                if (!shot && Time.time - t0 > 5f) { shot = true; yield return ShotAt(go.transform.TransformPoint(new Vector3(7f, 4.5f, -11f)), m.chuteEnd.position + Vector3.down * 1f, "Screenshots/mixer_pour.png"); }
                yield return null;
            }
            bool wasPouring = m.PouringNow;
            m.TestPour(false);
            for (int i = 0; i < 30; i++) yield return null;
            float poured = before - m.Concrete;
            Check(wasPouring && poured > 1.2f && Mathf.Abs(FPSBase.City.ConcreteFlow.Wasted - wasted - poured) < 0.01f, $"holding pour, the drum turns out and the concrete comes down the chute ({poured:0.00} m³, {m.DrumRpm:0} rpm after)");
            FPSBase.City.ConcretePuddle pud = null;
            foreach (var q in FPSBase.City.ConcretePuddle.All) if (q != null && (pud == null || q.Volume > pud.Volume)) pud = q;
            Vector3 groundAt = pud != null ? pud.transform.position : default;
            float gy = FPSBase.City.ConcreteFlow.GroundBelow(groundAt + Vector3.up * 2f, null, out Vector3 gh) ? gh.y : float.NaN;
            int verts = pud != null && pud.GetComponent<MeshFilter>().sharedMesh != null ? pud.GetComponent<MeshFilter>().sharedMesh.vertexCount : 0;
            Check(pud != null && Mathf.Abs(pud.Volume - poured) < 0.05f && verts > 100 && Mathf.Abs(groundAt.y - gy) < 0.3f,
                $"it lands on the ground as a puddle ({(pud != null ? $"{pud.Volume:0.00} m³, {pud.Radius:0.0} m across the middle, {verts} vertices, {groundAt.y - gy:0.00} m off the ground" : "none")})");
            // left too long, it won't come out; washing out empties it
            m.SetConcrete(2f, m.workableSeconds + 5f);
            m.TestPour(true);
            t0 = Time.time;
            while (Time.time - t0 < 1.5f) yield return null;
            m.TestPour(false);
            Check(m.GoneOff && Mathf.Abs(m.Concrete - 2f) < 0.001f && !plant.Order(m, 1f, out _), "concrete gone off in the drum won't pour, and the plant won't top it up");
            m.WashOut();
            Check(m.Concrete == 0f && Mathf.Abs(rb.mass - empty) < 1f, "washed out, the drum's empty and the truck its own weight again");
            Destroy(go);
            foreach (var q in new System.Collections.Generic.List<FPSBase.City.ConcretePuddle>(FPSBase.City.ConcretePuddle.All)) if (q != null) Destroy(q.gameObject);
            yield return null;
        }

        IEnumerator HouseSiteTests()
        {
            var plans = FPSBase.City.HousePlan.All;
            bool plansOk = plans.Count == 10;
            foreach (var p in plans) plansOk &= p.outline.Length >= 4 && p.ConcreteVolume > 0.5f && p.footingDepth > 0.3f && p.Area > 30f;
            Check(plansOk, $"10 house plans, each with a footprint, footings and a concrete volume ({plans.Count} plans)");
            var con = FPSBase.City.Construction.Instance;
            Check(con != null, "building houses is there (next to the jobs)");
            if (con == null || plans.Count < 3) yield break;
            var site = DigSite.Instance;
            var plan = FPSBase.City.HousePlan.Find("Bungalow") ?? plans[2];
            // a spot it can go: flat open ground on the claim's dig field
            Vector3 at = default; float avg = 0f; bool found = false; string why = "";
            foreach (var c in new[] { new Vector2(40f, -140f), new Vector2(55f, -120f), new Vector2(20f, -125f), new Vector2(70f, -150f), new Vector2(-20f, -140f), new Vector2(0f, -110f) })
            {
                Vector3 p = new Vector3(c.x, 0f, c.y); p.y = site.SurfaceY(p);
                if (con.Check(plan, site, p, 0f, out why, out avg)) { at = p; found = true; break; }
                log.AppendLine($"INFO  house spot {c}: {why}");
            }
            Check(found, $"there's open ground for a {plan.title} on the dig field");
            if (!found) yield break;
            Check(!con.Check(plan, site, new Vector3(-5000f, 0f, -5000f), 0f, out string offWhy, out _), $"off the dig ground it can't go ({offWhy})");
            // (the pad set 30 cm down: it has to be cut, not just found level)
            float padY = Mathf.Round(avg / 0.05f) * 0.05f - 0.3f;
            var s = con.Place(plan, site, at, 0f, padY);
            yield return null;
            Check(s.State == FPSBase.City.SiteState.BlueprintPlaced && s.TrenchDone < 0.05f && s.PadDone < 0.2f && s.PadHigh > 100, $"set out 30 cm down, it waits for digging ({s.State}, footings {s.TrenchDone * 100f:0}%, pad {s.PadDone * 100f:0}%, {s.PadHigh} squares too high: {s.PadHint()})");
            Vector3 eye = s.Center + new Vector3(-9f, 9f, -12f);
            yield return ShotAt(eye, s.Center + Vector3.down * 0.5f, "Screenshots/house_setout.png");
            int drawn = 0; foreach (var mf in s.GetComponentsInChildren<MeshFilter>()) if (mf.sharedMesh != null) drawn += mf.sharedMesh.vertexCount;
            Check(drawn > 1000, $"the blue outline is drawn ({drawn} vertices)");
            Check(!con.Check(plan, site, at + new Vector3(3f, 0f, 2f), 0f, out string onWhy, out _), $"a second plan can't go on top of it ({onWhy})");
            // dig it the way a machine would: the footings down to depth, the pad cut and filled to the outline
            float floor = padY - plan.footingDepth - 0.06f;
            for (int pass = 0; pass < 4; pass++)
            {
                foreach (var (a, b) in plan.Footings())
                {
                    float len = Vector2.Distance(a, b);
                    for (float t = 0f; t <= len; t += 0.2f)
                    {
                        Vector2 q = Vector2.Lerp(a, b, len > 0f ? t / len : 0f);
                        Vector2 side = new Vector2(b.y - a.y, a.x - b.x).normalized;
                        foreach (float k in new[] { -0.6f, 0f, 0.6f })
                        {
                            Vector3 tip = s.ToWorld(q + side * (plan.footingWidth * 0.5f * k)); tip.y = floor;
                            site.Dig(tip, 0.2f, 2f);
                        }
                    }
                }
                var bb = plan.Bounds;
                for (float z = bb.yMin; z <= bb.yMax; z += 0.4f)
                    for (float x = bb.xMin; x <= bb.xMax; x += 0.4f)
                    {
                        var q = new Vector2(x, z);
                        if (!plan.Inside(q) || plan.FootingDistance(q, out _) < plan.footingWidth * 0.5f + 0.2f) continue;
                        Vector3 w = s.ToWorld(q);
                        float y = site.SurfaceY(w);
                        if (y > padY + 0.03f) { w.y = padY; site.Dig(w, 0.3f, 2f); }
                        else if (y < padY - 0.05f) site.Deposit(new Vector3(w.x, y, w.z), MaterialLoad.Mix(Mathf.Min(0.5f, (padY - y) * 0.16f), 0f, 0f, 0f, 0f), 0.2f);
                    }
                for (int i = 0; i < 30; i++) yield return new WaitForFixedUpdate();
                s.Check();
                log.AppendLine($"INFO  house dig pass {pass + 1}: {s.State}, pad {s.PadDone * 100f:0}% ({s.PadHigh} squares high, {s.PadLow} low), footings {s.TrenchDone * 100f:0}%");
                if (pass == 0) yield return ShotAt(eye, s.Center + Vector3.down * 0.5f, "Screenshots/house_dug1.png");
                if (s.State == FPSBase.City.SiteState.ReadyForConcrete) break;
            }
            Check(s.TrenchDone >= plan.needTrench, $"the footings dug to {plan.footingDepth:0.0#} m count as dug ({s.TrenchDone * 100f:0}%)");
            Check(s.State == FPSBase.City.SiteState.ReadyForConcrete, $"pad level and footings dug: ready for concrete ({s.State}; {s.Status})");
            Check(s.OrangeFootings == 0, $"dug to depth, no footing's marked orange ({s.OrangeFootings} orange)");
            int readyOrange = s.OrangeMarks, readyHigh = s.PadHigh;
            yield return ShotAt(eye, s.Center + Vector3.down * 0.5f, "Screenshots/house_ready.png");
            // a small lump dropped on the level pad: it's marked orange, even in a patch that's otherwise level
            {
                var bnd = plan.Bounds;
                Vector2 lumpAt = new Vector2(bnd.center.x + 0.3f, bnd.center.y + 0.2f);
                if (plan.FootingDistance(lumpAt, out _) < 1f) lumpAt += new Vector2(1.2f, 0f);
                Vector3 lw = s.ToWorld(lumpAt); lw.y = site.SurfaceY(lw);
                site.Deposit(lw, MaterialLoad.Mix(0.05f, 0f, 0f, 0f, 0f), 0.15f);
                s.Check();
                int lumpHigh = s.PadHigh, lumpOrange = s.OrangeMarks;
                yield return ShotAt(lw + new Vector3(2.5f, 2.5f, -2.5f), lw, "Screenshots/house_lump.png");
                Check(lumpHigh > readyHigh && lumpHigh - readyHigh < 16 && lumpOrange > readyOrange, $"a small lump on the level pad is marked orange ({lumpHigh - readyHigh} more squares too high, {lumpOrange - readyOrange} more orange marks): {s.PadHint()}");
                lw.y = padY; site.Dig(lw, 0.35f, 1f);
                for (int i = 0; i < 10; i++) yield return new WaitForFixedUpdate();
                s.Check();
            }
            // saved and loaded back
            var ms = new MemoryStream();
            con.Write(new BinaryWriter(ms));
            ms.Position = 0;
            con.Read(new BinaryReader(ms));
            yield return null;
            var back = con.Sites.Count == 1 ? con.Sites[0] : null;
            Check(back != null && back.Plan == plan && Mathf.Abs(back.PadY - padY) < 0.001f && back.State == FPSBase.City.SiteState.ReadyForConcrete,
                $"a site is saved and loaded back as it was ({(back != null ? $"{back.Plan.title}, {back.State}, pad {back.PadY:0.00}" : "missing")})");
            if (back != null) yield return PourSiteTests(con, back, eye);
            foreach (var x in new System.Collections.Generic.List<FPSBase.City.ConstructionSite>(con.Sites)) con.Remove(x);
            yield return null;
        }

        /// <summary>Pour a dug site the way a chute moving round it would: footings and slab fill, it goes solid, cures, saves.</summary>
        IEnumerator PourSiteTests(FPSBase.City.Construction con, FPSBase.City.ConstructionSite s, Vector3 eye)
        {
            var plan = s.Plan; var site = s.Site;
            var mat = FPSBase.City.ConcretePlant.Instance != null ? FPSBase.City.ConcretePlant.Instance.concreteMaterial : null;
            Check(s.ConcreteCells > 100, $"the footings and slab are mapped for concrete ({s.ConcreteCells} squares)");
            float wasted0 = FPSBase.City.ConcreteFlow.Wasted, given = 0f;
            // pour points: along every footing, and over the slab
            var points = new System.Collections.Generic.List<Vector2>();
            foreach (var (a, b) in plan.Footings())
            {
                float len = Vector2.Distance(a, b);
                for (float t = 0f; t <= len; t += 2f) points.Add(Vector2.Lerp(a, b, len > 0f ? t / len : 0f));
            }
            var bb = plan.Bounds;
            if (plan.slab)
                for (float z = bb.yMin + 1.5f; z < bb.yMax; z += 2.5f)
                    for (float x = bb.xMin + 1.5f; x < bb.xMax; x += 2.5f)
                        if (plan.Inside(new Vector2(x, z))) points.Add(new Vector2(x, z));
            bool firstChecked = false;
            for (int pass = 0; pass < 12 && s.State != FPSBase.City.SiteState.ReadyForHouse && !s.Curing; pass++)
            {
                for (int k = 0; k < points.Count; k++)
                {
                    Vector3 from = s.ToWorld(points[k]) + Vector3.up * 2.5f;
                    FPSBase.City.ConcreteFlow.Pour(from, 0.12f, mat, null);
                    given += 0.12f;
                    if (k % 12 == 11) yield return null;
                    if (s.Curing) break;
                }
                yield return null;
                s.Check();
                if (!firstChecked)
                {
                    firstChecked = true;
                    Check(s.State == FPSBase.City.SiteState.PouringConcrete && s.ConcretePoured > 1f && s.ConcreteSquares > 50,
                        $"concrete poured on a dug site goes into it ({s.State}, {s.ConcretePoured:0.0} of {s.ConcreteNeeded:0.0} m³, {s.ConcreteSquares} squares; the plan says about {plan.ConcreteVolume:0.0} m³)");
                    // it fills from the bottom: the footings take it before the slab
                    float lowest = float.MaxValue, highest = float.MinValue;
                    for (int i = 0; s.ConcreteSample(i, out Vector3 w); i++) { lowest = Mathf.Min(lowest, w.y); highest = Mathf.Max(highest, w.y); }
                    log.AppendLine($"INFO  first pass: concrete tops {lowest - s.PadY:0.00} to {highest - s.PadY:0.00} m from the pad");
                    yield return ShotAt(eye, s.Center + Vector3.down * 0.5f, "Screenshots/house_pouring.png");
                }
                log.AppendLine($"INFO  pour pass {pass + 1}: {s.ConcretePoured:0.0} of {s.ConcreteNeeded:0.0} m³ ({s.ConcreteDone * 100f:0}%), {s.Status}");
            }
            float wasted = FPSBase.City.ConcreteFlow.Wasted - wasted0;
            Check(s.Curing && s.ConcreteDone >= FPSBase.City.ConstructionSite.NeedConcrete,
                $"poured all round, it's done and curing ({s.ConcretePoured:0.0} of {s.ConcreteNeeded:0.0} m³, {s.CureText()} to cure)");
            Check(wasted < given * 0.15f, $"little of it ran off the site ({wasted:0.00} of {given:0.0} m³ on the ground)");
            // solid: the ground's up to the concrete, and a bucket can't dig it
            s.ConcreteSample(s.ConcreteSquares / 2, out Vector3 cw);
            float before = site.SurfaceY(cw);
            site.Dig(cw + Vector3.down * 0.4f, 0.3f, 2f);
            site.Dig(cw + Vector3.down * 0.4f, 0.3f, 2f);
            float after = site.SurfaceY(cw);
            Check(Mathf.Abs(before - cw.y) < 0.05f && after > cw.y - 0.02f, $"the ground's up to the concrete and digging stops at it (ground {before - cw.y:+0.00;-0.00} m, after digging {after - cw.y:+0.00;-0.00} m)");
            float w0 = FPSBase.City.ConcreteFlow.Wasted;
            FPSBase.City.ConcreteFlow.Pour(s.Center + Vector3.up * 2.5f, 0.5f, mat, null);
            Check(FPSBase.City.ConcreteFlow.Wasted - w0 > 0.49f, "once it's poured, more concrete runs off onto the ground");
            yield return ShotAt(eye, s.Center + Vector3.down * 0.5f, "Screenshots/house_poured.png");
            s.TestCure();
            for (int i = 0; i < 5; i++) yield return null;
            Check(s.State == FPSBase.City.SiteState.ReadyForHouse, $"cured, it's ready for the house ({s.State}; {s.Status})");
            // saved and loaded back
            int squares = s.ConcreteSquares; float poured = s.ConcretePoured;
            var ms = new MemoryStream();
            con.Write(new BinaryWriter(ms));
            ms.Position = 0;
            con.Read(new BinaryReader(ms));
            yield return null;
            var back = con.Sites.Count == 1 ? con.Sites[0] : null;
            Check(back != null && back.State == FPSBase.City.SiteState.ReadyForHouse && back.ConcreteSquares == squares && Mathf.Abs(back.ConcretePoured - poured) < 0.05f,
                $"the poured foundation is saved and loaded back ({(back != null ? $"{back.State}, {back.ConcreteSquares} of {squares} squares, {back.ConcretePoured:0.0} m³" : "missing")})");
            foreach (var q in new System.Collections.Generic.List<FPSBase.City.ConcretePuddle>(FPSBase.City.ConcretePuddle.All)) if (q != null) Destroy(q.gameObject);
            if (back != null) yield return BuildHouseTests(con, back, eye);
        }

        /// <summary>The house on the cured foundation: order it, the crew puts it up, it gets an address, sell it, save it.</summary>
        IEnumerator BuildHouseTests(FPSBase.City.Construction con, FPSBase.City.ConstructionSite s, Vector3 eye)
        {
            var plan = s.Plan; var eco = Economy.Instance;
            int houses0 = FPSBase.City.House.All.Count;
            Check(plan.BuildCost > 0 && plan.SalePrice > plan.price + plan.BuildCost + plan.ConcreteVolume * 145f,
                $"the house sells for more than it cost (permit ${plan.price:N0} + concrete ${plan.ConcreteVolume * 145f:N0} + build ${plan.BuildCost:N0}, sells for ${plan.SalePrice:N0})");
            float m0 = eco.Money;
            bool ordered = s.OrderHouse(out string why);
            Check(ordered && s.HouseStarted && s.HouseObject != null && (eco.Unlimited || Mathf.Abs(m0 - eco.Money - plan.BuildCost) < 1f),
                $"the house is ordered and paid for ({(ordered ? $"${m0 - eco.Money:N0} spent{(eco.Unlimited ? ", unlimited money" : "")}" : why)})");
            Check(!s.OrderHouse(out _), "it can't be ordered twice");
            // the walls go up first
            float t0 = Time.time;
            while (s.HouseProgress < 0.3f && Time.time - t0 < plan.BuildSeconds) yield return null;
            var walls = s.HouseObject != null ? s.HouseObject.transform.Find("Walls") : null;
            var roof = s.HouseObject != null ? s.HouseObject.transform.Find("Roof") : null;
            Check(walls != null && roof != null && walls.localScale.y > 0.2f && walls.localScale.y < 0.95f && !roof.gameObject.activeSelf,
                $"the walls are going up, no roof yet ({s.HouseProgress * 100f:0}%, walls {(walls != null ? walls.localScale.y : 0f):0.00}, roof {(roof != null && roof.gameObject.activeSelf ? "on" : "off")})");
            yield return ShotAt(eye, s.Center + Vector3.up * 1.5f, "Screenshots/house_going_up.png");
            s.TestFinishHouse();
            yield return null; yield return null;
            var h = s.HouseHere;
            Check(s.State == FPSBase.City.SiteState.Completed && h != null && h.playerBuilt && roof != null && roof.gameObject.activeSelf,
                $"the crew finishes it: walls and roof ({s.State}; {s.Status})");
            Check(h != null && h.Address.Length > 3 && s.Address == h.Address && FPSBase.City.House.All.Count == houses0 && !System.Linq.Enumerable.Contains(FPSBase.City.House.All, h),
                $"it has an address and isn't one of the customers' houses ({(h != null ? h.Address : "none")}, {FPSBase.City.House.All.Count} town houses)");
            // you can look at it
            var col = s.HouseObject.GetComponentInChildren<Collider>();
            var link = col != null ? col.GetComponent<FPSBase.City.HouseLink>() : null;
            Check(link != null && link.Prompt.Contains(s.Address), $"looking at it says whose it is ({(link != null ? link.Prompt : "nothing to look at")})");
            // the house stands on the slab
            float floor = s.HouseObject.transform.position.y;
            Check(Mathf.Abs(floor - s.FloorY) < 0.01f && s.Site.SurfaceY(s.Center) <= floor + 0.05f, $"the house stands on the slab (floor {floor - s.PadY:+0.00;-0.00} m from the pad, ground {s.Site.SurfaceY(s.Center) - s.PadY:+0.00;-0.00} m)");
            yield return ShotAt(eye, s.Center + Vector3.up * 2f, "Screenshots/house_built.png");
            // sell it
            float m1 = eco.Money;
            bool sold = s.SellHouse(out why);
            Check(sold && s.Sold && Mathf.Abs(eco.Money - m1 - plan.SalePrice) < 1f && s.Buyer.Length > 2 && h.Owner.Contains(s.Buyer.Split(' ')[0]),
                $"sold for ${eco.Money - m1:N0} to {s.Buyer} ({(sold ? h.Owner : why)})");
            Check(!s.SellHouse(out _), "it can't be sold twice");
            // saved and loaded back
            string addr = s.Address, buyer = s.Buyer;
            var ms = new MemoryStream();
            con.Write(new BinaryWriter(ms));
            ms.Position = 0;
            con.Read(new BinaryReader(ms));
            yield return null;
            var back = con.Sites.Count == 1 ? con.Sites[0] : null;
            Check(back != null && back.State == FPSBase.City.SiteState.Completed && back.Sold && back.Buyer == buyer && back.Address == addr && back.HouseObject != null && back.HouseHere != null,
                $"the sold house is saved and loaded back ({(back != null ? $"{back.State}, {back.Address}, {back.Buyer}" : "missing")})");
            // a friend's game: the sites merge by id (a copy that's behind catches up, one they gave up goes)
            if (back != null)
            {
                var ms2 = new MemoryStream();
                con.WriteNet(new BinaryWriter(ms2));
                ms2.Position = 0;
                con.ReadNet(new BinaryReader(ms2));
                yield return null;
                Check(con.Sites.Count == 1 && con.Sites[0] == back && back.Sold, $"a friend's copy of the same sites merges in without doubling them ({con.Sites.Count} site{(con.Sites.Count == 1 ? "" : "s")})");
            }
        }

        // a spike of dirt standing up for a moment while a machine digs (gone again by the time the digging stops):
        // the ground round the bucket looked at every frame
        bool watching; Transform watchTip; string watchPhase = "";
        float watchSpike, watchLoose; Vector3 watchAt; string watchWhen = "";
        IEnumerator SpikeWatch()
        {
            var site = DigSite.Instance;
            while (watching)
            {
                if (watchTip != null)
                {
                    float c = site.Cell, r2 = 2f * c;
                    Vector3 o = watchTip.position;
                    for (float x = -3.5f; x <= 3.5f; x += c)
                        for (float z = -3.5f; z <= 3.5f; z += c)
                        {
                            Vector3 p = new Vector3(o.x + x, 0f, o.z + z);
                            if (!site.Contains(p)) continue;
                            float hh = site.SurfaceY(p), nb = float.MinValue;
                            for (int a = 0; a < 8; a++) { float ang = a * Mathf.PI / 4f; nb = Mathf.Max(nb, site.SurfaceY(p + new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * r2)); }
                            if (hh - nb > watchSpike)
                            {
                                watchSpike = hh - nb; watchAt = p; watchLoose = hh - site.NativeY(p);
                                watchWhen = $"{watchPhase}, {Vector3.Distance(new Vector3(o.x, 0f, o.z), p):0.0} m from the teeth, the teeth {o.y - hh:0.00} m over it, {DirtGrains.Live} clods";
                            }
                        }
                }
                yield return null;
            }
        }

        /// <summary>The main menu's own machines at work (the 20 t digging, the dozer pushing dirt to it): the ground
        /// round them looked at every frame for a spike of dirt standing up.</summary>
        /// <summary>(the spike tests) the nearest rock and fallen tree to `p`.</summary>
        static string NearThings(Vector3 p)
        {
            Boulder br = null; float bd = 99f;
            foreach (var b in Boulder.All) if (b != null) { var q = b.transform.position; float d = Vector2.Distance(new Vector2(q.x, q.z), new Vector2(p.x, p.z)); if (d < bd) { bd = d; br = b; } }
            FPSBase.World.KnockTree tr = null; float td = 99f;
            foreach (var t in FPSBase.World.KnockTree.All) if (t != null) { var q = t.transform.position + t.transform.up * Mathf.Clamp(Vector3.Dot(p - t.transform.position, t.transform.up), 0f, t.height); float d = Vector2.Distance(new Vector2(q.x, q.z), new Vector2(p.x, p.z)); if (d < td) { td = d; tr = t; } }
            return (br != null ? $"nearest rock {bd:0.0} m (r {br.radius:0.00}{(br.embedded ? ", embedded" : "")}{(br.Bedded ? ", bedded" : "")}{(br.Held ? ", held" : "")})" : "no rocks") +
                   (tr != null ? $", nearest tree {td:0.0} m ({(tr.Down ? "down" : "standing")})" : "");
        }

        IEnumerator MenuLiveSpikeTests()
        {
            var site = DigSite.Instance;
            FPSBase.UI.MenuScene.Allow();
            FPSBase.UI.MenuScene.TestKeep = true;
            float t0 = Time.time;
            while (FPSBase.UI.MenuScene.LiveExcavator == null && Time.time - t0 < 10f) { FPSBase.UI.MenuScene.Want(true); yield return null; }
            var ex = FPSBase.UI.MenuScene.LiveExcavator; var dz = FPSBase.UI.MenuScene.LiveBulldozer;
            if (ex == null) { Check(false, "the main menu's machines start working behind it"); FPSBase.UI.MenuScene.TestKeep = false; FPSBase.UI.MenuScene.Want(false); yield break; }
            float worst = 0f; string worstAt = ""; int over = 0, frames = 0;
            float c = site.Cell, r2 = 2f * c;
            DigSite.WatchDrops = true; DigSite.BigDrop = 0f; DigSite.BigFrame = 0f;
            for (float t = 0f; t < 120f; t += Time.deltaTime)
            {
                FPSBase.UI.MenuScene.Want(true);
                yield return null;
                frames++;
                float frameWorst = 0f;
                foreach (var (o, who) in new[] { (ex.bucketTip.position, "the excavator's teeth"), (dz != null && dz.bladeEdge != null ? dz.bladeEdge.position : ex.bucketTip.position, "the dozer's blade") })
                    for (float x = -4f; x <= 4f; x += c)
                        for (float z = -4f; z <= 4f; z += c)
                        {
                            Vector3 p = new Vector3(o.x + x, 0f, o.z + z);
                            if (!site.Contains(p)) continue;
                            float hh = site.SurfaceY(p), nb = float.MinValue;
                            for (int a = 0; a < 8; a++) { float ang = a * Mathf.PI / 4f; nb = Mathf.Max(nb, site.SurfaceY(p + new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * r2)); }
                            frameWorst = Mathf.Max(frameWorst, hh - nb);
                            if (hh - nb > worst)
                            {
                                worst = hh - nb;
                                worstAt = $"{t:0.0} s in, {Vector3.Distance(new Vector3(o.x, 0f, o.z), p):0.0} m from {who}, loose {hh - site.NativeY(p):0.00} m, {hh - site.OriginalY(p):0.00} m over the ground it started as, {DirtGrains.Live} clods, excavator boom {ex.BoomAngle:0} stick {ex.StickAngle:0} swing {ex.SwingAngle:0}; {NearThings(p)}";
                            }
                        }
                if (frameWorst > 0.3f) over++;
                if (frames % 600 == 0) log.AppendLine($"INFO  menu live {t:0} s: tallest spike so far {worst:0.00} m ({worstAt})");
            }
            log.AppendLine($"INFO  menu live: tallest spike {worst:0.00} m ({worstAt}); {over} of {frames} frames had one over 30 cm");
            log.AppendLine($"INFO  menu live: the most dirt put into one square at once {DigSite.BigDrop:0.00} m deep, by {DigSite.BigDropWho}");
            log.AppendLine($"INFO  menu live: the most put into one square in one frame {DigSite.BigFrame:0.00} m deep, in {DigSite.BigFrameDrops} drops, the last by {DigSite.BigFrameWho}");
            DigSite.WatchDrops = false;
            Check(worst < 0.35f, $"the main menu's machines at work never stand the dirt up in a spike ({worst * 100f:0} cm tallest, {over} frames over 30 cm)");
            FPSBase.UI.MenuScene.TestKeep = false;
            FPSBase.UI.MenuScene.Want(false);
            yield return null;
        }

        /// <summary>The 20 t - 90 t excavators have a thumb (the 5 t and the 150 t shovel don't). Folded up, the bucket
        /// curls as far as ever; down, the thumb's tines and the bucket's teeth meet but don't pass; a rock between them
        /// is gripped, carried as the arm lifts and swings, and let go (it falls) when the thumb opens.</summary>
        IEnumerator ThumbTests()
        {
            var site = DigSite.Instance;
            var dealer = FindFirstObjectByType<VehicleDealer>();
            int k = 0;
            foreach (var l in dealer.listings)
            {
                if (l.prefab == null || l.prefab.GetComponent<ExcavatorLinkage>() == null) continue;
                var e = Instantiate(l.prefab, new Vector3(0f, -50f, 0f), Quaternion.identity).GetComponent<MiniExcavator>();
                if (e == null) continue;
                string n = e.displayName;
                bool should = n.Contains(" 20 t") || n.Contains(" 50 t") || n.Contains(" 70 t") || n.Contains(" 90 t");
                Check(e.HasThumb == should, $"{n}: {(should ? "has a thumb" : "has no thumb")}");
                if (!e.HasThumb) { Destroy(e.gameObject); yield return null; continue; }
                var rb = e.GetComponent<Rigidbody>();
                Vector3 at = new Vector3(-20f + k * 34f, 0f, 12f); at.y = site.SurfaceY(at);
                rb.isKinematic = true;
                e.transform.SetPositionAndRotation(at + Vector3.up * 4f * e.sizeScale, Quaternion.identity);
                e.fuel = e.fuelCapacity; e.bucketLoad = default;
                e.SetPose(10f, -80f, -20f, 0f); e.SetThumb(0f);
                Physics.SyncTransforms();
                for (int i = 0; i < 5; i++) yield return null;

                // folded up: the bucket curls all the way, as it always did
                for (float t = 0f; t < 5f && e.BucketAngle > e.bucketRange.x + 0.5f; t += Time.deltaTime) { e.TestControl(new MiniExcavator.Inputs { bucket = -1f }); yield return null; }
                Check(e.BucketAngle <= e.bucketRange.x + 0.5f, $"{n}: with the thumb folded up the bucket curls all the way ({e.BucketAngle:0} deg)");

                // thumb down and the bucket curled onto it: they meet, and don't pass
                e.TestControl(new MiniExcavator.Inputs()); e.SetPose(10f, -80f, -20f, 0f); yield return null;
                float minGap = 999f; bool pressed = false;
                for (float t = 0f; t < 5f; t += Time.deltaTime) { e.TestControl(new MiniExcavator.Inputs { bucket = -1f, blade = -1f }); yield return null; minGap = Mathf.Min(minGap, e.JawGap); pressed |= e.ThumbPressing; }
                log.AppendLine($"INFO  thumb {n}: reach {e.thumbReach:0.00} m, closed on the bucket: thumb {e.ThumbAngle:0} deg, bucket {e.BucketAngle:0} deg, {minGap:0.0} deg apart at the closest");
                Check(pressed && minGap > -1f && minGap < 12f, $"{n}: the thumb's tines and the bucket's teeth meet but don't pass ({minGap:0.0} deg apart at the closest)");

                // a rock between them: gripped
                e.TestControl(new MiniExcavator.Inputs());
                e.SetPose(10f, -80f, -20f, 0f); e.SetThumb(55f);
                Physics.SyncTransforms(); yield return null;
                Vector3 tipV = e.stickPivot.InverseTransformPoint(e.bucketTip.position) - e.bucketPivot.localPosition;
                float tipA = Mathf.Atan2(tipV.y, tipV.z) * Mathf.Rad2Deg; while (tipA < 90f) tipA += 360f; while (tipA >= 450f) tipA -= 360f;
                float jawA = 180f + e.thumbDroop + e.ThumbAngle;
                float mid = (tipA + jawA) * 0.5f * Mathf.Deg2Rad, rr = e.thumbReach * 0.7f;
                Vector3 rockAt = e.stickPivot.TransformPoint(e.bucketPivot.localPosition + new Vector3(0f, Mathf.Sin(mid) * rr, Mathf.Cos(mid) * rr));
                float rockR = Mathf.Clamp(rr * Mathf.Sin((tipA - jawA) * 0.25f * Mathf.Deg2Rad), 0.1f, e.ThumbMaxRock * 0.8f);
                var rock = Boulder.Spawn(rockAt, rockR, false);
                var rrb = rock.GetComponent<Rigidbody>(); rrb.isKinematic = true; // (held still till the jaws close on it)
                for (float t = 0f; t < 6f && !e.Gripping; t += Time.deltaTime) { e.TestControl(new MiniExcavator.Inputs { bucket = -1f, blade = -1f }); yield return null; }
                Check(e.GripRock == rock, $"{n}: a rock ({rockR:0.00} m) between the thumb and the bucket is gripped (thumb {e.ThumbAngle:0} deg, bucket {e.BucketAngle:0} deg, {(e.Gripping ? "holding something" : "holding nothing")})");
                if (e.GripRock == rock)
                {
                    float d0 = Vector3.Distance(rock.transform.position, e.bucketPivot.position);
                    Vector3 p0 = rock.transform.position;
                    float closedT = e.ThumbAngle, closedB = e.BucketAngle;
                    for (float t = 0f; t < 2f; t += Time.deltaTime) { e.TestControl(new MiniExcavator.Inputs { boom = 1f, swing = 1f, bucket = -1f, blade = -1f }); yield return null; }
                    float d1 = Vector3.Distance(rock.transform.position, e.bucketPivot.position), moved = Vector3.Distance(rock.transform.position, p0);
                    Check(e.Gripping && Mathf.Abs(d1 - d0) < 0.05f && moved > 0.8f, $"{n}: the gripped rock goes where the arm goes (moved {moved:0.0} m, {Mathf.Abs(d1 - d0) * 100f:0} cm off its place in the jaws)");
                    Check(e.ThumbAngle <= closedT + 0.5f && e.BucketAngle >= closedB - 0.5f, $"{n}: the jaws don't close through the rock they hold (thumb {closedT:0} -> {e.ThumbAngle:0}, bucket {closedB:0} -> {e.BucketAngle:0})");
                    for (float t = 0f; t < 0.6f; t += Time.deltaTime) { e.TestControl(new MiniExcavator.Inputs { blade = 1f }); yield return null; }
                    e.TestControl(new MiniExcavator.Inputs());
                    float y0 = rock.transform.position.y;
                    for (int i = 0; i < 50; i++) yield return new WaitForFixedUpdate();
                    Check(!e.Gripping && !rock.Held && rock.transform.position.y < y0 - 0.3f, $"{n}: opening the thumb lets the rock go, and it falls ({y0 - rock.transform.position.y:0.0} m)");
                }
                e.TestControl(null);
                if (rock != null) Destroy(rock.gameObject);
                Destroy(e.gameObject); k++;
                yield return null;
            }
        }

        /// <summary>Every excavator with its bucket pushed down into the dirt, then swung: it can't shove that much dirt
        /// sideways (it creeps), and no clods shoot off; lifted clear it swings at full speed.</summary>
        IEnumerator SwingDigTests()
        {
            var site = DigSite.Instance;
            var dealer = FindFirstObjectByType<VehicleDealer>();
            int k = 0;
            foreach (var l in dealer.listings)
            {
                if (l.prefab == null || l.prefab.GetComponent<ExcavatorLinkage>() == null) continue;
                var e = Instantiate(l.prefab, new Vector3(0f, -50f, 0f), Quaternion.identity).GetComponent<MiniExcavator>();
                if (e == null) continue;
                var rb = e.GetComponent<Rigidbody>();
                Vector3 at = new Vector3(-20f + k * 34f, 0f, -20f); at.y = site.SurfaceY(at);
                DirtGrains.ClearAll();
                rb.isKinematic = true;
                e.transform.SetPositionAndRotation(at + Vector3.up * 0.2f, Quaternion.identity);
                e.SetPose(10f, -70f, -40f, 0f);
                e.bucketLoad = default; e.fuel = e.fuelCapacity;
                Physics.SyncTransforms();
                yield return null;
                rb.isKinematic = false; rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero;
                for (int i = 0; i < 40; i++) yield return new WaitForFixedUpdate();
                // in the air: full speed
                e.SetPose(40f, -40f, -40f, 0f);
                for (int i = 0; i < 10; i++) yield return null;
                float s0 = e.SwingAngle;
                for (float t = 0f; t < 1f; t += Time.deltaTime) { e.TestControl(new MiniExcavator.Inputs { swing = 1f }); yield return null; }
                float freeRate = Mathf.Abs(Mathf.DeltaAngle(s0, e.SwingAngle));
                for (float t = 0f; t < 1f; t += Time.deltaTime) { e.TestControl(new MiniExcavator.Inputs { swing = -1f }); yield return null; }
                e.TestControl(new MiniExcavator.Inputs());
                e.SetPose(10f, -70f, -40f, e.SwingAngle);
                for (int i = 0; i < 10; i++) yield return null;
                // lowered down into the unbroken ground in a slot it cut for itself (the dirt where the steel goes is
                // dug out as it goes and thrown away), till the bucket's buried with solid walls either side of it
                // (the rams at full power: the slot's dug out for it, the dig's own power limit isn't what's tested here)
                bool plWas = MiniExcavator.PowerLimit; MiniExcavator.PowerLimit = false;
                for (float t = 0f; t < 8f && e.SideBuried() < 0.6f; t += Time.deltaTime)
                {
                    e.TestControl(new MiniExcavator.Inputs { boom = -1f, stick = -0.3f });
                    var pts = e.ShellWorld();
                    for (int i = 0; i < pts.Length; i += 2)
                        if (site.SurfaceY(pts[i]) > pts[i].y - 0.15f * e.sizeScale) site.Dig(pts[i] + Vector3.down * 0.15f * e.sizeScale, 0f, 10f);
                    e.bucketLoad = default;
                    yield return null;
                }
                MiniExcavator.PowerLimit = plWas;
                DirtGrains.ClearAll();
                log.AppendLine($"INFO    lowered in: bucket {e.DeepestInDirt():0.00} m in, {e.SideBuried(1f) * 100f:0}% walled the way it'll swing");
                e.TestControl(new MiniExcavator.Inputs());
                for (int i = 0; i < 20; i++) yield return null;
                float buried = e.SideBuried(), deep = e.DeepestInDirt();
                DirtGrains.ResetStats();
                s0 = e.SwingAngle;
                float held = 0f;
                for (float t = 0f; t < 3f; t += Time.deltaTime) { e.TestControl(new MiniExcavator.Inputs { swing = 1f }); yield return null; held = Mathf.Max(held, e.SwingHeld); }
                e.TestControl(null);
                for (int i = 0; i < 30; i++) yield return null;
                float swung = Mathf.Abs(Mathf.DeltaAngle(s0, e.SwingAngle));
                log.AppendLine($"INFO  swing dig {e.displayName}{(MiniExcavator.SwingResist ? "" : " (OLD: swings free in the dirt)")}: free {freeRate:0} deg/s; bucket {deep:0.00} m into the dirt ({buried * 100f:0}% of its steel), swung {swung:0.0} deg in 3 s (held back {held * 100f:0}%); clods up to {DirtGrains.MostLive}, fastest across {DirtGrains.MaxSide:0.0} m/s ({DirtGrains.MaxSideWhat}), up {DirtGrains.MaxUp:0.0} m/s");
                Check(freeRate > 15f, $"{e.displayName}: lifted clear, it swings at full speed ({freeRate:0} deg/s)");
                Check(!MiniExcavator.SwingResist || buried < 0.5f || swung < freeRate * 3f * 0.45f, $"{e.displayName}: with the bucket down in the dirt ({buried * 100f:0}% of it) the swing can't shove it sideways, it only creeps ({swung:0.0} deg in 3 s, {freeRate * 3f:0} in the air)");
                Check(DirtGrains.MaxSide < 7f, $"{e.displayName}: swinging in the dirt doesn't shoot clods out ({DirtGrains.MaxSide:0.0} m/s fastest)");
                e.bucketLoad = default;
                Destroy(e.gameObject); k++;
                yield return null;
            }
            DirtGrains.ClearAll();
        }

        /// <summary>
        /// Grain dirt (Nakusp Logging's grains, -graindirt): the 20 t excavator digs a bucketful out of the ground as grains,
        /// carries them, swings and tips them out; they pour into a heap that turns back into ground, and no dirt or gold is lost.
        /// </summary>
        bool grainPerf;
        // (grainperf) where a frame's time goes with this many grains: the solver on the graphics card (waited for), drawing them, catching them
        string GrainCost(FPSBase.Grains.GrainSim sim)
        {
            float solve = sim.Bench(20);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 20; i++) sim.DrawNow();
            float draw = (float)sw.Elapsed.TotalMilliseconds / 20f;
            return $"{sim.AliveCount} grains ({sim.AwakeCount} awake, {sim.HighWater} slots): the solver {solve:0.00} ms a physics step (x50 a second = {solve * 50f / 10f:0.0}% of the card's time), drawing {draw:0.00} ms a frame (CPU)";
        }
        float grainDigCut = 1.1f;
        // (Nov 29 2026, "the bucket curl is too weak. i can stick my bucket down in the dirt but am unable to curl inwards before i lift so i
        // loose most of my bucket full of dirt") the bucket pushed straight down into the dirt with the boom, then curled in on its own:
        // it comes round about as quick as in the air, and comes up full
        // (Nov 29 2026, "when dumping with any truck the tailgate doesn't follow gravity if its unlatched it should swing like a real loose
        // tailgate slowly open") every dump truck: the box tipped, an unlatched gate swings out to hang plumb, slowly, and a latched one stays shut
        static string NearOther(System.Collections.Generic.List<System.Collections.Generic.List<Vector3>> roads, System.Collections.Generic.List<Vector3> self, Vector3 p)
        {
            float bd = float.MaxValue; Vector3 bq = p;
            foreach (var r in roads) { if (r == self) continue; foreach (var q in r) { float d = new Vector2(q.x - p.x, q.z - p.z).magnitude; if (d < bd) { bd = d; bq = q; } } }
            return bd < 20f ? $"another road {bd:0.0} m off at {bq.y:0.00} high" : "no other road near";
        }

        // (Nov 29 2026, "account for speed when hitting trees ... from a dead stop and just accelerate into it obviously i wont knock it down with
        // the 10 ton dump truck but if i crash at speed into it it should get knocked over and throw me off course")
        IEnumerator TreeHitTests()
        {
            var site = DigSite.Instance;
            var dealer = FindFirstObjectByType<VehicleDealer>();
            GameObject prefab = null;
            foreach (var l in dealer.listings) if (l.prefab != null && l.name == "Dump Truck 10 t") prefab = l.prefab;
            if (prefab == null) { Check(false, "the 10 t dump truck to drive"); yield break; }
            for (int run = 0; run < 2; run++)
            {
                float back = run == 0 ? 1.2f : 30f;
                Vector3 foot = new Vector3(40f, 0f, -70f); foot.y = site.SurfaceY(foot);
                foreach (var o in new System.Collections.Generic.List<FPSBase.World.KnockTree>(FPSBase.World.KnockTree.All)) if (o != null && (o.Base - foot).sqrMagnitude < 40f * 40f) Destroy(o.gameObject);
                var tree = FPSBase.World.KnockTree.Make(foot, true, 1f, 4242 + run, 0f);
                FPSBase.World.KnockTree.RebuildTiles();
                // (its front bumper `back` metres short of the trunk)
                var t = Instantiate(prefab, foot + Vector3.back * 40f + Vector3.up * 30f, Quaternion.identity).GetComponent<DumpPickup>();
                Physics.SyncTransforms();
                float nose = 0f;
                foreach (var c in t.GetComponentsInChildren<Collider>()) if (!c.isTrigger && !(c is WheelCollider)) nose = Mathf.Max(nose, c.bounds.max.z - t.transform.position.z);
                Vector3 start = foot + Vector3.back * (back + nose + 0.35f); start.y = site.SurfaceY(start) + 0.8f;
                t.transform.position = start; t.GetComponent<Rigidbody>().position = start;
                var rb = t.GetComponent<Rigidbody>();
                for (int i = 0; i < 20; i++) yield return new WaitForFixedUpdate();
                float vmax = 0f, vAtHit = 0f; Vector3 dirAtHit = Vector3.forward; bool hit = false;
                for (float s = 0f; s < (run == 0 ? 5f : 9f); s += Time.fixedDeltaTime)
                {
                    t.TestDrive(1f);
                    yield return new WaitForFixedUpdate();
                    if (tree == null) break;
                    Vector3 v = rb.linearVelocity; v.y = 0f; vmax = Mathf.Max(vmax, v.magnitude);
                    if (!hit && (t.transform.position - foot).magnitude < 6f) { hit = true; vAtHit = v.magnitude; dirAtHit = v.normalized; }
                    if (tree.Down && s > 1f && run == 1) { for (int k = 0; k < 15; k++) { t.TestDrive(1f); yield return new WaitForFixedUpdate(); } break; }
                }
                t.TestDrive(0f);
                Vector3 vNow = rb.linearVelocity; vNow.y = 0f;
                float turned = Vector3.Angle(dirAtHit, t.transform.forward);
                log.AppendLine($"INFO  run {run}: from {back:0.0} m back, up to {vmax * 3.6f:0} km/h ({vAtHit * 3.6f:0} at the tree); the hit brought {FPSBase.World.KnockTree.LastHitEnergy / 1000f:0.0} kJ, the roots take {FPSBase.World.KnockTree.LastHitNeeded / 1000f:0.0} kJ; tree {(tree.Down ? "down" : $"standing, leaning {tree.Lean:0.0} deg")}; the truck now {vNow.magnitude * 3.6f:0} km/h, turned {turned:0.0} deg");
                if (run == 0) Check(!tree.Down, $"driven into a tree from a standstill, the 10 t truck doesn't push it over (leans {tree.Lean:0.0} deg)");
                else
                {
                    Check(tree.Down, $"crashed into it at {vAtHit * 3.6f:0} km/h, it goes over");
                    Check(vNow.magnitude > 1f, $"and the truck goes on through, slowed ({vNow.magnitude * 3.6f:0} km/h after)");
                }
                Destroy(t.gameObject);
                if (tree != null) Destroy(tree.gameObject);
                for (int i = 0; i < 10; i++) yield return null;
            }
        }

        /// <summary>(Nov 29 2026) The water truck: its hose in another's hatch sucks the water across, pumps it back out, the reel takes it back in.</summary>
        IEnumerator WaterTruckTests()
        {
            var dealer = FindFirstObjectByType<VehicleDealer>();
            GameObject prefab = null;
            foreach (var l in dealer.listings) if (l.prefab != null && l.prefab.GetComponent<WaterTruck>() != null) prefab = l.prefab;
            if (prefab == null) { Check(false, "a water truck at the dealer"); yield break; }
            var spec = prefab.GetComponent<WaterTruck>();
            int wheels = spec.wheels.Length, duals = 0;
            foreach (var wv in spec.wheelVisuals) if (wv != null && wv.GetComponentsInChildren<MeshRenderer>().Length > 0 && wv.name.Length > 0) duals += wv.GetComponentInChildren<MeshFilter>() != null && wv.GetComponentInChildren<MeshFilter>().sharedMesh != null && wv.GetComponentInChildren<MeshFilter>().sharedMesh.name.Contains("Dual") ? 1 : 0;
            log.AppendLine($"INFO  water truck: {spec.GetComponent<Rigidbody>().mass:0} kg empty, a {spec.tankCapacity * 1000f:0} L tank, {wheels} wheels ({duals} on duals), {spec.hoseLength:0} m of hose, pump {spec.pumpRate * 1000f:0} L/s");
            Check(spec.tankCapacity > 7f && spec.tankCapacity < 8f && wheels == 4, $"a 2,000 gal water truck on two axles ({spec.tankCapacity * 1000f:0} L, {wheels} wheels)");
            Check(spec.panel != null && spec.panel.GetComponent<WaterPanel>() != null && spec.panel.localPosition.z < 0f && spec.panel.localPosition.x > 0f, "with its pump panel at the back on the kerb side");
            var a = Instantiate(prefab, new Vector3(40f, 0f, 40f), Quaternion.identity).GetComponent<WaterTruck>();
            var b = Instantiate(prefab, new Vector3(46f, 0f, 40f), Quaternion.identity).GetComponent<WaterTruck>();
            foreach (var w in new[] { a, b })
            {
                var r = w.GetComponent<Rigidbody>(); r.isKinematic = true;
                Vector3 p = w.transform.position; p.y = FPSBase.World.WorldGen.GroundY(p.x, p.z) + 1.3f; w.transform.position = p;
            }
            for (int i = 0; i < 5; i++) yield return null;
            a.SetWater(5f); b.SetWater(0f);
            float m0 = a.GetComponent<Rigidbody>().mass;
            var opts = new System.Collections.Generic.List<InteractOption>();
            a.PanelOptions(opts);
            bool hasFill = false, hasOut = false, hasFree = false, hasRetract = false;
            foreach (var o in opts) { hasFill |= o.label.Contains("suck"); hasOut |= o.label.Contains("pump water out"); hasFree |= o.label.Contains("free-wheel"); hasRetract |= o.label.Contains("retract"); }
            Check(hasFill && hasOut && hasFree && hasRetract, $"the panel: pump in, pump out, free-wheel and retract the reel ({opts.Count} options)");
            // b's hose put in a's hatch, b sucks it across
            b.SetReel(WaterTruck.Reel.FreeWheel);
            b.TestPutHose(a.hatch.position + Vector3.up * 0.2f);
            b.SetPump(WaterTruck.Pump.Fill);
            for (float s = 0f; s < 8f; s += Time.deltaTime) yield return null;
            b.SetPump(WaterTruck.Pump.Off);
            log.AppendLine($"INFO  sucked across: {b.Water * 1000f:0} L in the empty truck, {a.Water * 1000f:0} L left in the full one, the hose {b.PaidOut:0.0} m out ({b.PumpWhy})");
            Check(b.Water > 0.12f && Mathf.Abs(a.Water + b.Water - 5f) < 0.01f, $"its hose in the other's hatch, the pump sucks the water across ({b.Water * 1000f:0} L in 8 s, none lost)");
            Check(a.GetComponent<Rigidbody>().mass < m0 - 100f, $"and the truck it came out of is lighter ({m0:0} to {a.GetComponent<Rigidbody>().mass:0} kg)");
            float bw = b.Water;
            b.SetPump(WaterTruck.Pump.Discharge);
            for (float s = 0f; s < 3f; s += Time.deltaTime) yield return null;
            b.SetPump(WaterTruck.Pump.Off);
            Check(a.Water > 5f - bw + 0.05f, $"pumped out, it goes back in ({a.Water * 1000f:0} L in the other truck again)");
            b.SetReel(WaterTruck.Reel.Retract);
            float t0 = Time.time;
            for (float s = 0f; s < 20f && b.HoseState != WaterTruck.Hose.Stowed; s += Time.deltaTime) yield return null;
            Check(b.HoseState == WaterTruck.Hose.Stowed, $"retract: the reel winds the hose back in ({Time.time - t0:0.0} s)");
            Destroy(a.gameObject); Destroy(b.gameObject);
        }

        /// <summary>(Nov 29 2026, "the water truck doesnt pull water from its source where the hose is. if its a small pond you should see it go
        /// down noticeably") On a generated map: the hose put in a pond (a creek's end, or the stillest water near one), the pump sucks, the
        /// water round the hose goes down and the tank fills by what went.</summary>
        IEnumerator PumpPondTests()
        {
            var ms = FPSBase.World.MapSettings.Default; ms.seed = 4242; ms.hills = 0.7f; ms.cliffs = 0.4f; ms.mountains = 0.8f; ms.rivers = 3;
            FPSBase.World.WorldGen.Generate(ms);
            yield return null;
            var cam = Camera.main != null ? Camera.main : TuftRenderer.ActiveCamera();
            var player = cam != null ? cam.GetComponentInParent<FPSBase.Player.SourceMovement>() : null;
            if (player != null) { player.enabled = false; var pl = player.GetComponent<FPSBase.Player.PlayerLook>(); if (pl != null) pl.enabled = false; }
            var vcam = cam != null ? cam.GetComponent<VehicleCamera>() : null; if (vcam != null) vcam.enabled = false;
            // a small still pond: along the creeks (their ends in hollows first), the window put there and run, the first still water that's a
            // body of its own under 600 m²
            var gb = FPSBase.World.WorldGen.Bounds;
            Vector3 pond = Vector3.zero, hoseAt = Vector3.zero; bool found = false; float pondArea = 0f; int tries = 0;
            var cands = new System.Collections.Generic.List<Vector3>();
            foreach (var rv in FPSBase.World.WorldGen.Rivers) if (rv.creek) cands.Add(rv.path[rv.path.Count - 1]);
            foreach (var rv in FPSBase.World.WorldGen.Rivers) if (rv.creek) for (int j = 10; j < rv.path.Count - 5; j += 25) cands.Add(rv.path[j]);
            foreach (var c0 in cands)
            {
                if (found || tries >= 8) break;
                var q0 = c0;
                if (q0.x < gb.xMin + 80f || q0.x > gb.xMax - 80f || q0.z < gb.yMin + 80f || q0.z > gb.yMax - 80f) continue;
                tries++;
                q0.y = FPSBase.World.WorldGen.GroundY(q0.x, q0.z);
                for (int i = 0; i < 40; i++)
                {
                    if (cam != null) cam.transform.SetPositionAndRotation(q0 + new Vector3(0f, 6f, -10f), Quaternion.LookRotation(new Vector3(0f, -6f, 10f)));
                    FPSBase.World.CountryGround.Step(q0);
                    yield return null;
                }
                FPSBase.World.RiverWater.Place(q0);
                FPSBase.World.RiverWater.Run(60f);
                for (float dz = -14f; dz <= 14f && !found; dz += 2f) for (float dx = -14f; dx <= 14f && !found; dx += 2f)
                    {
                        Vector3 q = q0 + new Vector3(dx, 0f, dz);
                        if (!FPSBase.World.RiverWater.DepthAt(q, out float d, out float tp) || d < 0.2f) continue;
                        float area = FPSBase.World.RiverWater.PoolAt(q, 40000, out float fast);
                        if ((area >= 0f && area < 15f) || FPSBase.World.RiverWater.FlowAt(q).magnitude > 0.15f) continue;
                        pond = q0; hoseAt = new Vector3(q.x, tp - d, q.z); pondArea = area; found = true;
                    }
            }
            Check(found, $"still water by a creek ({tries} places looked at)");
            if (!found) yield break;
            float vol0 = FPSBase.World.RiverWater.VolumeNear(hoseAt, 12f);
            FPSBase.World.RiverWater.DepthAt(hoseAt, out float dep0, out float top0);
            log.AppendLine($"INFO  pond at {hoseAt}: {pondArea:0} m² of still water, {dep0:0.00} m deep at the hose, {vol0:0.0} m³ of water within 12 m");
            Check(dep0 > 0.15f, $"the pond's got water in it ({dep0:0.00} m deep)");
            var dealer = FindFirstObjectByType<VehicleDealer>();
            GameObject prefab = null;
            foreach (var l in dealer.listings) if (l.prefab != null && l.prefab.GetComponent<WaterTruck>() != null) prefab = l.prefab;
            // the truck parked on dry ground a few metres off
            Vector3 park = hoseAt;
            for (float r = 4f; r < 40f; r += 1f)
            {
                bool ok = false;
                for (int k = 0; k < 16 && !ok; k++)
                {
                    Vector3 q = hoseAt + new Vector3(Mathf.Cos(k * 0.39f), 0f, Mathf.Sin(k * 0.39f)) * r;
                    if (FPSBase.World.WorldGen.WaterEdge(q.x, q.z) > 3f && FPSBase.World.WorldGen.Slope(q.x, q.z) < 0.2f) { park = q; ok = true; }
                }
                if (ok) break;
            }
            park.y = FPSBase.World.WorldGen.GroundY(park.x, park.z) + 1.3f;
            var w = Instantiate(prefab, park, Quaternion.LookRotation(Vector3.ProjectOnPlane(park - hoseAt, Vector3.up).normalized)).GetComponent<WaterTruck>();
            w.GetComponent<Rigidbody>().isKinematic = true;
            for (int i = 0; i < 5; i++) yield return null;
            w.SetWater(0f);
            w.SetReel(WaterTruck.Reel.FreeWheel);
            w.TestPutHose(hoseAt + Vector3.up * 0.1f);
            w.SetPump(WaterTruck.Pump.Fill);
            float t0 = Time.time;
            bool swirled = false;
            for (float s = 0f; s < 30f; s += Time.deltaTime)
            {
                swirled |= w.Swirling;
                if (cam != null) cam.transform.SetPositionAndRotation(hoseAt + new Vector3(0f, 6f, -10f), Quaternion.LookRotation(new Vector3(0f, -6f, 10f)));
                yield return null;
            }
            w.SetPump(WaterTruck.Pump.Off);
            for (int i = 0; i < 10; i++) yield return null;
            float vol1 = FPSBase.World.RiverWater.VolumeNear(hoseAt, 12f);
            FPSBase.World.RiverWater.DepthAt(hoseAt, out float dep1, out float top1);
            log.AppendLine($"INFO  pumped {Time.time - t0:0} s: {w.Water * 1000f:0} L in the tank ({w.PumpWhy}); the water at the hose {top0:0.000} -> {top1:0.000} m, {vol0:0.00} -> {vol1:0.00} m³ within 12 m");
            Check(w.Water > 0.3f, $"the hose in the pond, the pump fills the tank ({w.Water * 1000f:0} L in 30 s)");
            Check(swirled, "the water's seen swirling down into the hose end as it sucks");
            if (pondArea > 0f)
            {
                float want = w.Water / pondArea;
                Check(top1 < top0 - want * 0.5f, $"and the pond goes down ({(top0 - top1) * 100f:0.0} cm; {w.Water * 1000f:0} L out of {pondArea:0} m² is {want * 100f:0.0} cm)");
            }
            else Check(top1 < top0 - 0.005f, $"and the water's drawn down round the hose ({(top0 - top1) * 100f:0.0} cm, in a big body of water)");
            Check(vol0 - vol1 > w.Water * 0.5f, $"by about what went in the tank ({vol0 - vol1:0.00} m³ less water round it, {w.Water:0.00} m³ in the tank)");
            Destroy(w.gameObject);
        }

        /// <summary>A stretch of creek on a generated map with water running in it, the water's window put round it: where, which way it
        /// runs, and the dig ground there. (null site: none found.)</summary>
        IEnumerator CreekSpot(System.Action<Vector3, Vector3, DigSite> found, int skip = 0)
        {
            var ms = FPSBase.World.MapSettings.Default; ms.seed = 4242; ms.hills = 0.7f; ms.cliffs = 0.4f; ms.mountains = 0.8f; ms.rivers = 3;
            FPSBase.World.WorldGen.Generate(ms);
            yield return null;
            var cam = Camera.main != null ? Camera.main : TuftRenderer.ActiveCamera();
            var player = cam != null ? cam.GetComponentInParent<FPSBase.Player.SourceMovement>() : null;
            if (player != null) { player.enabled = false; var pl = player.GetComponent<FPSBase.Player.PlayerLook>(); if (pl != null) pl.enabled = false; }
            var vcam = cam != null ? cam.GetComponent<VehicleCamera>() : null; if (vcam != null) vcam.enabled = false;
            var gb = FPSBase.World.WorldGen.Bounds;
            int tries = 0;
            foreach (var rv in FPSBase.World.WorldGen.Rivers)
            {
                if (!rv.creek) continue;
                for (int j = 3; j < rv.path.Count - 3; j += 2)
                {
                    var q = rv.path[j];
                    if (q.x < gb.xMin + 90f || q.x > gb.xMax - 90f || q.z < gb.yMin + 90f || q.z > gb.yMax - 90f) continue;
                    if (FPSBase.World.WorldGen.Protected(q.x, q.z) > 0.01f || Mathf.Abs(q.x - FPSBase.World.WorldGen.HighwayX(q.z)) < 60f) continue;
                    float fall = rv.path[j - 2].y - rv.path[j + 2].y, run = Vector3.Distance(rv.path[j - 2], rv.path[j + 2]);
                    if (fall < 0.02f || fall > run * 0.12f) continue; // (running, not a waterfall)
                    if (skip-- > 0) continue;
                    if (++tries > 6) break;
                    Vector3 dir = rv.path[j + 1] - rv.path[j - 1]; dir.y = 0f; dir.Normalize();
                    q.y = FPSBase.World.WorldGen.GroundY(q.x, q.z);
                    for (int i = 0; i < 60; i++)
                    {
                        if (cam != null) cam.transform.SetPositionAndRotation(q + new Vector3(0f, 8f, -12f), Quaternion.LookRotation(new Vector3(0f, -8f, 12f)));
                        FPSBase.World.CountryGround.Step(q);
                        yield return null;
                    }
                    FPSBase.World.RiverWater.Place(q);
                    FPSBase.World.RiverWater.Run(45f);
                    var site = DigSite.At(q);
                    if (site == null || !site.Contains(q)) { log.AppendLine($"INFO  (looked at {q}: no dig ground there: {(site == null ? "none" : site.name)})"); continue; }
                    // (the deepest of the bed across it there)
                    Vector3 side = new Vector3(dir.z, 0f, -dir.x), best = q; float bd = 0f;
                    for (float o = -6f; o <= 6f; o += 0.5f) { Vector3 c = q + side * o; if (FPSBase.World.RiverWater.DepthAt(c, out float d, out _) && d > bd) { bd = d; best = c; } }
                    log.AppendLine($"INFO  (looked at {q}: {bd:0.00} m of water, {FPSBase.World.RiverWater.FlowAt(best).magnitude:0.00} m/s, fall {fall:0.00} m)");
                    if (bd < 0.05f || FPSBase.World.RiverWater.FlowAt(best).magnitude < 0.1f) continue;
                    best.y = site.SurfaceY(best);
                    log.AppendLine($"INFO  creek at {best}: {bd:0.00} m deep, running {FPSBase.World.RiverWater.FlowAt(best).magnitude:0.00} m/s, the bed falling {fall:0.00} m over {run:0} m");
                    found(best, dir, site);
                    yield break;
                }
                if (tries > 6) break;
            }
            { int nc = 0, np = 0; float f0 = 0f; foreach (var rv in FPSBase.World.WorldGen.Rivers) if (rv.creek) { nc++; np += rv.path.Count; if (rv.path.Count > 30) f0 = rv.path[8].y - rv.path[20].y; } log.AppendLine($"INFO  (no creek spot: {tries} looked at; {nc} creeks, {np} points, a 12-point fall {f0:0.00} m, bounds {gb})"); }
            found(Vector3.zero, Vector3.forward, null);
        }

        /// <summary>Fill across a creek at `p`: `alongHalf` m either way along it, out to the banks, up to `topY`, of dirt with this share of gravel.</summary>
        IEnumerator FillAcross(DigSite site, Vector3 p, Vector3 dir, float alongHalf, float topY, float gravelF)
        {
            Vector3 side = new Vector3(dir.z, 0f, -dir.x);
            for (int pass = 0; pass < 4; pass++)
            {
                for (float a = -alongHalf; a <= alongHalf + 0.01f; a += 0.5f)
                    foreach (int sd in new[] { -1, 1 })
                        for (float o = sd > 0 ? 0f : 0.5f; o < 16f; o += 0.5f)
                        {
                            Vector3 c = p + dir * a + side * (sd * o);
                            if (!site.Contains(c)) break;
                            float need = topY - site.SurfaceY(c);
                            if (need <= 0.01f) { if (o > 1f) break; continue; }
                            site.Deposit(c, MaterialLoad.Mix(need * 0.25f, 0f, 0f, gravelF, 0f), 0.35f);
                        }
                for (int i = 0; i < 12; i++) yield return null;
            }
        }

        /// <summary>(Nov 29 2026, "add working culverts so i can build roads across the water") Four pipe sections laid end to end in a creek
        /// bed and a road filled over the middle: with the pipes stopped the water backs up behind the fill; with them running it goes
        /// through; an end buried, it stops.</summary>
        IEnumerator CulvertTests()
        {
            Vector3 p = Vector3.zero, dir = Vector3.forward; DigSite site = null;
            yield return CreekSpot((a, b, c) => { p = a; dir = b; site = c; });
            Check(site != null, "a creek with water running in it");
            if (site == null) yield break;
            var yard = FPSBase.City.BlockYard.Instance;
            int kind = -1;
            for (int k = 0; k < FPSBase.City.ConcreteBlock.Kinds.Length; k++) if (FPSBase.City.ConcreteBlock.Kinds[k].pipe > 0.8f) kind = k;
            Check(yard != null && kind >= 0 && yard.prefabs.Length > kind && yard.prefabs[kind] != null, "the block yard sells culvert pipe");
            if (yard == null || kind < 0) yield break;
            var kd = FPSBase.City.ConcreteBlock.Kinds[kind];
            FPSBase.World.RiverWater.DepthAt(p, out float dep0, out float top0);
            var pipes = new System.Collections.Generic.List<FPSBase.City.ConcreteBlock>();
            for (int s = 0; s < 4; s++)
            {
                Vector3 c = p + dir * ((s - 1.5f) * kd.size.z);
                c.y = site.SurfaceY(c) + 0.01f;
                var b = FPSBase.City.BlockYard.Spawn(kind, c, Quaternion.LookRotation(dir));
                b.RestoreSetDown();
                pipes.Add(b);
            }
            for (int i = 0; i < 5; i++) yield return null;
            FPSBase.City.Culvert.Refresh(true);
            var run = FPSBase.City.Culvert.RunOf(pipes[0]);
            Check(FPSBase.City.Culvert.Count == 1 && run != null && run.sections == 4, $"four sections laid end to end are one culvert ({FPSBase.City.Culvert.Count} culverts, {(run != null ? run.sections : 0)} sections, {(run != null ? Vector3.Distance(run.a, run.b) : 0f):0.0} m)");
            if (run == null) yield break;
            // the road: filled across over the middle of it, the ends left clear
            float roadY = Mathf.Max(top0 + 0.9f, p.y + kd.size.y + 0.45f);
            yield return FillAcross(site, p, dir, 1.5f, roadY, 0.4f);
            float cover = site.SurfaceY(p) - (pipes[1].transform.position.y + kd.size.y);
            Check(cover > 0.2f, $"the road's filled over the pipe ({cover:0.00} m of cover)");
            // (just above the fill, where the water pools behind it, and below it)
            Vector3 up = p - dir * 4f, down = p + dir * 9f;
            float Top(Vector3 q) { FPSBase.World.RiverWater.DepthAt(q, out _, out float t); return t; }
            float Depth(Vector3 q) { FPSBase.World.RiverWater.DepthAt(q, out float d, out _); return d; }
            float up0 = Top(up), dn0 = Depth(down);
            // (gravel in the fill, so it's the pipes being looked at here, not the washing)
            FPSBase.World.RiverWater.CulvertsOn = false;
            FPSBase.World.RiverWater.Run(40f);
            for (int i = 0; i < 3; i++) yield return null;
            float upA = Top(up), dnA = Depth(down), overA = Depth(p);
            log.AppendLine($"INFO  pipes stopped, 40 s: the water above the road {up0:0.00} -> {upA:0.00} m, below it {dn0:0.00} -> {dnA:0.00} m deep, {overA:0.00} m over the road");
            Check(upA > up0 + 0.15f && dnA < dn0 * 0.5f + 0.01f, $"with the pipes stopped the creek backs up behind the road ({upA - up0:0.00} m higher) and runs dry below it ({dnA:0.00} m deep)");
            FPSBase.World.RiverWater.CulvertsOn = true;
            FPSBase.World.RiverWater.Run(40f);
            for (int i = 0; i < 3; i++) yield return null;
            FPSBase.City.Culvert.Refresh(true);
            float upB = Top(up), dnB = Depth(down), q = FPSBase.World.RiverWater.CulvertFlow;
            log.AppendLine($"INFO  pipes running, 40 s: {q * 1000f:0} L/s through; the water above the road {upB:0.00} m, below it {dnB:0.00} m deep, {Depth(p):0.00} m over the road; \"{pipes[0].Prompt}\"");
            Check(q > 0.01f, $"the water runs through the culvert ({q * 1000f:0} L/s)");
            Check(upB < upA - 0.05f || dnB > dnA + 0.03f, $"and the creek's let through: {upA - upB:0.00} m lower above the road, {dnB - dnA:0.00} m deeper below it");
            Check(Depth(p) < 0.03f, $"the road's dry on top ({Depth(p):0.00} m of water over it)");
            // an end buried: nothing goes through
            Vector3 mouth = run.a + run.outA * 0.75f;
            for (int k = 0; k < 3; k++)
            {
                for (float dz = -1.5f; dz <= 1.5f; dz += 0.5f) for (float dx = -1.5f; dx <= 1.5f; dx += 0.5f)
                    {
                        Vector3 c = mouth + new Vector3(dx, 0f, dz);
                        float need = run.a.y + kd.size.y - site.SurfaceY(c);
                        if (need > 0f) site.Deposit(c, MaterialLoad.Mix(need * 0.25f, 0f, 0f, 0.4f, 0f), 0.35f);
                    }
                for (int i = 0; i < 10; i++) yield return null;
            }
            FPSBase.World.RiverWater.Run(8f);
            for (int i = 0; i < 3; i++) yield return null;
            FPSBase.City.Culvert.Refresh(true);
            float qBuried = FPSBase.World.RiverWater.CulvertFlow;
            log.AppendLine($"INFO  the top end buried: {qBuried * 1000f:0} L/s; \"{pipes[0].Prompt}\"");
            Check(qBuried < q * 0.3f && pipes[0].Prompt.Contains("buried"), $"an end buried, it stops and says so ({qBuried * 1000f:0} L/s)");
            foreach (var b in pipes) if (b != null) Destroy(b.gameObject);
        }

        /// <summary>(Nov 29 2026, "make it so that water can erode a dirt dam unless you have gravel mixed into it") A low dam across a creek,
        /// the water running over it: with gravel in it, it holds; of plain dirt, the water cuts it down.</summary>
        IEnumerator ErodeTests()
        {
            Vector3 p = Vector3.zero, dir = Vector3.forward; DigSite site = null;
            yield return CreekSpot((a, b, c) => { p = a; dir = b; site = c; }, 4);
            Check(site != null, "a creek with water running in it");
            if (site == null) yield break;
            FPSBase.World.RiverWater.DepthAt(p, out float dep0, out float top0);
            float bed = site.SurfaceY(p);
            Vector3 sideE = new Vector3(dir.z, 0f, -dir.x);
            // (the dam's ground, square by square, to see where it's cut)
            var grid = new System.Collections.Generic.List<Vector3>();
            for (float a = -2.5f; a <= 2.5f; a += 0.5f) for (float o = -5f; o <= 5f; o += 0.5f) grid.Add(p + dir * a + sideE * o);
            for (int pass = 0; pass < 2; pass++)
            {
                float gravel = pass == 0 ? 0.35f : 0f;
                yield return FillAcross(site, p, dir, 1f, top0 + 0.4f, gravel);
                float crest0 = site.SurfaceY(p), w0 = FPSBase.World.RiverWater.Washed, over = 0f, fastest = 0f;
                var was = new float[grid.Count];
                for (int i = 0; i < grid.Count; i++) was[i] = site.SurfaceY(grid[i]);
                for (int k = 0; k < 10; k++)
                {
                    FPSBase.World.RiverWater.Run(12f);
                    for (int i = 0; i < 4; i++) yield return null;
                    if (FPSBase.World.RiverWater.DepthAt(p, out float d, out _)) over = Mathf.Max(over, d);
                    foreach (var q in grid) if (FPSBase.World.RiverWater.DepthAt(q, out float dq, out _) && dq > 0.03f) fastest = Mathf.Max(fastest, FPSBase.World.RiverWater.FlowAt(q).magnitude);
                }
                float crest1 = site.SurfaceY(p), washed = FPSBase.World.RiverWater.Washed - w0;
                // (the deepest the water cut into it anywhere, and the lowest its crest got across the creek)
                Vector3 side = sideE; float low = crest1, cut = 0f;
                for (float o = -3f; o <= 3f; o += 0.5f) low = Mathf.Min(low, site.SurfaceY(p + side * o));
                for (int i = 0; i < grid.Count; i++) cut = Mathf.Max(cut, was[i] - site.SurfaceY(grid[i]));
                log.AppendLine($"INFO  a dam {crest0 - bed:0.00} m high of dirt with {gravel * 100f:0} % gravel, 2 min of the creek: water up to {over:0.00} m over it, {fastest:0.0} m/s at the fastest on it; the crest {crest0 - bed:0.00} -> {crest1 - bed:0.00} m (lowest {low - bed:0.00}), cut {cut:0.00} m at the deepest; {washed:0.00} m³ washed off ({FPSBase.World.RiverWater.Settled:0.00} settled further down, {FPSBase.World.RiverWater.WashedAway:0.00} gone down the creek)");
                if (pass == 0)
                {
                    Check(over > 0.02f, $"the creek runs over the dam ({over:0.00} m deep over the crest)");
                    Check(cut < 0.06f && washed < 0.05f, $"a dam with gravel mixed in holds ({cut * 100f:0} cm cut at the deepest, {washed:0.00} m³ washed)");
                    site.Wash(p, 18f, 5f); // (taken away again)
                    for (int i = 0; i < 20; i++) yield return null;
                    FPSBase.World.RiverWater.Run(30f);
                }
                else
                {
                    Check(cut > 0.15f && washed > 0.2f, $"a dam of plain dirt is cut into by the water running over it ({cut * 100f:0} cm at the deepest, {(crest0 - low) * 100f:0} cm off the crest, {washed:0.00} m³ washed)");
                    // (still water doesn't wash: the bank dirt never dug isn't touched)
                    float bank = site.NativeY(p + side * 12f);
                    log.AppendLine($"INFO  the bank 12 m off: {bank:0.00} m (never dug: not washed)");
                }
            }
        }

        /// <summary>(Nov 29 2026, "if i try to bury a tree make it so that it gets buried realistically deforming the branches") A felled pine
        /// lying on the dig field, dirt dumped along it: it stays where it lay and goes under, its branches pressed flat; dug out, it's loose again.</summary>
        IEnumerator TreeBuryTests()
        {
            var site = DigSite.Instance;
            float[] rose = new float[2];
            for (int mode = 1; mode >= 0; mode--)
            {
                FPSBase.World.KnockTree.Burying = mode == 1;
                Vector3 foot = new Vector3(40f + 14f * mode, 0f, -70f); foot.y = site.SurfaceY(foot);
                foreach (var o in new System.Collections.Generic.List<FPSBase.World.KnockTree>(FPSBase.World.KnockTree.All)) if (o != null && (o.Base - foot).sqrMagnitude < 12f * 12f) Destroy(o.gameObject);
                yield return null;
                var tree = FPSBase.World.KnockTree.Make(foot, true, 1f, 777, 0f);
                FPSBase.World.KnockTree.RebuildTiles();
                // (pushed over: leaning 12 degrees as the roots give, as a machine leaves it)
                tree.transform.rotation = Quaternion.AngleAxis(12f, Vector3.right) * tree.transform.rotation;
                tree.Fall(Vector3.right, 0.5f);
                // (down and lying still for two seconds: a pine comes to rest propped on its branches, then settles as they give)
                for (float s = 0f, quiet = 0f; s < 30f && quiet < 2f; s += Time.deltaTime)
                {
                    bool still = tree.Loose && tree.Body.linearVelocity.sqrMagnitude < 0.01f && tree.Body.angularVelocity.sqrMagnitude < 0.01f;
                    quiet = still ? quiet + Time.deltaTime : 0f;
                    yield return null;
                }
                Vector3 p0 = tree.transform.position, up = tree.transform.up, side = Vector3.Cross(up, Vector3.up).normalized;
                Vector3 mid0 = p0 + up * (tree.height * 0.5f);
                log.AppendLine($"INFO  the pine lies {Vector3.Angle(up, Vector3.up):0} deg over, its middle {mid0.y - site.SurfaceY(mid0):0.00} m over the ground");
                int attached = 0; foreach (var b in tree.branches) if (b.go != null && !b.broken) attached++;
                // dirt dumped along it, a few buckets at a time, till there's most of a metre over it
                for (int go = 0; go < 12; go++)
                {
                    for (float s = -0.5f; s <= tree.height + 0.5f; s += 0.5f)
                        for (float o = -1.5f; o <= 1.5f; o += 0.5f)
                            site.Deposit(p0 + up * s + side * o, new MaterialLoad(0.1f * 0.25f, 0f), 0.35f);
                    for (float s = 0f; s < 0.35f; s += Time.deltaTime) yield return null;
                }
                for (float s = 0f; s < 2.5f; s += Time.deltaTime) yield return null;
                Vector3 mid1 = tree.transform.position + tree.transform.up * (tree.height * 0.5f);
                rose[mode] = mid1.y - mid0.y;
                float over = site.SurfaceY(mid1) - mid1.y;
                int pressed = tree.PressedBranches; float flattest = 1f;
                foreach (var b in tree.branches) if (b.go != null && b.press > 0.5f) flattest = Mathf.Min(flattest, b.go.transform.localScale.y);
                log.AppendLine($"INFO  {(mode == 1 ? "now" : "before")}: 1.2 m of dirt dumped along a felled pine: its middle went {rose[mode]:0.00} m up, the dirt {over:0.00} m over its middle; buried {tree.Buried}, {tree.Cover * 100f:0} % of the trunk in the dirt; {pressed} of {attached} branches pressed flat (to {flattest:0.00} of their thickness)");
                if (mode == 1)
                {
                    Check(tree.Buried && Mathf.Abs(rose[1]) < 0.1f, $"dirt dumped on a fallen tree: it stays where it lay ({rose[1]:0.00} m up)");
                    Check(over > 0.3f && tree.Cover > 0.8f, $"and goes under ({over:0.00} m of dirt over its middle, {tree.Cover * 100f:0} % of the trunk in it)");
                    Check(attached == 0 || (pressed > 0 && flattest < 0.5f), $"its branches under the dirt are pressed flat ({pressed} of {attached}, down to {flattest:0.00} of their thickness)");
                    Check(!tree.Loose, "buried, it can't be picked up");
                    // dug out again
                    for (float s = -0.5f; s <= tree.height + 0.5f; s += 1f) site.Wash(p0 + up * s, 2f, 3f);
                    for (float s = 0f; s < 1.5f; s += Time.deltaTime) yield return null;
                    Check(tree.Cover < 0.35f && tree.Loose, $"dug out, it's loose again ({tree.Cover * 100f:0} % in the dirt)");
                    Check(pressed == 0 || tree.PressedBranches == pressed, $"and the pressed branches stay flat ({tree.PressedBranches})");
                }
                else Check(rose[0] > rose[1] + 0.2f, $"(before: it rode up on the dirt, {rose[0]:0.00} m)");
                Destroy(tree.gameObject);
                yield return null;
            }
            FPSBase.World.KnockTree.Burying = true;
        }

        /// <summary>(Nov 29 2026) The line truck: sets a pole under its boom tip; in reach of the highway's line it's wired; pulls one back out.</summary>
        IEnumerator LineTruckTests()
        {
            var dealer = FindFirstObjectByType<VehicleDealer>();
            GameObject prefab = null;
            foreach (var l in dealer.listings) if (l.prefab != null && l.prefab.GetComponent<LineTruck>() != null) prefab = l.prefab;
            if (prefab == null) { Check(false, "a line truck at the dealer"); yield break; }
            FPSBase.World.PowerLine.Clear();
            var t = Instantiate(prefab, new Vector3(40f, 0f, 40f), Quaternion.identity).GetComponent<LineTruck>();
            var r = t.GetComponent<Rigidbody>(); r.isKinematic = true;
            Vector3 p = t.transform.position; p.y = FPSBase.World.WorldGen.GroundY(p.x, p.z) + 1.3f; t.transform.position = p;
            // (a highway pole 40 m off, if this map's got none)
            var hw = FPSBase.World.WorldGen.PowerPoles;
            var hwWas = new System.Collections.Generic.List<Vector3>(hw);
            if (hw.Count == 0) { Vector3 h = p + new Vector3(45f, 0f, 0f); h.y = FPSBase.World.WorldGen.GroundY(h.x, h.z); hw.Add(h); }
            for (int i = 0; i < 5; i++) yield return null;
            Check(t.Stock == 4, $"the rack's loaded with four 40 ft poles ({t.Stock})");
            t.TestBoom(90f, 20f, 3f);
            for (float s = 0f; s < 7f; s += Time.deltaTime) yield return null;
            bool spot = t.Spot(out var at, out float tipH);
            log.AppendLine($"INFO  boom swung {t.Yaw:0} deg, up {t.Lift:0} deg, out {t.Extend:0.0} m: the tip {tipH:0.0} m over the ground at {at}");
            Check(!t.Stowed && t.Extend > 2.5f, "the boom swings round, comes up and runs out");
            Check(!t.OverTruck(at, 1.2f), "and the spot under its tip is clear of the truck");
            bool started = t.TestSetOrPull();
            Check(started, "R under the boom tip starts digging the hole");
            for (float s = 0f; s < 14f && t.Phase != 0; s += Time.deltaTime) yield return null;
            var poles = FPSBase.World.PowerLine.Poles;
            Check(poles.Count == 1 && t.Stock == 3, $"it digs, picks a pole off the rack and stands it in ({poles.Count} up, {t.Stock} on the rack)");
            float liveD = poles.Count > 0 ? FPSBase.World.PowerLine.LiveDistance(poles[0].at + Vector3.forward * 0.01f, out _) : -1f;
            if (poles.Count > 0) Check(poles[0].Live == (liveD <= FPSBase.World.PowerLine.Reach), $"in reach of the highway line it's wired to it, out of reach it isn't ({(poles[0].Live ? "wired" : "dead")}, {liveD:0} m)");
            if (poles.Count > 0 && poles[0].go != null)
            {
                float above = poles[0].go.GetComponentInChildren<MeshRenderer>().bounds.max.y - poles[0].at.y;
                Check(Mathf.Abs(above - FPSBase.World.PowerLine.Above) < 0.4f, $"a 40 ft pole set 6 ft deep stands {above:0.0} m out of the ground");
            }
            if (poles.Count > 0 && poles[0].Live)
            {
                Vector3 d = poles[0].at - (poles[0].parent == -1 ? poles[0].hw : Vector3.zero); d.y = 0f;
                var p2 = FPSBase.World.PowerLine.Add(poles[0].at + d.normalized * 60f);
                var p3 = FPSBase.World.PowerLine.Add(poles[0].at + d.normalized * 200f);
                Check(p2.Live && p2.parent == 0 && p2.wires != null, "a pole 60 m on from it is wired off it");
                Check(!p3.Live, "one 140 m past that isn't (too far for a span)");
                FPSBase.World.PowerLine.RemoveNear(p2.at, 1f); FPSBase.World.PowerLine.RemoveNear(p3.at, 1f);
            }
            started = t.TestSetOrPull();
            for (float s = 0f; s < 10f && t.Phase != 0; s += Time.deltaTime) yield return null;
            Check(started && poles.Count == 0 && t.Stock == 4, $"R over the pole pulls it back onto the rack ({poles.Count} up, {t.Stock} on the rack)");
            t.TestBoom(0f, 0f, 0f);
            for (float s = 0f; s < 10f && !t.Stowed; s += Time.deltaTime) yield return null;
            Check(t.Stowed, "and the boom stows back on its cradle");
            // (Nov 29 2026, "the pole truck just places a pole in the middle of it") stowed, or swung over its own body, R won't dig
            Check(!t.TestSetOrPull() && poles.Count == 0, "stowed, R won't set a pole (its tip's over the truck)");
            t.TestBoom(0f, 6f, 1f);
            for (float s = 0f; s < 4f; s += Time.deltaTime) yield return null;
            t.Spot(out var over, out _);
            Check(t.OverTruck(over, 1.2f) && !t.TestSetOrPull() && poles.Count == 0, "nor with the boom out over the truck's own body");
            t.TestBoom(0f, 0f, 0f);
            for (float s = 0f; s < 6f && !t.Stowed; s += Time.deltaTime) yield return null;
            hw.Clear(); hw.AddRange(hwWas);
            FPSBase.World.PowerLine.Clear();
            Destroy(t.gameObject);
        }

        IEnumerator GateTests()
        {
            var dealer = FindFirstObjectByType<VehicleDealer>();
            int n = 0;
            foreach (var l in dealer.listings)
            {
                if (l.prefab == null) continue;
                var dp0 = l.prefab.GetComponent<DumpPickup>();
                if (dp0 == null || dp0 is MixerTruck || dp0.tailgate == null) continue;
                var t = Instantiate(l.prefab, new Vector3(40f + 12f * n, 0f, 60f), Quaternion.identity).GetComponent<DumpPickup>();
                n++;
                var rbT = t.GetComponent<Rigidbody>(); rbT.isKinematic = true;
                Vector3 p = t.transform.position; p.y = FPSBase.World.WorldGen.GroundY(p.x, p.z) + 1.5f; t.transform.position = p;
                t.gateSetting = 0;
                for (int i = 0; i < 5; i++) yield return null;
                float top = Mathf.Min(t.maxTilt, 50f), lim = DumpPickup.GateSettings[0] * t.tailgateMaxSwing;
                float fastest = 0f, early = -1f;
                for (float s = 0f; s < 1.5f; s += Time.deltaTime) { t.SetTilt(top * s / 1.5f); fastest = Mathf.Max(fastest, Mathf.Abs(t.GateSwingSpeed)); yield return null; }
                t.SetTilt(top);
                early = t.GateSwing;
                for (float s = 0f; s < 4f; s += Time.deltaTime) { fastest = Mathf.Max(fastest, Mathf.Abs(t.GateSwingSpeed)); yield return null; }
                float hung = t.GateSwing, want = Mathf.Min(top, lim);
                log.AppendLine($"INFO  {l.name}: box up to {top:0} deg; the gate {early:0} deg out as it got there, {hung:0} deg after 4 s (plumb {top:0}, chains {lim:0}), swinging {fastest:0} deg/s at the quickest");
                Check(Mathf.Abs(hung - want) < 6f, $"{l.name}: unlatched, the tailgate swings out to hang plumb ({hung:0} deg out, {want:0} wanted)");
                Check(early < top - 3f && fastest < 160f, $"{l.name}: slowly, a heavy plate on its hinge ({early:0} deg out as the box got to {top:0}, {fastest:0} deg/s at most)");
                for (float s = 0f; s < 3f; s += Time.deltaTime) { t.SetTilt(top * (1f - Mathf.Clamp01(s / 1.5f))); yield return null; }
                Check(t.GateSwing < 3f, $"{l.name}: and swings shut as the box comes down ({t.GateSwing:0} deg)");
                t.gateSetting = DumpPickup.GateSettings.Length - 1;
                t.SetTilt(top); for (float s = 0f; s < 2f; s += Time.deltaTime) yield return null;
                Check(t.GateSwing < 1f, $"{l.name}: latched, it stays shut with the box up ({t.GateSwing:0} deg)");
                Destroy(t.gameObject);
            }
            Check(n > 0, $"dump trucks to look at ({n})");
        }

        IEnumerator DeepCurlTests()
        {
            var site = DigSite.Instance;
            FPSBase.Grains.GrainArgs.GrainDirt = true;
            var dealer = FindFirstObjectByType<VehicleDealer>();
            GameObject prefab = null;
            foreach (var l in dealer.listings) if (l.prefab != null && l.prefab.GetComponent<ExcavatorLinkage>() != null && l.name.Contains("20")) prefab = l.prefab;
            var e = Instantiate(prefab, new Vector3(0f, -50f, 0f), Quaternion.identity).GetComponent<MiniExcavator>();
            var rb = e.GetComponent<Rigidbody>();
            Vector3 at = new Vector3(14f, 0f, -76f); at.y = site.SurfaceY(at);
            rb.isKinematic = true;
            e.transform.SetPositionAndRotation(at, Quaternion.identity);
            e.SetPose(10f, -40f, 0f, 0f);
            e.bucketLoad = default; e.fuel = e.fuelCapacity;
            Physics.SyncTransforms();
            e.TestControl(new MiniExcavator.Inputs());
            for (int i = 0; i < 10; i++) yield return new WaitForFixedUpdate();
            var sim = FPSBase.Grains.GrainSim.I;
            if (sim == null || !e.GrainMode) { Check(false, "grain dirt on"); Destroy(e.gameObject); FPSBase.Grains.GrainArgs.GrainDirt = false; yield break; }
            float cap = e.bucketCapacity;
            IEnumerator Hold(MiniExcavator.Inputs i, float secs, System.Func<bool> until = null)
            {
                for (float t = 0f; t < secs && (until == null || !until()); t += Time.deltaTime) { e.TestControl(i); yield return null; }
                e.TestControl(new MiniExcavator.Inputs());
            }
            // (how fast it curls in the air, for a yardstick)
            float a0 = e.BucketAngle, t0 = Time.time;
            yield return Hold(new MiniExcavator.Inputs { bucket = -1f }, 0.6f);
            float airRate = (a0 - e.BucketAngle) / Mathf.Max(0.01f, Time.time - t0);
            yield return Hold(new MiniExcavator.Inputs { bucket = 1f }, 3f, () => e.BucketAngle >= 0f);
            // straight down into it, mouth down, as deep as the bucket
            float top = site.SurfaceY(e.bucketTip.position);
            // (teeth in, then dragged in a little with the stick, as you'd sink it before you curl)
            yield return Hold(new MiniExcavator.Inputs { boom = -1f }, 3f, () => e.bucketTip.position.y < top - 0.1f * e.sizeScale);
            yield return Hold(new MiniExcavator.Inputs { boom = -0.6f, stick = -1f }, 4f, () => e.bucketTip.position.y < top - 0.5f * e.sizeScale);
            float depth = top - e.bucketTip.position.y;
            int held0 = e.CurlHeld, stall0 = e.Stalls;
            float b0 = e.BucketAngle; t0 = Time.time; float slowMin = 1f, dragMax = 0f;
            for (float t = 0f; t < 4f && e.BucketAngle > -120f; t += Time.deltaTime)
            {
                e.TestControl(new MiniExcavator.Inputs { bucket = -1f });
                slowMin = Mathf.Min(slowMin, e.DigSlow); dragMax = Mathf.Max(dragMax, e.HeapDrag);
                yield return null;
            }
            e.TestControl(new MiniExcavator.Inputs());
            float secs = Time.time - t0, inRate = (b0 - e.BucketAngle) / Mathf.Max(0.01f, secs);
            log.AppendLine($"INFO  buried {depth:0.00} m, curled from {b0:0} to {e.BucketAngle:0} deg in {secs:0.0} s ({inRate:0} deg/s; {airRate:0} in the air); curl held {e.CurlHeld - held0} frames, stalls {e.Stalls - stall0}, dig slow down to {slowMin:0.00}, heap drag up to {dragMax:0.00}");
            log.AppendLine($"INFO  the bucket's sunk {depth:0.00} m into the dirt");
            Check(e.BucketAngle <= -115f, $"buried, it curls right in ({e.BucketAngle:0} deg)");
            Check(inRate > airRate * 0.45f, $"and not much slower than in the air ({inRate:0} deg/s, {airRate:0} in the air)");
            yield return Hold(new MiniExcavator.Inputs { boom = 1f, bucket = -1f }, 2.5f);
            for (int i = 0; i < 40; i++) yield return new WaitForFixedUpdate();
            float inB = e.GrainToolNow.Inside * FPSBase.Grains.GrainSim.Vg;
            // (it keeps what it curled through: as deep as it went in)
            Check(inB > cap * 0.25f, $"and comes up with what it curled through ({inB:0.00} m³ of a {cap:0.00} m³ bucket)");
            Destroy(e.gameObject);
            FPSBase.Grains.GrainArgs.GrainDirt = false;
        }

        IEnumerator GrainDigTests(bool intoTruck, string machine = null, int spot = 0)
        {
            var site = DigSite.Instance;
            FPSBase.Grains.GrainArgs.GrainDirt = true;
            var dealer = FindFirstObjectByType<VehicleDealer>();
            GameObject prefab = null;
            foreach (var l in dealer.listings) if (l.prefab != null && l.prefab.GetComponent<ExcavatorLinkage>() != null && (machine != null ? l.name == machine : l.name.Contains("20"))) prefab = l.prefab;
            if (machine != null) log.AppendLine($"INFO  ---- {machine}");
            MiniExcavator.GrainPlateCheck = m => log.AppendLine("INFO  plates vs meshes: " + m);
            var e = Instantiate(prefab, new Vector3(0f, -50f, 0f), Quaternion.identity).GetComponent<MiniExcavator>();
            var rb = e.GetComponent<Rigidbody>();
            Vector3 at = new Vector3(30f - 16f * (spot % 3), 0f, -100f + 24f * (spot / 3));
            if (!site.Contains(at)) log.AppendLine($"INFO  (digging at {at} is off the dig field)"); at.y = site.SurfaceY(at);
            rb.isKinematic = true;
            e.transform.SetPositionAndRotation(at, Quaternion.identity);
            e.SetPose(10f, -70f, 0f, 0f);
            e.bucketLoad = default; e.fuel = e.fuelCapacity;
            Physics.SyncTransforms();
            float ground0 = site.TotalLoose() + NativeVolume(site, at, 14f);
            e.TestControl(new MiniExcavator.Inputs());
            for (int i = 0; i < 10; i++) yield return new WaitForFixedUpdate();
            var sim = FPSBase.Grains.GrainSim.I;
            Check(sim != null && e.GrainMode, $"grain dirt starts on the graphics card ({SystemInfo.graphicsDeviceName}) and the excavator's bucket joins it");
            if (sim == null || !e.GrainMode) { Destroy(e.gameObject); FPSBase.Grains.GrainArgs.GrainDirt = false; yield break; }
            // (the books from here: a test before this one may have left its own grains' totals in the counters)
            double dig0 = sim.DigVolume, booksSettled0 = sim.SettledVolume, booksCaught0 = sim.CaughtVolume;
            log.AppendLine($"INFO  grains: radius {FPSBase.Grains.GrainSim.GrainR} m, {FPSBase.Grains.GrainSim.Vg * 1000f:0.00} L each, window {FPSBase.Grains.GrainSim.GN} points of {site.Cell} m; bucket steel {e.GrainToolNow.boxes.Count} boxes, cavity {e.GrainToolNow.capMin:0.00} .. {e.GrainToolNow.capMax:0.00}");
            float cap = e.bucketCapacity;
            float P(float err, float band) => Mathf.Clamp(err / band, -1f, 1f);
            IEnumerator To(float boom, float stick, float bucket, float swing, float secs)
            {
                for (float t = 0f; t < secs; t += Time.deltaTime)
                {
                    float eb = boom - e.BoomAngle, es = stick - e.StickAngle, ek = bucket - e.BucketAngle, ew = Mathf.DeltaAngle(e.SwingAngle, swing);
                    if (Mathf.Abs(eb) < 1.5f && Mathf.Abs(es) < 2f && Mathf.Abs(ek) < 3f && Mathf.Abs(ew) < 1.5f) break;
                    e.TestControl(new MiniExcavator.Inputs { boom = P(eb, 6f), stick = P(es, 8f), bucket = P(ek, 10f), swing = P(ew, 10f) });
                    yield return null;
                }
                e.TestControl(new MiniExcavator.Inputs());
            }
            IEnumerator Hold(MiniExcavator.Inputs i, float secs, System.Func<bool> until = null)
            {
                for (float t = 0f; t < secs && (until == null || !until()); t += Time.deltaTime) { e.TestControl(i); yield return null; }
                e.TestControl(new MiniExcavator.Inputs());
            }
            // (diagnostic) where the grains round the bucket are, in its frame: in the cavity, and just outside it (spilling)
            string Probe()
            {
                var gt = e.GrainToolNow; if (gt == null) return "no tool";
                sim.Snapshot(out var gp, out var gs);
                int nIn = 0, nOut = 0; Vector3 so = Vector3.zero, lo = Vector3.one * 99f, hi = -lo;
                for (int i = 0; i < sim.HighWater; i++)
                {
                    if ((gs[i] & 1u) == 0u) continue;
                    Vector3 l = Quaternion.Inverse(gt.rot) * ((Vector3)gp[i] - gt.pos);
                    Vector3 d = Vector3.Max(gt.capMin - l, l - gt.capMax);
                    float o = Mathf.Max(d.x, Mathf.Max(d.y, d.z));
                    if (o <= 0f) nIn++;
                    else if (o < 0.35f) { nOut++; so += l; lo = Vector3.Min(lo, l); hi = Vector3.Max(hi, l); }
                }
                Vector3 up = Quaternion.Inverse(gt.rot) * Vector3.up;
                return $"inside {gt.Inside}, in box {nIn}, just out {nOut} (mid {(nOut > 0 ? so / nOut : Vector3.zero):0.00}, {lo:0.00}..{hi:0.00}), up {up:0.00}, carry {gt.carry}, bucket {e.BucketAngle:0}";
            }
            // (how smooth it runs: frame times while the grains are busy, and the grain step's own share)
            float frameSum = 0f, frameWorst = 0f, stepSum = 0f; int frameN = 0, slowN = 0;
            IEnumerator Watch(IEnumerator move, string what)
            {
                int f = 0;
                while (move.MoveNext())
                {
                    if (f++ % 60 == 0) log.AppendLine($"INFO    {what} {f}: {Probe()}; clods push {e.GrainPush:0.00}, heap drag {e.HeapDrag:0.00}, dig slow {e.DigSlow:0.00}");
                    float ms = Time.unscaledDeltaTime * 1000f; frameSum += ms; frameWorst = Mathf.Max(frameWorst, ms); stepSum += sim.StepMs; frameN++; if (ms > 40f) slowN++;
                    yield return move.Current;
                }
            }
            yield return To(10f, -70f, 0f, 0f, 3f);
            yield return Hold(new MiniExcavator.Inputs { boom = -1f }, 4f, () => site.IsUnderground(e.bucketTip.position + Vector3.down * 0.25f * e.sizeScale));
            yield return Watch(Hold(new MiniExcavator.Inputs { stick = -1f, bucket = -0.6f, boom = -0.15f }, grainDigCut > 1.5f ? 9f : 5f, () => e.GrainCut >= cap * grainDigCut), "dig");
            float cutNow = e.GrainCut;
            Check(cutNow > cap * 0.3f && sim.AliveCount > 100, $"what the bucket cuts becomes grains ({cutNow:0.00} m³ cut, {sim.AliveCount} grains)");
            // curl it in first, then lift, as a driver does: lifted with the mouth still facing down, the load drops out
            yield return Watch(Hold(new MiniExcavator.Inputs { bucket = -1f, boom = 0.15f }, 4f, () => e.BucketAngle <= -115f), "curl");
            yield return Watch(Hold(new MiniExcavator.Inputs { bucket = -1f, boom = 1f }, 2f, () => e.BucketAngle <= -140f), "lift");
            for (int i = 0; i < 30; i++) yield return new WaitForFixedUpdate();
            float inBucket = e.GrainToolNow.Inside * FPSBase.Grains.GrainSim.Vg;
            Vector3 bc = e.bucketPivot.position;
            yield return ShotAt(bc + e.transform.right * 3.5f + Vector3.up * 1.5f + e.transform.forward * 1f, bc, machine != null ? $"Screenshots/grains_bucket_{machine.Replace(' ', '_')}.png" : "Screenshots/grains_bucket.png");
            log.AppendLine($"INFO  curled and lifted: {inBucket:0.00} m³ of grains in the bucket ({e.GrainToolNow.Inside} grains), {sim.AliveCount} grains out, {sim.AwakeCount} awake; bucket load shows {e.bucketLoad.volume:0.00} m³");
            log.AppendLine($"INFO  FILL {machine}: {inBucket / cap * 100f:0}% of a {cap:0.00} m³ bucket; cut {e.GrainCut:0.00} m³ ({e.GrainCut / cap * 100f:0}% of the bucket), {(sim.AliveCount - e.GrainToolNow.Inside) * FPSBase.Grains.GrainSim.Vg:0.00} m³ left lying outside it; the mouth cut {e.GrainScooped:0.00}, the back and sides scraped {e.GrainPushed:0.00}; heaped cavity {(e.GrainToolNow.capMax - e.GrainToolNow.capMin):0.00} (+{e.GrainToolNow.heapAbove:0.00} above)");
            if (grainPerf) log.AppendLine("INFO  cost, lifted: " + GrainCost(sim));
            Check(inBucket > cap * 0.4f, $"the bucket comes up with a load of grains ({inBucket:0.00} m³ of a {cap:0.00} m³ bucket)");
            if (!intoTruck)
            {
                // saving now: the grains lying about turn back into ground, the bucket keeps its load
                int out0 = sim.AliveCount; float settled0 = sim.SettledVolume;
                sim.SettleLoose();
                for (int i = 0; i < 3; i++) yield return new WaitForFixedUpdate();
                float inAfter = e.GrainToolNow.Inside * FPSBase.Grains.GrainSim.Vg;
                Check(inAfter > inBucket * 0.95f && sim.AliveCount < e.GrainToolNow.Inside + 150, $"saving turns the grains lying about back into ground ({out0} grains -> {sim.AliveCount}, {sim.SettledVolume - settled0:0.00} m³ settled) and leaves the bucket's load ({inAfter:0.00} of {inBucket:0.00} m³)");
            }
            // swing round and tip it out
            yield return Watch(To(44f, -40f, -145f, e.SwingAngle, 2.5f), "raise");
            yield return new WaitForSeconds(1.2f); // (what's heaped past the mound rolls off as it comes up: it's the rest that should ride the swing)
            log.AppendLine($"INFO  speed while digging and lifting: {frameN} frames, {frameSum / Mathf.Max(1, frameN):0.0} ms a frame on average, slowest {frameWorst:0} ms, {slowN} over 40 ms; the grain step {stepSum / Mathf.Max(1, frameN):0.00} ms a frame (CPU); up to {sim.AliveCount} grains");
            log.AppendLine($"INFO  before the swing: {e.GrainToolNow.Inside * FPSBase.Grains.GrainSim.Vg:0.00} m³ in, steel {e.GrainBoxCount} plates");
            float preSwing = e.GrainToolNow != null ? e.GrainToolNow.Inside * FPSBase.Grains.GrainSim.Vg : 0f;
            int awakeMax = 0, awakeSum = 0, awakeN = 0;
            IEnumerator Count(IEnumerator move)
            {
                int f = 0; Vector3[] prevL = null; float prevT = 0f;
                while (move.MoveNext())
                {
                    int a = sim.AwakeCount; awakeMax = Mathf.Max(awakeMax, a); awakeSum += a; awakeN++;
                    if (f++ % 30 == 0 && e.GrainToolNow != null)
                    {
                        var gt = e.GrainToolNow; sim.Snapshot(out var gp, out var gs);
                        var curL = new Vector3[gp.Length];
                        int inC = 0, sl = 0, sup = 0; float relSum = 0f, relMax = 0f; int relN = 0, fastN = 0;
                        for (int i = 0; i < sim.HighWater; i++)
                        {
                            if ((gs[i] & 1u) == 0u) continue;
                            Vector3 l = Quaternion.Inverse(gt.rot) * ((Vector3)gp[i] - gt.pos);
                            if (l.x < gt.capMin.x || l.x > gt.capMax.x || l.z < gt.capMin.z || l.z > gt.capMax.z || l.y < gt.capMin.y || l.y > gt.capMax.y) continue;
                            inC++; if ((gs[i] & 2u) != 0u) sl++; if ((gs[i] & 128u) != 0u) sup++;
                            curL[i] = l + Vector3.one * 1000f; // (+1000: set)
                            if (prevL != null && prevL[i].x > 500f) { float rv = (l - (prevL[i] - Vector3.one * 1000f)).magnitude / Mathf.Max(1e-3f, Time.time - prevT); relSum += rv; relMax = Mathf.Max(relMax, rv); relN++; if (rv > 0.35f) fastN++; }
                        }
                        log.AppendLine($"INFO    swing {e.SwingAngle:0}: {inC} in the cavity, {sl} asleep, {sup} supported; moving in the bucket {relSum / Mathf.Max(1, relN):0.00} m/s on average (most {relMax:0.00}, {fastN} over 0.35); awake {a}");
                        prevL = curL; prevT = Time.time;
                    }
                    yield return move.Current;
                }
            }
            // round, back and round again quicker (the way a player swings to the truck and back)
            yield return Count(To(44f, -40f, -145f, 90f, 4f));
            yield return Count(To(44f, -40f, -145f, 0f, 2.5f));
            yield return Count(To(44f, -40f, -145f, 90f, 2.5f));
            // (Nov 29 2026, "the dirt that is overflow lags behind then gets slingshot off when i stop swinging") a full-stick swing let go of
            // all at once: how many grains near the bucket go on at a swing's speed (over 1.5 m/s sideways) in the second after
            yield return Hold(new MiniExcavator.Inputs { swing = -1f }, 1.6f);
            {
                int flung = 0;
                for (int w = 0; w < 4; w++)
                {
                    sim.Snapshot(out var pA, out var sA); float tA = Time.time;
                    for (int i = 0; i < 6; i++) yield return new WaitForFixedUpdate();
                    sim.Snapshot(out var pB, out var sB); float dtS = Mathf.Max(1e-3f, Time.time - tA);
                    Vector3 bp = e.bucketPivot.position; int n = 0;
                    for (int i = 0; i < sim.HighWater; i++)
                    {
                        if ((sA[i] & 1u) == 0u || (sB[i] & 1u) == 0u) continue;
                        Vector3 a = pA[i], b = pB[i];
                        if ((a - bp).sqrMagnitude > 9f * e.sizeScale * e.sizeScale) continue;
                        Vector3 d = b - a; d.y = 0f;
                        if (d.magnitude / dtS > 1.5f) n++;
                    }
                    flung = Mathf.Max(flung, n);
                }
                log.AppendLine($"INFO  swing stopped: up to {flung} grains flung off at a swing's speed");
                if (machine == null) Check(flung < 60, $"stopping a swing doesn't fling the heap off the bucket ({flung} grains going on at over 1.5 m/s)");
            }
            float carried = e.GrainToolNow != null ? e.GrainToolNow.Inside * FPSBase.Grains.GrainSim.Vg : 0f;
            log.AppendLine($"INFO  swinging: up to {awakeMax} grains awake ({awakeSum / Mathf.Max(1, awakeN)} on average) of {sim.AliveCount}; {preSwing:0.00} m³ in before, {carried:0.00} after");
            // (the load rides in the bucket: it doesn't come awake and tumble out on the swing)
            Check(carried > preSwing * 0.85f, $"it carries the load round the swing and back (a little off the top of the heap may go) ({carried:0.00} of {preSwing:0.00} m³ still in, a {cap:0.00} m³ bucket)");
            DumpPickup tk = null;
            if (intoTruck)
            {
                // a dump truck parked under where the load will come out
                tk = Instantiate(Prefab0(dealer, "Single-Axle Dump Truck"), at + new Vector3(0f, 30f, 0f), Quaternion.Euler(0f, 0f, 0f)).GetComponent<DumpPickup>();
                yield return null;
                Vector3 dP = e.DumpPoint(18f);
                Vector3 bedC = tk.bedVolume != null ? tk.bedVolume.bounds.center : tk.transform.position;
                Vector3 put = tk.transform.position + new Vector3(dP.x - bedC.x, 0f, dP.z - bedC.z); put.y = site.SurfaceY(put) + 1f;
                tk.transform.position = put; tk.GetComponent<Rigidbody>().position = put;
                Physics.SyncTransforms();
                for (int i = 0; i < 100; i++) yield return new WaitForFixedUpdate();
                tk.load = default;
                log.AppendLine($"INFO  truck under the bucket: bed {tk.bedVolume.bounds.min:0.00} .. {tk.bedVolume.bounds.max:0.00}, the bucket's mouth at {dP:0.00}, teeth {e.bucketTip.position:0.00}");
            }
            bool tipDone = false;
            IEnumerator PourWatch()
            {
                // (grainperf) how the load falls out: the grains' speeds every few frames while it pours
                for (int f = 0; !tipDone; f++)
                {
                    if (f % 15 == 0) { sim.Diag(out float mx, out float mean, out float maxY, out float minY, out int bad); log.AppendLine($"INFO    pour {f}: {(e.GrainToolNow != null ? e.GrainToolNow.Inside : 0)} in the bucket, {sim.AwakeCount} awake, fastest {mx:0.0} m/s, mean {mean:0.00} m/s, frame {Time.unscaledDeltaTime * 1000f:0} ms, bucket {e.BucketAngle:0}"); if (f % 60 == 0) log.AppendLine("INFO      fastest: " + sim.FastestInfo()); }
                    yield return null;
                }
            }
            if (grainPerf) StartCoroutine(PourWatch());
            yield return To(44f, -40f, 18f, 90f, 5f);
            yield return Hold(new MiniExcavator.Inputs(), 4f);
            tipDone = true;
            float left = e.GrainToolNow != null ? e.GrainToolNow.Inside * FPSBase.Grains.GrainSim.Vg : 0f;
            if (e.GrainToolNow != null)
            {
                // where the grains that stayed are, in the bucket's frame (-y out of the mouth, +z along the teeth)
                var gt = e.GrainToolNow; sim.Snapshot(out var gp, out var gs);
                Vector3 mouthUp = Quaternion.Inverse(gt.rot) * Vector3.up;
                int near = 0, asleep = 0; Vector3 lo = Vector3.one * 99f, hi = -lo, sum = Vector3.zero;
                for (int i = 0; i < sim.HighWater; i++)
                {
                    if ((gs[i] & 1u) == 0u) continue;
                    Vector3 l = Quaternion.Inverse(gt.rot) * ((Vector3)gp[i] - gt.pos);
                    if (l.x < gt.capMin.x - 0.2f || l.x > gt.capMax.x + 0.2f || l.z < gt.capMin.z - 0.2f || l.z > gt.capMax.z + 0.2f || l.y < gt.capMin.y - gt.heapAbove || l.y > gt.capMax.y + 0.2f) continue;
                    near++; if ((gs[i] & 2u) != 0u) asleep++; lo = Vector3.Min(lo, l); hi = Vector3.Max(hi, l); sum += l;
                }
                foreach (var bx in gt.boxes) log.AppendLine($"INFO    box at {bx.c:0.00} half {bx.h:0.00}");
                Vector3 bp = e.bucketPivot.position;
                yield return ShotAt(bp + e.transform.right * 2.5f + Vector3.up * 0.5f - (e.bucketPivot.position - e.transform.position).normalized * 0.5f, bp, "Screenshots/grains_tipped.png");
                log.AppendLine($"INFO  tipped: bucket angle {e.BucketAngle:0}, world up in the bucket's frame {mouthUp:0.00} (mouth is -y), carry {gt.carry}, hold {gt.hold}; {near} grains in it ({asleep} asleep) from {lo:0.00} to {hi:0.00}, middle {(near > 0 ? sum / near : Vector3.zero):0.00}");
            }
            if (grainPerf) log.AppendLine("INFO  cost, poured: " + GrainCost(sim));
            Check(left < carried * 0.2f, $"tipped, it pours out ({left:0.00} m³ left in the bucket)");
            if (intoTruck)
            {
                for (int i = 0; i < 60; i++) yield return new WaitForFixedUpdate();
                Check(tk.load.volume > (carried - left) * 0.8f, $"the grains pour into the truck's bed and are its load ({tk.load.volume:0.00} m³ of the {carried - left:0.00} poured; {sim.CaughtGrains} grains caught, {tk.load.goldGrams:0.0} g of gold)");
                Vector3 tb = tk.bedVolume.bounds.center;
                yield return ShotAt(tb + new Vector3(4f, 4f, 4f), tb, "Screenshots/grains_truck.png");
                if (DumpPickup.GrainBeds)
                {
                    int inBed = tk.GrainBedTool != null ? tk.GrainBedTool.Inside : 0;
                    Check(tk.GrainBed && inBed * FPSBase.Grains.GrainSim.Vg > tk.load.volume * 0.8f && sim.CaughtGrains == 0,
                        $"in the truck's box they stay grains: its steel holds them ({inBed} grains, {inBed * FPSBase.Grains.GrainSim.Vg:0.00} m³; the load reads {tk.load.volume:0.00} m³; {sim.CaughtGrains} turned into clods)");
                    // the grain window goes elsewhere (the excavator moved on): the load is kept as a count, shown as a heap; back, it's grains again
                    float before = tk.load.volume;
                    Vector3 away = at + new Vector3(0f, 0f, 70f); away.y = site.SurfaceY(away);
                    e.TestControl(null);   // (nobody working the excavator: it doesn't pull the window back to itself)
                    sim.Center(away);
                    for (int i = 0; i < 10; i++) yield return new WaitForFixedUpdate();
                    Check(!tk.GrainBed && tk.GrainBanked && Mathf.Abs(tk.load.volume - before) < before * 0.03f + 0.01f,
                        $"with the grain window gone, the box keeps its load as a heap ({tk.load.volume:0.00} of {before:0.00} m³, banked {tk.GrainBanked})");
                    sim.Center(tk.bedVolume.bounds.center);
                    e.TestControl(new MiniExcavator.Inputs());
                    for (int i = 0; i < 90; i++) yield return new WaitForFixedUpdate();
                    float back = tk.GrainBedTool != null ? tk.GrainBedTool.Inside * FPSBase.Grains.GrainSim.Vg : 0f;
                    Check(tk.GrainBed && Mathf.Abs(back - before) < before * 0.05f + 0.01f, $"back in the window, the heap is grains in the box again ({back:0.00} of {before:0.00} m³)");
                    yield return ShotAt(tb + new Vector3(4f, 4f, 4f), tb, "Screenshots/grains_truck_back.png");
                    // tip it: the load lets go, slides down the floor against the gate and out of the back as the gate swings open
                    tk.gateSetting = 0;
                    float v0 = tk.load.volume, tStart = Time.time, emptyAt = -1f, gateMax = 0f;
                    Vector3 back0 = tk.tailgatePour.position;
                    for (float t = 0f; t < 12f; t += Time.deltaTime)
                    {
                        tk.SetTilt(Mathf.Min(tk.maxTilt, t / 4f * tk.maxTilt));
                        if (tk.tailgate != null) gateMax = Mathf.Max(gateMax, Quaternion.Angle(Quaternion.identity, tk.tailgate.localRotation));
                        if (emptyAt < 0f && tk.load.volume < v0 * 0.1f) emptyAt = t;
                        if (Mathf.Abs(t - 2.5f) < Time.deltaTime) yield return ShotAt(back0 - tk.transform.forward * 5f + tk.transform.right * 4f + Vector3.up * 2f, back0, "Screenshots/grains_truck_tip.png");
                        if (emptyAt >= 0f && t > emptyAt + 1f) break;
                        yield return null;
                    }
                    if (tk.GrainBedTool != null)
                    {
                        var gt = tk.GrainBedTool; sim.Snapshot(out var gp, out var gs); sim.SnapshotVel(out var gv); int nIn = 0, nSl = 0; Vector3 lo = Vector3.one * 99f, hi = -lo, sm = Vector3.zero, vs = Vector3.zero;
                        for (int i = 0; i < sim.HighWater; i++)
                        {
                            if ((gs[i] & 1u) == 0u) continue;
                            Vector3 l = Quaternion.Inverse(gt.rot) * ((Vector3)gp[i] - gt.pos);
                            if (l.x < gt.capMin.x || l.x > gt.capMax.x || l.z < gt.capMin.z || l.z > gt.capMax.z || l.y < gt.capMin.y - gt.heapAbove || l.y > gt.capMax.y) continue;
                            nIn++; if ((gs[i] & 2u) != 0u) nSl++; lo = Vector3.Min(lo, l); hi = Vector3.Max(hi, l); sm += l; vs += (Vector3)gv[i];
                        }
                        log.AppendLine($"INFO    left in the box: {nIn} grains ({nSl} asleep) from {lo:0.00} to {hi:0.00}, middle {(nIn > 0 ? sm / nIn : Vector3.zero):0.00}; cavity {gt.capMin:0.00} .. {gt.capMax:0.00} (+z is to the back: the gate's at -z? up is -y), carry {gt.carry}, tilt {tk.Tilt:0}, mean velocity {(nIn > 0 ? vs / nIn : Vector3.zero):0.000}, state of one {(nIn > 0 ? "" : "")}");
                        foreach (var bx in gt.boxes) log.AppendLine($"INFO      bed box at {bx.c:0.00} half {bx.h:0.00} turn {bx.q.eulerAngles:0}");
                        log.AppendLine($"INFO      tools: {sim.ToolsInUse} in use, {sim.BoxesInUse} boxes; pushers {FPSBase.Grains.GrainPushers.PartCount}");
                    }
                    log.AppendLine($"INFO  truck tipped: {v0:0.00} m³ of grains, {tk.load.volume:0.00} left, emptied (to a tenth) after {emptyAt:0.0} s, the gate swung {gateMax:0} deg, poured {tk.GrainPoured:0.00} m³");
                    Check(emptyAt > 0f && emptyAt < 9f, $"tipped, the grains slide out of the back of the box ({v0:0.00} m³ in, {tk.load.volume:0.00} left after {Mathf.Max(emptyAt, 12f):0.0} s)");
                    for (float t = 0f; t < 3f; t += Time.deltaTime) { tk.SetTilt(Mathf.Max(0f, tk.Tilt - tk.maxTilt * Time.deltaTime / 3f)); yield return null; }
                    tk.SetTilt(0f);
                }
            }
            Vector3 heap = e.bucketTip.position; heap.y = site.SurfaceY(heap);
            yield return ShotAt(heap + new Vector3(4f, 3f, 4f), heap, "Screenshots/grains_pour.png");
            // the heap settles and turns back into ground
            yield return To(44f, -40f, -40f, 90f, 1.5f);
            int Loose() => sim.AliveCount - (tk != null && tk.GrainBedTool != null ? tk.GrainBedTool.Inside : 0);
            float tw = 0f; for (; tw < 20f && Loose() > 30; tw += Time.deltaTime) yield return null;
            log.AppendLine($"INFO  {tw:0.0} s later: {sim.AliveCount} grains left, {sim.SettledGrains} settled into the ground ({FPSBase.Grains.GrainGround.LooseFlushed:0.00} m³, {FPSBase.Grains.GrainGround.LooseLost:0.000} off the ground), ledger {sim.Ledger()}");
            Check(Loose() < 200, $"the poured heap turns back into ground ({Loose()} grains still about after {tw:0.0} s)");
            site.SettleNow();
            float ground1 = site.TotalLoose() + NativeVolume(site, at, 14f) + sim.AliveCount * FPSBase.Grains.GrainSim.Vg + sim.PendingVolume;
            // every grain is dirt that was dug, and goes back: dug = settled + still out + not yet made
            float books = (float)(sim.DigVolume - dig0 - (sim.SettledVolume - booksSettled0) - (sim.CaughtVolume - booksCaught0)) - sim.AliveCount * FPSBase.Grains.GrainSim.Vg - sim.PendingVolume;
            // (to a litre in twenty: a long dig with the big buckets is tens of cubic metres, and the sums round on the way)
            Check(Mathf.Abs(books) < Mathf.Max(0.01f, (float)(sim.DigVolume - dig0) * 0.0005f), $"no dirt lost: {sim.DigVolume:0.000} m³ dug into grains, {sim.SettledVolume:0.000} back in the ground, {sim.CaughtVolume:0.000} in trucks, {sim.AliveCount * FPSBase.Grains.GrainSim.Vg:0.000} still grains, {sim.PendingVolume:0.000} not yet made (off by {books:0.0000})");
            // (the ground holds more than before by the dug dirt's swell: out of the bank it takes more room)
            if (!intoTruck) Check(ground1 - ground0 > -0.02f && ground1 - ground0 < sim.DigVolume * 0.35f, $"the ground holds what it did plus the dug dirt's swell ({ground0:0.00} -> {ground1:0.00} m³)");
            yield return ShotAt(heap + new Vector3(4f, 3f, 4f), heap, "Screenshots/grains_heap.png");
            Destroy(e.gameObject); if (tk != null) Destroy(tk.gameObject);
            for (int i = 0; i < 5; i++) yield return new WaitForFixedUpdate();
            FPSBase.Grains.GrainArgs.GrainDirt = false;
        }

        /// <summary>
        /// (pictures) the same dig, lift and pour by the 20 t with the clod dirt and with the grain dirt, the camera in the same
        /// places: Screenshots/compare_{old,new}_{bucket,pouring,truck,heap}.png. Into a truck when `truck`, else onto the ground.
        /// </summary>
        IEnumerator DirtCompareShots(bool grains, bool truck)
        {
            var site = DigSite.Instance;
            FPSBase.Grains.GrainArgs.GrainDirt = grains;
            string tag = grains ? "new" : "old";
            var dealer = FindFirstObjectByType<VehicleDealer>();
            GameObject prefab = null;
            foreach (var l in dealer.listings) if (l.prefab != null && l.prefab.GetComponent<ExcavatorLinkage>() != null && l.name.Contains("20")) prefab = l.prefab;
            var e = Instantiate(prefab, new Vector3(0f, -50f, 0f), Quaternion.identity).GetComponent<MiniExcavator>();
            var rb = e.GetComponent<Rigidbody>();
            // a fresh patch of ground for each run
            Vector3 at = new Vector3(30f - 16f * ((grains ? 1 : 0) + (truck ? 2 : 0)), 0f, -76f); at.y = site.SurfaceY(at);
            rb.isKinematic = true;
            e.transform.SetPositionAndRotation(at, Quaternion.identity);
            e.SetPose(10f, -70f, 0f, 0f);
            e.bucketLoad = default; e.fuel = e.fuelCapacity;
            Physics.SyncTransforms();
            e.TestControl(new MiniExcavator.Inputs());
            for (int i = 0; i < 10; i++) yield return new WaitForFixedUpdate();
            float cap = e.bucketCapacity;
            float Got() => grains ? e.GrainCut : e.bucketLoad.volume;
            float P(float err, float band) => Mathf.Clamp(err / band, -1f, 1f);
            IEnumerator To(float boom, float stick, float bucket, float swing, float secs)
            {
                for (float t = 0f; t < secs; t += Time.deltaTime)
                {
                    float eb = boom - e.BoomAngle, es = stick - e.StickAngle, ek = bucket - e.BucketAngle, ew = Mathf.DeltaAngle(e.SwingAngle, swing);
                    if (Mathf.Abs(eb) < 1.5f && Mathf.Abs(es) < 2f && Mathf.Abs(ek) < 3f && Mathf.Abs(ew) < 1.5f) break;
                    e.TestControl(new MiniExcavator.Inputs { boom = P(eb, 6f), stick = P(es, 8f), bucket = P(ek, 10f), swing = P(ew, 10f) });
                    yield return null;
                }
                e.TestControl(new MiniExcavator.Inputs());
            }
            IEnumerator Hold(MiniExcavator.Inputs i, float secs, System.Func<bool> until = null)
            {
                for (float t = 0f; t < secs && (until == null || !until()); t += Time.deltaTime) { e.TestControl(i); yield return null; }
                e.TestControl(new MiniExcavator.Inputs());
            }
            yield return To(10f, -70f, 0f, 0f, 3f);
            yield return Hold(new MiniExcavator.Inputs { boom = -1f }, 4f, () => site.IsUnderground(e.bucketTip.position + Vector3.down * 0.25f * e.sizeScale));
            yield return Hold(new MiniExcavator.Inputs { stick = -1f, bucket = -0.6f, boom = -0.15f }, 5f, () => Got() >= cap * 1.1f);
            yield return Hold(new MiniExcavator.Inputs { bucket = -1f, boom = 0.15f }, 4f, () => e.BucketAngle <= -115f);
            yield return Hold(new MiniExcavator.Inputs { bucket = -1f, boom = 1f }, 2f, () => e.BucketAngle <= -140f);
            for (int i = 0; i < 30; i++) yield return new WaitForFixedUpdate();
            Vector3 bc = e.bucketPivot.position;
            yield return ShotAt(bc + e.transform.right * 3.5f + Vector3.up * 1.5f + e.transform.forward * 1f, bc, $"Screenshots/compare_{tag}_bucket.png");
            float held = grains ? (e.GrainToolNow != null ? e.GrainToolNow.Inside * FPSBase.Grains.GrainSim.Vg : 0f) : e.bucketLoad.volume;
            yield return To(44f, -40f, -145f, e.SwingAngle, 2.5f);
            yield return To(44f, -40f, -145f, 90f, 4f);
            DumpPickup tk = null;
            if (truck)
            {
                tk = Instantiate(Prefab0(dealer, "Single-Axle Dump Truck"), at + new Vector3(0f, 30f, 0f), Quaternion.identity).GetComponent<DumpPickup>();
                yield return null;
                Vector3 dP = e.DumpPoint(18f);
                Vector3 bedC = tk.bedVolume != null ? tk.bedVolume.bounds.center : tk.transform.position;
                Vector3 put = tk.transform.position + new Vector3(dP.x - bedC.x, 0f, dP.z - bedC.z); put.y = site.SurfaceY(put) + 1f;
                tk.transform.position = put; tk.GetComponent<Rigidbody>().position = put;
                Physics.SyncTransforms();
                for (int i = 0; i < 100; i++) yield return new WaitForFixedUpdate();
                tk.load = default;
            }
            // tip it, and take the picture while it's pouring
            Vector3 mouth = e.bucketTip.position;
            Vector3 reach = mouth - e.transform.position; reach.y = 0f; reach.Normalize();
            Vector3 low = mouth; low.y = site.SurfaceY(mouth);
            Vector3 look = Vector3.Lerp(mouth, low, 0.45f);
            Vector3 camAt = look + Vector3.Cross(Vector3.up, reach) * 6.5f - reach * 1.5f + Vector3.up * 1.2f;
            bool tipped = false;
            IEnumerator Tip() { yield return To(44f, -40f, 18f, 90f, 6f); tipped = true; }
            StartCoroutine(Tip());
            yield return ShotAt(camAt, look, $"Screenshots/compare_{tag}_pouring.png");
            for (float t = 0f; t < 7f && !tipped; t += Time.deltaTime) yield return null;
            yield return Hold(new MiniExcavator.Inputs(), 3f);
            yield return To(44f, -40f, -40f, 90f, 1.5f);
            float poured = truck ? tk.load.volume : 0f;
            if (truck)
            {
                Vector3 tb = tk.bedVolume.bounds.center;
                yield return ShotAt(tb + new Vector3(4f, 4f, 4f), tb, $"Screenshots/compare_{tag}_truck.png");
            }
            else
            {
                low.y = site.SurfaceY(low);
                yield return ShotAt(low + new Vector3(4f, 3f, 4f), low, $"Screenshots/compare_{tag}_heap.png");
            }
            log.AppendLine($"INFO  compare {tag}{(truck ? " (truck)" : "")}: {held:0.00} m³ lifted in a {cap:0.00} m³ bucket{(truck ? $", {poured:0.00} m³ in the truck" : "")}");
            Destroy(e.gameObject); if (tk != null) Destroy(tk.gameObject);
            for (int i = 0; i < 5; i++) yield return new WaitForFixedUpdate();
            FPSBase.Grains.GrainArgs.GrainDirt = false;
        }

        /// <summary>A dozer drives into a fresh heap of grain dirt: its blade shoves the grains along, they don't pass through it (and without the blade as steel they did).</summary>
        IEnumerator GrainPushTests()
        {
            var site = DigSite.Instance;
            var dealer = FindFirstObjectByType<VehicleDealer>();
            GameObject prefab = null;
            foreach (var l in dealer.listings) if (l.prefab != null && l.prefab.GetComponent<Bulldozer>() != null) { prefab = l.prefab; break; }
            FPSBase.Grains.GrainArgs.GrainDirt = true;
            int[] through = new int[2]; int[] near = new int[2];
            for (int run = 0; run < 2; run++)
            {
                FPSBase.Grains.GrainPushers.On = run == 1;
                Vector3 st = new Vector3(10f + run * 14f, 0f, -150f); st.y = site.SurfaceY(st);
                FPSBase.Grains.GrainGround.Site = site;
                var sim = FPSBase.Grains.GrainSim.Ensure();
                if (sim == null) { Check(false, "grain dirt starts"); break; }
                sim.Center(st);
                var d = Instantiate(prefab, st + Vector3.up * 0.3f, Quaternion.identity).GetComponent<Bulldozer>();
                var drb = d.GetComponent<Rigidbody>();
                for (int i = 0; i < 80; i++) yield return new WaitForFixedUpdate();
                d.fuel = d.fuelCapacity;
                d.SetBlade(0.03f);
                for (int i = 0; i < 30; i++) yield return new WaitForFixedUpdate();
                Vector3 edgeL = d.transform.InverseTransformPoint(d.bladeEdge.position);
                float hw = d.bladeWidth * 0.5f;
                // a heap of fresh grains across the blade's path, a couple of metres ahead
                Vector3 hc = d.transform.TransformPoint(new Vector3(0f, 0f, edgeL.z + 2.2f)); hc.y = site.SurfaceY(hc);
                int made = 0;
                for (int k = 0; k < 900; k++)
                {
                    Vector3 p = hc + d.transform.right * Random.Range(-hw * 0.7f, hw * 0.7f) + d.transform.forward * Random.Range(-0.5f, 0.5f) + Vector3.up * Random.Range(0.1f, 0.9f);
                    if (sim.SpawnRaw(p, Vector3.zero, FPSBase.Grains.GrainSoil.Topsoil) >= 0) made++;
                }
                yield return new WaitForFixedUpdate();
                d.TestDrive(1f);
                int worst = 0;
                for (float t = 0f; t < 2.5f; t += Time.deltaTime)
                {
                    yield return null;
                    if (Time.frameCount % 10 != 0) continue;
                    sim.Snapshot(out var gp, out var gs);
                    int bad = 0, n = 0;
                    Vector3 eL = d.transform.InverseTransformPoint(d.bladeEdge.position);
                    for (int i = 0; i < sim.HighWater; i++)
                    {
                        if ((gs[i] & 1u) == 0u) continue;
                        Vector3 l = d.transform.InverseTransformPoint(gp[i]);
                        // (in front of the blade's steel itself: not the bottom layer it rides over, nor what spills over its top)
                        if (Mathf.Abs(l.x) > hw * 0.8f || l.y < eL.y + 0.15f || l.y > eL.y + 0.7f) continue;
                        n++;
                        if (l.z < eL.z - 0.35f && l.z > eL.z - 2.5f) bad++;   // behind the blade's face: it went through
                    }
                    worst = Mathf.Max(worst, bad); near[run] = Mathf.Max(near[run], n);
                }
                d.TestDrive(0f);
                through[run] = worst;
                log.AppendLine($"INFO  dozer into {made} fresh grains, blade {(run == 1 ? "steel" : "not steel")}: up to {worst} grains behind the blade's face ({FPSBase.Grains.GrainPushers.PartCount} parts, {FPSBase.Grains.GrainPushers.BoxCount} boxes pushing)");
                Destroy(d.gameObject);
                for (int i = 0; i < 5; i++) yield return new WaitForFixedUpdate();
                sim.FlushAll();
            }
            Check(through[1] < 40 && through[1] < through[0] / 3 + 1, $"a dozer's blade shoves fresh grain dirt along instead of passing through it ({through[1]} grains got behind it, {through[0]} without the blade as steel)");
            FPSBase.Grains.GrainPushers.On = true;
            FPSBase.Grains.GrainArgs.GrainDirt = false;
        }

        /// <summary>Grain dirt poured over the wash plant's hopper goes into the plant (the hopper isn't steel the grains know).</summary>
        IEnumerator GrainHopperTests()
        {
            var plant = FindFirstObjectByType<WashPlant>();
            if (plant == null || plant.hopperVolume == null) { log.AppendLine("INFO  no wash plant here"); yield break; }
            FPSBase.Grains.GrainArgs.GrainDirt = true;
            var hb = plant.hopperVolume.bounds;
            var site = DigSite.At(hb.center);
            FPSBase.Grains.GrainGround.Site = site;
            var sim = FPSBase.Grains.GrainSim.Ensure();
            Check(sim != null, "grain dirt starts");
            if (sim == null) { FPSBase.Grains.GrainArgs.GrainDirt = false; yield break; }
            sim.Center(hb.center);
            for (int i = 0; i < 5; i++) yield return new WaitForFixedUpdate();
            log.AppendLine($"INFO  hopper {hb.min:0.00} .. {hb.max:0.00}, ground under it {site.SurfaceY(hb.center):0.00}, grain window covers it: {sim.Covers(hb.center, 0f)}");
            plant.hopper = default;
            float caught0 = sim.CaughtVolume; int made = 0;
            // a bucketful's worth poured from 2 m over the opening, a stream over a second
            for (int f = 0; f < 60; f++)
            {
                for (int k = 0; k < 12; k++)
                {
                    Vector3 p = new Vector3(Random.Range(hb.min.x, hb.max.x), hb.max.y + 2f, Random.Range(hb.min.z, hb.max.z)) * 1f;
                    p.x = Mathf.Lerp(hb.center.x, p.x, 0.7f); p.z = Mathf.Lerp(hb.center.z, p.z, 0.7f);
                    if (sim.SpawnRaw(p, Vector3.down * 1f, FPSBase.Grains.GrainSoil.Gravel, false, 0.5f) >= 0) made++;
                }
                yield return new WaitForFixedUpdate();
            }
            for (int i = 0; i < 120; i++) yield return new WaitForFixedUpdate();
            float poured = made * FPSBase.Grains.GrainSim.Vg, got = plant.hopper.volume;
            Check(got > poured * 0.9f, $"grains poured over the wash plant's hopper go into it ({got:0.00} of {poured:0.00} m³, {plant.hopper.gravel:0.00} gravel, {plant.hopper.goldGrams:0.0} g of gold; {sim.CaughtVolume - caught0:0.00} caught)");
            plant.hopper = default;
            sim.ClearAll();
            FPSBase.Grains.GrainArgs.GrainDirt = false;
        }

        /// <summary>
        /// Every dump truck's box on grain dirt, the articulated haulers' scow bodies too: grains dropped into the front of the
        /// box only stay there level, then the box goes up and the load lets go, slides down the floor gathering speed, pushes
        /// the tailgate open and shoots out of the back.
        /// </summary>
        /// <summary>(Nov 28 2026) "Driving with a full load of dirt in the 10 t truck, at speed I lose a bunch of my load": a loaded box driven
        /// hard across the field keeps its load, and keeps it as it leaves the grain window (kept as a count and shown as a heap).</summary>
        IEnumerator GrainDriveTests()
        {
            var site = DigSite.Instance;
            var dealer = FindFirstObjectByType<VehicleDealer>();
            FPSBase.Grains.GrainArgs.GrainDirt = true;
            FPSBase.Grains.GrainGround.Site = site;
            var sim = FPSBase.Grains.GrainSim.Ensure();
            Check(sim != null, "grain dirt starts");
            if (sim == null) { FPSBase.Grains.GrainArgs.GrainDirt = false; yield break; }
            GameObject pf = null;
            foreach (var l in dealer.listings) if (l.prefab != null && l.prefab.GetComponent<DumpPickup>() != null && (l.name.Contains("Dump Truck 10 t") || l.prefab.name.Contains("Dump Truck 10 t"))) pf = l.prefab;
            if (pf == null) { Check(false, "the 10 t dump truck is at the dealer"); yield break; }
            Vector3 at = new Vector3(20f, 0f, -70f); at.y = site.SurfaceY(at) + 1.2f;
            var tk = Instantiate(pf, at, Quaternion.identity).GetComponent<DumpPickup>();
            tk.fuel = tk.fuelCapacity;
            for (int i = 0; i < 120; i++) yield return new WaitForFixedUpdate();
            tk.load = default;
            var vol = tk.bedVolume; var vt = vol.transform;
            sim.Center(vol.bounds.center + Vector3.forward * 20f);
            for (int i = 0; i < 10; i++) yield return new WaitForFixedUpdate();
            Check(tk.GrainBed, $"10 t truck: its box is grain steel ({tk.GrainBed})");
            if (!tk.GrainBed) { Destroy(tk.gameObject); yield break; }
            // three quarters of a load, dropped in over the whole box
            Vector3 c = vol.center, sz = vol.size;
            int want = Mathf.Min(9000, Mathf.RoundToInt(tk.capacity * 0.75f / FPSBase.Grains.GrainSim.Vg)), made = 0;
            for (int f = 0; made < want && f < 600; f++)
            {
                for (int j = 0; j < 160 && made < want; j++)
                {
                    Vector3 l = new Vector3(c.x + Random.Range(-0.42f, 0.42f) * sz.x, c.y + sz.y * 0.5f + Random.Range(0.1f, 0.6f), c.z + Random.Range(-0.42f, 0.42f) * sz.z);
                    if (sim.SpawnRaw(vt.TransformPoint(l), Vector3.down, (made & 1) == 0 ? FPSBase.Grains.GrainSoil.Topsoil : FPSBase.Grains.GrainSoil.Clay, false, 0.2f) >= 0) made++;
                }
                yield return new WaitForFixedUpdate();
            }
            for (int i = 0; i < 200; i++) yield return new WaitForFixedUpdate();
            float v0 = tk.load.volume;
            log.AppendLine($"INFO  loaded: {v0:0.00} m³ of grains in the box ({made} dropped)");
            // flat out across the field, then hard on the brakes, all inside the grain window
            var rb = tk.GetComponent<Rigidbody>();
            float top = 0f, least = v0; int awakeMax = 0;
            Vector3 start = tk.transform.position;
            for (float t = 0f; t < 12f && sim.Covers(vol.bounds.center, 6f); t += Time.deltaTime)
            {
                tk.TestDrive(1f);
                top = Mathf.Max(top, rb.linearVelocity.magnitude); least = Mathf.Min(least, tk.load.volume); awakeMax = Mathf.Max(awakeMax, sim.AwakeCount);
                if ((tk.transform.position - start).magnitude > 22f) break;
                yield return null;
            }
            for (float t = 0f; t < 4f; t += Time.deltaTime) { tk.TestDrive(-1f); least = Mathf.Min(least, tk.load.volume); awakeMax = Mathf.Max(awakeMax, sim.AwakeCount); if (rb.linearVelocity.magnitude < 0.3f) break; yield return null; }
            tk.TestDrive(0f);
            for (int i = 0; i < 60; i++) yield return new WaitForFixedUpdate();
            float v1 = tk.load.volume;
            log.AppendLine($"INFO  drove {(tk.transform.position - start).magnitude:0} m, up to {top * 3.6f:0} km/h, then braked: {v1:0.00} m³ in (least {least:0.00}), up to {awakeMax} grains awake");
            Check(v1 > v0 * 0.95f, $"10 t truck: driven hard and braked, the box keeps its load ({v1:0.00} of {v0:0.00} m³, up to {top * 3.6f:0} km/h)");
            // and on out of the window at speed: the load is kept as a count, all of it
            start = tk.transform.position;
            bool banked = false;
            for (float t = 0f; t < 20f; t += Time.deltaTime)
            {
                tk.TestDrive(1f);
                if (tk.GrainBanked) { banked = true; break; }
                yield return null;
            }
            float v2 = tk.load.volume;
            tk.TestDrive(0f);
            log.AppendLine($"INFO  out of the window at {rb.linearVelocity.magnitude * 3.6f:0} km/h after {(tk.transform.position - start).magnitude:0} m: banked {banked}, {v2:0.00} m³");
            Check(banked && v2 > v1 * 0.97f, $"10 t truck: leaving the grain window at speed, the load's kept as a heap ({v2:0.00} of {v1:0.00} m³)");
            Destroy(tk.gameObject);
            FPSBase.Grains.GrainArgs.GrainDirt = false;
        }

        IEnumerator GrainBedTests()
        {
            var site = DigSite.Instance;
            var dealer = FindFirstObjectByType<VehicleDealer>();
            FPSBase.Grains.GrainArgs.GrainDirt = true;
            FPSBase.Grains.GrainGround.Site = site;
            var sim = FPSBase.Grains.GrainSim.Ensure();
            Check(sim != null, "grain dirt starts");
            if (sim == null) { FPSBase.Grains.GrainArgs.GrainDirt = false; yield break; }
            GameObject Find(string n) { foreach (var l in dealer.listings) if (l.prefab != null && l.prefab.GetComponent<DumpPickup>() != null && (l.name.Contains(n) || l.prefab.name.Contains(n))) return l.prefab; return null; }
            int k = 0;
            foreach (var nm in new[] { "Single-Axle Dump Truck", "Dump Truck 10 t", "Haul Truck 25t", "Articulated Haul Truck 50 t" })
            {
                var pf = Find(nm);
                if (pf == null) { log.AppendLine($"INFO  no {nm} at the dealer"); continue; }
                Vector3 at = new Vector3(-20f + 22f * k, 0f, -60f); k++;
                at.y = site.SurfaceY(at) + 1.2f;
                var tk = Instantiate(pf, at, Quaternion.identity).GetComponent<DumpPickup>();
                tk.fuel = tk.fuelCapacity;
                for (int i = 0; i < 120; i++) yield return new WaitForFixedUpdate();
                tk.load = default;
                var vol = tk.bedVolume; var vt = vol.transform;
                sim.Center(vol.bounds.center);
                for (int i = 0; i < 10; i++) yield return new WaitForFixedUpdate();
                Check(tk.GrainBed && tk.tailgate != null, $"{nm}: its box is grain steel, with a tailgate ({tk.GrainBed}, gate {(tk.tailgate != null ? tk.tailgate.name : "none")})");
                if (!tk.GrainBed) { Destroy(tk.gameObject); continue; }
                // the front third of the box, dropped in from just over the rim
                Vector3 c = vol.center, sz = vol.size;
                int want = Mathf.Min(10000, Mathf.RoundToInt(tk.capacity * 0.3f / FPSBase.Grains.GrainSim.Vg)), made = 0;
                for (int f = 0; made < want && f < 400; f++)
                {
                    for (int j = 0; j < 160 && made < want; j++)
                    {
                        Vector3 l = new Vector3(c.x + Random.Range(-0.4f, 0.4f) * sz.x, c.y + sz.y * 0.5f + Random.Range(0.1f, 0.6f), c.z + Random.Range(0.05f, 0.3f) * sz.z);
                        if (sim.SpawnRaw(vt.TransformPoint(l), Vector3.down, (made & 1) == 0 ? FPSBase.Grains.GrainSoil.Topsoil : FPSBase.Grains.GrainSoil.Clay, false, 0.2f) >= 0) made++;
                    }
                    yield return new WaitForFixedUpdate();
                }
                for (int i = 0; i < 150; i++) yield return new WaitForFixedUpdate();
                float v0 = tk.load.volume, put = made * FPSBase.Grains.GrainSim.Vg;
                // where the load sits along the box: the middle of the grains in the box's frame (+z toward the cab)
                float MidZ() { var gt = tk.GrainBedTool; if (gt == null) return 0f; sim.Snapshot(out var gp, out var gs); float sm = 0f; int n = 0; for (int i = 0; i < sim.HighWater; i++) { if ((gs[i] & 1u) == 0u) continue; Vector3 l = vt.InverseTransformPoint(gp[i]) - c; if (Mathf.Abs(l.x) > sz.x * 0.5f || Mathf.Abs(l.z) > sz.z * 0.5f || Mathf.Abs(l.y) > sz.y * 0.5f + 0.3f) continue; sm += l.z; n++; } return n > 0 ? sm / n / (sz.z * 0.5f) : 0f; }
                float mid0 = MidZ();
                Check(v0 > put * 0.85f && mid0 > 0.2f, $"{nm}: a third of a load dropped into the front of the box stays there ({v0:0.00} of {put:0.00} m³, its middle {mid0:0.00} of the way to the headboard)");
                yield return ShotAt(vol.bounds.center + tk.transform.right * 6f + Vector3.up * 5f, vol.bounds.center, $"Screenshots/grains_bed{k}_front.png");
                tk.gateSetting = 0;
                float startAt = -1f, emptyAt = -1f, gateMax = 0f, fastest = 0f, startTilt = 0f;
                Vector3 back0 = tk.tailgatePour.position;
                for (float t = 0f; t < 14f; t += Time.deltaTime)
                {
                    tk.SetTilt(Mathf.Min(tk.maxTilt, t / 5f * tk.maxTilt));
                    if (tk.tailgate != null) gateMax = Mathf.Max(gateMax, Quaternion.Angle(Quaternion.identity, tk.tailgate.localRotation));
                    if (startAt < 0f && tk.load.volume < v0 * 0.8f) { startAt = t; startTilt = tk.Tilt; }
                    if (Mathf.FloorToInt(t / 1f) != Mathf.FloorToInt((t - Time.deltaTime) / 1f)) log.AppendLine($"INFO    {t:0} s: tilt {tk.Tilt:0}, {tk.load.volume:0.00} m³ in, middle {MidZ():0.00}");
                    if (startAt >= 0f && emptyAt < 0f) { sim.Diag(out float mx, out _, out _, out _, out _); fastest = Mathf.Max(fastest, mx); }
                    if (emptyAt < 0f && tk.load.volume < v0 * 0.1f) emptyAt = t;
                    if (startAt >= 0f && Mathf.Abs(t - startAt - 0.6f) < Time.deltaTime) yield return ShotAt(back0 - tk.transform.forward * 7f + tk.transform.right * 6f + Vector3.up * 2f, back0, $"Screenshots/grains_bed{k}_tip.png");
                    if (emptyAt >= 0f && t > emptyAt + 1f) break;
                    yield return null;
                }
                if (tk.load.volume > v0 * 0.1f && tk.GrainBedTool != null)
                {
                    // where what stayed is: by length along the box (+1 = the headboard) and height, in the box volume's frame
                    sim.Snapshot(out var gp, out var gs); sim.SnapshotVel(out var gv);
                    var zb = new int[10]; float vs = 0f; int n = 0, asleep = 0; float ylo = 99f, yhi = -99f;
                    for (int i = 0; i < sim.HighWater; i++)
                    {
                        if ((gs[i] & 1u) == 0u) continue;
                        Vector3 l = vt.InverseTransformPoint(gp[i]) - c;
                        if (Mathf.Abs(l.x) > sz.x * 0.5f || Mathf.Abs(l.z) > sz.z * 0.5f || Mathf.Abs(l.y) > sz.y * 0.5f + 0.3f) continue;
                        zb[Mathf.Clamp(Mathf.FloorToInt((l.z / sz.z + 0.5f) * 10f), 0, 9)]++; n++; if ((gs[i] & 2u) != 0u) asleep++;
                        vs += ((Vector3)gv[i]).magnitude; ylo = Mathf.Min(ylo, l.y); yhi = Mathf.Max(yhi, l.y);
                    }
                    log.AppendLine($"INFO    stayed: {n} grains ({asleep} asleep), mean speed {(n > 0 ? vs / n : 0f):0.00} m/s, height {ylo:0.00} .. {yhi:0.00} (box half height {sz.y * 0.5f:0.00}), by length tail..head: {string.Join(" ", zb)}");
                    foreach (var bx in tk.GrainBedTool.boxes) log.AppendLine($"INFO      bed box at {bx.c:0.00} half {bx.h:0.00} turn {bx.q.eulerAngles:0}");
                    log.AppendLine($"INFO      cavity {tk.GrainBedTool.capMin:0.00} .. {tk.GrainBedTool.capMax:0.00}, carry {tk.GrainBedTool.carry}, hold {tk.GrainBedTool.hold}, let go {tk.GrainBedTool.letGo}, friction {tk.GrainBedTool.friction}");
                }
                log.AppendLine($"INFO  {nm}: {v0:0.00} m³ in the front, it let go at {startTilt:0} deg ({startAt:0.0} s), out (to a tenth) at {emptyAt:0.0} s, {tk.load.volume:0.00} left, fastest grain {fastest:0.0} m/s, the gate swung {gateMax:0} deg");
                Check(emptyAt > 0f && emptyAt - startAt < 4f && gateMax > 30f && fastest > 3f,
                    $"{nm}: tipped, the front load slides back, gathers speed and shoots out past the tailgate ({(emptyAt > 0f ? emptyAt - startAt : -1f):0.0} s from letting go to out, the fastest grain {fastest:0.0} m/s, the gate {gateMax:0} deg)");
                for (float t = 0f; t < 2f; t += Time.deltaTime) { tk.SetTilt(Mathf.Max(0f, tk.Tilt - tk.maxTilt * Time.deltaTime / 2f)); yield return null; }
                Destroy(tk.gameObject);
                yield return null;
            }
            sim.ClearAll();
            FPSBase.Grains.GrainArgs.GrainDirt = false;
        }

        /// <summary>
        /// The screen in every machine's cab: it sits in the cab in front of the driver, below the eye; its gauges warm up
        /// running and cool off; the sensitivity and mode pages change the settings (the machine's functions go at the new
        /// speed); the rear camera draws what's behind; the hour meter is kept in a save.
        /// </summary>
        IEnumerator CabScreenTests()
        {
            var site = DigSite.Instance;
            var dealer = FindFirstObjectByType<VehicleDealer>();
            int total = 0, good = 0; string bad = "";
            foreach (var l in dealer.listings)
            {
                if (l.prefab == null || l.prefab.GetComponent<VehicleBase>() == null || l.prefab.GetComponentInChildren<CabControls>(true) == null) continue;
                total++;
                var go = Instantiate(l.prefab, new Vector3(200f + total * 30f, -400f, 0f), Quaternion.identity);
                var rbx = go.GetComponent<Rigidbody>(); if (rbx != null) rbx.isKinematic = true;
                var vx = go.GetComponent<VehicleBase>();
                var sx = CabScreen.For(vx);
                var cc = go.GetComponentInChildren<CabControls>(true);
                var eyeT = vx.vehicleCamera != null && vx.vehicleCamera.seat != null ? vx.vehicleCamera.seat : cc.transform;
                Vector3 l3 = eyeT.InverseTransformPoint(sx.face.position);
                Vector3 toEye = -l3.normalized, facing = eyeT.InverseTransformDirection(-sx.face.forward);
                bool ok = l3.magnitude < 0.8f && l3.z > 0.2f && l3.y < -0.1f && Vector3.Dot(toEye, facing) > 0.95f && sx.rearCam != null;
                if (ok) good++; else bad += $"{l.name} (at {l3:0.00}, facing the eye {Vector3.Dot(toEye, facing):0.00}) ";
                Destroy(go);
                yield return null;
            }
            Check(total > 10 && good == total, $"every machine with a cab has its screen in front of the driver, below the eye, facing them, and a rear camera ({good} of {total}{(bad.Length > 0 ? ": " + bad : "")})");

            foreach (var nm in new[] { "Excavator 20 t", "Single-Axle Dump Truck" })
            {
                var pf = Prefab0(dealer, nm);
                if (pf == null) { log.AppendLine($"INFO  no {nm}"); continue; }
                Vector3 at = new Vector3(0f, 0f, -40f); at.y = site.SurfaceY(at) + 0.3f;
                var v = Instantiate(pf, at, Quaternion.Euler(0f, 30f, 0f)).GetComponent<VehicleBase>();
                var rb = v.GetComponent<Rigidbody>(); rb.isKinematic = true;
                v.fuel = v.fuelCapacity;
                yield return null;
                var s = CabScreen.For(v);
                s.testDrive = true;
                // the gauges: six and a half minutes working hard, then an hour switched off
                var g = v.Gauges; double h0 = g.hours;
                for (int i = 0; i < 900; i++) g.Step(1f, true, 0.6f, 0.7f, 1700f, v.timeScaleHours);
                Check(g.coolant > 80f && g.coolant < 100f && g.oil > g.coolant && g.hyd > 45f && g.hyd < 85f && System.Math.Abs(g.hours - h0 - 900.0 * v.timeScaleHours) < 0.001,
                    $"{nm}: a quarter of an hour run hard, the gauges warm up (coolant {g.coolant:0} °C, oil {g.oil:0} °C, hydraulic {g.hyd:0} °C, load {g.hydLoad:P0}) and the hour meter counts ({h0:0.0} to {g.hours:0.00} h)");
                float warm = g.coolant;
                for (int i = 0; i < 3600; i++) g.Step(1f, false, 0f, 0f, 0f, v.timeScaleHours);
                Check(g.coolant < warm - 30f && System.Math.Abs(g.hours - h0 - 900.0 * v.timeScaleHours) < 0.001, $"{nm}: switched off it cools ({warm:0} to {g.coolant:0} °C) and the hours stop ({g.hours:0.00} h)");
                for (int i = 0; i < 300; i++) g.Step(1f, true, 0.3f, 0.2f, 1300f, v.timeScaleHours);
                // the stats page
                s.TestOpen(true);
                s.TestPick(0, 0, 0);
                yield return null;
                string shown = s.Shown;
                Check(shown.Contains("Coolant") && shown.Contains("Engine oil") && shown.Contains("Hydraulic temp") && shown.Contains("Engine hours") && (v is DumpPickup || shown.Contains("Hydraulic load")),
                    $"{nm}: the stats page shows the temperatures, the hydraulic load and the hours ({shown.Replace("\n", " | ")})");
                yield return ShotAt(s.face.position - s.face.forward * 0.32f, s.face.position, $"Screenshots/cabscreen_{(v is DumpPickup ? "truck" : "excavator")}_stats.png");
                // the sensitivity page: the first line up one step, then back
                var kn = CabTuning.Sensitivity(v);
                string before = kn[0].show();
                s.TestPick(1, 0, +1);
                string after = kn[0].show();
                Check(before != after && s.Shown.Contains(kn[0].label), $"{nm}: on the sensitivity page, the {kn[0].label} goes from {before} to {after}");
                if (v is MiniExcavator ex)
                {
                    // the swing goes 5% quicker for the same stick
                    float rate1 = 0f, rate0 = 0f;
                    for (int pass = 0; pass < 2; pass++)
                    {
                        s.TestOpen(false);
                        float a0 = ex.SwingAngle;
                        for (int i = 0; i < 20; i++) { ex.TestControl(new MiniExcavator.Inputs { swing = 1f }); yield return null; }
                        float a1 = ex.SwingAngle; ex.TestControl(new MiniExcavator.Inputs());
                        if (pass == 0) rate1 = Mathf.Abs(Mathf.DeltaAngle(a0, a1)); else rate0 = Mathf.Abs(Mathf.DeltaAngle(a0, a1));
                        if (pass == 0) s.TestPick(1, 0, -1);
                    }
                    s.TestOpen(true);
                    log.AppendLine($"INFO  {nm}: swing over 20 frames {rate1:0.0} deg at {after}, {rate0:0.0} deg at {before}");
                }
                else s.TestPick(1, 0, -1);
                Check(kn[0].show() == before, $"{nm}: and back down ({kn[0].show()})");
                yield return ShotAt(s.face.position - s.face.forward * 0.32f, s.face.position, $"Screenshots/cabscreen_{(v is DumpPickup ? "truck" : "excavator")}_sens.png");
                // the mode page: the work mode to Power and back to Standard
                var k = CabTuning.KindOf(v);
                s.TestPick(2, 0, +1);
                bool power = CabTuning.Mode(k) == WorkMode.Power && CabTuning.Speed(v) > 1.05f && CabTuning.Fuel(v) > 1.05f;
                s.TestPick(2, 0, -1);
                Check(power && CabTuning.Mode(k) == WorkMode.Standard, $"{nm}: the mode page sets the work mode (Power: hydraulics {1.12f:0.00}x, fuel {1.15f:0.00}x; back to {CabTuning.Mode(k)})");
                if (v is DumpPickup pk)
                {
                    int gs0 = pk.gateSetting, line = CabTuning.Modes(v).FindIndex(x => x.label == "Tailgate chains");
                    s.TestPick(2, line, +1);
                    Check(line >= 0 && pk.gateSetting == (gs0 + 1) % DumpPickup.GateSettings.Length, $"{nm}: the tailgate chains can be set from the screen ({pk.GateName})");
                    pk.gateSetting = gs0;
                }
                s.TestOpen(false);
                // the rear camera: in the cab view, the screen shows what's behind
                var vc = v.vehicleCamera;
                if (vc != null) vc.TestCabView(true);
                int rf0 = s.RearFrames;
                for (int i = 0; i < 12; i++) yield return null;
                float lum = 0f;
                if (s.rearTex != null)
                {
                    var prev = RenderTexture.active; RenderTexture.active = s.rearTex;
                    var tex = new Texture2D(s.rearTex.width, s.rearTex.height, TextureFormat.RGB24, false);
                    tex.ReadPixels(new Rect(0, 0, s.rearTex.width, s.rearTex.height), 0, 0); tex.Apply();
                    RenderTexture.active = prev;
                    foreach (var c in tex.GetPixels(0, 0, tex.width, tex.height)) lum += c.grayscale;
                    lum /= tex.width * tex.height; Destroy(tex);
                }
                Check(s.RearFrames > rf0 && lum > 0.03f, $"{nm}: driving, the screen shows the rear camera ({s.RearFrames - rf0} frames drawn, brightness {lum:0.00}; camera at {v.transform.InverseTransformPoint(s.rearCam.transform.position):0.0})");
                yield return ShotAt(s.face.position - s.face.forward * 0.32f, s.face.position, $"Screenshots/cabscreen_{(v is DumpPickup ? "truck" : "excavator")}_rear.png");
                Vector3 rc = s.rearCam.transform.position;
                yield return ShotAt(rc - s.rearCam.transform.forward * 4f + Vector3.up * 2f + v.transform.right * 2f, rc, $"Screenshots/cabscreen_{(v is DumpPickup ? "truck" : "excavator")}_camera.png");
                if (vc != null) vc.TestCabView(false);
                // kept in a save: the hour meter and how warm it was
                double hh = g.hours;
                v.LoadGauges(hh + 12.5, 70f, 75f, 40f);
                Check(System.Math.Abs(v.Gauges.hours - hh - 12.5) < 1e-6 && v.Gauges.coolant == 70f, $"{nm}: a save puts the hour meter back ({v.Gauges.hours:0.0} h)");
                s.testDrive = false;
                Destroy(v.gameObject);
                yield return null;
            }
            Check(!CabScreen.IsOpen && !Controls.ScreenHeld, "the screen let go of the controls");
        }

        /// <summary>Unbroken ground (m³ above a floor 10 m down) in a square round a point (for the books).</summary>
        static float NativeVolume(DigSite site, Vector3 c, float half)
        {
            float v = 0f, a = site.Cell * site.Cell;
            for (float x = -half; x < half; x += site.Cell) for (float z = -half; z < half; z += site.Cell)
                v += (site.NativeY(c + new Vector3(x, 0f, z)) - (c.y - 10f)) * a;
            return v;
        }

        /// <summary>
        /// Groundbreak's excavator: the 20 t idling, then biting deep into the ground. The dig takes more than the
        /// hydraulics' power, so the rams slow, the pressure goes to the relief setting, the diesel lugs (the revs drop under
        /// the load, its note opens up), the pump whine climbs, and the exhaust goes from a thin grey haze to black puffs.
        /// Without the power limit (the old way) the arm digs at full speed. The bucket still fills.
        /// </summary>
        IEnumerator ExcavatorLoadTests()
        {
            var site = DigSite.Instance;
            var dealer = FindFirstObjectByType<VehicleDealer>();
            EngineAudio.TestRunning = true;
            // the synthesised voice off the audio thread: quiet at idle, louder and brighter under load, never broken
            var idleT = new DieselSynth.Targets { fireHz = 47.5f, lowpassHz = 322f, noise = 0.25f, turboHz = 3890f, turbo = 0f, whineHz = 427f, whine = 0f, relief = 0f, level = 0.22f * EngineAudio.SynthGain };
            var loadT = new DieselSynth.Targets { fireHz = 82f, lowpassHz = 1330f, noise = 0.85f, turboHz = 5420f, turbo = 0.015f, whineHz = 722f, whine = 0.08f, relief = 0.05f, level = 0.57f * EngineAudio.SynthGain };
            DieselSynth.RenderOffline(idleT, 1f, 48000, out float rmsIdle);
            var dl = DieselSynth.RenderOffline(loadT, 1f, 48000, out float rmsLoad);
            bool finite = true; foreach (var x in dl) if (float.IsNaN(x) || float.IsInfinity(x) || Mathf.Abs(x) > 1.001f) { finite = false; break; }
            var oldIdle = Resources.Load<AudioClip>("Audio/SFX/diesel_idle");
            float oldRms = 0f;
            if (oldIdle != null && oldIdle.loadType == AudioClipLoadType.DecompressOnLoad)
            {
                var od = new float[Mathf.Min(oldIdle.samples, 48000) * oldIdle.channels]; oldIdle.GetData(od, 0);
                double q = 0; foreach (var x in od) q += x * x; oldRms = Mathf.Sqrt((float)(q / Mathf.Max(1, od.Length))) * 0.26f;
            }
            log.AppendLine($"INFO  excavator voice: rms idle {rmsIdle:0.000}, flat out {rmsLoad:0.000} (the old idle recording plays at {oldRms:0.000})");
            Check(finite && rmsIdle > 0.01f && rmsLoad > rmsIdle * 1.4f, $"Groundbreak's excavator voice: louder flat out than at idle ({rmsIdle:0.000} -> {rmsLoad:0.000} rms), no broken samples");

            MiniExcavator Spawn(string n, Vector3 at)
            {
                var ex = Instantiate(Prefab0(dealer, n), at, Quaternion.identity).GetComponent<MiniExcavator>();
                var body = ex.GetComponent<Rigidbody>(); body.isKinematic = true;
                ex.transform.SetPositionAndRotation(at, Quaternion.identity);
                ex.bucketLoad = default; ex.fuel = ex.fuelCapacity;
                Physics.SyncTransforms();
                return ex;
            }
            float P(float err, float band) => Mathf.Clamp(err / band, -1f, 1f);
            IEnumerator To(MiniExcavator e, float boom, float stick, float bucket, float secs)
            {
                for (float t = 0f; t < secs; t += Time.deltaTime)
                {
                    float eb = boom - e.BoomAngle, es = stick - e.StickAngle, ek = bucket - e.BucketAngle;
                    if (Mathf.Abs(eb) < 1.5f && Mathf.Abs(es) < 2f && Mathf.Abs(ek) < 3f) break;
                    e.TestControl(new MiniExcavator.Inputs { boom = P(eb, 6f), stick = P(es, 8f), bucket = P(ek, 10f) });
                    yield return null;
                }
                e.TestControl(new MiniExcavator.Inputs());
            }
            float slowest = 1f, peakP = 0f, minRpm = 9999f, maxLoad = 0f, darkest = 1f, maxWhine = 0f, maxLp = 0f, stickRate = 0f, got = 0f;
            int relief = 0, puffs0 = 0, puffsDig = 0; float digSecs = 0f;
            IEnumerator Bite(MiniExcavator e, bool shoot)
            {
                var sm = e.GetComponent<ExhaustSmoke>();
                e.SetPose(10f, -70f, 0f, 0f);
                yield return To(e, 10f, -70f, 0f, 3f);
                for (float t = 0f; t < 4f && !site.IsUnderground(e.bucketTip.position + Vector3.down * 0.45f * e.sizeScale); t += Time.deltaTime) { e.TestControl(new MiniExcavator.Inputs { boom = -1f }); yield return null; }
                puffs0 = sm != null ? sm.Puffs : 0;
                float s0 = e.StickAngle, t0 = Time.time; bool shot = false;
                for (float t = 0f; t < 4f && e.bucketLoad.volume < e.bucketCapacity * 1.05f; t += Time.deltaTime)
                {
                    e.TestControl(new MiniExcavator.Inputs { stick = -1f, bucket = -0.5f, boom = -0.3f });
                    yield return null;
                    var en = e.Engine;
                    slowest = Mathf.Min(slowest, e.DigSlow); peakP = Mathf.Max(peakP, e.HydPressure);
                    if (e.ReliefBlowing) relief++;
                    if (en != null && t > 0.5f) { minRpm = Mathf.Min(minRpm, en.Rpm); maxLoad = Mathf.Max(maxLoad, en.EngineLoad); maxWhine = Mathf.Max(maxWhine, en.LastTargets.whineHz); maxLp = Mathf.Max(maxLp, en.LastTargets.lowpassHz); }
                    if (sm != null && sm.Puffs > puffs0 && t > 0.6f) darkest = Mathf.Min(darkest, sm.LastGrey);
                    if (shoot && !shot && t > 1.2f && e.exhaust != null)
                    {
                        shot = true;
                        Vector3 st = e.exhaust.position;
                        yield return ShotAt(st + e.transform.right * 4f - e.transform.forward * 5f + Vector3.up * 1.5f, st + Vector3.up * 1.2f, "Screenshots/exhaust_dig.png");
                    }
                }
                digSecs = Time.time - t0;
                stickRate = Mathf.Abs(Mathf.DeltaAngle(s0, e.StickAngle)) / Mathf.Max(0.05f, digSecs);
                puffsDig = sm != null ? sm.Puffs - puffs0 : 0;
                got = e.bucketLoad.volume;
                e.TestControl(new MiniExcavator.Inputs());
            }

            var e20 = Spawn("20 t", new Vector3(46f, 0f, -60f) + Vector3.up * site.SurfaceY(new Vector3(46f, 0f, -60f)));
            for (int i = 0; i < 10; i++) yield return new WaitForFixedUpdate();
            var smoke = e20.GetComponent<ExhaustSmoke>();
            Check(smoke != null && e20.exhaust != null, "the 20 t has its exhaust stack's top marked and smoke on it");
            // idle: auto-idle revs, a thin light haze
            e20.TestControl(new MiniExcavator.Inputs());
            int p0 = smoke != null ? smoke.Puffs : 0;
            for (float t = 0f; t < 2.5f; t += Time.deltaTime) yield return null;
            var eng = e20.Engine;
            float idleRpm = eng != null ? eng.Rpm : 0f, idleGrey = smoke != null ? smoke.LastGrey : 0f;
            float idleWhine = eng != null ? eng.LastTargets.whineHz : 0f, idleLp = eng != null ? eng.LastTargets.lowpassHz : 0f;
            float idleRate = smoke != null ? (smoke.Puffs - p0) / 2.5f : 0f;
            Check(eng != null && eng.UsingSynth, "the excavators use Groundbreak's live diesel and hydraulics");
            Check(Mathf.Abs(idleRpm - 950f) < 80f && idleGrey > 0.4f && idleRate > 4f, $"idling, the 20 t ticks over at {idleRpm:0} rpm with a thin grey haze out of the stack (grey {idleGrey:0.00}, {idleRate:0.0} puffs a second)");
            var ps = smoke != null ? smoke.System : null;
            var rr = ps != null ? ps.GetComponent<ParticleSystemRenderer>() : null;
            Check(rr != null && rr.sharedMaterial != null && rr.sharedMaterial.shader.name == "DownAndDirty/ExhaustSmoke" && rr.sharedMaterial.shader.isSupported, $"the exhaust smoke draws with its own soft smoke shader ({(rr != null && rr.sharedMaterial != null ? rr.sharedMaterial.shader.name : "none")})");
            // free air: the arm swings through nothing, nothing holds it back
            e20.SetPose(40f, -60f, -60f, 0f);
            float freeSlow = 1f;
            for (float t = 0f; t < 1f; t += Time.deltaTime) { e20.TestControl(new MiniExcavator.Inputs { stick = -1f }); yield return null; freeSlow = Mathf.Min(freeSlow, e20.DigSlow); }
            e20.TestControl(new MiniExcavator.Inputs());
            Check(freeSlow > 0.99f, $"in the air the arm moves at full speed (slowed to {freeSlow:0.00})");
            yield return Bite(e20, true);
            float rate1 = stickRate, got1 = got, secs1 = digSecs;
            log.AppendLine($"INFO  20 t deep bite: rams slowed to {slowest:0.00}, pressure {peakP:0.00}, relief valve {relief} frames, revs {minRpm:0} (idle {idleRpm:0}), load {maxLoad:0.00}, whine {idleWhine:0} -> {maxWhine:0} Hz, note filter {idleLp:0} -> {maxLp:0} Hz, smoke grey {idleGrey:0.00} -> {darkest:0.00}, {puffsDig / Mathf.Max(0.1f, secs1):0.0} puffs a second, stick {rate1:0.0} deg/s, {got1:0.00} of {e20.bucketCapacity:0.00} m3 in {secs1:0.0} s");
            Check(slowest < 0.85f, $"a deep bite takes more than the hydraulics have: the rams slow ({slowest:0.00} of full speed)");
            Check(peakP > 0.95f && relief > 0, $"digging flat out the pressure is at the relief setting ({peakP:0.00}) and the relief valve blows ({relief} frames)");
            Check(maxLoad > 0.7f && minRpm < 1800f - 80f && minRpm > idleRpm, $"the diesel loads up and lugs: {maxLoad:0.00} load, the revs pulled down to {minRpm:0} rpm");
            Check(maxWhine > idleWhine + 150f && maxLp > idleLp * 2f, $"the pump whine climbs ({idleWhine:0} -> {maxWhine:0} Hz) and the diesel's note opens up ({idleLp:0} -> {maxLp:0} Hz)");
            Check(darkest < 0.25f && puffsDig / Mathf.Max(0.1f, secs1) > idleRate * 1.8f, $"the exhaust goes from grey haze to black puffs (grey {idleGrey:0.00} -> {darkest:0.00}), puffing faster");
            Check(got1 > e20.bucketCapacity * 0.6f, $"the slowed bucket still fills ({got1:0.00} of {e20.bucketCapacity:0.00} m3)");
            Destroy(e20.gameObject);
            for (int i = 0; i < 5; i++) yield return new WaitForFixedUpdate();
            // the old way: no power limit, the same bite at full speed
            MiniExcavator.PowerLimit = false;
            slowest = 1f; peakP = 0f; relief = 0;
            var eOld = Spawn("20 t", new Vector3(30f, 0f, -60f) + Vector3.up * site.SurfaceY(new Vector3(30f, 0f, -60f)));
            for (int i = 0; i < 10; i++) yield return new WaitForFixedUpdate();
            yield return Bite(eOld, false);
            MiniExcavator.PowerLimit = true;
            log.AppendLine($"INFO  20 t deep bite, no power limit: stick {stickRate:0.0} deg/s, {got:0.00} m3 in {digSecs:0.0} s");
            Check(stickRate > rate1 * 1.15f, $"without the power limit the arm dug at full speed ({stickRate:0.0} deg/s against {rate1:0.0})");
            Destroy(eOld.gameObject);
            // every excavator gets its smoke
            int with = 0, all = 0; string missing = "";
            foreach (var l in dealer.listings)
            {
                if (l.prefab == null || l.prefab.GetComponent<MiniExcavator>() == null) continue;
                all++;
                var ex = Instantiate(l.prefab, new Vector3(0f, -60f - all * 8f, 0f), Quaternion.identity).GetComponent<MiniExcavator>();
                ex.GetComponent<Rigidbody>().isKinematic = true;
                yield return null; yield return null;
                if (ex.GetComponent<ExhaustSmoke>() != null && ex.exhaust != null) with++; else missing += l.name + " ";
                Destroy(ex.gameObject);
            }
            Check(all > 0 && with == all, $"every excavator smokes out of its stack ({with} of {all}{(missing.Length > 0 ? ": not " + missing : "")})");
            EngineAudio.TestRunning = false;
            for (int i = 0; i < 5; i++) yield return new WaitForFixedUpdate();
        }

        IEnumerator MenuDigTests()
        {
            var site = DigSite.Instance;
            var dealer = FindFirstObjectByType<VehicleDealer>();
            GameObject prefab = null;
            foreach (var l in dealer.listings) if (l.prefab != null && l.prefab.GetComponent<ExcavatorLinkage>() != null && l.name.Contains("20")) prefab = l.prefab;
            var e = Instantiate(prefab, new Vector3(0f, -50f, 0f), Quaternion.identity).GetComponent<MiniExcavator>();
            var rb = e.GetComponent<Rigidbody>();
            Vector3 at = new Vector3(30f, 0f, -120f); at.y = site.SurfaceY(at);
            rb.isKinematic = true;
            e.transform.SetPositionAndRotation(at, Quaternion.identity);
            e.SetPose(10f, -70f, 0f, 0f);
            DirtGrains.RodeIn = 0; DirtGrains.RodeFor = 0f; float minGot = 99f;
            e.bucketLoad = default;
            Physics.SyncTransforms();
            for (int i = 0; i < 5; i++) yield return null;
            float cap = e.bucketCapacity;
            float P(float err, float band) => Mathf.Clamp(err / band, -1f, 1f);
            IEnumerator To(float boom, float stick, float bucket, float swing, float secs)
            {
                for (float t = 0f; t < secs; t += Time.deltaTime)
                {
                    float eb = boom - e.BoomAngle, es = stick - e.StickAngle, ek = bucket - e.BucketAngle, ew = Mathf.DeltaAngle(e.SwingAngle, swing);
                    if (Mathf.Abs(eb) < 1.5f && Mathf.Abs(es) < 2f && Mathf.Abs(ek) < 3f && Mathf.Abs(ew) < 1.5f) break;
                    e.TestControl(new MiniExcavator.Inputs { boom = P(eb, 6f), stick = P(es, 8f), bucket = P(ek, 10f), swing = P(ew, 10f) });
                    yield return null;
                }
                e.TestControl(new MiniExcavator.Inputs());
            }
            IEnumerator Hold(MiniExcavator.Inputs i, float secs, System.Func<bool> until = null)
            {
                for (float t = 0f; t < secs && (until == null || !until()); t += Time.deltaTime) { e.TestControl(i); yield return null; }
                e.TestControl(new MiniExcavator.Inputs());
            }
            float worst = 0f, worstMound = 0f, worstLive = 0f; string worstLiveAt = "";
            watching = true; watchTip = e.bucketTip; StartCoroutine(SpikeWatch());
            for (int cyc = 0; cyc < 6; cyc++)
            {
                watchSpike = 0f; watchPhase = "lining up";
                yield return To(10f, -70f, 0f, 0f, 3f);
                watchPhase = "lowering the boom";
                yield return Hold(new MiniExcavator.Inputs { boom = -1f }, 4f, () => site.IsUnderground(e.bucketTip.position + Vector3.down * 0.25f * e.sizeScale));
                float t0c = Time.time;
                watchPhase = "crowding in";
                yield return Hold(new MiniExcavator.Inputs { stick = -1f, bucket = -0.6f, boom = -0.15f }, 5f, () => e.bucketLoad.volume >= cap * 0.95f);
                float crowdSecs = Time.time - t0c, atCrowd = e.bucketLoad.volume;
                watchPhase = "curling and lifting out";
                yield return Hold(new MiniExcavator.Inputs { bucket = -1f, boom = 1f }, 2.2f);
                watchPhase = "swinging away";
                float got = e.bucketLoad.volume;
                log.AppendLine($"INFO    crowding {crowdSecs:0.0} s to {atCrowd:0.00} m³");
                log.AppendLine($"INFO    so far: cut {e.StatCut:0.00}, onto the lip {e.StatLip:0.00}, caught {e.StatCaught:0.00}, straight in {e.StatDirect:0.00}, shoved aside {e.StatShoved:0.00} m³; {DirtGrains.Live} clods out; lip points in the mouth {e.StatLipIn}, not {e.StatLipOut}; scooping with the mouth facing down {e.StatMouthDown} frames");
                { var bx = e.GetComponentInChildren<ClumpContainer>(); if (bx != null) log.AppendLine($"INFO    bucket tip: {bx.Explain(e.bucketTip.position)}; box centre {bx.Explain(bx.BoxCenter)}"); }
                yield return To(44f, -40f, -130f, e.SwingAngle, 2.5f);
                yield return To(44f, -40f, -130f, 90f, 4f);
                yield return To(44f, -40f, 18f, 90f, 2f);
                yield return Hold(new MiniExcavator.Inputs(), 2.5f, () => e.bucketLoad.volume < cap * 0.03f);
                yield return To(44f, -40f, -40f, 90f, 1.5f);
                yield return To(44f, -70f, -40f, 0f, 4f);
                // the tallest point standing up over everything round it (8 ways, two squares out), in front of the machine
                float c = site.Cell, spike = 0f, r2 = 2f * c; Vector3 sp = at;
                for (float x = -4f; x <= 4f; x += c)
                    for (float z = 2f; z <= 14f; z += c)
                    {
                        Vector3 p = at + e.transform.right * x + e.transform.forward * z;
                        float hh = site.SurfaceY(p), nb = float.MinValue;
                        for (int a = 0; a < 8; a++)
                        {
                            float ang = a * Mathf.PI / 4f;
                            nb = Mathf.Max(nb, site.SurfaceY(p + new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * r2));
                        }
                        if (hh - nb > spike) { spike = hh - nb; sp = p; }
                    }
                worst = Mathf.Max(worst, spike);
                // how steep the dirt stands at the steepest square near the trench
                float steep = 0f; Vector3 stAt = at;
                for (float x = -4f; x <= 4f; x += c)
                    for (float z = 2f; z <= 14f; z += c)
                    {
                        Vector3 p = at + e.transform.right * x + e.transform.forward * z;
                        if (site.SurfaceY(p) - site.NativeY(p) < 0.05f) continue; // (only loose dirt: a dug wall may stand)
                        float hh = site.SurfaceY(p);
                        for (int a = 0; a < 4; a++)
                        {
                            float ang = a * Mathf.PI / 2f;
                            float s = Mathf.Atan2(hh - site.SurfaceY(p + new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * c), c) * Mathf.Rad2Deg;
                            if (s > steep) { steep = s; stAt = p; }
                        }
                    }
                Vector3 lp = sp - at;
                float mound = 0f, heapVol = 0f; Vector3 mAt = at;
                for (float x = -4f; x <= 4f; x += c)
                    for (float z = 1f; z <= 14f; z += c)
                    {
                        Vector3 p = at + e.transform.right * x + e.transform.forward * z;
                        float hh = site.SurfaceY(p) - site.OriginalY(p);
                        if (hh > 0f) heapVol += hh * c * c;
                        if (hh > mound) { mound = hh; mAt = p; }
                    }
                worstMound = Mathf.Max(worstMound, mound);
                log.AppendLine($"INFO    tallest spike at any moment of the cycle: {watchSpike:0.00} m ({watchWhen}; loose dirt there {watchLoose:0.00} m deep)");
                if (watchSpike > worstLive) { worstLive = watchSpike; worstLiveAt = watchWhen; }
                log.AppendLine($"INFO    mound {mound:0.00} m above the ground ({heapVol:0.00} m³ above it in all) at {Vector3.Dot(mAt - at, e.transform.forward):0.0} out, {Vector3.Dot(mAt - at, e.transform.right):0.0} across");
                minGot = Mathf.Min(minGot, got);
                log.AppendLine($"INFO  menu dig cycle {cyc + 1}: scooped {got:0.00} of {cap:0.00} m³; tallest spike {spike:0.00} m at {Vector3.Dot(lp, e.transform.right):0.0} across, {Vector3.Dot(lp, e.transform.forward):0.0} out (loose {site.SurfaceY(sp) - site.NativeY(sp):0.00} m, packed {site.PackedAt(sp):0.00}); steepest loose dirt {steep:0} deg at {Vector3.Dot(stAt - at, e.transform.forward):0.0} out (packed {site.PackedAt(stAt):0.00}), {DirtGrains.Live} clods about");
            }
            watching = false;
            float rode = DirtGrains.RodeIn > 0 ? DirtGrains.RodeFor / DirtGrains.RodeIn : 0f;
            log.AppendLine($"INFO  menu dig: {DirtGrains.RodeIn} clods rode in over the lip, {rode:0.00} s each on average");
            if (MiniExcavator.LipRides) Check(rode > 0.08f && minGot > 0.9f, $"the dirt the teeth cut rides in over the lip as the bucket comes on under it, it doesn't jump in ({rode:0.00} s on the lip on average, every bucket filled to {minGot:0.00} m³ or more)");
            Check(worst < 0.2f, $"the menu's 20 t digging the same spot again and again leaves no spikes of dirt ({worst * 100f:0} cm tallest)");
            Check(worstLive < 0.3f, $"and no spike of dirt stands up round its bucket at any moment while it digs ({worstLive * 100f:0} cm tallest, {worstLiveAt})");
            // (it used to heap what it cut and couldn't hold in front of its mouth, cut it again and heap it again, into
            // a pointed mound 0.7 m tall)
            // (dug out of the bank the dirt swells, so the same digging stands a little taller)
            Check(worstMound < (DigSite.SoilSwell ? 0.65f : 0.5f), $"the menu's 20 t digging leaves no tall mound by the trench ({worstMound:0.00} m tallest above the ground)");
            Destroy(e.gameObject);
            yield return null;
        }

        IEnumerator DigCycleTests()
        {
            var site = DigSite.Instance;
            var dealer = FindFirstObjectByType<VehicleDealer>();
            var machines = new System.Collections.Generic.List<MiniExcavator>();
            var made = new System.Collections.Generic.List<GameObject>();
            var mini = FindFirstObjectByType<MiniExcavator>();
            if (mini != null) machines.Add(mini);
            if (dealer != null)
                foreach (var l in dealer.listings)
                    if (l.prefab != null && l.prefab.GetComponent<ExcavatorLinkage>() != null && (l.name.Contains("20") || l.name.Contains("50") || l.name.Contains("90") || l.name.Contains("5 t")))
                    {
                        var go = Instantiate(l.prefab, new Vector3(0f, -50f, 0f), Quaternion.identity);
                        made.Add(go); machines.Add(go.GetComponent<MiniExcavator>());
                    }
            for (int k = 0; k < machines.Count; k++)
            {
                var e = machines[k];
                var rb = e.GetComponent<Rigidbody>();
                Vector3 at = new Vector3(30f + k * 22f, 0f, -120f); at.y = site.SurfaceY(at);
                rb.isKinematic = true;
                e.transform.SetPositionAndRotation(at, Quaternion.identity);
                e.SetPose(10f, -70f, 0f, 0f);
                e.bucketLoad = default;
                Physics.SyncTransforms();
                for (int i = 0; i < 5; i++) yield return null;
                var cc = e.GetComponent<ClumpContainer>();
                float sp0 = cc != null ? cc.Spilled : 0f;
                DirtGrains.ResetStats(); float worstMs = 0f; int fr0 = Time.frameCount; float tStart = Time.realtimeSinceStartup;
                // 1. boom down until the teeth are in the ground
                for (float t = 0f; t < 6f && !site.IsUnderground(e.bucketTip.position + Vector3.down * 0.25f * e.sizeScale); t += Time.deltaTime)
                {
                    e.TestControl(new MiniExcavator.Inputs { boom = -1f });
                    yield return null;
                }
                // 2. crowd: stick in and curl, boom easing down a little
                float peak = 0f;
                for (float t = 0f; t < 5f && e.bucketLoad.volume < e.bucketCapacity * 0.98f; t += Time.deltaTime)
                {
                    e.TestControl(new MiniExcavator.Inputs { stick = -1f, bucket = -0.6f, boom = -0.15f });
                    peak = Mathf.Max(peak, e.bucketLoad.volume);
                    yield return null;
                }
                // 3. curl fully and lift out
                for (float t = 0f; t < 4f; t += Time.deltaTime)
                {
                    e.TestControl(new MiniExcavator.Inputs { bucket = -1f, boom = 1f });
                    peak = Mathf.Max(peak, e.bucketLoad.volume);
                    yield return null;
                }
                // 4. swing over and hold
                for (float t = 0f; t < 2.5f; t += Time.deltaTime)
                {
                    e.TestControl(new MiniExcavator.Inputs { swing = 1f });
                    yield return null;
                }
                e.TestControl(new MiniExcavator.Inputs());
                {
                    // spikes: no point of dirt sticks up over everything round it (8 ways, two squares out) steeper
                    // than a heap stands (a trench edge or a slope has something as high next to it, a spike doesn't)
                    float c = site.Cell, spike = 0f; Vector3 sp = e.bucketTip.position, around = Vector3.Lerp(at, e.bucketTip.position, 0.5f);
                    float half = 4f * e.sizeScale, r2 = 2f * c;
                    for (float x = -half; x <= half; x += c)
                        for (float z = -half; z <= half; z += c)
                        {
                            Vector3 p = around + new Vector3(x, 0f, z);
                            float hh = site.SurfaceY(p), nb = float.MinValue;
                            for (int a = 0; a < 8; a++)
                            {
                                float ang = a * Mathf.PI / 4f;
                                nb = Mathf.Max(nb, site.SurfaceY(p + new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * r2));
                            }
                            if (hh - nb > spike) { spike = hh - nb; sp = p; }
                        }
                    log.AppendLine($"INFO  dig cycle {e.displayName}: tallest spike of dirt {spike:0.00} m over the squares round it at {sp - at} (loose dirt there {site.SurfaceY(sp) - site.NativeY(sp):0.00} m deep)");
                    Check(spike < 0.2f,$"{e.displayName}: digging leaves no spikes of dirt ({spike * 100f:0} cm tallest)");
                }
                Vector3 mw = cc != null ? e.bucketLoadVisual.parent.rotation * cc.mouth : Vector3.zero;
                float kept = peak > 0f ? e.bucketLoad.volume / peak : 0f;
                log.AppendLine($"INFO  dig cycle {e.displayName} clods: up to {DirtGrains.MostLive} at once, fastest up {DirtGrains.MaxUp:0.0} m/s ({DirtGrains.MaxUpWhat}), lifted out of the ground up to {DirtGrains.MaxLift:0.00} m in a step ({DirtGrains.MaxLiftWhat}), {(Time.frameCount - fr0) / Mathf.Max(0.01f, Time.realtimeSinceStartup - tStart):0} fps");
                Check(DirtGrains.MaxUp < 6f && DirtGrains.MaxLift < 1f, $"{e.displayName}: digging doesn't fling clods up ({DirtGrains.MaxUp:0.0} m/s fastest, {DirtGrains.MaxLift:0.00} m jump)");
                log.AppendLine($"INFO  dig cycle {e.displayName}: bucket shell {e.ShellPoints} points ({e.TeethPoints} at the teeth), {e.Stalls} stalls against the ground; peak {peak:0.000} m3 of {e.bucketCapacity:0.00}, kept {e.bucketLoad.volume:0.000}, spilled {(cc != null ? cc.Spilled - sp0 : 0f):0.000}, clumps {(cc != null ? cc.Count : 0)}, mouth {mw}");
                Check(peak > e.bucketCapacity * 0.6f, $"{e.displayName}: a dig cycle fills the bucket ({peak / e.bucketCapacity * 100f:0}%)");
                Check(kept > 0.85f, $"{e.displayName}: the dirt stays in the bucket while lifting and swinging ({kept * 100f:0}% kept)");
                yield return ShotAt(e.bucketTip.position + e.transform.right * 3f * e.sizeScale + Vector3.up * 1.5f * e.sizeScale - e.transform.forward * 1.5f * e.sizeScale,
                    e.bucketTip.position, $"Screenshots/dig_cycle_{k}.png");
                e.TestControl(null);
                e.bucketLoad = default;
                if (e.displayName.Contains("20") || e.displayName.Contains("50") || e.displayName.Contains("90")) yield return FullBucketDrag(e, site, at + Vector3.forward * 14f * Mathf.Max(1f, e.sizeScale));
                if (e.displayName.Contains("20"))
                {
                    // the same drag the old way (spilled off the back of the bucket), for comparison
                    MiniExcavator.HeapAhead = false;
                    yield return FullBucketDrag(e, site, at + Vector3.forward * 34f);
                    MiniExcavator.HeapAhead = true;
                }
            }
            foreach (var go in made) Destroy(go);
        }

        float lastDragRefill;
        /// <summary>A full bucket dragged in with the stick keeps going: it cuts and pulls the dirt along in front of it instead of stalling.</summary>
        IEnumerator FullBucketDrag(MiniExcavator e, DigSite site, Vector3 at)
        {
            var rb = e.GetComponent<Rigidbody>();
            at.y = site.SurfaceY(at);
            rb.isKinematic = true;
            // (teleported: no smoothing from where it was, or the bucket is still back in the last test's hole for a
            // frame or two and the drag measured from there)
            var interp = rb.interpolation; rb.interpolation = RigidbodyInterpolation.None;
            e.transform.SetPositionAndRotation(at, Quaternion.identity);
            rb.position = at; rb.rotation = Quaternion.identity;
            e.SetPose(10f, -70f, 0f, 0f);
            Physics.SyncTransforms();
            for (int i = 0; i < 5; i++) yield return null;
            e.bucketLoad = new MaterialLoad(e.bucketCapacity, 0f);
            for (float t = 0f; t < 6f && !site.IsUnderground(e.bucketTip.position + Vector3.down * 0.25f * e.sizeScale); t += Time.deltaTime)
            {
                e.TestControl(new MiniExcavator.Inputs { boom = -1f });
                e.bucketLoad = new MaterialLoad(e.bucketCapacity, 0f);
                yield return null;
            }
            yield return new WaitForFixedUpdate();
            Vector3 p0 = e.bucketTip.position; int st0 = e.Stalls;
            Vector3 mid = Vector3.Lerp(p0, e.transform.position, 0.3f);
            float g0 = site.SurfaceY(mid);
            // the ditch it digs on the way in: a line of spots from the start towards the machine, the lowest each got
            var line = new Vector3[16]; var low = new float[16];
            Vector3 toward = Vector3.ProjectOnPlane(e.transform.position - p0, Vector3.up).normalized;
            for (int i = 0; i < line.Length; i++) { line[i] = p0 + toward * (i * 0.25f * e.sizeScale); low[i] = site.SurfaceY(line[i]); }
            float drag = 0f, heaped = 0f;
            for (float t = 0f; t < 4f; t += Time.deltaTime)
            {
                e.TestControl(new MiniExcavator.Inputs { stick = -1f, boom = -0.1f });
                yield return null;
                drag = Mathf.Max(drag, e.HeapDrag); heaped += e.LastHeaped;
                for (int i = 0; i < line.Length; i++) low[i] = Mathf.Min(low[i], site.SurfaceY(line[i]));
            }
            e.TestControl(null);
            Vector3 p1 = e.bucketTip.position;
            // behind where the bucket ended up (spots it has gone past by more than its own length): filled back in?
            float refill = 0f; int behind = 0; Vector3 dir = Vector3.ProjectOnPlane(p0 - p1, Vector3.up).normalized;
            for (int i = 0; i < line.Length; i++)
                if (Vector3.Dot(line[i] - p1, dir) > 0.7f * e.sizeScale) { refill = Mathf.Max(refill, site.SurfaceY(line[i]) - low[i]); behind++; }
            log.AppendLine($"INFO  full bucket drag {e.displayName}{(MiniExcavator.HeapAhead ? "" : " (OLD: spilled off the back)")}: heap shoved along {heaped:0.00} m3, arm held back up to {drag * 100f:0}%, ditch behind filled back in by up to {refill:0.00} m over {behind} spots");
            if (!MiniExcavator.HeapAhead)
            {
                // against the old way: a fraction of what used to fall back into the ditch
                // (only if the old way got its bucket past where it dug: stalled short of it, there's nothing behind to compare)
                if (behind > 0) Check(lastDragRefill < Mathf.Max(0.15f, refill * 0.25f), $"{e.displayName}: pulling a full bucket in barely fills the ditch behind it ({lastDragRefill:0.00} m, against {refill:0.00} m spilling it off the back the old way)");
                else log.AppendLine($"INFO  {e.displayName}: the old-way drag didn't get past its own ditch, nothing to compare");
                e.bucketLoad = default; rb.interpolation = interp; yield break;
            }
            lastDragRefill = refill;
            Check(behind == 0 || refill < 0.6f * e.sizeScale, $"{e.displayName}: pulling a full bucket in doesn't bury the ditch behind it ({refill:0.00} m)");
            Check(heaped <= 0f || drag > 0.1f, $"{e.displayName}: dragging a heap with a full bucket holds the arm back ({drag * 100f:0}%)");
            float pulled = Vector3.ProjectOnPlane(p0 - p1, Vector3.up).magnitude, cutDown = g0 - site.SurfaceY(mid);
            log.AppendLine($"INFO  full bucket drag {e.displayName}: tip pulled {pulled:0.00} m, ground at mid-path {cutDown:+0.00;-0.00} m lower, {e.Stalls - st0} stalls, load {e.bucketLoad.volume:0.00} of {e.bucketCapacity:0.00}");
            Check(pulled > 0.8f * e.sizeScale, $"{e.displayName}: a full bucket dragged in with the stick keeps moving, slower ({pulled:0.00} m)");
            // (only where it has gone past: short of it, the heap it's dragging towards the machine lands there)
            if (Vector3.Dot(mid - p1, dir) > 0.5f * e.sizeScale)
                Check(cutDown > 0.05f, $"{e.displayName}: a full bucket dragged in still cuts and pulls the dirt along ({cutDown:0.00} m off the ground it went through)");
            e.bucketLoad = default; rb.interpolation = interp;
        }

        /// <summary>
        /// Every machine for sale spawns on its lot (big ones in the heavy-equipment yard) and settles upright.
        /// Then the new fleet: bucket linkage closes, every excavator gets its bucket underground and fills it,
        /// the 5 t blade pushes, the big dozers rip hard ground and push it. Ends with lineup screenshots.
        /// </summary>
        IEnumerator FleetTests(VehicleDealer dealer, DigSite site)
        {
            var spawned = new System.Collections.Generic.List<(GameObject go, Transform spot, string name)>();
            int light = 0, heavy = 0;
            foreach (var l in dealer.listings)
            {
                Transform spot = l.heavy ? (heavy < dealer.heavyLotSpots.Length ? dealer.heavyLotSpots[heavy++] : null)
                                         : (light < dealer.lotSpots.Length ? dealer.lotSpots[light++] : null);
                if (spot == null || l.prefab == null) continue;
                spawned.Add((Instantiate(l.prefab, VehicleDealer.GroundAt(spot.position) + Vector3.up * 0.5f, spot.rotation), spot, l.name));
            }
            Check(dealer.listings.Length >= 13 && heavy == 6, $"dealer sells {dealer.listings.Length} machines, {heavy} of them delivered to the heavy-equipment yard");
            for (int i = 0; i < 200; i++) yield return new WaitForFixedUpdate();
            foreach (var (go, spot, name) in spawned)
            {
                float dy = go.transform.position.y - VehicleDealer.GroundAt(spot.position).y;
                Check(go.transform.up.y > 0.9f && dy > -1f && dy < 2f, $"{name} spawns and sits upright (y offset {dy:0.00})");
            }

            var fleetEx = new System.Collections.Generic.List<MiniExcavator>();
            var fleetDz = new System.Collections.Generic.List<Bulldozer>();
            foreach (var (go, _, _) in spawned)
            {
                if (go.GetComponent<ExcavatorLinkage>() != null) fleetEx.Add(go.GetComponent<MiniExcavator>());
                else if (go.GetComponent<Bulldozer>() is Bulldozer d && d.HasRipper) fleetDz.Add(d);
                else Destroy(go);
            }
            Check(fleetEx.Count == 5 && fleetDz.Count == 2, $"heavy fleet: {fleetEx.Count} excavators, {fleetDz.Count} ripper dozers");
            foreach (var e in fleetEx) e.GetComponent<Rigidbody>().isKinematic = true;
            foreach (var d in fleetDz) d.GetComponent<Rigidbody>().isKinematic = true;

            // tracks: drive the big dozer over untouched ground. Its tracks roll (not glide) and its weight
            // presses track marks into the ground
            {
                var dzT = fleetDz[fleetDz.Count - 1];
                var ta = dzT.GetComponent<TrackAnimator>();
                Check(ta != null && ta.belts.Length == 2, $"{dzT.displayName} has two live tracks ({(ta != null ? ta.belts.Length : 0)})");
                if (ta != null && ta.belts.Length == 2)
                {
                    Vector3 s0 = new Vector3(40f, 0f, -98f); s0.y = site.SurfaceY(s0);
                    var drb = dzT.GetComponent<Rigidbody>();
                    dzT.SetBlade(10f);
                    if (dzT.HasRipper) dzT.SetRipper(-90f);
                    dzT.transform.SetPositionAndRotation(s0 + Vector3.up * 0.3f, Quaternion.Euler(0f, 90f, 0f));
                    Physics.SyncTransforms();
                    Vector3 mark = dzT.transform.TransformPoint(new Vector3(ta.belts[0].lateral, 0f, 5f)); mark.y = 0f;
                    float g0 = site.SurfaceY(mark), pv0 = site.PressedVolume;
                    float t0 = ta.Travel(0), t1 = ta.Travel(1);
                    drb.isKinematic = false; drb.linearVelocity = Vector3.zero; drb.angularVelocity = Vector3.zero;
                    for (int i = 0; i < 40; i++) yield return new WaitForFixedUpdate();
                    Vector3 p0 = dzT.transform.position;
                    dzT.TestDrive(1f);
                    for (int i = 0; i < 260; i++) yield return new WaitForFixedUpdate();
                    dzT.TestDrive(0f);
                    for (int i = 0; i < 40; i++) yield return new WaitForFixedUpdate();
                    float moved = Vector3.Dot(dzT.transform.position - p0, Vector3.right);
                    float r0 = ta.Travel(0) - t0, r1 = ta.Travel(1) - t1;
                    Check(moved > 3f && r0 > moved * 0.8f && r1 > moved * 0.8f && r0 < moved * 1.3f + 0.5f,
                        $"driving {moved:0.0} m rolls both tracks with it ({r0:0.0} m / {r1:0.0} m of track), not gliding");
                    float sunk = g0 - site.SurfaceY(mark);
                    float tonnes = drb.mass / 1000f;
                    Check(site.PressedVolume > pv0 && sunk > 0.008f && sunk < DigSite.PressDepth(tonnes) * 1.6f + 0.02f,
                        $"the {tonnes:0} t dozer presses {sunk * 100f:0.0} cm track marks into firm ground");
                    yield return ShotAt(dzT.transform.position - Vector3.right * 9f + Vector3.up * 4f + Vector3.forward * 5f,
                        dzT.transform.position - Vector3.right * 3f, "Screenshots/track_marks.png");
                    drb.isKinematic = true;
                }

                // turning on the spot scrubs the tracks sideways: the ground is torn up and shoved into a berm
                Vector3 q0 = new Vector3(60f, 0f, -104f); q0.y = site.SurfaceY(q0);
                float l0 = site.TotalLoose(), gq = site.SurfaceY(q0), gb = site.SurfaceY(q0 + Vector3.right * 1.1f);
                for (int i = 0; i < 40; i++)
                {
                    Vector3 c = q0; c.y = site.SurfaceY(c);
                    site.TrackPress(c, 0.5f, 40f, Vector3.forward, Vector3.right * 1.2f);
                }
                float scrubbed = gq - site.SurfaceY(q0), berm = site.SurfaceY(q0 + Vector3.right * 1.1f) - gb;
                Check(site.TotalLoose() - l0 > 0.01f && scrubbed > 0.03f && berm > 0.005f,
                    $"a 40 t machine turning on the spot scrubs {scrubbed * 100f:0} cm out and builds a {berm * 100f:0} cm berm");
            }

            // excavators: on the claim, sweep the boom down until the bucket is in the ground, then fill it
            for (int k = 0; k < fleetEx.Count; k++)
            {
                var e = fleetEx[k];
                Vector3 at = new Vector3(40f + k * 18f, 0f, -75f); at.y = site.SurfaceY(at);
                e.transform.SetPositionAndRotation(at, Quaternion.identity);
                var link = e.GetComponent<ExcavatorLinkage>();
                e.SetPose(15f, -95f, -60f, 0f);
                link.Apply();
                Vector3 dogEnd = link.dogbone.TransformPoint(new Vector3(0f, 0f, link.dogboneLength));
                float gap = Vector3.Distance(dogEnd, link.bucketEar.position);
                Check(gap < link.dogboneLength * 0.05f, $"{e.displayName}: bucket linkage closes (gap {gap * 100f:0} cm)");
                float lowest = float.MaxValue, reach = 0f;
                for (float boom = 60f; boom >= -35f; boom -= 5f)
                    for (float stick = -155f; stick <= -35f; stick += 10f)
                    {
                        e.SetPose(boom, stick, -60f, 0f);
                        Vector3 tp = e.bucketTip.position;
                        lowest = Mathf.Min(lowest, tp.y - at.y);
                        reach = Mathf.Max(reach, Vector3.Dot(tp - at, e.transform.forward));
                    }
                log.AppendLine($"INFO  {e.displayName}: dig depth {-lowest:0.0} m, reach {reach:0.0} m, bucket {e.bucketCapacity:0.00} m³");
                float b = -10f;
                e.SetPose(b, -70f, -60f, 0f);
                while (!site.IsUnderground(e.bucketTip.position) && b > -35f) { b -= 1f; e.SetPose(b, -70f, -60f, 0f); }
                Vector3 tip = e.bucketTip.position;
                Check(site.IsUnderground(tip), $"{e.displayName}: bucket gets into the ground (boom {b:0}°)");
                var got = new MaterialLoad();
                for (int i = 0; i < 400 && got.volume < e.bucketCapacity * 0.95f; i++)
                    got.Add(DigSite.DigAnywhere(tip + Vector3.down * Mathf.Min(1.5f, i * 0.01f), e.digRadius, e.digRate * 0.05f));
                Check(got.volume > e.bucketCapacity * 0.8f, $"{e.displayName}: fills its {e.bucketCapacity:0.00} m³ bucket ({got.volume:0.00} m³)");
                e.SetPose(15f, -95f, -60f, 0f);
            }

            // 5 t backfill blade pushes dirt when lowered
            var ex5 = fleetEx[0];
            Check(ex5.HasBlade, "5 t excavator has a front blade");
            if (ex5.HasBlade)
            {
                Vector3 p = new Vector3(120f, 0f, -20f); p.y = site.SurfaceY(p);
                ex5.transform.SetPositionAndRotation(p, Quaternion.Euler(0f, 180f, 0f));
                ex5.SetBlade(-12f);
                var erb = ex5.GetComponent<Rigidbody>();
                erb.isKinematic = false;
                float moved = 0f;
                for (int i = 0; i < 150; i++)
                {
                    Vector3 np = ex5.transform.position + ex5.transform.forward * 0.02f; np.y = site.SurfaceY(np);
                    ex5.transform.position = np;
                    erb.linearVelocity = ex5.transform.forward; // BladeWork reads the track speed
                    moved += ex5.BladeWork();
                }
                erb.isKinematic = true;
                Check(moved > 0.2f, $"5 t front blade pushed {moved:0.00} m³ of dirt over 3 m");
            }

            // big dozers: rip a strip, back up, push it
            for (int k = 0; k < fleetDz.Count; k++)
            {
                var d = fleetDz[k];
                Vector3 start = new Vector3(75f + k * 30f, 0f, -30f); start.y = site.SurfaceY(start);
                d.transform.SetPositionAndRotation(start, Quaternion.Euler(0f, 180f, 0f));
                Vector3 fwd = d.transform.forward;
                d.SetBlade(d.bladeRange.y);
                d.SetRipper(d.ripperRange.y);
                Physics.SyncTransforms();
                float depth = d.RipperDepth, loose0 = site.TotalLoose();
                const float step = 0.02f;
                for (int i = 0; i < 300; i++)
                {
                    Vector3 np = d.transform.position + fwd * step; np.y = site.SurfaceY(np);
                    d.transform.position = np;
                    d.Work(1f, step);
                }
                float ripped = site.TotalLoose() - loose0;
                Check(depth > 0.2f && ripped > 0.3f, $"{d.displayName}: ripper goes {depth * 100f:0} cm deep and broke up {ripped:0.00} m³ over 6 m");
                d.SetRipper(d.ripperRange.x);
                Vector3 back = start - fwd * 3f; back.y = site.SurfaceY(back);
                d.transform.position = back;
                d.SetBlade(-0.2f);
                for (int i = 0; i < 450; i++)
                {
                    Vector3 np = d.transform.position + fwd * step; np.y = site.SurfaceY(np);
                    d.transform.position = np;
                    d.Work(1f, step);
                    site.Relax(4000);
                }
                site.SettleNow();
                float heap = site.LooseVolume(d.bladeEdge.position + fwd * (d.pushAhead + 0.3f), d.bladeWidth * 0.7f, out _);
                Check(heap > d.heapCapacity * 0.3f, $"{d.displayName}: pushed a {heap:0.0} m³ heap (blade rated {d.heapCapacity:0.#} m³)");
            }

            yield return PhysicsTests(dealer, site, fleetEx, fleetDz);

            // lineup in the heavy-equipment yard for the screenshots
            var all = new System.Collections.Generic.List<Transform>();
            foreach (var e in fleetEx) all.Add(e.transform);
            foreach (var d in fleetDz) all.Add(d.transform);
            float x = 100f;
            Vector3 mid = Vector3.zero;
            for (int i = 0; i < all.Count; i++)
            {
                float w = all[i].GetComponent<BoxCollider>().size.x;
                x += w * 0.5f;
                Vector3 p = new Vector3(x, 0f, 30f); p.y = site.SurfaceY(p);
                all[i].SetPositionAndRotation(p, Quaternion.Euler(0f, 200f, 0f));
                if (all[i].GetComponent<Bulldozer>() is Bulldozer d) { d.SetBlade(0.05f); d.SetRipper(d.ripperRange.x); }
                if (all[i].GetComponent<MiniExcavator>() is MiniExcavator e) e.SetPose(25f, -80f, -95f, 0f);
                x += w * 0.5f + 4.5f;
                mid += p;
            }
            mid /= all.Count;
            Physics.SyncTransforms();
            yield return ShotAt(mid + new Vector3(8f, 14f, -38f), mid + Vector3.up * 2.5f, "Screenshots/fleet.png");
            var big = fleetEx[fleetEx.Count - 1].transform;
            yield return ShotAt(big.position + big.right * 13f + big.forward * 9f + Vector3.up * 6f, big.position + big.forward * 6f + Vector3.up * 4f, "Screenshots/fleet_excavator.png");
            var bd = fleetDz[fleetDz.Count - 1].transform;
            yield return ShotAt(bd.position + bd.right * 9f + bd.forward * 8f + Vector3.up * 4f, bd.position + Vector3.up * 1.5f, "Screenshots/fleet_dozer.png");
            var small = fleetEx[0].transform;
            yield return ShotAt(small.position + small.right * 4f + small.forward * 4.5f + Vector3.up * 2.2f, small.position + small.forward * 1.5f + Vector3.up * 1f, "Screenshots/fleet_5t.png");

            foreach (var t in all) Destroy(t.gameObject);
            yield return null;
        }

        /// <summary>Real physics: dozers drive over a mound, the arm shoves a truck, over-digging lifts the machine.</summary>
        IEnumerator PhysicsTests(VehicleDealer dealer, DigSite site,
            System.Collections.Generic.List<MiniExcavator> fleetEx, System.Collections.Generic.List<Bulldozer> fleetDz)
        {
            // dozers: blade up, drive straight at a dirt mound and over it
            for (int k = 0; k < fleetDz.Count; k++)
            {
                var d = fleetDz[k];
                Vector3 start = new Vector3(70f + k * 30f, 0f, 0f); start.y = site.SurfaceY(start) + 0.3f;
                d.transform.SetPositionAndRotation(start, Quaternion.Euler(0f, 180f, 0f));
                Vector3 fwd = d.transform.forward;
                Vector3 mound = start + fwd * 9f; mound.y = site.SurfaceY(mound);
                // a spoil berm across the track, wider than the machine
                for (float off = -4f; off <= 4.01f; off += 1f)
                    site.Deposit(mound + d.transform.right * off, new MaterialLoad(2.2f, 0f));
                site.SettleNow();
                float moundH = site.SurfaceY(mound) - mound.y;
                d.SetBlade(d.bladeRange.y); d.SetRipper(d.ripperRange.x);
                var rb = d.GetComponent<Rigidbody>();
                rb.isKinematic = false;
                Physics.SyncTransforms();
                for (int i = 0; i < 60; i++) yield return new WaitForFixedUpdate();
                d.TestDrive(1f);
                Vector3 p0 = d.transform.position;
                float maxY = p0.y;
                for (int i = 0; i < 50 * 9; i++)
                {
                    yield return new WaitForFixedUpdate(); maxY = Mathf.Max(maxY, d.transform.position.y);
                }
                d.TestDrive(0f);
                float went = Vector3.Dot(d.transform.position - p0, fwd);
                Check(went > 11f && maxY > p0.y + moundH * 0.4f && d.transform.up.y > 0.85f,
                    $"{d.displayName}: drives over a {moundH:0.00} m berm ({went:0.0} m in 9 s, climbed {maxY - p0.y:0.00} m, upright {d.transform.up.y:0.00}, buried {d.Buried})");
                rb.isKinematic = true;
            }

            // excavator arm: swing the boom into a pickup and shove it
            var ex = fleetEx[1];
            Vector3 at = new Vector3(150f, 0f, 60f); at.y = VehicleDealer.GroundAt(at).y + 0.3f;
            ex.transform.SetPositionAndRotation(at, Quaternion.identity);
            ex.SetPose(0f, -60f, -40f, 0f);
            var erb = ex.GetComponent<Rigidbody>();
            erb.isKinematic = false;
            GameObject truckPrefab = null;
            foreach (var l in dealer.listings) if (l.name.Contains("Pickup")) truckPrefab = l.prefab;
            if (truckPrefab != null)
            {
                Vector3 tp = at + Vector3.right * 6.5f + Vector3.forward * 4f; tp = VehicleDealer.GroundAt(tp) + Vector3.up * 0.4f;
                var truck = Instantiate(truckPrefab, tp, Quaternion.identity);
                var trb = truck.GetComponent<Rigidbody>();
                if (trb != null) trb.isKinematic = false;
                Physics.SyncTransforms();
                for (int i = 0; i < 80; i++) yield return new WaitForFixedUpdate();
                Vector3 t0 = truck.transform.position;
                for (float sw = 0f; sw <= 110f; sw += 0.6f) { ex.SetPose(0f, -60f, -40f, sw); yield return new WaitForFixedUpdate(); }
                for (int i = 0; i < 40; i++) yield return new WaitForFixedUpdate();
                float shoved = Vector3.Distance(truck.transform.position, t0);
                Check(shoved > 0.5f, $"{ex.displayName}: swinging the arm shoves a pickup {shoved:0.00} m");
                Destroy(truck);
            }
            else Check(false, "dealer sells a pickup (for the arm push test)");

            // over-digging: drive the bucket into hard ground and the machine's side comes up
            Vector3 dig = new Vector3(60f, 0f, -60f); dig.y = site.SurfaceY(dig) + 0.3f;
            ex.transform.SetPositionAndRotation(dig, Quaternion.identity);
            ex.SetPose(20f, -90f, -60f, 0f);
            Physics.SyncTransforms();
            for (int i = 0; i < 80; i++) yield return new WaitForFixedUpdate();
            float tilt0 = Vector3.Angle(ex.transform.up, Vector3.up), peakOver = 0f, peakTilt = 0f;
            for (float b = 20f; b >= -35f; b -= 0.5f)
            {
                ex.SetPose(b, -90f, -60f, 0f);
                yield return new WaitForFixedUpdate();
                peakOver = Mathf.Max(peakOver, ex.Overload);
                peakTilt = Mathf.Max(peakTilt, Vector3.Angle(ex.transform.up, Vector3.up));
            }
            for (int i = 0; i < 40; i++)
            {
                yield return new WaitForFixedUpdate();
                peakOver = Mathf.Max(peakOver, ex.Overload);
                peakTilt = Mathf.Max(peakTilt, Vector3.Angle(ex.transform.up, Vector3.up));
            }
            Check(peakOver > 0.3f && peakTilt > tilt0 + 1.5f,
                $"{ex.displayName}: forcing the bucket into the ground lifts the machine ({peakOver * 100f:0}% of its weight, tilts {peakTilt - tilt0:0.0} deg)");
            yield return ShotAt(ex.transform.position + ex.transform.right * 14f + ex.transform.forward * 5f + Vector3.up * 3f, ex.transform.position + ex.transform.forward * 4f + Vector3.up * 1.5f, "Screenshots/overdig.png");
            ex.SetPose(20f, -90f, -60f, 0f);
            erb.isKinematic = true;
        }

        /// <summary>Soil layers, boulders, the grizzly, the sand &amp; gravel yard, the metal detector and the QoL tools.</summary>
        IEnumerator MaterialsTests(DigSite site, Economy eco, WashPlant plant, DumpPickup truck)
        {
            // layers: every kind shows up somewhere
            var kinds = new System.Collections.Generic.HashSet<SoilKind>();
            Rect f = site.FieldRect;
            for (float x = f.xMin + 5f; x < f.xMax; x += 6f)
                for (float z = f.yMin + 5f; z < f.yMax; z += 6f)
                    for (float d = 0.3f; d < 4.4f; d += 0.4f) kinds.Add(site.LayerAt(x, z, d).kind);
            Check(kinds.Count == 5, $"soil layers present: {string.Join(", ", kinds)}");

            // dig a terraced pit in the claim: the load has real make-up, and the cut shows the layers
            Vector3 pit = new Vector3(100f, 0f, -55f); pit.y = site.SurfaceY(pit);
            var dugAll = new MaterialLoad();
            float[] rings = { 9f, 7f, 5f, 3f }, depths = { 0.7f, 1.6f, 2.6f, 3.8f };
            for (int k = 0; k < rings.Length; k++)
                for (float a = 0f; a < 360f; a += 8f)
                    for (float rr = 0f; rr <= rings[k]; rr += 1.2f)
                    {
                        Vector3 tp = pit + Quaternion.Euler(0f, a, 0f) * Vector3.forward * rr;
                        tp.y = pit.y - depths[k];
                        for (int i = 0; i < 6; i++) dugAll.Add(site.Dig(tp, 0.9f, 0.4f));
                    }
            site.SettleNow();
            log.AppendLine($"INFO  terraced pit: {dugAll.volume:0.0} m³ = {dugAll.Describe()}, {dugAll.Grade:0.0} g/m³");
            Check(dugAll.gravel > dugAll.volume * 0.1f && dugAll.clay + dugAll.sand > dugAll.volume * 0.05f, "dug dirt carries gravel, sand and clay");
            yield return ShotAt(pit + new Vector3(-13f, 9f, -13f), pit + Vector3.down * 2f, "Screenshots/layers.png");
            // a deep straight-sided cut (as an excavator leaves it): its walls show the layers in level bands
            {
                Vector3 cutAt = pit + new Vector3(22f, 0f, 0f); cutAt.y = site.SurfaceY(cutAt);
                for (float x = -4f; x <= 4f; x += 0.2f)
                    for (float z = 0f; z <= 4f; z += 0.2f)
                    {
                        Vector3 tp = cutAt + new Vector3(x, 0f, z);
                        tp.y = site.SurfaceY(tp) - 4.5f;
                        for (int i = 0; i < 12; i++) site.Dig(tp, 0.2f, 0.3f);
                    }
                site.SettleNow();
                for (int i = 0; i < 10; i++) yield return null;
                float floorY = site.SurfaceY(cutAt + new Vector3(0f, 0f, 2f));
                log.AppendLine($"INFO  straight cut {cutAt.y - floorY:0.0} m deep");
                yield return ShotAt(cutAt + new Vector3(0.5f, floorY - cutAt.y + 1.6f, 3.6f), cutAt + new Vector3(0f, floorY - cutAt.y + 1.4f, -0.5f), "Screenshots/layers_wall.png");
                yield return ShotAt(cutAt + new Vector3(-3f, 3.5f, 9f), cutAt + new Vector3(0f, -2.5f, 0f), "Screenshots/layers_cut.png");
            }

            // boulders: dig the dirt off a buried one and it comes out
            int b0 = Boulder.All.Count;
            Check(site.NearestBuriedBoulder(new Vector3(60f, 0f, -40f), out Vector3 bp, out float br), "boulders are buried in the field");
            for (int i = 0; i < 400 && Boulder.All.Count == b0; i++)
            {
                Vector3 tp = bp; tp.y = bp.y - br * 0.4f;
                site.Dig(tp + new Vector3(Random.Range(-1f, 1f), 0f, Random.Range(-1f, 1f)) * br, 1.2f, 0.3f);
            }
            Check(Boulder.All.Count > b0, $"digging around a buried boulder brings it out (r {br:0.00} m)");
            Boulder rock = Boulder.All.Count > b0 ? Boulder.All[Boulder.All.Count - 1] : null;
            if (rock != null)
            {
                Check(rock.embedded, "a freshly dug-out boulder is stuck in the ground until freed");
                Boulder.Loosen(rock.transform.position, 1f);
                var rrb = rock.GetComponent<Rigidbody>();
                for (int i = 0; i < 300 && (i < 120 || rrb.linearVelocity.magnitude > 0.3f); i++) yield return new WaitForFixedUpdate();
                float above = rock.transform.position.y - site.SurfaceY(rock.transform.position);
                Check(!rock.embedded && !rrb.isKinematic && rrb.linearVelocity.magnitude < 1f && above > -rock.radius,
                    $"ripped loose, it settles as a physics rock ({rock.volume:0.00} m³, {rrb.mass / 1000f:0.0} t, speed {rrb.linearVelocity.magnitude:0.00}, {above:0.00} m above ground, kinematic {rrb.isKinematic})");
                yield return ShotAt(rock.transform.position + new Vector3(3f, 5f, -3f), rock.transform.position, "Screenshots/boulder.png");
                var scoop = Boulder.TryScoop(rock.transform.position + Vector3.up * rock.radius, 1f, 10f);
                yield return null;
                Check(scoop.rock > 0.01f && rock == null, $"a bucket scoops up a boulder that fits ({scoop.rock:0.00} m³ of rock)");
            }

            // dumping a load with rock in it: dirt goes on the ground, rock comes out as boulders
            int b1 = Boulder.All.Count;
            var mixed = MaterialLoad.Mix(1f, 0f, 0.2f, 0.5f, 0.1f); mixed.Add(MaterialLoad.Rocks(0.6f));
            Vector3 dumpAt = new Vector3(120f, 0f, -10f); dumpAt.y = site.SurfaceY(dumpAt);
            float loose0 = site.TotalLoose();
            DigSite.DropAt(dumpAt, mixed);
            Check(Boulder.All.Count > b1 && Mathf.Abs(site.TotalLoose() - loose0 - 1f) < 0.02f, $"dumping 1 m³ dirt + 0.6 m³ rock: {site.TotalLoose() - loose0:0.00} m³ loose dirt, {Boulder.All.Count - b1} boulder(s)");

            // grizzly on the wash plant
            int b2 = Boulder.All.Count;
            var feed = MaterialLoad.Mix(0.5f, 2f, 0.2f, 0.5f, 0.1f); feed.Add(MaterialLoad.Rocks(0.4f));
            float hop0 = plant.hopper.volume;
            plant.Receive(feed);
            Check(plant.hopper.rock < 0.001f && Boulder.All.Count > b2 && Mathf.Abs(plant.hopper.volume - hop0 - 0.5f) < 0.01f, "wash plant grizzly rejects rocks, takes the dirt");
            Check(plant.RecoveryFor(0.6f) < plant.RecoveryFor(0f) * 0.8f, $"clay cuts gold recovery ({plant.RecoveryFor(0f) * 100f:0}% clean feed vs {plant.RecoveryFor(0.6f) * 100f:0}% clay)");

            // sand & gravel yard pays for a load poured into its bay
            var yard = FindFirstObjectByType<AggregateYard>();
            Check(yard != null && yard.bayVolume != null, "sand & gravel yard exists");
            if (yard != null)
            {
                float m0 = eco.Money;
                var sale = MaterialLoad.Mix(2f, 0f, 0.3f, 0.5f, 0.1f);
                float expect = yard.PriceOf(sale);
                Vector3 bay = yard.bayVolume.transform.TransformPoint(yard.bayVolume.center);
                MaterialTransfer.Pour(bay + Vector3.up * 2.5f, sale, null);
                DirtGrains.FastForward();
                Check(eco.Money - m0 > expect * 0.99f, $"pouring 2 m³ into the yard bay sells it for ${eco.Money - m0:N0} (expected ${expect:N0})");
                yield return ShotAt(bay + new Vector3(8f, 6f, -12f), bay, "Screenshots/aggregate_yard.png");
            }

            // metal detector: finds ring, hand digging brings them up
            var det = FindFirstObjectByType<FPSBase.Player.MetalDetector>(FindObjectsInactive.Include);
            Check(det != null, "player has a metal detector");
            // the nearest nugget the detector can actually hear
            BuriedFind nug = null;
            var cands = new System.Collections.Generic.List<BuriedFind>();
            site.FindsNear(new Vector3(80f, 0f, -40f), 40f, cands);
            float bestD = float.MaxValue;
            foreach (var c in cands)
            {
                if (c.kind != FindKind.Gold) continue;
                Vector3 o = c.pos; o.y = site.SurfaceY(o) + 0.07f;
                float dd = (c.pos - new Vector3(80f, c.pos.y, -40f)).sqrMagnitude;
                if (FPSBase.Player.MetalDetector.SignalOf(c, o, out _) > 0.3f && dd < bestD) { bestD = dd; nug = c; }
            }
            int audible = 0, golds = 0;
            foreach (var c in cands) if (c.kind == FindKind.Gold) { golds++; Vector3 o = c.pos; o.y = site.SurfaceY(o) + 0.07f; if (FPSBase.Player.MetalDetector.SignalOf(c, o, out _) > 0.05f) audible++; }
            log.AppendLine($"INFO  detector can hear {audible} of {golds} gold nuggets near the claim centre");
            Check(nug != null && site.FindsLeft(FindKind.Gold) > 50 && site.FindsLeft(FindKind.Iron) > 50, $"gold nuggets and junk are buried ({site.FindsLeft(FindKind.Gold)} gold, {site.FindsLeft(FindKind.Iron)} iron, {site.FindsLeft(FindKind.Coin)} coins)");
            if (det != null && nug != null)
            {
                Vector3 over = nug.pos; over.y = site.SurfaceY(over) + 0.07f;
                float sig = FPSBase.Player.MetalDetector.SignalOf(nug, over, out float nd);
                float sigFar = FPSBase.Player.MetalDetector.SignalOf(nug, over + Vector3.right * 2f, out _);
                Check(sig > 0.25f && sigFar < 0.01f, $"detector rings over a {nug.grams:0.0} g nugget {nd * 100f:0} cm down (signal {sig:0.00}, 2 m off {sigFar:0.00})");
                float g0 = eco.GoldGrams;
                int got = 0;
                for (int i = 0; i < 20 && got == 0; i++) got = det.DigAt(over, Vector3.right * 0.9f);
                Check(eco.GoldGrams - g0 > nug.grams * 0.99f, $"hand digging brings it up: +{eco.GoldGrams - g0:0.00} g gold");
                yield return ShotAt(over + new Vector3(1.4f, 1.3f, -1.4f), over, "Screenshots/hand_dig.png");
            }

            // QoL: map markers, flip upright, recall, engine sound
            Check(MapMarker.All.Count >= 7, $"{MapMarker.All.Count} places on the map/compass");
            var trb = truck.GetComponent<Rigidbody>();
            truck.transform.rotation = Quaternion.Euler(0f, 30f, 120f);
            truck.Recover();
            for (int i = 0; i < 60; i++) yield return new WaitForFixedUpdate();
            Check(truck.transform.up.y > 0.95f, $"flip upright puts a tipped truck back on its wheels (up {truck.transform.up.y:0.00})");
            Vector3 spot = new Vector3(40f, 0f, 30f);
            Check(truck.RecallTo(spot, 90f) && Vector3.Distance(new Vector3(truck.transform.position.x, 0f, truck.transform.position.z), spot) < 0.5f, "recall brings a machine to you");
            Check(FindObjectsByType<EngineAudio>(FindObjectsSortMode.None).Length > 0, "machines have engine sound");
            yield return null;
        }

        static float PileVolume() { float v = 0f; foreach (var p in DirtPile.All) v += p.load.volume; return v; }

        /// <summary>Falling clods, material-dependent heaps, spilling off a full truck, cave-ins and ruts.</summary>
        IEnumerator DirtPhysicsTests(DigSite site, DumpPickup truck)
        {
            // a pour really falls: nothing on the ground at first, then all of it lands
            site.SettleNow(); // earlier pits may still be caving in
            Vector3 a = new Vector3(135f, 0f, -35f); a.y = site.SurfaceY(a);
            float l0 = site.TotalLoose(), p0 = PileVolume();
            MaterialTransfer.Pour(a + Vector3.up * 3f, MaterialLoad.Mix(1f, 2f, 0.2f, 0.3f, 0.1f), null);
            Check(DirtGrains.Live > 10 && site.TotalLoose() - l0 < 0.01f, $"poured dirt falls as {DirtGrains.Live} clods ({DirtGrains.InFlight:0.00} m³ in the air)");
            DirtGrains.FastForward();
            float landed = site.TotalLoose() - l0 + PileVolume() - p0;
            Check(DirtGrains.Live == 0 && Mathf.Abs(landed - 1f) < 0.01f, $"all of it lands and joins the ground ({landed:0.000} m³)");

            // sand runs out flat, clay stands up in a steep heap
            float Heap(Vector3 at, MaterialLoad l)
            {
                at.y = site.SurfaceY(at);
                float g = at.y;
                for (int i = 0; i < 30; i++) { MaterialTransfer.Pour(at + Vector3.up * 2.5f, l.Scaled(1f / 30f), null); DirtGrains.FastForward(); }
                site.SettleNow();
                return site.SurfaceY(at) - g;
            }
            float sandH = Heap(new Vector3(145f, 0f, -45f), MaterialLoad.Mix(2f, 0f, 1f, 0f, 0f));
            float clayH = Heap(new Vector3(145f, 0f, -30f), MaterialLoad.Mix(2f, 0f, 0f, 0f, 1f));
            Check(clayH > sandH * 1.15f && sandH > 0.15f, $"2 m³ heaps: clay stands {clayH:0.00} m tall, sand runs out to {sandH:0.00} m");

            // a full truck bed: the rest spills over the sides onto the ground, nothing is lost
            var trb = truck.GetComponent<Rigidbody>();
            trb.isKinematic = true;
            Vector3 tp = new Vector3(130f, 0f, -15f); tp.y = site.SurfaceY(tp) + 0.05f;
            truck.transform.SetPositionAndRotation(tp, Quaternion.Euler(0f, 90f, 0f));
            Physics.SyncTransforms();
            truck.load = new MaterialLoad(truck.capacity - 0.3f, 0f);
            float tl0 = truck.load.volume; l0 = site.TotalLoose(); p0 = PileVolume();
            Vector3 bed = truck.bedVolume.transform.TransformPoint(truck.bedVolume.center);
            for (int i = 0; i < 20; i++) MaterialTransfer.Pour(bed + Vector3.up * 1.6f, new MaterialLoad(0.05f, 0f), null);
            DirtGrains.FastForward();
            float inBed = truck.load.volume - tl0, spilled = site.TotalLoose() - l0 + PileVolume() - p0;
            Check(truck.FreeSpace < 0.01f && spilled > 0.5f && Mathf.Abs(inBed + spilled - 1f) < 0.02f,
                $"overfilling the truck: {inBed:0.00} m³ in the bed, {spilled:0.00} m³ spilled over the sides");
            truck.load = default;
            trb.isKinematic = false;

            // cave-ins: a steep hole in sand caves in, the same hole in plain topsoil stands
            Vector3 sandSpot = Vector3.zero; bool found = false;
            Rect f = site.FieldRect;
            for (float x = f.xMin + 20f; x < f.xMax - 20f && !found; x += 3f)
                for (float z = f.yMin + 20f; z < f.yMax - 20f && !found; z += 3f)
                {
                    if (site.claimRect.Contains(new Vector2(x, z))) continue;
                    if (site.LayerAt(x, z, 1.3f).kind == SoilKind.Sand && site.LayerAt(x, z, 2.1f).kind == SoilKind.Sand && site.LayerAt(x + 2f, z, 1.4f).kind == SoilKind.Sand)
                    { sandSpot = new Vector3(x, 0f, z); found = true; }
                }
            Check(found, $"found a sand lens to dig in at ({sandSpot.x:0}, {sandSpot.z:0})");
            if (found)
            {
                sandSpot.y = site.SurfaceY(sandSpot);
                float c0 = site.CollapsedVolume;
                for (int i = 0; i < 300; i++) site.Dig(sandSpot + Vector3.down * 2.2f + new Vector3(Random.Range(-0.6f, 0.6f), 0f, Random.Range(-0.6f, 0.6f)), 0.7f, 0.3f);
                site.Relax(site.slumpBudget);
                Vector3 rim = sandSpot + Vector3.right * 1.55f; // (just past where the bucket reached)
                float rimBefore = site.SurfaceY(rim);
                Check(site.PendingCollapses > 0, $"the sand walls start to give way ({site.PendingCollapses} cells)");
                for (int i = 0; i < 90; i++) yield return null;
                yield return ShotAt(sandSpot + new Vector3(3.5f, 3.2f, -3.5f), sandSpot + Vector3.down * 1.2f, "Screenshots/cave_in.png");
                site.SettleNow();
                float caved = site.CollapsedVolume - c0;
                Check(caved > 0.5f && site.SurfaceY(rim) < rimBefore - 0.08f,
                    $"sand hole caved in: {caved:0.00} m³ slid in, the rim 1.55 m out dropped {rimBefore - site.SurfaceY(rim):0.00} m");
            }
            Vector3 top = new Vector3(150f, 0f, 10f); top.y = site.SurfaceY(top);
            log.AppendLine($"INFO  topsoil test spot layer at 0.6 m: {site.LayerAt(top.x, top.z, 0.6f).kind}");
            if (site.LayerAt(top.x, top.z, 0.6f).kind == SoilKind.Topsoil)
            {
                float c1 = site.CollapsedVolume;
                for (int i = 0; i < 200; i++) site.Dig(top + Vector3.down * 0.9f + new Vector3(Random.Range(-0.6f, 0.6f), 0f, Random.Range(-0.6f, 0.6f)), 0.7f, 0.3f);
                site.SettleNow();
                Check(site.CollapsedVolume - c1 < 0.05f, $"a 0.9 m deep hole in firm topsoil keeps its walls ({site.CollapsedVolume - c1:0.00} m³ fell in)");
            }

            // tyres: tread lugs and spokes turn with the wheel (a bare cylinder looks still when it spins)
            int lugs = 0, treadWheels = 0;
            foreach (var w in truck.wheelVisuals)
            {
                if (w == null) continue;
                foreach (var c in w.GetComponentsInChildren<Transform>(true)) if (c.name == "Lug") lugs++;
                foreach (var mf in w.GetComponentsInChildren<MeshFilter>(true)) if (mf.sharedMesh != null && mf.sharedMesh.vertexCount > 400) { treadWheels++; break; } // baked tyre with tread blocks
            }
            Check(lugs >= 4 * 8 || treadWheels >= 4, $"truck tyres have tread that spins with the wheels ({lugs} lugs, {treadWheels} baked treaded tyres)");

            // ruts: heavy contacts rolling over loose dirt press a groove and push berms up beside it
            Vector3 r0 = new Vector3(150f, 0f, -10f);
            for (int i = -3; i <= 3; i++) site.Deposit(r0 + Vector3.right * i * 1.2f, new MaterialLoad(1f, 0f));
            site.SettleNow();
            float before = site.SurfaceY(r0), lr0 = site.TotalLoose(), side0 = site.SurfaceY(r0 + Vector3.forward * 0.8f);
            for (int pass = 0; pass < 4; pass++)
                for (float x = -3f; x <= 3f; x += 0.25f)
                {
                    Vector3 c = r0 + Vector3.right * x; c.y = site.SurfaceY(c);
                    site.Rut(c, 0.4f, 12000f, Vector3.right * 2f);
                }
            site.SettleNow();
            float rut = before - site.SurfaceY(r0);
            float bermH = site.SurfaceY(r0 + Vector3.forward * 0.8f) - side0;
            Check(rut > 0.03f && Mathf.Abs(site.TotalLoose() - lr0) < 0.01f, $"a 12 t contact rolling over loose dirt leaves a {rut * 100f:0} cm rut (berm {bermH * 100f:0} cm), no dirt lost");

            // screenshot: a stream of clods pouring out onto a heap
            Vector3 sp = new Vector3(140f, 0f, 0f); sp.y = site.SurfaceY(sp);
            StartCoroutine(PourStream(sp + Vector3.up * 3.2f, MaterialLoad.Mix(0.04f, 0f, 0.2f, 0.3f, 0.25f), 140));
            yield return ShotAt(sp + new Vector3(4.5f, 2.2f, -4.5f), sp + Vector3.up * 1.2f, "Screenshots/pour_stream.png");
            DirtGrains.FastForward();
        }

        /// <summary>A heaped truck load holds when driven gently, sloshes and spills over the rim on a hard stop.</summary>
        IEnumerator SloshTests(DigSite site, DumpPickup truck)
        {
            var cc = truck.GetComponent<ClumpContainer>();
            if (cc == null) { Check(false, "truck has a clump container"); yield break; }
            var rb = truck.GetComponent<Rigidbody>();
            bool wasKin = rb.isKinematic;
            Vector3 home = truck.transform.position; Quaternion homeRot = truck.transform.rotation;
            var savedLoad = truck.load;
            rb.isKinematic = true;
            Vector3 start = new Vector3(60f, 0f, -40f); start.y = site.SurfaceY(start) + 0.6f;
            var rot = Quaternion.Euler(0f, 90f, 0f);
            truck.transform.SetPositionAndRotation(start, rot);
            Physics.SyncTransforms();
            truck.load = MaterialLoad.Mix(truck.capacity * 0.97f, 0f, 0.25f, 0.2f, 0.2f);
            for (int i = 0; i < 90; i++) yield return null; // clumps drop in and settle
            float full = truck.load.volume;
            int sp0 = cc.SpillCount;

            // gentle: speed up slowly to 4 m/s and coast
            Vector3 dir = rot * Vector3.forward, pos = start;
            float v = 0f;
            for (float t = 0f; t < 3f; t += Time.deltaTime)
            {
                float dt = Mathf.Max(Time.deltaTime, 1e-3f);
                v = Mathf.Min(4f, v + 1.5f * dt);
                pos += dir * v * dt; truck.transform.position = pos;
                yield return null;
            }
            float gentle = full - truck.load.volume;
            Check(cc.SpillCount == sp0 && gentle < 0.01f, $"a full bed driven gently keeps its load ({gentle * 1000f:0} L spilled)");

            // hard: up to 12 m/s (43 km/h), then slam the brakes (about 1.4 g)
            while (v < 12f)
            {
                float dt = Mathf.Max(Time.deltaTime, 1e-3f);
                v = Mathf.Min(12f, v + 6f * dt);
                pos += dir * v * dt; truck.transform.position = pos;
                yield return null;
            }
            float before = truck.load.volume, spilled0 = cc.Spilled;
            while (v > 0f)
            {
                float dt = Mathf.Max(Time.deltaTime, 1e-3f);
                v = Mathf.Max(0f, v - 14f * dt);
                pos += dir * v * dt; truck.transform.position = pos;
                yield return null;
            }
            for (float t = 0f; t < 1.5f; t += Time.deltaTime) yield return null;
            float lost = before - truck.load.volume, spilled = cc.Spilled - spilled0;
            // (a pickup with a tidy tank at the front of the bed: the tank takes the surge, so little or nothing goes over)
            bool tidy = truck.GetComponentInChildren<FuelTank>() != null;
            Check((tidy || lost > 0.005f) && Mathf.Abs(lost - spilled) < 0.002f,
                $"slamming the brakes: whatever sloshes over the front falls out as clods ({lost * 1000f:0} L, {cc.SpillCount - sp0} clods{(tidy ? ", tidy tank in front" : "")})");
            yield return ShotAt(pos + dir * 4f + Vector3.up * 2.2f + rot * Vector3.right * 3.5f, pos + dir * 1f, "Screenshots/slosh_spill.png");
            DirtGrains.FastForward();

            // a bucket tipped part way: the clumps fall out of its mouth under gravity (before the dump angle)
            var ex = FindFirstObjectByType<MiniExcavator>();
            var exc = ex != null ? ex.GetComponent<ClumpContainer>() : null;
            if (exc != null)
            {
                var erb = ex.GetComponent<Rigidbody>();
                bool eKin = erb.isKinematic;
                Vector3 eHome = ex.transform.position; Quaternion eRot = ex.transform.rotation;
                erb.isKinematic = true;
                Vector3 air = new Vector3(70f, 0f, -40f); air.y = site.SurfaceY(air) + 12f; // (high enough that rolled over, the bucket isn't down in the ground: a bucket in its hole holds its load)
                ex.transform.SetPositionAndRotation(air, Quaternion.identity);
                ex.SetPose(20f, -60f, -120f, 0f);
                Physics.SyncTransforms();
                ex.bucketLoad = MaterialLoad.Mix(ex.bucketCapacity, 0f, 0.2f, 0.2f, 0.2f);
                for (int i = 0; i < 90; i++) yield return null;
                float held = ex.bucketLoad.volume / ex.bucketCapacity;
                Vector3 mouthW = ex.bucketLoadVisual.parent.rotation * exc.mouth;
                log.AppendLine($"INFO  curled bucket mouth points {mouthW} (up = {mouthW.y:0.00})");
                Check(held > 0.9f, $"a curled bucket carries its load ({held * 100f:0}% still in)");
                // roll the whole machine over so the bucket mouth turns downward
                for (int i = 0; i < 60; i++)
                {
                    ex.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(0f, 150f, (i + 1) / 60f));
                    yield return null;
                }
                for (float t = 0f; t < 4f && ex.bucketLoad.volume / ex.bucketCapacity > 0.3f; t += Time.deltaTime) yield return null; // heavy dirt takes a moment to let go (how long depends on the frame rate)
                float left = ex.bucketLoad.volume / ex.bucketCapacity;
                Check(left < 0.5f && exc.Spilled > 0.2f * ex.bucketCapacity,
                    $"tipping the bucket over pours the clumps out by gravity ({left * 100f:0}% left, {exc.SpillCount} clods fell)");
                DirtGrains.FastForward();
                ex.bucketLoad = default;
                ex.transform.SetPositionAndRotation(eHome, eRot);
                Physics.SyncTransforms();
                erb.isKinematic = eKin;
            }

            // nobody in the cab: a raised box keeps dumping, and the tailgate swings open
            {
                Vector3 at = new Vector3(52f, 0f, -58f); at.y = site.SurfaceY(at) + 0.6f;
                truck.transform.SetPositionAndRotation(at, Quaternion.Euler(0f, 90f, 0f));
                Physics.SyncTransforms();
                truck.gateSetting = 0;
                truck.load = MaterialLoad.Mix(truck.capacity * 0.8f, 0f, 0.2f, 0.4f, 0.1f);
                for (int i = 0; i < 30; i++) yield return null;
                float l0 = truck.load.volume;
                truck.SetTilt(truck.maxTilt);
                for (float t = 0f; t < 2f; t += Time.deltaTime) yield return null;
                float swing = truck.tailgate != null ? Mathf.DeltaAngle(0f, truck.tailgate.localEulerAngles.x) : 0f;
                Check(!truck.Occupied && truck.load.volume < l0 - 0.05f, $"a raised box keeps dumping with nobody in the cab ({(l0 - truck.load.volume) * 1000f:0} L out)");
                Check(Mathf.Abs(swing) > 30f, $"the tailgate swings open when dumping ({Mathf.Abs(swing):0}°)");
                yield return ShotAt(truck.transform.position - truck.transform.forward * 5.5f + truck.transform.right * 3.5f + Vector3.up * 2.5f,
                    truck.transform.position - truck.transform.forward * 2.5f + Vector3.up * 0.8f, "Screenshots/tailgate_dump.png");
                truck.SetTilt(0f);
                for (int i = 0; i < 40; i++) yield return null;
                DirtGrains.FastForward();
            }

            // spreading: the tailgate cracked open while the truck drives lays an even strip of gravel
            {
                Vector3 a = new Vector3(48f, 0f, -66f); a.y = site.SurfaceY(a);
                var rotS = Quaternion.Euler(0f, 90f, 0f);
                Vector3 dirS = rotS * Vector3.forward;
                var probe = new System.Collections.Generic.List<Vector3>();
                var h0 = new System.Collections.Generic.List<float>();
                for (int i = 0; i < 9; i++)
                    for (int k = -1; k <= 1; k++)
                    {
                        Vector3 q = a + dirS * (4f + i * 1.2f) + Vector3.forward * (k * 0.5f);
                        probe.Add(q); h0.Add(site.SurfaceY(q));
                    }
                // (moved along by hand: held in the physics, no smoothing, so where it's put is where it is. Left a
                // free body after the earlier tests, it lagged behind and fought its wheels, and the strip came out patchy)
                var trbS = truck.GetComponent<Rigidbody>(); bool kinS = trbS.isKinematic; var interpS = trbS.interpolation;
                trbS.isKinematic = true; trbS.interpolation = RigidbodyInterpolation.None;
                truck.gateSetting = System.Array.IndexOf(DumpPickup.GateSettings, 0.25f);
                truck.load = MaterialLoad.Mix(truck.capacity, 0f, 0.15f, 0.75f, 0.02f);
                // the gate end of the truck starts behind the strip: drive forward... the pour comes out the back,
                // so drive in reverse direction of travel: the truck faces back along the strip
                var face = Quaternion.LookRotation(-dirS);
                Vector3 tp = a - face * Vector3.forward * 1f; tp.y = a.y + 0.6f;
                // start with the tailgate over the strip start
                Vector3 gateOff = truck.tailgatePour.position - truck.transform.position;
                truck.transform.SetPositionAndRotation(tp, face);
                Physics.SyncTransforms();
                gateOff = truck.tailgatePour.position - truck.transform.position; gateOff.y = 0f;
                tp = a + dirS * 2f - gateOff; tp.y = a.y + 0.6f;
                truck.transform.position = tp;
                truck.SetTilt(truck.maxTilt * 0.9f);
                float poured0 = truck.Poured;
                // creep forward (the truck faces -dirS, so it backs along the strip: tailgate leading, like a spreader)
                for (float t = 0f; t < 7.5f; t += Time.deltaTime)
                {
                    tp += dirS * 2.2f * Time.deltaTime;
                    truck.transform.position = tp; trbS.position = tp;
                    yield return null;
                }
                truck.SetTilt(0f);
                trbS.interpolation = interpS; trbS.isKinematic = kinS;
                for (int i = 0; i < 30; i++) yield return null;
                DirtGrains.FastForward();
                site.SettleNow();
                int covered = 0; float lo = float.MaxValue, hi = 0f;
                for (int i = 0; i < probe.Count; i++)
                {
                    float d = site.SurfaceY(probe[i]) - h0[i];
                    if (d > 0.004f) covered++;
                    if (i % 3 == 1) { lo = Mathf.Min(lo, d); hi = Mathf.Max(hi, d); }
                }
                float spread = truck.Poured - poured0;
                Check(spread > 0.05f && covered >= probe.Count * 0.7f && hi < 0.25f,
                    $"a quarter-open tailgate spreads an even strip of gravel ({spread * 1000f:0} L over 11 m, {covered}/{probe.Count} spots covered, {lo * 100f:0.0}-{hi * 100f:0.0} cm deep)");
                yield return ShotAt(a + dirS * 6f + Vector3.forward * 5f + Vector3.up * 3.5f, a + dirS * 7f, "Screenshots/gravel_spread.png");
                truck.gateSetting = 0;
            }

            truck.load = savedLoad;
            truck.transform.SetPositionAndRotation(home, homeRot);
            Physics.SyncTransforms();
            rb.isKinematic = wasKin;
            for (int i = 0; i < 5; i++) yield return null;
        }

        /// <summary>Mannequin body, third-person camera, footsteps, sitting in a cab behind glass, settings.</summary>
        IEnumerator PlayerTests(DigSite site, DumpPickup truck)
        {
            Check(!GameSettings.WheelJump, "mouse wheel no longer jumps (option off by default)");
            var pi = FindFirstObjectByType<PlayerInteractor>();
            var body = pi != null ? pi.GetComponent<FPSBase.Player.PlayerBody>() : null;
            Check(body != null && body.rig != null && body.rig.Ready, "player has a mannequin body with a skeleton");
            if (body == null || body.rig == null) yield break;
            var mover = pi.GetComponent<FPSBase.Player.SourceMovement>();
            var cam = pi.GetComponentInChildren<Camera>();
            var look = pi.GetComponent<FPSBase.Player.PlayerLook>();
            look.enabled = true; // earlier screenshots froze the player's camera
            mover.enabled = true;

            // height
            var bb = new Bounds(); bool any = false;
            foreach (var r in body.rig.GetComponentsInChildren<SkinnedMeshRenderer>()) { if (!any) { bb = r.bounds; any = true; } else bb.Encapsulate(r.bounds); }
            Check(any && bb.size.y > 1.4f && bb.size.y < 2.2f, $"mannequin is person-sized ({bb.size.y:0.00} m tall)");

            // walk across the grass in third person: footsteps play and the camera sits behind the body
            bool tp0 = GameSettings.ThirdPerson;
            GameSettings.ThirdPerson = true;
            Vector3 start = new Vector3(40f, 0f, 20f); start.y = site.Contains(start) ? site.SurfaceY(start) + 0.05f : 0.3f;
            pi.PlaceAt(start, 90f);
            for (int i = 0; i < 30; i++) yield return null;
            int steps0 = body.StepsPlayed;
            StartCoroutine(WalkPlayer(mover, Vector3.right, 3.5f, 4.5f));
            for (int i = 0; i < 40; i++) yield return null;
            float camBack = -cam.transform.localPosition.z;
            var smr0 = body.rig.GetComponentInChildren<SkinnedMeshRenderer>();
            log.AppendLine($"INFO  walking: player {mover.transform.position}, grounded {mover.Grounded}, rig speed {body.rig.speed:0.0}, rig root {body.rig.transform.position}, head {(body.rig.Head ? body.rig.Head.position : Vector3.zero)}, mesh bounds {smr0.bounds.center} size {smr0.bounds.size}, enabled {smr0.enabled} active {smr0.gameObject.activeInHierarchy}, cam {cam.transform.position}");
            Check(camBack > 1.2f, $"third person: camera {camBack:0.0} m behind the player");
            Check(body.rig.GetComponentInChildren<SkinnedMeshRenderer>().shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.On, "third person: the body is drawn");
            yield return TempCamShot(mover.transform, new Vector3(2.2f, 0.6f, -2.8f), Vector3.up * 0.9f, "Screenshots/player_walk.png");
            look.enabled = true; // the screenshot froze it again
            yield return new WaitForSeconds(0.6f);
            Check(body.StepsPlayed - steps0 >= 3, $"footsteps while walking ({body.StepsPlayed - steps0} steps on {body.LastSurface})");
            GameSettings.ThirdPerson = false;
            yield return new WaitForSeconds(0.6f);
            Check(body.rig.GetComponentInChildren<SkinnedMeshRenderer>().shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly && cam.transform.localPosition.magnitude < 0.05f,
                "first person: camera back in the head, body only casts a shadow");
            GameSettings.ThirdPerson = tp0;

            // get in the pickup: the body sits in the seat, visible through the glass
            var trb = truck.GetComponent<Rigidbody>();
            Vector3 tp = new Vector3(120f, 0f, 22f); tp.y = site.SurfaceY(tp) + 0.05f;
            trb.isKinematic = true;
            truck.transform.SetPositionAndRotation(tp, Quaternion.Euler(0f, 60f, 0f));
            Physics.SyncTransforms();
            pi.PlaceAt(tp + truck.transform.right * -2.5f, 0f);
            yield return null;
            truck.Interact(pi);
            for (int i = 0; i < 10; i++) yield return null;
            Transform eye = null;
            foreach (var t in truck.GetComponentsInChildren<Transform>(true)) if (t.name == "CabView") eye = t;
            var head = body.rig.Head;
            float headErr = eye != null && head != null ? Vector3.Distance(head.position, eye.position) : 99f;
            Check(body.rig.pose == FPSBase.Player.MannequinRig.Pose.Sit && body.rig.transform.IsChildOf(truck.transform) && headErr < 0.2f,
                $"getting in: the driver sits in the cab (head {headErr:0.00} m from the eye point)");
            Material glass = null;
            foreach (var r in truck.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (r.name == "Windshield") glass = r.sharedMaterial;
                else foreach (var m in r.sharedMaterials)
                    if (m != null && m.name.Contains("Glass") && m.HasProperty("_BaseColor") && (glass == null || (glass.name != "Windshield" && m.GetColor("_BaseColor").a < glass.GetColor("_BaseColor").a))) glass = m; // the clearest pane (windshield), not a tinted rear one
            }
            Check(glass != null && glass.GetFloat("_SurfaceType") > 0.5f && glass.GetColor("_BaseColor").a < 0.5f, "cab windows are see-through glass");
            Check(body.rig.GetComponentInChildren<SkinnedMeshRenderer>().shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.On, "the seated driver is drawn (outside cab view)");
            Vector3 cabC = eye != null ? eye.position : tp + Vector3.up * 1.5f;
            yield return ShotAt(cabC + truck.transform.right * -2.6f + truck.transform.forward * 1.6f + Vector3.up * 0.3f, cabC - Vector3.up * 0.25f, "Screenshots/driver_in_cab.png");
            var fleetEx = FindObjectsByType<MiniExcavator>(FindObjectsSortMode.None);
            truck.Exit();
            yield return null;
            Check(body.rig.pose == FPSBase.Player.MannequinRig.Pose.Stand && body.rig.transform.parent == pi.transform, "getting out: the body comes back with you");
            trb.isKinematic = false;

            // a big excavator: driver visible through the glass cab
            MiniExcavator big = null;
            foreach (var e in fleetEx) if (e.displayName.Contains("20")) big = e;
            log.AppendLine($"INFO  excavators: {fleetEx.Length}, 20 t found {big != null}");
            if (big != null)
            {
                var erb = big.GetComponent<Rigidbody>();
                bool k0 = erb.isKinematic; erb.isKinematic = true;
                big.Interact(pi);
                for (int i = 0; i < 10; i++) yield return null;
                Transform bEye = null;
                foreach (var t in big.GetComponentsInChildren<Transform>(true)) if (t.name == "CabView") bEye = t;
                log.AppendLine($"INFO  excavator eye {(bEye ? bEye.position.ToString() : "none")}, occupied {big.Occupied}, active cam {(TuftRenderer.ActiveCamera() ? TuftRenderer.ActiveCamera().name : "none")}");
                if (bEye != null)
                    yield return ShotAt(bEye.position + bEye.right * -3.2f + bEye.forward * 2.2f + Vector3.up * 0.4f, bEye.position - Vector3.up * 0.3f, "Screenshots/excavator_driver.png");
                big.Exit();
                erb.isKinematic = k0;
                yield return null;
            }

            // settings apply without errors
            GraphicsApply.All();
            Check(Camera.main != null && Mathf.Abs(Camera.main.fieldOfView - GameSettings.Fov) < 20f, $"graphics settings applied (fov {GameSettings.Fov:0}, AA {GraphicsApply.AaNames[GameSettings.AntiAliasing]}, shadows {GameSettings.ShadowDistance:0} m)");
        }

        /// <summary>Screenshot from a temporary camera that follows `target` (doesn't touch the player's own camera).</summary>
        IEnumerator TempCamShot(Transform target, Vector3 offset, Vector3 lookOffset, string path)
        {
            var go = new GameObject("Shot Camera");
            var cam = go.AddComponent<Camera>();
            go.AddComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalCameraData>();
            cam.fieldOfView = 55f; cam.nearClipPlane = 0.05f; cam.farClipPlane = 1500f; cam.depth = 50;
            var rt = new RenderTexture(1600, 900, 24);
            cam.targetTexture = rt;
            for (int i = 0; i < 45; i++)
            {
                Vector3 c = target.position + offset, l = target.position + lookOffset;
                go.transform.SetPositionAndRotation(c, Quaternion.LookRotation(l - c));
                yield return null;
            }
            yield return RenderLate(cam, rt, path);
            Destroy(go); rt.Release();
        }

        IEnumerator WalkPlayer(FPSBase.Player.SourceMovement mover, Vector3 dir, float speed, float seconds)
        {
            for (float t = 0f; t < seconds; t += Time.deltaTime)
            {
                mover.GetComponent<CharacterController>().Move(dir * speed * Time.deltaTime);
                yield return null;
            }
        }

        IEnumerator PourStream(Vector3 from, MaterialLoad each, int frames)
        {
            for (int i = 0; i < frames; i++) { MaterialTransfer.Pour(from, each, null); yield return null; }
        }

        /// <summary>The shops in town: each is there, stands on the ground, and pictures of them.</summary>
        IEnumerator ShopShots()
        {
            var buyer = FindFirstObjectByType<GoldBuyer>(); var dealer = FindFirstObjectByType<VehicleDealer>();
            var pumps = FindObjectsByType<FuelPump>(FindObjectsSortMode.None);
            Check(buyer != null && dealer != null && pumps.Length >= 2, "the gold buyer, the dealer and two fuel pumps are there");
            if (buyer == null || dealer == null || pumps.Length == 0) yield break;
            foreach (var t in new[] { buyer.transform, dealer.transform, pumps[0].transform })
            {
                float g = Physics.Raycast(t.position + Vector3.up * 1.2f, Vector3.down, out var gh, 20f, ~0, QueryTriggerInteraction.Ignore) ? gh.point.y : -99f;
                log.AppendLine($"INFO  {t.name} at {t.position}, ground {g:F2}");
                Check(Mathf.Abs(g - t.position.y) < 2.5f, $"{t.name} stands on the ground (ground {g:F2}, it {t.position.y:F2})");
                Check(SafeZone.At(t.position) != null, $"{t.name} is in the town's safe zone");
            }
            yield return ShotAt(new Vector3(318f, 14f, 6f), new Vector3(342f, 1f, 33f), "Screenshots/shop_fuel.png");
            yield return ShotAt(new Vector3(566f, 12f, -60f), new Vector3(543f, 2f, -86f), "Screenshots/shop_gold.png");
            yield return ShotAt(new Vector3(566f, 14f, 80f), new Vector3(530f, 2f, 104f), "Screenshots/shop_dealer.png");
            yield return ShotAt(new Vector3(470f, 170f, -170f), new Vector3(470f, 0f, 10f), "Screenshots/shop_town.png");
        }

        /// <summary>(Nov 28 2026) "Make the transition between the gold mine area and town seamless, continue the grass for the whole
        /// map, fix the gap between areas": grass on the hills as thick as on the dirt fields, and pictures where they meet.</summary>
        IEnumerator SeamShots()
        {
            float G(float x, float z) => Physics.Raycast(new Vector3(x, 200f, z), Vector3.down, out var h, 400f, ~0, QueryTriggerInteraction.Ignore) ? h.point.y : 0f;
            var lps = FindObjectsByType<FPSBase.World.LowPolyTerrain>(FindObjectsSortMode.None);
            Check(lps.Length >= 2, $"both landscape tiles draw their ground ({lps.Length})");
            // where each picture looks: the town's west edge by the road in, the mine field's east edge, its north edge
            var spots = new (Vector3 eye, Vector3 at, string name)[]
            {
                (new Vector3(350f, 0f, -14f), new Vector3(364f, 0f, 30f), "seam_town_west"),
                (new Vector3(232f, 0f, -40f), new Vector3(210f, 0f, -10f), "seam_mine_east"),
                (new Vector3(80f, 0f, 76f), new Vector3(90f, 0f, 52f), "seam_mine_north"),
                (new Vector3(300f, 0f, 120f), new Vector3(260f, 0f, 150f), "grass_hills"),
            };
            foreach (var (eye0, at0, name) in spots)
            {
                Vector3 eye = eye0, at = at0;
                eye.y = G(eye.x, eye.z) + 2.2f; at.y = G(at.x, at.z) + 0.3f;
                yield return ShotAt(eye, at, $"Screenshots/{name}.png"); // (it waits there long enough for the grass round it to be made)
                foreach (var lp in lps)
                {
                    int n = lp.GrassTuftsAt(at);
                    if (n >= 0) log.AppendLine($"INFO  {name}: the hills' grass patch at {at} has {n} tufts ({lp.GrassPatches} patches made on {lp.name})");
                }
            }
            // a hill well away from the fields has grass about as thick as the field's
            Vector3 hill = new Vector3(280f, 0f, 160f);
            hill.y = G(hill.x, hill.z);
            yield return ShotAt(hill + new Vector3(-6f, 2f, -6f), hill, "Screenshots/grass_hill_close.png");
            int most = -1;
            foreach (var lp in lps) most = Mathf.Max(most, lp.GrassTuftsAt(hill));
            var hs = DigSite.At(hill); // (out there the country dig ground grows the grass now: its tufts to a 16 m patch)
            if (hs != null && hs.countryTile && hs.Contains(hill)) most = Mathf.Max(most, Mathf.RoundToInt(hs.TuftCount * 256f / (FPSBase.World.CountryGround.Own * FPSBase.World.CountryGround.Own)));
            Check(most > 400, $"grass grows on the hills away from the dirt fields, about as thick as on them ({most} tufts in a 16 m patch)");
        }

        /// <summary>(Nov 28 2026) "Make the entire map simulated dirt like the gold mine area is": out in the country the ground is dig
        /// ground, made round you as the hills are drawn, one ditch across the line between two pieces, kept when you go away and
        /// come back, and in the save.</summary>
        IEnumerator CountryTests()
        {
            var CG = typeof(FPSBase.World.CountryGround);
            Check(FPSBase.World.CountryGround.Enabled, "the country dig ground is on");
            var cam = Camera.main != null ? Camera.main : TuftRenderer.ActiveCamera();
            var player = cam != null ? cam.GetComponentInParent<FPSBase.Player.SourceMovement>() : null;
            if (player != null) { player.enabled = false; var pl = player.GetComponent<FPSBase.Player.PlayerLook>(); if (pl != null) pl.enabled = false; }
            var vcam = cam != null ? cam.GetComponent<VehicleCamera>() : null; if (vcam != null) vcam.enabled = false;
            float G(float x, float z) => FPSBase.World.LowPolyTerrain.DrawnHeightAt(x, z, out float y) ? y : 0f;
            // out on the hills east of the mine, on the line between two pieces (x = 252 = 9 x 28)
            Vector3 p = new Vector3(252f, 0f, -30f); p.y = G(p.x, p.z);
            IEnumerator Stand(Vector3 at, int steps)
            {
                for (int i = 0; i < steps; i++)
                {
                    if (cam != null) cam.transform.SetPositionAndRotation(at + new Vector3(0f, 3f, -8f), Quaternion.LookRotation(new Vector3(0f, -3f, 8f)));
                    FPSBase.World.CountryGround.Step(at);
                    yield return null;
                }
            }
            var sw = System.Diagnostics.Stopwatch.StartNew();
            FPSBase.World.CountryGround.Made = 0; FPSBase.World.CountryGround.MakeMs = 0;
            yield return Stand(p, 80);
            log.AppendLine($"INFO  country ground round {p}: {FPSBase.World.CountryGround.AliveCount} pieces whole, {FPSBase.World.CountryGround.Made} made at {FPSBase.World.CountryGround.MakeMs / Mathf.Max(1, FPSBase.World.CountryGround.Made):0} ms each (loop {FPSBase.World.CountryGround.LoopMs / Mathf.Max(1, FPSBase.World.CountryGround.Made):0}, heights {FPSBase.World.CountryGround.HeightsMs / Mathf.Max(1, FPSBase.World.CountryGround.Made):0}, hard {FPSBase.World.CountryGround.HardMs / Mathf.Max(1, FPSBase.World.CountryGround.Made):0}, waking {FPSBase.World.CountryGround.WakeMs / Mathf.Max(1, FPSBase.World.CountryGround.Made):0}; then the hills redrawn {FPSBase.World.CountryGround.LandMs / Mathf.Max(1, FPSBase.World.CountryGround.Made):0})");
            var west = DigSite.At(p + new Vector3(-1f, 0f, 0f)); var east = DigSite.At(p + new Vector3(1f, 0f, 0f));
            Check(west != null && east != null && west.countryTile && east.countryTile && west != east, "the country is dig ground, in pieces either side of the line");
            if (west == null || east == null || !west.countryTile || !east.countryTile) yield break;
            log.AppendLine($"INFO  the piece west of the line: {west.TuftCount} tufts, {west.HardCount} of {west.Res * west.Res} squares can't be dug");
            Check(FPSBase.World.CountryGround.AliveCount >= 12, $"the pieces round you are made ({FPSBase.World.CountryGround.AliveCount})");
            // it's the ground just as the hills were drawn
            float worst = 0f;
            for (int k = 0; k < 40; k++)
            {
                Vector3 q = p + new Vector3(Random.Range(-40f, 40f), 0f, Random.Range(-40f, 40f));
                var s = DigSite.At(q);
                if (s == null || !s.countryTile || !s.Contains(q)) continue;
                worst = Mathf.Max(worst, Mathf.Abs(s.SurfaceY(q) - G(q.x, q.z)));
            }
            Check(worst < 0.03f, $"the dig ground is where the hills were drawn (worst {worst * 100f:0.0} cm)");
            // you stand on it: the physics ground is it, not the hills under it
            Vector3 q0 = p + new Vector3(-6f, 0f, 3f);
            bool onIt = Physics.Raycast(q0 + Vector3.up * 20f, Vector3.down, out var h0, 40f, ~0, QueryTriggerInteraction.Ignore) && DigSite.IsSiteCollider(h0.collider);
            Check(onIt, $"what you stand on out there is the dig ground ({(h0.collider != null ? h0.collider.name : "nothing")})");
            // a ditch dug across the line between the two pieces: the same ditch in both
            float before = west.SurfaceY(p);
            float floorY = before - 1.2f;
            west.TestCut(p + new Vector3(-0.5f, 0f, 0f), 1.4f, 0.6f, (x, z) => floorY);
            east.TestCut(p + new Vector3(0.8f, 0f, 0f), 1.4f, 0.6f, (x, z) => floorY);
            for (int i = 0; i < 5; i++) yield return null;
            float diff = 0f, deepest = 0f;
            for (float dx = -1.5f; dx <= 1.5f; dx += 0.25f)
            {
                Vector3 q = p + new Vector3(dx, 0f, 0f);
                diff = Mathf.Max(diff, Mathf.Abs(west.SurfaceY(q) - east.SurfaceY(q)));
                deepest = Mathf.Max(deepest, before - DigSite.At(q).SurfaceY(q));
            }
            Check(deepest > 1f && diff < 0.02f, $"a ditch dug across the line between two pieces is one ditch ({deepest:0.00} m deep, the two differ by {diff * 100f:0.0} cm)");
            bool fell = Physics.Raycast(p + Vector3.up * 20f, Vector3.down, out var h1, 40f, ~0, QueryTriggerInteraction.Ignore);
            Check(fell && h1.point.y < before - 0.9f, $"and you can go down in it (solid ground at {(fell ? h1.point.y - before : 0f):0.00} m)");
            yield return ShotAt(p + new Vector3(-4f, 3f, -6f), p + Vector3.down * 0.8f, "Screenshots/country_ditch.png");
            // grain dirt poured out over the line: it lands and becomes ground on both sides, none lost
            {
                FPSBase.Grains.GrainArgs.GrainDirt = true;
                Vector3 g0 = p + new Vector3(0f, 0f, 6f); g0.y = DigSite.At(g0).SurfaceY(g0);
                FPSBase.Grains.GrainGround.Site = DigSite.At(g0);
                var sim = FPSBase.Grains.GrainSim.Ensure();
                if (sim != null)
                {
                    sim.Center(g0);
                    for (int i = 0; i < 10; i++) yield return new WaitForFixedUpdate();
                    // (the ground's volume over the spot, either side of the line: what's piled on it)
                    float Vol(bool w)
                    {
                        float v = 0f, a = 0.125f * 0.125f;
                        for (float x = -5f; x < 5f; x += 0.125f)
                            for (float z = -5f; z < 5f; z += 0.125f)
                            {
                                Vector3 q = g0 + new Vector3(x + 0.0625f, 0f, z + 0.0625f);
                                if ((q.x < p.x) != w) continue;
                                var s2 = DigSite.At(q); if (s2 != null && s2.Contains(q)) v += s2.SurfaceY(q) * a;
                            }
                        return v;
                    }
                    float looseW0 = Vol(true), looseE0 = Vol(false), lost0 = FPSBase.Grains.GrainGround.LooseLost;
                    int made = 0;
                    for (int f = 0; f < 40; f++)
                    {
                        for (int j = 0; j < 100; j++)
                        {
                            Vector3 at = g0 + new Vector3(Random.Range(-1.6f, 1.6f), 1.5f + Random.Range(0f, 0.8f), Random.Range(-1.2f, 1.2f));
                            if (sim.SpawnRaw(at, Vector3.down, FPSBase.Grains.GrainSoil.Topsoil, false, 0.2f) >= 0) made++;
                        }
                        yield return new WaitForFixedUpdate();
                    }
                    for (int i = 0; i < 300; i++) yield return new WaitForFixedUpdate();
                    log.AppendLine($"INFO    after pouring: {sim.AliveCount} grains alive, {sim.AwakeCount} awake, flushed {sim.FlushedGrains}, the grains' ground at the middle {FPSBase.Grains.GrainGround.Height(g0.x, g0.z) - g0.y:0.00}, window on it {sim.Covers(g0, 2f)}; spawned {sim.SpawnedGrains}, settled {sim.SettledGrains}, caught {sim.CaughtGrains}, banked {sim.BankedGrains}; the grains' ground is {(FPSBase.Grains.GrainGround.Site != null ? FPSBase.Grains.GrainGround.Site.name : "none")}");
                    sim.SettleLoose();
                    log.AppendLine($"INFO    settled: {sim.AliveCount} alive, flushed {sim.FlushedGrains}");
                    for (int i = 0; i < 5; i++) yield return null;
                    float vol = made * FPSBase.Grains.GrainSim.Vg;
                    float gotW = Vol(true) - looseW0, gotE = Vol(false) - looseE0, lost = FPSBase.Grains.GrainGround.LooseLost - lost0;
                    log.AppendLine($"INFO  grains poured over the line: {vol:0.00} m3; ground now holds {gotW:0.00} (west) + {gotE:0.00} (east), lost {lost:0.000}");
                    Check(gotW > 0.15f * vol && gotE > 0.15f * vol && gotW + gotE > 0.85f * vol && lost < 0.05f * vol, $"grain dirt poured over the line between two pieces piles up on both, none lost ({gotW + gotE:0.00} of {vol:0.00} m3)");
                }
                FPSBase.Grains.GrainArgs.GrainDirt = false;
            }
            // away and back: kept
            Vector3 far = p + new Vector3(0f, 0f, 260f); far.y = G(far.x, far.z);
            yield return Stand(far, 120);
            log.AppendLine($"INFO  260 m away: {FPSBase.World.CountryGround.AliveCount} whole, {FPSBase.World.CountryGround.AsleepCount} asleep");
            Check(FPSBase.World.CountryGround.AsleepCount >= 2, $"gone away, the worked pieces are kept (asleep: {FPSBase.World.CountryGround.AsleepCount})");
            bool farSolid = Physics.Raycast(p + Vector3.up * 20f, Vector3.down, out var h2, 40f, ~0, QueryTriggerInteraction.Ignore);
            Check(farSolid && h2.point.y < before - 0.9f, $"asleep, the ditch is still there to stand in ({(farSolid ? h2.point.y - before : 0f):0.00} m)");
            yield return Stand(p, 80);
            var w2 = DigSite.At(p + new Vector3(-1f, 0f, 0f));
            Check(w2 != null && w2.countryTile && before - w2.SurfaceY(p) > 1f, $"back again, the ditch is just as it was ({(w2 != null ? before - w2.SurfaceY(p) : 0f):0.00} m deep)");
            // in the save
            var ms = new System.IO.MemoryStream();
            FPSBase.World.CountryGround.Write(new System.IO.BinaryWriter(ms));
            long bytes = ms.Length;
            FPSBase.World.CountryGround.Clear();
            yield return null;
            ms.Position = 0;
            FPSBase.World.CountryGround.Read(new System.IO.BinaryReader(ms));
            var w3 = DigSite.At(p + new Vector3(-1f, 0f, 0f));
            Check(w3 != null && w3.countryTile && before - w3.SurfaceY(p) > 1f, $"saved and loaded ({bytes / 1024} KB), the ditch is there ({(w3 != null ? before - w3.SurfaceY(p) : 0f):0.00} m deep)");
            // what it costs a frame: standing out there with the pieces round you, and with them switched off
            yield return Stand(p, 60);
            float t0 = 0f; for (int i = 0; i < 120; i++) { if (cam != null) cam.transform.SetPositionAndRotation(p + new Vector3(0f, 3f, -8f), Quaternion.LookRotation(new Vector3(0f, -3f, 8f))); yield return null; t0 += Time.unscaledDeltaTime; }
            var root = FPSBase.World.CountryGround.Instance != null ? FPSBase.World.CountryGround.Instance.gameObject : null;
            if (root != null)
            {
                foreach (Transform c in root.transform) c.gameObject.SetActive(false);
                root.GetComponent<FPSBase.World.CountryGround>().enabled = false;
                float t1 = 0f; for (int i = 0; i < 120; i++) { yield return null; t1 += Time.unscaledDeltaTime; }
                foreach (Transform c in root.transform) c.gameObject.SetActive(true);
                root.GetComponent<FPSBase.World.CountryGround>().enabled = true;
                log.AppendLine($"INFO  a frame out there: {t0 / 120f * 1000f:0.0} ms with {FPSBase.World.CountryGround.AliveCount} pieces of country dig ground round you, {t1 / 120f * 1000f:0.0} ms with them off");
            }
            log.AppendLine($"INFO  took {sw.Elapsed.TotalSeconds:0.0} s");
        }

        /// <summary>(Nov 28 2026) "yes fix the lag also there is floating trees", "theres also gaps in the road": the map a player
        /// sent (seed 12345, hills 0.21, cliffs 1, mountains 1, rivers 4, big): no long frames after it's made, no tree or rock
        /// standing clear of the ground, and nothing of the ground showing through the highway.</summary>
        /// <summary>(Nov 28 2026) "when digging outside of the gold mine zone like for example by a river the ground is very hard
        /// compared and its almost impossible to dig smoothly": the same excavator, the same dig, in the mine and out by a river
        /// (its bucket in the piece of ground it stands on, and reaching over into the next).</summary>
        IEnumerator CountryDigTests()
        {
            var ms = FPSBase.World.MapSettings.Default; ms.seed = 12345; ms.hills = 0.21f; ms.cliffs = 1f; ms.mountains = 1f; ms.rivers = 4; ms.size = 2;
            FPSBase.World.WorldGen.Generate(ms);
            yield return null;
            var e = FindFirstObjectByType<MiniExcavator>();
            Check(e != null, "an excavator to dig with");
            if (e == null) yield break;
            var rb = e.GetComponent<Rigidbody>();
            var cam = Camera.main != null ? Camera.main : TuftRenderer.ActiveCamera();
            var player = cam != null ? cam.GetComponentInParent<FPSBase.Player.SourceMovement>() : null;
            if (player != null) { player.enabled = false; var pl = player.GetComponent<FPSBase.Player.PlayerLook>(); if (pl != null) pl.enabled = false; }
            var vcam = cam != null ? cam.GetComponent<VehicleCamera>() : null; if (vcam != null) vcam.enabled = false;
            // a river bank out in the country
            Vector3 bank = Vector3.zero; bool found = false;
            foreach (var rv in FPSBase.World.WorldGen.Rivers)
            {
                if (rv.creek || found) continue;
                for (int j = 20; j < rv.path.Count - 20 && !found; j += 5)
                {
                    var q = rv.path[j];
                    if (FPSBase.World.WorldGen.Protected(q.x, q.z) > 0.01f || Mathf.Abs(q.x - FPSBase.World.WorldGen.HighwayX(q.z)) < 90f) continue;
                    var gb = FPSBase.World.WorldGen.Bounds;
                    if (q.x < gb.xMin + 100f || q.x > gb.xMax - 100f || q.z < gb.yMin + 100f || q.z > gb.yMax - 100f) continue;
                    Vector3 d = rv.path[j + 2] - rv.path[j - 2]; d.y = 0f; d.Normalize();
                    Vector3 s = new Vector3(d.z, 0f, -d.x);
                    for (float o = rv.halfWidth + 3f; o < rv.halfWidth + 12f; o += 1f)
                    {
                        Vector3 c = q + s * o;
                        if (FPSBase.World.WorldGen.WaterEdge(c.x, c.z) > 4f && FPSBase.World.WorldGen.Slope(c.x, c.z) < 0.15f) { bank = c; found = true; break; }
                    }
                }
            }
            Check(found, "a flat river bank out in the country");
            if (!found) yield break;
            var k0 = FPSBase.World.CountryGround.KeyAt(bank.x, bank.z);
            float own = FPSBase.World.CountryGround.Own;
            var spots = new System.Collections.Generic.List<(string name, Vector3 at)>
            {
                ("in the mine", new Vector3(30f, 0f, -120f)),
                ("by a river, the bucket in the same piece", new Vector3(k0.x * own + 3f, 0f, k0.y * own + own * 0.5f)),
                ("by a river, the bucket reaching into the next piece", new Vector3((k0.x + 1) * own - 1.5f, 0f, k0.y * own + own * 0.5f)),
            };
            float minePeak = 0f;
            foreach (var (name, at0) in spots)
            {
                Vector3 at = at0;
                bool country = name != "in the mine";
                if (country)
                {
                    FPSBase.World.CountryGround.Made = 0; FPSBase.World.CountryGround.MakeMs = 0; FPSBase.World.CountryGround.LoopMs = 0; FPSBase.World.CountryGround.HeightsMs = 0; FPSBase.World.CountryGround.HardMs = 0; FPSBase.World.CountryGround.WakeMs = 0; FPSBase.World.CountryGround.LandMs = 0;
                    for (int i = -1; i <= 1; i++) for (int j = -1; j <= 1; j++) FPSBase.World.CountryGround.Ensure(new Vector2Int(k0.x + i, k0.y + j));
                    int mn = Mathf.Max(1, FPSBase.World.CountryGround.Made);
                    log.AppendLine($"INFO  {FPSBase.World.CountryGround.Made} pieces made, {FPSBase.World.CountryGround.MakeMs / mn:0} ms each (loop {FPSBase.World.CountryGround.LoopMs / mn:0}, heights {FPSBase.World.CountryGround.HeightsMs / mn:0}, hard {FPSBase.World.CountryGround.HardMs / mn:0}, waking {FPSBase.World.CountryGround.WakeMs / mn:0}; the hills redrawn {FPSBase.World.CountryGround.LandMs / mn:0})");
                    for (int i = 0; i < 30; i++) { if (cam != null) cam.transform.position = at + Vector3.up * 8f; FPSBase.World.CountryGround.Step(at); yield return null; }
                }
                var site = DigSite.At(at);
                if (country)
                {
                    var ek = FPSBase.World.CountryGround.KeyAt(at.x, at.z);
                    var es = FPSBase.World.CountryGround.Ensure(ek);
                    log.AppendLine($"INFO  the piece {ek} at {at}: {(es == null ? "none" : $"made, live {es.Live}, holds the spot {es.Contains(at)}")}; bank at {bank} (piece {k0})");
                }
                at.y = site.SurfaceY(at);
                rb.isKinematic = true;
                e.transform.SetPositionAndRotation(at, Quaternion.LookRotation(Vector3.right));
                e.SetPose(10f, -70f, 0f, 0f);
                e.bucketLoad = default;
                Physics.SyncTransforms();
                for (int i = 0; i < 5; i++) yield return null;
                var tipSite = DigSite.At(e.bucketTip.position);
                log.AppendLine($"INFO  {name}: machine on {(site.countryTile ? "country piece " + FPSBase.World.CountryGround.KeyAt(at.x, at.z) : "the mine")}, bucket over {(tipSite.countryTile ? "country piece " + FPSBase.World.CountryGround.KeyAt(e.bucketTip.position.x, e.bucketTip.position.z) : "the mine")} ({e.bucketTip.position.x - at.x:0.0} m out); ground there: {site.GroundNameAt(e.bucketTip.position, out _)}");
                float tDown = 0f, over = 0f, pen = 0f; int st0 = e.Stalls;
                float y0 = tipSite.SurfaceY(e.bucketTip.position);
                for (float t = 0f; t < 6f && !DigSite.At(e.bucketTip.position).IsUnderground(e.bucketTip.position + Vector3.down * 0.25f * e.sizeScale); t += Time.deltaTime)
                {
                    e.TestControl(new MiniExcavator.Inputs { boom = -1f }); tDown = t + Time.deltaTime;
                    over = Mathf.Max(over, e.Overload); pen = Mathf.Max(pen, e.LastPenetration);
                    yield return null;
                }
                float peak = 0f;
                for (float t = 0f; t < 5f && e.bucketLoad.volume < e.bucketCapacity * 0.98f; t += Time.deltaTime)
                {
                    e.TestControl(new MiniExcavator.Inputs { stick = -1f, bucket = -0.6f, boom = -0.15f });
                    peak = Mathf.Max(peak, e.bucketLoad.volume); over = Mathf.Max(over, e.Overload); pen = Mathf.Max(pen, e.LastPenetration);
                    yield return null;
                }
                for (float t = 0f; t < 3f; t += Time.deltaTime) { e.TestControl(new MiniExcavator.Inputs { bucket = -1f, boom = 1f }); peak = Mathf.Max(peak, e.bucketLoad.volume); yield return null; }
                e.TestControl(new MiniExcavator.Inputs());
                log.AppendLine($"INFO    teeth in the ground after {tDown:0.0} s; bucket filled to {peak:0.000} of {e.bucketCapacity:0.00} m3; {e.Stalls - st0} stalls; pushed back by the ground up to {over:0.00} of its weight, {pen:0.000} m past the firm ground");
                if (!country) minePeak = peak;
                else Check(peak > minePeak * 0.75f && tDown < 5.5f, $"{name}: it digs as well as in the mine ({peak:0.000} m3 to the mine's {minePeak:0.000})");
                // (back out of the hole for the next)
                for (float t = 0f; t < 1.5f; t += Time.deltaTime) { e.TestControl(new MiniExcavator.Inputs { boom = 1f }); yield return null; }
                e.TestControl(new MiniExcavator.Inputs());
            }
            rb.isKinematic = false;
            // a dozer's cut, in the mine and out by the river across the line between two pieces of ground
            var dz = FindFirstObjectByType<Bulldozer>();
            if (dz != null && dz.bladeEdge != null)
            {
                var drb = dz.GetComponent<Rigidbody>(); drb.isKinematic = true;
                float mineCut = -1f;
                foreach (var (name, start) in new[] { ("in the mine", new Vector3(20f, 0f, -110f)), ("by a river, across into the next piece", new Vector3((k0.x + 1) * own - 9f, 0f, k0.y * own + own * 0.5f)) })
                {
                    Vector3 at = start;
                    var s0 = DigSite.At(at); at.y = s0.SurfaceY(at);
                    dz.transform.SetPositionAndRotation(at, Quaternion.LookRotation(Vector3.right));
                    Physics.SyncTransforms();
                    float ahead = Vector3.Dot(dz.bladeEdge.position - at, Vector3.right);
                    // the path the blade goes over, and the ground there before
                    var pts = new System.Collections.Generic.List<Vector3>();
                    for (float u = 1f; u < 7f; u += 0.25f) pts.Add(at + Vector3.right * (ahead + u));
                    var before = pts.ConvertAll(q => DigSite.At(q).NativeY(q));
                    float step = 0.05f;
                    for (int i = 0; i < 160; i++)
                    {
                        Vector3 pos = at + Vector3.right * (i * step);
                        pos.y = DigSite.At(pos).SurfaceY(pos);
                        dz.transform.position = pos; Physics.SyncTransforms();
                        var be = dz.bladeEdge.position; float gy = DigSite.At(be).NativeY(be);
                        dz.bladeEdge.position = new Vector3(be.x, gy - 0.12f, be.z); // (the blade a little into the ground)
                        dz.Work(1.5f, step / 1.5f);
                        dz.bladeEdge.position = be;
                        if ((i & 7) == 0) yield return null;
                    }
                    float cut = 0f; int n = 0;
                    for (int i = 0; i < pts.Count; i++) { if (Vector3.Dot(pts[i] - at, Vector3.right) > 160 * step + ahead) continue; cut += before[i] - DigSite.At(pts[i]).NativeY(pts[i]); n++; }
                    cut /= Mathf.Max(1, n);
                    log.AppendLine($"INFO  dozer {name}: body on {(s0.countryTile ? "piece " + FPSBase.World.CountryGround.KeyAt(at.x, at.z) : "the mine")}, blade reaching to {(DigSite.At(dz.bladeEdge.position).countryTile ? "piece " + FPSBase.World.CountryGround.KeyAt(dz.bladeEdge.position.x, dz.bladeEdge.position.z) : "the mine")}; cut {cut * 100f:0.0} cm deep on average along its path");
                    if (mineCut < 0f) mineCut = cut;
                    else Check(cut > mineCut * 0.6f, $"a dozer cuts out in the country as in the mine, across the pieces too ({cut * 100f:0.0} cm to {mineCut * 100f:0.0} cm)");
                }
                drb.isKinematic = false;
            }
        }

        /// <summary>(Nov 28 2026) "make the property for sale all differnt sizes measured in acres and prices and locations etc. with
        /// some being crown land you cannot buy and cannot dig there. also make the red forsale signs have the price and acres etc on
        /// them. and be able to buy them from the sign."</summary>
        IEnumerator LandTests()
        {
            var ms = FPSBase.World.MapSettings.Default; ms.seed = 12345; ms.hills = 0.21f; ms.cliffs = 1f; ms.mountains = 1f; ms.rivers = 4; ms.size = 2;
            FPSBase.World.WorldGen.RoadDiag = true;
            FPSBase.World.WorldGen.Generate(ms);
            FPSBase.World.WorldGen.RoadDiag = false;
            yield return null;
            var mk = FPSBase.World.PropertyMarket.Instance;
            Check(mk != null && mk.Lots.Count >= 60, $"land for sale all over the map ({(mk != null ? mk.Lots.Count : 0)} lots)");
            if (mk == null || mk.Lots.Count == 0) yield break;
            float minA = float.MaxValue, maxA = 0f, minPa = float.MaxValue, maxPa = 0f; int small = 0, mid = 0, big = 0;
            foreach (var l in mk.Lots)
            {
                minA = Mathf.Min(minA, l.Acres); maxA = Mathf.Max(maxA, l.Acres);
                float pa = l.price / l.Acres; minPa = Mathf.Min(minPa, pa); maxPa = Mathf.Max(maxPa, pa);
                if (l.Acres < 2f) small++; else if (l.Acres < 10f) mid++; else big++;
            }
            log.AppendLine($"INFO  {mk.Lots.Count} lots: {minA:0.0} to {maxA:0.0} acres ({small} under 2, {mid} of 2 to 10, {big} of 10 or more), ${minPa:N0} to ${maxPa:N0} an acre; {mk.Crown.Count} pieces of crown land");
            Check(minA < 1.5f && maxA > 12f && small >= 5 && big >= 3, "the lots are all sizes, from about an acre to over twelve");
            Check(maxPa > minPa * 1.8f, $"and priced by where they are and what they're like (${minPa:N0} to ${maxPa:N0} an acre)");
            Check(mk.Crown.Count >= 3, $"some of the land is crown land ({mk.Crown.Count} pieces)");
            bool overlap = false;
            foreach (var l in mk.Lots) foreach (var c in mk.Crown) if (l.r.Overlaps(c.r)) overlap = true;
            Check(!overlap, "no lot for sale is on crown land");
            // the sign: what's on it, and buying from it
            var lot = mk.Lots.Find(l => l.owner == 0 && !l.frontage) ?? mk.Lots[0];
            // (Nov 29 2026) the phone's Show property lines: a blue line on the ground round the lot's edges
            {
                mk.ShowOutline(lot); yield return null;
                var ol = mk.Outline;
                int on = 0; float worstOff = 0f; var r = lot.r;
                if (ol != null && ol.enabled)
                    for (int i = 0; i < ol.positionCount; i++)
                    {
                        Vector3 q = ol.GetPosition(i);
                        float edge = Mathf.Min(Mathf.Min(Mathf.Abs(q.x - r.xMin), Mathf.Abs(q.x - r.xMax)), Mathf.Min(Mathf.Abs(q.z - r.yMin), Mathf.Abs(q.z - r.yMax)));
                        if (edge < 0.05f) on++;
                        worstOff = Mathf.Max(worstOff, Mathf.Abs(q.y - 0.3f - FPSBase.World.WorldGen.GroundY(q.x, q.z)));
                    }
                Check(ol != null && ol.enabled && ol.positionCount > 20 && on == ol.positionCount, $"Show property lines: a line round the lot's edges ({(ol != null ? ol.positionCount : 0)} points, {on} on the edge)");
                Check(worstOff < 1.5f, $"along the ground ({worstOff:0.00} m off it at most)");
                mk.ShowOutline(null); yield return null;
                Check(ol == null || !ol.enabled, "and Hide takes it away");
            }
            // (Nov 29 2026, "there should be dirt forest service roads that are proc generated with the map that go to each property. not on
            // to the property its self but just to the edge and place the buy sign next to it") the forest roads
            {
                var roads = FPSBase.World.WorldGen.ForestRoads;
                int back = 0, gated = 0, gateOnEdge = 0, signBy = 0, joined = 0; float worstIn = 0f, worstGrade = 0f, worstOff = 0f; string worstAt = "", offAt = "";
                foreach (var l in mk.Lots) if (!l.frontage) { back++; if (l.gate.HasValue) gated++; }
                log.AppendLine($"INFO  {roads.Count} forest roads; {gated} of {back} lots off the highway have one to them ({FPSBase.World.WorldGen.ForestRoadMisses} out of reach), worked out in {FPSBase.World.WorldGen.ForestRoadMs:0} ms");
                Check(FPSBase.World.WorldGen.ForestRoadMs < 3000, $"worked out quick enough when the map's made ({FPSBase.World.WorldGen.ForestRoadMs:0} ms)");
                // (the rest are up hills too steep for a road: their pages say there's no road to them)
                // (Nov 29 2026: a road that'd have to switch back on itself up a hill, or come off the highway straight onto a bridge too steep, isn't laid)
                Check(back > 0 && gated >= back * 0.58f, $"a forest road runs out to most lots off the highway ({gated} of {back})");
                foreach (var l in mk.Lots)
                {
                    if (!l.gate.HasValue) continue;
                    var g = l.gate.Value; var r = l.r;
                    float edge = Mathf.Min(Mathf.Min(Mathf.Abs(g.x - r.xMin), Mathf.Abs(g.x - r.xMax)), Mathf.Min(Mathf.Abs(g.y - r.yMin), Mathf.Abs(g.y - r.yMax)));
                    if (edge < 0.6f && FPSBase.World.WorldGen.ForestRoadDistance(g.x - l.gateDir.x * 3f, g.y - l.gateDir.y * 3f) < FPSBase.World.WorldGen.ForestRoadHalf) gateOnEdge++;
                    if (l.sign != null)
                    {
                        Vector3 sp = l.sign.transform.position;
                        float toGate = Vector2.Distance(new Vector2(sp.x, sp.z), g), off = FPSBase.World.WorldGen.ForestRoadDistance(sp.x, sp.z);
                        if (toGate < FPSBase.World.WorldGen.ForestRoadHalf + 5f && off > FPSBase.World.WorldGen.ForestRoadHalf + 0.3f) signBy++;
                    }
                }
                Check(gateOnEdge == gated, $"each runs right to its lot's edge ({gateOnEdge} of {gated})");
                Check(signBy == gated, $"and the lot's For Sale sign stands beside the road where it ends, off it ({signBy} of {gated})");
                foreach (var rd in roads)
                {
                    var a = rd[0];
                    bool hw = FPSBase.World.WorldGen.OnHighway(a.x, a.z, 6f);
                    bool other = false;
                    foreach (var rd2 in roads) { if (rd2 == rd) continue; foreach (var q in rd2) if ((q - a).sqrMagnitude < 8f * 8f) { other = true; break; } if (other) break; }
                    if (hw || other) joined++;
                    for (int i = 0; i < rd.Count; i++)
                    {
                        var p = rd[i];
                        // (not over anyone's lot: only its last few metres come up to the edge)
                        foreach (var l in mk.Lots) { var r = l.r; if (r.Contains(new Vector2(p.x, p.z))) worstIn = Mathf.Max(worstIn, Mathf.Min(Mathf.Min(p.x - r.xMin, r.xMax - p.x), Mathf.Min(p.z - r.yMin, r.yMax - p.z))); }
                        if (i > 0) { float run = Vector2.Distance(new Vector2(p.x, p.z), new Vector2(rd[i - 1].x, rd[i - 1].z)); if (run > 0.5f && Mathf.Abs(p.y - rd[i - 1].y) / run > worstGrade) { worstGrade = Mathf.Abs(p.y - rd[i - 1].y) / run; worstAt = $"{p} (point {i} of {rd.Count})"; } }
                        if (i % 5 == 0 && !FPSBase.World.WorldGen.OnHighway(p.x, p.z, 8f) && FPSBase.World.WorldGen.WaterEdge(p.x, p.z) > 4f && Mathf.Abs(FPSBase.World.WorldGen.GroundY(p.x, p.z) - p.y) > worstOff) { worstOff = Mathf.Abs(FPSBase.World.WorldGen.GroundY(p.x, p.z) - p.y); offAt = $"{p}, point {i} of {rd.Count}, ground {FPSBase.World.WorldGen.GroundY(p.x, p.z):0.00}, {NearOther(roads, rd, p)}"; }
                    }
                }
                Check(roads.Count > 0 && joined == roads.Count, $"each comes off the highway or another forest road ({joined} of {roads.Count})");
                Check(worstIn < FPSBase.World.WorldGen.Easement + 0.6f, $"none runs across a lot: only along a lot line, where there's no way round ({worstIn:0.00} m in at most)");
                Check(worstGrade < 0.36f, $"none too steep for a pickup ({worstGrade * 100f:0} % at the steepest{(worstGrade >= 0.3f ? $", at {worstAt}" : "")})");
                Check(FPSBase.World.WorldGen.ForestBridges.Count > 0, $"timber bridges carry them over the rivers ({FPSBase.World.WorldGen.ForestBridges.Count})");
                {
                    int solidN = 0; foreach (var bc in FindObjectsByType<BoxCollider>(FindObjectsSortMode.None)) if (bc.name == "Deck") solidN++;
                    Check(solidN >= FPSBase.World.WorldGen.ForestBridges.Count, $"and they're solid to drive over, one straight deck each ({solidN} decks, {FPSBase.World.WorldGen.ForestHairpins} roads not laid for hairpins)");
                    // (Nov 29 2026, "the bridges and dirt roads need to align smoothly with no gaps") along each bridge and its road either
                    // side, looked down on every half metre: the top is the road's height all the way, no gap, no step
                    float worstStep = 0f; string stepAt = ""; int looked = 0;
                    foreach (var (road, a, b) in FPSBase.World.WorldGen.ForestBridges)
                    {
                        var rd = roads[road];
                        int i0 = Mathf.Max(0, a - 4), i1 = Mathf.Min(rd.Count - 1, b + 4);
                        for (int i = i0; i < i1; i++)
                            for (float t = 0f; t < 1f; t += 0.25f)
                            {
                                Vector3 q = Vector3.Lerp(rd[i], rd[i + 1], t);
                                float want = q.y + (i >= a && i < b ? 0.07f : 0f);
                                var hitsB = Physics.RaycastAll(q + Vector3.up * 4f, Vector3.down, 12f, ~0, QueryTriggerInteraction.Ignore);
                                float best = float.MinValue; foreach (var h in hitsB) if (h.collider.attachedRigidbody == null && h.point.y < q.y + 1f) best = Mathf.Max(best, h.point.y);
                                if (best == float.MinValue) continue;
                                looked++;
                                float off = Mathf.Abs(best - want);
                                if (off > worstStep) { worstStep = off; stepAt = $"{q} ({(i >= a && i < b ? "on the bridge" : "on the road")}, hit {best:0.00}, point {i} of bridge {a}..{b}, {NearOther(roads, rd, q)})"; }
                            }
                    }
                    Check(looked > 0 && worstStep < 0.25f, $"each bridge meets its road level, no gap or step ({worstStep:0.00} m at worst of {looked} looks{(worstStep >= 0.25f ? $", at {stepAt}" : "")})");
                    if (FPSBase.World.WorldGen.ForestBridges.Count > 0)
                    {
                        var (r0, a0, b0) = FPSBase.World.WorldGen.ForestBridges[0];
                        Vector3 m0 = (roads[r0][a0] + roads[r0][b0]) * 0.5f, dd = roads[r0][b0] - roads[r0][a0]; dd.y = 0f;
                        Vector3 sideV = Vector3.Cross(Vector3.up, dd.normalized);
                        yield return ShotAt(m0 + sideV * 14f + Vector3.up * 6f - dd.normalized * 6f, m0, "Screenshots/forest_bridge.png");
                        yield return ShotAt(roads[r0][Mathf.Max(0, a0 - 6)] + Vector3.up * 2.2f, roads[r0][b0], "Screenshots/forest_bridge_drive.png");
                    }
                }
                // (and no zig-zags: how sharply each turns, over 10 m)
                {
                    float sharp = 0f; string sharpAt = "";
                    foreach (var rd in roads)
                        for (int i = 8; i + 10 < rd.Count; i++)
                        {
                            Vector3 u = rd[i] - rd[i - 8], v = rd[Mathf.Min(rd.Count - 1, i + 8)] - rd[i]; u.y = v.y = 0f;
                            float ang = Vector3.Angle(u, v);
                            if (ang > sharp) { sharp = ang; sharpAt = $"{rd[i]}"; }
                        }
                    Check(sharp <= 110f, $"no hairpins or zig-zags: the sharpest bend turns {sharp:0} degrees in 32 m{(sharp > 110f ? $", at {sharpAt}" : "")}");
                }
                Check(worstOff < 0.6f, $"cut into the ground: the ground's at the road's height along it ({worstOff:0.00} m off at most{(worstOff >= 0.6f ? $", at {offAt}" : "")})");
                // no trees or rocks on them
                int onRoad = 0;
                var nature = GameObject.Find("Nature");
                if (nature != null) foreach (Transform t in nature.transform) if (t.gameObject.activeSelf && (t.name == "Pine" || t.name == "Tree" || t.name == "Boulder" || t.name == "Bush") && FPSBase.World.WorldGen.OnForestRoad(t.position.x, t.position.z, 0.5f)) onRoad++;
                Check(onRoad == 0, $"no trees or rocks stand on them ({onRoad})");
                MeshFilter dmf = null;
                foreach (var mf in FindObjectsByType<MeshFilter>(FindObjectsSortMode.None)) if (mf.name.StartsWith("Forest roads") && mf.sharedMesh != null && (dmf == null || mf.sharedMesh.vertexCount > dmf.sharedMesh.vertexCount)) dmf = mf;
                Check(dmf != null && dmf.sharedMesh != null && dmf.sharedMesh.vertexCount > 100, $"drawn as dirt tracks ({(dmf != null && dmf.sharedMesh != null ? dmf.sharedMesh.vertexCount : 0)} points)");
                // (Nov 29 2026, "remove the property from the compass at the top")
                int onCompass = 0;
                foreach (var m in FPSBase.Core.MapMarker.All) if (m.compass && m.GetComponentInParent<FPSBase.World.LotSign>() != null) onCompass++;
                Check(onCompass == 0, $"the lots aren't on the compass ({onCompass})");
                // (Nov 29 2026, "add preview of the lots along with key features and cons" / "a top down view of the lot with a blue property line")
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var pv = FPSBase.World.PropertyMarket.MakePreview(lot);
                double pvMs = sw.Elapsed.TotalMilliseconds;
                int blue = 0, roadPx = 0;
                if (pv.tex != null) foreach (var c in pv.tex.GetPixels32()) { if (c.b > 200 && c.r < 80) blue++; }
                var gl = mk.Lots.Find(l => l.gate.HasValue);
                var pv2 = gl != null ? FPSBase.World.PropertyMarket.MakePreview(gl) : null;
                if (pv2 != null && pv2.tex != null) foreach (var c in pv2.tex.GetPixels32()) { if (Mathf.Abs(c.r - 0.62f * 255 * 0.9f) < 60 && c.g > c.b + 15 && c.r > c.g + 10) roadPx++; }
                log.AppendLine($"INFO  the phone's picture of {lot.name}: made in {pvMs:0} ms, {blue} blue pixels of its edges; for it: {string.Join("; ", pv.good)}; against it: {string.Join("; ", pv.bad)}");
                Check(pv.tex != null && pv.tex.width == FPSBase.World.PropertyMarket.PreviewRes && blue > FPSBase.World.PropertyMarket.PreviewRes * 2, $"the phone shows the lot from above, its edges in blue ({blue} blue pixels)");
                Check(pv.good.Count > 0 && pv.bad.Count > 0, "with what it's got going for it and against it");
                Check(pvMs < 400, $"made quick enough not to hitch the phone ({pvMs:0} ms)");
                if (pv2 != null) { log.AppendLine($"INFO  {gl.name}: for it: {string.Join("; ", pv2.good)}; against it: {string.Join("; ", pv2.bad)}"); Check(pv2.good.Exists(s => s.Contains("forest road")), "a lot with a forest road to it says so"); }
                if (pv.tex != null) Destroy(pv.tex); if (pv2 != null && pv2.tex != null) Destroy(pv2.tex);
            }
            var sign = lot.sign != null ? lot.sign.GetComponent<FPSBase.World.LotSign>() : null;
            Material face = null;
            if (lot.sign != null) foreach (var mr in lot.sign.GetComponentsInChildren<MeshRenderer>()) if (mr.sharedMaterial != null && mr.sharedMaterial.GetTexture("_BaseColorMap") != null) face = mr.sharedMaterial;
            Check(sign != null && face != null && sign.Prompt.Contains("acres") && sign.Prompt.Contains("$"), $"its sign has the price and acres painted on it, and says so looked at (\"{(sign != null ? sign.Prompt : "")}\")");
            if (sign != null)
            {
                var eco = Economy.Instance;
                eco.Earn(lot.price + 1000f);
                var opts = new System.Collections.Generic.List<InteractOption>();
                sign.GetOptions(opts);
                Check(opts.Count == 1 && opts[0].enabled && opts[0].label.Contains("Buy"), $"looking at the sign you can buy it there ({(opts.Count > 0 ? opts[0].label : "nothing to do")})");
                if (opts.Count > 0) opts[0].run?.Invoke(null);
                Check(lot.owner == FPSBase.World.PropertyMarket.Me, $"bought from the sign: {lot.name} is yours");
                Vector3 sp = lot.sign.transform.position;
                yield return ShotAt(sp + lot.sign.transform.rotation * new Vector3(1.2f, 1.6f, -3.6f), sp + Vector3.up * 1.4f, "Screenshots/land_sign.png");
            }
            {
                var fs = mk.Lots.Find(l => l.owner == 0 && l != lot);
                if (fs != null && fs.sign != null) { Vector3 sp = fs.sign.transform.position; yield return ShotAt(sp + fs.sign.transform.rotation * new Vector3(-1f, 1.6f, -3.4f), sp + Vector3.up * 1.4f, "Screenshots/land_forsale.png"); }
            }
            // no digging on crown land
            if (mk.Crown.Count > 0)
            {
                var cr = mk.Crown[0];
                Vector3 p = Vector3.zero; bool ok = false;
                for (int t = 0; t < 40 && !ok; t++)
                {
                    p = new Vector3(Mathf.Lerp(cr.r.xMin + 20f, cr.r.xMax - 20f, Random.value), 0f, Mathf.Lerp(cr.r.yMin + 20f, cr.r.yMax - 20f, Random.value));
                    ok = FPSBase.World.WorldGen.WaterEdge(p.x, p.z) > 5f && FPSBase.World.WorldGen.Slope(p.x, p.z) < 0.4f;
                }
                var cs = FPSBase.World.CountryGround.Ensure(FPSBase.World.CountryGround.KeyAt(p.x, p.z));
                Check(cs != null, "crown land is ground like anywhere else");
                if (cs != null)
                {
                    float before = cs.SurfaceY(p);
                    cs.TestCut(p, 1f, 1f, (x, z) => before - 1f);
                    yield return null;
                    Check(Mathf.Abs(cs.SurfaceY(p) - before) < 0.02f, $"but it can't be dug ({before:0.00} before, {cs.SurfaceY(p):0.00} after a 1 m cut)");
                    var cSign = cr.sign != null ? cr.sign.GetComponentInChildren<FPSBase.World.LotSign>() : null;
                    var copts = new System.Collections.Generic.List<InteractOption>();
                    if (cSign != null) cSign.GetOptions(copts);
                    Check(cSign != null && copts.Count == 0 && cSign.Prompt.Contains("Crown"), $"its signs say so and it can't be bought (\"{(cSign != null ? cSign.Prompt : "")}\")");
                    if (cSign != null) { Vector3 sp = cSign.transform.position; yield return ShotAt(sp + cSign.transform.rotation * new Vector3(1f, 1.6f, -3.6f), sp + Vector3.up * 1.4f, "Screenshots/land_crown.png"); }
                }
                // a lot of the land off crown land still digs
                var free = mk.Lots.Find(l => l.owner == 0 && !l.frontage && l != lot);
                if (free != null)
                {
                    Vector3 q = new Vector3(free.r.center.x, 0f, free.r.center.y);
                    var fsite = FPSBase.World.CountryGround.Ensure(FPSBase.World.CountryGround.KeyAt(q.x, q.z));
                    if (fsite != null)
                    {
                        float b0 = fsite.SurfaceY(q);
                        fsite.TestCut(q, 1f, 1f, (x, z) => b0 - 1f);
                        yield return null;
                        Check(fsite.SurfaceY(q) < b0 - 0.5f, $"off crown land it digs as before ({b0:0.00} to {fsite.SurfaceY(q):0.00})");
                    }
                }
            }
            // an old save's land moves to the new lots
            {
                var msw = new System.IO.MemoryStream(); var w = new System.IO.BinaryWriter(msw);
                w.Write(1); w.Write(FPSBase.World.PropertyMarket.Me); w.Write(false); w.Write(0); w.Flush(); // (the old way: the count first; lot 1 bought)
                int mine0 = mk.Lots.FindAll(l => l.owner == FPSBase.World.PropertyMarket.Me).Count; float m0 = Economy.Instance.Money;
                msw.Position = 0; mk.Read(new System.IO.BinaryReader(msw));
                int mine1 = mk.Lots.FindAll(l => l.owner == FPSBase.World.PropertyMarket.Me).Count;
                Check(mine1 == mine0 + 1 || Economy.Instance.Money > m0 + 1f, $"a save from before: the land you'd bought is yours on the new lots (or paid back) ({mine0} to {mine1} lots)");
            }
        }

        /// <summary>(Nov 28 2026) "theres no particals or effects for when my player or or any vehciles digs pushes dirt or moves or
        /// tracks in the water. there should be ripples etc", "steeper faces being made of rocks or gravel ... when i get close it just
        /// turns to dirt with grass", "the grass goes down into the water"</summary>
        IEnumerator WaterFxTests()
        {
            var ms = FPSBase.World.MapSettings.Default; ms.seed = 12345; ms.hills = 0.21f; ms.cliffs = 1f; ms.mountains = 1f; ms.rivers = 4; ms.size = 2;
            FPSBase.World.WorldGen.Generate(ms);
            yield return null;
            var cam = Camera.main != null ? Camera.main : TuftRenderer.ActiveCamera();
            var player = cam != null ? cam.GetComponentInParent<FPSBase.Player.SourceMovement>() : null;
            if (player != null) { player.enabled = false; var pl = player.GetComponent<FPSBase.Player.PlayerLook>(); if (pl != null) pl.enabled = false; }
            var vcam = cam != null ? cam.GetComponent<VehicleCamera>() : null; if (vcam != null) vcam.enabled = false;
            var gb = FPSBase.World.WorldGen.Bounds;
            // a river out in the country
            Vector3 p = Vector3.zero, dir = Vector3.forward; float half = 4f; bool found = false;
            foreach (var rv in FPSBase.World.WorldGen.Rivers)
            {
                if (rv.creek || found) continue;
                for (int j = 20; j < rv.path.Count - 20 && !found; j += 5)
                {
                    var q = rv.path[j];
                    if (FPSBase.World.WorldGen.Protected(q.x, q.z) > 0.01f || Mathf.Abs(q.x - FPSBase.World.WorldGen.HighwayX(q.z)) < 90f) continue;
                    if (q.x < gb.xMin + 100f || q.x > gb.xMax - 100f || q.z < gb.yMin + 100f || q.z > gb.yMax - 100f) continue;
                    p = q; dir = rv.path[j + 2] - rv.path[j - 2]; dir.y = 0f; dir.Normalize(); half = rv.halfWidth; found = true;
                }
            }
            Check(found, "a river to splash in");
            if (!found) yield break;
            Vector3 side = new Vector3(dir.z, 0f, -dir.x);
            for (int i = 0; i < 60; i++) { if (cam != null) cam.transform.position = p + Vector3.up * 8f; FPSBase.World.CountryGround.Step(p); yield return null; }
            FPSBase.World.RiverWater.Place(p);
            FPSBase.World.RiverWater.Run(30f);
            FPSBase.World.RiverWater.DepthAt(p, out float d0, out float top);
            log.AppendLine($"INFO  river at {p}: {d0:0.00} m deep, top {top:0.00}");
            // a machine driven across it
            var dz = FindFirstObjectByType<Bulldozer>();
            Check(dz != null, "a machine to drive through it");
            if (dz == null) yield break;
            var drb = dz.GetComponent<Rigidbody>(); drb.isKinematic = true;
            int r0 = FPSBase.World.WaterSplash.RingsMade, k0 = FPSBase.World.WaterSplash.DropsMade;
            Vector3 from = p - side * (half + 6f), to = p + side * (half + 6f);
            Quaternion face = Quaternion.LookRotation(side);
            bool shot = false;
            for (int i = 0; i <= 240; i++)
            {
                Vector3 at = Vector3.Lerp(from, to, i / 240f);
                at.y = Mathf.Min(FPSBase.World.RiverWater.Ground(at.x, at.z), top - 0.4f);
                drb.MovePosition(at); drb.MoveRotation(face);
                drb.linearVelocity = side * ((half * 2f + 12f) / 4f); // (it's driven across in 4 s)
                if (cam != null) cam.transform.SetPositionAndRotation(p - dir * 14f + Vector3.up * 5f, Quaternion.LookRotation(p - (p - dir * 14f + Vector3.up * 5f)));
                yield return null;
                if (!shot && i == 120) { shot = true; yield return ShotAt(p - dir * 12f + side * 2f + Vector3.up * 4f, at + Vector3.up * 0.5f, "Screenshots/water_splash.png"); }
            }
            int rings = FPSBase.World.WaterSplash.RingsMade - r0, drops = FPSBase.World.WaterSplash.DropsMade - k0;
            Check(rings >= 6 && drops >= 10, $"a machine through the water makes rings that spread, and splashes ({rings} rings, {drops} drops)");
            // dropped in from above
            r0 = FPSBase.World.WaterSplash.RingsMade; k0 = FPSBase.World.WaterSplash.DropsMade;
            {
                Vector3 hi = p + Vector3.up * 6f; hi.y = top + 3f;
                for (int i = 0; i < 30; i++)
                {
                    float y = top + 3f - i * 0.2f;
                    drb.MovePosition(new Vector3(p.x, y, p.z)); drb.linearVelocity = Vector3.down * 6f;
                    yield return null;
                }
            }
            Check(FPSBase.World.WaterSplash.DropsMade - k0 >= 5, $"dropped in, it throws up a splash ({FPSBase.World.WaterSplash.DropsMade - k0} drops)");
            drb.linearVelocity = Vector3.zero; drb.MovePosition(p + Vector3.up * 30f);
            yield return null;
            // no grass under the water (once the water's had its second to clear what it's spread over)
            for (float t = 0f; t < 1.3f; t += Time.deltaTime) yield return null;
            FPSBase.World.RiverWater.Settle();
            {
                var site = DigSite.At(p);
                int under = 0, tufts = 0;
                if (site != null && site.countryTile)
                    foreach (var m in site.TuftPositions())
                    {
                        tufts++;
                        if (FPSBase.World.RiverWater.DepthAt(m, out float wd, out _) && wd > 0.05f) under++;
                    }
                Check(tufts > 0 && under == 0, $"no grass grows under the water ({under} of {tufts} tufts by the river)");
            }
            // a steep face up close: rock, no grass
            {
                Vector3 steep = Vector3.zero; bool ok = false;
                var rng = new System.Random(5);
                for (int t = 0; t < 4000 && !ok; t++)
                {
                    float x = gb.xMin + 100f + (float)rng.NextDouble() * (gb.width - 200f), z = gb.yMin + 100f + (float)rng.NextDouble() * (gb.height - 200f);
                    if (FPSBase.World.WorldGen.Protected(x, z) > 0.01f || FPSBase.World.WorldGen.Slope(x, z) < 1.1f || FPSBase.World.WorldGen.WaterEdge(x, z) < 10f || FPSBase.World.PropertyMarket.CrownAt(x, z)) continue;
                    steep = new Vector3(x, 0f, z); ok = true;
                }
                Check(ok, "a steep face to look at");
                if (ok)
                {
                    for (int i = 0; i < 40; i++) { if (cam != null) cam.transform.position = steep + Vector3.up * 30f; FPSBase.World.CountryGround.Step(steep); yield return null; }
                    var site = FPSBase.World.CountryGround.Ensure(FPSBase.World.CountryGround.KeyAt(steep.x, steep.z));
                    Check(site != null, "it's dig ground");
                    if (site != null)
                    {
                        int rock = 0, n = 0, grassOnRock = 0;
                        for (int i = -6; i <= 6; i++) for (int j = -6; j <= 6; j++) { var q = steep + new Vector3(i, 0f, j); if (!site.Contains(q)) continue; n++; if (site.IsRockFace(q)) rock++; }
                        foreach (var m in site.TuftPositions()) if (site.IsRockFace(m)) grassOnRock++;
                        Check(n > 0 && rock > n / 3, $"a steep face is rock up close too ({rock} of {n} spots round it)");
                        Check(grassOnRock == 0, $"and no grass grows on it ({grassOnRock} tufts on rock)");
                        steep.y = site.SurfaceY(steep);
                        float before = site.SurfaceY(steep);
                        site.TestCut(steep, 0.6f, 0.6f, (x, z) => before - 0.3f);
                        yield return null;
                        Check(site.GroundNameAt(steep + Vector3.down * 0.1f, out _).Contains("ravel") || site.GroundNameAt(steep + Vector3.down * 0.35f, out _).Contains("ravel"), $"dug into, it's broken rock and gravel ({site.GroundNameAt(steep + Vector3.down * 0.35f, out _)})");
                        Vector3 look = steep + Vector3.up * 1f;
                        Vector3 down = new Vector3(FPSBase.World.WorldGen.GroundY(steep.x + 2f, steep.z) - FPSBase.World.WorldGen.GroundY(steep.x - 2f, steep.z), 0f, FPSBase.World.WorldGen.GroundY(steep.x, steep.z + 2f) - FPSBase.World.WorldGen.GroundY(steep.x, steep.z - 2f));
                        Vector3 back = down.sqrMagnitude > 1e-4f ? -down.normalized : Vector3.back;
                        yield return ShotAt(steep + back * 9f + Vector3.up * 2f, look, "Screenshots/rock_face_close.png");
                    }
                }
            }
            drb.isKinematic = false;
        }

        /// <summary>(Nov 28 2026) "the dozens and front loader etc dont have exhausts etc make sure they have exhausts similer to the
        /// excavator that change when you rev and etc"</summary>
        /// <summary>(Nov 28 2026) "the clods are still kinda falling in slow mo when dumped and like jitter frame by frame when falling": a lump
        /// of grains let go 6 m up falls as fast as anything falls (the sim's own places against g), and is drawn falling smoothly frame to frame.</summary>
        /// <summary>(Nov 28 2026) "digging outside of the zone like by a river is still verry hard" / "even not by the river though just wheni m
        /// away from the zone its hard": the 20 t digs in the mine, out in a field, on a flat bank, on the stony edge of the water and on the
        /// slope down to it, with the grain dirt (as in the game) and the clods; each fills about as well as in the mine.</summary>
        /// <summary>(Nov 28 2026) "from when the clods are locked in the bucket to when im dumping they kinda of pop and start to fall when my
        /// bucket gets uncurled and it looks un natural": a full bucket lifted and opened slowly lets its load go gently: it starts sliding
        /// out from still, as drawn too, with no jump as the bucket lets go of it.</summary>
        static int dumpPopRuns;
        IEnumerator DumpPopTests()
        {
            var site = DigSite.Instance;
            FPSBase.Grains.GrainArgs.GrainDirt = true;
            var dealer = FindFirstObjectByType<VehicleDealer>();
            GameObject prefab = null;
            foreach (var l in dealer.listings) if (l.prefab != null && l.prefab.GetComponent<ExcavatorLinkage>() != null && l.name.Contains("20")) prefab = l.prefab;
            // (each run on fresh ground: the second one dug in the first one's hole and came up with half a bucket; and not at (30, -120),
            // where the menu digging test digs and measures its mound against the ground as it was made)
            Vector3 at = new Vector3(60f + 14f * dumpPopRuns++, 0f, -130f); at.y = site.SurfaceY(at);
            var e = Instantiate(prefab, at, Quaternion.LookRotation(Vector3.right)).GetComponent<MiniExcavator>();
            var rb = e.GetComponent<Rigidbody>(); rb.isKinematic = true;
            e.fuel = e.fuelCapacity;
            e.SetPose(10f, -70f, 0f, 0f);
            e.TestControl(new MiniExcavator.Inputs());
            for (int i = 0; i < 10; i++) yield return new WaitForFixedUpdate();
            var sim = FPSBase.Grains.GrainSim.I;
            if (sim == null || !e.GrainMode) { Check(false, "grain dirt and the bucket in it"); Destroy(e.gameObject); FPSBase.Grains.GrainArgs.GrainDirt = false; yield break; }
            for (float t = 0f; t < 6f && !site.IsUnderground(e.bucketTip.position + Vector3.down * 0.25f * e.sizeScale); t += Time.deltaTime) { e.TestControl(new MiniExcavator.Inputs { boom = -1f }); yield return null; }
            for (float t = 0f; t < 5f && e.GrainToolNow.Inside * FPSBase.Grains.GrainSim.Vg < e.bucketCapacity * 0.98f; t += Time.deltaTime) { e.TestControl(new MiniExcavator.Inputs { stick = -1f, bucket = -0.6f, boom = -0.15f }); yield return null; }
            for (float t = 0f; t < 2.5f; t += Time.deltaTime) { e.TestControl(new MiniExcavator.Inputs { bucket = -1f, boom = 1f }); yield return null; }
            e.TestControl(new MiniExcavator.Inputs());
            for (float t = 0f; t < 1f; t += Time.deltaTime) yield return null;
            var gt = e.GrainToolNow;
            sim.Snapshot(out var gp, out var gs);
            var inside = new System.Collections.Generic.List<int>();
            var q0 = Quaternion.Inverse(gt.rot);
            for (int i = 0; i < sim.HighWater; i++)
            {
                if ((gs[i] & 1u) == 0u) continue;
                Vector3 l = q0 * ((Vector3)gp[i] - gt.pos);
                if (l.x > gt.capMin.x && l.x < gt.capMax.x && l.z > gt.capMin.z && l.z < gt.capMax.z && l.y > gt.capMin.y - gt.heapAbove && l.y < gt.capMax.y) inside.Add(i);
            }
            log.AppendLine($"INFO  {inside.Count} grains in the lifted bucket ({inside.Count * FPSBase.Grains.GrainSim.Vg:0.00} m3), carried {gt.carry}, packed {gt.packed}");
            Check(inside.Count > 200, $"a full bucket lifted ({inside.Count} grains in it)");
            if (inside.Count < 20) { Destroy(e.gameObject); FPSBase.Grains.GrainArgs.GrainDirt = false; yield break; }
            // (the one tracked as drawn: one near the mouth, which goes first)
            int track = inside[0]; float bestY = -1e9f;
            foreach (int s in inside) { Vector3 l = q0 * ((Vector3)gp[s] - gt.pos); if (-l.y + l.z * 0.3f > bestY) { bestY = -l.y + l.z * 0.3f; track = s; } }
            sim.TrackSlot = track; sim.TrackTool = gt;
            var rels = new System.Collections.Generic.List<float>(); float topBefore = 0f, topEarly = 0f, t10 = -1f, t90 = -1f, a10 = 0f, a90 = 0f;
            float tRel = -1f, relEarly = 0f, relBefore = 0f, drawJump = 0f, drawBefore = 0f, prevT = Time.time; Vector3 lastDrawn = Vector3.zero; bool haveDrawn = false;
            int frame = 0;
            for (float t = 0f; t < 8f; t += Time.deltaTime)
            {
                e.TestControl(new MiniExcavator.Inputs { bucket = 0.35f });
                yield return null;
                frame++;
                float dt = Mathf.Max(1e-4f, Time.time - prevT); prevT = Time.time;
                if (tRel < 0f && !gt.carry) tRel = Time.time;
                sim.Snapshot(out gp, out gs); sim.SnapshotVel(out var gv);
                rels.Clear();
                foreach (int s in inside)
                {
                    if ((gs[s] & 1u) == 0u) continue;
                    rels.Add(((Vector3)gv[s] - gt.PointVel(gp[s], Time.fixedDeltaTime)).magnitude);
                }
                rels.Sort();
                float fast = rels.Count > 0 ? rels[(int)(rels.Count * 0.9f)] : 0f, top = rels.Count > 0 ? rels[rels.Count - 1] : 0f;
                if (tRel < 0f) topBefore = Mathf.Max(topBefore, top); else if (Time.time - tRel < 0.15f) topEarly = Mathf.Max(topEarly, top);
                // (the sim: how fast any of the load moves in the bucket's frame, just before and just after it lets go)
                if (tRel < 0f) relBefore = Mathf.Max(relBefore, fast);
                else if (Time.time - tRel < 0.15f) relEarly = Mathf.Max(relEarly, fast);
                // (as drawn: the tracked grain's step against the bucket, one frame to the next)
                if (sim.TrackedFrame >= Time.frameCount - 1)
                {
                    if (haveDrawn)
                    {
                        float step = (sim.TrackedLocal - lastDrawn).magnitude;
                        if (tRel < 0f) drawBefore = Mathf.Max(drawBefore, step);
                        else if (Time.time - tRel < 0.2f) drawJump = Mathf.Max(drawJump, step);
                    }
                    lastDrawn = sim.TrackedLocal; haveDrawn = true;
                }
                // (the pour: when the first tenth and nine tenths of the load have left the bucket)
                int left = 0;
                foreach (int s in inside)
                {
                    if ((gs[s] & 1u) == 0u) { left++; continue; }
                    Vector3 l = Quaternion.Inverse(gt.rot) * ((Vector3)gp[s] - gt.pos);
                    if (l.x < gt.capMin.x - 0.15f || l.x > gt.capMax.x + 0.15f || l.z < gt.capMin.z - 0.15f || l.z > gt.capMax.z + 0.15f || l.y < gt.capMin.y - gt.heapAbove - 0.15f || l.y > gt.capMax.y + 0.15f) left++;
                }
                if (t10 < 0f && left > inside.Count / 10) { t10 = Time.time; a10 = e.BucketAngle; }
                if (t90 < 0f && left > inside.Count * 9 / 10) { t90 = Time.time; a90 = e.BucketAngle; }
                if (t90 > 0f && tRel > 0f && Time.time - tRel > 0.3f) break;
            }
            e.TestControl(new MiniExcavator.Inputs());
            sim.TrackSlot = -1; sim.TrackTool = null;
            log.AppendLine($"INFO  {(MiniExcavator.GentleDump ? "now" : "before")}: poured out from bucket {a10:0} to {a90:0} degrees, {t90 - t10:0.00} s from a tenth gone to nine tenths");
            log.AppendLine($"INFO  let go at bucket {e.BucketAngle:0}: against the bucket nine in ten of the load moved under {relBefore:0.00} m/s before (fastest {topBefore:0.00}), {relEarly:0.00} m/s in the first 0.15 s after (fastest {topEarly:0.00}); drawn, a grain by the mouth stepped up to {drawBefore:0.000} m a frame before and {drawJump:0.000} m in the 0.2 s after");
            Check(tRel > 0f, "opened, the bucket lets go of its load");
            if (MiniExcavator.GentleDump) Check(t90 - t10 > 0.5f, $"the load pours out over a while as the bucket tips, not all at once ({t90 - t10:0.00} s, bucket {a10:0} to {a90:0} degrees)");
            Check(relEarly < 1.5f, $"the load starts sliding out from still, no pop as the bucket lets go ({relEarly:0.00} m/s in the first 0.15 s)");
            // (a step a frame grows as the frames slow: no more than half again what it stepped before it let go)
            // (judged for the dump as it is: the old way is run alongside only to compare)
            if (MiniExcavator.GentleDump) Check(drawJump < Mathf.Max(0.06f, drawBefore * 1.5f), $"as drawn, the load slides out smoothly, no jump as it's let go (up to {drawJump:0.000} m in a frame, {drawBefore:0.000} before)");
            Destroy(e.gameObject);
            for (int i = 0; i < 10; i++) yield return new WaitForFixedUpdate();
            sim.FlushAll();
            FPSBase.Grains.GrainArgs.GrainDirt = false;
        }

        /// <summary>The grains of a bucket's load, followed in the bucket's own frame one physics step to the next: how far each moves
        /// against the steel, how unevenly (the jitter), and how fast.</summary>
        class LoadProbe
        {
            public readonly int[] ids; public readonly bool[] top, held; public float heldMove; public int nHeld;
            readonly Vector3[] lastL, lastD; readonly bool[] have, haveD;
            public readonly float[] speeds; public int spN, inNow;
            public float move, jerk, topMove, topJerk; public int n, nJ, nTop, nTopJ, rev, revN;
            public LoadProbe(System.Collections.Generic.List<int> set, System.Func<int, bool> isTop, System.Func<int, bool> isHeld)
            {
                ids = set.ToArray(); top = new bool[ids.Length]; held = new bool[ids.Length];
                for (int k = 0; k < ids.Length; k++) { held[k] = isHeld(ids[k]); top[k] = held[k] && isTop(ids[k]); }
                lastL = new Vector3[ids.Length]; lastD = new Vector3[ids.Length]; have = new bool[ids.Length]; haveD = new bool[ids.Length]; speeds = new float[ids.Length];
            }
            public void Reset() { move = jerk = topMove = topJerk = heldMove = 0f; n = nJ = nTop = nTopJ = rev = revN = nHeld = 0; }
            public void Step(Vector4[] gp, uint[] gs, FPSBase.Grains.GrainTool gt, float fdt)
            {
                var inv = Quaternion.Inverse(gt.rot); inNow = 0; spN = 0;
                for (int k = 0; k < ids.Length; k++)
                {
                    int i = ids[k];
                    Vector3 l = inv * ((Vector3)gp[i] - gt.pos);
                    if ((gs[i] & 1u) == 0u || l.x < gt.capMin.x - 0.15f || l.x > gt.capMax.x + 0.15f || l.z < gt.capMin.z - 0.15f || l.z > gt.capMax.z + 0.15f || l.y < gt.capMin.y - gt.heapAbove - 0.15f || l.y > gt.capMax.y + 0.15f) { have[k] = haveD[k] = false; continue; }
                    inNow++;
                    if (have[k])
                    {
                        Vector3 d = l - lastL[k]; float m = d.magnitude;
                        speeds[spN++] = m / fdt; move += m; n++;
                        if (top[k]) { topMove += m; nTop++; }
                        if (held[k]) { heldMove += m; nHeld++; }
                        if (haveD[k])
                        {
                            float j = (d - lastD[k]).magnitude; jerk += j; nJ++;
                            if (top[k]) { topJerk += j; nTopJ++; }
                            // (shaking: moving over a millimetre a step against the steel, and back the next)
                            if (m > 0.001f && lastD[k].magnitude > 0.001f) { revN++; if (Vector3.Dot(d, lastD[k]) < 0f) rev++; }
                        }
                        lastD[k] = d; haveD[k] = true;
                    }
                    lastL[k] = l; have[k] = true;
                }
                System.Array.Sort(speeds, 0, spN);
            }
            public float Q(float q) => spN > 0 ? speeds[Mathf.Min(spN - 1, (int)(spN * q))] : 0f;
            public float Share(float over) { if (spN == 0) return 0f; int c = 0; for (int k = 0; k < spN; k++) if (speeds[k] > over) c++; return (float)c / spN; }
        }

        // (Nov 29 2026, "i want the bucket to not lock the clods just hold them in there with a resistance. so they dont like pop when i
        // reach that point when they are unlocked. the clods that dont get locked kinda of jitter when swinging or curling") a full bucket
        // swung round and stopped dead and swung back, curled out a little and in again, then opened slowly: the load rides still, the
        // heap on top of it too, and it starts to pour a few clods at a time, from still. `softhold@lock1` runs it locked (the old way)
        IEnumerator SoftHoldTests()
        {
            var site = DigSite.Instance;
            FPSBase.Grains.GrainArgs.GrainDirt = true;
            var dealer = FindFirstObjectByType<VehicleDealer>();
            GameObject prefab = null;
            foreach (var l in dealer.listings) if (l.prefab != null && l.prefab.GetComponent<ExcavatorLinkage>() != null && l.name.Contains("20")) prefab = l.prefab;
            // (fresh ground each run, in the row the dump test uses)
            Vector3 at = new Vector3(60f + 14f * dumpPopRuns++, 0f, -130f); at.y = site.SurfaceY(at);
            var e = Instantiate(prefab, at, Quaternion.LookRotation(Vector3.right)).GetComponent<MiniExcavator>();
            var rb = e.GetComponent<Rigidbody>(); rb.isKinematic = true;
            e.fuel = e.fuelCapacity;
            e.SetPose(10f, -70f, 0f, 0f);
            e.TestControl(new MiniExcavator.Inputs());
            for (int i = 0; i < 10; i++) yield return new WaitForFixedUpdate();
            var sim = FPSBase.Grains.GrainSim.I;
            bool soft = MiniExcavator.ResistHold; string how = (soft ? "held by a force" : "locked, the old way") + (MiniExcavator.ArmSmooth ? "" : ", the arm unsmoothed");
            // (33 frames a second against the clods' 50 steps: one drawn frame has one step, the next has two, as a slow frame rate does)
            int vs0 = QualitySettings.vSyncCount, fl0 = Application.targetFrameRate;
            QualitySettings.vSyncCount = 0; Application.targetFrameRate = 33;
            if (sim == null || !e.GrainMode) { Check(false, "grain dirt and the bucket in it"); Destroy(e.gameObject); FPSBase.Grains.GrainArgs.GrainDirt = false; yield break; }
            for (float t = 0f; t < 6f && !site.IsUnderground(e.bucketTip.position + Vector3.down * 0.25f * e.sizeScale); t += Time.deltaTime) { e.TestControl(new MiniExcavator.Inputs { boom = -1f }); yield return null; }
            for (float t = 0f; t < 5f && e.GrainToolNow.Inside * FPSBase.Grains.GrainSim.Vg < e.bucketCapacity * 0.98f; t += Time.deltaTime) { e.TestControl(new MiniExcavator.Inputs { stick = -1f, bucket = -0.6f, boom = -0.15f }); yield return null; }
            for (float t = 0f; t < 2.5f; t += Time.deltaTime) { e.TestControl(new MiniExcavator.Inputs { bucket = -1f, boom = 1f }); yield return null; }
            e.TestControl(new MiniExcavator.Inputs());
            for (float t = 0f; t < 1.5f; t += Time.deltaTime) yield return null;
            var gt = e.GrainToolNow;
            var pe = e.ArmPoseError();
            Check(pe.x < 0.005f && pe.y < 0.2f, $"the bucket's place worked out from the arm's angles is where the bucket is (off by {pe.x * 1000f:0.0} mm, {pe.y:0.00} degrees)");
            sim.Snapshot(out var gp, out var gs);
            var inside = new System.Collections.Generic.List<int>(); var depth = new System.Collections.Generic.List<float>();
            var q0 = Quaternion.Inverse(gt.rot);
            for (int i = 0; i < sim.HighWater; i++)
            {
                if ((gs[i] & 1u) == 0u) continue;
                Vector3 l = q0 * ((Vector3)gp[i] - gt.pos);
                if (l.x > gt.capMin.x && l.x < gt.capMax.x && l.z > gt.capMin.z && l.z < gt.capMax.z && l.y > gt.capMin.y - gt.heapAbove && l.y < gt.capMax.y) { inside.Add(i); depth.Add(l.y); }
            }
            int asleep0 = 0; foreach (int s in inside) if ((gs[s] & 2u) != 0u) asleep0++;
            log.AppendLine($"INFO  {how}: {inside.Count} grains in the lifted bucket ({inside.Count * FPSBase.Grains.GrainSim.Vg:0.00} m3 of {e.bucketCapacity:0.00}), {asleep0} of them asleep (riding rigid); hold {e.HoldG:0.00} clod weights, carry {gt.carry}, packed {gt.packed}, bucket {e.BucketAngle:0}, mouth up {e.MouthUp:0.00}, teeth up {e.TeethUp:0.00}");
            Check(inside.Count > 200, $"{how}: a full bucket lifted ({inside.Count} grains in it)");
            if (inside.Count < 20) { Destroy(e.gameObject); FPSBase.Grains.GrainArgs.GrainDirt = false; yield break; }
            if (soft) Check(asleep0 < inside.Count / 10, $"{how}: the load isn't locked to the bucket ({asleep0} of {inside.Count} asleep in it)");
            // (the heap: the quarter of the load nearest the mouth, the -y side)
            var sorted = new System.Collections.Generic.List<float>(depth); sorted.Sort();
            float topY = sorted[sorted.Count / 4];
            var gp0 = gp; var gtq = q0; var gtp = gt.pos;
            // (held: in the region the bucket holds, under the mound; the rest of what's counted in it is overflow lying on the load)
            var gt0 = gt;
            var probe = new LoadProbe(inside, i => (gtq * ((Vector3)gp0[i] - gtp)).y <= topY, i => gt0.UnderMound(gtq * ((Vector3)gp0[i] - gtp)));
            int heldN = 0; foreach (bool h in probe.held) if (h) heldN++;
            log.AppendLine($"INFO    {how}: {heldN} of them in the part of the bucket that holds its load, {inside.Count - heldN} lying on top past the mound");
            float fdt = Time.fixedDeltaTime;
            float worstTopJerk = 0f, worstTopMove = 0f, worstRev = 0f;

            // ---- round a swing, stopped dead, back again, stopped dead; then curled out a little and back in, twice
            var moves = new (string tag, MiniExcavator.Inputs inp, float secs)[]
            {
                ("swinging out", new MiniExcavator.Inputs { swing = 1f }, 2f),
                ("stopped dead", new MiniExcavator.Inputs(), 1f),
                ("swinging back", new MiniExcavator.Inputs { swing = -1f }, 2f),
                ("stopped dead again", new MiniExcavator.Inputs(), 1f),
                ("curling out a little", new MiniExcavator.Inputs { bucket = 0.5f }, 0.45f),
                ("curling back in", new MiniExcavator.Inputs { bucket = -0.5f }, 0.45f),
                ("curling out again", new MiniExcavator.Inputs { bucket = 0.5f }, 0.45f),
                ("and back in", new MiniExcavator.Inputs { bucket = -0.5f }, 0.45f),
                ("at rest", new MiniExcavator.Inputs(), 1f),
            };
            foreach (var (tag, inp, secs) in moves)
            {
                probe.Reset(); float fastest = 0f; var first = new System.Text.StringBuilder(); int sn = 0; Vector3 lastTool = gt.pos;
                for (float t = 0f; t < secs; t += fdt)
                {
                    e.TestControl(inp); yield return new WaitForFixedUpdate();
                    gt = e.GrainToolNow; if (gt == null) break;
                    sim.Snapshot(out gp, out gs);
                    float m0 = probe.heldMove; int n0 = probe.nHeld;
                    probe.Step(gp, gs, gt, fdt);
                    // (the first steps of the move: how far the bucket went, and how far the load it holds slipped in it, each step)
                    if (sn++ < 10) first.Append($" {(gt.pos - lastTool).magnitude * 1000f:0}/{(probe.nHeld > n0 ? (probe.heldMove - m0) / (probe.nHeld - n0) * 1000f : 0f):0.0}");
                    lastTool = gt.pos;
                    fastest = Mathf.Max(fastest, probe.Q(0.99f));
                }
                log.AppendLine($"INFO      {tag}, first steps (bucket moved mm / load slipped in it mm):{first}");
                float tm = probe.nTop > 0 ? probe.topMove / probe.nTop * 1000f : 0f, tj = probe.nTopJ > 0 ? probe.topJerk / probe.nTopJ * 1000f : 0f;
                float am = probe.n > 0 ? probe.move / probe.n * 1000f : 0f, rv = probe.revN > 20 ? (float)probe.rev / probe.revN : 0f;
                // (how much of the heap is on the move at all: a few grains rolling off the top are not a heap that shakes)
                float movingShare = probe.nTopJ > 0 ? (float)probe.revN / Mathf.Max(1, probe.nJ) : 0f;
                log.AppendLine($"INFO    {how}, {tag}: {probe.inNow} of {inside.Count} still in; against the bucket the heap's grains move {tm:0.00} mm a step, unevenly by {tj:0.00} mm (the whole load {am:0.00} mm, the part it holds {(probe.nHeld > 0 ? probe.heldMove / probe.nHeld * 1000f : 0f):0.00}); {probe.revN} grain-steps over 1 mm ({movingShare * 100f:0.0}% of all), {rv * 100f:0}% of them turning back; fastest {fastest:0.00} m/s; hold {e.HoldG:0.00}, bucket {e.BucketAngle:0}");
                worstTopJerk = Mathf.Max(worstTopJerk, tj); worstTopMove = Mathf.Max(worstTopMove, tm); worstRev = Mathf.Max(worstRev, movingShare * rv);
            }
            int kept = probe.inNow;
            Check(kept > inside.Count * 0.9f, $"{how}: a full bucket comes round a swing and back, and a curl out and in, with its load ({kept} of {inside.Count} grains still in it)");
            if (soft)
            {
                Check(worstTopMove < 0.6f && worstTopJerk < 0.6f, $"{how}: the heap on top rides with the load through the swing and the curl, no jitter (its grains move up to {worstTopMove:0.00} mm a step against the bucket, unevenly by up to {worstTopJerk:0.00} mm)");
                Check(worstRev < 0.02f, $"{how}: no grains shaking back and forth in the bucket ({worstRev * 100f:0.0}% of the load's steps at worst)");
            }

            // ---- opened slowly: how the pour starts
            probe.Reset();
            float tOn = -1f, shareOn = 0f, fastOn = 0f, shareJump = 0f, speedJump = 0f, lastShare = 0f, lastQ = 0f, t10 = -1f, t90 = -1f, a10 = 0f, a90 = 0f, aOn = 0f, holdOn = 0f;
            int inStart = probe.inNow; float clock = 0f; var trace = new System.Text.StringBuilder(); int stepNo = 0;
            for (float t = 0f; t < 10f; t += fdt)
            {
                e.TestControl(new MiniExcavator.Inputs { bucket = 0.35f }); yield return new WaitForFixedUpdate(); clock += fdt;
                gt = e.GrainToolNow; if (gt == null) break;
                sim.Snapshot(out gp, out gs);
                probe.Step(gp, gs, gt, fdt);
                float share = probe.Share(0.1f), q99 = probe.Q(0.99f);
                if (stepNo++ % 5 == 0) trace.Append($" [{e.BucketAngle:0} up {e.MouthUp:0.00}/{e.TeethUp:0.00} hold {e.HoldG:0.00}: in {probe.inNow}, moving {share * 100f:0}%, {probe.Q(0.5f):0.00} {probe.Q(0.9f):0.00} {q99:0.00}]");
                // (the pop: much of the load starting to move in one step, or its fastest grains gaining a lot of speed in one)
                if (probe.inNow > inStart / 2) { shareJump = Mathf.Max(shareJump, share - lastShare); speedJump = Mathf.Max(speedJump, q99 - lastQ); }
                lastShare = share; lastQ = q99;
                if (tOn < 0f && share > 0.1f) { tOn = clock; aOn = e.BucketAngle; holdOn = e.HoldG; }
                if (tOn >= 0f && clock - tOn <= 0.15f) { shareOn = Mathf.Max(shareOn, share); fastOn = Mathf.Max(fastOn, probe.Q(0.9f)); }
                int left = inStart - probe.inNow;
                if (t10 < 0f && left > inStart / 10) { t10 = clock; a10 = e.BucketAngle; }
                if (t90 < 0f && left > inStart * 9 / 10) { t90 = clock; a90 = e.BucketAngle; }
                if (t90 > 0f && clock - t90 > 0.3f) break;
            }
            e.TestControl(new MiniExcavator.Inputs());
            QualitySettings.vSyncCount = vs0; Application.targetFrameRate = fl0;
            log.AppendLine($"INFO    {how}, opening (bucket angle, mouth up / teeth up, hold: grains in, share moving over 0.1 m/s, half / nine in ten / fastest m/s):{trace}");
            log.AppendLine($"INFO  {how}, opened slowly: a tenth of the load was sliding by bucket {aOn:0} (hold {holdOn:0.00}); 0.15 s on, {shareOn * 100f:0}% of it was moving, nine in ten of the grains under {fastOn:0.00} m/s; the most that started moving in one step {shareJump * 100f:0}% of the load, the fastest grains gained at most {speedJump:0.00} m/s in a step; a tenth out by bucket {a10:0}, nine tenths by {a90:0} ({t90 - t10:0.00} s)");
            Check(t90 > 0f, $"{how}: opened, the bucket pours its load out (nine tenths gone by bucket {a90:0})");
            if (soft)
            {
                // (let go all at once, the locked load was moving at 0.5 m/s there, and its fastest grains gained 0.75 to 2 m/s in a step)
                Check(fastOn < 0.35f, $"{how}: the load starts to slide from still, not let go all at once (0.15 s after a tenth of it was sliding, nine in ten of the grains were under {fastOn:0.00} m/s against the bucket)");
                Check(speedJump < 0.5f, $"{how}: no pop as it starts to pour (its fastest grains gained at most {speedJump:0.00} m/s against the bucket in a step)");
                Check(t90 - t10 > 0.5f, $"{how}: it pours out over a while as the bucket opens ({t90 - t10:0.00} s from a tenth gone to nine tenths, bucket {a10:0} to {a90:0})");
            }
            Destroy(e.gameObject);
            for (int i = 0; i < 10; i++) yield return new WaitForFixedUpdate();
            sim.FlushAll();
            FPSBase.Grains.GrainArgs.GrainDirt = false;
        }

        IEnumerator RiverDigTests()
        {
            var ms = FPSBase.World.MapSettings.Default; ms.seed = 12345; ms.hills = 0.21f; ms.cliffs = 1f; ms.mountains = 1f; ms.rivers = 4; ms.size = 2;
            FPSBase.World.WorldGen.Generate(ms);
            yield return null;
            var dealer = FindFirstObjectByType<VehicleDealer>();
            GameObject prefab = null;
            foreach (var l in dealer.listings) if (l.prefab != null && l.prefab.GetComponent<ExcavatorLinkage>() != null && l.name.Contains("20")) prefab = l.prefab;
            var cam = Camera.main != null ? Camera.main : TuftRenderer.ActiveCamera();
            var player = cam != null ? cam.GetComponentInParent<FPSBase.Player.SourceMovement>() : null;
            if (player != null) { player.enabled = false; var pl = player.GetComponent<FPSBase.Player.PlayerLook>(); if (pl != null) pl.enabled = false; }
            var vcam = cam != null ? cam.GetComponent<VehicleCamera>() : null; if (vcam != null) vcam.enabled = false;
            Vector3 q0 = Vector3.zero, side = Vector3.zero; float half = 0f; bool found = false;
            var gb = FPSBase.World.WorldGen.Bounds;
            foreach (var rv in FPSBase.World.WorldGen.Rivers)
            {
                if (rv.creek || found) continue;
                for (int j = 20; j < rv.path.Count - 20 && !found; j += 5)
                {
                    var q = rv.path[j];
                    if (FPSBase.World.WorldGen.Protected(q.x, q.z) > 0.01f || Mathf.Abs(q.x - FPSBase.World.WorldGen.HighwayX(q.z)) < 90f) continue;
                    if (q.x < gb.xMin + 100f || q.x > gb.xMax - 100f || q.z < gb.yMin + 100f || q.z > gb.yMax - 100f) continue;
                    Vector3 d = rv.path[j + 2] - rv.path[j - 2]; d.y = 0f; d.Normalize();
                    Vector3 s = new Vector3(d.z, 0f, -d.x);
                    Vector3 far = q + s * (rv.halfWidth + 16f);
                    if (FPSBase.World.WorldGen.Slope(far.x, far.z) > 0.2f) continue;
                    q0 = q; side = s; half = rv.halfWidth; found = true;
                }
            }
            Check(found, "a river out in the country");
            if (!found) yield break;
            float edgeO = half;
            for (float o = 0f; o < half + 20f; o += 0.25f) { Vector3 c = q0 + side * o; if (FPSBase.World.WorldGen.WaterEdge(c.x, c.z) > 0f) { edgeO = o; break; } }
            for (int mode = 1; mode >= 0; mode--)
            {
                bool grains = mode == 1;
                FPSBase.Grains.GrainArgs.GrainDirt = grains;
                var e = Instantiate(prefab, new Vector3(0f, -50f, 0f), Quaternion.identity).GetComponent<MiniExcavator>();
                var rb = e.GetComponent<Rigidbody>(); rb.isKinematic = true;
                e.fuel = e.fuelCapacity;
                e.SetPose(10f, -70f, 0f, 0f);
                for (int i = 0; i < 5; i++) yield return new WaitForFixedUpdate();
                float reach = Vector3.Dot(e.bucketTip.position - e.transform.position, e.transform.forward);
                // (flat spots: the machine and where its bucket comes down level with each other, so each bite is the same as the mine's)
                (Vector3 c, Vector3 f) FlatSpot(float minEdge, float maxEdge, float maxSlope)
                {
                    var faces = new[] { Vector3.right, Vector3.forward, Vector3.left, Vector3.back };
                    foreach (var rv in FPSBase.World.WorldGen.Rivers)
                    {
                        if (rv.creek) continue;
                        for (int j = 20; j < rv.path.Count - 20; j += 3)
                            for (float o = -60f; o <= 60f; o += 2f)
                                foreach (var f in faces)
                                {
                                    Vector3 c = rv.path[j] + new Vector3(o, 0f, o * 0.37f), t = c + f * reach;
                                    if (c.x < gb.xMin + 100f || c.x > gb.xMax - 100f || c.z < gb.yMin + 100f || c.z > gb.yMax - 100f) continue;
                                    if (FPSBase.World.WorldGen.Protected(c.x, c.z) > 0.01f || Mathf.Abs(c.x - FPSBase.World.WorldGen.HighwayX(c.z)) < 60f) continue;
                                    float we = FPSBase.World.WorldGen.WaterEdge(t.x, t.z), wc = FPSBase.World.WorldGen.WaterEdge(c.x, c.z);
                                    if (we < minEdge || we > maxEdge || wc < 2f) continue;
                                    if (FPSBase.World.WorldGen.Slope(c.x, c.z) > 0.08f || FPSBase.World.WorldGen.Slope(t.x, t.z) > maxSlope) continue;
                                    if (Mathf.Abs(FPSBase.World.WorldGen.GroundY(c.x, c.z) - FPSBase.World.WorldGen.GroundY(t.x, t.z)) > 0.5f) continue;
                                    return (c, f);
                                }
                    }
                    return (Vector3.zero, Vector3.zero);
                }
                var spots = new System.Collections.Generic.List<(string name, Vector3 at, Vector3 face)> { ("in the mine", new Vector3(30f, 0f, -120f), Vector3.right) };
                foreach (var (nm, lo, hi, sl) in new[] { ("out in a flat field", 30f, 1e5f, 0.08f), ("on a flat river bank", 2.5f, 8f, 0.12f), ("at the water's stony edge", -0.5f, 1.2f, 0.3f) })
                {
                    var (c, f) = FlatSpot(lo, hi, sl);
                    if (f == Vector3.zero) { log.AppendLine($"INFO  (no spot {nm})"); continue; }
                    spots.Add((nm, c, f));
                }
                spots.Add(("on the bank's slope", q0 + side * (edgeO + reach + 3f), -side));
                float mineFill = 0f;
                foreach (var (name, at0, face) in spots)
                {
                    Vector3 at = at0;
                    bool country = name != "in the mine";
                    if (country) for (int i = 0; i < 40; i++) { if (cam != null) cam.transform.position = at + Vector3.up * 8f; FPSBase.World.CountryGround.Step(at); yield return null; }
                    var site = DigSite.At(at);
                    if (site == null) { Check(false, $"{name}: dig ground there"); continue; }
                    at.y = site.SurfaceY(at);
                    if (grains && FPSBase.Grains.GrainSim.I != null) FPSBase.Grains.GrainSim.I.Center(at);
                    e.transform.SetPositionAndRotation(at + Vector3.up * 0.3f, Quaternion.LookRotation(face));
                    e.SetPose(10f, -70f, 0f, 0f);
                    e.bucketLoad = default;
                    Physics.SyncTransforms();
                    // (on its tracks, as when driven there: the ground holds it up and pushes back)
                    rb.isKinematic = false; rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero;
                    for (int i = 0; i < 60; i++) yield return new WaitForFixedUpdate();
                    float sitY = e.transform.position.y, liftMax = 0f;
                    var tip = e.bucketTip.position;
                    {
                        var all = Physics.RaycastAll(tip + Vector3.up * 3f, Vector3.down, 30f, ~0, QueryTriggerInteraction.Ignore);
                        var sbc = new System.Text.StringBuilder();
                        foreach (var hh in all) if (!hh.collider.transform.IsChildOf(e.transform)) sbc.Append($"{hh.collider.name} [{LayerMask.LayerToName(hh.collider.gameObject.layer)}] {hh.point.y - site.SurfaceY(tip):+0.00;-0.00}; ");
                        log.AppendLine($"INFO    under the bucket: {sbc}; sits {sitY - at.y:+0.00;-0.00} m from the ground");
                    }
                    var ts = DigSite.At(tip);
                    float ease = 0f;
                    string gname = ts != null ? ts.GroundNameAt(new Vector3(tip.x, ts.SurfaceY(tip) - 0.2f, tip.z), out ease) : "none";
                    string under = "nothing";
                    {
                        float bestD = 99f;
                        foreach (var hh in Physics.RaycastAll(tip + Vector3.up * 3f, Vector3.down, 30f, ~0, QueryTriggerInteraction.Ignore))
                            if (!hh.collider.transform.IsChildOf(e.transform) && hh.distance < bestD) { bestD = hh.distance; under = $"{hh.collider.name} ({hh.collider.GetType().Name}) at {hh.point.y - (ts != null ? ts.SurfaceY(tip) : 0f):+0.00;-0.00} m"; }
                    }
                    int hardN = 0, allN = 0;
                    if (ts != null) for (float dx = -1.5f; dx <= 1.5f; dx += 0.25f) for (float dz = -1.5f; dz <= 1.5f; dz += 0.25f) { var hp = tip + new Vector3(dx, 0f, dz); if (!ts.Contains(hp)) continue; allN++; if (ts.IsHardAt(hp)) hardN++; }
                    under += $"; {hardN} of {allN} points round it can't be dug, tip {tip.y - (ts != null ? ts.SurfaceY(tip) : 0f):0.00} m over the ground";
                    float wd = FPSBase.World.RiverWater.DepthAt(tip, out float dd, out _) ? dd : 0f;
                    float tDown = 0f, over = 0f, pen = 0f; int st0 = e.Stalls;
                    for (float t = 0f; t < 6f && !(ts != null && ts.IsUnderground(e.bucketTip.position + Vector3.down * 0.25f * e.sizeScale)); t += Time.deltaTime)
                    {
                        e.TestControl(new MiniExcavator.Inputs { boom = -1f }); tDown = t + Time.deltaTime;
                        over = Mathf.Max(over, e.Overload); pen = Mathf.Max(pen, e.LastPenetration);
                        yield return null;
                    }
                    float fill = 0f;
                    float Fill() => grains && e.GrainToolNow != null ? e.GrainToolNow.Inside * FPSBase.Grains.GrainSim.Vg : e.bucketLoad.volume;
                    for (float t = 0f; t < 5f && Fill() < e.bucketCapacity * 0.98f; t += Time.deltaTime)
                    {
                        e.TestControl(new MiniExcavator.Inputs { stick = -1f, bucket = -0.6f, boom = -0.15f });
                        fill = Mathf.Max(fill, Fill()); over = Mathf.Max(over, e.Overload); pen = Mathf.Max(pen, e.LastPenetration); liftMax = Mathf.Max(liftMax, e.transform.position.y - sitY);
                        yield return null;
                    }
                    for (float t = 0f; t < 2f; t += Time.deltaTime) { e.TestControl(new MiniExcavator.Inputs { bucket = -1f, boom = 0.6f }); fill = Mathf.Max(fill, Fill()); yield return null; }
                    e.TestControl(new MiniExcavator.Inputs());
                    log.AppendLine($"INFO  {(grains ? "grains" : "clods")}, {name}: tip over {(ts == null ? "nothing" : ts.countryTile ? "country" : "the mine")} in {gname} (ease {ease:0.00}), water {wd:0.00} m, first thing under it: {under}; teeth in after {tDown:0.0} s, filled {fill:0.00} of {e.bucketCapacity:0.00} m3, {e.Stalls - st0} stalls, pushed back up to {over:0.00} of its weight, {pen:0.000} m past firm ground, lifted {liftMax:0.00} m");
                    rb.isKinematic = true;
                    // (the bucket's steel goes into the ground out here as in the mine: the ground made after the machine started doesn't shove it up)
                    if (name != "on the bank's slope") Check(liftMax < 0.08f, $"{(grains ? "grain dirt" : "clods")}, {name}: digging doesn't lift the machine off its tracks ({liftMax:0.00} m)");
                    if (!country) mineFill = fill;
                    // (the slope's bite is 3 m down at full reach, not the mine's level one: how it does is logged, not held to the mine's)
                    else if (name != "on the bank's slope") Check(fill > mineFill * 0.7f && tDown < 5.5f, $"{(grains ? "grain dirt" : "clods")}, {name}: the 20 t digs as well as in the mine ({fill:0.00} m3 to the mine's {mineFill:0.00})");
                    for (float t = 0f; t < 1.5f; t += Time.deltaTime) { e.TestControl(new MiniExcavator.Inputs { boom = 1f }); yield return null; }
                    e.TestControl(new MiniExcavator.Inputs());
                    if (grains && FPSBase.Grains.GrainSim.I != null) FPSBase.Grains.GrainSim.I.FlushAll();
                }
                Destroy(e.gameObject);
                yield return null;
            }
            FPSBase.Grains.GrainArgs.GrainDirt = false;
        }

        IEnumerator GrainFallTests()
        {
            var site = DigSite.Instance;
            FPSBase.Grains.GrainArgs.GrainDirt = true;
            FPSBase.Grains.GrainGround.Site = site;
            var sim = FPSBase.Grains.GrainSim.Ensure();
            if (sim == null) { Check(false, "grain dirt starts"); yield break; }
            for (int run = 0; run < 2; run++)
            {
                FPSBase.Grains.GrainSim.SmoothFall = run == 1;
                Vector3 st = new Vector3(10f + run * 8f, 0f, -150f); st.y = site.SurfaceY(st);
                sim.Center(st);
                for (int i = 0; i < 10; i++) yield return new WaitForFixedUpdate();
                var slots = new System.Collections.Generic.List<int>();
                for (int y = 0; y < 3; y++) for (int z = 0; z < 5; z++) for (int x = 0; x < 5; x++)
                {
                    int s = sim.SpawnRaw(st + new Vector3((x - 2) * 0.2f, 6f + y * 0.2f, (z - 2) * 0.2f), Vector3.zero, FPSBase.Grains.GrainSoil.Topsoil);
                    if (s >= 0) slots.Add(s);
                }
                sim.TrackSlot = slots.Count > 37 ? slots[37] : -1;
                var ts = new System.Collections.Generic.List<float>(); var ys = new System.Collections.Generic.List<float>(); var dy = new System.Collections.Generic.List<float>(); var dt = new System.Collections.Generic.List<float>();
                float lastY = float.NaN, lastT = 0f, top = float.NaN;
                int frames = 0;
                for (float t = 0f; t < 1.6f; t += Time.deltaTime)
                {
                    yield return null;
                    frames++;
                    sim.Snapshot(out var gp, out var gs);
                    float my = 0f; int n = 0;
                    foreach (int s in slots) if (s < gp.Length && (gs[s] & 1u) != 0u) { my += gp[s].y; n++; }
                    if (n == 0) continue;
                    my /= n;
                    if (float.IsNaN(top)) top = my;
                    ts.Add(Time.time); ys.Add(top - my);
                    // the drawn place of one of them, frame to frame, while it's well in the air
                    if (sim.TrackedFrame >= Time.frameCount - 1 && sim.TrackedTime > lastT)
                    {
                        float yd = sim.TrackedDrawn.y;
                        if (!float.IsNaN(lastY) && yd > st.y + 1.5f && yd < st.y + 5.6f) { dy.Add(lastY - yd); dt.Add(sim.TrackedTime - lastT); }
                        lastY = yd; lastT = sim.TrackedTime;
                    }
                }
                sim.TrackSlot = -1;
                // the time from 0.1 m down to 2.5 m down, against g's (0.571 s)
                float t1 = -1f, t2 = -1f;
                for (int i = 0; i < ys.Count; i++) { if (t1 < 0f && ys[i] >= 0.1f) t1 = ts[i]; if (t2 < 0f && ys[i] >= 2.5f) t2 = ts[i]; }
                float took = t1 >= 0f && t2 >= 0f ? t2 - t1 : 99f;
                float want = Mathf.Sqrt(2f * 2.5f / 9.81f) - Mathf.Sqrt(2f * 0.1f / 9.81f);
                // jitter: how unevenly the drawn clod moves from one frame to the next, against how far it moves (its speed per frame)
                float rough = 0f, mean = 0f; int stalls = 0;
                for (int i = 1; i < dy.Count; i++) { float a = dy[i] / Mathf.Max(1e-4f, dt[i]), b = dy[i - 1] / Mathf.Max(1e-4f, dt[i - 1]); rough += Mathf.Abs(a - b); mean += Mathf.Abs(a); if (dy[i] < 1e-4f) stalls++; }
                float jit = dy.Count > 2 ? rough / Mathf.Max(1e-3f, mean) : 99f;
                log.AppendLine($"INFO  {(run == 1 ? "smoothed" : "as copied")}: {slots.Count} grains fell 0.1 -> 2.5 m in {took:0.000} s (free fall {want:0.000} s); drawn: {dy.Count} frames in the air at {frames / 1.6f:0} fps, jitter {jit:0.00}, {stalls} frames it hung");
                if (run == 0) Check(took < want * 1.12f, $"a lump of grains let go falls as fast as anything falls ({took:0.000} s for 2.4 m, free fall {want:0.000} s)");
                else Check(dy.Count >= 5 && jit < 0.35f && stalls == 0, $"a falling clod's drawn smoothly, frame to frame (jitter {jit:0.00}, {stalls} frames it hung, {dy.Count} frames seen)");
                for (int i = 0; i < 20; i++) yield return new WaitForFixedUpdate();
                sim.FlushAll();
            }
            FPSBase.Grains.GrainSim.SmoothFall = true;
            FPSBase.Grains.GrainArgs.GrainDirt = false;
        }

        IEnumerator ExhaustTests()
        {
            var site = DigSite.Instance;
            var dealer = FindFirstObjectByType<VehicleDealer>();
            EngineAudio.TestRunning = true;
            // every machine with an engine smokes, out of a stack on it (a pickup out of its tailpipe)
            int with = 0, all = 0; string missing = "", odd = "";
            int slot = 0;
            foreach (var l in dealer.listings)
            {
                if (l.prefab == null || l.prefab.GetComponent<VehicleBase>() == null || l.prefab.GetComponent<MiniExcavator>() != null) continue;
                var vb0 = l.prefab.GetComponent<VehicleBase>();
                if (!(vb0 is EarthmoverBase) && !(vb0 is DumpPickup)) continue;
                all++;
                var v = Instantiate(l.prefab, new Vector3(0f, -80f - (slot++) * 12f, 0f), Quaternion.identity).GetComponent<VehicleBase>();
                v.GetComponent<Rigidbody>().isKinematic = true;
                yield return null; yield return null; yield return null;
                var sm = v.GetComponent<ExhaustSmoke>();
                if (sm == null || sm.Stacks == null || sm.Stacks.Length == 0) { missing += l.name + "; "; Destroy(v.gameObject); continue; }
                with++;
                // (the stack's top over the machine, not off to one side or under it)
                Bounds b = default; bool any = false;
                foreach (var r in v.GetComponentsInChildren<MeshRenderer>()) { if (r.name == "Exhaust pipe") continue; if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds); }
                foreach (var st in sm.Stacks)
                {
                    Vector3 p = st.position;
                    bool inside = p.x > b.min.x - 0.1f && p.x < b.max.x + 0.1f && p.z > b.min.z - 0.3f && p.z < b.max.z + 0.1f;
                    bool high = sm.Tailpipe ? p.y < b.min.y + 1f : p.y > b.min.y + b.size.y * 0.45f && p.y < b.max.y + 2.5f;
                    if (!inside || !high) odd += $"{l.name} ({p.x - b.center.x:0.0}, {p.y - b.min.y:0.0}, {p.z - b.center.z:0.0} of a {b.size.x:0.0} x {b.size.y:0.0} x {b.size.z:0.0} machine); ";
                }
                log.AppendLine($"INFO  {l.name}: {sm.Stacks.Length} {(sm.Tailpipe ? "tailpipe" : "stack")}{(sm.Stacks.Length > 1 ? "s" : "")}, top {sm.Stacks[0].position.y - b.min.y:0.00} m up");
                Destroy(v.gameObject);
            }
            Check(all > 0 && with == all, $"every dozer, loader, grader and truck has an exhaust ({with} of {all}{(missing.Length > 0 ? ": not " + missing : "")})");
            Check(odd.Length == 0, $"each stack stands up out of the machine{(odd.Length > 0 ? ": not " + odd : "")}");
            // a dozer revved: from a grey haze to dark, bigger, faster puffs
            foreach (var name in new[] { "Medium Dozer", "Wheel Loader 15" })
            {
                var pf = Prefab0(dealer, name);
                if (pf == null) { Check(false, $"a {name} to rev"); continue; }
                Vector3 at = new Vector3(20f, 0f, -40f); at.y = site.SurfaceY(at) + 0.6f;
                var v = Instantiate(pf, at, Quaternion.identity).GetComponent<EarthmoverBase>();
                v.fuel = v.fuelCapacity;
                for (int i = 0; i < 60; i++) yield return new WaitForFixedUpdate();
                var sm = v.GetComponent<ExhaustSmoke>();
                if (sm == null) { Check(false, $"the {name} smokes"); Destroy(v.gameObject); continue; }
                int p0 = sm.Puffs; float t0 = Time.time, greyIdle = 0f, sizeIdle = 0f; int n0 = 0;
                while (Time.time - t0 < 2f) { yield return null; greyIdle += sm.LastGrey; sizeIdle += sm.LastSize; n0++; }
                float idleRate = (sm.Puffs - p0) / 2f; greyIdle /= Mathf.Max(1, n0); sizeIdle /= Mathf.Max(1, n0);
                int p1 = sm.Puffs; float t1 = Time.time, darkest = 1f, biggest = 0f;
                var eng = v.Engine;
                bool shot = false;
                while (Time.time - t1 < 2.5f)
                {
                    v.TestDrive(1f);
                    yield return null;
                    darkest = Mathf.Min(darkest, sm.LastGrey); biggest = Mathf.Max(biggest, sm.LastSize);
                    if (!shot && Time.time - t1 > 0.8f && sm.Stacks[0] != null)
                    {
                        shot = true;
                        Vector3 st = sm.Stacks[0].position;
                        yield return ShotAt(st + v.transform.right * 6f - v.transform.forward * 4f + Vector3.up * 1f, st + Vector3.up * 1f, $"Screenshots/exhaust_{(name.Contains("Dozer") ? "dozer" : "loader")}.png");
                    }
                }
                float revRate = (sm.Puffs - p1) / 2.5f;
                v.TestDrive(0f);
                log.AppendLine($"INFO  {name}: idle {idleRate:0.0} puffs/s grey {greyIdle:0.00} size {sizeIdle:0.00}; revved {revRate:0.0} puffs/s, darkest {darkest:0.00}, biggest {biggest:0.00} (revs {eng.Revs01:0.00}, load {eng.EngineLoad:0.00})");
                Check(idleRate > 3f, $"the {name} idles with a thin haze out of its stack ({idleRate:0.0} puffs a second)");
                Check(darkest < greyIdle - 0.1f && biggest > sizeIdle * 1.3f && revRate > idleRate * 1.3f, $"revved, the {name}'s smoke goes darker, bigger and faster (grey {greyIdle:0.00} -> {darkest:0.00}, size {sizeIdle:0.00} -> {biggest:0.00}, {idleRate:0.0} -> {revRate:0.0} a second)");
                Destroy(v.gameObject);
                yield return null;
            }
            EngineAudio.TestRunning = false;
        }

        static readonly FrameTiming[] perfFt = new FrameTiming[1];

        /// <summary>Over `frames` frames: [0] frame ms, [1] main thread, [2] render thread, [3] graphics card, [4] scripts,
        /// [5] physics, [6] batches, [7] set-pass calls, [8] triangles (k), [9] draw calls, [10] main thread waiting to present.</summary>
        IEnumerator PerfMeasure(int frames, double[] o, System.Action each = null)
        {
            var rb = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "Batches Count");
            var rs = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "SetPass Calls Count");
            var rt = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "Triangles Count");
            var rd = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "Draw Calls Count");
            var s = new double[11]; int ng = 0;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < frames; i++)
            {
                each?.Invoke();
                yield return null;
                FrameTimingManager.CaptureFrameTimings();
                if (FrameTimingManager.GetLatestTimings(1, perfFt) > 0)
                { s[1] += perfFt[0].cpuMainThreadFrameTime; s[2] += perfFt[0].cpuRenderThreadFrameTime; s[3] += perfFt[0].gpuFrameTime; s[10] += perfFt[0].cpuMainThreadPresentWaitTime; ng++; }
                s[4] += FPSBase.Core.LagTiming.LastUpdate + FPSBase.Core.LagTiming.LastFixedScripts; s[5] += FPSBase.Core.LagTiming.LastPhysics;
                s[6] += rb.LastValue; s[7] += rs.LastValue; s[8] += rt.LastValue / 1000.0; s[9] += rd.LastValue;
            }
            o[0] = sw.Elapsed.TotalMilliseconds / frames;
            for (int k = 1; k < 11; k++) o[k] = (k <= 3 || k == 10) ? (ng > 0 ? s[k] / ng : -1) : s[k] / frames;
            rb.Dispose(); rs.Dispose(); rt.Dispose(); rd.Dispose();
        }

        static string PerfLine(double[] r) => $"{r[0]:0.0} ms a frame ({1000.0 / System.Math.Max(0.01, r[0]):0} fps): main thread {r[1]:0.0} (waiting to show {r[10]:0.0}), render thread {r[2]:0.0}, graphics card {r[3]:0.0}; scripts {r[4]:0.0}, physics {r[5]:0.0}; {r[6]:0} batches, {r[7]:0} set-passes, {r[9]:0} draw calls, {r[8]:0}k triangles";

        /// <summary>(Nov 28 2026) "Can you continue to optimize the game improving frame rates": on the big map, where each frame's
        /// time goes place by place, and what each kind of script and each kind of drawn thing costs (each switched off in turn).</summary>
        IEnumerator PerfTests()
        {
            var ms = FPSBase.World.MapSettings.Default; ms.seed = 12345; ms.hills = 0.21f; ms.cliffs = 1f; ms.mountains = 1f; ms.rivers = 4; ms.size = 2;
            FPSBase.World.WorldGen.Generate(ms);
            yield return null;
            int vs0 = QualitySettings.vSyncCount, fl0 = Application.targetFrameRate;
            QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1; // (the real cost of a frame, not the screen's rate)
            var cam = Camera.main != null ? Camera.main : TuftRenderer.ActiveCamera();
            Check(cam != null, "a camera to look through");
            if (cam == null) yield break;
            var player = cam.GetComponentInParent<FPSBase.Player.SourceMovement>();
            Vector3 start = player != null ? player.transform.position : cam.transform.position;
            Vector3 fwd = cam.transform.forward; fwd.y = 0f; if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward; fwd.Normalize();
            if (player != null) { player.enabled = false; var pl = player.GetComponent<FPSBase.Player.PlayerLook>(); if (pl != null) pl.enabled = false; }
            var vcam = cam.GetComponent<VehicleCamera>(); if (vcam != null) vcam.enabled = false;
            log.AppendLine($"INFO  {Screen.width}x{Screen.height}, quality {QualitySettings.names[QualitySettings.GetQualityLevel()]}, {SystemInfo.graphicsDeviceName}, {SystemInfo.processorType}");
            var gb = FPSBase.World.WorldGen.Bounds;
            var spots = new System.Collections.Generic.List<(string name, Vector3 at, Vector3 look)>();
            spots.Add(("where you start", start + Vector3.up * 1.6f, start + Vector3.up * 1.6f + fwd * 50f));
            spots.Add(("over the town and the mine", start + Vector3.up * 35f - fwd * 60f, start + fwd * 40f));
            {
                Vector3 hill = start; float best = -1e9f; var rng = new System.Random(3);
                for (int t = 0; t < 600; t++)
                {
                    float x = gb.xMin + 60f + (float)rng.NextDouble() * (gb.width - 120f), z = gb.yMin + 60f + (float)rng.NextDouble() * (gb.height - 120f);
                    float y = FPSBase.World.WorldGen.GroundY(x, z);
                    if (y > best && FPSBase.World.WorldGen.Protected(x, z) < 0.01f) { best = y; hill = new Vector3(x, y, z); }
                }
                Vector3 mid = new Vector3(gb.center.x, hill.y - 20f, gb.center.y);
                spots.Add(("on the highest hill, looking over the map", hill + Vector3.up * 2f, mid));
            }
            {
                float z = gb.center.y; float x = FPSBase.World.WorldGen.HighwayX(z);
                Vector3 at = new Vector3(x, FPSBase.World.WorldGen.GroundY(x, z) + 1.8f, z);
                Vector3 ahead = new Vector3(FPSBase.World.WorldGen.HighwayX(z + 80f), at.y, z + 80f);
                spots.Add(("on the highway", at, ahead));
            }
            foreach (var rv in FPSBase.World.WorldGen.Rivers)
            {
                if (rv.creek || rv.path.Count < 30) continue;
                var q = rv.path[rv.path.Count / 2];
                Vector3 d = rv.path[rv.path.Count / 2 + 3] - rv.path[rv.path.Count / 2 - 3]; d.y = 0f; d.Normalize();
                Vector3 at = q + new Vector3(d.z, 0f, -d.x) * (rv.halfWidth + 6f); at.y = FPSBase.World.WorldGen.GroundY(at.x, at.z) + 1.7f;
                spots.Add(("by a river", at, q + d * 30f));
                break;
            }
            var r = new double[11];
            System.Action<Vector3, Vector3> place = (at, look) =>
            {
                cam.transform.SetPositionAndRotation(at, Quaternion.LookRotation(look - at));
                FPSBase.World.CountryGround.Step(at);
            };
            double worstMs = 0; int worstSpot = 0;
            for (int s = 0; s < spots.Count; s++)
            {
                var sp = spots[s];
                for (int i = 0; i < 240; i++) { place(sp.at, sp.look); yield return null; }
                // (a development build: Unity's own profiler records these frames, to be read back in the editor)
                if (Debug.isDebugBuild)
                {
                    UnityEngine.Profiling.Profiler.logFile = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(reportPath)), $"perf_spot{s}");
                    UnityEngine.Profiling.Profiler.enableBinaryLog = true;
                    UnityEngine.Profiling.Profiler.enabled = true;
                }
                yield return PerfMeasure(180, r, () => place(sp.at, sp.look));
                if (Debug.isDebugBuild) { UnityEngine.Profiling.Profiler.enabled = false; UnityEngine.Profiling.Profiler.enableBinaryLog = false; UnityEngine.Profiling.Profiler.logFile = ""; }
                log.AppendLine($"INFO  {sp.name}: {PerfLine(r)}");
                if (s != 1 && r[0] > worstMs) { worstMs = r[0]; worstSpot = s; }
            }
            yield return ShotAt(spots[0].at, spots[0].look, "Screenshots/perf_start.png");

            // what's in the world
            {
                int rends = 0, shadow = 0, skinned = 0, parts = 0, lights = 0, shLights = 0, cams = 0;
                foreach (var rr in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                {
                    if (!rr.enabled || !rr.gameObject.activeInHierarchy) continue;
                    rends++; if (rr.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.Off) shadow++;
                    if (rr is SkinnedMeshRenderer) skinned++; if (rr is ParticleSystemRenderer) parts++;
                }
                foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l.isActiveAndEnabled) { lights++; if (l.shadows != LightShadows.None) shLights++; }
                var camList = new StringBuilder();
                foreach (var c in FindObjectsByType<Camera>(FindObjectsSortMode.None)) if (c.isActiveAndEnabled) { cams++; camList.Append($" {c.name}{(c.targetTexture != null ? $"(to a {c.targetTexture.width}x{c.targetTexture.height} picture)" : "")}"); }
                log.AppendLine($"INFO  in the world: {rends} things drawn ({shadow} casting shadows, {skinned} skinned, {parts} particle systems), {lights} lights ({shLights} with shadows), {cams} cameras:{camList}");
            }

            // the depth pre-pass: with it (HDRP's default) and without (ours)
            foreach (int si in new[] { 2, 0 })
            {
                var sp = spots[si];
                var rOn = new double[11]; var rOff = new double[11];
                for (int pass = 0; pass < 2; pass++)
                {
                    FPSBase.Core.GraphicsApply.NoPrepass = pass == 1;
                    FPSBase.Core.GraphicsApply.Cameras();
                    for (int i = 0; i < 60; i++) { place(sp.at, sp.look); yield return null; }
                    yield return PerfMeasure(150, pass == 0 ? rOn : rOff, () => place(sp.at, sp.look));
                }
                log.AppendLine($"INFO  {sp.name}, HDRP's depth pre-pass: {PerfLine(rOn)}");
                log.AppendLine($"INFO  {sp.name}, no depth pre-pass: {PerfLine(rOff)}");
                Check(rOff[2] < rOn[2] && rOff[0] < rOn[0] * 1.02f, $"{sp.name}: without the depth pre-pass the frame's quicker ({rOn[0]:0.0} -> {rOff[0]:0.0} ms, render thread {rOn[2]:0.0} -> {rOff[2]:0.0}, graphics card {rOn[3]:0.0} -> {rOff[3]:0.0})");
            }
            FPSBase.Core.GraphicsApply.NoPrepass = true; FPSBase.Core.GraphicsApply.Cameras();
            QualitySettings.vSyncCount = vs0; Application.targetFrameRate = fl0;
            Check(true, "measured");
        }

        // (Nov 29 2026, "i still get hitches running or driving fast") the camera carried across a made map at a run and at a fast
        // drive: the slowest frames, and what each was spent on (the jobs done as you move into new ground)
        static double[] MoveNow() => new[] { FPSBase.Core.LagParts.CountryMs, FPSBase.Core.LagParts.NatureMs, FPSBase.Core.LagParts.GrassMs, FPSBase.Core.LagParts.WaterMs,
            FPSBase.Core.LagParts.MapMs, DigSite.RebuildMs, FPSBase.World.CountryGround.LandMs, FPSBase.Core.LagParts.SiteUpdMs, FPSBase.Core.LagParts.SiteLateMs, FPSBase.Core.LagParts.ExcavMs };
        static readonly string[] MoveNames = { "dig ground made", "trees and rocks made real", "grass", "river water", "map picture", "ground redrawn", "hills redrawn", "dig ground frame", "dig ground redraw", "excavators" };
        IEnumerator FastTravelTests()
        {
            bool spread0 = FPSBase.World.CountryGround.Spread, nat0 = FPSBase.World.CountryNature.Spread;
            if (!FPSBase.World.WorldGen.Generated)
            {
                var ms = FPSBase.World.MapSettings.Default; ms.seed = 12345; ms.size = 2;
                FPSBase.World.WorldGen.Generate(ms);
            }
            for (int i = 0; i < 30; i++) yield return null;
            var cam = Camera.main != null ? Camera.main : TuftRenderer.ActiveCamera();
            var player = cam != null ? cam.GetComponentInParent<FPSBase.Player.SourceMovement>() : null;
            if (player != null) { player.enabled = false; var pl = player.GetComponent<FPSBase.Player.PlayerLook>(); if (pl != null) pl.enabled = false; }
            var vcam = cam != null ? cam.GetComponent<VehicleCamera>() : null; if (vcam != null) vcam.enabled = false;
            Check(cam != null, "a camera to carry");
            if (cam == null) yield break;
            var gb = FPSBase.World.WorldGen.Bounds;
            var runs = new (string name, Vector2 a, Vector2 b, float speed, float secs)[]
            {
                ("running (7 m/s)", new Vector2(gb.xMin + 0.25f * gb.width, gb.yMin + 0.3f * gb.height), new Vector2(gb.xMin + 0.75f * gb.width, gb.yMin + 0.3f * gb.height), 7f, 12f),
                ("driving fast (25 m/s)", new Vector2(gb.xMin + 0.2f * gb.width, gb.yMin + 0.7f * gb.height), new Vector2(gb.xMin + 0.8f * gb.width, gb.yMin + 0.6f * gb.height), 25f, 12f),
                // (Nov 29 2026, "bunny hopping at like 850 speed": far faster than any machine; only written down, not checked)
                ("bunny hopping (60 m/s)", new Vector2(gb.xMin + 0.15f * gb.width, gb.yMin + 0.5f * gb.height), new Vector2(gb.xMin + 0.85f * gb.width, gb.yMin + 0.45f * gb.height), 60f, 10f),
            };
            var sw = new System.Diagnostics.Stopwatch();
            foreach (var run in runs)
            {
                Vector2 dir = (run.b - run.a).normalized;
                Vector3 At(float d) { var p = run.a + dir * d; float y = FPSBase.World.LowPolyTerrain.DrawnHeightAt(p.x, p.y, out float gy) ? gy : FPSBase.World.WorldGen.GroundY(p.x, p.y); return new Vector3(p.x, y + 1.7f, p.y); }
                // stand at the start till it's all made round you
                for (int i = 0; i < 150; i++) { cam.transform.SetPositionAndRotation(At(0f), Quaternion.LookRotation(new Vector3(dir.x, 0f, dir.y))); yield return null; }
                var frames = new System.Collections.Generic.List<(float ms, string what)>();
                float dist = 0f, sum = 0f; int n = 0, over33 = 0, over50 = 0, gcs = 0;
                int made0 = FPSBase.World.CountryGround.Made;
                double mk0 = FPSBase.World.CountryGround.MakeMs, hs0 = FPSBase.World.CountryGround.HeightsMs, hd0 = FPSBase.World.CountryGround.HardMs, wk0 = FPSBase.World.CountryGround.WakeMs, ld0 = FPSBase.World.CountryGround.LandMs;
                var tot0 = MoveNow();
                var rt = System.Diagnostics.Stopwatch.StartNew();
                while (rt.Elapsed.TotalSeconds < run.secs)
                {
                    var p0 = MoveNow(); int gc = System.GC.CollectionCount(0);
                    sw.Restart();
                    yield return null;
                    float ms1 = (float)sw.Elapsed.TotalMilliseconds;
                    dist += run.speed * Mathf.Min(ms1, 50f) / 1000f;
                    cam.transform.SetPositionAndRotation(At(dist), Quaternion.LookRotation(new Vector3(dir.x, 0f, dir.y)));
                    var p1 = MoveNow();
                    n++; sum += ms1; if (ms1 > 33f) over33++; if (ms1 > 50f) over50++;
                    bool gcNow = System.GC.CollectionCount(0) != gc; if (gcNow) gcs++;
                    if (ms1 > 20f)
                    {
                        var parts = new System.Text.StringBuilder();
                        for (int k = 0; k < p0.Length; k++) if (p1[k] - p0[k] >= 1.0) parts.Append($"{MoveNames[k]} {p1[k] - p0[k]:0.0}, ");
                        frames.Add((ms1, parts + (gcNow ? "memory clean-up, " : "") + $"scripts {FPSBase.Core.LagTiming.LastUpdate:0.0}, physics {FPSBase.Core.LagTiming.LastPhysics + FPSBase.Core.LagTiming.LastFixedScripts:0.0}"));
                    }
                }
                var tot1 = MoveNow();
                frames.Sort((x, y) => y.ms.CompareTo(x.ms));
                var totals = new System.Text.StringBuilder();
                for (int k = 0; k < tot0.Length; k++) totals.Append($"{MoveNames[k]} {(tot1[k] - tot0[k]) / Mathf.Max(1, n):0.00}, ");
                log.AppendLine($"INFO  {run.name}{(FPSBase.World.CountryGround.Spread ? "" : ", dig ground made in one frame (old)")}{(FPSBase.World.CountryNature.Spread ? "" : ", trees all at once (old)")}: {dist:0} m in {n} frames, {sum / Mathf.Max(1, n):0.0} ms average, worst {(frames.Count > 0 ? frames[0].ms : 0f):0} ms, {over33} over 33 ms, {over50} over 50 ms, {gcs} memory clean-ups; {FPSBase.World.CountryGround.Made - made0} pieces of dig ground made");
                log.AppendLine($"INFO    a frame on average: {totals}");
                { var CGt = FPSBase.World.CountryGround.Made - made0; log.AppendLine($"INFO    each piece made: {(FPSBase.World.CountryGround.MakeMs - mk0) / Mathf.Max(1, CGt):0.0} ms in all (heights {(FPSBase.World.CountryGround.HeightsMs - hs0) / Mathf.Max(1, CGt):0.0}, what can't be dug {(FPSBase.World.CountryGround.HardMs - hd0) / Mathf.Max(1, CGt):0.0}, the piece itself {(FPSBase.World.CountryGround.WakeMs - wk0) / Mathf.Max(1, CGt):0.0}; the hills round it {(FPSBase.World.CountryGround.LandMs - ld0) / Mathf.Max(1, CGt):0.0})"); }
                log.AppendLine($"INFO    the slowest step of making one: {FPSBase.World.CountryGround.SlowStep}"); FPSBase.World.CountryGround.ResetSlowStep();
                for (int k = 0; k < frames.Count && k < 8; k++) log.AppendLine($"INFO    {frames[k].ms:0} ms: {frames[k].what}");
                if (FPSBase.Grains.GrainSim.I != null) log.AppendLine($"INFO    grains: {FPSBase.Grains.GrainSim.I.AliveCount} ({FPSBase.Grains.GrainSim.I.AwakeCount} awake), last step {FPSBase.Grains.GrainSim.I.StepMs:0.0} ms");
                if (FPSBase.World.CountryGround.Spread && FPSBase.World.CountryNature.Spread && run.speed < 50f)
                    Check(over50 <= 1, $"{run.name}: no stutters from moving into new ground ({over50} frames over 50 ms, worst {(frames.Count > 0 ? frames[0].ms : 0f):0} ms)");
                Check(FPSBase.World.CountryGround.Made - made0 > 0, $"{run.name}: the dig ground's made as you go ({FPSBase.World.CountryGround.Made - made0} pieces)");
            }
            FPSBase.World.CountryGround.Spread = spread0; FPSBase.World.CountryNature.Spread = nat0;
            if (player != null) { player.enabled = true; var pl = player.GetComponent<FPSBase.Player.PlayerLook>(); if (pl != null) pl.enabled = true; }
            if (vcam != null) vcam.enabled = true;
        }

        IEnumerator UserMapTests()
        {
            var WG = typeof(FPSBase.World.WorldGen);
            var ms = FPSBase.World.MapSettings.Default; ms.seed = 12345; ms.hills = 0.21f; ms.cliffs = 1f; ms.mountains = 1f; ms.rivers = 4; ms.size = 2;
            FPSBase.World.WorldGen.Generate(ms);
            yield return null;
            // the frames after: standing where you start
            double mp = FPSBase.Core.LagParts.MapMs, wa = FPSBase.Core.LagParts.WaterMs, cg = FPSBase.Core.LagParts.CountryMs, gr = FPSBase.Core.LagParts.GrassMs;
            FPSBase.World.CountryGround.Made = 0; FPSBase.World.CountryGround.MakeMs = 0; FPSBase.World.CountryGround.LoopMs = 0; FPSBase.World.CountryGround.HeightsMs = 0; FPSBase.World.CountryGround.HardMs = 0; FPSBase.World.CountryGround.WakeMs = 0; FPSBase.World.CountryGround.LandMs = 0;
            float worst = 0f, sum = 0f; int slow = 0, n = 300;
            var sw = new System.Diagnostics.Stopwatch();
            int shown = 0;
            for (int i = 0; i < n; i++)
            {
                double a0 = FPSBase.Core.LagParts.MapMs, b0 = FPSBase.Core.LagParts.WaterMs, c0 = FPSBase.Core.LagParts.CountryMs, d0 = FPSBase.Core.LagParts.GrassMs;
                double r0 = DigSite.RebuildMs, k0 = DigSite.ColliderMs, u0 = DigSite.UploadMs, e0 = DigSite.DecorMs;
                int gc = System.GC.CollectionCount(0);
                sw.Restart();
                yield return null;
                float ms1 = (float)sw.Elapsed.TotalMilliseconds;
                if (i > 5) { worst = Mathf.Max(worst, ms1); sum += ms1; if (ms1 > 50f) slow++; }
                if (ms1 > 50f && shown++ < 12)
                    log.AppendLine($"INFO    frame {i}: {ms1:0} ms (map {FPSBase.Core.LagParts.MapMs - a0:0.0}, water {FPSBase.Core.LagParts.WaterMs - b0:0.0}, dig ground made {FPSBase.Core.LagParts.CountryMs - c0:0.0}, grass {FPSBase.Core.LagParts.GrassMs - d0:0.0}; ground redrawn {DigSite.RebuildMs - r0:0.0}, collider {DigSite.ColliderMs - k0:0.0}, upload {DigSite.UploadMs - u0:0.0}, decor {DigSite.DecorMs - e0:0.0}; scripts {FPSBase.Core.LagTiming.LastUpdate:0.0}, physics {FPSBase.Core.LagTiming.LastPhysics:0.0}, drawing {FPSBase.Core.LagTiming.LastRest:0.0}{(System.GC.CollectionCount(0) != gc ? ", memory clean-up" : "")})");
            }
            log.AppendLine($"INFO  {n} frames after the map was made: {sum / (n - 6):0.0} ms average, worst {worst:0} ms, {slow} over 50 ms; per frame: map picture {(FPSBase.Core.LagParts.MapMs - mp) / n:0.00} ms, water {(FPSBase.Core.LagParts.WaterMs - wa) / n:0.00} ms, landscape dig ground {(FPSBase.Core.LagParts.CountryMs - cg) / n:0.00} ms, grass {(FPSBase.Core.LagParts.GrassMs - gr) / n:0.00} ms; map picture baked {(MapView.Instance != null && MapView.Instance.Baked ? "yes" : "not yet")}");
            {
                int mn = Mathf.Max(1, FPSBase.World.CountryGround.Made);
                log.AppendLine($"INFO  {FPSBase.World.CountryGround.Made} pieces of dig ground made, {FPSBase.World.CountryGround.MakeMs / mn:0} ms each (loop {FPSBase.World.CountryGround.LoopMs / mn:0}, heights {FPSBase.World.CountryGround.HeightsMs / mn:0}, hard {FPSBase.World.CountryGround.HardMs / mn:0}, waking {FPSBase.World.CountryGround.WakeMs / mn:0}; the hills redrawn {FPSBase.World.CountryGround.LandMs / mn:0})");
            }
            Check((FPSBase.Core.LagParts.MapMs - mp) / n < 5.0, $"the map picture takes only a little of each frame ({(FPSBase.Core.LagParts.MapMs - mp) / n:0.00} ms)");
            Check(slow <= 6, $"no run of long frames after a new map ({slow} over 50 ms)");
            // trees and rocks on the ground
            {
                var nature = GameObject.Find("Nature");
                int count = 0, floating = 0;
                var worstList = new System.Collections.Generic.List<(float gap, string what)>();
                if (nature != null)
                    foreach (Transform t in nature.transform)
                    {
                        if (!t.gameObject.activeInHierarchy) continue;
                        var mf = t.GetComponent<MeshFilter>();
                        if (mf == null || mf.sharedMesh == null) continue;
                        var b = mf.sharedMesh.bounds; float minY = float.MaxValue;
                        for (int c = 0; c < 8; c++)
                        {
                            var corner = new Vector3((c & 1) == 0 ? b.min.x : b.max.x, (c & 2) == 0 ? b.min.y : b.max.y, (c & 4) == 0 ? b.min.z : b.max.z);
                            minY = Mathf.Min(minY, t.TransformPoint(corner).y);
                        }
                        Vector3 p = t.position;
                        if (!FPSBase.World.LowPolyTerrain.DrawnHeightAt(p.x, p.z, out float gy)) continue;
                        count++;
                        float gap = minY - gy;
                        if (gap > 0.15f)
                        {
                            floating++;
                            worstList.Add((gap, $"{t.name} at ({p.x:0}, {p.z:0}) {gap:0.00} m clear (heights {FPSBase.World.WorldGen.GroundY(p.x, p.z) - gy:0.00} m above the drawn; {Mathf.Abs(p.x - FPSBase.World.WorldGen.HighwayX(p.z)):0} m from the highway{(FPSBase.World.WorldGen.Protected(p.x, p.z) > 0.01f ? ", start area" : "")})"));
                        }
                    }
                worstList.Sort((a, c) => c.gap.CompareTo(a.gap));
                for (int i = 0; i < Mathf.Min(8, worstList.Count); i++) log.AppendLine("INFO    " + worstList[i].what);
                Check(count > 1000 && floating <= count / 500, $"the trees and rocks stand on the ground ({floating} of {count} clear of it)");
            }
            // the highway: the ground never shows through it
            {
                int poke = 0, pts = 0; float worstPoke = 0f; string where = "";
                var gb = FPSBase.World.WorldGen.Bounds;
                for (float z = gb.yMin + 4f; z < gb.yMax - 4f; z += 0.5f)
                {
                    bool bridge = false;
                    foreach (var sp in FPSBase.World.WorldGen.BridgeSpans) if (z > sp.x - 2f && z < sp.y + 2f) bridge = true;
                    if (bridge) continue;
                    // (the road's top between its points 2 m apart, as it's laid)
                    float za = Mathf.Floor((z - gb.yMin) / 2f) * 2f + gb.yMin, f = (z - za) / 2f;
                    float ry = Mathf.Lerp(FPSBase.World.WorldGen.HighwayY(za), FPSBase.World.WorldGen.HighwayY(za + 2f), f) + 0.04f;
                    float hx = Mathf.Lerp(FPSBase.World.WorldGen.HighwayX(za), FPSBase.World.WorldGen.HighwayX(za + 2f), f);
                    for (float lat = -5.5f; lat <= 5.51f; lat += 1f)
                    {
                        if (!FPSBase.World.LowPolyTerrain.DrawnHeightAt(hx + lat, z, out float gy)) continue;
                        pts++;
                        if (gy > ry - 0.01f) { poke++; if (gy - ry > worstPoke) { worstPoke = gy - ry; where = $"({hx + lat:0}, {z:0})"; } }
                    }
                }
                Check(pts > 10000 && poke <= pts / 1000, $"the hills never show through the highway ({poke} of {pts} spots{(poke > 0 ? $", worst {worstPoke:0.00} m at {where}" : "")})");
                // and the dig ground by it: stand on the highway and let the pieces come
                var cam = Camera.main != null ? Camera.main : TuftRenderer.ActiveCamera();
                float z0 = 0f; foreach (var sp in FPSBase.World.WorldGen.BridgeSpans) if (Mathf.Abs(z0 - sp.x) < 60f || Mathf.Abs(z0 - sp.y) < 60f) z0 += 150f;
                Vector3 at = new Vector3(FPSBase.World.WorldGen.HighwayX(z0), FPSBase.World.WorldGen.HighwayY(z0), z0);
                for (int i = 0; i < 120; i++) { if (cam != null) cam.transform.position = at + Vector3.up * 3f; FPSBase.World.CountryGround.Step(at); yield return null; }
                int dpoke = 0, dpts = 0; float dworst = 0f;
                for (float z = z0 - 50f; z < z0 + 50f; z += 0.25f)
                {
                    float ry = FPSBase.World.WorldGen.HighwayY(z) + 0.04f, hx = FPSBase.World.WorldGen.HighwayX(z);
                    for (float lat = -5.5f; lat <= 5.51f; lat += 0.5f)
                    {
                        float gy = FPSBase.World.RiverWater.Ground(hx + lat, z);
                        if (gy > 1e3f) continue;
                        dpts++;
                        if (gy > ry - 0.01f) { dpoke++; dworst = Mathf.Max(dworst, gy - ry); }
                    }
                }
                Check(dpts > 1000 && dpoke <= dpts / 1000, $"nor does the dig ground by it ({dpoke} of {dpts} spots{(dpoke > 0 ? $", worst {dworst:0.00} m" : "")}; {FPSBase.World.CountryGround.AliveCount} pieces round you)");
            }
        }

        /// <summary>(Nov 28 2026) "work on the rivers now and if i block off the river it should actually stop flow and start to rise etc
        /// also the bed of the rivers should be rocky like a real river bed, also add small creeks coming down the mountains": the
        /// water runs downstream, a dam across it holds it back (it rises behind, below goes dry), a ditch from it fills, water left
        /// changed is kept, the beds are stony, and creeks run down from the high ground.</summary>
        IEnumerator RiverTests()
        {
            var WG = typeof(FPSBase.World.WorldGen);
            var ms = FPSBase.World.MapSettings.Default; ms.seed = 4242; ms.hills = 0.7f; ms.cliffs = 0.4f; ms.mountains = 0.8f; ms.rivers = 3;
            FPSBase.World.WorldGen.Generate(ms);
            yield return null;
            var rivers = FPSBase.World.WorldGen.Rivers;
            int nCreeks = FPSBase.World.WorldGen.CreekCount, nRivers = rivers.Count - nCreeks;
            log.AppendLine($"INFO  {nRivers} rivers, {nCreeks} creeks");
            Check(nRivers >= 2, $"rivers run across the map ({nRivers})");
            Check(nCreeks >= 6, $"creeks run down from the high ground ({nCreeks})");
            {
                int downhill = 0, high = 0, endsWet = 0; float worstRise = 0f;
                foreach (var rv in rivers)
                {
                    if (!rv.creek) continue;
                    bool ok = true;
                    for (int i = 1; i < rv.path.Count; i++) { float rise = rv.path[i].y - rv.path[i - 1].y; if (rise > 0f) { ok = false; worstRise = Mathf.Max(worstRise, rise); } }
                    if (ok) downhill++;
                    var a = rv.path[0]; var b = rv.path[rv.path.Count - 1];
                    if (FPSBase.World.WorldGen.GroundY(a.x, a.z) - FPSBase.World.WorldGen.GroundY(b.x, b.z) > 6f) high++;
                    if (FPSBase.World.WorldGen.WaterEdge(b.x + 3f, b.z) < 6f || FPSBase.World.WorldGen.WaterEdge(b.x - 3f, b.z) < 6f) endsWet++;
                }
                Check(downhill == nCreeks, $"each creek's bed runs downhill all the way ({downhill} of {nCreeks}; worst rise {worstRise:0.000} m)");
                Check(high == nCreeks, $"each starts up high and comes down ({high} of {nCreeks} drop more than 6 m)");
                log.AppendLine($"INFO  {endsWet} of {nCreeks} creeks end in a river or another creek");
            }
            // a stretch of river out in the country, away from the highway and the edges
            int ri = -1, pj = -1; float bestScore = float.MaxValue;
            var gb = FPSBase.World.WorldGen.Bounds;
            for (int r = 0; r < rivers.Count; r++)
            {
                if (rivers[r].creek) continue;
                var path = rivers[r].path;
                for (int j = 20; j < path.Count - 120; j += 4)
                {
                    var q = path[j];
                    if (FPSBase.World.WorldGen.Protected(q.x, q.z) > 0.01f || Mathf.Abs(q.x - FPSBase.World.WorldGen.HighwayX(q.z)) < 90f) continue;
                    if (q.x < gb.xMin + 90f || q.x > gb.xMax - 90f || q.z < gb.yMin + 90f || q.z > gb.yMax - 90f) continue;
                    float fall = path[j - 10].y - path[j + 10].y;
                    float sc = Mathf.Abs(fall - 0.4f) + Vector2.Distance(new Vector2(q.x, q.z), new Vector2(100f, 0f)) * 0.001f;
                    if (sc < bestScore) { bestScore = sc; ri = r; pj = j; }
                }
            }
            Check(ri >= 0, "a stretch of river out in the country to test on");
            if (ri < 0) yield break;
            var rp = rivers[ri].path;
            Vector3 p = rp[pj]; p.y = FPSBase.World.WorldGen.GroundY(p.x, p.z);
            Vector3 dir = rp[pj + 3] - rp[pj - 3]; dir.y = 0f; dir.Normalize();
            Vector3 side = new Vector3(dir.z, 0f, -dir.x);
            log.AppendLine($"INFO  testing river {ri} at {p} (half width {rivers[ri].halfWidth:0.0} m, bed falling {rp[pj - 10].y - rp[pj + 10].y:0.00} m over 60 m)");
            var cam = Camera.main != null ? Camera.main : TuftRenderer.ActiveCamera();
            var player = cam != null ? cam.GetComponentInParent<FPSBase.Player.SourceMovement>() : null;
            if (player != null) { player.enabled = false; var pl = player.GetComponent<FPSBase.Player.PlayerLook>(); if (pl != null) pl.enabled = false; }
            var vcam = cam != null ? cam.GetComponent<VehicleCamera>() : null; if (vcam != null) vcam.enabled = false;
            IEnumerator Stand(Vector3 at, int steps)
            {
                for (int i = 0; i < steps; i++)
                {
                    if (cam != null) cam.transform.SetPositionAndRotation(at + new Vector3(0f, 6f, -10f), Quaternion.LookRotation(new Vector3(0f, -6f, 10f)));
                    FPSBase.World.CountryGround.Step(at);
                    yield return null;
                }
            }
            yield return Stand(p, 90);
            FPSBase.World.RiverWater.Place(p);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            FPSBase.World.RiverWater.Run(60f);
            log.AppendLine($"INFO  a minute of the river run in {sw.Elapsed.TotalSeconds:0.0} s ({FPSBase.World.RiverWater.ActiveBlocks} blocks of water running)");
            float Top(Vector3 q) { FPSBase.World.RiverWater.DepthAt(q, out _, out float t); return t; }
            float Depth(Vector3 q) { FPSBase.World.RiverWater.DepthAt(q, out float d, out _); return d; }
            float d0 = Depth(p); var v0 = FPSBase.World.RiverWater.FlowAt(p);
            Check(d0 > 0.6f, $"the river has water in it ({d0:0.00} m deep in the middle)");
            Check(Vector3.Dot(v0.normalized, dir) > 0.6f && v0.magnitude > 0.15f && v0.magnitude < 5f, $"it runs downstream ({v0.magnitude:0.00} m/s, {Mathf.Acos(Mathf.Clamp(Vector3.Dot(v0.normalized, dir), -1f, 1f)) * Mathf.Rad2Deg:0} deg off the river's line)");
            Check(!FPSBase.World.RiverWater.FarShownAt(ri, p), "near you it's the running water that's drawn, not the far-off one");
            {
                Vector3 farDown = rp[Mathf.Min(rp.Count - 1, pj + 110)];
                Check(FPSBase.World.RiverWater.FarShownAt(ri, farDown), "further down the river its water is drawn as it runs");
            }
            // the bed: stony
            var site = DigSite.At(p);
            bool onTile = site != null && site.countryTile && site.Contains(p);
            Check(onTile && site.IsRiverBed(p), "the river's bed is dig ground, and stony");
            if (onTile)
            {
                string what = site.GroundNameAt(new Vector3(p.x, site.SurfaceY(p) - 0.25f, p.z), out _);
                Check(what.Contains("Gravel"), $"dig into the bed and it's gravel ({what})");
            }
            yield return Stand(p, 20);
            yield return ShotAt(p + side * 14f + new Vector3(0f, 5f, 0f) - dir * 8f, p + dir * 6f, "Screenshots/river_running.png");
            // a dam across it: it backs up and rises behind, and below goes dry
            Vector3 up = rp[pj - 6], down = rp[pj + 6];
            up.y = 0f; down.y = 0f;
            float top0 = Top(up), dDown0 = Depth(down);
            float crest = Top(p) + 2.5f, halfAcross = rivers[ri].halfWidth + 12f;
            float Dam(float x, float z) { var l = new Vector3(x - p.x, 0f, z - p.z); return Mathf.Abs(Vector3.Dot(l, dir)) < 2.2f && Mathf.Abs(Vector3.Dot(l, side)) < halfAcross ? crest : -1e6f; }
            foreach (var s in DigSite.All) if (s != null && s.countryTile && s.Live) s.TestFill(p, halfAcross + 3f, halfAcross + 3f, Dam);
            FPSBase.World.RiverWater.Run(1f);
            float onDam = FPSBase.World.RiverWater.Ground(p.x, p.z);
            log.AppendLine($"INFO  dam: crest {crest:0.00}, ground on it now {onDam:0.00}; before: top {top0:0.00} upstream, {dDown0:0.00} m deep downstream");
            FPSBase.World.RiverWater.Run(200f);
            float top1 = Top(up), dDown1 = Depth(down);
            Check(top1 > top0 + 0.4f, $"dammed, the water backs up and rises behind it ({top0:0.00} to {top1:0.00})");
            Check(dDown1 < Mathf.Max(0.08f, dDown0 * 0.3f), $"and below the dam it runs dry ({dDown0:0.00} to {dDown1:0.00} m deep)");
            Check(FPSBase.World.RiverWater.Passing(ri) < 0.3f, $"no water gets on down the river ({FPSBase.World.RiverWater.Passing(ri) * 100f:0} % of it)");
            {
                Vector3 farDown = rp[Mathf.Min(rp.Count - 1, pj + 110)];
                Check(!FPSBase.World.RiverWater.FarShownAt(ri, farDown), "and further down the river is dry too");
            }
            // (Options: how far the running water reaches) made bigger and smaller: the dam's water kept each time, and the window the size asked
            foreach (int nc in new[] { 9, 3, 5 })
            {
                FPSBase.World.RiverWater.SetWindow(nc);
                yield return null;
                FPSBase.World.RiverWater.Place(p);
                FPSBase.World.RiverWater.Run(1f);
                float topN = Top(up);
                Vector3 edge = p + side * (FPSBase.World.RiverWater.WindowReach(nc) - 14f);
                bool inWin = FPSBase.World.RiverWater.Instance != null && FPSBase.World.RiverWater.WindowPieces == nc;
                Check(inWin && topN > top0 + 0.4f, $"running water out to {FPSBase.World.RiverWater.WindowReach(nc):0} m: still dammed back ({top0:0.00} to {topN:0.00})");
            }
            // (Options: how far the ground's dig-able) out to 150 m: pieces made that far off
            {
                FPSBase.World.CountryGround.SetRange(150f);
                Vector3 off = p - dir * 135f; off.y = 0f;
                yield return Stand(p, 160);
                int alive = FPSBase.World.CountryGround.AliveCount;
                bool far1 = FPSBase.World.CountryGround.Covers(off.x, off.z) || FPSBase.World.WorldGen.Protected(off.x, off.z) > 0.01f;
                FPSBase.World.CountryGround.SetRange(70f);
                yield return Stand(p, 120);
                log.AppendLine($"INFO  dig ground out to 150 m: {alive} pieces; back to 70 m: {FPSBase.World.CountryGround.AliveCount + FPSBase.World.CountryGround.AsleepCount}");
                Check(far1 && alive > 40, $"with the dig-able ground set out to 150 m, the ground 135 m off is dig ground ({alive} pieces round you)");
            }
            yield return Stand(p, 20);
            yield return ShotAt(p + side * 16f + new Vector3(0f, 7f, 0f) - dir * 14f, p - dir * 4f, "Screenshots/river_dammed.png");
            // a ditch dug out from it fills
            Vector3 dStart = up + side * (rivers[ri].halfWidth + 1f), dEnd = up + side * (rivers[ri].halfWidth + 16f);
            float floor = Top(up) - 1f;
            float Ditch(float x, float z)
            {
                var l = new Vector3(x - dStart.x, 0f, z - dStart.z);
                float u = Vector3.Dot(l, side), w = Vector3.Dot(l, dir);
                return u > -2f && u < 15.5f && Mathf.Abs(w) < 0.8f ? floor : 1e6f;
            }
            Vector3 dMid = (dStart + dEnd) * 0.5f;
            foreach (var s in DigSite.All) if (s != null && s.countryTile && s.Live) s.TestCut(dMid, 12f, 12f, Ditch);
            FPSBase.World.RiverWater.Run(45f);
            Vector3 dTip = up + side * (rivers[ri].halfWidth + 14.5f);
            float dd = Depth(dTip);
            Check(dd > 0.3f, $"a ditch dug out from it fills with water ({dd:0.00} m deep at its far end)");
            yield return Stand(dTip, 10);
            yield return ShotAt(dTip + side * 6f + new Vector3(0f, 5f, 0f) - dir * 8f, dStart, "Screenshots/river_ditch.png");
            // away and back: kept as it was left
            float topKept = Top(up);
            Vector3 away = p + new Vector3(0f, 0f, 400f); if (away.z > gb.yMax - 70f) away = p - new Vector3(0f, 0f, 400f);
            FPSBase.World.RiverWater.Place(away);
            Check(FPSBase.World.RiverWater.KeptPieces >= 1, $"gone away, the changed water is kept as it was left ({FPSBase.World.RiverWater.KeptPieces} pieces)");
            var mem = new System.IO.MemoryStream(); var bw = new System.IO.BinaryWriter(mem);
            FPSBase.World.RiverWater.Write(bw); bw.Flush();
            long bytes = mem.Length;
            mem.Position = 0; FPSBase.World.RiverWater.Read(new System.IO.BinaryReader(mem));
            FPSBase.World.RiverWater.Place(p);
            float topBack = Top(up);
            Check(bytes > 0 && Mathf.Abs(topBack - topKept) < 0.15f, $"back again (and through the save, {bytes / 1024} KB) the water's as it was left ({topKept:0.00}, now {topBack:0.00})");
            // a creek
            int ci = -1; for (int r = 0; r < rivers.Count; r++) if (rivers[r].creek && (ci < 0 || rivers[r].path.Count > rivers[ci].path.Count)) ci = r;
            Check(ci >= 0 && rivers[ci].path.Count >= 15, $"there's a creek to look at ({(ci >= 0 ? rivers[ci].path.Count * 4 : 0)} m long)");
            if (ci >= 0 && rivers[ci].path.Count >= 15)
            {
                var cp = rivers[ci].path;
                Vector3 c = cp[cp.Count / 3]; c.y = FPSBase.World.WorldGen.GroundY(c.x, c.z);
                Vector3 cdir = cp[cp.Count / 3 + 2] - cp[cp.Count / 3 - 2]; cdir.y = 0f; cdir.Normalize();
                yield return Stand(c, 90);
                FPSBase.World.RiverWater.Place(c);
                FPSBase.World.RiverWater.Run(40f);
                float cd = 0f; Vector3 cv = Vector3.zero;
                for (float o = -1.5f; o <= 1.5f; o += 0.5f) { var q = c + new Vector3(cdir.z, 0f, -cdir.x) * o; float d = Depth(q); if (d > cd) { cd = d; cv = FPSBase.World.RiverWater.FlowAt(q); } }
                Check(cd > 0.08f && Vector3.Dot(cv.normalized, cdir) > 0.4f, $"a creek runs down its valley ({cd:0.00} m deep, {cv.magnitude:0.00} m/s, {Mathf.Acos(Mathf.Clamp(Vector3.Dot(cv.normalized, cdir), -1f, 1f)) * Mathf.Rad2Deg:0} deg off its line)");
                yield return Stand(c, 20);
                Vector3 cc = c - cdir * 9f + new Vector3(cdir.z, 0f, -cdir.x) * 3f; cc.y = Mathf.Max(FPSBase.World.RiverWater.Ground(cc.x, cc.z), c.y) + 3.5f;
                yield return ShotAt(cc, c + cdir * 8f, "Screenshots/river_creek.png");
            }
            // how long it takes a frame, by a river
            yield return Stand(p, 5);
            double ms0 = 0; int nf = 0;
            for (int i = 0; i < 90; i++) { yield return Stand(p, 1); ms0 += FPSBase.World.RiverWater.StepMs; nf++; }
            log.AppendLine($"INFO  the water takes {ms0 / nf:0.00} ms a frame by the river ({FPSBase.World.RiverWater.ActiveBlocks} blocks running)");
            Check(ms0 / nf < 6.0, $"running the water near you is quick ({ms0 / nf:0.00} ms a frame)");
        }

        /// <summary>Freeze the player and put the camera at an exact spot looking at a point.</summary>
        IEnumerator ShotAt(Vector3 camPos, Vector3 lookAt, string path, Transform follow = null)
        {
            var cam = Camera.main != null ? Camera.main : TuftRenderer.ActiveCamera();
            if (cam == null) yield break;
            var player = cam.GetComponentInParent<FPSBase.Player.SourceMovement>();
            if (player != null && follow == null) { player.enabled = false; player.GetComponent<FPSBase.Player.PlayerLook>().enabled = false; }
            var vcam = cam.GetComponent<VehicleCamera>();
            if (vcam != null) vcam.enabled = false;
            // with `follow`, the positions are offsets from that object (it may be moving)
            Vector3 f0 = follow != null ? follow.position : Vector3.zero;
            var rt = new RenderTexture(1600, 900, 24);
            cam.targetTexture = rt;
            for (int i = 0; i < 90; i++)
            {
                Vector3 d = follow != null ? follow.position - f0 : Vector3.zero;
                cam.transform.SetPositionAndRotation(camPos + d, Quaternion.LookRotation(lookAt - camPos));
                yield return null;
            }
            if (vcam != null) vcam.enabled = true;
            yield return RenderLate(cam, rt, path);
            cam.targetTexture = null;
        }

        /// <summary>
        /// Render and save at the very end of LateUpdate, so things drawn in LateUpdate (clumps in buckets and
        /// beds, track shoes) are in the shot, like they are in the game's own frames.
        /// </summary>
        IEnumerator RenderLate(Camera cam, RenderTexture rt, string path)
        {
            bool done = false;
            var late = GetComponent<LateShot>();
            if (late == null) late = gameObject.AddComponent<LateShot>();
            late.act = () =>
            {
                cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(1600, 900, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0); tex.Apply();
                RenderTexture.active = null;
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllBytes(path, tex.EncodeToPNG());
                done = true;
            };
            for (int i = 0; i < 10 && !done; i++) yield return null;
        }

        IEnumerator Shot(Vector3 pos, float yaw, float pitch, string path)
        {
            var cam = Camera.main;
            if (cam == null) yield break;
            var player = cam.GetComponentInParent<FPSBase.Player.SourceMovement>();
            if (player == null) yield break;
            player.GetComponent<FPSBase.Player.PlayerLook>().enabled = false;
            player.Teleport(pos);
            player.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            cam.transform.parent.localRotation = Quaternion.Euler(pitch, 0f, 0f);
            var rt = new RenderTexture(1600, 900, 24);
            cam.targetTexture = rt;
            for (int i = 0; i < 90; i++) yield return null;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(1600, 900, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0); tex.Apply();
            RenderTexture.active = null; cam.targetTexture = null;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, tex.EncodeToPNG());
        }
    }

    /// <summary>Runs one action after every other LateUpdate (for test screenshots).</summary>
    [DefaultExecutionOrder(32000)]
    public class LateShot : MonoBehaviour
    {
        public System.Action act;
        void LateUpdate() { var a = act; act = null; a?.Invoke(); }
    }
}
