// The Rokid UXR SDK as a battle input source: the PC interaction's compatibility layer (AR01, AR02).
//
// This is NOT the AR input architecture. The spatial game reads RokidSpatialInputSource (each hand on its
// own, ISpatialInputSource). This bridge exists for what still expects a pointer and a button, and it
// bridges one hand at a time: the active hand — the right hand while it is tracked, else the left. Its
// ray gives the pointer through a ray-to-screen function the caller supplies; a click or a pinch of that
// hand is the primary button. The other hand writes nothing here.
//
// Frame rules as everywhere in the input layer (FrameEdgeInput): the edges of a frame are a snapshot made
// once, an event that arrives after the snapshot waits for the next frame, and the hand that is lost lets
// go of what it held without clicking.
//
// Written against com.rokid.xr.unity@3.0.3's source; never run on a device.
using System;
using Rokid.UXR.Interaction;
using UnityEngine;

namespace BeyondSight.XR
{
    public sealed class RokidXRInputProvider : IBattleInputSource, IDisposable
    {
        readonly FrameEdgeInput _frame = new FrameEdgeInput();

        /// <summary>A hand's ray, in world space, to the point of the screen the game is drawn on (null: the ray misses it).</summary>
        readonly Func<Ray, Vector2?> _rayToScreen;

        public string Name => "RokidXR";
        public bool IsSimulated => false;

        public bool LeftTracked { get; private set; }
        public bool RightTracked { get; private set; }
        public int Clicks { get; private set; }
        public int LostCount { get; private set; }

        /// <summary>The hand the pointer and the button belong to at this moment.</summary>
        public Handedness ActiveHand =>
            RightTracked ? Handedness.Right : LeftTracked ? Handedness.Left : Handedness.None;

        public RokidXRInputProvider(Func<Ray, Vector2?> rayToScreen)
        {
            _rayToScreen = rayToScreen;
            GesEventInput.OnProcessGesData += OnHand;
            GesEventInput.OnGesClick += OnClick;
            GesEventInput.OnHandPress += OnPress;
            GesEventInput.OnHandRelease += OnRelease;
            GesEventInput.OnTrackedSuccess += OnTracked;
            GesEventInput.OnTrackedFailed += OnLost;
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

        static Handedness Of(HandType hand)
        {
            if (hand == HandType.LeftHand) return Handedness.Left;
            if (hand == HandType.RightHand) return Handedness.Right;
            return Handedness.None;
        }

        void OnTracked(HandType hand)
        {
            if (hand == HandType.LeftHand) LeftTracked = true;
            if (hand == HandType.RightHand) RightTracked = true;
        }

        void OnLost(HandType hand)
        {
            bool wasLeft = hand == HandType.LeftHand, wasRight = hand == HandType.RightHand;
            if (!wasLeft && !wasRight) return;
            LostCount++;
            if (wasLeft) LeftTracked = false;
            if (wasRight) RightTracked = false;
            // The hand that carried the pointer let go of what it held; it does not click on its way out.
            _frame.ReleaseAll();
        }

        void OnHand(HandType hand, GestureBean bean)
        {
            Handedness h = Of(hand);
            if (h == Handedness.None || bean == null) return;
            if (h == Handedness.Left) LeftTracked = true; else RightTracked = true;
            if (h != ActiveHand || _rayToScreen == null) return;
            // The SDK's ray: a world pose made relative to the main camera (HandRayPose). No ray, no pointer move.
            IRayPose ray = null;
            try { ray = GesEventInput.Instance == null ? null : GesEventInput.Instance.GetRayPose(hand); } catch (Exception) { ray = null; }
            if (ray == null) return;
            Pose pose = ray.RayPose;
            Vector2? screen = _rayToScreen(new Ray(pose.position, pose.rotation * Vector3.forward));
            if (screen.HasValue) _frame.SetPointer(screen.Value);
        }

        void OnClick(HandType hand)
        {
            if (Of(hand) != ActiveHand) return;
            Clicks++;
            _frame.ClickButton(0);
        }

        void OnPress(HandType hand)
        {
            if (Of(hand) == ActiveHand) _frame.ButtonDown(0);
        }

        void OnRelease(HandType hand)
        {
            if (Of(hand) == ActiveHand) _frame.ButtonUp(0);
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
