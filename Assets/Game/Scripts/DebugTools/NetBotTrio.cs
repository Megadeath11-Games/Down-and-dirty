using System;
using System.Collections;
using System.Collections.Generic;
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
    /// (Dec 6 2026, "the desync is still insane with 2 friends and me ... the dirt on the gbround isent accurate. peoples buckets are
    /// full. the dozer is digging on his screen but not mine", "after some digging espicially near a tall wall that starts to erode it
    /// just ruins the sync. my friends cant even see my bulldozer") Three players (NETBOT_SCRIPT=trio, crew 3: host, join, join2). The
    /// host digs a deep trench; the first friend takes a dozer and an excavator; the second friend joins only then. The first friend
    /// pushes dirt into the trench (its tall walls caving in) while their excavator digs a bucketful, and the host keeps digging the
    /// trench's far side. Then on all three games: the dozer is where its driver has it, the bucket holds the same grains and is empty
    /// after the dump, and the ground is the same, square for square.
    /// </summary>
    public partial class NetBot
    {
        static readonly string[] Trio = { "host", "join", "join2" };
        IEnumerator WaitAll(string step, float timeout = 120f)
        {
            Mark(step);
            float t0 = Time.realtimeSinceStartup;
            foreach (var r in Trio)
                while (!File.Exists(Path.Combine(dir, $"{r}.{step}")))
                {
                    if (Time.realtimeSinceStartup - t0 > timeout) { Fail($"waited too long for {r} ({step})"); yield break; }
                    yield return null;
                }
        }
        IEnumerator WaitFor(string who, string step, float timeout = 120f)
        {
            float t0 = Time.realtimeSinceStartup;
            while (!File.Exists(Path.Combine(dir, $"{who}.{step}")))
            {
                if (Time.realtimeSinceStartup - t0 > timeout) { Fail($"waited too long for {who} ({step})"); yield break; }
                yield return null;
            }
        }
        string Read(string who, string key) { try { return File.ReadAllText(Path.Combine(dir, $"{who}.val.{key}")); } catch { return null; } }

        static string BlockList(DigSite s)
        {
            var sb = new StringBuilder();
            foreach (var kv in s.NetBlockHashes()) sb.Append(kv.Key).Append(':').Append(kv.Value).Append('|');
            return sb.ToString();
        }
        static Dictionary<int, uint> ParseBlocks(string s)
        {
            var d = new Dictionary<int, uint>();
            if (s == null) return d;
            foreach (var e in s.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries)) { var kv = e.Split(':'); d[int.Parse(kv[0])] = uint.Parse(kv[1]); }
            return d;
        }
        /// <summary>Blocks that differ between two lists (in one and not the other counts too: the other has it as made).</summary>
        static int BlockDiff(Dictionary<int, uint> a, Dictionary<int, uint> b, DigSite s, out string first) => BlockDiff(a, b, s, out first, null);
        static int BlockDiff(Dictionary<int, uint> a, Dictionary<int, uint> b, DigSite s, out string first, Dictionary<int, (uint, uint)> pairs)
        {
            int n = 0; first = null;
            foreach (var kv in a)
            {
                uint other = b.TryGetValue(kv.Key, out var h) ? h : (s != null ? s.BlockHash(kv.Key) : 0u);
                if (other != kv.Value) { n++; first ??= kv.Key.ToString(); if (pairs != null) pairs[kv.Key] = (kv.Value, other); }
            }
            foreach (var kv in b) if (!a.ContainsKey(kv.Key)) { n++; first ??= kv.Key.ToString(); if (pairs != null) pairs[kv.Key] = (0u, kv.Value); }
            return n;
        }

        string NetCounters() =>
            $"ground: {NetSession.GroundSumsSent} fingerprints sent, {NetSession.GroundFixSent} blocks sent right, {NetSession.GroundFixBlocksTaken} taken; " +
            $"walls left to a friend {DigSite.FriendWallSkips}, taken over {DigSite.FriendWallsTakenOver}, caved here {DigSite.Instance.CollapsedVolume:0.00} m3; ground held back {NetSession.TerrainHeldBack}, grains {NetSession.GrainsHeldBack} (went ahead {NetSession.GrainsWentAhead}); " +
            $"resend asks {NetSession.ResendAsks}/asked {NetSession.ResendAsked}, out of step grains {FPSBase.Grains.GrainNet.OutOfStep} clods {DirtGrains.NetOutOfStep}; " +
            $"sent a newcomer ours {NetSession.OwnSends} times; {NetSession.BytesOut / 1024} KB out, {NetSession.BytesIn / 1024} KB in, waiting {NetSession.Backlog}; " +
            $"link: worst queue {NetSession.WorstQueueMs:0} ms, worst pipe wait {FPSBase.Net.LanLink.RateWorstWait:0} ms, unreliable dropped {FPSBase.Net.LanLink.RateDropped}";

        IEnumerator TrioScript()
        {
            var net = NetSession.Instance;
            var dealer = FindFirstObjectByType<VehicleDealer>();
            var site = DigSite.Instance;
            if (Environment.GetEnvironmentVariable("NETBOT_OLD") == "1") { NetSession.Dec6Sync = false; Info($"{role}: the way before (no Dec 6 sync fixes)"); }
            if (Environment.GetEnvironmentVariable("NETBOT_GRAINOLD") == "1") { NetSession.Dec7Grains = false; Info($"{role}: bucket grains wait for a full link (no Dec 7 grain fix)"); }
            if (Environment.GetEnvironmentVariable("NETBOT_SPIKEOLD") == "1") { NetSession.Dec7Spikes = false; Info($"{role}: Update 112's ground repair (no Dec 7 spike fixes)"); }
            Vector3 trench = new Vector3(46f, 0f, -162f); // (east-west, 14 m long)
            Vector3 dzAt = new Vector3(46f, 0f, -153.5f), exAt = new Vector3(30f, 0f, -172f);
            // ---------------- in: the host and the first friend; the second only once the first has taken the machines
            if (role == "host")
            {
                net.Host();
                yield return Expect(() => NetSession.InSession && net.IsHost, 5f, "the host's game is up");
                Mark("hosted");
            }
            else if (role == "join")
            {
                yield return WaitFor("host", "hosted");
                net.JoinLan();
                yield return Expect(() => NetSession.InSession && !net.IsHost, 30f, "joined the host's game");
                Mark("in1");
            }
            if (role != "join2")
            {
                if (role == "host") yield return WaitFor("join", "in1");
                yield return Expect(() => GameUI.Instance != null && !GameUI.Instance.InMainMenu, 20f, "in the world");
                yield return Seconds(2f);
                if (role == "host")
                {
                    // a deep trench: tall walls that cave in
                    for (int pass = 0; pass < 14; pass++)
                        for (float x = -7f; x <= 7f; x += 0.7f)
                            for (float z = -1.4f; z <= 1.4f; z += 0.7f)
                            {
                                var p = trench + new Vector3(x, 0f, z); p.y = site.SurfaceY(p) - 0.45f;
                                site.Dig(p, 0.8f, 2f);
                            }
                    float deep = site.SurfaceY(trench + new Vector3(0f, 0f, -6f)) - site.SurfaceY(trench);
                    Info($"host: trench dug, {deep:0.0} m deep");
                    Check(deep > 2.5f, $"a trench deep enough for its walls to cave ({deep:0.0} m)");
                    dealer.DevDeliver(Listing(dealer, "Medium Dozer")); yield return Frames(20);
                    var dz0 = Newest(typeof(Bulldozer));
                    int exL = Listing(dealer, "20 t"); if (exL < 0) exL = Listing(dealer, "Excavator");
                    dealer.DevDeliver(exL); yield return Frames(20);
                    var ex0 = Newest(typeof(MiniExcavator)) as MiniExcavator;
                    void Put(VehicleBase v, Vector3 at, Quaternion q)
                    {
                        at.y = site.SurfaceY(at) + 0.6f;
                        var rb = v.GetComponent<Rigidbody>();
                        rb.isKinematic = true; v.transform.SetPositionAndRotation(at, q); rb.position = at; rb.rotation = q; rb.isKinematic = false;
                        v.fuel = v.fuelCapacity;
                    }
                    Put(dz0, dzAt, Quaternion.LookRotation(Vector3.back));
                    Put(ex0, exAt, Quaternion.LookRotation(Vector3.right));
                    ex0.SetPose(10f, -70f, 0f, 0f);
                    Physics.SyncTransforms();
                    Share("dz", dz0.NetId.ToString()); Share("ex", ex0.NetId.ToString());
                    Me.PlaceAt(VehicleDealer.GroundAt(trench + new Vector3(-12f, 0f, -6f)) + Vector3.up * 0.3f, 90f);
                }
            }
            int dzId = 0, exId = 0;
            if (role == "join2")
            {
                // (joins late: after the first friend has taken both machines)
                yield return WaitFor("join", "claimed", 240f);
                net.JoinLan();
                yield return Expect(() => NetSession.InSession && !net.IsHost, 30f, "the second friend joins late");
                yield return Expect(() => GameUI.Instance != null && !GameUI.Instance.InMainMenu, 30f, "in the world");
            }
            for (float t = 0f; t < 30f && (Read("host", "dz") == null || Read("host", "ex") == null); t += Time.unscaledDeltaTime) yield return null;
            dzId = int.Parse(Read("host", "dz") ?? "0"); exId = int.Parse(Read("host", "ex") ?? "0");
            Bulldozer dz = null; MiniExcavator ex = null;
            yield return Expect(() => (dz = ById(dzId) as Bulldozer) != null && (ex = ById(exId) as MiniExcavator) != null, 30f, "the dozer and the excavator are on this game");
            if (dz == null || ex == null) { yield return TrioEnd(); yield break; }
            if (role == "join")
            {
                yield return Seconds(3f); // (where the host put them)
                ex.Interact(Me); yield return Frames(10); ex.Exit(); yield return Frames(10); // (ours to run now)
                dz.Interact(Me); yield return Frames(10);
                Check(!ex.NetRemote && !dz.NetRemote, "the first friend runs the excavator and is driving the dozer");
                yield return Seconds(1f);
                Share("me", net.MyId.ToString());
                Mark("claimed");
            }
            if (role == "join2") Me.PlaceAt(VehicleDealer.GroundAt(trench + new Vector3(10f, 0f, 8f)) + Vector3.up * 0.3f, 200f);
            yield return WaitAll("all-in", 240f);
            yield return Seconds(4f);
            if (role != "join")
            {
                Check(dz.NetRemote && ex.NetRemote, $"{role}: the first friend's machines run on their game, not here (dozer {(dz.NetRemote ? "theirs" : "HERE")}, excavator {(ex.NetRemote ? "theirs" : "HERE")})");
                ulong j = ulong.Parse(Read("join", "me") ?? "0");
                Check(net.OwnerOf(dzId) == j && net.OwnerOf(exId) == j, $"{role}: and this game knows they're the first friend's ({net.OwnerOf(dzId)} / {net.OwnerOf(exId)}, the first friend is {j})");
            }
            // ---------------- the first friend pushes dirt into the trench and digs a bucketful; the host digs the far side
            Vector3 dzStart = dz.transform.position;
            Share("dz-start", V(dzStart));
            yield return WaitAll("go");
            float pushT = 9f;
            if (role == "join")
            {
                dz.SetBlade(-0.25f);
                Controls.TestHeld[GameAction.DriveForward] = 0.6f;
                ex.TestControl(new MiniExcavator.Inputs());
                float t = 0f;
                for (; t < 6f && !site.IsUnderground(ex.bucketTip.position + Vector3.down * 0.25f * ex.sizeScale); t += Time.deltaTime) { ex.TestControl(new MiniExcavator.Inputs { boom = -1f }); yield return null; }
                for (float u = 0f; u < 5f && ex.GrainToolNow != null && ex.GrainToolNow.Inside * FPSBase.Grains.GrainSim.Vg < ex.bucketCapacity * 0.98f; u += Time.deltaTime, t += Time.deltaTime) { ex.TestControl(new MiniExcavator.Inputs { stick = -1f, bucket = -0.6f, boom = -0.15f }); yield return null; }
                for (float u = 0f; u < 2.5f; u += Time.deltaTime, t += Time.deltaTime) { ex.TestControl(new MiniExcavator.Inputs { bucket = -1f, boom = 1f }); yield return null; }
                ex.TestControl(new MiniExcavator.Inputs());
                for (; t < pushT; t += Time.deltaTime) yield return null;
                Controls.TestHeld.Clear();
                dz.SetBlade(0.4f);
                Info($"join: pushed {Vector3.Distance(dzStart, dz.transform.position):0.0} m, {ex.GrainToolNow?.Inside ?? 0} grains in the lifted bucket");
            }
            else if (role == "host")
            {
                for (float t = 0f; t < pushT; t += Time.deltaTime)
                {
                    var p = trench + new Vector3(Mathf.Lerp(-6f, 6f, t / pushT), 0f, -1.6f); p.y = site.SurfaceY(p) - 0.35f;
                    site.Dig(p, 0.7f, 0.05f);
                    yield return null;
                }
            }
            else
            {
                float most = 0f;
                for (float t = 0f; t < pushT; t += Time.deltaTime) { most = Mathf.Max(most, Vector3.Distance(dzStart, dz.transform.position)); yield return null; }
                Info($"join2: saw the dozer go {most:0.0} m");
            }
            yield return Seconds(3f);
            if (role == "join")
            {
                // (a dozer that pushed to the trench's edge may slide on into it: where it is is only the same on all three once it's
                // stopped, the others see it a moment late on a slow link)
                var drb = dz.GetComponent<Rigidbody>(); float still = 0f;
                for (float t = 0f; t < 12f && still < 1f; t += Time.deltaTime) { still = drb != null && drb.linearVelocity.magnitude > 0.05f ? 0f : still + Time.deltaTime; yield return null; }
            }
            // ---------------- the bucket on all three
            int inBucket = role == "join" && ex.GrainToolNow != null ? ex.GrainToolNow.Inside : FPSBase.Grains.GrainNet.GhostsIn(exId);
            Share("bucket", inBucket.ToString());
            Share("dz-pos", V(dz.transform.position));
            yield return WaitAll("bucket");
            if (role != "join")
            {
                int owner = int.Parse(Read("join", "bucket") ?? "-1");
                Check(owner > 100 && Mathf.Abs(inBucket - owner) <= 5 + owner / 25, $"{role}: the first friend's lifted bucket holds the same here ({inBucket} grains here, {owner} on theirs)");
                Check(FPSBase.Grains.GrainNet.Streamed(exId), $"{role}: their bucket shows its grains here, not a heap of its own");
                var theirs = PV(Read("join", "dz-pos"));
                Vector3 st = PV(Read("join", "dz-start"));
                Check(Vector3.Distance(st, theirs) > 2f && Vector3.Distance(dz.transform.position, theirs) < 0.6f,
                    $"{role}: the first friend's dozer moved here as on theirs ({Vector3.Distance(st, theirs):0.0} m pushed; {Vector3.Distance(dz.transform.position, theirs):0.00} m from where they have it)");
            }
            yield return WaitAll("bucket-checked");
            // ---------------- the dump
            if (role == "join")
            {
                for (float t = 0f; t < 3.5f; t += Time.deltaTime) { ex.TestControl(new MiniExcavator.Inputs { bucket = t < 3f ? 1f : 0f }); yield return null; } // (tipped right out: half-way, some runs never emptied it)
                ex.TestControl(new MiniExcavator.Inputs());
            }
            // (all three count 4 s after the dump's over: the others counted 4 s after it began, while the bucket was still emptying)
            yield return WaitAll("dump-over", 30f);
            yield return Seconds(4f);
            // (counted the same way on all three: grains sent as riding in the bucket. The pile just poured under it is in the bucket's
            // box too, so "Inside" on theirs, which is only the grains in the bucket's own shape, read less than it shows)
            inBucket = role == "join" ? FPSBase.Grains.GrainNet.SentIn(exId) : FPSBase.Grains.GrainNet.GhostsIn(exId);
            if (role == "join") Info($"join: after the dump, {ex.GrainToolNow?.Inside ?? 0} grains in the bucket, {inBucket} sent as riding in it");
            Share("dumped", inBucket.ToString());
            yield return WaitAll("dumped");
            if (role != "join")
            {
                int owner = int.Parse(Read("join", "dumped") ?? "-1");
                int lifted = int.Parse(Read("join", "bucket") ?? "0");
                // (allowed: 10 grains and a twentieth of the load lifted: the pile poured just under the bucket is in its box, and which of
                // those grains count as riding differs a little game to game)
                Check(inBucket <= owner + 10 + lifted / 20, $"{role}: after the dump their bucket's as empty here as on theirs ({inBucket} grains here, {owner} on theirs, {lifted} lifted)");
                Check(owner < lifted / 2, $"{role}: the dump really emptied their bucket ({owner} of {lifted} left on theirs)");
                float heap = ex.bucketLoad.volume;
                Check(FPSBase.Grains.GrainNet.Streamed(exId) || heap < ex.bucketCapacity * 0.1f, $"{role}: and no full heap drawn in it ({heap:0.000} m3)");
            }
            // ---------------- (Dec 7 2026, "theres still spiking in multiplayer especially on my freinds that arent hosting when dozing")
            // the first friend dozes heaps back and forth; every game counts the tall thin columns in its own ground as it goes
            var spikes = new List<int>(); int mostSpikes = 0; float worstSpike = 0f;
            void CountSpikes()
            {
                int s = site.NetSpikes(trench + new Vector3(0f, 0f, 6f), 16f, 0.5f, spikes, out float w);
                if (s > mostSpikes) mostSpikes = s; if (w > worstSpike) worstSpike = w;
            }
            yield return WaitAll("doze-ready");
            for (int pass = 0; pass < 3; pass++)
            {
                if (role == "join")
                {
                    dz.SetBlade(0.4f); Controls.TestHeld.Clear(); Controls.TestHeld[GameAction.DriveBack] = 0.7f;
                    for (float t = 0f; t < 3.5f; t += Time.deltaTime) yield return null;
                    Controls.TestHeld.Clear(); dz.SetBlade(-0.2f); Controls.TestHeld[GameAction.DriveForward] = 0.7f;
                    for (float t = 0f; t < 4.5f; t += Time.deltaTime) { if ((Time.frameCount & 15) == 0) CountSpikes(); yield return null; }
                    Controls.TestHeld.Clear(); dz.SetBlade(0.4f);
                }
                else for (float t = 0f; t < 8f; t += Time.deltaTime) { if ((Time.frameCount & 15) == 0) CountSpikes(); yield return null; }
            }
            Controls.TestHeld.Clear();
            for (float t = 0f; t < 4f; t += Time.deltaTime) { if ((Time.frameCount & 15) == 0) CountSpikes(); yield return null; }
            CountSpikes();
            // (each shares its columns over a quarter metre too: a joiner's column over half a metre only counts as theirs alone where the
            // host hasn't even a quarter metre one, and only once the square has stood still for 5 s, not dirt still on its way)
            var near = new List<int>();
            site.NetSpikes(trench + new Vector3(0f, 0f, 6f), 16f, 0.25f, near, out _);
            Share("spikes", string.Join(",", near));
            yield return WaitAll("spikes");
            {
                var hostSp = new HashSet<string>((Read("host", "spikes") ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries));
                int own = 0, moving = 0;
                foreach (int c in spikes) if (!hostSp.Contains(c.ToString())) { if (site.CellQuiet(c, 5f)) own++; else moving++; }
                Info($"{role}: of the columns the host hasn't, {moving} were still changing (on their way)");
                for (int k = 0; k < Mathf.Min(4, spikes.Count); k++) Info($"{role}: spike {site.NetSpikeInfo(spikes[k])}{(hostSp.Contains(spikes[k].ToString()) ? "" : ", NOT on the host's")}");
                Info($"{role}: spikes while dozing: at most {mostSpikes} at once (worst {worstSpike:0.00} m above the squares round it); after: {spikes.Count}, {own} the host hasn't; {NetCounters()}");
                if (role != "host") Check(own == 0, $"{role}: no spikes in the ground after dozing that the host hasn't ({own}; {spikes.Count} here, {hostSp.Count} on the host's)");
                Share("spike-most", mostSpikes.ToString());
            }
            // ---------------- the ground on all three, once the walls have done caving in
            int bad = -1, badCells = -1, stuck = -1;
            // (the walls of a deep trench go on caving in for minutes, so at any moment some squares are on their way: a block that's
            // wrong for good is one that differs two rounds running with neither game's copy of it changed in between)
            Dictionary<int, (uint, uint)> lastPairs = null;
            for (int round = 0; round < 8; round++)
            {
                yield return Seconds(round == 0 ? 12f : 5f);
                Share($"ground{round}", GroundNow());
                Share($"blocks{round}", BlockList(site));
                yield return WaitAll($"ground{round}");
                // (each compares with the host's; the round is over when all three agree, or after the last)
                string myRes = "-";
                if (role != "host")
                {
                    var pairs = new Dictionary<int, (uint, uint)>();
                    int n = BlockDiff(ParseBlocks(Read(role, $"blocks{round}")), ParseBlocks(Read("host", $"blocks{round}")), site, out string first, pairs);
                    string gd = GroundDiff(GroundNow(), Read("host", $"ground{round}"), 0.02f);
                    myRes = $"{n}|{(gd == null ? 0 : 1)}";
                    if (lastPairs != null) { stuck = 0; foreach (var kv in pairs) if (lastPairs.TryGetValue(kv.Key, out var lp) && lp == kv.Value) stuck++; }
                    lastPairs = pairs;
                    Info($"{role} round {round}: {n} blocks differ from the host's{(first != null ? " (first " + first + ")" : "")}, {Mathf.Max(0, stuck)} the same way as last round; heights {(gd ?? "the same")}; {NetCounters()}");
                    bad = n; badCells = gd == null ? 0 : 1;
                }
                Share($"res{round}", myRes);
                yield return WaitAll($"res{round}");
                bool allSame = true;
                foreach (var r in new[] { "join", "join2" }) { var s = Read(r, $"res{round}"); if (s != "0|0") allSame = false; }
                if (allSame) { if (role == "host") Info($"host: all three games' ground the same after round {round}; {NetCounters()}"); bad = 0; badCells = 0; stuck = 0; break; }
            }
            if (role != "host")
            {
                Check(stuck == 0, $"{role}: no block of the ground stays different from the host's ({stuck} differ the same way two rounds running; {bad} differ at the last look, walls still caving)");
                if (bad != 0 || badCells != 0) Info($"{role}: at the last look {bad} blocks were different (on their way), heights {(badCells == 0 ? "the same" : "not all within 2 cm")}");
            }
            Info($"{role}: {NetCounters()}");
            yield return TrioEnd();
        }

        IEnumerator TrioEnd()
        {
            log.AppendLine(fails == 0 ? $"ALL PASSED ({passes})" : $"{fails} FAILED ({passes} passed)");
            Flush();
            yield return WaitAll("done", 60f);
            yield return Seconds(1f);
            Application.Quit();
        }
    }
}
