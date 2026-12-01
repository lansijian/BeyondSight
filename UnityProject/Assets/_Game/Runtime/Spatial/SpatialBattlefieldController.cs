// Placing the battlefield in the room and moving it with the pointer's orders (AR02, 2026-11-30; the pointer since
// AR03-H2, 2026-12-01). Pure C#: it takes a SpatialInputFrame a frame and writes BattlefieldSpace. The simulator of
// the Editor, the tests and the Rokid source all come through here; there is no second way to move the battlefield.
//
//   WaitingForTracking → PlacementPreview → Placed ⇄ Moving
//   the head's tracking lost at any point → TrackingLost → Recovery → back where it was
//
// The battlefield is never moved by tracking that is gone, and a drag that is cancelled leaves the battlefield
// where it was when the drag began: nothing drifts. A drag is always computed from the base taken when it began,
// never accumulated frame by frame. A click is a press and a release on the same pad or gate; the two-hand
// gestures and the held pinch of AR02 and AR03 are gone (2026-12-01: the device had no usable hand tracking, and
// the Station Pro's controller took their place).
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
        Moving,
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
        struct DragBase
        {
            public Vector3 Position, Hit;
            public Quaternion Rotation;
            public float Scale;
        }

        struct Press
        {
            public bool OnTarget;
            public SpatialTarget Target;
        }

        public const int PickedNothing = -1;

        readonly BattlefieldSpace _space;
        readonly SpatialConfig _config;

        /// <summary>The space this controller moves.</summary>
        public BattlefieldSpace Space => _space;

        public PlacementState State { get; private set; } = PlacementState.WaitingForTracking;

        public ISpatialInputSource Source { get; }

        /// <summary>The scale the battlefield was placed at (its width is InitialWidthMetres then).</summary>
        public float InitialScale { get; private set; } = 1f;

        /// <summary>Where the preview battlefield stands in XR space.</summary>
        public Vector3 PreviewPosition { get; private set; }

        public Quaternion PreviewRotation { get; private set; } = Quaternion.identity;

        /// <summary>The pad or gate the pointer's ray is on, in this frame.</summary>
        public SpatialTarget? Hover { get; private set; }

        /// <summary>How far along the ray (in real metres) the hovered pad or gate stands; infinite when none does.</summary>
        public float HoverDistance => Hover.HasValue ? _hoverDistance * _space.Scale : float.PositiveInfinity;
        float _hoverDistance;

        /// <summary>A click: the button pressed and released on the same pad or gate.</summary>
        public event Action<SpatialTarget> Selected;

        /// <summary>Set by the panel for one frame when the ray was on a panel nearer than the pad behind it: the press is the panel's.</summary>
        public bool PointerConsumed { get; set; }

        /// <summary>The battlefield is being dragged: what was selected is to be let go, so nothing is ordered by accident.</summary>
        public event Action ManipulationBegun;

        /// <summary>True while the order 移动 is on: a press on the battlefield drags it along its plane until the button is let go.</summary>
        public bool MoveMode { get; private set; }

        public bool Dragging => State == PlacementState.Moving;

        /// <summary>The interface's numbers, for its drag of a guard card and its orders.</summary>
        public float DragStartDegrees => _config.DragStartDegrees;
        public float DragStartMetres => _config.DragStartMetres;
        public float ScaleStep => _config.ScaleStep;
        public float RotateStep => _config.RotateStepDegrees;

        public event Action<PlacementState> StateChanged;

        DragBase _drag;
        bool _dragOn;
        Press _press;
        bool _wasPlaced;

        public SpatialBattlefieldController(BattlefieldSpace space, SpatialConfig config, ISpatialInputSource source)
        {
            _space = space;
            _config = config;
            Source = source;
            InitialScale = BattlefieldSpace.ScaleForWidth(config.InitialWidthMetres);
        }

        public string Status
        {
            get
            {
                string text = State + " | scale " + _space.Scale.ToString("0.000") + " (x" + (_space.Scale / InitialScale).ToString("0.00") + ")";
                if (MoveMode) text += " | move mode";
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
                    EndDrag(cancel: true);
                    Hover = null;
                    _press = default;
                    Set(PlacementState.TrackingLost);
                }
                PointerConsumed = false;
                return;
            }

            PointerState p = frame.Pointer;
            switch (State)
            {
                case PlacementState.WaitingForTracking:
                    BeginPreview(frame, keepPlace: false);
                    break;
                case PlacementState.TrackingLost:
                    // Tracking is back. Nothing moves in this frame, and a drag that was under way is not taken up
                    // again: the next one takes its base from where things are now.
                    Set(PlacementState.Recovery);
                    break;
                case PlacementState.Recovery:
                    Set(_wasPlaced ? PlacementState.Placed : PlacementState.PlacementPreview);
                    break;
                case PlacementState.PlacementPreview:
                    StepPreview(frame, now);
                    if (p.Cancel) Cancel();
                    break;
                case PlacementState.Moving:
                    StepMoving(frame);
                    break;
                default:
                    StepPlaced(frame);
                    break;
            }
            UpdateHover(frame);
            PointerConsumed = false;
        }

        // ---- placing ----

        void BeginPreview(SpatialInputFrame frame, bool keepPlace)
        {
            // Where it is now is read before the space is put back to identity (SetIdentity makes it the origin).
            Vector3 at = _space.Position;
            Quaternion turn = _space.Rotation;
            _space.SetIdentity();
            InitialScale = BattlefieldSpace.ScaleForWidth(_config.InitialWidthMetres);
            if (keepPlace)
            {
                PreviewPosition = at;
                PreviewRotation = turn;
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
            PointerState p = frame.Pointer;
            float planeY = frame.Head.Position.y - _config.PlacementPlaneBelowEyes;
            // The battlefield follows the ray, where it meets the plane. A ray the interface takes (it is on a panel, and
            // the panel is the nearer) does not steer the preview: reaching for 确认放置 must not drag the battlefield
            // under the panel (2026-12-01). Without a ray the preview stays where it is.
            if (!PointerConsumed && p.Tracked && p.RayValid)
            {
                Ray ray = p.ToRay();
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
        }

        // ---- placed: the drag of the battlefield ----

        void StepPlaced(SpatialInputFrame frame)
        {
            PointerState p = frame.Pointer;
            if (MoveMode && p.PrimaryDown && p.Tracked && p.RayValid && !PointerConsumed)
            {
                if (RayOnPlane(p, _space.Position.y, out Vector3 hit) && OverBattlefield(hit))
                {
                    // The base: where the battlefield is, and where the ray meets its plane.
                    _drag = new DragBase { Position = _space.Position, Rotation = _space.Rotation, Scale = _space.Scale, Hit = hit };
                    _dragOn = true;
                    ManipulationBegun?.Invoke();
                    Set(PlacementState.Moving);
                    return;
                }
            }
            Set(PlacementState.Placed);
        }

        void StepMoving(SpatialInputFrame frame)
        {
            PointerState p = frame.Pointer;
            // The back key, or a pointer that stops tracking or giving a ray (its button is reported as let go then):
            // the drag is cancelled, the battlefield goes back to where it was when the drag began.
            if (p.Cancel || !p.Tracked || !p.RayValid) { EndDrag(cancel: true); Set(PlacementState.Placed); return; }
            // Let go: the battlefield stays where the drag brought it.
            if (!p.PrimaryHeld) { EndDrag(cancel: false); Set(PlacementState.Placed); return; }
            if (!RayOnPlane(p, _drag.Position.y, out Vector3 hit)) return;
            Vector3 move = hit - _drag.Hit;
            if (move.magnitude < _config.MoveDeadZoneMetres) return;
            _space.Set(_drag.Position + move, _drag.Rotation, _drag.Scale);
        }

        /// <summary>Where the pointer's ray meets a horizontal plane, on the pointer's side (within ten metres).</summary>
        bool RayOnPlane(PointerState p, float planeY, out Vector3 hit)
        {
            Ray ray = p.ToRay();
            hit = default;
            if (Mathf.Abs(ray.direction.y) < 0.02f) return false;
            float t = (planeY - ray.origin.y) / ray.direction.y;
            if (t <= 0f || t > 10f) return false;
            hit = ray.origin + ray.direction * t;
            return true;
        }

        /// <summary>Whether a point of the room, on the battlefield's plane, is over the battlefield's ground.</summary>
        bool OverBattlefield(Vector3 point)
        {
            Bounds b = BattlefieldSpace.LocalBounds;
            Vector3 local = _space.WorldToLocal(point);
            float mx = b.extents.x + 1f, mz = b.extents.z + 1f;
            float dx = local.x - b.center.x, dz = local.z - b.center.z;
            return Mathf.Abs(dx) <= mx && Mathf.Abs(dz) <= mz;
        }

        void EndDrag(bool cancel)
        {
            if (_dragOn && cancel) _space.Set(_drag.Position, _drag.Rotation, _drag.Scale);
            _dragOn = false;
        }

        // ---- picking ----

        void UpdateHover(SpatialInputFrame frame)
        {
            Hover = null;
            PointerState p = frame.Pointer;
            if (State == PlacementState.PlacementPreview || State == PlacementState.TrackingLost) { _press = default; return; }
            if (!p.Tracked || !p.RayValid) { _press = default; return; }   // no ray: no hit, and no old one kept

            Ray ray = _space.WorldToLocalRay(p.ToRay());
            float radius = _config.PickRadiusMetres / Mathf.Max(0.01f, _space.Scale);
            float best = float.MaxValue;
            float bestT = 0f;
            SpatialTarget hit = default;
            for (int i = 0; i < SpatialTarget.PadCount; i++) Consider(true, i, ray, radius, ref best, ref hit, ref bestT);
            for (int i = 0; i < SpatialTarget.GateCount; i++) Consider(false, i, ray, radius, ref best, ref hit, ref bestT);
            if (best != float.MaxValue) { Hover = hit; _hoverDistance = bestT; }

            // The click: the button pressed and released on one target. A press the interface took is nothing here,
            // and the cancel key drops a press under way.
            if (p.PrimaryDown) _press = new Press { OnTarget = Hover.HasValue && !PointerConsumed, Target = Hover ?? default };
            if (p.Cancel) _press = default;
            if (p.PrimaryUp)
            {
                if (_press.OnTarget && Hover.HasValue && _press.Target.IsPad == Hover.Value.IsPad && _press.Target.Index == Hover.Value.Index)
                    Selected?.Invoke(Hover.Value);
                _press = default;
            }
        }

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

        /// <summary>The order 移动: on, the next press on the battlefield drags it; off, the battlefield stays.</summary>
        public void SetMoveMode(bool on)
        {
            MoveMode = on && State == PlacementState.Placed;
        }

        /// <summary>Confirms the place of the preview: the battlefield stays where it is.</summary>
        public void Confirm()
        {
            if (State != PlacementState.PlacementPreview) return;
            _wasPlaced = true;
            Set(PlacementState.Placed);
        }

        /// <summary>Back to the preview, from where the battlefield is: it then follows the ray again.</summary>
        public void Replace()
        {
            MoveMode = false;
            EndDrag(cancel: true);
            BeginPreview(Source?.Frame ?? new SpatialInputFrame(), keepPlace: true);
        }

        /// <summary>One press of 放大 or 缩小: the scale by a share of itself, place and turn kept, within the limits.</summary>
        public void ScaleBy(float ratio)
        {
            float scale = Mathf.Clamp(_space.Scale * (1f + ratio), MinScale(), MaxScale());
            _space.Set(_space.Position, _space.Rotation, scale);
        }

        /// <summary>The scale it was placed at; place and turn stay.</summary>
        public void ResetScale()
        {
            _space.Set(_space.Position, _space.Rotation, InitialScale);
        }

        /// <summary>One press of 左旋 or 右旋: the battlefield turns about the vertical, its place and scale kept.</summary>
        public void RotateBy(float degrees)
        {
            Quaternion rotation = Quaternion.Euler(0f, degrees, 0f) * _space.Rotation;
            Vector3 e = rotation.eulerAngles;
            rotation = Quaternion.Euler(0f, e.y, 0f);
            _space.Set(_space.Position, rotation, _space.Scale);
        }

        /// <summary>
        /// The order 复位: the battlefield goes back to where a first placement puts it — a metre ahead of the eyes
        /// on their plane, its far side away, at the scale it was first placed at — and stays there.
        /// </summary>
        public void Reset()
        {
            MoveMode = false;
            EndDrag(cancel: true);
            BeginPreview(Source?.Frame ?? new SpatialInputFrame(), keepPlace: false);
            Confirm();
        }

        /// <summary>
        /// The back key while nothing is dragged: a preview is left for the last placed battlefield. (A drag under
        /// way is cancelled by StepMoving; the panels close by the interface.)
        /// </summary>
        public void Cancel()
        {
            if (State == PlacementState.PlacementPreview && _wasPlaced)
            {
                // The preview is left for the last placed battlefield.
                _space.Set(PreviewPosition, PreviewRotation, InitialScale);
                Set(PlacementState.Placed);
            }
            else if (State == PlacementState.Placed) MoveMode = false;
        }

        float MinScale() => Mathf.Max(_config.MinScale, InitialScale * _config.MinScaleRatio);
        float MaxScale() => Mathf.Min(_config.MaxScale, InitialScale * _config.MaxScaleRatio);

        void Set(PlacementState state)
        {
            if (state == State) return;
            State = state;
            StateChanged?.Invoke(state);
        }
    }
}
