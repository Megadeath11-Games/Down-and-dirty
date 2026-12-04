using System.Collections.Generic;
using System.IO;
using FPSBase.Core;
using UnityEngine;

namespace FPSBase.Vehicles
{
    /// <summary>
    /// (Dec 2026, "The way I want to change attachments between buckets is you can just hit an unload attachment button that will unload
    /// whatever attachment you want from the machine and it spawns just in front of the blade, and then you can use a hot key to disconnect
    /// your quick hitch with your bucket on it and it falls off with real gravity, and then you line up your new bucket and re-enable your
    /// quick hitch, and store your old bucket with the scrolling menu on the machine.")
    /// An excavator's bucket off its quick hitch: a real body, lying about (set down off the machine from its store, or let go off the
    /// hitch and fallen), its weight its size's, its collider its drawn shape, in the paint of the machine it came off. It's made for one
    /// machine model (`model`, the machine's name): a machine of that model with its hitch open couples it when the hitch is lined up over
    /// its pins, or stores it from the machine's menu. Kept in the save, and in multiplayer the game that last moved it runs it, as the
    /// concrete blocks are (Net/NetAttach.cs). MiniExcavatorBuckets.cs is the machine's side of it.
    /// </summary>
    public class LooseBucket : Interactable
    {
        public const int Dig = 0, Clean = 1;
        public static string KindName(int k) => k == Clean ? "clean-up bucket" : "digging bucket";

        /// <summary>A bucket's drawn shape, in the frame of the hitch's pin (the bucket's pivot, its scale taken out): what a loose one
        /// is made of. Its pins (`ear`): the point of it nearest the pin, where the hitch takes hold of it.</summary>
        public class Shape
        {
            public string model; public int kind;
            public readonly List<(Mesh mesh, Material[] mats, Matrix4x4 m)> parts = new();
            public Mesh hull; public Bounds bounds; public Vector3 ear; public float mass; public Vector3[] pts;
            /// <summary>(Dec 2026) its steel made solid as drawn (HullFit's pieces on the bucket), in the same frame as its meshes.</summary>
            public readonly List<(Mesh mesh, Matrix4x4 m, MeshColliderCookingOptions o)> solid = new();
        }

        static readonly List<LooseBucket> all = new();
        public static IReadOnlyList<LooseBucket> All => all;

        /// <summary>The machine model it's made for (its name), which bucket it is, and the dealer listing its paint is from (-1: not known).</summary>
        public string model; public int kind; public int paint = -1;
        [System.NonSerialized] public Shape shape;
        public Rigidbody Body { get; private set; }
        public Collider Col { get; private set; }
        /// <summary>Where its pins are, in the world.</summary>
        public Vector3 EarWorld => transform.TransformPoint(shape != null ? shape.ear : Vector3.zero);

        // ---- multiplayer: whoever last moved it runs it; on everyone else's game it's a copy that follows
        public int NetId;
        [System.NonSerialized] public bool NetMine = true;
        [System.NonSerialized] public int NetSeq;
        [System.NonSerialized] public bool NetDirty = true;
        Vector3 netPos; Quaternion netRot = Quaternion.identity; bool netHas;
        /// <summary>Buckets coupled or stored on this game: the others take them away too (Net/NetAttach.cs sends these).</summary>
        public static readonly List<int> NetGoneIds = new();

        // the machine it just came off: it doesn't collide with it till they're clear of each other (let go, it's in among the linkage)
        Transform ignoring; readonly List<Collider> ignoringCols = new();
        float ignoreCheck, madeAt, fallCheck;

        void OnEnable() { if (!all.Contains(this)) all.Add(this); }
        /// <summary>(tests) log what it touches.</summary>
        public static bool LogHits;
        void OnCollisionStay(Collision c)
        {
            if (!LogHits || Time.frameCount % 15 != 0) return;
            var ct = c.contactCount > 0 ? c.GetContact(0) : default;
            Debug.Log($"HITLOG loose {name}: its {(c.contactCount > 0 ? ct.thisCollider.name : "?")} touches {c.collider.name} on {c.collider.transform.root.name} (layer {c.collider.gameObject.layer}), sep {(c.contactCount > 0 ? ct.separation : 0f):0.000} at y {transform.position.y:0.00}");
        }
        void OnDisable() { all.Remove(this); }

