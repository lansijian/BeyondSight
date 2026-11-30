// A scripted source: the same questions as a device, answered from values that were set on purpose.
//
// For the simulation scene and the tests. It is marked as simulated, and everything played through it
// is labelled as such: a run made with it is not evidence of what a Rokid device does.
//
// What is set on it is state (held or not, the pointer's place); the edges of a frame are worked out by
// FrameEdgeInput, which the Rokid adapter's source uses as well. On top of that it knows what a device
// source knows: tracking can be lost and come back.
using System;
using UnityEngine;

namespace BeyondSight
{
    public sealed class SimulatedXRInputProvider : IBattleInputSource
    {
        readonly FrameEdgeInput _frame = new FrameEdgeInput();

        public string Name => "SimulatedXR";
        public bool IsSimulated => true;

        /// <summary>False after LoseTracking(): nothing is held until tracking is back.</summary>
        public bool IsTracking { get; private set; } = true;

        public event Action<BattleAction> ActionInjected;

        // ---- what a test or a driver sets ----

        /// <summary>The pointer, in screen pixels from the bottom-left corner.</summary>
        public void SetPointer(Vector2 screenPosition) => _frame.SetPointer(screenPosition);

        public void AddScroll(Vector2 delta) => _frame.AddScroll(delta);

        public void KeyDown(KeyCode key)
        {
            if (IsTracking) _frame.KeyDown(key);
        }

        public void KeyUp(KeyCode key) => _frame.KeyUp(key);

        /// <summary>A key pressed for one frame: pressed in the frame it is read in, released in the next.</summary>
        public void Click(KeyCode key)
        {
            if (IsTracking) _frame.Click(key);
        }

        public void ButtonDown(int button)
        {
            if (IsTracking) _frame.ButtonDown(button);
        }

        public void ButtonUp(int button) => _frame.ButtonUp(button);

        /// <summary>A pinch that selects: the primary button pressed for one frame.</summary>
        public void ClickButton(int button = 0)
        {
            if (IsTracking) _frame.ClickButton(button);
        }

        /// <summary>A semantic action, as the keyboard would give it: the primary key of the action, pressed for one frame.</summary>
        public void Inject(BattleAction action)
        {
            Click(BattleInteractionService.KeyFor(action));
            ActionInjected?.Invoke(action);
        }

        /// <summary>
        /// The hands are lost: everything held is let go at once, and it is reported as released in the frame.
        /// Nothing is held until tracking is back.
        /// </summary>
        public void LoseTracking()
        {
            _frame.ReleaseAll();
            IsTracking = false;
        }

        /// <summary>
        /// Tracking is back. Nothing is held, whatever the hands do now: a gesture that was under way starts
        /// from what they do next, never from where they were before the loss.
        /// </summary>
        public void RestoreTracking()
        {
            _frame.ReleaseAll();
            IsTracking = true;
        }

        /// <summary>The boundary of a frame, for where frames do not advance (an EditMode test).</summary>
        public void NextFrame() => _frame.NextFrame();

        // ---- IBattleInputSource ----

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
