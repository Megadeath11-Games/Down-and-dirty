using System.Collections.Generic;
using FPSBase.Core;
using UnityEngine;

namespace FPSBase.Mining
{
    /// <summary>
    /// A rock dug out of the ground. While it's still half buried it's stuck fast (kinematic): dig around it, rip it,
    /// or shove it hard with a blade or bucket to break it free. Free boulders are real physics bodies: push them with
    /// a dozer, or pick small ones up in a bucket (they ride along as "rock" in the load and come back out as boulders
    /// when dumped). The wash plant's grizzly rejects them.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class Boulder : MonoBehaviour
    {
        static readonly List<Boulder> all = new();
        public static IReadOnlyList<Boulder> All => all;
        public const float Density = 2600f; // kg/m^3
        const int MaxBoulders = 400;

        public float volume, radius;
        /// <summary>(tests) where it was put down.</summary>
        public Vector3 Born { get; private set; }
        public bool embedded;
        /// <summary>Riding in a bucket or truck bed (moved by the container, not by physics).</summary>
        public bool Held { get; private set; }
        float sellCheck;

        /// <summary>A container picked this rock up: it moves with the container until it tips it out.</summary>
        public void Hold()
        {
            embedded = false;
            Held = true;
            rb.isKinematic = true;
            rb.interpolation = RigidbodyInterpolation.None;
            // carried: it mustn't shove the machine carrying it about
            foreach (var c in GetComponents<Collider>()) c.enabled = false;
        }

        /// <summary>Tipped out of a container: a physics rock again, moving with `velocity`.</summary>
        public void Drop(Vector3 velocity)
        {
            Held = false;
            foreach (var c in GetComponents<Collider>()) c.enabled = true;
            rb.isKinematic = false;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.linearVelocity = Vector3.ClampMagnitude(velocity, 12f);
            rb.WakeUp();
        }

        /// <summary>The nearest free rock (not stuck in the ground, not already carried) within `reach` of `p` that fits.</summary>
        public static Boulder Nearest(Vector3 p, float reach, float maxVolume, float maxRadius)
        {
            Boulder best = null; float bd = float.MaxValue;
            foreach (var b in all)
            {
                if (b == null || b.embedded || b.Held || b.NetBusy || b.volume > maxVolume || b.radius > maxRadius) continue;
                float d = Vector3.Distance(b.transform.position, p) - b.radius;
                if (d < reach && d < bd) { bd = d; best = b; }
            }
            return best;
        }
        Rigidbody rb;
        float shoved;
        static Mesh[] meshes;
        static Material fallbackMat;

        void OnEnable() => all.Add(this);
        void OnDisable() => all.Remove(this);

        public static float RadiusFor(float volume) => Mathf.Pow(volume / (0.8f * 4.18879f), 1f / 3f);

        public static Boulder Spawn(Vector3 pos, float radius, bool embedded)
        {
            var rot = Random.rotation;
            var squash = new Vector3(Random.Range(0.85f, 1.15f), Random.Range(0.7f, 0.95f), Random.Range(0.85f, 1.2f));
            int variant = Random.Range(0, 4);
            return Make(pos, rot, radius, squash, variant, embedded, NewId());
        }

        static Boulder Make(Vector3 pos, Quaternion rot, float radius, Vector3 squash, int variant, bool embedded, int id)
        {
            if (all.Count >= MaxBoulders) MakeRoom();
            var go = new GameObject("Boulder") { layer = RockShell.RockLayer };
            RockShell.SetLayers();
            go.transform.SetPositionAndRotation(pos, rot);
            go.transform.localScale = squash * radius;
            var mesh = RockMesh(variant);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            var site = DigSite.Instance;
            mr.sharedMaterial = site != null && site.rockMaterial != null ? site.rockMaterial : Fallback();
            var mc = go.AddComponent<MeshCollider>();
            mc.sharedMesh = mesh; mc.convex = true;
            var b = go.AddComponent<Boulder>();
            b.NetId = id; b.Variant = variant; b.Squash = squash;
            b.radius = radius;
            b.volume = 0.8f * 4.18879f * radius * radius * radius * squash.x * squash.y * squash.z;
            Setup(b, pos, embedded);
            return b;
        }

        static void Setup(Boulder b, Vector3 pos, bool embedded)
        {
            b.rb = b.GetComponent<Rigidbody>();
            b.rb.mass = Mathf.Max(30f, b.volume * Density);
            b.rb.angularDamping = 0.8f;
            b.rb.linearDamping = 0.1f;
            b.rb.interpolation = RigidbodyInterpolation.Interpolate;
            // (Dec 2026: speculative, not swept: a swept rock that starts a hair into the ground, as one sat in its hollow does, sticks
            // there however hard it's pushed)
            b.rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            // (Dec 2026, "fix the rocks popping in like 5cm above the ground") a rock found a little in the ground comes out of it
            // gently, never fired up out of it
            b.rb.maxDepenetrationVelocity = 1f;
            b.embedded = embedded;
            b.rb.isKinematic = embedded;
            foreach (var s in RockShell.All) if (s != null) s.Ignore(b);
            b.Born = pos;
        }

        /// <summary>
        /// (Dec 2026, "they should have a non simulated but accurate location of them when you are far away and when you get closer
        /// they will become simulated") A rock out over the map (a country rock, a stone in a river bed) made real where its drawn one
        /// is: the same shape, the same spot to the millimetre, numbered `id` (the same on every game). Sat in the ground as it's drawn
        /// (`embedded`), it's stuck fast till it's dug round or a machine heavy enough shoves it; loose, it lies still (Parked) till
        /// you come near. Already here (a friend's game sent it): that one.
        /// </summary>
        public static Boulder CountryFrom(int id, Mesh mesh, Material[] mats, Vector3 pos, Quaternion rot, Vector3 scale, float radius, bool embedded)
        {
            foreach (var o in all) if (o != null && o.NetId == id) return o;
            var b = Drawn(id, mesh, mats, pos, rot, scale, radius, embedded);
            if (b == null) return null;
            scattered.Add(b);
            b.Bed();
            b.NetDirty = false;
            // (a friend's game: the host's game runs it till a machine of ours comes up to it)
            if (NetFollower != null && NetFollower()) b.NetSetRemote(0, 0);
            return b;
        }

        static Boulder Drawn(int id, Mesh mesh, Material[] mats, Vector3 pos, Quaternion rot, Vector3 scale, float radius, bool embedded)
        {
            if (mesh == null) return null;
            if (all.Count >= MaxBoulders) MakeRoom();
            var go = new GameObject("Boulder") { layer = RockShell.RockLayer };
            RockShell.SetLayers();
            go.transform.SetPositionAndRotation(pos, rot);
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = mats != null && mats.Length > 0 ? mats : new[] { Fallback() };
            var mc = go.AddComponent<MeshCollider>();
            mc.sharedMesh = mesh; mc.convex = true;
            var b = go.AddComponent<Boulder>();
            Vector3 e = Vector3.Scale(mesh.bounds.extents, new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z)));
            radius = Mathf.Max(0.05f, radius);
            b.NetId = id; b.Variant = 0; b.Squash = e / radius; b.DrawnLook = true;
            b.radius = radius;
            // (a lumpy egg: most of its box)
            b.volume = 4.18879f * e.x * e.y * e.z * 0.85f;
            Setup(b, pos, embedded);
            if (embedded) b.looseBelow = float.NaN; // (set from the ground once it's there: see FixedUpdate)
            return b;
        }

        /// <summary>Made from a drawn rock's own shape (not one of the four rock shapes a number stands for).</summary>
        public bool DrawnLook { get; private set; }
        /// <summary>Hooked up by World/CountryNature.cs and World/RiverWater.cs: the look of the drawn rock numbered `id` (mesh,
        /// materials, where, which way, how big), for one a friend's game sent; false if it isn't one of theirs.</summary>
        public static System.Func<int, (Mesh mesh, Material[] mats, Vector3 p, Quaternion q, Vector3 scale)?> CountryLook, BedLook;

        static void MakeRoom()
        {
            // (the oldest dug-out or dumped one goes, not one of the rocks lying about the map)
            Boulder old = all[0];
            foreach (var o in all) if (o != null && !scattered.Contains(o)) { old = o; break; }
            NetGone?.Invoke(old);
            Destroy(old.gameObject);
            all.Remove(old);
        }

        // ------------------------------------------------------------------ lying still far off

        /// <summary>(Dec 2026) Lying still with nobody near: not simulated (kinematic) till a machine or you come near, or something
        /// hits it. It's where it lay, exactly.</summary>
        public bool Parked { get; private set; }

        public void Park()
        {
            if (Parked || !NetMine || Held || embedded) return;
            Parked = true;
            if (rb != null) { rb.isKinematic = true; rb.interpolation = RigidbodyInterpolation.None; }
        }

        public void Unpark()
        {
            if (!Parked) return;
            Parked = false;
            if (rb != null && NetMine && !Held && !embedded) { rb.isKinematic = false; rb.interpolation = RigidbodyInterpolation.Interpolate; }
        }

        /// <summary>Taken off the map by its owner (it's drawn rock again, where it lay): no friend's game hears of it.</summary>
        public void Retire()
        {
            scattered.Remove(this);
            all.Remove(this);
            Destroy(gameObject);
        }

        /// <summary>Where it is: on a friend's game, where they last said it is.</summary>
        public Vector3 PoseP => !NetMine && netHas ? netPos : transform.position;
        public Quaternion PoseQ => !NetMine && netHas ? netRot : transform.rotation;
        /// <summary>Lying still (or not moved by physics here).</summary>
        public bool AtRest => rb == null || rb.isKinematic || rb.IsSleeping() || rb.linearVelocity.sqrMagnitude < 0.0025f && rb.angularVelocity.sqrMagnitude < 0.01f;

        // (a drawn rock sat in the ground: it comes loose once the ground round it's dug this far below where it was)
        float looseBelow = float.NegativeInfinity;
        float EdgeGround(DigSite site)
        {
            Vector3 p = transform.position; float r = Mathf.Max(radius, 0.3f), lo = site.SurfaceY(p);
            lo = Mathf.Min(lo, site.SurfaceY(p + new Vector3(r, 0f, 0f)), site.SurfaceY(p - new Vector3(r, 0f, 0f)));
            return Mathf.Min(lo, site.SurfaceY(p + new Vector3(0f, 0f, r)), site.SurfaceY(p - new Vector3(0f, 0f, r)));
        }

        /// <summary>Dump the rock part of a load as boulders (split into pieces no bigger than 1.5 m^3).</summary>
        public static void SpawnFromLoad(Vector3 ground, MaterialLoad rocks)
        {
            float v = rocks.rock > 0f ? rocks.rock : rocks.volume;
            int pieces = Mathf.Clamp(Mathf.CeilToInt(v / 1.5f), 1, 6);
            for (int i = 0; i < pieces; i++)
            {
                float r = RadiusFor(v / pieces) / 0.9f;
                Vector2 o = Random.insideUnitCircle * (0.3f + r) * (pieces > 1 ? 1f : 0.2f);
                Spawn(ground + new Vector3(o.x, r + 0.25f + i * 0.2f, o.y), r, false);
            }
        }

        /// <summary>
        /// A bucket digging at `tip`: grabs the nearest free boulder within reach that fits in `freeSpace`.
        /// Returns it as a rock-only load (or empty).
        /// </summary>
        public static MaterialLoad TryScoop(Vector3 tip, float reach, float freeSpace)
        {
            Boulder best = null; float bd = float.MaxValue;
            foreach (var b in all)
            {
                if (b == null || b.embedded || b.NetBusy || b.volume > freeSpace) continue;
                float d = Vector3.Distance(b.transform.position, tip) - b.radius;
                if (d < reach && d < bd) { bd = d; best = b; }
            }
            if (best == null) return default;
            var load = MaterialLoad.Rocks(best.volume);
            NetGone?.Invoke(best);
            Destroy(best.gameObject);
            all.Remove(best);
            return load;
        }

        /// <summary>A ripper tooth going past breaks stuck boulders loose.</summary>
        public static void Loosen(Vector3 p, float r)
        {
            foreach (var b in all)
                if (b != null && b.embedded && Vector3.Distance(b.transform.position, p) < r + b.radius) b.Free();
        }

        public void Free()
        {
            if (!embedded) return;
            if (!NetMine) Claim(); // (our machine broke it loose: our game runs it now)
            embedded = false;
            Parked = false;
            NetDirty = true;
            var site = DigSite.At(transform.position);
            if (site != null && site.Contains(transform.position))
            {
                // (Dec 2026, "fix the rocks popping in like 5cm above the ground") the ground under it goes down to its underside: it
                // sits in the hollow it was in, and is shoved or rolled up out of it, never lifted or fired out
                var col = GetComponent<Collider>();
                Bounds bb = col != null ? col.bounds : new Bounds(transform.position, Vector3.one * radius * 2f);
                bb.Expand(new Vector3(0.04f, 0f, 0.04f)); bb.center += Vector3.down * 0.01f;
                Physics.SyncTransforms();
                site.Socket(bb, col);
                site.Flush(0); // the physics ground must already have the hole in it
            }
            rb.isKinematic = false;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            if (bedded) Unbed(); // (broken loose: no longer held by the ground it had settled into, only by the hollow it sits in)
            rb.WakeUp();
        }

        void Awake() { if (rb == null) rb = GetComponent<Rigidbody>(); }

        // ------------------------------------------------------------------ lying in a bucket

        RockShell onShell; Vector3 shellP, shellN; float shellF, shellW, shellT = -1f;
        /// <summary>The bucket it's lying in or on right now (null if none).</summary>
        public RockShell InBucket => onShell != null && Time.fixedTime - shellT <= Time.fixedDeltaTime * 1.5f ? onShell : null;
        /// <summary>(tests) how hard it's pressed onto the bucket's steel (N).</summary>
        public float ShellPress => InBucket != null ? shellF : 0f;

        // a bucket's steel: the contacts this step (summed over the plates it touches)
        void TouchShell(Collision c, RockShell s)
        {
            if (shellT != Time.fixedTime) { shellT = Time.fixedTime; onShell = s; shellP = Vector3.zero; shellN = Vector3.zero; shellF = 0f; shellW = 0f; }
            int k = c.contactCount;
            if (k == 0) return;
            float f = c.impulse.magnitude / Mathf.Max(1e-4f, Time.fixedDeltaTime);
            Vector3 p = Vector3.zero, n = Vector3.zero;
            for (int i = 0; i < k; i++)
            {
                var cp = c.GetContact(i);
                p += cp.point;
                Vector3 cn = cp.normal;
                if (Vector3.Dot(cn, transform.position - cp.point) < 0f) cn = -cn; // (pointing out of the steel, into the rock)
                n += cn;
            }
            p /= k;
            float w = Mathf.Max(f, 1f);
            shellP += p * w; shellN += n.normalized * w; shellW += w; shellF += f;
        }

        /// <summary>
        /// Lying in a bucket: the bucket's plates are moved by physics, so ordinary friction carries the rock along with
        /// them, as far as it holds (tip the bucket past about 30 degrees, or swing it hard, and the rock slides). Its
        /// weight leans on the machine.
        /// </summary>
        void Carry()
        {
            var s = InBucket;
            if (s == null || shellW <= 0f || shellN.sqrMagnitude < 1e-8f) return;
            Vector3 n = shellN.normalized, p = shellP / shellW;
            Vector3 F = -n * Mathf.Min(shellF, rb.mass * 40f);
            if (!float.IsFinite(F.x) || !float.IsFinite(F.y) || !float.IsFinite(F.z)) return;
            var body = s.Body;
            if (body != null && !body.isKinematic) body.AddForceAtPosition(F, p);
        }

        // (Dec 12 2026, the player's save: 350-611 rocks, 1-1.8 ms a frame) the ground piece it's on is kept (DigSite.At looked through every
        // one of ~140 pieces, for every rock, every step); one sat in the ground looks at the ground round it again only once that piece's
        // heights have changed (or once a second); the sand & gravel yard is only looked for under it with a yard nearby
        DigSite siteHere; int siteEdits = -1; float siteLookAt;
        /// <summary>(tests) false: every rock looks for its ground and round it every step (the way before Dec 12 2026; OLD_ROCKS=1).</summary>
        public static bool QuietRocks = System.Environment.GetEnvironmentVariable("OLD_ROCKS") != "1";
        DigSite SiteHere()
        {
            if (!QuietRocks) return DigSite.At(transform.position);
            Vector3 p = transform.position;
            if (siteHere == null || !siteHere.isActiveAndEnabled || !siteHere.Contains(p)) { siteHere = DigSite.At(p); siteEdits = -1; }
            return siteHere;
        }
        static AggregateYard[] yards; static float yardsAt = -99f;
        static bool YardNear(Vector3 p)
        {
            if (!QuietRocks) return true;
            if (Time.time - yardsAt > 5f) { yards = FindObjectsByType<AggregateYard>(FindObjectsSortMode.None); yardsAt = Time.time; }
            foreach (var y in yards) if (y != null && (y.transform.position - p).sqrMagnitude < 60f * 60f) return true;
            return false;
        }

        void FixedUpdate()
        {
            if (Held || !NetMine || Parked) return; // (a friend's game runs it: it follows what they send; lying still far off)
            if (!embedded) Carry();
            var site = SiteHere();
            if (embedded && float.IsNaN(looseBelow))
            {
                // (a drawn rock sat in the ground: it's loose once the ground round it is dug a third of its size below where it was)
                if (site != null && site.Contains(transform.position)) looseBelow = EdgeGround(site) - radius * 0.3f;
                shoved = Mathf.Max(0f, shoved - Time.fixedDeltaTime * 0.5f);
                return;
            }
            // a rock tipped into the sand & gravel yard's bay is sold there
            if (!embedded && (sellCheck -= Time.fixedDeltaTime) <= 0f)
            {
                sellCheck = 0.5f;
                if (rb.linearVelocity.sqrMagnitude < 1f && YardNear(transform.position) && MaterialTransfer.FindReceiverBelow(transform.position + Vector3.up * radius, null, out _) is AggregateYard yard)
                {
                    yard.Receive(MaterialLoad.Rocks(volume));
                    NetGone?.Invoke(this);
                    Destroy(gameObject);
                    return;
                }
            }
            if (embedded && QuietRocks && site != null && site.HeightEdits == siteEdits && Time.time < siteLookAt)
            {
                shoved = Mathf.Max(0f, shoved - Time.fixedDeltaTime * 0.5f); // (nothing's changed round it since it last looked)
                return;
            }
            if (embedded && site != null) { siteEdits = site.HeightEdits; siteLookAt = Time.time + 1f; }
            if (embedded)
            {
                if (DrawnLook) { if (site != null && site.Contains(transform.position) && EdgeGround(site) < looseBelow) Free(); }
                else if (site == null || !site.Contains(transform.position) || site.SurfaceY(transform.position) < transform.position.y - radius * 0.3f) Free();
                shoved = Mathf.Max(0f, shoved - Time.fixedDeltaTime * 0.5f);
            }
            else if (transform.position.y < -60f) { NetGone?.Invoke(this); Destroy(gameObject); }
            else if (rb.linearVelocity.sqrMagnitude > 64f) rb.linearVelocity = rb.linearVelocity.normalized * 8f; // a bucket clipping it doesn't fire it across the map
            else if (site != null && site.Contains(transform.position) && transform.position.y < site.SurfaceY(transform.position) - radius * 1.2f)
            {
                // slipped through the ground (dirt moved under it): put it back on top
                site.Flush(0);
                transform.position = new Vector3(transform.position.x, site.SurfaceY(transform.position) + radius, transform.position.z);
                rb.linearVelocity = Vector3.zero;
            }
        }

        void OnCollisionEnter(Collision c)
        {
            if (Parked && NetMine && c.rigidbody != null && !c.rigidbody.isKinematic) Unpark(); // (something ran into it lying still)
            if (bedded && c.rigidbody != null && c.rigidbody != rb) Unbed();
            OnCollisionStay(c);
        }

        bool bedded;
        public bool Bedded => bedded;
        static PhysicsMaterial bedMat;
        void Bed()
        {
            bedded = true;
            rb.angularDamping = 8f; rb.linearDamping = 2f;
            bedMat ??= new PhysicsMaterial("Bedded rock") { staticFriction = 1.2f, dynamicFriction = 1f, frictionCombine = PhysicsMaterialCombine.Maximum };
            foreach (var c in GetComponents<Collider>()) c.sharedMaterial = bedMat;
        }
        void Unbed()
        {
            bedded = false;
            rb.angularDamping = 0.8f; rb.linearDamping = 0.1f;
            foreach (var c in GetComponents<Collider>()) c.sharedMaterial = null;
        }

        /// <summary>(tests) what it last touched (not the ground).</summary>
        public string LastHit = "";

        void OnCollisionStay(Collision c)
        {
            if (!NetMine) return;
            if (c.collider != null && c.rigidbody != null) LastHit = c.collider.name;
            if (!embedded && !Held && c.collider != null && c.collider.name.StartsWith("Tool Bucket Shell"))
                foreach (var s in RockShell.All)
                    if (s != null && s.IsPlate(c.collider)) { TouchShell(c, s); break; }
            if (!embedded || c.rigidbody == null || c.rigidbody.isKinematic) return;
            // a machine leaning on it: heavy enough and long enough, it pops out
            if (c.rigidbody.mass > rb.mass * 0.8f && c.impulse.magnitude > rb.mass * 0.02f)
            {
                shoved += Time.fixedDeltaTime * 1.5f;
                if (shoved > 0.8f)
                {
                    Free();
                    GameUI.Toast($"Broke a {volume:0.0} m³ boulder loose");
                }
            }
        }

        // ------------------------------------------------------------------ rocks lying about

        static readonly HashSet<Boulder> scattered = new();
        /// <summary>(tests) false: no rocks are put round the map at load.</summary>
        public static bool ScatterOnLoad = true;
        public static int Scattered { get { int n = 0; foreach (var b in scattered) if (b != null) n++; return n; } }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AtLoad()
        {
            if (!ScatterOnLoad || DigSite.Instance == null) return;
            new GameObject("Rock Scatter").AddComponent<ScatterLater>();
        }

        // (a few frames in, once the dig field's ground is built)
        class ScatterLater : MonoBehaviour
        {
            int frames;
            void Update()
            {
                if (++frames < 20) return;
                // (a friend's game: the rocks are the host's, sent when we join)
                if (ScatterOnLoad && Scattered == 0 && !(NetFollower != null && NetFollower())) Scatter();
                Destroy(gameObject);
            }
        }

        public bool IsScattered => scattered.Contains(this);

        /// <summary>The smoke tests: take away the rocks lying about (they'd be in the way of the test spots).</summary>
        public static void ClearScattered()
        {
            foreach (var b in scattered) if (b != null) Destroy(b.gameObject);
            scattered.Clear();
        }

        /// <summary>
        /// Loose rocks and boulders lying about: through the dig field, from a big stone you can roll into a bucket to
        /// a boulder only a dozer will move, and more over the land round it. They sit on the ground as real rocks
        /// (the same every game). Returns how many were put down.
        /// </summary>
        public static int Scatter(int inField = 34, int round = 46)
        {
            var site = DigSite.Instance;
            if (site == null) return 0;
            var keep = Random.state;
            Random.InitState(7741);
            var ground = new HashSet<Collider>(site.GetComponentsInChildren<Collider>(true));
            foreach (var t in Object.FindObjectsByType<TerrainCollider>(FindObjectsSortMode.None)) ground.Add(t);
            var near = new Collider[16];
            int made = 0;
            bool Clear(Vector3 p, float r)
            {
                int n = Physics.OverlapSphereNonAlloc(p + Vector3.up * (r + 0.4f), r + 1.6f, near, ~0, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < n; i++) if (!ground.Contains(near[i])) return false;
                foreach (var o in all) if (o != null && (o.transform.position - p).sqrMagnitude < (o.radius + r + 1.5f) * (o.radius + r + 1.5f)) return false;
                return true;
            }
            Rect f = site.FieldRect;
            for (int a = 0, n = 0; a < inField * 12 && n < inField; a++)
            {
                float r = Mathf.Lerp(0.3f, 1.1f, Mathf.Pow(Random.value, 1.6f));
                var p = new Vector3(Random.Range(f.xMin + 8f, f.xMax - 8f), 0f, Random.Range(f.yMin + 8f, f.yMax - 8f));
                p.y = site.SurfaceY(p);
                // (not on a steep bank: it'd roll off it)
                float s = r + 0.5f, dx = site.SurfaceY(p + Vector3.right * s) - site.SurfaceY(p - Vector3.right * s), dz = site.SurfaceY(p + Vector3.forward * s) - site.SurfaceY(p - Vector3.forward * s);
                if (Mathf.Sqrt(dx * dx + dz * dz) / (2f * s) > 0.33f) continue;
                if (!Clear(p, r)) continue;
                Put(p, r); n++; made++;
            }
            Vector2 mid = f.center;
            float span = Mathf.Max(f.width, f.height) * 0.5f;
            for (int a = 0, n = 0; a < round * 15 && n < round; a++)
            {
                float r = Mathf.Lerp(0.4f, 1.5f, Mathf.Pow(Random.value, 1.4f));
                Vector2 d = Random.insideUnitCircle.normalized * Random.Range(span + 15f, span + 320f);
                var top = new Vector3(mid.x + d.x, 600f, mid.y + d.y);
                if (!Physics.Raycast(top, Vector3.down, out var hit, 1200f, ~0, QueryTriggerInteraction.Ignore)) continue;
                if (!(hit.collider is TerrainCollider) || hit.normal.y < 0.95f) continue;
                if (f.Contains(new Vector2(hit.point.x, hit.point.z))) continue;
                if (Mathf.Abs(hit.point.x) > 280f || Mathf.Abs(hit.point.z) > 280f) continue; // (not at the edge of the world)
                if (!Clear(hit.point, r)) continue;
                Put(hit.point, r); n++; made++;
            }
            Random.state = keep;
            return made;
        }

        static void Put(Vector3 ground, float r)
        {
            // (settled into the ground a little, like a rock that's lain there for years)
            var b = Spawn(ground + Vector3.up * (r * 0.5f), r, false);
            b.transform.rotation = Quaternion.Euler(Random.Range(-8f, 8f), Random.Range(0f, 360f), Random.Range(-8f, 8f));
            scattered.Add(b);
            // (a rock that's lain there for years is bedded in: it doesn't roll off down the hill by itself, until
            // something knocks it)
            b.Bed();
            b.NetDirty = false; // (every game has its own till a friend joins: then the host's are sent)
        }

        // ------------------------------------------------------------------ multiplayer

        // Each rock is run by one player's game (whoever's machine last moved it; at first whoever dug it out or
        // dumped it, and the host for the ones lying about). That game moves it by physics and sends where it is
        // while it moves; on everyone else's game it's a copy that follows (kinematic: their machines don't shove
        // it, and it never sells or falls on its own there). A machine coming up to a rock at rest takes it over.
        public int NetId;
        /// <summary>Hooked up by World/CountryNature.cs: a friend's country rock arrived; every rock went.</summary>
        public static System.Action<Boulder> CountryShown; public static System.Action CountryCleared;
        [System.NonSerialized] public bool NetMine = true;
        [System.NonSerialized] public int NetSeq;
        [System.NonSerialized] public ulong NetOwner;
        /// <summary>Changed in a way a friend must hear about now (spawned, broken loose, taken over).</summary>
        [System.NonSerialized] public bool NetDirty = true;
        /// <summary>When a friend's update last moved it (it's still on their game a moment after they stop sending).</summary>
        [System.NonSerialized] public float NetHeard = -99f;
        /// <summary>A friend's game is moving it right now: leave it to them.</summary>
        public bool NetBusy => !NetMine && Time.time - NetHeard < 0.5f;
        /// <summary>(sending) where it was when last sent, and whether it was moving.</summary>
        [System.NonSerialized] public Vector3 NetSentP; [System.NonSerialized] public Quaternion NetSentQ; [System.NonSerialized] public bool NetWasMoving;
        /// <summary>Riding in a friend's bucket or truck bed (on their game).</summary>
        public bool NetHeldThere { get; private set; }
        public int Variant { get; private set; }
        public Vector3 Squash { get; private set; }
        /// <summary>Which buried rock of the ground it was (-1: not one): a friend's ground marks it dug out.</summary>
        [System.NonSerialized] public int BuriedIndex = -1;
        /// <summary>Hooked up by NetSession: a rock is gone (scooped into a load, sold, fell off the world).</summary>
        public static System.Action<Boulder> NetGone;
        /// <summary>Hooked up by NetSession: true on a friend's game (the host's rocks are the ones there).</summary>
        public static System.Func<bool> NetFollower;
        /// <summary>Hooked up by NetSession: this player's id.</summary>
        public static ulong NetMe;

        static System.Random idRng;
        static int NewId()
        {
            idRng ??= new System.Random(System.Environment.TickCount ^ System.Diagnostics.Process.GetCurrentProcess().Id * 7919);
            return idRng.Next(1, int.MaxValue);
        }

        /// <summary>Our game runs it now (our machine came up to it, picked it up, broke it loose).</summary>
        public void Claim()
        {
            if (!NetMine)
            {
                NetMine = true; NetSeq++; NetOwner = NetMe;
                NetHeldThere = false; Parked = false;
                foreach (var c in GetComponents<Collider>()) c.enabled = !Held;
                rb.isKinematic = embedded || Held;
                rb.interpolation = Held ? RigidbodyInterpolation.None : RigidbodyInterpolation.Interpolate;
                netHas = false;
                if (!rb.isKinematic) rb.WakeUp();
            }
            NetDirty = true;
        }

        /// <summary>A friend's game runs it: from now on it follows what they send.</summary>
        public void NetSetRemote(int seq, ulong owner)
        {
            NetSeq = seq; NetOwner = owner;
            if (!NetMine) return;
            NetMine = false; Parked = false;
            Held = false; // (a container of ours holding it lets go: see ClumpContainer)
            if (!rb.isKinematic) { rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero; }
            rb.isKinematic = true;
            rb.interpolation = RigidbodyInterpolation.None;
        }

        Vector3 netPos; Quaternion netRot; bool netHas; float netAt = -9f;

        /// <summary>What a friend's game sent for it.</summary>
        public void NetApply(Vector3 p, Quaternion q, bool isEmbedded, bool heldThere, bool isBedded)
        {
            // (Dec 2026: "moving it right now" is a rock going somewhere, not one creeping a centimetre as the dirt under it settles: one
            // that never quite lay still on its owner's game could never be scooped up or taken over on a friend's)
            float gap = Mathf.Clamp(Time.time - netAt, 0.02f, 0.25f); netAt = Time.time;
            if (!netHas || (p - netPos).magnitude / gap > 0.25f || Quaternion.Angle(q, netRot) / gap > 30f) NetHeard = Time.time;
            if (!netHas && (transform.position - p).sqrMagnitude > 1e-6f) transform.SetPositionAndRotation(p, q);
            netPos = p; netRot = q; netHas = true;
            embedded = isEmbedded;
            if (heldThere != NetHeldThere) { NetHeldThere = heldThere; foreach (var c in GetComponents<Collider>()) c.enabled = !heldThere; }
            if (isBedded && !bedded) Bed(); else if (!isBedded && bedded) Unbed();
        }

        void Update()
        {
            if (NetMine || !netHas) return;
            float k = 1f - Mathf.Exp(-Time.deltaTime * 14f);
            if ((transform.position - netPos).sqrMagnitude > 25f) transform.SetPositionAndRotation(netPos, netRot);
            else transform.SetPositionAndRotation(Vector3.Lerp(transform.position, netPos, k), Quaternion.Slerp(transform.rotation, netRot, k));
        }

        /// <summary>A rock a friend's game sent that we haven't got: made here, as theirs.</summary>
        public static Boulder NetMake(int id, Vector3 p, Quaternion q, float radius, Vector3 squash, int variant, bool isEmbedded, bool isScattered, int seq, ulong owner)
        {
            // (one of the map's drawn rocks: from its own shape, as on their game)
            var look = id < 0 ? (CountryLook?.Invoke(id) ?? BedLook?.Invoke(id)) : null;
            var b = look.HasValue ? Drawn(id, look.Value.mesh, look.Value.mats, p, q, look.Value.scale, radius, isEmbedded) : null;
            if (b == null) b = Make(p, q, radius, squash, Mathf.Clamp(variant, 0, 3), isEmbedded, id);
            else if (isEmbedded) b.looseBelow = float.NaN;
            if (isScattered) scattered.Add(b);
            if (look.HasValue) b.Bed();
            if (id < 0) CountryShown?.Invoke(b); // (a country rock: its scenery goes here too)
            b.NetDirty = false;
            b.NetSetRemote(seq, owner);
            return b;
        }

        /// <summary>Gone on a friend's game: gone here (not sent back).</summary>
        public void NetRemove()
        {
            scattered.Remove(this);
            all.Remove(this);
            Destroy(gameObject);
        }

        /// <summary>A friend joined our game, or we joined theirs: every rock here goes (the host's come next).</summary>
        public static void NetClearAll()
        {
            foreach (var b in new List<Boulder>(all)) if (b != null) Destroy(b.gameObject);
            all.Clear();
            scattered.Clear();
            CountryCleared?.Invoke();
        }

        static Material Fallback()
        {
            if (fallbackMat == null)
            {
                var sh = Shader.Find("HDRP/Lit") ?? Shader.Find("Standard");
                fallbackMat = new Material(sh) { color = new Color(0.45f, 0.44f, 0.42f) };
            }
            return fallbackMat;
        }

        /// <summary>Low-poly rock: a jittered icosahedron, one subdivision, flat shaded. Unit radius.</summary>
        static Mesh RockMesh(int variant)
        {
            meshes ??= new Mesh[4];
            if (meshes[variant] != null) return meshes[variant];
            float t = (1f + Mathf.Sqrt(5f)) / 2f;
            var v = new List<Vector3>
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
            var mid = new Dictionary<long, int>();
            int Mid(int a, int b)
            {
                long k = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                if (mid.TryGetValue(k, out int i)) return i;
                v.Add((v[a] + v[b]) * 0.5f);
                return mid[k] = v.Count - 1;
            }
            var tris = new List<int>();
            for (int i = 0; i < f.Length; i += 3)
            {
                int a = f[i], b = f[i + 1], c = f[i + 2];
                int ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
                tris.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
            }
            var rng = new System.Random(variant * 977 + 13);
            for (int i = 0; i < v.Count; i++)
                v[i] = v[i].normalized * (0.78f + (float)rng.NextDouble() * 0.36f);
            // flatten one side a little: rocks tend to sit on a face
            for (int i = 0; i < v.Count; i++) if (v[i].y < -0.55f) v[i] = new Vector3(v[i].x, -0.55f - (v[i].y + 0.55f) * 0.3f, v[i].z);
            var fv = new Vector3[tris.Count];
            var fi = new int[tris.Count];
            for (int i = 0; i < tris.Count; i++) { fv[i] = v[tris[i]]; fi[i] = i; }
            var m = new Mesh { name = "Rock" + variant, vertices = fv, triangles = fi };
            m.RecalculateNormals(); m.RecalculateBounds();
            return meshes[variant] = m;
        }
    }
}
