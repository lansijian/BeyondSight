// Drives the simulated XR source in the simulation scene (2026-11-30, AR01).
//
// In the Editor, the person at the machine plays the simulation with the PC's own mouse and keyboard:
// the mouse is the simulated pointer, the left button is a pinch, the keys are the keys. The game reads
// none of that directly: it reads the simulated source, as a device build will read the Rokid source.
// So the whole path from a source to the battle adapter is exercised on the PC, and nothing of what is
// played here says anything about a device.
//
//   F9   the hands are lost   (everything held is let go; nothing is reported until tracking is back)
//   F10  tracking is back
//
// The source works out "pressed this frame" by itself (SimulatedXRInputProvider); this script only writes
// state. It runs before the battle (execution order -1000), so what it writes at the start of a frame is
// what the battle reads in it, and the pointer it writes is the mouse's place in the same frame.
using System.Collections.Generic;
using UnityEngine;

namespace BeyondSight.Boot
{
    [DefaultExecutionOrder(-1000)]
    public sealed class SimulatedInputDriver : MonoBehaviour
    {
        static readonly KeyCode[] Keys =
        {
            KeyCode.Alpha1, KeyCode.Alpha2, KeyCode.Alpha3, KeyCode.Escape, KeyCode.Return, KeyCode.KeypadEnter,
            KeyCode.Space, KeyCode.R, KeyCode.P, KeyCode.M,
            KeyCode.W, KeyCode.A, KeyCode.S, KeyCode.D, KeyCode.Q, KeyCode.E,
            KeyCode.UpArrow, KeyCode.DownArrow, KeyCode.LeftArrow, KeyCode.RightArrow,
            KeyCode.KeypadPlus, KeyCode.Equals, KeyCode.KeypadMinus, KeyCode.Minus, KeyCode.F, KeyCode.Home,
        };

        readonly SimulatedXRInputProvider _source = new SimulatedXRInputProvider();
        readonly HashSet<KeyCode> _heldKeys = new HashSet<KeyCode>();
        readonly HashSet<int> _heldButtons = new HashSet<int>();

        /// <summary>The source the game reads in this launch.</summary>
        public SimulatedXRInputProvider Source => _source;

        void Awake()
        {
            InputRouter.SetSource(_source);
        }

        void OnApplicationQuit()
        {
            InputRouter.Reset();
        }

        void Update()
        {
            if (Input.GetKeyDown(KeyCode.F9) && _source.IsTracking) _source.LoseTracking();
            if (Input.GetKeyDown(KeyCode.F10) && !_source.IsTracking) _source.RestoreTracking();
            if (!_source.IsTracking) return;

            _source.SetPointer(Input.mousePosition);
            Vector2 wheel = Input.mouseScrollDelta;
            if (wheel.sqrMagnitude > 0f) _source.AddScroll(wheel);
            for (int b = 0; b < 3; b++)
            {
                bool held = Input.GetMouseButton(b);
                if (held && !_heldButtons.Contains(b)) { _heldButtons.Add(b); _source.ButtonDown(b); }
                else if (!held && _heldButtons.Contains(b)) { _heldButtons.Remove(b); _source.ButtonUp(b); }
            }
            foreach (var key in Keys)
            {
                bool held = Input.GetKey(key);
                if (held && !_heldKeys.Contains(key)) { _heldKeys.Add(key); _source.KeyDown(key); }
                else if (!held && _heldKeys.Contains(key)) { _heldKeys.Remove(key); _source.KeyUp(key); }
            }
        }

        // What the overlay shows while the simulation runs. Editor and development builds only.
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        void OnGUI()
        {
            string text = "SIMULATION - not a device\n" +
                          "source: " + InputRouter.Source.Name + (InputRouter.IsSimulated ? " (simulated)" : "") + "\n" +
                          "tracking: " + (_source.IsTracking ? "ok" : "LOST") + "\n" +
                          "launch: " + LaunchConfiguration.Resolve() + "   camera: " + CameraMode.XRSimulation + "\n" +
                          "pointer: " + (Vector2)_source.mousePosition + "  pinch(left): " + _source.GetMouseButton(0) + "\n" +
                          "F9 lose tracking   F10 restore";
            var r = new Rect(12f, 12f, 420f, 132f);
            GUI.color = new Color(0f, 0f, 0f, 0.6f); GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = Color.white; GUI.Label(r, text);
        }
#endif
    }
}
