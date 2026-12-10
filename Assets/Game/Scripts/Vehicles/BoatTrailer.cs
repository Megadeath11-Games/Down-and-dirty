using System.Collections.Generic;
using FPSBase.Core;
using UnityEngine;

namespace FPSBase.Vehicles
{
    /// <summary>
    /// (Dec 10 2026) The jetboat's trailer: carpeted bunks the hull sits on, keel rollers, a bow stop and a hand winch on a post.
    /// Back it into the river and from its menu winch the boat on (it's pulled up the bunks to the bow stop and strapped down),
    /// or launch it (the strap comes off and it slides back off the bunks into the water). A boat parked close behind it on dry
    /// ground can be winched on too. It rides strapped down like a machine chained on a deck.
    /// </summary>
    [RequireComponent(typeof(Trailer))]
    public class BoatTrailer : MonoBehaviour
    {
        [Tooltip("Where the boat sits when it's on (its keel on the rollers, its bow at the stop).")]
        public Transform boatSeat;
        [Tooltip("The strap from the winch to the bow eye: shown while a boat's on.")]
        public GameObject strap;
        [Tooltip("The back of the bunks: launching needs it under water.")]
        public Transform sternEnd;
        [Tooltip("How far behind the back of the bunks a boat can be winched from (m).")]
        public float reach = 9f;
        public float winchSpeed = 1.1f;

        Trailer trl;
        JetBoat moving; bool loading; float moveT, moveDur; Vector3 fromP; Quaternion fromR;
        float scanAt;

        public Trailer Trailer => trl != null ? trl : (trl = GetComponent<Trailer>());
        public bool Busy => moving != null;

        /// <summary>The boat on it now (null: none).</summary>
        public JetBoat Boat
        {
            get
            {
                foreach (var v in VehicleBase.All) if (v is JetBoat b && Trailer.Carries(b)) return b;
                return null;
            }
        }

        /// <summary>The back of the bunks is under water (deep enough for the boat to float on and off).</summary>
        public bool SternWet(out float depth)
        {
            depth = 0f;
            Vector3 p = sternEnd != null ? sternEnd.position : transform.TransformPoint(new Vector3(0f, 0.5f, -2.8f));
            if (!JetBoat.WaterTop(p, out float top)) return false;
            depth = top - p.y;
            return depth > 0.15f;
        }

        /// <summary>The nearest boat that could be winched on (nobody in it, not on a trailer, close behind).</summary>
        public JetBoat NearBoat(out float dist)
        {
            dist = 1e9f; JetBoat best = null;
            Vector3 st = sternEnd != null ? sternEnd.position : transform.position;
            foreach (var v in VehicleBase.All)
            {
                if (!(v is JetBoat b) || b.Occupied || b.RidingTrailer || b.NetRemote || b.NetRemoteDriven || b.transform.parent != null) continue;
                Vector3 bow = b.transform.TransformPoint(new Vector3(0f, 0.5f, 2.6f));
                float d = Mathf.Min(Vector3.Distance(bow, st), Vector3.Distance(b.transform.position, boatSeat.position));
                if (d < dist) { dist = d; best = b; }
            }
            return dist <= reach ? best : null;
        }

        void Update()
        {
            var b = Boat;
            if (strap != null && strap.activeSelf != (b != null && moving == null)) strap.SetActive(b != null && moving == null);
        }

        void FixedUpdate()
        {
            if (moving != null) { StepMove(); return; }
            // (from a save, or set down there: a boat sitting in its place on the bunks is strapped down)
            if (Time.time < scanAt) return;
            scanAt = Time.time + 0.5f;
            if (Boat != null || boatSeat == null) return;
            foreach (var v in VehicleBase.All)
            {
                if (!(v is JetBoat b) || b.Occupied || b.RidingTrailer || b.NetRemote || b.transform.parent != null) continue;
                if (Vector3.Distance(b.transform.position, boatSeat.position) < 0.45f && Quaternion.Angle(b.transform.rotation, boatSeat.rotation) < 12f)
                    Strap(b);
            }
        }

        public void AddOptions(List<InteractOption> list)
        {
            if (boatSeat == null) return;
            bool towing = Trailer.Moving;
            var b = Boat;
            if (moving != null)
            {
                list.Add(new InteractOption { label = loading ? "Winching the boat on..." : "Launching the boat...", enabled = false });
                return;
            }
            if (b != null)
            {
                bool wet = SternWet(out float d);
                list.Add(new InteractOption
                {
                    label = wet ? "Launch the boat   (strap off: it slides back off into the river)" : "Launch the boat   (back the trailer into the river first)",
                    enabled = wet && !towing, note = towing ? "stop first" : "back the trailer down into the river until the back of the bunks is under water",
                    run = p => StartLaunch(b),
                });
            }
            else
            {
                var nb = NearBoat(out float dist);
                list.Add(new InteractOption
                {
                    label = nb != null ? $"Winch the boat on   ({dist:0.0} m behind)" : "Winch a boat on   (float or park the jetboat right behind the trailer)",
                    enabled = nb != null && !towing, note = towing ? "stop first" : $"bring the jetboat's bow up to the back of the trailer (within {reach:0} m), nobody in it",
                    run = p => StartWinch(nb),
                });
            }
        }

