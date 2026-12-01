// The Rokid UXR SDK as the spatial input source (AR02, 2026-11-30; contract of spaces AR03; the Station Pro's 3DoF
// controller ray since AR03-H2, 2026-12-01): the head, and THE pointer.
//
// One input path, and it is the SDK's own module for the Station Pro: com.rokid.xr.unity@3.0.3's ThreeDofEventInput
// (Runtime/Scripts/Input/EventInput/ThreeDofEventInput.cs).
//
//   The ray: ThreeDofEventInput.GetRayPose().RayPose — the official ThreeDofRayInteractor the module makes
//   (Prefabs/Interactor/ThreeDofRayInteractor: its ray line and cursor are the official ray, drawn by the SDK).
//   Its orientation is the Station's own, read by the module from the native 3DoF tracker
//   (NativeAPI.GetPhonePose); its origin follows the camera.
//
//   The button: ThreeDofEventInput.GetRaySelector() — ThreeDofSelector, whose Selecting is the confirm key
//   (the module reads it as JoystickButton0 or mouse button 0) from its press to its release. The buffer makes the
//   press and the release of it. Enter is read as well, for a Station that reports its confirm as that key; which
//   one a Station reports is written to the log by WatchKeys (below) and is to be read on the device.
//
//   Cancel: the back key (RKNativeInput KEY_BACK, or Escape). Directions: RKNativeInput KEY_UP / DOWN / LEFT /
//   RIGHT (and the arrow keys), as steps.
//
//   Tracking: the pointer is tracked while the SDK's 3DoF module is active (InputModuleManager.GetThreeDofActive).
//   Nothing here knows a hand: the gesture module of the SDK is not initialised by this build (the hand tracking
//   features are off in the staged build, Tools/xr and XRSdk/.../XRStageSetup.cs).
//
// The contract of spaces it obeys is the one at the head of the game's BattlefieldSpace: the SDK gives poses in
// Unity scene coordinates; in the XR build the scene is the battle frame and the XR rig stands at the INVERSE of
// the battlefield's transform, so a scene pose is not the pose in the room. Everything this source reads goes
// through ToTracking — the rig's parent, InverseTransformPoint — before it is written: what comes out is the
// head's and the ray's pose in real metres whatever the battlefield's place and scale are at the moment.
//
// Written against the SDK's source and compiled with it; what it does on a device is said by the device's log
// (2026-12-01: the first build with it is version 6) and by the user's hands on the Station.
using System;
using System.Collections.Generic;
using Rokid.UXR.Interaction;
using Rokid.UXR.Module;
using UnityEngine;

namespace BeyondSight.XR
{
    public sealed class RokidSpatialInputSource : ISpatialInputSource, IDisposable
    {
        readonly SpatialInputBuffer _buffer;
        readonly Transform _trackingRoot;
        readonly Transform _head;
        readonly bool _headTrackedOnThisPlatform;
        readonly KeyWatch _watch = new KeyWatch();

        public string Name => "RokidXR";
        public bool IsSimulated => false;

        /// <summary>True once the SDK's 3DoF module was initialised (StartModule): until then the pointer is not tracked.</summary>
        public bool ModuleStarted { get; private set; }

        /// <summary>
        /// trackingRoot: the XR rig's parent, whose local space is the room in real metres (LaunchContext.RigPlacement);
        /// head: what stands for the head (the XR camera).
        /// </summary>
        public RokidSpatialInputSource(Transform trackingRoot, Transform head, bool headTrackedOnThisPlatform)
        {
            _buffer = new SpatialInputBuffer(Name, false);
            _trackingRoot = trackingRoot;
            _head = head;
            _headTrackedOnThisPlatform = headTrackedOnThisPlatform;
            if (!_headTrackedOnThisPlatform)
                _buffer.SetHeadTracking(TrackingState.Lost);   // said as it is: no head tracking is measured here
        }

        public void Dispose()
        {
            ThreeDofEventInput.OnThreeDofSleep -= OnSleep;
        }

