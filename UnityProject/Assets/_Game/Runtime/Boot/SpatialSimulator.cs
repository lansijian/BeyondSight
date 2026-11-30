// The spatial simulator (AR02, 2026-11-30): Editor and development builds only.
//
// Plays the AR game on the PC with a made-up head and two made-up hands. It writes the same
// ISpatialInputSource the Rokid source writes, and the game is started exactly as the Rokid boot starts it:
// a camera under LaunchContext.RigPlacement, the head's pose, and the battlefield placed by
// SpatialBattlefieldController. So the simulator drives the one production path; there is no second
// battlefield logic for it. Everything it makes is labelled SIMULATED: it says nothing about a device.
//
//   F1  left hand      F2  right hand     F3  both hands      F4  head only
//   mouse              moves what is selected, in the view plane at the hands' depth
//   hold Left Shift    pinch (both hands in the "both" mode)
//   [  ]               hands nearer / farther
//   both hands:  T Y  closer / farther apart     G H  turn the line between them
//   head:  W A S D or arrows  move      Q E  down / up      hold the right mouse button and move: look
//   F5 left hand lost   F6 right hand lost   F7 or F9 all lost   F8 or F10 back
//   F12 place the battlefield again     Tab confirm the placement
using UnityEngine;

namespace BeyondSight.Boot
{
    /// <summary>The simulator's source: a SpatialInputBuffer that says of itself that it is simulated.</summary>
    public sealed class SimulatedSpatialInputSource : ISpatialInputSource
    {
        public SpatialInputBuffer Buffer { get; }

        public SimulatedSpatialInputSource()
        {
            Buffer = new SpatialInputBuffer("SimulatedSpatial", true, PinchThresholds.Default);
            Buffer.SetHeadTracking(TrackingState.Tracking);
            Buffer.SetHandTracked(Handedness.Left, true, 0.0);
            Buffer.SetHandTracked(Handedness.Right, true, 0.0);
        }

        public string Name => Buffer.Name;
        public bool IsSimulated => true;
        public SpatialInputFrame Frame => Buffer.Frame;
    }
}

#if UNITY_EDITOR || DEVELOPMENT_BUILD
namespace BeyondSight.Boot
{
    [DefaultExecutionOrder(-900)]   // after the battle's other input, before SpatialBattlefieldView reads the frame
    public sealed class SpatialSimulator : MonoBehaviour
    {
        public SimulatedSpatialInputSource Source { get; private set; }

        enum Target { Left, Right, Both, Head }
        Target _target = Target.Both;

        const float HeadSpeed = 1.2f, LookSpeed = 0.12f, Near = 0.25f, Far = 2.5f;
        const float Fov = 90f;
        Vector3 _head;
        float _yaw, _pitch;
        float _depth = 0.6f, _separation = 0.22f, _lineAngle;
        Vector2 _handOffset;     // of the hands' middle, in metres, right and up in the view plane
        bool _leftTracked = true, _rightTracked = true;
        Camera _camera;

        /// <summary>Where the head is and how it is turned, for tests.</summary>
        public Vector3 HeadPosition => _head;
        public float HeadYaw => _yaw;
        /// <summary>For tests: whether the driver would keep the hands tracked.</summary>
        public bool LeftTracked => _leftTracked;

        void Awake()
        {
            LaunchContext.Reset();
            LaunchConfiguration.Override(AppLaunchMode.XRSimulation);
            Source = new SimulatedSpatialInputSource();

            var appRoot = new GameObject("AppRoot").transform;
            var rigPlacement = new GameObject("XrRigPlacement").transform;
            rigPlacement.SetParent(appRoot, false);
            var head = new GameObject("SimHead").transform;
            head.SetParent(rigPlacement, false);
            head.localPosition = new Vector3(0f, 1.5f, 0f);
            _head = head.localPosition;
            _camera = head.gameObject.AddComponent<Camera>();
            _camera.fieldOfView = Fov;
            // The game hides its sky on a spatial launch; here a plain room colour stands for the passthrough.
            _camera.backgroundColor = new Color(0.42f, 0.40f, 0.37f, 1f);
            _camera.nearClipPlane = 0.02f;
            _camera.farClipPlane = 300f;
            _camera.tag = "MainCamera";
            head.gameObject.AddComponent<AudioListener>();

            LaunchContext.Bind(_camera, rigPlacement, appRoot, Source, "session: simulator (no XR runtime) - SIMULATED");
            BootEntry.StartGame();
        }

