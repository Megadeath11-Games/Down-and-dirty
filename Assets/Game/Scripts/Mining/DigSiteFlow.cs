using System.Collections.Generic;
using UnityEngine;

namespace FPSBase.Mining
{
    /// <summary>
    /// How the dirt behaves once it's moved (second part of DigSite):
    ///  - landing clods from DirtGrains join the loose layer,
    ///  - loose dirt stands at a slope that depends on what it is (sand runs flat, clay stands steep),
    ///  - dug walls that are too steep for their soil cave in after a while and slide into the hole
    ///    (sand quickly, clay hardly at all, bedrock never),
    ///  - heavy wheels and tracks press ruts into loose dirt and squeeze it up beside them.
    /// </summary>
    public partial class DigSite
    {
        [Header("Dirt behaviour")]
        [Tooltip("Steep dug walls cave in after a while (how steep they can stand depends on the soil).")]
        public bool wallCollapse = true;
        [Tooltip("How deep wheels and tracks rut loose dirt (0 = no ruts).")]
        public float rutScale = 1f;

        struct Crumble { public int cell; public float due; }
        readonly List<Crumble> crumbles = new();
        readonly HashSet<int> crumbleSet = new();

        /// <summary>Walls waiting to cave in.</summary>
        public int PendingCollapses => crumbles.Count;
        /// <summary>m^3 of wall that has caved in so far.</summary>
        public float CollapsedVolume { get; private set; }

        /// <summary>The middle of a square, at the height of its surface.</summary>
        public Vector3 CellPos(int x, int z) => new Vector3(origin.x + x * cell, Surf(x, z), origin.z + z * cell);

        /// <summary>Up-facing normal of the dirt surface at a world X/Z.</summary>
        public Vector3 SurfaceNormal(Vector3 p)
        {
            float e = cell;
            float hx = SurfaceY(p + new Vector3(e, 0f, 0f)) - SurfaceY(p - new Vector3(e, 0f, 0f));
            float hz = SurfaceY(p + new Vector3(0f, 0f, e)) - SurfaceY(p - new Vector3(0f, 0f, e));
            return new Vector3(-hx, 2f * e, -hz).normalized;
        }

        /// <summary>A clod came to rest here: it becomes part of the loose dirt.</summary>
        public void Land(Vector3 p, MaterialLoad l) => Land(p, l, 0f);

        /// <summary>As above, spread over at least `footprint` m round it (a piece of a big clod sinking in a bit at a
        /// time goes over the whole clod's footprint: each piece into the one square under it stood up in a spike).</summary>
        readonly System.Collections.Generic.Dictionary<int, float> landed = new();
        int landedAt = -1;
        public void Land(Vector3 p, MaterialLoad l, float footprint)
        {
            if (l.IsEmpty) return;
            var rocks = l.TakeRocks();
            if (!rocks.IsEmpty) Boulder.SpawnFromLoad(p, rocks);
            if (l.IsEmpty) return;
            // (over the clod's own footprint: a big clod tipped into one 12.5 cm square stood up as a thin spike)
            float r = Mathf.Max(footprint, Mathf.Pow(l.volume, 1f / 3f) * 0.9f);
            // (counted over a patch half a metre across: clods sinking in on squares side by side each stayed under it, and piled up between them)
            int k0 = -1 - ((Mathf.RoundToInt((p.z - origin.z) / cell) >> 2) * res + (Mathf.RoundToInt((p.x - origin.x) / cell) >> 2));
            { landed.TryGetValue(k0, out float tp); landed[k0] = tp + l.volume; }
            p = RollOff(p, l.volume);
            // (Dec 7 2026, "im still getting SPIKES! you need to fix this with the dozers") inside a big heap in front of a dozer, fifty or sixty
            // clods sinking in on one spot in the same frame went into one square, 3.5 to 4.5 m of dirt in a frame: rolling off a square at a
            // time stopped short where everything round it was as high. Past a quarter of a metre there this frame, each one after spreads over
            // a disc as wide as all of them together need to lie no deeper than that
            bool spread = StackSpread && landed.TryGetValue(k0, out float tot) && tot / (16f * cellArea) > RollAfter * 0.5f;
            // (Dec 8 2026, "the dirt settles to quickly when dozing") as deep as a quarter metre, not an eighth: half the width, a heap stays a heap
            if (spread) r = Mathf.Max(r, TallHeaps ? Mathf.Min(1.8f, Mathf.Sqrt(landed[k0] / (Mathf.PI * RollAfter)) * 1.2f) : Mathf.Min(2.5f, Mathf.Sqrt(landed[k0] / (Mathf.PI * RollAfter * 0.5f)) * 1.2f));
            p = OutFromUnder(p);
            int lx = Mathf.RoundToInt((p.x - origin.x) / cell), lz = Mathf.RoundToInt((p.z - origin.z) / cell);
            if (r <= cell * 0.75f) AddLoose(lx, lz, l);
            else if (spread && gathering) Gather(p, l, r, lx, lz);
            else Deposit(p, l, r);
        }

