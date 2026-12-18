// The spatial game without a device, played through the production path in the Editor (AR02, AR03; the pointer since
// AR03-H2, the fixed battlefield and the game's own ray since AR03-H3, 2026-12-01; the head-following HUD and tray
// since AR03-H4, 2026-12-02): the simulator's mouse pointer writes the same ISpatialInputSource the Station Pro's
// controller writes on a device, and the test moves that pointer itself — the simulator's own driver stands back.
// These say how the code behaves, not what a Rokid AR Studio does; a device says that (the device's log, and the
// user's hands).
//
// What the tests hold (2026-12-02): THE BATTLEFIELD IS FIXED (placed once; nothing the Station, the head or the ray
// does moves it — the Static_ tests, unchanged in strength since AR03-H3); THE HUD AND THE TRAY FOLLOW THE HEAD'S
// POSITION AND TURN, and only they (the Follow_ tests); no tray stands before the battlefield (lines of sight from
// the eyes to the field's ground do not pass through a panel); one ray has one target (the Hit_ test); nothing is
// ordered by a release after a cancel, a loss or a modal (the Cancel_ test and the battle); and a whole battle is
// played by one controller through the Boss and begun again from the pause menu.
//
// What is seen is judged by the device's field of view (25.8° up and down, 44° across: SpatialConfig), never by the
// simulator's wide one.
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
            Assert.That(_ui.Placed, Is.True, "and the HUD and the tray are laid out with it");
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
            Vector3 o = origin ?? EyeLevel();
            Quaternion look = Quaternion.LookRotation((pointInRoom - o).normalized);
            _buf.SetPointerTracked(true, TrackingState.Tracking, Time.timeAsDouble);
            _buf.SetRay(new Pose(o, look), true, Time.timeAsDouble);
            yield return null;
            yield return null;
        }

        /// <summary>Where the test's ray starts by default: just under the eyes.</summary>
        Vector3 EyeLevel() => LaunchContext.SpatialInput.Frame.Head.Position + new Vector3(0.0f, -0.06f, 0.02f);

        IEnumerator AimDirection(Vector3 origin, Vector3 direction)
        {
            _buf.SetPointerTracked(true, TrackingState.Tracking, Time.timeAsDouble);
            _buf.SetRay(new Pose(origin, Quaternion.LookRotation(direction.normalized)), true, Time.timeAsDouble);
            yield return null;
            yield return null;
        }

        /// <summary>The head somewhere else (a positive pitch tips it down).</summary>
        IEnumerator HeadAt(Vector3 position, float yaw, float pitch = 0f)
        {
            _buf.SetHead(position, Quaternion.Euler(pitch, yaw, 0f), Time.timeAsDouble);
            yield return null;
            yield return null;
        }

        /// <summary>Waits until the HUD and the tray have come to where the head has them (or three seconds have passed).</summary>
        IEnumerator Settle()
        {
            float until = Time.realtimeSinceStartup + 3f;
            while (Time.realtimeSinceStartup < until && (_ui.HudFollow.Moving || _ui.TrayFollow.Moving)) yield return null;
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

        IEnumerator Release()
        {
            _buf.SetPrimary(false);
            yield return null;
            yield return null;
        }

        /// <summary>Clicks on a button of a panel until the interface presses it.</summary>
        IEnumerator Press(string panel, string name, Vector3? origin = null)
        {
            ArButton b = _ui.Button(panel, name);
            Assert.That(b, Is.Not.Null, name + " exists");
            Assert.That(b.Show, Is.True, name + " is shown (" + panel + " visible " + _ui.Panel(panel).Visible + ")");
            Assert.That(b.Enabled, Is.True, name + " can be pressed");
            yield return AimAt(b.Centre(_rp), origin);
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
            if (isPad && guardsBefore < 0) Assert.That(ContextPad, Is.EqualTo(index), "pad " + index + " was picked by the click");
            else if (isPad) Assert.That(GuardsOnField(_ui.Snapshot), Is.GreaterThan(guardsBefore), "the click on pad " + index + " set the chosen guard there");
            else Assert.That(_ui.RiftForced, Is.True, "gate " + index + " was picked by the click");
        }

        /// <summary>Presses a guard card, carries the ray to a point of the room (the drag), and holds it there.</summary>
        IEnumerator DragCard(int card, Vector3 to, Vector3? origin = null)
        {
            ArButton b = _ui.Button("Console", "card" + card);
            yield return AimAt(b.Centre(_rp), origin);
            _buf.SetPrimary(true);
            yield return null;
            yield return null;
            Assert.That(_ui.DraggingCard, Is.False, "a press on the card alone is not a drag yet");
            Assert.That(_ui.TrayLocked, Is.True, "the tray stands still while the button is down on it");
            yield return AimAt(to, origin);
            float until = Time.realtimeSinceStartup + 2f;
            while (!_ui.DraggingCard && Time.realtimeSinceStartup < until) yield return null;
            Assert.That(_ui.DraggingCard, Is.True, "the card pressed and carried off is dragged");
            Assert.That(_ui.TrayLocked, Is.True, "the tray stands still while a card is dragged");
            yield return null;
            yield return null;
        }

        Vector3 PadWorld(int i) => _view.Controller.Space.LocalToWorld(SpatialTarget.Pad(i));

        /// <summary>A point of the scene as a point of the room (the space the head and the ray are in).</summary>
        Vector3 ToRoom(Vector3 world) => _rp.InverseTransformPoint(world);

        /// <summary>A point of the room as the head sees it: its bearing from the head's turn (positive: to the right) and its elevation, in degrees.</summary>
        static void Angles(HeadPoseState head, Vector3 pointInRoom, out float bearing, out float elevation)
        {
            Vector3 d = pointInRoom - head.Position;
            Vector3 f = ArFollower.Flat(head), right = new Vector3(f.z, 0f, -f.x);
            float along = Vector3.Dot(d, f), side = Vector3.Dot(d, right);
            bearing = Mathf.Atan2(side, along) * Mathf.Rad2Deg;
            elevation = Mathf.Atan2(d.y, new Vector2(along, side).magnitude) * Mathf.Rad2Deg;
        }

        /// <summary>Points over the face of a panel (a grid of 7 by 5), in the room.</summary>
        static IEnumerable<Vector3> Face(ArPanel panel, Transform root)
        {
            RectTransform rt = panel.Transform as RectTransform;
            Vector2 size = rt.rect.size;
            for (int i = 0; i <= 6; i++)
                for (int j = 0; j <= 4; j++)
                    yield return root.InverseTransformPoint(rt.TransformPoint(new Vector3((i / 6f - 0.5f) * size.x, (j / 4f - 0.5f) * size.y, 0f)));
        }

        /// <summary>
        /// The battlefield as the eyes can be kept from it: for everything the game draws of it — every renderer that is
        /// on under the "World" object, the ring over the core included (it reaches higher than any guess in centimetres:
        /// the first renders through the device's field of view, 2026-12-02) — its box in the room, cut to the field's
        /// own ground: the lanes with the ground's margin around them (the extent the placement is made by), from the
        /// plane up. The island's front, outside that ground, is scenery: the tray may lie over it as a board before a
        /// table's edge, but nothing that stands on the field's ground may be hidden.
        /// </summary>
        List<Bounds> FieldVolumes(List<string> names = null)
        {
            var world = GameObject.Find("World");
            Assert.That(world, Is.Not.Null, "the battlefield was built");
            BattlefieldSpace space = _view.Controller.Space;
            Bounds local = BattlefieldSpace.LocalBounds;
            Vector3 cornerA = space.LocalToWorld(new Vector3(local.min.x, 0f, local.min.z)), cornerB = space.LocalToWorld(new Vector3(local.max.x, 0f, local.max.z));
            Vector3 groundMin = Vector3.Min(cornerA, cornerB), groundMax = Vector3.Max(cornerA, cornerB);
            // The ground as the placement is made by, exactly: in front of its near edge lies the island's front
            // plaza, scenery the tray may lie over as a board before a table's edge; behind its far edge nothing
            // stands. Up to sixty centimetres above the plane.
            groundMin.y = _view.Controller.AnchorPosition.y;
            groundMax.y = groundMin.y + 0.6f;
            var boxes = new List<Bounds>();
            float head0z = LaunchContext.SpatialInput.Frame.Head.Position.z;
            foreach (var renderer in world.GetComponentsInChildren<Renderer>())
            {
                if (!renderer.enabled || !renderer.gameObject.activeInHierarchy || renderer is ParticleSystemRenderer) continue;
                Bounds b = renderer.bounds;
                Bounds room = default;
                bool first = true;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 corner = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
                    Vector3 p = _view.Controller.Space.ToTracking(corner);   // what is drawn is in the scene; the eyes are in the room
                    if (first) { room = new Bounds(p, Vector3.zero); first = false; } else room.Encapsulate(p);
                }
                Vector3 min = Vector3.Max(room.min, groundMin), max = Vector3.Min(room.max, groundMax);
                if (min.x <= max.x && min.y <= max.y && min.z <= max.z)
                {
                    boxes.Add(new Bounds((min + max) * 0.5f, max - min));
                    if (names != null) names.Add(renderer.gameObject.name + " z " + (min.z - head0z).ToString("0.00") + "…" + (max.z - head0z).ToString("0.00") + " m, top " + ((max.y - _view.Controller.AnchorPosition.y) * 100f).ToString("0") + " cm; ");
                }
            }
            Assert.That(boxes.Count, Is.GreaterThan(0), "something of the battlefield is drawn on its ground");
            return boxes;
        }

        /// <summary>True when a line from the eyes through the point goes on to meet something of the battlefield: the point hides a piece of it.</summary>
        static bool BeforeTheField(Vector3 point, HeadPoseState head, List<Bounds> field)
        {
            Vector3 d = point - head.Position;
            var ray = new Ray(head.Position, d.normalized);
            foreach (Bounds box in field)
            {
                float dist;
                if (box.IntersectRay(ray, out dist) && dist > d.magnitude + 0.004f) return true;
            }
            return false;
        }

        /// <summary>How many of a panel's points stand before the battlefield along a line from the eyes (such a point hides a piece of the field).</summary>
        int PointsBeforeTheField(ArPanel panel, HeadPoseState head)
        {
            List<Bounds> field = FieldVolumes();
            int n = 0;
            foreach (Vector3 p in Face(panel, _rp)) if (BeforeTheField(p, head, field)) n++;
            return n;
        }

        /// <summary>For the record in the log: what stands highest of the battlefield's renderers, in centimetres above its plane.</summary>
        string Tallest()
        {
            var world = GameObject.Find("World");
            var rows = new List<(string name, float top, float tall)>();
            foreach (var renderer in world.GetComponentsInChildren<Renderer>())
            {
                if (!renderer.enabled || !renderer.gameObject.activeInHierarchy || renderer is ParticleSystemRenderer) continue;
                Bounds b = renderer.bounds;
                float top = float.NegativeInfinity, bottom = float.PositiveInfinity;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 corner = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
                    float y = _view.Controller.Space.ToTracking(corner).y;
                    if (y > top) top = y;
                    if (y < bottom) bottom = y;
                }
                rows.Add((renderer.gameObject.name + " (" + renderer.GetType().Name + ")", top, top - bottom));
            }
            rows.Sort((x, y) => y.top.CompareTo(x.top));
            var text = new System.Text.StringBuilder();
            for (int i = 0; i < rows.Count && i < 8; i++) text.Append(rows[i].name).Append(" top ").Append(((rows[i].top - _view.Controller.AnchorPosition.y) * 100f).ToString("0")).Append(" cm, ").Append((rows[i].tall * 100f).ToString("0")).Append(" cm tall; ");
            return text.ToString();
        }

        /// <summary>The lowest and the highest elevation of a panel's points as the head sees them (degrees).</summary>
        void Elevations(ArPanel panel, HeadPoseState head, out float lowest, out float highest)
        {
            lowest = float.PositiveInfinity; highest = float.NegativeInfinity;
            foreach (Vector3 p in Face(panel, _rp))
            {
                Angles(head, p, out float bearing, out float elevation);
                if (elevation < lowest) lowest = elevation;
                if (elevation > highest) highest = elevation;
            }
        }

        void Bearings(ArPanel panel, HeadPoseState head, out float leftmost, out float rightmost)
        {
            leftmost = float.PositiveInfinity; rightmost = float.NegativeInfinity;
            foreach (Vector3 p in Face(panel, _rp))
            {
                Angles(head, p, out float bearing, out float elevation);
                if (bearing < leftmost) leftmost = bearing;
                if (bearing > rightmost) rightmost = bearing;
            }
        }

        Vector3 Centre(ArPanel panel) => _rp.InverseTransformPoint(panel.Transform.position);

        float TrayElevationOf(HeadPoseState head)
        {
            Angles(head, Centre(_ui.Console), out float bearing, out float elevation);
            return elevation;
        }

        /// <summary>The pad whose panel is open (-1: none).</summary>
        int ContextPad => _ui.ContextTarget.HasValue && _ui.ContextTarget.Value.IsPad ? _ui.ContextTarget.Value.Index : -1;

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
                //    is said of the placement as made — the other cases move the battlefield under the tray's place.)
                for (int i = 0; i < SpatialTarget.PadCount; i += 3)
                {
                    Vector3 target = space.LocalToWorld(SpatialTarget.Pad(i));
                    yield return AimAt(target);
                    if (_ui.HoveredButton != null && !(c.yaw == 0f && c.ratio == 1f)) continue;   // the tray's place stands before the moved battlefield
                    Assert.That(_view.Controller.Hover.HasValue && _view.Controller.Hover.Value.IsPad && _view.Controller.Hover.Value.Index == i, Is.True, "the ray hits pad " + i + where);
                    Assert.That(_view.UiTookTheRay, Is.False, "and no panel is in the way" + where + " (under the ray: " + (_ui.HoveredButton ?? "nothing") + " at " + _ui.UnderRayDistance.ToString("F2") + " m, the pad at " + _view.Controller.HoverDistance.ToString("F2") + " m)");
                }
            }
            space.Set(cases[0].position, Quaternion.identity, _view.Controller.InitialScale);
            yield return null; yield return null;
        }

        // ---- fixed: the battlefield is placed once and nothing moves it ----

        [UnityTest]
        public IEnumerator Static_TheStationTurnsAndTheHeadMoves_TheBattlefieldDoesNot()
        {
            BattlefieldSpace space = _view.Controller.Space;
            Vector3 position = space.Position; Quaternion rotation = space.Rotation; float scale = space.Scale;
            HeadPoseState head = LaunchContext.SpatialInput.Frame.Head;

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
            yield return Settle();

            Assert.That(_view.Controller.State, Is.EqualTo(PlacementState.Placed));
            Assert.That(space.Position, Is.EqualTo(position), "the battlefield's place is the one it was placed at");
            Assert.That(Quaternion.Angle(space.Rotation, rotation), Is.LessThan(0.001f), "its turn too");
            Assert.That(space.Scale, Is.EqualTo(scale), "its scale too");
            Assert.That(_ui.Snapshot.Phase, Is.EqualTo(RunPhase.Prep), "a sweep of the ray with the button down and up on the way orders nothing");
        }

        // ---- the layout: the HUD above, the tray before the field, nothing before the field ----

        [UnityTest]
        public IEnumerator Layout_AtTheOpening_OnlyTheHudAndTheTrayAreUp_AndNeitherStandsBeforeTheBattlefield()
        {
            HeadPoseState head = LaunchContext.SpatialInput.Frame.Head;
            var config = new SpatialConfig();

            // Only two panels are up: the HUD and the tray. The pad's panel, the rift panel, the cards and the pause
            // menu come when they are called for; the order panel is gone from the game.
            var up = new List<string>();
            foreach (Transform t in _rp) if (t.name.StartsWith("ArPanel ") && t.gameObject.activeSelf) up.Add(t.name.Substring("ArPanel ".Length));
            Assert.That(up, Is.EquivalentTo(new[] { "Hud", "Console" }), "the panels up at the opening");
            Assert.That(_ui.Panel("Orders"), Is.Null, "the order panel is gone: 重新开始 lives in the pause menu");
            Assert.That(_ui.Button("PauseMenu", "restart"), Is.Not.Null, "and asks to be confirmed there");
            Assert.That(_ui.Button("Console", "pause"), Is.Not.Null, "the tray has 暂停");

            // Neither stands before the battlefield: no line from the eyes to a piece of the field's ground passes
            // through a point of either panel.
            Debug.Log("[ARTEST] highest drawn: " + Tallest());
            List<string> drawn = new List<string>();
            FieldVolumes(drawn);
            Debug.Log("[ARTEST] on the field's ground: " + string.Join("", drawn));
            Assert.That(PointsBeforeTheField(_ui.Hud, head), Is.Zero, "the HUD stands above the field, not before it");
            List<Bounds> field = FieldVolumes();
            Bounds highest = field[0];
            foreach (Bounds box in field) if (box.max.y > highest.max.y) highest = box;
            Vector3 top = new Vector3(highest.center.x, highest.max.y, highest.center.z);
            Angles(head, top, out float topBearing, out float fieldTop);
            Angles(head, Centre(_ui.Hud), out float hudBearing0, out float hudCentre);
            Debug.Log("[ARTEST] the opening: the field reaches " + fieldTop.ToString("0.0") + "° above the horizontal through the eyes (its highest part " + highest.size.y.ToString("0.00") + " m tall in the room), the HUD hangs at " + hudCentre.ToString("0.0") + "°; the tray's centre " +
                      (TrayElevationOf(head)).ToString("0.0") + "°; the near edge of the ground " + _ui.NearEdge(head).ToString("0.00") + " m away; highest drawn: " + Tallest());
            Assert.That(PointsBeforeTheField(_ui.Console, head), Is.Zero, "the tray stands before the field's near edge, not before the field");

            // Both are seen in the device's field of view (25.8° up and down, 44° across), not the simulator's: the HUD
            // with the head upright, the tray with the head tipped ten degrees down — and the tray is not over the top
            // of the view when the head is upright.
            float halfUp = config.DeviceVerticalFovDegrees * 0.5f, halfAcross = config.DeviceHorizontalFovDegrees * 0.5f;
            Elevations(_ui.Hud, head, out float hudLow, out float hudHigh);
            Assert.That(hudLow, Is.GreaterThan(5.5f), "the HUD hangs above the line of sight, clear of the ring over the core (" + hudLow.ToString("0.0") + "°)");
            Assert.That(hudHigh, Is.LessThan(halfUp), "and its top is inside the view with the head upright (" + hudHigh.ToString("0.0") + "°)");
            Assert.That(hudLow - fieldTop, Is.GreaterThan(1.5f), "the HUD's lower edge is clear of the tallest thing on the field (" + (hudLow - fieldTop).ToString("0.0") + "°)");
            Bearings(_ui.Hud, head, out float hudLeft, out float hudRight);
            Assert.That(hudLeft > -halfAcross && hudRight < halfAcross, Is.True, "the HUD is inside the view across (" + hudLeft.ToString("0") + "° … " + hudRight.ToString("0") + "°)");
            Elevations(_ui.Console, head, out float trayLow, out float trayHigh);
            Assert.That(trayHigh, Is.LessThan(-halfUp), "with the head upright the tray is under the bottom of the view: it is below what is seen of the field (" + trayHigh.ToString("0.0") + "°)");
            Assert.That(trayLow + 10f, Is.GreaterThan(-halfUp), "with the head tipped ten degrees down the whole tray is in view (" + trayLow.ToString("0.0") + "°)");
            Bearings(_ui.Console, head, out float trayLeft, out float trayRight);
            Assert.That(trayLeft > -halfAcross && trayRight < halfAcross, Is.True, "the tray is inside the view across (" + trayLeft.ToString("0") + "° … " + trayRight.ToString("0") + "°)");

            // Where the line before the eyes meets the field's ground, the tray is a little before it.
            float near = _ui.NearEdge(head);
            Assert.That(near, Is.InRange(1.1f, 1.6f), "the ground's near edge before the eyes (" + near.ToString("0.00") + " m)");
            Vector3 trayCentre = Centre(_ui.Console);
            Assert.That(Vector2.Distance(new Vector2(trayCentre.x, trayCentre.z), new Vector2(head.Position.x, head.Position.z)), Is.EqualTo(near * (1f - config.TrayGapShare)).Within(0.02f), "the tray is TrayGapShare of the way back from the near edge");
            // The tray's top edge is under the line from the eyes to the near edge, with room to spare.
            Elevations(_ui.Console, head, out float trayLow0, out float trayHigh0);
            Assert.That(-trayHigh0 - Mathf.Rad2Deg * Mathf.Atan2(SpatialConfig.PlacementPlane, near), Is.GreaterThan(0.8f), "the tray's top edge is clear of the line to the near edge (" + trayHigh0.ToString("0.0") + "° against " + (-Mathf.Rad2Deg * Mathf.Atan2(SpatialConfig.PlacementPlane, near)).ToString("0.0") + "°)");
            Assert.That(Centre(_ui.Console).y - _view.Controller.AnchorPosition.y, Is.EqualTo(config.TrayRise).Within(0.001f), "on the plane the field stands on");

            // The words of the HUD are the battle's.
            ArSnapshot s = _ui.Snapshot;
            Assert.That(_ui.HudWave, Is.EqualTo("第 1 / " + s.WaveCount + " 潮 · 整备"));
            Assert.That(_ui.HudCore, Is.EqualTo("界核 " + s.CoreHp + " / " + s.CoreMaxHp));
            Assert.That(_ui.HudCrystals, Is.EqualTo("晶石 " + s.Crystals));
            Assert.That(_ui.HudRift, Is.EqualTo("裂隙能量 " + s.RiftEnergy + " / " + s.RiftEnergyMax));
            Assert.That(_ui.HudCoreFill, Is.EqualTo(1f).Within(0.001f));
            Assert.That(_ui.Button("Hud", "anything"), Is.Null, "the HUD has no button: it takes no ray");
            yield return null;
        }

        [UnityTest]
        public IEnumerator Follow_ThePlayerWalksRoundTheBattlefield_TheHudAndTheTrayComeBeforeTheEyes_AndNeverBeforeTheField()
        {
            BattlefieldSpace space = _view.Controller.Space;
            Vector3 position = space.Position; Quaternion rotation = space.Rotation; float scale = space.Scale;
            HeadPoseState home = LaunchContext.SpatialInput.Frame.Head;
            Vector3 trayHome = _ui.TrayPosition, hudHome = ToRoom(_ui.Hud.Transform.position);
            var config = new SpatialConfig();

            // To the right, to the left, behind the field, a corner: wherever the player stands and turns, the HUD is
            // over the top of the view and the tray under the bottom, and neither hides a piece of the field.
            var places = new List<(Vector3 at, float turn)>
            {
                (home.Position + new Vector3(0.9f, 0f, 0.2f), 25f),
                (home.Position + new Vector3(-0.8f, 0.05f, 0.3f), -30f),
                (home.Position + new Vector3(0f, 0f, 3.5f), 180f),
                (home.Position + new Vector3(1.3f, 0f, 2.0f), 125f),
                (home.Position + new Vector3(0f, 0f, -1.2f), 0f),
            };
            foreach (var place in places)
            {
                yield return HeadAt(place.at, place.turn);
                yield return Settle();
                HeadPoseState head = LaunchContext.SpatialInput.Frame.Head;
                string where = " from " + place.at.ToString("0.0") + " turned " + place.turn;
                Angles(head, Centre(_ui.Hud), out float hudBearing, out float hudElevation);
                Angles(head, Centre(_ui.Console), out float trayBearing, out float trayElevation);
                Assert.That(Mathf.Abs(hudBearing), Is.LessThan(3f), "the HUD is before the eyes" + where);
                Assert.That(Mathf.Abs(trayBearing), Is.LessThan(3f), "the tray is before the eyes" + where);
                Assert.That(hudElevation, Is.InRange(6f, 11f), "the HUD over the top of the view" + where + " (" + hudElevation.ToString("0.0") + "°)");
                Assert.That(trayElevation, Is.InRange(-26f, -13f), "the tray under the bottom of the view" + where + " (" + trayElevation.ToString("0.0") + "°)");
                Assert.That(PointsBeforeTheField(_ui.Hud, head), Is.Zero, "the HUD hides nothing of the field" + where);
                Assert.That(PointsBeforeTheField(_ui.Console, head), Is.Zero, "the tray hides nothing of the field" + where);
            }

            // The battlefield never moved.
            Assert.That(space.Position, Is.EqualTo(position), "the battlefield's place");
            Assert.That(Quaternion.Angle(space.Rotation, rotation), Is.LessThan(0.001f), "its turn");
            Assert.That(space.Scale, Is.EqualTo(scale), "its scale");

            // Standing close — two thirds of a metre before the field's near edge: the tray comes down onto the plane
            // between the player and the field (it is looked down at steeply, as a board on a table is), and still hides
            // nothing of the field.
            yield return HeadAt(home.Position + new Vector3(0f, 0f, 0.7f), 0f);
            yield return Settle();
            HeadPoseState close = LaunchContext.SpatialInput.Frame.Head;
            Assert.That(_ui.NearEdge(close), Is.InRange(0.55f, 0.75f), "the field's near edge is two thirds of a metre away (" + _ui.NearEdge(close).ToString("0.00") + " m)");
            Assert.That(Centre(_ui.Console).y - _view.Controller.AnchorPosition.y, Is.EqualTo(config.TrayRise).Within(0.001f), "the tray is on the plane");
            Angles(close, Centre(_ui.Console), out float closeBearing, out float closeElevation);
            Assert.That(Mathf.Abs(closeBearing), Is.LessThan(3f), "the tray is before the eyes");
            Assert.That(closeElevation, Is.InRange(-55f, -25f), "and is looked down at (" + closeElevation.ToString("0") + "°)");
            Assert.That(PointsBeforeTheField(_ui.Console, close), Is.Zero, "the tray hides nothing of the field from close by");
            Assert.That(PointsBeforeTheField(_ui.Hud, close), Is.Zero, "nor the HUD");

            // Home again: both are where they were.
            yield return HeadAt(home.Position, 0f);
            yield return Settle();
            Assert.That(Vector3.Distance(_ui.TrayPosition, trayHome), Is.LessThan(0.005f), "the tray is back where it was");
            Assert.That(Vector3.Distance(ToRoom(_ui.Hud.Transform.position), hudHome), Is.LessThan(0.005f), "the HUD too");
            Assert.That(space.Position, Is.EqualTo(position), "the battlefield's place to the end");
            Assert.That(Quaternion.Angle(space.Rotation, rotation), Is.LessThan(0.001f), "its turn to the end");
        }

        [UnityTest]
        public IEnumerator Follow_TheControllerTurns_NothingOfTheInterfaceMoves_AndTheHeadMoves_OnlyTheHudAndTheTrayDo()
        {
            BattlefieldSpace space = _view.Controller.Space;
            Vector3 position = space.Position; Quaternion rotation = space.Rotation; float scale = space.Scale;
            Vector3 hudAt = ToRoom(_ui.Hud.Transform.position); Quaternion hudRot = _ui.Hud.Transform.localRotation;
            Vector3 trayAt = _ui.TrayPosition; Quaternion trayRot = _ui.TrayRotation;
            HeadPoseState home = LaunchContext.SpatialInput.Frame.Head;

            // 1. The controller turned every way, the button down and up on the way: the HUD and the tray keep their
            //    place and their turn (nothing of the controller moves the interface), as does the battlefield.
            Vector3 origin = home.Position + Vector3.down * 0.3f;
            for (int i = 0; i < 48; i++)
            {
                float a = i * 0.5f, e = Mathf.Sin(i * 0.8f) * 1.2f;
                yield return AimDirection(origin, new Vector3(Mathf.Sin(a) * Mathf.Cos(e), Mathf.Sin(e), Mathf.Cos(a) * Mathf.Cos(e)));
                if (i % 2 == 0) _buf.SetPrimary(true); else _buf.SetPrimary(false);
            }
            _buf.SetPrimary(false);
            yield return null; yield return null; yield return Settle();
            string kept = " after the controller turned";
            Assert.That(Vector3.Distance(ToRoom(_ui.Hud.Transform.position), hudAt), Is.LessThan(1e-5f), "the HUD's place" + kept);
            Assert.That(Quaternion.Angle(_ui.Hud.Transform.localRotation, hudRot), Is.LessThan(0.01f), "the HUD's turn" + kept);
            Assert.That(Vector3.Distance(_ui.TrayPosition, trayAt), Is.LessThan(1e-5f), "the tray's place" + kept);
            Assert.That(Quaternion.Angle(_ui.TrayRotation, trayRot), Is.LessThan(0.01f), "the tray's turn" + kept);
            Assert.That(space.Position, Is.EqualTo(position), "the battlefield's place" + kept);

            // 2. A small shake of the head — a couple of centimetres, a couple of degrees — moves nothing.
            for (int i = 0; i < 12; i++)
                yield return HeadAt(home.Position + new Vector3(Mathf.Sin(i * 2.1f) * 0.02f, Mathf.Cos(i * 1.7f) * 0.02f, 0f), Mathf.Sin(i * 2.3f) * 2f);
            yield return Settle();
            Assert.That(Vector3.Distance(_ui.TrayPosition, trayAt), Is.EqualTo(0f), "the tray does not shake");
            Assert.That(Vector3.Distance(ToRoom(_ui.Hud.Transform.position), hudAt), Is.EqualTo(0f), "nor the HUD");
            Assert.That(_ui.HudFollow.Moving || _ui.TrayFollow.Moving, Is.False, "and neither is on its way");

            // 3. A nod — the head tips down to the tray and up to the sky — moves nothing: the panels' height is taken
            //    from the horizontal, not from where the head looks.
            yield return HeadAt(home.Position, 0f, 30f);
            yield return Settle();
            Assert.That(Vector3.Distance(_ui.TrayPosition, trayAt), Is.EqualTo(0f), "a nod does not push the tray down");
            Assert.That(Vector3.Distance(ToRoom(_ui.Hud.Transform.position), hudAt), Is.EqualTo(0f), "nor pull the HUD down");
            yield return HeadAt(home.Position, 0f, -20f);
            yield return Settle();
            Assert.That(Vector3.Distance(ToRoom(_ui.Hud.Transform.position), hudAt), Is.EqualTo(0f), "looking up does not lift the HUD");
            yield return HeadAt(home.Position, 0f);
            yield return null; yield return null;

            // 4. A clear turn — forty degrees — brings both before the eyes again, smoothly; the battlefield stays.
            Vector3 hudBefore = ToRoom(_ui.Hud.Transform.position), trayBefore = _ui.TrayPosition;
            yield return HeadAt(home.Position, 40f);
            // They are on their way (not there at once, not still) ...
            bool sawMoving = _ui.HudFollow.Moving || _ui.TrayFollow.Moving;
            float until = Time.realtimeSinceStartup + 2f;
            while (Time.realtimeSinceStartup < until && (_ui.HudFollow.Moving || _ui.TrayFollow.Moving)) { if (_ui.HudFollow.Moving || _ui.TrayFollow.Moving) sawMoving = true; yield return null; }
            Assert.That(sawMoving, Is.True, "the panels go to the new place, they do not jump");
            HeadPoseState head = LaunchContext.SpatialInput.Frame.Head;
            Angles(head, Centre(_ui.Hud), out float hudBearing, out float hudElevation);
            Angles(head, Centre(_ui.Console), out float trayBearing, out float trayElevation);
            Assert.That(Mathf.Abs(hudBearing), Is.LessThan(2f), "the HUD is before the turned eyes");
            Assert.That(Mathf.Abs(trayBearing), Is.LessThan(2f), "the tray is before the turned eyes");
            Assert.That(hudElevation, Is.InRange(6f, 11f), "the HUD over the top of the view as before");
            Assert.That(trayElevation, Is.InRange(-26f, -13f), "the tray under the bottom of the view as before");
            Assert.That(Vector3.Distance(ToRoom(_ui.Hud.Transform.position), hudBefore), Is.GreaterThan(0.3f), "and the HUD did move: forty degrees round the head");
            Assert.That(space.Position, Is.EqualTo(position), "the battlefield's place after the turn");
            Assert.That(Quaternion.Angle(space.Rotation, rotation), Is.LessThan(0.001f), "its turn");
            Assert.That(space.Scale, Is.EqualTo(scale), "its scale");

            // 5. A clear walk — half a metre sideways — brings both along, the same way.
            Vector3 trayTurned = _ui.TrayPosition;
            yield return HeadAt(home.Position + new Vector3(-0.5f, 0f, 0f), 40f);
            yield return Settle();
            head = LaunchContext.SpatialInput.Frame.Head;
            Angles(head, Centre(_ui.Console), out trayBearing, out trayElevation);
            Assert.That(Mathf.Abs(trayBearing), Is.LessThan(3f), "the tray is before the eyes after the walk");
            Assert.That(_ui.TrayPosition.x, Is.EqualTo(trayTurned.x - 0.5f).Within(0.03f), "and it came along the half metre");
            Assert.That(space.Position, Is.EqualTo(position), "the battlefield's place after the walk");
            Assert.That(Quaternion.Angle(space.Rotation, rotation), Is.LessThan(0.001f), "its turn after the walk");
        }

        [UnityTest]
        public IEnumerator Follow_TheTrayStandsStillUnderAPressAndADrag_AndLetsTheOperationGoWhenTheHeadGoesFar()
        {
            BattlefieldSpace space = _view.Controller.Space;
            Vector3 position = space.Position;
            HeadPoseState home = LaunchContext.SpatialInput.Frame.Head;
            Vector3 trayAt = _ui.TrayPosition; Quaternion trayRot = _ui.TrayRotation;
            int guards = GuardsOnField(_ui.Snapshot), crystals = _ui.Snapshot.Crystals;

            // A card is dragged. The head shakes, and turns fifteen degrees (inside twice the dead zone): the tray
            // stands still, the drag goes on.
            yield return DragCard(1, PadWorld(4));
            Assert.That(_ui.TrayLocked, Is.True, "the tray is held still by the drag");
            yield return HeadAt(home.Position + new Vector3(0.03f, 0f, 0f), 15f);
            yield return null; yield return null;
            Assert.That(_ui.DraggingCard, Is.True, "the drag goes on");
            Assert.That(_ui.TrayPosition, Is.EqualTo(trayAt), "the tray has not moved");
            Assert.That(Quaternion.Angle(_ui.TrayRotation, trayRot), Is.LessThan(0.01f), "nor turned");

            // The head turns clearly away — forty degrees — with the button still down: the drag is let go before the
            // tray follows, and the release that follows deploys nothing.
            yield return HeadAt(home.Position, 40f);
            yield return null; yield return null;
            Assert.That(_ui.DraggingCard, Is.False, "the drag was cancelled when the head went far");
            yield return Settle();
            Assert.That(_ui.TrayLocked, Is.False, "the tray follows again");
            Assert.That(Vector3.Distance(_ui.TrayPosition, trayAt), Is.GreaterThan(0.2f), "and it did follow the head");
            yield return Release();
            yield return AimAt(PadWorld(4));
            yield return Release();
            Assert.That(GuardsOnField(_ui.Snapshot), Is.EqualTo(guards), "nothing was deployed by the release after the cancel");
            Assert.That(_ui.Snapshot.Crystals, Is.EqualTo(crystals), "nothing was spent");
            Assert.That(_ui.Drops, Is.EqualTo(0), "no drop reached a pad");
            Assert.That(space.Position, Is.EqualTo(position), "the battlefield's place");

            // A button pressed on the tray (a card) and the head going far with the button down: the press is let go,
            // and the release is nobody's click.
            yield return HeadAt(home.Position, 0f);
            yield return Settle();
            yield return AimAt(_ui.Button("Console", "card0").Centre(_rp));
            _buf.SetPrimary(true);
            yield return null; yield return null;
            Assert.That(_ui.TrayLocked, Is.True, "the tray is held still by the press");
            yield return HeadAt(home.Position, -45f);
            yield return null; yield return null;
            yield return Release();
            yield return null; yield return null;
            Assert.That(_ui.ArmedCard, Is.EqualTo(-1), "the release after the head went far chose no card");
            Assert.That(_ui.LastClick, Is.Not.EqualTo("Console/card0"), "and was no click");
            Assert.That(space.Position, Is.EqualTo(position), "the battlefield's place to the end");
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

            // A ray through the HUD (it has no button) reaches what is behind it: the HUD takes no ray.
            yield return AimAt(Centre(_ui.Hud));
            Assert.That(_ui.HoveredButton, Is.Null, "nothing of the HUD is under the ray");
            Assert.That(_view.UiTookTheRay, Is.False, "the HUD takes no ray");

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

            // The pointer lost: no ray, and the HUD says so (the tray's line says it too); an old ray is not used to click.
            _buf.SetPointerTracked(false, TrackingState.Lost, Time.timeAsDouble);
            yield return null; yield return null;
            Assert.That(_ui.PointerLost, Is.True, "the interface knows the pointer is gone");
            Assert.That(_view.RayEndsOn, Is.EqualTo(""), "and the ray ends nowhere");
            Assert.That(_ui.HintText, Does.Contain("射线不可用"), "the tray's line says what to do");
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
            Assert.That(_ui.PauseMenu.Visible, Is.True, "the pause menu is up");
            Assert.That(_ui.Console.Visible, Is.False, "and the tray has stepped aside for it");
            Assert.That(_ui.Hud.Visible, Is.True, "the HUD stays: it is read, not clicked");

            ArButton resume = _ui.Button("PauseMenu", "resume");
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
            yield return Press("PauseMenu", "resume");
            Assert.That(count, Is.EqualTo("resume;"), "once");
            _ui.Pressed -= once;
            Assert.That(_ui.Snapshot.Paused, Is.False, "and the game goes on");
            Assert.That(_ui.Console.Visible, Is.True, "the tray is back");
            Assert.That(_ui.PauseMenu.Visible, Is.False, "the pause menu is gone");

            // 暂停 again by one click pauses once (no double trigger from the menu that takes the tray's place).
            yield return Press("Console", "pause");
            Assert.That(_ui.Snapshot.Paused, Is.True, "paused again by the one click");
            yield return Press("PauseMenu", "resume");
            Assert.That(_ui.Snapshot.Paused, Is.False);
        }

        [UnityTest]
        public IEnumerator Paused_TheBattlefieldGetsNothingFromTheRay_AndTheCancelKeyClosesWhatIsOpen()
        {
            // Paused: a ray on a pad reaches the pad (the pause menu does not cover it), but the click is nobody's.
            int guards = GuardsOnField(_ui.Snapshot);
            yield return Press("Console", "pause");
            int pad = -1; float widest = 0f;
            HeadPoseState head = LaunchContext.SpatialInput.Frame.Head;
            for (int i = 0; i < SpatialTarget.PadCount; i++)
            {
                Angles(head, PadWorld(i), out float bearing, out float elevation);
                if (Mathf.Abs(bearing) > widest) { widest = Mathf.Abs(bearing); pad = i; }
            }
            Assert.That(widest, Is.GreaterThan(9.5f), "a pad lies beside the pause menu (" + widest.ToString("0") + "° from the line of sight)");
            yield return AimAt(PadWorld(pad));
            Assert.That(_view.Controller.Hover.HasValue && _view.Controller.Hover.Value.Index == pad, Is.True, "the ray reaches the pad");
            Assert.That(_ui.HoveredButton, Is.Null, "no button is under the ray");
            Assert.That(_ui.BattlefieldBlocked, Is.True, "and the battlefield is to get nothing while the game is paused");
            yield return Click();
            Assert.That(_ui.ContextTarget.HasValue, Is.False, "the click on the pad while paused opened no panel");
            Assert.That(GuardsOnField(_ui.Snapshot), Is.EqualTo(guards), "and set no guard");
            yield return Press("PauseMenu", "resume");

            // Not paused: the same click picks the pad; the tray steps aside for its panel; the cancel key closes it.
            yield return Pick(true, pad);
            Assert.That(_ui.Context.Visible, Is.True, "the pad's panel is up");
            Assert.That(_ui.Console.Visible, Is.False, "in the tray's place: the tray has stepped aside");
            Assert.That(ContextPad, Is.EqualTo(pad), "for the pad that was picked");
            _buf.SetCancel();
            yield return null; yield return null; yield return null;
            Assert.That(_ui.ContextTarget.HasValue, Is.False, "the cancel key closes the pad's panel");
            Assert.That(_ui.Console.Visible, Is.True, "and the tray is back");
            Assert.That(_ui.Context.Visible, Is.False, "nothing of the panel stays");

            // A chosen card is let go by the cancel key too.
            yield return Press("Console", "card0");
            Assert.That(_ui.ArmedCard, Is.EqualTo(0));
            _buf.SetCancel();
            yield return null; yield return null; yield return null;
            Assert.That(_ui.ArmedCard, Is.EqualTo(-1), "the cancel key lets the chosen card go");
            Assert.That(_ui.Snapshot.Paused, Is.False, "and the cancel key never leaves the game paused");
        }

        [UnityTest]
        public IEnumerator Hit_APadAndAButtonOnOneRay_OnlyTheNearerIsTheTarget_AndNothingIsDroppedThroughAPanel()
        {
            BattlefieldSpace space = _view.Controller.Space;
            Quaternion turn = space.Rotation; float scale = space.Scale;
            HeadPoseState head = LaunchContext.SpatialInput.Frame.Head;
            int guards = GuardsOnField(_ui.Snapshot), crystals = _ui.Snapshot.Crystals, drops = _ui.Drops;
            float padRise = PadWorld(4).y - space.Position.y;

            // The battlefield is moved (as the contract test moves it) so that pad 5 stands right behind a button of
            // the tray, on one ray: the ray starts low, as a Station held in the lap does, and rises through the tray.
            Vector3 low = head.Position + Vector3.down * 0.55f;
            ArButton pause = _ui.Button("Console", "pause");
            Vector3 c = pause.Centre(_rp);
            Vector3 dir = (c - low).normalized;
            float t = (space.Position.y + padRise - low.y) / dir.y;
            space.Set(space.Position + (low + dir * t - PadWorld(4)), turn, scale);
            yield return null; yield return null;

            // The button is the one target: the ray ends on it, it hovers it, the click is its — and the pad behind it
            // is not picked.
            yield return AimAt(c, low);
            Assert.That(_view.Controller.Hover.HasValue && _view.Controller.Hover.Value.IsPad && _view.Controller.Hover.Value.Index == 4, Is.True, "the pad is behind the button on the same ray");
            Assert.That(_ui.HoveredButton, Is.EqualTo("pause"), "the button is under the ray");
            Assert.That(_view.UiTookTheRay, Is.True, "the button is the nearer: it takes the ray");
            Assert.That(_view.RayEndsOn, Is.EqualTo("button pause"), "the ray ends on the button, not on the pad behind it");
            Assert.That(_view.RayLength, Is.EqualTo(_ui.UnderRayDistance).Within(0.001f), "at the button's surface");
            yield return Click();
            Assert.That(_ui.LastClick, Is.EqualTo("Console/pause"), "the click was the button's");
            Assert.That(_ui.Snapshot.Paused, Is.True, "it paused the game");
            Assert.That(_ui.ContextTarget.HasValue, Is.False, "and the pad behind the button was not picked");
            yield return Press("PauseMenu", "resume");
            Assert.That(_ui.Snapshot.Paused, Is.False);

            // A card dragged and let go over that button, with the pad behind it: nothing is dropped through the panel.
            yield return DragCard(1, c, low);
            Assert.That(_ui.DraggingCard, Is.True, "the drag is on");
            Assert.That(_ui.DragVerdict, Is.EqualTo(0), "the pad under the ray is one the guard could stand on");
            yield return Release();
            Assert.That(_ui.DraggingCard, Is.False, "the drag is over");
            Assert.That(_ui.Drops, Is.EqualTo(drops), "the drop did not reach the pad through the button");
            Assert.That(_ui.Snapshot.Crystals, Is.EqualTo(crystals), "nothing was spent");
            Assert.That(GuardsOnField(_ui.Snapshot), Is.EqualTo(guards), "nothing was deployed");

            // The other way round: the battlefield is moved so that pad 5 stands before the tray on one ray from under
            // the eyes: the pad is the one target, the ray ends on it, the click picks it — and the button behind it is
            // not pressed.
            string last = _ui.LastClick;
            Vector3 o = EyeLevel();
            ArButton start = _ui.Button("Console", "start");
            c = start.Centre(_rp);
            dir = (c - o).normalized;
            t = (space.Position.y + padRise - o.y) / dir.y;
            Assert.That(t, Is.InRange(0.3f, 0.9f), "the pad stands between the eyes and the tray (" + t.ToString("0.00") + " m)");
            space.Set(space.Position + (o + dir * t - PadWorld(4)), turn, scale);
            yield return null; yield return null;
            yield return AimAt(c);
            Assert.That(_view.Controller.Hover.HasValue && _view.Controller.Hover.Value.Index == 4, Is.True, "the pad is before the button on the same ray");
            Assert.That(_ui.HoveredButton, Is.EqualTo("start"), "the button is under the ray too");
            Assert.That(_view.UiTookTheRay, Is.False, "the pad is the nearer: the button does not take the ray");
            Assert.That(_view.RayEndsOn, Is.EqualTo("pad 4"), "the ray ends on the pad, not on the button behind it");
            Assert.That(_view.RayLength, Is.EqualTo(_view.Controller.HoverDistance).Within(0.001f), "at the pad");
            yield return Click();
            Assert.That(_ui.LastClick, Is.EqualTo(last), "no button was pressed");
            Assert.That(_ui.Snapshot.Phase, Is.EqualTo(RunPhase.Prep), "the battle did not begin: 开始潮汐 behind the pad was not pressed");
            Assert.That(ContextPad, Is.EqualTo(4), "the click picked the pad before the button");
            _buf.SetCancel();
            yield return null; yield return null; yield return null;
        }

        [UnityTest]
        public IEnumerator Cancel_TheKeyLetsGoOfAPressAndADrag_AndTheReleaseAfterItOrdersNothing()
        {
            int guards = GuardsOnField(_ui.Snapshot), crystals = _ui.Snapshot.Crystals;

            // The button is down on a card; the cancel key; the release: no card is chosen.
            yield return AimAt(_ui.Button("Console", "card0").Centre(_rp));
            _buf.SetPrimary(true);
            yield return null; yield return null;
            _buf.SetCancel();
            yield return null; yield return null;
            yield return Release();
            Assert.That(_ui.ArmedCard, Is.EqualTo(-1), "the release after the cancel key chose no card");
            Assert.That(_ui.LastClick, Is.Not.EqualTo("Console/card0"), "and was no click");

            // A card is dragged; the cancel key; the release over a pad: the drag is over, nothing is deployed.
            yield return DragCard(0, PadWorld(0));
            Assert.That(_ui.DraggingCard, Is.True);
            _buf.SetCancel();
            yield return null; yield return null;
            Assert.That(_ui.DraggingCard, Is.False, "the cancel key ends the drag");
            yield return Release();
            Assert.That(GuardsOnField(_ui.Snapshot), Is.EqualTo(guards), "the release after the cancel deployed nothing");
            Assert.That(_ui.Snapshot.Crystals, Is.EqualTo(crystals), "and spent nothing");
            Assert.That(_ui.Drops, Is.EqualTo(0), "no drop reached a pad");
            Assert.That(_ui.TrayLocked, Is.False, "and the tray is free again");

            // The head's tracking goes with the button down on a card; the release: no card is chosen.
            yield return AimAt(_ui.Button("Console", "card1").Centre(_rp));
            _buf.SetPrimary(true);
            yield return null; yield return null;
            _buf.SetHeadTracking(TrackingState.Lost);
            yield return null; yield return null;
            yield return Release();
            _buf.SetHeadTracking(TrackingState.Tracking);
            yield return null; yield return null;
            Assert.That(_ui.ArmedCard, Is.EqualTo(-1), "the release after the head's tracking was lost chose no card");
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
            Assert.That(_ui.HudCrystals, Is.EqualTo("晶石 " + _ui.Snapshot.Crystals), "the HUD says the crystals that are left");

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

            // Through all of it the battlefield and the tray are where they were (the head never moved).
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
            // and the layout stands still while nothing is tracked (the head's pose means nothing then).
            yield return AimAt(PadWorld(1));
            _buf.SetPrimary(true);
            yield return null; yield return null;
            _buf.SetHeadTracking(TrackingState.Lost);
            yield return null; yield return null;
            Assert.That(_view.Controller.State, Is.EqualTo(PlacementState.TrackingLost));
            HeadPoseState head = LaunchContext.SpatialInput.Frame.Head;
            // A pose that means nothing arrives while the tracking is lost (the pose jumps before the loss is noticed):
            // the HUD and the tray do not go to it.
            _buf.SetHead(head.Position + new Vector3(0f, 0f, -1.5f), Quaternion.Euler(0f, 120f, 0f), Time.timeAsDouble);
            _buf.SetHeadTracking(TrackingState.Lost);
            yield return null; yield return null;
            Assert.That(_ui.TrayPosition, Is.EqualTo(trayAt), "the tray does not move while the head is not tracked");
            Assert.That(_view.Controller.State, Is.EqualTo(PlacementState.TrackingLost), "the battlefield is not placed again");
            // The tracking is back where the head really is: the click that was under way is dropped, the battlefield is
            // not placed again, and nothing has moved.
            _buf.SetHead(head.Position, head.Rotation, Time.timeAsDouble);
            _buf.SetHeadTracking(TrackingState.Tracking);
            _buf.SetPrimary(false);
            float until = Time.realtimeSinceStartup + 3f;
            while (_view.Controller.State != PlacementState.Placed && Time.realtimeSinceStartup < until) yield return null;
            Assert.That(_view.Controller.State, Is.EqualTo(PlacementState.Placed), "back to placed, never to the waiting state");
            Assert.That(space.Position, Is.EqualTo(position), "the battlefield is where it was placed");
            Assert.That(_ui.TrayPosition, Is.EqualTo(trayAt), "the tray too: no jump at the recovery");
            Assert.That(_ui.ContextTarget.HasValue, Is.False, "and the press dropped by the loss opened no panel");
            yield return null; yield return null;
        }

        [UnityTest]
        public IEnumerator Interface_TheChineseOfThePanelsCanBeDrawn()
        {
            Assert.That(ArFont.Get(), Is.Not.Null, "the game has a font");
            Assert.That(ArFont.MissingGlyphs, Is.EqualTo(""), "every character of the game's sources has a glyph");
            string[] texts = { "开始潮汐", "开始决战", "暂停", "继续", "重新开始", "确认重新开始？再点一次", "已暂停", "震弩", "贯甲弩", "掌霜仪", "界核屹立 · 胜利", "界核失守",
                "裂隙联结", "跳过强化", "再玩一次", "收起", "解锁塔位", "塔位", "空位", "未解锁", "晶石", "裂隙能量", "决战 · 断界将", "决战将至", "进行中", "整备",
                "群攻 · 射程 5.5", "破甲", "减速 35%", "▶ 左门·入 → 左门·出", "按住卡片拖到塔位上松开", "松开部署", "把它带到塔位上松开",
                "控制器射线不可用 · 晃动一下 Station Pro 或按任意键", "头部追踪丢失 · 稍等片刻" };
            foreach (string text in texts) Assert.That(ArFont.Has(text), Is.True, "the font can draw: " + text);
            Assert.That(_ui.Button("Console", "start").Show, Is.True, "开始潮汐 is offered before the first wave");
            Assert.That(_ui.Button("Console", "start").GameObject.GetComponentInChildren<TMPro.TMP_Text>(true).font, Is.SameAs(ArFont.Get()), "the button's text is drawn with the game's font");
            Assert.That(_ui.Button("PauseMenu", "restart"), Is.Not.Null, "重新开始 is in the pause menu");
            foreach (string gone in new[] { "Orders" })
                Assert.That(_ui.Panel(gone), Is.Null, "the panel " + gone + " is not in the game any more");
            foreach (string gone in new[] { "move", "zoomIn", "zoomOut", "rotLeft", "rotRight", "placeAgain", "placeReset", "placeConfirm" })
                Assert.That(_ui.Button("PauseMenu", gone), Is.Null, "the order " + gone + " is not in the game any more");
            Assert.That(ArFont.Has(_ui.HintText), Is.True, "the tray's line can be drawn: " + _ui.HintText);
            Assert.That(ArFont.Has(_ui.HudWave) && ArFont.Has(_ui.HudCore) && ArFont.Has(_ui.HudCrystals) && ArFont.Has(_ui.HudRift), Is.True, "the HUD's words can be drawn");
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

            // Two guards: one by the pad's panel (a pad is clicked, the panel in the tray's place offers the guards, a
            // name is clicked), one by the drag of a card.
            yield return Pick(true, 0);
            Assert.That(_ui.Context.Visible, Is.True, "the picked pad has its panel");
            Assert.That(ContextPad, Is.EqualTo(0), "for the pad that was picked");
            yield return Press("Context", "deploy0");
            Assert.That(_ui.Snapshot.Slots[0].Occupied && _ui.Snapshot.Slots[0].GuardType == 0, Is.True, "a 震弩 stands on pad 1");
            Assert.That(_ui.Snapshot.Crystals, Is.EqualTo(50), "and was paid for by the rules");
            Assert.That(_ui.Console.Visible, Is.True, "the tray is back once the panel is done");
            yield return DragCard(1, PadWorld(4));
            yield return Release();
            Assert.That(_ui.Snapshot.Slots[4].Occupied && _ui.Snapshot.Slots[4].GuardType == 1, Is.True, "a 贯甲弩 stands on pad 5 after the drag");
            Assert.That(_ui.Snapshot.Crystals, Is.EqualTo(0), "90 - 40 - 50");

            // Pause and go on.
            yield return Press("Console", "pause");
            Assert.That(_ui.Snapshot.Paused, Is.True);
            yield return Press("PauseMenu", "resume");
            Assert.That(_ui.Snapshot.Paused, Is.False);

            // The rest of the battle the way the PC game's own scripted player plays it, by the pointer: bolts on the
            // empty pads while they can be paid for (a card clicked, then a click on the pad: one click sets the guard),
            // the link that player would open, the middle card — until 断界将 has come and the battle is decided.
            bool riftOpened = false, cardTaken = false, bossPendingSeen = false, bossFought = false, riftWasActive = false, modalTested = false, coreHurtSeen = false;
            int guardsSetByCard = 0, wavesSeen = 0;
            float deadline = Time.realtimeSinceStartup + 460f;
            int steps = 0;
            string info = "";
            while (!_ui.Snapshot.Finished && Time.realtimeSinceStartup < deadline && steps++ < 1800)
            {
                ArSnapshot s = _ui.Snapshot;
                if (s.BossPending) bossPendingSeen = true;
                if (s.BossActive) bossFought = true;
                if (s.CoreHp < s.CoreMaxHp) coreHurtSeen = true;
                if (s.Wave > wavesSeen) wavesSeen = s.Wave;
                // The HUD is the battle as it is now, every step of the way (while it is up: the cards of the upgrade
                // and the result take its place).
                if (!s.UpgradeOpen && !s.Finished)
                {
                    Assert.That(_ui.Hud.Visible, Is.True, "the HUD is up (" + info + ")");
                    Assert.That(_ui.HudCore, Is.EqualTo("界核 " + s.CoreHp + " / " + s.CoreMaxHp), "the HUD's core (" + info + ")");
                    Assert.That(_ui.HudCrystals, Is.EqualTo("晶石 " + s.Crystals), "the HUD's crystals (" + info + ")");
                    Assert.That(_ui.HudRift, Is.EqualTo("裂隙能量 " + s.RiftEnergy + " / " + s.RiftEnergyMax), "the HUD's rift energy (" + info + ")");
                    Assert.That(_ui.HudCoreFill, Is.EqualTo((float)s.CoreHp / s.CoreMaxHp).Within(0.001f), "the HUD's core bar (" + info + ")");
                    if (s.Phase == RunPhase.Wave && !s.BossActive) Assert.That(_ui.HudWave, Is.EqualTo("第 " + s.Wave + " / " + s.WaveCount + " 潮 · 进行中"), "the HUD's wave (" + info + ")");
                    if (s.BossActive) Assert.That(_ui.HudWave, Does.Contain("断界将"), "the HUD names the Boss (" + info + ")");
                }
                info = "wave " + s.Wave + "/" + s.WaveCount + " " + s.Phase + " game " + s.Time.ToString("0.0") + "s enemies " + s.EnemiesAlive + " kills " + s.Kills +
                    " crystals " + s.Crystals + " core " + s.CoreHp + " guards " + GuardsOnField(s) + " bossPending " + s.BossPending + " bossActive " + s.BossActive +
                    " boss " + Mathf.CeilToInt(s.BossHp01 * 100f) + "% timeScale " + Time.timeScale + " real " + Time.realtimeSinceStartup.ToString("0") + "s";
                if (s.UpgradeOpen)
                {
                    // While the cards are up the battlefield gets nothing — not by a panel's luck, by the rule — and the
                    // HUD steps aside for them.
                    Assert.That(_ui.BattlefieldBlocked, Is.True, "the battlefield is blocked while the upgrade is up");
                    Assert.That(_ui.Hud.Visible, Is.False, "the HUD is not drawn over the cards");
                    if (!modalTested)
                    {
                        modalTested = true;
                        int guardsBefore = GuardsOnField(s);
                        _ui.Pick(new SpatialTarget { IsPad = true, Index = 2 });
                        Assert.That(_ui.ContextTarget.HasValue, Is.False, "a pick that reaches the interface while the cards are up opens nothing");
                        Assert.That(GuardsOnField(_ui.Snapshot), Is.EqualTo(guardsBefore), "and sets nothing");
                    }
                    int index = s.Upgrades.Count >= 2 ? 1 : 0;   // the scripted player takes the middle card
                    yield return Press("Modal", "choose" + index);
                    cardTaken = true;
                    Assert.That(_ui.ContextTarget.HasValue || _ui.RiftForced, Is.False, "nothing was picked behind the cards");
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
                        Assert.That(_ui.Rift.Visible, Is.True, "the rift panel is up in the tray's place");
                        Assert.That(_ui.Console.Visible, Is.False, "and the tray has stepped aside for it");
                        yield return Press("Rift", "riftGo" + (row / 3));
                        Assert.That(_ui.Console.Visible, Is.True, "the tray is back once the rift is opened");
                        riftOpened = true;
                        continue;
                    }
                }
                yield return new WaitForSecondsRealtime(0.25f);
            }
            ArSnapshot result = _ui.Snapshot;
            Debug.Log("[ARTEST] the battle by one controller: " + result.Result + " (" + result.ResultText + ") core " + result.CoreHp + "/" + result.CoreMaxHp +
                ", kills " + result.Kills + ", redirects " + result.Redirects + ", guards lost " + result.GuardsLost + ", guards set by a chosen card " + guardsSetByCard +
                ", waves " + wavesSeen + ", boss pending seen " + bossPendingSeen + ", boss fought " + bossFought + ", rift active seen " + riftWasActive + ", core hurt seen " + coreHurtSeen + " | " + info);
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
            Assert.That(_ui.Hud.Visible, Is.False, "the HUD steps aside for the result too");
            Vector3 trayAt = _ui.TrayPosition;
            yield return Press("Modal", "again");
            ArSnapshot fresh = _ui.Snapshot;
            Assert.That(fresh.Phase == RunPhase.Prep && fresh.Wave == 0 && fresh.Crystals == 90 && GuardsOnField(fresh) == 0, Is.True, "a new battle begins with what a battle begins with");
            Assert.That(_ui.ArmedCard, Is.EqualTo(-1), "and no card chosen");
            Assert.That(_ui.TrayPosition, Is.EqualTo(trayAt), "the tray has not moved");
            Assert.That(_ui.HudWave, Is.EqualTo("第 1 / " + fresh.WaveCount + " 潮 · 整备"), "the HUD is the new battle's");
            Assert.That(_ui.HudCoreFill, Is.EqualTo(1f).Within(0.001f), "the core is whole again on the HUD");

            // 重新开始 asks twice: the first click on it changes the button and nothing else; the second begins again.
            yield return Pick(true, 0);
            yield return Press("Context", "deploy0");
            Assert.That(_ui.Snapshot.Crystals, Is.EqualTo(50), "a guard is set in the new battle");
            yield return Press("Console", "pause");
            Assert.That(_ui.PauseMenu.Visible, Is.True, "the pause menu is up");
            yield return Press("PauseMenu", "restart");
            Assert.That(_ui.RestartConfirmed, Is.True, "the first click asks");
            Assert.That(_ui.Snapshot.Crystals, Is.EqualTo(50), "and begins nothing: the guard is still paid for");
            Assert.That(_ui.Snapshot.Paused, Is.True, "still paused");
            yield return Press("PauseMenu", "restart");
            ArSnapshot again = _ui.Snapshot;
            Assert.That(again.Phase == RunPhase.Prep && again.Wave == 0 && again.Crystals == 90 && GuardsOnField(again) == 0, Is.True, "the second click begins again");
            Assert.That(_ui.RestartConfirmed, Is.False, "and nothing waits to be confirmed");
            Assert.That(_ui.Snapshot.Paused, Is.False, "the new battle is not paused");
            Assert.That(_ui.Console.Visible && _ui.PauseMenu.Visible == false, Is.True, "the tray is back and the menu gone");
            Assert.That(_ui.ContextTarget.HasValue || _ui.RiftForced || _ui.ArmedCard >= 0, Is.False, "nothing of the battle before is selected");
        }
    }
}
