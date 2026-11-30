// The input layer of AR01 (2026-11-30): the source in use, the simulated source's frame, and the actions
// a frame holds. Nothing here touches the rules or the battle: they are plain C# on the input assembly.
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using BeyondSight.Boot;

namespace BeyondSight.Tests
{
    public class InputLayerTests
    {
        SimulatedXRInputProvider _sim;

        [SetUp]
        public void SetUp()
        {
            _sim = new SimulatedXRInputProvider();
            InputRouter.Reset();
        }

        [TearDown]
        public void TearDown()
        {
            InputRouter.Reset();
            LaunchConfiguration.Override(null);
        }

        [Test]
        public void Router_WithoutAnOrderTheSourceIsTheDesktop()
        {
            Assert.That(InputRouter.Source, Is.SameAs(DesktopInputProvider.Default));
            Assert.That(InputRouter.Source.Name, Is.EqualTo("Desktop"));
            Assert.That(InputRouter.IsSimulated, Is.False);
        }

        [Test]
        public void Router_ASetSourceIsTheOneRead_AndNullPutsTheDesktopBack()
        {
            InputRouter.SetSource(_sim);
            Assert.That(InputRouter.Source, Is.SameAs(_sim));
            Assert.That(BattleInput.GetKeyDown(KeyCode.A), Is.False);   // reads the simulated source, not the keyboard

            InputRouter.SetSource(null);
            Assert.That(InputRouter.Source, Is.SameAs(DesktopInputProvider.Default));
        }

        [Test]
        public void Router_ChangeIsReportedOnceWithTheNewSource()
        {
            var seen = new List<IBattleInputSource>();
            System.Action<IBattleInputSource> onChange = s => seen.Add(s);
            InputRouter.SourceChanged += onChange;
            try
            {
                InputRouter.SetSource(_sim);
                InputRouter.SetSource(_sim);            // the same source again: no change
                InputRouter.Reset();
            }
            finally { InputRouter.SourceChanged -= onChange; }
            Assert.That(seen, Is.EqualTo(new IBattleInputSource[] { _sim, DesktopInputProvider.Default }));
        }

        [Test]
        public void Simulated_SaysOfItselfThatItIsSimulated()
        {
            Assert.That(_sim.Name, Is.EqualTo("SimulatedXR"));
            Assert.That(_sim.IsSimulated, Is.True);
            Assert.That(((IBattleInputSource)_sim).IsSimulated, Is.True);
        }

        [Test]
        public void Simulated_APressLastsOneFrame_AndIsHeldUntilLetGo()
        {
            _sim.KeyDown(KeyCode.Space);
            Assert.That(_sim.GetKey(KeyCode.Space), Is.True, "held");
            Assert.That(_sim.GetKeyDown(KeyCode.Space), Is.True, "pressed in the frame it began");
            Assert.That(_sim.GetKeyDown(KeyCode.Space), Is.True, "still pressed for the next reader of the same frame");

            _sim.NextFrame();
            Assert.That(_sim.GetKeyDown(KeyCode.Space), Is.False, "not pressed any more in the next frame");
            Assert.That(_sim.GetKey(KeyCode.Space), Is.True, "but still held");

            _sim.KeyUp(KeyCode.Space);
            _sim.NextFrame();
            Assert.That(_sim.GetKeyUp(KeyCode.Space), Is.True, "released in the frame after it was let go");
            Assert.That(_sim.GetKey(KeyCode.Space), Is.False);
            _sim.NextFrame();
            Assert.That(_sim.GetKeyUp(KeyCode.Space), Is.False, "released for one frame only");
        }

        [Test]
        public void Simulated_APinchIsAButtonForOneFrame_AndThePointerIsWhereItWasPut()
        {
            _sim.SetPointer(new Vector2(120f, 340f));
            Assert.That(BattleInput.mousePosition, Is.Not.EqualTo(new Vector2(120f, 340f)));   // the Desktop source, not this one
            InputRouter.SetSource(_sim);
            Assert.That(BattleInput.mousePosition, Is.EqualTo(new Vector2(120f, 340f)));

            _sim.ClickButton(0);
            Assert.That(BattleInput.GetMouseButtonDown(0), Is.True, "pressed in the frame it is read in");
            Assert.That(BattleInput.GetMouseButtonUp(0), Is.True, "and released in the same frame: a click is a pulse, never held (AR02)");
            Assert.That(BattleInput.GetMouseButton(0), Is.False, "a click is not a hold");
            _sim.NextFrame();
            Assert.That(BattleInput.GetMouseButtonDown(0) || BattleInput.GetMouseButtonUp(0), Is.False, "reported once, for one frame");

            _sim.ButtonDown(0);
            Assert.That(BattleInput.GetMouseButton(0), Is.True, "a pinch that is kept is held");
            _sim.ButtonUp(0);
            _sim.NextFrame();
            Assert.That(BattleInput.GetMouseButton(0), Is.False);
        }

        [Test]
        public void Simulated_ScrollBelongsToTheFrameItWasAddedIn()
        {
            InputRouter.SetSource(_sim);
            _sim.AddScroll(new Vector2(0f, -2f));
            _sim.AddScroll(new Vector2(0f, -1f));
            Assert.That(BattleInput.mouseScrollDelta.y, Is.EqualTo(-3f));
            _sim.NextFrame();
            Assert.That(BattleInput.mouseScrollDelta, Is.EqualTo(Vector2.zero));
        }

