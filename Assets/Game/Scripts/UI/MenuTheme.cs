using UnityEngine;

namespace FPSBase.UI
{
    /// <summary>
    /// The look of the main menu, the multiplayer, single player, dev blog and options screens and the pause menu:
    /// deep espresso panels the live scene shows through, warm off-white text with muted sand for hints, Safety
    /// Amber only for the title accent, the active tab, the sliders and toggles and subtle hover borders, and
    /// emerald only for the one main action of a screen. Heavy condensed titles (Impact), DIN-style labels
    /// (Bahnschrift), Segoe UI text and Consolas for numbers (money, times, slider readouts), all Windows' own
    /// fonts, falling back to the built-in one. Sizes follow the window's height (1080 p = 1). IMGUI: call
    /// <see cref="Begin"/> at the top of OnGUI, then draw with the helpers.
    /// </summary>
    public static class MenuTheme
    {
        // ------------------------------------------------------------------ palette

        public static readonly Color Espresso = Hex(0x1E1610, 0.82f);
        public static readonly Color Raised = Hex(0x33261C);
        public static readonly Color Hair = new(0.918f, 0.894f, 0.863f, 0.08f);
        public static readonly Color Amber = Hex(0xE59A24), AmberBright = Hex(0xF2B705);
        public static readonly Color Emerald = Hex(0x4C9A4A), EmeraldHover = Hex(0x5BB059);
        public static readonly Color TextCol = Hex(0xEAE4DC), Sand = Hex(0x9E9386);
        public static readonly Color Danger = Hex(0xB9472F), DangerHover = Hex(0xD25A40), DangerText = Hex(0xE8806A);
        public const string AmberHex = "#E59A24", SandHex = "#9E9386", TextHex = "#EAE4DC", DangerHex = "#E8806A", EmeraldHex = "#5BB059";
        static readonly Color RowHover = Hex(0x33261C, 0.72f);
        static readonly Color Track = new(0.918f, 0.894f, 0.863f, 0.14f);
        static readonly Color Edge = new(0.26f, 0.215f, 0.175f, 0.95f);      // a hairline round a panel (off-white at 8% over espresso)
        static readonly Color EdgeStrong = new(0.34f, 0.29f, 0.24f, 1f);

        static Color Hex(int rgb, float a = 1f) => new(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, a);

        // ------------------------------------------------------------------ scale, fonts, styles

        /// <summary>How big everything is drawn: the window's height over 1080.</summary>
        public static float S { get; private set; } = 1f;
        public static float Px(float v) => Mathf.Round(v * S);

        /// <summary>The skin the menus draw with: the shop skin with neutral buttons, a quiet text field and thin scrollbars.</summary>
        public static GUISkin Skin { get; private set; }
        public static GUIStyle Tight, Title, Tagline, Heading, Subhead, Note, Section, Caps, CapsCenter, Label, LabelBold, Hint, Body, MonoRight, MonoSmall, Button, ButtonSmall, Rail, Tab, Badge, Key;
        static GUIStyle panel, panelEdge, card, cardHover, raised, raisedHover, green, greenHover, shadow, danger, dangerHover,
            pillGreen, pillGreenHover, pillRaised, pillRaisedHover, pillAmber, pillOutline, switchOn, switchOff, keycap, segBg, segOn, segHover, sliderNone, thumb;
        static Texture2D gradient, circle;
        static readonly System.Collections.Generic.List<Object> made = new();
        static float builtFor = -1f;
        static Font titleFont, uiFont, bodyFont, monoFont;
        static bool fontsLoaded;

        /// <summary>Call at the top of OnGUI before drawing a menu: (re)builds the styles for the window's size.</summary>
        public static void Begin()
        {
            float s = Mathf.Round(Mathf.Clamp(Screen.height / 1080f, 0.7f, 1.6f) * 20f) / 20f;
            if (Skin != null && Mathf.Abs(s - builtFor) < 0.001f) return;
            S = s; builtFor = s;
            Build();
        }

