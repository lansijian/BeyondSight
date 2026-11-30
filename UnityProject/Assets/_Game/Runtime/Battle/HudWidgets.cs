// Small controls of the interface that the panels are built from (2026-11-29, the Polish Phase).
//
// The interface is IMGUI (immediate mode): every frame draws what the state says, and reads the mouse events that
// come while it is drawn. Until now it had a button (HudSkin.Button) and a press-and-release test (HudSkin.Click);
// the settings panel needed a row of mutually exclusive choices, a slider and a list to choose from, and the cards
// and the panels that follow need a hover amount that rises and falls rather than switches. All are drawn with the
// skin's own shapes and colours, so that they belong to the rest.
//
// A slider keeps its drag in GUIUtility.hotControl, the way a control of the interface framework does: the release
// is read by the slider and by nothing else, whatever is drawn under it.
using UnityEngine;

namespace BeyondSight.Battle
{
    public static class HudWidgets
    {
        /// <summary>
        /// A row of choices, one of them on. Returns the index that was clicked in this pass, or -1. A segment that
        /// is `enabled` false is drawn muted and cannot be clicked.
        /// </summary>
        public static int Segment(Rect r, Font f, float px, string[] labels, int selected, bool[] enabled = null)
        {
            int clicked = -1;
            var e = Event.current;
            float gap = 3f * HudSkin.S;
            float w = (r.width - gap * (labels.Length - 1)) / labels.Length;
            for (int i = 0; i < labels.Length; i++)
            {
                bool on = i == selected, can = enabled == null || enabled[i];
                var b = new Rect(r.x + i * (w + gap), r.y, w, r.height);
                bool over = can && b.Contains(e.mousePosition);
                HudSkin.Shape(b, on ? HudSkin.Gold : over ? HudSkin.Jade : HudSkin.Bronze);
                HudSkin.Shape(new Rect(b.x + 1.5f, b.y + 1.5f, b.width - 3f, b.height - 3f), on ? HudSkin.JadeFill : over ? HudSkin.GlassLight : HudSkin.Glass);
                HudSkin.Label(new Rect(b.x + 4f * HudSkin.S, b.y, b.width - 8f * HudSkin.S, b.height), labels[i], f, px,
                    on ? HudSkin.Ink : can ? HudSkin.InkDim : HudSkin.InkMuted, TextAnchor.MiddleCenter, on ? FontStyle.Bold : FontStyle.Normal);
                if (can && HudSkin.Click(b)) clicked = i;
            }
            return clicked;
        }

        /// <summary>A square that is filled when `on`, a label at its right. Returns true when it was clicked.</summary>
        public static bool Check(Rect box, string label, Font f, float px, bool on, Color? ink = null)
        {
            var e = Event.current;
            var r = new Rect(box.x, box.y, box.height + 6f * HudSkin.S + HudSkin.Size(label, f, px).x, box.height);
            bool over = r.Contains(e.mousePosition);
            float k = box.height;
            var sq = new Rect(box.x, box.y + (box.height - k) * 0.5f, k, k);
            HudSkin.Shape(sq, on ? HudSkin.Jade : over ? HudSkin.Gold : HudSkin.Bronze);
            // Off: an empty box with a rim (a filled square of bronze read as "on": Evidence/Q165_settings).
            float rim = 2.5f * HudSkin.S;
            if (!on) HudSkin.Shape(new Rect(sq.x + rim, sq.y + rim, k - 2f * rim, k - 2f * rim), HudSkin.Glass);
            if (on) HudSkin.Draw(HudSkin.Icon.Check, new Rect(sq.x + 2.5f * HudSkin.S, sq.y + 2.5f * HudSkin.S, k - 5f * HudSkin.S, k - 5f * HudSkin.S), HudSkin.Ink);
            HudSkin.Label(new Rect(sq.xMax + 6f * HudSkin.S, box.y, r.width - k - 6f * HudSkin.S, box.height), label, f, px, ink ?? (on ? HudSkin.Ink : HudSkin.InkDim));
            return HudSkin.Click(r);
        }

