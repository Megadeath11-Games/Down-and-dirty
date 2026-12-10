using System.Collections.Generic;
using FPSBase.Vehicles;
using UnityEngine;

namespace FPSBase.EditorTools
{
    /// <summary>
    /// (Dec 10 2026, "make models for jetboats that are detailed and float on the water along with a trailer, that carrys it")
    /// A 5.7 m welded-aluminium river jetboat (a V-bottom hull lofted from the same sections it floats on, painted topsides with a
    /// stripe, rub rail, foredeck, two consoles with wrap windscreens, gauges and a turning wheel, bucket seats, a rear bench,
    /// the engine box, the jet unit with its turning nozzle and reverse bucket, bow rail, nav lights, cleats) and its bumper-pull
    /// galvanised trailer (carpeted bunks, keel rollers, winch post with bow stop and strap, guide-ons, fenders, lights).
    /// Built in this project's own coordinates: x across (right), y up, z forward.
    /// </summary>
    public static partial class ProjectBootstrap
    {
        class BoatMats { public Material alloy, hull, stripe, inside, floor, deck, vinyl, vinylAccent, carpet, galv, tail, green, rubber, gauge; }

        static BoatMats BuildBoatMats(FleetMats fm) => new BoatMats
        {
            alloy = Flat("Boat_Alloy", new Color(0.70f, 0.72f, 0.75f), 0.55f, 0.85f),
            hull = fm.Paint(Hex(0x9f1239)),
            stripe = fm.Paint(Hex(0xf8fafc)),
            inside = Flat("Boat_Interior", Hex(0x6b7280), 0.25f, 0.2f),
            floor = Flat("Boat_NonSkid", Hex(0x1f2937), 0.05f),
            deck = Flat("Boat_Deck", Hex(0xe5e7eb), 0.35f),
            vinyl = Flat("Boat_Vinyl", Hex(0xf5f5f4), 0.45f),
            vinylAccent = Flat("Boat_VinylRed", Hex(0x9f1239), 0.45f),
            carpet = Flat("Boat_BunkCarpet", Hex(0x374151), 0.02f),
            galv = Flat("Boat_Galvanised", new Color(0.62f, 0.64f, 0.66f), 0.4f, 0.7f),
            tail = Flat("Boat_Trailer_tail", Hex(0xdc2626), 0.7f),
            green = Flat("Boat_NavGreen", Hex(0x16a34a), 0.7f),
            rubber = Flat("Boat_Rubber", Hex(0x111827), 0.15f),
            gauge = Flat("Boat_GaugeFace", Hex(0x0f172a), 0.9f),
        };

        // ------------------------------------------------------------------ the boat

