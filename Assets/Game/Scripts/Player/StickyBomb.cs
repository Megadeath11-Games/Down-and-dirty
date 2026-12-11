using FPSBase.Core;
using FPSBase.World;
using UnityEngine;
using UnityEngine.InputSystem;

namespace FPSBase.Player
{
    /// <summary>
    /// (Dec 10 2026, "i need you to model a sticky bomb of sorts to throw onto the wall to explode the stone into rocks") Sticky charges
    /// in your hands. Buy them at the equipment dealer; take one out (<see cref="GameAction.BombToggle"/>), aim, hold the throw key (or
    /// the left mouse button) to wind up and let go to throw it: the arc it will fly shows while you wind up. In VR it sits in your right
    /// hand: squeeze the grip to hold it, swing and let go to throw it. Put on the player at runtime (like the metal detector, held).
    /// </summary>
    public class StickyBomb : MonoBehaviour
    {
        /// <summary>Charges you carry (bought, not thrown yet). In the save.</summary>
        public static int Carried;
        public const float Price = 300f;
        /// <summary>Throw speed (m/s) with no wind-up and with a full one (<see cref="WindUp"/> s).</summary>
        public const float SpeedMin = 7f, SpeedMax = 19f, WindUp = 0.8f;

        public bool Out { get; private set; }
        /// <summary>(tests) charges thrown from this player.</summary>
        public static int Thrown;
        public static StickyBomb Local { get; private set; }

        Camera cam;
        Transform held;
        float wind = -1f;
        LineRenderer arc;
        static Material arcMat;
        GUIStyle hud, small;
        // VR: the right hand's last few places, to throw with its swing
        readonly Vector3[] handP = new Vector3[6]; readonly float[] handT = new float[6]; int handN; bool vrGrip;

        // ------------------------------------------------------------------ put on the player

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var go = new GameObject("Sticky charge (fitter)");
            DontDestroyOnLoad(go);
            go.AddComponent<Fitter>();
            // (back to the menu, a fresh world: none carried, nowhere blasted till a save says so)
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += (s, m) =>
            {
                if (m != UnityEngine.SceneManagement.LoadSceneMode.Single) return;
                Carried = 0;
                FPSBase.Mining.DigSite.Blasted.Clear();
            };
        }

        class Fitter : MonoBehaviour
        {
            float t;
            void Update()
            {
                if ((t -= Time.unscaledDeltaTime) > 0f) return;
                t = 0.5f;
                var ui = GameUI.Instance;
                if (ui != null && ui.player != null && ui.player.GetComponent<StickyBomb>() == null) ui.player.gameObject.AddComponent<StickyBomb>();
            }
        }

        void Awake()
        {
            Local = this;
            var pi = GetComponent<PlayerInteractor>();
            cam = pi != null && pi.viewCamera != null ? pi.viewCamera : GetComponentInChildren<Camera>(true);
        }
        void OnDestroy() { if (Local == this) Local = null; }
        void OnDisable() { SetOut(false); }

        public void SetOut(bool on)
        {
            if (on && Carried <= 0) on = false;
            Out = on;
            wind = -1f;
            if (on)
            {
                var det = GetComponent<MetalDetector>();
                if (det != null && det.Out) det.SetOut(false);
                if (held == null)
                {
                    held = new GameObject("Sticky charge (in hand)").transform;
                    held.SetParent(transform, false);
                    StickyCharge.BuildModel(held);
                }
            }
            if (held != null) held.gameObject.SetActive(on);
            if (arc != null) arc.enabled = false;
        }

        // ------------------------------------------------------------------ every frame

        void Update()
        {
            var ui = GameUI.Instance;
            bool blocked = ui != null && ui.BlocksGameplay;
            bool inMachine = ui != null && ui.ActiveVehicle != null;
            if (inMachine && Out) SetOut(false);
            var det = GetComponent<MetalDetector>();
            if (Out && det != null && det.Out) SetOut(false); // (the detector taken out: the charge goes away)
            if (!blocked && !inMachine && Controls.Pressed(GameAction.BombToggle))
            {
                if (Carried <= 0) GameUI.Toast("No sticky charges. Buy them at the equipment dealer.");
                else
                {
                    SetOut(!Out);
                    GameUI.Toast(Out ? $"Sticky charge out ({Carried} left). Hold [{Controls.N(GameAction.BombThrow)}] or the left mouse button to wind up, let go to throw." : "Sticky charge put away");
                }
            }
            if (!Out || cam == null) { if (arc != null) arc.enabled = false; return; }

            if (FPSBase.VR.Vr.On) { VrHand(blocked); return; }

            PlaceHeld();
            bool mouse = Mouse.current != null && Mouse.current.leftButton.isPressed && !(FPSBase.City.Construction.Instance != null && FPSBase.City.Construction.Instance.Placing);
            bool down = !blocked && (Controls.Held(GameAction.BombThrow) || mouse);
            if (down)
            {
                if (wind < 0f) wind = 0f;
                wind += Time.deltaTime;
                DrawArc(ThrowFrom(), ThrowVelocity());
            }
            else if (wind >= 0f)
            {
                if (!blocked) ThrowNow(ThrowFrom(), ThrowVelocity());
                wind = -1f;
                if (arc != null) arc.enabled = false;
            }
        }