        static int _sliderId;
        static float _sliderAt = -1f;

        /// <summary>
        /// A slider from 0 to 1. Returns the value while it is being dragged, and the value it was given otherwise.
        /// `fill` is the colour of the part behind the knob.
        /// </summary>
        public static float Slider(Rect r, float value, Color fill)
        {
            int id = GUIUtility.GetControlID(0x5B51, FocusType.Passive, r);
            var e = Event.current;
            float h = 6f * HudSkin.S, knob = 18f * HudSkin.S;
            var track = new Rect(r.x, r.y + (r.height - h) * 0.5f, r.width, h);
            switch (e.type)
            {
                case EventType.MouseDown:
                    if (e.button == 0 && r.Contains(e.mousePosition)) { GUIUtility.hotControl = id; _sliderId = id; _sliderAt = At(e, r); e.Use(); }
                    break;
                case EventType.MouseDrag:
                    if (GUIUtility.hotControl == id && _sliderId == id) { _sliderAt = At(e, r); e.Use(); }
                    break;
                case EventType.MouseUp:
                    if (GUIUtility.hotControl == id) { GUIUtility.hotControl = 0; e.Use(); }
                    break;
            }
            bool dragging = GUIUtility.hotControl == id && _sliderId == id;
            float v = dragging ? _sliderAt : value;
            HudSkin.Shape(track, HudSkin.Srgb(0f, 0f, 0f, 0.50f));
            if (v > 0.005f) HudSkin.Shape(new Rect(track.x, track.y, Mathf.Max(h, track.width * v), track.height), fill);
            var k = new Rect(track.x + track.width * v - knob * 0.5f, r.y + (r.height - knob) * 0.5f, knob, knob);
            HudSkin.Shape(k, dragging ? HudSkin.Gold : HudSkin.Bronze);
            HudSkin.Shape(new Rect(k.x + 2f * HudSkin.S, k.y + 2f * HudSkin.S, k.width - 4f * HudSkin.S, k.height - 4f * HudSkin.S), HudSkin.Ink);
            return v;
        }

        static float At(Event e, Rect r) => Mathf.Clamp01((e.mousePosition.x - r.x) / Mathf.Max(1f, r.width));

        // ---------------------------------------------------------------- hover amounts

        // A hover that eases: each control remembers where its hover stands and moves it towards 1 or 0. The keys are
        // the controls' rectangles, so a control that moves keeps its amount. The interface is drawn more than once a
        // frame (a layout pass and a repaint, and once more per mouse event), so a key steps once a frame, the first
        // time it is drawn in it.
        struct HoverState { public float amount; public int frame; }
        static readonly System.Collections.Generic.Dictionary<int, HoverState> Hovers = new System.Collections.Generic.Dictionary<int, HoverState>();

        /// <summary>
        /// How far the control `key` is hovered: 0 away from the mouse, 1 under it, on the way between in about a
        /// sixth of a second. Draw it with this amount; the next call in the same frame gives the same number.
        /// </summary>
        public static float Hover(object key, Rect r, bool can = true)
        {
            int k = key.GetHashCode();
            HoverState s;
            if (!Hovers.TryGetValue(k, out s)) s = new HoverState { frame = -1 };
            if (s.frame != Time.frameCount)
            {
                s.frame = Time.frameCount;
                float want = can && r.Contains(BattleInput.mousePosition) ? 1f : 0f;
                // Out from under the mouse it falls in about 0.2 s, under it it rises in about 0.12 s: a hover comes
                // on sooner than it goes off, which is what a hand resting on a control feels like.
                float speed = want > s.amount ? 16f : 9f;
                float step = Mathf.Min(Mathf.Abs(want - s.amount), speed * Time.unscaledDeltaTime);
                s.amount += Mathf.Sign(want - s.amount) * step;
                Hovers[k] = s;
            }
            return s.amount;
        }
    }
}
