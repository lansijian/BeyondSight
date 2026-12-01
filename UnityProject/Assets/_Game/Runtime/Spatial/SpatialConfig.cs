// The numbers of the spatial game (AR02, 2026-11-30; the pointer since AR03-H2, 2026-12-01), in one place. Metres
// and seconds are those of XR space (the room) unless a name says otherwise.
using UnityEngine;

namespace BeyondSight.Spatial
{
    public sealed class SpatialConfig
    {
        /// <summary>How wide the battlefield is made in the room when it is first placed.</summary>
        public float InitialWidthMetres = 0.9f;

        /// <summary>How far the orders' scale may go from the scale the battlefield was placed at.</summary>
        public float MinScaleRatio = 0.6f;
        public float MaxScaleRatio = 2.0f;

        /// <summary>Safety limits of the scale itself (metres of room per metre of battlefield).</summary>
        public float MinScale = 0.02f;
        public float MaxScale = 3f;

        /// <summary>One press of 放大 / 缩小: the scale changes by this share of what it is.</summary>
        public float ScaleStep = 0.10f;

        /// <summary>One press of 左旋 / 右旋: the battlefield turns by this many degrees about the vertical.</summary>
        public float RotateStepDegrees = 15f;

        // ---- the pointer's press: a click or a drag ----

        /// <summary>
        /// A press becomes a drag when the ray has turned this far (degrees) from where it was pressed, or its
        /// origin has moved this many metres: below it the release is a click on what was pressed.
        /// </summary>
        public float DragStartDegrees = 2.5f;
        public float DragStartMetres = 0.02f;

        /// <summary>A move of the ray's point on the plane smaller than this does not move the battlefield.</summary>
        public float MoveDeadZoneMetres = 0.004f;

        // ---- placing ----

        /// <summary>The plane the battlefield is placed on, this far below the eyes.</summary>
        public const float PlacementPlane = 0.35f;
        public float PlacementPlaneBelowEyes = 0.35f;

        public float PlacementDistanceMin = 0.3f;
        public float PlacementDistanceMax = 4f;
        public float PlacementDistanceDefault = 1.0f;

        // ---- picking a pad or a rift gate with the ray ----

        /// <summary>A ray passes this near a pad's or a gate's middle to pick it.</summary>
        public float PickRadiusMetres = 0.07f;

        /// <summary>A ray reaches this far.</summary>
        public float PickMaxDistance = 6f;
    }
}