        static void Fonts()
        {
            if (fontsLoaded) return;
            fontsLoaded = true;
            var have = new System.Collections.Generic.HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
            try { foreach (var n in Font.GetOSInstalledFontNames()) have.Add(n); } catch { }
            Font Os(params string[] names)
            {
                foreach (var n in names)
                    if (have.Contains(n)) { var f = Font.CreateDynamicFontFromOSFont(n, 16); if (f != null) { f.name = n; return f; } }
                return null; // (the skin's own font)
            }
            titleFont = Os("Impact", "Arial Narrow", "Bahnschrift", "Arial Black");
            uiFont = Os("Bahnschrift", "Segoe UI Semibold", "Segoe UI", "Arial");
            bodyFont = Os("Segoe UI", "Tahoma", "Arial");
            monoFont = Os("Consolas", "Cascadia Mono", "Lucida Console", "Courier New");
            string N(Font f) => f != null ? f.name : "(built-in)";
            Debug.Log($"[Menu] fonts: titles {N(titleFont)}, labels {N(uiFont)}, text {N(bodyFont)}, numbers {N(monoFont)}");
        }

        /// <summary>
        /// A text colour as it should look. Text is drawn in this linear-colour project as if its colour were already
        /// linear, so it came out darker than asked (sand looked mud brown): it's handed over gamma-encoded.
        /// </summary>
        public static Color Tc(Color c) => QualitySettings.activeColorSpace == ColorSpace.Linear ? c.gamma : c;

        static void Col(GUIStyle st, Color c)
        {
            c = Tc(c);
            st.normal.textColor = c; st.hover.textColor = c; st.active.textColor = c; st.focused.textColor = c;
            st.onNormal.textColor = c; st.onHover.textColor = c; st.onActive.textColor = c; st.onFocused.textColor = c;
        }

        static GUIStyle St(Font f, float size, Color c, FontStyle fs = FontStyle.Normal, TextAnchor a = TextAnchor.MiddleLeft, bool wrap = false)
        {
            var st = new GUIStyle(GUIStyle.none) { font = f, fontSize = (int)Px(size), fontStyle = fs, alignment = a, wordWrap = wrap, richText = true, clipping = TextClipping.Clip };
            Col(st, c);
            return st;
        }

        static GUIStyle Bg(Texture2D t, int border)
        {
            var st = new GUIStyle(GUIStyle.none) { border = new RectOffset(border, border, border, border) };
            st.normal.background = t;
            return st;
        }

