using System.Collections.Generic;
using FPSBase.Core;
using UnityEngine;

namespace FPSBase.Vehicles
{
    /// <summary>
    /// (Nov 29 2026, "add a water truck similar in size to the 10 ton dump truck with dually tires. with a hose your character can get out and
    /// drag and drop in water and go back to the machine and there is a control panel on the side of back of it that controls the pump and you
    /// can suck out and pump water to transfer it if needed ... make sure the control panel has a retract hose option or free wheel so you can
    /// walk with the hose and when your done just retract it back in")
    /// A single rear axle water truck on duals, built like the usual road-construction water truck: a 2,000 US gallon (7.57 m³) steel tank, a
    /// 3 inch self-priming centrifugal pump off the power take-off (about 400 US gal a minute, 25 L/s, and it can lift water 7.5 m up out of
    /// a creek), and 30 m (100 ft) of 3 inch hose on a reel at the back. The panel at the back on the kerb side runs it: the pump off, sucking
    /// in or pumping out, and the reel locked, free-wheeling (walk the hose out as far as you like) or winding it back in. Take the hose off the
    /// reel, carry it, drop it in a creek, a pond or another water truck's hatch, and work the pump from the panel.
    /// </summary>
    public class WaterTruck : DumpPickup
    {
        [Header("Water tank and pump")]
        public float tankCapacity = 7.57f;      // m³ (2,000 US gal)
        public float pumpRate = 0.025f;         // m³/s (400 US gal/min)
        public float suctionLift = 7.5f;        // m: the most it can lift water up to the pump
        public float hoseLength = 30f;          // m (100 ft)
        public Transform reel, reelOut, panel, hatch, pumpAt;

        public enum Pump { Off, Fill, Discharge }
        public enum Reel { Lock, FreeWheel, Retract }
        public enum Hose { Stowed, Held, Down }

        public float Water { get; private set; }
        public Pump PumpMode { get; private set; }
        public Reel ReelMode { get; private set; } = Reel.Lock;
        public Hose HoseState { get; private set; }
        public float PaidOut { get; private set; }
        /// <summary>m³ a second moving through the pump right now (+ in, - out).</summary>
        public float Flow { get; private set; }
        public Vector3 NozzlePos => nozzle != null ? nozzle.position : reelOut != null ? reelOut.position : transform.position;
        public float Pumped { get; private set; }
        public string PumpWhy { get; private set; } = "";

        public static readonly List<WaterTruck> All = new();
        float emptyMass = -1f;
        Rigidbody rb;
        Transform nozzle; HoseNozzle nozzleI; Collider nozzleCol;
        PlayerInteractor holder; int heldFrame;
        readonly List<Transform> segs = new(); readonly List<Transform> spray = new();
        Transform swirl; float swirlOn;
        /// <summary>(tests) the water's being drawn down into the strainer here this frame.</summary>
        public bool Swirling => swirl != null && swirl.gameObject.activeSelf;
        static Material hoseMat, waterMat, steelMat, foamMat, swirlMat;
        const int Segs = 28;

        protected override void OnEnable() { base.OnEnable(); All.Add(this); }
        protected override void OnDisable() { base.OnDisable(); All.Remove(this); }
        void OnDestroy()
        {
            if (nozzle != null) Destroy(nozzle.gameObject);
            foreach (var s in segs) if (s != null) Destroy(s.gameObject);
            foreach (var s in spray) if (s != null) Destroy(s.gameObject);
            if (swirl != null) Destroy(swirl.gameObject);
        }

        void Start()
        {
            if (rb == null) rb = GetComponent<Rigidbody>();
            if (rb != null && emptyMass < 0f) emptyMass = rb.mass;
            capacity = tankCapacity;
            MakeHose();
            SetMass();
        }

        static Material M(ref Material m, Color c, float smooth)
        {
            if (m != null) return m;
            var sh = Shader.Find("HDRP/Lit") ?? Shader.Find("Standard");
            m = new Material(sh) { color = c };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            return m;
        }

