// The Rokid UXR SDK as a battle input source (AR01, 2026-11-30).
//
// Written against the package's own source, com.rokid.xr.unity@3.0.3 (Runtime/Scripts/Input/EventInput/
// GesEventInput/GesEventInput.cs and Runtime/Scripts/Input/Gesture/GestureBean.cs), and compiled there. It has
// never run on a device: everything below is STATIC VERIFIED only.
//
// What it does: it listens to what the SDK says about the hands and writes the same state any source has
// (a pinch is the primary button, a hand's ray gives the pointer's place), and the game reads it as it reads
// the mouse. It never sends a GameCommand: that stays with the battle adapter.
//
// What it needs from the scene: the SDK's gesture module has to be running ([RKInput] or the gesture input
// module of the Rokid rig, see the SDK's uxr012-RKHandRay sample); without it none of the events below fire.
using System;
using Rokid.UXR.Interaction;
using UnityEngine;

namespace BeyondSight.XR
{
    public sealed class RokidXRInputProvider : IBattleInputSource, IDisposable
    {
        readonly FrameEdgeInput _frame = new FrameEdgeInput();

        /// <summary>
        /// A hand's ray, in world space, to the point of the screen the game is drawn on (null: the ray misses it).
        /// AR03 decides where that screen is in the player's view; until then nobody calls this with a real plane.
        /// </summary>
        readonly Func<Ray, Vector2?> _rayToScreen;

        public string Name => "RokidXR";
        public bool IsSimulated => false;

        /// <summary>Which hands the SDK reports as tracked now (HandType.LeftHand | HandType.RightHand).</summary>
        public HandType TrackedHands { get; private set; }

        public int Clicks { get; private set; }
        public int LostCount { get; private set; }

        public RokidXRInputProvider(Func<Ray, Vector2?> rayToScreen)
        {
            _rayToScreen = rayToScreen;
            GesEventInput.OnProcessGesData += OnHand;          // Action<HandType, GestureBean>: every frame of a tracked hand
            GesEventInput.OnGesClick += OnClick;                // Action<HandType>: a click of a hand
            GesEventInput.OnHandPress += OnPress;               // Action<HandType>: the hand's press began
            GesEventInput.OnHandRelease += OnRelease;           // Action<HandType>: the hand's press ended
            GesEventInput.OnTrackedSuccess += OnTracked;        // Action<HandType>
            GesEventInput.OnTrackedFailed += OnLost;            // Action<HandType>
        }

        public void Dispose()
        {
            GesEventInput.OnProcessGesData -= OnHand;
            GesEventInput.OnGesClick -= OnClick;
            GesEventInput.OnHandPress -= OnPress;
            GesEventInput.OnHandRelease -= OnRelease;
            GesEventInput.OnTrackedSuccess -= OnTracked;
            GesEventInput.OnTrackedFailed -= OnLost;
        }

        void OnHand(HandType hand, GestureBean bean)
        {
            if (bean == null) return;
            TrackedHands |= hand;
            // The SDK gives the hand's root as a position and a rotation; the ray is taken forward from it. Which
            // space the position is in is written nowhere in 3.0.3: to be measured on a device before it is relied on.
            Vector2? screen = _rayToScreen(new Ray(bean.position, bean.rotation * Vector3.forward));
            if (screen.HasValue) _frame.SetPointer(screen.Value);
        }

        void OnClick(HandType hand)
        {
            Clicks++;
            _frame.ClickButton(0);
        }

        void OnPress(HandType hand) => _frame.ButtonDown(0);

        void OnRelease(HandType hand) => _frame.ButtonUp(0);

        void OnTracked(HandType hand)
        {
            TrackedHands |= hand;
        }

        void OnLost(HandType hand)
        {
            LostCount++;
            TrackedHands &= ~hand;
            if (TrackedHands != HandType.None) return;
            // No hand is tracked: everything held is let go at once, and nothing is held until a hand is back.
            _frame.ReleaseAll();
        }

        public bool GetKeyDown(KeyCode key) => _frame.GetKeyDown(key);
        public bool GetKey(KeyCode key) => _frame.GetKey(key);
        public bool GetKeyUp(KeyCode key) => _frame.GetKeyUp(key);
        public bool GetMouseButtonDown(int button) => _frame.GetMouseButtonDown(button);
        public bool GetMouseButtonUp(int button) => _frame.GetMouseButtonUp(button);
        public bool GetMouseButton(int button) => _frame.GetMouseButton(button);
        public Vector2 mousePosition => _frame.mousePosition;
        public Vector2 mouseScrollDelta => _frame.mouseScrollDelta;
    }
}
