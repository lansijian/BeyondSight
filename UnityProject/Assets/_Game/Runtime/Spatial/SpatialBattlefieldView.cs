// The spatial battlefield on the screen (AR02, 2026-11-30; the pointer since AR03-H2, the project's own ray since
// AR03-H3, 2026-12-01): the bridge between the input source and the room. It makes the space, the controller, the
// markers on the pads and the rift gates, the interface and THE RAY; every frame it hands one SpatialInputFrame to
// all of them, in one order:
//
//   the controller's hover (this frame's ray) → the interface (reads the ray, the button, decides whether a panel is
//   nearer than the pad behind it) → the controller's step (the click, by that decision) → the markers → the ray.
//
// The markers stand on the pads and the gates, in the scene and as the eye sees them (BattlefieldSpace, the contract):
// a marker is a child of the application root, at ToScene(LocalToWorld(pad)), with a size in scene metres that is the
// real size (real metres ÷ the battlefield's scale).
//
// THE RAY is the game's own, on a device as in the simulator: one cyan line from the pointer's origin to what it meets
// — a panel's surface, a pad, a gate, or two and a half metres of air — with a small bright cursor at its end. It is
// drawn from the same PointerState the interface and the controller read in the same frame, through the same
// ToScene the markers go through, so what is drawn is what is hit. It does not sleep and it is not hidden over a
// panel (H2 left the ray to the SDK's interactor, which the user never saw on the device); it is hidden only when the
// pointer gives no ray, and then the tray says so. The SDK's own ray visuals are switched off by the device source.
using BeyondSight.Boot;
using UnityEngine;

namespace BeyondSight.Spatial
{
    public sealed class SpatialBattlefieldView : MonoBehaviour
    {
        public SpatialBattlefieldController Controller { get; private set; }

        /// <summary>The interface in the room (made in Awake).</summary>
        public Ar.ArBattleInterface Interface { get; private set; }

        /// <summary>
        /// True when the ray's one target is a button of the interface: one is under the ray and no pad or gate stands
        /// nearer along it. It is the interface's own decision (made before any order, from this frame's hover and this
        /// frame's ray); the controller's click and the ray's end are made from the same one.
        /// </summary>
        public bool UiTookTheRay { get; private set; }

        // the ray, for tests and the overlay
        /// <summary>True when the ray is drawn this frame (the pointer gives a ray).</summary>
        public bool RayDrawn { get; private set; }
        /// <summary>Where the ray ends, in the room (tracking space), and how long it is in real metres.</summary>
        public Vector3 RayEnd { get; private set; }
        public float RayLength { get; private set; }
        /// <summary>What the ray ends on: a button, a pad or a gate, or air.</summary>
        public string RayEndsOn { get; private set; } = "";

        Material _jade, _gold, _orange, _rayLine, _rayCursor;
        Shader _unlit;
        readonly System.Collections.Generic.List<Material> _owned = new System.Collections.Generic.List<Material>();
        readonly System.Collections.Generic.List<Marker> _markers = new System.Collections.Generic.List<Marker>();
        Transform _rp, _frame;
        double _flashUntil;
        int _flashTarget;
        bool _flashIsPad;
        LineRenderer _ray;
        GameObject _cursor;

        /// <summary>Whether lines can be drawn at all: false in a batch run without a graphics device (a line renderer drawn by the null device crashes Unity).</summary>
        public static bool LinesDraw => SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null;

        void Awake()
        {
            var config = new SpatialConfig();
            var space = new BattlefieldSpace(LaunchContext.RigPlacement).Install();
            Controller = new SpatialBattlefieldController(space, config, LaunchContext.SpatialInput);
            Controller.Selected += OnSelected;
            _rp = LaunchContext.RigPlacement != null ? LaunchContext.RigPlacement : transform;
            _frame = LaunchContext.AppRoot != null ? LaunchContext.AppRoot : transform;
            Shader shader = ResolveShader();
            MakeMaterials(shader);
            MakeMarkers();
            Interface = gameObject.AddComponent<Ar.ArBattleInterface>();
            if (LinesDraw) MakeRay(shader);
        }

