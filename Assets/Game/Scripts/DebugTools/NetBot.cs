using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using FPSBase.Core;
using FPSBase.Mining;
using FPSBase.Net;
using FPSBase.Vehicles;
using UnityEngine;

namespace FPSBase.DebugTools
{
    /// <summary>
    /// A scripted player for testing multiplayer with two copies of the game on one PC (over the local test link):
    /// "-nettest host 27960 -netbot <folder>" on one, "-nettest join 27960 -netbot <folder>" on the other. Both run
    /// the same script; one player does something, the other checks that it shows up the same on their game.
    /// They take turns through little files in the folder, and each writes its results to host.txt / join.txt.
    /// </summary>
    public partial class NetBot : MonoBehaviour
    {
        string dir, role, other;
        bool host;
        int crew = 2;
        readonly StringBuilder log = new();
        int fails, passes;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-netbot");
            if (i < 0 || i + 1 >= args.Length || !NetSession.LanMode || FindFirstObjectByType<NetBot>() != null) return;
            var go = new GameObject("Net Bot");
            DontDestroyOnLoad(go);
            var b = go.AddComponent<NetBot>();
            b.dir = args[i + 1];
            b.role = NetSession.LanRole;
            if (i + 2 < args.Length && !args[i + 2].StartsWith("-")) b.role = args[i + 2];
            if (i + 3 < args.Length && int.TryParse(args[i + 3], out int c)) b.crew = c;
            b.host = b.role == "host";
            b.other = b.host ? "join" : "host";
        }

        void Start()
        {
            Application.runInBackground = true;
            AudioListener.volume = 0f;
            LoopTimer.Install();
            Directory.CreateDirectory(dir);
            StartCoroutine(Run());
        }

        // ------------------------------------------------------------------ taking turns, sharing numbers

        void Mark(string step) => File.WriteAllText(Path.Combine(dir, $"{role}.{step}"), DateTime.Now.ToString("O"));
        IEnumerator Wait(string step, float timeout = 90f)
        {
            string f = Path.Combine(dir, $"{other}.{step}");
            float t0 = Time.realtimeSinceStartup;
            while (!File.Exists(f))
            {
                if (Time.realtimeSinceStartup - t0 > timeout) { Fail($"waited too long for the other player ({step})"); yield break; }
                yield return null;
            }
        }
        /// <summary>Both players reach the same point.</summary>
        IEnumerator Sync(string step)
        {
            // (a friend's game makes the host's map a step a frame behind the joining screen since Dec 8: wait for it to finish)
            float t0 = Time.realtimeSinceStartup;
            while ((NetSession.JoinLoading || (step == "in" && Time.realtimeSinceStartup - t0 < 3f)) && Time.realtimeSinceStartup - t0 < 90f) yield return null; // ("in": the map may not have come yet)
            Mark(step); yield return Wait(step);
        }

        void Share(string key, string value) => File.WriteAllText(Path.Combine(dir, $"{role}.val.{key}"), value);
        string got;
        IEnumerator Get(string key, float timeout = 60f)
        {
            got = null;
            string f = Path.Combine(dir, $"{other}.val.{key}");
            float t0 = Time.realtimeSinceStartup;
            while (!File.Exists(f)) { if (Time.realtimeSinceStartup - t0 > timeout) { Fail($"never got {key}"); yield break; } yield return null; }
            for (int k = 0; k < 10 && string.IsNullOrEmpty(got); k++) { try { got = File.ReadAllText(f); } catch { } if (string.IsNullOrEmpty(got)) yield return null; }
        }
        static string F(float v) => v.ToString("R", CultureInfo.InvariantCulture);
        static float P(string s) => float.Parse(s, CultureInfo.InvariantCulture);
        static string V(Vector3 v) => $"{F(v.x)},{F(v.y)},{F(v.z)}";
        static Vector3 PV(string s) { var a = s.Split(','); return new Vector3(P(a[0]), P(a[1]), P(a[2])); }

        void Pass(string what) { passes++; log.AppendLine("PASS  " + what); Flush(); }
        void Fail(string what) { fails++; log.AppendLine("FAIL  " + what); Flush(); }
        void Info(string what) { log.AppendLine("INFO  " + what); Flush(); }
        void Flush() { try { File.WriteAllText(Path.Combine(dir, role + ".txt"), log.ToString()); } catch { } }
        void Check(bool ok, string what) { if (ok) Pass(what); else Fail(what); }

        /// <summary>Wait for something to come true (it has to cross the network first).</summary>
        IEnumerator Expect(Func<bool> cond, float seconds, string what, Func<string> detail = null)
        {
            float t0 = Time.realtimeSinceStartup;
            bool ok = false;
            while (Time.realtimeSinceStartup - t0 < seconds)
            {
                bool c = false;
                try { c = cond(); } catch { }
                if (c) { ok = true; break; }
                yield return null;
            }
            string d = "";
            if (detail != null) { try { d = "  [" + detail() + "]"; } catch (Exception e) { d = "  [" + e.Message + "]"; } }
            Check(ok, $"{what}{d}  ({Time.realtimeSinceStartup - t0:0.0} s)");
        }

        static IEnumerator Frames(int n) { for (int i = 0; i < n; i++) yield return null; }
        static IEnumerator Seconds(float s) { float t0 = Time.realtimeSinceStartup; while (Time.realtimeSinceStartup - t0 < s) yield return null; }

        static VehicleBase ById(int id) { foreach (var v in VehicleBase.All) if (v != null && v.NetId == id) return v; return null; }
        static Trailer TrailerById(int id) { foreach (var t in Trailer.All) if (t != null && t.NetId == id) return t; return null; }
        static int Listing(VehicleDealer d, string name) { for (int i = 0; i < d.listings.Length; i++) if (d.listings[i].name.Contains(name)) return i; return -1; }
        VehicleBase Newest(System.Type type)
        {
            VehicleBase best = null;
            foreach (var v in VehicleBase.All) if (v != null && type.IsInstanceOfType(v) && v.NetId >= NetSession.SpawnIdBase && !v.NetRemote) best = v;
            return best;
        }

