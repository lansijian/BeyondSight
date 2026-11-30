// The tactical camera the player holds (2026-11-29, the Polish Phase).
//
// Until now the camera was one fixed pose: the game camera locked on 2026-11-27, standing at (0, 30, -50) and
// looking 24 degrees down the field (BootEntry.Host.Pose "overview"). The player asked for the wheel to bring the
// camera nearer and further within reason, for it to be moved and turned a little when wanted, and for a way back
// to the default view at any time, with bounds and damping, so that a slip cannot lose the battlefield and nobody
// has to keep adjusting the camera to follow a fight.
//
// The camera is an orbit about a point on the ground. At its home the focus is the point the old axis met the
// ground (0, 0, 17.4), 73.8 m away and 24 degrees down: the home view is the old view, to the centimetre.
//   wheel      nearer and further, towards the point under the cursor (between 62 and 130 per cent of the distance)
//   middle     drag to move the focus along the ground (the ground follows the cursor)
//   right      drag to turn: left and right about the field, up and down between 14 and 58 degrees. A right click
//              that does not drag is still the game's "cancel" (BattleController.HandleClicks)
//   W A S D / arrows   move;  Q E turn;  + - nearer and further;  F or Home  back to the default view
// Every move is a target the camera eases to (about a tenth of a second), and every target is held inside its
// bounds: the focus within 15 m of the home focus, the turn within 40 degrees either side, so the field can be
// looked at from anywhere over it and never from behind the core or the hall.
//
// Evidence launches are not driven by this component: their cameras are the ones the capture asks for. -bsCamRig
// "yaw=20,pitch=35,dist=0.75,fx=0,fz=-8" puts the rig in a state for one evidence launch (targets reached at
// once), for capturing what a player would see from there; -bsCamRig 0 takes the controls away in a player's
// launch (the rollback switch).
//
// The vertical field of view is the old 41.4 degrees on a screen of 16:9 or wider. On a narrower one it is widened
// so that the same width of the field stays in frame: the player's screen is 16:10, and the game was framed on 16:9
// (FovFor; Tests/EditMode/TacticalCameraTests.cs).
using BeyondSight.Boot;
using UnityEngine;

namespace BeyondSight.Battle
{
    [DefaultExecutionOrder(-50)]     // before BattleController: what it projects and draws is seen from this frame's camera
    [DisallowMultipleComponent]
    public sealed class TacticalCamera : MonoBehaviour
    {
        // Where the old camera's axis met the ground, and how far and how steep it was: (0, 30, -50) looking along
        // (0, -40.9, 91.9). atan(30 / 67.4) = 23.9896 degrees, sqrt(30^2 + 67.4^2) = 73.775 m.
        public static readonly Vector3 HomeFocus = new Vector3(0f, 0f, 17.4f);
        public const float HomePitch = 23.9896f, HomeDistance = 73.775f, HomeFov = 41.4f;
        public const float MinDistance = 0.62f, MaxDistance = 1.30f;    // of the home distance
        public const float MinPitch = 14f, MaxPitch = 58f, YawRange = 40f, FocusRange = 15f;

        const float RefAspect = 16f / 9f;
        // Narrower than this and the same width of the field would no longer be in frame at the old angle.
        const float MinAspect = 1.635f;
        const float ClickPx = 6f;              // reference pixels a right button may move and still be a click
        const float OrbitDegPerPx = 0.22f;     // of turn for a pixel of drag, at the reference size

        Camera _cam;
        Vector3 _focus, _focusTarget;
        float _yaw, _pitch, _distance, _yawTarget, _pitchTarget, _distanceTarget;
        bool _panning, _rightDown, _orbiting, _rightClick, _evidence;
        Vector2 _lastMouse, _rightStart;

        /// <summary>True while a guard is being dragged from its card: the drag owns the mouse, the camera waits.</summary>
        public System.Func<bool> Blocked;

        public static TacticalCamera Live { get; private set; }

