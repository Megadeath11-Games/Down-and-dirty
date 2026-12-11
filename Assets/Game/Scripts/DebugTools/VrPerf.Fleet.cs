using System.Collections;
using System.Collections.Generic;
using System.Text;
using FPSBase.Core;
using FPSBase.Vehicles;
using UnityEngine;

namespace FPSBase.DebugTools
{
    /// <summary>
    /// (Dec 10 2026, "go through and optimise all the vehicles because i have 3 dozers, two excavators 20 tons and 1 truck and a
    /// boat in the water and im at 33 fps and when moving at 20ish") The player's yard by a river: three dozers, two 20 t
    /// excavators and a dump truck parked on the country ground with nobody in them and the jetboat tied off on the water.
    /// What a frame costs with none of them there, with them all parked, and driving the truck and a dozer round among them;
    /// what each kind of machine is made of (solid shapes, wheels, bodies awake, renderers, materials, shadow casters, triangles).
    /// VRPERF_ONLY=fleet. In a development build or the editor each part is also recorded (perf_spot*.raw) for ProfileReport.
    /// </summary>
    public static partial class VrPerf
    {
        static readonly string[] FleetNames = { "Mining Dozer", "Medium Dozer 22 t", "Bulldozer (small", "Excavator 20 t", "Excavator 20 t", "Dump Truck 10 t" };

        static int FleetFrames => int.TryParse(System.Environment.GetEnvironmentVariable("FLEET_FRAMES"), out int f) && f > 0 ? f : 900;

        static IEnumerator RunFleet(StringBuilder log, string reportPath)
        {
            var dealer = Object.FindFirstObjectByType<Mining.VehicleDealer>();
            if (dealer == null) { log.AppendLine("FAIL  the dealer (its machines)"); yield break; }
            var ms = World.MapSettings.Default; ms.seed = 4242; ms.hills = 0.7f; ms.cliffs = 0.4f; ms.mountains = 0.8f; ms.rivers = 3;
            World.WorldGen.Generate(ms);
            yield return null;
            int vs0 = QualitySettings.vSyncCount, fl0 = Application.targetFrameRate;
            QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
            var cam = Camera.main != null ? Camera.main : Mining.TuftRenderer.ActiveCamera();
            if (cam == null) { log.AppendLine("FAIL  a camera to look through"); yield break; }
            var pi = Object.FindFirstObjectByType<PlayerInteractor>();
            var player = cam.GetComponentInParent<Player.SourceMovement>();
            var look = player != null ? player.GetComponent<Player.PlayerLook>() : null;
            void Free(bool on) { if (player != null) player.enabled = !on; if (look != null) look.enabled = !on; }
            World.RiverWater.EnsureRunning();
            log.AppendLine($"INFO  {Screen.width}x{Screen.height}, quality {QualitySettings.names[QualitySettings.GetQualityLevel()]}, {SystemInfo.graphicsDeviceName}, {SystemInfo.processorType}; {(Application.isBatchMode ? "headless (nothing drawn)" : "drawn")}; physics step {Time.fixedDeltaTime * 1000f:0.0} ms");

            // the flattest stretch of a river's bank (a yard of machines 60 m by 20 m, 15-40 m off the water), the river deep there
            var gb = World.WorldGen.Bounds;
            Vector3 at = Vector3.zero, dir = Vector3.forward; float half = 6f, side = 1f, yardOff = 20f, bestRough = 1e9f; bool found = false;
            foreach (var rv in World.WorldGen.Rivers)
            {
                if (rv.creek || rv.path.Count < 12) continue;
                float step = Mathf.Max(0.5f, Vector3.Distance(rv.path[0], rv.path[1]));
                int k = Mathf.Max(2, Mathf.RoundToInt(10f / step));
                for (int j = 3 * k; j < rv.path.Count - 3 * k; j += k)
                {
                    var q = rv.path[j];
                    if (q.x < gb.xMin + 150f || q.x > gb.xMax - 150f || q.z < gb.yMin + 150f || q.z > gb.yMax - 150f) continue;
                    Vector3 a = rv.path[j + k] - rv.path[j - k]; a.y = 0f; if (a.sqrMagnitude < 1e-4f) continue; a.Normalize();
                    Vector3 c = Vector3.Cross(Vector3.up, a);
                    foreach (float sd in new[] { -1f, 1f })
                        foreach (float off in new[] { 15f, 22f, 30f, 40f })
                        {
                            float lo = 1e9f, hi = -1e9f;
                            for (int u = -3; u <= 3; u++) for (int r = -1; r <= 1; r++)
                            {
                                Vector3 p = q + a * (u * 10f) + c * sd * (rv.halfWidth + off + r * 8f);
                                float y = World.WorldGen.GroundY(p.x, p.z); lo = Mathf.Min(lo, y); hi = Mathf.Max(hi, y);
                            }
                            if (hi - lo < bestRough && World.WorldGen.Protected(q.x + c.x * sd * (rv.halfWidth + off), q.z + c.z * sd * (rv.halfWidth + off)) < 0.01f)
                            { bestRough = hi - lo; at = q; dir = a; half = rv.halfWidth; side = sd; yardOff = off; found = true; }
                        }
                }
            }
            if (!found) { log.AppendLine("FAIL  a flat stretch of river bank"); yield break; }
            Vector3 across = Vector3.Cross(Vector3.up, dir);
            Vector3 yard = at + across * side * (half + yardOff); yard.y = World.WorldGen.GroundY(yard.x, yard.z);
            Vector3 eye = yard + across * side * 18f + Vector3.up * 6f;
            System.Action watch = () => cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(at - across * side * 4f - eye));
            Free(true);
            if (pi != null) pi.PlaceAt(yard + across * side * 16f + Vector3.up * 0.5f, 0f);
            for (int i = 0; i < 60; i++) { watch(); World.CountryGround.Step(yard); yield return null; }
            World.RiverWater.Place(at);
            World.RiverWater.Run(30f);
            yield return Settle(3000, watch);
            int n = 20;

