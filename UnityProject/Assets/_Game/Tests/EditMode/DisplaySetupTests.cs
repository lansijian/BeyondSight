// The window setup belongs to a desktop Player (2026-12-01, the first device test): on the Rokid device
// DisplaySetup.Start threw at the first line of Host.Awake and nothing of the game was made. These say which
// platforms have the window, not what a device shows.
using BeyondSight.Boot;
using NUnit.Framework;
using UnityEngine;

namespace BeyondSight.Tests
{
    public class DisplaySetupPlatformTests
    {
        [TestCase(RuntimePlatform.Android)]
        [TestCase(RuntimePlatform.IPhonePlayer)]
        [TestCase(RuntimePlatform.WebGLPlayer)]
        public void OffADesktopTheWindowIsNotOurs(RuntimePlatform platform)
        {
            Assert.That(DisplaySetup.WindowIsOurs(platform), Is.False);
        }

        [TestCase(RuntimePlatform.WindowsPlayer)]
        [TestCase(RuntimePlatform.OSXPlayer)]
        [TestCase(RuntimePlatform.LinuxPlayer)]
        [TestCase(RuntimePlatform.WindowsEditor)]
        [TestCase(RuntimePlatform.OSXEditor)]
        [TestCase(RuntimePlatform.LinuxEditor)]
        public void OnADesktopTheWindowIsOurs(RuntimePlatform platform)
        {
            Assert.That(DisplaySetup.WindowIsOurs(platform), Is.True);
        }
    }
}
