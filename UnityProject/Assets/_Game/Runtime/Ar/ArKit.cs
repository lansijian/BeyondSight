// The parts the spatial interface is built from (AR03, 2026-11-30): a panel that is a world-space canvas, a
// button hit by a ray, a bar, a text — and the game's own font.
//
// Units: a panel is laid out in centimetres (its canvas is scaled by 0.01, so one unit is one centimetre in
// the room whatever the battlefield's scale). x grows to the right, y upwards, from the panel's lower-left
// corner. Text sizes are centimetres too.
//
// No EventSystem and no GraphicRaycaster: every graphic ignores raycasts, and ArPanel.Hit decides what the
// hand's ray is on. Nothing here competes with the SDK's own input modules.
using System;
using System.Collections.Generic;
using BeyondSight.Battle;
using BeyondSight.Boot;
using TMPro;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.UI;

namespace BeyondSight.Ar
{
    public static class ArTheme
    {
        // 墨青 ink-teal, 古铜 bronze, 青玉 jade. No pure black: the panels are dark teal and let a little through.
        public static readonly Color Ink = new Color(0.035f, 0.16f, 0.18f, 0.92f);
        public static readonly Color InkLight = new Color(0.09f, 0.30f, 0.32f, 0.92f);
        public static readonly Color InkDeep = new Color(0.02f, 0.09f, 0.10f, 0.95f);
        public static readonly Color Bronze = new Color(0.80f, 0.56f, 0.28f, 1f);
        public static readonly Color BronzeDim = new Color(0.55f, 0.42f, 0.26f, 0.55f);
        public static readonly Color Jade = new Color(0.42f, 0.86f, 0.72f, 1f);
        public static readonly Color Gold = new Color(1f, 0.84f, 0.45f, 1f);
        public static readonly Color Paper = new Color(0.97f, 0.96f, 0.92f, 1f);
        public static readonly Color PaperDim = new Color(0.66f, 0.73f, 0.71f, 1f);
        public static readonly Color Danger = new Color(0.95f, 0.45f, 0.32f, 1f);
    }

    /// <summary>The one sprite the panels use: a rounded rectangle made here, so that no built-in resource is needed.</summary>
    public static class ArSprites
    {
        static Sprite _round;
        static readonly Dictionary<Texture2D, Sprite> _pictures = new Dictionary<Texture2D, Sprite>();