        public override string Prompt => $"{Cap(KindName(kind))} for the {model}  ({(Body != null ? Body.mass : 0f):N0} kg)";
        static string Cap(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpper(s[0]) + s.Substring(1);

        public override void Interact(PlayerInteractor player)
        {
            GameUI.Toast($"{Cap(KindName(kind))} for the {model}: line the machine's open quick hitch up over its pins and press {Controls.N(GameAction.SwapBucket)}, or store it from the machine's menu");
        }

        /// <summary>The materials on each of its meshes, in order (they go onto the machine's bucket when it's coupled).</summary>
        public List<Material[]> Materials()
        {
            var l = new List<Material[]>();
            foreach (var mr in GetComponentsInChildren<MeshRenderer>(true)) l.Add(mr.sharedMaterials);
            return l;
        }

        // ------------------------------------------------------------------ its shape

        static readonly Dictionary<string, (Mesh hull, Bounds b, Vector3 ear, Vector3[] pts)> hulls = new();

        /// <summary>
        /// The shape of excavator `ex`'s bucket `kind` (its meshes under `root`, which hangs under `home` on the hitch, under the pin
        /// `pivot`), in the pin's frame without its scale. Works on a machine in the world or on a prefab.
        /// </summary>
        public static Shape ShapeOf(MiniExcavator ex, int kind, Transform root, Transform home, Transform pivot)
        {
            if (ex == null || root == null || home == null || pivot == null) return null;
            var s = new Shape { model = ex.displayName, kind = kind };
            Matrix4x4 toPivot = Matrix4x4.Scale(pivot.lossyScale) * pivot.worldToLocalMatrix * home.localToWorldMatrix
                * Matrix4x4.TRS(root.localPosition, root.localRotation, root.localScale) * root.worldToLocalMatrix;
            bool readable = true;
            var key = new System.Text.StringBuilder().Append(kind).Append('/');
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                var mr = mf.GetComponent<MeshRenderer>();
                if (mf.sharedMesh == null || mr == null) continue;
                var m = toPivot * mf.transform.localToWorldMatrix;
                s.parts.Add((mf.sharedMesh, mr.sharedMaterials, m));
                if (!mf.sharedMesh.isReadable) readable = false;
                key.Append(mf.sharedMesh.GetInstanceID()).Append(':').Append(Mathf.RoundToInt(m.m03 * 1000f)).Append(',').Append(Mathf.RoundToInt(m.m13 * 1000f)).Append(',').Append(Mathf.RoundToInt(m.m23 * 1000f)).Append(';');
            }
            if (s.parts.Count == 0) return null;
            foreach (var mc in root.GetComponentsInChildren<MeshCollider>(true))
                if (mc.name == HullFit.ToolName && mc.sharedMesh != null) s.solid.Add((mc.sharedMesh, toPivot * mc.transform.localToWorldMatrix, mc.cookingOptions));
            string k = key.ToString();
            if (!hulls.TryGetValue(k, out var h))
            {
                Mesh hull = null; Vector3[] pts;
                if (readable)
                {
                    var ci = new List<CombineInstance>();
                    foreach (var p in s.parts) for (int sm = 0; sm < p.mesh.subMeshCount; sm++) ci.Add(new CombineInstance { mesh = p.mesh, subMeshIndex = sm, transform = p.m });
                    hull = new Mesh { name = $"{s.model} {KindName(kind)} hull", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                    hull.CombineMeshes(ci.ToArray(), true, true);
                    pts = hull.vertices;
                }
                else
                {
                    // (meshes that can't be read: the corners of their boxes)
                    var l = new List<Vector3>();
                    foreach (var p in s.parts)
                    {
                        var b = p.mesh.bounds;
                        for (int i = 0; i < 8; i++) l.Add(p.m.MultiplyPoint3x4(b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1))));
                    }
                    pts = l.ToArray();
                }
                var bb = new Bounds(pts[0], Vector3.zero);
                Vector3 ear = pts[0]; float ed = float.MaxValue;
                foreach (var p in pts) { bb.Encapsulate(p); float d = p.sqrMagnitude; if (d < ed) { ed = d; ear = p; } }
                ear.x = 0f; // (the middle of its width)
                // (a few thousand points are plenty to set it down by)
                if (pts.Length > 4000) { var f = new Vector3[4000]; for (int i = 0; i < f.Length; i++) f[i] = pts[(int)((long)i * pts.Length / f.Length)]; pts = f; }
                h = (hull, bb, ear, pts);
                if (hulls.Count > 64) hulls.Clear();
                hulls[k] = h;
            }
            s.hull = h.hull; s.bounds = h.b; s.ear = h.ear; s.pts = h.pts;
            // its weight: a bucket with its linkage is about a thirtieth of its machine (the 20 t's 1.4 m3 bucket is three quarters of a tonne)
            var body = ex.GetComponent<Rigidbody>();
            float mm = body != null ? body.mass : 5000f;
            s.mass = Mathf.Clamp(mm * 0.035f * (kind == Clean ? 0.9f : 1f), 40f, 9000f);
            return s;
        }

