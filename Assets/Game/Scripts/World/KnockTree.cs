using System.Collections.Generic;
using System.IO;
using FPSBase.Mining;
using UnityEngine;
using UnityEngine.Rendering;

namespace FPSBase.World
{
    /// <summary>
    /// Trees you can knock down: through the dig field and over the hills round it. A standing tree is held by its
    /// roots: push on it (a blade, a bucket, the arm, a truck driven into it) and the turning force at its foot
    /// leans it over, a little for a light push that springs back, for good once the roots start to tear, and past
    /// about 9 degrees the roots give and it falls, pivoting on its foot, the root plate ripping up the ground. Its
    /// branches are their own pieces jointed onto the trunk: they bend when it lands and snap off if they're hit
    /// hard enough (thin ones go first). Down, it's a log: drag it, push it, it digs into the dig field's ground
    /// where it lands and ploughs a furrow where it's dragged. Digging out from under a tree fells it too.
    /// </summary>
    public partial class KnockTree : MonoBehaviour
    {
        public static readonly List<KnockTree> All = new();
        /// <summary>(tests) false: no trees are put about at load (the scenery ones near the field stay scenery).</summary>
        public static bool ScatterOnLoad = true;

        // roots: the turning force at the foot (N m) a tree of size 1 holds before it starts to go (bigger trees hold
        // with the cube of their size: their root plate and trunk are both wider)
        // (Nov 29 2026) 70 kN m: a 35 cm pine's root plate, about what a winch test pulls one over at (was 30 kN m: a truck idling into one
        // pushed it over)
        public const float RootMoment = 70000f;
        /// <summary>(tests) false: a hit at speed pushes no harder than a slow shove (the old way: a tree stopped a truck dead at any speed).</summary>
        public static bool ImpactFells = true;
        /// <summary>(tests) the last hit at speed: the energy it brought, what the roots took, and whether it went over.</summary>
        public static float LastHitEnergy, LastHitNeeded; public static bool LastHitFelled;
        /// <summary>The torn-up root plate: how wide it is (m, for a tree of size 1) and what it weighs (kg). (tests: 1.4 and 120 before Nov 29 2026.)</summary>
        public static float RootPlate = 0.85f, RootPlateKg = 50f;
        public const float FallLean = 9f;           // degrees of torn-root lean past which it goes over
        public const float WoodDensity = 900f;      // green wood, kg/m^3
        public const float BranchStrength = 4e7f;     // (2.5e7 before Nov 28 2026: half the branches snapped on an ordinary fall)
        /// <summary>(tests) how hard a broken branch's twigs drag it to a stop (it rolled away like a pipe at 0.5).</summary>
        public static float BrokenDamping = 4f;   // a branch's joint breaks past this * r^3 N m (r its radius at the trunk)

        public bool pine;
        public float size = 1f;
        public int index = -1;                      // its place in the scatter (for saves, and its number in multiplayer)
        public int seed; public float yaw;          // how it was made (a friend joining makes the same trees)
        public float height;
        public bool Down { get; private set; }
        public float Lean => leanVec.magnitude + bend.magnitude;
        public float PlasticLean => leanVec.magnitude;
        public Rigidbody Body { get; private set; }
        /// <summary>Down and off its stump, lying loose (an excavator's thumb can pick it up).</summary>
        public bool Loose => Down && Body != null && hinge == null && !(Buried && Cover > 0.35f); // (buried: dig it out first)
        /// <summary>Held in an excavator's thumb and bucket (it goes where the arm goes).</summary>
        [System.NonSerialized] public bool Gripped;
        /// <summary>Where the trunk crosses the plane through `p` square to `n` (a thumb's jaws), and how thick it is there.</summary>
        public bool TrunkCrossing(Vector3 p, Vector3 n, out Vector3 c, out float rad)
        {
            Vector3 foot = transform.position, up = transform.up;
            float dn = Vector3.Dot(up, n);
            float s = Mathf.Abs(dn) > 0.2f ? Vector3.Dot(p - foot, n) / dn : Vector3.Dot(p - foot, up);
            c = foot + up * s; rad = trunkR * Mathf.Lerp(1f, 0.3f, Mathf.Clamp01(s / Mathf.Max(0.1f, height)));
            return s >= 0f && s <= height * 0.9f;
        }
        public Vector3 Base => basePos;
        public readonly List<Branch> branches = new();
        public int BrokenBranches { get { int n = 0; foreach (var b in branches) if (b.broken) n++; return n; } }
        /// <summary>(tests) the biggest turning force at the foot seen while standing, N m, and the most ground dented.</summary>
        public float MaxMoment { get; private set; }
        public static float Dented { get; set; }

        public class Branch
        {
            public GameObject go;
            public Rigidbody rb;
            public ConfigurableJoint joint;
            public MeshRenderer mr;
            public Vector3 localPos; public Quaternion localRot; // on the trunk
            public float r, len, mass;
            public bool broken;
            // under dirt (KnockTreeBury): how far it's pressed flat (0..1) and is being pressed to, held where it lies, where it came to rest
            public float press, pressTo, restFor, restG;
            public bool held, haveRest, pressInit;
            public Vector3 restPos, scale0; public Quaternion restRot, rot0;
        }

        float RootStrength => RootMoment * size * size * size;

        Vector3 basePos; Quaternion standRot;
        Vector3 leanVec, bend;          // plastic (torn roots) and springy lean, as axis * degrees
        Vector3 pushMoment;             // this step's turning force at the foot
        float trunkR, trunkMass;
        CapsuleCollider trunkCol;
        MeshRenderer trunkMr;
        GameObject rootBall;
        ConfigurableJoint hinge;
        float downAt;
        bool inTile = true;
        bool inField;
        float checkTimer;

        // ------------------------------------------------------------------ building

        static Material bark, rootMat;
        static readonly List<Material> needles = new(), leaves = new();
        static Mesh rootMesh;

        static void FindMaterials()
        {
            if (bark != null && needles.Count > 0 && leaves.Count > 0) return;
            var nature = GameObject.Find("Nature");
            if (nature != null)
                foreach (var mr in nature.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var m = mr.sharedMaterials;
                    if (m.Length < 2 || m[0] == null || m[1] == null) continue;
                    if (mr.name == "Pine") { bark ??= m[0]; if (!needles.Contains(m[1])) needles.Add(m[1]); }
                    else if (mr.name == "Tree") { bark ??= m[0]; if (!leaves.Contains(m[1])) leaves.Add(m[1]); }
                }
            var sh = Shader.Find("HDRP/Lit") ?? Shader.Find("Standard");
            if (bark == null) bark = new Material(sh) { color = new Color(0.4f, 0.25f, 0.14f) };
            if (needles.Count == 0) needles.Add(new Material(sh) { color = new Color(0.13f, 0.36f, 0.17f) });
            if (leaves.Count == 0) leaves.Add(new Material(sh) { color = new Color(0.36f, 0.62f, 0.2f) });
            if (rootMat == null)
            {
                var site = DigSite.Instance;
                rootMat = site != null && site.pileMaterial != null ? site.pileMaterial : new Material(sh) { color = new Color(0.36f, 0.27f, 0.18f) };
            }
        }

