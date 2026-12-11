using System.Collections.Generic;
using FPSBase.Core;
using UnityEngine;

namespace FPSBase.Vehicles
{
    /// <summary>
    /// (Dec 10 2026) The jetboat's trailer: carpeted bunks the hull sits on, keel rollers, a bow stop and a winch on a post.
    /// (Dec 10 2026, "when backing the trailer into the water the boat starts to float off the trailer with a short rope that floats
    /// on the water and has physics keeps it near the boat which you can untie. and same for loading. you tie your rope when ur close
    /// and pull out of the water and it slowly guides its self onto the trailer")
    /// Launching: back it down into the river and once the water's deep enough to lift it, the boat floats up off the bunks on its
    /// own (the strap comes off) and drifts back on its short bow rope, tied to the winch post: the current swings it about on the
    /// end of it, the rope floating on the water. Untie the rope from the trailer's menu and it's free.
    /// Loading: with the trailer backed in, bring the boat up behind it and tie its bow rope on from the menu: the winch takes the
    /// slack in and pulls it up over the bunks. Pull the trailer out of the water and the bunks (laid to the hull's vee, so they
    /// centre it) take its weight as the water lets it go; the winch draws it up to the bow stop and it's strapped down.
    /// The bunks and the rope are forces on the boat, worked out on the game that runs the boat (a friend's boat on your trailer is
    /// held on their game, where it floats; you see it where they have it).
    /// </summary>
    [RequireComponent(typeof(Trailer))]
    public class BoatTrailer : MonoBehaviour
    {
        [Tooltip("Where the boat sits when it's on (its keel on the rollers, its bow at the stop).")]
        public Transform boatSeat;
        [Tooltip("The strap from the winch to the bow eye: shown while a boat's on.")]
        public GameObject strap;
        [Tooltip("The back of the bunks: the boat floats off and on over it.")]
        public Transform sternEnd;
        [Tooltip("How far a boat's bow can be from the back of the bunks to tie its rope on (m).")]
        public float reach = 9f;
        [Tooltip("How fast the winch reels the bow rope in (m/s).")]
        public float reelSpeed = 0.45f;
        [Tooltip("How much rope it floats back on, launched (m).")]
        public float ropeOut = 3f;
        [Tooltip("How hard the winch can pull (N): more than that and it stalls.")]
        public float winchPull = 14000f;

        static readonly List<BoatTrailer> all = new();
        public static IReadOnlyList<BoatTrailer> All => all;
        void OnEnable() => all.Add(this);
        void OnDisable() => all.Remove(this);

        Trailer trl;
        public Trailer Trailer => trl != null ? trl : (trl = GetComponent<Trailer>());
        /// <summary>(old tests) nothing's moved by hand any more: the rope and bunks do it.</summary>
        public bool Busy => false;

        // the bunks: in the seat's frame (the boat sitting in its place has its own frame there)
        const float BunkX = 0.55f, BunkBack = -2.82f, BunkFront = 0.98f, RollBack = 1.0f, RollFront = 2.35f;
        static readonly float BunkTop = BunkX * Mathf.Tan(12f * Mathf.Deg2Rad);
        static Vector3[] bunkPts, keelPts;

        /// <summary>The boats on its bunks as forces (the trailer's own colliders let them through).</summary>
        readonly HashSet<JetBoat> held = new();
        float scanAt, floatAt, ignoreAt;
        // how the seat is moving (the trailer may be a friend's copy, moved by their updates)
        Vector3 seatPos, seatVel, seatAng; Quaternion seatRot; bool seatHas;

        /// <summary>The boat strapped on it now (null: none). On a friend's game: their boat riding in its place.</summary>
        public JetBoat Boat
        {
            get
            {
                foreach (var v in VehicleBase.All)
                    if (v is JetBoat b && ((Trailer.Carries(b) && !b.NetRemote) || (b.NetRemote && b.RidingTrailer && boatSeat != null && Vector3.Distance(b.transform.position, boatSeat.position) < 0.4f))) return b;
                return null;
            }
        }

