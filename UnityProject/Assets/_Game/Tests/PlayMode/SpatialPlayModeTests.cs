// The spatial game in play mode (AR03, 2026-11-30): the contract of spaces on the real objects of the
// simulator, and a whole battle played through the panels by a hand's ray.
//
// SIM VERIFIED means exactly this: a scripted source in the Unity Editor, never a device. Nothing here
// sends a command to the rules directly: every order is a pinch held on a button of the interface, or a
// pinch held on a pad or a gate, given through the same spatial input source a device writes.
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using BeyondSight.Boot;
using BeyondSight.Battle;
using BeyondSight.Core.Rules;
using BeyondSight.Spatial;
using BeyondSight.Ar;

namespace BeyondSight.Tests
{
    public class SpatialPlayModeTests
    {
        SpatialBattlefieldView _view;
        ArBattleInterface _ui;
        BattleController _battle;
        SpatialSimulator _sim;
        SpatialInputBuffer _buf;
        Transform _rp;

        [UnitySetUp]
        public IEnumerator Before()
        {
            // Entering play mode has made a desktop game once: it is ended, the editor's cameras with it.
            // The batch run has no graphics device: the proxies' lines crash Unity's line renderer there.
            SpatialBattlefieldView.Proxies = false;
            ShotRunner.SetTestArg("-bsSound", "0");   // a batch run has no audio device: the sounds cannot be made there
            yield return null;
            yield return null;
            foreach (var host in Object.FindObjectsOfType<Host>()) Object.Destroy(host.gameObject);
            // The simulator of a test before (its boot object outlives that test's host) is ended too: one source, one head.
            foreach (var old in Object.FindObjectsOfType<SpatialSimulator>()) Object.Destroy(old.gameObject);
            foreach (var oldCamera in Object.FindObjectsOfType<Camera>()) Object.Destroy(oldCamera.gameObject);
            LaunchContext.Reset();
            InputRouter.Reset();
            BattlefieldSpace.Uninstall();
            yield return null;
            yield return null;

            new GameObject("XRSimulationBoot").AddComponent<XRSimulationBoot>();
            for (int i = 0; i < 600 && (_view == null || _battle == null || _sim == null); i++)
            {
                yield return null;
                _view = Object.FindObjectOfType<SpatialBattlefieldView>();
                _battle = Object.FindObjectOfType<BattleController>();
                _sim = Object.FindObjectOfType<SpatialSimulator>();
            }
            Assert.That(_view, Is.Not.Null, "the spatial view was not made");
            Assert.That(_battle, Is.Not.Null, "the battle was not made");
            Assert.That(_sim, Is.Not.Null, "the simulator was not made");
            _ui = _view.Interface;
            _buf = _sim.Source.Buffer;
            _rp = LaunchContext.RigPlacement;
            // From here the test moves the hand itself: the simulator's keyboard and mouse driver stands back.
            _sim.enabled = false;
            for (int i = 0; i < 4; i++) yield return null;
        }

        [UnityTearDown]
        public IEnumerator After()
        {
            Time.timeScale = 1f;
            SpatialBattlefieldView.Proxies = true;
            ShotRunner.ClearTestArgs();
            var host = GameObject.Find("BeyondSight.Host");
            if (host != null) Object.Destroy(host);
            foreach (var old in Object.FindObjectsOfType<SpatialSimulator>()) Object.Destroy(old.gameObject);
            yield return null;
            LaunchContext.Reset();
            InputRouter.Reset();
            BattlefieldSpace.Uninstall();
            _view = null; _ui = null; _battle = null; _sim = null;
        }

        // ---- what the test does with a hand ----

        IEnumerator AimAt(Vector3 pointInRoom, Vector3? origin = null)
        {
            Vector3 o = origin ?? (LaunchContext.SpatialInput.Frame.Head.Position + new Vector3(0.06f, -0.08f, 0.02f));
            Quaternion look = Quaternion.LookRotation((pointInRoom - o).normalized);
            _buf.SetHandTracked(Handedness.Right, true, Time.timeAsDouble);
            _buf.SetHandPose(Handedness.Right, o, o, new Pose(o, look), true, Time.timeAsDouble);
            yield return null;
            yield return null;
        }