        /// <summary>Make a tree standing with its foot at `foot`. `seed` picks its shape.</summary>
        public static KnockTree Make(Vector3 foot, bool pine, float size, int seed, float yaw)
        {
            FindMaterials();
            var rng = new System.Random(seed);
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            var go = new GameObject(pine ? "Knock Pine" : "Knock Tree");
            var t = go.AddComponent<KnockTree>();
            t.pine = pine; t.size = size; t.seed = seed; t.yaw = yaw;
            go.transform.SetPositionAndRotation(foot, Quaternion.Euler(0f, yaw, 0f));
            t.basePos = foot; t.standRot = go.transform.rotation;
            var foliage = pine ? needles[rng.Next(needles.Count)] : leaves[rng.Next(leaves.Count)];
            float s = size;

            // the trunk (with the top of the crown: that comes down with it)
            var mb = new TreeMesh();
            float H, r0, r1;
            if (pine)
            {
                H = 5.6f * s; r0 = 0.17f * s; r1 = 0.035f * s;
                mb.Frustum(0, Vector3.zero, Vector3.up * H, r0, r1, 6, rng, 0.06f);
                mb.Cone(1, Vector3.up * (H * 0.66f), Vector3.up * (H + 0.35f * s), 0.75f * s, 7, rng, 0.18f);
            }
            else
            {
                H = 4.4f * s; r0 = 0.22f * s; r1 = 0.07f * s;
                mb.Frustum(0, Vector3.zero, Vector3.up * H, r0, r1, 6, rng, 0.06f);
                mb.Blob(1, Vector3.up * (H + 0.2f * s), new Vector3(1.25f, 1.0f, 1.25f) * s, Quaternion.Euler(0f, R(0f, 360f), 0f), rng, 0.25f);
            }
            t.height = H; t.trunkR = r0;
            t.trunkMass = WoodDensity * Mathf.PI / 3f * H * (r0 * r0 + r0 * r1 + r1 * r1) + (pine ? 60f : 90f) * s * s * s;
            go.AddComponent<MeshFilter>().sharedMesh = mb.Build("trunk");
            t.trunkMr = go.AddComponent<MeshRenderer>();
            t.trunkMr.sharedMaterials = new[] { bark, foliage };
            t.trunkMr.enabled = false;
            t.trunkCol = go.AddComponent<CapsuleCollider>();
            t.trunkCol.direction = 1; t.trunkCol.radius = Mathf.Max(0.12f, r0 * 0.95f);
            t.trunkCol.height = H; t.trunkCol.center = Vector3.up * (H * 0.5f);

            // the branches
            if (pine)
            {
                int whorls = 4;
                for (int k = 0; k < whorls; k++)
                {
                    float y = H * (0.2f + k * 0.13f) + R(-0.1f, 0.1f) * s;
                    int n = 3 + rng.Next(2);
                    float a0 = R(0f, 360f);
                    for (int j = 0; j < n; j++)
                    {
                        float yawB = a0 + j * 360f / n + R(-20f, 20f);
                        float len = (2.0f - k * 0.38f) * s * R(0.85f, 1.1f);
                        float rb = (0.055f - k * 0.008f) * s;
                        var rot = Quaternion.Euler(R(8f, 22f), yawB, 0f); // out, drooping a little
                        t.AddBranch(new Vector3(0f, y, 0f), rot, len, rb, foliage, rng, true);
                    }
                }
            }
            else
            {
                int n = 3 + rng.Next(2);
                float a0 = R(0f, 360f);
                for (int j = 0; j < n; j++)
                {
                    float y = H * R(0.5f, 0.72f);
                    float yawB = a0 + j * 360f / n + R(-25f, 25f);
                    float len = R(1.7f, 2.3f) * s;
                    float rb = R(0.07f, 0.1f) * s;
                    var rot = Quaternion.Euler(-R(35f, 55f), yawB, 0f); // out and up
                    t.AddBranch(new Vector3(0f, y, 0f), rot, len, rb, foliage, rng, false);
                }
            }

            // the root plate: only seen when it's torn up
            if (rootMesh == null)
            {
                var rm = new TreeMesh();
                rm.Blob(0, Vector3.zero, new Vector3(1f, 0.45f, 1f), Quaternion.identity, new System.Random(5), 0.3f);
                rootMesh = rm.Build("root plate");
            }
            t.rootBall = new GameObject("Root plate");
            t.rootBall.transform.SetParent(go.transform, false);
            t.rootBall.transform.localPosition = Vector3.up * (-0.05f * s);
            // (Nov 29 2026, "make the root ball smaller"): a 35 cm tree's root plate tears up about a metre across, not 1.7
            t.rootBall.transform.localScale = new Vector3(0.52f, 0.5f, 0.52f) * s;
            t.rootBall.AddComponent<MeshFilter>().sharedMesh = rootMesh;
            t.rootBall.AddComponent<MeshRenderer>().sharedMaterial = rootMat;
            t.rootBall.SetActive(false);

            var site = DigSite.Instance;
            t.inField = site != null && site.Contains(foot);
            All.Add(t);
            Tiles.Add(t);
            return t;
        }

        void AddBranch(Vector3 at, Quaternion rot, float len, float rb, Material foliage, System.Random rng, bool needle)
        {
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            var mb = new TreeMesh();
            mb.Frustum(0, Vector3.zero, Vector3.forward * len, rb, rb * 0.35f, 5, rng, 0.05f);
            float s = size;
            if (needle)
                // a pad of needles along the branch, drooping, thinning to the tip
                mb.Blob(1, Vector3.forward * (len * 0.58f) + Vector3.down * (0.05f * s), new Vector3(len * 0.42f, 0.32f * s, len * 0.5f), Quaternion.identity, rng, 0.3f);
            else
            {
                mb.Blob(1, Vector3.forward * len, new Vector3(0.85f, 0.7f, 0.85f) * s * R(0.9f, 1.15f), Quaternion.Euler(0f, R(0f, 360f), 0f), rng, 0.3f);
                mb.Blob(1, Vector3.forward * (len * 0.6f) + Vector3.up * (0.25f * s), new Vector3(0.55f, 0.45f, 0.55f) * s, Quaternion.identity, rng, 0.3f);
            }
            var g = new GameObject("Branch");
            g.transform.SetParent(transform, false);
            g.transform.localPosition = at; g.transform.localRotation = rot;
            g.AddComponent<MeshFilter>().sharedMesh = mb.Build("branch");
            var mr = g.AddComponent<MeshRenderer>();
            mr.sharedMaterials = new[] { bark, foliage };
            mr.enabled = false;
            float wood = WoodDensity * Mathf.PI / 3f * len * (rb * rb + rb * rb * 0.35f + rb * rb * 0.1225f);
            float leafMass = (needle ? 6f : 14f) * s * s;
            branches.Add(new Branch { go = g, mr = mr, localPos = at, localRot = rot, r = rb, len = len, mass = wood + leafMass });
        }

        void OnDestroy()
        {
            All.Remove(this);
            Tiles.Remove(this);
            foreach (var b in branches) if (b.go != null && b.go.transform.parent != transform) Destroy(b.go);
        }

        // ------------------------------------------------------------------ standing: pushed on

        void OnCollisionEnter(Collision c) { if (!Down && ImpactFells) Impact(c); if (Down) BuryTouched(c); Hit(c); }
        void OnCollisionStay(Collision c) { if (Down) BuryTouched(c); Hit(c); }

        static readonly List<ContactPoint> contacts = new();

        void Hit(Collision c)
        {
            if (Down) { Ground(c, trunkCol != null ? trunkCol.radius : 0.2f, Body); return; }
            var rb = c.rigidbody;
            if (rb == null || rb.isKinematic && rb.GetComponentInParent<FPSBase.Vehicles.VehicleBase>() == null) return;
            // (a friend's machine: their game pushes the tree, and sends how far it leans)
            var vb = rb.GetComponentInParent<FPSBase.Vehicles.VehicleBase>();
            if (vb != null && vb.NetRemote) return;
            // (a person walking into it doesn't shift it; a machine, a boulder, a falling tree does)
            float mass = rb.isKinematic ? 20000f : rb.mass;
            if (mass < 80f) return;
            float dt = Time.fixedDeltaTime;
            Vector3 up = transform.up;
            c.GetContacts(contacts);
            Vector3 m = Vector3.zero;
            foreach (var k in contacts)
            {
                float J = k.impulse.magnitude;
                if (J <= 0f) continue;
                Vector3 rel = k.point - basePos;
                Vector3 axisPt = basePos + up * Vector3.Dot(rel, up);
                Vector3 dir = axisPt - k.point; dir -= up * Vector3.Dot(dir, up);
                if (dir.sqrMagnitude < 1e-6f) continue;
                // (as hard as a machine can lean on it: what its wheels or tracks can push with, on dirt: a truck's tyres about a third of its
                // weight, tracks two thirds; an arm about two thirds of the machine's weight. Driven slowly into a tree, a truck just spins)
                float F = Mathf.Min(J / dt, mass * 9.81f * PushShare(vb));
                m += Vector3.Cross(rel, dir.normalized * F);
            }
            m.y = 0f;
            pushMoment += m;
        }

