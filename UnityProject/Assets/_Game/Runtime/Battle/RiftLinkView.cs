// The link between two rift gates (2026-11-26).
//
// While a link is open, a ribbon of light runs from the entry's mouth to the exit's in an arc over the field, with
// an arrowhead before the exit and bright pulses that travel along it from the entry to the exit: that is how a
// player sees where a link goes and which way it carries, without reading the panel. A unit carried through sends a
// comet along the ribbon. It is drawn over the scene (no depth test), so a tower between it and the camera never
// hides it: the link is information, not scenery. (A pair that is only being picked keeps the dashed arrow of the
// interface, REF03's "link preview"; this ribbon appears once the link is open.)
//
// One dynamic mesh of camera-facing strips, coloured per vertex. The pattern is written into the vertex colours
// every frame, so it needs no texture scroll: only the shader is its own (Resources/Shaders/BS_Overlay.shader).
// Presentation only. The battle names the two nodes each frame; nothing here is rule state.
using UnityEngine;
using UnityEngine.Rendering;
using BeyondSight.Core.Rules;

namespace BeyondSight.Battle
{
    public sealed class RiftLinkView
    {
        public enum Mode { None, Active }

        /// <summary>
        /// The look. Each field can be overridden for one launch with -bsLink "key=value,..." (metres and seconds),
        /// so that the look can be tried against the game camera from a single build. "-bsLink 0" turns the ribbon
        /// off: the interface then draws its straight dashed line while a link is open, as before.
        /// The defaults are those of 2026-11-28 (Q144): from the battle camera the ribbon of Q21 was a pale line four
        /// or five pixels wide between two gates, and the comet of a carried unit a faint widening of it. Four looks
        /// were tried from one build with -bsLink and compared side by side (Evidence/art/Ribbon01_Q144).
        /// -bsRibbon1 gives the Q21 look again, its comet included.
        /// </summary>
        public struct Tuning
        {
            public static readonly bool OldLook = BeyondSight.Boot.ShotRunner.Has("-bsRibbon1");   // true: the look of Q21

            /// <summary>The Q21 look.</summary>
            public static Tuning Q21() => new Tuning
            {
                reach = 0.30f, baseUp = 0.6f, height = 0.18f, width = 0.26f, pulseWidth = 0.20f,
                pulses = 3f, speed = 1.6f, rail = 0.42f, peak = 1f, head = 0.65f, cometWidth = 0.80f,
                openS = 0.35f, closeS = 0.25f, cometS = 0.22f, halo = 0f, pulsePale = 0f, front = 0f,
            };

            public float reach;      // how far the ribbon runs along each gate's lane before it rises, per metre between the gates
            public float baseUp;     // rise of the arc's middle, metres
            public float height;     // rise of the arc's middle, per metre between the gates
            public float width;      // width of the ribbon, metres
            public float pulseWidth; // width added at the head of a pulse, metres
            public float pulses;     // pulses on the ribbon at once
            public float speed;      // pulse spacings a pulse moves in a second
            public float rail;       // alpha between pulses
            public float peak;       // alpha at the head of a pulse
            public float head;       // width of the arrowhead's base beyond the ribbon, metres (0: no arrowhead)
            public float cometWidth; // width a carried unit's comet adds to the ribbon, metres
            public float openS;      // seconds the ribbon takes to reach from the entry to the exit
            public float closeS;     // seconds it takes to fade once the link has closed
            public float cometS;     // seconds a carried unit's comet takes
            public float halo;       // light added on each side of the ribbon, as a share of its width; its alpha falls to nothing at the edge (0: the hard-edged band of Q144)
            public float pulsePale;  // how far a pulse's colour goes to white at its head (0: a pulse only widens and brightens the jade)
            public float front;      // over what share of the spacing a pulse rises at its head (0: it steps from nothing to full in one segment, as before Q160)