        // (Dec 8 2026, "make sure that 55 to 60 fps is actually real and dosent hitch or stutter when digging or dozering") a heap of a
        // thousand clods in front of a dozer sinking in the same step each spread its dirt over a disc up to 5 m across, one after another:
        // 1700 squares a clod, a whole second in one frame. In a clods' step, those spread ones are gathered by 2 m patch and each patch
        // goes down once at the step's end, over the widest disc any of them asked for, round where they sank (weighted by their dirt)
        /// <summary>(tests) false: each spread clod's dirt goes down over its own disc when it sinks (the way before).</summary>
        public static bool GatherLandings = System.Environment.GetEnvironmentVariable("GATHERLAND") != "0";
        static bool gathering;
        static readonly List<DigSite> gatherSites = new();
        struct Gathered { public Vector3 at; public MaterialLoad load; public float r; }
        readonly Dictionary<int, Gathered> gathered = new();
        readonly List<int> gatheredKeys = new();
        /// <summary>The clods' step starts: spread landings wait for EndGather.</summary>
        public static void BeginGather() { gathering = GatherLandings; }
        /// <summary>The clods' step is done: each gathered patch goes into the ground.</summary>
        public static void EndGather()
        {
            gathering = false;
            for (int i = 0; i < gatherSites.Count; i++) if (gatherSites[i] != null) gatherSites[i].FlushGathered();
            gatherSites.Clear();
        }
        void Gather(Vector3 p, MaterialLoad l, float r, int lx, int lz)
        {
            int key = (lz >> 4) * (res + 16) + (lx >> 4);
            if (gathered.Count == 0 && !gatherSites.Contains(this)) gatherSites.Add(this);
            if (!gathered.TryGetValue(key, out var gg)) { gg = new Gathered(); gatheredKeys.Add(key); }
            gg.at += p * l.volume; gg.load.Add(l); gg.r = Mathf.Max(gg.r, r);
            gathered[key] = gg;
        }
        void FlushGathered()
        {
            for (int i = 0; i < gatheredKeys.Count; i++)
            {
                var gg = gathered[gatheredKeys[i]];
                if (gg.load.volume > 0f) Deposit(gg.at / gg.load.volume, gg.load, gg.r);
            }
            gathered.Clear(); gatheredKeys.Clear();
        }

        /// <summary>
        /// Lots of clods sinking in on the same spot at once (a heap of them in front of a blade, all settling the same
        /// frame) went one after another into the one square and stood it up a metre or more for a moment. Once a square
        /// has had a quarter of a metre this frame, the next one rolls on down the side, a square at a time, for as long
        /// as it would stand steeper there than that dirt holds (clay stands up, sand runs out; into a hole, not over its
        /// rim). Returns where it comes to rest.
        /// </summary>
        Vector3 RollOff(Vector3 p, float volume)
        {
            int ix = Mathf.RoundToInt((p.x - origin.x) / cell), iz = Mathf.RoundToInt((p.z - origin.z) / cell), key = iz * res + ix;
            if (landedAt != Time.frameCount) { landed.Clear(); landedAt = Time.frameCount; }
            landed.TryGetValue(key, out float before);
            landed[key] = before + volume;
            if (before / cellArea <= RollAfter) return p;
            int x0 = ix, z0 = iz;
            float add = volume / cellArea;
            for (int step = 0; step < 4 && ix > 1 && iz > 1 && ix < res - 2 && iz < res - 2; step++)
            {
                int bx = ix, bz = iz; float bs = float.MaxValue;
                for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        if (dx == 0 && dz == 0) continue;
                        float s = Surf(ix + dx, iz + dz);
                        if (dx != 0 && dz != 0) s += 0.41f * MaxStepAt(ix, iz); // (a diagonal is further away)
                        if (s < bs) { bs = s; bx = ix + dx; bz = iz + dz; }
                    }
                if (Surf(ix, iz) + Mathf.Min(add, 0.5f * MaxStepAt(ix, iz)) - bs <= MaxStepAt(ix, iz)) break;
                ix = bx; iz = bz;
            }
            p.x += (ix - x0) * cell; p.z += (iz - z0) * cell;
            return p;
        }
        /// <summary>(tests) false: a sinking heap's dirt spreads as wide as an eighth of a metre deep, up to 2.5 m round (the way before).</summary>
        public static bool TallHeaps = System.Environment.GetEnvironmentVariable("DOZER_OLD_HEAP") != "1";