        static float PushShare(FPSBase.Vehicles.VehicleBase vb)
        {
            if (vb == null) return 0.6f;
            if (vb is FPSBase.Vehicles.DumpPickup || vb is FPSBase.Vehicles.SemiTruck || vb is FPSBase.Vehicles.FrontLoader || vb is FPSBase.Vehicles.MotorGrader) return 0.3f;
            return 0.65f;
        }

        /// <summary>
        /// (Nov 29 2026, "account for speed when hitting trees rocks etc. if i hit a tree from a dead stop and just accelerate into it obviously i
        /// wont knock it down with the 10 ton dump truck but if i crash at speed into it it should get knocked over and throw me off course")
        /// a machine that runs into it brings its weight times its speed: if that's more than the roots can take (their strength over the
        /// lean that tears them), it goes over, and the machine goes on through slowed by what it took, turned aside about where it hit. Not
        /// enough, and it stops the machine and leans the tree over a little for good
        /// </summary>
        void Impact(Collision c)
        {
            var rb = c.rigidbody;
            if (rb == null || rb.isKinematic) return;
            var vb = rb.GetComponentInParent<FPSBase.Vehicles.VehicleBase>();
            if (vb != null && vb.NetRemote) return;
            if (rb.mass < 300f) return;
            c.GetContacts(contacts);
            if (contacts.Count == 0) return;
            Vector3 p = Vector3.zero; foreach (var k in contacts) p += k.point; p /= contacts.Count;
            Vector3 up = transform.up;
            Vector3 into = basePos + up * Vector3.Dot(p - basePos, up) - p; into.y = 0f;
            if (into.sqrMagnitude < 1e-6f) return;
            into.Normalize();
            // (the machine's speed before the hit: the physics has already stopped it against the trunk this step)
            Vector3 v = c.relativeVelocity; if (Vector3.Dot(v, into) < 0f) v = -v;
            float vn = Vector3.Dot(v, into);
            if (vn < 0.8f) return;
            float E = 0.5f * rb.mass * vn * vn;
            float h = Mathf.Clamp(Vector3.Dot(p - basePos, up), 0.3f, height * 0.8f);
            // (the roots tear through a quarter of a radian; a hit up the trunk has more leverage on them)
            // (a grown tree's roots take a lot to tear out: a 10 t truck at a walking pace leans on it, at 40 km/h it goes over)
            float need = RootStrength * 1.5f * Mathf.Clamp(1.2f / h, 0.5f, 2f);
            LastHitEnergy = E; LastHitNeeded = need;
            Vector3 axis = Vector3.Cross(Vector3.up, into).normalized;
            if (E < need)
            {
                LastHitFelled = false;
                // (a knock that shook the roots: it leans for good, a share of the way to going over)
                leanVec += axis * (FallLean * 0.7f * (E / need) * (E / need));
                if (inTile) { inTile = false; ShowOwn(true); Tiles.Dirty(this); }
                Pose(); NetLeanDirty = true;
                return;
            }
            LastHitFelled = true;
            float left = 1f - need / E;
            float I = trunkMass * height * height / 3f;
            Fall(axis, Mathf.Clamp(Mathf.Sqrt(2f * (E - need) * 0.3f / Mathf.Max(1f, I)), 0.3f, 2f));
            // the machine goes on through, slowed, and slewed round about where it struck (hit off its middle, it's turned toward that side)
            Vector3 keep = v - into * vn + into * (vn * Mathf.Sqrt(left));
            rb.linearVelocity = new Vector3(keep.x, rb.linearVelocity.y, keep.z);
            Vector3 arm = p - rb.worldCenterOfMass; arm.y = 0f;
            float lost = rb.mass * vn * (1f - Mathf.Sqrt(left));
            Vector3 yaw = Vector3.Cross(arm, -into * lost); yaw.x = yaw.z = 0f;
            rb.AddTorque(yaw * 0.6f, ForceMode.Impulse);
            if (Body != null) Body.linearVelocity = into * (vn * 0.3f);
        }

        void FixedUpdate()
        {
            if (Down) { Falling(); return; }
            if (pushMoment.sqrMagnitude < 1e-6f && bend.sqrMagnitude < 1e-6f) return;
            float M = pushMoment.magnitude, strength = RootStrength;
            if (M > MaxMoment) MaxMoment = M;
            if (M > 1e-3f) NetLeanDirty = true; // (pushed on our game: friends see it lean)
            Vector3 axis = M > 1e-3f ? pushMoment / M : Vector3.zero;
            pushMoment = Vector3.zero;
            float dt = Time.fixedDeltaTime;
            // springy: it bends with the push and straightens when let go
            Vector3 wantBend = axis * (Mathf.Min(M / strength, 1.2f) * 4f);
            bend = Vector3.MoveTowards(bend, wantBend, 30f * dt);
            // torn roots: past half its strength the roots start to give, faster the harder it's pushed
            float over = M / strength - 0.5f;
            if (over > 0f) leanVec += axis * (15f * Mathf.Min(over, 25f) * dt);
            bool moved = bend.sqrMagnitude > 1e-4f || leanVec.sqrMagnitude > 1e-4f;
            if (moved && inTile) { inTile = false; ShowOwn(true); Tiles.Dirty(this); }
            if (moved) Pose();
            if (leanVec.magnitude >= FallLean) Fall(leanVec.normalized, 0.25f + 0.02f * Mathf.Max(0f, over));
        }

        void Pose()
        {
            Vector3 total = leanVec + bend;
            float a = total.magnitude;
            var q = a > 1e-3f ? Quaternion.AngleAxis(a, total / a) * standRot : standRot;
            transform.SetPositionAndRotation(basePos, q);
        }

        void Update()
        {
            if (Down) { if (!NetMine) NetFollow(); BuryStep(); return; }
            if (!inField) return;
            if (NetFollower != null && NetFollower()) return; // (a friend's game: the host's game fells the undermined ones)
            if ((checkTimer -= Time.deltaTime) > 0f) return;
            checkTimer = 0.5f;
            // dug out from under: the ground round its foot gone, it falls (toward the hole)
            var site = DigSite.Instance;
            if (site == null) return;
            float g = site.SurfaceY(basePos);
            if (g < basePos.y - 0.45f * size)
            {
                Vector3 low = Vector3.zero;
                for (int i = 0; i < 8; i++)
                {
                    var d = Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward;
                    low += d * (basePos.y - site.SurfaceY(basePos + d * 1.2f * size));
                }
                low.y = 0f;
                if (low.sqrMagnitude < 1e-4f) low = Vector3.forward;
                Fall(Vector3.Cross(Vector3.up, low.normalized), 0.2f);
            }
        }

        // ------------------------------------------------------------------ falling

        /// <summary>The roots give: it goes over, turning about `axis` (horizontal) at `rate` rad/s to start.</summary>
        public void Fall(Vector3 axis, float rate) => Fall(axis, rate, true);

