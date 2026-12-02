using System.Collections.Generic;
using FPSBase.Core;
using FPSBase.UI;
using FPSBase.Vehicles;
using UnityEngine;

namespace FPSBase.City
{
    /// <summary>(Dec 2026) The phone's Drivers page: your dump trucks, a driver hired for any of them, what each hauls, where it dumps
    /// and where it parks (picked on the map), and sending it off.</summary>
    public static class DriverPhone
    {
        static int sel;
        static int picking; // 1: where it dumps, 2: where it parks
        static Vector2 listScroll;
        static float range = 420f;
        static Vector3 centre; static int centredOn;

        /// <summary>Your dump trucks (ones with a box that tips).</summary>
        public static List<DumpPickup> Trucks()
        {
            var l = new List<DumpPickup>();
            foreach (var v in VehicleBase.All)
                if (v is DumpPickup d && d.isActiveAndEnabled && d.bedVolume != null && d.tailgatePour != null && !d.NetRemote && !(v is MixerTruck)) l.Add(d);
            return l;
        }

        static GUIStyle wrap;
        public static void Draw(Rect area)
        {
            wrap ??= new GUIStyle(ShopTheme.Body) { wordWrap = true };
            ShopTheme.Fill(area, ShopTheme.Card);
            var trucks = Trucks();
            const float listW = 320f, pad = 14f;
            // the trucks
            var list = new Rect(area.x + 8, area.y + 8, listW, area.height - 16);
            ShopTheme.Fill(list, ShopTheme.Deep);
            if (trucks.Count == 0)
            {
                GUI.Label(new Rect(list.x + 12, list.y + 12, list.width - 24, 120), "You don't have a dump truck yet. Buy one at the dealer, then hire a driver for it here.", wrap);
                return;
            }
            DumpPickup t = null;
            foreach (var d in trucks) if (d.GetInstanceID() == sel) t = d;
            if (t == null) { t = trucks[0]; sel = t.GetInstanceID(); }
            float rowH = 62f;
            var view = new Rect(0, 0, listW - 20, Mathf.Max(list.height - 12, trucks.Count * (rowH + 6)));
            listScroll = GUI.BeginScrollView(new Rect(list.x + 6, list.y + 6, listW - 12, list.height - 12), listScroll, view);
            for (int i = 0; i < trucks.Count; i++)
            {
                var d = trucks[i]; var hd = HiredDriver.Of(d);
                var rr = new Rect(0, i * (rowH + 6), view.width, rowH);
                bool on = d == t;
                ShopTheme.Fill(rr, on ? ShopTheme.CardHover : ShopTheme.Card);
                GUI.Label(new Rect(rr.x + 10, rr.y + 5, rr.width - 20, 22), d.displayName, ShopTheme.CardName);
                GUI.Label(new Rect(rr.x + 10, rr.y + 27, rr.width - 20, 32), hd != null ? Snip(hd.Line1, 58) : "No driver", ShopTheme.DimStyle);
                if (GUI.Button(rr, GUIContent.none, GUIStyle.none)) { sel = d.GetInstanceID(); picking = 0; }
            }
            GUI.EndScrollView();

            // the one picked
            var r = new Rect(list.xMax + pad, area.y + 12, area.xMax - list.xMax - pad * 2f, area.height - 24);
            float y = r.y;
            var drv = HiredDriver.Of(t);
            GUI.Label(new Rect(r.x, y, r.width, 28), t.displayName + (drv != null ? $"  ·  {drv.driverName} driving" : ""), ShopTheme.Heading); y += 32;
            if (drv == null)
            {
                GUI.Label(new Rect(r.x, y, r.width, 64), $"Hire a driver to haul with it: ${HiredDriver.HireCost:0} to take them on, then ${HiredDriver.TripPay:0} a trip. They park where you say, wait for you to load them, take the load where you say and come back. Or they fetch gravel, sand or topsoil from the landscape supply (paid for out of your money).", wrap);
                y += 72;
                if (GUI.Button(new Rect(r.x, y, 300, 46), $"Hire a driver  (${HiredDriver.HireCost:0})", ShopTheme.BuyButton))
                {
                    if (t.Occupied) GameUI.Toast("Get out of it first.");
                    else if (Economy.Instance != null && !Economy.Instance.TrySpend(HiredDriver.HireCost)) GameUI.Toast("Not enough money to hire a driver.");
                    else { var h = HiredDriver.Hire(t); GameUI.Toast($"{h.driverName} is driving the {t.displayName}. Tell them where to dump."); picking = 1; }
                }
                y += 56;
            }
            else
            {
                GUI.Label(new Rect(r.x, y, r.width, 44), $"{drv.Status}   (trips: {drv.Trips})", wrap); y += 46;
                // what it hauls
                Row(r, ref y, "Hauls", new[] { "What you load in it", "Gravel", "Sand", "Topsoil" }, drv.job == HiredDriver.Job.Haul ? 0 : 1 + drv.fetchKind, k =>
                {
                    if (k == 0) drv.job = HiredDriver.Job.Haul; else { drv.job = HiredDriver.Job.Fetch; drv.fetchKind = k - 1; drv.dumpAt = HiredDriver.Dump.Spot; }
                });
                if (drv.job == HiredDriver.Job.Haul)
                    Row(r, ref y, "Dumps at", new[] { drv.haveDump ? "Your spot (on the map)" : "Pick a spot on the map", "The gold wash plant" }, drv.dumpAt == HiredDriver.Dump.Spot ? 0 : 1, k =>
                    {
                        drv.dumpAt = k == 0 ? HiredDriver.Dump.Spot : HiredDriver.Dump.WashPlant;
                        if (k == 0) picking = 1;
                    });
                else
                    Row(r, ref y, "Dumps at", new[] { drv.haveDump ? "Your spot (on the map)" : "Pick a spot on the map" }, 0, k => picking = 1);
                Row(r, ref y, "Parks at", new[] { picking == 2 ? "Click the map..." : "Pick on the map", "Where it is now" }, picking == 2 ? 0 : -1, k =>
                {
                    if (k == 0) picking = 2;
                    else { drv.parkSpot = t.transform.position; drv.havePark = true; picking = 0; GameUI.Toast($"{drv.driverName} parks here."); }
                });
                if (drv.job == HiredDriver.Job.Haul)
                {
                    bool g = GUI.Toggle(new Rect(r.x, y, r.width, 26), drv.goWhenFull, "  Leaves as soon as it's loaded");
                    if (g != drv.goWhenFull) drv.goWhenFull = g;
                    y += 32;
                }
                float bw = Mathf.Min(200f, (r.width - 20f) / 3f);
                if (GUI.Button(new Rect(r.x, y, bw, 44), "Send it now", ShopTheme.BuyButton)) { if (t.Occupied) GameUI.Toast("Get out of it first."); else drv.Go(); }
                if (GUI.Button(new Rect(r.x + bw + 10, y, bw, 44), "Park it", ShopTheme.PlainButton)) drv.Park();
                if (GUI.Button(new Rect(r.x + (bw + 10) * 2, y, bw, 44), "Let them go", ShopTheme.PlainButton)) { GameUI.Toast($"{drv.driverName} has gone home."); drv.LetGo(); }
                y += 54;
            }

            // the map: where it is, where it dumps and parks
            var mv = MapView.Instance;
            float mapH = r.yMax - y;
            if (mv == null || mapH < 120f) return;
            if (centredOn != sel) { centredOn = sel; centre = t.transform.position; }
            float side = Mathf.Min(r.width, mapH);
            var ms = new Rect(r.x, y, side, mapH);
            float aspect = ms.width / ms.height;
            var vw = new Rect(centre.x - range * aspect * 0.5f, centre.z - range * 0.5f, range * aspect, range);
            mv.Draw(ms, vw, false, t.transform.position, t.transform.eulerAngles.y);
            if (drv != null)
            {
                if (drv.haveDump && drv.dumpAt == HiredDriver.Dump.Spot) Pin(ms, vw, drv.dumpSpot, new Color(1f, 0.55f, 0.1f), "dump");
                if (drv.havePark) Pin(ms, vw, drv.parkSpot, new Color(0.35f, 0.7f, 1f), "park");
                if (drv.route.Count > 1)
                    for (int i = 0; i + 1 < drv.route.Count; i++)
                    {
                        Vector2 a = M(ms, vw, drv.route[i]), b = M(ms, vw, drv.route[i + 1]);
                        int n = Mathf.CeilToInt((b - a).magnitude / 5f);
                        for (int s = 0; s <= n; s++) { var q = Vector2.Lerp(a, b, s / (float)Mathf.Max(1, n)); if (ms.Contains(q)) ShopTheme.Fill(new Rect(q.x - 1.5f, q.y - 1.5f, 3, 3), new Color(1f, 0.9f, 0.4f, 0.8f)); }
                    }
            }
            Pin(ms, vw, t.transform.position, Color.white, null);
            // zoom, and which way it moves
            var zr = new Rect(ms.xMax + 8, ms.y, 44, 40);
            if (GUI.Button(zr, "+", ShopTheme.PlainButton)) range = Mathf.Max(80f, range * 0.7f);
            if (GUI.Button(new Rect(zr.x, zr.y + 46, 44, 40), "−", ShopTheme.PlainButton)) range = Mathf.Min(2400f, range / 0.7f);
            if (GUI.Button(new Rect(zr.x, zr.y + 92, 44, 40), "◎", ShopTheme.PlainButton)) centre = t.transform.position;
            if (drv != null)
            {
                GUI.Label(new Rect(ms.xMax + 60, ms.y, r.xMax - ms.xMax - 60, 120),
                    picking == 1 ? "Click the map where it dumps." : picking == 2 ? "Click the map where it parks." : "Orange: where it dumps.\nBlue: where it parks.\nRight-drag the map to move it.", wrap);
            }
            var e = Event.current;
            if (e.type == EventType.MouseDrag && e.button == 1 && ms.Contains(e.mousePosition))
            {
                centre.x -= e.delta.x / ms.width * vw.width; centre.z += e.delta.y / ms.height * vw.height; e.Use();
            }
            if (drv != null && picking != 0 && e.type == EventType.MouseDown && e.button == 0 && ms.Contains(e.mousePosition))
            {
                Vector3 w = mv.ToWorld(ms, vw, e.mousePosition);
                w.y = RoutePlanner.GroundAt(w);
                if (picking == 1) { drv.dumpSpot = w; drv.haveDump = true; GameUI.Toast($"{drv.driverName} dumps there."); }
                else { drv.parkSpot = w; drv.havePark = true; GameUI.Toast($"{drv.driverName} parks there."); }
                picking = 0;
                e.Use();
            }
        }

