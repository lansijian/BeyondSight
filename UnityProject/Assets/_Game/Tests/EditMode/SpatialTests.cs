// The spatial game without a device (AR02): the space, the input contract, and the controller that places
// and moves the battlefield, each fed made-up frames. These say how the code behaves, not what Rokid
// AR Studio does.
using System.Collections.Generic;
using BeyondSight.Ar;
using BeyondSight.Boot;
using BeyondSight.Core.Rules;
using BeyondSight.Spatial;
using NUnit.Framework;
using UnityEngine;

namespace BeyondSight.Tests
{
    public class BattlefieldSpaceTests
    {
        static readonly Vector3[] RulesPoints =
        {
            new Vector3(0f, 0f, -10f), new Vector3(8f, 1.5f, 10f), new Vector3(-8f, 3f, 10f), new Vector3(1.25f, 0.5f, -2.5f),
        };

        [TestCase(0f, 0f, 0f, 0f, 1f)]
        [TestCase(1.2f, 0.8f, -0.5f, 35f, 0.05f)]
        [TestCase(-2f, 1.1f, 3f, 120f, 2f)]
        [TestCase(0.5f, 0.9f, 1f, 179f, 0.021f)]
        public void RulesToWorldToRules_RoundTrips_UnderTranslationTurnAndScale(float x, float y, float z, float yaw, float scale)
        {
            var space = new BattlefieldSpace(null);
            space.Set(new Vector3(x, y, z), Quaternion.Euler(0f, yaw, 0f), scale);
            foreach (Vector3 r in RulesPoints)
                Assert.That(Vector3.Distance(space.WorldToRules(space.RulesToWorld(r)), r), Is.LessThan(0.002f), "rules point " + r);
            Assert.That(Vector3.Distance(space.WorldToLocal(space.LocalToWorld(new Vector3(3f, 2f, -4f))), new Vector3(3f, 2f, -4f)), Is.LessThan(0.0005f));
        }

        [Test]
        public void EachPartOfTheTransform_DoesItsOwnThing()
        {
            var space = new BattlefieldSpace(null);
            space.SetIdentity();
            Assert.That(space.RulesToWorld(new Vector3(2f, 1f, 3f)), Is.EqualTo(new Vector3(3.2f, 1f, 4.8f)), "identity: rules x 1.6 metres a unit, y as is");

            space.Set(new Vector3(1f, 0.5f, -2f), Quaternion.identity, 1f);
            Assert.That(space.LocalToWorld(new Vector3(1f, 0f, 0f)), Is.EqualTo(new Vector3(2f, 0.5f, -2f)), "translation only");
            Assert.That(space.LocalToWorldDirection(Vector3.forward), Is.EqualTo(Vector3.forward), "a direction is not translated");
            Assert.That(space.LocalToWorldDistance(2f), Is.EqualTo(2f), "a distance is not translated");

            space.Set(Vector3.zero, Quaternion.Euler(0f, 90f, 0f), 1f);
            Assert.That(Vector3.Distance(space.LocalToWorld(new Vector3(0f, 0f, 1f)), new Vector3(1f, 0f, 0f)), Is.LessThan(0.0001f), "turned 90°: far is now right");
            Assert.That(Vector3.Distance(space.WorldToLocalDirection(new Vector3(1f, 0f, 0f)), new Vector3(0f, 0f, 1f)), Is.LessThan(0.0001f), "and back");

            space.Set(Vector3.zero, Quaternion.identity, 0.02f);
            Assert.That(Vector3.Distance(space.LocalToWorld(new Vector3(10f, 0f, 0f)), new Vector3(0.2f, 0f, 0f)), Is.LessThan(0.0001f), "scaled");
            Assert.That(space.LocalToWorldDistance(45f), Is.EqualTo(0.9f));
            Assert.That(space.WorldToLocalDistance(0.9f), Is.EqualTo(45f).Within(0.01f));
        }