        // (Dec 8 2026, "the dirt rebuilds right under my track and makes me cut all wonky") a pushing blade keeps the ground behind its edge,
        // as wide as it and as long as the machine, clear of the dirt settling out of its heap: what lands there goes in just in front of it
        struct KeepOut { public Vector2 edge, f; public float half, back; public int frame; }
        static readonly List<KeepOut> keeps = new();
        /// <summary>(tests) false: dirt settles under a pushing dozer as anywhere (the way before).</summary>
        public static bool KeepUnderBlade = System.Environment.GetEnvironmentVariable("DOZER_OLD_HEAP") != "1";
        /// <summary>(tests) dirt put in front of a blade that would have settled under its machine.</summary>
        public static int KeptOut;
        /// <summary>A blade at `edge` going `f`: keep the ground behind it (`half` either side, `back` long) clear for this frame and the next.</summary>
        public static void KeepClear(Vector3 edge, Vector3 f, float half, float back)
        {
            if (!KeepUnderBlade) return;
            for (int i = keeps.Count - 1; i >= 0; i--) if (Time.frameCount - keeps[i].frame > 2) keeps.RemoveAt(i);
            var fl = new Vector2(f.x, f.z); if (fl.sqrMagnitude < 1e-4f) return;
            keeps.Add(new KeepOut { edge = new Vector2(edge.x, edge.z), f = fl.normalized, half = half, back = back, frame = Time.frameCount });
        }
        /// <summary>How far behind a pushing blade's edge this point is (0: not behind one).</summary>
        static float Behind(float x, float z, out Vector2 f)
        {
            f = default;
            if (keeps.Count == 0) return 0f;
            int frame = Time.frameCount; // (asked once, not once a blade piece: this runs for every square a sinking clod's dirt goes over)
            for (int i = 0; i < keeps.Count; i++)
            {
                var k = keeps[i];
                if (frame - k.frame > 2) continue;
                Vector2 d = new Vector2(x, z) - k.edge;
                float along = Vector2.Dot(d, k.f), lat = Mathf.Abs(d.x * k.f.y - d.y * k.f.x);
                if (along < 0.1f && along > -k.back && lat < k.half) { f = k.f; return 0.1f - along; }
            }
            return 0f;
        }
        Vector3 OutFromUnder(Vector3 p)
        {
            if (keeps.Count == 0) return p;
            float b = Behind(p.x, p.z, out var f);
            if (b <= 0f) return p;
            KeptOut++;
            p.x += f.x * (b + 0.25f); p.z += f.y * (b + 0.25f);
            return p;
        }

        /// <summary>(tests) how deep a square fills in one frame before clods landing on it roll off down its sides (m).</summary>
        public static float RollAfter = 0.25f;
        /// <summary>(tests) false: clods landing on a spot already filled this frame go into one square (the way before).</summary>
        public static bool StackSpread = System.Environment.GetEnvironmentVariable("STACKSPREAD") != "0";

        /// <summary>Steepest step (m per cell) the loose dirt in this cell can hold: dry sand ~30°, dirt ~34°, clay ~42°.</summary>
        float MaxStepAt(int x, int z)
        {
            float l = loose[z, x];
            if (l < 0.03f) return maxStep;
            float lv = l * cellArea;
            float sf = looseSand[z, x] / lv, gf = looseGravel[z, x] / lv, cf = looseClay[z, x] / lv;
            float a = reposeAngle + gf * 4f - sf * 4.5f + cf * 8f
                + packed[z, x] * 10f; // packed dirt stands a steeper face
            float w = WetAt(x, z);
            if (w > 0f) a -= w * WetSlump(sf, gf, cf); // (soaked, it slumps flatter)
            return cell * Mathf.Tan(a * Mathf.Deg2Rad);
        }

        // ------------------------------------------------------------------ cave-ins

        /// <summary>Steepest step a dug wall of this cell's soil can hold, and how long it takes to give way.</summary>
        float WallStep(int x, int z, out float delayMin, out float delayMax)
        {
            delayMin = 1f; delayMax = 4f;
            if (native[z, x] <= Floor(x, z) + 0.05f) return float.MaxValue; // bedrock / dig floor never caves
            float wx = origin.x + x * cell, wz = origin.z + z * cell;
            float depth = orig[z, x] - native[z, x] + 0.2f;
            float ang, stand;
            switch (LayerAt(wx, wz, depth).kind)
            {
                case SoilKind.Clay: ang = 80f; stand = 2.4f; delayMin = 3f; delayMax = 10f; break;
                case SoilKind.Sand: ang = 42f; stand = 0.25f; delayMin = 0.2f; delayMax = 1.2f; break;
                case SoilKind.Gravel: ang = 60f; stand = 0.6f; delayMin = 0.6f; delayMax = 2.5f; break;
                case SoilKind.PayGravel: ang = 62f; stand = 0.7f; delayMin = 0.8f; delayMax = 3f; break;
                default: ang = 72f; stand = 1.5f; delayMin = 1.5f; delayMax = 5f; break; // topsoil: roots hold it together
            }
            // soaked (dug below the water table): it stands lower and leans back further, and gives way sooner
            float wt = WetAt(x, z);
            if (wt > 0f)
            {
                ang -= wt * 18f; stand *= 1f - 0.6f * wt;
                delayMin *= 1f - 0.5f * wt; delayMax *= 1f - 0.5f * wt;
            }
            // a wall up to `stand` high holds straight up (a fresh ditch); a taller one leans back to its angle. It's
            // only as strong as the soil at its foot: firm ground over sand falls in when the sand runs out under it
            float foot = orig[z, x] - LowestNeighbour(x, z, out _) - 0.1f;
            if (foot > depth) stand = Mathf.Min(stand, StandHeight(LayerAt(wx, wz, foot).kind));
            return Mathf.Max(cell * Mathf.Tan(ang * Mathf.Deg2Rad), stand);
        }