        [Test]
        public void Simulated_LostTrackingLetsGoOfEverything_AndIgnoresNewPressesUntilItIsBack()
        {
            _sim.KeyDown(KeyCode.Return);
            _sim.ButtonDown(0);
            _sim.NextFrame();

            _sim.LoseTracking();
            Assert.That(_sim.IsTracking, Is.False);
            Assert.That(_sim.GetKey(KeyCode.Return), Is.False, "let go at once");
            Assert.That(_sim.GetMouseButton(0), Is.False);
            Assert.That(_sim.GetKeyUp(KeyCode.Return), Is.True, "and reported as released");
            Assert.That(_sim.GetMouseButtonUp(0), Is.True);

            _sim.KeyDown(KeyCode.R);            // a hand that is not tracked cannot press
            _sim.ButtonDown(1);
            Assert.That(_sim.GetKey(KeyCode.R), Is.False);
            Assert.That(_sim.GetMouseButton(1), Is.False);

            _sim.NextFrame();
            _sim.RestoreTracking();
            Assert.That(_sim.IsTracking, Is.True);
            Assert.That(_sim.GetKey(KeyCode.Return), Is.False, "nothing comes back held after the loss");
            _sim.KeyDown(KeyCode.R);
            Assert.That(_sim.GetKey(KeyCode.R), Is.True, "presses count again");
        }

        [Test]
        public void Actions_TheKeyboardGivesThemAsTheGameAlwaysReadThem()
        {
            var keys = new KeySource();
            var f = BattleInteractionService.Capture(keys);
            Assert.That(f.Holds(BattleAction.BeginWave), Is.False);

            keys.Press(KeyCode.Alpha1); keys.Press(KeyCode.Space);
            f = BattleInteractionService.Capture(keys);
            Assert.That(f.SelectGuard0, Is.True);
            Assert.That(f.BeginWave, Is.True);
            Assert.That(f.SelectGuard1 || f.SelectGuard2 || f.Cancel || f.Confirm || f.ActivateRift || f.Pause || f.Mute, Is.False);

            keys.Press(KeyCode.Return); keys.Press(KeyCode.KeypadEnter); keys.Press(KeyCode.Escape);
            f = BattleInteractionService.Capture(keys);
            Assert.That(f.Confirm, Is.True, "Enter confirms");
            Assert.That(f.Cancel, Is.True);
        }

        [Test]
        public void Actions_CaptureReadsTheSourceInUse()
        {
            InputRouter.SetSource(_sim);
            _sim.Inject(BattleAction.SelectGuard2);
            var f = BattleInteractionService.Capture();
            Assert.That(f.SelectGuard2, Is.True);
            Assert.That(f.SelectGuard0 || f.SelectGuard1, Is.False);
        }

        [Test]
        public void Actions_EveryActionIsGivenByItsOwnKey()
        {
            foreach (BattleAction action in System.Enum.GetValues(typeof(BattleAction)))
            {
                var source = new SimulatedXRInputProvider();
                BattleAction? reported = null;
                source.ActionInjected += a => reported = a;
                source.Inject(action);
                var f = BattleInteractionService.Capture(source);
                Assert.That(f.Holds(action), Is.True, action.ToString());
                Assert.That(reported, Is.EqualTo(action), "the injection names the action");
                int held = 0;
                foreach (BattleAction other in System.Enum.GetValues(typeof(BattleAction))) if (f.Holds(other)) held++;
                Assert.That(held, Is.EqualTo(1), action.ToString() + " is one action");
            }
        }

        [Test]
        public void Launch_AnOverrideDecides_AndGivingItBackReturnsToThePlatform()
        {
            LaunchConfiguration.Override(AppLaunchMode.XRSimulation);
            Assert.That(LaunchConfiguration.Resolve(), Is.EqualTo(AppLaunchMode.XRSimulation));
            LaunchConfiguration.Override(AppLaunchMode.RokidDevice);
            Assert.That(LaunchConfiguration.Resolve(), Is.EqualTo(AppLaunchMode.RokidDevice));
            LaunchConfiguration.Override(null);
            Assert.That(LaunchConfiguration.Resolve(), Is.EqualTo(AppLaunchMode.Desktop), "in the editor, without the argument, it is the PC game");
        }

        // A source made for one check: it holds the keys it was told to press.
        sealed class KeySource : IBattleInputSource
        {
            readonly HashSet<KeyCode> _down = new HashSet<KeyCode>();
            public string Name => "TestKeys";
            public bool IsSimulated => true;
            public void Press(KeyCode key) => _down.Add(key);
            public bool GetKeyDown(KeyCode key) => _down.Contains(key);
            public bool GetKey(KeyCode key) => _down.Contains(key);
            public bool GetKeyUp(KeyCode key) => false;
            public bool GetMouseButtonDown(int button) => false;
            public bool GetMouseButtonUp(int button) => false;
            public bool GetMouseButton(int button) => false;
            public Vector2 mousePosition => Vector2.zero;
            public Vector2 mouseScrollDelta => Vector2.zero;
        }
    }
}