        [Test]
        public void PadsAndGates_KeepTheirRulesIndex_UnderAnyTransform()
        {
            Assert.That(SpatialTarget.PadCount, Is.EqualTo(7));
            Assert.That(SpatialTarget.GateCount, Is.EqualTo(6));
            var space = new BattlefieldSpace(null);
            space.Set(new Vector3(0.3f, 0.9f, 0.8f), Quaternion.Euler(0f, 40f, 0f), 0.03f);
            for (int i = 0; i < SpatialTarget.PadCount; i++)
            {
                Vector3 back = space.WorldToRules(space.LocalToWorld(SpatialTarget.Pad(i)));
                Assert.That(back.x, Is.EqualTo(Battlefield.Slots[i].pos.x).Within(0.01f), "pad " + i);
                Assert.That(back.z, Is.EqualTo(Battlefield.Slots[i].pos.y).Within(0.01f), "pad " + i);
            }
            for (int n = 0; n < SpatialTarget.GateCount; n++)
            {
                Vector3 back = space.WorldToRules(space.LocalToWorld(SpatialTarget.Gate(n)));
                Assert.That(back.x, Is.EqualTo(Battlefield.Nodes[n].pos.x).Within(0.01f), "gate " + n);
                Assert.That(back.z, Is.EqualTo(Battlefield.Nodes[n].pos.y).Within(0.01f), "gate " + n);
            }
        }

        [Test]
        public void TheRigIsPlacedAtTheInverse_SoTheUntouchedBattlefieldAppearsTransformed()
        {
            var rig = new GameObject("rig");
            try
            {
                var space = new BattlefieldSpace(rig.transform);
                space.Set(new Vector3(0.4f, 0.8f, 1.2f), Quaternion.Euler(0f, 30f, 0f), 0.05f);
                // A head at h in XR space stands, in the battlefield's own space, at the inverse of the transform.
                Vector3 head = new Vector3(0.2f, 1.6f, -0.5f);
                var camera = new GameObject("camera");
                try
                {
                    camera.transform.SetParent(rig.transform, false);
                    camera.transform.localPosition = head;
                    Assert.That(Vector3.Distance(camera.transform.position, space.WorldToLocal(head)), Is.LessThan(0.001f));
                }
                finally { Object.DestroyImmediate(camera); }
                Assert.That(rig.transform.lossyScale.x, Is.EqualTo(20f).Within(0.01f), "a rig twenty times its size sees a battlefield a fiftieth of its size");
                Assert.That(Quaternion.Angle(rig.transform.rotation, Quaternion.Inverse(space.Rotation)), Is.LessThan(0.01f));
            }
            finally { Object.DestroyImmediate(rig); }
        }

        [Test]
        public void TheInitialScaleMakesTheBattlefieldTheConfiguredWidth()
        {
            Bounds b = BattlefieldSpace.LocalBounds;
            Assert.That(b.size.x, Is.GreaterThan(20f), "the battlefield spans tens of metres in its own space");
            float scale = BattlefieldSpace.ScaleForWidth(0.9f);
            Assert.That(b.size.x * scale, Is.EqualTo(0.9f).Within(0.001f));
        }

        [Test]
        public void TheRulesDoNotKnowTheSpace_TheSameSeedPlaysTheSame()
        {
            GameState Make() => new GameState(RulesConfig.Default(), 7, "space-test");
            GameState a = Make(), b = Make();
            BattlefieldSpace.Current.SetIdentity();
            for (int i = 0; i < 600; i++) a.Tick(1f / 30f);
            BattlefieldSpace.Current.Set(new Vector3(0.4f, 0.8f, 1.2f), Quaternion.Euler(0f, 75f, 0f), 0.03f);
            for (int i = 0; i < 600; i++) b.Tick(1f / 30f);
            Assert.That(a.CoreHp, Is.EqualTo(b.CoreHp));
            Assert.That(a.Crystals, Is.EqualTo(b.Crystals));
            Assert.That(a.Phase, Is.EqualTo(b.Phase));
            Assert.That(a.Time, Is.EqualTo(b.Time));
            Assert.That(a.Enemies.Count, Is.EqualTo(b.Enemies.Count));
            BattlefieldSpace.Uninstall();
        }
    }

    // ---- the pointer (AR03-H2, 2026-12-01) and the battlefield placed once (AR03-H3, 2026-12-01) ----
    // The controller's tests of AR03-H2 — the preview following the ray, the drag of the move order, the scale and turn
    // orders — went with them: the user saw the battlefield swing with the Station on the device. What is said now is
    // that nothing the pointer does moves the battlefield.
    // The tests that were here for the pinch — its two thresholds, a hand lost while pinching, the independence of two
    // hands — went with the hands: the Station Pro's controller is the pointer, and what it reports is a press, a hold
    // and a release. These say what the buffer does with them.