        void MakeHose()
        {
            M(ref hoseMat, new Color(0.05f, 0.05f, 0.055f), 0.25f);
            M(ref waterMat, new Color(0.55f, 0.7f, 0.85f, 1f), 0.9f);
            M(ref steelMat, new Color(0.55f, 0.56f, 0.55f), 0.6f);
            // the nozzle: a 3 inch cam-lock coupling and a short steel pipe end (a strainer on it, for sucking up out of a creek)
            var n = new GameObject("Water hose end");
            nozzle = n.transform;
            var pipe = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(pipe.GetComponent<Collider>());
            pipe.transform.SetParent(nozzle, false);
            pipe.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            pipe.transform.localPosition = new Vector3(0f, 0f, 0.2f);
            pipe.transform.localScale = new Vector3(0.09f, 0.2f, 0.09f);
            pipe.GetComponent<MeshRenderer>().sharedMaterial = steelMat;
            var strainer = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(strainer.GetComponent<Collider>());
            strainer.transform.SetParent(nozzle, false);
            strainer.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            strainer.transform.localPosition = new Vector3(0f, 0f, 0.43f);
            strainer.transform.localScale = new Vector3(0.14f, 0.06f, 0.14f);
            strainer.GetComponent<MeshRenderer>().sharedMaterial = hoseMat;
            var col = n.AddComponent<CapsuleCollider>(); col.direction = 2; col.radius = 0.1f; col.height = 0.6f; col.center = new Vector3(0f, 0f, 0.25f); col.isTrigger = true;
            nozzleCol = col;
            nozzleI = n.AddComponent<HoseNozzle>(); nozzleI.truck = this;
            for (int i = 0; i < Segs; i++)
            {
                var s = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Destroy(s.GetComponent<Collider>());
                s.name = "Water hose";
                s.GetComponent<MeshRenderer>().sharedMaterial = hoseMat;
                segs.Add(s.transform);
            }
            // (Nov 29 2026, "if its a small pond you should see it go down noticeably") the water drawn down in a swirl over the strainer
            {
                var sw = new GameObject("Water hose swirl").transform;
                for (int k = 0; k < 3; k++)
                {
                    var arm = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    Destroy(arm.GetComponent<Collider>());
                    arm.transform.SetParent(sw, false);
                    arm.transform.localRotation = Quaternion.Euler(0f, k * 120f, 0f) * Quaternion.Euler(0f, 0f, 0f);
                    arm.transform.localPosition = arm.transform.localRotation * new Vector3(0.25f, 0f, 0.1f);
                    arm.transform.localRotation *= Quaternion.Euler(0f, 35f, 0f);
                    arm.transform.localScale = new Vector3(0.5f, 0.01f, 0.06f);
                    arm.GetComponent<MeshRenderer>().sharedMaterial = M(ref foamMat, new Color(0.85f, 0.9f, 0.92f), 0.8f);
                }
                var hole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Destroy(hole.GetComponent<Collider>());
                hole.transform.SetParent(sw, false);
                hole.transform.localScale = new Vector3(0.22f, 0.006f, 0.22f);
                hole.GetComponent<MeshRenderer>().sharedMaterial = M(ref swirlMat, new Color(0.08f, 0.12f, 0.14f), 0.9f);
                sw.gameObject.SetActive(false);
                swirl = sw;
            }
            for (int i = 0; i < 10; i++)
            {
                var s = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Destroy(s.GetComponent<Collider>());
                s.name = "Water stream";
                s.GetComponent<MeshRenderer>().sharedMaterial = waterMat;
                s.SetActive(false);
                spray.Add(s.transform);
            }
            Stow();
        }

        void SetMass()
        {
            if (rb == null) rb = GetComponent<Rigidbody>();
            if (rb == null) return;
            if (emptyMass < 0f) emptyMass = rb.mass;
            rb.mass = emptyMass + Water * 1000f;
        }