        /// <summary>
        /// Puts the rig on the camera. `forced` is -bsCamRig's spec in an evidence launch (null: none), `off` is
        /// -bsCamRig 0. Null when the game is to run without the rig. An evidence launch with a forced rig holds its
        /// state and reads no mouse; Host then gives the shot runner no pose of its own, so that nothing overrides it.
        /// </summary>
        public static TacticalCamera Create(Camera cam, bool evidence, string forced, bool off)
        {
            if (evidence && forced == null) return null;
            if (off) return null;
            var rig = cam.GetComponent<TacticalCamera>() ?? cam.gameObject.AddComponent<TacticalCamera>();
            rig._cam = cam;
            rig._evidence = evidence;
            rig._forced = forced != null;
            rig.SetHome();
            if (forced != null) { rig.Read(forced); rig.Snap(); }
            rig.enabled = true;
            Live = rig;
            Debug.Log("[CAMERA] tactical camera " + (forced != null ? "forced by -bsCamRig: " : "for the player: ") + rig.Describe());
            return rig;
        }

        void SetHome()
        {
            _focus = _focusTarget = HomeFocus;
            _yaw = _yawTarget = 0f;
            _pitch = _pitchTarget = HomePitch;
            _distance = _distanceTarget = HomeDistance;
        }

        void Snap()
        {
            _focus = _focusTarget; _yaw = _yawTarget; _pitch = _pitchTarget; _distance = _distanceTarget;
            Place();
        }

        void Read(string spec)
        {
            foreach (string part in spec.Split(','))
            {
                int eq = part.IndexOf('=');
                if (eq <= 0) continue;
                string key = part.Substring(0, eq).Trim(), value = part.Substring(eq + 1).Trim();
                float v;
                if (!float.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v)) continue;
                if (key == "yaw") _yawTarget = Mathf.Clamp(v, -YawRange, YawRange);
                else if (key == "pitch") _pitchTarget = Mathf.Clamp(v, MinPitch, MaxPitch);
                else if (key == "dist") _distanceTarget = Mathf.Clamp(HomeDistance * v, HomeDistance * MinDistance, HomeDistance * MaxDistance);
                else if (key == "fx") _focusTarget.x = v;
                else if (key == "fz") _focusTarget.z = v;
            }
            _focusTarget = ClampFocus(_focusTarget);
        }

        /// <summary>
        /// The vertical field of view for a screen of this width over height: the game's own (41.4 degrees) down to
        /// MinAspect; below that the angle that keeps as much of the field's width in frame as 16:9 does at 41.4.
        /// </summary>
        public static float FovFor(float aspect)
        {
            if (aspect <= 0f || float.IsNaN(aspect) || float.IsInfinity(aspect)) return HomeFov;
            if (aspect >= MinAspect) return HomeFov;
            return 2f * Mathf.Atan(Mathf.Tan(HomeFov * 0.5f * Mathf.Deg2Rad) * MinAspect / aspect) * Mathf.Rad2Deg;
        }

        /// <summary>The focus held within FocusRange of the home focus, on the ground.</summary>
        public static Vector3 ClampFocus(Vector3 focus)
        {
            var d = new Vector2(focus.x - HomeFocus.x, focus.z - HomeFocus.z);
            if (d.magnitude > FocusRange) d = d.normalized * FocusRange;
            return new Vector3(HomeFocus.x + d.x, 0f, HomeFocus.z + d.y);
        }

        /// <summary>
        /// A dolly towards `anchor` by `ratio` (the new distance over the old): the anchor stays where it is on
        /// screen, and the focus moves with it. Ratio above one is away from the anchor.
        /// </summary>
        public static Vector3 Anchored(Vector3 focus, Vector3 anchor, float ratio) => anchor + (focus - anchor) * ratio;

