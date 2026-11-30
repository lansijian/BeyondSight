// What a launch hands to the game before the game is made (AR02, 2026-11-30).
//
// BootEntry.StartGame() makes the game; what the game needs from outside is written here first. On the PC
// nothing is written and everything is as it was. The XR boot of the adapter (XRSdk/) and the simulator of
// the Editor write:
//   Camera        the camera the game is seen through (the XR rig's camera, the simulator's head camera)
//   RigPlacement  the parent of that camera's rig: BattlefieldSpace moves this, never the tracked camera
//   SpatialInput  the head and hands of the launch (ISpatialInputSource)
// The game reads, never writes, except Reset() when the game is started.
using UnityEngine;

namespace BeyondSight.Boot
{
    public static class LaunchContext
    {
        public static Camera Camera { get; private set; }

        public static Transform RigPlacement { get; private set; }

        public static Transform AppRoot { get; private set; }

        public static ISpatialInputSource SpatialInput { get; private set; }

        /// <summary>Where the XR runtime stands, as the adapter reports it (null on the PC).</summary>
        public static string SessionStatus { get; private set; }

        /// <summary>True when the launch brings its own camera and head: the game then has no PC camera.</summary>
        public static bool HasRig => Camera != null;

        public static bool HasSpatialInput => SpatialInput != null;

        public static void Bind(Camera camera, Transform rigPlacement, Transform appRoot, ISpatialInputSource spatialInput, string sessionStatus)
        {
            Camera = camera;
            RigPlacement = rigPlacement;
            AppRoot = appRoot;
            SpatialInput = spatialInput;
            SessionStatus = sessionStatus;
        }

        public static void Reset()
        {
            Camera = null;
            RigPlacement = null;
            AppRoot = null;
            SpatialInput = null;
            SessionStatus = null;
        }
    }
}