    public class SpatialInputTests
    {
        SpatialInputBuffer _b;

        [SetUp]
        public void SetUp()
        {
            _b = new SpatialInputBuffer("test", true);
            _b.SetHeadTracking(TrackingState.Tracking);
            _b.SetPointerTracked(true, TrackingState.Tracking, 0.0);
        }

        [Test]
        public void OneSnapshotAFrame_EveryReaderSeesTheSame_WhatComesLaterWaitsForTheNextFrame()
        {
            _b.SetPrimary(true);
            PointerState first = _b.Frame.Pointer;
            Assert.That(first.PrimaryDown, Is.True, "read once: the button went down");
            Assert.That(first.PrimaryHeld, Is.True);
            _b.SetPrimary(false);   // arrives after the snapshot of this frame
            Assert.That(_b.Frame.Pointer.PrimaryDown, Is.True, "the same frame for the next reader");
            Assert.That(_b.Frame.Pointer.PrimaryUp, Is.False, "and not yet the release");
            _b.NextFrame();
            Assert.That(_b.Frame.Pointer.PrimaryDown, Is.False, "the next frame: not pressed again");
            Assert.That(_b.Frame.Pointer.PrimaryUp, Is.True, "the release, in the frame after the snapshot it missed");
        }

        [Test]
        public void APressThatBeganAndEndedBetweenTwoFrames_IsNotLost()
        {
            _b.SetPrimary(true);
            _b.SetPrimary(false);
            PointerState p = _b.Frame.Pointer;
            Assert.That(p.PrimaryDown, Is.True);
            Assert.That(p.PrimaryUp, Is.True);
            Assert.That(p.PrimaryHeld, Is.False, "and it is not held");
        }

        [Test]
        public void APointerLostWhilePressed_EndsThePress_AndAPressNobodyReadWasDropped()
        {
            _b.SetRay(new Pose(Vector3.zero, Quaternion.identity), true, 0.0);
            _b.SetPrimary(true);
            Assert.That(_b.Frame.Pointer.PrimaryDown, Is.True, "seen");
            _b.SetPrimary(false);
            _b.SetPrimary(true);   // a second press nobody has read
            _b.SetPointerTracked(false, TrackingState.Lost, 0.0);
            _b.NextFrame();
            PointerState p = _b.Frame.Pointer;
            Assert.That(p.Tracked, Is.False);
            Assert.That(p.PrimaryHeld, Is.False);
            Assert.That(p.PrimaryDown, Is.False, "no press begins in the frame of the loss");
            Assert.That(p.PrimaryUp, Is.True, "but a press that was seen is ended");
            Assert.That(p.RayValid, Is.False, "and the ray is gone with it");
            _b.SetPointerTracked(true, TrackingState.Tracking, 0.0);
            _b.NextFrame();
            PointerState back = _b.Frame.Pointer;
            Assert.That(back.Tracked, Is.True);
            Assert.That(back.PrimaryHeld || back.PrimaryDown || back.PrimaryUp, Is.False, "back idle: nothing held, no edges");
        }

        [Test]
        public void CancelAndStepsAreOfOneFrame_AndARayIsNotValidWhileThePointerIsLost()
        {
            _b.SetCancel();
            _b.SetNavigate(new Vector2(1f, 0f));
            PointerState p = _b.Frame.Pointer;
            Assert.That(p.Cancel, Is.True);
            Assert.That(p.Navigate, Is.EqualTo(new Vector2(1f, 0f)));
            _b.NextFrame();
            Assert.That(_b.Frame.Pointer.Cancel, Is.False, "the cancel is read once");
            Assert.That(_b.Frame.Pointer.Navigate, Is.EqualTo(Vector2.zero));
            _b.SetPointerTracked(false, TrackingState.Lost, 0.0);
            _b.SetRay(new Pose(Vector3.zero, Quaternion.identity), true, 0.0);
            _b.NextFrame();
            Assert.That(_b.Frame.Pointer.RayValid, Is.False, "a ray written while the pointer is lost is not a ray");
        }
    }