        static void Row(Rect r, ref float y, string label, string[] opts, int on, System.Action<int> pick)
        {
            GUI.Label(new Rect(r.x, y + 8, 90, 26), label, ShopTheme.Body);
            float x = r.x + 92, w = Mathf.Min(220f, (r.width - 92f) / opts.Length - 6f);
            for (int k = 0; k < opts.Length; k++)
            {
                if (GUI.Button(new Rect(x, y, w, 38), opts[k], k == on ? ShopTheme.TabOn : ShopTheme.Tab)) pick(k);
                x += w + 6;
            }
            y += 44;
        }

        static Vector2 M(Rect s, Rect v, Vector3 p) => new Vector2(s.x + (p.x - v.x) / v.width * s.width, s.yMax - (p.z - v.y) / v.height * s.height);

        static void Pin(Rect s, Rect v, Vector3 p, Color c, string label)
        {
            var q = M(s, v, p);
            if (!s.Contains(q)) return;
            var was = GUI.color; GUI.color = c;
            GUI.DrawTexture(new Rect(q.x - 9, q.y - 9, 18, 18), MapView.Pin);
            GUI.color = was;
            if (label != null) GUI.Label(new Rect(q.x + 10, q.y - 11, 60, 22), label, ShopTheme.Small);
        }

        static string Snip(string s, int n) => s == null ? "" : s.Length <= n ? s : s.Substring(0, n - 1) + "…";
    }
}