            // The look since Q144 (2026-11-28): twice as wide, two pulses instead of three and slower, so that the
            // flow from the entry to the exit can be followed from the battle camera; a wider arrowhead; the comet
            // of a carried unit twice as wide, and a third longer (BattleController.TransitS is the same number).
            // Since Q159: a shoulder of light on each side of the band (halo), and pulses that go pale at their head.
            // Since Q160: halo 0.6 (of 0.6, 1.0 and 1.6 tried, Evidence/art/Ribbon02_Q159), and a pulse that rises over
            // the first tenth of the spacing instead of stepping to its full width.
            public static Tuning Default() => OldLook ? Q21() : new Tuning
            {
                reach = 0.30f, baseUp = 0.6f, height = 0.18f, width = 0.50f, pulseWidth = 0.35f,
                pulses = 2f, speed = 1.1f, rail = 0.42f, peak = 1f, head = 0.80f, cometWidth = 1.30f,
                openS = 0.35f, closeS = 0.25f, cometS = 0.30f, halo = 0.6f, pulsePale = 0.6f, front = 0.10f,
            };

            public static Tuning Parse(string s)
            {
                var t = Default();
                if (string.IsNullOrEmpty(s)) return t;
                foreach (var part in s.Split(','))
                {
                    int eq = part.IndexOf('=');
                    if (eq <= 0) continue;
                    if (!float.TryParse(part.Substring(eq + 1).Trim(), System.Globalization.NumberStyles.Float,
                            System.Globalization.CultureInfo.InvariantCulture, out var v)) continue;
                    switch (part.Substring(0, eq).Trim())
                    {
                        case "reach": t.reach = v; break;
                        case "baseUp": t.baseUp = v; break;
                        case "height": t.height = v; break;
                        case "width": t.width = v; break;
                        case "pulseWidth": t.pulseWidth = v; break;
                        case "pulses": t.pulses = v; break;
                        case "speed": t.speed = v; break;
                        case "rail": t.rail = v; break;
                        case "peak": t.peak = v; break;
                        case "head": t.head = v; break;
                        case "cometWidth": t.cometWidth = v; break;
                        case "openS": t.openS = v; break;
                        case "closeS": t.closeS = v; break;
                        case "cometS": t.cometS = v; break;
                        case "halo": t.halo = Mathf.Max(0f, v); break;
                        case "pulsePale": t.pulsePale = Mathf.Clamp01(v); break;
                        case "front": t.front = Mathf.Clamp01(v); break;
                        default: break;
                    }
                }
                return t;
            }

            public override string ToString() =>
                "reach=" + reach.ToString("0.###") + " baseUp=" + baseUp.ToString("0.###") + " height=" + height.ToString("0.###") +
                " width=" + width.ToString("0.###") + " pulseWidth=" + pulseWidth.ToString("0.###") + " pulses=" + pulses.ToString("0.###") +
                " speed=" + speed.ToString("0.###") + " rail=" + rail.ToString("0.###") + " peak=" + peak.ToString("0.###") +
                " head=" + head.ToString("0.###") + " cometWidth=" + cometWidth.ToString("0.###") +
                " openS=" + openS.ToString("0.###") + " closeS=" + closeS.ToString("0.###") + " cometS=" + cometS.ToString("0.###") +
                " halo=" + halo.ToString("0.###") + " pulsePale=" + pulsePale.ToString("0.###") + " front=" + front.ToString("0.###");
        }

        const int Segments = 120;
        const float WarnS = 1.5f;        // an active link blinks during its last seconds
        public const string OverlayShader = "BeyondSight/Overlay";

        public const float MouthHeight = 1.93f;   // metres above a gate's foot: the middle of its opening (model: DISC_Z)

        // With no tone mapping, a colour gets intense by saturating its own hue, not by going towards white. The
        // jade is the gate's own glow colour; the comet goes pale at its head.
        public static readonly Color Jade = new Color(0.15f, 0.90f, 0.95f);
        public static readonly Color Pale = new Color(0.80f, 0.98f, 1f);

        readonly Tuning T;
        /// <summary>Seconds a carried unit's comet takes on this ribbon: the adapter hides the unit exactly that long.</summary>
        public float CometS => T.cometS;
        readonly Vector3[] _verts;
        readonly Color32[] _colours;
        readonly Mesh _mesh;
        readonly Material _mat;
        readonly MeshRenderer _mr;
        readonly Camera _cam;
        readonly Transform[] _gates = new Transform[Battlefield.Nodes.Length];

        int _entry = -1, _exit = -1;
        Mode _mode = Mode.None;
        float _since;           // when the pair or the mode last changed
        float _remaining;       // seconds left on an active link
        bool _fading;           // the link has closed: its ribbon is fading out
        float _cometAt = -1f;   // when a unit was last carried through; negative: no comet

