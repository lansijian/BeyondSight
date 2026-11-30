// How this launch is played (2026-11-30, AR01).
//
//   Desktop        the PC game: mouse and keyboard, the tactical camera. What every launch has been until now.
//   XRSimulation   the PC game driven through the simulated XR source: the simulation scene and the tests.
//   RokidDevice    the Rokid AR Studio build: the XR adapter (XRSdk/) owns the camera and the input there.
//
// Chosen by -bsLaunch desktop|xrsim|rokid, else by the platform: an Android build without the argument is
// the device build, everything else is the PC game. A test or the simulation scene can override it.
using System;

namespace BeyondSight.Boot
{
    public enum AppLaunchMode
    {
        Desktop,
        XRSimulation,
        RokidDevice
    }

    public static class LaunchConfiguration
    {
        public const string Arg = "-bsLaunch";

        static AppLaunchMode? _override;

        /// <summary>
        /// Forces a mode for this process (the simulation scene's boot, a test). Null gives the choice back to
        /// the command line and the platform.
        /// </summary>
        public static void Override(AppLaunchMode? mode) => _override = mode;

        public static AppLaunchMode Resolve()
        {
            if (_override.HasValue) return _override.Value;
            string a = Argument(Arg).ToLowerInvariant();
            if (a == "xrsim" || a == "xrsimulation") return AppLaunchMode.XRSimulation;
            if (a == "rokid" || a == "device") return AppLaunchMode.RokidDevice;
            if (a == "desktop") return AppLaunchMode.Desktop;
            // Without the argument it is the PC game, on Android too: until the XR rig is in the game a RokidDevice
            // launch would have no camera at all. AR02 brings the rig, and then an Android build without the
            // argument becomes the device launch.
            return AppLaunchMode.Desktop;
        }

        static string Argument(string key)
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == key) return args[i + 1];
            return "";
        }
    }
}
