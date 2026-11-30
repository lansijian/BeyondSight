// The mouse and keyboard of the PC game, read exactly as before: every member calls UnityEngine.Input.
using UnityEngine;

namespace BeyondSight
{
    public sealed class DesktopInputProvider : IBattleInputSource
    {
        public static readonly DesktopInputProvider Default = new DesktopInputProvider();

        public string Name => "Desktop";
        public bool IsSimulated => false;

        public bool GetKeyDown(KeyCode key) => Input.GetKeyDown(key);
        public bool GetKey(KeyCode key) => Input.GetKey(key);
        public bool GetKeyUp(KeyCode key) => Input.GetKeyUp(key);
        public bool GetMouseButtonDown(int button) => Input.GetMouseButtonDown(button);
        public bool GetMouseButtonUp(int button) => Input.GetMouseButtonUp(button);
        public bool GetMouseButton(int button) => Input.GetMouseButton(button);
        public Vector2 mousePosition => Input.mousePosition;
        public Vector2 mouseScrollDelta => Input.mouseScrollDelta;
    }
}