            // 1) nothing there: the ground, the river and the trees on their own
            log.AppendLine($"INFO  the yard {yard} beside a river {half * 2f:0} m wide, {yardOff:0} m off the water, the ground in it {bestRough:0.0} m high to low");
            yield return Spot(log, reportPath, "fleet: no machines (the ground, river and trees alone)", n++, FleetFrames, watch);

            // 2) the machines put down and left
            ParkSleep.Track = true;
            var made = new List<VehicleBase>();
            for (int k = 0; k < FleetNames.Length; k++)
            {
                GameObject pf = null;
                foreach (var l in dealer.listings) if (!l.hidden && l.prefab != null && l.name.StartsWith(FleetNames[k]) && l.prefab.GetComponent<VehicleBase>() != null && !l.name.Contains("High")) { pf = l.prefab; break; }
                if (pf == null) { log.AppendLine($"INFO  no {FleetNames[k]} at the dealer"); continue; }
                Vector3 p = yard + dir * ((k - 2.5f) * 11f); p.y = World.WorldGen.GroundY(p.x, p.z) + 1.2f;
                var v = Object.Instantiate(pf, p, Quaternion.LookRotation(-across * side)).GetComponent<VehicleBase>();
                v.fuel = v.fuelCapacity; made.Add(v);
            }
            {
                GameObject boatPf = null;
                foreach (var l in dealer.listings) if (l.prefab != null && l.prefab.GetComponent<JetBoat>() != null) { boatPf = l.prefab; break; }
                Vector3 deep = at; float bestD = 0f, top = 0f;
                for (float o = -8f; o <= 8f; o += 0.5f)
                    if (World.RiverWater.DepthAt(at + across * o, out float d, out float tp) && d > bestD) { bestD = d; top = tp; deep = at + across * o; }
                if (boatPf != null && bestD > 0.6f)
                {
                    deep.y = top;
                    var b = Object.Instantiate(boatPf, deep + Vector3.up * 0.4f, Quaternion.LookRotation(dir)).GetComponent<JetBoat>();
                    b.fuel = b.fuelCapacity; made.Add(b);
                }
                else log.AppendLine($"INFO  no jetboat on the water (in the shop {boatPf != null}, river {bestD:0.00} m deep)");
            }
            for (int i = 0; i < 600; i++) { watch(); yield return null; }
            log.AppendLine($"INFO  fleet: {made.Count} machines: {Kinds(made)}");
            log.AppendLine($"INFO  fleet, what each is made of: {Makeup(made)}");
            yield return MovedShapes(log, "fleet parked", watch);
            yield return Spot(log, reportPath, "fleet: all parked, nobody in them", n++, FleetFrames, watch);
            yield return MovedShapes(log, "fleet parked (after)", watch);
            log.AppendLine($"INFO    asleep where they were left: {ParkSleep.Asleep} (sleeping is {(ParkSleep.On ? "on" : "off: PARK_SLEEP=0")}); woken so far by a touch {ParkSleep.WokeTouched}, the ground under them {ParkSleep.WokeGround}, being used {ParkSleep.WokeUsed}");
            foreach (var v in made) log.AppendLine($"INFO    {v.displayName}: at {v.transform.position:0.0}, {(v.GetComponent<Rigidbody>() is Rigidbody rb0 ? (rb0.isKinematic ? "held (kinematic)" : rb0.IsSleeping() ? "asleep" : $"awake, {rb0.linearVelocity.magnitude:0.000} m/s") : "no body")}{(ParkSleep.Of.TryGetValue(v, out var ps) ? $"; woken by a touch {ps.Touched}, the ground {ps.Ground}, being used {ps.Used}" : "")}");

