// Held state and the edges of a frame, for a source whose data arrives as state.
//
// A device, a script or a test says what is held and where the pointer is. "Pressed in this frame" and
// "released in this frame" are worked out here: the first time anything is asked in a frame, what is held
// now is compared with what was held at the previous frame's boundary. So a press lasts exactly one frame
// for every reader, whatever order they run in, and whoever writes the state needs no second call.
//
// Shared by SimulatedXRInputProvider (scripted, for the simulation scene and the tests) and by the Rokid
// adapter's source (XRSdk/): both receive state, neither is asked what a frame is.
// Outside the player loop (an EditMode test, where frames do not advance) NextFrame() marks a boundary.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace BeyondSight
{
    public sealed class FrameEdgeInput
    {
        readonly HashSet<KeyCode> _keysHeld = new HashSet<KeyCode>();
        readonly HashSet<int> _buttonsHeld = new HashSet<int>();
        readonly HashSet<KeyCode> _keysAtBoundary = new HashSet<KeyCode>();
        readonly HashSet<int> _buttonsAtBoundary = new HashSet<int>();
        readonly HashSet<KeyCode> _keysDown = new HashSet<KeyCode>();
        readonly HashSet<KeyCode> _keysUp = new HashSet<KeyCode>();
        readonly HashSet<int> _buttonsDown = new HashSet<int>();
        readonly HashSet<int> _buttonsUp = new HashSet<int>();
        readonly HashSet<KeyCode> _clickedKeys = new HashSet<KeyCode>();
        readonly HashSet<int> _clickedButtons = new HashSet<int>();
        Vector2 _pointer;
        Vector2 _scroll, _scrollInFrame;
        int _edgeFrame = -1;
        bool _newFrameForced;

        /// <summary>Raised when a frame begins (its edges are made): the owner can let go of what it clicked.</summary>
        public event Action FrameBegan;

        public void SetPointer(Vector2 screenPosition) => _pointer = screenPosition;

        /// <summary>Scroll of the frame: added to what the frame already has, gone at its end.</summary>
        public void AddScroll(Vector2 delta) => _scrollInFrame += delta;

        public void KeyDown(KeyCode key) => _keysHeld.Add(key);
        public void KeyUp(KeyCode key) => _keysHeld.Remove(key);
        public void ButtonDown(int button) => _buttonsHeld.Add(button);
        public void ButtonUp(int button) => _buttonsHeld.Remove(button);

        /// <summary>Nothing held any more, as if every hand let go at once.</summary>
        public void ReleaseAll()
        {
            _keysHeld.Clear();
            _buttonsHeld.Clear();
            _clickedKeys.Clear();
            _clickedButtons.Clear();
        }

        /// <summary>
        /// Marks the boundary of a frame. In the player loop this happens by itself (one boundary a frame);
        /// call it where frames do not advance, between two frames of an EditMode test.
        /// </summary>
        public void NextFrame()
        {
            // The frame that ends is closed as if it had been read (its edges are made, its clicks are over), and
            // the next reading opens the next frame even where Time.frameCount does not move.
            EdgesOfTheFrame();
            _newFrameForced = true;
        }

        void LetGoOfClicks()
        {
            foreach (var k in _clickedKeys) _keysHeld.Remove(k);
            foreach (var b in _clickedButtons) _buttonsHeld.Remove(b);
            _clickedKeys.Clear();
            _clickedButtons.Clear();
        }

        void EdgesOfTheFrame()
        {
            int frame = Time.frameCount;
            if (_edgeFrame == frame && !_newFrameForced) return;
            _edgeFrame = frame;
            _newFrameForced = false;

            _keysDown.Clear();
            foreach (var k in _keysHeld) if (!_keysAtBoundary.Contains(k)) _keysDown.Add(k);
            _keysUp.Clear();
            foreach (var k in _keysAtBoundary) if (!_keysHeld.Contains(k)) _keysUp.Add(k);
            _buttonsDown.Clear();
            foreach (var b in _buttonsHeld) if (!_buttonsAtBoundary.Contains(b)) _buttonsDown.Add(b);
            _buttonsUp.Clear();
            foreach (var b in _buttonsAtBoundary) if (!_buttonsHeld.Contains(b)) _buttonsUp.Add(b);

            _keysAtBoundary.Clear();
            foreach (var k in _keysHeld) _keysAtBoundary.Add(k);
            _buttonsAtBoundary.Clear();
            foreach (var b in _buttonsHeld) _buttonsAtBoundary.Add(b);

            _scroll = _scrollInFrame;
            _scrollInFrame = Vector2.zero;

            // The clicks of this frame are over with it: they were pressed in it and are released in the next.
            LetGoOfClicks();
            FrameBegan?.Invoke();
        }

        public bool GetKeyDown(KeyCode key) { EdgesOfTheFrame(); return _keysDown.Contains(key); }
        public bool GetKey(KeyCode key) => _keysHeld.Contains(key);
        public bool GetKeyUp(KeyCode key) { EdgesOfTheFrame(); return _keysUp.Contains(key); }
        public bool GetMouseButtonDown(int button) { EdgesOfTheFrame(); return _buttonsDown.Contains(button); }
        public bool GetMouseButtonUp(int button) { EdgesOfTheFrame(); return _buttonsUp.Contains(button); }
        public bool GetMouseButton(int button) => _buttonsHeld.Contains(button);
        public Vector2 mousePosition => _pointer;
        public Vector2 mouseScrollDelta { get { EdgesOfTheFrame(); return _scroll; } }

        /// <summary>
        /// A press of one frame: held until the frame it began in is over (NextFrame() outside the player loop),
        /// so pressed in that frame and released in the next.
        /// </summary>
        public void Click(KeyCode key)
        {
            if (_clickedKeys.Add(key)) _keysHeld.Add(key);
        }

        /// <summary>A pinch that selects: a button pressed for one frame, as Click is for a key.</summary>
        public void ClickButton(int button = 0)
        {
            if (_clickedButtons.Add(button)) _buttonsHeld.Add(button);
        }
    }
}
