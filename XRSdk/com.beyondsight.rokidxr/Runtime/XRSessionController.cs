// Starts, pauses and stops the XR runtime of a device build (AR02, 2026-11-30).
//
// One owner of the loader, decided here once: when "Initialize XR on Startup" is on in XR Plug-in
// Management (what the SDK's own rig expects), that is the owner and this class only watches and reports;
// when it is off, this class starts and stops the loader itself. The two never both start it. Start, Pause,
// Resume and Stop may be called again and again: a call that fits the state it is already in does nothing.
//
//   Uninitialized → Initializing → Running ⇄ Paused → Stopped, and Failed from any of them
//
// Compiled against XR Management 4.4.1; the states it reports on a device have not been seen (no device).
using System;
using UnityEngine;
using UnityEngine.XR.Management;

namespace BeyondSight.XR
{
    public enum XRSessionState
    {
        Uninitialized,
        Initializing,
        Running,
        Paused,
        Failed,
        Stopped
    }

    public sealed class XRSessionController
    {
        public XRSessionState State { get; private set; } = XRSessionState.Uninitialized;

        public string Status { get; private set; } = "not started";

        public bool IsRunning => State == XRSessionState.Running;

        public string Describe() => State + ": " + Status;

        static XRManagerSettings Manager
        {
            get
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                var settings = XRGeneralSettings.Instance;
                return settings == null ? null : settings.Manager;
#else
                return null;
#endif
            }
        }

        /// <summary>
        /// Starts the runtime, or lets the one that starts itself do it. True when the runtime is running or
        /// on its way; false when it failed (Status says why).
        /// </summary>
        public bool Start()
        {
            if (State == XRSessionState.Running || State == XRSessionState.Initializing) return true;
            if (State == XRSessionState.Paused) return Resume();
#if UNITY_ANDROID && !UNITY_EDITOR
            var manager = Manager;
            if (manager == null) return Fail("no XR settings in this build (XR Plug-in Management, Android tab: is OpenXR assigned?)");
            if (manager.activeLoader != null) return Running(manager.activeLoader.name);
            if (manager.automaticLoading)
            {
                // XR Management owns the start: this class waits for the loader and reports it (Observe).
                State = XRSessionState.Initializing;
                Status = "XR Plug-in Management starts the loader itself; waiting for it";
                return true;
            }
            try { manager.InitializeLoaderSync(); }
            catch (Exception e) { return Fail("the XR loader did not start: " + e.GetType().Name + ": " + e.Message); }
            if (manager.activeLoader == null) return Fail("no XR loader started (none assigned to the Android target)");
            try { manager.StartSubsystems(); }
            catch (Exception e) { return Fail("XR subsystems did not start: " + e.Message); }
            return Running(manager.activeLoader.name);
#else
            return Fail("no XR runtime in this build: the device build is Android");
#endif
        }

        /// <summary>Reads the runtime's state when the start belongs to XR Management. Call once a frame.</summary>
        public void Observe()
        {
            if (State != XRSessionState.Initializing) return;
#if UNITY_ANDROID && !UNITY_EDITOR
            var manager = Manager;
            if (manager != null && manager.activeLoader != null) Running(manager.activeLoader.name);
#endif
        }

        public bool Pause()
        {
            if (State != XRSessionState.Running) return State == XRSessionState.Paused;
#if UNITY_ANDROID && !UNITY_EDITOR
            var manager = Manager;
            if (manager != null)
            {
                try { manager.StopSubsystems(); }
                catch (Exception e) { return Fail("XR subsystems did not stop: " + e.Message); }
            }
#endif
            State = XRSessionState.Paused;
            Status = "paused";
            return true;
        }

        public bool Resume()
        {
            if (State == XRSessionState.Running) return true;
            if (State != XRSessionState.Paused) return Start();
#if UNITY_ANDROID && !UNITY_EDITOR
            var manager = Manager;
            if (manager == null || manager.activeLoader == null) return Fail("the XR loader is gone; nothing to resume");
            try { manager.StartSubsystems(); }
            catch (Exception e) { return Fail("XR subsystems did not start again: " + e.Message); }
#endif
            return Running("resumed");
        }

        public void Stop()
        {
            if (State == XRSessionState.Stopped || State == XRSessionState.Uninitialized) return;
#if UNITY_ANDROID && !UNITY_EDITOR
            var manager = Manager;
            if (manager != null)
            {
                try
                {
                    if (manager.activeLoader != null) manager.StopSubsystems();
                    // The loader is ended here only when this class started it; XR Management's own it ends itself.
                    if (manager.activeLoader != null && !manager.automaticLoading) manager.DeinitializeLoader();
                }
                catch (Exception e) { Status = "stopped with an error: " + e.Message; }
            }
#endif
            State = XRSessionState.Stopped;
            if (Status.StartsWith("stopped with") == false) Status = "stopped";
        }

        bool Running(string loader)
        {
            State = XRSessionState.Running;
            Status = "running: " + loader;
            return true;
        }

        bool Fail(string why)
        {
            State = XRSessionState.Failed;
            Status = why;
            Debug.LogError("[XR] session failed: " + why);
            return false;
        }
    }
}