        /// <summary>Tests and saves: this much water in the tank (m³).</summary>
        public void SetWater(float m3) { Water = Mathf.Clamp(m3, 0f, tankCapacity); SetMass(); }
        /// <summary>Tests: work the panel with nobody at it.</summary>
        public void SetPump(Pump p) => PumpMode = p;
        public void SetReel(Reel r) { ReelMode = r; if (r == Reel.Retract && HoseState == Hose.Held) LetGo("The reel's winding the hose in: it pulls it out of your hands"); }
        /// <summary>Tests: the hose end put down here (off the reel).</summary>
        public void TestPutHose(Vector3 at) { HoseState = Hose.Down; holder = null; nozzle.position = at; nozzle.rotation = Quaternion.LookRotation(Vector3.down + transform.forward * 0.01f); PaidOut = Mathf.Max(PaidOut, Mathf.Min(hoseLength, PathLen())); nozzleCol.enabled = true; }

        // ------------------------------------------------------------------ the panel, the hose

        public void PanelOptions(List<InteractOption> list)
        {
            bool mine = !NetRemote;
            const string friend = "a friend's game runs this truck";
            list.Add(new InteractOption { label = PumpMode == Pump.Fill ? "Pump: SUCKING IN  (fill the tank)" : "Pump: suck water in through the hose (fill the tank)", enabled = mine, note = friend, run = p => { PumpMode = PumpMode == Pump.Fill ? Pump.Off : Pump.Fill; Say(); } });
            list.Add(new InteractOption { label = PumpMode == Pump.Discharge ? "Pump: PUMPING OUT  (empty the tank)" : "Pump: pump water out through the hose", enabled = mine, note = friend, run = p => { PumpMode = PumpMode == Pump.Discharge ? Pump.Off : Pump.Discharge; Say(); } });
            if (PumpMode != Pump.Off) list.Add(new InteractOption { label = "Pump: off", enabled = mine, note = friend, run = p => { PumpMode = Pump.Off; Say(); } });
            if (HoseState == Hose.Stowed)
                list.Add(new InteractOption { label = "Take the hose off the reel  (the reel free-wheels)", enabled = mine, note = friend, run = p => TakeHose(p) });
            list.Add(new InteractOption { label = ReelMode == Reel.Retract ? "Reel: WINDING IN" : "Reel: retract the hose (wind it back in)", enabled = mine && HoseState != Hose.Stowed, note = HoseState == Hose.Stowed ? "the hose is on the reel" : friend, run = p => { SetReel(Reel.Retract); Say(); } });
            list.Add(new InteractOption { label = ReelMode == Reel.FreeWheel ? "Reel: FREE-WHEELING" : "Reel: free-wheel (walk the hose out)", enabled = mine, note = friend, run = p => { ReelMode = Reel.FreeWheel; Say(); } });
            list.Add(new InteractOption { label = ReelMode == Reel.Lock ? "Reel: LOCKED" : "Reel: lock (the hose stays out as far as it is)", enabled = mine, note = friend, run = p => { ReelMode = Reel.Lock; Say(); } });
        }

        void Say()
        {
            string pump = PumpMode == Pump.Off ? "pump off" : PumpMode == Pump.Fill ? "pump sucking in" : "pump pumping out";
            string reelS = ReelMode == Reel.Lock ? "reel locked" : ReelMode == Reel.FreeWheel ? "reel free-wheeling" : "reel winding in";
            GameUI.Toast($"Water truck: {pump}, {reelS}  ·  {Water * 1000f:0} of {tankCapacity * 1000f:0} L");
        }

        public string PanelPrompt => $"Water truck pump panel  ·  {Water * 1000f:N0} / {tankCapacity * 1000f:N0} L  ·  {(PumpMode == Pump.Off ? "pump off" : PumpMode == Pump.Fill ? "filling" : "pumping out")}{(PumpWhy.Length > 0 && PumpMode != Pump.Off ? "  (" + PumpWhy + ")" : "")}";

