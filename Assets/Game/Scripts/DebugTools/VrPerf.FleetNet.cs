using System.Collections;
using System.Collections.Generic;
using System.Text;
using FPSBase.Core;
using FPSBase.Vehicles;
using UnityEngine;

namespace FPSBase.DebugTools
{
    /// <summary>
    /// (Dec 11 2026, "optimise all the vehicles ... im at 33 fps and when moving at 20ish", the player's log: 56-61 fps alone,
    /// 21-30 fps hosting a friend) A player's own world (FLEET_SAVE) hosted with a friend, timed on the host: digging with its 20 t
    /// alone first, then with the friend in the world standing by, then with the friend driving a dozer round.
    /// NetBot with NETBOT_SCRIPT=fleetnet, roles host and join, crew 2. A development build also records each part (perf_spot5x).
    /// </summary>
    public static partial class VrPerf
    {
        public static IEnumerator RunFleetNet(string role, string dir, int crew)
        {
            var log = new StringBuilder();
            bool host = role == "host";
            string reportPath = System.IO.Path.Combine(dir, role + ".txt");
            void Flush() { try { System.IO.File.WriteAllText(reportPath, log.ToString()); } catch { } }
            void Mark(string step) { try { System.IO.File.WriteAllText(System.IO.Path.Combine(dir, $"{role}.{step}"), ""); } catch { } }
            bool Has(string who, string step) => System.IO.File.Exists(System.IO.Path.Combine(dir, $"{who}.{step}"));
            IEnumerator Until(System.Func<bool> c, float secs, string what)
            {
                float u0 = Time.realtimeSinceStartup; bool ok = false;
                while (Time.realtimeSinceStartup - u0 < secs) { try { ok = c(); } catch { ok = false; } if (ok) break; yield return null; }
                log.AppendLine($"{(ok ? "PASS" : "FAIL")}  {what}  ({Time.realtimeSinceStartup - u0:0.0} s)"); Flush();
            }
            void Quit() { Flush(); Mark("done"); Application.Quit(); }
            var net = Net.NetSession.Instance;
            if (net == null) { log.AppendLine("FAIL  the multiplayer is there"); Quit(); yield break; }
            QualitySettings.vSyncCount = 0; Application.targetFrameRate = host ? -1 : 60;
            var pi = Object.FindFirstObjectByType<PlayerInteractor>(FindObjectsInactive.Include);
            int frames = LongN, n = 50;

            if (host)
            {
                string path = System.Environment.GetEnvironmentVariable("FLEET_SAVE");
                if (string.IsNullOrEmpty(path) || !System.IO.File.Exists(path)) { log.AppendLine($"FAIL  the save to measure is there ({path})"); Quit(); yield break; }
                string err = "never finished";
                // (as the game's own Load does: the main menu's machines packed up first, the menu closed after; left working, the menu's
                // excavator and yours pulled the loose dirt's window back and forth across the map, 1 frame a second)
                UI.MenuScene.Stop();
                yield return null;
                yield return SaveGame.Load(path, e => err = e);
                if (GameUI.Instance != null) typeof(GameUI).GetMethod("CloseMenu", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.Invoke(GameUI.Instance, null);
                SaveGame.CurrentName = null; // (a copy: nothing is saved into the player's own)
                if (err != null) { log.AppendLine($"FAIL  loaded the save ({err})"); Quit(); yield break; }
                for (int i = 0; i < 60; i++) yield return null;
                pi = Object.FindFirstObjectByType<PlayerInteractor>(FindObjectsInactive.Include);
                var vs = Object.FindObjectsByType<VehicleBase>(FindObjectsSortMode.None);
                { var sb = new StringBuilder(); foreach (var v in vs) sb.Append($" {v.displayName} at {v.transform.position:0};"); log.AppendLine($"INFO  {System.IO.Path.GetFileName(path)}: {vs.Length} machines:{sb}"); }
                // (the save's own 20 t: not one of the main menu's machines on its dirt field, if any are still about)
                MiniExcavator ex = null; Vector3 menuField = new Vector3(-10f, 0f, -54f);
                foreach (var v in vs) if (v is MiniExcavator m && m.displayName.Contains("20 t") && (ex == null || (m.transform.position - menuField).sqrMagnitude > (ex.transform.position - menuField).sqrMagnitude)) ex = m;
                log.AppendLine($"INFO  digging with the {(ex != null ? ex.displayName + " at " + ex.transform.position.ToString("0") : "none")}");
                if (ex == null || pi == null) { log.AppendLine("FAIL  a 20 t excavator in the save, and you"); Quit(); yield break; }
                // (where the friend goes: beside it)
                System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "host.val.at"), string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:R};{1:R};{2:R}", ex.transform.position.x, ex.transform.position.y, ex.transform.position.z));
                pi.PlaceAt(ex.transform.position - ex.transform.right * 4f, 0f);
                for (int i = 0; i < 10; i++) yield return null;
                yield return Settle(3000);
                ex.Interact(pi);
                var vcam = ex.vehicleCamera;
                float t0 = Time.time;
                System.Action dig = () =>
                {
                    if (vcam != null) vcam.TestCabView(true, 18f, 0f);
                    float t = (Time.time - t0) % 11f;
                    Controls.TestHeld.Clear();
                    if (t < 2.5f) { Controls.TestHeld[GameAction.BoomDown] = 0.8f; Controls.TestHeld[GameAction.StickOut] = 0.6f; }
                    else if (t < 5.5f) { Controls.TestHeld[GameAction.StickIn] = 1f; Controls.TestHeld[GameAction.ExBucketCurl] = 0.7f; Controls.TestHeld[GameAction.BoomDown] = 0.15f; }
                    else if (t < 7.5f) { Controls.TestHeld[GameAction.BoomUp] = 1f; Controls.TestHeld[GameAction.SwingLeft] = 0.8f; Controls.TestHeld[GameAction.ExBucketCurl] = 0.3f; }
                    else if (t < 9f) { Controls.TestHeld[GameAction.ExBucketDump] = 1f; Controls.TestHeld[GameAction.StickOut] = 0.5f; }
                    else { Controls.TestHeld[GameAction.SwingRight] = 0.8f; Controls.TestHeld[GameAction.BoomDown] = 0.3f; }
                };
                for (int i = 0; i < 300; i++) { dig(); yield return null; }
                yield return Spot(log, reportPath, $"alone: digging with the {ex.displayName}", n++, frames, dig);
                Flush();
                // hosted: the friend comes in and stands by
                net.Host();
                yield return Until(() => Net.NetSession.InSession && net.IsHost, 10f, "the host's game is up");
                Mark("hosted");
                float w0 = Time.realtimeSinceStartup;
                while (!Has("join", "in") && Time.realtimeSinceStartup - w0 < 300f) { dig(); yield return null; }
                log.AppendLine($"{(Has("join", "in") ? "PASS" : "FAIL")}  the friend is in the world  ({Time.realtimeSinceStartup - w0:0} s)"); Flush();
                for (int i = 0; i < 600; i++) { dig(); yield return null; }
                log.AppendLine($"INFO  hosting: still in the {ex.displayName}: {ex != null && ex.Occupied}, {Grains.GrainSim.I?.AliveCount ?? 0} grains loose, it's cut {ex.StatCut:0.00} m3 so far");
                yield return Spot(log, reportPath, $"hosting, the friend standing by: digging with the {ex.displayName}", n++, frames, dig);
                Flush();
                // the friend drives a dozer about
                Mark("drive");
                w0 = Time.realtimeSinceStartup;
                while (!Has("join", "driving") && Time.realtimeSinceStartup - w0 < 60f) { dig(); yield return null; }
                for (int i = 0; i < 300; i++) { dig(); yield return null; }
                int remote = 0, driven = 0; foreach (var v in VehicleBase.All) if (v != null && v.NetRemote) { remote++; if (v.NetRemoteDriven) driven++; }
                log.AppendLine($"INFO  the host sees {remote} machines a friend runs, {driven} being driven");
                long tm0 = Net.NetSession.TerrainMsgs, tc0 = Net.NetSession.TerrainMsgCells; int tf0 = Time.frameCount;
                yield return Spot(log, reportPath, $"hosting, the friend driving a dozer: digging with the {ex.displayName}", n++, frames, dig);
                log.AppendLine($"INFO    dug ground sent: {Net.NetSession.TerrainMsgs - tm0} messages, {Net.NetSession.TerrainMsgCells - tc0} squares in {Time.frameCount - tf0} frames; {Mining.DigSite.All.Count} dig grounds");
                if (Mining.DigSite.NetWhyOn)
                {
                    log.AppendLine($"INFO    of the squares sent all game, {Mining.DigSite.NetSentSame} of {Mining.DigSite.NetSentAll} were the same as when last sent");
                    var why = new List<KeyValuePair<string, int>>(Mining.DigSite.NetWhy); why.Sort((a, b) => b.Value.CompareTo(a.Value));
                    for (int i = 0; i < Mathf.Min(25, why.Count); i++) log.AppendLine($"INFO    marked x{why[i].Value * 500}: {why[i].Key}");
                }
                Controls.TestHeld.Clear();
                log.AppendLine("PASS  measured");
                Quit();
                yield break;
            }

