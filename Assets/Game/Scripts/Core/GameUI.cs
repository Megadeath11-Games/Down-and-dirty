using System;
using UnityEngine;
using UnityEngine.InputSystem;
using MT = FPSBase.UI.MenuTheme;

namespace FPSBase.Core
{
    /// <summary>Anything that wants to show status text on the HUD while the player is using it (vehicles).</summary>
    public interface IHudProvider
    {
        string HudTitle { get; }
        string HudBody { get; }
        string HudControls { get; }
        /// <summary>0..1 fill bar shown at the bottom centre (bucket / dump box), or negative for none.</summary>
        float HudBar { get; }
        string HudBarLabel { get; }
    }

    /// <summary>
    /// Placeholder in-game UI (IMGUI): money/gold HUD, interaction prompts, toasts, the pause/settings menu,
    /// and pop-up panels for machines and shops. Also owns mouse-cursor locking.
    /// </summary>
    public partial class GameUI : MonoBehaviour
    {
        public static GameUI Instance { get; private set; }

        public PlayerInteractor player;
        public IHudProvider ActiveVehicle { get; set; }

        bool paused;
        bool controlsOpen;
        GameAction? capturing;
        GameAction? capturingPad; // (waiting for a controller button for this action)
        GameAction? capturingStick; // (waiting for a flight stick input for this action)
        Vector2 controlsScroll;
        string panelTitle;
        Action panelDraw;
        Vector2 panelScroll;
        readonly System.Collections.Generic.List<(string text, float until)> toasts = new();

        GUIStyle hudBig, hudSmall, prompt, header, toastStyle, box, menuPanel;

        public bool BlocksGameplay => paused || panelDraw != null || menuOpen || chatOpen || FPSBase.Net.NetSession.OverlayOpen;

        // ------------------------------------------------------------------ text chat (multiplayer)
        bool chatOpen;
        string chatText = "";
        int chatOpenedFrame;
        /// <summary>The chat box is open (typing).</summary>
        public bool ChatOpen => chatOpen;

        /// <summary>The groups of keys in play right now (so the chat key doesn't open chat in a machine that uses it).</summary>
        string[] KeyGroupsNow()
        {
            var v = ActiveVehicle as FPSBase.Vehicles.VehicleBase;
            if (ActiveVehicle == null) return new[] { "On foot", "Metal detector (on foot)", "Setting out a house", "Sticky charge (on foot)" };
            return v switch
            {
                FPSBase.Vehicles.Bulldozer => new[] { "Bulldozer", "Driving" },
                FPSBase.Vehicles.FrontLoader => new[] { "Loader & skid steer", "Driving" },
                FPSBase.Vehicles.MotorGrader => new[] { "Motor grader", "Driving" },
                FPSBase.Vehicles.MiniExcavator => new[] { "Excavator (Realistic)", "Excavator blade", "Excavator chain", "Excavator quick hitch" },
                FPSBase.Vehicles.MixerTruck => new[] { "Concrete mixer truck", "Driving" },
                FPSBase.Vehicles.WaterTruck => new[] { "Dump truck", "Driving" },
                FPSBase.Vehicles.LineTruck => new[] { "Concrete mixer truck", "Dump truck", "Driving" },
                FPSBase.Vehicles.DumpPickup => new[] { "Dump truck", "Driving" },
                _ => new[] { "Driving" },
            };
        }

        bool ChatKeyPressed()
        {
            var kb = Keyboard.current;
            if (kb == null) return false;
            if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) return true;
            var k = Controls.Get(GameAction.Chat);
            return k != Key.None && kb[k].wasPressedThisFrame && !Controls.KeyUsedIn(k, KeyGroupsNow());
        }

        void OpenChat() { chatOpen = true; chatText = ""; chatOpenedFrame = Time.frameCount; Controls.Typing = true; }
        void CloseChat() { chatOpen = false; Controls.Typing = false; }

