// The battlefield in the room, placed once (AR02, 2026-11-30; fixed since AR03-H3, 2026-12-01). Pure C#: it takes a
// SpatialInputFrame a frame and writes BattlefieldSpace. The simulator of the Editor, the tests and the Rokid source
// all come through here; there is no second way to place the battlefield.
//
//   WaitingForTracking → (head tracked, steady) → Placed ⇄ TrackingLost → Recovery → Placed
//
// The battlefield is placed ONCE: when the head's tracking has been steady for a moment, its place, turn and scale
// are set from where the head is then, the bounds of the battlefield and the field of view of the device — and from
// then on nothing moves them. Not the pointer's ray (AR03-H2 let the preview follow it: on the device the whole
// battlefield and its interface swung with the Station in the player's hand — the user's report of 2026-12-01), not
// the head, not the tracking coming back after a loss, not a new battle. The two-hand gestures, the drag of the move
// order and the scale / turn orders are gone from the game with it (they are in the history of fix/ar03-controller-only).
// A re-anchoring — a new place from where the head is now — exists as one explicit call (Reanchor); nothing in the
// interface calls it in this build.
//
// What the pointer does here: hover a pad or a rift gate with its ray, and click one — the button pressed and released
// on the same target.
using System;
using BeyondSight.Core.Rules;
using BeyondSight.Boot;
using UnityEngine;

namespace BeyondSight.Spatial
{
    public enum PlacementState
    {
        WaitingForTracking,
        Placed,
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
        struct Press
        {
            public bool OnTarget;
            public SpatialTarget Target;
        }

        readonly BattlefieldSpace _space;
        readonly SpatialConfig _config;

        /// <summary>The space this controller placed.</summary>
        public BattlefieldSpace Space => _space;

        public PlacementState State { get; private set; } = PlacementState.WaitingForTracking;

        public ISpatialInputSource Source { get; }

        /// <summary>The scale the battlefield was placed at (its width is InitialWidthMetres then).</summary>
        public float InitialScale { get; private set; } = 1f;

        /// <summary>Where the battlefield's origin stands in the room (tracking space); its +z points away from where the head was.</summary>
        public Vector3 AnchorPosition { get; private set; }

        public Quaternion AnchorRotation { get; private set; } = Quaternion.identity;

        /// <summary>The head's pose the battlefield was placed from: what the fixed panels face.</summary>
        public HeadPoseState AnchorHead { get; private set; }

        /// <summary>How far before the eyes the battlefield's origin was put, in metres.</summary>
        public float AnchorDistance { get; private set; }

        /// <summary>Raised once, when the battlefield has been placed. The interface puts its fixed panels by it.</summary>
        public event Action Placed;

        /// <summary>The pad or gate the pointer's ray is on, in this frame.</summary>
        public SpatialTarget? Hover { get; private set; }

        /// <summary>How far along the ray (in real metres) the hovered pad or gate stands; infinite when none does.</summary>
        public float HoverDistance => Hover.HasValue ? _hoverDistance * _space.Scale : float.PositiveInfinity;
        float _hoverDistance;

        /// <summary>The interface's numbers for its drag of a guard card.</summary>
        public float DragStartDegrees => _config.DragStartDegrees;
        public float DragStartMetres => _config.DragStartMetres;

        /// <summary>A click: the button pressed and released on the same pad or gate.</summary>
        public event Action<SpatialTarget> Selected;

        /// <summary>Set by the panel for one frame when the ray was on a panel nearer than the pad behind it: the press is the panel's.</summary>
        public bool PointerConsumed { get; set; }

        public event Action<PlacementState> StateChanged;