    public class SpatialBattlefieldTests
    {
        SimulatedSpatialInputSource _source;
        SpatialBattlefieldController _c;
        double _t;
        readonly List<SpatialTarget> _picked = new List<SpatialTarget>();

        Vector3 Head => new Vector3(0f, 1.5f, 0f);

        [SetUp]
        public void SetUp()
        {
            _picked.Clear();   // NUnit keeps one fixture instance for all its tests: what an earlier test picked stays otherwise
            var config = new SpatialConfig { InitialWidthMetres = 0.9f, SteadySeconds = 0f };
            var space = new BattlefieldSpace(null).Install();
            _source = new SimulatedSpatialInputSource();
            _c = new SpatialBattlefieldController(space, config, _source);
            _c.Selected += t => _picked.Add(t);
            _t = 0.0;
            _source.Buffer.SetHead(Head, Quaternion.identity, _t);
            Aim(Head, new Vector3(0f, 1.5f, 1f));
            Step(0.016);   // WaitingForTracking → placed once
            Assert.That(_c.State, Is.EqualTo(PlacementState.Placed), "a tracked head gets the battlefield placed once, nothing to confirm");
        }

        [TearDown]
        public void TearDown() => BattlefieldSpace.Uninstall();

        void Step(double dt)
        {
            _t += dt;
            _c.Step(_source.Frame, _t);
            _source.Buffer.NextFrame();
        }

        void Aim(Vector3 from, Vector3 to)
        {
            Vector3 dir = (to - from).normalized;
            _source.Buffer.SetRay(new Pose(from, Quaternion.LookRotation(dir)), true, _t);
        }

        void Press(bool down) => _source.Buffer.SetPrimary(down);

        Vector3 World(SpatialTarget t) => _c.Space.LocalToWorld(t.LocalPosition);

        /// <summary>A click: the button down on the target, a frame, up on it, a frame.</summary>
        void Click(SpatialTarget target)
        {
            Aim(Head, World(target));
            Press(true);
            Step(0.016);
            Press(false);
            Step(0.016);
        }

        [Test]
        public void TheBattlefieldIsPlacedOnce_BeforeTheEyes_AsWideAsConfigured()
        {
            Assert.That(BattlefieldSpace.LocalBounds.size.x * _c.Space.Scale, Is.EqualTo(0.9f).Within(0.001f), "placed at the configured width");
            Assert.That(_c.AnchorDistance, Is.InRange(0.9f, 2.6f));
            Assert.That(_c.AnchorPosition.y, Is.EqualTo(Head.y - 0.35f).Within(0.001f), "on the plane below the eyes");
            Assert.That(Vector3.Dot(_c.AnchorRotation * Vector3.forward, Vector3.forward), Is.GreaterThan(0.99f), "its +z away from where the head looks");
            // The width fills no more than the configured share of the device's field of view at the nearest edge.
            Bounds b = BattlefieldSpace.LocalBounds;
            float nearEdge = (b.center.z - b.extents.z) * _c.InitialScale;
            float angle = Mathf.Atan2(0.45f, _c.AnchorDistance + nearEdge) * Mathf.Rad2Deg;
            Assert.That(2f * angle, Is.LessThanOrEqualTo(0.86f * 44f), "the battlefield's width at its nearest edge, in degrees");
        }

        [Test]
        public void ThePointerMoves_TheBattlefieldDoesNot()
        {
            Vector3 position = _c.Space.Position; Quaternion rotation = _c.Space.Rotation; float scale = _c.Space.Scale;
            Vector3 anchor = _c.AnchorPosition;
            // The Station turned every way, the ray swept from the floor to the ceiling and round about.
            for (int i = 0; i < 120; i++)
            {
                float a = i * 0.37f, e = Mathf.Sin(i * 0.61f) * 1.2f;
                Vector3 dir = new Vector3(Mathf.Sin(a) * Mathf.Cos(e), Mathf.Sin(e), Mathf.Cos(a) * Mathf.Cos(e));
                _source.Buffer.SetRay(new Pose(Head + Vector3.down * 0.3f, Quaternion.LookRotation(dir)), true, _t);
                if (i % 3 == 0) Press(true); else if (i % 3 == 1) Press(false);
                Step(0.016);
            }
            Assert.That(_c.Space.Position, Is.EqualTo(position), "the place is the one it was placed at");
            Assert.That(Quaternion.Angle(_c.Space.Rotation, rotation), Is.LessThan(0.001f), "the turn too");
            Assert.That(_c.Space.Scale, Is.EqualTo(scale), "the scale too");
            Assert.That(_c.AnchorPosition, Is.EqualTo(anchor));
            Assert.That(_c.State, Is.EqualTo(PlacementState.Placed));
        }

