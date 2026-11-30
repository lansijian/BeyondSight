# Art conventions (tested, not assumed)

Test: `Tools/blender/test_axis_marker.py` exports a 1 x 0.5 x 2 m marker through `Tools/blender/bs_export.py`;
`ImportProbe.AxisMarker` measures it in Unity 2022.3.62f3c1 (`Evidence/unity_import_probe.log`).

| Item | Blender | Unity result |
|------|---------|--------------|
| Scale | 1 unit = 1 m, unit scale 1.0 | Bounds 2.00 m tall, 1.40 m wide, importer `globalScale=1`, root scale (1,1,1) |
| Front | faces -Y (Blender front view) | faces +Z |
| Up | +Z | +Y, root rotation (0,0,0) |
| Lateral | +X | -X (handedness conversion) |

Consequence: a character that faces Blender -Y has its anatomical right on Blender -X, which arrives on Unity +X.
Left and right limbs are not mirrored. Build everything facing -Y, Z up, and do not pre-rotate objects.

Export settings: forward -Z, up Y, `FBX_SCALE_ALL`, apply transforms, smoothing by face, no leaf bones.

Pivot rule (from V6, still correct): pivot at the contact point on the ground; placement is position + yaw only.
Ground = Y 0 inside the asset file; the game places it at the lane or slot height from `WorldMap`.