        public string TuningText => T.ToString();
        /// <summary>True if the ribbon can be drawn at all (a shader was found).</summary>
        public bool CanDraw => _mat != null;
        /// <summary>True if the ribbon is drawn over the scene. False: the built-in sprite shader, which is depth-tested.</summary>
        public bool Overdraw => _mat != null && _mat.shader != null && _mat.shader.name == OverlayShader;

        public RiftLinkView(Transform parent, Camera cam, Tuning tuning)
        {
            _cam = cam;
            T = tuning;
            _verts = new Vector3[(Segments + 1) * 2];
            _colours = new Color32[(Segments + 1) * 2];
            var uv = new Vector2[(Segments + 1) * 2];
            var tris = new int[Segments * 6];
            for (int i = 0; i <= Segments; i++)
            {
                int v = i * 2;
                // Across the width the soft disc is sampled along a diameter: a solid core and soft edges.
                uv[v] = new Vector2(0.5f, 0f);
                uv[v + 1] = new Vector2(0.5f, 1f);
                if (i >= Segments) continue;
                int t = i * 6;
                tris[t] = v; tris[t + 1] = v + 1; tris[t + 2] = v + 2;
                tris[t + 3] = v + 1; tris[t + 4] = v + 3; tris[t + 5] = v + 2;
            }
            _mesh = new Mesh { name = "RiftLink" };
            _mesh.MarkDynamic();
            _mesh.vertices = _verts;
            _mesh.uv = uv;
            _mesh.colors32 = _colours;
            _mesh.triangles = tris;
            _mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 500f);   // the strip moves every frame: never culled

            // The project's own overlay shader first; without it the built-in sprite shader the particles use.
            Shader overlay = Shader.Find(OverlayShader);
            if (overlay != null)
            {
                _mat = new Material(overlay) { name = "RiftLink", renderQueue = (int)RenderQueue.Transparent + 10 };
                _mat.SetTexture("_MainTex", BandShape(T.halo));
            }
            else _mat = BattleParticles.UnlitMaterial("RiftLink");
            if (_mat == null) Debug.LogError("[BATTLE] no shader found for the rift link; the link is not drawn");
            Debug.Log("[BATTLE] rift link shader=" + (_mat != null && _mat.shader != null ? _mat.shader.name : "none") +
                      (overlay == null ? " (overlay shader missing: depth-tested fallback)" : "") + " " + T);

            var go = new GameObject("RiftLink");
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = _mesh;
            _mr = go.AddComponent<MeshRenderer>();
            _mr.sharedMaterial = _mat;
            _mr.shadowCastingMode = ShadowCastingMode.Off;
            _mr.receiveShadows = false;
            _mr.lightProbeUsage = LightProbeUsage.Off;
            _mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            _mr.enabled = false;
        }