        /// <summary>
        /// Starts the SDK's 3DoF module for the Station Pro: its interactor (the official ray), its tracker, the ray
        /// centred ahead. Call after the game's camera exists and is the main camera — the module's Awake reads the
        /// camera rig (BeyondSightXrBoot.Start). Says what it did in the log; a failure is a [XR] FAILED line and
        /// leaves the pointer untracked, never a fallback to hands.
        /// </summary>
        public bool StartModule(Transform parent)
        {
            try
            {
                // The SDK's module writes EventSystem.current when it activates (ThreeDofEventInput.ActiveModule). The
                // game has no event system of its own — its interface hits its panels by its own ray — so a bare one
                // is made here: no input module on it, nothing competes with the interface; and the SDK's manager,
                // which would otherwise make its own event system with its input module the frame after, finds one
                // and makes none.
                if (UnityEngine.EventSystems.EventSystem.current == null)
                    new GameObject("EventSystem").AddComponent<UnityEngine.EventSystems.EventSystem>();
                // The SDK's module manager decides what is "active" (GetThreeDofActive) from the events of the modules, and
                // it subscribes to them and initialises the modules in its own Start. A manager made by the singleton
                // has no module flags at all (the SDK's [RKInput] prefab has them), so it would never make the 3DoF
                // module active — on the device, version 6 stood at "active False" (2026-12-01, 22:33). The flags are set
                // here before that Start: the 3DoF module is the one it initialises and the one it activates.
                InputModuleManager manager = InputModuleManager.Instance;
                manager.SetDefaultActiveModule(InputModuleType.ThreeDof);
                System.Reflection.FieldInfo flags = typeof(InputModuleManager).GetField("defaultInitModule",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                if (flags != null) flags.SetValue(manager, ActiveModuleType.ThreeDof);
                ThreeDofEventInput three = ThreeDofEventInput.Instance;
                three.Initialize(parent);
                three.SetActiveType(ThreeDofEventInput.SleepActiveType.AnyKeyDown);
                HideSdkRay(three);
                three.ActiveModule();
                three.ResetImuAxisY();
                ThreeDofEventInput.OnThreeDofSleep += OnSleep;
                ModuleStarted = true;
                _activateUntil = Time.timeAsDouble + 12.0;
                Debug.Log("[XR] controller: the SDK's 3DoF module started (ThreeDofEventInput), interactor " + (three.Interactor != null)
                          + ", type " + three.GetThreeDofType() + ", active " + Active());
                return true;
            }
            catch (Exception e)
            {
                Debug.LogError("[XR] FAILED: the SDK's 3DoF controller module did not start: " + e.Message);
                return false;
            }
        }

        void OnSleep(bool asleep)
        {
            Debug.Log("[XR] controller: the SDK's ray " + (asleep ? "went to sleep" : "woke") + " (its visuals are off; the game draws its own ray and keeps reading the pose)");
            if (!asleep && ModuleStarted)
            {
                try { HideSdkRay(ThreeDofEventInput.Instance); } catch (Exception) { }
            }
        }

        /// <summary>
        /// The SDK's interactor keeps giving the ray's pose, but its own line and cursor are not shown: the game draws
        /// THE ray (SpatialBattlefieldView) from the same pose, and there is to be one visible ray. The renderers are
        /// disabled, not the objects (the module wakes them by setting the objects active); what was found is logged once.
        /// </summary>
        bool _sdkRayLogged;
        void HideSdkRay(ThreeDofEventInput three)
        {
            if (three == null || three.Interactor == null) return;
            var text = new System.Text.StringBuilder();
            int n = 0;
            foreach (Renderer r in three.Interactor.GetComponentsInChildren<Renderer>(true))
            {
                r.enabled = false;
                n++;
                if (!_sdkRayLogged && n <= 8)
                {
                    text.AppendLine();
                    text.Append("  [XR] controller: SDK renderer " + r.gameObject.name + " was enabled " + r.gameObject.activeInHierarchy + " layer " + r.gameObject.layer +
                                " material " + (r.sharedMaterial != null ? r.sharedMaterial.name + "/" + r.sharedMaterial.shader.name : "none") + (r is LineRenderer l ? " width " + l.startWidth.ToString("0.000") : ""));
                }
            }
            if (!_sdkRayLogged)
            {
                _sdkRayLogged = true;
                Debug.Log("[XR] controller: the SDK interactor " + three.Interactor.name + " active " + three.Interactor.gameObject.activeInHierarchy + ", " + n + " renderers switched off" + text);
            }
        }

        // ---- scene coordinates to the room ----

        Vector3 ToTracking(Vector3 scene) => _trackingRoot != null ? _trackingRoot.InverseTransformPoint(scene) : scene;

        Quaternion ToTracking(Quaternion scene) => _trackingRoot != null ? Quaternion.Inverse(_trackingRoot.rotation) * scene : scene;

        public SpatialInputFrame Frame
        {
            get
            {
                double now = Time.timeAsDouble;
                ReadHead(now);
                ReadPointer(now);
                return _buffer.Frame;
            }
        }

        void ReadHead(double now)
        {
            if (_head == null || _trackingRoot == null) return;
            _buffer.SetHead(ToTracking(_head.position), ToTracking(_head.rotation), now);
            if (_headTrackedOnThisPlatform) _buffer.SetHeadTracking(HeadTracking());
        }

        TrackingState HeadTracking()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                switch (Rokid.UXR.Native.NativeInterface.NativeAPI.GetHeadTrackingStatus())
                {
                    case Rokid.UXR.Native.HeadTrackingStatus.Tracking: return TrackingState.Tracking;
                    case Rokid.UXR.Native.HeadTrackingStatus.Track_Limited:
                    case Rokid.UXR.Native.HeadTrackingStatus.Detecting: return TrackingState.Limited;
                    default: return TrackingState.Lost;
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[XR] head tracking status could not be read: " + e.Message);
                return TrackingState.Lost;
            }
#else
            return TrackingState.Tracking;
#endif
        }