        /// <summary>The shape of `model`'s bucket `kind`, from the dealer's machine in that paint (any paint, else one in the world).</summary>
        public static Shape ShapeFor(string model, int kind, int paint)
        {
            MiniExcavator src = null;
            var dealer = Object.FindFirstObjectByType<FPSBase.Mining.VehicleDealer>();
            if (dealer != null && dealer.listings != null)
            {
                if (paint >= 0 && paint < dealer.listings.Length && dealer.listings[paint].prefab != null)
                {
                    var e = dealer.listings[paint].prefab.GetComponent<MiniExcavator>();
                    if (e != null && e.displayName == model) src = e;
                }
                if (src == null)
                    foreach (var l in dealer.listings)
                    {
                        if (l.prefab == null) continue;
                        var e = l.prefab.GetComponent<MiniExcavator>();
                        if (e != null && e.displayName == model) { src = e; break; }
                    }
            }
            if (src == null) foreach (var v in VehicleBase.All) if (v is MiniExcavator e && e.displayName == model) { src = e; break; }
            return src != null ? src.BucketShape(kind) : null;
        }

        /// <summary>Turned about its pins so they're straight up over the middle of it: how it's set down on the ground.</summary>
        public static Quaternion EarUp(Shape s)
        {
            Vector3 e = s.ear - s.bounds.center; e.x = 0f;
            if (e.sqrMagnitude < 1e-6f) return Quaternion.identity;
            return Quaternion.AngleAxis(Mathf.Atan2(-e.z, e.y) * Mathf.Rad2Deg, Vector3.right);
        }

        /// <summary>Its lowest point below its frame's origin, turned `q` (m, negative: below).</summary>
        public static float Bottom(Shape s, Quaternion q)
        {
            float lo = float.MaxValue;
            foreach (var p in s.pts) lo = Mathf.Min(lo, (q * p).y);
            return lo == float.MaxValue ? 0f : lo;
        }

        /// <summary>A loose bucket of shape `s` at p, q (its frame is the hitch pin's), a real body that falls and lies where it lands.</summary>
        public static LooseBucket Make(Shape s, int paint, Vector3 p, Quaternion q, int netId = 0)
        {
            if (s == null) return null;
            var go = new GameObject($"Loose {KindName(s.kind)} ({s.model})");
            go.SetActive(false);
            go.transform.SetPositionAndRotation(p, q);
            foreach (var (mesh, mats, m) in s.parts)
            {
                var c = new GameObject("Mesh");
                c.transform.SetParent(go.transform, false);
                c.transform.localPosition = m.GetColumn(3); c.transform.localRotation = m.rotation; c.transform.localScale = m.lossyScale;
                c.AddComponent<MeshFilter>().sharedMesh = mesh;
                c.AddComponent<MeshRenderer>().sharedMaterials = mats;
            }
            Collider col;
            if (s.hull != null) { var mc = go.AddComponent<MeshCollider>(); mc.sharedMesh = s.hull; mc.convex = true; col = mc; }
            else { var bc = go.AddComponent<BoxCollider>(); bc.center = s.bounds.center; bc.size = s.bounds.size; col = bc; }
            // (Dec 2026) its steel as drawn is what it lies on and what hits it; its one rough hull stays (where it is, what it's
            // touching, what's looked at) but hits nothing
            if (s.solid.Count > 0)
            {
                go.layer = HullFit.GhostLayer;
                var sg = new GameObject(HullFit.ToolName);
                sg.transform.SetParent(go.transform, false);
                foreach (var (mesh, m, o) in s.solid)
                {
                    var c = new GameObject(HullFit.ToolName);
                    c.transform.SetParent(sg.transform, false);
                    c.transform.localPosition = m.GetColumn(3); c.transform.localRotation = m.rotation; c.transform.localScale = m.lossyScale;
                    // (cooked as on the machine: a game built with its meshes cooked ahead uses that, not cooking them all as it falls)
                    var pc = c.AddComponent<MeshCollider>(); pc.cookingOptions = o; pc.convex = true; pc.sharedMesh = mesh;
                }
            }
            var body = go.AddComponent<Rigidbody>();
            body.mass = s.mass;
            body.linearDamping = 0.05f; body.angularDamping = 0.6f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            var lb = go.AddComponent<LooseBucket>();
            lb.model = s.model; lb.kind = s.kind; lb.paint = paint; lb.shape = s;
            lb.Body = body; lb.Col = col;
            lb.NetId = netId != 0 ? netId : Random.Range(1, int.MaxValue);
            lb.madeAt = Time.time;
            go.SetActive(true);
            return lb;
        }

