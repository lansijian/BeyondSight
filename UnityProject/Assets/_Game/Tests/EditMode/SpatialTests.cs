// The spatial game without a device (AR02): the space, the input contract, and the controller that places
// and moves the battlefield, each fed made-up frames. These say how the code behaves, not what Rokid
// AR Studio does.
using System.Collections.Generic;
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

    // ---- the pointer (AR03-H2, 2026-12-01) ----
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
            var config = new SpatialConfig { InitialWidthMetres = 0.9f };
            var space = new BattlefieldSpace(null).Install();
            _source = new SimulatedSpatialInputSource();
            _c = new SpatialBattlefieldController(space, config, _source);
            _c.Selected += t => _picked.Add(t);
            _t = 0.0;
            _source.Buffer.SetHead(Head, Quaternion.identity, _t);
            Aim(Head, new Vector3(0f, 1.5f, 1f));
            Step(0.016);   // WaitingForTracking → PlacementPreview
            Assert.That(_c.State, Is.EqualTo(PlacementState.PlacementPreview));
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

        void Placed()
        {
            _c.Confirm();
            Step(0.016);
            Assert.That(_c.State, Is.EqualTo(PlacementState.Placed));
        }

        [Test]
        public void ThePreviewFollowsTheRay_AndIsConfirmedByTheOrder()
        {
            Assert.That(BattlefieldSpace.LocalBounds.size.x * _c.Space.Scale, Is.EqualTo(0.9f).Within(0.001f), "placed at the configured width");
            Vector3 before = _c.Space.Position;
            Aim(Head, new Vector3(0.4f, 1.15f, 0.9f));   // where the ray meets the plane, a little to the right
            Step(0.016);
            Assert.That(Vector3.Distance(_c.Space.Position, before), Is.GreaterThan(0.05f), "the preview moved to where the ray meets the plane");
            Assert.That(_c.State, Is.EqualTo(PlacementState.PlacementPreview), "a ray alone places nothing");
            _c.Confirm();
            Assert.That(_c.State, Is.EqualTo(PlacementState.Placed));
        }

        [Test]
        public void AClickIsAPressAndAReleaseOnOnePad_HeldAsLongAsItLikes_AndItClicksOnce()
        {
            Placed();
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
            Placed();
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
        public void TheOrders_DragTheBattlefieldAlongItsPlane_ScaleItAndTurnIt()
        {
            Placed();
            Vector3 at = _c.Space.Position;
            Assert.That(_c.MoveMode, Is.False);
            _c.SetMoveMode(true);
            Assert.That(_c.MoveMode, Is.True);
            Aim(Head, at);
            Press(true);
            Step(0.016);
            Assert.That(_c.State, Is.EqualTo(PlacementState.Moving), "a press on the battlefield in move mode drags it");
            Vector3 basePos = _c.Space.Position;
            Aim(Head, at + new Vector3(0.3f, 0f, -0.2f));   // the ray's point on the plane moves
            Step(0.016);
            Assert.That(Vector3.Distance(_c.Space.Position, basePos), Is.GreaterThan(0.2f), "the battlefield follows the ray's point on its plane");
            Assert.That(_c.Space.Position.y, Is.EqualTo(basePos.y).Within(0.001f), "and stays on its plane");
            Press(false);
            Step(0.016);
            Assert.That(_c.State, Is.EqualTo(PlacementState.Placed), "let go: it stays where the drag brought it");
            Vector3 moved = _c.Space.Position;

            float scale = _c.Space.Scale;
            _c.ScaleBy(_c.ScaleStep);
            Assert.That(_c.Space.Scale, Is.EqualTo(scale * 1.1f).Within(0.0001f), "放大: a tenth more");
            Assert.That(_c.Space.Position, Is.EqualTo(moved), "place kept");
            _c.ScaleBy(-100f);
            Assert.That(_c.Space.Scale, Is.EqualTo(Mathf.Max(0.02f, _c.InitialScale * 0.6f)).Within(0.001f), "not below the lowest scale (the safety limit of 2 cm stands above six tenths)");
            _c.ScaleBy(100f);
            Assert.That(_c.Space.Scale, Is.EqualTo(_c.InitialScale * 2.0f).Within(0.001f), "not above the highest");
            _c.ResetScale();

            float yaw = _c.Space.Rotation.eulerAngles.y;
            _c.RotateBy(_c.RotateStep);
            float turned = Mathf.Repeat(_c.Space.Rotation.eulerAngles.y - yaw + 180f, 360f) - 180f;
            Assert.That(turned, Is.EqualTo(15f).Within(0.01f), "右旋: a step to the right about the vertical");
            Assert.That(_c.Space.Position, Is.EqualTo(moved), "place kept");
        }

        [Test]
        public void ADragCancelledByTheBackKey_OrByAPointerLost_PutsTheBattlefieldBack()
        {
            Placed();
            Vector3 at = _c.Space.Position;
            _c.SetMoveMode(true);
            Aim(Head, at);
            Press(true);
            Step(0.016);
            Assert.That(_c.State, Is.EqualTo(PlacementState.Moving));
            Aim(Head, at + new Vector3(0.25f, 0f, 0f));
            Step(0.016);
            _source.Buffer.SetCancel();
            Step(0.016);
            Assert.That(_c.State, Is.EqualTo(PlacementState.Placed));
            Assert.That(Vector3.Distance(_c.Space.Position, at), Is.LessThan(0.0001f), "the back key: back where the drag began");

            Press(false);
            Step(0.016);
            Aim(Head, at);
            Press(true);
            Step(0.016);
            Aim(Head, at + new Vector3(-0.25f, 0f, 0f));
            Step(0.016);
            _source.Buffer.SetPointerTracked(false, TrackingState.Lost, _t);
            Step(0.016);
            Assert.That(_c.State, Is.EqualTo(PlacementState.Placed));
            Assert.That(Vector3.Distance(_c.Space.Position, at), Is.LessThan(0.0001f), "the pointer lost: the drag is cancelled, nothing drifts");
            _source.Buffer.SetPointerTracked(true, TrackingState.Tracking, _t);
            _source.Buffer.SetRay(new Pose(Head, Quaternion.LookRotation(Vector3.forward)), true, _t);
            Step(0.016);
        }

        [Test]
        public void NoRay_NoHit_NoOldHit()
        {
            Placed();
            Aim(Head, World(new SpatialTarget { IsPad = true, Index = 2 }));
            Step(0.016);
            Assert.That(_c.Hover.HasValue, Is.True);
            _source.Buffer.SetRay(default(Pose), false, _t);
            Step(0.016);
            Assert.That(_c.Hover.HasValue, Is.False, "no ray: the hit is cleared, not kept");
        }

        [Test]
        public void HeadTrackingLost_StopsEverything_AndComesBackWhereItWas()
        {
            Placed();
            Vector3 at = _c.Space.Position;
            _source.Buffer.SetHeadTracking(TrackingState.Lost);
            Step(0.016);
            Assert.That(_c.State, Is.EqualTo(PlacementState.TrackingLost));
            _source.Buffer.SetHeadTracking(TrackingState.Tracking);
            Step(0.016);
            Step(0.016);
            Assert.That(_c.State, Is.EqualTo(PlacementState.Placed));
            Assert.That(Vector3.Distance(_c.Space.Position, at), Is.LessThan(0.0001f), "nothing moved");
        }

        [Test]
        public void Orders_ReplaceAndReset()
        {
            Placed();
            Vector3 at = _c.Space.Position;
            _c.ScaleBy(0.5f);
            _c.Replace();
            Assert.That(_c.State, Is.EqualTo(PlacementState.PlacementPreview), "重新放置: the preview again");
            Assert.That(Vector3.Distance(_c.Space.Position, at), Is.LessThan(0.0001f), "from where it was");
            _c.Reset();
            Assert.That(_c.State, Is.EqualTo(PlacementState.Placed), "复位: placed at once");
            Assert.That(_c.Space.Scale, Is.EqualTo(_c.InitialScale).Within(0.0001f), "at the scale it was first placed at");
            // A metre ahead of the eyes on their plane: the default place.
            Assert.That(Vector3.Distance(_c.Space.Position, new Vector3(Head.x, Head.y - 0.35f, Head.z + 1f)), Is.LessThan(0.01f));
        }

        [Test]
        public void AfterATransform_APadAndAGateAreHoveredByTheirRulesIndex()
        {
            Placed();
            _c.ScaleBy(0.4f);
            _c.RotateBy(37f);
            _c.Space.Set(_c.Space.Position + new Vector3(0.3f, 0f, -0.4f), _c.Space.Rotation, _c.Space.Scale);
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
}