        /// <summary>Pinches on a button of a panel until the interface presses it.</summary>
        IEnumerator Press(string panel, string name)
        {
            ArButton b = _ui.Button(panel, name);
            Assert.That(b, Is.Not.Null, name + " exists");
            Assert.That(b.Show, Is.True, name + " is shown (" + panel + " visible " + _ui.Panel(panel).Visible + ")");
            Assert.That(b.Enabled, Is.True, name + " can be pressed");
            yield return AimAt(b.Centre(_rp));
            string pressed = null;
            System.Action<ArPanel, string> on = (p, n) => { if (n == name) pressed = n; };
            _ui.Pressed += on;
            _buf.SetPinching(Handedness.Right, true);
            float until = Time.realtimeSinceStartup + 4f;
            while (pressed == null && Time.realtimeSinceStartup < until) yield return null;
            _ui.Pressed -= on;
            _buf.SetPinching(Handedness.Right, false);
            yield return null;
            yield return null;
            Assert.That(pressed, Is.EqualTo(name), name + " was pressed by the hand's ray (under the ray at the end: " + (_ui.HoveredButton ?? "nothing") +
                " on " + (_ui.Hovered != null ? _ui.Hovered.Name : "-") + " at " + _ui.UnderRayDistance.ToString("F2") + " m; the button is shown " + b.Show + ", enabled " + b.Enabled +
                ", its centre " + b.Centre(_rp).ToString("F2") + ", the hand " + _buf.Frame.Right.AimPose.position.ToString("F2") + " tracked " + _buf.Frame.Right.Tracked + " pinching " + _buf.Frame.Right.Pinching +
                "; panel " + b.Panel.Name + " local " + b.Panel.Transform.localPosition.ToString("F2") + " rot " + b.Panel.Transform.localEulerAngles.ToString("F0") + " scale " + b.Panel.Transform.localScale.ToString("F3") +
                " visible " + b.Panel.Visible + " active " + b.Panel.Transform.gameObject.activeInHierarchy + "; button anchored " + b.RectTransform.anchoredPosition.ToString("F1") + " size " + b.RectTransform.sizeDelta.ToString("F1") +
                " local " + b.RectTransform.localPosition.ToString("F3") + " world " + b.RectTransform.position.ToString("F2") + " scale " + b.RectTransform.localScale.ToString("F2") + "; space " + _view.Controller.Space.Position.ToString("F2") + " x" + _view.Controller.Space.Scale.ToString("F4") +
                " initial x" + _view.Controller.InitialScale.ToString("F4") + " state " + _view.Controller.State + " gesture " + _view.Controller.Gesture.State + " left pinching " + _buf.Frame.Left.Pinching + " right pinching " + _buf.Frame.Right.Pinching + ")");
        }

        /// <summary>
        /// Pinches on a pad or a gate of the battlefield until the interface has it.
        /// guardsBefore below zero: the pad's panel is waited for. Otherwise a card is chosen and the pinch sets the
        /// guard: what is waited for is one guard more on the field than guardsBefore.
        /// </summary>
        IEnumerator Pick(bool isPad, int index, int guardsBefore = -1)
        {
            Vector3 point = _view.Controller.Space.LocalToWorld(isPad ? SpatialTarget.Pad(index) : SpatialTarget.Gate(index));
            yield return AimAt(point);
            _buf.SetPinching(Handedness.Right, true);
            float until = Time.realtimeSinceStartup + 4f;
            while (Time.realtimeSinceStartup < until)
            {
                bool got = isPad ? (guardsBefore >= 0 ? GuardsOnField(_ui.Snapshot) > guardsBefore
                    : _ui.ContextTarget.HasValue && _ui.ContextTarget.Value.IsPad && _ui.ContextTarget.Value.Index == index) : _ui.RiftForced;
                if (got) break;
                yield return null;
            }
            _buf.SetPinching(Handedness.Right, false);
            yield return null;
            if (isPad && guardsBefore < 0) Assert.That(_ui.ContextTarget.HasValue && _ui.ContextTarget.Value.Index == index, Is.True, "pad " + index + " was picked by the hand's ray");
            else if (isPad) Assert.That(GuardsOnField(_ui.Snapshot) > guardsBefore, Is.True, "the pinch held on pad " + index + " set the chosen guard there");
            else Assert.That(_ui.RiftForced, Is.True, "gate " + index + " was picked by the hand's ray");
        }

