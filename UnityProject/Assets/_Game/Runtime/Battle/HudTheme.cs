// The interface's materials (2026-11-29, the Polish Phase): what the panels, strips, tokens and cards are made of.
//
// Until now a panel was a flat dark rectangle with three nested outlines (HudSkin.Panel as first written). The player
// called the interface "a tool panel". The reference frames (REF02-REF05) are made of dark teal silk with a bronze
// edge, a gold hairline and small gold hooks at the corners, ivory text and gold numbers; the top of the frame is a
// soft band that fades into the picture, not a plate.
//
// Everything here is drawn at run time into small textures (own work; no file, no licence) and used through IMGUI's
// nine-slice (GUIStyle.border): a texture's corners stay as drawn and its edges and middle stretch. Each texture is
// a shade in its alpha and a brightness in its RGB, so that GUI.color tints it: one silk for every panel, one edge,
// one ornament, one token.
using UnityEngine;

namespace BeyondSight.Battle
{
    public static class HudTheme
    {
        public const int SilkSize = 128, SilkCorner = 30;    // the silk's texture and the corner that does not stretch
        public const int TokenSize = 96, TokenCorner = 34;

        static Texture2D _silk, _edge, _ornament, _strip, _token, _tokenEdge, _plate, _glow;

        /// <summary>
        /// The body of a panel: alpha 0.80 along the top, deepening to 0.93 at the bottom (silk hangs heavier low), a
        /// soft lighter breath just under the top edge, fine horizontal threads (one every 3 pixels, 3 per cent), and
        /// a little less matter towards the left and right edges so that a wide panel is not a slab.
        /// </summary>
        public static Texture2D Silk => _silk ?? (_silk = Make(SilkSize, SilkSize, (u, v, n) =>
        {
            float a = Mathf.Lerp(0.80f, 0.93f, v);
            a += 0.07f * Mathf.Exp(-v * 14f) * (1f - v);                           // the breath under the top edge: lighter
            float side = Mathf.Min(u, 1f - u);
            a *= 0.90f + 0.10f * Mathf.Clamp01(side / 0.12f);                        // a shade lighter at the left and right edges
            float l = 1f - 0.035f * (0.5f + 0.5f * Mathf.Cos(v * n.y * 6.28318f / 3f))   // threads every 3 pixels
                        - 0.015f * (0.5f + 0.5f * Mathf.Sin((u * n.x + v * n.y * 0.7f) * 0.9f));
            return new Color(l, l, l, a);
        }));

        /// <summary>The bronze edge: a line of 2 pixels round a rounded square (radius 7), alpha 0.95, with a 1-pixel dark outside it.</summary>
        public static Texture2D Edge => _edge ?? (_edge = Alpha(SilkSize, SilkSize, (u, v, n) =>
        {
            float d = Rounded(u, v, 7f / n.x) * n.x;                                 // pixels outside the rounded square
            return d <= 0f && d > -2f ? 1f : d > 0f && d < 1f ? 0.45f : 0f;
        }));

        /// <summary>
        /// The gold ornament: a hairline 4 pixels inside the edge (alpha 0.7) and, at each corner, a hook - two nested
        /// L's of 18 and 11 pixels with a diamond at the elbow - the meander of a Chinese frame.
        /// </summary>
        public static Texture2D Ornament => _ornament ?? (_ornament = Alpha(SilkSize, SilkSize, (u, v, n) =>
        {
            float x = u * n.x, y = v * n.y, s = n.x;
            float ex = Mathf.Min(x, s - x), ey = Mathf.Min(y, s - y);              // distances to the nearer vertical / horizontal edge
            if (ex >= 26f || ey >= 26f)                                              // not in a corner's square: the hairline
            {
                float e = ey < ex ? ey : ex;                                         // the nearer edge
                float d = Mathf.Abs(e - 4.5f);
                return d < 0.6f ? 0.70f : d < 1.4f ? 0.28f : 0f;
            }
            // A corner's hook, in the corner's own coordinates (0 at the corner, growing inwards).
            float a = Hook(ex, ey, 7f, 18f, 1.4f), b = Hook(ex, ey, 11.5f, 10f, 1.1f);
            return Mathf.Max(Mathf.Max(a, b * 0.9f), Diamond(ex - 7f, ey - 7f, 3.2f));
        }));

