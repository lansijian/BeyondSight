// Screenshots of the spatial game for the device-test folder (AR03, 2026-12-01). On demand only: an explicit
// PlayMode test that renders the head camera into a file. It needs a graphics device, so it is run without
// -nographics:
//
//   Unity.exe -batchmode -projectPath <UnityProject> -runTests -testPlatform PlayMode
//              -testFilter BeyondSight.Tests.SpatialScreenshotTests -testResults <xml> -logFile <log>
//
// The files are what the SIMULATOR shows — never a device. They go to Evidence/ar03/screenshots/.
using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using BeyondSight.Boot;
using BeyondSight.Battle;
using BeyondSight.Spatial;
using BeyondSight.Ar;

namespace BeyondSight.Tests
{
    [Explicit("Screenshots on demand; never part of a test run")]
    public class SpatialScreenshotTests
    {
        [UnitySetUp]
        public IEnumerator Before()
        {
            SpatialBattlefieldView.Proxies = false;
            ShotRunner.SetTestArg("-bsSound", "0");
            yield return null;
            yield return null;
            foreach (var host in Object.FindObjectsOfType<Host>()) Object.Destroy(host.gameObject);
            foreach (var old in Object.FindObjectsOfType<SpatialSimulator>()) Object.Destroy(old.gameObject);
            foreach (var oldCamera in Object.FindObjectsOfType<Camera>()) Object.Destroy(oldCamera.gameObject);
            LaunchContext.Reset();
            InputRouter.Reset();
            BattlefieldSpace.Uninstall();
            yield return null;
            yield return null;
            new GameObject("XRSimulationBoot").AddComponent<XRSimulationBoot>();
            SpatialBattlefieldView view = null;
            SpatialSimulator sim = null;
            for (int i = 0; i < 600 && (view == null || sim == null); i++)
            {
                yield return null;
                view = Object.FindObjectOfType<SpatialBattlefieldView>();
                sim = Object.FindObjectOfType<SpatialSimulator>();
            }
            Assert.That(view, Is.Not.Null);
            Assert.That(sim, Is.Not.Null);
            _view = view; _ui = view.Interface; _buf = sim.Source.Buffer;
            sim.enabled = false;
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator After()
        {
            var host = GameObject.Find("BeyondSight.Host");
            if (host != null) Object.Destroy(host);
            foreach (var old in Object.FindObjectsOfType<SpatialSimulator>()) Object.Destroy(old.gameObject);
            yield return null;
            LaunchContext.Reset();
            InputRouter.Reset();
            BattlefieldSpace.Uninstall();
            SpatialBattlefieldView.Proxies = true;
            ShotRunner.ClearTestArgs();
        }

        SpatialBattlefieldView _view;
        ArBattleInterface _ui;
        SpatialInputBuffer _buf;

        IEnumerator Aim(Vector3 pointInRoom)
        {
            Vector3 o = LaunchContext.SpatialInput.Frame.Head.Position + new Vector3(0.06f, -0.08f, 0.02f);
            Quaternion look = Quaternion.LookRotation((pointInRoom - o).normalized);
            _buf.SetHandTracked(Handedness.Right, true, Time.timeAsDouble);
            _buf.SetHandPose(Handedness.Right, o, o, new Pose(o, look), true, Time.timeAsDouble);
            yield return null;
            yield return null;
        }

        IEnumerator Press(string panel, string name)
        {
            ArButton b = _ui.Button(panel, name);
            Assert.That(b != null && b.Show && b.Enabled, Is.True, name);
            yield return Aim(b.Centre(_ui.Root));
            string pressed = null;
            System.Action<ArPanel, string> on = (p, n) => pressed = n;
            _ui.Pressed += on;
            _buf.SetPinching(Handedness.Right, true);
            float until = Time.realtimeSinceStartup + 4f;
            while (pressed == null && Time.realtimeSinceStartup < until) yield return null;
            _ui.Pressed -= on;
            _buf.SetPinching(Handedness.Right, false);
            yield return null;
            yield return null;
            Assert.That(pressed, Is.EqualTo(name));
        }

        IEnumerator Pick(bool isPad, int index)
        {
            yield return Aim(_view.Controller.Space.LocalToWorld(isPad ? SpatialTarget.Pad(index) : SpatialTarget.Gate(index)));
            _buf.SetPinching(Handedness.Right, true);
            float until = Time.realtimeSinceStartup + 4f;
            while (Time.realtimeSinceStartup < until && !(isPad ? _ui.ContextTarget.HasValue : _ui.RiftForced)) yield return null;
            _buf.SetPinching(Handedness.Right, false);
            yield return null;
            yield return null;
        }

        void Shoot(string name)
        {
            Camera camera = LaunchContext.Camera;
            var target = new RenderTexture(2560, 1440, 24, RenderTextureFormat.ARGB32);
            var old = camera.targetTexture;
            camera.targetTexture = target;
            camera.Render();
            camera.targetTexture = old;
            RenderTexture.active = target;
            var image = new Texture2D(2560, 1440, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, 2560, 1440), 0, 0);
            image.Apply();
            RenderTexture.active = null;
            string folder = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "Evidence", "ar03", "screenshots"));
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(Path.Combine(folder, name + ".png"), image.EncodeToPNG());
            Debug.Log("[SCREENSHOT] " + Path.Combine(folder, name + ".png"));
            Object.Destroy(image);
            target.Release();
            Object.Destroy(target);
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator Screenshots_OfTheSimulator()
        {
            for (int i = 0; i < 30 && _view.Controller.State != PlacementState.PlacementPreview; i++) yield return null;
            // 1. The placement: the battlefield follows the hand's ray to a spot on the table; the orders are low before the eyes.
            HeadPoseState head = LaunchContext.SpatialInput.Frame.Head;
            Vector3 forward = head.Rotation * Vector3.forward; forward.y = 0f; forward = forward.normalized;
            Vector3 spot = head.Position + forward * 1.0f + Vector3.down * SpatialConfig.PlacementPlane;
            yield return Aim(spot);
            yield return null;
            Shoot("01_放置战场_模拟器");

            // 2. Placed, two guards set by hand, the console and a pad's panel open.
            yield return Press("Placement", "placeConfirm");
            yield return Pick(true, 0);
            yield return Press("Context", "deploy0");
            yield return Pick(true, 4);
            yield return Press("Context", "deploy1");
            yield return Pick(true, 2);
            for (int i = 0; i < 6; i++) yield return null;
            Shoot("02_布防_模拟器");

            // 3. A wave with a rift panel open on the left gate.
            yield return Aim(_view.Controller.Space.LocalToWorld(SpatialTarget.Pad(3)) + Vector3.up * 0.05f);
            yield return Press("Console", "start");
            yield return Pick(false, 0);
            for (int i = 0; i < 20; i++) yield return null;
            Shoot("03_潮汐与裂隙_模拟器");

        }
    }
}