        bool Active()
        {
            InputModuleManager manager = InputModuleManager.Instance;
            return manager != null && manager.GetThreeDofActive();
        }

        bool _warned, _warnedKeys;
        bool _wasActive;
        double _activateUntil, _lastActivate;

        void ReadPointer(double now)
        {
            bool active = false;
            Pose pose = default;
            bool valid = false;
            bool held = false;
            bool cancel = false;
            Vector2 navigate = Vector2.zero;
#if UNITY_ANDROID && !UNITY_EDITOR
            if (ModuleStarted)
            {
                // The ray and the button: the SDK's module. A failure here is said once and the pointer stays untracked.
                try
                {
                    ThreeDofEventInput three = ThreeDofEventInput.Instance;
                    active = Active();
                    IRayPose ray = three.GetRayPose();
                    if (ray != null)
                    {
                        Pose p = ray.RayPose;
                        valid = Finite(p);
                        if (valid) pose = new Pose(ToTracking(p.position), ToTracking(p.rotation));
                    }
                    ISelector selector = three.GetRaySelector();
                    held = (selector != null && selector.Selecting) || Input.GetKey(KeyCode.Return) || Input.GetKey(KeyCode.KeypadEnter);
                }
                catch (Exception e)
                {
                    if (!_warned) { Debug.LogWarning("[XR] the controller could not be read: " + e.Message); _warned = true; }
                }
                // The Rokid input service's keys (the back key, the directions) and the confirm key under its codes: read
                // apart, so that a service that is not there takes nothing from the ray.
                try
                {
                    RKNativeInput native = RKNativeInput.Instance;
                    held |= ConfirmKey();
                    cancel = (native != null && native.GetKeyDown(RKKeyEvent.KEY_BACK)) || Input.GetKeyDown(KeyCode.Escape)
                        || Input.GetKeyDown(KeyCode.JoystickButton2) || Input.GetKeyDown(KeyCode.JoystickButton3);
                    if (native != null)
                    {
                        if (native.GetKeyDown(RKKeyEvent.KEY_UP)) navigate.y += 1f;
                        if (native.GetKeyDown(RKKeyEvent.KEY_DOWN)) navigate.y -= 1f;
                        if (native.GetKeyDown(RKKeyEvent.KEY_RIGHT)) navigate.x += 1f;
                        if (native.GetKeyDown(RKKeyEvent.KEY_LEFT)) navigate.x -= 1f;
                    }
                    if (Input.GetKeyDown(KeyCode.UpArrow)) navigate.y += 1f;
                    if (Input.GetKeyDown(KeyCode.DownArrow)) navigate.y -= 1f;
                    if (Input.GetKeyDown(KeyCode.RightArrow)) navigate.x += 1f;
                    if (Input.GetKeyDown(KeyCode.LeftArrow)) navigate.x -= 1f;
                    _watch.Poll(native);
                }
                catch (Exception e)
                {
                    if (!_warnedKeys) { Debug.LogWarning("[XR] the Rokid keys could not be read: " + e.Message); _warnedKeys = true; }
                }
            }
#else
            // The Editor: the mouse stands for the Station's ray and button, so that the module can be tried there.
            Ray ray = Camera.main != null ? Camera.main.ScreenPointToRay(Input.mousePosition) : new Ray(Vector3.zero, Vector3.forward);
            active = ModuleStarted;
            valid = ModuleStarted;
            pose = new Pose(ToTracking(ray.origin), ToTracking(Quaternion.LookRotation(ray.direction)));
            held = Input.GetMouseButton(0);
            cancel = Input.GetKeyDown(KeyCode.Escape);
#endif
            // The module asks to be active until the manager has heard it (its Start subscribes to the module's events;
            // the first ask is usually before that): asked again twice a second for the first seconds.
            if (ModuleStarted && !active && now < _activateUntil && now - _lastActivate > 0.5)
            {
                _lastActivate = now;
                try { ThreeDofEventInput.Instance.ActiveModule(); } catch (Exception) { }
            }
            if (active != _wasActive)
            {
                _wasActive = active;
                Debug.Log("[XR] controller " + (active ? "active" : "not active") + " | ray " + (valid ? "valid" : "none"));
            }
            _buffer.SetPointerTracked(active, active ? TrackingState.Tracking : TrackingState.Lost, now);
            _buffer.SetRay(pose, valid, now);
            _buffer.SetPrimary(held);
            if (cancel) _buffer.SetCancel();
            if (navigate != Vector2.zero) _buffer.SetNavigate(navigate);
        }