        void Fall(Vector3 axis, float rate, bool tearGround)
        {
            if (Down) return;
            Down = true; downAt = Time.time;
            if (tearGround) { NetMine = true; NetSeq++; NetOwner = NetMe; } // (it fell on our game: ours to run)
            NetDirty = true;
            if (inTile) { inTile = false; Tiles.Dirty(this); }
            ShowOwn(true);
            rootBall.SetActive(true);
            Body = gameObject.AddComponent<Rigidbody>();
            Body.mass = trunkMass;
            Body.interpolation = RigidbodyInterpolation.Interpolate;
            Body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            Body.angularDamping = 0.3f; Body.linearDamping = 0.05f;
            Body.centerOfMass = Vector3.up * (height * 0.42f);
            Body.angularVelocity = axis * rate;
            // (Nov 28 2026, "the trees seem like they explode when they are knocked over") a piece that starts overlapping something (the
            // root plate in the ground, the branches in each other) is eased out, not fired out at the speed physics would push it apart
            Body.maxDepenetrationVelocity = 1f;
            // its foot stays put while it goes over (the roots still hold on that side), till it's well down
            hinge = gameObject.AddComponent<ConfigurableJoint>();
            hinge.autoConfigureConnectedAnchor = true;
            hinge.anchor = Vector3.zero;
            hinge.xMotion = hinge.yMotion = hinge.zMotion = ConfigurableJointMotion.Locked;
            hinge.angularXMotion = hinge.angularYMotion = hinge.angularZMotion = ConfigurableJointMotion.Free;
            hinge.breakForce = trunkMass * 9.81f * 8f;
            foreach (var b in branches) Attach(b);
            // (and a tree's own pieces don't push on each other: the branches' colliders cross where they leave the trunk, and pushed
            // apart they flung each other off)
            for (int i = 0; i < branches.Count; i++)
            {
                var ci = branches[i].go != null ? branches[i].go.GetComponent<Collider>() : null; if (ci == null) continue;
                for (int k = i + 1; k < branches.Count; k++)
                {
                    var ck = branches[k].go != null ? branches[k].go.GetComponent<Collider>() : null;
                    if (ck != null) Physics.IgnoreCollision(ci, ck, true);
                }
            }
            var part = gameObject.AddComponent<TreePart>(); part.tree = this; part.radius = trunkCol.radius;
            trunkCol.sharedMaterial = Bark();
            // the root plate it tore up: a flat lump of roots and dirt at its foot (a fallen tree doesn't roll away
            // like a pipe)
            var plate = gameObject.AddComponent<BoxCollider>();
            plate.center = Vector3.up * (0.05f * size);
            plate.size = new Vector3(RootPlate, 0.38f, RootPlate) * size;
            plate.sharedMaterial = Bark();
            foreach (var b in branches) { var bc = b.go != null ? b.go.GetComponent<Collider>() : null; if (bc != null) Physics.IgnoreCollision(bc, plate, true); }
            Body.mass += RootPlateKg * size * size * size;
            Body.centerOfMass = Vector3.up * (height * 0.33f);
            Body.WakeUp();
            // the root plate tears up the ground at its foot
            var site = tearGround ? DigSite.At(basePos) : null;
            if (site != null && site.Contains(basePos))
            {
                Vector3 tilt = Vector3.Cross(axis, Vector3.up).normalized; // the way it falls; the plate lifts on the far side
                site.Rip(basePos + Vector3.down * (0.3f * size) - tilt * (0.2f * size), 0.55f * size);
                Dented += site.Dent(basePos - tilt * (0.22f * size), 0.5f * size, 0.22f * size);
            }
        }

        void Attach(Branch b)
        {
            if (b.go == null || b.broken) return;
            b.go.transform.SetParent(null, true);
            b.rb = b.go.GetComponent<Rigidbody>(); if (b.rb == null) b.rb = b.go.AddComponent<Rigidbody>();
            b.rb.mass = b.mass;
            b.rb.interpolation = RigidbodyInterpolation.Interpolate;
            b.rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            b.rb.angularDamping = 0.5f;
            b.rb.maxDepenetrationVelocity = 1f;
            b.rb.linearVelocity = Body.GetPointVelocity(b.go.transform.position);
            b.rb.angularVelocity = Body.angularVelocity;
            var col = b.go.GetComponent<CapsuleCollider>(); if (col == null) col = b.go.AddComponent<CapsuleCollider>();
            col.direction = 2;
            col.radius = Mathf.Max(b.r * 1.5f, (pine ? 0.16f : 0.3f) * size);
            col.height = b.len + col.radius;
            col.center = Vector3.forward * (b.len * (pine ? 0.55f : 0.7f));
            Physics.IgnoreCollision(col, trunkCol, true);
            var j = b.go.AddComponent<ConfigurableJoint>();
            j.connectedBody = Body;
            j.autoConfigureConnectedAnchor = true;
            j.anchor = Vector3.zero;
            j.xMotion = j.yMotion = j.zMotion = ConfigurableJointMotion.Locked;
            // it bends: springy up to a limit, then the wood takes the load and breaks
            j.angularXMotion = j.angularYMotion = j.angularZMotion = ConfigurableJointMotion.Limited;
            j.lowAngularXLimit = new SoftJointLimit { limit = -28f }; j.highAngularXLimit = new SoftJointLimit { limit = 28f };
            j.angularYLimit = new SoftJointLimit { limit = 28f }; j.angularZLimit = new SoftJointLimit { limit = 20f };
            float k = BranchStrength * b.r * b.r * b.r;
            j.rotationDriveMode = RotationDriveMode.Slerp;
            j.slerpDrive = new JointDrive { positionSpring = k * 1.5f, positionDamper = k * 0.06f, maximumForce = float.MaxValue };
            j.breakTorque = k;
            j.breakForce = Mathf.Max(b.mass * 9.81f * 60f, k * 6f / Mathf.Max(0.5f, b.len));
            col.sharedMaterial = Bark();
            b.joint = j;
            var part = b.go.GetComponent<TreePart>(); if (part == null) part = b.go.AddComponent<TreePart>();
            part.tree = this; part.branch = b; part.radius = col.radius;
        }

        static PhysicsMaterial barkGrip;
        static PhysicsMaterial Bark()
        {
            if (barkGrip == null) barkGrip = new PhysicsMaterial("Bark") { staticFriction = 0.9f, dynamicFriction = 0.75f, frictionCombine = PhysicsMaterialCombine.Maximum, bounciness = 0f };
            return barkGrip;
        }

        void Falling()
        {
            // on the ground: the stubs and bark drag (it doesn't spin like a wheel)
            if (Body != null && hinge == null && Time.time - downAt > 1.5f) Body.angularDamping = 2.5f;
            if (hinge != null && (Vector3.Angle(transform.up, Vector3.up) > 65f || Time.time - downAt > 6f)) { Destroy(hinge); hinge = null; }
        }

        internal void BranchBroke(Branch b)
        {
            if (b.broken) return;
            b.broken = true; b.joint = null;
            // (snapped wood: no spring back; the bit lies where it falls)
            // (Nov 28 2026, "the trees seem like they explode when they are knocked over") a branch with its twigs on drags on the ground: it
            // doesn't roll off down the hill like a pipe (broken ones were found 20 m from the trunk)
            if (b.rb != null) { b.rb.angularDamping = BrokenDamping; b.rb.linearDamping = 0.6f; }
        }

        void ShowOwn(bool on)
        {
            if (trunkMr != null) trunkMr.enabled = on;
            foreach (var b in branches) if (b.mr != null) b.mr.enabled = on;
        }

        internal bool StandingInTile => inTile && !Down;
        internal IEnumerable<(Mesh mesh, Matrix4x4 m, Material[] mats)> Parts()
        {
            yield return (GetComponent<MeshFilter>().sharedMesh, transform.localToWorldMatrix, trunkMr.sharedMaterials);
            foreach (var b in branches)
                if (b.go != null) yield return (b.go.GetComponent<MeshFilter>().sharedMesh, b.go.transform.localToWorldMatrix, b.mr.sharedMaterials);
        }

        // ------------------------------------------------------------------ down: on the ground

        static readonly Dictionary<Collider, DigSite> groundOf = new();

        internal void Ground(Collision c, float radius, Rigidbody self)
        {
            if (c.rigidbody != null) return;
            var col = c.collider;
            if (!groundOf.TryGetValue(col, out var site)) groundOf[col] = site = col.GetComponentInParent<DigSite>();
            if (site == null) return;
            c.GetContacts(contacts);
            float J = c.impulse.magnitude;
            if (J <= 0f || contacts.Count == 0) return;
            Vector3 p = Vector3.zero;
            foreach (var k in contacts) p += k.point;
            p /= contacts.Count;
            var part = self != null ? self.GetComponent<TreePart>() : null;
            if (part == null) return;
            // a landing thump: it presses a dent the harder it lands
            float force = J / Time.fixedDeltaTime;
            if (part.CanDent())
            {
                float depth = Mathf.Clamp(J / 9000f, 0f, 0.18f);
                if (depth > 0.015f) { Dented += site.Dent(p, Mathf.Max(0.3f, radius * 1.6f), depth); part.Dented(); }
            }
            // dragged along: it ploughs a furrow in loose dirt
            Vector3 v = self.GetPointVelocity(p);
            v.y = 0f;
            if (v.sqrMagnitude > 0.16f && part.CanPlough()) site.Rut(p, Mathf.Max(0.25f, radius * 1.2f), force / 9.81f, v);
        }