        static float StandHeight(SoilKind k) => k switch
        {
            SoilKind.Clay => 2.4f, SoilKind.Sand => 0.25f, SoilKind.Gravel => 0.6f, SoilKind.PayGravel => 0.7f, _ => 1.5f,
        };

        float LowestNeighbour(int x, int z, out int lk)
        {
            float lowest = float.MaxValue; lk = 0;
            for (int k = 0; k < 4; k++)
            {
                float s = Held(x + nx[k], z + nz[k]);
                if (s < lowest) { lowest = s; lk = k; }
            }
            return lowest;
        }

        /// <summary>(tests) false: a wall steeper than its dirt stands caves in however the land was made (OLD_WALLS=1, the way before Dec 11 2026).</summary>
        // (Dec 11 2026, "when digging into the creek wall with the excavator sometimes the dirt would get effected like a far way back from the
        // bucket ... that i never touched") a creek's banks are made steeper than their dirt stands, and stood only because nothing looked at
        // them; digging beside one had its squares looked at, and the whole bank caved in square after square, back along it and away from the
        // bucket. The land's own shape stands; only what digging makes steeper than it falls
        public static bool OwnShape = System.Environment.GetEnvironmentVariable("OLD_WALLS") != "1";
        /// <summary>How far this square stood over the lowest one beside it as the land was made.</summary>
        float LandStep(int x, int z)
        {
            if (x < 1 || z < 1 || x > res - 2 || z > res - 2) return 0f;
            float lo = Mathf.Min(Mathf.Min(orig[z, x + 1], orig[z, x - 1]), Mathf.Min(orig[z + 1, x], orig[z - 1, x]));
            return orig[z, x] - lo;
        }
        /// <summary>Called for every cell the slump solver looks at: is its native wall too steep to stand?</summary>
        void CheckWall(int x, int z)
        {
            if (!wallCollapse) return;
            int i = z * res + x;
            if (crumbleSet.Contains(i)) return;
            if (FriendsWall(x, z)) return;
            float d = native[z, x] - LowestNeighbour(x, z, out _);
            if (d <= cell * 1.15f) return; // under ~49°: everything stands
            float step = WallStep(x, z, out float a, out float b);
            if (d <= step) return;
            if (OwnShape && d <= LandStep(x, z) + 0.03f) return; // (no steeper than the land was made: it stands)
            crumbleSet.Add(i);
            crumbles.Add(new Crumble { cell = i, due = Time.time + Random.Range(a, b) });
        }

        /// <summary>Cave in the walls whose time has come (or all of them, right now).</summary>
        void ProcessCrumbles(bool all)
        {
            FriendWallsLaterTick();
            if (crumbles.Count == 0) return;
            float now = Time.time;
            int done = 0;
            for (int k = crumbles.Count - 1; k >= 0 && done < 64 * detail * detail; k--)
            {
                var c = crumbles[k];
                if (!all && c.due > now) continue;
                crumbles.RemoveAt(k);
                crumbleSet.Remove(c.cell);
                Collapse(c.cell % res, c.cell / res, !all);
                done++;
            }
        }

        void Collapse(int x, int z, bool asGrains)
        {
            if (netHeld.Count > 0 && NetHeld(z * res + x)) return; // (caving on a friend's game: it comes as ground)
            if (FriendsWall(x, z)) return;
            float lowest = LowestNeighbour(x, z, out int lk);
            float d = native[z, x] - lowest;
            float step = WallStep(x, z, out _, out _);
            if (d <= step) return;
            float t = Mathf.Min((d - step) * 0.6f + 0.12f, native[z, x] - Floor(x, z));
            if (OwnShape)
            {
                // (a bank the land was made steeper than this dirt stands: only what digging made steeper than that falls, and a bit less
                // each square back, so it dies out a few squares in instead of eating back along the whole bank)
                float land = LandStep(x, z);
                if (land > step) { if (d <= land + 0.03f) return; t = Mathf.Min((d - land) * 0.6f, native[z, x] - Floor(x, z)); }
            }
            if (t <= 0.01f) return;
            var m = Remove(x, z, loose[z, x] + t, native[z, x] - t);
            if (m.IsEmpty) return;
            CollapsedVolume += t * cellArea;
            Touch(x, z);
            int ax = x + nx[lk], az = z + nz[lk];
            Vector3 dir = new Vector3(nx[lk], 0f, nz[lk]);
            Vector3 top = CellPos(x, z) + Vector3.up * 0.1f + dir * (cell * 0.45f);
            if (asGrains) DirtGrains.Fall(top, m, dir * Random.Range(0.4f, 1.1f), cell * 0.4f);
            else AddLoose(ax, az, m);
            AfterGroundMoved(top, 1f, top);
        }

