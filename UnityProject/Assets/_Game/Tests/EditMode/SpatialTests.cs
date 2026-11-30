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

    public class SpatialInputTests
    {
        SpatialInputBuffer _b;

        [SetUp]
        public void SetUp()
        {
            _b = new SpatialInputBuffer("test", true, new PinchThresholds { Enter = 0.75f, Exit = 0.45f });
            _b.SetHeadTracking(TrackingState.Tracking);
            _b.SetHandTracked(Handedness.Right, true, 0.0);
            _b.SetHandTracked(Handedness.Left, true, 0.0);
        }

        [Test]
        public void OneSnapshotAFront_EveryReaderSeesTheSame_WhatComesLaterWaitsForTheNextFrame()
        {
            _b.SetPinching(Handedness.Right, true);
            HandState first = _b.Frame.Right;
            Assert.That(first.PinchDown, Is.True, "read once: the pinch began");
            _b.SetPinching(Handedness.Right, false);   // arrives after the snapshot of this frame
            Assert.That(_b.Frame.Right.PinchDown, Is.True, "the same frame for the next reader");
            Assert.That(_b.Frame.Right.PinchUp, Is.False, "and not yet the release");
            _b.NextFrame();
            Assert.That(_b.Frame.Right.PinchDown, Is.False, "the next frame: not pressed again");
            Assert.That(_b.Frame.Right.PinchUp, Is.True, "the release, in the frame after the snapshot it missed");
        }

        [Test]
        public void APinchThatBeganAndEndedBetweenTwoFrames_IsNotLost()
        {
            _b.SetPinching(Handedness.Left, true);
            _b.SetPinching(Handedness.Left, false);
            HandState h = _b.Frame.Left;
            Assert.That(h.PinchDown, Is.True);
            Assert.That(h.PinchUp, Is.True);
            Assert.That(h.Pinching, Is.False, "and it is not held");
        }

        [Test]
        public void StrengthIsFollowedWithTwoThresholds_NoFlickerNearThem()
        {
            _b.SetPinchStrength(Handedness.Right, 0.6f);
            Assert.That(_b.Frame.Right.Pinching, Is.False, "below the entering threshold: open");
            _b.SetPinchStrength(Handedness.Right, 0.76f);
            _b.NextFrame();
            Assert.That(_b.Frame.Right.Pinching, Is.True, "entered");
            _b.SetPinchStrength(Handedness.Right, 0.6f);
            _b.NextFrame();
            Assert.That(_b.Frame.Right.Pinching, Is.True, "still a pinch above the exit threshold");
            _b.SetPinchStrength(Handedness.Right, 0.44f);
            _b.NextFrame();
            Assert.That(_b.Frame.Right.Pinching, Is.False, "out");
        }

        [Test]
        public void AHandLostWhilePinching_EndsThePinch_AndAPinchNobodyReadWasDropped()
        {
            _b.SetPinching(Handedness.Right, true);
            Assert.That(_b.Frame.Right.PinchDown, Is.True, "seen");
            _b.SetPinching(Handedness.Right, false);
            _b.SetPinching(Handedness.Right, true);   // a second pinch nobody has read
            _b.SetHandTracked(Handedness.Right, false, 0.0);
            _b.NextFrame();
            HandState h = _b.Frame.Right;
            Assert.That(h.Tracked, Is.False);
            Assert.That(h.Pinching, Is.False);
            Assert.That(h.PinchDown, Is.False, "no pinch begins in the frame of the loss");
            Assert.That(h.PinchUp, Is.True, "but a pinch that was seen is ended");
            _b.SetHandTracked(Handedness.Right, true, 0.0);
            _b.NextFrame();
            HandState back = _b.Frame.Right;
            Assert.That(back.Tracked, Is.True);
            Assert.That(back.Pinching || back.PinchDown || back.PinchUp, Is.False, "back idle: nothing held, no edges");
            Assert.That(back.RayValid, Is.False, "and no ray until one is given");
        }

        [Test]
        public void HandsAreIndependent()
        {
            Vector3 tip = new Vector3(0.1f, 1.3f, 0.5f);
            _b.SetHandPose(Handedness.Left, tip, tip + Vector3.right * 0.01f, new Pose(tip, Quaternion.identity), true, 0.0);
            _b.SetPinching(Handedness.Left, true);
            SpatialInputFrame f = _b.Frame;
            Assert.That(f.Left.Tracked && f.Left.PinchDown && f.Left.RayValid, Is.True);
            Assert.That(f.Right.PinchDown || f.Right.PinchUp || f.Right.Pinching, Is.False, "the other hand is not touched");
            Assert.That(Vector3.Distance(f.Left.PinchPoint, tip + Vector3.right * 0.005f), Is.LessThan(0.0001f));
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
            var config = new SpatialConfig { ConfirmSeconds = 0.1f, LowPassPerSecond = 400f, InitialWidthMetres = 0.9f };
            var space = new BattlefieldSpace(null).Install();
            _source = new SimulatedSpatialInputSource();
            _c = new SpatialBattlefieldController(space, config, _source);
            _c.Selected += t => _picked.Add(t);
            _t = 0.0;
            _source.Buffer.SetHead(Head, Quaternion.identity, _t);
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

        void Hand(Handedness h, Vector3 pinch, bool pinching, double dt = 0.016)
        {
            Vector3 dir = (pinch - Head).normalized;
            _source.Buffer.SetHandPose(h, pinch, pinch, new Pose(pinch, Quaternion.LookRotation(dir)), true, _t);
            _source.Buffer.SetPinching(h, pinching);
            Step(dt);
        }

        void Hands(Vector3 left, Vector3 right, bool pinching, double dt = 0.016)
        {
            Vector3 dl = (left - Head).normalized, dr = (right - Head).normalized;
            _source.Buffer.SetHandPose(Handedness.Left, left, left, new Pose(left, Quaternion.LookRotation(dl)), true, _t);
            _source.Buffer.SetHandPose(Handedness.Right, right, right, new Pose(right, Quaternion.LookRotation(dr)), true, _t);
            _source.Buffer.SetPinching(Handedness.Left, pinching);
            _source.Buffer.SetPinching(Handedness.Right, pinching);
            Step(dt);
        }

        /// <summary>Puts the battlefield down and brings both hands in front of it, open.</summary>
        void Placed()
        {
            _c.Confirm();
            Step(0.016);
            Hands(new Vector3(-0.1f, 1.3f, 0.6f), new Vector3(0.1f, 1.3f, 0.6f), false);
        }

        void Grasp()
        {
            Hands(new Vector3(-0.1f, 1.3f, 0.6f), new Vector3(0.1f, 1.3f, 0.6f), true);
            Step(0.06);   // pending
            Assert.That(_c.Gesture.State, Is.EqualTo(GestureState.DualHandPending));
            Step(0.06);   // confirmed
            Assert.That(_c.State, Is.EqualTo(PlacementState.Manipulating));
        }

        [Test]
        public void ThePreviewFollowsTheRay_AndIsConfirmed()
        {
            Assert.That(BattlefieldSpace.LocalBounds.size.x * _c.Space.Scale, Is.EqualTo(0.9f).Within(0.001f), "placed at the configured width");
            Vector3 before = _c.Space.Position;
            Hand(Handedness.Right, new Vector3(0.15f, 1.2f, 0.8f), false);
            Step(0.016);
            Assert.That(Vector3.Distance(_c.Space.Position, before), Is.GreaterThan(0.05f), "the preview moved to where the ray meets the plane");
            Hand(Handedness.Right, new Vector3(0.15f, 1.2f, 0.8f), true);   // a pinch on the ray, held…
            Step(0.05f);
            Assert.That(_c.State, Is.EqualTo(PlacementState.PlacementPreview), "not yet: the pinch is held for a moment before it confirms");
            Step(0.2f);
            Assert.That(_c.State, Is.EqualTo(PlacementState.Placed));
        }

        [Test]
        public void TwoHands_Translate_ThenScale_ThenTurn()
        {
            Placed();
            Grasp();
            Vector3 p0 = _c.Space.Position;
            float s0 = _c.Space.Scale, yaw0 = _c.Space.Rotation.eulerAngles.y;

            Hands(new Vector3(0.0f, 1.3f, 0.6f), new Vector3(0.2f, 1.3f, 0.6f), true);
            Step(0.05f);
            // The hands moved ten centimetres sideways, 35 cm above the plane the battlefield stands on and at
            // 60 cm of the eye: the pivot on the plane moves with the ray, here 17.5 cm (the ray reaches the
            // plane 1.75 times as far out as the hands).
            Assert.That(_c.Space.Position.x - p0.x, Is.EqualTo(0.175f).Within(0.03f), "the battlefield follows the hands' midpoint");
            Assert.That(_c.Space.Position.z - p0.z, Is.EqualTo(0f).Within(0.03f), "a sideways move does not slide it away");
            Assert.That(_c.Space.Scale, Is.EqualTo(s0).Within(s0 * 0.001f), "without turning or scaling");

            Hands(new Vector3(-0.2f, 1.3f, 0.6f), new Vector3(0.4f, 1.3f, 0.6f), true);
            Step(0.05f);
            Assert.That(_c.Space.Scale / s0, Is.EqualTo(2.0f).Within(0.06f), "three times the distance is held at the limit of twice");
            Assert.That(_c.Space.Scale / s0, Is.LessThanOrEqualTo(2.0f + 1e-3f), "never past twice the placed scale");

            // Turn the line of the hands by a quarter turn: the right hand goes behind, the left stays.
            Hands(new Vector3(-0.2f, 1.3f, 0.6f), new Vector3(-0.2f, 1.3f, 0.2f), true);
            Step(0.05f);
            float turned = Mathf.DeltaAngle(yaw0, _c.Space.Rotation.eulerAngles.y);
            Assert.That(Mathf.Abs(turned), Is.EqualTo(90f).Within(12f), "a quarter turn about the vertical");
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(0f, _c.Space.Rotation.eulerAngles.x)), Is.LessThan(0.01f), "and only about the vertical");

            // Let go: the battlefield stays.
            Hands(new Vector3(-0.2f, 1.3f, 0.6f), new Vector3(-0.2f, 1.3f, 0.2f), false);
            Step(0.016);
            Assert.That(_c.Gesture.BlocksSingleHand, Is.False, "let go: no two-hand gesture any more");
            Vector3 kept = _c.Space.Position;
            Hands(new Vector3(0.5f, 1.3f, 0.6f), new Vector3(0.7f, 1.3f, 0.6f), false);
            Step(0.016);
            Assert.That(_c.Space.Position, Is.EqualTo(kept), "hands that move without pinching do not move the battlefield");
        }

        [Test]
        public void AHandLostDuringManipulation_StopsIt_KeepsThePlace_AndBlocksSingleHandPicks()
        {
            Placed();
            Grasp();
            Vector3 p = _c.Space.Position;
            _source.Buffer.SetHandTracked(Handedness.Left, false, _t);
            Step(0.016);
            Assert.That(_c.Gesture.State, Is.EqualTo(GestureState.TrackingLost));
            Assert.That(_c.Gesture.BlocksSingleHand, Is.True);
            Assert.That(_c.Space.Position, Is.EqualTo(p), "the last valid place is kept");

            // The right hand alone, pinching over a pad: nothing is picked while the gesture is lost.
            Aim(_c.Space.LocalToWorld(SpatialTarget.Pad(2)));
            _source.Buffer.SetPinching(Handedness.Right, true);
            Step(0.016);
            Assert.That(_c.Hover, Is.Null);
            Assert.That(_picked.Count, Is.EqualTo(0), "nothing picked");
        }

        [Test]
        public void BackFromALoss_NothingJumps_TheNextGestureTakesANewBase()
        {
            Placed();
            Grasp();
            Hands(new Vector3(0.0f, 1.3f, 0.6f), new Vector3(0.2f, 1.3f, 0.6f), true);
            _source.Buffer.SetHandTracked(Handedness.Right, false, _t);
            Step(0.016);
            Vector3 kept = _c.Space.Position;

            // The right hand comes back far away, still pinching: nothing moves.
            _source.Buffer.SetHandTracked(Handedness.Right, true, _t);
            Hand(Handedness.Right, new Vector3(0.6f, 1.0f, 0.3f), true);
            Step(0.05f);
            Assert.That(_c.Space.Position, Is.EqualTo(kept), "no jump: a hand that comes back does not resume the gesture");
            Assert.That(_c.State, Is.EqualTo(PlacementState.Placed));

            // Both open: idle again. A new grasp starts from where things are now.
            Hands(new Vector3(0.0f, 1.3f, 0.6f), new Vector3(0.2f, 1.3f, 0.6f), false);
            Step(0.016);
            Assert.That(_c.Gesture.BlocksSingleHand, Is.False, "idle again: one hand may point");
            Grasp();
            Assert.That(Vector3.Distance(_c.Space.Position, kept), Is.LessThan(1e-5f), "taking the base moves nothing");
        }

        void Aim(Vector3 pointInXrSpace)
        {
            Vector3 from = new Vector3(0.08f, 1.4f, 0.1f);
            Quaternion look = Quaternion.LookRotation((pointInXrSpace - from).normalized);
            _source.Buffer.SetHandPose(Handedness.Right, from, from, new Pose(from, look), true, _t);
        }

        [Test]
        public void AfterATransform_APadAndAGateArePickedByTheirRulesIndex()
        {
            Placed();
            Grasp();
            Hands(new Vector3(-0.3f, 1.3f, 0.6f), new Vector3(0.5f, 1.3f, 0.6f), true);
            Step(0.05f);
            Hands(new Vector3(-0.3f, 1.3f, 0.6f), new Vector3(0.5f, 1.3f, 0.6f), false);
            Step(0.016);
            Assert.That(_c.Space.IsIdentity, Is.False);

            Aim(_c.Space.LocalToWorld(SpatialTarget.Pad(4)));
            Step(0.016);
            Assert.That(_c.Hover.HasValue && _c.Hover.Value.IsPad && _c.Hover.Value.Index == 4, Is.True, "pad 4 hovered");
            _source.Buffer.SetPinching(Handedness.Right, true);
            Step(0.05f);
            Assert.That(_picked.Count, Is.EqualTo(0), "a pinch is a pick only when it is held: a pinch that begins a two-hand gesture picks nothing");
            Step(0.05f);
            Assert.That(_c.PickHold01, Is.GreaterThan(0.3f).And.LessThan(0.8f), "and the hold shows how far it has come");
            Step(0.2f);
            Assert.That(_picked.Count, Is.EqualTo(1));
            Assert.That(_picked[0].IsPad && _picked[0].Index == 4, Is.True);
            Step(0.2f);
            Assert.That(_picked.Count, Is.EqualTo(1), "a pinch held on keeps being one pick");
            _source.Buffer.SetPinching(Handedness.Right, false);
            Step(0.016);
            // A pinch let go at once: no pick.
            _source.Buffer.SetPinching(Handedness.Right, true);
            Step(0.05f);
            _source.Buffer.SetPinching(Handedness.Right, false);
            Step(0.2f);
            Assert.That(_picked.Count, Is.EqualTo(1), "a pinch too short picks nothing");

            Aim(_c.Space.LocalToWorld(SpatialTarget.Gate(3)));
            Step(0.016);
            Assert.That(_c.Hover.HasValue && !_c.Hover.Value.IsPad && _c.Hover.Value.Index == 3, Is.True, "gate 3 hovered");
        }

        [Test]
        public void TwoHandsAtWork_ANearbyPadIsNotPicked()
        {
            Placed();
            Aim(_c.Space.LocalToWorld(SpatialTarget.Pad(1)));
            Vector3 left = _source.Frame.Right.AimPose.position;
            Hands(left, left + Vector3.right * 0.2f, true);
            Step(0.05f);
            Assert.That(_c.Gesture.BlocksSingleHand, Is.True);
            Assert.That(_c.Hover, Is.Null);
            Assert.That(_picked.Count, Is.EqualTo(0), "nothing picked");
        }

        [Test]
        public void NoRay_NoHit_NoOldHit()
        {
            Placed();
            Aim(_c.Space.LocalToWorld(SpatialTarget.Pad(1)));
            Step(0.016);
            Assert.That(_c.Hover, Is.Not.Null);
            _source.Buffer.SetRayValid(Handedness.Right, false);
            Step(0.016);
            Assert.That(_c.Hover, Is.Null, "without a ray the hit is cleared");
            _source.Buffer.SetPinching(Handedness.Right, true);
            Step(0.016);
            Assert.That(_picked.Count, Is.EqualTo(0), "and no old hit is confirmed");
        }

        [Test]
        public void HeadTrackingLost_StopsEverything_AndComesBackWhereItWas()
        {
            Placed();
            Vector3 p = _c.Space.Position;
            _source.Buffer.SetHeadTracking(TrackingState.Lost);
            Hand(Handedness.Right, new Vector3(0.9f, 1.0f, 0.9f), true);
            Assert.That(_c.State, Is.EqualTo(PlacementState.TrackingLost));
            _source.Buffer.SetHeadTracking(TrackingState.Tracking);
            Step(0.016);
            Assert.That(_c.State, Is.EqualTo(PlacementState.Recovery));
            Step(0.016);
            Assert.That(_c.State, Is.EqualTo(PlacementState.Placed));
            Assert.That(_c.Space.Position, Is.EqualTo(p));
        }

        [Test]
        public void Orders_ResetScale_PlaceAgain_Cancel()
        {
            Placed();
            Grasp();
            Hands(new Vector3(-0.3f, 1.3f, 0.6f), new Vector3(0.5f, 1.3f, 0.6f), true);
            Step(0.05f);
            float big = _c.Space.Scale;
            Assert.That(big, Is.GreaterThan(_c.InitialScale));
            _c.Cancel();
            Step(0.016);
            Assert.That(_c.Space.Scale, Is.EqualTo(_c.InitialScale).Within(_c.InitialScale * 0.01f), "cancel puts back the scale of the gesture's base");
            Assert.That(_c.State, Is.EqualTo(PlacementState.Placed));

            _c.ResetScale();
            Assert.That(_c.Space.Scale, Is.EqualTo(_c.InitialScale).Within(1e-5f));
            _c.Replace();
            Assert.That(_c.State, Is.EqualTo(PlacementState.PlacementPreview));
            _c.Confirm();
            Assert.That(_c.State, Is.EqualTo(PlacementState.Placed));
        }
    }
}