        Vector3 Eye => cam.transform.parent != null ? cam.transform.parent.position : cam.transform.position;

        Vector3 ThrowFrom() => Eye + cam.transform.forward * 0.45f + cam.transform.right * 0.22f - Vector3.up * 0.12f;

        Vector3 ThrowVelocity()
        {
            float k = Mathf.Clamp01(wind / WindUp);
            Vector3 dir = (cam.transform.forward + Vector3.up * 0.12f).normalized;
            var mv = GetComponent<SourceMovement>();
            return dir * Mathf.Lerp(SpeedMin, SpeedMax, k) + (mv != null ? mv.Velocity * 0.6f : Vector3.zero);
        }

        void PlaceHeld()
        {
            if (held == null) return;
            var t = cam.transform;
            float pull = wind >= 0f ? Mathf.Clamp01(wind / WindUp) : 0f;
            // held low in the right hand; drawn back over the shoulder while winding up
            held.position = Eye + t.right * 0.24f + t.forward * Mathf.Lerp(0.42f, 0.18f, pull) - t.up * Mathf.Lerp(0.24f, 0.02f, pull);
            held.rotation = Quaternion.LookRotation(t.forward, t.up) * Quaternion.Euler(-55f + 30f * pull, -20f, 10f);
        }

        /// <summary>Throw one now (also the tests): from `from` at `velocity`.</summary>
        public StickyCharge ThrowNow(Vector3 from, Vector3 velocity)
        {
            if (Carried <= 0) { SetOut(false); return null; }
            Carried--; Thrown++;
            var c = StickyCharge.Throw(from, velocity, GetComponent<CharacterController>());
            if (Carried <= 0) { SetOut(false); GameUI.Toast("That was your last sticky charge. Stand back!"); }
            else GameUI.Toast($"Thrown! Stand back. ({Carried} left)");
            return c;
        }

        void DrawArc(Vector3 p, Vector3 v)
        {
            if (arc == null)
            {
                var go = new GameObject("Throw arc");
                go.transform.SetParent(transform, false);
                arc = go.AddComponent<LineRenderer>();
                if (arcMat == null)
                {
                    arcMat = new Material(Shader.Find("HDRP/Unlit")) { name = "Throw arc" };
                    arcMat.SetColor("_UnlitColor", new Color(1f, 0.82f, 0.2f, 0.55f));
                    arcMat.SetFloat("_SurfaceType", 1f); arcMat.SetFloat("_ZWrite", 0f);
                    try { UnityEngine.Rendering.HighDefinition.HDMaterial.ValidateMaterial(arcMat); } catch { }
                }
                arc.sharedMaterial = arcMat;
                arc.widthMultiplier = 0.025f; arc.numCapVertices = 2;
                arc.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; arc.receiveShadows = false;
                arc.useWorldSpace = true;
            }
            const int N = 40; const float dt = 0.05f;
            var pts = new Vector3[N]; int n = 0;
            for (int i = 0; i < N; i++)
            {
                pts[n++] = p;
                Vector3 np = p + v * dt + 0.5f * Physics.gravity * dt * dt;
                v += Physics.gravity * dt;
                if (i > 1 && Physics.Linecast(p, np, out var hit, ~0, QueryTriggerInteraction.Ignore) && hit.collider.GetComponentInParent<CharacterController>() == null)
                {
                    pts[n++] = hit.point; break;
                }
                p = np;
            }
            arc.positionCount = n; arc.SetPositions(pts);
            arc.enabled = true;
        }

        // ------------------------------------------------------------------ VR: thrown by hand

