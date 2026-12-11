using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using FPSBase.Core;
using FPSBase.Mining;
using FPSBase.Net;
using FPSBase.World;
using UnityEngine;

namespace FPSBase.DebugTools
{
    /// <summary>
    /// (Dec 10 2026, "a sticky bomb of sorts to throw onto the wall to explode the stone into rocks") Two players (NETBOT_SCRIPT=blast): the
    /// host takes a charge out (the friend sees it in their hand), throws it onto the claim's hard road; on the friend's game it flies,
    /// sticks in the same place and goes off (their flash and bang), the crater is the same depth, every rock it made is there, and the
    /// road there can be dug. Then the friend throws one and the host sees the same.
    /// </summary>
    public partial class NetBot
    {
        IEnumerator BlastScript()
        {
            var net = NetSession.Instance;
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
            var errors = new List<string>();
            void OnLog(string m, string st, LogType t) { if (t == LogType.Exception || t == LogType.Error) errors.Add(m + " " + st.Split('\n')[0]); }
            Application.logMessageReceived += OnLog;
            var site = DigSite.Instance;
            static string F3(float f) => f.ToString("0.000", CultureInfo.InvariantCulture);
            static float P3(string s) => float.Parse(s, CultureInfo.InvariantCulture);

            // two spots of hard road on the claim, the same on both games (found the same way)
            var spots = new List<Vector3>();
            for (float x = site.claimRect.xMin - 40f; x < site.claimRect.xMax + 40f && spots.Count < 2; x += 1f)
                for (float z = site.claimRect.yMin - 40f; z < site.claimRect.yMax + 40f && spots.Count < 2; z += 1f)
                {
                    var q = new Vector3(x, 0f, z);
                    if (!site.Contains(q) || !site.TestHard(q)) continue;
                    bool all = true; for (int i = -4; i <= 4 && all; i++) for (int j = -4; j <= 4 && all; j++) if (!site.TestHard(q + new Vector3(i * 0.25f, 0f, j * 0.25f))) all = false;
                    if (!all || spots.Count == 1 && Vector3.Distance(spots[0], q) < 12f) continue;
                    q.y = site.SurfaceY(q); spots.Add(q);
                }
            Check(spots.Count == 2, $"two spots of hard road to blast ({spots.Count})");
            if (spots.Count < 2) { Application.logMessageReceived -= OnLog; yield return End(); yield break; }

            for (int round = 0; round < 2; round++)
            {
                bool thrower = (round == 0) == host;
                string who = round == 0 ? "host" : "friend";
                Vector3 at = spots[round];
                var bomb = Me.GetComponent<FPSBase.Player.StickyBomb>() ?? Me.gameObject.AddComponent<FPSBase.Player.StickyBomb>();
                Me.PlaceAt(at + new Vector3(14f, 0.3f, round * 3f), 0f);
                int blasts0 = Blast.Count, bangs0 = Blast.Bangs;
                if (thrower)
                {
                    FPSBase.Player.StickyBomb.Carried = 2;
                    bomb.SetOut(true);
                }
                yield return Sync("out" + round);
                if (!thrower) yield return Expect(() => net.AvatarsHoldingBomb >= 1, 6f, $"the {who}'s charge is seen in their hand");
                yield return Sync("seen" + round);
                StickyCharge mine = null;
                if (thrower) mine = bomb.ThrowNow(at + Vector3.up * 1.2f + Vector3.right * 1.5f, new Vector3(-2.5f, 1f, 0f));
                else
                {
                    yield return Expect(() => StickyCharge.All.Count > 0, 5f, $"the {who}'s throw: the charge flies on this game too");
                    yield return Expect(() => StickyCharge.All.Count > 0 && StickyCharge.All[0] != null && StickyCharge.All[0].Stuck, 5f, $"it sticks here too");
                }
                if (thrower)
                {
                    yield return Expect(() => mine != null && mine.Stuck, 5f, $"the {who}'s charge sticks to the road");
                    if (mine != null) { var p = mine.transform.position; Share("stuck" + round, F3(p.x) + "," + F3(p.y) + "," + F3(p.z)); }
                    else Share("stuck" + round, "0,0,0");
                }
                else
                {
                    yield return Get("stuck" + round);
                    var a = got.Split(',');
                    var theirs = new Vector3(P3(a[0]), P3(a[1]), P3(a[2]));
                    var here = StickyCharge.All.Count > 0 && StickyCharge.All[0] != null ? StickyCharge.All[0].transform.position : Vector3.zero;
                    Check(Vector3.Distance(theirs, here) < 0.05f, $"stuck in the same place on both games ({Vector3.Distance(theirs, here):0.000} m apart)");
                }
                // it goes off
                yield return Expect(() => Blast.Count > blasts0, StickyCharge.Fuse + 6f, $"the {who}'s charge goes off on this game");
                Check(Blast.Bangs > bangs0, "with its bang (muted here)");
                yield return Seconds(1f);
                if (thrower)
                {
                    var ids = new List<string>(); foreach (var b in Blast.LastRockList) if (b != null) ids.Add(b.NetId.ToString());
                    Share("rocks" + round, string.Join(",", ids));
                    Share("h" + round, F3(site.SurfaceY(at)));
                    Check(ids.Count >= 3 && Blast.LastBroken > 0.5f, $"it broke the road into rocks ({ids.Count} rocks, {Blast.LastBroken:0.00} m3)");
                }
                else
                {
                    yield return Get("rocks" + round);
                    var ids = new HashSet<int>(); foreach (var s in got.Split(',')) if (int.TryParse(s, out int id)) ids.Add(id);
                    int Have() { int n = 0; foreach (var b in Boulder.All) if (b != null && ids.Contains(b.NetId)) n++; return n; }
                    yield return Expect(() => ids.Count > 0 && Have() == ids.Count, 12f, $"every rock the {who}'s blast made is on this game", () => $"{Have()} of {ids.Count}");
                    yield return Get("h" + round);
                    float theirs = P3(got);
                    yield return Expect(() => Mathf.Abs(site.SurfaceY(at) - theirs) < 0.05f, 12f, "the crater is as deep here", () => $"{site.SurfaceY(at):0.000} here, {theirs:0.000} there");
                    Check(!site.TestHard(at), "the road there is broken (can be dug) on this game too");
                }
                yield return Sync("done" + round);
                // the rocks settle the same: each where the thrower's game has it
                if (thrower)
                {
                    yield return Seconds(4f);
                    var sb = new System.Text.StringBuilder();
                    foreach (var b in Blast.LastRockList) if (b != null) sb.Append(b.NetId).Append(':').Append(F3(b.transform.position.x)).Append(':').Append(F3(b.transform.position.y)).Append(':').Append(F3(b.transform.position.z)).Append(';');
                    Share("rp" + round, sb.ToString());
                }
                else
                {
                    yield return Get("rp" + round, 30f);
                    yield return Seconds(1.5f);
                    float worst = 0f; int n = 0;
                    foreach (var e in got.Split(';'))
                    {
                        var f = e.Split(':'); if (f.Length < 4 || !int.TryParse(f[0], out int id)) continue;
                        var tp = new Vector3(P3(f[1]), P3(f[2]), P3(f[3]));
                        foreach (var b in Boulder.All) if (b != null && b.NetId == id) { worst = Mathf.Max(worst, Vector3.Distance(b.transform.position, tp)); n++; }
                    }
                    Check(n > 0 && worst < 0.3f, $"the rocks lie where they landed on the {who}'s game ({n} rocks, {worst:0.00} m off at most)");
                }
                yield return Sync("end" + round);
                if (thrower) bomb.SetOut(false);
            }
            Application.logMessageReceived -= OnLog;
            Check(errors.Count == 0, $"no errors ({errors.Count}{(errors.Count > 0 ? ": " + errors[0] : "")})");
            yield return End();
        }
    }
}