        // An L of `len` pixels whose arms start `at` pixels from the corner, `thick` pixels thick.
        static float Hook(float cx, float cy, float at, float len, float thick)
        {
            float h = cy >= at - thick * 0.5f && cy <= at + thick * 0.5f && cx >= at - thick * 0.5f && cx <= at + len ? 1f : 0f;
            float v = cx >= at - thick * 0.5f && cx <= at + thick * 0.5f && cy >= at - thick * 0.5f && cy <= at + len ? 1f : 0f;
            return Mathf.Max(h, v);
        }

        static float Diamond(float x, float y, float r) => Mathf.Abs(x) + Mathf.Abs(y) <= r ? 1f : 0f;

        /// <summary>
        /// The soft band along an edge of the screen: full along the edge, fading to nothing over its height. For the
        /// top of the frame (the title and the readouts stand on it instead of on two black plates) and, turned
        /// upside down, for the bottom. `v` is 0 at the screen's edge.
        /// </summary>
        public static Texture2D Strip => _strip ?? (_strip = Make(4, 128, (u, v, n) =>
        {
            float a = v < 0.55f ? 0.84f - 0.06f * v : 0.84f - 0.06f * 0.55f - 0.78f * Mathf.SmoothStep(0f, 1f, (v - 0.55f) / 0.45f);
            return new Color(1f, 1f, 1f, Mathf.Clamp01(a));
        }));

        /// <summary>A token (a seal): a rounded square, bright along its top and dark along its bottom edge, for a readout.</summary>
        public static Texture2D Token => _token ?? (_token = Make(TokenSize, TokenSize, (u, v, n) =>
        {
            float d = Rounded(u, v, 26f / n.x) * n.x;                                 // pixels outside
            if (d > 0f) return new Color(1f, 1f, 1f, d < 1f ? 0.5f : 0f);
            float bevel = Mathf.Clamp01(-d / 5f);                                     // 0 at the rim, 1 five pixels in
            float l = 0.86f + 0.14f * bevel + 0.06f * Mathf.Exp(-v * 10f);
            return new Color(l, l, l, 0.90f);
        }));

        /// <summary>The token's rim: a line of 2 pixels in gold, and a hairline 4 pixels in.</summary>
        public static Texture2D TokenEdge => _tokenEdge ?? (_tokenEdge = Alpha(TokenSize, TokenSize, (u, v, n) =>
        {
            float d = Rounded(u, v, 26f / n.x) * n.x;
            if (d <= 0.5f && d > -2f) return 1f;
            if (d <= -5f && d > -6f) return 0.55f;
            return 0f;
        }));

        /// <summary>A button's plate: the rounded square with a top highlight and a darker foot.</summary>
        public static Texture2D Plate => _plate ?? (_plate = Make(64, 64, (u, v, n) =>
        {
            float d = Rounded(u, v, 11f / n.x) * n.x;
            if (d > 0f) return new Color(1f, 1f, 1f, 0f);
            float l = 1.10f - 0.22f * v + 0.10f * Mathf.Exp(-(-d) * 0.5f) * (1f - v * 2f);
            return new Color(l, l, l, 1f);
        }));

        /// <summary>A soft halo (for a selected thing): bright in the middle, nothing at the rim.</summary>
        public static Texture2D Glow => _glow ?? (_glow = Make(64, 64, (u, v, n) =>
        {
            float dx = u - 0.5f, dy = v - 0.5f, r = Mathf.Sqrt(dx * dx + dy * dy) * 2f;
            float a = Mathf.Clamp01(1f - r); a = a * a * (3f - 2f * a);
            return new Color(1f, 1f, 1f, a);
        }));