        IEnumerator ConfirmPlacement()
        {
            for (int i = 0; i < 50 && _view.Controller.State != PlacementState.PlacementPreview; i++) yield return null;
            Assert.That(_view.Controller.State, Is.EqualTo(PlacementState.PlacementPreview), "the game opens on the placement preview");
            // The battlefield goes where the hand points: a metre before the eyes, on the plane it stands on.
            HeadPoseState head = LaunchContext.SpatialInput.Frame.Head;
            Vector3 forward = head.Rotation * Vector3.forward; forward.y = 0f; forward = forward.normalized;
            Vector3 spot = head.Position + forward * 1.0f + Vector3.down * SpatialConfig.PlacementPlane;
            yield return AimAt(spot);
            Assert.That(Vector3.Distance(_view.Controller.PreviewPosition, spot), Is.LessThan(0.02f), "the preview follows the hand's ray to the spot");
            yield return Press("Placement", "placeConfirm");
            Assert.That(_view.Controller.State, Is.EqualTo(PlacementState.Placed));
        }

        // ---- the contract of spaces, on the real objects ----

        static Transform FindDeep(Transform root, string name)
        {
            if (root.name == name) return root;
            foreach (Transform t in root) { var r = FindDeep(t, name); if (r != null) return r; }
            return null;
        }

