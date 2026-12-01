// The spatial simulator (AR02, 2026-11-30; a mouse pointer since AR03-H2, 2026-12-01): Editor and development builds only.
//
// Plays the AR game on the PC with a made-up head and the mouse as the pointer. It writes the same
// ISpatialInputSource the Rokid source writes — the mouse's position is the ray, its left button the primary
// button's press, hold and release, its right button (or Esc) the cancel — and the game is started exactly as the
// Rokid boot starts it: a camera under LaunchContext.RigPlacement, the head's pose, and the battlefield placed by
// SpatialBattlefieldController. So the simulator drives the one production path; there is no second battlefield
// logic for it. Everything it makes is labelled SIMULATED: it says nothing about a device.
//
//   mouse              the ray: where it points
//   left button        the primary button: a press, a hold, a release (a click, or a drag while it is held)
//   right button, Esc  cancel
//   head:  W A S D or arrows  move      Q E  down / up      hold the right mouse button and move: look
//   F5 the pointer lost   F7 or F9 all lost   F8 or F10 back
//   F12 place the battlefield again      Tab confirm the placement
using UnityEngine;

namespace BeyondSight.Boot
{
    /// <summary>The simulator's source: a SpatialInputBuffer that says of itself that it is simulated.</summary>
    public sealed class SimulatedSpatialInputSource : ISpatialInputSource
    {
        public SpatialInputBuffer Buffer { get; }

        public SimulatedSpatialInputSource()
        {
            Buffer = new SpatialInputBuffer("SimulatedSpatial", true);
            Buffer.SetHeadTracking(TrackingState.Tracking);
            Buffer.SetPointerTracked(true, TrackingState.Tracking, 0.0);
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

        const float HeadSpeed = 1.2f, LookSpeed = 0.12f;
        const float Fov = 90f;
        Vector3 _head;
        float _yaw, _pitch;
        bool _pointerTracked = true;
        Camera _camera;
        Transform _rigPlacement;

        /// <summary>Where the head is and how it is turned, for tests.</summary>
        public Vector3 HeadPosition => _head;
        public float HeadYaw => _yaw;
        /// <summary>For tests: whether the driver would keep the pointer tracked.</summary>
        public bool PointerTracked => _pointerTracked;

        void Awake()
        {
            LaunchContext.Reset();
            LaunchConfiguration.Override(AppLaunchMode.XRSimulation);
            Source = new SimulatedSpatialInputSource();

            var appRoot = new GameObject("AppRoot").transform;
            var rigPlacement = new GameObject("XrRigPlacement").transform;
            rigPlacement.SetParent(appRoot, false);
            _rigPlacement = rigPlacement;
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

            // ---- losses ----
            if (Input.GetKeyDown(KeyCode.F5)) { _pointerTracked = false; b.SetPointerTracked(false, TrackingState.Lost, now); }
            if (Input.GetKeyDown(KeyCode.F7) || Input.GetKeyDown(KeyCode.F9))
            {
                _pointerTracked = false;
                b.LoseAll();
            }
            if (Input.GetKeyDown(KeyCode.F8) || Input.GetKeyDown(KeyCode.F10))
            {
                _pointerTracked = true;
                b.SetHeadTracking(TrackingState.Tracking);
                b.SetPointerTracked(true, TrackingState.Tracking, now);
            }

            // ---- the head ----
            Vector3 move = new Vector3((Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow) ? 1f : 0f) - (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow) ? 1f : 0f), 0f,
                (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow) ? 1f : 0f) - (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow) ? 1f : 0f));
            move.y = (Input.GetKey(KeyCode.E) ? 1f : 0f) - (Input.GetKey(KeyCode.Q) ? 1f : 0f);
            _head += Quaternion.Euler(0f, _yaw, 0f) * move * HeadSpeed * Time.deltaTime;
            if (Input.GetMouseButton(1))
            {
                _yaw += pointer.x * LookSpeed;
                _pitch = Mathf.Clamp(_pitch - pointer.y * LookSpeed, -70f, 70f);
            }
            Quaternion look = Quaternion.Euler(_pitch, _yaw, 0f);
            _camera.transform.localPosition = _head;
            _camera.transform.localRotation = look;
            b.SetHead(_head, look, now);

            // ---- the pointer: the mouse, through the head's camera, brought to the room ----
            if (_pointerTracked)
            {
                Ray ray = _camera.ScreenPointToRay(Input.mousePosition);
                Vector3 origin = _rigPlacement.InverseTransformPoint(ray.origin);
                Vector3 direction = _rigPlacement.InverseTransformDirection(ray.direction).normalized;
                b.SetRay(new Pose(origin, Quaternion.LookRotation(direction, Vector3.up)), true, now);
            }
            else b.SetRay(default(Pose), false, now);
            b.SetPrimary(Input.GetMouseButton(0));
            if (Input.GetMouseButtonDown(1) || Input.GetKeyDown(KeyCode.Escape)) b.SetCancel();

            // ---- orders to the battlefield ----
            var view = FindObjectOfType<Spatial.SpatialBattlefieldView>();
            if (view != null && view.Controller != null)
            {
                if (Input.GetKeyDown(KeyCode.F12)) view.Controller.Replace();
                if (Input.GetKeyDown(KeyCode.Tab)) view.Controller.Confirm();
            }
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