        /// <summary>Pull `b` up onto the bunks (false if it can't now).</summary>
        public bool StartWinch(JetBoat b)
        {
            if (b == null || moving != null || Boat != null || boatSeat == null) return false;
            var rb = b.GetComponent<Rigidbody>();
            if (rb == null) return false;
            BeginMove(b, true);
            float dist = Vector3.Distance(b.transform.position, boatSeat.position);
            moveDur = Mathf.Clamp(dist / winchSpeed, 1.5f, 12f);
            GameUI.Toast("Winching the boat on...");
            return true;
        }

        /// <summary>Let the boat off the back (false if it can't now).</summary>
        public bool StartLaunch(JetBoat b)
        {
            if (b == null || moving != null || !SternWet(out _)) return false;
            Trailer.ReleaseCargo(b);
            BeginMove(b, false);
            moveDur = 3.2f;
            GameUI.Toast("Strap off: the boat slides back into the river");
            return true;
        }

        void BeginMove(JetBoat b, bool on)
        {
            moving = b; loading = on; moveT = 0f;
            fromP = b.transform.position; fromR = b.transform.rotation;
            var rb = b.GetComponent<Rigidbody>();
            rb.isKinematic = true;
            Ignore(b, true);
        }

        void StepMove()
        {
            var b = moving;
            if (b == null || boatSeat == null) { moving = null; return; }
            var rb = b.GetComponent<Rigidbody>();
            moveT += Time.fixedDeltaTime / Mathf.Max(0.1f, moveDur);
            float s = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(moveT));
            Vector3 toP; Quaternion toR;
            if (loading)
            {
                // up the bunks: first round to line up behind the trailer, then straight up to the stop
                Vector3 behind = boatSeat.position - boatSeat.forward * 2.5f;
                toR = boatSeat.rotation;
                toP = s < 0.5f ? Vector3.Lerp(fromP, behind, s * 2f) : Vector3.Lerp(behind, boatSeat.position, (s - 0.5f) * 2f);
                rb.MoveRotation(Quaternion.Slerp(fromR, toR, Mathf.Clamp01(s * 1.6f)));
                rb.MovePosition(toP);
            }
            else
            {
                // off the back: down the bunks and out over the end, still lined up with the trailer
                toR = boatSeat.rotation;
                toP = boatSeat.position - boatSeat.forward * 6.2f + Vector3.up * 0.05f;
                rb.MovePosition(Vector3.Lerp(fromP, toP, s));
                // (it comes off level, whatever slope the trailer's backed down)
                rb.MoveRotation(Quaternion.Slerp(fromR, Quaternion.LookRotation(Vector3.ProjectOnPlane(boatSeat.forward, Vector3.up), Vector3.up), s));
            }
            if (moveT < 1f) return;
            moving = null;
            Ignore(b, false);
            if (loading)
            {
                b.transform.SetPositionAndRotation(boatSeat.position, boatSeat.rotation);
                rb.position = boatSeat.position; rb.rotation = boatSeat.rotation;
                Strap(b);
                GameUI.Toast("Boat winched on and strapped down");
            }
            else
            {
                rb.isKinematic = false;
                rb.linearVelocity = -boatSeat.forward * 0.6f + Trailer.Body.linearVelocity;
                Ignore(b, true); // (clear of the bunks for a moment as it floats off)
                ignoreUntil = Time.time + 2f; ignoreBoat = b;
                GameUI.Toast("Boat launched: get in and drive it off");
            }
        }

        float ignoreUntil; JetBoat ignoreBoat;
        void LateUpdate()
        {
            if (ignoreBoat != null && Time.time > ignoreUntil) { Ignore(ignoreBoat, false); ignoreBoat = null; }
        }

        void Strap(JetBoat b)
        {
            var rb = b.GetComponent<Rigidbody>();
            if (rb == null) return;
            rb.isKinematic = false; // (the chains keep how it was: it's a floating boat again when it comes off)
            rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero;
            Trailer.LoadCargo(b);
        }

        void Ignore(JetBoat b, bool on)
        {
            var theirs = b.GetComponentsInChildren<Collider>(true);
            var mine = GetComponentsInChildren<Collider>(true);
            foreach (var a in theirs) foreach (var m in mine) if (a != null && m != null) Physics.IgnoreCollision(a, m, on);
        }
    }
}
