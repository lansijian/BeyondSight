// The spatial battlefield on the screen (AR02, 2026-11-30; one pointer since AR03-H2, 2026-12-01): the bridge between
// the input source and the room. It makes the space, the controller, the markers on the pads and the rift gates, and
// the interface; every frame it hands one SpatialInputFrame to both.
//
// The markers stand on the pads and the gates at four places and scales, in the scene and as the eye sees them
// (BattlefieldSpace, the contract): a marker is a child of the application root, at ToScene(LocalToWorld(pad)), with
// a size in scene metres that is the real size (real metres ÷ the battlefield's scale).
//
// The ray is drawn once: on a device by the SDK's own interactor (ThreeDofRayInteractor, the official ray and cursor
// of the Station Pro), in the simulator by one line of the game's (there is no SDK there). There are no hand proxies
// any more: no hands in this build.
using BeyondSight.Boot;
using UnityEngine;

namespace BeyondSight.Spatial
{
    public sealed class SpatialBattlefieldView : MonoBehaviour
    {
        public SpatialBattlefieldController Controller { get; private set; }

        /// <summary>The interface in the room (made in Awake).</summary>
        public Ar.ArBattleInterface Interface { get; private set; }

        /// <summary>True when the interface's panel stood under the ray before the pad behind it: that press is the panel's.</summary>
        public bool UiTookTheRay { get; private set; }

        Material _jade, _gold, _orange;
        Shader _unlit;                 // what the simulator's ray line is drawn with (ResolveShader)
        readonly System.Collections.Generic.List<Marker> _markers = new System.Collections.Generic.List<Marker>();
        readonly System.Collections.Generic.List<Material> _owned = new System.Collections.Generic.List<Material>();
        Transform _rp, _frame;
        double _flashUntil;
        int _flashTarget;
        bool _flashIsPad;
        LineRenderer _ray;

        void Awake()
        {
            var config = new SpatialConfig();
            var space = new BattlefieldSpace(LaunchContext.RigPlacement).Install();
            Controller = new SpatialBattlefieldController(space, config, LaunchContext.SpatialInput);
            Controller.Selected += OnSelected;
            Controller.ManipulationBegun += OnManipulation;
            _rp = LaunchContext.RigPlacement != null ? LaunchContext.RigPlacement : transform;
            _frame = LaunchContext.AppRoot != null ? LaunchContext.AppRoot : transform;
            MakeMaterials();
            MakeMarkers();
            Interface = gameObject.AddComponent<Ar.ArBattleInterface>();
            // The operation ray where the game has to draw it itself: the simulator. Not without a graphics device:
            // a line renderer drawn by the null device of a batch run crashes Unity (2026-12-01, the test run of this day).
            if (Controller.Source != null && Controller.Source.IsSimulated && LinesDraw) _ray = MakeLine(_frame, new Color(0.4f, 0.9f, 1f, 0.9f));
        }

        void Update()
        {
            if (Controller == null || Controller.Source == null) return;
            SpatialInputFrame frame = Controller.Source.Frame;
            double now = Time.timeAsDouble;

            // The interface reads the ray first: a button under it takes the press, and the pad behind it is not picked.
            if (Interface != null) Interface.Step(frame, Controller, now);
            // A panel takes the press only when it is the nearer: a pad before a panel is still picked. A card being
            // dragged keeps the press whatever the ray is over now.
            UiTookTheRay = Interface != null && Interface.UnderRay
                && (!Controller.Hover.HasValue || Interface.UnderRayDistance <= Controller.HoverDistance);
            Controller.PointerConsumed = UiTookTheRay || (Interface != null && Interface.DraggingCard);
            Controller.Step(frame, now);

            // Markers keep their size in real metres (between half and double when the battlefield is resized).
            float k = Mathf.Clamp(Controller.Space.Scale / Mathf.Max(0.0001f, Controller.InitialScale), 0.5f, 2f);
            float scale = Mathf.Max(0.0001f, Controller.Space.Scale);
            foreach (var m in _markers)
            {
                bool hover = Controller.Hover.HasValue && Controller.Hover.Value.IsPad == m.IsPad && Controller.Hover.Value.Index == m.Index;
                bool flash = now < _flashUntil && _flashIsPad == m.IsPad && _flashTarget == m.Index;
                // The pad's place in the scene, and a size in scene metres that is the real size: real metres ÷ the battlefield's scale.
                m.Go.transform.position = Controller.Space.ToScene(Controller.Space.LocalToWorld(m.IsPad ? SpatialTarget.Pad(m.Index) : SpatialTarget.Gate(m.Index)));
                m.Go.GetComponent<Renderer>().sharedMaterial = flash ? _orange : hover ? _gold : _jade;
                m.Go.transform.localScale = Vector3.one * (hover || flash ? 0.024f : 0.016f) * k / scale;
            }
            if (_ray != null) DrawRay(frame);
            if (Interface != null) Interface.LateStep(frame, Controller);
        }

        void OnSelected(SpatialTarget target)
        {
            _flashUntil = Time.timeAsDouble + 1.5;
            _flashTarget = target.Index;
            _flashIsPad = target.IsPad;
            if (Interface != null) Interface.Pick(target);
        }

