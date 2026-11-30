// The gesture state machine of the spatial game (AR02, 2026-11-30). Pure C#: the simulator of the Editor
// and the Rokid source feed it the same SpatialInputFrame, and the tests feed it made-up frames.
//
//   Idle  →  SingleHandPointing  →  SingleHandSelect  →  …
//   both hands tracked and pinching for ConfirmSeconds  →  DualHandPending  →  DualHandManipulation
//   a hand lost while two are at work  →  TrackingLost  (the battlefield keeps its last place)
//   back with no pinch  →  Idle, and the next gesture takes its base anew
//
// While two hands are at work (pending, manipulating, or lost in the middle of it) single-hand actions are
// blocked: no pad is picked and no rift confirmed under a gesture that uses both hands.
using System;
using UnityEngine;

namespace BeyondSight.Spatial
{
    public enum GestureState
    {
        Idle,
        SingleHandPointing,
        SingleHandSelect,
        DualHandPending,
        DualHandManipulation,
        TrackingLost,
        Cancelled
    }

    public sealed class TwoHandGesture
    {
        /// <summary>A value followed with a little lag: the new value's share is the share a second takes, per the time passed.</summary>
        struct Follow
        {
            Vector3 _value;
            float _number;
            bool _has, _hasNumber;

            public void Reset(Vector3 value, float number) { _value = value; _number = number; _has = true; _hasNumber = true; }
            public Vector3 Vector(Vector3 target, float perSecond, double deltaTime)
            {
                if (!_has) { Reset(target, 0f); return target; }
                float k = 1f - Mathf.Exp(-perSecond * (float)deltaTime);
                _value += (target - _value) * k;
                return _value;
            }
            public float Scalar(float target, float perSecond, double deltaTime)
            {
                if (!_hasNumber) { _number = target; _hasNumber = true; return target; }
                float k = 1f - Mathf.Exp(-perSecond * (float)deltaTime);
                _number += (target - _number) * k;
                return _number;
            }
        }

        readonly SpatialConfig _config;
        Follow _mid = new Follow(), _left = new Follow(), _right = new Follow();
        double _pendingSince;
        double _lastTime = -1.0;

        public GestureState State { get; private set; } = GestureState.Idle;

        /// <summary>The hand a single-hand action belongs to: the right hand when it is tracked, else the left.</summary>
        public Handedness ActiveHand { get; private set; } = Handedness.None;

        public bool BlocksSingleHand =>
            State == GestureState.DualHandPending || State == GestureState.DualHandManipulation || State == GestureState.TrackingLost;

        public bool TwoHandsAtWork => State == GestureState.DualHandPending || State == GestureState.DualHandManipulation;

        // ---- what a reader of the frame sees: followed with a lag, as the gesture saw them ----

        public Vector3 LeftPinch { get; private set; }
        public Vector3 RightPinch { get; private set; }
        public Vector3 Midpoint { get; private set; }
        public float HandDistance { get; private set; }

        /// <summary>The turn of the line from the left hand to the right hand about the vertical, in degrees.</summary>
        public float LineAngle { get; private set; }

        /// <summary>Raised once when the gesture becomes a manipulation: the reader takes its base now.</summary>
        public event Action ManipulationStarted;

        public TwoHandGesture(SpatialConfig config)
        {
            _config = config;
        }

        public void Reset()
        {
            State = GestureState.Idle;
            ActiveHand = Handedness.None;
        }

        public static float AngleOf(Vector3 left, Vector3 right)
        {
            Vector3 line = right - left;
            return Mathf.Atan2(line.x, line.z) * Mathf.Rad2Deg;
        }

        static float AngleDelta(float from, float to)
        {
            float d = Mathf.Repeat(to - from, 360f);
            if (d > 180f) d -= 360f;
            return d;
        }