        static void Build()
        {
            Fonts();
            foreach (var o in made) if (o != null) Object.Destroy(o);
            made.Clear();
            if (Skin != null) Object.Destroy(Skin);

            Title = St(titleFont, 84, TextCol, titleFont != null ? FontStyle.Normal : FontStyle.Bold, TextAnchor.LowerLeft);
            Tagline = St(uiFont, 15, Sand, FontStyle.Bold, TextAnchor.UpperLeft);
            Heading = St(titleFont, 36, TextCol, titleFont != null ? FontStyle.Normal : FontStyle.Bold);
            Subhead = St(uiFont, 19, TextCol, FontStyle.Bold, TextAnchor.UpperLeft, true);
            Note = St(bodyFont, 12, Sand);
            Section = St(uiFont, 13, Amber, FontStyle.Bold);
            Caps = St(uiFont, 12, Sand, FontStyle.Bold);
            CapsCenter = St(uiFont, 12, Sand, FontStyle.Bold, TextAnchor.MiddleCenter);
            Label = St(bodyFont, 15, TextCol);
            LabelBold = St(bodyFont, 16, TextCol, FontStyle.Bold);
            Hint = St(bodyFont, 13, Sand, FontStyle.Normal, TextAnchor.UpperLeft, true);
            Hint.padding = new RectOffset((int)Px(10), (int)Px(10), (int)Px(2), (int)Px(4));
            Body = St(bodyFont, 15, TextCol, FontStyle.Normal, TextAnchor.UpperLeft, true);
            MonoRight = St(monoFont, 14, TextCol, FontStyle.Normal, TextAnchor.MiddleRight);
            MonoSmall = St(monoFont, 13, Sand);
            Button = St(uiFont, 21, TextCol, FontStyle.Bold, TextAnchor.MiddleCenter);
            ButtonSmall = St(uiFont, 13, TextCol, FontStyle.Bold, TextAnchor.MiddleCenter);
            Tight = St(uiFont, 11, TextCol, FontStyle.Bold, TextAnchor.MiddleCenter);
            Rail = St(uiFont, 21, TextCol, FontStyle.Bold);
            Tab = St(uiFont, 15, Sand, FontStyle.Bold, TextAnchor.MiddleCenter);
            Badge = St(uiFont, 11, Hex(0x1E1610), FontStyle.Bold, TextAnchor.MiddleCenter);
            Key = St(monoFont, 12, TextCol, FontStyle.Bold, TextAnchor.MiddleCenter);

            int r = 6, pr = (int)Px(14), sw = (int)Px(11);
            panel = Bg(Round(Espresso, Edge, 8, 1), 8);
            panelEdge = Bg(Round(Espresso, EdgeStrong, 8, 1), 8);
            card = Bg(Round(Hex(0x33261C, 0.55f), Edge, r, 1), r);
            cardHover = Bg(Round(Hex(0x33261C, 0.95f), Hex(0xE59A24, 0.45f), r, 1), r);
            raised = Bg(Round(Raised, Edge, r, 1), r);
            raisedHover = Bg(Round(Hex(0x3D2E22), Hex(0xE59A24, 0.65f), r, 1), r);
            green = Bg(Round(Emerald, Hex(0x5BB059), r, 1), r);
            greenHover = Bg(Round(EmeraldHover, Hex(0x7CCB79), r, 1), r);
            shadow = Bg(Round(new Color(0f, 0f, 0f, 0.38f), new Color(0f, 0f, 0f, 0f), r, 3), r);
            danger = Bg(Round(Danger, Hex(0xD9634B), r, 1), r);
            dangerHover = Bg(Round(DangerHover, Hex(0xF08066), r, 1), r);
            pillGreen = Bg(Round(Emerald, Hex(0x5BB059), pr, 1), pr);
            pillGreenHover = Bg(Round(EmeraldHover, Hex(0x7CCB79), pr, 1), pr);
            pillRaised = Bg(Round(Raised, EdgeStrong, pr, 1), pr);
            pillRaisedHover = Bg(Round(Hex(0x3D2E22), Hex(0xE59A24, 0.75f), pr, 1), pr);
            pillAmber = Bg(Round(Amber, AmberBright, (int)Px(9), 1), (int)Px(9));
            pillOutline = Bg(Round(Hex(0x1E1610, 0.4f), EdgeStrong, (int)Px(12), 1), (int)Px(12));
            switchOn = Bg(Round(Amber, AmberBright, sw, 1), sw);
            switchOff = Bg(Round(Raised, EdgeStrong, sw, 1), sw);
            keycap = Bg(Round(Raised, new Color(0.918f, 0.894f, 0.863f, 0.28f), 4, 1), 4);
            segBg = Bg(Round(Hex(0x140E0A, 0.55f), Edge, r, 1), r);
            segOn = Bg(Round(Hex(0x3D2E22), Hex(0xE59A24, 0.85f), 4, 1), 4);
            segHover = Bg(Round(Hex(0x33261C, 0.9f), Hex(0x33261C, 0.9f), 4, 0), 4);
            circle = Round(Color.white, Color.white, 16, 0);
            sliderNone = new GUIStyle(GUIStyle.none);
            int th = (int)Px(16);
            thumb = new GUIStyle(GUIStyle.none) { fixedWidth = th, fixedHeight = th, border = new RectOffset(8, 8, 8, 8) };
            thumb.normal.background = Round(Amber, AmberBright, 8, 1);
            thumb.hover.background = thumb.active.background = Round(AmberBright, Hex(0xFFE08A), 8, 2);

            // the rail's backing: dark on the left, clear by three quarters of the way across
            gradient = new Texture2D(256, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave };
            for (int x = 0; x < 256; x++)
            {
                float f = x / 255f;
                float a = f < 0.42f ? Mathf.Lerp(0.88f, 0.45f, f / 0.42f) : Mathf.Lerp(0.45f, 0f, Mathf.SmoothStep(0f, 1f, (f - 0.42f) / 0.36f));
                gradient.SetPixel(x, 0, new Color(20 / 255f, 14 / 255f, 10 / 255f, a));
            }
            gradient.Apply();
            made.Add(gradient);

            Skin = Object.Instantiate(ShopTheme.Skin);
            Skin.name = "Menu theme";
            if (bodyFont != null) Skin.font = bodyFont;
            Skin.label.fontSize = (int)Px(15); Col(Skin.label, TextCol);
            Skin.button.normal.background = raised.normal.background; Skin.button.hover.background = raisedHover.normal.background;
            Skin.button.active.background = raised.normal.background; Skin.button.focused.background = raised.normal.background;
            Skin.button.onNormal.background = raised.normal.background; Skin.button.onHover.background = raisedHover.normal.background;
            Skin.button.border = new RectOffset(r, r, r, r);
            Skin.button.font = uiFont; Skin.button.fontSize = (int)Px(14); Col(Skin.button, TextCol);
            var field = Round(Hex(0x120D09, 0.85f), EdgeStrong, r, 1);
            var fieldOn = Round(Hex(0x120D09, 0.9f), Hex(0xE59A24, 0.8f), r, 1);
            Skin.textField.normal.background = field; Skin.textField.hover.background = field; Skin.textField.focused.background = fieldOn;
            Skin.textField.onNormal.background = field; Skin.textField.onFocused.background = fieldOn;
            Skin.textField.border = new RectOffset(r, r, r, r);
            Skin.textField.padding = new RectOffset((int)Px(12), (int)Px(12), (int)Px(6), (int)Px(6));
            Skin.textField.fontSize = (int)Px(16); Skin.textField.alignment = TextAnchor.MiddleLeft; Col(Skin.textField, TextCol);
            Skin.settings.cursorColor = Amber;
            Skin.settings.selectionColor = new Color(0.898f, 0.604f, 0.141f, 0.35f);
            int bw = Mathf.Max(4, (int)Px(6));
            Skin.verticalScrollbar.normal.background = Round(new Color(0.918f, 0.894f, 0.863f, 0.06f), new Color(0.918f, 0.894f, 0.863f, 0.06f), 3, 0);
            Skin.verticalScrollbar.border = new RectOffset(3, 3, 3, 3);
            Skin.verticalScrollbar.fixedWidth = bw; Skin.verticalScrollbar.margin = new RectOffset((int)Px(6), 0, 0, 0); Skin.verticalScrollbar.padding = new RectOffset(0, 0, 0, 0);
            Skin.verticalScrollbarThumb.normal.background = Round(new Color(0.62f, 0.576f, 0.525f, 0.55f), new Color(0.62f, 0.576f, 0.525f, 0.55f), 3, 0);
            Skin.verticalScrollbarThumb.border = new RectOffset(3, 3, 3, 3);
            Skin.verticalScrollbarThumb.fixedWidth = bw;
            Skin.box.normal.background = card.normal.background; Skin.box.border = new RectOffset(r, r, r, r); Col(Skin.box, TextCol);
            made.Add(Skin);
        }