            // 3) driving among them: the truck, then a dozer, a slow circle round the yard
            foreach (string which in new[] { "Dump Truck", "Medium Dozer" })
            {
                VehicleBase drv = null; foreach (var v in made) if (v.displayName.Contains(which)) drv = v;
                if (drv == null || pi == null) continue;
                Free(false);
                pi.PlaceAt(drv.transform.position - drv.transform.right * 3f, 0f);
                yield return null;
                drv.Interact(pi);
                var vcam = drv.vehicleCamera;
                bool dozer = drv is Bulldozer;
                System.Action drive = () =>
                {
                    if (vcam != null) vcam.TestCabView(true, 4f, 0f);
                    Controls.TestHeld.Clear();
                    Controls.TestHeld[GameAction.DriveForward] = dozer ? 1f : 0.6f;
                    Controls.TestHeld[GameAction.SteerLeft] = dozer ? 0.25f : 0.35f;
                    if (dozer) Controls.TestHeld[GameAction.BladeUp] = 1f;
                };
                for (int i = 0; i < 240; i++) { drive(); yield return null; }
                Vector3 p0 = drv.transform.position; float t0 = Time.time;
                yield return Spot(log, reportPath, $"fleet: driving the {drv.displayName} round the yard", n++, FleetFrames, drive);
                log.AppendLine($"INFO    it went {Vector3.Distance(p0, drv.transform.position):0} m from where it started, at {drv.GetComponent<Rigidbody>().linearVelocity.magnitude * 3.6f:0} km/h at the end");
                yield return MovedShapes(log, $"driving the {drv.displayName}", drive);
                Controls.TestHeld.Clear();
                if (vcam != null) vcam.TestCabView(false);
                drv.Exit();
                for (int i = 0; i < 30; i++) yield return null;
                Free(true);
            }
            Controls.TestHeld.Clear();
            for (int i = 0; i < 300; i++) { watch(); yield return null; }
            yield return Spot(log, reportPath, "fleet: all parked again after the driving", n++, FleetFrames / 2, watch, false);
            foreach (var v in made) if (v != null) Object.Destroy(v.gameObject);
            QualitySettings.vSyncCount = vs0; Application.targetFrameRate = fl0;
            Free(false);
            log.AppendLine("PASS  measured");
        }