        /// <summary>The boat tied to it by its bow rope (null: none).</summary>
        public JetBoat Roped { get { foreach (var v in VehicleBase.All) if (v is JetBoat b && b.RopeTo == this) return b; return null; } }

        /// <summary>The back of the bunks is under water.</summary>
        public bool SternWet(out float depth)
        {
            depth = 0f;
            Vector3 p = sternEnd != null ? sternEnd.position : transform.TransformPoint(new Vector3(0f, 0.5f, -2.8f));
            if (!JetBoat.WaterTop(p, out float top)) return false;
            depth = top - p.y;
            return depth > 0.15f;
        }

        /// <summary>Where the bow rope's tied on the winch post (for this boat: its bow eye's height, just ahead of the bow stop).</summary>
        public Vector3 RopeAnchor(JetBoat b) => boatSeat.TransformPoint(AnchorLocal(b));
        static Vector3 AnchorLocal(JetBoat b) { var e = b != null ? b.BowEyeLocal : new Vector3(0f, 0.9f, 2.79f); return e + new Vector3(0f, -0.06f, 0.24f); }
        /// <summary>How much rope's out with the boat sitting in its place (m).</summary>
        static float SeatedRope(JetBoat b) => (AnchorLocal(b) - (b != null ? b.BowEyeLocal : Vector3.zero)).magnitude;

        /// <summary>The nearest boat whose bow rope could be tied on (nobody in it, not on a trailer, bow near the back of the bunks).</summary>
        public JetBoat NearBoat(out float dist)
        {
            dist = 1e9f; JetBoat best = null;
            Vector3 st = sternEnd != null ? sternEnd.position : transform.position;
            foreach (var v in VehicleBase.All)
            {
                if (!(v is JetBoat b) || b.Occupied || b.NetRemoteDriven || b.RidingTrailer || b.RopeTo != null || b.transform.parent != null) continue;
                float d = Mathf.Min(Vector3.Distance(b.BowEye, st), Vector3.Distance(b.BowEye, RopeAnchor(b)));
                if (d < dist) { dist = d; best = b; }
            }
            return dist <= reach ? best : null;
        }

        void Update()
        {
            var b = Boat;
            bool on = b != null;
            if (strap != null && strap.activeSelf != on) strap.SetActive(on);
        }

