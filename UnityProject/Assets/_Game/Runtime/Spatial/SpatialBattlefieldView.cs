// Drives SpatialBattlefieldController in the game and draws what the player needs to see of it (AR02).
//
// Made by BootEntry when the launch brings head and hands (LaunchContext.SpatialInput). It owns:
//   - the panel of orders, in XR space in front of the player: confirm the placement, place again, the
//     initial scale, cancel — picked with a hand's ray and a pinch, by ray and sphere, no UI system needed;
//   - a marker on every pad and rift gate: gold when the active hand's ray is on it, orange when picked;
//   - in the Editor and in development builds, simple proxies of the hands, the rays, the midpoint and the
//     battlefield's extent, and a line of text on the screen.
// It never touches the rules and never sends a command: picking a pad or a gate is reported (Selected),
// what to do with a pick is the interface's work (AR03).
using System.Collections.Generic;
using BeyondSight.Boot;
using UnityEngine;

namespace BeyondSight.Spatial
{
    public sealed class SpatialBattlefieldView : MonoBehaviour
    {
        public SpatialBattlefieldController Controller { get; private set; }

        readonly List<Marker> _markers = new List<Marker>();
        readonly List<Button> _buttons = new List<Button>();
        Transform _panel;
        TextMesh _status;
        Proxy _left, _right, _mid;
        LineRenderer _leftRay, _rightRay, _box;
        Material _jade, _gold, _orange, _panelMat, _proxy;
        Font _font;
        double _flashUntil;
        int _flashTarget = -1;
        bool _flashIsPad;

        void Awake()
        {
            var config = new SpatialConfig();
            var space = new BattlefieldSpace(LaunchContext.RigPlacement, null).Install();
            Controller = new SpatialBattlefieldController(space, config, LaunchContext.SpatialInput);
            Controller.Selected += OnSelected;
            MakeMaterials();
            MakeMarkers();
            MakePanel();
        }

        void Update()
        {
            if (Controller == null || Controller.Source == null) return;
            SpatialInputFrame frame = Controller.Source.Frame;
            double now = Time.timeAsDouble;

            // The panel reads the pinch first: a pinch used on a button does not also confirm or pick.
            Controller.PinchConsumed = StepPanel(frame);
            Controller.Step(frame, now);

            foreach (var m in _markers)
            {
                bool hover = Controller.Hover.HasValue && Controller.Hover.Value.IsPad == m.IsPad && Controller.Hover.Value.Index == m.Index;
                bool flash = now < _flashUntil && _flashIsPad == m.IsPad && _flashTarget == m.Index;
                m.Go.transform.position = Controller.Space.LocalToWorld(m.IsPad ? SpatialTarget.Pad(m.Index) : SpatialTarget.Gate(m.Index));
                m.Go.GetComponent<Renderer>().sharedMaterial = flash ? _orange : hover ? _gold : _jade;
                float size = (hover || flash ? 0.02f : 0.012f);
                m.Go.transform.localScale = Vector3.one * size * 2f;
            }
            if (_status != null) _status.text = "SIMULATED - not a device\n" + Controller.Status + "\n" + (LaunchContext.SessionStatus ?? "");
            if (_status != null && !Controller.Source.IsSimulated) _status.text = Controller.Status + "\n" + (LaunchContext.SessionStatus ?? "");
            PlacePanel(frame);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            DrawProxies(frame);
#endif
        }

        void OnSelected(SpatialTarget target)
        {
            _flashUntil = Time.timeAsDouble + 1.5;
            _flashTarget = target.Index;
            _flashIsPad = target.IsPad;
        }

        // ---- the panel ----

        bool StepPanel(SpatialInputFrame frame)
        {
            HandState hand = frame.Hand(Controller.Gesture.ActiveHand);
            bool consumed = false;
            foreach (var b in _buttons)
            {
                b.Go.SetActive(b.Show(Controller));
                if (!b.Go.activeSelf) continue;
                bool hover = hand.Tracked && hand.RayValid && Hit(hand, b.Go.transform.position, 0.04f);
                b.Go.transform.localScale = Vector3.one * (hover ? 1.15f : 1f);
                b.Image.material = hover ? _gold : _panelMat;
                if (hover && hand.PinchDown && !consumed)
                {
                    b.Order(Controller);
                    consumed = true;
                }
            }
            return consumed;
        }

        void PlacePanel(SpatialInputFrame frame)
        {
            if (_panel == null) return;
            // Above the battlefield's far-left corner, turned to the player.
            Bounds b = BattlefieldSpace.LocalBounds;
            Vector3 corner = new Vector3(b.min.x, b.max.y + 0.12f / Mathf.Max(0.01f, Controller.Space.Scale), b.max.z);
            _panel.position = Controller.Space.LocalToWorld(corner);
            Vector3 toHead = frame.Head.Position - _panel.position;
            toHead.y = 0f;
            if (toHead.sqrMagnitude > 0.001f) _panel.rotation = Quaternion.LookRotation(toHead.normalized, Vector3.up);
        }