        /// <summary>
        /// What the ribbon is across its width; the shader samples it along a diameter (uv.y from one edge to the
        /// other). With no halo it is the soft disc the particles use: solid over the middle 55 per cent and then a
        /// short fall, which from the battle camera was a band with hard edges (Evidence/art/Ribbon01_Q144). With a
        /// halo the band is drawn (1 + halo) times as wide and everything outside the solid middle is a shoulder of
        /// light that falls smoothly to nothing at the edge; the solid middle stays as wide as it was.
        /// </summary>
        static Texture2D BandShape(float halo)
        {
            if (halo <= 0f) return BattleParticles.SoftDot(64);
            const int n = 64, w = 4;
            var tex = new Texture2D(w, n, TextureFormat.RGBA32, false) { name = "RiftBand", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[w * n];
            float core = 0.55f / (1f + halo);                       // the solid middle, as a share of the half-width
            for (int y = 0; y < n; y++)
            {
                float s = Mathf.Abs((y + 0.5f) / n * 2f - 1f);       // distance from the ribbon's middle line, 0..1
                float t = Mathf.Clamp01((s - core) / Mathf.Max(1e-4f, 1f - core));
                float f = 1f - t * t * (3f - 2f * t);                // smoothstep from the solid middle to the edge
                var c = new Color32(255, 255, 255, (byte)(255f * f));
                for (int x = 0; x < w; x++) px[y * w + x] = c;
            }
            tex.SetPixels32(px);
            tex.Apply(false, false);
            return tex;
        }

        /// <summary>
        /// Called every frame with the open link's two nodes. Negative nodes show nothing (a link that has just
        /// closed fades out first). `gates` is by node index.
        /// </summary>
        public void Show(int entry, int exit, float remaining, Transform[] gates)
        {
            FirstUse.Mark("link:show");
            for (int i = 0; i < _gates.Length && i < gates.Length; i++) _gates[i] = gates[i];
            var mode = entry >= 0 && exit >= 0 ? Mode.Active : Mode.None;
            if (entry == _entry && exit == _exit && mode == _mode) { _remaining = remaining; return; }
            // A link that has just closed keeps its ribbon for CloseS and fades, so it does not just vanish. The
            // battle then names no nodes, so the old pair is kept for the fade.
            bool closing = _mode == Mode.Active && mode == Mode.None && _entry >= 0 && _exit >= 0;
            if (!closing) { _entry = entry; _exit = exit; }
            _fading = closing;
            _mode = mode;
            _since = Time.time;
            _remaining = remaining;
        }

        /// <summary>
        /// A unit is carried through: a comet runs from the entry to the exit. `delay` seconds from now (Q141: the time
        /// the unit takes to be drawn into the entry, so the comet leaves when it is in).
        /// </summary>
        public void Redirect(float delay = 0f)
        {
            FirstUse.Mark("link:redirect");
            _cometAt = Time.time + Mathf.Max(0f, delay);
        }

        public void Clear()
        {
            _entry = -1;
            _exit = -1;
            _mode = Mode.None;
            _fading = false;
            _cometAt = -1f;
            var none = new Color32(0, 0, 0, 0);
            for (int i = 0; i < _colours.Length; i++) _colours[i] = none;
            _mesh.colors32 = _colours;
            if (_mr != null) _mr.enabled = false;
        }

        public bool HasPair => _entry >= 0 && _exit >= 0 && _entry < _gates.Length && _exit < _gates.Length &&
                               _gates[_entry] != null && _gates[_exit] != null;
        public Vector3 EntryMouth => Mouth(_gates[_entry]);
        public Vector3 ExitMouth => Mouth(_gates[_exit]);

        /// <summary>Writes the ribbon into its mesh. Call once per frame, after the camera moved.</summary>
        // With -bsTrace, the builds of the three frames after each of the first redirects (asked for by
        // BattleController.TraceBuilds) each write how long the three steps took.
        // In some runs the build stood still for about 28 ms (28.66-28.67 ms each time, 10.6 ms in a release build):
        // in 6 of 11 quiet runs of Q76-Q81, with trace lines and without them, never with a collection in that
        // frame. Clock reads between the steps (Q82-Q88, 0 of 14 runs) and plain integer stores (Q89dev, 0 of 4)
        // made that stop; builds without them kept showing it in the first run after they were built (Ctrl01_
        // Q81dev_1, Watch02_Q90dev_1, Watch03_Q91dev_1). Found on 2026-11-27 with a second thread that sampled the
        // main thread (MainThreadWatch, -bsWatch): it is the frame of the first unit carried through a link, the
        // first time the comet's exponential underflows (CometGlow), and the main thread stands at the first
        // instruction of the C runtime's floating-point control function while its page is brought in.
        int _traceBuilds;
        public void TraceBuilds(int frames) => _traceBuilds = frames;
        static long Ticks() => System.Diagnostics.Stopwatch.GetTimestamp();
        static long Us(long ticks) => ticks * 1000000L / System.Diagnostics.Stopwatch.Frequency;

        public void Build()
        {
            FirstUse.Mark("link:build");
            bool trace = _traceBuilds > 0;
            long b0 = trace ? Ticks() : 0, b1 = 0, b2 = 0, b3 = 0;
            bool visible = false;
            if (_mat != null)
            {
                float now = Time.time, t = now - _since;
                if (_fading && t >= T.closeS)
                {
                    _fading = false;
                    _entry = -1;
                    _exit = -1;
                }
                if ((_mode != Mode.None || _fading) && HasPair) visible = Write(now, t);
            }
            if (trace) b1 = Ticks();
            _mesh.vertices = _verts;
            if (trace) b2 = Ticks();
            _mesh.colors32 = _colours;
            if (trace)
            {
                b3 = Ticks();
                _traceBuilds--;
                Debug.Log("[TRACE] link build: frame=" + Time.frameCount + " write=" + Us(b1 - b0) + " vertices=" + Us(b2 - b1) + " colours=" + Us(b3 - b2) + " us");
            }
            if (_mr != null && _mr.enabled != visible) _mr.enabled = visible;
        }

        static Vector3 Mouth(Transform gate) => gate.position + Vector3.up * MouthHeight;
        static Vector3 LaneDir(Transform gate)
        {
            Vector3 f = gate.forward;
            f.y = 0f;
            return f.sqrMagnitude < 1e-6f ? Vector3.forward : f.normalized;
        }
        static float Ease(float k)
        {
            k = Mathf.Clamp01(k);
            return 1f - (1f - k) * (1f - k);
        }

        // A cubic curve from the entry's mouth to the exit's. It leaves the entry along its lane and comes into the
        // exit along the exit's lane, rising over the field in between.
        static Vector3 Curve(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
        {
            float m = 1f - t;
            return m * m * m * p0 + 3f * m * m * t * p1 + 3f * m * t * t * p2 + t * t * t * p3;
        }
        static Vector3 CurveDir(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
        {
            float m = 1f - t;
            return 3f * m * m * (p1 - p0) + 6f * m * t * (p2 - p1) + 3f * t * t * (p3 - p2);
        }

        // Fades the ribbon out over the first and the last tenth, so it starts in the middle of the entry's opening
        // and ends in the middle of the exit's, and never shows a cut end.
        static float EndFade(float u) => Mathf.SmoothStep(0f, 1f, u / 0.10f) * (1f - Mathf.SmoothStep(0f, 1f, (u - 0.90f) / 0.10f));

        // The arrowhead before the exit: a triangle whose base is at 0.72 of the arc and whose tip at 0.86.
        const float HeadBase = 0.72f, HeadTip = 0.86f;
        static float Head(float u) => u < HeadBase || u > HeadTip ? 0f : Mathf.Clamp01((HeadTip - u) / (HeadTip - HeadBase));

        // How much light a carried unit's comet adds at u, d being u - comet in units of the ribbon's length: a
        // bright head and a tail behind it. The exponential's argument is held at -87. Further from the head than
        // that the value is under 2e-38 and changes neither the alpha, nor the width, nor the colour of the
        // ribbon (Tests/EditMode/RiftLinkCometTests); and exp of anything below -745 comes out as zero only after
        // the C runtime of the Player has been through its handling of an underflow, code that nothing else in
        // the game runs. The first unit carried in a run was the first to run it, and in the first run of a build
        // the main thread stood still at its first instruction for about 22 ms while the page was brought in
        // (Evidence/Watch02_Q90dev_1, Docs/VERIFICATION_LOG.md 9.36).
#if DEVELOPMENT_BUILD
        /// <summary>
        /// False only when a development Player is started with -bsCometHeld 0: the exponential is then left to
        /// underflow, as before its argument was held, to compare the two (Docs/VERIFICATION_LOG.md 9.36).
        /// </summary>
        public static bool CometHeld = true;
#endif
        public static float CometGlow(float d)
        {
            float x = -d * d / (2f * 0.022f * 0.022f);
#if DEVELOPMENT_BUILD
            if (!CometHeld) return Mathf.Exp(x) + (d < 0f ? TailGlow * Mathf.Clamp01(1f + d / TailLen) : 0f);
#endif
            float c = Mathf.Exp(x < -87f ? -87f : x);
            if (d < 0f) c += TailGlow * Mathf.Clamp01(1f + d / TailLen);
            return c;
        }

        // What the ribbon makes of the comet (2026-11-28, Q144): how far behind its head the tail reaches (of the
        // ribbon's length) and how much light it adds there; how many times the glow is added to the ribbon's alpha
        // (so that the head is white, not a widening); how far its colour goes to Pale. With -bsRibbon1 the values
        // of Q21: 0.22, 0.55, 1, 0.7 — a comet that was a faint widening of the line.
        public static readonly float TailLen = Tuning.OldLook ? 0.22f : 0.34f, TailGlow = Tuning.OldLook ? 0.55f : 0.85f;
        public static readonly float CometGain = Tuning.OldLook ? 1f : 2.2f, CometPale = Tuning.OldLook ? 0.7f : 0.9f;

        bool Write(float now, float t)
        {
            Transform ga = _gates[_entry], gb = _gates[_exit];
            Vector3 a = Mouth(ga), b = Mouth(gb);
            float len = Mathf.Max(1f, (b - a).magnitude);
            float rise = T.baseUp + T.height * len, reach = T.reach * len;
            Vector3 p0 = a, p1 = a + LaneDir(ga) * reach + Vector3.up * rise,
                    p2 = b - LaneDir(gb) * reach + Vector3.up * rise, p3 = b;

            float extent, fade;
            if (_fading)
            {
                extent = 1f;
                fade = 1f - t / T.closeS;
            }
            else
            {
                extent = Ease(t / T.openS);
                // The link is about to close: the ribbon blinks.
                fade = _remaining < WarnS ? 0.45f + 0.55f * (0.5f + 0.5f * Mathf.Sin(t * 25f)) : 1f;
            }
            float comet = _cometAt >= 0f && now >= _cometAt && now - _cometAt < T.cometS ? (now - _cometAt) / T.cometS : -1f;

            Vector3 eye = _cam.transform.position, camRight = _cam.transform.right;
            float pulsePeak = T.front > 0f ? Mathf.Pow(1f - T.front, 4f) : 1f;   // what tail^4 is at the head of a rising pulse
            for (int i = 0; i <= Segments; i++)
            {
                int v = i * 2;
                float u = (float)i / Segments;
                if (u > extent)
                {
                    _colours[v] = _colours[v + 1] = new Color32(0, 0, 0, 0);
                    continue;
                }
                Vector3 pos = Curve(p0, p1, p2, p3, u);
                // The strip faces the camera: the same apparent width all along, whichever way the arc turns.
                Vector3 side = Vector3.Cross(CurveDir(p0, p1, p2, p3, u), eye - pos);
                side = side.sqrMagnitude < 1e-8f ? camRight : side.normalized;

                float alpha, w = T.width, pulse = 0f;
                if (_fading)
                    alpha = T.rail;
                else
                {
                    // A pulse: bright at its head, a tail behind it. phase 0 is the head; it grows towards the entry.
                    float phase = Mathf.Repeat(u * T.pulses - t * T.speed, 1f);
                    float tail = 1f - phase;
                    pulse = tail * tail * tail * tail;
                    // The head: over the first `front` of the spacing the pulse rises from nothing, so that its width
                    // does not step; the peak of the pulse is then at `front`, scaled (pulsePeak) to be as bright as
                    // the head was.
                    if (T.front > 0f)
                        pulse = Mathf.Min(1f, pulse * Mathf.SmoothStep(0f, 1f, phase / T.front) / pulsePeak);
                    alpha = T.rail + T.peak * pulse;
                    w += T.pulseWidth * pulse;
                    // The arrowhead: a solid triangle pointing at the exit.
                    float head = Head(u);
                    alpha = Mathf.Max(alpha, 0.80f * head);
                    w += T.head * head;
                }
                alpha *= EndFade(u) * fade;
                // A pulse goes pale at its head, so that it can be told from the jade between pulses in a still.
                Color rgb = Color.Lerp(Jade, Pale, T.pulsePale * pulse);
                if (comet >= 0f)
                {
                    float c = CometGlow(u - comet);
                    alpha += CometGain * c;
                    w += T.cometWidth * Mathf.Clamp01(c);
                    rgb = Color.Lerp(Jade, Pale, CometPale * Mathf.Clamp01(c));
                }
                alpha = Mathf.Clamp01(alpha);

                // The shoulder of light (halo) is drawn outside the width the pattern asks for, so that the solid
                // middle of the band stays as wide as it was.
                Vector3 half = side * (0.5f * w * (1f + T.halo));
                _verts[v] = pos - half;
                _verts[v + 1] = pos + half;
                var c32 = new Color32((byte)(rgb.r * 255f), (byte)(rgb.g * 255f), (byte)(rgb.b * 255f), (byte)(alpha * 255f));
                _colours[v] = c32;
                _colours[v + 1] = c32;
            }
            return true;
        }
    }
}