        void FixedUpdate()
        {
            if (boatSeat == null) return;
            if (bunkPts == null) MakePoints();
            float dt = Time.fixedDeltaTime, now = Time.time;
            // how the seat's moving
            Vector3 sp = boatSeat.position; Quaternion sr = boatSeat.rotation;
            // (moved in one go (set down, a friend's copy catching up a long way): not going that fast)
            if (seatHas && (sp - seatPos).sqrMagnitude > 1f) { seatVel = Vector3.zero; seatAng = Vector3.zero; }
            else if (seatHas)
            {
                seatVel = Vector3.Lerp(seatVel, (sp - seatPos) / dt, 0.5f);
                (sr * Quaternion.Inverse(seatRot)).ToAngleAxis(out float ang, out Vector3 ax);
                if (ang > 180f) ang -= 360f;
                seatAng = Vector3.Lerp(seatAng, float.IsFinite(ax.x) ? ax * (ang * Mathf.Deg2Rad / dt) : Vector3.zero, 0.5f);
            }
            seatPos = sp; seatRot = sr; seatHas = true;

            bool floatCheck = now >= floatAt; if (floatCheck) floatAt = now + 0.25f;
            bool reIgnore = now >= ignoreAt; if (reIgnore) ignoreAt = now + 0.5f;
            foreach (var v in VehicleBase.All)
            {
                if (!(v is JetBoat b) || b == null) continue;
                var rb = b.Body;
                Vector3 s = boatSeat.InverseTransformPoint(b.transform.position);
                bool inZone = Mathf.Abs(s.x) < 1.9f && s.z > -8f && s.z < 3.4f && s.y > -1.6f && s.y < 2.5f;
                bool roped = b.RopeTo == this;
                bool riding = b.RidingTrailer && (Trailer.Carries(b) || (b.NetRemote && s.magnitude < 0.4f));
                bool want = roped || (inZone && (riding || held.Contains(b))); // (roped: the rope and the bunks hold it, wherever it's swung)
                if (want != held.Contains(b) || (want && reIgnore))
                {
                    if (want) held.Add(b); else held.Remove(b);
                    Ignore(b, want);
                }
                if (b.NetRemote && Trailer.Carries(b) && !b.RidingTrailer)
                {
                    // (strapped on here, then a friend's game took it and let it off: unchained on ours too, still their copy)
                    Trailer.ReleaseCargo(b);
                    if (rb != null) rb.isKinematic = true;
                }
                if (b.NetRemote || rb == null) continue; // (the boat's own game holds it)
                if (Trailer.Carries(b))
                {
                    // strapped on: backed in deep enough, the water lifts it off the bunks
                    if (floatCheck && b.FloatShare() > 1.0f) LetOff(b, "The boat floats up off its bunks: its bow rope holds it to the trailer (untie it from the trailer's menu)");
                    continue;
                }
                if (rb.isKinematic || b.RidingTrailer) continue;
                if (held.Contains(b)) Bunks(b, rb);
                if (roped) Rope(b, rb, dt);
            }

            // (from a save, or driven up onto it: a boat sitting still in its place on the bunks, out of the water, is strapped down)
            if (now < scanAt) return;
            scanAt = now + 0.5f;
            if (Boat != null) return;
            foreach (var v in VehicleBase.All)
            {
                if (!(v is JetBoat b) || b.Occupied || b.RidingTrailer || b.NetRemote || b.RopeTo != null || b.Afloat || b.transform.parent != null) continue;
                if (Vector3.Distance(b.transform.position, boatSeat.position) < 0.45f && Quaternion.Angle(b.transform.rotation, boatSeat.rotation) < 12f)
                    Strap(b);
            }
        }

        static void MakePoints()
        {
            var bp = new List<Vector3>();
            foreach (int sd in new[] { -1, 1 })
                foreach (float z in new[] { -2.6f, -1.9f, -1.2f, -0.5f, 0.2f, 0.85f })
                    bp.Add(new Vector3(sd * BunkX, JetBoat.BottomY(BunkX, z), z));
            bunkPts = bp.ToArray();
            var kp = new List<Vector3>();
            foreach (float z in new[] { 1.05f, 1.45f, 1.85f, 2.25f })
            {
                JetBoat.Section(z, out float k, out _, out _, out _, out _);
                kp.Add(new Vector3(0f, k, z));
            }
            keelPts = kp.ToArray();
        }

        int contacts; float normal;
        /// <summary>(tests) how it's holding a boat: on the bunks, the rope.</summary>
        public string Debug(JetBoat b)
        {
            if (b == null) return "-";
            Vector3 s = boatSeat.InverseTransformPoint(b.transform.position);
            return $"held {held.Contains(b)} bunks {contacts} pts {normal:0} N, rope {(b.RopeTo == this ? b.RopeLength.ToString("0.00") : "-")} m pulling {b.RopeTension:0} N, bow {Vector3.Distance(RopeAnchor(b), b.BowEye):0.00} m off, at {s.x:0.00}/{s.y:0.00}/{s.z:0.00} {Quaternion.Angle(b.transform.rotation, boatSeat.rotation):0}°, lift {b.FloatShare():0.00}, jet wet {b.JetWet}, v {b.Body.linearVelocity.magnitude:0.00}, touching {b.Touching}";
        }

        Vector3 SeatPointVel(Vector3 w) => seatVel + Vector3.Cross(seatAng, w - boatSeat.position);