        static bool Hit(HandState hand, Vector3 centre, float radius)
        {
            Ray ray = hand.AimPose.ToRay();
            Vector3 along = centre - ray.origin;
            float t = Vector3.Dot(along, ray.direction);
            return t > 0f && (along - ray.direction * t).magnitude <= radius;
        }

        // ---- what is made ----

        sealed class Marker
        {
            public bool IsPad;
            public int Index;
            public GameObject Go;
        }

        sealed class Button
        {
            public string Label;
            public System.Func<SpatialBattlefieldController, bool> Show;
            public System.Action<SpatialBattlefieldController> Order;
            public GameObject Go;
            public MeshRenderer Image;
        }

        void MakeMaterials()
        {
            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
            _jade = new Material(unlit) { color = new Color(0.35f, 0.85f, 0.70f, 0.9f) };
            _gold = new Material(unlit) { color = new Color(1f, 0.80f, 0.35f, 1f) };
            _orange = new Material(unlit) { color = new Color(1f, 0.55f, 0.25f, 1f) };
            _panelMat = new Material(unlit) { color = new Color(0.05f, 0.22f, 0.25f, 0.85f) };
            _proxy = new Material(unlit) { color = new Color(1f, 0.95f, 0.85f, 0.8f) };
            if (unlit == null) Debug.LogError("[SPATIAL] the Unlit shader of the pipeline was not found");
        }

        /// <summary>A font for the 3D text: the system's, else Unity's own (an explicit test: Unity objects are not plain nulls).</summary>
        Font Font_
        {
            get
            {
                if (_font != null) return _font;
                // Unity's own font: it is on every platform the game is built for (a system font is not, and the
                // one this asked for first came back as an object TextMesh would not take).
                Font font = null;
                try { font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); } catch { font = null; }
                if (font == null)
                {
                    try { font = Resources.GetBuiltinResource<Font>("Arial.ttf"); } catch { font = null; }
                }
                if (font == null) Debug.LogError("[SPATIAL] no font for the spatial panel's text");
                _font = font;
                return font;
            }
        }

        void MakeMarkers()
        {
            for (int i = 0; i < SpatialTarget.PadCount; i++) _markers.Add(MakeMarker(true, i));
            for (int i = 0; i < SpatialTarget.GateCount; i++) _markers.Add(MakeMarker(false, i));
        }

