// Spatial input (AR02, 2026-11-30; one pointer since AR03-H2, 2026-12-01): the contract every device-independent
// part of the AR game reads.
//
// IBattleInputSource stays what it was: the PC interaction's compatibility layer (a pointer and buttons).
// This file is the contract of THE pointer and the head. Nothing in it knows a device: the simulated source of
// the Editor and the Rokid source of the adapter (XRSdk/) both write a SpatialInputBuffer, and every reader takes
// one SpatialInputFrame a frame.
//
// The pointer is the Station Pro's 3DoF controller ray on a device and the mouse in the simulator, with the same
// meaning in both: where the ray starts and points, whether it can be used now, and the primary button as a
// press, a hold and a release — the mouse's down, held and up. A cancel (the back key, the right mouse button)
// lets go of what was under way. There are no hands in this contract any more: the gestures of AR02 and AR03 were
// taken out of the device build on 2026-12-01 (they are in the history of the repository, fix/ar03-device-bootstrap).
//
// Space of every position here: XR space, the space of the application root (AppRoot), in metres of the
// room. The battlefield's own space and how the two meet is BattlefieldSpace.
using System;
using UnityEngine;

namespace BeyondSight
{
    public enum TrackingState { None, Tracking, Limited, Lost }

    public struct HeadPoseState
    {
        public Vector3 Position;
        public Quaternion Rotation;
        public bool Tracked;
        public TrackingState Tracking;
        public double Timestamp;
    }

    /// <summary>The one pointer of the spatial game, in one frame.</summary>
    public struct PointerState
    {
        /// <summary>The controller is tracked: its ray means something.</summary>
        public bool Tracked;
        public TrackingState Tracking;
        /// <summary>False when the pointer gives no ray this frame: a reader clears its hit and keeps no old one.</summary>
        public bool RayValid;
        /// <summary>Where the ray starts and where it points, in tracking space.</summary>
        public Pose Ray;
        /// <summary>The primary button went down in this frame.</summary>
        public bool PrimaryDown;
        /// <summary>The primary button is down now.</summary>
        public bool PrimaryHeld;
        /// <summary>The primary button went up in this frame (also when the pointer was lost while it was down).</summary>
        public bool PrimaryUp;
        /// <summary>The cancel button was pressed in this frame.</summary>
        public bool Cancel;
        /// <summary>Steps of a direction pad this frame: x to the right, y up. Zero when there is none.</summary>
        public Vector2 Navigate;
        /// <summary>When the ray was measured, in seconds (the source's clock).</summary>
        public double Timestamp;

        public Ray ToRay() => new Ray(Ray.position, Ray.rotation * Vector3.forward);
    }

    /// <summary>One frame of head and pointer: the same for every reader of the frame.</summary>
    public sealed class SpatialInputFrame
    {
        public bool IsSimulated;
        public double Timestamp;
        public TrackingState Tracking;
        public HeadPoseState Head;
        public PointerState Pointer;
    }

    public interface ISpatialInputSource
    {
        string Name { get; }
        bool IsSimulated { get; }

        /// <summary>The frame being read: made once a frame, the first time it is asked.</summary>
        SpatialInputFrame Frame { get; }
    }

    /// <summary>
    /// What a source writes, and the frame a reader takes. The ray and the button's state are state; the button's
    /// edges and the cancel are events that wait for the next frame, so a press that began and ended between two
    /// frames is reported in one frame as both, and an event that arrives after a frame's snapshot waits for the
    /// next frame. A pointer that is lost lets go of the button it held: the release is reported, a press that began
    /// but was not read yet is dropped, so that a button that went down in a loss never looks like a click.
    /// </summary>
    public sealed class SpatialInputBuffer : ISpatialInputSource
    {
        PointerState _p;
        bool _pendDown, _pendUp, _pendCancel;
        Vector2 _navigate;
        HeadPoseState _head;
        TrackingState _tracking;
        int _snapshotFrame = int.MinValue;
        SpatialInputFrame _snapshot;

        public string Name { get; }
        public bool IsSimulated { get; }
        public event Action PrimaryBegan;    // when it happens, for a source's own needs
        public event Action PrimaryEnded;

        public SpatialInputBuffer(string name, bool isSimulated)
        {
            Name = name;
            IsSimulated = isSimulated;
            _tracking = TrackingState.None;
        }

        // ---- what a source writes ----

        public void SetPointerTracked(bool tracked, TrackingState state, double timestamp)
        {
            _p.Tracking = state;
            if (!tracked)
            {
                if (_p.PrimaryHeld) { _p.PrimaryHeld = false; _pendUp = true; PrimaryEnded?.Invoke(); }
                _pendDown = false;
                _p.RayValid = false;
            }
            _p.Tracked = tracked;
            _p.Timestamp = timestamp;
        }

        public void SetRay(Pose ray, bool valid, double timestamp)
        {
            _p.Ray = ray;
            _p.RayValid = valid && _p.Tracked;
            _p.Timestamp = timestamp;
        }

        /// <summary>The primary button's state; the buffer makes the edges of it.</summary>
        public void SetPrimary(bool down)
        {
            if (down == _p.PrimaryHeld) return;
            _p.PrimaryHeld = down;
            if (down) { _pendDown = true; PrimaryBegan?.Invoke(); }
            else { _pendUp = true; PrimaryEnded?.Invoke(); }
        }

        public void SetCancel() => _pendCancel = true;

        public void SetNavigate(Vector2 steps) => _navigate += steps;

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

        /// <summary>The pointer and the head lost: the button let go, nothing pending, until they are back.</summary>
        public void LoseAll()
        {
            SetPointerTracked(false, TrackingState.Lost, Time.timeAsDouble);
            SetHeadTracking(TrackingState.Lost);
        }

        /// <summary>The frame that was read is over: for where frames do not advance (an EditMode test).</summary>
        public void NextFrame()
        {
            Snapshot();
            _snapshotFrame = int.MinValue;
        }

        // ---- what a reader takes ----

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
            PointerState p = _p;
            p.PrimaryDown = _frameDown;
            p.PrimaryUp = _frameUp;
            p.Cancel = _frameCancel;
            p.Navigate = _frameNavigate;
            return new SpatialInputFrame
            {
                IsSimulated = IsSimulated,
                Timestamp = Time.timeAsDouble,
                Tracking = _tracking,
                Head = _head,
                Pointer = p,
            };
        }

        bool _frameDown, _frameUp, _frameCancel;
        Vector2 _frameNavigate;

        void Snapshot()
        {
            int frame = Time.frameCount;
            if (frame == _snapshotFrame) return;
            _snapshotFrame = frame;
            _frameDown = _pendDown;
            _frameUp = _pendUp;
            _frameCancel = _pendCancel;
            _frameNavigate = _navigate;
            _pendDown = _pendUp = _pendCancel = false;
            _navigate = Vector2.zero;
        }
    }

    static class PoseExtensions
    {
        public static Ray ToRay(this Pose pose) => new Ray(pose.position, pose.rotation * Vector3.forward);
    }
}