        /// <summary>The bunks (and the keel rollers up front) under the hull: they hold it up where it's down on them, the vee of them
        /// centres it, the wet carpet drags on it.</summary>
        void Bunks(JetBoat b, Rigidbody rb)
        {
            var bt = b.transform;
            contacts = 0; normal = 0f;
            float sin = Mathf.Sin(12f * Mathf.Deg2Rad), cos = Mathf.Cos(12f * Mathf.Deg2Rad);
            for (int i = 0; i < bunkPts.Length + keelPts.Length; i++)
            {
                bool keel = i >= bunkPts.Length;
                Vector3 lp = keel ? keelPts[i - bunkPts.Length] : bunkPts[i];
                Vector3 w = bt.TransformPoint(lp);
                Vector3 s = boatSeat.InverseTransformPoint(w);
                Vector3 nLocal; float pen;
                if (!keel)
                {
                    float sd = Mathf.Sign(lp.x);
                    if (s.z < BunkBack || s.z > BunkFront || Mathf.Abs(s.x - sd * BunkX) > 0.32f) continue;
                    nLocal = new Vector3(-sd * sin, cos, 0f);
                    pen = Vector3.Dot(new Vector3(sd * BunkX, BunkTop, s.z) - s, nLocal);
                }
                else
                {
                    if (s.z < RollBack || s.z > RollFront || Mathf.Abs(s.x) > 0.2f) continue;
                    JetBoat.Section(s.z, out float rk, out _, out _, out _, out _);
                    nLocal = Vector3.up;
                    pen = rk - s.y;
                }
                if (pen <= 0f || pen > 0.35f) continue; // (well under: it came in below them, it isn't on them)
                Vector3 n = boatSeat.TransformDirection(nLocal);
                Vector3 rel = rb.GetPointVelocity(w) - SeatPointVel(w);
                float vn = Vector3.Dot(rel, n);
                float fn = Mathf.Max(0f, 60000f * pen - 3500f * vn);
                Vector3 vt = rel - n * vn;
                float sl = vt.magnitude;
                // (wet carpet's slippery: under water it hardly holds it)
                float mu = JetBoat.WaterTop(w, out float wtop) && wtop > w.y ? 0.05f : 0.3f;
                Vector3 ft = sl > 1e-4f ? -vt / sl * Mathf.Min(mu * fn, 3500f * sl) : Vector3.zero;
                contacts++; normal += fn;
                rb.AddForceAtPosition(n * fn + ft, w, ForceMode.Force);
            }
        }

