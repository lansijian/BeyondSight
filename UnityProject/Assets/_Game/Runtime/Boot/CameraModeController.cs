// Which camera the player is seen through, and that there is never more than one of them (2026-11-30, AR01).
//
// Desktop and XRSimulation look through the PC camera (the tactical camera rig works on it). On a device
// build that camera is switched off before anything else runs: there the XR adapter's rig is the camera
// and the listener. The adapter itself is not part of the game yet (AR02), so in AR01 a RokidDevice launch
// has no camera at all and the battle stands still: nothing is shown twice, and nothing of the SDK starts.
using UnityEngine;

namespace BeyondSight.Boot
{
    public enum CameraMode
    {
        DesktopTactical,
        XRSimulation,
        RokidDevice
    }

    public sealed class CameraModeController
    {
        public CameraMode Mode { get; }

        /// <summary>The camera the battle may draw through. Null when the XR adapter owns the view.</summary>
        public Camera Camera { get; }

        CameraModeController(CameraMode mode, Camera camera)
        {
            Mode = mode;
            Camera = camera;
        }

        /// <summary>Call once, before the battle and the camera rig are made: it decides which camera exists.</summary>
        public static CameraModeController Create(Camera desktopCamera, AppLaunchMode launch)
        {
            switch (launch)
            {
                case AppLaunchMode.XRSimulation:
                    Debug.Log("[CAMERA] mode=XRSimulation: the PC camera, driven by the simulated XR source");
                    return new CameraModeController(CameraMode.XRSimulation, desktopCamera);
                case AppLaunchMode.RokidDevice:
                    if (LaunchContext.HasRig)
                    {
                        // The launch brought the XR rig (AR02): its camera is the only camera and its listener the only one.
                        Debug.Log("[CAMERA] mode=RokidDevice: the XR rig's camera, given by the launch; no PC camera, no tactical camera");
                        return new CameraModeController(CameraMode.RokidDevice, desktopCamera);
                    }
                    if (desktopCamera != null)
                    {
                        desktopCamera.enabled = false;
                        var listener = desktopCamera.GetComponent<AudioListener>();
                        if (listener != null) listener.enabled = false;
                    }
                    Debug.Log("[CAMERA] mode=RokidDevice: the PC camera is off; the XR rig is not in this build yet (AR02)");
                    return new CameraModeController(CameraMode.RokidDevice, null);
                default:
                    return new CameraModeController(CameraMode.DesktopTactical, desktopCamera);
            }
        }
    }
}