        /// <summary>A rounded box: `fill`, a `border`-wide edge in `edge`, corner radius `r` (pixels of a 9-slice).</summary>
        static Texture2D Round(Color fill, Color edge, int r, int border)
        {
            int n = r * 2 + 2;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave };
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float cx = Mathf.Clamp(x + 0.5f, r, n - r), cy = Mathf.Clamp(y + 0.5f, r, n - r);
                    float d = r - Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(cx, cy));
                    float a = Mathf.Clamp01(d + 0.5f);
                    Color c = d < border ? Color.Lerp(fill, edge, Mathf.Clamp01(border - d + 0.5f)) : fill;
                    c.a *= a;
                    t.SetPixel(x, y, c);
                }
            t.Apply();
            made.Add(t);
            return t;
        }

        // ------------------------------------------------------------------ drawing

        static bool Repaint => Event.current.type == EventType.Repaint;
        static bool Hover(Rect r) => GUI.enabled && r.Contains(Event.current.mousePosition);
        static bool Click(Rect r) => GUI.Button(r, GUIContent.none, GUIStyle.none);
        static void Draw(Rect r, GUIStyle st) { if (Repaint) st.Draw(r, false, false, false, false); }
        static Rect Inset(Rect r, float d) => new(r.x + d, r.y + d, r.width - 2f * d, r.height - 2f * d);

        public static void Fill(Rect r, Color c)
        {
            if (!Repaint) return;
            var o = GUI.color; GUI.color = c; GUI.DrawTexture(r, Texture2D.whiteTexture); GUI.color = o;
        }

        /// <summary>Text in a style, in a given colour (the style keeps its own).</summary>
        public static void Text(Rect r, string t, GUIStyle st, Color c)
        {
            var o = st.normal.textColor; st.normal.textColor = Tc(c); GUI.Label(r, t, st); st.normal.textColor = o;
        }

        public static float Width(string t, GUIStyle st) => st.CalcSize(new GUIContent(t)).x;

        /// <summary>A round dot (online lights).</summary>
        public static void Dot(Rect r, Color c)
        {
            if (!Repaint) return;
            var o = GUI.color; GUI.color = c; GUI.DrawTexture(r, circle, ScaleMode.StretchToFill, true); GUI.color = o;
        }

        /// <summary>A screen-wide dark backing, `a` opaque.</summary>
        public static void Dim(float a) => Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(20 / 255f, 14 / 255f, 10 / 255f, a));

        /// <summary>The main menu's backing: dark down the left, clear over the middle and right.</summary>
        public static void RailGradient()
        {
            if (Repaint) GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), gradient, ScaleMode.StretchToFill, true);
        }

        /// <summary>An espresso panel the scene shows through; `edge`: with a slightly firmer border.</summary>
        public static void Panel(Rect r, bool edge = false) => Draw(r, edge ? panelEdge : panel);

        /// <summary>A card (a saved world, a status banner); lighter with an amber hairline when hovered.</summary>
        public static void Card(Rect r, bool hot) => Draw(r, hot ? cardHover : card);
        public static bool IsHover(Rect r) => Hover(r);

        /// <summary>A hairline across.</summary>
        public static void HairLine(float x, float y, float w) => Fill(new Rect(x, y, w, 1f), Hair);
        public static void HairDown(float x, float y, float h) => Fill(new Rect(x, y, 1f, h), Hair);

        /// <summary>The green button: the one main action of a screen. Lifts a little when hovered.</summary>
        public static bool Primary(Rect r, string text, GUIStyle font = null)
        {
            bool hot = Hover(r);
            var d = hot ? new Rect(r.x, r.y - Px(2), r.width, r.height) : r;
            if (Repaint)
            {
                var o = GUI.color;
                if (!GUI.enabled) GUI.color = new Color(1f, 1f, 1f, 0.35f);
                if (hot) Draw(new Rect(d.x - 2f, d.y + Px(3), d.width + 4f, d.height + 2f), shadow);
                Draw(d, hot ? greenHover : green);
                GUI.color = o;
            }
            Text(d, text, font ?? Button, TextCol);
            return Click(r);
        }

        public static bool PrimaryLayout(string text, float h, GUIStyle font = null)
            => Primary(GUILayoutUtility.GetRect(10f, h, GUILayout.ExpandWidth(true)), text, font);

        /// <summary>A plain button: espresso-brown, an amber hairline when hovered.</summary>
        public static bool Neutral(Rect r, string text, GUIStyle font = null)
        {
            bool hot = Hover(r);
            var o = GUI.color;
            if (!GUI.enabled) GUI.color = new Color(1f, 1f, 1f, 0.45f);
            Draw(r, hot ? raisedHover : raised);
            GUI.color = o;
            Text(r, text, font ?? ButtonSmall, TextCol);
            return Click(r);
        }

        public static bool NeutralLayout(string text, float h, params GUILayoutOption[] opts)
        {
            // (as wide as there's room for, unless given a width)
            var o = new GUILayoutOption[opts.Length + 2]; o[0] = GUILayout.ExpandWidth(true); opts.CopyTo(o, 1); o[opts.Length + 1] = GUILayout.Height(h);
            return Neutral(GUILayoutUtility.GetRect(new GUIContent(text), ButtonSmall, o), text);
        }

        /// <summary>A small green button (Load / Host on a saved world's card).</summary>
        public static bool SmallGreen(Rect r, string text)
        {
            bool hot = Hover(r);
            var o = GUI.color;
            if (!GUI.enabled) GUI.color = new Color(1f, 1f, 1f, 0.35f);
            Draw(r, hot ? greenHover : green);
            GUI.color = o;
            Text(r, text, ButtonSmall, TextCol);
            return Click(r);
        }

        /// <summary>A key binding's button, drawn as a keycap; `waiting`: lit amber (press the new key).</summary>
        public static bool Keycap(Rect r, string text, bool waiting)
        {
            bool hot = Hover(r);
            Draw(r, waiting ? segOn : hot ? raisedHover : keycap);
            Text(r, text, Key, waiting ? AmberBright : TextCol);
            return Click(r);
        }

        /// <summary>A plain button that turns danger-red when hovered (Delete).</summary>
        public static bool DangerOnHover(Rect r, string text)
        {
            bool hot = Hover(r);
            Draw(r, hot ? danger : raised);
            Text(r, text, ButtonSmall, hot ? Color.white : Sand);
            return Click(r);
        }

        /// <summary>A red button (confirming a deletion).</summary>
        public static bool DangerSolid(Rect r, string text)
        {
            Draw(r, Hover(r) ? dangerHover : danger);
            Text(r, text, ButtonSmall, Color.white);
            return Click(r);
        }

        /// <summary>A slim round-ended button (Invite, Join, Host on a card).</summary>
        public static bool Pill(Rect r, string text, bool greenPill = false)
        {
            bool hot = Hover(r);
            var o = GUI.color;
            if (!GUI.enabled) GUI.color = new Color(1f, 1f, 1f, 0.4f);
            Draw(r, greenPill ? (hot ? pillGreenHover : pillGreen) : (hot ? pillRaisedHover : pillRaised));
            GUI.color = o;
            Text(r, text, ButtonSmall, TextCol);
            return Click(r);
        }

        /// <summary>A row of the main menu's rail: no frame; a brown fill and an amber bar down its left when hovered.</summary>
        public static bool RailRow(Rect r, string text, string badge = null)
        {
            bool hot = Hover(r);
            if (hot) { Fill(r, Raised); Fill(new Rect(r.x, r.y, Px(3), r.height), Amber); }
            var tr = new Rect(r.x + Px(22), r.y, r.width - Px(22), r.height);
            Text(tr, text, Rail, hot ? TextCol : new Color(TextCol.r, TextCol.g, TextCol.b, 0.86f));
            if (badge != null)
            {
                float bw = Width(badge, Badge) + Px(14);
                var br = new Rect(tr.x + Width(text, Rail) + Px(12), r.center.y - Px(9), bw, Px(18));
                Draw(br, pillAmber);
                GUI.Label(br, badge, Badge);
            }
            return Click(r);
        }

        /// <summary>A keycap ([ESC]) and what it does, in sand. Returns its size.</summary>
        public static Vector2 KeyHintSize(string key, string label)
            => new(Mathf.Max(Px(26), Width(key, Key) + Px(14)) + (label != null ? Px(10) + Width(label.ToUpperInvariant(), Caps) + Px(2) : 0f), Px(24));

        /// <summary>A keycap hint drawn at `r` (size from <see cref="KeyHintSize"/>); `clickable`: it's also a button.</summary>
        public static bool KeyHint(Rect r, string key, string label, bool clickable)
        {
            bool hot = clickable && Hover(r);
            float kw = Mathf.Max(Px(26), Width(key, Key) + Px(14));
            var kr = new Rect(r.x, r.center.y - Px(12), kw, Px(24));
            Draw(kr, hot ? raisedHover : keycap);
            GUI.Label(kr, key, Key);
            if (label != null) Text(new Rect(kr.xMax + Px(10), r.y, r.width - kw - Px(10), r.height), label.ToUpperInvariant(), Caps, hot ? TextCol : Sand);
            return clickable && Click(r);
        }

        /// <summary>A close cross (✕), drawn with two lines (no font needed).</summary>
        public static bool CloseX(Rect r)
        {
            bool hot = Hover(r);
            if (hot) Draw(r, raisedHover);
            if (Repaint)
            {
                var c = r.center; float l = r.width * 0.42f;
                var m = GUI.matrix;
                var col = hot ? TextCol : Sand;
                GUIUtility.RotateAroundPivot(45f, c); Fill(new Rect(c.x - l / 2f, c.y - 1f, l, 2f), col); GUI.matrix = m;
                GUIUtility.RotateAroundPivot(-45f, c); Fill(new Rect(c.x - l / 2f, c.y - 1f, l, 2f), col); GUI.matrix = m;
            }
            return Click(r);
        }

        /// <summary>Height of a screen's header bar.</summary>
        public static float HeaderH => Px(78);

        /// <summary>A screen's header bar: its title, a badge beside it, and ✕ / [ESC] `backLabel` on the right (just ✕ when
        /// that's null). True: back.</summary>
        public static bool Header(Rect p, string title, string badge, string backLabel = "Back")
        {
            float h = HeaderH, pad = Px(30);
            var tr = new Rect(p.x + pad, p.y, p.width - 2f * pad, h);
            GUI.Label(tr, title, Heading);
            if (badge != null)
            {
                float bw = Width(badge, CapsCenter) + Px(22);
                var br = new Rect(tr.x + Width(title, Heading) + Px(16), p.y + h / 2f - Px(12), bw, Px(24));
                Draw(br, pillOutline);
                GUI.Label(br, badge, CapsCenter);
            }
            var xr = new Rect(p.xMax - pad - Px(34) + Px(8), p.y + h / 2f - Px(17), Px(34), Px(34));
            bool back = CloseX(xr);
            if (backLabel != null)
            {
                var ks = KeyHintSize("ESC", backLabel);
                back |= KeyHint(new Rect(xr.x - Px(16) - ks.x, p.y + h / 2f - ks.y / 2f, ks.x, ks.y), "ESC", backLabel, true);
            }
            HairLine(p.x + 1f, p.y + h, p.width - 2f);
            return back;
        }

        /// <summary>Uppercase tabs over a hairline, the chosen one underlined in amber.</summary>
        public static int Tabs(Rect r, int sel, string[] names)
        {
            HairLine(r.x, r.yMax - 1f, r.width);
            float x = r.x, pad = Px(16);
            for (int i = 0; i < names.Length; i++)
            {
                string n = names[i].ToUpperInvariant();
                float w = Width(n, Tab) + 2f * pad;
                var tr = new Rect(x, r.y, w, r.height);
                bool hot = Hover(tr);
                Text(tr, n, Tab, i == sel || hot ? TextCol : Sand);
                if (i == sel) Fill(new Rect(tr.x + pad, r.yMax - Px(2), w - 2f * pad, Px(2)), Amber);
                if (Click(tr)) sel = i;
                x += w;
            }
            return sel;
        }

        /// <summary>A title in two colours ("DOWN AND " off-white, "DIRTY" amber), drawn as two labels (rich text colours come out wrong).</summary>
        public static void TwoTone(Rect r, string a, string b, GUIStyle st, Color ca, Color cb)
        {
            Text(r, a, st, ca);
            float w = Width(a, st);
            Text(new Rect(r.x + w, r.y, r.width - w, r.height), b, st, cb);
        }

        /// <summary>A section title: amber uppercase with a hairline under it.</summary>
        public static void SectionTitle(string title, bool first = false)
        {
            GUILayout.Space(first ? Px(2) : Px(20));
            var r = GUILayoutUtility.GetRect(10f, Px(26), GUILayout.ExpandWidth(true));
            GUI.Label(new Rect(r.x + Px(10), r.y, r.width - Px(10), r.height), title.ToUpperInvariant(), Section);
            HairLine(r.x, r.yMax, r.width);
            GUILayout.Space(Px(4));
        }

        /// <summary>A sand caps label (over a column's list).</summary>
        public static void CapsLabel(string text)
        {
            var r = GUILayoutUtility.GetRect(10f, Px(22), GUILayout.ExpandWidth(true));
            GUI.Label(r, text.ToUpperInvariant(), Caps);
        }

        public static void HintLabel(string text) => GUILayout.Label(text, Hint);

        static Rect Row(float h)
        {
            var r = GUILayoutUtility.GetRect(10f, Px(h), GUILayout.ExpandWidth(true));
            if (Hover(r)) Fill(r, RowHover);
            return r;
        }

        static Rect RowLabel(Rect r, string label, float frac)
        {
            var lr = new Rect(r.x + Px(10), r.y, r.width * frac - Px(10), r.height);
            GUI.Label(lr, label, Label);
            return lr;
        }

        /// <summary>A setting that's on or off: the row, with a pill switch on the right (amber on). Click anywhere on it.</summary>
        public static bool ToggleRow(string label, bool value)
        {
            var r = Row(38f);
            float sw = Px(42), sh = Px(22);
            GUI.Label(new Rect(r.x + Px(10), r.y, r.width - sw - Px(32), r.height), label, Label);
            var sr = new Rect(r.xMax - sw - Px(10), r.center.y - sh / 2f, sw, sh);
            Draw(sr, value ? switchOn : switchOff);
            float k = sh - Px(6);
            Dot(new Rect(value ? sr.xMax - Px(3) - k : sr.x + Px(3), sr.y + Px(3), k, k), value ? Hex(0x1E1610) : Sand);
            if (Click(r)) value = !value;
            return value;
        }

        /// <summary>A slider row: the label, a slim amber track and a right-aligned readout in tabular figures.</summary>
        public static float SliderRow(string label, float value, float min, float max, string format)
        {
            var r = Row(40f);
            RowLabel(r, label, 0.42f);
            float readW = Px(84), th = Px(16);
            float tx = r.x + r.width * 0.42f + Px(8), tw = r.xMax - Px(10) - readW - Px(14) - tx;
            float t = Mathf.InverseLerp(min, max, value);
            float cy = Mathf.Round(r.center.y);
            Fill(new Rect(tx, cy - Px(2), tw, Px(4)), Track);
            Fill(new Rect(tx, cy - Px(2), th / 2f + t * (tw - th), Px(4)), Amber);
            float v = GUI.HorizontalSlider(new Rect(tx, cy - th / 2f, tw, th), value, min, max, sliderNone, thumb);
            GUI.Label(new Rect(r.xMax - Px(10) - readW, r.y, readW, r.height), string.Format(format, v), MonoRight);
            return v;
        }

        /// <summary>A clean segmented choice: the chosen segment lit with an amber hairline.</summary>
        public static int Segmented(Rect r, int sel, string[] options)
        {
            Draw(r, segBg);
            float w = r.width / Mathf.Max(1, options.Length);
            for (int i = 0; i < options.Length; i++)
            {
                var sr = new Rect(r.x + i * w, r.y, w, r.height);
                bool hot = Hover(sr);
                var ir = Inset(sr, Px(3));
                if (i == sel) Draw(ir, segOn);
                else if (hot) Draw(ir, segHover);
                // (a long word in a narrow segment: the smaller letters)
                var st = Width(options[i], ButtonSmall) > ir.width - Px(6) ? Tight : ButtonSmall;
                Text(ir, options[i], st, i == sel || hot ? TextCol : Sand);
                if (Click(sr)) sel = i;
            }
            return sel;
        }

        public static int SegmentedLayout(int sel, string[] options, float h)
            => Segmented(GUILayoutUtility.GetRect(10f, Px(h), GUILayout.ExpandWidth(true)), sel, options);

        /// <summary>A row: the label, then a segmented choice on the right.</summary>
        public static int SegmentedRow(string label, int sel, string[] options)
        {
            var r = Row(44f);
            RowLabel(r, label, 0.36f);
            float x = r.x + r.width * 0.36f + Px(8);
            return Segmented(new Rect(x, r.center.y - Px(16), r.xMax - Px(10) - x, Px(32)), sel, options);
        }

        /// <summary>A row: the label, then ‹ value › on the right. Returns -1 / +1 when an arrow is clicked, else 0.</summary>
        public static int StepperRow(string label, string value)
        {
            var r = Row(44f);
            RowLabel(r, label, 0.42f);
            float bw = Px(34), x = r.x + r.width * 0.42f + Px(8), right = r.xMax - Px(10);
            int step = 0;
            if (Neutral(new Rect(x, r.center.y - Px(15), bw, Px(30)), "<")) step = -1;
            if (Neutral(new Rect(right - bw, r.center.y - Px(15), bw, Px(30)), ">")) step = 1;
            var o = MonoRight.alignment; MonoRight.alignment = TextAnchor.MiddleCenter;
            GUI.Label(new Rect(x + bw, r.y, right - bw - x - bw, r.height), value, MonoRight);
            MonoRight.alignment = o;
            return step;
        }

        /// <summary>A row: some words, then a plain button on the right. True when it's clicked.</summary>
        public static bool ButtonRow(string label, string button, GUIStyle labelStyle = null)
        {
            var r = Row(44f);
            float bw = Mathf.Max(Px(120), Width(button, ButtonSmall) + Px(32));
            GUI.Label(new Rect(r.x + Px(10), r.y, r.width - bw - Px(32), r.height), label, labelStyle ?? Label);
            return Neutral(new Rect(r.xMax - Px(10) - bw, r.center.y - Px(15), bw, Px(30)), button);
        }

        /// <summary>A banner: a light, a caps title and a line under it (Steam's status).</summary>
        public static void Banner(bool ok, string title, string line)
        {
            float h = Px(line != null ? 74f : 52f);
            var r = GUILayoutUtility.GetRect(10f, h, GUILayout.ExpandWidth(true));
            Card(r, false);
            var c = ok ? EmeraldHover : DangerText;
            Fill(new Rect(r.x, r.y + Px(6), Px(3), r.height - Px(12)), c);
            float d = Px(10);
            Dot(new Rect(r.x + Px(18), r.y + Px(22) - d / 2f, d, d), c);
            Text(new Rect(r.x + Px(36), r.y + Px(10), r.width - Px(46), Px(24)), title.ToUpperInvariant(), Caps, TextCol);
            if (line != null)
            {
                var o = Hint.padding; Hint.padding = new RectOffset(0, 0, 0, 0);
                GUI.Label(new Rect(r.x + Px(36), r.y + Px(34), r.width - Px(46), r.height - Px(38)), line, Hint);
                Hint.padding = o;
            }
        }
    }
}