        void OnManipulation()
        {
            // The battlefield is being dragged: what was picked is let go, so the drag orders nothing.
            _flashUntil = 0.0;
            if (Interface != null) Interface.LetGo();
        }

        /// <summary>Whether lines can be drawn at all: false in a batch run without a graphics device.</summary>
        public static bool LinesDraw => SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null;

        void OnDestroy()
        {
            foreach (Material m in _owned) if (m != null) Destroy(m);
        }

        // ---- what is made ----

        sealed class Marker
        {
            public bool IsPad;
            public int Index;
            public GameObject Go;
        }

        /// <summary>What the markers and the ray line are drawn with; tests lend a finder that has no shader.</summary>
        public static System.Func<string, Shader> FindShader = Shader.Find;

        /// <summary>
        /// The pipeline's Unlit is in a build only when a material of the build uses it or it is among the always
        /// included shaders (the XR stage puts it there, XRStageSetup.Configure); no material of this project does.
        /// Sprites/Default is in every build. On the device of 2026-12-01 the finder gave null: Awake stopped at the
        /// first marker material, and neither the markers nor the interface were made (Evidence/ar03/device_h1).
        /// Returns null only when there is nothing to draw with; the caller goes on and the interface is made all the same.
        /// </summary>
        public static Shader ResolveShader()
        {
            Shader unlit = FindShader("Universal Render Pipeline/Unlit");
            if (unlit != null) return unlit;
            Shader sprite = FindShader("Sprites/Default");
            Debug.LogWarning("[SPATIAL] the pipeline's Unlit shader is not in this build: the markers are drawn with " +
                             (sprite != null ? "Sprites/Default" : "nothing") + ".");
            return sprite;
        }

        void MakeMaterials()
        {
            // Never throws: after it come the markers and the interface, and without those the battlefield cannot be placed.
            _unlit = ResolveShader();
            if (_unlit == null) return;
            _jade = Own(new Color(0.35f, 0.85f, 0.70f, 0.9f));
            _gold = Own(new Color(1f, 0.80f, 0.35f, 1f));
            _orange = Own(new Color(1f, 0.55f, 0.25f, 1f));
        }

        Material Own(Color colour)
        {
            var m = new Material(_unlit) { color = colour };
            _owned.Add(m);
            return m;
        }

        void MakeMarkers()
        {
            for (int i = 0; i < SpatialTarget.PadCount; i++) _markers.Add(MakeMarker(true, i));
            for (int i = 0; i < SpatialTarget.GateCount; i++) _markers.Add(MakeMarker(false, i));
        }

        Marker MakeMarker(bool isPad, int index)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = (isPad ? "PadMarker" : "GateMarker") + index;
            Destroy(go.GetComponent<Collider>());
            go.GetComponent<Renderer>().sharedMaterial = _jade;
            go.transform.SetParent(_frame, false);
            return new Marker { IsPad = isPad, Index = index, Go = go };
        }

        LineRenderer MakeLine(Transform parent, Color color)
        {
            var line = new GameObject("PointerRay").AddComponent<LineRenderer>();
            line.transform.SetParent(parent, false);
            // World space under the application root (unit scale): a line renderer under a transform of another scale
            // than one crashed the batch run's null graphics device (2026-11-30). Positions come from the room through ToScene.
            line.useWorldSpace = true;
            line.positionCount = 0;
            line.startWidth = 0.0025f;
            line.endWidth = 0.0025f;
            if (_unlit != null) { line.material = new Material(_unlit) { color = color }; _owned.Add(line.material); }
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            return line;
        }

        /// <summary>The simulator's ray: from the pointer's origin to what it meets — a button, a pad, or three metres of air.</summary>
        void DrawRay(SpatialInputFrame frame)
        {
            PointerState p = frame.Pointer;
            bool drag = Interface != null && Interface.DraggingCard;
            if (!p.Tracked || !p.RayValid || (UiTookTheRay && !drag))
            {
                _ray.positionCount = 0;
                return;
            }
            Ray ray = p.ToRay();
            float length = Controller.HoverDistance;
            if (float.IsInfinity(length)) length = 3f;
            Vector3 a = Controller.Space.ToScene(ray.origin), b = Controller.Space.ToScene(ray.origin + ray.direction * length);
            _ray.positionCount = 2;
            _ray.SetPosition(0, a);
            _ray.SetPosition(1, b);
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // The simulator's overlay (Editor and development builds): what the controller says.
        string _overlay;
        public string Overlay => _overlay;

        void OnGUI()
        {
            if (Controller == null) return;
            PointerState p = Controller.Source != null ? Controller.Source.Frame.Pointer : default;
            _overlay = Controller.Status + " | pointer " + (p.Tracked ? "tracked" : "lost") + (p.RayValid ? " ray" : " no ray") + (p.PrimaryHeld ? " held" : "")
                       + " | hover " + (Controller.Hover.HasValue ? Controller.Hover.Value.Name : "-") + " | ui " + UiTookTheRay
                       + (Interface != null ? " | card " + Interface.ArmedCard + (Interface.DraggingCard ? " dragging" : "") : "");
            GUI.Label(new Rect(12f, 12f, 900f, 24f), _overlay);
        }
#endif
    }
}