        /// <summary>The bow rope: slack, it does nothing (it floats); at its length, it holds the boat (and the winch reels it in).</summary>
        void Rope(JetBoat b, Rigidbody rb, float dt)
        {
            Vector3 a = RopeAnchor(b), e = b.BowEye;
            Vector3 d = a - e; float dist = d.magnitude;
            if (dist > b.RopeLength + 4f) { b.Untie(); GameUI.Toast("The bow rope came off"); return; } // (moved off somewhere: it's not holding it)
            Vector3 dir = dist > 1e-4f ? d / dist : Vector3.zero;
            float T = 0f;
            if (dist > b.RopeLength)
            {
                float closing = Vector3.Dot(rb.GetPointVelocity(e) - SeatPointVel(a), dir);
                // (a long rope gives; wound in on the winch, the last bit of it hardly does)
                float k = Mathf.Lerp(80000f, 24000f, Mathf.InverseLerp(0.5f, 3f, b.RopeLength));
                T = Mathf.Clamp(k * (dist - b.RopeLength) - 5000f * closing, 0f, 20000f);
                rb.AddForceAtPosition(dir * T, e, ForceMode.Force);
            }
            b.RopeTension = Mathf.Lerp(b.RopeTension, T, 0.2f);
            if (!b.RopeReel) return;
            // (Dec 10 2026) the guide-ons and the hand on its gunwale: reeled in, it comes in straight behind the trailer instead of
            // the current swinging it round across the back of it on its bow rope
            foreach (float z in new[] { -2.4f, 0.2f })
            {
                Vector3 w = b.transform.TransformPoint(new Vector3(0f, 0.4f, z));
                Vector3 sl = boatSeat.InverseTransformPoint(w);
                if (sl.z < -12f || sl.z > 2f) continue;
                Vector3 rel = rb.GetPointVelocity(w) - SeatPointVel(w);
                float vx = Vector3.Dot(rel, boatSeat.right);
                float fx = Mathf.Clamp(-2600f * sl.x - 1800f * vx, -3200f, 3200f);
                rb.AddForceAtPosition(boatSeat.right * fx, w, ForceMode.Force);
            }
            float seated = SeatedRope(b);
            // the winch: takes in the slack, then pulls it up (it stalls if it's pulling too hard)
            if (dist < b.RopeLength - 0.4f) b.RopeLength = Mathf.Max(seated, dist + 0.2f);
            else if (T < winchPull * 0.8f) b.RopeLength = Mathf.Max(seated, b.RopeLength - reelSpeed * dt);
            // up at the bow stop, sitting down on the bunks out of the water: strapped
            Vector3 s = boatSeat.InverseTransformPoint(b.transform.position);
            // (the last few cranks of the winch and the strap draw it the last bit up to the stop)
            if (b.RopeLength <= seated + 0.01f && dist < seated + 0.4f && Mathf.Abs(s.x) < 0.2f && Mathf.Abs(s.y) < 0.12f && s.z > -0.45f && s.z < 0.2f
                && Quaternion.Angle(b.transform.rotation, boatSeat.rotation) < 6f && b.FloatShare() < 0.35f)
            {
                Strap(b);
                GameUI.Toast("The boat's up on its bunks at the bow stop: strapped down");
            }
        }

        // ------------------------------------------------------------------ the menu

        public void AddOptions(List<InteractOption> list)
        {
            if (boatSeat == null) return;
            bool towing = Trailer.Moving;
            var on = Boat;
            var tied = Roped;
            if (on != null)
            {
                bool wet = SternWet(out _);
                list.Add(new InteractOption
                {
                    label = wet ? "Let the strap off   (it slides back into the river on its bow rope)" : "Boat strapped on   (back the trailer into the river: it floats off on its bow rope)",
                    enabled = wet && !towing && !on.NetRemoteDriven, note = towing ? "stop first" : "back the trailer down into the river until the back of the bunks is under water",
                    run = p => StartLaunch(on),
                });
                return;
            }
            if (tied != null)
            {
                bool friend = tied.NetRemoteDriven || tied.Occupied;
                list.Add(new InteractOption
                {
                    label = $"Untie the bow rope   ({tied.RopeLength:0.0} m out)",
                    enabled = !tied.NetRemoteDriven, note = "someone's driving it: they're pulling on the rope",
                    run = p => Untie(tied),
                });
                if (!tied.RopeReel)
                    list.Add(new InteractOption
                    {
                        label = "Winch it in   (reel the bow rope in: pull the trailer out and it rides up onto the bunks)",
                        enabled = !friend, note = "nobody in it",
                        run = p => Reel(tied),
                    });
                else
                    list.Add(new InteractOption { label = $"Winching it in: {tied.RopeLength:0.0} m out   (pull the trailer out of the water and it rides up the bunks)", enabled = false });
                return;
            }
            var nb = NearBoat(out float dist);
            list.Add(new InteractOption
            {
                label = nb != null ? $"Tie the bow rope on and winch it in   ({dist:0.0} m off)" : "Tie a boat's bow rope on   (bring the jetboat's bow up behind the trailer)",
                enabled = nb != null && !towing, note = towing ? "stop first" : $"float the jetboat up behind the backed-in trailer, its bow within {reach:0} m, nobody in it",
                run = p => StartWinch(nb),
            });
        }