        [UnityTest]
        public IEnumerator Contract_MarkersStandOnThePads_TheRayHitsWhatTheEyeSees_AndTheHeadKeepsItsPlace()
        {
            yield return ConfirmPlacement();
            BattlefieldSpace space = _view.Controller.Space;
            Camera camera = LaunchContext.Camera;
            var battlefieldObject = GameObject.Find("World");
            Assert.That(battlefieldObject, Is.Not.Null, "the battlefield was built");

            Vector3 headBefore = LaunchContext.SpatialInput.Frame.Head.Position;
            float k0 = space.Scale / _view.Controller.InitialScale;
            Vector3 cardA = Vector3.zero, cardB = Vector3.zero;
            float firstDistance = -1f;

            float level = headBefore.y - SpatialConfig.PlacementPlane;   // the plane the battlefield stands on
            var cases = new List<(Vector3 position, float yaw, float ratio)>
            {
                (new Vector3(0.0f, level, 1.0f), 0f, 1f),
                (new Vector3(0.25f, level - 0.15f, 0.8f), 35f, 2f),
                (new Vector3(-0.2f, level + 0.05f, 1.3f), -70f, 0.6f),
                (new Vector3(0.1f, level - 0.05f, 1.1f), 140f, 1.3f),
            };
            foreach (var c in cases)
            {
                space.Set(c.position, Quaternion.Euler(0f, c.yaw, 0f), _view.Controller.InitialScale * c.ratio);
                yield return null;
                yield return null;
                string where = "at " + c.position + " yaw " + c.yaw + " x" + c.ratio;

                // 1. The head's pose in the room does not change with the battlefield's place: the physical head did not move.
                HeadPoseState head = LaunchContext.SpatialInput.Frame.Head;
                Assert.That(Vector3.Distance(head.Position, headBefore), Is.LessThan(1e-5f), "the head keeps its place " + where);
                // ...and it is what the real camera reads back through rule 3 (scene → room), and the head object's own local pose.
                Assert.That(Vector3.Distance(space.ToTracking(camera.transform.position), head.Position), Is.LessThan(1e-3f), "the camera's scene pose, brought to the room, is the head's " + where);
                Assert.That(Vector3.Distance(camera.transform.localPosition, _sim.HeadPosition), Is.LessThan(1e-3f), "the head object under the rig placement is where the simulator put it " + where);

                // 2. Markers stand on the pads and the gates, in the scene and as the eye sees them.
                for (int i = 0; i < SpatialTarget.PadCount; i++)
                {
                    var marker = FindDeep(LaunchContext.AppRoot != null ? LaunchContext.AppRoot : _rp, "PadMarker" + i);
                    var pad = FindDeep(battlefieldObject.transform, "Pad_" + i);
                    Assert.That(marker, Is.Not.Null, "marker " + i); Assert.That(pad, Is.Not.Null, "pad " + i);
                    Vector3 padTop = pad.position + Vector3.up * 0.12f;
                    Assert.That(Vector3.Distance(marker.position, padTop), Is.LessThan(2e-3f * space.Scale / _view.Controller.InitialScale), "marker " + i + " stands on its pad " + where);
                    Vector3 a = camera.WorldToScreenPoint(marker.position), b = camera.WorldToScreenPoint(padTop);
                    Assert.That(Vector2.Distance(new Vector2(a.x, a.y), new Vector2(b.x, b.y)), Is.LessThan(0.5f), "marker " + i + " is seen where its pad is " + where);
                }
                for (int n = 0; n < SpatialTarget.GateCount; n++)
                {
                    var marker = FindDeep(LaunchContext.AppRoot != null ? LaunchContext.AppRoot : _rp, "GateMarker" + n);
                    var gate = GameObject.Find("Gate_" + Battlefield.Nodes[n].name);
                    Assert.That(marker, Is.Not.Null, "gate marker " + n); Assert.That(gate, Is.Not.Null, "gate " + n);
                    Vector3 gateTop = gate.transform.position + Vector3.up * 1.2f;
                    Assert.That(Vector3.Distance(marker.position, gateTop), Is.LessThan(2e-3f * space.Scale / _view.Controller.InitialScale), "gate marker " + n + " stands on its gate " + where);
                }

                // 3. Scene and room are one transform apart, on real positions.
                Vector3 probe = new Vector3(0.3f, 1.2f, 0.4f);
                Assert.That(Vector3.Distance(space.ToTracking(space.ToScene(probe)), probe), Is.LessThan(1e-4f), "room → scene → room " + where);
                Assert.That(Vector3.Distance(space.ToScene(space.LocalToWorld(padLocal(2))), padLocal(2)), Is.LessThan(1e-4f), "the scene place of a pad's room position is the pad's own " + where);

                // 4. The panels keep a size in real metres: the cards are 14.7 cm apart, between half and double when the battlefield is resized.
                ArButton card0 = _ui.Button("Console", "card0"), card1 = _ui.Button("Console", "card1");
                Assert.That(_ui.Console.Visible, Is.True, "the console is shown once placed");
                cardA = card0.Centre(_rp); cardB = card1.Centre(_rp);
                float distance = Vector3.Distance(cardA, cardB);
                float k = Mathf.Clamp(c.ratio, 0.5f, 2f);
                Assert.That(distance, Is.EqualTo(0.099f * k).Within(0.004f), "the cards' distance in the room " + where);
                float world = Vector3.Distance(card0.RectTransform.position, card1.RectTransform.position);
                Assert.That(world / distance, Is.EqualTo(_rp.lossyScale.x).Within(0.01f), "and in the scene it is that times the rig placement's scale " + where);
                // The head looks at the console's cards from less than 1.6 m and from above the table: nothing of it is behind the near plane.
                Assert.That(Vector3.Distance(cardA, head.Position), Is.InRange(0.3f, 1.8f), "the console is within reach of the eyes " + where);
                // Above the console's top edge, the sight line to the top of the core machine passes clear: the console hides nothing of the field.
                Vector3 coreTop = space.ToTracking(space.ToScene(SpatialTarget.Pad(6) + Vector3.up * 1.6f));
                Vector3 edge = cardA + Vector3.up * 0.02f + (cardA - cardB).normalized * 0.0f;
                Vector3 toCore = (coreTop - head.Position).normalized;
                Vector3 atEdge = head.Position + toCore * Vector3.Dot(edge - head.Position, toCore);
                Assert.That(atEdge.y - edge.y, Is.GreaterThan(0.01f), "the sight line to the core passes over the console " + where);

                // 5. What the eye sees of a pad is where the hand's ray must go: the ray from the head through the pad's
                //    image hits that pad (the controller's own hit test), and no other.
                for (int i = 0; i < SpatialTarget.PadCount; i += 3)
                {
                    Vector3 target = space.LocalToWorld(SpatialTarget.Pad(i));
                    yield return AimAt(target);
                    Assert.That(_view.Controller.Hover.HasValue && _view.Controller.Hover.Value.IsPad && _view.Controller.Hover.Value.Index == i, Is.True, "the ray hits pad " + i + " " + where);
                    Assert.That(_view.UiTookTheRay, Is.False, "and no panel is in the way " + where + " (under the ray: " + (_ui.HoveredButton ?? "nothing") + " at " + _ui.UnderRayDistance.ToString("F2") + " m, the pad at " + _view.Controller.HoverDistance.ToString("F2") + " m)");
                }
            }

            // 6. Two hands move the battlefield by their own move — the same move at every scale, so the battlefield's
            //    own transform does not amplify it: once at this scale and once at twice it.
            _buf.SetHandTracked(Handedness.Left, true, Time.timeAsDouble);
            Vector3 mid = new Vector3(0.0f, 1.25f, 0.6f), apart = new Vector3(0.12f, 0f, 0f);
            Vector3 move = new Vector3(0.06f, 0f, 0.0f);
            float dx0 = float.NaN, dx1 = float.NaN;
            for (int round = 0; round < 2; round++)
            {
                if (round == 1)
                {
                    space.Set(space.Position, space.Rotation, space.Scale * 2f);
                    yield return null; yield return null;
                }
                HandsPinching(mid - apart, mid + apart, true);
                float taken = Time.realtimeSinceStartup + 3f;   // by time, not by frames: the batch run's frames are short
                while (_view.Controller.State != PlacementState.Manipulating && Time.realtimeSinceStartup < taken) yield return null;
                Assert.That(_view.Controller.State, Is.EqualTo(PlacementState.Manipulating), "two hands pinching take the battlefield (round " + round + ")");
                Vector3 p0 = _view.Controller.Space.Position;
                HandsPinching(mid - apart + move, mid + apart + move, true);
                yield return new WaitForSeconds(0.35f);   // the gesture follows the hands with a lag: by time, not by frames
                Vector3 delta = _view.Controller.Space.Position - p0;
                Assert.That(delta.x, Is.GreaterThan(0.05f), "the battlefield follows the hands' move (round " + round + ")");
                Assert.That(Mathf.Abs(delta.z), Is.LessThan(0.02f), "and only that move (round " + round + ")");
                Assert.That(Vector3.Distance(LaunchContext.SpatialInput.Frame.Head.Position, headBefore), Is.LessThan(1e-5f), "the head did not move with it (round " + round + ")");
                if (round == 0) dx0 = delta.x; else dx1 = delta.x;
                HandsPinching(mid - apart + move, mid + apart + move, false);
                for (int i = 0; i < 4; i++) yield return null;
                Assert.That(_view.Controller.State, Is.EqualTo(PlacementState.Placed), "let go: placed (round " + round + ")");
            }
            // (The gesture follows the hands with a lag and dead zones: the two rounds settle a few millimetres apart, not the twice a scale would make.)
            Assert.That(dx1, Is.EqualTo(dx0).Within(0.006f), "the same move of the hands moves the battlefield the same at twice the scale");
        }

