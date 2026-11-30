// Placing the battlefield in the room and moving it with two hands (AR02, 2026-11-30). Pure C#: it takes a
// SpatialInputFrame a frame and writes BattlefieldSpace. The simulator of the Editor, the tests and the
// Rokid source all come through here; there is no second way to move the battlefield.
//
//   WaitingForTracking → PlacementPreview → Placed ⇄ Manipulating
//   the head's tracking lost at any point → TrackingLost → Recovery → back where it was
//
// The battlefield is never moved by tracking that is gone, and a gesture that ends leaves the battlefield
// where it is: nothing drifts. A manipulation is always computed from the base taken when it began, never
// accumulated frame by frame.
using System;
using BeyondSight.Core.Rules;
using BeyondSight.Boot;
using UnityEngine;

namespace BeyondSight.Spatial
{
    public enum PlacementState
    {
        WaitingForTracking,
        PlacementPreview,
        Placed,
        Manipulating,
        TrackingLost,
        Recovery
    }

    /// <summary>A pad or a rift gate of the battlefield, by the rules' index. Its place is in local metres.</summary>
    public struct SpatialTarget
    {
        public bool IsPad;
        public int Index;

        public Vector3 LocalPosition => IsPad ? Pads[(Index)] : Gates[Index];

        public string Name => (IsPad ? "pad " : "gate ") + Index;

        public static readonly int PadCount = Battlefield.Slots.Length;
        public static readonly int GateCount = Battlefield.Nodes.Length;

        static Vector3[] _pads, _gates;

        static Vector3[] Pads
        {
            get
            {
                if (_pads == null)
                {
                    _pads = new Vector3[Battlefield.Slots.Length];
                    for (int i = 0; i < _pads.Length; i++)
                        _pads[i] = WorldMap.ToWorld(Battlefield.Slots[i].pos, WorldMap.SlotHeight(i)) + Vector3.up * 0.12f;
                }
                return _pads;
            }
        }

        static Vector3[] Gates
        {
            get
            {
                if (_gates == null)
                {
                    _gates = new Vector3[Battlefield.Nodes.Length];
                    for (int i = 0; i < _gates.Length; i++)
                        _gates[i] = WorldMap.ToWorld(Battlefield.Nodes[i].pos, WorldLayoutData.NodeHeights[i]) + Vector3.up * 1.2f;
                }
                return _gates;
            }
        }

        public static Vector3 Pad(int index) => Pads[index];

        public static Vector3 Gate(int index) => Gates[index];
    }

    public sealed class SpatialBattlefieldController
    {
        struct Base
        {
            public Vector3 Position, PivotLocal, Mid;
            public float Yaw, Scale, Distance, Angle;
        }

        public const int PickedNothing = -1;

        readonly BattlefieldSpace _space;
        readonly SpatialConfig _config;

        public TwoHandGesture Gesture { get; }

        /// <summary>The space this controller moves.</summary>
        public BattlefieldSpace Space => _space;

        public PlacementState State { get; private set; } = PlacementState.WaitingForTracking;

        public ISpatialInputSource Source { get; }

        /// <summary>The scale the battlefield was placed at (its width is InitialWidthMetres then).</summary>
        public float InitialScale { get; private set; } = 1f;

        /// <summary>Where the preview battlefield stands in XR space.</summary>
        public Vector3 PreviewPosition { get; private set; }

        public Quaternion PreviewRotation { get; private set; } = Quaternion.identity;

        /// <summary>The pad or gate the active hand's ray is on, in this frame.</summary>
        public SpatialTarget? Hover { get; private set; }

        /// <summary>How far along the ray (in real metres) the hovered pad or gate stands; infinite when none does.</summary>
        public float HoverDistance => Hover.HasValue ? _hoverDistance * _space.Scale : float.PositiveInfinity;
        float _hoverDistance;

        public event Action<SpatialTarget> Selected;

        /// <summary>Two hands have taken the battlefield: what was selected is to be let go.</summary>
        public event Action ManipulationBegun;

        /// <summary>How far the hold towards a single-hand pick has come, 0 to 1.</summary>
        public float PickHold01 => _pick.Active && !_pick.Fired ? Mathf.Clamp01((float)((_pick.Time - _pick.Since) / Mathf.Max(0.01f, _config.PickConfirmSeconds))) : 0f;