        /// <summary>The chat lines (fading after a while unless the box is open) and the box you type in.</summary>
        void DrawChat()
        {
            var log = FPSBase.Net.NetSession.ChatLog;
            if (!chatOpen && log.Count == 0) return;
            chatStyle ??= new GUIStyle(hudSmall) { fontSize = 15, wordWrap = true, richText = true };
            float w = Mathf.Min(520f, Screen.width * 0.4f), x = 12f, bottom = Screen.height * 0.62f;
            float now = Time.unscaledTime, y = bottom;
            int shown = 0;
            for (int i = log.Count - 1; i >= 0 && shown < (chatOpen ? 12 : 6); i--)
            {
                var l = log[i];
                float age = now - l.at;
                float a = chatOpen ? 1f : Mathf.Clamp01((14f - age) / 2f);
                if (a <= 0f) break;
                string line = $"<b><color={(l.mine ? "#ffd27a" : "#8fd3ff")}>{l.who}:</color></b> {l.text}";
                var gc = new GUIContent(line);
                float h = chatStyle.CalcHeight(gc, w - 12f) + 4f;
                y -= h;
                var c0 = GUI.color;
                GUI.color = new Color(0f, 0f, 0f, 0.45f * a); GUI.DrawTexture(new Rect(x, y, w, h), Texture2D.whiteTexture);
                GUI.color = new Color(1f, 1f, 1f, a); GUI.Label(new Rect(x + 6, y + 2, w - 12f, h), gc, chatStyle);
                GUI.color = c0;
                shown++;
            }
            if (!chatOpen) return;
            var e = Event.current;
            // (the key that opened it isn't typed into it)
            if (Time.frameCount == chatOpenedFrame && e.type == EventType.KeyDown) { e.Use(); return; }
            if (e.type == EventType.KeyDown && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter))
            {
                FPSBase.Net.NetSession.Say(chatText);
                e.Use(); CloseChat(); return;
            }
            if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape) { e.Use(); CloseChat(); return; }
            var box = new Rect(x, bottom + 6f, w, 30f);
            GUI.SetNextControlName("chatInput");
            chatText = GUI.TextField(box, chatText, FPSBase.Net.NetSession.ChatMaxLength);
            GUI.FocusControl("chatInput");
            GUI.Label(new Rect(x, box.yMax + 2f, w, 20f), "<color=#aaa>Enter: send   ·   Esc: close</color>", chatStyle);
        }
        GUIStyle chatStyle;
        /// <summary>The open panel's title (null when none is open).</summary>
        public string PanelTitle => panelDraw != null ? panelTitle : null;
        public bool Paused => paused || menuOpen;
        public void OpenMap() { mapView = default; towing = null; towDest = null; MapView.Hovered = null; OpenShop("Map", DrawMapRect, MapWindow); }

        void Awake() { Instance = this; MenuAwake(); if (GetComponent<MapView>() == null) gameObject.AddComponent<MapView>(); }

        /// <summary>Where the minimap sits (bottom right); the phone's message badge goes just above it.</summary>
        public static Rect MinimapRect => new Rect(Screen.width - 266f, Screen.height - 266f, 250f, 250f);

        void Start() => GraphicsApply.All();

        public static void Toast(string message)
        {
            if (Instance == null) { Debug.Log(message); return; }
            var t = Instance.toasts;
            t.RemoveAll(x => x.text == message);
            t.Add((message, Time.unscaledTime + 3.5f));
            if (t.Count > 4) t.RemoveAt(0);
        }

        public void OpenPanel(string title, Action draw, float width = 600f)
        {
            panelOpenedFrame = Time.frameCount; panelDrawnFrame = -1;
            panelWidth = width;
            panelTitle = title;
            panelDraw = draw;
            panelDrawRect = null;
            panelScroll = Vector2.zero;
        }

        /// <summary>A big shop window that lays itself out in the rect it's given (no outer scroll).</summary>
        public void OpenShop(string title, Action<Rect> draw, Vector2? size = null)
        {
            panelOpenedFrame = Time.frameCount; panelDrawnFrame = -1;
            shopSize = size ?? new Vector2(1280f, 800f);
            panelTitle = title;
            panelDraw = () => { };
            panelDrawRect = draw;
            panelScroll = Vector2.zero;
        }

        Action<Rect> panelDrawRect;
        Vector2 shopSize = new Vector2(1280f, 800f);
        float panelWidth = 600f;
        GUIStyle panelStyle;
        /// <summary>Set by a shop: shown at the top right of its window (your money).</summary>
        public string PanelCorner { get; set; }

        // (Dec 6 2026, the tow menu taking three tries on a friend's game: the log says when a window opened, when it was first drawn and
        // what closed it, so a friend's log shows where it went)
        int panelOpenedFrame = -1, panelDrawnFrame = -1;
        /// <summary>What has the screen (for the log).</summary>
        public string BlockedBy => (paused ? "pause menu " : "") + (panelDraw != null ? $"window '{panelTitle}' (open {Time.frameCount - panelOpenedFrame} frames, drawn {(panelDrawnFrame >= 0 ? "yes" : "not yet")}) " : "") + (menuOpen ? "main menu " : "") + (chatOpen ? "chat " : "") + (FPSBase.Net.NetSession.OverlayOpen ? "Steam overlay" : "");

        public void ClosePanel()
        {
            if (panelDraw != null && (panelTitle == "Map" || towing != null))
            {
                var st = new System.Diagnostics.StackTrace(1, false);
                string by = st.FrameCount > 0 ? st.GetFrame(0).GetMethod()?.Name : "?";
                Debug.Log($"[Panel] '{panelTitle}' closed by {by} after {Time.frameCount - panelOpenedFrame} frames (drawn: {(panelDrawnFrame >= 0 ? "yes" : "no")})");
            }
            ClosePanelNow();
        }
        void ClosePanelNow() { askInvite = false; panelDraw = null; panelDrawRect = null; PanelCorner = null; towing = null; towDest = null; }

        /// <summary>Just started hosting: open the multiplayer panel asking who to invite (friends in the game at the top).</summary>
        public void OfferInvites() { OpenMultiplayer(); askInvite = true; }
        bool askInvite;

        void OpenMultiplayer()
        {
            OpenPanel("Multiplayer", () =>
            {
                if (askInvite)
                {
                    GUILayout.BeginHorizontal(GUI.skin.box);
                    GUILayout.Label("<b><size=16>Your game is up. Invite friends?</size></b>  Pick \"Invite\" next to a friend below (friends with the game open are at the top).",
                        new GUIStyle(GUI.skin.label) { richText = true, wordWrap = true });
                    if (GUILayout.Button("Not now", GUILayout.Width(100), GUILayout.Height(30))) { askInvite = false; ClosePanel(); GUIUtility.ExitGUI(); }
                    GUILayout.EndHorizontal();
                    GUILayout.Space(6);
                }
                var net = FPSBase.Net.NetSession.Instance;
                if (net != null) net.DrawPanel();
                else GUILayout.Label("Multiplayer isn't available in this session.");
            });
        }

        void Update()
        {
            Controls.PollDevice();
            FPSBase.UI.MenuScene.Want(menuOpen && !loading && !FPSBase.Net.NetSession.InSession);
            var kb = Keyboard.current;
            // Shift+Tab: the Steam overlay (in the menus too)
            if (kb != null && kb.tabKey.wasPressedThisFrame && kb.shiftKey.isPressed && !chatOpen) FPSBase.Net.NetSession.OpenOverlay();
            if (menuOpen)
            {
                MenuUpdate();
                if (capturing.HasValue) CaptureKey(kb);
                else if (capturingPad.HasValue) CapturePad(kb);
                else if (capturingStick.HasValue) CaptureStick(kb);
                else if (menuOpen && Controls.MenuBack(true))
                {
                    if (controlsOpen) controlsOpen = false;
                    else if (screen != MenuScreen.Main) { screen = MenuScreen.Main; menuMessage = null; }
                }
                // (the world waits while the menu is up, unless friends are in it or the real machines are working behind it)
                if (menuOpen) Time.timeScale = FPSBase.Net.NetSession.InSession || FPSBase.UI.MenuScene.Live ? 1f : 0f;
                if (menuOpen && AudioListener.pause != (Time.timeScale == 0f)) AudioListener.pause = Time.timeScale == 0f;
                ApplyCursor(Application.isFocused ? CursorLockMode.Confined : CursorLockMode.None, true);
                return;
            }
            AutoSaveTick();
            if (capturing.HasValue) CaptureKey(kb);
            else if (capturingPad.HasValue) CapturePad(kb);
            else if (capturingStick.HasValue) CaptureStick(kb);
            else if (chatOpen)
            {
                // (typing: Esc closes the box, not opens the menu; it closes by itself if the session ends)
                if ((kb != null && kb.escapeKey.wasPressedThisFrame) || !FPSBase.Net.NetSession.InSession) CloseChat();
            }
            else if (!paused && panelDraw == null && FPSBase.Net.NetSession.InSession && ChatKeyPressed()) OpenChat();
            else if (!paused && Controls.Pressed(GameAction.Map))
            {
                if (panelTitle == "Map" && panelDraw != null) ClosePanel(); else OpenMap();
            }
            else if (!paused && Controls.Pressed(GameAction.Help))
            {
                if (panelTitle == "Help & Tips" && panelDraw != null) ClosePanel(); else OpenPanel("Help & Tips", DrawHelp);
            }
            else if (!paused && Controls.Pressed(GameAction.Invite))
            {
                if (panelTitle == "Multiplayer" && panelDraw != null) ClosePanel(); else OpenMultiplayer();
            }
            else if (Controls.MenuBack(Cursor.visible && Cursor.lockState != CursorLockMode.Locked))
            {
                if (controlsOpen) controlsOpen = false;
                else if (panelDraw != null) ClosePanel();
                else { paused = !paused; confirmQuitToMenu = false; saveName = null; }
            }
            // in a multiplayer game the world keeps going while the menu is open
            Time.timeScale = paused && !FPSBase.Net.NetSession.InSession ? 0f : 1f;
            // the world's sounds stop with it (the music carries on)
            bool hush = Time.timeScale == 0f;
            if (AudioListener.pause != hush) AudioListener.pause = hush;
            if ((applyTimer -= Time.unscaledDeltaTime) <= 0f) { applyTimer = 0.5f; GraphicsApply.Cameras(); }
            fpsSmooth = Mathf.Lerp(fpsSmooth, 1f / Mathf.Max(Time.unscaledDeltaTime, 1e-4f), 0.05f);
            // playing: locked in the middle. A menu, the map or the phone open: free to move but kept inside the
            // game's window (so it can't wander onto another monitor). Only let go when the game isn't in front.
            if (panelDraw != null && panelDrawnFrame < 0 && Time.frameCount - panelOpenedFrame == 60) Debug.Log("[Panel] open a second but not drawn yet: " + BlockedBy);
            var want = !Application.isFocused ? CursorLockMode.None : !BlocksGameplay ? CursorLockMode.Locked : CursorLockMode.Confined;
            ApplyCursor(want, want != CursorLockMode.Locked);
        }

        bool cursorFocused;
        float cursorRefresh;
        /// <summary>
        /// Lock (or confine) the cursor. Windows lets go of the cursor's clip when the game loses focus, a window pops
        /// up over it, or the display changes, while Unity still thinks it's locked, so the mouse wandered onto the
        /// other monitor. Coming back into focus, and every couple of seconds while it's in front, the lock is set
        /// again from scratch.
        /// </summary>
        void ApplyCursor(CursorLockMode want, bool show)
        {
            bool focused = Application.isFocused;
            bool refresh = focused && (!cursorFocused || (cursorRefresh -= Time.unscaledDeltaTime) <= 0f);
            cursorFocused = focused;
            if (refresh && want != CursorLockMode.None)
            {
                cursorRefresh = 2f;
                Cursor.lockState = CursorLockMode.None;
                Cursor.lockState = want;
            }
            else if (Cursor.lockState != want) Cursor.lockState = want;
            if (Cursor.visible != show) Cursor.visible = show;
        }

        void Styles()
        {
            if (hudBig != null) return;
            hudBig = new GUIStyle(GUI.skin.label) { fontSize = 22, fontStyle = FontStyle.Bold };
            hudSmall = new GUIStyle(GUI.skin.label) { fontSize = 14, wordWrap = true };
            prompt = new GUIStyle(GUI.skin.label) { fontSize = 18, alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            header = new GUIStyle(GUI.skin.label) { fontSize = 26, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            header.normal.textColor = FPSBase.UI.ShopTheme.Gold;
            hudBig.normal.textColor = FPSBase.UI.ShopTheme.Gold;
            toastStyle = FPSBase.UI.ShopTheme.Toast;
            box = new GUIStyle(GUI.skin.box) { border = new RectOffset(7, 7, 7, 7) };
            box.normal.background = FPSBase.UI.ShopTheme.TexHud;
            menuPanel = new GUIStyle(box) { padding = new RectOffset(20, 20, 14, 18) };
            menuPanel.normal.background = FPSBase.UI.ShopTheme.TexDeep;
            markerStyle = new GUIStyle(GUI.skin.label) { fontSize = 12, alignment = TextAnchor.UpperCenter };
            markerStyle.normal.textColor = Color.white;
        }

        static Texture2D MakeTex(Color c)
        {
            var t = new Texture2D(1, 1);
            t.SetPixel(0, 0, c);
            t.Apply();
            return t;
        }

        // (just the HUD up, no menu, panel or chat: nothing drawn uses the automatic layout, so its extra pass a frame,
        // the same work over again, is skipped)
        bool HudOnly => !menuOpen && !paused && panelDraw == null && !FPSBase.Net.NetSession.InSession;
        int layoutSkipped = -1;

        void OnGUI()
        {
            if (Event.current.type == EventType.Layout) { if (HudOnly) { layoutSkipped = Time.frameCount; return; } }
            else if (layoutSkipped == Time.frameCount && !HudOnly) return; // (a menu opened mid-frame: drawn from the next, with its layout)
            GUI.skin = FPSBase.UI.ShopTheme.Skin; // (every menu and box in the dealer's colours)
            Styles();
            MT.Begin();
            if (menuOpen) { if (!menuBare) { DrawMainMenu(); DrawTestList(true); } return; }
            var eco = Economy.Instance;

            // Wallet (top right)
            if (eco != null)
            {
                var r = new Rect(Screen.width - 270, 10, 260, 64);
                GUI.Box(r, GUIContent.none, box);
                GUI.Label(new Rect(r.x + 12, r.y + 4, 240, 30), eco.Unlimited ? "$ ∞  (test mode)" : $"${eco.Money:N0}", hudBig);
                GUI.Label(new Rect(r.x + 12, r.y + 34, 240, 24), $"Gold: {eco.GoldGrams:0.00} g" + (eco.Unlimited ? $"   ·   earned ${eco.Money:N0}" : ""), hudSmall);
            }

            // (Dec 6 2026, "move the fps counter to the top left")
            if (GameSettings.ShowFps) GUI.Label(new Rect(10, 10, 120, 22), $"{fpsSmooth:0} FPS", hudSmall);
            if (FPSBase.Net.NetSession.InSession && !paused) DrawChat();

            // Vehicle HUD (bottom left)
            if (ActiveVehicle != null && !paused)
            {
                // (Dec 8 2026, "i still drop to 20 fps when digging or dozing solo") the machine's words are made and measured 10 times a
                // second, not every frame: the panel's long lines were made, measured and laid out afresh twice a frame (1-1.5 ms in a machine)
                if (!HudCache || !ReferenceEquals(hudFor, ActiveVehicle) || Time.unscaledTime >= hudDue || hudFont != hudSmall.fontSize)
                {
                    hudFor = ActiveVehicle; hudDue = Time.unscaledTime + 0.1f;
                    hudBody = ActiveVehicle.HudBody; string hc = ActiveVehicle.HudControls;
                    // (as tall as the lines need: some machines have more keys than others)
                    hudBh = Mathf.Max(112f, hudSmall.CalcHeight(new GUIContent(hudBody), 450f));
                    if (hc != hudControls || hudFont != hudSmall.fontSize) { hudControls = hc; hudCh = Mathf.Max(116f, hudSmall.CalcHeight(new GUIContent(hc), 450f)); }
                    hudFont = hudSmall.fontSize;
                }
                string body = hudBody, controls = hudControls;
                float bh = hudBh, ch = hudCh;
                float h = 36f + bh + 2f + ch + 6f;
                var r = new Rect(10, Screen.height - 10 - h, 470, h);
                // (Dec 6 2026) as see-through as the setting says; the words fade less than the box, to stay readable
                float op = GameSettings.HudOpacity;
                GUI.color = new Color(1f, 1f, 1f, op);
                GUI.Box(r, GUIContent.none, box);
                GUI.color = new Color(1f, 1f, 1f, Mathf.Lerp(0.55f, 1f, op));
                GUI.Label(new Rect(r.x + 10, r.y + 6, 450, 28), ActiveVehicle.HudTitle, hudBig);
                GUI.Label(new Rect(r.x + 10, r.y + 36, 450, bh), body, hudSmall);
                GUI.Label(new Rect(r.x + 10, r.y + 38 + bh, 450, ch), controls, hudSmall);
                GUI.color = Color.white;
            }

            // Big fill bar (bucket / dump box)
            if (ActiveVehicle != null && !paused && ActiveVehicle.HudBar >= 0f)
            {
                float f = Mathf.Clamp01(ActiveVehicle.HudBar);
                // as wide as the words need (between the machine panel on the left and the minimap), wrapping
                // onto more lines above if they still don't fit
                barLabel ??= new GUIStyle(prompt) { fontSize = 16, wordWrap = true, alignment = TextAnchor.MiddleCenter, padding = new RectOffset(10, 10, 4, 4) };
                float cx = Screen.width / 2f;
                float room = 2f * Mathf.Max(230f, Mathf.Min(cx - 495f, Screen.width - 286f - cx));
                // (as the panel's words: made and measured 10 times a second)
                if (!HudCache || barContent == null || !ReferenceEquals(barFor, ActiveVehicle) || Time.unscaledTime >= barDue || room != barRoom)
                {
                    barFor = ActiveVehicle; barDue = Time.unscaledTime + 0.1f; barRoom = room;
                    barContent = new GUIContent(ActiveVehicle.HudBarLabel);
                    barW = Mathf.Clamp(barLabel.CalcSize(barContent).x + 8f, 460f, room);
                    barH = Mathf.Max(30f, barLabel.CalcHeight(barContent, barW));
                }
                var label = barContent;
                float bw = barW, bh = barH;
                var r = new Rect(cx - bw / 2f, Screen.height - 44 - bh, bw, bh);
                GUI.Box(r, GUIContent.none, box);
                var fill = new Rect(r.x + 3, r.y + 3, (r.width - 6) * f, r.height - 6);
                GUI.color = f >= 0.98f ? new Color(1f, 0.55f, 0.1f, 0.85f) : new Color(0.35f, 0.8f, 0.3f, 0.85f);
                GUI.DrawTexture(fill, Texture2D.whiteTexture);
                GUI.color = new Color(0f, 0f, 0f, 0.8f);
                GUI.Label(new Rect(r.x + 1, r.y + 1, r.width, r.height), label, barLabel);
                GUI.color = Color.white;
                GUI.Label(r, label, barLabel);
            }

            // Safe zone banner
            var who = ActiveVehicle as Component;
            Vector3 here = who != null ? who.transform.position : (player != null ? player.transform.position : Vector3.zero);
            var zone = SafeZone.At(here);
            if (!paused && panelDraw == null) { DrawCompass(here); DrawMinimap(here); }
            if (zone != null && !paused)
                GUI.Label(new Rect(Screen.width / 2f - 300, 76, 600, 30), zone.zoneName + "  —  SAFE ZONE", prompt);
            // (Dec 6 2026, "remove the hot keys in the top left": they're in Help and the key bindings)

            // Interaction prompt
            if (player != null && player.isActiveAndEnabled && player.Current != null && !BlocksGameplay)
                DrawLookPrompt();

            // Toast
            toasts.RemoveAll(x => Time.unscaledTime > x.until);
            for (int i = 0; i < toasts.Count; i++)
            {
                float a = Mathf.Clamp01((toasts[i].until - Time.unscaledTime) * 2f);
                GUI.color = new Color(1f, 1f, 1f, a);
                GUI.Box(new Rect(Screen.width / 2f - 320, 110 + i * 40, 640, 36), toasts[i].text, toastStyle);
            }
            GUI.color = Color.white;

            if (panelDraw == null) DrawTestList(paused);
            if (panelDraw != null) DrawPanel();
            if (paused) { if (controlsOpen) DrawControlsMenu(); else DrawPauseMenu(); }
        }

        // ------------------------------------------------------------------ compass

        /// <summary>Which way you're looking (the camera's heading, degrees from north).</summary>
        static float CamYaw()
        {
            var cam = Camera.main;
            if (cam == null) foreach (var c in Camera.allCameras) if (c.isActiveAndEnabled) { cam = c; break; }
            return cam != null ? cam.transform.eulerAngles.y : 0f;
        }

        GUIStyle compassBig, compassSmall;

        /// <summary>
        /// The compass strip: N/E/S/W and the in-betweens, a pin for each place, and its name and distance
        /// underneath in up to two rows. The places nearest where you're looking get their names first; ones that
        /// would overlap just show the pin.
        /// </summary>
        void DrawCompass(Vector3 here)
        {
            float yaw = CamYaw();
            const float w = 640f, half = 80f; // degrees shown either side
            var r = new Rect(Screen.width / 2f - w / 2f, 6, w, 30);
            GUI.Box(r, GUIContent.none, box);
            compassBig ??= new GUIStyle(prompt) { fontSize = 17, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            compassSmall ??= new GUIStyle(prompt) { fontSize = 11, fontStyle = FontStyle.Normal, alignment = TextAnchor.MiddleCenter };
            float X(float bearing) => r.center.x + Mathf.DeltaAngle(yaw, bearing) / half * (w / 2f);
            for (int d = 0; d < 360; d += 15)
            {
                float dd = Mathf.DeltaAngle(yaw, d);
                if (Mathf.Abs(dd) > half) continue;
                float x = X(d);
                GUI.color = new Color(1f, 1f, 1f, 1f - Mathf.Abs(dd) / half * 0.6f);
                string big = d switch { 0 => "N", 90 => "E", 180 => "S", 270 => "W", _ => null };
                string mid = d switch { 45 => "NE", 135 => "SE", 225 => "SW", 315 => "NW", _ => null };
                if (big != null) { if (d == 0) GUI.color = new Color(1f, 0.55f, 0.4f, GUI.color.a); GUI.Label(new Rect(x - 15, r.y + 1, 30, 26), big, compassBig); }
                else if (mid != null) GUI.Label(new Rect(x - 15, r.y + 3, 30, 22), mid, compassSmall);
                else GUI.DrawTexture(new Rect(x - 0.5f, r.y + 11, 1, 8), Texture2D.whiteTexture);
            }
            // where you're facing
            GUI.color = new Color(1f, 0.82f, 0.35f);
            GUI.DrawTexture(new Rect(r.center.x - 1, r.y, 2, 6), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(r.center.x - 1, r.yMax - 6, 2, 6), Texture2D.whiteTexture);

            var marks = new System.Collections.Generic.List<(float x, string text, Color col)>();
            void Mark(Vector3 at, string label, Color col)
            {
                Vector3 d = at - here; d.y = 0f;
                float dist = d.magnitude;
                if (dist < 3f) return;
                float bearing = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
                if (Mathf.Abs(Mathf.DeltaAngle(yaw, bearing)) > half) return;
                marks.Add((X(bearing), $"{label}  {(dist >= 1000f ? $"{dist / 1000f:0.0} km" : $"{dist:0} m")}", col));
            }
            foreach (var m in MapMarker.All) if (m.compass) Mark(m.transform.position, m.label, m.color);
            var last = FPSBase.Vehicles.VehicleBase.LastDriven;
            if (last != null && !ReferenceEquals(last, ActiveVehicle)) Mark(last.transform.position, last.displayName, new Color(0.55f, 0.85f, 1f));
            // (Dec 4 2026, "players can ping on the map and that shows on the compass") yours and your friends'
            foreach (var p in MapPings.All) Mark(new Vector3(p.at.x, 0f, p.at.y), p.mine ? "Your ping" : $"{p.name}'s ping", p.mine ? MapPings.Mine : MapPings.Theirs);

            // pins on the strip
            foreach (var (x, _, col) in marks) { GUI.color = col; GUI.DrawTexture(new Rect(x - 5, r.yMax - 11, 10, 10), MapView.Pin); }
            // names under it, nearest the middle first, two rows, never on top of each other
            marks.Sort((p, q) => Mathf.Abs(p.x - r.center.x).CompareTo(Mathf.Abs(q.x - r.center.x)));
            var rows = new[] { new System.Collections.Generic.List<Rect>(), new System.Collections.Generic.List<Rect>() };
            foreach (var (x, text, col) in marks)
            {
                float tw = markerStyle.CalcSize(new GUIContent(text)).x + 12f;
                float lx = Mathf.Clamp(x - tw / 2f, r.xMin, r.xMax - tw);
                for (int row = 0; row < 2; row++)
                {
                    var lr = new Rect(lx, r.yMax + 2 + row * 19, tw, 18);
                    bool clash = false; foreach (var o in rows[row]) if (o.Overlaps(lr)) { clash = true; break; }
                    if (clash) continue;
                    rows[row].Add(lr);
                    GUI.color = new Color(0.05f, 0.04f, 0.03f, 0.72f); GUI.DrawTexture(lr, Texture2D.whiteTexture);
                    GUI.color = Color.Lerp(col, Color.white, 0.45f); GUI.Label(lr, text, markerStyle);
                    break;
                }
            }
            GUI.color = Color.white;
        }

        // ------------------------------------------------------------------ minimap

        float minimapRange = 170f;
        GUIStyle miniNote;

        void DrawMinimap(Vector3 here)
        {
            var mv = MapView.Instance;
            if (mv == null || !mv.Ready) return;
            var r = MinimapRect;
            GUI.Box(new Rect(r.x - 5, r.y - 5, r.width + 10, r.height + 10), GUIContent.none, box);
            mv.Draw(r, new Rect(here.x - minimapRange / 2f, here.z - minimapRange / 2f, minimapRange, minimapRange), false, here, MyYaw());
            miniNote ??= new GUIStyle(hudSmall) { fontSize = 12, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            GUI.color = new Color(0f, 0f, 0f, 0.55f); GUI.DrawTexture(new Rect(r.center.x - 11, r.y + 2, 22, 18), Texture2D.whiteTexture);
            GUI.color = new Color(1f, 0.6f, 0.45f); GUI.Label(new Rect(r.center.x - 11, r.y + 2, 22, 18), "N", miniNote);
            GUI.color = new Color(0f, 0f, 0f, 0.55f); GUI.DrawTexture(new Rect(r.xMax - 122, r.yMax - 20, 120, 18), Texture2D.whiteTexture);
            GUI.color = Color.white; GUI.Label(new Rect(r.xMax - 122, r.yMax - 20, 120, 18), $"{minimapRange:0} m  [{Controls.N(GameAction.Map)}] map", miniNote);
        }

        GUIStyle markerStyle;

        // ------------------------------------------------------------------ look-at prompt / menu

        GUIStyle optStyle, optSelStyle, promptWrap, barLabel;

        /// <summary>The look-at prompt: on a dark backing, as wide as it needs, wrapping onto more lines if it's long. Returns its height.</summary>
        float PromptLine(float cx, float y, string text)
        {
            promptWrap ??= new GUIStyle(prompt) { wordWrap = true, padding = new RectOffset(12, 12, 4, 4) };
            var c = new GUIContent(text);
            float w = Mathf.Min(promptWrap.CalcSize(c).x + 4f, Mathf.Min(900f, Screen.width - 40f));
            float h = Mathf.Max(30f, promptWrap.CalcHeight(c, w));
            var r = new Rect(cx - w / 2f, y, w, h);
            GUI.color = new Color(0f, 0f, 0f, 0.5f);
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.Label(r, c, promptWrap);
            return h;
        }

        void DrawLookPrompt()
        {
            var opts = player.Options;
            string key = Controls.N(GameAction.Interact);
            float cx = Screen.width / 2f, y = Screen.height / 2f + 30;
            if (opts.Count == 0)
            {
                PromptLine(cx, y, $"[{key}] " + player.Current.Prompt);
                return;
            }
            y += PromptLine(cx, y, player.Current.Prompt) + 4f;
            optStyle ??= new GUIStyle(hudSmall) { wordWrap = false, clipping = TextClipping.Clip, alignment = TextAnchor.MiddleLeft };
            optSelStyle ??= new GUIStyle(optStyle) { fontStyle = FontStyle.Bold };
            const float h = 24f;
            var texts = new string[opts.Count];
            float w = 360f;
            for (int i = 0; i < opts.Count; i++)
            {
                var o = opts[i];
                texts[i] = (i == player.Selected ? $"[{key}]  " : "      ") + o.label + (!o.enabled && !string.IsNullOrEmpty(o.note) ? $"   ({o.note})" : "");
                w = Mathf.Max(w, optSelStyle.CalcSize(new GUIContent("[" + key + "]  " + o.label + (!o.enabled && !string.IsNullOrEmpty(o.note) ? $"   ({o.note})" : ""))).x + 16f);
            }
            w = Mathf.Min(w, Screen.width - 40f);
            GUI.color = new Color(0f, 0f, 0f, 0.55f);
            GUI.DrawTexture(new Rect(cx - w / 2f - 6, y - 3, w + 12, opts.Count * h + 6), Texture2D.whiteTexture);
            for (int i = 0; i < opts.Count; i++)
            {
                var o = opts[i];
                bool sel = i == player.Selected;
                if (sel) { GUI.color = new Color(1f, 0.8f, 0.3f, 0.35f); GUI.DrawTexture(new Rect(cx - w / 2f - 4, y + i * h, w + 8, h - 2), Texture2D.whiteTexture); }
                GUI.color = !o.enabled ? new Color(1f, 1f, 1f, 0.45f) : sel ? new Color(1f, 0.92f, 0.6f) : Color.white;
                GUI.Label(new Rect(cx - w / 2f + 4, y + i * h, w - 4, h), texts[i], sel ? optSelStyle : optStyle);
            }
            GUI.color = Color.white;
        }

        // ------------------------------------------------------------------ towing (paid fast travel for a machine)

        FPSBase.Vehicles.VehicleBase towing;
        /// <summary>The machine the map is open to tow (tests).</summary>
        public FPSBase.Vehicles.VehicleBase Towing => towing;
        Vector3? towDest;

        /// <summary>Open the map to pick where a tow truck should take `v` (you ride along).</summary>
        public void OpenTow(FPSBase.Vehicles.VehicleBase v)
        {
            mapView = default;
            Debug.Log($"[Panel] tow window for {(v != null ? v.displayName : "nothing")} (was: '{PanelTitle}', occupied {(v != null && v.Occupied)}, frame {Time.frameCount})");
            OpenShop("Map", DrawMapRect, MapWindow);
            towing = v; towDest = null;
        }

        // ------------------------------------------------------------------ map

        static Vector3 Ground(Vector3 p) => FPSBase.Mining.VehicleDealer.GroundAt(p);

        Rect mapView;           // the part of the world the big map shows (zoom / drag)
        bool mapGrab, mapDragged;
        Vector2 mapDown;

        static Rect Zoomed(Rect v, float k, Rect world)
        {
            float ns = Mathf.Clamp(v.width * k, 40f, world.width * 1.25f);
            return new Rect(v.center.x - ns / 2f, v.center.y - ns / 2f, ns, ns);
        }

        /// <summary>
        /// The way you're facing on the map: in a machine, the way it points (Dec 4 2026, "if a player is in a car facing forward but
        /// their camera is turned to the side its still facing forward on the map": the arrow followed the camera); on foot, where you look.
        /// </summary>
        float MyYaw()
        {
            if (ActiveVehicle is Component vc && vc != null) return vc.transform.eulerAngles.y;
            return CamYaw();
        }

        /// <summary>The map window: as big as the screen allows (so all of it shows, no scrolling).</summary>
        static Vector2 MapWindow => new Vector2(1560f, 940f);

        Vector2 mapListScroll;
        GUIStyle mapRowName, mapRowNote, mapLegend, mapPill;

        /// <summary>
        /// (Dec 4 2026, "make the tow to me etc all visible on one screen not having to scroll down same with when you tow something")
        /// The map on the left, as tall as the window; beside it travel, your machines (each with its tow and flip buttons) or, when a
        /// machine's being towed, where to and what it costs. Only the list of machines scrolls, and only once there are more than fit.
        /// </summary>
        void DrawMapRect(Rect body)
        {
            var site = FPSBase.Mining.DigSite.Instance;
            var who = ActiveVehicle as Component;
            Vector3 me = who != null ? who.transform.position : (player != null ? player.transform.position : Vector3.zero);
            Rect world = site != null ? site.FieldRect : new Rect(-50, -200, 300, 320);
            foreach (var g in FPSBase.Mining.DigSite.All)
                if (g != null && g != site) { var f = g.FieldRect; world = Rect.MinMaxRect(Mathf.Min(world.xMin, f.xMin), Mathf.Min(world.yMin, f.yMin), Mathf.Max(world.xMax, f.xMax), Mathf.Max(world.yMax, f.yMax)); }
            foreach (var m in MapMarker.All)
            {
                Vector3 q = m.transform.position;
                world = Rect.MinMaxRect(Mathf.Min(world.xMin, q.x - 20), Mathf.Min(world.yMin, q.z - 20), Mathf.Max(world.xMax, q.x + 20), Mathf.Max(world.yMax, q.z + 30));
            }
            var mv = MapView.Instance;
            if (mv != null && mv.Ready) world = mv.World;
            else { float size = Mathf.Max(world.width, world.height); world = new Rect(world.center.x - size / 2f, world.center.y - size / 2f, size, size); }
            if (mapView.width <= 0f) mapView = world;

            mapRowName ??= new GUIStyle(FPSBase.UI.ShopTheme.CardName) { wordWrap = false, fontSize = 15 };
            mapRowNote ??= new GUIStyle(FPSBase.UI.ShopTheme.Small) { wordWrap = false, fontSize = 13 };
            mapLegend ??= new GUIStyle(FPSBase.UI.ShopTheme.Small) { wordWrap = false, richText = true, alignment = TextAnchor.MiddleLeft, fontSize = 13 };
            mapPill ??= new GUIStyle(GUI.skin.button) { fontSize = 13, padding = new RectOffset(6, 6, 2, 2) };

            // the map: a square as tall as the window, on the left
            float px = Mathf.Min(body.height, body.width * 0.62f);
            var r = new Rect(body.x, body.y, px, px);
            var side = new Rect(r.xMax + 20f, body.y, body.xMax - r.xMax - 20f, body.height);

            // zoom (scroll, toward the mouse) and drag
            var ev = Event.current;
            Vector3 W(Vector2 q) => new Vector3(mapView.x + (q.x - r.x) / r.width * mapView.width, 0f, mapView.y + (r.yMax - q.y) / r.height * mapView.height);
            var tools = new Rect(r.x + 8f, r.y + 8f, 4 * 92f, 28f); // (the zoom buttons over the map's top left: clicks there aren't the map's)
            bool onMap = r.Contains(ev.mousePosition) && !tools.Contains(ev.mousePosition);
            if (onMap && ev.type == EventType.ScrollWheel)
            {
                Vector3 at = W(ev.mousePosition);
                float k = ev.delta.y > 0f ? 1.25f : 0.8f;
                float ns = Mathf.Clamp(mapView.width * k, 40f, world.width * 1.25f);
                float fx = (at.x - mapView.x) / mapView.width, fz = (at.z - mapView.y) / mapView.height;
                mapView = new Rect(at.x - fx * ns, at.z - fz * ns, ns, ns);
                ev.Use();
            }
            else if (onMap && ev.type == EventType.MouseDown && ev.button == 1)
            {
                // (Dec 4 2026, "players can ping on the map") right-click: mark the spot for everyone (on your own: take it away)
                Vector3 at = W(ev.mousePosition);
                MapPings.Place(new Vector2(at.x, at.z), 14f * mapView.width / r.width);
                ev.Use();
            }
            else if (onMap && ev.type == EventType.MouseDown && ev.button == 0) { mapGrab = true; mapDragged = false; mapDown = ev.mousePosition; ev.Use(); }
            else if (mapGrab && ev.type == EventType.MouseDrag)
            {
                if ((ev.mousePosition - mapDown).sqrMagnitude > 16f) mapDragged = true;
                float ppm = r.width / mapView.width;
                mapView.x -= ev.delta.x / ppm; mapView.y += ev.delta.y / ppm;
                ev.Use();
            }
            else if (mapGrab && ev.type == EventType.MouseUp)
            {
                mapGrab = false;
                if (!mapDragged && towing != null && r.Contains(ev.mousePosition)) towDest = Ground(W(ev.mousePosition));
                // (Dec 4 2026, "make it so i can click on the red property dots and they bring up the property view with a buy option")
                else if (!mapDragged && towing == null && r.Contains(ev.mousePosition) && MapView.Hovered != null && MapView.Hovered.click != null)
                { var click = MapView.Hovered.click; MapView.Hovered = null; click(); }
                ev.Use();
            }

            var shown = mapView;
            Vector2 M(Vector3 p) => new Vector2(r.x + (p.x - shown.x) / shown.width * r.width, r.yMax - (p.z - shown.y) / shown.height * r.height);
            FPSBase.UI.ShopTheme.Fill(new Rect(r.x - 2, r.y - 2, r.width + 4, r.height + 4), FPSBase.UI.ShopTheme.GoldDim);
            if (mv != null) mv.Draw(r, shown, true, me, MyYaw());
            void Dot(Vector3 p, float s, Color c, string label)
            {
                Vector2 q = M(p);
                if (!r.Contains(q)) return;
                GUI.color = Color.black; GUI.DrawTexture(new Rect(q.x - s / 2 - 1, q.y - s / 2 - 1, s + 2, s + 2), Texture2D.whiteTexture);
                GUI.color = c; GUI.DrawTexture(new Rect(q.x - s / 2, q.y - s / 2, s, s), Texture2D.whiteTexture);
                if (label != null) { GUI.color = Color.white; GUI.Label(new Rect(q.x + s, q.y - 10, 180, 20), label, markerStyle); }
            }
            GUI.color = Color.white;
            // over the map: zoom buttons at the top, the key along the bottom
            if (GUI.Button(new Rect(tools.x, tools.y, 86, 28), "Zoom in", mapPill)) mapView = Zoomed(mapView, 0.6f, world);
            if (GUI.Button(new Rect(tools.x + 92, tools.y, 86, 28), "Zoom out", mapPill)) mapView = Zoomed(mapView, 1.6f, world);
            if (GUI.Button(new Rect(tools.x + 184, tools.y, 86, 28), "On me", mapPill)) mapView = new Rect(me.x - mapView.width / 2f, me.z - mapView.height / 2f, mapView.width, mapView.height);
            if (GUI.Button(new Rect(tools.x + 276, tools.y, 86, 28), "Whole map", mapPill)) mapView = world;
            var key = new Rect(r.x, r.yMax - 44f, r.width, 44f);
            FPSBase.UI.ShopTheme.Fill(key, new Color(0.06f, 0.045f, 0.03f, 0.8f));
            GUI.Label(new Rect(key.x + 10, key.y + 2, key.width - 20, 20), "<color=#ff5a40>▲</color> you   <color=#5ab4ff>▲</color> friends   <color=#e84a3a>●</color> land for sale   <color=#4fd95a>●</color> your land   <color=#ffdb33>◆</color> ping   <color=#ffe050>●</color> customer   <color=#ff8020>●</color> job taken   <color=#ffd060>■</color> your claim", mapLegend);
            GUI.Label(new Rect(key.x + 10, key.y + 21, key.width - 20, 20), "Scroll to zoom, drag to move   ·   point at a dot to see the land, click it to buy   ·   right-click to ping (again to clear it)", mapLegend);

            if (towing != null && (towing == null || towing.Occupied)) { Debug.Log("[Panel] tow dropped: the machine has someone in it"); towing = null; towDest = null; }
            if (towing != null)
            {
                Dot(towing.transform.position, 12, new Color(1f, 0.6f, 0.1f), towing.displayName);
                if (towDest.HasValue) Dot(towDest.Value, 12, new Color(1f, 0.9f, 0.2f), "TOW HERE");
                GUI.color = Color.white;
            }

            GUILayout.BeginArea(side);
            if (towing != null)
            {
                GUILayout.Label("Tow", hudBig);
                GUILayout.Label(towing.displayName, FPSBase.UI.ShopTheme.Heading);
                GUILayout.Label($"{Vector3.Distance(towing.transform.position, me):0} m from you  ·  fuel {towing.FuelFraction * 100f:0}%", FPSBase.UI.ShopTheme.Body);
                GUILayout.Space(10);
                if (!towDest.HasValue) GUILayout.Label("Click on the map where the tow truck should drop it off. You ride along.", FPSBase.UI.ShopTheme.Body);
                else
                {
                    float cost = towing.TowCost(towDest.Value);
                    float dist = Vector3.Distance(towing.transform.position, towDest.Value);
                    GUILayout.Label($"To the yellow mark: {dist:0} m. The tow costs ${cost:N0}" + (Economy.Instance != null && Economy.Instance.Unlimited ? " (free in test mode)" : "") + ". Click the map again to pick somewhere else.", FPSBase.UI.ShopTheme.Body);
                    GUILayout.Space(10);
                    GUI.enabled = Economy.Instance == null || Economy.Instance.CanAfford(cost);
                    if (GUILayout.Button($"Tow it there  (${cost:N0})", FPSBase.UI.ShopTheme.BuyButton, GUILayout.Height(44)))
                    {
                        var v = towing; var d = towDest.Value;
                        towing = null; towDest = null;
                        ClosePanel();
                        v.TowTo(d, player);
                    }
                    GUI.enabled = true;
                }
                GUILayout.Space(8);
                if (GUILayout.Button("Back to the list", GUILayout.Height(32))) { towing = null; towDest = null; }
                GUILayout.EndArea();
                return;
            }

            // travel: three to a row
            GUILayout.Label("Travel", hudBig);
            bool onFoot = ActiveVehicle == null && player != null && player.isActiveAndEnabled;
            GUI.enabled = onFoot;
            float bw = (side.width - 16f) / 3f;
            int col = 0;
            GUILayout.BeginHorizontal();
            foreach (var m in MapMarker.All)
            {
                if (!m.travel) continue;
                if (GUILayout.Button(m.label, mapPill, GUILayout.Height(30), GUILayout.Width(bw)))
                {
                    Vector3 to = Ground(m.transform.position + m.arriveOffset) + Vector3.up * 0.1f;
                    player.PlaceAt(to, Quaternion.LookRotation(m.transform.position - to).eulerAngles.y);
                    ClosePanel();
                    Toast($"Travelled to {m.label}");
                    GUI.enabled = true;
                    GUILayout.EndHorizontal(); GUILayout.EndArea();
                    return;
                }
                if (++col % 3 == 0) { GUILayout.EndHorizontal(); GUILayout.BeginHorizontal(); }
            }
            GUILayout.EndHorizontal();
            GUI.enabled = true;
            if (!onFoot) GUILayout.Label("Get out of the machine to travel or call a tow to you.", FPSBase.UI.ShopTheme.Small);

            // your machines, nearest first: a card each, its tow and flip buttons on it
            GUILayout.Space(10);
            var list = new System.Collections.Generic.List<FPSBase.Vehicles.VehicleBase>(FPSBase.Vehicles.VehicleBase.All);
            list.RemoveAll(v => v == null);
            list.Sort((a, b) => Vector3.Distance(a.transform.position, me).CompareTo(Vector3.Distance(b.transform.position, me)));
            GUILayout.Label($"Your machines  ·  {list.Count}", hudBig);
            mapListScroll = GUILayout.BeginScrollView(mapListScroll, GUILayout.ExpandHeight(true));
            foreach (var v in list)
            {
                var card = GUILayoutUtility.GetRect(10f, 64f, GUILayout.ExpandWidth(true));
                FPSBase.UI.ShopTheme.Fill(card, card.Contains(Event.current.mousePosition) ? FPSBase.UI.ShopTheme.CardHover : FPSBase.UI.ShopTheme.Card);
                var pic = FPSBase.UI.VehiclePreviews.Top(v, v.displayName);
                float tx = card.x + 10f;
                if (pic != null) { GUI.color = Color.white; GUI.DrawTexture(new Rect(card.x + 6f, card.y + 4f, 56f, 56f), pic, ScaleMode.ScaleToFit, true); tx = card.x + 68f; }
                bool tipped = v.transform.up.y < 0.75f;
                float btnW = 270f;
                GUI.Label(new Rect(tx, card.y + 8f, card.xMax - btnW - tx - 6f, 22f), v.displayName + (v.Occupied ? "  (you)" : ""), mapRowName);
                GUI.Label(new Rect(tx, card.y + 34f, card.xMax - btnW - tx - 6f, 20f), $"{Vector3.Distance(v.transform.position, me):0} m  ·  fuel {v.FuelFraction * 100f:0}%" + (tipped ? "  ·  TIPPED" : ""), mapRowNote);
                var box = v.GetComponent<BoxCollider>();
                float reach = 4f + (box != null ? box.size.z * 0.6f : 3f);
                Vector3 f = player != null ? Vector3.ProjectOnPlane(player.transform.forward, Vector3.up).normalized : Vector3.forward;
                Vector3 toMe = me + f * reach;
                float bx = card.xMax - btnW - 4f, by = card.y + 16f;
                GUI.enabled = onFoot && !v.Occupied && !v.Buried && !v.NetRemoteDriven;
                if (GUI.Button(new Rect(bx, by, 116f, 32f), $"Tow to me ${v.TowCost(toMe):N0}", mapPill)) v.TowTo(toMe, null);
                if (GUI.Button(new Rect(bx + 120f, by, 66f, 32f), "Tow…", mapPill)) { towing = v; towDest = null; }
                GUI.enabled = true;
                if (GUI.Button(new Rect(bx + 190f, by, 76f, 32f), "Flip", mapPill)) v.Recover();
                GUILayout.Space(6f);
            }
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        // ------------------------------------------------------------------ help

        void DrawHelp()
        {
            string K(GameAction a) => Controls.N(a);
            void H(string t) { GUILayout.Space(8); GUILayout.Label(t, hudBig); }
            void P(string t) => GUILayout.Label(t, hudSmall);
            H("The gold loop");
            P("1. Strip the topsoil and clay off the claim (gold-coloured stakes) — it carries little gold.");
            P("2. Dig the PAY GRAVEL underneath (richest just above bedrock) and load it in a truck.");
            P("3. Tip it into the wash plant hopper. Clean up the sluice, then sell the gold at the gold buyer (the assay office at the south end of East Ave in town).");
            P($"Use {K(GameAction.Interact)} on buildings, pumps and machines. Esc pauses (save, settings, music and sound volumes, key bindings, unlimited-money test mode).");
            H("Controller");
            P("On foot: left stick walks, right stick looks, A jump, B crouch, L3 sprint, X use, LB / RB pick a menu option. D-pad up: metal detector, RT digs with the hand shovel.");
            P("Driving: RT gas, LT brake / reverse, left stick steers, A handbrake, X get out, R3 cab view, D-pad down: flip / unstick. Trucks: right stick looks around; RB / LB dump box up / down, Y tailgate, D-pad up 4x4, D-pad right diff lock.");
            P("Machines: right stick works the blade / arms (pull back to raise, sideways to tilt or curl / dump); hold L3 to look around with it instead. Dozer: LB / RB swivel the blade, Y / B ripper. Excavator: left stick swings and runs the stick, right stick boom and bucket. RT / LT drive the tracks, and while you hold one the left stick steers them; D-pad left / right spins on the spot. RB / LB front blade. Dozers and loaders steer with the left stick like a truck.");
            P("Menus and shops: left stick moves the pointer, A clicks, right stick scrolls, B goes back, Menu (Start) pauses. View opens the map.");
            H("Flight sticks");
            P("One or two joysticks (Thrustmaster, Logitech...) work as they are. Excavator: left stick swings (sideways) and runs the stick (forward = out, back = in), right stick works the boom (forward = down, back = up) and the bucket (left = curl, right = open), like a real excavator's joysticks. The left hat drives the tracks, the right hat the front blade. Trucks, dozers and loaders: the left stick drives (forward = gas, back = brake / reverse, sideways steers, trigger = handbrake), the right stick works the blade or arms (pull back to raise). Change any of it in Settings > Controls > Change key bindings, in the sticks column, and swap the two sticks there if they came up the wrong way round.");
            H("Ground layers");
            P("Topsoil — top ~1.2 m. Easy digging, almost no gold.");
            P("Clay — sticky band under the topsoil (thicker in places). Digs SLOW, little gold, and clay in the wash plant rolls gold away in clay balls. Upgrade the Clay scrubber, or sell clay at the sand & gravel yard.");
            P("Sand lenses — loose, digs FAST, some gold.");
            P("Pay gravel (inside the claim) / gravel — the gold-bearing layer. Bedrock stops you at the bottom.");
            P("Boulders are buried in the gravel. Dig around one, rip it or shove it hard to break it loose. Loose rocks lie about the field and the land round it too. Drag the bucket in under one and curl it: it rolls in over the lip and rides there as long as you keep the bucket level; tip it too far or swing too hard and it slides out. Big ones can be balanced on top, or pushed with a dozer. The wash plant's grizzly throws rocks out.");
            P("Trees in the dig field and on the hills round it can be knocked down: push one with a blade, the bucket or the arm (high up the trunk goes easier) till its roots give. Branches snap off when it lands. A fallen tree can be pushed and dragged; dig out under one and it falls.");
            P("The excavator HUD shows what the bucket tip is in. Truck and bucket HUDs show what the load is made of.");
            H("Selling dirt");
            P("The Sand & Gravel Yard pays for what a load is made of (gravel, sand, rock, clay, dirt) — handy for overburden, tailings and rocks. Gold in a load you sell there is lost!");
            H("Metal detector (on foot)");
            P($"{K(GameAction.DetectorToggle)} takes it out. Walk slowly over the dirt field: HIGH tone = gold, middle = coins/relics, low grunt = junk iron. {K(GameAction.DetectorDiscriminate)} ignores iron.");
            P($"Stand where it's loudest and press {K(GameAction.HandDig)} to dig with the shovel until the find pops out. Nuggets go to your gold, coins and relics pay cash. Bigger finds ring deeper.");
            H("Sticky charges (blasting rock)");
            P($"Buy sticky charges at the equipment dealer (left side of the shop). {K(GameAction.BombToggle)} takes one out; aim and hold {K(GameAction.BombThrow)} (or the left mouse button) to wind up, let go to throw. It sticks where it lands (a rock face, the ground, a machine), beeps and blinks for four seconds and goes off. Stand well back: the blast knocks you and machines about.");
            P("The blast breaks a crater out of the stone: loose rocks to push with a dozer or pick up with a bucket or thumb, and broken rock on the ground. Hard ground it breaks can be dug from then on. Crown land can't be blasted. In VR, the charge is in your right hand: squeeze the grip, swing and let go to throw it.");
            H("Machines");
            P($"{K(GameAction.Phone)} opens your phone: people in the town over the hill (east, follow the road from the heavy yard) text you jobs, a gravel driveway or a trench (how long, deep and wide, and where on their lot), with what they'll pay. Accept one and it's marked out (a light blue box shows how wide and deep to dig), pinned on the map, an orange beacon stands over the house, and the text tells you which way to turn coming into town. Don't hit their house, mailbox, fences or trees: they take a share off the bill for damage. Buy gravel at the landscape supply at the north end of West Ave (back a truck under the bin), dump it on the drive, spread it with a skid steer, then Finish on the phone to get paid.");
            P("Playing with friends, everyone gets the same customers. Accept a job Just me (all the pay is yours) or Share with crew (anyone can do it and finish it, and the pay is split between everyone).");
            P("The minimap in the bottom right follows you: machines are little icons that look like them, and players are arrows pointing where they look. The big map zooms with the scroll wheel and drags around.");
            P($"{K(GameAction.Map)} opens the map: fast travel, see all your machines, have one towed (to you, or anywhere: you ride along) or flip it upright. Look at a machine on foot and scroll to refuel it from a tidy tank, reposition it or call a tow. In a machine, {K(GameAction.Recover)} flips it upright / unsticks it.");
            P("Machines burn diesel — refuel at the fuel station where the road comes into town. Buy bigger machines from the dealer (heavy ones are delivered to the heavy-equipment yard).");
            P("Excavator: push the bucket in too hard and the ground lifts the machine — the HUD warns you. Big dozers have rippers for hard ground and boulders.");
        }

        void DrawPanel()
        {
            // the shop look (brown, gold and green) for every panel
            var oldSkin = GUI.skin;
            GUI.skin = FPSBase.UI.ShopTheme.Skin;
            panelStyle ??= new GUIStyle { normal = { background = FPSBase.UI.ShopTheme.TexDeep }, border = new RectOffset(7, 7, 7, 7) };
            bool shop = panelDrawRect != null;
            if (panelDrawnFrame < 0 && Event.current.type == EventType.Repaint)
            {
                panelDrawnFrame = Time.frameCount;
                if (panelTitle == "Map") Debug.Log($"[Panel] map drawn {Time.frameCount - panelOpenedFrame} frames after opening{(towing != null ? ", to tow " + towing.displayName : "")}");
            }
            float w = shop ? Mathf.Min(shopSize.x, Screen.width - 40f) : Mathf.Min(panelWidth, Screen.width - 40f), h = shop ? Mathf.Min(shopSize.y, Screen.height - 40f) : Mathf.Min(660f, Screen.height - 80f);
            var r = new Rect(Mathf.Round((Screen.width - w) / 2f), Mathf.Round((Screen.height - h) / 2f), w, h);
            FPSBase.UI.ShopTheme.Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0f, 0f, 0f, 0.35f));
            GUI.Box(r, GUIContent.none, panelStyle);
            // title bar: gold title, a gold rule under it, the shop's corner note (money) on the right
            GUI.Label(new Rect(r.x + 20, r.y + 10, w - 40, 40), panelTitle, FPSBase.UI.ShopTheme.Title);
            if (!string.IsNullOrEmpty(PanelCorner)) GUI.Label(new Rect(r.x + 20, r.y + 14, w - 40, 32), PanelCorner, FPSBase.UI.ShopTheme.Money);
            FPSBase.UI.ShopTheme.Fill(new Rect(r.x + 16, r.y + 54, w - 32, 2), FPSBase.UI.ShopTheme.GoldDim);
            var body = new Rect(r.x + 18, r.y + 66, w - 36, h - 66 - 58);
            if (shop) panelDrawRect(body);
            else
            {
                GUILayout.BeginArea(body);
                panelScroll = GUILayout.BeginScrollView(panelScroll);
                // as wide as the window (a long row mustn't widen everything and push it off the side)
                GUILayout.BeginVertical(GUILayout.Width(body.width - 22f));
                panelDraw?.Invoke();
                GUILayout.EndVertical();
                GUILayout.EndScrollView();
                GUILayout.EndArea();
            }
            if (GUI.Button(new Rect(r.xMax - 200, r.yMax - 48, 182, 36), Controls.HasPad ? "Close  (Esc / B)" : "Close  (Esc)", FPSBase.UI.ShopTheme.PlainButton)) ClosePanel();
            GUI.skin = oldSkin;
        }

        /// <summary>Waiting for the player to press the new key for an action (Esc cancels).</summary>
        void CaptureKey(Keyboard kb)
        {
            if (kb == null || !capturing.HasValue) return;
            if (kb.escapeKey.wasPressedThisFrame) { capturing = null; return; }
            foreach (var k in kb.allKeys)
                if (k != null && k.wasPressedThisFrame && k.keyCode != Key.None)
                {
                    Controls.Set(capturing.Value, k.keyCode);
                    capturing = null;
                    return;
                }
        }

        /// <summary>Waiting for the controller button for an action (Esc / Menu cancels, Delete / Backspace clears it).</summary>
        void CapturePad(Keyboard kb)
        {
            if (!capturingPad.HasValue) return;
            var gp = Gamepad.current;
            if ((kb != null && kb.escapeKey.wasPressedThisFrame) || (gp != null && gp.startButton.wasPressedThisFrame)) { capturingPad = null; return; }
            if (kb != null && (kb.deleteKey.wasPressedThisFrame || kb.backspaceKey.wasPressedThisFrame)) { Controls.SetPad(capturingPad.Value, Pad.None); capturingPad = null; return; }
            var p = Controls.PadJustPressed();
            if (p == Pad.None) return;
            Controls.SetPad(capturingPad.Value, p);
            capturingPad = null;
        }

        /// <summary>Waiting for a flight stick input for an action (Esc cancels, Delete / Backspace clears it).</summary>
        void CaptureStick(Keyboard kb)
        {
            if (!capturingStick.HasValue) return;
            if (kb != null && kb.escapeKey.wasPressedThisFrame) { capturingStick = null; return; }
            if (kb != null && (kb.deleteKey.wasPressedThisFrame || kb.backspaceKey.wasPressedThisFrame)) { FlightSticks.Set(capturingStick.Value, default); capturingStick = null; return; }
            var b = FlightSticks.Moved();
            if (b.None) return;
            FlightSticks.Set(capturingStick.Value, b);
            capturingStick = null;
        }

        void DrawControlsMenu()
        {
            GUI.skin = MT.Skin;
            float P(float v) => MT.Px(v);
            MT.Dim(menuOpen ? (MenuBackdropShowing ? 0.42f : 0.94f) : 0.35f);
            var c = MenuWindow(940, 900);
            MT.Panel(c, true);
            void Back() { controlsOpen = false; capturing = null; capturingPad = null; capturingStick = null; }
            if (MT.Header(c, "KEY BINDINGS", "KEYBOARD  •  CONTROLLER  •  FLIGHT STICKS", null)) { Back(); return; }
            float pad = P(30), footH = P(64);
            var body = new Rect(c.x + pad - P(10), c.y + MT.HeaderH + P(12), c.width - 2f * pad + P(20), c.height - MT.HeaderH - P(12) - footH);
            GUILayout.BeginArea(body);
            MT.HintLabel("Click a key, then press the new key (Esc cancels). Keys in different groups can share a key — e.g. W drives and walks. Red = clash with another action used at the same time.");
            MT.HintLabel("Controller: click the controller column, then press a button, trigger, D-pad direction or push a stick (Esc or Menu cancels, Delete clears it).");
            // (Dec 6 2026, "i plugged in two thrust master sticks i need them to work with the game")
            int nSticks = FlightSticks.Count;
            MT.HintLabel(nSticks == 0 ? "Flight sticks: none plugged in (Thrustmaster, Logitech and other joysticks work: plug them in and they show up here)."
                : nSticks == 1 ? $"Flight sticks: 1 found, Stick 1 = {FlightSticks.StickName(0)}. Click the sticks column, then move an axis, turn the twist, press a button or push the hat (Delete clears it)."
                : $"Flight sticks: Stick 1 (left hand) = {FlightSticks.StickName(0)}, Stick 2 (right hand) = {FlightSticks.StickName(1)}{(nSticks > 2 ? $" (and {nSticks - 2} more)" : "")}. Click the sticks column, then move an axis, press a button or push the hat (Delete clears it).");
            if (nSticks >= 2)
            {
                var sr = GUILayoutUtility.GetRect(10f, P(34), GUILayout.ExpandWidth(true));
                if (MT.Neutral(new Rect(sr.x + P(10), sr.y + P(2), P(300), P(30)), "SWAP STICK 1 AND STICK 2")) FlightSticks.Swapped = !FlightSticks.Swapped;
                MT.Text(new Rect(sr.x + P(320), sr.y, sr.width - P(330), sr.height), "Wiggle your left stick: if the bindings below don't say S1, swap them.", MT.Note, MT.Sand);
            }
            GUILayout.Space(P(4));
            controlsScroll = GUILayout.BeginScrollView(controlsScroll);
            string lastCat = null;
            foreach (var b in Controls.Defaults)
            {
                if (b.category != lastCat)
                {
                    MT.SectionTitle(b.category, lastCat == null);
                    lastCat = b.category;
                }
                var r = GUILayoutUtility.GetRect(10f, P(36), GUILayout.ExpandWidth(true));
                if (MT.IsHover(r)) MT.Fill(r, new Color(0.2f, 0.149f, 0.11f, 0.72f));
                float lw = Mathf.Round(r.width * 0.38f), kw = P(116), pw = P(132), sw = P(132), kh = P(28), ky = Mathf.Round(r.center.y - kh / 2f);
                GUI.Label(new Rect(r.x + P(10), r.y, lw - P(10), r.height), b.label, MT.Label);
                bool waiting = capturing == b.action;
                if (MT.Keycap(new Rect(r.x + lw + P(8), ky, kw, kh), waiting ? "Press a key…" : Controls.KeyName(Controls.Get(b.action)), waiting)) { capturing = b.action; capturingPad = null; capturingStick = null; }
                bool padWait = capturingPad == b.action;
                if (MT.Keycap(new Rect(r.x + lw + P(16) + kw, ky, pw, kh), padWait ? "Press a button…" : Controls.PadName(b.action) ?? "—", padWait)) { capturingPad = b.action; capturing = null; capturingStick = null; }
                bool stickWait = capturingStick == b.action;
                if (MT.Keycap(new Rect(r.x + lw + P(24) + kw + pw, ky, sw, kh), stickWait ? "Move a stick…" : FlightSticks.Name(b.action) ?? "—", stickWait)) { capturingStick = b.action; capturing = null; capturingPad = null; FlightSticks.BeginCapture(); }
                string clash = Controls.Conflicts(b.action);
                float nx = r.x + lw + P(38) + kw + pw + sw;
                MT.Text(new Rect(nx, r.y, r.xMax - P(10) - nx, r.height), clash ?? (Controls.Get(b.action) != b.key ? $"(default {Controls.KeyName(b.key)})" : ""), MT.Note, clash != null ? MT.DangerText : MT.Sand);
            }
            GUILayout.Space(P(8));
            GUILayout.EndScrollView();
            GUILayout.EndArea();
            // footer: reset, and back
            var foot = new Rect(c.x + pad, c.yMax - footH, c.width - 2f * pad, footH);
            MT.HairLine(c.x + 1f, foot.y, c.width - 2f);
            if (MT.Neutral(new Rect(foot.x, foot.center.y - P(17), P(220), P(34)), "RESET ALL TO DEFAULTS")) { Controls.ResetAll(); capturing = null; capturingPad = null; capturingStick = null; }
            var ks = MT.KeyHintSize("ESC", "Back");
            if (MT.KeyHint(new Rect(foot.xMax - ks.x, foot.center.y - ks.y / 2f, ks.x, ks.y), "ESC", "Back", true)) Back();
        }

        int pauseTab;
        Vector2 pauseScroll;
        static readonly string[] PauseTabs = { "Game", "Audio", "Graphics", "Controls" };
        float fpsSmooth, applyTimer;
        /// <summary>(tests) false: the machine panel's and the fill bar's words are made and measured every frame (the old way).</summary>
        public static bool HudCache = true;
        object hudFor, barFor; float hudDue, barDue, hudBh, hudCh, barW, barH, barRoom; int hudFont = -1; string hudBody, hudControls; GUIContent barContent;

        /// <summary>
        /// The settings window (the main menu's Options and the pause menu): its title, `above` (the pause menu's save
        /// row), the GAME / AUDIO / GRAPHICS / CONTROLS tabs, the tab's settings (scrolling), and `footer` along the bottom.
        /// </summary>
        void SettingsWindow(string title, string backLabel, System.Action above, System.Action back, System.Action<Rect> footer)
        {
            float P(float v) => MT.Px(v);
            var c = MenuWindow(760, 880);
            MT.Panel(c, true);
            if (MT.Header(c, title, null, backLabel)) { back(); return; }
            float pad = P(30), y = c.y + MT.HeaderH + P(14), footH = P(68);
            if (above != null)
            {
                float ah = P(62);
                GUILayout.BeginArea(new Rect(c.x + pad, y, c.width - 2f * pad, ah));
                above();
                GUILayout.EndArea();
                y += ah;
            }
            int tab = MT.Tabs(new Rect(c.x + pad - P(16), y, c.width - 2f * pad + P(16), P(44)), pauseTab, PauseTabs);
            if (tab != pauseTab) { pauseTab = tab; pauseScroll = Vector2.zero; }
            y += P(44) + P(10);
            GUILayout.BeginArea(new Rect(c.x + pad - P(10), y, c.width - 2f * pad + P(20), c.yMax - footH - y));
            pauseScroll = GUILayout.BeginScrollView(pauseScroll);
            switch (pauseTab)
            {
                case 0: GameTab(); break;
                case 1: AudioTab(); break;
                case 2: GraphicsTab(); break;
                default: ControlsTab(); break;
            }
            GUILayout.Space(P(10));
            GUILayout.EndScrollView();
            GUILayout.EndArea();
            MT.HairLine(c.x + 1f, c.yMax - footH, c.width - 2f);
            footer(new Rect(c.x + pad, c.yMax - footH, c.width - 2f * pad, footH));
        }

        void DrawPauseMenu()
        {
            GUI.skin = MT.Skin;
            float P(float v) => MT.Px(v);
            MT.Dim(0.35f);
            SettingsWindow("PAUSED", "Resume", DrawSaveRow, () => paused = false, foot =>
            {
                float h = P(40), y = Mathf.Round(foot.center.y - h / 2f), x = foot.x;
                if (MT.Primary(new Rect(x, y, P(150), h), "RESUME", MT.ButtonSmall)) paused = false;
                float qw = P(116), mw = confirmQuitToMenu ? P(210) : P(120), nw = P(170);
                float rx = foot.xMax - qw;
                if (MT.Neutral(new Rect(rx, y, qw, h), "QUIT GAME")) QuitGame();
                rx -= P(10) + mw;
                QuitToMenuButton(new Rect(rx, y, mw, h));
                rx -= P(10) + nw;
                if (MT.Neutral(new Rect(rx, y, nw, h), $"MULTIPLAYER ({Controls.N(GameAction.Invite)})")) { paused = false; OpenMultiplayer(); }
            });
        }

        float Slider(string label, float value, float min, float max, string format) => MT.SliderRow(label, value, min, max, format);

        bool Toggle(string label, bool value) => MT.ToggleRow(label, value);

        /// <summary>A line of explanation under a setting.</summary>
        static void Note(string text) => MT.HintLabel(text);

        static void Padded(System.Action draw)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Space(MT.Px(10));
            GUILayout.BeginVertical();
            draw();
            GUILayout.EndVertical();
            GUILayout.Space(MT.Px(10));
            GUILayout.EndHorizontal();
        }

        void GameTab()
        {
            MT.SectionTitle("Camera", true);
            bool tp = Toggle($"Third-person camera on foot  (toggle any time with {Controls.N(GameAction.CabView)})", GameSettings.ThirdPerson);
            if (tp != GameSettings.ThirdPerson) GameSettings.ThirdPerson = tp;
            float d = Slider("Third-person distance", GameSettings.ThirdPersonDistance, 1.5f, 8f, "{0:0.0} m");
            if (Mathf.Abs(d - GameSettings.ThirdPersonDistance) > 0.01f) GameSettings.ThirdPersonDistance = d;

            MT.SectionTitle("Mouse");
            float sens = Slider("Sensitivity", GameSettings.MouseSensitivity, 0.2f, 6f, "{0:0.00}");
            if (Mathf.Abs(sens - GameSettings.MouseSensitivity) > 0.001f) GameSettings.MouseSensitivity = Mathf.Round(sens * 20f) / 20f;
            bool inv = Toggle("Invert mouse Y", GameSettings.InvertY);
            if (inv != GameSettings.InvertY) GameSettings.InvertY = inv;
            bool wj = Toggle("Mouse wheel jumps (CS-style bunny hop bind)", GameSettings.WheelJump);
            if (wj != GameSettings.WheelJump) GameSettings.WheelJump = wj;
            bool auto = Toggle($"Auto bunny hop (hold {Controls.N(GameAction.Jump)} to keep hopping)", GameSettings.AutoBhop);
            if (auto != GameSettings.AutoBhop) GameSettings.AutoBhop = auto;

            MT.SectionTitle("Labels");
            float lo = Slider("Name tags and site labels: opacity", GameSettings.LabelOpacity, 0.15f, 1f, "{0:P0}");
            if (Mathf.Abs(lo - GameSettings.LabelOpacity) > 0.005f) GameSettings.LabelOpacity = Mathf.Round(lo * 20f) / 20f;
            Note("They also get smaller the further away they are.");
            float ho = Slider("Machine panel (bottom left): opacity", GameSettings.HudOpacity, 0f, 1f, "{0:P0}");
            if (Mathf.Abs(ho - GameSettings.HudOpacity) > 0.005f) GameSettings.HudOpacity = Mathf.Round(ho * 20f) / 20f;

            MT.SectionTitle("Excavator controls");
            int mode = (int)GameSettings.ExcavatorControls;
            int newMode = mode;
            GUILayout.Space(MT.Px(4));
            Padded(() => newMode = MT.SegmentedLayout(mode, new[] { "REALISTIC  ·  ISO JOYSTICKS", "SIMPLIFIED  ·  MOUSE" }, 40f));
            if (newMode != mode) GameSettings.ExcavatorControls = (ExcavatorControlMode)newMode;
            Note(newMode == 0
                ? "ISO joysticks on the keyboard: stick, swing, boom, bucket and tracks each have their own keys (see Controls)."
                : "Drive with the Driving keys.  Mouse X swing, mouse Y boom, scroll wheel stick.  Hold left click to curl/dig, right click to dump.");
            GUILayout.Space(MT.Px(6));
            Note("Sensitivity of each function (how fast it moves for a full push):");
            float ss = Slider("Swing", GameSettings.ExSwingSens, 0.25f, 2f, "{0:P0}");
            if (Mathf.Abs(ss - GameSettings.ExSwingSens) > 0.005f) GameSettings.ExSwingSens = Mathf.Round(ss * 20f) / 20f;
            float sb = Slider("Boom up / down", GameSettings.ExBoomSens, 0.25f, 2f, "{0:P0}");
            if (Mathf.Abs(sb - GameSettings.ExBoomSens) > 0.005f) GameSettings.ExBoomSens = Mathf.Round(sb * 20f) / 20f;
            float sk = Slider("Stick in / out", GameSettings.ExStickSens, 0.25f, 2f, "{0:P0}");
            if (Mathf.Abs(sk - GameSettings.ExStickSens) > 0.005f) GameSettings.ExStickSens = Mathf.Round(sk * 20f) / 20f;
            float sc = Slider("Bucket curl / dump", GameSettings.ExBucketSens, 0.25f, 2f, "{0:P0}");
            if (Mathf.Abs(sc - GameSettings.ExBucketSens) > 0.005f) GameSettings.ExBucketSens = Mathf.Round(sc * 20f) / 20f;
            GUILayout.Space(MT.Px(6));
            Note("Digging resistance of each function (how hard the dirt holds it back; 100% as built, 0% none):");
            float rs = Slider("Swing", GameSettings.ExSwingResist, 0f, 2f, "{0:P0}");
            if (Mathf.Abs(rs - GameSettings.ExSwingResist) > 0.005f) GameSettings.ExSwingResist = Mathf.Round(rs * 20f) / 20f;
            float rb = Slider("Boom", GameSettings.ExBoomResist, 0f, 2f, "{0:P0}");
            if (Mathf.Abs(rb - GameSettings.ExBoomResist) > 0.005f) GameSettings.ExBoomResist = Mathf.Round(rb * 20f) / 20f;
            float rk = Slider("Stick", GameSettings.ExStickResist, 0f, 2f, "{0:P0}");
            if (Mathf.Abs(rk - GameSettings.ExStickResist) > 0.005f) GameSettings.ExStickResist = Mathf.Round(rk * 20f) / 20f;
            float rc = Slider("Bucket curl", GameSettings.ExBucketResist, 0f, 2f, "{0:P0}");
            if (Mathf.Abs(rc - GameSettings.ExBucketResist) > 0.005f) GameSettings.ExBucketResist = Mathf.Round(rc * 20f) / 20f;
            float rf = Slider("Full bucket", GameSettings.ExFullResist, 0f, 2f, "{0:P0}");
            if (Mathf.Abs(rf - GameSettings.ExFullResist) > 0.005f) GameSettings.ExFullResist = Mathf.Round(rf * 20f) / 20f;

            MT.SectionTitle("Testing");
            bool unl = Toggle("Unlimited money (everything is free)", GameSettings.UnlimitedMoney);
            if (unl != GameSettings.UnlimitedMoney) GameSettings.UnlimitedMoney = unl;
        }

        void AudioTab()
        {
            MT.SectionTitle("Volume", true);
            float m = Slider("Master", GameSettings.MasterVolume, 0f, 1f, "{0:P0}");
            if (Mathf.Abs(m - GameSettings.MasterVolume) > 0.001f) GameSettings.MasterVolume = m;
            float e = Slider("Engines", GameSettings.EngineVolume, 0f, 1f, "{0:P0}");
            if (Mathf.Abs(e - GameSettings.EngineVolume) > 0.001f) GameSettings.EngineVolume = e;
            float s = Slider("Footsteps", GameSettings.FootstepVolume, 0f, 1f, "{0:P0}");
            if (Mathf.Abs(s - GameSettings.FootstepVolume) > 0.001f) GameSettings.FootstepVolume = s;
            float dt = Slider("Metal detector", GameSettings.DetectorVolume, 0f, 1f, "{0:P0}");
            if (Mathf.Abs(dt - GameSettings.DetectorVolume) > 0.001f) GameSettings.DetectorVolume = dt;
            float fx = Slider("Other effects", GameSettings.EffectsVolume, 0f, 1f, "{0:P0}");
            if (Mathf.Abs(fx - GameSettings.EffectsVolume) > 0.001f) GameSettings.EffectsVolume = fx;
            MT.SectionTitle("Music");
            float mu = Slider("Music", GameSettings.MusicVolume, 0f, 1f, "{0:P0}");
            if (Mathf.Abs(mu - GameSettings.MusicVolume) > 0.001f) GameSettings.MusicVolume = mu;
            bool mig = Toggle("Music while playing (off: only in the menus)", GameSettings.MusicInGame);
            if (mig != GameSettings.MusicInGame) GameSettings.MusicInGame = mig;
            if (MT.ButtonRow(MusicPlayer.NowPlaying != null ? $"Now playing: {MusicPlayer.NowPlaying}" : "No music playing", "NEXT SONG")) MusicPlayer.Next();
            Note("Original lofi tracks made for the game.");
            GUILayout.Space(MT.Px(4));
            Note("Volumes change straight away and are saved.");
        }

        void GraphicsTab()
        {
            bool changed = false;
            MT.SectionTitle("Display", true);
            if (!Application.isEditor)
            {
                var res = GraphicsApply.Resolutions();
                int cur = res.FindIndex(v => v.x == Screen.width && v.y == Screen.height);
                // (biggest first: < goes smaller)
                int step = MT.StepperRow("Resolution", $"{Screen.width} x {Screen.height}");
                if (step != 0) { cur = Mathf.Clamp(cur - step, 0, res.Count - 1); GameSettings.ResolutionW = res[cur].x; GameSettings.ResolutionH = res[cur].y; changed = true; }
                string[] modes = { "FULLSCREEN", "BORDERLESS", "WINDOWED" };
                FullScreenMode[] modeVals = { FullScreenMode.ExclusiveFullScreen, FullScreenMode.FullScreenWindow, FullScreenMode.Windowed };
                int wm = System.Array.IndexOf(modeVals, (FullScreenMode)GameSettings.WindowMode);
                int nwm = MT.SegmentedRow("Window mode", Mathf.Max(0, wm), modes);
                if (nwm != wm) { GameSettings.WindowMode = (int)modeVals[nwm]; changed = true; }
            }
            else Note("(Resolution and window mode apply in the built game.)");
            bool vs = Toggle("V-Sync", GameSettings.VSync);
            if (vs != GameSettings.VSync) { GameSettings.VSync = vs; changed = true; }
            var fps = GraphicsApply.FpsChoices;
            int fi = Mathf.Max(0, System.Array.IndexOf(fps, GameSettings.FpsLimit));
            string[] fpsNames = System.Array.ConvertAll(fps, f => f == 0 ? "NONE" : f.ToString());
            int nfi = MT.SegmentedRow("Frame rate limit", fi, fpsNames);
            if (nfi != fi) { GameSettings.FpsLimit = fps[nfi]; changed = true; }
            bool showTests = Toggle("Show the \"what to test\" list (at the side of the screen)", GameSettings.ShowTestList);
            if (showTests != GameSettings.ShowTestList) GameSettings.ShowTestList = showTests;
            bool showFps = Toggle("Show FPS counter", GameSettings.ShowFps);
            if (showFps != GameSettings.ShowFps) GameSettings.ShowFps = showFps;

            MT.SectionTitle("Quality");
            var names = QualitySettings.names;
            if (names.Length > 1)
            {
                int q = QualitySettings.GetQualityLevel();
                int nq = MT.SegmentedRow("Preset", q, System.Array.ConvertAll(names, n => n.ToUpperInvariant()));
                if (nq != q) { GameSettings.Quality = nq; changed = true; }
            }
            float fov = Slider("Field of view", GameSettings.Fov, 55f, 100f, "{0:0}°");
            if (Mathf.Abs(fov - GameSettings.Fov) > 0.1f) { GameSettings.Fov = Mathf.Round(fov); changed = true; }
            float sd = Slider("Shadow distance", GameSettings.ShadowDistance, 40f, 400f, "{0:0} m");
            if (Mathf.Abs(sd - GameSettings.ShadowDistance) > 1f) { GameSettings.ShadowDistance = Mathf.Round(sd / 10f) * 10f; changed = true; }
            float gd = Slider("Grass distance", GameSettings.GrassDistance, 30f, 250f, "{0:0} m");
            if (Mathf.Abs(gd - GameSettings.GrassDistance) > 1f) { GameSettings.GrassDistance = Mathf.Round(gd / 5f) * 5f; changed = true; }
            // (how far the running water and the dig-able ground reach round you: further looks better at a distance, nearer runs faster)
            int wi = Mathf.Clamp((GameSettings.WaterRange - 3) / 2, 0, 3);
            int nwi = MT.SegmentedRow("Running water out to", wi, System.Array.ConvertAll(new[] { 3, 5, 7, 9 }, n => $"{FPSBase.World.RiverWater.WindowReach(n):0} M"));
            if (nwi != wi) { GameSettings.WaterRange = 3 + nwi * 2; changed = true; }
            float dr = Slider("Dig-able ground out to", GameSettings.DetailRange, 40f, 160f, "{0:0} m");
            if (Mathf.Abs(dr - GameSettings.DetailRange) > 1f) { GameSettings.DetailRange = Mathf.Round(dr / 10f) * 10f; changed = true; }
            Note("Further shows the water's real flow and fine dug ground further off; nearer gives more frames a second.");
            float rd = Slider("Rocks simulated out to", GameSettings.RockDistance, 15f, 80f, "{0:0} m");
            if (Mathf.Abs(rd - GameSettings.RockDistance) > 1f) { GameSettings.RockDistance = Mathf.Round(rd / 5f) * 5f; changed = true; }
            Note("Loose rocks nearer than this roll and can be pushed; further off they lie still, exactly where they are. Nearer gives more frames a second.");
            int aa = MT.SegmentedRow("Anti-aliasing", GameSettings.AntiAliasing, System.Array.ConvertAll(GraphicsApply.AaNames, n => n.ToUpperInvariant()));
            if (aa != GameSettings.AntiAliasing) { GameSettings.AntiAliasing = aa; changed = true; }
            bool mb = Toggle("Motion blur", GameSettings.MotionBlur);
            if (mb != GameSettings.MotionBlur) { GameSettings.MotionBlur = mb; changed = true; }
            bool ar = Toggle("Automatic resolution", GameSettings.AutoResolution);
            if (ar != GameSettings.AutoResolution) { GameSettings.AutoResolution = ar; changed = true; }
            Note("Draws the 3D world at fewer pixels by itself when the graphics card can't keep up with your frame rate, and sharper again when there's room. The menus stay sharp.");
            MT.SectionTitle("VR headset");
            bool vr = Toggle("Play in a VR headset", GameSettings.VrMode);
            if (vr != GameSettings.VrMode) GameSettings.VrMode = vr;
            Note(FPSBase.VR.Vr.On
                ? "You're in the headset now. Turn this off and start the game again to play on the screen."
                : "From the next time you start the game. Quest 3: start Quest Link or Air Link first (or Steam Link with SteamVR), then the game. Starting the game with -vr does the same.");
            if (FPSBase.VR.Vr.Failed != null) Note(FPSBase.VR.Vr.Failed);
            bool grab = Toggle("Grab the cab's joysticks and levers", GameSettings.VrGrab);
            if (grab != GameSettings.VrGrab) GameSettings.VrGrab = grab;
            Note("In VR, squeeze a grip with your hand on a joystick, lever or the steering wheel in a cab to take hold of it and work it. The thumbsticks work the machine all the while too. Off: the grips are only buttons.");
            if (changed) GraphicsApply.All();
        }

        void ControlsTab()
        {
            MT.SectionTitle("Key bindings", true);
            if (MT.ButtonRow("Every action can be rebound, on the keyboard and the controller.", "CHANGE KEY BINDINGS…")) { controlsOpen = true; controlsScroll = Vector2.zero; }
            Note("Keys in different groups can share a key (W drives and walks).");
            MT.SectionTitle("Good to know");
            Note($"Camera: {Controls.N(GameAction.CabView)} switches first / third person on foot, and cab view in machines.");
            Note("Cab screen: Tab (controller: hold R3) looks at the screen in the cab: the gauges, each function's sensitivity and the work mode. Driving, it shows the rear camera.");
            Note($"Map {Controls.N(GameAction.Map)}  ·  Help {Controls.N(GameAction.Help)}  ·  Flip machine {Controls.N(GameAction.Recover)}  ·  Use / get in {Controls.N(GameAction.Interact)}");
        }
    }
}