        /// <summary>What a footstep at this point sounds like.</summary>
        public FPSBase.Player.PlayerBody.StepSurface StepSurfaceAt(Vector3 p)
        {
            int x = Mathf.Clamp(Mathf.RoundToInt((p.x - origin.x) / cell), 0, res - 1);
            int z = Mathf.Clamp(Mathf.RoundToInt((p.z - origin.z) / cell), 0, res - 1);
            switch (Category(x, z, out _))
            {
                case GrassA: case GrassB: return FPSBase.Player.PlayerBody.StepSurface.Grass;
                case SandCat: return FPSBase.Player.PlayerBody.StepSurface.Sand;
                case GravelCat: case Deep: case Paydirt: return FPSBase.Player.PlayerBody.StepSurface.Gravel;
                case Bedrock: return FPSBase.Player.PlayerBody.StepSurface.Hard;
                default: return FPSBase.Player.PlayerBody.StepSurface.Dirt;
            }
        }

        // ------------------------------------------------------------------ ruts

        /// <summary>Whether the ground at `world` is hard standing (a road, a pad, the town): nothing dents or grows there.</summary>
        public bool IsHardAt(Vector3 world)
        {
            if (!Contains(world)) return false;
            int x = Mathf.Clamp(Mathf.RoundToInt((world.x - origin.x) / cell), 0, res - 1), z = Mathf.Clamp(Mathf.RoundToInt((world.z - origin.z) / cell), 0, res - 1);
            return hard[z, x];
        }