        static string Kinds(List<VehicleBase> l)
        {
            var sb = new StringBuilder();
            foreach (var v in l) sb.Append($"{v.displayName} ({v.GetType().Name}); ");
            return sb.ToString();
        }

        /// <summary>Per machine: solid shapes (by kind), wheels, bodies, scripts, renderers, materials, shadow casters, triangles,
        /// materials that aren't instanced or batched, lights, particle systems, audio sources.</summary>
        static string Makeup(List<VehicleBase> l)
        {
            var sb = new StringBuilder();
            var seen = new HashSet<string>();
            foreach (var v in l)
            {
                if (!seen.Add(v.displayName)) continue;
                int box = 0, sph = 0, cap = 0, mesh = 0, meshConvex = 0, wheels = 0, trig = 0, off = 0;
                foreach (var c in v.GetComponentsInChildren<Collider>(true))
                {
                    if (!c.enabled || !c.gameObject.activeInHierarchy) { off++; continue; }
                    if (c.isTrigger) trig++;
                    if (c is BoxCollider) box++; else if (c is SphereCollider) sph++; else if (c is CapsuleCollider) cap++;
                    else if (c is MeshCollider mc) { if (mc.convex) meshConvex++; else mesh++; }
                    else if (c is WheelCollider) wheels++;
                }
                int bodies = v.GetComponentsInChildren<Rigidbody>(true).Length, joints = v.GetComponentsInChildren<Joint>(true).Length;
                int rend = 0, mats = 0, shadow = 0, skinned = 0; long tris = 0; var matSet = new HashSet<Material>(); int notBatched = 0;
                foreach (var r in v.GetComponentsInChildren<Renderer>(false))
                {
                    if (!r.enabled || !(r is MeshRenderer || r is SkinnedMeshRenderer)) continue;
                    rend++; if (r is SkinnedMeshRenderer) skinned++;
                    var sm = r.sharedMaterials; mats += sm.Length;
                    if (r.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.Off) shadow += sm.Length;
                    foreach (var m in sm) if (m != null && matSet.Add(m) && m.shader != null && !m.enableInstancing && m.shader.name.StartsWith("Hidden")) notBatched++;
                    Mesh mm = r is SkinnedMeshRenderer smr ? smr.sharedMesh : r.GetComponent<MeshFilter>() is MeshFilter mf ? mf.sharedMesh : null;
                    if (mm != null) for (int s = 0; s < mm.subMeshCount; s++) tris += (long)mm.GetIndexCount(s) / 3;
                }
                int scripts = 0; var byName = new Dictionary<string, int>();
                foreach (var mb in v.GetComponentsInChildren<MonoBehaviour>(true)) { if (mb == null) continue; scripts++; string k = mb.GetType().Name; byName.TryGetValue(k, out int c0); byName[k] = c0 + 1; }
                var sbs = new StringBuilder(); foreach (var kv in byName) sbs.Append(kv.Value > 1 ? $"{kv.Key} x{kv.Value}, " : $"{kv.Key}, ");
                int lights = v.GetComponentsInChildren<Light>(true).Length, ps = v.GetComponentsInChildren<ParticleSystem>(true).Length, aus = v.GetComponentsInChildren<AudioSource>(true).Length;
                int litOn = 0; foreach (var li in v.GetComponentsInChildren<Light>(false)) if (li.enabled) litOn++;
                sb.Append($"\nINFO    {v.displayName}: shapes {box} boxes, {sph} spheres, {cap} capsules, {meshConvex} convex meshes, {mesh} meshes, {wheels} wheels ({trig} triggers, {off} off); {bodies} bodies, {joints} joints; " +
                          $"drawn: {rend} renderers ({skinned} skinned), {mats} materials ({matSet.Count} different), {shadow} shadow-casting, {tris / 1000.0:0.0}k triangles; {lights} lights ({litOn} on), {ps} particle systems, {aus} sounds; {scripts} scripts: {sbs}");
            }
            return sb.ToString();
        }
    }
}