        /// <summary>One frame.</summary>
        public void Step(SpatialInputFrame frame, double now)
        {
            double dt = _lastTime < 0.0 ? 0.0 : System.Math.Min(0.1, now - _lastTime);
            _lastTime = now;
            HandState l = frame.Left, r = frame.Right;
            float follow = _config.LowPassPerSecond;

            // Two hands at work: hold, or end, or lose.
            if (TwoHandsAtWork)
            {
                if (!l.Tracked || !r.Tracked)
                {
                    EndTwoHands(GestureState.TrackingLost);
                    return;
                }
                TrackHands(l, r, follow, dt);
                if (!l.Pinching || !r.Pinching || l.PinchUp || r.PinchUp)
                {
                    EndTwoHands(GestureState.Idle);   // let go: the battlefield keeps where it is
                    return;
                }
                if (State == GestureState.DualHandPending && now - _pendingSince >= _config.ConfirmSeconds)
                {
                    State = GestureState.DualHandManipulation;
                    ManipulationStarted?.Invoke();
                }
                return;
            }

            if (State == GestureState.TrackingLost)
            {
                // Back at once when both hands are tracked and neither pinches: the next gesture starts from scratch.
                // And back when nobody pinches for a moment (AR03, 2026-12-01): a player who goes on with one hand
                // while the other is out of view must not be left with everything blocked until that hand returns.
                if (frame.BothTracked && !l.Pinching && !r.Pinching) State = GestureState.Idle;
                else if (!l.Pinching && !r.Pinching && now - _lostSince >= _config.LostGraceSeconds) State = GestureState.Idle;
                else return;
            }

            // Both hands pinching: a gesture of two hands begins.
            if (l.Tracked && r.Tracked && l.Pinching && r.Pinching)
            {
                _pendingSince = now;
                _mid.Reset((l.PinchPoint + r.PinchPoint) * 0.5f, 0f);
                _left.Reset(l.PinchPoint, 0f);
                _right.Reset(r.PinchPoint, 0f);
                TrackHands(l, r, follow, 0.0);
                State = GestureState.DualHandPending;
                ActiveHand = Handedness.None;
                return;
            }

            // One hand at most.
            if (State == GestureState.SingleHandPointing || State == GestureState.SingleHandSelect)
            {
                HandState h = frame.Hand(ActiveHand);
                if (!h.Tracked || (!h.RayValid && State == GestureState.SingleHandPointing))
                {
                    State = GestureState.Idle;
                    ActiveHand = Handedness.None;
                }
                else if (State == GestureState.SingleHandPointing && h.PinchDown) State = GestureState.SingleHandSelect;
                else if (State == GestureState.SingleHandSelect && h.PinchUp) State = GestureState.SingleHandPointing;
            }
            if (State == GestureState.Idle)
            {
                ActiveHand = r.Tracked && r.RayValid ? Handedness.Right : l.Tracked && l.RayValid ? Handedness.Left : Handedness.None;
                if (ActiveHand != Handedness.None) State = GestureState.SingleHandPointing;
            }
            if (l.Tracked) LeftPinch = l.PinchPoint;
            if (r.Tracked) RightPinch = r.PinchPoint;
        }

        void TrackHands(HandState l, HandState r, float follow, double dt)
        {
            LeftPinch = _left.Vector(l.PinchPoint, follow, dt);
            RightPinch = _right.Vector(r.PinchPoint, follow, dt);
            Midpoint = _mid.Vector((LeftPinch + RightPinch) * 0.5f, follow, dt);
            HandDistance = Vector3.Distance(LeftPinch, RightPinch);
            float angle = AngleOf(LeftPinch, RightPinch);
            // The angle follows through the shortest way round, so a line crossing ±180° does not spin the field.
            LineAngle += AngleDelta(LineAngle, angle) * (dt <= 0.0 ? 1f : 1f - Mathf.Exp(-follow * (float)dt));
        }

        void EndTwoHands(GestureState to)
        {
            State = to;
            _lostSince = _lastTime;
        }
        double _lostSince;
    }
}
