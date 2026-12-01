// The simulation launch in play mode (AR01, 2026-11-30): the game boots, reads the simulated XR source,
// and an action given through that source reaches the rules. SIM VERIFIED means exactly this: a scripted
// source in the Unity Editor, never a device.
//
// Run: Unity.exe -batchmode -nographics -projectPath <proj> -runTests -testPlatform PlayMode -testResults <xml>
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using BeyondSight.Boot;
using BeyondSight.Battle;
using BeyondSight.Core.Rules;
using BeyondSight.Spatial;

namespace BeyondSight.Tests
{
    public class XRSimulationPlayModeTests
    {
        [UnitySetUp]
        public IEnumerator Before()
        {
            // Entering play mode has already made the game once: BootEntry runs once, after the scene the editor
            // had open, and that game is a Desktop one. It is ended here, the mode is set from inside play mode
            // (a mode set before play mode would not do: entering it reloads the domain and every static field),
            // and the game is made again through the same entry the Player uses (measured on 2026-11-30).
            yield return null;
            yield return null;
            foreach (var host in Object.FindObjectsOfType<Host>()) Object.Destroy(host.gameObject);
            yield return null;
            LaunchConfiguration.Override(AppLaunchMode.XRSimulation);
            InputRouter.Reset();
            BootEntry.StartGame();

            // Host.Start is a coroutine and makes the world over several frames before it adds the battle.
            for (int i = 0; i < 400; i++)
            {
                yield return null;
                if (Object.FindObjectOfType<BattleController>() != null && InputRouter.Source is SimulatedXRInputProvider) break;
            }
        }

        [UnityTearDown]
        public IEnumerator After()
        {
            // The game is not in a scene (its host object lives outside scenes): it is ended by ending that object.
            var host = GameObject.Find("BeyondSight.Host");
            if (host != null) Object.Destroy(host);
            yield return null;
            LaunchConfiguration.Override(null);
            InputRouter.Reset();
        }

        [UnityTest]
        public IEnumerator SimulationLaunch_TheBattleRunsOnTheSimulatedSource_AndAnActionReachesTheRules()
        {
            var battle = Object.FindObjectOfType<BattleController>();
            Assert.That(battle, Is.Not.Null, "the battle was not made in the simulation launch");

            // 1. The source in use is the simulated one, and it says so.
            Assert.That(InputRouter.Source, Is.InstanceOf<SimulatedXRInputProvider>());
            Assert.That(InputRouter.IsSimulated, Is.True, "a simulation must never pass for a device");

            // 2. The battle was given its camera before its first frame (not left to find one).
            Assert.That(battle.HasCamera, Is.True, "the battle has no camera");

            // 3. A run opens in preparation.
            Assert.That(battle.State, Is.Not.Null);
            Assert.That(battle.State.Phase, Is.EqualTo(RunPhase.Prep));

            // 4. An action through the source: source -> frame of actions -> adapter -> GameCommand -> rules.
            var sim = (SimulatedXRInputProvider)InputRouter.Source;
            sim.Inject(BattleAction.BeginWave);
            for (int i = 0; i < 5 && battle.State.Phase == RunPhase.Prep; i++) yield return null;
            Assert.That(battle.State.Phase, Is.EqualTo(RunPhase.Wave), "the wave did not begin through the simulated source");

            // 5. The hands are lost: nothing is held, and it is reported; nothing new is held until they are back.
            sim.KeyDown(KeyCode.Return);
            yield return null;
            Assert.That(sim.GetKey(KeyCode.Return), Is.True);
            sim.LoseTracking();
            Assert.That(sim.IsTracking, Is.False);
            Assert.That(sim.GetKey(KeyCode.Return), Is.False);
            yield return null;
            Assert.That(sim.GetKeyUp(KeyCode.Return), Is.True, "the release was not reported after the loss");
            sim.KeyDown(KeyCode.R);
            Assert.That(sim.GetKey(KeyCode.R), Is.False, "a lost hand pressed a key");
            sim.RestoreTracking();
            sim.KeyDown(KeyCode.R);
            Assert.That(sim.GetKey(KeyCode.R), Is.True, "a hand that is back cannot press");
            sim.KeyUp(KeyCode.R);
        }

        // ---- AR02: the spatial simulator ----

