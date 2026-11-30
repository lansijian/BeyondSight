// IMGUI helpers for text that sits directly on the 3D scene. The default lighting blows the ground and the
// platforms to near-white (58% clipped pixels in Evidence/Battle01/battle.png), where the old light-on-light
// rift hint and node labels disappeared. Labels drawn with these helpers carry a dark plate and an outline, so
// they read on a white scene and on a correctly exposed one.
using UnityEngine;

namespace BeyondSight.Battle
{
    public static class HudDraw
    {
        /// <summary>Flat translucent rectangle (a plate behind text, a panel body, a card).</summary>
        public static void Fill(Rect r, Color c)
        {
            GUI.color = new Color(c.r, c.g, c.b, c.a * HudSkin.Fade);   // a thing that is coming in is drawn fainter (HudSkin.Fade)
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        /// <summary>Thin rectangular outline, four 1-pixel textures wide `width`.</summary>
        public static void Frame(Rect r, Color c, float width)
        {
            Fill(new Rect(r.x, r.y, r.width, width), c);
            Fill(new Rect(r.x, r.yMax - width, r.width, width), c);
            Fill(new Rect(r.x, r.y + width, width, r.height - 2f * width), c);
            Fill(new Rect(r.xMax - width, r.y + width, width, r.height - 2f * width), c);
        }

        /// <summary>A straight line between two screen points: the white texture rotated about its start point.
        /// No shader or material is involved.</summary>
        public static void ScreenLine(Vector2 a, Vector2 b, float width, Color c)
        {
            Vector2 d = b - a;
            if (d.sqrMagnitude < 1f) return;
            Matrix4x4 saved = GUI.matrix;
            GUIUtility.RotateAroundPivot(Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg, a);
            GUI.color = new Color(c.r, c.g, c.b, c.a * HudSkin.Fade);
            GUI.DrawTexture(new Rect(a.x, a.y - width * 0.5f, d.magnitude, width), Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.matrix = saved;
        }

        // Kept and reused (HudSkin.Label says why): a new GUIContent was made for every plate, twice a frame.
        static readonly GUIContent PlateContent = new GUIContent();

        /// <summary>A plate behind a label, padded by `pad` on every side and sized to the label's text.</summary>
        public static Rect Plate(string text, GUIStyle style, Vector2 at, float pad, float alpha)
        {
            PlateContent.text = text;
            Vector2 size = style.CalcSize(PlateContent);
            var r = new Rect(at.x, at.y, size.x + 2f * pad, size.y + 2f * pad * 0.6f);
            Fill(r, new Color(0f, 0f, 0f, alpha));
            GUI.Label(new Rect(at.x + pad, at.y + pad * 0.6f, size.x + 2f, size.y + 2f), PlateContent, style);
            return r;
        }
    }
}