        static Vector3 padLocal(int i) => SpatialTarget.Pad(i);

        void HandsPinching(Vector3 left, Vector3 right, bool pinching)
        {
            double t = Time.timeAsDouble;
            _buf.SetHandTracked(Handedness.Left, true, t); _buf.SetHandTracked(Handedness.Right, true, t);
            _buf.SetHandPose(Handedness.Left, left, left, new Pose(left, Quaternion.identity), false, t);
            _buf.SetHandPose(Handedness.Right, right, right, new Pose(right, Quaternion.identity), false, t);
            _buf.SetPinching(Handedness.Left, pinching); _buf.SetPinching(Handedness.Right, pinching);
        }

        // ---- the interface's own rules ----

        [UnityTest]
        public IEnumerator Interface_TwoHandsPressNothing_AndAHoldDroppedByALostHandPressesNothing()
        {
            yield return ConfirmPlacement();
            yield return Press("Console", "pause");
            Assert.That(_ui.Snapshot.Paused, Is.True, "a pinch held on 暂停 pauses");

            // Two hands pinching over a button: nothing is pressed (it is a gesture on the battlefield, not a click).
            ArButton resume = _ui.Button("Console", "pause");
            Assert.That(resume.Show && resume.Enabled, Is.True, "the same button now reads 继续");
            string pressed = null;
            System.Action<ArPanel, string> on = (p, n) => pressed = n;
            _ui.Pressed += on;
            Vector3 centre = resume.Centre(_rp);
            Vector3 o = LaunchContext.SpatialInput.Frame.Head.Position + new Vector3(0.0f, -0.08f, 0.02f);
            double t = Time.timeAsDouble;
            _buf.SetHandTracked(Handedness.Left, true, t);
            _buf.SetHandPose(Handedness.Left, o, o, new Pose(o, Quaternion.LookRotation((centre - o).normalized)), true, t);
            _buf.SetHandPose(Handedness.Right, o, o, new Pose(o, Quaternion.LookRotation((centre - o).normalized)), true, t);
            _buf.SetPinching(Handedness.Left, true); _buf.SetPinching(Handedness.Right, true);
            float until = Time.realtimeSinceStartup + 1.5f;
            while (Time.realtimeSinceStartup < until) yield return null;
            Assert.That(pressed, Is.Null, "two hands pinching over a button press nothing");
            _buf.SetHandTracked(Handedness.Left, false, t);
            _buf.SetPinching(Handedness.Left, false);
            yield return null; yield return null;

            // One hand holds the pinch on the button, and the hand is lost before the hold is through: nothing is pressed.
            _buf.SetPinching(Handedness.Right, false);
            yield return null;
            _buf.SetPinching(Handedness.Right, true);
            yield return null;
            _buf.SetHandTracked(Handedness.Right, false, Time.timeAsDouble);
            until = Time.realtimeSinceStartup + 0.5f;
            while (Time.realtimeSinceStartup < until) yield return null;
            Assert.That(pressed, Is.Null, "a hand lost during the hold presses nothing");
            _ui.Pressed -= on;
            _buf.SetHandTracked(Handedness.Right, true, Time.timeAsDouble);
            _buf.SetPinching(Handedness.Right, false);
            yield return Press("Console", "pause");
            Assert.That(_ui.Snapshot.Paused, Is.False, "and the button still works");
        }