        /// <summary>The joints' angles (boom, stick, bucket, swing, blade, box): the same on both games when synced.</summary>
        static List<float> Joints(VehicleBase v)
        {
            var l = new List<float>();
            foreach (var t in v.GetComponentsInChildren<Transform>(true))
            {
                string n = t.name;
                if (!(n.Contains("Pivot") || n.Contains("Upper") || n.Contains("Hinge") || n.Contains("Circle"))) continue;
                var e = t.localEulerAngles; l.Add(e.x); l.Add(e.y); l.Add(e.z);
            }
            return l;
        }
        static float JointDiff(List<float> a, List<float> b)
        {
            if (a.Count != b.Count) return 999f;
            float w = 0f; for (int i = 0; i < a.Count; i++) w = Mathf.Max(w, Mathf.Abs(Mathf.DeltaAngle(a[i], b[i]))); return w;
        }
        static string JS(List<float> l) { var sb = new StringBuilder(); foreach (var f in l) sb.Append(F(f)).Append(';'); return sb.ToString(); }
        static List<float> PJ(string s) { var l = new List<float>(); foreach (var p in s.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries)) l.Add(P(p)); return l; }

        PlayerInteractor Me => FindFirstObjectByType<PlayerInteractor>(FindObjectsInactive.Include);

        // ------------------------------------------------------------------ the script

        IEnumerator Run()
        {
            Info($"{role} starting (frame {Time.frameCount}), {crew} players, connection: {LanLink.SimInfo}");
            if (Environment.GetEnvironmentVariable("NETBOT_SCRIPT") == "joinperf") { yield return NetBotJoin.Run(role, dir, crew); yield break; } // (a friend's join timed: NetBotJoin.cs)
            if (Environment.GetEnvironmentVariable("NETBOT_SCRIPT") == "vrperf") { yield return VrPerf.RunNet(role, dir, crew); yield break; }
            if (Environment.GetEnvironmentVariable("NETBOT_SCRIPT") == "fleetnet") { yield return VrPerf.RunFleetNet(role, dir, crew); yield break; } // (a player's own world hosted, timed: VrPerf.FleetNet.cs)
            if (Environment.GetEnvironmentVariable("NETBOT_SCRIPT") == "trio") { yield return TrioScript(); yield break; } // (three players: NetBotTrio.cs)
            if (role == "join2") { yield return Observer(); yield break; }
            yield return Frames(120);
            var net = NetSession.Instance;
            var site = DigSite.Instance;
            var dealer = FindFirstObjectByType<VehicleDealer>();
            var jobs = FPSBase.City.Jobs.Instance;
            var eco = Economy.Instance;
            if (net == null || site == null || dealer == null || jobs == null || eco == null) { Fail("the world is there (net, ground, dealer, jobs, money)"); yield return End(); yield break; }
            DigSite town = null; foreach (var g in DigSite.All) if (g != site && !g.countryTile) town = g;
            // (a friend leaving goes back to the main menu: a fresh world, so everything is found again)
            void Refresh()
            {
                site = DigSite.Instance; dealer = FindFirstObjectByType<VehicleDealer>(); jobs = FPSBase.City.Jobs.Instance; eco = Economy.Instance;
                town = null; foreach (var g in DigSite.All) if (g != site && !g.countryTile) town = g;
            }

            if (Environment.GetEnvironmentVariable("NETBOT_SCRIPT") == "country") { yield return Country(); yield break; }
            if (Environment.GetEnvironmentVariable("NETBOT_SCRIPT") == "grains") { yield return GrainsScript(); yield break; }
            if (Environment.GetEnvironmentVariable("NETBOT_SCRIPT") == "grainbed") { yield return GrainBedScript(); yield break; }
            if (Environment.GetEnvironmentVariable("NETBOT_SCRIPT") == "pile") { yield return PileScript(); yield break; }
            if (Environment.GetEnvironmentVariable("NETBOT_SCRIPT") == "tow") { yield return TowScript(); yield break; }
            if (Environment.GetEnvironmentVariable("NETBOT_SCRIPT") == "boat") { yield return BoatScript(); yield break; } // (the jetboat: NetBotBoat.cs)
            if (Environment.GetEnvironmentVariable("NETBOT_SCRIPT") == "seats") { yield return SeatsScript(); yield break; } // (two seats in the trucks: NetBotSeats.cs)
            if (Environment.GetEnvironmentVariable("NETBOT_SCRIPT") == "blast") { yield return BlastScript(); yield break; } // (sticky charges: NetBotBlast.cs)
            MakePad();
            // ---------------- before anyone joins: the host has been playing a while
            Vector3 p1 = new Vector3(40f, 0f, -170f);
            int pickupL = Listing(dealer, "GMT400"), exL = Listing(dealer, "20 t"), truckL = Listing(dealer, "Dump Truck 10 t"), tiltL = Listing(dealer, "Tilt-Deck"), skidL = Listing(dealer, "Skid");
            if (exL < 0) exL = Listing(dealer, "Excavator");
            Info($"listings: pickup {pickupL}, excavator {exL}, dump truck {truckL}, tilt trailer {tiltL}, skid {skidL}");
            if (host)
            {
                // dig a lot (the friend joining gets all of it)
                for (int i = 0; i < 400; i++)
                {
                    Vector3 q = p1 + new Vector3((i % 20) * 0.7f, 0f, (i / 20) * 0.7f);
                    DigSite.DigAnywhere(new Vector3(q.x, site.SurfaceY(q) - 0.6f, q.z), 0.6f, 2f);
                }
                site.Flush(99999);
                Share("p1", F(site.SurfaceY(p1 + new Vector3(5f, 0f, 5f))));
                dealer.DevDeliver(pickupL); yield return Frames(5);
                var pk = Newest(typeof(DumpPickup)); Share("pickup", pk != null ? pk.NetId.ToString() : "0");
                dealer.DevDeliver(exL); yield return Frames(5);
                var ex = Newest(typeof(MiniExcavator)); Share("ex", ex != null ? ex.NetId.ToString() : "0");
                var j0 = jobs.NewRequest(FPSBase.City.House.All[3], FPSBase.City.JobKind.Driveway);
                Share("job0", j0 != null ? j0.id.ToString() : "0");
                net.Host();
                yield return Expect(() => NetSession.InSession && net.IsHost, 5f, "the host's game is up");
                Mark("hosted");
            }
            else
            {
                yield return Wait("hosted");
                net.JoinLan();
                yield return Expect(() => NetSession.InSession && !net.IsHost, 20f, "joined the host's game");
            }
            yield return Sync("in");
            if (crew > 2) yield return Wait2("in");
            yield return Expect(() => net.CrewSize == crew, 15f, $"all {crew} players are in the game", () => $"crew {net.CrewSize}");
            yield return Expect(() => new List<(string, Vector3, float)>(net.OtherPlayers()).Count == crew - 1, 10f, "you see the other players", () => $"{new List<(string, Vector3, float)>(net.OtherPlayers()).Count} others");
            yield return Expect(() => GameUI.Instance != null && !GameUI.Instance.InMainMenu, 10f, "the main menu closed into the world");

            // ---------------- what a friend gets when they join
            if (!host)
            {
                yield return Get("p1"); float hp1 = got != null ? P(got) : 0f;
                yield return Expect(() => Mathf.Abs(site.SurfaceY(p1 + new Vector3(5f, 0f, 5f)) - hp1) < 0.05f, 20f, "the ground the host dug before you joined is dug on your game",
                    () => $"{site.SurfaceY(p1 + new Vector3(5f, 0f, 5f)):0.00} vs host {hp1:0.00}");
                yield return Get("pickup"); int pid = int.Parse(got ?? "0");
                yield return Get("ex"); int eid = int.Parse(got ?? "0");
                yield return Expect(() => ById(pid) != null && ById(pid).NetRemote && ById(eid) != null && ById(eid).NetRemote, 10f, "the machines the host bought before you joined are there (run by the host)");
                yield return Get("job0"); int jid = int.Parse(got ?? "0");
                yield return Expect(() => jobs.ById(jid) != null && jobs.ById(jid).state == FPSBase.City.JobState.Offered, 10f, "the host's customers' texts are on your phone");
            }
            yield return Sync("joined-checked");

            // ---------------- walking about
            {
                Vector3 spot = host ? new Vector3(20f, 0f, -60f) : new Vector3(26f, 0f, -60f);
                spot = VehicleDealer.GroundAt(spot) + Vector3.up * 0.2f;
                Me.PlaceAt(spot, host ? 90f : 270f);
                yield return Frames(30);
                Share("me", V(Me.transform.position));
                yield return Get("me"); Vector3 theirs = got != null ? PV(got) : Vector3.zero;
                yield return Expect(() =>
                {
                    foreach (var o in net.OtherPlayers()) if (Vector3.Distance(o.pos, theirs) < 1.0f) return true;
                    return false;
                }, 6f, "the other player stands where they are on their own screen", () => { var s = ""; foreach (var o in net.OtherPlayers()) s += $"{o.name} {o.pos} vs {theirs}"; return s; });
            }
            yield return Sync("walked");
            // ---------------- the metal detector in the other player's hands
            {
                var det = Me.GetComponent<FPSBase.Player.MetalDetector>();
                if (host && det != null) det.SetOut(true);
                yield return Sync("detector-out");
                if (!host) yield return Expect(() => net.DetectorsShown == 1, 6f, "the other player has their metal detector out: it's in their hands on your game");
                yield return Sync("detector-seen");
                if (host && det != null) det.SetOut(false);
                yield return Sync("detector-away");
                if (!host) yield return Expect(() => net.DetectorsShown == 0, 6f, "they put it away: gone on your game too");
                yield return Sync("detector-done");
            }

            // ---------------- a friend on foot is looked at for splashes on your game (as your own feet are)
            // (only where there's water to splash in: the made map's rivers. The country script looks at it at the dam)
            if (FPSBase.World.WorldGen.Generated && FPSBase.World.RiverWater.Instance != null)
            {
                int ft0 = FPSBase.World.WaterSplash.FriendTouches;
                yield return Expect(() => FPSBase.World.WaterSplash.FriendTouches > ft0, 5f, "the other player on foot is looked at for splashes in the water on your game");
            }
            // ---------------- the host drives the pickup; the friend sees it
            int pickupId = int.Parse(File.ReadAllText(Path.Combine(dir, "host.val.pickup")));
            yield return DriveAndWatch(pickupId, host, "host");
            // ---------------- and then the friend takes it
            yield return DriveAndWatch(pickupId, !host, "friend");

            // ---------------- the friend works the host's excavator
            {
                int exId = int.Parse(File.ReadAllText(Path.Combine(dir, "host.val.ex")));
                var ex = ById(exId) as MiniExcavator;
                if (!host && ex != null)
                {
                    ex.Interact(Me);
                    yield return Frames(20);
                    for (int i = 0; i < 60; i++) { ex.SetPose(28f, -55f, -35f, 50f); ex.bucketLoad = MaterialLoad.Mix(ex.bucketCapacity * 0.6f, 2f, 0f, 0f, 0f); yield return null; }
                    yield return Seconds(1f);
                    { var lamps = ex.GetComponentInChildren<VehicleLights>(true); if (lamps != null) lamps.On = false; } // (they switch its lights off)
                    Share("exj", JS(Joints(ex)));
                    Share("exl", F(ex.bucketLoad.volume));
                }
                yield return Sync("ex-posed");
                if (host && ex != null)
                {
                    yield return Expect(() => ex.NetRemote && ex.NetRemoteDriven, 6f, "your friend is in your excavator (it's theirs to run now)");
                    yield return Get("exj"); var theirJ = PJ(got ?? "");
                    yield return Get("exl"); float theirL = P(got ?? "0");
                    yield return Expect(() => JointDiff(Joints(ex), theirJ) < 2f, 6f, "their arm, bucket and swing show the same on your game", () => $"worst {JointDiff(Joints(ex), theirJ):0.0}°");
                    yield return Expect(() => Mathf.Abs(ex.bucketLoad.volume - theirL) < 0.02f, 6f, "and the dirt in their bucket", () => $"{ex.bucketLoad.volume:0.00} vs {theirL:0.00}");
                    var lamps = ex.GetComponentInChildren<VehicleLights>(true);
                    if (lamps != null) yield return Expect(() => !lamps.On && !lamps.HeadOn, 6f, "they switched its lights off: off on your game too");
                }
                yield return Sync("ex-checked");
                if (!host && ex != null) { ex.Exit(); yield return Frames(20); }
                yield return Sync("ex-left");
                if (host && ex != null) yield return Expect(() => !ex.NetRemoteDriven, 6f, "they got out: nobody's driving it");
            }

            // ---------------- digging shows on both games (the mine and the town)
            {
                Vector3 pd = host ? new Vector3(60f, 0f, -160f) : new Vector3(70f, 0f, -160f);
                for (int i = 0; i < 12; i++) DigSite.DigAnywhere(new Vector3(pd.x + i * 0.4f, site.SurfaceY(pd) - 0.8f, pd.z), 0.6f, 3f);
                site.Flush(99999);
                Share("dig", F(site.SurfaceY(pd + Vector3.right * 2f)));
                Vector3 pt = Vector3.zero;
                if (town != null)
                {
                    var h = FPSBase.City.House.All[host ? 10 : 11];
                    pt = h.Local(host ? 8f : -8f, 3f);
                    for (int i = 0; i < 6; i++) town.Dig(new Vector3(pt.x, town.OriginalY(pt) - 0.6f, pt.z + i * 0.4f), 0.4f, 2f);
                    town.Flush(99999);
                    Share("tdig", F(town.SurfaceY(pt + Vector3.forward * 1f)));
                }
                yield return Get("dig"); float theirs = P(got ?? "0");
                Vector3 po = host ? new Vector3(70f, 0f, -160f) : new Vector3(60f, 0f, -160f);
                yield return Expect(() => Mathf.Abs(site.SurfaceY(po + Vector3.right * 2f) - theirs) < 0.05f, 8f, "the hole the other player dug in the mine is on your game", () => $"{site.SurfaceY(po + Vector3.right * 2f):0.00} vs {theirs:0.00}");
                if (town != null)
                {
                    yield return Get("tdig"); float tt = P(got ?? "0");
                    var h2 = FPSBase.City.House.All[host ? 11 : 10];
                    Vector3 pt2 = h2.Local(host ? -8f : 8f, 3f);
                    yield return Expect(() => Mathf.Abs(town.SurfaceY(pt2 + Vector3.forward * 1f) - tt) < 0.05f, 8f, "and the one in a town yard", () => $"{town.SurfaceY(pt2 + Vector3.forward * 1f):0.00} vs {tt:0.00}");
                }
            }
            yield return Sync("dug");

            // ---------------- the friend buys a machine; it shows up for the host
            if (!host)
            {
                dealer.DevDeliver(truckL); yield return Frames(5);
                var tk = Newest(typeof(DumpPickup));
                Share("truck", tk != null ? tk.NetId.ToString() : "0");
                Share("truckpos", tk != null ? V(tk.transform.position) : "0,0,0");
            }
            else
            {
                yield return Get("truck"); int tid = int.Parse(got ?? "0");
                yield return Get("truckpos"); Vector3 tp = PV(got ?? "0,0,0");
                yield return Expect(() => ById(tid) != null && ById(tid).NetRemote, 6f, "the dump truck your friend bought is on your game (they run it)");
                yield return Expect(() => ById(tid) != null && Vector3.Distance(ById(tid).transform.position, tp) < 1.5f, 6f, "where they got it", () => ById(tid) != null ? $"{Vector3.Distance(ById(tid).transform.position, tp):0.00} m off" : "none");
            }
            yield return Sync("bought");

            // ---------------- the friend buys the mining dozer (a heavy machine: it goes to the heavy-equipment yard)
            {
                int bigL = Listing(dealer, "Mining Dozer");
                if (!host)
                {
                    Info($"buying the mining dozer (listing {bigL})");
                    float t0 = Time.realtimeSinceStartup;
                    dealer.DevDeliver(bigL);
                    Info($"bought it in {(Time.realtimeSinceStartup - t0) * 1000f:0} ms");
                    yield return Frames(30);
                    var bd = Newest(typeof(Bulldozer));
                    Check(bd != null && bd.displayName.StartsWith("Mining Dozer"), "you buy the mining dozer and it's delivered");
                    Share("bigdozer", bd != null ? bd.NetId.ToString() : "0");
                    yield return Seconds(3f);
                    Check(bd != null && bd.transform.position.y > -5f, $"and it sits on the ground ({(bd != null ? bd.transform.position.y : 0f):0.0} m)");
                }
                else
                {
                    yield return Get("bigdozer"); int bid = int.Parse(got ?? "0");
                    yield return Expect(() => ById(bid) != null && ById(bid).NetRemote, 8f, "the mining dozer your friend bought is on your game");
                }
                yield return Sync("bigdozer-done");
            }

            // ---------------- pushing dirt: each of you pushes with your own dozer while the other watches
            {
                if (host) { dealer.DevDeliver(Listing(dealer, "Medium Dozer")); yield return Frames(30); Share("meddozer", Newest(typeof(Bulldozer)).NetId.ToString()); }
                yield return Sync("meddozer");
                int myDozer = host ? int.Parse(File.ReadAllText(Path.Combine(dir, "host.val.meddozer"))) : int.Parse(File.ReadAllText(Path.Combine(dir, "join.val.bigdozer")));
                var pushSite = DigSite.Instance;
                foreach (var pusherRole in new[] { "join", "host" })
                {
                    bool me = role == pusherRole;
                    Vector3 st = new Vector3(pusherRole == "join" ? 60f : 100f, 0f, -72f);
                    if (me)
                    {
                        var dz = ById(myDozer) as Bulldozer;
                        if (dz == null) { Fail($"{pusherRole} has a dozer to push with"); }
                        else
                        {
                            st.y = pushSite.SurfaceY(st) + 0.6f;
                            var rb = dz.GetComponent<Rigidbody>();
                            rb.isKinematic = true; dz.transform.SetPositionAndRotation(st, Quaternion.identity); rb.position = st; rb.rotation = Quaternion.identity; rb.isKinematic = false;
                            Physics.SyncTransforms();
                            yield return Seconds(1.5f);
                            dz.Interact(Me); yield return Frames(10);
                            dz.SetBlade(-0.15f);
                            Controls.TestHeld[GameAction.DriveForward] = 0.7f;
                            int most = 0;
                            int frames = 0; float worstMs = 0f;
                            for (float t = 0f; t < 6f; t += Time.deltaTime) { most = Mathf.Max(most, DirtGrains.LivePushed); frames++; worstMs = Mathf.Max(worstMs, Time.unscaledDeltaTime * 1000f); yield return null; }
                            Controls.TestHeld.Clear();
                            Info($"{pusherRole} pushed with the {dz.displayName}: up to {most} clods rolling in front of the blade, {frames / 6f:0} fps, slowest frame {worstMs:0} ms");
                            Check(most > 40, $"you push dirt and it rolls in front of your blade as clods (up to {most})");
                            dz.SetBlade(0.4f);
                            yield return Seconds(1f);
                            dz.Exit(); yield return Frames(10);
                        }
                    }
                    else
                    {
                        int most = 0;
                        int frames = 0; float worstMs = 0f; double g0 = DirtGrains.StepMs;
                        for (float t = 0f; t < 9f; t += Time.deltaTime) { most = Mathf.Max(most, DirtGrains.LivePushedVisual + DirtGrains.NetGhostCount); frames++; if (t > 0.5f) worstMs = Mathf.Max(worstMs, Time.unscaledDeltaTime * 1000f); yield return null; }
                        Info($"watching {pusherRole} push: up to {most} of their clods on this screen, {frames / 9f:0} fps, slowest frame {worstMs:0} ms, clods {(DirtGrains.StepMs - g0) / Mathf.Max(1, frames):0.0} ms a frame");
                        Check(most > 25, $"your friend's dozer pushes dirt: you see it rolling in front of their blade as clods (up to {most})");
                    }
                    yield return Seconds(7f); // everything settles, and the ground goes out
                    // the ground they pushed, on both games
                    float sum = 0f; int n = 0;
                    for (float a = -2f; a <= 16f; a += 0.5f)
                        for (float b = -3f; b <= 3f; b += 0.5f) { sum += pushSite.SurfaceY(new Vector3(st.x + b, 0f, st.z + a)); n++; }
                    Share($"push-{pusherRole}", sum.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
                    yield return Sync($"pushed-{pusherRole}");
                    float mine = float.Parse(File.ReadAllText(Path.Combine(dir, $"{role}.val.push-{pusherRole}")), System.Globalization.CultureInfo.InvariantCulture);
                    float theirs = float.Parse(File.ReadAllText(Path.Combine(dir, $"{other}.val.push-{pusherRole}")), System.Globalization.CultureInfo.InvariantCulture);
                    float off = Mathf.Abs(mine - theirs) / n;
                    Check(off < 0.01f, $"the ground {(me ? "you" : "your friend")} pushed is the same on both games (on average {off * 100f:0.0} cm apart)");
                    yield return Sync($"push-checked-{pusherRole}");
                }
            }

            // ---------------- rocks and trees: the same on both games, each run by whoever's game moved it last
            {
                var gs = DigSite.Instance;
                string RockList() { var sb = new StringBuilder(); foreach (var b in Boulder.All) if (b != null) sb.Append($"{b.NetId}={V(b.transform.position)}|"); return sb.ToString(); }
                Share("rocks0", RockList()); Share("trees0", FPSBase.World.KnockTree.All.Count.ToString());
                yield return Sync("rocks0");
                if (!host)
                {
                    var theirs = File.ReadAllText(Path.Combine(dir, "host.val.rocks0")).Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries);
                    var mine = new Dictionary<int, Vector3>(); foreach (var b in Boulder.All) if (b != null) mine[b.NetId] = b.transform.position;
                    int missing = 0; float worst = 0f;
                    foreach (var s in theirs) { var kv = s.Split('='); int id = int.Parse(kv[0]); if (!mine.TryGetValue(id, out var p)) { missing++; continue; } worst = Mathf.Max(worst, Vector3.Distance(p, PV(kv[1]))); }
                    Check(theirs.Length > 20 && missing == 0 && mine.Count == theirs.Length && worst < 0.3f, $"the host's rocks are on your game, where they lie ({theirs.Length} on theirs, {mine.Count} here, {missing} missing, worst {worst:0.00} m off)");
                    int ht = int.Parse(File.ReadAllText(Path.Combine(dir, "host.val.trees0")));
                    Check(ht > 100 && FPSBase.World.KnockTree.All.Count == ht, $"and their trees ({ht} on theirs, {FPSBase.World.KnockTree.All.Count} here)");
                }

                // the host's game knocks a rock rolling: you see it lie where it stopped
                int rid = 0;
                if (host)
                {
                    Boulder pick = null;
                    foreach (var b in Boulder.All) if (b != null && b.NetMine && !b.embedded && b.IsScattered && gs.Contains(b.transform.position) && b.radius < 0.8f) { pick = b; break; }
                    if (pick != null)
                    {
                        rid = pick.NetId;
                        pick.GetComponent<Rigidbody>().linearVelocity = new Vector3(3f, 1.5f, 0f);
                        yield return Seconds(6f);
                        Share("rock1", $"{rid};{V(pick.transform.position)}");
                    }
                    else Share("rock1", "0;0,0,0");
                }
                yield return Sync("rock1");
                {
                    var parts = File.ReadAllText(Path.Combine(dir, "host.val.rock1")).Split(';'); rid = int.Parse(parts[0]); Vector3 rp = PV(parts[1]);
                    Boulder Rock() { foreach (var b in Boulder.All) if (b != null && b.NetId == rid) return b; return null; }
                    if (!host) yield return Expect(() => Rock() != null && !Rock().NetMine && Vector3.Distance(Rock().transform.position, rp) < 0.3f, 5f, "a rock the host's game knocked rolling lies where it stopped on your game too",
                        () => Rock() != null ? $"{Vector3.Distance(Rock().transform.position, rp):0.00} m off, ours {Rock().NetMine}" : "not here");
                    yield return Sync("rock1-seen");
                    // your machine comes up to it: your game runs it now; you shove it; the host sees where it went
                    if (!host)
                    {
                        var dz = ById(int.Parse(File.ReadAllText(Path.Combine(dir, "join.val.bigdozer"))));
                        var rock = Rock();
                        if (dz != null && rock != null)
                        {
                            var drb = dz.GetComponent<Rigidbody>();
                            Vector3 was = dz.transform.position; Quaternion wasQ = dz.transform.rotation;
                            dz.Interact(Me); yield return Frames(5);
                            Vector3 at = rock.transform.position + Vector3.back * 5.5f; at.y = gs.SurfaceY(at) + 0.6f;
                            drb.isKinematic = true; dz.transform.SetPositionAndRotation(at, Quaternion.identity); drb.position = at; drb.rotation = Quaternion.identity; drb.isKinematic = false; Physics.SyncTransforms();
                            yield return Expect(() => rock.NetMine, 3f, "your machine comes up to the rock: your game runs it now", () => $"ours {rock.NetMine}, {Vector3.Distance(dz.transform.position, rock.transform.position):0.0} m from the dozer");
                            dz.Exit(); yield return Frames(5);
                            drb.isKinematic = true; dz.transform.SetPositionAndRotation(was, wasQ); drb.position = was; drb.rotation = wasQ; drb.isKinematic = false; Physics.SyncTransforms();
                            rock.GetComponent<Rigidbody>().linearVelocity = new Vector3(-3f, 1.5f, 0f);
                            yield return Seconds(6f);
                            Share("rock2", V(rock.transform.position));
                        }
                        else { Fail("a dozer and the rock to shove"); Share("rock2", "0,0,0"); }
                    }
                    yield return Sync("rock2");
                    if (!host && Rock() != null && Rock().NetMine)
                    {
                        // (what the rock is doing on the game that runs it, once it's been left to lie)
                        var rk0 = Rock(); var rkb = rk0.GetComponent<Rigidbody>(); Vector3 rp0 = rk0.transform.position; float far = 0f, vmax = 0f, wmax = 0f;
                        for (float t = 0f; t < 3f && rk0 != null; t += Time.deltaTime) { far = Mathf.Max(far, Vector3.Distance(rk0.transform.position, rp0)); vmax = Mathf.Max(vmax, rkb.linearVelocity.magnitude); wmax = Mathf.Max(wmax, rkb.angularVelocity.magnitude); yield return null; }
                        if (rk0 != null) { var rs = DigSite.At(rk0.transform.position); Info($"the shoved rock on its owner's game, left to lie: moved {far * 100f:0.0} cm more in 3 s, fastest {vmax:0.00} m/s, turning {wmax:0.00} rad/s, asleep {rkb.IsSleeping()}, parked {rk0.Parked}, at {rk0.transform.position}, ground {(rs != null ? rs.SurfaceY(rk0.transform.position) : 0f):0.00}, radius {rk0.radius:0.00}"); }
                    }
                    if (host)
                    {
                        Vector3 p2 = PV(File.ReadAllText(Path.Combine(dir, "join.val.rock2")));
                        yield return Expect(() => Rock() != null && !Rock().NetMine && Vector3.Distance(Rock().transform.position, p2) < 0.3f, 5f, "your friend's game took the rock over and shoved it: it lies where they left it on yours",
                            () => Rock() != null ? $"{Vector3.Distance(Rock().transform.position, p2):0.00} m off, ours {Rock().NetMine}" : "gone");
                        // and you scoop it up: it's gone from their game
                        // (a rock a friend's game is still sending isn't scooped from under them: once it lies still it is)
                        yield return Expect(() => Rock() != null && !Rock().NetBusy, 4f, "the rock your friend shoved has come to rest on your game (it's no longer being sent)");
                        var rk = Rock();
                        var load = rk != null ? Boulder.TryScoop(rk.transform.position, rk.radius + 0.5f, 99f) : default;
                        Check(!load.IsEmpty && Rock() == null, "you scoop the rock up into a load");
                    }
                    yield return Sync("scooped");
                    if (!host) yield return Expect(() => Rock() == null, 5f, "the host scooped the rock up: it's gone from your game too");
                }

                // the host fells a tree: it falls on your game too, and lies the same (the host's game runs it)
                if (host)
                {
                    FPSBase.World.KnockTree pick = null;
                    foreach (var t in FPSBase.World.KnockTree.All) if (t != null && !t.Down && t.index >= 0 && gs.Contains(t.Base)) { pick = t; break; }
                    if (pick != null) { pick.Fall(Vector3.right, 0.6f); yield return Seconds(9f); Share("tree1", $"{pick.index};{V(pick.transform.position)};{pick.BrokenBranches}"); }
                    else Share("tree1", "-1;0,0,0;0");
                }
                yield return Sync("tree1");
                if (!host)
                {
                    var parts = File.ReadAllText(Path.Combine(dir, "host.val.tree1")).Split(';'); int ix = int.Parse(parts[0]); Vector3 tp = PV(parts[1]); int hb = int.Parse(parts[2]);
                    FPSBase.World.KnockTree T() { foreach (var t in FPSBase.World.KnockTree.All) if (t != null && t.index == ix) return t; return null; }
                    yield return Expect(() => T() != null && T().Down && !T().NetMine && Vector3.Distance(T().transform.position, tp) < 0.3f && T().BrokenBranches == hb, 5f,
                        "a tree the host felled is down on your game, lying where it lies on theirs, the same branches snapped off",
                        () => T() != null ? $"down {T().Down}, ours {T().NetMine}, {Vector3.Distance(T().transform.position, tp):0.00} m off, {T().BrokenBranches} vs {hb} snapped" : "no tree");
                }
                yield return Sync("tree1-seen");

                // a rock the host digs out of the ground is on your game (stuck in the ground there too); you dig round
                // it on yours: no second rock comes out of the ground
                if (host)
                {
                    int b0 = Boulder.All.Count;
                    if (gs.NearestBuriedBoulder(new Vector3(130f, 0f, -60f), out Vector3 bp, out float br))
                    {
                        for (int i = 0; i < 400 && Boulder.All.Count == b0; i++) { Vector3 q = bp; q.y = bp.y - br * 0.4f; gs.Dig(q + new Vector3(UnityEngine.Random.Range(-1f, 1f), 0f, UnityEngine.Random.Range(-1f, 1f)) * br, 1.2f, 0.3f); }
                        gs.Flush(99999);
                    }
                    var dug = Boulder.All.Count > b0 ? Boulder.All[Boulder.All.Count - 1] : null;
                    Share("dug", dug != null ? $"{dug.NetId};{V(dug.transform.position)};{F(dug.radius)}" : "0;0,0,0;0");
                }
                yield return Sync("dug");
                if (!host)
                {
                    yield return Get("dug"); var parts = (got ?? "0;0,0,0;0").Split(';'); int did = int.Parse(parts[0]); Vector3 dp = PV(parts[1]); float dr = P(parts[2]);
                    int Near() { int k = 0; foreach (var b in Boulder.All) if (b != null && Vector3.Distance(b.transform.position, dp) < dr + 1.5f) k++; return k; }
                    yield return Expect(() => { foreach (var b in Boulder.All) if (b != null && b.NetId == did) return true; return false; }, 5f, "a rock the host dug out is on your game, where they dug");
                    int k0 = Near();
                    for (int i = 0; i < 80; i++) gs.Dig(dp + new Vector3(UnityEngine.Random.Range(-1.5f, 1.5f), -dr * 0.6f, UnityEngine.Random.Range(-1.5f, 1.5f)), 1.2f, 0.3f);
                    gs.Flush(99999);
                    yield return Frames(10);
                    Check(did != 0 && Near() == k0, $"you dig round it: no second rock comes out of the ground there ({k0} there before, {Near()} after)");
                }
                yield return Sync("nature-done");
            }

            // ---------------- working together: the host dozes while the friend digs with the excavator (the lag case)
            {
                int myDozer = int.Parse(File.ReadAllText(Path.Combine(dir, "host.val.meddozer")));
                int exId = int.Parse(File.ReadAllText(Path.Combine(dir, "host.val.ex")));
                var ws = DigSite.Instance;
                if (host)
                {
                    var dz = ById(myDozer) as Bulldozer;
                    if (dz != null)
                    {
                        Vector3 st = new Vector3(100f, 0f, -60f); st.y = ws.SurfaceY(st) + 0.6f;
                        var rb = dz.GetComponent<Rigidbody>();
                        rb.isKinematic = true; dz.transform.SetPositionAndRotation(st, Quaternion.identity); rb.position = st; rb.rotation = Quaternion.identity; rb.isKinematic = false;
                        Physics.SyncTransforms();
                    }
                }
                else
                {
                    var ex = ById(exId) as MiniExcavator;
                    if (ex != null)
                    {
                        Vector3 st = new Vector3(80f, 0f, -60f); st.y = ws.SurfaceY(st) + 0.6f;
                        ex.Interact(Me);
                        yield return Frames(20);
                        var rb = ex.GetComponent<Rigidbody>();
                        rb.isKinematic = true; ex.transform.SetPositionAndRotation(st, Quaternion.identity); rb.position = st; rb.rotation = Quaternion.identity; rb.isKinematic = false;
                        Physics.SyncTransforms();
                    }
                }
                yield return Seconds(1.5f);
                yield return Sync("together-ready");
                var dz2 = host ? ById(myDozer) as Bulldozer : null;
                var ex2 = !host ? ById(exId) as MiniExcavator : null;
                if (dz2 != null) { dz2.Interact(Me); yield return Frames(10); dz2.SetBlade(-0.15f); }
                // timers at the start
                double r0 = DigSite.RebuildMs, u0 = DigSite.UploadMs, c0 = DigSite.ColliderMs, x0 = DigSite.RelaxMs, p0 = DigSite.PushMs;
                double g0 = DirtGrains.StepMs, gc0 = DirtGrains.CollideMs, gd0 = DirtGrains.DrawMs, ts0 = FPSBase.Net.NetSession.TerrainSendMs, tr0 = FPSBase.Net.NetSession.TerrainReadMs;
                long sb0 = FPSBase.Net.NetSession.TerrainSentBytes, sc0 = FPSBase.Net.NetSession.TerrainSentCells, rc0 = FPSBase.Net.NetSession.TerrainReadCells;
                int frames = 0; float worst = 0f, total = 0f; int slow = 0, mostClods = 0; float tt = 0f;
                var hist = new List<float>();
                var loop0 = LoopTimer.Snapshot();
                while (tt < 12f)
                {
                    if (dz2 != null) Controls.TestHeld[GameAction.DriveForward] = tt < 9f ? 0.7f : 0f;
                    if (ex2 != null)
                    {
                        float ph = tt % 4f; // dig cycle: boom down, drag in, lift and swing, dump, swing back
                        MiniExcavator.Inputs inp = ph < 0.8f ? new MiniExcavator.Inputs { boom = -1f }
                            : ph < 2f ? new MiniExcavator.Inputs { stick = -1f, bucket = -0.7f, boom = -0.2f }
                            : ph < 2.8f ? new MiniExcavator.Inputs { boom = 1f, swing = 1f }
                            : ph < 3.3f ? new MiniExcavator.Inputs { bucket = 1f, stick = 1f }
                            : new MiniExcavator.Inputs { swing = -1f, stick = 1f };
                        ex2.TestControl(inp);
                    }
                    float ms = Time.unscaledDeltaTime * 1000f;
                    if (tt > 0.5f) { worst = Mathf.Max(worst, ms); if (ms > 25f) slow++; }
                    hist.Add(ms);
                    mostClods = Mathf.Max(mostClods, DirtGrains.Live);
                    frames++; total += ms; tt += Time.deltaTime;
                    yield return null;
                }
                Controls.TestHeld.Clear();
                if (ex2 != null) ex2.TestControl(null);
                hist.Sort();
                float p95 = hist.Count > 0 ? hist[Mathf.Min(hist.Count - 1, (int)(hist.Count * 0.95f))] : 0f;
                float pf(double a, double b) => (float)((a - b) / Mathf.Max(1, frames));
                Info($"working together ({(host ? "you doze, friend digs" : "you dig, friend dozes")}): {frames / 12f:0} fps, 95% of frames under {p95:0.0} ms, slowest {worst:0} ms, {slow} frames over 25 ms, up to {mostClods} clods");
                Info($"  per frame: ground redraw {pf(DigSite.RebuildMs, r0):0.00} ms, upload {pf(DigSite.UploadMs, u0):0.00}, collider {pf(DigSite.ColliderMs, c0):0.00}, relax {pf(DigSite.RelaxMs, x0):0.00}, push {pf(DigSite.PushMs, p0):0.00}, clods {pf(DirtGrains.StepMs, g0):0.00} (collide {pf(DirtGrains.CollideMs, gc0):0.00}, draw {pf(DirtGrains.DrawMs, gd0):0.00}), net send {pf(FPSBase.Net.NetSession.TerrainSendMs, ts0):0.00}, net read {pf(FPSBase.Net.NetSession.TerrainReadMs, tr0):0.00}");
                Info($"  frame steps: {LoopTimer.Top(loop0, frames, 12)}");
                Info($"  ground over the net: sent {(FPSBase.Net.NetSession.TerrainSentBytes - sb0) / 12f / 1024f:0.0} KB/s ({(FPSBase.Net.NetSession.TerrainSentCells - sc0) / 12f:0} cells/s), got {(FPSBase.Net.NetSession.TerrainReadCells - rc0) / 12f:0} cells/s");
                if (FrameTimingManager.IsFeatureEnabled())
                {
                    FrameTimingManager.CaptureFrameTimings();
                    var ft = new FrameTiming[1];
                    if (FrameTimingManager.GetLatestTimings(1, ft) > 0) Info($"  last frame: main thread {ft[0].cpuMainThreadFrameTime:0.0} ms, render thread {ft[0].cpuRenderThreadFrameTime:0.0} ms, GPU {ft[0].gpuFrameTime:0.0} ms");
                }
                Check(frames / 12f > 30f, $"working together stays smooth ({frames / 12f:0} fps)");
                // what's in the scene
                {
                    int rends = 0, subs = 0, casters = 0, cams = 0, shLights = 0;
                    foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
                    {
                        if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
                        rends++; subs += r.sharedMaterials.Length;
                        if (r.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.Off) casters += r.sharedMaterials.Length;
                    }
                    foreach (var c in FindObjectsByType<Camera>(FindObjectsSortMode.None)) if (c.enabled && c.gameObject.activeInHierarchy) cams++;
                    foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l.enabled && l.gameObject.activeInHierarchy && l.shadows != LightShadows.None) shLights++;
                    var gs = new List<string>();
                    foreach (var c in FindObjectsByType<Camera>(FindObjectsSortMode.None)) if (c.enabled && c.gameObject.activeInHierarchy) gs.Add(c.name);
                    var byRoot = new Dictionary<string, int>();
                    foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
                    {
                        if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
                        var t = r.transform; while (t.parent != null && t.parent.parent != null) t = t.parent;
                        string key = t.name.Length > 24 ? t.name.Substring(0, 24) : t.name;
                        byRoot[key] = (byRoot.TryGetValue(key, out int cnt) ? cnt : 0) + r.sharedMaterials.Length;
                    }
                    var top = new List<KeyValuePair<string, int>>(byRoot); top.Sort((x, y) => y.Value.CompareTo(x.Value));
                    var tsb = new StringBuilder(); for (int q = 0; q < 10 && q < top.Count; q++) tsb.Append($"{top[q].Key} {top[q].Value}, ");
                    Info($"  draws by group: {tsb}");
                    Info($"  GPU resident drawer: {(UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline is UnityEngine.Rendering.HighDefinition.HDRenderPipelineAsset ha ? ha.gpuResidentDrawerMode.ToString() : "?")}");
                    Info($"  scene: {rends} mesh renderers drawn, {subs} draws ({casters} cast shadows), {cams} cameras on ({string.Join(", ", gs)}), {shLights} lights with shadows");
                }
                // A/B: what the render costs with the ground's and the clods' shadows off (the machine keeps working)
                if (dz2 != null) { dz2.SetBlade(-0.15f); Controls.TestHeld[GameAction.DriveForward] = 0.5f; }
                string[] phase = { "as is", "no ground shadows", "as is again", "no clod shadows", "neither" };
                for (int ph = 0; ph < phase.Length; ph++)
                {
                    DigSite.TestShadows(ph != 1 && ph != 4);
                    DirtGrains.TestNoShadows = ph >= 3;
                    if (ph == 3) DigSite.TestShadows(true);
                    if (ex2 != null) ex2.TestControl(new MiniExcavator.Inputs { swing = 0.6f });
                    yield return Frames(5);
                    var s0 = LoopTimer.Snapshot(); int fr = 0; float t0 = Time.realtimeSinceStartup;
                    while (Time.realtimeSinceStartup - t0 < 3f) { fr++; yield return null; }
                    Info($"  {phase[ph]}: {fr / 3f:0} fps; {LoopTimer.Top(s0, fr, 3)}");
                }
                DigSite.TestShadows(true); DirtGrains.TestNoShadows = false;
                Controls.TestHeld.Clear();
                if (ex2 != null) ex2.TestControl(null);
                if (dz2 != null) { dz2.SetBlade(0.4f); yield return Seconds(0.5f); dz2.Exit(); yield return Frames(10); }
                if (ex2 != null) { ex2.Exit(); yield return Frames(10); }
                yield return Seconds(3f);
                yield return Sync("together-done");
            }

            // ---------------- dirt into a machine the other player runs: the host loads the friend's truck
            {
                int tid = int.Parse(File.ReadAllText(Path.Combine(dir, "join.val.truck")));
                var tk = ById(tid) as DumpPickup;
                if (!host && tk != null) { Share("load0", F(tk.load.volume)); }
                yield return Sync("load0");
                if (host && tk != null) { for (int i = 0; i < 4; i++) tk.Receive(MaterialLoad.Mix(0.5f, 2f, 0f, 0f, 0f)); }
                yield return Sync("loaded");
                if (!host && tk != null)
                {
                    float l0 = P(File.ReadAllText(Path.Combine(dir, "join.val.load0")));
                    yield return Expect(() => tk.load.volume > l0 + 1.9f, 6f, "the host's 2 m³ lands in your truck's box", () => $"{tk.load.volume:0.00} m³");
                    yield return Frames(20);
                    Share("load1", F(tk.load.volume));
                }
                yield return Sync("load1");
                if (host && tk != null)
                {
                    float l1 = P(File.ReadAllText(Path.Combine(dir, "join.val.load1")));
                    yield return Expect(() => Mathf.Abs(tk.load.volume - l1) < 0.05f, 6f, "and your copy shows it full too", () => $"{tk.load.volume:0.00} vs {l1:0.00}");
                }
            }
            yield return Sync("loads");

            // ---------------- the wash plant: a friend's load goes in the host's plant; everyone sees the hopper
            {
                var plants = NetSession.Plants();
                var plant = plants.Count > 0 ? plants[0] : null;
                if (plant == null) Fail("a wash plant");
                else
                {
                    if (host) Share("hop0", F(plant.hopper.volume));
                    yield return Sync("hop0");
                    if (!host) plant.Receive(MaterialLoad.Mix(1.0f, 5f, 0f, 0f, 0f));
                    yield return Sync("hop-dumped");
                    if (host)
                    {
                        float h0 = P(File.ReadAllText(Path.Combine(dir, "host.val.hop0")));
                        yield return Expect(() => plant.hopper.volume > h0 + 0.5f, 6f, "the dirt your friend dumps goes in your wash plant's hopper", () => $"{plant.hopper.volume:0.00} m³ (was {h0:0.00})");
                    }
                    else
                    {
                        yield return Expect(() => plant.hopper.volume > 0.3f, 6f, "the hopper shows it on your game too (the host's plant washes it)", () => $"{plant.hopper.volume:0.00}");
                    }
                }
            }
            yield return Sync("plant");

            // ---------------- the friend cleans up the host's sluice: the gold goes to the friend
            {
                var plants = NetSession.Plants();
                var plant = plants.Count > 0 ? plants[0] : null;
                if (plant != null)
                {
                    if (host) plant.sluiceGold = 3.25f;
                    yield return Sync("gold-in");
                    if (!host)
                    {
                        yield return Expect(() => Mathf.Abs(plant.sluiceGold - 3.25f) < 0.01f, 6f, "the host's sluice shows its gold on your game", () => $"{plant.sluiceGold:0.00} g");
                        float g0 = eco.GoldGrams;
                        WashPlant.NetAction?.Invoke(plant, 0); plant.sluiceGold = 0f; // (what the Clean up button does on a friend's game)
                        yield return Expect(() => eco.GoldGrams > g0 + 3.2f, 6f, "you clean it up and get the gold", () => $"{eco.GoldGrams - g0:0.00} g");
                    }
                    yield return Sync("gold-taken");
                    yield return Expect(() => plant.sluiceGold < 0.01f, 6f, "the sluice is empty on both games", () => $"{plant.sluiceGold:0.00} g");
                }
            }
            yield return Sync("gold");

            // ---------------- the friend dumps their truck by the dealer: the dirt is there on everyone's game
            {
                int tid = int.Parse(File.ReadAllText(Path.Combine(dir, "join.val.truck")));
                var tk = ById(tid) as DumpPickup;
                if (!host && tk != null)
                {
                    tk.gateSetting = 0;
                    for (float t = 0f; t < 8f; t += Time.deltaTime) { tk.SetTilt(Mathf.Min(tk.maxTilt, t * 15f)); yield return null; }
                    for (float t = 0f; t < 3f; t += Time.deltaTime) { tk.SetTilt(Mathf.Max(0f, tk.maxTilt - t * 25f)); yield return null; }
                    Info($"dumped: {tk.load.volume:0.00} m³ left in the box");
                    yield return Seconds(4f);
                }
                yield return Sync("dumped");
                yield return Seconds(1.5f);
                float pv = 0f; foreach (var pl in DirtPile.All) if (pl != null) pv += pl.load.volume;
                Share("piles", F(pv) + "|" + DirtPile.All.Count);
                Share("ground-dump", GroundNow());
                yield return Sync("piles");
                var mine = File.ReadAllText(Path.Combine(dir, $"{role}.val.piles")).Split('|');
                var theirs = File.ReadAllText(Path.Combine(dir, $"{other}.val.piles")).Split('|');
                Info($"dirt piles: here {mine[0]} m³ in {mine[1]}, there {theirs[0]} m³ in {theirs[1]}");
                Check(Mathf.Abs(P(mine[0]) - P(theirs[0])) < 0.05f && mine[1] == theirs[1], $"the dumped dirt piles match on both games ({mine[0]} vs {theirs[0]} m³)");
                string gd = GroundDiff(File.ReadAllText(Path.Combine(dir, $"{role}.val.ground-dump")), File.ReadAllText(Path.Combine(dir, $"{other}.val.ground-dump")));
                Check(gd == null, $"and the ground where it landed{(gd != null ? ": " + gd : "")}");
                // the host digs a pile back up
                if (host)
                {
                    DirtPile biggest = null; foreach (var pl in DirtPile.All) if (pl != null && (biggest == null || pl.load.volume > biggest.load.volume)) biggest = pl;
                    if (biggest != null) { biggest.Dig(biggest.load.volume * 0.5f); Share("dugpile", biggest.NetId + "|" + F(biggest.load.volume)); }
                    else Share("dugpile", "0|0");
                }
                yield return Sync("dugpile");
                if (!host)
                {
                    var dp = File.ReadAllText(Path.Combine(dir, "host.val.dugpile")).Split('|');
                    int pid = int.Parse(dp[0]); float vol = P(dp[1]);
                    if (pid != 0) yield return Expect(() => DirtPile.ById(pid) != null && Mathf.Abs(DirtPile.ById(pid).load.volume - vol) < 0.02f, 6f, "the host digs half a pile back up: it's smaller on your game too", () => DirtPile.ById(pid) != null ? $"{DirtPile.ById(pid).load.volume:0.00} vs {vol:0.00}" : "gone");
                }
            }
            yield return Sync("dump-done");

            // ---------------- a crew job: shared, a knocked-over mailbox, finished, the pay split
            {
                var houses = FPSBase.City.House.All;
                var hh = houses[6];
                if (host)
                {
                    var j = jobs.NewRequest(hh, FPSBase.City.JobKind.Ditch);
                    Share("job", j != null ? j.id.ToString() : "0");
                    Share("money0", F(eco.Money));
                }
                else Share("money0", F(eco.Money));
                yield return Sync("job-offered");
                int jid = int.Parse(File.ReadAllText(Path.Combine(dir, "host.val.job")));
                if (!host)
                {
                    yield return Expect(() => jobs.ById(jid) != null, 6f, "the new customer's text shows on your phone");
                    var j = jobs.ById(jid);
                    if (j != null) jobs.Accept(j, true);
                    yield return Expect(() => jobs.ById(jid) != null && jobs.ById(jid).state == FPSBase.City.JobState.Accepted && jobs.ById(jid).shared, 6f, "you take it for the crew (the host says it's taken)");
                }
                yield return Sync("job-accepted");
                var jj = jobs.ById(jid);
                if (host)
                {
                    yield return Expect(() => jj != null && jj.state == FPSBase.City.JobState.Accepted && jj.shared && jj.owner != net.MyId, 4f, "your friend took the job for the crew", () => jj != null ? $"{jj.state}, shared {jj.shared}, by {jj.ownerName}" : "gone");
                    yield return Expect(() => GameObject.Find($"Job stakes: {hh.Address}") != null, 4f, "it's marked out on your game too");
                }
                else
                {
                    yield return Expect(() => GameObject.Find($"Job stakes: {hh.Address}") != null, 4f, "it's marked out on your game");
                    // the friend bumps the mailbox
                    var box = hh.Part("mailbox");
                    if (box != null) jobs.Damage(hh, box, "Dump Truck");
                }
                yield return Sync("bumped");
                Quaternion boxRot = hh.mailbox != null ? hh.mailbox.localRotation : Quaternion.identity;
                yield return Expect(() => jobs.ById(jid) != null && jobs.ById(jid).hits.Contains("mailbox") && jobs.ById(jid).damage > 0.05f, 6f, "the knocked-over mailbox is on the job's bill (both games)", () => jobs.ById(jid) != null ? $"damage {jobs.ById(jid).damage:P0}" : "gone");
                yield return Expect(() => hh.mailbox != null && hh.Part("mailbox") != null && hh.Part("mailbox").Broken, 6f, "and the mailbox lies knocked over");
                // the friend digs the trench (the host's game checks it)
                if (!host && jj != null) DigTrench(town, jj);
                yield return Sync("trenched");
                if (host && jj != null)
                    yield return Expect(() => { jobs.Check(jj); return jj.ready; }, 10f, "the trench your friend dug passes on your game (the one that keeps the jobs)", () => jj.status);
                yield return Sync("ready");
                if (!host && jj != null)
                {
                    yield return Expect(() => jobs.ById(jid).ready, 6f, "your phone says it's ready to finish");
                    jobs.Finish(jobs.ById(jid));
                }
                yield return Sync("finished");
                float m0 = P(File.ReadAllText(Path.Combine(dir, $"{role}.val.money0")));
                var fj = jobs.ById(jid);
                float pay = fj != null ? fj.pay : 0f, dmg = fj != null ? fj.damage : 0f;
                float share = pay * (1f - dmg) / crew;
                yield return Expect(() => jobs.ById(jid) != null && jobs.ById(jid).state == FPSBase.City.JobState.Paid, 6f, "the job is paid");
                yield return Expect(() => Mathf.Abs(eco.Money - m0 - share) < 2f || eco.Unlimited, 6f, $"you get your share of the pay (1/{crew}), less the damage", () => $"got ${eco.Money - m0:N0}, expected ${share:N0} of ${pay:N0}");
            }
            yield return Sync("job-done");

            // ---------------- towing: the host hitches a trailer to their dump truck and drives off
            {
                if (host)
                {
                    dealer.DevDeliver(truckL); yield return Frames(5);
                    var tk = Newest(typeof(DumpPickup)) as DumpPickup;
                    dealer.DevDeliver(tiltL); yield return Frames(5);
                    Trailer tr = null; foreach (var t in Trailer.All) if (t != null && t.NetId >= NetSession.SpawnIdBase && t.NetMine) tr = t;
                    if (tk == null || tr == null) Fail("bought a dump truck and a tilt trailer to tow");
                    else
                    {
                        var trb = tk.GetComponent<Rigidbody>();
                        trb.isKinematic = true; tk.transform.SetPositionAndRotation(new Vector3(-150f, 401f, 120f), Quaternion.identity); trb.position = tk.transform.position; trb.rotation = Quaternion.identity; trb.isKinematic = false;
                        Hitch hitch = null; foreach (var hc in tk.GetComponentsInChildren<Hitch>()) if (hc.type == HitchType.Pintle) hitch = hc;
                        tr.Body.isKinematic = true;
                        tr.transform.SetPositionAndRotation(tk.transform.position - Vector3.forward * 7f, Quaternion.identity);
                        tr.transform.position += hitch.transform.position - tr.couplerPoint.position; tr.Body.position = tr.transform.position;
                        tr.Body.isKinematic = false;
                        Physics.SyncTransforms();
                        tr.Couple(hitch, true);
                        yield return Frames(60);
                        tk.Interact(Me);
                        yield return Frames(10);
                        Vector3 t0p = tr.transform.position;
                        Controls.TestHeld[GameAction.DriveForward] = 0.6f;
                        yield return Seconds(5f);
                        Controls.TestHeld.Clear();
                        yield return Seconds(4f);
                        Info($"towed the trailer {Vector3.Distance(t0p, tr.transform.position):0.0} m");
                        Check(Vector3.Distance(t0p, tr.transform.position) > 5f, "the host towed the trailer away");
                        Share("tow", tr.NetId.ToString());
                        Share("towpos", V(tr.transform.position));
                        Share("towtruck", tk.NetId.ToString());
                        Share("towtruckpos", V(tk.transform.position));
                    }
                }
                yield return Sync("towed");
                if (!host)
                {
                    int tid = int.Parse(File.ReadAllText(Path.Combine(dir, "host.val.tow")));
                    Vector3 tp = PV(File.ReadAllText(Path.Combine(dir, "host.val.towpos")));
                    int kid = int.Parse(File.ReadAllText(Path.Combine(dir, "host.val.towtruck")));
                    Vector3 kp = PV(File.ReadAllText(Path.Combine(dir, "host.val.towtruckpos")));
                    yield return Expect(() => ById(kid) != null && Vector3.Distance(ById(kid).transform.position, kp) < 0.2f, 6f, "the host's dump truck is where they drove it", () => ById(kid) != null ? $"{Vector3.Distance(ById(kid).transform.position, kp):0.00} m off" : "none");
                    yield return Expect(() => TrailerById(tid) != null && Vector3.Distance(TrailerById(tid).transform.position, tp) < 0.2f, 6f, "and the trailer they towed is behind it", () => TrailerById(tid) != null ? $"{Vector3.Distance(TrailerById(tid).transform.position, tp):0.00} m off" : "none");
                    yield return Expect(() => TrailerById(tid) != null && TrailerById(tid).Hitched != null, 4f, "hitched to it");
                }
                yield return Sync("tow-checked");

                // the deck: the host (who runs the trailer) tilts it, then the friend levels it from the ground
                {
                    int tid = int.Parse(File.ReadAllText(Path.Combine(dir, "host.val.tow")));
                    var dt = TrailerById(tid);
                    if (host && dt != null) dt.SetDeckTilt(true);
                    if (!host)
                    {
                        float t0 = Time.unscaledTime;
                        yield return Expect(() => dt != null && dt.DeckTilt > 1.5f, 1.5f, "the host tilts the deck: it starts tilting on your game straight away", () => dt != null ? $"{dt.DeckTilt:0.0}° after {Time.unscaledTime - t0:0.00} s" : "no trailer");
                        Info($"deck started moving here {Time.unscaledTime - t0:0.00} s after the host worked it");
                    }
                    yield return Seconds(4f);
                    yield return Sync("deck-down");
                    if (!host)
                    {
                        if (dt != null) dt.SetDeckTilt(false);
                        yield return Seconds(2f);
                        Check(dt != null && dt.TiltTarget < 0.5f && dt.DeckTilt < dt.tiltMax - 2f, $"you level the deck of a trailer on the host's truck: it keeps going on your game ({(dt != null ? dt.DeckTilt : -1f):0.0}°)");
                    }
                    else
                    {
                        float t0 = Time.unscaledTime;
                        yield return Expect(() => dt != null && dt.TiltTarget < 0.5f && dt.DeckTilt < dt.tiltMax - 1.5f, 2f, "the friend levels the deck: it moves on your game straight away", () => dt != null ? $"{dt.DeckTilt:0.0}°, target {dt.TiltTarget:0}" : "no trailer");
                        Info($"deck started levelling here {Time.unscaledTime - t0:0.00} s after the friend worked it");
                    }
                    yield return Seconds(4f);
                    yield return Sync("deck-up");
                    Check(dt != null && dt.DeckTilt < 0.5f, $"the deck ends level on your game ({(dt != null ? dt.DeckTilt : -1f):0.0}°)");
                }
                if (host) { foreach (var v in VehicleBase.All) if (v != null && v.Occupied) { v.Exit(); break; } yield return Frames(10); }
            }
            yield return Sync("tow-done");

            // ---------------- both jump in the same machine at once: one gets it, and both games agree who
            {
                int pid = int.Parse(File.ReadAllText(Path.Combine(dir, "host.val.pickup")));
                var pk = ById(pid);
                if (pk != null)
                {
                    var spot = pk.transform.position + pk.transform.right * 2.5f;
                    Me.PlaceAt(spot, 0f);
                }
                yield return Sync("race-ready");
                if (pk != null) pk.Interact(Me);
                yield return Seconds(3f);
                Share("race", pk != null && pk.Occupied ? "in" : "out");
                yield return Sync("race");
                string mine = File.ReadAllText(Path.Combine(dir, $"{role}.val.race")), theirs = File.ReadAllText(Path.Combine(dir, $"{other}.val.race"));
                Check(mine != theirs, $"one of you gets the seat (you: {mine}, them: {theirs})");
                if (pk != null) Check(pk.Occupied ? !pk.NetRemote : pk.NetRemote, $"and your game agrees who runs it (you're {(pk.Occupied ? "in" : "out")}, remote {pk.NetRemote})");
                if (pk != null && pk.Occupied) pk.Exit();
                yield return Seconds(1f);
            }
            yield return Sync("race-done");

            // ---------------- the friend leaves and comes back
            {
                int tid = int.Parse(File.ReadAllText(Path.Combine(dir, "join.val.truck")));
                if (!host)
                {
                    net.Leave();
                    yield return Expect(() => !NetSession.InSession, 4f, "you left the game");
                    yield return Expect(() => GameUI.Instance != null && GameUI.Instance.InMainMenu, 10f, "and you're back at the main menu (it was the host's world)");
                    yield return Frames(30);
                    Refresh();
                }
                yield return Sync("left");
                if (host)
                {
                    yield return Expect(() => net.CrewSize == crew - 1, 6f, "your friend left: one fewer in the game");
                    yield return Expect(() => new List<(string, Vector3, float)>(net.OtherPlayers()).Count == crew - 2, 4f, "their player is gone");
                    yield return Expect(() => ById(tid) != null && !ById(tid).NetRemote, 4f, "the truck they bought runs on your game now");
                    // the host keeps working while they're gone
                    Vector3 pz = new Vector3(80f, 0f, -150f);
                    for (int i = 0; i < 10; i++) DigSite.DigAnywhere(new Vector3(pz.x + i * 0.4f, site.SurfaceY(pz) - 0.8f, pz.z), 0.6f, 3f);
                    site.Flush(99999);
                    Share("dig2", F(site.SurfaceY(pz + Vector3.right * 2f)));
                    var pk = ById(int.Parse(File.ReadAllText(Path.Combine(dir, "host.val.pickup"))));
                    if (pk != null) { var rb = pk.GetComponent<Rigidbody>(); rb.isKinematic = true; pk.transform.position += Vector3.right * 4f; rb.position = pk.transform.position; rb.isKinematic = false; yield return Seconds(2f); Share("pk2", V(pk.transform.position)); }
                }
                yield return Sync("while-away");
                if (!host) { net.JoinLan(); yield return Expect(() => NetSession.InSession, 15f, "you joined again"); yield return Seconds(2f); }
                yield return Sync("rejoined");
                yield return Expect(() => net.CrewSize == crew, 8f, "everyone in the game again");
                if (!host)
                {
                    var pk = ById(int.Parse(File.ReadAllText(Path.Combine(dir, "host.val.pickup"))));
                    Vector3 p2 = PV(File.ReadAllText(Path.Combine(dir, "host.val.pk2")));
                    yield return Expect(() => pk != null && pk.NetRemote && Vector3.Distance(pk.transform.position, p2) < 0.8f, 8f, "the host's pickup is where they moved it, and runs on their game", () => pk != null ? $"remote {pk.NetRemote}, {Vector3.Distance(pk.transform.position, p2):0.00} m off" : "none");
                    var tk = ById(tid);
                    yield return Expect(() => tk != null && tk.NetRemote, 8f, "the truck you bought before is run by the host now (it was theirs while you were away)", () => tk != null ? $"remote {tk.NetRemote}" : "none");
                }
                else
                {
                    var tk = ById(tid);
                    yield return Seconds(3f);
                    Check(tk != null && !tk.NetRemote, $"the host still runs the truck after your friend comes back (remote {tk?.NetRemote})");
                }
            }
            yield return Sync("rejoin-checked");

            // ---------------- every machine and trailer: both games agree who runs it, and where it is
            {
                yield return Seconds(2f);
                var sb = new StringBuilder();
                foreach (var v in VehicleBase.All) if (v != null && v.NetId != 0) sb.Append($"{v.NetId}={(v.NetRemote ? "R" : "L")}@{V(v.transform.position)}|");
                foreach (var t in Trailer.All) if (t != null && t.NetKey != 0) sb.Append($"t{t.NetKey}={(t.NetRemote ? "R" : "L")}@{V(t.transform.position)}|");
                Share("ground", GroundNow());
                Share("census", sb.ToString());
                yield return Sync("census");
                string gd = GroundDiff(File.ReadAllText(Path.Combine(dir, $"{role}.val.ground")), File.ReadAllText(Path.Combine(dir, $"{other}.val.ground")));
                Check(gd == null, $"the ground is the same on both games (the mine and the town yards){(gd != null ? ": " + gd : "")}");
                var mine = Census(File.ReadAllText(Path.Combine(dir, $"{role}.val.census")));
                var theirs = Census(File.ReadAllText(Path.Combine(dir, $"{other}.val.census")));
                int both = 0, neither = 0, missing = 0, far = 0; string bad = "";
                foreach (var kv in mine)
                {
                    if (!theirs.TryGetValue(kv.Key, out var t)) { missing++; bad += $" {kv.Key} only here;"; continue; }
                    if (kv.Value.local && t.local) { both++; bad += $" {kv.Key} run by both;"; }
                    if (!kv.Value.local && !t.local) { neither++; bad += $" {kv.Key} run by nobody;"; }
                    if (Vector3.Distance(kv.Value.p, t.p) > 1.0f) { far++; bad += $" {kv.Key} {Vector3.Distance(kv.Value.p, t.p):0.0} m apart;"; }
                }
                foreach (var kv in theirs) if (!mine.ContainsKey(kv.Key)) { missing++; bad += $" {kv.Key} only there;"; }
                Info($"{mine.Count} machines and trailers here, {theirs.Count} there");
                Check(missing == 0, $"every machine and trailer is on both games{(missing > 0 ? ":" + bad : "")}");
                Check(both == 0 && neither == 0, $"each one is run by exactly one game{(both + neither > 0 ? ":" + bad : "")}");
                Check(far == 0, $"and they're in the same place on both{(far > 0 ? ":" + bad : "")}");
            }
            yield return Sync("census-done");

            // ---------------- the host saves, closes the game, hosts the saved world again; the friend joins it
            {
                if (host)
                {
                    string err = SaveGame.Save("net bot world", SaveGame.Mode.Multiplayer);
                    Check(err == null, $"the host saves the multiplayer world ({err ?? "ok"})");
                    var info = SaveGame.List(SaveGame.Mode.Multiplayer).Find(x => x.name == "net bot world");
                    Share("save", info != null ? info.path : "");
                    Share("saved-census", CensusNow(true));
                    yield return Seconds(1f);
                    net.Leave();
                }
                yield return Sync("closed");
                if (!host)
                {
                    yield return Expect(() => !NetSession.InSession, 10f, "the host closed the game: you're out");
                    yield return Expect(() => GameUI.Instance != null && GameUI.Instance.InMainMenu, 10f, "back at the main menu");
                    yield return Frames(30);
                    Refresh();
                }
                if (host)
                {
                    string path = File.ReadAllText(Path.Combine(dir, "host.val.save"));
                    string loadErr = "never finished";
                    yield return SaveGame.Load(path, e => loadErr = e);
                    yield return Frames(30);
                    Check(loadErr == null, $"the host loads the saved world ({loadErr ?? "ok"})");
                    net.Host();
                    yield return Expect(() => NetSession.InSession && net.IsHost, 5f, "and hosts it");
                    try { File.Delete(path); } catch { }
                }
                yield return Sync("rehosted");
                if (!host) { net.JoinLan(); yield return Expect(() => NetSession.InSession, 15f, "you join the host's saved world"); }
                yield return Expect(() => GameUI.Instance != null && !GameUI.Instance.InMainMenu, 10f, "in the world");
                yield return Sync("rejoined2");
                yield return Seconds(3f);
                Share("ground2", GroundNow());
                Share("census2", CensusNow(false));
                yield return Sync("census2");
                string gd2 = GroundDiff(File.ReadAllText(Path.Combine(dir, $"{role}.val.ground2")), File.ReadAllText(Path.Combine(dir, $"{other}.val.ground2")));
                Check(gd2 == null, $"the saved world's ground is the same on both games{(gd2 != null ? ": " + gd2 : "")}");
                if (!host)
                {
                    var mine = Census(File.ReadAllText(Path.Combine(dir, "join.val.census2")));
                    var theirs = Census(File.ReadAllText(Path.Combine(dir, "host.val.census2")));
                    int missing = 0, far = 0, owners = 0; string bad = "";
                    foreach (var kv in theirs)
                    {
                        if (!mine.TryGetValue(kv.Key, out var m)) { missing++; bad += $" {kv.Key} missing;"; continue; }
                        if (m.local == kv.Value.local) { owners++; bad += $" {kv.Key} {(m.local ? "run by both" : "run by nobody")};"; }
                        if (Vector3.Distance(m.p, kv.Value.p) > 1f) { far++; bad += $" {kv.Key} {Vector3.Distance(m.p, kv.Value.p):0.0} m apart;"; }
                    }
                    foreach (var kv in mine) if (!theirs.ContainsKey(kv.Key)) { missing++; bad += $" {kv.Key} extra here;"; }
                    Check(missing == 0 && owners == 0 && far == 0, $"the saved world's machines and trailers match on both games ({theirs.Count}){bad}");
                    float hp1 = P(File.ReadAllText(Path.Combine(dir, "host.val.p1")));
                    Check(Mathf.Abs(site.SurfaceY(p1 + new Vector3(5f, 0f, 5f)) - hp1) < 0.08f, $"the ground dug at the start is still dug ({site.SurfaceY(p1 + new Vector3(5f, 0f, 5f)):0.00} vs {hp1:0.00})");
                }
            }
            yield return Sync("saved-world-done");

            // ---------------- the host closes the game
            if (host) { yield return Seconds(1f); net.Leave(); }
            if (!host)
            {
                yield return Expect(() => !NetSession.InSession, 10f, "the host closed the game: you're out");
                yield return Expect(() => GameUI.Instance != null && GameUI.Instance.InMainMenu, 10f, "and back at the main menu, with a message why");
            }
            yield return End();
        }

        /// <summary>Every machine and trailer: who runs it, where it is. `keys`: by listing and place (ids change on load).</summary>
        static string CensusNow(bool keys)
        {
            var sb = new StringBuilder();
            foreach (var v in VehicleBase.All) if (v != null && v.NetId != 0) sb.Append($"{v.NetId}={(v.NetRemote ? "R" : "L")}@{V(v.transform.position)}|");
            foreach (var t in Trailer.All) if (t != null && t.NetKey != 0) sb.Append($"t{t.NetKey}={(t.NetRemote ? "R" : "L")}@{V(t.transform.position)}|");
            return sb.ToString();
        }

        void Mark2(string step) => File.WriteAllText(Path.Combine(dir, $"{role}.2.{step}"), "");
        IEnumerator Wait2(string step, float timeout = 90f)
        {
            string f = Path.Combine(dir, $"join2.{step}");
            float t0 = Time.realtimeSinceStartup;
            while (!File.Exists(f)) { if (Time.realtimeSinceStartup - t0 > timeout) { Fail($"waited too long for the third player ({step})"); yield break; } yield return null; }
        }

        /// <summary>The third player: joins, watches, and at the end checks every machine is where the host has it.</summary>
        IEnumerator Observer()
        {
            var net = NetSession.Instance;
            string H(string f) => Path.Combine(dir, "host." + f);
            float t0 = Time.realtimeSinceStartup;
            while (!File.Exists(H("hosted")) && Time.realtimeSinceStartup - t0 < 120f) yield return null;
            yield return Seconds(2f);
            net.JoinLan();
            yield return Expect(() => NetSession.InSession && !net.IsHost, 20f, "the third player joins the game");
            Mark("in");
            yield return Expect(() => net.CrewSize == crew, 15f, $"all {crew} players are in", () => $"crew {net.CrewSize}");
            yield return Expect(() => new List<(string, Vector3, float)>(net.OtherPlayers()).Count == crew - 1, 10f, "and you see both the others");
            // watch until the census
            t0 = Time.realtimeSinceStartup;
            while (!File.Exists(H("val.census")) && Time.realtimeSinceStartup - t0 < 600f) yield return null;
            yield return Seconds(1f);
            var mine = Census(CensusNow(false));
            var theirs = Census(File.ReadAllText(H("val.census")));
            int missing = 0, far = 0, owners = 0; string bad = "";
            foreach (var kv in theirs)
            {
                if (!mine.TryGetValue(kv.Key, out var m)) { missing++; bad += $" {kv.Key} missing;"; continue; }
                if (m.local) { owners++; bad += $" {kv.Key} runs here too;"; }
                if (Vector3.Distance(m.p, kv.Value.p) > 1.0f) { far++; bad += $" {kv.Key} {Vector3.Distance(m.p, kv.Value.p):0.0} m apart;"; }
            }
            Info($"third player sees {mine.Count} machines and trailers, the host {theirs.Count}");
            Check(missing == 0, $"the third player has every machine and trailer{(missing > 0 ? bad : "")}");
            Check(owners == 0, $"none of them run on the third player's game (they never got in one){(owners > 0 ? bad : "")}");
            Check(far == 0, $"and they're where the host has them{(far > 0 ? bad : "")}");
            string gd = null;
            for (int k = 0; k < 20 && !File.Exists(H("val.ground")); k++) yield return Seconds(0.2f);
            if (File.Exists(H("val.ground"))) gd = GroundDiff(GroundNow(), File.ReadAllText(H("val.ground")), 0.12f); // (read a second later: dug walls are still settling)
            Check(File.Exists(H("val.ground")) && gd == null, $"the third player's ground matches the host's{(gd != null ? ": " + gd : "")}");
            // the host closes the game (to load the save)
            yield return Expect(() => !NetSession.InSession, 600f, "the host closed the game: you're out");
            Mark("done");
            Flush();
            log.AppendLine(fails == 0 ? $"ALL PASSED ({passes})" : $"{fails} FAILED ({passes} passed)");
            Flush();
            yield return Seconds(1f);
            Application.Quit();
        }

        static void MakePad()
        {
            if (GameObject.Find("Bot pad") != null) return;
            var pad = GameObject.CreatePrimitive(PrimitiveType.Cube);
            pad.name = "Bot pad"; pad.transform.position = new Vector3(-150f, 399.5f, 150f); pad.transform.localScale = new Vector3(80f, 1f, 300f);
            Physics.SyncTransforms();
        }

        /// <summary>The ground's height on a grid over where the bots dig (the mine and three town yards).</summary>
        static string GroundNow()
        {
            var sb = new StringBuilder();
            var site = DigSite.Instance;
            for (float x = 20f; x <= 95f; x += 1f) for (float z = -180f; z <= -140f; z += 1f) sb.Append(F(site.SurfaceY(new Vector3(x, 0f, z)))).Append(';');
            DigSite town = null; foreach (var g in DigSite.All) if (g != site && !g.countryTile) town = g;
            if (town != null)
                foreach (int hi in new[] { 6, 10, 11 })
                {
                    var h = FPSBase.City.House.All[hi];
                    for (float lx = -10.5f; lx <= 10.5f; lx += 0.75f) for (float lz = 0.5f; lz <= 20f; lz += 0.75f) sb.Append(F(town.SurfaceY(h.Local(lx, lz)))).Append(';');
                }
            return sb.ToString();
        }
        static string GroundDiff(string a, string b, float tol = 0.06f)
        {
            var la = PJ(a); var lb = PJ(b);
            if (la.Count != lb.Count) return $"different sizes {la.Count}/{lb.Count}";
            int off = 0; float worst = 0f;
            for (int i = 0; i < la.Count; i++) { float d = Mathf.Abs(la[i] - lb[i]); if (d > tol) off++; worst = Mathf.Max(worst, d); }
            return off == 0 ? null : $"{off} of {la.Count} points differ, worst {worst:0.00} m";
        }

        static Dictionary<string, (bool local, Vector3 p)> Census(string s)
        {
            var d = new Dictionary<string, (bool, Vector3)>();
            foreach (var e in s.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int eq = e.IndexOf('='), at = e.IndexOf('@');
                d[e.Substring(0, eq)] = (e[eq + 1] == 'L', PV(e.Substring(at + 1)));
            }
            return d;
        }

        /// <summary>One player drives a pickup about; the other's copy has to follow it and stop in the same place.</summary>
        IEnumerator DriveAndWatch(int id, bool driver, string who)
        {
            var pk = ById(id) as DumpPickup;
            if (pk == null) { Fail($"the pickup {id} is on this game"); yield break; }
            if (driver)
            {
                var me = Me;
                // on a slow connection the other player getting out takes a moment to arrive: wait for the seat
                // to be free, as a player would
                for (float w = 0f; w < 6f && pk.NetRemoteDriven; w += Time.unscaledDeltaTime) yield return null;
                var prb = pk.GetComponent<Rigidbody>();
                prb.isKinematic = true;
                pk.transform.SetPositionAndRotation(new Vector3(who == "host" ? -175f : -125f, 401f, 20f), Quaternion.identity);
                prb.position = pk.transform.position; prb.rotation = Quaternion.identity;
                prb.isKinematic = false; prb.linearVelocity = Vector3.zero;
                Physics.SyncTransforms();
                yield return Seconds(1.5f);
                me.PlaceAt(pk.transform.position + pk.transform.right * 2.5f, 0f);
                yield return Frames(5);
                pk.Interact(me);
                yield return Frames(20);
                Check(pk.Occupied && !pk.NetRemote, $"{who}: in the pickup, running it");
                Controls.TestHeld[GameAction.DriveForward] = 0.5f;
                yield return Seconds(1.5f);
                Share($"moving-{who}", "1");
                yield return Seconds(3.5f);
                Share($"rev-{who}", "1");
                Info($"{who} drove the pickup at {pk.GetComponent<Rigidbody>().linearVelocity.magnitude:0.0} m/s");
                Controls.TestHeld.Clear(); Controls.TestHeld[GameAction.DriveBack] = 0.6f;
                yield return Seconds(1.5f);
                Controls.TestHeld.Clear();
                yield return Seconds(3f);
                Share($"stop-{who}", V(pk.transform.position) + "|" + F(pk.transform.eulerAngles.y));
                yield return Wait($"seen-{who}", 30f);
                pk.Exit();
                yield return Frames(20);
                Mark($"out-{who}");
            }
            else
            {
                yield return Get($"moving-{who}");
                yield return Expect(() => pk.NetRemote && pk.NetRemoteDriven, 4f, $"{who} drives the pickup: your copy is theirs and shows them driving", () => $"remote {pk.NetRemote}, driven {pk.NetRemoteDriven}");
                yield return Expect(() => pk.GetComponent<Rigidbody>().isKinematic, 2f, "your copy has no physics of its own (it follows theirs)");
                // how smoothly it moves on your screen while they drive straight on
                var speeds = new List<float>();
                Vector3 last = pk.transform.position;
                string revFile = Path.Combine(dir, $"{other}.val.rev-{who}");
                float tw = Time.realtimeSinceStartup;
                yield return null;
                while (!File.Exists(revFile) && Time.realtimeSinceStartup - tw < 10f)
                {
                    float dt = Mathf.Max(Time.unscaledDeltaTime, 1e-4f);
                    speeds.Add(Vector3.Distance(pk.transform.position, last) / dt);
                    last = pk.transform.position;
                    yield return null;
                }
                if (speeds.Count > 20)
                {
                    speeds.RemoveRange(0, speeds.Count / 6); // (still catching up to speed)
                    var sorted = new List<float>(speeds); sorted.Sort();
                    float med = sorted[sorted.Count / 2];
                    int stalls = 0, lurches = 0;
                    foreach (var v in speeds) { if (v < med * 0.3f) stalls++; if (v > med * 2.2f) lurches++; }
                    float sf = stalls / (float)speeds.Count, lf = lurches / (float)speeds.Count;
                    Check(med > 0.5f && sf < 0.04f && lf < 0.04f, $"it moves smoothly on your screen while {who} drives (median {med:0.0} m/s, {sf:P0} of frames stalled, {lf:P0} lurched, {speeds.Count} frames)");
                }
                else Fail($"watched {who} drive ({speeds.Count} frames)");
                yield return Get($"stop-{who}");
                var parts = (got ?? "0,0,0|0").Split('|');
                Vector3 sp = PV(parts[0]); float yaw = P(parts[1]);
                yield return Expect(() => Vector3.Distance(pk.transform.position, sp) < 0.25f && Mathf.Abs(Mathf.DeltaAngle(pk.transform.eulerAngles.y, yaw)) < 3f, 6f,
                    $"it stops where {who} stopped it", () => $"{Vector3.Distance(pk.transform.position, sp):0.00} m, {Mathf.DeltaAngle(pk.transform.eulerAngles.y, yaw):0.0}° off");
                Mark($"seen-{who}");
                yield return Wait($"out-{who}", 30f);
                yield return Expect(() => !pk.NetRemoteDriven, 4f, $"{who} got out: nobody's driving it");
            }
            yield return Sync($"drive-{who}");
        }

        /// <summary>Dig a job's trench out to its depth across its width (as an excavator would).</summary>
        static void DigTrench(DigSite town, FPSBase.City.Job j)
        {
            if (town == null) return;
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
            town.Flush(99999);
        }

        // ------------------------------------------------------------------ out in the country (NETBOT_SCRIPT=country)

        /// <summary>(Nov 28 2026, "sync all the water and dirt outside of the gold mine area in multiplayer", "in mutli player there are these
        /// weird towers appearing and i cant see his dirt yet accurately") on a made map: the host digs and dams a river far out in the
        /// country while the friend is somewhere else in the country; the friend sees the digging as dug (no towers, their own ground
        /// round them as the host has it), without making and dropping pieces over and over, and the water backed up behind the dam and
        /// the river dry below; walking there, the water's as the host left it.</summary>
        IEnumerator Country()
        {
            var net = NetSession.Instance;
            static float SY(Vector3 q) { var s = DigSite.At(q); return s != null && s.Contains(q) ? s.SurfaceY(q) : -999f; }
            string Grid(Vector3 c)
            {
                var sb = new StringBuilder();
                for (int j = -10; j <= 10; j++) for (int i = -10; i <= 10; i++) sb.Append(F(SY(c + new Vector3(i * 2.5f, 0f, j * 2.5f)))).Append(';');
                return sb.ToString();
            }
            string Dbg(Vector3 c)
            {
                var sb = new StringBuilder();
                for (int j = -10; j <= 10; j++) for (int i = -10; i <= 10; i++) { var q = c + new Vector3(i * 2.5f, 0f, j * 2.5f); var s = DigSite.At(q); sb.Append(s != null && s.countryTile ? s.name.Replace("Country Ground ", "") + " " + s.NetDebugAt(q) : "-").Append(';'); }
                return sb.ToString();
            }
            static (float worst, int towers, int n) GridDiff(string a, string b)
            {
                var x = a.Split(';'); var y = b.Split(';'); float w = 0f; int t = 0, n = 0;
                for (int i = 0; i < Mathf.Min(x.Length, y.Length); i++)
                {
                    if (x[i] == "" || y[i] == "") continue;
                    float u = P(x[i]), v = P(y[i]);
                    if (u < -900f || v < -900f) continue;
                    n++; w = Mathf.Max(w, Mathf.Abs(u - v)); if (Mathf.Abs(u - v) > 0.5f) t++;
                }
                return (w, t, n);
            }
            IEnumerator StandAt(Vector3 at, float secs)
            {
                for (float t = 0f; t < secs; t += Time.deltaTime)
                {
                    if (Vector3.Distance(Me.transform.position, at) > 3f) Me.PlaceAt(VehicleDealer.GroundAt(at) + Vector3.up * 0.3f, 0f);
                    yield return null;
                }
            }
            if (host)
            {
                var ms = FPSBase.World.MapSettings.Default; ms.seed = 12345; ms.hills = 0.21f; ms.cliffs = 1f; ms.mountains = 1f; ms.rivers = 4; ms.size = 2;
                FPSBase.World.WorldGen.Generate(ms);
                yield return Frames(10);
                net.Host();
                yield return Expect(() => NetSession.InSession && net.IsHost, 5f, "the host's game is up (on a made map)");
                Mark("hosted");
            }
            else
            {
                yield return Wait("hosted");
                net.JoinLan();
                yield return Expect(() => NetSession.InSession && !net.IsHost, 20f, "joined the host's game");
            }
            yield return Sync("in");
            yield return Expect(() => FPSBase.World.WorldGen.Generated, 20f, "the host's made map is on your game");
            yield return Expect(() => GameUI.Instance != null && !GameUI.Instance.InMainMenu, 10f, "in the world");
            // the river spot (A) the host works at and the friend's spot (B), far off from it: the same on both (the same map)
            var rivers = FPSBase.World.WorldGen.Rivers;
            var gb = FPSBase.World.WorldGen.Bounds;
            int ri = -1, pj = -1; float best = float.MaxValue;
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
                    if (sc < best) { best = sc; ri = r; pj = j; }
                }
            }
            Check(ri >= 0, "a river out in the country");
            if (ri < 0) { yield return End(); yield break; }
            var rp = rivers[ri].path;
            Vector3 A = rp[pj]; Vector3 dir = rp[pj + 3] - rp[pj - 3]; dir.y = 0f; dir.Normalize();
            Vector3 side = new Vector3(dir.z, 0f, -dir.x);
            float half = rivers[ri].halfWidth;
            Vector3 B = Vector3.zero; bool gotB = false;
            for (float rr = 320f; rr < 600f && !gotB; rr += 40f)
                for (int a = 0; a < 24 && !gotB; a++)
                {
                    var q = A + Quaternion.Euler(0f, a * 15f, 0f) * Vector3.forward * rr;
                    if (q.x < gb.xMin + 90f || q.x > gb.xMax - 90f || q.z < gb.yMin + 90f || q.z > gb.yMax - 90f) continue;
                    if (FPSBase.World.WorldGen.Protected(q.x, q.z) > 0.01f || Mathf.Abs(q.x - FPSBase.World.WorldGen.HighwayX(q.z)) < 60f) continue;
                    if (FPSBase.World.WorldGen.WaterEdge(q.x, q.z) < 30f || FPSBase.World.WorldGen.Slope(q.x, q.z) > 0.25f || (DigSite.NoDigAt != null && DigSite.NoDigAt(q.x, q.z))) continue;
                    if (Vector2.Distance(new Vector2(q.x, q.z), new Vector2(30f, -120f)) < 250f) continue;
                    B = q; gotB = true;
                }
            Check(gotB, "a spot for the friend far off from the river spot");
            Info($"river {ri} at {A} (half width {half:0.0}), friend at {B}, {Vector3.Distance(A, B):0} m apart");
            yield return StandAt(host ? A + side * (half + 14f) : B, 6f);
            yield return Sync("standing");
            if (!host)
            {
                // (the friend's own pieces round them all made first)
                int m0 = -1; float still = 0f;
                for (float t = 0f; t < 40f && still < 3f; t += Time.deltaTime)
                {
                    if (FPSBase.World.CountryGround.Made != m0) { m0 = FPSBase.World.CountryGround.Made; still = 0f; } else still += Time.deltaTime;
                    yield return StandAt(B, 0f); yield return null;
                }
            }

            // ---------------- the host digs out on the bank, steadily, for a while (and the friend, far off, keeps up)
            Vector3 L0 = A + side * (half + 9f) - dir * 8f;
            int made0 = FPSBase.World.CountryGround.Made; int madeLog0 = FPSBase.World.CountryGround.MadeLog.Count;
            float worstFrame = 0f;
            if (host)
            {
                int holes = 0;
                for (float t = 0f; t < 8f; t += Time.deltaTime)
                {
                    for (int k = 0; k < 2; k++, holes++)
                    {
                        Vector3 q = L0 + dir * ((holes % 40) * 0.4f) + side * ((holes / 40) * 0.8f);
                        float y = SY(q); if (y > -900f) DigSite.DigAnywhere(new Vector3(q.x, y - 0.5f, q.z), 0.55f, 2f);
                    }
                    yield return null;
                }
                foreach (var s in DigSite.All) if (s != null && s.countryTile && s.Live) s.Flush(99999);
                Info($"dug {holes} holes on the bank");
                // (the walls it left cave in and the dirt slumps and lands a while yet: compared once it's still)
                yield return StandAt(A + side * (half + 14f), 12f);
                // (and till it is still: the slumping is spread over more frames now, and can take longer than that. Shared while it
                // still moved, the friend's ground, right by then, was held against where the host's had been)
                {
                    float SumSq() { float sm = 0f; for (int ii = 0; ii < 9; ii++) for (int jj = -2; jj <= 5; jj++) { var qq = L0 + dir * (ii * 2f) + side * (jj * 0.8f); float yy = SY(qq); if (yy > -900f) sm += yy * yy; } return sm; }
                    float lastSum = SumSq(), stillFor = 0f, waited = 0f;
                    for (; waited < 30f && stillFor < 3f; waited += 1f) { yield return StandAt(A + side * (half + 14f), 1f); float curSum = SumSq(); stillFor = Mathf.Abs(curSum - lastSum) < 0.05f ? stillFor + 1f : 0f; lastSum = curSum; }
                    Info($"the dug bank came to rest {waited:0} s after the 12 (still for {stillFor:0} s)");
                }
                foreach (var s in DigSite.All) if (s != null && s.countryTile && s.Live) s.Flush(99999);
                yield return Frames(20);
                var sb = new StringBuilder();
                for (int i = 0; i < 8; i++) { var q = L0 + dir * (i * 2f) + side * 0.8f; sb.Append(V(new Vector3(q.x, SY(q), q.z))).Append('|'); }
                Share("dug", sb.ToString());
                Share("gridA", Grid(L0)); Share("dbgA", Dbg(L0));
                {
                    var al = new List<(int, DigSite)>(); FPSBase.World.CountryGround.AliveTiles(al); var sb2 = new StringBuilder();
                    foreach (var (n, s) in al) sb2.Append(s.name).Append(s.Worked ? "*" : "").Append(' ');
                    Info($"host: sent {NetSession.TerrainSentCells} cells, read {NetSession.TerrainReadCells}, changed {DigSite.CountryMarks} itself; pieces: {sb2}");
                }
            }
            else
            {
                for (float t = 0f; t < 8f; t += Time.deltaTime) { worstFrame = Mathf.Max(worstFrame, Time.unscaledDeltaTime); yield return StandAt(B, 0f); yield return null; }
            }
            if (!host)
            {
                yield return Get("dug");
                var pts = new List<Vector3>(); foreach (var s in (got ?? "").Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries)) pts.Add(PV(s));
                string Off() { var sb = new StringBuilder(); foreach (var q in pts) sb.Append($"{SY(q) - q.y:+0.00;-0.00} "); return sb.ToString(); }
                yield return Expect(() => { if (pts.Count == 0) return false; foreach (var q in pts) if (Mathf.Abs(SY(q) - q.y) > 0.25f) return false; return true; }, 15f,
                    "the host's digging far out in the country is dug on your game, as deep", Off);
                yield return Get("gridA", 90f);
                yield return Seconds(2f);
                var (w, tw, n) = GridDiff(Grid(L0), got ?? "");
                {
                    var x = Grid(L0).Split(';'); var y = (got ?? "").Split(';'); var sb = new StringBuilder();
                    for (int i = 0; i < Mathf.Min(x.Length, y.Length) - 1; i++)
                    {
                        float u = P(x[i]), v = P(y[i]);
                        if (Mathf.Abs(u - v) > 0.05f && u > -900f) { var q = L0 + new Vector3((i % 21 - 10) * 2.5f, 0f, (i / 21 - 10) * 2.5f); var st = DigSite.At(q); sb.Append($"({q.x:0.0},{q.z:0.0}) here {u:0.00} host {v:0.00} [{(st != null ? st.name : "none")}]; "); }
                    }
                    Info("grid off at: " + sb.ToString().Replace("here -999.00", "none here"));
                    yield return Get("dbgA"); var hd = (got ?? "").Split(';'); var md = Dbg(L0).Split(';'); var sb3 = new StringBuilder();
                    for (int i = 0; i < Mathf.Min(x.Length, y.Length) - 1; i++)
                    {
                        float u = P(x[i]), v = P(y[i]);
                        if (Mathf.Abs(u - v) > 0.05f && u > -900f && i < hd.Length && i < md.Length) sb3.Append($"[{i % 21 - 10},{i / 21 - 10}] here {md[i]} | host {hd[i]}; ");
                    }
                    Info("cells: " + sb3);
                    var al = new List<(int, DigSite)>(); FPSBase.World.CountryGround.AliveTiles(al); var sb2 = new StringBuilder();
                    foreach (var (nn, s) in al) sb2.Append(s.name).Append(s.Worked ? "*" : "").Append(' ');
                    Info($"friend: read {NetSession.TerrainReadCells} cells, sent {NetSession.TerrainSentCells}, changed {DigSite.CountryMarks} itself");
                }
                Info($"(against the host's ground as it was a while ago: {n} points, worst {w:0.00} m apart)");
                int made = FPSBase.World.CountryGround.Made - made0;
                Info($"while the host dug: {made} pieces of country ground made here, worst frame {worstFrame * 1000f:0} ms");
                Check(made <= 6, $"the pieces the host digs in are made once here, not over and over ({made} made)");
                for (float t = 0f; t < 20f; t += Time.deltaTime) { yield return StandAt(B, 0f); yield return null; }
                int made2 = FPSBase.World.CountryGround.Made - made0;
                Check(made2 == made, $"and they stay put a while after, not made again ({made2 - made} more)");
                { var ml = FPSBase.World.CountryGround.MadeLog; Info($"pieces made and put to sleep here since the digging began (now {Time.time:0.0} s): {string.Join("; ", ml.GetRange(Mathf.Min(madeLog0, ml.Count), ml.Count - Mathf.Min(madeLog0, ml.Count)))}"); }
            }
            // (both read at the same moment: the host's walls cave in and its clods land a while after the digging)
            yield return Sync("grid-now");
            Share("gridN", Grid(L0)); Share("dbgN", Dbg(L0));
            yield return Sync("grid-shared");
            if (!host)
            {
                string mine = File.ReadAllText(Path.Combine(this.dir, "join.val.gridN")), theirs = File.ReadAllText(Path.Combine(this.dir, "host.val.gridN"));
                var (w, tw, n) = GridDiff(mine, theirs);
                var x = mine.Split(';'); var y = theirs.Split(';'); var md = File.ReadAllText(Path.Combine(this.dir, "join.val.dbgN")).Split(';'); var hd = File.ReadAllText(Path.Combine(this.dir, "host.val.dbgN")).Split(';');
                var sb = new StringBuilder();
                for (int i = 0; i < Mathf.Min(x.Length, y.Length) - 1; i++)
                {
                    float u = P(x[i]), v = P(y[i]);
                    if (Mathf.Abs(u - v) > 0.05f && u > -900f && v > -900f) sb.Append($"[{i % 21 - 10},{i / 21 - 10}] here {md[i]} | host {hd[i]}; ");
                }
                if (sb.Length > 0) Info("off: " + sb);
                Check(n > 150 && tw == 0 && w < 0.08f, $"the ground round it is the same on both games at the same moment: no towers ({n} points, worst {w:0.00} m apart, {tw} over half a metre)");
            }
            yield return Sync("dug-checked");

            // ---------------- the host dams the river: it backs up behind and below goes dry, on the friend's game too
            Vector3 up = rp[pj - 6], down = rp[pj + 6], farDown = rp[Mathf.Min(rp.Count - 1, pj + 110)];
            if (host)
            {
                FPSBase.World.RiverWater.Place(A);
                FPSBase.World.RiverWater.Run(40f);
                FPSBase.World.RiverWater.DepthAt(up, out _, out float top0);
                float crest = top0 + 2.5f, halfAcross = half + 12f;
                float Dam(float x, float z) { var l = new Vector3(x - A.x, 0f, z - A.z); return Mathf.Abs(Vector3.Dot(l, dir)) < 2.2f && Mathf.Abs(Vector3.Dot(l, side)) < halfAcross ? crest : -1e6f; }
                foreach (var s in DigSite.All) if (s != null && s.countryTile && s.Live) s.TestFill(A, halfAcross + 3f, halfAcross + 3f, Dam);
                FPSBase.World.RiverWater.Run(200f);
                FPSBase.World.RiverWater.DepthAt(up, out _, out float top1);
                FPSBase.World.RiverWater.DepthAt(down, out float dd, out _);
                Info($"dammed: top upstream {top0:0.00} to {top1:0.00}, {dd:0.00} m deep below, {FPSBase.World.RiverWater.Passing(ri) * 100f:0} % gets past");
                Check(top1 > top0 + 0.4f && FPSBase.World.RiverWater.Passing(ri) < 0.5f, "the host's dam backs the river up");
                Share("top1", F(top1)); Share("dd", F(dd));
                Share("damcrest", F(crest));
                yield return Seconds(4f);
                Info($"water pieces sent: {FPSBase.World.RiverWater.NetPiecesOut}");
            }
            else
            {
                bool shown0 = FPSBase.World.RiverWater.FarShownAt(ri, farDown);
                Check(shown0, "before: the river far below the host is drawn as it runs");
                yield return Get("top1", 300f); float top1 = got != null ? P(got) : 0f;
                yield return Get("damcrest"); float crest = got != null ? P(got) : 0f;
                float kt = 0f, kd = 0f;
                yield return Expect(() => FPSBase.World.RiverWater.KeptTopAt(up, out kt, out kd) && Mathf.Abs(kt - top1) < 0.3f, 15f,
                    "the water backed up behind the host's dam is on your game (far from you)", () => $"top {kt:0.00} ({kd:0.00} deep) vs host {top1:0.00}, {FPSBase.World.RiverWater.NetPiecesIn} pieces in");
                yield return Expect(() => !FPSBase.World.RiverWater.FarShownAt(ri, farDown), 10f, "and the river far below the dam is dry on your game");
                Check(Mathf.Abs(SY(A) - crest) < 0.3f, $"the dam is there on your game ({SY(A):0.00} vs {crest:0.00})");
                // ---------------- walking over there: the water's as the host left it, and stays backed up
                int ft0 = FPSBase.World.WaterSplash.FriendTouches;
                yield return StandAt(A + side * (half + 14f), 10f);
                FPSBase.World.RiverWater.Settle();
                float wt = 0f;
                yield return Expect(() => { FPSBase.World.RiverWater.DepthAt(up, out _, out wt); return Mathf.Abs(wt - top1) < 0.4f; }, 20f,
                    "walked over to the dam, the water behind it is backed up as the host has it", () => $"top {wt:0.00} vs {top1:0.00}");
                for (float t = 0f; t < 10f; t += Time.deltaTime) { yield return StandAt(A + side * (half + 14f), 0f); yield return null; }
                FPSBase.World.RiverWater.DepthAt(up, out _, out wt);
                FPSBase.World.RiverWater.DepthAt(down, out float dd, out _);
                float hdd = File.Exists(Path.Combine(this.dir, "host.val.dd")) ? P(File.ReadAllText(Path.Combine(this.dir, "host.val.dd"))) : 0f;
                Check(Mathf.Abs(wt - top1) < 0.5f && dd < hdd + 0.15f, $"and it stays so with both of you there ({wt:0.00} vs {top1:0.00}; {dd:0.00} m deep below)");
                Check(FPSBase.World.WaterSplash.FriendTouches > ft0, $"the host on foot beside you is looked at for splashes in the water on your game ({FPSBase.World.WaterSplash.FriendTouches - ft0} times)");
            }
            yield return Sync("water-checked");
            if (host) { yield return Seconds(1f); net.Leave(); }
            yield return End();
        }

        // ------------------------------------------------------------------ clod for clod (NETBOT_SCRIPT=grains)

        /// <summary>(Nov 28 2026, "i want every clod accurate if he sees it in his bucket i see it in his bucket") the host digs with the 20 t
        /// on grain dirt, lifts the bucket and holds it: the friend has every grain the host has in it, the same ones, where the host has
        /// them in it; then the host dumps it: the grains fall on the friend's game too (none made up there), and where they come to rest
        /// they're where the host has them. And clods poured out by the host are on the friend's game, the same ones in the same places.</summary>
        /// <summary>
        /// (Nov 28 2026, "hes trying to push this pile over but it wont move it just keeps respawning") The host pushes a big
        /// heap with a dozer while the friend's game settles the ground there too (as where its player stands or digs):
        /// the friend's game leaves the host's heap to the host, sends next to nothing back, the heap ends the same on
        /// both and stops moving, and nothing backs up.
        /// </summary>
        // ------------------------------------------------------------------ calling a tow (NETBOT_SCRIPT=tow)
        /// <summary>(Dec 6 2026, "my friends have to open the tow menu multiple times before it actaully opens") each player in turn looks at
        /// the host's dozer, scrolls to "Call a tow truck" and presses the real use key: the map opens to tow it on the first press.</summary>
        IEnumerator TowScript()
        {
            var net = NetSession.Instance;
            var dealer = FindFirstObjectByType<VehicleDealer>();
            var site = DigSite.Instance;
            var ui = GameUI.Instance;
            if (host)
            {
                net.Host();
                yield return Expect(() => NetSession.InSession && net.IsHost, 5f, "the host's game is up");
                Mark("hosted");
            }
            else
            {
                yield return Wait("hosted");
                net.JoinLan();
                yield return Expect(() => NetSession.InSession && !net.IsHost, 20f, "joined the host's game");
            }
            yield return Sync("in");
            yield return Expect(() => ui != null && !ui.InMainMenu, 10f, "in the world");
            Vector3 st = new Vector3(30f, 0f, -125f); st.y = site.SurfaceY(st) + 0.6f;
            if (host)
            {
                dealer.DevDeliver(Listing(dealer, "Medium Dozer")); yield return Frames(30);
                var dz0 = Newest(typeof(Bulldozer));
                var rb = dz0.GetComponent<Rigidbody>();
                rb.isKinematic = true; dz0.transform.SetPositionAndRotation(st, Quaternion.identity); rb.position = st; rb.rotation = Quaternion.identity; rb.isKinematic = false;
                Physics.SyncTransforms();
                Share("dz", dz0.NetId.ToString());
            }
            yield return Seconds(6f);
            yield return Sync("placed");
            int id;
            if (host) id = Newest(typeof(Bulldozer)).NetId; else { yield return Get("dz"); id = int.Parse(got); }
            VehicleBase dz = null;
            yield return Expect(() => (dz = ById(id)) != null, 20f, "the dozer is on this game");
            if (dz == null) { yield return End(); yield break; }
            var ins = UnityEngine.InputSystem.InputSystem.settings;
            ins.backgroundBehavior = UnityEngine.InputSystem.InputSettings.BackgroundBehavior.IgnoreFocus;
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb == null) kb = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>();
            var errors = new List<string>();
            void OnLog(string m, string stck, LogType t) { if (t == LogType.Exception || t == LogType.Error) errors.Add(m + " " + stck.Split('\n')[0]); }
            Application.logMessageReceived += OnLog;
            var pi = Me;
            foreach (var turn in new[] { "host", "join" })
            {
                yield return Sync("turn" + turn);
                if (role != turn) { yield return Sync("done" + turn); continue; }
                Vector3 c0 = dz.transform.TransformPoint(VehicleSpot.LocalBounds(dz.transform).center);
                float side = VehicleSpot.LocalBounds(dz.transform).extents.x + 1.2f;
                Vector3 me = c0 + dz.transform.right * (side + 1.5f); me.y = site.SurfaceY(me) + 0.1f;
                pi.PlaceAt(me, Quaternion.LookRotation(-dz.transform.right).eulerAngles.y);
                PlayerInteractor.AimOverride = () => new Ray(c0 + dz.transform.right * side, -dz.transform.right);
                var seen = new StringBuilder();
                for (int f = 0; f < 30; f++) { if (f % 6 == 0) seen.Append($"[{(pi.Current != null ? pi.Current.name : "-")}:{pi.Options.Count}] "); yield return null; }
                Info($"{role}: looking: {seen}");
                for (int attempt = 1; attempt <= 3; attempt++)
                {
                    int tow = -1;
                    for (int i = 0; i < pi.Options.Count; i++) if (pi.Options[i].label.StartsWith("Call a tow")) tow = i;
                    string opts = ""; foreach (var o in pi.Options) opts += $"{o.label.Split(' ')[0]}{(o.enabled ? "" : "(off: " + o.note + ")")}; ";
                    Info($"{role} try {attempt}: {pi.Options.Count} options ({opts}), tow #{tow}, panel '{ui.PanelTitle}', occupied {dz.Occupied}, remote {dz.NetRemote}, driven {dz.NetRemoteDriven}");
                    if (tow < 0) { Fail($"{role}: the look-at menu has 'Call a tow truck'"); break; }
                    pi.Selected = tow;
                    UnityEngine.InputSystem.InputSystem.QueueStateEvent(kb, new UnityEngine.InputSystem.LowLevel.KeyboardState(Controls.Get(GameAction.Interact)));
                    yield return null;
                    UnityEngine.InputSystem.InputSystem.QueueStateEvent(kb, new UnityEngine.InputSystem.LowLevel.KeyboardState());
                    var sb = new StringBuilder();
                    for (int f = 0; f < 20; f++) { if (f % 2 == 0) sb.Append($"[{ui.PanelTitle ?? "-"} tow={(ui.Towing != null ? "y" : "n")} blk={(ui.BlocksGameplay ? 1 : 0)} cur={Cursor.lockState}] "); yield return null; }
                    Info($"{role} try {attempt} frames: {sb}");
                    ScreenCapture.CaptureScreenshot(Path.Combine(dir, $"tow_{role}_{attempt}.png"));
                    yield return Frames(3);
                    bool open = ui.PanelTitle == "Map" && ui.Towing == dz;
                    Check(attempt > 1 || open, $"{role}: the first press on 'Call a tow truck' opens the map to tow the dozer (panel '{ui.PanelTitle}', towing {(ui.Towing != null ? ui.Towing.displayName : "nothing")})");
                    if (open) { Info($"{role}: opened on try {attempt}"); break; }
                    ui.ClosePanel();
                    yield return Frames(5);
                }
                ui.ClosePanel();
                PlayerInteractor.AimOverride = null;
                yield return Frames(5);
                yield return Sync("done" + turn);
            }
            Application.logMessageReceived -= OnLog;
            Check(errors.Count == 0, $"no errors ({errors.Count}{(errors.Count > 0 ? ": " + string.Join(" | ", errors.GetRange(0, Mathf.Min(3, errors.Count))) : "")})");
            yield return End();
        }

        IEnumerator PileScript()
        {
            var net = NetSession.Instance;
            var dealer = FindFirstObjectByType<VehicleDealer>();
            var site = DigSite.Instance;
            if (host)
            {
                net.Host();
                yield return Expect(() => NetSession.InSession && net.IsHost, 5f, "the host's game is up");
                Mark("hosted");
            }
            else
            {
                yield return Wait("hosted");
                net.JoinLan();
                yield return Expect(() => NetSession.InSession && !net.IsHost, 20f, "joined the host's game");
            }
            yield return Sync("in");
            yield return Expect(() => GameUI.Instance != null && !GameUI.Instance.InMainMenu, 10f, "in the world");
            Vector3 st = new Vector3(30f, 0f, -125f); st.y = site.SurfaceY(st) + 0.6f;
            Vector3 pile = st + new Vector3(0f, 0f, 7f); pile.y = site.SurfaceY(pile);
            Me.PlaceAt(VehicleDealer.GroundAt(st + new Vector3(-8f, 0f, 4f)) + Vector3.up * 0.3f, 0f);
            Bulldozer dz = null;
            if (host)
            {
                dealer.DevDeliver(Listing(dealer, "Medium Dozer")); yield return Frames(30);
                dz = Newest(typeof(Bulldozer)) as Bulldozer;
                var rb = dz.GetComponent<Rigidbody>();
                rb.isKinematic = true; dz.transform.SetPositionAndRotation(st, Quaternion.identity); rb.position = st; rb.rotation = Quaternion.identity; rb.isKinematic = false;
                Physics.SyncTransforms();
                site.Deposit(pile, new MaterialLoad(14f, 0f), 1.2f);
            }
            yield return Seconds(9f); // the heap slumps on the host and goes out
            yield return Sync("heap");
            float v0 = site.NetTestVolume(pile, 9f);
            Share("v0", v0.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
            yield return Sync("v0");
            float hv0 = float.Parse(File.ReadAllText(Path.Combine(dir, "host.val.v0")), System.Globalization.CultureInfo.InvariantCulture);
            Check(Mathf.Abs(v0 - hv0) < 0.3f && hv0 > 8f, $"the heap is on both games ({v0:0.0} m³ here, {hv0:0.0} on the host's)");
            long sent0 = NetSession.TerrainSentCells, skips0 = DigSite.NetHeldSkips;
            int worstBacklog = 0;
            if (host)
            {
                dz.Interact(Me); yield return Frames(10);
                dz.SetBlade(-0.1f);
                Controls.TestHeld[GameAction.DriveForward] = 0.6f;
                for (float t = 0f; t < 9f; t += Time.deltaTime) { worstBacklog = Mathf.Max(worstBacklog, NetSession.Backlog); yield return null; }
                Controls.TestHeld.Clear();
                dz.SetBlade(0.4f);
                yield return Seconds(1f);
                dz.Exit(); yield return Frames(10);
            }
            else
            {
                // this game settles the heap too all the while (the old fight: each undoing the other's)
                for (float t = 0f; t < 10f; t += 0.25f) { site.NetTestStir(pile, 8f); worstBacklog = Mathf.Max(worstBacklog, NetSession.Backlog); yield return Seconds(0.25f); }
            }
            yield return Sync("pushed");
            for (float t = 0f; t < 6f; t += 0.25f) { if (!host) site.NetTestStir(pile, 8f); worstBacklog = Mathf.Max(worstBacklog, NetSession.Backlog); yield return Seconds(0.25f); }
            yield return Sync("settled");
            float va = site.NetTestVolume(pile, 9f);
            long sentA = NetSession.TerrainSentCells;
            for (float t = 0f; t < 5f; t += 0.25f) { if (!host) site.NetTestStir(pile, 8f); yield return Seconds(0.25f); }
            float vb = site.NetTestVolume(pile, 9f);
            long sentB = NetSession.TerrainSentCells;
            float sum = 0f; int n = 0;
            for (float a = -3f; a <= 14f; a += 0.5f)
                for (float b = -4f; b <= 4f; b += 0.5f) { sum += site.SurfaceY(new Vector3(pile.x + b, 0f, st.z + a)); n++; }
            Share("sum", sum.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
            Share("sent", (sentA - sent0).ToString());
            Info($"{role}: sent {sentA - sent0} ground cells during the push, {sentB - sentA} in the 5 s after; left {DigSite.NetHeldSkips - skips0} cells to the friend; heap {v0:0.00} -> {va:0.00} -> {vb:0.00} m³; most messages waiting {worstBacklog}");
            yield return Sync("measured");
            float hsum = float.Parse(File.ReadAllText(Path.Combine(dir, $"{other}.val.sum")), System.Globalization.CultureInfo.InvariantCulture);
            long hsent = long.Parse(File.ReadAllText(Path.Combine(dir, $"{other}.val.sent")));
            Check(Mathf.Abs(sum - hsum) / n < 0.01f, $"the pushed heap is the same on both games (on average {Mathf.Abs(sum - hsum) / n * 100f:0.0} cm apart)");
            Check(Mathf.Abs(vb - va) < 0.15f, $"and it's stopped moving: not caving in and building back ({va:0.00} then {vb:0.00} m³)");
            if (!host)
            {
                Check(hsent > 200 && sentA - sent0 < hsent / 20 + 50, $"your game leaves the host's heap to the host: it sends next to nothing back ({sentA - sent0} cells, the host {hsent})");
                Check(Mathf.Abs(va - v0) < Mathf.Max(1.5f, v0 * 0.15f), $"no dirt made up: the heap's still about the size it was ({v0:0.0} then {va:0.0} m³)");
            }
            Check(worstBacklog == 0 && NetSession.Backlog == 0, $"nothing backs up on the way ({worstBacklog} messages waiting at most)");
            yield return Sync("done");
        }

        float digT0;
        IEnumerator GrainsScript()
        {
            var net = NetSession.Instance;
            var dealer = FindFirstObjectByType<VehicleDealer>();
            var site = DigSite.Instance;
            if (host)
            {
                net.Host();
                yield return Expect(() => NetSession.InSession && net.IsHost, 5f, "the host's game is up");
                Mark("hosted");
            }
            else
            {
                yield return Wait("hosted");
                net.JoinLan();
                yield return Expect(() => NetSession.InSession && !net.IsHost, 20f, "joined the host's game");
            }
            yield return Sync("in");
            yield return Expect(() => GameUI.Instance != null && !GameUI.Instance.InMainMenu, 10f, "in the world");
            Vector3 at = new Vector3(30f, 0f, -120f); at.y = site.SurfaceY(at);
            Me.PlaceAt(VehicleDealer.GroundAt(at + new Vector3(-6f, 0f, -8f)) + Vector3.up * 0.3f, 0f);
            MiniExcavator ex = null;
            if (host)
            {
                string exName = Environment.GetEnvironmentVariable("NETBOT_EX"); if (string.IsNullOrEmpty(exName)) exName = "20 t";
                int exL = Listing(dealer, exName); if (exL < 0) exL = Listing(dealer, "Excavator");
                Info($"host: digging with listing {exL} ({exName})");
                dealer.DevDeliver(exL); yield return Frames(5);
                ex = Newest(typeof(MiniExcavator)) as MiniExcavator;
                var rb = ex.GetComponent<Rigidbody>();
                rb.isKinematic = true; ex.transform.SetPositionAndRotation(at, Quaternion.LookRotation(Vector3.right)); rb.position = at; rb.rotation = Quaternion.LookRotation(Vector3.right);
                Physics.SyncTransforms();
                ex.fuel = ex.fuelCapacity;
                ex.SetPose(10f, -70f, 0f, 0f);
                Share("ex", ex.NetId.ToString());
            }
            int exId = ex != null ? ex.NetId : 0;
            if (!host) { yield return Get("ex"); exId = int.Parse(got ?? "0"); }
            yield return Expect(() => ById(exId) != null, 10f, "the host's excavator is on both games");
            if (!host) ex = ById(exId) as MiniExcavator;
            // (Dec 3 2026, "my friend sees my bucket is still full of clods when i dumped it") on a friend's game the machine has
            // parts the driver's has not (whoever sits in the cab is put in it there): one more, ahead of all the rest, here
            if (!host && ex != null) { var extra = new GameObject("Seated Driver (test)"); extra.transform.SetParent(ex.transform, false); extra.transform.SetAsFirstSibling(); new GameObject("Rig").transform.SetParent(extra.transform, false); }
            yield return Sync("placed");
            // ---------------- dig a bucketful and lift it
            if (host)
            {
                ex.TestControl(new MiniExcavator.Inputs());
                for (int i = 0; i < 20; i++) yield return new WaitForFixedUpdate();
                digT0 = Time.realtimeSinceStartup; NetSession.GrainBytesOut = 0;
                Check(ex.GrainMode, "with a friend in the game the bucket's on grain dirt");
                for (float t = 0f; t < 6f && !site.IsUnderground(ex.bucketTip.position + Vector3.down * 0.25f * ex.sizeScale); t += Time.deltaTime) { ex.TestControl(new MiniExcavator.Inputs { boom = -1f }); yield return null; }
                for (float t = 0f; t < 5f && ex.GrainToolNow != null && ex.GrainToolNow.Inside * FPSBase.Grains.GrainSim.Vg < ex.bucketCapacity * 0.98f; t += Time.deltaTime) { ex.TestControl(new MiniExcavator.Inputs { stick = -1f, bucket = -0.6f, boom = -0.15f }); yield return null; }
                for (float t = 0f; t < 2.5f; t += Time.deltaTime) { ex.TestControl(new MiniExcavator.Inputs { bucket = -1f, boom = 1f }); yield return null; }
                ex.TestControl(new MiniExcavator.Inputs());
                yield return Seconds(2.5f);
                Info($"host: {ex.GrainToolNow?.Inside ?? 0} grains in the lifted bucket, {FPSBase.Grains.GrainNet.SentGrains} grains sent so far ({NetSession.GrainBytesOut / 1024f:0} KB in {Time.realtimeSinceStartup - digT0:0} s, {NetSession.GrainBytesOut / 1024f / Mathf.Max(1f, Time.realtimeSinceStartup - digT0):0} KB/s)");
            }
            yield return Sync("lifted");
            // both read now: the host's grains in its bucket (in the bucket's own frame), the friend's of the host's
            string BucketGrains()
            {
                var sb = new StringBuilder();
                var piv = ex != null ? ex.bucketPivot : null;
                if (piv == null) return "";
                if (host)
                {
                    var sim = FPSBase.Grains.GrainSim.I; var gt = ex.GrainToolNow;
                    if (sim == null || gt == null) return "";
                    sim.Snapshot(out var gp, out var gs);
                    var q0 = Quaternion.Inverse(gt.rot);
                    for (int i = 0; i < sim.HighWater; i++)
                    {
                        if ((gs[i] & 1u) == 0u || !sim.SlotAlive(i)) continue;
                        Vector3 l = q0 * ((Vector3)gp[i] - gt.pos);
                        // (a hand's width round the bucket's inside too, as GrainNet sends them: the ones heaped on its rim ride with it)
                        const float mg = 0.1f;
                        if (l.x > gt.capMin.x - mg && l.x < gt.capMax.x + mg && l.z > gt.capMin.z - mg && l.z < gt.capMax.z + mg && l.y > gt.capMin.y - gt.heapAbove - mg && l.y < gt.capMax.y + mg)
                            sb.Append(i).Append(':').Append(V(piv.InverseTransformPoint(gp[i]))).Append('|');
                    }
                }
                else
                {
                    var l = new List<(int slot, Vector3 p, bool carried)>(); FPSBase.Grains.GrainNet.Ghosts(l);
                    foreach (var (slot, p, carried) in l) if (carried) sb.Append(slot).Append(':').Append(V(piv.InverseTransformPoint(p))).Append('|');
                }
                return sb.ToString();
            }
            Share("bucket", BucketGrains());
            yield return Sync("bucket-shared");
            if (!host)
            {
                var mine = ParseSlots(File.ReadAllText(Path.Combine(dir, "join.val.bucket")));
                var theirs = ParseSlots(File.ReadAllText(Path.Combine(dir, "host.val.bucket")));
                int same = 0, missing = 0, over3 = 0; float worst = 0f, sum = 0f;
                foreach (var kv in theirs)
                {
                    if (!mine.TryGetValue(kv.Key, out var m)) { missing++; continue; }
                    same++; float d = Vector3.Distance(m, kv.Value); worst = Mathf.Max(worst, d); sum += d; if (d > 0.03f) over3++;
                }
                int extra = 0; foreach (var k in mine.Keys) if (!theirs.ContainsKey(k)) extra++;
                Info($"bucket: host {theirs.Count} grains, here {mine.Count}: {same} the same ones, {missing} missing, {extra} extra; apart in the bucket {(same > 0 ? sum / same : 0f):0.000} m on average, {worst:0.000} at most");
                Check(theirs.Count > 200 && missing <= theirs.Count / 50 && extra <= theirs.Count / 50, $"every grain in the host's lifted bucket is in it on your game, the same ones ({same} of {theirs.Count}; {missing} missing, {extra} extra)");
                // (the two games read a moment apart, and one or two on top of the heap may still be rolling)
                Check(same > 0 && worst < 0.08f && over3 <= 1 + same / 100, $"each where the host has it in the bucket ({over3} of {same} more than 3 cm off, at most {worst * 100f:0.0} cm)");
                Check(FPSBase.Grains.GrainNet.Streamed(exId), "the host's bucket shows its grains here, not a heap");
            }
            yield return Sync("bucket-checked");
            // ---------------- the host dumps it
            int visualBefore = DirtGrains.Live - DirtGrains.NetOwnCount;
            int maxGhosts = 0, maxVisual = 0;
            for (float t = 0f; t < 5f; t += Time.deltaTime)
            {
                if (host) ex.TestControl(new MiniExcavator.Inputs { bucket = t < 2.5f ? 0.5f : 0f, boom = 0f });
                else { maxGhosts = Mathf.Max(maxGhosts, FPSBase.Grains.GrainNet.GhostCount); maxVisual = Mathf.Max(maxVisual, DirtGrains.Live - DirtGrains.NetOwnCount); }
                yield return null;
            }
            if (host) ex.TestControl(new MiniExcavator.Inputs());
            if (!host) Check(maxVisual == 0, $"no clods made up here for the host's dump ({maxVisual})");
            yield return Seconds(1f);
            if (host) Share("left-in", (BucketGrains().Split('|').Length - 1).ToString()); // (as GrainNet sends them: rim and all)
            yield return Sync("dumped");
            if (!host)
            {
                yield return Get("left-in"); int leftIn = int.Parse(got ?? "0");
                int here = FPSBase.Grains.GrainNet.GhostsIn(exId);
                Check(here <= leftIn + 5 + leftIn / 20, $"the host's emptied bucket is empty on your game too ({here} grains still in it here, {leftIn} on theirs)");
            }
            // where the dumped grains lie still now (the host's copy and the friend's), and the ground
            string AllGrains()
            {
                var sb = new StringBuilder();
                if (host)
                {
                    var sim = FPSBase.Grains.GrainSim.I; if (sim == null) return "";
                    sim.Snapshot(out var gp, out var gs);
                    for (int i = 0; i < sim.HighWater; i++) if ((gs[i] & 1u) != 0u && (gs[i] & 2u) != 0u && sim.SlotAlive(i)) sb.Append(i).Append(':').Append(V(gp[i])).Append('|');
                }
                else
                {
                    var l = new List<(int slot, Vector3 p, bool carried)>(); FPSBase.Grains.GrainNet.Ghosts(l);
                    foreach (var (slot, p, carried) in l) sb.Append(slot).Append(':').Append(V(p)).Append('|'); // (and what's still in the bucket, as the host's list has it)
                }
                return sb.ToString();
            }
            Share("lying", AllGrains());
            yield return Sync("lying-shared");
            if (!host)
            {
                var mine = ParseSlots(File.ReadAllText(Path.Combine(dir, "join.val.lying")));
                var theirs = ParseSlots(File.ReadAllText(Path.Combine(dir, "host.val.lying")));
                int same = 0, close = 0;
                foreach (var kv in theirs) if (mine.TryGetValue(kv.Key, out var m)) { same++; if (Vector3.Distance(m, kv.Value) < 0.04f) close++; }
                Info($"dumped: the host has {theirs.Count} grains lying still, here {mine.Count}; {same} the same ones, {close} within 4 cm; most grains seen here during the dump {maxGhosts}");
                Check(maxGhosts > 200, $"the host's dump falls on your game too ({maxGhosts} grains)");
                Check(theirs.Count == 0 || close >= theirs.Count * 0.95f, $"the dumped grains lie where they lie on the host's game ({close} of {theirs.Count} within 4 cm)");
            }
            yield return Sync("dump-checked");
            // ---------------- a while after: the dumped dirt has turned into ground on the host's game, and its grains are gone here too
            {
                long b0 = NetSession.GrainBytesOut, h0 = NetSession.GrainsHeldBack;
                yield return Seconds(12f);
                int hostLeft = 0;
                if (host)
                {
                    var sim = FPSBase.Grains.GrainSim.I;
                    if (sim != null) { sim.Snapshot(out var gp, out var gs); var gt = ex.GrainToolNow; var q0 = gt != null ? Quaternion.Inverse(gt.rot) : Quaternion.identity;
                        for (int i = 0; i < sim.HighWater; i++) { if ((gs[i] & 1u) == 0u || !sim.SlotAlive(i)) continue; if (gt != null) { Vector3 l = q0 * ((Vector3)gp[i] - gt.pos); if (l.x > gt.capMin.x && l.x < gt.capMax.x && l.z > gt.capMin.z && l.z < gt.capMax.z && l.y > gt.capMin.y - gt.heapAbove && l.y < gt.capMax.y) continue; } hostLeft++; } }
                    Info($"host: {hostLeft} grains still out of the bucket 12 s after the dump; grains and clods sent {(NetSession.GrainBytesOut - b0) / 12f / 1024f:0.0} KB/s, {NetSession.GrainsHeldBack - h0} sends held back for a full link");
                }
                var G = typeof(FPSBase.Grains.GrainNet);
                Info($"{role}: grains sent {FPSBase.Grains.GrainNet.SentGrains}, gone sent {FPSBase.Grains.GrainNet.SentGone}, read {FPSBase.Grains.GrainNet.ReadGrains}, gone read {FPSBase.Grains.GrainNet.ReadGone}; still marked sent {FPSBase.Grains.GrainNet.SentCount}; writes {FPSBase.Grains.GrainNet.WriteCalls} ({FPSBase.Grains.GrainNet.WriteStale} with no new copy); sim alive {FPSBase.Grains.GrainSim.I?.AliveCount}, reads {FPSBase.Grains.GrainSim.I?.DrawReads}");
                Share("left", hostLeft.ToString());
                yield return Sync("left-shared");
                if (!host)
                {
                    int theirsLeft = int.Parse(File.ReadAllText(Path.Combine(dir, "host.val.left")));
                    var l = new List<(int slot, Vector3 p, bool carried)>(); FPSBase.Grains.GrainNet.Ghosts(l);
                    int mineLeft = 0, floating = 0;
                    foreach (var (slot, p, carried) in l)
                    {
                        if (carried) continue; mineLeft++;
                        var s = DigSite.At(p); if (s != null && s.Contains(p) && p.y > s.SurfaceY(p) + 0.5f) floating++;
                    }
                    Info($"12 s after the dump: the host has {theirsLeft} grains out, here {mineLeft} ({floating} hanging in the air)");
                    Check(mineLeft <= theirsLeft + 30 + theirsLeft / 20, $"the dumped dirt that's turned into ground on the host's game is gone from here too ({mineLeft} grains here, {theirsLeft} on theirs)");
                    Info($"({floating} of them more than half a metre over the ground: on the heap, or the machine)");
                }
                yield return Sync("left-checked");
            }
            // ---------------- clods: the host pours some out
            Vector3 pourAt = at + new Vector3(-4f, 3f, 4f);
            if (host) DirtGrains.Pour(pourAt, new MaterialLoad(0.4f, 0f), null);
            yield return Seconds(0.6f);
            yield return Sync("poured");
            string Clods()
            {
                var sb = new StringBuilder(); var l = new List<(uint id, Vector3 p)>();
                if (host) DirtGrains.NetOwn(l); else DirtGrains.NetGhosts(l);
                foreach (var (id, p) in l) sb.Append(id).Append(':').Append(V(p)).Append('|');
                return sb.ToString();
            }
            Share("clods", Clods());
            yield return Sync("clods-shared");
            if (!host)
            {
                var mine = ParseSlots(File.ReadAllText(Path.Combine(dir, "join.val.clods")));
                var theirs = ParseSlots(File.ReadAllText(Path.Combine(dir, "host.val.clods")));
                int same = 0; float worst = 0f;
                foreach (var kv in theirs) if (mine.TryGetValue(kv.Key, out var m)) { same++; worst = Mathf.Max(worst, Vector3.Distance(m, kv.Value)); }
                Info($"clods: host {theirs.Count} in the air or rolling, here {mine.Count}, {same} the same ones, at most {worst:0.00} m apart (read a frame or two apart)");
                Check(theirs.Count > 3 && same >= theirs.Count * 0.9f, $"the host's poured clods are on your game, the same ones ({same} of {theirs.Count})");
                Check(worst < 1.2f, $"and where the host has them ({worst:0.00} m at most, moving, read a frame or two and the lag apart)");
            }
            yield return Sync("clods-checked");
            // ---------------- the lifting chain: the host lets it down and out a bit; the friend sees it hang
            {
                var ch = ex != null ? ex.GetComponent<BucketChain>() : null;
                if (host && ch != null) { ch.Toggle(); ch.ChangeLength(0.7f); Share("chainlen", ch.Length.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture)); }
                if (!host)
                {
                    yield return Get("chainlen");
                    float want = float.Parse(got ?? "0", System.Globalization.CultureInfo.InvariantCulture);
                    yield return Expect(() => ch != null && ch.Out && Mathf.Abs(ch.Length - want) < 0.02f && ch.PaidOut > want * 0.9f, 8f, "the host lets their excavator's chain down: it hangs from the bucket on your game, as long as theirs", () => ch == null ? " (no chain)" : $" (down {ch.Out}, {ch.Length:0.00} m vs {want:0.00}, run out {ch.PaidOut:0.00})");
                }
                yield return Sync("chain-down");
                if (host && ch != null) ch.Toggle();
                if (!host) yield return Expect(() => ch != null && !ch.Out && ch.PaidOut < 0.02f, 8f, "and stowed, it reels up on your game too", () => ch == null ? "" : $" (down {ch.Out}, run out {ch.PaidOut:0.00})");
                yield return Sync("chain-up");
                // ---------------- the front blade: the host lowers it; the friend sees it go down (a thumb machine sent only its thumb)
                if (ex != null && ex.HasBlade)
                {
                    if (host) { ex.SetBlade(-4f); Share("blade", ex.BladeAngle.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)); }
                    else
                    {
                        yield return Get("blade");
                        float bw = float.Parse(got ?? "0", System.Globalization.CultureInfo.InvariantCulture);
                        yield return Expect(() => Mathf.Abs(ex.BladeAngle - bw) < 0.5f, 6f, "the host lowers their excavator's blade: it goes down on your game too", () => $" ({ex.BladeAngle:0.0}° here, {bw:0.0}° on theirs)");
                    }
                    yield return Sync("blade-down");
                }
                // ---------------- its engine is heard from where it is, all of it: none of it plays across the map
                if (!host && ex != null)
                {
                    int flat = 0, n = 0; foreach (var s in ex.GetComponentsInChildren<AudioSource>(true)) { n++; if (s.spatialBlend < 0.999f) flat++; }
                    Check(n > 0 && flat == 0, $"the host's excavator sounds wholly from where it is on your game, so it fades out across the map ({flat} of {n} sounds partly everywhere)");
                }
            }
            if (host) { yield return Seconds(1f); net.Leave(); }
            yield return End();
        }

        // (Nov 29 2026, "fix the multiplayer issues with it") the host digs and dumps into the friend's truck: on the friend's game (the truck's
        // theirs) the box's load is grains, not the old smooth heap, and the host's game shows those grains in it too
        IEnumerator GrainBedScript()
        {
            var net = NetSession.Instance;
            var dealer = FindFirstObjectByType<VehicleDealer>();
            var site = DigSite.Instance;
            if (host)
            {
                net.Host();
                yield return Expect(() => NetSession.InSession && net.IsHost, 5f, "the host's game is up");
                Mark("hosted");
            }
            else
            {
                yield return Wait("hosted");
                net.JoinLan();
                yield return Expect(() => NetSession.InSession && !net.IsHost, 20f, "joined the host's game");
            }
            yield return Sync("in");
            yield return Expect(() => GameUI.Instance != null && !GameUI.Instance.InMainMenu, 10f, "in the world");
            Vector3 at = new Vector3(30f, 0f, -120f); at.y = site.SurfaceY(at);
            Me.PlaceAt(VehicleDealer.GroundAt(at + new Vector3(-6f, 0f, -8f)) + Vector3.up * 0.3f, 0f);
            MiniExcavator ex = null; DumpPickup tk = null;
            if (host)
            {
                int exL = Listing(dealer, "20 t"); if (exL < 0) exL = Listing(dealer, "Excavator");
                dealer.DevDeliver(exL); yield return Frames(5);
                ex = Newest(typeof(MiniExcavator)) as MiniExcavator;
                var rb = ex.GetComponent<Rigidbody>();
                rb.isKinematic = true; ex.transform.SetPositionAndRotation(at, Quaternion.LookRotation(Vector3.right)); rb.position = at; rb.rotation = Quaternion.LookRotation(Vector3.right);
                Physics.SyncTransforms();
                ex.fuel = ex.fuelCapacity; ex.SetPose(10f, -70f, 0f, 0f);
                Share("ex", ex.NetId.ToString());
            }
            else
            {
                dealer.DevDeliver(Listing(dealer, "Dump Truck 10 t")); yield return Frames(5);
                tk = Newest(typeof(DumpPickup)) as DumpPickup;
                // (parked out of the way for now)
                var tr = tk.GetComponent<Rigidbody>(); tr.isKinematic = true;
                Vector3 park = VehicleDealer.GroundAt(at + new Vector3(0f, 0f, 14f)) + Vector3.up * 0.2f;
                tk.transform.SetPositionAndRotation(park, Quaternion.identity); tr.position = park; Physics.SyncTransforms();
                Share("truck", tk.NetId.ToString());
            }
            if (!host) { yield return Get("ex"); ex = ById(int.Parse(got ?? "0")) as MiniExcavator; }
            else { yield return Get("truck"); tk = ById(int.Parse(got ?? "0")) as DumpPickup; }
            yield return Expect(() => ex != null && tk != null, 10f, "the host's excavator and the friend's truck are on both games");
            if (ex == null || tk == null) { yield return End(); yield break; }
            yield return Sync("placed");
            if (host)
            {
                Check(tk.NetRemote, "the truck's the friend's (run on their game)");
                ex.TestControl(new MiniExcavator.Inputs());
                for (int i = 0; i < 20; i++) yield return new WaitForFixedUpdate();
                for (float t = 0f; t < 6f && !site.IsUnderground(ex.bucketTip.position + Vector3.down * 0.25f * ex.sizeScale); t += Time.deltaTime) { ex.TestControl(new MiniExcavator.Inputs { boom = -1f }); yield return null; }
                for (float t = 0f; t < 5f && ex.GrainToolNow != null && ex.GrainToolNow.Inside * FPSBase.Grains.GrainSim.Vg < ex.bucketCapacity * 0.98f; t += Time.deltaTime) { ex.TestControl(new MiniExcavator.Inputs { stick = -1f, bucket = -0.6f, boom = -0.15f }); yield return null; }
                for (float t = 0f; t < 3.5f; t += Time.deltaTime) { ex.TestControl(new MiniExcavator.Inputs { bucket = -1f, boom = 1f }); yield return null; }
                ex.TestControl(new MiniExcavator.Inputs());
                yield return Seconds(1.5f);
                // (Dec 2026: the truck goes where the dump marker shows the load coming down, as you'd park it: the load leaves the
                // teeth moving and lands most of a metre on from them)
                Vector3 pourP = ex.GrainPourPoint(true);
                Info($"host: {ex.GrainToolNow?.Inside ?? 0} grains in the lifted bucket, its teeth at {ex.bucketTip.position}, the load comes down at {pourP}");
                Share("tip", V(new Vector3(pourP.x, ex.bucketTip.position.y, pourP.z)));
            }
            yield return Sync("lifted");
            if (!host)
            {
                // the truck backed in under the bucket: the middle of its box under the teeth
                Vector3 tip = PV(File.ReadAllText(Path.Combine(dir, "host.val.tip")));
                var tr = tk.GetComponent<Rigidbody>();
                Vector3 off = tk.bedVolume.bounds.center - tk.transform.position; off.y = 0f;
                Vector3 p = VehicleDealer.GroundAt(new Vector3(tip.x, 0f, tip.z) - off) + Vector3.up * 0.2f;
                tk.transform.position = p; tr.position = p; Physics.SyncTransforms();
                yield return Frames(10);
                Info($"friend: box under where the load comes down (box middle {tk.bedVolume.bounds.center}, top {tk.bedVolume.bounds.max.y:0.00}, teeth {tip}); box grains {tk.GrainBed}, load {tk.load.volume:0.00} m3");
            }
            yield return Sync("truck-under");
            if (host)
            {
                // (the friend's truck is under the bucket on this game too before it's opened)
                Vector3 tipH = ex.GrainPourPoint(true);
                yield return Expect(() => { var c = tk.bedVolume.bounds.center; return Mathf.Abs(c.x - tipH.x) < 0.4f && Mathf.Abs(c.z - tipH.z) < 0.4f; }, 3f, "the friend's truck, backed in under your bucket, is there on your game within a moment",
                    () => $"box middle {tk.bedVolume.bounds.center}, the load comes down at {tipH}");
                var simH = FPSBase.Grains.GrainSim.I; int c0 = simH != null ? simH.CaughtGrains : 0;
                var bb = tk.bedVolume.bounds;
                Info($"host: the friend's box on this game: middle {bb.center}, size {bb.size}, load {tk.load.volume:0.00} m3 of {tk.capacity:0.0}");
                for (float t = 0f; t < 4f; t += Time.deltaTime) { ex.TestControl(new MiniExcavator.Inputs { bucket = t < 2.5f ? 0.6f : 0f }); yield return null; }
                ex.TestControl(new MiniExcavator.Inputs());
                yield return Seconds(2f);
                if (simH != null)
                {
                    simH.Snapshot(out var gp, out var gs); int out0 = 0, inBox = 0; Vector3 mn = Vector3.one * 1e9f, mx = -mn, sum = Vector3.zero;
                    for (int i = 0; i < simH.HighWater; i++)
                    {
                        if ((gs[i] & 1u) == 0u || !simH.SlotAlive(i)) continue;
                        Vector3 p = gp[i]; if (p.y > bb.max.y + 0.3f) continue; // (still up in the bucket)
                        out0++; sum += p; mn = Vector3.Min(mn, p); mx = Vector3.Max(mx, p);
                        if (p.x > bb.min.x && p.x < bb.max.x && p.z > bb.min.z && p.z < bb.max.z) inBox++;
                    }
                    Info($"host: {simH.CaughtGrains - c0} grains went into the friend's box; {out0} lie outside it ({inBox} of them under the box), from {mn} to {mx}, middle {(out0 > 0 ? sum / out0 : Vector3.zero)}");
                }
            }
            yield return Seconds(4f);
            yield return Sync("dumped");
            if (!host)
            {
                yield return Expect(() => tk.load.volume > 0.3f, 6f, "the host's bucketful lands in your truck", () => $"{tk.load.volume:0.00} m3");
                yield return Expect(() => tk.GrainBed && !tk.GrainBanked, 6f, "in your truck it's clods (grains), not the old smooth heap", () => $"grains {tk.GrainBed}, heap {tk.GrainBanked}, load {tk.load.volume:0.00} m3, {(tk.GrainBedTool != null ? tk.GrainBedTool.Inside : 0)} grains in it");
                Info($"friend: {(tk.GrainBedTool != null ? tk.GrainBedTool.Inside : 0)} grains in the box, load {tk.load.volume:0.00} m3");
            }
            yield return Sync("bed-checked");
            if (host)
            {
                int tid = tk.NetId;
                yield return Expect(() => FPSBase.Grains.GrainNet.Streamed(tid), 8f, "and on your game the friend's box shows its grains, not a heap");
            }
            yield return Sync("bed-seen");
            if (host) { yield return Seconds(1f); net.Leave(); }
            yield return End();
        }

        static Dictionary<int, Vector3> ParseSlots(string s)
        {
            var d = new Dictionary<int, Vector3>();
            foreach (var e in s.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int c = e.IndexOf(':'); if (c < 0) continue;
                if (long.TryParse(e.Substring(0, c), out long k)) d[(int)k] = PV(e.Substring(c + 1));
            }
            return d;
        }

        IEnumerator End()
        {
            log.AppendLine(fails == 0 ? $"ALL PASSED ({passes})" : $"{fails} FAILED ({passes} passed)");
            Flush();
            Mark("done");
            yield return Wait("done", 60f);
            yield return Seconds(1f);
            Application.Quit();
        }
    }
}