        void Update()
        {
            var b = Source.Buffer;
            double now = Time.timeAsDouble;
            Vector2 pointer = MouseDelta.Read();

            // ---- target and losses ----
            if (Input.GetKeyDown(KeyCode.F1)) _target = Target.Left;
            if (Input.GetKeyDown(KeyCode.F2)) _target = Target.Right;
            if (Input.GetKeyDown(KeyCode.F3)) _target = Target.Both;
            if (Input.GetKeyDown(KeyCode.F4)) _target = Target.Head;
            if (Input.GetKeyDown(KeyCode.F5)) { _leftTracked = false; b.SetHandTracked(Handedness.Left, false, now); }
            if (Input.GetKeyDown(KeyCode.F6)) { _rightTracked = false; b.SetHandTracked(Handedness.Right, false, now); }
            if (Input.GetKeyDown(KeyCode.F7) || Input.GetKeyDown(KeyCode.F9))
            {
                _leftTracked = _rightTracked = false;
                b.LoseAll();
            }
            if (Input.GetKeyDown(KeyCode.F8) || Input.GetKeyDown(KeyCode.F10))
            {
                _leftTracked = _rightTracked = true;
                b.SetHeadTracking(TrackingState.Tracking);
                b.SetHandTracked(Handedness.Left, true, now);
                b.SetHandTracked(Handedness.Right, true, now);
            }

            // ---- the head ----
            Vector3 move = new Vector3((Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow) ? 1f : 0f) - (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow) ? 1f : 0f), 0f,
                (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow) ? 1f : 0f) - (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow) ? 1f : 0f));
            move.y = (Input.GetKey(KeyCode.E) ? 1f : 0f) - (Input.GetKey(KeyCode.Q) ? 1f : 0f);
            if (_target == Target.Head || move.y != 0f) _head += Quaternion.Euler(0f, _yaw, 0f) * move * HeadSpeed * Time.deltaTime;
            if (Input.GetMouseButton(1))
            {
                _yaw += pointer.x * LookSpeed;
                _pitch = Mathf.Clamp(_pitch - pointer.y * LookSpeed, -70f, 70f);
            }
            Quaternion look = Quaternion.Euler(_pitch, _yaw, 0f);
            _camera.transform.localPosition = _head;
            _camera.transform.localRotation = look;
            b.SetHead(_head, look, now);

            // ---- the hands ----
            if (Input.GetKeyDown(KeyCode.LeftBracket)) _depth = Mathf.Max(Near, _depth - 0.1f);
            if (Input.GetKeyDown(KeyCode.RightBracket)) _depth = Mathf.Min(Far, _depth + 0.1f);
            if (Input.GetKeyDown(KeyCode.T)) _separation = Mathf.Max(0.03f, _separation - 0.02f);
            if (Input.GetKeyDown(KeyCode.Y)) _separation = Mathf.Min(0.8f, _separation + 0.02f);
            if (Input.GetKeyDown(KeyCode.G)) _lineAngle += 5f;
            if (Input.GetKeyDown(KeyCode.H)) _lineAngle -= 5f;
            if (_target != Target.Head)
            {
                // The pointer's place on the screen is where the hands are, in the view plane at their depth.
                Vector3 s = Input.mousePosition;
                float half = Mathf.Tan(Fov * 0.5f * Mathf.Deg2Rad) * _depth;
                _handOffset = new Vector2((s.x / Screen.width * 2f - 1f) * half * _camera.aspect, (s.y / Screen.height * 2f - 1f) * half);
            }
            bool moveTarget = _target == Target.Both;
            Vector3 right = look * Vector3.right, up = look * Vector3.up, forward = look * Vector3.forward;
            Vector3 middle = _head + forward * _depth + right * _handOffset.x + up * _handOffset.y;
            Vector3 line = Quaternion.Euler(0f, _lineAngle, 0f) * Vector3.right * (_separation * 0.5f);
            if (!moveTarget)
            {
                // One hand moves; the other stays where it was, a hand's width to the side.
                Vector3 other = middle + (_target == Target.Left ? line : -line);
                SetHand(b, _target == Target.Left ? Handedness.Left : Handedness.Right, middle, _head, now);
                SetHand(b, _target == Target.Left ? Handedness.Right : Handedness.Left, other, _head, now);
            }
            else
            {
                SetHand(b, Handedness.Left, middle - line, _head, now);
                SetHand(b, Handedness.Right, middle + line, _head, now);
            }
            bool pinching = Input.GetKey(KeyCode.LeftShift);
            // In the one-hand modes only that hand pinches; in "both" both do.
            b.SetPinching(Handedness.Left, pinching && (_target == Target.Both || _target == Target.Left));
            b.SetPinching(Handedness.Right, pinching && (_target == Target.Both || _target == Target.Right));

            // ---- orders to the battlefield ----
            var view = FindObjectOfType<Spatial.SpatialBattlefieldView>();
            if (view != null && view.Controller != null)
            {
                if (Input.GetKeyDown(KeyCode.F12)) view.Controller.Replace();
                if (Input.GetKeyDown(KeyCode.Tab)) view.Controller.Confirm();
            }
        }

        /// <summary>A hand half a centimetre across: the tips at the pinch point's sides, the ray away from the head.</summary>
        static void SetHand(SpatialInputBuffer b, Handedness hand, Vector3 pinch, Vector3 head, double now)
        {
            Vector3 side = Vector3.Cross(Vector3.up, (pinch - head).normalized).normalized * 0.006f;
            Quaternion aim = Quaternion.LookRotation((pinch - head).normalized, Vector3.up);
            b.SetHandPose(hand, pinch - side, pinch + side, new Pose(pinch, aim), true, now);
        }
    }

    static class MouseDelta
    {
        static Vector3 _last;
        static bool _had;

        /// <summary>How far the pointer moved since the last call (UnityEngine.Input has no such property).</summary>
        public static Vector2 Read()
        {
            Vector3 now = Input.mousePosition;
            Vector2 d = _had ? (Vector2)(now - _last) : Vector2.zero;
            _last = now;
            _had = true;
            return d;
        }
    }
}
#endif
