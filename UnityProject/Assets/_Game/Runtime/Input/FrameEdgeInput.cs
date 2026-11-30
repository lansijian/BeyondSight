// Held state and the edges of a frame, for a source whose data arrives as state or as events.
//
// A device, a script or a test writes what is held and what was pressed or released. The edges are events,
// kept in line until they are read: nothing that happened between two frames is lost, not even a press that
// was released again at once (it is reported as pressed and released in the same frame). The frame is read
// through a snapshot that is made once a frame, the first time anything is asked: every reader of the frame
// sees the same thing, whatever order they run in. An event that arrives after the snapshot of a frame was
// made waits for the next frame.
//
// Shared by SimulatedXRInputProvider (scripted) and the Rokid adapter's sources (XRSdk/).
// Outside the player loop (an EditMode test, where frames do not advance) NextFrame() marks a frame.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace BeyondSight
{
    public sealed class FrameEdgeInput
    {
        readonly HashSet<KeyCode> _keysHeld = new HashSet<KeyCode>();
        readonly HashSet<int> _buttonsHeld = new HashSet<int>();

        // events waiting for the next frame
        HashSet<KeyCode> _pendKeysDown = new HashSet<KeyCode>();
        HashSet<KeyCode> _pendKeysUp = new HashSet<KeyCode>();
        HashSet<int> _pendButtonsDown = new HashSet<int>();
        HashSet<int> _pendButtonsUp = new HashSet<int>();
        // the events of the frame being read
        HashSet<KeyCode> _keysDown = new HashSet<KeyCode>();
        HashSet<KeyCode> _keysUp = new HashSet<KeyCode>();
        HashSet<int> _buttonsDown = new HashSet<int>();
        HashSet<int> _buttonsUp = new HashSet<int>();

        int _snapshotFrame = int.MinValue;
        Vector2 _pointer;
        Vector2 _scrollNow, _scrollInFrame;

        public void SetPointer(Vector2 screenPosition) => _pointer = screenPosition;

        /// <summary>Scroll of the frame: added to what the frame already has, gone at its end.</summary>
        public void AddScroll(Vector2 delta) => _scrollNow += delta;

        public void KeyDown(KeyCode key)
        {
            if (_keysHeld.Add(key)) _pendKeysDown.Add(key);
        }

        public void KeyUp(KeyCode key)
        {
            if (_keysHeld.Remove(key)) _pendKeysUp.Add(key);
        }

        public void ButtonDown(int button)
        {
            if (_buttonsHeld.Add(button)) _pendButtonsDown.Add(button);
        }

        public void ButtonUp(int button)
        {
            if (_buttonsHeld.Remove(button)) _pendButtonsUp.Add(button);
        }

        /// <summary>
        /// A press of one frame: pressed and released in the same frame, never held. For a click.
        /// </summary>
        public void Click(KeyCode key)
        {
            _pendKeysDown.Add(key);
            _pendKeysUp.Add(key);
        }

        /// <summary>A pinch that selects: a button pressed and released in the same frame.</summary>
        public void ClickButton(int button = 0)
        {
            _pendButtonsDown.Add(button);
            _pendButtonsUp.Add(button);
        }

        /// <summary>
        /// Every hand let go at once (the hands were lost). What was held is reported as released, so that
        /// nothing waits for a release that never comes. A press that was not read yet is dropped and not
        /// turned into a release: a gesture that ended before anyone saw it must not look like a click.
        /// Nothing is held afterwards.
        /// </summary>
        public void ReleaseAll()
        {
            foreach (var k in _keysHeld) _pendKeysUp.Add(k);
            foreach (var b in _buttonsHeld) _pendButtonsUp.Add(b);
            _keysHeld.Clear();
            _buttonsHeld.Clear();
            _pendKeysDown.Clear();
            _pendButtonsDown.Clear();
        }

        /// <summary>
        /// The frame that was read is over: the next reading opens the next frame, even where
        /// Time.frameCount does not move (an EditMode test).
        /// </summary>
        public void NextFrame()
        {
            Snapshot();
            _snapshotFrame = int.MinValue;
        }

        void Snapshot()
        {
            int frame = Time.frameCount;
            if (frame == _snapshotFrame) return;
            _snapshotFrame = frame;
            // The events that waited become this frame's; what was this frame's is emptied and waits again.
            Swap(ref _keysDown, ref _pendKeysDown); _pendKeysDown.Clear();
            Swap(ref _keysUp, ref _pendKeysUp); _pendKeysUp.Clear();
            Swap(ref _buttonsDown, ref _pendButtonsDown); _pendButtonsDown.Clear();
            Swap(ref _buttonsUp, ref _pendButtonsUp); _pendButtonsUp.Clear();
            _scrollInFrame = _scrollNow;
            _scrollNow = Vector2.zero;
        }

        static void Swap<T>(ref T a, ref T b) { var t = a; a = b; b = t; }

        public bool GetKeyDown(KeyCode key) { Snapshot(); return _keysDown.Contains(key); }
        public bool GetKey(KeyCode key) => _keysHeld.Contains(key);
        public bool GetKeyUp(KeyCode key) { Snapshot(); return _keysUp.Contains(key); }
        public bool GetMouseButtonDown(int button) { Snapshot(); return _buttonsDown.Contains(button); }
        public bool GetMouseButtonUp(int button) { Snapshot(); return _buttonsUp.Contains(button); }
        public bool GetMouseButton(int button) => _buttonsHeld.Contains(button);
        public Vector2 mousePosition => _pointer;
        public Vector2 mouseScrollDelta { get { Snapshot(); return _scrollInFrame; } }
    }
}