        static GameObject BuildJetboat(FleetMats fm, TransportMats tm)
        {
            const string id = "Jetboat57";
            var bm = BuildBoatMats(fm);
            var root = new GameObject("Jetboat 5.7 m");
            var t = root.transform;
            var g = new Geo();
            const float floorY = 0.30f, cockpitFront = 1.15f;
            float S = JetBoat.Stern, bowZ = JetBoat.Stern + JetBoat.Length;

            // the hull, lofted from its sections (outside, inside, floor, foredeck, gunwale, rub rail)
            const int n = 30;
            var zs = new float[n + 1];
            for (int i = 0; i <= n; i++) zs[i] = Mathf.Lerp(S, bowZ - 0.002f, i / (float)n);
            Vector3 Side(float z, float f, int s)
            {
                JetBoat.Section(z, out _, out float ch, out float cy, out float sh, out float sy);
                return new Vector3(s * Mathf.Lerp(ch, sh, f), Mathf.Lerp(cy, sy, f), z);
            }
            for (int i = 0; i < n; i++)
            {
                float za = zs[i], zb = zs[i + 1];
                JetBoat.Section(za, out float ka, out float cha, out float cya, out float sha, out float sya);
                JetBoat.Section(zb, out float kb, out float chb, out float cyb, out float shb, out float syb);
                foreach (int s in new[] { -1, 1 })
                {
                    // bottom: keel to chine (bare alloy), with a lifting strake
                    g.Quad(bm.alloy, new Vector3(0f, ka, za), new Vector3(s * cha, cya, za), new Vector3(s * chb, cyb, zb), new Vector3(0f, kb, zb), new Vector3(s * 0.3f, -1f, 0.1f));
                    // the side, painted, with a white stripe
                    float[] bands = { 0f, 0.52f, 0.66f, 1f };
                    for (int k = 0; k < 3; k++)
                        g.Quad(k == 1 ? bm.stripe : bm.hull, Side(za, bands[k], s), Side(za, bands[k + 1], s), Side(zb, bands[k + 1], s), Side(zb, bands[k], s), new Vector3(s, 0f, 0.25f));
                    // gunwale cap (alloy) and the black rub rail just under it
                    Vector3 oa = new Vector3(s * sha, sya, za), ob = new Vector3(s * shb, syb, zb);
                    Vector3 ia = new Vector3(s * Mathf.Max(0f, sha - 0.06f), sya, za), ib = new Vector3(s * Mathf.Max(0f, shb - 0.06f), syb, zb);
                    g.Quad(bm.alloy, oa, ob, ib, ia, Vector3.up);
                    Vector3 r0a = oa + new Vector3(s * 0.025f, -0.03f, 0f), r1a = oa + new Vector3(s * 0.025f, -0.10f, 0f);
                    Vector3 r0b = ob + new Vector3(s * 0.025f, -0.03f, 0f), r1b = ob + new Vector3(s * 0.025f, -0.10f, 0f);
                    g.Quad(bm.rubber, r0a, r0b, r1b, r1a, new Vector3(s, 0f, 0f));
                    g.Quad(bm.rubber, oa + new Vector3(0f, -0.03f, 0f), ob + new Vector3(0f, -0.03f, 0f), r0b, r0a, Vector3.up);
                    g.Quad(bm.rubber, oa + new Vector3(0f, -0.10f, 0f), ob + new Vector3(0f, -0.10f, 0f), r1b, r1a, Vector3.down);
                    if (za < cockpitFront)
                    {
                        // inside the cockpit: the inner skin from the floor up to the gunwale
                        Vector3 Inner(float z, float sh2, float sy2, float ch2, float cy2)
                        {
                            float f = Mathf.InverseLerp(cy2, sy2, floorY);
                            return new Vector3(s * (Mathf.Lerp(ch2, sh2, f) - 0.04f), floorY, z);
                        }
                        float zc = Mathf.Min(zb, cockpitFront);
                        JetBoat.Section(zc, out _, out float chc, out float cyc, out float shc, out float syc);
                        Vector3 fa = Inner(za, sha, sya, cha, cya), fb = Inner(zc, shc, syc, chc, cyc);
                        Vector3 ta = new Vector3(s * (sha - 0.06f), sya, za), tb = new Vector3(s * (shc - 0.06f), syc, zc);
                        g.Quad(bm.inside, fa, fb, tb, ta, new Vector3(-s, 0f, 0f));
                        // the non-skid floor
                        g.Quad(bm.floor, new Vector3(0f, floorY, za), fa, fb, new Vector3(0f, floorY, zc), Vector3.up);
                    }
                    if (zb > cockpitFront)
                    {
                        // the foredeck, crowned a little
                        float z0 = Mathf.Max(za, cockpitFront);
                        JetBoat.Section(z0, out _, out _, out _, out float sh0, out float sy0);
                        g.Quad(bm.deck, new Vector3(s * (sh0 - 0.06f), sy0, z0), new Vector3(s * Mathf.Max(0f, shb - 0.06f), syb, zb),
                            new Vector3(0f, syb + 0.05f, zb), new Vector3(0f, sy0 + 0.05f, z0), Vector3.up);
                    }
                }
            }
            // the transom (outside painted, inside grey) and the bulkhead at the front of the cockpit
            {
                JetBoat.Section(S, out float k, out float ch, out float cy, out float sh, out float sy);
                foreach (int s in new[] { -1, 1 })
                {
                    g.Quad(bm.hull, new Vector3(0f, k, S), new Vector3(s * ch, cy, S), new Vector3(s * sh, sy, S), new Vector3(0f, sy, S), Vector3.back);
                    g.Quad(bm.inside, new Vector3(0f, floorY, S + 0.03f), new Vector3(s * (sh - 0.06f), floorY, S + 0.03f), new Vector3(s * (sh - 0.06f), sy, S + 0.03f), new Vector3(0f, sy, S + 0.03f), Vector3.forward);
                }
                JetBoat.Section(cockpitFront, out _, out _, out _, out float shf, out float syf);
                foreach (int s in new[] { -1, 1 })
                    g.Quad(bm.inside, new Vector3(0f, floorY, cockpitFront), new Vector3(s * (shf - 0.08f), floorY, cockpitFront), new Vector3(s * (shf - 0.06f), syf, cockpitFront), new Vector3(0f, syf + 0.05f, cockpitFront), Vector3.back);
                g.Box(bm.deck, new Vector3(0f, (floorY + syf) * 0.5f, cockpitFront - 0.012f), new Vector3(0.55f, 0.36f, 0.02f)); // storage hatch
                g.Box(fm.chrome, new Vector3(0f, (floorY + syf) * 0.5f + 0.1f, cockpitFront - 0.03f), new Vector3(0.12f, 0.025f, 0.03f));
            }
            // lifting strakes along the bottom
            foreach (int s in new[] { -1, 1 })
                foreach (float x in new[] { 0.32f, 0.62f })
                    for (float z = S + 0.1f; z < 0.6f; z += 0.5f)
                        g.Box(bm.alloy, new Vector3(s * x, JetBoat.BottomY(x, z + 0.25f) - 0.012f, z + 0.25f), new Vector3(0.035f, 0.03f, 0.5f), Quaternion.Euler(0f, 0f, -s * 12f));
            g.Box(fm.dark, new Vector3(0f, 0.012f, -2.1f), new Vector3(0.34f, 0.02f, 0.62f)); // the jet's intake grate
            for (int k = 0; k < 6; k++) g.Box(bm.alloy, new Vector3(0f, 0.004f, -2.35f + k * 0.1f), new Vector3(0.34f, 0.012f, 0.02f));

            // consoles: driver's on the right (wheel, gauges, GPS), passenger's on the left (grab handle); wrap windscreens
            const float conZ = 0.62f, conD = 0.5f, conTop = 0.96f;
            foreach (int s in new[] { -1, 1 })
            {
                float cx = s * 0.52f, w = 0.72f;
                g.Box(bm.deck, new Vector3(cx, (floorY + conTop - 0.1f) * 0.5f, conZ), new Vector3(w, conTop - 0.1f - floorY, conD));
                g.Box(bm.deck, new Vector3(cx, conTop - 0.03f, conZ - 0.04f), new Vector3(w, 0.12f, conD + 0.08f), Quaternion.Euler(-14f, 0f, 0f));
                g.Box(bm.vinylAccent, new Vector3(cx, floorY + 0.06f, conZ - conD * 0.5f - 0.005f), new Vector3(w, 0.1f, 0.01f)); // kick plate
                // windscreen: a centre pane and a wrapped side pane, framed
                float ws = conZ + 0.14f, wy = conTop + 0.2f;
                var tilt = Quaternion.Euler(-32f, 0f, 0f);
                g.Box(fm.glass, new Vector3(cx - s * 0.05f, wy, ws), new Vector3(w - 0.12f, 0.42f, 0.012f), tilt);
                g.Box(fm.glass, new Vector3(cx + s * (w * 0.5f - 0.02f), wy, ws - 0.14f), new Vector3(0.3f, 0.4f, 0.012f), Quaternion.Euler(0f, s * 70f, 0f) * tilt);
                g.Box(fm.chrome, new Vector3(cx - s * 0.05f, wy + 0.18f, ws + 0.11f), new Vector3(w - 0.1f, 0.025f, 0.025f));
                g.Box(fm.chrome, new Vector3(cx - s * (w * 0.5f + 0.02f), wy, ws), new Vector3(0.025f, 0.44f, 0.025f), tilt);
                if (s < 0)
                {
                    g.Box(fm.chrome, new Vector3(cx, conTop + 0.05f, conZ - 0.28f), new Vector3(0.42f, 0.025f, 0.025f)); // grab rail
                    foreach (int e in new[] { -1, 1 }) g.Box(fm.chrome, new Vector3(cx + e * 0.2f, conTop, conZ - 0.27f), new Vector3(0.025f, 0.1f, 0.025f));
                    g.Box(bm.floor, new Vector3(cx, conTop - 0.02f, conZ - 0.02f), new Vector3(0.36f, 0.02f, 0.26f), Quaternion.Euler(-14f, 0f, 0f)); // glovebox lid
                }
                else
                {
                    // the dash: three gauges, a GPS screen, switches and the throttle
                    var dashRot = Quaternion.Euler(-14f, 0f, 0f);
                    Vector3 dash = new Vector3(cx, conTop + 0.035f, conZ - 0.02f);
                    g.Box(fm.dark, dash, new Vector3(w - 0.1f, 0.01f, 0.32f), dashRot);
                    for (int k = 0; k < 3; k++)
                    {
                        Vector3 at = dash + dashRot * new Vector3(-0.2f + k * 0.13f, 0.012f, 0.06f);
                        g.Cyl(fm.chrome, at, dashRot, 0.05f, 0.05f, 0.012f, 14);
                        g.Cyl(bm.gauge, at + dashRot * new Vector3(0f, 0.007f, 0f), dashRot, 0.043f, 0.043f, 0.006f, 14);
                        g.Box(fm.amber, at + dashRot * new Vector3(0.01f, 0.012f, 0.012f), new Vector3(0.006f, 0.003f, 0.035f), dashRot * Quaternion.Euler(0f, 30f + k * 25f, 0f));
                    }
                    g.Box(tm.screen, dash + dashRot * new Vector3(0.18f, 0.015f, 0.05f), new Vector3(0.18f, 0.01f, 0.13f), dashRot);
                    for (int k = 0; k < 5; k++) g.Box(k == 0 ? fm.red : fm.dark, dash + dashRot * new Vector3(-0.22f + k * 0.07f, 0.012f, -0.09f), new Vector3(0.025f, 0.015f, 0.035f), dashRot);
                    // the throttle lever on the side of the console
                    g.Box(fm.dark, new Vector3(cx - w * 0.5f - 0.03f, conTop - 0.12f, conZ - 0.1f), new Vector3(0.05f, 0.12f, 0.14f));
                    g.Box(fm.chrome, new Vector3(cx - w * 0.5f - 0.07f, conTop - 0.02f, conZ - 0.12f), new Vector3(0.02f, 0.2f, 0.02f), Quaternion.Euler(-20f, 0f, 0f));
                    g.Box(fm.dark, new Vector3(cx - w * 0.5f - 0.07f, conTop + 0.08f, conZ - 0.16f), new Vector3(0.04f, 0.04f, 0.07f));
                    // steering column
                    g.Cyl(fm.dark, new Vector3(cx, conTop - 0.02f, conZ - 0.27f), Quaternion.Euler(55f, 0f, 0f), 0.04f, 0.035f, 0.14f, 10);
                }
            }
            // the steering wheel: its own part, turned by the boat
            var wheelNode = Node(t, "Steering Wheel", new Vector3(0.52f, conTop + 0.02f, conZ - 0.36f));
            wheelNode.localRotation = Quaternion.Euler(35f, 0f, 0f);
            {
                var gw = new Geo();
                const int seg = 18; const float R = 0.19f;
                for (int k = 0; k < seg; k++)
                {
                    float a0 = k / (float)seg * Mathf.PI * 2f, a1 = (k + 1) / (float)seg * Mathf.PI * 2f;
                    Vector3 p0 = new Vector3(Mathf.Cos(a0), Mathf.Sin(a0), 0f) * R, p1 = new Vector3(Mathf.Cos(a1), Mathf.Sin(a1), 0f) * R;
                    gw.Box(fm.dark, (p0 + p1) * 0.5f, new Vector3((p1 - p0).magnitude + 0.004f, 0.024f, 0.024f), Quaternion.Euler(0f, 0f, (a0 + a1) * 0.5f * Mathf.Rad2Deg + 90f));
                }
                foreach (float a in new[] { 90f, 210f, 330f })
                {
                    Vector3 d = new Vector3(Mathf.Cos(a * Mathf.Deg2Rad), Mathf.Sin(a * Mathf.Deg2Rad), 0f);
                    gw.Box(fm.chrome, d * R * 0.5f + new Vector3(0f, 0f, 0.02f), new Vector3(0.018f, R, 0.012f), Quaternion.Euler(0f, 0f, a - 90f));
                }
                gw.Cyl(fm.chrome, new Vector3(0f, 0f, 0.03f), Quaternion.Euler(90f, 0f, 0f), 0.04f, 0.04f, 0.05f, 12);
                gw.Cyl(bm.vinylAccent, new Vector3(0f, 0f, 0.0f), Quaternion.Euler(90f, 0f, 0f), 0.028f, 0.028f, 0.02f, 12);
                gw.Attach(wheelNode, id + "_Wheel");
            }

            // bucket seats on pedestals, the rear bench, the engine box and the side lockers
            foreach (int s in new[] { -1, 1 })
            {
                float sx = s * 0.52f, sz = -0.22f;
                g.Cyl(fm.chrome, new Vector3(sx, floorY + 0.15f, sz), Quaternion.identity, 0.05f, 0.05f, 0.3f, 10);
                g.Cyl(fm.dark, new Vector3(sx, floorY + 0.01f, sz), Quaternion.identity, 0.16f, 0.16f, 0.02f, 12);
                g.Box(bm.vinyl, new Vector3(sx, floorY + 0.36f, sz), new Vector3(0.5f, 0.12f, 0.48f));
                g.Box(bm.vinylAccent, new Vector3(sx, floorY + 0.36f, sz + 0.245f), new Vector3(0.5f, 0.1f, 0.012f));
                g.Box(bm.vinyl, new Vector3(sx, floorY + 0.68f, sz - 0.24f), new Vector3(0.5f, 0.56f, 0.1f), Quaternion.Euler(-10f, 0f, 0f));
                g.Box(bm.vinylAccent, new Vector3(sx, floorY + 0.68f, sz - 0.3f), new Vector3(0.44f, 0.46f, 0.02f), Quaternion.Euler(-10f, 0f, 0f));
                foreach (int e in new[] { -1, 1 }) g.Box(bm.vinyl, new Vector3(sx + e * 0.24f, floorY + 0.47f, sz - 0.02f), new Vector3(0.06f, 0.12f, 0.42f)); // bolsters
            }
            const float benchZ = -1.35f;
            g.Box(bm.inside, new Vector3(0f, floorY + 0.2f, benchZ), new Vector3(1.78f, 0.4f, 0.5f));
            g.Box(bm.vinyl, new Vector3(0f, floorY + 0.46f, benchZ + 0.02f), new Vector3(1.8f, 0.12f, 0.54f));
            g.Box(bm.vinylAccent, new Vector3(0f, floorY + 0.46f, benchZ + 0.295f), new Vector3(1.8f, 0.1f, 0.012f));
            g.Box(bm.vinyl, new Vector3(0f, floorY + 0.76f, benchZ - 0.28f), new Vector3(1.8f, 0.5f, 0.1f), Quaternion.Euler(-8f, 0f, 0f));
            for (int k = -2; k <= 2; k++) g.Box(bm.vinylAccent, new Vector3(k * 0.36f, floorY + 0.76f, benchZ - 0.335f), new Vector3(0.012f, 0.44f, 0.01f), Quaternion.Euler(-8f, 0f, 0f));
            // the engine box (a big-block under it) with vents and a padded lid, lockers either side, the rear deck
            const float boxZ = -2.25f;
            g.Box(bm.deck, new Vector3(0f, floorY + 0.32f, boxZ), new Vector3(0.98f, 0.64f, 0.95f));
            g.Box(bm.vinyl, new Vector3(0f, floorY + 0.68f, boxZ), new Vector3(0.9f, 0.08f, 0.86f));
            foreach (int s in new[] { -1, 1 })
            {
                for (int k = 0; k < 5; k++) g.Box(fm.dark, new Vector3(s * 0.495f, floorY + 0.25f + k * 0.07f, boxZ), new Vector3(0.012f, 0.025f, 0.6f));
                g.Box(bm.deck, new Vector3(s * 0.78f, floorY + 0.3f, boxZ - 0.05f), new Vector3(0.5f, 0.6f, 1.0f));
                g.Box(bm.floor, new Vector3(s * 0.78f, floorY + 0.605f, boxZ - 0.05f), new Vector3(0.46f, 0.012f, 0.9f));
                g.Box(fm.chrome, new Vector3(s * 0.78f, floorY + 0.62f, boxZ + 0.3f), new Vector3(0.14f, 0.02f, 0.03f)); // locker latch
            }
            g.Box(fm.chrome, new Vector3(0f, floorY + 0.75f, boxZ + 0.42f), new Vector3(0.3f, 0.025f, 0.025f)); // grab handle
            g.Box(fm.dark, new Vector3(0f, floorY + 0.5f, boxZ + 0.476f), new Vector3(0.5f, 0.2f, 0.01f)); // vent grille

            // the jet unit out of the transom: housing, the turning nozzle (its own part) and the reverse bucket (its own part)
            const float jetY = 0.2f;
            g.Cyl(bm.alloy, new Vector3(0f, jetY, S - 0.18f), Quaternion.Euler(90f, 0f, 0f), 0.2f, 0.17f, 0.36f, 16);
            g.Box(bm.alloy, new Vector3(0f, jetY + 0.17f, S - 0.15f), new Vector3(0.5f, 0.05f, 0.3f)); // the ride plate over it
            foreach (int s in new[] { -1, 1 }) g.Box(fm.dark, new Vector3(s * 0.16f, jetY + 0.1f, S - 0.38f), new Vector3(0.03f, 0.22f, 0.12f)); // bucket arms
            g.Cyl(fm.dark, new Vector3(0.16f, jetY + 0.25f, S - 0.2f), Quaternion.Euler(90f, 0f, 0f), 0.025f, 0.025f, 0.3f, 8); // steering cable
            var noz = Node(t, "Jet Nozzle", new Vector3(0f, jetY, S - 0.36f));
            {
                var gn = new Geo();
                gn.Cyl(fm.dark, new Vector3(0f, 0f, -0.15f), Quaternion.Euler(90f, 0f, 0f), 0.1f, 0.14f, 0.3f, 14);
                gn.Cyl(fm.chrome, new Vector3(0f, 0f, -0.30f), Quaternion.Euler(90f, 0f, 0f), 0.1f, 0.1f, 0.02f, 14);
                gn.Box(fm.dark, new Vector3(0.12f, 0.06f, -0.1f), new Vector3(0.12f, 0.03f, 0.05f)); // steering arm
                gn.Attach(noz, id + "_Nozzle");
            }
            var buck = Node(t, "Reverse Bucket", new Vector3(0f, jetY + 0.13f, S - 0.66f));
            buck.localRotation = Quaternion.Euler(-30f, 0f, 0f);
            {
                var gb = new Geo();
                gb.Box(bm.alloy, new Vector3(0f, 0.17f, 0f), new Vector3(0.34f, 0.34f, 0.03f));
                foreach (int s in new[] { -1, 1 }) gb.Box(bm.alloy, new Vector3(s * 0.165f, 0.17f, 0.06f), new Vector3(0.025f, 0.34f, 0.12f));
                gb.Cyl(fm.pin, Vector3.zero, AxisLat, 0.025f, 0.025f, 0.38f, 8);
                gb.Attach(buck, id + "_Bucket");
            }

            // the bow rail, bow eye, cleats, nav lights, the stern light pole, fuel filler and grab rails
            foreach (int s in new[] { -1, 1 })
            {
                Vector3 prev = Vector3.zero; bool has = false;
                for (float z = 1.3f; z <= bowZ - 0.3f; z += 0.25f)
                {
                    JetBoat.Section(z, out _, out _, out _, out float sh, out float sy);
                    Vector3 top = new Vector3(s * (sh - 0.06f), sy + 0.28f, z);
                    if (Mathf.Abs(z - 1.3f) < 0.01f || Mathf.Abs(z - 2.05f) < 0.13f) g.Box(fm.chrome, new Vector3(top.x, sy + 0.14f, z), new Vector3(0.022f, 0.28f, 0.022f));
                    if (has) g.Box(fm.chrome, (prev + top) * 0.5f, new Vector3(0.026f, 0.026f, (top - prev).magnitude + 0.02f), Quaternion.LookRotation(top - prev));
                    prev = top; has = true;
                }
                if (has) g.Box(fm.chrome, (prev + new Vector3(0f, prev.y, bowZ - 0.15f)) * 0.5f, new Vector3(0.026f, 0.026f, (new Vector3(0f, prev.y, bowZ - 0.15f) - prev).magnitude), Quaternion.LookRotation(new Vector3(0f, prev.y, bowZ - 0.15f) - prev));
                JetBoat.Section(S + 0.2f, out _, out _, out _, out float shs, out float sys);
                g.Box(fm.chrome, new Vector3(s * (shs - 0.12f), sys + 0.03f, S + 0.2f), new Vector3(0.05f, 0.04f, 0.2f)); // stern cleats
                g.Box(fm.chrome, new Vector3(s * (shs - 0.12f), sys + 0.05f, S + 0.2f), new Vector3(0.04f, 0.02f, 0.06f));
                JetBoat.Section(-0.6f, out _, out _, out _, out float shg, out float syg);
                g.Box(fm.chrome, new Vector3(s * (shg - 0.12f), syg - 0.08f, -0.6f), new Vector3(0.025f, 0.025f, 0.9f)); // grab rails
            }
            JetBoat.Section(2.3f, out _, out _, out _, out _, out float syc2);
            g.Box(fm.chrome, new Vector3(0f, syc2 + 0.08f, 2.3f), new Vector3(0.05f, 0.04f, 0.22f)); // bow cleat
            g.Box(fm.chrome, new Vector3(0f, syc2 + 0.1f, 2.3f), new Vector3(0.04f, 0.02f, 0.08f));
            JetBoat.Section(2.55f, out _, out _, out _, out _, out float syn);
            g.Box(fm.dark, new Vector3(0f, syn + 0.1f, 2.55f), new Vector3(0.1f, 0.06f, 0.08f));
            g.Box(fm.red, new Vector3(-0.03f, syn + 0.1f, 2.6f), new Vector3(0.045f, 0.05f, 0.012f), Quaternion.Euler(0f, -30f, 0f)); // port, red
            g.Box(bm.green, new Vector3(0.03f, syn + 0.1f, 2.6f), new Vector3(0.045f, 0.05f, 0.012f), Quaternion.Euler(0f, 30f, 0f)); // starboard, green
            JetBoat.Section(bowZ - 0.12f, out float kbw, out _, out _, out _, out _);
            g.Cyl(fm.chrome, new Vector3(0f, kbw + 0.22f, bowZ - 0.06f), AxisLat, 0.035f, 0.035f, 0.02f, 10); // the bow eye
            g.Cyl(fm.chrome, new Vector3(-0.75f, 1.38f, S + 0.18f), Quaternion.identity, 0.015f, 0.015f, 0.9f, 8); // the all-round light pole
            g.Cyl(tm.head, new Vector3(-0.75f, 1.86f, S + 0.18f), Quaternion.identity, 0.035f, 0.035f, 0.07f, 10);
            g.Cyl(fm.dark, new Vector3(-0.75f, 0.93f, S + 0.18f), Quaternion.identity, 0.03f, 0.03f, 0.04f, 10);
            g.Cyl(fm.chrome, new Vector3(0.95f, 0.935f, -1.8f), Quaternion.identity, 0.04f, 0.04f, 0.02f, 12); // fuel filler
            g.Attach(t, id + "_Body");

            // what it's solid as: the hull, the bow, the jet; nothing inside so you can stand in it
            ColBox(t, "Hull", new Vector3(0f, 0.42f, -0.55f), new Vector3(2.0f, 0.84f, 4.6f));
            ColBox(t, "Bow", new Vector3(0f, 0.78f, 2.05f), new Vector3(1.2f, 0.62f, 1.5f), Quaternion.Euler(-12f, 0f, 0f));
            ColBox(t, "Jet", new Vector3(0f, 0.25f, S - 0.3f), new Vector3(0.45f, 0.35f, 0.6f));

            var rb = root.AddComponent<Rigidbody>();
            rb.mass = 1150f; rb.interpolation = RigidbodyInterpolation.Interpolate; rb.angularDamping = 0.3f; rb.linearDamping = 0.02f;
            rb.centerOfMass = new Vector3(0f, 0.42f, -0.35f);
            var seat = Marker(t, "Driver Seat", new Vector3(0.52f, 1.42f, -0.3f));
            var boat = root.AddComponent<JetBoat>();
            boat.displayName = "Jetboat 5.7 m";
            boat.fuelCapacity = 150f; boat.fuel = 150f; boat.idleBurn = 3f; boat.workBurn = 55f;
            boat.nozzle = noz; boat.reverseBucket = buck; boat.steeringWheel = wheelNode;
            boat.intake = Marker(t, "Jet Intake", new Vector3(0f, 0.03f, -2.1f));
            Marker(t, "Exhaust", new Vector3(0.55f, 0.38f, S - 0.04f));
            Marker(t, "Bow Eye", new Vector3(0f, kbw + 0.22f, bowZ - 0.06f));
            boat.exitPoint = Marker(t, "Exit", new Vector3(1.7f, 0.9f, -0.3f));
            boat.vehicleCamera = VehicleCam(t, t, seat, 8.5f, 2.6f);
            return root;
        }