        /// <summary>
        /// The confirm key of the Station Pro, as far as a Station reports it. Read on the device on 2026-12-01: the key
        /// that confirms is the Linux key KEY_SELECT (and the back key KEY_BACK, the directions KEY_UP / DOWN / LEFT /
        /// RIGHT). The SDK's own selector takes JoystickButton0 for it (ThreeDofSelector). Android maps KEY_SELECT to
        /// BUTTON_START by the device's generic layout, which is a joystick button in Unity by a number Unity does not
        /// write down; Enter is read as well for a Station that reports it as that key. All of these are one button —
        /// the one under the player's thumb — and which of them a Station reports is written to the log by WatchKeys.
        /// </summary>
        static readonly KeyCode[] ConfirmKeys =
        {
            KeyCode.JoystickButton0, KeyCode.JoystickButton10, KeyCode.JoystickButton12, KeyCode.JoystickButton13, KeyCode.Return, KeyCode.KeypadEnter,
        };

        static bool ConfirmKey()
        {
            for (int i = 0; i < ConfirmKeys.Length; i++) if (Input.GetKey(ConfirmKeys[i])) return true;
            RKNativeInput native = RKNativeInput.Instance;
            if (native != null && (native.GetKey(RKKeyEvent.KEY_OK) || native.GetKey(RKKeyEvent.KEY_SELECT) || native.GetKey(RKKeyEvent.KEY_START)
                                   || native.GetKey(RKKeyEvent.KEY_MOUSE_FIRST))) return true;
            return false;
        }

        static bool Finite(Pose p)
        {
            Vector3 o = p.position; Quaternion q = p.rotation;
            return !(float.IsNaN(o.x) || float.IsNaN(o.y) || float.IsNaN(o.z) || float.IsNaN(q.x) || float.IsNaN(q.y) || float.IsNaN(q.z) || float.IsNaN(q.w))
                && !(float.IsInfinity(o.x) || float.IsInfinity(o.y) || float.IsInfinity(o.z));
        }