        // ------------------------------------------------------------------ putting them about

        static readonly HashSet<Transform> claimed = new();
        static readonly List<(Vector3 p, bool pine, float s, float yaw)> scenery = new();

        /// <summary>
        /// The scenery trees near the dig field become trees you can knock down: NatureBatcher leaves these out of
        /// its merged meshes, and they're put back as knockable trees where they stood.
        /// </summary>
        public static bool Claims(Transform t) => claimed.Contains(t);

        public const float HillBand = 70f;   // how far out from the dig field the hills' trees can be knocked down
        public const int MaxScenery = 220;

        public static void ClaimNearField()
        {
            claimed.Clear(); scenery.Clear();
            var site = DigSite.Instance;
            var nature = GameObject.Find("Nature");
            if (site == null || nature == null) return;
            Rect f = site.FieldRect;
            var near = new List<(float d, Transform t)>();
            foreach (Transform t in nature.transform)
            {
                if (t.name != "Pine" && t.name != "Tree") continue;
                Vector3 p = t.position;
                float dx = Mathf.Max(f.xMin - p.x, 0f, p.x - f.xMax), dz = Mathf.Max(f.yMin - p.z, 0f, p.z - f.yMax);
                float d = Mathf.Sqrt(dx * dx + dz * dz);
                if (d <= HillBand) near.Add((d, t));
            }
            near.Sort((a, b) => a.d != b.d ? a.d.CompareTo(b.d) : a.t.GetSiblingIndex().CompareTo(b.t.GetSiblingIndex()));
            for (int i = 0; i < near.Count && i < MaxScenery; i++)
            {
                var t = near[i].t;
                claimed.Add(t);
                scenery.Add((t.position + Vector3.up * (0.08f * t.localScale.x), t.name == "Pine", t.localScale.x, t.eulerAngles.y));
            }
        }

        public static int Scattered => All.Count;
        /// <summary>Merge again the tiles of standing trees that changed (World/CountryNature.cs made some).</summary>
        public static void RebuildTiles() => Tiles.RebuildAll();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AtLoad()
        {
            if (DigSite.Instance == null) return;
            if (!ScatterOnLoad) return;
            new GameObject("Tree Scatter").AddComponent<ScatterLater>();
        }

        // (a few frames in, once the dig field's ground is built; before the rocks are put about)
        class ScatterLater : MonoBehaviour
        {
            int frames;
            void Update()
            {
                if (++frames < 10) return;
                if (ScatterOnLoad && All.Count == 0) Scatter();
                Destroy(gameObject);
            }
        }

        /// <summary>(the smoke tests) take them all away.</summary>
        public static void ClearAll()
        {
            foreach (var t in new List<KnockTree>(All)) if (t != null) Destroy(t.gameObject);
            All.Clear();
        }

        /// <summary>
        /// Put the trees about: the hills' trees near the field (the scenery ones, now knockable) and more through the
        /// dig field itself, round the claim and in it. The same every game. Returns how many.
        /// </summary>
        static readonly List<(Vector3 p, bool pine, float s, float yaw)> fieldSpots = new();

        public static int Scatter(int inField = 46)
        {
            var site = DigSite.Instance;
            if (site == null) return 0;
            if (claimed.Count == 0 && scenery.Count == 0) ClaimNearField();
            int made = 0;
            // the hills: where the scenery trees stood (those go)
            foreach (var t in claimed) if (t != null) Destroy(t.gameObject);
            foreach (var (p, pine, s, yaw) in scenery)
            {
                var k = Make(p, pine, s, 1000 + made, yaw);
                k.index = made++;
            }
            // the dig field
            if (fieldSpots.Count > 0)
            {
                foreach (var (p, pine, s, yaw) in fieldSpots) { var k = Make(p, pine, s, 3000 + made, yaw); k.index = made++; }
                Tiles.RebuildAll();
                return made;
            }
            var keep = Random.state;
            Random.InitState(5531);
            var ground = new HashSet<Collider>(site.GetComponentsInChildren<Collider>(true));
            foreach (var tc in Object.FindObjectsByType<TerrainCollider>(FindObjectsSortMode.None)) ground.Add(tc);
            var near = new Collider[24];
            var placed = new List<Vector3>();
            Rect f = site.FieldRect;
            for (int a = 0, n = 0; a < inField * 15 && n < inField; a++)
            {
                var p = new Vector3(Random.Range(f.xMin + 6f, f.xMax - 6f), 0f, Random.Range(f.yMin + 6f, f.yMax - 6f));
                float s = Random.Range(0.75f, 1.45f);
                bool pine = Random.value < 0.6f;
                float yaw = Random.Range(0f, 360f);
                p.y = site.SurfaceY(p);
                float e = 1.2f, dx = site.SurfaceY(p + Vector3.right * e) - site.SurfaceY(p - Vector3.right * e), dz = site.SurfaceY(p + Vector3.forward * e) - site.SurfaceY(p - Vector3.forward * e);
                if (Mathf.Sqrt(dx * dx + dz * dz) / (2f * e) > 0.4f) continue;
                // clear of the buildings, the machines and the roads (and room for its crown)
                int c = Physics.OverlapSphereNonAlloc(p + Vector3.up * 3f, 5f, near, ~0, QueryTriggerInteraction.Ignore);
                bool clear = true;
                for (int i = 0; i < c && clear; i++) if (!ground.Contains(near[i]) && near[i].GetComponentInParent<KnockTree>() == null) clear = false;
                if (!clear) continue;
                foreach (var q in placed) if ((q - p).sqrMagnitude < 36f) { clear = false; break; }
                if (!clear || site.IsHardAt(p)) continue;
                placed.Add(p);
                fieldSpots.Add((p, pine, s, yaw));
                var k = Make(p, pine, s, 3000 + made, yaw);
                k.index = made++; n++;
            }
            Random.state = keep;
            Tiles.RebuildAll();
            return made;
        }

        // ------------------------------------------------------------------ saves

        /// <summary>The trees that are down: where the trunk lies, which branches it still has, where the others lie.</summary>
        public static void Write(BinaryWriter w)
        {
            var down = new List<KnockTree>();
            foreach (var t in All) if (t != null && t.Down) down.Add(t);
            w.Write(down.Count);
            foreach (var t in down)
            {
                W3(w, t.basePos);
                W3(w, t.transform.position); WQ(w, t.transform.rotation);
                w.Write(t.branches.Count);
                foreach (var b in t.branches)
                {
                    bool have = b.go != null;
                    w.Write(have); w.Write(b.broken);
                    W3(w, have ? b.go.transform.position : Vector3.zero); WQ(w, have ? b.go.transform.rotation : Quaternion.identity);
                }
            }
        }

        public static void Read(BinaryReader r)
        {
            // (every tree stands again first: the machines working behind the main menu may have knocked some)
            ResetAll();
            ReadDown(r);
        }

        static void ReadDown(BinaryReader r)
        {
            int n = r.ReadInt32();
            for (int i = 0; i < n; i++)
            {
                Vector3 grew = R3(r);
                Vector3 p = R3(r); Quaternion q = RQ(r);
                int nb = r.ReadInt32();
                var bs = new List<(bool have, bool broken, Vector3 p, Quaternion q)>();
                for (int j = 0; j < nb; j++) bs.Add((r.ReadBoolean(), r.ReadBoolean(), R3(r), RQ(r)));
                KnockTree t = null; float bd = 1f;
                foreach (var o in All) if (o != null && !o.Down) { float d = (o.basePos - grew).sqrMagnitude; if (d < bd) { bd = d; t = o; } }
                if (t == null) t = CountryNature.TreeNear(grew, 1f); // (one out in the country, still scenery: made real to lie where it fell)
                if (t != null) t.LieAt(p, q, bs);
            }
        }