        void Update()
        {
            if (Controller == null || Controller.Source == null) return;
            SpatialInputFrame frame = Controller.Source.Frame;   // read once a frame; everything below reads this one
            double now = Time.timeAsDouble;

            // 1. This frame's ray against the pads and the gates.
            Controller.UpdateHover(frame);
            // 2. The interface: the ray against the panels, the button's press, the drag.
            if (Interface != null) Interface.Step(frame, Controller, now);
            // 3. One ray, one target (AR03-H4): the interface has decided whether a button is the target (it stands under
            //    the ray and nothing of the battlefield is nearer along it). If so, that press is the button's and no
            //    pad behind it is picked; else the press is the battlefield's and no button is pressed. A card being
            //    dragged keeps the press whatever the ray is over now. While the upgrade, the result or the pause menu
            //    is up, the battlefield gets nothing at all.
            UiTookTheRay = Interface != null && Interface.UiTookTheRay;
            Controller.PointerConsumed = UiTookTheRay || (Interface != null && (Interface.DraggingCard || Interface.BattlefieldBlocked));
            Controller.Step(frame, now);
            // 4. The drag's hologram follows the ray (the interface, after the controller's hover).
            if (Interface != null) Interface.LateStep(frame, Controller);

            // Markers keep their size in real metres.
            float scale = Mathf.Max(0.0001f, Controller.Space.Scale);
            foreach (var m in _markers)
            {
                bool hover = Controller.Hover.HasValue && Controller.Hover.Value.IsPad == m.IsPad && Controller.Hover.Value.Index == m.Index;
                bool flash = now < _flashUntil && _flashIsPad == m.IsPad && _flashTarget == m.Index;
                // The pad's place in the scene, and a size in scene metres that is the real size: real metres ÷ the battlefield's scale.
                m.Go.transform.position = Controller.Space.ToScene(Controller.Space.LocalToWorld(m.IsPad ? SpatialTarget.Pad(m.Index) : SpatialTarget.Gate(m.Index)));
                m.Go.GetComponent<Renderer>().sharedMaterial = flash ? _orange : hover ? _gold : _jade;
                m.Go.transform.localScale = Vector3.one * (hover || flash ? 0.024f : 0.016f) / scale;
            }
            DrawRay(frame);
            var live = Battle.BattleController.Live;
            if (live != null && Interface != null)
                live.ArIndicators(Interface, Controller.Space.ToSceneRay(frame.Pointer.ToRay()), scale, Controller.State == PlacementState.Placed);
        }

        void OnSelected(SpatialTarget target)
        {
            _flashUntil = Time.timeAsDouble + 1.5;
            _flashTarget = target.Index;
            _flashIsPad = target.IsPad;
            if (Interface != null) Interface.Pick(target);
        }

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

        /// <summary>What the markers and the ray are drawn with; tests lend a finder that has no shader.</summary>
        public static System.Func<string, Shader> FindShader = Shader.Find;

        /// <summary>
        /// The pipeline's Unlit is in a build only when a material of the build uses it or it is among the always
        /// included shaders (the XR stage puts it there, XRStageSetup.Configure); no material of this project does.
        /// Sprites/Default is in every build. On the device of 2026-12-01 the finder gave null: Awake stopped at the
        /// first marker material, and neither the markers nor the interface were made. Returns null only when there is
        /// nothing to draw with; the caller goes on and the interface is made all the same.
        /// </summary>
        public static Shader ResolveShader()
        {
            Shader unlit = FindShader("Universal Render Pipeline/Unlit");
            if (unlit != null) return unlit;
            Shader sprite = FindShader("Sprites/Default");
            Debug.LogWarning("[SPATIAL] the pipeline's Unlit shader is not in this build: the markers and the ray are drawn with " +
                             (sprite != null ? "Sprites/Default" : "nothing") + ".");
            return sprite;
        }

