// Screenshots of the spatial game for the device-test folder (AR03, 2026-12-01; the device's field of view since
// AR03-H4, 2026-12-02). On demand only: an explicit PlayMode test that renders the head camera into a file. It needs
// a graphics device, so it is run without -nographics:
//
//   Unity.exe -batchmode -projectPath <UnityProject> -runTests -testPlatform PlayMode
//              -testFilter BeyondSight.Tests.SpatialScreenshotTests -testResults <xml> -logFile <log>
//
// The files are what the SIMULATOR shows through the DEVICE's field of view (25.8° up and down, 44° across, 16:9) —
// never a device's own picture. They go to Evidence/C09Sim/screenshots/.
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
            ShotRunner.ClearTestArgs();
        }

        SpatialBattlefieldView _view;
        ArBattleInterface _ui;
        SpatialInputBuffer _buf;

        IEnumerator Aim(Vector3 pointInRoom)
        {
            Vector3 o = LaunchContext.SpatialInput.Frame.Head.Position + new Vector3(0.06f, -0.08f, 0.02f);
            Quaternion look = Quaternion.LookRotation((pointInRoom - o).normalized);
            _buf.SetPointerTracked(true, TrackingState.Tracking, Time.timeAsDouble);
            _buf.SetRay(new Pose(o, look), true, Time.timeAsDouble);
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
            _buf.SetPrimary(true);
            yield return null; yield return null;
            _buf.SetPrimary(false);
            float until = Time.realtimeSinceStartup + 4f;
            while (pressed == null && Time.realtimeSinceStartup < until) yield return null;
            _ui.Pressed -= on;
            yield return null;
            yield return null;
            Assert.That(pressed, Is.EqualTo(name));
        }

        IEnumerator Pick(bool isPad, int index)
        {
            yield return Aim(_view.Controller.Space.LocalToWorld(isPad ? SpatialTarget.Pad(index) : SpatialTarget.Gate(index)));
            _buf.SetPrimary(true);
            yield return null; yield return null;
            _buf.SetPrimary(false);
            float until = Time.realtimeSinceStartup + 4f;
            while (Time.realtimeSinceStartup < until && !(isPad ? _ui.ContextTarget.HasValue : _ui.RiftForced)) yield return null;
            yield return null;
            yield return null;
        }

        void Shoot(string name)
        {
            Camera camera = LaunchContext.Camera;
            // The device's field of view (SpatialConfig: 25.8° up and down, 44° across, over 16:9) — not the simulator's
            // wide one: what is seen here is what the Rokid Max Pro shows (AR03-H4). The simulator's own is put back.
            var config = new SpatialConfig();
            float simulatorFov = camera.fieldOfView;
            camera.fieldOfView = config.DeviceVerticalFovDegrees;
            const int width = 1280, height = 720;
            var target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
            var old = camera.targetTexture;
            camera.targetTexture = target;
            camera.Render();
            camera.targetTexture = old;
            camera.fieldOfView = simulatorFov;
            RenderTexture.active = target;
            var image = new Texture2D(width, height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            image.Apply();
            RenderTexture.active = null;
            string folder = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "Evidence", "C09Sim", "screenshots"));
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(Path.Combine(folder, name + ".png"), image.EncodeToPNG());
            Debug.Log("[SCREENSHOT] " + Path.Combine(folder, name + ".png") + " (" + width + "x" + height + ", " + config.DeviceVerticalFovDegrees.ToString("0.0") + "° up and down: the device's field of view)");
            Object.Destroy(image);
            target.Release();
            Object.Destroy(target);
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator Screenshots_OfTheSimulator()
        {
            // Nothing is drawn without a graphics device (a batch run has none): then there is no picture to take, and
            // a file of nothing must not be written over a real one.
            if (!SpatialBattlefieldView.LinesDraw) { Debug.Log("[SCREENSHOT] skipped: no graphics device, nothing to render"); yield break; }
            // Placed once by itself (AR03-H3); the HUD and the tray laid out from the head (AR03-H4).
            float until = Time.realtimeSinceStartup + 8f;
            while (_view.Controller.State != PlacementState.Placed && Time.realtimeSinceStartup < until) yield return null;
            Assert.That(_view.Controller.State, Is.EqualTo(PlacementState.Placed), "placed once by itself");
            HeadPoseState head = LaunchContext.SpatialInput.Frame.Head;
            for (int i = 0; i < 6; i++) yield return null;

            // 1. The opening, head upright: the HUD over the top of the view, the battlefield under it, nothing before
            //    the field. (The tray is under the bottom of the view here: it is looked down at — the second picture.)
            Vector3 centre = _view.Controller.Space.LocalToWorld(Vector3.zero);
            yield return Aim(centre);
            for (int i = 0; i < 4; i++) yield return null;
            Shoot("01_开局_设备视场");

            // 2. The head tipped nine degrees down (a positive pitch about x), as one does to work the tray: the tray at
            //    the bottom of the view, the field above it, the ray on a card. (The simulator's driver, which moves the
            //    camera, stands back in a test: the head is written to the buffer for the game, and to the camera here.)
            _buf.SetHead(head.Position, Quaternion.Euler(9f, 0f, 0f), Time.timeAsDouble);
            LaunchContext.Camera.transform.localRotation = Quaternion.Euler(9f, 0f, 0f);
            yield return null; yield return null;
            yield return Aim(_ui.Button("Console", "card1").Centre(_ui.Root));
            for (int i = 0; i < 4; i++) yield return null;
            Shoot("02_托盘_设备视场");

            // 3. A pad is picked: its panel opens where the tray was (the tray steps aside), and covers nothing of the field.
            yield return Pick(true, 4);
            for (int i = 0; i < 6; i++) yield return null;
            Shoot("03_塔位面板_设备视场");
            yield return Press("Context", "deploy0");
            yield return Press("Console", "start");
            yield return Pick(false, 0);
            yield return Aim(_ui.Button("Rift", "riftGo1").Centre(_ui.Root));
            Assert.That(_ui.PreviewRoute.Action, Is.EqualTo("聚敌"));
            Shoot("04_聚敌预览");
            yield return Press("Rift", "riftGo2");
            Assert.That(_ui.Snapshot.LinkActive, Is.True);
            Assert.That(_ui.Snapshot.RiftEnergy, Is.EqualTo(1));
            Assert.That(_ui.PreviewRoute, Is.Null);
            yield return new WaitForSeconds(2f);
            Shoot("05_回流");
            _buf.SetHead(head.Position, head.Rotation, Time.timeAsDouble);
            LaunchContext.Camera.transform.localRotation = head.Rotation;
        }
    }
}
