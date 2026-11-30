// The numbers of the spatial game (AR02, 2026-11-30), in one place. Metres and seconds are those of XR
// space (the room) unless a name says otherwise.
using UnityEngine;

namespace BeyondSight.Spatial
{
    public sealed class SpatialConfig
    {
        /// <summary>How wide the battlefield is made in the room when it is first placed.</summary>
        public float InitialWidthMetres = 0.9f;

        /// <summary>How far the hands' scale may go from the scale the battlefield was placed at.</summary>
        public float MinScaleRatio = 0.6f;
        public float MaxScaleRatio = 2.0f;

        /// <summary>Safety limits of the scale itself (metres of room per metre of battlefield).</summary>
        public float MinScale = 0.02f;
        public float MaxScale = 3f;

        /// <summary>How long both hands must keep pinching before the gesture counts.</summary>
        public float ConfirmSeconds = 0.15f;
        public float PickConfirmSeconds = 0.15f;
        public float LostGraceSeconds = 0.4f;     // a hand lost during a two-hand gesture: the gesture is over this long after nobody pinches   // a single-hand pick: the pinch held this long on the same target
        public PinchThresholds Pinch = PinchThresholds.Default;

        /// <summary>Low-pass on the hands' midpoint: the share of the new value a second takes (higher: quicker).</summary>
        public float LowPassPerSecond = 18f;

        /// <summary>A move of the hands smaller than this does not move the battlefield.</summary>
        public float MoveDeadZoneMetres = 0.004f;

        /// <summary>A turn of the line between the hands smaller than this does not turn the battlefield.</summary>
        public float TurnDeadZoneDegrees = 1.5f;

        /// <summary>A change of the distance between the hands smaller than this (a share) does not scale it.</summary>
        public float ScaleDeadZoneRatio = 0.03f;

        // ---- placing ----

        /// <summary>The plane the battlefield is placed on, this far below the eyes.</summary>
        public const float PlacementPlane = 0.35f;
        public float PlacementPlaneBelowEyes = 0.35f;

        public float PlacementDistanceMin = 0.3f;
        public float PlacementDistanceMax = 4f;
        public float PlacementDistanceDefault = 1.0f;

        // ---- picking a pad or a rift gate with a ray ----

        /// <summary>A ray passes this near a pad's or a gate's middle to pick it.</summary>
        public float PickRadiusMetres = 0.07f;

        /// <summary>A ray reaches this far.</summary>
        public float PickMaxDistance = 6f;
    }
}
