// The Rokid UXR SDK as a spatial input source (AR02, 2026-11-30): the head and each hand on its own.
//
// Written against com.rokid.xr.unity@3.0.3's own source and compiled with it; never run on a device:
// STATIC VERIFIED only. What is known of the space of the SDK's hand data is kept as a fact here:
//
//   Hand joints and the hand's root come as GestureBean.skeletons / position through GesEventInput.OnProcessGesData.
//   No line of the 3.0.3 source names their space, but the SDK's own ray code (GesImplementation → HandRayPose)
//   passes them on untransformed and subtracts a shoulder placed by mainCamera.transform.TransformPoint: the SDK
//   itself reads them as world positions of the running scene. They are NOT measured on a device.
//   This source takes them through a function the boot hands in (jointToXr), which is where that reading
//   is corrected if a device shows another space; the default keeps them as they come.
//
//   The hand's ray comes from GesEventInput.GetRayPose(hand).RayPose. That pose is made by the SDK's
//   HandRayPose relative to the main camera's transform, so it is a world pose: it is taken to XR space
//   through the application root. When the SDK gives no ray, or the hand is not tracked, RayValid is false:
//   a reader clears its hit and keeps no old one.
//
//   The head is the XR rig's camera, read every frame in the space of the application root: whatever moves
//   that camera on the device (the official RKCameraRig), its pose is the head's.
//
//   XRHandSubsystem (XR Hands, which the SDK's aim feature reads) was looked at and not used: its joints
//   and the SDK's would be two spaces mixed in one hand. One source a hand, until measured on a device.
using System;
using Rokid.UXR.Interaction;
using UnityEngine;

namespace BeyondSight.XR
{
    public sealed class RokidSpatialInputSource : ISpatialInputSource, IDisposable
    {
        readonly SpatialInputBuffer _buffer;
        readonly GesEventInput _ges;
        readonly Transform _appRoot;
        readonly Transform _head;
        readonly Func<Vector3, Vector3> _jointToXr;
        readonly bool _headTrackedOnThisPlatform;

        public string Name => "RokidXR";
        public bool IsSimulated => false;

        /// <summary>
        /// ges: the SDK's gesture input (its module must be initialised); appRoot: the space positions are
        /// given in; head: what stands for the head (the XR camera); jointToXr: from the SDK's hand data to
        /// appRoot space, see the head of this file.
        /// </summary>
        public RokidSpatialInputSource(GesEventInput ges, Transform appRoot, Transform head, Func<Vector3, Vector3> jointToXr, bool headTrackedOnThisPlatform)
        {
            _buffer = new SpatialInputBuffer(Name, false, PinchThresholds.Default);
            _ges = ges;
            _appRoot = appRoot;
            _head = head;
            _jointToXr = jointToXr ?? (v => v);
            _headTrackedOnThisPlatform = headTrackedOnThisPlatform;
            if (_ges != null)
            {
                GesEventInput.OnProcessGesData += OnHand;
                GesEventInput.OnTrackedSuccess += OnTracked;
                GesEventInput.OnTrackedFailed += OnLost;
            }
            if (!_headTrackedOnThisPlatform)
                _buffer.SetHeadTracking(TrackingState.Lost);   // said as it is: no head tracking is measured here
        }

        public void Dispose()
        {
            if (_ges == null) return;
            GesEventInput.OnProcessGesData -= OnHand;
            GesEventInput.OnTrackedSuccess -= OnTracked;
            GesEventInput.OnTrackedFailed -= OnLost;
        }

        static Handedness Of(HandType hand)
        {
            if (hand == HandType.LeftHand) return Handedness.Left;
            if (hand == HandType.RightHand) return Handedness.Right;
            return Handedness.None;
        }

        static HandType Of(Handedness hand) => hand == Handedness.Left ? HandType.LeftHand : HandType.RightHand;

        void OnTracked(HandType hand)
        {
            if (Of(hand) != Handedness.None) _buffer.SetHandTracked(Of(hand), true, Time.timeAsDouble);
        }

