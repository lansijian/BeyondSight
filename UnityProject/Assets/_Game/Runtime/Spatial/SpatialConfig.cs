// The numbers of the spatial game (AR02, 2026-11-30; the pointer since AR03-H2, the fixed battlefield since AR03-H3,
// 2026-12-01), in one place. Metres and seconds are those of XR space (the room) unless a name says otherwise.
using UnityEngine;

namespace BeyondSight.Spatial
{
    public sealed class SpatialConfig
    {
        /// <summary>How wide the battlefield is made in the room when it is placed.</summary>
        public float InitialWidthMetres = 0.9f;

        // ---- placing, once ----

        /// <summary>How long the head's tracking must be steady before the battlefield is placed from its pose.</summary>
        public float SteadySeconds = 0.4f;

        /// <summary>
        /// The field of view of the device, across: the Rokid Max Pro's is 50° diagonal by its specification, which is
        /// about 44° across a 16:9 frame — not the simulator's 90°. Not measured on a device.
        /// </summary>
        public float DeviceHorizontalFovDegrees = 44f;

        /// <summary>The share of that field of view the battlefield's width may fill at the nearest edge.</summary>
        public float FitShareOfView = 0.85f;

        /// <summary>How far before the eyes the battlefield's origin is put at least and at most.</summary>
        public float AnchorDistanceMin = 0.9f;
        public float AnchorDistanceMax = 2.6f;

        /// <summary>The plane the battlefield stands on, this far below the eyes.</summary>
        public const float PlacementPlane = 0.35f;
        public float PlacementPlaneBelowEyes = 0.35f;

        // ---- the pointer's press: a click or a drag ----

        /// <summary>
        /// A press becomes a drag when the ray has turned this far (degrees) from where it was pressed, or its
        /// origin has moved this many metres: below it the release is a click on what was pressed.
        /// </summary>
        public float DragStartDegrees = 2.5f;
        public float DragStartMetres = 0.02f;

        // ---- picking a pad or a rift gate with the ray ----

        /// <summary>A ray passes this near a pad's or a gate's middle to pick it.</summary>
        public float PickRadiusMetres = 0.07f;

        /// <summary>A ray reaches this far.</summary>
        public float PickMaxDistance = 6f;
    }
}