        /// <summary>True when every target is the home view (the hint about the F key is not needed then).</summary>
        public bool AtHome =>
            (_focusTarget - HomeFocus).sqrMagnitude < 0.01f && Mathf.Abs(_yawTarget) < 0.05f && Mathf.Abs(_pitchTarget - HomePitch) < 0.05f &&
            Mathf.Abs(_distanceTarget - HomeDistance) < 0.05f;

        public float DistanceScale => _distance / HomeDistance;
        public float PitchDeg => _pitch;
        public float YawDeg => _yaw;

        /// <summary>Back to the default view.</summary>
        public void Reset()
        {
            _focusTarget = HomeFocus; _yawTarget = 0f; _pitchTarget = HomePitch; _distanceTarget = HomeDistance;
        }

        /// <summary>
        /// The right button was pressed and let go without dragging: the click the game knows as "cancel". Read once.
        /// </summary>
        public bool TakeRightClick()
        {
            bool click = _rightClick;
            _rightClick = false;
            return click;
        }

        void Update()
        {
            if (_cam == null) { enabled = false; return; }
            if (!_evidence) ReadInput(Time.unscaledDeltaTime);
            Ease(Time.unscaledDeltaTime);
            Place();
        }

        void ReadInput(float dt)
        {
            // The mouse's y grows upwards (Input.mousePosition).
            bool blocked = Blocked != null && Blocked();
            var mouse = (Vector2)BattleInput.mousePosition;
            float s = HudSkin.S;

            // ---- the middle button: move the focus along the ground
            if (!blocked && BattleInput.GetMouseButtonDown(2)) { _panning = true; _lastMouse = mouse; }
            if (!BattleInput.GetMouseButton(2)) _panning = false;
            if (_panning)
            {
                var delta = mouse - _lastMouse;
                _lastMouse = mouse;
                // The ground moves with the cursor. Across, a pixel is the metres of the view's height at this distance;
                // up and down the ground is foreshortened by the angle it is seen at, so a pixel is worth more there.
                float flat = 2f * _distance * Mathf.Tan(FovFor(Aspect) * 0.5f * Mathf.Deg2Rad) / Mathf.Max(1f, Screen.height);
                float perPxY = flat / Mathf.Max(0.2f, Mathf.Sin(_pitch * Mathf.Deg2Rad));
                var fwd = Forward();
                // Cursor down (delta.y below zero): the ground slides down the screen, which is the focus going on ahead.
                _focusTarget = ClampFocus(_focusTarget - Right() * (delta.x * flat) - fwd * (delta.y * perPxY));
            }

            // ---- the right button: a drag turns, a click does not
            if (!blocked && BattleInput.GetMouseButtonDown(1)) { _rightDown = true; _orbiting = false; _rightStart = mouse; _lastMouse = mouse; }
            if (_rightDown && BattleInput.GetMouseButton(1))
            {
                if (!_orbiting && Vector2.Distance(mouse, _rightStart) > ClickPx * s) { _orbiting = true; _lastMouse = mouse; }
                if (_orbiting)
                {
                    var delta = mouse - _lastMouse;
                    _lastMouse = mouse;
                    // Turning the world with the mouse: dragging to the right brings the field's left side forward.
                    _yawTarget = Mathf.Clamp(_yawTarget - delta.x * OrbitDegPerPx / s, -YawRange, YawRange);
                    // Dragging down looks more from above (the cursor's y falls), dragging up more along the field.
                    _pitchTarget = Mathf.Clamp(_pitchTarget - delta.y * OrbitDegPerPx / s, MinPitch, MaxPitch);
                }
            }
            else if (_rightDown)
            {
                // Let go: a click if it never became a drag. The interface reads it after this update (TakeRightClick).
                _rightClick = !_orbiting;
                _rightDown = false;
                _orbiting = false;
            }

            // ---- the wheel: nearer and further, towards the point under the cursor
            float wheel = BattleInput.mouseScrollDelta.y;
            if (!blocked && Mathf.Abs(wheel) > 0f)
            {
                float ratio = Mathf.Clamp(Mathf.Pow(0.5f, wheel * 3.2f), 0.5f, 2f);   // one notch of 0.1: about 20 per cent
                float wanted = Mathf.Clamp(_distanceTarget * ratio, HomeDistance * MinDistance, HomeDistance * MaxDistance);
                Vector3 under = GroundUnder(mouse);
                if (under.y > -1e4f && wanted != _distanceTarget)
                    _focusTarget = ClampFocus(Anchored(_focusTarget, under, wanted / _distanceTarget));
                _distanceTarget = wanted;
            }

            // ---- keys
            bool keys = !(blocked);
            float pan = 0f, turn = 0f;
            if (keys)
            {
                if (BattleInput.GetKey(KeyCode.W) || BattleInput.GetKey(KeyCode.UpArrow)) pan += 1f;
                if (BattleInput.GetKey(KeyCode.S) || BattleInput.GetKey(KeyCode.DownArrow)) pan -= 1f;
                if (BattleInput.GetKey(KeyCode.A) || BattleInput.GetKey(KeyCode.LeftArrow)) _focusTarget = ClampFocus(_focusTarget - Right() * (0.26f * _distance * dt));
                if (BattleInput.GetKey(KeyCode.D) || BattleInput.GetKey(KeyCode.RightArrow)) _focusTarget = ClampFocus(_focusTarget + Right() * (0.26f * _distance * dt));
                if (pan != 0f) _focusTarget = ClampFocus(_focusTarget + Forward() * (pan * 0.26f * _distance * dt));
                if (BattleInput.GetKey(KeyCode.Q)) turn -= 1f;
                if (BattleInput.GetKey(KeyCode.E)) turn += 1f;
                _yawTarget = Mathf.Clamp(_yawTarget + turn * 55f * dt, -YawRange, YawRange);
                if (BattleInput.GetKeyDown(KeyCode.KeypadPlus) || BattleInput.GetKeyDown(KeyCode.Equals)) _distanceTarget = Mathf.Max(HomeDistance * MinDistance, _distanceTarget * 0.85f);
                if (BattleInput.GetKeyDown(KeyCode.KeypadMinus) || BattleInput.GetKeyDown(KeyCode.Minus)) _distanceTarget = Mathf.Min(HomeDistance * MaxDistance, _distanceTarget / 0.85f);
                if (BattleInput.GetKeyDown(KeyCode.F) || BattleInput.GetKeyDown(KeyCode.Home)) Reset();
            }
        }

