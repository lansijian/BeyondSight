// The spatial game without a device, played through the production path in the Editor (AR02, AR03; the pointer since
// AR03-H2, the fixed battlefield and the game's own ray since AR03-H3, 2026-12-01): the simulator's mouse pointer
// writes the same ISpatialInputSource the Station Pro's controller writes on a device, and the test moves that
// pointer itself — the simulator's own driver stands back. These say how the code behaves, not what a Rokid AR
// Studio does; a device says that (the device's log, and the user's hands).
//
// What went before (2026-12-01): the battlefield followed the pointer's ray until it was confirmed, and the tray
// followed the head — on the device the whole interface swung with the Station in the player's hand, and the SDK's
// ray was never seen. The tests that went with it (confirm the placement, the drag of the move order, the scale and
// turn orders) are replaced by these: nothing the pointer or the head does moves the battlefield or the tray.
using System.Collections;
using System.Collections.Generic;
using BeyondSight.Ar;
using BeyondSight.Battle;
using BeyondSight.Boot;
using BeyondSight.Core.Rules;
using BeyondSight.Spatial;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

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
            // From here the test moves the pointer and the head itself: the simulator's keyboard and mouse driver stands back.
            _sim.enabled = false;
            // The battlefield is placed once, when the head's tracking has been steady: no click of the test's.
            float until = Time.realtimeSinceStartup + 8f;
            while (_view.Controller.State != PlacementState.Placed && Time.realtimeSinceStartup < until) yield return null;
            Assert.That(_view.Controller.State, Is.EqualTo(PlacementState.Placed), "the battlefield is placed by itself once the head is tracked");
            Assert.That(_ui.TrayFixed, Is.True, "and the tray with it");
            for (int i = 0; i < 4; i++) yield return null;
        }

        [UnityTearDown]
        public IEnumerator After()
        {
            Time.timeScale = 1f;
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

        // ---- what the test does with the pointer and the head ----

        /// <summary>The ray from just under the eyes to a point of the room (as the Station's ray comes from under the view).</summary>
        IEnumerator AimAt(Vector3 pointInRoom, Vector3? origin = null)
        {
            Vector3 o = origin ?? (LaunchContext.SpatialInput.Frame.Head.Position + new Vector3(0.0f, -0.06f, 0.02f));
            Quaternion look = Quaternion.LookRotation((pointInRoom - o).normalized);
            _buf.SetPointerTracked(true, TrackingState.Tracking, Time.timeAsDouble);
            _buf.SetRay(new Pose(o, look), true, Time.timeAsDouble);
            yield return null;
            yield return null;
        }

        IEnumerator AimDirection(Vector3 origin, Vector3 direction)
        {
            _buf.SetPointerTracked(true, TrackingState.Tracking, Time.timeAsDouble);
            _buf.SetRay(new Pose(origin, Quaternion.LookRotation(direction.normalized)), true, Time.timeAsDouble);
            yield return null;
            yield return null;
        }

        /// <summary>The head somewhere else: the battlefield and the tray must not care.</summary>
        IEnumerator HeadAt(Vector3 position, float yaw)
        {
            _buf.SetHead(position, Quaternion.Euler(0f, yaw, 0f), Time.timeAsDouble);
            yield return null;
            yield return null;
        }

        /// <summary>The primary button down, two frames, up, two frames: a click wherever the ray is.</summary>
        IEnumerator Click()
        {
            _buf.SetPrimary(true);
            yield return null;
            yield return null;
            _buf.SetPrimary(false);
            yield return null;
            yield return null;
        }

        /// <summary>Clicks on a button of a panel until the interface presses it.</summary>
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
            _buf.SetPrimary(true);
            yield return null;
            yield return null;
            Assert.That(_ui.HoveredButton, Is.EqualTo(name), "the button is under the ray while it is pressed (under the ray: " + (_ui.HoveredButton ?? "nothing") +
                " on " + (_ui.Hovered != null ? _ui.Hovered.Name : "-") + " at " + _ui.UnderRayDistance.ToString("F2") + " m; the button is shown " + b.Show + ", enabled " + b.Enabled +
                ", its centre " + b.Centre(_rp).ToString("F2") + ", the ray " + _buf.Frame.Pointer.Ray.position.ToString("F2") + " -> " + _view.RayEndsOn +
                "; panel " + b.Panel.Name + " local " + b.Panel.Transform.localPosition.ToString("F2") + " rot " + b.Panel.Transform.localEulerAngles.ToString("F0") + " scale " + b.Panel.Transform.localScale.ToString("F3") +
                " visible " + b.Panel.Visible + " active " + b.Panel.Transform.gameObject.activeInHierarchy + "; button anchored " + b.RectTransform.anchoredPosition.ToString("F1") + " size " + b.RectTransform.sizeDelta.ToString("F1") +
                " world " + b.RectTransform.position.ToString("F2") + " scale " + b.RectTransform.localScale.ToString("F2") + "; space " + _view.Controller.Space.Position.ToString("F2") + " x" + _view.Controller.Space.Scale.ToString("F4") +
                " state " + _view.Controller.State + ")");
            float until = Time.realtimeSinceStartup + 2f;
            while (pressed == null && Time.realtimeSinceStartup < until) yield return null;
            _buf.SetPrimary(false);
            until = Time.realtimeSinceStartup + 2f;
            while (pressed == null && Time.realtimeSinceStartup < until) yield return null;
            _ui.Pressed -= on;
            yield return null;
            yield return null;
            Assert.That(pressed, Is.EqualTo(name), name + " was pressed by the click (the release is the press: nothing before it)");
        }

        /// <summary>
        /// Clicks on a pad or a gate of the battlefield until the interface has it. guardsBefore below zero: the pad's
        /// panel is waited for. Otherwise a card is chosen and the click sets the guard: what is waited for is one guard
        /// more on the field than guardsBefore.
        /// </summary>
        IEnumerator Pick(bool isPad, int index, int guardsBefore = -1)
        {
            Vector3 point = _view.Controller.Space.LocalToWorld(isPad ? SpatialTarget.Pad(index) : SpatialTarget.Gate(index));
            yield return AimAt(point);
            yield return Click();
            float until = Time.realtimeSinceStartup + 4f;
            while (Time.realtimeSinceStartup < until)
            {
                bool got = isPad ? (guardsBefore >= 0 ? GuardsOnField(_ui.Snapshot) > guardsBefore
                    : _ui.ContextTarget.HasValue && _ui.ContextTarget.Value.IsPad && _ui.ContextTarget.Value.Index == index) : _ui.RiftForced;
                if (got) break;
                yield return null;
            }
            if (isPad && guardsBefore < 0) Assert.That(_ui.ContextTarget.HasValue && _ui.ContextTarget.Value.Index == index, Is.True, "pad " + index + " was picked by the click");
            else if (isPad) Assert.That(GuardsOnField(_ui.Snapshot) > guardsBefore, Is.True, "the click on pad " + index + " set the chosen guard there");
            else Assert.That(_ui.RiftForced, Is.True, "gate " + index + " was picked by the click");
        }

        /// <summary>Presses a guard card, carries the ray to a point of the room (the drag), and lets go there.</summary>
        IEnumerator DragCard(int card, Vector3 to)
        {
            ArButton b = _ui.Button("Console", "card" + card);
            yield return AimAt(b.Centre(_rp));
            _buf.SetPrimary(true);
            yield return null;
            yield return null;
            Assert.That(_ui.DraggingCard, Is.False, "a press on the card alone is not a drag yet");
            yield return AimAt(to);
            float until = Time.realtimeSinceStartup + 2f;
            while (!_ui.DraggingCard && Time.realtimeSinceStartup < until) yield return null;
            Assert.That(_ui.DraggingCard, Is.True, "the card pressed and carried off is dragged");
            yield return null;
            yield return null;
        }

        IEnumerator Release()
        {
            _buf.SetPrimary(false);
            yield return null;
            yield return null;
        }

        Vector3 PadWorld(int i) => _view.Controller.Space.LocalToWorld(SpatialTarget.Pad(i));

        // ---- the contract of spaces, on the real objects ----

        static Transform FindDeep(Transform root, string name)
        {
            if (root == null) return null;
            if (root.name == name) return root;
            foreach (Transform t in root) { var r = FindDeep(t, name); if (r != null) return r; }
            return null;
        }

        static Vector3 padLocal(int i) => SpatialTarget.Pad(i);

        [UnityTest]
        public IEnumerator Contract_MarkersStandOnThePads_TheRayHitsWhatTheEyeSees_AndTheHeadKeepsItsPlace()
        {
            BattlefieldSpace space = _view.Controller.Space;
            Camera camera = LaunchContext.Camera;
            var battlefieldObject = GameObject.Find("World");
            Assert.That(battlefieldObject, Is.Not.Null, "the battlefield was built");

            Vector3 headBefore = LaunchContext.SpatialInput.Frame.Head.Position;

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
                string where = " at " + c.position + " yaw " + c.yaw + " x" + c.ratio;

                // 1. The head's pose in the room does not change with the battlefield's place: the physical head did not move.
                HeadPoseState head = LaunchContext.SpatialInput.Frame.Head;
                Assert.That(Vector3.Distance(head.Position, headBefore), Is.LessThan(1e-5f), "the head keeps its place" + where);
                Assert.That(Vector3.Distance(space.ToTracking(camera.transform.position), head.Position), Is.LessThan(1e-3f), "the camera's scene pose, brought to the room, is the head's" + where);
                Assert.That(Vector3.Distance(camera.transform.localPosition, _sim.HeadPosition), Is.LessThan(1e-3f), "the head object under the rig placement is where the simulator put it" + where);

                // 2. Markers stand on the pads and the gates, in the scene and as the eye sees them.
                for (int i = 0; i < SpatialTarget.PadCount; i++)
                {
                    var marker = FindDeep(LaunchContext.AppRoot != null ? LaunchContext.AppRoot : _rp, "PadMarker" + i);
                    var pad = FindDeep(battlefieldObject.transform, "Pad_" + i);
                    Assert.That(marker, Is.Not.Null, "marker " + i); Assert.That(pad, Is.Not.Null, "pad " + i);
                    Vector3 padTop = pad.position + Vector3.up * 0.12f;
                    Assert.That(Vector3.Distance(marker.position, padTop), Is.LessThan(2e-3f * space.Scale / _view.Controller.InitialScale), "marker " + i + " stands on its pad" + where);
                    Vector3 a = camera.WorldToScreenPoint(marker.position), b = camera.WorldToScreenPoint(padTop);
                    Assert.That(Vector2.Distance(new Vector2(a.x, a.y), new Vector2(b.x, b.y)), Is.LessThan(0.5f), "marker " + i + " is seen where its pad is" + where);
                }
                for (int n = 0; n < SpatialTarget.GateCount; n++)
                {
                    var marker = FindDeep(LaunchContext.AppRoot != null ? LaunchContext.AppRoot : _rp, "GateMarker" + n);
                    var gate = GameObject.Find("Gate_" + Battlefield.Nodes[n].name);
                    Assert.That(marker, Is.Not.Null, "gate marker " + n); Assert.That(gate, Is.Not.Null, "gate " + n);
                    Vector3 gateTop = gate.transform.position + Vector3.up * 1.2f;
                    Assert.That(Vector3.Distance(marker.position, gateTop), Is.LessThan(2e-3f * space.Scale / _view.Controller.InitialScale), "gate marker " + n + " stands on its gate" + where);
                }

                // 3. Scene and room are one transform apart, on real positions.
                Vector3 probe = new Vector3(0.3f, 1.2f, 0.4f);
                Assert.That(Vector3.Distance(space.ToTracking(space.ToScene(probe)), probe), Is.LessThan(1e-4f), "room → scene → room" + where);
                Assert.That(Vector3.Distance(space.ToScene(space.LocalToWorld(padLocal(2))), padLocal(2)), Is.LessThan(1e-4f), "the scene place of a pad's room position is the pad's own" + where);

                // 4. The panels keep a size in real metres: the cards are 9.9 cm apart.
                ArButton card0 = _ui.Button("Console", "card0"), card1 = _ui.Button("Console", "card1");
                Assert.That(_ui.Console.Visible, Is.True, "the console is shown once placed");
                Assert.That(Vector3.Distance(card0.Centre(_rp), card1.Centre(_rp)), Is.EqualTo(0.099f).Within(0.004f), "the cards' distance in the room" + where);

                // 5. What the eye sees of a pad is where the ray must go: the ray from the head through the pad's
                //    image hits that pad (the controller's own hit test), and no other. (That no panel is in the way
                //    is said of the placement as made — the other cases move the battlefield under the fixed tray.)
                for (int i = 0; i < SpatialTarget.PadCount; i += 3)
                {
                    Vector3 target = space.LocalToWorld(SpatialTarget.Pad(i));
                    yield return AimAt(target);
                    if (_ui.HoveredButton != null && !(c.yaw == 0f && c.ratio == 1f)) continue;   // a panel of the fixed tray stands before the moved battlefield
                    Assert.That(_view.Controller.Hover.HasValue && _view.Controller.Hover.Value.IsPad && _view.Controller.Hover.Value.Index == i, Is.True, "the ray hits pad " + i + where);
                    Assert.That(_view.UiTookTheRay, Is.False, "and no panel is in the way" + where + " (under the ray: " + (_ui.HoveredButton ?? "nothing") + " at " + _ui.UnderRayDistance.ToString("F2") + " m, the pad at " + _view.Controller.HoverDistance.ToString("F2") + " m)");
                }
            }
            space.Set(cases[0].position, Quaternion.identity, _view.Controller.InitialScale);
            yield return null; yield return null;
        }

        // ---- fixed: the Station, the head and the ray move nothing ----

        [UnityTest]
        public IEnumerator Static_TheStationTurnsAndTheHeadMoves_TheBattlefieldAndTheTrayDoNot()
        {
            BattlefieldSpace space = _view.Controller.Space;
            Vector3 position = space.Position; Quaternion rotation = space.Rotation; float scale = space.Scale;
            Vector3 trayAt = _ui.TrayPosition; Quaternion trayRot = _ui.TrayRotation; Vector3 trayScale = _ui.TrayScale;
            Vector3 ordersAt = _ui.Orders.Transform.localPosition;
            HeadPoseState head = LaunchContext.SpatialInput.Frame.Head;

            // The tray stands before the battlefield's near edge, within the reach of the eyes it was placed for.
            float widthAngle = 2f * Mathf.Atan2(0.45f, _view.Controller.AnchorDistance) * Mathf.Rad2Deg;
            Assert.That(widthAngle, Is.LessThanOrEqualTo(0.86f * 44f), "the battlefield's width in the field of view (" + widthAngle.ToString("0") + "°)");
            Assert.That(Vector3.Distance(trayAt, head.Position), Is.InRange(0.35f, 1.5f), "the tray is before the eyes (" + Vector3.Distance(trayAt, head.Position).ToString("0.00") + " m)");
            Assert.That(trayAt.y, Is.LessThan(head.Position.y), "below the line of sight");

            // The Station turned every way, the button down and up on the way.
            Vector3 origin = head.Position + Vector3.down * 0.3f;
            for (int i = 0; i < 36; i++)
            {
                float a = i * 0.7f, e = Mathf.Sin(i * 0.9f) * 1.1f;
                yield return AimDirection(origin, new Vector3(Mathf.Sin(a) * Mathf.Cos(e), Mathf.Sin(e), Mathf.Cos(a) * Mathf.Cos(e)));
                if (i % 2 == 0) _buf.SetPrimary(true); else _buf.SetPrimary(false);
            }
            _buf.SetPrimary(false);
            yield return null; yield return null;

            // The head walked a metre backwards, looked away and back.
            yield return HeadAt(head.Position + new Vector3(0f, 0f, -1f), 160f);
            yield return HeadAt(head.Position + new Vector3(0.6f, 0.1f, 0.3f), 40f);
            yield return HeadAt(head.Position, 0f);

            Assert.That(_view.Controller.State, Is.EqualTo(PlacementState.Placed));
            Assert.That(space.Position, Is.EqualTo(position), "the battlefield's place is the one it was placed at");
            Assert.That(Quaternion.Angle(space.Rotation, rotation), Is.LessThan(0.001f), "its turn too");
            Assert.That(space.Scale, Is.EqualTo(scale), "its scale too");
            Assert.That(_ui.TrayPosition, Is.EqualTo(trayAt), "the tray's place");
            Assert.That(Quaternion.Angle(_ui.TrayRotation, trayRot), Is.LessThan(0.001f), "the tray's turn");
            Assert.That(_ui.TrayScale, Is.EqualTo(trayScale), "the tray's scale");
            Assert.That(_ui.Orders.Transform.localPosition, Is.EqualTo(ordersAt), "the order beside it");
            Assert.That(_ui.Snapshot.Phase, Is.EqualTo(RunPhase.Prep), "a sweep of the ray with the button down and up on the way orders nothing");
        }

        // ---- the ray and the hits ----

        [UnityTest]
        public IEnumerator Static_TheRayEndsWhereTheHitsAre()
        {
            // The ray is made for the simulator as for a device — only a graphics device is asked, never "is this
            // simulated" — so in a batch run without one there is nothing drawn and the end is still computed; with
            // one, the line and the cursor exist.
            if (SpatialBattlefieldView.LinesDraw)
            {
                Assert.That(FindDeep(LaunchContext.AppRoot, "PointerRay"), Is.Not.Null, "the game's ray line exists (the simulator is not left without it)");
                Assert.That(FindDeep(LaunchContext.AppRoot, "PointerCursor"), Is.Not.Null, "and its cursor");
            }

            ArButton start = _ui.Button("Console", "start");
            yield return AimAt(start.Centre(_rp));
            Assert.That(_view.RayEndsOn, Is.EqualTo("button start"), "the ray ends on the button it hits");
            Assert.That(Vector3.Distance(_view.RayEnd, start.Centre(_rp)), Is.LessThan(0.02f), "at the button's surface, where the hit test put it");
            Assert.That(_ui.HoveredButton, Is.EqualTo("start"), "and the same ray hovers that button");

            yield return AimAt(PadWorld(1));
            Assert.That(_view.Controller.Hover.HasValue && _view.Controller.Hover.Value.Index == 1, Is.True, "the ray hits pad 2");
            Assert.That(_view.RayEndsOn, Is.EqualTo("pad 1"), "and ends on it");
            Assert.That(Vector3.Distance(_view.RayEnd, PadWorld(1)), Is.LessThan(0.08f), "at the pad");
            Assert.That(_view.RayLength, Is.EqualTo(_view.Controller.HoverDistance).Within(0.001f), "by the controller's own distance");

            // Air: a ray above everything ends after two metres and a half, and says so.
            HeadPoseState head = LaunchContext.SpatialInput.Frame.Head;
            yield return AimDirection(head.Position, Vector3.up);
            Assert.That(_view.RayEndsOn, Is.EqualTo("air"));
            Assert.That(_view.RayLength, Is.EqualTo(2.5f).Within(0.001f));

            // The pointer lost: no ray, and the tray says so; an old ray is not used to click.
            _buf.SetPointerTracked(false, TrackingState.Lost, Time.timeAsDouble);
            yield return null; yield return null;
            Assert.That(_ui.PointerLost, Is.True, "the interface knows the pointer is gone");
            Assert.That(_view.RayEndsOn, Is.EqualTo(""), "and the ray ends nowhere");
            Assert.That(_ui.HintText, Does.Contain("射线不可用"), "the hint says what to do");
            Assert.That(_ui.HoveredButton, Is.Null, "nothing is hovered by an old ray");
            _buf.SetPointerTracked(true, TrackingState.Tracking, Time.timeAsDouble);
            yield return AimAt(start.Centre(_rp));
            Assert.That(_ui.PointerLost, Is.False, "back: the ray is used again");
        }

        // ---- the interface's own rules ----

        [UnityTest]
        public IEnumerator Interface_AClickPressesOnce_APressCarriedOffIsNoClick_AndAPointerLostDuringAPressPressesNothing()
        {
            yield return Press("Console", "pause");
            Assert.That(_ui.Snapshot.Paused, Is.True, "a click on 暂停 pauses");

            ArButton resume = _ui.Button("Console", "pause");
            string pressed = null;
            System.Action<ArPanel, string> on = (p, n) => pressed = n;
            _ui.Pressed += on;
            yield return AimAt(resume.Centre(_rp));
            _buf.SetPrimary(true);
            yield return null; yield return null;
            yield return AimAt(resume.Centre(_rp) + new Vector3(0.5f, 0f, 0f));
            yield return Release();
            Assert.That(pressed, Is.Null, "a press carried off the button presses nothing");
            Assert.That(_ui.Snapshot.Paused, Is.True, "still paused");

            yield return AimAt(resume.Centre(_rp));
            _buf.SetPrimary(true);
            yield return null; yield return null;
            _buf.SetPointerTracked(false, TrackingState.Lost, Time.timeAsDouble);
            yield return null; yield return null;
            _buf.SetPrimary(false);
            float until = Time.realtimeSinceStartup + 0.5f;
            while (Time.realtimeSinceStartup < until) yield return null;
            Assert.That(pressed, Is.Null, "a pointer lost during a press presses nothing");
            _ui.Pressed -= on;

            string count = null;
            System.Action<ArPanel, string> once = (p, n) => count = (count ?? "") + n + ";";
            _ui.Pressed += once;
            yield return Press("Console", "pause");
            Assert.That(count, Is.EqualTo("pause;"), "once");
            _ui.Pressed -= once;
            Assert.That(_ui.Snapshot.Paused, Is.False, "and the game goes on");
        }

        [UnityTest]
        public IEnumerator Static_AGuardIsDeployedByClickAndByDrag_AndOnlyThePreviewMoved()
        {
            BattlefieldSpace space = _view.Controller.Space;
            Vector3 position = space.Position; Quaternion rotation = space.Rotation; float scale = space.Scale;
            Vector3 trayAt = _ui.TrayPosition; Quaternion trayRot = _ui.TrayRotation;
            int crystals = _ui.Snapshot.Crystals;
            int cost0 = _ui.Snapshot.Guards[0].Cost, cost1 = _ui.Snapshot.Guards[1].Cost;

            // Way A: click the card, click the pad.
            yield return Press("Console", "card0");
            Assert.That(_ui.ArmedCard, Is.EqualTo(0), "the card is chosen by a click");
            yield return Pick(true, 0, GuardsOnField(_ui.Snapshot));
            Assert.That(_ui.Snapshot.Slots[0].Occupied && _ui.Snapshot.Slots[0].GuardType == 0, Is.True, "a 震弩 stands on pad 1 after the click");
            Assert.That(_ui.Snapshot.Crystals, Is.EqualTo(crystals - cost0), "paid for by the rules");

            // An illegal drop — the same card on the pad that is now taken (while the crystals can still pay for
            // it, or the card would not be draggable at all): nothing is placed, nothing is spent.
            crystals = _ui.Snapshot.Crystals;
            yield return DragCard(0, PadWorld(0));
            Assert.That(_ui.DragVerdict, Is.EqualTo(2), "over a pad that is taken the drag says so");
            yield return Release();
            Assert.That(_ui.Snapshot.Crystals, Is.EqualTo(crystals), "nothing was spent");
            Assert.That(_ui.Snapshot.Slots[0].GuardType, Is.EqualTo(0), "and the guard there is the one that was");

            // Way B: hold the card, carry the ray to the pad, let go.
            yield return DragCard(1, PadWorld(4));
            Assert.That(_ui.DraggingCard, Is.True, "the drag is on");
            Assert.That(_ui.DragVerdict, Is.EqualTo(0), "over a pad the guard can stand on");
            Assert.That(space.Position, Is.EqualTo(position), "while the drag is on, the battlefield has not moved");
            Assert.That(_ui.TrayPosition, Is.EqualTo(trayAt), "nor the tray");
            yield return Release();
            Assert.That(_ui.DraggingCard, Is.False, "the drag is over");
            Assert.That(_ui.Snapshot.Slots[4].Occupied && _ui.Snapshot.Slots[4].GuardType == 1, Is.True, "a 贯甲弩 stands on pad 5 after the drag");
            Assert.That(_ui.Snapshot.Crystals, Is.EqualTo(crystals - cost1), "paid for by the rules");
            Assert.That(_ui.Drops, Is.EqualTo(2), "two drops reached a pad: one refused, one deployed");

            // Through all of it the battlefield and the tray are where they were placed.
            Assert.That(space.Position, Is.EqualTo(position), "the battlefield's place");
            Assert.That(Quaternion.Angle(space.Rotation, rotation), Is.LessThan(0.001f), "its turn");
            Assert.That(space.Scale, Is.EqualTo(scale), "its scale");
            Assert.That(_ui.TrayPosition, Is.EqualTo(trayAt), "the tray's place");
            Assert.That(Quaternion.Angle(_ui.TrayRotation, trayRot), Is.LessThan(0.001f), "the tray's turn");
        }

        [UnityTest]
        public IEnumerator Static_ALostPointerCancelsTheDrag_AndLostHeadTrackingPlacesNothingAgain()
        {
            BattlefieldSpace space = _view.Controller.Space;
            Vector3 position = space.Position;
            Vector3 trayAt = _ui.TrayPosition;
            int guards = GuardsOnField(_ui.Snapshot);

            // The pointer goes while a card is dragged: the drag is cancelled, nothing is deployed.
            yield return DragCard(0, PadWorld(0));
            Assert.That(_ui.DraggingCard, Is.True);
            _buf.SetPointerTracked(false, TrackingState.Lost, Time.timeAsDouble);
            yield return null; yield return null;
            _buf.SetPrimary(false);
            yield return null; yield return null;
            Assert.That(_ui.DraggingCard, Is.False, "the drag is cancelled");
            Assert.That(GuardsOnField(_ui.Snapshot), Is.EqualTo(guards), "nothing was deployed by the lost pointer's release");
            _buf.SetPointerTracked(true, TrackingState.Tracking, Time.timeAsDouble);

            // The head's tracking goes, with the button down on a pad: no click of it, the battlefield keeps its place,
            // and when the tracking is back the battlefield is not placed again and the tray has not moved.
            yield return AimAt(PadWorld(1));
            _buf.SetPrimary(true);
            yield return null; yield return null;
            _buf.SetHeadTracking(TrackingState.Lost);
            yield return null; yield return null;
            Assert.That(_view.Controller.State, Is.EqualTo(PlacementState.TrackingLost));
            HeadPoseState head = LaunchContext.SpatialInput.Frame.Head;
            _buf.SetHead(head.Position + new Vector3(0f, 0f, -1.5f), Quaternion.Euler(0f, 120f, 0f), Time.timeAsDouble);
            _buf.SetHeadTracking(TrackingState.Tracking);
            _buf.SetPrimary(false);
            float until = Time.realtimeSinceStartup + 3f;
            while (_view.Controller.State != PlacementState.Placed && Time.realtimeSinceStartup < until) yield return null;
            Assert.That(_view.Controller.State, Is.EqualTo(PlacementState.Placed), "back to placed, never to the waiting state");
            Assert.That(space.Position, Is.EqualTo(position), "the battlefield is where it was placed, though the head is elsewhere now");
            Assert.That(_ui.TrayPosition, Is.EqualTo(trayAt), "the tray too");
            Assert.That(_ui.ContextTarget.HasValue, Is.False, "and the press dropped by the loss opened no panel");
            _buf.SetHead(head.Position, head.Rotation, Time.timeAsDouble);
            yield return null; yield return null;
        }

        [UnityTest]
        public IEnumerator Interface_TheChineseOfThePanelsCanBeDrawn()
        {
            Assert.That(ArFont.Get(), Is.Not.Null, "the game has a font");
            Assert.That(ArFont.MissingGlyphs, Is.EqualTo(""), "every character of the game's sources has a glyph");
            string[] texts = { "开始潮汐", "暂停", "继续", "重新开始", "震弩", "贯甲弩", "掌霜仪", "界核屹立 · 胜利", "界核失守",
                "裂隙联结", "跳过强化", "再玩一次", "收起", "解锁塔位", "塔位", "晶石", "裂隙",
                "决战 · 断界将", "群攻 · 射程 5.5", "破甲", "减速 35%", "▶ 左门·入 → 左门·出", "按住卡片拖到塔位上松开", "松开部署", "把它带到塔位上松开",
                "控制器射线不可用 · 晃动一下 Station Pro 或按任意键", "头部追踪丢失 · 稍等片刻" };
            foreach (string text in texts) Assert.That(ArFont.Has(text), Is.True, "the font can draw: " + text);
            Assert.That(_ui.Button("Console", "start").Show, Is.True, "开始潮汐 is offered before the first wave");
            Assert.That(_ui.Button("Console", "start").GameObject.GetComponentInChildren<TMPro.TMP_Text>(true).font, Is.SameAs(ArFont.Get()), "the button's text is drawn with the game's font");
            Assert.That(_ui.Button("Orders", "restart").Show, Is.True, "the one order beside the tray is offered");
            foreach (string gone in new[] { "move", "zoomIn", "zoomOut", "rotLeft", "rotRight", "placeAgain", "placeReset", "placeConfirm" })
                Assert.That(_ui.Button("Orders", gone), Is.Null, "the order " + gone + " is not in the game any more");
            yield return null;
        }

        // ---- a whole battle by one controller ----

        static int GuardsOnField(ArSnapshot s)
        {
            int n = 0;
            foreach (var slot in s.Slots) if (slot.Occupied) n++;
            return n;
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator Interface_AWholeBattleIsPlayedByOneController_ThroughTheBoss_AndStartedAgain()
        {
            // Twice the PC's pace: the rules then take steps of about 0.03 s, as the PC game does on a slow frame, and the
            // battle with the clicks' own delays on top stays inside five minutes.
            Time.timeScale = 2f;
            Assert.That(_ui.Console.Visible, Is.True, "the console is shown once the battlefield is placed");
            Assert.That(_ui.Snapshot.Phase, Is.EqualTo(RunPhase.Prep), "the battle waits in preparation");
            Assert.That(_ui.Snapshot.Wave, Is.EqualTo(0));

            // Two guards: one by the pad's panel (a pad is clicked, the panel by it offers the guards, a name is
            // clicked), one by the drag of a card.
            yield return Pick(true, 0);
            Assert.That(_ui.Context.Visible, Is.True, "the picked pad has its panel");
            yield return Press("Context", "deploy0");
            Assert.That(_ui.Snapshot.Slots[0].Occupied && _ui.Snapshot.Slots[0].GuardType == 0, Is.True, "a 震弩 stands on pad 1");
            Assert.That(_ui.Snapshot.Crystals, Is.EqualTo(50), "and was paid for by the rules");
            yield return DragCard(1, PadWorld(4));
            yield return Release();
            Assert.That(_ui.Snapshot.Slots[4].Occupied && _ui.Snapshot.Slots[4].GuardType == 1, Is.True, "a 贯甲弩 stands on pad 5 after the drag");
            Assert.That(_ui.Snapshot.Crystals, Is.EqualTo(0), "90 - 40 - 50");

            // Pause and go on.
            yield return Press("Console", "pause");
            Assert.That(_ui.Snapshot.Paused, Is.True);
            yield return Press("Console", "pause");
            Assert.That(_ui.Snapshot.Paused, Is.False);

            // The rest of the battle the way the PC game's own scripted player plays it, by the pointer: bolts on the
            // empty pads while they can be paid for (a card clicked, then a click on the pad: one click sets the guard),
            // the link that player would open, the middle card — until 断界将 has come and the battle is decided.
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
                        yield return Pick(true, slot, before);   // with a card chosen, the click sets the guard: no panel
                        Assert.That(GuardsOnField(_ui.Snapshot), Is.EqualTo(before + 1), "a click on the pad set the chosen guard there (" + info + ")");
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
            Debug.Log("[ARTEST] the battle by one controller: " + result.Result + " (" + result.ResultText + ") core " + result.CoreHp + "/" + result.CoreMaxHp +
                ", kills " + result.Kills + ", redirects " + result.Redirects + ", guards lost " + result.GuardsLost + ", guards set by a chosen card " + guardsSetByCard +
                ", waves " + wavesSeen + ", boss pending seen " + bossPendingSeen + ", boss fought " + bossFought + ", rift active seen " + riftWasActive + " | " + info);
            Assert.That(bossPendingSeen, Is.True, "the battle reached the preparation before 断界将: " + info);
            Assert.That(bossFought, Is.True, "断界将 came onto the field: " + info);
            Assert.That(result.Finished, Is.True, "the battle was decided after the Boss: " + info);
            Assert.That(result.Wave, Is.EqualTo(result.WaveCount), "it was decided in the last wave, the Boss's: " + info);
            Assert.That(result.Result == RunResult.Victory || result.Result == RunResult.Defeat, Is.True, "the result is one of the two: " + result.Result);
            Assert.That(guardsSetByCard, Is.GreaterThanOrEqualTo(2), "guards were set by a chosen card and a click on the pad");
            Assert.That(cardTaken, Is.True, "a card between waves was taken by the pointer");
            Assert.That(riftOpened && result.Redirects > 0, Is.True, "rifts were opened by the pointer and enemies went through them");
            Assert.That(result.Kills, Is.GreaterThan(0));

            // The result is on show, and a click on 再玩一次 starts a new battle through the rules — on the same
            // battlefield, in the same place.
            Assert.That(_ui.Modal.Visible, Is.True, "the result is on show");
            Vector3 trayAt = _ui.TrayPosition;
            yield return Press("Modal", "again");
            ArSnapshot fresh = _ui.Snapshot;
            Assert.That(fresh.Phase == RunPhase.Prep && fresh.Wave == 0 && fresh.Crystals == 90 && GuardsOnField(fresh) == 0, Is.True, "a new battle begins with what a battle begins with");
            Assert.That(_ui.ArmedCard, Is.EqualTo(-1), "and no card chosen");
            Assert.That(_ui.TrayPosition, Is.EqualTo(trayAt), "the tray has not moved");
        }
    }
}
