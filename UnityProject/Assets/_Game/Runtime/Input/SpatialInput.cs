// Spatial input (AR02, 2026-11-30): the contract every device-independent part of the AR game reads.
//
// IBattleInputSource stays what it was: the PC interaction's compatibility layer (a pointer and buttons).
// This file is the contract for hands and head, each hand on its own. Nothing in it knows a device: the
// simulated source of the Editor and the Rokid source of the adapter (XRSdk/) both write a
// SpatialInputBuffer, and every reader takes one SpatialInputFrame a frame.
//
// Space of every position here: XR space, the space of the application root (AppRoot), in metres of the
// room. The battlefield's own space and how the two meet is BattlefieldSpace.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace BeyondSight
{
    public enum Handedness { None = 0, Left = 1, Right = 2 }

    public enum TrackingState { None, Tracking, Limited, Lost }

    public struct HandState
    {
        public Handedness Hand;
        public bool Tracked;
        /// <summary>When the pose was measured, in seconds (the source's clock).</summary>
        public double Timestamp;
        public Vector3 ThumbTip;
        public Vector3 IndexTip;
        /// <summary>The middle of thumb tip and index tip.</summary>
        public Vector3 PinchPoint;
        /// <summary>0 (open) to 1 (closed), as the source measures it.</summary>
        public float PinchStrength;
        /// <summary>Held: the hand is pinching now.</summary>
        public bool Pinching;
        /// <summary>The pinch began in this frame.</summary>
        public bool PinchDown;
        /// <summary>The pinch ended in this frame.</summary>
        public bool PinchUp;
        /// <summary>Where the hand's ray starts and where it points.</summary>
        public Pose AimPose;
        /// <summary>False when the hand gives no ray: a reader clears its hit and keeps no old one.</summary>
        public bool RayValid;

        public static HandState None => default;
    }

    public struct HeadPoseState
    {
        public Vector3 Position;
        public Quaternion Rotation;
        public bool Tracked;
        public TrackingState Tracking;
        public double Timestamp;
    }

    /// <summary>One frame of head and hands: the same for every reader of the frame.</summary>
    public sealed class SpatialInputFrame
    {
        public bool IsSimulated;
        public double Timestamp;
        public TrackingState Tracking;
        public HeadPoseState Head;
        public HandState Left;
        public HandState Right;

        public HandState Hand(Handedness hand)
        {
            if (hand == Handedness.Left) return Left;
            if (hand == Handedness.Right) return Right;
            return default;
        }

        public bool BothTracked => Left.Tracked && Right.Tracked;
        public bool AnyTracked => Left.Tracked || Right.Tracked;
        public bool BothPinching => Left.Pinching && Right.Pinching;
        public bool AnyPinchDown => Left.PinchDown || Right.PinchDown;
        public bool AnyPinchUp => Left.PinchUp || Right.PinchUp;
    }

    public interface ISpatialInputSource
    {
        string Name { get; }
        bool IsSimulated { get; }

        /// <summary>The frame being read: made once a frame, the first time it is asked.</summary>
        SpatialInputFrame Frame { get; }
    }

    /// <summary>
    /// The pinch thresholds, as the two ways round: a hand begins to pinch at Enter and lets go only
    /// below Exit, so a hand resting near the threshold does not flicker.
    /// </summary>
    public struct PinchThresholds
    {
        public float Enter;
        public float Exit;

        public static PinchThresholds Default => new PinchThresholds { Enter = 0.75f, Exit = 0.45f };
    }

    /// <summary>
    /// What a source writes, and the frame a reader takes. Poses are state; pinch edges are events that
    /// wait for the next frame, so a pinch that began and ended between two frames is reported in one
    /// frame as both, and an event that arrives after a frame's snapshot waits for the next frame.
    /// </summary>
    public sealed class SpatialInputBuffer : ISpatialInputSource
    {
        struct Hand
        {
            public bool Tracked, Pinching, RayValid;
            public double Timestamp;
            public Vector3 ThumbTip, IndexTip, PinchPoint;
            public float PinchStrength;
            public Pose Aim;
        }

        readonly PinchThresholds _thresholds;
        readonly Hand[] _hands = new Hand[3];
        readonly bool[] _pendDown = new bool[3];
        readonly bool[] _pendUp = new bool[3];
        readonly bool[] _frameDown = new bool[3];
        readonly bool[] _frameUp = new bool[3];
        HeadPoseState _head;
        TrackingState _tracking;
        int _snapshotFrame = int.MinValue;

        public string Name { get; }
        public bool IsSimulated { get; }
        public event Action<Handedness> PinchBegan;    // when it happens, for a source's own needs
        public event Action<Handedness> PinchEnded;

        public SpatialInputBuffer(string name, bool isSimulated, PinchThresholds thresholds)
        {
            Name = name;
            IsSimulated = isSimulated;
            _thresholds = thresholds;
            _tracking = TrackingState.None;
        }

        static int I(Handedness h) => (int)h;

        // ---- what a source writes ----

        public void SetHandTracked(Handedness hand, bool tracked, double timestamp)
        {
            int i = I(hand);
            if (i == 0) return;
            if (tracked == _hands[i].Tracked) { _hands[i].Timestamp = timestamp; return; }
            if (tracked)
            {
                // Back from a loss: nothing is held and nothing is pending, the hand starts idle.
                _hands[i] = default;
                _hands[i].Tracked = true;
            }
            else
            {
                // Lost: a pinch under way ends here and is reported as ended; a pinch that began but was not
                // read yet is dropped, so that a gesture that ended in a loss never looks like a confirm.
                if (_hands[i].Pinching) _pendUp[i] = true;
                _pendDown[i] = false;
                _hands[i] = default;
            }
            _hands[i].Timestamp = timestamp;
        }

        public void SetHandPose(Handedness hand, Vector3 thumbTip, Vector3 indexTip, Pose aim, bool rayValid, double timestamp)
        {
            int i = I(hand);
            if (i == 0) return;
            _hands[i].ThumbTip = thumbTip;
            _hands[i].IndexTip = indexTip;
            _hands[i].PinchPoint = (thumbTip + indexTip) * 0.5f;
            _hands[i].Aim = aim;
            _hands[i].RayValid = rayValid;
            _hands[i].Timestamp = timestamp;
        }

        /// <summary>The measured strength of the pinch; the thresholds decide when it is a pinch.</summary>
        public void SetPinchStrength(Handedness hand, float strength)
        {
            int i = I(hand);
            if (i == 0) return;
            _hands[i].PinchStrength = strength;
            if (!_hands[i].Tracked) return;
            if (!_hands[i].Pinching && strength >= _thresholds.Enter) SetPinching(hand, true);
            else if (_hands[i].Pinching && strength <= _thresholds.Exit) SetPinching(hand, false);
        }

        /// <summary>Says outright whether the hand is pinching (a source that knows).</summary>
        public void SetPinching(Handedness hand, bool pinching)
        {
            int i = I(hand);
            if (i == 0 || !_hands[i].Tracked || pinching == _hands[i].Pinching) return;
            _hands[i].Pinching = pinching;
            if (pinching) { _pendDown[i] = true; PinchBegan?.Invoke(hand); }
            else { _pendUp[i] = true; PinchEnded?.Invoke(hand); }
        }

        public void SetHead(Vector3 position, Quaternion rotation, double timestamp)
        {
            _head.Position = position;
            _head.Rotation = rotation;
            _head.Timestamp = timestamp;
        }

        public void SetHeadTracking(TrackingState state)
        {
            _tracking = state;
            _head.Tracking = state;
            _head.Tracked = state == TrackingState.Tracking || state == TrackingState.Limited;
        }

        public void SetRayValid(Handedness hand, bool rayValid)
        {
            int i = I(hand);
            if (i != 0) _hands[i].RayValid = rayValid && _hands[i].Tracked;
        }

        /// <summary>All hands and the head lost: everything let go, nothing pending, until they are back.</summary>
        public void LoseAll()
        {
            SetHandTracked(Handedness.Left, false, Time.timeAsDouble);
            SetHandTracked(Handedness.Right, false, Time.timeAsDouble);
            SetHeadTracking(TrackingState.Lost);
        }

        /// <summary>The frame that was read is over: for where frames do not advance (an EditMode test).</summary>
        public void NextFrame()
        {
            Snapshot();
            _snapshotFrame = int.MinValue;
        }

        // ---- what a reader takes ----

        HandState Read(Handedness hand)
        {
            int i = I(hand);
            Hand h = _hands[i];
            return new HandState
            {
                Hand = hand,
                Tracked = h.Tracked,
                Timestamp = h.Timestamp,
                ThumbTip = h.ThumbTip,
                IndexTip = h.IndexTip,
                PinchPoint = h.PinchPoint,
                PinchStrength = h.PinchStrength,
                Pinching = h.Pinching,
                PinchDown = _frameDown[i],
                PinchUp = _frameUp[i],
                AimPose = h.Aim,
                RayValid = h.RayValid,
            };
        }

        SpatialInputFrame _snapshot;

        public SpatialInputFrame Frame
        {
            get
            {
                if (_snapshot == null || _snapshotFrame != Time.frameCount)
                {
                Snapshot();
                _snapshot = Read();
                }
                return _snapshot;
            }
        }

        SpatialInputFrame Read()
        {
                return new SpatialInputFrame
                {
                    IsSimulated = IsSimulated,
                    Timestamp = Time.timeAsDouble,
                    Tracking = _tracking,
                    Head = _head,
                    Left = Read(Handedness.Left),
                    Right = Read(Handedness.Right),
                };
        }

        void Snapshot()
        {
            int frame = Time.frameCount;
            if (frame == _snapshotFrame) return;
            _snapshotFrame = frame;
            for (int i = 1; i <= 2; i++)
            {
                _frameDown[i] = _pendDown[i];
                _frameUp[i] = _pendUp[i];
                _pendDown[i] = false;
                _pendUp[i] = false;
            }
        }
    }
}