        public void TakeHose(PlayerInteractor p)
        {
            if (p == null) return;
            if (HoseState == Hose.Stowed) { PaidOut = Mathf.Max(PaidOut, 1.5f); if (ReelMode != Reel.Lock) ReelMode = Reel.FreeWheel; else ReelMode = Reel.FreeWheel; }
            HoseState = Hose.Held; holder = p; heldFrame = Time.frameCount;
            nozzleCol.enabled = false;
            GameUI.Toast($"Got the hose: walk it out ({hoseLength:0} m of it). {Controls.N(GameAction.Interact)} with nothing in front of you puts it down; drop it in the water to suck it up");
        }

        void LetGo(string why)
        {
            if (HoseState != Hose.Held) return;
            HoseState = Hose.Down; holder = null;
            Vector3 at = nozzle.position;
            if (Physics.Raycast(at + Vector3.up * 1.5f, Vector3.down, out var h, 6f, ~0, QueryTriggerInteraction.Ignore)) at = h.point + Vector3.up * 0.08f;
            nozzle.position = at;
            nozzle.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(nozzle.forward, Vector3.up).sqrMagnitude > 1e-4f ? Vector3.ProjectOnPlane(nozzle.forward, Vector3.up) : transform.forward, Vector3.up);
            nozzleCol.enabled = true;
            if (why != null) GameUI.Toast(why);
        }