        // ---- what the keys of a Station are, read from the device ----

        /// <summary>
        /// Writes to the log every change of the keys a Station might report — Unity's (Enter, Escape, the arrows,
        /// the joystick buttons, the mouse buttons) and the Rokid input service's (RKNativeInput) — for the first
        /// 90 seconds after the module started, 40 lines at most. The physical keys are not guessed: which of them
        /// is the confirm key is what this prints when the user presses it on the device.
        /// </summary>
        sealed class KeyWatch
        {
            static readonly KeyCode[] UnityKeys =
            {
                KeyCode.Return, KeyCode.KeypadEnter, KeyCode.Escape, KeyCode.UpArrow, KeyCode.DownArrow, KeyCode.LeftArrow, KeyCode.RightArrow, KeyCode.Menu,
                KeyCode.JoystickButton0, KeyCode.JoystickButton1, KeyCode.JoystickButton2, KeyCode.JoystickButton3, KeyCode.JoystickButton4, KeyCode.JoystickButton5,
                KeyCode.JoystickButton6, KeyCode.JoystickButton7, KeyCode.JoystickButton8, KeyCode.JoystickButton9, KeyCode.JoystickButton10, KeyCode.JoystickButton11,
                KeyCode.JoystickButton12, KeyCode.JoystickButton13, KeyCode.JoystickButton14,
            };
            static readonly RKKeyEvent[] RokidKeys =
            {
                RKKeyEvent.KEY_OK, RKKeyEvent.KEY_BACK, RKKeyEvent.KEY_HOME, RKKeyEvent.KEY_UP, RKKeyEvent.KEY_DOWN, RKKeyEvent.KEY_LEFT, RKKeyEvent.KEY_RIGHT,
                RKKeyEvent.KEY_RESET, RKKeyEvent.KEY_RESET_RAY, RKKeyEvent.KEY_SELECT, RKKeyEvent.KEY_START, RKKeyEvent.KEY_MENU_BTN1_LOCK, RKKeyEvent.KEY_MENU_BTN1_UNLOCK,
                RKKeyEvent.KEY_MENU_BTN2, RKKeyEvent.KEY_MENU_BTN3, RKKeyEvent.KEY_A, RKKeyEvent.KEY_B, RKKeyEvent.KEY_X, RKKeyEvent.KEY_Y,
                RKKeyEvent.KEY_MOUSE_FIRST, RKKeyEvent.KEY_MOUSE_SECONDARY, RKKeyEvent.KEY_MOUSE_THERIARY,
            };
            readonly bool[] _unity = new bool[UnityKeys.Length];
            readonly bool[] _rokid = new bool[RokidKeys.Length];
            readonly bool[] _mouse = new bool[3];
            readonly List<string> _lines = new List<string>();
            double _until = -1.0;

            public void Poll(RKNativeInput native)
            {
                double now = Time.timeAsDouble;
                if (_until < 0.0) _until = now + 90.0;
                if (now > _until || _lines.Count >= 40) return;
                for (int i = 0; i < UnityKeys.Length; i++) Edge(ref _unity[i], Input.GetKey(UnityKeys[i]), "unity " + UnityKeys[i]);
                for (int i = 0; i < 3; i++) Edge(ref _mouse[i], Input.GetMouseButton(i), "mouse button " + i);
                if (native != null)
                    for (int i = 0; i < RokidKeys.Length; i++) Edge(ref _rokid[i], native.GetKey(RokidKeys[i]), "rokid " + RokidKeys[i]);
            }

            void Edge(ref bool was, bool isDown, string name)
            {
                if (was == isDown) return;
                was = isDown;
                string line = "[CTRL] key " + name + (isDown ? " DOWN" : " up") + " at " + Time.timeAsDouble.ToString("0.0") + "s";
                _lines.Add(line);
                Debug.Log(line + (_lines.Count == 40 ? " (the watch is full)" : ""));
            }
        }
    }
}
