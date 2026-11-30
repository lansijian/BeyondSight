// The look of one rift gate: a dark mouth, a tunnel of light drawn over it, and an energy edge.
// The battle tells it which state the gate is in and whether a link comes out there; brightness, colour, speed and
// the direction of the flow follow. Presentation only.
//
// Until 2026-11-28 the mouth was two discs with the pictures Rift/swirl_a and swirl_b (materials BS_RiftSwirl and
// BS_RiftSwirl2) that turned against each other: the same at the entry of a link as at its exit. Since 2026-11-28
// the two discs are drawn by BeyondSight/RiftPortal (BS_RiftPortal.shader): the depth of a tunnel that has no end,
// filaments running down it and rings of light that flow into the mouth at an entry and out of it at an exit.
// -bsRiftSwirl keeps the pictures for a side-by-side.
//
// Since Q145 (2026-11-28, afternoon) the mouth has a throat that is really there: the model's horn (Throat) for its
// first half metre and the disc that closes it (Deep), drawn by the same shader with one depth coordinate. The flat
// discs (SwirlA, SwirlB, PortalDisc) stay in the model and are hidden; -bsRiftFlat shows them again. The numbers of
// the throat's look can be overridden for one launch with -bsPortal "key=value,..." (see P below), as -bsLink does
// for the ribbon; -bsRiftDebug 8 shows which side of a surface faces the eye (white: front, red: back).
//
// What the mouth looked like until that day, and why: the three discs of the model lay in one plane (their offsets
// had been built along the height, not along the normal), so they fought for the depth buffer. The jagged shards
// that were taken for the look of the gate since 2026-11-25 were that fight, and they changed with every turn of
// the discs (Docs/VERIFICATION_LOG.md 9.42). The model was mended on 2026-11-28 (Tools/blender/model_prp_riftgate.py).
using UnityEngine;

namespace BeyondSight.Boot
{
    public sealed class RiftGateView : MonoBehaviour
    {
        public enum Look
        {
            Idle,      // waiting: a slow turn
            Preview,   // picked as the entry or the exit of a link that is not confirmed yet: amber, so it is not
                       // mistaken for a working link
            Open,      // the entry or the exit of a working link: fast and intense
            Cooling    // the rift has just been used: dim, almost still
        }

        public int nodeIndex = -1;
        public Look State { get; private set; } = Look.Idle;
        /// <summary>
        /// A link comes out of this gate (it is the exit of an open link, or picked as the exit of one): the light
        /// runs out of the mouth there. At an entry it runs in.
        /// </summary>
        public bool Outward { get; private set; }

        Renderer _swirlA, _swirlB, _edge;   // in the throat's mode _swirlA is the horn and _swirlB the disc that closes it
        bool _throat;
        // Made in Awake, not here. A field initializer runs from the constructor, and Unity forbids making engine
        // objects there: a release Player lets it pass, but the Editor's play mode and a development Player throw
        // "CreateImpl is not allowed to be called from a MonoBehaviour constructor" and every gate then fails
        // (found in the first development build, Evidence/Perf06_Q62dev/player.log).
        MaterialPropertyBlock _mpb;
        float _speed = 0.3f;
        // The tunnel shader's material is made once and shared by every gate: what differs from gate to gate is in
        // the gate's own property block, so nothing is made per gate and nothing leaks when the world is rebuilt.
        static Material _portal;
        static bool _portalTried;
        bool _tunnel;

        static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
        static readonly int ColorId = Shader.PropertyToID("_Color"), DeepId = Shader.PropertyToID("_DeepColor"), LevelId = Shader.PropertyToID("_Level"),
                          FlowId = Shader.PropertyToID("_Flow"), ArmsId = Shader.PropertyToID("_Arms"), TwistId = Shader.PropertyToID("_Twist"),
                          RimId = Shader.PropertyToID("_Rim"), RimFromId = Shader.PropertyToID("_RimFrom"),
                          StretchId = Shader.PropertyToID("_Stretch"), PulsesId = Shader.PropertyToID("_Pulses"),
                          FadeId = Shader.PropertyToID("_DepthFade"), ParallaxId = Shader.PropertyToID("_Parallax"), BackId = Shader.PropertyToID("_Back"),
                         SolidId = Shader.PropertyToID("_Solid"), ZWriteId = Shader.PropertyToID("_ZWrite");