        [Test]
        public void AClickIsAPressAndAReleaseOnOnePad_HeldAsLongAsItLikes_AndItClicksOnce()
        {
            Aim(Head, World(new SpatialTarget { IsPad = true, Index = 0 }));
            Step(0.016);
            Assert.That(_c.Hover.HasValue && _c.Hover.Value.IsPad && _c.Hover.Value.Index == 0, Is.True, "the ray is on pad 0");
            Press(true);
            Step(0.016);
            Assert.That(_picked, Is.Empty, "the press alone picks nothing");
            for (int i = 0; i < 30; i++) Step(0.05f);   // held for a second and a half
            Assert.That(_picked, Is.Empty, "held: still nothing");
            Press(false);
            Step(0.016);
            Assert.That(_picked.Count, Is.EqualTo(1), "one click");
            Assert.That(_picked[0].IsPad && _picked[0].Index == 0, Is.True);
            Step(0.016);
            Assert.That(_picked.Count, Is.EqualTo(1), "and not a second one the frame after");
        }

        [Test]
        public void AReleaseSomewhereElseIsNoClick()
        {
            Aim(Head, World(new SpatialTarget { IsPad = true, Index = 0 }));
            Press(true);
            Step(0.016);
            Aim(Head, World(new SpatialTarget { IsPad = true, Index = 1 }));
            Step(0.016);
            Press(false);
            Step(0.016);
            Assert.That(_picked, Is.Empty, "pressed on one pad, released on another: nothing");
        }

        [Test]
        public void TrackingLostAndBack_NothingIsPlacedAgain_NothingClicks_NothingMoves()
        {
            Vector3 at = _c.Space.Position;
            Aim(Head, World(new SpatialTarget { IsPad = true, Index = 0 }));
            Press(true);
            Step(0.016);
            // The pointer is lost while the button is down: no click comes of it.
            _source.Buffer.SetPointerTracked(false, TrackingState.Lost, _t);
            Step(0.016);
            _source.Buffer.SetPointerTracked(true, TrackingState.Tracking, _t);
            Aim(Head, World(new SpatialTarget { IsPad = true, Index = 0 }));
            Press(false);
            Step(0.016);
            Assert.That(_picked, Is.Empty, "a press that was lost with the pointer is no click");

            // The head's tracking goes: the battlefield keeps its place; back, it is placed no second time.
            Press(true);
            Step(0.016);
            _source.Buffer.SetHeadTracking(TrackingState.Lost);
            Step(0.016);
            Assert.That(_c.State, Is.EqualTo(PlacementState.TrackingLost));
            Assert.That(Vector3.Distance(_c.Space.Position, at), Is.LessThan(0.0001f), "the battlefield stays where it was");
            // The head is elsewhere when the tracking comes back: still nothing moves.
            _source.Buffer.SetHead(Head + new Vector3(0f, 0f, 2f), Quaternion.Euler(0f, 90f, 0f), _t);
            _source.Buffer.SetHeadTracking(TrackingState.Tracking);
            Step(0.016);
            Assert.That(_c.State, Is.EqualTo(PlacementState.Recovery));
            Step(0.016);
            Assert.That(_c.State, Is.EqualTo(PlacementState.Placed), "back to placed, never to the waiting state");
            Press(false);
            for (int i = 0; i < 5; i++) Step(0.016);
            Assert.That(Vector3.Distance(_c.Space.Position, at), Is.LessThan(0.0001f), "and still where it was");
            Assert.That(_picked, Is.Empty, "a press dropped by the loss of the head's tracking is no click");
        }