        Vector3 Forward() => new Vector3(Mathf.Sin(_yaw * Mathf.Deg2Rad), 0f, Mathf.Cos(_yaw * Mathf.Deg2Rad));
        Vector3 Right() => new Vector3(Mathf.Cos(_yaw * Mathf.Deg2Rad), 0f, -Mathf.Sin(_yaw * Mathf.Deg2Rad));
        static float Aspect => (float)Screen.width / Mathf.Max(1f, Screen.height);

        /// <summary>The point of the ground (y = 0) under a screen point; y is -1e5 when the ray meets no ground before it.</summary>
        Vector3 GroundUnder(Vector2 screen)
        {
            var ray = _cam.ScreenPointToRay(screen);
            var plane = new Plane(Vector3.up, Vector3.zero);
            Vector3 hit;
            if (plane.Raycast(ray, out float enter) && enter < 4000f) { hit = ray.GetPoint(enter); return hit; }
            return new Vector3(0f, -1e5f, 0f);
        }

        void Ease(float dt)
        {
            // Exponential approach: a tenth of a second to most of the way, the same at any frame rate. With "reduced
            // motion" (the settings) it is over at once.
            bool still = DisplaySetup.Data != null && DisplaySetup.Data.reduceMotion;
            float k = still ? 1f : 1f - Mathf.Exp(-dt / 0.10f);
            _focus += (_focusTarget - _focus) * k;
            _yaw += (_yawTarget - _yaw) * k;
            _pitch += (_pitchTarget - _pitch) * k;
            _distance += (_distanceTarget - _distance) * k;
        }

