using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using FPSBase.Mining;
using FPSBase.Vehicles;
using UnityEngine;

namespace FPSBase.Core
{
    /// <summary>
    /// Saved worlds: one file per world in the game's save folder, tagged single player or multiplayer. A save holds
    /// the worked ground (every cell dug, filled or rutted), every machine and trailer (the ones that came with the
    /// claim and the ones bought since: where they are, fuel, tidy tank, what's in the dump box, a lowboy's
    /// gooseneck on or off, a bowser's fuel and what it's hitched to), the dirt piles, your money and gold, and where
    /// you stand. In a multiplayer world the host saves it and hosts it again from the main menu.
    /// </summary>
    public static class SaveGame
    {
        public enum Mode : byte { SinglePlayer = 0, Multiplayer = 1 }

        public class Info
        {
            public string path, name;
            public Mode mode;
            public DateTime saved;
            public int version;
            public float money;
        }

        const int Magic = 0x44445356; // "DDSV"
        const int Version = 5; // 5: a generated map's size (older ones are all the small size).  4: a generated map's settings after the gold (and its lots at the end).  3: concrete blocks.  2: the town ground fixed (older saves' dug town cells are moved onto it)

        public static string Folder => Path.Combine(Application.persistentDataPath, "Saves");
        /// <summary>The world being played (loaded or last saved): saving again overwrites it.</summary>
        public static string CurrentName { get; set; }
        public static Mode CurrentMode { get; set; }

        /// <summary>
        /// Which list a save of `name` goes in. The world being played keeps the kind it was started as: closing the
        /// game can shut a hosted game's session before the save is written, and a multiplayer world saved then as
        /// single player went missing from the Multiplayer list.
        /// </summary>
        public static Mode ModeFor(string name, bool inSession)
        {
            if (inSession) return Mode.Multiplayer;
            if (!string.IsNullOrWhiteSpace(CurrentName) && name != null && name.Trim() == CurrentName.Trim()) return CurrentMode;
            return Mode.SinglePlayer;
        }

        /// <summary>The file for a world of this kind: its name's, unless a world of the other kind (single player / multiplayer) has that.</summary>
        static string PathForMode(string name, Mode mode, string path)
        {
            for (int k = 0; k < 20; k++)
            {
                if (!File.Exists(path)) return path;
                try
                {
                    using var r = new BinaryReader(File.OpenRead(path));
                    var info = ReadHeader(r, path);
                    if (info == null || info.mode == mode) return path;
                }
                catch (Exception) { return path; }
                path = Path.Combine(Folder, name.Trim() + (mode == Mode.Multiplayer ? " (multiplayer)" : " (single player)") + (k > 0 ? " " + (k + 1) : "") + ".ddsave");
            }
            return path;
        }

        static string PathFor(string name)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            return Path.Combine(Folder, name.Trim() + ".ddsave");
        }

        public static List<Info> List(Mode mode)
        {
            var list = new List<Info>();
            if (!Directory.Exists(Folder)) return list;
            foreach (var f in Directory.GetFiles(Folder, "*.ddsave"))
            {
                try
                {
                    using var r = new BinaryReader(File.OpenRead(f));
                    var info = ReadHeader(r, f);
                    if (info != null && info.mode == mode) list.Add(info);
                }
                catch (Exception e) { Debug.LogWarning($"Unreadable save {f}: {e.Message}"); }
            }
            list.Sort((a, b) => b.saved.CompareTo(a.saved));
            return list;
        }

        static Info ReadHeader(BinaryReader r, string path)
        {
            if (r.ReadInt32() != Magic) return null;
            int ver = r.ReadInt32();
            if (ver > Version) return null;
            return new Info { path = path, version = ver, mode = (Mode)r.ReadByte(), name = r.ReadString(), saved = new DateTime(r.ReadInt64()), money = r.ReadSingle() };
        }

        public static void Delete(Info i) { try { File.Delete(i.path); if (File.Exists(i.path + ".bak")) File.Delete(i.path + ".bak"); } catch (Exception e) { Debug.LogWarning(e.Message); } }

        // ------------------------------------------------------------------ save

        // (Dec 2 2026, "fix the 1 second freeze too": every autosave was 0.7 to 1 s in one frame, most of it squeezing the dug ground's
        // squares small and writing the file) an autosave gathers what's to be saved in the frame and leaves the squeezing and the
        // file to another core. The file's the same either way. Anything that reads or writes saves waits for one still being written.
        class Later { public long at; public byte[] raw; public int len; }
        static List<Later> later;
        static System.Threading.Tasks.Task pending;
        /// <summary>(tests, the log) the last save: ms gathered in the frame, ms squeezing and writing (alongside or not), bytes.</summary>
        public static double LastGatherMs, LastWriteMs; public static long LastBytes;

        /// <summary>A block of the save squeezed small: its packed length, then the packed bytes. `raw` mustn't be changed afterwards.</summary>
        public static void WritePacked(BinaryWriter w, byte[] raw, int len)
        {
            if (later != null) { w.Flush(); later.Add(new Later { at = w.BaseStream.Position, raw = raw, len = len }); return; }
            var packed = Pack(raw, len);
            w.Write((int)packed.Length); w.Write(packed.GetBuffer(), 0, (int)packed.Length);
        }