        // The numbers of the tunnel's shape along its depth: how long the filaments are, how many rings there are per
        // unit of depth, how fast it grows dark, how far the painted far end is shifted away from the eye, and how
        // bright the side seen from behind is (the horn's outside).
        struct Shape
        {
            public float stretch, pulses, fade, parallax, back, solid;
            public Shape(float stretch, float pulses, float fade, float parallax, float back, float solid)
            {
                this.stretch = stretch; this.pulses = pulses; this.fade = fade; this.parallax = parallax; this.back = back;
                this.solid = solid;
            }
        }
        // The material's own numbers: with these the flat discs are drawn exactly as they were before the throat.
        static readonly Shape Flat = new Shape(0.9f, 0.8f, 0.6f, 0.16f, 1f, 0f);
        // The throat (Q145 to Q147). Its depth coordinate runs from 0 at the ring to 0.37 at the far end (the logarithm
        // of 0.85 / 1.23), where the flat discs' ran on past 2 towards the axis, so everything per unit of depth is
        // several times the flat numbers: four lengths of filament and five rings a unit of depth, so that about two
        // rings can be on the wall at once. The wall grows dark along its depth faster than the flat discs' (1.6 for
        // 0.6). The horn is real and is not shifted; the disc's painted continuation is. The horn's outside, seen from
        // behind, keeps 0.3 of the light. Both are opaque (Q146: in Q145 the stairs behind a gate showed through the
        // mouth). The disc has the horn's own light (Q147: 0.6 in Q146 left the far end a dark hole from the battle
        // camera) and the wall's burn is as strong again. Seven looks were compared from Q145 and Q146 with -bsPortal
        // (Evidence/art/Throat01_Q147).
        static readonly Shape Horn = new Shape(4f, 5f, 1.6f, 0f, 0.3f, 1f), Far = new Shape(4f, 5f, 1.6f, 0.12f, 1f, 1f);

        // -bsPortal "key=value,..." (once per launch, as -bsLink for the ribbon): the numbers of the throat's look, so
        // that it can be tried from the game camera without a build. Keys: stretch, pulses, fade, back (the horn's
        // outside), parallax (the disc's), twist, rim (the burn at the horn's ring), rimfrom (where it begins, a share
        // of the ring's radius), deep (the disc's share of the horn's light).
        static System.Collections.Generic.Dictionary<string, float> _over;
        static bool _overRead;
        static float P(string key, float v)
        {
            if (!_overRead)
            {
                _overRead = true;
                _over = new System.Collections.Generic.Dictionary<string, float>();
                foreach (var part in (ShotRunner.Arg("-bsPortal") ?? "").Split(','))
                {
                    int eq = part.IndexOf('=');
                    if (eq <= 0 || !float.TryParse(part.Substring(eq + 1).Trim(), System.Globalization.NumberStyles.Float,
                            System.Globalization.CultureInfo.InvariantCulture, out var f)) continue;
                    _over[part.Substring(0, eq).Trim()] = f;
                }
            }
            return _over.TryGetValue(key, out var o) ? o : v;
        }
        static Shape P(Shape s)
        {
            s.stretch = P("stretch", s.stretch); s.pulses = P("pulses", s.pulses); s.fade = P("fade", s.fade);
            s.parallax = P("parallax", s.parallax); s.back = P("back", s.back);
            return s;
        }
        // Red stays low on purpose: with no tone mapping, a colour gets intense by saturating its own hue, not by
        // going towards white.
        static readonly Color Cyan = new Color(0.15f, 0.9f, 0.95f);
        // Amber with hardly any green. The first value (1.0, 0.72, 0.26) was chosen before tone mapping was the
        // default; under ACES it turned the swirls yellow-green (Evidence/art/RiftLookPass04_Q66), which reads as
        // jade. The four states were looked at again on build Q66 after this class was changed in Q63.
        static readonly Color Amber = new Color(1.0f, 0.50f, 0.12f);
        // The light deep down the tunnel: the same hue, far darker and (for cyan) towards blue.
        static readonly Color CyanDeep = new Color(0.02f, 0.14f, 0.28f), AmberDeep = new Color(0.30f, 0.06f, 0.01f);