        // ------------------------------------------------------------------ the trailer

        /// <summary>Where the boat's keel sits on the trailer (y) and how far forward its middle is (z).</summary>
        const float BoatKeelOnTrailer = 0.62f, BoatOnTrailerZ = 0.07f;

        static GameObject BuildBoatTrailer(FleetMats fm, TransportMats tm)
        {
            wheelProto.Clear();
            const string id = "BoatTrailer";
            var bm = BuildBoatMats(fm);
            const float rT = 0.33f, railY = 0.47f, axleZ = -0.6f, track = 0.95f;
            var root = new GameObject("Jetboat Trailer");
            var t = root.transform;
            var g = new Geo();
            var galv = bm.galv;

            // the frame: two main rails, cross members, the A-frame tongue and the coupler
            foreach (int s in new[] { -1, 1 })
            {
                g.Box(galv, new Vector3(s * 0.62f, railY, -0.45f), new Vector3(0.07f, 0.13f, 4.55f));
                Vector3 a = new Vector3(s * 0.62f, railY, 1.8f), b = new Vector3(s * 0.05f, railY, 3.25f);
                g.Box(galv, (a + b) * 0.5f, new Vector3(0.07f, 0.12f, (b - a).magnitude), Quaternion.LookRotation(b - a));
            }
            foreach (float z in new[] { -2.66f, -1.6f, axleZ, 0.5f, 1.75f })
                g.Box(galv, new Vector3(0f, railY - 0.01f, z), new Vector3(1.24f, 0.1f, 0.07f));
            g.Box(galv, new Vector3(0f, railY, 3.65f), new Vector3(0.09f, 0.1f, 0.9f)); // tongue tube
            g.Box(galv, new Vector3(0f, railY + 0.02f, 4.13f), new Vector3(0.12f, 0.1f, 0.22f)); // coupler head
            g.Cyl(fm.chrome, new Vector3(0f, railY + 0.02f, 4.24f), Quaternion.identity, 0.06f, 0.06f, 0.1f, 12);
            g.Cyl(fm.dark, new Vector3(0f, railY + 0.02f, 4.24f), Quaternion.identity, 0.035f, 0.035f, 0.11f, 10);
            g.Box(fm.dark, new Vector3(0f, railY + 0.09f, 4.08f), new Vector3(0.03f, 0.05f, 0.12f)); // latch
            foreach (int s in new[] { -1, 1 }) // safety chains
                for (int k = 0; k < 5; k++) g.Box(fm.dark, new Vector3(s * (0.05f + k * 0.006f), railY - 0.06f - Mathf.Sin(k / 4f * Mathf.PI) * 0.06f, 3.9f + k * 0.07f), new Vector3(0.02f, 0.02f, 0.06f), Quaternion.Euler(k % 2 == 0 ? 0f : 90f, 0f, 0f));
            // the axle on leaf springs, the fenders with marker lights and step plates
            g.Box(galv, new Vector3(0f, rT, axleZ), new Vector3(track * 2f - 0.2f, 0.07f, 0.07f));
            foreach (int s in new[] { -1, 1 })
            {
                g.Box(fm.dark, new Vector3(s * 0.62f, rT + 0.06f, axleZ), new Vector3(0.06f, 0.05f, 1.05f));
                g.Box(fm.dark, new Vector3(s * 0.62f, rT + 0.1f, axleZ), new Vector3(0.06f, 0.03f, 0.75f));
                foreach (int e in new[] { -1, 1 }) g.Box(galv, new Vector3(s * 0.62f, railY - 0.1f, axleZ + e * 0.52f), new Vector3(0.05f, 0.1f, 0.05f)); // hangers
                float fx = s * track;
                g.Box(galv, new Vector3(fx, rT * 2f + 0.07f, axleZ), new Vector3(0.27f, 0.025f, 0.44f));
                g.Box(galv, new Vector3(fx, rT * 2f - 0.02f, axleZ + 0.33f), new Vector3(0.27f, 0.025f, 0.28f), Quaternion.Euler(40f, 0f, 0f));
                g.Box(galv, new Vector3(fx, rT * 2f - 0.02f, axleZ - 0.33f), new Vector3(0.27f, 0.025f, 0.28f), Quaternion.Euler(-40f, 0f, 0f));
                g.Box(galv, new Vector3(s * 0.79f, railY + 0.05f, axleZ), new Vector3(0.3f, 0.04f, 0.06f)); // fender bracket
                g.Box(fm.amber, new Vector3(fx + s * 0.14f, rT * 2f + 0.03f, axleZ + 0.15f), new Vector3(0.012f, 0.04f, 0.06f));
                g.Box(bm.tail, new Vector3(fx + s * 0.14f, rT * 2f + 0.03f, axleZ - 0.15f), new Vector3(0.012f, 0.04f, 0.06f));
            }
            // the bunks (carpeted boards on brackets, laid to the hull's vee) and the keel rollers
            float bunkX = 0.55f;
            float bunkTop = BoatKeelOnTrailer + bunkX * Mathf.Tan(12f * Mathf.Deg2Rad);
            foreach (int s in new[] { -1, 1 })
            {
                var lean = Quaternion.Euler(0f, 0f, -s * 12f);
                g.Box(bm.carpet, new Vector3(s * bunkX, bunkTop - 0.045f, -0.85f), new Vector3(0.14f, 0.09f, 3.8f), lean);
                foreach (float z in new[] { -2.3f, -0.85f, 0.6f })
                {
                    g.Box(galv, new Vector3(s * 0.6f, (railY + bunkTop) * 0.5f - 0.04f, z), new Vector3(0.05f, bunkTop - railY - 0.06f, 0.06f));
                    g.Box(galv, new Vector3(s * bunkX, bunkTop - 0.1f, z), new Vector3(0.16f, 0.03f, 0.08f), lean);
                }
            }
            // keel rollers on a beam that climbs with the bow
            var keelRollers = new List<Vector3>();
            foreach (float zb in new[] { 1.13f, 1.73f, 2.25f })
            {
                float z = BoatOnTrailerZ + zb;
                JetBoat.Section(zb, out float k, out _, out _, out _, out _);
                float y = BoatKeelOnTrailer + k;
                keelRollers.Add(new Vector3(0f, y, z));
                g.Cyl(bm.rubber, new Vector3(0f, y - 0.07f, z), AxisLat, 0.07f, 0.07f, 0.2f, 12);
                g.Box(galv, new Vector3(0f, (y - 0.07f + railY) * 0.5f, z), new Vector3(0.06f, y - 0.07f - railY, 0.06f));
                foreach (int s in new[] { -1, 1 }) g.Box(galv, new Vector3(s * 0.12f, y - 0.07f, z), new Vector3(0.02f, 0.1f, 0.1f));
            }
            g.Box(galv, new Vector3(0f, railY + 0.03f, 1.95f), new Vector3(0.08f, 0.06f, 0.95f)); // the roller beam
            // the winch post: post, brace, winch with crank and the rubber bow stop
            const float postZ = 3.02f;
            float bowEyeY = BoatKeelOnTrailer + JetBoatBowEyeY(), bowEyeZ = BoatOnTrailerZ + JetBoat.Stern + JetBoat.Length - 0.06f;
            g.Box(galv, new Vector3(0f, (railY + bowEyeY + 0.22f) * 0.5f, postZ), new Vector3(0.08f, bowEyeY + 0.22f - railY, 0.08f));
            {
                Vector3 a = new Vector3(0f, railY + 0.05f, postZ + 0.62f), b = new Vector3(0f, bowEyeY - 0.1f, postZ + 0.03f);
                g.Box(galv, (a + b) * 0.5f, new Vector3(0.06f, 0.06f, (b - a).magnitude), Quaternion.LookRotation(b - a));
            }
            g.Box(galv, new Vector3(0f, bowEyeY - 0.18f, postZ + 0.12f), new Vector3(0.22f, 0.18f, 0.14f)); // winch frame
            g.Cyl(fm.chrome, new Vector3(0f, bowEyeY - 0.18f, postZ + 0.12f), AxisLat, 0.06f, 0.06f, 0.18f, 14); // drum
            g.Cyl(bm.rubber, new Vector3(0f, bowEyeY - 0.18f, postZ + 0.12f), AxisLat, 0.075f, 0.075f, 0.08f, 14); // strap wound on it
            g.Box(fm.dark, new Vector3(0.18f, bowEyeY - 0.12f, postZ + 0.12f), new Vector3(0.02f, 0.24f, 0.03f)); // crank
            g.Cyl(fm.dark, new Vector3(0.22f, bowEyeY - 0.02f, postZ + 0.12f), AxisLat, 0.018f, 0.018f, 0.1f, 8);
            foreach (int s in new[] { -1, 1 }) g.Cyl(bm.rubber, new Vector3(s * 0.07f, bowEyeY + 0.04f, postZ - 0.06f), Quaternion.Euler(0f, 0f, s * 35f), 0.06f, 0.06f, 0.16f, 12); // vee bow stop
            // guide-ons at the back with white uprights, the light bar and plate
            foreach (int s in new[] { -1, 1 })
            {
                g.Box(galv, new Vector3(s * 0.86f, railY, -2.45f), new Vector3(0.5f, 0.06f, 0.06f));
                g.Box(galv, new Vector3(s * 1.1f, railY + 0.35f, -2.45f), new Vector3(0.05f, 0.75f, 0.05f));
                g.Cyl(bm.deck, new Vector3(s * 1.1f, railY + 0.95f, -2.45f), Quaternion.identity, 0.045f, 0.045f, 0.75f, 10);
                g.Box(bm.tail, new Vector3(s * 1.1f, railY + 0.55f, -2.48f), new Vector3(0.1f, 0.14f, 0.04f)); // tail lights on the guide-ons
            }
            g.Box(galv, new Vector3(-0.75f, railY - 0.08f, -2.72f), new Vector3(0.3f, 0.04f, 0.04f));
            g.Box(bm.deck, new Vector3(-0.75f, railY - 0.16f, -2.74f), new Vector3(0.3f, 0.15f, 0.01f)); // plate
            g.Attach(t, id + "_Body");

            // the jack (wound down to hold the tongue up off the hitch)
            var jack = Node(t, "Jack Foot", new Vector3(0.12f, railY - 0.05f, 3.4f));
            var gj = new Geo();
            gj.Cyl(galv, new Vector3(0f, 0.15f, 0f), Quaternion.identity, 0.035f, 0.035f, 0.5f, 10);
            gj.Cyl(fm.dark, new Vector3(0f, -0.12f, 0f), AxisLat, 0.08f, 0.08f, 0.06f, 12); // swivel wheel
            gj.Box(fm.dark, new Vector3(0f, 0.42f, -0.06f), new Vector3(0.02f, 0.02f, 0.14f));
            gj.Attach(jack, id + "_Jack");
            ColBox(jack, "Jack Pad", new Vector3(0f, -0.1f, 0f), new Vector3(0.16f, 0.16f, 0.16f));

            // the strap from the winch to the boat's bow eye (shown while a boat's on)
            var strapGo = new GameObject("Winch Strap");
            strapGo.transform.SetParent(t, false);
            {
                Vector3 a = new Vector3(0f, bowEyeY - 0.18f + 0.07f, postZ + 0.1f), b = new Vector3(0f, bowEyeY, bowEyeZ);
                var gs = new Geo();
                gs.Box(fm.amber, (a + b) * 0.5f, new Vector3(0.05f, 0.006f, (b - a).magnitude), Quaternion.LookRotation(b - a));
                gs.Box(fm.chrome, b, new Vector3(0.04f, 0.04f, 0.04f));
                gs.Attach(strapGo.transform, id + "_Strap");
            }
            strapGo.SetActive(false);

            // solid: the frame rails, the bunks (a boat floats on and settles on them), the rollers, the tongue, post and fenders
            foreach (int s in new[] { -1, 1 })
            {
                ColBox(t, "Rail", new Vector3(s * 0.62f, railY, -0.45f), new Vector3(0.08f, 0.13f, 4.55f));
                ColBox(t, "Bunk", new Vector3(s * bunkX, bunkTop - 0.045f, -0.85f), new Vector3(0.14f, 0.09f, 3.8f), Quaternion.Euler(0f, 0f, -s * 12f));
                ColBox(t, "Fender", new Vector3(s * track, rT * 2f + 0.05f, axleZ), new Vector3(0.27f, 0.06f, 0.6f));
            }
            foreach (var r in keelRollers) ColBox(t, "Keel Roller", r + new Vector3(0f, -0.07f, 0f), new Vector3(0.2f, 0.14f, 0.14f));
            ColBox(t, "Tongue", new Vector3(0f, railY, 3.3f), new Vector3(0.3f, 0.12f, 1.8f));
            ColBox(t, "Winch Post", new Vector3(0f, (railY + bowEyeY + 0.22f) * 0.5f, postZ + 0.05f), new Vector3(0.24f, bowEyeY + 0.22f - railY, 0.2f));

            var wheels = new List<WheelCollider>(); var vis = new List<Transform>();
            float perWheel = (420f + 1150f) * 0.88f / 2f;
            foreach (int s in new[] { -1, 1 })
            {
                var wgo = new GameObject("Wheel " + wheels.Count);
                wgo.transform.SetParent(t, false);
                var wc = wgo.AddComponent<WheelCollider>();
                wc.radius = rT; wc.mass = 18f; wc.suspensionDistance = 0.18f; wc.forceAppPointDistance = 0.1f;
                wgo.transform.localPosition = new Vector3(s * track, rT + 0.1f, axleZ);
                float spring = perWheel * 9.81f * 7f;
                wc.suspensionSpring = new JointSpring { spring = spring, damper = spring * 0.18f, targetPosition = 0.15f };
                var sf = wc.sidewaysFriction; sf.stiffness = 1.5f; wc.sidewaysFriction = sf;
                wheels.Add(wc);
                var v = Node(t, "Wheel Visual " + vis.Count, new Vector3(s * track, rT, axleZ));
                TruckWheel(v, id + "_Wheel", rT, 0.18f, new[] { 0f }, fm, galv);
                vis.Add(v);
            }

            var rb = root.AddComponent<Rigidbody>();
            rb.mass = 420f; rb.interpolation = RigidbodyInterpolation.Interpolate; rb.angularDamping = 0.5f;
            rb.centerOfMass = new Vector3(0f, railY, 0.1f);
            var trl = root.AddComponent<Trailer>();
            trl.displayName = "Jetboat trailer";
            trl.coupler = HitchType.Pintle;
            trl.couplerPoint = Marker(t, "Coupler", new Vector3(0f, railY + 0.02f, 4.24f));
            trl.wheels = wheels.ToArray(); trl.wheelVisuals = vis.ToArray();
            trl.parkBrake = perWheel * 3f;
            trl.jack = jack; trl.jackDrop = 0.22f;
            trl.payloadTons = 1.6f;
            trl.carriesOnly = new[] { "Jetboat" };
            trl.deckArea = Node(t, "Deck Area", new Vector3(0f, BoatKeelOnTrailer, -0.5f));
            trl.deckSize = new Vector2(1.6f, 5.2f);
            var bt = root.AddComponent<BoatTrailer>();
            bt.boatSeat = Node(t, "Boat Seat", new Vector3(0f, BoatKeelOnTrailer, BoatOnTrailerZ));
            bt.sternEnd = Node(t, "Bunk Ends", new Vector3(0f, bunkTop, -2.7f));
            bt.strap = strapGo;
            return root;
        }

        /// <summary>The bow eye's height above the keel (the same spot BuildJetboat puts it).</summary>
        static float JetBoatBowEyeY()
        {
            JetBoat.Section(JetBoat.Stern + JetBoat.Length - 0.12f, out float k, out _, out _, out _, out _);
            return k + 0.22f;
        }
    }
}