        void MakeMaterials(Shader shader)
        {
            // Never throws: after it come the markers and the interface, and without those the battlefield cannot be used.
            if (shader == null) return;
            _unlit = shader;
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

        /// <summary>
        /// The ray and its cursor: world-space objects under the application root (the scene, at unit scale — never under
        /// the scaled rig, where a line renderer crashed the batch run). Their widths and sizes are set every frame in
        /// scene metres from real metres, so that the inverse transform of the rig (BattlefieldSpace) does not shrink or
        /// blow them up: the scene is the battlefield's own frame, where a real metre is 1 ÷ scale of the room.
        /// </summary>
        void MakeRay(Shader shader)
        {
            var line = new GameObject("PointerRay").AddComponent<LineRenderer>();
            line.transform.SetParent(_frame, false);
            line.useWorldSpace = true;
            line.positionCount = 0;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            _ray = line;
            _cursor = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            _cursor.name = "PointerCursor";
            Destroy(_cursor.GetComponent<Collider>());
            _cursor.transform.SetParent(_frame, false);
            if (shader == null) { _ray.enabled = false; _cursor.SetActive(false); return; }
            _rayLine = new Material(shader) { color = new Color(0.30f, 0.95f, 1f, 0.95f) };
            _owned.Add(_rayLine);
            _ray.material = _rayLine;
            _rayCursor = new Material(shader) { color = new Color(1f, 0.84f, 0.45f, 1f) };
            _owned.Add(_rayCursor);
            _cursor.GetComponent<Renderer>().sharedMaterial = _rayCursor;
            Debug.Log("[AR] the game's own ray made (line + cursor, " + shader.name + ") under " + _frame.name);
        }

        /// <summary>
        /// The ray of this frame: from the pointer's origin to the first thing it meets, by the same distances the hits
        /// were made with. Where it ends is found whether or not anything can be drawn (a batch run has no graphics
        /// device); the line and the cursor are drawn only where there is one.
        /// </summary>
        void DrawRay(SpatialInputFrame frame)
        {
            PointerState p = frame.Pointer;
            bool lost = Interface == null || Interface.PointerLost || !p.Tracked || !p.RayValid;
            RayDrawn = false;
            if (lost)
            {
                RayEndsOn = "";
                RayLength = 0f;
                if (_ray == null) return;
                _ray.positionCount = 0;
                _cursor.SetActive(false);
                return;
            }
            Ray ray = p.ToRay();
            float length = float.PositiveInfinity;
            string on = "air";
            // The ray ends on its one target: the button that took the ray, else the pad or the gate, else air.
            if (Interface.UiTookTheRay) { length = Interface.UnderRayDistance; on = "button " + Interface.HoveredButton; }
            else if (Controller.Hover.HasValue) { length = Controller.HoverDistance; on = Controller.Hover.Value.Name; }
            if (float.IsInfinity(length) || length <= 0.001f) length = 2.5f;
            RayEnd = ray.origin + ray.direction * length;
            RayLength = length;
            RayEndsOn = on;
            if (_ray == null) return;
            Vector3 a = Controller.Space.ToScene(ray.origin), b = Controller.Space.ToScene(RayEnd);
            float scale = Mathf.Max(0.0001f, Controller.Space.Scale);
            _ray.startWidth = _ray.endWidth = 0.004f / scale;          // 4 mm in the room
            _ray.positionCount = 2;
            _ray.SetPosition(0, a);
            _ray.SetPosition(1, b);
            bool hit = on != "air";
            _cursor.SetActive(true);
            _cursor.transform.position = b;
            _cursor.transform.localScale = Vector3.one * (hit ? 0.016f : 0.010f) / scale;   // 16 mm / 10 mm in the room
            _rayCursor.color = hit ? new Color(1f, 0.84f, 0.45f, 1f) : new Color(0.30f, 0.95f, 1f, 0.9f);
            RayDrawn = true;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // The simulator's overlay (Editor and development builds): what the controller and the ray say.
        string _overlay;
        public string Overlay => _overlay;

        void OnGUI()
        {
            if (Controller == null) return;
            PointerState p = Controller.Source != null ? Controller.Source.Frame.Pointer : default;
            _overlay = Controller.Status + " | pointer " + (p.Tracked ? "tracked" : "lost") + (p.RayValid ? " ray" : " no ray") + (p.PrimaryHeld ? " held" : "")
                       + " | hover " + (Controller.Hover.HasValue ? Controller.Hover.Value.Name : "-") + " | ray -> " + RayEndsOn + " " + RayLength.ToString("0.00") + " m"
                       + (Interface != null ? " | card " + Interface.ArmedCard + (Interface.DraggingCard ? " dragging" : "") + " | tray " + (Interface.TrayLocked ? "held still" : Interface.TrayFollow.Moving ? "following" : "before the eyes") : "");
            GUI.Label(new Rect(12f, 12f, 1100f, 24f), _overlay);
        }
#endif
    }
}