        void OnLost(HandType hand)
        {
            if (Of(hand) != Handedness.None) _buffer.SetHandTracked(Of(hand), false, Time.timeAsDouble);
        }

        void OnHand(HandType hand, GestureBean bean)
        {
            Handedness h = Of(hand);
            if (h == Handedness.None || bean == null || bean.skeletons == null) return;
            int thumb = (int)SkeletonIndexFlag.THUMB_TIP, index = (int)SkeletonIndexFlag.INDEX_FINGER_TIP;
            if (bean.skeletons.Length <= index) return;
            double now = Time.timeAsDouble;
            Vector3 thumbTip = _jointToXr(bean.skeletons[thumb]);
            Vector3 indexTip = _jointToXr(bean.skeletons[index]);
            // The ray is read once a frame, in Frame; here the pose keeps the ray it had.
            HandState had = _buffer.Frame.Hand(h);
            _buffer.SetHandTracked(h, true, now);
            _buffer.SetHandPose(h, thumbTip, indexTip, had.AimPose, had.RayValid, now);
            // The pinch is the SDK's own verdict (GestureType.Pinch). GestureBean.pinchDistance has no unit written
            // in the source, so it is not turned into a strength: the strength is 1 for the SDK's pinch and 0 otherwise.
            bool pinching = (GestureType)bean.gesture_type == GestureType.Pinch;
            _buffer.SetPinchStrength(h, pinching ? 1f : 0f);
        }

        public SpatialInputFrame Frame
        {
            get
            {
                double now = Time.timeAsDouble;
                ReadHead(now);
                ReadRay(Handedness.Left, now);
                ReadRay(Handedness.Right, now);
                return _buffer.Frame;
            }
        }

        void ReadHead(double now)
        {
            if (_head == null || _appRoot == null) return;
            Vector3 position = _appRoot.InverseTransformPoint(_head.position);
            Quaternion rotation = Quaternion.Inverse(_appRoot.rotation) * _head.rotation;
            _buffer.SetHead(position, rotation, now);
            if (_headTrackedOnThisPlatform) _buffer.SetHeadTracking(HeadTracking());
        }

        TrackingState HeadTracking()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                switch (Rokid.UXR.Native.NativeInterface.NativeAPI.GetHeadTrackingStatus())
                {
                    case Rokid.UXR.Native.HeadTrackingStatus.Tracking: return TrackingState.Tracking;
                    case Rokid.UXR.Native.HeadTrackingStatus.Track_Limited:
                    case Rokid.UXR.Native.HeadTrackingStatus.Detecting: return TrackingState.Limited;
                    default: return TrackingState.Lost;
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[XR] head tracking status could not be read: " + e.Message);
                return TrackingState.Lost;
            }
#else
            return TrackingState.Tracking;
#endif
        }

        void ReadRay(Handedness hand, double now)
        {
            HandState had = _buffer.Frame.Hand(hand);
            if (_ges == null || !had.Tracked)
            {
                _buffer.SetRayValid(hand, false);
                return;
            }
            IRayPose ray = null;
            try { ray = _ges.GetRayPose(Of(hand)); } catch (Exception e) { Debug.LogWarning("[XR] hand ray could not be read: " + e.Message); }
            Pose pose = ray == null ? default : ray.RayPose;
            bool valid = ray != null && !(float.IsNaN(pose.position.x) || float.IsNaN(pose.position.y) || float.IsNaN(pose.position.z))
                && !(float.IsNaN(pose.rotation.x) || float.IsNaN(pose.rotation.y) || float.IsNaN(pose.rotation.z) || float.IsNaN(pose.rotation.w));
            if (!valid)
            {
                _buffer.SetRayValid(hand, false);
                return;
            }
            // The SDK's ray pose is a world pose: to XR space through the application root.
            Vector3 position = _appRoot != null ? _appRoot.InverseTransformPoint(pose.position) : pose.position;
            Quaternion rotation = _appRoot != null ? Quaternion.Inverse(_appRoot.rotation) * pose.rotation : pose.rotation;
            _buffer.SetHandPose(hand, had.ThumbTip, had.IndexTip, new Pose(position, rotation), true, now);
        }
    }
}