        Marker MakeMarker(bool isPad, int index)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = (isPad ? "Pad" : "Gate") + index;
            Destroy(go.GetComponent<Collider>());
            go.GetComponent<Renderer>().sharedMaterial = _jade;
            go.transform.SetParent(LaunchContext.AppRoot != null ? LaunchContext.AppRoot : transform, false);
            return new Marker { IsPad = isPad, Index = index, Go = go };
        }

        void MakePanel()
        {
            _panel = new GameObject("SpatialPanel").transform;
            _panel.SetParent(LaunchContext.AppRoot != null ? LaunchContext.AppRoot : transform, false);
            float x = 0f;
            AddButton("Confirm place", c => c.State == PlacementState.PlacementPreview, c => c.Confirm(), ref x);
            AddButton("Place again", c => c.State != PlacementState.PlacementPreview && c.State != PlacementState.WaitingForTracking, c => c.Replace(), ref x);
            AddButton("Reset scale", c => c.State == PlacementState.Placed || c.State == PlacementState.Manipulating, c => c.ResetScale(), ref x);
            AddButton("Cancel", c => c.State == PlacementState.Manipulating || c.State == PlacementState.PlacementPreview, c => c.Cancel(), ref x);
            var status = new GameObject("Status");
            status.transform.SetParent(_panel, false);
            status.transform.localPosition = new Vector3(0f, 0.05f, 0f);
            status.transform.localScale = Vector3.one * 0.01f;
            _status = status.AddComponent<TextMesh>();
            _status.font = Font_;
            _status.fontSize = 24;
            _status.characterSize = 0.6f;
            _status.anchor = TextAnchor.LowerCenter;
            _status.color = new Color(1f, 0.97f, 0.9f);
            MeshRenderer statusRenderer = status.GetComponent<MeshRenderer>();
            if (_status.font != null && statusRenderer != null) statusRenderer.sharedMaterial = _status.font.material;
        }

        void AddButton(string label, System.Func<SpatialBattlefieldController, bool> show, System.Action<SpatialBattlefieldController> order, ref float x)
        {
            var go = new GameObject("Button " + label);
            go.transform.SetParent(_panel, false);
            go.transform.localPosition = new Vector3(x, 0f, 0f);
            x += 0.12f;
            var image = GameObject.CreatePrimitive(PrimitiveType.Cube);
            image.name = "Image";
            Destroy(image.GetComponent<Collider>());
            image.transform.SetParent(go.transform, false);
            image.transform.localScale = new Vector3(0.11f, 0.028f, 0.004f);
            image.GetComponent<Renderer>().sharedMaterial = _panelMat;
            var text = new GameObject("Text");
            text.transform.SetParent(go.transform, false);
            text.transform.localPosition = new Vector3(0f, 0f, -0.003f);
            text.transform.localScale = Vector3.one * 0.0035f;
            var tm = text.AddComponent<TextMesh>();
            tm.font = Font_;
            tm.fontSize = 48;
            tm.characterSize = 1f;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.color = new Color(1f, 0.97f, 0.9f);
            // A TextMesh brings its own MeshRenderer: it is used, not a second one added (that returns nothing).
            MeshRenderer textRenderer = text.GetComponent<MeshRenderer>();
            if (tm.font != null && textRenderer != null) textRenderer.sharedMaterial = tm.font.material;
            text.transform.rotation = Quaternion.identity;
            _buttons.Add(new Button { Label = label, Show = show, Order = order, Go = go, Image = image.GetComponent<MeshRenderer>() });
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
            go.transform.SetParent(LaunchContext.AppRoot != null ? LaunchContext.AppRoot : transform, false);
            var p = new Proxy { Go = go, Thumb = Part(go, 0.006f), Index = Part(go, 0.006f), Pinch = Part(go, 0.009f) };
            p.Ray = MakeLine(go.transform, new Color(0.4f, 0.9f, 1f, 0.9f));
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
            var line = parent.gameObject.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.positionCount = 0;
            line.startWidth = 0.0025f;
            line.endWidth = 0.0025f;
            line.material = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { color = color };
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
            // Midpoint and extent of the battlefield, in XR space.
            if (_mid == null)
            {
                _mid = MakeProxy("Midpoint");
            }
            if (_box == null) _box = MakeLine(LaunchContext.AppRoot != null ? LaunchContext.AppRoot : transform, new Color(1f, 0.95f, 0.85f, 0.5f));
            Bounds b = BattlefieldSpace.LocalBounds;
            Vector3[] c =
            {
                new Vector3(b.min.x, b.min.y, b.min.z), new Vector3(b.max.x, b.min.y, b.min.z),
                new Vector3(b.max.x, b.min.y, b.max.z), new Vector3(b.min.x, b.min.y, b.max.z),
                new Vector3(b.min.x, b.max.y, b.min.z), new Vector3(b.max.x, b.max.y, b.min.z),
                new Vector3(b.max.x, b.max.y, b.max.z), new Vector3(b.min.x, b.max.y, b.max.z),
            };
            for (int i = 0; i < 8; i++) c[i] = Controller.Space.LocalToWorld(c[i]);
            // Two squares, bottom and top; the LineRenderer draws each run of points as one line.
            Vector3[] loop = { c[0], c[1], c[2], c[3], c[0], c[4], c[5], c[6], c[7], c[4] };
            _box.loop = false;
            _box.positionCount = loop.Length;
            _box.SetPositions(loop);
            _mid.Go.SetActive(Controller.Gesture.TwoHandsAtWork);
            if (Controller.Gesture.TwoHandsAtWork) _mid.Pinch.position = Controller.Gesture.Midpoint;
        }

        void PlaceProxy(ref Proxy p, string name, HandState h)
        {
            if (p == null) p = MakeProxy(name);
            p.Go.SetActive(h.Tracked);
            if (!h.Tracked) { p.Ray.positionCount = 0; return; }
            p.Thumb.position = h.ThumbTip;
            p.Index.position = h.IndexTip;
            p.Pinch.position = h.PinchPoint;
        }

        void RayOf(Proxy p, HandState h)
        {
            if (!h.RayValid) { p.Ray.positionCount = 0; return; }
            p.Ray.positionCount = 2;
            p.Ray.SetPosition(0, h.AimPose.position);
            p.Ray.SetPosition(1, h.AimPose.position + h.AimPose.rotation * Vector3.forward * 2f);
        }

        void OnGUI()
        {
            if (Controller == null || !Controller.Source.IsSimulated) return;
            string text = "SPATIAL SIMULATOR - SIMULATED, not a device\n" + Controller.Status + "\n" +
                "F1 left hand  F2 right hand  F3 both  F4 head   mouse: move   hold Shift: pinch   [ ] depth\n" +
                "both: T Y separation  G H turn   head: W A S D, Q E, hold right mouse to look\n" +
                "F5 lose left  F6 lose right  F7/F9 lose all  F8/F10 restore   F12 place again   Tab confirm place";
            var r = new Rect(12f, 12f, 760f, 148f);
            GUI.color = new Color(0f, 0f, 0f, 0.6f); GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = Color.white; GUI.Label(r, text);
        }
    }
}