        static MemoryStream Pack(byte[] raw, int len)
        {
            var packed = new MemoryStream();
            using (var z = new DeflateStream(packed, System.IO.Compression.CompressionLevel.Optimal, true)) z.Write(raw, 0, len);
            return packed;
        }

        /// <summary>Wait for a save still being written alongside (before saves are read, written, listed or the game closes).</summary>
        public static void WaitForWrite()
        {
            var p = pending; pending = null;
            if (p == null) return;
            try { p.Wait(); } catch (Exception e) { Debug.LogException(e); }
        }

        /// <summary>The gathered save, its blocks squeezed in where they go, written to the file and swapped in whole.</summary>
        static void Finish(byte[] main, int mainLen, List<Later> blocks, string path)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            string tmp = path + ".tmp";
            long bytes;
            using (var f = File.Create(tmp))
            {
                int from = 0;
                var four = new byte[4];
                if (blocks != null)
                    foreach (var b in blocks)
                    {
                        f.Write(main, from, (int)b.at - from); from = (int)b.at;
                        var packed = Pack(b.raw, b.len);
                        int n = (int)packed.Length;
                        four[0] = (byte)n; four[1] = (byte)(n >> 8); four[2] = (byte)(n >> 16); four[3] = (byte)(n >> 24);
                        f.Write(four, 0, 4); f.Write(packed.GetBuffer(), 0, n);
                    }
                f.Write(main, from, mainLen - from);
                bytes = f.Length;
            }
            // swap the new file in whole: the old one is kept as .bak (and is never gone before the new one is there)
            if (File.Exists(path))
            {
                try { File.Replace(tmp, path, path + ".bak", true); }
                catch (Exception) { File.Copy(path, path + ".bak", true); File.Copy(tmp, path, true); File.Delete(tmp); }
            }
            else File.Move(tmp, path);
            LastWriteMs = sw.Elapsed.TotalMilliseconds; LastBytes = bytes;
        }

        /// <summary>Write the world to the save called `name`. Returns null, or what went wrong. `alongside`: what's to be saved is
        /// gathered now, and squeezed and written on another core (an autosave while playing); what goes wrong there goes to the log.</summary>
        // what the gathering was spent on, for the log (the parts over 5 ms)
        static readonly System.Text.StringBuilder laps = new();
        static double lapAt; static System.Diagnostics.Stopwatch lapGather;
        public static string LastParts => laps.ToString();
        static void Lap(string what)
        {
            double now = lapGather.Elapsed.TotalMilliseconds, ms = now - lapAt; lapAt = now;
            if (ms > 5.0) laps.Append(laps.Length > 0 ? ", " : "").Append(what).Append(' ').Append(ms.ToString("0")).Append(" ms");
        }

        public static string Save(string name, Mode mode, bool alongside = false)
        {
            if (string.IsNullOrWhiteSpace(name)) return "Give the world a name";
            WaitForWrite();
            try
            {
                var gather = System.Diagnostics.Stopwatch.StartNew();
                Directory.CreateDirectory(Folder);
                string path = PathFor(name);
                // (Dec 10 2026) a single player world and a multiplayer one with the same name had the one file between them: saving
                // either put the other aside in the .bak, out of both lists (the user's multiplayer "My claim" was found only in the .bak,
                // next to an old single player "My claim"). The other kind keeps its file; this one gets its own
                path = PathForMode(name, mode, path);
                var mainStream = new MemoryStream(1 << 20);
                later = alongside ? new List<Later>() : null;
                using (var w = new BinaryWriter(mainStream, System.Text.Encoding.UTF8, true))
                {
                    var eco = Economy.Instance;
                    w.Write(Magic); w.Write(Version); w.Write((byte)mode); w.Write(name.Trim()); w.Write(DateTime.Now.Ticks);
                    w.Write(eco != null ? eco.Money : 0f);
                    w.Write(eco != null ? eco.GoldGrams : 0f);
                    lapAt = gather.Elapsed.TotalMilliseconds; lapGather = gather; laps.Clear();
                    FPSBase.World.WorldGen.Current.Write(w);
                    WritePlayer(w);
                    FPSBase.Grains.GrainSim.I?.SettleLoose(); Lap("grains settled"); // (grain dirt: loose grains are ground again first, or the save would miss them)
                    WriteGround(w); Lap("the claim's ground");
                    WriteMachines(w); Lap("machines");
                    WritePiles(w); Lap("piles");
                    WritePlants(w); Lap("plants");
                    WriteTown(w); Lap("town jobs");
                    WriteBlocks(w); Lap("blocks");
                    WriteSites(w); Lap("dig sites");
                    WritePoses(w); Lap("poses");
                    WriteTrees(w); Lap("trees");
                    WriteGauges(w); Lap("gauges");
                    WriteLots(w); Lap("lots");
                    FPSBase.World.CountryGround.Write(w); Lap("country ground"); // (the worked country dig ground)
                    FPSBase.World.RiverWater.Write(w); Lap("water"); // (water left changed: a river dammed, a ditch filled)
                    WritePoles(w); Lap("poles"); // (the line truck's poles)
                    WriteCountryRocks(w); Lap("rocks"); // (the country's rocks that have been moved, loosened or taken)
                    WriteDrivers(w); Lap("drivers"); // (the drivers hired for the dump trucks)
                    FPSBase.Vehicles.LooseBucket.SaveWrite(w); Lap("buckets"); // (excavator buckets lying off their machines; older saves end before it)
                    FPSBase.World.Blast.SaveWrite(w); Lap("blasts"); // (Dec 10 2026: where charges went off, their rocks, the charges you carry; older saves end before it)
                }
                var blocks = later; later = null;
                byte[] main = mainStream.GetBuffer(); int mainLen = (int)mainStream.Length;
                LastGatherMs = gather.Elapsed.TotalMilliseconds;
                if (alongside)
                {
                    string shown = name.Trim();
                    pending = System.Threading.Tasks.Task.Run(() =>
                    {
                        try { Finish(main, mainLen, blocks, path); }
                        catch (Exception e) { Debug.LogWarning($"[Save] couldn't write \"{shown}\": {e.Message}"); }
                    });
                }
                else Finish(main, mainLen, blocks, path);
                CurrentName = name.Trim(); CurrentMode = mode;
                return null;
            }
            catch (Exception e) { later = null; Debug.LogException(e); return e.Message; }
        }

        static void WritePlayer(BinaryWriter w)
        {
            Vector3 p = Vector3.zero; float yaw = 0f; bool have = false;
            var ui = GameUI.Instance;
            if (ui != null && ui.ActiveVehicle is VehicleBase av)
            {
                // sitting in a machine: you start next to it
                p = av.exitPoint != null ? av.exitPoint.position : av.transform.position - av.transform.right * 3f;
                yaw = av.transform.eulerAngles.y; have = true;
            }
            else if (ui != null && ui.player != null) { p = ui.player.transform.position; yaw = ui.player.transform.eulerAngles.y; have = true; }
            w.Write(have); V3(w, p); w.Write(yaw);
        }

        static void WriteGround(BinaryWriter w) => WriteGround(w, DigSite.Instance);

        static void WriteGround(BinaryWriter w, DigSite site)
        {
            var cells = site != null ? site.TakeChangedCells(true) : new List<int>();
            w.Write(-1); w.Write(site != null ? site.Res : 0); // (how many squares a side the cells are on)
            byte[] raw = null;
            int len = site != null ? site.WriteCells(cells, ref raw) : 0;
            w.Write(cells.Count); WritePacked(w, raw ?? new byte[0], len);
        }

        /// <summary>The machines that go in the save, in the order they're written.</summary>
        static List<VehicleBase> SavedMachines()
        {
            Net.NetSession.AssignSceneIds();
            var machines = new List<VehicleBase>();
            foreach (var v in VehicleBase.All)
                if (v != null && (v.GetComponent<BoughtFrom>() != null || (v.NetId > 0 && v.NetId < Net.NetSession.SpawnIdBase))) machines.Add(v);
            return machines;
        }

        static void WriteMachines(BinaryWriter w)
        {
            var machines = SavedMachines();
            w.Write(machines.Count);
            foreach (var v in machines)
            {
                var bf = v.GetComponent<BoughtFrom>();
                w.Write(bf == null);
                w.Write(bf == null ? v.NetId : bf.listing);
                w.Write(v.name);
                V3(w, v.transform.position); Q(w, v.transform.rotation);
                w.Write(v.fuel);
                var tanks = v.GetComponentsInChildren<FuelTank>(true);
                w.Write(tanks.Length);
                foreach (var t in tanks) w.Write(t.liters);
                if (v is WaterTruck wt)
                {
                    w.Write((byte)5); // 5 = the water in the tank
                    w.Write(wt.Water);
                }
                else if (v is LineTruck lt)
                {
                    w.Write((byte)6); // 6 = the poles on the rack
                    w.Write(lt.Stock);
                }
                else if (v is MixerTruck mx)
                {
                    w.Write((byte)4); // 4 = concrete in the drum and its age
                    w.Write(mx.Concrete); w.Write(mx.Age);
                }
                else if (v is DumpPickup pk)
                {
                    w.Write((byte)3); // 3 = tidy tank, gooseneck ball, bed load (1 = older saves: no ball)
                    w.Write(pk.TidyTankFitted);
                    w.Write(pk.GooseneckFitted);
                    NetIO.Write(w, pk.load);
                }
                else if (v is SemiTruck semi && Trailer.OwnLowboy(semi) is Trailer low)
                {
                    w.Write((byte)2);
                    w.Write((byte)(!low.NeckOn ? 1 : low.Hitched == null ? 2 : 0)); // 0 hitched, 1 neck off, 2 unhitched
                    V3(w, low.transform.position); Q(w, low.transform.rotation);
                }
                else w.Write((byte)0);
            }
            // trailers bought on their own (fuel bowsers)
            var trailers = new List<Trailer>();
            foreach (var t in Trailer.All) if (t != null && t.GetComponent<BoughtFrom>() != null) trailers.Add(t);
            w.Write(trailers.Count);
            foreach (var t in trailers)
            {
                w.Write(t.GetComponent<BoughtFrom>().listing);
                V3(w, t.transform.position); Q(w, t.transform.rotation);
                w.Write(t.Tank != null ? t.Tank.liters : 0f);
                w.Write(t.Hitched != null && t.Hitched.Vehicle != null ? machines.IndexOf(t.Hitched.Vehicle) : -1);
            }
        }

        static void WritePiles(BinaryWriter w)
        {
            var piles = new List<DirtPile>();
            foreach (var p in DirtPile.All) if (p != null && !p.load.IsEmpty) piles.Add(p);
            w.Write(piles.Count);
            foreach (var p in piles) { V3(w, p.transform.position); NetIO.Write(w, p.load); }
        }

        const int PlantsTag = 0x504C4E54; // "PLNT": the wash plants (upgrades, hopper, sluice gold, fuel). Older saves end before it.

        static void WritePlants(BinaryWriter w)
        {
            var plants = Net.NetSession.Plants();
            w.Write(PlantsTag); w.Write(plants.Count);
            foreach (var p in plants)
            {
                var ms = new MemoryStream(); p.NetWrite(new BinaryWriter(ms));
                w.Write((int)ms.Length); w.Write(ms.GetBuffer(), 0, (int)ms.Length);
            }
        }

        const int TownTag = 0x544F574E; // "TOWN": the other grounds (the city's yards) and the customer jobs. Older saves end before it.

        static void WriteTown(BinaryWriter w)
        {
            var sites = DigSite.Ordered();
            w.Write(TownTag); w.Write(sites.Count - 1);
            for (int i = 1; i < sites.Count; i++) WriteGround(w, sites[i]);
            Lap("town ground");
            var ms = new MemoryStream();
            FPSBase.City.Jobs.Instance?.Write(new BinaryWriter(ms));
            w.Write((int)ms.Length); w.Write(ms.GetBuffer(), 0, (int)ms.Length);
        }

        const int BlockTag = 0x424C4B53; // "BLKS": the concrete blocks (where each is, and whether it's chained down)
        const int BlockTag2 = 0x424C4B32; // "BLK2": the same, and whether each is set down (pinned where it stands)
        const int BlockTag3 = 0x424C4B33; // "BLK3": the same, and whether it was put in its place on purpose (snapped / land level: locked)

        static void WriteBlocks(BinaryWriter w)
        {
            var list = new List<FPSBase.City.ConcreteBlock>();
            foreach (var b in FPSBase.City.ConcreteBlock.All) if (b != null) list.Add(b);
            w.Write(BlockTag3); w.Write(list.Count);
            foreach (var b in list)
            {
                w.Write((byte)b.kind);
                var t = b.transform;
                w.Write(t.position.x); w.Write(t.position.y); w.Write(t.position.z);
                w.Write(t.rotation.x); w.Write(t.rotation.y); w.Write(t.rotation.z); w.Write(t.rotation.w);
                w.Write(b.ChainedTo != null);
                w.Write((byte)((b.Pinned ? 1 : 0) | (b.Locked ? 2 : 0)));
            }
        }

        static List<(int kind, Vector3 p, Quaternion q, bool chained, bool pinned, bool locked)> ReadBlocks(BinaryReader r)
        {
            var list = new List<(int, Vector3, Quaternion, bool, bool, bool)>();
            if (r.BaseStream.Length - r.BaseStream.Position < 8) return list;
            long at = r.BaseStream.Position;
            int tag = r.ReadInt32();
            if (tag != BlockTag && tag != BlockTag2 && tag != BlockTag3) { r.BaseStream.Position = at; return list; }
            int n = r.ReadInt32();
            for (int i = 0; i < n; i++)
            {
                int k = r.ReadByte(); var p = RV3(r); var q = RQ(r); bool c = r.ReadBoolean();
                // (older saves didn't say: an upright block that isn't chained down was set down)
                // (older saves didn't say whether it was locked: one set down was, as it was then)
                bool pin, locked;
                if (tag == BlockTag3) { int f = r.ReadByte(); pin = (f & 1) != 0; locked = (f & 2) != 0; }
                else { pin = tag == BlockTag2 ? r.ReadBoolean() : !c && Vector3.Dot(q * Vector3.up, Vector3.up) > 0.96f; locked = pin; }
                list.Add((k, p, q, c, pin, locked));
            }
            return list;
        }

        const int PoseTag = 0x504F5345; // "POSE": where each machine's arms / blade / box were. Older saves end before it.

        static void WritePoses(BinaryWriter w)
        {
            var machines = SavedMachines();
            w.Write(PoseTag); w.Write(machines.Count);
            foreach (var v in machines)
            {
                var p = v.SavePose();
                w.Write(p != null ? p.Length : 0);
                if (p != null) foreach (float f in p) w.Write(f);
            }
        }

        static List<float[]> ReadPoses(BinaryReader r)
        {
            var list = new List<float[]>();
            if (r.BaseStream.Length - r.BaseStream.Position < 8) return list;
            long at = r.BaseStream.Position;
            if (r.ReadInt32() != PoseTag) { r.BaseStream.Position = at; return list; }
            int n = r.ReadInt32();
            for (int i = 0; i < n; i++)
            {
                int m = r.ReadInt32();
                float[] p = m > 0 ? new float[m] : null;
                for (int j = 0; j < m; j++) p[j] = r.ReadSingle();
                list.Add(p);
            }
            return list;
        }

        const int TreesTag = 0x54524545; // "TREE": the trees knocked down, where they lie. Older saves end before it (every tree stands).

        static void WriteTrees(BinaryWriter w)
        {
            var ms = new MemoryStream();
            FPSBase.World.KnockTree.Write(new BinaryWriter(ms));
            w.Write(TreesTag); w.Write((int)ms.Length); w.Write(ms.GetBuffer(), 0, (int)ms.Length);
        }

        static void ReadTrees(BinaryReader r)
        {
            long at = r.BaseStream.Position;
            if (r.BaseStream.Length - at < 8 || r.ReadInt32() != TreesTag) { r.BaseStream.Position = at; FPSBase.World.KnockTree.ResetAll(); return; }
            int len = r.ReadInt32();
            FPSBase.World.KnockTree.Read(new BinaryReader(new MemoryStream(r.ReadBytes(len))));
        }

        const int GaugesTag = 0x47415547; // "GAUG": each machine's hour meter and how warm it was. Older saves end before it (the machines start cold, hours as new).

        static void WriteGauges(BinaryWriter w)
        {
            var machines = SavedMachines();
            w.Write(GaugesTag); w.Write(machines.Count);
            foreach (var v in machines) { var g = v.Gauges; w.Write(g.hours); w.Write(g.coolant); w.Write(g.oil); w.Write(g.hyd); }
        }

        static void ReadGauges(BinaryReader r, List<VehicleBase> machines)
        {
            long at = r.BaseStream.Position;
            if (r.BaseStream.Length - at < 8 || r.ReadInt32() != GaugesTag) { r.BaseStream.Position = at; return; }
            int n = r.ReadInt32();
            for (int i = 0; i < n; i++)
            {
                double h = r.ReadDouble(); float c = r.ReadSingle(), o = r.ReadSingle(), y = r.ReadSingle();
                if (i < machines.Count && machines[i] != null) machines[i].LoadGauges(h, c, o, y);
            }
        }

        const int LotsTag = 0x4C4F5453; // "LOTS": the land for sale on a generated map, who owns it, the roads on it

        static void WriteLots(BinaryWriter w)
        {
            var m = FPSBase.World.PropertyMarket.Instance;
            if (m == null || m.Lots.Count == 0) return;
            w.Write(LotsTag);
            m.Write(w);
        }

        static void ReadLots(BinaryReader r)
        {
            long at = r.BaseStream.Position;
            if (r.BaseStream.Length - at < 8 || r.ReadInt32() != LotsTag) { r.BaseStream.Position = at; return; }
            var m = FPSBase.World.PropertyMarket.Instance;
            if (m != null) m.Read(r);
        }

        const int PolesTag = 0x504F4C45; // "POLE": the power poles the line truck's set. Older saves end before it (none).

        static void WritePoles(BinaryWriter w)
        {
            if (FPSBase.World.PowerLine.Poles.Count == 0) return;
            w.Write(PolesTag);
            FPSBase.World.PowerLine.Write(w);
        }

        static void ReadPoles(BinaryReader r)
        {
            long at = r.BaseStream.Position;
            if (r.BaseStream.Length - at < 8 || r.ReadInt32() != PolesTag) { r.BaseStream.Position = at; FPSBase.World.PowerLine.Clear(); return; }
            FPSBase.World.PowerLine.Read(r);
        }

        const int CountryRocksTag = 0x43524F4B; // "CROK" (Dec 2026): where the country's rocks were moved to. Older saves end before it (none moved).

        static void WriteCountryRocks(BinaryWriter w)
        {
            w.Write(CountryRocksTag);
            FPSBase.World.CountryNature.Write(w);
        }

        static void ReadCountryRocks(BinaryReader r)
        {
            long at = r.BaseStream.Position;
            if (r.BaseStream.Length - at < 8 || r.ReadInt32() != CountryRocksTag) { r.BaseStream.Position = at; FPSBase.World.CountryNature.ClearBook(); return; }
            FPSBase.World.CountryNature.Read(r);
        }

        const int DriversTag = 0x44525652; // "DRVR" (Dec 2026): the hired drivers (which truck, their orders, where they dump and park). Older saves end before it (none), and so does one with no drivers.

        static void WriteDrivers(BinaryWriter w)
        {
            var ms = new MemoryStream();
            if (FPSBase.City.HiredDriver.Write(new BinaryWriter(ms), SavedMachines()) == 0) return;
            w.Write(DriversTag); w.Write((int)ms.Length); w.Write(ms.GetBuffer(), 0, (int)ms.Length);
        }

        static void ReadDrivers(BinaryReader r, List<VehicleBase> machines)
        {
            FPSBase.City.HiredDriver.ClearAll(); // (the drivers in the scene belong to the world being left)
            long at = r.BaseStream.Position;
            if (r.BaseStream.Length - at < 8 || r.ReadInt32() != DriversTag) { r.BaseStream.Position = at; return; }
            var bytes = r.ReadBytes(r.ReadInt32());
            FPSBase.City.HiredDriver.Read(new BinaryReader(new MemoryStream(bytes)), machines);
        }

        const int SitesTag = 0x53495445; // "SITE": the houses being built (which plan, where, the pad height, the stage). Older saves end before it.

        static void WriteSites(BinaryWriter w)
        {
            var ms = new MemoryStream();
            FPSBase.City.Construction.Instance?.Write(new BinaryWriter(ms));
            w.Write(SitesTag); w.Write((int)ms.Length); w.Write(ms.GetBuffer(), 0, (int)ms.Length);
        }

        static void ReadSites(BinaryReader r)
        {
            if (r.BaseStream.Length - r.BaseStream.Position < 8) return;
            long at = r.BaseStream.Position;
            if (r.ReadInt32() != SitesTag) { r.BaseStream.Position = at; return; }
            var bytes = r.ReadBytes(r.ReadInt32());
            if (bytes.Length > 0) FPSBase.City.Construction.Instance?.Read(new BinaryReader(new MemoryStream(bytes)));
        }

        static void ReadTown(BinaryReader r, int version)
        {
            if (r.BaseStream.Length - r.BaseStream.Position < 8) return;
            long at = r.BaseStream.Position;
            if (r.ReadInt32() != TownTag) { r.BaseStream.Position = at; return; }
            var sites = DigSite.Ordered();
            int n = r.ReadInt32();
            for (int i = 1; i <= n; i++)
            {
                var s = i < sites.Count ? sites[i] : null;
                ReadGround(r, s);
                if (version < 2 && s != null) s.RebaseOldTownGround();
            }
            var bytes = r.ReadBytes(r.ReadInt32());
            if (bytes.Length > 0) FPSBase.City.Jobs.Instance?.Read(new BinaryReader(new MemoryStream(bytes)));
        }

        static void ReadPlants(BinaryReader r)
        {
            if (r.BaseStream.Length - r.BaseStream.Position < 8 || r.ReadInt32() != PlantsTag) return;
            var plants = Net.NetSession.Plants();
            int n = r.ReadInt32();
            for (int i = 0; i < n; i++)
            {
                var bytes = r.ReadBytes(r.ReadInt32());
                if (i < plants.Count) plants[i].NetRead(new BinaryReader(new MemoryStream(bytes)));
            }
        }

        // ------------------------------------------------------------------ load

        /// <summary>
        /// Put a saved world into the running scene (best on a freshly started one: the main menu always is).
        /// Bought machines already in the scene are replaced by the saved ones. `done` gets null, or what went wrong.
        /// </summary>
        public static IEnumerator Load(string path, Action<string> done)
        {
            byte[] data;
            WaitForWrite();
            try { data = File.ReadAllBytes(path); }
            catch (Exception e) { done?.Invoke(e.Message); yield break; }
            var r = new BinaryReader(new MemoryStream(data));
            Info info;
            float money, gold, yaw; bool havePlayer; Vector3 playerAt;
            try
            {
                info = ReadHeader(r, path);
                if (info == null) { done?.Invoke("Not a save from this game (or from a newer version)"); yield break; }
                money = info.money; gold = r.ReadSingle();
            }
            catch (Exception e) { done?.Invoke("The save is damaged: " + e.Message); yield break; }
            // (Dec 2026, "it just freezes for like 10 seconds then loads the loading screen") the land, then the ground, then the
            // machines, each said on the loading screen before it's begun, with a frame drawn between: they ran in one go on the click
            LoadCurtain.Step("Building the land", 0.03f); yield return null;
            // (the land first: everything stands on it. Made a step a frame, the loading bar going with it)
            if (info.version >= 4)
            {
                FPSBase.World.MapSettings map;
                try { map = FPSBase.World.MapSettings.Read(r, info.version >= 5); }
                catch (Exception e) { done?.Invoke("The save is damaged: " + e.Message); yield break; }
                string mapErr = null;
                yield return LoadCurtain.Track(FPSBase.World.WorldGen.GenerateSteps(map), 0.03f, 0.62f, () => FPSBase.World.WorldGen.Doing, e => { Debug.LogException(e); mapErr = e.Message; });
                if (mapErr != null) { done?.Invoke("The save is damaged: " + mapErr); yield break; }
            }
            try
            {
                havePlayer = r.ReadBoolean(); playerAt = RV3(r); yaw = r.ReadSingle();
            }
            catch (Exception e) { done?.Invoke("The save is damaged: " + e.Message); yield break; }
            LoadCurtain.Step("Putting the ground back as you left it", 0.64f); yield return null;
            try
            {
                FPSBase.Grains.GrainSim.I?.ClearAll(); // (grain dirt in play belongs to the world being left: the saved ground has its own)
                ReadGround(r);
                FPSBase.Grains.GrainSim.I?.ForceRefresh();
            }
            catch (Exception e) { done?.Invoke("The save is damaged: " + e.Message); yield break; }
            LoadCurtain.Step("Parking the machines", 0.84f); yield return null;

            // clear out what was bought in this scene (and the lowboys that came with semis), and the piles
            foreach (var b in UnityEngine.Object.FindObjectsByType<BoughtFrom>(FindObjectsSortMode.None))
            {
                if (b.GetComponent<SemiTruck>() is SemiTruck s && Trailer.OwnLowboy(s) is Trailer lb) UnityEngine.Object.Destroy(lb.gameObject);
                UnityEngine.Object.Destroy(b.gameObject);
            }
            foreach (var p in new List<DirtPile>(DirtPile.All)) if (p != null) UnityEngine.Object.Destroy(p.gameObject);
            foreach (var b in new List<FPSBase.City.ConcreteBlock>(FPSBase.City.ConcreteBlock.All)) if (b != null) UnityEngine.Object.Destroy(b.gameObject);
            FPSBase.Vehicles.LooseBucket.ClearAll();
            yield return null;

            Net.NetSession.AssignSceneIds();
            var dealer = UnityEngine.Object.FindFirstObjectByType<VehicleDealer>();
            var machines = new List<VehicleBase>();
            var lowboys = new List<(SemiTruck semi, byte state, Vector3 p, Quaternion q)>();
            string error = null;
            List<(int kind, Vector3 p, Quaternion q, bool chained, bool pinned, bool locked)> blocks = null;
            try
            {
                int n = r.ReadInt32();
                for (int k = 0; k < n; k++)
                {
                    bool scene = r.ReadBoolean();
                    int id = r.ReadInt32();
                    string name = r.ReadString();
                    Vector3 p = RV3(r); Quaternion q = RQ(r);
                    float fuel = r.ReadSingle();
                    int nt = r.ReadInt32();
                    var liters = new float[nt];
                    for (int i = 0; i < nt; i++) liters[i] = r.ReadSingle();
                    byte extra = r.ReadByte();
                    bool tidy = false, goose = false; byte lowState = 0; MaterialLoad bed = default; Vector3 lp = default; Quaternion lq = Quaternion.identity;
                    if (extra == 1) { tidy = r.ReadBoolean(); bed = NetIO.ReadLoad(r); }
                    else if (extra == 3) { tidy = r.ReadBoolean(); goose = r.ReadBoolean(); bed = NetIO.ReadLoad(r); }
                    else if (extra == 2) { lowState = r.ReadByte(); lp = RV3(r); lq = RQ(r); }
                    float mixM3 = 0f, mixAge = 0f;
                    if (extra == 4) { mixM3 = r.ReadSingle(); mixAge = r.ReadSingle(); }
                    float waterM3 = extra == 5 ? r.ReadSingle() : 0f;
                    int rackPoles = extra == 6 ? r.ReadInt32() : -1;

                    VehicleBase v = null;
                    if (scene) { foreach (var x in VehicleBase.All) if (x.NetId == id) { v = x; break; } }
                    else if (dealer != null && id >= 0 && id < dealer.listings.Length && dealer.listings[id].prefab != null)
                    {
                        var go = UnityEngine.Object.Instantiate(dealer.listings[id].prefab, p, q);
                        go.name = name;
                        Net.NetSession.NotifySpawn(go, id);
                        v = go.GetComponent<VehicleBase>();
                    }
                    machines.Add(v);
                    if (v == null) continue;
                    Trailer.ReleaseCargo(v);
                    Pose(v.transform, p, q);
                    v.fuel = Mathf.Clamp(fuel, 0f, v.fuelCapacity);
                    var tanks = v.GetComponentsInChildren<FuelTank>(true);
                    for (int i = 0; i < tanks.Length && i < liters.Length; i++) tanks[i].liters = Mathf.Clamp(liters[i], 0f, tanks[i].capacity);
                    if (v is DumpPickup pk && (extra == 1 || extra == 3))
                    {
                        pk.load = default;
                        pk.SetTidyTank(tidy);
                        pk.SetGooseneck(goose);
                        if (!bed.IsEmpty) pk.Receive(bed);
                    }
                    if (v is MixerTruck mxr && extra == 4) mxr.SetConcrete(mixM3, mixAge);
                    if (v is WaterTruck wtr && extra == 5) wtr.SetWater(waterM3);
                    if (v is LineTruck ltr && extra == 6) ltr.SetStock(rackPoles);
                    if (v is SemiTruck semi && extra == 2) lowboys.Add((semi, lowState, lp, lq));
                }
            }
            catch (Exception e) { error = "The save is damaged: " + e.Message; }
            if (error != null) { done?.Invoke(error); yield break; }

            // trailers couple up on their first frame: then put the lowboys and the bowsers where they were
            yield return null; yield return null;
            try
            {
                foreach (var (semi, state, p, q) in lowboys)
                {
                    var low = Trailer.OwnLowboy(semi);
                    if (low == null) continue;
                    if (state == 1) low.DetachNeck();
                    else if (state == 2) low.Uncouple();
                    Pose(low.transform, p, q);
                }
                int nt = r.ReadInt32();
                for (int k = 0; k < nt; k++)
                {
                    int listing = r.ReadInt32();
                    Vector3 p = RV3(r); Quaternion q = RQ(r);
                    float liters = r.ReadSingle();
                    int hitchedTo = r.ReadInt32();
                    if (dealer == null || listing < 0 || listing >= dealer.listings.Length || dealer.listings[listing].prefab == null) continue;
                    var go = UnityEngine.Object.Instantiate(dealer.listings[listing].prefab, p, q);
                    Net.NetSession.NotifySpawn(go, listing);
                    var t = go.GetComponent<Trailer>();
                    if (t == null) continue;
                    if (t.Tank != null) t.Tank.liters = Mathf.Clamp(liters, 0f, t.Tank.capacity);
                    if (hitchedTo >= 0 && hitchedTo < machines.Count && machines[hitchedTo] != null)
                        foreach (var h in machines[hitchedTo].GetComponentsInChildren<Hitch>())
                            if (h.type == t.coupler && h.Attached == null) { t.PendingCouple = h; break; }
                }
                int np = r.ReadInt32();
                for (int k = 0; k < np; k++) { Vector3 p = RV3(r); var l = NetIO.ReadLoad(r); DirtPile.DropAt(p, l); }
                ReadPlants(r);
                ReadTown(r, info.version);
                blocks = ReadBlocks(r);
                ReadSites(r);
                // the arms / blades / boxes where they were left
                var poses = ReadPoses(r);
                for (int i = 0; i < poses.Count && i < machines.Count; i++) if (machines[i] != null && poses[i] != null) machines[i].LoadPose(poses[i]);
                ReadTrees(r);
                ReadGauges(r, machines);
                ReadLots(r);
                FPSBase.World.CountryGround.Read(r);
                FPSBase.World.RiverWater.Read(r);
                ReadPoles(r);
                ReadCountryRocks(r);
                ReadDrivers(r, machines);
                FPSBase.Vehicles.LooseBucket.SaveRead(r); // (excavator buckets lying off their machines)
                FPSBase.World.Blast.SaveRead(r); // (where charges went off, their rocks, the charges you carry)
            }
            catch (Exception e) { error = "The save is damaged: " + e.Message; }

            // the concrete blocks: put back where they were, still; the ones that were chained down, chained again
            if (blocks != null && blocks.Count > 0)
            {
                var placed = new List<(FPSBase.City.ConcreteBlock b, bool chained, bool pinned, bool locked)>();
                // (bottom ones first: a block on top holds its ground through the one under it)
                blocks.Sort((a, c) => a.p.y.CompareTo(c.p.y));
                foreach (var (kind, p, q, chained, pinned, locked) in blocks)
                {
                    var b = FPSBase.City.BlockYard.Spawn(kind, p, q);
                    if (b == null) continue;
                    b.Body.isKinematic = true;
                    placed.Add((b, chained, pinned, locked));
                }
                Physics.SyncTransforms();
                yield return null;
                Physics.SyncTransforms();
                foreach (var (b, chained, pinned, locked) in placed)
                {
                    if (b == null) continue;
                    b.Claim();
                    // set down: exactly where it was, locked in (not let loose for the physics to shift)
                    if (chained && b.CarrierBelow(out var deck)) b.ChainTo(deck, true);
                    else if (pinned) b.RestoreSetDown(locked);
                    else b.Body.isKinematic = false;
                }
            }

            var eco = Economy.Instance;
            if (eco != null) eco.SetState(money, gold);
            var ui = GameUI.Instance;
            if (havePlayer && ui != null && ui.player != null) ui.player.PlaceAt(playerAt + Vector3.up * 0.1f, yaw);
            Physics.SyncTransforms();
            CurrentName = info.name; CurrentMode = info.mode;
            done?.Invoke(error);
        }

        static void ReadGround(BinaryReader r) => ReadGround(r, DigSite.Instance);

        static void ReadGround(BinaryReader r, DigSite site)
        {
            int n = r.ReadInt32();
            // older saves are on the map's own squares (before the ground got finer)
            int fromRes = site != null ? (site.Res - 1) / site.Detail + 1 : 0;
            if (n == -1) { fromRes = r.ReadInt32(); n = r.ReadInt32(); }
            int len = r.ReadInt32();
            var packed = new MemoryStream(r.ReadBytes(len));
            var raw = new MemoryStream();
            using (var z = new DeflateStream(packed, CompressionMode.Decompress)) z.CopyTo(raw);
            raw.Position = 0;
            site?.ReadCells(new BinaryReader(raw), n, fromRes);
        }

        static void Pose(Transform t, Vector3 p, Quaternion q)
        {
            t.SetPositionAndRotation(p, q);
            var rb = t.GetComponent<Rigidbody>();
            if (rb != null)
            {
                rb.position = p; rb.rotation = q;
                if (!rb.isKinematic) { rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero; }
            }
            Physics.SyncTransforms();
        }

        static void V3(BinaryWriter w, Vector3 v) { w.Write(v.x); w.Write(v.y); w.Write(v.z); }
        static Vector3 RV3(BinaryReader r) => new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
        static void Q(BinaryWriter w, Quaternion q) { w.Write(q.x); w.Write(q.y); w.Write(q.z); w.Write(q.w); }
        static Quaternion RQ(BinaryReader r) => new Quaternion(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
    }
}