        /// <summary>
        /// Something heavy lands on the ground at `at` (a tree coming down, a log dropped): it presses a dent up to
        /// `depth` deep across `radius`, deepest in the middle. Loose dirt is shoved out to a lip round it; firm
        /// ground packs down a little under it (a few centimetres at most); hard ground doesn't give. Returns m^3 moved.
        /// </summary>
        public float Dent(Vector3 at, float radius, float depth)
        {
            if (depth <= 0.002f || radius <= 0f || !Contains(at)) return 0f;
            Range(at, radius, out int x0, out int z0, out int x1, out int z1);
            float moved = 0f;
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    if (hard[z, x]) continue;
                    float rx = origin.x + x * cell - at.x, rz = origin.z + z * cell - at.z;
                    float d2 = (rx * rx + rz * rz) / (radius * radius);
                    if (d2 > 1f) continue;
                    float want = depth * (1f - d2);
                    float fromLoose = Mathf.Min(want, loose[z, x]);
                    if (fromLoose > 0.001f)
                    {
                        var m = Remove(x, z, fromLoose, native[z, x]);
                        // out to the lip, the way it was from the middle
                        float d = Mathf.Sqrt(rx * rx + rz * rz);
                        Vector2 dir = d > 1e-3f ? new Vector2(rx / d, rz / d) : Random.insideUnitCircle.normalized;
                        float to = radius + cell;
                        AddLoose(Mathf.RoundToInt((at.x + dir.x * to - origin.x) / cell), Mathf.RoundToInt((at.z + dir.y * to - origin.z) / cell), m);
                        moved += m.volume;
                    }
                    float press = Mathf.Min(want - fromLoose, 0.04f, native[z, x] - Floor(x, z));
                    if (press > 0.001f)
                    {
                        native[z, x] -= press; // (packed down: the same dirt in less room)
                        packed[z, x] = Mathf.Max(packed[z, x], 0.6f);
                        moved += press * cellArea;
                    }
                    if (fromLoose > 0.001f || press > 0.001f) { trampled[z, x] = true; Touch(x, z); }
                }
            return moved;
        }

        /// <summary>
        /// A wheel or track pad rolling over loose dirt at `at` with `massOnContact` kg on it: presses a rut and
        /// squeezes the dirt up into little berms either side. Only loose dirt ruts; firm ground just loses its grass.
        /// </summary>
        public void Rut(Vector3 at, float radius, float massOnContact, Vector3 velocity)
        {
            if (rutScale <= 0f || !Contains(at)) return;
            velocity.y = 0f;
            if (velocity.sqrMagnitude < 0.2f) return;
            Vector3 f = velocity.normalized, right = new Vector3(f.z, 0f, -f.x);
            float depth = Mathf.Clamp(0.025f + massOnContact / 20000f * 0.1f, 0.02f, 0.2f) * rutScale;
            // the dirt beside the track is the reference: the rut goes `depth` below it
            float side = radius + 0.6f;
            float target = Mathf.Min(SurfaceY(at + right * side), SurfaceY(at - right * side)) - depth;
            Range(at, radius, out int x0, out int z0, out int x1, out int z1);
            bool moved = false;
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    float rx = origin.x + x * cell - at.x, rz = origin.z + z * cell - at.z;
                    if (rx * rx + rz * rz > radius * radius) continue;
                    if (loose[z, x] < 0.02f || packed[z, x] > 0.7f) continue; // (packed dirt, a graded road: it holds)
                    float s = Surf(x, z);
                    if (s <= target) continue;
                    float take = Mathf.Min(Mathf.Min(0.015f, s - target), loose[z, x]);
                    var m = Remove(x, z, take, native[z, x]);
                    if (m.IsEmpty) continue;
                    // (Nov 27 2026, "excavators and dozers get stuck on a freshly dozed road") what's left under the rut is pressed
                    // firm: once it has sunk about `depth` it holds. Before, every frame each track roller spent over a square took
                    // another bite, and the rut's spoil raised the berms the rut is measured from, so a machine on fresh fill dug
                    // itself through all of it and sat on its belly on the strip between its tracks
                    packed[z, x] = Mathf.Min(1f, packed[z, x] + take / depth * 0.75f);
                    float lat = rx * right.x + rz * right.z;
                    float sgn = lat >= 0f ? 1f : -1f;
                    Vector3 to = new Vector3(origin.x + x * cell, 0f, origin.z + z * cell) + right * (sgn * (radius - Mathf.Abs(lat) + cell));
                    AddLoose(Mathf.RoundToInt((to.x - origin.x) / cell), Mathf.RoundToInt((to.z - origin.z) / cell), m);
                    Touch(x, z);
                    moved = true;
                }
            if (moved && Random.value < 0.3f)
                DirtGrains.Spray(at + Vector3.up * 0.1f - f * radius, -f * 0.8f + Vector3.up * 1.2f + Random.insideUnitSphere * 0.4f);
        }

        /// <summary>
        /// A grader's moldboard from `a` to `b` (the cutting edge's ends), its face toward `forward`: the low spots in
        /// the strip it just passed over are filled up to the edge with the dirt it's carrying (loose dirt in front of
        /// it, then the clods rolling ahead of it), packed down. Its cut already took off what stood above the edge,
        /// so what's left behind is the line of the edge: an even road. Returns m^3 spread.
        /// </summary>
        public float GradeBehind(Vector3 a, Vector3 b, Vector3 forward, float maxVolume) => GradeBehind(a, b, forward, maxVolume, float.MaxValue, true);

        /// <summary>As above; no low spot is filled more than `maxFill` m, and with `takeClods` off only loose ground in front is used.</summary>
        public float GradeBehind(Vector3 a, Vector3 b, Vector3 forward, float maxVolume, float maxFill, bool takeClods)
        {
            forward.y = 0f;
            if (forward.sqrMagnitude < 1e-6f || maxVolume <= 0f) return 0f;
            forward.Normalize();
            Vector3 mid = (a + b) * 0.5f;
            Vector3 ab = b - a; ab.y = 0f;
            float len = ab.magnitude;
            if (len < 0.2f) return 0f;
            Vector3 dir = ab / len;
            float reach = len * 0.5f + 1.5f;
            Range(mid, reach, out int x0, out int z0, out int x1, out int z1);
            // what the strip behind needs
            float need = 0f;
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    if (!InStrip(x, z, out float edgeY, out bool behind) || !behind) continue;
                    float s = Surf(x, z);
                    edgeY = Mathf.Min(edgeY, s + maxFill);
                    if (s < edgeY - 0.005f) need += (edgeY - s) * cellArea;
                }
            need = Mathf.Min(need, maxVolume);
            if (need <= 1e-5f) return 0f;
            // what it is carrying: loose dirt standing in front of the edge, then its rolling clods
            var carry = new MaterialLoad();
            for (int z = z0; z <= z1 && carry.volume < need; z++)
                for (int x = x0; x <= x1 && carry.volume < need; x++)
                {
                    if (!InStrip(x, z, out float edgeY, out bool behind, 1.2f) || behind) continue;
                    float s = Surf(x, z);
                    if (s <= edgeY || loose[z, x] <= 0.002f) continue;
                    var m = Remove(x, z, Mathf.Min(s - edgeY, (need - carry.volume) / cellArea), edgeY);
                    if (!m.IsEmpty) { carry.Add(m); Touch(x, z); }
                }
            if (carry.volume < need && takeClods)
                carry.Add(DirtGrains.TakePushed(mid + forward * 0.8f, reach, need - carry.volume));
            if (carry.volume <= 1e-5f) return 0f;
            // spread it into the low spots (each gets its share of what there is)
            float share = Mathf.Clamp01(carry.volume / need), spread = 0f;
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    if (!InStrip(x, z, out float edgeY, out bool behind) || !behind) continue;
                    float s = Surf(x, z);
                    edgeY = Mathf.Min(edgeY, s + maxFill);
                    if (s >= edgeY - 0.005f) continue;
                    float v = (edgeY - s) * cellArea * share;
                    var part = carry.Take(Mathf.Min(v, carry.volume));
                    if (part.IsEmpty) continue;
                    AddLoose(x, z, part);
                    packed[z, x] = Mathf.Max(packed[z, x], 0.85f); // rolled flat under the moldboard: it holds, no ruts
                    spread += part.volume;
                }
            if (!carry.IsEmpty) AddLoose(Mathf.RoundToInt((mid.x - origin.x) / cell), Mathf.RoundToInt((mid.z - origin.z) / cell), carry);
            return spread;

            // is square x,z in the moldboard strip: `behind` it (up to 45 cm back) or in front (up to `ahead`)?
            bool InStrip(int x, int z, out float edgeY, out bool behind, float ahead = 0f)
            {
                Vector3 p = new Vector3(origin.x + x * cell, 0f, origin.z + z * cell);
                Vector3 d = p - mid; d.y = 0f;
                float lat = Vector3.Dot(d, dir), lon = Vector3.Dot(d, forward);
                edgeY = Mathf.Lerp(a.y, b.y, Mathf.InverseLerp(-len * 0.5f, len * 0.5f, lat));
                behind = lon < 0f;
                if (Mathf.Abs(lat) > len * 0.5f - cell * 0.5f) return false;
                return behind ? lon > -0.45f : lon < ahead;
            }
        }

        [Tooltip("How much a machine's weight presses its tracks / tyres into undisturbed ground (0 = never).")]
        public float trackPressScale = 1f;

        /// <summary>Deepest a machine of `tonnes` presses into native ground just driving over it (m).</summary>
        public static float PressDepth(float tonnes) => Mathf.Clamp(0.008f + tonnes * 0.0011f, 0.008f, 0.1f);

        /// <summary>
        /// A track or tyre of a machine weighing `tonnes` bears on native ground at `at`, rolling along `along` with
        /// the ground contact moving at `contactVel`. Rolling straight compacts a shallow mark (deeper the heavier
        /// the machine, deepening a little with every pass up to a limit). Turning scrubs the track sideways: that
        /// tears up the top of the ground and shoves it out into a berm on the outside of the turn.
        /// </summary>
        public void TrackPress(Vector3 at, float radius, float tonnes, Vector3 along, Vector3 contactVel)
        {
            if (trackPressScale <= 0f || !Contains(at)) return;
            contactVel.y = 0f; along.y = 0f;
            if (along.sqrMagnitude < 1e-4f || contactVel.sqrMagnitude < 0.03f) return;
            along.Normalize();
            Vector3 right = new Vector3(along.z, 0f, -along.x);
            float slipV = Vector3.Dot(contactVel, right);
            float scrub = Mathf.Clamp01((Mathf.Abs(slipV) - 0.15f) / 0.6f);
            float sink = PressDepth(tonnes) * trackPressScale * (1f + 1.5f * scrub);
            // the ground beside the track is the reference (the higher side, so a bank edge isn't carved away)
            float side = radius + 0.6f;
            float target = Mathf.Max(SurfaceY(at + right * side), SurfaceY(at - right * side)) - sink;
            float perPass = 0.002f + tonnes * 0.00006f;
            Vector3 push = right * (slipV >= 0f ? 1f : -1f);
            Range(at, radius, out int x0, out int z0, out int x1, out int z1);
            bool scuffed = false;
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    float rx = origin.x + x * cell - at.x, rz = origin.z + z * cell - at.z;
                    if (rx * rx + rz * rz > radius * radius) continue;
                    if (loose[z, x] > 0.02f) continue; // loose dirt ruts instead (Rut)
                    float n = native[z, x], low = Mathf.Max(target, Floor(x, z) + 0.02f);
                    if (n <= low) continue;
                    float d = Mathf.Min(perPass * (1f + scrub), n - low);
                    if (scrub > 0.1f)
                    {
                        // scrubbed out sideways: real dirt, shoved to the outside of the turn
                        var m = Remove(x, z, d, low);
                        if (m.IsEmpty) continue;
                        float lat = rx * push.x + rz * push.z;
                        Vector3 to = new Vector3(origin.x + x * cell, 0f, origin.z + z * cell) + push * (radius - lat + 0.5f); // (half a metre past the track, however fine the ground)
                        AddLoose(Mathf.RoundToInt((to.x - origin.x) / cell), Mathf.RoundToInt((to.z - origin.z) / cell), m);
                        scuffed = true;
                    }
                    else native[z, x] -= d * 0.7f; // compacted: the soil is pressed denser, nothing moves
                    trampled[z, x] = true;
                    Touch(x, z);
                    pressedVolume += d * cellArea;
                }
            if (scuffed && Random.value < 0.35f)
                DirtGrains.Spray(at + Vector3.up * 0.08f, push * 1.1f + Vector3.up * 0.9f + Random.insideUnitSphere * 0.3f);
        }

        /// <summary>
        /// A machine of `tonnes` rolls over loose dirt at `at`: its weight packs it down, so the ruts across a berm
        /// sink in. Heavier machines pack it harder (a 66 t dozer fully, 25 % less volume; a 1 t loader hardly).
        /// Each pass gets it closer to as packed as that machine can make it. Gold and the dirt's make-up stay.
        /// </summary>
        public void Compact(Vector3 at, float radius, float tonnes)
        {
            if (!Contains(at)) return;
            float want = Mathf.Clamp01((tonnes - 2f) / 38f);
            if (want <= 0f) return;
            Range(at, radius, out int x0, out int z0, out int x1, out int z1);
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    float rx = origin.x + x * cell - at.x, rz = origin.z + z * cell - at.z;
                    if (rx * rx + rz * rz > radius * radius) continue;
                    PackCell(x, z, want);
                }
        }

        /// <summary>One square of loose dirt packed a step closer to `want` (0..1): it shrinks a little and holds.</summary>
        void PackCell(int x, int z, float want)
        {
            float l = loose[z, x], p = packed[z, x];
            if (l < 0.01f || p >= want - 0.005f) return;
            if (netHeld.Count > 0 && NetHeld(z * res + x)) return;
            float p2 = p + (want - p) * 0.3f;
            float l2 = l / (1f - CompactShrink * p) * (1f - CompactShrink * p2);
            float k = l2 / l;
            loose[z, x] = l2; packed[z, x] = p2;
            looseSand[z, x] *= k; looseGravel[z, x] *= k; looseClay[z, x] *= k;
            compactedVolume += (l - l2) * cellArea;
            Touch(x, z);
        }

        /// <summary>
        /// Grip and rolling drag on this ground at a point, for steel/rubber tracks or rubber tyres. Firm dry earth
        /// grips tracks ~0.9 and tyres ~0.55; loose earth ~0.6 / 0.45; loose dry sand only ~0.3 / 0.35. Rolling drag is a
        /// few percent on firm ground and climbs with how deep the loose dirt is (the machine ploughs through it).
        /// Packing the loose dirt (driving over it) brings it back toward firm.
        /// </summary>
        public void GripAt(Vector3 world, bool tracks, out float mu, out float rolling)
        {
            Vector3 p = world - origin;
            int x = Mathf.Clamp(Mathf.RoundToInt(p.x / cell), 0, res - 1), z = Mathf.Clamp(Mathf.RoundToInt(p.z / cell), 0, res - 1);
            float wx = origin.x + x * cell, wz = origin.z + z * cell;
            var kind = LayerAt(wx, wz, Mathf.Max(0.05f, orig[z, x] - native[z, x] + 0.05f)).kind;
            float firmMu = tracks ? (kind == SoilKind.Sand ? 0.5f : kind == SoilKind.Gravel || kind == SoilKind.PayGravel ? 0.75f : 0.9f)
                                  : (kind == SoilKind.Sand ? 0.4f : kind == SoilKind.Gravel || kind == SoilKind.PayGravel ? 0.5f : 0.55f);
            float firmRoll = kind == SoilKind.Sand ? 0.06f : 0.03f;
            float l = loose[z, x];
            if (l < 0.03f) { mu = firmMu; rolling = firmRoll; Wet(x, z, ref mu, ref rolling); return; }
            float lv = Mathf.Max(1e-5f, l * cellArea);
            float sand = Mathf.Clamp01(looseSand[z, x] / lv), gravel = Mathf.Clamp01(looseGravel[z, x] / lv), clay = Mathf.Clamp01(looseClay[z, x] / lv);
            float looseMu = tracks ? 0.6f - sand * 0.3f + gravel * 0.05f + clay * 0.05f : 0.45f - sand * 0.1f;
            // (deep fill: the tracks or tyres sink in and plough it)
            float looseRoll = 0.04f + Mathf.Min(l, 0.6f) * (tracks ? 0.12f : 0.2f) + sand * 0.03f;
            float pk = Mathf.Clamp01(packed[z, x]);
            mu = Mathf.Lerp(looseMu, firmMu, pk);
            rolling = Mathf.Lerp(looseRoll, firmRoll, pk);
            Wet(x, z, ref mu, ref rolling);
        }

        // (wet ground is slicker and softer)
        void Wet(int x, int z, ref float mu, ref float rolling)
        {
            float w = WetAt(x, z);
            if (w <= 0f) return;
            mu *= 1f - 0.25f * w; rolling += 0.03f * w;
        }

        /// <summary>How packed the loose dirt at a point is (0..1).</summary>
        public float PackedAt(Vector3 world)
        {
            Vector3 p = world - origin;
            int x = Mathf.Clamp(Mathf.RoundToInt(p.x / cell), 0, res - 1), z = Mathf.Clamp(Mathf.RoundToInt(p.z / cell), 0, res - 1);
            return loose[z, x] > 0.01f ? packed[z, x] : 0f;
        }

        float compactedVolume;
        /// <summary>Loose dirt volume squeezed out by machines packing it (m3, for the test).</summary>
        public float CompactedVolume => compactedVolume;

        float pressedVolume;
        /// <summary>Ground pressed or scrubbed by machine tracks/tyres so far (m3, for the test).</summary>
        public float PressedVolume => pressedVolume;
    }
}