        Press _press;
        double _trackedSince = -1.0;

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
                string text = State + " | scale " + _space.Scale.ToString("0.000") + " | anchor " + AnchorPosition.ToString("0.00");
                if (Source != null && Source.IsSimulated) text += " | SIMULATED";
                return text;
            }
        }

        // ---- one frame ----

        public void Step(SpatialInputFrame frame, double now)
        {
            // The head's tracking governs everything: without it nothing in the room has a place. The battlefield keeps
            // the place it has; a press under way is dropped.
            if (!frame.Head.Tracked)
            {
                if (State == PlacementState.Placed)
                {
                    Hover = null;
                    _press = default;
                    Set(PlacementState.TrackingLost);
                }
                _trackedSince = -1.0;
                PointerConsumed = false;
                return;
            }

            switch (State)
            {
                case PlacementState.WaitingForTracking:
                    // The head's pose is taken once it has been steady for a moment, so that the battlefield is not placed
                    // from a pose the tracking was still settling on.
                    if (_trackedSince < 0.0) _trackedSince = now;
                    if (now - _trackedSince >= _config.SteadySeconds) PlaceOnce(frame.Head);
                    break;
                case PlacementState.TrackingLost:
                    // Tracking is back: the battlefield is where it was. Nothing is placed again and nothing moves.
                    Set(PlacementState.Recovery);
                    break;
                case PlacementState.Recovery:
                    Set(PlacementState.Placed);
                    break;
            }
            UpdateHover(frame);
            ReadEdges(frame);
            PointerConsumed = false;
        }

        // ---- placing, once ----

        /// <summary>
        /// The one placement: the battlefield before the eyes on a plane below them, as wide as InitialWidthMetres, its
        /// +z away from where the head looks (as the PC game's own camera sees it) — and far enough that its width
        /// fills no more than FitShareOfView of the device's horizontal field of view (the Rokid Max Pro's is 50°
        /// diagonal: about 44° across, not the simulator's 90°), never nearer than AnchorDistanceMin.
        /// </summary>
        void PlaceOnce(HeadPoseState head)
        {
            InitialScale = BattlefieldSpace.ScaleForWidth(_config.InitialWidthMetres);
            Vector3 forward = head.Rotation * Vector3.forward;
            forward.y = 0f;
            forward = forward.sqrMagnitude < 0.0001f ? Vector3.forward : forward.normalized;
            float halfWidth = _config.InitialWidthMetres * 0.5f;
            float halfAngle = _config.DeviceHorizontalFovDegrees * 0.5f * _config.FitShareOfView * Mathf.Deg2Rad;
            // The nearest edge of the battlefield's ground (the lanes begin before the origin, on the player's side):
            // the width has to fit in the field of view from there.
            Bounds b = BattlefieldSpace.LocalBounds;
            float nearEdge = (b.center.z - b.extents.z) * InitialScale;   // local +z points away from the player
            float distance = halfWidth / Mathf.Tan(halfAngle) - Mathf.Min(0f, nearEdge);
            distance = Mathf.Clamp(distance, _config.AnchorDistanceMin, _config.AnchorDistanceMax);
            AnchorPosition = new Vector3(head.Position.x, head.Position.y - _config.PlacementPlaneBelowEyes, head.Position.z) + forward * distance;
            // The battlefield faces the player from the -z side. A positive local x rotation turns its top normal
            // away from the player, exposing the underside. Use the negative pitch for a front-facing overhead view.
            AnchorRotation = Quaternion.LookRotation(forward, Vector3.up) * Quaternion.Euler(-_config.BattlefieldPitchDegrees, 0f, 0f);
            AnchorHead = head;
            AnchorDistance = distance;
            _space.Set(AnchorPosition, AnchorRotation, InitialScale);
            Set(PlacementState.Placed);
            Debug.Log("[AR] battlefield placed once: " + distance.ToString("0.00") + " m before the eyes, " + _config.InitialWidthMetres.ToString("0.00") +
                      " m wide, at " + AnchorPosition.ToString("0.00") + " (room), yaw " + AnchorRotation.eulerAngles.y.ToString("0") +
                      ", head " + head.Position.ToString("0.00") + " tracked " + head.Tracking);
            Placed?.Invoke();
        }

        /// <summary>
        /// An explicit new placement from where the head is now: one call, one new place (nothing in the interface
        /// calls it in this build). The pointer's ray has no part in it.
        /// </summary>
        public void Reanchor()
        {
            SpatialInputFrame frame = Source?.Frame;
            if (frame == null || !frame.Head.Tracked) return;
            PlaceOnce(frame.Head);
        }

        // ---- hovering and clicking ----

        /// <summary>
        /// Where the pointer's ray is this frame: a pad, a gate, or nothing. The view calls it before the interface
        /// reads the frame, so that the interface's "is the panel nearer than the pad?" is about this frame's ray, and
        /// Step calls it again. Nothing is read of the button here.
        /// </summary>
        public void UpdateHover(SpatialInputFrame frame)
        {
            Hover = null;
            PointerState p = frame.Pointer;
            if (State != PlacementState.Placed && State != PlacementState.Recovery) { _press = default; return; }
            if (!p.Tracked || !p.RayValid) { _press = default; return; }   // no ray: no hit, and no old one kept

            Ray ray = _space.WorldToLocalRay(p.ToRay());
            float radius = _config.PickRadiusMetres / Mathf.Max(0.01f, _space.Scale);
            float best = float.MaxValue;
            float bestT = 0f;
            SpatialTarget hit = default;
            for (int i = 0; i < SpatialTarget.PadCount; i++) Consider(true, i, ray, radius, ref best, ref hit, ref bestT);
            for (int i = 0; i < SpatialTarget.GateCount; i++) Consider(false, i, ray, radius, ref best, ref hit, ref bestT);
            if (best != float.MaxValue) { Hover = hit; _hoverDistance = bestT; }

        }

        /// <summary>
        /// The button's edges of this frame, once: the click is the button pressed and released on one target. A press
        /// the interface took is nothing here, and the cancel key drops a press under way. Called by Step, after the
        /// interface has said whether the ray was on a panel (never by the view, which only wants the hover).
        /// </summary>
        void ReadEdges(SpatialInputFrame frame)
        {
            PointerState p = frame.Pointer;
            if (!p.Tracked || !p.RayValid) return;
            if (p.PrimaryDown) _press = new Press { OnTarget = Hover.HasValue && !PointerConsumed, Target = Hover ?? default };
            if (p.Cancel) _press = default;
            if (p.PrimaryUp)
            {
                if (_press.OnTarget && Hover.HasValue && _press.Target.IsPad == Hover.Value.IsPad && _press.Target.Index == Hover.Value.Index)
                {
                    Debug.Log("[AR] click " + Hover.Value.Name);
                    Selected?.Invoke(Hover.Value);
                }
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

        /// <summary>Nothing to cancel: the battlefield keeps its place whatever happens to the pointer.</summary>
        public void Cancel() { }

        void Set(PlacementState state)
        {
            if (state == State) return;
            State = state;
            StateChanged?.Invoke(state);
        }
    }
}
