using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace FPSBase.Mining
{
    /// <summary>
    /// Loose dirt in flight. Everything poured out of a bucket, a truck bed or knocked off a collapsing wall becomes
    /// a stream of clods that really fall: they bounce off machines, rattle into truck beds and hoppers, spill over
    /// the sides when a bed is full, roll down steep slopes and only join the ground (the dig site's loose layer)
    /// where they finally stop. Each clod carries its share of the load (volume, gold, sand/gravel/clay), so nothing
    /// is lost on the way. Material matters: sand pours fine and runs far, clay comes out in sticky lumps that stop
    /// where they land (and break apart when they hit hard), gravel bounces and rattles.
    /// Simulated on the CPU against the dig-site heightfield (ground) plus physics raycasts (everything else);
    /// drawn with GPU instancing.
    /// </summary>
    public partial class DirtGrains : MonoBehaviour
    {
        public const int MaxGrains = 9000; // (Dec 8 2026, "now that clods are optimized up the limit": 7000)
        // the cut in front of a blade or bucket becomes clods up to this many about at once; past it, the cut drops
        // ahead the old way (each clod costs time every frame: 2000 of them took a third of a 60 fps frame)
        const int BladeClodCap = 4500, SprayCap = 4800; // (Dec 8 2026: 3000, 3300) // (twice what it was: once the HUD stopped wasting time, 1500 clods cost under 3 ms a frame)
        const int MaxPerPour = 40;
        const float MaxStepDt = 1f / 30f;

        struct Grain
        {
            public Vector3 p, v, spinAxis;
            public Quaternion rot;
            public float r, spin, rest, age, bodyRest;
            public float mu, bounce, settleTime;
            public MaterialLoad load;
            public Transform ignore;
            public byte cat;
            public bool visual, clod;
            public uint id;       // (multiplayer) its number for friends, given when it's first sent
            public bool pushed;   // cut by a blade: part of the heap rolling in front of it
            public bool lip;      // shaved off onto a bucket's lip by its cutting edge (it rides in over the edge)
            public float shoved;  // seconds since a blade last shoved it
            public float rideT;   // when a bucket's lip last held it up (riding in over the edge: not lying on the ground)
            public bool onClod;   // sitting on other clods (last step)
            public float groundT; // seconds it has been on the dirt (rolling or not)
            public Vector3 born;  // where it started (for the tests)
            // settling into the ground: seconds so far (0 = not), how long it takes, its size and dirt when it began
            public float sinkT, sinkFor, sinkR, sinkVol;
            public byte how;      // (tests) last step: 1 on the dirt, 2 on a machine or something solid
            public uint tid;      // (tests) its own number
            public Vector3 dp;    // where it's drawn (dpOn: set)
            public bool dpOn;
            public bool topped;   // (Dec 8 2026) carried up over the top of a blade (the wave)
            public int castStep, castK; // (Dec 8 2026) the step its look for machines was batched in, and which one (+1; 0 = none)
        }

        /// <summary>Test switch: off = the old way (a clod that comes to rest is gone into the ground at once).</summary>
        public static bool SmoothLanding = true;
        /// <summary>For the tests: clods that sank into the ground (rather than vanishing), and the most dirt one put down in a step (m3).</summary>
        public static int Sank; public static float BiggestLandStep, MaxPushJump;

        /// <summary>A clod comes to rest: it starts settling into the ground (its dirt goes down bit by bit as it sinks).</summary>
        static void BeginSink(ref Grain q, float seconds)
        {
            if (q.sinkT > 0f) return;
            q.sinkT = 1e-4f; q.sinkFor = seconds; q.sinkR = q.r; q.sinkVol = Mathf.Max(1e-6f, q.load.volume);
            q.v = Vector3.zero;
        }

        // ------------------------------------------------------------------ blades pushing clods

        /// <summary>A blade face this frame: clods behind it are shoved along in front of it.</summary>
        struct Pusher { public Vector3 edge, fwd, right, vel; public float halfW, fullW, height, life, t; }
        readonly List<Pusher> pushers = new();
        readonly List<Pusher> recent = new(); // blades that stopped a moment ago (clods left on the machine still go off its front)

        /// <summary>
        /// A blade (dozer, grader, loader, excavator dozer blade) is working here: its face runs `width` across at
        /// `edge` (its cutting edge), facing `forward`, `height` tall. Called every step it works; its speed is
        /// worked out from where it was last time. Clods behind the face get shoved along at the blade's speed.
        /// </summary>
        public static void Blade(Vector3 edge, Vector3 forward, float width, float height, float fullWidth = 0f)
        {
            var me = Instance;
            forward.y = 0f; if (forward.sqrMagnitude < 1e-6f) return; forward.Normalize();
            float now = (Time.inFixedTimeStep ? Time.fixedTime : Time.time) + testClock;
            int best = -1; float bd = 0.5f;
            for (int k = 0; k < me.pushers.Count; k++)
            {
                if (me.pushers[k].t >= now) continue; // (already moved on this step: another part of the same blade)
                float d = Vector3.Distance(me.pushers[k].edge, edge);
                if (d < bd && Vector3.Dot(me.pushers[k].fwd, forward) > 0.7f) { bd = d; best = k; }
            }
            var p = new Pusher { edge = edge, fwd = forward, right = new Vector3(forward.z, 0f, -forward.x), halfW = width * 0.5f, fullW = fullWidth > 0f ? fullWidth : width, height = height, life = 0.15f, t = now };
            if (best >= 0)
            {
                var o = me.pushers[best];
                float dt = now - o.t;
                // (no faster than a blade or a bucket really goes: a face that jumped across between two close steps,
                // a bucket swung through the dirt, read as tens of metres a second and fired its clods off)
                p.vel = Vector3.ClampMagnitude(dt > 1e-4f ? Vector3.Lerp(o.vel, (edge - o.edge) / dt, 0.5f) : o.vel, MaxPushSpeed);
                me.pushers[best] = p;
            }
            else me.pushers.Add(p);
        }

        /// <summary>
        /// Dirt a blade just cut (`load`, from a column of ground `cellSize` across centred at `at`, between
        /// `bottom` and `top`): it becomes clods in place that the blade then pushes. False if there's no room for
        /// more clods (the caller drops it the old way).
        /// </summary>
        public static bool Cut(Vector3 at, float cellSize, float bottom, float top, MaterialLoad load, Transform ignore, bool visual = false, float minClod = 0.006f, int cap = 0, bool lip = false, Vector3? vel = null)
        {
            if (load.IsEmpty) return true;
            var me = Instance;
            Traits(load, out float gv, out float mu, out float bounce, out _, out _, out bool clod);
            gv = Mathf.Max(gv, minClod); // (a big blade's clods are bigger: fewer of them for the same heap)
            // lots of clods out already (a big push): fewer, bigger ones, so the cut stays clods instead of the
            // ground in front of the heap rising up by itself
            if (cap <= 0) cap = BladeClodCap;
            gv *= Mathf.Lerp(1f, 4f, Mathf.InverseLerp(cap * 0.5f, cap, me.count));
            int n = Mathf.Clamp(Mathf.CeilToInt(load.volume / gv), 1, 24);
            // (a cut only for show (a friend's blade, their dirt comes as ground) never goes into one of our own clods: that was dirt
            // from nowhere on this game alone, Dec 7 2026)
            if (me.count + n > cap) { if (visual && FPSBase.Net.NetSession.Dec7Spikes) return true; if (me.JoinNearby(at, cellSize, load)) return true; CutRefused++; return false; }
            var each = load.Scaled(1f / n);
            float r = RadiusOf(each.volume);
            // (moving off with the blade that cut it, not standing still until the face catches it up)
            // (a clod shaved onto a bucket's lip moves with the teeth; a blade's pusher can jump about between frames,
            // so what a cut clod takes from one is kept to a sensible speed)
            Vector3 v0 = vel ?? (SmoothLanding ? Vector3.ClampMagnitude(me.BladeVelNear(at), 4f) : Vector3.zero);
            for (int i = 0; i < n; i++)
            {
                me.g[me.count++] = new Grain
                {
                    p = new Vector3(at.x + Random.Range(-0.5f, 0.5f) * cellSize, Mathf.Lerp(bottom + r, Mathf.Max(bottom + r, top), Random.value), at.z + Random.Range(-0.5f, 0.5f) * cellSize),
                    v = v0 * Random.Range(0.85f, 1.05f),
                    rot = Random.rotation, spinAxis = Random.onUnitSphere, spin = 0f,
                    r = r * Random.Range(0.85f, 1.15f), mu = mu, bounce = bounce * 0.5f, settleTime = 0.45f,
                    load = visual ? default : each, ignore = ignore, cat = PickCategory(load), clod = false, visual = visual, pushed = true, lip = lip, rideT = lip ? Time.time : -9f,
                };
            }
            return true;
        }

        /// <summary>No room for more clods: the cut dirt joins the pushed clods right by it (they grow a little), so it
        /// still moves as clods. False if none is near enough or they're all as big as a clod gets.</summary>
        bool JoinNearby(Vector3 at, float cellSize, MaterialLoad load)
        {
            const float MaxVol = 0.26f; // (as big as RadiusOf draws a clod)
            float reach = Mathf.Max(1.2f, cellSize * 3f), r2 = reach * reach;
            int found = 0; int[] pick = joinPick;
            for (int i = 0; i < count && found < pick.Length; i++)
            {
                ref Grain q = ref g[i];
                if (q.visual || !q.pushed || q.sinkT > 0f || q.load.volume + load.volume / pick.Length > MaxVol) continue;
                float dx = q.p.x - at.x, dz = q.p.z - at.z;
                if (dx * dx + dz * dz > r2) continue;
                pick[found++] = i;
            }
            if (found == 0) return false;
            var each = load.Scaled(1f / found);
            for (int k = 0; k < found; k++)
            {
                ref Grain q = ref g[pick[k]];
                q.load.Add(each);
                q.r = RadiusOf(q.load.volume);
            }
            return true;
        }
        readonly int[] joinPick = new int[4];

        /// <summary>A clod a bucket took in (where it was, how it was moving, its size and colour, its dirt).</summary>
        public struct Caught { public Vector3 p, v; public float r; public byte cat; public MaterialLoad load; }

        /// <summary>
        /// A bucket scooping: the clods within `radius` of `center` that `inside` says are in it (in its mouth or on
        /// its lip) leave the ground and go in, up to `room` m^3 (the last one only partly: the rest of it stays out).
        /// Clods its own bucket has just tipped out aren't taken straight back. Returns the volume taken.
        /// </summary>
        /// <summary>(tests) cut dirt that couldn't become clods (too many out, none near to join): it went onto the ground.</summary>
        public static int CutRefused;
        /// <summary>The most clods a bucket may have out (its shoved and scooped dirt): all but a margin of the lot.</summary>
        public static int BucketClodCap => OldBucketCap ? BladeClodCap : MaxGrains - 600;
        /// <summary>(tests) true: a bucket's clods share the blades' smaller limit, the old way.</summary>
        public static bool OldBucketCap;
        /// <summary>(tests) false: a sinking clod puts each bit into the one square under it, the old way.</summary>
        public static bool SinkSpread = true;

        /// <summary>The clods a bucket catches: ones its edge shaved onto its lip, in `onLip` (the mouth and just past
        /// its edge); any other only once it's really inside (`inside`): dirt it shoved aside beside it isn't in it.</summary>
        /// <summary>0: it's come off the lip; 1: riding on the lip; 2: in through the opening, in the bucket.</summary>
        public delegate int LipRide(ref Vector3 p, ref Vector3 v, float r);
        /// <summary>The dirt riding in on `owner`'s lip right now (m^3).</summary>
        public static float OnLip(Transform owner)
        {
            var me = inst; float v = 0f;
            if (me == null || owner == null) return 0f;
            for (int i = 0; i < me.count; i++) { ref Grain q = ref me.g[i]; if (q.lip && q.ignore == owner && Time.time - q.rideT < 0.15f) v += q.load.volume; }
            return v;
        }
        /// <summary>(tests) clods caught off the lip this way: how many, and how long they'd been riding it in all (s).</summary>
        public static int RodeIn; public static float RodeFor;
        public static float TakeIn(Vector3 center, float radius, System.Func<Vector3, float, bool> onLip, System.Func<Vector3, float, bool> inside, Transform owner, float room, List<Caught> into, LipRide ride = null)
        {
            into.Clear();
            var me = inst;
            if (me == null || room <= 1e-5f) return 0f;
            float got = 0f, r2 = radius * radius;
            for (int i = 0; i < me.count && got < room - 1e-5f; i++)
            {
                ref Grain q = ref me.g[i];
                if (q.visual || q.sinkT > 0f || q.load.IsEmpty) continue;
                if (owner != null && q.ignore == owner && !q.pushed && q.age < 1.5f) continue; // (just tipped out of it)
                if ((q.p - center).sqrMagnitude > r2) continue;
                if (q.lip && q.ignore == owner)
                {
                    // (on the lip it rides in over the edge as the bucket comes on under it: in once it's in the box)
                    if (ride != null)
                    {
                        int st = ride(ref q.p, ref q.v, q.r);
                        if (st == 1) q.rideT = Time.time;
                        if (st != 2) continue;
                        RodeIn++; RodeFor += q.age;
                    }
                    else if (!onLip(q.p, q.r)) continue;
                }
                else if (!inside(q.p, q.r)) continue;
                float want = room - got;
                if (q.load.volume <= want + 1e-5f)
                {
                    into.Add(new Caught { p = q.p, v = q.v, r = q.r, cat = q.cat, load = q.load });
                    got += q.load.volume;
                    me.g[i] = me.g[--me.count]; i--;
                }
                else
                {
                    var part = q.load.Take(want);
                    into.Add(new Caught { p = q.p, v = q.v, r = q.r, cat = q.cat, load = part });
                    got += part.volume;
                    q.r = RadiusOf(q.load.volume);
                }
            }
            return got;
        }

        /// <summary>Is `p` at a working blade or in the heap it's pushing (a few metres ahead of the face)?</summary>
        bool InBladeHeap(Vector3 p)
        {
            foreach (var b in pushers)
            {
                Vector3 rel = p - b.edge;
                float lon = Vector3.Dot(rel, b.fwd), lat = Vector3.Dot(rel, b.right);
                if (lon > -0.6f && lon < 4f && Mathf.Abs(lat) < b.halfW + 0.3f) return true;
            }
            return false;
        }

        /// <summary>How fast the blade working nearest `p` is moving forward (zero if none is about).</summary>
        Vector3 BladeVelNear(Vector3 p)
        {
            Vector3 best = Vector3.zero; float bd = 9f;
            foreach (var b in pushers)
            {
                Vector3 d = p - b.edge; d.y = 0f;
                float dd = d.sqrMagnitude;
                if (dd < bd) { bd = dd; best = b.fwd * Mathf.Max(0f, Vector3.Dot(b.vel, b.fwd)); }
            }
            return best;
        }

        /// <summary>The spot just in front of the nearest blade face (for a clod that landed on the machine behind it).</summary>
        bool FrontOfBlade(Vector3 p, out Vector3 front)
        {
            front = p; float best = 36f; bool found = false;
            for (int k = 0; k < pushers.Count + recent.Count; k++)
            {
                var b = k < pushers.Count ? pushers[k] : recent[k - pushers.Count];
                Vector3 d = p - b.edge; d.y = 0f;
                if (d.sqrMagnitude > best) continue;
                best = d.sqrMagnitude; found = true;
                float lat = Mathf.Clamp(Vector3.Dot(d, b.right), -b.halfW, b.halfW);
                front = b.edge + b.right * lat + b.fwd * Random.Range(0.3f, 0.9f) + Vector3.up * (b.height * 0.6f);
            }
            return found;
        }

        /// <summary>Is a blade working within `radius` of `p` (this step)?</summary>
        public static bool NearBlade(Vector3 p, float radius)
        {
            if (inst == null) return false;
            foreach (var b in inst.pushers) { Vector3 d = p - b.edge; d.y = 0f; if (d.sqrMagnitude < (radius + b.halfW) * (radius + b.halfW)) return true; }
            return false;
        }

        /// <summary>The clod size the nearest working blade makes (as on its driver's game).</summary>
        public static float NearBladeClod(Vector3 p)
        {
            float best = float.MaxValue, w = 2.5f;
            if (inst != null) foreach (var b in inst.pushers) { float d = (p - b.edge).sqrMagnitude; if (d < best) { best = d; w = b.fullW; } }
            return Mathf.Clamp(w * 0.004f, 0.006f, 0.022f);
        }

        /// <summary>m^3 (and gold) of real clods within `radius` of `center` across the ground (a heap in front of a blade).</summary>
        public static float VolumeNear(Vector3 center, float radius, out float gold)
        {
            gold = 0f;
            if (inst == null) return 0f;
            float v = 0f, r2 = radius * radius;
            for (int i = 0; i < inst.count; i++)
            {
                ref Grain q = ref inst.g[i];
                if (q.visual) continue;
                float dx = q.p.x - center.x, dz = q.p.z - center.z;
                if (dx * dx + dz * dz > r2 || Mathf.Abs(q.p.y - center.y) > 3f) continue;
                v += q.load.volume; gold += q.load.goldGrams;
            }
            return v;
        }

        /// <summary>m^3 (and gold) of the real clods in front of a blade: in the strip `length` long and `halfW` to each side ahead of `edge`
        /// along `fwd`, and no lower than `minY` (the ones it has passed over, or that lie down a slope below it, aren't its load).</summary>
        public static float VolumeAhead(Vector3 edge, Vector3 fwd, float halfW, float length, float minY, out float gold)
        {
            gold = 0f;
            if (inst == null) return 0f;
            fwd.y = 0f; if (fwd.sqrMagnitude < 1e-6f) return 0f; fwd.Normalize();
            float v = 0f;
            for (int i = 0; i < inst.count; i++)
            {
                ref Grain q = ref inst.g[i];
                if (q.visual || q.p.y < minY) continue;
                float rx = q.p.x - edge.x, rz = q.p.z - edge.z;
                float lon = rx * fwd.x + rz * fwd.z, lat = rx * fwd.z - rz * fwd.x;
                if (lon < -0.3f || lon > length || Mathf.Abs(lat) > halfW) continue;
                v += q.load.volume; gold += q.load.goldGrams;
            }
            return v;
        }

        /// <summary>(Dec 8 2026, "give clods there own weight per clod") what the clods ahead of a blade weigh (kg), each by its own dirt: loose
        /// topsoil 1450 kg a m³, sand 1600, clay 1700, gravel 1750, rock 2600. Same strip as VolumeAhead.</summary>
        public static float MassAhead(Vector3 edge, Vector3 fwd, float halfW, float length, float minY)
        {
            if (inst == null) return 0f;
            fwd.y = 0f; if (fwd.sqrMagnitude < 1e-6f) return 0f; fwd.Normalize();
            float kg = 0f;
            for (int i = 0; i < inst.count; i++)
            {
                ref Grain q = ref inst.g[i];
                if (q.visual || q.p.y < minY) continue;
                float rx = q.p.x - edge.x, rz = q.p.z - edge.z;
                float lon = rx * fwd.x + rz * fwd.z, lat = rx * fwd.z - rz * fwd.x;
                if (lon < -0.3f || lon > length || Mathf.Abs(lat) > halfW) continue;
                kg += LooseKg(q.load);
            }
            return kg;
        }
        /// <summary>(Dec 9 2026) VolumeAhead and MassAhead in one pass over the clods (the dozer asks both each frame while it pushes).</summary>
        public static float VolumeMassAhead(Vector3 edge, Vector3 fwd, float halfW, float length, float minY, out float gold, out float kg)
        {
            gold = 0f; kg = 0f;
            if (inst == null) return 0f;
            fwd.y = 0f; if (fwd.sqrMagnitude < 1e-6f) return 0f; fwd.Normalize();
            float v = 0f;
            for (int i = 0; i < inst.count; i++)
            {
                ref Grain q = ref inst.g[i];
                if (q.visual || q.p.y < minY) continue;
                float rx = q.p.x - edge.x, rz = q.p.z - edge.z;
                float lon = rx * fwd.x + rz * fwd.z, lat = rx * fwd.z - rz * fwd.x;
                if (lon < -0.3f || lon > length || Mathf.Abs(lat) > halfW) continue;
                v += q.load.volume; gold += q.load.goldGrams; kg += LooseKg(q.load);
            }
            return v;
        }
        /// <summary>A load of loose dirt's weight (kg), by what it's made of.</summary>
        public static float LooseKg(in MaterialLoad l)
        {
            float v = Mathf.Max(0f, l.volume), sa = Mathf.Clamp(l.sand, 0f, v), gr = Mathf.Clamp(l.gravel, 0f, v), cl = Mathf.Clamp(l.clay, 0f, v), ro = Mathf.Clamp(l.rock, 0f, v);
            float top = Mathf.Max(0f, v - sa - gr - cl - ro);
            return top * 1450f + sa * 1600f + cl * 1700f + gr * 1750f + ro * 2600f;
        }

        /// <summary>(tests) the biggest clod's size (m) and how many are over half a metre, and any not a number.</summary>
        public static string ClodSizes()
        {
            if (inst == null) return "no clods";
            float mx = 0f; int big = 0, bad = 0;
            for (int i = 0; i < inst.count; i++)
            {
                ref Grain q = ref inst.g[i];
                if (float.IsNaN(q.r) || float.IsNaN(q.p.x) || float.IsNaN(q.rot.x)) { bad++; continue; }
                mx = Mathf.Max(mx, q.r); if (q.r > 0.5f) big++;
                float qm = q.rot.x * q.rot.x + q.rot.y * q.rot.y + q.rot.z * q.rot.z + q.rot.w * q.rot.w; if (Mathf.Abs(qm - 1f) > 0.05f) bad++;
            }
            return $"{inst.count} clods, biggest {mx:0.00} m, {big} over half a metre, {bad} with a broken place or turn";
        }

        /// <summary>(tests) every real clod: where it started (to tell them apart), where it is, how fast, and whether a blade has it.</summary>
        public static void TestSnapshot(List<(Vector3 born, Vector3 p, Vector3 v, bool pushed, int how)> into)
        {
            into.Clear();
            if (inst != null) for (int i = 0; i < inst.count; i++) if (!inst.g[i].visual && inst.g[i].sinkT <= 0f) into.Add((new Vector3(inst.g[i].tid, 0f, 0f), inst.g[i].dpOn && !TestRawP ? inst.g[i].dp : inst.g[i].p, inst.g[i].v, inst.g[i].pushed, inst.g[i].how | (inst.g[i].onClod ? 4 : 0)));
        }
        /// <summary>(tests) true: the clods don't bump each other.</summary>
        public static bool TestNoBump;

        /// <summary>(tests) false: every clod at a blade's face gets a new random kick every step, as before.</summary>
        public static bool SteadyPush = true;
        /// <summary>(tests) how far past the blade's own step a clod behind the face is put out in front a step (m).</summary>
        public static float TestPushSlack = 0.02f;
        /// <summary>(tests) the snapshot gives where clods are, not where they're drawn.</summary>
        public static bool TestRawP;
        /// <summary>Shove every clod that's behind a blade face out in front of it, at the blade's speed.</summary>
        /// <summary>(tests) false: what a blade cuts is helped up its face at a quarter to a half its speed (the way before).</summary>
        public static bool WaveRoll = System.Environment.GetEnvironmentVariable("OLD_BLADE_ROLL") != "1";
        /// <summary>(tests) clods carried up over a blade's top, and those that then came down in front of it.</summary>
        public static int WaveTops, WaveOvers;
        void ApplyPushers(float dt)
        {
            // (a clod that went over the top and has come down in front of the blade: once round the wave)
            if (WaveRoll)
                for (int i = 0; i < count; i++)
                {
                    ref Grain q = ref g[i];
                    if (!q.topped) continue;
                    bool ahead = false;
                    foreach (var b in pushers) { Vector3 rel = q.p - b.edge; if (Vector3.Dot(rel, b.fwd) > q.r + 0.15f && q.v.y <= 0.05f) ahead = true; }
                    if (ahead || pushers.Count == 0) { q.topped = false; if (ahead) WaveOvers++; }
                }
            for (int k = recent.Count - 1; k >= 0; k--) { var o = recent[k]; o.life -= dt; if (o.life <= 0f) recent.RemoveAt(k); else recent[k] = o; }
            for (int k = pushers.Count - 1; k >= 0; k--)
            {
                var b = pushers[k];
                b.life -= dt;
                if (b.life <= 0f) { b.life = 4f; recent.Add(b); pushers.RemoveAt(k); continue; }
                pushers[k] = b;
                float speed = Mathf.Min(Vector3.Dot(b.vel, b.fwd), MaxPushSpeed);
                for (int i = 0; i < count; i++)
                {
                    ref Grain q = ref g[i];
                    if (q.lip && Time.time - q.rideT < 0.15f) continue; // (riding in on a bucket's lip: it's going in, not being shoved)
                    Vector3 rel = q.p - b.edge;
                    float up = rel.y;
                    if (up < -0.3f || up > b.height + 1.6f) continue; // (higher than the blade: still kept off the machine)
                    float lat = Vector3.Dot(rel, b.right);
                    if (Mathf.Abs(lat) > b.halfW + q.r * 0.5f) continue;
                    float lon = Vector3.Dot(rel, b.fwd);
                    if (lon > q.r || lon < -0.9f) continue;
                    // behind (or in) the face: out in front of it, moving with it (a few cm a step at most: a clod
                    // well behind the face comes round in front over a few steps, not in one jump)
                    float outBy = q.r - lon;
                    if (SmoothLanding) outBy = Mathf.Min(outBy, Mathf.Max(0f, speed) * dt * 1.5f + (SteadyPush ? TestPushSlack : 0.06f));
                    if (outBy > MaxPushJump) MaxPushJump = outBy;
                    q.p += b.fwd * outBy;
                    if (q.sinkT > 0f) { q.sinkT = 0f; if (!q.visual) q.r = RadiusOf(q.load.volume) * Mathf.Max(0.6f, q.sinkR / Mathf.Max(1e-4f, RadiusOf(q.sinkVol))); }
                    float vf = Vector3.Dot(q.v, b.fwd);
                    if (SteadyPush)
                    {
                        // (Dec 4 2026, "the dozer clods kinda of viberate in front of the bucket instead of flowing like a wave of water") every
                        // clod at the face got a new random kick every step: a little faster or not, up or not, left or right, and at the top a
                        // shove forward on top of the last one, step after step, to 5 m/s. Nothing can roll under that: it shook. Each clod now
                        // has its own steady pace (a little faster than the blade, up the face, a slow drift to one end), and is brought to it
                        // smoothly: up the face, over the top a little faster than the blade, down the front, and under again
                        float spd = Mathf.Max(0f, speed);
                        float h1 = Mathf.Repeat(q.born.x * 37.13f + q.born.z * 91.71f + q.born.y * 53.37f, 1f), h2 = Mathf.Repeat(h1 * 7.31f + 0.37f, 1f);
                        float wantF = spd * (1f + 0.12f * h1);
                        if (vf < wantF) q.v += b.fwd * (wantF - vf);
                        // (Dec 8 2026, "the first dirt you cut should start to come up your blade and roll over the front of it infront of you and
                        // repeat due to dirt pushing the old dirt up, like a ocean wave") a moldboard's curve carries what it cuts up its face faster than
                        // the blade goes (up a quarter to a half its speed, gravity won and it slid along the bottom), throws it forward over the top lip,
                        // and it falls in front, under the next to come up
                        if (WaveRoll)
                        {
                            float hgt = Mathf.Max(0.3f, b.height);
                            if (up < hgt * 0.75f) { float wantUp = Mathf.Max(0.5f, spd) * (1.1f + 0.5f * h2); if (q.v.y < wantUp) q.v.y = Mathf.MoveTowards(q.v.y, wantUp, 40f * dt); }
                            else if (up < hgt * 1.05f)
                            {
                                // (the lip: thrown forward and a little up, so it curls over)
                                float over = Mathf.Max(0.8f, spd) * 1.7f, v2 = Vector3.Dot(q.v, b.fwd);
                                if (v2 < over) q.v += b.fwd * Mathf.Min(over - v2, 30f * dt);
                                if (q.v.y < 0.4f) q.v.y = Mathf.MoveTowards(q.v.y, 0.4f, 20f * dt);
                                if (!q.topped) { q.topped = true; WaveTops++; }
                            }
                        }
                        else if (up < b.height * 0.8f) { float wantUp = spd * (0.25f + 0.35f * h2); if (q.v.y < wantUp) q.v.y = Mathf.MoveTowards(q.v.y, wantUp, 16f * dt); }
                        float vl = Vector3.Dot(q.v, b.right);
                        q.v += b.right * (((h1 - 0.5f) * 0.3f * spd - vl) * Mathf.Min(1f, 4f * dt));
                        if (up > b.height * 0.85f) { float over = Mathf.Max(0.6f, spd) * 1.35f, v2 = Vector3.Dot(q.v, b.fwd); if (v2 < over) q.v += b.fwd * Mathf.Min(over - v2, 8f * dt); }
                    }
                    else
                    {
                    float want = Mathf.Max(0f, speed) * Random.Range(1.0f, 1.12f);
                    if (vf < want) q.v += b.fwd * (want - vf);
                    // the heap rolls: low clods ride up the face, some tumble off the ends
                    if (up < b.height * 0.8f) q.v += Vector3.up * (Mathf.Max(0f, speed) * 0.25f * Random.value);
                    q.v += b.right * (Random.Range(-0.5f, 0.5f) * Mathf.Max(0f, speed));
                    // the heap is taller than the blade: the top rolls forward and down its front
                    if (up > b.height * 0.85f) q.v += b.fwd * Mathf.Max(0.6f, speed) * 0.6f;
                    }
                    q.rest = 0f; q.shoved = 0f; q.pushed = true; q.age = Mathf.Min(q.age, 1f);
                }
            }
        }

        // ------------------------------------------------------------------ clods resting on clods

        const int TableSize = 8192; // (cells are hashed into this many slots; a shared slot only costs a few extra checks)
        readonly int[] slotStart = new int[TableSize + 1];
        // the clods in a heap, sorted by their slot (each slot's clods side by side, for a quick look through them)
        readonly int[] sIdx = new int[MaxGrains], sX = new int[MaxGrains], sY = new int[MaxGrains], sZ = new int[MaxGrains];
        readonly float[] sPx = new float[MaxGrains], sPy = new float[MaxGrains], sPz = new float[MaxGrains], sR = new float[MaxGrains];
        readonly long[] sK = new long[MaxGrains];
        readonly int[] gSlot = new int[MaxGrains], bigList = new int[MaxGrains];
        readonly float[] bigKey = new float[MaxGrains];
        // the 13 cells "ahead" of a cell: two small clods in neighbouring cells are looked at once, from the one behind
        static readonly int[] fwdX = { 1, -1, 0, 1, -1, 0, 1, -1, 0, 1, 1, 0, -1 }, fwdY = { 0, 1, 1, 1, -1, -1, -1, 0, 0, 0, 1, 1, 1 }, fwdZ = { 0, 0, 0, 0, 1, 1, 1, 1, 1, 1, 1, 1, 1 };

        static long Key(int x, int y, int z) => ((long)(x & 0x1FFFFF) << 42) | ((long)(y & 0x1FFFFF) << 21) | (long)(z & 0x1FFFFF);
        static int Slot(int x, int y, int z) => (int)(((uint)(x * 73856093) ^ (uint)(y * 19349663) ^ (uint)(z * 83492791)) & (TableSize - 1));

        /// <summary>
        /// Clods in a heap push each other apart, so they pile up (instead of all sharing one spot on the ground) and
        /// roll off each other at the sides. A clod sitting on others counts as resting, so a heap left alone settles.
        /// The grid is sized to the clods about (a dense heap of small ones has small cells, so each looks at few);
        /// the odd big lump looks further out for what it touches. The clods are sorted by cell first, so each cell's
        /// are side by side, and each pair is looked at once.
        /// </summary>
        void CollideClods()
        {
            int live = 0;
            float sumR = 0f, maxR = 0f;
            for (int i = 0; i < count; i++)
            {
                ref Grain q = ref g[i];
                q.onClod = false;
                if ((!q.pushed && q.age < 0.25f) || q.sinkT > 0f) { gSlot[i] = -1; continue; } // still falling out of a bucket / settling in
                gSlot[i] = 0;
                live++; sumR += q.r;
                if (q.r > maxR) maxR = q.r;
            }
            if (live < 2) return;
            float small = Mathf.Clamp(sumR / live * 1.6f, 0.05f, 0.3f); // clods up to this size are "small" (nearly all)
            float H = 1.64f * small;                                     // two small ones touching are within one cell
            float inv = 1f / H;
            // sort them by slot (count each slot's, then put each one in its place)
            System.Array.Clear(slotStart, 0, TableSize + 1);
            for (int i = 0; i < count; i++)
            {
                if (gSlot[i] < 0) continue;
                Vector3 p = g[i].p;
                int sl = Slot(Mathf.FloorToInt(p.x * inv), Mathf.FloorToInt(p.y * inv), Mathf.FloorToInt(p.z * inv));
                gSlot[i] = sl;
                slotStart[sl + 1]++;
            }
            for (int s = 0; s < TableSize; s++) slotStart[s + 1] += slotStart[s];
            for (int i = 0; i < count; i++)
            {
                int sl = gSlot[i];
                if (sl < 0) continue;
                int at = slotStart[sl]++;
                Vector3 p = g[i].p;
                sIdx[at] = i; sPx[at] = p.x; sPy[at] = p.y; sPz[at] = p.z; sR[at] = g[i].r;
                int x = Mathf.FloorToInt(p.x * inv), y = Mathf.FloorToInt(p.y * inv), z = Mathf.FloorToInt(p.z * inv);
                sX[at] = x; sY[at] = y; sZ[at] = z; sK[at] = Key(x, y, z);
            }
            // (each start was moved on to its end: shift them back)
            for (int s = TableSize; s > 0; s--) slotStart[s] = slotStart[s - 1];
            slotStart[0] = 0;

            int bigs = 0;
            for (int a = 0; a < live; a++)
            {
                float ar = sR[a];
                int cx = sX[a], cy = sY[a], cz = sZ[a];
                if (ar <= small)
                {
                    // small: the other small ones later in its own cell, and in the 13 cells ahead of it
                    // (a big one finds it from its own side)
                    for (int c = -1; c < 13; c++)
                    {
                        int tx = cx, ty = cy, tz = cz;
                        if (c >= 0) { tx += fwdX[c]; ty += fwdY[c]; tz += fwdZ[c]; }
                        int sl = Slot(tx, ty, tz);
                        long key = Key(tx, ty, tz);
                        int e = slotStart[sl + 1];
                        for (int b = c < 0 ? a + 1 : slotStart[sl]; b < e; b++)
                        {
                            if (sK[b] != key) continue;
                            float rb = sR[b];
                            if (rb > small) continue;
                            // (a quick look first: most aren't touching)
                            float rr = (ar + rb) * 0.82f, dx = sPx[a] - sPx[b], dy = sPy[a] - sPy[b], dz = sPz[a] - sPz[b];
                            if (dx * dx + dy * dy + dz * dz >= rr * rr) continue;
                            Touch(a, b, ar + rb);
                        }
                    }
                }
                else
                {
                    // big: as far as it can reach, for the small ones (other big ones are below)
                    bigKey[bigs] = sPx[a]; bigList[bigs++] = a;
                    int k = Mathf.Min(4, Mathf.CeilToInt((ar + small) * 0.82f * inv));
                    for (int oz = -k; oz <= k; oz++)
                        for (int oy = -k; oy <= k; oy++)
                            for (int ox = -k; ox <= k; ox++)
                            {
                                int tx = cx + ox, ty = cy + oy, tz = cz + oz;
                                int sl = Slot(tx, ty, tz);
                                long key = Key(tx, ty, tz);
                                int e = slotStart[sl + 1];
                                for (int b = slotStart[sl]; b < e; b++)
                                {
                                    if (sK[b] != key) continue;
                                    float rb = sR[b];
                                    if (rb > small) continue;
                                    Touch(a, b, ar + rb);
                                }
                            }
                }
            }
            // the big ones with each other: sorted across, each looks along to those within reach
            // (looking through the grid as far as the biggest lump reaches cost up to 729 cells for each one)
            if (bigs > 1)
            {
                System.Array.Sort(bigKey, bigList, 0, bigs);
                for (int i = 0; i < bigs; i++)
                {
                    int a = bigList[i];
                    float ar = sR[a], reach = (ar + maxR) * 0.82f, x0 = bigKey[i];
                    for (int j = i + 1; j < bigs && bigKey[j] - x0 < reach; j++) Touch(a, bigList[j], ar + sR[bigList[j]]);
                }
            }
            for (int s = 0; s < live; s++) g[sIdx[s]].p = new Vector3(sPx[s], sPy[s], sPz[s]);
        }

        /// <summary>Two clods (by their place in the sorted list) pushed apart if they overlap, and their speeds into each other shared.</summary>
        void Touch(int a, int b, float rsum)
        {
            float rr = rsum * 0.82f; // (lumpy: they nest into each other a little)
            float dx = sPx[a] - sPx[b], dy = sPy[a] - sPy[b], dz = sPz[a] - sPz[b];
            float d2 = dx * dx + dy * dy + dz * dz;
            if (d2 >= rr * rr || d2 < 1e-10f) return;
            float dist = Mathf.Sqrt(d2), id = 1f / dist;
            float nx = dx * id, ny = dy * id, nz = dz * id;
            float push = (rr - dist) * 0.5f * Mathf.Clamp01(BumpSoft);
            sPx[a] += nx * push; sPy[a] += ny * push; sPz[a] += nz * push;
            sPx[b] -= nx * push; sPy[b] -= ny * push; sPz[b] -= nz * push;
            ref Grain ga = ref g[sIdx[a]];
            ref Grain gb = ref g[sIdx[b]];
            float vx = ga.v.x - gb.v.x, vy = ga.v.y - gb.v.y, vz = ga.v.z - gb.v.z;
            float vn = vx * nx + vy * ny + vz * nz;
            if (vn < 0f)
            {
                float h = vn * 0.5f;
                ga.v.x -= nx * h; ga.v.y -= ny * h; ga.v.z -= nz * h;
                gb.v.x += nx * h; gb.v.y += ny * h; gb.v.z += nz * h;
            }
            // rough: they drag each other along
            float tx = (vx - nx * vn) * 0.12f, ty = (vy - ny * vn) * 0.12f, tz = (vz - nz * vn) * 0.12f;
            ga.v.x -= tx; ga.v.y -= ty; ga.v.z -= tz;
            gb.v.x += tx; gb.v.y += ty; gb.v.z += tz;
            if (ny > 0.45f) ga.onClod = true; else if (ny < -0.45f) gb.onClod = true;
        }

        static DirtGrains inst;
        readonly Grain[] g = new Grain[MaxGrains];
        int count;
        int spraysThisFrame;
        readonly RaycastHit[] hits = new RaycastHit[8];
        readonly Collider[] overlaps = new Collider[12];

        public static int Live => inst == null ? 0 : inst.count;
        /// <summary>The clods moving faster than `minSpeed` (where, how fast, how big): for the splashes in the water.</summary>
        public static void Moving(List<(Vector3 p, Vector3 v, float r)> into, float minSpeed)
        {
            into.Clear();
            if (inst == null) return;
            float m2 = minSpeed * minSpeed;
            for (int i = 0; i < inst.count; i++) { var g = inst.g[i]; if (g.v.sqrMagnitude > m2) into.Add((g.p, g.v, g.r)); }
        }
        /// <summary>(tests) where every clod with dirt in it is.</summary>
        public static void Positions(List<Vector3> into) { into.Clear(); if (inst != null) for (int i = 0; i < inst.count; i++) if (!inst.g[i].visual) into.Add(inst.g[i].p); }
        /// <summary>Every clod gone at once, without landing anywhere (the menu's machines packing up).</summary>
        public static void ClearAll() { if (inst != null) inst.count = 0; }
        /// <summary>Clods from a friend's blade, shown on this screen (their game has the real ones).</summary>
        public static int LivePushedVisual { get { if (inst == null) return 0; int n = 0; for (int i = 0; i < inst.count; i++) if (inst.g[i].visual && inst.g[i].pushed) n++; return n; } }
        /// <summary>Real clods a blade is pushing on this game.</summary>
        public static int LivePushed { get { if (inst == null) return 0; int n = 0; for (int i = 0; i < inst.count; i++) if (!inst.g[i].visual && inst.g[i].pushed) n++; return n; } }
        /// <summary>m^3 of dirt currently in the air (not yet landed anywhere).</summary>
        public static float InFlight
        {
            get
            {
                if (inst == null) return 0f;
                float v = 0f;
                for (int i = 0; i < inst.count; i++) v += inst.g[i].load.volume;
                return v;
            }
        }

        static DirtGrains Instance
        {
            get
            {
                if (inst != null) return inst;
                var go = new GameObject("DirtGrains");
                inst = go.AddComponent<DirtGrains>();
                return inst;
            }
        }

        void OnDestroy() { if (inst == this) inst = null; BumpFree(); if (castCmds.IsCreated) castCmds.Dispose(); if (castRes.IsCreated) castRes.Dispose(); }

        // ------------------------------------------------------------------ spawning

        /// <summary>Kind-dependent behaviour: size of a clod, sliding friction, bounce, how long it takes to stop.</summary>
        static void Traits(in MaterialLoad l, out float grainVol, out float mu, out float bounce, out float settle, out byte cat, out bool clod)
        {
            float s = l.SandF, gr = l.GravelF, c = l.ClayF;
            grainVol = 0.008f + c * 0.02f - s * 0.005f + gr * 0.002f; // clay comes in lumps, sand in fine pours
            mu = 0.72f + c * 0.65f - s * 0.2f + gr * 0.06f;           // tan(slope) it can rest on
            bounce = Mathf.Clamp(0.12f + gr * 0.22f - c * 0.1f, 0.02f, 0.35f);
            settle = Mathf.Lerp(0.12f, 0.02f, c);
            clod = s < 0.5f;
            cat = c > 0.45f ? (byte)2 : s > 0.5f ? (byte)1 : gr > 0.45f ? (byte)3 : (byte)0;
        }

        static float RadiusOf(float vol) => Mathf.Clamp(Mathf.Pow(vol * 0.2387f, 1f / 3f), 0.035f, 0.4f);

        /// <summary>
        /// Pour a load from a point (a bucket lip, a tailgate). It falls as clods and lands wherever physics takes it.
        /// `ignore` = the machine doing the pouring (its own colliders don't catch the stream for the first moment).
        /// </summary>
        /// `grainR` = the size of the clods it pours (a bucket's own clumps: they come out as big as they were in it).
        /// `handed` = the caller already took the clump out of its container itself (a clump spilt over the rim).
        public static void Pour(Vector3 from, MaterialLoad load, Transform ignore, Vector3 velocity = default, float grainR = 0f, bool handed = false)
        {
            if (load.IsEmpty) return;
            WorkSounds.Pour(from, load.volume);
            if (!handed && Instance.SpawnHanded(from, load, ignore, false)) return;
            if (!handed && ClumpContainer.OwnsAny(ignore)) FreshFromContainer++;
            Instance.Spawn(from, load, ignore, velocity, Mathf.Clamp(Mathf.Pow(load.volume, 1f / 3f) * 0.35f, 0.08f, 0.6f), false, grainR);
        }

        /// <summary>
        /// One clump going over a bucket's or bed's rim carries on as one falling clod: where it was, as big as it was,
        /// the same colour, turning as it was (respawned from its share of the load it came out smaller, in a colour
        /// picked from the load's mix: grey rock in the bucket turned to sand or clay on the way down).
        /// </summary>
        public static void PourClump(Vector3 p, MaterialLoad load, Transform ignore, Vector3 v, float r, byte cat, Quaternion rot)
        {
            if (load.IsEmpty) return;
            WorkSounds.Pour(p, load.volume);
            var me = Instance;
            if (me.count >= MaxGrains) { MaterialTransfer.PourInstant(p, load, ignore); return; }
            Traits(load, out _, out float mu, out float bounce, out float settle, out _, out bool clod);
            me.g[me.count++] = new Grain
            {
                p = p, born = p, v = v,
                rot = rot, spinAxis = Random.onUnitSphere, spin = Random.Range(60f, 300f),
                r = r, mu = mu, bounce = bounce, settleTime = settle,
                load = load, ignore = ignore, cat = cat, clod = clod && load.volume > 0.006f,
            };
            ClumpContainer.HandedOut++;
        }

        static readonly List<ClumpContainer.Handed> handBuf = new();
        /// <summary>(tests) pours out of a bucket or bed with clumps in it that fell as fresh clods instead of its clumps.</summary>
        public static int FreshFromContainer;

        /// <summary>
        /// Dirt poured out of a bucket or bed that shows clumps: the clumps that held it leave the container now and
        /// carry straight on as the falling clods, where they were, as big as they were, moving as they were (no jump
        /// from the clumps vanishing to fresh dirt appearing at the lip). False if there's no container to hand from.
        /// </summary>
        bool SpawnHanded(Vector3 from, MaterialLoad load, Transform ignore, bool visual)
        {
            var cc = ClumpContainer.Of(ignore, from);
            if (cc == null) return false;
            handBuf.Clear();
            cc.Release(from, handBuf);
            int n = handBuf.Count;
            if (n == 0) return false;
            if (count + n > MaxGrains) return false;
            Traits(load, out _, out float mu, out float bounce, out float settle, out _, out bool clod);
            var each = load.Scaled(1f / n);
            for (int i = 0; i < n; i++)
            {
                var h = handBuf[i];
                g[count++] = new Grain
                {
                    p = h.p, born = h.p, v = h.v,
                    rot = h.rot, spinAxis = Random.onUnitSphere, spin = Random.Range(60f, 300f),
                    r = h.r, mu = mu, bounce = bounce, settleTime = settle,
                    load = visual ? default : each, ignore = ignore, cat = h.cat, clod = clod && each.volume > 0.006f && !visual, visual = visual,
                };
            }
            ClumpContainer.HandedOut += n;
            return true;
        }

        /// <summary>
        /// A pour that's only for show: another player's game poured the real load (and sends the ground it made),
        /// this screen just draws it falling. The clods vanish a moment after they land.
        /// </summary>
        public static void PourVisual(Vector3 from, MaterialLoad load, Transform ignore, Vector3 velocity = default)
        {
            if (load.IsEmpty) return;
            WorkSounds.Pour(from, load.volume);
            if (Instance.SpawnHanded(from, load, ignore, true)) return;
            Instance.Spawn(from, load, ignore, velocity, Mathf.Clamp(Mathf.Pow(load.volume, 1f / 3f) * 0.35f, 0.08f, 0.6f), true);
        }

        /// <summary>Dirt falling off something (a wall that caved in): starts at `from` with `velocity`.</summary>
        public static void Fall(Vector3 from, MaterialLoad load, Vector3 velocity, float spread = 0.25f)
        {
            if (load.IsEmpty) return;
            Instance.Spawn(from, load, null, velocity, spread);
        }

        /// <summary>A purely visual bit of dirt (kicked up, sliding down a face). Carries no material.</summary>
        public static void Spray(Vector3 at, Vector3 velocity, int cat = 0, float size = 0.06f)
        {
            var me = Instance;
            if (me.count >= SprayCap || me.spraysThisFrame > 90) return;
            me.spraysThisFrame++;
            at = OnTop(at, size);
            me.g[me.count++] = new Grain
            {
                p = at, born = at, v = velocity, rot = Random.rotation, spinAxis = Random.onUnitSphere, spin = Random.Range(200f, 700f),
                r = size, mu = 0.8f, bounce = 0.15f, settleTime = 0.05f, visual = true, cat = (byte)cat,
            };
        }

        void Spawn(Vector3 from, MaterialLoad load, Transform ignore, Vector3 vel, float spread, bool visual = false, float grainR = 0f)
        {
            Traits(load, out float gv, out float mu, out float bounce, out float settle, out byte cat, out bool clod);
            if (grainR > 0f) gv = Mathf.Max(1e-5f, 4.18879f * grainR * grainR * grainR); // (a ball of that size)
            int n = Mathf.Clamp(Mathf.CeilToInt(load.volume / gv), 1, MaxPerPour);
            if (visual && count + n > MaxGrains - 200) return; // busy: skip the show
            if (count + n > MaxGrains)
            {
                // too much in the air already: this bit lands straight away (old behaviour)
                MaterialTransfer.PourInstant(from, load, ignore);
                return;
            }
            var each = load.Scaled(1f / n);
            float r = RadiusOf(each.volume);
            from = OnTop(from, r);
            for (int i = 0; i < n; i++)
            {
                Vector2 d = Random.insideUnitCircle * spread;
                Vector3 at = from + new Vector3(d.x, Random.Range(-0.08f, 0.08f), d.y);
                g[count++] = new Grain
                {
                    p = at, born = at,
                    v = vel + new Vector3(Random.Range(-0.35f, 0.35f), Random.Range(-0.6f, 0f), Random.Range(-0.35f, 0.35f)),
                    rot = Random.rotation, spinAxis = Random.onUnitSphere, spin = Random.Range(60f, 400f),
                    r = r * Random.Range(0.85f, 1.15f), mu = mu, bounce = bounce, settleTime = settle,
                    load = each, ignore = ignore, cat = PickCategory(load), clod = clod && each.volume > 0.006f && !visual, visual = visual,
                };
            }
        }

        // ------------------------------------------------------------------ simulation

        void Update() { long t0 = Core.LagParts.T(); UpdateCore(); Core.LagParts.ClodMs += Core.LagParts.Since(t0); }
        void UpdateCore()
        {
            spraysThisFrame = 0;
            float dt = Time.deltaTime;
            if (dt > 0f)
            {
                // two half steps when the frame is long: fast clods shouldn't skip through a thin truck side
                int sub = dt > MaxStepDt ? 2 : 1;
                // (the clods push each other apart once a frame: a slow frame bumping them twice made the next one slower still)
                for (int s = 0; s < sub; s++) { bumpThisStep = s == sub - 1; Step(Mathf.Min(dt / sub, MaxStepDt)); }
                bumpThisStep = true;
            }
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            Draw();
            DrawMs += (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        }

        static float testClock;

        /// <summary>Tests: run the clods `dt` on (and move the clock the blades are timed by), without waiting for a frame.</summary>
        public static void Tick(float dt)
        {
            testClock += dt;
            if (inst == null) return;
            Physics.SyncTransforms();
            inst.Step(dt);
        }

        /// <summary>Run the simulation until everything has landed (used by tests and SettleNow).</summary>
        public static void FastForward(float maxSeconds = 30f)
        {
            if (inst == null || inst.count == 0) return;
            Physics.SyncTransforms();
            for (float t = 0f; t < maxSeconds && inst.count > 0; t += 1f / 60f) inst.Step(1f / 60f);
        }

        /// <summary>Time spent moving clods (for the frame-rate readout).</summary>
        public static double StepMs, PushersMs, CollideMs, DrawMs, SinkMs, CastMs;
        /// <summary>(tests) false: a sinking clod puts a sliver of its dirt down every frame (the way before).</summary>
        public static bool SinkInParts = System.Environment.GetEnvironmentVariable("OLD_SINK") != "1";

        void Step(float dt)
        {
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            try { DigSite.BeginGather(); StepCore(dt); }
            finally { DigSite.EndGather(); StepMs += (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency; }
        }

        int stepNo;
        bool bumpThisStep = true;
        DigSite lastSite; static uint testIds;
        /// <summary>(tests) false: every clod over 0.3 m/s looks for machines every step, and asks every piece of ground whose it is, as before.</summary>
        public static bool QuickStep = true;

        /// <summary>(Dec 8 2026, "i still drop to 20 fps when digging or dozing solo") false: each clod looks for machines on its own in the
        /// step, one after another (the old way: 1800 looks a frame behind a dozer's blade, 4.4 ms). True: all of a step's looks are made
        /// first, together over the cores, then used one by one exactly as before.</summary>
        public static bool BatchCasts = true;
        Unity.Collections.NativeArray<RaycastCommand> castCmds; Unity.Collections.NativeArray<RaycastHit> castRes;
        const int CastHits = 8;

        void BatchLooks(float dt, Vector3 grav)
        {
            if (!castCmds.IsCreated) { castCmds = new Unity.Collections.NativeArray<RaycastCommand>(MaxGrains, Unity.Collections.Allocator.Persistent); castRes = new Unity.Collections.NativeArray<RaycastHit>(MaxGrains * CastHits, Unity.Collections.Allocator.Persistent); }
            var qp = new QueryParameters(~0, false, QueryTriggerInteraction.Collide, false);
            int nc = 0;
            for (int i = 0; i < count && nc < MaxGrains; i++)
            {
                ref Grain q = ref g[i];
                q.castStep = stepNo; q.castK = 0;
                if (q.sinkT > 0f || q.visual) continue;
                // (as the step will have it: gravity and the air's drag on it first)
                Vector3 v = (q.v + grav) * (1f - 0.05f * dt);
                if (!((QuickStep ? v.sqrMagnitude * dt * dt * 9f > q.r * q.r : v.sqrMagnitude > 0.09f) || ((i + stepNo) % 3) == 0)) continue;
                Vector3 d = v * dt; float len = d.magnitude;
                if (len <= 1e-5f) continue;
                castCmds[nc] = new RaycastCommand(q.p, d / len, qp, len + q.r);
                q.castK = ++nc;
            }
            if (nc > 0) RaycastCommand.ScheduleBatch(castCmds.GetSubArray(0, nc), castRes.GetSubArray(0, nc * CastHits), 32, CastHits).Complete();
        }

        /// <summary>(Dec 9 2026, "big dozer pushes") true: a clod's dirt height and slope in one look (DigSite.SurfaceYN), its machines' looks ended
        /// without asking Unity for each empty one's collider, and a clod lying still isn't turned by nothing. false: as before (OLD_CLODS=1).</summary>
        public static bool QuickSurf = System.Environment.GetEnvironmentVariable("OLD_CLODS") != "1";

        void StepCore(float dt)
        {
            BumpFinish(); // (the bumping worked out on another core since the last step)
            stepNo++;
            Vector3 grav = Physics.gravity * dt;
            RefreshReceivers();
            if (BatchCasts) { long c0 = System.Diagnostics.Stopwatch.GetTimestamp(); BatchLooks(dt, grav); CastMs += (System.Diagnostics.Stopwatch.GetTimestamp() - c0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency; }
            for (int i = 0; i < count; i++)
            {
                ref Grain q = ref g[i];
                // (the ground the last clod was on, nearly always: asking every piece of ground in turn for each of 3000 clods adds up)
                var site = QuickStep && lastSite != null && lastSite.Contains(q.p) ? lastSite : (lastSite = DigSite.At(q.p));
                q.age += dt;
                q.shoved += dt;
                if (q.sinkT > 0f)
                {
                    long sk0 = System.Diagnostics.Stopwatch.GetTimestamp();
                    bool sank = Sink(ref q, site, dt);
                    SinkMs += (System.Diagnostics.Stopwatch.GetTimestamp() - sk0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                    if (sank) { g[i] = g[--count]; i--; }
                    continue;
                }
                // a clod that's come off the blade (tumbled off its end, down a side hill) is just a clod again: it
                // grips where it lands and settles, instead of skating on as if the blade still had it
                if (q.pushed && q.shoved > 0.5f && (stepNo & 7) == (i & 7) && !InBladeHeap(q.p)) q.pushed = false;
                bool held = q.pushed && q.shoved < 0.3f; // being pushed along by a blade: don't settle it yet
                q.v += grav;
                q.v *= 1f - 0.05f * dt; // air drag
                Vector3 np = q.p + q.v * dt;
                bool gone = false, onSomething = false;
                q.how = 0; if (q.tid == 0) q.tid = ++testIds;

                // ---- machines, buildings, rocks, truck beds, hoppers...
                // (a slow clod looks for machines every third step: it moves far less than its own size meanwhile)
                // (Dec 4 2026, "still dropping to 24fps when dozing with the medium dozer") "slow" was under 0.3 m/s: every clod a blade pushes
                // goes faster than that, so all 3000 of a big heap looked for machines every step. It's by how far it goes against its own
                // size now: a third of it in a step or more looks every step, the rest every third (it looks its own size further than it goes)
                RaycastHit h; IMaterialReceiver rec; bool batched = BatchCasts && q.castStep == stepNo; // (looked for already this step, with the others: a clod made in the step looks now)
                if (batched ? q.castK > 0 : !q.visual && ((QuickStep ? q.v.sqrMagnitude * dt * dt * 9f > q.r * q.r : q.v.sqrMagnitude > 0.09f) || ((i + stepNo) % 3) == 0))
                {
                    Vector3 d = np - q.p;
                    float len = d.magnitude;
                    if (len > 1e-5f && (batched ? CastLooked(ref q, q.castK - 1, out h, out rec) : Cast(ref q, d / len, len + q.r, out h, out rec)))
                    {
                        if (rec != null && TryGive(rec, ref q)) gone = true;
                        else
                        {
                            onSomething = true; q.how |= 2;
                            Vector3 n = h.normal;
                            float vn = Vector3.Dot(q.v, n);
                            if (vn < 0f)
                            {
                                if (h.rigidbody != null && !h.rigidbody.isKinematic)
                                    h.rigidbody.AddForceAtPosition(n * (vn * (1f + q.bounce) * q.load.volume * 1600f), h.point, ForceMode.Impulse);
                                q.v -= (1f + q.bounce) * vn * n;
                            }
                            Friction(ref q, n, dt);
                            np = h.point + n * (q.r * 1.02f);
                            // a clod that has stopped on something that isn't a receiver: on a slope it slides off,
                            // flat ground outside the dig site makes a pile, anything else it eventually tips off
                            if (q.v.sqrMagnitude < 0.25f) q.bodyRest += dt; else q.bodyRest = 0f;
                            bool staticGround = h.rigidbody == null && n.y > 0.75f && (site == null || !site.Contains(h.point));
                            // (Nov 28 2026, "there is this big old blob when pushing with the dozer") a clod only for show (a friend's blade's cut: the dirt
                            // itself comes from their game as ground) makes no dirt: it made a real pile, sent to everyone, fed by every cut after
                            if (staticGround && q.bodyRest > 0.15f) { if (!q.visual) DigSite.DropAt(h.point, q.load); gone = true; }
                            else if (q.bodyRest > (q.pushed ? 0.3f : 1.2f))
                            {
                                if (q.pushed && h.rigidbody != null && FrontOfBlade(np, out Vector3 front)) { q.p = front; q.v = Vector3.zero; q.bodyRest = 0f; np = front; }
                                else { DropBelow(np, ref q); gone = true; }
                            }
                        }
                    }
                }
                if (!gone)
                {
                    q.p = np;
                    // ---- the dirt field
                    if (site != null && site.Contains(q.p) && !(q.lip && Time.time - q.rideT < 0.15f)) // (on a lip: the steel holds it)
                    {
                        Vector3 qn = default; float s = QuickSurf ? site.SurfaceYN(q.p, out qn) : site.SurfaceY(q.p);
                        float sink = q.r * 0.55f; // clods settle into the dirt a little
                        if (q.p.y - sink < s)
                        {
                            Vector3 n = QuickSurf ? qn : site.SurfaceNormal(q.p);
                            float lift = s + sink - q.p.y;
                            // (a bit of show dirt that ended up buried, under a heap dumped on it: it's gone, it doesn't
                            // shoot up out of the ground. A real clod lying still that a bucketful lands on is buried too: it
                            // becomes part of the ground there, it doesn't pop up on top of the new heap)
                            bool buried = lift > Mathf.Max(0.3f, q.r * 3f);
                            if (buried && q.visual) { g[i] = g[--count]; i--; continue; }
                            if (buried && ((q.age > 0.5f && q.v.sqrMagnitude < 1f) || lift > Mathf.Max(0.6f, q.r * 5f))) { q.p.y = s; Land(site, ref q); gone = true; } // (or swallowed deep by a wall slumping in)
                            if (!gone && lift > MaxLift && !q.visual) { MaxLift = lift; MaxLiftWhat = Describe(q); }
                            if (buried) q.v = Vector3.zero;
                            if (!gone) {
                            q.p.y = s + sink;
                            float vn = Vector3.Dot(q.v, n);
                            if (vn < 0f && Thud && !held && !q.pushed && -vn > 3.2f)
                            {
                                // dropped from high up: it goes into the dirt where it hits (a puff of crumbs flies off)
                                if (!q.visual) { FPSBase.World.Sfx.Thud(q.p, -vn, q.r); FPSBase.World.DigDust.Land(q.p, -vn, q.r, q.cat); }
                                if (Random.value < 0.35f) Spray(q.p, n * Random.Range(0.6f, 1.4f) + Random.insideUnitSphere * 0.7f, q.cat, q.r * 0.4f);
                                if (SmoothLanding) BeginSink(ref q, 0.12f); // (a splat: quickly into the dirt)
                                else { if (!q.visual) Land(site, ref q); gone = true; }
                            }
                            else if (vn < 0f)
                            {
                                if (q.clod && !q.visual && -vn > 4.5f && count < MaxGrains - 4) { FPSBase.World.Sfx.Thud(q.p, -vn, q.r); FPSBase.World.DigDust.Land(q.p, -vn, q.r, q.cat); Break(i, n); }
                                else q.v -= (1f + q.bounce) * vn * n;
                                if (-vn > 2.5f && Random.value < 0.25f) Spray(q.p, Vector3.Reflect(q.v, n) * 0.4f + Random.insideUnitSphere * 0.8f, q.cat, q.r * 0.4f);
                                if (Thud && !held)
                                {
                                    // (a lump of dirt doesn't skate (nor one that's just come off a blade: only the ones the face has hold of): the hit takes most of its speed across the ground too)
                                    Vector3 vnn = Vector3.Dot(q.v, n) * n;
                                    q.v = vnn + (q.v - vnn) * Mathf.Clamp01(1f - -vn * 0.4f);
                                }
                            }
                            if (!gone) {
                            Friction(ref q, n, dt, held ? 1f : 1.6f); // (a clod the blade isn't shoving digs into the dirt it rolls on)
                            onSomething = true; q.how |= 1;
                            q.groundT += dt;
                            if (q.v.sqrMagnitude < (Thud ? 0.09f : 0.04f)) q.rest += dt; else q.rest = 0f;
                            // (and it doesn't roll about for long: a moment on the dirt and it's part of it)
                            if (!held && q.sinkT <= 0f && (q.rest > q.settleTime || q.age > 10f || (Thud && !q.pushed && q.groundT > 0.8f)))
                            {
                                // (not right in front of a working blade: it would only be cut up again next step)
                                if (SmoothLanding) { if (!q.pushed || !NearBladeFace(q.p)) BeginSink(ref q, 0.35f); }
                                else { if (!q.visual) Land(site, ref q); gone = true; }
                            }
                            }
                            } // (not buried)
                        }
                    }
                    else if (q.p.y < -60f) gone = true;
                    else if (q.visual && q.age > 3f && !held) gone = true;
                    // resting on other clods in a heap: it joins the ground where it sits (the heap settles)
                    if (!gone && q.onClod && !held && q.pushed && site != null && site.Contains(q.p))
                    {
                        if (q.v.sqrMagnitude < 0.06f) q.rest += dt; else q.rest = 0f;
                        if (q.rest > q.settleTime + 0.25f && q.sinkT <= 0f)
                        {
                            if (SmoothLanding) { if (!NearBladeFace(q.p)) BeginSink(ref q, 0.35f); }
                            else { if (!q.visual) Land(site, ref q); gone = true; }
                        }
                    }
                    if (!gone && q.age > 14f && !held) { if (!q.visual) DropBelow(q.p, ref q); gone = true; }
                }

                if (gone)
                {
                    g[i] = g[--count];
                    i--;
                    continue;
                }
                // tumble while flying, roll while on the ground
                float sp = onSomething ? q.v.magnitude / Mathf.Max(0.03f, q.r) * Mathf.Rad2Deg : q.spin;
                if (onSomething && q.v.sqrMagnitude > 1e-4f) q.spinAxis = Vector3.Cross(Vector3.up, q.v).normalized;
                float turn = sp * dt;
                if (!QuickSurf || turn > 0.02f || turn < -0.02f) q.rot = Quaternion.AngleAxis(turn, q.spinAxis) * q.rot;
            }
            long t1 = System.Diagnostics.Stopwatch.GetTimestamp();
            if (pushers.Count > 0 || recent.Count > 0) ApplyPushers(dt);
            long t2 = System.Diagnostics.Stopwatch.GetTimestamp();
            if (bumpThisStep && !TestNoBump) { if (BurstBump) CollideClodsBurst(); else CollideClods(); }
            for (int i = 0; i < count; i++)
            {
                // (dirt shoved along by steel goes no faster across the ground than the steel can shove it)
                if (g[i].pushed && !g[i].visual)
                {
                    float sx = g[i].v.x, sz = g[i].v.z, s2 = sx * sx + sz * sz, cap = MaxPushSpeed * 1.4f;
                    if (s2 > cap * cap) { float k = cap / Mathf.Sqrt(s2); g[i].v.x = sx * k; g[i].v.z = sz * k; }
                }
                if (g[i].v.y > MaxUp) { MaxUp = g[i].v.y; MaxUpWhat = Describe(g[i]); }
                if (!g[i].visual) { float side = new Vector2(g[i].v.x, g[i].v.z).magnitude; if (side > MaxSide) { MaxSide = side; MaxSideWhat = Describe(g[i]); } }
            }
            if (count > MostLive) MostLive = count;
            long t3 = System.Diagnostics.Stopwatch.GetTimestamp();
            double f = 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            PushersMs += (t2 - t1) * f; CollideMs += (t3 - t2) * f;
        }

        /// <summary>A point under the dirt field's surface moved up onto it (dirt doesn't start inside the ground).</summary>
        static Vector3 OnTop(Vector3 p, float r)
        {
            var site = DigSite.At(p);
            if (site == null || !site.Contains(p)) return p;
            float s = site.SurfaceY(p) + r;
            if (p.y < s) p.y = s;
            return p;
        }

        /// <summary>
        /// Up to `volume` m^3 of the real clods a blade is pushing within `radius` of `center` (across the ground),
        /// taken out of the air: a grader's moldboard spreads them into the low spots it passes over.
        /// </summary>
        public static MaterialLoad TakePushed(Vector3 center, float radius, float volume)
        {
            var got = new MaterialLoad();
            if (inst == null || volume <= 0f) return got;
            var me = inst;
            float r2 = radius * radius;
            for (int i = me.count - 1; i >= 0 && got.volume < volume; i--)
            {
                ref Grain q = ref me.g[i];
                if (q.visual || !q.pushed) continue;
                float dx = q.p.x - center.x, dz = q.p.z - center.z;
                if (dx * dx + dz * dz > r2) continue;
                got.Add(q.load);
                me.g[i] = me.g[--me.count];
            }
            return got;
        }

        /// <summary>For the tests: the fastest a clod went up, the furthest one was lifted out of the ground in a step, most at once.</summary>
        public static float MaxUp, MaxLift; public static string MaxUpWhat = "", MaxLiftWhat = ""; public static int MostLive;
        /// <summary>For the tests: the furthest across the ground a clod ended up from where it was poured (m).</summary>
        public static float MaxRoll;
        /// <summary>The fastest a blade or bucket face shoves its clods along (m/s): about the most a machine's steel moves.</summary>
        public const float MaxPushSpeed = 4f;

        /// <summary>(tests) the fastest a clod has moved across the ground (m/s), and which.</summary>
        public static float MaxSide; public static string MaxSideWhat = "";
        public static void ResetStats() { MaxUp = MaxLift = MaxRoll = MaxSide = 0f; MaxUpWhat = MaxLiftWhat = MaxSideWhat = ""; MostLive = 0; }

        /// <summary>
        /// Dirt lands like dirt (off only for the tests' comparison): a clod that hits the ground hard (dropped from
        /// half a metre or more) thuds into it right where it hits instead of bouncing and rolling off; a softer
        /// landing still loses most of its sideways speed in the hit, and nothing rolls about on the dirt for long.
        /// </summary>
        public static bool Thud = true;
        static string Describe(in Grain q) => $"{(q.visual ? "show " : "")}{(q.pushed ? "pushed " : "")}{(q.clod ? "clod " : "grain ")}r {q.r:0.00} age {q.age:0.00} at {q.p}, started at {q.born}, going {q.v}";

        /// <summary>Coulomb-style friction: gravity along a slope steeper than atan(mu) keeps it sliding, gentler slopes stop it.</summary>
        static void Friction(ref Grain q, Vector3 n, float dt, float grip = 1f)
        {
            Vector3 vn = Vector3.Dot(q.v, n) * n;
            Vector3 vt = q.v - vn;
            float sp = vt.magnitude;
            float dec = q.mu * grip * 9.81f * Mathf.Max(0.3f, n.y) * dt * 1.15f;
            // nearly stopped, it holds on a slope a third steeper than it slides on (a lump of dirt digs in: it
            // doesn't creep off down a side hill)
            float tanSlope = Mathf.Sqrt(Mathf.Max(0f, 1f - n.y * n.y)) / Mathf.Max(0.05f, n.y);
            if (sp < 0.35f && tanSlope < q.mu * 1.35f) vt = Vector3.zero;
            else vt = sp <= dec ? Vector3.zero : vt * (1f - dec / sp);
            q.v = vt + (Vector3.Dot(vn, n) > 0f ? vn : Vector3.zero);
        }

        /// <summary>A hard landing breaks a lump into a few smaller ones that scatter.</summary>
        void Break(int i, Vector3 n)
        {
            var q = g[i];
            int parts = Random.Range(2, 4);
            var each = q.load.Scaled(1f / parts);
            float r = RadiusOf(each.volume);
            Vector3 bounceV = Vector3.Reflect(q.v, n) * 0.25f;
            for (int k = 0; k < parts; k++)
            {
                var c = q;
                c.load = each; c.r = r; c.clod = false;
                c.v = bounceV + Vector3.ProjectOnPlane(Random.insideUnitSphere, n) * 1.6f + n * Random.Range(0.3f, 1.2f);
                c.rot = Random.rotation; c.spinAxis = Random.onUnitSphere;
                if (k > 0) c.id = 0; // (a new clod: a number of its own)
                if (k > 0) c.castStep = 0; // (and it looks for machines itself: the batched look was the whole lump's, from before it broke)
                if (k == 0) g[i] = c; else g[count++] = c;
            }
        }

        bool Cast(ref Grain q, Vector3 dir, float dist, out RaycastHit best, out IMaterialReceiver receiver)
        {
            int n = Physics.RaycastNonAlloc(q.p, dir, hits, dist, ~0, QueryTriggerInteraction.Collide);
            return Pick(ref q, n, out best, out receiver);
        }

        /// <summary>The same as Cast, from what the batched look found (BatchLooks).</summary>
        bool CastLooked(ref Grain q, int k, out RaycastHit best, out IMaterialReceiver receiver)
        {
            int n = 0;
#pragma warning disable 618, 612
            for (int j = 0; j < CastHits; j++) { var h = castRes[k * CastHits + j]; if (QuickSurf ? h.colliderInstanceID == 0 : h.collider == null) break; hits[n++] = h; }
#pragma warning restore 618, 612
            return Pick(ref q, n, out best, out receiver);
        }

        bool Pick(ref Grain q, int n, out RaycastHit best, out IMaterialReceiver receiver)
        {
            best = default; receiver = null;
            float bd = float.MaxValue; bool found = false;
            for (int k = 0; k < n; k++)
            {
                var h = hits[k];
                if (h.distance >= bd || h.distance <= 0f) continue;
                var c = h.collider;
                if (DigSite.IsSiteCollider(c)) continue;
                if (q.ignore != null && q.age < 1.5f && c.transform.IsChildOf(q.ignore)) continue;
                IMaterialReceiver rec = null;
                if (c.isTrigger)
                {
                    rec = c.GetComponentInParent<IMaterialReceiver>();
                    if (rec == null || !rec.AcceptsAt(h.point) || rec.FreeSpace <= 1e-4f) continue;
                }
                bd = h.distance; best = h; found = true; receiver = rec;
            }
            if (found && receiver == null) receiver = ReceiverAt(best.point);
            return found;
        }

        /// <summary>A receiver (truck bed, hopper, yard bay, pile) whose catch area contains `p`, with room left.</summary>
        // (Dec 8 2026) where the receivers are, this step: a clod on a dozer's blade or the dirt with none near asks the physics nothing
        // (390 looks round a point a frame behind a blade, 2.1 ms). FixedOnly: false = look round every point as before
        public static bool ReceiversNear = true;
        readonly List<Bounds> recvBounds = new();
        readonly List<Component> recvFixed = new(); readonly Dictionary<Component, Collider[]> recvCols = new();
        float recvListAt = -1f;
        void RefreshReceivers()
        {
            recvBounds.Clear();
            if (!ReceiversNear) return;
            if (Time.time - recvListAt > 0.25f || Time.time < recvListAt)
            {
                recvListAt = Time.time; recvFixed.Clear();
                foreach (var c in Object.FindObjectsByType<DirtPile>(FindObjectsSortMode.None)) recvFixed.Add(c);
                foreach (var c in Object.FindObjectsByType<WashPlant>(FindObjectsSortMode.None)) recvFixed.Add(c);
                foreach (var c in Object.FindObjectsByType<AggregateYard>(FindObjectsSortMode.None)) recvFixed.Add(c);
                foreach (var v in Vehicles.VehicleBase.All) if (v is IMaterialReceiver && v != null) recvFixed.Add(v);
                if (recvCols.Count > 64) recvCols.Clear();
            }
            foreach (var c in recvFixed)
            {
                if (c == null) continue;
                if (!recvCols.TryGetValue(c, out var cols) || cols == null) recvCols[c] = cols = c.GetComponentsInChildren<Collider>(true);
                bool any = false; Bounds b = default;
                foreach (var k in cols) { if (k == null || !k.enabled || !k.gameObject.activeInHierarchy) continue; if (!any) { b = k.bounds; any = true; } else b.Encapsulate(k.bounds); }
                if (any) { b.Expand(1f); recvBounds.Add(b); }
            }
        }
        bool NearReceiver(Vector3 p)
        {
            if (!ReceiversNear) return true;
            for (int k = 0; k < recvBounds.Count; k++) if (recvBounds[k].Contains(p)) return true;
            return false;
        }

        IMaterialReceiver ReceiverAt(Vector3 p, bool fixedOnly = false)
        {
            if (!NearReceiver(p)) return null;
            int n = Physics.OverlapSphereNonAlloc(p, 0.35f, overlaps, ~0, QueryTriggerInteraction.Collide);
            for (int k = 0; k < n; k++)
            {
                if (fixedOnly && overlaps[k].attachedRigidbody != null) continue;
                var rec = overlaps[k].GetComponentInParent<IMaterialReceiver>();
                if (rec != null && rec.AcceptsAt(p) && rec.FreeSpace > 1e-4f) return rec;
            }
            return null;
        }

        /// <summary>Give the clod to a receiver. False if it only took part (or none) of it.</summary>
        static bool TryGive(IMaterialReceiver rec, ref Grain q)
        {
            float room = rec.FreeSpace;
            if (room <= 1e-4f) return false;
            ClumpContainer.Catching(q.p)?.Arrive(q.p, q.v, q.r, q.cat);
            if (!q.visual) FPSBase.World.DigDust.Land(q.p, -q.v.y, q.r, q.cat); // (dust where it lands in the box)
            if (room >= q.load.volume) { rec.Receive(q.load); return true; }
            rec.Receive(q.load.Take(room));
            q.r = RadiusOf(q.load.volume);
            return q.load.IsEmpty;
        }

        /// <summary>Is `p` just in front of (or at) a blade face working this step?</summary>
        bool NearBladeFace(Vector3 p)
        {
            foreach (var b in pushers)
            {
                Vector3 rel = p - b.edge;
                if (rel.y > b.height + 1f) continue;
                float lon = Vector3.Dot(rel, b.fwd), lat = Vector3.Dot(rel, b.right);
                if (lon > -0.3f && lon < 0.6f && Mathf.Abs(lat) < b.halfW + 0.2f) return true;
            }
            return false;
        }

        /// <summary>
        /// One step of a clod settling into the ground: it sinks and shrinks, and its dirt goes into the ground under
        /// it a little at a time (the ground comes up as the clod goes down). True when it's all in.
        /// </summary>
        bool Sink(ref Grain q, DigSite site, float dt)
        {
            float t0 = q.sinkT;
            q.sinkT = Mathf.Min(q.sinkFor, q.sinkT + dt);
            float f = q.sinkT / q.sinkFor;
            if (site != null && site.Contains(q.p))
            {
                // what should be in the ground by now; it goes down in bits of at least a litre's tenth (a sliver
                // smaller than that counts as no dirt at all and was lost: a dribble of small grains went nowhere),
                // and the last step puts down everything that's left
                bool last = q.sinkT >= q.sinkFor;
                float due = q.load.volume - q.sinkVol * (1f - f);
                // (Dec 8 2026, "optimize the code for digging etc to stop lag when dirt is moving") a sliver every frame was each time
                // spread over the clod's whole footprint, 30-40 squares: two or three hundred clods sinking at once in front of a dozer was
                // 3-7 ms of a slow frame. Now a quarter of it at a time (the clod is shrinking into the ground meanwhile: it still hides it)
                if (!q.visual && !q.load.IsEmpty && (last || due >= (SinkInParts ? Mathf.Max(1e-4f, q.sinkVol * 0.25f) : 1e-4f)))
                {
                    bool all = last || q.load.volume - due < 1e-4f;
                    var part = all ? q.load : q.load.Take(due);
                    if (all) q.load = default;
                    if (part.volume > BiggestLandStep) BiggestLandStep = part.volume;
                    // (a bay or a hopper sitting on the dirt takes it; the bucket or bed it's just come out of, still
                    // right over it while it sinks, doesn't: that sent a dribble straight back in, over and over)
                    var rec = ReceiverAt(q.p, true);
                    if (rec != null && rec.FreeSpace >= part.volume) rec.Receive(part);
                    else site.Land(q.p, part, SinkSpread ? Mathf.Pow(q.sinkVol, 1f / 3f) * 0.9f : 0f);
                }
                // down into the ground as it goes in (the ground rising round it does most of the hiding)
                q.p.y = site.SurfaceY(q.p) + q.sinkR * Mathf.Lerp(0.55f, -0.6f, f);
            }
            else if (!q.visual && !q.load.IsEmpty) { DropBelow(q.p, ref q); q.load = default; return true; }
            q.r = q.sinkR * Mathf.Lerp(1f, 0.45f, f);
            if (q.sinkT < q.sinkFor) return false;
            if (!q.visual && !q.load.IsEmpty && site != null) site.Land(q.p, q.load);
            Sank++;
            return true;
        }

        void Land(DigSite site, ref Grain q)
        {
            float roll = new Vector2(q.p.x - q.born.x, q.p.z - q.born.z).magnitude;
            if (!q.pushed && q.born != Vector3.zero && roll > MaxRoll) MaxRoll = roll;
            if (q.load.volume > BiggestLandStep) BiggestLandStep = q.load.volume;
            var rec = ReceiverAt(q.p); // e.g. the sand & gravel yard's bay sits on the dirt field
            if (rec != null && TryGive(rec, ref q)) return;
            site.Land(q.p, q.load);
        }

        void DropBelow(Vector3 p, ref Grain q)
        {
            if (q.load.IsEmpty || q.visual) return; // (only for show: no dirt in it)
            MaterialTransfer.FindReceiverBelow(p, q.ignore, out Vector3 ground);
            var site = DigSite.At(p);
            if (site != null && site.Contains(p)) ground = new Vector3(p.x, site.SurfaceY(p), p.z);
            DigSite.DropAt(ground, q.load);
        }

        // ------------------------------------------------------------------ drawing

        static Mesh mesh;
        static Material[] mats;
        readonly List<Matrix4x4>[] lists = { new(), new(), new(), new() };
        static readonly Matrix4x4[] batch = new Matrix4x4[1023];

        /// <summary>(tests) false: each clod is drawn right where the step left it, as before.</summary>
        public static bool SmoothDraw = true;

        /// <summary>
        /// (Dec 4 2026, "the dozer clods kinda of viberate in front of the bucket instead of flowing like a wave of water") where a clod is drawn:
        /// carried on at its own speed, and eased toward where the step put it. In a heap the clods are pushed apart from each other every
        /// frame, a few centimetres one way and back the next (each one's place, seen against the blade, changed its step by 65 mm a frame and
        /// turned up and down in 40 frames in a hundred) while they all rolled along smoothly: the heap looked to buzz. Its speed doesn't buzz,
        /// so it's drawn going with that, and the push-apart only shows as it builds up. Far from where it is (thrown, or put somewhere new): there.
        /// </summary>
        static Vector3 DrawnAt(ref Grain q, float dt)
        {
            if (!SmoothDraw || dt <= 0f) { q.dp = q.p; q.dpOn = true; return q.p; }
            if (!q.dpOn || (q.dp - q.p).sqrMagnitude > 0.09f || q.sinkT > 0f) { q.dp = q.p; q.dpOn = true; return q.p; }
            Vector3 d = q.dp + q.v * dt;
            d = Vector3.Lerp(d, q.p, 1f - Mathf.Exp(-dt / 0.07f));
            // (never more than a third of its size off: it stays where it's resting on things)
            Vector3 off = Vector3.ClampMagnitude(d - q.p, q.r * 0.35f);
            q.dp = q.p + off;
            return q.dp;
        }

        void Draw()
        {
            if (count == 0 && nfriends.Count == 0) return;
            foreach (var l in lists) l.Clear();
            NetDrawGhosts(); // (a friend's clods, as they have them)
            float ddt = Time.deltaTime;
            float k = DrawSize;
            for (int i = 0; i < count; i++)
            {
                ref Grain q = ref g[i];
                float dr = q.r * k;
                Vector3 sc = new Vector3(dr * 1.1f, dr * 0.85f, dr);
                lists[q.cat].Add(Matrix4x4.TRS(DrawnAt(ref q, ddt), q.rot, sc));
            }
            var bounds = new Bounds(Vector3.zero, Vector3.one * 4000f);
            for (int c = 0; c < lists.Length; c++) DrawInstanced(c, lists[c], bounds, true);
        }

        /// <summary>Draw clods of one material category (0 dirt, 1 sand, 2 clay, 3 gravel). Shared with buckets, beds and heaps.</summary>
        /// <summary>For the frame-time experiments: clods cast no shadows.</summary>
        public static bool TestNoShadows;

        public static void DrawInstanced(int cat, List<Matrix4x4> list, Bounds bounds, bool shadows)
        {
            if (list.Count == 0) return;
            if (mesh == null) mesh = BuildMesh();
            if (mats == null) BuildMaterials();
            if (mats[cat] == null) return;
            if (TestNoShadows) shadows = false;
            var rp = new RenderParams(mats[cat]) { shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off, receiveShadows = true, worldBounds = bounds };
            for (int s = 0; s < list.Count; s += batch.Length)
            {
                int n = Mathf.Min(batch.Length, list.Count - s);
                list.CopyTo(s, batch, 0, n);
                Graphics.RenderMeshInstanced(rp, mesh, 0, batch, n);
            }
        }

        /// <summary>
        /// (Dec 9 2026, "make sure the clods are accurate to the dirt removed i often see when clods settle the dirt mound grows to be huge")
        /// How much bigger than its radius a clod is drawn, so the lump you see holds as much as the dirt it carries. A clod's radius is that of
        /// a ball of its dirt, but the lump drawn at that radius (a jittered icosahedron, squashed to 0.85 high) was only 62% of the ball: and
        /// lying on the dirt, sunk a little into it, a heap of them showed about half the dirt in it, so when it settled the ground came up
        /// nearly twice the heap. Only the drawing: the clods move, collide and land as before. (tests: TRUE_CLOD_SIZE=0, as before)
        /// </summary>
        public static float DrawSize
        {
            get
            {
                if (!TrueSizeDraw) return 1f;
                if (mesh == null) mesh = BuildMesh();
                return meshVolume > 1e-4f ? Mathf.Pow(4f / 3f * Mathf.PI / (meshVolume * 1.1f * 0.85f), 1f / 3f) : 1f; // (about 1.175)
            }
        }
        static float meshVolume;
        /// <summary>(tests) false: clods drawn at their radius, about 62% of their dirt (the way before).</summary>
        public static bool TrueSizeDraw = System.Environment.GetEnvironmentVariable("TRUE_CLOD_SIZE") != "0";

        /// <summary>The clods' lumpy mesh (unit radius), for the grains to be drawn with.</summary>
        public static Mesh ClodMesh => mesh != null ? mesh : (mesh = BuildMesh());
        /// <summary>The clods' material for a category (0 dirt, 1 sand, 2 clay, 3 gravel), for the grains to be drawn with.</summary>
        public static Material ClodMaterial(int cat) { if (mats == null) BuildMaterials(); return mats[Mathf.Clamp(cat, 0, 3)]; }

        /// <summary>A material category for one clod, picked at random by the load's make-up.</summary>
        public static byte PickCategory(in MaterialLoad l)
        {
            if (l.IsEmpty) return 0;
            float r = Random.value * l.volume;
            if ((r -= l.clay) < 0f) return 2;
            if ((r -= l.sand) < 0f) return 1;
            if ((r -= l.gravel) < 0f) return 3;
            return 0;
        }

        static void BuildMaterials()
        {
            mats = new Material[4];
            var site = DigSite.Instance;
            int[] src = { 2, 8, 9, 10 }; // looseA, sand, clay, gravel in the site's surface material list
            for (int c = 0; c < 4; c++)
            {
                Material m = null;
                if (site != null && site.surfaceMaterials != null && site.surfaceMaterials.Length > src[c]) m = site.surfaceMaterials[src[c]];
                if (m == null && site != null) m = site.pileMaterial;
                if (m == null)
                {
                    var sh = Shader.Find("HDRP/Lit") ?? Shader.Find("Standard");
                    m = new Material(sh) { color = new Color(0.5f, 0.32f, 0.18f) };
                }
                mats[c] = new Material(m) { name = m.name + " (grains)", enableInstancing = true };
            }
        }

        /// <summary>A lumpy, flat-shaded clod: a jittered octahedron-ish blob, unit radius.</summary>
        static Mesh BuildMesh()
        {
            float t = (1f + Mathf.Sqrt(5f)) / 2f;
            Vector3[] v =
            {
                new(-1, t, 0), new(1, t, 0), new(-1, -t, 0), new(1, -t, 0),
                new(0, -1, t), new(0, 1, t), new(0, -1, -t), new(0, 1, -t),
                new(t, 0, -1), new(t, 0, 1), new(-t, 0, -1), new(-t, 0, 1),
            };
            int[] f =
            {
                0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11, 1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8,
                3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9, 4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1,
            };
            var rng = new System.Random(4242);
            for (int i = 0; i < v.Length; i++) v[i] = v[i].normalized * (0.75f + (float)rng.NextDouble() * 0.45f);
            var fv = new Vector3[f.Length];
            var fi = new int[f.Length];
            for (int i = 0; i < f.Length; i++) { fv[i] = v[f[i]]; fi[i] = i; }
            var m = new Mesh { name = "DirtClod", vertices = fv, triangles = fi };
            m.RecalculateNormals(); m.RecalculateBounds();
            // (the lump's own volume, for DrawSize: the sum of the tetrahedra from its middle to each face)
            float vol = 0f;
            for (int i = 0; i < fv.Length; i += 3) vol += Vector3.Dot(fv[i], Vector3.Cross(fv[i + 1], fv[i + 2])) / 6f;
            meshVolume = Mathf.Abs(vol);
            return m;
        }
    }
}