        void Place()
        {
            float p = _pitch * Mathf.Deg2Rad, y = _yaw * Mathf.Deg2Rad;
            Vector3 pos = _focus + new Vector3(Mathf.Sin(y) * Mathf.Cos(p), Mathf.Sin(p), -Mathf.Cos(y) * Mathf.Cos(p)) * _distance;
            transform.rotation = Quaternion.LookRotation(_focus - pos, Vector3.up);
            // A kick (2026-11-30): knocked a little way off and springing back - a swing that dies out, over in
            // `seconds`. The core struck and 断界将's blows and fall give one. It is added to wherever the camera is
            // at the moment, so a kick never moves the view for good. The camera keeps the direction it had without
            // the kick (the rotation is taken from the un-kicked place): until Q195 it turned back to the focus as it
            // was knocked, and what that left on screen was a parallax of a few pixels between near and far
            // (Evidence/Q195_kick: no whole pixel moved) - the jolt is the picture moving, so it does not re-aim.
            float now = Time.unscaledTime;
            if (now < _kickUntil)
            {
                float u = (now - _kickAt) / Mathf.Max(0.01f, _kickUntil - _kickAt);
                pos += _kickDir * (_kickAmp * (1f - u) * (1f - u) * Mathf.Sin(u * 32f));
            }
            transform.position = pos;
            _cam.fieldOfView = FovFor(Aspect);
        }

        float _kickAmp, _kickAt, _kickUntil;
        Vector3 _kickDir = Vector3.zero;
        bool _forced;                 // the camera is held at a state given on the command line (-bsCamRig): a still, never knocked

        /// The metres of one reference pixel at the focus now (1600 across is the reference): a kick is given in those
        /// pixels, so that it is the same jolt on screen at any zoom and in any window. The camera sits 73.8 m from what
        /// it looks at, where a pixel is 0.062 m - a kick of a fifth of a metre (the numbers until Q196) was under four.
        float MetresPerPixel() => 2f * _distance * Mathf.Tan(FovFor(Aspect) * 0.5f * Mathf.Deg2Rad) * Aspect / 1600f;

        /// <summary>
        /// Knocks the camera `px` reference pixels off where it is, across the picture, springing back over `seconds`.
        /// Not with "reduce motion", and not on a camera held by -bsCamRig (that still is compared with another still).
        /// </summary>
        public void Kick(float px, float seconds)
        {
            if (_forced || (DisplaySetup.Data != null && DisplaySetup.Data.reduceMotion)) return;
            float amp = px * MetresPerPixel();
            _kickAmp = Mathf.Max(_kickAmp * Mathf.Max(0f, (_kickUntil - Time.unscaledTime) / Mathf.Max(0.01f, _kickUntil - _kickAt)), amp);
            _kickAt = Time.unscaledTime;
            _kickUntil = _kickAt + seconds;
            // Across the picture - the camera's own right at this moment, either way - and a little up: a jolt is
            // seen as the picture moving sideways. (Until Q195 the direction was a random compass direction, which
            // could lie along the view and then move nothing.)
            float side = UnityEngine.Random.value < 0.5f ? -1f : 1f;
            _kickDir = ((_cam != null ? _cam.transform.right : Vector3.right) * side + Vector3.up * 0.3f).normalized;
        }

        public string Describe() =>
            "yaw=" + _yawTarget.ToString("0.#") + " pitch=" + _pitchTarget.ToString("0.#") + " dist=" + (_distanceTarget / HomeDistance).ToString("0.###") +
            " focus=(" + _focusTarget.x.ToString("0.#") + "," + _focusTarget.z.ToString("0.#") + ") fov=" + FovFor(Aspect).ToString("0.#") + " atHome=" + AtHome;

        void OnDisable()
        {
            _panning = _rightDown = _orbiting = _rightClick = false;
            if (Live == this) Live = null;
        }
    }
}