        [UnityTest]
        public IEnumerator SpatialSimulation_TheSceneStartsTheGameOnAHeadAndHands_AndTheBattlefieldIsPlacedInTheRoom()
        {
            // The game play mode made on the editor's empty scene is ended; then the simulation scene's own boot.
            yield return null;
            yield return null;
            foreach (var host in Object.FindObjectsOfType<Host>()) Object.Destroy(host.gameObject);
            // The PC games made before (the editor's own and the test before) leave their camera objects: they are not
            // children of the host. They are ended too, so that the head camera is the only camera.
            foreach (var oldCamera in Object.FindObjectsOfType<Camera>()) Object.Destroy(oldCamera.gameObject);
            LaunchContext.Reset();
            InputRouter.Reset();
            BattlefieldSpace.Uninstall();
            yield return null;
            yield return null;

            new GameObject("XRSimulationBoot").AddComponent<XRSimulationBoot>();

            BeyondSight.Spatial.SpatialBattlefieldView view = null;
            BattleController battle = null;
            for (int i = 0; i < 600 && (view == null || battle == null); i++)
            {
                yield return null;
                view = Object.FindObjectOfType<BeyondSight.Spatial.SpatialBattlefieldView>();
                battle = Object.FindObjectOfType<BattleController>();
            }

            Assert.That(view, Is.Not.Null, "the spatial view was not made");
            Assert.That(battle, Is.Not.Null, "the battle was not made in the spatial simulation");
            Assert.That(LaunchContext.HasRig && LaunchContext.HasSpatialInput, Is.True, "the launch has a head camera and a spatial source");
            Assert.That(LaunchContext.SpatialInput.IsSimulated, Is.True, "SIMULATED, never passed for a device");
            // No tactical camera of the PC game lives beside the head.
            Assert.That(Object.FindObjectsOfType<TacticalCamera>().Length, Is.EqualTo(0), "no PC camera rig beside the head");
            Assert.That(LaunchContext.Camera.transform.GetComponent<TacticalCamera>(), Is.Null, "and none on the head camera");
            Camera camera = Camera.main;
            Assert.That(camera, Is.Not.Null);
            Assert.That(camera.transform.parent != null && camera.transform.parent.name == "XrRigPlacement", Is.True, "the head camera sits under the rig placement");

            // 1. The battlefield is placed at its configured width, and the camera stands at the inverse of it.
            // The battlefield is placed once, when the head has been tracked steadily for a moment (AR03-H3): no
            // preview, nothing to confirm.
            float placedBy = Time.realtimeSinceStartup + 6f;   // by time: the batch run's frames are short and the placement waits for a steady head
            while (view.Controller.State != PlacementState.Placed && Time.realtimeSinceStartup < placedBy) yield return null;
            Assert.That(view.Controller.State, Is.EqualTo(PlacementState.Placed), "a tracked head gets the battlefield placed once");
            BattlefieldSpace space = view.Controller.Space;
            Assert.That(BattlefieldSpace.LocalBounds.size.x * space.Scale, Is.EqualTo(0.9f).Within(0.001f));
            var simulator = Object.FindObjectOfType<SpatialSimulator>();
            Assert.That(simulator, Is.Not.Null);
            Assert.That(Vector3.Distance(camera.transform.position, space.WorldToLocal(simulator.HeadPosition)), Is.LessThan(0.001f), "the camera is the head, seen through the battlefield's space");

            // 2. Placed, by that one placement.
            Assert.That(view.Controller.State, Is.EqualTo(PlacementState.Placed));

            // 3. New objects of the game are in the battlefield's own space, which is not moved: the battle runs.
            for (int i = 0; i < 10; i++) yield return null;
            Assert.That(battle.State, Is.Not.Null);
            Assert.That(battle.HasCamera, Is.True, "the battle draws through the head camera");

            // 4. Nothing moves it any more: the pointer's orders of AR03-H2 are gone (the user saw the battlefield swing
            //    with the Station on the device); the scale is the placed scale.
            Assert.That(space.Scale, Is.EqualTo(view.Controller.InitialScale).Within(1e-5f));
            Assert.That(view.Controller.AnchorDistance, Is.InRange(0.9f, 2.6f), "placed before the eyes within the configured distances");
        }
    }
}
