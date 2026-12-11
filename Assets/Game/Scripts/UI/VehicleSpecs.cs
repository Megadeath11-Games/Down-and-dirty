using System.Collections.Generic;
using FPSBase.Vehicles;
using UnityEngine;

namespace FPSBase.UI
{
    /// <summary>The spec sheet for a machine in the shop, read off its prefab (so it's always what you get).</summary>
    public static class VehicleSpecs
    {
        static readonly Dictionary<GameObject, List<(string, string)>> cache = new();

        public static List<(string label, string value)> Of(GameObject prefab)
        {
            if (prefab == null) return new List<(string, string)>();
            if (cache.TryGetValue(prefab, out var got)) return got;
            var s = new List<(string, string)>();
            var rb = prefab.GetComponent<Rigidbody>();
            var v = prefab.GetComponent<VehicleBase>();
            var tr = prefab.GetComponent<Trailer>();

            // what it does
            if (prefab.GetComponent<DumpPickup>() is DumpPickup pk)
            {
                s.Add(("Dump box", $"{pk.capacity:0.#} m³"));
                s.Add(("Top speed", $"{pk.topSpeedKmh:0} km/h"));
                s.Add(("Drive", pk.transferCase ? "4x4: 2WD / 4-high / 4-low" : pk.wheels != null && pk.wheels.Length > 4 ? "Tandem rear, diffs locked" : "Rear-wheel drive"));
                if (pk.lowGearBoost > 1.01f) s.Add(("Low gears", $"{pk.lowGearBoost:0.#}x pull at a crawl"));
                if (pk.tidyTank != null) s.Add(("Tidy tank", $"{pk.tidyTank.capacity:0} L diesel"));
            }
            else if (prefab.GetComponent<MiniExcavator>() is MiniExcavator ex)
            {
                s.Add(("Bucket", $"{ex.bucketCapacity:0.##} m³"));
                s.Add(("Dig rate", $"{ex.digRate * 60f:0.#} m³/min"));
                s.Add(("Track speed", $"{ex.driveSpeed * 3.6f:0.#} km/h"));
                s.Add(("Swing", $"{ex.swingSpeed:0}°/s"));
                if (HasChild(prefab, "Blade")) s.Add(("Front blade", "yes (backfill)"));
            }
            else if (prefab.GetComponent<Bulldozer>() is Bulldozer dz)
            {
                s.Add(("Blade", $"{dz.bladeWidth:0.##} m wide, {dz.heapCapacity:0.#} m³ load"));
                s.Add(("Blade moves", $"tilt {dz.maxTilt:0}°, swivel {dz.maxAngle:0}°"));
                if (HasChild(prefab, "Ripper")) s.Add(("Ripper", "yes"));
                s.Add(("Speed", $"{dz.driveSpeed * 3.6f:0.#} km/h"));
            }
            else if (prefab.GetComponent<FrontLoader>() is FrontLoader ld)
            {
                s.Add(("Bucket", $"{ld.bucketCapacity:0.##} m³"));
                s.Add(("Steering", ld.skidSteer ? "skid steer (turns on the spot)" : "articulated"));
                s.Add(("Speed", $"{ld.driveSpeed * 3.6f:0.#} km/h"));
            }
            else if (prefab.GetComponent<MotorGrader>() is MotorGrader gr)
            {
                s.Add(("Moldboard", $"circle ±{gr.maxCircle:0}°, side-shift ±{gr.maxShift:0.##} m"));
                s.Add(("Articulation", $"±{gr.maxArtic:0}°, wheel lean ±{gr.maxLean:0}°"));
                s.Add(("Speed", $"{gr.driveSpeed * 3.6f:0.#} km/h"));
            }
            else if (prefab.GetComponent<SemiTruck>() is SemiTruck semi)
            {
                var low = prefab.GetComponentInChildren<Trailer>(true);
                if (low != null)
                {
                    s.Add(("Lowboy payload", $"{low.payloadTons:0} t"));
                    s.Add(("Deck", $"{low.deckSize.y:0.#} m long, {low.deckSize.x:0.##} m wide"));
                    s.Add(("Gooseneck", "removable: the deck drops to the ground to drive on"));
                }
                int axles = CountAxles(semi.wheelSpins, semi.transform, low);
                if (axles > 0) s.Add(("Drive axles", $"{axles}"));
                s.Add(("Top speed", $"{semi.driveSpeed * 3.6f:0} km/h"));
            }
            else if (prefab.GetComponent<JetBoat>() is JetBoat jb)
            {
                s.Add(("Drive", "water jet: turning nozzle, reverse bucket"));
                s.Add(("Top speed", $"about {jb.topSpeedKmh:0} km/h on the plane"));
                s.Add(("Jet push", $"{jb.thrust / 1000f:0.#} kN"));
                s.Add(("Draft", "about 25 cm at the keel (runs shallow rivers and creeks)"));
                s.Add(("Seats", "2 bucket seats and a rear bench"));
            }
            if (tr != null)
            {
                if (prefab.GetComponent<BoatTrailer>() != null) s.Add(("Carries", "the jetboat: floats off on its bow rope, winched back on"));
                if (tr.payloadTons > 0f) s.Add(("Payload", $"{tr.payloadTons:0.#} t"));
                if (tr.deckSize.sqrMagnitude > 0.01f && tr.payloadTons > 0f) s.Add(("Deck", $"{tr.deckSize.y:0.#} m long, {tr.deckSize.x:0.##} m wide"));
                s.Add(("Hitch", tr.coupler switch { HitchType.Pintle => "pintle hook / bumper pull", HitchType.Gooseneck => "gooseneck ball (pickup bed)", _ => tr.coupler.ToString() }));
                var ft = prefab.GetComponentInChildren<FuelTank>(true);
                if (ft != null) s.Add(("Fuel tank", $"{ft.capacity:N0} L diesel, with a pump and hose"));
            }

            // the basics
            if (rb != null) s.Add(("Weight", rb.mass >= 1000f ? $"{rb.mass / 1000f:0.#} t" : $"{rb.mass:0} kg"));
            // (Dec 2026, "make sure all the specs are updated to the new models") measured off the meshes themselves: the shop's copy
            // is never in the world, so its renderers' boxes were whatever they were when it was built (the 10 t dump truck read 3.0 m
            // wide for its 2.65, the semis 18.9 m long with the lowboy, the line truck 12.2 m tall with its boom up as it was built)
            var lb = MeshBounds(prefab.transform);
            s.Add(("Size (L x W x H)", $"{lb.size.z:0.#} x {lb.size.x:0.#} x {lb.size.y:0.#} m"));
            if (v != null)
            {
                s.Add(("Fuel tank", $"{v.fuelCapacity:N0} L"));
                s.Add(("Fuel use", $"{v.workBurn:0.#} L/h working"));
                var hitches = new List<string>();
                foreach (var h in prefab.GetComponentsInChildren<Hitch>(true))
                {
                    string n = h.type switch { HitchType.Pintle => "pintle hook", HitchType.Gooseneck => "gooseneck ball", HitchType.FifthWheel => "fifth wheel", _ => h.type.ToString() };
                    if (!hitches.Contains(n)) hitches.Add(n);
                }
                if (hitches.Count > 0) s.Add(("Tows with", string.Join(", ", hitches)));
            }
            cache[prefab] = s;
            return s;
        }

