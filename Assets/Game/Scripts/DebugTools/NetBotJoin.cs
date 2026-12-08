using System.Collections;
using System.Collections.Generic;
using System.Text;
using FPSBase.Core;
using UnityEngine;

namespace FPSBase.DebugTools
{
    /// <summary>
    /// (Dec 8 2026, "optimize my friends loading into my world they load in there screen freezes then it unfreezes after like
    /// 15 or 30 seconds") A friend joining a played world, timed frame by frame (NETBOT_SCRIPT=joinperf). The host loads a copy of
    /// a save (VRPERF_SAVE, never saved over) and hosts; the friend joins and every frame of theirs is timed from the click to
    /// half a minute after they're in, with what the game was doing in each long one: which messages it handled and for how
    /// long, and the country pieces it made. The host's frames are timed too (it sends the world in the meantime).
    /// </summary>
    public static class NetBotJoin
    {
        static readonly string[] msgNames = new string[64];
        static string MsgName(int i)
        {
            if (msgNames[1] == null)
            {
                for (int k = 0; k < 64; k++) msgNames[k] = "msg " + k;
                msgNames[1] = "hello"; msgNames[2] = "player"; msgNames[3] = "machines"; msgNames[4] = "claim"; msgNames[5] = "spawn";
                msgNames[6] = "ground"; msgNames[7] = "load"; msgNames[8] = "bye"; msgNames[19] = "blocks"; msgNames[20] = "sites";
                msgNames[21] = "chat"; msgNames[22] = "rocks"; msgNames[23] = "rock gone"; msgNames[24] = "trees"; msgNames[25] = "map";
                msgNames[26] = "lots"; msgNames[27] = "water"; msgNames[28] = "grains"; msgNames[29] = "clods"; msgNames[30] = "rock book";
                msgNames[31] = "ping"; msgNames[33] = "ground sums"; msgNames[34] = "ground fix"; msgNames[35] = "resend"; msgNames[41] = "buckets";
            }
            return msgNames[i];
        }

        class Frames
        {
            public readonly List<float> ms = new();
            public readonly List<string> slow = new();
            public readonly List<(float ms, int at)> slowMs = new();
            readonly double[] m0 = new double[64]; readonly int[] n0 = new int[64];
            double make0; int made0; double t0;
            public Frames() { Snap(); t0 = Time.realtimeSinceStartupAsDouble; }
            void Snap()
            {
                System.Array.Copy(Net.NetSession.MsgMs, m0, 64); System.Array.Copy(Net.NetSession.MsgN, n0, 64);
                make0 = World.CountryGround.MakeMs; made0 = World.CountryGround.Made;
            }
            /// <summary>The frame just gone: its length, and what was in it if it was long.</summary>
            public void Tick(double since)
            {
                double now = Time.realtimeSinceStartupAsDouble; float f = (float)((now - t0) * 1000.0); t0 = now;
                ms.Add(f);
                if (f > 50f)
                {
                    var sb = new StringBuilder();
                    sb.Append($"{f:0} ms at {since:0.0} s:");
                    var parts = new List<(double ms, string s)>();
                    for (int i = 0; i < 64; i++)
                    {
                        double d = Net.NetSession.MsgMs[i] - m0[i]; int n = Net.NetSession.MsgN[i] - n0[i];
                        if (n > 0 && d > 1.0) parts.Add((d, $" {MsgName(i)} x{n} {d:0}"));
                    }
                    parts.Sort((a, b) => b.ms.CompareTo(a.ms));
                    double acc = 0; foreach (var p in parts) { sb.Append(p.s); acc += p.ms; }
                    int made = World.CountryGround.Made - made0;
                    if (made > 0) sb.Append($"; {made} country pieces made in {World.CountryGround.MakeMs - make0:0}");
                    sb.Append($"; outside messages {f - acc:0}");
                    if (slowMs.Count < 400) { slowMs.Add((f, slow.Count)); slow.Add(sb.ToString()); }
                }
                Snap();
            }
            public string Sum(string what)
            {
                if (ms.Count == 0) return $"{what}: no frames";
                var s = new List<float>(ms); s.Sort();
                float tot = 0f; foreach (float f in ms) tot += f;
                int o50 = 0, o100 = 0, o250 = 0, o1000 = 0; float worst = s[s.Count - 1];
                foreach (float f in ms) { if (f > 50f) o50++; if (f > 100f) o100++; if (f > 250f) o250++; if (f > 1000f) o1000++; }
                float p99 = s[Mathf.Clamp(Mathf.CeilToInt(s.Count * 0.99f) - 1, 0, s.Count - 1)];
                return $"{what}: {ms.Count} frames in {tot / 1000f:0.0} s, worst {worst:0} ms, 1 in 100 over {p99:0}, {o50} over 50 ms, {o100} over 100, {o250} over 250, {o1000} over 1 s";
            }
        }

