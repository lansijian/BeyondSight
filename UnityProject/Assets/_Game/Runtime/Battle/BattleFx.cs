// Ground rings (a wind-up telegraph, impact bursts) and floating damage numbers. Nothing here is rule state.
// The adapter hands over world positions and colours, and this class only projects them.
//
// The rings are one dynamic mesh of camera-facing strips, submitted once per frame by Flush() from Update
// (2026-11-26). They used to be drawn from OnGUI as 32 rotated GUI.DrawTexture calls per ring, and every frame
// with a ring on screen cost about 4.5 ms more than its neighbours: 0.42 s at every wind-up and at every burst,
// at the same game times in two builds a day apart (Evidence/Perf01_Q30, Evidence/Perf02_Q51). The rest of the
// HUD is cheap because its quads are not rotated; a rotated one cannot be batched. The numbers stay in IMGUI
// (Draw(), from OnGUI). The mesh uses the rift link's overlay shader: unlit, no depth test, so a ring is never
// hidden by a tower, exactly as when it was drawn over the scene.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BeyondSight.Battle
{
    public sealed class BattleFx
    {
        const int RingSegments = 32;
        const float RingWidth = 3f;
        const float NoteLife = 1.0f;
        // The strip has a soft edge (solid to 55% of its width, then a smooth fall). This factor gives it the
        // weight of the hard-edged line it replaces.
        const float SoftEdge = 1.2f;

        public static readonly Color Warn = new Color(1f, 0.62f, 0.15f);    // wind-up: something is about to hit
        public static readonly Color Harm = new Color(1f, 0.40f, 0.32f);    // damage taken
        public static readonly Color Good = new Color(0.55f, 1f, 0.75f);    // life
        public static readonly Color Teal = new Color(0.45f, 0.95f, 0.90f); // rift and bolt

        // life > 0: a burst that grows and fades over `life` seconds. life == 0: a telegraph, drawn as it is until
        // the next Flush and then dropped. mode 0: on the ground, growing. mode 1: a ring round a gate's opening that
        // falls inwards while a unit is drawn in; mode 2: one that grows outwards when a unit comes out (2026-11-28,
        // Q148). Both stand in the plane of the opening, across `normal` (the gate's forward).
        // mode 3 (2026-11-29): a beam, a band of constant screen width from pos to `to` (a tracer's rail, a bowstring
        // held); width is its screen width. mode 4: a soft disc on the ground (the flash of an impact, a patch of frost).
        struct Ring { public Vector3 pos, to; public float radius; public Color color; public float born, life, width, progress; public Vector3 normal; public int mode; }
        struct Number { public Vector3 pos; public string text; public Color color; public float born; public bool small; }

        readonly List<Ring> _rings = new List<Ring>();
        readonly List<Number> _notes = new List<Number>();
        GUIStyle _style;

        Mesh _mesh;
        MeshRenderer _mr;
        Material _mat;
        readonly List<Vector3> _vl = new List<Vector3>(2 * (RingSegments + 1) * 8);
        readonly List<Color32> _cl = new List<Color32>(2 * (RingSegments + 1) * 8);
        readonly List<Vector2> _ul = new List<Vector2>(2 * (RingSegments + 1) * 8);
        readonly List<int> _tl = new List<int>(RingSegments * 6 * 8);
        int _flushed = -1, _meshHigh;      // _meshHigh: the most vertices the mesh has been given

        /// <summary>True if the rings can be drawn at all (a shader was found).</summary>
        public bool RingsOnMesh => _mat != null;
        public string MeshReport => "rings=mesh shader=" + (_mat != null && _mat.shader != null ? _mat.shader.name : "none") +
                                    " overdraw=" + (_mat != null && _mat.shader != null && _mat.shader.name == RiftLinkView.OverlayShader);

        public void Clear()
        {
            _rings.Clear();
            _notes.Clear();
            if (_mr != null) _mr.enabled = false;
        }

        /// <summary>A ring on the ground that grows to `radius` and fades out over `life` seconds (width in screen pixels).</summary>
        public void Burst(Vector3 pos, float radius, Color color, float life = 0.4f, float width = RingWidth) =>
            _rings.Add(new Ring { pos = pos, radius = radius, color = color, born = Time.time, life = life, width = width, progress = 1f });

        /// <summary>
        /// A ring round the opening of a rift gate, in the plane of the opening: it falls inwards from `radius` to the
        /// centre over `life` seconds (a unit being drawn in), or grows outwards from the centre to `radius` (a unit
        /// coming out). Width in screen pixels. Nothing like a telegraph: it is an event, shown once.
        /// </summary>
        public void MouthRing(Vector3 pos, Vector3 normal, float radius, Color color, bool inward, float life = 0.3f, float widthPx = 4f) =>
            _rings.Add(new Ring { pos = pos, radius = radius, color = color, born = Time.time, life = life, width = widthPx, progress = 1f, normal = normal, mode = inward ? 1 : 2 });

        /// <summary>
        /// A beam: a band of constant screen width from `a` to `b`, full for the first third of its life and then
        /// fading (2026-11-29). A tracer's rail behind a piercer's bolt, a bowstring while it is drawn. Drawn over the
        /// scene like every ring.
        /// </summary>
        public void Beam(Vector3 a, Vector3 b, Color color, float widthPx, float life) =>
            _rings.Add(new Ring { pos = a, to = b, radius = widthPx, color = color, born = Time.time, life = life, width = widthPx, progress = 1f, mode = 3 });

        /// <summary>
        /// A soft disc on the ground that fades over `life` seconds and swells by a sixth while it does: the flash
        /// under an impact, a patch of frost that a chill leaves.
        /// </summary>
        public void Disc(Vector3 center, float radius, Color color, float life) =>
            _rings.Add(new Ring { pos = center, radius = radius, color = color, born = Time.time, life = life, width = 0f, progress = 1f, mode = 4 });

        /// <summary>A beam that stays while it is asked for again each frame (a bowstring while the bolt is nocked): life == 0 means it is dropped at the next Flush unless asked again.</summary>
        public void Hold(Vector3 a, Vector3 b, Color color, float widthPx) =>
            _rings.Add(new Ring { pos = a, to = b, radius = widthPx, color = color, born = Time.time, life = 0f, width = widthPx, progress = 1f, mode = 3 });

        /// <summary>
        /// A ring and a soft disc that stay while they are asked for again each frame (2026-11-30: the warnings of
        /// 断界将's blows). Unlike Telegraph these do not replace one another: several can stand on the same place
        /// (a rim, a ring closing in, a veil). Asked once a frame from Update, so none piles up.
        /// </summary>
        public void HoldRing(Vector3 pos, float radius, Color color, float widthPx = RingWidth) =>
            _rings.Add(new Ring { pos = pos, radius = radius, color = color, born = Time.time, life = 0f, width = widthPx, progress = 1f, mode = 5 });
        public void HoldDisc(Vector3 center, float radius, Color color) =>
            _rings.Add(new Ring { pos = center, radius = radius, color = color, born = Time.time, life = 0f, width = 0f, progress = 1f, mode = 4 });

        /// <summary>
        /// Wind-up telegraph: the whole ring dim, the charged part bright. Drawn as it is until the next Flush.
        /// Asking twice between two flushes replaces the first (OnGUI runs more than once a frame).
        /// `widthPx`: the band's width in screen pixels (the wind-up rings' own unless given; the pad marker's is
        /// given, 2026-11-29).
        /// </summary>
        public void Telegraph(Vector3 pos, float radius, float progress, Color color, float widthPx = RingWidth)
        {
            for (int i = 0; i < _rings.Count; i++)
            {
                var r = _rings[i];
                // Only a telegraph that is still held replaces the one asked for before it (mode 0, no life of its own):
                // the held rings, beams and veils of the Boss's warnings (HoldRing, Hold, HoldDisc) are left alone.
                if (r.life > 0f || r.mode != 0 || (r.pos - pos).sqrMagnitude > 1e-6f) continue;
                _rings[i] = new Ring { pos = pos, radius = radius, color = color, born = Time.time, width = widthPx, progress = progress };
                return;
            }
            _rings.Add(new Ring { pos = pos, radius = radius, color = color, born = Time.time, width = widthPx, progress = progress });
        }

        /// <summary>A number that rises from a world position and fades. `small`: the damage done to a unit (13 pixels,
        /// 0.8 s, a short rise) against the blows on a guard or the core (17 pixels, 1 s).</summary>
        public void Note(Vector3 pos, string text, Color color, bool small = false)
        {
            FirstUse.Mark("fx:note");
            _notes.Add(new Number { pos = pos, text = text, color = color, born = Time.time, small = small });
        }

        /// <summary>
        /// Puts every ring on screen into the one mesh, for the camera to draw this frame. Call once per frame from
        /// Update, after everything that asks for a telegraph. `parent` owns the mesh object; null leaves it at the root.
        /// </summary>
        public void Flush(Camera cam, Transform parent = null)
        {
            _flushed = Time.frameCount;
            if (cam == null) return;
            _vl.Clear(); _cl.Clear(); _ul.Clear(); _tl.Clear();
            float now = Time.time;
            for (int i = _rings.Count - 1; i >= 0; i--)
            {
                var b = _rings[i];
                if (b.life > 0f)
                {
                    float k = (now - b.born) / b.life;
                    if (k >= 1f) { _rings.RemoveAt(i); continue; }
                    Color c = b.color;
                    if (b.mode == 3)
                    {
                        // A beam: full for a third of its life, then fading as the square, so that it goes out softly.
                        c.a *= k < 0.33f ? 1f : (1f - k) * (1f - k) / (0.67f * 0.67f);
                        AppendBeam(cam, b.pos, b.to, c, b.width);
                        continue;
                    }
                    if (b.mode == 4)
                    {
                        // A disc on the ground: it swells a sixth while it fades, the last part faster.
                        c.a *= (1f - k) * (1f - k) * 0.25f + (1f - k) * 0.75f;
                        AppendDisc(cam, b.pos, b.radius * (1f + 0.15f * k), c);
                        continue;
                    }
                    if (b.mode != 0)
                    {
                        // Round an opening. Inwards it keeps most of its light until it is small (the eye follows it to
                        // the centre); outwards it thins as it grows, like a burst on the ground.
                        float r = b.mode == 1 ? 1f - k : 0.2f + 0.8f * k;
                        c.a *= b.mode == 1 ? 1f - k * k * 0.6f : 1f - k;
                        Append(cam, b.pos, b.radius * r, 1f, c, b.width, b.normal);
                        continue;
                    }
                    c.a *= 1f - k;
                    Append(cam, b.pos, b.radius * (0.35f + 0.65f * k), 1f, c, b.width * (1f - 0.5f * k));
                }
                else
                {
                    if (b.mode == 3) AppendBeam(cam, b.pos, b.to, b.color, b.width);
                    else if (b.mode == 4) AppendDisc(cam, b.pos, b.radius, b.color);       // held: a veil asked for again each frame
                    else Append(cam, b.pos, b.radius, b.progress, b.color, b.width);
                    _rings.RemoveAt(i);
                }
            }
            if (_mr != null) _mr.enabled = _tl.Count > 0;
            if (_tl.Count == 0 || !Ensure(parent)) return;
            // Unity refuses a vertex list shorter than the one its triangles still name, and then refuses the
            // colours and the UVs for not matching the old count; the triangles went in all the same, so that frame
            // was drawn from last frame's vertices under this frame's triangles (three errors in the log every time
            // a ring went away while others stayed: 1,225 in Evidence/Perf05_Q61/player.log). So the lists are
            // padded with unused vertices up to the largest count sent so far; the triangles name only real ones.
            int high = System.Math.Max(_vl.Count, _meshHigh);
            while (_vl.Count < high) { _vl.Add(Vector3.zero); _cl.Add(default(Color32)); _ul.Add(Vector2.zero); }
            _meshHigh = high;
            _mesh.SetVertices(_vl);
            _mesh.SetColors(_cl);
            _mesh.SetUVs(0, _ul);
            _mesh.SetIndices(_tl, MeshTopology.Triangles, 0, false);
        }

        /// <summary>The numbers, in IMGUI. Rings go through Flush(); a caller that never flushes gets them one frame late.</summary>
        public void Draw(Camera cam, Font font)
        {
            if (Time.frameCount != _flushed) Flush(cam);
            float now = Time.time;
            if (_style == null)
            {
                _style = new GUIStyle(GUI.skin.label)
                {
                    font = font, fontSize = 17, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter
                };
                // This size is made here and not through HudSkin.Text: ask the font for every character at it too,
                // or each digit a damage number first shows would rebuild the font's texture mid-battle.
                HudSkin.Prepare(font, 17, FontStyle.Bold);
                // The damage done to units (2026-11-29): smaller, so that a shell's splash does not write a paragraph.
                _styleSmall = new GUIStyle(_style) { fontSize = 13 };
                HudSkin.Prepare(font, 13, FontStyle.Bold);
            }
            for (int i = _notes.Count - 1; i >= 0; i--)
            {
                var n = _notes[i];
                float life = n.small ? 0.8f : NoteLife;
                float k = (now - n.born) / life;
                if (k >= 1f) { _notes.RemoveAt(i); continue; }
                Vector3 sp = cam.WorldToScreenPoint(n.pos + Vector3.up * ((n.small ? 0.55f : 0.9f) * k));
                if (sp.z < 0f) continue;
                Color c = n.color;
                // Small ones hold for the first third and then fall off quickly: read at a glance, gone before the next.
                c.a = n.small ? (k < 0.35f ? 1f : 1f - (k - 0.35f) / 0.65f) : 1f - k * k;
                var r = new Rect(sp.x - 60f, Screen.height - sp.y - 13f, 120f, 26f);
                GUIStyle st = n.small ? _styleSmall : _style;
                Color old = st.normal.textColor;
                st.normal.textColor = new Color(0f, 0f, 0f, 0.85f * c.a);
                for (int dx = -1; dx <= 1; dx++)
                    for (int dy = -1; dy <= 1; dy++)
                        if (dx != 0 || dy != 0) GUI.Label(new Rect(r.x + dx, r.y + dy, r.width, r.height), n.text, st);
                st.normal.textColor = c;
                GUI.Label(r, n.text, st);
                st.normal.textColor = old;
            }
        }
        GUIStyle _styleSmall;

        // A circle round `pos`, as a band of constant screen width that faces the camera: on the ground plane, or
        // (the rings round a gate's opening) in the plane across `normal`. A ring whose centre is within its own radius
        // of the camera's plane is skipped (its points would be behind the camera).
        // The colours are given as sRGB and converted here: the ring colours were tuned through IMGUI, which
        // converts GUI.color itself, and a mesh colour is taken as linear.
        readonly Vector3[] _pts = new Vector3[RingSegments + 1];

        void Append(Camera cam, Vector3 pos, float radius, float progress, Color color, float widthPx, Vector3 normal = default(Vector3))
        {
            Vector3 eye = cam.transform.position;
            Vector3 toRing = pos - eye;
            float dist = toRing.magnitude;
            if (radius <= 0f || dist < 1e-3f || Vector3.Dot(toRing, cam.transform.forward) < radius) return;
            float half = widthPx * SoftEdge * dist * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / Screen.height;
            Color dim = color;
            dim.a *= 0.28f;                                     // the part not charged yet
            Color32 bright32 = color.linear, dim32 = dim.linear;
            int n = RingSegments, base_ = _vl.Count;
            var pts = _pts;
            // Two axes of the ring's plane. (0, 0, 0) means the ground.
            Vector3 ax = Vector3.up, uy = Vector3.right, uz = Vector3.forward;
            if (normal.sqrMagnitude > 1e-6f)
            {
                ax = normal.normalized;
                uy = Vector3.Cross(Vector3.up, ax);
                uy = uy.sqrMagnitude > 1e-6f ? uy.normalized : Vector3.right;
                uz = Vector3.Cross(ax, uy);
            }
            for (int i = 0; i <= n; i++)
            {
                float a = Mathf.PI * 2f * i / n;
                pts[i] = pos + (uy * Mathf.Cos(a) + uz * Mathf.Sin(a)) * radius;
            }
            for (int i = 0; i <= n; i++)
            {
                Vector3 tangent = pts[i == n ? n : i + 1] - pts[i == 0 ? 0 : i - 1];
                Vector3 side = Vector3.Cross(tangent, eye - pts[i]);
                // Where the tangent points straight at the camera the cross product has no direction: the ring
                // is seen end-on there and any side will do.
                if (side.sqrMagnitude < 1e-8f) side = Vector3.Cross(tangent, Vector3.up);
                side.Normalize();
                _vl.Add(pts[i] - side * half); _vl.Add(pts[i] + side * half);
                _ul.Add(new Vector2(0.5f, 0f)); _ul.Add(new Vector2(0.5f, 1f));
                Color32 c = (float)i / n <= progress ? bright32 : dim32;
                _cl.Add(c); _cl.Add(c);
                if (i >= n) continue;
                int v = base_ + 2 * i;
                _tl.Add(v); _tl.Add(v + 1); _tl.Add(v + 2);
                _tl.Add(v + 1); _tl.Add(v + 3); _tl.Add(v + 2);
            }
        }

        // A band of constant screen width from a to b (2026-11-29): a beam. Its width is set by the forward distance
        // of its middle, so that a beam is as wide on screen near the edge of the frame as in the middle. Skipped when
        // an end is behind the camera's plane.
        void AppendBeam(Camera cam, Vector3 a, Vector3 b, Color color, float widthPx)
        {
            Vector3 eye = cam.transform.position, fwd = cam.transform.forward;
            Vector3 d = b - a, mid = (a + b) * 0.5f;
            if (d.sqrMagnitude < 1e-8f || Vector3.Dot(a - eye, fwd) < 0.1f || Vector3.Dot(b - eye, fwd) < 0.1f) return;
            float half = widthPx * SoftEdge * Vector3.Dot(mid - eye, fwd) * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / Screen.height;
            Vector3 side = Vector3.Cross(d, eye - mid);
            if (side.sqrMagnitude < 1e-10f) return;
            side = side.normalized * half;
            Color32 c = color.linear;
            int v = _vl.Count;
            _vl.Add(a - side); _vl.Add(b - side); _vl.Add(b + side); _vl.Add(a + side);
            _ul.Add(new Vector2(0.5f, 0f)); _ul.Add(new Vector2(0.5f, 0f)); _ul.Add(new Vector2(0.5f, 1f)); _ul.Add(new Vector2(0.5f, 1f));
            _cl.Add(c); _cl.Add(c); _cl.Add(c); _cl.Add(c);
            _tl.Add(v); _tl.Add(v + 1); _tl.Add(v + 2);
            _tl.Add(v); _tl.Add(v + 2); _tl.Add(v + 3);
        }

        // A soft disc on the ground: a square in the ground plane whose corners carry the whole of the soft dot, so
        // that the dot's soft edge is the disc's.
        void AppendDisc(Camera cam, Vector3 center, float radius, Color color)
        {
            if (radius <= 0f || Vector3.Dot(center - cam.transform.position, cam.transform.forward) < radius) return;
            Color32 c = color.linear;
            int v = _vl.Count;
            _vl.Add(center + new Vector3(-radius, 0f, -radius)); _vl.Add(center + new Vector3(radius, 0f, -radius));
            _vl.Add(center + new Vector3(radius, 0f, radius)); _vl.Add(center + new Vector3(-radius, 0f, radius));
            _ul.Add(new Vector2(0f, 0f)); _ul.Add(new Vector2(1f, 0f)); _ul.Add(new Vector2(1f, 1f)); _ul.Add(new Vector2(0f, 1f));
            _cl.Add(c); _cl.Add(c); _cl.Add(c); _cl.Add(c);
            _tl.Add(v); _tl.Add(v + 1); _tl.Add(v + 2);
            _tl.Add(v); _tl.Add(v + 2); _tl.Add(v + 3);
        }

        // The mesh object and its material, made the first time a ring is drawn.
        bool Ensure(Transform parent)
        {
            if (_mesh != null) return _mat != null;
            _mesh = new Mesh { name = "BattleFxRings" };
            _mesh.MarkDynamic();
            _mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 500f);   // rings move every frame: never culled
            Shader overlay = Shader.Find(RiftLinkView.OverlayShader);
            if (overlay != null)
            {
                _mat = new Material(overlay) { name = "BattleFxRings", renderQueue = (int)RenderQueue.Transparent + 10 };
                _mat.SetTexture("_MainTex", BattleParticles.SoftDot(64));
            }
            else _mat = BattleParticles.UnlitMaterial("BattleFxRings");
            if (_mat == null)
            {
                Debug.LogError("[BATTLE] no shader found for the effect rings; they are not drawn");
                return false;
            }
            Debug.Log("[BATTLE] effect rings: " + MeshReport);
            FirstUse.Mark("fx:rings mesh");
            var go = new GameObject("BattleFxRings");
            if (parent != null) go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = _mesh;
            _mr = go.AddComponent<MeshRenderer>();
            _mr.sharedMaterial = _mat;
            _mr.shadowCastingMode = ShadowCastingMode.Off;
            _mr.receiveShadows = false;
            _mr.lightProbeUsage = LightProbeUsage.Off;
            _mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return true;
        }
    }
}