        /// <summary>The machine's size as drawn: every shown mesh's corners in the machine's own frame.</summary>
        public static Bounds MeshBounds(Transform root)
        {
            bool any = false; var b = new Bounds(Vector3.zero, Vector3.zero);
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>())
            {
                var mr = mf.GetComponent<MeshRenderer>();
                if (mf.sharedMesh == null || mr == null || !mr.enabled) continue;
                var mb = mf.sharedMesh.bounds; var m = root.worldToLocalMatrix * mf.transform.localToWorldMatrix;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 c = m.MultiplyPoint3x4(new Vector3((i & 1) == 0 ? mb.min.x : mb.max.x, (i & 2) == 0 ? mb.min.y : mb.max.y, (i & 4) == 0 ? mb.min.z : mb.max.z));
                    if (!any) { b = new Bounds(c, Vector3.zero); any = true; } else b.Encapsulate(c);
                }
            }
            return b;
        }

        static bool HasChild(GameObject go, string contains)
        {
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) if (t.name.Contains(contains)) return true;
            return false;
        }

        static int CountAxles(Transform[] wheels, Transform truck, Trailer low)
        {
            var zs = new List<float>();
            if (wheels == null) return 0;
            foreach (var w in wheels)
            {
                if (w == null || (low != null && w.IsChildOf(low.transform))) continue;
                float z = Mathf.Round(truck.InverseTransformPoint(w.position).z * 2f) / 2f;
                if (!zs.Contains(z)) zs.Add(z);
            }
            return Mathf.Max(0, zs.Count - 1); // the steer axle doesn't drive
        }
    }
}