        public static Sprite Round()
        {
            if (_round != null) return _round;
            const int size = 48, radius = 14;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "ArRoundRect", hideFlags = HideFlags.HideAndDontSave };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Max(radius - x - 0.5f, x + 0.5f - (size - radius), 0f);
                    float dy = Mathf.Max(radius - y - 0.5f, y + 0.5f - (size - radius), 0f);
                    float distance = Mathf.Sqrt(dx * dx + dy * dy);
                    byte alpha = (byte)Mathf.RoundToInt(Mathf.Clamp01(radius - distance + 0.5f) * 255f);
                    pixels[y * size + x] = new Color32(255, 255, 255, alpha);
                }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            _round = Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(radius, radius, radius, radius));
            return _round;
        }

        public static Sprite Picture(Texture2D texture)
        {
            if (texture == null) return null;
            if (_pictures.TryGetValue(texture, out var sprite)) return sprite;
            sprite = Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height),
                new Vector2(0.5f, 0.5f), 100f);
            sprite.name = "ArTowerPicture_" + texture.name;
            _pictures[texture] = sprite;
            return sprite;
        }
    }

    public static class ArFills
    {
        /// <summary>
        /// How much of a fill (a bar, the hold on a button) is shown, 0 to 1: the fill is a plain image whose right
        /// anchor is moved. Not Image's Filled type: in the first screenshots of 2026-12-01 a Filled image with an
        /// amount of 0 drew its whole rectangle over the cards.
        /// </summary>
        public static void SetFill(Image fill, float fraction)
        {
            if (fill == null) return;
            RectTransform rt = fill.rectTransform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = new Vector2(Mathf.Clamp01(fraction), 1f);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }
    }

    /// <summary>The game's Chinese font as a TextMeshPro font that fills its atlas as characters are needed.</summary>
    public static class ArFont
    {
        static TMP_FontAsset _font;
        public static string MissingGlyphs { get; private set; } = "";

        public static TMP_FontAsset Get()
        {
            if (_font != null) return _font;
            Font source = Resources.Load<Font>("Fonts/BSGameSans");
            if (source != null)
            {
                try
                {
                    _font = TMP_FontAsset.CreateFontAsset(source, 48, 9, GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic, true);
                    // Every character the game's sources use is asked for now, so none is first drawn in a battle.
                    _font.TryAddCharacters(HudCharset.Source, out string missing);
                    MissingGlyphs = missing ?? "";
                    if (!string.IsNullOrEmpty(MissingGlyphs)) Debug.LogWarning("[AR] characters the font has no glyph for: " + MissingGlyphs);
                    Debug.Log("[AR] font " + source.name + " made; glyphs so far " + _font.characterTable.Count + (MissingGlyphs.Length > 0 ? "; missing " + MissingGlyphs : ""));
                }
                catch (Exception e)
                {
                    Debug.LogWarning("[AR] the game's font could not be made into a TextMeshPro font: " + e.Message);
                    _font = null;
                }
            }
            else Debug.LogWarning("[AR] Fonts/BSGameSans not found in Resources: TextMeshPro's default font is used (it has no Chinese)");
            if (_font == null) _font = TMP_Settings.defaultFontAsset;
            return _font;
        }

        /// <summary>True when every character of the text can be drawn (the characters are asked for, here and now).</summary>
        public static bool Has(string text)
        {
            TMP_FontAsset font = Get();
            if (font == null || string.IsNullOrEmpty(text)) return font != null;
            foreach (char c in text)
            {
                if (char.IsWhiteSpace(c)) continue;
                if (!font.HasCharacter(c, false, true)) return false;
            }
            return true;
        }
    }

    /// <summary>A button: an image, a label of one or two lines, a smaller line under it, a fill that shows the hold.</summary>
    public sealed class ArButton
    {
        public readonly ArPanel Panel;
        public readonly string Name;
        public bool Enabled = true;
        public bool Chosen;
        public bool Hovered { get; private set; }
        public Action Press;

        readonly Image _image;
        readonly Image _fill;
        readonly TMP_Text _label;
        readonly TMP_Text _sub;
        Color _base;

        internal ArButton(ArPanel panel, string name, Image image, Image fill, TMP_Text label, TMP_Text sub, Color colour)
        {
            Panel = panel; Name = name; _image = image; _fill = fill; _label = label; _sub = sub; _base = colour;
        }

        public GameObject GameObject => _image.gameObject;

        /// <summary>Shown or hidden: a hidden button can neither be seen nor hit.</summary>
        public bool Show
        {
            get => _image.gameObject.activeSelf;
            set => _image.gameObject.SetActive(value);
        }

        public RectTransform RectTransform => _image.rectTransform;

        public string Text => _label != null ? _label.text : "";

        public void SetText(string text)
        {
            if (_label != null && _label.text != text) _label.text = text ?? "";
        }

        public void Sub(string text)
        {
            if (_sub != null) { _sub.gameObject.SetActive(!string.IsNullOrEmpty(text)); if (_sub.text != text) _sub.text = text ?? ""; }
        }

        /// <summary>How far the hold towards a press has come, 0 to 1.</summary>
        public float Progress01 { get; private set; }

        public void Progress(float value)
        {
            Progress01 = value;
            if (_fill != null) ArFills.SetFill(_fill, value);
        }

        public void SetHover(bool hovered)
        {
            if (hovered == Hovered) return;
            Hovered = hovered;
        }

        /// <summary>The colours of this frame: disabled is dim, hovered is lit, chosen is jade, pressed fills.</summary>
        public void Paint()
        {
            Color c = _base;
            if (Chosen) c = Color.Lerp(_base, ArTheme.Jade, 0.45f);
            if (Hovered && Enabled) c = Color.Lerp(c, ArTheme.Gold, 0.55f);
            if (!Enabled) c = new Color(c.r * 0.55f, c.g * 0.55f, c.b * 0.55f, c.a * 0.55f);   // dark and faint: not to be taken for lit
            _image.color = c;
            float scale = Hovered && Enabled ? 1.05f : 1f;
            _image.rectTransform.localScale = new Vector3(scale, scale, 1f);
            if (_label != null) _label.color = Enabled ? ArTheme.Paper : ArTheme.PaperDim;
            if (_sub != null) _sub.color = Enabled ? ArTheme.Jade : ArTheme.PaperDim;
        }

        /// <summary>Where the button's centre stands in the room (tracking space).</summary>
        public Vector3 Centre(Transform root)
        {
            Vector3 world = RectTransform.position;
            return root != null ? root.InverseTransformPoint(world) : world;
        }

        public Vector2 Size => RectTransform.rect.size;
    }

    /// <summary>A panel: a world-space canvas under the rig placement, laid out in centimetres.</summary>
    public sealed class ArPanel
    {
        public readonly string Name;
        public readonly float Width, Height;
        readonly Canvas _canvas;
        readonly Image _back;
        readonly Sprite _round;
        readonly System.Collections.Generic.List<ArButton> _buttons = new System.Collections.Generic.List<ArButton>();
        bool _visible;

        public ArPanel(string name, Transform parent, float width, float height, Sprite round)
        {
            Name = name; Width = width; Height = height; _round = round != null ? round : ArSprites.Round();
            var go = new GameObject("ArPanel " + name);
            _canvas = go.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.WorldSpace;
            var rt = go.transform as RectTransform;
            rt.SetParent(parent, false);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(width, height);
            rt.localScale = Vector3.one * 0.01f;
            rt.localPosition = Vector3.zero;
            _back = null;
            // Hidden from the first frame, in the hierarchy too. (Until 2026-12-02 this was `Visible = false`, whose
            // setter returns early because the value is already false: a panel that had never been shown stayed active
            // in the hierarchy, at the origin — where the head was at the start. Nothing hit it — Hit asks _visible —
            // but it was there to be seen and drawn.)
            _canvas.gameObject.SetActive(false);
        }

        public Transform Transform => _canvas.transform;

        public bool Visible
        {
            get => _visible;
            set { if (value == _visible) return; _visible = value; _canvas.gameObject.SetActive(value); }
        }

        public void Camera(Camera camera) { _canvas.worldCamera = camera; }

        /// <summary>The panel's back: dark teal in a rounded frame. Call once, before anything is laid out on it.</summary>
        public void Back(Color colour)
        {
            var back = Box("back", 0f, 0f, Width, Height, colour);
            back.type = Image.Type.Sliced;
            back.sprite = _round;
            back.transform.SetAsFirstSibling();
        }

        // ---- layout: centimetres from the lower-left corner ----

        Vector2 Centre(float x, float y, float w, float h) => new Vector2(x + w * 0.5f - Width * 0.5f, y + h * 0.5f - Height * 0.5f);

        public Image Box(string name, float x, float y, float w, float h, Color colour)
        {
            var go = new GameObject(name);
            var image = go.AddComponent<Image>();
            var rt = image.rectTransform;
            rt.SetParent(_canvas.transform, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Centre(x, y, w, h);
            rt.sizeDelta = new Vector2(w, h);
            image.color = colour;
            image.raycastTarget = false;
            return image;
        }

        public void Line(float x, float y, float w, float h, Color colour) => Box("line", x, y, w, h, colour);

        public TMP_Text Text(string name, float x, float y, float w, float h, float size, Color colour, TextAlignmentOptions align)
        {
            var go = new GameObject(name);
            var text = go.AddComponent<TextMeshProUGUI>();
            var rt = text.rectTransform;
            rt.SetParent(_canvas.transform, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Centre(x, y, w, h);
            rt.sizeDelta = new Vector2(w, h);
            text.font = ArFont.Get();
            text.fontSize = size;
            text.color = colour;
            text.alignment = align;
            text.enableWordWrapping = true;
            text.raycastTarget = false;
            text.text = " ";
            return text;
        }

        /// <summary>A bar that shows a fraction: its dark bed and its light fill.</summary>
        public Image Bar(string name, float x, float y, float w, float h, Color colour)
        {
            Image bed = Box(name + "Bed", x, y, w, h, ArTheme.InkDeep);
            var fillGo = new GameObject(name);
            var fill = fillGo.AddComponent<Image>();
            var rt = fill.rectTransform;
            rt.SetParent(bed.rectTransform, false);
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero; rt.sizeDelta = Vector2.zero;
            fill.color = colour;
            fill.raycastTarget = false;
            ArFills.SetFill(fill, 0f);   // nothing shown until a value is set
            // The bar's bed and its fill are laid out by anchors; see SetFill.
            fill.rectTransform.anchorMax = new Vector2(1f, 1f);
            return fill;
        }

        public ArButton Button(string name, string label, float x, float y, float w, float h, Color colour, Action press)
        {
            Image image = Box(name, x, y, w, h, colour);
            image.type = Image.Type.Sliced;
            image.sprite = _round;
            Image fill = null;
            // The fill shows how far the hold has come: a gold band growing from the left over the button.
            var fillGo = new GameObject(name + "Fill");
            fill = fillGo.AddComponent<Image>();
            var frt = fill.rectTransform;
            frt.SetParent(image.rectTransform, false);
            frt.anchorMin = Vector2.zero; frt.anchorMax = Vector2.one; frt.pivot = new Vector2(0.5f, 0.5f);
            frt.anchoredPosition = Vector2.zero; frt.sizeDelta = Vector2.zero;
            fill.color = new Color(ArTheme.Gold.r, ArTheme.Gold.g, ArTheme.Gold.b, 0.55f);
            fill.raycastTarget = false;
            ArFills.SetFill(fill, 0f);   // nothing shown until a value is set
            TMP_Text text = Text(name + "Text", x + 0.2f, y, w - 0.4f, h, h < 1.6f ? 1.2f : 1.65f, ArTheme.Paper, TextAlignmentOptions.Center);
            text.transform.SetParent(image.rectTransform, true);
            text.text = label ?? "";
            var button = new ArButton(this, name, image, fill, text, null, colour) { Press = press };
            _buttons.Add(button);
            return button;
        }

        /// <summary>A guard card: its name and price in large type, what it does in a smaller line under them.</summary>
        public ArButton Card(string name, float x, string guardId)
        {
            const float w = 9.6f, h = 3.5f, y = 2.9f;
            Image image = Box(name, x, y, w, h, ArTheme.InkLight);
            image.type = Image.Type.Sliced; image.sprite = _round;
            Image fill;
            var fillGo = new GameObject(name + "Fill");
            fill = fillGo.AddComponent<Image>();
            var frt = fill.rectTransform;
            frt.SetParent(image.rectTransform, false);
            frt.anchorMin = Vector2.zero; frt.anchorMax = Vector2.one; frt.pivot = new Vector2(0.5f, 0.5f);
            frt.anchoredPosition = Vector2.zero; frt.sizeDelta = Vector2.zero;
            fill.color = new Color(ArTheme.Gold.r, ArTheme.Gold.g, ArTheme.Gold.b, 0.55f);
            fill.raycastTarget = false;
            ArFills.SetFill(fill, 0f);   // nothing shown until a value is set
            Image icon = Box(name + "Icon", x + 0.22f, y + 0.55f, 2.25f, 2.25f, Color.white);
            icon.sprite = ArSprites.Picture(HudSkin.TowerPicture(guardId));
            icon.transform.SetParent(image.rectTransform, true);
            icon.type = Image.Type.Simple;
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            TMP_Text title = Text(name + "Text", x + 2.55f, y + 1.72f, w - 2.75f, 1.55f, 1.38f, ArTheme.Paper, TextAlignmentOptions.Center);
            TMP_Text sub = Text(name + "Sub", x + 2.45f, y + 0.15f, w - 2.65f, 1.15f, 0.98f, ArTheme.Jade, TextAlignmentOptions.Center);
            sub.enableWordWrapping = false;   // one short line
            title.transform.SetParent(image.rectTransform, true);
            sub.transform.SetParent(image.rectTransform, true);
            var button = new ArButton(this, name, image, fill, title, sub, ArTheme.InkLight);
            _buttons.Add(button);
            return button;
        }

        public ArButton Button(string name)
        {
            foreach (var b in _buttons) if (b.Name == name) return b;
            return null;
        }

        public System.Collections.Generic.IReadOnlyList<ArButton> Buttons => _buttons;

        /// <summary>How far along the ray (in real metres) the button of the last hit stood; infinite when none was hit.</summary>
        public float HitDistance { get; private set; } = float.PositiveInfinity;

        // ---- the ray ----

        /// <summary>The button of this panel the ray (in tracking space) is on, front face only; null when none.</summary>
        public ArButton Hit(Ray ray, Transform root)
        {
            HitDistance = float.PositiveInfinity;
            if (!_visible) return null;
            // Tracking space to this canvas's units: through the rig's parent, then into the canvas.
            Matrix4x4 toCanvas = _canvas.transform.worldToLocalMatrix * (root != null ? root.localToWorldMatrix : Matrix4x4.identity);
            Vector3 o = toCanvas.MultiplyPoint3x4(ray.origin);
            Vector3 p = toCanvas.MultiplyPoint3x4(ray.origin + ray.direction);
            Vector3 d = p - o;
            if (Mathf.Abs(d.z) < 1e-6f) return null;
            float t = -o.z / d.z;
            if (t <= 0f) return null;   // behind the panel: the back shows nothing
            Vector3 at = o + d * t;
            for (int i = _buttons.Count - 1; i >= 0; i--)
            {
                ArButton b = _buttons[i];
                if (!b.Show) continue;
                Vector2 size = b.Size * 0.5f;
                Vector2 local = b.RectTransform.InverseTransformPoint(_canvas.transform.TransformPoint(at));
                if (Mathf.Abs(local.x) <= size.x && Mathf.Abs(local.y) <= size.y)
                {
                    Vector3 room = root != null ? root.InverseTransformPoint(_canvas.transform.TransformPoint(at)) : _canvas.transform.TransformPoint(at);
                    HitDistance = Vector3.Distance(room, ray.origin);
                    return b;
                }
            }
            return null;
        }

        // ---- where it stands ----

        /// <summary>
        /// Puts the panel at a place in the room, turned to the player's eyes and tilted back by some degrees
        /// (0: upright, 90: lying with its face up). `size` scales the whole panel in real metres.
        /// </summary>
        public void Place(Vector3 trackingPosition, HeadPoseState head, float size, float tiltDegrees)
        {
            Transform t = _canvas.transform;
            t.localPosition = trackingPosition;
            // A canvas shows its face towards -z: its +z points away from the player, and it reads the right way round.
            // (Pointing +z at the player showed every panel mirrored: seen in the first screenshots, 2026-12-01.)
            Vector3 toHead = head.Position - trackingPosition; toHead.y = 0f;
            Vector3 forward = toHead.sqrMagnitude > 0.0001f ? toHead.normalized : Vector3.back;
            Quaternion face = Quaternion.LookRotation(-forward, Vector3.up);
            // Leaning the top away from the player by the tilt: 0 upright, 90 lying with its face up.
            t.localRotation = face * Quaternion.AngleAxis(tiltDegrees, Vector3.right);
            t.localScale = Vector3.one * (0.01f * Mathf.Max(0.1f, size));
        }
    }
}