        void VrHand(bool blocked)
        {
            if (arc != null) arc.enabled = false;
            var root = FPSBase.VR.VrRig.Root;
            if (root == null || held == null) return;
            var h = FPSBase.VR.VrPad.Right;
            Vector3 hp = root.TransformPoint(h.pos);
            Quaternion hq = root.rotation * h.rot;
            // in the hand, a little forward of the grip
            held.SetPositionAndRotation(hp + hq * new Vector3(0f, -0.02f, 0.06f), hq * Quaternion.Euler(-90f, 0f, 0f));
            handP[handN % handP.Length] = hp; handT[handN % handT.Length] = Time.time; handN++;
            bool grip = h.grip > 0.6f && !blocked;
            if (vrGrip && !grip && handN >= handP.Length)
            {
                // let go: thrown with the hand's swing (over the last few frames)
                int a = (handN - handP.Length) % handP.Length, b = (handN - 1) % handP.Length;
                float dtv = Mathf.Max(0.01f, handT[b] - handT[a]);
                Vector3 v = (handP[b] - handP[a]) / dtv * 1.25f;
                if (v.magnitude > 1.5f) ThrowNow(hp, Vector3.ClampMagnitude(v, SpeedMax));
            }
            vrGrip = grip;
        }

        // ------------------------------------------------------------------ the HUD and the shop

        void OnGUI()
        {
            if (!Out || FPSBase.VR.Vr.On || (GameUI.Instance != null && GameUI.Instance.BlocksGameplay)) return;
            GUI.skin = FPSBase.UI.ShopTheme.Skin;
            hud ??= new GUIStyle(GUI.skin.label) { fontSize = 16, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            small ??= new GUIStyle(GUI.skin.label) { fontSize = 13, alignment = TextAnchor.MiddleCenter, wordWrap = true };
            var r = new Rect(Screen.width / 2f - 200, Screen.height - 104, 400, 88);
            GUI.color = new Color(0f, 0f, 0f, 0.6f); GUI.DrawTexture(r, Texture2D.whiteTexture); GUI.color = Color.white;
            GUI.Label(new Rect(r.x, r.y + 4, r.width, 24), $"STICKY CHARGE  ·  {Carried} carried", hud);
            float k = wind >= 0f ? Mathf.Clamp01(wind / WindUp) : 0f;
            var bar = new Rect(r.x + 20, r.y + 32, r.width - 40, 14);
            GUI.color = new Color(1f, 1f, 1f, 0.15f); GUI.DrawTexture(bar, Texture2D.whiteTexture);
            GUI.color = new Color(1f, 0.55f, 0.15f); GUI.DrawTexture(new Rect(bar.x, bar.y, bar.width * k, bar.height), Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.Label(new Rect(r.x + 10, r.y + 50, r.width - 20, 34),
                $"Hold [{Controls.N(GameAction.BombThrow)}] / left mouse to wind up, let go to throw · sticks where it lands, goes off {StickyCharge.Fuse:0} s later · [{Controls.N(GameAction.BombToggle)}] put away", small);
        }

        /// <summary>The equipment dealer's box for buying charges (drawn in the shop's left column).</summary>
        public static void DrawShop(Rect r)
        {
            var eco = Economy.Instance;
            if (eco == null) return;
            FPSBase.UI.ShopTheme.Fill(r, new Color(0f, 0f, 0f, 0.25f));
            GUI.Label(new Rect(r.x + 8, r.y + 4, r.width - 16, 22), "BLASTING", FPSBase.UI.ShopTheme.DimStyle);
            GUI.Label(new Rect(r.x + 8, r.y + 24, r.width - 16, 40), $"Sticky charges: throw one at a rock face to blast it into rocks. You have {Carried}.", FPSBase.UI.ShopTheme.Small);
            float bw = (r.width - 24) / 2f;
            for (int i = 0; i < 2; i++)
            {
                int n = i == 0 ? 1 : 5;
                float cost = Price * n;
                bool can = eco.CanAfford(cost);
                GUI.enabled = can;
                string lab = eco.Unlimited ? $"Get {n}" : $"{n} for ${cost:N0}";
                if (GUI.Button(new Rect(r.x + 8 + i * (bw + 8), r.y + 68, bw, 34), lab, FPSBase.UI.ShopTheme.Tab) && eco.TrySpend(cost))
                {
                    Carried += n;
                    GameUI.Toast($"Bought {n} sticky charge{(n > 1 ? "s" : "")}. Press [{Controls.N(GameAction.BombToggle)}] on foot to take one out.");
                }
                GUI.enabled = true;
            }
        }
    }
}