        // A pinch counts when it has been held for PickConfirmSeconds on the same thing: a pinch that turns into a
        // two-hand gesture within that time (the gesture's own confirm) picks nothing and confirms no placement.
        struct Hold { public bool Active, Fired; public double Since, Time; }
        Hold _pick, _previewHold;

        public event Action<PlacementState> StateChanged;

        /// <summary>How long a pinch is held before the interface takes it as a confirm: the same time two hands take.</summary>
        public float ConfirmSeconds => _config.ConfirmSeconds;

        /// <summary>Set by the panel for one frame when a pinch was used on a button: it does not also confirm a placement or pick a target.</summary>
        public bool PinchConsumed { get; set; }

        Base _base;
        double _lastTime = -1.0;
        Vector3 _lastMid;
        float _lastAngle, _lastRatio;
        bool _wasPlaced;

        public SpatialBattlefieldController(BattlefieldSpace space, SpatialConfig config, ISpatialInputSource source)
        {
            _space = space;
            _config = config;
            Source = source;
            Gesture = new TwoHandGesture(config);
            Gesture.ManipulationStarted += TakeBase;
            InitialScale = BattlefieldSpace.ScaleForWidth(config.InitialWidthMetres);
        }

        public string Status
        {
            get
            {
                string text = State + " | gesture " + Gesture.State + " | scale " + _space.Scale.ToString("0.000") +
                    " (x" + (_space.Scale / InitialScale).ToString("0.00") + ")";
                if (Source != null && Source.IsSimulated) text += " | SIMULATED";
                return text;
            }
        }

        // ---- one frame ----

        public void Step(SpatialInputFrame frame, double now)
        {
            // The head's tracking governs everything: without it nothing in the room has a place.
            if (!frame.Head.Tracked)
            {
                if (State != PlacementState.WaitingForTracking && State != PlacementState.TrackingLost)
                {
                    Gesture.Reset();
                    Hover = null;
                    Set(PlacementState.TrackingLost);
                }
                PinchConsumed = false;
                return;
            }

            switch (State)
            {
                case PlacementState.WaitingForTracking:
                    BeginPreview(frame, keepPlace: false);
                    break;
                case PlacementState.TrackingLost:
                    // Tracking is back. Nothing moves in this frame, and a gesture that was under way is not
                    // taken up again: the next one takes its base from where things are now.
                    Set(PlacementState.Recovery);
                    break;
                case PlacementState.Recovery:
                    Set(_wasPlaced ? PlacementState.Placed : PlacementState.PlacementPreview);
                    break;
                case PlacementState.PlacementPreview:
                    StepPreview(frame, now);
                    break;
                default:
                    StepPlaced(frame, now);
                    break;
            }
            UpdateHover(frame, now);
            PinchConsumed = false;
        }

        // ---- placing ----

        void BeginPreview(SpatialInputFrame frame, bool keepPlace)
        {
            _space.SetIdentity();
            InitialScale = BattlefieldSpace.ScaleForWidth(_config.InitialWidthMetres);
            if (keepPlace)
            {
                PreviewPosition = _space.Position;
                PreviewRotation = _space.Rotation;
            }
            else
            {
                // A metre ahead of the eyes, on the plane the battlefield stands on, its far side away from the player.
                Quaternion look = frame.Head.Rotation;
                Vector3 forward = look * Vector3.forward;
                forward.y = 0f;
                forward = forward.sqrMagnitude < 0.0001f ? Vector3.forward : forward.normalized;
                PreviewPosition = new Vector3(frame.Head.Position.x, frame.Head.Position.y - _config.PlacementPlaneBelowEyes, frame.Head.Position.z)
                    + forward * _config.PlacementDistanceDefault;
                PreviewRotation = Quaternion.LookRotation(forward, Vector3.up);
            }
            _space.Set(PreviewPosition, PreviewRotation, InitialScale);
            Set(PlacementState.PlacementPreview);
        }

