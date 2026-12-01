// Drives SpatialBattlefieldController in the game and draws what the player needs to see of it (AR02; the
// contract of spaces and the interface AR03).
//
// Made by BootEntry when the launch brings head and hands (LaunchContext.SpatialInput). It owns:
//   - the order of one frame: the interface reads the hand's ray first (a button under the ray takes the
//     pinch), then the controller steps (two hands, single-hand picks of pads and gates);
//   - a marker on every pad and rift gate: gold when the active hand's ray is on it, orange when picked;
//   - in the Editor and in development builds, proxies of the hands, the rays, the midpoint and the
//     battlefield's extent, and a text on the screen;
//   - the battle's interface itself (ArBattleInterface): every panel, button and order goes through it.
//
// Spaces (BattlefieldSpace, the contract): markers and proxies have a size in real metres. They are made in the
// scene, under the application root (the battle frame), at the scene place of their room position
// (BattlefieldSpace.ToScene of a LocalToWorld), and are scaled by the inverse of the battlefield's scale: one
// scene metre is the battlefield's scale in real metres. (Under the rig placement itself — the other way to
// keep a real size — Unity's line renderer crashed the batch run, 2026-11-30.) The panels of the interface
// are children of the rig placement, as the contract's rule 2 says.
// It never touches the rules: a pick is handed to the interface.
using System.Collections.Generic;
using BeyondSight.Ar;
using BeyondSight.Boot;
using UnityEngine;

namespace BeyondSight.Spatial
{
    public sealed class SpatialBattlefieldView : MonoBehaviour
    {
        public SpatialBattlefieldController Controller { get; private set; }

        /// <summary>The battle's interface in the room (GlobalHUD, cards, panels, orders).</summary>
        public ArBattleInterface Interface { get; private set; }

        /// <summary>True in a frame where a panel takes the pinch, because it is the nearer thing under the ray.</summary>
        public bool UiTookTheRay { get; private set; }

        /// <summary>
        /// The proxies of the hands, rays and extent (Editor and development builds). Off where there is no graphics
        /// device: a batch run without one crashed in Unity's line renderer while a reflection probe rendered them.
        /// </summary>
        public static bool Proxies = true;

        readonly List<Marker> _markers = new List<Marker>();
        Transform _rp;      // the rig placement: its local space is the room in real metres
        Transform _frame;   // the application root: the scene's own frame, where markers and proxies are made
        Material _jade, _gold, _orange;
        Shader _unlit;                 // what the proxy lines are drawn with (ResolveShader)
        Proxy _left, _right, _mid;
        LineRenderer _box;
        double _flashUntil;
        int _flashTarget = -1;
        bool _flashIsPad;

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
            Interface = gameObject.AddComponent<ArBattleInterface>();
        }

        void Update()
        {
            if (Controller == null || Controller.Source == null) return;
            SpatialInputFrame frame = Controller.Source.Frame;
            double now = Time.timeAsDouble;

            // The interface reads the ray first: a button under it takes the pinch, and the pad behind it is not picked.
            if (Interface != null) Interface.Step(frame, Controller, now);
            // A panel takes the pinch only when it is the nearer: a pad before a panel is still picked.
            UiTookTheRay = Interface != null && Interface.UnderRay
                && (!Controller.Hover.HasValue || Interface.UnderRayDistance <= Controller.HoverDistance);
            Controller.PinchConsumed = UiTookTheRay;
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
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (Proxies) DrawProxies(frame);
#endif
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
            // Two hands take the battlefield: what was picked is let go, so the gesture orders nothing.
            _flashUntil = 0.0;
        }

        // ---- what is made ----

        sealed class Marker
        {
            public bool IsPad;
            public int Index;
            public GameObject Go;
        }

        /// <summary>What the markers and the proxy lines are drawn with; tests lend a finder that has no shader.</summary>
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
            _jade = new Material(_unlit) { color = new Color(0.35f, 0.85f, 0.70f, 0.9f) };
            _gold = new Material(_unlit) { color = new Color(1f, 0.80f, 0.35f, 1f) };
            _orange = new Material(_unlit) { color = new Color(1f, 0.55f, 0.25f, 1f) };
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

        // ---- proxies (Editor and development builds) ----

        sealed class Proxy
        {
            public GameObject Go;
            public Transform Thumb, Index, Pinch;
            public LineRenderer Ray;
        }