        /// <summary>Every tree standing again where it grew (the ground isn't put back: that's the save's).</summary>
        public static void ResetAll()
        {
            bool any = false;
            foreach (var t in All) if (t != null && (t.Down || !t.inTile)) { any = true; break; }
            if (!any) return;
            foreach (var t in new List<KnockTree>(All)) if (t != null) DestroyImmediate(t.gameObject);
            All.Clear();
            Tiles.Clear();
            CountryNature.ResetTrees(); // (the country's are scenery again, made real as you come near)
            Scatter();
        }

        void LieAt(Vector3 p, Quaternion q, List<(bool have, bool broken, Vector3 p, Quaternion q)> bs)
        {
            // fell it, then lay it where it lay, still
            Fall(Vector3.right, 0f, false); // (the ground it tore up is in the save already)
            if (hinge != null) { Destroy(hinge); hinge = null; }
            transform.SetPositionAndRotation(p, q);
            Body.position = p; Body.rotation = q; Body.linearVelocity = Body.angularVelocity = Vector3.zero;
            for (int j = 0; j < branches.Count && j < bs.Count; j++)
            {
                var b = branches[j];
                if (!bs[j].have) { if (b.go != null) Destroy(b.go); b.broken = true; continue; }
                if (bs[j].broken)
                {
                    if (b.joint != null) Destroy(b.joint);
                    b.joint = null; b.broken = true;
                    b.go.transform.SetPositionAndRotation(bs[j].p, bs[j].q);
                }
                else b.go.transform.SetPositionAndRotation(transform.TransformPoint(b.localPos), q * b.localRot);
                if (b.rb != null) { b.rb.position = b.go.transform.position; b.rb.rotation = b.go.transform.rotation; b.rb.linearVelocity = b.rb.angularVelocity = Vector3.zero; }
            }
            justLaid = true; buryTick = 0f; // (under the dirt in the save: held there again at once, not pushed up out of it)
            Physics.SyncTransforms();
        }

        // ------------------------------------------------------------------ multiplayer

        // A standing tree is pushed on the game of whoever's machine is pushing it: that game sends how far it leans.
        // A fallen tree is run by one game (whoever felled it; then whoever's machine last came up to it at rest):
        // it's moved by physics there and sent while it moves; everyone else's copy follows (kinematic). The ground it
        // tears up and dents goes out as ground, like any dig. Trees go by their number (`index`): a friend joining
        // makes the host's trees, the same ones in the same order.
        [System.NonSerialized] public bool NetMine = true;
        [System.NonSerialized] public int NetSeq;
        [System.NonSerialized] public ulong NetOwner;
        [System.NonSerialized] public bool NetDirty, NetLeanDirty, NetWasMoving;
        [System.NonSerialized] public float NetHeard = -99f;
        [System.NonSerialized] public Vector3 NetSentP;
        /// <summary>A friend's game is moving it right now: leave it to them.</summary>
        public bool NetBusy => !NetMine && Time.time - NetHeard < 0.6f;
        /// <summary>Hooked up by NetSession: true on a friend's game; this player's id.</summary>
        public static System.Func<bool> NetFollower;
        public static ulong NetMe;

        Vector3 netP; Quaternion netQ = Quaternion.identity; bool netHas;
        Vector3[] netBP; Quaternion[] netBQ; bool[] netBHas;

        /// <summary>Down, and still moving on this game (falling, rolling, a branch tumbling).</summary>
        public bool NetMoving
        {
            get
            {
                if (Gripped) return true;
                if (!Down || Body == null || Body.isKinematic) return false;
                if (!Body.IsSleeping() && (Body.linearVelocity.sqrMagnitude > 1e-3f || Body.angularVelocity.sqrMagnitude > 1e-3f)) return true;
                foreach (var b in branches)
                    if (b.broken && b.rb != null && !b.rb.isKinematic && !b.rb.IsSleeping() && (b.rb.linearVelocity.sqrMagnitude > 1e-3f || b.rb.angularVelocity.sqrMagnitude > 1e-3f)) return true;
                return false;
            }
        }

        /// <summary>How far it leans now (standing): sent to friends.</summary>
        public void NetWriteLean(BinaryWriter w) { W3(w, leanVec); W3(w, bend); }

        /// <summary>A friend's machine is pushing it on their game: it leans the same here (never past falling: their game fells it).</summary>
        public void NetReadLean(BinaryReader r)
        {
            Vector3 l = R3(r), bd = R3(r);
            if (Down) return;
            if (l.magnitude >= leanVec.magnitude - 0.01f) leanVec = Vector3.ClampMagnitude(l, FallLean - 0.05f);
            bend = bd;
            if (inTile) { inTile = false; ShowOwn(true); Tiles.Dirty(this); }
            Pose();
        }

        /// <summary>Down: where the trunk lies and each branch (on it, snapped off and where, or gone).</summary>
        public void NetWriteDown(BinaryWriter w)
        {
            W3(w, transform.position); WQ(w, transform.rotation);
            w.Write((byte)branches.Count);
            foreach (var b in branches)
            {
                byte s = (byte)(b.go == null ? 2 : b.broken ? 1 : 0);
                w.Write(s);
                if (s == 1) { W3(w, b.go.transform.position); WQ(w, b.go.transform.rotation); }
            }
        }

        public void NetReadDown(BinaryReader r)
        {
            Vector3 p = R3(r); Quaternion q = RQ(r);
            int n = r.ReadByte();
            if (netBP == null || netBP.Length != branches.Count) { netBP = new Vector3[branches.Count]; netBQ = new Quaternion[branches.Count]; netBHas = new bool[branches.Count]; }
            for (int i = 0; i < n; i++)
            {
                byte s = r.ReadByte();
                Vector3 bp = default; Quaternion bq = Quaternion.identity;
                if (s == 1) { bp = R3(r); bq = RQ(r); }
                if (i >= branches.Count) continue;
                var b = branches[i];
                if (s == 2) { if (b.go != null) Destroy(b.go); b.go = null; b.broken = true; continue; }
                if (s == 1)
                {
                    if (!b.broken) { if (b.joint != null) Destroy(b.joint); b.joint = null; b.broken = true; if (b.go != null) b.go.transform.SetPositionAndRotation(bp, bq); }
                    netBP[i] = bp; netBQ[i] = bq; netBHas[i] = true;
                }
            }
            if ((p - netP).sqrMagnitude > 1e-6f || Quaternion.Angle(q, netQ) > 0.2f || !netHas) NetHeard = Time.time;
            netP = p; netQ = q; netHas = true;
        }

        /// <summary>It fell on a friend's game: down here too, as theirs (their game tore up the ground: that comes as ground).</summary>
        public void NetFall(int seq, ulong owner)
        {
            if (!Down) { Fall(Vector3.right, 0f, false); netHas = false; }
            NetDirty = false;
            NetSetRemote(seq, owner);
        }

        /// <summary>A friend's game runs it (down): it follows what they send.</summary>
        public void NetSetRemote(int seq, ulong owner)
        {
            NetSeq = seq; NetOwner = owner;
            if (!NetMine || !Down) return;
            NetMine = false;
            if (hinge != null) { Destroy(hinge); hinge = null; }
            if (Body != null) { if (!Body.isKinematic) { Body.linearVelocity = Body.angularVelocity = Vector3.zero; } Body.isKinematic = true; Body.interpolation = RigidbodyInterpolation.None; }
            foreach (var b in branches)
                if (b.rb != null) { if (!b.rb.isKinematic) { b.rb.linearVelocity = b.rb.angularVelocity = Vector3.zero; } b.rb.isKinematic = true; b.rb.interpolation = RigidbodyInterpolation.None; }
            if (!netHas) { netP = transform.position; netQ = transform.rotation; netHas = true; }
        }

