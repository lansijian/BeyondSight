// Where the battle reads its pointer and its keys (2026-11-30, AR01).
//
// The battle code asks for the same few things whatever the device is, so that the source can be swapped
// without touching it:
//   DesktopInputProvider        mouse and keyboard, as the game has always read them
//   SimulatedXRInputProvider    scripted, for the simulation scene and the tests (never evidence of a device)
//   RokidXRInputProvider        the Rokid UXR SDK, in the XR adapter package (XRSdk/), not in the PC game
// A source only reports. It never sends a GameCommand: the battle adapter turns what it reports into
// commands, as before (BattleInteractionService reads the semantic actions of a frame from the source).
using UnityEngine;

namespace BeyondSight
{
    public interface IBattleInputSource
    {
        /// <summary>Short name for the log and the debug overlay: "Desktop", "SimulatedXR", "RokidXR".</summary>
        string Name { get; }

        /// <summary>True when the data is made up (a simulation). Such input says nothing about a device.</summary>
        bool IsSimulated { get; }

        bool GetKeyDown(KeyCode key);
        bool GetKey(KeyCode key);
        bool GetKeyUp(KeyCode key);

        bool GetMouseButtonDown(int button);
        bool GetMouseButtonUp(int button);
        bool GetMouseButton(int button);

        /// <summary>
        /// The pointer in screen pixels, origin at the bottom-left corner: the convention of
        /// UnityEngine.Input.mousePosition, which the HUD (IMGUI) and the camera's screen rays expect.
        /// </summary>
        Vector2 mousePosition { get; }

        Vector2 mouseScrollDelta { get; }
    }
}