        Proxy MakeProxy(string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_frame, false);
            var p = new Proxy { Go = go, Thumb = Part(go, 0.006f), Index = Part(go, 0.006f), Pinch = Part(go, 0.009f) };
            // The ray is a line of its own under the application root, not under the proxy (which is scaled 1/k):
            // a line renderer under a transform of another scale than one crashed the batch run's null graphics device.
            p.Ray = MakeLine(_frame, new Color(0.4f, 0.9f, 1f, 0.9f));
            return p;
        }

        static Transform Part(GameObject parent, float size)
        {
            var s = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.Destroy(s.GetComponent<Collider>());
            s.transform.SetParent(parent.transform, false);
            s.transform.localScale = Vector3.one * size * 2f;
            return s.transform;
        }

        LineRenderer MakeLine(Transform parent, Color color)
        {
            var line = new GameObject("Line").AddComponent<LineRenderer>();
            line.transform.SetParent(parent, false);
            // World space under the application root, as in AR02: under the rig placement (scale 1/k) the batch run's
            // null graphics device crashed in Unity's line renderer (2026-11-30). Positions come from the room through ToScene.
            line.useWorldSpace = true;
            line.positionCount = 0;
            line.startWidth = 0.0025f;
            line.endWidth = 0.0025f;
            line.material = new Material(_unlit != null ? _unlit : ResolveShader()) { color = color };
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            return line;
        }

        void DrawProxies(SpatialInputFrame frame)
        {
            var left = frame.Left; var right = frame.Right;
            PlaceProxy(ref _left, "LeftHand", left);
            PlaceProxy(ref _right, "RightHand", right);
            if (_left != null) RayOf(_left, left);
            if (_right != null) RayOf(_right, right);
            if (_mid == null) _mid = MakeProxy("Midpoint");
            if (_box == null) _box = MakeLine(_frame, new Color(1f, 0.95f, 0.85f, 0.5f));
            Bounds b = BattlefieldSpace.LocalBounds;
            Vector3[] c =
            {
                new Vector3(b.min.x, b.min.y, b.min.z), new Vector3(b.max.x, b.min.y, b.min.z),
                new Vector3(b.max.x, b.min.y, b.max.z), new Vector3(b.min.x, b.min.y, b.max.z),
                new Vector3(b.min.x, b.max.y, b.min.z), new Vector3(b.max.x, b.max.y, b.min.z),
                new Vector3(b.max.x, b.max.y, b.max.z), new Vector3(b.min.x, b.max.y, b.max.z),
            };
            for (int i = 0; i < 8; i++) c[i] = Controller.Space.ToScene(Controller.Space.LocalToWorld(c[i]));
            // Two squares, bottom and top; the LineRenderer draws each run of points as one line.
            Vector3[] loop = { c[0], c[1], c[2], c[3], c[0], c[4], c[5], c[6], c[7], c[4] };
            _box.loop = false;
            _box.positionCount = loop.Length;
            _box.SetPositions(loop);
            _mid.Go.SetActive(Controller.Gesture.TwoHandsAtWork);
            if (Controller.Gesture.TwoHandsAtWork) _mid.Pinch.position = Controller.Space.ToScene(Controller.Gesture.Midpoint);
        }

        void PlaceProxy(ref Proxy p, string name, HandState h)
        {
            if (p == null) p = MakeProxy(name);
            p.Go.SetActive(h.Tracked);
            if (!h.Tracked) { p.Ray.positionCount = 0; return; }
            // Real metres in the scene: the proxy is scaled by the inverse of the battlefield's scale and its parts take scene positions.
            p.Go.transform.localScale = Vector3.one / Mathf.Max(0.0001f, Controller.Space.Scale);
            p.Go.transform.position = Vector3.zero;
            p.Thumb.position = Controller.Space.ToScene(h.ThumbTip);
            p.Index.position = Controller.Space.ToScene(h.IndexTip);
            p.Pinch.position = Controller.Space.ToScene(h.PinchPoint);
        }

        void RayOf(Proxy p, HandState h)
        {
            if (!h.RayValid) { p.Ray.positionCount = 0; return; }
            p.Ray.positionCount = 2;
            p.Ray.SetPosition(0, Controller.Space.ToScene(h.AimPose.position));
            p.Ray.SetPosition(1, Controller.Space.ToScene(h.AimPose.position + h.AimPose.rotation * Vector3.forward * 2f));
        }

        void OnGUI()
        {
            if (Controller == null || !Controller.Source.IsSimulated) return;
            string text = "SPATIAL SIMULATOR - SIMULATED, not a device\n" + Controller.Status + " | ui " +
                (Interface != null && Interface.Hovered != null ? Interface.Hovered.Name : "-") + "\n" +
                "F1 left hand  F2 right hand  F3 both  F4 head   mouse: move   hold Shift: pinch (keep it held to confirm)   [ ] depth\n" +
                "both: T Y separation  G H turn   head: W A S D, Q E, hold right mouse to look\n" +
                "F5 lose left  F6 lose right  F7/F9 lose all  F8/F10 restore   F12 place again";
            var r = new Rect(12f, 12f, 900f, 128f);
            GUI.color = new Color(0f, 0f, 0f, 0.6f); GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = Color.white; GUI.Label(r, text);
        }
    }
}