        /// <summary>Our machine came up to it (at rest on a friend's game): our game runs it now.</summary>
        public void Claim()
        {
            if (!NetMine && Down)
            {
                NetMine = true; NetSeq++; NetOwner = NetMe;
                // the branches still on it sit where they grew on it, so their joints start relaxed
                foreach (var b in branches)
                    if (b.go != null && !b.broken) b.go.transform.SetPositionAndRotation(transform.TransformPoint(b.localPos), transform.rotation * b.localRot);
                Physics.SyncTransforms();
                if (Body != null) { Body.isKinematic = false; Body.interpolation = RigidbodyInterpolation.Interpolate; Body.WakeUp(); }
                foreach (var b in branches)
                    if (b.rb != null && b.go != null) { b.rb.isKinematic = false; b.rb.interpolation = RigidbodyInterpolation.Interpolate; b.rb.WakeUp(); }
                netHas = false;
            }
            NetMine = true;
            NetDirty = true;
        }

        /// <summary>(a friend's game runs it) drawn between their updates.</summary>
        void NetFollow()
        {
            if (!netHas) return;
            float k = 1f - Mathf.Exp(-Time.deltaTime * 12f);
            if ((transform.position - netP).sqrMagnitude > 25f) transform.SetPositionAndRotation(netP, netQ);
            else transform.SetPositionAndRotation(Vector3.Lerp(transform.position, netP, k), Quaternion.Slerp(transform.rotation, netQ, k));
            for (int i = 0; i < branches.Count; i++)
            {
                var b = branches[i];
                if (b.go == null) continue;
                if (!b.broken) b.go.transform.SetPositionAndRotation(transform.TransformPoint(b.localPos), transform.rotation * b.localRot);
                else if (netBHas != null && i < netBHas.Length && netBHas[i])
                    b.go.transform.SetPositionAndRotation(Vector3.Lerp(b.go.transform.position, netBP[i], k), Quaternion.Slerp(b.go.transform.rotation, netBQ[i], k));
            }
        }

        /// <summary>Whether any part of it (down) is within `margin` of a box (a machine).</summary>
        public bool NetNear(Bounds box, float margin)
        {
            box.Expand(2f * (margin + (trunkCol != null ? trunkCol.radius : 0.2f)));
            Vector3 up = transform.up;
            for (int i = 0; i <= 8; i++) if (box.Contains(transform.position + up * (height * i / 8f))) return true;
            foreach (var b in branches) if (b.broken && b.go != null && box.Contains(b.go.transform.position)) return true;
            return false;
        }

        /// <summary>The host's trees, for a friend joining: how each was made, how far the standing ones lean, the fallen ones.</summary>
        public static void NetWriteWorld(BinaryWriter w, ulong me)
        {
            var list = new List<KnockTree>();
            foreach (var t in All) if (t != null && t.index >= 0) list.Add(t);
            list.Sort((a, b) => a.index.CompareTo(b.index));
            w.Write(list.Count);
            foreach (var t in list) { W3(w, t.basePos); w.Write(t.pine); w.Write(t.size); w.Write(t.yaw); w.Write(t.seed); w.Write(t.index); }
            var leaning = list.FindAll(t => !t.Down && t.leanVec.sqrMagnitude > 1e-4f);
            w.Write(leaning.Count);
            foreach (var t in leaning) { w.Write(t.index); t.NetWriteLean(w); }
            var down = list.FindAll(t => t.Down);
            w.Write(down.Count);
            foreach (var t in down) { w.Write(t.index); w.Write(t.NetSeq); w.Write(t.NetMine ? me : t.NetOwner); t.NetWriteDown(w); }
        }

        /// <summary>A friend's game: make the host's trees (every one here goes first), lean and lay them as theirs.</summary>
        public static void NetReadWorld(BinaryReader r)
        {
            int n = r.ReadInt32();
            var made = new List<(Vector3 p, bool pine, float s, float yaw, int seed, int index)>();
            for (int i = 0; i < n; i++) made.Add((R3(r), r.ReadBoolean(), r.ReadSingle(), r.ReadSingle(), r.ReadInt32(), r.ReadInt32()));
            foreach (var t in new List<KnockTree>(All)) if (t != null) DestroyImmediate(t.gameObject);
            All.Clear();
            Tiles.Clear();
            CountryNature.ResetTrees();
            if (claimed.Count == 0 && scenery.Count == 0) ClaimNearField();
            foreach (var t in claimed) if (t != null) Destroy(t.gameObject);
            fieldSpots.Clear();
            for (int i = 0; i < made.Count; i++)
            {
                var m = made[i];
                // (one of the host's country trees: the same one here, its scenery gone)
                if (m.index >= CountryNature.TreeIndexBase) { CountryNature.TreeFor(m.index); continue; }
                var k = Make(m.p, m.pine, m.s, m.seed, m.yaw);
                k.index = m.index;
                if (m.seed >= 3000) fieldSpots.Add((m.p, m.pine, m.s, m.yaw));
            }
            Tiles.RebuildAll();
            var byIndex = new Dictionary<int, KnockTree>();
            foreach (var t in All) byIndex[t.index] = t;
            int nl = r.ReadInt32();
            for (int i = 0; i < nl; i++) { int ix = r.ReadInt32(); if (byIndex.TryGetValue(ix, out var t)) t.NetReadLean(r); else { R3(r); R3(r); } }
            int nd = r.ReadInt32();
            for (int i = 0; i < nd; i++)
            {
                int ix = r.ReadInt32(); int seq = r.ReadInt32(); ulong owner = r.ReadUInt64();
                if (byIndex.TryGetValue(ix, out var t))
                {
                    t.NetFall(seq, owner); t.NetReadDown(r);
                    t.transform.SetPositionAndRotation(t.netP, t.netQ);
                    t.NetFollow();
                }
                else SkipDown(r);
            }
        }

        public static void SkipDown(BinaryReader r)
        {
            R3(r); RQ(r);
            int n = r.ReadByte();
            for (int i = 0; i < n; i++) if (r.ReadByte() == 1) { R3(r); RQ(r); }
        }

        static void W3(BinaryWriter w, Vector3 v) { w.Write(v.x); w.Write(v.y); w.Write(v.z); }
        static void WQ(BinaryWriter w, Quaternion q) { w.Write(q.x); w.Write(q.y); w.Write(q.z); w.Write(q.w); }
        static Vector3 R3(BinaryReader r) => new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
        static Quaternion RQ(BinaryReader r) => new Quaternion(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());

        // ------------------------------------------------------------------ drawing the standing ones

        /// <summary>
        /// Hundreds of trees, each a trunk and a handful of branches, would be thousands of draws: the standing ones
        /// are merged into one mesh per material per 32 m square (a square is merged again when one of its trees is
        /// pushed and starts drawing itself).
        /// </summary>
        static class Tiles
        {
            const float Size = 32f;
            class Tile { public readonly List<KnockTree> trees = new(); public readonly List<GameObject> parts = new(); public bool dirty; }
            static readonly Dictionary<(int, int), Tile> tiles = new();
            static Driver driver;

            static (int, int) KeyOf(Vector3 p) => (Mathf.FloorToInt(p.x / Size), Mathf.FloorToInt(p.z / Size));

            public static void Add(KnockTree t)
            {
                var k = KeyOf(t.basePos);
                if (!tiles.TryGetValue(k, out var tile)) tiles[k] = tile = new Tile();
                tile.trees.Add(t); tile.dirty = true;
                if (driver == null) driver = new GameObject("Knock Trees (drawing)").AddComponent<Driver>();
            }

            public static void Remove(KnockTree t)
            {
                if (tiles.TryGetValue(KeyOf(t.basePos), out var tile) && tile.trees.Remove(t)) tile.dirty = true;
            }

            public static void Dirty(KnockTree t) { if (tiles.TryGetValue(KeyOf(t.basePos), out var tile)) tile.dirty = true; }

            public static void Clear()
            {
                foreach (var tile in tiles.Values) foreach (var g in tile.parts) if (g != null) Object.DestroyImmediate(g);
                tiles.Clear();
            }