        /// <summary>Off the machine `ex`: no collisions with it till it's clear of all of it.</summary>
        public void IgnoreWhileClear(MiniExcavator ex)
        {
            if (ex == null || Col == null) return;
            ignoring = ex.transform; ignoringCols.Clear();
            var mine = GetComponentsInChildren<Collider>(true);
            foreach (var c in ex.GetComponentsInChildren<Collider>(true))
                if (c != null && !c.isTrigger && !(c is CharacterController)) { ignoringCols.Add(c); foreach (var o in mine) Physics.IgnoreCollision(o, c, true); }
            ignoreCheck = 0.3f;
        }

        void StopIgnoring()
        {
            if (Col != null) { var mine = GetComponentsInChildren<Collider>(true); foreach (var c in ignoringCols) if (c != null) foreach (var o in mine) if (o != null) Physics.IgnoreCollision(o, c, false); }
            ignoringCols.Clear(); ignoring = null;
        }

        bool TouchingIgnored()
        {
            foreach (var c in ignoringCols)
            {
                if (c == null || !c.enabled || !c.gameObject.activeInHierarchy || c is TerrainCollider) continue;
                if (!Col.bounds.Intersects(c.bounds)) continue;
                if (Physics.ComputePenetration(Col, transform.position, transform.rotation, c, c.transform.position, c.transform.rotation, out _, out _)) return true;
            }
            return false;
        }

        /// <summary>Taken away: coupled onto a machine, stored on one, collected. `tell`: the other players' games take it away too.</summary>
        public void Remove(bool tell = true)
        {
            if (tell && FPSBase.Net.NetSession.InSession && !NetGoneIds.Contains(NetId)) NetGoneIds.Add(NetId);
            StopIgnoring();
            gameObject.SetActive(false);
            Destroy(gameObject);
        }

        public static LooseBucket Find(int id)
        {
            foreach (var b in all) if (b != null && b.NetId == id) return b;
            return null;
        }

        /// <summary>Every loose bucket gone (a save being loaded), on this game only.</summary>
        public static void ClearAll()
        {
            foreach (var b in new List<LooseBucket>(all)) if (b != null) b.Remove(false);
        }

        void Update()
        {
            if (!NetMine && netHas)
            {
                float k = 1f - Mathf.Exp(-Time.deltaTime * 14f);
                if ((transform.position - netPos).sqrMagnitude > 25f) transform.SetPositionAndRotation(netPos, netRot);
                else transform.SetPositionAndRotation(Vector3.Lerp(transform.position, netPos, k), Quaternion.Slerp(transform.rotation, netRot, k));
            }
        }