        public static IEnumerator Run(string role, string dir, int crew)
        {
            var log = new StringBuilder();
            bool host = role == "host";
            string reportPath = System.IO.Path.Combine(dir, role + ".txt");
            void Flush() { try { System.IO.File.WriteAllText(reportPath, log.ToString()); } catch { } }
            void Mark(string step) { try { System.IO.File.WriteAllText(System.IO.Path.Combine(dir, $"{role}.{step}"), ""); } catch { } }
            bool Has(string who, string step) => System.IO.File.Exists(System.IO.Path.Combine(dir, $"{who}.{step}"));
            var net = Net.NetSession.Instance;
            if (net == null) { log.AppendLine("FAIL  the multiplayer is there"); Flush(); Mark("done"); Application.Quit(); yield break; }
            QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
            for (int i = 0; i < 60; i++) yield return null;
            if (host)
            {
                string path = System.Environment.GetEnvironmentVariable("VRPERF_SAVE");
                if (!string.IsNullOrEmpty(path) && System.IO.File.Exists(path))
                {
                    string err = "never finished"; var sw = System.Diagnostics.Stopwatch.StartNew();
                    yield return SaveGame.Load(path, e => err = e);
                    SaveGame.CurrentName = null; // (a copy: nothing is ever saved into the player's own)
                    log.AppendLine(err == null ? $"INFO  loaded {System.IO.Path.GetFileName(path)} in {sw.Elapsed.TotalSeconds:0.0} s: {World.CountryGround.WorkedKeys().Count} worked country pieces, map {(World.WorldGen.Generated ? World.WorldGen.Current.size.ToString() : "hand-made")}" : $"FAIL  loaded the save ({err})");
                }
                else log.AppendLine("INFO  no save given: the fresh world");
                for (int i = 0; i < 60; i++) yield return null;
                net.Host();
                float h0 = Time.realtimeSinceStartup; while (!(Net.NetSession.InSession && net.IsHost) && Time.realtimeSinceStartup - h0 < 10f) yield return null;
                log.AppendLine($"INFO  hosting: {Net.NetSession.InSession}"); Flush();
                for (int i = 0; i < 30; i++) yield return null;
                Mark("hosted");
                var fr = new Frames(); double t0 = Time.realtimeSinceStartupAsDouble;
                while (!Has("join", "done") && Time.realtimeSinceStartupAsDouble - t0 < 240.0) { yield return null; fr.Tick(Time.realtimeSinceStartupAsDouble - t0); }
                log.AppendLine("INFO  " + fr.Sum("the host while the friend joined"));
                fr.slowMs.Sort((a, b) => b.ms.CompareTo(a.ms));
                for (int i = 0; i < Mathf.Min(15, fr.slowMs.Count); i++) log.AppendLine("INFO    " + fr.slow[fr.slowMs[i].at]);
                Flush(); Mark("done");
                for (int i = 0; i < 30; i++) yield return null;
                Application.Quit(); yield break;
            }
            {
                float w0 = Time.realtimeSinceStartup; while (!Has("host", "hosted") && Time.realtimeSinceStartup - w0 < 300f) yield return null;
                if (!Has("host", "hosted")) { log.AppendLine("FAIL  the host is up"); Flush(); Mark("done"); Application.Quit(); yield break; }
                for (int i = 0; i < 60; i++) yield return null;
                var fr = new Frames(); double t0 = Time.realtimeSinceStartupAsDouble;
                net.JoinLan();
                double inSession = -1, inWorld = -1, mapAt = -1, lastLong = -1, curtainUp = -1, curtainDown = -1;
                double End() => inWorld < 0 ? 180.0 : inWorld + 30.0;
                while (Time.realtimeSinceStartupAsDouble - t0 < End())
                {
                    yield return null;
                    double since = Time.realtimeSinceStartupAsDouble - t0;
                    fr.Tick(since);
                    if (fr.ms[fr.ms.Count - 1] > 100f) lastLong = since;
                    if (inSession < 0 && Net.NetSession.InSession) inSession = since;
                    if (mapAt < 0 && World.WorldGen.Generated && !World.WorldGen.Busy) mapAt = since;
                    if (curtainUp < 0 && LoadCurtain.Up) curtainUp = since;
                    if (curtainUp >= 0 && curtainDown < 0 && !LoadCurtain.Up) curtainDown = since;
                    if (inWorld < 0 && inSession >= 0 && net.CrewSize >= crew && GameUI.Instance != null && !GameUI.Instance.InMainMenu) inWorld = since;
                }
                log.AppendLine($"INFO  joined at {inSession:0.0} s, the host's map made by {mapAt:0.0} s, in the world at {inWorld:0.0} s; the last frame over 100 ms at {lastLong:0.0} s; the loading screen up at {curtainUp:0.0} s, down at {curtainDown:0.0} s");
                log.AppendLine("INFO  " + fr.Sum("the friend from the click"));
                var tot = new List<(double ms, string s)>();
                for (int i = 0; i < 64; i++) if (Net.NetSession.MsgN[i] > 0) tot.Add((Net.NetSession.MsgMs[i], $"{MsgName(i)} x{Net.NetSession.MsgN[i]} {Net.NetSession.MsgMs[i]:0} ms"));
                tot.Sort((a, b) => b.ms.CompareTo(a.ms));
                var tl = new StringBuilder("INFO  messages handled in all:"); foreach (var p in tot) tl.Append("  ").Append(p.s);
                log.AppendLine(tl.ToString());
                log.AppendLine($"INFO  messages waiting their turn: up to {Net.NetSession.QueuedMost}, {Net.NetSession.BudgetFrames} frames left some for the next");
                log.AppendLine($"INFO  country pieces made: {World.CountryGround.Made} in {World.CountryGround.MakeMs:0} ms; ground cells read {Net.NetSession.TerrainReadCells} in {Net.NetSession.TerrainReadMs:0} ms");
                fr.slowMs.Sort((a, b) => b.ms.CompareTo(a.ms));
                for (int i = 0; i < Mathf.Min(25, fr.slowMs.Count); i++) log.AppendLine("INFO    " + fr.slow[fr.slowMs[i].at]);
                Flush(); Mark("done");
                for (int i = 0; i < 30; i++) yield return null;
                Application.Quit();
            }
        }
    }
}