        void Awake()
        {
            _mpb = new MaterialPropertyBlock();
            _swirlA = Part("SwirlA");
            _swirlB = Part("SwirlB");
            _edge = Part("PortalEdge");
            if (!_portalTried)
            {
                _portalTried = true;
                var shader = Shader.Find("BeyondSight/RiftPortal");
                if (shader != null) _portal = new Material(shader);
            }
            _tunnel = _portal != null && !ShotRunner.Has("-bsRiftSwirl");
            if (_tunnel)
            {
                // The throat (Q145): the horn and the disc that closes it take the flat discs' place; the flat ones stay
                // in the model for -bsRiftFlat (the look of Q129 to Q144) and are not drawn. The dark disc (PortalDisc)
                // would stand across the throat, so it is not drawn either.
                var horn = Part("Throat");
                var deep = Part("Deep");
                _throat = horn != null && deep != null && !ShotRunner.Has("-bsRiftFlat");
                // Whether the surface writes depth is a state of the shader's pass, so it comes from the shared material,
                // not from a gate's property block: the throat is solid and keeps its place among solid things; the flat
                // discs stay what they were.
                if (_portal != null) _portal.SetFloat(ZWriteId, _throat ? 1f : 0f);
                if (_throat)
                {
                    Show(Part("SwirlA"), false);
                    Show(Part("SwirlB"), false);
                    Show(Part("PortalDisc"), false);
                    _swirlA = horn;
                    _swirlB = deep;
                }
                else
                {
                    Show(horn, false);
                    Show(deep, false);
                }
                if (_swirlA != null) _swirlA.sharedMaterial = _portal;
                if (_swirlB != null) _swirlB.sharedMaterial = _portal;
                // Once a launch: what the two discs are (2026-11-28). Builds Q125-Q128 all drew the same fine jagged
                // streaks whatever numbers the shader was given, so the mesh, its UVs and the shader are written to
                // the log; -bsRiftDebug 1..7 has the shader draw one of its own quantities instead of the look.
                if (!_logged)
                {
                    _logged = true;
                    MeshReport(_swirlA);
                    MeshReport(_swirlB);
                    Debug.Log("[RIFT] tunnel shader " + (_portal != null ? _portal.shader.name + " supported=" + _portal.shader.isSupported : "not found")
                              + " throat=" + _throat);
                }
            }
            Apply();
        }

        static void Show(Renderer r, bool on)
        {
            if (r != null) r.gameObject.SetActive(on);
        }

        static bool _logged;
        static readonly int DebugId = Shader.PropertyToID("_Debug");
        static float _debug = -1f;

        // The mesh of one disc of the mouth and its UVs, for the log. A mesh a Player keeps for the graphics card
        // only cannot be read; that is reported too.
        static void MeshReport(Renderer r)
        {
            if (r == null) { Debug.Log("[RIFT] disc not found"); return; }
            string line = "[RIFT] " + r.name + " material=" + (r.sharedMaterial != null ? r.sharedMaterial.name : "none") + " pos=" + r.transform.position.ToString("0.00") + " scale=" + r.transform.lossyScale.ToString("0.00");
            var mf = r.GetComponent<MeshFilter>();
            var mesh = mf != null ? mf.sharedMesh : (r.GetComponent<SkinnedMeshRenderer>() != null ? r.GetComponent<SkinnedMeshRenderer>().sharedMesh : null);
            if (mesh == null) line += " mesh=none";
            else
            {
                // isReadable first (2026-11-29): asking a mesh that is not readable for its uv makes Unity log
                // "Not allowed to access uv on mesh" three times per mesh, six lines in every game's log.
                bool readable = mesh.isReadable;
                line += " mesh=" + mesh.name + " verts=" + mesh.vertexCount + (readable ? " uv0=" + mesh.uv.Length : " uv0=not readable") + " bounds=" + mesh.bounds.size.ToString("0.00");
                try
                {
                    var uv = readable ? mesh.uv : null;
                    if (uv != null && uv.Length > 0)
                    {
                        Vector2 lo = uv[0], hi = uv[0];
                        foreach (var t in uv) { lo = Vector2.Min(lo, t); hi = Vector2.Max(hi, t); }
                        line += " uv range x " + lo.x.ToString("0.###") + ".." + hi.x.ToString("0.###") + " y " + lo.y.ToString("0.###") + ".." + hi.y.ToString("0.###");
                    }
                }
                catch (System.Exception e) { line += " uv not readable (" + e.GetType().Name + ")"; }
            }
            Debug.Log(line);
        }

        Renderer Part(string name)
        {
            foreach (var t in GetComponentsInChildren<Transform>(true))
                if (t.name == name) return t.GetComponent<Renderer>();
            return null;
        }

        public void Set(Look look, bool outward = false)
        {
            if (look == State && outward == Outward) return;
            State = look;
            Outward = outward;
            Apply();
        }

