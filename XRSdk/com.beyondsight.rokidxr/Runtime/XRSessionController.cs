// Starts and stops the XR runtime of a device build when the game asks for it, and not before (AR01, 2026-11-30).
//
// The SDK initialises itself on start (Rokid.UXR.Config.UXRSDK has a RuntimeInitializeOnLoadMethod), and
// XR Plug-in Management can do the same ("Initialize XR on Startup"). Neither is wanted on the PC, where
// no XR runtime exists: the PC game does not contain this package. In a device build this is the one place
// that starts the loader, after the game is ready for it. Compiled against the packages, never run on a device.
using System;
using UnityEngine;
using UnityEngine.XR.Management;

namespace BeyondSight.XR
{
    public sealed class XRSessionController
    {
        public bool IsRunning { get; private set; }

        public string Status { get; private set; } = "not started";

        public XRLoader ActiveLoader
        {
            get
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                var settings = XRGeneralSettings.Instance;
                return settings == null || settings.Manager == null ? null : settings.Manager.activeLoader;
#else
                return null;
#endif
            }
        }

        public bool Start()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            var settings = XRGeneralSettings.Instance;
            if (settings == null || settings.Manager == null)
            {
                Status = "BLOCKED: no XR settings in this build (XR Plug-in Management, Android tab)";
                return false;
            }
            var manager = settings.Manager;
            if (manager.activeLoader == null)
            {
                try { manager.InitializeLoaderSync(); }
                catch (Exception e) { Status = "XR loader failed to start: " + e.Message; return false; }
            }
            if (manager.activeLoader == null)
            {
                Status = "BLOCKED: no XR loader started";
                return false;
            }
            manager.StartSubsystems();
            IsRunning = true;
            Status = "running: " + manager.activeLoader.name;
            return true;
#else
            Status = "not on this platform: the XR runtime exists only in the Android device build";
            return false;
#endif
        }

        public void Stop()
        {
            if (!IsRunning) return;
#if UNITY_ANDROID && !UNITY_EDITOR
            var manager = XRGeneralSettings.Instance == null ? null : XRGeneralSettings.Instance.Manager;
            if (manager != null)
            {
                try { manager.StopSubsystems(); manager.DeinitializeLoader(); }
                catch (Exception e) { Status = "XR stop failed: " + e.Message; }
            }
#endif
            IsRunning = false;
            Status = "stopped";
        }
    }
}