        /// <summary>Signed distance to a rounded unit square (radius in unit coordinates), in unit coordinates; negative inside.</summary>
        static float Rounded(float u, float v, float r)
        {
            float cx = Mathf.Max(r - u, u - (1f - r), 0f), cy = Mathf.Max(r - v, v - (1f - r), 0f);
            return Mathf.Sqrt(cx * cx + cy * cy) - r;
        }

        delegate Color Shade(float u, float v, Vector2 n);

        /// <summary>
        /// A texture of `shade` over the unit square, sampled 4 by 4 a pixel. `n` is the size in pixels, for lengths
        /// given in pixels. RGB is a brightness (white = untinted), alpha what shows.
        /// </summary>
        static Texture2D Make(int w, int h, Shade shade)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "HudTheme" + w + "x" + h };
            var px = new Color32[w * h];
            var n = new Vector2(w, h);
            const int S = 4;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    var c = new Color(0f, 0f, 0f, 0f);
                    for (int sy = 0; sy < S; sy++)
                        for (int sx = 0; sx < S; sx++)
                            c += shade((x + (sx + 0.5f) / S) / w, (y + (sy + 0.5f) / S) / h, n);
                    c /= S * S;
                    px[y * w + x] = new Color32((byte)Mathf.Clamp(Mathf.RoundToInt(c.r * 255f), 0, 255), (byte)Mathf.Clamp(Mathf.RoundToInt(c.g * 255f), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt(c.b * 255f), 0, 255), (byte)Mathf.RoundToInt(Mathf.Clamp01(c.a) * 255f));
                }
            t.SetPixels32(px);
            t.Apply(false, false);
            return t;
        }

        /// <summary>A shade of alpha only (white where `a` is 1).</summary>
        static Texture2D Alpha(int w, int h, System.Func<float, float, Vector2, float> a) =>
            Make(w, h, (u, v, n) => new Color(1f, 1f, 1f, a(u, v, n)));

        // ---------------------------------------------------------------- the styles the textures are drawn with

        static GUIStyle _silkStyle, _edgeStyle, _ornamentStyle, _tokenStyle, _tokenEdgeStyle, _plateStyle, _glowStyle;

        static GUIStyle Nine(Texture2D t, int corner)
        {
            var s = new GUIStyle { border = new RectOffset(corner, corner, corner, corner), padding = new RectOffset(0, 0, 0, 0), overflow = new RectOffset(0, 0, 0, 0), contentOffset = Vector2.zero };
            s.normal.background = t; s.hover = s.active = s.focused = s.normal;
            return s;
        }

        /// <summary>Draws `t` nine-sliced into `r` (its corner does not stretch) in `color`.</summary>
        public static void NineSlice(Texture2D t, int corner, Rect r, Color color)
        {
            GUIStyle s = t == Silk ? (_silkStyle ?? (_silkStyle = Nine(t, corner)))
                    : t == Edge ? (_edgeStyle ?? (_edgeStyle = Nine(t, corner)))
                    : t == Ornament ? (_ornamentStyle ?? (_ornamentStyle = Nine(t, corner)))
                    : t == Token ? (_tokenStyle ?? (_tokenStyle = Nine(t, corner)))
                    : t == TokenEdge ? (_tokenEdgeStyle ?? (_tokenEdgeStyle = Nine(t, corner)))
                    : t == Plate ? (_plateStyle ?? (_plateStyle = Nine(t, corner)))
                    : t == Glow ? (_glowStyle ?? (_glowStyle = Nine(t, 2)))
                    : Nine(t, corner);
            Color was = GUI.color;
            GUI.color = new Color(color.r, color.g, color.b, color.a * HudSkin.Fade);   // what is coming in or going out is drawn fainter
            GUI.Box(r, GUIContent.none, s);
            GUI.color = was;
        }

        /// <summary>A picture stretched into `r` in `color` (no nine-slice): strips and halos.</summary>
        public static void Stretch(Texture2D t, Rect r, Color color)
        {
            Color was = GUI.color;
            GUI.color = new Color(color.r, color.g, color.b, color.a * HudSkin.Fade);
            GUI.DrawTexture(r, t, ScaleMode.StretchToFill, true);
            GUI.color = was;
        }
    }
}
