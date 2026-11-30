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
    }
}