        [Test]
        public void ReanchorIsOneExplicitCall_FromTheHeadNotFromTheRay()
        {
            Vector3 at = _c.Space.Position;
            Vector3 elsewhere = new Vector3(1f, 1.5f, -1f);
            _source.Buffer.SetHead(elsewhere, Quaternion.Euler(0f, 180f, 0f), _t);
            Aim(Head, new Vector3(5f, 1.5f, 5f));   // the ray points somewhere else altogether
            Step(0.016);
            Assert.That(Vector3.Distance(_c.Space.Position, at), Is.LessThan(0.0001f), "the head moving places nothing again");
            _c.Reanchor();
            Assert.That(Vector3.Distance(_c.Space.Position, at), Is.GreaterThan(1f), "one call: a new place");
            Assert.That(Vector3.Dot((_c.Space.Position - new Vector3(elsewhere.x, _c.Space.Position.y, elsewhere.z)).normalized, Vector3.back), Is.GreaterThan(0.99f),
                "before the eyes where the head is now, the way it looks");
        }

        [Test]
        public void NoRay_NoHit_NoOldHit()
        {
            Aim(Head, World(new SpatialTarget { IsPad = true, Index = 2 }));
            Step(0.016);
            Assert.That(_c.Hover.HasValue, Is.True);
            _source.Buffer.SetRay(default(Pose), false, _t);
            Step(0.016);
            Assert.That(_c.Hover.HasValue, Is.False, "no ray: the hit is cleared, not kept");
        }

        [Test]
        public void HoveredByTheRulesIndex()
        {
            for (int i = 0; i < SpatialTarget.PadCount; i++)
            {
                SpatialTarget pad = new SpatialTarget { IsPad = true, Index = i };
                Aim(Head, World(pad));
                Step(0.016);
                Assert.That(_c.Hover.HasValue && _c.Hover.Value.IsPad && _c.Hover.Value.Index == i, Is.True, "pad " + i);
            }
            for (int i = 0; i < SpatialTarget.GateCount; i++)
            {
                SpatialTarget gate = new SpatialTarget { IsPad = false, Index = i };
                Aim(Head, World(gate));
                Step(0.016);
                Assert.That(_c.Hover.HasValue && !_c.Hover.Value.IsPad && _c.Hover.Value.Index == i, Is.True, "gate " + i);
            }
        }
    }

    /// <summary>
    /// The follower of the HUD and of the tray (AR03-H4): a panel that follows the head's position and turn beyond a
    /// dead zone, smoothly, and stands still while it is locked — fed made-up head poses and steps of time.
    /// </summary>
    public class ArFollowerTests
    {
        static HeadPoseState Head(Vector3 at, float yaw, bool tracked = true)
            => new HeadPoseState { Position = at, Rotation = Quaternion.Euler(0f, yaw, 0f), Tracked = tracked, Tracking = tracked ? TrackingState.Tracking : TrackingState.Lost };

        // Where a panel goes for a head pose: one metre before the eyes along their turn, a little above them.
        static Vector3 Where(HeadPoseState head) => head.Position + ArFollower.Flat(head) * 1.0f + Vector3.up * 0.1f;
        static Quaternion Turn(HeadPoseState head) => Quaternion.LookRotation(-ArFollower.Flat(head), Vector3.up);

        readonly SpatialConfig _config = new SpatialConfig();

        [Test]
        public void TheHeadSTurnIsItsForwardFlattened_AndLookingStraightDownItIsWhereTheTopOfTheHeadPoints()
        {
            Assert.That(ArFollower.Yaw(Head(Vector3.zero, 30f)), Is.EqualTo(30f).Within(0.01f));
            Assert.That(ArFollower.Yaw(Head(Vector3.zero, -170f)), Is.EqualTo(-170f).Within(0.01f));
            // A nod changes nothing of the forward.
            HeadPoseState nodded = new HeadPoseState { Position = Vector3.zero, Rotation = Quaternion.Euler(-35f, 90f, 0f), Tracked = true };
            Assert.That(Vector3.Distance(ArFollower.Flat(nodded), ArFollower.Flat(Head(Vector3.zero, 90f))), Is.LessThan(1e-6f));
            // Looking straight down (a positive pitch about x looks down), or straight up, from a head that faced +z:
            // the forward is vertical; the turn is still +z — the head has not turned round.
            HeadPoseState down = new HeadPoseState { Position = Vector3.zero, Rotation = Quaternion.Euler(90f, 0f, 0f), Tracked = true };
            HeadPoseState up = new HeadPoseState { Position = Vector3.zero, Rotation = Quaternion.Euler(-90f, 0f, 0f), Tracked = true };
            Assert.That(Vector3.Dot(ArFollower.Flat(down), Vector3.forward), Is.GreaterThan(0.99f));
            Assert.That(Vector3.Dot(ArFollower.Flat(up), Vector3.forward), Is.GreaterThan(0.99f));
            HeadPoseState downTurned = new HeadPoseState { Position = Vector3.zero, Rotation = Quaternion.Euler(90f, 120f, 0f), Tracked = true };
            Assert.That(Vector3.Dot(ArFollower.Flat(downTurned), Head(Vector3.zero, 120f).Rotation * Vector3.forward), Is.GreaterThan(0.99f));
        }