        [UnityTest]
        public IEnumerator Interface_TheChineseOfThePanelsCanBeDrawn()
        {
            Assert.That(ArFont.Get(), Is.Not.Null, "the game has a font");
            Assert.That(ArFont.MissingGlyphs, Is.EqualTo(""), "every character of the game's sources has a glyph");
            string[] texts = { "开始潮汐", "暂停", "继续", "重新开始", "震弩", "贯甲弩", "掌霜仪", "界核屹立 · 胜利", "界核失守",
                "裂隙联结", "确认放置", "重新放置", "恢复尺度", "跳过强化", "再玩一次", "收起", "解锁塔位", "塔位", "晶石", "裂隙",
                "决战 · 断界将", "群攻 · 射程 5.5", "破甲", "减速 35%", "▶ 左门·入 → 左门·出" };
            foreach (string text in texts) Assert.That(ArFont.Has(text), Is.True, "the font can draw: " + text);
            yield return ConfirmPlacement();
            // And the panels show those very words through TextMeshPro with that font.
            ArButton start = _ui.Button("Console", "start");
            Assert.That(start.Show, Is.True, "开始潮汐 is offered before the first wave");
            Assert.That(start.GameObject.GetComponentInChildren<TMPro.TMP_Text>(true).font, Is.SameAs(ArFont.Get()), "the button's text is drawn with the game's font");
        }