        /// <summary>Put it down where you're looking, a few metres off at most: into the water if that's where you're looking.</summary>
        void PutDown()
        {
            var cam = holder != null ? holder.viewCamera : null;
            Vector3 at = nozzle.position;
            if (cam != null)
            {
                var ray = new Ray(cam.transform.position, cam.transform.forward);
                Vector3 to = cam.transform.position + cam.transform.forward * 3.5f;
                if (Physics.Raycast(ray, out var h, 4.5f, ~0, QueryTriggerInteraction.Ignore) && h.collider.GetComponentInParent<WaterTruck>() != this) to = h.point;
                // (in the water it sinks to the bed: it sucks from the bottom)
                if (Physics.Raycast(to + Vector3.up * 2f, Vector3.down, out var g, 8f, ~0, QueryTriggerInteraction.Ignore)) to = g.point + Vector3.up * 0.1f;
                at = to;
            }
            HoseState = Hose.Down; holder = null;
            nozzle.position = at;
            Vector3 f = cam != null ? Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up) : transform.forward;
            nozzle.rotation = Quaternion.LookRotation((f.sqrMagnitude > 1e-4f ? f.normalized : Vector3.forward) + Vector3.down * 0.3f, Vector3.up);
            nozzleCol.enabled = true;
            GameUI.Toast(InWater(out _) ? "The hose end's in the water: set the pump to suck in at the panel" : HatchOf() != null ? "The hose end's in the other truck's hatch" : "Hose put down");
        }

        void Stow()
        {
            HoseState = Hose.Stowed; holder = null; PaidOut = 0f;
            if (reelOut != null) { nozzle.SetPositionAndRotation(reelOut.position, reelOut.rotation); }
            nozzleCol.enabled = false;
            if (ReelMode == Reel.Retract) ReelMode = Reel.Lock;
        }

        float PathLen()
        {
            Vector3 a = reelOut != null ? reelOut.position : transform.position, b = nozzle.position;
            Vector3 d = b - a; float flat = new Vector2(d.x, d.z).magnitude;
            return flat + Mathf.Abs(d.y) * 0.6f + 0.5f;
        }

        bool InWater(out float depthBelowTop)
        {
            depthBelowTop = 0f;
            Vector3 tip = nozzle.position + nozzle.forward * 0.4f;
            if (!FPSBase.World.RiverWater.DepthAt(tip, out float depth, out float top)) return false;
            depthBelowTop = top - tip.y;
            return depth > 0.06f && depthBelowTop > 0.02f;
        }

        WaterTruck HatchOf()
        {
            Vector3 tip = nozzle.position;
            foreach (var o in All) if (o != null && o != this && o.hatch != null && (o.hatch.position - tip).sqrMagnitude < 1.6f * 1.6f) return o;
            return null;
        }

        // ------------------------------------------------------------------ every frame

        void LateUpdate()
        {
            if (nozzle == null) return;
            float dt = Time.deltaTime;
            swirlOn = Mathf.Max(0f, swirlOn - dt);
            if (!NetRemote) HoseStep(dt);
            DrawHose();
            DrawSwirl(dt);
        }

        void HoseStep(float dt)
        {
            // held: in the right hand, pointing where you look
            if (HoseState == Hose.Held)
            {
                if (holder == null || !holder.isActiveAndEnabled) { LetGo(null); }
                else
                {
                    var cam = holder.viewCamera != null ? holder.viewCamera.transform : holder.transform;
                    Vector3 f = cam.forward;
                    nozzle.SetPositionAndRotation(cam.position + f * 0.55f + cam.right * 0.22f + Vector3.down * 0.42f, Quaternion.LookRotation(f + Vector3.down * 0.15f, Vector3.up));
                    if (Time.frameCount != heldFrame && Controls.Pressed(GameAction.Interact) && holder.Current == null) PutDown();
                }
            }
            float len = HoseState == Hose.Stowed ? 0f : PathLen();
            if (HoseState != Hose.Stowed)
            {
                if (ReelMode == Reel.FreeWheel) PaidOut = Mathf.Clamp(Mathf.Max(PaidOut, len), 0f, hoseLength);
                else if (ReelMode == Reel.Retract)
                {
                    PaidOut = Mathf.Max(0f, PaidOut - 1.4f * dt);
                    if (PaidOut < 1.2f) Stow();
                }
                float limit = ReelMode == Reel.FreeWheel ? hoseLength : PaidOut;
                if (HoseState == Hose.Held && len > limit + 0.4f)
                    LetGo(ReelMode == Reel.Lock ? "The reel's locked: that's as far as the hose goes (free-wheel it at the panel to walk out more)" : $"That's all the hose there is ({hoseLength:0} m): it pulls out of your hands");
                else if (HoseState == Hose.Down && len > limit + 0.05f)
                {
                    // dragged along the ground toward the reel (wound in, or the truck driven off with it out)
                    Vector3 a = reelOut != null ? reelOut.position : transform.position;
                    Vector3 to = Vector3.MoveTowards(nozzle.position, a, Mathf.Min(len - limit, 3f * dt + (len - limit) * 0.5f));
                    if (Physics.Raycast(to + Vector3.up * 1.5f, Vector3.down, out var h, 4f, ~0, QueryTriggerInteraction.Ignore) && h.collider.GetComponentInParent<WaterTruck>() != this) to.y = h.point.y + 0.08f;
                    nozzle.position = to;
                }
            }
            else if (reelOut != null) nozzle.SetPositionAndRotation(reelOut.position, reelOut.rotation);

            // the pump
            Flow = 0f; PumpWhy = "";
            if (PumpMode == Pump.Off) { DrawSpray(false, 0f); return; }
            if (!HasFuel) { PumpWhy = "out of fuel: the pump runs off the engine"; DrawSpray(false, 0f); return; }
            if (HoseState == Hose.Stowed) { PumpWhy = "take the hose off the reel first"; DrawSpray(false, 0f); return; }
            float rate = pumpRate * dt;
            Vector3 tip = nozzle.position + nozzle.forward * 0.4f;
            var other = HatchOf();
            if (PumpMode == Pump.Fill)
            {
                float room = tankCapacity - Water;
                if (room <= 1e-4f) { PumpWhy = "the tank's full"; DrawSpray(false, 0f); return; }
                float got = 0f;
                if (other != null) { got = Mathf.Min(rate, other.Water, room); other.SetWater(other.Water - got); if (got <= 0f) PumpWhy = "the other truck's tank is empty"; }
                else if (InWater(out _))
                {
                    float lift = (pumpAt != null ? pumpAt.position.y : transform.position.y) - tip.y;
                    if (lift > suctionLift) PumpWhy = $"too far down: a pump can't lift water more than {suctionLift:0.0} m";
                    // (from the water right round the strainer: it's drawn down there, and the rest of the pond or creek runs in to fill it)
                    else got = FPSBase.World.RiverWater.TakeAt(tip, 0.5f, Mathf.Min(rate * Mathf.Lerp(1f, 0.5f, lift / suctionLift), room));
                    if (got > 0f) swirlOn = 0.25f;
                    if (got <= 0f && PumpWhy.Length == 0) PumpWhy = "sucking air: not enough water round the hose end";
                }
                else PumpWhy = "the hose end isn't in the water";
                Water += got; Flow = got / Mathf.Max(1e-5f, dt); Pumped += got;
                DrawSpray(false, 0f);
            }
            else
            {
                if (Water <= 1e-4f) { PumpWhy = "the tank's empty"; DrawSpray(false, 0f); return; }
                float give = Mathf.Min(rate, Water);
                if (other != null) { float r2 = Mathf.Min(give, other.tankCapacity - other.Water); other.SetWater(other.Water + r2); give = r2; if (r2 <= 0f) PumpWhy = "the other truck's tank is full"; DrawSpray(false, 0f); }
                else
                {
                    // out the end (a 3 inch hose at 25 L/s: about 5.5 m/s), down onto the ground there or into the water
                    Vector3 v0 = nozzle.forward * 5.5f;
                    Vector3 land = tip; float tt = 0f;
                    for (int k = 0; k < 40; k++) { tt += 0.05f; Vector3 q = tip + v0 * tt + 0.5f * Physics.gravity * tt * tt; if (Physics.Raycast(land, q - land, out var hh, (q - land).magnitude + 0.01f, ~0, QueryTriggerInteraction.Ignore) && hh.collider.GetComponentInParent<WaterTruck>() != this) { land = hh.point; break; } land = q; }
                    float put = FPSBase.World.RiverWater.Covers(land) ? FPSBase.World.RiverWater.AddAt(land, 0.5f, give) : give; // (off the live water it just soaks in)
                    give = Mathf.Min(give, Mathf.Max(put, give));
                    DrawSpray(true, tt);
                }
                Water -= give; Flow = -give / Mathf.Max(1e-5f, dt); Pumped += give;
            }
            Water = Mathf.Clamp(Water, 0f, tankCapacity);
            SetMass();
            hydraulicAmount = Mathf.Max(hydraulicAmount, Mathf.Abs(Flow) > 0f ? 0.5f : 0.2f);
        }

        void DrawSwirl(float dt)
        {
            if (swirl == null) return;
            bool on = swirlOn > 0f && HoseState != Hose.Stowed && (NetRemote ? PumpMode == Pump.Fill && Mathf.Abs(Flow) > 0f : true);
            Vector3 tip = nozzle.position + nozzle.forward * 0.4f;
            if (on && FPSBase.World.RiverWater.DepthAt(tip, out _, out float top))
            {
                if (!swirl.gameObject.activeSelf) swirl.gameObject.SetActive(true);
                swirl.position = new Vector3(tip.x, top + 0.012f, tip.z);
                swirl.Rotate(0f, -260f * dt, 0f, Space.World);
                float k = 0.9f + 0.1f * Mathf.Sin(Time.time * 9f);
                swirl.localScale = new Vector3(k, 1f, k);
            }
            else if (swirl.gameObject.activeSelf) swirl.gameObject.SetActive(false);
        }

        void DrawSpray(bool on, float tFall)
        {
            for (int i = 0; i < spray.Count; i++)
            {
                var s = spray[i];
                if (!on) { if (s.gameObject.activeSelf) s.gameObject.SetActive(false); continue; }
                Vector3 tip = nozzle.position + nozzle.forward * 0.42f, v0 = nozzle.forward * 5.5f;
                float t0 = tFall * i / spray.Count, t1 = tFall * (i + 1) / spray.Count;
                Vector3 a = tip + v0 * t0 + 0.5f * Physics.gravity * t0 * t0, b = tip + v0 * t1 + 0.5f * Physics.gravity * t1 * t1;
                Seg(s, a, b, 0.07f + 0.02f * i / spray.Count + Mathf.PerlinNoise(Time.time * 7f, i) * 0.015f);
                if (!s.gameObject.activeSelf) s.gameObject.SetActive(true);
            }
        }

        static void Seg(Transform s, Vector3 a, Vector3 b, float r)
        {
            Vector3 d = b - a; float l = d.magnitude;
            if (l < 1e-4f) { s.localScale = Vector3.zero; return; }
            s.SetPositionAndRotation((a + b) * 0.5f, Quaternion.FromToRotation(Vector3.up, d / l));
            s.localScale = new Vector3(r, l * 0.5f, r);
        }

        /// <summary>The hose from the reel to its end: off the reel, down to the ground and along it (it lies on the ground, slack).</summary>
        void DrawHose()
        {
            bool show = HoseState != Hose.Stowed;
            for (int i = 0; i < segs.Count; i++) if (segs[i].gameObject.activeSelf != show) segs[i].gameObject.SetActive(show);
            if (!show) return;
            Vector3 a = reelOut != null ? reelOut.position : transform.position, b = nozzle.position;
            Vector3 prev = a;
            float flat = new Vector2(b.x - a.x, b.z - a.z).magnitude;
            for (int i = 1; i <= segs.Count; i++)
            {
                float t = i / (float)segs.Count;
                Vector3 p = Vector3.Lerp(a, b, t);
                float g = GroundBelow(p);
                // (it hangs off the reel in a curve and lies on the ground beyond; held up in your hand it rises to it)
                float sag = Mathf.Min(flat * 0.5f, 6f) * 4f * t * (1f - t);
                p.y = Mathf.Max(g + 0.05f, Mathf.Lerp(a.y, b.y, t) - sag);
                Seg(segs[i - 1], prev, p, 0.085f);
                prev = p;
            }
        }

        float GroundBelow(Vector3 p)
        {
            if (Physics.Raycast(p + Vector3.up * 3f, Vector3.down, out var h, 12f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (h.collider.GetComponentInParent<WaterTruck>() == this && Physics.Raycast(h.point + Vector3.down * 0.05f, Vector3.down, out var h2, 8f, ~0, QueryTriggerInteraction.Ignore)) return h2.point.y;
                return h.point.y;
            }
            return p.y - 1f;
        }

        // ------------------------------------------------------------------ driving

        protected override void DriveUpdate(float dt)
        {
            if (vehicleCamera != null) vehicleCamera.AllowMouse = true;
            if (Controls.Pressed(GameAction.DiffLock)) { rearLocked = !rearLocked; GameUI.Toast(rearLocked ? "Rear diff LOCKED" : "Rear diff open"); }
            float throttle = Controls.Axis(GameAction.DriveForward, GameAction.DriveBack);
            cab.wheel = Controls.Axis(GameAction.SteerRight, GameAction.SteerLeft);
            cab.pedalR = Mathf.Max(0f, throttle); cab.pedalL = Mathf.Max(0f, -throttle);
            workAmount = Mathf.Abs(throttle) + (PumpMode != Pump.Off ? 0.3f : 0f);
            ApplyDrive(HasFuel ? throttle : 0f, Controls.Axis(GameAction.SteerRight, GameAction.SteerLeft), Controls.Held(GameAction.Handbrake));
        }

        protected override void IdleUpdate(float dt)
        {
            base.IdleUpdate(dt);
            if (PumpMode != Pump.Off && HasFuel) { fuel = Mathf.Max(0f, fuel - workBurn * 0.25f / 3600f * dt); workAmount = 0.3f; }
        }

        // ------------------------------------------------------------------ multiplayer, HUD

        float netWater = float.NaN; Vector3 netNozzle; byte netHose;
        public override void NetWrite(System.IO.BinaryWriter w)
        {
            base.NetWrite(w);
            w.Write(Water); w.Write((byte)PumpMode); w.Write((byte)ReelMode); w.Write((byte)HoseState); w.Write(PaidOut);
            Vector3 n = NozzlePos; w.Write(n.x); w.Write(n.y); w.Write(n.z);
        }
        public override void NetRead(System.IO.BinaryReader r)
        {
            base.NetRead(r);
            netWater = r.ReadSingle(); PumpMode = (Pump)r.ReadByte(); ReelMode = (Reel)r.ReadByte(); netHose = r.ReadByte(); PaidOut = r.ReadSingle();
            netNozzle = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            Water = netWater; HoseState = (Hose)netHose; SetMass();
        }
        protected override void NetShow(float dt)
        {
            base.NetShow(dt);
            if (float.IsNaN(netWater) || nozzle == null) return;
            if (HoseState == Hose.Stowed) { if (reelOut != null) nozzle.SetPositionAndRotation(reelOut.position, reelOut.rotation); }
            else nozzle.position = Vector3.Lerp(nozzle.position, netNozzle, 1f - Mathf.Exp(-dt * 12f));
        }

        public override float HudBar => Water / Mathf.Max(0.1f, tankCapacity);
        public override string HudBarLabel => $"Tank {Water * 1000f:N0} / {tankCapacity * 1000f:N0} L of water";
        public override string HudBody
        {
            get
            {
                float kmh = rb != null ? rb.linearVelocity.magnitude * 3.6f : 0f;
                return $"Fuel {fuel:0.0} / {fuelCapacity:0} L    Speed {kmh:0} km/h\n" +
                       $"Water {Water * 1000f:N0} / {tankCapacity * 1000f:N0} L   Pump {(PumpMode == Pump.Off ? "off" : PumpMode == Pump.Fill ? "sucking in" : "pumping out")}{(Mathf.Abs(Flow) > 1e-5f ? $" {Mathf.Abs(Flow) * 1000f:0} L/s" : PumpWhy.Length > 0 && PumpMode != Pump.Off ? $" ({PumpWhy})" : "")}\n" +
                       $"Hose {(HoseState == Hose.Stowed ? "on the reel" : $"{PaidOut:0} of {hoseLength:0} m out")}, reel {(ReelMode == Reel.Lock ? "locked" : ReelMode == Reel.FreeWheel ? "free-wheeling" : "winding in")}   Rear diff {(rearLocked ? "LOCKED" : "open")}\n" +
                       "The pump panel's at the back on the right: get out and look at it";
            }
        }
        public override string HudControls =>
            $"{Controls.N(GameAction.DriveForward)}/{Controls.N(GameAction.DriveBack)} throttle / brake-reverse · {Controls.N(GameAction.SteerLeft)}/{Controls.N(GameAction.SteerRight)} steer · {Controls.N(GameAction.Handbrake)} handbrake\n" +
            $"{Controls.N(GameAction.DiffLock)} rear diff lock · Mouse look · {Controls.N(GameAction.CabView)} cab view · {Controls.N(GameAction.Interact)} get out (the pump panel and hose reel are at the back)";
    }

    /// <summary>The end of the water truck's hose, lying where it was put down: pick it up.</summary>
    public class HoseNozzle : Interactable
    {
        public WaterTruck truck;
        public override string Prompt => "Water hose: pick it up";
        public override void Interact(PlayerInteractor player) { if (truck != null && !truck.NetRemote) truck.TakeHose(player); }
    }
}