        void StepPreview(SpatialInputFrame frame, double now)
        {
            Gesture.Step(frame, now);
            HandState hand = frame.Hand(Gesture.ActiveHand);
            float planeY = frame.Head.Position.y - _config.PlacementPlaneBelowEyes;
            // A ray the interface takes (it is on a panel, and the panel is the nearer) does not steer the preview:
            // reaching for 确认放置 must not drag the battlefield under the panel (2026-12-01).
            if (!PinchConsumed && hand.Tracked && hand.RayValid)
            {
                Ray ray = hand.AimPose.ToRay();
                if (ray.direction.y < -0.05f)
                {
                    float t = (planeY - ray.origin.y) / ray.direction.y;
                    float distance = Vector3.Distance(frame.Head.Position, ray.origin + ray.direction * t);
                    if (t > 0f && distance >= _config.PlacementDistanceMin && distance <= _config.PlacementDistanceMax)
                    {
                        PreviewPosition = ray.origin + ray.direction * t;
                        // The far side of the battlefield stays away from the player.
                        Vector3 fromHead = PreviewPosition - frame.Head.Position;
                        fromHead.y = 0f;
                        if (fromHead.sqrMagnitude > 0.01f) PreviewRotation = Quaternion.LookRotation(fromHead.normalized, Vector3.up);
                    }
                }
            }
            _space.Set(PreviewPosition, PreviewRotation, InitialScale);
            // Confirming the place: the pinch held for PickConfirmSeconds while the hand keeps pointing.
            bool holding = !PinchConsumed && hand.Tracked && hand.Pinching && !frame.BothPinching && !Gesture.BlocksSingleHand;
            if (holding)
            {
                if (!_previewHold.Active) _previewHold = new Hold { Active = true, Since = now };
                _previewHold.Time = now;
                if (!_previewHold.Fired && now - _previewHold.Since >= _config.PickConfirmSeconds) { _previewHold.Fired = true; Confirm(); }
            }
            else _previewHold = default;
        }

        // ---- placed: two hands ----

        void StepPlaced(SpatialInputFrame frame, double now)
        {
            Gesture.Step(frame, now);
            if (Gesture.State == GestureState.DualHandManipulation)
            {
                if (State != PlacementState.Manipulating) ManipulationBegun?.Invoke();
                ApplyManipulation();
                Set(PlacementState.Manipulating);
            }
            else
            {
                Set(PlacementState.Placed);
            }
        }

        void TakeBase()
        {
            _base = new Base
            {
                Position = _space.Position,
                Yaw = _space.Rotation.eulerAngles.y,
                Scale = _space.Scale,
                Mid = Gesture.Midpoint,
                Distance = Mathf.Max(0.01f, Gesture.HandDistance),
                Angle = Gesture.LineAngle,
            };
            // The pivot: the point of the battlefield that the ray from the head through the hands' midpoint
            // meets. It stays on that ray for the whole gesture, so the hands carry the battlefield with them.
            HeadPoseState head = Source?.Frame.Head ?? default;
            Vector3 pivot = PivotOnRay(head.Position, Gesture.Midpoint, _base.Position);
            _base.PivotLocal = _space.WorldToLocal(pivot);
            _lastMid = Gesture.Midpoint;
            _lastAngle = Gesture.LineAngle;
            _lastRatio = 1f;
        }

        void ApplyManipulation()
        {
            // Translation: the midpoint's move, past a dead zone.
            Vector3 mid = Gesture.Midpoint;
            if ((mid - _lastMid).magnitude >= _config.MoveDeadZoneMetres) _lastMid = mid;
            // Scale: the distance between the hands, past a dead zone, within the limits.
            float ratio = Gesture.HandDistance / _base.Distance;
            if (Mathf.Abs(ratio - _lastRatio) >= _config.ScaleDeadZoneRatio) _lastRatio = ratio;
            float scale = Mathf.Clamp(_base.Scale * _lastRatio,
                Mathf.Max(_config.MinScale, InitialScale * _config.MinScaleRatio),
                Mathf.Min(_config.MaxScale, InitialScale * _config.MaxScaleRatio));
            // Turn: the line between the hands, about the vertical only, past a dead zone.
            float turn = Gesture.LineAngle - _base.Angle;
            if (Mathf.Abs(turn) < _config.TurnDeadZoneDegrees) turn = 0f;
            else turn -= Mathf.Sign(turn) * _config.TurnDeadZoneDegrees;
            Quaternion rotation = Quaternion.Euler(0f, _base.Yaw + turn, 0f);
            // The pivot stays on the ray from the head through the hands' midpoint; the battlefield keeps its height.
            HeadPoseState head = Source?.Frame.Head ?? default;
            Vector3 pivot = PivotOnRay(head.Position, _lastMid, _base.Position);
            Vector3 position = pivot - rotation * (_base.PivotLocal * scale);
            _space.Set(position, rotation, scale);
        }

