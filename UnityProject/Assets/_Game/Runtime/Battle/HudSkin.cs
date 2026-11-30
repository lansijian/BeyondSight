// The interface's look, taken from REF02, REF03, REF04 and REF05: dark teal glass in thin bronze frames,
// jade-white text, gold numbers, cyan for rift energy. Until 2026-11-25 the HUD was Unity's default box and
// buttons with bare text on them, the one part of the frame that still looked like a tool.
//
// Everything is IMGUI, laid out from the screen edges in a 1600 x 900 reference frame and scaled by the screen
// height, so it holds at other sizes. Colours are written as they should look (sRGB); IMGUI takes linear values
// in a Linear project, so each is converted once, here.
using System.Collections.Generic;
using UnityEngine;

namespace BeyondSight.Battle
{
    public static class HudSkin
    {
        public const float RefHeight = 900f;

        /// <summary>Reference pixels to screen pixels.</summary>
        public static float S => Mathf.Clamp(Screen.height / RefHeight, 0.6f, 1.8f);

        public static Color Srgb(float r, float g, float b, float a = 1f) { return new Color(r, g, b, a).linear; }

        /// <summary>
        /// How much of the interface's materials is drawn, for something that is coming in or going out: a card that
        /// rises into the choice panel, the banner of a card taken. 1 is all of it. Set it, draw, set it back to 1:
        /// every shape, picture and label of the skin and of HudDraw multiplies its colour's alpha by it.
        /// </summary>
        public static float Fade = 1f;
        public static Color Faded(Color c) => new Color(c.r, c.g, c.b, c.a * Fade);

        // The palette (2026-11-29, the Polish Phase): ink teal for whatever is laid on the picture, bronze for what
        // can be touched, warm gold for what matters (numbers, a selection), jade for the rift and for "go", ivory for
        // words. The glass is a shade bluer and lighter than the first version's near-black: the player called that
        // one "a tool panel", and the first drawings of this one (Q173, Q174: measured 26, 35, 41 in the 8-bit values
        // of the capture, where the colour given was 29, 61, 69) still came out black over the pale sky, so the teal
        // was raised twice on the same day, the second time by what was measured. The alpha here is what the silk's
        // own shading multiplies (HudTheme.Silk: 0.80 to 0.93).
        public static readonly Color Glass = Srgb(0.20f, 0.42f, 0.46f, 0.95f);
        public static readonly Color GlassDeep = Srgb(0.13f, 0.30f, 0.34f, 1f);
        public static readonly Color GlassLight = Srgb(0.29f, 0.52f, 0.55f, 0.96f);
        public static readonly Color JadeFill = Srgb(0.10f, 0.43f, 0.46f, 0.94f);
        public static readonly Color JadeFillHot = Srgb(0.15f, 0.55f, 0.57f, 0.96f);
        public static readonly Color Bronze = Srgb(0.66f, 0.47f, 0.23f);
        public static readonly Color Gold = Srgb(0.98f, 0.82f, 0.46f);
        public static readonly Color Ivory = Srgb(0.965f, 0.945f, 0.875f);
        public static readonly Color Ink = Ivory;
        public static readonly Color InkDim = Srgb(0.82f, 0.86f, 0.82f);
        public static readonly Color InkMuted = Srgb(0.62f, 0.70f, 0.68f);
        public static readonly Color Jade = Srgb(0.36f, 0.93f, 0.90f);
        public static readonly Color Amber = Srgb(1f, 0.74f, 0.30f);
        public static readonly Color Danger = Srgb(1f, 0.45f, 0.36f);
        public static readonly Color Good = Srgb(0.50f, 0.94f, 0.64f);
        /// <summary>The tint of the soft bands along the top and the bottom of the frame (HudTheme.Strip).</summary>
        public static readonly Color Band = Srgb(0.06f, 0.145f, 0.165f);

        // ---------------------------------------------------------------- textures

        const int Corner = 10;               // corner radius of the panel texture, in screen pixels at any size
        static Texture2D _round;
        static GUIStyle _shape;

        /// <summary>White, alpha only: a rounded square. The shape style's border is the corner, so it stretches nine-sliced.</summary>
        static Texture2D Round
        {
            get
            {
                if (_round != null) return _round;
                const int n = 32;
                float r = (float)Corner / n;
                _round = Make(n, n, (u, v) => Mathf.Clamp01(0.5f - Rounded(u, v, r) * n));
                _round.name = "HudRound";
                return _round;
            }
        }

