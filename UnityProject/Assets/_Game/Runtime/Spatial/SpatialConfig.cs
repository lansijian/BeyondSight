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

        /// <summary>The AR battlefield is tilted toward the player for a restrained 20 degree overhead view.</summary>
        public float BattlefieldPitchDegrees = 20f;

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

        // ---- the interface follows the head (AR03-H4): the HUD above the eyes, the tray below ----

        /// <summary>
        /// The field of view of the device, up and down: 50° diagonal over a 16:9 frame is about 25.8°. For the tests
        /// and the screenshots, which judge what is seen by this and not by the simulator's wide field. Not measured.
        /// </summary>
        public float DeviceVerticalFovDegrees = 25.8f;

        /// <summary>
        /// The HUD's place: this far before the eyes along their turn, this far above them. 15 cm at a metre is 8.5°
        /// up: its lower edge at 6.7°, clear of the tallest thing on the field — the ring over the core reaches 4.8°
        /// at the opening (the first renders through the device's field of view, 2026-12-02) — and its upper edge at
        /// 10.3°, inside the view with the head upright (12.9°).
        /// </summary>
        public float HudDistance = 1.0f;
        public float HudRise = 0.15f;

        /// <summary>
        /// The tray's place: on the plane the battlefield stands on (TrayRise above it), before the field's near edge
        /// along the line before the eyes — a board laid before the scene, never one held up in front of it. The tray's
        /// centre is put at TrayGapShare of the way back from the near edge (three tenths: the nearer the edge, the
        /// nearer the tray), which keeps its top edge under the line from the eyes to the near edge by three
        /// centimetres whatever side the player stands on (at the opening the ground is 0.35 m below the eyes and its
        /// near edge 1.33 m away: the line falls 14.7°, the tray is 0.93 m away, its centre 18° down and its top edge
        /// 16°; from behind the field the edge is 1.46 m away). Never nearer than TrayNearest nor farther than
        /// TrayFarthest. When the line before the eyes misses the ground, or the eyes are over it, the tray floats
        /// TrayDistance before the eyes and TrayDrop below them. Its panel leans back by TrayTilt (0: upright, 90:
        /// lying face up). TrayRise is its centre's height over the plane: the tray leans back, so its lower edge is
        /// 3 cm under its centre, and the island's front plaza stands a centimetre over the plane — at 0.5 cm the
        /// tray's lower edge sank into the plaza (the render of 2026-12-02); at 4.5 cm it clears it by a centimetre.
        /// </summary>
        public float TrayGapShare = 0.30f;
        public float TrayNearest = 0.30f;
        public float TrayFarthest = 1.10f;
        public float TrayRise = 0.045f;
        public float TrayDistance = 0.85f;
        public float TrayDrop = 0.285f;
        public float TrayTilt = 30f;
        /// <summary>The lean of the taller panels that take the tray's place: the pad's panel and the rift panel (8.4 cm tall: leaned 40°, they stand as low in the view as the tray).</summary>
        public float PanelTilt = 40f;

        /// <summary>
        /// The HUD and the tray are laid out again only when the head has moved more than this from the pose the last
        /// layout was made for: so many metres, or so many degrees of turn. A nod does not move them (their height is
        /// taken from the horizontal, never from where the head looks); a walk or a turn brings them back before the
        /// eyes, in FollowSeconds.
        /// </summary>
        public float FollowDeadZoneMetres = 0.10f;
        public float FollowDeadZoneDegrees = 10f;
        public float FollowSeconds = 0.2f;
    }
}