        [Test]
        public void TheFirstLayoutIsWhereTheHeadIs_AndASmallMoveChangesNothing()
        {
            var follower = new ArFollower();
            HeadPoseState home = Head(new Vector3(0f, 1.6f, 0f), 0f);
            Assert.That(follower.Step(home, _config, 0.016f, Where, Turn, true), Is.False);
            Assert.That(follower.Position, Is.EqualTo(Where(home)), "laid out at once before the eyes");
            Assert.That(Quaternion.Angle(follower.Rotation, Turn(home)), Is.LessThan(0.001f));
            Assert.That(follower.Moving, Is.False, "and not on its way anywhere");

            // Inside the dead zone — nine centimetres, nine degrees — the place is not even made again.
            for (int i = 1; i <= 9; i++)
            {
                HeadPoseState near = Head(new Vector3(0.01f * i, 1.6f, 0f), i * 1f);
                follower.Step(near, _config, 0.5f, Where, Turn, true);
            }
            Assert.That(follower.Position, Is.EqualTo(Where(home)), "a small move of the head moves nothing");
            Assert.That(Quaternion.Angle(follower.Rotation, Turn(home)), Is.LessThan(0.001f));
            Assert.That(follower.Moving, Is.False);
        }

        [Test]
        public void AClearTurnOrWalk_BringsThePanelBeforeTheEyesAgain_Smoothly_InAboutFollowSeconds()
        {
            var follower = new ArFollower();
            HeadPoseState home = Head(new Vector3(0f, 1.6f, 0f), 0f);
            follower.Step(home, _config, 0.016f, Where, Turn, true);

            // Turned forty degrees.
            HeadPoseState turned = Head(new Vector3(0f, 1.6f, 0f), 40f);
            follower.Step(turned, _config, 0.016f, Where, Turn, true);
            Assert.That(follower.Moving, Is.True, "on its way");
            Assert.That(Vector3.Distance(follower.Position, Where(turned)), Is.GreaterThan(0.3f), "not there at once: it does not jump");
            // After the smoothing time it is most of the way (an exponential approach: 63% after its constant); after
            // three times that, there.
            float dt = 1f / 90f;
            for (float t = 0f; t < _config.FollowSeconds; t += dt) follower.Step(turned, _config, dt, Where, Turn, true);
            Assert.That(Vector3.Distance(follower.Position, Where(turned)), Is.LessThan(0.28f), "most of the way after FollowSeconds");
            for (float t = 0f; t < _config.FollowSeconds * 2f; t += dt) follower.Step(turned, _config, dt, Where, Turn, true);
            Assert.That(Vector3.Distance(follower.Position, Where(turned)), Is.LessThan(0.05f), "there after three FollowSeconds (95% of an exponential approach)");
            Assert.That(Quaternion.Angle(follower.Rotation, Turn(turned)), Is.LessThan(3f));
            // Six times the constant on: within two millimetres, and it says it is still.
            for (float t = 0f; t < _config.FollowSeconds * 3f; t += dt) follower.Step(turned, _config, dt, Where, Turn, true);
            Assert.That(follower.Moving, Is.False, "and still");

            // Walked half a metre sideways: the panel comes the same half metre.
            HeadPoseState walked = Head(new Vector3(-0.5f, 1.6f, 0.2f), 40f);
            for (float t = 0f; t < _config.FollowSeconds * 6f; t += dt) follower.Step(walked, _config, dt, Where, Turn, true);
            Assert.That(Vector3.Distance(follower.Position, Where(walked)), Is.LessThan(0.003f), "before the eyes where the head is now");
            Assert.That(follower.Position.x, Is.EqualTo(Where(turned).x - 0.5f).Within(0.01f), "it came the half metre");

            // A nod tips the head thirty degrees down: the turn is the same, the place is the same.
            HeadPoseState nodded = new HeadPoseState { Position = walked.Position, Rotation = Quaternion.Euler(-30f, 40f, 0f), Tracked = true };
            for (float t = 0f; t < 1f; t += dt) follower.Step(nodded, _config, dt, Where, Turn, true);
            Assert.That(Where(nodded), Is.EqualTo(Where(walked)), "the place for a nodded head is the same place: the height is taken from the horizontal");
            Assert.That(Quaternion.Angle(Turn(nodded), Turn(walked)), Is.LessThan(0.001f), "and so is the facing");
            Assert.That(Vector3.Distance(follower.Position, Where(walked)), Is.LessThan(0.002f), "a nod moves nothing");
            Assert.That(follower.Moving, Is.False);
        }