        // ---- a whole battle by hand ----

        static int GuardsOnField(ArSnapshot s)
        {
            int n = 0;
            foreach (var slot in s.Slots) if (slot.Occupied) n++;
            return n;
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator Interface_AWholeBattleIsPlayedByHandsAlone_ThroughTheBoss_AndStartedAgain()
        {
            // The PC's game runs at 1; four times keeps the simulation's steps near the PC's and the test short.
            // Twice the PC's pace: the rules then take steps of about 0.03 s, as the PC game does on a slow frame, and
            // the battle with the hands' own delays on top stays inside five minutes.
            Time.timeScale = 2f;
            yield return ConfirmPlacement();
            Assert.That(_ui.Console.Visible, Is.True, "the console is shown once the battlefield is placed");
            Assert.That(_ui.Snapshot.Phase, Is.EqualTo(RunPhase.Prep), "the battle waits in preparation");
            Assert.That(_ui.Snapshot.Wave, Is.EqualTo(0));

            // Two guards by the pad's panel: a pad is picked, the panel by it offers the guards, a name is pressed.
            yield return Pick(true, 0);
            Assert.That(_ui.Context.Visible, Is.True, "the picked pad has its panel");
            yield return Press("Context", "deploy0");
            Assert.That(_ui.Snapshot.Slots[0].Occupied && _ui.Snapshot.Slots[0].GuardType == 0, Is.True, "a 震弩 stands on pad 1");
            Assert.That(_ui.Snapshot.Crystals, Is.EqualTo(50), "and was paid for by the rules");
            yield return Pick(true, 4);
            yield return Press("Context", "deploy1");
            Assert.That(_ui.Snapshot.Slots[4].Occupied && _ui.Snapshot.Slots[4].GuardType == 1, Is.True, "a 贯甲弩 stands on pad 5");
            Assert.That(_ui.Snapshot.Crystals, Is.EqualTo(0), "90 - 40 - 50");

            // Pause and go on.
            yield return Press("Console", "pause");
            Assert.That(_ui.Snapshot.Paused, Is.True);
            yield return Press("Console", "pause");
            Assert.That(_ui.Snapshot.Paused, Is.False);

            // The rest of the battle the way the PC game's own scripted player plays it, by hand: bolts on the empty
            // pads while they can be paid for (a card chosen, then a pinch on the pad: one pinch sets the guard), the
            // link that player would open, the middle card — until 断界将 has come and the battle is decided.
            bool riftOpened = false, cardTaken = false, bossPendingSeen = false, bossFought = false, riftWasActive = false;
            int guardsSetByCard = 0, wavesSeen = 0;
            float deadline = Time.realtimeSinceStartup + 460f;
            int steps = 0;
            string info = "";
            while (!_ui.Snapshot.Finished && Time.realtimeSinceStartup < deadline && steps++ < 1800)
            {
                ArSnapshot s = _ui.Snapshot;
                if (s.BossPending) bossPendingSeen = true;
                if (s.BossActive) bossFought = true;
                if (s.Wave > wavesSeen) wavesSeen = s.Wave;
                info = "wave " + s.Wave + "/" + s.WaveCount + " " + s.Phase + " game " + s.Time.ToString("0.0") + "s enemies " + s.EnemiesAlive + " kills " + s.Kills +
                    " crystals " + s.Crystals + " core " + s.CoreHp + " guards " + GuardsOnField(s) + " bossPending " + s.BossPending + " bossActive " + s.BossActive +
                    " boss " + Mathf.CeilToInt(s.BossHp01 * 100f) + "% timeScale " + Time.timeScale + " real " + Time.realtimeSinceStartup.ToString("0") + "s";
                if (s.UpgradeOpen)
                {
                    int index = s.Upgrades.Count >= 2 ? 1 : 0;   // the scripted player takes the middle card
                    yield return Press("Modal", "choose" + index);
                    cardTaken = true;
                    continue;
                }
                if (s.Phase == RunPhase.Prep)
                {
                    int slot = -1;
                    for (int i = 0; i < s.Slots.Length && slot < 0; i++) if (s.Slots[i].Unlocked && !s.Slots[i].Occupied) slot = i;
                    if (slot >= 0 && s.Crystals >= s.Guards[0].Cost)
                    {
                        if (_ui.ArmedCard != 0)
                        {
                            yield return Press("Console", "card0");
                            Assert.That(_ui.ArmedCard, Is.EqualTo(0), "the card 震弩 is chosen");
                        }
                        int before = GuardsOnField(_ui.Snapshot);
                        yield return Pick(true, slot, before);   // with a card chosen, the pinch sets the guard: no panel
                        Assert.That(GuardsOnField(_ui.Snapshot), Is.EqualTo(before + 1), "a pinch held on the pad set the chosen guard there (" + info + ")");
                        Assert.That(_ui.Context.Visible, Is.False, "with a card chosen, the pad's panel does not open");
                        guardsSetByCard++;
                        continue;
                    }
                    yield return Press("Console", "start");
                    continue;
                }
                if (s.Phase == RunPhase.Wave)
                {
                    if (s.LinkActive) riftWasActive = true;
                    int row = -1;
                    for (int i = 0; i < s.Rifts.Length; i++) if (s.Rifts[i].Ready && s.Rifts[i].Entry == s.SuggestedRift) { row = i; break; }
                    if (row >= 0)
                    {
                        yield return Pick(false, s.Rifts[row].Entry);
                        yield return Press("Rift", "riftGo" + row);
                        riftOpened = true;
                        continue;
                    }
                }
                yield return new WaitForSecondsRealtime(0.25f);
            }
            ArSnapshot result = _ui.Snapshot;
            Debug.Log("[ARTEST] the battle by hands alone: " + result.Result + " (" + result.ResultText + ") core " + result.CoreHp + "/" + result.CoreMaxHp +
                ", kills " + result.Kills + ", redirects " + result.Redirects + ", guards lost " + result.GuardsLost + ", guards set by a chosen card " + guardsSetByCard +
                ", waves " + wavesSeen + ", boss pending seen " + bossPendingSeen + ", boss fought " + bossFought + ", rift active seen " + riftWasActive + " | " + info);
            Assert.That(bossPendingSeen, Is.True, "the battle reached the preparation before 断界将: " + info);
            Assert.That(bossFought, Is.True, "断界将 came onto the field: " + info);
            Assert.That(result.Finished, Is.True, "the battle was decided after the Boss: " + info);
            Assert.That(result.Wave, Is.EqualTo(result.WaveCount), "it was decided in the last wave, the Boss's: " + info);
            Assert.That(result.Result == RunResult.Victory || result.Result == RunResult.Defeat, Is.True, "the result is one of the two: " + result.Result);
            Assert.That(guardsSetByCard, Is.GreaterThanOrEqualTo(2), "guards were set by a chosen card and a pinch on the pad");
            Assert.That(cardTaken, Is.True, "a card between waves was taken by hand");
            Assert.That(riftOpened && result.Redirects > 0, Is.True, "rifts were opened by hand and enemies went through them");
            Assert.That(result.Kills, Is.GreaterThan(0));

            // The result is on show, says what happened, and a pinch on 再玩一次 starts a new battle through the rules.
            Assert.That(_ui.Modal.Visible, Is.True, "the result is on show");
            Assert.That(_ui.Button("Modal", "again").Show, Is.True, "again is offered");
            yield return Press("Modal", "again");
            ArSnapshot fresh = _ui.Snapshot;
            Assert.That(fresh.Phase == RunPhase.Prep && fresh.Wave == 0 && fresh.Crystals == 90 && GuardsOnField(fresh) == 0, Is.True, "a new battle begins with what a battle begins with");
            Assert.That(_ui.ArmedCard, Is.EqualTo(-1), "and no card chosen");
        }
    }
}