        /// <summary>Signed distance to a rounded unit square, negative inside.</summary>
        static float Rounded(float u, float v, float r)
        {
            float cx = Mathf.Max(r - u, u - (1f - r), 0f), cy = Mathf.Max(r - v, v - (1f - r), 0f);
            return Mathf.Sqrt(cx * cx + cy * cy) - r;
        }

        static Texture2D Make(int w, int h, System.Func<float, float, float> alpha)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    // Three by three samples a pixel: enough to keep small icons smooth
                    float a = 0f;
                    for (int sy = 0; sy < 3; sy++)
                        for (int sx = 0; sx < 3; sx++)
                            a += alpha((x + (sx + 0.5f) / 3f) / w, (y + (sy + 0.5f) / 3f) / h);
                    px[y * w + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(Mathf.Clamp01(a / 9f) * 255f));
                }
            t.SetPixels32(px);
            t.Apply(false, false);
            return t;
        }

        /// <summary>
        /// A rounded plate filled with `fill`: a button's or a row's ground. Its plate carries a light top and a dark foot
        /// (HudTheme.Plate), so that it is not flat. A shape thinner than the plate's own corner (18 pixels: the plate's
        /// border is 14 and is not made smaller) is a flat rectangle instead: drawn nine-sliced, a 4-pixel bar came
        /// out about 14 pixels thick and stood over the line above it (Evidence/Q173_ui_idle).
        /// </summary>
        public static void Shape(Rect r, Color fill)
        {
            if (r.width < 18f || r.height < 18f) { HudDraw.Fill(r, fill); return; }
            if (_shape == null)
            {
                _shape = new GUIStyle { border = new RectOffset(14, 14, 14, 14), padding = new RectOffset(0, 0, 0, 0), overflow = new RectOffset(0, 0, 0, 0), contentOffset = Vector2.zero };
                _shape.normal.background = HudTheme.Plate;
                _shape.hover = _shape.active = _shape.focused = _shape.normal;
            }
            Color was = GUI.color;
            GUI.color = Faded(fill);
            GUI.Box(r, GUIContent.none, _shape);
            GUI.color = was;
        }

        /// <summary>
        /// A panel (2026-11-29): the silk tinted with `glass`, the bronze edge, the gold hairline and corner hooks
        /// (HudTheme). `frame` overrides the edge (gold for a selection), and the ornament is then at full strength.
        /// For a panel at least about 150 pixels a side: the hooks are 26 texture pixels and are drawn as they are, so
        /// on a label the size of a gate's name they covered the words (Q173); small things take a Token.
        /// </summary>
        public static void Panel(Rect r, Color glass, Color? frame = null)
        {
            Color edge = frame ?? Bronze;
            HudDraw.Fill(new Rect(r.x + 4f, r.y + 6f, r.width, r.height), Srgb(0f, 0f, 0f, 0.16f));
            HudTheme.NineSlice(HudTheme.Silk, HudTheme.SilkCorner, r, glass);
            HudTheme.NineSlice(HudTheme.Edge, HudTheme.SilkCorner, r, edge);
            HudTheme.NineSlice(HudTheme.Ornament, HudTheme.SilkCorner, r, new Color(Gold.r, Gold.g, Gold.b, frame.HasValue ? 1f : 0.85f));   // (the fade is in NineSlice)
        }

        /// <summary>
        /// A seal: the token in `fill` with its rim in `rim` (gold) - what a readout stands on. The token's rim is a
        /// rounded corner of 34 texture pixels: on anything under 68 pixels a side the corners overlap and their lines
        /// cross (Q174: a card's key came out as an orange block with an X through it, a gate's name as an oval in a
        /// black box, the readouts of the top bar as an eye in a bronze plate). Those take a Pill instead.
        /// </summary>
        public static void Token(Rect r, Color fill, Color? rim = null)
        {
            Color e = rim ?? Bronze;
            if (r.width < 68f * S || r.height < 68f * S) { Pill(r, fill, e); return; }
            HudTheme.NineSlice(HudTheme.Token, HudTheme.TokenCorner, r, fill);
            HudTheme.NineSlice(HudTheme.TokenEdge, HudTheme.TokenCorner, r, new Color(e.r, e.g, e.b, 0.95f));
        }

        const float RimPx = 1.5f;                   // how far a pill's rim stands out of its fill

        /// <summary>
        /// A pill: the rounded square (HudSkin.Round, its corner `Corner` pixels) in `fill`, with a rim of `rim` round
        /// it. For anything the seal is too big for. Thinner than twice its own corner (a bar) it is a flat rectangle.
        /// </summary>
        public static void Pill(Rect r, Color fill, Color? rim = null)
        {
            if (r.width < 2f * Corner + 2f || r.height < 2f * Corner + 2f) { HudDraw.Fill(r, fill); return; }
            if (rim.HasValue) Rounded(new Rect(r.x - RimPx, r.y - RimPx, r.width + 2f * RimPx, r.height + 2f * RimPx), rim.Value);
            Rounded(r, fill);
        }

        static GUIStyle _rounded;
        static void Rounded(Rect r, Color fill)
        {
            if (_rounded == null)
            {
                _rounded = new GUIStyle { border = new RectOffset(Corner, Corner, Corner, Corner), padding = new RectOffset(0, 0, 0, 0), overflow = new RectOffset(0, 0, 0, 0), contentOffset = Vector2.zero };
                _rounded.normal.background = Round;
                _rounded.hover = _rounded.active = _rounded.focused = _rounded.normal;
            }
            Color was = GUI.color;
            GUI.color = Faded(fill);
            GUI.Box(r, GUIContent.none, _rounded);
            GUI.color = was;
        }

        /// <summary>The soft band along the top of the frame (the title and the readouts stand on it), `height` tall.</summary>
        public static void TopBand(float height) => HudTheme.Stretch(HudTheme.Strip, new Rect(0f, 0f, Screen.width, height), Band);

        /// <summary>The same band upside down along the bottom of the frame.</summary>
        public static void BottomBand(float height)
        {
            Matrix4x4 saved = GUI.matrix;
            GUIUtility.RotateAroundPivot(180f, new Vector2(Screen.width * 0.5f, Screen.height - height * 0.5f));
            HudTheme.Stretch(HudTheme.Strip, new Rect(0f, Screen.height - height, Screen.width, height), Band);
            GUI.matrix = saved;
        }

        // ---------------------------------------------------------------- text

        static readonly Dictionary<int, GUIStyle> Texts = new Dictionary<int, GUIStyle>();

        // ---------------------------------------------------------------- characters of the dynamic font
        // The font is made from the operating system's font at run time (BattleController.EnsureStyles), so a glyph
        // is drawn into the font's texture the first time it is asked for, at each size separately. One first asked
        // for in the middle of a battle rebuilds the texture, and every label is laid out again: 4.5-7 ms a frame
        // for the two frames of every wave start, where the wave counter and the line under it change their digits
        // (Evidence/Phases01_Q79dev). So the moment a size first appears, every character the interface can show is
        // asked for at that size: the printable ASCII, and every character above it that the runtime sources contain
        // (HudCharset.cs, generated by Tools\py\hud_charset.py).
        public static bool FontPre = true;              // -bsFontPre 0: evidence only, the behaviour before
        public static int StyleCount => Texts.Count;    // sizes asked for so far
        public static string SizeList                   // for the notes of a measurement: "13n 16n 17b"
        {
            get
            {
                var keys = new List<int>(Texts.Keys);
                keys.Sort();
                var sb = new System.Text.StringBuilder();
                foreach (var k in keys) sb.Append(k / 8).Append(k % 8 == (int)FontStyle.Bold ? "b " : "n ");
                return sb.ToString().TrimEnd();
            }
        }
        public static readonly string Ascii = MakeAscii();     // the 95 printable characters, U+0020 to U+007E
        public static int Prepared;                     // sizes prepared so far

        static string MakeAscii()
        {
            var a = new char[95];
            for (int i = 0; i < a.Length; i++) a[i] = (char)(32 + i);
            return new string(a);
        }

        static readonly TextGenerator Warmer = new TextGenerator();

        // Every text size the interface asks for, in design pixels (times S at run time), so that all of them are
        // asked for when the font is made and none first appears in the middle of a battle. Asking for a size is
        // itself work (425 glyphs drawn), and it used to land on the frame a panel first opened with a size of its
        // own: 31-48 ms on the frame the result panel appeared (Evidence/Sync01_Q81: the one frame of that battle
        // that lost a refresh). Normal: 12 is the smallest text (captions, the rift panel's foot line); 12.5 is the
        // candidate mark and the next wave's line. (11 was the hint line's smallest size, BattleController.HintSizes,
        // until that line was taken out on 2026-11-27.) Bold: titles and numbers.
        // Normal: 11 is the smallest text (the captions on the seals of the top bar, since 2026-11-29); 12 captions and the
        // rift panel's foot line; 12.5 the candidate mark and the next wave's line.
        // Tests\EditMode\HudSkinSizeTests.cs reads the sources and fails when a size is used that is not listed here.
        public static readonly float[] PxNormal = { 11f, 12f, 12.5f, 13f, 13.5f, 14f, 15f, 16f };
        public static readonly float[] PxBold = { 12.5f, 13f, 15f, 16f, 17f, 21f, 28f, 30f };
        public static int SizeOf(float px) => Mathf.Max(9, Mathf.RoundToInt(px * S));
        public static float WarmMs;                     // how long asking for every size took
        // For the notes of a measurement: what each asking cost ("16n 2.3 ms"), and a size first asked for after the
        // first second, which is what WarmAll exists to prevent.
        public static readonly List<string> Costs = new List<string>();
        public static readonly List<string> LateSizes = new List<string>();
        static readonly HashSet<int> Asked = new HashSet<int>();

        public static void WarmAll(Font font)
        {
            if (!FontPre || font == null) return;
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            // Asking goes through Text, so that the style of every size exists from the start too: making one is a
            // small cost that would otherwise land on the first frame that shows a text of that size.
            foreach (float px in PxNormal) Text(font, px, Color.white, TextAnchor.MiddleLeft, FontStyle.Normal);
            foreach (float px in PxBold) Text(font, px, Color.white, TextAnchor.MiddleLeft, FontStyle.Bold);
            WarmMs = (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000f / System.Diagnostics.Stopwatch.Frequency;
        }

        public static void Prepare(Font font, int size, FontStyle style)
        {
            if (!FontPre || font == null) return;
            string all = Ascii + HudCharset.Source;
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            // Laying a text out is what makes a dynamic font draw its glyphs; the characters alone would only be noted.
            Warmer.Populate(all, new TextGenerationSettings
            {
                font = font, fontSize = size, fontStyle = style, color = Color.white,
                generationExtents = new Vector2(4096f, 4096f), pivot = Vector2.zero,
                richText = false, lineSpacing = 1f, alignByGeometry = false, scaleFactor = 1f, updateBounds = false,
                horizontalOverflow = HorizontalWrapMode.Overflow, verticalOverflow = VerticalWrapMode.Overflow, resizeTextForBestFit = false
            });
            long us = (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000000L / System.Diagnostics.Stopwatch.Frequency;
            Prepared++;
            int key = size * 8 + (int)style;
            string name = size + (style == FontStyle.Bold ? "b" : "n");
            if (!Asked.Add(key)) return;          // asked before: the glyphs are there, and it cost almost nothing
            if (Costs.Count < 60) Costs.Add(name + " " + (us / 100) / 10f + " ms");
            if (Time.time > 1f && LateSizes.Count < 40)      // a size WarmAll did not know about, and when it first appeared
                LateSizes.Add(name + "@" + Time.time.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " " + us + " us");
        }

        public static GUIStyle Text(Font font, float px, Color color, TextAnchor anchor = TextAnchor.MiddleLeft, FontStyle style = FontStyle.Normal)
        {
            int size = SizeOf(px);
            int key = size * 8 + (int)style;
            GUIStyle s;
            if (!Texts.TryGetValue(key, out s))
            {
                Texts[key] = s = new GUIStyle
                {
                    clipping = TextClipping.Overflow, wordWrap = false, richText = false,
                    padding = new RectOffset(0, 0, 0, 0), margin = new RectOffset(0, 0, 0, 0), border = new RectOffset(0, 0, 0, 0),
                    overflow = new RectOffset(0, 0, 0, 0), contentOffset = Vector2.zero
                };
                Prepare(font, size, style);
            }
            s.font = font;
            s.fontSize = size;
            s.alignment = anchor;
            s.normal.textColor = Faded(color);
            return s;
        }

        // The interface made about 5.7 kB of garbage a frame (Perf12_Q65dev with it, Perf13_Q65dev_nohud without:
        // 6,983 against 1,236 B). GUIContent objects are kept here and their text swapped, where a new one used to
        // be made for every label and every measurement, twice a frame and more (OnGUI runs for the layout event
        // and again for the repaint one). The strings themselves are still made anew at each call.
        static readonly GUIContent LabelContent = new GUIContent(), MeasureContent = new GUIContent();

        public static void Label(Rect r, string text, Font font, float px, Color color, TextAnchor anchor = TextAnchor.MiddleLeft, FontStyle style = FontStyle.Normal)
        {
            LabelContent.text = text;
            GUI.Label(r, LabelContent, Text(font, px, color, anchor, style));
        }

        public static Vector2 Size(string text, Font font, float px, FontStyle style = FontStyle.Normal)
        {
            MeasureContent.text = text;
            return Text(font, px, Color.white, TextAnchor.MiddleLeft, style).CalcSize(MeasureContent);
        }

        // ---------------------------------------------------------------- pictures

        static readonly Dictionary<string, Texture2D> Pictures = new Dictionary<string, Texture2D>();

        /// <summary>
        /// A tower's picture for its card (2026-11-26): the guard's own model, rendered once by
        /// Tools/blender/hud_thumbs.py into Resources/Sprites/Hud/TWR_&lt;guard id&gt;.png. Null when the file is
        /// missing; the card then has no picture and everything else stays where it is.
        /// </summary>
        public static Texture2D TowerPicture(string guardId)
        {
            if (guardId == null) return null;
            if (Pictures.TryGetValue(guardId, out var t)) return t;
            t = Resources.Load<Texture2D>("Sprites/Hud/TWR_" + guardId);
            Pictures[guardId] = t;
            return t;
        }

        /// <summary>
        /// A picture for an upgrade card's medallion (2026-11-28): a tower's own thumbnail, or the rift gate's or the
        /// core machine's (UPG_gate, UPG_core: Tools/blender/hud_thumbs_upg.py, rendered as the towers' are).
        /// Null when the file is missing; the medallion then shows the direction's character as before.
        /// </summary>
        public static Texture2D UpgradePicture(string key)
        {
            if (key == null) return null;
            string cache = "upg:" + key;
            if (Pictures.TryGetValue(cache, out var t)) return t;
            bool own = key == "gate" || key == "core";
            t = Resources.Load<Texture2D>("Sprites/Hud/" + (own ? "UPG_" : "TWR_") + key);
            Pictures[cache] = t;
            return t;
        }

        /// <summary>Draws a picture with its transparency. False when there is nothing to draw.</summary>
        public static bool Picture(Rect r, Texture2D t)
        {
            if (t == null) return false;
            Color was = GUI.color;
            GUI.color = new Color(was.r, was.g, was.b, was.a * Fade);
            GUI.DrawTexture(r, t, ScaleMode.StretchToFill, true);
            GUI.color = was;
            return true;
        }

        // ---------------------------------------------------------------- buttons

        static Rect _pressed;

        /// <summary>
        /// A glass button. `primary` is the one action the phase is about (jade fill, gold outline); `hint` is the
        /// key shown at its right end. A click is a press and a release inside the same button.
        /// </summary>
        public static bool Button(Rect r, string label, Font font, float px, bool primary = false, bool enabled = true, string hint = null)
        {
            var e = Event.current;
            bool over = enabled && r.Contains(e.mousePosition);
            Color edge = primary || over ? Gold : Bronze;
            Color fill = !enabled ? Srgb(0.05f, 0.10f, 0.12f, 0.74f)
                          : primary ? (over ? JadeFillHot : JadeFill)
                          : over ? GlassLight : Glass;
            Shape(r, edge);
            Shape(new Rect(r.x + 1.5f, r.y + 1.5f, r.width - 3f, r.height - 3f), fill);
            Color ink = enabled ? Ink : InkMuted;
            var inner = new Rect(r.x + 14f * S, r.y, r.width - 28f * S, r.height);
            Label(inner, label, font, px, ink, hint != null ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter);
            if (hint != null) Label(new Rect(r.xMax - 14f * S - 120f * S, r.y, 120f * S, r.height), hint, font, px - 2f, enabled ? InkDim : InkMuted, TextAnchor.MiddleRight);
            return enabled && Click(r);
        }

        /// <summary>
        /// A press and a release inside the same rectangle. Both events are used, so nothing behind reacts.
        /// Until 2026-11-27 the release was taken by the first control drawn, whichever was pressed: any control's
        /// Click cleared the stored press, so only the first clickable of the interface (the pause button) could be
        /// pressed with a mouse; the cards, the rift panel's rows and the buttons of the bottom right did not react
        /// (Evidence/Drag03_Q109: the script's clicks on them changed nothing, and only Enter and a drag placed).
        /// A release that clicks nothing ends its press at the end of the interface's pass (EndEvent).
        /// </summary>
        public static bool Click(Rect r)
        {
            var e = Event.current;
            if (e.button != 0) return false;
            if (e.type == EventType.MouseDown && r.Contains(e.mousePosition)) { _pressed = r; e.Use(); }
            else if (e.type == EventType.MouseUp && _pressed.width > 0f && Same(_pressed, r) && r.Contains(e.mousePosition))
            {
                _pressed = new Rect();
                e.Use();
                return true;
            }
            return false;
        }

        /// <summary>The end of the interface's pass for an event: a release that clicked nothing ends its press.</summary>
        public static void EndEvent()
        {
            if (Event.current.type == EventType.MouseUp) _pressed = new Rect();
        }

        static bool Same(Rect a, Rect b) =>
            Mathf.Abs(a.x - b.x) < 0.5f && Mathf.Abs(a.y - b.y) < 0.5f && Mathf.Abs(a.width - b.width) < 0.5f && Mathf.Abs(a.height - b.height) < 0.5f;

        /// <summary>
        /// Forgets the press Click has read: its release is something else, the end of a drag that began on the same
        /// control (BattleController.Drag.cs), and must not count as a click on it.
        /// </summary>
        public static void ForgetPress() => _pressed = new Rect();

        // ---------------------------------------------------------------- icons (drawn here: white, alpha only)

        public enum Icon { Core, Crystal, Rift, Wave, Pause, Play, Check, Diamond, Guard, Enemy, Gear }

        static readonly Dictionary<Icon, Texture2D> Icons = new Dictionary<Icon, Texture2D>();

        /// <summary>Half the width of a regular hexagon about the centre, in unit coordinates: inside when below 0.5.</summary>
        static float Hex(float u, float v)
        {
            float x = u - 0.5f, y = v - 0.5f;
            return Mathf.Max(Mathf.Abs(x), Mathf.Max(Mathf.Abs(x * 0.5f + y * 0.866f), Mathf.Abs(x * 0.5f - y * 0.866f)));
        }

        static float Segment(float u, float v, float ax, float ay, float bx, float by)
        {
            float px = u - ax, py = v - ay, dx = bx - ax, dy = by - ay;
            float t = Mathf.Clamp01((px * dx + py * dy) / (dx * dx + dy * dy));
            return Mathf.Sqrt((px - dx * t) * (px - dx * t) + (py - dy * t) * (py - dy * t));
        }

        /// <summary>A gear: inside its teeth (which stand out where the cosine of eight lobes is high) and outside its hole.</summary>
        static bool GearShape(float u, float v)
        {
            float x = u - 0.5f, y = v - 0.5f, d = Mathf.Sqrt(x * x + y * y);
            float lobe = Mathf.Cos(8f * Mathf.Atan2(y, x));
            float teeth = 0.27f + 0.13f * Mathf.SmoothStep(0f, 0.8f, lobe);
            return d < teeth && d > 0.115f;
        }

        static Texture2D Get(Icon k)
        {
            Texture2D t;
            if (Icons.TryGetValue(k, out t)) return t;
            switch (k)
            {
                case Icon.Core:
                    t = Make(32, 32, (u, v) => Hex(u, v) < 0.46f && Hex(u, v) > 0.27f ? 1f : 0f);
                    break;
                case Icon.Crystal:
                    t = Make(32, 32, (u, v) => Mathf.Abs(u - 0.5f) / 0.33f + Mathf.Abs(v - 0.5f) / 0.47f < 1f ? 1f : 0f);
                    break;
                case Icon.Rift:
                    t = Make(32, 32, (u, v) =>
                    {
                        float d = Mathf.Sqrt((u - 0.5f) * (u - 0.5f) + (v - 0.5f) * (v - 0.5f));
                        float ang = Mathf.Atan2(v - 0.5f, u - 0.5f) * Mathf.Rad2Deg;   // 0 at the right, against the clock
                        bool gap = ang > 52f && ang < 78f;                           // the mouth of the ring, top right
                        return (d < 0.09f) || (d > 0.29f && d < 0.47f && !gap) ? 1f : 0f;
                    });
                    break;
                case Icon.Wave:
                    t = Make(32, 32, (u, v) => Mathf.Min(Mathf.Abs(v - (0.64f - 1.1f * Mathf.Abs(u - 0.5f))), Mathf.Abs(v - (0.34f - 1.1f * Mathf.Abs(u - 0.5f)))) < 0.075f ? 1f : 0f);
                    break;
                case Icon.Pause:
                    t = Make(32, 32, (u, v) => (((u > 0.26f && u < 0.42f) || (u > 0.58f && u < 0.74f)) && v > 0.2f && v < 0.8f) ? 1f : 0f);
                    break;
                case Icon.Play:
                    t = Make(32, 32, (u, v) => u > 0.3f && Mathf.Abs(v - 0.5f) < (0.82f - u) * 0.78f ? 1f : 0f);
                    break;
                case Icon.Check:
                    t = Make(32, 32, (u, v) => Mathf.Min(Segment(u, v, 0.20f, 0.52f, 0.43f, 0.28f), Segment(u, v, 0.43f, 0.28f, 0.82f, 0.74f)) < 0.065f ? 1f : 0f);
                    break;
                case Icon.Diamond:
                    t = Make(32, 32, (u, v) => Mathf.Abs(u - 0.5f) + Mathf.Abs(v - 0.5f) < 0.32f ? 1f : 0f);
                    break;
                case Icon.Guard:   // a tower: plinth, drum, pointed roof
                    t = Make(32, 32, (u, v) => (v > 0.10f && v < 0.24f && u > 0.18f && u < 0.82f) || (v > 0.24f && v < 0.62f && u > 0.33f && u < 0.67f)
                                                               || (v > 0.62f && v < 0.90f && Mathf.Abs(u - 0.5f) < (0.90f - v) * 0.95f) ? 1f : 0f);
                    break;
                case Icon.Gear:    // the settings (2026-11-29): a ring of eight teeth round a hole
                    t = Make(32, 32, (u, v) => GearShape(u, v) ? 1f : 0f);
                    break;
                default:           // Icon.Enemy: a low wedge with a notch, the crawler's silhouette
                    t = Make(32, 32, (u, v) => (v > 0.14f && v < 0.26f && u > 0.14f && u < 0.86f) || (v > 0.26f && v < 0.70f && Mathf.Abs(u - 0.5f) < (0.70f - v) * 0.52f && Mathf.Abs(u - 0.62f) > (v - 0.26f) * 0.16f) ? 1f : 0f);
                    break;
            }
            t.name = "HudIcon" + k;
            Icons[k] = t;
            return t;
        }

        public static void Draw(Icon k, Rect r, Color c)
        {
            Color was = GUI.color;
            GUI.color = Faded(c);
            GUI.DrawTexture(r, Get(k), ScaleMode.StretchToFill, true);
            GUI.color = was;
        }

        /// <summary>Small gold diamonds on a panel's four corners, as on the reference's frames.</summary>
        public static void CornerMarks(Rect r, float size)
        {
            Draw(Icon.Diamond, new Rect(r.x - size * 0.5f, r.y - size * 0.5f, size, size), Gold);
            Draw(Icon.Diamond, new Rect(r.xMax - size * 0.5f, r.y - size * 0.5f, size, size), Gold);
            Draw(Icon.Diamond, new Rect(r.x - size * 0.5f, r.yMax - size * 0.5f, size, size), Gold);
            Draw(Icon.Diamond, new Rect(r.xMax - size * 0.5f, r.yMax - size * 0.5f, size, size), Gold);
        }
    }
}