            public static void RebuildAll() { foreach (var tile in tiles.Values) if (tile.dirty) Rebuild(tile); }

            static void Rebuild(Tile tile)
            {
                tile.dirty = false;
                foreach (var g in tile.parts) if (g != null) { var mf = g.GetComponent<MeshFilter>(); if (mf != null) Object.Destroy(mf.sharedMesh); Object.Destroy(g); }
                tile.parts.Clear();
                var byMat = new Dictionary<Material, List<CombineInstance>>();
                var order = new List<Material>();
                foreach (var t in tile.trees)
                {
                    if (t == null || !t.StandingInTile) continue;
                    foreach (var (mesh, m, mats) in t.Parts())
                        for (int s = 0; s < mesh.subMeshCount && s < mats.Length; s++)
                        {
                            if (!byMat.TryGetValue(mats[s], out var list)) { byMat[mats[s]] = list = new List<CombineInstance>(); order.Add(mats[s]); }
                            list.Add(new CombineInstance { mesh = mesh, subMeshIndex = s, transform = m });
                        }
                }
                foreach (var mat in order)
                {
                    var mesh = new Mesh { name = "Knock trees " + mat.name, indexFormat = IndexFormat.UInt32 };
                    mesh.CombineMeshes(byMat[mat].ToArray(), true, true, false);
                    mesh.RecalculateBounds();
                    var g = new GameObject(mesh.name);
                    g.AddComponent<MeshFilter>().sharedMesh = mesh;
                    g.AddComponent<MeshRenderer>().sharedMaterial = mat;
                    tile.parts.Add(g);
                }
            }

            class Driver : MonoBehaviour
            {
                void LateUpdate()
                {
                    int n = 0;
                    foreach (var tile in tiles.Values)
                        if (tile.dirty) { Rebuild(tile); if (++n >= 3) break; }
                }
            }
        }
    }

    /// <summary>A piece of a fallen tree (the trunk or a branch): its landings dent the ground, its joint breaks.</summary>
    public class TreePart : MonoBehaviour
    {
        public KnockTree tree;
        public KnockTree.Branch branch;
        public float radius;
        float lastDent = -9f, lastPlough = -9f;

        public bool CanDent() => Time.time - lastDent > 0.12f;
        public void Dented() => lastDent = Time.time;
        public bool CanPlough() { if (Time.time - lastPlough < 0.1f) return false; lastPlough = Time.time; return true; }

        void OnCollisionEnter(Collision c) { if (branch != null && tree != null) tree.Ground(c, radius, GetComponent<Rigidbody>()); }
        void OnCollisionStay(Collision c) { if (branch != null && tree != null) tree.Ground(c, radius, GetComponent<Rigidbody>()); }
        void OnJointBreak(float force) { if (branch != null && tree != null) tree.BranchBroke(branch); }
    }

    /// <summary>Flat-shaded low-poly pieces for the trees (two parts: wood, and needles or leaves).</summary>
    class TreeMesh
    {
        readonly List<Vector3> v = new();
        readonly List<Vector3> n = new();
        readonly List<int>[] tris = { new List<int>(), new List<int>() };

        void Tri(int sub, Vector3 a, Vector3 b, Vector3 c, Vector3 outward)
        {
            var nn = Vector3.Cross(b - a, c - a).normalized;
            if (Vector3.Dot(nn, outward) < 0f) { var t = b; b = c; c = t; nn = -nn; }
            int i = v.Count;
            v.Add(a); v.Add(b); v.Add(c); n.Add(nn); n.Add(nn); n.Add(nn);
            tris[sub].Add(i); tris[sub].Add(i + 1); tris[sub].Add(i + 2);
        }

        static void Frame(Vector3 axis, out Vector3 u, out Vector3 w)
        {
            u = Vector3.Cross(axis, Mathf.Abs(axis.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            w = Vector3.Cross(axis, u).normalized;
        }

        public void Frustum(int sub, Vector3 a, Vector3 b, float r0, float r1, int sides, System.Random rng, float jitter)
        {
            Vector3 axis = (b - a).normalized; Frame(axis, out var u, out var w);
            var ring0 = new Vector3[sides]; var ring1 = new Vector3[sides];
            for (int i = 0; i < sides; i++)
            {
                float t = i * Mathf.PI * 2f / sides;
                Vector3 d = u * Mathf.Cos(t) + w * Mathf.Sin(t);
                float j0 = 1f + ((float)rng.NextDouble() - 0.5f) * jitter * 2f, j1 = 1f + ((float)rng.NextDouble() - 0.5f) * jitter * 2f;
                ring0[i] = a + d * r0 * j0; ring1[i] = b + d * r1 * j1;
            }
            for (int i = 0; i < sides; i++)
            {
                int k = (i + 1) % sides;
                Vector3 o = (ring0[i] + ring0[k] + ring1[i] + ring1[k]) * 0.25f; o -= a + axis * Vector3.Dot(o - a, axis);
                Tri(sub, ring0[i], ring1[i], ring1[k], o);
                Tri(sub, ring0[i], ring1[k], ring0[k], o);
                Tri(sub, b, ring1[k], ring1[i], axis);
                Tri(sub, a, ring0[i], ring0[k], -axis);
            }
        }

        public void Cone(int sub, Vector3 a, Vector3 apex, float r, int sides, System.Random rng, float jitter)
        {
            Vector3 axis = (apex - a).normalized; Frame(axis, out var u, out var w);
            var ring = new Vector3[sides];
            for (int i = 0; i < sides; i++)
            {
                float t = i * Mathf.PI * 2f / sides;
                ring[i] = a + (u * Mathf.Cos(t) + w * Mathf.Sin(t)) * r * (1f + ((float)rng.NextDouble() - 0.5f) * jitter * 2f) + axis * (((float)rng.NextDouble() - 0.5f) * jitter * r);
            }
            for (int i = 0; i < sides; i++)
            {
                int k = (i + 1) % sides;
                Vector3 o = (ring[i] + ring[k]) * 0.5f; o -= a + axis * Vector3.Dot(o - a, axis);
                Tri(sub, ring[i], apex, ring[k], o + axis * 0.01f);
                Tri(sub, a, ring[i], ring[k], -axis);
            }
        }

        static readonly Vector3[] ico;
        static readonly int[] icoF =
        {
            0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11, 1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8,
            3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9, 4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1,
        };
        static TreeMesh()
        {
            float t = (1f + Mathf.Sqrt(5f)) / 2f;
            ico = new[]
            {
                new Vector3(-1, t, 0), new Vector3(1, t, 0), new Vector3(-1, -t, 0), new Vector3(1, -t, 0),
                new Vector3(0, -1, t), new Vector3(0, 1, t), new Vector3(0, -1, -t), new Vector3(0, 1, -t),
                new Vector3(t, 0, -1), new Vector3(t, 0, 1), new Vector3(-t, 0, -1), new Vector3(-t, 0, 1),
            };
            for (int i = 0; i < ico.Length; i++) ico[i] = ico[i].normalized;
        }

        /// <summary>A lumpy ball: an icosahedron with its corners pushed in and out, scaled to `size` (half extents).</summary>
        public void Blob(int sub, Vector3 c, Vector3 size, Quaternion rot, System.Random rng, float jitter)
        {
            var p = new Vector3[ico.Length];
            for (int i = 0; i < ico.Length; i++)
            {
                float j = 1f + ((float)rng.NextDouble() - 0.5f) * jitter * 2f;
                p[i] = c + rot * Vector3.Scale(ico[i] * j, size);
            }
            for (int f = 0; f < icoF.Length; f += 3) { var a = p[icoF[f]]; var b = p[icoF[f + 1]]; var d = p[icoF[f + 2]]; Tri(sub, a, b, d, (a + b + d) / 3f - c); }
        }

        public Mesh Build(string name)
        {
            var m = new Mesh { name = name };
            m.SetVertices(v); m.SetNormals(n);
            m.subMeshCount = 2;
            m.SetTriangles(tris[0], 0); m.SetTriangles(tris[1], 1);
            m.RecalculateBounds();
            return m;
        }
    }
}
