// The one source the game reads from, and the facade the battle code calls.
//
// InputRouter.Source is the source in use; it is the Desktop source until something sets another one
// (the simulation scene, a test, the XR adapter). BattleInput has the names of the legacy Input class, so
// that the battle code reads the same at every place it did before:
//     BattleInput.GetKeyDown(KeyCode.P)   instead of   Input.GetKeyDown(KeyCode.P)
using System;
using UnityEngine;

namespace BeyondSight
{
    public static class InputRouter
    {
        static IBattleInputSource _source = DesktopInputProvider.Default;

        /// <summary>The source in use. Never null: the Desktop source is put back in place of a null one.</summary>
        public static IBattleInputSource Source => _source;

        public static bool IsSimulated => _source.IsSimulated;

        /// <summary>Raised after the source changed, with the source now in use.</summary>
        public static event Action<IBattleInputSource> SourceChanged;

        public static void SetSource(IBattleInputSource source)
        {
            var next = source ?? DesktopInputProvider.Default;
            if (ReferenceEquals(next, _source)) return;
            _source = next;
            Debug.Log("[INPUT] source=" + _source.Name + (_source.IsSimulated ? " (simulated: not evidence of a device)" : ""));
            SourceChanged?.Invoke(_source);
        }

        /// <summary>Back to the mouse and keyboard.</summary>
        public static void Reset() => SetSource(DesktopInputProvider.Default);
    }

    public static class BattleInput
    {
        public static bool GetKeyDown(KeyCode key) => InputRouter.Source.GetKeyDown(key);
        public static bool GetKey(KeyCode key) => InputRouter.Source.GetKey(key);
        public static bool GetKeyUp(KeyCode key) => InputRouter.Source.GetKeyUp(key);
        public static bool GetMouseButtonDown(int button) => InputRouter.Source.GetMouseButtonDown(button);
        public static bool GetMouseButtonUp(int button) => InputRouter.Source.GetMouseButtonUp(button);
        public static bool GetMouseButton(int button) => InputRouter.Source.GetMouseButton(button);
        public static Vector2 mousePosition => InputRouter.Source.mousePosition;
        public static Vector2 mouseScrollDelta => InputRouter.Source.mouseScrollDelta;
    }
}