        /// <summary>Where the ray from the eye through a point meets the horizontal plane through `onPlane` (the eye's side, within ten metres; else onPlane).</summary>
        static Vector3 PivotOnRay(Vector3 eye, Vector3 point, Vector3 onPlane)
        {
            Vector3 dir = point - eye;
            if (dir.y < -0.02f)
            {
                float t = (onPlane.y - eye.y) / dir.y;
                if (t > 0f && t < 10f) return eye + dir * t;
            }
            return onPlane;
        }

        // ---- picking ----

        void UpdateHover(SpatialInputFrame frame, double now)
        {
            Hover = null;
            // While two hands are at work a single hand picks nothing.
            if (Gesture.BlocksSingleHand || State == PlacementState.PlacementPreview || State == PlacementState.TrackingLost) { _pick = default; return; }
            HandState hand = frame.Hand(Gesture.ActiveHand);
            if (!hand.Tracked || !hand.RayValid) { _pick = default; return; }   // no ray: no hit, and no old one kept

            Ray ray = _space.WorldToLocalRay(hand.AimPose.ToRay());
            float radius = _config.PickRadiusMetres / Mathf.Max(0.01f, _space.Scale);
            float best = float.MaxValue;
            float bestT = 0f;
            SpatialTarget hit = default;
            for (int i = 0; i < SpatialTarget.PadCount; i++) Consider(true, i, ray, radius, ref best, ref hit, ref bestT);
            for (int i = 0; i < SpatialTarget.GateCount; i++) Consider(false, i, ray, radius, ref best, ref hit, ref bestT);
            if (best == float.MaxValue) { _pick = default; return; }
            Hover = hit;
            _hoverDistance = bestT;
            // The pick is a pinch held on the same target for PickConfirmSeconds; a pinch the interface takes is nothing here.
            if (!hand.Pinching || PinchConsumed || frame.BothPinching) { _pick = default; return; }
            if (!_pick.Active || !_pickTargetSet || _pickTarget.IsPad != hit.IsPad || _pickTarget.Index != hit.Index) { _pick = new Hold { Active = true, Since = now }; _pickTarget = hit; _pickTargetSet = true; }
            _pick.Time = now;
            if (!_pick.Fired && now - _pick.Since >= _config.PickConfirmSeconds) { _pick.Fired = true; Selected?.Invoke(hit); }
        }
        SpatialTarget _pickTarget;
        bool _pickTargetSet;

        void Consider(bool isPad, int index, Ray ray, float radius, ref float best, ref SpatialTarget hit, ref float bestT)
        {
            Vector3 p = isPad ? SpatialTarget.Pad(index) : SpatialTarget.Gate(index);
            Vector3 along = p - ray.origin;
            float t = Vector3.Dot(along, ray.direction);
            if (t < 0f || t > _config.PickMaxDistance / Mathf.Max(0.01f, _space.Scale)) return;
            float d = (along - ray.direction * t).magnitude;
            if (d > radius || d >= best) return;
            best = d;
            bestT = t;
            hit = new SpatialTarget { IsPad = isPad, Index = index };
        }

        // ---- orders ----

        public void Confirm()
        {
            if (State != PlacementState.PlacementPreview) return;
            _wasPlaced = true;
            Set(PlacementState.Placed);
        }

        /// <summary>Back to the preview, from where the battlefield is: it then follows the ray again.</summary>
        public void Replace()
        {
            Gesture.Reset();
            BeginPreview(Source?.Frame ?? new SpatialInputFrame(), keepPlace: true);
        }

        /// <summary>The scale it was placed at; place and turn stay.</summary>
        public void ResetScale()
        {
            _space.Set(_space.Position, _space.Rotation, InitialScale);
        }

        /// <summary>Ends a manipulation and puts the battlefield back where it was when the gesture began.</summary>
        public void Cancel()
        {
            if (State == PlacementState.Manipulating)
            {
                _space.Set(_base.Position, Quaternion.Euler(0f, _base.Yaw, 0f), _base.Scale);
                Gesture.Reset();
                Set(PlacementState.Placed);
            }
            else if (State == PlacementState.PlacementPreview && _wasPlaced)
            {
                // The preview is left for the last placed battlefield.
                _space.Set(PreviewPosition, PreviewRotation, InitialScale);
                Set(PlacementState.Placed);
            }
        }

        void Set(PlacementState state)
        {
            if (state == State) return;
            State = state;
            StateChanged?.Invoke(state);
        }
    }

    static class PoseExtensions
    {
        public static Ray ToRay(this Pose pose) => new Ray(pose.position, pose.rotation * Vector3.forward);
    }
}