        void Apply()
        {
            float swirl, edge, turn;
            switch (State)
            {
                case Look.Open:    swirl = 1.5f;  edge = 1.5f; _speed = 1.8f; turn = 1.4f; break;
                case Look.Preview: swirl = 0.95f; edge = 1.2f; _speed = 0.9f; turn = 0.7f; break;
                case Look.Cooling: swirl = 0.3f;  edge = 0.25f; _speed = 0.04f; turn = 0.03f; break;
                default:           swirl = 0.85f; edge = 0.8f; _speed = 0.3f; turn = 0.35f; break;
            }
            Color c = State == Look.Preview ? Amber : Cyan;
            if (_tunnel)
            {
                float flow = Outward ? -turn : turn;       // into the mouth at an entry, out of it at an exit
                if (_throat)
                {
                    // The horn and the disc that closes it are one tunnel: the same filaments, the same rings at the same
                    // speed, so that a ring runs from the ring of the mouth down the wall and across the disc. The disc
                    // does not burn at its own edge (it has none: its edge is the join).
                    // The horn's burn is a narrow ring at its rim: with the flat discs' 0.86 it covered most of the wall's
                    // length in Q145, because the radius, which the shader reads, changes slowly along the wall.
                    TunnelLook(_swirlA, c, P("level", swirl), flow, 3f, P("twist", 1.1f), P("rim", 1.0f), P("rimfrom", 0.95f), P(Horn));
                    TunnelLook(_swirlB, c, P("level", swirl) * P("deep", 1.0f), flow, 3f, P("twist", 1.1f), 0f, 0.97f, P(Far));
                }
                else
                {
                    TunnelLook(_swirlA, c, swirl, flow, 3f, 0.5f, 0.8f, 0.86f, Flat);
                    TunnelLook(_swirlB, c, swirl * 0.35f, flow * 1.25f, 2f, -0.6f, 0.12f, 0.97f, Flat);
                }
            }
            else
            {
                Glow(_swirlA, c, swirl);
                Glow(_swirlB, c, swirl * 0.85f);
            }
            Glow(_edge, c, edge);
        }

        void Glow(Renderer r, Color c, float k)
        {
            if (r == null) return;
            r.GetPropertyBlock(_mpb);
            _mpb.SetColor(EmissionId, c * k);
            r.SetPropertyBlock(_mpb);
        }

        // One disc of the tunnel: its brightness, the speed and direction of its flow, how many filaments it has
        // round the mouth and which way the tunnel turns in it, how much its own edge burns (the front disc's
        // edge lies inside the mouth, so it must not show), and the shape of the tunnel along its depth.
        void TunnelLook(Renderer r, Color c, float level, float flow, float arms, float twist, float rim, float rimFrom, Shape s)
        {
            if (r == null) return;
            r.GetPropertyBlock(_mpb);
            _mpb.SetColor(ColorId, c);
            _mpb.SetColor(DeepId, State == Look.Preview ? AmberDeep : CyanDeep);
            _mpb.SetFloat(LevelId, level);
            _mpb.SetFloat(FlowId, flow);
            _mpb.SetFloat(ArmsId, arms);
            _mpb.SetFloat(TwistId, twist);
            _mpb.SetFloat(RimId, rim);
            _mpb.SetFloat(RimFromId, rimFrom);
            _mpb.SetFloat(StretchId, s.stretch);
            _mpb.SetFloat(PulsesId, s.pulses);
            _mpb.SetFloat(FadeId, s.fade);
            _mpb.SetFloat(ParallaxId, s.parallax);
            _mpb.SetFloat(BackId, s.back);
            _mpb.SetFloat(SolidId, s.solid);
            _mpb.SetFloat(DebugId, DebugLevel);
            r.SetPropertyBlock(_mpb);
        }

        // -bsRiftDebug 1..8: the tunnel shader draws one of its own quantities instead of the look (BS_RiftPortal.shader).
        static float DebugLevel
        {
            get
            {
                if (_debug < 0f)
                {
                    var a = ShotRunner.Arg("-bsRiftDebug");
                    _debug = a != null && float.TryParse(a, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var f) ? f : 0f;
                }
                return _debug;
            }
        }

        void Update()
        {
            // Each disc turns about the mouth's normal through its own centre, the two against each other. The gate
            // is placed along the lane's travel direction, so its forward is that normal. The turn is taken in world
            // space: a disc's own local axes are not its normal after the import, and turning about local Y tilted
            // the discs edge-on instead of spinning them (build Q16). With the tunnel the turn shows as the
            // filaments and the rings slowly revolving.
            if (_swirlA == null && _swirlB == null) return;
            // In the throat's mode the horn does not turn (a surface of revolution turns without changing, and its
            // pattern does not move with it); the disc that closes it turns at half speed, which makes its painted far
            // end slide slowly round.
            float w = _speed * (_throat ? 0.5f : 1f);
            Quaternion a = Quaternion.AngleAxis(w * Time.deltaTime * Mathf.Rad2Deg, transform.forward);
            if (_swirlA != null && !_throat) _swirlA.transform.rotation = a * _swirlA.transform.rotation;
            if (_swirlB != null) _swirlB.transform.rotation = Quaternion.Inverse(a) * _swirlB.transform.rotation;
        }
    }
}