        void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            if (ignoring != null && (ignoreCheck -= dt) <= 0f)
            {
                ignoreCheck = 0.25f;
                if ((ignoring.position - transform.position).sqrMagnitude > 900f || !TouchingIgnored()) StopIgnoring();
            }
            if (!NetMine || Body == null || Body.isKinematic || Time.time - madeAt < 0.5f) return;
            if ((fallCheck -= dt) > 0f) return;
            fallCheck = 0.5f;
            // pushed down into the dirt, or out of the world: put back on top of the ground, still
            var b = Col.bounds; Vector3 c = b.center;
            var site = FPSBase.Mining.DigSite.At(c);
            if (site != null && site.Contains(c))
            {
                float g = site.SurfaceY(c);
                if (c.y < g - 0.02f) PutOnTop(g - b.min.y + 0.03f);
            }
            else if (c.y < (FPSBase.World.WorldGen.Generated ? FPSBase.World.WorldGen.GroundY(c.x, c.z) - 40f : -300f))
            {
                float top = float.MinValue;
                foreach (var hit in Physics.RaycastAll(new Vector3(c.x, 3000f, c.z), Vector3.down, 6000f, ~0, QueryTriggerInteraction.Ignore))
                    if (!hit.collider.transform.IsChildOf(transform) && hit.collider.attachedRigidbody == null && hit.point.y > top) top = hit.point.y;
                if (top > float.MinValue) PutOnTop(top - b.min.y + 0.05f);
            }
        }

        void PutOnTop(float lift)
        {
            Vector3 p = transform.position + Vector3.up * lift;
            transform.position = p; Body.position = p;
            Body.linearVelocity = Vector3.zero; Body.angularVelocity = Vector3.zero;
            NetDirty = true;
        }

        // ------------------------------------------------------------------ multiplayer

        /// <summary>This game runs it now (we moved it).</summary>
        public void Claim()
        {
            if (!NetMine) { NetMine = true; NetSeq++; Body.isKinematic = false; Body.interpolation = RigidbodyInterpolation.Interpolate; }
            NetDirty = true;
        }

        /// <summary>A friend's game runs it: it follows what they send.</summary>
        public void NetSetRemote(int seq)
        {
            NetSeq = seq; NetMine = false;
            Body.isKinematic = true; Body.interpolation = RigidbodyInterpolation.None;
        }

        public void NetTarget(Vector3 p, Quaternion q) { netPos = p; netRot = q; netHas = true; }

        public static void NetWriteOne(BinaryWriter w, LooseBucket b)
        {
            w.Write(b.NetId); w.Write(b.NetSeq); w.Write(b.model ?? ""); w.Write((byte)b.kind); w.Write(b.paint);
            var p = b.transform.position; var q = b.transform.rotation;
            w.Write(p.x); w.Write(p.y); w.Write(p.z); w.Write(q.x); w.Write(q.y); w.Write(q.z); w.Write(q.w);
        }

        /// <summary>A friend's game says where one of theirs is (a new one: made here, following them).</summary>
        public static LooseBucket NetReadOne(BinaryReader r)
        {
            int id = r.ReadInt32(), seq = r.ReadInt32(); string model = r.ReadString(); int kind = r.ReadByte(), paint = r.ReadInt32();
            var p = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            var q = new Quaternion(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            var b = Find(id);
            if (b == null)
            {
                b = Make(ShapeFor(model, kind, paint), paint, p, q, id);
                if (b == null) return null;
                b.NetSetRemote(seq);
            }
            else
            {
                if (seq < b.NetSeq) return b;               // an old update from whoever ran it before
                if (b.NetMine && seq == b.NetSeq) return b; // (we took it at the same moment: ours stands)
                if (b.NetMine || seq > b.NetSeq) b.NetSetRemote(seq);
            }
            b.NetTarget(p, q);
            return b;
        }

        /// <summary>A friend coupled or stored it: it's gone here too.</summary>
        public static void NetGone(int id) { var b = Find(id); if (b != null) b.Remove(false); }

        // ------------------------------------------------------------------ the save

        const int SaveTag = 0x41544348; // "ATCH": the excavator buckets lying about off their machines

        public static void SaveWrite(BinaryWriter w)
        {
            var list = new List<LooseBucket>();
            foreach (var b in all) if (b != null && b.shape != null) list.Add(b);
            w.Write(SaveTag); w.Write(list.Count);
            foreach (var b in list)
            {
                w.Write(b.model ?? ""); w.Write((byte)b.kind); w.Write(b.paint);
                var p = b.transform.position; var q = b.transform.rotation;
                w.Write(p.x); w.Write(p.y); w.Write(p.z); w.Write(q.x); w.Write(q.y); w.Write(q.z); w.Write(q.w);
            }
        }

        /// <summary>From the save: each put back where it lay. A save from before has none (nothing read).</summary>
        public static int SaveRead(BinaryReader r)
        {
            if (r.BaseStream.Length - r.BaseStream.Position < 8) return 0;
            long at = r.BaseStream.Position;
            if (r.ReadInt32() != SaveTag) { r.BaseStream.Position = at; return 0; }
            int n = r.ReadInt32(), made = 0;
            for (int i = 0; i < n; i++)
            {
                string model = r.ReadString(); int kind = r.ReadByte(), paint = r.ReadInt32();
                var p = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                var q = new Quaternion(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                var b = Make(ShapeFor(model, kind, paint), paint, p, q);
                if (b == null) continue;
                b.Body.Sleep();
                made++;
            }
            return made;
        }
    }
}