        [Test]
        public void WhileLocked_ThePanelStandsStill_AndSaysWhenTheHeadHasGoneFar()
        {
            var follower = new ArFollower();
            HeadPoseState home = Head(new Vector3(0f, 1.6f, 0f), 0f);
            follower.Step(home, _config, 0.016f, Where, Turn, true);
            follower.Locked = true;

            // The head turns beyond the dead zone, but not twice it: the panel stands still and says nothing.
            HeadPoseState aLittle = Head(home.Position, 15f);
            for (int i = 0; i < 60; i++) Assert.That(follower.Step(aLittle, _config, 1f / 60f, Where, Turn, true), Is.False, "fifteen degrees is not far");
            Assert.That(follower.Position, Is.EqualTo(Where(home)), "the locked panel stands still");
            Assert.That(follower.Moving, Is.False);

            // Beyond twice the dead zone — a clear turn of forty degrees, or a walk of a metre — it says so.
            Assert.That(follower.Step(Head(home.Position, 40f), _config, 1f / 60f, Where, Turn, true), Is.True, "a clear turn away with the button down");
            Assert.That(follower.Step(Head(home.Position + Vector3.back, 0f), _config, 1f / 60f, Where, Turn, true), Is.True, "a clear walk away with the button down");
            Assert.That(follower.Position, Is.EqualTo(Where(home)), "and still it has not moved: the caller lets the operation go first");

            // Unlocked, it goes to where the head is.
            HeadPoseState far = Head(home.Position + Vector3.back, 0f);
            follower.Locked = false;
            for (int i = 0; i < 180; i++) follower.Step(far, _config, 1f / 60f, Where, Turn, true);
            Assert.That(Vector3.Distance(follower.Position, Where(far)), Is.LessThan(0.003f));
        }

        [Test]
        public void WhileTheHeadIsNotTracked_NothingMoves_AndNothingJumpsWhenItIsBack()
        {
            var follower = new ArFollower();
            HeadPoseState home = Head(new Vector3(0f, 1.6f, 0f), 0f);
            follower.Step(home, _config, 0.016f, Where, Turn, true);

            // The pose that arrives while nothing is tracked means nothing: the panel keeps the last good layout.
            HeadPoseState nonsense = Head(home.Position + new Vector3(2f, 0f, -3f), 150f, false);
            for (int i = 0; i < 120; i++) follower.Step(nonsense, _config, 1f / 60f, Where, Turn, false);
            Assert.That(follower.Position, Is.EqualTo(Where(home)), "the last good layout stands");
            Assert.That(follower.Moving, Is.False, "and nothing is on its way");

            // The tracking is back where the head really is: no jump, nothing moves.
            for (int i = 0; i < 60; i++) follower.Step(home, _config, 1f / 60f, Where, Turn, true);
            Assert.That(follower.Position, Is.EqualTo(Where(home)), "no jump at the recovery");

            // The tracking is back and the head really is elsewhere: the panel follows, smoothly (it is on its way first).
            HeadPoseState elsewhere = Head(home.Position + new Vector3(0f, 0f, -1f), 0f);
            Assert.That(follower.Step(elsewhere, _config, 1f / 60f, Where, Turn, true), Is.False);
            Assert.That(follower.Moving, Is.True, "on its way, not jumped");
            Assert.That(Vector3.Distance(follower.Position, Where(home)), Is.LessThan(0.1f), "and it has barely left");
        }
    }
}