            // the friend
            yield return Until(() => Has("host", "hosted"), 600f, "the host is up");
            for (int i = 0; i < 60; i++) yield return null;
            net.JoinLan();
            yield return Until(() => Net.NetSession.InSession && !net.IsHost, 60f, "joined the host's game");
            yield return Until(() => GameUI.Instance != null && !GameUI.Instance.InMainMenu, 120f, "in the world");
            for (int i = 0; i < 300; i++) yield return null;
            pi = Object.FindFirstObjectByType<PlayerInteractor>(FindObjectsInactive.Include);
            Vector3 at = Vector3.zero;
            try { var p = System.IO.File.ReadAllText(System.IO.Path.Combine(dir, "host.val.at")).Split(';'); var ic = System.Globalization.CultureInfo.InvariantCulture; at = new Vector3(float.Parse(p[0], ic), float.Parse(p[1], ic), float.Parse(p[2], ic)); } catch { }
            if (pi != null) pi.PlaceAt(at + new Vector3(8f, 1f, -8f), 0f);
            for (int i = 0; i < 120; i++) yield return null;
            Mark("in");
            // (a friend's copy: its own camera off, the host's game is what's timed)
            foreach (var c in Camera.allCameras) c.enabled = false;
            while (!Has("host", "drive") && !Has("host", "done")) yield return null;
            VehicleBase dz = null; float best = 1e9f;
            foreach (var v in VehicleBase.All) if (v is Bulldozer && v != null && !v.Occupied) { float d = (v.transform.position - at).sqrMagnitude; if (d < best) { best = d; dz = v; } }
            if (dz != null && pi != null)
            {
                pi.PlaceAt(dz.transform.position - dz.transform.right * 3f, 0f);
                for (int i = 0; i < 5; i++) yield return null;
                dz.Interact(pi);
                for (int i = 0; i < 30; i++) yield return null;
                log.AppendLine($"INFO  join: driving the {dz.displayName} (sat in it: {dz.Occupied})");
            }
            else log.AppendLine("INFO  join: no dozer to drive");
            Mark("driving");
            var sw = System.Diagnostics.Stopwatch.StartNew(); int fr = 0;
            while (!Has("host", "done") && sw.Elapsed.TotalSeconds < 900.0)
            {
                Controls.TestHeld.Clear();
                Controls.TestHeld[GameAction.DriveForward] = 1f; Controls.TestHeld[GameAction.SteerLeft] = 0.25f; Controls.TestHeld[GameAction.BladeUp] = 1f;
                yield return null; fr++;
            }
            Controls.TestHeld.Clear();
            log.AppendLine($"INFO  join: drove for {sw.Elapsed.TotalSeconds:0} s at {fr / System.Math.Max(0.1, sw.Elapsed.TotalSeconds):0} frames a second");
            Quit();
        }
    }
}