        /// <summary>Tie `b`'s bow rope on and reel it in (false if it can't now).</summary>
        public bool StartWinch(JetBoat b)
        {
            if (b == null || boatSeat == null || Boat != null || b.RidingTrailer || b.Occupied || b.NetRemoteDriven) return false;
            if (!Own(b)) return false;
            float dist = Vector3.Distance(RopeAnchor(b), b.BowEye);
            b.Tie(this, Mathf.Max(dist, SeatedRope(b)), true);
            GameUI.Toast("Bow rope tied on: the winch takes it in. Pull the trailer out of the water and it rides up the bunks");
            return true;
        }

        /// <summary>Let the strap off a boat that's on (the trailer backed in): it goes back on its bow rope (false if it can't now).</summary>
        public bool StartLaunch(JetBoat b)
        {
            if (b == null || !SternWet(out _) || b.NetRemoteDriven) return false;
            bool remote = b.NetRemote;
            if (!Own(b)) return false;
            if (remote) Strap(b); // (it was riding here on their game: on ours now, before it's let off)
            LetOff(b, "Strap off: the boat slides back into the river on its bow rope (untie it from the trailer's menu)");
            return true;
        }

        public void Untie(JetBoat b)
        {
            if (b == null || b.RopeTo != this) return;
            if (!Own(b)) return;
            b.Untie();
            GameUI.Toast("Bow rope untied: the boat's free");
        }

        public void Reel(JetBoat b)
        {
            if (b == null || b.RopeTo != this) return;
            if (!Own(b)) return;
            b.Tie(this, b.RopeLength, true);
            GameUI.Toast("The winch takes the bow rope in: pull the trailer out of the water and the boat rides up the bunks");
        }

        /// <summary>This game runs the boat from now (a friend's: taken over, as getting in it would), so what's done to it sticks.</summary>
        static bool Own(JetBoat b)
        {
            if (b.NetRemoteDriven) return false;
            if (b.NetRemote) b.NetTakeOver();
            return !b.NetRemote;
        }

        void LetOff(JetBoat b, string toast)
        {
            Trailer.ReleaseCargo(b);
            var rb = b.Body;
            // (off the bunks it eases back down them, the way a boat floats off a backed-in trailer)
            if (rb != null) { rb.isKinematic = false; rb.linearVelocity = SeatPointVel(b.transform.position) - boatSeat.forward * 0.5f; rb.angularVelocity = Vector3.zero; }
            held.Add(b); Ignore(b, true);
            b.KeepOutOfGround(); // (a trailer backed hard into a steep bank: the hull may be down in it)
            b.Tie(this, SeatedRope(b) + ropeOut, false);
            GameUI.Toast(toast);
        }

        /// <summary>(tests) let the strap off wherever the trailer is, wet or not.</summary>
        public void TestLetOff(JetBoat b) => LetOff(b, "(test) strap off");

        /// <summary>Put `b` in its place and strap it down (a save loading, the winch done, a test).</summary>
        public void Strap(JetBoat b)
        {
            var rb = b.Body;
            if (rb == null) return;
            b.Untie();
            rb.isKinematic = true;
            b.transform.SetPositionAndRotation(boatSeat.position, boatSeat.rotation);
            rb.position = boatSeat.position; rb.rotation = boatSeat.rotation;
            rb.isKinematic = false; // (the chains keep how it was: it's a floating boat again when it comes off)
            rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero;
            Trailer.LoadCargo(b);
        }

        void Ignore(JetBoat b, bool on)
        {
            var theirs = b.GetComponentsInChildren<Collider>(true);
            var mine = GetComponentsInChildren<Collider>(true);
            foreach (var a in theirs) foreach (var m in mine) if (a != null && m != null && !(m is WheelCollider)) Physics.IgnoreCollision(a, m, on);
        }
    }
}
